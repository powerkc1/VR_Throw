using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Algorithm C: world-space POSITION-DELTA velocities, weighted vector mean.
/// No angle correction, speed scaling, automatic fallback, or external physics model.
/// Estimation consumes only the explicitly provided observation history.
/// </summary>
public static class CThrowVelocityEstimator
{
    // The numeric IDs of pre-existing v0.3 modes are preserved.
    public enum TimeWeightMode { Uniform = 0, Gaussian = 1, Triangle = 2, FlatTop = 3 }
    public enum WeightCombination { Max = 0, Sum = 1 }

    [Serializable]
    public struct Kernel
    {
        public TimeWeightMode mode;
        public float amplitude;
        public float radiusSeconds;
        public float flatTopFraction;
        public float gaussianSigmaSeconds;
    }

    [Serializable]
    public struct Settings
    {
        public Kernel peak;
        public Kernel release;
        public WeightCombination combination;
        public float baseWeight;
        public float minDeltaTime;
        public float maxDeltaTime;
        public float maxAcceptedSpeed;
        public int minValidSegments;
    }

    public struct Segment
    {
        public double start;
        public double end;
        public double midpoint;
        public float duration;
        public Vector3 velocity;
        public float speed;
    }

    public struct Result
    {
        public bool success;
        public Vector3 velocity;
        public int segmentCount;
        public double totalWeight;
        public double selectedFromTime;
        public double selectedThroughTime;
        public string failureReason;
    }

    public static bool IsFinite(double x) { return !double.IsNaN(x) && !double.IsInfinity(x); }
    public static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    public static bool IsFinite(Vector3 v) { return IsFinite(v.x) && IsFinite(v.y) && IsFinite(v.z); }

    public static List<Segment> BuildSegments(IReadOnlyList<ThrowMotionSample> samples,
        double from, double through, float minDeltaTime, float maxDeltaTime, float maxSpeed)
    {
        var segments = new List<Segment>();
        if (samples == null || !IsFinite(from) || !IsFinite(through) || through <= from)
            return segments;

        double minDt = Math.Max(1e-6, minDeltaTime);
        double maxDt = Math.Max(minDt, maxDeltaTime);
        for (int i = 1; i < samples.Count; i++)
        {
            ThrowMotionSample a = samples[i - 1], b = samples[i];
            double dt = b.time - a.time;
            if (!IsFinite(a.time) || !IsFinite(b.time) || !IsFinite(a.handPosition) ||
                !IsFinite(b.handPosition) || dt < minDt || dt > maxDt ||
                b.time <= from || a.time >= through)
                continue;

            Vector3 velocity = (b.handPosition - a.handPosition) / (float)dt;
            if (!IsFinite(velocity) || velocity.magnitude > maxSpeed)
                continue;

            double start = Math.Max(a.time, from), end = Math.Min(b.time, through);
            if (end <= start)
                continue;
            segments.Add(new Segment
            {
                start = start,
                end = end,
                midpoint = (start + end) * 0.5d,
                duration = (float)(end - start),
                velocity = velocity,
                speed = velocity.magnitude
            });
        }
        return segments;
    }

