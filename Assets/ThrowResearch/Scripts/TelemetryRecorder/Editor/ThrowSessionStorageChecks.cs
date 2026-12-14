using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class ThrowSessionStorageChecks
{
    [MenuItem("Throw Research/CSV/Validate Session Directory Layout")]
    public static void Run()
    {
        string root = Path.GetFullPath("Temp/SessionStorageChecks/" + Guid.NewGuid().ToString("N"));
        var time = new DateTimeOffset(2026, 10, 31, 19, 23, 45, TimeSpan.FromHours(9));
        string session = ThrowCsvStorage.CreateSessionFolder(time, root);
        Require(Path.GetFileName(session) == "2026-10-31_19-23-45", "Session name must be readable local date/time");
        string manifest = File.ReadAllText(Path.Combine(session, "session.json"));
        Require(manifest.Contains("2026-10-31T19:23:45") && manifest.Contains("2026-10-31T10:23:45") && manifest.Contains("+09:00"), "Local time, UTC or offset missing");
        Require(manifest.Contains("\"layoutVersion\": 3") && manifest.Contains("\"sessionUid\":"), "Session identity/schema missing");
        string second = ThrowCsvStorage.CreateSessionFolder(time, root);
        string third = ThrowCsvStorage.CreateSessionFolder(time, root);
        Require(Path.GetFileName(second) == "2026-10-31_19-23-45_02" && Path.GetFileName(third) == "2026-10-31_19-23-45_03", "Same-second sessions collided");
        Require(File.ReadAllText(Path.Combine(session, "session.json")) == manifest, "A later session overwrote the first manifest");
        Require(ThrowCsvStorage.NextParticipantNumber(root) == 1, "Legacy sessions should not claim participant IDs");
        string participantOne = ThrowCsvStorage.CreateSessionFolder(time, root, "participant-one", ThrowCsvStorage.NextParticipantNumber(root));
        string participantTwo = ThrowCsvStorage.CreateSessionFolder(time, root, "participant-two", ThrowCsvStorage.NextParticipantNumber(root));
        Require(File.ReadAllText(Path.Combine(participantOne, "session.json")).Contains("P001"), "First participant ID missing");
        Require(File.ReadAllText(Path.Combine(participantTwo, "session.json")).Contains("P002"), "Second participant ID missing");
        Require(ThrowCsvStorage.NextParticipantNumber(root) == 3, "Participant sequence does not persist");
        string id = Path.GetFileName(session);
        foreach (int attempt in new[] { 0, 1, 9, 10 })
        {
            string folder = ThrowCsvStorage.ScenarioAttemptFolder(id, 1, attempt, root);
            Require(Path.GetDirectoryName(folder) == Path.Combine(session, "block_001") && Path.GetFileName(folder) == "attempt_" + attempt.ToString("D3"), "Attempt hierarchy/numbering incorrect");
            string trial = id + "_attempt_" + attempt.ToString("D3");
            ThrowCsvStorage.WriteNew(Path.Combine(folder, trial + "_controller.csv"), "controller fixture");
            ThrowCsvStorage.WriteNew(Path.Combine(folder, trial + "_ball.csv"), "ball fixture");
        }
        Require(ThrowCsvStorage.ControllerFiles(root).Count() == 4, "Nested Controller files not discovered");
        ThrowCsvStorage.WriteNew(ThrowCsvStorage.CapturePath("legacy", true, root), "legacy fixture");
        Require(ThrowCsvStorage.ControllerFiles(root).Count() == 5, "Legacy Controller discovery regressed");
        bool rejected = false;
        try { ThrowCsvStorage.AttemptFolder(id, -1, root); } catch (ArgumentOutOfRangeException) { rejected = true; }
        Require(rejected, "Negative attempt accepted");
        rejected = false;
        try { ThrowCsvStorage.SessionFolder("../escape", root); } catch (ArgumentException) { rejected = true; }
        Require(rejected, "Session path traversal accepted");
        rejected = false;
        try { ThrowCsvStorage.WriteNew(Path.Combine(session, "session.json"), "overwrite"); } catch (IOException) { rejected = true; }
        Require(rejected && File.ReadAllText(Path.Combine(session, "session.json")) == manifest, "Overwrite protection regressed");
        Debug.Log("[Session Storage Checks] PASS: readable timestamp, same-second uniqueness, zero-based nested attempts, local/UTC metadata, nested+legacy discovery and no overwrite. Synthetic output only under Temp.");
    }
    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
}
