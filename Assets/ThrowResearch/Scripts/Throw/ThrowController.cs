using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Factorial 2x2 throw orchestrator. R0/V0 is the unmodified XRI Grip Select
/// -> XRI detach path (observer only); R1 holds XRI Select with a public input
/// reader bypass until the proposed release model decides; V1 replaces only
/// the native post-detach velocity using the existing weighted C estimator.
/// Switch only between trials via SetAlgorithms() or the Inspector.
/// </summary>
public sealed class ThrowController : MonoBehaviour
{
    [Header("2 x 2 experiment mode (change BETWEEN throws)")]
    [SerializeField] private ReleaseModelKind releaseAlgorithm = ReleaseModelKind.Xri;
    [SerializeField] private VelocityModelKind velocityAlgorithm = VelocityModelKind.Xri;

    [Header("XRI / Ball / Grip")]
    [SerializeField] private XRBaseInputInteractor interactor;
    [SerializeField] private ThrowBall ball;
    [SerializeField] private ThrowInputSource inputSource;
    [SerializeField] private ThrowMotionHistory motionHistory;
    [SerializeField] private ThrowTrialManager trialManager;

    [Header("Interchangeable release modules")]
    [SerializeField] private XriReleasePointModel xriRelease;
    [SerializeField] private ProposedReleasePointModel proposedRelease;

    [Header("Interchangeable velocity modules")]
    [SerializeField] private XriVelocityModel xriVelocity;
    [SerializeField] private ProposedVelocityModel proposedVelocity;

    private GripSelectHoldReader selectGate;
    private IReleasePointModel activeRelease;
    private IInitialVelocityModel activeVelocity;
    private bool trackingGrab;
    private bool releaseDecisionReady;
    private ReleasePointDecision pendingRelease;
    private int lastExitFrame = -1;
    private ReleaseModelKind configuredRelease;
    private VelocityModelKind configuredVelocity;

    public ReleaseModelKind ReleaseAlgorithm => releaseAlgorithm;
    public VelocityModelKind VelocityAlgorithm => velocityAlgorithm;
    public string ConditionCode => releaseAlgorithm == ReleaseModelKind.Xri
        ? (velocityAlgorithm == VelocityModelKind.Xri ? "A_R0V0" : "C_R0V1")
        : (velocityAlgorithm == VelocityModelKind.Xri ? "B_R1V0" : "D_R1V1");
    public string ExperimentCondition =>
        releaseAlgorithm == ReleaseModelKind.Xri
            ? (velocityAlgorithm == VelocityModelKind.Xri ? "A - XRI/XRI" : "C - XRI/Proposed")
            : (velocityAlgorithm == VelocityModelKind.Xri ? "B - Proposed/XRI" : "D - Proposed/Proposed");

    private void OnEnable()
    {
        if (ball == null || ball.GrabInteractable == null || interactor == null ||
            inputSource == null || motionHistory == null ||
            xriRelease == null || proposedRelease == null ||
            xriVelocity == null || proposedVelocity == null)
        {
            Debug.LogError("[ThrowController] Missing 2x2 experiment references. Check TestMode scene.", this);
            enabled = false;
            return;
        }
        ball.GrabInteractable.selectEntered.AddListener(OnBallGrabbed);
        ball.GrabInteractable.selectExited.AddListener(OnBallReleased);
        if (!ConfigureSelectionReader())
        {
            enabled = false;
            return;
        }
        configuredRelease = releaseAlgorithm;
        configuredVelocity = velocityAlgorithm;
        // A native-throw setting is set BEFORE every grab and held through detach.
        ball.GrabInteractable.throwOnDetach = velocityAlgorithm == VelocityModelKind.Xri;
        Debug.Log("[ThrowController] " + ExperimentCondition, this);
    }

