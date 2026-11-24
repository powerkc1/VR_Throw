using UnityEngine;

/// <summary>
/// R1 v0: controller-derived VIRTUAL middle-finger contact model. This is a
/// tunable input proxy, not measured finger kinematics or contact physics.
/// Opening and ball progress are integrated independently. No V1 dependency.
/// </summary>
public sealed class R1VirtualMiddleFingerModel : MonoBehaviour, IReleasePointModel
{
    [Header("Virtual middle finger - controller-local (experimental)")]
    [SerializeField] private Vector3 pathDirectionLocal = Vector3.forward;
    [SerializeField] private Vector3 palmCurlDirectionLocal = Vector3.down;
    [Min(0.01f)] [SerializeField] private float pathLengthMeters = 0.075f;
    [Min(0f)] [SerializeField] private float curlHeightMeters = 0.018f;
    [Range(0f, 0.5f)] [SerializeField] private float tipRetractionAtFullOpen = 0.2f;
    [Range(0f, 1f)] [SerializeField] private float minOpeningToExit = 0.55f;

    [Header("Grip input -> virtual opening (not real grip force)")]
    [Range(0f, 1f)] [SerializeField] private float minimumGripForArming = 0.52f;
    [Range(0f, 0.1f)] [SerializeField] private float gripNoiseDeadband = 0.012f;
    [Min(0.1f)] [SerializeField] private float gripDropToOpeningGain = 1.8f;
    [Range(0f, 0.1f)] [SerializeField] private float gripZeroThreshold = 0.025f;
    [Min(0f)] [SerializeField] private float postZeroOpeningRate = 2f;

    [Header("Arm/wrist motion -> relative ball travel (experimental)")]
    [Min(0f)] [SerializeField] private float forwardSpeedGain = 0.42f;
    [Min(0f)] [SerializeField] private float inertialAccelerationGain = 0.008f;
    [Min(0f)] [SerializeField] private float angularSpeedGain = 0.009f;
    [Min(0.01f)] [SerializeField] private float maxTravelRateMetersPerSecond = 2f;

    [Header("Guardrails")]
    [Min(0.05f)] [SerializeField] private float maxObservationSeconds = 0.50f;
    [Min(0.01f)] [SerializeField] private float maxSampleGapSeconds = 0.10f;

    private bool opening;
    private bool complete;
    private double onsetTime;
    private double lastTime;
    private float previousGrip;
    private float peakGrip;
    private float lowestGripSinceOpening;
    private Vector3 previousHandVelocity;
    private Vector3 currentOffsetWorld;
    private float openness;
    private float distanceAlongFinger;

    public bool IsOpening => opening && !complete;
    public float Openness => openness;
    public float DistanceAlongFinger => distanceAlongFinger;
    public Vector3 CurrentWorldOffset => currentOffsetWorld;
    public double OpeningOnsetTime => onsetTime;

    public void Begin(ThrowBall ball, ThrowMotionHistory history)
    {
        opening = complete = false;
        openness = distanceAlongFinger = 0f;
        currentOffsetWorld = Vector3.zero;
        onsetTime = double.NaN;
        if (history != null && history.HasSamples)
        {
            ThrowMotionSample sample = history.Latest;
            lastTime = sample.time;
            previousGrip = Mathf.Clamp01(sample.grip);
            peakGrip = previousGrip;
            lowestGripSinceOpening = previousGrip;
            previousHandVelocity = sample.handVelocity;
        }
        else
        {
            lastTime = double.NaN;
            previousGrip = peakGrip = lowestGripSinceOpening = 0f;
            previousHandVelocity = Vector3.zero;
        }
    }

