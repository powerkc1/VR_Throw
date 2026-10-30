using UnityEngine;

// V0 is a marker/adapter, not a rewritten XRI velocity estimator.
public sealed class XriVelocityModel : MonoBehaviour, IInitialVelocityModel
{
    public bool UsesNativeXriDetach => true;
    public bool TryEstimate(ThrowMotionHistory history, ReleasePointDecision release,
        out ThrowState state, out string failureReason)
    {
        state = default;
        failureReason = "XRI native velocity is produced by XRGrabInteractable.Detach.";
        return false;
    }
}