    /// <summary>Finite-support kernel: K(0)=1, K(radius)=0.
    /// The Gaussian is truncated and rescaled to make all modes use the same support.
    /// Uniform is a constant reference within the given valid motion interval.
    /// </summary>
    public static float EvaluateTimeKernel(TimeWeightMode mode, double sampleTime,
        double anchorTime, float radiusSeconds, float gaussianSigmaSeconds, float flatTopFraction)
    {
        if (!IsFinite(sampleTime) || !IsFinite(anchorTime)) return 0f;
        if (mode == TimeWeightMode.Uniform) return 1f;
        if (!IsFinite(radiusSeconds) || radiusSeconds <= 0f) return 0f;
        double distance = Math.Abs(sampleTime - anchorTime);
        double d = distance / radiusSeconds;
        if (d >= 1d) return 0f;
        switch (mode)
        {
            case TimeWeightMode.Triangle:
                return (float)(1d - d);
            case TimeWeightMode.FlatTop:
                double q = Mathf.Clamp(flatTopFraction, 0f, 0.95f);
                return d <= q ? 1f : (float)((1d - d) / (1d - q));
            case TimeWeightMode.Gaussian:
                double sigma = Math.Max(1e-6, gaussianSigmaSeconds);
                double edge = Math.Exp(-0.5d * Math.Pow(radiusSeconds / sigma, 2d));
                double value = Math.Exp(-0.5d * Math.Pow(distance / sigma, 2d));
                if (1d - edge < 1e-9d) return (float)(1d - d * d);
                return Mathf.Clamp01((float)((value - edge) / (1d - edge)));
            default:
                return 0f;
        }
    }

    private static float WeightedKernel(Kernel k, double time, double center)
    {
        if (!IsFinite(k.amplitude) || k.amplitude <= 0f) return 0f;
        return k.amplitude * EvaluateTimeKernel(k.mode, time, center,
            k.radiusSeconds, k.gaussianSigmaSeconds, k.flatTopFraction);
    }

    public static Result Calculate(IReadOnlyList<ThrowMotionSample> samples,
        double startTime, double endTime, double peakTime, double releaseCenterTime, Settings settings)
    {
        var result = new Result { failureReason = "Insufficient valid motion samples" };
        if (!IsFinite(peakTime) || !IsFinite(releaseCenterTime) ||
            !IsFinite(settings.baseWeight) || settings.baseWeight < 0f ||
            !IsFinite(settings.peak.amplitude) || !IsFinite(settings.release.amplitude) ||
            settings.peak.amplitude < 0f || settings.release.amplitude < 0f)
        {
            result.failureReason = "Invalid centers or weights";
            return result;
        }

        List<Segment> segments = BuildSegments(samples, startTime, endTime,
            settings.minDeltaTime, settings.maxDeltaTime, settings.maxAcceptedSpeed);
        double sumWeight = 0d, sumX = 0d, sumY = 0d, sumZ = 0d;
        int used = 0;
        double first = double.PositiveInfinity, last = double.NegativeInfinity;
        foreach (Segment s in segments)
        {
            float p = WeightedKernel(settings.peak, s.midpoint, peakTime);
            float r = WeightedKernel(settings.release, s.midpoint, releaseCenterTime);
            double combined = settings.combination == WeightCombination.Sum ? (double)p + r : Math.Max(p, r);
            double weightedSeconds = s.duration * (settings.baseWeight + combined);
            if (!IsFinite(weightedSeconds) || weightedSeconds <= 0d) continue;
            sumX += s.velocity.x * weightedSeconds;
            sumY += s.velocity.y * weightedSeconds;
            sumZ += s.velocity.z * weightedSeconds;
            sumWeight += weightedSeconds;
            first = Math.Min(first, s.start);
            last = Math.Max(last, s.end);
            used++;
        }

        result.segmentCount = used;
        result.totalWeight = sumWeight;
        if (used < Math.Max(1, settings.minValidSegments))
        {
            result.failureReason = "Too few weighted valid segments";
            return result;
        }
        if (!IsFinite(sumWeight) || sumWeight <= 1e-10)
        {
            result.failureReason = "Zero or invalid total weight";
            return result;
        }

        Vector3 estimate = new Vector3((float)(sumX / sumWeight),
            (float)(sumY / sumWeight), (float)(sumZ / sumWeight));
        if (!IsFinite(estimate))
        {
            result.failureReason = "Non-finite estimated velocity";
            return result;
        }

        result.success = true;
        result.velocity = estimate;
        result.selectedFromTime = first;
        result.selectedThroughTime = last;
        result.failureReason = null;
        return result;
    }
}
