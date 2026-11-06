using System;
using System.IO;
using UnityEditor;
using UnityEngine;

// Controller-only input checks. Fixtures live under Temp; no recorded inputs
// or research outcomes are edited by these synthetic boundary checks.
public static class EvaluationReplayInputChecks
{
    [MenuItem("Throw Research/Validate Controller Replay Inputs")]
    public static void Run()
    {
        var root = new GameObject("Controller replay input checks");
        try
        {
            var adapter = root.AddComponent<ControllerReplayAdapter>();
            var history = root.AddComponent<ThrowMotionHistory>();
            var result = new ProposedReplayResult();
            ThrowSample Row(double t, bool held, float input) => new ThrowSample
            {
                time=t, xriSelect=held, grip=input, trigger=input,
                worldPosition=new Vector3((float)t, 2, 3),
                worldRotation=Quaternion.Euler(10, 30, 20),
                headWorldRotation=Quaternion.identity,
                calculatedVelocity=Vector3.up, calculatedAngularVelocity=Vector3.right,
                runtimeVelocity=Vector3.down
            };
            adapter.BeginAlgorithmReplay(history, 0.45f);
            Require(!adapter.FeedAlgorithmReplay(Row(1, false, 0), null, history, result)
                && history.Count==0 && result.initialSkippedRows==1, "Unheld prefix was repaired");
            var first=Row(1.01, true, 1);
            Require(adapter.FeedAlgorithmReplay(first, null, history, result), "First selected Controller row was skipped");
            Require(history.Count==1 && history.Latest.ballPosition==first.worldPosition
                && history.Latest.ballRotation==first.worldRotation, "Identity attach pose was not supplied");
            var boundary=Row(1.02, false, 0);
            Require(adapter.FeedAlgorithmReplay(boundary, null, history, result) && history.Count==2,
                "Release boundary cleared history");
            Require(!boundary.xriSelect && history.Latest.grip==0 && history.Latest.handVelocity==Vector3.up,
                "Recorded input/Controller velocity changed");
            // Long after recorded selection ended: no stale Ball pose deadline.
            Require(adapter.FeedAlgorithmReplay(Row(1.22, false, 0), null, history, result)
                && history.Count==3 && history.Latest.ballPosition.x==1.22f,
                "Controller pose after recorded release unavailable");
            Require(history.Samples[0].time==1.01 && history.Samples[2].time==1.22,
                "Future sample or history reset");
            ExpectFailure(()=>adapter.FeedAlgorithmReplay(Row(1.22, false, 0),null,history,result), "Duplicate time accepted");
            adapter.EndAlgorithmReplay();
            adapter.BeginAlgorithmReplay(history, 0.45f);
            Require(history.Count==0 && !adapter.FeedAlgorithmReplay(Row(2,false,0),null,history,new ProposedReplayResult()),
                "Previous episode start leaked into new run");
            adapter.EndAlgorithmReplay(); history.End();
            var loader=root.AddComponent<BallCsvLoader>();
            string folder=Path.GetFullPath(Path.Combine("Temp","ControllerInput-"+Guid.NewGuid().ToString("N"),"fixture_trial_001_attempt_001"));
            Directory.CreateDirectory(folder);
            string id=Path.GetFileName(folder);
            File.WriteAllText(Path.Combine(folder,id+"_controller.csv"),"fixture; loader parsing is checked separately");
            File.WriteAllText(Path.Combine(folder,"trial_metadata.json"),
                "{\"sessionId\":\"fixture\",\"iteration\":1,\"attempt\":1,\"throwMode\":\"Baseline\",\"outcome\":\"impact\",\"timestampUtc\":\"2026-11-02T00:00:00Z\"}");
            Require(!File.Exists(loader.ResolveAttempt(folder).BallPath), "Controller-only Attempt not resolved");
            File.WriteAllText(Path.Combine(folder,id+"_ball.csv"),"invalid optional comparison CSV");
            Require(loader.ResolveAttempt(folder).ControllerPath.EndsWith("_controller.csv"), "Baseline parsed as required input");
            File.WriteAllText(Path.Combine(folder,"trial_metadata.json"),"{bad json");
            ExpectFailure(()=>loader.ResolveAttempt(folder), "Malformed metadata accepted");
            ValidateSessionLayout(loader, Path.GetDirectoryName(folder));
            Debug.Log("[Controller Input Checks] PASS: identity attach, initial grab, release boundary, continued unselected input, causal history, reset, Controller-only resolution and metadata validation.");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }

    public static void RunPlayMode() => AlgorithmCReplayChecks.Run();
    private static void ValidateSessionLayout(BallCsvLoader loader, string root)
    {
        string folder = Path.Combine(root, "session_v2", "attempt_000");
        Directory.CreateDirectory(folder);
        string id = "session_v2_attempt_000";
        File.WriteAllText(Path.Combine(folder, id + "_controller.csv"), "identity fixture");
        string path = Path.Combine(folder, "trial_metadata.json");
        var metadata = new EvaluationTrialMetadata
        {
            layoutVersion = 2, sessionId = "session_v2", trialId = id,
            iteration = 1, attempt = 0, throwMode = "Baseline", outcome = "impact",
            timestampUtc = "2026-11-06T00:00:00Z"
        };
        File.WriteAllText(path, JsonUtility.ToJson(metadata));
        Require(loader.ResolveAttempt(folder).TrialId == id, "v2 zero-based Attempt rejected");
        metadata.iteration = 3;
        File.WriteAllText(path, JsonUtility.ToJson(metadata));
        Require(loader.ResolveAttempt(folder).Metadata.iteration == 3, "Iteration incorrectly tied to Attempt index");
        metadata.attempt = 1;
        File.WriteAllText(path, JsonUtility.ToJson(metadata));
        ExpectFailure(() => loader.ResolveAttempt(folder), "v2 mismatched Attempt accepted");
        metadata.attempt = 0;
        metadata.trialId = "unrelated";
        File.WriteAllText(path, JsonUtility.ToJson(metadata));
        ExpectFailure(() => loader.ResolveAttempt(folder), "v2 mismatched Trial ID accepted");
        metadata.trialId = id;
        string wrongSession = Path.Combine(root, "other_session", "attempt_000");
        Directory.CreateDirectory(wrongSession);
        File.Copy(Path.Combine(folder, id + "_controller.csv"), Path.Combine(wrongSession, id + "_controller.csv"));
        File.WriteAllText(Path.Combine(wrongSession, "trial_metadata.json"), JsonUtility.ToJson(metadata));
        ExpectFailure(() => loader.ResolveAttempt(wrongSession), "v2 mismatched parent session accepted");
    }
    private static void Require(bool condition,string message)
    { if (!condition) throw new Exception("[Controller Input Checks] "+message); }
    private static void ExpectFailure(Action action,string message)
    {
        try { action(); }
        catch (Exception error) when (error is IOException || error is InvalidDataException || error is ArgumentException || error is InvalidOperationException) { return; }
        throw new Exception("[Controller Input Checks] "+message);
    }
}
