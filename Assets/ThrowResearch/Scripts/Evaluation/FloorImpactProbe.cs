#if UNITY_EDITOR
using UnityEngine;

// Temporary component attached only by FloorImpactAuditChecks in an isolated test project.
public sealed class FloorImpactProbe : MonoBehaviour
{
    public int floorEnters, floorStays;
    public void ResetCounts() { floorEnters = floorStays = 0; }
    private void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.layer == LayerMask.NameToLayer("Floor")) floorEnters++;
    }
    private void OnCollisionStay(Collision collision)
    {
        if (collision.gameObject.layer == LayerMask.NameToLayer("Floor")) floorStays++;
    }
}
#endif
