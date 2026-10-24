using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class EvaluationGameViewChecks
{
    private const string Pending = "EvaluationGameViewChecks.Pending";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int ticks;
    private static double deadline;
    public static void Run()
    {
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 120;
        EditorApplication.update += Check;
    }
    private static void Check()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new Exception("Game View check timeout")); return; }
        if (!Application.isPlaying || ++ticks < 8) return;
        try
        {
            var manager = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
            Require(manager != null && manager.GameView != null && manager.FreeCamera != null, "Runtime UI/camera not connected");
            Require(manager.Baseline == null && manager.Proposed == null && !manager.ReferenceVisible, "Default Game view did not wait for Load");
            Require(!manager.evaluationCamera.orthographic && manager.evaluationCamera.rect == new Rect(0, 0, 1, 1), "Initial free-view camera wrong");
            var ui = manager.GameView;
            Require(ui.Notices.Count == 0, "Unrequested startup notification");
            ui.FolderPath = "attempt"; ui.ReferenceCsvPath = "reference.csv";
            ui.ClearPath(false);
            Require(ui.FolderPath == "" && ui.ReferenceCsvPath == "reference.csv" && ui.PathFieldFocused, "Attempt X does not clear/focus independently");
            ui.ClearPath(true);
            Require(ui.ReferenceCsvPath == "" && ui.PathFieldFocused, "Reference X does not clear/focus");
            ui.AddNotice("expiry fixture", EvaluationNoticeKind.Information);
            double expiry = ui.Notices.Last().expiresAt;
            ui.ExpireNotices(expiry - 0.001);
            Require(ui.Notices.Count == 1, "Notification expires early");
            ui.ExpireNotices(expiry);
            Require(ui.Notices.Count == 0, "Notification did not expire");
            ui.ReleasePathFocus();
            string dataRoot = Path.Combine(Application.persistentDataPath, "ThrowTelemetry");
            string resultRoot = Path.Combine(Application.persistentDataPath, "ProposedTelemetry");
            var files = Directory.GetFiles(dataRoot, "*", SearchOption.AllDirectories).Concat(Directory.GetFiles(resultRoot)).ToDictionary(p => p, Hash);
            var folders = Directory.GetDirectories(dataRoot).Select(Path.GetFullPath).OrderBy(p => p).ToArray();
            Require(folders.Length == 10, "Expected 10 Attempts");
            for (int i = 0; i < folders.Length; i++)
            {
                ui.FolderPath = i == 0 ? "\"" + folders[i] + "\"" : folders[i];
                ui.Load();
                Require(manager.LoadedAttempt?.FolderPath == folders[i] && manager.Baseline != null && manager.Proposed != null, "Composite Load did not prepare pair");
                Require(!manager.Running && manager.ProposedRun == null && !manager.ballRecorder.IsRecording, "Existing result was re-simulated");
                bool incomplete = i == 3 || i == 7;
                Require(ui.Notices.Any(n => n.kind == EvaluationNoticeKind.Success && n.message.Contains("기존 Proposed")), "Reuse not reported");
                Require(!incomplete || ui.Notices.Any(n => n.kind == EvaluationNoticeKind.Warning && n.message.Contains("impact 미검출")), "Incomplete warning missing");
                manager.PlaybackResults();
                var segment = manager.Proposed.Segments.Single();
                manager.visualizer.SetVisibleTime(segment.Release.time + 0.04);
                Require(manager.visualizer.transform.Find("Proposed Playback Ball").gameObject.activeInHierarchy, "Playback ball missing");
                typeof(ThrowEvaluationManager).GetMethod("AdvanceResultPlayback", Private).Invoke(manager, new object[] { double.PositiveInfinity });
                Require(!(bool)typeof(ThrowEvaluationManager).GetField("resultPlayback", Private).GetValue(manager)
                    && ui.Notices.Last().message == "재생 완료.", "Replay did not finish with static results");
                Require(!manager.visualizer.transform.Find("Proposed Playback Ball").gameObject.activeInHierarchy, "Show All shows moving ball");
                Require(!manager.ReferenceVisible && manager.Reference == null, "Load fabricated Reference");
            }

            manager.SetReferenceVisible(true);
            Require(!manager.ReferenceVisible, "Missing Reference can be toggled on");
            manager.SetReference(manager.Baseline); // Display-only fixture; never read as research Reference.
            Require(!manager.ReferenceVisible, "Reference does not default off");
            manager.SetReferenceVisible(true);
            Require(manager.visualizer.transform.Find("Reference Flight 1").gameObject.activeInHierarchy, "Future Reference toggle seam not working");
            manager.SetReferenceVisible(false);
            Require(!manager.visualizer.transform.Find("Reference Flight 1").gameObject.activeInHierarchy, "Reference off leaves trajectory visible");

            var free = manager.FreeCamera;
            var camera = manager.evaluationCamera;
            Vector3 before = camera.transform.position;
            free.Navigate(new Vector2(80, -30), Vector3.forward, false, 0.1f);
            Require(free.HasNavigated && Vector3.Distance(before, camera.transform.position) > 0.1f && !camera.orthographic, "Free navigation did not move camera");
            var manualPose = new Pose(camera.transform.position, camera.transform.rotation);
            typeof(ThrowEvaluationManager).GetField("lastViewAspect", Private).SetValue(manager, -1f);
            manager.LoadBaseline();
            typeof(ThrowEvaluationManager).GetMethod("LateUpdate", Private).Invoke(manager, null);
            Require(camera.transform.position == manualPose.position && camera.transform.rotation == manualPose.rotation, "Loading/refresh snapped manual camera back");
            typeof(EvaluationGameView).GetField("<PathFieldFocused>k__BackingField", Private).SetValue(ui, true);
            free.Navigate(Vector2.one * 200, Vector3.forward, true, 1);
            Require(camera.transform.position == manualPose.position && camera.transform.rotation == manualPose.rotation, "Typing moved camera");
            typeof(EvaluationGameView).GetField("<PathFieldFocused>k__BackingField", Private).SetValue(ui, false);
            free.Navigate(new Vector2(0, 100000), Vector3.zero, false, 0);
            Require(Mathf.Abs(Mathf.DeltaAngle(0, camera.transform.eulerAngles.x)) <= 89.01f && Mathf.Abs(camera.transform.right.y) < 0.0001f, "Pitch limit/horizon broken");
            Rect controls = EvaluationGameView.ControlsRect(Screen.width, Screen.height);
            Require(ui.BlocksPointer(new Vector2(controls.center.x, Screen.height - controls.center.y)), "UI does not block camera capture");

            string freshOutput = Path.GetFullPath(Path.Combine("UV", Guid.NewGuid().ToString("N").Substring(0, 8)));
            typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride", Private).SetValue(manager, freshOutput);
            ui.FolderPath = folders[0]; ui.Load();
            Require(manager.Running, "Load did not start calculation for a new result");
            ui.FolderPath = folders[1]; ui.Load();
            Require(manager.LoadedAttempt.FolderPath == folders[0], "Repeated Load interrupted active calculation");
            typeof(ThrowEvaluationManager).GetMethod("ProcessUntil", Private).Invoke(manager, new object[] { double.PositiveInfinity });
            Require(manager.ProposedRun?.outcome == ProposedReplayOutcome.Success && File.Exists(manager.ProposedRun.outputPath), "Load workflow did not save a new CSV");
            Require(ui.Notices.Any(n => n.kind == EvaluationNoticeKind.Success && n.message.Contains("CSV 생성")), "Save success not reported");
            string newHash = Hash(manager.ProposedRun.outputPath);
            ui.FolderPath = folders[0]; ui.Load();
            Require(!manager.Running && manager.ProposedRun == null && Hash(manager.Proposed.SourcePath) == newHash, "Repeated Load overwrote result");

            string badResult = Path.Combine(freshOutput, new DirectoryInfo(folders[1]).Name + "_proposed_ball.csv");
            File.WriteAllText(badResult, "invalid fixture\n");
            string badHash = Hash(badResult);
            ui.FolderPath = folders[1]; ui.Load();
            Require(!manager.Running && Hash(badResult) == badHash && ui.Notices.Any(n => n.kind == EvaluationNoticeKind.Error), "Corrupt existing CSV overwritten/not reported");
            ui.FolderPath = ""; ui.Load();
            Require(manager.Baseline == null && manager.Proposed == null && ui.Notices.Last().kind == EvaluationNoticeKind.Error, "Empty path accepted/stale data left behind");
            ui.FolderPath = Path.Combine(freshOutput, "missing"); ui.Load();
            Require(manager.Baseline == null && ui.Notices.Any(n => n.kind == EvaluationNoticeKind.Error), "Bad path not reported");
            typeof(ThrowEvaluationManager).GetMethod("StopProposed", Private).Invoke(manager, new object[] {
                ProposedReplayOutcome.InputUnavailable, "알고리즘이 놓기로 결정하기 전에 Controller 기록이 끝났습니다." });
            Require(ui.Notices.Last().message == "Release 판단 0개." && ui.Notices.Last().kind == EvaluationNoticeKind.Information,
                "Zero release outcome not displayed as neutral information");

            manager.attemptFolderPath = ""; manager.LoadBaseline();
            ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(manager);
            ThrowEvaluationPlayModeChecks.ValidateOutcomePresentation(manager);
            foreach (var file in files) Require(Hash(file.Key) == file.Value, "Protected research file changed");
            File.WriteAllText("Evaluation_GameView_Checks.txt", "PASS: initial empty Game view; runtime wiring; independent Attempt/Reference clear-and-focus; notification lifetime boundary; neutral zero-release notice; 10 Attempt Load/reuse; no overwrite; new CSV generation in isolated output; invalid/empty path and corrupt-result reporting; severity notifications; Baseline/Proposed Playback and Show All; Reference OFF/visibility seam; camera movement, pitch/horizon and typed-input blocking; manual camera retained across loads; path/X UI geometry at 480/640/1280/1920 widths; protected original hashes. Headless input seams checked; actual mouse/keyboard clicks, switch appearance and rendered hover behavior require separate verification.\n");
            Finish(null);
        }
        catch (Exception e) { Finish(e); }
    }
    private static string Hash(string path) { using var sha = SHA256.Create(); using var stream = File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(stream)); }
    private static void Require(bool ok, string reason) { if (!ok) throw new Exception("[Game View Checks] " + reason); }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Check;
        SessionState.SetBool(Pending, false);
        if (error != null) { File.WriteAllText("Evaluation_GameView_Checks.txt", error.ToString()); Debug.LogException(error); }
        else Debug.Log("[Game View Checks] PASS");
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
