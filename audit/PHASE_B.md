# 阶段 B · 受控随机案例与真值隔离

2026-12-12。本阶段让检修工位每局从本地 Python 服务获取四个轴箱的样本。服务端保存真实类别和复核证据，终端显示位置、样本来源、采样率与加载状态。

## 怎么体验

1. 双击 [run_scenarios.bat](../zhixing-mvp/run_scenarios.bat)。看到 `6 cases ready` 后保留窗口。
2. 在团结编辑器打开 [InspectionWorkshop.unity](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity) 并按 Play。
3. 点击「服务端场次」，选择「四类均衡」「随机抽样」或「固定演示」。可直接使用种子 `20261211`，然后点击「创建场次并进入工位」。
4. 对准任一轴箱按 E，查看本局分配的样本信息。固定演示的 1R 和 2L 会显示加噪派生来源。回到入口可另开一局，或进入离线回放工位。

[工位截图](evidence/phase-b-walking.png) · [终端截图](evidence/phase-b-terminal.png)

## 实现和影响范围

| 文件 | 用途 |
|---|---|
| zhixing-mvp/scenario/registry.py | 启动时检查六组实际波形和元数据。逐案校验路径、长度、数值、采样率、来源和四分类标签。可用案例库含数据摘要版本。 |
| zhixing-mvp/scenario/sessions.py | 用固定种子分配 1L、1R、2L、2R。会话在内存中保存位置、真实类别和证据，导出时显式列出可公开字段。 |
| zhixing-mvp/scenario_server.py、run_scenarios.bat | 启动本机 `127.0.0.1:8001`，提供场次 API。旧 Web 回放仍使用原服务。 |
| Unity 的 ScenarioClient、InspectionStation、BogieController 和工位场景 | 增加服务端场次入口和终端视图。进入离线回放时才加载旧案例数据，切回入口时清除旧选中和结果。 |
| test_scenarios.py、InspectionStationCheck.cs | 验证三个分配模式、隔离字段、坏数据、真实 HTTP 响应和团结逐箱交互。 |

[场次 API 契约](../zhixing-mvp/contract/scenarios_v1.md)

## 验收

| 检查 | 实际结果 |
|---|---|
| Python 数据与接口 | **PASS**。8 项自动化测试通过，包含缺波形、采样率错误、保持架标签、短波形、重复位置、无效请求、公开字段和 HTTP 状态码。首次在沙箱内执行时环回请求被 WinError 10013 拒绝，授权连接本机后全数通过。[Python 原始输出](evidence/phase-b-python.txt) |
| 种子复现 | **PASS**。同一案例库版本、同一模式下，用 20261211 连建两局，三个模式逐箱分配一致，场次 ID 各异。均衡和随机还测了多组种子。[服务端对照记录](evidence/phase-b-seeds.txt) |
| 真值隔离 | **PASS**。会话响应没有返回真实类别、原始案例 ID、文件路径、故障部件及证据；新端口原回放复核地址返回 404。Unity 的场次终端通过公开数据对象显示信息。固定演示与本地原始资料可在工作树查阅，隔离范围为新入口及场次接口。 |
| 团结图形 Play Mode | **PASS**。临时工程副本使用本机端口创建场次，异常响应时留在菜单，四个终端逐一读取各自位置的样本，退出重新进入取得新会话。Console 错误 0。[场次模式日志](evidence/phase-b-unity-scenario.txt) |
| 既有离线回放 | **PASS**。独立运行四个轴箱的进入、数据绑定和结果回放，Console 错误 0。[离线模式日志](evidence/phase-b-unity-replay.txt) |
| Windows 独立构建、真实模型 API | **NOT RUN**。本轮通过编辑器和本地场次 API 验收；实时 CNN 诊断安排在阶段 C。 |

本地验证命令如下。PROJECT 和 LOG 分别为临时工程及对应日志路径。Python 测试在 zhixing-mvp 目录执行。

~~~text
python scenario_server.py
python -m unittest discover -s tests -v
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionStationCheck.RunScenario -logFile LOG
Tuanjie.exe -batchmode -nographics -projectPath PROJECT -executeMethod InspectionStationCheck.Run -logFile LOG
~~~

本阶段只提交新场次模块、接口与测试、工位接入和报告。案例波形、模型权重和现有 Web 服务沿用原文件。阶段 C 在审查通过后开始。
