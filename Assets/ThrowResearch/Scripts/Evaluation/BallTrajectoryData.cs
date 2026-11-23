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
    // Evaluation-only provenance. Displayed in evaluation details, never exported to CSV.
    public string EstimatedImpactDetails { get; internal set; }
    public bool IsSimulatedReference { get; internal set; }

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

// Post-process a single incomplete Proposed outcome only. Does not affect input,
// simulation, Reference validation, recorded samples or the recorder's CSV contract.
public static class EvaluationFloorImpact
{
    public static BallTrajectoryData Complete(BallTrajectoryData data, SphereCollider sphere,
        Transform ballRoot, Collider floor)
    {
        if (data == null || sphere == null || ballRoot == null || floor == null || !floor.enabled
            || floor.isTrigger || data.Segments.Count != 1
            || data.EstimatedImpactDetails != null) return data;
        var flight = data.Segments[0];
        if (!flight.Release.releaseEvent || flight.Impact.HasValue || flight.EndedByRegrab) return data;
        // Recorder may append its last Held row and Release row at the same
        // timestamp. Segment ordering, not timestamp equality, detects Regrab.
        foreach (var sample in data.Samples)
            if (sample.impactEvent) return data;
        Vector3 normal = floor.transform.up.normalized;
        Vector3 origin;
        if (floor is BoxCollider box)
        {
            origin = box.transform.TransformPoint(box.center + Vector3.up * (box.size.y * 0.5f));
        }
        else if (floor is MeshCollider mesh && mesh.sharedMesh != null && mesh.sharedMesh.isReadable)
        {
            var vertices = mesh.sharedMesh.vertices;
            if (vertices.Length == 0) return data;
            origin = mesh.transform.TransformPoint(vertices[0]);
            foreach (var vertex in vertices)
                if (Mathf.Abs(Vector3.Dot(normal, mesh.transform.TransformPoint(vertex) - origin)) > 0.0001f) return data;
        }
        else return data;
        Vector3 scale = sphere.transform.lossyScale;
        float radius = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        Vector3 offset = Quaternion.Inverse(ballRoot.rotation)
            * (sphere.transform.TransformPoint(sphere.center)-ballRoot.position);
        if (!float.IsFinite(radius) || radius <= 0) return data;
        for (int i=1; i<flight.Samples.Count; i++)
        {
            var a=flight.Samples[i-1]; var b=flight.Samples[i];
            if (b.time<=a.time) continue;
            Vector3 ca=a.position+a.rotation*offset, cb=b.position+b.rotation*offset;
            double da=Vector3.Dot(normal,ca-origin)-radius, db=Vector3.Dot(normal,cb-origin)-radius;
            if (da<0 || db>0 || db>=da) continue;
            double u=da/(da-db);
            Vector3 center=Vector3.LerpUnclamped(ca,cb,(float)u);
            Vector3 contact=center-normal*radius;
            // Reject crossings outside the finite collider, holes, or another surface.
            if (!floor.Raycast(new Ray(contact+normal,-normal),out var hit,2)
                || Vector3.Dot(hit.normal, normal) < 0.999f
                || Vector3.Distance(hit.point,contact)>0.001f) continue;
            var impact=b;
            impact.time=a.time+(b.time-a.time)*u;
            if (impact.time<=flight.Release.time) return data;
            impact.fixedTime=a.fixedTime+(b.fixedTime-a.fixedTime)*u;
            impact.sampleInterval=impact.time-a.time;
            impact.position=Vector3.LerpUnclamped(a.position,b.position,(float)u);
            impact.rotation=Quaternion.Slerp(a.rotation,b.rotation,(float)u);
            impact.velocity=Vector3.LerpUnclamped(a.velocity,b.velocity,(float)u);
            impact.angularVelocity=Vector3.LerpUnclamped(a.angularVelocity,b.angularVelocity,(float)u);
            impact.releaseEvent=false; impact.impactEvent=true; impact.isHeld=false;
            impact.impactPosition=hit.point;
            var completed=new List<BallTrajectorySample>();
            foreach (var sample in data.Samples) { if (sample.time>=impact.time) break; completed.Add(sample); }
            completed.Add(impact);
            return new BallTrajectoryData(data.SourcePath,completed) {
                EstimatedImpactDetails=string.Format(CultureInfo.InvariantCulture,
                    "추정 Impact: 실제 충돌 이벤트 없음 · 구 반지름 {0:F6}m을 고려한 바닥 접촉 구간 선형 보간 · t={1:F9}s · 구간 {2:F9}–{3:F9}s · 접촉점 ({4:F6}, {5:F6}, {6:F6}) · 표시·RMSE·착지 오차·Precision에 포함 · 원본 CSV 보존",
                    radius,impact.time,a.time,b.time,hit.point.x,hit.point.y,hit.point.z) };
        }
        return data;
    }
}

// Strict parsing for evaluation. Existing debug loader behavior stays unchanged.
public static class EvaluationCsv
{
    public const string BallHeader = "time,fixed_time,frame,sample_interval,px,py,pz,rx,ry,rz,rw,vx,vy,vz,avx,avy,avz,is_held,release_event,impact_event,impact_x,impact_y,impact_z";
    public static readonly string[] ControllerHeaders = ("time,frame,sample_interval,sample_hz,world_px,world_py,world_pz,world_rx,world_ry,world_rz,world_rw,head_px,head_py,head_pz,head_rx,head_ry,head_rz,head_rw,local_px,local_py,local_pz,local_rx,local_ry,local_rz,local_rw,runtime_vx,runtime_vy,runtime_vz,runtime_avx,runtime_avy,runtime_avz,calc_vx,calc_vy,calc_vz,calc_avx,calc_avy,calc_avz,grip,trigger,xri_select,is_tracked,tracking_state").Split(',');

    public static List<Dictionary<string, double>> Read(string path, string[] required, bool allowEqualTimes = false)
    {
        using var reader = new StreamReader(path);
        return Read(reader, path, required, allowEqualTimes);
    }

    internal static List<Dictionary<string, double>> Read(TextReader reader, string path, string[] required, bool allowEqualTimes)
    {
        var result = new List<Dictionary<string, double>>();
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
