# unity-client — 演示端工程

轴箱轴承状态监测的 Unity 演示端。服务端场次通过本机 Python 服务分配样本并运行 CNN。离线回放结果来自 `Assets/StreamingAssets/cases.json`。

## Windows 体验版

完整解压 `ZhixingInspection-Win64.zip` 后，双击「启动检修.bat」。随包的 Python 会校验模型与数据，在本机自动分配端口并启动游戏。请保留启动窗口，直到退出游戏。直接点 Player 中的 exe 需要另行启动默认 8001 服务。

按 E 开终端，完成 CNN 诊断和人工拆检。提交判断并保存复核后结论后，选择处置、填写依据并生成教学工单。行走时按 Tab 可看逐箱进度和复盘。四张工单生成后结算。详见[试玩与故障恢复说明](../zhixing-mvp/tools/inspection-guide.txt)和[构建与验收记录](../audit/PHASE_F.md)。

诊断支持正常、内圈、外圈、滚动体四类，保持架仅供观察。拆检外观由案例标签映射，图谱来自本箱波形。模型把握和损伤严重度分别处理。游戏不提供真实剩余寿命预测。离线回放只展示固定案例，服务不可用时实时诊断会明确报错。

## 引擎版本（必须一致）

| 项目 | 值 |
| --- | --- |
| 引擎 | 团结引擎 Tuanjie（Unity 中国版，2022.3 内核） |
| 版本号 | `2022.3.61t15` |
| Tuanjie 版本 | `1.6.14` |

**三个人必须装完全相同的版本号。** 差一个小版本就会弹升级提示，升完场景就变。装之前先在群里报一下自己的版本号。

> 为什么不用国际版 Unity：这台机器上团结引擎已经装好并激活，国内 CDN 下载快，校园网不会卡在许可证激活上。API 和 Unity 2022.3 基本一致，网上教程照样能用。

## 怎么打开

1. 装好 Tuanjie 1.6.14。
2. 打开 **Tuanjie Cowork**（新版客户端，旧版叫 Tuanjie Hub），添加/打开已有项目 → 选到**本目录**（`unity-client/`，不是仓库根目录）。
3. 首次打开会生成 `Library/`（1～2 GB，已被 .gitignore 忽略，不用提交）。
4. 打开 [InspectionWorkshop.unity](Assets/_Project/Scenes/InspectionWorkshop.unity)，按 Play。

**不要把工程建在仓库外面。** 工程必须就在 `unity-client/`，否则场景和脚本对不上。

## 目录约定

```
unity-client/
├── Assets/
│   ├── _Project/            我们的东西全放这里，和第三方资源分开
│   │   ├── Scripts/         C# 脚本
│   │   ├── Scenes/          场景
│   │   ├── Prefabs/         预制体
│   │   ├── Materials/       材质
│   │   └── Fonts/           TextMeshPro 中文字体（SDF）
│   └── StreamingAssets/     打包后原样带进 exe 的数据
│       ├── cases.json       诊断结果，刘晨导出
│       └── img/             现场图片（可选）
├── Packages/manifest.json   依赖清单（已精简，别随手加包）
└── ProjectSettings/         工程设置（已配好，见下）
```

**需要新增顶层文件夹时先问一句**，`Assets/` 下的顶层目录一多就乱了。

## 检修工位与转向架

当前工位使用 [InspectionBogie.fbx](Assets/_Project/Models/InspectionBogie.fbx) 导入模型。用 WASD 走动、鼠标转向，靠近轴箱并对准后按 E 打开终端。工位按 Esc 可暂停并返回入口。

- 「服务端场次」使用本地 Python 分配案例。先运行 [run_scenarios.bat](../zhixing-mvp/run_scenarios.bat)，看到 `model_ready=True` 后保留窗口。再在工位入口选择分配模式、填写种子并创建场次。靠近轴箱按 E，并点击「运行 CNN 诊断」。终端会显示样本来源、预测类别和模型置信度。服务接口见[场次与诊断服务 v1](../zhixing-mvp/contract/scenarios_v1.md)。
- 「进入离线回放工位」直接播放已发布的固定案例，在终端点击「运行诊断回放」可见预先生成的结果。

