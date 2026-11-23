using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

// Evaluation-only experiments. Recorded launch values are optional controls;
// no landing result enters state construction. This does not install a Live B rule.
public sealed class HistoryCandidateSelection
{
    public bool Interval;
    public bool UseReleasePosition=true, LockSpeed, LockElevation, LockHeading;
    public double Start = -0.14, End = -0.04, Point = 0;
    public readonly float[] Weights = { 1f, 1f, 1f, 1f };
    public HistoryCandidateSelection Copy()
    {
        var copy = new HistoryCandidateSelection { Interval=Interval, UseReleasePosition=UseReleasePosition,
            LockSpeed=LockSpeed,LockElevation=LockElevation,LockHeading=LockHeading,
            Start=Start,End=End,Point=Point };
        Array.Copy(Weights,copy.Weights,Weights.Length);
        return copy;
    }
    public static ThrowState Build(ThrowSample[] samples, double release, HistoryCandidateSelection selection)
    {
        if(samples.Length<2) throw new InvalidOperationException("Controller History 부족");
        int At(double t)
        {
            if(t<samples[0].time-1e-8 || t>release+1e-8) throw new InvalidOperationException("선택 구간의 History 없음");
            int i=Array.FindLastIndex(samples,s=>s.time<=t+1e-9);
            if(i<0) throw new InvalidOperationException("과거 샘플 없음");
            return i;
        }
        int end=At(release+(selection.Interval?selection.End:selection.Point));
        int pose=end;
        Vector3 velocity;
        if(!selection.Interval) velocity=samples[end].calculatedVelocity;
        else
        {
            int start=At(release+selection.Start);
            if(end<=start) throw new InvalidOperationException("구간 표본 부족");
            double a=samples[start].time,b=samples[end].time,total=0;
            Vector3 sum=Vector3.zero;
            for(int i=start+1;i<=end;i++)
            {
                double dt=samples[i].time-samples[i-1].time;
                if(dt<=0) throw new InvalidOperationException("Controller 시간 오류");
                float u=(float)(((samples[i].time+samples[i-1].time)*0.5-a)/(b-a));
                float p=Mathf.Clamp01(u)*3; int k=Mathf.Min(2,Mathf.FloorToInt(p));
                float weight=Mathf.Lerp(selection.Weights[k],selection.Weights[k+1],p-k);
                double w=weight*dt;
                sum+=(samples[i].worldPosition-samples[i-1].worldPosition)/(float)dt*(float)w;
                total+=w;
            }
            if(total<=1e-12) throw new InvalidOperationException("가중치 합이 0");
            velocity=sum/(float)total;
        }
        // Same identity attach as ControllerReplayAdapter; spin is not estimated.
        return new ThrowState(samples[pose].worldPosition,samples[pose].worldRotation,velocity,Vector3.zero);
    }
    // At the recorded release, the untouched experiment is the recorded Ball state.
    // Negative offsets explicitly replace selected components from Controller history.
    public static ThrowState BuildExperiment(ThrowSample[] samples, BallTrajectorySample release, HistoryCandidateSelection selection)
    {
        if(!selection.Interval && Math.Abs(selection.Point)<1e-9)
            return new ThrowState(release.position,release.rotation,release.velocity,release.angularVelocity);
        var candidate=Build(samples,release.time,selection);
        candidate=selection.ApplyControls(candidate,release.position,release.velocity);
        candidate.angularVelocity=release.angularVelocity;
        if(selection.UseReleasePosition) candidate.rotation=release.rotation;
        return candidate;
    }
    // Locks are per Attempt and use its recorded Baseline release velocity.
    public ThrowState ApplyControls(ThrowState candidate, Vector3 releasePosition, Vector3 releaseVelocity)
    {
        if(UseReleasePosition) candidate.position=releasePosition;
        if(!LockSpeed && !LockElevation && !LockHeading) return candidate;
        float Speed(Vector3 v)=>v.magnitude;
        float Elevation(Vector3 v)=>Mathf.Atan2(v.y,new Vector2(v.x,v.z).magnitude);
        float Heading(Vector3 v)=>Mathf.Atan2(v.x,v.z);
        float speed=Speed(LockSpeed?releaseVelocity:candidate.velocity);
        float elevation=Elevation(LockElevation?releaseVelocity:candidate.velocity);
        float heading=Heading(LockHeading?releaseVelocity:candidate.velocity);
        float horizontal=speed*Mathf.Cos(elevation);
        candidate.velocity=new Vector3(horizontal*Mathf.Sin(heading),speed*Mathf.Sin(elevation),horizontal*Mathf.Cos(heading));
        return candidate;
    }

}