    private void OnDisable()
    {
        if (ball != null && ball.GrabInteractable != null)
        {
            ball.GrabInteractable.selectEntered.RemoveListener(OnBallGrabbed);
            ball.GrabInteractable.selectExited.RemoveListener(OnBallReleased);
        }
        if (interactor != null && selectGate != null &&
            ReferenceEquals(interactor.selectInput.bypass, selectGate))
            interactor.selectInput.bypass = null;
        if (selectGate != null) selectGate.HoldSelection = false;
        StopObservation();
        if (ball != null && !ball.IsHeld && ball.GrabInteractable != null)
            ball.GrabInteractable.throwOnDetach = true;
    }

    private bool ConfigureSelectionReader()
    {
        if (interactor == null) return false;
        if (selectGate != null && ReferenceEquals(interactor.selectInput.bypass, selectGate))
            interactor.selectInput.bypass = null;
        selectGate = null;
        if (releaseAlgorithm == ReleaseModelKind.Xri)
            return true; // critical: R0 has EXACTLY the native XRI input reader.

        if (interactor.selectInput.bypass != null)
        {
            Debug.LogError("[ThrowController] Select input already has a bypass; refusing R1 override.", this);
            return false;
        }
        InputActionReference reference = interactor.selectInput.inputActionReferencePerformed;
        InputAction selectAction = reference != null ? reference.action : null;
        if (selectAction == null)
        {
            Debug.LogError("[ThrowController] R1 requires a native XRI Select InputActionReference.", this);
            return false;
        }
        selectGate = new GripSelectHoldReader(selectAction);
        interactor.selectInput.bypass = selectGate;
        return true;
    }

    private void Update()
    {
        // Inspector dropdown changes in Play mode use the same guarded switch
        // path as calls from a future VR UI. Reject mid-throw edits.
        if (releaseAlgorithm != configuredRelease || velocityAlgorithm != configuredVelocity)
        {
            var requestedRelease = releaseAlgorithm;
            var requestedVelocity = velocityAlgorithm;
            releaseAlgorithm = configuredRelease;
            velocityAlgorithm = configuredVelocity;
            SetAlgorithms(requestedRelease, requestedVelocity);
        }
        if (!trackingGrab || motionHistory == null) return;
        inputSource.RefreshValues();
        motionHistory.Capture();
        if (releaseAlgorithm != ReleaseModelKind.Proposed || releaseDecisionReady) return;

        if (activeRelease.Tick(motionHistory, out ReleasePointDecision decision))
        {
            pendingRelease = decision;
            releaseDecisionReady = true;
            if (!decision.success)
            {
                // On failure, drop without applying native velocity, then reset.
                ball.GrabInteractable.throwOnDetach = false;
                Debug.LogWarning("[ThrowController] R1 cancelled: " + decision.failureReason, this);
            }
            if (selectGate != null) selectGate.HoldSelection = false;
            // XRI now performs its normal SelectExit, typically in the next update.
        }
    }

    private void OnBallGrabbed(SelectEnterEventArgs args)
    {
        if (!IsOurInteractor(args.interactorObject)) return;
        StopObservation();
        activeRelease = releaseAlgorithm == ReleaseModelKind.Xri
            ? (IReleasePointModel)xriRelease : proposedRelease;
        activeVelocity = velocityAlgorithm == VelocityModelKind.Xri
            ? (IInitialVelocityModel)xriVelocity : proposedVelocity;
        releaseDecisionReady = false;
        pendingRelease = default;
        trackingGrab = true;
        ball.GrabInteractable.throwOnDetach = activeVelocity.UsesNativeXriDetach;
        inputSource.RefreshValues();
        motionHistory.Begin(ball);
        if (activeVelocity is ProposedVelocityModel v)
            motionHistory.EnsureMinimumHistorySeconds(v.RequiredHistorySeconds);
        activeRelease.Begin(ball, motionHistory);
        if (selectGate != null) selectGate.HoldSelection = true;
    }

