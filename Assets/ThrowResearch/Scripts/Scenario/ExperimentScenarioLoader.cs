using System;
using System.IO;
using System.Linq;
using UnityEngine;

public sealed class ExperimentScenarioLoader : MonoBehaviour
{
    [SerializeField] private ExperimentAlgorithmRegistry algorithms;
    [SerializeField] private TextAsset bundledScenario;
    [SerializeField] private TextAsset bundledGtCatalog;
    // Keep device-side AB settings separate from the original TestMode scenario.
    [SerializeField] private bool supportPushScenario;
    public bool IsSupportPushScenario => supportPushScenario;
    public ExperimentScenarioConfig Config { get; private set; }
    public GtReferenceCatalog Catalog { get; private set; }
    public string ScenarioJson { get; private set; }
    public string CatalogJson { get; private set; }
    public bool LegacyConfigUpgraded { get; private set; }
    public string OriginalScenarioJson { get; private set; }
    private int? sessionRandomSeed;
    public string ConfigDirectory => supportPushScenario
        ? Path.Combine(ThrowCsvStorage.Root, "Config", "AB_2x2_Wall10")
        : Path.Combine(ThrowCsvStorage.Root, "Config");

    public static VelocitySupportPushAlgorithm.Condition ParseSupportPushCondition(string id)
    {
        if (!Enum.TryParse(id, out VelocitySupportPushAlgorithm.Condition condition) ||
            !Enum.IsDefined(typeof(VelocitySupportPushAlgorithm.Condition), condition) || condition.ToString() != id)
            throw new ArgumentException("AB scenario algorithmId must be A0B0, A1B0, A0B1 or A1B1: " + id);
        return condition;
    }

    public void Load() => LoadFromDirectory(ConfigDirectory);

    public void LoadFromDirectory(string configDirectory)
    {
        Config = null;
        Catalog = null;
        sessionRandomSeed = null;
        ScenarioJson = ReadOrInstall(configDirectory, "scenario.json", bundledScenario);
        OriginalScenarioJson = ScenarioJson;
        CatalogJson = ReadOrInstall(configDirectory, "gt_references.json", bundledGtCatalog);
        var config = JsonUtility.FromJson<ExperimentScenarioConfig>(ScenarioJson);
        var catalog = JsonUtility.FromJson<GtReferenceCatalog>(CatalogJson);
        if (config == null || catalog == null || algorithms == null)
            throw new InvalidDataException("Scenario, GT catalog or algorithm registry is missing.");
        LegacyConfigUpgraded = config.UpgradeLegacy();
        config.Validate(algorithms, catalog);
        if (supportPushScenario)
        {
            VelocitySupportPushAlgorithm shared = null;
            foreach (var block in config.blocks)
            {
                ParseSupportPushCondition(block.algorithmId);
                if (algorithms.Resolve(block.algorithmId) is not VelocitySupportPushAlgorithm ab ||
                    (shared != null && shared != ab))
                    throw new InvalidDataException("AB conditions must resolve to the same VelocitySupportPushAlgorithm component.");
                shared = ab;
            }
        }
        ScenarioJson = JsonUtility.ToJson(config, true);
        if (LegacyConfigUpgraded)
            Debug.Log("[Scenario] Version 1 upgraded in memory: synthetic floor / measured GT wall. Config file was not overwritten.", this);
        Config = config;
        Catalog = catalog;
    }

    // Strictly one block for each distance x AB condition. Repetitions may be
    // reduced uniformly for a pilot; the bundled protocol specifies ten.
    public static ExperimentBlock[] CreateRandomizedWallOrder(ExperimentBlock[] source, int seed)
    {
        if (source == null || source.Length != 12 || source.Any(b => b == null ||
            b.task != "wall" || (b.distanceM != 5f && b.distanceM != 10f && b.distanceM != 15f) || b.repetitions < 1))
            throw new InvalidDataException("AB randomization requires twelve wall blocks at 5, 10 and 15m.");
        foreach (var b in source) ParseSupportPushCondition(b.algorithmId);
        if (source.GroupBy(b => (b.distanceM, b.algorithmId)).Count() != 12 ||
            source.Select(b => b.repetitions).Distinct().Count() != 1)
            throw new InvalidDataException("AB randomization requires unique distance/condition pairs and equal repetitions.");
        var canonical = source.OrderBy(b => b.distanceM).ThenBy(b => b.algorithmId, StringComparer.Ordinal).ToArray();
        var random = new System.Random(seed);
        // Uniform Fisher-Yates proposals; reject adjacent equal distances or
        // algorithms. A bounded retry never silently accepts an invalid order.
        for (int attempt = 0; attempt < 100000; attempt++)
        {
            var order = (ExperimentBlock[])canonical.Clone();
            for (int i = order.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
            bool valid = true;
            for (int i = 1; i < order.Length; i++)
                if (order[i].distanceM == order[i - 1].distanceM || order[i].algorithmId == order[i - 1].algorithmId)
                { valid = false; break; }
            if (valid) return order;
        }
        throw new InvalidOperationException("Unable to generate a valid AB block order within the shuffle limit.");
    }

    public void RandomizeWallSession(int seed)
    {
        if (!supportPushScenario || Config == null || sessionRandomSeed.HasValue)
            throw new InvalidOperationException("AB order can only be randomized once per loaded session.");
        Config.blocks = CreateRandomizedWallOrder(Config.blocks, seed);
        sessionRandomSeed = seed;
        ScenarioJson = JsonUtility.ToJson(Config, true);
    }

    [Serializable] private sealed class RandomizationRecord
    {
        public bool randomizationEnabled = true;
        public int randomSeed;
        public string method = "FisherYatesRejection_v1_noAdjacentDistanceOrAlgorithm";
        public string[] blockOrder;
    }

    public MonoBehaviour Resolve(int block) => algorithms.Resolve(Config.blocks[block].algorithmId);

    public void Snapshot(string folder)
    {
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "scenario_config.json"), ScenarioJson);
        if (sessionRandomSeed.HasValue)
        {
            ThrowCsvStorage.WriteNew(Path.Combine(folder, "scenario_config_before_randomization.json"), OriginalScenarioJson);
            ThrowCsvStorage.WriteNew(Path.Combine(folder, "randomization.json"), JsonUtility.ToJson(new RandomizationRecord
            {
                randomSeed = sessionRandomSeed.Value,
                blockOrder = Config.blocks.Select(b => b.id).ToArray()
            }, true));
        }
        if (LegacyConfigUpgraded)
            ThrowCsvStorage.WriteNew(Path.Combine(folder, "scenario_config_original_v1.json"), OriginalScenarioJson);
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "gt_catalog.json"), CatalogJson);
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "algorithm_ids.txt"), algorithms.DescribeIds());
    }

    private static string ReadOrInstall(string directory, string name, TextAsset bundled)
    {
        string path = Path.Combine(directory, name);
        if (!File.Exists(path))
        {
            if (bundled == null) throw new FileNotFoundException("Assign bundled configuration or supply " + path);
            ThrowCsvStorage.WriteNew(path, bundled.text);
        }
        return File.ReadAllText(path);
    }
}
