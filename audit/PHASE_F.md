# 阶段 F · Windows 体验版与现场验收

2026-12-12。交付可直接启动的 64 位游戏、随包 Python 环境、本机 CNN、六个案例、演示视频与检查记录。当前工位沿用 InspectionBogie.fbx，按场次分配 1L、1R、2L、2R。

## 先试玩

本机已解压的入口是 [启动检修.bat](../Builds/检修体验版/ZhixingInspection/启动检修.bat)。可复制的 [Windows 压缩包](../Builds/ZhixingInspection-Win64.zip) 共 220,127,225 字节，解压后约 694 MB。请整体解压到可写的短目录，再双击启动脚本。加载时保留窗口，首次可能需要一分多钟。游戏退出后本机服务自动关闭。构建产物保留在本机 Builds 目录，按仓库规则不提交大型二进制。

[入口截图](evidence/phase-f-menu.png) · [装配剖面](evidence/phase-f-section.png) · [结算界面](evidence/phase-f-summary.png) · [35 秒教学演示](../Builds/轴箱检修演示.mp4)

### 演示顺序

1. 选「四类均衡」，保留种子 `20261211`。用 WASD 靠近 2L，鼠标对准外壳按 E。运行 CNN 后进拆检台，查看纵切、轴线对照和横切。
2. 展开轴承，检查四件，聚焦滚动体，切换时频图、包络谱。提交首判，再保存复核后结论。
3. 选择处置动作和依据，确认处置并开教学工单。行走时按 Tab 查看四箱进度，全部开单后核对复盘。Esc 暂停，可返回主菜单。
4. 如要演示 AI 误判和人工纠正，改用「固定演示」2L。两种分配的 2L 案例不同。演示视频使用团结游戏视图的实际画面，由脚本操作并调整播放节奏，无真人操作计时含义。

### 现场恢复

直接运行 Player 下的 exe 不会启动本机 CNN。请用「启动检修.bat」。若提示连接失败，关闭本次游戏后重新运行启动脚本。若文件缺失或校验失败，完整解压原始包到新目录。故障时先备份 Logs 下的日志和 Service/data/results/inspection_orders 下的工单。重启会丢失当前内存场次。若现场无法加载模型，可明确切换「仅回放.bat」，只播放已发布的固定诊断；也可播放本地视频。详见[操作与恢复说明](../zhixing-mvp/tools/inspection-guide.txt)。

## 验收

| 状态 | 项目和证据 |
|---|---|
| PASS | [工程构建](evidence/phase-f-build.txt)。Windows 64 位，唯一启用场景 InspectionWorkshop，0 个错误、0 个警告。核对剖面和损伤着色器、当前 FBX 及 StreamingAssets/cases.json。 |
| PASS | [实际启动](evidence/phase-f-launch.txt)。将成品 ZIP 解压到中文目录，使用随包 Python 自检后从启动脚本打开 BearingPHM。窗口响应正常，本机健康检查中模型和案例均已就绪。 |
| PASS | [包与诊断核对](evidence/phase-f-verification.json)。ZIP 内 6,738 个文件通过 CRC 检查。核对启动脚本、权重、exe、服务入口和回放数据与解压目录一致。压缩包不含历史日志或验收工单。 |
| PASS | [26 项 Python 测试](evidence/phase-f-python.txt)。覆盖原有接口、复核、判断和评分，新增随包数据缺失、变更及路径边界检查。 |
| PASS | [独立版十局](evidence/phase-f-live.txt)和[团结渲染十局](evidence/phase-f-render-live.txt)分别通过，无崩溃。实测范围与指标见[系统性能](PHASE_F_PERFORMANCE.md)。 |
| FAIL 后重测 PASS | [第一轮错误分支](evidence/phase-f-errors-first.txt)无服务时仅提示 HTTP 502。补充重启说明，调整入口文字高度。[最终结果](evidence/phase-f-errors.txt)覆盖无服务四箱回放、服务未启动、非法 JSON、超时、模型未加载。未出现冒充实时结果的自动回退。 |
| PASS | [演示录制记录](evidence/phase-f-render-demo.txt)。采集 281 张游戏画面，加[字幕](evidence/phase-f-demo.ass)后编码 H.264，完整解码 843 帧，时长 35.13 秒。 |
| FAIL / NOT RUN | [旧评分命令](evidence/phase-f-legacy.txt)仍因仓库无 rules/test_score.py 而退出 2，未执行旧用例。未补造旧代码。 |
| NOT RUN | 物理断网冷启动、异机兼容、独立版前台帧率和真人对照未验证。已通过外网代理不可用条件下的本机启动与连续工作流测试，保留本机回环。 |

