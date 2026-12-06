using System;

[Serializable]
public sealed class EvaluationTrialMetadata
{
    public string sessionId, referenceSource, referenceSha256, throwMode, outcome, timestampUtc;
    public int iteration, attempt, scenarioBlock;
    // Optional fields in newer captures; old captures leave conditionName empty.
    public string conditionName;
    public bool postCorrectionConfiguredForCondition;
    public int layoutVersion;
    public string trialId;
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
