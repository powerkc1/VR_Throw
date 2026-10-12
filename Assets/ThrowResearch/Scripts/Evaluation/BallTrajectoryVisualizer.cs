using System;
using System.Collections.Generic;
using UnityEngine;

public class BallTrajectoryVisualizer : MonoBehaviour
{
    public Color baselineColor = Color.cyan;
    public Color proposedColor = new Color(1f, 0.45f, 0.1f);
    public Color referenceColor = Color.green;
    public float lineWidth = 0.012f;
    public float markerRadius = 0.04f;
    public Material lineMaterial;
    private readonly Dictionary<string, List<SegmentView>> views = new();
    private readonly Dictionary<string, BallTrajectoryData> data = new();
    private Material ownedMaterial;
    private double visibleTime = double.PositiveInfinity;
    private readonly Dictionary<string, GameObject> playbackBalls = new();
    private Vector3 playbackBallSize = Vector3.one * 0.15f;
    private Renderer[] simulationRenderers = Array.Empty<Renderer>();
    private bool[] simulationRendererEnabled = Array.Empty<bool>();
    private bool simulationVisible;
    private bool playbackEnabled;
    private Plane impactFloor = new Plane(Vector3.up, Vector3.zero);

    public void ConfigureImpactFloor(Transform floor)
    {
        impactFloor = new Plane(floor.up, floor.position);
    }

    public void SetPlaybackEnabled(bool enabled)
    {
        playbackEnabled = enabled;
        foreach (string key in data.Keys) DrawPlaybackBall(key);
    }

    public static bool IsVisibleFlight(BallFlightSegment segment) =>
        segment.Release.releaseEvent && segment.Impact.HasValue && !segment.EndedByRegrab;

    public void ConfigureSimulationBall(ThrowBall ball)
    {
        simulationRenderers = ball.GetComponentsInChildren<Renderer>(true);
        simulationRendererEnabled = new bool[simulationRenderers.Length];
        for (int i = 0; i < simulationRenderers.Length; i++) simulationRendererEnabled[i] = simulationRenderers[i].enabled;
        var sphere = ball.GetComponentInChildren<SphereCollider>();
        if (sphere != null) playbackBallSize = Vector3.Scale(Vector3.one * sphere.radius * 2, sphere.transform.lossyScale);
        SetSimulationVisible(false);
    }

    public void SetSimulationVisible(bool visible)
    {
        simulationVisible = visible;
        for (int i = 0; i < simulationRenderers.Length; i++)
            if (simulationRenderers[i] != null) simulationRenderers[i].enabled = visible && simulationRendererEnabled[i];
        foreach (string key in data.Keys) DrawPlaybackBall(key);
    }

    private class SegmentView
    {
        public GameObject root, release, impact;
        public LineRenderer line;
    }

    public void SetTrajectory(string key, BallTrajectoryData trajectory)
    {
        data[key] = trajectory;
        if (!views.TryGetValue(key, out var list)) views[key] = list = new List<SegmentView>();
        Color color = key == "Baseline" ? baselineColor : key == "Proposed" ? proposedColor : referenceColor;
        if (!playbackBalls.ContainsKey(key))
        {
            var playbackBall = Marker(gameObject, color, "Playback Ball");
            playbackBall.name = key + " Playback Ball";
            playbackBall.transform.localScale = playbackBallSize;
            playbackBall.SetActive(false);
            playbackBalls[key] = playbackBall;
        }
        while (list.Count < trajectory.Segments.Count)
        {
            var root = new GameObject(key + " Flight " + (list.Count + 1));
            root.transform.SetParent(transform, false);
            var line = root.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.startWidth = line.endWidth = lineWidth;
            if (lineMaterial == null && ownedMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                if (shader == null) throw new InvalidOperationException("Assign a trajectory material.");
                ownedMaterial = new Material(shader);
            }
            line.sharedMaterial = lineMaterial != null ? lineMaterial : ownedMaterial;
            line.startColor = line.endColor = color;
            Color releaseColor = new Color(color.r * 0.4f, color.g * 0.4f, color.b * 0.4f, color.a);
            var impact = Marker(root, color, "Impact");
            impact.transform.localScale = playbackBallSize;
            list.Add(new SegmentView { root = root, line = line, release = Marker(root, releaseColor, "Release"), impact = impact });
        }
        Draw(key);
    }

    private GameObject Marker(GameObject parent, Color color, string label)
    {
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = label;
        marker.transform.SetParent(parent.transform, false);
        marker.transform.localScale = Vector3.one * markerRadius * 2;
        // Disable immediately: markers must never affect the simulation.
        var collider = marker.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        var renderer = marker.GetComponent<Renderer>();
        renderer.material.color = color;
        return marker;
    }

