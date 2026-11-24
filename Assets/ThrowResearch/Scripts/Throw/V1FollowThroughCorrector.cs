using UnityEngine;

/// <summary>
/// Optional V1 VR-intention correction AFTER the real XRI detach and V1 state
/// override. This force is NOT real post-contact ball physics. It is bounded,
/// short-lived, decaying, and disabled for V0 and when toggled off.
/// </summary>
public sealed class V1FollowThroughCorrector : MonoBehaviour
{
    [SerializeField] private ThrowBall ball;
    [SerializeField] private Transform handTransform;

    [Header("Experimental post-release correction")]
    [Range(0.01f, 0.5f)] [SerializeField] private float durationSeconds = 0.18f;
    [Min(0f)] [SerializeField] private float handLateralGain = 3.5f;
    [Min(0f)] [SerializeField] private float wristAngularGain = 0.30f;
    [Min(0f)] [SerializeField] private float maximumAcceleration = 6f;
    [Min(0f)] [SerializeField] private float maximumAddedDeltaVelocity = 0.65f;
    [Min(0f)] [SerializeField] private float maximumObservedHandSpeed = 12f;
    [Min(0f)] [SerializeField] private float maximumObservedAngularSpeed = 35f;

    private bool armed, active;
    private Vector3 releaseHandVelocity, direction;
    private Vector3 observedVelocity, observedAngularVelocity;
    private Vector3 previousPosition;
    private Quaternion previousRotation;
    private float previousTime, launchTime, addedVelocity;

    public bool IsActive => active;
    public void Configure(ThrowBall selectedBall, Transform hand)
    {
        CancelCorrection();
        if (isActiveAndEnabled && ball != null) ball.ManagedThrowStateApplied -= OnManagedThrowStateApplied;
        ball = selectedBall;
        handTransform = hand;
        if (isActiveAndEnabled && ball != null) ball.ManagedThrowStateApplied += OnManagedThrowStateApplied;
    }

    private void OnEnable()
    {
        if (ball != null) ball.ManagedThrowStateApplied += OnManagedThrowStateApplied;
    }
    private void OnDisable()
    {
        if (ball != null) ball.ManagedThrowStateApplied -= OnManagedThrowStateApplied;
        CancelCorrection();
    }
    public void CancelCorrection()
    {
        armed = active = false;
        addedVelocity = 0f;
    }
    public void ArmForNextV1Throw(Vector3 handVelocityAtRelease)
    {
        CancelCorrection();
        if (ball == null || handTransform == null) return;
        releaseHandVelocity = Vector3.ClampMagnitude(handVelocityAtRelease, maximumObservedHandSpeed);
        observedVelocity = releaseHandVelocity;
        observedAngularVelocity = Vector3.zero;
        previousPosition = handTransform.position;
        previousRotation = handTransform.rotation;
        previousTime = Time.time;
        armed = true;
    }
    private void OnManagedThrowStateApplied(ThrowState state)
    {
        if (!armed) return;
        armed = false;
        if (ball == null || handTransform == null || state.velocity.sqrMagnitude < 0.0001f) return;
        direction = state.velocity.normalized;
        launchTime = Time.time;
        addedVelocity = 0f;
        active = true;
    }
    private void Update()
    {
        if (!armed && !active) return;
        if (ball == null || handTransform == null) { CancelCorrection(); return; }
        float now = Time.time;
        float dt = now - previousTime;
        if (dt <= 0.0001f || dt > 0.15f)
        {
            previousPosition = handTransform.position;
            previousRotation = handTransform.rotation;
            previousTime = now;
            return;
        }
        observedVelocity = Vector3.ClampMagnitude(
            (handTransform.position - previousPosition) / dt, maximumObservedHandSpeed);
        Quaternion diff = handTransform.rotation * Quaternion.Inverse(previousRotation);
        diff.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f) angle -= 360f;
        observedAngularVelocity = Vector3.ClampMagnitude(
            axis.sqrMagnitude > 0.00001f ? axis.normalized * (angle * Mathf.Deg2Rad / dt) : Vector3.zero,
            maximumObservedAngularSpeed);
        previousPosition = handTransform.position;
        previousRotation = handTransform.rotation;
        previousTime = now;
    }
    private void FixedUpdate()
    {
        if (!active) return;
        if (ball == null || ball.IsHeld || ball.Rigidbody == null || ball.Rigidbody.isKinematic)
        {
            CancelCorrection();
            return;
        }
        float elapsed = Time.time - launchTime;
        if (elapsed >= durationSeconds || addedVelocity >= maximumAddedDeltaVelocity)
        {
            CancelCorrection();
            return;
        }
        float fade = Mathf.Clamp01(1f - elapsed / durationSeconds);
        Vector3 lateralArm = Vector3.ProjectOnPlane(observedVelocity - releaseHandVelocity, direction);
        Vector3 wrist = Vector3.Cross(observedAngularVelocity, direction);
        Vector3 acceleration = Vector3.ProjectOnPlane(
            lateralArm * handLateralGain + wrist * wristAngularGain, direction) * fade;
        acceleration = Vector3.ClampMagnitude(acceleration, maximumAcceleration);
        float deltaV = acceleration.magnitude * Time.fixedDeltaTime;
        if (deltaV <= 1e-6f) return;
        float allowance = Mathf.Max(0f, maximumAddedDeltaVelocity - addedVelocity);
        if (deltaV > allowance) acceleration *= allowance / deltaV;
        ball.Rigidbody.AddForce(acceleration, ForceMode.Acceleration);
        addedVelocity += Mathf.Min(deltaV, allowance);
    }
}
