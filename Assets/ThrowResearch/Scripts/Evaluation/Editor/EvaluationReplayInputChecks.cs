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

// Input checks only: never invokes IThrowAlgorithm or a Recorder, never exports Proposed.
public static class EvaluationReplayInputChecks
{
    private const string Output = "Temp/EvaluationReplayInputChecks";
    private const string ReportFile = "Logs/Evaluation_Replay_Input_Native_Report.md";
    private const string Pending = "EvaluationReplayInputChecks.Play";
    private static double deadline;
    private static int ticks;

    [MenuItem("Throw Research/Validate Attempt Replay Inputs")]
    public static void Run()
    {
        Directory.CreateDirectory("Logs");
        Directory.CreateDirectory(Output);
        var root = new GameObject("Replay input checks");
        try
        {
            var controller = root.AddComponent<CsvThrowLoader>();
            var loader = root.AddComponent<BallCsvLoader>();
            var adapter = root.AddComponent<ControllerReplayAdapter>();
            var history = root.AddComponent<ThrowMotionHistory>();
            CheckCausality(adapter, history);
            CheckAttemptErrors(loader, controller);
            var report = new StringBuilder("# Replay input validation\n\n");
            report.AppendLine("Synthetic checks: PASS (causality, state conflicts, missing/stale pose, reset, metadata/CSV errors).\n");
            report.AppendLine("| Attempt | Controller | Ball | Held applied | No past | Mismatch | Stale | Max used age ms | First usable Controller time |");
            report.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|");
            string dataRoot = Path.Combine(Application.persistentDataPath, "ThrowTelemetry");
            string[] folders = Directory.Exists(dataRoot)
                ? Directory.GetDirectories(dataRoot).Where(p => File.Exists(Path.Combine(p, "trial_metadata.json"))).OrderBy(p => p).ToArray()
                : Array.Empty<string>();
            foreach (string folder in folders)
            {
                var input = loader.ResolveAttempt(folder);
                string[] paths = { input.ControllerPath, input.BallPath, input.MetadataPath };
                string[] hashes = paths.Select(Hash).ToArray();
                var c = controller.LoadPath(input.ControllerPath);
                var b = loader.Load(input.BallPath);
                var validation = adapter.ValidateRecordedHeldInputs(c.Samples, b, history);
                Require(validation.processed == c.Samples.Count && validation.Complete, "Not all Controller rows processed");
                Require(validation.appliedHeld > 0, "Actual attempt supplied no usable Held rows");
                Require(input.MetadataJson == File.ReadAllText(input.MetadataPath), "Original metadata lost");
                for (int i = 0; i < paths.Length; i++) Require(Hash(paths[i]) == hashes[i], "Source data was modified");
                // Independent full scan oracle for every accepted pose; no future or flight pose.
                adapter.BeginRecordedHeldReplay(b, history);
                foreach (var row in c.Samples)
                {
                    var result = adapter.FeedRecordedHeld(row, history);
                    if (result != HeldReplaySampleResult.Applied) { Require(history.Count == 0, "History bridged an unavailable/NotHeld row"); continue; }
                    var past = b.Samples.Where(s => s.time <= row.time).Last();
                    Require(past.isHeld && row.xriSelect && adapter.LastPoseTime <= row.time, "Future or flight data used");
                    Require(history.Latest.ballPosition == past.position && history.Latest.ballRotation == past.rotation, "Held pose differs from past Ball row");
                    Require(history.Latest.time == row.time && history.Latest.grip == row.grip, "Controller row changed");
                }
                adapter.EndRecordedHeldReplay(history);
                report.AppendLine(FormattableString.Invariant($"| {input.Metadata.attempt} | {c.Samples.Count} | {b.Samples.Count} | {validation.appliedHeld} | {validation.noPastPose} | {validation.stateMismatch} | {validation.stalePose} | {validation.maximumUsedPoseAgeSeconds * 1000:F3} | {validation.firstAppliedTime:R} |"));
                Debug.Log("[Replay Input Checks] " + input.TrialId + ": " + validation.Summary);
            }
            report.AppendLine($"\nActual attempts verified: {folders.Length}. Zero means actual input validation was NOT performed.");
            report.AppendLine("Past Held pose uses causal sample-and-hold only, not exact synchronized reconstruction. Missing/mismatched rows reset History and remain unavailable. Algorithm C and post-Baseline-release pose support remain outside this task.");
            // Unity can remove Temp on shutdown. Keep the result at the test project's root.
            File.WriteAllText(ReportFile, report.ToString());
            Debug.Log($"[Replay Input Checks] PASS: synthetic checks, {folders.Length} actual attempts. Report: {ReportFile}");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    private static void CheckCausality(ControllerReplayAdapter adapter, ThrowMotionHistory history)
    {
        BallTrajectorySample B(double t, float x, bool held) => new BallTrajectorySample
        { time = t, position = new Vector3(x, 0, 0), rotation = Quaternion.identity, isHeld = held, velocity = Vector3.one * 999 };
        ThrowSample C(double t, bool held) => new ThrowSample
        { time = t, xriSelect = held, worldRotation = Quaternion.identity, headWorldRotation = Quaternion.identity, calculatedVelocity = Vector3.up };
        var trajectory = new BallTrajectoryData(null, new[] { B(1, 10, true), B(1.02, 999, false), B(1.04, 30, true) });
        adapter.BeginRecordedHeldReplay(trajectory, history);
        Require(adapter.FeedRecordedHeld(C(0.99, true), history) == HeldReplaySampleResult.NoPastPose && history.Count == 0, "Future first pose supplied");
        Require(adapter.FeedRecordedHeld(C(1, true), history) == HeldReplaySampleResult.Applied && history.Latest.ballPosition.x == 10, "Initially Held row not supported");
        Require(adapter.FeedRecordedHeld(C(1.01, true), history) == HeldReplaySampleResult.Applied && history.Latest.ballPosition.x == 10, "Future pose/interpolation used");
        Require(history.Latest.handVelocity == Vector3.up, "Ball velocity used instead of Controller velocity");
        Require(adapter.FeedRecordedHeld(C(1.025, true), history) == HeldReplaySampleResult.StateMismatch && history.Count == 0, "State conflict accepted");
        Require(adapter.FeedRecordedHeld(C(1.03, false), history) == HeldReplaySampleResult.NotHeld, "Flight pose accepted");
        Require(adapter.FeedRecordedHeld(C(1.04, true), history) == HeldReplaySampleResult.Applied && history.Count == 1, "Regrab bridged earlier Held episode");
        Require(adapter.FeedRecordedHeld(C(1.1, true), history) == HeldReplaySampleResult.StalePose && history.Count == 0, "Stale pose silently accepted");
        ExpectFailure(() => adapter.FeedRecordedHeld(C(1.09, true), history), "Reversed Controller time accepted");
        adapter.EndRecordedHeldReplay(history);
        adapter.BeginRecordedHeldReplay(new BallTrajectoryData(null, new[] { B(5, 50, true) }), history);
        Require(adapter.InputReport.processed == 0 && history.Count == 0 && adapter.LastPoseTime == -1, "Previous attempt state remained");
        Require(adapter.FeedRecordedHeld(C(5, true), history) == HeldReplaySampleResult.Applied && history.Latest.ballPosition.x == 50, "Reload did not use new data");
        adapter.EndRecordedHeldReplay(history, false);
        Require(adapter.InputReport.Stopped && !adapter.InputReport.Complete, "Aborted replay was reported as complete");
        adapter.ResetRecordedHeldReplay(history);
        Require(adapter.InputReport == null && history.Count == 0 && adapter.LastPoseTime == -1, "Reset retained previous report/pose/history");
    }

    private static void CheckAttemptErrors(BallCsvLoader loader, CsvThrowLoader controller)
    {
        string id = "synthetic_trial_001_attempt_001";
        string folder = Path.GetFullPath(Path.Combine(Output, "fixtures", id));
        Directory.CreateDirectory(folder);
        // Only synthetic fixture files are written, always under project Temp.
        foreach (string existing in Directory.GetFiles(folder)) File.Delete(existing);
        ExpectFailure(() => loader.ResolveAttempt(folder), "Missing CSV accepted");
        string c = Path.Combine(folder, id + "_controller.csv"), b = Path.Combine(folder, id + "_ball.csv");
        File.WriteAllText(c, "invalid\n1\n"); File.WriteAllText(b, "invalid\n1\n");
        ExpectFailure(() => loader.ResolveAttempt(folder), "Missing metadata accepted");
        string meta = Path.Combine(folder, "trial_metadata.json");
        string json = "{\"sessionId\":\"synthetic\",\"iteration\":1,\"attempt\":1,\"throwMode\":\"Baseline\",\"outcome\":\"impact\",\"timestampUtc\":\"2026-10-24T00:00:00Z\",\"unknownFutureField\":\"preserve\"}";
        File.WriteAllText(meta, json);
        Require(loader.ResolveAttempt(folder).MetadataJson == json, "Unknown metadata field discarded");
        ExpectFailure(() => controller.LoadPath(c), "Invalid Controller CSV accepted");
        ExpectFailure(() => loader.Load(b), "Invalid Ball CSV accepted");
        File.WriteAllText(meta, json.Replace("\"attempt\":1", "\"attempt\":2"));
        ExpectFailure(() => loader.ResolveAttempt(folder), "Mismatched metadata accepted");
        File.WriteAllText(meta, "{bad json");
        ExpectFailure(() => loader.ResolveAttempt(folder), "Malformed metadata accepted");
        File.WriteAllText(meta, json);
        string renamed = Path.Combine(folder, "wrong_trial_001_attempt_001_ball.csv");
        File.Move(b, renamed);
        ExpectFailure(() => loader.ResolveAttempt(folder), "Mismatched CSV IDs accepted");
        File.Move(renamed, b);
        File.WriteAllText(Path.Combine(folder, "extra_ball.csv"), "");
        ExpectFailure(() => loader.ResolveAttempt(folder), "Ambiguous CSV selection accepted");
    }

    public static void RunPlayMode()
    {
        Run();
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        ticks = 0;
        deadline = EditorApplication.timeSinceStartup + 90;
        EditorApplication.update += CheckPlay;
    }

    private static void CheckPlay()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new Exception("Replay Play Mode check timed out")); return; }
        if (!Application.isPlaying || ++ticks < 5) return;
        try
        {
            var manager = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
            if (manager != null && manager.Baseline == null) manager.LoadBaseline();
            Require(manager != null && manager.Baseline != null && manager.LoadedAttempt == null, "Legacy sample failed to load");
            Require(manager.Baseline.Segments.Count == 2, "Legacy Baseline segmentation changed");
            ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(manager);
            ThrowEvaluationPlayModeChecks.ValidateBallPlayback();
            ThrowEvaluationPlayModeChecks.ValidateOutcomePresentation(manager);
            string root = Path.Combine(Application.persistentDataPath, "ThrowTelemetry");
            var folders = Directory.GetDirectories(root).Where(p => File.Exists(Path.Combine(p, "trial_metadata.json"))).OrderBy(p => p).ToArray();
            foreach (string folder in folders)
            {
                manager.attemptFolderPath = folder;
                manager.LoadBaseline();
                Require(manager.LoadedAttempt?.FolderPath == Path.GetFullPath(folder) && manager.ReplayInputReport?.Complete == true, "Attempt failed to load");
                Require(manager.Proposed == null && manager.Reference == null && !manager.Running, "Input load ran an algorithm/kept old results");
                Require(manager.visualizer.GetComponentsInChildren<LineRenderer>().Length == 1, "Attempt Baseline visualization missing");
                Require(manager.proposedAlgorithm is ProposedCThrowAlgorithm cAlgorithm && cAlgorithm.PostReleaseFrames == 0, "Evaluation Algorithm C / zero-frame setting missing");
                manager.PlaybackResults();
                // Playback begins with a fresh report; advance through the loaded stream without a wall-clock wait.
                double end = manager.ballLoader.Load(manager.LoadedBallPath).Samples.Last().time;
                typeof(ThrowEvaluationManager).GetMethod("AdvanceRecordedInputs", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(manager, new object[] { end + 0.1 });
                Require(manager.ReplayInputReport.Complete && manager.ReplayInputReport.appliedHeld > 0, "Playback did not feed History");
                manager.ShowAll();
                Require(manager.ProposedRun == null && !manager.ballRecorder.IsRecording, "Playback started an algorithm/Proposed recording");
            }
            manager.attemptFolderPath = "";
            manager.LoadBaseline();
            Require(manager.LoadedAttempt == null && manager.ReplayInputReport == null && manager.replayAdapter.InputReport == null
                && manager.history.Count == 0 && manager.Baseline.Segments.Count == 2, "Return to legacy left stale Attempt state");
            Debug.Log($"[Replay Input PlayMode] PASS: legacy Baseline, playback/markers/camera checks, {folders.Length} repeated Attempt loads, input replay, no algorithm/recorder, return to legacy.");
            File.AppendAllText(ReportFile, $"\nPlay Mode assertions: PASS. Legacy Baseline/marker/playback/camera checks, {folders.Length} repeated Attempt loads, History replay without algorithm/Recorder, and return to legacy. Headless checks do not verify rendered appearance or XR hardware.\n");
            Finish(null);
        }
        catch (Exception e) { Finish(e); }
    }

    private static string Hash(string path)
    {
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream));
    }
    private static void Require(bool value, string message) { if (!value) throw new Exception("[Replay Input Checks] " + message); }
    private static void ExpectFailure(Action action, string message)
    {
        try { action(); }
        catch (Exception e) when (e is IOException || e is InvalidDataException || e is ArgumentException) { return; }
        throw new Exception("[Replay Input Checks] " + message);
    }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= CheckPlay;
        SessionState.SetBool(Pending, false);
        if (error != null) Debug.LogException(error);
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
