using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class ThrowEvaluationSceneBuilder
{
    public const string ScenePath = "Assets/Scenes/ThrowEvaluation.unity";

    [MenuItem("Throw Research/Create Evaluation Scene From Capture")]
    public static void CreateScene()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        Scene capture = EditorSceneManager.OpenScene("Assets/Scenes/TestMode.unity", OpenSceneMode.Single);
        Scene evaluation = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(evaluation);
        var roots = capture.GetRootGameObjects();
        GameObject Copy(string name)
        {
            var source = roots.Single(r => r.name == name);
            var clone = UnityEngine.Object.Instantiate(source);
            clone.name = name;
            SceneManager.MoveGameObjectToScene(clone, evaluation);
            return clone;
        }

        var ballObject = Copy("Ball");
        var sourceBall = roots.Single(r => r.name == "Ball");
        var ball = ballObject.GetComponent<ThrowBall>();
        var recorder = ballObject.GetComponent<BallTelemetryRecorder>();
        var recorderSettings = new SerializedObject(recorder);
        recorderSettings.FindProperty("trialManager").objectReferenceValue = null;
        recorderSettings.ApplyModifiedPropertiesWithoutUndo();
        var logger = ballObject.GetComponent<BaselineBallLogger>();
        if (logger != null) UnityEngine.Object.DestroyImmediate(logger);
        ballObject.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>().enabled = false;
        var floor = Copy("Plane");
        var cube = Copy("Cube");
        Copy("Directional Light");

        var root = new GameObject("Throw Evaluation");
        var manager = root.AddComponent<ThrowEvaluationManager>();
        manager.loadBaselineOnStart = false;
        manager.controllerLoader = root.AddComponent<CsvThrowLoader>();
        manager.ballLoader = root.AddComponent<BallCsvLoader>();
        manager.replayAdapter = root.AddComponent<ControllerReplayAdapter>();
        manager.history = root.AddComponent<ThrowMotionHistory>();
        var baselinePolicy = root.AddComponent<XriBaselineThrowAlgorithm>();
        var policySettings = new SerializedObject(baselinePolicy);
        policySettings.FindProperty("releaseRule").enumValueIndex = (int)BaselineReleaseRule.GripReleased;
        policySettings.ApplyModifiedPropertiesWithoutUndo();
        var b = root.AddComponent<ProposedBThrowAlgorithm>();
        b.Configure(baselinePolicy);
        manager.proposedAlgorithm = b;
        manager.visualizer = root.AddComponent<BallTrajectoryVisualizer>();
        manager.ball = ball;
        manager.ballRecorder = recorder;
        manager.physicsEnvironment = new[] { floor, cube };

        var cameraObject = new GameObject("Evaluation Camera");
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        manager.evaluationCamera = camera;
        cameraObject.AddComponent<AudioListener>();
        ThrowEvaluationManager.FrameSideCamera(camera, new Bounds(new Vector3(-1.3f, 1, -2.8f), new Vector3(1.4f, 2, 3.8f)), Vector3.back, 16f / 9f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.035f, 0.045f, 0.07f);

        // Exact copies, not manually recreated approximations.
        Require(ballObject.transform.localScale == sourceBall.transform.localScale, "Ball scale mismatch");
        var sourceRb = sourceBall.GetComponent<Rigidbody>();
        var rb = ballObject.GetComponent<Rigidbody>();
        Require(rb.mass == sourceRb.mass && rb.linearDamping == sourceRb.linearDamping && rb.angularDamping == sourceRb.angularDamping && rb.useGravity == sourceRb.useGravity && rb.isKinematic == sourceRb.isKinematic && rb.constraints == sourceRb.constraints && rb.interpolation == sourceRb.interpolation && rb.collisionDetectionMode == sourceRb.collisionDetectionMode, "Rigidbody mismatch");
        var sourceCollider = sourceBall.GetComponentInChildren<SphereCollider>();
        var collider = ballObject.GetComponentInChildren<SphereCollider>();
        Require(collider.radius == sourceCollider.radius && collider.center == sourceCollider.center && collider.sharedMaterial == sourceCollider.sharedMaterial && collider.gameObject.layer == sourceCollider.gameObject.layer, "Collider mismatch");
        EditorSceneManager.SaveScene(evaluation, ScenePath);
        EditorSceneManager.CloseScene(capture, true);
        Debug.Log("[Evaluation Checks] Created " + ScenePath + " from unchanged Capture physics objects.");
    }

    // Batch entry point: compile, build the scene, and run contract checks.
    public static void CreateAndValidate()
    {
        CreateScene();
        var root = SceneManager.GetActiveScene().GetRootGameObjects().Single(r => r.name == "Throw Evaluation");
        var manager = root.GetComponent<ThrowEvaluationManager>();
        var baseline = manager.ballLoader.Load(Path.GetFullPath(manager.baselineCsvPath));
        Require(baseline.Samples.Count == 375 && baseline.Segments.Count == 2, "Sample segmentation mismatch");
        Require(baseline.Segments[0].EndedByRegrab && !baseline.Segments[0].Impact.HasValue, "First flight must end on regrab");
        Require(baseline.Segments[1].Impact.HasValue, "Second flight must end on impact");
        var controller = manager.controllerLoader.LoadPath(Path.GetFullPath(manager.controllerCsvPath));
        Require(controller.Samples.Count == 672 && controller.Samples.All(s => !s.xriSelect), "Controller sample contract mismatch");
        var history = manager.history;
        history.BeginReplay();
        history.AppendReplaySample(new ThrowMotionSample { time = 1 });
        history.AppendReplaySample(new ThrowMotionSample { time = 1.1 });
        Require(history.Count == 2 && history.Latest.time == 1.1 && history.Samples.All(s => s.time <= 1.1), "History leaked future samples");
        bool rejected = false;
        try { history.AppendReplaySample(new ThrowMotionSample { time = 1.05 }); }
        catch (ArgumentException) { rejected = true; }
        Require(rejected && history.Count == 2, "History accepted reverse time");
        history.AppendReplaySample(new ThrowMotionSample { time = 1.5 });
        Require(history.Count == 1, "History time-window eviction failed");
        history.End();
        history.BeginReplay();
        Require(history.Count == 0, "Replay reset failed");
        var backtrackCheck = new GameObject("Backtrack contract check");
        var algorithm = (IThrowAlgorithm)backtrackCheck.AddComponent<TestBacktrackThrowAlgorithm>();
        algorithm.BeginThrow();
        history.AppendReplaySample(new ThrowMotionSample { time = 2, grip = 1, trigger = 1, ballPosition = Vector3.up, ballRotation = Quaternion.identity, handVelocity = Vector3.forward });
        Require(!algorithm.TryDecide(history, out _), "Algorithm released before input condition");
        history.AppendReplaySample(new ThrowMotionSample { time = 2.05, grip = 0, trigger = 0, ballPosition = Vector3.right, ballRotation = Quaternion.identity, handVelocity = Vector3.left });
        Require(algorithm.TryDecide(history, out var backtrack) && backtrack.executionType == ThrowExecutionType.OverrideState && backtrack.state.position == Vector3.up && backtrack.state.velocity == Vector3.forward, "Existing algorithm did not consume causal history/backtrack state");
        algorithm.EndThrow();
        UnityEngine.Object.DestroyImmediate(backtrackCheck);
        history.End();
        manager.replayAdapter.BeginAlgorithmReplay(history, 0);
        var supplied = new ProposedReplayResult();
        Require(!manager.replayAdapter.FeedAlgorithmReplay(controller.Samples[0], null, history, supplied)
            && history.Count == 0, "Unheld legacy input must not be repaired");
        manager.replayAdapter.EndAlgorithmReplay();
        history.End();

        // Known synthetic state is a contract check only, never a trial result.
        var temporary = new GameObject("Launch Contract Check");
        var testBall = temporary.AddComponent<ThrowBall>();
        var testRecorder = temporary.AddComponent<BallTelemetryRecorder>();
        // Awake is not called by AddComponent in Edit Mode.
        typeof(ThrowBall).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(testBall, null);
        typeof(BallTelemetryRecorder).GetMethod("Awake", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(testRecorder, null);
        testRecorder.BeginReplayTrial("contract_check", Path.GetFullPath(Path.Combine("Temp/EvaluationContractChecks", Guid.NewGuid().ToString("N"))));
        testRecorder.SetReplayClock(10, 0, 0);
        var state = new ThrowState(new Vector3(1, 2, 3), Quaternion.identity, new Vector3(2, 3, 4), Vector3.one);
        testBall.ExecuteReplayThrow(ThrowDecision.Override(state));
        testRecorder.RecordReplayRelease();
        var launch = testRecorder.GetTrajectory().Samples[0];
        Require(launch.releaseEvent && !launch.isHeld && launch.position == state.position && launch.velocity == state.velocity, $"First flight sample differs from ThrowState: p={launch.position}, v={launch.velocity}, held={launch.isHeld}, release={launch.releaseEvent}");
        testRecorder.EndTrial();
        Require(Path.GetFileName(testRecorder.LastSavedPath) == "contract_check_proposed_ball.csv", "Proposed filename mismatch");
        Require(File.ReadLines(testRecorder.LastSavedPath).First() == EvaluationCsv.BallHeader, "Export header mismatch");
        var exported = manager.ballLoader.Load(testRecorder.LastSavedPath);
        Require(exported.Samples.Count == 1 && exported.Segments.Count == 1 && exported.Samples[0].position == state.position, "Export round trip failed");
        UnityEngine.Object.DestroyImmediate(temporary);
        Debug.Log("[Evaluation Checks] PASS: schemas, two flight segments, future exclusion, timestamp rejection, history reset, Controller-only initial selection guard, atomic launch telemetry, Proposed filename and CSV round trip. Synthetic fixture exported only under Temp/EvaluationContractChecks, never as a research trial.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("[Evaluation Checks] " + message);
    }
}
