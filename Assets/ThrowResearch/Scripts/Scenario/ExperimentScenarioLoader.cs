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
    public string ConfigDirectory => Path.Combine(ThrowCsvStorage.Root, "Config");

    public void Load()
    {
        Config = null;
        Catalog = null;
        ScenarioJson = ReadOrInstall("scenario.json", bundledScenario);
        CatalogJson = ReadOrInstall("gt_references.json", bundledGtCatalog);
        var config = JsonUtility.FromJson<ExperimentScenarioConfig>(ScenarioJson);
        var catalog = JsonUtility.FromJson<GtReferenceCatalog>(CatalogJson);
        if (config == null || catalog == null || algorithms == null)
            throw new InvalidDataException("Scenario, GT catalog or algorithm registry is missing.");
        config.Validate(algorithms, catalog);
        Config = config;
        Catalog = catalog;
    }

    public MonoBehaviour Resolve(int block) => algorithms.Resolve(Config.blocks[block].algorithmId);

    public void Snapshot(string folder)
    {
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "scenario_config.json"), ScenarioJson);
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "gt_catalog.json"), CatalogJson);
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "algorithm_ids.txt"), algorithms.DescribeIds());
    }

    private string ReadOrInstall(string name, TextAsset bundled)
    {
        string path = Path.Combine(ConfigDirectory, name);
        if (!File.Exists(path))
        {
            if (bundled == null) throw new FileNotFoundException("Assign bundled configuration or supply " + path);
            ThrowCsvStorage.WriteNew(path, bundled.text);
        }
        return File.ReadAllText(path);
    }
}
