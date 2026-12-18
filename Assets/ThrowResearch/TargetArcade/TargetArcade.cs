using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

// Scene-local game director. The existing live ThrowController manages every grab and release.
public sealed class TargetArcade : MonoBehaviour, IXRSelectFilter
{
    [SerializeField] private ThrowController controller;
    [SerializeField] private PhysicalSpeedStrokeThrowAlgorithm physicalStroke;
    [SerializeField] private Transform proposedGripAttach;
    [SerializeField] private Transform origin, head;
    [SerializeField] private Texture2D guide;
    [SerializeField] private Font lettering;

    [Header("Station in scene coordinates")]
    [Tooltip("시작 지점의 월드 X, Z 좌표입니다. 높이는 씬 바닥 윗면을 사용합니다.")]
    [SerializeField] private Vector2 stationWorldXZ = new Vector2(-1.5f, .3f);
    [SerializeField] private float stationWorldYaw = 180f;

    [Header("Pickup layout (metres)")]
    [Tooltip("시작 지점의 바닥 기준 위치입니다. Y는 바닥에서 잰 높이(m)입니다.")]
    [SerializeField] private Vector3 stationOffset = new Vector3(0f, 1.20f, .35f);
    [Tooltip("거치대 기준점에서 가운데 공 중심까지의 거리입니다.")]
    [SerializeField] private Vector3 ballRowOffset = Vector3.zero;
    [Tooltip("인접한 두 공의 중심 사이 거리입니다.")]
    [SerializeField, Min(0f)] private float ballSpacing = .25f;
    [Tooltip("거치대 기준점에서 박스 중심까지의 거리입니다. 번호표도 함께 이동합니다.")]
    [SerializeField] private Vector3 boxOffset = new Vector3(0f, -.13f, 0f);

    private enum Phase { Guide, Practice, Ready, Play, Feedback, Confirm, Results }
    private readonly string[] names = { "XRI", "PhyStroke", "A1B1" };
    private readonly Color[] colors = { new Color(.15f,.76f,.91f), new Color(1f,.63f,.15f), new Color(.69f,.51f,1f) };
    // Stagger the lanes so nearer screens leave sightlines into the back rows.
    private readonly Vector3[] goals = {
        new Vector3(-3.8f,0,5), new Vector3(0,0,5), new Vector3(3.8f,0,5),
        new Vector3(-4.6f,0,10), new Vector3(2.4f,0,10), new Vector3(10.1f,0,10),
        new Vector3(-15.2f,0,15), new Vector3(-3.6f,0,15), new Vector3(7.3f,0,15)
    };
    private readonly GameObject[] targets = new GameObject[9];
    private Transform rack;
    private float revealAt;
    private const float StandingHeight = 1.80f;
    private const float HiddenHeight = .84f;
    private bool colorSelected;
    private float floorY;
    [SerializeField] private ThrowBall[] balls;
    [SerializeField] private Texture2D[] numberMaps;
    [SerializeField] private Material surface;
    private const int RoundSeconds = 180;
    private const float StationRadius = 1.25f;
    private static readonly Color BoundaryColor = new Color(.12f,.85f,.94f);
    private LineRenderer stationBoundary;
    private const float BurstRadius = 3f;
    private float roundEnds;
    private int secondsLeft, activeTarget = -1;
    private MeshRenderer spentBall;
    private readonly Vector3[] slots = new Vector3[3];
    private MonoBehaviour[] algorithms;
    private ThrowBall ball;
    private Transform field;
    private GameObject marker;
    private Vector3? lastContactPosition;
    private Collider rollingCollider;
    private float burstStartedAt;
    private Text guideMessage;
    private TMPro.TMP_FontAsset hudFont;
    private TMPro.TextMeshProUGUI message, hud;
    private RawImage picture;
    private RectTransform board;
    private AudioSource warning;
    private AudioClip warningTone, burstTone;
    private Phase phase;
    private int choice = -1, count, score;
    private bool flight, outside, leftArea, aWasDown, gripWasDown;
    private bool targetRaised;
    private string BallLabel(int i) => $"{i+1}번 {(i == 2 ? "Proposed A1B1" : names[i])}";
    private float feedbackUntil, nextBeep, aSince;
    private string feedback, session;
    private static readonly Color Ink = new Color(.06f,.13f,.20f);
    private bool Selecting => (phase == Phase.Practice || phase == Phase.Play) && !flight;
    public bool canProcess => isActiveAndEnabled;
    public bool Process(IXRSelectInteractor hand, IXRSelectInteractable item) =>
        item == (IXRSelectInteractable)ball.GrabInteractable && hand == (IXRSelectInteractor)controller.Interactor &&
        (ball.IsHeld || (choice >= 0 && Selecting && !outside && controller.IsBallWithinGrabDistance()));

