using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

// Visual scale cues only: no collider, input target or change to task coordinates.
public sealed class ScenarioDistanceGuide : MonoBehaviour
{
    private const float FloorOffset = 0.018f;
    private static readonly Color MinorColor = new Color(0.52f, 0.61f, 0.64f, 1);
    private static readonly Color MajorColor = new Color(1f, 0.82f, 0.36f, 1);
    private static readonly Color CurrentColor = new Color(0.15f, 0.92f, 1f, 1);
    private readonly List<Mesh> meshes = new List<Mesh>();
    private readonly List<Material> materials = new List<Material>();
    private GameObject content;

    public void Configure(ExperimentBlock block, Vector3 anchor, Vector3 forward, Material lineMaterial)
    {
        Clear();
        content = new GameObject("Distance markings");
        content.transform.SetParent(transform, false);
        content.transform.SetPositionAndRotation(anchor, Quaternion.LookRotation(forward, Vector3.up));

        bool wall = block.task == "wall";
        float end = wall ? block.distanceM - 0.08f : Mathf.Max(15f, block.distanceM + 2f);
        var minor = new Strips();
        var major = new Strips();
        var current = new Strips();
        for (int metre = 0; metre <= Mathf.FloorToInt(end); metre++)
        {
            bool fifth = metre % 5 == 0;
            (fifth ? major : minor).Add(new Vector3(-4, FloorOffset, metre),
                new Vector3(4, FloorOffset, metre), Vector3.up, fifth ? 0.035f : 0.015f);
        }
        // Longitudinal rails make the one-metre transverse spacing legible in perspective.
        foreach (float x in new[] { -4f, -2f, 2f, 4f })
            minor.Add(new Vector3(x, FloorOffset, 0), new Vector3(x, FloorOffset, end), Vector3.up, 0.012f);
        float currentZ = wall ? block.distanceM - 0.08f : block.distanceM;
        current.Add(new Vector3(-4, FloorOffset + 0.003f, currentZ),
            new Vector3(4, FloorOffset + 0.003f, currentZ), Vector3.up, 0.05f);

        for (int metre = 5; metre <= 15; metre += 5)
        {
            if (metre > (wall ? block.distanceM : end)) continue;
            float z = wall && Mathf.Approximately(metre, block.distanceM) ? currentZ - 0.35f : metre - 0.35f;
            Color color = Mathf.Approximately(metre, block.distanceM) ? CurrentColor : MajorColor;
            foreach (float x in new[] { -3.1f, 3.1f })
                Label(metre + " m", new Vector3(x, FloorOffset + 0.008f, z),
                    Quaternion.Euler(90, 0, 0), 3.6f, color);
        }
        Label("0 m", new Vector3(-3.1f, FloorOffset + 0.008f, 0.2f),
            Quaternion.Euler(90, 0, 0), 3.6f, MajorColor);

        if (wall)
        {
            // Match the front surface of ThrowTaskTarget's wall, facing the participant.
            float z = block.distanceM - 0.02f;
            for (int x = -6; x <= 6; x++)
                minor.Add(new Vector3(x, 0.05f, z), new Vector3(x, 6, z), Vector3.back, 0.012f);
            for (int y = 1; y <= 6; y++)
                minor.Add(new Vector3(-6, y, z), new Vector3(6, y, z), Vector3.back, 0.012f);
            for (int y = 1; y <= 5; y++)
                Label(y + " m", new Vector3(-5.5f, y + 0.2f, z - 0.01f), Quaternion.identity, 3.2f, MinorColor);
            float labelY = Mathf.Max(3, block.targetHeightM + block.targetSizeM * 0.5f + 0.65f);
            Label(block.distanceM.ToString("0.#", CultureInfo.InvariantCulture) + " m",
                new Vector3(0, labelY, z - 0.02f), Quaternion.identity, 8, CurrentColor);
        }
        Render("One metre grid", minor, lineMaterial, MinorColor);
        Render("Five metre marks", major, lineMaterial, MajorColor);
        Render("Current task distance", current, lineMaterial, CurrentColor);
    }

    public void Hide()
    {
        if (content != null) content.SetActive(false);
    }

    private void Label(string value, Vector3 position, Quaternion rotation, float fontSize, Color color)
    {
        var label = new GameObject("Distance " + value).AddComponent<TextMeshPro>();
        label.transform.SetParent(content.transform, false);
        label.transform.localPosition = position;
        label.transform.localRotation = rotation;
        label.font = TMP_Settings.defaultFontAsset;
        label.text = value;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.rectTransform.sizeDelta = new Vector2(4, 1);
        label.raycastTarget = false;
        var renderer = label.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void Render(string name, Strips strips, Material source, Color color)
    {
        if (strips.Vertices.Count == 0) return;
        var obj = new GameObject(name);
        obj.transform.SetParent(content.transform, false);
        var mesh = new Mesh { name = name };
        mesh.SetVertices(strips.Vertices);
        mesh.SetTriangles(strips.Triangles, 0);
        // The existing guide shader multiplies its base colour by vertex colour.
        var colors = new List<Color>(strips.Vertices.Count);
        for (int i = 0; i < strips.Vertices.Count; i++) colors.Add(Color.white);
        mesh.SetColors(colors);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        meshes.Add(mesh);
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        var material = new Material(source) { name = name + " material" };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        materials.Add(material);
        var renderer = obj.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void Clear()
    {
        // Hide immediately; deferred destruction must not leave old block markings visible.
        Hide();
        if (content != null) Destroy(content);
        foreach (var mesh in meshes) if (mesh != null) Destroy(mesh);
        foreach (var material in materials) if (material != null) Destroy(material);
        meshes.Clear();
        materials.Clear();
        content = null;
    }

    private void OnDestroy() => Clear();

    private sealed class Strips
    {
        public readonly List<Vector3> Vertices = new List<Vector3>();
        public readonly List<int> Triangles = new List<int>();
        public void Add(Vector3 a, Vector3 b, Vector3 normal, float width)
        {
            Vector3 side = Vector3.Cross(normal, (b - a).normalized) * (width * 0.5f);
            int i = Vertices.Count;
            Vertices.Add(a - side); Vertices.Add(a + side);
            Vertices.Add(b + side); Vertices.Add(b - side);
            Triangles.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
        }
    }
}
