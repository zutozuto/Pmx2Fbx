using System.Collections.Generic;
using UnityEngine;

namespace PMX2FBX
{
    public class PMXModel
    {
        public string ModelNameJP;
        public string ModelNameEN;

        public Vector3[] Positions;
        public Vector3[] Normals;
        public Vector2[] UVs;
        public int[]     BoneIndices;
        public float[]   BoneWeights;
        public int[]     Faces;

        public string[]    Textures;
        public PMXMaterial[] Materials;
        public PMXBone[]   Bones;
        public PMXMorph[]  Morphs;
        public PMXRigidBody[] RigidBodies;
    }

    public class PMXMaterial
    {
        public string NameJP, NameEN;
        public Color  Diffuse;
        public Color  Specular;
        public float  SpecularPower;
        public Color  Ambient;
        public int    TextureIndex;
        public byte Flags;
        public int    FaceOffset;
        public int    FaceCount;
    }

    public class PMXBone
    {
        public string NameJP, NameEN;
        public Vector3 Position;
        public int ParentIndex;
        public int TailIndex = -1, GrantIndex = -1;
        public Vector3 TailOffset, FixedAxis, AxisX, AxisZ;
        public float GrantWeight;
        public ushort Flags;
        public List<int> Children = new List<int>();
    }

    public class PMXMorph
    {
        public string NameJP, NameEN;
        public int Type;
        public int[] GroupIds;
        public float[] GroupWeights;
        public PMXVertexOffset[] Offsets;
        public PMXBoneOffset[] BoneOffsets;
    }

    public struct PMXBoneOffset
    {
        public int BoneIndex;
        public Vector3 Translation;
        public Quaternion Rotation;
    }

    public struct PMXVertexOffset
    {
        public int VertexIndex;
        public Vector3 Offset;
    }

    public class PMXRigidBody
    {
        public string NameJP, NameEN;
        public int BoneIndex;
        public int Shape;
        public int Mode;
    }
}
