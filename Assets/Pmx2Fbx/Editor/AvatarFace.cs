using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    [Serializable]
    internal class FaceSettings
    {
        public bool viewpoint=true, vowels=true, eyes=true, blink=true;
        public float forwardCm=0.5f, up=10f, down=12f, left=15f, right=15f;
    }

    internal static class AvatarFace
    {
        internal static readonly string[] StandardVowels=VisemePlan.VowelSlots.Select(VisemePlan.Name).ToArray();
        internal static readonly string[] BlinkAliases={"まばたき","瞬き","瞬く","Blink","EyeBlink","EyesClosed","eye_close","BlinkBoth","眨眼","闭眼","まばたきA"};
        internal static readonly string[][] VowelAliases={
            new[]{"あ","ア","A","aa","mouth_a","口あ","口_A"},
            new[]{"い","イ","I","ih","mouth_i","口い","口_I"},
            new[]{"う","ウ","U","ou","mouth_u","口う","口_U"},
            new[]{"え","エ","E","mouth_e","口え","口_E"},
            new[]{"お","オ","O","oh","mouth_o","口お","口_O"}
        };

        internal static string Setup(Component descriptor, string silence, FBXWriterOptions export, FaceSettings settings, ConvertResult result=null)
        {
            if (settings == null) settings=new FaceSettings();
            var root=descriptor.transform;
            var log=new List<string>();
            using var so=new SerializedObject(descriptor);
            var face=root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .OrderByDescending(r=>r.sharedMesh?.blendShapeCount??-1).FirstOrDefault();
            var animator=root.GetComponent<Animator>();
            var all=root.GetComponentsInChildren<Transform>(true);
            Transform Find(HumanBodyBones id, params string[] names)
            {
                if (animator!=null && animator.isHuman && animator.avatar!=null && animator.avatar.isValid)
                {
                    var mapped=animator.GetBoneTransform(id);
                    if (mapped!=null) return mapped;
                }
                foreach (var name in names)
                {
                    string key=RigPlan.Key(name);
                    if (export?.Plan!=null && export.Plan.Aliases.TryGetValue(key,out var alias)) key=RigPlan.Key(alias);
                    var hits=all.Where(t=>RigPlan.Key(t.name)==key).Take(2).ToArray();
                    if (hits.Length==1) return hits[0];
                }
                return null;
            }

            var l=Find(HumanBodyBones.LeftEye,"左目","左眼","LeftEye","Eye.L","Eye_L");
            var r=Find(HumanBodyBones.RightEye,"右目","右眼","RightEye","Eye.R","Eye_R");
            bool pair=l!=null && r!=null && l!=r && !l.IsChildOf(r) && !r.IsChildOf(l);
            if (settings.viewpoint)
            {
                var view=so.FindProperty("ViewPosition");
                if (view!=null && pair)
                {
                    Vector3 a=root.InverseTransformPoint(l.position), b=root.InverseTransformPoint(r.position);
                    var mid=(a+b)*0.5f;
                    float front=EyeDepth(root,face,l,r,mid.z,Vector3.Distance(a,b));
                    mid.z=front+settings.forwardCm*0.01f;
                    view.vector3Value=mid;
                    log.Add("视角球 "+mid.ToString("F4")+" m");
                }
                else log.Add("缺少独立双眼或视点字段，保留原视角，请手动设置。");
            }

            Mesh mesh=face?.sharedMesh;
            string Shape(params string[] aliases)
            {
                if (!mesh) return null;
                foreach (var alias in aliases)
                {
                    if (string.IsNullOrWhiteSpace(alias)) continue;
                    string key=RigPlan.Key(alias);
                    if (export!=null && export.ShapeAliases.TryGetValue(key,out var actual) && actual!=null
                        && mesh.GetBlendShapeIndex(actual)>=0) return actual;
                    for (int i=0;i<mesh.blendShapeCount;i++)
                    {
                        string name=mesh.GetBlendShapeName(i);
                        if (RigPlan.Key(name)==key) return name;
                    }
                }
                return null;
            }

            bool useMouth=settings.vowels && (export==null || export.WriteMorphs);
            if (useMouth && result!=null) result.VisemeCount=0;
            if (useMouth && mesh!=null && mesh.blendShapeCount>0)
            {
                var keys=new string[VisemePlan.Slots.Length];
                if (export?.VisemeNames!=null)
                {
                    // Bind the names Unity actually imported, never a substitute vowel.
                    for (int i=0;i<keys.Length;i++)
                    {
                        string name=VisemePlan.Name(i);
                        if (export.VisemeNames.ContainsValue(name) && mesh.GetBlendShapeIndex(name)>=0) keys[i]=name;
                    }
                }
                else
                {
                    // A previously exported FBX can still be configured in place.
                    for (int i=0;i<keys.Length;i++) keys[i]=Shape(VisemePlan.Name(i));
                    keys[0]=Shape(silence)??keys[0]??Shape("sil","silence");
                    for (int i=0;i<5;i++) keys[VisemePlan.VowelSlots[i]]??=Shape(VowelAliases[i]);
                }
                bool hasSpeech=keys.Skip(1).Any(k=>k!=null && k!=keys[0]);
                var mode=so.FindProperty("lipSync");
                var renderer=so.FindProperty("VisemeSkinnedMesh");
                var slots=so.FindProperty("VisemeBlendShapes");
                int id=mode==null?-1:Array.IndexOf(mode.enumNames,"VisemeBlendShape");
                int hits=keys.Count(k=>k!=null);
                if (hasSpeech && id>=0 && renderer!=null && slots!=null && slots.isArray)
                {
                    mode.enumValueIndex=id;
                    renderer.objectReferenceValue=face;
                    slots.arraySize=keys.Length;
                    for(int i=0;i<keys.Length;i++) slots.GetArrayElementAtIndex(i).stringValue=keys[i]??"";
                    if (result!=null) result.VisemeCount=hits;
                    if (export?.VisemeNames!=null && hits!=export.VisemeNames.Count)
                        result?.Warn("部分口型未能导入 Unity，请检查 FBX 的 BlendShapes。");
                    log.Add($"口型 {hits}/15  "+string.Join("  ",Enumerable.Range(0,15)
                        .Where(i=>keys[i]!=null).Select(i=>VisemePlan.Slots[i]+"="+keys[i])));
                }
                else if (hasSpeech) result?.Warn("SDK 口型字段不兼容，未绑定口型。");
                else log.Add("没有可用的发音口型，跳过口型设置。");
            }
            else if (useMouth) log.Add("没有可用的形态键，跳过口型。");

            var enable=so.FindProperty("enableEyeLook");
            var eye=so.FindProperty("customEyeLookSettings");
            if (enable!=null && eye!=null)
            {
                if (settings.eyes && pair)
                {
                    var left=eye.FindPropertyRelative("leftEye");
                    var right=eye.FindPropertyRelative("rightEye");
                    if (left!=null && right!=null && WriteGaze(eye,root,l,r,settings))
                    {
                        left.objectReferenceValue=l;
                        right.objectReferenceValue=r;
                        enable.boolValue=true;
                        log.Add($"眼动 {l.name} / {r.name}，已保存两眼各自的直视姿势和四向旋转。");
                    }
                    else log.Add("SDK 眼动字段不兼容，跳过眼动。");
                }
                else if (settings.eyes) log.Add("未找到两根独立眼骨，跳过眼球旋转。");
                if (settings.blink && mesh!=null)
                {
                    string blink=Shape(BlinkAliases);
                    var type=eye.FindPropertyRelative("eyelidType");
                    var renderer=eye.FindPropertyRelative("eyelidsSkinnedMesh");
                    var ids=eye.FindPropertyRelative("eyelidsBlendshapes");
                    int mode=type==null?-1:Array.IndexOf(type.enumNames,"Blendshapes");
                    if (blink!=null && mode>=0 && ids!=null && ids.isArray && renderer!=null)
                    {
                        enable.boolValue=true;
                        type.enumValueIndex=mode;
                        renderer.objectReferenceValue=face;
                        ids.arraySize=3;
                        ids.GetArrayElementAtIndex(0).intValue=mesh.GetBlendShapeIndex(blink);
                        ids.GetArrayElementAtIndex(1).intValue=-1;
                        ids.GetArrayElementAtIndex(2).intValue=-1;
                        log.Add("眨眼 "+blink);
                    }
                    else log.Add("未找到双眼眨眼键或 SDK 字段，未使用单眼 Wink 代替。");
                }
            }
            else if (settings.blink || settings.eyes) log.Add("SDK 缺少 Eye Look 配置字段。");
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
            return string.Join("\n",log);
        }

        // Estimate front of the visible eyes from the skin, bounded by the eye spacing.
        // Unity's mesh CPU arrays can be accessed by editor scripts outside Play mode.
        internal static float EyeDepth(Transform root,SkinnedMeshRenderer face,Transform l,Transform r,float z,float width)
        {
            if (!face || !face.sharedMesh || Application.isPlaying || width<1e-5f) return z;
            var bones=face.bones;
            var mesh=face.sharedMesh;
            int a=Array.IndexOf(bones,l), b=Array.IndexOf(bones,r);
            if (a<0 || b<0) return z;
            var vertices=mesh.vertices;
            var skin=mesh.boneWeights;
            var toRoot=root.worldToLocalMatrix*face.localToWorldMatrix;
            var depths=new List<float>();
            bool Eye(int index,float weight) => weight>=0.25f && (index==a || index==b);
            for(int i=0;i<skin.Length && i<vertices.Length;i++)
            {
                BoneWeight w=skin[i];
                if (!Eye(w.boneIndex0,w.weight0) && !Eye(w.boneIndex1,w.weight1)
                    && !Eye(w.boneIndex2,w.weight2) && !Eye(w.boneIndex3,w.weight3)) continue;
                float d=toRoot.MultiplyPoint3x4(vertices[i]).z;
                if (d>=z && d<=z+width) depths.Add(d);
            }
            if (depths.Count<4) return z;
            depths.Sort();
            return depths[(int)((depths.Count-1)*.9f)];
        }

        static bool WriteGaze(SerializedProperty eye,Transform root,Transform left,Transform right,FaceSettings settings)
        {
            string[] labels={"Straight","Up","Down","Left","Right"};
            var states=labels.Select(s=>eye.FindPropertyRelative("eyesLooking"+s)).ToArray();
            if (states.Any(s=>s==null || s.FindPropertyRelative("linked")==null ||
                s.FindPropertyRelative("left")==null || s.FindPropertyRelative("right")==null)) return false;
            Quaternion[] offsets={Quaternion.identity,Quaternion.AngleAxis(-settings.up,root.right),
                Quaternion.AngleAxis(settings.down,root.right),Quaternion.AngleAxis(-settings.left,root.up),
                Quaternion.AngleAxis(settings.right,root.up)};
            for (int i=0;i<states.Length;i++)
            {
                Quaternion Local(Transform t) => i==0 ? t.localRotation :
                    Quaternion.Inverse(t.parent.rotation)*offsets[i]*t.rotation;
                states[i].FindPropertyRelative("linked").boolValue=false;
                states[i].FindPropertyRelative("left").quaternionValue=Local(left);
                states[i].FindPropertyRelative("right").quaternionValue=Local(right);
            }
            return true;
        }
    }
}
