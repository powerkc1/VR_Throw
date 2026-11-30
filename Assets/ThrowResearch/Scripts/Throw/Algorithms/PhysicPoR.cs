using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class PhysicPoR : MonoBehaviour, IThrowAlgorithm,
    IThrowAlgorithmDiagnostics, IThrowHistoryRequirement
{
    private enum OffsetMode
    {
        UseBallOffset,
        IgnoreOffset
    }

    private const double MinimumTimeStep = 1e-6;
    private const float MinimumSigma = 1e-6f;

    [Header("Release Detection")]
    [SerializeField, Range(0f, 1f)]
    [Tooltip("Grip 값이 이 값 이하가 되면 릴리즈합니다. 값을 높이면 Grip을 푸는 중 더 일찍 릴리즈할 수 있습니다.")]
    private float gripReleaseThreshold = 0.2f;

    [SerializeField, Range(0f, 1f)] private float armGripThreshold = 0.8f;
    [SerializeField] private GripPoRMode gripPoRMode = GripPoRMode.Adaptive;
    [SerializeField, Min(0.001f)] private float openingSearchSeconds = 0.06f;
    [SerializeField, Min(0.001f)] private float maxSampleGapSeconds = 0.05f;

    [Header("Velocity Fit")]
    [SerializeField, Min(1)]
    [Tooltip("릴리즈 샘플을 포함해 History에서 사용할 최대 샘플 수입니다. 줄이면 릴리즈 직전 움직임에 더 집중합니다.")]
    private int windowFrames = 6;

    [SerializeField, Min(MinimumSigma)]
    [Tooltip("위치 관측의 오차 척도(m)입니다. 낮을수록 위치 기록에 더 큰 가중치를 줍니다.")]
    private float positionSigma = 0.005f;

    [SerializeField, Min(MinimumSigma)]
    [Tooltip("속도 관측의 오차 척도(m/s)입니다. 낮을수록 속도 관측에 더 큰 가중치를 줍니다.")]
    private float velocitySigma = 0.25f;

    [Header("Motion Model")]
    [SerializeField]
    [Tooltip("끄면 공 중심 속도에서 각속도 × 오프셋 항을 빼고, 공의 초기 각속도를 0으로 설정합니다.")]
    private bool useAngularVelocity = true;

    [SerializeField]
    [Tooltip("Ignore Offset은 속도 추정에 컨트롤러 위치를 그대로 사용합니다. 실제 발사 위치는 공의 릴리즈 위치를 유지합니다.")]
    private OffsetMode offsetMode = OffsetMode.UseBallOffset;

    [SerializeField] private Transform runtimeVelocityReference;

    [Tooltip("Return state at the decision sample time, since ThrowDecision carries no release timestamp.")]
    [SerializeField] private bool advanceToDecisionTime = true;
    [SerializeField, Min(1)] private float maxLaunchSpeed = 50f;

    private bool active;
    private GripPoRDetector detector;

    public string LastFailureReason { get; private set; }
    public double LastReleaseTime { get; private set; }
    public GripPoRInterpolation LastGripInterpolation { get; private set; }
    public int LastGripSampleCount { get; private set; }
    public ThrowState LastReleaseState { get; private set; }
    public bool UsedVelocityFallback { get; private set; }
    public float RequiredHistorySeconds => Mathf.Max(0.35f, openingSearchSeconds + maxSampleGapSeconds);

    public int WindowFrames
    {
        get => Math.Max(1, windowFrames);
        set
        {
            if (value < 1)
                throw new ArgumentOutOfRangeException(nameof(value), "Window size must be at least one sample.");

            windowFrames = value;
        }
    }

    public void BeginThrow()
    {
        active = true;
        detector = default;
        LastFailureReason = "";
        LastReleaseTime = double.NaN;
        LastGripInterpolation = GripPoRInterpolation.Linear;
        LastGripSampleCount = 0;
        LastReleaseState = default;
        UsedVelocityFallback = false;
    }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active || history == null || !history.HasSamples)
            return false;

        IReadOnlyList<ThrowMotionSample> samples = history.Samples;
        var status = detector.Observe(samples, gripReleaseThreshold, armGripThreshold,
            openingSearchSeconds, maxSampleGapSeconds, gripPoRMode, out var crossing, out var reason);
        if (status == GripPoRStatus.Wait) return false;

        // A failed estimate must not keep the ball held after the release input.
        active = false;
        if (status == GripPoRStatus.Invalid)
        {
            LastFailureReason = reason;
            decision = ThrowDecision.Cancel();
            return true;
        }

        int releaseIndex = samples.Count - 1;
        int firstIndex = Math.Max(0, samples.Count - WindowFrames);
        LastReleaseTime = crossing.Time;
        LastGripInterpolation = crossing.Interpolation;
        LastGripSampleCount = crossing.SampleCount;
        bool estimated = TryComputeLaunch(samples, firstIndex, releaseIndex, crossing, out var launch, out bool fallback);
        UsedVelocityFallback = fallback;
        if (!estimated)
        {
            LastFailureReason = "Invalid Physical PoR launch state";
            decision = ThrowDecision.Cancel();
            return true;
        }

        LastReleaseState = launch;
        if (advanceToDecisionTime)
            launch = DynamicPoR.AdvanceState(launch, (float)(samples[releaseIndex].time - crossing.Time));
        if (!IsFinite(launch.position) || !IsFinite(launch.velocity) || !IsValidRotation(launch.rotation))
        {
            LastFailureReason = "Nonfinite applied state";
            decision = ThrowDecision.Cancel();
            return true;
        }
        decision = ThrowDecision.Override(launch);
        return true;
    }

    public void EndThrow()
    {
        active = false;
    }

    // A caller that already owns release detection can sample the same pre-gravity
    // speed independently of this component's live detector and diagnostics.
    internal bool TryGetReleaseSpeed(IReadOnlyList<ThrowMotionSample> samples, out float speed)
    {
        speed = 0f;
        var speedDetector = GripPoRDetector.ForConfirmedGrab;
        if (speedDetector.Observe(samples, gripReleaseThreshold, armGripThreshold, openingSearchSeconds,
                maxSampleGapSeconds, gripPoRMode, out var crossing, out _) != GripPoRStatus.Found)
            return false;

        int first = Math.Max(0, samples.Count - WindowFrames);
        if (!TryComputeLaunch(samples, first, samples.Count - 1, crossing, out var launch, out _))
            return false;
        speed = launch.velocity.magnitude;
        return true;
    }

    private bool TryComputeLaunch(
        IReadOnlyList<ThrowMotionSample> samples,
        int firstIndex,
        int releaseIndex,
        GripPoRCrossing crossing,
        out ThrowState launch, out bool usedFallback)
    {
        launch = default;
        usedFallback = false;
        ThrowMotionSample release = samples[releaseIndex];
        bool useOffset = offsetMode == OffsetMode.UseBallOffset;
        if (!IsFinite(release.ballPosition) || !IsValidRotation(release.ballRotation) ||
            !IsFinite(release.handPosition) || (useOffset && !IsValidRotation(release.handRotation)) ||
            !double.IsFinite(release.time))
            return false;

        Vector3 localOffset = useOffset
            ? Quaternion.Inverse(release.handRotation) * (release.ballPosition - release.handPosition)
            : Vector3.zero;
        ThrowMotionSample before = samples[releaseIndex - 1];
        if (!IsFinite(before.ballPosition) || !IsValidRotation(before.ballRotation))
            return false;
        float u = (float)crossing.Fraction;
        if (!TryFitReleaseVelocity(samples, firstIndex, releaseIndex, localOffset, crossing.Time, out Vector3 velocity))
        {
            // Use the observed endpoint velocities if the Physical fit is singular.
            int fallbackStart = Math.Min(firstIndex, releaseIndex - 1);
            if (!TryGetReleaseVelocity(samples, fallbackStart, releaseIndex - 1, localOffset, out Vector3 v0) ||
                !TryGetReleaseVelocity(samples, fallbackStart, releaseIndex, localOffset, out Vector3 v1))
                return false;
            velocity = Vector3.Lerp(v0, v1, u);
            usedFallback = true;
        }
        if (!float.IsFinite(maxLaunchSpeed) || maxLaunchSpeed <= 0 || velocity.magnitude > maxLaunchSpeed)
            return false;

        Vector3 w0 = ToWorld(before.handAngularVelocity);
        Vector3 w1 = ToWorld(release.handAngularVelocity);
        Vector3 angularVelocity = useAngularVelocity && IsFinite(w0) && IsFinite(w1)
            ? Vector3.Lerp(w0, w1, u)
            : Vector3.zero;
        launch = new ThrowState(Vector3.Lerp(before.ballPosition, release.ballPosition, u),
            Quaternion.Slerp(before.ballRotation, release.ballRotation, u), velocity, angularVelocity);
        return true;
    }

    private bool TryFitReleaseVelocity(
        IReadOnlyList<ThrowMotionSample> samples, int firstIndex, int releaseIndex,
        Vector3 localOffset, double porTime, out Vector3 velocity)
    {
        velocity = default;
        ThrowMotionSample release = samples[releaseIndex];
        Vector3 releaseCenter = offsetMode == OffsetMode.UseBallOffset ? release.ballPosition : release.handPosition;
        double duration = release.time - samples[firstIndex].time;
        if (!double.IsFinite(duration) || duration <= MinimumTimeStep)
            return false;

        // Fit in normalized time u = (t - release.time) / duration. The fitted
        // slope at the inferred PoR is divided by duration to recover metres per second.
        Span<double> normal = stackalloc double[9];
        Span<double> rhs = stackalloc double[9];
        normal.Clear();
        rhs.Clear();
        double positionScale = Math.Max(positionSigma, MinimumSigma);
        double velocityScale = Math.Max(velocitySigma, MinimumSigma);
        double positionWeight = 1 / (positionScale * positionScale);
        double velocityWeight = 1 / (velocityScale * velocityScale);
        double nextTime = double.PositiveInfinity;

        for (int i = releaseIndex; i >= firstIndex; i--)
        {
            ThrowMotionSample sample = samples[i];
            if (!double.IsFinite(sample.time) || nextTime - sample.time <= MinimumTimeStep ||
                !TryGetBallCenter(sample, localOffset, out Vector3 center, out Vector3 worldOffset))
                continue;

            nextTime = sample.time;
            double u = (sample.time - release.time) / duration;
            AddObservation(normal, rhs, 1, u, 0.5 * u * u,
                center - releaseCenter, positionWeight);

            if (TryGetBallVelocity(sample, worldOffset, out Vector3 observedVelocity))
            {
                AddObservation(normal, rhs, 0, 1 / duration, u / duration,
                    observedVelocity, velocityWeight);
            }
            else if (TryGetIntervalVelocity(samples, firstIndex, i, localOffset, center,
                         out Vector3 intervalVelocity, out double midpoint))
            {
                double midpointU = (midpoint - release.time) / duration;
                AddObservation(normal, rhs, 0, 1 / duration, midpointU / duration,
                    intervalVelocity, velocityWeight);
            }
        }

        double uPor = (porTime - release.time) / duration;
        return TrySolveVelocity(normal, rhs, duration, uPor, out velocity);
    }

    private static void AddObservation(
        Span<double> normal, Span<double> rhs, double a, double b, double c,
        Vector3 value, double weight)
    {
        normal[0] += weight * a * a;
        normal[3] += weight * b * a;
        normal[4] += weight * b * b;
        normal[6] += weight * c * a;
        normal[7] += weight * c * b;
        normal[8] += weight * c * c;

        rhs[0] += weight * a * value.x;
        rhs[1] += weight * a * value.y;
        rhs[2] += weight * a * value.z;
        rhs[3] += weight * b * value.x;
        rhs[4] += weight * b * value.y;
        rhs[5] += weight * b * value.z;
        rhs[6] += weight * c * value.x;
        rhs[7] += weight * c * value.y;
        rhs[8] += weight * c * value.z;
    }

    private static bool TrySolveVelocity(
        ReadOnlySpan<double> normal, ReadOnlySpan<double> rhs, double duration, double uPor, out Vector3 velocity)
    {
        velocity = default;
        // Cholesky factorization of the 3x3 weighted normal matrix.
        double tolerance = Math.Max(normal[0], Math.Max(normal[4], normal[8])) * 1e-12;
        if (!(normal[0] > tolerance))
            return false;

        double l00 = Math.Sqrt(normal[0]);
        double l10 = normal[3] / l00;
        double l20 = normal[6] / l00;
        double pivot1 = normal[4] - l10 * l10;
        if (!(pivot1 > tolerance))
            return false;

        double l11 = Math.Sqrt(pivot1);
        double l21 = (normal[7] - l20 * l10) / l11;
        double pivot2 = normal[8] - l20 * l20 - l21 * l21;
        if (!(pivot2 > tolerance))
            return false;

        for (int axis = 0; axis < 3; axis++)
        {
            double y0 = rhs[axis] / l00;
            double y1 = (rhs[3 + axis] - l10 * y0) / l11;
            double acceleration = (rhs[6 + axis] - l20 * y0 - l21 * y1) / pivot2;
            double fittedSlope = (y1 - l21 * acceleration) / l11;
            velocity[axis] = (float)((fittedSlope + acceleration * uPor) / duration);
        }

        return IsFinite(velocity);
    }

    private bool TryGetReleaseVelocity(
        IReadOnlyList<ThrowMotionSample> samples, int firstIndex, int releaseIndex,
        Vector3 localOffset, out Vector3 velocity)
    {
        ThrowMotionSample release = samples[releaseIndex];
        if (!TryGetBallCenter(release, localOffset, out Vector3 center, out Vector3 worldOffset))
        {
            velocity = default;
            return false;
        }

        return TryGetBallVelocity(release, worldOffset, out velocity) ||
            TryGetIntervalVelocity(samples, firstIndex, releaseIndex, localOffset,
                center, out velocity, out _);
    }

    private static bool TryGetIntervalVelocity(
        IReadOnlyList<ThrowMotionSample> samples, int firstIndex, int index, Vector3 localOffset,
        Vector3 center, out Vector3 velocity, out double midpoint)
    {
        velocity = default;
        midpoint = default;
        if (index <= firstIndex)
            return false;

        ThrowMotionSample previous = samples[index - 1];
        double dt = samples[index].time - previous.time;
        if (!double.IsFinite(dt) || dt <= MinimumTimeStep ||
            !TryGetBallCenter(previous, localOffset, out Vector3 previousCenter, out _))
            return false;

        velocity = (center - previousCenter) / (float)dt;
        midpoint = previous.time + 0.5 * dt;
        return IsFinite(velocity);
    }

    private static bool TryGetBallCenter(
        ThrowMotionSample sample, Vector3 localOffset, out Vector3 center, out Vector3 worldOffset)
    {
        center = default;
        worldOffset = default;
        if (!IsFinite(sample.handPosition))
            return false;

        if (!localOffset.Equals(Vector3.zero))
        {
            if (!IsValidRotation(sample.handRotation))
                return false;

            worldOffset = sample.handRotation * localOffset;
        }

        center = sample.handPosition + worldOffset;
        return IsFinite(center);
    }

    private bool TryGetBallVelocity(ThrowMotionSample sample, Vector3 worldOffset, out Vector3 velocity)
    {
        velocity = ToWorld(sample.handVelocity);
        if (useAngularVelocity && !worldOffset.Equals(Vector3.zero))
            velocity += Vector3.Cross(ToWorld(sample.handAngularVelocity), worldOffset);

        return IsFinite(velocity);
    }

    private Vector3 ToWorld(Vector3 velocity) =>
        runtimeVelocityReference == null
            ? velocity : runtimeVelocityReference.rotation * velocity;

    private static bool IsValidRotation(Quaternion rotation) =>
        Mathf.Abs(Quaternion.Dot(rotation, rotation) - 1f) <= 0.01f;

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
}
