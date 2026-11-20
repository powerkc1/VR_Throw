using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed class EvaluationGroupAttempt
{
    public string Folder, Label, Status, ReferenceHash;
    public BallTrajectoryData Baseline, Proposed;
    public bool HasImpact;
}

// Batch orchestration and recorded outcome viewing only. The manager still owns
// the one causal algorithm/physics run, recorder and strict Attempt validation.
public sealed class EvaluationAttemptGroup : MonoBehaviour
{
    private ThrowEvaluationManager manager;
    private readonly List<EvaluationGroupAttempt> attempts = new();
    private int next, active = -1;
    private bool waiting, replaying;
    private double elapsed, duration;
    public IReadOnlyList<EvaluationGroupAttempt> Attempts => attempts;
    public bool Loading { get; private set; }
    public bool ShowingAll { get; private set; }
    public int SelectedIndex { get; private set; } = -1;
    public int ProcessingIndex => active+1;
    public string RootPath { get; private set; }
    public string OutputDirectory { get; private set; }
    // Non-serialized isolation seam for native checks; production uses persistentDataPath.
    internal string OutputRootOverride;
    public bool Busy => Loading || manager != null && manager.Running;
    public GroupPrecisionResult Precision { get; private set; } = GroupPrecisionEvaluation.Calculate(Array.Empty<EvaluationGroupAttempt>(),null,false);
    public void RefreshPrecision() => Precision=GroupPrecisionEvaluation.Calculate(attempts,manager.ReferenceSha256,!Loading && manager.Reference!=null);
    public void Initialize(ThrowEvaluationManager owner) => manager = owner;

