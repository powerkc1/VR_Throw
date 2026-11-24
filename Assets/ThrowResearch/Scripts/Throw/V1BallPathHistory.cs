using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The world-space ball CENTER actually being shown while held. With R1 this
/// differs from the XRI root because the finger model adds a moving offset.
/// Kept separate from controller history so R0V1 and R1V1 use identical V1 APIs.
/// </summary>
public sealed class V1BallPathHistory
{
    public struct Point
    {
        public double time;
        public Vector3 position;
        public Point(double t, Vector3 p) { time = t; position = p; }
    }

    private readonly List<Point> points = new List<Point>(128);
    public IReadOnlyList<Point> Points => points;
    public void Clear() => points.Clear();

    public void Add(double time, Vector3 position)
    {
        if (double.IsNaN(time) || double.IsInfinity(time) ||
            !Finite(position) || (points.Count > 0 && time <= points[points.Count - 1].time))
            return;
        points.Add(new Point(time, position));
        // Bounded even during long holds or frame-rate stalls.
        while (points.Count > 2 && (points[0].time < time - 0.85 || points.Count > 160))
            points.RemoveAt(0);
    }

    private static bool Finite(Vector3 v) =>
        !float.IsNaN(v.x) && !float.IsInfinity(v.x) &&
        !float.IsNaN(v.y) && !float.IsInfinity(v.y) &&
        !float.IsNaN(v.z) && !float.IsInfinity(v.z);
}
