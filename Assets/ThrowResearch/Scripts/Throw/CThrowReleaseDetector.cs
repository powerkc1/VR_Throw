using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Locates the last down-crossing of each button's release threshold, then
/// looks backward for a sustained analog decrease that led to that crossing.
/// Input times are OBSERVED FRAME TIMES (not hardware touch/contact times).
/// </summary>
public static class CThrowReleaseDetector
{
    public struct Result
    {
        public bool success;
        public double gripCrossTime;
        public double triggerCrossTime;
        public double firstReleaseTime;
        public double completionTime;
        public double gripOnsetTime;
        public double triggerOnsetTime;
        public double onsetTime;
        public bool gripOnsetWasFallback;
        public bool triggerOnsetWasFallback;
    }

    public static Result Detect(IReadOnlyList<ThrowMotionSample> samples,
        double completionTime, float gripThreshold, float triggerThreshold,
        float lookbackSeconds, float minimumDrop, float minimumDuration,
        float noiseTolerance)
    {
        var result = new Result();
        if (samples == null || samples.Count < 2 ||
            !CThrowVelocityEstimator.IsFinite(completionTime)) return result;
        int last = samples.Count - 1;
        if (!CThrowVelocityEstimator.IsFinite(samples[last].time) ||
            !CThrowVelocityEstimator.IsFinite(samples[last].grip) ||
            !CThrowVelocityEstimator.IsFinite(samples[last].trigger) ||
            samples[last].grip > gripThreshold || samples[last].trigger > triggerThreshold)
            return result;

        int gripCross = FindCrossing(samples, last, gripThreshold, true);
        int triggerCross = FindCrossing(samples, last, triggerThreshold, false);
        if (gripCross < 1 || triggerCross < 1) return result;

        result.gripCrossTime = samples[gripCross].time;
        result.triggerCrossTime = samples[triggerCross].time;
        result.firstReleaseTime = Math.Min(result.gripCrossTime, result.triggerCrossTime);
        result.completionTime = completionTime;
        result.gripOnsetTime = FindOnset(samples, gripCross, true, lookbackSeconds,
            minimumDrop, minimumDuration, noiseTolerance);
        result.triggerOnsetTime = FindOnset(samples, triggerCross, false, lookbackSeconds,
            minimumDrop, minimumDuration, noiseTolerance);
        result.gripOnsetWasFallback = double.IsNaN(result.gripOnsetTime);
        result.triggerOnsetWasFallback = double.IsNaN(result.triggerOnsetTime);
        if (result.gripOnsetWasFallback) result.gripOnsetTime = result.gripCrossTime;
        if (result.triggerOnsetWasFallback) result.triggerOnsetTime = result.triggerCrossTime;
        result.onsetTime = Math.Min(result.gripOnsetTime, result.triggerOnsetTime);
        result.success = true;
        return result;
    }

    /// <summary>
    /// Grip-only release observation. The normal replay path requires an actual
    /// analog down-crossing. When XRI supplies an explicit SelectExit event, its
    /// timestamp is authoritative even if the Input System action disengages
    /// before the configured analog threshold is sampled.
    /// </summary>
    public static Result DetectGrip(IReadOnlyList<ThrowMotionSample> samples,
        double releaseTime, float gripThreshold, float lookbackSeconds,
        float minimumDrop, float minimumDuration, float noiseTolerance,
        bool xriReleaseEvent)
    {
        var result = new Result();
        if (samples == null || samples.Count < 2 ||
            !CThrowVelocityEstimator.IsFinite(releaseTime)) return result;
        int last = samples.Count - 1;
        while (last >= 0 && samples[last].time > releaseTime) last--;
        if (last < 1) return result;
        int crossing = FindCrossing(samples, last, gripThreshold, true);
        if (crossing < 1 && !xriReleaseEvent) return result;

        // The XRI selection event, not an unrelated Trigger crossing, defines
        // actual release. A crossing still helps find the analog opening onset.
        int index = crossing >= 1 ? crossing : last;
        result.gripCrossTime = crossing >= 1 ? samples[crossing].time : releaseTime;
        result.triggerCrossTime = double.NaN; // No Trigger release dependency.
        result.firstReleaseTime = releaseTime;
        result.completionTime = releaseTime;
        result.gripOnsetTime = FindOnset(samples, index, true, lookbackSeconds,
            minimumDrop, minimumDuration, noiseTolerance);
        result.gripOnsetWasFallback = double.IsNaN(result.gripOnsetTime);
        if (result.gripOnsetWasFallback) result.gripOnsetTime = releaseTime;
        result.triggerOnsetTime = double.NaN;
        result.triggerOnsetWasFallback = false;
        result.onsetTime = result.gripOnsetTime;
        result.success = true;
        return result;
    }

    private static int FindCrossing(IReadOnlyList<ThrowMotionSample> samples,
        int last, float threshold, bool grip)
    {
        // Backtrack through latest continuous below-threshold period.
        for (int i = last; i >= 1; i--)
        {
            float cur = grip ? samples[i].grip : samples[i].trigger;
            float prev = grip ? samples[i - 1].grip : samples[i - 1].trigger;
            if (!CThrowVelocityEstimator.IsFinite(cur) ||
                !CThrowVelocityEstimator.IsFinite(prev) || cur > threshold) return -1;
            if (prev > threshold) return i;
        }
        return -1; // Insufficient history to observe a real transition.
    }

    private static double FindOnset(IReadOnlyList<ThrowMotionSample> samples, int cross,
        bool grip, float lookbackSeconds, float minimumDrop, float minimumDuration,
        float noiseTolerance)
    {
        double crossTime = samples[cross].time;
        float endValue = grip ? samples[cross].grip : samples[cross].trigger;
        int earliestEdge = -1;
        double lastDecreasingEdgeTime = crossTime;
        for (int i = cross - 1; i >= 0; i--)
        {
            if (crossTime - samples[i].time > lookbackSeconds) break;
            float a = grip ? samples[i].grip : samples[i].trigger;
            float b = grip ? samples[i + 1].grip : samples[i + 1].trigger;
            if (!CThrowVelocityEstimator.IsFinite(a) || !CThrowVelocityEstimator.IsFinite(b)) break;
            if (b - a > noiseTolerance) break; // a meaningful forward re-press
            // Avoid extending the onset into a long held-button plateau.
            if (Math.Abs(b - a) <= 0.005f &&
                lastDecreasingEdgeTime - samples[i + 1].time > 0.035d) break;
            if (a - b > 0.005f)
            {
                earliestEdge = i;
                lastDecreasingEdgeTime = samples[i + 1].time;
            }
        }
        if (earliestEdge < 0) return double.NaN;
        float startValue = grip ? samples[earliestEdge].grip : samples[earliestEdge].trigger;
        double onsetTime = samples[earliestEdge + 1].time;
        if (startValue - endValue < minimumDrop || crossTime - onsetTime < minimumDuration)
            return double.NaN;
        return onsetTime;
    }
}
