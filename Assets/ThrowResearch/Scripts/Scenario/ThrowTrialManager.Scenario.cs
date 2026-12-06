using System;
using UnityEngine;

// Optional external scenario integration. Existing Inspector-only sessions keep
// the original lifecycle when this component reference is unassigned.
public partial class ThrowTrialManager
{
    [Header("External scenario")]
    [SerializeField] private ScenarioExperiment scenarioExperiment;
    private bool UsesExternalScenario => scenarioExperiment != null && scenarioExperiment.isActiveAndEnabled;
    private bool UsesSupportPushScenario => UsesExternalScenario && scenarioExperiment.IsSupportPushScenario;

    private string ScenarioConditionName(int index) => UsesSupportPushScenario
        ? scenarioExperiment.Config.blocks[index].algorithmId : null;

    private void RefreshSupportPushScenarioHud()
    {
        if (!UsesSupportPushScenario) return;
        if (calibrationPending || Stage == ThrowTrialStage.Error || Stage == ThrowTrialStage.Stopped ||
            Stage == ThrowTrialStage.Completed || scenarioExperiment.Config?.blocks == null ||
            CurrentBlockIndex >= scenarioExperiment.Config.blocks.Length)
        {
            guidance?.SetFourWayMode(null, false, false);
            return;
        }
        var block = scenarioExperiment.Config.blocks[CurrentBlockIndex];
        guidance?.SetFourWayMode($"{block.algorithmId} / {block.distanceM:0}m {block.task.ToUpperInvariant()}", false, false);
    }
    private string CurrentFlightInstruction => UsesExternalScenario && !calibrationPending &&
        scenarioExperiment.Config.blocks[CurrentBlockIndex].task == "wall"
            ? (UsesSupportPushScenario ? "타겟에 닿기를 기다리는 중입니다." : "Waiting for target or floor impact.") : FlightInstruction;

    private void PrepareScenarioReference()
    {
        if (!UsesExternalScenario || calibrationPending) return;
        EnsureSessionOutput();
        Vector3 forward = Vector3.ProjectOnPlane(referenceLaunchVelocity, Vector3.up).normalized;
        Vector3 start = calibrationSample != null && calibrationSample.released
            ? calibrationSample.referenceStartPosition : initialBallPose.position;
        Reference = scenarioExperiment.Prepare(CurrentBlockIndex, areaCenterPosition, forward, start,
            ball, referenceDisplay, sessionOutputFolder, Reference);
    }

    private string ScenarioLabel()
    {
        if (!UsesExternalScenario || calibrationPending || scenarioExperiment.Config?.blocks == null ||
            CurrentBlockIndex >= scenarioExperiment.Config.blocks.Length) return "";
        var b = scenarioExperiment.Config.blocks[CurrentBlockIndex];
        return $"{b.distanceM:0}m {b.task.ToUpperInvariant()} | {b.algorithmId}\n";
    }
}
