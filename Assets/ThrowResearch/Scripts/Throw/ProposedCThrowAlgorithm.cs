using System;
using UnityEngine;

/// <summary>
/// Research implementation of Algorithm C: two button analog release, N post-release
/// Update frames, two kernel centers, world-space weighted vector average.
/// Calculation failure is an explicit CANCEL decision; never throws a fallback vector.
/// </summary>
public sealed class ProposedCThrowAlgorithm : MonoBehaviour, IThrowAlgorithm, IThrowHistoryRequirement
{
    [Header("Release thresholds (match Input/Grab policy)")]
    [Range(0f, 1f)] [SerializeField] private float gripReleaseThreshold = 0.2f;
    [Range(0f, 1f)] [SerializeField] private float triggerReleaseThreshold = 0.2f;
    [Range(0, 40)] [SerializeField] private int postReleaseFrames = 3;

    [Header("Analog release-onset detection (heuristic)")]
    [Min(0.01f)] [SerializeField] private float analogLookbackSeconds = 0.15f;
    [Range(0f, 1f)] [SerializeField] private float minimumAnalogDrop = 0.10f;
    [Min(0f)] [SerializeField] private float minimumAnalogDecreaseSeconds = 0.01f;
    [Range(0f, 0.25f)] [SerializeField] private float analogReboundTolerance = 0.04f;
    [Range(0f, 1f)] [SerializeField] private float releaseCenterAlpha = 0.65f;

    [Header("Effective motion onset (heuristic; tune experimentally)")]
    [Min(0.05f)] [SerializeField] private float motionSearchSeconds = 0.35f;
    [Min(0f)] [SerializeField] private float speedSmoothingSeconds = 0.035f;
    [Min(0f)] [SerializeField] private float minimumSpeedRise = 0.25f;
    [Range(0f, 1f)] [SerializeField] private float minimumSpeedRiseRatio = 0.15f;
    [Min(0f)] [SerializeField] private float minimumRiseDurationSeconds = 0.025f;

    [Header("Peak-speed center kernel")]
    [SerializeField] private CThrowVelocityEstimator.TimeWeightMode peakFalloff = CThrowVelocityEstimator.TimeWeightMode.Triangle;
    [Min(0f)] [SerializeField] private float peakWeight = 1f;
    [Min(0.001f)] [SerializeField] private float peakRadiusSeconds = 0.08f;
    [Range(0f, 0.95f)] [SerializeField] private float peakFlatTopFraction = 0.3f;
    [Min(0.001f)] [SerializeField] private float peakGaussianSigmaSeconds = 0.035f;

    [Header("Integrated release center kernel")]
    [SerializeField] private CThrowVelocityEstimator.TimeWeightMode releaseFalloff = CThrowVelocityEstimator.TimeWeightMode.Triangle;
    [Min(0f)] [SerializeField] private float releaseWeight = 1f;
    [Min(0.001f)] [SerializeField] private float releaseRadiusSeconds = 0.08f;
    [Range(0f, 0.95f)] [SerializeField] private float releaseFlatTopFraction = 0.3f;
    [Min(0.001f)] [SerializeField] private float releaseGaussianSigmaSeconds = 0.035f;

    [Header("Combine kernels (single vector mean only)")]
    [SerializeField] private CThrowVelocityEstimator.WeightCombination weightCombination = CThrowVelocityEstimator.WeightCombination.Max;
    [Min(0f)] [SerializeField] private float baseWeight = 0.10f;

    [Header("Data quality (technical guards, NOT validated research values)")]
    [Min(0.000001f)] [SerializeField] private float minSampleDeltaTime = 0.0001f;
    [Min(0.001f)] [SerializeField] private float maxSampleDeltaTime = 0.075f;
    [Min(0.1f)] [SerializeField] private float maxAcceptedSegmentSpeed = 30f;
    [Range(1, 20)] [SerializeField] private int minimumWeightedSegments = 2;

