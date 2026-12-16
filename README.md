# Pmx2Fbx 2.0

在 Unity 编辑器中将 PMX 模型转换为 FBX，保留蒙皮、顶点表情和主贴图。可选生成 Humanoid Avatar 与 VRChat Prefab，也可以将模型送到 Blender 编辑后再导回 Unity。

[下载 Unity 安装包](https://github.com/zutozuto/Pmx2Fbx/releases/download/Pmx2Fbx_2.0/pmx2fbx_2.0.unitypackage) · [下载 Blender 回导插件](https://github.com/zutozuto/Pmx2Fbx/releases/download/Pmx2Fbx_2.0/pmx2fbx_return.py) · [更新记录](https://github.com/zutozuto/Pmx2Fbx/releases) · [English](#english)

> 使用前请仔细阅读并遵守模型附带的 ReadMe 和使用规则，确认允许修改、转换及上传到目标平台。请只处理可信来源的模型。
>
> Please follow the model author's terms for editing, conversion and upload.
>
> 使用前にモデルに同梱されている ReadMe と利用規約を必ずご確認ください。
>
> 사용 전에 모델에 포함된 ReadMe와 이용 규칙을 확인하고 준수해 주세요.

## 快速开始

1. **从 1.x 升级时**，先备份项目，将旧插件脚本和随附的 `FbxPackageAutoInstaller` 移出 `Assets`，避免类名冲突。若其他工具仍依赖 `com.autodesk.fbx`，可以保留该包。
2. 在 Unity 中导入 [pmx2fbx_2.0.unitypackage](https://github.com/zutozuto/Pmx2Fbx/releases/download/Pmx2Fbx_2.0/pmx2fbx_2.0.unitypackage)。也可将仓库的 [Assets/Pmx2Fbx](Assets/Pmx2Fbx) 及其 `.meta` 复制到工程的 `Assets` 下。两种安装方式任选一种。
3. 打开 **PMX2FBX → PMX2FBX Converter**，选择 PMX。建议首次使用默认设置，并将输出目录设为 `Assets/Models` 下的新文件夹。
4. 需要 VRChat 配置时，先在工程中安装 VRChat Avatars SDK，再勾选 **创建 Prefab 并放入场景** 和 **适配 VRChat**。点击 **开始转换**。
5. 查看转换日志，确认左右腿、可选骨骼和口型映射。VRChat 配置保存在生成的 Prefab 上。上传前请在 Avatar Descriptor 中预览视角、眼动和表情。

**2.0 内置 FBX 7.4 写入器**，生成二进制 FBX 和静音键均无需 Autodesk SDK。基础转换也无需安装 VRChat SDK。

## 输出与模型编辑

支持手填路径、选择目录和拖入文件夹。相对路径从 Unity 项目根目录开始计算。输出栏下方会显示解析后的路径。

| 输出目录示例 | 结果 |
| --- | --- |
| `Assets/Models/Avatar` | 输出文件并导入 Unity。可生成 Avatar、材质和 Prefab |
| `Models/Avatar` | 写入项目根目录下的 Models，跳过 Unity 导入 |
| `D:\Exports\Avatar` | 写入指定目录。仅当实际位置在当前项目的 Assets 内时导入 Unity |

贴图按 PMX 记录的相对路径在模型目录内查找。启用自动贴图时，复制出的文件名带内容摘要。移动 FBX 时请一并移动 `Textures`。模型目录外的共享贴图需要先整理到模型目录中。

替换已有 FBX 前会询问，并保留同目录的隐藏备份。新 Prefab 使用独立文件名，但引用同一 FBX 的旧 Prefab 仍会随模型更新。

| 选项 | 勾选 | 取消 |
| --- | --- | --- |
| Binary FBX | 输出二进制，推荐用于 Unity 和 Blender | 输出可读的 ASCII 文本。Blender 3.6 无法直接导入 |
| 按骨尾重建骨轴 | 根据 PMX 骨尾和局部轴确定骨骼朝向，便于编辑 | 使用旧版零局部旋转，供依赖原骨轴的动画使用 |
| Rig 强制 T-Pose | 自动映射 Humanoid 时校正参考姿势 | 保留原姿势。两种模式都保留 FBX 的绑定姿势 |

### 腿骨选择与 T-Pose

- **Auto** 分别检查两侧大腿、膝盖和脚踝的权重与父子层级。普通链和 D 链同时有权重时，会提示核对并回退到 Generic。
- 打开 **PMX2FBX → 腿骨权重诊断** 查看各骨权重。可按侧手选 Standard、D 或 EX。手选只改变 Avatar 驱动的骨链，不合并权重。
- 对已导入的模型，在 Project 中选择 Humanoid FBX，设置 Avatar Definition 为 **Create From This Model**，再执行 **PMX2FBX → 对选中 FBX 的 Rig 强制 T-Pose**。该操作会影响引用同一 Avatar 的对象。
- 姿势校正依赖 Unity 编辑器内部接口。若当前版本不兼容，可在 **Rig → Configure → Pose → Enforce T-Pose** 中手动处理。

### VRChat 面部

| 功能 | 默认行为 |
| --- | --- |
| 视角球 | 依据双眼中心和眼球蒙皮估算，默认额外前移 0.5 cm，可调整 |
| 眼动 | 左右眼分别使用各自的初始旋转作为直视，默认上 10°、下 12°、左右各 15° |
| 眨眼 | 匹配双眼闭合表情，如 `まばたき` 或 `Blink`。找不到时跳过 |
| 静音 | 创建零位移的 `vrc.v_sil`，保留已有同名键。基础姿势张嘴时需要单独制作闭嘴键 |
| 口型 | 优先匹配已有的标准 VRChat 口型。可选用静音和元音近似补齐缺失辅音，默认关闭 |

| MMD | あ / A | い / I | う / U | え / E | お / O |
| --- | --- | --- | --- | --- | --- |
| VRChat | aa | ih | ou | E | oh |

近似口型会复用现有形态键。需要准确的辅音造型时，请单独制作并在 Descriptor 中指定。若静音时光照发生变化，可在 Project 中选中 FBX，将 **Blend Shape Normals** 设为 **Import**，或使用 PMX2FBX 菜单中的表情法线命令。

## Blender 往返

1. 从 2.0 导出二进制 FBX，在 Blender 中使用米制场景，场景单位倍率和导入缩放都设为 1。
2. 安装并启用可选的 [pmx2fbx_return.py](https://github.com/zutozuto/Pmx2Fbx/releases/download/Pmx2Fbx_2.0/pmx2fbx_return.py)。在对象模式选择一个骨架和绑定到它的网格，执行 **File → Export → Pmx2Fbx - Unity (.fbx)**。插件会检查对象和父级缩放，关闭动画烘焙、叶骨及应用网格修改器。
3. 手动导出时，将 **Apply Scalings** 设为 **FBX Units Scale**，Scale 设为 1，开启 Apply Unit，关闭 Apply Transform、Add Leaf Bones、Only Deform Bones、Apply Modifiers 和 Bake Animation。All Local 可能给网格和骨架叠加 100 倍的对象缩放。
4. 在 Unity 使用 **PMX2FBX → 检查选中模型的缩放与静音口型** 检查局部尺寸、世界缩放及静音键。新导入的 FBX 可能需要重新设置 Rig 和材质。编辑 Basis 时请同步检查零位移的静音键。

## 兼容性与限制

在 Windows 上验证过 Unity 2022.3.22f1、Blender 3.6.0 和 5.3.0。使用 VRChat SDK 3.10.5 的运行时组件检查过 Prefab 中的视角、口型和眼动配置。完整 VCC 工程、头显效果及上传流程尚未验证。

- 支持 PMX 2.0 / 2.1 的常见模型数据。保留三角网格和顶点表情，可展开仅含顶点表情的组合。
- MMD 专用 IK、附加变形、物理、特殊着色、SDEF/QDEF、骨骼表情及材质表情无法完整还原。转换后请检查动作、衣物、材质和表情。
- 模型、贴图和第三方 SDK 均不包含在下载包中。

## English

Pmx2Fbx is a Unity Editor tool for converting PMX models to FBX with skinning, vertex blend shapes and diffuse textures. Version 2.0 includes a binary FBX writer, weight-based leg selection, Humanoid T-pose correction and optional VRChat face setup.

1. Back up your project and remove earlier Pmx2Fbx scripts, including the old package installer. Import the [Unity package](https://github.com/zutozuto/Pmx2Fbx/releases/download/Pmx2Fbx_2.0/pmx2fbx_2.0.unitypackage).
2. Open **PMX2FBX → PMX2FBX Converter**, select a trusted PMX and choose a folder under `Assets` to import the result into Unity. Other folders receive the exported files only.
3. For VRChat, install the Avatars SDK and enable Prefab creation and VRChat adaptation. Review the view position, visemes and eye rotations on the generated Prefab.
4. For Blender round trips, use the [optional export add-on](Blender/pmx2fbx_return.py) or choose **FBX Units Scale** with Scale 1 and disable **Add Leaf Bones**. Check object scales before editing.

MMD physics, IK, special skinning and non-vertex morphs may differ or be omitted. Verify model permissions and test the avatar before uploading.
