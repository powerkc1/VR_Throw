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
        history.AppendReplaySample(new ThrowMotionSample
        {
            time = row.time, handPosition = row.worldPosition, handRotation = row.worldRotation,
            handVelocity = velocitySource == ReplayVelocitySource.CalculatedWorld ? row.calculatedVelocity : row.runtimeVelocity,
            handAngularVelocity = velocitySource == ReplayVelocitySource.CalculatedWorld ? row.calculatedAngularVelocity : row.runtimeAngularVelocity,
            ballPosition = pose.position, ballRotation = pose.rotation,
            headPosition = row.headWorldPosition, headRotation = row.headWorldRotation,
            grip = row.grip, trigger = row.trigger
        });
    }
}
