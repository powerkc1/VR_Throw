using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public static class TrajectoryGeneratorSetup
{
    public const string ScenePath = "Assets/Scenes/TrajectoryGenerator.unity";

    [MenuItem("Throw Research/Complete Trajectory Generator Scene")]
    public static void Configure()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var roots = scene.GetRootGameObjects();
        var ball = roots.Single(r => r.name == "Ball");
        var launchPoint = roots.Single(r => r.name == "LaunchPoint").transform;
        ball.GetComponent<XRGrabInteractable>().enabled = false;
        // Reference launch speeds are configurable; prevent fast balls crossing the thin floor between steps.
        ball.GetComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var root = roots.FirstOrDefault(r => r.name == "Trajectory Generator") ?? new GameObject("Trajectory Generator");
        var launcher = root.GetComponent<BallLaunch>();
        if (launcher == null) launcher = root.AddComponent<BallLaunch>();
        var line = root.GetComponent<LineRenderer>();
        if (line == null) line = root.AddComponent<LineRenderer>();
        const string materialPath = "Assets/ThrowResearch/Material/ReferenceTrajectory.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", new Color(0.1f, 0.85f, 0.9f));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.widthMultiplier = 0.025f;
        line.numCapVertices = 4;
        line.positionCount = 0;
        var settings = new SerializedObject(launcher);
        settings.FindProperty("ballRb").objectReferenceValue = ball.GetComponent<Rigidbody>();
        settings.FindProperty("launchPoint").objectReferenceValue = launchPoint;
        settings.FindProperty("recorder").objectReferenceValue = ball.GetComponent<BallTelemetryRecorder>();
        settings.FindProperty("trajectory").objectReferenceValue = line;
        settings.ApplyModifiedPropertiesWithoutUndo();
        var camera = roots.Single(r => r.name == "Main Camera").GetComponent<Camera>();
        Vector3 target = launchPoint.position + new Vector3(0, -0.5f, 4);
        camera.transform.position = target + new Vector3(13, 5, -2);
        camera.transform.LookAt(target);
        camera.orthographic = true;
        camera.orthographicSize = 6.5f;
        camera.rect = new Rect(0.32f, 0, 0.68f, 1);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.04f, 0.06f, 0.09f);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("[Trajectory Generator] Scene wired and saved.");
    }

    [MenuItem("Throw Research/CSV/Open Storage Folder")]
    public static void OpenStorage()
    {
        ThrowCsvStorage.EnsureFolders();
        EditorUtility.RevealInFinder(ThrowCsvStorage.Root);
    }

    [MenuItem("Throw Research/CSV/Organize Legacy Capture Files")]
    public static void OrganizeStorage() =>
        Debug.Log("[CSV Storage] Moved " + ThrowCsvStorage.OrganizeLegacyFiles() + " files under " + ThrowCsvStorage.Root);
}
