using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Motion-onset heuristic: choose the most RECENT significant speed rise,
/// ending at a local maximum or the observed final sample. A flat or invalid
/// signal has no detected onset. No fallback window is silently substituted.
/// All thresholds are tunable hypotheses, not human biomechanics constants.
/// </summary>
public static class CThrowMotionDetector
{
    [Serializable]
    public struct Settings
    {
        public float searchSeconds;
        public float smoothingSeconds;
        public float minimumSpeedRise;
        public float minimumRiseRatio;
        public float minimumRiseDurationSeconds;
        public float minDeltaTime;
        public float maxDeltaTime;
        public float maxAcceptedSpeed;
    }

    public struct Result
    {
        public bool success;
        public double startTime;
        public double peakTime;
        public float smoothedPeakSpeed;
        public string failureReason;
    }

    public static Result Detect(IReadOnlyList<ThrowMotionSample> samples, double endTime, Settings settings)
    {
        var result = new Result { failureReason = "No sustained rising motion detected" };
        if (!CThrowVelocityEstimator.IsFinite(endTime) || settings.searchSeconds <= 0f)
            return result;

        List<CThrowVelocityEstimator.Segment> segments = CThrowVelocityEstimator.BuildSegments(
            samples, endTime - settings.searchSeconds, endTime,
            settings.minDeltaTime, settings.maxDeltaTime, settings.maxAcceptedSpeed);
        if (segments.Count < 3)
        {
            result.failureReason = "Too few motion segments for rise detection";
            return result;
        }

        float[] speed = new float[segments.Count];
        for (int i = 0; i < segments.Count; i++)
        {
            double sum = 0d, sumDuration = 0d;
            for (int j = 0; j < segments.Count; j++)
            {
                if (Math.Abs(segments[j].midpoint - segments[i].midpoint) >
                    settings.smoothingSeconds * 0.5d) continue;
                // Never smooth across an invalid sampling gap.
                if (!Continuous(segments, Math.Min(i, j), Math.Max(i, j), settings.maxDeltaTime))
                    continue;
                sum += segments[j].speed * segments[j].duration;
                sumDuration += segments[j].duration;
            }
            speed[i] = sumDuration > 0d ? (float)(sum / sumDuration) : segments[i].speed;
        }

        // Search the most recent local maximum first; final segment is a peak
        // candidate if speed is still increasing at the observation deadline.
        for (int peak = segments.Count - 1; peak >= 1; peak--)
        {
            if (peak < segments.Count - 1 &&
                (speed[peak] < speed[peak - 1] || speed[peak] < speed[peak + 1]))
                continue;
            if (peak == segments.Count - 1 && speed[peak] < speed[peak - 1])
                continue;

            // Do not look back beyond a previous significant speed peak.
            // Choose the lowest valley in the current rise episode.
            int earliest = 0;
            for (int k = peak - 1; k >= 1; k--)
            {
                if (!Continuous(segments, k - 1, k, settings.maxDeltaTime))
                { earliest = k; break; }
                if (speed[k] > speed[k - 1] && speed[k] > speed[k + 1] &&
                    speed[k] >= speed[peak] * 0.75f)
                { earliest = k; break; }
            }
            int valley = earliest;
            for (int k = earliest + 1; k < peak; k++)
                if (speed[k] < speed[valley]) valley = k;

            double riseDuration = segments[peak].midpoint - segments[valley].midpoint;
            float rise = speed[peak] - speed[valley];
            float requiredRise = Mathf.Max(settings.minimumSpeedRise,
                speed[peak] * settings.minimumRiseRatio);
            if (valley >= peak || riseDuration < settings.minimumRiseDurationSeconds ||
                rise < requiredRise)
                continue;

            // Select the actual highest observed (smoothed) speed within the
            // detected effective interval, not necessarily its final local peak.
            int strongest = valley;
            for (int j = valley + 1; j < segments.Count; j++)
                if (speed[j] > speed[strongest]) strongest = j;

            result.success = true;
            result.startTime = segments[valley].start;
            result.peakTime = segments[strongest].midpoint;
            result.smoothedPeakSpeed = speed[strongest];
            result.failureReason = null;
            return result;
        }
        return result;
    }

    private static bool Continuous(List<CThrowVelocityEstimator.Segment> segments,
        int first, int last, float maxGap)
    {
        for (int i = first + 1; i <= last; i++)
            if (segments[i].start - segments[i - 1].end > Math.Max(1e-5f, maxGap * 0.1f))
                return false;
        return true;
    }
}
