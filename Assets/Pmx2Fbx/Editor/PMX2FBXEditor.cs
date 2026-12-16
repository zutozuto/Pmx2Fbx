using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;


namespace PMX2FBX
{
    public partial class PMX2FBXEditor : EditorWindow
    {
        public enum Language { 汉语, 日语, 韩语, 英语 }
        public Language _lang = Language.汉语;

        private static readonly string[] LangNames = { "中文", "日本語", "한국어", "English" };

        private static readonly Dictionary<string, string[]> UI = new Dictionary<string, string[]>
        {
            // 字典 Key: [汉语, 日语, 韩语, 英语]
            { "title",       new[] { "PMX 模型转换工具", "PMX モデル変換ツール", "PMX 모델 변환 도구", "PMX Model Converter" } },
            { "sec_pmx",     new[] { "① PMX 文件",      "① PMX ファイル",      "① PMX 파일",        "① PMX File" } },
            { "no_file",     new[] { "未选择文件",        "ファイル未選択",        "파일 미선택",         "No file selected" } },
            { "select",      new[] { "选择…",            "選択…",                "선택…",              "Select…" } },
            { "sec_out",     new[] { "② 输出目录",       "② 出力ディレクトリ",    "② 출력 디렉토리",     "② Output Directory" } },
            { "auto_tex",    new[] { "自动查找同目录贴图","同ディレクトリ内テクスチャを自動検索", "동일 디렉토리 텍스처 자동 검색", "Auto-find textures in same folder" } },
            { "sec_opt",     new[] { "③ 转换选项",       "③ 変換オプション",      "③ 변환 옵션",         "③ Conversion Options" } },
            { "opt_skel",    new[] { "保留骨骼结构",      "骨骼構造を保持",        "본 구조 보존",        "Keep Bone Structure" } },
            { "opt_skel_tip",new[] { "将 PMX 骨骼层级写入 FBX，并绑定网格权重", "PMX骨骼階層をFBXに書き込み、网格重みをバインド", "PMX 본 계층을 FBX에 쓰기 및 메시 가중치 바인딩", "Write PMX bone hierarchy to FBX with mesh weights" } },
            { "opt_morph",   new[] { "保留 BlendShape",   "BlendShapeを保持",      "BlendShape 보존",    "Keep BlendShape" } },
            { "opt_morph_tip",new[]{"顶点变形 Morph → FBX BlendShapeChannel", "頂点変形のMorphをFBXのBlendShapeChannelに変換", "정점 변형 Morph → FBX BlendShapeChannel", "Vertex morph → FBX BlendShapeChannel" } },
            { "opt_flipz",   new[] { "Z 轴镜像",         "Z軸ミラー",            "Z축 미러",           "Z-axis Mirror" } },
            { "opt_flipz_tip",new[]{"PMX→FBX 坐标系修正（推荐开启）", "PMX→FBX 座標系修正（推奨）", "PMX→FBX 좌표계 수정 (권장)", "PMX→FBX coordinate correction (recommended)" } },
            { "opt_vrc",     new[] { "适配VRChat",        "VRChat対応",           "VRChat 적용",        "Adapt for VRChat" } },
            { "opt_vrc_tip", new[] { "为模型添加VRChat组件", "モデルにVRChatコンポーネントを追加", "모델에 VRChat 컴포넌트 추가", "Add VRChat components to model" } },
            { "vrc_add_ok",   new[] { "VRChat 组件添加成功", "VRChatコンポーネント追加成功", "VRChat 컴포넌트 추가 성공", "VRChat component added successfully" } },
            { "vrc_add_fail", new[] { "无法添加 VRChat 组件，可能缺少 VRChat SDK。", "VRChatコンポーネントの追加に失敗しました。VRChat SDK が不足している可能性があります。", "VRChat 컴포넌트를 추가할 수 없습니다. VRChat SDK이 누락되었을 수 있습니다.", "Failed to add VRChat component. VRChat SDK may be missing." } },
            { "opt_human",  new[] { "自动映射Humanoid骨骼", "Humanoidボーンを自動マッピング", "Humanoid 본 자동 매핑", "Auto-map Humanoid Bones" } },
            { "opt_human_tip", new[] { "自动将日文骨骼名映射到Unity Humanoid Avatar", "日本語ボーン名をUnity Humanoid Avatarに自動マッピング", "일본어 본 이름을 Unity Humanoid Avatar에 자동 매핑", "Auto-map PMX Japanese bone names to Unity Humanoid Avatar" } },
            { "bone_lang",   new[] { "骨骼命名",          "骨の命名",             "본 명명",            "Bone Naming" } },
            { "bone_jp",     new[] { "日文",              "日本語",               "일본어",             "Japanese" } },
            { "bone_en",     new[] { "英文",              "英語",                 "영어",               "English" } },
            { "bone_jpen",   new[] { "日文+英文",          "日本語+英語",          "일본어+영어",        "Japanese+English" } },
            { "bone_hint0",  new[] { "始终使用 PMX 日文名（NameJP）", "常にPMX日本語名（NameJP）を使用", "항상 PMX 일본어 이름 사용 (NameJP)", "Always use PMX Japanese name (NameJP)" } },
            { "bone_hint1",  new[] { "始终使用 PMX 英文名（NameEN），无英文则用日文", "常にPMX英語名（NameEN）を使用、なければ日本語", "항상 PMX 영어 이름 사용 (NameEN), 없으면 일본어", "Always use PMX English name (NameEN), fallback to Japanese" } },
            { "bone_hint2",  new[] { "格式为「日文 _ 英文」", "形式は「日本語 / 英語」", "형식:「일본어 / 영어」", "Format: 「Japanese _ English」" } },
            { "btn_convert", new[] { "  开始转换  ",       "  変換開始  ",         "  변환 시작  ",       "  Start Convert  " } },
            { "btn_converting",new[]{"转换中…",            "変換中…",               "변환 중…",            "Converting…" } },
            { "warn_readme", new[] { "*使用前请仔细阅读并遵循模型附带的ReadMe/使用规则文档", "※使用前にモデルに含まれるReadMe/使用規則ドキュメントを必ずご確認ください", "*사용 전에 모델에 포함된 ReadMe/사용 규칙 문서를 반드시 확인해 주세요", "*Please carefully read and follow the model's ReadMe/usage rules document before use" } },
            { "sec_log",     new[] { "日志",                "ログ",                  "로그",               "Log" } },
            { "lang_label",  new[] { "界面语言",            "インターフェース言語",   "인터페이스 언어",      "Interface Language" } },
            { "opt_blend",   new[] { "写入空白 BlendShape", "空白BlendShapeを書き込む", "빈 BlendShape 쓰기", "Write Empty BlendShape" } },
            { "opt_blend_tip",new[]{"在 FBX 中写入空的形态键通道，多用于VRChat声捕设置（推荐开启）", "FBXに空白の形態キー（Delta=0）を書き込み、VRChat音声キャプチャ設定等多用途（推奨）", "FBX에 빈 형태 키(Delt a=0) 쓰기, VRChat 음성 캡처 설정 등에 활용 (권장)", "Write empty morph channels (Delta=0) to FBX, commonly used for VRChat voice capture setup (recommended)" } },
            { "blend_name",  new[] { "BlendShape 名称",    "BlendShape名",         "BlendShape 이름",     "BlendShape Name" } },
            { "blend_mesh",  new[] { "目标网格名称（留空=全部）", "対象メッシュ名（空欄=全て）", "대상 메시 이름 (비움=전체)", "Target Mesh Name (empty=all)" } },
            { "binary_hint", new[]{"勾选：内置二进制 FBX，推荐 Unity 和 Blender。取消：ASCII 文本，方便排查；Blender 3.6 无法直接导入。两者单位均为米，无需 Autodesk SDK。","オン：バイナリ FBX（推奨）。オフ：確認用 ASCII。Blender 3.6 は ASCII 非対応。どちらもメートル単位です。","켜기: 바이너리 FBX 권장. 끄기: ASCII 텍스트. Blender 3.6은 ASCII를 지원하지 않습니다. 모두 미터 단위입니다.","On writes binary FBX for Unity and Blender. Off writes readable ASCII, unsupported by Blender 3.6. Both use metres and need no Autodesk SDK."} },
            { "align_label",new[]{"按骨尾重建骨轴","ボーン軸を再構築","본 축 재구성","Align axes to tails"} },
            { "align_hint",new[]{"勾选：用 PMX 骨尾和局部轴确定骨骼朝向，适合 Blender 编辑。取消：沿用旧版零局部旋转，适合依赖旧骨轴的动画。两者均保留关节位置和蒙皮权重。","オン：PMX の接続先とローカル軸から向きを計算。オフ：従来のローカル回転ゼロ。関節位置とウェイトは維持します。","켜기: PMX 꼬리와 로컬 축으로 방향을 계산합니다. 끄기: 기존 로컬 회전 0을 유지합니다. 관절 위치와 가중치는 유지됩니다.","On aligns bones to PMX tails and local axes for editing. Off uses zero local rotation for legacy clips. Both keep joint positions and weights."} },
            { "tpose",new[]{"Rig 强制 T-Pose","T ポーズを適用","T 포즈 강제","Enforce Rig T-Pose"} },
            { "tpose_hint",new[]{"勾选时用 Unity 校正 Humanoid 参考姿势，取消则保留原姿势。不会改写 FBX 绑定姿势。","Humanoid の基準姿勢のみを補正します。","Humanoid 기준 자세만 보정합니다.","Corrects the Humanoid reference pose only. The FBX bind pose stays intact."} },
            { "view",new[]{"自动定位视角球","視点を自動配置","시점 자동 설정","Auto view position"} },
            { "offset",new[]{"视角前移 (cm)","前方補正 (cm)","앞으로 (cm)","Forward offset (cm)"} },
            { "vowels",new[]{"映射 AIUEO 元音","母音を割り当て","모음 매핑","Map AIUEO vowels"} },
            { "approx",new[]{"近似补齐辅音","子音を近似","자음 근사","Approximate consonants"} },
            { "vowel_hint",new[]{"优先保留标准口型。あいうえお → aa、ih、ou、E、oh。近似补齐会用静音和元音填充缺失辅音。","あいうえお → aa、ih、ou、E、oh。近似では無音と母音を子音にも使用します。","모음 매핑은 aa, ih, ou, E, oh입니다. 근사 시 무음과 모음으로 자음을 채웁니다.","AIUEO maps to aa, ih, ou, E, oh. Approximation reuses silence and vowels for missing consonants."} },
            { "eye",new[]{"自动眼动","視線を設定","눈 움직임","Auto Eye Look"} },
            { "eye_hint",new[]{"以左右眼各自的初始旋转为直视，以下角度相对角色的正前方。","左右の目の初期回転を直視として使用します。","각 눈의 초기 회전을 기준으로 합니다.","Each eye keeps its own initial local rotation for straight gaze."} },
            { "up",new[]{"向上 (°)","上 (°)","위 (°)","Up (°)"} },
            { "down",new[]{"向下 (°)","下 (°)","아래 (°)","Down (°)"} },
            { "left",new[]{"向左 (°)","左 (°)","왼쪽 (°)","Left (°)"} },
            { "right",new[]{"向右 (°)","右 (°)","오른쪽 (°)","Right (°)"} },
            { "blink",new[]{"自动匹配眨眼","まばたき","눈 깜빡임","Auto blink"} },
            { "need_shapes",new[]{"启用保留 BlendShape 才能映射原模型的口型和眨眼。","モーフを保持してください。","BlendShape를 유지하세요.","Keep BlendShape to map the original mouth and blink shapes."} },
        };

