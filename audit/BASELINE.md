# 沉浸式轴箱检修 · Phase 0 基线

2026-12-11，Windows，本地工作树 `main@7cc9559`。这份记录回答进入第一人称开发前的三个问题：模型能否读取真实波形、现有按钮实际执行了什么、哪些回归可以在当前分支重跑。

## 核查结论

| 检查 | 结果 | 本次观测 |
|---|---|---|
| 六组案例文件 | PASS | 每个目录均有可解析的 meta.json 和单列 wave.csv。六条波形各 1024 点，浮点值有限。元数据均标 12 kHz，ID 与目录一致，标签均在模型四类内。 |
| CPU 模型推理 | PASS | 从案例目录读波形并加载 best.pt。正常例输出 normal 0.999419，加噪外圈例输出 inner 0.580113。两次概率顺序与训练标签表一致，和与 1 的差小于 0.00001，置信度等于最大概率。 |
| Web 发布案例回放 | PASS | 本地 GET 与诊断 POST 返回同一份 JSON。POST 用时 1.203 秒。直接 GET review 可见真值，无需完成拆检。首次连接尝试遇到 WinError 10013，改用直接本地连接后完成验证。 |
| 指定旧评分命令 | FAIL | Python 退出码 2，无法打开 rules/test_score.py。测试用例执行数为零，旧评分行为为 NOT RUN。rules/score.py 同样缺失。 |
| 团结模型自检 | PASS | 在本机匹配版本的编辑器中运行现有 RunBatch，78 项通过，退出码 0。覆盖程序建模、颜色、故障高亮和案例绑定。 |
| Main 场景 | FAIL（冒烟超时） | 实际打开 Main 并进入运行初始化，加载六例、绑定四箱、默认选中 1L。90 秒内未输出车轮转动检查和最终通过标志。 |
| 第一人称交互、目标机 FPS、Windows 构建、断网和十局稳定性 | NOT RUN | 属于后续现场验收，本次无构建或性能结论。 |

## 工作树与工具

审计前已有 13 个跟踪文件被修改，另有未跟踪的工单模块、外部趋势数据、文件诊断工具、队伍资料和 Unity 元数据等。评估对象是这些修改在内的实际文件。最近五次提交自新至旧为 7cc9559、da90c44、ff1028c、ec84b44、4ba6db4。目录主要分为 Python/Web 工程 zhixing-mvp、可编辑场景 unity-client、设计交接目录 unity方案，以及 docs 与队伍资料。详见[起始 Git 状态](evidence/git-status.txt)、[原有改动统计](evidence/preexisting-diff.txt)、[提交记录](evidence/commits.txt)和[浅层文件清单](evidence/files-depth3.txt)。

系统和仓库 .venv 均为 Python 3.14.3。实际推理使用仓库 .venv；numpy 2.5.5、torch 2.15.0、scipy 1.18.1、scikit-learn 1.9.1。requirements.txt 仅列包名，离线部署需要固定实测环境。团结引擎 1.6.14，项目与本机编辑器均为 2022.3.61t15，revision 08f812df7f0b。[依赖查询](evidence/packages.txt)

另一个本地分支 codex/inspection-data-integration 已含 InspectionDashboard.cs、InspectionSession.cs 和 StreamingAssets/score.json。这些文件未出现在本次 main 的 Unity 工程。对全部本地 Git 引用查询上述两个 Python 评分脚本的提交历史无命中。进入评分开发前应核实旧评分实现来源，并对照其他分支已有的结算界面和流程，避免重复开发。

## 波形、权重及其边界

| 案例 | 标签 | meta 位置 | 记录号 | 数据来源 |
|---|---|---|---|---|
| normal_01 | normal | 1L | 97 | CWRU |
| inner_01 | inner | 2L | 106 | CWRU |
| outer_01 | outer | 2R | 132 | CWRU |
| ball_01 | ball | 1R | 121 | CWRU |
| warning_01 | outer | 1R | 132 | CWRU 派生，8 dB 加噪，seed 0 |
| uncertain_01 | outer | 2L | 132 | CWRU 派生，4 dB 加噪，seed 10 |

train.py 取驱动端通道转 float32，按 1024 点窗、512 点步长切分。infer.py 的 load_wave → predict 使用最后 1024 点，短输入左补零，每次创建 BearingCNN、加载 CPU 权重，执行 eval、无梯度前向和 softmax。两处应用相同的四类顺序 normal、inner、outer、ball；无显式幅值标准化或重采样。12 kHz 是案例元数据声明，训练读取器本身不验证原始采集频率。保持架仅有几何展示，当前权重没有对应输出。

