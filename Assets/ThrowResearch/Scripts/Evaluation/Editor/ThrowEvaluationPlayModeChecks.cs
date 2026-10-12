using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Headless synthetic integration checks. Never substitutes data for a research trial.
public static class ThrowEvaluationPlayModeChecks
{
    private const string Pending = "ThrowEvaluation.PlayModeChecks";
    private static int ticks;
    private static double deadline;

    public static void Run()
    {
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 60;
        EditorApplication.update += Check;
    }

    private static void Check()
    {
        if (EditorApplication.timeSinceStartup > deadline)
        {
            Complete(new Exception("Play Mode checks timed out."));
            return;
        }
        if (!EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode && !Application.isPlaying) return;
        if (++ticks < 5) return;
        try
        {
            var manager = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
            Require(manager != null && manager.Baseline != null && manager.Baseline.Segments.Count == 2, "Baseline did not initialize in Play Mode");
            Require(!manager.Running && manager.Proposed == null, "Default scene manufactured Proposed output");
            Require(manager.ball.Rigidbody.position == new Vector3(-1.207f, 1.075f, -1.376f), "Ball advanced while only displaying Baseline");
            var localPhysics = manager.ball.gameObject.scene.GetPhysicsScene();
            Require(localPhysics.IsValid() && localPhysics != Physics.defaultPhysicsScene, "Ball not isolated from default physics");
            Require(manager.visualizer.GetComponentsInChildren<LineRenderer>(true).Length == 2, "Baseline segment lines missing");
            ValidateCameraPresentation(manager);
            ValidateBallPlayback();
            ValidateOutcomePresentation(manager);

            var recorder = manager.ballRecorder;
            recorder.BeginReplayTrial("synthetic_playmode_contract", Path.GetFullPath("Temp/EvaluationContractChecks"));
            recorder.SetReplayClock(0, 0, Time.frameCount);
            recorder.RecordReplayHeldSample();
            var state = new ThrowState(new Vector3(0, 1, 0), Quaternion.identity, Vector3.zero, Vector3.zero);
            manager.ball.ExecuteReplayThrow(ThrowDecision.Override(state));
            recorder.RecordReplayRelease();
            for (int i = 1; i <= 200 && recorder.IsRecording; i++)
            {
                recorder.SetReplayClock(i * 0.02, i * 0.02, Time.frameCount);
                localPhysics.Simulate(0.02f);
                if (i == 1) Require(Mathf.Abs(manager.ball.Rigidbody.position.y - (1f - 9.81f * 0.02f * 0.02f)) < 0.0001f, "Unexpected gravity integration");
                if (recorder.IsRecording) recorder.RecordReplayPhysicsSample();
            }
            Require(!recorder.IsRecording && !string.IsNullOrEmpty(recorder.LastSavedPath), "Floor impact did not finish/export recording");
            var result = manager.ballLoader.Load(recorder.LastSavedPath);
            Require(result.Segments.Count == 1 && result.Segments[0].Impact.HasValue, "Impact callback not recorded");
            Require(result.Segments[0].Release.position == state.position && result.Segments[0].Release.velocity == state.velocity, "Launch telemetry was not atomic");
            Require(result.Samples.Count(s => s.impactEvent) == 1, "Multiple impact rows");
            Require(File.ReadLines(recorder.LastSavedPath).First() == EvaluationCsv.BallHeader, "Play Mode export schema changed");
            manager.visualizer.SetTrajectory("Proposed", result);
            manager.visualizer.SetVisibleTime(0);
            Require(manager.visualizer.GetComponentsInChildren<LineRenderer>(true).Length == 3, "Proposed visualization missing");
            Debug.Log("[Evaluation PlayMode Checks] PASS: Baseline initialization, segment views, no fabricated default output, local scene isolation, 0.02 gravity integration, atomic release, actual Floor collision callback, CSV round trip, Proposed view. Synthetic fixture only under Temp.");
            Complete(null);
        }
        catch (Exception e) { Complete(e); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("[Evaluation PlayMode Checks] " + message);
    }

    public static void ValidateCameraPresentation(ThrowEvaluationManager manager)
    {
        var expectedCamera = manager.evaluationCamera;
        Require(expectedCamera != null, "Scene camera reference missing");
        var environmentPoses = manager.physicsEnvironment.Select(e => new Pose(e.transform.position, e.transform.rotation)).ToArray();
        manager.evaluationCamera = null; // Regression: older saved scenes had a missing reference.
        manager.SetViewMode(EvaluationViewMode.Side);
        Require(manager.evaluationCamera == expectedCamera && expectedCamera.orthographic, "Side view did not resolve/apply camera immediately");
        var sidePosition = expectedCamera.transform.position;
        var sideRotation = expectedCamera.transform.rotation;
        float sideSize = expectedCamera.orthographicSize;
        manager.AdjustObservationZoom(-2);
        Require(expectedCamera.orthographicSize > sideSize, "Side wheel zoom did not zoom out");
        manager.AdjustObservationZoom(2);
        manager.SetViewMode(EvaluationViewMode.ElevatedDiagonal);
        Require(Vector3.Distance(sidePosition, expectedCamera.transform.position) > 1 && Quaternion.Angle(sideRotation, expectedCamera.transform.rotation) > 10, "Diagonal button did not change camera pose");
        Vector3 diagonalPosition = expectedCamera.transform.position;
        Quaternion diagonalRotation = expectedCamera.transform.rotation;
        manager.AdjustObservationZoom(-2);
        Require(Vector3.Dot(expectedCamera.transform.position - diagonalPosition, expectedCamera.transform.forward) < 0, "Diagonal zoom did not move away");
        Require(Quaternion.Angle(diagonalRotation, expectedCamera.transform.rotation) < 0.01f, "Diagonal zoom changed view direction");
        manager.AdjustObservationZoom(2);
        manager.SetViewMode(EvaluationViewMode.ApproximateUser);
        Require(!expectedCamera.orthographic && expectedCamera.fieldOfView >= manager.userViewFieldOfView && expectedCamera.fieldOfView <= 110, "User view did not apply bounded observation framing");
        Require(Mathf.Abs(Vector3.Dot(expectedCamera.transform.right, Vector3.up)) < 0.0001f, "User camera horizon is tilted relative to floor");
        var userPosition = expectedCamera.transform.position;
        var userRotation = expectedCamera.transform.rotation;
        float userFov = expectedCamera.fieldOfView;
        manager.AdjustObservationZoom(-2);
        Require(expectedCamera.transform.position == userPosition && expectedCamera.transform.rotation == userRotation && expectedCamera.fieldOfView == userFov, "User view must ignore wheel zoom");
        manager.SetViewMode(EvaluationViewMode.Side);
        Require(Vector3.Distance(sidePosition, expectedCamera.transform.position) < 0.001f && Quaternion.Angle(sideRotation, expectedCamera.transform.rotation) < 0.01f, "Returning to side view did not restore framing");
        for (int i = 0; i < environmentPoses.Length; i++)
            Require(manager.physicsEnvironment[i].transform.position == environmentPoses[i].position && manager.physicsEnvironment[i].transform.rotation == environmentPoses[i].rotation, "Camera switch moved a physics object");
        foreach (var size in new[] { new Vector2(1280, 720), new Vector2(1920, 1080), new Vector2(640, 360), new Vector2(480, 360) })
        {
            var top = ThrowEvaluationManager.ControlPanelRect(size.x, size.y);
            var bottom = ThrowEvaluationManager.CameraPanelRect(size.x, size.y);
            Require(top.y < size.y / 2 && bottom.y > top.yMax && bottom.height <= 52, "Top controls / thin bottom bar layout incorrect");
            foreach (var rect in ThrowEvaluationManager.ControlButtonRects(size.x, size.y))
                Require(top.Contains(rect.min) && top.Contains(rect.max), "Original button outside top panel");
            foreach (var rect in ThrowEvaluationManager.CameraButtonRects(size.x, size.y))
                Require(bottom.Contains(rect.min) && bottom.Contains(rect.max), "Camera button outside bottom bar");
            var viewport = ThrowEvaluationManager.ObservationViewportRect(size.x, size.y);
            Require(viewport.y >= 0 && viewport.yMax <= 1 && viewport.height > 0, "Camera viewport outside screen");
        }
    }

    public static void ValidateBallPlayback()
    {
        BallTrajectorySample Row(double time, float x, bool held = false, bool release = false, bool impact = false) =>
            new BallTrajectorySample { time = time, position = new Vector3(x, 2, 3), rotation = Quaternion.identity, isHeld = held, releaseEvent = release, impactEvent = impact };
        var trajectory = new BallTrajectoryData(null, new[] {
            Row(0, 0), Row(1, 1, true), Row(2, 3, true), Row(3, 4, release: true),
            Row(4, 5), Row(5, 50, true), Row(6, 51, release: true), Row(7, 52, impact: true), Row(8, 53) });
        Require(!BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 0.5, out _), "Initial unheld ball must be hidden");
        Require(BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 1.5, out var held) && held.position == new Vector3(2, 2, 3), "Held ball did not use world-space Ball CSV positions");
        Require(BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 2.5, out var beforeRelease) && beforeRelease.position.x == 3, "Playback interpolated across release");
        Require(BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 3.5, out var flight) && flight.position.x == 4.5f, "Flight ball did not follow samples");
        Require(BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 4.5, out var beforeRegrab) && beforeRegrab.position.x == 5, "Playback bridged regrab discontinuity");
        Require(BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 5, out var regrab) && regrab.position.x == 50, "Regrab world pose missing");
        Require(BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 7, out var impact) && impact.position.x == 52, "Impact ball pose missing");
        Require(!BallTrajectoryVisualizer.TryGetPlaybackPose(trajectory, 8, out _), "Idle unheld ball after impact must be hidden");
        Require(trajectory.Segments.Count == 2 && trajectory.Segments[0].EndedByRegrab, "Playback changed flight segmentation");
    }

    public static void ValidateOutcomePresentation(ThrowEvaluationManager manager)
    {
        manager.ShowAll();
        var visualizer = manager.visualizer;
        Require(visualizer.GetComponentsInChildren<LineRenderer>().Length == 1, "Regrab/incomplete flights should not be drawn");
        Transform release = visualizer.GetComponentsInChildren<Transform>().Single(t => t.name == "Release");
        Transform impact = visualizer.GetComponentsInChildren<Transform>().Single(t => t.name == "Impact");
        Color color = release.GetComponent<Renderer>().sharedMaterial.color;
        Require(color.g < visualizer.baselineColor.g && color.b < visualizer.baselineColor.b, "Release marker is not darker");
        float diameter = manager.ball.GetComponent<SphereCollider>().radius * 2 * manager.ball.transform.lossyScale.x;
        Require(Mathf.Abs(impact.lossyScale.x - diameter) < 0.0001f, "Impact sphere size differs from ball");
        var floor = manager.physicsEnvironment.Single(e => e.GetComponent<MeshCollider>() != null && e.layer == LayerMask.NameToLayer("Floor"));
        var floorPlane = new Plane(floor.transform.up, floor.transform.position);
        Require(impact.position == floorPlane.ClosestPointOnPlane(manager.Baseline.Segments[1].Impact.Value.impactPosition), "Impact sphere not half buried at floor contact");
        Require(impact.GetComponent<Collider>() == null || !impact.GetComponent<Collider>().enabled, "Impact marker influences physics");
        Transform playback = visualizer.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Baseline Playback Ball");
        Require(!playback.gameObject.activeInHierarchy, "Ball visible outside playback");
        manager.PlaybackResults();
        visualizer.SetVisibleTime(manager.Baseline.Segments[1].Release.time);
        Require(playback.gameObject.activeInHierarchy, "Playback ball missing during flight");
        visualizer.SetVisibleTime(manager.Baseline.Segments[1].Impact.Value.time);
        Require(!playback.gameObject.activeInHierarchy, "Full playback ball obscures impact hemisphere");
        manager.ShowAll();
        Require(manager.ball.GetComponentsInChildren<Renderer>().All(r => !r.enabled), "Simulation ball must stay hidden");
    }

    private static void Complete(Exception failure)
    {
        EditorApplication.update -= Check;
        SessionState.SetBool(Pending, false);
        if (failure != null) Debug.LogException(failure);
        EditorApplication.Exit(failure == null ? 0 : 1);
    }
}
