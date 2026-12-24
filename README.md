# Pmx2Fbx 2.1

[下载 Unity 安装包](https://github.com/zutozuto/Pmx2Fbx/releases/download/Pmx2Fbx_2.1/Pmx2Fbx-2.1.unitypackage) · [2.1 更新记录](https://github.com/zutozuto/Pmx2Fbx/releases/tag/Pmx2Fbx_2.1) · [从旧版升级](#从旧版升级) · [English quick start](#english-quick-start)

在 Unity 编辑器里把 PMX 转成 FBX。一般角色和道具无需安装 Autodesk FBX SDK 或 VRChat SDK。**只有选择 VRChat 模式时才需要 Avatars SDK。**

请先阅读模型附带的使用规则，确认转换、修改、展示和上传许可。只打开可信来源的文件。

**从源码安装**　把本包的 `Assets/Pmx2Fbx` 文件夹和 `Assets/Pmx2Fbx.meta` 一起复制进工程的 `Assets`，然后从下面第 2 步开始。源码和安装包选一种即可。`Tests~/` 只供独立测试工程使用。

[回归测试](Tests~/README.md)　[验证记录](Tests~/verification.json)

## 2.1 更新

- **转完就能看**　直接测试左右屈膝、表情、视点和眼动。道具的骨骼表情可以导出为独立的 `.anim` 文件并预览。
- **材质按用途选**　默认全部独立，方便分开调色。选择合并同贴图可以减少材质槽，转换前就能看到预计数量。
- **VRChat 默认生成 15 个口型**　用五个元音生成一套形态键并绑定到 LipSync。九个辅音为近似合成，已有标准口型优先保留。
- **检查腿骨和脚趾的连接**　遇到普通腿骨与 D 骨并存的模型，会参考实际蒙皮权重来选择骨骼。

本版专用于 Unity。第一次用请从下面的安装步骤开始。已有工程请先看[升级说明](#从旧版升级)。

## 第一次转换

1. 在 Unity 打开 **Assets → Import Package → Custom Package**，选中 `Pmx2Fbx-2.1.unitypackage`，保留全部文件并导入。等脚本编译完毕。
2. 打开 **PMX2FBX → PMX2FBX Converter**。从资源管理器拖入一个 `.pmx`，也可以点面板选文件。贴图留在原来的相对位置。
3. 看一眼主贴图和腿部权重。工具会尝试识别角色或道具。需要给 VRChat 配置面部时，手动选 **VRChat**。
4. 看“材质模式”旁的预计数量。需要单独调色，保留 **全部独立**。想减少材质槽，选 **合并同贴图**。
5. 首次使用保留默认目录 `Assets/Models`，点 **开始转换**。完成后点 **预览模型**。需要拖入其他场景时点 **定位预制体**。

如果 PMX 已经在 Project 窗口里，可以右击它，选 **PMX2FBX → Convert PMX**。仅安装插件不会自动转换任何模型。

### 从旧版升级

- **1.21**　先备份并移出旧插件自己的 `PMX2FBXEditor.cs`、`FBXWriter.cs`、`Scripts/PMXData.cs`、`Scripts/PMXParser.cs` 和 `Scripts/PMXHumanoidMapper.cs`。如果后来装过该插件的 `FbxPackageAutoInstaller.cs`，也一并移出。请保留同目录的其他脚本、工程依赖及模型资产。
- **2.0**　官方目录为 `Assets/Pmx2Fbx/Editor`，备份本地改动后直接导入 2.1 并接受更新。用过手动搬移的版本时，确保工程内只剩一套插件脚本。
- **已转换的模型**　升级不会重做旧模型。先用“另存一份”或新目录试转，确认效果后再决定是否替换。

## 按用途选择

| 用途 | 什么时候选 | 转换后先看什么 |
|---|---|---|
| Unity 角色 | 需要人物骨架和表情 | 看 Humanoid 校验，再切换绑定姿势和参考姿势，分别弯曲左右膝盖 |
| VRChat | 工程已安装 Avatars SDK | 打开生成的预制体，检查视角球、双眼、眨眼和口型。描述组件保存在预制体上 |
| 道具 | 枪、箱子等非人形物件 | 保留普通骨架。存在可用骨骼表情时，打开“动画”拖动进度或播放 |

角色识别以常见日文 PMX 骨名为主。可在“骨骼与表情”里分别选左、右腿。两条权重条显示大腿、膝盖和脚踝的直接蒙皮权重占比，手选骨链不会把权重转给另一套骨。无法可靠匹配人形时，普通角色可以保留 Generic 骨架。VRChat 模式需先解决人形条件。

## 材质模式怎么选

| 模式 | 适合的情况 | 阿芙 2.0 实测 |
|---|---|---|
| **全部独立**（默认） | 给眉毛单独调色，脸和牙齿保持原样。即使共用贴图，每个有面的 PMX 材质也有自己的 Unity 材质 | 35 份材质，35 个子网格 |
| **合并同贴图** | 希望共用同一张主贴图的部件一起调色。每组只占一个材质槽和一个子网格 | 13 张主贴图加 2 个纯色材质，共 15 份材质、15 个子网格 |

两种材质模式下，阿芙都保留了 95,290 个三角面。默认设置下，普通角色有 111 个形态键，VRChat 角色有 125 个。合并按主贴图的实际文件路径判断。不同目录的同名图片、纯色材质和找不到贴图的材质都分开保留。关闭复制贴图后，仍按原模型的贴图分组。

**调色前留意提示**　如果同一组的颜色、透明度或双面设置不同，合并后采用组内第一份材质的设置，外观可能改变。建议先用“另存一份”比较两种效果。替换时不会清理旧的材质文件，实际数量请看新模型的材质槽。

## VRChat 口型怎么用

1. 在装有 **Avatars SDK** 的工程里选 **VRChat**。在“视角与面部”查看 A、I、U、E、O 五个元音。**生成 15 个口型** 默认开启，自动包含静音。需要自己设置时可取消勾选。
2. 点击 **开始转换**。需要更新以前的模型时建议“另存一份”，再使用新预制体。看到 **口型 15/15**，表示所有槽位已绑定。
3. 在 **预览模型 → 面部** 逐一点击口型按钮，拖动强度检查嘴形。打开预制体的 **VRC Avatar Descriptor → LipSync**，可看到 **Viseme Blend Shape**、Face Mesh 和对应的 15 个形态键。

导出的 FBX 保留原有表情，并优先保留已有的标准口型。新键以 `vrc.v_` 开头，按 [VRChat 官方顺序](https://creators.vrchat.com/avatars/animator-parameters/#viseme-values) 绑定到预制体。日文、英文和双语导出都沿用相同的口型名称。

| 类型 | 槽位 | 来源 |
|---|---|---|
| 静音 | sil | 默认回到原始嘴形。为避免空键在导入时丢失，会保留一个肉眼难辨的微小位移 |
| 辅音 | PP、FF、TH、DD、kk、CH、SS、nn、RR | 各自用不同元音权重和张口幅度合成，属于近似嘴形。五个元音无法还原所有咬唇、舌尖动作 |
| 元音 | aa、E、ih、oh、ou | 依次对应 A、E、I、O、U，原表情保留 |

![Unity 实测口型绑定](Docs/lipsync.png)

**没有出现 15/15**　确认“保留表情”已勾选。缺少任意一个有效元音时，面板会标出缺项，保留可用口型并跳过辅音合成。只有静音键时不会启用口型同步。可补齐对应的顶点表情或能展开为顶点位移的组合表情再转换。

<img src="Docs/character.png" alt="导入角色时选择合并同贴图" width="395"> <img src="Docs/vrchat.png" alt="VRChat 的视点与眼动设置" width="395">

## 看效果和找文件

- **预览**　拖动旋转，滚轮缩放。角色可切全身、面部和屈膝。预览使用 FBX 副本，读取所选预制体的面部设置，不改场景。显示“模拟眼动”时，当前方向只用于检查。
- **重新打开**　右击生成的 FBX 或预制体，选 **PMX2FBX → Preview FBX or Prefab**。要看保存的视角球和真实眼动设置，请选 VRChat 预制体。预览不会执行附加脚本，也不还原用户在预制体上额外添加的服装、材质覆盖或运行时效果。
- **文件位置**　默认每个模型一个目录。FBX 位于 `Assets/Models/模型名/`，其中 `Materials` 放材质，`Textures` 放主贴图，`Prefabs` 放预制体，`Animations` 只在有可导出动画时生成。场景里的实例可以撤销。
- **输出到 Assets 外**　仅写 FBX 和勾选复制的主贴图。需要 Unity 材质、预制体、动画或人形配置时请选 Assets 内的目录。
- **已有同名文件**　“另存一份”会给 FBX 加序号。“替换并备份”会影响所有引用该 FBX 的对象，保留名称匹配的原材质映射，另存新预制体。旧 FBX 和原有导入设置的备份在同目录，名称以点开头、以 `~` 结尾，具体路径见转换记录。备份范围不包括整个目录。

## 常见问题

| 现象 | 怎么处理 |
|---|---|
| 找不到菜单，或报同名类错误 | 先看 Console 第一条编译错误。检查是否有两套旧脚本，以及新文件是否完整放在 Editor 目录内 |
| 主贴图有缺失 | 按提示核对 PMX 所在目录及子目录里的文件和相对路径。修正后点“重新检查”。纯色材质无需补图 |
| 换贴图或改透明设置后，替换仍沿用旧效果 | 工具会保留已绑定的材质。改用“另存一份”生成新材质，并检查透明裁切和渲染队列 |
| 预览中的口型或眨眼按钮不可点 | 检查是否保留表情、源模型是否有对应形态键。静音键只还原原始嘴形，不会把原本张开的嘴合上 |
| 同时有普通骨、D 骨、EX 骨 | 看权重条和提示，必要时打开 **PMX2FBX → 腿骨权重诊断**。混合权重或自定义骨架需人工复核 |
| 想知道实际写入了什么 | 展开“转换记录”。分享前请留意其中可能包含本机文件路径 |

## 仓库 1.21 对比实测

基准为 [Pmx2Fbx_1.21](https://github.com/zutozuto/Pmx2Fbx/tree/Pmx2Fbx_1.21)，提交 `8d39dc53e6b55bf66c71de27d8c02b5fb669ddb0`。在 Windows 和 Unity 2022.3.22f1 中分别导入两版，用同一目录的三个原始 PMX 测试。1.21 工程另外装有 Autodesk FBX 5.1.5。数字仅对应这组样本。

| 检查项 | 仓库 1.21 | 这次的 2.1 |
|---|---|---|
| 阿芙 2.0 FBX | 默认文本格式，15,694,829 字节 | 默认二进制，14,263,692 字节。本次文件小约 9.1%，只比较 FBX 本身 |
| 阿芙 2.0 人形骨架 | 匹配 53/54，普通脚踝不是 EX 脚趾的上级，Avatar 无效 | 同为 53/54，按权重选中两侧 D 骨，校验脚趾层级。Humanoid 和参考 T-Pose 均通过，缺少的是可选的 UpperChest |
| 阿芙 2.0 材质 | 35 个材质槽只用了 15 份材质，脸、眉毛、牙齿共用一份 | 全部独立时有 35 个槽、35 份材质。合并同贴图后有 15 个槽、15 份材质 |
| 阿芙 2.0 表情 | 默认导出 98 个顶点表情 | 98 个顶点表情加 12 个可展开的组合表情，再加 1 个静音键，共 111 个。默认沿用基础法线，减少嘴角、眼周的阴影突变 |
| VRChat | 可加角色描述组件 | 自动估算视点并设置眼动、眨眼和口型。阿芙保留 110 个原有及展开的表情，默认生成 15 个标准口型，共 125 个形态键 |
| 箱子 | 2 个槽共用 1 份材质，没有开箱动画文件 | 独立 2 份，合并后 1 份。保留 29 根骨骼，生成 `箱子打开.anim`。采样起点、中点、终点和复位分别为 0°、45°、90°、0° |
| 枪 | 3 份材质，无表情 | 3 张主贴图各不相同，两种模式都保留 3 份材质和 14 根骨骼。道具模式跳过人形映射和额外静音键 |

**旧工程另存测试**　保留 Autodesk FBX 5.1.5 和 1.21 生成的模型资源，移出旧插件脚本，导入本次安装包。在原目录关闭“按模型分目录”并另存后，新 FBX 和预制体通过人形校验，原有 71 个文件（含导入设置）内容未变。旧模型仍可能报告原先的脚踝层级错误，升级不会自动修复原文件。

**验证范围**　Unity 2022.3.10f1 与 2022.3.22f1 的普通工程都从安装包完成了 61 项回归和 90 项样本检查，涵盖两种材质模式、每个子网格的三角面数及切换模式后保留原有调色。2022.3.22f1 从官方 2.0 覆盖升级后通过 61 项回归。安装 VRChat Avatars SDK 3.10.5 的工程通过 61 项回归和 238 项样本检查，覆盖 SDK 枚举顺序、15 组顶点位移差异、原始元音保留、关闭自动口型、三种导出命名、预制体保存、左右眼方向、双眼眨眼、表情、屈膝及动画。另外完成 18 项面板操作检查，覆盖材质模式切换、缺图提示、用途切换、SDK 缺失、预制体开关、点击转换、定位动画和更改设置后的提示。检查项包含重复场景。

**验证限制**　Unity 6000.0.32f1 和 6000.3.29f1 只完成了对照本地程序集的脚本编译检查。6.3 编辑器未取得可用授权，未做 Unity 6 的实际导入。VRChat 只验到编辑器和预制体，没有上传、进游戏或测试头显。主要使用内置渲染管线，其他管线、特殊着色器和透明效果需要复查。SDK 工程在安装插件前后退出时均有相同的 Persistent 和 TransformAccessArray 分配警告，普通工程未出现。

**转换边界**　支持标准 PMX 2.0／2.1 文件的主要模型数据。仅复制模型目录内实际引用的 PNG、JPEG、BMP、TGA 或 DDS 主贴图。SDEF 和 QDEF 以普通骨骼权重近似，组合表情需能展开为顶点位移，骨骼表情动画限 Generic 骨架。MMD 物理、IK 求解、球面贴图、Toon 着色、材质和 UV 动画需要单独处理。T-Pose 校正作用于人形参考姿势，保留原始绑定姿势。

测试素材为《白银之城》阿芙 2.0，由神帝宇编辑，版权归白银之城。随附规则禁止商业用途和二次配布。分发包不含测试模型、贴图或转换后的资产。


## English quick start

Pmx2Fbx runs in the Unity Editor. It converts a PMX file to an FBX model with skinning, main textures and supported expressions. The standalone conversion works without the Autodesk FBX SDK. Only the VRChat preset needs the VRChat Avatars SDK.

1. Back up edits. For 1.21, remove the five old plugin scripts listed above. For the stock 2.0 folder, import the update over the existing files.
2. Import the Unity package or copy `Assets/Pmx2Fbx` and `Assets/Pmx2Fbx.meta` into your project. Keep only one copy. Open **PMX2FBX → PMX2FBX Converter** and switch the panel to English.
3. Drop one trusted PMX file, select a preset, and keep the output under `Assets` for Unity integration. Select **Convert**, then inspect the model. To reopen the preview, right-click the generated FBX or Prefab and select **PMX2FBX → Preview FBX or Prefab**.
4. For VRChat, check the generated Prefab. Confirm the viewpoint, eye rotations, blink and viseme settings before upload. The preview shows an FBX copy and reads selected face settings from the Prefab.

**Materials** defaults to **Separate** for independent edits. Choose **By texture** to combine parts that reference the same main texture file into one material and submesh. The first part supplies the material settings. Solid colors and missing textures stay separate. The buttons show the expected counts before conversion.

**Create 15 visemes** is on by default in VRChat mode. The five input vowels drive separate FBX blend shapes for silence, nine approximate consonants and five vowels. Existing standard visemes take priority. If a vowel is missing, no consonants are synthesized. Check the LipSync section of the new Prefab and use the Face preview to test each slot.

The automatic rig setup targets standard Japanese PMX bone names. Custom rigs, MMD physics, IK, nonstandard skinning, special shaders and unsupported morphs may need manual adjustments. Some diagnostics are in Chinese. Check the model author's terms for conversion, display and upload.

使用前にモデルの利用規約をご確認ください。모델의 이용 규칙을 먼저 확인해 주세요.
