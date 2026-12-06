using System;
using System.IO;
using UnityEngine;

public sealed class ExperimentScenarioLoader : MonoBehaviour
{
    [SerializeField] private ExperimentAlgorithmRegistry algorithms;
    [SerializeField] private TextAsset bundledScenario;
    [SerializeField] private TextAsset bundledGtCatalog;
    public ExperimentScenarioConfig Config { get; private set; }
    public GtReferenceCatalog Catalog { get; private set; }
    public string ScenarioJson { get; private set; }
    public string CatalogJson { get; private set; }
    public bool LegacyConfigUpgraded { get; private set; }
    public string OriginalScenarioJson { get; private set; }
    public string ConfigDirectory => Path.Combine(ThrowCsvStorage.Root, "Config");

    public void Load() => LoadFromDirectory(ConfigDirectory);

    public void LoadFromDirectory(string configDirectory)
    {
        Config = null;
        Catalog = null;
        ScenarioJson = ReadOrInstall(configDirectory, "scenario.json", bundledScenario);
        OriginalScenarioJson = ScenarioJson;
        CatalogJson = ReadOrInstall(configDirectory, "gt_references.json", bundledGtCatalog);
        var config = JsonUtility.FromJson<ExperimentScenarioConfig>(ScenarioJson);
        var catalog = JsonUtility.FromJson<GtReferenceCatalog>(CatalogJson);
        if (config == null || catalog == null || algorithms == null)
            throw new InvalidDataException("Scenario, GT catalog or algorithm registry is missing.");
        LegacyConfigUpgraded = config.UpgradeLegacy();
        config.Validate(algorithms, catalog);
        ScenarioJson = JsonUtility.ToJson(config, true);
        if (LegacyConfigUpgraded)
            Debug.Log("[Scenario] Version 1 upgraded in memory: synthetic floor / measured GT wall. Config file was not overwritten.", this);
        Config = config;
        Catalog = catalog;
    }

    public MonoBehaviour Resolve(int block) => algorithms.Resolve(Config.blocks[block].algorithmId);

    public void Snapshot(string folder)
    {
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "scenario_config.json"), ScenarioJson);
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
