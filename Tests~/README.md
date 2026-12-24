# 本地验证

这些脚本仅供开发者在独立的测试工程中使用。安装包不含测试代码。Unity 版本、模型和插件设置不同，样本断言也可能不同。

## 不需要外部模型的回归测试

1. 在空白 Unity 2022.3 工程导入插件。将本目录的 `Pmx2FbxRegression.cs` 复制到 `Assets/Editor`。测试脚本与插件需要在同一个编辑器程序集。
2. 保存后关闭测试工程，用下方命令执行。路径换成本机实际值。
3. 打开日志，查找 `REGRESSION_PASS 61` 和退出码 0。每次生成新的 `Assets/回归 测试 …` 目录，测试输入位于工程的 `Library` 下。

```powershell
$editor = 'D:\Unity\2022.3.22f1\Editor\Unity.exe'
$project = 'D:\Test\PmxCheck'
& $editor -batchmode -nographics -quit -projectPath $project -executeMethod Pmx2FbxRegression.Run -logFile "$project\regression.log"
```

覆盖 8 位和 16 位顶点索引、损坏文件、父骨循环、混合权重、重名、同名备份、取消、故障恢复、标准口型保护、缺失元音、材质映射、主贴图分组、无贴图和缺图处理、静态模型、预制体重开、路径和 ASCII／二进制输出。缺少 SDK 时验证 VRChat 前置条件，有 SDK 时验证仅静音键不会被当作有效语音口型。回滚测试在独立工程内故意抛出并捕获导入阶段异常。

## 可选的实模测试

`Pmx2FbxSampleChecks.cs` 针对阿芙 2.0 这组固定文件。需另外合法取得模型，本包不提供。将脚本放在 `Assets/Editor`，设置环境变量 `PMX2FBX_SAMPLE` 为同时包含 `阿芙2.0.pmx`、`枪.pmx`、`箱子.pmx` 及相应贴图的目录。也可在测试工程上一级使用单行 UTF-8 文本 `modelpath.txt` 指向该目录。测试要求工程未安装 Autodesk FBX SDK。

```powershell
$env:PMX2FBX_SAMPLE = 'D:\Test\Sample'
& $editor -batchmode -nographics -quit -projectPath $project -executeMethod Pmx2FbxSampleChecks.Run -logFile "$project\sample.log"
```

- 普通工程预期 `SAMPLE_PASS 90 VRChat False`。两种材质模式都核对材质数、材质槽和每个子网格的三角面数，并检查来回切换模式后手动调色是否保留。另检查左右膝弯曲时的实际网格变化、T-Pose、静音键和开箱动画采样。
- 包含 VRChat Avatars SDK 3.10.5 的工程预期 `SAMPLE_PASS 238 VRChat True`。额外检查日文、英文、双语三种导出命名，15 个槽位与 SDK 的 Viseme 枚举顺序、形态键名称、顶点位移差异、元音来源、禁用自动口型、双眼眨眼和四向眼动。
- 同时复制两个测试脚本和 `VerifyCandidate.cs` 时可用 `-executeMethod VerifyCandidate.Run` 连续执行，结束标记为 `ALL_PASSED`。

批处理测试不会上传内容。测试脚本会在工程中写入模型资产、临时更改测试场景及执行撤销。不要在正在制作角色的工程里运行。
