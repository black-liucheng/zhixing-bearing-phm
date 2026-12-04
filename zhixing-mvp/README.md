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
# 一次性：训练模型（产物 model/best.pt 不进 git）
python -m venv .venv
.venv\Scripts\pip install -r requirements.txt
.venv\Scripts\python model\train.py --data D:\data\CWRU --out model\best.pt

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

`export_cases.py` 一次写三份、字段完全一致，避免三处各写各的：

- `data/results/<case>.json` —— 契约里的单例结果，`server.py` 读它
- `unity方案/cases.json` —— 方案目录留档
- `unity-client/Assets/StreamingAssets/cases.json` —— Unity 实际读的那份

案例与 CWRU 记录的对应写在 `data/cases/<case>/meta.json` 的 `record` 字段里（如 `inner_01` → `106.mat`）。窗口会固化到 `wave.csv`，之后重跑不再需要数据集。

## 现在能看什么

- 四个案例：`normal_01`、`inner_01`、`outer_01`、`ball_01`
- 点“运行诊断”，1.2 秒后出结果（这是模拟延迟，真实推理在 `model/infer.py`）
- 点左图上的轴箱，能看到当前案例定位在哪个轴箱
- 三张图现在是**占位图**，等 F3 用真实数据替换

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
