using System.Collections.Generic;
using UnityEngine;

public enum InputVisualizationMode
{
    Grip,
    Trigger,
    MaxGripTrigger,
    XriSelect
}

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

    [Header("Input Color Map")]

    [Tooltip("Grip = 0, Trigger = 0")]
    [SerializeField]
    private Color bothReleasedColor = Color.white;

    [Tooltip("Grip = 1, Trigger = 0")]
    [SerializeField]
    private Color gripOnlyColor = Color.blue;

    [Tooltip("Grip = 0, Trigger = 1")]
    [SerializeField]
    private Color triggerOnlyColor = Color.yellow;

    [Tooltip("Grip = 1, Trigger = 1")]
    [SerializeField]
    private Color bothPressedColor = Color.red;

    [Header("Head")]
    [SerializeField]
    private float headLineWidth = 0.005f;

    [SerializeField]
    private Color headLineColor = Color.green;

    [SerializeField]
    private float headPointSize = 0.035f;

    [SerializeField]
    private Color headPointColor = Color.green;

    [Header("Selected Pose")]
    [SerializeField]
    private Color selectedHeadColor = Color.yellow;

    [SerializeField]
    private float selectedHeadPointSize = 0.06f;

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
    
    [SerializeField]
    private bool drawPairLine = false;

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

    [Header("Input Visualization")]
    [SerializeField]
    private InputVisualizationMode inputVisualizationMode =
        InputVisualizationMode.Grip;

    // IK 시각화 ------------------------------
    [Header("Simple Arm IK")]
    [SerializeField]
    private bool drawArmIK = true;

    [Tooltip("몇 샘플마다 팔 자세를 표시할지")]
    [Min(1)]
    [SerializeField]
    private int armIKInterval = 5;

    [SerializeField]
    private Color armIKColor = Color.cyan;

    [SerializeField]
    private Material armIKMaterial;

    [Header("Pose Scrubber")]
    [Range(0f, 1f)]
    [SerializeField]
    private float poseTime = 0f;

    [Header("Pose Playback")]
    [SerializeField]
    private bool autoPlay = false;

    [SerializeField]
    private float playbackSpeed = 1f;

    [SerializeField]
    private bool loopPlayback = true;

    [SerializeField]
    private bool showSinglePose = true;

    private ThrowData currentData;
    private float lastPoseTime = -1f;


    // ==========================
    // Body approximation
    // ==========================

    [Header("Body Approximation")]

    [Tooltip("HMD 중심에서 목이 얼마나 뒤에 있다고 볼지")]
    [SerializeField]
    private float neckBackOffset = 0.08f;

    [Tooltip("HMD 중심에서 목까지 아래로 내려가는 거리")]
    [SerializeField]
    private float neckDrop = 0.18f;

    [Tooltip("목 중심에서 한쪽 어깨까지 거리")]
    [SerializeField]
    private float shoulderHalfWidth = 0.18f;

    [Tooltip("목보다 어깨를 얼마나 아래에 둘지")]
    [SerializeField]
    private float shoulderDrop = 0.03f;


    // ==========================
    // Arm length
    // ==========================

    [Header("Arm Length")]

    [SerializeField]
    private bool autoRigArmLength = true;

    [Tooltip("자동 추정 팔 길이에 약간 여유를 줌")]
    [SerializeField]
    private float autoRigScale = 1.02f;

    [Range(0.4f, 0.6f)]
    [SerializeField]
    private float upperArmRatio = 0.52f;

    [Tooltip("Auto Rig OFF일 때 사용")]
    [SerializeField]
    private float upperArmLength = 0.32f;

    [Tooltip("Auto Rig OFF일 때 사용")]
    [SerializeField]
    private float forearmLength = 0.30f;


    // ==========================
    // Elbow Hint
    // ==========================

    [Header("Elbow Hint")]

    [Tooltip("오른쪽 바깥 방향")]
    [SerializeField]
    private float elbowOutWeight = 1.0f;

    [Tooltip("아래 방향")]
    [SerializeField]
    private float elbowDownWeight = 0.35f;

    [Tooltip("몸 뒤 방향")]
    [SerializeField]
    private float elbowBackWeight = 0.15f;


    private GameObject armIKObject;
    private Mesh armIKMesh;

    // =========================================================
    public void Draw(ThrowData data)
    {
        Clear();
        currentData = data;

        if (data == null || data.Samples.Count == 0)
        {
            Debug.LogWarning("[Visualizer] 표시할 데이터가 없습니다.");
            return;
        }

        if (autoRigArmLength)
        {
            AutoRigArm(data);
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

            Color inputColor =
                GetGripTriggerColor(
                    sample.grip,
                    sample.trigger
                );

            handParticles[i] = CreateParticle(
                handPos,
                handPointSize,
                inputColor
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
        if(drawPairLine)
            DrawPairLines(data);

        //DrawHeadForwardArrows(data);

        if (drawArmIK)
        {
            if (showSinglePose)
                DrawSingleArmPose(data, poseTime);
            else
                DrawSimpleArmIK(data);
        }

        Debug.Log(
            $"[Visualizer] {count} samples visualized."
        );
    }

    private float GetInputVisualizationValue(
    ThrowSample sample)
    {
        switch (inputVisualizationMode)
        {
            case InputVisualizationMode.Grip:
                return Mathf.Clamp01(sample.grip);

            case InputVisualizationMode.Trigger:
                return Mathf.Clamp01(sample.trigger);

            case InputVisualizationMode.MaxGripTrigger:
                return Mathf.Max(
                    Mathf.Clamp01(sample.grip),
                    Mathf.Clamp01(sample.trigger)
                );

            case InputVisualizationMode.XriSelect:
                return sample.xriSelect ? 1f : 0f;

            default:
                return 0f;
        }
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

    private void DrawSingleHeadForwardArrow(
    ThrowSample sample)
    {
        EnsureArrowMesh();

        List<Vector3> vertices =
            new List<Vector3>();

        Vector3 origin =
            sample.headWorldPosition * positionScale;

        Quaternion rotation =
            sample.headWorldRotation;

        Vector3 forward =
            rotation * Vector3.forward;

        Vector3 right =
            rotation * Vector3.right;

        Vector3 tip =
            origin + forward * arrowLength;

        Vector3 arrowBase =
            tip - forward * arrowHeadLength;

        Vector3 leftPoint =
            arrowBase - right * arrowHeadWidth;

        Vector3 rightPoint =
            arrowBase + right * arrowHeadWidth;

        // 화살표 몸통
        AddLine(
            vertices,
            origin,
            tip
        );

        // 화살촉
        AddLine(
            vertices,
            tip,
            leftPoint
        );

        AddLine(
            vertices,
            tip,
            rightPoint
        );

        ApplyLineMesh(
            arrowMesh,
            vertices
        );
    }

    private void DrawHeadPointsWithSelection(
    ThrowData data,
    int selectedIndex)
    {
        if (headSampleParticles == null)
            return;

        List<ParticleSystem.Particle> particles =
            new List<ParticleSystem.Particle>();

        // 기존 듬성듬성한 Head Points
        for (
            int i = 0;
            i < data.Samples.Count;
            i += headPointInterval)
        {
            Vector3 position =
                data.Samples[i].headWorldPosition
                * positionScale;

            particles.Add(
                CreateParticle(
                    position,
                    headPointSize,
                    headPointColor
                )
            );
        }

        // 선택된 Head Point를 마지막에 추가
        ThrowSample selected =
            data.Samples[selectedIndex];

        particles.Add(
            CreateParticle(
                selected.headWorldPosition
                    * positionScale,
                selectedHeadPointSize,
                selectedHeadColor
            )
        );

        DrawParticles(
            headSampleParticles,
            particles.ToArray()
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

    private Color GetGripTriggerColor(
    float grip,
    float trigger)
    {
        grip = Mathf.Clamp01(grip);
        trigger = Mathf.Clamp01(trigger);

        // Trigger = 0인 아래쪽 gradient
        Color triggerOff =
            Color.Lerp(
                bothReleasedColor,
                gripOnlyColor,
                grip
            );

        // Trigger = 1인 위쪽 gradient
        Color triggerOn =
            Color.Lerp(
                triggerOnlyColor,
                bothPressedColor,
                grip
            );

        // Trigger 값에 따라 두 gradient 사이를 보간
        return Color.Lerp(
            triggerOff,
            triggerOn,
            trigger
        );
    }

    // =========================================================
    // Arm IK
    // =========================================================
    private void AutoRigArm(ThrowData data)
    {
        float maxDistance = 0f;

        for (int i = 0; i < data.Samples.Count; i++)
        {
            ThrowSample sample = data.Samples[i];

            Vector3 rightShoulder =
                GetRightShoulderPosition(sample);

            float distance =
                Vector3.Distance(
                    rightShoulder,
                    sample.worldPosition * positionScale
                );

            if (distance > maxDistance)
                maxDistance = distance;
        }

        if (maxDistance <= 0.001f)
            return;

        float totalArmLength =
            maxDistance * autoRigScale;

        upperArmLength =
            totalArmLength * upperArmRatio;

        forearmLength =
            totalArmLength - upperArmLength;

        Debug.Log(
            $"[Auto Rig] Total Arm: {totalArmLength:F3} m | " +
            $"Upper: {upperArmLength:F3} m | " +
            $"Forearm: {forearmLength:F3} m"
        );
    }

    private Vector3 GetNeckPosition(
    ThrowSample sample)
    {
        Vector3 head =
            sample.headWorldPosition * positionScale;

        Quaternion rot =
            sample.headWorldRotation;

        Vector3 offset =
            Vector3.back * neckBackOffset +
            Vector3.down * neckDrop;

        return head + rot * offset;
    }

    private Vector3 GetRightShoulderPosition(
    ThrowSample sample)
    {
        Vector3 neck =
            GetNeckPosition(sample);

        Quaternion rot =
            sample.headWorldRotation;

        Vector3 offset =
            Vector3.right * shoulderHalfWidth +
            Vector3.down * shoulderDrop;

        return neck + rot * offset;
    }

    private Vector3 GetLeftShoulderPosition(
    ThrowSample sample)
    {
        Vector3 neck =
            GetNeckPosition(sample);

        Quaternion rot =
            sample.headWorldRotation;

        Vector3 offset =
            Vector3.left * shoulderHalfWidth +
            Vector3.down * shoulderDrop;

        return neck + rot * offset;
    }

    private Vector3 SolveElbow(
    Vector3 shoulder,
    Vector3 hand,
    Quaternion headRotation)
    {
        float upper = upperArmLength;
        float lower = forearmLength;

        Vector3 shoulderToHand =
            hand - shoulder;

        float rawDistance =
            shoulderToHand.magnitude;

        if (rawDistance < 0.0001f)
            return shoulder;

        Vector3 direction =
            shoulderToHand / rawDistance;


        // IK가 수학적으로 풀릴 수 있는 범위로 제한
        float minReach =
            Mathf.Abs(upper - lower) + 0.001f;

        float maxReach =
            upper + lower - 0.001f;

        float distance =
            Mathf.Clamp(
                rawDistance,
                minReach,
                maxReach
            );


        // ---------------------------------
        // 삼각형에서 Shoulder -> Elbow까지
        // direction 축으로 얼마나 가는지
        // ---------------------------------

        float along =
            (
                upper * upper
                - lower * lower
                + distance * distance
            )
            /
            (2f * distance);


        float heightSquared =
            upper * upper
            - along * along;

        float height =
            Mathf.Sqrt(
                Mathf.Max(0f, heightSquared)
            );


        // ---------------------------------
        // Elbow Hint
        // ---------------------------------

        Vector3 headRight =
            headRotation * Vector3.right;

        Vector3 headDown =
            headRotation * Vector3.down;

        Vector3 headBack =
            headRotation * Vector3.back;


        Vector3 hintDirection =
            headRight * elbowOutWeight
            +
            headDown * elbowDownWeight
            +
            headBack * elbowBackWeight;


        // Shoulder-Hand 축 성분 제거
        Vector3 perpendicular =
            hintDirection
            -
            Vector3.Dot(
                hintDirection,
                direction
            )
            * direction;


        // 우연히 거의 평행할 경우 fallback
        if (perpendicular.sqrMagnitude < 0.0001f)
        {
            perpendicular =
                Vector3.Cross(
                    direction,
                    Vector3.up
                );

            if (perpendicular.sqrMagnitude < 0.0001f)
            {
                perpendicular =
                    Vector3.Cross(
                        direction,
                        Vector3.right
                    );
            }
        }

        perpendicular.Normalize();


        Vector3 elbow =
            shoulder
            +
            direction * along
            +
            perpendicular * height;

        return elbow;
    }

    private void DrawSimpleArmIK(
    ThrowData data)
    {
        EnsureArmIKMesh();

        List<Vector3> vertices =
            new List<Vector3>();

        for (
            int i = 0;
            i < data.Samples.Count;
            i += armIKInterval)
        {
            ThrowSample sample =
                data.Samples[i];

            Vector3 head =
                sample.headWorldPosition
                * positionScale;

            Vector3 neck =
                GetNeckPosition(sample);

            Vector3 leftShoulder =
                GetLeftShoulderPosition(sample);

            Vector3 rightShoulder =
                GetRightShoulderPosition(sample);

            Vector3 hand =
                sample.worldPosition
                * positionScale;

            Vector3 elbow =
                SolveElbow(
                    rightShoulder,
                    hand,
                    sample.headWorldRotation
                );


            // HMD -> Neck
            AddLine(
                vertices,
                head,
                neck
            );

            // Shoulder bar
            AddLine(
                vertices,
                leftShoulder,
                rightShoulder
            );

            // Right upper arm
            AddLine(
                vertices,
                rightShoulder,
                elbow
            );

            // Right forearm
            AddLine(
                vertices,
                elbow,
                hand
            );
        }

        ApplyLineMesh(
            armIKMesh,
            vertices
        );
    }

    private void EnsureArmIKMesh()
    {
        if (armIKObject != null)
            return;

        armIKObject =
            new GameObject(
                "Estimated Arm IK"
            );

        armIKObject.transform.SetParent(
            transform,
            false
        );

        MeshFilter filter =
            armIKObject.AddComponent<MeshFilter>();

        MeshRenderer renderer =
            armIKObject.AddComponent<MeshRenderer>();

        armIKMesh =
            new Mesh
            {
                name = "Estimated Arm IK Mesh"
            };

        filter.sharedMesh =
            armIKMesh;


        if (armIKMaterial != null)
        {
            Material instance =
                new Material(armIKMaterial);

            instance.color =
                armIKColor;

            renderer.material =
                instance;
        }
    }

    // =========================================================
    // Single IK Pose
    // =========================================================
    private void DrawSingleArmPose(
    ThrowData data,
    float normalizedTime)
    {
        EnsureArmIKMesh();

        if (data == null || data.Samples.Count == 0)
            return;

        int index = Mathf.RoundToInt(
            Mathf.Clamp01(normalizedTime)
            * (data.Samples.Count - 1)
        );

        ThrowSample sample = data.Samples[index];

        DrawHeadPointsWithSelection(
            data,
            index
        );

        DrawSingleHeadForwardArrow(
            sample
        );

        Vector3 head =
            sample.headWorldPosition * positionScale;

        Vector3 neck =
            GetNeckPosition(sample);

        Vector3 leftShoulder =
            GetLeftShoulderPosition(sample);

        Vector3 rightShoulder =
            GetRightShoulderPosition(sample);

        Vector3 hand =
            sample.worldPosition * positionScale;

        Vector3 elbow =
            SolveElbow(
                rightShoulder,
                hand,
                sample.headWorldRotation
            );

        List<Vector3> vertices =
            new List<Vector3>();

        // 머리 -> 목
        AddLine(vertices, head, neck);

        // 어깨
        AddLine(vertices, leftShoulder, rightShoulder);

        // 상완
        AddLine(vertices, rightShoulder, elbow);

        // 전완
        AddLine(vertices, elbow, hand);

        ApplyLineMesh(
            armIKMesh,
            vertices
        );
    }


    // =========================================================
    // Clear
    // =========================================================

    public void Clear()
    {
        if (armIKMesh != null)
            armIKMesh.Clear();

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

    private void Update()
    {
        if (!Application.isPlaying)
            return;

        if (currentData == null ||
            currentData.Samples.Count == 0)
            return;

        if (!showSinglePose)
            return;


        // =========================
        // Auto Playback
        // =========================

        if (autoPlay)
        {
            double startTime =
                currentData.Samples[0].time;

            double endTime =
                currentData.Samples[
                    currentData.Samples.Count - 1
                ].time;

            float duration =
                (float)(endTime - startTime);

            if (duration > 0f)
            {
                poseTime +=
                    Time.unscaledDeltaTime
                    * playbackSpeed
                    / duration;

                if (loopPlayback)
                {
                    poseTime =
                        Mathf.Repeat(poseTime, 1f);
                }
                else
                {
                    poseTime =
                        Mathf.Clamp01(poseTime);

                    if (poseTime >= 1f)
                        autoPlay = false;
                }
            }
        }


        // =========================
        // Pose Update
        // =========================

        if (Mathf.Abs(
            poseTime - lastPoseTime
        ) < 0.00001f)
            return;

        lastPoseTime = poseTime;

        DrawSingleArmPose(
            currentData,
            poseTime
        );
    }
}