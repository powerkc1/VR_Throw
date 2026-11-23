using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// Capture-only reference input. No dependency on another owner's evaluation loaders or models.
public sealed class CaptureReferenceTrajectory
{
    public IReadOnlyList<Vector3> Positions { get; }
    public Vector3 ImpactPosition { get; }
    public string Source { get; }
    public string Sha256 { get; }

    private CaptureReferenceTrajectory(List<Vector3> positions, Vector3 impact, string source, string csv)
    {
        Positions = positions.AsReadOnly();
        ImpactPosition = impact;
        Source = source;
        using var sha = SHA256.Create();
        Sha256 = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(csv))).Replace("-", "").ToLowerInvariant();
    }

    public static CaptureReferenceTrajectory Parse(string csv, string source)
    {
        using var reader = new StringReader(csv ?? throw new ArgumentNullException(nameof(csv)));
        string header = reader.ReadLine() ?? throw new InvalidDataException("Reference CSV is empty.");
        string[] columns = header.TrimStart('\uFEFF').Split(',');
        var index = new Dictionary<string, int>();
        for (int i = 0; i < columns.Length; i++)
            if (!index.TryAdd(columns[i].Trim(), i)) throw new InvalidDataException("Duplicate Reference column.");
        foreach (string required in new[] { "time", "px", "py", "pz", "is_held", "release_event", "impact_event", "impact_x", "impact_y", "impact_z" })
            if (!index.ContainsKey(required)) throw new InvalidDataException("Missing Reference column: " + required);

        var points = new List<Vector3>();
        bool previousHeld = false, active = false, complete = false;
        int flights = 0;
        double previousTime = double.NegativeInfinity;
        Vector3 impact = default;
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] cells = line.Split(',');
            if (cells.Length != columns.Length) throw new InvalidDataException("Reference CSV column count mismatch.");
            double Read(string field)
            {
                if (!double.TryParse(cells[index[field]], NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
                    double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > float.MaxValue)
                    throw new InvalidDataException("Invalid Reference value: " + field);
                return value;
            }
            bool Flag(string field)
            {
                double value = Read(field);
                if (value != 0 && value != 1) throw new InvalidDataException("Invalid Reference flag: " + field);
                return value == 1;
            }
            Vector3 Vector(string prefix) => new Vector3((float)Read(prefix + "x"), (float)Read(prefix + "y"), (float)Read(prefix + "z"));
            double time = Read("time");
            if (time < previousTime) throw new InvalidDataException("Reference timestamps must be nondecreasing.");
            previousTime = time;
            bool held = Flag("is_held"), release = Flag("release_event"), collision = Flag("impact_event");
            if (held && (release || collision)) throw new InvalidDataException("Reference release/impact cannot be held.");
            if (!held && (release || previousHeld))
            {
                if (++flights > 1) throw new InvalidDataException("Choose a Reference CSV containing one complete flight.");
                active = true;
            }
            if (held && active) throw new InvalidDataException("Reference was regrabbed before impact.");
            if (active)
            {
                points.Add(Vector("p"));
                if (collision)
                {
                    impact = Vector("impact_");
                    active = false;
                    complete = true;
                }
            }
            previousHeld = held;
        }
        if (!complete || points.Count < 2) throw new InvalidDataException("Reference requires a release, flight samples and an actual impact.");
        return new CaptureReferenceTrajectory(points, impact, source, csv);
    }
}
