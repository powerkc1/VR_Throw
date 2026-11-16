using UnityEngine;

// Temporary simulation contact only; never writes telemetry or ends a trial.
public sealed class CandidateFloorContact : MonoBehaviour
{
    public bool Hit;
    public Vector3 Point;
    private void OnCollisionEnter(Collision collision)
    {
        if(Hit || collision.gameObject.layer!=LayerMask.NameToLayer("Floor")) return;
        Hit=true;
        Point=collision.contactCount>0?collision.GetContact(0).point:transform.position;
    }
}
