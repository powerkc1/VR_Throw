using UnityEngine;

public class TestBacktrackThrowAlgorithm :
    MonoBehaviour,
    IThrowAlgorithm
{
    [Header("TEST ONLY")]

    [Range(0f, 1f)]
    [SerializeField]
    private float gripReleaseThreshold = 0.2f;

    [Range(0f, 1f)]
    [SerializeField]
    private float triggerReleaseThreshold = 0.2f;


    [SerializeField]
    private float backtrackSeconds = 0.05f;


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


        // 테스트용일 뿐.
        // 실제 Proposed 알고리즘은
        // 이 조건 자체를 완전히 교체.
        bool shouldThrow =
            latest.grip <=
                gripReleaseThreshold &&
            latest.trigger <=
                triggerReleaseThreshold;


        if (!shouldThrow)
            return false;


        double targetTime =
            latest.time -
            backtrackSeconds;


        if (!history.TryGetClosestToTime(
                targetTime,
                out ThrowMotionSample source))
        {
            return false;
        }


        ThrowState state =
            new ThrowState(
                source.ballPosition,
                source.ballRotation,
                source.handVelocity,
                source.handAngularVelocity
            );


        active = false;


        decision =
            ThrowDecision.Override(
                state
            );

        return true;
    }


    public void EndThrow()
    {
        active = false;
    }
}