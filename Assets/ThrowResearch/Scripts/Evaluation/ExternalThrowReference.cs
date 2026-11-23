using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

// External observations retain their missing fields. They are not Capture samples
// and are never passed through the Capture loader or the algorithm replay adapter.
public readonly struct ExternalHandSample
{
    public readonly double Time;
    public readonly Vector3 Position, Velocity;
    public ExternalHandSample(double time, Vector3 position, Vector3 velocity)
    { Time = time; Position = position; Velocity = velocity; }
}

public sealed class ExternalThrowReference
{
    public string Id, Participant, Folder, ControllerPath, ReleasePath, ClockPath;
    public int Distance;
    public double ReleaseTime, CameraReleaseTime;
    public string TimeSource;
    public Vector3 HandReleasePosition;
    public ExternalHandSample[] Hand;
    public ThrowState ReleaseState;
    public double LastHandGap => ReleaseTime - Hand[Hand.Length - 1].Time;
}

public static class ExternalThrowReferenceLoader
{
    [Serializable] private sealed class Manifest { public Trial[] trials; }
    [Serializable] private sealed class Trial
    {
        public string participant, controller_csv, release_vector_csv, release_reference_json;
        public int distance_m;
    }
    [Serializable] private sealed class Clock
    {
        public double release_time_from_motion_start_seconds = double.NaN;
        public double source_camera_release_time_seconds = double.NaN;
        public string time_source, ball_vector_file, ball_vector_time_basis;
        public double[] hand_release_position_unity_m;
    }

    public static bool IsParticipantFolder(string folder)
    {
        string name = new DirectoryInfo(folder).Name;
        return name.Length > 1 && name[0] == 'P' && int.TryParse(name.Substring(1), out int participant) && participant > 0
            && Directory.Exists(folder) && File.Exists(Path.Combine(new DirectoryInfo(folder).Parent?.FullName ?? folder, "conversion_manifest.json"));
    }

