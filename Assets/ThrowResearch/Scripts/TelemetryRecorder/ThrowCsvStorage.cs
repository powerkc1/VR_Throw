using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

// All device writes stay in Unity's writable, platform-specific persistent directory.
public static class ThrowCsvStorage
{
    public static string Root => Path.Combine(Application.persistentDataPath, "ThrowTelemetry");

    private static void ValidateName(string filename)
    {
        if (string.IsNullOrWhiteSpace(filename) || filename == "." || filename == ".." || filename != Path.GetFileName(filename) ||
            filename.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
            throw new ArgumentException("CSV filename must not contain a directory.", nameof(filename));
    }

    public static string TrialFolder(string trialId, bool reference = false, string root = null)
    {
        ValidateName(trialId);
        return Path.Combine(root ?? Root, reference ? "Reference" : "Trials", trialId);
    }

    public static string SessionFolder(string sessionId, string root = null)
    {
        ValidateName(sessionId);
        return Path.Combine(root ?? Root, "Trials", sessionId);
    }

    public static string AttemptFolder(string sessionId, int attempt, string root = null)
    {
        if (attempt < 0) throw new ArgumentOutOfRangeException(nameof(attempt));
        return Path.Combine(SessionFolder(sessionId, root), "attempt_" + attempt.ToString("D3", CultureInfo.InvariantCulture));
    }

    public static string ScenarioBlockName(int block)
    {
        if (block < 1) throw new ArgumentOutOfRangeException(nameof(block));
        return "block_" + block.ToString("D3", CultureInfo.InvariantCulture);
    }

    public static string ScenarioAttemptFolder(string sessionId, int block, int attempt, string root = null)
    {
        string attemptName = Path.GetFileName(AttemptFolder(sessionId, attempt, root));
        return Path.Combine(SessionFolder(sessionId, root), ScenarioBlockName(block), attemptName);
    }

    // Per-installation participant sequence. Existing timestamp-only sessions are preserved.
    public static int NextParticipantNumber(string root = null)
    {
        string trials = Path.Combine(root ?? Root, "Trials");
        int highest = 0;
        if (Directory.Exists(trials))
            foreach (string folder in Directory.EnumerateDirectories(trials))
            {
                string manifest = Path.Combine(folder, "session.json");
                if (!File.Exists(manifest)) continue;
                var metadata = JsonUtility.FromJson<SessionMetadata>(File.ReadAllText(manifest));
                if (metadata != null) highest = Math.Max(highest, metadata.participantNumber);
            }
        return checked(highest + 1);
    }

    // The manifest reserves a fresh session even if two creators race in the same second.
    public static string CreateSessionFolder(DateTimeOffset startedAt, string root = null, string sessionUid = null, int participantNumber = 0)
    {
        if (participantNumber < 0) throw new ArgumentOutOfRangeException(nameof(participantNumber));
        EnsureFolders(root);
        string timestamp = startedAt.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
        for (int suffix = 1; ; suffix++)
        {
            string id = timestamp + (suffix == 1 ? "" : "_" + suffix.ToString("D2", CultureInfo.InvariantCulture));
            string folder = SessionFolder(id, root);
            if (Directory.Exists(folder) || File.Exists(folder)) continue;
            string manifest = Path.Combine(folder, "session.json");
            var metadata = new SessionMetadata
            {
                sessionId = id, sessionUid = sessionUid ?? Guid.NewGuid().ToString("N"),
                participantNumber = participantNumber,
                participantId = participantNumber > 0 ? "P" + participantNumber.ToString("D3", CultureInfo.InvariantCulture) : null,
                startedAtLocal = startedAt.ToString("O", CultureInfo.InvariantCulture),
                startedAtUtc = startedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
                utcOffset = startedAt.ToString("zzz", CultureInfo.InvariantCulture)
            };
            FileStream reservation;
            try
            {
                Directory.CreateDirectory(folder);
                reservation = new FileStream(manifest, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            catch (IOException) when (File.Exists(manifest)) { continue; }
            // Write failures must escape rather than being mistaken for a reservation collision.
            using (reservation)
            using (var writer = new StreamWriter(reservation, new UTF8Encoding(false)))
                writer.Write(JsonUtility.ToJson(metadata, true));
            return folder;
        }
    }

    [Serializable] private class SessionMetadata
    {
        public int layoutVersion = 3;
        public int participantNumber;
        public string participantId;
        public string sessionId, sessionUid, startedAtLocal, startedAtUtc, utcOffset;
    }

    public static string CapturePath(string trialId, bool controller, string root = null) =>
        Path.Combine(TrialFolder(trialId, false, root), trialId + (controller ? "_controller.csv" : "_ball.csv"));

    public static string ReferencePath(string referenceId, string root = null) =>
        Path.Combine(TrialFolder(referenceId, true, root), referenceId + "_ball.csv");

    public static void EnsureFolders(string root = null)
    {
        Directory.CreateDirectory(Path.Combine(root ?? Root, "Trials"));
        Directory.CreateDirectory(Path.Combine(root ?? Root, "Reference"));
    }

    // Only known files directly inside the old root are moved. Conflicts and unknown files stay intact.
    // Callable in a Quest player; no UnityEditor or desktop path dependency.
    public static int OrganizeLegacyFiles(string root = null)
    {
        root ??= Root;
        EnsureFolders(root);
        int moved = 0;
        foreach (string source in Directory.GetFiles(root, "*.csv", SearchOption.TopDirectoryOnly))
        {
            string name = Path.GetFileName(source);
            // Proposed belongs to a separate owner's workflow; never reorganize it here.
            if (name.EndsWith("_proposed_ball.csv", StringComparison.OrdinalIgnoreCase)) continue;
            bool controller = name.EndsWith("_controller.csv", StringComparison.OrdinalIgnoreCase);
            if (!controller && !name.EndsWith("_ball.csv", StringComparison.OrdinalIgnoreCase)) continue;
            string id = name.Substring(0, name.Length - (controller ? "_controller.csv".Length : "_ball.csv".Length));
            if (string.IsNullOrEmpty(id)) continue;
            bool reference = !controller && id.EndsWith("_reference", StringComparison.OrdinalIgnoreCase);
            string target = reference ? ReferencePath(id, root) : CapturePath(id, controller, root);
            string partner = reference ? null : Path.Combine(root, id + (controller ? "_ball.csv" : "_controller.csv"));
            bool partnerConflict = partner != null && File.Exists(partner) && File.Exists(CapturePath(id, !controller, root));
            if (File.Exists(target) || partnerConflict)
            {
                Debug.LogWarning("[CSV Storage] Existing file preserved; legacy file left in place: " + source);
                continue;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(source, target);
                moved++;
            }
            catch (IOException e) { Debug.LogWarning("[CSV Storage] Legacy file left in place: " + source + "\n" + e.Message); }
            catch (UnauthorizedAccessException e) { Debug.LogWarning("[CSV Storage] Legacy file left in place: " + source + "\n" + e.Message); }
        }
        return moved;
    }

    public static IEnumerable<string> ControllerFiles(string root = null)
    {
        root ??= Root;
        string folder = Path.Combine(root, "Trials");
        var current = Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*_controller.csv", SearchOption.AllDirectories) : Enumerable.Empty<string>();
        var legacy = Directory.Exists(root) ? Directory.EnumerateFiles(root, "*_controller.csv") : Enumerable.Empty<string>();
        return current.Concat(legacy);
    }

    public static string ResolveControllerInput(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Path.IsPathRooted(path) || File.Exists(path)) return path;
        string relative = Path.Combine(Root, path);
        if (File.Exists(relative)) return relative;
        var matches = ControllerFiles().Where(p => Path.GetFileName(p) == path).ToArray();
        if (matches.Length > 1) throw new IOException("Multiple CSV files match; specify the full path: " + path);
        return matches.FirstOrDefault();
    }

    public static void WriteNew(string path, string csv)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(csv);
    }
}
