// Optional integration checks with the three separately licensed sample files.
// Run in an isolated project. Set PMX2FBX_SAMPLE to their parent folder.
using System;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PMX2FBX;
using Object=UnityEngine.Object;

public static class Pmx2FbxSampleChecks
{
    static int checks;
    static void Test(bool ok,string text)
    {
        if(!ok) throw new Exception("Sample check failed: "+text);
        ++checks;
        Debug.Log("SAMPLE_OK "+text);
    }

    static string Input(string name)
    {
        string folder=Environment.GetEnvironmentVariable("PMX2FBX_SAMPLE");
        if (string.IsNullOrWhiteSpace(folder)) folder=File.ReadAllText("../modelpath.txt").Trim();
        return Path.Combine(folder,name+".pmx");
    }

    static ConvertResult WindowConvert(string name,string directory,TargetUse use,int language,bool copy,bool place,bool merge=false,bool disableVisemes=false)
    {
        var win=ScriptableObject.CreateInstance<PMX2FBXEditor>();
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        object Get(string key)=>win.GetType().GetField(key,flags).GetValue(win);
        try
        {
            win.LoadFile(Input(name),true);
            var settings=(ConvertSettings)Get("settings");
            var scan=(ModelScan)Get("scan");
            Test(scan!=null && (settings.Target==TargetUse.Prop)==(use==TargetUse.Prop),"preset "+name);
            settings.Preset(use);
            settings.Naming=language;
            if (use==TargetUse.VRChat) Test(settings.GenerateVisemes,"VRChat visemes on by default");
            if (disableVisemes) settings.Face.vowels=false;
            settings.Face.right=17;
            settings.Directory=directory;
            settings.Place=place;
            settings.Textures=copy;
            settings.MergeByTexture=merge;
            int count=EditorSceneManager.GetActiveScene().rootCount;
            var sw=System.Diagnostics.Stopwatch.StartNew();
            win.GetType().GetMethod("Convert",flags).Invoke(win,null);
            var result=(ConvertResult)Get("result");
            Debug.Log("SAMPLE_CONVERT "+name+" "+language+" ms "+sw.ElapsedMilliseconds+" "+result?.Report);
            Test(Get("failure")==null && result!=null && File.Exists(result.File),"conversion "+name+" "+Get("failure"));
            Test(result.Placed==place && EditorSceneManager.GetActiveScene().rootCount==count+(place?1:0),"scene placement");
            Test(result.Prefab!=null && AssetDatabase.LoadAssetAtPath<GameObject>(result.Prefab),"saved Prefab");
            var sk=AssetDatabase.LoadAssetAtPath<GameObject>(result.Prefab).GetComponentInChildren<SkinnedMeshRenderer>();
            var plan=merge ? scan.ByTexture : new MaterialPlan(scan.Model.Materials);
            var mesh=sk.sharedMesh;
            Test(result.MaterialSlots==plan.Count && result.MaterialCount==plan.Count && mesh.subMeshCount==plan.Count &&
                sk.sharedMaterials.Length==plan.Count && sk.sharedMaterials.All(m=>m) && sk.sharedMaterials.Distinct().Count()==plan.Count,
                name+" merge "+merge+" slots, unique materials and submeshes "+plan.Count);
            var indices=new int[plan.Count];
            for(int i=0;i<scan.Model.Materials.Length;i++)
                if(plan.SlotByPart[i]>=0) indices[plan.SlotByPart[i]]+=scan.Model.Materials[i].FaceCount;
            Test(Enumerable.Range(0,plan.Count).All(i=>mesh.GetIndexCount(i)==indices[i]),"all imported submesh triangle counts match their parts");
            if(place)
            {
                Undo.PerformUndo();
                Test(EditorSceneManager.GetActiveScene().rootCount==count,"undo scene placement");
            }
            return result;
        }
        finally { Object.DestroyImmediate(win); }
    }

