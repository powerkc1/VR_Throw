using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Checks the bundled automatic scenario in a temporary config directory.
// Does not touch the device/Editor persistent config, start a throw or save scenes.
public static class SupportPushScenarioEditorChecks
{
    private const string ScenePath = "Assets/Scenes/TestMode_AB_2x2_Scenario.unity";
    private const string OriginalConfig = "Assets/ThrowResearch/Scripts/Scenario/Defaults/scenario.json";
    [MenuItem("Throw Research/Validate AB Distance Scenario")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run AB scenario validation outside Play Mode.");
        string directory = Path.Combine(Path.GetTempPath(), "VRThrow_AB_" + Guid.NewGuid().ToString("N"));
        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
        try
        {
            var roots = scene.GetRootGameObjects();
            foreach (var item in roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true)))
                Check(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject) == 0, "Missing script: " + item.name);
            var ab = roots.SelectMany(root => root.GetComponentsInChildren<VelocitySupportPushAlgorithm>(true)).Single();
            var selector = roots.SelectMany(root => root.GetComponentsInChildren<SupportPushModeSelector>(true)).Single();
            var manager = roots.SelectMany(root => root.GetComponentsInChildren<ThrowTrialManager>(true)).Single();
            var loader = roots.SelectMany(root => root.GetComponentsInChildren<ExperimentScenarioLoader>(true)).Single();
            var experiment = roots.SelectMany(root => root.GetComponentsInChildren<ScenarioExperiment>(true)).Single();
            var managerFields = new SerializedObject(manager);
            Check(!selector.enabled, "manual selector must be disabled");
            Check(!managerFields.FindProperty("manualAlgorithmSelection").boolValue, "automatic blocks");
            Check(managerFields.FindProperty("calibrateBeforeScenario").boolValue, "calibration enabled");
            Check(managerFields.FindProperty("unrecordedPracticeThrows").intValue > 0, "unrecorded baseline practice enabled");
            Check(managerFields.FindProperty("allowNextParticipant").boolValue, "next participant enabled");
            Check(managerFields.FindProperty("scenarioExperiment").objectReferenceValue == experiment, "scenario link");
            Check(loader.IsSupportPushScenario && experiment.IsSupportPushScenario, "AB config isolation");
            Check(loader.ConfigDirectory.EndsWith(Path.Combine("Config", "AB_2x2_Wall10")), "separate config folder");
            var experimentFields = new SerializedObject(experiment);
            Check(experimentFields.FindProperty("loader").objectReferenceValue == loader, "loader link");
            Check(experimentFields.FindProperty("target").objectReferenceValue is ThrowTaskTarget, "target link");
            Check(experimentFields.FindProperty("floor").objectReferenceValue is MeshCollider, "floor link");
            loader.LoadFromDirectory(directory);
            var sourceAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(OriginalConfig);
            Check(sourceAsset != null, "original scenario asset");
            var original = JsonUtility.FromJson<ExperimentScenarioConfig>(sourceAsset.text);
            var conditions = Enum.GetValues(typeof(VelocitySupportPushAlgorithm.Condition)).Cast<VelocitySupportPushAlgorithm.Condition>().ToArray();
            var blocks = loader.Config.blocks;
            var wallTasks = original.blocks.Where(b => b.task == "wall").ToArray();
            Check(wallTasks.Select(b => b.distanceM).SequenceEqual(new[] { 5f, 10f, 15f }), "original wall distances");
            Check(blocks.Length == wallTasks.Length * conditions.Length && blocks.Length == 12, "four conditions per wall task");
            Check(blocks.Sum(b => b.repetitions) == 120, "repetition totals");
            for (int i = 0; i < blocks.Length; i++)
            {
                var b = blocks[i];
                var expected = wallTasks[i / conditions.Length];
                var condition = conditions[i % conditions.Length];
                Check(loader.Resolve(i) == ab, "shared component " + b.id);
                Check(ExperimentScenarioLoader.ParseSupportPushCondition(b.algorithmId) == condition, "condition " + b.id);
                Check(b.distanceM == expected.distanceM && b.task == expected.task && b.repetitions == 10 &&
                    b.targetHeightM == expected.targetHeightM && b.targetWidthM == expected.targetWidthM &&
                    b.targetSizeM == expected.targetSizeM && b.floorRadiusM == expected.floorRadiusM &&
                    b.referenceId == expected.referenceId && b.referenceMode == expected.referenceMode &&
                    b.toleranceM == expected.toleranceM, "original task parameters " + b.id);
                var snapshot = JsonUtility.FromJson<VelocitySupportPushAlgorithm.Report>(ab.SnapshotScenarioSettings(condition));
                Check(snapshot.condition == condition.ToString(), "block settings snapshot " + b.id);
                // Sigmoid prototype parameters are inspectable; users can deliberately switch back to legacy modes.
                if (snapshot.useSigmoid)
                {
                    Check(snapshot.algorithmVariant == "sigmoid_ab_v1", "sigmoid mode snapshot");
                    Check(snapshot.sigmoidAMaxDegrees >= 0 && snapshot.sigmoidAWidth > 0 && snapshot.sigmoidACenter >= 0,
                        "sigmoid A parameters");
                    Check(snapshot.sigmoidBMaxSpeed > 0 && snapshot.sigmoidBWidth > 0 && snapshot.sigmoidBTau > 0 &&
                        snapshot.sigmoidBCenter >= 0 && snapshot.sigmoidBMaxAcceleration > 0, "sigmoid B parameters");
                }
            }
            for (int seed = 0; seed < 64; seed++)
            {
                var order = ExperimentScenarioLoader.CreateRandomizedWallOrder(blocks, seed);
                Check(order.Select(b => b.id).OrderBy(id => id).SequenceEqual(blocks.Select(b => b.id).OrderBy(id => id)), "random order preserves all blocks");
                Check(order.Zip(order.Skip(1), (a, b) => a.distanceM != b.distanceM && a.algorithmId != b.algorithmId).All(ok => ok), "no adjacent equal distance or algorithm");
                Check(order.Select(b => b.id).SequenceEqual(ExperimentScenarioLoader.CreateRandomizedWallOrder(blocks, seed).Select(b => b.id)), "seed reproducibility");
            }
            loader.RandomizeWallSession(42);
            Check(loader.Config.blocks.Zip(loader.Config.blocks.Skip(1), (a, b) => a.distanceM != b.distanceM && a.algorithmId != b.algorithmId).All(ok => ok), "loaded session randomized");
            string snapshotFolder = Path.Combine(directory, "snapshot");
            loader.Snapshot(snapshotFolder);
            Check(File.Exists(Path.Combine(snapshotFolder, "randomization.json")), "seed and order snapshot");
            var saved = JsonUtility.FromJson<ExperimentScenarioConfig>(File.ReadAllText(Path.Combine(snapshotFolder, "scenario_config.json")));
            Check(saved.blocks.Select(b => b.id).SequenceEqual(loader.Config.blocks.Select(b => b.id)), "actual order snapshot");
            Debug.Log($"AB distance scenario validation passed: {blocks.Length} blocks, {blocks.Sum(b => b.repetitions)} trials. Run Quest to validate reference generation, impacts and AB timing.");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
            if (opened) EditorSceneManager.CloseScene(scene, true);
        }
    }
    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException("AB distance scenario: " + message);
    }
}
