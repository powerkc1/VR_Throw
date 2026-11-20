using System;
using UnityEngine;

// Optional external scenario integration. Existing Inspector-only sessions keep
// the original lifecycle when this component reference is unassigned.
public partial class ThrowTrialManager
{
    [Header("External scenario")]
    [SerializeField] private ScenarioExperiment scenarioExperiment;
    private bool UsesExternalScenario => scenarioExperiment != null && scenarioExperiment.isActiveAndEnabled;
    private string CurrentFlightInstruction => UsesExternalScenario && !calibrationPending &&
        scenarioExperiment.Config.blocks[CurrentBlockIndex].task == "wall"
            ? "Waiting for target or floor impact." : FlightInstruction;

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
