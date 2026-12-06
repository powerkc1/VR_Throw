using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed class ScenarioExperiment : MonoBehaviour
{
    [SerializeField] private ExperimentScenarioLoader loader;
    [SerializeField] private ThrowTaskTarget target;
    [SerializeField] private Collider floor;
    public ExperimentScenarioConfig Config => loader.Config;
    public bool IsSupportPushScenario => loader != null && loader.IsSupportPushScenario;
    private readonly Dictionary<string, (CaptureReferenceTrajectory trajectory, BlockReferenceMetadata metadata)> sharedReferences = new();

    private static string ReferenceKey(ExperimentBlock block)
    {
        var key = JsonUtility.FromJson<ExperimentBlock>(JsonUtility.ToJson(block));
        key.id = null;
        key.algorithmId = null;
        key.repetitions = 0;
        return JsonUtility.ToJson(key);
    }

    public void ApplyAlgorithmCondition(int index, MonoBehaviour algorithm)
    {
        if (!IsSupportPushScenario) return;
        if (algorithm is not VelocitySupportPushAlgorithm ab || loader.Resolve(index) != ab)
            throw new InvalidOperationException("AB scenario algorithm mismatch.");
        ab.SetCondition(ExperimentScenarioLoader.ParseSupportPushCondition(Config.blocks[index].algorithmId));
    }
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
        if (IsSupportPushScenario)
            loader.RandomizeWallSession(BitConverter.ToInt32(Guid.NewGuid().ToByteArray(), 0) & int.MaxValue);
        target.Hide();
        preparedBlock = -1;
        sharedReferences.Clear();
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
        string folder = Path.Combine(sessionFolder, "Reference", ThrowCsvStorage.ScenarioBlockName(index+1));
        string key = IsSupportPushScenario ? ReferenceKey(block) : null;
        CaptureReferenceTrajectory reference;
        BlockReferenceMetadata metadata;
        if (key != null && sharedReferences.TryGetValue(key, out var cached))
        {
            // The calibrated start and ball physics stay fixed for the session. Copy the
            // first reference verbatim so all four AB conditions have the same SHA-256.
            string csv = File.ReadAllText(cached.trajectory.Source);
            string path = Path.Combine(folder, block.id + "_reference_ball.csv");
            reference = CaptureReferenceTrajectory.Parse(csv, path);
            if (reference.Sha256 != cached.trajectory.Sha256)
                throw new InvalidDataException("Shared AB reference changed during the session.");
            metadata = cached.metadata;
            ThrowCsvStorage.WriteNew(path, csv);
            ThrowCsvStorage.WriteNew(Path.Combine(folder, block.id + "_reference_metadata.json"), JsonUtility.ToJson(metadata, true));
        }
        else
        {
            reference = BlockReferenceGenerator.Generate(block, loader.Catalog, target, start, ball, floor, folder, out metadata);
            if (key != null) sharedReferences.Add(key, (reference, metadata));
        }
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
