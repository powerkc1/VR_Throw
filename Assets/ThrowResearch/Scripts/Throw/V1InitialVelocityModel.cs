using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// V1 initial launch model (experimental coefficients, NOT calibrated).
/// Direction is the recent world-space ball-center path; speed comes from
/// measured arm/controller POSE change, not the ball path. No post-release
/// motion enters this model. Returns failure for insufficient throwing motion.
/// </summary>
public sealed class V1InitialVelocityModel : MonoBehaviour
{
    [Header("Direction: recent world ball-center path")]
    [Min(0.025f)] [SerializeField] private float directionWindowSeconds = 0.085f;
    [Min(0.005f)] [SerializeField] private float minimumPathSpanSeconds = 0.025f;
    [Min(0.001f)] [SerializeField] private float minimumPathDisplacementMeters = 0.012f;

    [Header("Speed: hand/arm pose displacement")]
    [Min(0.025f)] [SerializeField] private float armWindowSeconds = 0.12f;
    [Range(0f, 1f)] [SerializeField] private float peakArmSpeedWeight = 0.25f;
    [Min(0.01f)] [SerializeField] private float minimumArmSpeedMetersPerSecond = 0.45f;
    [Min(0f)] [SerializeField] private float launchSpeedGain = 1.15f;
    [Min(0.5f)] [SerializeField] private float maximumLaunchSpeedMetersPerSecond = 18f;
    [Min(0.01f)] [SerializeField] private float maximumSampleGapSeconds = 0.10f;
    [Range(0f, 1f)] [SerializeField] private float angularVelocityScale = 0.20f;
    [Min(0f)] [SerializeField] private float maximumLaunchSpinRadiansPerSecond = 12f;

    public bool TryEstimate(ThrowMotionHistory history, V1BallPathHistory path,
        ReleasePointDecision release, out ThrowState state, out string failureReason)
    {
        state = default;
        failureReason = null;
        if (history == null || !history.HasSamples || path == null || path.Points.Count < 2)
            return Fail("V1 missing held-ball path or controller history", out failureReason);
        if (!release.success)
            return Fail("V1 requires a successful release", out failureReason);

        var points = path.Points;
        double t = release.time;
        Vector3 end = release.ballPosition;
        int beginIndex = points.Count - 1;
        while (beginIndex > 0 && points[beginIndex - 1].time >= t - directionWindowSeconds)
            beginIndex--;
        // At least one older observation, without using data from AFTER release.
        if (beginIndex >= points.Count - 1)
            return Fail("V1 ball path window too short", out failureReason);
        float pathSpan = (float)(t - points[beginIndex].time);
        Vector3 displacement = end - points[beginIndex].position;
        if (pathSpan < minimumPathSpanSeconds ||
            displacement.magnitude < minimumPathDisplacementMeters || !Finite(displacement))
            return Fail("V1 insufficient directional ball movement", out failureReason);

        // Weighted local path regression. Multiple points reduce instantaneous
        // tracking jitter; a more recent point receives greater weight.
        double timeMean = 0.0, weightSum = 0.0;
        Vector3 positionMean = Vector3.zero;
        for (int i = beginIndex; i < points.Count; i++)
        {
            double w = 1.0 + 2.0 * (points[i].time - points[beginIndex].time) / Math.Max(pathSpan, 1e-6f);
            timeMean += w * (points[i].time - t);
            positionMean += (float)w * points[i].position;
            weightSum += w;
        }
        timeMean /= weightSum;
        positionMean /= (float)weightSum;
        double denominator = 0.0;
        Vector3 numerator = Vector3.zero;
        for (int i = beginIndex; i < points.Count; i++)
        {
            double relative = points[i].time - t;
            double w = 1.0 + 2.0 * (points[i].time - points[beginIndex].time) / Math.Max(pathSpan, 1e-6f);
            double centered = relative - timeMean;
            denominator += w * centered * centered;
            numerator += (float)(w * centered) * (points[i].position - positionMean);
        }
        Vector3 tangent = denominator > 1e-9 ? numerator / (float)denominator : displacement / pathSpan;
        if (!Finite(tangent) || tangent.sqrMagnitude < 1e-5f)
            return Fail("V1 ball path has no reliable tangent", out failureReason);
        Vector3 direction = tangent.normalized;
        // Disallow a regression inversion due to outlier samples.
        if (Vector3.Dot(direction, displacement) <= 0f)
            direction = displacement.normalized;

        IReadOnlyList<ThrowMotionSample> samples = history.Samples;
        double summedWeightedSpeed = 0.0, summedWeight = 0.0;
        float peak = 0f;
        int validSegments = 0;
        for (int i = 1; i < samples.Count; i++)
        {
            var before = samples[i - 1];
            var after = samples[i];
            if (after.time > t || after.time < t - armWindowSeconds) continue;
            float dt = (float)(after.time - before.time);
            if (dt <= 0.0001f || dt > maximumSampleGapSeconds) continue;
            Vector3 segmentVelocity = (after.handPosition - before.handPosition) / dt;
            if (!Finite(segmentVelocity)) continue;
            // Clamp implausible tracking spikes before averaging.
            float speed = Mathf.Min(segmentVelocity.magnitude, maximumLaunchSpeedMetersPerSecond * 2f);
            float weight = Mathf.Clamp01((float)((after.time - (t - armWindowSeconds)) / armWindowSeconds)) + 0.25f;
            summedWeightedSpeed += weight * speed;
            summedWeight += weight;
            peak = Mathf.Max(peak, speed);
            validSegments++;
        }
        if (validSegments < 2 || summedWeight <= 0)
            return Fail("V1 insufficient arm motion samples", out failureReason);
        float armSpeed = Mathf.Lerp((float)(summedWeightedSpeed / summedWeight), peak, peakArmSpeedWeight);
        if (armSpeed < minimumArmSpeedMetersPerSecond)
            return Fail("V1 arm movement below minimum for a throw", out failureReason);
        float launchSpeed = Mathf.Clamp(armSpeed * launchSpeedGain,
            0f, maximumLaunchSpeedMetersPerSecond);
        var latest = history.Latest;
        Vector3 spin = Vector3.ClampMagnitude(latest.handAngularVelocity * angularVelocityScale,
            maximumLaunchSpinRadiansPerSecond);
        if (!Finite(spin)) spin = Vector3.zero;
        state = new ThrowState(release.ballPosition, release.ballRotation,
            direction * launchSpeed, spin);
        return true;
    }

    public static Vector3 EstimateReleaseHandVelocity(ThrowMotionHistory history)
    {
        if (history == null) return Vector3.zero;
        var s = history.Samples;
        for (int i = s.Count - 1; i > 0; i--)
        {
            float dt = (float)(s[i].time - s[i - 1].time);
            if (dt >= 0.001f && dt <= 0.10f)
                return (s[i].handPosition - s[i - 1].handPosition) / dt;
        }
        return Vector3.zero;
    }

    private static bool Fail(string message, out string reason) { reason = message; return false; }
    private static bool Finite(Vector3 v) =>
        !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
        !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
        !float.IsNaN(v.z) && !float.IsInfinity(v.z);
}
