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
    public const float WallThickness = 0.1f;
    public const float WallWidth = 60f;
    public const float WallHeight = 30f;
    internal const float StudyTargetRadiusM = .65f;
    private const float StudyWallThickness = .18f;
    private const float StudyWallWidth = 6f;
    private const float StudyWallHeight = 4.4f;

    public void Configure(ExperimentBlock block, Vector3 anchor, Vector3 forward, Material lineMaterial)
    {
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
        float thickness = block.IsStudy ? StudyWallThickness : WallThickness;
        float height = block.IsStudy ? StudyWallHeight : WallHeight;
        wall.transform.SetPositionAndRotation(
            anchor + Forward * (block.distanceM + thickness * 0.5f) + Vector3.up * (height * 0.5f),
            Quaternion.LookRotation(Forward, Vector3.up));
        wall.transform.localScale = new Vector3(block.IsStudy ? StudyWallWidth : WallWidth, height, thickness);
        outline.gameObject.SetActive(true);
        bool isWall = block.task == "wall";
        if (isWall && !block.IsStudy)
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
            Vector3 axisUp = isWall ? Vector3.up : Forward;
            Vector3 center = isWall ? Center - Forward * .012f : Center + Vector3.up * .012f;
            for (int i = 0; i < outline.positionCount; i++)
            {
                float angle = 2 * Mathf.PI * i / outline.positionCount;
                outline.SetPosition(i, center + (Right * Mathf.Cos(angle) + axisUp * Mathf.Sin(angle)) * block.floorRadiusM);
            }
        }
        Physics.SyncTransforms();
    }

    public void Hide()
    {
        if (wall != null) wall.SetActive(false);
        if (outline != null) outline.gameObject.SetActive(false);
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

    internal ThrowTaskResult EvaluateStudyContact(Vector3 contact, Collider surface, Collider floor)
    {
        bool isWall = Block.task == "wall";
        bool wallContact = surface != null && surface.gameObject == wall &&
            Mathf.Abs(Vector3.Dot(contact - Center, Forward)) <= .02f;
        bool floorContact = surface == floor && Mathf.Abs(contact.y - FloorY) <= .02f;
        Vector3 up = isWall ? Vector3.up : Forward;
        float x = Vector3.Dot(contact - Center, Right);
        float y = Vector3.Dot(contact - Center, up);
        float squaredError = x * x + y * y;
        return new ThrowTaskResult
        {
            task = Block.task, surface = wallContact ? "wall" : floorContact ? "floor" : "other",
            hit = (isWall ? wallContact : floorContact) && squaredError <= StudyTargetRadiusM * StudyTargetRadiusM,
            targetCenter = Center, contactPosition = contact, axisRight = Right, axisUp = up,
            horizontalErrorM = x, verticalErrorM = y, planarErrorM = Mathf.Sqrt(squaredError)
        };
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}
