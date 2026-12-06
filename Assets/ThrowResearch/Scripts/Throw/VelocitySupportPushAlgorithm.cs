using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

// A and B only modify native XRI linear velocity. Position, spin and release rule are unchanged.
[DefaultExecutionOrder(100)]
public sealed class VelocitySupportPushAlgorithm : MonoBehaviour, IThrowAlgorithm, IThrowConditionInfo
{
    public enum Condition { A0B0, A1B0, A0B1, A1B1 }
    [SerializeField] private Condition condition;
    [SerializeField] private ThrowBall ball;
    [SerializeField] private XriBaselineThrowAlgorithm baseline;
    [SerializeField] private Transform handTransform;
    [Header("A: Gaussian Support")]
    [SerializeField, Min(0.05f)] private float aWindow = 0.25f;
    [SerializeField, Min(0)] private float aCenter = 2.9f;
    [SerializeField, Min(0.001f)] private float aSigma = 0.8f;
    [SerializeField, Range(0, 45)] private float aMaxDegrees = 10f;
    [SerializeField, Range(0, 89)] private float aPitchLimit = 85f;
    [SerializeField, Range(0, 1)] private float aMinCoverage = 0.9f;
    [Header("B: Follow-through Push")]
    [SerializeField, Min(0)] private float bGain = 2f;
    [SerializeField, Min(0)] private float bMinSpeed = 0.5f;
    [SerializeField, Min(1)] private int bLowSamples = 3;
    [SerializeField, Min(0.01f)] private float bMaxDuration = 0.5f;
    [SerializeField, Min(0)] private float bMaxAddedSpeed = 1.5f;
    [Header("Tracking safeguards")]
    [SerializeField, Min(0.001f)] private float maxSampleGap = 0.035f;
    [SerializeField, Min(0.1f)] private float maxControllerSpeed = 20f;
    [SerializeField, Min(0.00001f)] private float minBallSpeed = 0.001f;

    private struct Sample { public double time; public Vector3 p; public bool valid; }
    private readonly List<Sample> samples = new List<Sample>();
    private readonly StringBuilder pushCsv = new StringBuilder();
    private Sample previous;
    private bool holding, awaitingNative, pushing;
    private int lowCount;
    private InputDevice device;
    private Report report = new Report();
    public Condition CurrentCondition => condition;
    public string ConditionName => condition.ToString();
    public bool FollowThroughEnabled => ((int)condition & 2) != 0;
    public bool PostCorrectionConfiguredForCondition => FollowThroughEnabled;
    public string LastVelocityInfo => $"A={report.appliedAngle:F2} deg B={report.addedSpeed:F3} m/s";
    private bool UsesA => ((int)condition & 1) != 0;
    private static double Now => Time.realtimeSinceStartupAsDouble;
    private static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

    [Serializable] public sealed class Report
    {
        public string condition, aStatus = "not_released", bStopReason = "not_released";
        public bool nativeCaptured, aApplied, bStarted;
        public double releaseRealtime = -1, nativeRealtime = -1, bStopRealtime = -1;
        public float aWindow, aCenter, aSigma, aMaxDegrees, aPitchLimit, aMinCoverage;
        public float bGain, bMinSpeed, bMaxDuration, bMaxAddedSpeed, maxSampleGap, maxControllerSpeed, minBallSpeed;
        public int bLowSamples, bAppliedSamples;
        public float aCoverage, averageSpeed, requestedAngle, appliedAngle, addedSpeed, bDuration;
        public Vector3 baselineVelocity, initialVelocity;
    }

    private void OnEnable()
    {
        if (ball == null) return;
        ball.NativeDetachCompleted += OnNativeDetach;
        ball.ManagedThrowInvalidated += OnInvalidated;
        ball.ManagedBallCollision += OnCollision;
        ball.GrabInteractable.selectExited.AddListener(OnSelectExit);
    }
    private void OnDisable()
    {
        Stop("disabled"); holding = false;
        if (ball == null) return;
        ball.NativeDetachCompleted -= OnNativeDetach;
        ball.ManagedThrowInvalidated -= OnInvalidated;
        ball.ManagedBallCollision -= OnCollision;
        ball.GrabInteractable.selectExited.RemoveListener(OnSelectExit);
    }
    private void OnApplicationFocus(bool focused) { if (!focused) { Stop("focus_lost"); samples.Clear(); } }
    private void OnApplicationPause(bool paused) { if (paused) { Stop("paused"); samples.Clear(); } }
    private void OnInvalidated() { Stop("reset_or_regrab"); holding = false; }
    private void OnCollision() { Stop("collision"); }
    public void SetCondition(Condition value)
    {
        if (!Enum.IsDefined(typeof(Condition), value)) throw new ArgumentOutOfRangeException(nameof(value));
        if (holding || awaitingNative || pushing || ball.IsHeld) throw new InvalidOperationException("Change condition before grab.");
        condition = value;
    }
    private Sample Capture()
    {
        var p = handTransform.position;
        if (!device.isValid) device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
        bool valid = device.isValid && device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && tracked &&
            device.TryGetFeatureValue(CommonUsages.trackingState, out InputTrackingState state) &&
            (state & InputTrackingState.Position) != 0 && Finite(p);
        return new Sample { time = Now, p = p, valid = valid };
    }
    private Report CreateParameterSnapshot(Condition value) => new Report { condition = value.ToString(), aWindow = aWindow, aCenter = aCenter, aSigma = aSigma,
        aMaxDegrees = aMaxDegrees, aPitchLimit = aPitchLimit, aMinCoverage = aMinCoverage,
        bGain = bGain, bMinSpeed = bMinSpeed, bLowSamples = bLowSamples, bMaxDuration = bMaxDuration,
        bMaxAddedSpeed = bMaxAddedSpeed, maxSampleGap = maxSampleGap, maxControllerSpeed = maxControllerSpeed, minBallSpeed = minBallSpeed };