    public void SetVisibleTime(double absoluteCsvTime)
    {
        visibleTime = absoluteCsvTime;
        foreach (string key in data.Keys) Draw(key);
    }

    private void Draw(string key)
    {
        DrawPlaybackBall(key);
        var trajectory = data[key];
        var list = views[key];
        for (int i = 0; i < list.Count; i++)
        {
            var view = list[i];
            if (i >= trajectory.Segments.Count) { view.root.SetActive(false); continue; }
            var segment = trajectory.Segments[i];
            bool visible = IsVisibleFlight(segment) && segment.Release.time <= visibleTime;
            view.root.SetActive(visible);
            if (!visible) continue;
            int count = 0;
            while (count < segment.Samples.Count && segment.Samples[count].time <= visibleTime) count++;
            bool movingTip = count > 0 && count < segment.Samples.Count
                && TryGetPlaybackPose(trajectory, visibleTime, out _);
            view.line.positionCount = count + (movingTip ? 1 : 0);
            for (int j = 0; j < count; j++) view.line.SetPosition(j, segment.Samples[j].position);
            if (movingTip && TryGetPlaybackPose(trajectory, visibleTime, out Pose tip)) view.line.SetPosition(count, tip.position);
            view.release.transform.position = segment.Release.position;
            bool impact = segment.Impact.HasValue && segment.Impact.Value.time <= visibleTime;
            view.impact.SetActive(impact);
            // Contact offsets can put telemetry slightly above the floor. Project only the
            // display center onto the copied floor so exactly half the sphere is exposed.
            if (impact) view.impact.transform.position = impactFloor.ClosestPointOnPlane(segment.Impact.Value.impactPosition);
        }
    }

    private void DrawPlaybackBall(string key)
    {
        GameObject display = playbackBalls[key];
        int index = SampleIndex(data[key], visibleTime);
        if (!playbackEnabled || double.IsInfinity(visibleTime) || (key == "Proposed" && simulationVisible)
            || (index >= 0 && data[key].Samples[index].impactEvent)
            || !TryGetPlaybackPose(data[key], visibleTime, out Pose pose))
        {
            display.SetActive(false);
            return;
        }
        display.SetActive(true);
        display.transform.SetPositionAndRotation(pose.position, pose.rotation);
    }

    // Display interpolation only. These poses never enter Motion History or physics.
    public static bool TryGetPlaybackPose(BallTrajectoryData trajectory, double time, out Pose pose)
    {
        pose = default;
        int index = SampleIndex(trajectory, time);
        if (index < 0) return false;
        var current = trajectory.Samples[index];
        BallFlightSegment flight = null;
        foreach (var segment in trajectory.Segments)
        {
            if (time < segment.Release.time) continue;
            double end = segment.Samples[segment.Samples.Count - 1].time;
            if (segment.EndedByRegrab)
            {
                if (!current.isHeld && current.time <= end) flight = segment;
            }
            else if (time <= end || (current.impactEvent && time >= end)) flight = segment;
        }
        if (!current.isHeld && flight == null) return false;
        pose = new Pose(current.position, current.rotation);
        if (index + 1 < trajectory.Samples.Count)
        {
            var next = trajectory.Samples[index + 1];
            // Never interpolate across release, regrab or impact transitions.
            if (next.time > current.time && next.isHeld == current.isHeld && !next.releaseEvent && !next.impactEvent && !current.impactEvent)
            {
                float t = Mathf.Clamp01((float)((time - current.time) / (next.time - current.time)));
                pose = new Pose(Vector3.Lerp(current.position, next.position, t), Quaternion.Slerp(current.rotation, next.rotation, t));
            }
        }
        return true;
    }

    private static int SampleIndex(BallTrajectoryData trajectory, double time)
    {
        int low = 0, high = trajectory.Samples.Count - 1, index = -1;
        while (low <= high)
        {
            int middle = low + (high - low) / 2;
            if (trajectory.Samples[middle].time <= time) { index = middle; low = middle + 1; }
            else high = middle - 1;
        }
        return index;
    }

    private void OnDestroy()
    {
        foreach (var list in views.Values)
            foreach (var view in list)
                foreach (var marker in new[] { view.release, view.impact })
                    if (marker != null) Destroy(marker.GetComponent<Renderer>().sharedMaterial);
        if (ownedMaterial != null) Destroy(ownedMaterial);
        foreach (var playbackBall in playbackBalls.Values)
            if (playbackBall != null) Destroy(playbackBall.GetComponent<Renderer>().sharedMaterial);
        for (int i = 0; i < simulationRenderers.Length; i++)
            if (simulationRenderers[i] != null) simulationRenderers[i].enabled = simulationRendererEnabled[i];
    }
}
