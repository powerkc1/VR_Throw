using System;
using System.IO;
using UnityEngine;

public enum ReplayVelocitySource { CalculatedWorld, RuntimeAsRecorded }

// Current Capture attach relation: held Ball root and controller world pose are
// identical. Baseline outcomes are never an input to algorithm replay.
public class ControllerReplayAdapter : MonoBehaviour
{
    public ReplayVelocitySource velocitySource = ReplayVelocitySource.CalculatedWorld;
    private bool active, episodeStarted;
    private double previousTime;

    public void BeginAlgorithmReplay(ThrowMotionHistory history, float requiredSeconds)
    {
        if (history == null) throw new ArgumentNullException(nameof(history));
        active = true;
        episodeStarted = false;
        previousTime = double.NegativeInfinity;
        history.BeginReplay();
        history.EnsureMinimumHistorySeconds(requiredSeconds);
    }

    public bool FeedAlgorithmReplay(ThrowSample row, ThrowBall ball, ThrowMotionHistory history, ProposedReplayResult result)
    {
        if (!active) throw new InvalidOperationException("Controller replay를 먼저 시작해 주세요.");
        if (!double.IsFinite(row.time) || row.time <= previousTime)
            throw new InvalidDataException("Controller replay 시각은 유한하고 엄격하게 증가해야 합니다.");
        previousTime = row.time;
        // Recorded selection establishes the initial grab only. After that,
        // deliver every row (also xri_select=0) until the algorithm finishes.
        if (!episodeStarted && !row.xriSelect)
        {
            result.initialSkippedRows++;
            return false;
        }
        var sample = new ThrowMotionSample
        {
            time = row.time,
            handPosition = row.worldPosition, handRotation = row.worldRotation,
            handVelocity = velocitySource == ReplayVelocitySource.CalculatedWorld ? row.calculatedVelocity : row.runtimeVelocity,
            handAngularVelocity = velocitySource == ReplayVelocitySource.CalculatedWorld ? row.calculatedAngularVelocity : row.runtimeAngularVelocity,
            ballPosition = row.worldPosition, ballRotation = row.worldRotation,
            headPosition = row.headWorldPosition, headRotation = row.headWorldRotation,
            grip = row.grip, trigger = row.trigger
        };
        if (!float.IsFinite(sample.ballPosition.x) || !float.IsFinite(sample.ballPosition.y)
            || !float.IsFinite(sample.ballPosition.z) || !ValidRotation(sample.ballRotation))
            throw new InvalidDataException($"time={row.time:R}: Controller 위치·회전이 유효하지 않습니다.");
        if (ball != null)
        {
            ball.Rigidbody.position = sample.ballPosition;
            ball.Rigidbody.rotation = sample.ballRotation;
            ball.transform.SetPositionAndRotation(sample.ballPosition, sample.ballRotation);
            Physics.SyncTransforms();
        }
        history.AppendReplaySample(sample);
        episodeStarted = true;
        result.suppliedRows++;
        return true;
    }

    public void EndAlgorithmReplay() { active = episodeStarted = false; }

    private static bool ValidRotation(Quaternion q)
    {
        float norm = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
        return float.IsFinite(norm) && Mathf.Abs(norm - 1f) <= 0.05f;
    }
}
