using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TrialParticipantGuidance : MonoBehaviour
{
    [SerializeField] private TMP_Text message;
    [SerializeField] private Transform head;
    // Optional title inside the existing Instruction panel (2x2 scene only).
    [SerializeField] private TMP_Text modeLabel;

    public void SetFourWayMode(string condition, bool correctionApplicable, bool correctionEnabled)
    {
        if (modeLabel == null) return;
        string title = condition ?? "";
        if (!string.IsNullOrEmpty(condition) && correctionApplicable)
            title += correctionEnabled ? "  <size=56>F: ON</size>" : "  <size=56>F: OFF</size>";
        if (modeLabel.text != title) modeLabel.text = title;
    }

    private GameObject algorithmHud;
    private TMP_Text algorithmText;

    // Separate, non-interactive stereo world-space HUD. No XR ray targets or colliders.
    public void SetAlgorithmStatus(string status, Color color = default)
    {
        if (string.IsNullOrEmpty(status))
        {
            if (algorithmHud != null) algorithmHud.SetActive(false);
            return;
        }
        if (head == null || message == null) return;
        if (algorithmHud == null) CreateAlgorithmHud();
        if (!algorithmHud.activeSelf) algorithmHud.SetActive(true);
        if (algorithmText.text != status) algorithmText.text = status;
        if (algorithmText.color != color) algorithmText.color = color;
    }

    private void CreateAlgorithmHud()
    {
        algorithmHud = new GameObject("Manual Throw HUD", typeof(RectTransform), typeof(Canvas));
        var rect = (RectTransform)algorithmHud.transform;
        rect.SetParent(head, false);
        rect.localPosition = new Vector3(0.48f, 0.40f, 1.5f);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * 0.0015f;
        rect.sizeDelta = new Vector2(380, 156);
        var canvas = algorithmHud.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = head.GetComponent<Camera>();
        canvas.sortingOrder = 10;

        var panel = new GameObject("Background", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(rect, false);
        Stretch((RectTransform)panel.transform, 0);
        var image = panel.GetComponent<Image>();
        image.color = new Color(0.035f, 0.055f, 0.075f, 0.88f);
        image.raycastTarget = false;

        var text = new GameObject("Current Algorithm", typeof(RectTransform), typeof(TextMeshProUGUI));
        text.transform.SetParent(rect, false);
        Stretch((RectTransform)text.transform, 8);
        algorithmText = text.GetComponent<TextMeshProUGUI>();
        algorithmText.font = message.font;
        algorithmText.alignment = TextAlignmentOptions.Center;
        algorithmText.fontSize = 25;
        algorithmText.enableAutoSizing = true;
        algorithmText.fontSizeMin = 17;
        algorithmText.fontSizeMax = 25;
        algorithmText.raycastTarget = false;
    }

    private static void Stretch(RectTransform rect, float padding)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * padding;
        rect.offsetMax = -Vector2.one * padding;
    }

    private void OnDisable() { if (algorithmHud != null) algorithmHud.SetActive(false); }
    private void OnDestroy() { if (algorithmHud != null) Destroy(algorithmHud); }

    public string CurrentMessage => message != null ? message.text : "";

    public void SetMessage(string text, Color color)
    {
        if (message == null) return;
        message.text = text;
        message.color = color;
    }

    private void LateUpdate()
    {
        if (head == null) return;
        Vector3 away = transform.position - head.position;
        away.y = 0;
        if (away.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
    }
}
