using System.Collections.Generic;

namespace PMX2FBX
{
    // PMX assigns a contiguous range of faces to each part. FBX permits each
    // polygon to point at a slot, so even non-adjacent parts can share one slot
    // without moving any vertices, triangles, skin weights or shape offsets.
    internal sealed class MaterialPlan
    {
        internal readonly int[] SlotByPart;
        internal readonly int[] FirstPart;
        internal readonly int[] PartsPerSlot;
        internal readonly int PartCount;
        internal readonly int Conflicts;
        internal int Count => FirstPart.Length;

        // Null means independent. Otherwise each entry is a verified full source
        // path. Empty slots, missing files and untextured parts never share a key.
        internal MaterialPlan(PMXMaterial[] parts,string[] mainTextures=null)
        {
            var slots=new Dictionary<string,int>(TextureFiles.PathComparer);
            var first=new List<int>();
            var counts=new List<int>();
            var differences=new HashSet<int>();
            SlotByPart=new int[parts.Length];
            for (int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                if (part.FaceCount<=0) { SlotByPart[i]=-1; continue; }
                PartCount++;
                int texture=part.TextureIndex;
                string key=mainTextures!=null && (uint)texture<mainTextures.Length ? mainTextures[texture] : null;
                if (!string.IsNullOrWhiteSpace(key) && slots.TryGetValue(key,out int slot))
                {
                    SlotByPart[i]=slot;
                    counts[slot]++;
                    var leader=parts[first[slot]];
                    if (!leader.Diffuse.Equals(part.Diffuse) || ((leader.Flags^part.Flags)&1)!=0 ||
                        !leader.Specular.Equals(part.Specular) || !leader.Ambient.Equals(part.Ambient) ||
                        leader.SpecularPower!=part.SpecularPower)
                        differences.Add(slot);
                }
                else
                {
                    SlotByPart[i]=first.Count;
                    if (!string.IsNullOrWhiteSpace(key)) slots.Add(key,first.Count);
                    first.Add(i);
                    counts.Add(1);
                }
            }
            FirstPart=first.ToArray();
            PartsPerSlot=counts.ToArray();
            Conflicts=differences.Count;
        }

        internal string[] Names(PMXMaterial[] parts,int language)
        {
            // Reserve every original name first. Switching modes on an existing
            // FBX must not assign an old hand-edited single material to a group.
            var used=new RigPlan.NamesInUse();
            var names=new string[Count];
            for (int i=0;i<parts.Length;i++)
            {
                var part=parts[i];
                string name=FBXWriter.ChooseName(part.NameEN,part.NameJP,language);
                name=used.Add(name,"Mat"+i);
                int slot=SlotByPart[i];
                if (slot>=0 && FirstPart[slot]==i) names[slot]=name;
            }
            for (int slot=0;slot<Count;slot++)
                if (PartsPerSlot[slot]>1) names[slot]=used.Add(names[slot]+"_Shared","Shared"+slot);
            return names;
        }
    }
}
