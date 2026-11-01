using System;
using System.Linq;
using UnityEngine;

public static class PrecisionEvaluationChecks
{
    private static void Require(bool condition,string message) { if(!condition) throw new Exception("[Precision Checks] "+message); }
    private static BallTrajectoryData Flight(Vector3 contact,bool impact=true)
        => new BallTrajectoryData(null,new[] {
            new BallTrajectorySample { time=100,releaseEvent=true,position=new Vector3(0,1,0),rotation=Quaternion.identity },
            new BallTrajectorySample { time=101,impactEvent=impact,position=new Vector3(0,0.075f,0),impactPosition=contact,rotation=Quaternion.identity } });
    public static void Validate()
    {
        var entries=Enumerable.Range(0,3).Select(i=>new EvaluationGroupAttempt { Folder="f"+i,Label="A"+i,ReferenceHash="hash",
            Baseline=Flight(new Vector3(i*2-2,0,0)),Proposed=Flight(new Vector3(i*2+98,45,70)) }).ToArray();
        var result=GroupPrecisionEvaluation.Calculate(entries,"hash",true);
        Require(Math.Abs(result.Baseline.RmsRadius.Value-Math.Sqrt(8.0/3))<1e-10,"Population radial RMS formula");
        Require(result.Proposed.RmsRadius==result.Baseline.RmsRadius && result.Comparable,"XZ translation / Y invariance");
        Require(result.Baseline.MeanX==0 && result.Proposed.MeanX==100,"Own centroid");
        foreach(var e in entries) e.Proposed=Flight(Vector3.zero);
        Require(GroupPrecisionEvaluation.Calculate(entries,"hash",true).Proposed.RmsRadius==0,"Identical impacts must yield zero");
        entries[2].Proposed=Flight(Vector3.zero,false);
        result=GroupPrecisionEvaluation.Calculate(entries,"hash",true);
        Require(result.Baseline.Count==3 && result.Proposed.Count==2 && !result.Comparable,"Incomplete exclusions / no unfair winner");
        entries[1].ReferenceHash="wrong";
        result=GroupPrecisionEvaluation.Calculate(entries,"hash",true);
        Require(result.Baseline.Count==2 && result.Proposed.Count==1 && result.Proposed.RmsRadius==null,"Reference mismatch / minimum N");
        Require(GroupPrecisionEvaluation.Calculate(entries,"hash",false).Baseline.RmsRadius==null,"Missing verified Reference");
        Require(GroupPrecisionEvaluation.Calculate(Array.Empty<EvaluationGroupAttempt>(),"hash",true).Baseline.RmsRadius==null,"Empty group");
        entries[0].Baseline=Flight(new Vector3(float.NaN,0,0));
        Require(GroupPrecisionEvaluation.Calculate(entries,"hash",true).Baseline.RmsRadius==null,"Malformed coordinate accepted");
        ValidateMeans();
    }

    private static void ValidateMeans()
    {
        BallTrajectoryData Offset(float x,double duration,bool impact=true) => new BallTrajectoryData(null,new[] {
            new BallTrajectorySample { time=0,releaseEvent=true,position=new Vector3(x,0,0),rotation=Quaternion.identity },
            new BallTrajectorySample { time=duration,impactEvent=impact,position=new Vector3(x,0,0),impactPosition=new Vector3(x,0,0),rotation=Quaternion.identity } });
        var reference=Offset(0,1);
        var entries=new[] {
            new EvaluationGroupAttempt { Folder="a",Label="A",ReferenceHash="hash",Baseline=Offset(1,0.2),Proposed=Offset(2,0.2) },
            new EvaluationGroupAttempt { Folder="b",Label="B",ReferenceHash="hash",Baseline=Offset(3,1),Proposed=Offset(4,1) } };
        var result=TrajectoryEvaluation.EvaluateGroup(entries,reference,"hash");
        Require(result.IsGroupMean && result.Baseline.Rmse==2 && result.Proposed.Rmse==3,"Mean of per-Attempt RMSE (not pooled/weighted RMS)");
        Require(result.Baseline.ImpactError==2 && result.Proposed.ImpactError==3 && result.Baseline.RmseCount==2,"Mean Impact formula/count");
        Require(result.RmseMeansComparable && result.ImpactMeansComparable,"Paired means not comparable");
        entries[1].Proposed=Offset(4,1,false);
        result=TrajectoryEvaluation.EvaluateGroup(entries,reference,"hash");
        Require(result.Baseline.Rmse==2 && result.Proposed.Rmse==2 && result.Proposed.RmseCount==1
            && !result.RmseMeansComparable && !result.ImpactMeansComparable,"Incomplete mean must exclude N/A, not replace with zero");
        entries[0].ReferenceHash="wrong";
        result=TrajectoryEvaluation.EvaluateGroup(entries,reference,"hash");
        Require(result.Baseline.Rmse==3 && result.Proposed.Rmse==null,"Group mean Reference mismatch exclusion");
        Require(TrajectoryEvaluation.EvaluateGroup(entries,null,null).Baseline.Rmse==null,"Missing Reference left stale mean");
        Require(TrajectoryEvaluation.EvaluateGroup(Array.Empty<EvaluationGroupAttempt>(),reference,"hash").Baseline.Rmse==null,"Empty group mean");
    }

