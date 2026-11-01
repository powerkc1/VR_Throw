using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Native Scene integration checks. Recorded inputs are read-only; production
// exports are staged under the caller-selected validation output directory.
public static class AlgorithmCReplayChecks
{
    private const string Pending="CPrimeReplayChecks.Pending";
    private static readonly BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private static double deadline;
    private static int ticks;

    public static void Run()
    {
        FrameworkIntegrationChecks.Run();
        EvaluationReplayInputChecks.Run();
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath,OpenSceneMode.Single);
        SessionState.SetBool(Pending,true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending,false)) return;
        ticks=0; deadline=EditorApplication.timeSinceStartup+300;
        EditorApplication.update+=Check;
    }

    private static void Check()
    {
        if (EditorApplication.timeSinceStartup>deadline) { Finish(new Exception("C-prime native check timeout")); return; }
        if (!Application.isPlaying || ++ticks<6) return;
        EditorApplication.update-=Check;
        try { Validate(); Finish(null); }
        catch(Exception error) { Finish(error); }
    }

    private static string Option(string name,string fallback)
    {
        var args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,name);
        return i>=0 && i+1<args.Length ? args[i+1] : fallback;
    }

    private static void Validate()
    {
        var m=UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
        Require(m!=null && m.proposedAlgorithm is ProposedCThrowAlgorithm, "Scene algorithm missing/changed");
        var c=(ProposedCThrowAlgorithm)m.proposedAlgorithm;
        Require(c.ReleaseModel!=null && c.VelocityModel!=null,"C-prime models not connected");
        Require(typeof(ProposedCThrowAlgorithm).GetField("postReleaseFrames",Private)==null,
            "Legacy fixed-frame implementation remains");
        CheckSyntheticModels(m,c);
        string source=Path.GetFullPath(Option("-attemptRoot",Path.Combine(Application.persistentDataPath,"memberA_throw_ten")));
        string output=Path.GetFullPath(Option("-validationOutput","Logs/CP"));
        Directory.CreateDirectory(output);
        string groupName=new DirectoryInfo(source).Name;
        var folders=Directory.GetDirectories(source).Where(f=>Directory.GetFiles(f,"*_controller.csv").Length==1).OrderBy(f=>f).ToList();
        Require(folders.Count==10,"Expected original ten Attempts");
        string extra=Option("-extraAttemptRoot",Path.Combine(Application.persistentDataPath,"memberA_throw_sixty"));
        var additional=Directory.Exists(extra) ? Directory.GetDirectories(extra).Where(f=>Directory.GetFiles(f,"*_controller.csv").Length==1).OrderBy(f=>f).Take(2).ToList() : new List<string>();
        Require(additional.Count==2,"Expected the two additional recorded Attempts at: "+extra);
        var allExtra=Directory.GetDirectories(extra).Where(f=>Directory.GetFiles(f,"*_controller.csv").Length==1).OrderBy(f=>f).ToList();
        var protectedFiles=folders.Concat(allExtra).SelectMany(f=>Directory.GetFiles(f)).ToDictionary(f=>f,Hash);
        var report=new StringBuilder("# C′ 연결 및 공통 Replay 검증\n\n");
        report.AppendLine("| 입력 | 결과 | 공급 행 | 결정 시각 | 발사 위치 | 실제 Impact |\n|---|---|---:|---:|---|---|");
        var runs=new Dictionary<string,ProposedReplayResult>();
        string pairless=Path.Combine(output,"ControllerOnlyAttempts");
        foreach(string folder in folders.Concat(additional))
        {
            var input=m.ballLoader.ResolveAttempt(folder);
            string group=folders.Contains(folder)?groupName:new DirectoryInfo(extra).Name;
            SetOutput(m,Path.Combine(output,group+"_Proposed CSV"));
            var result=Run(m,folder);
            runs[input.TrialId]=result;
            var controller=m.controllerLoader.LoadPath(input.ControllerPath);
            var oracle=RunDirectModels(c,m.ball,controller);
            Require(result.outcome==oracle.outcome && result.decisionTime==oracle.time,
                "Runner decision differs from direct main models: "+input.TrialId);
            BallTrajectoryData saved=null;
            if(result.outcome==ProposedReplayOutcome.Success)
            {
                Require(SameState(result.launchState,oracle.state),"C-prime state differs from direct main models");
                var release=controller.Samples.Single(row=>row.time==result.decisionTime);
                Vector3 direction=new SerializedObject(c.ReleaseModel).FindProperty("fingerDirectionLocal").vector3Value.normalized;
                float travel=new SerializedObject(c.ReleaseModel).FindProperty("fingerTravelMeters").floatValue;
                Require(Vector3.Distance(result.launchState.position,release.worldPosition+release.worldRotation*direction*travel)<1e-6f,
                    "C-prime release offset not applied");
                saved=m.ballLoader.Load(result.outputPath);
                Require(File.ReadLines(result.outputPath).First()==EvaluationCsv.BallHeader,"Ball CSV schema changed");
                var first=saved.Samples.Single(row=>row.releaseEvent);
                Require(first.position==result.launchState.position && first.velocity==result.launchState.velocity
                    && first.angularVelocity==Vector3.zero,"Export does not match launch state");
            }
            else Require(result.outcome==ProposedReplayOutcome.Cancelled && result.reason==oracle.reason
                && !File.Exists(Path.Combine(m.ProposedOutputDirectory,input.TrialId+"_proposed_ball.csv")),
                "Unexpected failure or Cancel export: "+result.reason);
            string fixture=Path.Combine(pairless,input.TrialId); Directory.CreateDirectory(fixture);
            File.Copy(input.ControllerPath,Path.Combine(fixture,Path.GetFileName(input.ControllerPath)),false);
            File.Copy(input.MetadataPath,Path.Combine(fixture,"trial_metadata.json"),false);
            SetOutput(m,Path.Combine(output,"WithoutBaseline",group));
            var independent=Run(m,fixture);
            Require(m.Baseline==null && independent.outcome==result.outcome
                && (result.outcome!=ProposedReplayOutcome.Success || SameState(independent.launchState,result.launchState))
                && independent.decisionTime==result.decisionTime,"Missing Baseline changed algorithm result");
            if(saved!=null)
            {
                var other=m.ballLoader.Load(independent.outputPath);
                Require(saved.Samples.Count==other.Samples.Count,"Missing Baseline changed flight sample count");
                for(int i=0;i<saved.Samples.Count;i++) Require(saved.Samples[i].time==other.Samples[i].time
                    && Vector3.Distance(saved.Samples[i].position,other.Samples[i].position)<1e-5f
                    && Vector3.Distance(saved.Samples[i].velocity,other.Samples[i].velocity)<1e-5f,
                    "Missing Baseline changed physics trajectory");
            }
            report.AppendLine($"| {input.TrialId} | {result.outcome} | {result.suppliedRows} | {result.decisionTime:R} | {result.launchState.position.ToString("F6")} | {result.impactComplete} |");
        }
        // Corrupt optional Baseline must affect comparison only, never execution.
        var original=m.ballLoader.ResolveAttempt(folders.First(f=>runs[Path.GetFileName(f)].outcome==ProposedReplayOutcome.Success));
        string bad=Path.Combine(pairless,original.TrialId);
        File.WriteAllText(Path.Combine(bad,original.TrialId+"_ball.csv"),"invalid optional baseline");
        SetOutput(m,Path.Combine(output,"InvalidBaseline"));
        var corrupt=Run(m,bad);
        Require(m.Baseline==null && corrupt.outcome==ProposedReplayOutcome.Success
            && SameState(corrupt.launchState,runs[original.TrialId].launchState),"Corrupt Baseline blocked or changed Proposed");
        File.Delete(Path.Combine(bad,original.TrialId+"_ball.csv")); // Synthetic fixture only.
        var settings=new SerializedObject(c.VelocityModel);
        settings.FindProperty("minimumSpeedRise").floatValue=100000;
        settings.ApplyModifiedPropertiesWithoutUndo();
        try
        {
            string cancelled=Path.Combine(output,"Cancelled"); SetOutput(m,cancelled);
            Require(Run(m,bad).outcome==ProposedReplayOutcome.Cancelled && m.Proposed==null
                && !File.Exists(Path.Combine(cancelled,original.TrialId+"_proposed_ball.csv")),
                "Cancelled algorithm exported a result");
        }
        finally
        {
            settings.Update(); settings.FindProperty("minimumSpeedRise").floatValue=0.25f;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }
        // Separate algorithm uses the same Controller-only input and physics path.
        var alternative=m.gameObject.AddComponent<TestBacktrackThrowAlgorithm>();
        m.proposedAlgorithm=alternative;
        SetOutput(m,Path.Combine(output,"AlternateAlgorithm"));
        Require(Run(m,bad).outcome==ProposedReplayOutcome.Success,"Alternate algorithm path is C-specific");
        m.proposedAlgorithm=c;
        UnityEngine.Object.Destroy(alternative);
        // No legacy synchronization limits in Inspector, no Playback -> History.
        Require(typeof(ControllerReplayAdapter).GetField("maxHeldPoseAgeSeconds")==null
            && typeof(ControllerReplayAdapter).GetField("heldPoseCsvPath")==null,"Obsolete Inspector fields remain");
        SetOutput(m,Path.Combine(output,"WithoutBaseline",groupName));
        m.attemptFolderPath=Path.Combine(pairless,original.TrialId); m.LoadBaseline(); m.LoadProposedResult();
        Require(m.Proposed!=null && m.Baseline==null,"Stored Proposed-only reload failed");
        int count=m.history.Count; Vector3 physics=m.ball.Rigidbody.position;
        m.PlaybackResults();
        typeof(ThrowEvaluationManager).GetMethod("AdvanceResultPlayback",Private).Invoke(m,new object[]{double.PositiveInfinity});
        Require(m.history.Count==count && m.ball.Rigidbody.position==physics && !m.Running && !m.ballRecorder.IsRecording,
            "Result Playback mutated algorithm input/physics/recorder");
        m.SetViewMode(EvaluationViewMode.Side); m.SetViewMode(EvaluationViewMode.ElevatedDiagonal);
        m.SetViewMode(EvaluationViewMode.ApproximateUser);
        ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(m);
        // Group reload, Show All, dropdown, Reference and existing UI geometry.
        var g=m.AttemptGroup;
        typeof(EvaluationAttemptGroup).GetField("OutputRootOverride",Private|BindingFlags.Public).SetValue(g,output);
        SetOutput(m,null); g.Load(source);
        AdvanceGroup(g);
        Require(g.Attempts.Count==10 && g.Attempts.All(a=>a.Baseline!=null)
            && g.Attempts.Count(a=>a.Proposed!=null)==folders.Count(f=>runs[Path.GetFileName(f)].outcome==ProposedReplayOutcome.Success),"Group reload failed");
        string reference=Path.Combine(Application.persistentDataPath,"20261009_210618_398_a50dec75e14540ed936c470992686a2c_reference_ball.csv");
        if(File.Exists(reference)) { m.LoadReferenceCsv(reference); m.SetReferenceVisible(true); }
        g.ShowAll();
        Require(g.ShowingAll && ActiveLines(m)>=10+g.Attempts.Count(a=>a.Proposed!=null),"Original group trajectories lost");
        Require(m.Evaluation.IsGroupMean,"Group evaluation failed");
        var legend=EvaluationGameView.LegendRect(Screen.width,Screen.height);
        m.GameView.UpdateLegendFocus(new Vector2(legend.center.x,legend.y+10*EvaluationGameView.Scale(Screen.width,Screen.height)),true);
        m.visualizer.AdvanceLegendFade(0.3f);
        Require(m.visualizer.OpacityForKey("Proposed#0")<0.11f,"Legend hover changed");
        m.GameView.UpdateLegendFocus(new Vector2(-1,-1),true); m.visualizer.AdvanceLegendFade(0.3f);
        g.Replay(); g.AdvancePlayback(double.PositiveInfinity); g.Select(g.Attempts.ToList().FindIndex(a=>a.Proposed!=null));
        Require(!g.ShowingAll && m.Proposed!=null,"Group dropdown/replay failed");
        // A group containing only Controller+metadata must also display/replay.
        g.Load(pairless); AdvanceGroup(g); g.ShowAll();
        Require(g.Attempts.Count==folders.Count+additional.Count && g.Attempts.All(a=>a.Baseline==null) && g.Attempts.Count(a=>a.Proposed!=null)==runs.Values.Count(r=>r.outcome==ProposedReplayOutcome.Success),
            "Controller-only group failed");
        Require(ActiveLines(m)>=g.Attempts.Count(a=>a.Proposed!=null),"Proposed-only Show All failed");
        g.Replay(); g.AdvancePlayback(double.PositiveInfinity); g.Select(g.Attempts.ToList().FindIndex(a=>a.Proposed!=null));
        Require(m.Baseline==null && m.Proposed!=null,"Controller-only dropdown failed");
        if(m.Reference!=null) Require(m.Evaluation.Proposed.Rmse.HasValue && !m.Evaluation.Baseline.Rmse.HasValue,
            "Missing Baseline suppressed independent Proposed/Reference evaluation");
        // Regenerate the rest of the existing sixty-Attempt result group too.
        g.Load(extra); AdvanceGroup(g);
        Require(g.Attempts.Count==allExtra.Count,"Full group attempt count changed");
        foreach(var entry in g.Attempts)
            report.AppendLine(entry.Label+" / "+Path.GetFileName(entry.Folder)+": "+entry.Status);
        report.AppendLine($"\nFull group: {allExtra.Count} inputs, {g.Attempts.Count(a=>a.Proposed!=null)} exports, {g.Attempts.Count(a=>a.Proposed==null)} no-export outcomes.");
        foreach(var file in protectedFiles) Require(Hash(file.Key)==file.Value,"Recorded source modified: "+file.Key);
        report.AppendLine($"\n검증 통과: 실제 입력 {runs.Count}개, Baseline 유무에 따른 발사 상태·전체 물리 궤적 동일, 잘못된 Baseline 격리, 기존 다른 알고리즘 실행, Cancel 시 CSV 미생성, Controller-only/정상 묶음·개별 재생·Show All·카메라·Reference·Hover, 원본 해시 보존.");
        report.AppendLine("Held Pose는 Controller world pose와 동일하게 공급. C′의 두 모델을 직접 실행한 결과와 공통 인터페이스 실행 결과를 대조했다. Trigger 독립성·합성 Live History/Replay History 대응과 Cancel 이유 전달을 검사했다. Physics/CSV header는 유지. 화면 픽셀·사용자 마우스 입력·XR 기기·Player 빌드는 별도 미검증.");
        File.WriteAllText(Path.Combine(output,"CPrime_Replay_Report.md"),report.ToString());
        Debug.Log("[C-prime Native] PASS: "+runs.Count+" recorded Attempts; paired/absent/corrupt Baseline independence, alternate algorithm, group UI/playback and input hashes. Output="+output);
    }

    private static (ProposedReplayOutcome outcome,ThrowState state,double time,string reason) RunDirectModels(
        ProposedCThrowAlgorithm selected,ThrowBall ball,ThrowData data)
    {
        var go=new GameObject("Direct main model oracle");
        try
        {
            var h=go.AddComponent<ThrowMotionHistory>();
            var adapter=go.AddComponent<ControllerReplayAdapter>();
            var release=go.AddComponent<ProposedReleasePointModel>();
            var velocity=go.AddComponent<ProposedVelocityModel>();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(selected.ReleaseModel),release);
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(selected.VelocityModel),velocity);
            adapter.BeginAlgorithmReplay(h,velocity.RequiredHistorySeconds);
            release.Begin(ball,h);
            var supplied=new ProposedReplayResult();
            foreach(var row in data.Samples)
            {
                if(!adapter.FeedAlgorithmReplay(row,null,h,supplied)) continue;
                if(!release.Tick(h,out var point)) continue;
                if(!point.success) return (ProposedReplayOutcome.Cancelled,default,row.time,point.failureReason);
                if(!velocity.TryEstimate(h,point,out var state,out string failure))
                    return (ProposedReplayOutcome.Cancelled,default,row.time,failure);
                return (ProposedReplayOutcome.Success,state,row.time,null);
            }
            return (ProposedReplayOutcome.InputUnavailable,default,-1,"No release");
        }
        finally { UnityEngine.Object.DestroyImmediate(go); }
    }

    private static void CheckSyntheticModels(ThrowEvaluationManager m,ProposedCThrowAlgorithm selected)
    {
        // Same observed motion, Trigger always held versus always released.
        // Also compare pre-captured initial Live history with empty Replay history.
        (ThrowDecision decision,double time) Simulate(float trigger,bool initialSample)
        {
            var go=new GameObject("Synthetic shared C-prime entry");
            try
            {
                var h=go.AddComponent<ThrowMotionHistory>();
                var a=go.AddComponent<ProposedCThrowAlgorithm>();
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(selected.ReleaseModel),a.ReleaseModel);
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(selected.VelocityModel),a.VelocityModel);
                a.Configure(m.ball,h);
                ThrowMotionSample Sample(int i)
                {
                    float t=i*0.01f;
                    return new ThrowMotionSample { time=10+i*0.01,handPosition=new Vector3(0,1,15*t*t),
                        handRotation=Quaternion.identity,handVelocity=new Vector3(0,0,30*t),
                        ballPosition=new Vector3(0,1,15*t*t),ballRotation=Quaternion.identity,
                        grip=i<6?1:i==6?0.8f:i==7?0.4f:0.1f,trigger=trigger };
                }
                h.BeginReplay(); h.EnsureMinimumHistorySeconds(a.RequiredHistorySeconds);
                if(initialSample) h.AppendReplaySample(Sample(0));
                a.BeginThrow();
                for(int i=initialSample?1:0;i<40;i++)
                {
                    h.AppendReplaySample(Sample(i));
                    if(a.TryDecide(h,out var decision))
                    {
                        Require(decision.executionType==ThrowExecutionType.OverrideState,"Synthetic C-prime failed: "+a.LastFailureReason);
                        a.EndThrow();return (decision,h.Latest.time);
                    }
                }
                throw new Exception("Synthetic C-prime did not release");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
        var pressed=Simulate(1,false);var released=Simulate(0,false);var live=Simulate(1,true);
        Require(pressed.time==released.time && SameState(pressed.decision.state,released.decision.state),"Trigger affected C-prime");
        Require(pressed.time==live.time && SameState(pressed.decision.state,live.decision.state),"Live initial history and Replay disagree");
    }

    private static ProposedReplayResult Run(ThrowEvaluationManager m,string folder)
    {
        m.attemptFolderPath=folder; m.RunProposed();
        Require(m.Running,"Did not start: "+m.Status);
        typeof(ThrowEvaluationManager).GetMethod("ProcessUntil",Private).Invoke(m,new object[]{double.PositiveInfinity});
        Require(!m.Running && m.ProposedRun!=null,"Run did not finish");
        return m.ProposedRun;
    }
    private static void SetOutput(ThrowEvaluationManager m,string path)
        => typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride",Private).SetValue(m,path);
    private static void AdvanceGroup(EvaluationAttemptGroup group)
    {
        int guard=0;
        var m=UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
        while(group.Busy && ++guard<200)
        {
            if(m.Running) typeof(ThrowEvaluationManager).GetMethod("ProcessUntil",Private).Invoke(m,new object[]{double.PositiveInfinity});
            typeof(EvaluationAttemptGroup).GetMethod("Update",Private).Invoke(group,null);
        }
        Require(!group.Busy,"Group did not finish");
    }
    private static int ActiveLines(ThrowEvaluationManager m)
        => m.visualizer.GetComponentsInChildren<LineRenderer>().Count(line=>line.positionCount>0);
    private static bool SameState(ThrowState a,ThrowState b)
        => a.position==b.position && a.rotation==b.rotation && a.velocity==b.velocity && a.angularVelocity==b.angularVelocity;
    private static string Hash(string path)
    {
        using var sha=SHA256.Create(); using var stream=File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(stream));
    }
    private static void Require(bool condition,string message)
    { if(!condition) throw new Exception("[C-prime Native] "+message); }
    private static void Finish(Exception error)
    {
        EditorApplication.update-=Check; SessionState.SetBool(Pending,false);
        if(error!=null) Debug.LogException(error);
        EditorApplication.Exit(error==null?0:1);
    }
}
