using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

// Evaluation-only workspace. Recorded observations remain separate from all
// temporary experiments. No B provider is installed and no telemetry is written.
public sealed class AttemptAnalysisView : IDisposable
{
    private readonly ThrowEvaluationManager manager;
    private readonly List<AttemptStateObservation> rows=new();
    private readonly Dictionary<int,HistoryCandidateResult> candidates=new();
    private readonly Queue<(int row,HistoryCandidateSelection choice)> jobs=new();
    private readonly HistoryCandidateSelection choice=new();
    private static readonly Color Cyan=new(0.05f,0.90f,0.93f), Amber=new(1,.58f,.12f), Violet=new(.75f,.35f,.95f);
    private static readonly Color Background=new(.04f,.055f,.065f,.99f), Panel=new(.065f,.08f,.09f,.98f);
    private readonly string[] tabs={"시점 분석","구간 분석","State 분포"};
    private static readonly string[] Axes={"속력 (m/s)","발사각 (°)","수평 방향 (°)","발사 X (m)","발사 Y (m)","발사 Z (m)"};
    private object source;
    private BallTrajectoryData reference;
    private string referenceHash;
    private int selected,tab,xAxis,yAxis=1,drag=-1;
    private bool visible,all,publishDirty,queueDirty;
    private double schedule;
    private Vector2 scroll;
    private HistoryCandidateSimulation simulation;
    private Camera previewCamera;
    private RenderTexture previewTexture;
    private Bounds previewBounds;
    private EvaluationFreeCamera previewNavigation;
    private Rect previewScreenRect;
    private bool navigating,previousVisible;
    private CursorLockMode previousLock;
    private GUIStyle label,button,title;
    private float scale=1;
    private string pointInput="0";
    private double displayedPoint=double.NaN;
    public IReadOnlyList<AttemptStateObservation> Rows=>rows;
    public IReadOnlyDictionary<int,HistoryCandidateResult> Candidates=>candidates;
    public bool Calculating=>queueDirty || jobs.Count>0;
    public int ActiveTab=>tab;
    public Rect Area=>new(8,8,Screen.width-16,Screen.height-16);
    public bool Visible
    {
        get=>visible;
        set
        {
            if(value==visible) return;
            visible=value;
            if(previewCamera!=null) previewCamera.enabled=value;
            if(value)
            {
                manager.StopRecordedPlayback(); manager.GameView.ReleasePathFocus(); Refresh(); publishDirty=true;
                if(candidates.Count<rows.Count) { queueDirty=true; schedule=Time.unscaledTimeAsDouble; }
            }
            else
            {
                ReleaseCursor(); jobs.Clear(); drag=-1; GUIUtility.hotControl=0;
                if(manager.AttemptGroup.Attempts.Count>0 && !manager.AttemptGroup.Busy)
                {
                    if(manager.AttemptGroup.ShowingAll) manager.AttemptGroup.ShowAll();
                    else manager.AttemptGroup.Select(manager.AttemptGroup.SelectedIndex);
                }
                else if(manager.Baseline!=null) manager.LoadBaseline();
            }
        }
    }
    public AttemptAnalysisView(ThrowEvaluationManager owner) { manager=owner; }
    public void Refresh()
    {
        if(manager.AttemptGroup.Loading) return;
        var attempts=manager.AttemptGroup.Attempts;
        object current=attempts.Count>0?attempts[0]:manager.Baseline;
        if(ReferenceEquals(source,current) && reference==manager.Reference && referenceHash==manager.ReferenceSha256) return;
        source=current; reference=manager.Reference; referenceHash=manager.ReferenceSha256;
        rows.Clear(); selected=0;
        if(attempts.Count==0) rows.AddRange(AttemptStateAnalysis.Extract(-1,"현재 Attempt",manager.ControllerData,manager.Baseline,reference,manager.ReferenceMatchesAttempt==true));
        else for(int i=0;i<attempts.Count;i++)
        {
            var a=attempts[i];
            rows.AddRange(AttemptStateAnalysis.Extract(i,a.Label,a.Controller,a.Baseline,reference,
                !string.IsNullOrEmpty(referenceHash) && string.Equals(referenceHash,a.ReferenceHash,StringComparison.OrdinalIgnoreCase)));
        }
        if(manager.AttemptGroup.SelectedIndex>=0)
        { int found=rows.FindIndex(r=>r.AttemptIndex==manager.AttemptGroup.SelectedIndex); if(found>=0) selected=found; }
        simulation?.Dispose(); simulation=null;
        Changed();
    }
    public void Tick()
    {
        if(!visible || manager.Running || manager.AttemptGroup.Loading) return;
        Refresh();
        NavigatePreview();
        if(rows.Count==0) return;
        if(!manager.AttemptGroup.ShowingAll && rows[selected].AttemptIndex!=manager.AttemptGroup.SelectedIndex)
        { int i=rows.FindIndex(r=>r.AttemptIndex==manager.AttemptGroup.SelectedIndex); if(i>=0) { selected=i; publishDirty=true; } }
        var keyboard=Keyboard.current;
        if(keyboard!=null && !manager.GameView.PathFieldFocused && GUI.GetNameOfFocusedControl()!="HistoryPoint")
        {
            if(keyboard.upArrowKey.wasPressedThisFrame) Select(Mathf.Max(0,selected-1));
            if(keyboard.downArrowKey.wasPressedThisFrame) Select(Mathf.Min(rows.Count-1,selected+1));
        }
        if(queueDirty && Time.unscaledTimeAsDouble>=schedule && drag<0) Queue();
        if(jobs.Count>0)
        {
            var job=jobs.Dequeue(); var row=rows[job.row];
            HistoryCandidateResult result;
            try
            {
                if(simulation==null) simulation=new HistoryCandidateSimulation(manager);
                var state=HistoryCandidateSelection.BuildExperiment(row.FullHistory,row.Release,job.choice);
                result=!job.choice.Interval && Math.Abs(job.choice.Point)<1e-9
                    ?new HistoryCandidateResult { State=state,Trajectory=new BallTrajectoryData(null,row.Flight.Samples),Error=row.ImpactError }
                    :simulation.Simulate(state,row.Release.time,row.Target);
            }
            catch(Exception e) { result=new HistoryCandidateResult { Issue=e.Message }; }
            candidates[job.row]=result; if(all || job.row==selected) publishDirty=true;
        }
        if(publishDirty) Publish();
    }
    private void Changed()
    {
        candidates.Clear(); jobs.Clear();
        queueDirty=true; schedule=Time.unscaledTimeAsDouble+.12;
        publishDirty=true;
    }
    private void Queue()
    {
        queueDirty=false; jobs.Clear();
        for(int n=0;n<rows.Count;n++)
        {
            int i=n==0?selected:n<=selected?n-1:n;
            jobs.Enqueue((i,choice.Copy()));
        }
    }
    public void SetTab(int value)
    {
        tab=Mathf.Clamp(value,0,2); drag=-1;
        if(tab<2 && choice.Interval!=(tab==1)) { choice.Interval=tab==1; Changed(); }
    }
    public void SetPoint(double seconds)
    { choice.Interval=false; choice.Point=Math.Min(0,seconds); Changed(); }
    public void SetInterval(double start,double end)
    { choice.Interval=true; choice.Start=Math.Min(start,end); choice.End=Math.Min(0,Math.Max(start,end)); Changed(); }
    public void SetControls(bool releasePosition,bool speed,bool elevation,bool heading)
    {
        choice.UseReleasePosition=releasePosition; choice.LockSpeed=speed;
        choice.LockElevation=elevation; choice.LockHeading=heading; Changed();
    }
    public void Select(int index)
    {
        if(index<0 || index>=rows.Count || manager.AttemptGroup.Busy) return;
        selected=index;
        if(rows[index].AttemptIndex>=0) manager.AttemptGroup.Select(rows[index].AttemptIndex);
        publishDirty=true;
        // Selection never resets the common candidate or recomputes outcomes.
        scroll.y=Mathf.Clamp(index*38*scale-100*scale,0,Mathf.Max(0,rows.Count*38*scale-180*scale));
    }
    private void Publish()
    {
        publishDirty=false;
        if(rows.Count==0) return;
        var view=manager.visualizer;
        view.ClearTrajectories(); view.SetPlaybackEnabled(false);
        previewBounds=new Bounds(rows[selected].Release.position,Vector3.one*.3f);
        void Add(string key,BallTrajectoryData data)
        {
            if(data==null) return;
            view.SetTrajectory(key,data);
            foreach(var sample in data.Samples)
                if(sample.position.y>=-0.5f) previewBounds.Encapsulate(sample.position);
        }
        foreach(int i in all?Enumerable.Range(0,rows.Count):new[]{selected})
        {
            Add("Baseline#History"+i,new BallTrajectoryData(null,rows[i].Flight.Samples));
            if(candidates.TryGetValue(i,out var result)) Add("Proposed#History"+i,result.Trajectory);
        }
        Add("Reference",reference);
        foreach(var env in manager.physicsEnvironment)
            if(env.layer!=LayerMask.NameToLayer("Floor")) foreach(var renderer in env.GetComponentsInChildren<Renderer>()) previewBounds.Encapsulate(renderer.bounds);
        view.SetVisibleTime(double.PositiveInfinity);
        if(previewCamera!=null) FramePreview();
    }
    public void Draw(GUIStyle text,GUIStyle originalButton)
    {
        if(!visible) return;
        Refresh(); scale=EvaluationGameView.Scale(Screen.width,Screen.height);
        label=new GUIStyle(text) { fontSize=Mathf.RoundToInt(14*scale),wordWrap=false,alignment=TextAnchor.MiddleLeft };
        label.normal.textColor=new Color(.88f,.92f,.94f);
        button=new GUIStyle(GUIStyle.none) { font=text.font,fontSize=label.fontSize,alignment=TextAnchor.MiddleCenter };
        button.normal.textColor=Color.white;
        title=new GUIStyle(label) { fontSize=Mathf.RoundToInt(19*scale),fontStyle=FontStyle.Bold };
        Rect area=Area; Fill(area,Background);
        GUI.BeginGroup(area);
        float w=area.width,h=area.height,gap=10*scale,top=106*scale,bottom=34*scale;
        GUI.Label(new Rect(16,0,w-90,44*scale),"VR Throw · 분석",title);
        if(Btn(new Rect(w-44*scale,5*scale,34*scale,30*scale),"×")) { Visible=false; GUI.EndGroup(); return; }
        for(int i=0;i<tabs.Length;i++) if(Btn(new Rect(gap+i*(w-gap)/tabs.Length,48*scale,(w-gap)/tabs.Length-gap,42*scale),tabs[i],tab==i)) SetTab(i);
        if(rows.Count==0 || manager.AttemptGroup.Loading)
        { GUI.Label(new Rect(20,top,w-40,50),"CSV Load에서 Controller와 Baseline을 불러와 주세요.",label); GUI.EndGroup(); return; }
        float left=Mathf.Clamp(w*.09f,85*scale,140*scale), right=w*.35f;
        Rect list=new(gap,top,left,h-top-bottom-gap);
        Rect center=new(list.xMax+gap,top,w-left-right-gap*4,h-top-bottom-gap);
        Rect preview=new(center.xMax+gap,top,right,h-top-bottom-gap);
        Fill(list,Panel); Fill(center,Panel); Fill(preview,Panel);
        Sidebar(list);
        if(tab<2) HistoryPanel(center);
        else DistributionPanel(center);
        Preview(preview);
        float footer=h-bottom;
        float legendX=w-460*scale;
        Legend(legendX,footer,"Baseline",manager.visualizer.baselineColor);
        Legend(legendX+150*scale,footer,"Proposed",manager.visualizer.proposedColor);
        Legend(legendX+300*scale,footer,"Reference",manager.visualizer.referenceColor);
        if(Calculating) GUI.Label(new Rect(16,footer,180*scale,bottom),"계산 중",label);
        GUI.EndGroup();
        if(Event.current.rawType==EventType.MouseUp) { drag=-1; GUIUtility.hotControl=0; }
    }
    private void Sidebar(Rect r)
    {
        float rowHeight=38*scale;
        float top=tab<2?50*scale:8;
        scroll=GUI.BeginScrollView(new Rect(r.x,r.y+top,r.width,r.height-top-44*scale),scroll,new Rect(0,0,r.width-19,rows.Count*rowHeight));
        for(int i=0;i<rows.Count;i++)
        {
            Rect row=new(0,i*rowHeight,r.width-20,rowHeight-2);
            string name=rows[i].Label.Replace("Attempt ","");
            if(Btn(row,name,i==selected)) Select(i);
            if(i==selected) Fill(new Rect(row.x,row.y,3,row.height),Cyan);
        }
        GUI.EndScrollView();
        if(Btn(new Rect(r.x+8,r.yMax-36*scale,(r.width-24)/2,28*scale),"↑")) Select(Mathf.Max(0,selected-1));
        if(Btn(new Rect(r.center.x+4,r.yMax-36*scale,(r.width-24)/2,28*scale),"↓")) Select(Mathf.Min(rows.Count-1,selected+1));
    }
    private void HistoryPanel(Rect r)
    {
        float pad=16*scale,deltaWidth=94*scale;
        Rect content=new(r.x,r.y,r.width-deltaWidth,r.height);
        GUI.Label(new Rect(content.x+pad,r.y+8,content.width-2*pad,32*scale),tabs[tab],title);
        string time=choice.Interval?$"{choice.Start*1000:F0} ~ {choice.End*1000:F0} ms":$"{choice.Point*1000:F0} ms";
        var rightLabel=new GUIStyle(label){alignment=TextAnchor.MiddleRight};
        if(choice.Interval) GUI.Label(new Rect(content.center.x,r.y+8,content.width/2-pad,32*scale),time,rightLabel);
        else
        {
            if(displayedPoint!=choice.Point){displayedPoint=choice.Point;pointInput=(choice.Point*1000).ToString("0.###",System.Globalization.CultureInfo.InvariantCulture);}
            GUI.SetNextControlName("HistoryPoint");
            pointInput=GUI.TextField(new Rect(content.xMax-198*scale,r.y+10*scale,92*scale,27*scale),pointInput,12);
            GUI.Label(new Rect(content.xMax-102*scale,r.y+10*scale,25*scale,27*scale),"ms",label);
            if(Btn(new Rect(content.xMax-73*scale,r.y+10*scale,58*scale,27*scale),"적용"))
            {
                if(double.TryParse(pointInput,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var ms) && double.IsFinite(ms) && ms<=0)
                    SetPoint(ms/1000);
            }
        }
        float controls=choice.Interval?155*scale:48*scale;
        Rect charts=new(content.x+pad,r.y+50*scale,content.width-2*pad,r.height-60*scale-controls);
        HistoryCharts(charts,3,true);
        float y=r.yMax-controls+8*scale;
        GUI.Label(new Rect(content.x+pad,y,76*scale,28*scale),"발사 위치",label);
        if(Btn(new Rect(content.x+pad+82*scale,y,content.width-2*pad-82*scale,28*scale),
            choice.UseReleasePosition?"실제 Release":choice.Interval?"선택 구간 끝":"선택 시점"))
            SetControls(!choice.UseReleasePosition,choice.LockSpeed,choice.LockElevation,choice.LockHeading);
        if(choice.Interval)
        {
            WeightEditor(new Rect(content.x+pad,y+42*scale,content.width-2*pad,controls-65*scale));
        }
        DeltaColumn(new Rect(content.xMax+4*scale,r.y,deltaWidth-8*scale,r.height));
    }
    private void DeltaColumn(Rect r)
    {
        var small=new GUIStyle(label){fontSize=Mathf.RoundToInt(11*scale),alignment=TextAnchor.MiddleCenter};
        GUI.Label(new Rect(r.x,r.y+8,r.width,32*scale),"Δ 착지 (m)",small);
        float magnitude=0.001f;
        for(int i=0;i<rows.Count;i++)
            if(candidates.TryGetValue(i,out var candidate) && candidate.Error.HasValue && rows[i].ImpactError.HasValue)
                magnitude=Mathf.Max(magnitude,Mathf.Abs(candidate.Error.Value-rows[i].ImpactError.Value));
        small.fontStyle=FontStyle.Bold;
        float rowHeight=38*scale;
        Vector2 deltaScroll=GUI.BeginScrollView(new Rect(r.x,r.y+50*scale,r.width,r.height-94*scale),new Vector2(0,scroll.y),
            new Rect(0,0,r.width-18,rows.Count*rowHeight));
        scroll.y=deltaScroll.y;
        for(int i=0;i<rows.Count;i++)
        {
            candidates.TryGetValue(i,out var result);
            float? delta=result?.Error.HasValue==true && rows[i].ImpactError.HasValue?
                result.Error.Value-rows[i].ImpactError.Value:(float?)null;
            Rect cell=new(0,i*rowHeight,r.width-18,rowHeight-2);
            Color neutral=new Color(.17f,.19f,.22f);
            Color background=delta.HasValue ? Color.Lerp(neutral,
                delta.Value<0?new Color(.08f,.44f,.25f):new Color(.65f,.12f,.18f),
                Mathf.Clamp01(Mathf.Abs(delta.Value)/magnitude)) : new Color(.10f,.12f,.14f);
            Fill(cell,background);
            if(i==selected)
            {
                float border=2*scale;
                Fill(new Rect(cell.x,cell.y,cell.width,border),Cyan);
                Fill(new Rect(cell.x,cell.yMax-border,cell.width,border),Cyan);
                Fill(new Rect(cell.x,cell.y,border,cell.height),Cyan);
                Fill(new Rect(cell.xMax-border,cell.y,border,cell.height),Cyan);
            }
            small.normal.textColor=delta.HasValue?Color.white:Color.gray;
            var content=new GUIContent(delta.HasValue?delta.Value.ToString("+0.00;-0.00;0.00"):"—",Short(rows[i]));
            if(GUI.Button(cell,content,small)) Select(i);
        }
        GUI.EndScrollView();
    }
    private void HistoryCharts(Rect area,int lanes,bool interactive)
    {
        var row=rows[selected]; var samples=row.FullHistory;
        if(samples.Length<2) { GUI.Label(area,"잡기 이후 Controller History 없음",label); return; }
        double start=samples[0].time-row.Release.time;
        if(start>=0) return;
        Rect plotArea=new(area.x+55*scale,area.y,Mathf.Max(1,area.width-145*scale),area.height-27*scale);
        float laneHeight=plotArea.height/lanes;
        float X(double offset)=>plotArea.x+(float)((offset-start)/-start)*plotArea.width;
        for(int lane=0;lane<lanes;lane++)
        {
            int signal=lanes==2 && lane==1?2:lane;
            Rect plot=new(plotArea.x,plotArea.y+lane*laneHeight+20*scale,plotArea.width,Mathf.Max(1,laneHeight-32*scale));
            var values=samples.Select(s=>signal==0?s.calculatedVelocity.magnitude:signal==1?Mathf.Atan2(s.calculatedVelocity.y,new Vector2(s.calculatedVelocity.x,s.calculatedVelocity.z).magnitude)*Mathf.Rad2Deg:row.HeadingOf(s.calculatedVelocity)).ToArray();
            if(signal==2) for(int i=1;i<values.Length;i++) values[i]=values[i-1]+Mathf.DeltaAngle(values[i-1],values[i]);
            float lo=signal==0?0:values.Min(),hi=values.Max(); Expand(ref lo,ref hi);
            Grid(plot,(float)(start*1000),0,lo,hi,lane==lanes-1," ms");
            string name=new[]{"속력","상하","좌우"}[signal];
            var signalLabel=new GUIStyle(label){fontSize=Mathf.RoundToInt(12*scale)};
            GUI.Label(new Rect(plot.xMax+10*scale,plot.y,80*scale,24*scale),name+(signal==0?" m/s":" °"),signalLabel);
            bool locked=signal==0?choice.LockSpeed:signal==1?choice.LockElevation:choice.LockHeading;
            if(Btn(new Rect(plot.xMax+10*scale,plot.y+28*scale,65*scale,25*scale),locked?"고정 ✓":"고정",locked))
            {
                SetControls(choice.UseReleasePosition,signal==0?!locked:choice.LockSpeed,
                    signal==1?!locked:choice.LockElevation,signal==2?!locked:choice.LockHeading);
            }
            Color color=signal==0?Cyan:signal==1?Amber:Violet;
            Vector2 P(int i)=>new(X(samples[i].time-row.Release.time),plot.yMax-(values[i]-lo)/(hi-lo)*plot.height);
            for(int i=1;i<values.Length;i++) Line(P(i-1),P(i),color);
            if(tab<2)
            {
                if(choice.Interval)
                {
                    float x0=Mathf.Clamp(X(choice.Start),plot.x,plot.xMax),x1=Mathf.Clamp(X(choice.End),plot.x,plot.xMax);
                    Fill(new Rect(x0,plot.y,Mathf.Max(0,x1-x0),plot.height),new Color(0,.8f,.9f,.12f));
                    Marker(X(choice.Start),plot,Cyan); Marker(X(choice.End),plot,Cyan);
                }
                else Marker(X(choice.Point),plot,Cyan);
            }
            Marker(plot.xMax,plot,Color.white);
        }
        GUI.Label(new Rect(plotArea.xMax-70*scale,area.y,70*scale,20*scale),"Release",label);
        if(!interactive) return;
        int control=GUIUtility.GetControlID(FocusType.Passive);
        var e=Event.current;
        if(e.type==EventType.MouseDown && e.button==0 && plotArea.Contains(e.mousePosition))
        {
            GUIUtility.hotControl=control;
            drag=choice.Interval?(Mathf.Abs(e.mousePosition.x-X(choice.Start))<Mathf.Abs(e.mousePosition.x-X(choice.End))?0:1):2;
            e.Use();
        }
        if((e.type==EventType.MouseDrag || e.type==EventType.MouseDown) && GUIUtility.hotControl==control && drag>=0 && drag<=2)
        {
            double t=start+Mathf.Clamp01((e.mousePosition.x-plotArea.x)/plotArea.width)*-start;
            if(drag==2) choice.Point=t;
            else if(drag==0) choice.Start=Math.Min(t,choice.End-.001);
            else choice.End=Math.Max(choice.Start+.001,Math.Min(0,t));
            Changed(); e.Use();
        }
        if(e.rawType==EventType.MouseUp && GUIUtility.hotControl==control) { GUIUtility.hotControl=0; drag=-1; }
    }
    private void WeightEditor(Rect r)
    {
        GUI.Label(new Rect(r.x,r.y,70*scale,24*scale),"가중치",label);
        Rect plot=new(r.x+70*scale,r.y+8,r.width-85*scale,Mathf.Max(12,r.height-26*scale));
        Grid(plot,(float)(choice.Start*1000),(float)(choice.End*1000),0,1,false);
        var tick=new GUIStyle(label){fontSize=Mathf.RoundToInt(11*scale)};
        GUI.Label(new Rect(plot.x,plot.yMax+3*scale,85*scale,20*scale),$"{choice.Start*1000:F0} ms",tick);
        tick.alignment=TextAnchor.MiddleRight;
        GUI.Label(new Rect(plot.xMax-85*scale,plot.yMax+3*scale,85*scale,20*scale),$"{choice.End*1000:F0} ms",tick);
        Vector2 P(int i)=>new(plot.x+i*plot.width/3,plot.yMax-choice.Weights[i]*plot.height);
        for(int i=1;i<4;i++) Line(P(i-1),P(i),Cyan);
        for(int i=0;i<4;i++) Dot(P(i),8*scale,Cyan);
        var e=Event.current;
        int id=GUIUtility.GetControlID(FocusType.Passive);
        if(e.type==EventType.MouseDown && e.button==0 && plot.Contains(e.mousePosition))
        { drag=10+Mathf.Clamp(Mathf.RoundToInt((e.mousePosition.x-plot.x)/plot.width*3),0,3); GUIUtility.hotControl=id; e.Use(); }
        if(e.type==EventType.MouseDrag && GUIUtility.hotControl==id && drag>=10)
        { choice.Weights[drag-10]=Mathf.Clamp01((plot.yMax-e.mousePosition.y)/plot.height); Changed(); e.Use(); }
        if(e.rawType==EventType.MouseUp && GUIUtility.hotControl==id) { drag=-1; GUIUtility.hotControl=0; }
    }
    private void DistributionPanel(Rect r)
    {
        GUI.Label(new Rect(r.x+14*scale,r.y+8,r.width-28*scale,30*scale),"State 분포 · Baseline",title);
        Rect area=new(r.x+60*scale,r.y+85*scale,r.width-85*scale,Mathf.Max(40*scale,r.height-160*scale));
        float xmin=rows.Min(v=>Value(v,xAxis)),xmax=rows.Max(v=>Value(v,xAxis));
        float ymin=rows.Min(v=>Value(v,yAxis)),ymax=rows.Max(v=>Value(v,yAxis)); Expand(ref xmin,ref xmax); Expand(ref ymin,ref ymax);
        Grid(area,xmin,xmax,ymin,ymax,true);
        if(Btn(new Rect(area.x,r.y+45*scale,180*scale,26*scale),"Y · "+Axes[yAxis]+" ▾")) yAxis=(yAxis+1)%Axes.Length;
        if(Btn(new Rect(area.xMax-180*scale,area.yMax+28*scale,180*scale,26*scale),"X · "+Axes[xAxis]+" ▾")) xAxis=(xAxis+1)%Axes.Length;
        float max=Mathf.Max(.001f,rows.Max(v=>v.ImpactError??0));
        for(int i=0;i<rows.Count;i++)
        {
            Vector2 p=new(area.x+(Value(rows[i],xAxis)-xmin)/(xmax-xmin)*area.width,area.yMax-(Value(rows[i],yAxis)-ymin)/(ymax-ymin)*area.height);
            if(i==selected) { Dot(p,14*scale,Cyan); Dot(p,11*scale,Color.white); }
            Dot(p,6*scale,rows[i].ImpactError.HasValue?Color.Lerp(Color.green,Color.red,rows[i].ImpactError.Value/max):Color.gray);
            if(Event.current.type==EventType.MouseDown && Event.current.button==0 && Vector2.Distance(p,Event.current.mousePosition)<9*scale) { Select(i); Event.current.Use(); }
        }
    }
    private void Preview(Rect r)
    {
        GUI.Label(new Rect(r.x+14*scale,r.y+8,r.width-150*scale,32*scale),"Attempt "+Short(rows[selected]),title);
        if(Btn(new Rect(r.xMax-132*scale,r.y+10*scale,57*scale,27*scale),"선택",!all)) { all=false; publishDirty=true; }
        if(Btn(new Rect(r.xMax-71*scale,r.y+10*scale,57*scale,27*scale),"전체",all)) { all=true; publishDirty=true; }
        Rect viewport=new(r.x+8*scale,r.y+53*scale,r.width-16*scale,r.height-118*scale);
        previewScreenRect=new Rect(viewport.position+Area.position,viewport.size);
        int width=Mathf.Clamp((int)viewport.width,64,1024),height=Mathf.Clamp((int)viewport.height,64,1024);
        if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            if(previewCamera==null)
            {
                previewCamera=new GameObject("History Preview Camera").AddComponent<Camera>();
                previewCamera.CopyFrom(manager.evaluationCamera); previewCamera.depth=manager.evaluationCamera.depth+1;
                previewNavigation=previewCamera.gameObject.AddComponent<EvaluationFreeCamera>();
                previewNavigation.enabled=false;
                var original=manager.evaluationCamera.GetComponent<EvaluationFreeCamera>();
                if(original!=null)
                {
                    previewNavigation.moveSpeed=original.moveSpeed; previewNavigation.fastMultiplier=original.fastMultiplier;
                    previewNavigation.mouseSensitivity=original.mouseSensitivity;
                }
            }
            if(previewTexture==null || previewTexture.width!=width || previewTexture.height!=height)
            {
                if(previewTexture!=null) { previewTexture.Release(); UnityEngine.Object.Destroy(previewTexture); }
                previewTexture=new RenderTexture(width,height,24); previewTexture.Create();
                previewCamera.targetTexture=previewTexture; previewCamera.rect=new Rect(0,0,1,1); FramePreview();
            }
            previewCamera.enabled=true;
            GUI.DrawTexture(viewport,previewTexture,ScaleMode.StretchToFill,false);
        }
        float ly=viewport.y+10*scale,lx=viewport.xMax-120*scale;
        Legend(lx,ly,"Baseline",manager.visualizer.baselineColor); Legend(lx,ly+24*scale,"Reference",manager.visualizer.referenceColor); Legend(lx,ly+48*scale,"후보",manager.visualizer.proposedColor);
        candidates.TryGetValue(selected,out var result);
        string Error(float? value)=>value.HasValue?value.Value.ToString("F3")+" m":"—";
        GUI.Label(new Rect(r.x+14*scale,r.yMax-55*scale,r.width-28*scale,25*scale),"착지 오차   Baseline "+Error(rows[selected].ImpactError)+"   후보 "+Error(result?.Error),label);
        if(result?.Issue!=null)
        {
            var wrap=new GUIStyle(label){wordWrap=true,fontSize=Mathf.RoundToInt(11*scale)};
            GUI.Label(new Rect(r.x+14*scale,r.yMax-30*scale,r.width-28*scale,28*scale),result.Issue,wrap);
        }
    }
    private void FramePreview()
    {
        if(previewCamera==null || previewNavigation?.HasNavigated==true) return;
        previewCamera.orthographic=true;
        previewCamera.aspect=previewTexture!=null?(float)previewTexture.width/previewTexture.height:1;
        Vector3 offset=Quaternion.Euler(18,75,0)*Vector3.back;
        float distance=Mathf.Max(12,previewBounds.size.magnitude*2);
        previewCamera.transform.SetPositionAndRotation(previewBounds.center+offset*distance,Quaternion.LookRotation(-offset,Vector3.up));
        float horizontal=0,vertical=0;
        for(int x=-1;x<=1;x+=2) for(int y=-1;y<=1;y+=2) for(int z=-1;z<=1;z+=2)
        {
            Vector3 p=Vector3.Scale(previewBounds.extents,new Vector3(x,y,z));
            horizontal=Mathf.Max(horizontal,Mathf.Abs(Vector3.Dot(p,previewCamera.transform.right)));
            vertical=Mathf.Max(vertical,Mathf.Abs(Vector3.Dot(p,previewCamera.transform.up)));
        }
        previewCamera.orthographicSize=(Mathf.Max(.7f,vertical,horizontal/previewCamera.aspect)*1.15f+.15f);
        previewCamera.nearClipPlane=.1f; previewCamera.farClipPlane=distance*3;
    }
    private void NavigatePreview()
    {
        var mouse=Mouse.current; var keyboard=Keyboard.current;
        if(previewNavigation==null || mouse==null || !Application.isFocused || keyboard?.escapeKey.wasPressedThisFrame==true)
        { ReleaseCursor(); return; }
        Vector2 p=mouse.position.ReadValue(); p.y=Screen.height-p.y;
        if(!navigating && mouse.rightButton.wasPressedThisFrame && previewScreenRect.Contains(p))
        {
            navigating=true; previousLock=Cursor.lockState; previousVisible=Cursor.visible;
            Cursor.lockState=CursorLockMode.Locked; Cursor.visible=false;
        }
        if(!navigating) return;
        if(!mouse.rightButton.isPressed) { ReleaseCursor(); return; }
        Vector3 move=Vector3.zero;
        if(keyboard!=null)
        {
            move.x=(keyboard.dKey.isPressed?1:0)-(keyboard.aKey.isPressed?1:0);
            move.z=(keyboard.wKey.isPressed?1:0)-(keyboard.sKey.isPressed?1:0);
            move.y=(keyboard.eKey.isPressed?1:0)-(keyboard.qKey.isPressed?1:0);
        }
        previewNavigation.Navigate(mouse.delta.ReadValue(),move,
            keyboard?.leftShiftKey.isPressed==true || keyboard?.rightShiftKey.isPressed==true,Time.unscaledDeltaTime);
    }
    private void ReleaseCursor()
    {
        if(!navigating) return;
        navigating=false; Cursor.lockState=previousLock; Cursor.visible=previousVisible;
    }
    private static float Value(AttemptStateObservation row,int axis)=>axis switch { 0=>row.Speed,1=>row.Elevation,2=>row.Heading,3=>row.Release.position.x,4=>row.Release.position.y,_=>row.Release.position.z };
    private static string Short(AttemptStateObservation row)=>row.Label.Replace("Attempt ","");
    private bool Btn(Rect r,string text,bool active=false)
    {
        Fill(r,active?new Color(.025f,.28f,.31f):new Color(.11f,.13f,.15f));
        if(active) { Fill(new Rect(r.x,r.y,r.width,1),Cyan); Fill(new Rect(r.x,r.yMax-1,r.width,1),Cyan); }
        return GUI.Button(r,text,button);
    }
    private void Legend(float x,float y,string text,Color color)
    { Line(new Vector2(x,y+13*scale),new Vector2(x+26*scale,y+13*scale),color,2); GUI.Label(new Rect(x+34*scale,y,115*scale,27*scale),text,label); }
    private static void Marker(float x,Rect plot,Color color)
    { if(x>=plot.x && x<=plot.xMax) Line(new Vector2(x,plot.y),new Vector2(x,plot.yMax),color); }
    private void Grid(Rect r,float xmin,float xmax,float ymin,float ymax,bool time,string suffix="")
    {
        var small=new GUIStyle(label){fontSize=Mathf.RoundToInt(11*scale)};
        for(int i=0;i<=4;i++)
        {
            float t=i/4f,x=r.x+t*r.width,y=r.yMax-t*r.height;
            Line(new Vector2(x,r.y),new Vector2(x,r.yMax),new Color(1,1,1,.12f));
            Line(new Vector2(r.x,y),new Vector2(r.xMax,y),new Color(1,1,1,.12f));
            if(time) GUI.Label(new Rect(x-20*scale,r.yMax+3*scale,70*scale,20*scale),Mathf.Lerp(xmin,xmax,t).ToString("0.##")+suffix,small);
            if(i%2==0) GUI.Label(new Rect(r.x-42*scale,y-8*scale,40*scale,20*scale),Mathf.Lerp(ymin,ymax,t).ToString("0.#"),small);
        }
    }
    private static void Expand(ref float lo,ref float hi) { if(hi-lo<.0001f) { lo-=.5f; hi+=.5f; } }
    private static void Fill(Rect r,Color c) { var old=GUI.color; GUI.color=c; GUI.DrawTexture(r,Texture2D.whiteTexture); GUI.color=old; }
    private static void Dot(Vector2 p,float size,Color color)=>Fill(new Rect(p.x-size/2,p.y-size/2,size,size),color);
    private static void Line(Vector2 a,Vector2 b,Color color,float width=1)
    {
        var matrix=GUI.matrix; var old=GUI.color; GUI.color=color;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(b.y-a.y,b.x-a.x)*Mathf.Rad2Deg,a);
        GUI.DrawTexture(new Rect(a.x,a.y,Vector2.Distance(a,b),width),Texture2D.whiteTexture);
        GUI.matrix=matrix; GUI.color=old;
    }
    public void Dispose()
    {
        ReleaseCursor();
        simulation?.Dispose(); simulation=null;
        if(previewCamera!=null) UnityEngine.Object.Destroy(previewCamera.gameObject);
        if(previewTexture!=null) { previewTexture.Release(); UnityEngine.Object.Destroy(previewTexture); }
    }
}