    private void Start()
    {
        ball = GetComponent<ThrowBall>();
        var ab = GetComponent<VelocitySupportPushAlgorithm>();
        ab.SetCondition(VelocitySupportPushAlgorithm.Condition.A1B1);
        algorithms = new MonoBehaviour[] { controller.BaselineAlgorithmBehaviour, physicalStroke, ab };
        balls[2].GrabInteractable.attachTransform = proposedGripAttach;
        foreach (var provider in origin.GetComponentsInChildren<LocomotionProvider>(true)) provider.enabled = false;
        foreach (var near in origin.GetComponentsInChildren<NearFarInteractor>(true))
        {
            near.enableFarCasting = false;
            near.enableNearCasting = true;
        }
        controller.SetManagedGrabDistance(.20f);
        controller.SetExperimentInteractionEnabled(false);
        foreach (var candidate in balls)
        {
            candidate.GrabInteractable.selectFilters.Add(this);
            candidate.GrabInteractable.selectEntered.AddListener(Grab);
            candidate.GrabInteractable.selectExited.AddListener(Release);
            candidate.FirstContact += OnFirstContact;
        }
        field = new GameObject("Target arcade").transform;
        var floor=GameObject.Find("Plane").GetComponent<MeshCollider>();
        floorY=floor.bounds.max.y;
        field.SetPositionAndRotation(new Vector3(stationWorldXZ.x,floorY,stationWorldXZ.y),
            Quaternion.Euler(0,stationWorldYaw,0));
        MakeStationBoundary();
        MakeField();
        MakeBoard();
        warning = field.gameObject.AddComponent<AudioSource>();
        warningTone = AudioClip.Create("Return to station", 6600, 1, 22050, false);
        var wave = new float[6600];
        for (int i=0; i<wave.Length; i++)
            wave[i] = .22f * Mathf.Sin(i * 2*Mathf.PI*620/22050) * Mathf.Sin(Mathf.PI*i/wave.Length);
        warningTone.SetData(wave,0);
        burstTone=AudioClip.Create("Arcade pop",wave.Length,1,22050,false);
        for(int i=0;i<wave.Length;i++)
        {
            float t=i/22050f;
            wave[i]=.5f*Mathf.Exp(-18*t)*Mathf.Sin(2*Mathf.PI*(310*t-420*t*t));
        }
        burstTone.SetData(wave,0);
        Dock();
        Show(Phase.Guide);
    }

