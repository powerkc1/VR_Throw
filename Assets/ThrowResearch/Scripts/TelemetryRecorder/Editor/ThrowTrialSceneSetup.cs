using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

public static class ThrowTrialSceneSetup
{
    public const string ScenePath = "Assets/Scenes/TestMode.unity";
    public const string FontPath = "Assets/ThrowResearch/Fonts/TrialGuidance SDF.asset";
    private const string MaterialRoot = "Assets/ThrowResearch/Material/";

    [MenuItem("Throw Research/Configure Participant TestMode")]
    public static void Configure()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var roots = scene.GetRootGameObjects();
        var manager = roots.Single(r => r.name == "ThrowTrialManager").GetComponent<ThrowTrialManager>();
        var ball = roots.Single(r => r.name == "Ball").GetComponent<ThrowBall>();
        ball.Rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var controller = UnityEngine.Object.FindFirstObjectByType<ThrowController>();
        var recorder = UnityEngine.Object.FindFirstObjectByType<ThrowTelemetryRecorder>();
        var referenceObject = roots.FirstOrDefault(r => r.name == "Trial Reference") ?? new GameObject("Trial Reference");
        var display = referenceObject.GetComponent<TrialReferenceDisplay>();
        if (display == null) display = referenceObject.AddComponent<TrialReferenceDisplay>();
        var pathObject = Child(referenceObject.transform, "Reference trajectory");
        var line = pathObject.GetComponent<LineRenderer>();
        if (line == null) line = pathObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.widthMultiplier = 0.018f;
        line.numCapVertices = 4;
        line.positionCount = 0;
        line.sharedMaterial = Material("TrialReferenceLine.mat", new Color(0.15f, 0.92f, 1f, 0.8f));
        var column = Child(referenceObject.transform, "Impact column");
        var area = Child(referenceObject.transform, "Impact area");
        SetMesh(column, "TrialImpactColumn.asset", CylinderMesh(), Material("TrialImpactColumn.mat", new Color(0.1f, 0.85f, 1f, 0.2f)));
        SetMesh(area, "TrialImpactArea.asset", AreaMesh(), Material("TrialImpactArea.mat", new Color(0.1f, 0.85f, 1f, 0.28f)));
        foreach (var collider in referenceObject.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(collider);
        Assign(display, "trajectory", line, "impactColumn", column.transform, "impactArea", area.transform);

        var guidanceObject = roots.FirstOrDefault(r => r.name == "Participant Guidance") ?? new GameObject("Participant Guidance", typeof(RectTransform));
        var guidance = guidanceObject.GetComponent<TrialParticipantGuidance>();
        if (guidance == null) guidance = guidanceObject.AddComponent<TrialParticipantGuidance>();
        var canvas = guidanceObject.GetComponent<Canvas>();
        if (canvas == null) canvas = guidanceObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 5;
        var rect = guidanceObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(1000, 330);
        guidanceObject.transform.localScale = Vector3.one * 0.0015f;
        guidanceObject.transform.position = ball.transform.position + new Vector3(0.65f, 0.85f, 0);
        var panel = Child(guidanceObject.transform, "Instruction panel", true);
        var image = panel.GetComponent<Image>();
        if (image == null) image = panel.AddComponent<Image>();
        image.color = new Color(0.015f, 0.035f, 0.055f, 0.88f);
        image.raycastTarget = false;
        Stretch(panel.GetComponent<RectTransform>(), 0);
        var textObject = Child(panel.transform, "Instruction text", true);
        var text = textObject.GetComponent<TextMeshProUGUI>();
        if (text == null) text = textObject.AddComponent<TextMeshProUGUI>();
        text.font = CreateFont();
        text.fontSize = 36;
        text.alignment = TextAlignmentOptions.Center;
        text.text = "실험 준비 중입니다.";
        text.color = Color.white;
        text.raycastTarget = false;
        Stretch(text.rectTransform, 24);
        var recorderSettings = new SerializedObject(recorder);
        Assign(guidance, "message", text, "head", recorderSettings.FindProperty("headTransform").objectReferenceValue);
        recorderSettings.FindProperty("interactor").objectReferenceValue = controller.Interactor;
        recorderSettings.FindProperty("useRightPrimaryButton").boolValue = false;
        recorderSettings.ApplyModifiedPropertiesWithoutUndo();
        Assign(manager, "controllerRecorder", recorder, "ballRecorder", ball.GetComponent<BallTelemetryRecorder>(), "throwController", controller, "ball", ball, "referenceDisplay", display, "guidance", guidance);
        var settings = new SerializedObject(manager);
        settings.FindProperty("resetBodies").arraySize = 1;
        settings.FindProperty("resetBodies").GetArrayElementAtIndex(0).objectReferenceValue = roots.Single(r => r.name == "Cube").GetComponent<Rigidbody>();
        // An actual Generator recording is bundled for fresh Quest installs with no persistent Reference yet.
        string referenceAsset = Directory.Exists("Assets/ThrowResearch/ThrowData/Reference") ? Directory.GetFiles("Assets/ThrowResearch/ThrowData/Reference", "*_ball.csv").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault() : null;
        if (referenceAsset != null) settings.FindProperty("bundledReferenceFallback").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(referenceAsset.Replace('\\', '/'));
        settings.ApplyModifiedPropertiesWithoutUndo();
        foreach (var debug in UnityEngine.Object.FindObjectsByType<TelemetryDebugText>(FindObjectsInactive.Include, FindObjectsSortMode.None)) debug.gameObject.SetActive(false);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Trial Setup] TestMode wired: reference, nonphysical markers, Korean world guidance, capture manager and reset references.");
    }

    private static GameObject Child(Transform parent, string name, bool ui = false)
    {
        var found = parent.Find(name);
        if (found != null) return found.gameObject;
        var child = ui ? new GameObject(name, typeof(RectTransform)) : new GameObject(name);
        child.transform.SetParent(parent, false);
        return child;
    }
    private static void Stretch(RectTransform rect, float margin)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * margin; rect.offsetMax = Vector2.one * -margin;
    }
    private static void Assign(UnityEngine.Object target, params object[] fields)
    {
        var settings = new SerializedObject(target);
        for (int i = 0; i < fields.Length; i += 2) settings.FindProperty((string)fields[i]).objectReferenceValue = (UnityEngine.Object)fields[i + 1];
        settings.ApplyModifiedPropertiesWithoutUndo();
    }
    private static Material Material(string name, Color color)
    {
        string path = MaterialRoot + name;
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null) { material = new Material(Shader.Find("ThrowResearch/TransparentTrialGuide")); AssetDatabase.CreateAsset(material, path); }
        material.SetColor("_BaseColor", color);
        EditorUtility.SetDirty(material);
        return material;
    }
    private static void SetMesh(GameObject target, string name, Mesh generated, Material material)
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MaterialRoot + name);
        if (mesh == null) { mesh = generated; AssetDatabase.CreateAsset(mesh, MaterialRoot + name); }
        else UnityEngine.Object.DestroyImmediate(generated);
        var filter = target.GetComponent<MeshFilter>();
        if (filter == null) filter = target.AddComponent<MeshFilter>();
        filter.sharedMesh = mesh;
        var renderer = target.GetComponent<MeshRenderer>();
        if (renderer == null) renderer = target.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }
    private static Mesh CylinderMesh()
    {
        const int count = 48;
        var vertices = new List<Vector3>(); var triangles = new List<int>();
        for (int i = 0; i <= count; i++)
        {
            float angle = i * Mathf.PI * 2 / count;
            vertices.Add(new Vector3(Mathf.Cos(angle) * 0.5f, -0.5f, Mathf.Sin(angle) * 0.5f));
            vertices.Add(new Vector3(Mathf.Cos(angle) * 0.5f, 0.5f, Mathf.Sin(angle) * 0.5f));
            if (i < count) triangles.AddRange(new[] { 2*i, 2*i+1, 2*i+2, 2*i+1, 2*i+3, 2*i+2 });
        }
        var mesh = new Mesh { name = "Nonphysical impact column" };
        mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetColors(Enumerable.Repeat(Color.white, vertices.Count).ToList()); mesh.RecalculateBounds();
        return mesh;
    }
    private static Mesh AreaMesh()
    {
        const int count = 64;
        var vertices = new List<Vector3> { Vector3.zero }; var colors = new List<Color> { Color.white }; var triangles = new List<int>();
        for (int i = 0; i <= count; i++)
        {
            float angle = i * Mathf.PI * 2 / count;
            vertices.Add(new Vector3(Mathf.Cos(angle) * 0.5f, 0, Mathf.Sin(angle) * 0.5f));
            colors.Add(new Color(1, 1, 1, 0));
            if (i < count) triangles.AddRange(new[] { 0, i + 2, i + 1 });
        }
        var mesh = new Mesh { name = "Nonphysical radial impact area" };
        mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.SetColors(colors); mesh.RecalculateBounds();
        return mesh;
    }
    [MenuItem("Throw Research/Refresh Participant Guidance Font")]
    public static void RefreshGuidanceFont()
    {
        CreateFont();
        AssetDatabase.SaveAssets();
    }

    private static TMP_FontAsset CreateFont()
    {
        var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        string chars = new string(ThrowTrialManager.GuidanceCharacters.Where(c => !char.IsWhiteSpace(c)).Distinct().ToArray());
        if (asset != null)
        {
            chars = new string(chars.Where(c => !asset.HasCharacter(c)).ToArray());
            if (chars.Length == 0) return asset;
        }
        var font = AssetDatabase.LoadAssetAtPath<Font>("Assets/ThrowResearch/Fonts/NanumGothic-Regular.ttf");
        if (font == null) throw new FileNotFoundException("Import the licensed NanumGothic font before scene setup.");
        bool creating = asset == null;
        if (creating) asset = TMP_FontAsset.CreateFontAsset(font, 64, 8, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic);
        else
        {
            asset.atlasPopulationMode = AtlasPopulationMode.Dynamic;
            var fontSettings = new SerializedObject(asset);
            fontSettings.FindProperty("m_SourceFontFile").objectReferenceValue = font;
            fontSettings.ApplyModifiedPropertiesWithoutUndo();
        }
        asset.name = "TrialGuidance SDF";
        if (!asset.TryAddCharacters(chars, out string missing)) throw new InvalidOperationException("Missing instruction glyphs: " + missing);
        asset.atlasPopulationMode = AtlasPopulationMode.Static;
        if (creating) AssetDatabase.CreateAsset(asset, FontPath);
        foreach (var texture in asset.atlasTextures)
        {
            texture.name = "Guidance atlas";
            if (!AssetDatabase.Contains(texture)) AssetDatabase.AddObjectToAsset(texture, asset);
            EditorUtility.SetDirty(texture);
        }
        asset.material.name = "Guidance SDF material";
        if (!AssetDatabase.Contains(asset.material)) AssetDatabase.AddObjectToAsset(asset.material, asset);
        EditorUtility.SetDirty(asset);
        return asset;
    }
}