best.pt 为 69,959 字节，SHA-256 为 `6ea2735fd61c020ea5733911cf0e2219dbe86a1a7aab2eb9299d9ca0ee31648d`。工作树与 HEAD 的权重 Git blob 相同，最近触及该路径的提交为 ff1028c。train.py 保存 state_dict，未见与权重捆绑的标签清单、训练运行 ID 或预处理版本。训练来源的独立复现、完整模型评估均为 NOT RUN。输入哈希、原始元数据及两次真实概率见[推理记录](evidence/inference.txt)。

## 当前诊断调用路径

| 入口 | 实际代码路径与输出 |
|---|---|
| 网页“运行诊断” | web/index.html 的 run → web/app.js 的 diagnose → POST /api/diagnose/&lt;id&gt; → server.py 的 sleep(1.2) → _case。demo=1 读取 data/demo_cases.json 并去掉真值和详细来源，普通模式从 data/results 读取单例、计算旧预警与工单。 |
| Web 启动刷新与文件诊断 | server.py --refresh 调 export_cases.py --web-only，批量发布前加载模型。未跟踪的 diagnose_file.py 也调用真实 predict。这两条路径与网页按钮分开。本次未运行刷新，以保留已有发布文件。 |
| Unity 选箱与诊断 | GameRoot 上的 CaseLoader 读取 StreamingAssets/cases.json，按 scenario.bindings 校验四个位置。BogieController.Start 先按预生成 level 和 label_pred 着色、高亮。RunDiagnosis → DoDiagnosis → WaitForSeconds(1.2) → DiagnosisCompleted 返回已加载案例。当前 Main 场景与项目脚本中未找到触发 RunDiagnosis 的 UI 按钮绑定。 |
| Python 单例 | model/infer.py 的 CLI 最后会写 data/results。本次直接调用原模块的 load_wave 和 predict，保留已发布文件。 |

HTTP 实测覆盖案例、诊断和 review 的返回值。[本地响应记录](evidence/replay-local.txt) · [首次连接报错](evidence/replay-http.txt)

## 数据副本、评分与趋势

- **STATIC CHECK** · contract/schema_v1.json 声明契约 1.1。data/scenario.json 仅有 id、name、bindings，无版本字段。当前固定场次 1L/1R/2L/2R 分别绑定 normal_01、warning_01、uncertain_01、outer_01。
- data/demo_cases.json、unity方案/cases.json、Unity StreamingAssets/cases.json 以及 outputs 内的网页离线包副本四份 SHA-256 相同。内容均有 generated_at、note、scenario 和六条 cases，单例包含 label_true、预测概率、来源、预警、工单和图像路径。发布日是 2026-12-05，包内已有当日到期的工单。发布日不能代替版本。
- 建议以服务端 data/cases 的波形与 meta 为案例事实源，以 data/scenario.json 为固定场次配置。导出器生成回放包，新模式从服务端会话取得公开字段；初诊前须隐藏真值、可推断标签的案例 ID、图名及原有高亮。轮次、模型、预处理和规则均需记录版本。
- 当前 main 的 score.json 仅在 unity方案 下，版本 1.0。诊断、预警、工单、时间权重为 40/30/20/10；文件存在不足以证明 Python 评分流程可执行。warning_rules.py 按预测与置信度套用原型阈值，尚不能支持工程严重度判定。已有 SQLite 工单流转代码在新流程设计前应评估复用。
- health_trend.py 的 build_series 默认将正常与外圈窗口混合为 40 点，产物标 synthetic。当前工作树另有读取 XJTU 台架序列的路径，server.py 默认读取 trend_xjtu.json，文件声明 external、仅描述观测趋势。两类曲线均不能直接推出城轨现场剩余寿命。

字段、哈希及场景脚本引用的逐项输出见[清单](evidence/inventory.txt)。

## Main 场景与编辑器验证

