using System.Collections.Generic;
using UnityEngine;

public enum EvaluationNoticeKind { Information, Success, Warning, Error }

public readonly struct EvaluationNotice
{
    public readonly double expiresAt;
    public readonly string message;
    public readonly EvaluationNoticeKind kind;
    public EvaluationNotice(double expiresAt, string message, EvaluationNoticeKind kind)
    { this.expiresAt = expiresAt; this.message = message; this.kind = kind; }
}

// Game-view presentation only. Loading, algorithm execution and physics stay in the manager.
public sealed class EvaluationGameView : MonoBehaviour
{
    private ThrowEvaluationManager manager;
    private Font font;
    private Texture2D disc;
    private Texture2D switchTrack;
    private readonly List<EvaluationNotice> notices = new();
    private bool releasePathFocus;
    private string focusPathControl;
    public string FolderPath { get; set; } = "";
    public string ReferenceCsvPath { get; set; } = "";
    public float noticeSeconds = 5;
    public bool PathFieldFocused { get; private set; }
    public IReadOnlyList<EvaluationNotice> Notices => notices;

    public void Initialize(ThrowEvaluationManager owner)
    {
        if (manager != null) manager.Notice -= AddNotice;
        manager = owner;
        FolderPath = owner.attemptFolderPath;
        manager.Notice += AddNotice;
    }

    public void AddNotice(string message, EvaluationNoticeKind kind)
    {
        if (notices.Count == 32) notices.RemoveAt(0);
        notices.Add(new EvaluationNotice(Time.unscaledTimeAsDouble + noticeSeconds, message, kind));
    }

    public void ExpireNotices(double time) => notices.RemoveAll(n => n.expiresAt <= time);
    private void Update() => ExpireNotices(Time.unscaledTimeAsDouble);

    public void ClearPath(bool reference)
    {
        if (reference) ReferenceCsvPath = ""; else FolderPath = "";
        focusPathControl = reference ? "EvaluationReferencePath" : "EvaluationAttemptPath";
        PathFieldFocused = true;
    }

    public void ToggleReference()
    {
        if (manager.Running) return;
        if (manager.Reference == null) { AddNotice("Reference는 아직 연결되지 않았습니다.", EvaluationNoticeKind.Information); return; }
        manager.SetReferenceVisible(!manager.ReferenceVisible);
    }

    public void Load()
    {
        if (manager.Running) return;
        notices.Clear();
        manager.LoadAttemptAndPrepare(FolderPath);
    }

    public void ReleasePathFocus() { PathFieldFocused = false; releasePathFocus = true; focusPathControl = null; }

    public static float Scale(float width, float height) => Mathf.Clamp(Mathf.Min(width / 1280, height / 720), 0.65f, 1.3f);
    public static Rect ControlsRect(float width, float height)
    {
        float s = Scale(width, height), margin = 18 * s;
        return new Rect(margin, margin, Mathf.Max(1, Mathf.Min(560 * s, width - margin * 2 - (width >= 800 ? 200 * s : 0))), 120 * s);
    }
    public static Rect[] ButtonRects(float width, float height)
    {
        float s = Scale(width, height);
        Rect area = ControlsRect(width, height);
        return new[] { new Rect(area.x, area.y, 178 * s, 34 * s),
            new Rect(area.x, area.y + 43 * s, 178 * s, 34 * s),
            new Rect(area.x, area.y + 86 * s, 178 * s, 34 * s) };
    }
    public static Rect PathRect(float width, float height, bool reference = false)
    {
        Rect area = ControlsRect(width, height);
        float s = Scale(width, height);
        float offset = 186 * s;
        return new Rect(area.x + offset, area.y + (reference ? 0 : 43 * s), Mathf.Max(1, area.width - offset - 36 * s), 34 * s);
    }
    public static Rect ClearRect(float width, float height, bool reference = false)
    {
        Rect area = ControlsRect(width, height); float s = Scale(width, height);
        return new Rect(area.xMax - 28 * s, area.y + (reference ? 0 : 43 * s), 28 * s, 34 * s);
    }
    public static Rect LegendRect(float width, float height)
    {
        float s = Scale(width, height), margin = 18 * s;
        return width >= 800 ? new Rect(width - margin - 162 * s, margin, 162 * s, 76 * s)
            : new Rect(margin, ControlsRect(width, height).yMax + 8 * s, 162 * s, 76 * s);
    }
    public bool BlocksPointer(Vector2 screenPosition)
    {
        if (manager == null || !manager.showControls) return false;
        Vector2 gui = new(screenPosition.x, Screen.height - screenPosition.y);
        return ControlsRect(Screen.width, Screen.height).Contains(gui);
    }

