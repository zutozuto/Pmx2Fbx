// Copy to Assets/Editor in an isolated test project, then run Pmx2FbxRegression.Run.
// This code creates its own tiny PMX files. It does not need a third-party model.
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using PMX2FBX;
using Object=UnityEngine.Object;

public static class Pmx2FbxRegression
{
    static int checks;
    static void Check(bool test,string label)
    {
        if (!test) throw new Exception("PMX2FBX regression: "+label);
        checks++;
        Debug.Log("CHECK_OK "+label);
    }

    static void Expect<T>(Action action,string label) where T:Exception
    {
        try { action(); }
        catch (T) { Check(true,label); return; }
        throw new Exception("Expected "+typeof(T).Name+" / "+label);
    }

    static void WriteFixture(string path,int width=1,bool flip=false,bool ext=false)
    {
        using var w=new BinaryWriter(File.Create(path),Encoding.UTF8);
        void Text(string text)
        {
            var raw=Encoding.UTF8.GetBytes(text); w.Write(raw.Length); w.Write(raw);
        }
        void Index(int id) { if(width==1) w.Write((byte)id); else w.Write((ushort)id); }
        void Vec(float x,float y,float z){w.Write(x);w.Write(y);w.Write(z);}
        w.Write(Encoding.ASCII.GetBytes("PMX ")); w.Write(flip ? 2.1f : 2f);
        w.Write(new byte[]{8,1,0,(byte)width,1,1,1,1,1});
        Text("Probe"); Text(""); Text(""); Text("");
        int n=width==1 ? 256 : 65536;
        w.Write(n);
        for (int i=0;i<n;i++)
        {
            Vec(i==1?1:0,i==n-1?1:0,0); Vec(0,0,-1);
            w.Write(0f);w.Write(0f);w.Write((byte)0);w.Write((sbyte)0);w.Write(1f);
        }
        w.Write(3);Index(0);Index(1);Index(n-1);
        w.Write(0);w.Write(1);
        Text("Test"); Text("Test");
        for(int i=0;i<11;i++)w.Write(1f);
        w.Write((byte)0);
        for(int i=0;i<5;i++)w.Write(0f);
        w.Write(new byte[]{255,255,0,1,0});Text("");w.Write(3);
        w.Write(1); Text("root"); Text("Root"); Vec(0,0,0);
        w.Write((sbyte)-1); w.Write(0);w.Write((ushort)(ext ? 0x201e : 0x1e));Vec(0,1,0);
        if (ext)w.Write(257);
        w.Write(flip ? 2 : 1); Text("あ");Text("Mouth_A");w.Write((byte)3);w.Write((byte)1);
        w.Write(1);Index(n-1); Vec(.15f,0,0);
        if(flip)
        {
            Text("flip");Text("");w.Write((byte)4);w.Write((byte)9);
            w.Write(1);w.Write((sbyte)0);w.Write(.75f);
        }
        w.Write(0);w.Write(0);w.Write(0);
        if(flip)w.Write(0);
    }

    static PMXModel MakeLegs()
    {
        var bones=new List<PMXBone>();
        foreach(string side in new[]{"左","右"})
            foreach(string suffix in new[]{"","Ｄ","EX"})
                foreach(string part in new[]{"足","膝","足首"})
                    bones.Add(new PMXBone {NameJP=side+part+suffix,NameEN="Same",ParentIndex=part=="足" ? -1 : bones.Count-1});
        var model=new PMXModel{ Bones=bones.ToArray(),Positions=new Vector3[6],
            BoneWeights=new float[24],BoneIndices=new int[24]};
        for(int i=0;i<6;i++)
        {
            model.BoneIndices[i*4]=i<3 ? i+3 : i+6;
            model.BoneWeights[i*4]=1f;
        }
        return model;
    }