**STATIC CHECK** · EditorBuildSettings 只启用 Assets/_Project/Scenes/Main.unity。序列化场景有 721 个 GameObject，根节点 Main Camera 与 GameRoot，1 台摄像机、4 个 BoxCollider、0 个 CharacterController、0 个 PrefabInstance。场景内直接保存转向架、内外圈、滚动体、保持架及故障标记等对象和材质。GameRoot 引用 CaseLoader、BogieController 各 1 个，四个位置分别有 AxleBoxPart、AxleBoxController。activeInputHandler=0，沿用旧 Input Manager。现有鼠标交互脚本挂在轴箱，建模代码将碰撞体加在 housing 子物体。第一人称射线应从命中物向上查找轴箱，并验证四个位置。

编辑器运行对象为当前 Assets、Packages、ProjectSettings 的临时副本。RunBatch 在内存中建模并验证发布数据；Main 场景通过另一入口 RunPlaySmokeBatch 打开。日志已记录 Start 的绑定和选中结果，未检出 C# 编译错误或 NullReferenceException。冒烟入口等待 90 秒超时，已结束该临时编辑器进程。该脚本在进入 Play 前注册静态回调，项目保留默认域重载；回调是否在重载后丢失仍待复核。交互式 Console、车轮转动及帧率未独立验收。[模型自检输出](evidence/unity-model.txt) · [Play Mode 输出](evidence/unity-play.txt)

## 主要执行命令

下列命令在仓库根目录执行。Python 用例在 zhixing-mvp 中执行。编辑器命令中的 PROJECT 和 LOG 分别表示临时副本和对应日志路径。

~~~powershell
git status --short --branch
git branch --show-current
git log -5 --oneline
git ls-files --cached --others --exclude-standard
git ls-files '*score*' '*Score*'
git log --all --format='%h %s' -- '**/score.py' '**/test_score.py'
git ls-tree -r --name-only codex/inspection-data-integration
git rev-parse HEAD:zhixing-mvp/model/best.pt
git hash-object zhixing-mvp/model/best.pt
python --version
.venv/Scripts/python.exe -m pip show numpy torch scipy scikit-learn
Get-Content unity-client/ProjectSettings/ProjectVersion.txt
~~~

~~~powershell
# zhixing-mvp；第二条为本次内存推理检查的最小复现
../.venv/Scripts/python.exe -B rules/test_score.py
../.venv/Scripts/python.exe -B -c "from model.infer import load_wave,predict; print(predict(load_wave('uncertain_01')))"
~~~

~~~text
Tuanjie.exe -batchmode -nographics -quit -projectPath PROJECT -executeMethod BogieModelSelfCheck.RunBatch -logFile LOG
Tuanjie.exe -batchmode -nographics -projectPath PROJECT -executeMethod BogieModelSelfCheck.RunPlaySmokeBatch -logFile LOG
~~~

## 分阶段实施与验收计划

| 阶段 | 建议变更 | 交付及进入下一步的依据 |
|---|---|---|
| A 检修工位 | 保留 Main 基线，复用 BogieBuilder 与 AxleBoxPart。利用旧输入系统增加玩家、四箱射线交互、终端和暂停。 | Play Mode 逐箱核对位置、碰撞及终端切换，保存 Console 和实测 FPS。 |
| B 会话 | 服务端校验注册表，按 seed 和案例库版本分配 balanced/random/fixed_demo，保存私有真值。 | 同 seed 分配一致，位置唯一，缺波形、坏标签和不支持类别拒绝。确认初诊不可取得真值。 |
| C 在线诊断 | 提取常驻模型，保留 CLI，Unity 调用本机 v1 接口，标明模型、预处理与来源。保留旧回放入口。 | 固定输入比对本次概率；检验只加载一次、不可用与超时有明确错误。 |
| D 人工拆检 | 将罩盖、内外圈、滚动体映射至分步检查状态，提交 finding 后才揭示仿真证据。 | 用 uncertain_01 检查低置信度误判的教学路径，独立记录 AI、人工和最终结论。 |
| E 工单与复盘 | 对照其他分支结算逻辑，查明旧测试来源。版本化过程评分、动态时限、工程规则与人工意见。 | 验证工单字段、重复提交、逐箱复盘和新旧评分；单独统计模型表现。 |
| F 构建与现场 | 锁定离线依赖、准备 Windows 构建、启动自检和恢复说明。 | 运行 Python 回归、断网冷启动和至少十局任务，记录错误、响应时间、FPS 和实际构建日志。 |

本阶段变更范围为 audit 下的报告与证据文件。原有运行代码、配置、权重、案例、场景及已有未提交修改均保留。
