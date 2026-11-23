using System;
using System.Collections.Generic;
using UnityEngine;

public class BallTrajectoryVisualizer : MonoBehaviour
{
    public Color baselineColor = new Color(0.32f, 0.84f, 0.54f);
    public Color proposedColor = new Color(1f, 0.45f, 0.1f);
    public Color referenceColor = new Color(0.72f, 0.46f, 0.95f);
    public float lineWidth = 0.012f;
    public float markerRadius = 0.04f;
    public Material lineMaterial;
    private readonly Dictionary<string, List<SegmentView>> views = new();
    private readonly Dictionary<string, BallTrajectoryData> data = new();
    private Material ownedMaterial;
    private Material incompleteMaterial;
    private Texture2D incompletePattern;
    private Mesh impactMesh;
    private double visibleTime = double.PositiveInfinity;
    private bool releaseAligned;
    private double releaseElapsed;
    private readonly Dictionary<string, GameObject> playbackBalls = new();
    private Vector3 playbackBallSize = Vector3.one * 0.15f;
    private Renderer[] simulationRenderers = Array.Empty<Renderer>();
    private bool[] simulationRendererEnabled = Array.Empty<bool>();
    private bool simulationVisible;
    private bool playbackEnabled;
    private Plane impactFloor = new Plane(Vector3.up, Vector3.zero);
    private bool useTaskTargetMarkers;
    private MaterialPropertyBlock appearance;
    private readonly float[] legendOpacity = { 1, 1, 1 };
    private readonly float[] fadeStart = { 1, 1, 1 };
    private float fadeElapsed = 0.30f;
    public string LegendFocus { get; private set; }
    private static int CategoryIndex(string key) => key=="Baseline" || key.StartsWith("Baseline#",StringComparison.Ordinal)
        ? 0 : IsProposedKey(key) ? 1 : 2;
    public float OpacityForKey(string key) => legendOpacity[CategoryIndex(key)];
    public void SetLegendFocus(string category)
    {
        if(category!="Baseline" && category!="Proposed" && category!="Reference") category=null;
        if(category==LegendFocus) return;
        LegendFocus=category;
        Array.Copy(legendOpacity,fadeStart,3);
        fadeElapsed=0;
    }
    public void AdvanceLegendFade(float deltaSeconds)
    {
        if(fadeElapsed>=0.30f) return;
        fadeElapsed=Mathf.Min(0.30f,fadeElapsed+Mathf.Max(0,deltaSeconds));
        float t=Mathf.SmoothStep(0,1,fadeElapsed/0.30f);
        for(int i=0;i<3;i++)
        {
            string category=i==0?"Baseline":i==1?"Proposed":"Reference";
            legendOpacity[i]=Mathf.Lerp(fadeStart[i],LegendFocus==null || LegendFocus==category?1:0.10f,t);
        }
        foreach(string key in data.Keys) ApplyAppearance(key);
    }
    public void ResetLegendFocus()
    {
        LegendFocus=null; fadeElapsed=0.30f;
        for(int i=0;i<3;i++) legendOpacity[i]=fadeStart[i]=1;
        foreach(string key in data.Keys) ApplyAppearance(key);
    }

    private void ApplyAppearance(string key)
    {
        appearance ??= new MaterialPropertyBlock();
        Color color=TrajectoryColor(key); color.a*=OpacityForKey(key);
        void Tint(Renderer renderer,Color tint)
        {
            appearance.Clear(); appearance.SetColor("_BaseColor",tint); appearance.SetColor("_Color",tint);
            renderer.SetPropertyBlock(appearance);
        }
        foreach(var view in views[key])
        {
            view.line.startColor=view.line.endColor=color;
            Tint(view.release.GetComponent<Renderer>(),new Color(color.r*0.4f,color.g*0.4f,color.b*0.4f,color.a));
            if(view.impact!=null) Tint(view.impact.GetComponent<Renderer>(),color);
        }
        if(playbackBalls.TryGetValue(key,out var ballView)) Tint(ballView.GetComponent<Renderer>(),color);
    }

