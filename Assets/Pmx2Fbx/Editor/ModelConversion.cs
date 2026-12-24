using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PMX2FBX
{
    internal enum TargetUse { Character, VRChat, Prop }

    [Serializable]
    internal sealed class ConvertSettings
    {
        public TargetUse Target;
        public string Directory="Assets/Models";
        public bool MergeByTexture;
        public bool Subfolder=true, Textures=true, Alpha=true, Binary=true, FixedNormals=true;
        public bool Prefab=true, Place=true, Skeleton=true, Shapes=true, Align=true, Flip=true;
        public bool Humanoid=true, TPose=true, Silence=true, BoneClips=true;
        public string SilenceName="vrc.v_sil";
        public LegChoice Left,Right;
        public int Naming;
        public FaceSettings Face=new FaceSettings();

        internal void Preset(TargetUse target)
        {
            Target=target;
            Skeleton=Shapes=Prefab=Textures=Alpha=Flip=Align=Binary=FixedNormals=TPose=BoneClips=true;
            Silence=Humanoid=target!=TargetUse.Prop;
            Left=Right=LegChoice.Auto;
            SilenceName="vrc.v_sil";
            Face=new FaceSettings();
        }

        internal string OutputFolder(string source)
        {
            string path=OutputPath.Resolve(Directory);
            return Subfolder && !string.IsNullOrEmpty(source)
                ? Path.Combine(path,UnityMaterials.FileLabel(Path.GetFileNameWithoutExtension(source))) : path;
        }

        internal bool WantsHuman => Target!=TargetUse.Prop && Skeleton && Humanoid;
        internal bool WantsVrc => Target==TargetUse.VRChat;
        internal bool GenerateVisemes => WantsVrc && Shapes && Face.vowels;
    }

    internal sealed class ConvertResult
    {
        internal string File, Asset, Prefab, Backup;
        internal int MaterialCount, MaterialSlots, Textured, ShapeCount, BoneCount, Matched;
        internal bool Human, Vrc, Placed;
        internal int VisemeCount=-1;
        internal string[] Clips=Array.Empty<string>();
        internal readonly List<string> Messages=new List<string>();
        internal readonly List<string> Notices=new List<string>();
        internal string Report => string.Join("\n",Messages);
        internal void Note(string line) { if (!string.IsNullOrEmpty(line)) Messages.Add(line); }
        internal void Warn(string line) { Notices.Add(line); Note(line); }
    }

    internal static class ModelConversion
    {
        internal static Type Descriptor => Type.GetType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor, VRCSDK3A");
        internal static string Destination(string source,ConvertSettings settings)
            => Path.Combine(settings.OutputFolder(source),UnityMaterials.FileLabel(Path.GetFileNameWithoutExtension(source))+".fbx");

        internal static string Available(string file)
        {
            string stem=Path.Combine(Path.GetDirectoryName(file),Path.GetFileNameWithoutExtension(file));
            string ext=Path.GetExtension(file);
            string name=file;
            for (int i=2;File.Exists(name)||Directory.Exists(name)||File.Exists(name+".meta");i++)
                name=stem+"_"+i+ext;
            return name;
        }

        internal static ConvertResult Run(ModelScan scan,ConvertSettings settings,bool replace,
            Action<int,float,bool> progress=null,ConvertResult report=null)
        {
            var result=report ?? new ConvertResult();
            var model=scan.Model;
            if (!scan.Current(scan.PathName)) throw new IOException("源 PMX 已更改，请重新检查。");
            scan.Select(settings.Naming,settings.Left,settings.Right);
            string folder=settings.OutputFolder(scan.PathName);
            string assetFolder=OutputPath.AssetPath(folder);
            string target=Destination(scan.PathName,settings);
            if (!replace) target=Available(target);
            result.File=target;
            result.Asset=OutputPath.AssetPath(target);
            bool skeleton=settings.Skeleton && model.Bones.Length>0;
            var plan=skeleton ? scan.Plan : null;
            if (skeleton && plan==null) throw new InvalidDataException(scan.SkinError);
            bool canMap=settings.WantsHuman && plan!=null && !plan.NeedsChoice && scan.Required.Count==0;
            if (settings.WantsVrc && (Descriptor==null || assetFolder==null || !settings.Prefab || !canMap))
                throw new InvalidOperationException("VRChat 需要 Avatars SDK、有效人形骨架和 Assets 下的预制体。");
            string silence=settings.GenerateVisemes ? VisemePlan.Name(0) : settings.Silence ? (settings.SilenceName??"").Trim() : null;
            if (silence!=null && !RigPlan.ValidName(silence))
                throw new ArgumentException("静音形态键名称无效。");

            result.Note($"{Path.GetFileName(scan.PathName)}   顶点 {model.Positions.Length:N0}   三角面 {model.Faces.Length/3:N0}");
            result.Note($"PMX   骨骼 {model.Bones.Length}   材质 {model.Materials.Length}   顶点表情 {scan.VertexShapes}   可展开组合 {scan.GroupShapes}");
            if (plan!=null && settings.WantsHuman && assetFolder!=null)
            {
                foreach (string line in plan.Messages) result.Note(line);
                if (plan.Left.NeedsReview || plan.Right.NeedsReview)
                    result.Warn("请检查两侧屈膝效果。手选骨链不会转移其他骨骼的权重。");
            }
            if (plan!=null && plan.MissingWeights>0) result.Warn($"{plan.MissingWeights} 个顶点无有效蒙皮。");
            if (scan.OtherShapes>0 && settings.Shapes) result.Note($"未导出 {scan.OtherShapes} 个不支持的表情。");

            progress?.Invoke(0,.08f,true);
            if (assetFolder!=null)
            {
                UnityMaterials.EnsureFolder(assetFolder);
                if (settings.Textures && scan.TextureCount>0) UnityMaterials.Folder(assetFolder,"Textures");
            }
            else Directory.CreateDirectory(folder);
            // Recheck sources once in case a texture changed since the window was opened.
            // The copy switch affects file output only, never the grouping decision.
            var sources=settings.Textures || settings.MergeByTexture ? TextureFiles.Sources(model,scan.PathName) : null;
            var materials=new MaterialPlan(model.Materials,settings.MergeByTexture ? sources : null);
            result.MaterialSlots=materials.Count;
            string materialMode=settings.MergeByTexture ? "合并同贴图" : "全部独立";
            result.Note($"材质模式   {materialMode}   {materials.PartCount} → {materials.Count} 个材质槽");
            if (materials.Conflicts>0)
                result.Warn($"{materials.Conflicts} 组同贴图材质的参数不同，已采用各组首个材质的设置。需要分别设置时请选择“全部独立”。");
            var options=new FBXWriterOptions
            {
                WriteSkeleton=skeleton, WriteMorphs=settings.Shapes, WriteRigidBodies=false,
                FlipZ=settings.Flip, AlignBones=settings.Align, Plan=plan, OutputDir=folder,
                Materials=materials,
                RelativeTextures=settings.Textures ? TextureFiles.CopyUsed(model,sources,materials,folder,result.Warn)
                                                    : new string[model.Textures.Length],
                BoneNameLang=settings.Naming, ExpandedMorphs=scan.Shapes
            };
            if (settings.GenerateVisemes) scan.Visemes.Apply(options,model.Faces[0],result);
            progress?.Invoke(1,.25f,true);
            result.Backup=ExportFile.SaveChecked(model,target,options,settings.Binary,silence,null,replace,
                ()=>progress?.Invoke(1,.42f,true));
            result.Note((settings.Binary ? "Binary FBX   " : "ASCII FBX   ")+target);
            if (result.Backup!=null) result.Note("原 FBX 备份   "+result.Backup);
            if (assetFolder==null)
            {
                result.Note("已导出到 Assets 外。未创建 Unity 资产。");
                return result;
            }
            try
            {
                progress?.Invoke(2,.46f,false);
                UnityMaterials.ImportTextures(assetFolder,options.RelativeTextures);
                AssetDatabase.ImportAsset(result.Asset,ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                var importer=AssetImporter.GetAtPath(result.Asset) as ModelImporter;
                if (importer==null) throw new IOException("未能导入 FBX，请检查输出目录。");
                importer.globalScale=1f;
                importer.useFileScale=true;
                importer.importBlendShapes=settings.Shapes || settings.Silence;
                importer.importBlendShapeNormals=settings.FixedNormals ? ModelImporterNormals.None : ModelImporterNormals.Import;
                importer.optimizeGameObjects=false;
                progress?.Invoke(3,.61f,false);
                UnityMaterials.Bind(importer,assetFolder,model,options,result.Warn,settings.Alpha);
                progress?.Invoke(4,.74f,false);
                if (canMap)
                {
                    importer.animationType=ModelImporterAnimationType.Human;
                    importer.avatarSetup=ModelImporterAvatarSetup.CreateFromThisModel;
                    result.Human=PMXHumanoidMapper.ApplyMapping(result.Asset,out string reason,out int hits,
                        out var missing,plan,settings.TPose,line=>
                        {
                            if (line.StartsWith("保留原 Rig",StringComparison.Ordinal)) result.Warn(line);
                            else result.Note(line);
                        });
                    if (result.Human)
                    {
                        result.Matched=hits;
                        result.Note($"Humanoid   {hits}/{PMXHumanoidMapper.RuleCount}   缺少可选骨骼 {missing.Count}");
                    }
                    else result.Warn("已回退到 Generic。"+reason);
                }
                else if (settings.WantsHuman)
                    result.Warn("无法自动生成人形骨架，保留原有骨架。"+string.Join(" / ",scan.Required));
                if (!result.Human)
                {
                    importer=(ModelImporter)AssetImporter.GetAtPath(result.Asset);
                    importer.animationType=skeleton ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
                    importer.avatarSetup=ModelImporterAvatarSetup.NoAvatar;
                    importer.SaveAndReimport();
                }

                var asset=AssetDatabase.LoadAssetAtPath<GameObject>(result.Asset);
                var renderer=asset ? asset.GetComponentInChildren<Renderer>(true) : null;
                var skinned=renderer as SkinnedMeshRenderer;
                var mesh=skinned ? skinned.sharedMesh : renderer ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
                if (!mesh || mesh.vertexCount==0 || mesh.subMeshCount==0) throw new IOException("FBX 导入后缺少有效网格。");
                result.ShapeCount=mesh.blendShapeCount;
                result.BoneCount=skinned ? skinned.bones.Length : 0;
                if (mesh.subMeshCount!=materials.Count || renderer.sharedMaterials.Length!=materials.Count)
                    result.Warn($"Unity 导入的子网格或材质槽数与 FBX 不一致。计划 {materials.Count}，实际子网格 {mesh.subMeshCount}，材质槽 {renderer.sharedMaterials.Length}。");
                result.MaterialSlots=renderer.sharedMaterials.Length;
                result.MaterialCount=renderer.sharedMaterials.Where(m=>m).Distinct().Count();
                result.Textured=renderer.sharedMaterials.Count(m=>m && m.mainTexture);
                result.Note($"Unity   独立材质 {result.MaterialCount}   使用主贴图的材质槽 {result.Textured}/{renderer.sharedMaterials.Length}   形态键 {result.ShapeCount}");
                if (skeleton && skinned)
                {
                    if (silence!=null && options.ShapeAliases.TryGetValue(RigPlan.Key(silence),out string actual) && actual!=null) silence=actual;
                    result.Note(AvatarChecks.Report(asset,silence));
                }
                progress?.Invoke(5,.9f,false);
                if (scan.BoneShapes>0 && settings.Shapes)
                {
                    if (settings.BoneClips && !result.Human && plan!=null)
                    {
                        result.Clips=BoneMorphClips.Save(asset,assetFolder,model,options,result.Warn);
                        foreach (var clip in result.Clips) result.Note("道具动画   "+clip);
                    }
                    else result.Note($"未导出 {scan.BoneShapes} 个骨骼表情。骨骼动画需要 Generic 骨架。");
                }
                if (settings.Prefab) CreatePrefab(asset,assetFolder,settings,options,result);
                return result;
            }
            catch
            {
                if (!string.IsNullOrEmpty(result.Backup) && File.Exists(result.Backup))
                {
                    try
                    {
                        File.Copy(result.Backup,target,true);
                        if (File.Exists(result.Backup+".meta~")) File.Copy(result.Backup+".meta~",target+".meta",true);
                        AssetDatabase.ImportAsset(result.Asset,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
                        result.Note("已恢复原 FBX。");
                    }
                    catch (Exception err) { result.Note("请从备份手动恢复原 FBX。"+err.Message); }
                }
                throw;
            }
        }

        static void CreatePrefab(GameObject asset,string folder,ConvertSettings settings,FBXWriterOptions options,ConvertResult result)
        {
            string directory=UnityMaterials.Folder(folder,"Prefabs");
            string path=AssetDatabase.GenerateUniqueAssetPath(directory+"/"+Path.GetFileNameWithoutExtension(result.Asset)+".prefab");
            var scene=EditorSceneManager.NewPreviewScene();
            GameObject prefab;
            try
            {
                var root=(GameObject)PrefabUtility.InstantiatePrefab(asset,scene);
                if (!root) throw new IOException("未能实例化模型。");
                root.name=asset.name;
                root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                root.transform.localScale=Vector3.one;
                if (settings.WantsVrc && result.Human)
                {
                    var component=root.AddComponent(Descriptor);
                    result.Note(AvatarFace.Setup(component,VisemePlan.Name(0),options,settings.Face,result));
                    result.Vrc=true;
                }
                else if (settings.WantsVrc) result.Warn("Avatar 校验失败，已跳过 VRChat 设置。");
                prefab=PrefabUtility.SaveAsPrefabAsset(root,path);
                if (!prefab) throw new IOException("保存预制体失败。");
                result.Prefab=path;
                result.Note("Prefab   "+path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
            if (!settings.Place) return;
            if (PrefabStageUtility.GetCurrentPrefabStage()!=null || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                result.Warn("当前处于预制体或播放模式，只保存预制体。");
                return;
            }
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab);
            if (!instance) { result.Warn("预制体已保存，未放入场景。"); return; }
            Undo.RegisterCreatedObjectUndo(instance,"PMX2FBX");
            result.Placed=true;
            Selection.activeGameObject=instance;
            SceneView.lastActiveSceneView?.FrameSelected();
        }
    }
}
