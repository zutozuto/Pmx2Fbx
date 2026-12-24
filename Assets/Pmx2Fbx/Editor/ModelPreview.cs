using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    // Only instantiate the FBX model in Unity's temporary preview scene. A supplied
    // Prefab is read for face settings; its scripts and the user's scene never run here.
    internal sealed class PreviewRig : IDisposable
    {
        internal readonly PreviewRenderUtility Utility;
        internal readonly GameObject Root;
        internal readonly SkinnedMeshRenderer Skin;
        internal readonly Animator Animator;
        internal readonly Transform LeftEye,RightEye,LeftKnee,RightKnee;
        internal readonly string[] Shapes;
        internal readonly int[] Vowels;
        internal readonly int[] Visemes;
        internal readonly int Blink;
        internal readonly bool Human, SavedGaze;
        internal readonly Vector3? Viewpoint;
        internal readonly Bounds Body;
        internal readonly Vector3 FaceCenter;
        internal readonly float EyeDistance;
        internal readonly Quaternion[,] Gaze=new Quaternion[5,2];
        readonly Transform[] objects;
        readonly Vector3[] positions;
        readonly Quaternion[] rotations;
        readonly Vector3[] scales;
        readonly Dictionary<string,Transform> unique;
        readonly SkeletonBone[] reference;
        readonly List<(SkinnedMeshRenderer skin, Mesh mesh, Material[] materials)> snapshots=
            new List<(SkinnedMeshRenderer, Mesh, Material[])>();
        bool needsBake=true;
        AnimationClip framedClip;
        Bounds clipBounds, frameBounds;
        int previousShape=-1;
        bool disposed;

        internal PreviewRig(string source,string prefab)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(source);
            if (!asset || !(AssetImporter.GetAtPath(source) is ModelImporter importer))
                throw new InvalidOperationException("FBX");
            Utility=new PreviewRenderUtility();
            try
            {
                Root=Utility.InstantiatePrefabInScene(asset);
                Root.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
                Animator=Root.GetComponent<Animator>();
                Human=Animator && Animator.avatar && Animator.avatar.isValid && Animator.avatar.isHuman;
                if (Animator) Animator.enabled=false;
                reference=Human ? importer.humanDescription.skeleton : null;
                objects=Root.GetComponentsInChildren<Transform>(true);
                positions=objects.Select(t=>t.localPosition).ToArray();
                rotations=objects.Select(t=>t.localRotation).ToArray();
                scales=objects.Select(t=>t.localScale).ToArray();
                unique=objects.GroupBy(t=>t.name).Where(g=>g.Count()==1).ToDictionary(g=>g.Key,g=>g.First());
                var all=Root.GetComponentsInChildren<Renderer>(true);
                if (all.Length==0) throw new InvalidOperationException("Mesh");
                var bounds=all[0].bounds;
                foreach (var r in all)
                {
                    bounds.Encapsulate(r.bounds);
                    if (r is SkinnedMeshRenderer sk && sk.sharedMesh && sk.enabled)
                    {
                        // Editor camera renders can reuse a stale skinned vertex buffer when the
                        // timeline is idle. Bake each changed pose once for immediate feedback.
                        sk.updateWhenOffscreen=true;
                        sk.enabled=false;
                        snapshots.Add((sk,new Mesh{hideFlags=HideFlags.HideAndDontSave},sk.sharedMaterials));
                    }
                }
                Body=bounds;
                Skin=all.OfType<SkinnedMeshRenderer>().Where(s=>s.sharedMesh)
                    .OrderByDescending(s=>s.sharedMesh.blendShapeCount).FirstOrDefault();
                Shapes=Skin ? Enumerable.Range(0,Skin.sharedMesh.blendShapeCount).Select(Skin.sharedMesh.GetBlendShapeName).ToArray() : Array.Empty<string>();
                Transform Find(HumanBodyBones id,params string[] names)
                {
                    if (Human)
                    {
                        var mapped=Animator.GetBoneTransform(id);
                        if (mapped) return mapped;
                    }
                    foreach (string name in names)
                        if (unique.TryGetValue(name,out var found)) return found;
                    return null;
                }
                LeftEye=Find(HumanBodyBones.LeftEye,"左目","左眼","LeftEye","Eye.L","Eye_L");
                RightEye=Find(HumanBodyBones.RightEye,"右目","右眼","RightEye","Eye.R","Eye_R");
                LeftKnee=Find(HumanBodyBones.LeftLowerLeg);
                RightKnee=Find(HumanBodyBones.RightLowerLeg);
                if (LeftEye && RightEye)
                {
                    EyeDistance=Vector3.Distance(LeftEye.position,RightEye.position);
                    FaceCenter=(LeftEye.position+RightEye.position)*.5f-Vector3.up*EyeDistance*.15f;
                }
                int Match(IEnumerable<string> tokens)
                {
                    foreach (var token in tokens)
                    {
                        string key=RigPlan.Key(token);
                        for (int i=0;i<Shapes.Length;i++)
                        {
                            if (RigPlan.Key(Shapes[i])==key || Shapes[i].Split(new[]{" _ "},StringSplitOptions.None).Any(n=>RigPlan.Key(n)==key))
                                return i;
                        }
                    }
                    return -1;
                }
                Vowels=AvatarFace.VowelAliases.Select((names,i)=>Match(new[]{AvatarFace.StandardVowels[i]}.Concat(names))).ToArray();
                Visemes=Enumerable.Range(0,15).Select(i=>Array.IndexOf(Shapes,VisemePlan.Name(i))).ToArray();
                Blink=Match(AvatarFace.BlinkAliases);
                if (LeftEye && RightEye)
                {
                    var offsets=new[]{Quaternion.identity,Quaternion.Euler(-10,0,0),Quaternion.Euler(12,0,0),
                        Quaternion.Euler(0,-15,0),Quaternion.Euler(0,15,0)};
                    for (int j=0;j<2;j++)
                    {
                        var eye=j==0 ? LeftEye : RightEye;
                        for (int i=0;i<5;i++)
                            Gaze[i,j]=i==0 ? eye.localRotation : Quaternion.Inverse(eye.parent.rotation)*offsets[i]*eye.rotation;
                    }
                }
                var type=ModelConversion.Descriptor;
                var sourcePrefab=string.IsNullOrEmpty(prefab) || type==null ? null : AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
                var descriptor=sourcePrefab ? sourcePrefab.GetComponent(type) : null;
                if (descriptor)
                {
                    using var so=new SerializedObject(descriptor);
                    Viewpoint=so.FindProperty("ViewPosition")?.vector3Value;
                    var slots=so.FindProperty("VisemeBlendShapes");
                    var slotIds=VisemePlan.VowelSlots;
                    if (slots!=null && slots.isArray && slots.arraySize==15)
                        for (int i=0;i<5;i++)
                        {
                            var key=slots.GetArrayElementAtIndex(slotIds[i]).stringValue;
                            int index=Array.IndexOf(Shapes,key);
                            if (index>=0) Vowels[i]=index;
                        }
                    var eyes=so.FindProperty("customEyeLookSettings");
                    if (eyes!=null && so.FindProperty("enableEyeLook")?.boolValue==true)
                    {
                        var lids=eyes.FindPropertyRelative("eyelidsBlendshapes");
                        if (lids!=null && lids.isArray && lids.arraySize>0 && eyes.FindPropertyRelative("eyelidsSkinnedMesh")?.objectReferenceValue)
                        {
                            int index=lids.GetArrayElementAtIndex(0).intValue;
                            if ((uint)index<Shapes.Length) Blink=index;
                        }
                        if (eyes.FindPropertyRelative("leftEye")?.objectReferenceValue &&
                            eyes.FindPropertyRelative("rightEye")?.objectReferenceValue)
                        {
                            SavedGaze=true;
                            string[] labels={"Straight","Up","Down","Left","Right"};
                            for (int i=0;i<labels.Length;i++)
                            {
                                var pair=eyes.FindPropertyRelative("eyesLooking"+labels[i]);
                                for (int j=0;j<2;j++)
                                {
                                    var item=pair?.FindPropertyRelative(j==0 ? "left" : "right");
                                    if (item!=null) Gaze[i,j]=item.quaternionValue;
                                }
                            }
                        }
                    }
                }
            }
            catch { Dispose(); throw; }
        }

        internal void Apply(int shape=-1,float strength=100,int gaze=0,float bendLeft=0,float bendRight=0,
            bool rigPose=false,AnimationClip clip=null,float time=0)
        {
            needsBake=true;
            for (int i=0;i<objects.Length;i++)
            {
                var t=objects[i];
                t.localPosition=positions[i];
                t.localRotation=rotations[i];
                t.localScale=scales[i];
            }
            if (Skin && previousShape>=0) Skin.SetBlendShapeWeight(previousShape,0);
            previousShape=-1;
            if (clip)
            {
                if (framedClip!=clip)
                {
                    // Use one stable frame for the whole motion, including the lid of an open prop.
                    clipBounds=Body;
                    for (int i=0;i<=4;i++)
                    {
                        clip.SampleAnimation(Root,i*.25f*clip.length);
                        foreach (var part in snapshots)
                        {
                            part.skin.BakeMesh(part.mesh);
                            Include(ref clipBounds,part.mesh,part.skin.transform);
                        }
                    }
                    framedClip=clip;
                }
                clip.SampleAnimation(Root,Mathf.Clamp01(time)*clip.length);
                return;
            }
            if (rigPose && reference!=null)
            {
                foreach (var bone in reference)
                {
                    if (!unique.TryGetValue(bone.name,out var t)) continue;
                    t.localPosition=bone.position;
                    t.localRotation=bone.rotation;
                    t.localScale=bone.scale;
                }
            }
            if (Skin && (uint)shape<Shapes.Length)
            {
                Skin.SetBlendShapeWeight(shape,Mathf.Clamp(strength,0,100));
                previousShape=shape;
            }
            if (LeftEye && RightEye && (uint)gaze<5)
            {
                LeftEye.localRotation=Gaze[gaze,0];
                RightEye.localRotation=Gaze[gaze,1];
            }
            if (LeftKnee && bendLeft!=0) LeftKnee.rotation=Quaternion.AngleAxis(bendLeft,Root.transform.right)*LeftKnee.rotation;
            if (RightKnee && bendRight!=0) RightKnee.rotation=Quaternion.AngleAxis(bendRight,Root.transform.right)*RightKnee.rotation;
        }

        static void Include(ref Bounds bounds,Mesh mesh,Transform transform)
        {
            mesh.RecalculateBounds();
            Bounds b=mesh.bounds;
            for (int i=0;i<8;i++)
                bounds.Encapsulate(transform.TransformPoint(b.center + Vector3.Scale(b.extents,
                    new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1))));
        }

        static float Projection(Vector3 e,Vector3 axis)
            => Mathf.Abs(e.x*axis.x)+Mathf.Abs(e.y*axis.y)+Mathf.Abs(e.z*axis.z);

        internal void Camera(float aspect,float yaw,float tilt,float zoom,int focus)
        {
            var cam=Utility.camera;
            float radius=Mathf.Max(.01f,Body.extents.magnitude);
            Vector3 center=Body.center;
            float size=Mathf.Max(Body.extents.y,Mathf.Max(Body.extents.x,Body.extents.z)/aspect)*1.13f;
            if (focus==1 && EyeDistance>.0001f)
            {
                center=FaceCenter;
                size=EyeDistance*Mathf.Max(2.15f,2.5f/aspect);
            }
            if (focus==2 && LeftKnee && RightKnee)
            {
                center=(LeftKnee.position+RightKnee.position)*.5f-Vector3.forward*Body.size.y*.065f;
                size=Body.size.y*Mathf.Max(.36f,.36f/aspect);
            }
            var direction=Quaternion.Euler(-tilt,yaw,0)*Vector3.forward;
            cam.transform.rotation=Quaternion.LookRotation(-direction,Vector3.up);
            if (focus==0 || focus==3 || (focus==1 && EyeDistance<=.0001f))
            {
                Bounds b=focus==3 && framedClip ? clipBounds : frameBounds;
                center=b.center;
                radius=Mathf.Max(radius,b.extents.magnitude);
                size=Mathf.Max(Projection(b.extents,cam.transform.up),Projection(b.extents,cam.transform.right)/aspect)*1.11f;
            }
            cam.transform.position=center+direction*radius*3.25f;
            cam.nearClipPlane=radius*.001f;
            cam.farClipPlane=radius*9f;
            cam.orthographic=true;
            cam.orthographicSize=Mathf.Max(.001f,size/zoom);
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.19f,.22f,.28f,1);
            Utility.ambientColor=new Color(.62f,.65f,.71f);
            Utility.lights[0].intensity=1.05f;
            Utility.lights[0].transform.rotation=Quaternion.Euler(28,202,0);
            Utility.lights[1].intensity=.7f;
            Utility.lights[1].transform.rotation=Quaternion.Euler(-13,110,0);
        }

        internal Texture Render(Rect area,float yaw,float tilt,float zoom,int focus)
        {
            Utility.BeginPreview(area,GUIStyle.none);
            Texture frame=null;
            try
            {
                if (needsBake) frameBounds=Body;
                foreach (var part in snapshots)
                {
                    if (needsBake)
                    {
                        part.skin.BakeMesh(part.mesh);
                        Include(ref frameBounds,part.mesh,part.skin.transform);
                    }
                    for (int i=0;i<part.mesh.subMeshCount && i<part.materials.Length;i++)
                        if (part.materials[i])
                            Utility.DrawMesh(part.mesh,part.skin.transform.localToWorldMatrix,part.materials[i],i);
                }
                Camera(area.width/area.height,yaw,tilt,zoom,focus);
                needsBake=false;
                Utility.Render(true,false);
            }
            finally { frame=Utility.EndPreview(); }
            return frame;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            Utility?.Cleanup();
            foreach (var pair in snapshots) if (pair.mesh) UnityEngine.Object.DestroyImmediate(pair.mesh);
        }
    }

    internal sealed class ModelPreview : EditorWindow
    {
        [SerializeField] string model, prefab;
        [SerializeField] int language;
        [SerializeField] string[] clips=Array.Empty<string>();
        PreviewRig rig;
        AnimationClip[] animations;
        string[] shapeLabels;
        int focus, gaze, shape=-1, clipIndex;
        float yaw, tilt, zoom=1, strength=100, left, right, time;
        bool showPoint, pose, playing, dirty=true;
        double start;
        string problem;
        string T(string key) => PmxWords.Read(key,language);

        internal static void Open(string asset,string sourcePrefab,string[] animationPaths,int lang)
        {
            var window=GetWindow<ModelPreview>();
            window.titleContent=new GUIContent(PmxWords.Read("previewTitle",lang));
            window.minSize=new Vector2(398,434);
            window.CloseRig();
            window.model=asset;
            window.prefab=sourcePrefab;
            window.clips=animationPaths??Array.Empty<string>();
            window.language=lang;
            window.ChangeView(0);
            window.Show();
        }

        internal static bool ResolveSelection(GameObject obj,out string path,out string prefabPath)
        {
            path=prefabPath=null;
            if (!obj) return false;
            string selected=AssetDatabase.GetAssetPath(obj);
            if (string.IsNullOrEmpty(selected)) selected=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(obj);
            if (string.IsNullOrEmpty(selected)) return false;
            if (selected.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase)) path=selected;
            else if (selected.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))
            {
                var root=AssetDatabase.LoadAssetAtPath<GameObject>(selected);
                var original=root ? PrefabUtility.GetCorrespondingObjectFromOriginalSource(root) : null;
                if (!original) return false;
                path=AssetDatabase.GetAssetPath(original);
                prefabPath=selected;
            }
            return !string.IsNullOrEmpty(path) && path.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase);
        }

        internal static string[] FindClips(string path)
        {
            string folder=Path.GetDirectoryName(path).Replace('\\','/')+"/Animations/"+
                UnityMaterials.FileLabel(Path.GetFileNameWithoutExtension(path));
            return AssetDatabase.IsValidFolder(folder)
                ? AssetDatabase.FindAssets("t:AnimationClip",new[]{folder}).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p=>p.EndsWith(".anim",StringComparison.OrdinalIgnoreCase)).OrderBy(p=>p,StringComparer.Ordinal).ToArray()
                : Array.Empty<string>();
        }

        [MenuItem("Assets/PMX2FBX/Preview FBX or Prefab",true)]
        static bool CanPreview()
        {
            var obj=Selection.activeObject as GameObject;
            if (!obj) return false;
            var type=PrefabUtility.GetPrefabAssetType(obj);
            return type==PrefabAssetType.Model || type==PrefabAssetType.Variant;
        }

        [MenuItem("Assets/PMX2FBX/Preview FBX or Prefab",false,2051)]
        [MenuItem("PMX2FBX/预览选中的 FBX 或预制体",priority=20)]
        static void OpenSelection()
        {
            int lang=EditorPrefs.GetInt("PMX2FBX.Language",0);
            if (!ResolveSelection(Selection.activeObject as GameObject,out var path,out var prefabPath))
            {
                EditorUtility.DisplayDialog("Pmx2Fbx",PmxWords.Read("noPreview",lang),"OK");
                return;
            }
            Open(path,prefabPath,FindClips(path),lang);
        }

        void OnDisable() => CloseRig();
        void OnProjectChange() { CloseRig(); Repaint(); }

        void CloseRig()
        {
            playing=false;
            rig?.Dispose();
            rig=null;
            dirty=true;
            problem=null;
        }

        void ChangeView(int view)
        {
            focus=view;
            yaw=view==2 ? 55 : view==3 ? 32 : 0;
            tilt=view==3 ? 23 : 0;
            zoom=1;
            left=right=view==2 ? 35 : 0;
            playing=showPoint=pose=false;
            shape=-1;
            strength=100;
            gaze=clipIndex=0;
            time=0;
            dirty=true;
            Repaint();
        }

        void Update()
        {
            if (!playing) return;
            time=Mathf.PingPong((float)(EditorApplication.timeSinceStartup-start),1);
            dirty=true;
            Repaint();
        }

        void OnGUI()
        {
            if (rig==null && problem==null)
            {
                try
                {
                    rig=new PreviewRig(model,prefab);
                    animations=clips.Select(p=>AssetDatabase.LoadAssetAtPath<AnimationClip>(p)).Where(c=>c).ToArray();
                    shapeLabels=new[]{T("noExpression")}.Concat(rig.Shapes.Select(n=>n.Replace('/','／'))).ToArray();
                    if (focus==3 && animations.Length==0 || focus==2 && !(rig.LeftKnee && rig.RightKnee) ||
                        focus==1 && rig.EyeDistance<.0001f && rig.Shapes.Length==0) ChangeView(0);
                    if (shape>=rig.Shapes.Length) shape=-1;
                    clipIndex=Mathf.Clamp(clipIndex,0,Mathf.Max(0,animations.Length-1));
                }
                catch (Exception ex) { problem=ex.GetBaseException().Message; }
            }
            if (problem!=null)
            {
                EditorGUILayout.HelpBox(T("noPreview")+"\n"+problem,MessageType.Warning);
                if (GUILayout.Button(T("inspect"))) CloseRig();
                return;
            }
            float saved=EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth=100;
            try
            {
                using (new EditorGUILayout.VerticalScope(new GUIStyle{padding=new RectOffset(9,9,8,6)}))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(Path.GetFileName(model),EditorStyles.boldLabel);
                        if (GUILayout.Button(T("restore"),GUILayout.Width(75))) ChangeView(focus);
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string[] modes={T("body"),T("head"),T("legTest"),T("motion")};
                        for (int i=0;i<modes.Length;i++)
                        {
                            if (i==1 && rig.EyeDistance<.0001f && rig.Shapes.Length==0 ||
                                i==2 && !(rig.LeftKnee && rig.RightKnee) ||
                                i==3 && animations.Length==0) continue;
                            if (GUILayout.Toggle(focus==i,modes[i],"Button",GUILayout.Height(24)) && focus!=i) ChangeView(i);
                        }
                    }
                    Rect area=GUILayoutUtility.GetRect(40,120,GUILayout.ExpandWidth(true),GUILayout.ExpandHeight(true));
                    DrawModel(area);
                    GUILayout.Space(5);
                    EditorGUI.BeginChangeCheck();
                    if (focus==0 && rig.Human)
                        pose=GUILayout.Toolbar(pose ? 1 : 0,new[]{T("baseBtn"),T("poseBtn")},GUILayout.Height(22))==1;
                    if (focus==1) DrawFace();
                    if (focus==2)
                    {
                        left=EditorGUILayout.Slider(T("legL")+" °",left,0,100);
                        right=EditorGUILayout.Slider(T("legR")+" °",right,0,100);
                    }
                    if (focus==3)
                    {
                        int pick=EditorGUILayout.Popup(T("clip"),clipIndex,animations.Select(c=>c.name).ToArray());
                        if (pick!=clipIndex) { clipIndex=pick; time=0; playing=false; }
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            if (GUILayout.Button(playing ? T("stop") : T("play"),GUILayout.Width(64)))
                            {
                                playing=!playing;
                                start=EditorApplication.timeSinceStartup-time;
                            }
                            EditorGUI.BeginChangeCheck();
                            time=EditorGUILayout.Slider(time*100f,0,100)/100f;
                            if (EditorGUI.EndChangeCheck()) playing=false;
                        }
                    }
                    if (EditorGUI.EndChangeCheck()) { dirty=true; Repaint(); }
                    GUILayout.Label(T("previewHelp"),EditorStyles.wordWrappedMiniLabel);
                }
            }
            finally { EditorGUIUtility.labelWidth=saved; }
        }

        void DrawFace()
        {
            if (rig.Shapes.Length>0)
            {
                void ShapeButton(string label,int index,params GUILayoutOption[] size)
                {
                    bool active=shape==index && index>=0;
                    using (new EditorGUI.DisabledScope(index<0))
                        if (GUILayout.Toggle(active,label,"Button",size)!=active)
                        {
                            shape=active ? -1 : index;
                            strength=100;
                        }
                }
                if (rig.Visemes.All(index=>index>=0))
                {
                    for (int row=0;row<3;row++)
                        using (new EditorGUILayout.HorizontalScope())
                            for (int j=0;j<5;j++)
                            {
                                int slot=row*5+j;
                                ShapeButton(VisemePlan.Slots[slot],rig.Visemes[slot],GUILayout.Height(22));
                            }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        ShapeButton(T("testBlink"),rig.Blink,GUILayout.Width(99));
                        shape=EditorGUILayout.Popup(shape+1,shapeLabels)-1;
                    }
                }
                else
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        ShapeButton(T("testBlink"),rig.Blink,GUILayout.Height(24));
                        for (int i=0;i<5;i++) ShapeButton("AIUEO"[i].ToString(),rig.Vowels[i],GUILayout.Height(24));
                    }
                    shape=EditorGUILayout.Popup(T("shapeName"),shape+1,shapeLabels)-1;
                }
                using (new EditorGUI.DisabledScope(shape<0))
                    strength=EditorGUILayout.Slider(T("level")+" %",strength,0,100);
            }
            if (rig.LeftEye && rig.RightEye)
                gaze=GUILayout.Toolbar(gaze,new[]{T("straight"),T("up"),T("down"),T("left"),T("right")},GUILayout.Height(24));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (rig.Viewpoint.HasValue) showPoint=GUILayout.Toggle(showPoint,T("viewDot"));
                GUILayout.FlexibleSpace();
                if (rig.LeftEye && rig.RightEye) GUILayout.Label(T(rig.SavedGaze?"usingFace":"sampleFace"),EditorStyles.miniLabel);
            }
        }

        void DrawModel(Rect area)
        {
            if (area.width<2 || area.height<2) return;
            var e=Event.current;
            int id=GUIUtility.GetControlID(FocusType.Passive,area);
            EditorGUIUtility.AddCursorRect(area,MouseCursor.Orbit);
            if (e.type==EventType.MouseDown && area.Contains(e.mousePosition) && e.button==0)
            {
                GUIUtility.hotControl=id; e.Use();
            }
            if (e.type==EventType.MouseDrag && GUIUtility.hotControl==id)
            {
                yaw+=e.delta.x*.6f;
                tilt=Mathf.Clamp(tilt+e.delta.y*.5f,-85,85);
                e.Use(); Repaint();
            }
            if (e.type==EventType.MouseUp && GUIUtility.hotControl==id) { GUIUtility.hotControl=0; e.Use(); }
            if (e.type==EventType.ScrollWheel && area.Contains(e.mousePosition))
            {
                zoom=Mathf.Clamp(zoom*Mathf.Exp(-e.delta.y*.06f),.35f,5);
                e.Use(); Repaint();
            }
            if (e.type!=EventType.Repaint) return;
            try
            {
                if (dirty)
                {
                    rig.Apply(shape,strength,gaze,left,right,pose,focus==3 ? animations[clipIndex] : null,time);
                    dirty=false;
                }
                var texture=rig.Render(area,yaw,tilt,zoom,focus);
                GUI.DrawTexture(area,texture,ScaleMode.StretchToFill,false);
                if (focus==1 && showPoint && rig.Viewpoint.HasValue)
                {
                    Vector3 p=rig.Utility.camera.WorldToViewportPoint(rig.Root.transform.TransformPoint(rig.Viewpoint.Value));
                    var pt=new Vector3(area.x+area.width*p.x,area.yMax-area.height*p.y,0);
                    if (!area.Contains(pt)) return;
                    Handles.BeginGUI();
                    var oldColor=Handles.color;
                    Handles.color=new Color(.12f,.17f,.22f,.85f);
                    Handles.DrawSolidDisc(pt,Vector3.forward,7f);
                    Handles.color=new Color(.18f,1f,.91f);
                    Handles.DrawSolidDisc(pt,Vector3.forward,4f);
                    Handles.color=oldColor;
                    Handles.EndGUI();
                }
            }
            catch (Exception ex) { problem=ex.GetBaseException().Message; Repaint(); }
        }
    }
}
