using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Real Attempt runs use the normal ProposedTelemetry output. Repeat/synthetic runs
// use a unique fixture directory, never replace research results or alter input files.
public static class AlgorithmCReplayChecks
{
    private const string Pending = "AlgorithmCReplayChecks.Pending";
    private const string Report = "Logs/AlgorithmC_Replay_Native_Report.md";
    private static readonly Dictionary<string, BallTrajectoryData> firstTrajectories = new();
    private static readonly Dictionary<string, ProposedReplayResult> firstResults = new();
    private static readonly Dictionary<string, string> sourceHashes = new();
    private static ThrowEvaluationManager manager;
    private static string[] folders;
    private static string repeatOutput;
    private static double deadline, target;
    private static int ticks, phase, attemptIndex;

    public static void Run()
    {
        Directory.CreateDirectory("Logs");
        EvaluationReplayInputChecks.Run(); // Preserve task 1's exact validation behavior.
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 180;
        ticks = phase = attemptIndex = 0;
        EditorApplication.update += Check;
    }

    private static void Check()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new Exception("Algorithm C check timeout")); return; }
        if (!Application.isPlaying || ++ticks < 5) return;
        try
        {
            if (phase == 0)
            {
                manager = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
            if (manager != null && manager.Baseline == null) manager.LoadBaseline();
                Require(manager != null && manager.Baseline != null, "Evaluation failed to initialize");
                Require(manager.proposedAlgorithm is ProposedCThrowAlgorithm c && c.PostReleaseFrames == 0
                    && c.GripReleaseThreshold == 0.2f && c.TriggerReleaseThreshold == 0.2f, "C/threshold/zero-frame Scene configuration wrong");
                ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(manager);
                ThrowEvaluationPlayModeChecks.ValidateBallPlayback();
                ThrowEvaluationPlayModeChecks.ValidateOutcomePresentation(manager);
                CheckBoundaryAdapter();
                CheckMinimumHistory();
                string root = Path.Combine(Application.persistentDataPath, "ThrowTelemetry");
                folders = Directory.GetDirectories(root).Where(f => File.Exists(Path.Combine(f, "trial_metadata.json"))).OrderBy(f => f).ToArray();
                Require(folders.Length == 10, "Expected the ten supplied Attempts");
                repeatOutput = Path.GetFullPath(Path.Combine("CV", Guid.NewGuid().ToString("N").Substring(0, 8)));
                foreach (string folder in folders)
                    foreach (string path in Directory.GetFiles(folder)) sourceHashes[path] = Hash(path);
                foreach (string folder in folders) RunPrimary(folder);
                phase = 1;
                StartRepeat();
                return;
            }
            if (phase == 1)
            {
                // Multiple real Unity frames, different playback scheduling than the first bulk run.
                target += 0.037;
                Advance(target);
                if (manager.Running) return;
                var result = manager.ProposedRun;
                var expected = firstResults[manager.LoadedAttempt.TrialId];
                Require(result.outcome == expected.outcome, "Outcome changed across frame/scheduling modes");
                Require(result.thresholdTime == expected.thresholdTime && result.decisionTime == expected.decisionTime
                    && result.poseTime == expected.poseTime, "Decision/pose time changed across scheduling modes");
                if (result.outcome == ProposedReplayOutcome.Success)
                {
                    Require(SameState(result.launchState, expected.launchState), "Launch state changed across scheduling modes");
                    var trajectory = manager.ballLoader.Load(result.outputPath);
                    var original = firstTrajectories[result.trialId];
                    Require(trajectory.Samples.Count == original.Samples.Count, "Trajectory length changed across scheduling modes");
                    for (int i = 0; i < trajectory.Samples.Count; i++)
                    {
                        var a = trajectory.Samples[i]; var b = original.Samples[i];
                        Require(Math.Abs(a.time - b.time) < 1e-9 && Vector3.Distance(a.position, b.position) < 0.0001f
                            && Vector3.Distance(a.velocity, b.velocity) < 0.0001f, "Physics result changed across scheduling modes");
                    }
                }
                if (++attemptIndex < folders.Length) StartRepeat();
                else { phase = 2; CheckFailuresAndFinish(); }
            }
        }
        catch (Exception e) { Finish(e); }
    }

    private static void RunPrimary(string folder)
    {
        SetOutput(null);
        string existingOutput = Path.Combine(manager.ProposedOutputDirectory, new DirectoryInfo(folder).Name + "_proposed_ball.csv");
        bool existing = File.Exists(existingOutput);
        if (existing) SetOutput(Path.Combine(repeatOutput, "resume-existing"));
        manager.attemptFolderPath = folder;
        manager.LoadBaseline();
        Require(manager.ReplayInputReport?.Complete == true, "Task 1 validation not complete");
        Require(manager.Proposed == null, "Stale Proposed after load");
        // Deliberately no Playback Results before this call.
        manager.RunProposed();
        Require(manager.Running, "Run Proposed did not independently start: " + manager.Status);
        Advance(double.PositiveInfinity);
        Require(!manager.Running && manager.ProposedRun != null, "Run did not finish");
        string id = manager.LoadedAttempt.TrialId;
        var result = manager.ProposedRun;
        firstResults[id] = result;
        var input = manager.controllerLoader.LoadPath(manager.LoadedControllerPath);
        var threshold = input.Samples.First(s => s.grip <= 0.2f && s.trigger <= 0.2f);
        Require(result.thresholdTime == threshold.time && result.thresholdRowDelivered && !threshold.xriSelect,
            "First zero-select threshold row did not reach C");
        Require(result.requiredHistorySeconds >= 0.449f && result.poseAgeSeconds <= 0.04f && result.poseTime <= result.decisionTime,
            "History requirement/pose age/causality violated");
        var pastHeld = manager.Baseline.Samples.Last(s => s.time <= result.decisionTime && s.isHeld);
        Require(result.poseTime == pastHeld.time, "Wrong past Held pose selected");
        Require(result.decisionTime == threshold.time, "Zero-frame decision delayed");
        string output = Path.Combine(manager.ProposedOutputDirectory, id + "_proposed_ball.csv");
        if (result.outcome == ProposedReplayOutcome.Success)
        {
            Require(File.Exists(output) && result.outputPath == output, "Research output missing/wrong path");
            Require(File.ReadLines(output).First() == EvaluationCsv.BallHeader, "CSV header changed");
            var trajectory = manager.ballLoader.Load(output);
            var launch = trajectory.Samples.First(s => s.releaseEvent);
            Require(SameState(new ThrowState(launch.position, launch.rotation, launch.velocity, launch.angularVelocity), result.launchState), "First flight row differs from applied ThrowState");
            Require(launch.time == result.decisionTime && launch.position == pastHeld.position && launch.rotation == pastHeld.rotation, "Launch time/pose mismatch");
            Require(launch.angularVelocity == Vector3.zero, "Algorithm C angular velocity changed");
            Require(trajectory.Samples.Count(s => s.releaseEvent) == 1 && trajectory.Samples.Count(s => s.impactEvent) <= 1, "Duplicate release/impact");
            foreach (var sample in trajectory.Samples)
                Require(Math.Abs(sample.fixedTime - (sample.time - result.replayStartTime)) < 1e-8, "Replay fixed_time clock mismatch");
            firstTrajectories[id] = trajectory;
            manager.LoadProposedResult();
            Require(manager.Proposed.Samples.Count == trajectory.Samples.Count, "Saved Proposed could not reload");
            manager.PlaybackResults();
            manager.visualizer.SetVisibleTime(result.decisionTime);
            Require(manager.visualizer.GetComponentsInChildren<Transform>().Any(t => t.name == "Proposed Playback Ball"), "Proposed playback ball absent");
            manager.ShowAll();
            Require(manager.visualizer.GetComponentsInChildren<LineRenderer>().Length == 2, "Completed/incomplete trajectory visibility wrong");
            if (!result.impactComplete)
            {
                manager.SetViewMode(EvaluationViewMode.Side);
                Require(manager.evaluationCamera.orthographicSize < 20, "Invisible timeout flight zoomed camera far away");
            }
            if (existing)
            {
                var preserved = manager.ballLoader.Load(existingOutput);
                var preservedLaunch = preserved.Samples.First(s => s.releaseEvent);
                Require(SameState(new ThrowState(preservedLaunch.position, preservedLaunch.rotation, preservedLaunch.velocity, preservedLaunch.angularVelocity), result.launchState)
                    && preserved.Samples.Count == trajectory.Samples.Count, "Existing research result differs from this configuration; preserved unchanged");
                firstTrajectories[id] = preserved;
                result.outputPath = existingOutput;
            }
        }
        else Require(result.outcome == ProposedReplayOutcome.Cancelled && !File.Exists(output), "Unexpected failure or cancelled result exported");
        Debug.Log($"[Algorithm C Check] Attempt {manager.LoadedAttempt.Metadata.attempt:D3}: {result.outcome}, threshold={result.thresholdTime:R}, decision={result.decisionTime:R}, pose={result.poseTime:R}, lag={result.poseAgeSeconds * 1000:F3}ms, impact={result.impactComplete}, reason={result.reason}");
        WriteReport(); // Preserve completed rows even if a later test fails.
    }

    private static void StartRepeat()
    {
        SetOutput(Path.Combine(repeatOutput, "determinism"));
        manager.attemptFolderPath = folders[attemptIndex];
        manager.playbackSpeed = 2.3f;
        manager.RunProposed();
        Require(manager.Running, "Repeat run did not start: " + manager.Status);
        target = firstResults[manager.LoadedAttempt.TrialId].replayStartTime;
    }

    private static void CheckBoundaryAdapter()
    {
        var root = new GameObject("Boundary input check");
        try
        {
            var adapter = root.AddComponent<ControllerReplayAdapter>();
            var history = root.AddComponent<ThrowMotionHistory>();
            var data = new BallTrajectoryData(null, new[] {
                new BallTrajectorySample { time = 1, isHeld = true, position = Vector3.one, rotation = Quaternion.identity },
                new BallTrajectorySample { time = 1.02, isHeld = false, position = Vector3.one * 999, velocity = Vector3.one * 999, rotation = Quaternion.identity },
                new BallTrajectorySample { time = 1.04, isHeld = true, position = Vector3.one * 888, rotation = Quaternion.identity } });
            var result = new ProposedReplayResult();
            adapter.BeginAlgorithmReplay(data, history, 0.45f);
            Require(!adapter.FeedAlgorithmReplay(new ThrowSample { time = 0.99, xriSelect = true }, null, history, result), "Future initial pose used");
            adapter.FeedAlgorithmReplay(new ThrowSample { time = 1, xriSelect = true }, null, history, result);
            var boundary = new ThrowSample { time = 1.021, xriSelect = false, grip = 0, trigger = 0, calculatedVelocity = Vector3.up };
            Require(adapter.FeedAlgorithmReplay(boundary, null, history, result) && history.Count == 2, "Boundary cleared History");
            Require(!boundary.xriSelect && history.Latest.ballPosition == Vector3.one && history.Latest.handVelocity == Vector3.up
                && adapter.LastPoseTime == 1, "Future/flight pose or velocity used, or input state changed");
            bool rejected = false;
            try { adapter.FeedAlgorithmReplay(new ThrowSample { time = 1.1, xriSelect = false }, null, history, result); }
            catch (InvalidDataException) { rejected = true; }
            Require(rejected, "Expired Held pose accepted");
            adapter.EndAlgorithmReplay();
        }
        finally { UnityEngine.Object.Destroy(root); }
    }

    private static void CheckMinimumHistory()
    {
        var go = new GameObject("History requirement check");
        var history = go.AddComponent<ThrowMotionHistory>();
        history.BeginReplay(); history.EnsureMinimumHistorySeconds(0.45f);
        history.AppendReplaySample(new ThrowMotionSample { time = 1 });
        history.AppendReplaySample(new ThrowMotionSample { time = 1.4 });
        Require(history.Count == 2, "Required 0.45s History not retained");
        UnityEngine.Object.Destroy(go);
    }

    private static void CheckFailuresAndFinish()
    {
        var c = (ProposedCThrowAlgorithm)manager.proposedAlgorithm;
        SetOutput(Path.Combine(repeatOutput, "cancel"));
        SetFloat(c, "minimumSpeedRise", 1000000);
        manager.attemptFolderPath = folders[0];
        manager.RunProposed(); Advance(double.PositiveInfinity);
        Require(manager.ProposedRun.outcome == ProposedReplayOutcome.Cancelled && manager.Proposed == null
            && !manager.ballRecorder.IsRecording && !Directory.Exists(manager.ProposedOutputDirectory), "Cancel produced a fake flight/file");
        SetFloat(c, "minimumSpeedRise", 0.25f);
        SetOutput(Path.Combine(repeatOutput, "missing-pose"));
        manager.replayAdapter.maxHeldPoseAgeSeconds = 0.0000001f;
        manager.RunProposed(); Advance(double.PositiveInfinity);
        Require(manager.ProposedRun.outcome == ProposedReplayOutcome.InputUnavailable && manager.Proposed == null
            && !Directory.Exists(manager.ProposedOutputDirectory), "Input failure created output");
        manager.replayAdapter.maxHeldPoseAgeSeconds = 0.04f;
        SetOutput(Path.Combine(repeatOutput, "nonzero-frames"));
        SetInt(c, "postReleaseFrames", 3);
        manager.RunProposed();
        Require(!manager.Running && manager.ProposedRun.outcome == ProposedReplayOutcome.Failed, "Unsupported frame setting silently ran");
        SetInt(c, "postReleaseFrames", 0);
        SetOutput(null);
        var success = firstResults.Values.FirstOrDefault(r => r.outcome == ProposedReplayOutcome.Success);
        if (success != null)
        {
            string before = Hash(success.outputPath);
            manager.attemptFolderPath = folders.First(f => new DirectoryInfo(f).Name == success.trialId);
            manager.RunProposed();
            Require(!manager.Running && manager.ProposedRun.outcome == ProposedReplayOutcome.Failed
                && Hash(success.outputPath) == before, "Existing output was overwritten");
            manager.LoadBaseline();
            Require(manager.Proposed == null, "Load Baseline did not reset prior result");
            manager.PlaybackResults();
            Require(manager.Proposed != null && manager.ProposedRun == null && !manager.ballRecorder.IsRecording,
                "Playback could not load an existing Proposed CSV without running an algorithm");
            manager.ShowAll();
        }
        // Capture/algorithm 3-frame defaults and metadata are not changed by test instance settings.
        foreach (var source in sourceHashes) Require(Hash(source.Key) == source.Value, "Original input changed");
        manager.attemptFolderPath = ""; manager.LoadBaseline();
        ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(manager);
        Require(manager.Baseline.Segments.Count == 2 && manager.Proposed == null, "Legacy Baseline regression");
        WriteReport();
        File.AppendAllText(Report, "\nPASS: task 1 regression; first threshold row delivery; zero-select boundary; causal past Held pose; 40ms guard; 0.45s History; atomic launch CSV; real Floor collision; CSV reload/playback; bulk versus multi-Unity-frame/2.3x scheduling; Cancel; input failure; unsupported 3-frame guard; existing output preservation; original-file hashes. Headless rendered appearance and XR hardware are not verified.\n");
        Debug.Log("[Algorithm C Checks] PASS. Report: " + Path.GetFullPath(Report));
        Finish(null);
    }

    private static void WriteReport()
    {
        var text = new StringBuilder("# Algorithm C Replay — actual Attempt results\n\nPost Release Frames=0; Grip/Trigger <= 0.2. Research source is unchanged; recorded XRI state is diagnostic only.\n\n");
        text.AppendLine("| Attempt ID | Outcome | Threshold time | Decision time | Decision minus threshold ms | Decision minus Baseline release ms | Held pose time | Pose lag ms | Impact | CSV | Reason |");
        text.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---|---|---|");
        var states = new StringBuilder("\n## Initial states\n\n");
        foreach (var pair in firstResults.OrderBy(p => p.Key))
        {
            var r = pair.Value;
            text.AppendLine(FormattableString.Invariant($"| {pair.Key} | {r.outcome} | {r.thresholdTime:R} | {r.decisionTime:R} | {(r.decisionTime - r.thresholdTime) * 1000:F3} | {(r.baselineReleaseTime >= 0 ? (r.decisionTime - r.baselineReleaseTime) * 1000 : double.NaN):F3} | {r.poseTime:R} | {r.poseAgeSeconds * 1000:F3} | {r.impactComplete} | {r.outputPath} | {r.reason} |"));
            states.AppendLine($"- {pair.Key}: position={V(r.launchState.position)}, rotation={r.launchState.rotation.ToString("F8")}, velocity={V(r.launchState.velocity)}, angularVelocity={V(r.launchState.angularVelocity)}. Initial missing rows={r.initialSkippedRows}, state mismatches={r.recordedStateMismatchRows}, recorded unheld rows supplied={r.recordedUnheldRows}.\n");
        }
        text.Append(states);
        File.WriteAllText(Report, text.ToString());
    }

    private static string V(Vector3 v) => v.ToString("F8");
    private static bool SameState(ThrowState a, ThrowState b) => Vector3.Distance(a.position, b.position) < 1e-7f
        && Quaternion.Angle(a.rotation, b.rotation) < 0.001f && Vector3.Distance(a.velocity, b.velocity) < 1e-7f
        && Vector3.Distance(a.angularVelocity, b.angularVelocity) < 1e-7f;
    private static void Advance(double time)
    {
        try { typeof(ThrowEvaluationManager).GetMethod("ProcessUntil", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, new object[] { time }); }
        catch (TargetInvocationException e) when (e.InnerException != null)
        {
            // Match the production Update wrapper's error boundary when advancing in tests.
            typeof(ThrowEvaluationManager).GetMethod("Fail", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(manager, new object[] { e.InnerException });
        }
    }
    private static void SetOutput(string path) => typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, path);
    private static void SetFloat(UnityEngine.Object obj, string field, float value) { var so = new SerializedObject(obj); so.FindProperty(field).floatValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }
    private static void SetInt(UnityEngine.Object obj, string field, int value) { var so = new SerializedObject(obj); so.FindProperty(field).intValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }
    private static string Hash(string path) { using var sha = SHA256.Create(); using var file = File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(file)); }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception("[Algorithm C Checks] " + message); }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Check;
        SessionState.SetBool(Pending, false);
        if (error != null) { File.AppendAllText(Report, "\nFAILED: " + error + "\n"); Debug.LogException(error); }
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
