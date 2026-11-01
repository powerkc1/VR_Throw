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
using UnityEngine.SceneManagement;

// Never writes into research output folders. All simulations use the unchanged Scene
// settings and existing Algorithm C; diagnostics and temporary CSVs stay in this fixture.
public static class FloorImpactAuditChecks
{
    private const string Pending = "FloorImpactAudit.Pending";
    private const string Report = "Floor_Impact_Native_Audit.md";
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly StringBuilder report = new();
    private static int ticks;
    private static double deadline;

    public static void Run()
    {
        string capture = PhysicsSignature(EditorSceneManager.OpenScene("Assets/Scenes/TestMode.unity"));
        string evaluation = PhysicsSignature(EditorSceneManager.OpenScene(ThrowEvaluationSceneBuilder.ScenePath));
        File.WriteAllText(Report, "# Floor impact native audit\n\nCapture physics:\n```\n" + capture + "\n```\nEvaluation physics:\n```\n" + evaluation + "\n```\n");
        Require(capture == evaluation, "Capture/Evaluation collider or Rigidbody settings differ");
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    private static string PhysicsSignature(Scene scene)
    {
        var text = new StringBuilder();
        text.AppendLine($"step={Time.fixedDeltaTime:R}, gravity={Physics.gravity}, queriesHitBackfaces={Physics.queriesHitBackfaces}");
        var ball = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<ThrowBall>(true)).Single();
        var objects = new List<GameObject> { ball.gameObject };
        objects.AddRange(scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Collider>(true))
            .Where(c => c.gameObject.name == "Plane" || c.gameObject.name == "Cube").Select(c => c.gameObject));
        foreach (var o in objects.OrderBy(o => o.name))
        {
            text.AppendLine($"{o.name}: world={o.transform.position:F6}, rotation={o.transform.rotation:F6}, scale={o.transform.lossyScale:F6}, layer={o.layer}");
            foreach (var c in o.GetComponentsInChildren<Collider>(true))
            {
                text.AppendLine($" {c.GetType().Name}: enabled={c.enabled}, trigger={c.isTrigger}, contactOffset={c.contactOffset:R}, material={c.sharedMaterial?.name}, include={c.includeLayers.value}, exclude={c.excludeLayers.value}, priority={c.layerOverridePriority}");
                if (c is SphereCollider s) text.AppendLine($" radius={s.radius:R}, center={s.center:F6}, scale={s.transform.lossyScale:F6}");
                if (c is MeshCollider m) text.AppendLine($" mesh={m.sharedMesh?.name}, bounds={m.bounds}, convex={m.convex}, cooking={m.cookingOptions}");
                if (c is BoxCollider b) text.AppendLine($" size={b.size:F6}, center={b.center:F6}");
            }
            var rb = o.GetComponent<Rigidbody>();
            if (rb != null) text.AppendLine($" rb: mass={rb.mass:R}, damping={rb.linearDamping:R}/{rb.angularDamping:R}, gravity={rb.useGravity}, kinematic={rb.isKinematic}, collisions={rb.detectCollisions}, ccd={rb.collisionDetectionMode}, interpolation={rb.interpolation}, constraints={rb.constraints}, solver={rb.solverIterations}/{rb.solverVelocityIterations}, maxAngular={rb.maxAngularVelocity:R}, maxDepenetration={rb.maxDepenetrationVelocity:R}, sleep={rb.sleepThreshold:R}");
        }
        return text.ToString();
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
        if (EditorApplication.timeSinceStartup > deadline) { Finish(new Exception("Audit timeout")); return; }
        if (!Application.isPlaying || ++ticks < 5) return;
        try
        {
            var manager = UnityEngine.Object.FindFirstObjectByType<ThrowEvaluationManager>();
            if (manager != null && manager.Baseline == null) manager.LoadBaseline();
            Require(manager?.Baseline != null, "Scene failed to initialize");
            ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(manager);
            ThrowEvaluationPlayModeChecks.ValidateBallPlayback();
            ThrowEvaluationPlayModeChecks.ValidateOutcomePresentation(manager);
            var protectedFiles = Directory.GetFiles(Path.Combine(Application.persistentDataPath, "ThrowTelemetry"), "*", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Path.Combine(Application.persistentDataPath, "ProposedTelemetry"))).ToDictionary(p => p, Hash);
            var probe = manager.ball.gameObject.AddComponent<FloorImpactProbe>();
            var floor = manager.physicsEnvironment.Select(o => o.GetComponent<MeshCollider>()).Single(c => c != null);
            var physics = manager.ball.gameObject.scene.GetPhysicsScene();
            float step = (float)Field(manager, "captureStep");
            float radius = manager.ball.GetComponentInChildren<SphereCollider>().bounds.extents.x;
            Require(!Physics.GetIgnoreLayerCollision(manager.ball.gameObject.layer, floor.gameObject.layer), "Ball/Floor layers ignore each other");
            string tempOutput = Path.GetFullPath(Path.Combine("FA", Guid.NewGuid().ToString("N").Substring(0, 8)));
            SetField(manager, "replayOutputDirectoryOverride", tempOutput);
            report.AppendLine("\n|Attempt|CSV impacts|Independent Floor Enter/Stay|Center crossing and swept Floor hit|Preserved result reproduced|\n|---|---:|---|---|---|");
            var folders = Directory.GetDirectories(Path.Combine(Application.persistentDataPath, "ThrowTelemetry")).OrderBy(p => p).ToArray();
            Require(folders.Length == 10, "Expected 10 Attempts");
            for (int index = 0; index < folders.Length; index++)
            {
                probe.ResetCounts();
                manager.attemptFolderPath = folders[index];
                manager.RunProposed();
                Require(manager.Running, manager.Status);
                string id = new DirectoryInfo(folders[index]).Name;
                var original = manager.ballLoader.Load(Path.Combine(Application.persistentDataPath, "ProposedTelemetry", id + "_proposed_ball.csv"));
                var launch = original.Samples.First(s => s.releaseEvent);
                Advance(manager, launch.time);
                Require((bool)Field(manager, "released"), "Launch not reached");
                string crossing = "none before recorded impact";
                while (manager.Running)
                {
                    var before = manager.ball.Rigidbody.position;
                    double next = (double)Field(manager, "nextPhysicsTime");
                    Advance(manager, next);
                    var after = manager.ball.Rigidbody.position;
                    if (before.y >= floor.transform.position.y && after.y < floor.transform.position.y)
                    {
                        Vector3 delta = after - before;
                        bool hit = physics.SphereCast(before, radius, delta.normalized, out RaycastHit sweep, delta.magnitude, 1 << floor.gameObject.layer, QueryTriggerInteraction.Ignore);
                        crossing = FormattableString.Invariant($"t={next:R}; before={before:F6}; after={after:F6}; radius={radius:R}; step={step:R}; sweep={hit}; collider={sweep.collider?.name}; contact={sweep.point:F6}; normal={sweep.normal:F6}; bounds={floor.bounds}; recording={manager.ballRecorder.IsRecording}");
                        Require(hit && sweep.collider == floor && floor.bounds.min.x <= sweep.point.x && sweep.point.x <= floor.bounds.max.x
                            && floor.bounds.min.z <= sweep.point.z && sweep.point.z <= floor.bounds.max.z, "Crossing is outside Floor or sweep misses Floor");
                    }
                }
                Require(manager.ProposedRun.outcome == ProposedReplayOutcome.Success, manager.Status);
                // Physics/recorder audit uses raw CSV, independently of the outcome fallback.
                var actual = manager.ballLoader.Load(manager.ProposedRun.outputPath);
                Require(actual.Samples.Count == original.Samples.Count, "Sample count differs from saved result");
                for (int i = 0; i < actual.Samples.Count; i++)
                    Require(Vector3.Distance(actual.Samples[i].position, original.Samples[i].position) < 0.0001f, "Physics reproduction differs from saved CSV");
                int impacts = actual.Samples.Count(s => s.impactEvent);
                bool incomplete = index == 3 || index == 7;
                Require(impacts == (incomplete ? 0 : 1), "Unexpected impact count");
                Require(incomplete ? probe.floorEnters == 0 && probe.floorStays == 0 : probe.floorEnters == 1, "Independent callbacks disagree with CSV");
                manager.ShowAll();
                var root = manager.visualizer.transform.Find("Proposed Flight 1");
                Require(root != null && root.gameObject.activeInHierarchy, "Proposed flight hidden");
                var line = root.GetComponent<LineRenderer>();
                var segment = manager.Proposed.Segments.Single();
                Require(line.positionCount == segment.Samples.Count && line.GetPosition(line.positionCount - 1) == segment.Samples.Last().position, "Recorded path truncated/altered");
                var impactMarker = root.Find("Impact");
                Require(root.Find("Release").gameObject.activeInHierarchy
                    && impactMarker != null && impactMarker.gameObject.activeInHierarchy, "Release/impact visibility wrong");
                Require(line.textureMode == LineTextureMode.Stretch, "Completed outcome must use solid style");
                Require((manager.Proposed.EstimatedImpactDetails != null) == incomplete,"Estimation provenance mismatch");
                manager.PlaybackResults();
                manager.visualizer.SetVisibleTime(launch.time + step * 2.5);
                Require(line.positionCount > 1 && line.positionCount < segment.Samples.Count, "Playback not progressive");
                Require(manager.visualizer.transform.Find("Proposed Playback Ball").gameObject.activeInHierarchy, "Moving playback ball missing");
                manager.ShowAll();
                Require(!manager.visualizer.transform.Find("Proposed Playback Ball").gameObject.activeInHierarchy, "Show All leaves moving ball visible");
                foreach (EvaluationViewMode mode in Enum.GetValues(typeof(EvaluationViewMode))) manager.SetViewMode(mode);
                manager.SetViewMode(EvaluationViewMode.Side);
                if (incomplete)
                {
                    Require(manager.evaluationCamera.orthographicSize < 20, "Default framing changed to deep underground");
                    manager.frameIncompleteTrajectory = true;
                    manager.SetViewMode(EvaluationViewMode.Side);
                    Vector3 releaseViewport = manager.evaluationCamera.WorldToViewportPoint(segment.Release.position);
                    Require(releaseViewport.x >= 0 && releaseViewport.x <= 1 && releaseViewport.y >= 0 && releaseViewport.y <= 1
                        && releaseViewport.z > manager.evaluationCamera.nearClipPlane && releaseViewport.z < manager.evaluationCamera.farClipPlane,
                        "Full incomplete release outside optional framing");
                    Vector3 viewport = manager.evaluationCamera.WorldToViewportPoint(segment.Samples.Last().position);
                    Require(viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1
                        && viewport.z > manager.evaluationCamera.nearClipPlane && viewport.z < manager.evaluationCamera.farClipPlane,
                        "Full incomplete endpoint outside optional framing");
                    manager.frameIncompleteTrajectory = false;
                    manager.SetViewMode(EvaluationViewMode.Side);
                }
                report.AppendLine($"|{index + 1:000}|{impacts}|{probe.floorEnters}/{probe.floorStays}|{crossing}|all sample positions within 0.1mm|");
            }
            foreach (var file in protectedFiles) Require(Hash(file.Key) == file.Value, "Protected file changed: " + file.Key);
            manager.attemptFolderPath = "";
            manager.LoadBaseline();
            ThrowEvaluationPlayModeChecks.ValidateCameraPresentation(manager);
            ThrowEvaluationPlayModeChecks.ValidateOutcomePresentation(manager);
            report.AppendLine("\nPASS: all 10 native Play Mode runs; unchanged physics; independent callbacks; sphere sweep; protected file hashes; incomplete/full/progressive display; complete marker regression; camera and UI geometry. Headless pixels, hardware XR and manual Game clicks remain unverified.");
            File.AppendAllText(Report, report.ToString());
            Finish(null);
        }
        catch (Exception e) { Finish(e); }
    }

    private static object Field(object o, string name) => o.GetType().GetField(name, Private).GetValue(o);
    private static void SetField(object o, string name, object value) => o.GetType().GetField(name, Private).SetValue(o, value);
    private static void Advance(ThrowEvaluationManager m, double t) => typeof(ThrowEvaluationManager).GetMethod("ProcessUntil", Private).Invoke(m, new object[] { t });
    private static string Hash(string path) { using var sha = SHA256.Create(); using var stream = File.OpenRead(path); return BitConverter.ToString(sha.ComputeHash(stream)); }
    private static void Require(bool ok, string reason) { if (!ok) throw new Exception("[Floor Audit] " + reason); }
    private static void Finish(Exception error)
    {
        EditorApplication.update -= Check;
        SessionState.SetBool(Pending, false);
        if (error != null) { File.AppendAllText(Report, report + "\nFAILED: " + error); Debug.LogException(error); }
        else Debug.Log("[Floor Audit] PASS");
        EditorApplication.Exit(error == null ? 0 : 1);
    }
}