    public static IReadOnlyList<ExternalThrowReference> LoadParticipant(string folder)
    {
        folder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string root = Directory.GetParent(folder)?.FullName ?? throw new InvalidDataException("참가자 폴더가 유효하지 않습니다.");
        string participant = new DirectoryInfo(folder).Name;
        var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(Path.Combine(root, "conversion_manifest.json")));
        var trials = manifest?.trials?.Where(t => t.participant == participant).ToArray();
        if (trials == null || trials.Length == 0) throw new InvalidDataException("Manifest에 선택한 참가자의 Attempt가 없습니다: " + participant);
        var result = new List<ExternalThrowReference>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var trial in trials)
        {
            string controller = InputPath(root, trial.controller_csv);
            string release = InputPath(root, trial.release_vector_csv);
            string clockPath = InputPath(root, trial.release_reference_json);
            if (!controller.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || Path.GetDirectoryName(controller) != Path.GetDirectoryName(release)
                || Path.GetDirectoryName(controller) != Path.GetDirectoryName(clockPath))
                throw new InvalidDataException("손·공·Release JSON이 같은 참가자/Attempt 폴더에 있어야 합니다.");
            string file = Path.GetFileName(controller);
            const string suffix = "_controller.csv";
            if (!file.EndsWith(suffix, StringComparison.Ordinal)) throw new InvalidDataException("외부 손 CSV 이름이 유효하지 않습니다.");
            string id = file.Substring(0, file.Length - suffix.Length);
            if (!ids.Add(id)) throw new InvalidDataException("중복 Attempt: " + id);
            if (Path.GetFileName(release) != id + "_release_vector.csv") throw new InvalidDataException(id + ": 손·공 파일 ID가 다릅니다.");
            var clock = JsonUtility.FromJson<Clock>(File.ReadAllText(clockPath));
            if (clock == null || !double.IsFinite(clock.release_time_from_motion_start_seconds)
                || clock.release_time_from_motion_start_seconds <= 0 || clock.ball_vector_time_basis != "motion_start"
                || Path.GetFileName(release) != clock.ball_vector_file || string.IsNullOrWhiteSpace(clock.time_source))
                throw new InvalidDataException(id + ": 추정 Release 시각/공 파일 대응이 유효하지 않습니다.");
            var hand = Read(controller).Select(r => new ExternalHandSample(Number(r, "time"),
                Vector(r, "world_px", "world_py", "world_pz"), Vector(r, "calc_vx", "calc_vy", "calc_vz"))).ToArray();
            if (hand.Length < 2 || Math.Abs(hand[0].Time) > 1e-8) throw new InvalidDataException(id + ": 손 기록은 0초부터 두 표본 이상 필요합니다.");
            double previous = double.NegativeInfinity;
            foreach (var row in hand)
            {
                if (row.Time <= previous || row.Time > clock.release_time_from_motion_start_seconds + 1e-8)
                    throw new InvalidDataException(id + ": 손 시간은 증가하고 Release 이하이어야 합니다.");
                previous = row.Time;
            }
            if (clock.release_time_from_motion_start_seconds - hand[hand.Length - 1].Time
                > hand[hand.Length - 1].Time - hand[hand.Length - 2].Time + 1e-8)
                throw new InvalidDataException(id + ": Release와 마지막 손 표본의 시간 차이가 한 표본 간격을 넘습니다.");
            var releaseRows = Read(release);
            if (releaseRows.Count != 1) throw new InvalidDataException(id + ": 공 Release CSV는 한 행이어야 합니다.");
            var ball = releaseRows[0];
            if (Math.Abs(Number(ball, "time") - clock.release_time_from_motion_start_seconds) > 1e-8
                || Number(ball, "release_event") != 1 || Number(ball, "is_held") != 0)
                throw new InvalidDataException(id + ": 공 Release 행과 JSON의 시각/상태가 다릅니다.");
            if (clock.hand_release_position_unity_m == null || clock.hand_release_position_unity_m.Length != 3)
                throw new InvalidDataException(id + ": 손 종료 위치가 없습니다.");
            Vector3 endpoint = new Vector3(Finite(clock.hand_release_position_unity_m[0]),
                Finite(clock.hand_release_position_unity_m[1]), Finite(clock.hand_release_position_unity_m[2]));
            result.Add(new ExternalThrowReference {
                Id = id, Participant = participant, Distance = trial.distance_m, Folder = Path.GetDirectoryName(controller),
                ControllerPath = controller, ReleasePath = release, ClockPath = clockPath,
                ReleaseTime = clock.release_time_from_motion_start_seconds, CameraReleaseTime = clock.source_camera_release_time_seconds,
                TimeSource = clock.time_source, HandReleasePosition = endpoint, Hand = hand,
                // Explicit simulation assumptions, not invented physical measurements.
                ReleaseState = new ThrowState(new Vector3(0, Finite(Number(ball, "py")), Finite(Number(ball, "pz"))),
                    Quaternion.identity, new Vector3(0, Finite(Number(ball, "vy")), Finite(Number(ball, "vz"))), Vector3.zero)
            });
        }
        return result.OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
    }

    private static string InputPath(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative)) throw new InvalidDataException("Manifest의 입력 경로가 없습니다/상대 경로가 아닙니다.");
        string path = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Manifest 입력은 데이터 루트 안에 있어야 합니다.");
        if (!File.Exists(path)) throw new FileNotFoundException("Manifest 입력 파일이 없습니다.", path);
        return path;
    }

    private static List<Dictionary<string, string>> Read(string path)
    {
        using var reader = new StreamReader(path);
        string[] headers = (reader.ReadLine() ?? throw new InvalidDataException("빈 CSV: " + path)).TrimStart('\uFEFF').Split(',');
        if (headers.Distinct(StringComparer.Ordinal).Count() != headers.Length) throw new InvalidDataException("CSV 중복 열: " + path);
        var result = new List<Dictionary<string, string>>();
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            string[] cells = line.Split(',');
            if (cells.Length != headers.Length) throw new InvalidDataException("CSV 열 개수 오류: " + path);
            var row = new Dictionary<string, string>();
            for (int i = 0; i < headers.Length; i++) row.Add(headers[i], cells[i]);
            result.Add(row);
        }
        return result;
    }
    private static double Number(Dictionary<string, string> row, string name)
    {
        if (!row.TryGetValue(name, out string cell) || !double.TryParse(cell, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            || !double.IsFinite(value) || Math.Abs(value) > float.MaxValue) throw new InvalidDataException("외부 데이터 필수 값 오류: " + name);
        return value;
    }
    private static float Finite(double value)
    {
        if (!double.IsFinite(value) || Math.Abs(value) > float.MaxValue) throw new InvalidDataException("외부 데이터에 유효하지 않은 숫자가 있습니다.");
        return (float)value;
    }
    private static Vector3 Vector(Dictionary<string, string> row, string x, string y, string z) => new Vector3(Finite(Number(row, x)), Finite(Number(row, y)), Finite(Number(row, z)));
}