    [Header("Debug")]
    [SerializeField] private bool logThrowResult = true;
    private bool active;
    private bool completedReleaseLatched;
    private bool firstCrossPinned;
    private int releaseFrame;
    private int releaseSampleCount;
    private double releaseCompletionTime;
    private int trial;
    private CThrowReleaseDetector.Result releaseInfo;

    public CThrowVelocityEstimator.Result LastEstimate { get; private set; }
    public CThrowMotionDetector.Result LastMotion { get; private set; }
    public double LastReleaseCenterTime { get; private set; }
    public bool LastSucceeded { get; private set; }
    public string LastFailureReason { get; private set; }
    public int PostReleaseFrames => postReleaseFrames;
    public float GripReleaseThreshold => gripReleaseThreshold;
    public float TriggerReleaseThreshold => triggerReleaseThreshold;
    public float RequiredHistorySeconds => Mathf.Max(motionSearchSeconds, analogLookbackSeconds) + 0.1f;

    public void BeginThrow()
    {
        active = true;
        completedReleaseLatched = false;
        firstCrossPinned = false;
        releaseFrame = -1;
        releaseSampleCount = -1;
        releaseCompletionTime = double.NaN;
        LastSucceeded = false;
        LastFailureReason = null;
        releaseInfo = default;
        LastEstimate = default;
        LastMotion = default;
    }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active || history == null) return false;
        if (!history.HasSamples) return false;
        ThrowMotionSample latest = history.Latest;

        if (!completedReleaseLatched)
        {
            // A full re-press before the complete release begins a fresh pair.
            if (firstCrossPinned && latest.grip > gripReleaseThreshold &&
                latest.trigger > triggerReleaseThreshold)
            {
                history.UnpinCurrentHistory();
                firstCrossPinned = false;
            }
            // Retain the first-release portion even when the other button is held
            // longer than ThrowMotionHistory's normal ring-buffer window.
            if (!firstCrossPinned && (latest.grip <= gripReleaseThreshold ||
                                     latest.trigger <= triggerReleaseThreshold))
            {
                history.PinCurrentHistory();
                firstCrossPinned = true;
            }

            if (latest.grip > gripReleaseThreshold || latest.trigger > triggerReleaseThreshold)
                return false;

            completedReleaseLatched = true; // re-press after this moment does NOT cancel observation
            releaseFrame = Time.frameCount;
            releaseSampleCount = history.Count;
            releaseCompletionTime = latest.time;
            releaseInfo = CThrowReleaseDetector.Detect(history.Samples,
                releaseCompletionTime, gripReleaseThreshold, triggerReleaseThreshold,
                analogLookbackSeconds, minimumAnalogDrop,
                minimumAnalogDecreaseSeconds, analogReboundTolerance);
        }

        // Count Update frames AFTER the first both-released observation, not seconds.
        if (Time.frameCount - releaseFrame < postReleaseFrames)
            return false;

        active = false;
        trial++;
        // No fallback velocity may be emitted: failure means a cancel decision.
        if (!releaseInfo.success)
            return Cancel("Release transitions were not found in the recorded input history", out decision);
        if (postReleaseFrames > 0 && history.Count - releaseSampleCount < postReleaseFrames)
            return Cancel("Not all configured post-release frames were captured", out decision);
        if (!CThrowVelocityEstimator.IsFinite(latest.time) || latest.time < releaseCompletionTime)
            return Cancel("Invalid final observation time", out decision);
        if (postReleaseFrames > 0 && latest.time <= releaseCompletionTime)
            return Cancel("No valid samples recorded after final button release", out decision);

        // alpha interpolates within analog release onset -> final threshold crossing.
        LastReleaseCenterTime = releaseInfo.onsetTime +
            releaseCenterAlpha * (releaseCompletionTime - releaseInfo.onsetTime);

        CThrowMotionDetector.Settings motionSettings = new CThrowMotionDetector.Settings
        {
            searchSeconds = motionSearchSeconds,
            smoothingSeconds = speedSmoothingSeconds,
            minimumSpeedRise = minimumSpeedRise,
            minimumRiseRatio = minimumSpeedRiseRatio,
            minimumRiseDurationSeconds = minimumRiseDurationSeconds,
            minDeltaTime = minSampleDeltaTime,
            maxDeltaTime = maxSampleDeltaTime,
            maxAcceptedSpeed = maxAcceptedSegmentSpeed
        };
        LastMotion = CThrowMotionDetector.Detect(history.Samples, latest.time, motionSettings);
        if (!LastMotion.success)
            return Cancel(LastMotion.failureReason, out decision);

        CThrowVelocityEstimator.Settings estimatorSettings = new CThrowVelocityEstimator.Settings
        {
            peak = MakeKernel(peakFalloff, peakWeight, peakRadiusSeconds,
                peakFlatTopFraction, peakGaussianSigmaSeconds),
            release = MakeKernel(releaseFalloff, releaseWeight, releaseRadiusSeconds,
                releaseFlatTopFraction, releaseGaussianSigmaSeconds),
            combination = weightCombination,
            baseWeight = baseWeight,
            minDeltaTime = minSampleDeltaTime,
            maxDeltaTime = maxSampleDeltaTime,
            maxAcceptedSpeed = maxAcceptedSegmentSpeed,
            minValidSegments = minimumWeightedSegments
        };
        LastEstimate = CThrowVelocityEstimator.Calculate(history.Samples,
            LastMotion.startTime, latest.time, LastMotion.peakTime,
            LastReleaseCenterTime, estimatorSettings);
        if (!LastEstimate.success)
            return Cancel(LastEstimate.failureReason, out decision);

        // At actual detach, use the last observed ball position/rotation.
        // Angular ball spin is intentionally NOT inferred from controller rotation.
        if (!CThrowVelocityEstimator.IsFinite(latest.ballPosition))
            return Cancel("Non-finite ball position at detach", out decision);
        if (!ValidRotation(latest.ballRotation))
            return Cancel("Invalid ball rotation at detach", out decision);

        LastSucceeded = true;
        LastFailureReason = null;
        decision = ThrowDecision.Override(new ThrowState(
            latest.ballPosition, latest.ballRotation, LastEstimate.velocity, Vector3.zero));
        if (logThrowResult)
            Debug.Log($"[Algorithm C] Success trial={trial}, postFrames={postReleaseFrames}, " +
                $"release=[{releaseInfo.onsetTime:F4}, {releaseCompletionTime:F4}], " +
                $"tPeak={LastMotion.peakTime:F4}, tCenter={LastReleaseCenterTime:F4}, " +
                $"tStart={LastMotion.startTime:F4}, tEnd={latest.time:F4}, " +
                $"segments={LastEstimate.segmentCount}, velocity={LastEstimate.velocity}, " +
                $"onsetFallback(G/T)={releaseInfo.gripOnsetWasFallback}/{releaseInfo.triggerOnsetWasFallback}", this);
        return true;
    }

    public void EndThrow() { active = false; }

    private bool Cancel(string reason, out ThrowDecision decision)
    {
        LastSucceeded = false;
        LastFailureReason = reason;
        decision = ThrowDecision.Cancel();
        if (logThrowResult)
            Debug.LogWarning($"[Algorithm C] Cancel trial={trial}: {reason}", this);
        return true; // FINISHED with a cancel, not 'wait another frame'
    }

    private static CThrowVelocityEstimator.Kernel MakeKernel(
        CThrowVelocityEstimator.TimeWeightMode mode, float amplitude, float radius,
        float plateau, float sigma)
    {
        return new CThrowVelocityEstimator.Kernel
        {
            mode = mode, amplitude = amplitude, radiusSeconds = radius,
            flatTopFraction = plateau, gaussianSigmaSeconds = sigma
        };
    }

    private static bool ValidRotation(Quaternion q)
    {
        float sq = q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w;
        return CThrowVelocityEstimator.IsFinite(sq) && sq > 0.95f && sq < 1.05f;
    }
}
