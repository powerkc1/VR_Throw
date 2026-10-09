using UnityEngine;


public enum BaselineReleaseRule
{
    GripReleased,
    TriggerReleased,
    EitherReleased,
    BothReleased
}


public class XriBaselineThrowAlgorithm :
    MonoBehaviour,
    IThrowAlgorithm
{
    [Header("Release Detection")]

    [SerializeField]
    private BaselineReleaseRule releaseRule =
        BaselineReleaseRule.BothReleased;


    [Range(0f, 1f)]
    [SerializeField]
    private float gripReleaseThreshold = 0.2f;

    [Range(0f, 1f)]
    [SerializeField]
    private float triggerReleaseThreshold = 0.2f;


    private bool active;


    public void BeginThrow()
    {
        active = true;
    }


    public bool TryDecide(
        ThrowMotionHistory history,
        out ThrowDecision decision)
    {
        decision = default;


        if (!active ||
            history == null ||
            !history.HasSamples)
        {
            return false;
        }


        ThrowMotionSample latest =
            history.Latest;


        bool gripReleased =
            latest.grip <=
            gripReleaseThreshold;

        bool triggerReleased =
            latest.trigger <=
            triggerReleaseThreshold;


        bool shouldRelease =
            releaseRule switch
            {
                BaselineReleaseRule.GripReleased
                    => gripReleased,

                BaselineReleaseRule.TriggerReleased
                    => triggerReleased,

                BaselineReleaseRule.EitherReleased
                    => gripReleased ||
                       triggerReleased,

                BaselineReleaseRule.BothReleased
                    => gripReleased &&
                       triggerReleased,

                _ => false
            };


        if (!shouldRelease)
            return false;


        active = false;

        // 위치/속도는 우리가 계산하지 않음.
        // XRI 기본 Throw를 그대로 사용.
        decision =
            ThrowDecision.XriNative();

        return true;
    }


    public void EndThrow()
    {
        active = false;
    }
}