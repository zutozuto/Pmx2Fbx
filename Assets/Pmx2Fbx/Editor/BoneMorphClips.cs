using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    internal static class BoneMorphClips
    {
        // A PMX bone morph stores a change in the bone's original (parallel) frame.
        // Carry that delta into Unity's reconstructed parent frame. Never pose the asset.
        internal static string[] Save(GameObject asset, string folder, PMXModel model,
            FBXWriterOptions options, Action<string> warn)
        {
            var clips=new List<string>();
            if (options.Plan==null) return clips.ToArray();
            var bones=asset.GetComponentsInChildren<Transform>(true)
                .Where(t=>t!=asset.transform).GroupBy(t=>t.name)
                .Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First());
            string output=null;
            foreach (var morph in model.Morphs)
            {
                if (morph.Type!=2 || morph.BoneOffsets==null || morph.BoneOffsets.Length==0) continue;
                string name=FBXWriter.ChooseName(morph.NameEN,morph.NameJP,options.BoneNameLang);
                var clip=new AnimationClip {name=name, frameRate=30};
                try
                {
                    bool valid=true;
                    var bindings=new List<EditorCurveBinding>();
                    var curves=new List<AnimationCurve>();
                    foreach (var group in morph.BoneOffsets.GroupBy(x=>x.BoneIndex))
                    {
                        if (!bones.TryGetValue(options.Plan.Names[group.Key],out var bone) || !bone.parent)
                        {
                            valid=false;
                            break;
                        }
                        var offset=Vector3.zero;
                        var rotation=Quaternion.identity;
                        foreach (var entry in group)
                        {
                            offset+=entry.Translation;
                            rotation*=entry.Rotation;
                        }
                        // The FBX importer mirrors X. Our PMX conversion optionally mirrors Z.
                        float z=options.FlipZ ? -1f : 1f;
                        offset=Vector3.Scale(offset,new Vector3(-1,1,z))*(.08f*options.Scale);
                        var delta=new Quaternion(z*rotation.x,-z*rotation.y,-rotation.z,rotation.w);
                        var parent=Quaternion.Inverse(asset.transform.rotation)*bone.parent.rotation;
                        string path=AnimationUtility.CalculateTransformPath(bone,asset.transform);
                        void Add(string field,float from,float to)
                        {
                            bindings.Add(EditorCurveBinding.FloatCurve(path,typeof(Transform),field));
                            curves.Add(AnimationCurve.Linear(0,from,1,to));
                        }
                        if (offset.sqrMagnitude>1e-14f)
                        {
                            var p=bone.localPosition;
                            var target=p+Quaternion.Inverse(parent)*offset;
                            Add("m_LocalPosition.x",p.x,target.x);
                            Add("m_LocalPosition.y",p.y,target.y);
                            Add("m_LocalPosition.z",p.z,target.z);
                        }
                        if (delta.x*delta.x+delta.y*delta.y+delta.z*delta.z>1e-12f)
                        {
                            var q=bone.localRotation;
                            var end=(Quaternion.Inverse(parent)*delta*parent*q).normalized;
                            float sign=Quaternion.Dot(q,end)<0 ? -1 : 1;
                            Add("m_LocalRotation.x",q.x,end.x*sign);
                            Add("m_LocalRotation.y",q.y,end.y*sign);
                            Add("m_LocalRotation.z",q.z,end.z*sign);
                            Add("m_LocalRotation.w",q.w,end.w*sign);
                        }
                    }
                    if (!valid || curves.Count==0)
                    {
                        warn?.Invoke("已跳过缺骨或无位移的骨骼表情 "+name);
                        continue;
                    }
                    AnimationUtility.SetEditorCurves(clip,bindings.ToArray(),curves.ToArray());
                    clip.EnsureQuaternionContinuity();
                    output??=UnityMaterials.Folder(UnityMaterials.Folder(folder,"Animations"),
                        UnityMaterials.FileLabel(Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(asset))));
                    string filename=AssetDatabase.GenerateUniqueAssetPath(output+"/"+UnityMaterials.FileLabel(name)+".anim");
                    AssetDatabase.CreateAsset(clip,filename);
                    if (!AssetDatabase.Contains(clip)) throw new IOException("未能保存动画 "+filename);
                    clips.Add(filename);
                }
                finally
                {
                    if (clip && !AssetDatabase.Contains(clip)) UnityEngine.Object.DestroyImmediate(clip);
                }
            }
            return clips.ToArray();
        }
    }
}
