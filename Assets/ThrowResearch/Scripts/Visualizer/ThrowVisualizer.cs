using System.Collections.Generic;
using UnityEngine;

public class ThrowVisualizer : MonoBehaviour
{
    [Header("Trajectory")]
    [SerializeField]
    private LineRenderer handTrajectoryLine;

    [SerializeField]
    private LineRenderer headTrajectoryLine;

    [Header("Sample Points")]
    [SerializeField]
    private ParticleSystem handSampleParticles;

    [SerializeField]
    private ParticleSystem headSampleParticles;

    [Header("Line Mesh")]
    [Tooltip("Pair Line / Forward Arrow용 Unlit Material")]
    [SerializeField]
    private Material auxiliaryLineMaterial;

    [Header("Scale")]
    [SerializeField]
    private float positionScale = 1f;

    [Header("Hand")]
    [SerializeField]
    private float handLineWidth = 0.008f;

    [SerializeField]
    private float handPointSize = 0.025f;

    [SerializeField]
    private Color handLineColor = Color.white;

    [Tooltip("Grip = 0")]
    [SerializeField]
    private Color releasedColor = Color.blue;

    [Tooltip("Grip = 1")]
    [SerializeField]
    private Color pressedColor = Color.red;

    [Header("Head")]
    [SerializeField]
    private float headLineWidth = 0.005f;

    [SerializeField]
    private Color headLineColor = Color.green;

    [SerializeField]
    private float headPointSize = 0.035f;

    [SerializeField]
    private Color headPointColor = Color.green;

    [Tooltip("머리 점을 몇 샘플마다 표시할지")]
    [Min(1)]
    [SerializeField]
    private int headPointInterval = 5;

    [Header("Head-Hand Pair Lines")]
    [Tooltip("머리와 손을 몇 샘플마다 연결할지")]
    [Min(1)]
    [SerializeField]
    private int pairLineInterval = 5;

    [SerializeField]
    private Color pairLineColor = Color.yellow;

    [Header("HMD Forward Arrows")]
    [Tooltip("화살표를 몇 샘플마다 표시할지")]
    [Min(1)]
    [SerializeField]
    private int headArrowInterval = 10;

    [SerializeField]
    private float arrowLength = 0.18f;

    [SerializeField]
    private float arrowHeadLength = 0.045f;

    [SerializeField]
    private float arrowHeadWidth = 0.035f;

    private GameObject pairLineObject;
    private Mesh pairLineMesh;

    private GameObject arrowObject;
    private Mesh arrowMesh;


    public void Draw(ThrowData data)
    {
        Clear();

        if (data == null || data.Samples.Count == 0)
        {
            Debug.LogWarning("[Visualizer] 표시할 데이터가 없습니다.");
            return;
        }

        int count = data.Samples.Count;

        Vector3[] handPositions = new Vector3[count];
        Vector3[] headPositions = new Vector3[count];

        ParticleSystem.Particle[] handParticles =
            new ParticleSystem.Particle[count];

        List<ParticleSystem.Particle> headParticles =
            new List<ParticleSystem.Particle>();

        for (int i = 0; i < count; i++)
        {
            ThrowSample sample = data.Samples[i];

            Vector3 handPos =
                sample.worldPosition * positionScale;

            Vector3 headPos =
                sample.headWorldPosition * positionScale;

            handPositions[i] = handPos;
            headPositions[i] = headPos;


            // --------------------
            // Hand Points
            // --------------------

            float grip = Mathf.Clamp01(sample.grip);

            Color gripColor =
                Color.Lerp(
                    releasedColor,
                    pressedColor,
                    grip
                );

            handParticles[i] = CreateParticle(
                handPos,
                handPointSize,
                gripColor
            );


            // --------------------
            // Sparse Head Points
            // --------------------

            if (i % headPointInterval == 0)
            {
                headParticles.Add(
                    CreateParticle(
                        headPos,
                        headPointSize,
                        headPointColor
                    )
                );
            }
        }

        DrawTrajectory(
            handTrajectoryLine,
            handPositions,
            handLineWidth,
            handLineColor
        );

        DrawTrajectory(
            headTrajectoryLine,
            headPositions,
            headLineWidth,
            headLineColor
        );

        DrawParticles(
            handSampleParticles,
            handParticles
        );

        DrawParticles(
            headSampleParticles,
            headParticles.ToArray()
        );

        DrawPairLines(data);

        DrawHeadForwardArrows(data);

        Debug.Log(
            $"[Visualizer] {count} samples visualized."
        );
    }


    // =========================================================
    // Trajectories
    // =========================================================

    private void DrawTrajectory(
        LineRenderer line,
        Vector3[] positions,
        float width,
        Color color)
    {
        if (line == null)
            return;

        line.useWorldSpace = true;

        line.positionCount =
            positions.Length;

        line.SetPositions(positions);

        line.startWidth = width;
        line.endWidth = width;

        line.startColor = color;
        line.endColor = color;
    }


    // =========================================================
    // Particles
    // =========================================================

    private ParticleSystem.Particle CreateParticle(
        Vector3 position,
        float size,
        Color color)
    {
        ParticleSystem.Particle particle =
            new ParticleSystem.Particle();

        particle.position = position;

        particle.startSize = size;
        particle.startColor = color;

        particle.startLifetime = 999999f;
        particle.remainingLifetime = 999999f;

        return particle;
    }


