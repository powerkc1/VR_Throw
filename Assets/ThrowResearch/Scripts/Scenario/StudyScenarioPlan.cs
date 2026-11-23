using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

[Serializable]
internal sealed class StudyScenarioPlan
{
    public int version;
    public string participantId;
    public string[] algorithmOrder;
    public string practiceTaskId;
    public int practiceRepetitions, assessmentRepetitions;

    [Serializable] private sealed class Catalog { public Task[] tasks; }

    [Serializable]
    internal sealed class Task
    {
        public string id, surface, attempt, csvName, csv;
        public float distance, height;
        public Vector3 contact;
        internal CaptureReferenceTrajectory Reference { get; set; }
    }

    public ExperimentScenarioConfig Build(ExperimentAlgorithmRegistry registry, string catalogJson,
        out Dictionary<string, Task> tasks)
    {
        if (version != 1 || algorithmOrder == null || algorithmOrder.Length == 0 ||
            algorithmOrder.Any(string.IsNullOrWhiteSpace) ||
            algorithmOrder.Distinct(StringComparer.Ordinal).Count() != algorithmOrder.Length ||
            practiceRepetitions is < 1 or > 10000 || assessmentRepetitions is < 1 or > 10000 ||
            string.IsNullOrWhiteSpace(practiceTaskId))
            throw new InvalidDataException("Invalid fixed study scenario: check algorithmOrder, practice task and repetitions.");

        var catalog = JsonUtility.FromJson<Catalog>(catalogJson)?.tasks;
        if (catalog == null || catalog.Length != 6)
            throw new InvalidDataException("Fixed study requires six shared references.");

        tasks = new Dictionary<string, Task>(StringComparer.Ordinal);
        var attempts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var task in catalog)
        {
            if (task == null || string.IsNullOrWhiteSpace(task.id) ||
                task.surface is not ("floor" or "wall") || !task.id.StartsWith(task.surface + "_", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(task.attempt) || !attempts.Add(task.attempt) ||
                !float.IsFinite(task.distance) || task.distance <= 0 ||
                !float.IsFinite(task.height) || task.height < 0 ||
                string.IsNullOrWhiteSpace(task.csvName) || !tasks.TryAdd(task.id, task))
                throw new InvalidDataException("Invalid or duplicate task in the shared Reference catalog.");
            task.Reference = CaptureReferenceTrajectory.Parse(task.csv, "Fixed study:" + task.csvName);
            if ((task.Reference.ImpactPosition - task.contact).sqrMagnitude >= .0001f)
                throw new InvalidDataException("Reference impact and catalog differ for " + task.id);
        }

        if (catalog.Count(task => task.surface == "floor") != 3 || !tasks.TryGetValue(practiceTaskId, out var practice))
            throw new InvalidDataException("Fixed study needs three floor tasks, three wall tasks and a catalog practice task.");

        var blocks = new List<ExperimentBlock>();
        for (int i = 0; i < algorithmOrder.Length; i++)
        {
            string algorithm = algorithmOrder[i];
            registry.Resolve(algorithm);
            blocks.Add(CreateBlock(i + 1, algorithm, "practice", practice, practiceRepetitions));
            foreach (var task in catalog)
                blocks.Add(CreateBlock(i + 1, algorithm, "assessment", task, assessmentRepetitions));
        }
        return new ExperimentScenarioConfig { blocks = blocks.ToArray() };
    }

    private static ExperimentBlock CreateBlock(int condition, string algorithm, string phase, Task task,
        int repetitions) => new ExperimentBlock
    {
        id = $"condition_{condition:D2}_{phase}_{task.id}",
        conditionIndex = condition, algorithmId = algorithm, phase = phase, taskId = task.id,
        task = task.surface, distanceM = task.distance, targetHeightM = task.height,
        repetitions = repetitions, referenceMode = "fixedCsv", referenceId = task.attempt
    };
}
