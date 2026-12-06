# unity-client — 演示端工程

轴箱轴承状态监测的 Unity 演示端。演示时**不联网、不实时推理**，所有诊断结果来自 `Assets/StreamingAssets/cases.json`。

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
4. 打开 `Assets/_Project/Scenes/` 里的场景，按 Play。

### 巡检演示

打开 `Assets/_Project/Scenes/InspectionDemo.unity` 并按 Play。按场次顺序完成 `1L → 1R → 2L → 2R`。每个轴箱需运行诊断、选动作和时限，进度达到 4/4 后统一提交。点击结算表任一行可切换三张证据图并查看来源与真值。点击「重新开始」后恢复 0/4。

主线由 `StreamingAssets/scenario.json` 的 `scenario.bindings` 指定。某轴箱有备用案例时，可在巡检中切换该箱的案例。网页版读取 `zhixing-mvp/web/scenario.json`，两份场次文件同步更新，以保持四箱顺序和讲稿一致。

当前四箱评分沿用 `score.json` 的权重和评级。诊断项按四箱证据齐全计分，预警处置按与参考等级的距离计分，工单按部位、动作、时限计分，结算可查看每箱的扣分原因。

巡检中点击轴箱本体或「拆解轴承」，可点选外圈、内圈和滚动体。读取 1D-CNN 初检后，点「目视检查」可放大该零件并解锁模拟拆检线索。玩家可结合振动图和已检查的零件记录疑点，也可选「暂无异常」或「证据不足，待复核」。结算逐箱并排显示人工判断、1D-CNN 预测和样本真值。

模拟拆检线索由 `StreamingAssets/inspection_clues.json` 按案例和部件配置。浅擦痕、模拟剥落和点蚀由 [Blender 生成脚本](../工创赛方针/build_inspection_wear.py) 导出，装配模型仍沿用 v2。2L 的初检指向内圈，目视检查外圈只看到可疑浅痕，适合演示证据不足时如何选择复测。

「智行 → 巡检演示 → 打包 Windows 64 位」会把程序及数据打包到仓库根目录的 `Build/BearingPHM/`。分发时压缩整个目录。案例、图片和评分配置分别来自 `StreamingAssets/cases.json`、`img/` 和 `score.json`，工单日期是离线样例日期。若涂李康更新 `unity方案/score.json`，将同一份配置同步到 `StreamingAssets/score.json` 再打包。

模型以 [Blender v1 源文件](../工创赛方针/轴箱轴承模型_v1.blend) 为输入，当前可查看 [v2 模型](../工创赛方针/轴箱轴承模型_v2.blend)。要重新生成游戏资产，使用 Blender 打开 v1 源文件，以后台模式执行 [导出脚本](../工创赛方针/export_tuanjie_model.py)，生成 `Assets/_Project/Models/InspectionBogie.fbx`。v2 包含箱体倒角、贯通轮盘孔和轻量化的轴承及悬挂零件。FBX 由团结引擎直接导入。结构参考 [SKF《铁路技术手册》](https://cdn.skfmediahub.skf.com/api/public/0901d196802753c5/pdf_preview_medium/0901d196802753c5_pdf_preview_medium.pdf#page=43) 和 [转臂定位轴箱结构示意](https://patentimages.storage.googleapis.com/6b/57/b3/eaf7310101169c/CN204674607U.pdf)，用于比赛的结构和故障部位展示。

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

## 轴箱模型：菜单一键生成（程序化建模）

120km/h 速度级 B 型地铁拖车转向架结构（蓝本：机械帝国《120km速度级B型地铁拖车转向架》模型文件清单，结合《地铁车辆轴箱轴承异响故障分析研究》与 T/CAMET 04025—2021），用纯代码生成（Unity 基础几何体），没有外部模型文件，git 里只有脚本，三台机器生成结果完全一致：

- 两根车轴 + 四个详细车轮（轮箍分段壳/轮盘/轮毂/减重孔，Play 时慢速转动）；轴距 2200 mm、轮径 840 mm、轨距 1435 mm、轴重 14 t（B 型地铁参数）
- 驱动轮对特征（沐风《机车驱动轮对》）：每轴 20 齿传动齿轮 + 开式齿轮箱（顶板/两侧板/端板）、车轮与齿轮压装挡肩
- 四个**转臂式轴箱** `1L / 1R / 2L / 2R`：轴箱体、前端盖、后端盖、双列圆柱滚子轴承（外圈/内圈/双列滚子/保持架/两端密封圈）、转臂+橡胶节点定位、弹簧安装座、双圈弹簧、传感器块
- B 型构架：两根侧梁、两根端梁、牵引横梁、牵引拉杆、抗侧滚扭杆
- 制动系统（free3d《Bogie》结构）：盘形制动（每轴 2 制动盘 + 夹钳单元，闸片+吊架）+ 踏面制动单元（每轮闸瓦+吊杆+制动缸）
- 点击轴箱选中：悬停发蓝、选中发亮；轴箱体颜色 = `cases.json` 的 `level`（绿/琥珀/橙/红，与网页版、PPT 同一套色）
- 故障部位高亮：内圈/外圈故障在轴承上亮红点，滚动体故障时第 0 号滚子变红
- 默认选中 1L（正常案例，与网页版一致）

### 生成步骤

1. 开工先 `git pull`，再打开工程（首次导入等 5–15 分钟是正常的）。
2. 菜单 `智行 → 轴箱模型 → 检查工程设置`，Console 全绿再往下。
3. `智行 → 轴箱模型 → 新建 Main 场景并生成模型`（已有场景时用「生成或重建转向架模型」）。
4. **Ctrl+S 保存场景**，进 Play：
   - 点四个轴箱应能选中；1L 绿（正常）、1R/2L/2R 红（严重），对应轴承上有故障红点；
   - Console 不红。
5. `智行 → 轴箱模型 → 运行行为自检`：37 项应全部 PASS（结构/坐标/碰撞体/四色映射/故障高亮/数据绑定），Console 不红。
6. 「运行诊断」暂由 GameRoot 上 `BogieController` 组件的右键菜单「运行诊断（模拟）」触发，延迟 1.2 秒后 Console 输出结果（手册 2.2 第 6 步约定）；正式按钮在 UI 阶段接 `RunDiagnosis()`。

> 轴箱编号是 ASCII（`1L` 等）；生成模型时菜单会自动导入 TMP Essential Resources（非交互方式，批处理下不生效），编号即可显示；若仍不显示，手动执行 `Window → TextMeshPro → Import TMP Essential Resources`。「轴一/轴二」中文标签要等
> `Assets/_Project/Fonts/` 里放了思源黑体 SDF（手册第 5 步）才会生成。

### 改模型改哪里

- 模型尺寸：`Assets/_Project/Scripts/Model/BogieBuilder.cs` 顶部的常量（米）。
- 等级颜色：`Assets/_Project/Scripts/LevelPalette.cs`（与网页版、PPT 同步）。
- 案例数据：只改 `StreamingAssets/cases.json`（刘晨导出），代码不写死任何案例。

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
