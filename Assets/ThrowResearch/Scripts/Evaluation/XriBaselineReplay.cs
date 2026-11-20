using UnityEngine;

// CSV reconstruction of the TestMode XRI detach estimator. XRI's internal
// target poses and update clocks are approximated by recorded controller poses.
public sealed class XriBaselineReplay : IThrowAlgorithm, IThrowHistoryRequirement
{
    private const float ReleaseGrip = 0.2f;
    private const double SmoothingSeconds = 0.25;
    private const double MinimumSampleSeconds = 0.001;
    private const int MaxFrames = 20;
    private const float LinearScale = 2f;
    private readonly double[] times = new double[MaxFrames];
    private readonly Vector3[] linear = new Vector3[MaxFrames];
    private readonly Vector3[] angular = new Vector3[MaxFrames];
    private ThrowMotionSample previous;
    private int next, count;
    private bool active;

    public float RequiredHistorySeconds => (float)SmoothingSeconds;

    public void BeginThrow()
    {
        active = true;
        next = count = 0;
    }

    public void EndThrow() => active = false;

    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!active || history == null || !history.HasSamples) return false;
        var sample = history.Latest;
        double dt = count == 0 ? 0 : sample.time - previous.time;
        if (count == 0 || dt >= MinimumSampleSeconds)
        {
            times[next] = sample.time;
            linear[next] = Vector3.zero;
            angular[next] = Vector3.zero;
            if (count > 0)
            {
                linear[next] = (sample.ballPosition - previous.ballPosition) / (float)dt;
                Vector3 euler = (sample.ballRotation * Quaternion.Inverse(previous.ballRotation)).eulerAngles;
                angular[next] = new Vector3(Mathf.DeltaAngle(0, euler.x), Mathf.DeltaAngle(0, euler.y),
                    Mathf.DeltaAngle(0, euler.z)) * (Mathf.Deg2Rad / (float)dt);
            }
            previous = sample;
            next = (next + 1) % MaxFrames;
            count = Mathf.Min(count + 1, MaxFrames);
        }

        if (sample.grip > ReleaseGrip) return false;
        Vector3 v = Vector3.zero, w = Vector3.zero;
        int used = 0;
        for (int i = 0; i < count; i++)
        {
            int index = (next + MaxFrames - 1 - i) % MaxFrames;
            v += linear[index];
            w += angular[index];
            used++;
            // XRI evaluates the oldest candidate before checking the window.
            // TestMode's smoothing curve has a constant weight of 1.
            if (sample.time - times[index] > SmoothingSeconds) break;
        }

        active = false;
        decision = ThrowDecision.Override(new ThrowState(sample.ballPosition, sample.ballRotation,
            v * (LinearScale / used), w / used));
        return true;
    }
}
