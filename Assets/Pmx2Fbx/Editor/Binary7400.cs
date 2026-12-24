using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PMX2FBX
{
    // Shared writer for our ASCII and binary FBX 7.4 output. Large arrays go straight to
    // the stream, never through a giant comma-separated line or a temporary ASCII file.
    internal sealed class FbxOutput : IDisposable
    {
        const int Version = 7400;
        static readonly CultureInfo Format = CultureInfo.InvariantCulture;
        static readonly byte[] End = new byte[13];
        readonly BinaryWriter writer;
        readonly StreamWriter text;
        readonly Stack<(long start, int count, int bytes)> nodes = new Stack<(long,int,int)>();
        bool finished;

        internal FbxOutput(string path, bool binary)
        {
            var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 131072);
            if (!binary)
            {
                text = new StreamWriter(file, new UTF8Encoding(false), 65536);
                return;
            }
            writer = new BinaryWriter(file, Encoding.UTF8);
            writer.Write(Encoding.ASCII.GetBytes("Kaydara FBX Binary  \0\x1a\0"));
            writer.Write(Version);
        }

        public void Dispose()
        {
            text?.Dispose();
            writer?.Dispose();
        }

        internal void Finish()
        {
            if (finished) return;
            if (writer != null)
            {
                if (nodes.Count != 0) throw new InvalidDataException("FBX block not closed");
                writer.Write(End);
                writer.Write(new byte[]{250,188,171,9,208,200,212,102,177,118,251,131,28,247,38,126});
                writer.Write(0);
                writer.Write(new byte[16-writer.BaseStream.Position%16]);
                writer.Write(Version);
                writer.Write(new byte[120]);
                writer.Write(new byte[]{248,90,140,106,222,245,217,126,236,233,12,227,117,143,41,11});
            }
            finished = true;
        }

        // Metadata uses only the small grammar emitted by FBXWriter. Never read arbitrary FBX.
        internal void WriteLine(string line = "")
        {
            if (writer == null) { text.WriteLine(line); return; }
            if (line.IndexOf('\n') >= 0)
            {
                foreach (string part in line.Split('\n')) WriteLine(part);
                return;
            }
            line = line.Trim();
            if (line.Length == 0 || line[0] == ';') return;
            if (line == "}")
            {
                var node = nodes.Pop();
                writer.Write(End);
                Close(node.start, node.count, node.bytes);
                if (nodes.Count == 0 && node.start == 27)
                {
                    Metadata(writer,"FileId",'R',new byte[]{40,179,42,235,182,36,204,194,191,200,176,42,169,43,252,241});
                    Metadata(writer,"CreationTime",'S',Encoding.ASCII.GetBytes("1970-01-01 10:00:00:000"));
                    Metadata(writer,"Creator",'S',Encoding.ASCII.GetBytes("PMX2FBX"));
                }
                return;
            }
            int colon = line.IndexOf(':');
            if (colon <= 0 || colon > 255) throw new InvalidDataException("FBX node");
            string key = line.Substring(0, colon);
            bool block = line.EndsWith("{", StringComparison.Ordinal);
            string raw = line.Substring(colon+1,line.Length-colon-(block?2:1)).Trim();
            if (raw.StartsWith("*",StringComparison.Ordinal)) throw new InvalidDataException("FBX typed array required");
            var stream = writer.BaseStream;
            long start = stream.Position;
            writer.Write(0); writer.Write(0); writer.Write(0);
            writer.Write((byte)key.Length);
            writer.Write(Encoding.ASCII.GetBytes(key));
            long props = stream.Position;
            int n = Properties(writer,key,raw);
            int bytes = checked((int)(stream.Position-props));
            if (block) nodes.Push((start,n,bytes));
            else Close(start,n,bytes);
        }

        void Close(long start,int count,int bytes)
        {
            var stream = writer.BaseStream;
            long end = stream.Position;
            stream.Position = start;
            writer.Write(checked((uint)end));
            writer.Write(count);
            writer.Write(bytes);
            stream.Position = end;
        }

        void BeginArray(string key, int count, bool ints)
        {
            if (writer == null)
            {
                text.Write("\t\t\t"); text.Write(key); text.Write(": *");
                text.Write(count.ToString(Format)); text.Write(" {\n\t\t\t\ta: ");
                return;
            }
            int bytes = checked(count * (ints ? 4 : 8));
            writer.Write(checked((uint)(writer.BaseStream.Position + 13 + key.Length + 13 + bytes)));
            writer.Write(1); writer.Write(13 + bytes);
            writer.Write((byte)key.Length); writer.Write(Encoding.ASCII.GetBytes(key));
            writer.Write((byte)(ints ? 'i' : 'd')); writer.Write(count); writer.Write(0); writer.Write(bytes);
        }

        internal void Ints(string key,int count,Func<int,int> get)
        {
            BeginArray(key,count,true);
            if (writer != null)
            {
                for (int i = 0; i < count; i++) writer.Write(get(i));
                return;
            }
            for (int i = 0; i < count; i++)
            {
                if (i > 0) text.Write(',');
                text.Write(get(i).ToString(Format));
            }
            text.WriteLine("\n\t\t\t}");
        }

        internal void Reals(string key,int count,Func<int,float> get)
        {
            BeginArray(key,count,false);
            for (int i = 0; i < count; i++)
            {
                float x = get(i);
                if (float.IsNaN(x) || float.IsInfinity(x)) throw new InvalidDataException("FBX "+key);
                if (writer != null) writer.Write((double)x);
                else
                {
                    if (i > 0) text.Write(',');
                    text.Write(x.ToString("G9",Format));
                }
            }
            if (text != null) text.WriteLine("\n\t\t\t}");
        }

        static void Metadata(BinaryWriter w, string key, char kind, byte[] data)
        {
            w.Write(checked((uint)(w.BaseStream.Position+13+key.Length+5+data.Length)));
            w.Write(1); w.Write(5+data.Length);
            w.Write((byte)key.Length); w.Write(Encoding.ASCII.GetBytes(key));
            w.Write((byte)kind); w.Write(data.Length); w.Write(data);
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
