using System;

public enum ProposedReplayOutcome { Running, Success, Cancelled, InputUnavailable, Failed }

[Serializable]
public sealed class ProposedReplayResult
{
    public string trialId, reason, outputPath;
    public ProposedReplayOutcome outcome;
    public int suppliedRows, initialSkippedRows, recordedStateMismatchRows, recordedUnheldRows;
    public double thresholdTime = -1, decisionTime = -1, baselineReleaseTime = -1;
    public double poseTime = -1, poseAgeSeconds, replayStartTime = -1;
    public bool thresholdRowDelivered, thresholdXriSelect, impactComplete;
    public float requiredHistorySeconds;
    public ThrowState launchState;
}
