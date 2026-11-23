using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed class EvaluationGroupAttempt
{
    public string Folder, Label, Status, ReferenceHash;
    public BallTrajectoryData Baseline, Proposed;
    public BallTrajectoryData Reference;
    public ExternalThrowReference ExternalInput;
    public ThrowData Controller;
    public bool HasImpact;
}

// Batch orchestration and recorded outcome viewing only. The manager still owns
// the one causal algorithm/physics run, recorder and strict Attempt validation.
public sealed class EvaluationAttemptGroup : MonoBehaviour
{
    private ThrowEvaluationManager manager;
    private readonly List<EvaluationGroupAttempt> attempts = new();
    private int next, active = -1;
    private bool waiting;
    private HistoryCandidateSimulation referenceSimulation;
    public IReadOnlyList<EvaluationGroupAttempt> Attempts => attempts;
    public bool Loading { get; private set; }
    public bool ShowingAll => false;
    public bool ExternalReferencesMode { get; private set; }
    public int SelectedIndex { get; private set; } = -1;
    public int ProcessingIndex => active+1;
    public string RootPath { get; private set; }
    public string OutputDirectory { get; private set; }
    // Non-serialized isolation seam for native checks; production uses persistentDataPath.
    internal string OutputRootOverride;
    public bool Busy => Loading || manager != null && manager.Running;
    public GroupPrecisionResult Precision { get; private set; } = GroupPrecisionEvaluation.Disabled();
    public void RefreshPrecision() => Precision = GroupPrecisionEvaluation.Disabled();
    public void Initialize(ThrowEvaluationManager owner) => manager = owner;

    public void Load(string path)
    {
        if (Busy) return;
        referenceSimulation?.Dispose(); referenceSimulation = null;
        bool wasExternal = ExternalReferencesMode;
        ExternalReferencesMode = false;
        attempts.Clear(); SelectedIndex = active = -1; next = 0; waiting = false;
        RefreshPrecision();
        manager.ResetGroupInput();
        if (wasExternal) { manager.ClearReference(); manager.GameView?.UseLoadedReferencePath(""); }
        try
        {
            string input = (path ?? "").Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(input)) throw new InvalidDataException("묶음 또는 Attempt 폴더 경로를 입력해 주세요.");
            string relative = Path.Combine(Application.persistentDataPath, "ThrowTelemetry", input);
            if (!Path.IsPathRooted(input) && !Directory.Exists(relative)) relative = Path.Combine(Application.persistentDataPath, input);
            RootPath = Path.GetFullPath(Path.IsPathRooted(input) ? input : relative);
            if (!Directory.Exists(RootPath)) throw new DirectoryNotFoundException("폴더가 없습니다: " + RootPath);
            if (ExternalThrowReferenceLoader.IsParticipantFolder(RootPath))
            {
                var inputs = ExternalThrowReferenceLoader.LoadParticipant(RootPath);
                manager.ClearReference(); manager.GameView?.UseLoadedReferencePath("");
                ExternalReferencesMode = true;
                OutputDirectory = Path.Combine(OutputRootOverride ?? Application.persistentDataPath, "ReferenceTelemetry",
                    new DirectoryInfo(RootPath).Name, DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff") + "_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                foreach (var entry in inputs) attempts.Add(new EvaluationGroupAttempt {
                    Folder = entry.Folder, Label = ShortLabel(entry.Folder), ExternalInput = entry, Status = "Ref 생성 대기"
                });
                referenceSimulation = new HistoryCandidateSimulation(manager);
                Loading = true;
                PrepareNext();
                return;
            }
            bool single = IsAttemptFolder(RootPath);
            string[] folders = single ? new[] { RootPath } : Directory.GetDirectories(RootPath)
                .Where(IsAttemptFolder).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            if (folders.Length == 0) throw new InvalidDataException("Controller CSV가 있는 Attempt 하위 폴더가 없습니다.");
            OutputDirectory = single ? null : Path.Combine(OutputRootOverride ?? Application.persistentDataPath,
                new DirectoryInfo(RootPath).Name + "_Proposed CSV");
            manager.SetGroupOutputDirectory(OutputDirectory);
            foreach (string folder in folders)
                attempts.Add(new EvaluationGroupAttempt { Folder=folder, Label=ShortLabel(folder), Status="대기" });
            Loading = true;
            PrepareNext();
        }
        catch (Exception error)
        {
            referenceSimulation?.Dispose(); referenceSimulation = null;
            Loading = false; OutputDirectory = null;
            manager.SetGroupOutputDirectory(null);
            manager.ReportGroupNotice(error.Message, EvaluationNoticeKind.Error);
        }
    }