    private void OnBallReleased(SelectExitEventArgs args)
    {
        if (!IsOurInteractor(args.interactorObject) || !trackingGrab) return;
        lastExitFrame = Time.frameCount;
        // SelectExit is authoritative for R0; R1 already decided a boundary.
        inputSource.RefreshValues();
        motionHistory.Capture();
        ReleasePointDecision release;
        if (releaseAlgorithm == ReleaseModelKind.Xri)
            release = xriRelease.FromSelectExit(ball, Time.timeAsDouble);
        else if (releaseDecisionReady)
            release = pendingRelease;
        else
            release = ReleasePointDecision.Fail(Time.timeAsDouble,
                "XRI selection ended before Proposed release decision");

        if (selectGate != null) selectGate.HoldSelection = false;
        if (!release.success)
        {
            ball.GrabInteractable.throwOnDetach = false;
            ball.ApplyAfterXriRelease(ThrowDecision.Cancel());
        }
        else if (activeVelocity.UsesNativeXriDetach)
        {
            // V0 remains a genuine XRI native throw, NOT a cloned estimator.
            // For R1-only tests, update the final ball pose AFTER native detach
            // without replacing the native velocity or angular velocity.
            if (releaseAlgorithm == ReleaseModelKind.Proposed)
                ball.ApplyNativeReleasePoseAfterDetach(release.ballPosition, release.ballRotation);
        }
        else if (activeVelocity.TryEstimate(motionHistory, release,
            out ThrowState launch, out string reason))
        {
            ball.ApplyAfterXriRelease(ThrowDecision.Override(launch));
        }
        else
        {
            ball.ApplyAfterXriRelease(ThrowDecision.Cancel());
            Debug.LogWarning("[ThrowController] V1 cancelled: " + reason, this);
        }
        Debug.Log($"[ThrowController] {ExperimentCondition} | release={release.time:F5} | ok={release.success}", this);
        StopObservation();
    }

    private bool IsOurInteractor(object selected) => ReferenceEquals(selected, interactor);

    private void StopObservation()
    {
        if (selectGate != null) selectGate.HoldSelection = false;
        if (trackingGrab)
        {
            trackingGrab = false;
            activeRelease?.End();
            motionHistory?.End();
        }
        activeRelease = null;
        activeVelocity = null;
        releaseDecisionReady = false;
    }

    // Inspector dropdowns apply in play mode only between throws.
    // Runtime UI can call these helpers without a scene reload or recompilation.
    public bool SetAlgorithms(ReleaseModelKind release, VelocityModelKind velocity)
    {
        if (trackingGrab || (ball != null && ball.IsHeld) ||
            (trialManager != null && trialManager.TrialActive) ||
            lastExitFrame == Time.frameCount)
        {
            Debug.LogWarning("[ThrowController] Switch only between trials, when ball is not held.", this);
            return false;
        }
        ReleaseModelKind oldRelease = releaseAlgorithm;
        VelocityModelKind oldVelocity = velocityAlgorithm;
        releaseAlgorithm = release;
        velocityAlgorithm = velocity;
        if (isActiveAndEnabled && !ConfigureSelectionReader())
        {
            releaseAlgorithm = oldRelease;
            velocityAlgorithm = oldVelocity;
            ConfigureSelectionReader();
            return false;
        }
        if (ball != null && ball.GrabInteractable != null)
            ball.GrabInteractable.throwOnDetach = velocityAlgorithm == VelocityModelKind.Xri;
        configuredRelease = releaseAlgorithm;
        configuredVelocity = velocityAlgorithm;
        Debug.Log("[ThrowController] Switched to " + ExperimentCondition, this);
        return true;
    }

    public bool SelectA() => SetAlgorithms(ReleaseModelKind.Xri, VelocityModelKind.Xri);
    public bool SelectB() => SetAlgorithms(ReleaseModelKind.Proposed, VelocityModelKind.Xri);
    public bool SelectC() => SetAlgorithms(ReleaseModelKind.Xri, VelocityModelKind.Proposed);
    public bool SelectD() => SetAlgorithms(ReleaseModelKind.Proposed, VelocityModelKind.Proposed);
}
