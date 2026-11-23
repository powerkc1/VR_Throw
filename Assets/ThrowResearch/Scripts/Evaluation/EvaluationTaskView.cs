using System;
using System.Globalization;
using System.IO;
using UnityEngine;

internal sealed class EvaluationTaskView
{
    private const string PathControl = "EvaluationSessionPath";
    private const float ActionWidth = 108, ControlGap = 9;
    private static readonly Color Panel = new(.105f, .103f, .13f, .91f);
    private static readonly Color Input = new(.125f, .122f, .15f, .97f);
    private static readonly Color Stroke = new(.38f, .37f, .44f);
    private static readonly Color Text = new(.95f, .94f, .98f);
    private static readonly Color Muted = new(.70f, .69f, .76f);
    private static readonly Color Accent = new(.49f, .33f, .72f);
    private static readonly Color Selected = new(.43f, .32f, .61f);
    private static readonly string[] Groups = { "거리별 · 바닥", "타겟별 · 벽" };
    private readonly ThrowEvaluationManager manager;
    private readonly EvaluationTaskLayout layout;
    private EvaluationSessionResults session;
    private string path = "", status;
    private int algorithm, hoverGroup;
    private bool menuOpen, algorithmsOpen, error, summaryHidden;
    private float summarySlide;
    private Rect controls, panel, summaryToggle, categoryMenu, distanceMenu, tooltip, algorithmMenu;
    private GUIStyle label, centered, heading, field, action;
    private float scale;

    public EvaluationTaskView(ThrowEvaluationManager manager, EvaluationTaskLayout layout)
    {
        this.manager = manager;
        this.layout = layout;
        layout.Initialize(manager);
    }

    public bool PathFocused => GUI.GetNameOfFocusedControl() == PathControl;
    public bool BlocksPointer(Vector2 point) => controls.Contains(point) || summaryToggle.Contains(point)
        || summarySlide < 1 && panel.Contains(point)
        || menuOpen && (categoryMenu.Contains(point) || distanceMenu.Contains(point) || tooltip.Contains(point))
        || algorithmsOpen && algorithmMenu.Contains(point);

    public void Tick(float deltaTime) =>
        summarySlide = Mathf.MoveTowards(summarySlide, summaryHidden ? 1 : 0, deltaTime / .25f);

    public void Draw(Font font)
    {
        scale = EvaluationGameView.Scale(Screen.width, Screen.height);
        float margin = 16 * scale;
        bool chooseAlgorithm = session?.Algorithms.Length > 1;
        controls = new Rect(margin, margin, Mathf.Min(405 * scale, Screen.width - margin * 2),
            (chooseAlgorithm ? 126 : 87) * scale);
        float width = Mathf.Min(360 * scale, Screen.width - margin * 2);
        float panelTop = Screen.width >= 800 ? 58 * scale : controls.yMax + 12 * scale;
        var selectedSummary = session?.For(session.Algorithms[algorithm], layout.Tasks[layout.SelectedIndex].id);
        bool contactCount = selectedSummary != null && selectedSummary.ValidContacts != selectedSummary.Attempts;
        float panelHeight = contactCount ? 286 : 270;
        float panelX = Mathf.Lerp(Screen.width - margin - width, Screen.width, Mathf.SmoothStep(0, 1, summarySlide));
        panel = new Rect(panelX, panelTop, width, panelHeight * scale);
        const float toggleWidth = 101, toggleInset = 15;
        float toggleRight = summarySlide < 1 ? panel.xMax - toggleInset * scale : Screen.width - margin;
        summaryToggle = new Rect(toggleRight - toggleWidth * scale, panel.y + toggleInset * scale,
            toggleWidth * scale, 27 * scale);
        label = Style(font, 15, TextAnchor.MiddleLeft);
        centered = Style(font, 15, TextAnchor.MiddleCenter);
        action = Style(font, 17, TextAnchor.MiddleCenter);
        action.fontStyle = FontStyle.Bold;
        heading = Style(font, 26, TextAnchor.MiddleLeft);
        heading.fontStyle = FontStyle.Bold;
        field = Style(font, 16, TextAnchor.MiddleLeft);
        field.padding = new RectOffset(Mathf.RoundToInt(11 * scale), Mathf.RoundToInt(8 * scale), 0, 0);
        var evt = Event.current;
        if (evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Escape && (menuOpen || algorithmsOpen || PathFocused))
        {
            menuOpen = algorithmsOpen = false;
            GUI.FocusControl(null);
            evt.Use();
        }
        if (evt.type == EventType.MouseDown)
        {
            if (!controls.Contains(evt.mousePosition) && !categoryMenu.Contains(evt.mousePosition)
                && !distanceMenu.Contains(evt.mousePosition)) menuOpen = false;
            if (!AlgorithmRect().Contains(evt.mousePosition) && !algorithmMenu.Contains(evt.mousePosition)) algorithmsOpen = false;
            if (!controls.Contains(evt.mousePosition)) GUI.FocusControl(null);
        }
        DrawControls();
        if (summarySlide < 1)
            DrawSummary(contactCount ? $"유효 접촉 좌표 {selectedSummary.ValidContacts}/{selectedSummary.Attempts}" : null);
        if (Button(summaryToggle, summaryHidden ? "◀ 평가 표시" : "평가 숨기기 ▶", Input))
            summaryHidden = !summaryHidden;
        if (algorithmsOpen) DrawAlgorithms();
        if (menuOpen) DrawTaskMenu();
        else categoryMenu = distanceMenu = tooltip = default;
    }

