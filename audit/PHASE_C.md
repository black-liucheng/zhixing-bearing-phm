# 阶段 C · 实时 CNN 诊断

2026-12-12。本阶段让团结工位在玩家点击「运行 CNN 诊断」时，通过本机 Python 服务对该轴箱的实际振动波形运行 CNN。终端显示预测、置信度、推理耗时和模型版本。

## 怎么体验

双击 [run_scenarios.bat](../zhixing-mvp/run_scenarios.bat)，等窗口显示 `model_ready=True` 后保留窗口。在团结打开 [InspectionWorkshop.unity](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity)，按 Play，选择「服务端场次」和「固定演示」。对准 1L 或 2L，按 E 后点击「运行 CNN 诊断」。

[2L 实机终端](evidence/phase-c-terminal.png)

## 怎么实现

| 文件 | 改动 |
|---|---|
| zhixing-mvp/model/input_spec.py、model/inference_service.py | 统一四类顺序、1024 点窗和 12000 Hz 输入要求。服务启动时只加载一次现有 best.pt，校验 state_dict 并试跑一次。在每次诊断中使用同一个内存模型，按登记的哈希校验波形。 |
| zhixing-mvp/model/infer.py、scenario/registry.py | CLI 与服务共用加载、截窗及预测函数。保留 CLI 原输出及工作树已有的可选权重文件和文件缓冲区用法。案例库与服务共用输入要求。 |
| zhixing-mvp/scenario_server.py | 增加 health 和 diagnose。只按 session_id 与 position 查已登记的案例。每次诊断记录请求编号、波形和权重哈希、版本、概率和延迟。公开响应无真实类别、案例 ID 或复核证据。 |
| 团结 ScenarioClient、InspectionStation 和 ProjectSettings | 服务端场次按钮请求实时推理。返回或换箱后丢弃上一条请求的迟到结果。离线入口仍播放旧案例。为本机 HTTP 客户端启用 Player Settings 的 HTTP 支持，客户端固定使用 127.0.0.1:8001 且不跟随重定向。 |
| tests/test_live_diagnosis.py 和 InspectionStationCheck.cs | 验证真实模型、响应字段、常驻加载、失败路径和工位显示。 |

本次使用既有四分类权重，类别为正常、内圈、外圈、滚动体。权重 Git 内容和波形文件均沿用现有文件。类别次序由训练脚本和输入契约核对，当前权重只包含 state_dict。API 的置信度是最大分类概率，未引入故障严重度规则。

[接口契约](../zhixing-mvp/contract/scenarios_v1.md)

## 实际结果

固定演示种子为 `20261211`。以下为团结图形 Play Mode 实际触发的四次诊断。

| 轴箱 | CNN 预测 | 置信度 | 服务记录推理耗时 |
|---|---|---:|---:|
| 1L | 正常 | 99.94% | 6.605 ms |
| 2L | 内圈 | 58.01% | 1.659 ms |
| 2R | 外圈 | 99.90% | 1.252 ms |
| 1R | 外圈 | 88.42% | 1.348 ms |

2L 是加噪的外圈故障，误判与阶段 0 实跑结果一致，可在下一阶段用于验证人工复核流程。上表记录四次单机推理，统计范围是输入处理、模型前向及概率计算。波形读取、特征计算、HTTP 和界面刷新不计入该指标。

| 检查 | 结果 |
|---|---|
| Python 自动化 | **PASS**。14 项。覆盖两例真实概率、概率和及最大值、一次权重加载、无真值响应、无效请求、坏或缺少权重、波形异常及超时。超时测试通过延迟夹具触发 504，同时验证健康接口仍可响应，额外诊断返回模型繁忙。 [原始输出](evidence/phase-c-python.txt) |
| 团结真实推理 | **PASS**。四箱 HTTP 诊断都返回各自会话的结果，Console 错误为 0。 [团结记录](evidence/phase-c-unity-live.txt) · [服务原始 JSON 日志与文件哈希](evidence/phase-c-runtime.txt) |
| 团结模型不可用 | **PASS**。临时服务读取缺失权重路径，四箱终端均显示「模型权重文件缺失」，无回放结果。 [失败路径输出](evidence/phase-c-unity-model-unavailable.txt) |
| 离线回放和 CLI | **PASS**。团结四箱离线回放回归通过。临时 Python 工程执行原单例命令并写出结果，主工作树的发布 JSON 未写入。 [回放测试](evidence/phase-c-unity-replay.txt) · [CLI 原始输出](evidence/phase-c-cli.txt) |
| Windows 独立构建、真人体验及现场指标 | **NOT RUN**。图形 Play Mode 在临时工程副本中完成。Unity 端的连接断开、超时及非法成功响应提示尚未逐项实测。 |

测试入口如下，PROJECT 和 LOG 为临时副本及日志路径。Python 使用仓库的 .venv 执行。

~~~text
python -B -X utf8 -m unittest discover -s tests -v
python -B -X utf8 model/infer.py --case normal_01
python -B -X utf8 -u scenario_server.py
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionStationCheck.RunScenario -logFile LOG
Tuanjie.exe -batchmode -nographics -projectPath PROJECT -executeMethod InspectionStationCheck.RunMissingModel -logFile LOG
Tuanjie.exe -batchmode -nographics -projectPath PROJECT -executeMethod InspectionStationCheck.Run -logFile LOG
~~~

阶段 D 的人工拆检与证据揭示在本阶段审查通过后开始。