        private string T(string key) => UI.TryGetValue(key, out var arr) ? arr[(int)_lang] : key;

        string  _pmxPath      = "";
        string  _outputDir    = "Assets/Models";
        bool _binary = true, _alignBones = true, _makePrefab = true;
        LegChoice _left, _right;
        bool    _writeSkel    = true;
        bool    _writeMorphs  = true;
        bool    _flipZ        = true;
        bool    _autoTextures = true;
        bool    _addVRCComponent = false;
        bool    _forceTPose = true;
        [SerializeField] FaceSettings _face = new FaceSettings();
        bool    _autoHumanoidMap = true;
        int     _boneNameLang = 0;
        bool    _addEmptyBlendShape = true;
        string  _blendShapeName = "vrc.v_sil";


        Vector2 _scroll;
        string  _log          = "";
        bool    _converting   = false;

        // ── 颜色 ──
        static readonly Color ColBg     = new Color(0.15f, 0.15f, 0.18f);
        static readonly Color ColCard   = new Color(0.20f, 0.20f, 0.24f);
        static readonly Color ColAccent = new Color(0.38f, 0.40f, 0.95f);
        static readonly Color ColOk     = new Color(0.30f, 0.85f, 0.50f);
        static readonly Color ColWarn   = new Color(0.95f, 0.75f, 0.25f);
        static readonly Color ColErr    = new Color(0.95f, 0.35f, 0.35f);

