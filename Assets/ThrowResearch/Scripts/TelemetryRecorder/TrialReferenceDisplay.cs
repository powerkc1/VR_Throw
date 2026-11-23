using UnityEngine;

public class TrialReferenceDisplay : MonoBehaviour
{
    [SerializeField] private LineRenderer trajectory;
    [SerializeField] private Transform impactColumn;
    [SerializeField] private Transform impactArea;
    [SerializeField, Min(0.02f)] private float columnRadius = 0.15f;
    [SerializeField, Min(0.05f)] private float columnHeight = 1f;
    [SerializeField, Min(0.05f)] private float areaRadius = 0.65f;
    [SerializeField, Min(0f)] private float groundOffset = 0.012f;
    [SerializeField] private LayerMask groundLayers = 1 << 3;
    public Vector3 DisplayGroundPoint { get; private set; }
    public Material TrajectoryMaterial => trajectory.sharedMaterial;

    public void ShowScenario(CaptureReferenceTrajectory reference, ThrowTaskTarget task)
    {
        trajectory.positionCount = reference.Positions.Count;
        for (int i = 0; i < reference.Positions.Count; i++) trajectory.SetPosition(i, reference.Positions[i]);
        impactColumn.gameObject.SetActive(task.Block.task == "floor");
        impactArea.gameObject.SetActive(task.Block.task == "floor");
        if (task.Block.task == "floor")
        {
            ShowTarget(task.Center);
            impactArea.localScale = new Vector3(task.Block.floorRadiusM * 2, 1, task.Block.floorRadiusM * 2);
        }
        gameObject.SetActive(true);
    }

    public void Show(CaptureReferenceTrajectory reference)
    {
        trajectory.positionCount = reference.Positions.Count;
        for (int i = 0; i < reference.Positions.Count; i++) trajectory.SetPosition(i, reference.Positions[i]);
        ShowTarget(reference.ImpactPosition);
    }

    public void ShowTargetOnly(Vector3 target)
    {
        trajectory.positionCount = 0;
        ShowTarget(target);
    }

    public void ShowTarget(Vector3 target)
    {
        impactColumn.gameObject.SetActive(true);
        impactArea.gameObject.SetActive(true);
        // Ground only the decorative markers. CSV trajectory and measured impact are never rewritten.
        Physics.SyncTransforms();
        Vector3 floorPoint = target;
        if (Physics.Raycast(floorPoint + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 20f, groundLayers, QueryTriggerInteraction.Ignore))
            floorPoint = hit.point;
        DisplayGroundPoint = floorPoint;
        Vector3 ground = floorPoint + Vector3.up * groundOffset;
        impactColumn.position = ground + Vector3.up * (columnHeight * 0.5f);
        impactColumn.localScale = new Vector3(columnRadius * 2, columnHeight, columnRadius * 2);
        impactArea.position = ground;
        impactArea.localScale = new Vector3(areaRadius * 2, 1, areaRadius * 2);
        gameObject.SetActive(true);
    }

    public void Hide() => gameObject.SetActive(false);
}
