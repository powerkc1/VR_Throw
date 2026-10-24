using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public enum ReplayVelocitySource { CalculatedWorld, RuntimeAsRecorded }
public enum ReplayHeldPoseSource { SynchronizedPoseCsv, VerifiedRigidAttach }

public class ControllerReplayAdapter : MonoBehaviour
{
    public ReplayVelocitySource velocitySource = ReplayVelocitySource.CalculatedWorld;
    public ReplayHeldPoseSource heldPoseSource = ReplayHeldPoseSource.SynchronizedPoseCsv;
    [Tooltip("Separate synchronized held-pose log: time,px,py,pz,rx,ry,rz,rw. No resampling or future interpolation.")]
    public string heldPoseCsvPath;
    [Tooltip("Enable only after independently verifying a rigid controller-to-ball relation over the replay interval, including attach ease-in. Not established for the supplied trial.")]
    public bool rigidAttachVerified;
    public Vector3 controllerToBallPosition;
    public Quaternion controllerToBallRotation = Quaternion.identity;
    private readonly Dictionary<double, Pose> poses = new();
    [Header("Recorded Held Replay (input validation only)")]
    [Tooltip("Maximum age of a past Held Ball sample. No interpolation/extrapolation. 0.04s is a technical cutoff, not validated pose accuracy.")]
    [Min(0.001f)] public float maxHeldPoseAgeSeconds = 0.04f;
    private BallTrajectoryData recordedBall;
    private int recordedIndex = -1;
    private double previousControllerTime = double.NegativeInfinity;
    private bool heldSegmentActive;
    public ReplayInputReport InputReport { get; private set; }
    public double LastPoseTime { get; private set; } = -1;
    public Pose LastHeldPose { get; private set; }
    private BallTrajectoryData algorithmBall;
    private int algorithmBallIndex, lastAlgorithmHeldIndex;
    private double previousAlgorithmTime;
    private bool algorithmEpisodeStarted;

    // Independent from task 1's validation path. Recorded XRI state never commits a throw.
    public void BeginAlgorithmReplay(BallTrajectoryData trajectory, ThrowMotionHistory history, float requiredSeconds)
    {
        if (trajectory == null || trajectory.Samples.Count == 0 || !float.IsFinite(maxHeldPoseAgeSeconds)
            || maxHeldPoseAgeSeconds <= 0) throw new InvalidDataException("유효한 Held pose 입력과 최대 지연 시간이 필요합니다.");
        algorithmBall = trajectory;
        algorithmBallIndex = lastAlgorithmHeldIndex = -1;
        previousAlgorithmTime = double.NegativeInfinity;
        algorithmEpisodeStarted = false;
        LastPoseTime = -1;
        LastHeldPose = default;
        history.BeginReplay();
        history.EnsureMinimumHistorySeconds(requiredSeconds);
    }

    public bool FeedAlgorithmReplay(ThrowSample row, ThrowBall ball, ThrowMotionHistory history, ProposedReplayResult result)
    {
        if (algorithmBall == null) throw new InvalidOperationException("Algorithm replay를 먼저 시작해 주세요.");
        if (double.IsNaN(row.time) || double.IsInfinity(row.time) || row.time <= previousAlgorithmTime)
            throw new InvalidDataException("Algorithm replay Controller 시각은 엄격하게 증가해야 합니다.");
        previousAlgorithmTime = row.time;
        while (algorithmBallIndex + 1 < algorithmBall.Samples.Count && algorithmBall.Samples[algorithmBallIndex + 1].time <= row.time)
        {
            algorithmBallIndex++;
            if (algorithmBall.Samples[algorithmBallIndex].isHeld) lastAlgorithmHeldIndex = algorithmBallIndex;
        }
        if (algorithmBallIndex >= 0)
        {
            bool held = algorithmBall.Samples[algorithmBallIndex].isHeld;
            if (held != row.xriSelect) result.recordedStateMismatchRows++;
            if (!row.xriSelect) result.recordedUnheldRows++;
        }
        if (!algorithmEpisodeStarted)
        {
            if (algorithmBallIndex < 0) { result.initialSkippedRows++; return false; }
            if (!row.xriSelect || !algorithmBall.Samples[algorithmBallIndex].isHeld)
                throw new InvalidDataException($"time={row.time:R}: 알고리즘 시작 전에 두 기록이 Held로 일치하는 구간이 없습니다.");
        }
        if (lastAlgorithmHeldIndex < 0)
            throw new InvalidDataException($"time={row.time:R}: 과거의 유효한 Held Ball pose가 없습니다.");
        var source = algorithmBall.Samples[lastAlgorithmHeldIndex];
        double age = row.time - source.time;
        if (age > maxHeldPoseAgeSeconds)
            throw new InvalidDataException($"time={row.time:R}: 과거 Held pose(time={source.time:R})가 {age * 1000:F3}ms 오래되었습니다. 허용 {maxHeldPoseAgeSeconds * 1000:F1}ms.");
        // Use only an actually recorded past Held pose, even at xri_select=0 release boundary.
        // No flight pose/velocity, interpolation, or modification of row.xriSelect.
        LastPoseTime = source.time;
        LastHeldPose = new Pose(source.position, source.rotation);
        if (ball != null)
        {
            ball.Rigidbody.position = source.position;
            ball.Rigidbody.rotation = source.rotation;
            ball.transform.SetPositionAndRotation(source.position, source.rotation);
            Physics.SyncTransforms();
        }
        history.AppendReplaySample(ToMotionSample(row, LastHeldPose));
        algorithmEpisodeStarted = true;
        result.suppliedRows++;
        result.poseTime = source.time;
        result.poseAgeSeconds = age;
        return true;
    }

