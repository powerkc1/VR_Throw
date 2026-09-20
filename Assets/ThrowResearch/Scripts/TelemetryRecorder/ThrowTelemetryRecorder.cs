using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

public class ThrowTelemetryRecorder : MonoBehaviour
{
    [Header("HMD")]
    [SerializeField]
    private Transform headTransform;

    [Header("Controller")]
    [SerializeField] private Transform controllerTransform;

    [Tooltip("Optional. XR Origin 기준 좌표도 저장하고 싶으면 XR Origin Transform 할당")]
    [SerializeField] private Transform referenceRoot;

    [Header("XRI Input Actions")]
    [Tooltip("XRI Right Interaction / Select")]
    [SerializeField] private InputActionReference grabAction;

    [Tooltip("XRI Right Interaction / Select Value")]
    [SerializeField] private InputActionReference grabValueAction;

    [Header("Recording")]
    [Tooltip("오른손 A 버튼으로 녹화 시작/종료")]
    [SerializeField] private bool useRightPrimaryButton = true;

    private InputAction recordToggleAction;

    private readonly List<MotionSample> samples = new();

    private UnityEngine.XR.InputDevice rightController;

    private bool isRecording;
    private bool isGrabPressed;

    private bool grabPressedThisFrame;
    private bool grabReleasedThisFrame;

    private Vector3 previousPosition;
    private Quaternion previousRotation;
    private double previousTime;
    private bool hasPreviousSample;

    private int trialIndex = 0;

    // 디버그 텍스트
    public bool IsRecording => isRecording;
    public int SampleCount => samples.Count;

    public Vector3 CurrentPosition { get; private set; }
    public Vector3 CurrentVelocity { get; private set; }
    public Vector3 CurrentAngularVelocity { get; private set; }

    public float CurrentGrip { get; private set; }
    public float CurrentTrigger { get; private set; }

    public bool CurrentGrabPressed => isGrabPressed;
    public bool CurrentTracked { get; private set; }

    // 샘플링 간격 통제
    private double maxSampleInterval;
    private double totalSampleInterval;
    private int intervalCount;

    public double CurrentSampleInterval { get; private set; }
    public double CurrentSampleRate { get; private set; }


    private void Awake()
    {
        if (controllerTransform == null)
            controllerTransform = transform;

        if (useRightPrimaryButton)
        {
            recordToggleAction = new InputAction(
                "ToggleTelemetryRecording",
                InputActionType.Button,
                "<XRController>{RightHand}/primaryButton"
            );
        }
    }

    private void OnEnable()
    {
        if (recordToggleAction != null)
        {
            recordToggleAction.performed += OnRecordToggle;
            recordToggleAction.Enable();
        }

        if (grabAction != null)
        {
            grabAction.action.performed += OnGrabPressed;
            grabAction.action.canceled += OnGrabReleased;
        }

        RefreshXRDevice();
    }

    private void OnDisable()
    {
        if (recordToggleAction != null)
        {
            recordToggleAction.performed -= OnRecordToggle;
            recordToggleAction.Disable();
        }

        if (grabAction != null)
        {
            grabAction.action.performed -= OnGrabPressed;
            grabAction.action.canceled -= OnGrabReleased;
        }
    }

    private void LateUpdate()
    {
        if (!rightController.isValid)
            RefreshXRDevice();

        if (!isRecording)
            return;

        RecordSample();

        grabPressedThisFrame = false;
        grabReleasedThisFrame = false;
    }

    private void OnRecordToggle(InputAction.CallbackContext context)
    {
        if (isRecording)
            StopRecording();
        else
            StartRecording();
    }

    private void OnGrabPressed(InputAction.CallbackContext context)
    {
        isGrabPressed = true;
        grabPressedThisFrame = true;
    }

    private void OnGrabReleased(InputAction.CallbackContext context)
    {
        isGrabPressed = false;
        grabReleasedThisFrame = true;
    }

    private void StartRecording()
    {
        trialIndex++;

        maxSampleInterval = 0.0;
        totalSampleInterval = 0.0;
        intervalCount = 0;

        CurrentSampleInterval = 0.0;
        CurrentSampleRate = 0.0;

        samples.Clear();
        isRecording = true;

        hasPreviousSample = false;

        Debug.Log($"[Telemetry] Recording START - Trial {trialIndex}");
    }

    private void StopRecording()
    {
        isRecording = false;

        string path = SaveCsv();

        Debug.Log(
            $"[Telemetry] Recording STOP - Trial {trialIndex}, " +
            $"Samples: {samples.Count}, File: {path}"
        );
    }

    private void RefreshXRDevice()
    {
        rightController =
            InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
    }

