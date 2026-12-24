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
            => SaveChecked(pmx,target,options,binary,shape,filter,overwrite,null);

        internal static string SaveChecked(PMXModel pmx,string target,FBXWriterOptions options,bool binary,
            string shape,string filter,bool overwrite,Action readyToCommit)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(target));
            Directory.CreateDirectory(directory);
            string token = Guid.NewGuid().ToString("N");
            string src = Path.Combine(directory,"."+token+".fbx");
            try
            {
                if (!string.IsNullOrWhiteSpace(shape) && !string.IsNullOrWhiteSpace(filter) && !string.Equals(filter.Trim(),"Body",StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("当前导出网格名为 Body，请修改形态键目标或留空。");
                FBXWriter.WriteFile(pmx,src,options,shape,binary);
                string ready=src;
                if (new FileInfo(ready).Length<100) throw new IOException("FBX 输出为空");
                if (binary)
                {
                    using var reader=new BinaryReader(File.OpenRead(ready));
                    if (System.Text.Encoding.ASCII.GetString(reader.ReadBytes(18))!="Kaydara FBX Binary")
                        throw new IOException("FBX 二进制头验证失败");
                }
                readyToCommit?.Invoke();
                if (overwrite && File.Exists(target))
                {
                    if ((File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0)
                        throw new IOException("不允许覆盖链接文件。");
                    string backup=Path.Combine(directory,"."+Path.GetFileName(target)+"."+token+".backup~");
                    if (File.Exists(target+".meta")) File.Copy(target+".meta",backup+".meta~");
                    File.Replace(ready,target,backup);
                    return backup;
                }
                File.Move(ready,target);
                return null;
            }
            finally
            {
                if (File.Exists(src)) File.Delete(src);
            }
        }
    }
}
