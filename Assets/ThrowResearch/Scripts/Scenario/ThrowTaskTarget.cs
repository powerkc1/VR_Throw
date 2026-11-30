using System;
using UnityEngine;

[Serializable]
public sealed class ThrowTaskResult
{
    public string task, surface;
    public bool hit;
    public Vector3 targetCenter, contactPosition, axisRight, axisUp;
    public float horizontalErrorM, verticalErrorM, planarErrorM;
}

public sealed class ThrowTaskTarget : MonoBehaviour
{
    public const int ImpactLayer = 3;
    public Vector3 Center { get; private set; }
    public Vector3 Forward { get; private set; }
    public Vector3 Right => Vector3.Cross(Vector3.up, Forward).normalized;
    public float FloorY { get; private set; }
    public ExperimentBlock Block { get; private set; }
    private GameObject wall;
    private LineRenderer outline;
    private Material material;
    private ScenarioDistanceGuide distanceGuide;
    private ScenarioImpactMarker impactMarker;
    public const float WallThickness = 0.1f;
    public const float WallWidth = 60f;
    public const float WallHeight = 30f;

    public void Configure(ExperimentBlock block, Vector3 anchor, Vector3 forward, Material lineMaterial)
    {
        ClearImpact();
        Block = block;
        FloorY = anchor.y;
        Forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
        if (Forward.sqrMagnitude < 0.9f) throw new ArgumentException("Scenario forward direction is invalid.");
        Center = anchor + Forward * block.distanceM + Vector3.up * (block.task == "wall" ? block.targetHeightM : 0);
        if (wall == null)
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Scenario wall";
            wall.transform.SetParent(transform, false);
            wall.layer = ImpactLayer;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader);
            material.color = new Color(0.18f, 0.22f, 0.28f, 1);
            wall.GetComponent<Renderer>().sharedMaterial = material;
            outline = new GameObject("Task boundary").AddComponent<LineRenderer>();
            outline.transform.SetParent(transform, false);
            outline.useWorldSpace = true;
            outline.loop = true;
            outline.widthMultiplier = 0.018f;
            outline.sharedMaterial = lineMaterial;
        }
        wall.SetActive(block.task == "wall");
        wall.transform.SetPositionAndRotation(
            anchor + Forward * (block.distanceM + WallThickness * 0.5f) + Vector3.up * (WallHeight * 0.5f),
            Quaternion.LookRotation(Forward, Vector3.up));
        wall.transform.localScale = new Vector3(WallWidth, WallHeight, WallThickness);
        outline.gameObject.SetActive(true);
        if (block.task == "wall")
        {
            outline.positionCount = 4;
            var r = Right * (block.targetWidthM * 0.5f);
            var u = Vector3.up * (block.targetSizeM * 0.5f);
            var c = Center - Forward * 0.012f;
            outline.SetPositions(new[] { c-r-u, c+r-u, c+r+u, c-r+u });
        }
        else
        {
            outline.positionCount = 64;
            for (int i = 0; i < outline.positionCount; i++)
            {
                float angle = 2 * Mathf.PI * i / outline.positionCount;
                outline.SetPosition(i, Center + Vector3.up * 0.012f +
                    (Right * Mathf.Cos(angle) + Forward * Mathf.Sin(angle)) * block.floorRadiusM);
            }
        }
        if (distanceGuide == null) distanceGuide = gameObject.AddComponent<ScenarioDistanceGuide>();
        distanceGuide.Configure(block, anchor, Forward, lineMaterial);
        Physics.SyncTransforms();
    }

    public void Hide()
    {
        if (wall != null) wall.SetActive(false);
        if (outline != null) outline.gameObject.SetActive(false);
        if (distanceGuide != null) distanceGuide.Hide();
        ClearImpact();
    }

    public void ShowImpact(ThrowTaskResult result)
    {
        if (impactMarker == null)
        {
            var marker = new GameObject("Recorded impact marker");
            marker.transform.SetParent(transform, false);
            impactMarker = marker.AddComponent<ScenarioImpactMarker>();
        }
        bool onWall = result.surface == "wall";
        impactMarker.Show(result.contactPosition, onWall ? -Forward : Vector3.up,
            onWall ? Vector3.up : Forward, outline.sharedMaterial);
    }

    public void ClearImpact()
    {
        if (impactMarker != null) impactMarker.Hide();
    }

    public ThrowTaskResult Evaluate(Vector3 contact)
    {
        bool wallContact = Block.task == "wall" &&
            Mathf.Abs(Vector3.Dot(contact - Center, Forward)) < 0.12f &&
            contact.y > FloorY + 0.005f;
        Vector3 up = Block.task == "wall" ? Vector3.up : Forward;
        float x = Vector3.Dot(contact - Center, Right);
        float y = Vector3.Dot(contact - Center, up);
        bool hit = Block.task == "wall"
            ? wallContact && Mathf.Abs(x) <= Block.targetWidthM / 2 && Mathf.Abs(y) <= Block.targetSizeM / 2
            : Mathf.Abs(contact.y - FloorY) < 0.12f && x*x+y*y <= Block.floorRadiusM*Block.floorRadiusM;
        return new ThrowTaskResult
        {
            task = Block.task, surface = wallContact ? "wall" : "floor_or_other", hit = hit,
            targetCenter = Center, contactPosition = contact, axisRight = Right, axisUp = up,
            horizontalErrorM = x, verticalErrorM = y, planarErrorM = Mathf.Sqrt(x*x+y*y)
        };
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
