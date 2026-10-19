using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;


[Serializable]
public struct ThrowMotionSample
{
    public double time;


    // Controller
    public Vector3 handPosition;
    public Quaternion handRotation;

    public Vector3 handVelocity;
    public Vector3 handAngularVelocity;


    // 실제 잡혀 있는 Ball 위치
    public Vector3 ballPosition;
    public Quaternion ballRotation;


    // HMD
    public Vector3 headPosition;
    public Quaternion headRotation;


    // Raw input
    public float grip;
    public float trigger;
}


public class ThrowMotionHistory : MonoBehaviour
{
    [Header("References")]

    [SerializeField]
    private Transform handTransform;

    [SerializeField]
    private Transform headTransform;

    [SerializeField]
    private ThrowInputSource inputSource;


    [Header("History")]

    [SerializeField]
    private float historySeconds = 0.35f;


    private float sessionHistorySeconds;
    private double pinnedFromTime = double.NaN;

    private readonly List<ThrowMotionSample> samples =
        new List<ThrowMotionSample>();


    private ThrowBall currentBall;

    private InputDevice rightHandDevice;


    private Vector3 previousPosition;
    private Quaternion previousRotation;

    private double previousTime;

    private bool hasPrevious;


    public IReadOnlyList<ThrowMotionSample> Samples =>
        samples;


    public int Count =>
        samples.Count;


    public bool HasSamples =>
        samples.Count > 0;


    public ThrowMotionSample Latest =>
        samples[samples.Count - 1];


    public void Begin(ThrowBall ball)
    {
        samples.Clear();
        sessionHistorySeconds = Mathf.Max(0.05f, historySeconds);
        pinnedFromTime = double.NaN;
        replayActive = false;

        currentBall = ball;

        rightHandDevice =
            InputDevices.GetDeviceAtXRNode(
                XRNode.RightHand
            );

        hasPrevious = false;

        Capture();
    }


    private bool replayActive;

    public void BeginReplay()
    {
        samples.Clear();
        sessionHistorySeconds = Mathf.Max(0.05f, historySeconds);
        pinnedFromTime = double.NaN;
        currentBall = null;
        hasPrevious = false;
        replayActive = true;
    }

    public void AppendReplaySample(ThrowMotionSample sample)
    {
        if (!replayActive)
            throw new InvalidOperationException("BeginReplay must be called first.");
        if (double.IsNaN(sample.time) || double.IsInfinity(sample.time) ||
            (HasSamples && sample.time <= Latest.time))
            throw new ArgumentException("Replay timestamps must be finite and strictly increasing.");
        AppendSample(sample);
    }

    public void EnsureMinimumHistorySeconds(float minimumSeconds)
    {
        if (float.IsNaN(minimumSeconds) || float.IsInfinity(minimumSeconds)) return;
        sessionHistorySeconds = Mathf.Max(sessionHistorySeconds,
            Mathf.Max(historySeconds, minimumSeconds));
    }

    // Once either button has crossed release threshold, preserve the currently
    // available samples until the attempt finishes (including post-release frames).
    public void PinCurrentHistory()
    {
        if (samples.Count > 0 && double.IsNaN(pinnedFromTime))
            pinnedFromTime = samples[0].time;
    }

    public void UnpinCurrentHistory()
    {
        pinnedFromTime = double.NaN;
    }

    private void AppendSample(ThrowMotionSample sample)
    {
        samples.Add(sample);
        double cutoff = sample.time - Mathf.Max(historySeconds, sessionHistorySeconds);
        if (!double.IsNaN(pinnedFromTime))
            cutoff = Math.Min(cutoff, pinnedFromTime);
        while (samples.Count > 0 && samples[0].time < cutoff)
            samples.RemoveAt(0);
    }
    public void Capture()
    {
        if (currentBall == null ||
            handTransform == null ||
            inputSource == null)
        {
            return;
        }


        double now =
            Time.timeAsDouble;


        Vector3 velocity =
            Vector3.zero;

        Vector3 angularVelocity =
            Vector3.zero;


        // -----------------------------
        // XR Runtime Velocity
        // -----------------------------

        if (!rightHandDevice.isValid)
        {
            rightHandDevice =
                InputDevices.GetDeviceAtXRNode(
                    XRNode.RightHand
                );
        }


        bool gotVelocity =
            rightHandDevice.isValid &&
            rightHandDevice.TryGetFeatureValue(
                CommonUsages.deviceVelocity,
                out velocity
            );

        bool gotAngularVelocity =
            rightHandDevice.isValid &&
            rightHandDevice.TryGetFeatureValue(
                CommonUsages.deviceAngularVelocity,
                out angularVelocity
            );


        // -----------------------------
        // Fallback: Pose Delta
        // -----------------------------

        if (hasPrevious)
        {
            float dt =
                (float)(now - previousTime);

            if (dt > 0.000001f)
            {
                if (!gotVelocity)
                {
                    velocity =
                        (handTransform.position -
                         previousPosition) / dt;
                }


                if (!gotAngularVelocity)
                {
                    Quaternion delta =
                        handTransform.rotation *
                        Quaternion.Inverse(
                            previousRotation
                        );

                    delta.ToAngleAxis(
                        out float angleDegrees,
                        out Vector3 axis
                    );

                    if (angleDegrees > 180f)
                        angleDegrees -= 360f;

                    if (axis.sqrMagnitude > 0.000001f)
                    {
                        angularVelocity =
                            axis.normalized *
                            angleDegrees *
                            Mathf.Deg2Rad /
                            dt;
                    }
                }
            }
        }


        ThrowMotionSample sample =
            new ThrowMotionSample
            {
                time = now,

                handPosition =
                    handTransform.position,

                handRotation =
                    handTransform.rotation,

                handVelocity =
                    velocity,

                handAngularVelocity =
                    angularVelocity,

                ballPosition =
                    currentBall.transform.position,

                ballRotation =
                    currentBall.transform.rotation,

                headPosition =
                    headTransform != null
                        ? headTransform.position
                        : Vector3.zero,

                headRotation =
                    headTransform != null
                        ? headTransform.rotation
                        : Quaternion.identity,

                grip =
                    inputSource.GripValue,

                trigger =
                    inputSource.TriggerValue
            };


        AppendSample(sample);


        previousPosition =
            handTransform.position;

        previousRotation =
            handTransform.rotation;

        previousTime =
            now;

        hasPrevious =
            true;
    }


    public void End()
    {
        replayActive = false;
        currentBall = null;
        hasPrevious = false;
        pinnedFromTime = double.NaN;
        sessionHistorySeconds = Mathf.Max(0.05f, historySeconds);
    }


    public bool TryGetClosestToTime(
        double targetTime,
        out ThrowMotionSample result)
    {
        result = default;

        if (samples.Count == 0)
            return false;


        int bestIndex = 0;

        double bestError =
            Math.Abs(
                samples[0].time -
                targetTime
            );


        for (int i = 1;
             i < samples.Count;
             i++)
        {
            double error =
                Math.Abs(
                    samples[i].time -
                    targetTime
                );

            if (error < bestError)
            {
                bestError = error;
                bestIndex = i;
            }
        }


        result =
            samples[bestIndex];

        return true;
    }
}