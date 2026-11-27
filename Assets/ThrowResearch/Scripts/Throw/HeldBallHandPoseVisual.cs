using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

// Controller-aligned hand. Optional R1 binding uses the same skinning geometry.
[DefaultExecutionOrder(1100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(ThrowBall))]
public sealed class HeldBallHandPoseVisual : MonoBehaviour
{
    [SerializeField] private Transform rightController;
    [Header("Right hand alignment - candidate, not measured")]
    [Tooltip("Direction from palm toward the ball, in controller local axes.")]
    [SerializeField] private Vector3 palmNormalLocal = Vector3.left;
    [Tooltip("Direction from wrist toward knuckles, in controller local axes.")]
    [SerializeField] private Vector3 fingersForwardLocal = Vector3.forward;
    [Tooltip("Additional correction in hand local axes, degrees. Default is zero.")]
    [SerializeField] private Vector3 handLocalEuler = Vector3.zero;
    [Tooltip("Fixed reference ball center in controller local meters. Independent of XRI ball motion.")]
    [SerializeField] private Vector3 handLocalOffset = Vector3.zero;
    [SerializeField] private Color handColor = new Color(0.82f, 0.60f, 0.43f, 1f);
    [Tooltip("Optional: show a small marker at the assumed grip center to compare with actual ball position.")]
    [SerializeField] private bool showGripCenter = false;

    [Header("2x2 only - optional R1 link")]
    [SerializeField] private R1VirtualMiddleFingerModel fingerModel;
    private RightBallGripKinematics rig;
    private Transform[] bones;
    internal RightBallGripKinematics Rig => rig;
    internal Vector3 GripOffset => handLocalOffset;
    internal Quaternion Alignment
    {
        get
        {
            Vector3 n = palmNormalLocal.normalized;
            Vector3 f = Vector3.ProjectOnPlane(fingersForwardLocal,n).normalized;
            if (n.sqrMagnitude<.9f || f.sqrMagnitude<.9f) { n=Vector3.left; f=Vector3.forward; }
            return Quaternion.LookRotation(n,f)*Quaternion.Euler(handLocalEuler);
        }
    }
    private ThrowBall ball;
    private Transform visualRoot;
    private Mesh mesh;
    private Material material;
    private Transform centerMarker;

    private void Awake()
    {
        ball = GetComponent<ThrowBall>();
        if (rightController == null)
        {
            Debug.LogError("[Hand pose] Assign Right Controller Transform.", this);
            enabled = false;
            return;
        }
        try { BuildVisual(); }
        catch (System.Exception e)
        {
            Debug.LogError("[Hand pose] " + e.Message, this);
            enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (visualRoot == null) return;
        bool visible = ball != null && ball.IsHeld && rightController != null;
        if (visible)
        {
            Quaternion q = rightController.rotation;
            visualRoot.SetPositionAndRotation(rightController.position + q * handLocalOffset, q * Alignment);
            if (rig != null)
            {
                float opening = fingerModel != null && fingerModel.IsOpening ? fingerModel.Openness : 0f;
                rig.Evaluate(opening);
                for (int i=0; i<bones.Length; i++)
                {
                    bones[i].localPosition=rig.Positions[i];
                    bones[i].localRotation=rig.Rotations[i];
                }
            }
            if (centerMarker != null) centerMarker.gameObject.SetActive(showGripCenter);
        }
        if (visualRoot.gameObject.activeSelf != visible) visualRoot.gameObject.SetActive(visible);
    }

    private void BuildVisual()
    {
        TextAsset data = Resources.Load<TextAsset>("ThrowResearch/RightBallGripMesh");
        if (data == null) throw new System.InvalidOperationException("RightBallGripMesh.bytes missing.");
        using (var reader = new BinaryReader(new MemoryStream(data.bytes)))
        {
            int nv = reader.ReadInt32();
            int ni = reader.ReadInt32();
            if (nv <= 0 || nv > 200000 || ni <= 0 || ni % 3 != 0 || ni > 1200000 ||
                data.bytes.LongLength != 8L + nv * 12L + ni * 4L)
                throw new System.IO.InvalidDataException("Invalid hand mesh data.");
            var vertices = new Vector3[nv];
            var indices = new int[ni];
            for (int i = 0; i < nv; i++) vertices[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            for (int i = 0; i < ni; i++)
            {
                indices[i] = reader.ReadInt32();
                if (indices[i] < 0 || indices[i] >= nv) throw new System.IO.InvalidDataException("Invalid triangle index.");
            }
            mesh = new Mesh { name = "Right hand - continuous spherical grip", indexFormat = nv > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = vertices;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (fingerModel != null)
            {
                TextAsset rigData=Resources.Load<TextAsset>("ThrowResearch/RightBallGripRig");
                if (rigData==null) throw new InvalidDataException("RightBallGripRig.bytes missing.");
                rig=new RightBallGripKinematics(vertices,rigData.bytes);
            }
        }
        // Reuse a shader already referenced by the original scene (avoids stripped shaders).
        var source = GetComponentInChildren<MeshRenderer>(true);
        Shader shader = source != null && source.sharedMaterial != null ? source.sharedMaterial.shader : null;
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader == null) throw new System.InvalidOperationException("No compatible shader found.");
        material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", handColor);
        if (material.HasProperty("_Color")) material.SetColor("_Color", handColor);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", .35f);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
        visualRoot = new GameObject("Right Hand - Controller Aligned Grip").transform;
        SceneManager.MoveGameObjectToScene(visualRoot.gameObject, gameObject.scene);
        visualRoot.gameObject.layer = gameObject.layer;
        visualRoot.gameObject.SetActive(false);
        Renderer r;
        if (rig == null)
        {
            visualRoot.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            r=visualRoot.gameObject.AddComponent<MeshRenderer>();
        }
        else
        {
            bones=new Transform[RightBallGripKinematics.BoneCount];
            var bind=new Matrix4x4[bones.Length];
            for (int i=0; i<bones.Length; i++)
            {
                bones[i]=new GameObject("Grip bone "+i).transform;
                bones[i].SetParent(visualRoot,false);
                bones[i].localPosition=rig.Rest[i];
                bind[i]=Matrix4x4.Translate(-rig.Rest[i]);
            }
            mesh.bindposes=bind;
            mesh.boneWeights=rig.Weights;
            var skin=visualRoot.gameObject.AddComponent<SkinnedMeshRenderer>();
            skin.sharedMesh=mesh;
            skin.bones=bones;
            skin.rootBone=visualRoot;
            skin.quality=SkinQuality.Bone4;
            skin.localBounds=new Bounds(Vector3.zero,Vector3.one*.36f);
            r=skin;
        }
        r.sharedMaterial = material;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "Reference grip center (optional)";
        marker.layer = gameObject.layer;
        marker.transform.SetParent(visualRoot, false);
        marker.transform.localScale = Vector3.one * .006f;
        var c = marker.GetComponent<Collider>();
        c.enabled = false;
        Destroy(c);
        marker.GetComponent<Renderer>().sharedMaterial = material;
        marker.SetActive(false);
        centerMarker = marker.transform;
    }

    private void OnDisable() { if (visualRoot != null) visualRoot.gameObject.SetActive(false); }
    private void OnDestroy()
    {
        if (visualRoot != null) Destroy(visualRoot.gameObject);
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}
