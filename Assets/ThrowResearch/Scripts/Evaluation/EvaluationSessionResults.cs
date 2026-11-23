using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

[Serializable]
internal sealed class EvaluationTaskReference
{
    public const float TargetRadiusM = .65f;
    public string id, surface, attempt, originalDistance, csvName, csv;
    public float distance, height, releaseHeight, speed, angle, flightSeconds;
    public Vector3 contact;
    public bool IsWall => surface == "wall";
    public string DistanceLabel => distance.ToString(IsWall ? "0.###" : "0.000",
        System.Globalization.CultureInfo.InvariantCulture) + " m";
}

internal sealed class EvaluationSessionResults
{
    [Serializable] private sealed class Session { public string participantId, sessionId; }
    [Serializable] private sealed class Trial { public int layoutVersion, conditionIndex; public string trialId, algorithmId, outcome, taskId, phase, referenceId, referenceSha256; }
    [Serializable] private sealed class Task { public string taskId, task, algorithmId, phase, referenceMode; public int conditionIndex; public float distanceM, targetHeightM; }
    [Serializable] private sealed class TaskRecord { public Task block; public Outcome result; }
    [Serializable] private sealed class Outcome
    {
        public string task, surface;
        public bool hit;
        public Vector3 targetCenter, contactPosition, axisRight, axisUp;
    }

    internal sealed class Summary
    {
        public int Attempts { get; private set; }
        public int Hits { get; private set; }
        private readonly List<Vector2> contacts = new();
        public int ValidContacts => contacts.Count;
        public double? MeanError => contacts.Count == 0 ? null : contacts.Average(p => Math.Sqrt((double)p.x * p.x + (double)p.y * p.y));
        public double? Precision
        {
            get
            {
                if (contacts.Count < 2) return null;
                double x = contacts.Average(p => (double)p.x), y = contacts.Average(p => (double)p.y);
                return Math.Sqrt(contacts.Average(p => (p.x - x) * (p.x - x) + (p.y - y) * (p.y - y)));
            }
        }

        public void Add(Vector2? contact, bool hit)
        {
            Attempts++;
            if (!contact.HasValue) return;
            contacts.Add(contact.Value);
            if (hit) Hits++;
        }
    }

    private readonly Dictionary<(string algorithm, string task), Summary> summaries = new();
    public string Participant { get; private set; }
    public string[] Algorithms { get; private set; }
    public int Unmatched { get; private set; }
    public int Excluded { get; private set; }
    public Summary For(string algorithm, string task) => summaries.TryGetValue((algorithm, task), out var data) ? data : null;

    public static EvaluationSessionResults Load(string input, IReadOnlyList<EvaluationTaskReference> tasks)
    {
        if (string.IsNullOrWhiteSpace(input)) throw new InvalidDataException("유저 세션 폴더 경로를 입력해 주세요.");
        string path = Path.GetFullPath(input.Trim().Trim('"'));
        if (File.Exists(path) && string.Equals(Path.GetFileName(path), "session.json", StringComparison.OrdinalIgnoreCase))
            path = Path.GetDirectoryName(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("유저 세션 폴더를 찾을 수 없습니다.");
        string sessionPath = Path.Combine(path, "session.json");
        if (!File.Exists(sessionPath)) throw new InvalidDataException("선택한 폴더에 session.json이 없습니다.");
        var session = Read<Session>(sessionPath);
        var output = new EvaluationSessionResults
        {
            Participant = string.IsNullOrWhiteSpace(session.participantId)
                ? session.sessionId ?? new DirectoryInfo(path).Name : session.participantId
        };
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string block in Directory.EnumerateDirectories(path, "block_*"))
        foreach (string attempt in Directory.EnumerateDirectories(block, "attempt_*"))
        {
            string trialPath = Path.Combine(attempt, "trial_metadata.json");
            string taskPath = Path.Combine(attempt, "task_metadata.json");
            if (!File.Exists(trialPath) || !File.Exists(taskPath)) { output.Excluded++; continue; }
            try
            {
                var trial = Read<Trial>(trialPath);
                var record = Read<TaskRecord>(taskPath);
                if (trial.layoutVersion != 3 || string.IsNullOrWhiteSpace(trial.trialId)
                    || record.block == null || string.IsNullOrWhiteSpace(record.block.algorithmId)
                    || trial.algorithmId != record.block.algorithmId || !ids.Add(trial.trialId))
                {
                    output.Excluded++;
                    continue;
                }
                bool fixedStudy = record.block.referenceMode == "fixedCsv";
                if (fixedStudy && (record.block.conditionIndex <= 0 ||
                    record.block.conditionIndex != trial.conditionIndex || record.block.phase != trial.phase ||
                    record.block.taskId != trial.taskId || record.block.phase is not ("practice" or "assessment")))
                {
                    output.Excluded++;
                    continue;
                }
                if (fixedStudy && record.block.phase == "practice") continue;
                var task = Match(record.block, tasks);
                if (task == null) { output.Unmatched++; continue; }
                if (fixedStudy && !MatchesFixedReference(trial, task, hashes))
                {
                    output.Unmatched++;
                    continue;
                }
                if (trial.outcome != "impact" && trial.outcome != "flight_timeout") { output.Excluded++; continue; }
                Vector2? point = null;
                if (trial.outcome == "impact")
                {
                    if (!TryContact(record.result, task, fixedStudy, out point)) { output.Excluded++; continue; }
                }
                var key = (trial.algorithmId, task.id);
                if (!output.summaries.TryGetValue(key, out var summary))
                    output.summaries.Add(key, summary = new Summary());
                // Live currently records a rectangular wall hit. Score wall coordinates
                // against the circular target shown in Evaluation.
                bool hit = point.HasValue && (task.IsWall
                    ? point.Value.sqrMagnitude <= EvaluationTaskReference.TargetRadiusM * EvaluationTaskReference.TargetRadiusM
                    : record.result.hit);
                summary.Add(point, hit);
            }
            catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
            {
                output.Excluded++;
            }
        }
        output.Algorithms = output.summaries.Keys.Select(key => key.algorithm).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray();
        if (output.Algorithms.Length == 0)
            throw new InvalidDataException($"이 씬의 과제와 일치하는 결과가 없습니다. 과제 불일치 {output.Unmatched}건 · 제외 {output.Excluded}건");
        return output;
    }

