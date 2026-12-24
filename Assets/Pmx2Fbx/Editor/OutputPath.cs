using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    internal static class OutputPath
    {
        static readonly StringComparison Comparison = Application.platform==RuntimePlatform.WindowsEditor
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        static readonly string Assets = Path.GetFullPath(Application.dataPath);
        static readonly string Project = Path.GetDirectoryName(Assets);

        internal static string Resolve(string text)
        {
            string p=(text??"").Trim();
            if (p.Length>=2 && ((p[0]=='"' && p[p.Length-1]=='"') || (p[0]=='\'' && p[p.Length-1]=='\'')))
                p=p.Substring(1,p.Length-2).Trim();
            p=p.Replace('\\',Path.DirectorySeparatorChar).Replace('/',Path.DirectorySeparatorChar);
            if (string.IsNullOrEmpty(p)) throw new ArgumentException("请输入输出目录");
            if (Path.DirectorySeparatorChar=='\\' && Path.IsPathRooted(p) &&
                !(p.StartsWith(@"\\") || (p.Length>=3 && p[1]==':' && p[2]=='\\')))
                throw new ArgumentException(@"请输入完整盘符路径，例如 D:\Models，或 Assets\Models");
            string result=Path.GetFullPath(Path.IsPathRooted(p)?p:Path.Combine(Project,p));
            if (result.Length>Path.GetPathRoot(result).Length) result=result.TrimEnd(Path.DirectorySeparatorChar);
            if (Path.DirectorySeparatorChar == '\\')
            {
                string tail = result.Substring(Path.GetPathRoot(result).Length);
                foreach (string part in tail.Split(Path.DirectorySeparatorChar))
                {
                    if (part.Length == 0) continue;
                    if (part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || part.TrimEnd(' ','.') != part)
                        throw new ArgumentException("输出路径有无效字符");
                }
            }
            if (File.Exists(result)) throw new ArgumentException("目标是文件，请选择目录");
            return result;
        }

        internal static string AssetPath(string path)
        {
            if (path.Equals(Assets,Comparison)) return "Assets";
            return path.StartsWith(Assets+Path.DirectorySeparatorChar,Comparison)
                ? "Assets/"+path.Substring(Assets.Length+1).Replace('\\','/') : null;
        }

        internal static string Draw(string text, GUIStyle buttonStyle, string label, string title)
        {
            EditorGUILayout.BeginHorizontal();
            text=EditorGUILayout.TextField(text,GUILayout.ExpandWidth(true),GUILayout.Height(21));
            Rect field=GUILayoutUtility.GetLastRect();
            Event e=Event.current;
            if ((e.type==EventType.DragUpdated || e.type==EventType.DragPerform) && field.Contains(e.mousePosition))
            {
                string folder=null;
                try
                {
                    if (DragAndDrop.paths.Length==1)
                    {
                        string candidate=Resolve(DragAndDrop.paths[0]);
                        if (Directory.Exists(candidate)) folder=candidate;
                    }
                }
                catch (Exception) { folder=null; }
                DragAndDrop.visualMode=folder==null ? DragAndDropVisualMode.Rejected : DragAndDropVisualMode.Copy;
                if (e.type==EventType.DragPerform && folder!=null)
                {
                    DragAndDrop.AcceptDrag();
                    GUI.FocusControl(null);
                    text=AssetPath(folder)??folder;
                }
                e.Use();
            }
            if (GUILayout.Button(label,buttonStyle,GUILayout.Width(80),GUILayout.Height(21)))
            {
                string start=Assets;
                try { var path=Resolve(text); if (Directory.Exists(path)) start=path; }
                catch (Exception) { start=Assets; }
                string selected=EditorUtility.OpenFolderPanel(title,start,"");
                if (!string.IsNullOrEmpty(selected))
                {
                    GUI.FocusControl(null);
                    string full=Resolve(selected);
                    text=AssetPath(full)??full;
                }
            }
            EditorGUILayout.EndHorizontal();
            return text;
        }
    }
}
