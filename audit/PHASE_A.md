# 阶段 A · 第一人称检修工位

2026-12-11。本阶段的交付是一个可在 Main 场景里进入、操作并退出的检修工位。终端使用当前项目已有的固定回放案例。

## 当前审查版本：导入模型工位

初版工位选用了 main 的程序化转向架。复核模型版本后，从本地巡检演示分支 codex/inspection-data-integration 的 97d47f8 取回 Blender 导出的 InspectionBogie.fbx，并沿用原 InspectionDemo 的模型实例、灯光和轨道。FBX 与该提交中的文件字节相同，SHA-256 为 `7855071af535d5a49bff485483b0365f9e7020d644d3e2ebac7fe7654a8afc68`。

在团结编辑器打开 [InspectionWorkshop.unity](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity)，按 Play 并选择“进入第一人称检修工位”。工位碰撞根据导入模型的范围设置，四个交互区取自各自轴箱外壳。构建设置以该场景为首场景。旧 Main.unity 已恢复到 Phase 0 的原始内容。

- **PASS**。用同一 Play Mode 命令打开新工位，逐箱检查四个外壳的网格资源，全部来自 InspectionBogie.fbx。走位阻挡、四箱终端与回放、暂停和返回均通过，Console 错误为 0。[新版 Play Mode 输出](evidence/phase-a-fbx-play.txt)
- **PASS**。重新运行原转向架的 78 项自检，退出码 0。[旧模型回归](evidence/phase-a-fbx-legacy.txt)
- **NOT RUN**。真人键鼠体验和 Windows 独立构建。继续留在阶段 A 供审查。

[新版工位截图](evidence/phase-a-fbx-walking.png) · [新版终端截图](evidence/phase-a-fbx-terminal.png)

## 初版历史记录

以下记录对应 a7da253 中旧 Main 场景的程序化模型，包括当时的画面和帧率。体验以本页开头的新版工位入口为准。

## 初版体验路径

用团结引擎 2022.3.61t15 打开 unity-client，打开 Assets/_Project/Scenes/Main.unity，按 Play。点击左下角“进入第一人称检修工位”。用 WASD 走动，鼠标转向，准星对准附近轴箱后按 E。终端显示位置、数据状态、样本来源，点击“运行诊断回放”即可查看预测和置信度。E 或 Esc 关闭终端。在工位按 Esc 暂停，可调灵敏度、画质或返回主菜单。

[工位实机截图](evidence/phase-a-walking.png) · [终端实机截图](evidence/phase-a-terminal.png)

## 实际改动

| 文件（脚本位于 Assets/_Project/Scripts/Workshop） | 用途 |
|---|---|
| Assets/_Project/Scenes/Main.unity | 在 GameRoot 增加入口组件。已有转向架、四箱和总览相机继续使用。修改前另存临时备份，原场景也保存在基线提交 65bd6e1。 |
| InspectionBay.cs | 运行时生成工位地面、轨道、墙、通道标线和照明，并为转向架设置阻挡区域。 |
| InspectionPlayer.cs、AxleBoxInteractable.cs | 使用现有 Input Manager、CharacterController 和单一第一人称相机移动。2.25 米范围内从准星发射射线，通过宽于壳体的交互区域选中轴箱。 |
| InspectionStation.cs | 处理总览、行走、终端与暂停，控制鼠标和相机。复用 BogieController 的案例绑定、回放和选箱事件。在工位中停止车轮演示转动。 |
| Editor/InspectionStationCheck.cs | 实际进入 Play Mode，通过玩家移动、转向与交互函数绕车逐箱访问，验证绑定和回放，记录相机渲染次数并保存图形模式截图。 |

新增脚本及目录均有 Unity meta 文件。本阶段的 Git 改动还包括本报告及 audit/evidence/phase-a-* 验收证据。

## 实测

测试运行在本机临时工程副本中，使用当前 Assets、Packages 和 ProjectSettings。以下为执行入口，PROJECT 和 LOG 表示临时工程及其日志路径。

~~~text
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionStationCheck.Run -logFile LOG
Tuanjie.exe -batchmode -nographics -quit -projectPath PROJECT -executeMethod BogieModelSelfCheck.RunBatch -logFile LOG
~~~

| 检查 | 结果 |
|---|---|
| 走向转向架、机体阻挡与相机切换 | PASS。角色从出生点移动并被转向架挡住。往返总览后场景均只有一台活动相机，再次进入只有一个角色控制器。 |
| 四箱交互 | PASS。按 1L → 2L → 2R → 1R 绕车行走。每站的准星、终端位置、案例与回放结果一致，关闭终端后清除当前结果。 |
| 暂停、恢复、返回主菜单 | PASS。测试校验状态、时间缩放、相机恢复和再次入场的出生位置。 |
| 图形版 Play Mode | PASS。最终运行退出码 0，测试期间 Console Error / Exception / Assert 为 0。截取并检查了 1L 提示及回放终端的中文显示。 |
| 编辑器渲染实测 | 游戏相机 5.11 秒渲染 837 次，平均 163.6 FPS。Game View 1707 × 575，RTX 5060 Laptop GPU。该短测包含四个终端的回放等待；目标展机与 Windows 独立程序帧率待测。 |
| 已有模型自检 | PASS，78 项。 |
| 真人键鼠手感、逐档画质观感、现场独立构建 | NOT RUN。操作链使用 Play Mode 自动驱动，人工体验留给阶段审查。 |

首次图形测试在 1L 截图后的交互断言失败。随后对重新锁定鼠标后的首帧位移做了抑制，并让测试在截图后重新瞄准。检查截图时还发现终端背景与模型重叠、字行裁切，已改用实色底和独立行高。最终图形测试记录见下。

[首次断言输出](evidence/phase-a-first-gameview.txt) · [最终 Play Mode 输出](evidence/phase-a-play.txt) · [旧模型自检输出](evidence/phase-a-legacy.txt)

审查通过后的下一阶段为 B，由 Python 按固定 seed 分配四个位置的案例，并在服务端保存真值。
