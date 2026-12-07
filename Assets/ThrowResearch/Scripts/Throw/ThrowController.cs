using UnityEngine;

using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;


public class ThrowController : MonoBehaviour
{
    [Header("Mode")]

    [SerializeField]
    private ThrowMode mode =
        ThrowMode.Baseline;


    [Header("XRI")]

    [SerializeField]
    private XRBaseInputInteractor interactor;


    [Header("Throw Ball")]

    [SerializeField]
    private ThrowBall ball;


    [Header("Input / Motion")]

    [SerializeField]
    private ThrowInputSource inputSource;

    [SerializeField]
    private ThrowMotionHistory motionHistory;


    [Header("Grab Policy")]

    [SerializeField]
    private MonoBehaviour grabPolicyBehaviour;


    [Header("Algorithms")]

    [SerializeField]
    private MonoBehaviour baselineAlgorithmBehaviour;

    [SerializeField]
    private MonoBehaviour proposedAlgorithmBehaviour;


    private IGrabPolicy grabPolicy;

    private IThrowAlgorithm baselineAlgorithm;
    private IThrowAlgorithm proposedAlgorithm;
    private MonoBehaviour scenarioAlgorithm;
    private bool experimentInteractionEnabled = true;
    private float managedGrabDistance;
    public void SetManagedGrabDistance(float distance) => managedGrabDistance = distance;
    public bool IsBallWithinGrabDistance()
    {
        if (managedGrabDistance <= 0f) return true;
        if (ball == null || interactor == null) return false;
        Vector3 hand = interactor.transform.position;
        float closest = float.PositiveInfinity;
        foreach (var collider in ball.GetComponentsInChildren<Collider>())
            if (collider.enabled && !collider.isTrigger)
                closest = Mathf.Min(closest, (collider.ClosestPoint(hand) - hand).sqrMagnitude);
        return closest <= managedGrabDistance * managedGrabDistance;
    }
    public XRBaseInputInteractor Interactor => interactor;
    public ThrowBall Ball => ball;
    public void SetAvailableBall(ThrowBall next)
    {
        if (next == null || next == ball || (ball != null && ball.IsHeld)) return;
        if (ball != null) ball.GrabInteractable.selectEntered.RemoveListener(OnBallGrabbed);
        ball = next;
        if (isActiveAndEnabled) ball.GrabInteractable.selectEntered.AddListener(OnBallGrabbed);
    }
    public ThrowMode Mode => mode;
    public MonoBehaviour BaselineAlgorithmBehaviour => baselineAlgorithmBehaviour;
    public MonoBehaviour ActiveAlgorithmBehaviour => scenarioAlgorithm != null
        ? scenarioAlgorithm
        : mode == ThrowMode.Baseline ? baselineAlgorithmBehaviour : proposedAlgorithmBehaviour;

    // Called by the trial manager only after the previous throw has been reset.
    public void SetScenarioAlgorithm(MonoBehaviour algorithm)
    {
        if (ball != null && ball.IsHeld)
            throw new System.InvalidOperationException("Cannot change algorithm while holding the ball.");
        if (algorithm is not IThrowAlgorithm)
            throw new System.ArgumentException("Algorithm must implement IThrowAlgorithm.", nameof(algorithm));
        scenarioAlgorithm = algorithm;
        // Retain the legacy mode field for existing telemetry consumers.
        mode = algorithm == baselineAlgorithmBehaviour ? ThrowMode.Baseline : ThrowMode.Proposed;
    }

    public void SetExperimentInteractionEnabled(bool value) => experimentInteractionEnabled = value;

    public void ResetManagedThrow()
    {
        ActiveAlgorithm?.EndThrow();
        motionHistory?.End();
        grabPolicy?.NotifyGrabEnded();
        if (ball == null) return;
        ball.CancelPendingThrow();
        ball.PrepareManagedGrab();
        if (interactor != null && interactor.isPerformingManualInteraction) interactor.EndManualInteraction();
        var grab = ball.GrabInteractable;
        while (grab.isSelected && grab.interactionManager != null)
            grab.interactionManager.SelectExit(grab.interactorsSelecting[0], (IXRSelectInteractable)grab);
    }


    private XRInputButtonReader.InputSourceMode
        originalSelectInputMode;


    private IThrowAlgorithm ActiveAlgorithm => scenarioAlgorithm != null
        ? scenarioAlgorithm as IThrowAlgorithm
        : mode == ThrowMode.Baseline ? baselineAlgorithm : proposedAlgorithm;


