using System;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class TrajectoryEvaluationChecks
{
    private static void Require(bool ok, string reason) { if (!ok) throw new Exception("[Evaluation Checks] " + reason); }
    private static void Near(double? value, double expected, string name) => Require(value.HasValue && Math.Abs(value.Value-expected)<1e-5, name);
    private static BallTrajectoryData Synthetic(double origin, double step, int count, Vector3 offset, bool impact=true)
    {
        return new BallTrajectoryData(null, Enumerable.Range(0,count).Select(i => new BallTrajectorySample {
            time=origin+i*step, position=new Vector3((float)(i*step), 1, (float)(2*i*step))+offset,
            rotation=Quaternion.identity, releaseEvent=i==0, impactEvent=impact && i==count-1,
            impactPosition=new Vector3(1,0,2)+offset }));
    }
    public static void Run()
    {
        GameObject owner=null;
        try
        {
            var r=Synthetic(100,0.02,51,Vector3.zero);
            var same=TrajectoryEvaluation.Evaluate(r,r,r,true);
            Near(same.Baseline.Rmse,0,"Identical RMSE"); Near(same.Proposed.ImpactError,0,"Identical impact");
            var b=Synthetic(500,0.01,101,new Vector3(3,4,0));
            var p=Synthetic(900,0.025,41,Vector3.zero);
            var scores=TrajectoryEvaluation.Evaluate(r,b,p,true);
            Near(scores.Baseline.Rmse,5,"Known 3D offset / mixed intervals / separate clocks");
            Near(scores.Baseline.ImpactError,3,"Impact XZ ignores Y"); Near(scores.Proposed.Rmse,0,"Linear interpolation");
            Require(scores.SampleCount==51,"Uniform sample count"); Near(scores.GridEnd,1,"Grid endpoint");
            var shortFlight=Synthetic(10,0.021,20,Vector3.zero);
            var clipped=TrajectoryEvaluation.Evaluate(r,b,shortFlight,true);
            Near(clipped.CommonEnd,0.399,"Common window"); Near(clipped.GridEnd,0.38,"Uniform tail exclusion");
            Require(clipped.SampleCount==20 && clipped.Window.Contains("축소"),"Clipping report");
            var incomplete=Synthetic(8,0.02,100,Vector3.zero,false);
            var partial=TrajectoryEvaluation.Evaluate(r,b,incomplete,true);
            Near(partial.Baseline.Rmse,5,"Individual baseline"); Require(partial.Proposed.Rmse==null && partial.Proposed.ImpactError==null && partial.Proposed.FlightSeconds==null,"Incomplete N/A");
            Require(TrajectoryEvaluation.Evaluate(r,b,p,false).Baseline.Rmse==null,"Unverified data gate");
            Require(TrajectoryEvaluation.Evaluate(null,b,p,true).Baseline.Rmse==null,"Missing Reference");
            Require(TrajectoryEvaluation.Evaluate(r,null,p,true).Proposed.Rmse==null,"Missing Baseline");
            Require(TrajectoryEvaluation.Evaluate(r,b,null,true).Proposed.Rmse==null,"Missing Proposed");
            var tiny=Synthetic(0,0.01,2,Vector3.zero);
            Require(TrajectoryEvaluation.Evaluate(r,b,tiny,true).Baseline.Rmse==null,"Tiny common window");
            var invalid=p.Samples.ToArray(); invalid[0].releaseEvent=false;
            Require(TrajectoryEvaluation.Evaluate(r,b,new BallTrajectoryData(null,invalid),true).Proposed.ImpactError==null,"Invalid release accepted");
            invalid=p.Samples.ToArray(); invalid[3].impactEvent=true;
            Require(TrajectoryEvaluation.Evaluate(r,b,new BallTrajectoryData(null,invalid),true).Proposed.Rmse==null,"Orphan impact accepted");
            invalid=p.Samples.ToArray(); invalid[3].position=new Vector3(float.NaN,0,0);
            Require(TrajectoryEvaluation.Evaluate(r,b,new BallTrajectoryData(null,invalid),true).Proposed.Rmse==null,"NaN accepted");

            string[] args=Environment.GetCommandLineArgs(); int refIndex=Array.IndexOf(args,"-referenceCsv");
            Require(refIndex>=0,"Supply -referenceCsv"); string referencePath=args[refIndex+1];
            string root=Application.persistentDataPath;
            var files=Directory.GetFiles(Path.Combine(root,"ThrowTelemetry"),"*",SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Path.Combine(root,"ProposedTelemetry"))).Append(referencePath).ToDictionary(f=>f,Hash);
            owner=new GameObject("Evaluation checks"); var loader=owner.AddComponent<BallCsvLoader>();
            var reference=loader.LoadReference(referencePath,out string hash);
            var report=new StringBuilder("# Actual Reference quantitative results\n\nRMSE uses release-relative time, Δt=0.020s; N=floor(common end/Δt)+1, t=0 included. Minimum 3 samples. Uniform grid omits residual tail. Incomplete Proposed is N/A; its Baseline uses a separate two-trajectory window. No ranking across those windows. Raw world coordinates; common origin not proven.\n\n");
            report.AppendLine("|Attempt|B RMSE m|C RMSE m|B impact m|C impact m|grid end s|common end s|N|B flight s|C flight s|Status|\n|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|");
            string F(double? v)=>v.HasValue?v.Value.ToString("F6",CultureInfo.InvariantCulture):"N/A";
            int n=0;
            foreach(string folder in Directory.GetDirectories(Path.Combine(root,"ThrowTelemetry")).OrderBy(f=>f))
            {
                var attempt=loader.ResolveAttempt(folder);
                Require(attempt.Metadata.referenceSha256==hash,"Metadata hash mismatch");
                var baseline=loader.Load(attempt.BallPath);
                var proposed=loader.Load(Path.Combine(root,"ProposedTelemetry",attempt.TrialId+"_proposed_ball.csv"));
                var result=TrajectoryEvaluation.Evaluate(reference,baseline,proposed,true);
                bool missing=attempt.Metadata.attempt==4 || attempt.Metadata.attempt==8;
                Require(result.Baseline.Rmse.HasValue && result.Baseline.ImpactError.HasValue,"Baseline unavailable");
                Require(result.Proposed.Rmse.HasValue==!missing && result.Proposed.ImpactError.HasValue==!missing,"Proposed completion status");
                Require(result.SampleCount>=3 && result.GridEnd<=result.CommonEnd+1e-9,"Invalid grid");
                report.AppendLine($"|{attempt.Metadata.attempt:000}|{F(result.Baseline.Rmse)}|{F(result.Proposed.Rmse)}|{F(result.Baseline.ImpactError)}|{F(result.Proposed.ImpactError)}|{F(result.GridEnd)}|{F(result.CommonEnd)}|{result.SampleCount}|{F(result.Baseline.FlightSeconds)}|{F(result.Proposed.FlightSeconds)}|{(missing?"C incomplete; B individual":"Complete; three-way common")}| ");
                n++;
            }
            Require(n==10,"Expected ten Attempts");
            foreach(var file in files) Require(Hash(file.Key)==file.Value,"CSV/metadata modified");
            report.AppendLine("\nPASS: synthetic identical and known offsets; separate clocks; mixed spacing/interpolation; common-window clipping; tiny/missing/malformed/unverified/incomplete data; actual ten Attempts; all source/result hashes preserved.");
            File.WriteAllText("Quantitative_3B_Native_Report.md",report.ToString());
            Debug.Log("[Evaluation Checks] PASS"); EditorApplication.Exit(0);
        }
        catch(Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        finally { if(owner!=null) UnityEngine.Object.DestroyImmediate(owner); }
    }
    private static string Hash(string path) { using var sha=System.Security.Cryptography.SHA256.Create(); using var file=File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(file)).Replace("-",""); }
}
