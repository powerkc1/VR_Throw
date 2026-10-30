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

    [Header("Canceled C Throw Return Point")]
    [SerializeField] private Transform cancelReturnAnchor;
    private Vector3 initialRestPosition;
    private Quaternion initialRestRotation;


    public Rigidbody Rigidbody =>
        rb;

    public XRGrabInteractable GrabInteractable =>
        grabInteractable != null ? grabInteractable : (grabInteractable = GetComponent<XRGrabInteractable>());

    public bool IsHeld =>
        GrabInteractable != null && GrabInteractable.isSelected;


    private void Awake()
    {
        rb =
            GetComponent<Rigidbody>();

        grabInteractable =
            GetComponent<XRGrabInteractable>();
        initialRestPosition = transform.position;
        initialRestRotation = transform.rotation;
    }


    /// <summary>
    /// XRI has already deselected the ball using Grip. Never manually detach
    /// or run native XRI throw a second time. Proposed C may only override the
    /// released Rigidbody state (or cancel its result) after XRI detaches.
    /// </summary>
    public void BeginPendingProposedRelease()
    {
        StartCoroutine(HoldAfterXriDetach());
    }

    // Preserve the original C post-release observation window without letting
    // gravity move the ball before C computes its launch velocity. XRI has
    // already removed the selection at this point.
    private IEnumerator HoldAfterXriDetach()
    {
        yield return new WaitForEndOfFrame();
        if (IsHeld) yield break;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.isKinematic = true;
    }


    /// <summary>
    /// R1+V0: retain EXACT native XRI linear/angular velocity but move the
    /// final detached pose to the release model's predicted center.
    /// This is positional compensation, NOT a custom XRI velocity estimator.
    /// </summary>
    public void ApplyNativeReleasePoseAfterDetach(Vector3 position, Quaternion rotation)
    {
        StartCoroutine(ApplyNativePoseAfterDetach(position, rotation));
    }

    private IEnumerator ApplyNativePoseAfterDetach(Vector3 position, Quaternion rotation)
    {
        yield return new WaitForEndOfFrame();
        if (IsHeld || !Finite(position)) yield break;
        float n = rotation.x * rotation.x + rotation.y * rotation.y +
                  rotation.z * rotation.z + rotation.w * rotation.w;
        if (float.IsNaN(n) || Mathf.Abs(n - 1f) > 0.05f) yield break;
        // XRI Detach owns the velocity; we do not modify either velocity.
        rb.position = position;
        rb.rotation = rotation;
        transform.SetPositionAndRotation(position, rotation);
        Physics.SyncTransforms();
    }

    public void ApplyAfterXriRelease(ThrowDecision decision)
    {
        if (IsHeld)
        {
            Debug.LogWarning("[ThrowBall] Refusing late C state while ball is selected.", this);
            return;
        }
        switch (decision.executionType)
        {
            case ThrowExecutionType.OverrideState:
                StartCoroutine(ApplyOverrideAfterDetach(decision.state));
                break;
            case ThrowExecutionType.Cancel:
                StartCoroutine(ReturnAfterDetach());
                break;
            default:
                Debug.LogError("[ThrowBall] Proposed C must not request another XRI detach.", this);
                break;
        }
    }

    /// <summary>
    /// 우리 시스템이 Grab을 관리하는 동안
    /// 예상치 못한 SelectExit가 발생해도
    /// 자동 Throw하지 않도록 기본값 OFF.
    /// </summary>
    public void PrepareManagedGrab()
    {
        grabInteractable.throwOnDetach =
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
        grabInteractable.throwOnDetach = false;
        interactor.EndManualInteraction();
        StartCoroutine(ReturnAfterDetach());
    }

    private IEnumerator ReturnAfterDetach()
    {
        yield return new WaitForEndOfFrame();
        Vector3 homePos = cancelReturnAnchor != null ? cancelReturnAnchor.position : initialRestPosition;
        Quaternion homeRot = cancelReturnAnchor != null ? cancelReturnAnchor.rotation : initialRestRotation;
        rb.isKinematic = false;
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
        ApplyState(state);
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
        rb.isKinematic = false;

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