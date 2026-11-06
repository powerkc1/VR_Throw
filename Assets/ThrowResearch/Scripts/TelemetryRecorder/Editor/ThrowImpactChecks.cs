using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Uses copies of the actual capture ball/floor. Does not rebuild or save the user's TestMode scene.
public static class ThrowImpactChecks
{
    private const string Pending = "ThrowResearch.ImpactChecks";
    private const string SourcePath = "Assets/Scenes/TestMode.unity";
    private static int stage, testCase, releaseFrame, steps;
    private static double deadline;
    private static string output;
    private static ThrowBall ball;
    private static BallTelemetryRecorder recorder;
    private static Collider ballCollider, floorCollider;
    private static CharacterController character;
    private static XRDirectInteractor interactor;
    private static PhysicsScene physics;
    private static float floorY;

    [MenuItem("Throw Research/Validate Ball Floor Impact")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before validation.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty) throw new InvalidOperationException("Save open scenes before validation.");
        Directory.CreateDirectory("Logs");
        File.WriteAllText("Logs/ThrowImpactChecks.result.txt", "RUNNING");
        SessionState.SetString(Pending + ".source", Hash(SourcePath));
        var source = EditorSceneManager.OpenScene(SourcePath);
        var roots = source.GetRootGameObjects();
        var sourceBall = roots.Single(r => r.name == "Ball");
        Require(sourceBall.GetComponent<Rigidbody>().collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic, "TestMode ball must use Continuous Dynamic.");
        var fixture = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(fixture);
        var copy = UnityEngine.Object.Instantiate(sourceBall); copy.name = "Impact Check Ball";
        var logger = copy.GetComponent<BaselineBallLogger>(); if (logger != null) UnityEngine.Object.DestroyImmediate(logger);
        var recordSettings = new SerializedObject(copy.GetComponent<BallTelemetryRecorder>());
        recordSettings.FindProperty("trialManager").objectReferenceValue = null;
        recordSettings.ApplyModifiedPropertiesWithoutUndo();
        var floor = UnityEngine.Object.Instantiate(roots.Single(r => r.name == "Plane")); floor.name = "Impact Check Floor";
        var interactionManager = new GameObject("Impact Check XRI Manager").AddComponent<XRInteractionManager>();
        copy.GetComponent<XRGrabInteractable>().interactionManager = interactionManager;
        var rig = new GameObject("Impact Check Character");
        var capsule = rig.AddComponent<CharacterController>(); capsule.height = 2; capsule.radius = 0.5f; capsule.center = Vector3.up;
        rig.transform.position = new Vector3(0, floor.transform.position.y, 0);
        var hand = new GameObject("Impact Check Hand"); hand.transform.SetParent(rig.transform, false);
        var trigger = hand.AddComponent<SphereCollider>(); trigger.isTrigger = true; trigger.radius = 0.2f;
        var direct = hand.AddComponent<XRDirectInteractor>(); direct.interactionManager = interactionManager;
        direct.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.Unused;
        EditorSceneManager.CloseScene(source, true);
        Directory.CreateDirectory("Temp/ImpactChecks");
        EditorSceneManager.SaveScene(fixture, "Temp/ImpactChecks/Fixture.unity");
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 45;
        EditorApplication.update += Tick;
    }
    private static void Tick()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Complete(new Exception("Impact check timeout at case " + testCase + ", stage " + stage)); return; }
        if (!Application.isPlaying) return;
        try
        {
            if (stage == 0)
            {
                ball = UnityEngine.Object.FindFirstObjectByType<ThrowBall>();
                if (ball == null) return;
                recorder = ball.GetComponent<BallTelemetryRecorder>(); ballCollider = ball.GetComponentInChildren<SphereCollider>();
                floorCollider = GameObject.Find("Impact Check Floor").GetComponent<Collider>();
                character = UnityEngine.Object.FindFirstObjectByType<CharacterController>();
                interactor = UnityEngine.Object.FindFirstObjectByType<XRDirectInteractor>();
                var local = SceneManager.CreateScene("Impact Check Physics", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects()) SceneManager.MoveGameObjectToScene(root, local);
                physics = local.GetPhysicsScene();
                floorY = floorCollider.bounds.max.y;
                output = Path.GetFullPath("Temp/ImpactChecks/Results_" + Guid.NewGuid().ToString("N"));
                stage = 1;
            }
            else if (stage == 1)
            {
                steps = 0;
                if (testCase == 0 || testCase == 4) { StartPhysicsCase(); stage = 3; return; }
                ball.Rigidbody.isKinematic = false;
                ball.Rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                interactor.transform.position = new Vector3(0.1f, floorY + 0.6f, 0);
                PoseBall(interactor.transform.position, Vector3.zero);
                ball.PrepareManagedGrab();
                interactor.StartManualInteraction((IXRSelectInteractable)ball.GrabInteractable);
                Require(ball.IsHeld && Physics.GetIgnoreCollision(ballCollider, character), "XRI character collision exclusion was not established.");
                Require(!Physics.GetIgnoreCollision(ballCollider, floorCollider), "Character exclusion incorrectly excludes Floor.");
                ball.ExecuteThrow(interactor, ThrowDecision.XriNative());
                releaseFrame = Time.frameCount;
                stage = 2;
            }
            else if (stage == 2 && Time.frameCount > releaseFrame + 1)
            {
                Require(!ball.IsHeld && !ball.Rigidbody.isKinematic && ball.Rigidbody.collisionDetectionMode == CollisionDetectionMode.ContinuousDynamic,
                    "Native XRI detach failed to preserve dynamic continuous collision detection.");
                StartPhysicsCase(); stage = 3;
            }
            else if (stage == 3)
            {
                physics.Simulate(0.02f);
                steps++;
                if (testCase == 0)
                {
                    Require(ball.Rigidbody.position.y < floorY - ballCollider.bounds.extents.y && recorder.IsRecording,
                        "Discrete control did not reproduce missed Floor collision.");
                    recorder.EndTrial();
                    CheckImpactCount(0);
                    Debug.Log("[Impact Checks] Reproduced: Discrete small ball crossed the actual Floor in one 0.02s step without impact.");
                    testCase++; stage = 1;
                }
                else if (!recorder.IsRecording)
                {
                    CheckImpactCount(1);
                    Require(ball.Rigidbody.position.y >= floorY - 0.01f, "Continuous collision let the ball pass below Floor.");
                    Debug.Log("[Impact Checks] PASS case " + testCase + ": " + (testCase == 4 ? "existing pre-release contact handled by Stay" : "native XRI detach, Floor impact and character exclusion"));
                    testCase++; stage = 1;
                    if (testCase == 5)
                    {
                        Require(Hash(SourcePath) == SessionState.GetString(Pending + ".source", ""), "Validation changed the user's capture scene.");
                        Debug.Log("[Impact Checks] PASS: Discrete tunneling reproduced; Continuous Dynamic near/far/repeated XRI releases hit Floor, including while character collision is ignored; existing contact after release recorded once; user's TestMode unchanged by validation.");
                        Complete(null);
                    }
                }
                else if (steps > 12) throw new Exception("Floor impact not recorded for case " + testCase);
            }
        }
        catch (Exception error) { Complete(error); }
    }
    private static void StartPhysicsCase()
    {
        ball.Rigidbody.isKinematic = false;
        ball.Rigidbody.useGravity = true;
        ball.Rigidbody.collisionDetectionMode = testCase == 0 ? CollisionDetectionMode.Discrete : CollisionDetectionMode.ContinuousDynamic;
        var position = testCase == 2 ? new Vector3(3, floorY + 0.6f, 3) : new Vector3(0.1f, floorY + 0.6f, 0);
        if (testCase == 4) position = new Vector3(3, floorY + ballCollider.bounds.extents.y * 0.95f, 3);
        PoseBall(position, testCase == 4 ? Vector3.zero : Vector3.down * 80f);
        if (testCase == 1 || testCase == 3)
            Require(Physics.GetIgnoreCollision(ballCollider, character) && !Physics.GetIgnoreCollision(ballCollider, floorCollider), "Near release must ignore only character, not Floor.");
        recorder.BeginTrial("synthetic_impact_case_" + testCase, output);
        if (testCase == 4)
        {
            // Establish real contact before the release gate opens; the next event must be Stay.
            ball.Rigidbody.useGravity = false;
            physics.Simulate(0.02f);
            Require(recorder.IsRecording, "Pre-release contact was incorrectly recorded as an impact.");
            ball.Rigidbody.WakeUp();
        }
        recorder.RecordExternalRelease();
    }
    private static void PoseBall(Vector3 position, Vector3 velocity)
    {
        ball.Rigidbody.position = position;
        ball.transform.SetPositionAndRotation(position, ball.Rigidbody.rotation);
        ball.Rigidbody.linearVelocity = velocity; ball.Rigidbody.angularVelocity = Vector3.zero;
        Physics.SyncTransforms(); ball.Rigidbody.WakeUp();
    }
    private static void CheckImpactCount(int expected)
    {
        var lines = File.ReadAllLines(recorder.LastSavedPath);
        Require(lines[0].Split(',').Length == 23 && lines.Skip(1).Count(l => l.Split(',')[19] == "1") == expected, "Incorrect schema or duplicate/missing impact.");
    }
    private static string Hash(string path) { using var sha = SHA256.Create(); return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path))); }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Complete(Exception error)
    {
        SessionState.SetBool(Pending, false); EditorApplication.update -= Tick;
        File.WriteAllText("Logs/ThrowImpactChecks.result.txt", error == null ? "PASS" : error.ToString());
        if (error != null) Debug.LogException(error);
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1); else EditorApplication.ExitPlaymode();
    }
}
