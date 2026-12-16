using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PMX2FBX
{
    // Serialises the exact FBX 7.4 node subset emitted by FBXWriter. Never reads third-party FBX.
    internal static class Binary7400
    {
        const int Version = 7400;
        static readonly CultureInfo Format = CultureInfo.InvariantCulture;
        static readonly byte[] End = new byte[13];
        static readonly HashSet<string> IntArrays = new HashSet<string> {
            "PolygonVertexIndex", "NormalsIndex", "UVIndex", "Materials", "Indexes"
        };

        public static void Encode(string input, string destination)
        {
            using var reader = new StreamReader(input,Encoding.UTF8);
            using var writer = new BinaryWriter(File.Create(destination),Encoding.UTF8);
            writer.Write(Encoding.ASCII.GetBytes("Kaydara FBX Binary  \0\x1a\0"));
            writer.Write(Version);
            Nodes(reader,writer,0);
            writer.Write(new byte[]{250,188,171,9,208,200,212,102,177,118,251,131,28,247,38,126});
            writer.Write(0);
            writer.Write(new byte[16-writer.BaseStream.Position%16]);
            writer.Write(Version);
            writer.Write(new byte[120]);
            writer.Write(new byte[]{248,90,140,106,222,245,217,126,236,233,12,227,117,143,41,11});
        }

        static void Metadata(BinaryWriter w, string key, char kind, byte[] data)
        {
            w.Write(checked((uint)(w.BaseStream.Position+13+key.Length+5+data.Length)));
            w.Write(1); w.Write(5+data.Length);
            w.Write((byte)key.Length); w.Write(Encoding.ASCII.GetBytes(key));
            w.Write((byte)kind); w.Write(data.Length); w.Write(data);
        }

        static void Nodes(StreamReader r, BinaryWriter w, int depth)
        {
            if (depth>32) throw new InvalidDataException("FBX nesting");
            var stream=w.BaseStream;
            while (true)
            {
                string line=r.ReadLine()?.Trim();
                if (line==null || line=="}")
                {
                    if ((line==null)!=(depth==0)) throw new InvalidDataException("FBX block");
                    w.Write(End);
                    return;
                }
                if (line.Length==0 || line[0]==';') continue;
                int colon=line.IndexOf(':');
                if (colon<=0 || colon>255) throw new InvalidDataException("FBX node");
                string key=line.Substring(0,colon);
                bool block=line.EndsWith("{",StringComparison.Ordinal);
                string raw=line.Substring(colon+1,line.Length-colon-(block?2:1)).Trim();
                long start=stream.Position;
                w.Write(0);w.Write(0);w.Write(0);
                w.Write((byte)key.Length);
                w.Write(Encoding.ASCII.GetBytes(key));
                long props=stream.Position;
                int count;
                bool array=raw.Length>0 && raw[0]=='*';
                if (array)
                {
                    WriteArray(r,w,key,int.Parse(raw.Substring(1),Format));
                    count=1;
                }
                else count=Properties(w,key,raw);
                int length=checked((int)(stream.Position-props));
                if (block && !array) Nodes(r,w,depth+1);
                long end=stream.Position;
                stream.Position=start;
                w.Write(checked((uint)end)); w.Write(count); w.Write(length);
                stream.Position=end;
                if (depth==0 && key=="FBXHeaderExtension")
                {
                    Metadata(w,"FileId",'R',new byte[]{40,179,42,235,182,36,204,194,191,200,176,42,169,43,252,241});
                    Metadata(w,"CreationTime",'S',Encoding.ASCII.GetBytes("1970-01-01 10:00:00:000"));
                    Metadata(w,"Creator",'S',Encoding.ASCII.GetBytes("PMX2FBX"));
                }
            }
        }

        static void WriteArray(StreamReader r,BinaryWriter w,string key,int count)
        {
            bool ints=IntArrays.Contains(key);
            w.Write((byte)(ints?'i':'d')); w.Write(count); w.Write(0);
            w.Write(checked(count*(ints?4:8)));
            string line=r.ReadLine();
            int pos=line.IndexOf(':')+1;
            if (pos==0) throw new InvalidDataException(key);
            for (int i=0;i<count;i++)
            {
                int end=line.IndexOf(',',pos);
                if (end<0) end=line.Length;
                string value=line.Substring(pos,end-pos);
                if (ints) w.Write(int.Parse(value,Format));
                else w.Write(double.Parse(value,Format));
                pos=end+1;
            }
            if ((count>0 && pos!=line.Length+1) || r.ReadLine()?.Trim()!="}")
                throw new InvalidDataException(key+" count");
        }

        static int Properties(BinaryWriter w,string key,string raw)
        {
            int pos=0,index=0;
            string type="";
            while (pos<raw.Length)
            {
                while (pos<raw.Length && raw[pos]==' ') pos++;
                if (raw[pos]=='"')
                {
                    int end=raw.IndexOf('"',pos+1);
                    string text=raw.Substring(pos+1,end-pos-1);
                    if (key=="P" && index==1) type=text;
                    int sep=text.IndexOf("::",StringComparison.Ordinal);
                    if (sep>0 && ((index==1 && key!="P" && key!="C") || key=="Media" || key=="TextureName"))
                        text=text.Substring(sep+2)+"\0\u0001"+text.Substring(0,sep);
                    var bytes=Encoding.UTF8.GetBytes(text);
                    w.Write((byte)'S');w.Write(bytes.Length);w.Write(bytes);
                    pos=end+1;
                }
                else
                {
                    int end=raw.IndexOf(',',pos);
                    if (end<0) end=raw.Length;
                    string val=raw.Substring(pos,end-pos).Trim();
                    if (key=="Shading" || key=="MultiLayer" || key=="UseMipMap")
                    {
                        w.Write((byte)'C'); w.Write(val=="Y" || val=="1");
                    }
                    else if (key=="Node" || key=="C" || key=="Geometry" || key=="Material" ||
                        key=="NodeAttribute" || key=="Model" || key=="Video" || key=="Texture" ||
                        key=="Deformer" || key=="Pose")
                    {
                        w.Write((byte)'L'); w.Write(long.Parse(val,Format));
                    }
                    else if ((key=="P" && type!="int" && type!="enum" && type!="bool" && type!="short")
                        || key=="DeformPercent" || key=="Link_DeformAcuracy" ||
                        key=="ModelUVTranslation" || key=="ModelUVScaling")
                    {
                        w.Write((byte)'D');w.Write(double.Parse(val,Format));
                    }
                    else { w.Write((byte)'I');w.Write(int.Parse(val,Format)); }
                    pos=end;
                }
                index++;
                if (pos<raw.Length && raw[pos++]!=',') throw new InvalidDataException("FBX "+key);
            }
            return index;
        }
    }
}