    public bool Tick(ThrowMotionHistory history, out ReleasePointDecision decision)
    {
        decision = default;
        if (complete || history == null || !history.HasSamples) return false;
        ThrowMotionSample s = history.Latest;
        if (!Valid(s.time) || !Valid(s.grip) || !Valid(s.handVelocity) ||
            !Valid(s.handAngularVelocity) || !Valid(s.handRotation) ||
            !Valid(s.ballPosition) || !Valid(s.ballRotation))
            return Finish(ReleasePointDecision.Fail(s.time, "R1 invalid controller/ball sample"), out decision);

        if (double.IsNaN(lastTime))
        {
            lastTime = s.time;
            previousGrip = Mathf.Clamp01(s.grip);
            peakGrip = lowestGripSinceOpening = previousGrip;
            previousHandVelocity = s.handVelocity;
            return false;
        }
        float dt = (float)(s.time - lastTime);
        if (dt <= 0f) return false; // No new sample.
        if (dt > maxSampleGapSeconds)
        {
            if (opening)
                return Finish(ReleasePointDecision.Fail(s.time, "R1 motion sample gap"), out decision);
            lastTime = s.time;
            previousGrip = Mathf.Clamp01(s.grip);
            previousHandVelocity = s.handVelocity;
            peakGrip = Mathf.Max(peakGrip, previousGrip);
            return false;
        }

        float grip = Mathf.Clamp01(s.grip);
        peakGrip = Mathf.Max(peakGrip, grip);
        if (!opening)
        {
            // Detect cumulative decline from the held peak so SLOW deliberate
            // release remains detectable (deadband is NOT subtracted each frame).
            bool falling = grip < previousGrip;
            if (peakGrip >= minimumGripForArming && falling &&
                peakGrip - grip >= gripNoiseDeadband)
            {
                opening = true;
                onsetTime = s.time;
                lowestGripSinceOpening = peakGrip;
            }
        }

        if (opening)
        {
            if (s.time - onsetTime > maxObservationSeconds)
                return Finish(ReleasePointDecision.Fail(s.time, "R1 contact did not end before timeout"), out decision);

            // Explicitly integrate grip DECREASE rate (not grip=0 release).
            float freshDrop = Mathf.Max(0f, lowestGripSinceOpening - grip);
            lowestGripSinceOpening = Mathf.Min(lowestGripSinceOpening, grip);
            float gripDropRate = freshDrop / dt;
            float openingRate = gripDropRate * gripDropToOpeningGain;
            if (grip <= gripZeroThreshold)
                openingRate = Mathf.Max(openingRate, postZeroOpeningRate);
            openness = Mathf.Clamp01(openness + openingRate * dt);

            Vector3 axis = Normalized(pathDirectionLocal, Vector3.forward);
            Vector3 tangentWorld = s.handRotation * axis;
            Vector3 acceleration = (s.handVelocity - previousHandVelocity) / dt;
            float forwardMotion = Mathf.Max(0f, Vector3.Dot(s.handVelocity, tangentWorld));
            float inertialTravel = Mathf.Max(0f, Vector3.Dot(-acceleration, tangentWorld));
            float angularTravel = s.handAngularVelocity.magnitude;
            float rate = forwardSpeedGain * forwardMotion +
                         inertialAccelerationGain * inertialTravel +
                         angularSpeedGain * angularTravel;
            distanceAlongFinger += Mathf.Min(maxTravelRateMetersPerSecond, rate) * dt;
            distanceAlongFinger = Mathf.Min(distanceAlongFinger, pathLengthMeters);

            // The center traces a simple palm-side curved path while XRI follows the root.
            float u = Mathf.Clamp01(distanceAlongFinger / pathLengthMeters);
            Vector3 curl = Vector3.ProjectOnPlane(palmCurlDirectionLocal, axis);
            curl = Normalized(curl, Vector3.down);
            Vector3 offsetLocal = axis * distanceAlongFinger +
                curl * (curlHeightMeters * Mathf.Sin(Mathf.PI * u) * (1f - openness));
            currentOffsetWorld = s.handRotation * offsetLocal;

            // CONTACT EXIT: independent ball progress crosses the modeled tip,
            // and the finger has opened enough for the ball to clear. The tip
            // retreats as the virtual finger extends. Not a fixed-frame rule.
            float tipDistance = pathLengthMeters * (1f - tipRetractionAtFullOpen * openness);
            if (openness >= minOpeningToExit && distanceAlongFinger >= tipDistance)
                return Finish(ReleasePointDecision.Success(s.time, onsetTime,
                    s.ballPosition + currentOffsetWorld, s.ballRotation), out decision);
        }

        previousGrip = grip;
        previousHandVelocity = s.handVelocity;
        lastTime = s.time;
        return false;
    }

    private bool Finish(ReleasePointDecision result, out ReleasePointDecision decision)
    {
        complete = true;
        decision = result;
        return true;
    }

    public void End() { opening = false; complete = true; }

    private static Vector3 Normalized(Vector3 value, Vector3 fallback) =>
        value.sqrMagnitude > 0.000001f ? value.normalized : fallback;
    private static bool Valid(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    private static bool Valid(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static bool Valid(Vector3 value) => Valid(value.x) && Valid(value.y) && Valid(value.z);
    private static bool Valid(Quaternion value) =>
        Valid(value.x) && Valid(value.y) && Valid(value.z) && Valid(value.w) &&
        Mathf.Abs(value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w - 1f) < 0.1f;
}
