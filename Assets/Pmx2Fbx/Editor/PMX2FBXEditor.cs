using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PMX2FBX
{
    public sealed partial class PMX2FBXEditor : EditorWindow
    {
        public enum Language { 汉语, 日语, 韩语, 英语 }
        public Language _lang;
        const string LangPref = "PMX2FBX.Language";
        [SerializeField] ConvertSettings settings = new ConvertSettings();
        [SerializeField] string source = "";
        [SerializeField] bool rigOpen, moreOpen, faceOpen=true, logOpen;
        [SerializeField] Vector2 scroll;
        [NonSerialized] ModelScan scan;
        [NonSerialized] ConvertResult result;
        bool busy, cancelled, sdk, isDark, settingsChanged;
        string lastDirectory, lastSource, resolvedAbsolute;
        bool lastSubfolder;
        int lastLanguage=-1;
        string failure, readError, pathIssue, resolved;
        bool inside;
        GUIStyle card, headerTitle, cap, note, summary, tab, small, action, field, fold, drop;
        Texture2D normal, hover, active;
        Color surface, background, line, ink, accent, secondary, warn, success;
        string T(string key) => PmxWords.Read(key,(int)_lang);
        GUIContent Text(string key) => new GUIContent(T(key),T(key+"Tip"));
        static string LastPart(string text,int max) => text.Length<=max ? text : "…"+text.Substring(text.Length-max+1);

        [MenuItem("PMX2FBX/PMX2FBX Converter",priority=0)]
        public static void Open()
        {
            var window=GetWindow<PMX2FBXEditor>(false,"Pmx2Fbx 2.1");
            window.minSize=new Vector2(410,435);
            window.Show();
        }

        [MenuItem("Assets/PMX2FBX/Convert PMX",true)]
        static bool HasPmx() => AssetDatabase.GetAssetPath(Selection.activeObject).EndsWith(".pmx",StringComparison.OrdinalIgnoreCase);

        [MenuItem("Assets/PMX2FBX/Convert PMX",false,2050)]
        static void OpenSelected()
        {
            string file=AssetDatabase.GetAssetPath(Selection.activeObject);
            Open();
            GetWindow<PMX2FBXEditor>().LoadFile(file,true);
        }

        void OnEnable()
        {
            minSize=new Vector2(410,435);
            _lang=(Language)Mathf.Clamp(EditorPrefs.GetInt(LangPref,0),0,3);
            sdk=ModelConversion.Descriptor!=null;
            if (!string.IsNullOrEmpty(source))
                EditorApplication.delayCall+=Reload;
        }

        void OnFocus() { lastLanguage=-1; }

        void OnDisable()
        {
            EditorApplication.delayCall-=Reload;
            EditorApplication.delayCall-=Convert;
            busy=false;
            ReleaseStyles();
        }

        void Reload()
        {
            if (this && !busy && !string.IsNullOrEmpty(source)) LoadFile(source,false);
        }

        void ReleaseStyles()
        {
            if (normal) DestroyImmediate(normal);
            if (hover) DestroyImmediate(hover);
            if (active) DestroyImmediate(active);
            card=null;
        }

        static Texture2D Solid(Color color)
        {
            var tex=new Texture2D(1,1){hideFlags=HideFlags.HideAndDontSave};
            tex.SetPixel(0,0,color);
            tex.Apply();
            return tex;
        }

        void Styles()
        {
            if (card!=null && normal && isDark==EditorGUIUtility.isProSkin) return;
            ReleaseStyles();
            isDark=EditorGUIUtility.isProSkin;
            Color Pair(Color dark,Color light) => isDark ? dark : light;
            background=Pair(new Color32(43,45,49,255),new Color32(224,227,232,255));
            surface=Pair(new Color32(56,59,64,255),new Color32(244,246,249,255));
            line=Pair(new Color32(82,86,94,255),new Color32(199,205,216,255));
            ink=Pair(new Color32(241,244,248,255),new Color32(27,38,53,255));
            secondary=Pair(new Color32(195,202,211,255),new Color32(61,77,98,255));
            accent=Pair(new Color32(127,197,255,255),new Color32(18,87,159,255));
            warn=Pair(new Color32(255,205,125,255),new Color32(142,69,7,255));
            success=Pair(new Color32(116,224,189,255),new Color32(12,108,77,255));
            card=new GUIStyle {padding=new RectOffset(12,12,9,10),margin=new RectOffset(10,10,4,4)};
            headerTitle=new GUIStyle(EditorStyles.boldLabel){fontSize=17,fixedHeight=24,normal={textColor=ink}};
            cap=new GUIStyle(EditorStyles.boldLabel){fontSize=13,fixedHeight=21,normal={textColor=ink}};
            small=new GUIStyle(EditorStyles.label){fontSize=11,fixedHeight=18,clipping=TextClipping.Clip,normal={textColor=secondary}};
            note=new GUIStyle(small){wordWrap=true,fixedHeight=0,stretchHeight=false};
            summary=new GUIStyle(EditorStyles.label){fontSize=12,wordWrap=true,fixedHeight=0,normal={textColor=ink}};
            tab=new GUIStyle(EditorStyles.miniButton){fixedHeight=28,fontSize=12,alignment=TextAnchor.MiddleCenter};
            field=new GUIStyle(GUI.skin.button){fixedHeight=22,fontSize=12};
            fold=new GUIStyle(EditorStyles.foldout){fontSize=12,fontStyle=FontStyle.Bold,fixedHeight=20};
            drop=new GUIStyle(EditorStyles.label){normal={textColor=accent},alignment=TextAnchor.MiddleCenter,fontSize=13,wordWrap=true};
            normal=Solid(new Color32(29,104,187,255));
            hover=Solid(new Color32(32,118,207,255));
            active=Solid(new Color32(23,83,155,255));
            action=new GUIStyle()
            {
                fontSize=14,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,
                normal={background=normal,textColor=Color.white},hover={background=hover,textColor=Color.white},
                active={background=active,textColor=Color.white},focused={background=normal,textColor=Color.white},
                padding=new RectOffset(8,8,4,4),border=new RectOffset(),fixedHeight=34
            };
        }

        internal void LoadFile(string path,bool autoPreset)
        {
            source=Path.GetFullPath(path);
            scan=null;
            readError=null;
            ClearResult();
            try
            {
                if (!Application.isBatchMode) EditorUtility.DisplayProgressBar("Pmx2Fbx",T("read"),.35f);
                scan=new ModelScan(source);
                if (autoPreset)
                {
                    TargetUse suggested=scan.LooksHuman ? (settings.WantsVrc ? TargetUse.VRChat : TargetUse.Character) : TargetUse.Prop;
                    if (suggested!=settings.Target) settings.Preset(suggested);
                    else { settings.Left=LegChoice.Auto; settings.Right=LegChoice.Auto; }
                }
                scan.Select(settings.Naming,settings.Left,settings.Right);
            }
            catch (Exception ex) { readError=ex.GetBaseException().Message; }
            finally { if (!Application.isBatchMode) EditorUtility.ClearProgressBar(); }
            scroll=Vector2.zero;
            Repaint();
        }

        void ClearResult()
        {
            result=null; failure=null; cancelled=logOpen=settingsChanged=false;
        }

        void Preset(TargetUse use)
        {
            settings.Preset(use);
            ClearResult();
            faceOpen=true;
            rigOpen=moreOpen=false;
            scan?.Select(settings.Naming,settings.Left,settings.Right);
        }

        void DropFile(Rect rect)
        {
            var e=Event.current;
            if (busy || (e.type!=EventType.DragUpdated && e.type!=EventType.DragPerform) || !rect.Contains(e.mousePosition)) return;
            string path=DragAndDrop.paths.Length==1 ? DragAndDrop.paths[0] : null;
            bool valid=path!=null && path.EndsWith(".pmx",StringComparison.OrdinalIgnoreCase) && File.Exists(path);
            DragAndDrop.visualMode=valid ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
            if (valid && e.type==EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                GUI.FocusControl(null);
                LoadFile(path,true);
                e.Use();
                GUIUtility.ExitGUI();
            }
            e.Use();
        }

        void ResolvePath(bool checkDisk=false)
        {
            // Avoid polling local or network paths on every IMGUI layout and repaint.
            if (!checkDisk && lastDirectory==settings.Directory && lastSource==source &&
                lastSubfolder==settings.Subfolder && lastLanguage==(int)_lang) return;
            lastDirectory=settings.Directory;
            lastSource=source;
            lastSubfolder=settings.Subfolder;
            lastLanguage=(int)_lang;
            pathIssue=null; inside=false; resolved=resolvedAbsolute=null;
            try
            {
                string abs=resolvedAbsolute=settings.OutputFolder(source);
                string rel=OutputPath.AssetPath(abs);
                inside=rel!=null;
                resolved=rel??abs;
                if (inside && rel.Split('/').Any(p=>p.StartsWith(".",StringComparison.Ordinal) || p.EndsWith("~",StringComparison.Ordinal)))
                    pathIssue=T("badPath");
            }
            catch (Exception) { pathIssue=T("badPath"); }
        }

        string Problem()
        {
            if (!string.IsNullOrEmpty(readError)) return T("readError")+"   "+readError;
            if (pathIssue!=null) return pathIssue;
            if (settings.WantsVrc && !sdk) return T("sdkMissing");
            if (settings.WantsVrc && !inside) return T("outside");
            if (!settings.GenerateVisemes && settings.Silence && !RigPlan.ValidName(settings.SilenceName)) return T("badSil");
            if (scan==null) return null;
            if (settings.Skeleton && scan.SkinError!=null) return T("badRig")+"  "+scan.SkinError;
            if (settings.WantsVrc && (!settings.WantsHuman || scan.Plan==null || scan.Plan.NeedsChoice || scan.Required.Count>0)) return T("vrcBlocked");
            return null;
        }

        void Convert()
        {
            if (!this) return;
            try
            {
                ClearResult();
                ResolvePath(true);
                if (scan==null || !scan.Current(source)) { failure=T("missingFile"); return; }
                scan.Select(settings.Naming,settings.Left,settings.Right);
                var problem=Problem();
                if (problem!=null) { failure=problem; return; }
                string path=ModelConversion.Destination(source,settings);
                bool replace=false;
                if (File.Exists(path) && !Application.isBatchMode)
                {
                    int choice=EditorUtility.DisplayDialogComplex(T("duplicate"),path+"\n\n"+T("overwriteTip"),
                        T("saveCopy"),T("cancel"),T("replace"));
                    if (choice==1) { cancelled=true; return; }
                    replace=choice==2;
                }
                void Progress(int stage,float value,bool canCancel)
                {
                    if (Application.isBatchMode) return;
                    string message=T("stage"+stage);
                    if (canCancel)
                    {
                        if (EditorUtility.DisplayCancelableProgressBar("Pmx2Fbx",message,value))
                            throw new OperationCanceledException();
                    }
                    else EditorUtility.DisplayProgressBar("Pmx2Fbx",message,value);
                }
                result=new ConvertResult();
                ModelConversion.Run(scan,settings,replace,Progress,result);
            }
            catch (OperationCanceledException) { cancelled=true; result=null; }
            catch (Exception ex)
            {
                failure=ex.GetBaseException().Message;
                result?.Note(failure);
                Debug.LogWarning("[Pmx2Fbx] "+ex);
            }
            finally
            {
                busy=false;
                if (!Application.isBatchMode) EditorUtility.ClearProgressBar();
                scroll=Vector2.zero;
                Repaint();
            }
        }

        void OnGUI()
        {
            Styles();
            ResolvePath();
            if ((Event.current.type==EventType.DragUpdated || Event.current.type==EventType.DragPerform) && DragAndDrop.paths.Length==1 &&
                DragAndDrop.paths[0].EndsWith(".pmx",StringComparison.OrdinalIgnoreCase)) DropFile(new Rect(0,0,position.width,position.height));
            EditorGUI.DrawRect(new Rect(0,0,position.width,position.height),background);
            float width=EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth=Mathf.Clamp(position.width*.36f,140,205);
            try
            {
                using (new EditorGUI.DisabledScope(busy))
                {
                    Header();
                    scroll=GUILayout.BeginScrollView(scroll,false,false,GUIStyle.none,GUI.skin.verticalScrollbar);
                    GUILayout.Space(3);
                    if (result!=null || failure!=null || cancelled) DrawResult();
                    string oldDirectory=settings.Directory;
                    EditorGUI.BeginChangeCheck();
                    DrawInput();
                    DrawTarget();
                    DrawOutput();
                    if (settings.WantsVrc && sdk && inside) DrawFace();
                    DrawRig();
                    DrawMore();
                    scan?.Select(settings.Naming,settings.Left,settings.Right);
                    if (EditorGUI.EndChangeCheck() || oldDirectory!=settings.Directory)
                    {
                        if (failure!=null || cancelled) ClearResult();
                        else if (result!=null) settingsChanged=true;
                    }
                    GUILayout.Space(7);
                    GUILayout.EndScrollView();
                    DrawFooter();
                }
            }
            finally { EditorGUIUtility.labelWidth=width; }
        }

        void Header()
        {
            GUILayout.Space(7);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(11);
                GUILayout.Label("Pmx2Fbx",headerTitle,GUILayout.Width(92));
                GUILayout.Label("2.1",new GUIStyle(cap){normal={textColor=accent}},GUILayout.Width(32));
                if (position.width>450) GUILayout.Label("by ずっと子都",small);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(T("default"),EditorStyles.miniButton,GUILayout.Height(21)))
                {
                    string path=settings.Directory;
                    settings=new ConvertSettings{Directory=path};
                    Preset(scan!=null && !scan.LooksHuman ? TargetUse.Prop : TargetUse.Character);
                }
                var language=(Language)EditorGUILayout.Popup((int)_lang,PmxWords.Names,GUILayout.Width(83),GUILayout.Height(21));
                if (_lang!=language)
                {
                    _lang=language;
                    EditorPrefs.SetInt(LangPref,(int)_lang);
                }
                GUILayout.Space(12);
            }
            GUILayout.Space(4);
        }

        void BeginCard(Color? marker=null)
        {
            Rect area=EditorGUILayout.BeginVertical(card);
            if (Event.current.type!=EventType.Repaint) return;
            EditorGUI.DrawRect(area,surface);
            if (marker.HasValue) EditorGUI.DrawRect(new Rect(area.x,area.y,3,area.height),marker.Value);
        }

        void Hint(string message,bool warning=false)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            var style=warning ? new GUIStyle(note){normal={textColor=warn}} : note;
            GUILayout.Label(message,style);
        }

        bool Toggle(string label,bool value)
            => GUILayout.Toggle(value,Text(label),EditorStyles.toggle,GUILayout.Height(21),GUILayout.ExpandWidth(true),GUILayout.MinWidth(0));

        bool Fold(ref bool state,string key)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10);
                bool changed=GUI.changed;
                state=EditorGUILayout.Foldout(state,T(key),true,fold);
                GUI.changed=changed; // Expanding help does not change export settings.
            }
            if (state) GUILayout.Space(5);
            return state;
        }

        void DrawInput()
        {
            BeginCard();
            bool pick=false, refresh=false;
            if (string.IsNullOrEmpty(source))
            {
                var area=GUILayoutUtility.GetRect(0,60,GUILayout.ExpandWidth(true));
                if (Event.current.type==EventType.Repaint)
                {
                    var borderColor=accent;
                    borderColor.a=.10f;
                    EditorGUI.DrawRect(area,borderColor);
                    EditorGUI.DrawRect(new Rect(area.x,area.y,3,area.height),accent);
                }
                EditorGUIUtility.AddCursorRect(area,MouseCursor.Link);
                pick=GUI.Button(area,new GUIContent(T("drop"),T("dropMore")),drop);
                DropFile(area);
                Hint(T("beforeFile"));
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(new GUIContent(LastPart(Path.GetFileName(source),32),source),cap,GUILayout.ExpandWidth(true));
                    GUILayout.FlexibleSpace();
                    refresh=GUILayout.Button(T("inspect"),field,GUILayout.Width(78));
                    pick=GUILayout.Button(T("change"),field,GUILayout.Width(74));
                }
                var area=GUILayoutUtility.GetLastRect();
                DropFile(area);
                if (scan!=null)
                {
                    var m=scan.Model;
                    string info=$"{T("tri")}  {m.Faces.Length/3:N0}      {T("bones")}  {m.Bones.Length}      {T("sourceMats")}  {m.Materials.Length}";
                    GUILayout.Label(new GUIContent(info,source),small);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        string main=settings.Textures ? $"{T("textures")}  {scan.TextureCount-scan.Missing.Count}/{scan.TextureCount}" : T("noTex");
                        string shapes=$"{T("shape")}  {scan.VertexShapes}     {T("group")}  {scan.GroupShapes}";
                        GUILayout.Label(main,new GUIStyle(small){normal={textColor=scan.Missing.Count>0 && settings.Textures?warn:secondary}});
                        if (settings.Shapes) GUILayout.Label(shapes,small);
                    }
                    if (settings.Textures && scan.Missing.Count>0)
                        Hint(T("missing")+"\n"+string.Join("   ",scan.Missing.Take(4))+(scan.Missing.Count>4 ? " …" : ""),true);
                    if (scan.PlainSlots>0 || scan.OtherShapes>0 || scan.BoneShapes>0)
                    {
                        string plain=scan.PlainSlots>0 ? T("plain")+"  "+scan.PlainSlots+"     " : "";
                        string bone=scan.BoneShapes>0 ? T("bonePose")+"  "+scan.BoneShapes+"     " : "";
                        string skip=scan.OtherShapes>0 ? T("skipped")+"  "+scan.OtherShapes : "";
                        Hint(plain+bone+skip);
                    }
                }
            }
            EditorGUILayout.EndVertical();
            if (pick)
            {
                string selected=EditorUtility.OpenFilePanel(T("pick"),string.IsNullOrEmpty(source)?"":Path.GetDirectoryName(source),"pmx");
                if (!string.IsNullOrEmpty(selected))
                {
                    GUI.FocusControl(null);
                    LoadFile(selected,true);
                    GUIUtility.ExitGUI();
                }
            }
            if (refresh) { LoadFile(source,false); GUIUtility.ExitGUI(); }
        }

        void DrawTarget()
        {
            BeginCard();
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int i=0;i<3;i++)
                {
                    var option=(TargetUse)i;
                    string key=i==0?"character":i==1?"vrc":"prop";
                    bool selected=settings.Target==option;
                    var label=new GUIContent(i==1 ? "VRChat" : T(key),T(key+"Tip"));
                    if (GUILayout.Toggle(selected,label,tab,GUILayout.ExpandWidth(true)) && !selected)
                        Preset(option);
                    var r=GUILayoutUtility.GetLastRect();
                    if (selected && Event.current.type==EventType.Repaint)
                        EditorGUI.DrawRect(new Rect(r.x+1,r.yMax-2,r.width-2,2),accent);
                }
            }
            if (settings.WantsVrc && sdk) Hint(T("sdkReady"));
            if (scan!=null && scan.Model.Bones.Length==0) Hint(T("noSkeleton"));
            else if (settings.Target==TargetUse.Prop && settings.Skeleton)
            {
                if (scan!=null && scan.BoneShapes>0 && settings.Shapes && inside)
                    settings.BoneClips=Toggle("clips",settings.BoneClips);
                else Hint(T("genericHint"));
            }
            if (settings.WantsHuman && scan?.Plan!=null && inside)
            {
                GUILayout.Space(5);
                DrawLeg("legL",scan.Plan.Left);
                DrawLeg("legR",scan.Plan.Right);
                if (scan.Plan.NeedsChoice) Hint(T("mixed"),true);
                else if (scan.Required.Count>0)
                    Hint(T("needBone")+"  "+string.Join(", ",scan.Required.Take(5))+"  "+T("generic"),true);
                else if (scan.Plan.Left.NeedsReview || scan.Plan.Right.NeedsReview) Hint(T("reviewLeg"),true);
            }
            if (settings.Skeleton && scan?.Plan!=null && scan.Plan.MissingWeights>0) Hint(T("unweighted"),true);
            EditorGUILayout.EndVertical();
        }

        string Choice(LegChoice choice) => T(choice==LegChoice.Standard?"std":choice==LegChoice.D?"d":choice==LegChoice.EX?"ex":"auto");
        void DrawLeg(string key,RigPlan.LegStatus leg)
        {
            var rect=GUILayoutUtility.GetRect(0,21,GUILayout.ExpandWidth(true));
            if (Event.current.type!=EventType.Repaint) return;
            var total=leg.Weight.Sum();
            string tooltip=T("legTip")+"\n"+string.Join("    ",Enumerable.Range(0,3).Select(i=>Choice((LegChoice)(i+1))+"  "+leg.Weight[i].ToString("0.##")));
            var lc=new Rect(rect.x,rect.y,85,rect.height);
            GUI.Label(lc,T(key+"Mass"),small);
            float left=rect.x+86, barWidth=Mathf.Max(20,rect.width-216);
            var bar=new Rect(left,rect.y+8,barWidth,6);
            EditorGUI.DrawRect(bar,line);
            var colors=new[]{accent,success, new Color(.83f,.62f,.97f)};
            float cursor=bar.x;
            if (total>0)
                for (int i=0;i<3;i++)
                {
                    float width=(float)(leg.Weight[i]/total)*bar.width;
                    if (width>0) EditorGUI.DrawRect(new Rect(cursor,bar.y,width,bar.height),colors[i]);
                    cursor+=width;
                }
            string value=leg.Selected==LegChoice.Auto ? T("choose") : total<=0 ? T("noLeg") :
                Choice(leg.Selected)+"   "+(leg.Weight[(int)leg.Selected-1]/total).ToString("0.#%");
            var style=new GUIStyle(small){alignment=TextAnchor.MiddleRight,normal={textColor=leg.NeedsReview?warn:ink}};
            GUI.Label(new Rect(bar.xMax+3,rect.y,rect.xMax-bar.xMax-3,rect.height),value,style);
            GUI.Label(rect,new GUIContent("",tooltip),GUIStyle.none);
        }

        void DrawOutput()
        {
            BeginCard();
            GUILayout.Label(T("out"),cap);
            settings.Directory=OutputPath.Draw(settings.Directory,field,T("folder"),T("out"));
            ResolvePath();
            using (new EditorGUILayout.HorizontalScope())
            {
                settings.Subfolder=Toggle("subdir",settings.Subfolder);
                if (inside)
                {
                    using (new EditorGUI.DisabledScope(settings.WantsVrc))
                        settings.Prefab=Toggle("prefab",settings.Prefab);
                    using (new EditorGUI.DisabledScope(!settings.Prefab))
                    {
                        bool place=Toggle("scene",settings.Prefab && settings.Place);
                        if (settings.Prefab) settings.Place=place;
                    }
                }
                else if (GUILayout.Button(T("externalFix"),EditorStyles.miniButton))
                {
                    GUI.FocusControl(null);
                    settings.Directory="Assets/Models";
                    ResolvePath();
                }
            }
            ResolvePath();
            if (resolved!=null)
            {
                if (inside)
                    GUILayout.Label(new GUIContent(LastPart(resolved,Mathf.Max(27,(int)(position.width/10))),resolvedAbsolute),small);
                else if (!settings.WantsVrc) Hint(T("outside"),true);
            }
            DrawMaterials();
            EditorGUILayout.EndVertical();
        }

        void DrawMaterials()
        {
            GUILayout.Space(5);
            var plan=scan?.ByTexture;
            var row=GUILayoutUtility.GetRect(0,28,GUILayout.ExpandWidth(true));
            var label=new GUIContent(T("matMode"),T("matHelp"));
            float labelWidth=Mathf.Min(row.width*.28f,Mathf.Max(69,cap.CalcSize(label).x+9));
            GUI.Label(new Rect(row.x,row.y+3,labelWidth,row.height),label,cap);
            var buttons=new Rect(row.x+labelWidth,row.y,row.width-labelWidth,28);
            var separate=T("separate")+(plan==null ? "" : "  "+plan.PartCount);
            var merge=T("mergeTex")+(plan==null ? "" : "  "+plan.Count);
            float width=(buttons.width-3)*.5f;
            for (int i=0;i<2;i++)
            {
                bool merged=i==1;
                var area=new Rect(buttons.x+i*(width+3),buttons.y,width,buttons.height);
                var content=new GUIContent(merged ? merge : separate,T(merged ? "mergeTexTip" : "separateTip"));
                bool selected=merged==settings.MergeByTexture;
                if (GUI.Toggle(area,selected,content,tab) && !selected) settings.MergeByTexture=merged;
                if (selected && Event.current.type==EventType.Repaint)
                    EditorGUI.DrawRect(new Rect(area.x+1,area.yMax-2,area.width-2,2),accent);
            }
            if (settings.MergeByTexture && plan!=null)
            {
                if (plan.Conflicts>0) Hint(T("matConflict"),true);
                else if (plan.PartCount==plan.Count) Hint(T("noShared"));
                else Hint(T("mergeHint"));
            }
        }

        void DrawFace()
        {
            BeginCard();
            if (Fold(ref faceOpen,"face"))
            {
                var f=settings.Face;
                if (scan!=null)
                {
                    var text=string.Join("    ",scan.Vowels.Select((n,i)=>"AIUEO"[i]+"  "+(n??"—")));
                    if (settings.Shapes && (f.vowels || f.blink))
                        Hint((f.vowels ? text+"    " : "")+(f.blink ? scan.Blink??T("noBlink") : ""),
                            (f.blink && scan.Blink==null) || (f.vowels && !scan.Visemes.Ready));
                    bool Eye(string jp,string cn,string en,string shortName) =>
                        scan.Plan!=null && new[]{jp,cn,en,"Eye."+shortName,"Eye_"+shortName}.Any(n=>scan.Plan.Aliases.ContainsKey(RigPlan.Key(n)));
                    if ((f.viewpoint || f.eyes) && !(Eye("左目","左眼","LeftEye","L") && Eye("右目","右眼","RightEye","R")))
                        Hint(T("noEyes"),true);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    f.viewpoint=Toggle("view",f.viewpoint);
                    f.eyes=Toggle("eyes",f.eyes);
                }
                using (new EditorGUI.DisabledScope(!settings.Shapes))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        f.vowels=Toggle("vowels",f.vowels);
                        f.blink=Toggle("blink",f.blink);
                    }
                    if (settings.GenerateVisemes && scan!=null)
                    {
                        if (!scan.Visemes.Ready) Hint(string.Format(T("missingVowels"),scan.Visemes.Missing),true);
                        else Hint(T(scan.Visemes.NativeCount==15 ? "nativeMouth" : "makeMouth"));
                    }
                }
                if (!settings.Shapes) Hint(T("needFace"),true);
                if (f.viewpoint) f.forwardCm=EditorGUILayout.Slider(T("offset"),f.forwardCm,-5f,8f);
                if (f.eyes)
                {
                    float previous=EditorGUIUtility.labelWidth;
                    EditorGUIUtility.labelWidth=61;
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        f.up=EditorGUILayout.Slider(T("up")+" °",f.up,0,35);
                        f.down=EditorGUILayout.Slider(T("down")+" °",f.down,0,35);
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        f.left=EditorGUILayout.Slider(T("left")+" °",f.left,0,45);
                        f.right=EditorGUILayout.Slider(T("right")+" °",f.right,0,45);
                    }
                    EditorGUIUtility.labelWidth=previous;
                }
            }
            EditorGUILayout.EndVertical();
        }

        void DrawRig()
        {
            BeginCard();
            if (Fold(ref rigOpen,"rig"))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(settings.WantsVrc)) settings.Skeleton=Toggle("skel",settings.Skeleton);
                    settings.Shapes=Toggle("morph",settings.Shapes);
                }
                if (inside && settings.Skeleton && settings.Target!=TargetUse.Prop)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(settings.WantsVrc)) settings.Humanoid=Toggle("hum",settings.Humanoid);
                        using (new EditorGUI.DisabledScope(!settings.WantsHuman)) settings.TPose=Toggle("pose",settings.TPose);
                    }
                    if (settings.WantsHuman)
                    {
                        var labels=new[]{T("auto"),T("std"),T("d"),T("ex")};
                        settings.Left=(LegChoice)EditorGUILayout.Popup(T("legL"),(int)settings.Left,labels);
                        settings.Right=(LegChoice)EditorGUILayout.Popup(T("legR"),(int)settings.Right,labels);
                        Hint(T("legTip"));
                    }
                    else if (settings.Shapes && scan!=null && scan.BoneShapes>0)
                        settings.BoneClips=Toggle("clips",settings.BoneClips);
                }
                if (settings.Target!=TargetUse.Prop && !settings.GenerateVisemes)
                {
                    settings.Silence=Toggle("sil",settings.Silence);
                    if (settings.Silence) settings.SilenceName=EditorGUILayout.TextField(T("silName"),settings.SilenceName);
                }
                settings.Naming=EditorGUILayout.Popup(Text("naming"),settings.Naming,
                    new[]{new GUIContent(T("jp")),new GUIContent(T("en")),new GUIContent(T("both"))});
            }
            EditorGUILayout.EndVertical();
        }

        void DrawMore()
        {
            BeginCard();
            if (Fold(ref moreOpen,"advanced"))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    settings.Textures=Toggle("copy",settings.Textures);
                    if (inside) settings.Alpha=Toggle("alpha",settings.Alpha);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    settings.Binary=Toggle("binary",settings.Binary);
                    settings.Flip=Toggle("flip",settings.Flip);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (settings.Skeleton) settings.Align=Toggle("align",settings.Align);
                    if (settings.Shapes && inside) settings.FixedNormals=Toggle("fixed",settings.FixedNormals);
                }
            }
            EditorGUILayout.EndVertical();
        }

        static void Ping(string path)
        {
            var asset=AssetDatabase.LoadMainAssetAtPath(path);
            if (!asset) return;
            Selection.activeObject=asset;
            EditorGUIUtility.PingObject(asset);
        }

        void DrawResult()
        {
            bool good=result!=null && failure==null;
            BeginCard(good && result.Notices.Count==0 ? success : warn);
            if (good)
            {
                string titleText=result.Asset==null ? T("saved") : T("done");
                if (settingsChanged) titleText=T("lastRun");
                if (result.Notices.Count>0) titleText+="    "+T("notices");
                GUILayout.Label(titleText,cap);
                if (settingsChanged) Hint(T("changed"),true);
                if (result.Asset!=null)
                {
                    string mode=result.Human ? T("humanOK")+"  "+result.Matched+"/"+PMXHumanoidMapper.RuleCount :
                        result.BoneCount>0 ? "Generic" : T("skinless");
                    string count=result.Clips.Length>0 ? T("savedClip")+"  "+result.Clips.Length : T("shapeCount")+"  "+result.ShapeCount;
                    GUILayout.Label(mode+"     "+T("mats")+"  "+result.MaterialCount+"     "+count,summary);
                    if (result.Prefab!=null)
                    {
                        string mouth=result.VisemeCount>=0 ? T("mouthCount")+" "+result.VisemeCount+"/15    " : "";
                        Hint((result.Vrc?"VRChat    ":"")+mouth+(result.Placed?T("resultInScene"):T("resultSaved")));
                    }
                }
                Hint(result.Asset??result.File);
                if (result.Notices.Count>0) Hint(string.Join("\n",result.Notices.Take(3)),true);
                if (result.Asset!=null)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(T("preview"),field))
                            ModelPreview.Open(result.Asset,result.Prefab,result.Clips,(int)_lang);
                        if (result.Prefab!=null && GUILayout.Button(T("showPrefab"),field)) Ping(result.Prefab);
                        if (GUILayout.Button(T("showFBX"),field)) Ping(result.Asset);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (result.Clips.Length>0 && GUILayout.Button(T("showClip"),field)) Ping(result.Clips[0]);
                    if (GUILayout.Button(T("showFolder"),field)) EditorUtility.RevealInFinder(result.File);
                    if (GUILayout.Button(T("copyLog"),field)) EditorGUIUtility.systemCopyBuffer=result.Report;
                }
            }
            else if (cancelled) Hint(T("cancelled"));
            else Hint(T("failed")+"   "+failure,true);
            if (result!=null && result.Messages.Count>0 && Fold(ref logOpen,"details")) GUILayout.Label(result.Report,note);
            EditorGUILayout.EndVertical();
        }

        void DrawFooter()
        {
            string problem=Problem();
            EditorGUI.DrawRect(EditorGUILayout.GetControlRect(false,1),line);
            using (new EditorGUILayout.VerticalScope(new GUIStyle{padding=new RectOffset(11,11,4,8)}))
            {
                if (problem!=null) Hint(problem,true);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(scan==null || problem!=null || busy))
                    {
                        if (GUILayout.Button(busy ? T("busy") : inside ? T("convert") : T("export"),action,GUILayout.ExpandWidth(true)))
                        {
                            GUI.FocusControl(null);
                            busy=true;
                            EditorApplication.delayCall+=Convert;
                        }
                    }
                }
                GUILayout.Label(T("rules"),new GUIStyle(small){alignment=TextAnchor.MiddleCenter});
            }
        }
    }
}
