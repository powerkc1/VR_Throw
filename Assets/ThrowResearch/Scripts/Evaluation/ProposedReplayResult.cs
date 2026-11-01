using System;

public enum ProposedReplayOutcome { Running, Success, Cancelled, InputUnavailable, Failed }

[Serializable]
public sealed class ProposedReplayResult
{
    public string trialId, reason, outputPath;
    public ProposedReplayOutcome outcome;
    public int suppliedRows, initialSkippedRows;
    public double decisionTime = -1;
    public double replayStartTime = -1;
    public bool impactComplete;
    public float requiredHistorySeconds;
    public ThrowState launchState;
}
