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
    private bool impactRecorded;

    private bool releaseEventPending;

    private string currentTrialId;

    private double previousSampleTime;
    private bool hasPreviousSample;

    private bool replayRecording;
    private double replayTime, replayFixedTime;
    private int replayFrame;
    private string replayOutputDirectory;
    private string referenceOutputDirectory;
    private bool referenceRecording;
    private string captureOutputDirectory;
    public bool IsRecording => isRecording;
    public string LastSavedPath { get; private set; }

    public BallTrajectoryData GetTrajectory()
    {
        var result = new List<BallTrajectorySample>();
        foreach (var s in samples)
            result.Add(new BallTrajectorySample
            {
                time = s.time, fixedTime = s.fixedTime, frame = s.frame,
                sampleInterval = s.sampleInterval, position = s.position, rotation = s.rotation,
                velocity = s.velocity, angularVelocity = s.angularVelocity,
                isHeld = s.isHeld, releaseEvent = s.releaseEvent,
                impactEvent = s.impactEvent, impactPosition = s.impactPosition
            });
        return new BallTrajectoryData(LastSavedPath, result);
    }

    public void BeginReplayTrial(string trialId, string outputDirectory = null)
    {
        if (isRecording) throw new InvalidOperationException("Recorder is already active.");
        BeginTrial(trialId + "_proposed");
        replayRecording = true;
        replayOutputDirectory = outputDirectory;
        isHeld = true;
    }

    public void SetReplayClock(double time, double fixedTime, int frame)
    {
        if (!replayRecording) throw new InvalidOperationException("No replay trial.");
        if (double.IsNaN(time) || double.IsInfinity(time) || double.IsNaN(fixedTime) || double.IsInfinity(fixedTime) ||
            (hasPreviousSample && time < previousSampleTime))
            throw new ArgumentException("Replay clock must be finite and nondecreasing.");
        replayTime = time;
        replayFixedTime = fixedTime;
        replayFrame = frame;
    }

    public void RecordReplayHeldSample()
    {
        if (!replayRecording || !isRecording) return;
        RecordSample(false, false, Vector3.zero);
    }

    // Call only AFTER ThrowBall applies the override: first flight row is the launch state.
    public void RecordReplayRelease()
    {
        if (!replayRecording || !isRecording) throw new InvalidOperationException("No replay trial.");
        isHeld = false;
        hasBeenReleased = true;
        RecordSample(true, false, Vector3.zero);
    }

    public void RecordReplayPhysicsSample()
    {
        if (replayRecording && isRecording) RecordSample(false, false, Vector3.zero);
    }

    public void CancelReplayTrial()
    {
        if (!replayRecording) return;
        isRecording = false;
        replayRecording = false;
        releaseEventPending = false;
    }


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

    public void BeginTrial(string trialId, string outputDirectory = null)
    {
        if (isRecording) throw new InvalidOperationException("Recorder is already active.");
        referenceRecording = false;
        referenceOutputDirectory = null;
        captureOutputDirectory = outputDirectory;
        replayRecording = false;
        LastSavedPath = null;
        replayOutputDirectory = null;
        currentTrialId = trialId;

        samples.Clear();

        isRecording = true;
        hasPreviousSample = false;

        isHeld =
            grabInteractable.isSelected;

        hasBeenReleased = false;
        releaseEventPending = false;
        impactRecorded = false;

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
        LastSavedPath = path;

        Debug.Log(
            $"[Ball Telemetry] STOP | " +
            $"Samples: {samples.Count}\n{path}"
        );
    }

    public void BeginReferenceTrial(string referenceId, string outputDirectory = null)
    {
        BeginTrial(referenceId);
        referenceRecording = true;
        referenceOutputDirectory = outputDirectory ?? ThrowCsvStorage.TrialFolder(referenceId, true);
    }


    // =====================================================
    // Physics Sampling
    // =====================================================

    private void FixedUpdate()
    {
        if (!isRecording || replayRecording)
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
            replayRecording ? replayTime : Time.realtimeSinceStartupAsDouble;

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
                    replayRecording ? replayFixedTime : Time.fixedTimeAsDouble,

                frame =
                    replayRecording ? replayFrame : Time.frameCount,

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
        TryRecordImpact(collision);
    }

    // If contact began while held, the release can be followed by Stay rather than a new Enter.
    private void OnCollisionStay(Collision collision)
    {
        TryRecordImpact(collision);
    }

    private void TryRecordImpact(Collision collision)
    {
        // Practice uses the same impact layers, but must not start or write telemetry.
        if (!isRecording)
        {
            if (trialManager != null && trialManager.IsUnrecordedPracticeInFlight && !isHeld && !grabInteractable.isSelected &&
                (validImpactLayers.value & (1 << collision.gameObject.layer)) != 0)
                trialManager.NotifyPracticeImpact();
            return;
        }
        if (impactRecorded || isHeld || grabInteractable.isSelected)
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

        impactRecorded = true;


        Vector3 impactPoint =
            collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;


        // 충돌 직후 상태를 마지막 Sample로 강제 기록
        RecordSample(
            releaseEventPending,
            true,
            impactPoint
        );
        releaseEventPending = false;


        Debug.Log(
            $"[Ball] IMPACT | " +
            $"{collision.gameObject.name} | " +
            $"{impactPoint}"
        );


        if (!replayRecording && !referenceRecording && trialManager != null)
        {
            trialManager.NotifyBallImpact();
        }
        else
        {
            EndTrial();
        }
    }

    // =====================================================
    // For Trajectory Reference
    // =====================================================

    public void RecordExternalRelease()
    {
        if (!isRecording)
            throw new InvalidOperationException(
                "Recorder is not active."
            );

        if (replayRecording)
            throw new InvalidOperationException(
                "Cannot use external release during replay."
            );

        isHeld = false;
        hasBeenReleased = true;
        releaseEventPending = false;

        // 호출 시점의 Rigidbody 상태를
        // 실제 launch state로 즉시 기록
        RecordSample(
            true,
            false,
            Vector3.zero
        );

        Debug.Log("[Ball] External Release");
    }


    // =====================================================
    // CSV
    // =====================================================

    private string SaveCsv()
    {
        string folder = referenceRecording ? referenceOutputDirectory
            : replayRecording ? (string.IsNullOrEmpty(replayOutputDirectory)
                ? Path.Combine(Application.persistentDataPath, "ThrowTelemetry") : replayOutputDirectory)
            : (captureOutputDirectory ?? ThrowCsvStorage.TrialFolder(currentTrialId));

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


        if (replayRecording)
        {
            // Publish only complete replay results. Move rejects an existing destination,
            // including one created after the evaluation manager's initial check.
            string temporary = Path.Combine(folder, ".proposed-" + Guid.NewGuid().ToString("N") + ".part");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(sb.ToString());
                }
                File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        else ThrowCsvStorage.WriteNew(path, sb.ToString());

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
