using System.Collections.Generic;
using System;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

public class BallCsvLoader : MonoBehaviour
{
    // Hold a read lock across parsing and hashing: the hash describes the same bytes
    // that supplied the displayed data, even if another program wants to rewrite them.
    public BallTrajectoryData LoadReference(string path, out string sha256)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using (var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, true))
        {
            string header = reader.ReadLine();
            if (header == null || header.Split(',').Length != 23)
                throw new InvalidDataException("Reference는 기존 Ball CSV의 23열이어야 합니다.");
        }
        var data = Load(path); // Existing numeric, quaternion, timestamp and flag validation.
        int releases = 0, impacts = 0;
        foreach (var row in data.Samples)
        {
            if (row.isHeld) throw new InvalidDataException("Reference에는 Held 행을 사용할 수 없습니다.");
            if (row.releaseEvent) releases++;
            if (row.impactEvent) impacts++;
        }
        if (releases != 1 || impacts != 1 || !data.Samples[0].releaseEvent
            || !data.Samples[data.Samples.Count - 1].impactEvent || data.Segments.Count != 1
            || !data.Segments[0].Impact.HasValue || data.Samples[data.Samples.Count - 1].time <= data.Samples[0].time)
            throw new InvalidDataException("Reference는 첫 행 release 1회부터 마지막 행 impact 1회까지의 비행이어야 합니다.");
        stream.Position = 0;
        using var hash = SHA256.Create();
        sha256 = BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        return data;
    }

    public EvaluationAttemptInput ResolveAttempt(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath)) throw new InvalidDataException("Attempt 폴더 경로를 지정해 주세요.");
        // Relative paths are relative to the platform's writable telemetry root.
        string folder = Path.GetFullPath(Path.IsPathRooted(folderPath) ? folderPath
            : Path.Combine(Application.persistentDataPath, "ThrowTelemetry", folderPath));
        if (!Directory.Exists(folder)) throw new DirectoryNotFoundException("Attempt 폴더가 없습니다: " + folder);
        string[] controllers = Directory.GetFiles(folder, "*_controller.csv");
        if (controllers.Length != 1)
            throw new InvalidDataException("Attempt 폴더에는 Controller CSV가 하나 있어야 합니다: " + folder);
        string id = Path.GetFileName(controllers[0]);
        id = id.Substring(0, id.Length - "_controller.csv".Length);
        // The recorded trajectory is the optional comparison baseline for this
        // attempt, regardless of the algorithm that produced it.
        string ballPath = Path.Combine(folder, id + "_ball.csv");
        string metadataPath = Path.Combine(folder, "trial_metadata.json");
        if (!File.Exists(metadataPath)) throw new FileNotFoundException("trial_metadata.json이 없습니다.", metadataPath);
        string json = File.ReadAllText(metadataPath);
        EvaluationTrialMetadata metadata;
        try { metadata = JsonUtility.FromJson<EvaluationTrialMetadata>(json); }
        catch (ArgumentException e) { throw new InvalidDataException("metadata JSON을 읽을 수 없습니다.", e); }
        ValidateAttemptIdentity(folder, id, metadata);
        if (string.IsNullOrWhiteSpace(metadata.outcome)
            || !DateTimeOffset.TryParse(metadata.timestampUtc, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new InvalidDataException("metadata의 outcome 또는 timestampUtc가 유효하지 않습니다.");
        // referenceSource is provenance only. Never open it or require it to exist here.
        return new EvaluationAttemptInput(folder, id, controllers[0], ballPath, metadataPath, json, metadata);
    }

    private static void ValidateAttemptIdentity(string folder, string id, EvaluationTrialMetadata metadata)
    {
        if (metadata == null) throw new InvalidDataException("metadata가 없습니다.");
        var directory = new DirectoryInfo(folder);
        if (metadata.layoutVersion == 2 || metadata.layoutVersion == 3)
        {
            string attemptName = "attempt_" + metadata.attempt.ToString("D3", CultureInfo.InvariantCulture);
            var session = directory.Parent;
            if (metadata.layoutVersion == 3)
            {
                if (metadata.scenarioBlock < 1 || session?.Name != ThrowCsvStorage.ScenarioBlockName(metadata.scenarioBlock))
                    throw new InvalidDataException("metadata.scenarioBlock과 블록 폴더가 일치하지 않습니다.");
                session = session.Parent;
            }
            if (metadata.attempt < 0 || metadata.iteration < 1 || string.IsNullOrWhiteSpace(metadata.sessionId)
                || directory.Name != attemptName || session?.Name != metadata.sessionId
                || id != metadata.sessionId + "_" + attemptName || metadata.trialId != id)
                throw new InvalidDataException("metadata와 세션 폴더/Attempt 폴더/CSV ID가 일치하지 않습니다.");
            return;
        }
        if (metadata.layoutVersion != 0 && metadata.layoutVersion != 1)
            throw new InvalidDataException("지원하지 않는 Attempt layoutVersion입니다.");
        var match = Regex.Match(id, @"^(?<session>.+)_trial_(?<trial>\d+)_attempt_(?<attempt>\d+)$");
        if (directory.Name != id || !match.Success
            || !int.TryParse(match.Groups["trial"].Value, out int trial)
            || !int.TryParse(match.Groups["attempt"].Value, out int attempt)
            || metadata.sessionId != match.Groups["session"].Value || metadata.iteration != trial
            || metadata.attempt != attempt || trial < 1 || attempt < 1)
            throw new InvalidDataException("metadata의 sessionId/iteration/attempt와 폴더/파일 ID가 일치하지 않습니다.");
    }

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
