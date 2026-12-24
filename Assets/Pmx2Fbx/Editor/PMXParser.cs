using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PMX2FBX
{
    public static class PMXParser
    {
        public static PMXModel Parse(string path)
        {
            using var file = File.OpenRead(path);
            using var r = new BinaryReader(file);
            int Count(int minBytes, int limit, string field)
            {
                int n = r.ReadInt32();
                if (n < 0 || n > limit || (long)n * minBytes > file.Length - file.Position)
                    throw new InvalidDataException($"PMX {field} 数量或长度无效 ({n}) @ {file.Position-4}");
                return n;
            }
            float Number()
            {
                float v = r.ReadSingle();
                if (float.IsNaN(v) || float.IsInfinity(v)) throw new InvalidDataException("PMX 非有限数值");
                return v;
            }

            // ── Header ──
            string magic = Encoding.ASCII.GetString(r.ReadBytes(4));
            if (magic != "PMX ") throw new Exception("不是有效的 PMX 文件");
            float version = r.ReadSingle();
            int globCount = r.ReadByte();
            if ((version != 2f && version != 2.1f) || globCount != 8)
                throw new InvalidDataException("仅支持 PMX 2.0 / 2.1 标准头");
            byte[] g = r.ReadBytes(globCount);
            if (g.Length != 8 || g[0] > 1 || g[1] > 4) throw new InvalidDataException("PMX 头无效");
            for (int i = 2; i < 8; i++)
                if (g[i] != 1 && g[i] != 2 && g[i] != 4) throw new InvalidDataException("索引宽度无效");

            int enc       = g[0]; // 0=UTF16LE 1=UTF8
            int addUV     = g[1];
            int vidxSz    = g[2];
            int tidxSz    = g[3];
            int midxSz    = g[4];
            int bidxSz    = g[5];
            int morphIdxSz = g[6];
            int rbIdxSz   = g[7];

            Func<int, int> readIdx = sz =>
            {
                if (sz == 1) return r.ReadSByte();
                if (sz == 2) return r.ReadInt16();
                return r.ReadInt32();
            };

            Func<int> readVertex = () => vidxSz == 1 ? (int)r.ReadByte() : vidxSz == 2 ? (int)r.ReadUInt16() : r.ReadInt32();
            Func<string> readStr = () =>
            {
                int len = Count(1, 16777216, "len");
                if (len == 0) return "";
                if (enc == 0 && (len & 1) != 0) throw new InvalidDataException("PMX UTF-16 字符串长度无效");
                byte[] bytes = r.ReadBytes(len);
                return enc == 0
                    ? Encoding.Unicode.GetString(bytes)
                    : Encoding.UTF8.GetString(bytes);
            };

            Func<Vector2> rv2 = () => new Vector2(Number(), Number());
            Func<Vector3> rv3 = () => new Vector3(Number(), Number(), Number());
            Func<Vector4> rv4 = () => new Vector4(Number(), Number(), Number(), Number());

            var model = new PMXModel();

            // ── Info ──
            model.ModelNameJP = readStr();
            model.ModelNameEN = readStr();
            readStr(); readStr();

            // ── Vertices ──
            int vCount = Count(38, 4000000, "vCount");
            model.Positions   = new Vector3[vCount];
            model.Normals     = new Vector3[vCount];
            model.UVs         = new Vector2[vCount];
            model.BoneIndices = new int[vCount * 4];
            model.BoneWeights = new float[vCount * 4];
            for (int i = 0; i < vCount * 4; i++) model.BoneIndices[i] = -1;

            for (int i = 0; i < vCount; i++)
            {
                model.Positions[i] = rv3();
                model.Normals[i]   = rv3();
                model.UVs[i]       = rv2();
                for (int j = 0; j < addUV; j++) rv4();

                int wtype = r.ReadByte();
                if (wtype == 0)
                {
                    model.BoneIndices[i * 4]     = readIdx(bidxSz);
                    model.BoneWeights[i * 4]     = 1f;
                }
                else if (wtype == 1)
                {
                    model.BoneIndices[i * 4]     = readIdx(bidxSz);
                    model.BoneIndices[i * 4 + 1] = readIdx(bidxSz);
                    float w = Number();
                    model.BoneWeights[i * 4]     = w;
                    model.BoneWeights[i * 4 + 1] = 1f - w;
                }
                else if (wtype == 2)
                {
                    for (int k = 0; k < 4; k++) model.BoneIndices[i * 4 + k] = readIdx(bidxSz);
                    for (int k = 0; k < 4; k++) model.BoneWeights[i * 4 + k] = Number();
                }
                else if (wtype == 3)
                {
                    model.BoneIndices[i * 4]     = readIdx(bidxSz);
                    model.BoneIndices[i * 4 + 1] = readIdx(bidxSz);
                    float w = Number();
                    model.BoneWeights[i * 4]     = w;
                    model.BoneWeights[i * 4 + 1] = 1f - w;
                    rv3(); rv3(); rv3();
                }
                else if (wtype == 4)
                {
                    for (int k = 0; k < 4; k++) model.BoneIndices[i * 4 + k] = readIdx(bidxSz);
                    for (int k = 0; k < 4; k++) model.BoneWeights[i * 4 + k] = Number();
                }
                else throw new InvalidDataException($"未知权重类型 {wtype}");
                Number();
            }

            // ── Faces ──
            int fCount = Count(vidxSz, 24000000, "fCount");
            if (fCount % 3 != 0) throw new InvalidDataException("三角面索引数量异常");
            model.Faces = new int[fCount];
            for (int i = 0; i < fCount; i++) {
                int id = readVertex();
                if ((uint)id >= vCount) throw new InvalidDataException("面索引越界");
                model.Faces[i] = id;
            }

            // ── Textures ──
            int texCount = Count(4, 65536, "texCount");
            model.Textures = new string[texCount];
            for (int i = 0; i < texCount; i++) model.Textures[i] = readStr();

            // ── Materials ──
            int matCount = Count(84, 65536, "matCount");
            model.Materials = new PMXMaterial[matCount];
            int faceOff = 0;
            for (int i = 0; i < matCount; i++)
            {
                var m = new PMXMaterial();
                m.NameJP = readStr(); m.NameEN = readStr();
                Vector4 diff = rv4();
                m.Diffuse = new Color(diff.x, diff.y, diff.z, diff.w);
                Vector3 spec = rv3();
                m.SpecularPower = Number();
                m.Specular = new Color(spec.x, spec.y, spec.z);
                Vector3 amb = rv3();
                m.Ambient = new Color(amb.x, amb.y, amb.z);
                m.Flags = r.ReadByte();
                rv4(); Number();
                m.TextureIndex = readIdx(tidxSz);
                readIdx(tidxSz);
                r.ReadByte();
                int toonShared = r.ReadByte();
                if (toonShared == 0) readIdx(tidxSz); else r.ReadByte();
                readStr();
                m.FaceCount  = r.ReadInt32();
                if (m.FaceCount < 0 || m.FaceCount % 3 != 0 || m.FaceCount > fCount-faceOff)
                    throw new InvalidDataException("材质面数无效");
                m.FaceOffset = faceOff;
                faceOff += m.FaceCount;
                model.Materials[i] = m;
            }

            // ── 骨骼 ──
            if (faceOff != fCount) throw new InvalidDataException("材质面数与网格不一致");
            int boneCount = Count(28, 65536, "boneCount");
            model.Bones = new PMXBone[boneCount];
            for (int i = 0; i < boneCount; i++)
            {
                var b = new PMXBone();
                b.NameJP = readStr(); b.NameEN = readStr();
                b.Position    = rv3();
                b.ParentIndex = readIdx(bidxSz);
                r.ReadInt32();
                ushort flags = b.Flags = r.ReadUInt16();
                if ((flags & 0x0001) != 0) b.TailIndex = readIdx(bidxSz); else b.TailOffset = rv3();
                if ((flags & 0x0100) != 0 || (flags & 0x0200) != 0) { b.GrantIndex = readIdx(bidxSz); b.GrantWeight = Number(); }
                if ((flags & 0x0400) != 0) b.FixedAxis = rv3();
                if ((flags & 0x0800) != 0) { b.AxisX = rv3(); b.AxisZ = rv3(); }
                if ((flags & 0x2000) != 0) r.ReadInt32();
                if ((flags & 0x0020) != 0)
                {
                    readIdx(bidxSz); r.ReadInt32(); Number();
                    int linkCount = Count(2, 65536, "linkCount");
                    for (int j = 0; j < linkCount; j++)
                    {
                        readIdx(bidxSz);
                        if (r.ReadByte() != 0) { rv3(); rv3(); }
                    }
                }
                model.Bones[i] = b;
            }
            for (int i = 0; i < boneCount; i++)
            {
                int p = model.Bones[i].ParentIndex;
                if (p >= 0 && p < boneCount) model.Bones[p].Children.Add(i);
            }

            // ── BlendShape ──
            int morphCount = Count(14, 65536, "morphCount");
            var morphList = new List<PMXMorph>(morphCount);
            long totalOffsets = 0;
            for (int i = 0; i < morphCount; i++)
            {
                var mo = new PMXMorph();
                mo.NameJP = readStr(); mo.NameEN = readStr();
                r.ReadByte();
                mo.Type = r.ReadByte();
                int offCount = Count(2, 4000000, "offCount");
                int stride = mo.Type switch
                {
                    0 or 9 => morphIdxSz + 4,
                    1 => vidxSz + 12,
                    2 => bidxSz + 28,
                    3 or 4 or 5 or 6 or 7 => vidxSz + 16,
                    8 => midxSz + 113,
                    10 => rbIdxSz + 25,
                    _ => throw new InvalidDataException($"未知 Morph 类型 {mo.Type}")
                };
                totalOffsets += offCount;
                if ((long)offCount * stride > file.Length-file.Position || totalOffsets > 32000000)
                    throw new InvalidDataException("表情数据不完整或超过读取上限");
                if (mo.Type == 0)
                {
                    mo.GroupIds = new int[offCount];
                    mo.GroupWeights = new float[offCount];
                    for (int j = 0; j < offCount; j++)
                    {
                        mo.GroupIds[j] = readIdx(morphIdxSz);
                        mo.GroupWeights[j] = Number();
                    }
                }
                else if (mo.Type == 1)
                {
                    mo.Offsets = new PMXVertexOffset[offCount];
                    for (int j = 0; j < offCount; j++)
                    {
                        int vertex = readVertex();
                        if ((uint)vertex >= vCount) throw new InvalidDataException("表情顶点索引越界");
                        mo.Offsets[j] = new PMXVertexOffset { VertexIndex = vertex, Offset = rv3() };
                    }
                }
                else if (mo.Type == 2)
                {
                    mo.BoneOffsets = new PMXBoneOffset[offCount];
                    for (int j = 0; j < offCount; j++)
                    {
                        int bone = readIdx(bidxSz);
                        var delta = rv3();
                        var rot = rv4();
                        if ((uint)bone >= boneCount || rot.sqrMagnitude < 1e-10f || float.IsInfinity(rot.sqrMagnitude))
                            throw new InvalidDataException("骨骼表情的骨骼编号或旋转无效");
                        mo.BoneOffsets[j] = new PMXBoneOffset { BoneIndex=bone, Translation=delta,
                            Rotation=new Quaternion(rot.x,rot.y,rot.z,rot.w).normalized };
                    }
                }
                else
                {
                    for (int j = 0; j < offCount; j++)
                    {
                        switch (mo.Type)
                        {
                            case 3: case 4: case 5: case 6: case 7: readVertex(); rv4(); break;
                            case 8: readIdx(midxSz); r.ReadByte(); rv4(); rv3(); Number(); rv3(); rv4(); Number(); rv4(); rv4(); rv4();  break;
                            case 9: readIdx(morphIdxSz); Number(); break;
                            case 10: readIdx(rbIdxSz); r.ReadByte(); rv3(); rv3(); break;
                        }
                    }
                }
                morphList.Add(mo);
            }
            model.Morphs = morphList.ToArray();

            int dfCount = Count(13, 65536, "dfCount");
            for (int i = 0; i < dfCount; i++)
            {
                readStr(); readStr(); r.ReadByte();
                int elemCount = Count(2, 1000000, "elemCount");
                for (int j = 0; j < elemCount; j++)
                {
                    int t = r.ReadByte();
                    if (t == 0) readIdx(bidxSz); else readIdx(morphIdxSz);
                }
            }

            // ── 刚体 ──
            int rbCount = Count(60, 1000000, "rbCount");
            model.RigidBodies = new PMXRigidBody[rbCount];
            for (int i = 0; i < rbCount; i++)
            {
                var rb = new PMXRigidBody();
                rb.NameJP = readStr(); rb.NameEN = readStr();
                rb.BoneIndex = readIdx(bidxSz);
                r.ReadByte(); r.ReadUInt16();
                rb.Shape = r.ReadByte();
                rv3(); rv3(); rv3();
                Number(); Number(); Number(); Number(); Number(); // physics
                rb.Mode = r.ReadByte();
                model.RigidBodies[i] = rb;
            }

            return model;
        }
    }
}
