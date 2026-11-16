using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class AlgorithmBAnalysisChecks
{
    private const string Pending = "BAnalysisChecks.Pending";
    private static double deadline;
    private static int ticks;
    public static void Run()
    {
        FrameworkIntegrationChecks.Run();
        EvaluationReplayInputChecks.Run();
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath, OpenSceneMode.Single);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 120;
        EditorApplication.update += Check;
    }
    private static void Check()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new Exception("Timeout")); return; }
        if (!Application.isPlaying || ++ticks < 8) return;
        EditorApplication.update -= Check;
        try { Validate(); Finish(null); } catch (Exception e) { Finish(e); }
    }
    private static void Validate()
    {
        var m = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
        var b = m.proposedAlgorithm as ProposedBThrowAlgorithm;
        Require(b != null && m.AnalysisOnly && !b.HasStateGenerator, "State slot must be empty");
        var h = m.history;
        h.BeginReplay(); b.BeginThrow();
        h.AppendReplaySample(new ThrowMotionSample { time = 1, grip = 1, trigger = 1 });
        Require(!b.TryDecide(h, out _), "Released while grip held");
        h.AppendReplaySample(new ThrowMotionSample { time = 2, grip = 0.2f, trigger = 1 });
        Require(b.TryDecide(h, out var decision) && decision.executionType == ThrowExecutionType.XriNative, "B must match Grip-only Baseline and delegate XRI");
        b.EndThrow(); h.End();
        Synthetic();
        string root = Path.Combine(Application.persistentDataPath, "memberA_throw_ten");
        var args = Environment.GetCommandLineArgs();
        int option = Array.IndexOf(args, "-attemptRoot");
        if (option >= 0 && option+1 < args.Length) root = args[option+1];
        if (!Directory.Exists(root)) root = Path.Combine(Application.persistentDataPath, "ThrowTelemetry");
        Require(Directory.Exists(root), "Actual Attempt root missing");
        var before = Files(root);
        string oldOutputs = Path.Combine(Application.persistentDataPath, new DirectoryInfo(root).Name + "_Proposed CSV");
        var oldHashes = Files(oldOutputs);
        m.AttemptGroup.Load(root);
        var update = typeof(EvaluationAttemptGroup).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int i = 0; i < 300 && m.AttemptGroup.Loading; i++) update.Invoke(m.AttemptGroup, null);
        Require(!m.AttemptGroup.Loading && m.AttemptGroup.Attempts.Count > 0, "Group did not finish");
        Require(m.AttemptGroup.Attempts.All(a => a.Baseline != null && a.Controller != null && a.Proposed == null), "Baseline missing or old C results leaked into B");
        Require(!m.Running && !m.ballRecorder.IsRecording && m.Proposed == null, "Empty B generated a result");
        m.LoadProposedResult(); m.RunProposed();
        Require(m.Proposed == null && !m.Running, "Manual route bypassed empty B guard");
        var input = m.ballLoader.ResolveAttempt(m.AttemptGroup.Attempts[0].Folder);
        string reference = m.ballLoader.FindReference(input);
        Require(reference != null, "Matching portable Reference not found");
        if (input.Metadata.layoutVersion == 2)
        {
            Require(m.LoadedReferencePath == reference && m.ReferenceMatchesAttempt == true, "Dynamic Reference was not automatically connected");
            Require(m.GameView.ReferenceCsvPath == reference, "Reference input field out of sync");
            Require(m.AttemptGroup.Attempts.Count == 60, "Expected 60 v2 Attempts including 000");
            RejectMismatchedV2(m, input);
        }
        Require(reference != null, "Reference fixture missing");
        m.LoadReferenceCsv(reference);
        m.GameView.AnalysisView.Refresh();
        Require(m.GameView.AnalysisView.Rows.Count > 0 && m.GameView.AnalysisView.Rows.Any(r => r.ImpactError.HasValue), "Analysis / target association missing");
        foreach (var row in m.GameView.AnalysisView.Rows.Where(r => r.ImpactError.HasValue))
        {
            var delta = row.Flight.Impact.Value.impactPosition - row.Target.Value;
            Require(Math.Abs(row.ImpactError.Value - Math.Sqrt(delta.x*delta.x + delta.z*delta.z)) < 1e-5, "Impact distance mismatch");
            Require(row.History(0.5).All(s => s.time <= row.Release.time), "Future controller row in observation");
        }
        m.AttemptGroup.ShowAll(); m.AttemptGroup.Replay();
        m.AttemptGroup.Select(0); m.AttemptGroup.Replay();
        Require(m.Proposed == null && m.FreeCamera != null, "Replay changed algorithm data / camera missing");
        Require(Same(before, Files(root)) && Same(oldHashes, Files(oldOutputs)), "Experiment CSVs modified");
        Require(!Directory.Exists(m.ProposedOutputDirectory), "Empty B created output directory");
        m.GameView.AnalysisView.Visible = true;
        Debug.Log($"[B Analysis Checks] PASS: Grip-only native B, empty State, {m.AttemptGroup.Attempts.Count} actual Attempts, analysis/target math, no C reuse, no CSV writes, group/single Replay and camera references.");
    }
    private static void RejectMismatchedV2(ThrowEvaluationManager manager, EvaluationAttemptInput input)
    {
        string folder = Path.Combine(Application.temporaryCachePath,"V2Invalid-"+Guid.NewGuid().ToString("N"),"attempt_000");
        Directory.CreateDirectory(folder);
        File.Copy(input.ControllerPath,Path.Combine(folder,Path.GetFileName(input.ControllerPath)));
        string metadata=Path.Combine(folder,"trial_metadata.json");
        File.WriteAllText(metadata,input.MetadataJson.Replace(input.Metadata.trialId,input.Metadata.trialId+"_wrong"));
        bool rejected=false;
        try { manager.ballLoader.ResolveAttempt(folder); } catch(InvalidDataException) { rejected=true; }
        Require(rejected,"V2 mismatch silently accepted");
        File.WriteAllText(metadata,input.MetadataJson);
        Require(manager.ballLoader.ResolveAttempt(folder).TrialId==input.TrialId,"Valid v2 000 rejected");
    }
    private static void Synthetic()
    {
        var data = new ThrowData("test");
        foreach (double t in new[] { 1.0, 1.5, 2.0, 2.1 }) data.Samples.Add(new ThrowSample { time = t });
        var ball = new BallTrajectoryData("test", new[] {
            new BallTrajectorySample { time=2, releaseEvent=true, velocity=new Vector3(0,3,4), position=Vector3.up },
            new BallTrajectorySample { time=3, impactEvent=true, impactPosition=new Vector3(1,0,12) } });
        var reference = new BallTrajectoryData("ref", new[] {
            new BallTrajectorySample { time=0, releaseEvent=true, position=Vector3.up },
            new BallTrajectorySample { time=1, impactEvent=true, impactPosition=new Vector3(0,0,10) } });
        var row = AttemptStateAnalysis.Extract(0,"test",data,ball,reference,true).Single();
        Require(Math.Abs(row.Speed-5)<1e-6 && Math.Abs(row.ImpactError.Value-Math.Sqrt(5))<1e-6, "State/distance formula");
        Require(row.LateralError==1 && row.ForwardError==2 && row.History(0.5).Count()==2, "Signed errors / causal window");
        Require(!AttemptStateAnalysis.Extract(0,"test",data,ball,reference,false).Single().ImpactError.HasValue, "Mismatched Reference accepted");
    }
    private static Dictionary<string,string> Files(string root) => Directory.Exists(root)
        ? Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(p=>p,p=>BitConverter.ToString(SHA256.Create().ComputeHash(File.ReadAllBytes(p)))) : new();
    private static bool Same(Dictionary<string,string> a,Dictionary<string,string> b) => a.Count==b.Count && a.All(p=>b.TryGetValue(p.Key,out var v)&&v==p.Value);
    private static void Require(bool valid,string message) { if(!valid) throw new Exception(message); }
    private static void Finish(Exception e)
    {
        SessionState.SetBool(Pending,false);
        if(e!=null) Debug.LogException(e);
        EditorApplication.Exit(e==null?0:1);
    }
}
