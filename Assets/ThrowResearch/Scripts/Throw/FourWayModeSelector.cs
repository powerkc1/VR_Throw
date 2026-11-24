using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// In-headset scene selector. Right B: R0V0 -> R1V0 -> R0V1 -> R1V1;
/// Left X: V1 post-release correction ON/OFF. Available only before grab.
/// Desktop test: keys 1-4 choose mode, B advances, X toggles.
/// Generates a read-only, head-attached 3D HUD (no XR ray UI needed).
/// </summary>
public sealed class FourWayModeSelector : MonoBehaviour
{
    [SerializeField] private FourWayThrowAlgorithm algorithm;
    [SerializeField] private ThrowTrialManager trialManager;
    [SerializeField] private ThrowBall ball;
    [SerializeField] private Transform head;
    [SerializeField] private TMP_FontAsset hudFont;
    [SerializeField] private Vector3 hudLocalPosition = new Vector3(-0.26f, -0.25f, 0.95f);
    [SerializeField] private Color hudColor = new Color(0.60f, 0.96f, 1f, 1f);

    private InputAction advanceAction, correctionAction;
    private TextMeshPro hud;
    private string previousDisplay;
    private void Awake()
    {
        advanceAction = new InputAction("NextThrowCondition", InputActionType.Button,
            "<XRController>{RightHand}/secondaryButton");
        correctionAction = new InputAction("ToggleV1FollowThrough", InputActionType.Button,
            "<XRController>{LeftHand}/primaryButton");
        if (head == null && Camera.main != null) head = Camera.main.transform;
        if (head != null)
        {
            var panel = new GameObject("2x2 Mode HUD (B / X)");
            panel.transform.SetParent(head, false);
            panel.transform.localPosition = hudLocalPosition;
            panel.transform.localRotation = Quaternion.identity;
            panel.transform.localScale = Vector3.one * 0.030f;
            hud = panel.AddComponent<TextMeshPro>();
            hud.rectTransform.sizeDelta = new Vector2(26f, 8f);
            hud.fontSize = 2.5f;
            hud.alignment = TextAlignmentOptions.TopLeft;
            hud.textWrappingMode = TextWrappingModes.NoWrap;
            hud.color = hudColor;
            if (hudFont != null) hud.font = hudFont;
        }
    }
    private void OnEnable()
    {
        advanceAction?.Enable();
        correctionAction?.Enable();
    }
    private void OnDisable()
    {
        advanceAction?.Disable();
        correctionAction?.Disable();
    }
    private void OnDestroy()
    {
        advanceAction?.Dispose();
        correctionAction?.Dispose();
    }
    private bool CanSwitch => algorithm != null && ball != null && !ball.IsHeld &&
        trialManager != null && !trialManager.TrialActive &&
        trialManager.Stage == ThrowTrialStage.WaitingForGrab;
    private void Update()
    {
        if (algorithm == null) return;
        var kb = Keyboard.current;
        if (CanSwitch)
        {
            if (advanceAction.WasPressedThisFrame() || (kb != null && kb.bKey.wasPressedThisFrame))
                algorithm.SetCondition((FourWayThrowAlgorithm.Condition)(((int)algorithm.CurrentCondition + 1) % 4));
            else if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R0V0);
                if (kb.digit2Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R1V0);
                if (kb.digit3Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R0V1);
                if (kb.digit4Key.wasPressedThisFrame) algorithm.SetCondition(FourWayThrowAlgorithm.Condition.R1V1);
            }
            if (correctionAction.WasPressedThisFrame() || (kb != null && kb.xKey.wasPressedThisFrame))
                algorithm.SetFollowThroughEnabled(!algorithm.FollowThroughEnabled);
        }
        if (hud == null) return;
        string correction = algorithm.FollowThroughEnabled ? "ON" : "OFF";
        string status = CanSwitch ? "READY: B next mode | X correction" : "MODE LOCKED (grab/throw/reset)";
        string selected = algorithm.ConditionName;
        string display = $"THROW MODES   [ {selected} ]\n" +
            $"R0V0   R1V0   R0V1   R1V1\n" +
            $"V1 FOLLOW-THROUGH: {correction}\n" +
            status + "\nA: START RECORDING";
        if (previousDisplay != display) { hud.text = display; previousDisplay = display; }
    }
}
