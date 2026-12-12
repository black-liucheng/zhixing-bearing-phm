# 阶段 D · 人工拆检复核

2026-12-12。工位现在可以在 CNN 初诊后打开轴箱的拆检近景。玩家检查零件并提交人工判断，服务才揭示场次答案和模拟损伤。原 AI 初诊、人工判断、复核后结论各自保存。

## 怎么体验

1. 双击 [run_scenarios.bat](../zhixing-mvp/run_scenarios.bat)，待窗口显示 `model_ready=True`。
2. 在 [InspectionWorkshop.unity](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity) 中按 Play。选择「服务端场次」和「固定演示」。
3. 到 2L 按 E，依次点「运行 CNN 诊断」「进入人工拆检」「打开外罩」「暴露并展开轴承」。
4. 逐个查看外圈、内圈、滚动体和保持架，点击「记录检查完成」。选一个人工判断并提交。界面会揭示场次答案，可以再保存复核后结论。

[揭示前的分件视图](evidence/phase-d-inspection.png) · [2L 复核结果截图](evidence/phase-d-review.png)

## 改动

| 位置 | 内容 |
|---|---|
| Python scenario/reviews.py、sessions.py、errors.py 和 scenario_server.py | 以轴箱为单位保存初诊快照和拆检进度。服务校验动作顺序，提交后才返回证据，记录各次状态变化。 |
| 团结 BearingReviewView.cs、InspectionReview.cs 和工位终端 | 在单独的近景渲染中复用导入 FBX 的分件。移动外罩并展开轴承，蓝色显示当前选中的零件，红色显示提交后揭示的模拟损伤。FBX 的参考滚子与其余滚子在预览中归到同组。 |
| Python 与团结自检 | 检查先诊断、逐步记录、退出后重新打开、揭示、保存以及回放回归。 |

[拆检接口契约](../zhixing-mvp/contract/scenarios_v1.md)

## 实测结果

| 检查 | 实际结果 |
|---|---|
| Python 接口与状态机 | **PASS**。16 项通过，其中包含跳步拒绝、提交前无真值、跨箱编号拒绝、合法重试、记录锁定和四种仿真证据映射。 [测试输出](evidence/phase-d-python.txt) |
| 固定场次 2L 全流程 | **PASS**。实际 CNN 给出内圈 58.01%。自动审查提交已知的外圈判断，服务揭示外圈，团结只将外圈标红，并保存复核后结论。关闭再打开仍可继续之前的检查。 [团结记录](evidence/phase-d-unity-review.txt) · [拆检状态日志](evidence/phase-d-events.txt) |
| 正常样本、零件映射和离线工位 | **PASS**。1L 完成复核后无损伤标色。用导入模型验证了三类证据与各自分件的对应关系。离线回放逐箱复测通过，Console 错误为 0。 [离线回归](evidence/phase-d-unity-replay.txt) |
| 真人判断准确率及 Windows 独立构建 | **NOT RUN**。本轮通过自动脚本核对已知答案。提交前可查看轴承结构，案例对应的模拟损伤在提交后才显示。 |

实测使用仓库 .venv 和团结 2022.3.61t15。团结在临时工程副本中使用版本库的包清单验证，当前工作树的包清单改动保留。

~~~text
python -B -X utf8 -m unittest discover -s tests -v
python -B -X utf8 -u scenario_server.py
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionStationCheck.RunReview -logFile LOG
Tuanjie.exe -batchmode -nographics -projectPath PROJECT -executeMethod InspectionStationCheck.Run -logFile LOG
~~~

阶段 E 的处置决策、工单、评分和复盘在本轮审查通过后开始。
