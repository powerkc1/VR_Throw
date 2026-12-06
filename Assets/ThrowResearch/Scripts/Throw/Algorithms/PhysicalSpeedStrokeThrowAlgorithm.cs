using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Uses the Stroke release pose, direction and spin. The selected Physical
/// component supplies only its fitted ball-centre speed, in m/s.
/// </summary>
[RequireComponent(typeof(PhysicalThrowAlgorithm))]
public sealed class PhysicalSpeedStrokeThrowAlgorithm : StrokeReleaseThrowAlgorithm
{
    [SerializeField]
    [Tooltip("Select the configured Physical or PhysicPoR component. Empty uses Physical on this GameObject. With PhysicPoR, match its grip release threshold to Stroke's.")]
    private MonoBehaviour speedSource;

    public MonoBehaviour SpeedSource
    {
        get => speedSource == null ? GetComponent<PhysicalThrowAlgorithm>() : speedSource;
        set
        {
            if (value != null && !(value is PhysicalThrowAlgorithm) && !(value is PhysicPoR))
                throw new ArgumentException("Expected a PhysicalThrowAlgorithm or PhysicPoR component.", nameof(value));
            speedSource = value;
        }
    }

    protected override bool TryEstimateSpeed(IReadOnlyList<ThrowMotionSample> samples, Vector3 effort,
        Vector3 terminal, float strokeAlignment, float coverage, out float speed)
    {
        var source = SpeedSource;
        if (source is PhysicPoR por)
            return por.TryGetReleaseSpeed(samples, out speed);

        if (source is PhysicalThrowAlgorithm physical &&
            physical.TryComputeLaunch(samples, samples.Count - 1, out var launch))
        {
            speed = launch.velocity.magnitude;
            return float.IsFinite(speed);
        }
        speed = 0f;
        return false;
    }
}