    private void RecordSample()
    {
        double now = Time.realtimeSinceStartupAsDouble;

        double sampleInterval = 0.0;
        double sampleRate = 0.0;

        if (hasPreviousSample)
        {
            sampleInterval = now - previousTime;

            if (sampleInterval > 0.0)
            {
                sampleRate = 1.0 / sampleInterval;

                totalSampleInterval += sampleInterval;
                intervalCount++;

                if (sampleInterval > maxSampleInterval)
                    maxSampleInterval = sampleInterval;
            }
        }

        CurrentSampleInterval = sampleInterval;
        CurrentSampleRate = sampleRate;

        Vector3 worldPosition = controllerTransform.position;
        Quaternion worldRotation = controllerTransform.rotation;

        Vector3 localPosition;
        Quaternion localRotation;

        Vector3 headWorldPosition = Vector3.zero;
        Quaternion headWorldRotation = Quaternion.identity;

        if (headTransform != null)
        {
            headWorldPosition = headTransform.position;
            headWorldRotation = headTransform.rotation;
        }

        if (referenceRoot != null)
        {
            localPosition =
                referenceRoot.InverseTransformPoint(worldPosition);

            localRotation =
                Quaternion.Inverse(referenceRoot.rotation)
                * worldRotation;
        }
        else
        {
            localPosition = controllerTransform.localPosition;
            localRotation = controllerTransform.localRotation;
        }

        Vector3 runtimeVelocity = Vector3.zero;
        Vector3 runtimeAngularVelocity = Vector3.zero;

        bool isTracked = false;
        InputTrackingState trackingState = InputTrackingState.None;

        float gripValue = 0f;
        float triggerValue = 0f;

        if (rightController.isValid)
        {
            rightController.TryGetFeatureValue(
                UnityEngine.XR.CommonUsages.deviceVelocity,
                out runtimeVelocity
            );

            rightController.TryGetFeatureValue(
                UnityEngine.XR.CommonUsages.deviceAngularVelocity,
                out runtimeAngularVelocity
            );

            rightController.TryGetFeatureValue(
                UnityEngine.XR.CommonUsages.isTracked,
                out isTracked
            );

            rightController.TryGetFeatureValue(
                UnityEngine.XR.CommonUsages.trackingState,
                out trackingState
            );

            rightController.TryGetFeatureValue(
                UnityEngine.XR.CommonUsages.grip,
                out gripValue
            );

            rightController.TryGetFeatureValue(
                UnityEngine.XR.CommonUsages.trigger,
                out triggerValue
            );
        }

        float xriGrabValue = 0f;

        if (grabValueAction != null)
            xriGrabValue = grabValueAction.action.ReadValue<float>();

        Vector3 calculatedVelocity = Vector3.zero;
        Vector3 calculatedAngularVelocity = Vector3.zero;

        if (hasPreviousSample)
        {
            float dt = (float)sampleInterval;

            if (dt > 0.00001f)
            {
                calculatedVelocity =
                    (worldPosition - previousPosition) / dt;

                calculatedAngularVelocity =
                    CalculateAngularVelocity(
                        previousRotation,
                        worldRotation,
                        dt
                    );
            }
        }

        MotionSample sample = new MotionSample
        {
            time = now,
            frame = Time.frameCount,

            headWorldPosition = headWorldPosition,
            headWorldRotation = headWorldRotation,

            worldPosition = worldPosition,
            worldRotation = worldRotation,

            localPosition = localPosition,
            localRotation = localRotation,

            runtimeVelocity = runtimeVelocity,
            runtimeAngularVelocity = runtimeAngularVelocity,

            calculatedVelocity = calculatedVelocity,
            calculatedAngularVelocity = calculatedAngularVelocity,

            gripValue = gripValue,
            triggerValue = triggerValue,
            xriGrabValue = xriGrabValue,

            grabPressed = isGrabPressed,
            grabPressedEvent = grabPressedThisFrame,
            grabReleasedEvent = grabReleasedThisFrame,

            sampleInterval = sampleInterval,
            sampleRate = sampleRate,

            isTracked = isTracked,
            trackingState = (int)trackingState
        };

        samples.Add(sample);

        // 디버그용 현재 상태 업데이트
        CurrentPosition = worldPosition;
        CurrentVelocity = runtimeVelocity;
        CurrentAngularVelocity = runtimeAngularVelocity;

        CurrentGrip = gripValue;
        CurrentTrigger = triggerValue;

        CurrentTracked = isTracked;

        // Update previous sample data
        previousPosition = worldPosition;
        previousRotation = worldRotation;
        previousTime = now;
        hasPreviousSample = true;
    }

    private static Vector3 CalculateAngularVelocity(
        Quaternion previous,
        Quaternion current,
        float deltaTime)
    {
        Quaternion delta =
            current * Quaternion.Inverse(previous);

        delta.ToAngleAxis(
            out float angleDegrees,
            out Vector3 axis
        );

        if (angleDegrees > 180f)
            angleDegrees -= 360f;

        if (Mathf.Abs(angleDegrees) < 0.001f)
            return Vector3.zero;

        float angleRadians =
            angleDegrees * Mathf.Deg2Rad;

        return axis.normalized
               * (angleRadians / deltaTime);
    }

