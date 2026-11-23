using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class ExperimentScenarioLoader : MonoBehaviour
{
    [SerializeField] private ExperimentAlgorithmRegistry algorithms;
    [SerializeField] private TextAsset bundledScenario;
    [SerializeField] private TextAsset bundledGtCatalog;
    [SerializeField] private TextAsset bundledStudyScenario;
    [SerializeField] private TextAsset fixedStudyReferences;
    public ExperimentScenarioConfig Config { get; private set; }
    public GtReferenceCatalog Catalog { get; private set; }
    public string ScenarioJson { get; private set; }
    public string CatalogJson { get; private set; }
    public string ConfigDirectory => Path.Combine(ThrowCsvStorage.Root, "Config");
    internal bool UsesFixedStudy => bundledStudyScenario != null;
    internal string ParticipantId { get; private set; }
    private Dictionary<string, StudyScenarioPlan.Task> studyTasks;

    public void Load()
    {
        Config = null;
        Catalog = null;
        ParticipantId = null;
        studyTasks = null;
        if (algorithms == null) throw new InvalidDataException("Algorithm registry is missing.");
        if (UsesFixedStudy)
        {
            if (fixedStudyReferences == null) throw new InvalidDataException("Assign the shared fixed Reference catalog.");
            ScenarioJson = ReadOrInstall("study_scenario.json", bundledStudyScenario);
            CatalogJson = fixedStudyReferences.text;
            var study = JsonUtility.FromJson<StudyScenarioPlan>(ScenarioJson)
                ?? throw new InvalidDataException("Fixed study scenario is missing.");
            Config = study.Build(algorithms, CatalogJson, out studyTasks);
            ParticipantId = study.participantId?.Trim();
            return;
        }
        ScenarioJson = ReadOrInstall("scenario.json", bundledScenario);
        CatalogJson = ReadOrInstall("gt_references.json", bundledGtCatalog);
        var config = JsonUtility.FromJson<ExperimentScenarioConfig>(ScenarioJson);
        var catalog = JsonUtility.FromJson<GtReferenceCatalog>(CatalogJson);
        if (config == null || catalog == null)
            throw new InvalidDataException("Scenario, GT catalog or algorithm registry is missing.");
        config.Validate(algorithms, catalog);
        Config = config;
        Catalog = catalog;
    }

    public MonoBehaviour Resolve(int block) => algorithms.Resolve(Config.blocks[block].algorithmId);
    internal StudyScenarioPlan.Task StudyTask(string id) => studyTasks[id];

    public void Snapshot(string folder)
    {
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "scenario_config.json"), ScenarioJson);
        ThrowCsvStorage.WriteNew(Path.Combine(folder, UsesFixedStudy ? "fixed_reference_catalog.json" : "gt_catalog.json"), CatalogJson);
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