    private static bool IsAttemptFolder(string path)
    {
        string name = new DirectoryInfo(path).Name;
        if (string.Equals(name, "Calibration", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Reference", StringComparison.OrdinalIgnoreCase)) return false;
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
        return name.StartsWith("attempt_",StringComparison.Ordinal) ? "Attempt " + name.Substring(8)
            : i < 0 ? name : "Attempt " + name.Substring(i+9);
    }

    private void Update()
    {
        if (Loading)
        {
            if (manager.Running) return;
            if (waiting) CaptureActive();
            PrepareNext();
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
            if (ExternalReferencesMode)
            {
                var external = entry.ExternalInput;
                var generated = referenceSimulation.Simulate(external.ReleaseState, external.ReleaseTime, null);
                entry.Reference = ExternalReferenceExport.Save(OutputDirectory, external, generated.Trajectory);
                entry.ReferenceHash = ExternalReferenceExport.Hash(entry.Reference.SourcePath);
                entry.HasImpact = entry.Reference.Samples.Any(s => s.impactEvent);
                entry.Status = entry.HasImpact ? "Ref 준비됨" : "Ref 미완료: Floor Impact 없음";
                if (next == attempts.Count) Complete();
                return;
            }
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
        entry.Controller=manager.ControllerData;
        bool success=manager.ProposedRun==null || manager.ProposedRun.outcome==ProposedReplayOutcome.Success;
        entry.Proposed=success ? manager.Proposed : null;
        entry.HasImpact=entry.Proposed!=null && entry.Proposed.Samples.Any(s=>s.impactEvent);
        entry.Status=manager.AnalysisOnly ? (entry.Baseline != null ? "Baseline 분석 준비됨" : "Baseline 없음") : entry.Proposed!=null ? entry.HasImpact?"준비됨":"미완료: Impact 없음" : "실행 불가: "+manager.Status;
    }

    private void Complete()
    {
        Loading=false;
        referenceSimulation?.Dispose(); referenceSimulation = null;
        int first=attempts.FindIndex(a=>a.Baseline!=null || a.Proposed!=null || a.Reference!=null);
        if (first>=0) Select(first);
        RefreshPrecision();
        if (ExternalReferencesMode)
        {
            int count = attempts.Count(a => a.Reference != null);
            int incompleteReferences = attempts.Count(a => a.Reference != null && !a.HasImpact);
            manager.ReportGroupNotice($"Ref {count}/{attempts.Count}개 생성 · Floor Impact 없음 {incompleteReferences}개 · Baseline/Proposed 미실행.",
                count == attempts.Count && incompleteReferences == 0 ? EvaluationNoticeKind.Success : EvaluationNoticeKind.Warning);
            return;
        }
        if (manager.AnalysisOnly)
        {
            int count = attempts.Count(a => a.Baseline != null);
            manager.ReportGroupNotice($"Baseline 분석 {count}/{attempts.Count}개 준비됨 · B State 생성 미구현.", count == attempts.Count ? EvaluationNoticeKind.Success : EvaluationNoticeKind.Warning);
            return;
        }
        int ready=attempts.Count(a=>a.Proposed!=null), incomplete=attempts.Count(a=>a.Proposed!=null && !a.HasImpact);
        manager.ReportGroupNotice($"{attempts.Count}개 Attempt 처리 완료 · 결과 {ready}개 · 미완료 {incomplete}개 · 실행 불가 {attempts.Count-ready}개.",
            ready==attempts.Count && incomplete==0?EvaluationNoticeKind.Success:EvaluationNoticeKind.Warning);
    }

    public void Select(int index)
    {
        if (Busy || index<0 || index>=attempts.Count) return;
        bool visible = SelectedIndex < 0 || manager.ReferenceVisible;
        SelectedIndex=index;
        manager.visualizer.ClearGroupTrajectories();
        if (ExternalReferencesMode)
        {
            manager.ShowExternalReference(attempts[index], visible);
            return;
        }
        manager.attemptFolderPath=attempts[index].Folder;
        manager.LoadBaseline();
        if (attempts[index].Proposed!=null) manager.LoadProposedResult();
        if (!manager.AnalysisOnly && attempts[index].Proposed==null) manager.ReportGroupNotice(attempts[index].Status,EvaluationNoticeKind.Warning);
    }

    public void ShowAll()
    {
        // Compatibility for existing Editor callers: only finish the current
        // Attempt's display. Aggregate trajectory viewing has been removed.
        if (!Busy) manager.ShowAll();
    }

    public void RefreshReference()
    {
    }

    public void Replay()
    {
        if(Busy) return;
        manager.PlaybackResults();
    }

    public void AdvancePlayback(double time)
    {
        // Aggregate Replay no longer has a playback clock.
    }
    private void OnDisable() { Loading=false; referenceSimulation?.Dispose(); referenceSimulation=null; }
}
