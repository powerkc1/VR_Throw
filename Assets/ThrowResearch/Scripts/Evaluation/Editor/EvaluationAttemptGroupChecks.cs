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

public static class EvaluationAttemptGroupChecks
{
    private const string Pending="EvaluationAttemptGroupChecks.Pending", Ref="EvaluationAttemptGroupChecks.Reference";
    private const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    private static int stage,ticks;
    private static double deadline;
    private static Dictionary<string,string> protectedFiles;
    private static string sourceRoot,fixtureGroup,outputRoot,generatedHash;
    private static StringBuilder report;
    private static Vector3 physicsPosition;
    public static void Run()
    {
        string[] args=Environment.GetCommandLineArgs(); int i=Array.IndexOf(args,"-referenceCsv");
        Require(i>=0 && i+1<args.Length,"Supply -referenceCsv");
        SessionState.SetString(Ref,args[i+1]); SessionState.SetBool(Pending,true);
        EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath); EditorApplication.EnterPlaymode();
    }
    [InitializeOnLoadMethod] private static void Register()
    {
        if(!SessionState.GetBool(Pending,false)) return;
        deadline=EditorApplication.timeSinceStartup+300; EditorApplication.update+=Check;
    }
    private static void Check()
    {
        if(EditorApplication.timeSinceStartup>deadline) { Finish(new Exception("Group validation timeout")); return; }
        if(!Application.isPlaying || ++ticks<8) return;
        try
        {
            var m=UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>(); var g=m.AttemptGroup;
            if(stage==0)
            {
                PrecisionEvaluationChecks.Validate();
                PrecisionEvaluationChecks.ValidateFloorCompletion();
                sourceRoot=Path.Combine(Application.persistentDataPath,"ThrowTelemetry");
                string proposedRoot=Path.Combine(Application.persistentDataPath,"ProposedTelemetry");
                if(!Directory.Exists(proposedRoot)) proposedRoot=Path.Combine(Application.persistentDataPath,"ThrowTelemetry_Proposed CSV");
                protectedFiles=Directory.GetFiles(sourceRoot,"*",SearchOption.AllDirectories).Concat(Directory.GetFiles(proposedRoot))
                    .Append(SessionState.GetString(Ref,"")).ToDictionary(p=>p,Hash);
                outputRoot=Path.GetFullPath(Path.Combine("Temp","ImpactGroup-"+Guid.NewGuid().ToString("N").Substring(0,8)));
                string copied=Path.Combine(outputRoot,"ThrowTelemetry_Proposed CSV"); Directory.CreateDirectory(copied);
                foreach(string file in Directory.GetFiles(proposedRoot,"*_proposed_ball.csv")) File.Copy(file,Path.Combine(copied,Path.GetFileName(file)),false);
                typeof(EvaluationAttemptGroup).GetField("OutputRootOverride",Private).SetValue(g,outputRoot);
                m.LoadReferenceCsv(SessionState.GetString(Ref,""));
                m.GameView.FolderPath=sourceRoot; m.GameView.Load();
                report=new StringBuilder("# Attempt group native checks\n\n"); stage=1; return;
            }
            if(g.Busy) return;
            if(stage==1)
            {
                Require(g.Attempts.Count==10 && g.Attempts.All(a=>a.Baseline!=null && a.Proposed!=null),"Actual ten Attempt preparation failed");
                Require(g.OutputDirectory==Path.Combine(outputRoot,"ThrowTelemetry_Proposed CSV"),"Group output folder wrong");
                Require(Directory.GetFiles(g.OutputDirectory,"*_proposed_ball.csv").Length==10,"Group output count wrong");
                Require(g.SelectedIndex==0 && !g.ShowingAll,"Load must default to first single Attempt");
                Require(g.Attempts[3].Status=="준비됨" && g.Attempts[7].Status=="준비됨"
                    && g.Attempts.Count(a=>a.Proposed.EstimatedImpactDetails!=null)==2,"Completed outcomes must use normal UI status");
                Require(m.ProposedRun==null && !m.ballRecorder.IsRecording,"Existing files triggered algorithm execution");
                var precision=g.Precision;
                Require(precision.Baseline.Count==10 && precision.Proposed.Count==10 && precision.Comparable,"Actual group Precision validity counts");
                Require(Math.Abs(precision.Baseline.RmsRadius.Value-1.2249007709042483)<1e-9
                    && Math.Abs(precision.Proposed.RmsRadius.Value-0.9264264207340788)<1e-5,"Independent Python Precision oracle mismatch");
                report.AppendLine($"Precision RMS radius (m): Baseline={precision.Baseline.RmsRadius:R}; Proposed={precision.Proposed.RmsRadius:R}; both N=10/10.");
                foreach(int index in new[]{3,7})
                {
                    var entry=g.Attempts[index]; var source=m.ballLoader.Load(entry.Proposed.SourcePath);
                    Require(!source.Samples.Any(s=>s.impactEvent) && source.Samples.Count>entry.Proposed.Samples.Count,"CSV was changed or post-impact tail retained");
                    Require(entry.Proposed.Segments.Single().Impact.HasValue,"Estimated contact not connected");
                    report.AppendLine(entry.Label+": "+entry.Proposed.EstimatedImpactDetails);
                }
                m.ClearReference(); Require(g.Precision.Baseline.RmsRadius==null,"Reference clear left stale group Precision");
                m.LoadReferenceCsv(SessionState.GetString(Ref,""));
                Require(g.Precision.Baseline.Count==10,"Reference reload failed to restore Precision");
                foreach(var a in g.Attempts) report.AppendLine(a.Label+": "+a.Status);
                m.SetReferenceVisible(true); physicsPosition=m.ball.Rigidbody.position;
                g.ShowAll(); Require(ActiveLines(m)==21,"Expected twenty outcome lines + one Reference");
                var baselineLine=m.visualizer.transform.Find("Baseline#0 Flight 1").GetComponent<LineRenderer>();
                var proposedLine=m.visualizer.transform.Find("Proposed#0 Flight 1").GetComponent<LineRenderer>();
                Require(baselineLine.sharedMaterial.shader.name=="Universal Render Pipeline/Particles/Unlit"
                    && !ShaderUtil.ShaderHasError(baselineLine.sharedMaterial.shader),"Original trajectory material not restored");
                Require(baselineLine.startWidth==m.visualizer.lineWidth && baselineLine.numCornerVertices==0 && baselineLine.numCapVertices==0,
                    "Original line width/corners/caps not restored");
                Require(Vector4.Distance(baselineLine.startColor,m.visualizer.baselineColor)<0.01f
                    && Vector4.Distance(proposedLine.startColor,m.visualizer.proposedColor)<0.01f,"Group trajectory colors changed");
                Require(m.visualizer.transform.Find("Proposed#3 Flight 1").GetComponent<LineRenderer>().textureMode==LineTextureMode.Stretch
                    && m.visualizer.transform.Find("Proposed#3 Flight 1/Impact").gameObject.activeInHierarchy,
                    "Completed group flight must use ordinary solid line and marker");
                var means=m.Evaluation;
                Require(means.IsGroupMean && means.Baseline.RmseCount==10 && means.Proposed.RmseCount==10
                    && means.RmseMeansComparable && means.ImpactMeansComparable,"Group mean sample counts/comparison policy");
                Require(Math.Abs(means.Baseline.Rmse.Value-0.9161358525218379)<1e-5
                    && Math.Abs(means.Proposed.Rmse.Value-1.0344214272539407)<1e-5
                    && Math.Abs(means.Baseline.ImpactError.Value-1.366496636057844)<1e-9
                    && Math.Abs(means.Proposed.ImpactError.Value-2.1182294997926374)<1e-5,"Independent Python mean oracle mismatch");
                report.AppendLine($"Means B/P: RMSE={means.Baseline.Rmse:R}/{means.Proposed.Rmse:R}, Impact={means.Baseline.ImpactError:R}/{means.Proposed.ImpactError:R}; N=10/10.");
                var legend=EvaluationGameView.LegendRect(Screen.width,Screen.height); float scale=EvaluationGameView.Scale(Screen.width,Screen.height);
                foreach(var pair in new[]{("Baseline",10f),("Proposed",41f),("Reference",72f)})
                {
                    float before=m.visualizer.OpacityForKey("Baseline");
                    m.GameView.UpdateLegendFocus(new Vector2(legend.center.x,legend.y+pair.Item2*scale),true);
                    Require(m.visualizer.LegendFocus==pair.Item1,"Legend row hit testing failed");
                    Require(m.visualizer.OpacityForKey("Baseline")==before,"Changing hover caused opacity jump");
                    m.visualizer.AdvanceLegendFade(0.15f);
                    float target=pair.Item1=="Baseline"?1:0.1f,mid=m.visualizer.OpacityForKey("Baseline");
                    if(Math.Abs(before-target)>0.01f) Require(mid>Math.Min(before,target) && mid<Math.Max(before,target),"No intermediate fade state");
                    m.visualizer.AdvanceLegendFade(0.15f);
                    Require(Math.Abs(baselineLine.startColor.a-(pair.Item1=="Baseline"?1:0.1f))<0.01f
                        && Math.Abs(proposedLine.startColor.a-(pair.Item1=="Proposed"?1:0.1f))<0.01f,"Hover did not reach 10% opacity");
                }
                m.GameView.UpdateLegendFocus(new Vector2(-1,-1),true);
                m.visualizer.AdvanceLegendFade(0.15f);
                Require(m.visualizer.OpacityForKey("Baseline")>0.1f && m.visualizer.OpacityForKey("Baseline")<1,"Exit restoration not animated");
                m.visualizer.AdvanceLegendFade(0.15f);
                Require(m.visualizer.LegendFocus==null && baselineLine.startColor.a==1 && proposedLine.startColor.a==1,"Hover exit did not restore full opacity");
                var unchanged=g.Precision; m.SetReferenceVisible(false); m.SetReferenceVisible(true);
                Require(ReferenceEquals(unchanged,g.Precision),"Display toggle recalculated Precision");
                Require(ReferenceEquals(means,m.Evaluation),"Reference visibility recalculated means");
                m.ClearReference(); Require(m.Evaluation.IsGroupMean && m.Evaluation.Baseline.Rmse==null,"Reference clear left stale means");
                m.LoadReferenceCsv(SessionState.GetString(Ref,"")); m.SetReferenceVisible(true);
                Require(m.Evaluation.Baseline.RmseCount==10,"Mean recovery after Reference reload");
                int inputCount=m.ReplayInputReport.processed;
                g.Replay(); g.AdvancePlayback(0.2);
                Require(m.ReplayInputReport.processed==inputCount && !m.Running && !m.ballRecorder.IsRecording,"Group replay invoked inputs/physics/recorder");
                Require(m.visualizer.transform.Find("Reference Flight 1").GetComponent<LineRenderer>().positionCount==55,"Reference became progressive");
                Require(m.visualizer.transform.Find("Baseline#0 Flight 1").GetComponent<LineRenderer>().positionCount>1,"Group playback not progressive");
                Require(double.IsPositiveInfinity(m.visualizer.DisplayTime("Reference")),"Reference clock not static");
                g.AdvancePlayback(double.PositiveInfinity);
                Require(ActiveLines(m)==21 && m.ball.Rigidbody.position==physicsPosition,"Playback altered physics or lost final paths");
                for(int j=0;j<3;j++) { g.Select(0); g.ShowAll(); }
                g.Select(3); stage=2; return;
            }
            if(stage==2)
            {
                Require(!g.ShowingAll && g.SelectedIndex==3 && ActiveLines(m)==3,"Dropdown did not restore single view / leaked active lines");
                var legend=EvaluationGameView.LegendRect(Screen.width,Screen.height);
                m.GameView.UpdateLegendFocus(legend.center,true);
                Require(m.visualizer.LegendFocus==null,"Hover active outside all-trajectory view");
                Require(m.visualizer.GetComponentsInChildren<LineRenderer>(true).Length==3,"Repeated group switches retained unused line views");
                Require(m.Evaluation.Baseline.Rmse.HasValue && m.Evaluation.Proposed.Rmse.HasValue,"Single estimated evaluation missing");
                Require(m.visualizer.transform.Find("Proposed Flight 1/Impact").gameObject.activeInHierarchy,"Single Impact marker missing");
                var camera=m.evaluationCamera.transform; var pose=new Pose(camera.position,camera.rotation);
                m.FreeCamera.Navigate(new Vector2(5,2),Vector3.zero,false,0.1f);
                pose=new Pose(camera.position,camera.rotation);
                g.Select(0);
                typeof(ThrowEvaluationManager).GetMethod("LateUpdate",Private).Invoke(m,null);
                Require(camera.position==pose.position && camera.rotation==pose.rotation,"Selection reset manual camera");
                typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride",Private).SetValue(m,g.OutputDirectory);
                m.GameView.FolderPath=g.Attempts[0].Folder; m.GameView.Load();
                typeof(ThrowEvaluationManager).GetField("replayOutputDirectoryOverride",Private).SetValue(m,null);
                Require(!g.Busy && g.Attempts.Count==1 && g.SelectedIndex==0 && g.OutputDirectory==null,"Single Attempt compatibility failed");
                var first=m.ballLoader.ResolveAttempt(g.Attempts[0].Folder);
                fixtureGroup=Path.GetFullPath(Path.Combine("Temp","GP"+Guid.NewGuid().ToString("N").Substring(0,6))); Directory.CreateDirectory(fixtureGroup);
                string MakeFolder(string session,int attempt,bool metadata)
                {
                    string id=$"{session}_trial_001_attempt_{attempt:000}",folder=Path.Combine(fixtureGroup,id); Directory.CreateDirectory(folder);
                    File.Copy(first.ControllerPath,Path.Combine(folder,id+"_controller.csv"));
                    File.Copy(first.BallPath,Path.Combine(folder,id+"_ball.csv"));
                    if(metadata)
                    {
                        var meta=JsonUtility.FromJson<EvaluationTrialMetadata>(first.MetadataJson); meta.sessionId=session; meta.attempt=attempt;
                        File.WriteAllText(Path.Combine(folder,"trial_metadata.json"),JsonUtility.ToJson(meta));
                    }
                    return folder;
                }
                MakeFolder("bad",2,false); MakeFolder("good",1,true);
                m.GameView.FolderPath=fixtureGroup; m.GameView.Load(); stage=3; return;
            }
            if(stage==3)
            {
                Require(g.Attempts.Count==2 && g.Attempts[0].Baseline==null && g.Attempts[0].Status.Contains("metadata"),"Missing metadata not reported");
                Require(g.Attempts[1].Proposed!=null && g.SelectedIndex==1,"Bad sibling stopped valid Attempt generation");
                string file=Path.Combine(g.OutputDirectory,"good_trial_001_attempt_001_proposed_ball.csv");
                Require(File.Exists(file) && m.ballLoader.Load(file).Samples.Any(s=>s.releaseEvent),"Fresh result not generated through recorder");
                generatedHash=Hash(file);
                m.GameView.FolderPath=fixtureGroup; m.GameView.Load(); stage=4; return;
            }
            if(stage==4)
            {
                string file=Path.Combine(g.OutputDirectory,"good_trial_001_attempt_001_proposed_ball.csv");
                Require(Hash(file)==generatedHash && m.ProposedRun==null,"Existing batch result overwritten/rerun");
                g.Select(0); Require(m.Baseline==null && m.Proposed==null,"Invalid selection left stale curves");
                g.Select(1); Require(m.Baseline!=null && m.Proposed!=null,"Selection recovery failed");
                foreach(var f in protectedFiles) Require(Hash(f.Key)==f.Value,"Original data changed: "+f.Key);
                foreach(var size in new[]{new Vector2(640,480),new Vector2(1280,720),new Vector2(1920,1080)})
                {
                    var buttons=EvaluationGameView.ButtonRects(size.x,size.y);
                    Require(buttons.Length==4 && buttons[3].y>buttons[2].y,"Replay not bottom row");
                    Require(EvaluationGameView.AttemptSelectorRect(size.x,size.y).y==buttons[2].y,"Dropdown not beside Show All");
                }
                report.AppendLine("\nPASS: group load, ten copied results, single Attempt compatibility, sibling failure continuation, fresh Algorithm C/physics/recorder result, no overwrite, 21 lines, release-relative all replay, static Reference, completed 004/008, dropdown transition, means/Precision, group view cleanup, manual camera, four-row layout, original hashes.\nChecks do not verify pixels, physical mouse input, rendered frame rate, XR or Player build.");
                File.WriteAllText("Logs/Impact_Group_Native_Report.md",report.ToString()); Finish(null);
            }
        }
        catch(Exception error) { File.WriteAllText("Logs/Impact_Group_Native_Report.md",error.ToString()); Finish(error); }
    }
    private static int ActiveLines(ThrowEvaluationManager m)=>m.visualizer.GetComponentsInChildren<LineRenderer>().Length;
    private static string Hash(string path) { using var sha=SHA256.Create(); using var f=File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(f)); }
    private static void Require(bool condition,string reason) { if(!condition) throw new Exception("[Group Checks] "+reason); }
    private static void Finish(Exception error)
    {
        EditorApplication.update-=Check; SessionState.SetBool(Pending,false);
        if(error!=null) Debug.LogException(error); else Debug.Log("[Group Checks] PASS");
        EditorApplication.Exit(error==null?0:1);
    }
}