public sealed class HistoryCandidateResult
{
    public ThrowState State;
    public BallTrajectoryData Trajectory;
    public string Issue;
    public float? Error;
}

// Private clone of Evaluation physics. Recorder components never record, and
// stepping this scene cannot advance the Live/Evaluation source Rigidbodies.
public sealed class HistoryCandidateSimulation : IDisposable
{
    private Scene scene;
    private PhysicsScene physics;
    private ThrowBall ball;
    private CandidateFloorContact contact;
    private Collider floor;
    private readonly List<Rigidbody> bodies=new();
    private readonly List<Pose> poses=new();
    private readonly float step;
    private readonly float duration;
    public HistoryCandidateSimulation(ThrowEvaluationManager source)
    {
        step=Time.fixedDeltaTime;
        duration=source.maxFlightSeconds;
        if(!float.IsFinite(step) || step<=0 || !float.IsFinite(duration) || duration<=0)
            throw new InvalidOperationException("물리 timestep / 최대 비행 시간이 유효하지 않습니다.");
        scene=SceneManager.CreateScene("History Candidate "+Guid.NewGuid().ToString("N"),new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        physics=scene.GetPhysicsScene();
        foreach(var original in source.physicsEnvironment)
        {
            var clone=UnityEngine.Object.Instantiate(original);
            SceneManager.MoveGameObjectToScene(clone,scene);
            foreach(var r in clone.GetComponentsInChildren<Renderer>()) r.enabled=false;
            foreach(var script in clone.GetComponentsInChildren<MonoBehaviour>()) script.enabled=false;
            foreach(var rb in clone.GetComponentsInChildren<Rigidbody>()) { bodies.Add(rb); poses.Add(new Pose(rb.position,rb.rotation)); }
            foreach(var collider in clone.GetComponentsInChildren<Collider>())
                if(collider.enabled && !collider.isTrigger && collider.gameObject.layer==LayerMask.NameToLayer("Floor")) floor=collider;
        }
        var ballObject=UnityEngine.Object.Instantiate(source.ball.gameObject);
        SceneManager.MoveGameObjectToScene(ballObject,scene);
        foreach(var script in ballObject.GetComponentsInChildren<MonoBehaviour>()) script.enabled=false;
        foreach(var renderer in ballObject.GetComponentsInChildren<Renderer>()) renderer.enabled=false;
        ball=ballObject.GetComponent<ThrowBall>();
        contact=ballObject.AddComponent<CandidateFloorContact>();
    }
    public HistoryCandidateResult Simulate(ThrowState state,double release,Vector3? target)
    {
        var result=new HistoryCandidateResult { State=state };
        for(int i=0;i<bodies.Count;i++)
        {
            bodies[i].position=poses[i].position; bodies[i].rotation=poses[i].rotation;
            if(!bodies[i].isKinematic)
            {
                bodies[i].linearVelocity=Vector3.zero;
                bodies[i].angularVelocity=Vector3.zero;
                bodies[i].WakeUp();
            }
        }
        contact.Hit=false;
        ball.ExecuteReplayThrow(ThrowDecision.Override(state));
        Physics.SyncTransforms();
        var samples=new List<BallTrajectorySample>();
        BallTrajectorySample Sample(double t,bool first=false) => new BallTrajectorySample {
            time=t,fixedTime=t-release,sampleInterval=first?0:step,
            position=ball.Rigidbody.position,rotation=ball.Rigidbody.rotation,
            velocity=ball.Rigidbody.linearVelocity,angularVelocity=ball.Rigidbody.angularVelocity,
            releaseEvent=first,impactEvent=contact.Hit,impactPosition=contact.Point };
        samples.Add(Sample(release,true));
        for(int i=1;i<=Mathf.CeilToInt(duration/step);i++)
        {
            physics.Simulate(step);
            samples.Add(Sample(release+i*step));
            if(contact.Hit) break;
        }
        var data=new BallTrajectoryData(null,samples);
        if(floor!=null) data=EvaluationFloorImpact.Complete(data,ball.GetComponentInChildren<SphereCollider>(),ball.transform,floor);
        result.Trajectory=data;
        var impact=data.Segments.FirstOrDefault()?.Impact;
        if(impact.HasValue && target.HasValue)
        {
            Vector3 d=impact.Value.impactPosition-target.Value;
            result.Error=new Vector2(d.x,d.z).magnitude;
        }
        if(!impact.HasValue) result.Issue="Impact 없음";
        return result;
    }
    public void Dispose()
    {
        if(scene.IsValid()) SceneManager.UnloadSceneAsync(scene);
    }
}
