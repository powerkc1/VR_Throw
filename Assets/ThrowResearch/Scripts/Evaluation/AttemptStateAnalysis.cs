using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Descriptive observations of recorded Baseline outcomes, never algorithm inputs.
public sealed class AttemptStateObservation
{
    public int AttemptIndex, SegmentIndex;
    public string Label;
    public BallFlightSegment Flight;
    public ThrowData Controller;
    public Vector3? Target;
    private ThrowSample[] fullHistory;
    public ThrowSample[] FullHistory
    {
        get
        {
            if(fullHistory!=null) return fullHistory;
            int end=Controller.Samples.FindLastIndex(s=>s.time<=Release.time), start=-1;
            for(int i=0;i<=end;i++)
                if(Controller.Samples[i].xriSelect && (i==0 || !Controller.Samples[i-1].xriSelect)) start=i;
            fullHistory=start<0?Array.Empty<ThrowSample>():Controller.Samples.Skip(start).Take(end-start+1).ToArray();
            return fullHistory;
        }
    }
    public Vector3 Forward;
    public Vector3 Right => Vector3.Cross(Vector3.up, Forward);
    public BallTrajectorySample Release => Flight.Release;
    public float Speed => Release.velocity.magnitude;
    public float Elevation => Mathf.Atan2(Release.velocity.y, new Vector2(Release.velocity.x, Release.velocity.z).magnitude) * Mathf.Rad2Deg;
    public float Heading => HeadingOf(Release.velocity);
    public float HeadingOf(Vector3 velocity) => Mathf.Atan2(Vector3.Dot(velocity, Right), Vector3.Dot(velocity, Forward)) * Mathf.Rad2Deg;
    public Vector3? Error => Target.HasValue && Flight.Impact.HasValue ? Flight.Impact.Value.impactPosition - Target.Value : null;
    public float? ImpactError => Error.HasValue ? new Vector2(Error.Value.x, Error.Value.z).magnitude : null;
    public float? LateralError => Error.HasValue ? Vector3.Dot(Error.Value, Right) : null;
    public float? ForwardError => Error.HasValue ? Vector3.Dot(Error.Value, Forward) : null;
    public IEnumerable<ThrowSample> History(double seconds) => Controller.Samples.Where(s => s.time >= Release.time - seconds && s.time <= Release.time);
}

public static class AttemptStateAnalysis
{
    public static List<AttemptStateObservation> Extract(int attemptIndex, string label, ThrowData controller,
        BallTrajectoryData baseline, BallTrajectoryData reference, bool referenceMatches)
    {
        var result = new List<AttemptStateObservation>();
        if (controller == null || baseline == null) return result;
        var targets = reference?.Segments.Where(s => s.Impact.HasValue && !s.EndedByRegrab).ToArray();
        var target = referenceMatches && targets?.Length == 1 ? targets[0] : null;
        Vector3 forward = target == null ? Vector3.forward : target.Impact.Value.impactPosition - target.Release.position;
        forward.y = 0;
        if (forward.sqrMagnitude < 1e-8f) forward = Vector3.forward;
        forward.Normalize();
        for (int i = 0; i < baseline.Segments.Count; i++)
            result.Add(new AttemptStateObservation { AttemptIndex = attemptIndex, SegmentIndex = i,
                Label = label + " / " + (i + 1), Controller = controller, Flight = baseline.Segments[i],
                Target = target?.Impact?.impactPosition, Forward = forward });
        return result;
    }
}
