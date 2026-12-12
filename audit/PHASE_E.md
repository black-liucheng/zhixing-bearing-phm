# 阶段 E · 人工处置、工单与复盘

2026-12-12。玩家完成拆检后，可以给每个轴箱选择处置方式、填写理由、开教学工单。按 Tab 可查看四个轴箱的进度和得分。系统把 AI 初诊、人工首判和最终结论分开记录。

[2L 处置](evidence/phase-e-decision.png) · [工单界面](evidence/phase-e-order.png) · [四箱复盘](evidence/phase-e-summary.png)

## 怎么审查

1. 使用当前工作区的 [场次启动脚本](../zhixing-mvp/run_scenarios.bat) 和 [检修场景](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity)。如果已有旧版 8001 服务，先关闭旧服务再启动。之前打开的剖面审查副本只含阶段 D。
2. 在团结点 Play，选「服务端场次」和「固定演示」。走到 2L 按 E，运行 CNN 诊断，进入人工拆检。开罩、看剖面、展开轴承、检查四件后记录完成。
3. 提交人工判断，再选择并保存复核后结论。点「进入处置与工单」，选择动作，手写依据或点「采用建议依据」，再点「确认处置」「生成教学工单」。本箱的判断和处置提交后锁定。
4. 可直接点「查看四轴箱进度」，或在行走时按 Tab。点击轴箱行可查看该箱记录。四张工单生成后时间和分数固定。工单文件在 `zhixing-mvp/data/results/inspection_orders`，按编号查找。重启服务会清空内存场次，已写入的文件保留。

## 做了什么

| 改动位置 | 作用 |
|---|---|
| [decision_policy.py](../zhixing-mvp/rules/decision_policy.py) | 用已揭示的模拟证据、最终结论和加噪标记给出教学建议。模型把握只用于提示。特征阈值未标定，单窗口无连续趋势。 |
| [workflow.py](../zhixing-mvp/scenario/workflow.py)、[sessions.py](../zhixing-mvp/scenario/sessions.py)、[scenario_server.py](../zhixing-mvp/scenario_server.py) | 记录逐箱事件、冻结初诊、校验步骤和处置、动态计算期限并写入 JSON。未提交判断的轴箱不会出现在模型命中统计中。 |
| [game_process_score.py](../zhixing-mvp/rules/game_process_score.py) 和 [接口说明](../zhixing-mvp/contract/scenarios_v1.md) | 巡检 8 分，诊断 12 分，拆检 20 分，首判 24 分，最终处置 20 分，完整工单 12 分，用时 4 分。AI 命中单列。 |
| [团结工位](../unity-client/Assets/_Project/Scripts/Workshop/) | InspectionStation、InspectionReview 增加入口。ScenarioClient、WorkflowClient 校验场次和轴箱。InspectionWorkflow 展示处置、开单和复盘。 |
| [接口测试](../zhixing-mvp/tests/test_workflow.py) 和 [团结检查](../unity-client/Assets/_Project/Scripts/Workshop/Editor/InspectionStationCheck.cs) | 新增 6 项 Python 测试及 RunWorkflow 四箱端到端检查。工单目录单独排除出版本控制。 |

## 实测

| 结果 | 检查与证据 |
|---|---|
| PASS | [Python 24 项测试](evidence/phase-e-python.txt)。含未提交时的答案隔离、跳步、重复开单、错误轴箱、写入失败后重试、跨年期限、动作错误扣分、AI 与玩家分离。 |
| FAIL 后重测 PASS | [首次联调](evidence/phase-e-first.txt)时 Windows 拒绝在临时工程中创建服务端结果目录。服务明确返回 500。将测试服务放到仓库独立的临时目录，使用相同程序重测，全部四张工单写入成功。正式工程的工单目录已验证可创建。 |
| PASS | [团结 Play Mode](evidence/phase-e-unity.txt) 实际调用本机 CNN。固定演示下 2L 初诊内圈 58.01%，脚本按已知答案选择外圈并开出专项检查工单，期限从生成时间起算 48 小时。四箱合计 60 个事件。复盘显示 AI 命中 3/4、脚本玩家 100/100，新局为零分且没有上一局记录。Console 错误 0。 [工单原件](evidence/phase-e-2l-order.json) · [完整场次](evidence/phase-e-session.json) |
| PASS | [离线回放](evidence/phase-e-offline.txt) 逐箱验证位置、终端、回放与退出，Console 错误 0。前一阶段的纵横剖面、偏斜和三类损伤检查也通过。 |
| FAIL / NOT RUN | [旧评分命令](evidence/phase-e-legacy.txt)退出码 2。工作树与可见 Git 历史缺少 rules/test_score.py 和 rules/score.py，旧 Python 评分用例未执行。保留原 [score.json](../unity方案/score.json)、warning_rules.py 和旧回放。另一分支的旧结算实现用于核对流程，未移入当前分支。 |
| NOT RUN | 真人操作、Windows 独立构建和现场断网彩排。截图的用时和得分来自已知答案的自动化脚本，不能代表真人检修速度或准确率。 |

团结 2022.3.61t15 在独立工程中使用当前 Assets 和 ProjectSettings、此前验证的包清单。测试服务仅监听本机 8154，正式工程仍用 8001。固定演示与四类均衡的 2L 分配不同。工单动作、时限、计分权重与用时门槛均为本阶段设定的训练参数，未做工程标定。时间从服务创建场次起算，包含暂停。

## 执行命令

以下保留关键参数。Python 命令在 zhixing-mvp 或其临时测试副本下执行。PROJECT 和 LOG 代表隔离的工程目录与本次日志文件。团结日志仅保留测试标记及报错，去除与验收无关的编辑器账户信息。

~~~text
../.venv/Scripts/python.exe -B -X utf8 rules/test_score.py
../.venv/Scripts/python.exe -B -X utf8 -m unittest discover -s tests -v
python -B -X utf8 -u scenario_server.py --port 8153
python -B -X utf8 -u scenario_server.py --port 8154
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionStationCheck.RunWorkflow -logFile LOG
Tuanjie.exe -batchmode -nographics -projectPath PROJECT -executeMethod InspectionStationCheck.Run -logFile LOG
~~~

## Git 变更和下一步

本阶段涉及团结工位及检查脚本 8 个文件、场次服务与规则等 8 个文件、报告和 10 份证据。没有修改 FBX、场景、模型权重或旧预警规则。现有包清单、Web、模型实验及其他工作区改动不属于本阶段提交。

待审查通过后，阶段 F 再做异常场景和连续运行验证、Windows 构建、断网彩排与交付检查。
