# 智行轨检队 · MVP 项目骨架

轴箱轴承状态监测与检修决策演示系统。三个人、三台电脑、25 天。

## 三步跑起来

```bash
# 1. 装 Python 3.10+（勾选 Add to PATH）
# 2. 进目录，启动
python server.py
# 3. 浏览器打开 http://127.0.0.1:8000
```

Windows 上也可以直接双击 `run.bat`。

**不需要装 Flask、不需要 GPU。** 演示走的是预生成的 JSON，只有训练模型时才需要 PyTorch。

## 数据从哪来（不再是手写的）

`data/results/*.json` 和两份 `cases.json` 由 `export_cases.py` 从 CWRU 真实振动导出，链路是：原始 `.mat` → 1024 点窗口 → 1D-CNN 推理 → 四级规则 → 工单。

```bash
# 可选：另训一套候选模型，仓库的 model/best.pt 可直接用于演示导出
python -m venv .venv
.venv\Scripts\pip install -r requirements.txt
.venv\Scripts\python model\train.py --data D:\data\CWRU --out model\candidate.pt

# 每次演示前：重新导出，日期与结果自动更新
.venv\Scripts\python export_cases.py

# 单案例推理（调试用，会写回 data/results/<case>.json）
.venv\Scripts\python model\infer.py --case normal_01
```

## 指标与图表（F3 交付物）

```bash
# 在测试集上评估 best.pt，生成指标表（换机复现指标就靠它）
.venv\Scripts\python model\eval.py
#   -> model/metrics.json          机器可读
#   -> model/指标表.md             人可读，可直接贴进报告
#   -> model/confusion_matrix.png  混淆矩阵

# 用真实振动数据重出三张图，并同步到 Unity 的 StreamingAssets
.venv\Scripts\python model\plots.py

# 单案例一键跑通：推理 + 出图（现场救场用）
.venv\Scripts\python run_case.py --case normal_01
```

指标口径固定写在 `model/eval.py` 里，**不要手工改数字**：

- 划分：按记录文件留出，每类取编号最大的记录（3 hp）作测试集，训练/测试无重叠窗口；
- 指标：Accuracy、各类 Precision/Recall/F1、宏平均 F1、混淆矩阵；
- 误报率 FAR = 真实正常被判成故障；漏报率 Miss = 真实故障被判成正常；
- 效率：参数量、模型文件大小、单窗口 CPU 推理时延（均值/中位数/P95）。

> CWRU 是公开基准集，3 hp 测试集上接近饱和（本机复现为 100%），
> 对外只能表述为「公开集原型实测」，不能当作现场早期识别率。

## 实验与验证（基线、跨划分、稳定性、趋势）

```bash
# 传统机器学习基线（手工特征 + SVM），结果自动并入指标表第 7 节
.venv\Scripts\python model\baseline_svm.py

# 换一种划分（留 0 hp）重训并对比，检查指标是否依赖切分（指标表第 8 节）
.venv\Scripts\python model\cross_split.py

# 固定留 3 hp，成对比较干净训练与训练集加噪，写出 metrics_noise_aug.json 和独立实验权重
.venv\Scripts\python model\noise_experiment.py --data D:\data\CWRU

# CP2 稳定性：连续跑 10 次不崩，输出 model/stability_report.json
.venv\Scripts\python tools\stability_test.py --runs 10

# 健康趋势原型：模拟退化序列，输出 data/trend.json 与趋势图
.venv\Scripts\python model\health_trend.py
```

**抗噪对比（同一批噪声）**：1D-CNN 在 10 dB 时 86%，SVM 只有 24%；
干净数据上两者都 100%。所以对外不能只说"准确率 100%"，要说清"干净集饱和、
抗噪上 CNN 有优势、但 5 dB 以下都会失效"。

**案例集共 6 个**：`normal_01`、`inner_01`、`outer_01`、`ball_01` 来自 CWRU 真实记录；
`uncertain_01`、`warning_01` 是在真实记录上叠加噪声构造的**合成案例**，
用来演示 attention / warning 两级。`meta.json` 里 `synthetic: true` 的不要计入数据集统计。

## 开发记录

每个板块的「做了什么 / 怎么做的 / 优点 / 缺点 / 怎么验证」记在
[`docs/模型开发记录.md`](docs/模型开发记录.md)，改口径前先看那份。

`export_cases.py` 保留单例调试结果，并从同一份数据发布三处场次包：

- `data/results/<case>.json` —— 契约里的单例结果，`server.py` 读它
- `data/demo_cases.json` —— 网页巡检读取的场次包
- `unity方案/cases.json` —— 方案目录留档
- `unity-client/Assets/StreamingAssets/cases.json` —— Unity 实际读的那份

案例与 CWRU 记录的对应写在 `data/cases/<case>/meta.json` 的 `record` 字段里（如 `inner_01` → `106.mat`）。窗口会固化到 `wave.csv`，之后重跑不再需要数据集。

## 现在能看什么

- 点左图的轴箱，按出库场次查看四个预警等级。顶部同时保留两个备用案例。
- 点“运行诊断”，约 1.2 秒后展示已发布的预测、预警与工单建议。
- 每例展示时域波形、CWT 时频图和包络谱。两例加噪样本在诊断面板标明来源。
- 发布前先用 `python model/plots.py --no-sync` 出图，再用 `python export_cases.py` 校验并同步。只运行单例脚本时，巡检仍使用上一版发布包。交接字段见 [接口契约](contract/schema.md)。

## 目录与归属

| 路径 | 谁负责 | 说明 |
| --- | --- | --- |
| `server.py` | 刘晨 | 本地服务，三个接口 |
| `model/` | 刘晨 | 训练与推理，产出 `data/results/*.json` |
| `data/results/` | 刘晨 | 唯一的交接面，前端只读它 |
| `data/cases/` | 吴宣 | 案例元数据 |
| `web/` | 吴宣 | 页面、样式、脚本、图片 |
| `rules/` | 涂李康 | 四级预警与工单生成 |
| `contract/` | 刘晨 | 字段契约，改之前先在群里说 |
| `docs/` | 涂李康 | 决策记录、协作手册 |

## 提交规矩（三条）

1. 只改自己名下的文件；改 `server.py`、`web/index.html` 这种共享文件前，先在群里说一句。
2. `push` 之前本地跑一遍：`python server.py`，打开页面点两个案例，不报错再推。
3. commit 信息写清楚干了什么：`web: 轴箱点击高亮`、`model: 加混淆矩阵`。

## 每天

- 早上/开工：`git pull`
- 晚上 22:30：群里三行——今天完成什么、没完成什么、明天第一件事
- 每周日 20:00：周会，之后打 tag

详细流程见 `docs/协作手册.md`。