        GUIStyle _styleCard, _styleTitle, _styleSub, _styleLog,
                 _styleBtnMain, _styleBtnSec, _styleLabelBold, _styleSection;
        bool _stylesBuilt;

        [MenuItem("PMX2FBX/PMX2FBX Converter", priority = 0)]
        public static void Open()
        {
            var w = GetWindow<PMX2FBXEditor>(false, "PMX → FBX  2.0");
            w.minSize = new Vector2(480, 600);
        }

        void BuildStyles()
        {
            if (_stylesBuilt) return;
            _stylesBuilt = true;

            _styleCard = new GUIStyle(GUI.skin.box)
            {
                normal    = { background = MakeTex(ColCard) },
                padding   = new RectOffset(14, 14, 12, 12),
                margin    = new RectOffset(0, 0, 6, 6),
                border    = new RectOffset(4, 4, 4, 4)
            };

            _styleTitle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize  = 18,
                alignment = TextAnchor.MiddleCenter,
                normal    = { textColor = Color.white }
            };

            _styleSub = new GUIStyle(EditorStyles.label)
            {
                fontSize  = 11,
                alignment = TextAnchor.MiddleCenter,
                normal    = { textColor = new Color(0.6f, 0.6f, 0.65f) }
            };

            _styleSection = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize  = 10,
                normal    = { textColor = new Color(0.5f, 0.5f, 0.6f) }
            };

