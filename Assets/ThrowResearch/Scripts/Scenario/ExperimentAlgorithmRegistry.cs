using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class ExperimentAlgorithmRegistry : MonoBehaviour
{
    [Serializable]
    public sealed class Entry
    {
        public string id;
        public MonoBehaviour algorithm;
    }

    [SerializeField] private Entry[] entries = Array.Empty<Entry>();

    public MonoBehaviour Resolve(string id)
    {
        var unique = new HashSet<string>(StringComparer.Ordinal);
        MonoBehaviour selected = null;
        foreach (var entry in entries)
        {
            if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !unique.Add(entry.id))
                throw new ArgumentException("Algorithm IDs must be unique and nonempty.");
            if (entry.algorithm is not IThrowAlgorithm || !entry.algorithm.gameObject.scene.IsValid() ||
                !entry.algorithm.gameObject.activeInHierarchy)
                throw new ArgumentException("Algorithm is not an active scene IThrowAlgorithm: " + entry.id);
            if (entry.id == id) selected = entry.algorithm;
        }
        return selected != null ? selected : throw new ArgumentException("Unknown algorithmId: " + id);
    }

    public string DescribeIds()
    {
        var ids = new List<string>();
        foreach (var entry in entries) ids.Add(entry.id);
        return string.Join(", ", ids);
    }
}
