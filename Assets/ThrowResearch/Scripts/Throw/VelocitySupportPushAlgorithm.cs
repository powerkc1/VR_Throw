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
    [Header("Sigmoid A/B (takes priority over previous modes)")]
    [SerializeField] private bool useSigmoid;
    [SerializeField, Range(0,45)] private float sigmoidAMaxDegrees = 10f;
    [SerializeField, Min(0.001f)] private float sigmoidACenter = 10.5f;
    [SerializeField, Min(0.001f)] private float sigmoidAWidth = 2f;
    [SerializeField, Min(0)] private float sigmoidBMaxSpeed = 17f;
    [SerializeField, Min(0.001f)] private float sigmoidBCenter = 0.30f;
    [SerializeField, Min(0.001f)] private float sigmoidBWidth = 0.12f;
    [SerializeField, Min(0.001f)] private float sigmoidBTau = 0.12f;
    [SerializeField, Min(0.001f)] private float sigmoidBMaxAcceleration = 100f;
    [Header("Motion pattern prototype (legacy when disabled)")]
    [SerializeField] private bool useMotionPattern;
    [SerializeField] private bool allowDownwardSupport = true;
    [SerializeField, Min(0.01f)] private float peakDirectionWindow = 0.05f;
    [SerializeField] private float directionIntercept = 4.4f;
    [SerializeField] private float directionSlope = 0.732f;
    [SerializeField, Range(0,45)] private float motionMaxDegrees = 15f;
    [SerializeField, Min(0)] private float realSpeedRatio = 1.23f;
    [SerializeField, Min(0.01f)] private float pushCompletionLength = 0.65f;
    [SerializeField, Min(0)] private float motionSafetyCap = 12.5f;
    [Header("A: Gaussian Support (legacy)")]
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
        public bool useMotionPattern, allowDownwardSupport, peakValid, directionValid;
        public float peakDirectionWindow, directionIntercept, directionSlope, motionMaxDegrees, realSpeedRatio, pushCompletionLength, motionSafetyCap;
        public float peakSpeed, peakDirection, directionCoverage, predictedPitch, predictedSpeed, effectiveBGain, effectiveBCap;
        public double peakEndRelativeSeconds;
        public string algorithmVariant;
        public bool useSigmoid;
        public float sigmoidAMaxDegrees, sigmoidACenter, sigmoidAWidth;
        public float sigmoidBMaxSpeed, sigmoidBCenter, sigmoidBWidth, sigmoidBTau, sigmoidBMaxAcceleration;
        public float bWeightedPath, bCurveRequestedSpeed, bAccelerationLimitedSpeed;
        public int bAccelerationLimitedSamples;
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
        bMaxAddedSpeed = bMaxAddedSpeed, maxSampleGap = maxSampleGap, maxControllerSpeed = maxControllerSpeed, minBallSpeed = minBallSpeed,
        useMotionPattern = useMotionPattern, allowDownwardSupport = allowDownwardSupport, peakDirectionWindow = peakDirectionWindow,
        directionIntercept = directionIntercept, directionSlope = directionSlope, motionMaxDegrees = motionMaxDegrees,
        realSpeedRatio = realSpeedRatio, pushCompletionLength = pushCompletionLength, motionSafetyCap = motionSafetyCap,
        useSigmoid = useSigmoid,
        algorithmVariant = useSigmoid ? "sigmoid_ab_v1" : useMotionPattern ? "motion_pattern" : "gaussian_linear",
        sigmoidAMaxDegrees = sigmoidAMaxDegrees, sigmoidACenter = sigmoidACenter, sigmoidAWidth = sigmoidAWidth,
        sigmoidBMaxSpeed = sigmoidBMaxSpeed, sigmoidBCenter = sigmoidBCenter, sigmoidBWidth = sigmoidBWidth,
        sigmoidBTau = sigmoidBTau, sigmoidBMaxAcceleration = sigmoidBMaxAcceleration,
        effectiveBGain = useSigmoid ? 0f : bGain, effectiveBCap = useSigmoid ? sigmoidBMaxSpeed : bMaxAddedSpeed };

    // Snapshot the configured block condition without changing the live component.
    public string SnapshotScenarioSettings(Condition value) => JsonUtility.ToJson(CreateParameterSnapshot(value));

    public void BeginThrow()
    {
        Stop("new_grab");
        report = CreateParameterSnapshot(condition);
        pushCsv.Clear();
        pushCsv.AppendLine("realtime,release_relative_seconds,dt,controller_speed,valid,below_threshold_count,added_speed,cumulative_added_speed,ball_speed_before,ball_speed_after,status,weighted_path_m,curve_requested_cumulative_mps,acceleration_limited_cumulative_mps");
        samples.Clear(); holding = true; lowCount = 0;
        baseline.BeginThrow();
        samples.Add(Capture());
    }
    private void Append(Sample s)
    {
        if (samples.Count == 0 || s.time > samples[samples.Count - 1].time + 0.000001) samples.Add(s);
        double cutoff = s.time - report.aWindow - (!report.useSigmoid && report.useMotionPattern ? report.peakDirectionWindow : 0);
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
        if (report.useSigmoid)
        {
            ReadPeak();
            report.requestedAngle = UsesA && report.peakValid
                ? SigmoidSupport(report.peakSpeed, report.sigmoidAMaxDegrees, report.sigmoidACenter, report.sigmoidAWidth) : 0;
            report.aStatus = !UsesA ? "off" : report.peakValid ? "ready" : "insufficient_tracking";
        }
        else if (report.useMotionPattern) ReadMotionFeatures();
        samples.Clear();
    }
    private void ReadPeak()
    {
        double release = report.releaseRealtime, cutoff = release - report.aWindow, peakEnd = release;
        float peak = 0;
        for (int i = 1; i < samples.Count; i++)
        {
            var a = samples[i-1]; var b = samples[i];
            if (Math.Min(b.time,release) <= Math.Max(a.time,cutoff)) continue;
            if (TrySpeed(a,b,out float speed,out _) && speed > peak) { peak=speed; peakEnd=Math.Min(b.time,release); }
        }
        report.peakSpeed = peak;
        report.peakEndRelativeSeconds = peakEnd - release;
        report.peakValid = previous.valid && report.aCoverage >= report.aMinCoverage && peak > 0;
    }
    private void ReadMotionFeatures()
    {
        ReadPeak();
        double peakEnd = report.releaseRealtime + report.peakEndRelativeSeconds;
        Vector3 displacement = Vector3.zero; double duration = 0;
        for (int i=1; i<samples.Count; i++)
        {
            var a=samples[i-1]; var b=samples[i];
            double overlap=Math.Min(b.time,peakEnd)-Math.Max(a.time,peakEnd-report.peakDirectionWindow);
            if (overlap>0 && TrySpeed(a,b,out _,out double dt)) { displacement+=(b.p-a.p)*(float)(overlap/dt); duration+=overlap; }
        }
        report.directionCoverage = Mathf.Clamp01((float)(duration/Math.Max(0.001,report.peakDirectionWindow)));
        report.directionValid = report.peakValid && report.directionCoverage>=0.8f && displacement.sqrMagnitude>0.000001f;
        report.peakDirection = Mathf.Atan2(displacement.y,Vector3.ProjectOnPlane(displacement,Vector3.up).magnitude)*Mathf.Rad2Deg;
        report.predictedPitch=report.directionIntercept+report.directionSlope*report.peakDirection;
        report.predictedSpeed=report.realSpeedRatio*report.peakSpeed;
        report.requestedAngle=0;
        report.effectiveBGain=0; report.effectiveBCap=0;
        report.aStatus=!UsesA ? "off" : report.directionValid ? "ready" : "insufficient_tracking";
    }
    // Shifted tanh: zero at rest, steepest at center, approaches 1 smoothly.
    public static float Sigmoid01(float input, float center, float width)
    {
        if (!Finite(input) || !Finite(center) || !Finite(width) || input <= 0 || center < 0 || width <= 0) return 0;
        double zero = Math.Tanh(-(double)center / width);
        return Mathf.Clamp01((float)((Math.Tanh(((double)input - center) / width) - zero) / (1.0 - zero)));
    }
    public static float SigmoidSupport(float peak, float maxDegrees, float center, float width)
        => Finite(maxDegrees) ? Mathf.Max(0, maxDegrees) * Sigmoid01(peak, center, width) : 0;

    // Integrate the exponential weight exactly over the sample interval,
    // assuming the measured segment speed is constant over that interval.
    public static float WeightedPathIncrement(float speed, double start, double end, float tau)
    {
        if (!Finite(speed) || !Finite(tau) || speed <= 0 || tau <= 0 || end <= start || start < 0) return 0;
        return (float)(speed * tau * (Math.Exp(-start / tau) - Math.Exp(-end / tau)));
    }
    public static float SigmoidPushTarget(float path, float maxSpeed, float center, float width)
        => Finite(maxSpeed) ? Mathf.Max(0, maxSpeed) * Sigmoid01(path, center, width) : 0;
    public static float LimitedSigmoidIncrement(float previousTarget, float nextTarget, float dt, float maxAcceleration, float remaining)
    {
        if (!Finite(previousTarget) || !Finite(nextTarget) || !Finite(dt) || !Finite(maxAcceleration) || !Finite(remaining) || dt <= 0) return 0;
        return Mathf.Max(0, Mathf.Min(Mathf.Max(0, nextTarget - previousTarget), Mathf.Min(maxAcceleration * dt, remaining)));
    }
    public static Vector3 CorrectPitch(Vector3 v,float desired,float maxDegrees,float pitchLimit,bool allowDown,out float applied)
    {
        applied=0;
        Vector3 horizontal=Vector3.ProjectOnPlane(v,Vector3.up);
        if (!Finite(v) || !Finite(desired) || horizontal.sqrMagnitude<0.000001f) return v;
        float pitch=Mathf.Atan2(v.y,horizontal.magnitude)*Mathf.Rad2Deg;
        float delta=Mathf.Clamp(desired-pitch,allowDown ? -maxDegrees : 0,maxDegrees);
        float final=Mathf.Clamp(pitch+delta,-pitchLimit,pitchLimit);
        // Do not introduce a larger correction to force an already-outside pitch into range.
        if (Mathf.Abs(final-pitch)>maxDegrees || (!allowDown && final<pitch)) return v;
        applied=final-pitch;
        if (Mathf.Abs(applied)<0.000001f) return v;
        float angle=final*Mathf.Deg2Rad;
        return v.magnitude*(Mathf.Cos(angle)*horizontal.normalized+Mathf.Sin(angle)*Vector3.up);
    }
    public static float MotionBudget(float peak,float native,float ratio,float safetyCap)
    {
        return Mathf.Clamp(ratio*peak-native,0,safetyCap);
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
            Vector3 corrected;
            if (!report.useSigmoid && report.useMotionPattern)
            {
                report.requestedAngle=report.predictedPitch-Mathf.Atan2(v.y,Vector3.ProjectOnPlane(v,Vector3.up).magnitude)*Mathf.Rad2Deg;
                corrected=CorrectPitch(v,report.predictedPitch,report.motionMaxDegrees,report.aPitchLimit,report.allowDownwardSupport,out report.appliedAngle);
            }
            else corrected = Lift(v, report.requestedAngle, report.aPitchLimit, out report.appliedAngle);
            if (!report.useSigmoid && report.useMotionPattern ? Mathf.Abs(report.appliedAngle) > 0.000001f : report.appliedAngle > 0) { rb.linearVelocity = corrected; report.aApplied = true; }
            report.aStatus = report.aApplied ? "applied" : "pitch_or_velocity_limit";
        }
        report.initialVelocity = rb.linearVelocity;
        if (!FollowThroughEnabled) { report.bStopReason = "off"; return; }
        if (!previous.valid || !Finite(v) || Vector3.ProjectOnPlane(v, Vector3.up).magnitude < report.minBallSpeed)
        { Stop("invalid_release"); return; }
        if (!report.useSigmoid && report.useMotionPattern)
        {
            if (!report.peakValid) { Stop("insufficient_pre_tracking"); return; }
            report.effectiveBCap=MotionBudget(report.peakSpeed,v.magnitude,report.realSpeedRatio,report.motionSafetyCap);
            report.effectiveBGain=report.effectiveBCap/Mathf.Max(0.01f,report.pushCompletionLength);
        }
        if (report.useSigmoid)
        {
            // No pre-release motion feature or pre-release budget is used by B.
            if (!Finite(report.sigmoidBMaxSpeed) || !Finite(report.sigmoidBCenter) || !Finite(report.sigmoidBWidth) ||
                !Finite(report.sigmoidBTau) || !Finite(report.sigmoidBMaxAcceleration) || report.sigmoidBMaxSpeed <= 0 ||
                report.sigmoidBCenter < 0 || report.sigmoidBWidth <= 0 || report.sigmoidBTau <= 0 || report.sigmoidBMaxAcceleration <= 0)
            { Stop("invalid_sigmoid_parameters"); return; }
        }
        else if (report.effectiveBGain <= 0 || report.effectiveBCap <= 0) { Stop("zero_gain_or_cap"); return; }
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
        float added;
        if (report.useSigmoid)
        {
            double end = s.time - report.releaseRealtime;
            double start = Math.Max(0, end - dt);
            float oldTarget = report.bCurveRequestedSpeed;
            report.bWeightedPath += WeightedPathIncrement(speed, start, end, report.sigmoidBTau);
            report.bCurveRequestedSpeed = SigmoidPushTarget(report.bWeightedPath, report.sigmoidBMaxSpeed,
                report.sigmoidBCenter, report.sigmoidBWidth);
            float requested = Mathf.Max(0, report.bCurveRequestedSpeed - oldTarget);
            added = LimitedSigmoidIncrement(oldTarget, report.bCurveRequestedSpeed, (float)(end - start),
                report.sigmoidBMaxAcceleration, report.effectiveBCap - report.addedSpeed);
            // Never catch up a clipped impulse later: avoid an unrelated delayed push.
            float clipped = Mathf.Max(0, requested - added);
            report.bAccelerationLimitedSpeed += clipped;
            if (clipped > 0.000001f) report.bAccelerationLimitedSamples++;
        }
        else added = AddedSpeed(speed, (float)dt, report.effectiveBGain, report.bMinSpeed, report.effectiveBCap - report.addedSpeed);
        if (added > 0)
        {
            rb.linearVelocity = v + v.normalized * added;
            report.addedSpeed += added; report.bAppliedSamples++;
        }
        Log(s, dt, speed, true, added, before, rb.linearVelocity.magnitude, !report.useSigmoid || added > 0 ? "applied" : "no_increment");
        if (report.addedSpeed >= report.effectiveBCap - 0.000001f) Stop("speed_cap");
    }
    public static float AddedSpeed(float speed, float dt, float gain, float threshold, float remaining)
    {
        if (!Finite(speed) || !Finite(dt) || !Finite(gain) || !Finite(remaining) || speed < threshold || dt <= 0) return 0;
        return Mathf.Max(0, Mathf.Min(remaining, gain * speed * dt));
    }
    private void Log(Sample s, double dt, float speed, bool valid, float added, float before, float after, string status)
    {
        pushCsv.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0:R},{1:R},{2:R},{3:R},{4},{5},{6:R},{7:R},{8:R},{9:R},{10},{11:R},{12:R},{13:R}",
            s.time, s.time - report.releaseRealtime, dt, speed, valid ? 1 : 0, lowCount, added, report.addedSpeed, before, after, status, report.bWeightedPath, report.bCurveRequestedSpeed, report.bAccelerationLimitedSpeed));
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
