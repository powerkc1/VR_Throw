using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public sealed class ExperimentScenarioConfig
{
    public int version = 2;
    public ExperimentBlock[] blocks = Array.Empty<ExperimentBlock>();

    public void Validate(ExperimentAlgorithmRegistry registry, GtReferenceCatalog catalog)
    {
        if (version != 2 || blocks == null || blocks.Length == 0)
            throw new ArgumentException("scenario.json requires version 2 and nonempty blocks.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            if (block == null || string.IsNullOrWhiteSpace(block.id) ||
                !block.id.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-') || !ids.Add(block.id))
                throw new ArgumentException("Block IDs must be unique letters/numbers/_/-.");
            if (block.task != "floor" && block.task != "wall")
                throw new ArgumentException(block.id + ": task must be floor or wall.");
            if (block.distanceM != 5 && block.distanceM != 10 && block.distanceM != 15)
                throw new ArgumentException(block.id + ": distanceM must be 5, 10 or 15.");
            if (block.repetitions < 1 || block.repetitions > 10000 ||
                !float.IsFinite(block.targetHeightM) || block.targetHeightM < 0 ||
                !float.IsFinite(block.targetWidthM) || block.targetWidthM <= 0 ||
                !float.IsFinite(block.targetSizeM) || block.targetSizeM <= 0 ||
                !float.IsFinite(block.floorRadiusM) || block.floorRadiusM <= 0 ||
                !float.IsFinite(block.toleranceM) || block.toleranceM < 0.001f)
                throw new ArgumentException(block.id + ": invalid repetitions or target geometry.");
            if (block.referenceMode != (block.task == "floor" ? "syntheticMinimum" : "measured"))
                throw new ArgumentException(block.id + ": floor requires syntheticMinimum; wall requires measured.");
            registry.Resolve(block.algorithmId);
            if (block.task == "wall") catalog.Candidates(block.distanceM, block.referenceId).First();
        }
        checked { int total = blocks.Sum(b => b.repetitions); }
    }

    public bool UpgradeLegacy()
    {
        if (version != 1) return false;
        if (blocks != null)
            foreach (var block in blocks)
                if (block != null) block.referenceMode = block.task == "floor" ? "syntheticMinimum" : "measured";
        version = 2;
        return true;
    }
}

[Serializable]
public sealed class ExperimentBlock
{
    public string id, algorithmId;
    public string task = "floor";
    public float distanceM = 5;
    public int repetitions = 5;
    public float targetHeightM = 1.5f;
    public float targetWidthM = 1.2f;
    public float targetSizeM = 1.2f;
    public float floorRadiusM = 0.65f;
    public string referenceId = "auto";
    public string referenceMode = "syntheticMinimum";
    public float toleranceM = 0.03f;
}

[Serializable]
public sealed class GtReferenceCatalog
{
    public int version = 1;
    public string source;
    public GtReleaseCandidate[] candidates = Array.Empty<GtReleaseCandidate>();

    public IEnumerable<GtReleaseCandidate> Candidates(float distance, string id)
    {
        if (version != 1 || candidates == null) throw new ArgumentException("Invalid GT catalog version.");
        var found = candidates.Where(c => c != null && c.distanceM == distance &&
            (string.IsNullOrEmpty(id) || id == "auto" || c.id == id)).ToArray();
        if (found.Length == 0) throw new ArgumentException($"No GT candidate for {distance}m / {id}.");
        foreach (var c in found)
            if (string.IsNullOrWhiteSpace(c.id) || c.participant == "P6" || !c.recordedHit ||
                !float.IsFinite(c.releaseHeightM) || c.releaseHeightM <= 0 ||
                !float.IsFinite(c.forwardSpeedMps) || c.forwardSpeedMps <= 0 ||
                !float.IsFinite(c.upSpeedMps))
                throw new ArgumentException("Invalid/excluded GT candidate: " + c.id);
        return found;
    }
}

[Serializable]
public sealed class GtReleaseCandidate
{
    public string id, participant, sourceReleaseJson;
    public int trialNumber, ucmColumn;
    public float distanceM, releaseHeightM, forwardPositionM, forwardSpeedMps, upSpeedMps;
    public bool recordedHit;
}
