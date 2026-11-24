using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Edit-mode wiring and deterministic V1 math checks. Does NOT replace
/// Unity Play Mode, XR native detach or Quest 3 arm-motion testing.
/// </summary>
public static class FourWayEditorChecks
{
    private const string ScenePath = "Assets/Scenes/TestMode_2x2.unity";

    [MenuItem("Throw Research/2x2/Validate Scene and Synthetic V1")]
    public static void Run()
    {
        CheckManualConditionMapping();
        CheckV1Synthetic();
        CheckSceneWiring();
        Debug.Log("[2x2 check] PASS: scene, condition mappings, V1 path/arm separation, " +
            "still-arm rejection, correction references and metadata practice mode. " +
            "Unity Play/Quest hardware validation remains necessary.");
    }

    private static void CheckManualConditionMapping()
    {
        foreach (FourWayThrowAlgorithm.Condition condition in Enum.GetValues(typeof(FourWayThrowAlgorithm.Condition)))
        {
            var shortPress = FourWayModeSelector.ConditionAfterPress(condition, 0.499);
            var longPress = FourWayModeSelector.ConditionAfterPress(condition, 0.5);
            Require((int)shortPress == ((int)condition ^ 1), "Short B must toggle only R1");
            Require((int)longPress == ((int)condition ^ 2), "Long B must toggle only V1");
            Require(FourWayModeSelector.ConditionAfterPress(shortPress, 0.1) == condition, "R1 toggle must be reversible");
            Require(FourWayModeSelector.ConditionAfterPress(longPress, 1.0) == condition, "V1 toggle must be reversible");
        }
    }

