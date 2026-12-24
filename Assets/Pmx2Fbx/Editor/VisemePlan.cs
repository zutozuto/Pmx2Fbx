using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PMX2FBX
{
    // Slot numbers are the VRChat SDK's Viseme enum. Input channels use A I U E O order.
    internal sealed class VisemePlan
    {
        internal static readonly string[] Slots={"sil","PP","FF","TH","DD","kk","CH","SS","nn","RR","aa","E","ih","oh","ou"};
        internal static readonly int[] VowelSlots={10,12,14,11,13};
        internal static string Name(int slot) => "vrc.v_"+Slots[slot];

        // These are synthesis weights, not SDK constants. A mouth opened for
        // a vowel needs much less vertical movement on closed and dental sounds.
        //                      A      I      U      E      O    jaw scale
        static readonly float[,] Mix={
            /* PP */         { 0f,    0f,   .24f,  0f,   .03f, .045f },
            /* FF */         { 0f,   .36f,   0f,  .09f,   0f,  .43f  },
            /* TH */         {.17f,  .09f,   0f,  .26f,   0f,  .78f  },
            /* DD */         {.14f,  .30f,   0f,  .14f,   0f,  .68f  },
            /* kk */         {.48f,  .18f,   0f,  .06f,   0f,  .94f  },
            /* CH */         { 0f,    0f,   .54f, .16f,  .11f, .82f  },
            /* SS */         { 0f,   .70f,   0f,  .10f,   0f,  .45f  },
            /* nn */         {.05f,  .19f,   0f,  .13f,   0f,  .62f  },
            /* RR */         {.08f,   0f,   .24f,  0f,   .37f, .78f  }
        };

        readonly PMXMorph[] existing=new PMXMorph[15];
        readonly PMXMorph[] inputs=new PMXMorph[5];
        internal readonly string[] Labels=new string[5];
        internal bool Ready => inputs.All(m=>m!=null);
        internal string Missing => string.Join(" / ",Enumerable.Range(0,5).Where(i=>inputs[i]==null).Select(i=>"AIUEO"[i]));
        internal int NativeCount => existing.Count(m=>m!=null);

        internal VisemePlan(IEnumerable<PMXMorph> shapes)
        {
            var byName=new Dictionary<string,PMXMorph>();
            foreach (var m in shapes)
            {
                if (m.Offsets==null || !m.Offsets.Any(v=>v.Offset.sqrMagnitude>0)) continue;
                foreach (var name in new[]{m.NameJP,m.NameEN})
                {
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    string key=RigPlan.Key(name);
                    if (!byName.ContainsKey(key)) byName.Add(key,m);
                }
            }
            // One source channel cannot count as two vowels if its two labels disagree.
            var assigned=new HashSet<PMXMorph>();
            for (int i=0;i<existing.Length;i++)
                if (byName.TryGetValue(RigPlan.Key(Name(i)),out var item) && assigned.Add(item)) existing[i]=item;
            for (int i=0;i<5;i++)
            {
                int slot=VowelSlots[i];
                if (existing[slot]!=null)
                {
                    inputs[i]=existing[slot];
                    Labels[i]=Name(slot);
                    continue;
                }
                foreach (string alias in AvatarFace.VowelAliases[i])
                {
                    if (!byName.TryGetValue(RigPlan.Key(alias),out var source) || !assigned.Add(source)) continue;
                    inputs[i]=source;
                    Labels[i]=alias;
                    break;
                }
            }
        }

        PMXVertexOffset[] Consonant(int row)
        {
            var sums=new Dictionary<int,Vector3>();
            for (int i=0;i<5;i++)
            {
                float weight=Mix[row,i];
                if (weight==0) continue;
                foreach (var v in inputs[i].Offsets)
                {
                    sums.TryGetValue(v.VertexIndex,out var prior);
                    var value=prior+v.Offset*weight;
                    if (float.IsInfinity(value.sqrMagnitude) || float.IsNaN(value.sqrMagnitude))
                        throw new System.IO.InvalidDataException("口型顶点位移超出范围");
                    sums[v.VertexIndex]=value;
                }
            }
            float height=Mix[row,5];
            var offsets=new List<PMXVertexOffset>(sums.Count);
            foreach (var entry in sums)
            {
                var v=entry.Value;
                v.y*=height;
                if (v.sqrMagnitude>0) offsets.Add(new PMXVertexOffset{VertexIndex=entry.Key,Offset=v});
            }
            offsets.Sort((x,y)=>x.VertexIndex.CompareTo(y.VertexIndex));
            return offsets.ToArray();
        }

        // Only the FBX export copy receives extra channels. The cached scan and the
        // existing expression indices must survive a change of preset or a retry.
        internal void Apply(FBXWriterOptions options,int firstVertex,ConvertResult result)
        {
            var list=new List<PMXMorph>(options.ExpandedMorphs);
            var reserved=new Dictionary<PMXMorph,string>();
            int generated=0;
            for (int slot=0;slot<Slots.Length;slot++)
            {
                var m=existing[slot];
                string name=Name(slot);
                if (m==null)
                {
                    PMXVertexOffset[] offsets;
                    if (slot==0)
                    {
                        // A sub-micrometre displacement at normal PMX scale keeps
                        // importers that discard empty channels from losing silence.
                        offsets=new[]{new PMXVertexOffset{VertexIndex=firstVertex,Offset=new Vector3(.00001f,0,0)}};
                    }
                    else if (slot<10)
                    {
                        if (!Ready) continue;
                        offsets=Consonant(slot-1);
                    }
                    else
                    {
                        var vowel=inputs[Array.IndexOf(VowelSlots,slot)];
                        if (vowel==null) continue;
                        offsets=vowel.Offsets;
                    }
                    if (offsets.Length==0) continue;
                    m=new PMXMorph{NameJP=name,NameEN=name,Type=1,Offsets=offsets};
                    list.Add(m);
                    generated++;
                }
                reserved.Add(m,name);
            }
            options.ExpandedMorphs=list;
            options.VisemeNames=reserved;
            result.Note($"VRChat 口型 {reserved.Count}/15，保留原有 {NativeCount} 个，补充 {generated} 个。");
            if (!Ready) result.Warn("缺少有效元音 "+Missing+"，未合成辅音，仅绑定可用口型。");
            else if (reserved.Count<15) result.Warn("部分元音组合没有有效位移，已跳过对应口型。");
        }
    }
}
