using System;
using System.IO;
using System.Linq;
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
            adapter.BeginAlgorithmReplay(history, 0.25f);
            var xri = new XriBaselineReplay();
            xri.BeginThrow();
            foreach (double time in new[] { 3d, 3.05, 3.1, 3.15 })
            {
                adapter.FeedAlgorithmReplay(Row(time, true, 1), null, history, result);
                Require(!xri.TryDecide(history, out _), "XRI replay released while Grip was pressed");
            }
            var release = Row(3.2, true, 0.2f);
            adapter.FeedAlgorithmReplay(release, null, history, result);
            Require(xri.TryDecide(history, out var xriDecision)
                && xriDecision.executionType == ThrowExecutionType.OverrideState
                && xriDecision.state.position == release.worldPosition
                && Vector3.Distance(xriDecision.state.velocity, 1.6f * Vector3.right) < 0.0001f,
                "XRI replay did not use recorded pose deltas and TestMode velocity scale");
            xri.EndThrow();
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
            ValidatePhysicalVelocity(root, history);
            ThrowSessionStorageChecks.Run();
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
            iteration = 1, attempt = 0, throwMode = "Proposed", outcome = "impact",
            timestampUtc = "2026-11-06T00:00:00Z"
        };
        string recordedBallPath = Path.Combine(folder, id + "_ball.csv");
        File.WriteAllText(recordedBallPath, EvaluationCsv.BallHeader + "\n" +
            "1,1,1,0,0,2,0,0,0,0,1,0,0,0,0,0,0,0,1,0,0,0,0\n" +
            "2,2,2,1,0,0,0,0,0,0,1,0,0,0,0,0,0,0,0,1,0,0,0\n");
        foreach (string mode in new[] { "Baseline", "Proposed", "CustomAlgorithm", null })
        {
            metadata.throwMode = mode;
            File.WriteAllText(path, JsonUtility.ToJson(metadata));
            var input = loader.ResolveAttempt(folder);
            Require(input.TrialId == id && input.BallPath == recordedBallPath &&
                loader.Load(input.BallPath).Segments.Count == 1,
                "v2 recorded comparison rejected for throwMode: " + mode);
        }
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
        metadata.scenarioBlock = 2;
        File.WriteAllText(path, JsonUtility.ToJson(metadata));
        string session = Path.GetDirectoryName(folder);
        Require(EvaluationAttemptGroup.DiscoverAttempts(session, true, 2, loader).Single() == folder,
            "Legacy metadata block filter did not find the attempt");
        string nested = Path.Combine(root, "nested", metadata.sessionId, "block_002", "attempt_000");
        Directory.CreateDirectory(nested);
        File.Copy(Path.Combine(folder, id + "_controller.csv"), Path.Combine(nested, id + "_controller.csv"));
        metadata.layoutVersion = 3;
        string nestedMetadata = Path.Combine(nested, "trial_metadata.json");
        File.WriteAllText(nestedMetadata, JsonUtility.ToJson(metadata));
        Require(loader.ResolveAttempt(nested).TrialId == id &&
            EvaluationAttemptGroup.DiscoverAttempts(Path.GetDirectoryName(nested), false, 0, loader).Single() == nested &&
            EvaluationAttemptGroup.DiscoverAttempts(Directory.GetParent(nested).Parent.FullName, true, 2, loader).Single() == nested,
            "Nested attempt not recognized by session and block loading");
        metadata.scenarioBlock = 1;
        File.WriteAllText(nestedMetadata, JsonUtility.ToJson(metadata));
        ExpectFailure(() => loader.ResolveAttempt(nested), "Mismatched scenario block accepted");

        metadata.layoutVersion = 2;
        string wrongSession = Path.Combine(root, "other_session", "attempt_000");
        Directory.CreateDirectory(wrongSession);
        File.Copy(Path.Combine(folder, id + "_controller.csv"), Path.Combine(wrongSession, id + "_controller.csv"));
        File.WriteAllText(Path.Combine(wrongSession, "trial_metadata.json"), JsonUtility.ToJson(metadata));
        ExpectFailure(() => loader.ResolveAttempt(wrongSession), "v2 mismatched parent session accepted");
    }
    private static void ValidatePhysicalVelocity(GameObject root, ThrowMotionHistory history)
    {
        var physical = root.AddComponent<PhysicalThrowAlgorithm>();
        root.transform.rotation = Quaternion.Euler(0, 180, 0);
        var fields = new SerializedObject(physical);
        var sample = new ThrowMotionSample
        {
            time = 1, handRotation = Quaternion.identity, ballRotation = Quaternion.identity,
            handVelocity = Vector3.forward, handAngularVelocity = Vector3.right
        };
        foreach (bool alreadyWorld in new[] { false, true })
        {
            history.BeginReplay();
            physical.BeginThrow();
            fields.FindProperty("runtimeVelocityReference").objectReferenceValue = alreadyWorld ? null : root.transform;
            fields.ApplyModifiedPropertiesWithoutUndo();
            history.AppendReplaySample(sample);
            Require(physical.TryDecide(history, out var decision) &&
                decision.executionType == ThrowExecutionType.OverrideState &&
                Vector3.Distance(decision.state.velocity, alreadyWorld ? Vector3.forward : Vector3.back) < 0.001f &&
                Vector3.Distance(decision.state.angularVelocity, alreadyWorld ? Vector3.right : Vector3.left) < 0.001f,
                "Physical did not distinguish XR and world velocity");
            history.End();
        }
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
