using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

// Scene-only task preview. The fixed CSVs remain in their original coordinate frame.
public sealed class EvaluationTaskLayout : MonoBehaviour
{
    [Serializable] private sealed class Catalog { public EvaluationTaskReference[] tasks; }
    [SerializeField] private TextAsset references;
    [SerializeField] private Transform throwStart;
    [SerializeField] private GameObject[] targets;
    [SerializeField] private Mesh impactColumnMesh;
    [SerializeField] private Material impactColumnMaterial;
    [SerializeField] private Material targetOutlineMaterial;
    private EvaluationTaskReference[] tasks;
    private BallTrajectoryData[] trajectories;
    private bool[] showReference;
    private Mesh brickMesh;
    private Material[] brickMaterials;
    public int SelectedIndex { get; private set; } = -1;
    internal IReadOnlyList<EvaluationTaskReference> Tasks => tasks;
    internal bool ReferenceVisible => showReference[SelectedIndex];

    internal void Initialize(ThrowEvaluationManager manager)
    {
        tasks = JsonUtility.FromJson<Catalog>(references.text)?.tasks;
        if (tasks == null || tasks.Length != 6 || targets.Length != tasks.Length)
            throw new InvalidDataException("평가 씬의 Task와 Ref는 각각 6개여야 합니다.");
        trajectories = new BallTrajectoryData[tasks.Length];
        showReference = new bool[tasks.Length];
        manager.visualizer.UseTaskTargetMarkers();
        for (int i = 0; i < tasks.Length; i++)
        {
            var task = tasks[i];
            var data = BallCsvLoader.ParseReference(task.csv, task.csvName);
            var offset = Vector3.right * (throwStart.position.x - task.contact.x);
            trajectories[i] = new BallTrajectoryData(data.SourcePath, data.Samples.Select(sample =>
            {
                sample.position += offset;
                if (sample.impactEvent) sample.impactPosition += offset;
                return sample;
            }));
            showReference[i] = true;
            if (task.IsWall) AddBrickFacing(targets[i].transform.Find("Wall Surface"));
            AddTargetGuide(targets[i].transform, task.IsWall);
        }
        manager.visualizer.SetSimulationVisible(true);
        Select(manager, 4); // Same 10 m wall task as the approved opening view.
    }

    internal void Select(ThrowEvaluationManager manager, int index)
    {
        if (index == SelectedIndex) return;
        SelectedIndex = index;
        for (int i = 0; i < targets.Length; i++) targets[i].SetActive(i == index);
        Present(manager);
    }

    internal void ToggleReference(ThrowEvaluationManager manager)
    {
        showReference[SelectedIndex] = !ReferenceVisible;
        Present(manager);
    }

    private void Present(ThrowEvaluationManager manager) =>
        manager.ShowTaskReference(trajectories[SelectedIndex], ReferenceVisible);

    private void AddBrickFacing(Transform surface)
    {
        var backing = surface.GetComponent<MeshRenderer>();
        if (brickMesh == null) BuildBrickFacing(surface.GetComponent<MeshFilter>().sharedMesh, backing.sharedMaterial);
        var mortar = new MaterialPropertyBlock();
        mortar.SetColor("_BaseColor", new Color(.22f, .125f, .11f));
        backing.SetPropertyBlock(mortar);
        var facing = new GameObject("Brick Facing");
        facing.transform.SetParent(surface, false);
        facing.AddComponent<MeshFilter>().sharedMesh = brickMesh;
        facing.AddComponent<MeshRenderer>().sharedMaterials = brickMaterials;
    }

    private void AddTargetGuide(Transform target, bool wall)
    {
        var outline = new GameObject("Task Boundary").AddComponent<LineRenderer>();
        outline.transform.SetParent(target, false);
        outline.useWorldSpace = true;
        outline.loop = true;
        outline.sharedMaterial = targetOutlineMaterial;
        outline.widthMultiplier = .018f;
        outline.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (wall) target.Find("Target Circle").GetComponent<MeshRenderer>().enabled = false;
        Vector3 center = wall ? target.position - throwStart.forward * .012f : target.position;
        Vector3 planeUp = wall ? Vector3.up : throwStart.forward;
        outline.positionCount = 64;
        for (int i = 0; i < outline.positionCount; i++)
        {
            float angle = 2 * Mathf.PI * i / outline.positionCount;
            outline.SetPosition(i, center + (throwStart.right * Mathf.Cos(angle) + planeUp * Mathf.Sin(angle))
                * EvaluationTaskReference.TargetRadiusM);
        }
        if (wall) return;

        var column = new GameObject("Impact Column");
        column.transform.SetParent(target, false);
        column.transform.localPosition = Vector3.up * 1.5f;
        column.transform.localScale = new Vector3(.4f / target.lossyScale.x, 3f, .4f / target.lossyScale.z);
        column.AddComponent<MeshFilter>().sharedMesh = impactColumnMesh;
        var renderer = column.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = impactColumnMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void BuildBrickFacing(Mesh cube, Material material)
    {
        var colors = new[] { new Color(.50f, .25f, .21f), new Color(.55f, .28f, .23f), new Color(.46f, .22f, .19f) };
        var bricks = colors.Select(_ => new List<CombineInstance>()).ToArray();
        const int rows = 11, columns = 12;
        const float joint = .003f;
        for (int row = 0; row < rows; row++)
        for (int col = -1; col < columns; col++)
        {
            float start = (col + (row % 2) * .5f) / columns;
            float left = Mathf.Max(0, start), right = Mathf.Min(1, start + 1f / columns);
            if (right - left <= joint) continue;
            var position = new Vector3((left + right) * .5f - .5f, (row + .5f) / rows - .5f, .47f);
            var size = new Vector3(right - left - joint, 1f / rows - joint, .08f);
            bricks[(col + 1 + row * 7) % colors.Length].Add(new CombineInstance
                { mesh = cube, transform = Matrix4x4.TRS(position, Quaternion.identity, size) });
        }
        brickMaterials = colors.Select(color => new Material(material) { color = color }).ToArray();
        var layers = bricks.Select(group =>
        {
            var mesh = new Mesh();
            mesh.CombineMeshes(group.ToArray(), true, true);
            return new CombineInstance { mesh = mesh, transform = Matrix4x4.identity };
        }).ToArray();
        brickMesh = new Mesh { name = "Evaluation Brick Facing" };
        brickMesh.CombineMeshes(layers, false, true);
        foreach (var layer in layers) Destroy(layer.mesh);
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (throwStart == null || Camera.current == null || Camera.current.cameraType != CameraType.SceneView) return;
        Gizmos.color = new Color(.72f, .46f, .95f);
        Vector3 p = throwStart.position + Vector3.up * .02f;
        Vector3 forward = throwStart.forward, right = throwStart.right;
        Gizmos.DrawLine(p - right * .38f, p + right * .38f);
        Gizmos.DrawLine(p, p + forward * .55f);
        Gizmos.DrawLine(p + forward * .55f, p + forward * .34f + right * .12f);
        Gizmos.DrawLine(p + forward * .55f, p + forward * .34f - right * .12f);
    }
#endif

    private void OnDestroy()
    {
        if (brickMesh != null) Destroy(brickMesh);
        if (brickMaterials != null) foreach (var material in brickMaterials) Destroy(material);
    }
}