    static void VisemeChecks()
    {
        PMXMorph M(string name, int idx)=>new PMXMorph{Type=1,NameJP=name,Offsets=new[]{
            new PMXVertexOffset{VertexIndex=idx,Offset=new Vector3(.1f,.2f,.3f)}}};
        var inputs=new List<PMXMorph>{M("あ",1),M("イ",2),M("mouth_u",3),M("e",4),M("Ｏ",5)};
        var settings=new ConvertSettings();
        Check(!settings.GenerateVisemes,"non-VRChat character unchanged");
        settings.Preset(TargetUse.VRChat);
        Check(settings.GenerateVisemes,"VRChat preset enables standard shapes");
        settings.Shapes=false;
        Check(!settings.GenerateVisemes,"no lip sync when morphs disabled");
        var plan=new VisemePlan(inputs);
        var export=new FBXWriterOptions{ExpandedMorphs=inputs};
        var info=new ConvertResult();
        plan.Apply(export,0,info);
        Check(plan.Ready && inputs.Count==5 && export.ExpandedMorphs.Count==20 &&
            export.VisemeNames.Values.Distinct().Count()==15 && info.Notices.Count==0,"new 15 visemes leave original channels intact");
        Check(export.ExpandedMorphs.Skip(6).Take(9).All(m=>m.Offsets.Length>=2),"each consonant combines multiple vowels");
        var original=export.ExpandedMorphs;
        var existing=new VisemePlan(original);
        existing.Apply(export,0,new ConvertResult());
        Check(existing.NativeCount==15 && original.SequenceEqual(export.ExpandedMorphs),"reuse existing channels without a second set");
        inputs.Add(M("vrc.v_ff",9));
        var custom=inputs.Last();
        export.ExpandedMorphs=inputs;
        new VisemePlan(inputs).Apply(export,0,new ConvertResult());
        Check(export.ExpandedMorphs.Count==20 && export.VisemeNames[custom]=="vrc.v_FF" && custom.Offsets[0].VertexIndex==9,
            "preserve authored consonant and normalize SDK spelling");
        inputs[4].Offsets=Array.Empty<PMXVertexOffset>();
        export.ExpandedMorphs=inputs;
        var incomplete=new VisemePlan(inputs);
        info=new ConvertResult();
        incomplete.Apply(export,0,info);
        Check(!incomplete.Ready && incomplete.Missing=="O" && info.Notices.Count>0 && export.VisemeNames.Count==6 &&
            !export.VisemeNames.ContainsValue("vrc.v_TH"),"warn about missing vowel and avoid made-up consonants");
        inputs[3].NameEN="O";
        Check(!new VisemePlan(inputs).Ready,"one source cannot provide two vowels");
    }

    static void MaterialChecks()
    {
        var opts=new ConvertSettings();
        Check(!opts.MergeByTexture,"default independent materials");
        opts.MergeByTexture=true;
        opts.Preset(TargetUse.Prop);
        Check(opts.MergeByTexture,"keep material mode when changing preset");
        PMXMaterial Part(string name,int t)=>new PMXMaterial{NameEN=name,NameJP=name,TextureIndex=t,Diffuse=Color.white,FaceCount=3};
        var parts=new[]{Part("A",0),Part("A_Shared",1),Part("B",2),Part("C",0),
            Part("Plain",-1),Part("Plain",-1),Part("Lost",3),Part("Lost",3),Part("Bad",99),Part("Empty",0)};
        parts[9].FaceCount=0;
        var paths=new[]{"one/face.png","two/face.png","one/face.png",null};
        var split=new MaterialPlan(parts);
        var plan=new MaterialPlan(parts,paths);
        Check(split.Count==9 && plan.PartCount==9 && plan.Count==7 && plan.Conflicts==0,"skip empty materials, merge by resolved path");
        Check(plan.SlotByPart.SequenceEqual(new[]{0,1,0,0,2,3,4,5,6,-1}),"non-adjacent parts, distinct paths, solids, missing and invalid indices");
        var names=plan.Names(parts,0);
        Check(names.Distinct().Count()==7 && !split.Names(parts,0).Contains(names[0]) && names[1]=="A_Shared","safe group name on reimport");
        parts[2].Diffuse=Color.red;
        parts[3].Flags=1;
        var conflict=new MaterialPlan(parts,paths);
        Check(conflict.Conflicts==1 && conflict.FirstPart[0]==0 && conflict.PartsPerSlot[0]==3,"warn once per group and use first source part");
    }

    static void LegChecks()
    {
        var legs=MakeLegs();
        var plan=new RigPlan(legs,1);
        Check(plan.Names.Distinct().Count()==legs.Bones.Length,"names are unique");
        Check(plan.Left.Selected==LegChoice.D && plan.Right.Selected==LegChoice.Standard && !plan.NeedsChoice,
            "independent left/right chains and full-width D");
        legs.BoneIndices[0]=0;
        plan=new RigPlan(legs,0);
        Check(plan.NeedsChoice && plan.Left.Mixed && !plan.Right.Mixed,"mixed weights require a choice");
        plan=new RigPlan(legs,0,LegChoice.D,LegChoice.EX);
        Check(!plan.NeedsChoice && plan.Left.NeedsReview && plan.Right.NeedsReview,"manual mapping never moves weights");
        legs.Bones[2].ParentIndex=2;
        Expect<InvalidDataException>(()=>new RigPlan(legs,0),"cyclic bone hierarchy");
        legs.Bones[2].ParentIndex=999;
        Expect<InvalidDataException>(()=>new RigPlan(legs,0),"invalid bone parent");
        legs=MakeLegs();
        legs.BoneIndices[0]=-1;
        Expect<InvalidDataException>(()=>new RigPlan(legs,0),"invalid weighted index");
    }

