# 阶段 D · 分件拆检与图谱

2026-12-12。拆检台左侧集中显示三维近景和图谱，右侧显示零件、检查进度和人工判断。近景复用当前转向架 FBX 内的外圈、内圈、滚动体和保持架。

## 试玩

1. 如果旧的场次服务还在运行，先关闭它的命令窗口，再双击 [run_scenarios.bat](../zhixing-mvp/run_scenarios.bat)。看到 `model_ready=True` 后保留新窗口。
2. 在团结打开 [InspectionWorkshop.unity](../unity-client/Assets/_Project/Scenes/InspectionWorkshop.unity)，点击顶部 ▶。选择「服务端场次」和「四类均衡」，输入种子 `20261211` 后创建场次。走到轴箱旁按 **E**。
3. 依次点「运行 CNN 诊断」「进入人工拆检」「打开外罩」。先在装配剖面观察零件相对位置，点「完成剖面观察」「展开轴承，逐件检查」。点击右侧零件名称，再点「聚焦选中件」放到近景。
4. 在三维视图左键拖动零件，右键拖动旋转，滚轮缩放。聚焦滚动体时可用「上一颗」「下一颗」比较独立参考滚子与其余滚子。「返回全部分件」退出近景，「复位视图」恢复零件姿态和距离。点顶部「时频图」或「包络谱」切换图谱。
5. 查看全部零件后，点「记录检查完成」，选一个人工判断再提交。随后可查看场次答案并保存复核后结论。

[时频图](evidence/phase-d2-spectrogram.png) · [包络谱](evidence/phase-d2-envelope.png) · [复核结果](evidence/phase-d2-review.png)

## 装配剖面

打开外罩后默认显示沿车轴的纵切。切换到横切可看滚子沿圆周的排列，两种视图支持拖拽旋转和滚轮缩放。剖面由现用 FBX 的网格计算，剖切面加斜线，保留的半边外壳用半透明显示，各组件保持原装配位置。

四类均衡种子 `20261211` 的 2L，参考滚子的网格在装配位置偏斜 14°，便于教学对照。点「显示轴线对照」后，黄虚线对应正常姿态，青实线对应当前姿态。观察完剖面后才可展开轴承。偏斜角是仿真设定值。

[纵切实测](evidence/phase-d4-longitudinal.png) · [滚子轴线对照](evidence/phase-d4-axis.png) · [横切实测](evidence/phase-d4-transverse.png) · [团结日志](evidence/phase-d4-unity.txt) · [18 项接口测试](evidence/phase-d4-python.txt)

## 三类损伤对照

| 轴箱 | 近景中看哪里 | 参照 |
|---|---|---|
| [1R 内圈](evidence/phase-d3-inner.png) | 看内孔和端肩交界。细而不规则的裂线沿内孔延伸并穿过端肩。 | [Timken 第 16 页](https://engineering.timken.com/wp-content/uploads/2023/08/Timken-Bearing-Damage-Analysis-Reference-Guide.pdf#page=16) |
| [2L 滚动体](evidence/phase-d3-roller.png) | 看第一颗滚子的端面。边缘接触区可见断续的弧形擦伤；切到下一颗对照正常加工纹。 | [Timken 第 10 页](https://engineering.timken.com/wp-content/uploads/2023/08/Timken-Bearing-Damage-Analysis-Reference-Guide.pdf#page=10) |
| [2R 外圈](evidence/phase-d3-outer.png) | 看朝向滚子的内侧滚道。金属局部剥落形成带细碎边缘的粗糙区域。 | [Timken 第 9 页](https://engineering.timken.com/wp-content/uploads/2023/08/Timken-Bearing-Damage-Analysis-Reference-Guide.pdf#page=9) · [第 13 页](https://engineering.timken.com/wp-content/uploads/2023/08/Timken-Bearing-Damage-Analysis-Reference-Guide.pdf#page=13) |

1L 为正常对照。「固定演示」保留原先的 2L 外圈案例，比较三类外观请用上述种子和「四类均衡」。三张截图都在提交判断前拍摄。团结从默认近景对比有损伤和干净表面时，三类损伤均有可分辨的画面变化，逐颗切换通过，Console 错误为 0。仿真按图鉴匹配损伤位置和形状，纹理尺度按教学视图调整。 [实测日志](evidence/phase-d3-unity.txt)

## 外观与图谱如何生成

- 三维近景在现用 FBX 的副本上表现钢材加工纹、剥落凹痕、裂线、端面擦伤和单颗滚子偏斜。提交人工判断后可查看场次答案。 [Timken 轴承损伤图鉴](https://engineering.timken.com/wp-content/uploads/2023/08/Timken-Bearing-Damage-Analysis-Reference-Guide.pdf)
- 两张图按需从当前轴箱最新的 1,024 点诊断输入计算，包含短时傅里叶时频图和希尔伯特包络谱。四个零件共用这一处振动测点。切换零件时，包络谱更新 CWRU 驱动端试验轴承对应的特征频率及倍频。频率参考属于数据源的试验轴承，三维模型用于铁路轴承分件教学。 [CWRU 轴承参数](https://engineering.case.edu/bearingdatacenter/bearing-information) · [CWRU 数据说明](https://engineering.case.edu/bearingdatacenter/welcome)

## 审查记录

| 检查 | 结果 |
|---|---|
| Python | 17 项通过。覆盖了当前波形、未检查零件的图谱访问限制、分件频率与提交前的数据返回。 [日志](evidence/phase-d2-python.txt) |
| 团结实时拆检 | 1L 和 2L 走完复核流程。程序验证了零件拖动、旋转、缩放与复位，三种异常对应模型上的不同部件与材质。2L 的包络谱显示外圈参考频率约 104.6 Hz。Console 错误为 0。 [日志](evidence/phase-d2-unity.txt) |
| 离线回放 | 四个轴箱的回放绑定和结果全通过。Console 错误为 0。 [日志](evidence/phase-d2-offline.txt) |

团结自动验证使用 2022.3.61t15 的临时工程副本和独立服务端口。试玩仍用仓库脚本的默认端口。真实玩家鼠标手感和 Windows 独立版待验收。
