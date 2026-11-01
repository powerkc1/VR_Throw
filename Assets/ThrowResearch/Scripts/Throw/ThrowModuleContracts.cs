using System;
using UnityEngine;

// Separate research factors. XRI-native velocity must be executed by XRI Detach,
// not reimplemented or approximated by a user-written estimator.
public enum ReleaseModelKind { Xri = 0, Proposed = 1 }
public enum VelocityModelKind { Xri = 0, Proposed = 1 }

[Serializable]
public struct ReleasePointDecision
{
    public bool success;
    public double time;
    public double openingOnsetTime;
    public Vector3 ballPosition;
    public Quaternion ballRotation;
    public string failureReason;

    public static ReleasePointDecision Success(double time, double onset,
        Vector3 position, Quaternion rotation) => new ReleasePointDecision
        { success = true, time = time, openingOnsetTime = onset,
          ballPosition = position, ballRotation = rotation };

    public static ReleasePointDecision Fail(double time, string reason) =>
        new ReleasePointDecision { time = time, failureReason = reason };
}

public interface IReleasePointModel
{
    void Begin(ThrowBall ball, ThrowMotionHistory history);
    // A true return means the decision is final (success OR cancellation).
    bool Tick(ThrowMotionHistory history, out ReleasePointDecision decision);
    void End();
}

public interface IInitialVelocityModel
{
    bool UsesNativeXriDetach { get; }
    bool TryEstimate(ThrowMotionHistory history, ReleasePointDecision release,
        out ThrowState state, out string failureReason);
}
