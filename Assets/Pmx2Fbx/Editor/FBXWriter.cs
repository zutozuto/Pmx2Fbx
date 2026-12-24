using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PMX2FBX
{
    public class FBXWriterOptions
    {
        internal MaterialPlan Materials;
        internal string[] MaterialNames;
        internal List<PMXMorph> ExpandedMorphs;
        internal Dictionary<PMXMorph,string> VisemeNames;
        internal readonly Dictionary<string,string> ShapeAliases = new Dictionary<string,string>();
        public bool WriteSkeleton = true;
        public bool WriteMorphs = true;
        public bool WriteRigidBodies = false;
        public RigPlan Plan;
        public bool AlignBones = true;
        public string[] RelativeTextures;
        public bool FlipZ = true;
        public float Scale = 1f;
        public string OutputDir;
        public Dictionary<string, string> TexturePaths;
        public int BoneNameLang = 1; // 0=日文, 1=英文, 2=日文+英文
    }

    public static class FBXWriter
    {

        static string F(float v) => v.ToString("F9", System.Globalization.CultureInfo.InvariantCulture);

        public static void Write(PMXModel pmx, string fbxPath, FBXWriterOptions opts, string emptyShape = null)
            => WriteFile(pmx,fbxPath,opts,emptyShape,false);

        internal static void WriteFile(PMXModel pmx, string fbxPath, FBXWriterOptions opts, string emptyShape, bool binary)
        {
            opts.ShapeAliases.Clear();
            long idCounter = 100000;
            long NextId() => ++idCounter;
            bool flipZ = opts.FlipZ;
            int lang = opts.BoneNameLang;
            // Unity works in metres. FBX stores centimetres per file unit.
            float scale = opts.Scale * 0.08f;
            if (!(scale > 0f) || float.IsInfinity(scale)) throw new InvalidDataException("模型倍率必须为正数。");

            var plan = opts.WriteSkeleton ? opts.Plan ?? new RigPlan(pmx,lang) : null;
            long geomId = NextId();
            long meshId = NextId();
            long skinId = NextId();
            long rootId = NextId();
            long poseId = NextId();
            long bsDefId = NextId();

            var materials=opts.Materials ?? new MaterialPlan(pmx.Materials);
            long[] matIds = new long[materials.Count];
            long[] texIds = new long[pmx.Textures.Length];
            long[] vidIds = new long[pmx.Textures.Length];
            long[] boneIds = new long[pmx.Bones.Length];
            long[] attributeIds = new long[pmx.Bones.Length];
            long[] clusterIds = new long[pmx.Bones.Length];
            for (int i = 0; i < matIds.Length; i++) matIds[i] = NextId();
            for (int i = 0; i < texIds.Length; i++) texIds[i] = NextId();
            for (int i = 0; i < vidIds.Length; i++) vidIds[i] = NextId();
            for (int i = 0; i < boneIds.Length; i++) boneIds[i] = NextId();
            for (int i = 0; i < clusterIds.Length; i++) clusterIds[i] = NextId();
            if (opts.WriteSkeleton)
                for (int i = 0; i < attributeIds.Length; i++) attributeIds[i] = NextId();

            var vmorphs = opts.WriteMorphs ? new List<PMXMorph>(opts.ExpandedMorphs ?? MorphBuilder.Build(pmx)) : new List<PMXMorph>();
            int blankIndex = -1;
            if (!string.IsNullOrWhiteSpace(emptyShape) && pmx.Positions.Length > 0)
            {
                string wanted = emptyShape.Trim();
                if (!RigPlan.ValidName(wanted))
                    throw new ArgumentException("形态键名称包含无效字符。");
                if (!vmorphs.Exists(m => RigPlan.Key(m.NameJP)==RigPlan.Key(wanted) ||
                    RigPlan.Key(m.NameEN)==RigPlan.Key(wanted) ||
                    RigPlan.Key(ChooseName(m.NameEN,m.NameJP,lang))==RigPlan.Key(wanted)))
                {
                    blankIndex = vmorphs.Count;
                    vmorphs.Add(new PMXMorph { NameJP=wanted, NameEN=wanted, Type=1, Offsets=Array.Empty<PMXVertexOffset>() });
                }
                // A supplied name in either language takes precedence over the blank.
            }
            long[] bsChanIds = new long[vmorphs.Count];
            long[] bsShapeIds = new long[vmorphs.Count];
            for (int i = 0; i < vmorphs.Count; i++) { bsChanIds[i] = NextId(); bsShapeIds[i] = NextId(); }

            long[] rbIds = opts.WriteRigidBodies ? new long[pmx.RigidBodies.Length] : Array.Empty<long>();
            if (opts.WriteRigidBodies)
                for (int i = 0; i < rbIds.Length; i++) rbIds[i] = NextId();

            int boneCount = opts.WriteSkeleton ? pmx.Bones.Length : 0;
            Vector3[] boneWorldPos = new Vector3[boneCount];
            var sorted = new int[boneCount];
            int sortedCount = 0;
            var children = new System.Collections.Generic.List<int>[boneCount];
            for (int i = 0; i < boneCount; i++) children[i] = new System.Collections.Generic.List<int>();
            for (int i = 0; i < boneCount; i++)
            {
                int p = pmx.Bones[i].ParentIndex;
                if (p >= 0 && p < boneCount) children[p].Add(i);
            }
            var depth = new int[boneCount];
            var queue = new System.Collections.Generic.Queue<int>();
            for (int i = 0; i < boneCount; i++)
                if (pmx.Bones[i].ParentIndex < 0) queue.Enqueue(i);
            while (queue.Count > 0)
            {
                int i = queue.Dequeue();
                sorted[sortedCount++] = i;
                foreach (int c in children[i])
                {
                    depth[c] = depth[i]+1;
                    if (depth[c] > 512) throw new InvalidDataException("骨架层级过深");
                    queue.Enqueue(c);
                }
            }
            if (sortedCount != boneCount) throw new InvalidDataException("骨架存在环或父级越界，停止导出");
            var bind = new Matrix4x4[boneCount];
            var local = new Vector3[boneCount];
            var angles = new Vector3[boneCount];
            var rotations = new Quaternion[boneCount];
            for (int k = 0; k < boneCount; k++)
            {
                int i = sorted[k];
                var b = pmx.Bones[i];
                int p = b.ParentIndex;
                if (p < -1) throw new InvalidDataException($"父骨索引无效 {i}");
                var pos = b.Position * scale;
                if (flipZ) pos.z = -pos.z;
                boneWorldPos[i] = pos;
                rotations[i] = opts.AlignBones ? BoneFrame.Rotation(pmx.Bones,i,flipZ) : Quaternion.identity;
                bind[i] = Matrix4x4.TRS(pos, rotations[i], Vector3.one);
                Quaternion inv = p < 0 ? Quaternion.identity : Quaternion.Inverse(rotations[p]);
                local[i] = p < 0 ? pos : inv * (pos - boneWorldPos[p]);
                angles[i] = BoneFrame.XYZ(inv * rotations[i]);
            }

            var texBaseNames = opts.RelativeTextures ?? new string[pmx.Textures.Length];
            if (texBaseNames.Length != pmx.Textures.Length) throw new InvalidDataException("主贴图数量不一致");
            int textureCount = Array.FindAll(texBaseNames,t=>!string.IsNullOrWhiteSpace(t)).Length;

            int vCount = pmx.Positions.Length;

            using var sw = new FbxOutput(fbxPath, binary);

            sw.WriteLine("; FBX 7.4.0 project file");
            sw.WriteLine("; Generated by PMX2FBX Unity Plugin");
            sw.WriteLine();
            sw.WriteLine("FBXHeaderExtension:  {");
            sw.WriteLine("\tFBXHeaderVersion: 1003");
            sw.WriteLine("\tFBXVersion: 7400");
            sw.WriteLine("\tCreationTimeStamp:  {");
            sw.WriteLine("\t\tVersion: 1000\n\t\tYear: 1970\n\t\tMonth: 1\n\t\tDay: 1");
            sw.WriteLine("\t\tHour: 10\n\t\tMinute: 0\n\t\tSecond: 0\n\t\tMillisecond: 0");
            sw.WriteLine("\t}");
            sw.WriteLine($"\tCreator: \"PMX2FBX Unity Plugin\"");
            sw.WriteLine("}");
            sw.WriteLine();

            sw.WriteLine("GlobalSettings:  {");
            sw.WriteLine("\tVersion: 1000");
            sw.WriteLine("\tProperties70:  {");
            sw.WriteLine("\t\tP: \"UpAxis\", \"int\", \"Integer\", \"\",1");
            sw.WriteLine("\t\tP: \"UpAxisSign\", \"int\", \"Integer\", \"\",1");
            sw.WriteLine("\t\tP: \"FrontAxis\", \"int\", \"Integer\", \"\",2");
            sw.WriteLine("\t\tP: \"FrontAxisSign\", \"int\", \"Integer\", \"\",1");
            sw.WriteLine("\t\tP: \"CoordAxis\", \"int\", \"Integer\", \"\",0");
            sw.WriteLine("\t\tP: \"CoordAxisSign\", \"int\", \"Integer\", \"\",1");
            sw.WriteLine("\t\tP: \"UnitScaleFactor\", \"double\", \"Number\", \"\",100");
            sw.WriteLine("\t\tP: \"OriginalUnitScaleFactor\", \"double\", \"Number\", \"\",100");
            sw.WriteLine("\t}");
            sw.WriteLine("}");
            sw.WriteLine();

            int deformerCount = (opts.WriteSkeleton ? boneCount + 1 : 0) +
                                (vmorphs.Count > 0 ? vmorphs.Count + 1 : 0);
            sw.WriteLine("Definitions:  {");
            sw.WriteLine("\tVersion: 100");
            sw.WriteLine($"\tObjectType: \"GlobalSettings\" {{\n\t\tCount: 1\n\t}}");
            sw.WriteLine($"\tObjectType: \"Model\" {{\n\t\tCount: {(opts.WriteSkeleton ? boneCount + 1 : 0) + 1}\n\t}}");
            if (opts.WriteSkeleton)
                sw.WriteLine($"\tObjectType: \"NodeAttribute\" {{\n\t\tCount: {boneCount}\n\t}}");
            int shapeCount = vmorphs.Count;
            sw.WriteLine($"\tObjectType: \"Geometry\" {{\n\t\tCount: {1 + shapeCount}\n\t}}");
            sw.WriteLine($"\tObjectType: \"Material\" {{\n\t\tCount: {materials.Count}\n\t}}");
            sw.WriteLine($"\tObjectType: \"Texture\" {{\n\t\tCount: {textureCount}\n\t}}");
            sw.WriteLine($"\tObjectType: \"Video\" {{\n\t\tCount: {textureCount}\n\t}}");
            sw.WriteLine($"\tObjectType: \"Deformer\" {{\n\t\tCount: {deformerCount}\n\t}}");
            if (opts.WriteSkeleton)
                sw.WriteLine("\tObjectType: \"Pose\" {\n\t\tCount: 1\n\t}");
            sw.WriteLine("}");
            sw.WriteLine();

            sw.WriteLine("Objects:  {");

            // ── 网格 ──
            sw.WriteLine($"\tGeometry: {geomId}, \"Geometry::\", \"Mesh\" {{");

            int triCount = pmx.Faces.Length / 3;
            int Winding(int i) => !flipZ || i % 3 == 0 ? i : i % 3 == 1 ? i + 1 : i - 1;
            int Corner(int i) => pmx.Faces[Winding(i)];
            float Axis(int i) => flipZ && i % 3 == 2 ? -1f : 1f;

            sw.Reals("Vertices",vCount*3,i=>pmx.Positions[i/3][i%3] * scale * Axis(i));
            sw.Ints("PolygonVertexIndex",pmx.Faces.Length,i=>i % 3 == 2 ? ~Corner(i) : Corner(i));

            sw.WriteLine("\t\tLayerElementNormal: 0 {");
            sw.WriteLine("\t\t\tVersion: 101\n\t\t\tName: \"\"");
            sw.WriteLine("\t\t\tMappingInformationType: \"ByPolygonVertex\"");
            sw.WriteLine("\t\t\tReferenceInformationType: \"IndexToDirect\"");
            sw.Reals("Normals",vCount*3,i=>pmx.Normals[i/3][i%3] * Axis(i));
            sw.Ints("NormalsIndex",pmx.Faces.Length,Corner);
            sw.WriteLine("\t\t}");

            sw.WriteLine("\t\tLayerElementUV: 0 {");
            sw.WriteLine("\t\t\tVersion: 101\n\t\t\tName: \"UVMap\"");
            sw.WriteLine("\t\t\tMappingInformationType: \"ByPolygonVertex\"");
            sw.WriteLine("\t\t\tReferenceInformationType: \"IndexToDirect\"");
            sw.Reals("UV",vCount*2,i=>(i&1)==0 ? pmx.UVs[i/2].x : 1f-pmx.UVs[i/2].y);
            sw.Ints("UVIndex",pmx.Faces.Length,Corner);
            sw.WriteLine("\t\t}");

            int slot = 0;
            int MaterialAt(int triangle)
            {
                while (slot < pmx.Materials.Length &&
                       triangle*3 >= pmx.Materials[slot].FaceOffset + pmx.Materials[slot].FaceCount) slot++;
                if (slot == pmx.Materials.Length) throw new InvalidDataException("材质面数不完整");
                return materials.SlotByPart[slot];
            }
            sw.WriteLine("\t\tLayerElementMaterial: 0 {");
            sw.WriteLine("\t\t\tVersion: 101\n\t\t\tName: \"\"");
            sw.WriteLine("\t\t\tMappingInformationType: \"ByPolygon\"");
            sw.WriteLine("\t\t\tReferenceInformationType: \"IndexToDirect\"");
            sw.Ints("Materials",triCount,MaterialAt);
            sw.WriteLine("\t\t}");

            sw.WriteLine("\t\tLayer: 0 {\n\t\t\tVersion: 100");
            sw.WriteLine("\t\t\tLayerElement:  {\n\t\t\t\tType: \"LayerElementNormal\"\n\t\t\t\tTypedIndex: 0\n\t\t\t}");
            sw.WriteLine("\t\t\tLayerElement:  {\n\t\t\t\tType: \"LayerElementUV\"\n\t\t\t\tTypedIndex: 0\n\t\t\t}");
            sw.WriteLine("\t\t\tLayerElement:  {\n\t\t\t\tType: \"LayerElementMaterial\"\n\t\t\t\tTypedIndex: 0\n\t\t\t}");
            sw.WriteLine("\t\t}");
            sw.WriteLine("\t}"); // 几何体
            sw.WriteLine();

            // ── 网格模型 ──
            sw.WriteLine($"\tModel: {meshId}, \"Model::Body\", \"Mesh\" {{");
            sw.WriteLine("\t\tVersion: 232");
            sw.WriteLine("\t\tProperties70:  {");
            sw.WriteLine("\t\t\tP: \"Lcl Translation\", \"Lcl Translation\", \"\", \"A\",0,0,0");
            sw.WriteLine("\t\t\tP: \"Lcl Rotation\", \"Lcl Rotation\", \"\", \"A\",0,0,0");
            sw.WriteLine("\t\t\tP: \"Lcl Scaling\", \"Lcl Scaling\", \"\", \"A\",1,1,1");
            sw.WriteLine("\t\t\tP: \"RotationActive\", \"bool\", \"\", \"\",1");
            sw.WriteLine("\t\t\tP: \"InheritType\", \"enum\", \"\", \"\",1");
            sw.WriteLine("\t\t\tP: \"DefaultAttributeIndex\", \"int\", \"Integer\", \"\",0");
            sw.WriteLine("\t\t}");
            sw.WriteLine("\t\tShading: Y\n\t\tCulling: \"CullingOff\"");
            sw.WriteLine("\t}");
            sw.WriteLine();

            if (opts.WriteSkeleton)
            {
                sw.WriteLine($"\tModel: {rootId}, \"Model::RootNode\", \"Null\" {{");
                WriteLimbProps(sw, 0, 0, 0);
                sw.WriteLine("\t}");
                sw.WriteLine();

                // 骨骼
                for (int k = 0; k < boneCount; k++)
                {
                    int i = sorted[k];
                    var b = pmx.Bones[i];
                    Vector3 localOff = local[i];
                    float lx = localOff.x, ly = localOff.y, lz = localOff.z;
                    string bn = plan.Names[i];
                    sw.WriteLine($"\tNodeAttribute: {attributeIds[i]}, \"NodeAttribute::{Esc(bn)}\", \"LimbNode\" {{");
                    sw.WriteLine("\t\tTypeFlags: \"Skeleton\"\n\t}");
                    sw.WriteLine($"\tModel: {boneIds[i]}, \"Model::{Esc(bn)}\", \"LimbNode\" {{");
                    sw.WriteLine("\t\tVersion: 232");
                    sw.WriteLine("\t\tProperties70:  {");
                    sw.WriteLine($"\t\t\tP: \"Lcl Translation\", \"Lcl Translation\", \"\", \"A\",{F(lx)},{F(ly)},{F(lz)}");
                    sw.WriteLine($"\t\t\tP: \"Lcl Rotation\", \"Lcl Rotation\", \"\", \"A\",{F(angles[i].x)},{F(angles[i].y)},{F(angles[i].z)}");
                    sw.WriteLine("\t\t\tP: \"Lcl Scaling\", \"Lcl Scaling\", \"\", \"A\",1,1,1");
                    sw.WriteLine("\t\t\tP: \"RotationActive\", \"bool\", \"\", \"\",1");
                    sw.WriteLine("\t\t\tP: \"InheritType\", \"enum\", \"\", \"\",1");
                    sw.WriteLine("\t\t\tP: \"DefaultAttributeIndex\", \"int\", \"Integer\", \"\",0");
                    sw.WriteLine("\t\t\tP: \"filmboxTypeID\", \"short\", \"\", \"\",14");
                    sw.WriteLine("\t\t}");
                    sw.WriteLine("\t\tShading: Y\n\t\tCulling: \"CullingOff\"");
                    sw.WriteLine("\t}");
                    sw.WriteLine();
                }
            }

            opts.MaterialNames=materials.Names(pmx.Materials,lang);
            // ── 材质 ──
            for (int i = 0; i < materials.Count; i++)
            {
                var m = pmx.Materials[materials.FirstPart[i]];
                string mn = opts.MaterialNames[i];
                sw.WriteLine($"\tMaterial: {matIds[i]}, \"Material::{Esc(mn)}\", \"\" {{");
                sw.WriteLine("\t\tVersion: 102\n\t\tShadingModel: \"phong\"\n\t\tMultiLayer: 0");
                sw.WriteLine("\t\tProperties70:  {");
                sw.WriteLine($"\t\t\tP: \"AmbientColor\", \"ColorRGB\", \"Color\", \"\",{F(m.Ambient.r)},{F(m.Ambient.g)},{F(m.Ambient.b)}");
                sw.WriteLine($"\t\t\tP: \"DiffuseColor\", \"ColorRGB\", \"Color\", \"\",{F(m.Diffuse.r)},{F(m.Diffuse.g)},{F(m.Diffuse.b)}");
                sw.WriteLine($"\t\t\tP: \"DiffuseFactor\", \"double\", \"Number\", \"\",1.0");
                sw.WriteLine($"\t\t\tP: \"SpecularColor\", \"ColorRGB\", \"Color\", \"\",{F(m.Specular.r)},{F(m.Specular.g)},{F(m.Specular.b)}");
                sw.WriteLine($"\t\t\tP: \"Shininess\", \"double\", \"Number\", \"\",{F(m.SpecularPower)}");
                sw.WriteLine($"\t\t\tP: \"Opacity\", \"double\", \"Number\", \"\",{F(m.Diffuse.a)}");
                sw.WriteLine("\t\t}");
                sw.WriteLine("\t}");
                sw.WriteLine();
            }

            // ── 贴图 ──
            for (int i = 0; i < pmx.Textures.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(texBaseNames[i])) continue;
                string fname = Esc(texBaseNames[i]);
                sw.WriteLine($"\tVideo: {vidIds[i]}, \"Video::{fname}\", \"Clip\" {{");
                sw.WriteLine("\t\tType: \"Clip\"");
                sw.WriteLine("\t\tProperties70:  {");
                sw.WriteLine($"\t\t\tP: \"Path\", \"KString\", \"XRefUrl\", \"\",\"./{fname}\"");
                sw.WriteLine("\t\t}");
                sw.WriteLine($"\t\tUseMipMap: 0");
                sw.WriteLine($"\t\tFilename: \"./{fname}\"");
                sw.WriteLine($"\t\tRelativeFilename: \"./{fname}\"");
                sw.WriteLine("\t}");
                sw.WriteLine();

                sw.WriteLine($"\tTexture: {texIds[i]}, \"Texture::{fname}\", \"\" {{");
                sw.WriteLine("\t\tType: \"TextureVideoClip\"\n\t\tVersion: 202");
                sw.WriteLine($"\t\tTextureName: \"Texture::{fname}\"");
                sw.WriteLine("\t\tProperties70:  {");
                sw.WriteLine("\t\t\tP: \"CurrentTextureBlendMode\", \"enum\", \"\", \"\",0");
                sw.WriteLine("\t\t\tP: \"UVSet\", \"KString\", \"\", \"\",\"UVMap\"");
                sw.WriteLine("\t\t\tP: \"UseMaterial\", \"bool\", \"\", \"\",1");
                sw.WriteLine("\t\t}");
                sw.WriteLine($"\t\tMedia: \"Video::{fname}\"");
                sw.WriteLine($"\t\tFileName: \"./{fname}\"");
                sw.WriteLine($"\t\tRelativeFilename: \"./{fname}\"");
                sw.WriteLine("\t\tModelUVTranslation: 0,0\n\t\tModelUVScaling: 1,1");
                sw.WriteLine("\t\tTexture_Alpha_Source: \"None\"\n\t\tCropping: 0,0,0,0");
                sw.WriteLine("\t}");
                sw.WriteLine();
            }

            // ── 骨骼蒙皮 ──
            if (opts.WriteSkeleton)
            {
                sw.WriteLine($"\tDeformer: {skinId}, \"Deformer::\", \"Skin\" {{");
                sw.WriteLine("\t\tVersion: 101\n\t\tLink_DeformAcuracy: 50");
                sw.WriteLine("\t}");
                sw.WriteLine();

                for (int bi = 0; bi < boneCount; bi++)
                {
                    var vidxList = plan.Skins[bi].Vertices;
                    var wList = plan.Skins[bi].Weights;
                    string cn = plan.Names[bi];
                    sw.WriteLine($"\tDeformer: {clusterIds[bi]}, \"SubDeformer::{Esc(cn)}\", \"Cluster\" {{");
                    sw.WriteLine("\t\tVersion: 100\n\t\tUserData: \"\", \"\"");
                    if (vidxList.Count > 0)
                    {
                        sw.Ints("Indexes",vidxList.Count,i=>vidxList[i]);
                        sw.Reals("Weights",wList.Count,i=>wList[i]);
                    }
                    var link = bind[bi];
                    var inverse = link.inverse;
                    sw.Reals("Transform",16,i=>inverse[i]);
                    sw.Reals("TransformLink",16,i=>link[i]);
                    sw.WriteLine("\t}");
                }

                // 绑定姿势
                sw.WriteLine($"\tPose: {poseId}, \"Pose::BindPose\", \"BindPose\" {{");
                sw.WriteLine($"\t\tType: \"BindPose\"\n\t\tVersion: 100\n\t\tNbPoseNodes: {boneCount + 1}");
                sw.WriteLine($"\t\tPoseNode:  {{\n\t\t\tNode: {meshId}");
                sw.Reals("Matrix",16,i=>i%5==0 ? 1f : 0f);
                sw.WriteLine("\t\t}");
                for (int bi = 0; bi < boneCount; bi++)
                {
                    sw.WriteLine($"\t\tPoseNode:  {{\n\t\t\tNode: {boneIds[bi]}");
                    sw.Reals("Matrix",16,i=>bind[bi][i]);
                    sw.WriteLine("\t\t}");
                }
                sw.WriteLine("\t}");
                sw.WriteLine();
            }

            // ── BlendShape ──
            if (vmorphs.Count > 0)
            {
                sw.WriteLine($"\tDeformer: {bsDefId}, \"Deformer::\", \"BlendShape\" {{\n\t\tVersion: 100\n\t}}");
                sw.WriteLine();

                var shapeNames = new RigPlan.NamesInUse();
                // Reserve canonical names even under bilingual naming or a PMX alias collision.
                if (opts.VisemeNames!=null)
                    foreach (string name in opts.VisemeNames.Values) shapeNames.Add(name,name);
                for (int mi = 0; mi < vmorphs.Count; mi++)
                {
                    var mo = vmorphs[mi];
                    if (opts.VisemeNames==null || !opts.VisemeNames.TryGetValue(mo,out var mn))
                    {
                        string raw = mi == blankIndex ? mo.NameJP : ChooseName(mo.NameEN ?? "", mo.NameJP ?? "", lang);
                        mn = shapeNames.Add(raw,$"Morph{mi}");
                    }

                    foreach (var alias in new[] {mo.NameJP,mo.NameEN})
                    {
                        if (string.IsNullOrWhiteSpace(alias)) continue;
                        string key=RigPlan.Key(alias);
                        opts.ShapeAliases[key] = opts.ShapeAliases.TryGetValue(key,out var other) && other != mn ? null : mn;
                    }
                    var offsets = new List<PMXVertexOffset>(mo.Offsets.Length);
                    foreach (var off in mo.Offsets)
                    {
                        if ((uint)off.VertexIndex >= vCount) throw new InvalidDataException("表情顶点索引越界");
                        if (off.Offset.sqrMagnitude > 0f) offsets.Add(off);
                    }
                    // A sparse entry with zero displacement survives Unity's importer.
                    if (offsets.Count == 0 && vCount > 0)
                        offsets.Add(new PMXVertexOffset{VertexIndex=pmx.Faces.Length>0 ? pmx.Faces[0] : 0});
                    sw.WriteLine($"\tGeometry: {bsShapeIds[mi]}, \"Geometry::{Esc(mn)}\", \"Shape\" {{");
                    sw.WriteLine("\t\tVersion: 100");
                    sw.Ints("Indexes",offsets.Count,i=>offsets[i].VertexIndex);
                    sw.Reals("Vertices",offsets.Count*3,i=>offsets[i/3].Offset[i%3]*scale*Axis(i));
                    sw.Reals("Normals",offsets.Count*3,i=>0f);
                    sw.WriteLine("\t}");
                    sw.WriteLine();

                    sw.WriteLine($"\tDeformer: {bsChanIds[mi]}, \"SubDeformer::{Esc(mn)}\", \"BlendShapeChannel\" {{");
                    sw.WriteLine("\t\tVersion: 100\n\t\tDeformPercent: 0");
                    sw.Reals("FullWeights",1,i=>100f);
                    sw.WriteLine("\t}");
                    sw.WriteLine();
                }
            }

            // ── 刚体 ──
            if (opts.WriteRigidBodies)
            {
                for (int i = 0; i < pmx.RigidBodies.Length; i++)
                {
                    var rb = pmx.RigidBodies[i];
                    string rn = ChooseName(rb.NameEN ?? "", rb.NameJP ?? "", lang);
                    if (string.IsNullOrWhiteSpace(rn)) rn = $"RB{i}";
                    sw.WriteLine($"\tModel: {rbIds[i]}, \"Model::RB_{Esc(rn)}\", \"Null\" {{");
                    WriteLimbProps(sw, 0, 0, 0);
                    sw.WriteLine("\t}");
                    sw.WriteLine();
                }
            }

            sw.WriteLine("}");
            sw.WriteLine();

            sw.WriteLine("Connections:  {");
            sw.WriteLine($"\tC: \"OO\",{geomId},{meshId}");
            sw.WriteLine($"\tC: \"OO\",{meshId},0");
            for (int i = 0; i < materials.Count; i++)
                sw.WriteLine($"\tC: \"OO\",{matIds[i]},{meshId}");
            for (int i = 0; i < materials.Count; i++)
            {
                int ti = pmx.Materials[materials.FirstPart[i]].TextureIndex;
                if (ti >= 0 && ti < pmx.Textures.Length && !string.IsNullOrWhiteSpace(texBaseNames[ti]))
                    sw.WriteLine($"\tC: \"OP\",{texIds[ti]},{matIds[i]},\"DiffuseColor\"");
            }
            for (int i = 0; i < pmx.Textures.Length; i++)
                if (!string.IsNullOrWhiteSpace(texBaseNames[i])) sw.WriteLine($"\tC: \"OO\",{vidIds[i]},{texIds[i]}");

            if (opts.WriteSkeleton)
            {
                sw.WriteLine($"\tC: \"OO\",{skinId},{geomId}");
                for (int bi = 0; bi < boneCount; bi++) sw.WriteLine($"\tC: \"OO\",{clusterIds[bi]},{skinId}");
                for (int bi = 0; bi < boneCount; bi++) sw.WriteLine($"\tC: \"OO\",{boneIds[bi]},{clusterIds[bi]}");
                sw.WriteLine($"\tC: \"OO\",{rootId},0");
                for (int bi = 0; bi < boneCount; bi++)
                {
                    int pi = pmx.Bones[bi].ParentIndex;
                    sw.WriteLine($"\tC: \"OO\",{attributeIds[bi]},{boneIds[bi]}");
                    long parentId = (pi >= 0 && pi < boneCount) ? boneIds[pi] : rootId;
                    sw.WriteLine($"\tC: \"OO\",{boneIds[bi]},{parentId}");
                }
            }

            if (vmorphs.Count > 0)
            {
                sw.WriteLine($"\tC: \"OO\",{bsDefId},{geomId}");
                for (int mi = 0; mi < vmorphs.Count; mi++)
                {
                    sw.WriteLine($"\tC: \"OO\",{bsChanIds[mi]},{bsDefId}");
                    sw.WriteLine($"\tC: \"OO\",{bsShapeIds[mi]},{bsChanIds[mi]}");
                }
            }

            if (opts.WriteRigidBodies)
            {
                for (int i = 0; i < pmx.RigidBodies.Length; i++)
                {
                    int bi2 = pmx.RigidBodies[i].BoneIndex;
                    long parentId = (opts.WriteSkeleton && bi2 >= 0 && bi2 < boneCount) ? boneIds[bi2] : 0L;
                    sw.WriteLine($"\tC: \"OO\",{rbIds[i]},{parentId}");
                }
            }

            sw.WriteLine("}");
            sw.Finish();
        }

        static string Esc(string s) => s?.Replace("\r"," ").Replace("\n"," ").Replace("\0","").Replace("\"", "'") ?? "";
        internal static string BoneName(PMXBone b, int lang) =>
            lang == 0 ? ((b.NameJP?.Trim().Length > 0 ? b.NameJP : b.NameEN) ?? "Bone")
          : lang == 1 ? ((b.NameEN?.Trim().Length > 0 ? b.NameEN : b.NameJP) ?? "Bone")
          : ((b.NameJP?.Trim().Length > 0 ? b.NameJP : b.NameEN) ?? "Bone") + " _ " +
            ((b.NameEN?.Trim().Length > 0 ? b.NameEN : b.NameJP) ?? "Bone");

        internal static string ChooseName(string en, string jp, int lang) =>
            lang == 0 ? ((jp?.Trim().Length > 0 ? jp : en) ?? "")
          : lang == 1 ? ((en?.Trim().Length > 0 ? en : jp) ?? "")
          : ((jp?.Trim().Length > 0 ? jp : en) ?? "") + " _ " +
            ((en?.Trim().Length > 0 ? en : jp) ?? "");

        static void WriteLimbProps(FbxOutput sw, float x, float y, float z)
        {
            sw.WriteLine("\t\tVersion: 232\n\t\tProperties70:  {");
            sw.WriteLine($"\t\t\tP: \"Lcl Translation\", \"Lcl Translation\", \"\", \"A\",{x},{y},{z}");
            sw.WriteLine("\t\t\tP: \"Lcl Rotation\", \"Lcl Rotation\", \"\", \"A\",0,0,0");
            sw.WriteLine("\t\t\tP: \"Lcl Scaling\", \"Lcl Scaling\", \"\", \"A\",1,1,1");
            sw.WriteLine("\t\t}\n\t\tShading: Y\n\t\tCulling: \"CullingOff\"");
        }
    }
}