    private void DrawControls()
    {
        var dropdown = DropdownRect();
        var pathRect = new Rect(controls.x, controls.y, dropdown.width, 37 * scale);
        DrawBox(pathRect, Input, 5, PathFocused ? Accent : Stroke);
        GUI.SetNextControlName(PathControl);
        path = GUI.TextField(pathRect, path, field);
        if (string.IsNullOrEmpty(path) && !PathFocused)
            Label(new Rect(pathRect.x + 11 * scale, pathRect.y, pathRect.width - 17 * scale, pathRect.height),
                "유저 세션 폴더 경로", Muted);
        var start = new Rect(pathRect.xMax + ControlGap * scale, pathRect.y, ActionWidth * scale, pathRect.height);
        bool enter = PathFocused && Event.current.type == EventType.KeyDown
            && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
        if (Button(start, "평가 시작", Accent, style: action) || enter)
        {
            if (enter) Event.current.Use();
            GUI.FocusControl(null);
            menuOpen = algorithmsOpen = false;
            Load();
        }
        DrawBox(dropdown, Input, 5, Stroke);
        Line(new Rect(dropdown.x + 58 * scale, dropdown.y, scale, dropdown.height));
        Label(new Rect(dropdown.x + 12 * scale, dropdown.y, 41 * scale, dropdown.height), "Task", Muted);
        var selectedTask = layout.Tasks[layout.SelectedIndex];
        if (Button(new Rect(dropdown.x + 60 * scale, dropdown.y + scale, dropdown.width - 61 * scale, dropdown.height - 2 * scale),
            Groups[layout.SelectedIndex / 3] + " " + selectedTask.DistanceLabel + (menuOpen ? "  ▴" : "  ▾"), Input))
        {
            menuOpen = !menuOpen;
            algorithmsOpen = false;
            hoverGroup = layout.SelectedIndex / 3;
            GUI.FocusControl(null);
        }
        var reference = new Rect(start.x, dropdown.y, start.width, dropdown.height);
        if (Button(reference, layout.ReferenceVisible ? "Ref 궤적 · ON" : "Ref 궤적 · OFF", Input))
            layout.ToggleReference(manager);
        if (session?.Algorithms.Length > 1
            && Button(AlgorithmRect(), "알고리즘 · " + session.Algorithms[algorithm] + "  ▾", Input))
        {
            algorithmsOpen = !algorithmsOpen;
            menuOpen = false;
            GUI.FocusControl(null);
        }
        if (!string.IsNullOrEmpty(status))
            Label(new Rect(controls.x, controls.yMax + 3 * scale, controls.width, 38 * scale), status,
                error ? new Color(1f, .62f, .62f) : Muted, Wrap(label));
    }

