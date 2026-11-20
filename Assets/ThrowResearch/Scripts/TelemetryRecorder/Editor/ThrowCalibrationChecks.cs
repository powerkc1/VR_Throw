using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class ThrowCalibrationChecks
{
    private const string Pending = "ThrowResearch.CalibrationChecks";
    private static ThrowTrialManager manager;
    private static ThrowController controller;
    private static ThrowBall ball;
    private static string output;
    private static Vector3 home, peak, release;
    private static int stage, frame;
    private static double deadline;

    [MenuItem("Throw Research/Validate Session Calibration Flow")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open scenes before validation.");
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/CalibrationChecks.result.txt", "RUNNING");
        var sample = new ThrowCalibrationSample();
        sample.Observe(new Vector3(1, 1, 1), 1);
        sample.Observe(new Vector3(2, 3, 4), 2);
        sample.Release(new Vector3(4, 2, 6), 3);
        Require(sample.peakControllerPosition == new Vector3(2, 3, 4) && sample.referenceStartPosition == new Vector3(3, 2.5f, 5), "3D peak/release midpoint incorrect");
        sample.Observe(Vector3.up * 20, 4);
        Require(sample.peakControllerPosition.y == 3, "Post-release peak changed");
        ThrowTrialSceneSetup.RefreshGuidanceFont();
        EditorSceneManager.OpenScene(ThrowTrialSceneSetup.ScenePath);
        var capture = UnityEngine.Object.FindFirstObjectByType<ThrowController>(FindObjectsInactive.Include);
        var settings = new SerializedObject(UnityEngine.Object.FindFirstObjectByType<ThrowTrialManager>());
        settings.FindProperty("calibrateBeforeScenario").boolValue = true;
        settings.FindProperty("referenceLaunchVelocity").vector3Value = new Vector3(0, 3, -8);
        settings.FindProperty("referenceFlightTimeout").floatValue = 8;
        settings.FindProperty("calibrationTarget").vector3Value = new Vector3(5, 0, 5);
        settings.FindProperty("nextTrialDelay").floatValue = 0.15f;
        // Deliberately unusable old CSV path proves calibration startup does not read it.
        settings.FindProperty("referenceCsv").objectReferenceValue = null;
        settings.FindProperty("referenceCsvPath").stringValue = "missing-old-reference.csv";
        var plan = settings.FindProperty("scenario");
        plan.arraySize = 1;
        plan.GetArrayElementAtIndex(0).FindPropertyRelative("algorithm").objectReferenceValue = capture.BaselineAlgorithmBehaviour;
        plan.GetArrayElementAtIndex(0).FindPropertyRelative("repetitions").intValue = 1;
        settings.ApplyModifiedPropertiesWithoutUndo();
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 90;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new Exception("Calibration check timeout at " + stage);
            if (!Application.isPlaying) return;
            if (manager == null) manager = UnityEngine.Object.FindFirstObjectByType<ThrowTrialManager>();
            if (manager == null) return;
            if (manager.Stage == ThrowTrialStage.Error) throw new Exception("Calibration entered Error at " + stage);
            if (stage == 0 && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                Require(manager.IsCalibrating && manager.Reference == null, "Old reference loaded before calibration");
                var display = UnityEngine.Object.FindFirstObjectByType<TrialReferenceDisplay>();
                Require(display.GetComponentInChildren<LineRenderer>().positionCount == 0, "Calibration shows a reference line");
                Require(display.gameObject.activeInHierarchy && display.GetComponentsInChildren<Collider>().Length == 0, "Target missing or physical");
                Require(Vector3.Distance(display.DisplayGroundPoint, new Vector3(5, 0, 5)) < 0.01f, "Initial target not shown");
                foreach (var component in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (component.GetType().Name == "XRInputModalityManager") component.enabled = false;
                controller = UnityEngine.Object.FindFirstObjectByType<ThrowController>(FindObjectsInactive.Include);
                for (var p = controller.transform; p != null; p = p.parent) p.gameObject.SetActive(true);
                ball = controller.Ball;
                home = ball.transform.position;
                var head = new GameObject("Synthetic calibration head").transform;
                head.position = controller.transform.root.position + Vector3.up * 1.6f;
                Set("participantHead", head);
                output = Path.GetFullPath("Temp/CalibrationChecks/" + Guid.NewGuid().ToString("N"));
                Set("validationOutputRoot", output);
                Grab();
                controller.enabled = false;
                Require(manager.TryArmRecording(), "Cannot arm calibration");
                peak = home + new Vector3(0.1f, 1.2f, 0.1f);
                controller.transform.position = peak;
                frame = Time.frameCount;
                stage = 1;
            }
            else if (stage == 1 && Time.frameCount > frame + 2)
            {
                release = home + new Vector3(0.3f, 0.8f, 0.3f);
                controller.transform.position = release;
                ball.ExecuteThrow(controller.Interactor, ThrowDecision.XriNative());
                Require(manager.CalibrationSample.released && Vector3.Distance(manager.CalibrationSample.peakControllerPosition, peak) < 0.001f, "Whole-held peak capture failed");
                Require(Vector3.Distance(manager.CalibrationSample.referenceStartPosition, (peak + release) * 0.5f) < 0.001f, "Release midpoint incorrect");
                frame = Time.frameCount; stage = 2;
            }
            else if (stage == 2 && Time.frameCount > frame + 1) { Drop(); stage = 3; }
            else if (stage == 3 && manager.Stage == ThrowTrialStage.GeneratingReference)
            {
                Require(manager.CompletedTrials == 0, "Calibration counted as scenario trial");
                Require(!manager.Process(controller.Interactor, ball.GrabInteractable), "Grab allowed during reference flight");
                stage = 4;
            }
            else if (stage == 4 && !manager.IsCalibrating && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                Require(manager.CompletedTrials == 0 && manager.Reference != null, "Scenario started without new reference");
                var display = UnityEngine.Object.FindFirstObjectByType<TrialReferenceDisplay>();
                Require(display.GetComponentInChildren<LineRenderer>().positionCount > 1, "Generated reference not shown");
                Require(Vector3.Distance(display.DisplayGroundPoint, manager.Reference.ImpactPosition) < 0.01f, "Target does not follow generated CSV impact");
                Require(Vector3.Distance(display.DisplayGroundPoint, new Vector3(5, 0, 5)) > 1f, "Target stayed at initial calibration position");
                var column = (Transform)typeof(TrialReferenceDisplay).GetField("impactColumn", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(display);
                var area = (Transform)typeof(TrialReferenceDisplay).GetField("impactArea", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(display);
                Require(Vector2.Distance(new Vector2(column.position.x, column.position.z), new Vector2(manager.Reference.ImpactPosition.x, manager.Reference.ImpactPosition.z)) < 0.01f &&
                    Vector2.Distance(new Vector2(area.position.x, area.position.z), new Vector2(manager.Reference.ImpactPosition.x, manager.Reference.ImpactPosition.z)) < 0.01f, "Column/area diverged from CSV impact");
                string session = Directory.GetDirectories(Path.Combine(output, "Trials")).Single();
                string csv = Directory.GetFiles(Path.Combine(session, "Reference"), "*_ball.csv").Single();
                Require(manager.Reference.Source == csv && File.Exists(Path.Combine(session, "Calibration", "attempt_000", "calibration_metadata.json")), "Session reference/calibration storage wrong");
                var row = File.ReadLines(csv).Skip(1).First().Split(',');
                float Read(int i) => float.Parse(row[i], CultureInfo.InvariantCulture);
                Require(Vector3.Distance(new Vector3(Read(4), Read(5), Read(6)), (peak + release) * 0.5f) < 0.001f, "Reference CSV does not start at midpoint");
                Require(Vector3.Distance(new Vector3(Read(11), Read(12), Read(13)), new Vector3(0, 3, -8)) < 0.001f && row[18] == "1", "Inspector launch vector/exact release row not recorded");
                Grab(); Require(manager.TryArmRecording(), "Scenario cannot arm after calibration");
                frame = Time.frameCount; stage = 5;
            }
            else if (stage == 5 && Time.frameCount > frame + 2)
            {
                ball.ExecuteThrow(controller.Interactor, ThrowDecision.XriNative()); frame = Time.frameCount; stage = 6;
            }
            else if (stage == 6 && Time.frameCount > frame + 1) { Drop(); stage = 7; }
            else if (stage == 7 && manager.Stage == ThrowTrialStage.Completed)
            {
                Require(manager.CompletedTrials == 1 && Path.GetFileName(manager.LastOutputFolder) == "attempt_000", "Calibration consumed normal attempt numbers");
                string metadata = File.ReadAllText(Path.Combine(manager.LastOutputFolder, "trial_metadata.json"));
                Require(metadata.Contains(manager.Reference.Sha256), "Trial does not identify generated reference");
                CheckGlyphs();
                Debug.Log("[Calibration Checks] PASS target-only startup, controller peak + 3D release midpoint, real physics reference with Inspector velocity, session CSV+metadata, generated path display and normal scenario attempt_000.");
                Complete(null);
            }
        }
        catch (Exception error) { Complete(error); }
    }

    private static void Grab()
    {
        controller.transform.position = home;
        controller.Interactor.transform.position = home;
        ball.PrepareManagedGrab();
        controller.Interactor.StartManualInteraction((IXRSelectInteractable)ball.GrabInteractable);
        Require(ball.IsHeld, "Synthetic grab failed");
        CheckGlyphs();
    }
    private static void Drop()
    {
        ball.Rigidbody.position = home + Vector3.right * 2 + Vector3.up * 0.3f;
        ball.transform.position = ball.Rigidbody.position;
        ball.Rigidbody.linearVelocity = Vector3.zero;
        Physics.SyncTransforms();
    }
    private static void CheckGlyphs()
    {
        var guidance = UnityEngine.Object.FindFirstObjectByType<TrialParticipantGuidance>();
        var text = guidance.GetComponentInChildren<TMP_Text>();
        foreach (char c in guidance.CurrentMessage) if (!char.IsWhiteSpace(c)) Require(text.font.HasCharacter(c), "Missing glyph " + c);
    }
    private static void Set(string field, object value) => typeof(ThrowTrialManager).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(manager, value);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Complete(Exception error)
    {
        SessionState.SetBool(Pending, false); EditorApplication.update -= Tick;
        File.WriteAllText("Logs/CalibrationChecks.result.txt", error == null ? "PASS" : error.ToString());
        if (error != null) Debug.LogException(error);
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1); else EditorApplication.ExitPlaymode();
    }
}
