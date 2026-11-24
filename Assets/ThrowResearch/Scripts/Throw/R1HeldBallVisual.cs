using UnityEngine;

/// <summary>
/// Previews the R1 ball center by offsetting the Ball's mesh/collider child.
/// XRI still owns the selected Rigidbody root and its native throw estimator.
/// This component changes only the held child pose. The Rigidbody root is
/// moved to the exact release center AFTER XRI detach, preserving V0 velocity.
/// </summary>
[DefaultExecutionOrder(1000)]
public sealed class R1HeldBallVisual : MonoBehaviour
{
    [SerializeField] private Transform visualAndColliderChild;
    private Vector3 originalLocalPosition;
    private bool initialized;
    private bool hasPreview;
    private Vector3 worldOffset;
    private ThrowBall ball;

    private void Awake() { Initialize(); }

    private void Initialize()
    {
        if (initialized) return;
        ball = GetComponent<ThrowBall>();
        if (visualAndColliderChild == null)
        {
            var renderer = GetComponentInChildren<MeshRenderer>(true);
            if (renderer != null) visualAndColliderChild = renderer.transform;
        }
        if (visualAndColliderChild == null || visualAndColliderChild.parent != transform)
        {
            Debug.LogError("[R1 visual] Set a direct child containing the Ball mesh and collider.", this);
            return;
        }
        originalLocalPosition = visualAndColliderChild.localPosition;
        initialized = true;
    }

    public void Preview(Vector3 relativeOffsetWorld)
    {
        Initialize();
        if (!initialized) return;
        worldOffset = relativeOffsetWorld;
        hasPreview = true;
        ApplyPreview();
    }

    private void LateUpdate()
    {
        if (hasPreview && ball != null && ball.IsHeld) ApplyPreview();
    }

    private void ApplyPreview()
    {
        // Match exactly the XRI root offset used by the release decision.
        visualAndColliderChild.localPosition = originalLocalPosition +
            transform.InverseTransformPoint(transform.position + worldOffset);
    }

    public void ClearPreview()
    {
        if (!initialized) return;
        hasPreview = false;
        worldOffset = Vector3.zero;
        visualAndColliderChild.localPosition = originalLocalPosition;
    }

    private void OnDisable() { ClearPreview(); }
}