    private Rect DropdownRect() =>
        new(controls.x, controls.y + 48 * scale, controls.width - (ActionWidth + ControlGap) * scale, 35 * scale);

    private void DrawSummary(string contactCount)
    {
        DrawBox(panel, Panel, 8, new Color(.37f, .36f, .43f));
        float x = panel.x + 15 * scale, w = panel.width - 30 * scale;
        float y = panel.y;
        Label(new Rect(x, y + 10 * scale, w, 37 * scale), "유저 평가", Text, heading);
        Label(new Rect(x, y + 47 * scale, w, 21 * scale), "유저 · " + (session?.Participant ?? "—"), Muted);
        string algorithmId = session == null ? null : session.Algorithms[algorithm];
        Label(new Rect(x, y + 72 * scale, w, 28 * scale), "알고리즘 · " + (algorithmId ?? "—"), Text);

        float tableY = y + 111 * scale, rowH = 36 * scale;
        int group = layout.SelectedIndex / 3;
        var table = new Rect(x, tableY, w, rowH * 4);
        DrawBox(table, new Color(.13f, .13f, .16f), 5, Stroke);
        DrawRow(new Rect(x, tableY, w, rowH), "거리", group == 0 ? "착지 오차" : "접촉점 오차", "Precision", "명중");
        for (int row = 0; row < 3; row++)
        {
            int index = group * 3 + row;
            var task = layout.Tasks[index];
            var area = new Rect(x + scale, tableY + (row + 1) * rowH, w - 2 * scale, rowH);
            Color color = index == layout.SelectedIndex ? Selected : new Color(.14f, .136f, .17f, 1);
            DrawBox(area, color, 0);
            var summary = session?.For(algorithmId, task.id);
            DrawRow(area, task.DistanceLabel, Metric(summary?.MeanError), Metric(summary?.Precision),
                summary == null ? "—" : $"{summary.Hits}/{summary.Attempts}");
        }
        if (contactCount != null)
            Label(new Rect(x, table.yMax + 5 * scale, w, 20 * scale), contactCount, Muted);
    }

    private void DrawRow(Rect area, string distance, string accuracy, string precision, string hit)
    {
        var names = new[] { distance, accuracy, precision, hit };
        float[] stops = { 0f, .24f, .53f, .80f, 1f };
        for (int i = 0; i < names.Length; i++)
        {
            float x = area.x + stops[i] * area.width;
            if (i > 0) Line(new Rect(x, area.y, scale, area.height));
            Label(new Rect(x, area.y, (stops[i + 1] - stops[i]) * area.width, area.height), names[i], Text, centered);
        }
        Line(new Rect(area.x, area.y, area.width, scale));
    }

    private Rect AlgorithmRect() => new(controls.x, controls.y + 91 * scale, DropdownRect().width, 31 * scale);

    private void DrawAlgorithms()
    {
        var anchor = AlgorithmRect();
        algorithmMenu = new Rect(anchor.x, anchor.yMax + 2 * scale, anchor.width, session.Algorithms.Length * 30 * scale);
        DrawBox(algorithmMenu, Panel, 5, Stroke);
        for (int i = 0; i < session.Algorithms.Length; i++)
            if (Button(new Rect(algorithmMenu.x + 2 * scale, algorithmMenu.y + (i * 30 + 2) * scale,
                algorithmMenu.width - 4 * scale, 28 * scale), session.Algorithms[i], i == algorithm ? Selected : Input))
            {
                algorithm = i;
                algorithmsOpen = false;
                break;
            }
    }

    private void DrawTaskMenu()
    {
        var dropdown = DropdownRect();
        const float row = 30;
        categoryMenu = new Rect(dropdown.x, dropdown.yMax + 4 * scale, 160 * scale, 2 * row * scale);
        distanceMenu = new Rect(categoryMenu.xMax, categoryMenu.y, 112 * scale, 3 * row * scale);
        DrawBox(categoryMenu, Panel, 5, Stroke);
        DrawBox(distanceMenu, Panel, 5, Stroke);
        Vector2 mouse = Event.current.mousePosition;
        for (int i = 0; i < Groups.Length; i++)
        {
            var area = MenuRow(categoryMenu, i, row);
            if (area.Contains(mouse)) hoverGroup = i;
            if (Button(area, Groups[i] + "  ›", hoverGroup == i ? Selected : Input)) hoverGroup = i;
        }
        tooltip = default;
        for (int i = 0; i < 3; i++)
        {
            var area = MenuRow(distanceMenu, i, row);
            int index = hoverGroup * 3 + i;
            var task = layout.Tasks[index];
            if (Button(area, task.DistanceLabel, index == layout.SelectedIndex ? Selected : Input))
            {
                layout.Select(manager, index);
                menuOpen = false;
                return;
            }
            if (area.Contains(mouse)) DrawMetadata(area, task);
        }
    }

