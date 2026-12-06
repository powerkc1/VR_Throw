using UnityEngine;
using UnityEngine.Rendering;

// Displays an observed impact only; never creates a collision or edits telemetry.
public sealed class ScenarioImpactMarker : MonoBehaviour
{
    private Mesh mesh;
    private Material material;
    private MeshRenderer markerRenderer;

    public void Show(Vector3 contact, Vector3 normal, Vector3 surfaceUp, Material source)
    {
        if (markerRenderer == null)
        {
            mesh = new Mesh { name = "Impact X" };
            var vertices = new Vector3[8];
            var triangles = new int[12];
            var colors = new Color[8];
            AddStroke(vertices, triangles, 0, 0, new Vector3(-0.18f, -0.18f), new Vector3(0.18f, 0.18f));
            AddStroke(vertices, triangles, 4, 6, new Vector3(-0.18f, 0.18f), new Vector3(0.18f, -0.18f));
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.colors = colors;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(source) { name = "Red impact marker" };
            var red = new Color(1, 0.04f, 0.02f, 1);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", red);
            if (material.HasProperty("_Color")) material.SetColor("_Color", red);
            markerRenderer = gameObject.AddComponent<MeshRenderer>();
            markerRenderer.sharedMaterial = material;
            markerRenderer.shadowCastingMode = ShadowCastingMode.Off;
            markerRenderer.receiveShadows = false;
        }
        transform.SetPositionAndRotation(contact + normal * 0.04f, Quaternion.LookRotation(normal, surfaceUp));
        markerRenderer.enabled = true;
    }

    public void Hide()
    {
        if (markerRenderer != null) markerRenderer.enabled = false;
    }

    private static void AddStroke(Vector3[] vertices, int[] triangles, int vertex, int triangle, Vector3 a, Vector3 b)
    {
        Vector3 side = Vector3.Cross(Vector3.forward, (b-a).normalized) * 0.0175f;
        vertices[vertex] = a-side; vertices[vertex+1] = a+side;
        vertices[vertex+2] = b+side; vertices[vertex+3] = b-side;
        triangles[triangle] = vertex; triangles[triangle+1] = vertex+2; triangles[triangle+2] = vertex+1;
        triangles[triangle+3] = vertex; triangles[triangle+4] = vertex+3; triangles[triangle+5] = vertex+2;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