    private static T Read<T>(string path) where T : class =>
        JsonUtility.FromJson<T>(File.ReadAllText(path)) ?? throw new InvalidDataException("메타데이터가 비어 있습니다.");

    private static EvaluationTaskReference Match(Task block, IReadOnlyList<EvaluationTaskReference> tasks)
    {
        if (!float.IsFinite(block.distanceM) || !float.IsFinite(block.targetHeightM)) return null;
        return tasks.FirstOrDefault(task => task.surface == block.task
            && (string.IsNullOrWhiteSpace(block.taskId) || task.id == block.taskId)
            && Mathf.Abs(task.distance - block.distanceM) <= .01f
            && (!task.IsWall || Mathf.Abs(task.height - block.targetHeightM) <= .01f));
    }

    private static bool MatchesFixedReference(Trial trial, EvaluationTaskReference task, Dictionary<string, string> hashes)
    {
        if (trial.taskId != task.id || trial.referenceId != task.attempt) return false;
        if (!hashes.TryGetValue(task.id, out string expected))
        {
            using var sha = SHA256.Create();
            expected = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(task.csv))).Replace("-", "");
            hashes.Add(task.id, expected);
        }
        return string.Equals(trial.referenceSha256, expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryContact(Outcome outcome, EvaluationTaskReference task, bool fixedStudy, out Vector2? contact)
    {
        contact = null;
        if (outcome == null || outcome.task != task.surface || string.IsNullOrWhiteSpace(outcome.surface)) return false;
        if (fixedStudy && (outcome.targetCenter - task.contact).sqrMagnitude >= .0001f) return false;
        Vector3 delta = outcome.contactPosition - outcome.targetCenter;
        if (!float.IsFinite(delta.sqrMagnitude) || !float.IsFinite(outcome.axisRight.sqrMagnitude)
            || !float.IsFinite(outcome.axisUp.sqrMagnitude)) return false;
        if (Mathf.Abs(outcome.axisRight.sqrMagnitude - 1) > .01f || Mathf.Abs(outcome.axisUp.sqrMagnitude - 1) > .01f
            || Mathf.Abs(Vector3.Dot(outcome.axisRight, outcome.axisUp)) > .01f) return false;
        bool correctSurface = task.IsWall ? outcome.surface == "wall"
            : fixedStudy ? outcome.surface == "floor"
            : outcome.surface == "floor_or_other" && Mathf.Abs(delta.y) < .12f;
        if (correctSurface)
            contact = new Vector2(Vector3.Dot(delta, outcome.axisRight), Vector3.Dot(delta, outcome.axisUp));
        return correctSurface || !outcome.hit;
    }
}
