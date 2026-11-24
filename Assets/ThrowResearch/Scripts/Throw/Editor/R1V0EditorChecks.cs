using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor-only quick check. No Quest, XRI native velocity or Android build
/// validation is implied by this synthetic check.
/// </summary>
public static class R1V0EditorChecks
{
    private const string ScenePath = "Assets/Scenes/TestMode_R1V0.unity";

    [MenuItem("Throw Research/R1V0/Validate Setup and Synthetic R1")]
    public static void Run()
    {
        CheckSyntheticMotion();
        CheckSceneBindings();
        Debug.Log("[R1V0 check] PASS: synthetic contact/timeout, Trigger independence, and test scene wiring. Quest live test is still required.");
    }

    private static void CheckSyntheticMotion()
    {
        var releaseA = Simulate(true, 1f);
        var releaseB = Simulate(true, 0f);
        Require(releaseA.success && releaseB.success, "Expected a moving-hand release");
        Require(releaseA.time == releaseB.time && releaseA.ballPosition == releaseB.ballPosition,
            "Trigger must not affect R1 release");
        Require(releaseA.time > 10.06, "Expected continued contact after Grip has reached zero");
        CheckSlowGripStart();
        var stationary = Simulate(false, 0f);
        Require(!stationary.success && stationary.failureReason != null && stationary.failureReason.Contains("timeout"),
            "Stationary Grip-only release should not invent a throw");
    }

    private static void CheckSlowGripStart()
    {
        var go = new GameObject("R1 slow opening validation (temporary)");
        try
        {
            var history = go.AddComponent<ThrowMotionHistory>();
            var finger = go.AddComponent<R1VirtualMiddleFingerModel>();
            history.BeginReplay();
            finger.Begin(null, history);
            for (int i = 0; i < 20; i++)
            {
                var sample = new ThrowMotionSample
                {
                    time = 30 + 0.01 * i,
                    handRotation = Quaternion.identity,
                    ballRotation = Quaternion.identity,
                    grip = 0.8f - 0.005f * i
                };
                history.AppendReplaySample(sample);
                finger.Tick(history, out _);
            }
            Require(finger.IsOpening && finger.Openness > 0f,
                "Small gradual Grip decreases must trigger and advance finger opening");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static ReleasePointDecision Simulate(bool moving, float trigger)
    {
        var go = new GameObject("R1V0 synthetic validation (temporary)");
        try
        {
            var history = go.AddComponent<ThrowMotionHistory>();
            var finger = go.AddComponent<R1VirtualMiddleFingerModel>();
            history.BeginReplay();
            finger.Begin(null, history);
            for (int i = 0; i <= 95; i++)
            {
                float grip = i < 4 ? 0.8f : i == 4 ? 0.65f : i == 5 ? 0.35f : 0f;
                float velocityZ = moving && i >= 11 ? 3f : 0f;
                var sample = new ThrowMotionSample
                {
                    time = 10 + i * 0.01,
                    handPosition = new Vector3(0, 1, i * 0.01f * velocityZ),
                    handRotation = Quaternion.identity,
                    handVelocity = new Vector3(0, 0, velocityZ),
                    handAngularVelocity = Vector3.zero,
                    ballPosition = new Vector3(0, 1, i * 0.01f * velocityZ),
                    ballRotation = Quaternion.identity,
                    grip = grip,
                    trigger = trigger
                };
                history.AppendReplaySample(sample);
                if (finger.Tick(history, out var release)) return release;
            }
            throw new Exception("Model did not finish within the synthetic observation window");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void CheckSceneBindings()
    {
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool openedHere = !scene.isLoaded;
        if (openedHere) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var all = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MonoBehaviour>(true)).ToArray();
            var controller = all.OfType<ThrowController>().Single();
            var algorithm = all.OfType<R1V0ThrowAlgorithm>().Single();
            var finger = all.OfType<R1VirtualMiddleFingerModel>().Single();
            var visual = all.OfType<R1HeldBallVisual>().Single();
            var manager = all.OfType<ThrowTrialManager>().Single();
            Require(controller.ActiveAlgorithmBehaviour == algorithm, "R1V0 is not selected in ThrowController");
            Require(controller.Ball == visual.GetComponent<ThrowBall>(), "Visual proxy must be attached to the active ball");
            Require(algorithm.FingerModel == finger, "Missing R1 finger component");
            var scenario = new SerializedObject(manager).FindProperty("scenario");
            Require(scenario.arraySize > 0 && scenario.GetArrayElementAtIndex(0)
                .FindPropertyRelative("algorithm").objectReferenceValue == algorithm,
                "Trial scenario does not start with R1V0");
        }
        finally { if (openedHere) EditorSceneManager.CloseScene(scene, true); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("[R1V0 validation] " + message);
    }
}
