using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class QuestScenarioSwitcherCheck
{
    private const string TestScene = "Assets/Scenes/TestMode.unity";
    private static readonly (string id, string task, int distance, int repetitions)[] Protocol =
    {
        ("01_practice_floor_10m", "floor", 10, 20),
        ("02_floor_5m", "floor", 5, 10),
        ("03_wall_5m", "wall", 5, 5),
        ("04_floor_10m", "floor", 10, 10),
        ("05_wall_10m", "wall", 10, 5),
        ("06_floor_15m", "floor", 15, 5),
        ("07_wall_15m", "wall", 15, 5)
    };

    // -executeMethod QuestScenarioSwitcherCheck.Verify -scenarioPresetDir <presets>
    public static void Verify()
    {
        string presets = Argument("-scenarioPresetDir");
        string[] files = Directory.GetFiles(presets, "*.json");
        foreach (var id in new[] { "XriBaseline", "DynamicPoR", "GripWeighted", "PhysicPoR",
                                   "StrokeRelease", "PhysicalSpeedStroke" })
            if (!File.Exists(Path.Combine(presets, id + ".json")))
                throw new FileNotFoundException("Missing Quest preset for " + id);

        var scene = EditorSceneManager.OpenPreviewScene(TestScene);
        string scratch = Path.Combine(Path.GetTempPath(), "QuestScenarioCheck-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(scratch);
            var roots = scene.GetRootGameObjects();
            var loader = roots.SelectMany(r => r.GetComponentsInChildren<ExperimentScenarioLoader>(true)).Single();
            var registry = roots.SelectMany(r => r.GetComponentsInChildren<ExperimentAlgorithmRegistry>(true)).Single();
            var experiment = roots.SelectMany(r => r.GetComponentsInChildren<ScenarioExperiment>(true)).Single();
            foreach (var file in files.OrderBy(name => name, StringComparer.Ordinal))
            {
                string id = Path.GetFileNameWithoutExtension(file);
                File.Copy(file, Path.Combine(scratch, "scenario.json"), true);
                loader.LoadFromDirectory(scratch);
                var blocks = loader.Config.blocks;
                var scheduled = experiment.AlgorithmBlocks();
                var expected = registry.Resolve(id);
                if (blocks.Length != Protocol.Length || scheduled.Length != Protocol.Length)
                    throw new InvalidDataException(id + " has an unexpected block count.");
                for (int i = 0; i < Protocol.Length; i++)
                {
                    var block = blocks[i];
                    var step = Protocol[i];
                    if (block.algorithmId != id || block.id != step.id || block.task != step.task ||
                        block.distanceM != step.distance || block.repetitions != step.repetitions ||
                        scheduled[i].algorithm != expected || scheduled[i].repetitions != step.repetitions)
                        throw new InvalidDataException($"{id} does not schedule the expected block {step.id}.");
                }
                if (id == "StrokeRelease" && expected.GetType() != typeof(StrokeReleaseThrowAlgorithm))
                    throw new InvalidDataException("StrokeRelease must use the original Stroke release component.");
                string donor = id == "PhysicalSpeedStroke" ? "Physical" :
                    id == "PhysicPoRSpeedStroke" ? "PhysicPoR" : null;
                if (donor != null && (expected is not PhysicalSpeedStrokeThrowAlgorithm hybrid ||
                    hybrid.SpeedSource != registry.Resolve(donor)))
                    throw new InvalidDataException(id + " has the wrong speed source.");
                Debug.Log($"[Quest Scenario] {id} passed ({blocks.Length} blocks, {blocks.Sum(b => b.repetitions)} throws).");
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            if (Directory.Exists(scratch))
            {
                File.Delete(Path.Combine(scratch, "scenario.json"));
                File.Delete(Path.Combine(scratch, "gt_references.json"));
                Directory.Delete(scratch);
            }
        }
    }

    private static string Argument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(args, name);
        if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith("-", StringComparison.Ordinal))
            throw new ArgumentException("Missing path after " + name);
        return args[index + 1];
    }
}
