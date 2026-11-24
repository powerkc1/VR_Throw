using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Manual 2x2 practice: right B short/long toggles R1/V1;
/// right thumbstick click toggles V1 post-release correction. A remains recording.
/// Keyboard: B short/long, X correction, 1-4 direct condition selection.</summary>
public sealed class FourWayModeSelector : MonoBehaviour
{
    [SerializeField] private FourWayThrowAlgorithm algorithm;
    [SerializeField] private ThrowTrialManager trialManager;
    [SerializeField] private ThrowBall ball;
    [SerializeField] private TrialParticipantGuidance guidance;
    public const double LongPressSeconds = 0.5;
    private InputAction modeAction, correctionAction;
    private bool pressValid;
    private double pressedAt;
    private InputDevice pressedDevice;

    private void Awake()
    {
        modeAction = new InputAction("ToggleR1OrV1", InputActionType.Button,
            "<XRController>{RightHand}/secondaryButton");
        modeAction.AddBinding("<Keyboard>/b");
        correctionAction = new InputAction("ToggleV1FollowThrough", InputActionType.Button,
            "<XRController>{RightHand}/{Primary2DAxisClick}");
        correctionAction.AddBinding("<Keyboard>/x");

    }

    private void OnEnable()
    {
        modeAction.performed += OnModePressed;
        modeAction.canceled += OnModeReleased;
        modeAction.Enable();
        correctionAction?.Enable();
    }
    private void OnDisable()
    {
        pressValid = false;
        pressedDevice = null;
        modeAction.performed -= OnModePressed;
        modeAction.canceled -= OnModeReleased;
        modeAction.Disable();
        correctionAction?.Disable();
        guidance?.SetFourWayMode(null, false, false);
    }
    private void OnDestroy()
    {
        modeAction?.Dispose();
        correctionAction?.Dispose();
    }

    private bool CanSwitch => algorithm != null && ball != null && !ball.IsHeld &&
        trialManager != null && trialManager.CanSwitchFourWayCondition(algorithm);

    // Conditions encode R1 in bit 0 and V1 in bit 1. Toggle only one module.
    public static FourWayThrowAlgorithm.Condition ConditionAfterPress(
        FourWayThrowAlgorithm.Condition current, double durationSeconds) =>
        (FourWayThrowAlgorithm.Condition)((int)current ^ (durationSeconds >= LongPressSeconds ? 2 : 1));

    private void OnModePressed(InputAction.CallbackContext context)
    {
        pressValid = CanSwitch;
        pressedAt = context.time;
        pressedDevice = context.control.device;
    }

    private void OnModeReleased(InputAction.CallbackContext context)
    {
        bool valid = pressValid && CanSwitch && pressedDevice != null && pressedDevice.added &&
            context.control?.device == pressedDevice;
        pressValid = false;
        pressedDevice = null;
        // Commit once, on release, using input timestamps rather than frame duration.
        if (valid) algorithm.SetCondition(ConditionAfterPress(algorithm.CurrentCondition, context.time - pressedAt));
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) { pressValid = false; pressedDevice = null; }
    }

    private void Update()
    {
        bool ready = CanSwitch;
        if (!ready) pressValid = false;
        if (ready)
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R0V0);
                else if (kb.digit2Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R1V0);
                else if (kb.digit3Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R0V1);
                else if (kb.digit4Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R1V1);
            }
            if (correctionAction.WasPressedThisFrame() && ((int)algorithm.CurrentCondition & 2) != 0)
                algorithm.SetFollowThroughEnabled(!algorithm.FollowThroughEnabled);
        }
        RefreshGuidance();
    }

    private void RefreshGuidance()
    {
        if (guidance == null || algorithm == null || trialManager == null) return;
        if (!trialManager.IsFourWayManualSession || trialManager.Stage == ThrowTrialStage.Stopped)
        {
            guidance.SetFourWayMode(null, false, false);
            return;
        }
        bool calibration = trialManager.IsCalibrating;
        bool v1 = !calibration && ((int)algorithm.CurrentCondition & 2) != 0;
        guidance.SetFourWayMode(calibration ? "R0V0" : algorithm.ConditionName,
            v1, v1 && algorithm.PostCorrectionConfiguredForCondition);
    }
}