    private void LateUpdate() => AdvanceLegendFade(Time.unscaledDeltaTime);

    private Material DefaultLineMaterial()
    {
        if(ownedMaterial==null)
        {
            var shader=Shader.Find("Universal Render Pipeline/Particles/Unlit")??Shader.Find("Sprites/Default");
            ownedMaterial=new Material(shader);
            EnableTransparency(ownedMaterial);
        }
        return ownedMaterial;
    }

    private static Material MarkerMaterial(Color color,bool lit=false)
    {
        var material=new Material(Shader.Find(lit?"Universal Render Pipeline/Lit":"Universal Render Pipeline/Unlit")??Shader.Find("Sprites/Default"));
        material.color=color;
        EnableTransparency(material);
        return material;
    }
    private static void EnableTransparency(Material material)
    {
        if(material.HasProperty("_Surface"))
        {
            material.SetFloat("_Surface",1); material.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha); material.SetFloat("_ZWrite",0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); material.SetOverrideTag("RenderType","Transparent");
            material.renderQueue=(int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
    private static bool IsProposedKey(string key) => key == "Proposed" || key.StartsWith("Proposed#", StringComparison.Ordinal);
    private Color TrajectoryColor(string key) => key == "Baseline" || key.StartsWith("Baseline#", StringComparison.Ordinal)
        ? baselineColor : IsProposedKey(key) ? proposedColor : referenceColor;

    // Discard batch-only views when a group is replaced or single viewing resumes.
    public void ClearGroupTrajectories()
    {
        var keys = new List<string>(views.Keys);
        foreach (string key in keys)
        {
            if (!key.Contains("#")) continue;
            foreach (var view in views[key])
            {
                foreach (var marker in new[] { view.release, view.impact })
                    if (marker != null) foreach (var material in marker.GetComponent<Renderer>().sharedMaterials) Destroy(material);
                view.root.SetActive(false); Destroy(view.root);
            }
            views.Remove(key); data.Remove(key);
            if (playbackBalls.TryGetValue(key,out var ballView))
            { ballView.SetActive(false); Destroy(ballView.GetComponent<Renderer>().sharedMaterial); Destroy(ballView); playbackBalls.Remove(key); }
        }
    }

    public void ConfigureImpactFloor(Transform floor)
    {
        impactFloor = new Plane(floor.up, floor.position);
    }

    internal void UseTaskTargetMarkers() => useTaskTargetMarkers = true;

    public void SetPlaybackEnabled(bool enabled)
    {
        playbackEnabled = enabled;
        foreach (string key in data.Keys) DrawPlaybackBall(key);
    }

    public static bool IsVisibleFlight(BallFlightSegment segment) =>
        segment.Release.releaseEvent && segment.Impact.HasValue && !segment.EndedByRegrab;

    public static bool IsIncompleteFlight(BallFlightSegment segment) =>
        segment.Release.releaseEvent && !segment.Impact.HasValue && !segment.EndedByRegrab;

    private Material IncompleteMaterial()
    {
        if (incompleteMaterial != null) return incompleteMaterial;
        // A display-only repeating transparent dash. No extra colliders or physics objects.
        incompletePattern = new Texture2D(32, 1, TextureFormat.RGBA32, false);
        incompletePattern.wrapMode = TextureWrapMode.Repeat;
        incompletePattern.filterMode = FilterMode.Point;
        for (int x = 0; x < 32; x++) incompletePattern.SetPixel(x, 0, x < 20 ? Color.white : Color.clear);
        incompletePattern.Apply();
        incompleteMaterial = new Material(Shader.Find("Sprites/Default"));
        incompleteMaterial.mainTexture = incompletePattern;
        incompleteMaterial.mainTextureScale = new Vector2(4, 1);
        return incompleteMaterial;
    }

    public void ClearTrajectories()
    {
        ResetLegendFocus();
        releaseAligned = false;
        playbackEnabled = false;
        foreach (var list in views.Values) foreach (var view in list) view.root.SetActive(false);
        foreach (var display in playbackBalls.Values) display.SetActive(false);
        data.Clear();
    }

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
        Color color = TrajectoryColor(key);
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
            line.sharedMaterial = lineMaterial != null ? lineMaterial : DefaultLineMaterial();
            line.startColor = line.endColor = color;
            Color releaseColor = new Color(color.r * 0.4f, color.g * 0.4f, color.b * 0.4f, color.a);
            list.Add(new SegmentView { root = root, line = line, release = Marker(root, releaseColor, "Release") });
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
        renderer.sharedMaterial = MarkerMaterial(color,true);
        return marker;
    }

    public void SetVisibleTime(double absoluteCsvTime)
    {
        releaseAligned = false;
        visibleTime = absoluteCsvTime;
        foreach (string key in data.Keys) Draw(key);
    }

    // Display clock only. No timestamps/positions in the data model are rewritten.
    public static double DisplayReleaseTime(BallTrajectoryData trajectory)
    {
        foreach (var segment in trajectory.Segments)
            if (IsVisibleFlight(segment) || IsIncompleteFlight(segment)) return segment.Release.time;
        return trajectory.Samples.Count > 0 ? trajectory.Samples[0].time : 0;
    }

    public static double DisplayFlightDuration(BallTrajectoryData trajectory) => trajectory == null || trajectory.Samples.Count == 0
        ? 0 : Math.Max(0, trajectory.Samples[trajectory.Samples.Count - 1].time - DisplayReleaseTime(trajectory));

    public void SetReleaseElapsedTime(double elapsed)
    {
        releaseAligned = true;
        releaseElapsed = elapsed;
        foreach (string key in data.Keys) Draw(key);
    }

    // Reference is a static target, independent of the result playback clock.
    public double DisplayTime(string key) => key == "Reference" ? double.PositiveInfinity
        : releaseAligned ? DisplayReleaseTime(data[key]) + releaseElapsed : visibleTime;

    private void Draw(string key)
    {
        double visibleTime = DisplayTime(key);
        DrawPlaybackBall(key);
        var trajectory = data[key];
        var list = views[key];
        for (int i = 0; i < list.Count; i++)
        {
            var view = list[i];
            if (i >= trajectory.Segments.Count) { view.root.SetActive(false); continue; }
            var segment = trajectory.Segments[i];
            bool incomplete = (IsProposedKey(key) || trajectory.IsSimulatedReference) && IsIncompleteFlight(segment);
            bool visible = (IsVisibleFlight(segment) || incomplete) && segment.Release.time <= visibleTime;
            view.root.SetActive(visible);
            if (!visible) continue;
            view.line.sharedMaterial = incomplete ? IncompleteMaterial() : lineMaterial != null ? lineMaterial : ownedMaterial;
            view.line.textureMode = incomplete ? LineTextureMode.Tile : LineTextureMode.Stretch;
            int count = 0;
            while (count < segment.Samples.Count && segment.Samples[count].time <= visibleTime) count++;
            bool movingTip = count > 0 && count < segment.Samples.Count
                && TryGetPlaybackPose(trajectory, visibleTime, out _);
            view.line.positionCount = count + (movingTip ? 1 : 0);
            for (int j = 0; j < count; j++) view.line.SetPosition(j, segment.Samples[j].position);
            if (movingTip && TryGetPlaybackPose(trajectory, visibleTime, out Pose tip)) view.line.SetPosition(count, tip.position);
            view.release.transform.position = segment.Release.position;
            bool impact = segment.Impact.HasValue && segment.Impact.Value.time <= visibleTime
                && !(useTaskTargetMarkers && key == "Reference");
            // Only a real impact event can create an impact marker. A pooled marker
            // from a previously completed trial stays hidden on an incomplete trial.
            if (impact && view.impact == null)
            {
                Color color = TrajectoryColor(key);
                view.impact = ImpactMarker(view.root, color, color);
            }
            if (view.impact != null) view.impact.SetActive(impact);
            // Anchor to the floor without modifying telemetry. The mesh has a 1mm
            // display-only offset to avoid depth fighting and no collider or thickness.
            if (impact) view.impact.transform.SetPositionAndRotation(impactFloor.ClosestPointOnPlane(segment.Impact.Value.impactPosition),
                Quaternion.FromToRotation(Vector3.up, impactFloor.normal));
        }
        if(LegendFocus!=null || fadeElapsed<0.30f) ApplyAppearance(key);
    }

    private GameObject ImpactMarker(GameObject parent, Color ringColor, Color crossColor)
    {
        if (impactMesh == null)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            const int steps = 64;
            for (int i = 0; i < steps; i++)
            {
                float a = i * Mathf.PI * 2 / steps, b = (i + 1) * Mathf.PI * 2 / steps;
                int v = vertices.Count;
                vertices.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0.001f, Mathf.Sin(a) * 0.5f));
                vertices.Add(new Vector3(Mathf.Cos(a) * 0.44f, 0.001f, Mathf.Sin(a) * 0.44f));
                vertices.Add(new Vector3(Mathf.Cos(b) * 0.5f, 0.001f, Mathf.Sin(b) * 0.5f));
                vertices.Add(new Vector3(Mathf.Cos(b) * 0.44f, 0.001f, Mathf.Sin(b) * 0.44f));
                triangles.AddRange(new[] { v, v + 1, v + 2, v + 2, v + 1, v + 3 });
            }
            void CrossBar(Vector3 a, Vector3 b)
            {
                Vector3 direction = (b - a).normalized;
                Vector3 side = new Vector3(-direction.z, 0, direction.x) * 0.035f;
                int v = vertices.Count;
                vertices.Add(a + side); vertices.Add(b + side); vertices.Add(b - side); vertices.Add(a - side);
                triangles.AddRange(new[] { v, v + 1, v + 2, v, v + 2, v + 3 });
            }
            CrossBar(new Vector3(-0.22f, 0.001f, -0.22f), new Vector3(0.22f, 0.001f, 0.22f));
            CrossBar(new Vector3(-0.22f, 0.001f, 0.22f), new Vector3(0.22f, 0.001f, -0.22f));
            impactMesh = new Mesh { name = "Impact Ring and X (display only)" };
            impactMesh.SetVertices(vertices);
            impactMesh.subMeshCount = 2;
            impactMesh.SetTriangles(triangles.GetRange(0, steps * 6), 0);
            impactMesh.SetTriangles(triangles.GetRange(steps * 6, triangles.Count - steps * 6), 1);
            impactMesh.RecalculateNormals(); impactMesh.RecalculateBounds();
        }
        var marker = new GameObject("Impact", typeof(MeshFilter), typeof(MeshRenderer));
        marker.transform.SetParent(parent.transform, false);
        marker.transform.localScale = new Vector3(playbackBallSize.x, 1, playbackBallSize.z);
        marker.GetComponent<MeshFilter>().sharedMesh = impactMesh;
        var renderer = marker.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = new[] { MarkerMaterial(ringColor), MarkerMaterial(crossColor) };
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return marker;
    }

    private void DrawPlaybackBall(string key)
    {
        double visibleTime = DisplayTime(key);
        GameObject display = playbackBalls[key];
        int index = SampleIndex(data[key], visibleTime);
        if (!playbackEnabled || double.IsInfinity(visibleTime) || (IsProposedKey(key) && simulationVisible)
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
                    if (marker != null)
                        foreach (var material in marker.GetComponent<Renderer>().sharedMaterials) Destroy(material);
        if (ownedMaterial != null) Destroy(ownedMaterial);
        if (incompleteMaterial != null) Destroy(incompleteMaterial);
        if (incompletePattern != null) Destroy(incompletePattern);
        if (impactMesh != null) Destroy(impactMesh);
        foreach (var playbackBall in playbackBalls.Values)
            if (playbackBall != null) Destroy(playbackBall.GetComponent<Renderer>().sharedMaterial);
        for (int i = 0; i < simulationRenderers.Length; i++)
            if (simulationRenderers[i] != null) simulationRenderers[i].enabled = simulationRendererEnabled[i];
    }
}
