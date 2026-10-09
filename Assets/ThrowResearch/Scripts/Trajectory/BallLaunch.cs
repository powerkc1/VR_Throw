using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.InputSystem;

public class BallLaunch : MonoBehaviour
{
    [SerializeField] private Rigidbody ballRb;
    [SerializeField] private Transform launchPoint;
    [SerializeField] private BallTelemetryRecorder recorder;
    [SerializeField] private LineRenderer trajectory;
    [SerializeField] private Vector3 localVelocity = new Vector3(0f, 3f, 8f);
    [SerializeField] private Vector3 localAngularVelocity;
    [SerializeField, Min(0.02f)] private float maxFlightSeconds = 10f;
    [SerializeField] private bool showControls = true;

    private readonly List<Vector3> points = new();
    private readonly string[] positionText = new string[3];
    private readonly string[] velocityText = new string[3];
    private readonly string[] angularText = new string[3];
    private double launchTime;
    private bool running;
    private string status = "Ready";
    private string stopReason;
    private InputAction launchAction;
    public bool IsRunning => running;
    public string LastSavedPath => recorder != null ? recorder.LastSavedPath : null;

    private void Awake()
    {
        if (ballRb == null || launchPoint == null || recorder == null)
        {
            Debug.LogError("[Trajectory Generator] Assign Ball, Launch Point and Recorder.", this);
            enabled = false;
            return;
        }
        ballRb.isKinematic = true;
        ResetBall();
        SetText(positionText, launchPoint.position);
        SetText(velocityText, localVelocity);
        SetText(angularText, localAngularVelocity);
        launchAction = new InputAction("Launch reference", InputActionType.Button);
        launchAction.AddBinding("<Keyboard>/space");
        launchAction.AddBinding("<XRController>{RightHand}/primaryButton");
    }

    private void OnEnable() => launchAction?.Enable();
    private void OnDisable()
    {
        launchAction?.Disable();
        if (running) StopAndSave();
    }
    private void OnDestroy() => launchAction?.Dispose();

    private void Update()
    {
        if (running && !recorder.IsRecording) Finish("Impact");
        if (running && Time.timeAsDouble - launchTime >= maxFlightSeconds) StopAndSave();
        if (!running && launchAction != null && launchAction.WasPressedThisFrame() && GUIUtility.keyboardControl == 0)
            LaunchFromControls();
    }

    private void FixedUpdate()
    {
        if (running) AddPoint();
    }

    [ContextMenu("Launch Reference")]
    public void Launch()
    {
        if (!Application.isPlaying || running || recorder == null || recorder.IsRecording) return;
        if (!Finite(localVelocity) || !Finite(localAngularVelocity) || !Finite(launchPoint.position) ||
            float.IsNaN(maxFlightSeconds) || float.IsInfinity(maxFlightSeconds) || maxFlightSeconds <= 0)
        {
            status = "Enter finite values and a positive flight duration.";
            return;
        }
        try
        {
            ThrowCsvStorage.OrganizeLegacyFiles();
            LaunchAndRecord();
        }
        catch (Exception e)
        {
            status = "Launch failed: " + e.Message;
            Debug.LogException(e, this);
        }
    }

