using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Causal release reconstruction from observed samples only. No target/baseline input.
/// Velocity endpoints must describe instantaneous velocity, in the selected space.
/// Evaluation's default CalculatedWorld is a backward difference, not an API velocity.
/// </summary>
public sealed class HermiteReleaseThrowAlgorithm : MonoBehaviour, IThrowAlgorithm,
    IThrowAlgorithmDiagnostics, IThrowHistoryRequirement
{
    public enum ReleaseTimeRule { ThresholdCrossing, CrossingIntervalFraction, ThresholdLookback, FastestOpeningMidpoint }
    public enum VelocitySpace { AlreadyWorld, FixedReferenceRotation, ReferenceTransform }
    public enum ReleaseVelocityRule { HermiteDerivative, LinearEndpointVelocity }

    [Header("Point of release (observed Grip falling edge)")]
    public ReleaseTimeRule releaseRule = ReleaseTimeRule.ThresholdCrossing;
    [Range(0, 1)] public float gripReleaseThreshold = 0.2f;
    [Range(0, 1)] public float armGripThreshold = 0.5f;
    [Range(0, 1)] public float intervalFraction = 0.5f;
    [Range(0, 0.08f)] public float lookbackSeconds = 0.01f;
    [Range(0.01f, 0.15f)] public float openingSearchSeconds = 0.06f;

    [Header("Input velocity frame (both linear and angular)")]
    public VelocitySpace velocitySpace = VelocitySpace.AlreadyWorld;
    [Tooltip("Rotation from the recorded runtime reference frame to world. Not controller orientation.")]
    public Vector3 referenceRotationEuler;
    public Transform velocityReference;
    [Tooltip("LinearEndpointVelocity is a diagnostic alternative: it is not the derivative of the Hermite position curve.")]
    public ReleaseVelocityRule releaseVelocityRule = ReleaseVelocityRule.HermiteDerivative;

    [Header("Ball state")]
    public bool useBallCenterOffset = true;
    public bool useAngularVelocity = true;
    [Tooltip("Return state at the decision sample time, since ThrowDecision carries no release timestamp.")]
    public bool advanceToDecisionTime = true;
    [Min(0.001f)] public float maxSampleGapSeconds = 0.05f;
    [Min(0.001f)] public float maxRetrospectiveSeconds = 0.1f;
    [Tooltip("Reject interpolation spikes instead of silently replacing with XRI or tuning to target.")]
    [Min(1)] public float maxLaunchSpeed = 50f;

    public float RequiredHistorySeconds => Mathf.Max(0.2f, openingSearchSeconds + lookbackSeconds + 0.05f);
    public string LastFailureReason { get; private set; }
    public double LastReleaseTime { get; private set; }
    public double LastDecisionTime { get; private set; }
    public float LastIntervalFraction { get; private set; }
    public ThrowState LastReleaseState { get; private set; }
    public ThrowState LastAppliedState { get; private set; }
    public float LastEndpointMismatchSpeed { get; private set; }
    private bool active, armed;
    private double lastObservedTime;

    public void BeginThrow()
    {
        active = true; armed = false; lastObservedTime = double.NegativeInfinity;
        LastFailureReason = ""; LastReleaseTime = LastDecisionTime = double.NaN;
        LastIntervalFraction = LastEndpointMismatchSpeed = float.NaN;
        LastReleaseState = LastAppliedState = default;
    }

    public void EndThrow() { active = false; }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active || history == null || !history.HasSamples) return false;
        var samples = history.Samples;
        var current = samples[samples.Count - 1];
        if (!Finite(current.time) || !Finite(current.grip) || current.grip < 0 || current.grip > 1)
            return Reject("Invalid time or Grip sample", out decision);
        if (current.time == lastObservedTime) return false;
        if (current.time < lastObservedTime) return Reject("Non-monotonic history", out decision);
        lastObservedTime = current.time;
        if (!Finite(gripReleaseThreshold) || !Finite(armGripThreshold) ||
            gripReleaseThreshold < 0 || gripReleaseThreshold >= armGripThreshold || armGripThreshold > 1)
            return Reject("Require 0 <= release threshold < arm threshold <= 1", out decision);
        if (current.grip >= armGripThreshold) armed = true;
        if (!armed || samples.Count < 2) return false;
        int end = samples.Count - 1;
        var previous = samples[end - 1];
        if (!(previous.grip > gripReleaseThreshold && current.grip <= gripReleaseThreshold)) return false;
        if (!Finite(previous.grip) || !ValidInterval(previous.time, current.time))
            return Reject("Release interval is invalid or exceeds maximum sample gap", out decision);
        double fraction = (previous.grip - gripReleaseThreshold) / (previous.grip - current.grip);
        double release = previous.time + fraction * (current.time - previous.time);
        switch (releaseRule)
        {
            case ReleaseTimeRule.CrossingIntervalFraction:
                if (!Finite(intervalFraction) || intervalFraction < 0 || intervalFraction > 1)
                    return Reject("Interval fraction must be in [0,1]", out decision);
                release = previous.time + intervalFraction * (current.time - previous.time);
                break;
            case ReleaseTimeRule.ThresholdLookback:
                if (!Finite(lookbackSeconds) || lookbackSeconds < 0)
                    return Reject("Lookback must be nonnegative", out decision);
                release -= lookbackSeconds;
                break;
            case ReleaseTimeRule.FastestOpeningMidpoint:
                if (!Finite(openingSearchSeconds) || openingSearchSeconds <= 0)
                    return Reject("Opening search duration must be positive", out decision);
                double fastest = 0;
                for (int i = end; i >= 1; i--)
                {
                    var a = samples[i - 1]; var b = samples[i];
                    if (a.time < current.time - openingSearchSeconds) break;
                    if (!ValidInterval(a.time, b.time) || !Finite(a.grip) || !Finite(b.grip)) break;
                    // Do not cross a deliberate re-press into a different opening episode.
                    if (b.grip > a.grip + 0.02f) break;
                    double rate = (a.grip - b.grip) / (b.time - a.time);
                    if (rate > fastest) { fastest = rate; release = (a.time + b.time) * 0.5; }
                }
                break;
            case ReleaseTimeRule.ThresholdCrossing: break;
            default: return Reject("Unknown release rule", out decision);
        }
        // Never extrapolate outside the observed history, or silently clamp a missing interval.
        if (release < samples[0].time || release > current.time)
            return Reject("PoR is outside observed history", out decision);
        if (!Finite(maxRetrospectiveSeconds) || maxRetrospectiveSeconds <= 0 ||
            current.time - release > maxRetrospectiveSeconds)
            return Reject("PoR exceeds maximum retrospective horizon", out decision);
        int upper = end;
        while (upper > 1 && samples[upper - 1].time > release) upper--;
        var left = samples[upper - 1]; var right = samples[upper];
        if (!ValidInterval(left.time, right.time)) return Reject("Selected pose interval is invalid", out decision);
        if (!TryVelocityRotation(out Quaternion rotation)) return Reject("Velocity reference is missing or invalid", out decision);
        if (!TryCenter(left, rotation, out Vector3 p0, out Vector3 v0, out Vector3 w0) ||
            !TryCenter(right, rotation, out Vector3 p1, out Vector3 v1, out Vector3 w1))
            return Reject("Invalid pose or velocity at interpolation endpoint", out decision);
        double u = (release - left.time) / (right.time - left.time);
        if (!TryHermite(p0, v0, p1, v1, right.time - left.time, u, out Vector3 p, out Vector3 v))
            return Reject("Hermite reconstruction failed", out decision);
        LastEndpointMismatchSpeed = ((p1-p0)/(float)(right.time-left.time) - (v0+v1)*0.5f).magnitude;
        if (releaseVelocityRule == ReleaseVelocityRule.LinearEndpointVelocity)
            v = Vector3.Lerp(v0, v1, (float)u);
        else if (releaseVelocityRule != ReleaseVelocityRule.HermiteDerivative)
            return Reject("Unknown velocity reconstruction rule", out decision);
        Quaternion q = Quaternion.Slerp(left.ballRotation, right.ballRotation, (float)u);
        Vector3 w = Vector3.Lerp(w0, w1, (float)u);
        if (!Finite(maxLaunchSpeed) || maxLaunchSpeed <= 0 || v.magnitude > maxLaunchSpeed)
            return Reject("Reconstructed speed exceeds configured guard", out decision);
        LastReleaseTime = release; LastDecisionTime = current.time; LastIntervalFraction = (float)u;
        LastReleaseState = new ThrowState(p, q, v, w);
        if (advanceToDecisionTime)
        {
            float dt = (float)(current.time - release);
            p += v * dt + Physics.gravity * (0.5f * dt * dt);
            v += Physics.gravity * dt;
            if (w.sqrMagnitude > 1e-12f) q = Quaternion.AngleAxis(w.magnitude * dt * Mathf.Rad2Deg, w.normalized) * q;
        }
        if (!Finite(p) || !Finite(v) || !Valid(q)) return Reject("Nonfinite applied state", out decision);
        LastAppliedState = new ThrowState(p, q, v, w);
        decision = ThrowDecision.Override(LastAppliedState);
        active = false;
        return true;
    }

    private bool TryVelocityRotation(out Quaternion rotation)
    {
        rotation = Quaternion.identity;
        if (velocitySpace == VelocitySpace.FixedReferenceRotation)
        {
            if (!Finite(referenceRotationEuler)) return false;
            rotation = Quaternion.Euler(referenceRotationEuler);
        }
        else if (velocitySpace == VelocitySpace.ReferenceTransform)
        {
            if (velocityReference == null) return false;
            rotation = velocityReference.rotation;
        }
        else if (velocitySpace != VelocitySpace.AlreadyWorld) return false;
        return Valid(rotation);
    }

    private bool TryCenter(ThrowMotionSample sample, Quaternion rotation,
        out Vector3 p, out Vector3 v, out Vector3 w)
    {
        p = sample.ballPosition;
        v = rotation * sample.handVelocity;
        w = useAngularVelocity
            ? rotation * sample.handAngularVelocity
            : Vector3.zero;
        if (!Finite(sample.handPosition) || !Finite(p) || !Finite(v) || !Finite(w) || !Valid(sample.ballRotation)) return false;
        if (useBallCenterOffset) v += Vector3.Cross(w, p - sample.handPosition);
        return Finite(v);
    }

    private bool ValidInterval(double a, double b) => Finite(a) && Finite(b) &&
        Finite(maxSampleGapSeconds) && b - a > 1e-6 && b - a <= maxSampleGapSeconds;

    private bool Reject(string reason, out ThrowDecision decision)
    {
        LastFailureReason = reason; active = false; decision = ThrowDecision.Cancel(); return true;
    }

    public static bool TryHermite(Vector3 p0, Vector3 v0, Vector3 p1, Vector3 v1,
        double duration, double u, out Vector3 position, out Vector3 velocity)
    {
        position = velocity = default;
        if (!Finite(duration) || duration <= 1e-6 || !Finite(u) || u < 0 || u > 1 ||
            !Finite(p0) || !Finite(p1) || !Finite(v0) || !Finite(v1)) return false;
        double u2 = u * u, u3 = u2 * u;
        for (int axis = 0; axis < 3; axis++)
        {
            position[axis] = (float)((2*u3-3*u2+1)*p0[axis] + (u3-2*u2+u)*duration*v0[axis]
                + (-2*u3+3*u2)*p1[axis] + (u3-u2)*duration*v1[axis]);
            velocity[axis] = (float)(((6*u2-6*u)*p0[axis] + (3*u2-4*u+1)*duration*v0[axis]
                + (-6*u2+6*u)*p1[axis] + (3*u2-2*u)*duration*v1[axis]) / duration);
        }
        return Finite(position) && Finite(velocity);
    }

    private static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    private static bool Valid(Quaternion q) => Finite(Quaternion.Dot(q,q)) && Mathf.Abs(Quaternion.Dot(q,q)-1) < 0.02f;
}
