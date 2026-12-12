# 阶段 D · 分件拆检与图谱

2026-12-12。拆检台左侧集中显示三维近景和图谱，右侧显示零件、检查进度和人工判断。近景复用当前转向架 FBX 内的外圈、内圈、滚动体和保持架。

## 试玩

1. 如果旧的场次服务还在运行，先关闭它的命令窗口，再双击 [run_scenarios.bat](../zhixing-mvp/run_scenarios.bat)。看到 `model_ready=True` 后保留新窗口。
2. 在团结打开 [InspectionWorkshop.unity](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity)，点击顶部 ▶。选择「服务端场次」和「固定演示」，创建场次后走到 2L，按 **E**。
3. 依次点「运行 CNN 诊断」「进入人工拆检」「打开外罩」「暴露并展开轴承」。点击右侧零件名称检查并选中零件，再点「聚焦选中件」放到近景。
4. 在三维视图左键拖动零件，右键拖动旋转，滚轮缩放。「返回全部分件」退出近景，「复位视图」恢复零件姿态和距离。点顶部「时频图」或「包络谱」切换图谱。
5. 查看全部零件后，点「记录检查完成」，选一个人工判断再提交。随后可查看场次答案并保存复核后结论。

[分件总览](evidence/phase-d2-inspection.png) · [外圈近景](evidence/phase-d2-focus.png) · [时频图](evidence/phase-d2-spectrogram.png) · [包络谱](evidence/phase-d2-envelope.png) · [复核结果](evidence/phase-d2-review.png)

## 外观与图谱如何生成

- 选中已经检查的零件时，仿真材质分别表现外圈局部粗糙剥落、内圈细分叉裂线、滚动体划痕和局部轻微偏斜。正常件表面保持干净。缺陷形态取自资料中的示例，材质位置和约 9° 的滚子偏斜用于教学演示。提交人工判断后，可见对应外观的确认色与场次答案。 [Timken 轴承损伤图鉴](https://engineering.timken.com/wp-content/uploads/2023/08/Timken-Bearing-Damage-Analysis-Reference-Guide.pdf)
- 两张图按需从当前轴箱最新的 1,024 点诊断输入计算，包含短时傅里叶时频图和希尔伯特包络谱。四个零件共用这一处振动测点。切换零件时，包络谱更新 CWRU 驱动端试验轴承对应的特征频率及倍频。频率参考属于数据源的试验轴承，三维模型用于铁路轴承分件教学。 [CWRU 轴承参数](https://engineering.case.edu/bearingdatacenter/bearing-information) · [CWRU 数据说明](https://engineering.case.edu/bearingdatacenter/welcome)

## 审查记录

| 检查 | 结果 |
|---|---|
| Python | 17 项通过。覆盖了当前波形、未检查零件的图谱访问限制、分件频率与提交前的数据返回。 [日志](evidence/phase-d2-python.txt) |
| 团结实时拆检 | 1L 和 2L 走完复核流程。程序验证了零件拖动、旋转、缩放与复位，三种异常对应模型上的不同部件与材质。2L 的包络谱显示外圈参考频率约 104.6 Hz。Console 错误为 0。 [日志](evidence/phase-d2-unity.txt) |
| 离线回放 | 四个轴箱的回放绑定和结果全通过。Console 错误为 0。 [日志](evidence/phase-d2-offline.txt) |

团结自动验证使用 2022.3.61t15 的临时工程副本和独立服务端口。试玩仍用仓库脚本的默认端口。真实玩家鼠标手感和 Windows 独立版待验收。