    public static void Run()
    {
        checks=0;
        string id=Guid.NewGuid().ToString("N").Substring(0,8);
        string folder=Path.GetFullPath("Library/PmxChecks_"+id);
        Directory.CreateDirectory(folder);
        string sample=Path.Combine(folder,"probe.pmx"), wide=Path.Combine(folder,"wide.pmx");
        WriteFixture(sample,1,true,true); WriteFixture(wide,2);
        var scan=new ModelScan(sample);
        var m=scan.Model;
        Check(m.Faces[2]==255 && m.Morphs[0].Offsets[0].VertexIndex==255,"8-bit vertex index 255");
        Check(PMXParser.Parse(wide).Faces[2]==65535,"16-bit vertex index 65535");
        Check(m.Morphs[1].Type==9 && m.Bones.Length==1 && m.RigidBodies.Length==0,"external parent and PMX 2.1 flip");
        var data=File.ReadAllBytes(sample);
        Buffer.BlockCopy(BitConverter.GetBytes(-1),0,data,17,4);
        string bad=Path.Combine(folder,"bad.pmx");
        File.WriteAllBytes(bad,data);
        Expect<InvalidDataException>(()=>PMXParser.Parse(bad),"invalid text length");
        File.WriteAllBytes(bad,File.ReadAllBytes(sample).Take(88).ToArray());
        Expect<InvalidDataException>(()=>PMXParser.Parse(bad),"truncated vertex block");
        LegChecks();
        MaterialChecks();
        VisemeChecks();
        var repeated=new RigPlan.NamesInUse();
        Check(repeated.Add("D_2","")=="D_2" && repeated.Add("D","")=="D" &&
            repeated.Add("d","")=="d_3" && repeated.Add("D","")=="D_4","case and existing suffixes");
        string last=null;
        for(int n=0;n<20000;n++) last=repeated.Add("duplicate","");
        Check(last=="duplicate_20000","20,000 duplicate names");
        Check(!RigPlan.ValidName("bad\u0001name") && !RigPlan.ValidName("x/y") &&
            RigPlan.ValidName("vrc.v_sil"),"shape name validation");
        Check(UnityMaterials.FileLabel("aux.dat")=="_aux.dat" && UnityMaterials.FileLabel(".模型~")=="模型" &&
            UnityMaterials.FileLabel(new string('x',59)+"🎵").Length==59,"portable names and UTF-16 boundary");
        string path="Assets/回归 测试 "+id;
        string full=Path.GetFullPath(path);
        foreach(string variant in new[]{"./"+path+"/",path.Replace('/','\\')," \""+full+"\" ","'"+full+"'"})
            Check(OutputPath.Resolve(variant)==full,"relative / quoted / absolute output");
        Check(OutputPath.AssetPath(OutputPath.Resolve("AssetsOther"))==null && OutputPath.AssetPath(full)==path,"Assets boundary");
        Expect<ArgumentException>(()=>OutputPath.Resolve("   "),"empty folder");
        Expect<ArgumentException>(()=>OutputPath.Resolve(sample),"file as folder");
        Check(TextureFiles.Find(folder,"../external.png")==null && TextureFiles.Find(folder,"X:/ignore.png")==null,"reject out-of-folder texture references");
        Check(TextureFiles.Find(folder,"probe.pmx")==null,"reject unsupported image");
        var opts=new ConvertSettings{Directory=path,Place=false,Subfolder=false};
        opts.Preset(TargetUse.Prop);
        var scene=EditorSceneManager.GetActiveScene();
        int objects=scene.rootCount;
        var primary=ModelConversion.Run(scan,opts,false);
        Check(primary.BoneCount==1 && primary.ShapeCount==1 && !primary.Human && !primary.Vrc,"prop keeps skin and vertex shape only");
        Check(AssetDatabase.LoadAssetAtPath<GameObject>(primary.Prefab)!=null && objects==scene.rootCount,"Prefab without scene insertion");
        var bytes=File.ReadAllBytes(primary.File);
        string guid=AssetDatabase.AssetPathToGUID(primary.Asset);
        Check(Encoding.ASCII.GetString(bytes,0,18)=="Kaydara FBX Binary","binary FBX header");
        var model=AssetDatabase.LoadAssetAtPath<GameObject>(primary.Asset);
        var saved=AssetDatabase.LoadAssetAtPath<GameObject>(primary.Prefab);
        Check(ModelPreview.ResolveSelection(saved,out var origin,out var settings) && origin==primary.Asset && settings==primary.Prefab,
            "reopen model and settings from Prefab");
        Check(ModelPreview.ResolveSelection(model,out origin,out settings) && origin==primary.Asset && settings==null,
            "reopen FBX without settings");
        Check(ModelPreview.FindClips(primary.Asset).Length==0,"no unintended animations");
        var mat=model.GetComponentInChildren<Renderer>().sharedMaterial;
        string matPath=AssetDatabase.GetAssetPath(mat);
        mat.color=new Color(.3f,.6f,.7f,1);
        EditorUtility.SetDirty(mat);AssetDatabase.SaveAssetIfDirty(mat);
        opts.Binary=false;
        var secondary=ModelConversion.Run(scan,opts,false);
        Check(secondary.File!=primary.File && File.ReadAllBytes(primary.File).SequenceEqual(bytes) &&
            File.ReadLines(secondary.File).First().StartsWith("; FBX"),"safe copy and ASCII FBX");
        Check(secondary.Prefab!=primary.Prefab,"unique Prefab path");
        Expect<OperationCanceledException>(()=>ModelConversion.Run(scan,opts,true,(s,p,c)=>
        {
            if(c && p>.40f)throw new OperationCanceledException();
        }),"cancel before replacing FBX");
        Check(File.ReadAllBytes(primary.File).SequenceEqual(bytes),"cancel leaves previous file intact");
        Expect<OperationCanceledException>(()=>ModelConversion.Run(scan,opts,true,(s,p,c)=>
        {
            if(!c && s==5)throw new OperationCanceledException();
        }),"simulated import failure triggers rollback");
        Check(File.ReadAllBytes(primary.File).SequenceEqual(bytes) && guid==AssetDatabase.AssetPathToGUID(primary.Asset),"rollback preserves bytes and GUID");
        var update=ModelConversion.Run(scan,opts,true);
        Check(update.Backup!=null && File.ReadAllBytes(update.Backup).SequenceEqual(bytes) && File.Exists(update.Backup+".meta~"),"FBX + importer backups");
        Check(guid==AssetDatabase.AssetPathToGUID(primary.Asset) && primary.Prefab!=update.Prefab,"replace keeps GUID and does not overwrite existing Prefab");
        var after=AssetDatabase.LoadAssetAtPath<GameObject>(update.Asset).GetComponentInChildren<Renderer>().sharedMaterial;
        Check(AssetDatabase.GetAssetPath(after)==matPath && Mathf.Abs(after.color.g-.6f)<.001f,"edited material retained");
        opts.Binary=true;opts.Skeleton=false;opts.Shapes=false;opts.Prefab=false;
        var stat=ModelConversion.Run(scan,opts,false);
        Check(stat.Prefab==null && stat.BoneCount==0 && stat.ShapeCount==0 &&
            ((ModelImporter)AssetImporter.GetAtPath(stat.Asset)).animationType==ModelImporterAnimationType.None,"static mesh / no Prefab / no shapes");
        opts.Skeleton=true;
        opts.Silence=true;
        var silent=ModelConversion.Run(scan,opts,false);
        Check(silent.ShapeCount==1 && !silent.Human,"silence only when expression export disabled");
        if(ModelConversion.Descriptor!=null)
        {
            var single=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(silent.Asset));
            try
            {
                var descriptor=single.AddComponent(ModelConversion.Descriptor);
                AvatarFace.Setup(descriptor,"vrc.v_sil",null,new FaceSettings{viewpoint=false,eyes=false,blink=false});
                using var so=new SerializedObject(descriptor);
                Check(so.FindProperty("VisemeSkinnedMesh").objectReferenceValue==null,"silence alone never enables lip sync");
            }
            finally { UnityEngine.Object.DestroyImmediate(single); }
        }
        opts.Skeleton=opts.Silence=false;
        opts.Directory=folder;opts.Prefab=true;opts.Place=true;
        var external=ModelConversion.Run(scan,opts,false);
        Check(external.Asset==null && external.Prefab==null && File.Exists(external.File) && objects==scene.rootCount,"outside Assets exports only");
        opts.Silence=true;opts.SilenceName=" ";
        Expect<ArgumentException>(()=>ModelConversion.Run(scan,opts,false),"blank shape name validation");
        if(ModelConversion.Descriptor==null)
        {
            opts.Preset(TargetUse.VRChat);opts.Directory=path;
            Expect<InvalidOperationException>(()=>ModelConversion.Run(scan,opts,false),"SDK guard before export");
        }
        Check(!Directory.EnumerateFiles(full,".*.fbx").Any(),"no temporary FBX left");
        Debug.Log("REGRESSION_PASS "+checks);
    }
}