    // Snapshot the configured block condition without changing the live component.
    public string SnapshotScenarioSettings(Condition value) => JsonUtility.ToJson(CreateParameterSnapshot(value));

    public void BeginThrow()
    {
        Stop("new_grab");
        report = CreateParameterSnapshot(condition);
        pushCsv.Clear();
        pushCsv.AppendLine("realtime,release_relative_seconds,dt,controller_speed,valid,below_threshold_count,added_speed,cumulative_added_speed,ball_speed_before,ball_speed_after,status");
        samples.Clear(); holding = true; lowCount = 0;
        baseline.BeginThrow();
        samples.Add(Capture());
    }
    private void Append(Sample s)
    {
        if (samples.Count == 0 || s.time > samples[samples.Count - 1].time + 0.000001) samples.Add(s);
        double cutoff = s.time - report.aWindow;
        while (samples.Count > 2 && samples[1].time < cutoff) samples.RemoveAt(0);
    }
    private bool TrySpeed(Sample a, Sample b, out float speed, out double dt)
    {
        dt = b.time - a.time; speed = 0;
        if (!a.valid || !b.valid || dt <= 0.000001 || dt > report.maxSampleGap) return false;
        speed = Vector3.Distance(a.p, b.p) / (float)dt;
        return Finite(speed) && speed <= report.maxControllerSpeed;
    }
    public bool TryDecide(ThrowMotionHistory history, out ThrowDecision decision)
    {
        decision = default;
        if (!holding) return false;
        if (!baseline.TryDecide(history, out decision)) return false;
        holding = false;
        awaitingNative = true; // actual XRI SelectExit follows synchronously
        return true;
    }
    private void OnSelectExit(SelectExitEventArgs args)
    {
        if (!awaitingNative) { holding = false; return; }
        previous = Capture(); report.releaseRealtime = previous.time;
        Append(previous);
        double duration = 0, distance = 0, cutoff = previous.time - report.aWindow;
        for (int i = 1; i < samples.Count; i++)
        {
            var a = samples[i-1]; var b = samples[i];
            double overlap = Math.Max(0, b.time - Math.Max(a.time, cutoff));
            if (overlap > 0 && TrySpeed(a, b, out float speed, out _)) { duration += overlap; distance += speed * overlap; }
        }
        report.aCoverage = Mathf.Clamp01((float)(duration / report.aWindow));
        report.averageSpeed = duration > 0 ? (float)(distance / duration) : 0;
        report.requestedAngle = Gaussian(report.averageSpeed, report.aCenter, report.aSigma, report.aMaxDegrees);
        report.aStatus = !UsesA ? "off" : report.aCoverage < report.aMinCoverage || !previous.valid ? "insufficient_tracking" : "ready";
        samples.Clear();
    }
    public void EndThrow() { holding = false; baseline.EndThrow(); } // controller calls this immediately after normal release
    public static float Gaussian(float speed, float center, float sigma, float maxDegrees)
    {
        float x = (speed - center) / Mathf.Max(0.001f, sigma);
        return maxDegrees * Mathf.Exp(-0.5f * x * x);
    }
    public static Vector3 Lift(Vector3 v, float degrees, float pitchLimit, out float applied)
    {
        applied = 0;
        Vector3 horizontal = Vector3.ProjectOnPlane(v, Vector3.up);
        if (!Finite(v) || horizontal.sqrMagnitude < 0.000001f) return v;
        float pitch = Mathf.Atan2(v.y, horizontal.magnitude) * Mathf.Rad2Deg;
        applied = Mathf.Max(0, Mathf.Min(degrees, pitchLimit - pitch));
        if (applied <= 0) return v;
        float angle = (pitch + applied) * Mathf.Deg2Rad;
        return v.magnitude * (Mathf.Cos(angle) * horizontal.normalized + Mathf.Sin(angle) * Vector3.up);
    }
    private void OnNativeDetach()
    {
        if (!awaitingNative) return;
        awaitingNative = false;
        if (report.releaseRealtime < 0 || ball.IsHeld || ball.Rigidbody.isKinematic) { if (report.aStatus == "ready") report.aStatus = "native_not_applied"; Stop("native_unavailable"); return; }
        var rb = ball.Rigidbody;
        Vector3 v = rb.linearVelocity;
        report.nativeCaptured = true; report.nativeRealtime = Now; report.baselineVelocity = v;
        if (report.aStatus == "ready")
        {
            Vector3 corrected = Lift(v, report.requestedAngle, report.aPitchLimit, out report.appliedAngle);
            if (report.appliedAngle > 0) { rb.linearVelocity = corrected; report.aApplied = true; }
            report.aStatus = report.aApplied ? "applied" : "pitch_or_velocity_limit";
        }
        report.initialVelocity = rb.linearVelocity;
        if (!FollowThroughEnabled) { report.bStopReason = "off"; return; }
        if (!previous.valid || !Finite(v) || Vector3.ProjectOnPlane(v, Vector3.up).magnitude < report.minBallSpeed)
        { Stop("invalid_release"); return; }
        if (report.bGain <= 0 || report.bMaxAddedSpeed <= 0) { Stop("zero_gain_or_cap"); return; }
        pushing = true; report.bStarted = true; report.bStopReason = "active";
    }
    private void LateUpdate()
    {
        if (holding) { Append(Capture()); return; }
        if (!pushing) return;
        if (ball.IsHeld || ball.Rigidbody.isKinematic || ball.IsWaitingLocked) { Stop("ball_unavailable"); return; }
        var s = Capture();
        if (s.time - report.releaseRealtime > report.bMaxDuration) { Stop("timeout"); return; }
        if (s.time <= previous.time + 0.000001) return;
        if (!TrySpeed(previous, s, out float speed, out double dt))
        { Log(s, dt, speed, false, 0, 0, 0, "invalid_sample"); Stop("invalid_tracking_or_gap"); return; }
        previous = s;
        var rb = ball.Rigidbody; Vector3 v = rb.linearVelocity; float before = v.magnitude;
        if (!Finite(v) || before < report.minBallSpeed) { Stop("ball_speed_invalid"); return; }
        if (speed < report.bMinSpeed)
        {
            lowCount++; Log(s, dt, speed, true, 0, before, before, "below_threshold");
            if (lowCount >= report.bLowSamples) Stop("low_speed");
            return;
        }
        lowCount = 0;
        float added = AddedSpeed(speed, (float)dt, report.bGain, report.bMinSpeed, report.bMaxAddedSpeed - report.addedSpeed);
        if (added > 0)
        {
            rb.linearVelocity = v + v.normalized * added;
            report.addedSpeed += added; report.bAppliedSamples++;
        }
        Log(s, dt, speed, true, added, before, rb.linearVelocity.magnitude, "applied");
        if (report.addedSpeed >= report.bMaxAddedSpeed - 0.000001f) Stop("speed_cap");
    }
    public static float AddedSpeed(float speed, float dt, float gain, float threshold, float remaining)
    {
        if (!Finite(speed) || !Finite(dt) || !Finite(gain) || !Finite(remaining) || speed < threshold || dt <= 0) return 0;
        return Mathf.Max(0, Mathf.Min(remaining, gain * speed * dt));
    }
    private void Log(Sample s, double dt, float speed, bool valid, float added, float before, float after, string status)
    {
        pushCsv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R},{4},{5},{6:R},{7:R},{8:R},{9:R},{10}",
            s.time, s.time - report.releaseRealtime, dt, speed, valid ? 1 : 0, lowCount, added, report.addedSpeed, before, after, status));
    }
    private void Stop(string reason)
    {
        if (awaitingNative && report.aStatus == "ready") report.aStatus = "native_not_applied";
        if (pushing || awaitingNative || (FollowThroughEnabled && report.releaseRealtime >= 0 && report.bStopReason == "not_released"))
        {
            report.bStopReason = FollowThroughEnabled ? reason : "off";
            report.bStopRealtime = Now;
            report.bDuration = report.bStarted ? (float)Math.Max(0, report.bStopRealtime - report.releaseRealtime) : 0;
        }
        awaitingNative = false; pushing = false;
    }
    public void SaveDiagnostics(string folder, string outcome)
    {
        Stop(outcome == "impact" ? "collision" : outcome);
        holding = false;
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "ab_metadata.json"), JsonUtility.ToJson(report, true));
        ThrowCsvStorage.WriteNew(Path.Combine(folder, "ab_push.csv"), pushCsv.ToString());
    }
}
