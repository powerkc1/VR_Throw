using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

using UnityEngine;

public class CsvThrowLoader : MonoBehaviour
{
    [Header("CSV Source")]
    [SerializeField]
    private bool loadLatest = true;

    [Tooltip(
        "Load Latest가 꺼져 있을 때 사용할 경로.\n" +
        "파일명만 적으면 ThrowTelemetry 폴더 안에서 찾습니다.")]
    [SerializeField]
    private string specificFilePath = "";

    public ThrowData Load()
    {
        string path = ResolveCsvPath();

        if (string.IsNullOrEmpty(path))
        {
            Debug.LogError("[CSV Loader] CSV 파일을 찾지 못했습니다.");
            return null;
        }

        Debug.Log($"[CSV Loader] Loading: {path}");

        return ParseCsv(path);
    }

    public ThrowData LoadPath(string path)
    {
        foreach (var row in EvaluationCsv.Read(path, EvaluationCsv.ControllerHeaders))
        {
            EvaluationCsv.Flag(row, "xri_select");
            EvaluationCsv.Flag(row, "is_tracked");
            EvaluationCsv.Rotation(row, "world_rx", "world_ry", "world_rz", "world_rw");
            if (row["grip"] < 0 || row["grip"] > 1 || row["trigger"] < 0 || row["trigger"] > 1)
                throw new InvalidDataException("Grip/trigger must be raw values in [0,1].");
        }
        return ParseCsv(path);
    }

    private string ResolveCsvPath()
    {
        string folder = Path.Combine(
            Application.persistentDataPath,
            "ThrowTelemetry"
        );

        if (!Directory.Exists(folder))
        {
            Debug.LogError(
                $"[CSV Loader] 폴더가 존재하지 않습니다:\n{folder}"
            );

            return null;
        }

        if (loadLatest)
        {
            string latest =
            Directory
                .EnumerateFiles(folder, "*_controller.csv")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

            return latest;
        }

        if (string.IsNullOrWhiteSpace(specificFilePath))
            return null;

        // 절대경로를 직접 넣은 경우
        if (Path.IsPathRooted(specificFilePath))
            return specificFilePath;

        // 파일명만 넣은 경우
        return Path.Combine(folder, specificFilePath);
    }

    private ThrowData ParseCsv(string path)
    {
        string[] lines = File.ReadAllLines(path);

        if (lines.Length < 2)
        {
            Debug.LogError("[CSV Loader] 데이터가 없습니다.");
            return null;
        }

        string[] headers = lines[0].Split(',');

        Dictionary<string, int> columns =
            new Dictionary<string, int>(
                StringComparer.OrdinalIgnoreCase
            );

        for (int i = 0; i < headers.Length; i++)
        {
            columns[headers[i].Trim()] = i;
        }

        ThrowData data = new ThrowData(path);

        for (int i = 1; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            string[] cells = lines[i].Split(',');

            ThrowSample sample = new ThrowSample
            {
                time = GetDouble(cells, columns, "time"),
                frame = GetInt(cells, columns, "frame"),

                sampleInterval =
                    GetDouble(cells, columns, "sample_interval"),

                sampleHz =
                    GetDouble(cells, columns, "sample_hz"),

                worldPosition = new Vector3(
                    GetFloat(cells, columns, "world_px"),
                    GetFloat(cells, columns, "world_py"),
                    GetFloat(cells, columns, "world_pz")
                ),

                worldRotation = new Quaternion(
                    GetFloat(cells, columns, "world_rx"),
                    GetFloat(cells, columns, "world_ry"),
                    GetFloat(cells, columns, "world_rz"),
                    GetFloat(cells, columns, "world_rw", 1f)
                ),

                headWorldPosition = new Vector3(
                    GetFloat(cells, columns, "head_px"),
                    GetFloat(cells, columns, "head_py"),
                    GetFloat(cells, columns, "head_pz")
                ),

                headWorldRotation = new Quaternion(
                    GetFloat(cells, columns, "head_rx"),
                    GetFloat(cells, columns, "head_ry"),
                    GetFloat(cells, columns, "head_rz"),
                    GetFloat(cells, columns, "head_rw", 1f)
                ),

                localPosition = new Vector3(
                    GetFloat(cells, columns, "local_px"),
                    GetFloat(cells, columns, "local_py"),
                    GetFloat(cells, columns, "local_pz")
                ),

                localRotation = new Quaternion(
                    GetFloat(cells, columns, "local_rx"),
                    GetFloat(cells, columns, "local_ry"),
                    GetFloat(cells, columns, "local_rz"),
                    GetFloat(cells, columns, "local_rw", 1f)
                ),

                runtimeVelocity = new Vector3(
                    GetFloat(cells, columns, "runtime_vx"),
                    GetFloat(cells, columns, "runtime_vy"),
                    GetFloat(cells, columns, "runtime_vz")
                ),

                runtimeAngularVelocity = new Vector3(
                    GetFloat(cells, columns, "runtime_avx"),
                    GetFloat(cells, columns, "runtime_avy"),
                    GetFloat(cells, columns, "runtime_avz")
                ),

                calculatedVelocity = new Vector3(
                    GetFloat(cells, columns, "calc_vx"),
                    GetFloat(cells, columns, "calc_vy"),
                    GetFloat(cells, columns, "calc_vz")
                ),

                calculatedAngularVelocity = new Vector3(
                    GetFloat(cells, columns, "calc_avx"),
                    GetFloat(cells, columns, "calc_avy"),
                    GetFloat(cells, columns, "calc_avz")
                ),

                grip =
                    GetFloat(cells, columns, "grip"),

                trigger =
                    GetFloat(cells, columns, "trigger"),

                xriSelect =
                    GetBool(cells, columns, "xri_select"),
                
                isTracked =
                    GetBool(cells, columns, "is_tracked"),

                trackingState =
                    GetInt(cells, columns, "tracking_state")
            };

            data.Samples.Add(sample);
        }

        Debug.Log(
            $"[CSV Loader] {data.Samples.Count} samples loaded."
        );

        return data;
    }

    private static float GetFloat(
        string[] cells,
        Dictionary<string, int> columns,
        string name,
        float defaultValue = 0f)
    {
        if (!columns.TryGetValue(name, out int index))
            return defaultValue;

        if (index >= cells.Length)
            return defaultValue;

        if (float.TryParse(
            cells[index],
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out float value))
        {
            return value;
        }

        return defaultValue;
    }

    private static double GetDouble(
        string[] cells,
        Dictionary<string, int> columns,
        string name,
        double defaultValue = 0.0)
    {
        if (!columns.TryGetValue(name, out int index))
            return defaultValue;

        if (index >= cells.Length)
            return defaultValue;

        if (double.TryParse(
            cells[index],
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out double value))
        {
            return value;
        }

        return defaultValue;
    }

    private static int GetInt(
        string[] cells,
        Dictionary<string, int> columns,
        string name,
        int defaultValue = 0)
    {
        if (!columns.TryGetValue(name, out int index))
            return defaultValue;

        if (index >= cells.Length)
            return defaultValue;

        if (int.TryParse(
            cells[index],
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int value))
        {
            return value;
        }

        return defaultValue;
    }

    private static bool GetBool(
        string[] cells,
        Dictionary<string, int> columns,
        string name)
    {
        if (!columns.TryGetValue(name, out int index))
            return false;

        if (index >= cells.Length)
            return false;

        string value = cells[index].Trim();

        return value == "1"
               || value.Equals(
                   "true",
                   StringComparison.OrdinalIgnoreCase
               );
    }
}
