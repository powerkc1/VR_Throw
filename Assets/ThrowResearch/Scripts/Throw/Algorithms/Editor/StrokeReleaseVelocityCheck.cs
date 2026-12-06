using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StrokeReleaseVelocityCheck
{
    [MenuItem("Throw Research/Verify Stroke and Physical Speed Models")]
    public static void VerifySpeedWindow()
    {
        CheckRegisteredSpeedSources();
        var host = new GameObject("Stroke Release Speed Check") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var history = host.AddComponent<ThrowMotionHistory>();
            var stroke = host.AddComponent<StrokeReleaseThrowAlgorithm>();
            var physical = host.AddComponent<PhysicalThrowAlgorithm>();
            physical.WindowFrames = 6;
            var hybrid = host.AddComponent<PhysicalSpeedStrokeThrowAlgorithm>();
            CheckSpeedModels(history, stroke, physical, hybrid, 10f, 0f, 12.7f);
            CheckSpeedModels(history, stroke, physical, hybrid, 10f, 30f, 10.530856f);
            CheckSpeedModels(history, stroke, physical, hybrid, 2f, -25f, 3.126083f);
            host.transform.rotation = Quaternion.Euler(0f, 30f, 0f);
            var physicalSettings = new SerializedObject(physical);
            physicalSettings.FindProperty("runtimeVelocityReference").objectReferenceValue = host.transform;
            physicalSettings.ApplyModifiedPropertiesWithoutUndo();
            float speed = CheckSpeedModels(history, stroke, physical, hybrid, 5f, 0f, null, true);
            float biasedSpeed = CheckSpeedModels(history, stroke, physical, hybrid, 5f, 0f, null, true, 8f);
            if (Mathf.Abs(biasedSpeed - speed) < 0.5f)
                throw new InvalidDataException("Changing the velocity observations failed to exercise the Physical speed fit.");

            var physicPoR = host.AddComponent<PhysicPoR>();
            hybrid.SpeedSource = physicPoR;
            CheckSpeedModels(history, stroke, physicPoR, hybrid, 5f, 0f, null, true);
            var serialized = new SerializedObject(physicPoR);
            serialized.FindProperty("maxLaunchSpeed").floatValue = 1f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            hybrid.BeginThrow();
            if (!hybrid.TryDecide(history, out var drop) || drop.executionType != ThrowExecutionType.OverrideState ||
                hybrid.LastReleaseState.velocity != Vector3.zero || string.IsNullOrEmpty(hybrid.LastFailureReason))
                throw new InvalidDataException("Expected a stationary drop when PhysicPoR rejects the fitted speed.");
            hybrid.EndThrow();
            Debug.Log("[Stroke Release] Restored speed blending, Physical and PhysicPoR donor speeds, spin, and failed-fit drop passed.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    private static void CheckRegisteredSpeedSources()
    {
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/TestMode.unity");
        try
        {
            foreach (var root in scene.GetRootGameObjects())
            {
                var registry = root.GetComponentInChildren<ExperimentAlgorithmRegistry>(true);
                if (registry == null) continue;
                if (registry.Resolve("StrokeRelease").GetType() != typeof(StrokeReleaseThrowAlgorithm) ||
                    registry.Resolve("PhysicalSpeedStroke") is not PhysicalSpeedStrokeThrowAlgorithm physical ||
                    physical.SpeedSource != registry.Resolve("Physical") ||
                    registry.Resolve("PhysicPoRSpeedStroke") is not PhysicalSpeedStrokeThrowAlgorithm por ||
                    por.SpeedSource != registry.Resolve("PhysicPoR"))
                    throw new InvalidDataException("TestMode's Stroke algorithms or speed sources are misconfigured.");
                return;
            }
            throw new InvalidDataException("TestMode has no algorithm registry.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static float CheckSpeedModels(ThrowMotionHistory history, StrokeReleaseThrowAlgorithm stroke,
        IThrowAlgorithm source, PhysicalSpeedStrokeThrowAlgorithm hybrid, float releaseSpeed,
        float acceleration, float? expectedStrokeSpeed, bool curved = false, float forwardVelocityBias = 0f)
    {
        history.BeginReplay();
        stroke.BeginThrow();
        source.BeginThrow();
        hybrid.BeginThrow();
        try
        {
            // The grip crosses halfway between -5 and +5 ms. For a straight stroke,
            // the original effort and terminal speeds are v(0) - a*0.055 and v(0) - a*0.020.
            for (int ms = -205; ms <= 5; ms += 10)
            {
                double t = ms / 1000.0;
                var position = Vector3.forward * (float)(releaseSpeed * t + 0.5 * acceleration * t * t);
                var rotation = Quaternion.identity;
                var velocity = Vector3.forward * (float)(releaseSpeed + acceleration * t + forwardVelocityBias);
                if (curved)
                {
                    position += Vector3.right * (float)(3 * t + 30 * t * t);
                    velocity += Vector3.right * (float)(3 + 60 * t);
                    rotation = Quaternion.AngleAxis((float)(3 * t) * Mathf.Rad2Deg, Vector3.up);
                }
                history.AppendReplaySample(new ThrowMotionSample
                {
                    time = t, handPosition = position,
                    ballPosition = curved ? position + rotation * (0.25f * Vector3.right) : position,
                    handRotation = rotation, ballRotation = rotation, handVelocity = velocity,
                    handAngularVelocity = curved ? 8f * Vector3.up : Vector3.zero,
                    grip = ms == -15 ? 0.95f : Mathf.Clamp01((5 - ms) * 0.04f)
                });
                bool strokeReleased = stroke.TryDecide(history, out var strokeDecision);
                bool hybridReleased = hybrid.TryDecide(history, out var hybridDecision);
                var physicPoR = source as PhysicPoR;
                if (physicPoR != null && !double.IsNaN(physicPoR.LastReleaseTime))
                    throw new InvalidDataException("Hybrid consumed or mutated the independent PhysicPoR release.");
                bool sourceReleased = source.TryDecide(history, out var sourceDecision);
                if (strokeReleased != (ms == 5) || sourceReleased != strokeReleased || hybridReleased != strokeReleased)
                    throw new InvalidDataException($"Algorithms disagreed with the expected release frame at {t:F3} s.");
                if (!strokeReleased) continue;
                if (strokeDecision.executionType != ThrowExecutionType.OverrideState ||
                    sourceDecision.executionType != ThrowExecutionType.OverrideState ||
                    hybridDecision.executionType != ThrowExecutionType.OverrideState ||
                    !string.IsNullOrEmpty(hybrid.LastFailureReason))
                    throw new InvalidDataException("Expected three launch-state overrides.");
                var original = stroke.LastReleaseState;
                var mixed = hybrid.LastReleaseState;
                var donor = physicPoR != null ? physicPoR.LastReleaseState : sourceDecision.state;
                if (physicPoR != null && Math.Abs(physicPoR.LastReleaseTime - hybrid.LastReleaseTime) < 1e-5)
                    throw new InvalidDataException("The asymmetric grip opening must distinguish the two PoR estimates.");
                if (expectedStrokeSpeed.HasValue)
                    RequireNear(original.velocity.magnitude, expectedStrokeSpeed.Value, "restored Stroke speed");
                if (curved && (Vector3.Angle(original.velocity, donor.velocity) < 5f ||
                    (original.angularVelocity - donor.angularVelocity).magnitude < 1f))
                    throw new InvalidDataException("The curved fixture must distinguish the two directions and spins.");
                RequireNear((float)hybrid.LastReleaseTime, 0f, "interpolated release time");
                RequireNear((mixed.position - original.position).magnitude, 0f, "release position");
                RequireNear(Quaternion.Angle(mixed.rotation, original.rotation), 0f, "release rotation");
                RequireNear((mixed.angularVelocity - original.angularVelocity).magnitude, 0f, "release spin");
                RequireNear((mixed.velocity - original.velocity.normalized * donor.velocity.magnitude).magnitude,
                    0f, "Stroke direction with Physical speed");
                return mixed.velocity.magnitude;
            }
            throw new InvalidDataException("No release at the grip crossing.");
        }
        finally
        {
            stroke.EndThrow();
            source.EndThrow();
            hybrid.EndThrow();
            history.End();
        }
    }

    private static void RequireNear(float actual, float expected, string value)
    {
        if (!(Mathf.Abs(actual - expected) < 1e-4f))
            throw new InvalidDataException($"Unexpected {value}: expected {expected:F6}, got {actual:F6}.");
    }

    [MenuItem("Throw Research/Verify Stroke Release Velocity Sources...")]
    private static void ChooseRecording()
    {
        string path = EditorUtility.OpenFilePanel("Select one controller telemetry CSV", "", "csv");
        if (!string.IsNullOrEmpty(path)) Verify(path);
    }

    public static void Verify(string path)
    {
        var host = new GameObject("Stroke Release CSV Check") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            var data = host.AddComponent<CsvThrowLoader>().LoadPath(path);
            var adapter = host.AddComponent<ControllerReplayAdapter>();
            var history = host.AddComponent<ThrowMotionHistory>();
            var algorithm = host.AddComponent<StrokeReleaseThrowAlgorithm>();
            var runtime = Replay(data, adapter, history, algorithm, ReplayVelocitySource.RuntimeAsRecorded);
            var poseDelta = Replay(data, adapter, history, algorithm, ReplayVelocitySource.CalculatedWorld);
            if (runtime.decisionTime != poseDelta.decisionTime || runtime.releaseTime != poseDelta.releaseTime ||
                !runtime.state.position.Equals(poseDelta.state.position) ||
                !runtime.state.rotation.Equals(poseDelta.state.rotation) ||
                !runtime.state.velocity.Equals(poseDelta.state.velocity) ||
                !runtime.state.angularVelocity.Equals(poseDelta.state.angularVelocity))
                throw new InvalidDataException("Changing the velocity source changed the release decision or applied state.");

            // Magnitudes can be compared even when the two input vector frames differ.
            var differences = new List<float>();
            foreach (var row in data.Samples)
            {
                if (row.isTracked && row.sampleInterval > 0 &&
                    row.time >= runtime.releaseTime - 0.100 && row.time <= runtime.releaseTime)
                    differences.Add(Mathf.Abs(row.runtimeVelocity.magnitude - row.calculatedVelocity.magnitude));
            }
            differences.Sort();
            int n = differences.Count;
            string mismatch = n > 0
                ? $"{(differences[(n - 1) / 2] + differences[n / 2]) * 0.5f:F3} m/s ({n} tracked samples)"
                : "unavailable (no tracked samples)";
            Debug.Log($"[Stroke Release] {Path.GetFileName(path)} passed with default settings. " +
                $"Both sources yielded the same release time ({runtime.releaseTime:F6} s) and applied state. " +
                $"Launch speed at PoR was {algorithm.LastReleaseState.velocity.magnitude:F3} m/s. " +
                $"Median absolute input speed difference in the preceding 100 ms was {mismatch}.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
        }
    }

    private static (double decisionTime, double releaseTime, ThrowState state) Replay(
        ThrowData data, ControllerReplayAdapter adapter, ThrowMotionHistory history,
        StrokeReleaseThrowAlgorithm algorithm, ReplayVelocitySource source)
    {
        var result = new ProposedReplayResult();
        adapter.velocitySource = source;
        adapter.BeginAlgorithmReplay(history, algorithm.RequiredHistorySeconds);
        algorithm.BeginThrow();
        try
        {
            foreach (var row in data.Samples)
            {
                if (!adapter.FeedAlgorithmReplay(row, null, history, result) ||
                    !algorithm.TryDecide(history, out var decision)) continue;
                if (decision.executionType != ThrowExecutionType.OverrideState ||
                    !string.IsNullOrEmpty(algorithm.LastFailureReason))
                    throw new InvalidDataException($"Cannot verify a stroke at {row.time:F6} s. {algorithm.LastFailureReason}");
                return (row.time, algorithm.LastReleaseTime, decision.state);
            }
            throw new InvalidDataException("The recording ended before a selected grab released.");
        }
        finally
        {
            algorithm.EndThrow();
            adapter.EndAlgorithmReplay();
            history.End();
        }
    }
}
