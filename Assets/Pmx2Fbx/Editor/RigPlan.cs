using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using UnityEngine;

namespace PMX2FBX
{
    public enum LegChoice { Auto, Standard, D, EX }

    // Keep PMX indices through FBX naming and Humanoid import.
    public sealed class RigPlan
    {
        public sealed class Skin
        {
            public readonly List<int> Vertices = new List<int>();
            public readonly List<float> Weights = new List<float>();
            public double Mass;
        }

        public readonly string[] Names;
        public readonly Skin[] Skins;
        public readonly Dictionary<string,string> Aliases = new Dictionary<string,string>();
        public readonly List<string> Messages = new List<string>();
        public bool NeedsChoice { get; private set; }
        readonly Dictionary<string,int> byName = new Dictionary<string,int>();
        readonly PMXBone[] bones;
        public static string Key(string value) => (value ?? "").Trim().Normalize(NormalizationForm.FormKC)
            .Replace("膝","ひざ").Replace(" ","").ToUpperInvariant();

        public static string Unique(string raw, HashSet<string> used, string fallback)
        {
            var sb = new StringBuilder();
            foreach (char c in (raw ?? "").Trim())
                sb.Append(char.IsControl(c) || "/\\:\"".IndexOf(c) >= 0 ? '_' : c);
            string name = sb.Length == 0 ? fallback : sb.ToString();
            string value = name;
            for (int k = 2; !used.Add(value); k++) value = name + "_" + k;
            return value;
        }

        public RigPlan(PMXModel m, int language, LegChoice left = LegChoice.Auto, LegChoice right = LegChoice.Auto)
        {
            bones = m.Bones;
            Names = new string[bones.Length];
            Skins = new Skin[bones.Length];
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Body", "RootNode" };
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                Names[i] = Unique(FBXWriter.BoneName(b, language), used, "Bone_" + i);
                Skins[i] = new Skin();
                string key = Key(string.IsNullOrWhiteSpace(b.NameJP) ? b.NameEN : b.NameJP);
                if (key.Length != 0) byName[key] = byName.ContainsKey(key) ? -1 : i;
            }
            foreach (var pair in byName)
                if (pair.Value >= 0) Aliases[pair.Key] = Names[pair.Value];

            int[] ids = new int[4];
            float[] weights = new float[4];
            int missing = 0;
            for (int v = 0; v < m.Positions.Length; v++)
            {
                int count = 0;
                float sum = 0;
                for (int k = v*4; k < v*4+4; k++)
                {
                    int id = m.BoneIndices[k];
                    float w = m.BoneWeights[k];
                    if (w == 0) continue;
                    if ((uint)id >= bones.Length || !(w > 0 && w <= 1.001f))
                        throw new InvalidDataException($"顶点 {v} 的骨索引或权重无效");
                    int j = 0;
                    while (j < count && ids[j] != id) j++;
                    if (j == count) { ids[j] = id; weights[j] = 0; count++; }
                    weights[j] += w;
                    sum += w;
                }
                if (count == 0) missing++;
                for (int j = 0; j < count; j++)
                {
                    var skin = Skins[ids[j]];
                    float w = weights[j]/sum;
                    skin.Vertices.Add(v);
                    skin.Weights.Add(w);
                    skin.Mass += w;
                }
            }
            if (missing > 0) Messages.Add($"{missing} 个顶点没有有效蒙皮，请检查模型。");
            Resolve("左", left);
            Resolve("右", right);
        }

        bool Below(int child, int parent)
        {
            if (parent < 0) return false;
            for (int i = 0; i < bones.Length && (uint)child < bones.Length; i++)
            {
                child = bones[child].ParentIndex;
                if (child == parent) return true;
            }
            return false;
        }

        int Find(string key) => byName.TryGetValue(Key(key), out int i) ? i : -2;

        void Resolve(string side, LegChoice preference)
        {
            string[] parts = {side+"足",side+"ひざ",side+"足首"};
            string[] suffix = {"","D","EX"};
            int[][] chains = new int[3][];
            var active = new List<int>();
            var complete = new List<int>();
            bool duplicate = false;
            for (int c = 0; c < 3; c++)
            {
                int[] ids = chains[c] = Array.ConvertAll(parts, p => Find(p+suffix[c]));
                if (Array.Exists(ids, id => id == -1)) duplicate = true;
                if (Array.Exists(ids, id => id >= 0 && Skins[id].Mass > 0)) active.Add(c);
                if (Below(ids[1],ids[0]) && Below(ids[2],ids[1])) complete.Add(c);
                foreach (string p in parts) Aliases.Remove(Key(p+suffix[c]));
            }
            string[] toes = {side+"足先EX", side+"つま先", side+"足つま先", side+"足先"};
            foreach (var t in toes) Aliases.Remove(Key(t));
            int selected = (int)preference - 1;
            if (preference == LegChoice.Auto)
            {
                if (!duplicate && active.Count == 1) selected = active[0];
                else if (!duplicate && active.Count == 0 && complete.Count == 1) selected = complete[0];
            }
            if (!complete.Contains(selected))
            {
                NeedsChoice = true;
                Messages.Add(side+"腿存在混合权重、重名或缺少连续骨链。请在腿骨诊断中核对并手选，当前使用 Generic。");
                return;
            }
            var chain = chains[selected];
            for (int i = 0; i < 3; i++) Aliases[Key(parts[i])] = Names[chain[i]];
            int toe = -1;
            foreach (var t in toes)
            {
                int id = Find(t);
                if (Below(id, chain[2]) && (toe < 0 || Skins[id].Mass > Skins[toe].Mass)) toe = id;
            }
            if (toe >= 0) Aliases[Key(side+"足つま先")] = Names[toe];
            Messages.Add($"{side}腿  {Names[chain[0]]} → {Names[chain[1]]} → {Names[chain[2]]}  Σw " +
                string.Join(" / ", Array.ConvertAll(chain, i => Skins[i].Mass.ToString("0.##"))));
            if (active.Count != 1 || !active.Contains(selected) || Array.Exists(chain,id=>Skins[id].Mass==0))
                Messages.Add(side+"腿需要动作复核。选择骨链不会转移其他骨骼的权重。");
        }
    }
}
