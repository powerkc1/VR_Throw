using System;
using UnityEngine;

/// <summary>
/// First Quest milestone: R1 virtual middle-finger release + XRI's native V0.
/// Kept separate from existing ProposedCThrowAlgorithm (offline replay).
/// No proposed velocity or post-release correction is used here.
/// </summary>
[RequireComponent(typeof(R1VirtualMiddleFingerModel))]
public sealed class R1V0ThrowAlgorithm : MonoBehaviour, IThrowAlgorithm,
    IThrowHistoryRequirement, IThrowAlgorithmDiagnostics
{
    [SerializeField] private ThrowBall ball;
    [SerializeField] private ThrowMotionHistory motionHistory;
    [SerializeField] private R1VirtualMiddleFingerModel fingerModel;
    [SerializeField] private R1HeldBallVisual visual;

    private bool active;
    private bool detachmentScheduled;
    public float RequiredHistorySeconds => 0.65f;
    public string LastFailureReason { get; private set; }
    public ReleasePointDecision LastRelease { get; private set; }
    public R1VirtualMiddleFingerModel FingerModel => fingerModel != null
        ? fingerModel : (fingerModel = GetComponent<R1VirtualMiddleFingerModel>());

    public void Configure(ThrowBall selectedBall, ThrowMotionHistory history, R1HeldBallVisual selectedVisual)
    {
        if (active) throw new InvalidOperationException("Cannot reconfigure R1 during a throw.");
        ball = selectedBall;
        motionHistory = history;
        visual = selectedVisual;
    }

    public void BeginThrow()
    {
        if (ball == null || motionHistory == null || FingerModel == null)
            throw new InvalidOperationException("Connect the Ball, ThrowMotionHistory and R1 finger model.");
        if (visual == null) visual = ball.GetComponent<R1HeldBallVisual>();
        if (visual == null) throw new InvalidOperationException("Ball needs R1HeldBallVisual.");
        LastFailureReason = null;
        LastRelease = default;
        detachmentScheduled = false;
        visual.ClearPreview();
        FingerModel.Begin(ball, motionHistory);
        active = true;
    }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active) return false;
        if (history != motionHistory)
            throw new InvalidOperationException("R1 history differs from the configured history.");

        bool final = FingerModel.Tick(history, out ReleasePointDecision release);
        if (FingerModel.IsOpening)
            visual.Preview(FingerModel.CurrentWorldOffset);
        if (!final) return false;
        LastRelease = release;
        active = false;
        if (!release.success)
        {
            LastFailureReason = release.failureReason;
            Debug.LogWarning("[R1V0] Cancel: " + LastFailureReason, this);
            decision = ThrowDecision.Cancel();
            return true;
        }

        // V0 velocity is ALWAYS computed by XRI on native detach; the modeled
        // R1 center is imposed after detach without replacing that velocity.
        detachmentScheduled = true;
        visual.Preview(FingerModel.CurrentWorldOffset);
        decision = ThrowDecision.XriNativeAtPose(release.ballPosition, release.ballRotation);
        Debug.Log($"[R1V0] Release t={release.time:F4}, onset={release.openingOnsetTime:F4}, " +
            $"open={FingerModel.Openness:F2}, travel={FingerModel.DistanceAlongFinger:F3} m", this);
        return true;
    }

    public void EndThrow()
    {
        active = false;
        if (!detachmentScheduled && visual != null) visual.ClearPreview();
        FingerModel?.End();
    }
}