    private void Awake()
    {
        grabPolicy =
            grabPolicyBehaviour
            as IGrabPolicy;

        baselineAlgorithm =
            baselineAlgorithmBehaviour
            as IThrowAlgorithm;

        proposedAlgorithm =
            proposedAlgorithmBehaviour
            as IThrowAlgorithm;


        if (grabPolicy == null)
        {
            Debug.LogError(
                "[ThrowController] " +
                "Grab Policy가 IGrabPolicy를 구현하지 않습니다."
            );
        }


        if (baselineAlgorithm == null)
        {
            Debug.LogError(
                "[ThrowController] " +
                "Baseline Algorithm이 없습니다."
            );
        }


        if (proposedAlgorithm == null)
        {
            Debug.LogWarning(
                "[ThrowController] " +
                "Proposed Algorithm이 없습니다."
            );
        }


        // -----------------------------------------
        // XRI 자동 Select 완전히 차단
        // -----------------------------------------

        if (interactor != null)
        {
            originalSelectInputMode =
                interactor
                    .selectInput
                    .inputSourceMode;

            interactor
                .selectInput
                .inputSourceMode =
                XRInputButtonReader
                    .InputSourceMode
                    .Unused;
        }
    }

    private void OnEnable()
    {
        if (ball != null &&
            ball.GrabInteractable != null)
        {
            ball.GrabInteractable.selectEntered
                .AddListener(OnBallGrabbed);
        }
    }

    private void OnDisable()
    {
        if (ball != null &&
            ball.GrabInteractable != null)
        {
            ball.GrabInteractable.selectEntered
                .RemoveListener(OnBallGrabbed);
        }
    }

    private void OnDestroy()
    {
        // Editor 종료 시 원상복구
        if (interactor != null)
        {
            interactor
                .selectInput
                .inputSourceMode =
                originalSelectInputMode;
        }
    }


    private void Update()
    {
        if (!experimentInteractionEnabled) return;
        if (interactor == null ||
            ball == null ||
            inputSource == null ||
            motionHistory == null ||
            grabPolicy == null)
        {
            return;
        }


        // ==========================================
        // NOT HOLDING
        // ==========================================

        if (!ball.IsHeld)
        {
            TryGrab();

            return;
        }


        // ==========================================
        // HOLDING
        // ==========================================

        motionHistory.Capture();


        IThrowAlgorithm algorithm =
            ActiveAlgorithm;

        if (algorithm == null)
            return;


        if (!algorithm.TryDecide(
                motionHistory,
                out ThrowDecision decision))
        {
            // 알고리즘: 아직 놓지 마라
            return;
        }


        // 알고리즘이 "지금 던져라" 판단
        ball.ExecuteThrow(
            interactor,
            decision
        );


        algorithm.EndThrow();

        motionHistory.End();

        grabPolicy.NotifyGrabEnded();
    }


    private void TryGrab()
    {
        if (!IsBallWithinGrabDistance()) return;
        if (!grabPolicy.ShouldGrab(
                inputSource))
        {
            return;
        }


        // 공이 실제 Hover 대상인지 확인
        if (!interactor.IsHovering(
                ball.GrabInteractable))
        {
            return;
        }


        bool wasWaitingLocked = ball.IsWaitingLocked;
        ball.PrepareManagedGrab();


        // XRI 자체 Attach/Follow 기능은 그대로 사용
        interactor.StartManualInteraction(
            (IXRSelectInteractable)ball.GrabInteractable
        );
        if (!ball.IsHeld && wasWaitingLocked) ball.LockUntilGrabbed();


        //if (!ball.IsHeld)
        //{
        //    Debug.LogWarning(
        //        "[ThrowController] " +
        //        "Manual Grab 실패."
        //    );

        //    return;
        //}


        //grabPolicy.NotifyGrabStarted();


        //motionHistory.Begin(
        //    ball
        //);


        //IThrowAlgorithm algorithm =
        //    ActiveAlgorithm;

        //algorithm?.BeginThrow();
    }


    public void SetMode(
        ThrowMode newMode)
    {
        if (ball != null &&
            ball.IsHeld)
        {
            Debug.LogWarning(
                "[ThrowController] " +
                "Ball을 잡은 중에는 Mode 변경 불가."
            );

            return;
        }


        mode =
            newMode;
        scenarioAlgorithm = null;
    }

    private void OnBallGrabbed(
    SelectEnterEventArgs args)
    {
        Debug.Log("[ThrowController] Ball Grab confirmed");

        grabPolicy.NotifyGrabStarted();

        motionHistory.Begin(ball);

        IThrowAlgorithm algorithm =
            ActiveAlgorithm;

        // Apply only for algorithms that request longer sample retention.
        IThrowHistoryRequirement requirement = algorithm as IThrowHistoryRequirement;
        if (requirement != null)
            motionHistory.EnsureMinimumHistorySeconds(requirement.RequiredHistorySeconds);

        algorithm?.BeginThrow();
    }
}
