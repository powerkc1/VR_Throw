using System;

[Serializable]
public sealed class EvaluationTrialMetadata
{
    public string sessionId, referenceSource, referenceSha256, throwMode, outcome, timestampUtc;
    public int iteration, attempt;
}

// Original metadata text is retained, including fields unknown to this version.
public sealed class EvaluationAttemptInput
{
    public string FolderPath { get; }
    public string TrialId { get; }
    public string ControllerPath { get; }
    public string BallPath { get; }
    public string MetadataPath { get; }
    public string MetadataJson { get; }
    public EvaluationTrialMetadata Metadata { get; }

    public EvaluationAttemptInput(string folder, string id, string controller, string ball,
        string metadataPath, string json, EvaluationTrialMetadata metadata)
    {
        FolderPath = folder; TrialId = id; ControllerPath = controller; BallPath = ball;
        MetadataPath = metadataPath; MetadataJson = json; Metadata = metadata;
    }
}

public enum HeldReplaySampleResult { Applied, NotHeld, NoPastPose, StateMismatch, StalePose }

[Serializable]
public sealed class ReplayInputReport
{
    public int processed, appliedHeld, notHeld, noPastPose, stateMismatch, stalePose, heldSegments;
    public double maximumUsedPoseAgeSeconds;
    public double firstAppliedTime = -1, lastAppliedTime = -1;
    public string firstIssue;
    public bool Complete { get; internal set; }
    public bool Stopped { get; internal set; }
    public int UnavailableSamples => noPastPose + stateMismatch + stalePose;

    internal void Record(HeldReplaySampleResult result, double time, double age, bool startsSegment)
    {
        processed++;
        switch (result)
        {
            case HeldReplaySampleResult.Applied:
                appliedHeld++;
                if (firstAppliedTime < 0) firstAppliedTime = time;
                lastAppliedTime = time;
                maximumUsedPoseAgeSeconds = Math.Max(maximumUsedPoseAgeSeconds, age);
                if (startsSegment) heldSegments++;
                break;
            case HeldReplaySampleResult.NotHeld: notHeld++; break;
            case HeldReplaySampleResult.NoPastPose: noPastPose++; break;
            case HeldReplaySampleResult.StateMismatch: stateMismatch++; break;
            case HeldReplaySampleResult.StalePose: stalePose++; break;
        }
        if (firstIssue == null && result != HeldReplaySampleResult.Applied && result != HeldReplaySampleResult.NotHeld)
            firstIssue = $"time={time:R}, {result}";
    }

    public string Summary => $"입력 {(Complete ? "검증 완료" : Stopped ? "중단" : "재생 중")}: {processed}행, Held 공급 {appliedHeld}행/{heldSegments}구간, "
        + $"과거 pose 없음 {noPastPose}, 상태 불일치 {stateMismatch}, 오래된 pose {stalePose}. "
        + "일치하는 Held 구간만 사용합니다. Algorithm C는 실행하지 않았습니다.";
}
