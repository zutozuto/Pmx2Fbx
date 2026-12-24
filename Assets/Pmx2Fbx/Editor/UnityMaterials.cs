using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace PMX2FBX
{
    // Bind once per FBX material slot, following exactly the exporter's plan.
    internal static class UnityMaterials
    {
        internal static string Folder(string parent,string name)
        {
            var path=parent+"/"+name;
            if (AssetDatabase.IsValidFolder(path)) return path;
            if (Directory.Exists(path)) AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            else
            {
                string id=AssetDatabase.CreateFolder(parent,name);
                if (string.IsNullOrEmpty(id) || AssetDatabase.GUIDToAssetPath(id)!=path)
                    throw new IOException("无法创建目录 "+path);
            }
            if (!AssetDatabase.IsValidFolder(path)) throw new IOException("无法导入目录 "+path);
            return path;
        }

        internal static void EnsureFolder(string path)
        {
            string parent="Assets";
            var parts=path.Split('/');
            if (parts[0]!=parent) throw new ArgumentException("Assets");
            for (int i=1;i<parts.Length;i++) parent=Folder(parent,parts[i]);
        }

        internal static string FileLabel(string label)
        {
            var text=(label??"").ToCharArray();
            for (int i=0;i<text.Length;i++)
                if (char.IsControl(text[i]) || "<>:\"/\\|?*".IndexOf(text[i])>=0) text[i]='_';
            string name=new string(text).Trim(' ','.','~');
            if (name.Length > 60)
                name=name.Substring(0,char.IsHighSurrogate(name[59]) ? 59 : 60).TrimEnd(' ','.','~');
            if (string.IsNullOrWhiteSpace(name)) return "PMX";
            string stem=name.Split('.')[0].TrimEnd().ToUpperInvariant();
            if (stem=="CON" || stem=="AUX" || stem=="PRN" || stem=="NUL" || stem=="CVS" ||
                (stem.Length==4 && (stem.StartsWith("COM",StringComparison.Ordinal) ||
                 stem.StartsWith("LPT",StringComparison.Ordinal)) && char.IsDigit(stem[3])))
                name="_"+name;
            return name;
        }

        internal static void ImportTextures(string folder, string[] paths)
        {
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach (string relative in paths)
            {
                if (string.IsNullOrEmpty(relative) || !seen.Add(relative)) continue;
                string asset=folder+"/"+relative;
                if (!AssetDatabase.LoadAssetAtPath<Texture2D>(asset))
                    AssetDatabase.ImportAsset(asset,ImportAssetOptions.ForceSynchronousImport);
            }
        }

        enum Surface { Opaque, Cutout, Fade }

        // Never change a user's texture importer to make an image readable.
        // A sampled mask can distinguish an opaque RGBA atlas from a translucent overlay.
        static Surface Detect(Texture2D tex)
        {
            if (!tex) return Surface.Opaque;
            string asset=AssetDatabase.GetAssetPath(tex);
            var importer=AssetImporter.GetAtPath(asset) as TextureImporter;
            if (importer==null || !importer.DoesSourceTextureHaveAlpha()) return Surface.Opaque;
            Texture2D temp=null;
            try
            {
                Texture2D sample=tex;
                if (!tex.isReadable)
                {
                    var loader=Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")
                        ?.GetMethod("LoadImage",new[]{typeof(Texture2D),typeof(byte[]),typeof(bool)});
                    var ext=Path.GetExtension(asset);
                    if (loader==null || !ext.Equals(".png",StringComparison.OrdinalIgnoreCase)
                        || new FileInfo(asset).Length > 33554432) return Surface.Cutout;
                    importer.GetSourceTextureWidthAndHeight(out int width,out int height);
                    if ((long)width*height>16777216) return Surface.Cutout;
                    temp=new Texture2D(2,2,TextureFormat.RGBA32,false,true){hideFlags=HideFlags.HideAndDontSave};
                    if (!(bool)loader.Invoke(null,new object[]{temp,File.ReadAllBytes(asset),false})) return Surface.Cutout;
                    sample=temp;
                }
                float min=1f,max=0f;
                for (int y=0;y<48;y++) for (int x=0;x<48;x++)
                {
                    float alpha=sample.GetPixelBilinear((x+.5f)/48f,(y+.5f)/48f).a;
                    min=Mathf.Min(min,alpha); max=Mathf.Max(max,alpha);
                }
                if (max<.85f) return Surface.Fade;
                return min<.4f ? Surface.Cutout : Surface.Opaque;
            }
            catch (Exception) { return Surface.Cutout; }
            finally { if (temp) UnityEngine.Object.DestroyImmediate(temp); }
        }

        static void SetSurface(Material mat, Surface mode, bool doubleSided)
        {
            void Number(string key,float value) { if (mat.HasProperty(key)) mat.SetFloat(key,value); }
            void Keyword(string name,bool enabled)
            {
                if (enabled) mat.EnableKeyword(name);
                else mat.DisableKeyword(name);
            }
            bool cutout=mode==Surface.Cutout, transparent=mode==Surface.Fade;
            Number("_Glossiness",.12f);
            Number("_Smoothness",.12f);
            if (doubleSided) Number("_Cull",(int)CullMode.Off);
            if (mode==Surface.Opaque) return;
            // Built-in Standard and the common Lit surface controls. No external shader dependency.
            Number("_Mode",transparent ? 2 : 1);
            Number("_Surface",transparent ? 1 : 0);
            Number("_Blend",0);
            Number("_AlphaClip",cutout ? 1 : 0);
            Number("_Cutoff",.35f);
            Number("_SrcBlend",(int)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
            Number("_DstBlend",(int)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            Number("_ZWrite",transparent ? 0 : 1);
            Keyword("_ALPHATEST_ON",cutout);
            Keyword("_ALPHABLEND_ON",transparent);
            Keyword("_ALPHAPREMULTIPLY_ON",false);
            if (mat.HasProperty("_Surface")) Keyword("_SURFACE_TYPE_TRANSPARENT",transparent);
            mat.SetOverrideTag("RenderType",transparent ? "Transparent" : "TransparentCutout");
            mat.renderQueue=(int)(transparent ? RenderQueue.Transparent : RenderQueue.AlphaTest);
        }

        internal static int Bind(ModelImporter importer,string folder,PMXModel model,FBXWriterOptions options,
            Action<string> log, bool useAlpha)
        {
            string path=Folder(Folder(folder,"Materials"),FileLabel(Path.GetFileNameWithoutExtension(importer.assetPath)));
            var current=importer.GetExternalObjectMap();
            var modes=new Dictionary<Texture2D,Surface>();
            var pipeline=GraphicsSettings.currentRenderPipeline;
            var template=pipeline ? pipeline.defaultMaterial : null;
            Shader shader=template ? template.shader : Shader.Find("Standard");
            if (!shader) throw new InvalidOperationException("找不到当前渲染管线的默认材质");
            importer.materialImportMode=ModelImporterMaterialImportMode.ImportStandard;
            importer.materialLocation=ModelImporterMaterialLocation.InPrefab;
            importer.materialName=ModelImporterMaterialName.BasedOnMaterialName;
            importer.materialSearch=ModelImporterMaterialSearch.Local;
            int kept=0, missing=0, split=0;
            var used=new HashSet<Material>();
            var plan=options.Materials;
            for (int i=0;i<plan.Count;i++)
            {
                var data=model.Materials[plan.FirstPart[i]];
                string name=options.MaterialNames[i];
                var materialID=new AssetImporter.SourceAssetIdentifier(typeof(Material),name);
                current.TryGetValue(materialID,out var found);
                var previous=found as Material;
                if (previous && used.Add(previous))
                {
                    kept++;
                    continue;
                }
                string file=AssetDatabase.GenerateUniqueAssetPath($"{path}/{i+1:00}_{FileLabel(name)}.mat");
                var mat=previous ? new Material(previous) : template ? new Material(template) : new Material(shader);
                try
                {
                    mat.name=name;
                    if (previous)
                    {
                        // A legacy/manual remap may point multiple slots at the same asset.
                        // Split the duplicate using a copy, keeping custom shader properties.
                        AssetDatabase.CreateAsset(mat,file);
                        if (!AssetDatabase.Contains(mat)) throw new IOException("未能另存材质 "+file);
                        importer.AddRemap(materialID,mat);
                        split++;
                        continue;
                    }
                    Texture2D texture=null;
                    int ti=data.TextureIndex;
                    if ((uint)ti < options.RelativeTextures.Length && !string.IsNullOrEmpty(options.RelativeTextures[ti]))
                    {
                        texture=AssetDatabase.LoadAssetAtPath<Texture2D>(folder+"/"+options.RelativeTextures[ti]);
                        if (!texture) missing++;
                    }
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex",texture);
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap",texture);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color",data.Diffuse);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",data.Diffuse);
                    Surface surface=Surface.Opaque;
                    if (useAlpha && data.Diffuse.a < .999f) surface=Surface.Fade;
                    else if (useAlpha && texture && !modes.TryGetValue(texture,out surface))
                        modes.Add(texture,surface=Detect(texture));
                    SetSurface(mat,surface,(data.Flags&1)!=0);
                    AssetDatabase.CreateAsset(mat,file);
                    if (!AssetDatabase.Contains(mat)) throw new IOException("无法保存材质 "+file);
                    importer.AddRemap(materialID,mat);
                }
                finally { if (mat && !AssetDatabase.Contains(mat)) UnityEngine.Object.DestroyImmediate(mat); }
            }
            if (kept>0) log?.Invoke($"已保留 {kept} 个现有材质映射。需要重新生成时请选择新目录。");
            if (split>0) log?.Invoke($"已复制 {split} 份共用的旧材质，保留原有设置并分开编辑。");
            if (missing>0) log?.Invoke($"有 {missing} 个材质的贴图未能导入，请检查贴图格式。");
            return kept;
        }
    }
}
