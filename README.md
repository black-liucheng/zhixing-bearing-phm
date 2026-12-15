## I 阶段 · 轴箱检修与工具复装

安装 zhixing-mvp/requirements.txt 中的依赖，运行 zhixing-mvp/run_scenarios.bat。用团结引擎打开 unity-client，载入 Assets/_Project/Scenes/InspectionWorkshop.unity，点击播放。

选择「四类均衡」，输入种子 20261211。走近 2L 按 E，运行 CNN 诊断，进入人工拆检。开盖前选「工具与复装练习」可体验取件、检查与复装。直接打开外罩可走普通流程。

仓库默认使用原有转向架和轴箱，运转演示使用简化外壳。CRH380 网格需在本地生成。持有对应授权模型时，可在工程副本中把 tools/optional-crh380 下的脚本复制到 Assets/Editor，将模型放在 Assets/Reference.fbx，使用团结引擎的 -executeMethod 分别执行 ExtractCase.Run 和 ExtractFrame.Run。生成的四个 CRH380 网格保存在 Assets/_Project/Resources。

# 智行轨检队 · 城轨车辆轴箱轴承状态监测与预测性维护

> 2027 年北京交通大学大学生工程实践与创新能力大赛 · 赛项「工程场景数字化」
> 把轴箱轴承的振动信号，走完 **感知 → 诊断 → 孪生 → 预警 → 工单** 一条链，让检修从"定期换件"变成"按状态派工"。

- 决赛：**2026-12-20**，现场答辩 + 软件演示
- 指导老师：宋志坤 副教授
- 队伍：智行轨检队（3 人）

---

## 仓库结构

| 目录 | 内容 | 状态 |
| --- | --- | --- |
| [`zhixing-mvp/`](zhixing-mvp/) | 可运行的网页版演示系统。Python 标准库 + 原生 JS，零第三方依赖 | ✅ 四个案例端到端跑通 |
| [`unity方案/`](unity方案/) | Unity 版实施方案：前置准备、协作规则、数据契约、可编译的 C# 脚本 | 🚧 方案与脚本就绪，Unity 工程待建 |
| [`docs/`](docs/) | 开工手册、备赛总览、MVP 方案、排期与分工跟踪表 | ✅ 交付文档 |
| [`docs/reference/`](docs/reference/) | 前期调研报告、设计方案与可行性分析、轴承数据调研 | 📚 归档 |

两份展示层并行存在是刻意的：`zhixing-mvp` 既是**可演示的成品**，也是 Unity 版的**数据生成器**（`cases.json` 由它导出），同时充当 12/02 打不出 exe 时的降级方案。

---

## 快速开始

```bash
# 1. 装 Python 3.10+（安装时勾选 Add Python to PATH）
# 2. 启动
cd zhixing-mvp
python server.py
# 3. 浏览器打开 http://127.0.0.1:8000
```

Windows 上也可以直接双击 `zhixing-mvp/run.bat`。

**不需要装 Flask、不需要 GPU、不需要联网。** 演示读的是预生成的 JSON；只有重训模型时才需要 PyTorch（`model/train.py`）。

页面上点「运行诊断」，选四个案例之一，能看到：轴承部位定位、三张特征图、四类概率、预警等级、自动生成的检修工单。

---

## 技术路线

```
振动信号 (CWRU 12kHz, 驱动端)
      │  1024 点滑窗 / 步长 512
      ▼
  1D-CNN 四分类 ──► 概率 + 时域/频域特征
      │
      ▼
  规则引擎 ──► 四级预警（正常 / 关注 / 警告 / 严重）
      │
      ▼
  工单生成 ──► 处置建议 + 时限 + 责任岗位
      │
      ▼
  数字化看板（网页 / Unity 场景）
```

规则只在 Python 里实现一份（`zhixing-mvp/rules/`），Unity 端直接消费预计算好的 `unity方案/cases.json`，保证两边判定结果逐条一致。

---

## 数据与口径

- 数据集：**CWRU 轴承数据中心**，12 kHz 驱动端加速度信号，0 / 0.007 / 0.014 / 0.021 英寸四种故障直径。
- 分类：**正常 / 内圈 / 外圈 / 滚动体** 四类。
- **CWRU 没有保持架故障数据**，所以保持架在界面上显示为灰色，标注"需台架数据"，不参与分类，也不计入准确率。
- 仓库内不宣称任何未经本队实测的指标。往届材料里出现过的"识别率 ≥99.9%""效率提升 25 个百分点"等数字，属于调研引用或目标值，不作为本队实验结果。

---

## 分工

| 成员 | 角色 | 负责范围 |
| --- | --- | --- |
| 刘晨 | 队长 / 统筹 | 排期与对外沟通、数据与模型（`model/`、`contract/`）、`cases.json` 导出 |
| 吴宣 | 技术实现 | Unity 场景与交互（唯一场景 owner）、`web/` 前端、打包出 exe |
| 涂李康 | 规则与表达 | 四级预警与工单规则、评分权重（`score.json`）、答辩材料与讲稿 |

**新人上手**（装环境 → clone → 跑起来 → 提交）看 [CONTRIBUTING.md](CONTRIBUTING.md)，照做即可，不需要 git 基础。

协作规则见 [`unity方案/协作规则.md`](unity方案/协作规则.md) 与 [`zhixing-mvp/docs/协作手册.md`](zhixing-mvp/docs/协作手册.md)。

---

## 关键节点

| 日期 | 里程碑 | 判定标准 |
| --- | --- | --- |
| 11/28 | 仓库与前置准备 | 三人环境就绪，能 `git pull` 并跑起网页版 |
| **12/02** | **Unity 门槛** | 能打出 exe：打开 → 点四个轴箱 → 读出 JSON 案例。**不达标当晚切回网页版** |
| 12/12 | 内容冻结 | 功能不再新增，只修 bug、补图片、定稿 PPT |
| 12/20 | 决赛答辩 | 现场演示 3 分钟跑完一局 |

详细排期见 [`docs/备赛排期与分工跟踪表.xlsx`](docs/备赛排期与分工跟踪表.xlsx) 的「Unity排期」工作表。

---

## 许可与数据来源

本项目仅用于参赛与学习交流。CWRU 轴承数据版权归 Case Western Reserve University 所有，引用请注明出处：

> Case Western Reserve University Bearing Data Center, https://engineering.case.edu/bearingdatacenter