    static void Face(GameObject go,SkinnedMeshRenderer sk,int lang)
    {
        var desc=go.GetComponent(ModelConversion.Descriptor);
        Test(desc!=null,"Descriptor saved");
        using var so=new SerializedObject(desc);
        Vector3 view=so.FindProperty("ViewPosition").vector3Value;
        Test(Mathf.Abs(view.y-1.3239f)<.002f && view.z>.05f && view.z<.09f,"viewpoint "+view.ToString("F5"));
        var slots=so.FindProperty("VisemeBlendShapes");
        var keys=Enumerable.Range(0,slots.arraySize).Select(i=>slots.GetArrayElementAtIndex(i).stringValue).ToArray();
        var mesh=sk.sharedMesh;
        Debug.Log("SAMPLE_SLOTS "+lang+" "+string.Join(" / ",keys));
        var sync=so.FindProperty("lipSync");
        Test(sync.enumNames[sync.enumValueIndex]=="VisemeBlendShape" &&
            so.FindProperty("VisemeSkinnedMesh").objectReferenceValue==sk,"SDK mode and Face Mesh persisted");
        string[] expected="sil PP FF TH DD kk CH SS nn RR aa E ih oh ou".Split(' ');
        Type enumType=null;
        for(var type=desc.GetType();type!=null;type=type.BaseType)
            if((enumType=type.GetNestedType("Viseme",BindingFlags.Public|BindingFlags.NonPublic))!=null) break;
        Test(enumType!=null && expected.Select((n,i)=>Enum.GetName(enumType,i)==n).All(v=>v),"installed SDK viseme enum order");
        Test(keys.SequenceEqual(expected.Select(k=>"vrc.v_"+k)) && keys.All(k=>mesh.GetBlendShapeIndex(k)>=0),
            "15 matching canonical names, exact case and order");
        Test(keys.Distinct().Count()==15,"15 unique SDK references");
        var deltas=new List<Vector3[]>();
        foreach(var name in keys)
        {
            var d=new Vector3[mesh.vertexCount];
            mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex(name),0,d,null,null);
            deltas.Add(d);
        }
        Test(deltas.Skip(1).All(d=>d.Any(x=>x.sqrMagnitude>1e-10f)),"14 active speaking shapes");
        Test(deltas.Select((d,j)=>deltas.Take(j).All(prev=>d.Where((x,k)=>(prev[k]-x).sqrMagnitude>1e-12f).Any())).All(v=>v),
            "all 15 vertex delta fields differ");
        Test(deltas.Skip(1).Take(9).All(d=>!d.Where((v,i)=>v.sqrMagnitude>0 && deltas.Skip(10).All(vowel=>vowel[i].sqrMagnitude==0)).Any()),
            "no consonant motion outside original vowel vertices");
        if(lang==0)
        {
            var a=new Vector3[mesh.vertexCount];
            string[] original={"あ","え","い","お","う"};
            Test(original.Select((n,i)=>{
                mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex(n),0,a,null,null);
                return a.SequenceEqual(deltas[10+i]);
            }).All(v=>v),"original five vowels preserved in VRC order");
        }
        var eye=so.FindProperty("customEyeLookSettings");
        Test(so.FindProperty("enableEyeLook").boolValue && eye.FindPropertyRelative("eyelidsSkinnedMesh").objectReferenceValue==sk,"eye and blink renderer");
        int blink=eye.FindPropertyRelative("eyelidsBlendshapes").GetArrayElementAtIndex(0).intValue;
        Test(blink>=0 && mesh.GetBlendShapeName(blink).Contains("まばたき"),"blink key");
        var temp=new Mesh();
        try
        {
            sk.BakeMesh(temp);
            var rest=temp.vertices;
            sk.SetBlendShapeWeight(blink,100);
            sk.BakeMesh(temp);
            var changed=temp.vertices;
            var ids=Enumerable.Range(0,rest.Length).Where(i=>(changed[i]-rest[i]).sqrMagnitude>1e-10f).ToArray();
            int a=ids.Count(i=>rest[i].x<0),b=ids.Length-a;
            Test(a>200 && b>200,"bilateral blink "+a+"/"+b);
            sk.SetBlendShapeWeight(blink,0);
            foreach(var side in new[]{"left","right"})
            {
                var bone=(Transform)eye.FindPropertyRelative(side+"Eye").objectReferenceValue;
                int boneIndex=Array.IndexOf(sk.bones,bone);
                var weights=mesh.boneWeights;
                var subset=Enumerable.Range(0,weights.Length).Where(i=>weights[i].boneIndex0==boneIndex && weights[i].weight0>.5f).ToArray();
                Test(subset.Length>100,"eye vertices "+side);
                var original=bone.localRotation;
                foreach(var gaze in new[]{"Straight","Up","Down","Left","Right"})
                {
                    var record=eye.FindPropertyRelative("eyesLooking"+gaze);
                    bone.localRotation=record.FindPropertyRelative(side).quaternionValue;
                    sk.BakeMesh(temp);
                    var verts=temp.vertices;
                    var shift=Vector3.zero;
                    float worst=0;
                    foreach(int i in subset)
                    {
                        var delta=sk.transform.TransformVector(verts[i]-rest[i]);
                        shift+=delta;
                        worst=Mathf.Max(worst,delta.magnitude);
                    }
                    shift/=subset.Length;
                    bool valid=gaze=="Straight" ? worst<1e-6f : gaze=="Up" ? shift.y>0 :
                        gaze=="Down" ? shift.y<0 : gaze=="Left" ? shift.x<0 : shift.x>0;
                    Test(valid && !record.FindPropertyRelative("linked").boolValue,side+" gaze "+gaze+" "+shift.ToString("F5"));
                    bone.localRotation=original;
                }
            }
        }
        finally { Object.DestroyImmediate(temp); }
    }

    static void Avatar(ConvertResult result,int lang,bool merge=false)
    {
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(result.Prefab);
        Test(ModelPreview.ResolveSelection(prefab,out var fbxPath,out var prefabPath) && fbxPath==result.Asset && prefabPath==result.Prefab,
            "reopen avatar and its saved face settings");
        var go=Object.Instantiate(prefab);
        try
        {
            var sk=go.GetComponentInChildren<SkinnedMeshRenderer>();
            var animator=go.GetComponent<Animator>();
            var mesh=sk.sharedMesh;
            var importer=(ModelImporter)AssetImporter.GetAtPath(result.Asset);
            Test(animator && animator.avatar && animator.avatar.isHuman && animator.avatar.isValid && result.Human,"valid Humanoid");
            Test(result.Matched==53 && result.BoneCount==625 && mesh.triangles.Length/3==95290,"53 mapped, 625 bones, 95290 triangles");
            Test(result.MaterialCount==(merge?15:35) && result.Textured==(lang==0?(merge?13:33):0),"materials "+result.MaterialCount+" textured "+result.Textured);
            if(!merge)
                Test(sk.sharedMaterials[0]!=sk.sharedMaterials[1] && sk.sharedMaterials[0].mainTexture==sk.sharedMaterials[1].mainTexture,"independent edits on same atlas");
            else
                Test(sk.sharedMaterials.Select(m=>m.mainTexture).Where(t=>t).Distinct().Count()==13,"one slot per main texture");
            if(lang==0)
            {
                int red=merge?10:21, clock=merge?12:27;
                Test(sk.sharedMaterials[red].mainTexture==null && sk.sharedMaterials[clock].mainTexture==null,"intentional untextured materials");
                Test(Directory.GetFiles(Path.Combine(Path.GetDirectoryName(result.File),"Textures"),"*.png").Length==13,"only 13 referenced textures copied");
                Test(Mathf.Abs(sk.sharedMaterials[red].color.a-.3f)<.01f && Mathf.Abs(sk.sharedMaterials[clock].color.a-.2f)<.01f,"translucent material opacity");
            }
            Test(result.ShapeCount==(result.Vrc?125:111) && mesh.GetBlendShapeIndex("vrc.v_sil")>=0 &&
                (result.Vrc ? result.VisemeCount==15 : mesh.GetBlendShapeIndex("vrc.v_PP")==-1),"mode-specific shape count "+result.ShapeCount);
            Test(importer.importBlendShapeNormals==ModelImporterNormals.None,"stable base normals");
            Test((sk.transform.lossyScale-Vector3.one).magnitude<.0001f && sk.bones.All(t=>t && (t.lossyScale-Vector3.one).magnitude<.001f),
                "unit mesh and bone scale");
            int silence=mesh.GetBlendShapeIndex("vrc.v_sil");
            var verts=new Vector3[mesh.vertexCount]; var normals=new Vector3[mesh.vertexCount];
            mesh.GetBlendShapeFrameVertices(silence,0,verts,normals,null);
            Test(verts.All(v=>v.sqrMagnitude<=(result.Vrc?1e-12f:0f)) && normals.All(n=>n.sqrMagnitude==0),"neutral silent shape");
            if(lang==0)
            {
                mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex("笑い"),0,verts,normals,null);
                Test(verts.Any(v=>v.sqrMagnitude>0) && normals.All(n=>n.sqrMagnitude==0),"combined smile moves vertices");
                mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex("あ"),0,verts,normals,null);
                Test(verts.Max(v=>v.magnitude)>.01f && normals.All(n=>n.sqrMagnitude==0),"A vowel changes position only");
            }
            using (var so=new SerializedObject(importer))
            {
                var tool=typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.AvatarSetupTool");
                var valid=(bool)tool.GetMethod("IsPoseValidOnInstance").Invoke(null,new object[]{AssetDatabase.LoadAssetAtPath<GameObject>(result.Asset),so});
                Test(valid,"Unity T-pose validation");
            }
            var temp=new Mesh();
            try
            {
                foreach(var id in new[]{HumanBodyBones.LeftLowerLeg,HumanBodyBones.RightLowerLeg})
                {
                    Transform knee=animator.GetBoneTransform(id);
                    var rotation=knee.localRotation;
                    sk.BakeMesh(temp); var before=temp.vertices;
                    knee.rotation=Quaternion.AngleAxis(45f,Vector3.right)*knee.rotation;
                    sk.BakeMesh(temp); var after=temp.vertices;
                    int moved=before.Where((v,i)=>(v-after[i]).sqrMagnitude>1e-10f).Count();
                    Test(moved>900,"knee "+id+" "+knee.name+" moved "+moved);
                    knee.localRotation=rotation;
                }
            }
            finally { Object.DestroyImmediate(temp); }
            if(ModelConversion.Descriptor!=null) Face(go,sk,lang);
        }
        finally { Object.DestroyImmediate(go); }
    }

    static void Props(string folder,bool merge=false)
    {
        var gun=WindowConvert("枪",folder,TargetUse.Prop,0,true,false,merge);
        Test(!gun.Human && !gun.Vrc && gun.ShapeCount==0 && gun.BoneCount==14 && gun.MaterialCount==3 && gun.Textured==3,"gun");
        var box=WindowConvert("箱子",folder,TargetUse.Prop,0,true,false,merge);
        Test(!box.Human && !box.Vrc && box.ShapeCount==0 && box.BoneCount==29 && box.MaterialCount==(merge?1:2) &&
            box.Textured==(merge?1:2) && box.Clips.Length==1,"case");
        Test(ModelPreview.FindClips(box.Asset).SequenceEqual(box.Clips),"reopen animation from FBX");
        var go=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(box.Prefab));
        var temp=new Mesh();
        try
        {
            var sk=go.GetComponentInChildren<SkinnedMeshRenderer>();
            var lid=sk.bones.First(x=>x.name=="suitcaselip01");
            var animation=AssetDatabase.LoadAssetAtPath<AnimationClip>(box.Clips[0]);
            var rest=lid.localRotation;
            sk.BakeMesh(temp);
            var before=temp.vertices;
            foreach(float t in new[]{0f,.5f,1f,0f})
            {
                animation.SampleAnimation(go,t);
                sk.BakeMesh(temp);
                var after=temp.vertices;
                int moved=before.Where((v,i)=>(v-after[i]).sqrMagnitude>1e-10f).Count();
                float angle=Quaternion.Angle(lid.localRotation,rest);
                Test((t==0 ? moved==0 : moved>1000) && Mathf.Abs(angle-90*t)<.1f,"case lid time "+t+" angle "+angle+" moved "+moved);
            }
        }
        finally { Object.DestroyImmediate(go);Object.DestroyImmediate(temp); }
    }

    static void SwitchModes(string folder)
    {
        var scan=new ModelScan(Input("箱子"));
        var opts=new ConvertSettings();
        opts.Preset(TargetUse.Prop);
        opts.Directory=folder+"/Switch";
        opts.Textures=opts.Prefab=opts.Place=false;
        var a=ModelConversion.Run(scan,opts,false);
        Material First(ConvertResult r)=>AssetDatabase.LoadAssetAtPath<GameObject>(r.Asset).GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterials[0];
        var original=First(a);
        string path=AssetDatabase.GetAssetPath(original);
        original.color=new Color(.2f,.6f,.7f,1f);
        EditorUtility.SetDirty(original);
        AssetDatabase.SaveAssetIfDirty(original);
        opts.MergeByTexture=true;
        opts.Binary=false;
        var b=ModelConversion.Run(scan,opts,true);
        Test(a.Asset==b.Asset && a.MaterialSlots==2 && b.MaterialSlots==1 && b.MaterialCount==1 && b.Textured==0 &&
            File.ReadLines(b.File).First().StartsWith("; FBX"),"overwrite with merged ASCII FBX without copying textures");
        Test(AssetDatabase.GetAssetPath(First(b))!=path && Mathf.Abs(AssetDatabase.LoadAssetAtPath<Material>(path).color.g-.6f)<.001f,
            "merged material leaves previous edits intact");
        opts.MergeByTexture=false;
        opts.Binary=true;
        var c=ModelConversion.Run(scan,opts,true);
        Test(c.MaterialSlots==2 && c.MaterialCount==2 && AssetDatabase.GetAssetPath(First(c))==path &&
            Mathf.Abs(First(c).color.g-.6f)<.001f,"return to independent binary FBX preserves edited material");
    }

    public static void Run()
    {
        checks=0;
        string folder="Assets/Verify_"+Guid.NewGuid().ToString("N").Substring(0,6);
        bool vr=ModelConversion.Descriptor!=null;
        Test(!ExportFile.HasSDK,"independent of Autodesk FBX SDK");
        for(int i=0;i<(vr?3:1);i++)
        {
            var result=WindowConvert("阿芙2.0",folder+"/Names"+i,vr?TargetUse.VRChat:TargetUse.Character,i,i==0,i==0);
            Test(result.Vrc==vr,"VRChat mode");
            Avatar(result,i);
        }
        Props(folder);
        var merged=WindowConvert("阿芙2.0",folder+"/Merged",vr?TargetUse.VRChat:TargetUse.Character,0,true,false,true);
        Avatar(merged,0,true);
        Props(folder+"/Merged",true);
        SwitchModes(folder);
        if(vr)
        {
            var off=WindowConvert("阿芙2.0",folder+"/NoVisemes",TargetUse.VRChat,2,false,false,false,true);
            var pf=AssetDatabase.LoadAssetAtPath<GameObject>(off.Prefab);
            using var so=new SerializedObject(pf.GetComponent(ModelConversion.Descriptor));
            Test(off.ShapeCount==111 && off.VisemeCount==-1 && so.FindProperty("VisemeSkinnedMesh").objectReferenceValue==null,
                "disable visemes leaves the manual silence setting and no lip sync");
        }
        Debug.Log("SAMPLE_PASS "+checks+" VRChat "+vr+" "+folder);
    }
}