public static class ExternalReferenceExport
{
    [Serializable] private sealed class Provenance
    {
        public string kind = "Measured release state -> Unity Rigidbody simulation";
        public string controller, releaseVector, releaseClock, controllerSha256, releaseSha256, clockSha256;
        public string timeSource, impactSource;
        public double releaseTime, cameraReleaseTime, lastHandTime, lastHandGap;
        public Vector3 handReleasePosition, simulatedReleasePosition, simulatedVelocity, gravity;
        public float physicsStep;
        public string assumptions = "px=0; vx=0; rotation=identity; angularVelocity=0; hand pose is not aligned to ball pose. No observed full-flight/impact ground truth.";
    }

    // Capture headers and units are retained. All exported flight rows are simulation results.
    public static BallTrajectoryData Save(string directory, ExternalThrowReference input, BallTrajectoryData data)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, input.Id + "_reference_ball.csv");
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
        {
            writer.WriteLine(EvaluationCsv.BallHeader);
            for (int i = 0; i < data.Samples.Count; i++)
            {
                var s = data.Samples[i];
                Vector3 impact = s.impactEvent ? s.impactPosition : Vector3.zero;
                double[] values = { s.time, s.fixedTime, i, s.sampleInterval,
                    s.position.x, s.position.y, s.position.z, s.rotation.x, s.rotation.y, s.rotation.z, s.rotation.w,
                    s.velocity.x, s.velocity.y, s.velocity.z, s.angularVelocity.x, s.angularVelocity.y, s.angularVelocity.z,
                    s.isHeld ? 1 : 0, s.releaseEvent ? 1 : 0, s.impactEvent ? 1 : 0, impact.x, impact.y, impact.z };
                if (values.Any(v => !double.IsFinite(v))) throw new InvalidDataException("Ref 시뮬레이션에 유효하지 않은 값이 있습니다.");
                writer.WriteLine(string.Join(",", values.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
            }
        }
        var info = new Provenance {
            controller = input.ControllerPath, releaseVector = input.ReleasePath, releaseClock = input.ClockPath,
            controllerSha256 = Hash(input.ControllerPath), releaseSha256 = Hash(input.ReleasePath), clockSha256 = Hash(input.ClockPath),
            timeSource = input.TimeSource, releaseTime = input.ReleaseTime, cameraReleaseTime = input.CameraReleaseTime,
            lastHandTime = input.Hand[input.Hand.Length - 1].Time, lastHandGap = input.LastHandGap,
            handReleasePosition = input.HandReleasePosition, simulatedReleasePosition = input.ReleaseState.position,
            simulatedVelocity = input.ReleaseState.velocity, gravity = Physics.gravity, physicsStep = Time.fixedDeltaTime,
            impactSource = data.EstimatedImpactDetails ?? (data.Samples.Any(s => s.impactEvent) ? "Unity Floor collision" : "No Floor impact")
        };
        using (var stream = new FileStream(Path.ChangeExtension(path, ".json"), FileMode.CreateNew, FileAccess.Write, FileShare.Read))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(JsonUtility.ToJson(info, true));
        return new BallTrajectoryData(path, data.Samples) { EstimatedImpactDetails = data.EstimatedImpactDetails, IsSimulatedReference = true };
    }

    public static string Hash(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