    public void EndAlgorithmReplay() { algorithmBall = null; algorithmEpisodeStarted = false; }

    public void BeginRecordedHeldReplay(BallTrajectoryData trajectory, ThrowMotionHistory history)
    {
        if (trajectory == null || trajectory.Samples.Count == 0) throw new InvalidDataException("Ball sample이 없습니다.");
        if (!float.IsFinite(maxHeldPoseAgeSeconds) || maxHeldPoseAgeSeconds <= 0)
            throw new InvalidDataException("Held pose의 최대 허용 지연 시간은 유한한 양수여야 합니다.");
        recordedBall = trajectory;
        recordedIndex = -1;
        previousControllerTime = double.NegativeInfinity;
        heldSegmentActive = false;
        LastPoseTime = -1;
        LastHeldPose = default;
        InputReport = new ReplayInputReport();
        history.BeginReplay();
    }

    // Causal as-of join: only a Ball row at or before this Controller time can supply pose.
    // Do not consult the next Ball row, release_event, flight pose, or recorded velocity.
    public HeldReplaySampleResult FeedRecordedHeld(ThrowSample row, ThrowMotionHistory history)
    {
        if (recordedBall == null || InputReport == null || InputReport.Complete)
            throw new InvalidOperationException("Held 입력 replay를 먼저 시작해 주세요.");
        if (double.IsNaN(row.time) || double.IsInfinity(row.time) || row.time <= previousControllerTime)
            throw new InvalidDataException("Controller replay 시각은 유한하고 엄격하게 증가해야 합니다.");
        previousControllerTime = row.time;
        while (recordedIndex + 1 < recordedBall.Samples.Count
            && recordedBall.Samples[recordedIndex + 1].time <= row.time) recordedIndex++;
        HeldReplaySampleResult result;
        double age = 0;
        if (recordedIndex < 0) result = HeldReplaySampleResult.NoPastPose;
        else
        {
            var source = recordedBall.Samples[recordedIndex];
            age = row.time - source.time;
            // Report stale state as unavailable too; never accept a stale held==false as proof.
            if (age > maxHeldPoseAgeSeconds) result = HeldReplaySampleResult.StalePose;
            else if (source.isHeld != row.xriSelect) result = HeldReplaySampleResult.StateMismatch;
            else if (!source.isHeld) result = HeldReplaySampleResult.NotHeld;
            else
            {
                result = HeldReplaySampleResult.Applied;
                LastPoseTime = source.time;
                LastHeldPose = new Pose(source.position, source.rotation);
                history.AppendReplaySample(ToMotionSample(row, LastHeldPose));
            }
        }
        InputReport.Record(result, row.time, age, !heldSegmentActive);
        heldSegmentActive = result == HeldReplaySampleResult.Applied;
        if (!heldSegmentActive)
        {
            // Never bridge release/regrab, unknown initial pose, or inconsistent rows.
            history.BeginReplay();
            LastPoseTime = -1;
            LastHeldPose = default;
        }
        return result;
    }

    public void EndRecordedHeldReplay(ThrowMotionHistory history, bool completed = true)
    {
        if (InputReport != null && recordedBall != null)
        {
            InputReport.Complete = completed;
            InputReport.Stopped = !completed;
        }
        recordedBall = null;
        heldSegmentActive = false;
        history.End();
    }

