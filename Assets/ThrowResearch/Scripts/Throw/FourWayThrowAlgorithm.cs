using System;
using UnityEngine;

/// <summary>
/// Runtime 2x2 switcher. R0=XRI's normal release rule; R1=virtual finger;
/// V0=XRI's native detach velocity; V1=path direction + arm speed.
/// No preexisting offline C/Proposed replay algorithms are modified.
/// </summary>
public sealed class FourWayThrowAlgorithm : MonoBehaviour, IThrowAlgorithm,
    IThrowHistoryRequirement, IThrowAlgorithmDiagnostics, IThrowConditionInfo
{
    public enum Condition { R0V0 = 0, R1V0 = 1, R0V1 = 2, R1V1 = 3 }
    [Header("Current condition (change only before grabbing)")]
    [SerializeField] private Condition condition = Condition.R0V0;
    [SerializeField] private bool followThroughEnabled = true;
    [Header("References")]
    [SerializeField] private ThrowBall ball;
    [SerializeField] private ThrowMotionHistory history;
    [SerializeField] private XriBaselineThrowAlgorithm r0;
    [SerializeField] private R1VirtualMiddleFingerModel r1;
    [SerializeField] private R1HeldBallVisual heldVisual;
    [SerializeField] private V1InitialVelocityModel v1;
    [SerializeField] private V1FollowThroughCorrector followThrough;

    private readonly V1BallPathHistory path = new V1BallPathHistory();
    private bool active, r1PreviewPending;
    public float RequiredHistorySeconds => 0.80f;
    public Condition CurrentCondition => condition;
    public bool FollowThroughEnabled => followThroughEnabled;
    public bool PostCorrectionConfiguredForCondition => UsesV1 && followThroughEnabled;
    public string ConditionName => condition.ToString();
    public string LastFailureReason { get; private set; }
    public string LastVelocityInfo { get; private set; }
    public ReleasePointDecision LastRelease { get; private set; }
    public V1BallPathHistory CapturedPath => path;

    public void SetCondition(Condition value)
    {
        if (active || (ball != null && ball.IsHeld))
            throw new InvalidOperationException("Change the throw condition BEFORE grabbing a ball.");
        if (!Enum.IsDefined(typeof(Condition), value)) throw new ArgumentOutOfRangeException(nameof(value));
        condition = value;
        followThrough?.CancelCorrection();
    }
    public void SetFollowThroughEnabled(bool enabled)
    {
        if (active || (ball != null && ball.IsHeld))
            throw new InvalidOperationException("Toggle correction BEFORE grabbing a ball.");
        followThroughEnabled = enabled;
    }

    public void BeginThrow()
    {
        if (ball == null || history == null || r0 == null || r1 == null || v1 == null ||
            followThrough == null || heldVisual == null)
            throw new InvalidOperationException("FourWayThrowAlgorithm scene references are incomplete.");
        if (!history.HasSamples) throw new InvalidOperationException("No controller sample at grab.");
        LastFailureReason = null;
        LastVelocityInfo = null;
        LastRelease = default;
        path.Clear();
        followThrough.CancelCorrection();
        heldVisual.ClearPreview();
        r1PreviewPending = false;
        if (UsesR1) r1.Begin(ball, history);
        else r0.BeginThrow();
        active = true;
    }

    private bool UsesR1 => condition == Condition.R1V0 || condition == Condition.R1V1;
    private bool UsesV1 => condition == Condition.R0V1 || condition == Condition.R1V1;

    public bool TryDecide(ThrowMotionHistory samples, out ThrowDecision decision)
    {
        decision = default;
        if (!active || samples == null || !samples.HasSamples) return false;
        if (samples != history) throw new InvalidOperationException("FourWay history reference mismatch.");
        bool finished;
        ReleasePointDecision release;
        if (UsesR1)
        {
            finished = r1.Tick(samples, out release);
            if (r1.IsOpening) heldVisual.Preview(r1.CurrentWorldOffset);
            // Critical: V1 takes the visible R1 BALL CENTER, not the XRI root.
            path.Add(samples.Latest.time, samples.Latest.ballPosition + r1.CurrentWorldOffset);
        }
        else
        {
            finished = r0.TryDecide(samples, out _);
            path.Add(samples.Latest.time, samples.Latest.ballPosition);
            var current = samples.Latest;
            release = ReleasePointDecision.Success(current.time, double.NaN,
                current.ballPosition, current.ballRotation);
        }
        if (!finished) return false;
        active = false;
        LastRelease = release;
        if (!release.success)
        {
            LastFailureReason = release.failureReason;
            decision = ThrowDecision.Cancel();
            Debug.LogWarning("[FourWay " + ConditionName + "] " + LastFailureReason, this);
            return true;
        }
        if (!UsesV1)
        {
            if (UsesR1)
            {
                r1PreviewPending = true;
                decision = ThrowDecision.XriNativeAtPose(release.ballPosition, release.ballRotation);
            }
            else decision = ThrowDecision.XriNative();
            LastVelocityInfo = "XRI native V0";
            return true;
        }
        if (!v1.TryEstimate(samples, path, release, out ThrowState state, out string failure))
        {
            LastFailureReason = failure;
            decision = ThrowDecision.Cancel();
            Debug.LogWarning("[FourWay " + ConditionName + "] Cancel: " + failure, this);
            return true;
        }
        if (followThroughEnabled)
            followThrough.ArmForNextV1Throw(V1InitialVelocityModel.EstimateReleaseHandVelocity(samples));
        if (UsesR1) r1PreviewPending = true;
        LastVelocityInfo = $"V1 direction={state.velocity.normalized}, speed={state.velocity.magnitude:F2}m/s, correction={(followThroughEnabled ? "ON" : "OFF")}";
        decision = ThrowDecision.Override(state);
        Debug.Log($"[FourWay {ConditionName}] t={release.time:F4}, {LastVelocityInfo}", this);
        return true;
    }

    public void EndThrow()
    {
        active = false;
        r0?.EndThrow();
        r1?.End();
        if (!r1PreviewPending) heldVisual?.ClearPreview();
        // The scheduled XRI detach / override will clear the visual next frame.
        r1PreviewPending = false;
        // Do not cancel armed follow-through here: ThrowController calls
        // EndThrow before ThrowBall's post-detach state override coroutine.
    }
}