    private GameObject Shape(string title, PrimitiveType type, Vector3 at, Vector3 scale, Color color, bool solid)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = title;
        go.transform.SetParent(field,false);
        go.transform.localPosition = at;
        go.transform.localScale = scale;
        go.GetComponent<Collider>().enabled = solid;
        go.GetComponent<Renderer>().sharedMaterial=surface;
        Tint(go.GetComponent<Renderer>(),color);
        return go;
    }

    private static void Tint(Renderer renderer, Color color)
    {
        var block = new MaterialPropertyBlock();
        block.SetColor("_BaseColor",color);
        block.SetColor("_Color",color);
        renderer.SetPropertyBlock(block);
    }

    private void MakeField()
    {
        rack=new GameObject("Ball station").transform;
        rack.SetParent(field,false);
        rack.localPosition=stationOffset;
        Shape("Ball rack", PrimitiveType.Cube,boxOffset,new Vector3(.84f,.12f,.25f),Ink,true).transform.SetParent(rack,false);
        for (int i=0;i<3;i++)
        {
            slots[i] = ballRowOffset + Vector3.right*((i-1)*ballSpacing);
            var renderer=balls[i].GetComponentInChildren<MeshRenderer>();
            renderer.sharedMaterial=surface;
            var properties=new MaterialPropertyBlock();
            properties.SetColor("_BaseColor",colors[i]);
            properties.SetTexture("_BaseMap",numberMaps[i]);
            renderer.SetPropertyBlock(properties);
            var label = WorldCanvas(names[i],boxOffset+new Vector3((i-1)*ballSpacing,0,-.135f),new Vector2(220,58),.00095f);
            label.SetParent(rack,false);
            Label(label,BallLabel(i),25,colors[i]);
        }
        for(int i=0;i<goals.Length;i++)
        {
            Shape("Screen "+(i+1),PrimitiveType.Cube,goals[i]+new Vector3(0,.65f,-.33f),new Vector3(1.55f,1.30f,.12f),Ink,true);
            targets[i] = Shape("Target "+(i+1),PrimitiveType.Capsule,goals[i],Vector3.one,new Color(.17f,.91f,.65f),true);
            SetTargetHeight(i,HiddenHeight);
            targets[i].SetActive(false);
        }
        marker = new GameObject("Arcade burst");
        marker.transform.SetParent(field,false);
        for(int axis=0;axis<3;axis++)
        {
            var ring=new GameObject("Pulse ring").AddComponent<LineRenderer>();
            ring.transform.SetParent(marker.transform,false);
            ring.sharedMaterial=surface;
            Tint(ring,new Color(1f,.68f,.13f));
            ring.useWorldSpace=false;
            ring.loop=true;
            ring.widthMultiplier=.055f;
            ring.positionCount=64;
            for(int j=0;j<ring.positionCount;j++)
            {
                float angle=j*2*Mathf.PI/ring.positionCount;
                float x=Mathf.Cos(angle), y=Mathf.Sin(angle);
                ring.SetPosition(j,axis==0 ? new Vector3(x,0,y) : axis==1 ? new Vector3(x,y,0) : new Vector3(0,x,y));
            }
        }
        marker.SetActive(false);
    }

    private void MakeStationBoundary()
    {
        stationBoundary=new GameObject("Station boundary").AddComponent<LineRenderer>();
        var tr=stationBoundary.transform;
        tr.SetParent(field,false);
        tr.localPosition=Vector3.up*.012f;
        tr.localRotation=Quaternion.Euler(-90f,0,0);
        stationBoundary.alignment=LineAlignment.TransformZ;
        stationBoundary.useWorldSpace=false;
        stationBoundary.loop=true;
        stationBoundary.widthMultiplier=.04f;
        stationBoundary.sharedMaterial=surface;
        stationBoundary.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        stationBoundary.receiveShadows=false;
        Tint(stationBoundary,BoundaryColor);
        stationBoundary.positionCount=96;
        for(int i=0;i<stationBoundary.positionCount;i++)
        {
            float angle=i*2*Mathf.PI/stationBoundary.positionCount;
            stationBoundary.SetPosition(i, new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0)*StationRadius);
        }
    }

    private void SetTargetHeight(int index,float height)
    {
        // The Unity capsule mesh extends one local unit above and below its pivot.
        var target=targets[index].transform;
        target.localScale=new Vector3(.5f,height*.5f,.5f);
        target.localPosition=goals[index]+Vector3.up*(height*.5f);
    }

    private RectTransform WorldCanvas(string title,Vector3 at,Vector2 size,float scale)
    {
        var go = new GameObject(title,typeof(RectTransform),typeof(Canvas));
        var rect = (RectTransform)go.transform;
        rect.SetParent(field,false);
        rect.localPosition=at;
        rect.localScale=Vector3.one*scale;
        rect.sizeDelta=size;
        var canvas=go.GetComponent<Canvas>();
        canvas.renderMode=RenderMode.WorldSpace;
        canvas.worldCamera=head.GetComponent<Camera>();
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit=2f;
        return rect;
    }

    private Text Label(RectTransform parent,string value,int size,Color color)
    {
        var go=new GameObject("Label",typeof(RectTransform),typeof(Text));
        var rect=(RectTransform)go.transform;
        rect.SetParent(parent,false);
        rect.anchorMin=Vector2.zero; rect.anchorMax=Vector2.one;
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        var text=go.GetComponent<Text>();
        text.font=lettering; text.fontSize=size; text.color=color;
        text.alignment=TextAnchor.MiddleCenter; text.raycastTarget=false; text.text=value;
        return text;
    }

    private void MakeBoard()
    {
        board=WorldCanvas("Instructions",new Vector3(0,1.48f,1.75f),new Vector2(1080,610),.00125f);
        board.gameObject.AddComponent<Image>().color=Ink;
        guideMessage=Label(board,"",40,Color.white);
        hudFont=TMPro.TMP_FontAsset.CreateFontAsset(lettering);
        message=MakeHudLabel("Status",44);
        hud=MakeHudLabel("Time and score",58);
        hud.rectTransform.anchorMin=new Vector2(0,1);
        hud.rectTransform.offsetMin=new Vector2(16,-80);
        hud.rectTransform.offsetMax=new Vector2(-16,0);
        var go=new GameObject("Right controller diagram",typeof(RectTransform),typeof(RawImage));
        picture=go.GetComponent<RawImage>(); picture.texture=guide; picture.raycastTarget=false;
        var rect=picture.rectTransform; rect.SetParent(board,false);
        rect.anchorMin=rect.anchorMax=new Vector2(.5f,1); rect.pivot=new Vector2(.5f,1);
        rect.sizeDelta=new Vector2(1080,390);
    }

    private TMPro.TextMeshProUGUI MakeHudLabel(string title,float size)
    {
        var label=new GameObject(title,typeof(RectTransform)).AddComponent<TMPro.TextMeshProUGUI>();
        var rect=label.rectTransform;
        rect.SetParent(board,false);
        rect.anchorMin=Vector2.zero;
        rect.anchorMax=Vector2.one;
        rect.offsetMin=new Vector2(16,0);
        rect.offsetMax=new Vector2(-16,0);
        label.font=hudFont;
        label.fontSize=size;
        label.fontStyle=TMPro.FontStyles.Bold;
        label.alignment=TMPro.TextAlignmentOptions.Center;
        label.color=Color.white;
        label.raycastTarget=false;
        label.text="";
        return label;
    }

    private void Show(Phase next)
    {
        phase=next;
        bool diagram=next==Phase.Guide;
        picture.gameObject.SetActive(diagram);
        board.sizeDelta=new Vector2(1080,diagram ? 610 : 245);
        PositionBoard(diagram);
        guideMessage.gameObject.SetActive(diagram);
        message.gameObject.SetActive(!diagram);
        guideMessage.rectTransform.offsetMax=new Vector2(0,-390);
        bool showClock=next==Phase.Play || (next==Phase.Feedback && session!=null);
        hud.gameObject.SetActive(showClock);
        message.rectTransform.offsetMax=new Vector2(-16,showClock ? -80 : 0);
        controller.SetExperimentInteractionEnabled(Selecting && !outside);
        if(next!=Phase.Feedback)
        {
            foreach(var target in targets) target.SetActive(false);
            targetRaised=false;
            if(next==Phase.Play || next==Phase.Practice)
            {
                int pick=UnityEngine.Random.Range(0,targets.Length-(activeTarget>=0 ? 1 : 0));
                if(activeTarget>=0 && pick>=activeTarget) pick++;
                activeTarget=pick;
                SetTargetHeight(pick,HiddenHeight);
                revealAt=Time.time+UnityEngine.Random.Range(.45f,1.05f);
            }
        }
        RefreshText();
    }

    private void PositionBoard(bool diagram)
    {
        board.localPosition=diagram ? new Vector3(0,1.62f,1.50f) : new Vector3(0,2.02f,1.65f);
    }

    private void RefreshText()
    {
        RefreshClock();
        if(outside && phase!=Phase.Results)
        {
            if(phase==Phase.Guide) guideMessage.text="바닥의 원 안으로 돌아오세요";
            else message.text="바닥의 원 안으로 돌아오세요";
            return;
        }
        switch(phase)
        {
            case Phase.Guide: guideMessage.text="3분 점수전  ·  공이 터진 위치가 표적에 가까울수록 높은 점수\n오른손 Grip  연습    ·    A  바로 시작"; break;
            case Phase.Practice: message.text=flight ? "연습 공이 날아가는 중" : ball.IsHeld ? BallLabel(choice)+"   ·   Grip을 놓아 연습 공을 던지세요" : "Grip을 풀고 상자 위 공에 손을 대세요\nGrip을 다시 눌러 잡으세요"; break;
            case Phase.Ready: message.text="연습 완료   ·   A를 눌러 시작"; break;
            case Phase.Play:
                string action = !targetRaised ? "초록 표적이 올라오면 던지세요" :
                    ball.IsHeld ? "A  빨간색 표시    ·    Grip 놓기  던지기" : "상자에서 공을 잡아 초록 표적에 던지세요";
                message.text = flight ? "공이 날아가는 중" : ball.IsHeld ? BallLabel(choice)+"\n"+action : action+"\nA 길게 눌러 다시 시작";
                break;
            case Phase.Feedback: message.text=session==null ? "연습\n"+feedback : feedback; break;
            case Phase.Confirm: message.text="이번 판을 끝내고 다시 시작할까요?\nA  다시 시작     Grip  계속하기"; break;
            case Phase.Results: message.text=$"시간 종료    ·    최종 {score}점\nA를 눌러 다시 시작"; break;
        }
    }

    private void RefreshClock()
    {
        if(hud.gameObject.activeSelf)
            hud.text=$"<mspace=0.65em>{secondsLeft/60}:{secondsLeft%60:00}</mspace>    ·    {score}점";
    }

    private void Update()
    {
        if(!field) return;
        if(session!=null)
        {
            int remaining=Mathf.Max(0,Mathf.CeilToInt(roundEnds-Time.unscaledTime));
            if(remaining!=secondsLeft) { secondsLeft=remaining; RefreshClock(); }
            if(remaining==0)
            {
                Show(Phase.Results);
                Save("complete");
                session=null;
                Dock();
                return;
            }
        }
        var delta=head.position-field.position; delta.y=0;
        bool away=delta.sqrMagnitude>StationRadius*StationRadius;
        if(away && Time.unscaledTime>=nextBeep) { warning.PlayOneShot(warningTone); nextBeep=Time.unscaledTime+1.4f; }
        if(away && (flight || ball.IsHeld)) leftArea=true;
        if(away!=outside)
        {
            outside=away;
            Tint(stationBoundary,away ? new Color(1f,.35f,.08f) : BoundaryColor);
            controller.SetExperimentInteractionEnabled(ball.IsHeld || (Selecting && !away));
            RefreshText();
        }
        var device=InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        device.TryGetFeatureValue(CommonUsages.primaryButton,out bool a);
        device.TryGetFeatureValue(CommonUsages.gripButton,out bool grip);
        bool press=a&&!aWasDown, squeeze=grip&&!gripWasDown;
        if(press) aSince=Time.unscaledTime;
        aWasDown=a; gripWasDown=grip;
        if(!outside)
        {
            if(phase==Phase.Guide && (press || squeeze)) {
                if(press) StartRound(); else Show(Phase.Practice);
            }
            else if((phase==Phase.Ready || phase==Phase.Results) && press) StartRound();
            else if(phase==Phase.Confirm && (press || squeeze)) { if(press) StartRound(); else Show(Phase.Play); }
            else if(Selecting && ball.IsHeld && press && choice>=0)
            {
                aSince=float.PositiveInfinity;
                if(!colorSelected)
                {
                    TintBall(ball,Color.red);
                    colorSelected=true;
                    StartReleasedBallTimer();
                }
            }
            else if(phase==Phase.Play && a && !flight && !ball.IsHeld && Time.unscaledTime-aSince>=1.2f) Show(Phase.Confirm);
        }
        if(Selecting && !ball.IsHeld) ChooseNearest();
        if(flight && ball.transform.position.y<floorY-1) Finish(false);
        if(marker.activeSelf)
        {
            float elapsed=Time.unscaledTime-burstStartedAt;
            marker.transform.localScale=Vector3.one*(BurstRadius*Mathf.SmoothStep(.04f,1,elapsed/.38f));
            if(elapsed>=1.2f) marker.SetActive(false);
        }
        if(phase==Phase.Feedback && Time.unscaledTime>=feedbackUntil)
        {
            Dock();
            Show(session==null ? Phase.Ready : Phase.Play);
        }
        if((phase==Phase.Play || phase==Phase.Practice) && Time.time>=revealAt)
        {
            int i=activeTarget;
            if(!targets[i].activeSelf) targets[i].SetActive(true);
            var tr=targets[i].transform;
            float height=Mathf.MoveTowards(tr.localScale.y*2,StandingHeight,Time.deltaTime*1.8f);
            SetTargetHeight(i,height);
            bool raised=height==StandingHeight;
            if(raised!=targetRaised) { targetRaised=raised; RefreshText(); }
        }
    }

    private void Dock()
    {
        flight=false;
        if(colorSelected && choice>=0) TintBall(ball,colors[choice]);
        colorSelected=false;
        if(spentBall) { spentBall.enabled=true; spentBall=null; }
        choice=-1;
        controller.ResetManagedThrow();
        for(int i=0;i<balls.Length;i++)
        {
            var candidate=balls[i];
            candidate.GetComponent<ArcadeTimer>().enabled=false;
            candidate.LockUntilGrabbed();
            Vector3 position=rack.TransformPoint(slots[i]);
            candidate.transform.SetPositionAndRotation(position,field.rotation);
            candidate.Rigidbody.position=position;
            candidate.Rigidbody.rotation=field.rotation;
        }
    }

    private static void TintBall(ThrowBall item,Color color)
    {
        var renderer=item.GetComponentInChildren<MeshRenderer>();
        var properties=new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        properties.SetColor("_BaseColor",color);
        renderer.SetPropertyBlock(properties);
    }

    private void ChooseNearest()
    {
        int nearest=-1;
        float best=float.PositiveInfinity;
        for(int i=0;i<balls.Length;i++)
        {
            if(!controller.Interactor.IsHovering(balls[i].GrabInteractable)) continue;
            float distance=(balls[i].transform.position-controller.Interactor.transform.position).sqrMagnitude;
            if(distance<best) { best=distance; nearest=i; }
        }
        if(nearest==choice) return;
        choice=nearest;
        if(choice<0) return;
        ball=balls[choice];
        controller.SetAvailableBall(ball);
        controller.SetScenarioAlgorithm(algorithms[choice]);
    }

    private void StartRound()
    {
        if(session!=null) Save("interrupted");
        session=Guid.NewGuid().ToString("N");
        lastContactPosition=null;
        marker.SetActive(false);
        count=score=0;
        secondsLeft=RoundSeconds;
        roundEnds=Time.unscaledTime+RoundSeconds;
        targetRaised=false;
        aSince=float.PositiveInfinity;
        Dock(); Show(Phase.Play); Save("start");
    }

    private void Grab(SelectEnterEventArgs args) { leftArea=outside; lastContactPosition=null; RefreshText(); }
    private void Release(SelectExitEventArgs args)
    {
        if(!Selecting || args.isCanceled || choice<0 || ball.IsManagedCancellationPending) return;
        flight=true;
        ball.GetComponent<ArcadeTimer>().enabled=true;
        rollingCollider=ball.GetComponentInChildren<Collider>();
        controller.SetExperimentInteractionEnabled(false);
        RefreshText();
    }

    private void OnFirstContact(ThrowBall source,Collision collision)
    {
        if(source==ball && flight && !lastContactPosition.HasValue && collision.contactCount>0)
            lastContactPosition=field.InverseTransformPoint(collision.GetContact(0).point);
    }

    private void FixedUpdate()
    {
        if(!flight || !rollingCollider || !lastContactPosition.HasValue) return;
        var body=ball.Rigidbody;
        if(body.isKinematic || body.IsSleeping() || rollingCollider.bounds.min.y>floorY+.015f ||
            Mathf.Abs(body.linearVelocity.y)>.3f) return;
        float dt=Time.fixedDeltaTime;
        Vector3 vertical=Vector3.up*body.linearVelocity.y;
        Vector3 horizontal=Vector3.MoveTowards(body.linearVelocity-vertical,Vector3.zero,1.6f*dt);
        body.linearVelocity=horizontal+vertical;
        body.angularVelocity*=Mathf.Exp(-2.2f*dt);
    }

    private void Finish(bool burst)
    {
        if((phase!=Phase.Practice && phase!=Phase.Play) || (!flight && !colorSelected)) return;
        flight=false;
        if(session!=null && Time.unscaledTime>=roundEnds)
        {
            ball.GetComponent<ArcadeTimer>().enabled=false;
            return;
        }
        // Block release and duplicate burst callbacks before changing the grab state.
        phase=Phase.Feedback;
        ball.GetComponent<ArcadeTimer>().enabled=false;
        int target=activeTarget;
        Vector3 world=ball.Rigidbody.position;
        Vector3 point=field.InverseTransformPoint(world);
        float error=burst ? Vector2.Distance(new Vector2(point.x,point.z),new Vector2(goals[target].x,goals[target].z)) : -1;
        float distance=-1;
        int points=0;
        if(burst && targets[target].activeSelf)
        {
            var capsule=targets[target].GetComponent<CapsuleCollider>();
            distance=Vector3.Distance(world,capsule.ClosestPoint(world));
            points=Mathf.CeilToInt(100*Mathf.Clamp01(1-distance/BurstRadius));
        }
        if(session!=null)
        {
            score+=points;
            count++;
            Save(burst ? "burst" : "outOfBounds",lastContactPosition.GetValueOrDefault(),error,points>0,"",points,distance);
        }
        if(burst)
        {
            marker.transform.localPosition=point;
            marker.transform.localScale=Vector3.one*.05f;
            burstStartedAt=Time.unscaledTime;
            marker.SetActive(true);
            warning.PlayOneShot(burstTone);
            var grab=ball.GrabInteractable;
            var hand=(IXRSelectInteractor)controller.Interactor;
            if(hand.IsSelecting(grab)) grab.interactionManager.SelectCancel(hand,grab);
            ball.LockUntilGrabbed();
            spentBall=ball.GetComponentInChildren<MeshRenderer>();
            spentBall.enabled=false;
        }
        feedback=distance>=0 ? $"표적까지 {distance:F1} m    +{points}점" :
            burst ? "표적 등장 전    +0점" : "장외    +0점";
        feedbackUntil=Time.unscaledTime+1.2f;
        Show(Phase.Feedback);
    }

    public void StartReleasedBallTimer()
    {
        var timer=ball.GetComponent<ArcadeTimer>();
        timer.enabled=true;
        timer.StartTimer();
    }

    public void PlayBurstAtCurrentPosition()
    {
        if(isActiveAndEnabled) Finish(true);
    }

    // Preserve existing serialized UnityEvent bindings.
    public void PlayBurstAtLastContact() => PlayBurstAtCurrentPosition();

    [Serializable] private class Entry
    {
        public string status, algorithm, surface;
        public int trial, score, points;
        public float burstDistance;
        public Vector3 target, firstContact;
        public float horizontalError;
        public bool hit, outsideStation;
    }
    private void Save(string status,Vector3 point=default,float error=-1,bool hit=false,string surface="",int points=0,float distance=-1)
    {
        string folder=Path.Combine(Application.persistentDataPath,"ThrowTelemetry","Arcade");
        var e=new Entry {status=status, trial=count, score=score, points=points,burstDistance=distance,
            algorithm=choice>=0 ? names[choice] : "", target=goals[activeTarget],
            firstContact=point,horizontalError=error,hit=hit,outsideStation=leftArea,surface=surface};
        try
        {
            Directory.CreateDirectory(folder);
            File.AppendAllText(Path.Combine(folder,session+".jsonl"),JsonUtility.ToJson(e)+Environment.NewLine);
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
        {
            Debug.LogError("Target Arcade session could not be saved: "+ex.Message,this);
        }
    }

    private void OnDestroy()
    {
        foreach(var candidate in balls)
        {
            if(!candidate) continue;
            candidate.FirstContact -= OnFirstContact;
            candidate.GrabInteractable.selectFilters.Remove(this);
            candidate.GrabInteractable.selectEntered.RemoveListener(Grab);
            candidate.GrabInteractable.selectExited.RemoveListener(Release);
        }
        if(session!=null) Save("interrupted");
        if(warningTone) Destroy(warningTone);
        if(burstTone) Destroy(burstTone);
        if(field) Destroy(field.gameObject);
        if(hudFont) Destroy(hudFont);
    }
}
