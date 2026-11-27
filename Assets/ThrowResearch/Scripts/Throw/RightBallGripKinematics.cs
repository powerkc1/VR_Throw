using System;
using System.IO;
using UnityEngine;

/// <summary>Experimental geometric proxy. The same skin weights and joint pose
/// drive the visible hand and the middle-finger contact samples. Not hand tracking
/// or a collision/force solver. All distances are in meters in hand mesh space.</summary>
internal sealed class RightBallGripKinematics
{
    public const int BoneCount = 21;
    private readonly Vector3[,] points = new Vector3[5,5];
    private readonly Vector3[] axes = new Vector3[5];
    private readonly float[,] deltas = new float[5,4];
    public readonly Vector3[] Rest = new Vector3[BoneCount];
    public readonly Vector3[] Positions = new Vector3[BoneCount];
    public readonly Quaternion[] Rotations = new Quaternion[BoneCount];
    public readonly BoneWeight[] Weights;
    private readonly Vector3[] vertices;
    private readonly int[] contacts;
    private readonly float[] distances;
    private readonly Vector3[] centers;
    private float lastOpening = -1f;
    public float TravelLength => distances[distances.Length-1];

    public RightBallGripKinematics(Vector3[] restVertices, byte[] bytes)
    {
        vertices = restVertices;
        using (var br = new BinaryReader(new MemoryStream(bytes)))
        {
            if (br.ReadInt32() != 0x52494731 || br.ReadInt32() != vertices.Length || br.ReadInt32() != 5)
                throw new InvalidDataException("Grip rig does not match the original mesh.");
            for (int f=0; f<5; f++)
            {
                for (int j=0; j<5; j++) points[f,j] = ReadVector(br);
                axes[f] = ReadVector(br).normalized;
                for (int j=0; j<4; j++)
                {
                    deltas[f,j] = br.ReadSingle();
                    Rest[1+f*4+j] = points[f,j];
                }
            }
            Weights = new BoneWeight[vertices.Length];
            for (int i=0; i<Weights.Length; i++)
            {
                var w = new BoneWeight {
                    boneIndex0=br.ReadInt32(),boneIndex1=br.ReadInt32(),boneIndex2=br.ReadInt32(),boneIndex3=br.ReadInt32(),
                    weight0=br.ReadSingle(),weight1=br.ReadSingle(),weight2=br.ReadSingle(),weight3=br.ReadSingle()
                };
                if (w.boneIndex0<0 || w.boneIndex0>=BoneCount || w.boneIndex1<0 || w.boneIndex1>=BoneCount ||
                    w.boneIndex2<0 || w.boneIndex2>=BoneCount || w.boneIndex3<0 || w.boneIndex3>=BoneCount ||
                    Mathf.Abs(w.weight0+w.weight1+w.weight2+w.weight3-1f)>.001f)
                    throw new InvalidDataException("Invalid grip skin weights.");
                Weights[i]=w;
            }
            int count=br.ReadInt32();
            if (count<2 || count>128) throw new InvalidDataException("Invalid middle finger path.");
            contacts=new int[count]; distances=new float[count]; centers=new Vector3[count];
            for (int i=0; i<count; i++)
            {
                contacts[i]=br.ReadInt32(); distances[i]=br.ReadSingle();
                if (contacts[i]<0 || contacts[i]>=vertices.Length || (i==0 && distances[i]!=0f) ||
                    (i>0 && distances[i]<=distances[i-1])) throw new InvalidDataException("Invalid contact sample.");
            }
            if (br.BaseStream.Position!=br.BaseStream.Length) throw new InvalidDataException("Unexpected grip rig data.");
        }
        Evaluate(0f);
    }
    private static Vector3 ReadVector(BinaryReader br) => new Vector3(br.ReadSingle(),br.ReadSingle(),br.ReadSingle());

    public void Evaluate(float opening)
    {
        opening=Mathf.Clamp01(opening);
        if (opening==lastOpening) return;
        lastOpening=opening;
        Positions[0]=Vector3.zero; Rotations[0]=Quaternion.identity;
        for (int f=0; f<5; f++)
        {
            Vector3 p=points[f,0];
            for (int j=0; j<4; j++)
            {
                int k=1+f*4+j;
                Quaternion q=Quaternion.AngleAxis(deltas[f,j]*opening,axes[f]);
                Positions[k]=p; Rotations[k]=q;
                p+=q*(points[f,j+1]-points[f,j]);
            }
        }
        for (int i=0; i<contacts.Length; i++)
        {
            if (opening==0f) { centers[i]=Vector3.zero; continue; }
            int k=contacts[i]; Vector3 v=vertices[k]; Vector3 radial=v.normalized;
            BoneWeight w=Weights[k];
            Vector3 surface=SkinPoint(v,w.boneIndex0)*w.weight0+SkinPoint(v,w.boneIndex1)*w.weight1+
                SkinPoint(v,w.boneIndex2)*w.weight2+SkinPoint(v,w.boneIndex3)*w.weight3;
            Vector3 normal=(Rotations[w.boneIndex0]*radial*w.weight0+Rotations[w.boneIndex1]*radial*w.weight1+
                Rotations[w.boneIndex2]*radial*w.weight2+Rotations[w.boneIndex3]*radial*w.weight3).normalized;
            // Preserve the original rest gap: the initial ball center is exactly zero.
            // Radial normal is an approximation; this is not a contact-force solution.
            centers[i]=surface-normal*v.magnitude;
        }
    }
    private Vector3 SkinPoint(Vector3 v,int bone) => Positions[bone]+Rotations[bone]*(v-Rest[bone]);
    public Vector3 Center(float distance)
    {
        distance=Mathf.Clamp(distance,0f,TravelLength);
        for (int i=1;i<distances.Length;i++)
            if (distance<=distances[i]) return Vector3.Lerp(centers[i-1],centers[i],
                (distance-distances[i-1])/(distances[i]-distances[i-1]));
        return centers[centers.Length-1];
    }
    public Vector3 TravelDirection(float distance)
    {
        // The closed grip has no relative center displacement. Use the extended
        // finger direction until there is a sufficiently large local tangent.
        Vector3 d=Center(distance+.012f)-Center(distance-.012f);
        return d.sqrMagnitude>1e-7f ? d.normalized : Vector3.up;
    }
}
