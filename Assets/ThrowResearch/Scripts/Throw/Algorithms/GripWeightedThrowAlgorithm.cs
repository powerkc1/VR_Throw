using System;
using UnityEngine;

[RequireComponent(typeof(HermiteReleaseThrowAlgorithm))]
public sealed class GripWeightedThrowAlgorithm : MonoBehaviour, IThrowAlgorithm,
    IThrowHistoryRequirement, IThrowAlgorithmDiagnostics
{
    public enum VelocityWeight { Instantaneous, Time, Speed, NearRelease, GripDrop, GripDropAndSpeed, GripDropAndNearRelease }

    public VelocityWeight weighting = VelocityWeight.GripDrop;
    [Range(0, 1)] public float startGrip = 0.7f;
    [Range(0, 1)] public float releaseGrip = 0.2f;
    [Min(0.001f)] public float maxWindowSeconds = 0.1f;
    public HermiteReleaseThrowAlgorithm.VelocitySpace velocitySpace;
    public Vector3 referenceRotationEuler;
    public Transform velocityReference;

    public float RequiredHistorySeconds => Mathf.Max(0.2f, maxWindowSeconds + 0.05f);
    public string LastFailureReason { get; private set; }
    public double LastReleaseTime => release.LastReleaseTime;
    public double LastDecisionTime => release.LastDecisionTime;
    public float LastIntervalFraction => release.LastIntervalFraction;
    public ThrowState LastReleaseState { get; private set; }
    public double LastWindowSeconds { get; private set; }
    public bool UsedInstantaneousFallback { get; private set; }
    private HermiteReleaseThrowAlgorithm release;

    public void BeginThrow()
    {
        release = GetComponent<HermiteReleaseThrowAlgorithm>();
        release.releaseRule = HermiteReleaseThrowAlgorithm.ReleaseTimeRule.ThresholdCrossing;
        release.releaseVelocityRule = HermiteReleaseThrowAlgorithm.ReleaseVelocityRule.LinearEndpointVelocity;
        release.armGripThreshold = Mathf.Max(0.8f, startGrip);
        release.gripReleaseThreshold = releaseGrip;
        release.velocitySpace = velocitySpace;
        release.referenceRotationEuler = referenceRotationEuler;
        release.velocityReference = velocityReference;
        release.advanceToDecisionTime = true;
        LastFailureReason = "";
        LastReleaseState = default;
        LastWindowSeconds = double.NaN;
        UsedInstantaneousFallback = false;
        release.BeginThrow();
    }

    public void EndThrow()
    {
        if (release != null) release.EndThrow();
    }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (release == null) return false;
        if (!release.TryDecide(history, out decision)) return false;
        LastFailureReason = release.LastFailureReason;
        if (decision.executionType != ThrowExecutionType.OverrideState) return true;
        LastReleaseState = release.LastReleaseState;
        if (!(releaseGrip >= 0 && releaseGrip < startGrip && startGrip <= 1) ||
            !float.IsFinite(maxWindowSeconds) || maxWindowSeconds <= 0)
        {
            LastFailureReason = "Invalid Grip averaging window settings";
            decision = ThrowDecision.Cancel();
            return true;
        }

        var samples = history.Samples;
        double end = release.LastReleaseTime;
        double start = double.NaN;
        for (int i = samples.Count - 1; i > 0; i--)
        {
            var a = samples[i - 1];
            var b = samples[i];
            if (a.grip >= startGrip && b.grip < startGrip)
            {
                start = a.time + (b.time - a.time) * ((a.grip - startGrip) / (a.grip - b.grip));
                break;
            }
        }
        start = Math.Max(start, end - maxWindowSeconds);
        LastWindowSeconds = end - start;
        if (weighting == VelocityWeight.Instantaneous) return true;
        Quaternion rotation = Quaternion.identity;
        if (velocitySpace == HermiteReleaseThrowAlgorithm.VelocitySpace.FixedReferenceRotation)
            rotation = Quaternion.Euler(referenceRotationEuler);
        else if (velocitySpace == HermiteReleaseThrowAlgorithm.VelocitySpace.ReferenceTransform)
            rotation = velocityReference.rotation;

        if (!double.IsFinite(start) || start >= end ||
            !TryAverage(history, start, end, rotation, out var velocity))
        {
            UsedInstantaneousFallback = true;
            return true;
        }

        var state = decision.state;
        var initial = LastReleaseState;
        var delta = velocity - initial.velocity;
        float elapsed = (float)(release.LastDecisionTime - end);
        LastReleaseState = new ThrowState(initial.position, initial.rotation, velocity, initial.angularVelocity);
        decision = ThrowDecision.Override(new ThrowState(state.position + delta * elapsed,
            state.rotation, state.velocity + delta, state.angularVelocity));
        return true;
    }

    private Vector3 CenterVelocity(ThrowMotionSample sample, Quaternion rotation)
    {
        Vector3 velocity = rotation * sample.handVelocity;
        if (release.useBallCenterOffset && release.useAngularVelocity)
        {
            Vector3 angular = rotation * sample.handAngularVelocity;
            velocity += Vector3.Cross(angular, sample.ballPosition - sample.handPosition);
        }
        return velocity;
    }

    private bool TryAverage(ThrowMotionHistory history, double start, double end,
        Quaternion rotation, out Vector3 velocity)
    {
        velocity = Vector3.zero;
        float total = 0;
        var samples = history.Samples;
        for (int i = 1; i < samples.Count; i++)
        {
            var a = samples[i - 1];
            var b = samples[i];
            double lo = Math.Max(start, a.time);
            double hi = Math.Min(end, b.time);
            if (hi <= lo) continue;
            double dt = b.time - a.time;
            if (dt > release.maxSampleGapSeconds) return false;
            float dropRate = Mathf.Max(0, a.grip - b.grip) / (float)dt;
            Vector3 va = CenterVelocity(a, rotation), vb = CenterVelocity(b, rotation);

            // Simpson integration over the clipped part of each sample interval.
            for (int k = 0; k <= 2; k++)
            {
                double t = lo + (hi - lo) * k / 2;
                Vector3 v = Vector3.Lerp(va, vb, (float)((t - a.time) / dt));
                float near = (float)((t - start) / (end - start));
                float weight;
                switch (weighting)
                {
                    case VelocityWeight.Time: weight = 1; break;
                    case VelocityWeight.Speed: weight = v.magnitude; break;
                    case VelocityWeight.NearRelease: weight = near; break;
                    case VelocityWeight.GripDrop: weight = dropRate; break;
                    case VelocityWeight.GripDropAndSpeed: weight = dropRate * v.magnitude; break;
                    case VelocityWeight.GripDropAndNearRelease: weight = dropRate * near; break;
                    default: return false;
                }
                weight *= (float)(hi - lo) * (k == 1 ? 4f : 1f) / 6f;
                velocity += v * weight;
                total += weight;
            }
        }
        if (!(total > 0) || !float.IsFinite(total)) return false;
        velocity /= total;
        return float.IsFinite(velocity.x) && float.IsFinite(velocity.y) && float.IsFinite(velocity.z)
            && velocity.magnitude <= release.maxLaunchSpeed;
    }
}
