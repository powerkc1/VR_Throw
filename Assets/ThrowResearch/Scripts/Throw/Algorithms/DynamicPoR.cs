using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Causal release reconstruction from observed samples only. No target/baseline input.
/// Velocity endpoints must describe instantaneous velocity, in the selected space.
/// Evaluation's default CalculatedWorld is a backward difference, not an API velocity.
/// </summary>
public sealed class DynamicPoR : MonoBehaviour, IThrowAlgorithm,
    IThrowAlgorithmDiagnostics, IThrowHistoryRequirement
{
    public enum VelocitySpace { AlreadyWorld, FixedReferenceRotation, ReferenceTransform }
    public enum ReleaseVelocityRule { HermiteDerivative, LinearEndpointVelocity }

    [Header("Point of release (observed Grip falling edge)")]
    [Tooltip("Adaptive selects linear, quadratic or monotone cubic from the contiguous falling Grip samples.")]
    public GripPoRMode gripPoRMode = GripPoRMode.Adaptive;
    [Range(0, 1)] public float gripReleaseThreshold = 0.2f;
    [Range(0, 1)] public float armGripThreshold = 0.8f;
    [Range(0.01f, 0.15f)] public float openingSearchSeconds = 0.06f;

    [Header("Input velocity frame (both linear and angular)")]
    public VelocitySpace velocitySpace = VelocitySpace.AlreadyWorld;
    [Tooltip("Rotation from the recorded runtime reference frame to world. Not controller orientation.")]
    public Vector3 referenceRotationEuler;
    public Transform velocityReference;
    [Tooltip("LinearEndpointVelocity is a diagnostic alternative: it is not the derivative of the Hermite position curve.")]
    public ReleaseVelocityRule releaseVelocityRule = ReleaseVelocityRule.LinearEndpointVelocity;

    [Header("Ball state")]
    public bool useBallCenterOffset = true;
    public bool useAngularVelocity = true;
    [Tooltip("Return state at the decision sample time, since ThrowDecision carries no release timestamp.")]
    public bool advanceToDecisionTime = true;
    [Min(0.001f)] public float maxSampleGapSeconds = 0.05f;
    [Min(0.001f)] public float maxRetrospectiveSeconds = 0.1f;
    [Tooltip("Reject interpolation spikes instead of silently replacing with XRI or tuning to target.")]
    [Min(1)] public float maxLaunchSpeed = 50f;

    public float RequiredHistorySeconds => Mathf.Max(0.2f, openingSearchSeconds + maxSampleGapSeconds);
    public string LastFailureReason { get; private set; }
    public double LastReleaseTime { get; private set; }
    public double LastDecisionTime { get; private set; }
    public float LastIntervalFraction { get; private set; }
    public ThrowState LastReleaseState { get; private set; }
    public ThrowState LastAppliedState { get; private set; }
    public float LastEndpointMismatchSpeed { get; private set; }
    public GripPoRInterpolation LastGripInterpolation { get; private set; }
    public int LastGripSampleCount { get; private set; }
    private bool active;
    private GripPoRDetector detector;

    public void BeginThrow()
    {
        active = true;
        detector = default;
        LastGripInterpolation = GripPoRInterpolation.Linear;
        LastGripSampleCount = 0;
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
        var status = detector.Observe(samples, gripReleaseThreshold, armGripThreshold,
            openingSearchSeconds, maxSampleGapSeconds, gripPoRMode, out var crossing, out var reason);
        if (status == GripPoRStatus.Wait) return false;
        if (status == GripPoRStatus.Invalid) return Reject(reason, out decision);
        double release = crossing.Time;
        LastGripInterpolation = crossing.Interpolation;
        LastGripSampleCount = crossing.SampleCount;
        // Never extrapolate outside the observed history, or silently clamp a missing interval.
        if (release < samples[0].time || release > current.time)
            return Reject("PoR is outside observed history", out decision);
        if (!Finite(maxRetrospectiveSeconds) || maxRetrospectiveSeconds <= 0 ||
            current.time - release > maxRetrospectiveSeconds)
            return Reject("PoR exceeds maximum retrospective horizon", out decision);
        var left = samples[samples.Count - 2];
        var right = current;
        if (!TryVelocityRotation(out Quaternion rotation)) return Reject("Velocity reference is missing or invalid", out decision);
        if (!TryCenter(left, rotation, out Vector3 p0, out Vector3 v0, out Vector3 w0) ||
            !TryCenter(right, rotation, out Vector3 p1, out Vector3 v1, out Vector3 w1))
            return Reject("Invalid pose or velocity at interpolation endpoint", out decision);
        double u = crossing.Fraction;
        if (!HermiteReleaseThrowAlgorithm.TryHermite(p0, v0, p1, v1, right.time - left.time, u, out Vector3 p, out Vector3 v))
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
        LastAppliedState = advanceToDecisionTime
            ? AdvanceState(LastReleaseState, (float)(current.time - release))
            : LastReleaseState;
        if (!Finite(LastAppliedState.position) || !Finite(LastAppliedState.velocity) || !Valid(LastAppliedState.rotation))
            return Reject("Nonfinite applied state", out decision);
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

    private bool Reject(string reason, out ThrowDecision decision)
    {
        LastFailureReason = reason; active = false; decision = ThrowDecision.Cancel(); return true;
    }

    internal static ThrowState AdvanceState(ThrowState state, float dt)
    {
        Vector3 p = state.position + state.velocity * dt + Physics.gravity * (0.5f * dt * dt);
        Vector3 v = state.velocity + Physics.gravity * dt;
        Vector3 w = state.angularVelocity;
        Quaternion q = state.rotation;
        if (w.sqrMagnitude > 1e-12f) q = Quaternion.AngleAxis(w.magnitude * dt * Mathf.Rad2Deg, w.normalized) * q;
        return new ThrowState(p, q, v, w);
    }

    private static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    private static bool Valid(Quaternion q) => Finite(Quaternion.Dot(q,q)) && Mathf.Abs(Quaternion.Dot(q,q)-1) < 0.02f;
}


public enum GripPoRMode { Adaptive, Linear }
public enum GripPoRInterpolation { Linear, Quadratic, MonotoneCubic }

internal enum GripPoRStatus { Wait, Found, Invalid }

internal struct GripPoRCrossing
{
    public double Time, Fraction;
    public int SampleCount;
    public GripPoRInterpolation Interpolation;
}

internal struct GripPoRDetector
{
    private bool armed, observed;
    private double lastObservedTime;

    // Use only when the caller owns the grab and needs the interpolation of this bracket.
    internal static GripPoRDetector ForConfirmedGrab => new GripPoRDetector { armed = true };

    public GripPoRStatus Observe(IReadOnlyList<ThrowMotionSample> samples, double threshold, double arm,
        double openingSeconds, double maxGap, GripPoRMode mode, out GripPoRCrossing crossing, out string reason)
    {
        crossing = default;
        reason = null;
        var current = samples[samples.Count - 1];
        if (!double.IsFinite(current.time) || !ValidGrip(current.grip))
        {
            reason = "Invalid time or Grip sample";
            return GripPoRStatus.Invalid;
        }
        if (observed && current.time == lastObservedTime) return GripPoRStatus.Wait;
        if (observed && current.time < lastObservedTime)
        {
            reason = "Non-monotonic history";
            return GripPoRStatus.Invalid;
        }
        observed = true;
        lastObservedTime = current.time;
        if (!(threshold >= 0 && threshold < arm && arm <= 1) ||
            !double.IsFinite(openingSeconds) || openingSeconds <= 0 ||
            !double.IsFinite(maxGap) || maxGap <= 1e-6 ||
            (mode != GripPoRMode.Adaptive && mode != GripPoRMode.Linear))
        {
            reason = "Invalid Grip thresholds, time limits or PoR mode";
            return GripPoRStatus.Invalid;
        }
        if (current.grip >= arm) armed = true;
        if (!armed || samples.Count < 2) return GripPoRStatus.Wait;

        int end = samples.Count - 1;
        var left = samples[end - 1];
        if (!(left.grip > threshold && current.grip <= threshold)) return GripPoRStatus.Wait;
        double h = current.time - left.time;
        if (!ValidGrip(left.grip) || !ValidGap(h, maxGap))
        {
            reason = "Release interval is invalid or exceeds maximum sample gap";
            return GripPoRStatus.Invalid;
        }

        int first = end - 1;
        while (first > 0)
        {
            var a = samples[first - 1];
            var b = samples[first];
            // Stop at a plateau, a re-press or the limit of observed opening history.
            if (current.time - a.time > openingSeconds || !ValidGap(b.time - a.time, maxGap) ||
                !ValidGrip(a.grip) || a.grip <= b.grip) break;
            first--;
        }

        int count = end - first + 1;
        double fraction = (left.grip - threshold) / (left.grip - current.grip);
        var interpolation = GripPoRInterpolation.Linear;
        if (mode == GripPoRMode.Adaptive && count >= 3)
        {
            var older = samples[end - 2];
            double previousGap = left.time - older.time;
            double d0 = ((double)left.grip - older.grip) / previousGap;
            double d1 = ((double)current.grip - left.grip) / h;
            // Coefficients in u = (t - left.time) / h, so the root stays in [0, 1].
            double a, b, c;
            if (count == 3)
            {
                a = 0;
                b = (d1 - d0) * h * h / (h + previousGap);
                c = d1 * h - b;
            }
            else
            {
                // PCHIP on the last interval. Only the two neighboring secants
                // are needed for its interior slope and one-sided endpoint slope.
                double w1 = 2 * h + previousGap, w2 = h + 2 * previousGap;
                double m0 = (w1 + w2) / (w1 / d0 + w2 / d1);
                double m1 = Math.Min(0, ((2 * h + previousGap) * d1 - h * d0) / (h + previousGap));
                double delta = (double)current.grip - left.grip;
                a = h * (m0 + m1) - 2 * delta;
                b = 3 * delta - h * (2 * m0 + m1);
                c = h * m0;
            }

            if (IsNonIncreasing(a, b, c))
            {
                fraction = threshold == current.grip ? 1 : FindCrossing(a, b, c, left.grip - threshold);
                interpolation = count == 3 ? GripPoRInterpolation.Quadratic : GripPoRInterpolation.MonotoneCubic;
            }
        }

        crossing = new GripPoRCrossing
        {
            Time = left.time + h * fraction, Fraction = fraction,
            SampleCount = count, Interpolation = interpolation
        };
        return GripPoRStatus.Found;
    }

    private static bool ValidGrip(float value) => value >= 0 && value <= 1;
    private static bool ValidGap(double gap, double max) => gap > 1e-6 && gap <= max;

    private static bool IsNonIncreasing(double a, double b, double c)
    {
        const double tolerance = 1e-12;
        if (!(c <= tolerance && 3 * a + 2 * b + c <= tolerance)) return false;
        if (a >= 0) return true;
        double vertex = -b / (3 * a);
        return vertex <= 0 || vertex >= 1 || (3 * a * vertex + 2 * b) * vertex + c <= tolerance;
    }

    private static double FindCrossing(double a, double b, double c, double d)
    {
        double lo = 0, hi = 1;
        for (int i = 0; i < 40; i++)
        {
            double u = (lo + hi) * 0.5;
            if (((a * u + b) * u + c) * u + d > 0) lo = u;
            else hi = u;
        }
        return (lo + hi) * 0.5;
    }
}
