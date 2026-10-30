using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// V1: independent estimator based on existing CThrowMotionDetector and
/// CThrowVelocityEstimator. NEVER reads samples later than Module 1's release.
/// The grip-onset/release kernels are exploratory, not validated coefficients.
/// </summary>
public sealed class ProposedVelocityModel : MonoBehaviour, IInitialVelocityModel
{
    [Header("Grip analog onset / release center")]
    [Range(0f, 1f)] [SerializeField] private float gripReleaseThreshold = 0.2f;
    [Min(0.01f)] [SerializeField] private float analogLookbackSeconds = 0.15f;
    [Range(0f, 1f)] [SerializeField] private float minimumAnalogDrop = 0.1f;
    [Min(0f)] [SerializeField] private float minimumAnalogDecreaseSeconds = 0.01f;
    [Range(0f, 0.25f)] [SerializeField] private float analogReboundTolerance = 0.04f;
    [Range(0f, 1f)] [SerializeField] private float releaseCenterAlpha = 0.65f;

    [Header("Effective motion onset (research settings)")]
    [Min(0.05f)] [SerializeField] private float motionSearchSeconds = 0.35f;
    [Min(0f)] [SerializeField] private float speedSmoothingSeconds = 0.035f;
    [Min(0f)] [SerializeField] private float minimumSpeedRise = 0.25f;
    [Range(0f, 1f)] [SerializeField] private float minimumSpeedRiseRatio = 0.15f;
    [Min(0f)] [SerializeField] private float minimumRiseDurationSeconds = 0.025f;

    [Header("Peak kernel")]
    [SerializeField] private CThrowVelocityEstimator.TimeWeightMode peakFalloff = CThrowVelocityEstimator.TimeWeightMode.Triangle;
    [Min(0f)] [SerializeField] private float peakWeight = 1f;
    [Min(0.001f)] [SerializeField] private float peakRadiusSeconds = 0.08f;
    [Range(0f, 0.95f)] [SerializeField] private float peakFlatTopFraction = 0.3f;
    [Min(0.001f)] [SerializeField] private float peakGaussianSigmaSeconds = 0.035f;

    [Header("Release kernel")]
    [SerializeField] private CThrowVelocityEstimator.TimeWeightMode releaseFalloff = CThrowVelocityEstimator.TimeWeightMode.Triangle;
    [Min(0f)] [SerializeField] private float releaseWeight = 1f;
    [Min(0.001f)] [SerializeField] private float releaseRadiusSeconds = 0.08f;
    [Range(0f, 0.95f)] [SerializeField] private float releaseFlatTopFraction = 0.3f;
    [Min(0.001f)] [SerializeField] private float releaseGaussianSigmaSeconds = 0.035f;
    [SerializeField] private CThrowVelocityEstimator.WeightCombination weightCombination = CThrowVelocityEstimator.WeightCombination.Max;
    [Min(0f)] [SerializeField] private float baseWeight = 0.1f;

    [Header("Data guards")]
    [Min(0.000001f)] [SerializeField] private float minSampleDeltaTime = 0.0001f;
    [Min(0.001f)] [SerializeField] private float maxSampleDeltaTime = 0.075f;
    [Min(0.1f)] [SerializeField] private float maxAcceptedSegmentSpeed = 30f;
    [Range(1, 20)] [SerializeField] private int minimumWeightedSegments = 2;

    public bool UsesNativeXriDetach => false;
    public float RequiredHistorySeconds => Mathf.Max(motionSearchSeconds, analogLookbackSeconds) + 0.1f;
    public CThrowVelocityEstimator.Result LastEstimate { get; private set; }
    public CThrowMotionDetector.Result LastMotion { get; private set; }
    public double LastReleaseCenterTime { get; private set; }

    public bool TryEstimate(ThrowMotionHistory history, ReleasePointDecision release,
        out ThrowState state, out string failureReason)
    {
        state = default;
        failureReason = null;
        LastEstimate = default;
        LastMotion = default;
        if (!release.success || history == null || history.Count < 3 ||
            !CThrowVelocityEstimator.IsFinite(release.time))
        { failureReason = "Invalid release or insufficient motion history"; return false; }

        // Copy only observed samples on or before the R module boundary.
        // Clipping segments alone is NOT sufficient: position deltas must also
        // exclude any sample with a future timestamp.
        double end = release.time;
        var bounded = new List<ThrowMotionSample>();
        foreach (var sample in history.Samples)
            if (sample.time <= end && CThrowVelocityEstimator.IsFinite(sample.time))
                bounded.Add(sample);
        if (bounded.Count < 3)
        { failureReason = "Fewer than 3 samples at/before release"; return false; }
        var grip = CThrowReleaseDetector.DetectGrip(bounded, end,
            gripReleaseThreshold, analogLookbackSeconds, minimumAnalogDrop,
            minimumAnalogDecreaseSeconds, analogReboundTolerance, true);
        double onset = grip.success && !grip.gripOnsetWasFallback
            ? grip.onsetTime : release.openingOnsetTime;
        if (!CThrowVelocityEstimator.IsFinite(onset) || onset > end)
            onset = end;
        LastReleaseCenterTime = onset + releaseCenterAlpha * (end - onset);

        var motionSettings = new CThrowMotionDetector.Settings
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
        LastMotion = CThrowMotionDetector.Detect(bounded, end, motionSettings);
        if (!LastMotion.success) { failureReason = LastMotion.failureReason; return false; }

        var estimatorSettings = new CThrowVelocityEstimator.Settings
        {
            peak = Kernel(peakFalloff, peakWeight, peakRadiusSeconds, peakFlatTopFraction, peakGaussianSigmaSeconds),
            release = Kernel(releaseFalloff, releaseWeight, releaseRadiusSeconds, releaseFlatTopFraction, releaseGaussianSigmaSeconds),
            combination = weightCombination, baseWeight = baseWeight,
            minDeltaTime = minSampleDeltaTime, maxDeltaTime = maxSampleDeltaTime,
            maxAcceptedSpeed = maxAcceptedSegmentSpeed, minValidSegments = minimumWeightedSegments
        };
        LastEstimate = CThrowVelocityEstimator.Calculate(bounded,
            LastMotion.startTime, end, LastMotion.peakTime, LastReleaseCenterTime,
            estimatorSettings);
        if (!LastEstimate.success) { failureReason = LastEstimate.failureReason; return false; }
        if (!CThrowVelocityEstimator.IsFinite(release.ballPosition))
        { failureReason = "Invalid release position"; return false; }
        float norm = release.ballRotation.x * release.ballRotation.x +
            release.ballRotation.y * release.ballRotation.y +
            release.ballRotation.z * release.ballRotation.z +
            release.ballRotation.w * release.ballRotation.w;
        if (!CThrowVelocityEstimator.IsFinite(norm) || Mathf.Abs(norm - 1f) > 0.05f)
        { failureReason = "Invalid release rotation"; return false; }

        // Angular velocity deliberately zero for current research model.
        state = new ThrowState(release.ballPosition,
            release.ballRotation, LastEstimate.velocity, Vector3.zero);
        return true;
    }

    private static CThrowVelocityEstimator.Kernel Kernel(
        CThrowVelocityEstimator.TimeWeightMode mode, float amplitude, float radius,
        float flat, float sigma) => new CThrowVelocityEstimator.Kernel
        { mode = mode, amplitude = amplitude, radiusSeconds = radius,
          flatTopFraction = flat, gaussianSigmaSeconds = sigma };
}
