using UnityEngine;

/// <summary>
/// R1 EXPERIMENTAL SCAFFOLD, NOT A VALIDATED BIOMECHANICAL MODEL.
/// Observes analog Grip opening, integrates a per-sample controller-motion
/// proxy (speed, acceleration, angular speed) toward a modeled fingertip, then
/// requests XRI SelectExit. The exact transfer function and finger geometry
/// are research parameters to replace later; there is NO fixed post-release
/// frame count and no dependence on the proposed velocity estimator.
/// </summary>
public sealed class ProposedReleasePointModel : MonoBehaviour, IReleasePointModel
{
    [Header("Hypothesis / geometry (controller local space)")]
    [SerializeField] private Vector3 fingerDirectionLocal = Vector3.forward;
    [Min(0.001f)] [SerializeField] private float fingerTravelMeters = 0.07f;

    [Header("Unvalidated motion-to-travel proxy")]
    [Range(0f, 1f)] [SerializeField] private float openingStartThreshold = 0.85f;
    [Range(0f, 1f)] [SerializeField] private float gripReleasedThreshold = 0.20f;
    [Min(0f)] [SerializeField] private float velocityGain = 1f;
    [Min(0f)] [SerializeField] private float accelerationGain = 0.012f;
    [Min(0f)] [SerializeField] private float rotationGain = 0.006f;
    [Min(0.01f)] [SerializeField] private float maxObservationSeconds = 0.40f;

    private ThrowBall ball;
    private bool opening;
    private bool finished;
    private double onsetTime;
    private double previousTime;
    private Vector3 previousVelocity;
    private float traveled;
    private float previousGrip;
    private float peakGrip;

    public void Begin(ThrowBall selectedBall, ThrowMotionHistory history)
    {
        ball = selectedBall;
        opening = finished = false;
        traveled = 0f;
        onsetTime = double.NaN;
        previousTime = history != null && history.HasSamples ? history.Latest.time : double.NaN;
        previousVelocity = history != null && history.HasSamples ? history.Latest.handVelocity : Vector3.zero;
        previousGrip = history != null && history.HasSamples ? history.Latest.grip : 0f;
        peakGrip = previousGrip;
    }

    public bool Tick(ThrowMotionHistory history, out ReleasePointDecision decision)
    {
        decision = default;
        if (finished || ball == null || history == null || !history.HasSamples)
            return false;

        ThrowMotionSample s = history.Latest;
        if (!CThrowVelocityEstimator.IsFinite(s.time) ||
            !CThrowVelocityEstimator.IsFinite(s.handVelocity) ||
            !CThrowVelocityEstimator.IsFinite(s.handAngularVelocity) ||
            !CThrowVelocityEstimator.IsFinite(s.grip))
            return Finish(ReleasePointDecision.Fail(s.time, "Invalid controller sample"), out decision);

        float grip = s.grip;
        peakGrip = Mathf.Max(peakGrip, grip);
        if (!opening)
        {
            // Arm only after a valid grip has been seen and a FALLING edge
            // actually occurs; a partial grip during initial grab is not release.
            bool falling = grip < previousGrip - 0.015f;
            bool armed = peakGrip >= 0.50f;
            previousGrip = grip;
            if (!armed || !falling || grip > openingStartThreshold)
            {
                previousTime = s.time;
                previousVelocity = s.handVelocity;
                return false;
            }
            opening = true;
            onsetTime = s.time;
        }

        if (s.time - onsetTime > maxObservationSeconds)
            return Finish(ReleasePointDecision.Fail(s.time, "Finger-travel observation timeout"), out decision);

        double dt = s.time - previousTime;
        if (dt > 0d && dt <= 0.1d)
        {
            Vector3 dir = s.handRotation * (fingerDirectionLocal.sqrMagnitude > 1e-8f
                ? fingerDirectionLocal.normalized : Vector3.forward);
            float forward = Mathf.Max(0f, Vector3.Dot(s.handVelocity, dir));
            float accel = (s.handVelocity - previousVelocity).magnitude / (float)dt;
            float travelRate = velocityGain * forward + accelerationGain * accel +
                rotationGain * s.handAngularVelocity.magnitude;
            traveled += travelRate * (float)dt;
        }
        previousTime = s.time;
        previousVelocity = s.handVelocity;

        // Both inferred fingertip travel AND actual Grip release are required.
        if (grip > gripReleasedThreshold || traveled < fingerTravelMeters)
            return false;

        Vector3 offset = s.handRotation * (fingerDirectionLocal.sqrMagnitude > 1e-8f
            ? fingerDirectionLocal.normalized : Vector3.forward) * fingerTravelMeters;
        Vector3 releasePosition = s.ballPosition + offset;
        return Finish(ReleasePointDecision.Success(s.time, onsetTime,
            releasePosition, s.ballRotation), out decision);
    }

    private bool Finish(ReleasePointDecision result, out ReleasePointDecision decision)
    {
        finished = true;
        decision = result;
        return true;
    }

    public void End() { ball = null; finished = false; opening = false; }
}
