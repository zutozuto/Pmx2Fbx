using System;
using System.Collections.Generic;
using UnityEngine;

namespace PMX2FBX
{
    internal static class MorphBuilder
    {
        // Retain original vertex channels first so existing indices remain stable.
        public static List<PMXMorph> Build(PMXModel model)
        {
            var result = new List<PMXMorph>();
            foreach (var m in model.Morphs)
                if (m.Type == 1 && m.Offsets != null) result.Add(m);
            int budget = 16000000;
            foreach (var group in model.Morphs)
            {
                if (group.Type != 0 || group.GroupIds == null) continue;
                var values = new SortedDictionary<int,Vector3>();
                var stack = new HashSet<PMXMorph>();
                bool Expand(PMXMorph m, float factor)
                {
                    if (--budget < 0 || stack.Count >= 32 || float.IsNaN(factor) || float.IsInfinity(factor))
                        return false;
                    if (m.Type == 1)
                    {
                        budget -= m.Offsets.Length;
                        if (budget < 0) return false;
                        foreach (var v in m.Offsets)
                        {
                            values.TryGetValue(v.VertexIndex,out var before);
                            Vector3 next = before + v.Offset*factor;
                            if (float.IsInfinity(next.sqrMagnitude) || float.IsNaN(next.sqrMagnitude)) return false;
                            values[v.VertexIndex] = next;
                        }
                        return true;
                    }
                    if (m.Type != 0 || !stack.Add(m)) return false;
                    for (int k=0;k<m.GroupIds.Length;k++)
                    {
                        int id=m.GroupIds[k];
                        if ((uint)id >= model.Morphs.Length || !Expand(model.Morphs[id],factor*m.GroupWeights[k])) return false;
                    }
                    stack.Remove(m);
                    return true;
                }
                if (!Expand(group,1f))
                {
                    Debug.LogWarning("[PMX2FBX] 组合表情含非顶点项、循环或超出展开限制，跳过 "+group.NameJP);
                    continue;
                }
                var offsets=new List<PMXVertexOffset>();
                foreach (var pair in values)
                    if (pair.Value.sqrMagnitude>0) offsets.Add(new PMXVertexOffset{VertexIndex=pair.Key, Offset=pair.Value});
                if (offsets.Count>0)
                    result.Add(new PMXMorph{NameJP=group.NameJP, NameEN=group.NameEN,Type=1,Offsets=offsets.ToArray()});
            }
            return result;
        }
    }
}