    private void OnGUI()
    {
        if (manager == null || !manager.showControls) { PathFieldFocused = false; return; }
        if (releasePathFocus) { GUI.FocusControl(null); releasePathFocus = false; }
        if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 18);
        float s = Scale(Screen.width, Screen.height);
        var text = new GUIStyle(GUIStyle.none) { font = font, fontSize = Mathf.RoundToInt(15 * s), wordWrap = true };
        var button = new GUIStyle(GUI.skin.button) { font = font, fontSize = Mathf.RoundToInt(15 * s) };
        var field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = Mathf.RoundToInt(15 * s), alignment = TextAnchor.MiddleLeft };
        Rect[] buttons = ButtonRects(Screen.width, Screen.height);
        Rect path = PathRect(Screen.width, Screen.height);
        if (Event.current.type == EventType.MouseDown && !ControlsRect(Screen.width, Screen.height).Contains(Event.current.mousePosition)) GUI.FocusControl(null);
        GUI.enabled = !manager.Running;
        GUI.SetNextControlName("EvaluationAttemptPath");
        FolderPath = GUI.TextField(path, FolderPath ?? "", field);
        if (GUI.Button(ClearRect(Screen.width, Screen.height), "X", button)) ClearPath(false);
        if (string.IsNullOrEmpty(FolderPath) && GUI.GetNameOfFocusedControl() != "EvaluationAttemptPath")
        {
            var placeholder = new GUIStyle(text); placeholder.normal.textColor = new Color(0.65f, 0.67f, 0.7f);
            GUI.Label(new Rect(path.x + 8 * s, path.y + 5 * s, path.width - 12 * s, path.height), "Attempt 폴더 경로", placeholder);
        }
        bool enter = GUI.GetNameOfFocusedControl() == "EvaluationAttemptPath" && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
        if (GUI.Button(buttons[1], "CSV Load", button) || (enter && !manager.Running))
        { if (enter) Event.current.Use(); GUI.FocusControl(null); PathFieldFocused = false; Load(); }
        GUI.enabled = !manager.Running && manager.Baseline != null;
        if (GUI.Button(buttons[2], "Replay", button)) manager.PlaybackResults();
        DrawReferenceSwitch(buttons[0], text, s);
        GUI.enabled = !manager.Running;
        Rect referencePath = PathRect(Screen.width, Screen.height, true);
        GUI.SetNextControlName("EvaluationReferencePath");
        ReferenceCsvPath = GUI.TextField(referencePath, ReferenceCsvPath ?? "", field);
        if (GUI.Button(ClearRect(Screen.width, Screen.height, true), "X", button)) ClearPath(true);
        if (string.IsNullOrEmpty(ReferenceCsvPath) && GUI.GetNameOfFocusedControl() != "EvaluationReferencePath")
            ShadowLabel(new Rect(referencePath.x + 6 * s, referencePath.y + 5 * s, referencePath.width - 8 * s, referencePath.height), "Reference CSV 경로", text, new Color(0.65f, 0.67f, 0.7f));
        if (focusPathControl != null) { GUI.FocusControl(focusPathControl); focusPathControl = null; }
        string focused = GUI.GetNameOfFocusedControl();
        PathFieldFocused = focused == "EvaluationAttemptPath" || focused == "EvaluationReferencePath";
        GUI.enabled = true;
        DrawLegend(text, s);
        DrawNotices(text, s);
    }

    private void DrawReferenceSwitch(Rect area, GUIStyle text, float s)
    {
        EnsureDisc();
        // Match the other two rows visually without making the Reference row a button.
        var frame = new GUIStyle(GUI.skin.button);
        foreach (var state in new[] { frame.hover, frame.active, frame.focused, frame.onNormal, frame.onHover, frame.onActive, frame.onFocused })
            state.background = frame.normal.background;
        GUI.Box(area, GUIContent.none, frame);
        if (switchTrack == null)
        {
            switchTrack = new Texture2D(64, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 64; x++)
            {
                float center = Mathf.Clamp(x, 15.5f, 47.5f);
                switchTrack.SetPixel(x, y, Vector2.Distance(new Vector2(x, y), new Vector2(center, 15.5f)) <= 15.5f ? Color.white : Color.clear);
            }
            switchTrack.Apply();
        }
        ShadowLabel(new Rect(area.x + 8 * s, area.y + 7 * s, 72 * s, 24 * s), "Reference", text, Color.white);
        Rect track = new Rect(area.x + 85 * s, area.y + 6 * s, 43 * s, 22 * s);
        GUI.enabled = !manager.Running && manager.Reference != null;
        bool next = GUI.Toggle(track, manager.ReferenceVisible, GUIContent.none, GUIStyle.none);
        if (next != manager.ReferenceVisible) ToggleReference();
        GUI.enabled = true;
        Color previous = GUI.color;
        GUI.color = manager.ReferenceVisible ? new Color(0.32f, 0.7f, 0.5f) : new Color(0.35f, 0.37f, 0.4f);
        GUI.DrawTexture(track, switchTrack);
        GUI.color = manager.Reference == null ? new Color(0.6f, 0.62f, 0.65f) : Color.white;
        GUI.DrawTexture(new Rect(track.x + (manager.ReferenceVisible ? 23 : 2) * s, track.y + 2 * s, 18 * s, 18 * s), disc);
        GUI.color = previous;
        ShadowLabel(new Rect(area.x + 136 * s, area.y + 7 * s, 38 * s, 24 * s), manager.ReferenceVisible ? "ON" : "OFF", text, Color.white);
    }

    private void DrawLegend(GUIStyle text, float s)
    {
        EnsureDisc();
        Rect area = LegendRect(Screen.width, Screen.height);
        Color original = GUI.color;
        for (int i = 0; i < 2; i++)
        {
            float y = area.y + i * 31 * s;
            GUI.color = i == 0 ? manager.visualizer.baselineColor : manager.visualizer.proposedColor;
            GUI.DrawTexture(new Rect(area.x, y + 5 * s, 17 * s, 17 * s), disc);
            GUI.DrawTexture(new Rect(area.x + 26 * s, y + 12 * s, 36 * s, 2 * s), Texture2D.whiteTexture);
            GUI.color = original;
            ShadowLabel(new Rect(area.x + 72 * s, y, 90 * s, 28 * s), i == 0 ? "Baseline" : "Proposed", text, Color.white);
        }
    }

    private void EnsureDisc()
    {
        if (disc == null)
        {
            disc = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++)
                disc.SetPixel(x, y, Vector2.Distance(new Vector2(x, y), new Vector2(15.5f, 15.5f)) < 15 ? Color.white : Color.clear);
            disc.Apply();
        }
    }

    private void DrawNotices(GUIStyle text, float s)
    {
        float x = 18 * s, width = Screen.width - 36 * s;
        var noticeStyle = new GUIStyle(text) { fontSize = Mathf.RoundToInt(15 * s) };
        int start = Mathf.Max(0, notices.Count - 3);
        float total = 0;
        for (int i = start; i < notices.Count; i++) total += Mathf.Min(44 * s, noticeStyle.CalcHeight(new GUIContent(NoticeText(notices[i])), width)) + 4 * s;
        float y = Screen.height - 34 * s - total;
        for (int i = start; i < notices.Count; i++)
        {
            var notice = notices[i];
            float h = Mathf.Min(44 * s, noticeStyle.CalcHeight(new GUIContent(NoticeText(notice)), width));
            ShadowLabel(new Rect(x, y, width, h), NoticeText(notice), noticeStyle, NoticeColor(notice.kind));
            y += h + 4 * s;
        }
        var hint = new GUIStyle(text) { fontSize = Mathf.RoundToInt(12 * s), alignment = TextAnchor.MiddleRight };
        ShadowLabel(new Rect(x, Screen.height - 27 * s, width, 24 * s), "우클릭 드래그: 회전 · 우클릭 + WASD: 이동 · Q/E: 하강/상승 · Shift: 빠르게 · Esc: 조작 해제", hint, new Color(0.76f, 0.78f, 0.81f));
    }
    private static string NoticeText(EvaluationNotice n) => n.message;
    public static Color NoticeColor(EvaluationNoticeKind kind) => kind == EvaluationNoticeKind.Error ? new Color(1, 0.44f, 0.44f)
        : kind == EvaluationNoticeKind.Warning ? new Color(1, 0.77f, 0.42f)
        : kind == EvaluationNoticeKind.Success ? new Color(0.46f, 0.9f, 0.69f) : Color.white;
    private static void ShadowLabel(Rect rect, string value, GUIStyle style, Color color)
    {
        var shadow = new GUIStyle(style); shadow.normal.textColor = new Color(0, 0, 0, 0.9f);
        MakePassive(shadow, shadow.normal.textColor);
        GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), value, shadow);
        var front = new GUIStyle(style); front.normal.textColor = color;
        MakePassive(front, color);
        GUI.Label(rect, value, front);
    }
    private static void MakePassive(GUIStyle style, Color color)
    {
        foreach (var state in new[] { style.normal, style.hover, style.active, style.focused, style.onNormal, style.onHover, style.onActive, style.onFocused })
        { state.background = null; state.textColor = color; }
    }
    private void OnDisable() { PathFieldFocused = false; if (manager != null) manager.Notice -= AddNotice; }
    private void OnEnable() { if (manager != null) { manager.Notice -= AddNotice; manager.Notice += AddNotice; } }
    private void OnDestroy() { if (font != null) Destroy(font); if (disc != null) Destroy(disc); if (switchTrack != null) Destroy(switchTrack); }
}