    public void ResetRecordedHeldReplay(ThrowMotionHistory history)
    {
        EndRecordedHeldReplay(history, false);
        InputReport = null;
        recordedIndex = -1;
        previousControllerTime = double.NegativeInfinity;
        LastPoseTime = -1;
        LastHeldPose = default;
        history.BeginReplay();
        history.End();
    }

    public ReplayInputReport ValidateRecordedHeldInputs(IReadOnlyList<ThrowSample> samples,
        BallTrajectoryData trajectory, ThrowMotionHistory history)
    {
        BeginRecordedHeldReplay(trajectory, history);
        bool completed = false;
        try { foreach (var row in samples) FeedRecordedHeld(row, history); completed = true; }
        finally { EndRecordedHeldReplay(history, completed); }
        return InputReport;
    }

    public void Validate(IReadOnlyList<ThrowSample> samples, double startTime)
    {
        poses.Clear();
        if (heldPoseSource == ReplayHeldPoseSource.VerifiedRigidAttach)
        {
            if (!rigidAttachVerified) throw new InvalidOperationException("잡고 있는 공의 위치·회전 관계가 검증되지 않았습니다. 동기화된 공 기록 또는 검증된 Controller와 공의 관계가 필요합니다.");
            float n = controllerToBallRotation.x*controllerToBallRotation.x + controllerToBallRotation.y*controllerToBallRotation.y + controllerToBallRotation.z*controllerToBallRotation.z + controllerToBallRotation.w*controllerToBallRotation.w;
            if (Mathf.Abs(n - 1) > 0.001f) throw new InvalidOperationException("Controller와 공의 상대 회전은 유효한 단위 Quaternion이어야 합니다.");
            return;
        }
        if (string.IsNullOrWhiteSpace(heldPoseCsvPath)) throw new InvalidOperationException("현재 Controller CSV만으로 잡고 있는 공의 정확한 위치·회전을 알 수 없습니다. 같은 시각에 기록된 공의 위치·회전 CSV를 지정해 주세요.");
        foreach (var r in EvaluationCsv.Read(heldPoseCsvPath, "time,px,py,pz,rx,ry,rz,rw".Split(',')))
            poses.Add(r["time"], new Pose(EvaluationCsv.Vector(r, "px", "py", "pz"), EvaluationCsv.Rotation(r, "rx", "ry", "rz", "rw")));
        if (!poses.ContainsKey(startTime))
            throw new InvalidDataException($"Controller의 {startTime:R}초에 대응하는 공의 위치·회전 기록이 없습니다. Baseline Ball CSV와 Controller CSV는 기록 시점이 다릅니다.");
    }

    // Only the current row is passed here; no algorithm receives the input dataset.
    public void Feed(ThrowSample row, ThrowBall ball, ThrowMotionHistory history)
    {
        if (heldPoseSource == ReplayHeldPoseSource.SynchronizedPoseCsv && !poses.ContainsKey(row.time))
            throw new InvalidDataException($"{row.time:R}초의 공 위치·회전 기록이 없어 중단했습니다. 결과는 저장하지 않았습니다.");
        Pose pose = heldPoseSource == ReplayHeldPoseSource.VerifiedRigidAttach
            ? new Pose(row.worldPosition + row.worldRotation * controllerToBallPosition, row.worldRotation * controllerToBallRotation)
            : poses[row.time];
        ball.Rigidbody.position = pose.position;
        ball.Rigidbody.rotation = pose.rotation;
        ball.transform.SetPositionAndRotation(pose.position, pose.rotation);
        Physics.SyncTransforms();
        history.AppendReplaySample(ToMotionSample(row, pose));
    }

    private ThrowMotionSample ToMotionSample(ThrowSample row, Pose pose)
    {
        return new ThrowMotionSample
        {
            time = row.time, handPosition = row.worldPosition, handRotation = row.worldRotation,
            handVelocity = velocitySource == ReplayVelocitySource.CalculatedWorld ? row.calculatedVelocity : row.runtimeVelocity,
            handAngularVelocity = velocitySource == ReplayVelocitySource.CalculatedWorld ? row.calculatedAngularVelocity : row.runtimeAngularVelocity,
            ballPosition = pose.position, ballRotation = pose.rotation,
            headPosition = row.headWorldPosition, headRotation = row.headWorldRotation,
            grip = row.grip, trigger = row.trigger
        };
    }
}
