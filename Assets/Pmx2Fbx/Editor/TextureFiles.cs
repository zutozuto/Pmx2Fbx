using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text;

namespace PMX2FBX
{
    public static class TextureFiles
    {
        internal static readonly StringComparer PathComparer=Path.DirectorySeparatorChar=='\\'
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        static bool IsImage(string path, string ext)
        {
            using var f = File.OpenRead(path);
            if (f.Length < 18) return false;
            var bytes = new byte[18];
            if (f.Read(bytes,0,18) != 18) return false;
            switch (ext)
            {
                case ".png": return BitConverter.ToString(bytes,0,8)=="89-50-4E-47-0D-0A-1A-0A";
                case ".jpg": case ".jpeg": return bytes[0]==255 && bytes[1]==216 && bytes[2]==255;
                case ".bmp": return bytes[0]==66 && bytes[1]==77;
                case ".tga": return bytes[1]<=1 && new int[]{1,2,3,9,10,11}.Contains(bytes[2])
                    && new int[]{8,16,24,32}.Contains(bytes[16]);
                case ".dds": return Encoding.ASCII.GetString(bytes,0,4)=="DDS ";
                default: return false;
            }
        }
        static bool Link(string p) => (File.GetAttributes(p) & FileAttributes.ReparsePoint)!=0;

        static string Source(string root,string relative)
        {
            if (string.IsNullOrWhiteSpace(relative) || relative.StartsWith("/") || relative.Contains(":")) return null;
            string p=root;
            foreach (var part in relative.Split('/'))
            {
                if (part=="." || part.Length==0) continue;
                if (part==".." || part.TrimEnd(' ','.')!=part || part.IndexOfAny(Path.GetInvalidFileNameChars())>=0) return null;
                p=Path.Combine(p,part);
                if ((!File.Exists(p) && !Directory.Exists(p)) || Link(p)) return null;
            }
            return File.Exists(p) ? p : null;
        }

        internal static bool[] Referenced(PMXModel model)
        {
            var used = new bool[model.Textures.Length];
            foreach (var mat in model.Materials)
                if (mat.FaceCount > 0 && (uint)mat.TextureIndex < used.Length) used[mat.TextureIndex] = true;
            return used;
        }

        internal static string Find(string root, string value)
        {
            string relative = (value ?? "").Replace('\\','/');
            try
            {
                string src = Source(root,relative);
                if (src == null || !IsImage(src,Path.GetExtension(src).ToLowerInvariant())) return null;
                return src;
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
        }

        internal static string[] Sources(PMXModel model,string source)
        {
            string root=Path.GetDirectoryName(Path.GetFullPath(source));
            var paths=new string[model.Textures.Length];
            var referenced=Referenced(model);
            for (int i=0;i<paths.Length;i++)
                if (referenced[i]) paths[i]=Find(root,model.Textures[i]);
            return paths;
        }

        public static string[] Prepare(PMXModel m,string source,string output,bool copy,Action<string> warn)
            => copy ? CopyUsed(m,Sources(m,source),new MaterialPlan(m.Materials),output,warn)
                    : new string[m.Textures.Length];

        internal static string[] CopyUsed(PMXModel m,string[] sources,MaterialPlan plan,string output,Action<string> warn)
        {
            string folder=Path.Combine(output,"Textures");
            var paths=new string[m.Textures.Length];
            var referenced=new bool[paths.Length];
            foreach (int part in plan.FirstPart)
            {
                int id=m.Materials[part].TextureIndex;
                if ((uint)id<paths.Length) referenced[id]=true;
            }
            var existing=new Dictionary<string,string>(PathComparer);
            using var hash=SHA256.Create();
            for (int i=0;i<paths.Length;i++)
            {
                if (!referenced[i]) continue;
                string src=sources[i];
                if (src==null)
                {
                    warn?.Invoke($"未找到可用主贴图 #{i}  {m.Textures[i]}");
                    continue;
                }
                string ext=Path.GetExtension(src).ToLowerInvariant();
                if (existing.TryGetValue(src,out string cached))
                {
                    paths[i]=cached;
                    continue;
                }
                Directory.CreateDirectory(folder);
                if (Link(folder)) throw new IOException("不允许使用链接作为贴图输出目录");
                string digest;
                using(var f=File.OpenRead(src)) digest=BitConverter.ToString(hash.ComputeHash(f)).Replace("-","").Substring(0,16);
                string baseName=Path.GetFileNameWithoutExtension(src);
                if (baseName.Length>64) baseName="tex_"+i;
                baseName = RigPlan.Unique(baseName,new HashSet<string>(),"tex_"+i);
                if (baseName.StartsWith(".",StringComparison.Ordinal)) baseName = "tex_" + i;
                string name=baseName+"_"+digest+ext;
                string dest=Path.Combine(folder,name);
                if (File.Exists(dest))
                {
                    if (Link(dest)) throw new IOException("目标贴图为链接");
                    using var f=File.OpenRead(dest);
                    if (!BitConverter.ToString(hash.ComputeHash(f)).Replace("-","").StartsWith(digest,StringComparison.Ordinal))
                        throw new IOException("已有贴图被修改，已保留原文件 "+name);
                }
                else File.Copy(src,dest);
                paths[i]=existing[src]="Textures/"+name;
            }
            return paths;
        }
    }
}
