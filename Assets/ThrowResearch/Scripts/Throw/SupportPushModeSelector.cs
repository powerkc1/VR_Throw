using UnityEngine;
using UnityEngine.InputSystem;

// Right B short: toggle A, long: toggle B. A button remains recording.
public sealed class SupportPushModeSelector : MonoBehaviour
{
    [SerializeField] private VelocitySupportPushAlgorithm algorithm;
    [SerializeField] private ThrowTrialManager trialManager;
    [SerializeField] private ThrowBall ball;
    [SerializeField] private TrialParticipantGuidance guidance;
    private InputAction action;
    private bool validPress;
    private double pressedAt;
    private InputDevice device;
    private bool Ready => algorithm != null && ball != null && !ball.IsHeld && trialManager != null && trialManager.CanSwitchSupportPushCondition(algorithm);
    private void Awake()
    {
        action = new InputAction("ToggleAOrB", InputActionType.Button, "<XRController>{RightHand}/secondaryButton");
        action.AddBinding("<Keyboard>/b");
    }
    private void OnEnable() { action.performed += Press; action.canceled += Release; action.Enable(); }
    private void OnDisable() { validPress = false; action.performed -= Press; action.canceled -= Release; action.Disable(); guidance?.SetFourWayMode(null, false, false); }
    private void OnDestroy() { action?.Dispose(); }
    private void Press(InputAction.CallbackContext c) { validPress = Ready; pressedAt = c.time; device = c.control.device; }
    private void Release(InputAction.CallbackContext c)
    {
        bool valid = validPress && Ready && device != null && device.added && c.control?.device == device;
        validPress = false; device = null;
        if (valid) algorithm.SetCondition((VelocitySupportPushAlgorithm.Condition)((int)algorithm.CurrentCondition ^ (c.time - pressedAt >= 0.5 ? 2 : 1)));
    }
    private void OnApplicationFocus(bool focused) { if (!focused) validPress = false; }
    private void Update()
    {
        if (!Ready) validPress = false;
        else if (Keyboard.current != null)
        {
            var k = Keyboard.current;
            if (k.digit1Key.wasPressedThisFrame) algorithm.SetCondition(VelocitySupportPushAlgorithm.Condition.A0B0);
            else if (k.digit2Key.wasPressedThisFrame) algorithm.SetCondition(VelocitySupportPushAlgorithm.Condition.A1B0);
            else if (k.digit3Key.wasPressedThisFrame) algorithm.SetCondition(VelocitySupportPushAlgorithm.Condition.A0B1);
            else if (k.digit4Key.wasPressedThisFrame) algorithm.SetCondition(VelocitySupportPushAlgorithm.Condition.A1B1);
        }
        guidance?.SetFourWayMode(trialManager.IsSupportPushManualSession && trialManager.Stage != ThrowTrialStage.Stopped ? algorithm.ConditionName : null, false, false);
    }
}