    // Explicit output override is for synthetic validation, not a different device storage convention.
    public void LaunchAndRecord(string outputDirectory = null)
    {
        if (running || recorder.IsRecording) throw new InvalidOperationException("A launch is already recording.");
        if (!Finite(localVelocity) || !Finite(localAngularVelocity) || !Finite(launchPoint.position) ||
            float.IsNaN(maxFlightSeconds) || float.IsInfinity(maxFlightSeconds) || maxFlightSeconds <= 0)
            throw new ArgumentException("Launch values must be finite and duration positive.");
        string id = $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}_reference";
        System.IO.Directory.CreateDirectory(outputDirectory ?? ThrowCsvStorage.TrialFolder(id, true));
        ballRb.isKinematic = false;
        ballRb.linearVelocity = Vector3.zero;
        ballRb.angularVelocity = Vector3.zero;
        ballRb.position = launchPoint.position;
        ballRb.rotation = launchPoint.rotation;
        ballRb.transform.SetPositionAndRotation(launchPoint.position, launchPoint.rotation);
        ballRb.linearVelocity = launchPoint.TransformDirection(localVelocity);
        ballRb.angularVelocity = launchPoint.TransformDirection(localAngularVelocity);
        Physics.SyncTransforms();
        ballRb.WakeUp();
        recorder.BeginReferenceTrial(id, outputDirectory);
        recorder.RecordExternalRelease();
        launchTime = Time.timeAsDouble;
        points.Clear();
        AddPoint();
        running = true;
        stopReason = "Manual stop / timeout";
        status = "Recording reference flight...";
    }

    public void StopAndSave()
    {
        if (!running) return;
        try
        {
            recorder.EndTrial();
            Finish(stopReason);
        }
        catch (Exception e)
        {
            running = false;
            ballRb.isKinematic = true;
            status = "Save failed: " + e.Message;
            Debug.LogException(e, this);
        }
    }

    private void Finish(string reason)
    {
        AddPoint();
        running = false;
        ballRb.isKinematic = true;
        status = string.IsNullOrEmpty(recorder.LastSavedPath) ? "Save failed. Check the Console / device log."
            : reason + " - saved:\n" + recorder.LastSavedPath;
    }

    public void ResetBall()
    {
        if (running || ballRb == null || launchPoint == null) return;
        ballRb.isKinematic = true;
        ballRb.position = launchPoint.position;
        ballRb.rotation = launchPoint.rotation;
        ballRb.transform.SetPositionAndRotation(launchPoint.position, launchPoint.rotation);
        Physics.SyncTransforms();
        points.Clear();
        if (trajectory != null) trajectory.positionCount = 0;
    }

    private void AddPoint()
    {
        Vector3 point = ballRb.position;
        if (points.Count > 0 && (points[points.Count - 1] - point).sqrMagnitude < 0.000001f) return;
        points.Add(point);
        if (trajectory == null) return;
        trajectory.positionCount = points.Count;
        trajectory.SetPosition(points.Count - 1, point);
    }

    private static bool Finite(Vector3 v) =>
        !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
        !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
        !float.IsNaN(v.z) && !float.IsInfinity(v.z);

    private static void SetText(string[] fields, Vector3 value)
    {
        for (int i = 0; i < 3; i++) fields[i] = value[i].ToString("G6", CultureInfo.InvariantCulture);
    }

    private static bool ReadVector(string[] fields, out Vector3 value)
    {
        value = Vector3.zero;
        for (int i = 0; i < 3; i++)
        {
            if (!float.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)) return false;
            value[i] = parsed;
        }
        return Finite(value);
    }

    private void LaunchFromControls()
    {
        if (!ReadVector(positionText, out Vector3 position) || !ReadVector(velocityText, out Vector3 velocity) ||
            !ReadVector(angularText, out Vector3 angular))
        {
            status = "Use finite numbers with a decimal point.";
            return;
        }
        launchPoint.position = position;
        localVelocity = velocity;
        localAngularVelocity = angular;
        Launch();
    }

    private static void VectorFields(string label, string[] values)
    {
        GUILayout.Label(label);
        GUILayout.BeginHorizontal();
        for (int i = 0; i < 3; i++)
        {
            GUILayout.Label("XYZ"[i].ToString(), GUILayout.Width(14));
            values[i] = GUILayout.TextField(values[i], GUILayout.MinWidth(40));
        }
        GUILayout.EndHorizontal();
    }

    private void OnGUI()
    {
        if (!showControls || launchPoint == null) return;
        Matrix4x4 previousMatrix = GUI.matrix;
        float scale = Mathf.Max(0.4f, Mathf.Min(Screen.width / 1280f, Screen.height / 720f));
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
        GUILayout.BeginArea(new Rect(16, 16, 380, Screen.height / scale - 32), GUI.skin.box);
        GUILayout.Label("REFERENCE TRAJECTORY GENERATOR");
        GUILayout.Label("Space / Launch: start a new reference flight");
        GUI.enabled = !running;
        VectorFields("Launch position (world m)", positionText);
        VectorFields("Velocity (launch-local m/s)", velocityText);
        VectorFields("Angular velocity (launch-local rad/s)", angularText);
        GUILayout.Label("Orientation: LaunchPoint rotation in Inspector");
        if (GUILayout.Button("Launch")) LaunchFromControls();
        if (GUILayout.Button("Reset ball / clear trail")) ResetBall();
        if (GUILayout.Button("Organize legacy CSV files"))
        {
            try { status = "Organized " + ThrowCsvStorage.OrganizeLegacyFiles() + " legacy files."; }
            catch (Exception e) { status = e.Message; }
        }
        GUI.enabled = running;
        if (GUILayout.Button("Stop and save partial flight")) StopAndSave();
        GUI.enabled = true;
        GUILayout.Space(10);
        GUILayout.Label(status, new GUIStyle(GUI.skin.label) { wordWrap = true });
        GUILayout.Space(8);
        GUILayout.Label("Storage: " + ThrowCsvStorage.Root, new GUIStyle(GUI.skin.label) { wordWrap = true });
        GUILayout.EndArea();
        GUI.matrix = previousMatrix;
    }
}
