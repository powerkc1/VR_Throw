using System;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Synthetic capture-flow checks only. No evaluation scene or evaluation source is used.
public static class ThrowTrialChecks
{
    private const string Pending = "ThrowResearch.ParticipantChecks";
    private const string ScenarioChecks = "ThrowResearch.ScenarioChecks";
    private static int stage, releasedFrame, ballId;
    private static double deadline, readyAt;
    private static Vector3 ballHome;
    private static string output, firstSaved, referenceHash;
    private static ThrowTrialManager manager;
    private static ThrowController controller;
    private static ThrowBall ball;
    private static Transform syntheticHead;
    private static Vector3 headHome;
    private static bool areaRetryChecked;

    [MenuItem("Throw Research/Validate Participant Trial Flow")]
    public static void Run() => RunCore(true);

    // Storage regression entry point: preserve all capture scene customization and physics settings.
    public static void RunExistingScene() => RunCore(false);

    [MenuItem("Throw Research/Validate Algorithm Scenario Flow")]
    public static void RunScenario() => RunCore(false, true);

    private static void RunCore(bool configureScene, bool scenarioChecks = false)
    {
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/ParticipantTrialChecks.result.txt", "RUNNING");
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before validation.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open scenes before validation.");
        ParseChecks();
        ThrowTrialSceneSetup.RefreshGuidanceFont();
        ThrowSessionStorageChecks.Run();
        if (configureScene) ThrowTrialSceneSetup.Configure();
        else EditorSceneManager.OpenScene(ThrowTrialSceneSetup.ScenePath);
        // Configure only the unsaved validation scene, never the source scene on disk.
        var capture = UnityEngine.Object.FindFirstObjectByType<ThrowController>(FindObjectsInactive.Include);
        var captureSettings = new SerializedObject(capture);
        var baseline = captureSettings.FindProperty("baselineAlgorithmBehaviour").objectReferenceValue;
        var proposed = captureSettings.FindProperty("proposedAlgorithmBehaviour").objectReferenceValue;
        var trialSettings = new SerializedObject(UnityEngine.Object.FindFirstObjectByType<ThrowTrialManager>());
        trialSettings.FindProperty("calibrateBeforeScenario").boolValue = false;
        var plan = trialSettings.FindProperty("scenario");
        plan.arraySize = scenarioChecks ? 3 : 1;
        for (int i = 0; i < plan.arraySize; i++)
        {
            plan.GetArrayElementAtIndex(i).FindPropertyRelative("algorithm").objectReferenceValue = i == 1 ? proposed : baseline;
            plan.GetArrayElementAtIndex(i).FindPropertyRelative("repetitions").intValue = scenarioChecks ? (i == 1 ? 2 : 1) : 2;
        }
        trialSettings.ApplyModifiedPropertiesWithoutUndo();
        SessionState.SetBool(ScenarioChecks, scenarioChecks);
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    private static void ParseChecks()
    {
        const string header = "time,px,py,pz,is_held,release_event,impact_event,impact_x,impact_y,impact_z\n";
        const string valid = header + "1,0,1,0,0,1,0,0,0,0\n2,0,0.075,1,0,0,1,0,0,1\n";
        var reference = CaptureReferenceTrajectory.Parse(valid, "synthetic");
        Require(reference.Positions.Count == 2 && reference.ImpactPosition == Vector3.forward && reference.Sha256.Length == 64, "Reference position/impact/hash contract");
        foreach (string invalid in new[] { valid.Replace(",0,0,1,0,0,1", ",0,0,0,0,0,1"), valid.Replace("2,0,", "0,0,"), valid.Replace("1,0,1,0", "1,NaN,1,0"), valid + "3,0,1,0,0,1,0,0,0,0\n4,0,0,1,0,0,1,0,0,1\n" })
        {
            bool rejected = false;
            try { CaptureReferenceTrajectory.Parse(invalid, "synthetic-invalid"); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "Invalid/incomplete/multiple Reference accepted");
        }
        Debug.Log("[Participant Checks] PASS reference parser: complete flight, real impact, finite coordinates, ordered time, single flight and content identity.");
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 90;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Complete(new Exception("Trial flow timeout, stage " + stage)); return; }
        if (!Application.isPlaying) return;
        try
        {
            if (manager == null) manager = UnityEngine.Object.FindFirstObjectByType<ThrowTrialManager>();
            if (manager == null) return;
            if (manager.Stage == ThrowTrialStage.Error) throw new Exception("Participant manager entered Error.");
            if (stage == 0 && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                // The XRI sample hides controller objects when no XR hardware is tracked.
                foreach (var component in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (component.GetType().Name == "XRInputModalityManager") component.enabled = false;
                controller = UnityEngine.Object.FindFirstObjectByType<ThrowController>(FindObjectsInactive.Include);
                for (Transform parent = controller.transform; parent != null; parent = parent.parent) parent.gameObject.SetActive(true);
                ball = controller.Ball;
                syntheticHead = new GameObject("Synthetic participant head").transform;
                headHome = ((Transform)manager.GetType().GetField("participantAreaCenter", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(manager)).position + Vector3.up * 1.6f;
                syntheticHead.position = headHome;
                Set(manager, "participantHead", syntheticHead);
                Require(ball.Rigidbody.constraints == RigidbodyConstraints.FreezeAll && !ball.Rigidbody.useGravity, "Waiting ball is not locked");
                var cube = GameObject.Find("Cube").GetComponent<Rigidbody>();
                Require(cube.isKinematic && !cube.useGravity && cube.constraints == RigidbodyConstraints.FreezeAll, "Cube is not fixed");
                Require(controller.transform.root.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.NearFarInteractor>(true).All(i => !i.enableFarCasting), "Far grab still enabled");
                var providers = controller.transform.root.GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(true);
                Require(providers.Where(p => p is not UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning.SnapTurnProvider && p is not UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning.ContinuousTurnProvider).All(p => !p.enabled), "Translation locomotion still enabled");
                Require(providers.OfType<UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning.SnapTurnProvider>().Any(p => p.isActiveAndEnabled), "Snap turning was blocked");
                var rig = controller.transform.root;
                Vector3 nearest = cube.GetComponent<Collider>().ClosestPoint(new Vector3(rig.position.x, cube.position.y, rig.position.z));
                Require(Mathf.Abs(Vector3.Dot(nearest - rig.position, rig.forward) - 0.5f) < 0.01f, "Box nearest edge must be 50 cm in front of spawn");
                Require(Vector3.Dot(ball.transform.position - rig.position, rig.forward) < 0.6f, "Starting ball is too far forward to reach");
                controller.Interactor.transform.position = ball.transform.position + Vector3.right * 3f;
                Require(!manager.Process(controller.Interactor, ball.GrabInteractable), "Far grab passed select filter");
                syntheticHead.position = headHome + Vector3.right * 3f;
                controller.Interactor.transform.position = ball.transform.position;
                Require(!manager.Process(controller.Interactor, ball.GrabInteractable), "Out-of-area grab allowed");
                syntheticHead.position = headHome;
                // No controller hardware: use real XRI selection events and a synthetic drop, not a research throw.
                output = Path.GetFullPath("Temp/ParticipantChecks/" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(output);
                Set(manager, "validationOutputRoot", output);
                Set(manager, "nextTrialDelay", 0.15f);
                Set(manager, "repetitionCount", 2);
                ballId = ball.gameObject.GetInstanceID();
                ballHome = ball.transform.position;
                referenceHash = manager.Reference.Sha256;
                Require(manager.TotalRepetitions == (SessionState.GetBool(ScenarioChecks, false) ? 4 : 2), "Scenario total incorrect");
                if (SessionState.GetBool(ScenarioChecks, false))
                {
                    Require(manager.BlockCount == 3 && controller.ActiveAlgorithmBehaviour is XriBaselineThrowAlgorithm, "First algorithm not applied");
                    // Inspector edits during a session must not mutate its running schedule.
                    var live = (System.Collections.Generic.List<ThrowScenarioBlock>)manager.GetType().GetField("scenario", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(manager);
                    live.Clear();
                }
                var reference = UnityEngine.Object.FindFirstObjectByType<TrialReferenceDisplay>();
                Require(reference.GetComponentsInChildren<Collider>(true).Length == 0 && reference.GetComponentsInChildren<Rigidbody>(true).Length == 0, "Reference markers affect physics");
                Require(reference.GetComponentInChildren<LineRenderer>().positionCount == manager.Reference.Positions.Count, "Reference path not displayed");
                Require(Mathf.Abs(reference.DisplayGroundPoint.y - GameObject.Find("Plane").transform.position.y) < 0.001f, "Decorative impact markers are floating above the actual Floor");
                Require(!manager.TryArmRecording() && !manager.TrialActive, "A must not arm before grabbing");
                SavePreview();
                Grab();
                var history = (ThrowMotionHistory)controller.GetType().GetField("motionHistory", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(controller);
                Require(history.HasSamples, "Controller grab listener did not initialize motion history");
                controller.enabled = false;
                Require(manager.Stage == ThrowTrialStage.WaitingForRecording, "Grab did not update instructions");
                CheckGlyphs();
                controller.Interactor.EndManualInteraction();
                Require(manager.Stage == ThrowTrialStage.Cooldown && manager.CompletedTrials == 0, "Unarmed throw was counted");
                stage = 1;
            }
            else if (stage == 1 && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                Require(ball.gameObject.GetInstanceID() == ballId && Vector3.Distance(ball.transform.position, ballHome) < 0.01f, "Ball not restored after unarmed release");
                Require(areaRetryChecked || Directory.GetFiles(output, "*.csv", SearchOption.AllDirectories).Length == 0, "Unarmed throw wrote a CSV");
                Grab();
                syntheticHead.position = headHome + Vector3.right * 3f;
                Require(!manager.TryArmRecording(), "Out-of-area arm allowed");
                syntheticHead.position = headHome;
                Require(manager.TryArmRecording(), "A did not start capture while held");
                if (SessionState.GetBool(ScenarioChecks, false) && !areaRetryChecked)
                {
                    syntheticHead.position = headHome + Vector3.right * 3f;
                    stage = 20;
                    return;
                }
                Require(!manager.TryArmRecording() && manager.TrialActive, "Repeated A stopped or duplicated capture");
                CheckGlyphs();
                readyAt = EditorApplication.timeSinceStartup + 0.1;
                stage = 2;
            }
            else if (stage == 2 && EditorApplication.timeSinceStartup >= readyAt)
            {
                ball.ExecuteThrow(controller.Interactor, ThrowDecision.XriNative());
                Require(manager.Stage == ThrowTrialStage.InFlight, "Native detach did not enter flight");
                Require(!manager.Process(controller.Interactor, ball.GrabInteractable), "Regrab allowed during flight");
                releasedFrame = Time.frameCount;
                stage = 3;
            }
            else if (stage == 3 && Time.frameCount > releasedFrame + 1)
            {
                Require(!ball.Rigidbody.isKinematic && ball.Rigidbody.useGravity && ball.Rigidbody.constraints == RigidbodyConstraints.None, "Waiting lock leaked into native flight");
                SyntheticDrop(1.3f);
                stage = 4;
            }
            else if (stage == 4 && manager.Stage == ThrowTrialStage.Cooldown)
            {
                Require(manager.CompletedTrials == 1, "Actual floor impact did not complete trial");
                firstSaved = manager.LastOutputFolder;
                ValidateOutput(firstSaved, "impact", true);
                CheckGlyphs();
                stage = 5;
            }
            else if (stage == 5 && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                if (SessionState.GetBool(ScenarioChecks, false))
                    Require(manager.CurrentBlockIndex == 1 && manager.CompletedInBlock == 0 && controller.ActiveAlgorithmBehaviour.GetType().Name == "TestBacktrackThrowAlgorithm", "Did not switch A to B");
                Require(ball.gameObject.GetInstanceID() == ballId && !ball.Rigidbody.isKinematic && Vector3.Distance(ball.transform.position, ballHome) < 0.01f, "Repeat did not restore the same dynamic Ball");
                Require(manager.Reference.Sha256 == referenceHash, "Reference changed between iterations");
                Set(manager, "maxFlightSeconds", 0.2f);
                Grab(); manager.TryArmRecording();
                readyAt = EditorApplication.timeSinceStartup + 0.1;
                stage = 6;
            }
            else if (stage == 6 && EditorApplication.timeSinceStartup >= readyAt)
            {
                ball.ExecuteThrow(controller.Interactor, ThrowDecision.XriNative());
                releasedFrame = Time.frameCount;
                stage = 7;
            }
            else if (stage == 7 && Time.frameCount > releasedFrame + 1)
            {
                SyntheticDrop(10f);
                stage = 8;
            }
            else if (stage == 8 && manager.Stage == ThrowTrialStage.Cooldown)
            {
                Require(manager.CompletedTrials == 1 && manager.CurrentIteration == 2, "Timeout counted as completed trial");
                ValidateOutput(manager.LastOutputFolder, "flight_timeout", false);
                Require(Directory.Exists(firstSaved), "Earlier trial overwritten");
                stage = 9;
            }
            else if (stage == 9 && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                Set(manager, "maxFlightSeconds", 10f);
                Grab(); manager.TryArmRecording();
                readyAt = EditorApplication.timeSinceStartup + 0.1;
                stage = 10;
            }
            else if (stage == 10 && EditorApplication.timeSinceStartup >= readyAt)
            {
                ball.ExecuteThrow(controller.Interactor, ThrowDecision.XriNative());
                releasedFrame = Time.frameCount;
                stage = 11;
            }
            else if (stage == 11 && Time.frameCount > releasedFrame + 1) { SyntheticDrop(1.3f); stage = 12; }
            else if (stage == 12 && SessionState.GetBool(ScenarioChecks, false) && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                ValidateOutput(manager.LastOutputFolder, "impact", true);
                Require(manager.CompletedTrials == 2 && manager.CurrentBlockIndex == 1 && manager.CompletedInBlock == 1, "B repeat advanced too early");
                Require(controller.ActiveAlgorithmBehaviour.GetType().Name == "TestBacktrackThrowAlgorithm", "B algorithm not retained");
                Grab(); manager.TryArmRecording();
                readyAt = EditorApplication.timeSinceStartup + 0.1;
                stage = 13;
            }
            else if ((stage == 13 || stage == 17) && EditorApplication.timeSinceStartup >= readyAt)
            {
                // Exercise the state-override detach on B, native detach on A.
                var decision = stage == 13 ? ThrowDecision.Override(new ThrowState { position = ball.transform.position, rotation = ball.transform.rotation, velocity = Vector3.zero, angularVelocity = Vector3.zero }) : ThrowDecision.XriNative();
                ball.ExecuteThrow(controller.Interactor, decision);
                releasedFrame = Time.frameCount;
                stage++;
            }
            else if ((stage == 14 || stage == 18) && Time.frameCount > releasedFrame + 1)
            {
                SyntheticDrop(1.3f); stage++;
            }
            else if (stage == 15 && manager.Stage == ThrowTrialStage.WaitingForGrab)
            {
                ValidateOutput(manager.LastOutputFolder, "impact", true);
                Require(manager.CompletedTrials == 3 && manager.CurrentBlockIndex == 2 && manager.CompletedInBlock == 0 && controller.ActiveAlgorithmBehaviour is XriBaselineThrowAlgorithm, "Repeated A block not applied after B's two trials");
                Grab(); manager.TryArmRecording(); readyAt = EditorApplication.timeSinceStartup + 0.1; stage = 17;
            }
            else if ((stage == 12 || stage == 19) && manager.Stage == ThrowTrialStage.Completed)
            {
                ValidateOutput(manager.LastOutputFolder, "impact", true);
                int successful = SessionState.GetBool(ScenarioChecks, false) ? 4 : 2;
                int attempts = successful + 1 + (areaRetryChecked ? 1 : 0);
                Require(manager.CompletedTrials == successful && !manager.TrialActive && !manager.TryArmRecording(), "Session did not stop at repetition limit");
                Require(!manager.Process(controller.Interactor, ball.GrabInteractable), "Completed session still allows grab");
                Require(Directory.GetFiles(output, "*_controller.csv", SearchOption.AllDirectories).Length == attempts && Directory.GetFiles(output, "*_ball.csv", SearchOption.AllDirectories).Length == attempts, "Missing paired trial outputs");
                string[] sessions = Directory.GetDirectories(Path.Combine(output, "Trials"));
                Require(sessions.Length == 1, "One session was split into multiple folders");
                Require(Directory.GetDirectories(sessions[0], "attempt_*", SearchOption.AllDirectories).Select(Path.GetFileName).OrderBy(p => p).SequenceEqual(Enumerable.Range(0, attempts).Select(i => $"attempt_{i:D3}")), "Attempts must be nested and zero-based, including timeout retries");
                Require(File.Exists(Path.Combine(sessions[0], "session.json")), "Session manifest missing");
                Require(File.ReadAllText(Path.Combine(sessions[0], "scenario.json")).Contains("\"totalRepetitions\": " + successful), "Scenario snapshot missing");
                if (SessionState.GetBool(ScenarioChecks, false))
                {
                    int[] blocks = { 1, 1, 2, 2, 2, 3 };
                    int[] iterations = { 1, 1, 1, 1, 2, 1 };
                    for (int i = 0; i < attempts; i++)
                    {
                        string metadata = File.ReadAllText(Path.Combine(sessions[0], ThrowCsvStorage.ScenarioBlockName(blocks[i]), $"attempt_{i:D3}", "trial_metadata.json"));
                        Require(metadata.Contains("\"scenarioBlock\": " + blocks[i]) && metadata.Contains("\"blockIteration\": " + iterations[i]), "Wrong block metadata on attempt " + i);
                    }
                    Debug.Log("[Scenario Checks] PASS A x1 -> B x2 -> A x1, timeout retry, native/override detach, immutable schedule, global attempt indexing and per-block metadata.");
                }
                CheckGlyphs();
                Debug.Log("[Participant Checks] PASS flow: physical-free reference, Korean guidance, real XRI grab/release, arm gating, repeated A, unarmed retry, actual floor termination, paired CSV+reference metadata, timeout retry, same-ball reset, fixed reference and repetition limit. Synthetic drops only under Temp.");
                Complete(null);
            }
            else if (stage == 20 && manager.Stage == ThrowTrialStage.Cooldown)
            {
                Require(manager.CompletedTrials == 0 && !manager.TrialActive, "Out-of-area attempt counted or recording continued");
                Require(File.ReadAllText(Path.Combine(manager.LastOutputFolder, "trial_metadata.json")).Contains("\"outcome\": \"out_of_bounds\""), "Boundary interruption not saved");
                CheckGlyphs();
                syntheticHead.position = headHome;
                areaRetryChecked = true;
                stage = 1;
            }
        }
        catch (Exception error) { Complete(error); }
    }
    private static void Grab()
    {
        controller.Interactor.transform.position = ball.transform.position;
        ball.PrepareManagedGrab();
        controller.Interactor.StartManualInteraction((IXRSelectInteractable)ball.GrabInteractable);
        Require(ball.IsHeld, "Synthetic XRI manual grab failed");
    }
    private static void SyntheticDrop(float height)
    {
        ball.Rigidbody.isKinematic = false;
        ball.Rigidbody.position = new Vector3(ballHome.x + 2, height, ballHome.z);
        ball.Rigidbody.linearVelocity = Vector3.zero;
        ball.Rigidbody.angularVelocity = Vector3.zero;
        ball.transform.SetPositionAndRotation(ball.Rigidbody.position, ball.Rigidbody.rotation);
        Physics.SyncTransforms();
    }
    private static void ValidateOutput(string folder, string outcome, bool impact)
    {
        string controllerCsv = Directory.GetFiles(folder, "*_controller.csv").Single();
        string ballCsv = Directory.GetFiles(folder, "*_ball.csv").Single();
        Require(Path.GetFileName(controllerCsv).Replace("_controller.csv", "") == Path.GetFileName(ballCsv).Replace("_ball.csv", ""), "Trial IDs differ");
        Require(File.ReadLines(controllerCsv).First().Split(',').Length == 42 && File.ReadLines(ballCsv).First().Split(',').Length == 23, "Capture schema changed");
        var rows = File.ReadAllLines(ballCsv).Skip(1).Select(r => r.Split(',')).ToArray();
        Require(rows.Any(r => r[17] == "1") && rows.Any(r => r[17] == "0"), "Held-to-flight rows missing");
        Require(rows.Count(r => r[19] == "1") == (impact ? 1 : 0), "Incorrect impact event count");
        Require(File.ReadAllText(Path.Combine(folder, "trial_metadata.json")).Contains("\"outcome\": \"" + outcome + "\"") && File.ReadAllText(Path.Combine(folder, "trial_metadata.json")).Contains(referenceHash), "Reference/outcome metadata missing");
        int attempt = int.Parse(Path.GetFileName(folder).Substring("attempt_".Length));
        string session = Directory.GetParent(folder).Parent.Name;
        string metadata = File.ReadAllText(Path.Combine(folder, "trial_metadata.json"));
        Require(metadata.Contains("\"attempt\": " + attempt) && metadata.Contains("\"sessionId\": \"" + session + "\"") && metadata.Contains("\"layoutVersion\": 3"), "Metadata does not agree with session/attempt directories");
    }
    private static void CheckGlyphs()
    {
        var guidance = UnityEngine.Object.FindFirstObjectByType<TrialParticipantGuidance>();
        var text = guidance.GetComponentInChildren<TMP_Text>();
        foreach (char character in guidance.CurrentMessage)
            if (!char.IsWhiteSpace(character)) Require(text.font.HasCharacter(character), "Missing Korean guide glyph: " + character);
    }
    private static void SavePreview()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var observer = new GameObject("Validation observer").AddComponent<Camera>();
        var guideObject = UnityEngine.Object.FindFirstObjectByType<TrialParticipantGuidance>();
        var head = (Transform)guideObject.GetType().GetField("head", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(guideObject);
        observer.transform.position = new Vector3(head.position.x, 1.6f, head.position.z);
        observer.transform.LookAt(new Vector3(ballHome.x, 1.35f, ballHome.z - 3f));
        observer.fieldOfView = 90;
        var target = new RenderTexture(1440, 1000, 24);
        var texture = new Texture2D(1440, 1000, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var guidance = UnityEngine.Object.FindFirstObjectByType<TrialParticipantGuidance>();
        var originalRotation = guidance.transform.rotation;
        try
        {
            guidance.transform.rotation = Quaternion.LookRotation(guidance.transform.position - observer.transform.position);
            Canvas.ForceUpdateCanvases();
            observer.targetTexture = target; observer.Render(); RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, 1440, 1000), 0, 0); texture.Apply();
            File.WriteAllBytes("Logs/ParticipantTrialPreview.png", texture.EncodeToPNG());
        }
        finally { guidance.transform.rotation = originalRotation; RenderTexture.active = previous; observer.targetTexture = null; UnityEngine.Object.DestroyImmediate(observer.gameObject); UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(target); }
    }
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(target, value);
    private static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    private static void Complete(Exception error)
    {
        SessionState.SetBool(Pending, false); EditorApplication.update -= Tick;
        File.WriteAllText("Logs/ParticipantTrialChecks.result.txt", error == null ? "PASS" : error.ToString());
        if (error != null) Debug.LogException(error);
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1); else EditorApplication.ExitPlaymode();
    }
}
