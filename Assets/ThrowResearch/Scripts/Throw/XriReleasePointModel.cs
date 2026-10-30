using UnityEngine;

// R0: the native Grip-driven XRI SelectExit event determines the release time.
// This component does not influence selection or position.
public sealed class XriReleasePointModel : MonoBehaviour, IReleasePointModel
{
    public void Begin(ThrowBall ball, ThrowMotionHistory history) { }
    public bool Tick(ThrowMotionHistory history, out ReleasePointDecision decision)
    { decision = default; return false; }
    public void End() { }

    public ReleasePointDecision FromSelectExit(ThrowBall ball, double eventTime)
    {
        return ReleasePointDecision.Success(eventTime, eventTime,
            ball.transform.position, ball.transform.rotation);
    }
}
