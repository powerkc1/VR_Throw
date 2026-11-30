using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A grip crossing fixes the point of release. World-space chords of the held
/// ball centre estimate the stroke direction, effort, and terminal motion.
/// </summary>
public class StrokeReleaseThrowAlgorithm : MonoBehaviour, IThrowAlgorithm,
    IThrowHistoryRequirement, IThrowAlgorithmDiagnostics
{
    [SerializeField, Range(0f, 0.9f)]
    [Tooltip("Release as soon as the held controller's grip falls to this value.")]
    private float releaseGrip = 0.2f;

    [SerializeField, Range(0f, 0.6f)]
    [Tooltip("Maximum fractional speed increase when using Stroke's own speed estimate.")]
    private float maximumSpeedAssist = 0.27f;

    private const double DirectionWindow = 0.200;
    private const double EffortWindow = 0.110;
    private const double TerminalWindow = 0.040;
    private const double MaxGap = 0.050;
    private const double MinInterval = 0.001;
    private const float MaxPoseSpeed = 25f; // m/s, tracking discontinuity guard
    private const float MaxAngularSpeed = 70f; // rad/s, checked per observed rotation interval
    private const float AssistStartSpeed = 3f;
    private const float FullAssistSpeed = 9f;

    public float RequiredHistorySeconds => (float)(DirectionWindow + MaxGap);
    public string LastFailureReason { get; private set; }
    public double LastReleaseTime { get; private set; }
    public ThrowState LastReleaseState { get; private set; }
    public float LastSpeedGain { get; private set; }

    private bool active;

    public void BeginThrow()
    {
        active = true;
        LastFailureReason = string.Empty;
        LastReleaseTime = double.NaN;
        LastReleaseState = default;
        LastSpeedGain = 1f;
    }

    public void EndThrow() => active = false;

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active || history == null || !history.HasSamples) return false;
        var samples = history.Samples;
        int end = samples.Count - 1;
        var current = samples[end];
        // BeginThrow already denotes a confirmed grab. A quick open can arrive
        // on the very first tick, before another held frame has been processed.
        if (!float.IsFinite(current.grip) || current.grip > releaseGrip) return false;
        active = false;
        if (!ValidPose(current.ballPosition, current.ballRotation))
        {
            LastFailureReason = "Used native detach because the current ball pose is invalid.";
            decision = ThrowDecision.XriNative();
            return true;
        }

        if (!double.IsFinite(current.time) || !ValidPose(current.handPosition, current.handRotation))
            return Drop(current, "Missing controller pose or timestamp at release.", out decision);

        // Reconstruct the same attached point on every controller pose. This
        // includes the wrist's contribution when the ball is held off centre.
        Vector3 offset = Quaternion.Inverse(current.handRotation) * (current.ballPosition - current.handPosition);
        int first = FirstContinuousSample(samples, end, offset);
        if (first == end)
            return Drop(current, "No continuous pose interval at release.", out decision);

        var previous = samples[end - 1];
        float maxReleaseTravel = MaxPoseSpeed * (float)(current.time - previous.time);
        if (ValidPose(previous.ballPosition, previous.ballRotation) &&
            (current.ballPosition - previous.ballPosition).sqrMagnitude > maxReleaseTravel * maxReleaseTravel)
            return Drop(current, "Discontinuous ball position at release.", out decision);

        int rotationStart = end;
        while (rotationStart > first)
        {
            var a = samples[rotationStart - 1];
            var b = samples[rotationStart];
            float angle = Quaternion.Angle(a.handRotation, b.handRotation) * Mathf.Deg2Rad;
            if (angle > MaxAngularSpeed * (b.time - a.time)) break;
            rotationStart--;
        }
        // A tracking rotation jump would sweep a fictitious lever arm. The
        // controller origin still supplies usable translation across that jump.
        if (rotationStart > first) offset = Vector3.zero;

        float fraction = 1f;
        if (float.IsFinite(previous.grip) && previous.grip > releaseGrip)
            fraction = Mathf.InverseLerp(previous.grip, current.grip, releaseGrip);
        if (!ValidPose(previous.ballPosition, previous.ballRotation)) fraction = 1f;
        LastReleaseTime = previous.time + fraction * (current.time - previous.time);

        Pose release = SamplePose(samples, first, end, LastReleaseTime, offset);
        Vector3 stroke = ChordVelocity(samples, first, end, offset, release, DirectionWindow, out _);
        Vector3 effort = ChordVelocity(samples, first, end, offset, release, EffortWindow, out _);
        Vector3 terminal = ChordVelocity(samples, first, end, offset, release, TerminalWindow, out Pose terminalStart);
        float coverage = Mathf.Clamp01((float)((LastReleaseTime - samples[first].time) / DirectionWindow));
        Vector3 direction = EstimateDirection(stroke, terminal, out float strokeAlignment);
        Vector3 velocity = Vector3.zero;
        if (direction.sqrMagnitude > 0f)
        {
            if (!TryEstimateSpeed(samples, effort, terminal, strokeAlignment, coverage, out float speed))
                return Drop(current, "No valid speed estimate at release.", out decision);
            velocity = direction * speed;
        }
        double spinStartTime = Math.Max(LastReleaseTime - TerminalWindow, samples[first].time);
        Vector3 spin = samples[rotationStart].time <= spinStartTime
            ? AngularVelocity(terminalStart.rotation, release.rotation, (float)(LastReleaseTime - spinStartTime))
            : Vector3.zero;

        // The contract applies a state now. Advance only the observed fraction
        // of this frame elapsed since the grip crossed the threshold.
        Vector3 position = current.ballPosition;
        Quaternion rotation = current.ballRotation;
        if (fraction < 1f)
        {
            position = Vector3.Lerp(previous.ballPosition, current.ballPosition, fraction);
            if (rotationStart < end)
                rotation = Quaternion.Slerp(previous.ballRotation, current.ballRotation, fraction);
        }
        LastReleaseState = new ThrowState(position, rotation, velocity, spin);
        var applied = DynamicPoR.AdvanceState(LastReleaseState, (float)(current.time - LastReleaseTime));
        decision = ThrowDecision.Override(applied);
        return true;
    }

    private static Vector3 EstimateDirection(Vector3 stroke, Vector3 terminal, out float strokeAlignment)
    {
        strokeAlignment = 0f;
        float terminalSpeed = terminal.magnitude;
        if (terminalSpeed < 1e-5f) return Vector3.zero;

        // A near-perpendicular wrist turn is common in an overhand follow-through.
        // Turn the launch direction toward the terminal chord only on a reversal.
        Vector3 tipDirection = terminal / terminalSpeed;
        Vector3 strokeDirection = stroke.sqrMagnitude > 1e-10f ? stroke.normalized : tipDirection;
        strokeAlignment = Vector3.Dot(tipDirection, strokeDirection);
        float steering = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.65f, 0f, strokeAlignment));
        return Vector3.Lerp(tipDirection, strokeDirection, steering).normalized;
    }

    protected virtual bool TryEstimateSpeed(IReadOnlyList<ThrowMotionSample> samples, Vector3 effort,
        Vector3 terminal, float strokeAlignment, float coverage, out float speed)
    {
        float terminalSpeed = terminal.magnitude;
        float alignment = Mathf.Min(strokeAlignment, Vector3.Dot(terminal / terminalSpeed, effort.normalized));
        float agreement = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, 0.5f, alignment));
        float sustainedSpeed = Mathf.Min(effort.magnitude, terminalSpeed * 1.25f);
        float unassisted = Mathf.Lerp(terminalSpeed, sustainedSpeed, agreement);
        float strength = Mathf.InverseLerp(AssistStartSpeed, FullAssistSpeed, unassisted);
        LastSpeedGain = 1f + maximumSpeedAssist * Mathf.SmoothStep(0f, 1f, strength) * agreement * coverage;
        speed = unassisted * LastSpeedGain;
        return true;
    }

    private static int FirstContinuousSample(IReadOnlyList<ThrowMotionSample> samples, int end, Vector3 offset)
    {
        int first = end;
        Vector3 newerCenter = Center(samples[end], offset);
        // Keep one bounding sample beyond the requested lookback from the
        // earliest possible grip crossing in the decision interval.
        double cutoff = samples[end].time - DirectionWindow - MaxGap;
        while (first > 0 && samples[first].time > cutoff)
        {
            var older = samples[first - 1];
            double dt = samples[first].time - older.time;
            if (!double.IsFinite(dt) || dt < MinInterval || dt > MaxGap ||
                !ValidPose(older.handPosition, older.handRotation)) break;
            Vector3 olderCenter = Center(older, offset);
            float maxTravel = MaxPoseSpeed * (float)dt;
            if (!((newerCenter - olderCenter).sqrMagnitude <= maxTravel * maxTravel)) break;
            newerCenter = olderCenter;
            first--;
        }
        return first;
    }

    private Vector3 ChordVelocity(IReadOnlyList<ThrowMotionSample> samples, int first, int end,
        Vector3 offset, Pose release, double seconds, out Pose start)
    {
        double startTime = Math.Max(samples[first].time, LastReleaseTime - seconds);
        start = SamplePose(samples, first, end, startTime, offset);
        double duration = LastReleaseTime - startTime;
        return duration >= MinInterval ? (release.position - start.position) / (float)duration : Vector3.zero;
    }

    // Linear interpolation in observed world positions keeps the windows in
    // seconds at both headset and replay frame rates.
    private static Pose SamplePose(IReadOnlyList<ThrowMotionSample> samples, int first, int end,
        double time, Vector3 offset)
    {
        int upper = end;
        while (upper > first + 1 && samples[upper - 1].time > time) upper--;
        var a = samples[upper - 1];
        var b = samples[upper];
        float u = (float)((time - a.time) / (b.time - a.time));
        return new Pose(Vector3.Lerp(Center(a, offset), Center(b, offset), u),
            Quaternion.Slerp(a.handRotation, b.handRotation, u));
    }

    private static Vector3 Center(ThrowMotionSample sample, Vector3 localOffset) =>
        sample.handPosition + sample.handRotation * localOffset;

    private static Vector3 AngularVelocity(Quaternion start, Quaternion end, float duration)
    {
        if (duration < MinInterval) return Vector3.zero;
        var delta = end * Quaternion.Inverse(start);
        delta.ToAngleAxis(out float degrees, out Vector3 axis);
        degrees = Mathf.DeltaAngle(0f, degrees);
        if (Mathf.Abs(degrees) < 1e-4f) return Vector3.zero;
        return axis.normalized * (degrees * Mathf.Deg2Rad / duration);
    }

    private static bool ValidPose(Vector3 p, Quaternion q) =>
        float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z) &&
        Mathf.Abs(Quaternion.Dot(q, q) - 1f) < 0.01f;

    private bool Drop(ThrowMotionSample current, string reason, out ThrowDecision decision)
    {
        LastFailureReason = reason;
        LastReleaseTime = current.time;
        LastReleaseState = new ThrowState(current.ballPosition, current.ballRotation, Vector3.zero, Vector3.zero);
        decision = ThrowDecision.Override(LastReleaseState);
        return true;
    }
}
