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
}
