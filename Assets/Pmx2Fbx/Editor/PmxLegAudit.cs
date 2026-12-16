#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    // Read-only. Uses the host plugin's PMXParser. Open trusted files only.
    public sealed class PmxLegAudit : EditorWindow
    {
        [SerializeField] string report = "";
        Vector2 scroll;

        [MenuItem("PMX2FBX/腿骨权重诊断")]
        static void Open()
        {
            GetWindow<PmxLegAudit>("腿骨权重诊断").minSize = new Vector2(470, 340);
        }

        void OnGUI()
        {
            EditorGUILayout.HelpBox("仅打开可信 PMX。按日文骨名检查直接蒙皮，不修改文件、Avatar 或场景。", MessageType.Info);
            if (GUILayout.Button("选择 PMX"))
            {
                string path = EditorUtility.OpenFilePanel("选择 PMX", "", "pmx");
                if (!string.IsNullOrEmpty(path))
                {
                    try { report = Path.GetFileName(path) + "\n" + Analyze(PMXParser.Parse(path)); }
                    catch (Exception e) { report = "读取失败  " + e.Message; }
                    scroll = Vector2.zero;
                }
            }
            if (report.Length == 0) return;
            if (GUILayout.Button("复制报告")) EditorGUIUtility.systemCopyBuffer = report;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Label(report, EditorStyles.wordWrappedLabel);
            EditorGUILayout.EndScrollView();
        }

        static string Key(string s) => (s ?? "").Trim().Normalize(NormalizationForm.FormKC)
            .Replace("膝", "ひざ").Replace(" ", "").ToUpperInvariant();

        public static string Analyze(PMXModel m)
        {
            int n = m.Bones.Length;
            var weights = new double[n];
            var counts = new int[n];
            var last = new int[n];
            var names = new Dictionary<string, List<int>>();
            for (int i = 0; i < n; i++)
            {
                last[i] = -1;
                string k = Key(m.Bones[i].NameJP);
                if (!names.TryGetValue(k, out var list)) names[k] = list = new List<int>();
                list.Add(i);
            }
            int invalid = 0;
            for (int v = 0; v < m.Positions.Length; v++)
            {
                double sum = 0;
                bool bad = false;
                for (int j = 0; j < 4; j++)
                {
                    int slot = v * 4 + j, id = m.BoneIndices[slot];
                    float w = m.BoneWeights[slot];
                    if (w == 0) continue;
                    if (id < 0 || id >= n || !(w > 0 && w <= 1)) { bad = true; continue; }
                    sum += w;
                    weights[id] += w;
                    if (last[id] != v) { counts[id]++; last[id] = v; }
                }
                if (bad || Math.Abs(sum - 1) > 0.001) invalid++;
            }
            var sb = new StringBuilder();
            sb.AppendLine($"顶点 {m.Positions.Length}   骨骼 {n}   异常权重顶点 {invalid}");
            sb.AppendLine("每行显示 PMX 索引、正权重顶点数和权重总和。跨骨顶点可能重复。");
            bool Ancestor(int parent, int child)
            {
                bool found = false;
                for (int step = 0; step < n && child >= 0 && child < n; step++)
                {
                    child = m.Bones[child].ParentIndex;
                    if (child == parent) found = true;
                }
                return child == -1 && found;
            }
            foreach (string side in new[] {"左", "右"})
            {
                sb.AppendLine("\n" + side + "腿");
                var mass = new double[3];
                var valid = new bool[3];
                var segments = new int[3];
                bool ambiguous = false;
                string[] labels = {"普通链", "D 链", "EX 链"};
                string[] suffix = {"", "D", "EX"};
                for (int c = 0; c < 3; c++)
                {
                    var ids = new List<int>();
                    var rows = new StringBuilder();
                    foreach (string part in new[] {"足", "ひざ", "足首"})
                    {
                        string key = side + part + suffix[c];
                        if (!names.TryGetValue(key, out var matches)) continue;
                        if (matches.Count > 1) ambiguous = true;
                        else ids.Add(matches[0]);
                        foreach (int id in matches)
                        {
                            mass[c] += weights[id];
                            if (weights[id] > 0) segments[c]++;
                            rows.AppendLine($"    {m.Bones[id].NameJP}  #{id}    {counts[id]} 顶点    Σw {weights[id]:0.######}");
                        }
                    }
                    valid[c] = ids.Count == 3 && Ancestor(ids[0],ids[1]) && Ancestor(ids[1],ids[2]);
                    if (rows.Length > 0) sb.AppendLine(labels[c] + (valid[c] ? "  层级连续" : "  缺骨、重名或层级异常")).Append(rows);
                }
                int active = 0, choice = -1;
                for (int c = 0; c < 3; c++) if (mass[c] > 0) { active++; choice = c; }
                if (active > 1) sb.AppendLine("混合权重。请检查两条链的联动与衣物，不建议直接切换或合并。");
                else if (active == 0) sb.AppendLine("未找到候选链的直接权重。请检查命名和辅助骨。");
                else if (invalid > 0 || ambiguous || !valid[choice] || segments[choice] != 3)
                    sb.AppendLine("需人工核对。权重异常、重名、缺段或层级不完整。");
                else sb.AppendLine("建议优先验证" + labels[choice] + "。");
            }
            return sb.AppendLine("\n未统计脚趾、辅助骨、附加变形或 IK。最终请用屈膝和脚踝动作验证。").ToString();
        }
    }
}
#endif
