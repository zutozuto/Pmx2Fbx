using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    public static class AvatarChecks
    {
        const string DefaultSilence = "vrc.v_sil";
        internal static string Configure(Component descriptor, string silence)
            => AvatarFace.Setup(descriptor,silence,null,new FaceSettings());

        [MenuItem("PMX2FBX/检查选中模型的缩放与静音口型")]
        static void Show()
        {
            var root=Selection.activeGameObject;
            if (root==null)
            {
                EditorUtility.DisplayDialog("PMX2FBX","请选择 FBX、Prefab 或场景中的角色根节点。","确定");
                return;
            }
            string result=Report(root);
            Debug.Log(result,root);
            EditorUtility.DisplayDialog("PMX2FBX",result,"确定");
        }

        [MenuItem("PMX2FBX/选中 FBX 的表情沿用基础法线")]
        static void FixNormals()
        {
            var imp=AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(Selection.activeObject)) as ModelImporter;
            if (imp==null || !imp.assetPath.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase))
            {
                EditorUtility.DisplayDialog("PMX2FBX","请在 Project 中选择 FBX 文件。","确定");
                return;
            }
            if (!EditorUtility.DisplayDialog("PMX2FBX","将所选 FBX 的 Blend Shape Normals 设为 None，表情沿用基础法线。会重新导入，影响全部形态键。","应用","取消")) return;
            imp.importBlendShapeNormals=ModelImporterNormals.None;
            imp.SaveAndReimport();
        }

        internal static string Report(GameObject root,string silence=DefaultSilence)
        {
            var output=new StringBuilder(root.name);
            var meshes=root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (meshes.Length==0) return "未找到蒙皮网格";
            foreach (var r in meshes)
            {
                var mesh=r.sharedMesh;
                if (mesh==null) continue;
                float maxError=0;
                foreach(var b in r.bones)
                    if (b!=null) maxError=Mathf.Max(maxError,(b.lossyScale-Vector3.one).magnitude);
                var s=r.transform.lossyScale;
                output.Append($"\n{r.name}  网格局部尺寸 {mesh.bounds.size.ToString("F4")}\n世界缩放 {s.ToString("F4")}，骨骼 {r.bones.Length}");
                if ((s-Vector3.one).sqrMagnitude>1e-6f || maxError>0.001f)
                    output.Append("\n⚠ 检测到非单位缩放。请检查父物体和 FBX 导入器的 Scale Factor。");
                if (string.IsNullOrEmpty(silence)) continue;
                int index=mesh.GetBlendShapeIndex(silence);
                if (index<0) { output.Append("\n未找到 "+silence); continue; }
                var v=new Vector3[mesh.vertexCount];
                var n=new Vector3[v.Length];
                var t=new Vector3[v.Length];
                float pos=0,normal=0;
                for (int f=0;f<mesh.GetBlendShapeFrameCount(index);f++)
                {
                    mesh.GetBlendShapeFrameVertices(index,f,v,n,t);
                    for(int i=0;i<v.Length;i++)
                    {
                        pos=Mathf.Max(pos,v[i].sqrMagnitude);
                        normal=Mathf.Max(normal,n[i].sqrMagnitude);
                    }
                }
                output.Append($"\n{silence} 最大位移 {Mathf.Sqrt(pos):G4}，法线差 {Mathf.Sqrt(normal):G4}");
                if (normal>1e-8f && pos<1e-12f) output.Append("\n建议把 Blend Shape Normals 设为 None，沿用基础法线。");
            }
            return output.ToString();
        }
    }
}