另见[算法核对](PHASE_F_MODEL.md)和[人机协同流程对照](PHASE_F_REVIEW.md)。三份报告的统计对象不同。

## 变更与复现

- 团结侧新增 InspectionWindowsBuild 和 InspectionAcceptance 及元文件，调整 InspectionStation、InspectionReview、ScenarioClient。主入口和本机连接错误信息已更新。脚本验收需要显式启动参数，正常玩家不会进入验收流程。
- Python 侧新增 package_inspection、launch_inspection、check_inspection_player、运行依赖清单、操作说明和完整性测试。打包从已安装的 Windows x64 CPython 3.14.3 和[锁定依赖](../zhixing-mvp/tools/inspection-runtime.txt)复制运行文件，客户端只接受本机端口。运行不需要安装团结、Python 或联网下载。
- 更新 [unity-client/README.md](../unity-client/README.md)。使用当前 Assets 和 ProjectSettings 的独立副本构建，包清单取自版本库，不覆盖工作区的编辑器插件配置。未改模型、训练权重、案例标注和既有 Web 开发文件。

下列为执行入口。PROJECT 表示临时团结工程，LOG 表示对应的构建或渲染日志。服务端开发入口默认 8001，编辑器验收副本使用 8162，正式启动脚本使用动态本机端口。保存的团结日志仅摘录构建和验收标记。

~~~text
cd zhixing-mvp
../.venv/Scripts/python.exe -B -X utf8 rules/test_score.py
../.venv/Scripts/python.exe -B -X utf8 -m unittest discover -s tests -v
python -B -X utf8 -u scenario_server.py --port 8162
Tuanjie.exe -batchmode -quit -projectPath PROJECT -buildTarget Win64 -executeMethod InspectionWindowsBuild.Run -logFile LOG
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionWindowsBuild.Rehearse -inspection-port 8162 -inspection-check live -logFile LOG
Tuanjie.exe -projectPath PROJECT -executeMethod InspectionWindowsBuild.Rehearse -inspection-port 8162 -inspection-check demo -logFile LOG
~~~

从仓库根目录准备运行环境和播放器。归档步骤在实测中单独调用同一脚本的 archive 函数，以下用等效的 --zip 参数。新归档需使用未占用的文件名。

~~~text
.venv/Scripts/python.exe -B -X utf8 zhixing-mvp/tools/package_inspection.py Builds/ZhixingInspection --runtime-only
.venv/Scripts/python.exe -B -X utf8 zhixing-mvp/tools/package_inspection.py Builds/ZhixingInspection --player PROJECT/Builds/InspectionWin64 --zip Builds/ZhixingInspection-Win64.zip
Builds/ZhixingInspection/Runtime/python.exe -I -B -X utf8 Builds/ZhixingInspection/Service/launch_inspection.py --check
Builds/ZhixingInspection/Runtime/python.exe -I -B -X utf8 Builds/ZhixingInspection/Service/launch_inspection.py --acceptance
.venv/Scripts/python.exe -B -X utf8 zhixing-mvp/tools/check_inspection_player.py Builds/ZhixingInspection
~~~

阶段 F 到此交审。下一项现场建议是在目标电脑实际断网后重新启动，按演示顺序走一轮并记录人工操作感受。
