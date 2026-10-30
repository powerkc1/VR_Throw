using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// XRI owns Select (Grip), Select Exit and the physical detach in BOTH modes.
/// Baseline never calculates or applies a custom throw velocity. Proposed C
/// observes the same Select lifecycle and optionally overrides the detached
/// ball's launch state after computing its research estimate.
/// </summary>
public class ThrowController : MonoBehaviour
{
    [Header("Mode")]
    [SerializeField] private ThrowMode mode = ThrowMode.Baseline;

    [Header("XRI / Ball")]
    [SerializeField] private XRBaseInputInteractor interactor;
    [SerializeField] private ThrowBall ball;

    [Header("Recording / Algorithm C")]
    [SerializeField] private ThrowInputSource inputSource;
    [SerializeField] private ThrowMotionHistory motionHistory;
    [SerializeField] private MonoBehaviour proposedAlgorithmBehaviour;

    private IThrowAlgorithm proposedAlgorithm;
    private bool trackingGrab;
    private bool waitingForProposedDecision;

    public ThrowMode Mode => mode;

    private void Awake()
    {
        proposedAlgorithm = proposedAlgorithmBehaviour as IThrowAlgorithm;
        if (ball == null || ball.GrabInteractable == null)
            Debug.LogError("[ThrowController] Assign a ThrowBall with XRGrabInteractable.", this);
        if (mode == ThrowMode.Proposed && !(proposedAlgorithm is ProposedCThrowAlgorithm))
            Debug.LogError("[ThrowController] Live Proposed mode requires ProposedCThrowAlgorithm.", this);
        // Do NOT change interactor.selectInput: XRI reads its Input System Grip binding.
        // Do NOT call StartManualInteraction / EndManualInteraction.
    }

    private void OnEnable()
    {
        if (ball == null || ball.GrabInteractable == null) return;
        ball.GrabInteractable.selectEntered.AddListener(OnBallGrabbed);
        ball.GrabInteractable.selectExited.AddListener(OnBallReleased);
        // Baseline must be ready for XRI native detach even before the first grab.
        ball.GrabInteractable.throwOnDetach = mode == ThrowMode.Baseline;
    }

    private void OnDisable()
    {
        if (ball != null && ball.GrabInteractable != null)
        {
            ball.GrabInteractable.selectEntered.RemoveListener(OnBallGrabbed);
            ball.GrabInteractable.selectExited.RemoveListener(OnBallReleased);
            // Safe fallback if this observer component is disabled mid-experiment.
            ball.GrabInteractable.throwOnDetach = true;
        }
        StopObservation();
    }

    private void Update()
    {
        if (!trackingGrab || motionHistory == null) return;

        // Continue recording for Algorithm C's configured post-release frames,
        // even though XRI has already deselected the ball.
        motionHistory.Capture();
        if (!waitingForProposedDecision) return;

        if (proposedAlgorithm == null ||
            !proposedAlgorithm.TryDecide(motionHistory, out ThrowDecision decision)) return;

        waitingForProposedDecision = false;
        if (ball != null && !ball.IsHeld)
            ball.ApplyAfterXriRelease(decision);
        StopObservation();
    }

    private void OnBallGrabbed(SelectEnterEventArgs args)
    {
        if (!IsOurInteractor(args.interactorObject)) return;

        // A new grip means a fresh attempt. Never apply a stale C result.
        StopObservation();
        if (ball == null) return;
        ball.GrabInteractable.throwOnDetach = mode == ThrowMode.Baseline;

        if (mode != ThrowMode.Proposed) return; // Pure XRI Baseline.
        if (!(proposedAlgorithm is ProposedCThrowAlgorithm) || motionHistory == null || inputSource == null)
        {
            Debug.LogError("[ThrowController] Missing C algorithm / motion history / input source.", this);
            // Do not leave the ball in a non-throwing state on misconfiguration.
            ball.GrabInteractable.throwOnDetach = true;
            return;
        }

        trackingGrab = true;
        motionHistory.Begin(ball);
        if (proposedAlgorithm is IThrowHistoryRequirement requirement)
            motionHistory.EnsureMinimumHistorySeconds(requirement.RequiredHistorySeconds);
        proposedAlgorithm.BeginThrow();
    }

    private void OnBallReleased(SelectExitEventArgs args)
    {
        if (!IsOurInteractor(args.interactorObject)) return;
        if (mode != ThrowMode.Proposed || !trackingGrab) return;

        // XRI performs the actual Select Exit. Record its event time and ball
        // release pose rather than waiting for two button threshold crossings.
        inputSource.RefreshValues();
        motionHistory.Capture();
        var c = proposedAlgorithm as ProposedCThrowAlgorithm;
        if (c == null)
        {
            StopObservation();
            return;
        }

        c.NotifyXriRelease(motionHistory, Time.timeAsDouble,
            ball.transform.position, ball.transform.rotation);
        waitingForProposedDecision = true;
        ball.BeginPendingProposedRelease();
    }

    private bool IsOurInteractor(object selectedInteractor)
    {
        return interactor == null || ReferenceEquals(selectedInteractor, interactor);
    }

    private void StopObservation()
    {
        waitingForProposedDecision = false;
        if (!trackingGrab) return;
        trackingGrab = false;
        proposedAlgorithm?.EndThrow();
        motionHistory?.End();
    }

    public void SetMode(ThrowMode newMode)
    {
        if ((ball != null && ball.IsHeld) || waitingForProposedDecision)
        {
            Debug.LogWarning("[ThrowController] Change mode only between throws.", this);
            return;
        }
        if (newMode == ThrowMode.Proposed && !(proposedAlgorithm is ProposedCThrowAlgorithm))
        {
            Debug.LogError("[ThrowController] ProposedCThrowAlgorithm must be assigned before switching.", this);
            return;
        }
        mode = newMode;
        if (ball != null && ball.GrabInteractable != null)
            ball.GrabInteractable.throwOnDetach = mode == ThrowMode.Baseline;
    }
}