            _styleLabelBold = new GUIStyle(EditorStyles.label)
            {
                fontStyle = FontStyle.Bold,
                fontSize  = 12
            };

            _styleBtnMain = new GUIStyle(GUI.skin.button)
            {
                fontSize  = 14,
                fontStyle = FontStyle.Bold,
                normal    = { background = MakeTex(ColAccent), textColor = Color.white },
                hover     = { background = MakeTex(new Color(0.45f, 0.47f, 1f)),  textColor = Color.white },
                active    = { background = MakeTex(new Color(0.30f, 0.32f, 0.8f)), textColor = Color.white },
                padding   = new RectOffset(0, 0, 10, 10),
                border    = new RectOffset(4, 4, 4, 4)
            };

            _styleBtnSec = new GUIStyle(GUI.skin.button)
            {
                fontSize  = 11,
                padding   = new RectOffset(8, 8, 5, 5)
            };

            _styleLog = new GUIStyle(EditorStyles.label)
            {
                fontSize  = 11,
                wordWrap  = true,
                richText  = true,
                fontStyle = FontStyle.Normal,
                normal    = { textColor = new Color(0.7f, 0.7f, 0.75f) }
            };
        }

        static Texture2D MakeTex(Color col)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, col);
            t.Apply();
            return t;
        }

        void OnDisable()
        {
            if (_styleCard != null) DestroyImmediate(_styleCard.normal.background);
            if (_styleBtnMain != null)
            {
                DestroyImmediate(_styleBtnMain.normal.background);
                DestroyImmediate(_styleBtnMain.hover.background);
                DestroyImmediate(_styleBtnMain.active.background);
            }
            _stylesBuilt=false;
        }

        void OnGUI()
        {
            BuildStyles();

            EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), ColBg);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            GUILayout.Space(16);

            // ── 标题 ──
            GUILayout.Label("PMX → FBX  2.0", _styleTitle);
            GUILayout.Label(T("title"), _styleSub);
            GUILayout.Space(4);
            GUILayout.Label("by: ずっと子都", EditorStyles.miniLabel);
            GUILayout.Space(8);

            // ── 语言选择 ──
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            var langLabelStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleRight, fixedWidth = 0 };
            float labelWidth = Mathf.Max(90, new GUIStyle(EditorStyles.label).CalcSize(new GUIContent(T("lang_label"))).x);
            GUILayout.Label(T("lang_label") + ":", langLabelStyle, GUILayout.Width(labelWidth));
            GUILayout.Space(4);
            _lang = (Language)EditorGUILayout.Popup((int)_lang, LangNames, GUILayout.Width(120));
            GUILayout.EndHorizontal();
            GUILayout.Space(8);

            // ── 输入文件 ──
            DrawSection(T("sec_pmx"));
            GUILayout.BeginVertical(_styleCard);
            GUILayout.BeginHorizontal();
            GUILayout.Label(string.IsNullOrEmpty(_pmxPath) ? T("no_file") : Path.GetFileName(_pmxPath),
                _styleLabelBold, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(T("select"), _styleBtnSec, GUILayout.Width(72)))
            {
                string p = EditorUtility.OpenFilePanel("Select PMX File", "", "pmx");
                if (!string.IsNullOrEmpty(p)) { _pmxPath = p; _log = ""; }
            }
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(_pmxPath))
            {
                GUILayout.Space(4);
                GUILayout.Label(ShortenPath(_pmxPath), EditorStyles.miniLabel);
            }
            GUILayout.EndVertical();

            // ── 输出路径 ──
            DrawSection(T("sec_out"));
            GUILayout.BeginVertical(_styleCard);
            _outputDir = OutputPath.Draw(_outputDir,_styleBtnSec,T("select"));
            GUILayout.Space(4);
            _autoTextures = EditorGUILayout.Toggle(T("auto_tex"), _autoTextures);
            GUILayout.EndVertical();

            // ── 选项 ──
            DrawSection(T("sec_opt"));
            GUILayout.BeginVertical(_styleCard);
            _binary = EditorGUILayout.Toggle(new GUIContent("Binary FBX",T("binary_hint")), _binary);
            EditorGUILayout.HelpBox(T("binary_hint"),MessageType.None);
            _makePrefab = EditorGUILayout.Toggle("创建 Prefab 并放入场景", _makePrefab);
            _writeSkel   = DrawToggle(T("opt_skel"), T("opt_skel_tip"), _writeSkel);
            GUILayout.Space(4);
            _writeMorphs = DrawToggle(T("opt_morph"), T("opt_morph_tip"), _writeMorphs);
            GUILayout.Space(4);
            using (new EditorGUI.DisabledScope(!_writeSkel))
            {
                _alignBones = EditorGUILayout.Toggle(new GUIContent(T("align_label"),T("align_hint")), _alignBones);
                EditorGUILayout.HelpBox(T("align_hint"),MessageType.None);
                _autoHumanoidMap = DrawToggle(T("opt_human"), T("opt_human_tip"), _autoHumanoidMap);
                if (_autoHumanoidMap)
                {
                    _forceTPose = EditorGUILayout.Toggle(T("tpose"),_forceTPose);
                    EditorGUILayout.HelpBox(T("tpose_hint"),MessageType.None);
                    _left = (LegChoice)EditorGUILayout.EnumPopup("左腿",_left);
                    _right = (LegChoice)EditorGUILayout.EnumPopup("右腿",_right);
                    EditorGUILayout.HelpBox("Auto 按权重和层级选择。Standard 为普通链。混合权重请先使用菜单中的腿骨权重诊断。", MessageType.Info);
                }
            }
            GUILayout.Space(4);
            _flipZ       = DrawToggle(T("opt_flipz"), T("opt_flipz_tip"), _flipZ);
            GUILayout.Space(4);
            using (new EditorGUI.DisabledScope(!_makePrefab))
                _addVRCComponent = DrawToggle(T("opt_vrc"), T("opt_vrc_tip"), _addVRCComponent);
            GUILayout.Space(4);
            if (_makePrefab && _addVRCComponent)
            {
                EditorGUI.indentLevel++;
                _face.viewpoint=EditorGUILayout.Toggle(T("view"),_face.viewpoint);
                if (_face.viewpoint) _face.forwardCm=EditorGUILayout.Slider(T("offset"),_face.forwardCm,-5f,8f);
                _face.vowels=EditorGUILayout.Toggle(T("vowels"),_face.vowels);
                if (_face.vowels)
                {
                    _face.approximate=EditorGUILayout.Toggle(T("approx"),_face.approximate);
                    EditorGUILayout.HelpBox(T("vowel_hint"),MessageType.None);
                }
                _face.eyes=EditorGUILayout.Toggle(T("eye"),_face.eyes);
                if (_face.eyes)
                {
                    EditorGUILayout.HelpBox(T("eye_hint"),MessageType.None);
                    _face.up=EditorGUILayout.Slider(T("up"),_face.up,0,35);
                    _face.down=EditorGUILayout.Slider(T("down"),_face.down,0,35);
                    _face.left=EditorGUILayout.Slider(T("left"),_face.left,0,45);
                    _face.right=EditorGUILayout.Slider(T("right"),_face.right,0,45);
                }
                _face.blink=EditorGUILayout.Toggle(T("blink"),_face.blink);
                if (!_writeMorphs && (_face.blink || _face.vowels))
                    EditorGUILayout.HelpBox(T("need_shapes"),MessageType.Warning);
                EditorGUI.indentLevel--;
            }
            _addEmptyBlendShape = DrawToggle(T("opt_blend"), T("opt_blend_tip"), _addEmptyBlendShape);
            if (_addEmptyBlendShape)
            {
                _blendShapeName = EditorGUILayout.TextField(T("blend_name"),_blendShapeName);
                EditorGUILayout.HelpBox("默认 vrc.v_sil。空白键回到基础嘴型，基础姿势张嘴时需制作闭嘴表情。同名键保留。",MessageType.None);
            }
            GUILayout.Space(4);
            DrawBoneLangSelector();
            GUILayout.EndVertical();

            // ── 按钮 ──
            GUILayout.Space(8);
            EditorGUI.BeginDisabledGroup(string.IsNullOrEmpty(_pmxPath) || _converting);
            string btnText = _converting ? T("btn_converting") : T("btn_convert");
            if (GUILayout.Button(btnText, _styleBtnMain, GUILayout.Height(46)))
                Convert();
            EditorGUI.EndDisabledGroup();

            var labelStyle = new GUIStyle(EditorStyles.miniLabel) { normal = { textColor = new Color(0.4f, 0.9f, 1f) } };
            GUILayout.Label(T("warn_readme"), labelStyle);

            // ── 日志 ──
            if (!string.IsNullOrEmpty(_log))
            {
                GUILayout.Space(10);
                DrawSection(T("sec_log"));
                GUILayout.BeginVertical(_styleCard);
                GUILayout.Label(_log, _styleLog);
                GUILayout.EndVertical();
            }

            GUILayout.Space(20);
            EditorGUILayout.EndScrollView();
        }

        void DrawSection(string title)
        {
            GUILayout.Label(title.ToUpper(), _styleSection);
        }

        bool DrawToggle(string label, string tooltip, bool val)
        {
            GUILayout.BeginHorizontal();
            bool r = EditorGUILayout.Toggle(val, GUILayout.Width(18));
            GUILayout.BeginVertical();
            GUILayout.Label(new GUIContent(label, tooltip), _styleLabelBold);
            GUILayout.Label(tooltip, EditorStyles.miniLabel);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            return r;
        }

        void DrawBoneLangSelector()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("bone_lang"), _styleLabelBold, GUILayout.Width(100));
            string[] options = { T("bone_jp"), T("bone_en"), T("bone_jpen") };
            _boneNameLang = GUILayout.SelectionGrid(_boneNameLang, options, 3, "toggle", GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();
            string hint = _boneNameLang == 0 ? T("bone_hint0")
                             : _boneNameLang == 1 ? T("bone_hint1")
                             : T("bone_hint2");
            GUILayout.Label(hint, EditorStyles.miniLabel);
        }

        void Log(string msg, string color = null)
        {
            string line = color != null ? $"<color={color}>{msg}</color>" : msg;
            _log += (_log.Length > 0 ? "\n" : "") + line;
            Repaint();
        }

        void Convert()
        {
            _log = "";
            _converting = true;
            Repaint();

            try
            {
                if (!File.Exists(_pmxPath)) { Log("错误：找不到 PMX 文件", "#F87171"); return; }

                Log($"解析 PMX：{Path.GetFileName(_pmxPath)}", "#94A3B8");
                PMXModel pmx = PMXParser.Parse(_pmxPath);
                Log($"✓ 顶点 {pmx.Positions.Length}  三角面 {pmx.Faces.Length / 3}", "#4ADE80");
                Log($"  材质: {pmx.Materials.Length}  骨骼: {pmx.Bones.Length}  顶点表情 {CountVMorphs(pmx)}  组合候选 {Array.FindAll(pmx.Morphs,x=>x.Type==0).Length}", "#94A3B8");

                string absOut = OutputPath.Resolve(_outputDir);
                if (_addEmptyBlendShape && string.IsNullOrWhiteSpace(_blendShapeName))
                    throw new ArgumentException("请填写静音形态键名称。");
                Directory.CreateDirectory(absOut);
                var plan = _writeSkel ? new RigPlan(pmx,_boneNameLang,_left,_right) : null;
                if (plan != null) foreach (var msg in plan.Messages) Log(msg);
                string outName = Path.GetFileNameWithoutExtension(_pmxPath) + ".fbx";
                string outPath = Path.Combine(absOut, outName);

                bool overwrite=File.Exists(outPath);
                if (overwrite)
                {
                    if (!EditorUtility.DisplayDialog(
                        "文件已存在",
                        $"输出路径已存在同名文件：\n{outPath}\n\n是否覆盖？",
                        "是",
                        "否"))
                    { Log("已取消转换。", "#FAC775"); return; }

                }

                Log("生成 FBX…", "#94A3B8");
                var wopts = new FBXWriterOptions
                {
                    WriteSkeleton    = _writeSkel,
                    WriteMorphs      = _writeMorphs,
                    WriteRigidBodies = false,
                    FlipZ            = _flipZ,
                    OutputDir        = absOut,
                    Plan = plan, AlignBones = _alignBones,
                    RelativeTextures = TextureFiles.Prepare(pmx,_pmxPath,absOut,_autoTextures,msg=>Log(msg,"#FAC775")),
                    BoneNameLang     = _boneNameLang
                };
                bool binary = _binary;
                ExportFile.Save(pmx,outPath,wopts,binary,
                    _addEmptyBlendShape ? _blendShapeName.Trim() : null,null,overwrite);
                Log($"✓ {(binary ? "Binary" : "ASCII")} FBX  {outPath}", "#4ADE80");
                string relPath=OutputPath.AssetPath(outPath);
                if (relPath==null)
                {
                    Log("已导出到 Assets 外，跳过 Unity 导入与预制体。");
                    return;
                }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                var importer=AssetImporter.GetAtPath(relPath) as ModelImporter;
                if (importer==null) throw new IOException("未找到模型导入器");
                importer.globalScale=1f;
                importer.useFileScale=true;
                importer.importBlendShapes=_writeMorphs || _addEmptyBlendShape;
                importer.importBlendShapeNormals=ModelImporterNormals.Import;
                importer.materialLocation = ModelImporterMaterialLocation.External;
                importer.animationType = _writeSkel ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
                importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                importer.SaveAndReimport();
                if (_autoHumanoidMap && plan!=null && !plan.NeedsChoice)
                {
                    importer = (ModelImporter)AssetImporter.GetAtPath(relPath);
                    importer.animationType = ModelImporterAnimationType.Human;
                    importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    if (!PMXHumanoidMapper.ApplyMapping(relPath,out var reason,out int hits,out var missing,plan,_forceTPose,msg=>Log(msg)))
                    {
                        importer = (ModelImporter)AssetImporter.GetAtPath(relPath);
                        importer.animationType=ModelImporterAnimationType.Generic;
                        importer.avatarSetup=ModelImporterAvatarSetup.NoAvatar;
                        importer.SaveAndReimport();
                        Log("已回退到 Generic  "+reason,"#FAC775");
                    }
                    else Log($"✓ Humanoid {hits}/{PMXHumanoidMapper.RuleCount}，缺少可选骨 {missing.Count}","#4ADE80");
                }
                var imported=AssetDatabase.LoadAssetAtPath<GameObject>(relPath);
                if (!imported || (imported.GetComponentInChildren<SkinnedMeshRenderer>()==null &&
                    imported.GetComponentInChildren<MeshFilter>()==null)) throw new IOException("FBX 导入后未找到网格。");
                if (_writeSkel) Log(AvatarChecks.Report(imported,_addEmptyBlendShape ? _blendShapeName.Trim() : null));
                if (_makePrefab && CreatePrefabAndInstantiate(relPath,outPath,wopts)==null)
                    throw new IOException("未生成预制体，请检查控制台。");
                Log("✓ 导入完成","#4ADE80");
            }
            catch (Exception ex)
            {
                Log($"错误：{ex.Message}", "#F87171");
                Debug.LogException(ex);
            }
            finally
            {
                _converting = false;
                Repaint();
            }
        }

        int CountVMorphs(PMXModel pmx)
        {
            int n = 0;
            foreach (var m in pmx.Morphs) if (m.Type == 1 && m.Offsets != null) n++;
            return n;
        }

        static string ShortenPath(string p)
        {
            if (p.Length <= 55) return p;
            return "…" + p.Substring(p.Length - 52);
        }

        GameObject CreatePrefabAndInstantiate(string relPath, string outPath, FBXWriterOptions export)
        {
            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(relPath);
            if (fbxPrefab == null)
            {
                Log($"⚠ 无法加载 FBX 资源", "#FAC775");
                return null;
            }

            string parentFolder=Path.GetDirectoryName(relPath).Replace(Path.DirectorySeparatorChar,'/');
            string prefabFolder=parentFolder+"/Prefabs";
            if (!AssetDatabase.IsValidFolder(prefabFolder))
                AssetDatabase.CreateFolder(parentFolder,"Prefabs");
            string prefabName=Path.GetFileNameWithoutExtension(outPath)+".prefab";
            string prefabRelPath=AssetDatabase.GenerateUniqueAssetPath(prefabFolder+"/"+prefabName);
            GameObject sceneInstance = CreateLinkedPrefabFromFBX(fbxPrefab, prefabRelPath, _addVRCComponent,export);
            if (sceneInstance == null)
            {
                Log($"⚠ 无法创建预制体", "#FAC775");
                return null;
            }

            Log($"✓ 预制体已保存：{ShortenPath(prefabRelPath)}", "#4ADE80");

            sceneInstance.transform.position = Vector3.zero;
            sceneInstance.transform.rotation = Quaternion.identity;
            sceneInstance.transform.localScale = Vector3.one;

            Undo.RegisterCreatedObjectUndo(sceneInstance,"PMX2FBX");
            Selection.activeGameObject = sceneInstance;
            SceneView.lastActiveSceneView?.FrameSelected();

            return sceneInstance;
        }

        GameObject CreateLinkedPrefabFromFBX(GameObject fbxPrefab, string prefabRelPath, bool addVRCComponent, FBXWriterOptions export)
        {
            var previewScene = EditorSceneManager.NewPreviewScene();
            GameObject root = null;
            try
            {
                root = PrefabUtility.InstantiatePrefab(fbxPrefab, previewScene) as GameObject;
                if (root == null)
                {
                    root = UnityEngine.Object.Instantiate(fbxPrefab);
                }
                root.name = fbxPrefab.name;

                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;

                if (addVRCComponent)
                {
                    var vrcType = Type.GetType("VRC.SDK3.Avatars.Components.VRCAvatarDescriptor, VRCSDK3A");
                    if (vrcType == null)
                    {
                        Log(T("vrc_add_fail"), "#F87171");
                        EditorUtility.DisplayDialog("VRChat", T("vrc_add_fail"), "OK");
                    }
                    else
                    {
                        if (root.GetComponent(vrcType) == null)
                        {
                            var descriptor=root.AddComponent(vrcType);
                            Log(T("vrc_add_ok"), "#4ADE80");
                            Log(AvatarFace.Setup(descriptor,_addEmptyBlendShape ? _blendShapeName.Trim() : "vrc.v_sil",export,_face));
                        }
                    }
                }

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, prefabRelPath);

                if (savedPrefab == null)
                {
                    Log($"⚠ 无法创建预制体", "#FAC775");
                    return null;
                }

                return PrefabUtility.InstantiatePrefab(savedPrefab) as GameObject;
            }
            finally
            {
                if (root != null)
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

    }
}
