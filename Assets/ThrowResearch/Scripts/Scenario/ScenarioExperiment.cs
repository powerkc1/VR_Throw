using System;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed class ScenarioExperiment : MonoBehaviour
{
    [SerializeField] private ExperimentScenarioLoader loader;
    [SerializeField] private ThrowTaskTarget target;
    [SerializeField] private Collider floor;
    public ExperimentScenarioConfig Config => loader.Config;
    public BlockReferenceMetadata ReferenceMetadata { get; private set; }
    public ThrowTaskResult Result { get; private set; }
    private int preparedBlock = -1;

    public void BeginSession()
    {
        if (loader == null || target == null || floor == null || !floor.enabled)
            throw new InvalidOperationException("Scenario loader, target and floor must be assigned.");
        if (floor is not MeshCollider || Vector3.Dot(floor.transform.up, Vector3.up) < 0.999f)
            throw new InvalidOperationException("Scenario requires a horizontal MeshCollider floor.");
        loader.Load();
        target.Hide();
        preparedBlock = -1;
        ReferenceMetadata = null;
        Result = null;
    }

    public ThrowScenarioBlock[] AlgorithmBlocks() => Config.blocks.Select((b, i) =>
        new ThrowScenarioBlock { algorithm = loader.Resolve(i), repetitions = b.repetitions }).ToArray();

    public void Snapshot(string folder) => loader.Snapshot(folder);

    public CaptureReferenceTrajectory Prepare(int index, Vector3 anchor, Vector3 forward, Vector3 start,
        ThrowBall ball, TrialReferenceDisplay display, string sessionFolder, CaptureReferenceTrajectory current)
    {
        Result = null;
        target.ClearImpact();
        if (preparedBlock == index) return current;
        var block = Config.blocks[index];
        anchor.y = floor.bounds.max.y;
        target.Configure(block, anchor, forward, display.TrajectoryMaterial);
        var reference = BlockReferenceGenerator.Generate(block, loader.Catalog, target, start, ball, floor,
            Path.Combine(sessionFolder, "Reference", ThrowCsvStorage.ScenarioBlockName(index+1)), out var metadata);
        ReferenceMetadata = metadata;
        preparedBlock = index;
        display.ShowScenario(reference, target);
        return reference;
    }

    public void RecordImpact(BallTrajectoryData trajectory)
    {
        var impact = trajectory.Samples.LastOrDefault(s => s.impactEvent);
        if (!impact.impactEvent) throw new InvalidOperationException("Task result requires a recorded Impact event.");
        Result = target.Evaluate(impact.impactPosition);
        target.ShowImpact(Result);
    }

    public void SaveTask(string folder, string outcome)
    {
        var block = Config.blocks[preparedBlock];
        var record = new TaskRecord
        {
            block = block, outcome = outcome, reference = ReferenceMetadata, result = Result,
            referenceMeaning = ReferenceMetadata.hasGtSource
                ? "Unscaled GT forward/up release velocity at calibrated start; measured flight/hand answer not provided"
                : "Synthetic floor trajectory from minimum-speed ballistic seed, refined in Unity physics; no GT source"
        };
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "task_metadata.json"), JsonUtility.ToJson(record, true));
    }

    private void OnDisable()
    {
        if (target != null) target.Hide();
    }

    [Serializable] private sealed class TaskRecord
    {
        public ExperimentBlock block;
        public string outcome, referenceMeaning;
        public BlockReferenceMetadata reference;
        public ThrowTaskResult result;
    }
}
