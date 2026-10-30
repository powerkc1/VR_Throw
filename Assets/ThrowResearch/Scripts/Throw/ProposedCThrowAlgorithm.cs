using System;
using UnityEngine;

/// <summary>
/// Research implementation of Algorithm C: XRI Grip SelectExit (or Grip-only
/// analog crossing in offline replay), N post-release samples, two kernel centers,
/// world-space weighted vector average.
/// Calculation failure is an explicit CANCEL decision; never throws a fallback vector.
/// </summary>
public sealed class ProposedCThrowAlgorithm : MonoBehaviour, IThrowAlgorithm, IThrowHistoryRequirement
{
    [Header("Grip-only release (XRI SelectExit in live capture)")]
    [Range(0f, 1f)] [SerializeField] private float gripReleaseThreshold = 0.2f;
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
    private int releaseSampleCount;
    private double releaseCompletionTime;
    private int trial;
    private CThrowReleaseDetector.Result releaseInfo;
    private Vector3 releaseBallPosition;
    private Quaternion releaseBallRotation;

    public CThrowVelocityEstimator.Result LastEstimate { get; private set; }
    public CThrowMotionDetector.Result LastMotion { get; private set; }
    public double LastReleaseCenterTime { get; private set; }
    public bool LastSucceeded { get; private set; }
    public string LastFailureReason { get; private set; }
    public int PostReleaseFrames => postReleaseFrames; // historical serialized field name
    public float RequiredHistorySeconds => Mathf.Max(motionSearchSeconds, analogLookbackSeconds) + 0.1f;

    public void BeginThrow()
    {
        active = true;
        completedReleaseLatched = false;
        releaseSampleCount = -1;
        releaseCompletionTime = double.NaN;
        LastSucceeded = false;
        LastFailureReason = null;
        releaseInfo = default;
        LastEstimate = default;
        LastMotion = default;
    }

    /// <summary>
    /// Called by the shared XRI SelectExit observer. The ball is already
    /// released by XRI; this method never changes selection state.
    /// </summary>
    public void NotifyXriRelease(ThrowMotionHistory history, double eventTime,
        Vector3 ballPosition, Quaternion ballRotation)
    {
        if (!active || completedReleaseLatched || history == null || !history.HasSamples) return;
        LatchRelease(history, eventTime, ballPosition, ballRotation, true);
    }

    private void LatchRelease(ThrowMotionHistory history, double eventTime,
        Vector3 ballPosition, Quaternion ballRotation, bool fromXriEvent)
    {
        completedReleaseLatched = true;
        releaseSampleCount = history.Count;
        releaseCompletionTime = eventTime;
        releaseBallPosition = ballPosition;
        releaseBallRotation = ballRotation;
        history.PinCurrentHistory();
        releaseInfo = CThrowReleaseDetector.DetectGrip(history.Samples,
            eventTime, gripReleaseThreshold, analogLookbackSeconds,
            minimumAnalogDrop, minimumAnalogDecreaseSeconds,
            analogReboundTolerance, fromXriEvent);
    }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active || history == null || !history.HasSamples) return false;
        ThrowMotionSample latest = history.Latest;

        if (!completedReleaseLatched)
        {
            // Offline CSV replay does not include Unity XRI SelectExit callbacks.
            // It uses only an observed Grip down-crossing, never Trigger.
            if (latest.grip > gripReleaseThreshold) return false;
            var observed = CThrowReleaseDetector.DetectGrip(history.Samples,
                latest.time, gripReleaseThreshold, analogLookbackSeconds,
                minimumAnalogDrop, minimumAnalogDecreaseSeconds,
                analogReboundTolerance, false);
            if (!observed.success) return false;
            LatchRelease(history, latest.time, latest.ballPosition,
                latest.ballRotation, false);
        }

        // Count samples AFTER XRI's SelectExit. There is one capture per Update
        // in live mode; offline replay also advances by sample, not frameCount.
        if (history.Count - releaseSampleCount < postReleaseFrames) return false;

        active = false;
        trial++;
        // No fallback velocity may be emitted: failure means a cancel decision.
        if (!releaseInfo.success)
            return Cancel("Grip release/onset samples are missing", out decision);
        if (!CThrowVelocityEstimator.IsFinite(latest.time) || latest.time < releaseCompletionTime)
            return Cancel("Invalid final observation time", out decision);
        if (postReleaseFrames > 0 && latest.time <= releaseCompletionTime)
            return Cancel("No valid samples recorded after final button release", out decision);

        // alpha interpolates from estimated Grip opening onset to XRI release event.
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

        // Use the ball pose captured at XRI release (not its later detached pose).
        // Angular ball spin is intentionally NOT inferred from controller rotation.
        if (!CThrowVelocityEstimator.IsFinite(releaseBallPosition))
            return Cancel("Non-finite ball position at detach", out decision);
        if (!ValidRotation(releaseBallRotation))
            return Cancel("Invalid ball rotation at detach", out decision);

        LastSucceeded = true;
        LastFailureReason = null;
        decision = ThrowDecision.Override(new ThrowState(
            releaseBallPosition, releaseBallRotation, LastEstimate.velocity, Vector3.zero));
        if (logThrowResult)
            Debug.Log($"[Algorithm C] Success trial={trial}, postFrames={postReleaseFrames}, " +
                $"release=[{releaseInfo.onsetTime:F4}, {releaseCompletionTime:F4}], " +
                $"tPeak={LastMotion.peakTime:F4}, tCenter={LastReleaseCenterTime:F4}, " +
                $"tStart={LastMotion.startTime:F4}, tEnd={latest.time:F4}, " +
                $"segments={LastEstimate.segmentCount}, velocity={LastEstimate.velocity}, " +
                $"gripOnsetFallback={releaseInfo.gripOnsetWasFallback}", this);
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
