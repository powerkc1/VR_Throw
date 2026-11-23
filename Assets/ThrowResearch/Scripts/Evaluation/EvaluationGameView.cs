using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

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
    private EvaluationTaskView taskView;
    public AttemptAnalysisView AnalysisView { get; private set; }
    private Font font;
    private Texture2D disc;
    private Texture2D switchTrack;
    private Texture2D evaluationPanel;
    private Vector2 evaluationDetailScroll;
    private bool evaluationHidden;
    private float evaluationSlide;
    private Rect EvaluationToggleRect()
    {
        float scale = Scale(Screen.width, Screen.height);
        Rect panel = EvaluationRect(Screen.width, Screen.height, EvaluationDetailsExpanded);
        return new Rect(panel.xMax - 96 * scale, panel.y + 9 * scale, 82 * scale, 26 * scale);
    }
    private Rect SlidingEvaluationRect()
    {
        Rect panel = EvaluationRect(Screen.width, Screen.height, EvaluationDetailsExpanded);
        float eased = Mathf.SmoothStep(0, 1, evaluationSlide);
        panel.x += (Screen.width - panel.x + 12) * eased;
        return panel;
    }
    public bool EvaluationDetailsExpanded { get; private set; }
    public void ToggleEvaluationDetails() => EvaluationDetailsExpanded = !EvaluationDetailsExpanded;
    private static readonly Color BetterErrorColor = new Color(0.42f, 0.91f, 0.96f);
    private static readonly Color UnavailableColor = new Color(0.61f, 0.65f, 0.72f);

    public static string MetricText(double? value) => value.HasValue
        ? value.Value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " m" : "N/A";

    // Compare only two available results; equal displayed values get no winner mark.
    public static int LowerError(double? baseline, double? proposed)
    {
        if (!baseline.HasValue || !proposed.HasValue || !double.IsFinite(baseline.Value) || !double.IsFinite(proposed.Value)
            || MetricText(baseline) == MetricText(proposed)) return 0;
        return baseline.Value < proposed.Value ? -1 : 1;
    }
    private readonly List<EvaluationNotice> notices = new();
    private bool releasePathFocus;
    private bool attemptMenuOpen;
    private Vector2 attemptMenuScroll;
    private bool Busy => manager != null && (manager.AttemptGroup?.Busy ?? manager.Running);
    private string focusPathControl;
    public string FolderPath { get; set; } = "";
    private string referenceCsvPath = "";
    private bool referenceLoadPending;
    private double referenceLoadAt;
    public string ReferenceCsvPath
    {
        get => referenceCsvPath;
        set
        {
            value ??= "";
            if (value == referenceCsvPath) return;
            referenceCsvPath = value;
            manager?.ClearReference();
            referenceLoadPending = !string.IsNullOrWhiteSpace(value);
            referenceLoadAt = Time.unscaledTimeAsDouble + 0.5;
        }
    }
    public float noticeSeconds = 5;
    public bool PathFieldFocused { get; private set; }
    public IReadOnlyList<EvaluationNotice> Notices => notices;

    public void Initialize(ThrowEvaluationManager owner)
    {
        if (manager != null) manager.Notice -= AddNotice;
        manager = owner;
        if (owner.taskLayout == null) AnalysisView ??= new AttemptAnalysisView(owner);
        else taskView = new EvaluationTaskView(owner, owner.taskLayout);
        FolderPath = owner.attemptFolderPath;
        manager.Notice += AddNotice;
    }

    public void AddNotice(string message, EvaluationNoticeKind kind)
    {
        if (notices.Count == 32) notices.RemoveAt(0);
        notices.Add(new EvaluationNotice(Time.unscaledTimeAsDouble + noticeSeconds, message, kind));
    }

    public void ExpireNotices(double time) => notices.RemoveAll(n => n.expiresAt <= time);
    private void Update()
    {
        AnalysisView?.Tick();
        evaluationSlide = Mathf.MoveTowards(evaluationSlide, evaluationHidden ? 1f : 0f, Time.unscaledDeltaTime / 0.25f);
        ExpireNotices(Time.unscaledTimeAsDouble);
        if (taskView != null) { taskView.Tick(Time.unscaledDeltaTime); return; }
        var mouse=Mouse.current;
        Vector2 position=mouse!=null?mouse.position.ReadValue():Vector2.zero;
        UpdateLegendFocus(new Vector2(position.x,Screen.height-position.y),mouse!=null && Application.isFocused && Cursor.lockState!=CursorLockMode.Locked);
        if (referenceLoadPending && manager != null && !Busy && Time.unscaledTimeAsDouble >= referenceLoadAt) CommitReferencePath();
    }
    public void UpdateLegendFocus(Vector2 guiPosition,bool focused)
    {
        if(manager==null) return;
        string category=null;
        if(focused && manager.showControls && manager.AttemptGroup.ShowingAll && !Busy)
        {
            Rect area=LegendRect(Screen.width,Screen.height); float s=Scale(Screen.width,Screen.height);
            for(int i=0;i<3;i++) if(new Rect(area.x,area.y+i*31*s,area.width,31*s).Contains(guiPosition))
                category=i==0?"Baseline":i==1?"Proposed":"Reference";
        }
        manager.visualizer.SetLegendFocus(category);
    }

    public void UseLoadedReferencePath(string path)
    {
        referenceCsvPath = path;
        referenceLoadPending = false;
    }

    public void CommitReferencePath()
    {
        if (manager == null || Busy) return;
        referenceLoadPending = false;
        manager.LoadReferenceCsv(ReferenceCsvPath);
    }

    public void ClearPath(bool reference)
    {
        if (reference) ReferenceCsvPath = ""; else FolderPath = "";
        focusPathControl = reference ? "EvaluationReferencePath" : "EvaluationAttemptPath";
        PathFieldFocused = true;
    }

    public void ToggleReference()
    {
        if (Busy) return;
        if (!manager.ReferenceReady)
        {
            AddNotice(manager.ReferenceMatchesAttempt == false ? "Reference 해시 불일치." : "Reference 미연결.", EvaluationNoticeKind.Warning);
            return;
        }
        manager.SetReferenceVisible(!manager.ReferenceVisible);
    }

    public void Load()
    {
        if (Busy) return;
        notices.Clear();
        attemptMenuOpen=false;
        if (AnalysisView != null) AnalysisView.Visible = false;
        manager.AttemptGroup.Load(FolderPath);
    }

    public void ReleasePathFocus() { PathFieldFocused = false; releasePathFocus = true; focusPathControl = null; }

    public static float Scale(float width, float height) => Mathf.Clamp(Mathf.Min(width / 1280, height / 720), 0.65f, 1.3f);
    public static Rect ControlsRect(float width, float height)
    {
        float s = Scale(width, height), margin = 18 * s;
        return new Rect(margin, margin, Mathf.Max(1, Mathf.Min(560 * s, width - margin * 2 - (width >= 800 ? 200 * s : 0))), 163 * s);
    }
    public static Rect[] ButtonRects(float width, float height)
    {
        float s = Scale(width, height);
        Rect area = ControlsRect(width, height);
        return new[] { new Rect(area.x, area.y, 178 * s, 34 * s),
            new Rect(area.x, area.y + 43 * s, 178 * s, 34 * s),
            new Rect(area.x, area.y + 86 * s, 178 * s, 34 * s) };
    }
    public static Rect AttemptSelectorRect(float width,float height)
    {
        Rect area=ControlsRect(width,height); float s=Scale(width,height);
        return new Rect(area.x+186*s,area.y+86*s,Mathf.Max(1,area.width-186*s),34*s);
    }
    private Rect AttemptMenuRect()
    {
        var field=AttemptSelectorRect(Screen.width,Screen.height); float s=Scale(Screen.width,Screen.height);
        return new Rect(field.x,field.yMax+3*s,field.width,Mathf.Max(34*s,Mathf.Min(240*s,Screen.height-field.yMax-42*s)));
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
        return width >= 800 ? new Rect(width - margin - 162 * s, margin, 162 * s, 93 * s)
            : new Rect(margin, ControlsRect(width, height).yMax + 8 * s, 162 * s, 93 * s);
    }
    public static Rect EvaluationRect(float width, float height, bool expanded)
    {
        float s = Scale(width, height), margin = 18*s;
        float panelWidth = Mathf.Min(400*s, width-2*margin);
        float y = (width >= 800 ? LegendRect(width,height).yMax
            : Mathf.Max(ControlsRect(width,height).yMax, LegendRect(width,height).yMax)) + 12*s;
        float panelHeight = 244*s;
        if (expanded) panelHeight += Mathf.Clamp(height - y - panelHeight - 48*s, 0, 210*s);
        return new Rect(width-margin-panelWidth, y, panelWidth, panelHeight);
    }
    public bool BlocksPointer(Vector2 screenPosition)
    {
        if (manager == null || !manager.showControls) return false;
        Vector2 gui = new(screenPosition.x, Screen.height - screenPosition.y);
        if (taskView != null) return taskView.BlocksPointer(gui);
        return (AnalysisView != null && AnalysisView.Visible && AnalysisView.Area.Contains(gui))
            || ControlsRect(Screen.width, Screen.height).Contains(gui)
            || manager.AttemptGroup.ShowingAll && LegendRect(Screen.width,Screen.height).Contains(gui)
            || attemptMenuOpen && AttemptMenuRect().Contains(gui)
            || EvaluationToggleRect().Contains(gui)
            || SlidingEvaluationRect().Contains(gui);
    }

    private void OnGUI()
    {
        if (manager == null || !manager.showControls) { PathFieldFocused = false; return; }
        if (releasePathFocus) { GUI.FocusControl(null); releasePathFocus = false; }
        if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" }, 18);
        float s = Scale(Screen.width, Screen.height);
        var text = new GUIStyle(GUIStyle.none) { font = font, fontSize = Mathf.RoundToInt(15 * s), wordWrap = true };
        if (taskView != null)
        {
            taskView.Draw(font);
            PathFieldFocused = taskView.PathFocused;
            DrawLegend(text, s, true);
            return;
        }
        var button = new GUIStyle(GUI.skin.button) { font = font, fontSize = Mathf.RoundToInt(15 * s) };
        var field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = Mathf.RoundToInt(15 * s), alignment = TextAnchor.MiddleLeft };
        if (AnalysisView.Visible) { AnalysisView.Draw(text, button); return; }
        Rect[] buttons = ButtonRects(Screen.width, Screen.height);
        Rect path = PathRect(Screen.width, Screen.height);
        if(attemptMenuOpen && Event.current.type==EventType.KeyDown && Event.current.keyCode==KeyCode.Escape)
        { attemptMenuOpen=false; Event.current.Use(); }
        if(attemptMenuOpen && Event.current.type==EventType.MouseDown
            && !AttemptSelectorRect(Screen.width,Screen.height).Contains(Event.current.mousePosition)
            && !AttemptMenuRect().Contains(Event.current.mousePosition)) attemptMenuOpen=false;
        if (Event.current.type == EventType.MouseDown && !ControlsRect(Screen.width, Screen.height).Contains(Event.current.mousePosition)) GUI.FocusControl(null);
        GUI.enabled = !Busy;
        GUI.SetNextControlName("EvaluationAttemptPath");
        FolderPath = GUI.TextField(path, FolderPath ?? "", field);
        if (GUI.Button(ClearRect(Screen.width, Screen.height), "X", button)) ClearPath(false);
        if (string.IsNullOrEmpty(FolderPath) && GUI.GetNameOfFocusedControl() != "EvaluationAttemptPath")
        {
            var placeholder = new GUIStyle(text); placeholder.normal.textColor = new Color(0.65f, 0.67f, 0.7f);
            GUI.Label(new Rect(path.x + 8 * s, path.y + 5 * s, path.width - 12 * s, path.height), "묶음 / Attempt / P1 폴더 경로", placeholder);
        }
        bool enter = GUI.GetNameOfFocusedControl() == "EvaluationAttemptPath" && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
        if (GUI.Button(buttons[1], "CSV Load", button) || (enter && !Busy))
        { if (enter) Event.current.Use(); GUI.FocusControl(null); PathFieldFocused = false; Load(); }
        GUI.enabled = !Busy && (manager.Baseline != null || manager.Proposed != null);
        if (GUI.Button(buttons[2], "Replay", button)) manager.AttemptGroup.Replay();
        var group=manager.AttemptGroup;
        GUI.enabled=!Busy && group.Attempts.Count>0;
        string selection=group.ShowingAll?"전체 보기":group.SelectedIndex>=0?group.Attempts[group.SelectedIndex].Label:"Attempt 선택";
        if(GUI.Button(AttemptSelectorRect(Screen.width,Screen.height),selection+(attemptMenuOpen?"  ▴":"  ▾"),button))
        { attemptMenuOpen=!attemptMenuOpen; ReleasePathFocus(); }
        GUI.enabled = !Busy && !manager.ExternalReferenceMode;
        if (GUI.Button(new Rect(path.x, ControlsRect(Screen.width,Screen.height).y+129*s, ControlsRect(Screen.width,Screen.height).xMax-path.x, 34*s),
            AnalysisView.Visible ? "State Analysis 닫기" : "State Analysis", button)) AnalysisView.Visible = !AnalysisView.Visible;
        DrawReferenceSwitch(buttons[0], text, s);
        GUI.enabled = !Busy;
        Rect referencePath = PathRect(Screen.width, Screen.height, true);
        GUI.SetNextControlName("EvaluationReferencePath");
        ReferenceCsvPath = GUI.TextField(referencePath, ReferenceCsvPath ?? "", field);
        if (GUI.GetNameOfFocusedControl() == "EvaluationReferencePath" && Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return && !Busy)
        { Event.current.Use(); CommitReferencePath(); }
        if (GUI.Button(ClearRect(Screen.width, Screen.height, true), "X", button)) ClearPath(true);
        if (string.IsNullOrEmpty(ReferenceCsvPath) && GUI.GetNameOfFocusedControl() != "EvaluationReferencePath")
            ShadowLabel(new Rect(referencePath.x + 6 * s, referencePath.y + 5 * s, referencePath.width - 8 * s, referencePath.height), "Reference CSV 경로", text, new Color(0.65f, 0.67f, 0.7f));
        if (focusPathControl != null) { GUI.FocusControl(focusPathControl); focusPathControl = null; }
        string focused = GUI.GetNameOfFocusedControl();
        PathFieldFocused = focused == "EvaluationAttemptPath" || focused == "EvaluationReferencePath";
        GUI.enabled = true;
        DrawLegend(text, s);
        DrawEvaluation(text, s);
        if (GUI.Button(EvaluationToggleRect(), evaluationHidden ? "◀ 평가" : "평가 ▶", button))
            evaluationHidden = !evaluationHidden;
        DrawNotices(text, s);
        AnalysisView.Draw(text, button);
        DrawAttemptMenu(button,s);
    }

    private void DrawAttemptMenu(GUIStyle button,float s)
    {
        if(!attemptMenuOpen || Busy) return;
        Rect area=AttemptMenuRect();
        GUI.Box(area,GUIContent.none);
        var group=manager.AttemptGroup;
        var rowStyle=new GUIStyle(button) { alignment=TextAnchor.MiddleLeft,wordWrap=true,fontSize=Mathf.RoundToInt(13*s) };
        float width=area.width-20*s,rowHeight=48*s;
        attemptMenuScroll=GUI.BeginScrollView(area,attemptMenuScroll,new Rect(0,0,width,group.Attempts.Count*rowHeight));
        int select=-1;
        for(int i=0;i<group.Attempts.Count;i++)
        {
            var item=group.Attempts[i];
            if(GUI.Button(new Rect(2,i*rowHeight,width-4,rowHeight-2*s),item.Label+"\n"+item.Status,rowStyle)) select=i;
        }
        GUI.EndScrollView();
        if(select>=0) { attemptMenuOpen=false; group.Select(select); }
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
        GUI.enabled = !Busy && manager.ReferenceReady;
        bool next = GUI.Toggle(track, manager.ReferenceVisible, GUIContent.none, GUIStyle.none);
        if (next != manager.ReferenceVisible) ToggleReference();
        GUI.enabled = true;
        Color previous = GUI.color;
        GUI.color = manager.ReferenceVisible ? manager.visualizer.referenceColor : new Color(0.35f, 0.37f, 0.4f);
        GUI.DrawTexture(track, switchTrack);
        GUI.color = !manager.ReferenceReady ? new Color(0.6f, 0.62f, 0.65f) : Color.white;
        GUI.DrawTexture(new Rect(track.x + (manager.ReferenceVisible ? 23 : 2) * s, track.y + 2 * s, 18 * s, 18 * s), disc);
        GUI.color = previous;
        ShadowLabel(new Rect(area.x + 136 * s, area.y + 7 * s, 38 * s, 24 * s), manager.ReferenceVisible ? "ON" : "OFF", text, Color.white);
    }

    private void DrawLegend(GUIStyle text, float s, bool referenceOnly = false)
    {
        EnsureDisc();
        Rect area = LegendRect(Screen.width, Screen.height);
        Color original = GUI.color;
        if (referenceOnly) area = new Rect(Screen.width - 133 * s, 15 * s, 117 * s, 28 * s);
        for (int i = referenceOnly ? 2 : 0; i < 3; i++)
        {
            float y = area.y + (referenceOnly ? 0 : i * 31 * s);
            string category=i==0?"Baseline":i==1?"Proposed":"Reference";
            float opacity=manager.visualizer.OpacityForKey(category);
            Color tint=i == 0 ? manager.visualizer.baselineColor : i == 1 ? manager.visualizer.proposedColor : manager.visualizer.referenceColor;
            tint.a*=opacity;
            GUI.color = tint;
            GUI.DrawTexture(new Rect(area.x, y + 5 * s, 17 * s, 17 * s), disc);
            GUI.DrawTexture(new Rect(area.x + 26 * s, y + 12 * s, 36 * s, 2 * s), Texture2D.whiteTexture);
            GUI.color = original;
            ShadowLabel(new Rect(area.x + 72 * s, y, 90 * s, 28 * s), referenceOnly ? "Ref" : category, text, new Color(1,1,1,opacity));
        }
    }

    private void DrawEvaluation(GUIStyle text, float s)
    {
        var result = manager.Evaluation;
        if (evaluationSlide >= 1f) return;
        Rect area = SlidingEvaluationRect();
        EnsureEvaluationPanel();
        var panel = new GUIStyle { border = new RectOffset(10,10,10,10) };
        panel.normal.background = evaluationPanel;
        GUI.Box(area, GUIContent.none, panel);
        var style = new GUIStyle(text) { fontSize = Mathf.RoundToInt(14*s), wordWrap = false, alignment = TextAnchor.MiddleLeft };
        var title = new GUIStyle(style) { fontSize = Mathf.RoundToInt(16*s), fontStyle = FontStyle.Bold };
        var muted = new Color(0.71f, 0.75f, 0.81f);
        float x = area.x+14*s, width = area.width-28*s, y = area.y+10*s;
        float labelWidth=width*0.42f, cell=width*0.29f;
        void Label(float px,float py,float w,string value,Color color,GUIStyle labelStyle=null) =>
            ShadowLabel(new Rect(px,py,w,26*s),value,labelStyle??style,color);
        void Rule(float py)
        {
            Color previous=GUI.color; GUI.color=new Color(0.55f,0.61f,0.7f,0.24f);
            GUI.DrawTexture(new Rect(x,py,width,1),Texture2D.whiteTexture); GUI.color=previous;
        }
        Label(x,y,width-90*s,"Reference 기준 평가",Color.white,title);
        string attempt=manager.LoadedExternalInput != null ? manager.LoadedExternalInput.Id
            :manager.AttemptGroup.ShowingAll?$"묶음 · {manager.AttemptGroup.Attempts.Count}개 Attempt"
            :manager.LoadedAttempt==null ? "Attempt 미선택" : $"Attempt {manager.LoadedAttempt.Metadata.attempt:000}";
        Label(x,y+26*s,width,attempt,muted);
        y+=55*s; Rule(y-2*s);
        Label(x,y,labelWidth,"지표",muted);
        EnsureDisc();
        void Header(float px,string name,Color color)
        {
            Color previous=GUI.color; GUI.color=color;
            GUI.DrawTexture(new Rect(px,y+9*s,9*s,9*s),disc); GUI.color=previous;
            Label(px+14*s,y,cell-14*s,name,Color.white);
        }
        Header(x+labelWidth,"Baseline",manager.visualizer.baselineColor);
        Header(x+labelWidth+cell,"Proposed",manager.visualizer.proposedColor);
        var precision=manager.AttemptGroup.Precision;
        string[] names={result.IsGroupMean?"Mean Trajectory RMSE":"Trajectory RMSE",result.IsGroupMean?"Mean Impact Error":"Impact Error","Precision (RMS Radius)"};
        double?[] baseline={result.Baseline.Rmse,result.Baseline.ImpactError,precision.Baseline.RmsRadius};
        double?[] proposed={result.Proposed.Rmse,result.Proposed.ImpactError,precision.Proposed.RmsRadius};
        for(int i=0;i<3;i++)
        {
            y+=32*s; Rule(y-2*s);
            var metricStyle=new GUIStyle(style);
            while(metricStyle.fontSize>Mathf.RoundToInt(11*s)
                && metricStyle.CalcSize(new GUIContent(names[i])).x>labelWidth-6*s) metricStyle.fontSize--;
            Label(x,y,labelWidth,names[i],Color.white,metricStyle);
            bool comparable=i==2?precision.Comparable:!result.IsGroupMean || (i==0?result.RmseMeansComparable:result.ImpactMeansComparable);
            int better=comparable?LowerError(baseline[i],proposed[i]):0;
            void Value(float px,double? v,bool highlight)
            {
                var valueStyle=new GUIStyle(style) { fontStyle=highlight?FontStyle.Bold:FontStyle.Normal };
                Label(px,y,cell,(highlight?"↓ ":"")+MetricText(v),!v.HasValue?UnavailableColor:highlight?BetterErrorColor:Color.white,valueStyle);
            }
            Value(x+labelWidth,baseline[i],better<0);
            Value(x+labelWidth+cell,proposed[i],better>0);
        }
        y+=31*s; Rule(y);
        var toggleStyle=new GUIStyle(style) { fontSize=Mathf.RoundToInt(14*s) };
        MakePassive(toggleStyle,Color.white);
        Rect toggle=new Rect(x,area.y+210*s,width,28*s);
        if(GUI.Button(toggle,(EvaluationDetailsExpanded?"▾":"▸")+"  평가 상세",toggleStyle)) ToggleEvaluationDetails();
        if(!EvaluationDetailsExpanded) return;
        var detailStyle=new GUIStyle(style) { wordWrap=true, fontSize=Mathf.RoundToInt(13*s), alignment=TextAnchor.UpperLeft };
        string Seconds(double? v)=>v.HasValue?v.Value.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+" s":"N/A";
        string detail=result.Status+"\nBaseline: "+result.Baseline.Status+" / Proposed: "+result.Proposed.Status
            +"\n"+result.Window+"\n"+(result.IsGroupMean?"평균 비행 시간":"비행 시간")+"  B "+Seconds(result.Baseline.FlightSeconds)+" / P "+Seconds(result.Proposed.FlightSeconds)
            +(result.IsGroupMean?"\n"+result.AggregationDetails:"")
            +"\nReference 비행: "+Seconds(result.ReferenceFlightSeconds)+"\n"+TrajectoryEvaluationResult.Coordinates
            +"\n착지 오차: Impact Error (바닥 XZ 거리)"
            +"\n"+GroupPrecisionEvaluation.DisabledReason
            +"\n"+ImpactEstimationDetails()
            +"\n"+manager.ExternalReferenceDetails;
        Rect viewport=new Rect(x,area.y+244*s,width,Mathf.Max(0,area.height-252*s));
        if(viewport.height<=0) return;
        Rule(viewport.y-5*s);
        float contentWidth=width-18*s;
        float contentHeight=detailStyle.CalcHeight(new GUIContent(detail),contentWidth)+8*s;
        evaluationDetailScroll=GUI.BeginScrollView(viewport,evaluationDetailScroll,new Rect(0,0,contentWidth,contentHeight));
        ShadowLabel(new Rect(0,0,contentWidth,contentHeight),detail,detailStyle,muted);
        GUI.EndScrollView();
    }

    private string ImpactEstimationDetails()
    {
        var details=new List<string>();
        foreach(var attempt in manager.AttemptGroup.Attempts)
            if(attempt.Proposed?.EstimatedImpactDetails!=null)
                details.Add(attempt.Label+": "+attempt.Proposed.EstimatedImpactDetails);
        if(details.Count==0 && manager.Proposed?.EstimatedImpactDetails!=null)
            details.Add(manager.Proposed.EstimatedImpactDetails);
        return string.Join("\n",details);
    }

    private void EnsureEvaluationPanel()
    {
        if(evaluationPanel!=null) return;
        const int size=32; const float radius=8;
        evaluationPanel=new Texture2D(size,size,TextureFormat.RGBA32,false) { filterMode=FilterMode.Bilinear };
        for(int y=0;y<size;y++) for(int x=0;x<size;x++)
        {
            float cx=Mathf.Clamp(x,radius,size-1-radius),cy=Mathf.Clamp(y,radius,size-1-radius);
            float distance=Vector2.Distance(new Vector2(x,y),new Vector2(cx,cy));
            Color fill=new Color(0.055f,0.075f,0.105f,0.50f);
            bool border=x==0 || y==0 || x==size-1 || y==size-1 || distance>radius-1;
            evaluationPanel.SetPixel(x,y,distance>radius?Color.clear:border?new Color(0.38f,0.45f,0.55f,0.40f):fill);
        }
        evaluationPanel.Apply();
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
        var shadow = new GUIStyle(style); shadow.normal.textColor = new Color(0, 0, 0, 0.9f*color.a);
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
    private void OnDisable() { PathFieldFocused = false; if (manager != null) { manager.Notice -= AddNotice; manager.visualizer?.ResetLegendFocus(); } }
    private void OnEnable() { if (manager != null) { manager.Notice -= AddNotice; manager.Notice += AddNotice; } }
    private void OnDestroy() { AnalysisView?.Dispose(); if (font != null) Destroy(font); if (disc != null) Destroy(disc); if (switchTrack != null) Destroy(switchTrack); if (evaluationPanel != null) Destroy(evaluationPanel); }
}