在服务端场次完成诊断后，可点「进入人工拆检」。打开外罩后先看装配剖面，拖拽旋转、滚轮缩放，可切换纵切和横切。打开「轴线对照」可比较正常轴线与当前姿态。点「完成剖面观察」再展开轴承，逐件检查后提交判断。服务随后揭示仿真证据，可单独保存复核后的结论。

拆检台的三维视图支持左键拖开零件、右键旋转选中件、滚轮缩放，并可聚焦或复位。选中零件后可切换时频图和包络谱。图谱来自本局轴箱的同一段波形，包络谱提供所选分件的特征频率参考。首次体验此版本时，关闭旧场次服务窗口后重新启动。

用「四类均衡」和种子 `20261211` 可对照 1R 内圈裂线、2L 滚子端面擦伤和 2R 外圈滚道剥落，1L 为正常对照。聚焦滚动体后，可用「上一颗」「下一颗」比较滚子端面。 [审查截图与参考图鉴](../audit/PHASE_D_DETAIL.md#三类损伤对照)

旧程序化场景及建模工具位于 [旧版归档](../archive/legacy-procedural-bogie/README.md)。当前构建场景为 `InspectionWorkshop.unity`。

## 已配好的工程设置（不要改）

- `EditorSettings.m_SerializationMode = 2`（Force Text）：`.unity` / `.prefab` 存成文本，git 才能 diff 和合并。
- 分辨率 1600×900，窗口可调，`runInBackground = 1`。
- 公司名 `ZhixingRailInspection`，产品名 `BearingPHM`。
- 包清单只留 TMP、UGUI、Test Framework、VS 集成和必要模块；2D 特性包、可视化脚本、时间轴都去掉了。

## 智能合并

`.gitattributes` 已把 `*.unity`、`*.prefab`、`*.asset`、`*.mat`、`*.controller`、`*.anim` 交给团结引擎自带的 YAML 合并工具。每台机器配一次：

```bash
git config merge.unityyamlmerge.name "Tuanjie SmartMerge"
git config merge.unityyamlmerge.driver "\"C:/Program Files/Tuanjie 2022.3.61t15/Editor/Data/Tools/TuanjieYAMLMerge.exe\" merge -p %O %B %A %A"
```

> 路径里的版本号改成你自己装的位置。Windows 上路径有空格，两侧的双引号和反斜杠都不能少。

## 分工

| 谁 | 负责 |
| --- | --- |
| 吴宣 | 整个 `unity-client/`：场景、预制体、材质、UI、打包 |
| 刘晨 | `Assets/StreamingAssets/cases.json`、`Assets/_Project/Scripts/DiagnosisData.cs`、`CaseLoader.cs` |
| 涂李康 | 不碰这个工程，只维护 `unity方案/score.json` 和答辩材料 |

**场景文件同一时间只允许一个人改。** 吴宣改场景前在群里说一声，改完立刻 push。

## 第一次打开后可能出现的一处改动（别提交）

团结引擎的 AI 扩展（Codely）会往 `Packages/manifest.json` 里自动加两个包，其中一个指向本机路径 `.codely-cli/`。这行提交上去，别人拉下来会解析失败、工程直接打不开。

**提交前如果看到 `manifest.json` 被改了，还原它：**

```bash
git checkout -- unity-client/Packages/manifest.json
```

`.codely-cli/` 和 `.codelyignore` 已经写进根目录的 `.gitignore`，不用管，别删也别提交。

## 数据契约

`cases.json` 结构和 `zhixing-mvp` 导出的保持一字不差，字段说明见 `unity方案/README.md`。改字段名必须两边同时改，否则演示当天会读空。

## 打包

`File → Build Settings → Windows x86_64`，不勾 Development Build，输出到仓库根的 `Build/`（已忽略）。**固定用吴宣的机器打包**，每次打完发一版 zip 到群里。