    private string SaveCsv()
    {
        string folder =
            Path.Combine(
                Application.persistentDataPath,
                "ThrowTelemetry"
            );

        Directory.CreateDirectory(folder);

        string filename =
            $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_throw_{trialIndex:D3}.csv";

        string path =
            Path.Combine(folder, filename);

        StringBuilder sb = new StringBuilder();

        sb.AppendLine(
            "time,frame,sample_interval,sample_hz," +
            "world_px,world_py,world_pz," +
            "world_rx,world_ry,world_rz,world_rw," +
            "head_px,head_py,head_pz," +
            "head_rx,head_ry,head_rz,head_rw," +
            "local_px,local_py,local_pz," +
            "local_rx,local_ry,local_rz,local_rw," +
            "runtime_vx,runtime_vy,runtime_vz," +
            "runtime_avx,runtime_avy,runtime_avz," +
            "calc_vx,calc_vy,calc_vz," +
            "calc_avx,calc_avy,calc_avz," +
            "grip,trigger,xri_grab," +
            "grab_pressed,grab_down_event,grab_up_event," +
            "is_tracked,tracking_state"
        );

        foreach (MotionSample s in samples)
        {
            sb.AppendLine(string.Join(",",
                F(s.time),
                s.frame,
                F(s.sampleInterval),
                F(s.sampleRate),

                F(s.worldPosition.x),
                F(s.worldPosition.y),
                F(s.worldPosition.z),

                F(s.worldRotation.x),
                F(s.worldRotation.y),
                F(s.worldRotation.z),
                F(s.worldRotation.w),

                F(s.headWorldPosition.x),
                F(s.headWorldPosition.y),
                F(s.headWorldPosition.z),

                F(s.headWorldRotation.x),
                F(s.headWorldRotation.y),
                F(s.headWorldRotation.z),
                F(s.headWorldRotation.w),

                F(s.localPosition.x),
                F(s.localPosition.y),
                F(s.localPosition.z),

                F(s.localRotation.x),
                F(s.localRotation.y),
                F(s.localRotation.z),
                F(s.localRotation.w),

                F(s.runtimeVelocity.x),
                F(s.runtimeVelocity.y),
                F(s.runtimeVelocity.z),

                F(s.runtimeAngularVelocity.x),
                F(s.runtimeAngularVelocity.y),
                F(s.runtimeAngularVelocity.z),

                F(s.calculatedVelocity.x),
                F(s.calculatedVelocity.y),
                F(s.calculatedVelocity.z),

                F(s.calculatedAngularVelocity.x),
                F(s.calculatedAngularVelocity.y),
                F(s.calculatedAngularVelocity.z),

                F(s.gripValue),
                F(s.triggerValue),
                F(s.xriGrabValue),

                B(s.grabPressed),
                B(s.grabPressedEvent),
                B(s.grabReleasedEvent),

                B(s.isTracked),
                s.trackingState
            ));
        }

        File.WriteAllText(path, sb.ToString());
        Debug.Log($"Telemetry saved to: {path}");
        double avgInterval =
            intervalCount > 0
                ? totalSampleInterval / intervalCount
                : 0.0;

        double avgHz =
            avgInterval > 0.0
                ? 1.0 / avgInterval
                : 0.0;

        Debug.Log(
            $"[Telemetry QC] Avg: {avgHz:F1} Hz | " +
            $"Avg Interval: {avgInterval * 1000.0:F2} ms | " +
            $"Max Interval: {maxSampleInterval * 1000.0:F2} ms"
        );
        return path;
    }

    private static string F(double value)
    {
        return value.ToString(
            "R",
            CultureInfo.InvariantCulture
        );
    }

    private static string B(bool value)
    {
        return value ? "1" : "0";
    }

    [Serializable]
    private struct MotionSample
    {
        public double time;
        public int frame;

        public Vector3 headWorldPosition;
        public Quaternion headWorldRotation;

        public Vector3 worldPosition;
        public Quaternion worldRotation;

        public Vector3 localPosition;
        public Quaternion localRotation;

        public Vector3 runtimeVelocity;
        public Vector3 runtimeAngularVelocity;

        public Vector3 calculatedVelocity;
        public Vector3 calculatedAngularVelocity;

        public float gripValue;
        public float triggerValue;
        public float xriGrabValue;

        public bool grabPressed;
        public bool grabPressedEvent;
        public bool grabReleasedEvent;

        public bool isTracked;
        public int trackingState;

        // 샘플링 간격과 샘플링 속도
        public double sampleInterval;
        public double sampleRate;
    }
}