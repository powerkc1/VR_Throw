using System;
using UnityEngine;

// Whole grab-to-release measurement; independent of the algorithm's short motion-history window.
[Serializable]
public class ThrowCalibrationSample
{
    public Vector3 peakControllerPosition, releaseControllerPosition, referenceStartPosition;
    public double peakTime, releaseTime;
    public bool released;
    [NonSerialized] private bool hasSample;

    public void Observe(Vector3 position, double time)
    {
        if (released) return;
        if (!Finite(position) || double.IsNaN(time) || double.IsInfinity(time))
            throw new ArgumentException("Calibration controller pose/time must be finite.");
        if (!hasSample || position.y > peakControllerPosition.y)
        {
            peakControllerPosition = position;
            peakTime = time;
        }
        hasSample = true;
    }

    public void Release(Vector3 position, double time)
    {
        Observe(position, time);
        releaseControllerPosition = position;
        releaseTime = time;
        referenceStartPosition = (peakControllerPosition + releaseControllerPosition) * 0.5f;
        released = true;
    }

    private static bool Finite(Vector3 value) => float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);
}
