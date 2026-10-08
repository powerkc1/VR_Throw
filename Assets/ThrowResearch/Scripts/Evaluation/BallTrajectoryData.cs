using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

[Serializable]
public struct BallTrajectorySample
{
    public double time, fixedTime, sampleInterval;
    public int frame;
    public Vector3 position, velocity, angularVelocity, impactPosition;
    public Quaternion rotation;
    public bool isHeld, releaseEvent, impactEvent;
}

public sealed class BallFlightSegment
{
    public readonly List<BallTrajectorySample> Samples = new();
    public BallTrajectorySample Release => Samples[0];
    public BallTrajectorySample? Impact { get; internal set; }
    public bool EndedByRegrab { get; internal set; }
}

// Outcome data only. Reference can use this model without depending on replay.
public sealed class BallTrajectoryData
{
    public string SourcePath { get; }
    public IReadOnlyList<BallTrajectorySample> Samples { get; }
    public IReadOnlyList<BallFlightSegment> Segments { get; }

    public BallTrajectoryData(string path, IEnumerable<BallTrajectorySample> source)
    {
        SourcePath = path;
        var samples = new List<BallTrajectorySample>(source);
        Samples = samples.AsReadOnly();
        var segments = new List<BallFlightSegment>();
        BallFlightSegment active = null;
        bool wasHeld = false;
        foreach (var sample in samples)
        {
            if (sample.isHeld)
            {
                if (active != null) active.EndedByRegrab = true;
                active = null;
            }
            else
            {
                if (sample.releaseEvent || wasHeld)
                {
                    active = new BallFlightSegment();
                    segments.Add(active);
                }
                // Ignore initial unheld pre-grab rows; they are not a release.
                if (active != null)
                {
                    active.Samples.Add(sample);
                    if (sample.impactEvent)
                    {
                        active.Impact = sample;
                        active = null;
                    }
                }
            }
            wasHeld = sample.isHeld;
        }
        Segments = segments.AsReadOnly();
    }
}

// Strict parsing for evaluation. Existing debug loader behavior stays unchanged.
public static class EvaluationCsv
{
    public const string BallHeader = "time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z";
    public static readonly string[] ControllerHeaders = ("time,frame,sample_interval,sample_hz,world_px,world_py,world_pz,world_rx,world_ry,world_rz,world_rw,head_px,head_py,head_pz,head_rx,head_ry,head_rz,head_rw,local_px,local_py,local_pz,local_rx,local_ry,local_rz,local_rw,runtime_vx,runtime_vy,runtime_vz,runtime_avx,runtime_avy,runtime_avz,calc_vx,calc_vy,calc_vz,calc_avx,calc_avy,calc_avz,grip,trigger,xri_select,is_tracked,tracking_state").Split(',');

    public static List<Dictionary<string, double>> Read(string path, string[] required, bool allowEqualTimes = false)
    {
        var result = new List<Dictionary<string, double>>();
        using var reader = new StreamReader(path);
        string header = reader.ReadLine() ?? throw new InvalidDataException("Empty CSV: " + path);
        string[] columns = header.TrimStart('\uFEFF').Split(',');
        var names = new HashSet<string>();
        for (int i = 0; i < columns.Length; i++)
        {
            columns[i] = columns[i].Trim();
            if (!names.Add(columns[i])) throw new InvalidDataException("Duplicate column: " + columns[i]);
        }
        foreach (string name in required)
            if (!names.Contains(name)) throw new InvalidDataException("Missing column: " + name);
        string line;
        double previous = double.NegativeInfinity;
        int row = 1;
        while ((line = reader.ReadLine()) != null)
        {
            row++;
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] cells = line.Split(',');
            if (cells.Length != columns.Length) throw new InvalidDataException($"CSV row {row}: column count mismatch.");
            var values = new Dictionary<string, double>();
            for (int i = 0; i < columns.Length; i++)
            {
                if (!double.TryParse(cells[i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v) || double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > float.MaxValue)
                    throw new InvalidDataException($"CSV row {row}: invalid {columns[i]}.");
                values.Add(columns[i], v);
            }
            double time = values["time"];
            if (time < previous || (!allowEqualTimes && time == previous))
                throw new InvalidDataException($"CSV row {row}: timestamps out of order.");
            previous = time;
            result.Add(values);
        }
        if (result.Count == 0) throw new InvalidDataException("No samples: " + path);
        return result;
    }

    public static Vector3 Vector(Dictionary<string, double> row, string x, string y, string z) =>
        new((float)row[x], (float)row[y], (float)row[z]);
    public static Quaternion Rotation(Dictionary<string, double> row, string x, string y, string z, string w)
    {
        var q = new Quaternion((float)row[x], (float)row[y], (float)row[z], (float)row[w]);
        float norm = q.x*q.x + q.y*q.y + q.z*q.z + q.w*q.w;
        if (Mathf.Abs(norm - 1f) > 0.01f) throw new InvalidDataException("Invalid unit quaternion.");
        return q;
    }
    public static bool Flag(Dictionary<string, double> row, string name)
    {
        if (row[name] != 0 && row[name] != 1) throw new InvalidDataException("Invalid binary flag: " + name);
        return row[name] == 1;
    }
}
