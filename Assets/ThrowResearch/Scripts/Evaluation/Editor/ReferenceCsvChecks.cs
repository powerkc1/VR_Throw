using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Real input is supplied as -referenceCsv <path>. Copies below are validation
// fixtures only; no generated research Reference, algorithm run or physics simulation.
public static class ReferenceCsvChecks
{
    private const string Pending = "ReferenceCsvChecks.Pending";
    private const string PathKey = "ReferenceCsvChecks.Path";
    private const string Report = "Reference_3A_Native_Report.md";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int ticks;
    private static double deadline;

    public static void Run()
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, "-referenceCsv");
        Require(index >= 0 && index + 1 < args.Length, "Supply -referenceCsv <actual CSV path>");
        SessionState.SetString(PathKey, Path.GetFullPath(args[index + 1]));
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
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new Exception("Reference check timeout")); return; }
        if (!Application.isPlaying || ++ticks < 8) return;
        try
        {
            var manager = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
            var ui = manager.GameView;
            Require(!ui.EvaluationDetailsExpanded, "Evaluation details not collapsed initially");
            Require(EvaluationGameView.LowerError(0.625,0.872)==-1 && EvaluationGameView.LowerError(0.799,0.700)==1,
                "Error emphasis does not follow smaller value");
            Require(EvaluationGameView.LowerError(0.6251,0.6252)==0 && EvaluationGameView.LowerError(null,1)==0
                && EvaluationGameView.LowerError(1,null)==0 && EvaluationGameView.MetricText(null)=="N/A", "Equal/unavailable scores highlighted");
            foreach(var size in new[] { new Vector2(640,480),new Vector2(1280,720),new Vector2(1920,1080) })
            {
                Rect closed=EvaluationGameView.EvaluationRect(size.x,size.y,false),open=EvaluationGameView.EvaluationRect(size.x,size.y,true);
                Require(closed.xMin>=0 && closed.xMax<=size.x && closed.yMin>=EvaluationGameView.LegendRect(size.x,size.y).yMax,
                    "Evaluation panel outside right-side layout");
                Require(open.height>closed.height && open.yMax<size.y && open.x==closed.x,"Expanded panel geometry invalid");
            }
            Rect currentPanel=EvaluationGameView.EvaluationRect(Screen.width,Screen.height,false);
            Require(ui.BlocksPointer(new Vector2(currentPanel.center.x,Screen.height-currentPanel.center.y)),"Evaluation panel did not block camera pointer");
            string referencePath = SessionState.GetString(PathKey, "");
            string inputRoot = Path.Combine(Application.persistentDataPath, "ThrowTelemetry");
            string proposedRoot = Path.Combine(Application.persistentDataPath, "ProposedTelemetry");
            var files = Directory.GetFiles(inputRoot, "*", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(proposedRoot)).Append(referencePath).ToDictionary(p => p, Hash);
            var folders = Directory.GetDirectories(inputRoot).Select(Path.GetFullPath).OrderBy(p => p).ToArray();
            Require(folders.Length == 10, "Expected exactly ten supplied Attempts");
            var reference = manager.ballLoader.LoadReference(referencePath, out string hash);
            Require(hash == "76608fbc2958e70deff9366470d65db5b54d4f591c5123724d243206b8edb9c7", "Unexpected real Reference hash");
            Require(reference.Samples.Count == 55 && reference.Samples.Count(s => s.releaseEvent) == 1
                && reference.Samples.Count(s => s.impactEvent) == 1 && reference.Samples.All(s => !s.isHeld), "Real Reference schema/events differ");
            Vector3 ballPosition = manager.ball.Rigidbody.position;
            ui.ReferenceCsvPath = "\"" + referencePath + "\"";
            ui.CommitReferencePath();
            Require(manager.Reference != null && manager.ReferenceReady && !manager.ReferenceVisible
                && manager.ReferenceMatchesAttempt == null, "Reference-first load/default OFF failed");
            Require(manager.Evaluation.Baseline.Rmse == null, "Evaluation without verified Attempt");
            var log = new StringBuilder("# Reference 3-A native verification\n\n");
            log.AppendLine($"Actual Reference: {referencePath}\n\nSHA-256: {hash}\n\nSamples: 55; release=1; impact=1; held=0; duration={BallTrajectoryVisualizer.DisplayFlightDuration(reference):R}s.\n");
            log.AppendLine("|Attempt|metadata SHA-256 match|Active lines|Proposed impact|Static Reference during replay|\n|---|---|---:|---|---|");
            for (int i = 0; i < folders.Length; i++)
            {
                ui.FolderPath = folders[i]; ui.Load();
                Require(manager.ReferenceMatchesAttempt == true && manager.ReferenceSha256 == hash, "Attempt association failed");
                Require(manager.LoadedAttempt.Metadata.referenceSha256 == hash, "Metadata was assumed rather than checked");
                Require(manager.ProposedRun == null && !manager.Running && !manager.ballRecorder.IsRecording, "Reference caused algorithm/physics/CSV execution");
                Require(manager.Evaluation.Baseline.Rmse.HasValue && manager.Evaluation.Proposed.Rmse.HasValue, "Manager evaluation refresh failed");
                var unchangedScore = manager.Evaluation;
                ui.ToggleEvaluationDetails();
                Require(ui.EvaluationDetailsExpanded && ReferenceEquals(unchangedScore,manager.Evaluation),"Details toggle recalculated metrics");
                ui.ToggleEvaluationDetails();
                if (!manager.ReferenceVisible) ui.ToggleReference();
                Require(ReferenceEquals(unchangedScore, manager.Evaluation), "Reference ON recalculated scores");
                Require(manager.ReferenceVisible && manager.visualizer.GetComponentsInChildren<LineRenderer>().Length == 3, "Three simultaneous paths missing");
                var root = manager.visualizer.transform.Find("Reference Flight 1");
                var line = root.GetComponent<LineRenderer>();
                Require(line.positionCount == 55 && line.GetPosition(0) == reference.Samples[0].position
                    && line.GetPosition(54) == reference.Samples[54].position, "Reference positions moved/trimmed");
                Require(root.Find("Release").position == reference.Samples[0].position, "Reference release marker moved");
                var impact = root.Find("Impact");
                Require(Vector3.Distance(impact.position, reference.Samples[54].impactPosition) < 0.00001f, "Actual Reference Floor impact anchor changed");
                Require(impact.GetComponent<Collider>() == null && impact.GetComponent<Rigidbody>() == null
                    && impact.GetComponent<MeshFilter>().sharedMesh.subMeshCount == 2, "Reference marker not a display-only ring/X");
                // LineRenderer stores its vertex colors at Color32 precision.
                Require(Vector4.Distance(line.startColor, manager.visualizer.referenceColor) < 0.01f && manager.visualizer.referenceColor.b > manager.visualizer.referenceColor.g,
                    "Reference color not purple");
                bool incomplete = i == 3 || i == 7;
                Transform proposed = manager.visualizer.transform.Find("Proposed Flight 1");
                Transform proposedImpact = proposed.Find("Impact");
                Require(proposedImpact != null && proposedImpact.gameObject.activeInHierarchy
                    && proposed.GetComponent<LineRenderer>().textureMode == LineTextureMode.Stretch
                    && (manager.Proposed.EstimatedImpactDetails != null) == incomplete, "Proposed outcome presentation regression");

                manager.PlaybackResults();
                Require(double.IsPositiveInfinity(manager.visualizer.DisplayTime("Reference"))
                    && line.positionCount == 55 && impact.gameObject.activeInHierarchy, "Replay trimmed static Reference");
                Require(!manager.visualizer.transform.Find("Reference Playback Ball").gameObject.activeInHierarchy,
                    "Reference spawned a moving playback Ball");
                double start = manager.visualizer.DisplayTime("Baseline");
                ui.ToggleReference();
                manager.PlaybackResults();
                Require(manager.visualizer.DisplayTime("Baseline") == start, "Reference changed replay start");
                ui.ToggleReference();
                double baselineRelease = BallTrajectoryVisualizer.DisplayReleaseTime(manager.Baseline);
                Advance(manager, baselineRelease + 0.2);
                Require(double.IsPositiveInfinity(manager.visualizer.DisplayTime("Reference"))
                    && line.positionCount == 55 && impact.gameObject.activeInHierarchy, "Reference followed playback clock");
                int baseCount = manager.visualizer.transform.Find("Baseline Flight 1").GetComponent<LineRenderer>().positionCount;
                double baseTime = manager.visualizer.DisplayTime("Baseline");
                ui.ToggleReference();
                Require(!root.gameObject.activeInHierarchy && manager.visualizer.transform.Find("Baseline Flight 1").GetComponent<LineRenderer>().positionCount == baseCount,
                    "Reference OFF affected Baseline");
                ui.ToggleReference();
                Require(manager.visualizer.DisplayTime("Baseline") == baseTime
                    && manager.visualizer.transform.Find("Baseline Flight 1").GetComponent<LineRenderer>().positionCount == baseCount
                    && line.positionCount == 55 && impact.gameObject.activeInHierarchy, "Reference ON restarted replay or trimmed target");
                double end = Math.Max(manager.Baseline.Samples.Last().time, manager.Proposed.Samples.Last().time);
                Advance(manager, end);
                Require(double.IsPositiveInfinity(manager.visualizer.DisplayTime("Baseline")), "Reference extended replay duration");
                Require(root.gameObject.activeInHierarchy && impact.gameObject.activeInHierarchy && line.positionCount == 55, "Final static Reference missing");
                log.AppendLine($"|{i + 1:000}|true|3|true|true|");
            }
            Require(manager.ball.Rigidbody.position == ballPosition, "Reference workflow moved physics Ball");
            var floor = manager.physicsEnvironment.Single(o => o.GetComponent<MeshCollider>() != null).GetComponent<MeshCollider>();
            Vector3 contact = reference.Samples[54].impactPosition;
            Require(contact.x >= floor.bounds.min.x && contact.x <= floor.bounds.max.x && contact.z >= floor.bounds.min.z && contact.z <= floor.bounds.max.z
                && Math.Abs(contact.y - floor.transform.position.y) < 1e-6, "Reference contact conflicts with copied Floor");
            log.AppendLine($"\nWorld-coordinate evidence: release={reference.Samples[0].position:F6}, impact={contact:F6}, Floor bounds={floor.bounds}. Contact is on the copied floor, within X/Z range. No transform correction applied; identical session origin is not proven by these CSVs alone.\n");

            var baseline = manager.Baseline; var savedProposed = manager.Proposed;
            string fixtures = Path.GetFullPath(Path.Combine("RF", Guid.NewGuid().ToString("N").Substring(0, 8)));
            Directory.CreateDirectory(fixtures);
            ui.ReferenceCsvPath = Path.Combine(fixtures, "missing.csv");
            Require(manager.Reference == null && !manager.ReferenceVisible, "Editing path left stale Reference visible");
            Require(manager.Evaluation.Baseline.Rmse == null, "Path edit left stale evaluation");
            ui.CommitReferencePath();
            Require(manager.Reference == null && ReferenceEquals(manager.Baseline, baseline) && ReferenceEquals(manager.Proposed, savedProposed), "Bad Reference disturbed outcomes");
            ui.ReferenceCsvPath = referencePath;
            typeof(EvaluationGameView).GetField("referenceLoadAt", Private).SetValue(ui, -1d);
            typeof(EvaluationGameView).GetMethod("Update", Private).Invoke(ui, null);
            Require(manager.ReferenceReady, "Debounced Reference load failed");
            ui.ToggleReference(); ui.ClearPath(true);
            Require(manager.Reference == null && !manager.ReferenceVisible && ui.PathFieldFocused, "Reference X did not clear data/visibility/focus");
            ui.ReleasePathFocus();

            string[] originalLines = File.ReadAllLines(referencePath);
            string OtherCsv(Action<string[]> mutate, string name)
            {
                var lines = (string[])originalLines.Clone(); mutate(lines);
                string file = Path.Combine(fixtures, name + ".csv"); File.WriteAllLines(file, lines); return file;
            }
            void Cell(string[] lines, int row, int col, string value) { var cells = lines[row].Split(','); cells[col] = value; lines[row] = string.Join(",", cells); }
            var invalid = new[] {
                OtherCsv(l => Cell(l, 1, 18, "0"), "no-release"), OtherCsv(l => Cell(l, 2, 18, "1"), "duplicate-release"),
                OtherCsv(l => Cell(l, l.Length-1, 19, "0"), "no-impact"), OtherCsv(l => Cell(l, 3, 17, "1"), "held"),
                OtherCsv(l => Cell(l, 3, 0, "1"), "backward-time"), OtherCsv(l => Cell(l, 2, 4, "NaN"), "nan"),
                OtherCsv(l => l[0] = "wrong,header", "header") };
            foreach (string file in invalid)
            {
                ui.ReferenceCsvPath = file; ui.CommitReferencePath();
                Require(manager.Reference == null && !manager.ReferenceReady && !manager.ReferenceVisible, "Invalid CSV accepted: " + file);
            }
            string different = OtherCsv(l => Cell(l, 2, 11, "0.01"), "valid-but-wrong-hash");
            ui.ReferenceCsvPath = different; ui.CommitReferencePath();
            Require(manager.Reference != null && manager.ReferenceMatchesAttempt == false && !manager.ReferenceReady, "Hash mismatch classified as normal correspondence");
            Require(manager.Evaluation.Baseline.Rmse == null, "Hash mismatch evaluated");
            ui.ToggleReference(); Require(!manager.ReferenceVisible, "Mismatched Reference could be enabled");

            ui.ReferenceCsvPath = referencePath; ui.CommitReferencePath(); ui.ToggleReference();
            var actual = manager.ballLoader.ResolveAttempt(folders[0]);
            // Short fixture IDs avoid Windows' legacy 260-character path limit in a nested test project.
            string fixtureSession = "refcheck_" + Guid.NewGuid().ToString("N").Substring(0, 8);
            string fixtureId = fixtureSession + "_trial_001_attempt_001";
            string mismatchFolder = Path.Combine(fixtures, fixtureId); Directory.CreateDirectory(mismatchFolder);
            File.Copy(actual.ControllerPath, Path.Combine(mismatchFolder, fixtureId + "_controller.csv"));
            File.Copy(actual.BallPath, Path.Combine(mismatchFolder, fixtureId + "_ball.csv"));
            var meta = JsonUtility.FromJson<EvaluationTrialMetadata>(actual.MetadataJson);
            meta.sessionId = fixtureSession;
            meta.referenceSha256 = new string('0', 64);
            File.WriteAllText(Path.Combine(mismatchFolder, "trial_metadata.json"), JsonUtility.ToJson(meta));
            string fixtureResults = Path.Combine(fixtures, "results"); Directory.CreateDirectory(fixtureResults);
            File.Copy(Path.Combine(proposedRoot, actual.TrialId + "_proposed_ball.csv"), Path.Combine(fixtureResults, fixtureId + "_proposed_ball.csv"));
            typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride", Private).SetValue(manager, fixtureResults);
            ui.FolderPath = mismatchFolder; ui.Load();
            Require(manager.ReferenceMatchesAttempt == false && !manager.ReferenceVisible && manager.Baseline != null && manager.Proposed != null,
                "Attempt switch left old verified Reference visible");
            Require(manager.Evaluation.Baseline.Rmse == null, "Attempt mismatch left stale evaluation");
            typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride", Private).SetValue(manager, null);
            ui.FolderPath = folders[0]; ui.Load();
            Require(manager.ReferenceMatchesAttempt == true && manager.ReferenceReady && !manager.ReferenceVisible, "Association did not recover on matching Attempt");
            Require(manager.Evaluation.Baseline.Rmse.HasValue, "Evaluation failed to recover");

            manager.FreeCamera.Navigate(new Vector2(25, -5), Vector3.forward, false, 0.1f);
            var cameraPose = new Pose(manager.evaluationCamera.transform.position, manager.evaluationCamera.transform.rotation);
            ui.ToggleReference();
            typeof(ThrowEvaluationManager).GetMethod("LateUpdate", Private).Invoke(manager, null);
            Require(manager.evaluationCamera.transform.position == cameraPose.position && manager.evaluationCamera.transform.rotation == cameraPose.rotation, "Reference reset manual camera");
            foreach (var file in files) Require(Hash(file.Key) == file.Value, "Original data changed: " + file.Key);
            log.AppendLine("PASS: real data schema/events/hash; all 10 metadata checked; Reference-first and Attempt switching; matching/mismatching association; three paths/markers; ON/OFF; static Reference throughout replay; ON/OFF preserves replay time; unchanged replay start/end; no moving Reference Ball; path edit/X/debounce; bad format, flags, NaN, order and hash; no algorithm/physics run; manual camera; original file hashes. Headless Game pixels, OS input, XR and Player build are unverified.\n");
            File.WriteAllText(Report, log.ToString()); Finish(null);
        }
        catch (Exception error) { File.WriteAllText(Report, error.ToString()); Finish(error); }
    }

    private static void Advance(ThrowEvaluationManager m, double time) => typeof(ThrowEvaluationManager).GetMethod("AdvanceResultPlayback", Private).Invoke(m, new object[] { time });
    private static string Hash(string path) { using var sha = SHA256.Create(); using var file = File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
    private static void Require(bool condition, string reason) { if (!condition) throw new Exception("[Reference Checks] " + reason); }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Check; SessionState.SetBool(Pending, false);
        if (error != null) Debug.LogException(error); else Debug.Log("[Reference Checks] PASS");
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