    public static void ValidateFloorCompletion()
    {
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);
        var root=new GameObject("Estimated impact test ball");
        var ball=new GameObject("Offset sphere"); ball.transform.SetParent(root.transform);
        ball.transform.localPosition=new Vector3(0,0.25f,0);
        var sphere=ball.AddComponent<SphereCollider>(); sphere.radius=0.5f;
        try
        {
            Physics.SyncTransforms();
            var raw=new BallTrajectoryData("unchanged.csv",new[]{
                new BallTrajectorySample { time=0,fixedTime=0,releaseEvent=true,rotation=Quaternion.identity,position=new Vector3(0,1,0) },
                new BallTrajectorySample { time=0.02,fixedTime=0.02,rotation=Quaternion.identity,position=new Vector3(2,-1,0) },
                new BallTrajectorySample { time=0.04,fixedTime=0.04,rotation=Quaternion.identity,position=new Vector3(4,-3,0) } });
            var mesh=floor.GetComponent<MeshCollider>();
            var completed=EvaluationFloorImpact.Complete(raw,sphere,root.transform,mesh);
            var impact=completed.Segments.Single().Impact;
            Require(impact.HasValue && Math.Abs(impact.Value.time-0.0075)<1e-8,"Sphere offset/radius contact time");
            Require(Vector3.Distance(impact.Value.impactPosition,new Vector3(0.75f,0,0))<1e-5,"Surface contact, not center-plane crossing");
            Require(raw.Samples.Count==3 && !raw.Samples.Any(s=>s.impactEvent) && completed.Samples.Count==2,"Raw data mutated or tail retained");
            Require(completed.EstimatedImpactDetails!=null && completed.SourcePath==raw.SourcePath,"Lost provenance");
            var preHeld=new BallTrajectoryData(null,new[]{new BallTrajectorySample {
                time=0,isHeld=true,rotation=Quaternion.identity,position=Vector3.one }}.Concat(raw.Samples));
            Require(EvaluationFloorImpact.Complete(preHeld,sphere,root.transform,mesh).Samples[0].isHeld,
                "Pre-release held samples must be preserved and allow outcome completion");
            Require(EvaluationFloorImpact.Complete(preHeld,sphere,root.transform,mesh).EstimatedImpactDetails!=null,
                "Pre-release held recording prevented completion");
            Require(ReferenceEquals(completed,EvaluationFloorImpact.Complete(completed,sphere,root.transform,mesh)),"Real/processed impact changed");
            var rows=raw.Samples.ToArray(); rows[0].isHeld=true;
            var held=new BallTrajectoryData(null,rows);
            Require(ReferenceEquals(held,EvaluationFloorImpact.Complete(held,sphere,root.transform,mesh)),"Held input was reconstructed");
            rows=raw.Samples.ToArray(); rows[1].isHeld=true;
            var regrab=new BallTrajectoryData(null,rows);
            Require(ReferenceEquals(regrab,EvaluationFloorImpact.Complete(regrab,sphere,root.transform,mesh)),"Regrab was reconstructed");
            floor.transform.position=new Vector3(100,0,0); Physics.SyncTransforms();
            Require(ReferenceEquals(raw,EvaluationFloorImpact.Complete(raw,sphere,root.transform,mesh)),"Out-of-bounds crossing accepted");
            floor.transform.position=Vector3.zero; floor.transform.rotation=Quaternion.Euler(20,15,0);
            Physics.SyncTransforms();
            Vector3 n=floor.transform.up,offset=ball.transform.position-root.transform.position;
            rows=raw.Samples.Take(2).ToArray(); rows[0].position=n*1.5f-offset; rows[1].position=-n*0.5f-offset;
            var rotated=EvaluationFloorImpact.Complete(new BallTrajectoryData(null,rows),sphere,root.transform,mesh);
            Require(rotated.Segments[0].Impact.HasValue && rotated.Segments[0].Impact.Value.impactPosition.magnitude<1e-5,
                "Rotated floor world coordinates wrong");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(floor); }
    }
}