    private Rect MenuRow(Rect menu, int i, float row) =>
        new(menu.x + 2 * scale, menu.y + (i * row + 2) * scale, menu.width - 4 * scale, (row - 4) * scale);

    private void DrawMetadata(Rect row, EvaluationTaskReference task)
    {
        float width = 276 * scale;
        tooltip = new Rect(Mathf.Min(row.xMax + 8 * scale, Screen.width - width - 10 * scale),
            row.y, width, 104 * scale);
        DrawBox(tooltip, new Color(.115f, .102f, .15f, .99f), 6, Stroke);
        float x = tooltip.x + 11 * scale, y = tooltip.y + 6 * scale;
        Label(new Rect(x, y, width - 22 * scale, 22 * scale), task.attempt, Text);
        Label(new Rect(x, y + 24 * scale, width - 22 * scale, 20 * scale),
            FormattableString.Invariant($"원 연구 {task.originalDistance} m · 발사 높이 {task.releaseHeight:0.00} m"), Muted);
        Label(new Rect(x, y + 45 * scale, width - 22 * scale, 20 * scale),
            FormattableString.Invariant($"속력 {task.speed:0.00} m/s · 발사각 {task.angle:0.0}°"), Muted);
        Label(new Rect(x, y + 66 * scale, width - 22 * scale, 20 * scale),
            FormattableString.Invariant($"비행 시간 {task.flightSeconds:0.00} s"), Muted);
    }

    private void Load()
    {
        try
        {
            session = EvaluationSessionResults.Load(path, layout.Tasks);
            algorithm = 0;
            error = false;
            status = session.Unmatched + session.Excluded == 0 ? null
                : $"과제 불일치 {session.Unmatched}건 · 제외 {session.Excluded}건";
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            session = null;
            error = true;
            status = exception.Message;
        }
    }

    private bool Button(Rect area, string title, Color background, float radius = 5, GUIStyle style = null)
    {
        DrawBox(area, background, radius);
        return GUI.Button(area, title, style ?? centered);
    }

    private void DrawBox(Rect rect, Color color, float radius, Color? border = null)
    {
        if (Event.current.type != EventType.Repaint) return;
        float corner = radius * scale;
        if (border.HasValue)
        {
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, border.Value, 0, corner);
            rect = new Rect(rect.x + scale, rect.y + scale, rect.width - 2 * scale, rect.height - 2 * scale);
            corner = Mathf.Max(0, corner - scale);
        }
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, corner);
    }

    private static void Line(Rect rect)
    {
        if (Event.current.type != EventType.Repaint) return;
        GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, Stroke, 0, 0);
    }

    private GUIStyle Style(Font font, int size, TextAnchor alignment)
    {
        var style = new GUIStyle(GUIStyle.none)
        { font = font, alignment = alignment, fontSize = Mathf.RoundToInt(size * scale), clipping = TextClipping.Clip };
        foreach (var state in new[] { style.normal, style.hover, style.active, style.focused }) state.textColor = Text;
        return style;
    }

    private void Label(Rect rect, string value, Color color, GUIStyle style = null)
    {
        var previous = GUI.contentColor;
        GUI.contentColor = color;
        GUI.Label(rect, value, style ?? label);
        GUI.contentColor = previous;
    }

    private static GUIStyle Wrap(GUIStyle style) => new(style) { wordWrap = true };
    private static string Metric(double? value) =>
        value.HasValue ? value.Value.ToString("0.000", CultureInfo.InvariantCulture) + " m" : "—";
}