    private static void CheckV1Synthetic()
    {
        var go = new GameObject("2x2 synthetic V1 validation");
        try
        {
            var history = go.AddComponent<ThrowMotionHistory>();
            var v1 = go.AddComponent<V1InitialVelocityModel>();
            var path = new V1BallPathHistory();
            history.BeginReplay();
            for (int i = 0; i <= 20; i++)
            {
                double t = 20 + i * 0.01;
                var sample = new ThrowMotionSample
                {
                    time = t,
                    handPosition = new Vector3(0, 1.0f, i * 0.03f),
                    handRotation = Quaternion.identity,
                    handAngularVelocity = Vector3.zero,
                    ballPosition = new Vector3(0, 1.0f, i * 0.03f),
                    ballRotation = Quaternion.identity,
                    grip = 0.6f
                };
                history.AppendReplaySample(sample);
                path.Add(t, sample.ballPosition);
            }
            var release = ReleasePointDecision.Success(history.Latest.time, double.NaN,
                history.Latest.ballPosition, Quaternion.identity);
            Require(v1.TryEstimate(history, path, release, out var state, out var error),
                "Moving hand should produce V1 throw: " + error);
            Require(Vector3.Dot(state.velocity.normalized, Vector3.forward) > 0.995f,
                "World ball path should determine direction");
            Require(state.velocity.magnitude > 2.5f && state.velocity.magnitude < 5.5f,
                "Controller pose should determine speed");

            // Direction changes when ball's path is deflected, while ARM speed
            // stays exactly the same (the main independence assertion).
            var deflected = new V1BallPathHistory();
            for (int i = 0; i <= 20; i++)
            {
                var p = path.Points[i];
                deflected.Add(p.time, p.position + new Vector3(i * 0.012f, 0, 0));
            }
            var r2 = ReleasePointDecision.Success(history.Latest.time, double.NaN,
                deflected.Points[20].position, Quaternion.identity);
            Require(v1.TryEstimate(history, deflected, r2, out var change, out error),
                "Deflected ball path should work: " + error);
            Require(change.velocity.x > 0.3f &&
                Mathf.Abs(change.velocity.magnitude - state.velocity.magnitude) < 0.01f,
                "Changing ball path may change direction, not arm-derived speed");

            history.BeginReplay();
            path.Clear();
            for (int i = 0; i <= 20; i++)
            {
                double t = 40 + i * 0.01;
                var sample = new ThrowMotionSample { time = t, handPosition = Vector3.zero,
                    handRotation = Quaternion.identity, ballPosition = new Vector3(0, 0, i * 0.03f),
                    ballRotation = Quaternion.identity };
                history.AppendReplaySample(sample);
                path.Add(t, sample.ballPosition);
            }
            release = ReleasePointDecision.Success(history.Latest.time, double.NaN,
                history.Latest.ballPosition, Quaternion.identity);
            Require(!v1.TryEstimate(history, path, release, out _, out var stoppedReason) &&
                stoppedReason.Contains("arm"),
                "V1 must not invent velocity for a stationary hand");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void CheckSceneWiring()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var all = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
            var combo = all.OfType<FourWayThrowAlgorithm>().Single();
            var selector = all.OfType<FourWayModeSelector>().Single();
            var v1 = all.OfType<V1InitialVelocityModel>().Single();
            var correction = all.OfType<V1FollowThroughCorrector>().Single();
            var r1 = all.OfType<R1VirtualMiddleFingerModel>().Single();
            var visual = all.OfType<R1HeldBallVisual>().Single();
            var baseline = all.OfType<XriBaselineThrowAlgorithm>().Single();
            var controller = all.OfType<ThrowController>().Single();
            var manager = all.OfType<ThrowTrialManager>().Single();
            Require(controller.ActiveAlgorithmBehaviour == combo, "FourWay not active on ThrowController");
            var so = new SerializedObject(combo);
            Require(so.FindProperty("r0").objectReferenceValue == baseline, "Missing baseline R0");
            Require(so.FindProperty("r1").objectReferenceValue == r1, "Missing R1");
            Require(so.FindProperty("v1").objectReferenceValue == v1, "Missing V1");
            Require(so.FindProperty("followThrough").objectReferenceValue == correction, "Missing follow-through");
            Require(so.FindProperty("heldVisual").objectReferenceValue == visual, "Missing R1 visual");
            Require(so.FindProperty("ball").objectReferenceValue == controller.Ball, "Ball mismatch");
            var ui = new SerializedObject(selector);
            Require(ui.FindProperty("algorithm").objectReferenceValue == combo, "Right-hand selector not wired");
            Require(ui.FindProperty("trialManager").objectReferenceValue == manager, "Selector must respect trial stage");
            var guidance = all.OfType<TrialParticipantGuidance>().Single();
            Require(ui.FindProperty("guidance").objectReferenceValue == guidance, "Use the existing instruction panel");
            var guidanceSO = new SerializedObject(guidance);
            var title = guidanceSO.FindProperty("modeLabel").objectReferenceValue as TMPro.TMP_Text;
            var body = guidanceSO.FindProperty("message").objectReferenceValue as TMPro.TMP_Text;
            Require(title != null && body != null && title.transform.parent == body.transform.parent,
                "Mode title and instructions must share the existing panel");
            Require(title.fontSize >= 100 && body.fontSizeMax >= 58, "Mode and guidance text should be readable");
            var managerSO = new SerializedObject(manager);
            Require(managerSO.FindProperty("manualAlgorithmSelection").boolValue, "Practice should remain repeatable");
            var scenario = managerSO.FindProperty("scenario");
            Require(scenario.arraySize == 1 && scenario.GetArrayElementAtIndex(0)
                .FindPropertyRelative("algorithm").objectReferenceValue == combo,
                "Scenario needs one selectable FourWay algorithm");
            var originalCondition = combo.CurrentCondition;
            var originalCorrection = combo.FollowThroughEnabled;
            try
            {
                foreach (FourWayThrowAlgorithm.Condition cond in Enum.GetValues(typeof(FourWayThrowAlgorithm.Condition)))
                {
                    combo.SetCondition(cond);
                    Require(combo.ConditionName == cond.ToString(), "Incorrect condition name " + cond);
                    combo.SetFollowThroughEnabled(true);
                    Require(combo.PostCorrectionConfiguredForCondition == (((int)cond & 2) != 0), "Correction must be inactive for V0");
                    combo.SetFollowThroughEnabled(false);
                    Require(!combo.PostCorrectionConfiguredForCondition, "Correction OFF must apply to every condition");
                }
            }
            finally { combo.SetCondition(originalCondition); combo.SetFollowThroughEnabled(originalCorrection); }
            Require(EditorBuildSettings.scenes.Any(x => x.enabled && x.path == ScenePath),
                "2x2 scene must be enabled in build settings");
        }
        finally { if (openedHere) EditorSceneManager.CloseScene(scene, true); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("[2x2 validation] " + message);
    }
}
