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
    internal bool UsesFixedStudy => loader != null && loader.UsesFixedStudy;
    internal string ParticipantId => loader.ParticipantId;
    private int preparedBlock = -1;

    public void BeginSession()
    {
        if (loader == null || target == null || floor == null || !floor.enabled)
            throw new InvalidOperationException("Scenario loader, target and floor must be assigned.");
        if (floor is not (BoxCollider or MeshCollider) || floor.isTrigger ||
            Vector3.Dot(floor.transform.up, Vector3.up) < 0.999f)
            throw new InvalidOperationException("Scenario requires a horizontal solid box or mesh floor.");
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
        if (preparedBlock == index) return current;
        var block = Config.blocks[index];
        anchor.y = floor.bounds.max.y;
        if (UsesFixedStudy) forward = Vector3.back;
        target.Configure(block, anchor, forward, display.TrajectoryMaterial);
        string folder = Path.Combine(sessionFolder, "Reference", ThrowCsvStorage.ScenarioBlockName(index + 1));
        BlockReferenceMetadata metadata;
        var reference = UsesFixedStudy
            ? UseFixedReference(block, folder, out metadata)
            : BlockReferenceGenerator.Generate(block, loader.Catalog, target, start, ball, floor, folder, out metadata);
        ReferenceMetadata = metadata;
        preparedBlock = index;
        display.ShowScenario(reference, target);
        return reference;
    }

    private CaptureReferenceTrajectory UseFixedReference(ExperimentBlock block, string folder,
        out BlockReferenceMetadata metadata)
    {
        var task = loader.StudyTask(block.taskId);
        var reference = task.Reference;
        if ((target.Center - reference.ImpactPosition).sqrMagnitude >= .0001f)
            throw new InvalidOperationException("A scene anchor and fixed Reference target disagree: " + block.taskId);

        // Keep the snapshot byte-identical to the Reference used by Evaluation.
        ThrowCsvStorage.WriteNew(Path.Combine(folder, task.csvName), task.csv);
        metadata = new BlockReferenceMetadata
        {
            source = new GtReleaseCandidate { id = task.attempt },
            referenceMode = block.referenceMode, selection = "Fixed shared Reference " + block.taskId,
            startPlacement = "Published Evaluation Reference coordinates",
            startPosition = reference.Positions[0], targetCenter = target.Center,
            predictedContact = reference.ImpactPosition
        };
        return reference;
    }

    public void RecordImpact(BallTrajectoryData trajectory, Collider surface = null)
    {
        var impact = trajectory.Samples.LastOrDefault(s => s.impactEvent);
        if (!impact.impactEvent) throw new InvalidOperationException("Task result requires a recorded Impact event.");
        Result = UsesFixedStudy ? target.EvaluateStudyContact(impact.impactPosition, surface, floor) :
            target.Evaluate(impact.impactPosition);
    }

    internal void HideTarget() => target.Hide();

    public void SaveTask(string folder, string outcome)
    {
        var block = Config.blocks[preparedBlock];
        var record = new TaskRecord
        {
            block = block, outcome = outcome, reference = ReferenceMetadata, result = Result,
            referenceMeaning = block.referenceMode switch
            {
                "fixedCsv" => "Shared fixed Reference from measured release and Unity simulation",
                "fitTarget" => "GT-derived task-adjusted simulation",
                _ => "GT velocity at calibrated start"
            }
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
