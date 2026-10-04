using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(XRGrabInteractable))]
public class BallTelemetryRecorder : MonoBehaviour
{
    [Header("Trial")]
    [SerializeField]
    private ThrowTrialManager trialManager;

    [Header("Impact")]
    [Tooltip("이 Layer와 충돌했을 때만 Trial 종료")]
    [SerializeField]
    private LayerMask validImpactLayers = ~0;

    private Rigidbody rb;
    private XRGrabInteractable grabInteractable;

    private readonly List<BallSample> samples = new();

    private bool isRecording;
    private bool isHeld;
    private bool hasBeenReleased;

    private bool releaseEventPending;

    private string currentTrialId;

    private double previousSampleTime;
    private bool hasPreviousSample;


    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabInteractable =
            GetComponent<XRGrabInteractable>();
    }


    private void OnEnable()
    {
        grabInteractable.selectEntered.AddListener(
            OnGrabbed
        );

        grabInteractable.selectExited.AddListener(
            OnReleased
        );
    }


    private void OnDisable()
    {
        grabInteractable.selectEntered.RemoveListener(
            OnGrabbed
        );

        grabInteractable.selectExited.RemoveListener(
            OnReleased
        );
    }


    // =====================================================
    // Trial Lifecycle
    // =====================================================

    public void BeginTrial(string trialId)
    {
        currentTrialId = trialId;

        samples.Clear();

        isRecording = true;
        hasPreviousSample = false;

        isHeld =
            grabInteractable.isSelected;

        hasBeenReleased = false;
        releaseEventPending = false;

        Debug.Log(
            $"[Ball Telemetry] START {trialId}"
        );
    }


    public void EndTrial()
    {
        if (!isRecording)
            return;

        isRecording = false;

        string path = SaveCsv();

        Debug.Log(
            $"[Ball Telemetry] STOP | " +
            $"Samples: {samples.Count}\n{path}"
        );
    }


    // =====================================================
    // Physics Sampling
    // =====================================================

    private void FixedUpdate()
    {
        if (!isRecording)
            return;

        RecordSample(
            releaseEventPending,
            false,
            Vector3.zero
        );

        releaseEventPending = false;
    }


    private void RecordSample(
        bool releaseEvent,
        bool impactEvent,
        Vector3 impactPoint)
    {
        double now =
            Time.realtimeSinceStartupAsDouble;

        double interval = 0.0;

        if (hasPreviousSample)
        {
            interval =
                now - previousSampleTime;
        }

        BallSample sample =
            new BallSample
            {
                time = now,

                fixedTime =
                    Time.fixedTimeAsDouble,

                frame =
                    Time.frameCount,

                sampleInterval =
                    interval,

                position =
                    transform.position,

                rotation =
                    transform.rotation,

                velocity =
                    rb.linearVelocity,

                angularVelocity =
                    rb.angularVelocity,

                isHeld =
                    isHeld,

                releaseEvent =
                    releaseEvent,

                impactEvent =
                    impactEvent,

                impactPosition =
                    impactPoint
            };

        samples.Add(sample);

        previousSampleTime = now;
        hasPreviousSample = true;
    }


    // =====================================================
    // XRI Events
    // =====================================================

    private void OnGrabbed(
        SelectEnterEventArgs args)
    {
        isHeld = true;
        hasBeenReleased = false;

        Debug.Log("[Ball] Grabbed");
    }


    private void OnReleased(
        SelectExitEventArgs args)
    {
        isHeld = false;

        if (!isRecording)
            return;

        hasBeenReleased = true;

        // 다음 FixedUpdate에서
        // 실제 물리 상태와 함께 Release Event 기록
        releaseEventPending = true;

        Debug.Log("[Ball] Released");
    }


    // =====================================================
    // Collision
    // =====================================================

    private void OnCollisionEnter(
        Collision collision)
    {
        if (!isRecording)
            return;

        // Trial 시작 전부터 바닥 위에 놓여 있을 수 있으므로
        // 실제 Release 이후 충돌만 인정
        if (!hasBeenReleased)
            return;

        int otherLayer =
            collision.gameObject.layer;

        if (
            (validImpactLayers.value &
             (1 << otherLayer)) == 0
        )
        {
            return;
        }


        Vector3 impactPoint =
            collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;


        // 충돌 직후 상태를 마지막 Sample로 강제 기록
        RecordSample(
            false,
            true,
            impactPoint
        );


        Debug.Log(
            $"[Ball] IMPACT | " +
            $"{collision.gameObject.name} | " +
            $"{impactPoint}"
        );


        if (trialManager != null)
        {
            trialManager.NotifyBallImpact();
        }
        else
        {
            EndTrial();
        }
    }


    // =====================================================
    // CSV
    // =====================================================

    private string SaveCsv()
    {
        string folder =
            Path.Combine(
                Application.persistentDataPath,
                "ThrowTelemetry"
            );

        Directory.CreateDirectory(folder);


        string filename =
            !string.IsNullOrEmpty(currentTrialId)
                ? $"{currentTrialId}_ball.csv"
                : $"{DateTime.Now:yyyyMMdd_HHmmss_fff}_ball.csv";


        string path =
            Path.Combine(
                folder,
                filename
            );


        StringBuilder sb =
            new StringBuilder();


        sb.AppendLine(
            "time,fixed_time,frame,sample_interval," +
            "px,py,pz," +
            "rx,ry,rz,rw," +
            "vx,vy,vz," +
            "avx,avy,avz," +
            "is_held,release_event,impact_event," +
            "impact_x,impact_y,impact_z"
        );


        foreach (BallSample s in samples)
        {
            sb.AppendLine(
                string.Join(
                    ",",

                    F(s.time),
                    F(s.fixedTime),
                    s.frame,
                    F(s.sampleInterval),

                    F(s.position.x),
                    F(s.position.y),
                    F(s.position.z),

                    F(s.rotation.x),
                    F(s.rotation.y),
                    F(s.rotation.z),
                    F(s.rotation.w),

                    F(s.velocity.x),
                    F(s.velocity.y),
                    F(s.velocity.z),

                    F(s.angularVelocity.x),
                    F(s.angularVelocity.y),
                    F(s.angularVelocity.z),

                    B(s.isHeld),
                    B(s.releaseEvent),
                    B(s.impactEvent),

                    F(s.impactPosition.x),
                    F(s.impactPosition.y),
                    F(s.impactPosition.z)
                )
            );
        }


        File.WriteAllText(
            path,
            sb.ToString()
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
    private struct BallSample
    {
        public double time;
        public double fixedTime;

        public int frame;

        public double sampleInterval;

        public Vector3 position;
        public Quaternion rotation;

        public Vector3 velocity;
        public Vector3 angularVelocity;

        public bool isHeld;

        public bool releaseEvent;
        public bool impactEvent;

        public Vector3 impactPosition;
    }
}