    public void Load(string path)
    {
        if (Busy) return;
        replaying = ShowingAll = false;
        attempts.Clear(); SelectedIndex = active = -1; next = 0; waiting = false;
        RefreshPrecision();
        manager.ResetGroupInput();
        try
        {
            string input = (path ?? "").Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(input)) throw new InvalidDataException("묶음 또는 Attempt 폴더 경로를 입력해 주세요.");
            int block = 0;
            int filter = input.LastIndexOf("#block=", StringComparison.OrdinalIgnoreCase);
            if (filter >= 0)
            {
                if (!int.TryParse(input.Substring(filter + 7), out block) || block < 1)
                    throw new InvalidDataException("블록 번호는 #block=1 형식으로 지정해 주세요.");
                input = input.Substring(0, filter).TrimEnd();
            }
            RootPath = Path.GetFullPath(Path.IsPathRooted(input) ? input : Path.Combine(Application.persistentDataPath,"ThrowTelemetry",input));
            if (!Directory.Exists(RootPath)) throw new DirectoryNotFoundException("폴더가 없습니다: " + RootPath);
            bool single = IsAttemptFolder(RootPath);
            bool session = File.Exists(Path.Combine(RootPath, "session.json"));
            if (single && block != 0) throw new InvalidDataException("블록 필터에는 세션 폴더를 지정해 주세요.");
            string[] folders = single ? new[] { RootPath } : DiscoverAttempts(RootPath, session, block, manager.ballLoader);
            string groupName = new DirectoryInfo(RootPath).Name;
            if (groupName.StartsWith("block_", StringComparison.Ordinal))
                groupName = new DirectoryInfo(RootPath).Parent.Name + "_" + groupName;
            if (block > 0) groupName += "_" + ThrowCsvStorage.ScenarioBlockName(block);
            if (folders.Length == 0) throw new InvalidDataException("Controller CSV가 있는 Attempt 하위 폴더가 없습니다.");
            OutputDirectory = single ? null : Path.Combine(OutputRootOverride ?? Application.persistentDataPath,
                groupName + "_Proposed CSV");
            manager.SetGroupOutputDirectory(OutputDirectory);
            foreach (string folder in folders)
                attempts.Add(new EvaluationGroupAttempt { Folder=folder, Label=ShortLabel(folder), Status="대기" });
            Loading = true;
            PrepareNext();
        }
        catch (Exception error)
        {
            Loading = false; OutputDirectory = null;
            manager.SetGroupOutputDirectory(null);
            manager.ReportGroupNotice(error.Message, EvaluationNoticeKind.Error);
        }
    }

    public static string[] DiscoverAttempts(string root, bool session, int block, BallCsvLoader loader)
    {
        var children = Directory.GetDirectories(root);
        bool hasBlocks = children.Any(path => Path.GetFileName(path).StartsWith("block_", StringComparison.Ordinal));
        IEnumerable<string> candidates = children;
        if (hasBlocks)
        {
            var blocks = children.Where(path => Path.GetFileName(path).StartsWith("block_", StringComparison.Ordinal));
            if (block > 0) blocks = blocks.Where(path => Path.GetFileName(path) == ThrowCsvStorage.ScenarioBlockName(block));
            candidates = blocks.SelectMany(Directory.GetDirectories);
        }
        else
        {
            if (session) candidates = candidates.Where(path => Path.GetFileName(path).StartsWith("attempt_", StringComparison.Ordinal));
            if (block > 0) candidates = candidates.Where(path => MatchesRecordedBlock(path, block, loader));
        }
        return candidates.Where(IsAttemptFolder).OrderBy(path => path, StringComparer.Ordinal).ToArray();
    }

    private static bool MatchesRecordedBlock(string path, int block, BallCsvLoader loader)
    {
        if (!IsAttemptFolder(path)) return false;
        try { return loader.ResolveAttempt(path).Metadata.scenarioBlock == block; }
        catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException)
        {
            Debug.LogWarning($"[Evaluation] {path}: {error.Message}");
            return false;
        }
    }

    private static bool IsAttemptFolder(string path)
    {
        try { return File.Exists(Path.Combine(path,"trial_metadata.json"))
            || Directory.GetFiles(path,"*_controller.csv").Length > 0 || Directory.GetFiles(path,"*_ball.csv").Length > 0; }
        // Keep an inaccessible candidate in the list so preparation reports its
        // own failure rather than preventing its readable siblings from loading.
        catch (UnauthorizedAccessException) { return true; }
        catch (IOException) { return true; }
    }
    private static string ShortLabel(string path)
    {
        string name = new DirectoryInfo(path).Name;
        int i = name.LastIndexOf("_attempt_", StringComparison.Ordinal);
        return i < 0 ? name : "Attempt " + name.Substring(i+9);
    }

    private void Update()
    {
        if (Loading)
        {
            if (manager.Running) return;
            if (waiting) CaptureActive();
            PrepareNext();
        }
        else if (replaying)
        {
            if (!float.IsFinite(manager.playbackSpeed) || manager.playbackSpeed <= 0)
            {
                replaying = false; manager.visualizer.SetPlaybackEnabled(false);
                manager.ReportGroupNotice("재생 속도는 유한한 양수여야 합니다.",EvaluationNoticeKind.Error); return;
            }
            AdvancePlayback(elapsed + Time.unscaledDeltaTime*manager.playbackSpeed);
        }
    }

    private void PrepareNext()
    {
        if (!Loading || waiting || manager.Running) return;
        if (next >= attempts.Count) { Complete(); return; }
        active = next++;
        var entry = attempts[active];
        try
        {
            // Validate before reusing a legacy result; never copy corrupt files.
            var input = manager.ballLoader.ResolveAttempt(entry.Folder);
            entry.ReferenceHash=input.Metadata.referenceSha256;
            entry.Status="처리 중";
            manager.LoadAttemptAndPrepare(entry.Folder);
            waiting = true;
            if (!manager.Running) CaptureActive();
            // Single existing Attempt retains immediate Load behavior.
            if (next == attempts.Count && !waiting) Complete();
        }
        catch (Exception error)
        {
            entry.Status="오류: "+error.Message;
            manager.ReportGroupNotice(entry.Label+": "+error.Message,EvaluationNoticeKind.Warning);
            if (next == attempts.Count) Complete();
        }
    }

    private void CaptureActive()
    {
        waiting=false;
        var entry=attempts[active];
        entry.Baseline=manager.Baseline;
        bool success=manager.ProposedRun==null || manager.ProposedRun.outcome==ProposedReplayOutcome.Success;
        entry.Proposed=success ? manager.Proposed : null;
        entry.HasImpact=entry.Proposed!=null && entry.Proposed.Samples.Any(s=>s.impactEvent);
        entry.Status=entry.Proposed!=null ? entry.HasImpact?"준비됨":"미완료: Impact 없음" : "실행 불가: "+manager.Status;
    }

    private void Complete()
    {
        Loading=false;
        int first=attempts.FindIndex(a=>a.Baseline!=null || a.Proposed!=null);
        if (first>=0) Select(first);
        RefreshPrecision();
        int ready=attempts.Count(a=>a.Proposed!=null), incomplete=attempts.Count(a=>a.Proposed!=null && !a.HasImpact);
        manager.ReportGroupNotice($"{attempts.Count}개 Attempt 처리 완료 · 결과 {ready}개 · 미완료 {incomplete}개 · 실행 불가 {attempts.Count-ready}개.",
            ready==attempts.Count && incomplete==0?EvaluationNoticeKind.Success:EvaluationNoticeKind.Warning);
    }

    public void Select(int index)
    {
        if (Busy || index<0 || index>=attempts.Count) return;
        replaying=ShowingAll=false; SelectedIndex=index;
        manager.visualizer.ClearGroupTrajectories();
        manager.attemptFolderPath=attempts[index].Folder;
        manager.LoadBaseline();
        if (attempts[index].Proposed!=null) manager.LoadProposedResult();
        if (attempts[index].Proposed==null) manager.ReportGroupNotice(attempts[index].Status,EvaluationNoticeKind.Warning);
    }

    public void ShowAll()
    {
        if (Busy || !attempts.Any(a=>a.Baseline!=null || a.Proposed!=null)) return;
        manager.StopRecordedPlayback();
        replaying=false; ShowingAll=true;
        var view=manager.visualizer;
        view.ClearTrajectories();
        for(int i=0;i<attempts.Count;i++)
        {
            if(attempts[i].Baseline!=null) view.SetTrajectory("Baseline#"+i,attempts[i].Baseline);
            if(attempts[i].Proposed!=null) view.SetTrajectory("Proposed#"+i,attempts[i].Proposed);
        }
        RefreshReference();
        view.SetPlaybackEnabled(false); view.SetVisibleTime(double.PositiveInfinity);
        manager.SetGroupEvaluation();
        manager.RefreshGroupObservation();
        manager.ReportGroupNotice("전체 궤적 표시 · 개별 선택은 드롭다운에서 가능합니다.");
    }

    public void RefreshReference()
    {
        if(ShowingAll) manager.visualizer.SetTrajectory("Reference",manager.ReferenceVisible && manager.Reference!=null
            ? manager.Reference : new BallTrajectoryData(null,Array.Empty<BallTrajectorySample>()));
    }

    public void Replay()
    {
        if(Busy) return;
        if(!ShowingAll) { manager.PlaybackResults(); return; }
        if(!float.IsFinite(manager.playbackSpeed) || manager.playbackSpeed<=0)
        { manager.ReportGroupNotice("재생 속도는 유한한 양수여야 합니다.",EvaluationNoticeKind.Error); return; }
        duration=0;
        foreach(var a in attempts) duration=Math.Max(duration,Math.Max(
            BallTrajectoryVisualizer.DisplayFlightDuration(a.Baseline),BallTrajectoryVisualizer.DisplayFlightDuration(a.Proposed)));
        elapsed=0; replaying=true;
        manager.visualizer.SetPlaybackEnabled(true); manager.visualizer.SetReleaseElapsedTime(0);
        manager.ReportGroupNotice("전체 궤적 재생 · 각 Release 기준 0초.");
    }

    public void AdvancePlayback(double time)
    {
        if(!replaying) return;
        elapsed=Math.Min(time,duration);
        manager.visualizer.SetReleaseElapsedTime(elapsed);
        if(elapsed>=duration)
        {
            replaying=false; manager.visualizer.SetPlaybackEnabled(false);
            manager.visualizer.SetVisibleTime(double.PositiveInfinity);
            manager.ReportGroupNotice("전체 재생 완료.");
        }
    }
    private void OnDisable() { replaying=false; Loading=false; }
}
