using TMPro;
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
    [SerializeField] private Transform head;
    [SerializeField] private TMP_FontAsset hudFont;
    [SerializeField] private Vector3 hudLocalPosition = new Vector3(0.33f, 0.25f, 0.95f);
    [SerializeField] private Color hudColor = new Color(0.60f, 0.96f, 1f, 1f);
    public const double LongPressSeconds = 0.5;
    private InputAction modeAction, correctionAction;
    private TextMeshPro hud;
    private string previousDisplay;
    private bool pressValid;
    private double pressedAt, pressedAtRealtime;
    private InputDevice pressedDevice;

    private void Awake()
    {
        modeAction = new InputAction("ToggleR1OrV1", InputActionType.Button,
            "<XRController>{RightHand}/secondaryButton");
        modeAction.AddBinding("<Keyboard>/b");
        correctionAction = new InputAction("ToggleV1FollowThrough", InputActionType.Button,
            "<XRController>{RightHand}/{Primary2DAxisClick}");
        correctionAction.AddBinding("<Keyboard>/x");
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head == null) return;
        var panel = new GameObject("2x2 Mode HUD (Right B / Stick)");
        panel.transform.SetParent(head, false);
        panel.transform.localPosition = hudLocalPosition;
        panel.transform.localRotation = Quaternion.identity;
        panel.transform.localScale = Vector3.one * 0.023f;
        hud = panel.AddComponent<TextMeshPro>();
        hud.rectTransform.sizeDelta = new Vector2(24f, 12f);
        hud.fontSize = 2.1f;
        hud.alignment = TextAlignmentOptions.TopLeft;
        hud.textWrappingMode = TextWrappingModes.NoWrap;
        hud.color = hudColor;
        if (hudFont != null) hud.font = hudFont;
        hud.gameObject.SetActive(false);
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
        if (hud != null) hud.gameObject.SetActive(false);
    }
    private void OnDestroy()
    {
        modeAction?.Dispose();
        correctionAction?.Dispose();
        if (hud != null) Destroy(hud.gameObject);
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
        pressedAtRealtime = Time.realtimeSinceStartupAsDouble;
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
        RefreshHud(ready);
    }

    private void RefreshHud(bool ready)
    {
        if (hud == null) return;
        bool visible = algorithm != null && trialManager != null && trialManager.IsFourWayManualSession &&
            trialManager.Stage != ThrowTrialStage.Stopped;
        if (hud.gameObject.activeSelf != visible) hud.gameObject.SetActive(visible);
        if (!visible) return;
        bool r1 = ((int)algorithm.CurrentCondition & 1) != 0;
        bool v1 = ((int)algorithm.CurrentCondition & 2) != 0;
        string correction = !v1 ? "N/A (V0)" : algorithm.PostCorrectionConfiguredForCondition ? "ON" : "OFF";
        string status = trialManager.Stage == ThrowTrialStage.Error ? "ERROR - check setup" :
            trialManager.IsCalibrating ? "CALIBRATION: R0V0" : ready ? "READY" : "LOCKED - wait for ball";
        if (ready && pressValid && modeAction.IsPressed())
            status = Time.realtimeSinceStartupAsDouble - pressedAtRealtime >= LongPressSeconds ? "Release B: toggle V1" : "Release B: toggle R1";
        string display = $"<size=140%><b>{(trialManager.IsCalibrating ? "R0V0" : algorithm.ConditionName)}</b></size>\n" +
            $"R1: {(r1 && !trialManager.IsCalibrating ? "ON" : "OFF")}   V1: {(v1 && !trialManager.IsCalibrating ? "ON" : "OFF")}\n" +
            $"Follow-through: {(trialManager.IsCalibrating ? "N/A (V0)" : correction)}\n" +
            $"{status} | N: {trialManager.CompletedTrials}\n" +
            "B short: R1 | hold: V1\nStick click: correction | A: rec";
        if (previousDisplay != display) { hud.text = display; previousDisplay = display; }
    }
}
