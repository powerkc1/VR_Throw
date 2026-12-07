using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;


[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class ThrowBall : MonoBehaviour
{
    private Rigidbody rb;

    private XRGrabInteractable grabInteractable;
    private bool waitingLocked;
    private RigidbodyConstraints waitingConstraints;
    private bool waitingGravity;
    public bool IsWaitingLocked => waitingLocked;
    public bool IsManagedCancellationPending { get; private set; }
    // Fired only for live managed V1 OverrideState, AFTER deferred XRI detach.
    public event Action<ThrowState> ManagedThrowStateApplied;
    // Opt-in observers used by the new AB scene only.
    public event Action NativeDetachCompleted;
    public event Action ManagedThrowInvalidated;
    public event Action ManagedBallCollision;
    public event Action<ThrowBall, Collision> FirstContact;
    private void OnCollisionEnter(Collision collision)
    {
        ManagedBallCollision?.Invoke();
        FirstContact?.Invoke(this, collision);
    }
    private void OnCollisionStay(Collision collision) => ManagedBallCollision?.Invoke();

    // Keep the Rigidbody dynamic so XRI can restore a throwable state on detach.
    public void LockUntilGrabbed()
    {
        var body = Rigidbody;
        if (!waitingLocked) { waitingConstraints = body.constraints; waitingGravity = body.useGravity; }
        waitingLocked = true;
        if (!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.useGravity = false;
    }

    public void UnlockWaitingBall()
    {
        if (!waitingLocked) return;
        Rigidbody.constraints = waitingConstraints;
        Rigidbody.useGravity = waitingGravity;
        waitingLocked = false;
    }

    [Header("Canceled C Throw Return Point")]
    [SerializeField] private Transform cancelReturnAnchor;
    private Vector3 initialRestPosition;
    private Quaternion initialRestRotation;


    // Controller OnEnable can run before this ball's Awake during scene loading.
    public Rigidbody Rigidbody => rb != null ? rb : (rb = GetComponent<Rigidbody>());

    public XRGrabInteractable GrabInteractable => grabInteractable != null ? grabInteractable : (grabInteractable = GetComponent<XRGrabInteractable>());

    public bool IsHeld =>
        GrabInteractable != null &&
        GrabInteractable.isSelected;


    private void Awake()
    {
        rb =
            GetComponent<Rigidbody>();

        grabInteractable =
            GetComponent<XRGrabInteractable>();
        initialRestPosition = transform.position;
        initialRestRotation = transform.rotation;
    }

    public void CancelPendingThrow()
    {
        StopAllCoroutines();
        ManagedThrowInvalidated?.Invoke();
        IsManagedCancellationPending = false;
        ClearR1Preview();
    }

    private void ClearR1Preview()
    {
        var preview = GetComponent<R1HeldBallVisual>();
        if (preview != null) preview.ClearPreview();
    }


    /// <summary>
    /// 우리 시스템이 Grab을 관리하는 동안
    /// 예상치 못한 SelectExit가 발생해도
    /// 자동 Throw하지 않도록 기본값 OFF.
    /// </summary>
    public void PrepareManagedGrab()
    {
        ManagedThrowInvalidated?.Invoke();
        IsManagedCancellationPending = false;
        UnlockWaitingBall();
        GrabInteractable.throwOnDetach =
            false;
    }


    public void ExecuteThrow(
        XRBaseInteractor interactor,
        ThrowDecision decision)
    {
        switch (decision.executionType)
        {
            case ThrowExecutionType.XriNative:

                ExecuteXriNative(
                    interactor
                );

                break;


            case ThrowExecutionType.XriNativeAtPose:

                ExecuteXriNativeAtPose(interactor, decision.state.position, decision.state.rotation);

                break;

            case ThrowExecutionType.Cancel:

                CancelManagedGrab(interactor);

                break;

            case ThrowExecutionType.OverrideState:

                ExecuteOverride(
                    interactor,
                    decision.state
                );

                break;
        }
    }


    /// <summary>
    /// Cancel a managed throw (C calculation failure). No arbitrary throw velocity.
    /// Detach without XRI's auto-throw, then return to the designated rest pose.
    /// The optional anchor can be placed above a basket/pedestal in the scene.
    /// </summary>
    public void CancelManagedGrab(XRBaseInteractor interactor)
    {
        IsManagedCancellationPending = true;
        grabInteractable.throwOnDetach = false;
        interactor.EndManualInteraction();
        StartCoroutine(ReturnAfterDetach());
    }

    private IEnumerator ReturnAfterDetach()
    {
        yield return new WaitForEndOfFrame();
        ClearR1Preview();
        Vector3 homePos = cancelReturnAnchor != null ? cancelReturnAnchor.position : initialRestPosition;
        Quaternion homeRot = cancelReturnAnchor != null ? cancelReturnAnchor.rotation : initialRestRotation;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.position = homePos;
        rb.rotation = homeRot;
        transform.SetPositionAndRotation(homePos, homeRot);
        rb.Sleep();
        Physics.SyncTransforms();
    }

    // ===============================================
    // Baseline
    // ===============================================

    private void ExecuteXriNative(
        XRBaseInteractor interactor)
    {
        // XRI가 자신의 smoothing / velocity
        // 계산 결과를 Rigidbody에 적용하도록 허용.
        grabInteractable.throwOnDetach =
            true;

        interactor.EndManualInteraction();
        if (NativeDetachCompleted != null) StartCoroutine(NotifyNativeDetach());
    }
    private IEnumerator NotifyNativeDetach()
    {
        yield return new WaitForEndOfFrame();
        NativeDetachCompleted?.Invoke();
    }


    // R1V0: wait for native XRI Detach to finish, then apply ONLY the R1
    // position/rotation. Do not touch XRI's Rigidbody velocity or spin.
    private void ExecuteXriNativeAtPose(XRBaseInteractor interactor, Vector3 position, Quaternion rotation)
    {
        grabInteractable.throwOnDetach = true;
        interactor.EndManualInteraction();
        StartCoroutine(PlaceNativeDetachAtPose(position, rotation));
    }

    private IEnumerator PlaceNativeDetachAtPose(Vector3 position, Quaternion rotation)
    {
        yield return new WaitForEndOfFrame();
        ClearR1Preview();
        // Preserve the velocity generated by XRI, including its smoothing.
        // Only the modeled release pose comes from R1.
        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        Physics.SyncTransforms();
    }

    // ===============================================
    // Proposed
    // ===============================================

    private void ExecuteOverride(
        XRBaseInteractor interactor,
        ThrowState state)
    {
        // XRI velocity 적용 금지
        grabInteractable.throwOnDetach =
            false;


        // 먼저 XRI 선택 종료
        interactor.EndManualInteraction();


        // XRI Drop/Detach 처리가 완전히 끝난 뒤
        // SAME Rigidbody에 보정 상태 적용.
        StartCoroutine(
            ApplyOverrideAfterDetach(
                state
            )
        );
    }


    private IEnumerator ApplyOverrideAfterDetach(
        ThrowState state)
    {
        // XRI는 Select Exit 뒤 Detach 마무리 작업을
        // 프레임 후반에 처리할 수 있으므로 그 이후 적용.
        yield return new WaitForEndOfFrame();
        ClearR1Preview();
        ApplyState(state);
        ManagedThrowStateApplied?.Invoke(state);
    }

    public void ExecuteReplayThrow(ThrowDecision decision)
    {
        if (decision.executionType != ThrowExecutionType.OverrideState)
            throw new System.InvalidOperationException("Replay requires OverrideState.");
        if (IsHeld)
            throw new System.InvalidOperationException("Ball is XRI selected.");
        var state = decision.state;
        float norm = state.rotation.x * state.rotation.x + state.rotation.y * state.rotation.y + state.rotation.z * state.rotation.z + state.rotation.w * state.rotation.w;
        if (!Finite(state.position) || !Finite(state.velocity) || !Finite(state.angularVelocity) || float.IsNaN(norm) || Mathf.Abs(norm - 1f) > 0.01f)
            throw new System.ArgumentException("Replay ThrowState must be finite with a unit quaternion.");
        rb.isKinematic = false;
        ApplyState(decision.state);
        transform.SetPositionAndRotation(decision.state.position, decision.state.rotation);
        Physics.SyncTransforms();
    }

    private static bool Finite(Vector3 v)
    {
        return !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
               !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
               !float.IsNaN(v.z) && !float.IsInfinity(v.z);
    }
    private void ApplyState(ThrowState state)
    {


        rb.position =
            state.position;

        rb.rotation =
            state.rotation;


        rb.linearVelocity =
            state.velocity;

        rb.angularVelocity =
            state.angularVelocity;


        rb.WakeUp();


        // Teleport된 Collider Transform 동기화
        Physics.SyncTransforms();
    }
}
