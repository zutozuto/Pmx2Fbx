using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PMX2FBX
{
    // Operate on a temporary model instance only. The FBX bind pose must stay intact.
    internal static class RigTPose
    {
        static readonly Type Tool = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AvatarSetupTool");
        const BindingFlags Flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static object Call(string name, params object[] args)
        {
            var method=Tool?.GetMethods(Flags).FirstOrDefault(m=>m.Name==name &&
                m.GetParameters().Length==args.Length &&
                m.GetParameters().Select((p,i)=>p.ParameterType.IsInstanceOfType(args[i])).All(v=>v));
            if (method==null) throw new MissingMethodException("AvatarSetupTool."+name);
            return method.Invoke(null,args);
        }

        internal static bool Build(GameObject asset, ref HumanDescription desc, bool useSavedPose, out string status)
        {
            var scene=EditorSceneManager.NewPreviewScene();
            try
            {
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(asset,scene);
                var transforms=instance.GetComponentsInChildren<Transform>(true);
                var mapping=desc.human.ToDictionary(h=>h.humanName,h=>h.boneName);
                var byName=transforms.GroupBy(t=>t.name).ToDictionary(g=>g.Key,g=>g.ToArray());
                if (mapping.Values.Any(n=>!byName.TryGetValue(n,out var ts) || ts.Length!=1))
                    throw new InvalidOperationException("映射骨骼缺失或重名");
                if (useSavedPose)
                {
                    foreach (var b in desc.skeleton)
                        if (byName.TryGetValue(b.name,out var ts) && ts.Length==1)
                        {
                            ts[0].localPosition=b.position;
                            ts[0].localRotation=b.rotation;
                            ts[0].localScale=b.scale;
                        }
                }
                var bones=Call("GetHumanBones",mapping,transforms.ToDictionary(t=>t,t=>true));
                float before=(float)Call("GetPoseError",bones);
                for (int i=0;i<3 && !(bool)Call("IsPoseValid",bones);i++)
                    Call("MakePoseValid",bones);
                float after=(float)Call("GetPoseError",bones);
                if (!(bool)Call("IsPoseValid",bones))
                    throw new InvalidOperationException($"Unity 仍报告姿势误差 {after:F3}");
                desc.skeleton=(SkeletonBone[])Call("GetSkeletonBones",instance.transform);
                status=$"Rig T-Pose 校验通过，误差 {before:F3} → {after:F3}";
                return true;
            }
            catch (Exception ex)
            {
                status="保留原 Rig 姿势，未能强制 T-Pose。"+ex.GetBaseException().Message+
                    "。可在 Rig → Configure → Pose → Enforce T-Pose 手动处理。";
                return false;
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [MenuItem("PMX2FBX/对选中 FBX 的 Rig 强制 T-Pose")]
        static void ApplySelected()
        {
            string path=AssetDatabase.GetAssetPath(Selection.activeObject);
            if (!path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase) ||
                !(AssetImporter.GetAtPath(path) is ModelImporter importer) ||
                importer.animationType!=ModelImporterAnimationType.Human ||
                importer.avatarSetup!=ModelImporterAvatarSetup.CreateFromThisModel)
            {
                EditorUtility.DisplayDialog("T-Pose","请在 Project 选中已映射的 Humanoid FBX，并使用 Create From This Model。","确定");
                return;
            }
            if (!EditorUtility.DisplayDialog("T-Pose","将更新此 FBX 的 Humanoid 参考姿势并重导入。所有引用此 Avatar 的对象都会使用新姿势。","应用","取消")) return;
            EditorUtility.DisplayDialog("T-Pose",Apply(path),"确定");
        }

        internal static string Apply(string path)
        {
            var importer=(ModelImporter)AssetImporter.GetAtPath(path);
            var original=importer.humanDescription;
            var desc=original;
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!Build(asset, ref desc,true,out string message)) return message;
            Undo.RecordObject(importer,"Enforce Rig T-Pose");
            try
            {
                importer.humanDescription=desc;
                importer.SaveAndReimport();
                var avatar=AssetDatabase.LoadAssetAtPath<GameObject>(path)?.GetComponent<Animator>()?.avatar;
                if (avatar==null || !avatar.isValid || !avatar.isHuman) throw new InvalidOperationException("Avatar 无效");
                return message;
            }
            catch (Exception ex)
            {
                importer=(ModelImporter)AssetImporter.GetAtPath(path);
                importer.humanDescription=original;
                importer.SaveAndReimport();
                return "已恢复原姿势。"+ex.Message;
            }
        }
    }
}
