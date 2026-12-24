using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace PMX2FBX
{
    // The check, weight bars and exporter use the same model and the same rig plan.
    internal sealed class ModelScan
    {
        internal readonly string PathName;
        readonly long length;
        readonly DateTime modified;
        internal readonly PMXModel Model;
        internal readonly bool LooksHuman;
        internal readonly List<PMXMorph> Shapes;
        internal readonly int VertexShapes, BoneShapes, OtherShapes;
        internal int GroupShapes => Shapes.Count - VertexShapes;
        internal readonly int TextureCount, PlainSlots;
        internal readonly MaterialPlan ByTexture;
        internal readonly List<string> Missing = new List<string>();
        internal readonly VisemePlan Visemes;
        internal string[] Vowels => Visemes.Labels;
        internal readonly string Blink;
        internal RigPlan Plan { get; private set; }
        internal List<string> Required { get; private set; }
        internal string SkinError { get; private set; }
        int language = -1;
        LegChoice left, right;

        internal ModelScan(string file)
        {
            var source = new FileInfo(file);
            if (!source.Exists) throw new FileNotFoundException("找不到 PMX 文件");
            if (!string.Equals(source.Extension,".pmx",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("请使用 .pmx 文件");
            PathName = source.FullName;
            length = source.Length;
            modified = source.LastWriteTimeUtc;
            Model = PMXParser.Parse(PathName);
            if (Model.Positions.Length == 0 || Model.Faces.Length == 0)
                throw new InvalidDataException("模型没有可导出的三角面");

            var names = new HashSet<string>(Model.Bones.Select(b=>RigPlan.Key(b.NameJP)));
            LooksHuman = (names.Contains("上半身") && (names.Contains("頭") || names.Contains("左腕"))) ||
                         (names.Any(n=>n.StartsWith("左足",StringComparison.Ordinal)) &&
                          names.Any(n=>n.StartsWith("右足",StringComparison.Ordinal)));
            Shapes = MorphBuilder.Build(Model);
            VertexShapes = Model.Morphs.Count(m=>m.Type == 1);
            BoneShapes = Model.Morphs.Count(m=>m.Type == 2);
            OtherShapes = Model.Morphs.Length - Shapes.Count - BoneShapes;
            var aliases = new HashSet<string>(Shapes.SelectMany(m=>new[]{m.NameJP,m.NameEN})
                .Where(n=>!string.IsNullOrWhiteSpace(n)).Select(RigPlan.Key));
            string Find(IEnumerable<string> keys) => keys.FirstOrDefault(k=>aliases.Contains(RigPlan.Key(k)));
            Visemes=new VisemePlan(Shapes);
            Blink = Find(AvatarFace.BlinkAliases);
            var paths=TextureFiles.Sources(Model,PathName);
            ByTexture=new MaterialPlan(Model.Materials,paths);
            var refs = TextureFiles.Referenced(Model);
            for (int i=0; i<refs.Length; i++)
            {
                if (!refs[i]) continue;
                TextureCount++;
                if (paths[i]==null)
                    Missing.Add(string.IsNullOrWhiteSpace(Model.Textures[i]) ? "#"+i : Model.Textures[i]);
            }
            foreach (var m in Model.Materials)
            {
                if (m.FaceCount == 0) continue;
                if (m.TextureIndex == -1) PlainSlots++;
                else if ((uint)m.TextureIndex >= refs.Length)
                {
                    TextureCount++;
                    Missing.Add(m.NameJP+"  #"+m.TextureIndex);
                }
            }
            Select(0,LegChoice.Auto,LegChoice.Auto);
        }

        internal bool Current(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            var f = new FileInfo(path);
            return f.Exists && f.FullName == PathName && f.Length == length && f.LastWriteTimeUtc == modified;
        }

        internal void Select(int naming,LegChoice lhs,LegChoice rhs)
        {
            if (naming==language && left==lhs && right==rhs) return;
            language=naming; left=lhs; right=rhs;
            Plan=null; Required=new List<string>(); SkinError=null;
            if (Model.Bones.Length==0) return;
            try
            {
                Plan=new RigPlan(Model,naming,lhs,rhs);
                Required=PMXHumanoidMapper.MissingRequired(Plan);
            }
            catch (InvalidDataException error) { SkinError=error.Message; }
        }
    }
}