    private void DrawParticles(
        ParticleSystem particleSystem,
        ParticleSystem.Particle[] particles)
    {
        if (particleSystem == null)
            return;

        particleSystem.Stop(
            true,
            ParticleSystemStopBehavior.StopEmittingAndClear
        );

        ParticleSystem.MainModule main =
            particleSystem.main;

        main.simulationSpace =
            ParticleSystemSimulationSpace.World;

        if (main.maxParticles < particles.Length)
            main.maxParticles = particles.Length;

        particleSystem.SetParticles(
            particles,
            particles.Length
        );
    }


    // =========================================================
    // Head-Hand Pair Lines
    // =========================================================

    private void DrawPairLines(ThrowData data)
    {
        EnsurePairLineMesh();

        List<Vector3> vertices =
            new List<Vector3>();

        for (
            int i = 0;
            i < data.Samples.Count;
            i += pairLineInterval)
        {
            ThrowSample sample =
                data.Samples[i];

            Vector3 head =
                sample.headWorldPosition * positionScale;

            Vector3 hand =
                sample.worldPosition * positionScale;

            // MeshTopology.Lines:
            // vertex 0 -> vertex 1 이 한 선
            vertices.Add(head);
            vertices.Add(hand);
        }

        ApplyLineMesh(
            pairLineMesh,
            vertices
        );
    }


    // =========================================================
    // HMD Forward Arrows
    // =========================================================

    private void DrawHeadForwardArrows(
        ThrowData data)
    {
        EnsureArrowMesh();

        List<Vector3> vertices =
            new List<Vector3>();

        for (
            int i = 0;
            i < data.Samples.Count;
            i += headArrowInterval)
        {
            ThrowSample sample =
                data.Samples[i];

            Vector3 origin =
                sample.headWorldPosition * positionScale;

            Quaternion rotation =
                sample.headWorldRotation;

            Vector3 forward =
                rotation * Vector3.forward;

            Vector3 right =
                rotation * Vector3.right;

            Vector3 tip =
                origin +
                forward * arrowLength;

            Vector3 arrowBase =
                tip -
                forward * arrowHeadLength;

            Vector3 leftPoint =
                arrowBase -
                right * arrowHeadWidth;

            Vector3 rightPoint =
                arrowBase +
                right * arrowHeadWidth;


            // shaft
            AddLine(
                vertices,
                origin,
                tip
            );

            // arrow head left
            AddLine(
                vertices,
                tip,
                leftPoint
            );

            // arrow head right
            AddLine(
                vertices,
                tip,
                rightPoint
            );
        }

        ApplyLineMesh(
            arrowMesh,
            vertices
        );
    }


    // =========================================================
    // Line Mesh Helpers
    // =========================================================

    private void AddLine(
        List<Vector3> vertices,
        Vector3 a,
        Vector3 b)
    {
        vertices.Add(a);
        vertices.Add(b);
    }


    private void ApplyLineMesh(
        Mesh mesh,
        List<Vector3> vertices)
    {
        mesh.Clear();

        mesh.SetVertices(vertices);

        int[] indices =
            new int[vertices.Count];

        for (int i = 0; i < indices.Length; i++)
            indices[i] = i;

        mesh.SetIndices(
            indices,
            MeshTopology.Lines,
            0
        );

        mesh.RecalculateBounds();
    }


    private void EnsurePairLineMesh()
    {
        if (pairLineObject != null)
            return;

        pairLineObject =
            CreateLineMeshObject(
                "Head-Hand Pair Lines",
                out pairLineMesh
            );

        MeshRenderer renderer =
            pairLineObject.GetComponent<MeshRenderer>();

        if (renderer != null && auxiliaryLineMaterial != null)
        {
            renderer.material = new Material(auxiliaryLineMaterial);
            renderer.material.color = pairLineColor;
        }
    }


    private void EnsureArrowMesh()
    {
        if (arrowObject != null)
            return;

        arrowObject =
            CreateLineMeshObject(
                "HMD Forward Arrows",
                out arrowMesh
            );
    }


    private GameObject CreateLineMeshObject(
        string objectName,
        out Mesh mesh)
    {
        GameObject obj =
            new GameObject(objectName);

        obj.transform.SetParent(
            transform,
            false
        );

        MeshFilter filter =
            obj.AddComponent<MeshFilter>();

        MeshRenderer renderer =
            obj.AddComponent<MeshRenderer>();

        mesh = new Mesh
        {
            name = objectName + " Mesh"
        };

        filter.sharedMesh = mesh;

        if (auxiliaryLineMaterial != null)
        {
            renderer.sharedMaterial =
                auxiliaryLineMaterial;
        }

        return obj;
    }


    // =========================================================
    // Clear
    // =========================================================

    public void Clear()
    {
        if (handTrajectoryLine != null)
            handTrajectoryLine.positionCount = 0;

        if (headTrajectoryLine != null)
            headTrajectoryLine.positionCount = 0;


        if (handSampleParticles != null)
        {
            handSampleParticles.Stop(
                true,
                ParticleSystemStopBehavior
                    .StopEmittingAndClear
            );
        }

        if (headSampleParticles != null)
        {
            headSampleParticles.Stop(
                true,
                ParticleSystemStopBehavior
                    .StopEmittingAndClear
            );
        }

        if (pairLineMesh != null)
            pairLineMesh.Clear();

        if (arrowMesh != null)
            arrowMesh.Clear();
    }
}