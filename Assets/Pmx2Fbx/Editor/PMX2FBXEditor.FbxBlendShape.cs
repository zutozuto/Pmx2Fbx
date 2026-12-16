using System;
using System.IO;
using UnityEngine;

namespace PMX2FBX
{
    public static class ExportFile
    {
        public static bool HasSDK => Type.GetType("Autodesk.Fbx.FbxManager, Autodesk.Fbx") != null;

        public static void Save(PMXModel pmx,string target,FBXWriterOptions options,bool binary,
            string shape=null,string filter=null,bool overwrite=false)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(target));
            Directory.CreateDirectory(directory);
            string token = Guid.NewGuid().ToString("N");
            string src = Path.Combine(directory,"."+token+".fbx");
            string dst = Path.Combine(directory,"."+token+".out.fbx");
            try
            {
                if (!string.IsNullOrWhiteSpace(shape) && !string.IsNullOrWhiteSpace(filter) && !string.Equals(filter.Trim(),"Body",StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("当前导出网格名为 Body，请修改形态键目标或留空。");
                FBXWriter.Write(pmx,src,options,shape);
                string ready=src;
                if (binary)
                {
                    Binary7400.Encode(src,dst);
                    ready=dst;
                }
                if (new FileInfo(ready).Length<100) throw new IOException("FBX 输出为空");
                if (binary)
                {
                    using var reader=new BinaryReader(File.OpenRead(ready));
                    if (System.Text.Encoding.ASCII.GetString(reader.ReadBytes(18))!="Kaydara FBX Binary")
                        throw new IOException("FBX 二进制头验证失败");
                }
                if (overwrite && File.Exists(target))
                    File.Replace(ready,target,Path.Combine(directory,"."+token+".backup~"));
                else File.Move(ready,target);
            }
            finally
            {
                if (File.Exists(src)) File.Delete(src);
                if (File.Exists(dst)) File.Delete(dst);
            }
        }
    }
}
