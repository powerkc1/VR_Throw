using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Runs only the generator and capture-storage checks. Synthetic output stays under Temp.
public static class TrajectoryGeneratorChecks
{
    private const string Pending = "ThrowResearch.GeneratorChecks";
    private static int stage;
    private static double deadline;
    private static string output, firstPath;
    private static Rigidbody body;
    private const string RestoreKey = "ThrowResearch.GeneratorRestore";
    [Serializable] private class SceneSnapshot { public SceneSetup[] scenes; }

    [MenuItem("Throw Research/Validate Generator and CSV Storage")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode before validation.");
        for (int i = 0; i < SceneManager.sceneCount; i++)
            if (SceneManager.GetSceneAt(i).isDirty)
                throw new InvalidOperationException("Save open scenes before validation; no scene has been changed.");
        SessionState.SetString(RestoreKey, JsonUtility.ToJson(new SceneSnapshot { scenes = EditorSceneManager.GetSceneManagerSetup() }));
        StorageChecks();
        TrajectoryGeneratorSetup.Configure();
        SessionState.SetBool(Pending, true);
        EditorApplication.EnterPlaymode();
    }

    private static void StorageChecks()
    {
        string root = Path.GetFullPath("Temp/GeneratorChecks/Storage_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "sample_controller.csv"), "controller unchanged");
        File.WriteAllText(Path.Combine(root, "sample_ball.csv"), "ball unchanged");
        File.WriteAllText(Path.Combine(root, "sample_proposed_ball.csv"), "do not move");
        File.WriteAllText(Path.Combine(root, "notes.csv"), "unknown");
        File.WriteAllText(Path.Combine(root, "sample_reference_ball.csv"), "reference unchanged");
        Require(ThrowCsvStorage.OrganizeLegacyFiles(root) == 3, "Legacy migration count");
        Require(File.ReadAllText(ThrowCsvStorage.CapturePath("sample", true, root)) == "controller unchanged", "Controller migration");
        Require(Path.GetDirectoryName(ThrowCsvStorage.CapturePath("sample", true, root)) == Path.GetDirectoryName(ThrowCsvStorage.CapturePath("sample", false, root)), "Trial pairing");
        Require(ThrowCsvStorage.ControllerFiles(root).Count() == 1, "Recursive controller discovery");
        Require(File.Exists(Path.Combine(root, "sample_proposed_ball.csv")) && File.Exists(Path.Combine(root, "notes.csv")), "Unowned files moved");
        Require(File.Exists(ThrowCsvStorage.ReferencePath("sample_reference", root)), "Reference directory");
        File.WriteAllText(Path.Combine(root, "sample_controller.csv"), "duplicate");
        Require(ThrowCsvStorage.OrganizeLegacyFiles(root) == 0 && File.ReadAllText(Path.Combine(root, "sample_controller.csv")) == "duplicate", "Conflict preservation");
        bool rejected = false;
        try { ThrowCsvStorage.WriteNew(ThrowCsvStorage.CapturePath("sample", true, root), "overwrite"); }
        catch (IOException) { rejected = true; }
        Require(rejected, "Overwrite must be refused");
        foreach (string invalid in new[] { "..", "../escape", "a/b", "a\\b" })
        {
            rejected = false;
            try { ThrowCsvStorage.TrialFolder(invalid, false, root); }
            catch (ArgumentException) { rejected = true; }
            Require(rejected, "Invalid trial directory accepted");
        }
        Debug.Log("[Generator Checks] PASS storage: trial pairing, legacy migration, recursive discovery, ownership boundaries, conflicts, no overwrite, path validation.");
    }

    [InitializeOnLoadMethod]
    private static void Register()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredEditMode || SessionState.GetBool(Pending, false)) return;
            string json = SessionState.GetString(RestoreKey, "");
            if (string.IsNullOrEmpty(json)) return;
            SessionState.EraseString(RestoreKey);
            EditorSceneManager.RestoreSceneManagerSetup(JsonUtility.FromJson<SceneSnapshot>(json).scenes);
        };
        if (!SessionState.GetBool(Pending, false)) return;
        deadline = EditorApplication.timeSinceStartup + 45;
        EditorApplication.update += Tick;
    }

    private static void Tick()
    {
        if (EditorApplication.timeSinceStartup > deadline) { Complete(new Exception("Generator check timeout")); return; }
        if (!Application.isPlaying) return;
        try
        {
            var launcher = UnityEngine.Object.FindFirstObjectByType<BallLaunch>();
            if (launcher == null) return;
            var recorder = UnityEngine.Object.FindFirstObjectByType<BallTelemetryRecorder>();
            if (stage == 0)
            {
                output = Path.GetFullPath("Temp/GeneratorChecks/Flight_" + Guid.NewGuid().ToString("N"));
                body = recorder.GetComponent<Rigidbody>();
                Require(body.isKinematic && !recorder.IsRecording, "Ball must wait without recording");
                var floor = GameObject.Find("Plane").GetComponent<MeshCollider>();
                Physics.SyncTransforms();
                Require(floor.Raycast(new Ray(new Vector3(-1.359f, 10f, 7f), Vector3.down), out var hit, 20f),
                    "Floor collider not under flight path. Bounds=" + floor.bounds + "; mesh=" + floor.sharedMesh);
                Debug.Log("[Generator Checks] Floor hit=" + hit.point + "; ball bounds=" + body.GetComponentInChildren<Collider>().bounds + "; collisions=" + body.detectCollisions);
                launcher.LaunchAndRecord(output);
                Require(recorder.IsRecording && !body.isKinematic, "Launch did not start recording");
                stage = 1;
            }
            else if (stage == 1 && !launcher.IsRunning)
            {
                firstPath = launcher.LastSavedPath;
                var rows = ReadRows(firstPath);
                Require(rows[0][18] == "1" && rows[0][17] == "0", "First row must be release, not held");
                Require(Mathf.Abs(float.Parse(rows[0][5], System.Globalization.CultureInfo.InvariantCulture) - 2f) < 0.0001f, "First release position");
                Require(rows[0][11] == "0" && rows[0][12] == "3" && rows[0][13] == "8", "First release velocity");
                Require(rows.Count(r => r[19] == "1") == 1 && rows.Last()[19] == "1",
                    "Actual floor collision must end recording. Last row=" + string.Join(",", rows.Last()) +
                    "; gravity=" + body.useGravity + "; recorder enabled=" + recorder.enabled +
                    "; colliders=" + body.GetComponentsInChildren<Collider>().Length + "; physics=" + Physics.simulationMode);
                Require(body.isKinematic, "Ball must stop after completion");
                SaveScenePreview();
                Set(launcher, "maxFlightSeconds", 0.04f);
                Set(launcher, "localVelocity", new Vector3(0, 20, 8));
                var point = (Transform)Get(launcher, "launchPoint");
                point.rotation = Quaternion.Euler(0, 90, 0);
                launcher.LaunchAndRecord(output);
                stage = 2;
            }
            else if (stage == 2 && !launcher.IsRunning)
            {
                var rows = ReadRows(launcher.LastSavedPath);
                Require(launcher.LastSavedPath != firstPath && File.Exists(firstPath), "Repeat launch overwrote a result");
                Require(recorder.GetComponent<Rigidbody>() == body, "Launch replaced the ball");
                Require(rows.All(r => r[19] == "0"), "Timeout fabricated a collision");
                Require(Mathf.Abs(float.Parse(rows[0][11], System.Globalization.CultureInfo.InvariantCulture) - 8f) < 0.001f, "Launch-local rotation was not applied");
                Debug.Log("[Generator Checks] PASS flight: exact first release state, real floor impact, timeout without impact, rotated local velocity, same Rigidbody, repeat launch and unique CSV files.");
                Complete(null);
            }
        }
        catch (Exception e) { Complete(e); }
    }

    private static string[][] ReadRows(string path)
    {
        string[] lines = File.ReadAllLines(path);
        Require(lines[0] == "time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z", "Ball schema changed");
        Require(lines.Length > 2, "Flight samples missing");
        return lines.Skip(1).Select(l => l.Split(',')).ToArray();
    }

    private static void SaveScenePreview()
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var camera = Camera.main;
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24);
        var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = target;
            RenderTexture.active = target;
            GL.Clear(true, true, new Color(0.04f, 0.06f, 0.09f));
            camera.Render();
            texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            texture.Apply();
            File.WriteAllBytes("Logs/TrajectoryGeneratorPreview.png", texture.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            UnityEngine.Object.DestroyImmediate(texture);
            UnityEngine.Object.DestroyImmediate(target);
        }
    }
    private static object Get(object target, string name) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Complete(Exception error)
    {
        SessionState.SetBool(Pending, false);
        EditorApplication.update -= Tick;
        if (error != null) Debug.LogException(error);
        File.WriteAllText("Logs/GeneratorChecks.result.txt", error == null ? "PASS" : error.ToString());
        if (Application.isBatchMode) EditorApplication.Exit(error == null ? 0 : 1);
        else EditorApplication.ExitPlaymode();
    }
}
