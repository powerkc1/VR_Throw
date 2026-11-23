using System;
using UnityEngine;

/// <summary>
/// Final C (C-prime) entry point for both managed Live throws and CSV replay.
/// Composes main's unchanged release/velocity models behind IThrowAlgorithm.
/// The former two-button/fixed-frame implementation has been replaced entirely.
/// </summary>
[RequireComponent(typeof(ProposedReleasePointModel), typeof(ProposedVelocityModel))]
public sealed class ProposedCThrowAlgorithm : MonoBehaviour, IThrowAlgorithm,
    IThrowHistoryRequirement, IThrowAlgorithmDiagnostics
{
    [Header("Shared Live / Replay context")]
    [SerializeField] private ThrowBall ball;
    [SerializeField] private ThrowMotionHistory motionHistory;
    [SerializeField] private ProposedReleasePointModel releaseModel;
    [SerializeField] private ProposedVelocityModel velocityModel;

    private bool active;
    public string LastFailureReason { get; private set; }
    public ReleasePointDecision LastRelease { get; private set; }
    public ProposedReleasePointModel ReleaseModel => releaseModel != null ? releaseModel
        : (releaseModel = GetComponent<ProposedReleasePointModel>());
    public ProposedVelocityModel VelocityModel => velocityModel != null ? velocityModel
        : (velocityModel = GetComponent<ProposedVelocityModel>());
    public float RequiredHistorySeconds => VelocityModel != null ? VelocityModel.RequiredHistorySeconds : 0;

    // Scene setup only. The decision path reads motion samples, not Ball CSV,
    // XRI callbacks or a runner-specific clock.
    public void Configure(ThrowBall selectedBall, ThrowMotionHistory history)
    {
        if (active) throw new InvalidOperationException("Finish the active throw before configuring C-prime.");
        ball = selectedBall;
        motionHistory = history;
    }

    public void BeginThrow()
    {
        LastFailureReason = null;
        LastRelease = default;
        active = false;
        if (ball == null || motionHistory == null || ReleaseModel == null || VelocityModel == null)
            throw new InvalidOperationException("C′의 Ball, Motion History 및 두 계산 모델을 연결해 주세요.");
        // Live already has its first grab sample. Replay may start empty;
        // in either case Begin runs BEFORE any subsequent release decision.
        ReleaseModel.Begin(ball, motionHistory);
        active = true;
    }

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active) return false;
        if (history != motionHistory)
            throw new InvalidOperationException("C′에 설정한 Motion History와 실행 입력이 다릅니다.");
        if (!ReleaseModel.Tick(history, out ReleasePointDecision release)) return false;
        LastRelease = release;
        active = false;
        if (!release.success) return Cancel(release.failureReason, out decision);
        if (!VelocityModel.TryEstimate(history, release, out ThrowState state, out string reason))
            return Cancel(reason, out decision);
        decision = ThrowDecision.Override(state);
        return true;
    }

    private bool Cancel(string reason, out ThrowDecision decision)
    {
        LastFailureReason = reason;
        decision = ThrowDecision.Cancel();
        return true;
    }

    public void EndThrow()
    {
        active = false;
        if (ReleaseModel != null) ReleaseModel.End();
    }
}
