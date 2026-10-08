using System.Collections.Generic;
using UnityEngine;

public class BallCsvLoader : MonoBehaviour
{
    public BallTrajectoryData Load(string path)
    {
        var samples = new List<BallTrajectorySample>();
        foreach (var r in EvaluationCsv.Read(path, EvaluationCsv.BallHeader.Split(','), true))
        {
            samples.Add(new BallTrajectorySample
            {
                time = r["time"], fixedTime = r["fixed_time"], frame = (int)r["frame"], sampleInterval = r["sample_interval"],
                position = EvaluationCsv.Vector(r, "px", "py", "pz"),
                rotation = EvaluationCsv.Rotation(r, "rx", "ry", "rz", "rw"),
                velocity = EvaluationCsv.Vector(r, "vx", "vy", "vz"),
                angularVelocity = EvaluationCsv.Vector(r, "avx", "avy", "avz"),
                impactPosition = EvaluationCsv.Vector(r, "impact_x", "impact_y", "impact_z"),
                isHeld = EvaluationCsv.Flag(r, "is_held"),
                releaseEvent = EvaluationCsv.Flag(r, "release_event"),
                impactEvent = EvaluationCsv.Flag(r, "impact_event")
            });
        }
        return new BallTrajectoryData(path, samples);
    }
}
