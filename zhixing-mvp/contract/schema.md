# 接口契约 v1.1

单例调试接口读取 `data/results/*.json`。网页巡检和 Unity 读取同一次导出的场次包。字段改动同步更新 `schema_v1.json` 和两端读取代码。

| 字段 | 类型 | 示例 | 谁产生 | 说明 |
| --- | --- | --- | --- | --- |
| case_id | 字符串 | outer_01 | 吴宣 | 案例唯一名 |
| position | 字符串 | 2R | 吴宣 | 1L / 1R / 2L / 2R |
| label_true | 字符串 | outer | 吴宣 | normal / inner / outer / ball |
| label_pred | 字符串 | outer | 刘晨 | 同上 |
| confidence | 数字 | 0.94 | 刘晨 | 0 到 1 |
| probs | 对象 | {normal:0.01,...} | 刘晨 | 四类概率，和为 1 |
| features | 对象 | {rms, kurtosis, bpfo_amp} | 刘晨 | 解释用 |
| provenance | 对象 | {dataset, record, synthetic, description} | 刘晨 | 数据集、原始文件号、加噪标记、来源说明 |
| level | 字符串 | warning | 涂李康 | normal / attention / warning / severe |
| reason | 字符串 | 置信度 0.94 不低于 0.6 | 涂李康 | 一句话依据 |
| workorder | 对象 | {id, position, action, deadline, status} | 涂李康 | 工单 |

## 两个约定

1. `level` 与 `workorder` 不写进 `data/results/*.json` 源文件，由 `rules/` 在读取时算出来。这样规则改了不用重跑模型。
2. 图片路径统一 `/img/<case_id>_<wave|cwt|envelope>.png`，由 `server.py` 自动拼，前端不要写死。

## 出库前巡检场次

`data/scenario.json` 是主线绑定的来源。每个轴箱绑定一个已有案例，案例的 `position` 必须与绑定一致。

| 轴箱 | 案例 |
| --- | --- |
| 1L | `normal_01` |
| 1R | `warning_01` |
| 2L | `uncertain_01` |
| 2R | `outer_01` |

- `python export_cases.py` 校验四个位置、案例和每例三张 PNG，再发布同内容的 `data/demo_cases.json`、`unity方案/cases.json`、Unity `StreamingAssets/cases.json`。包里保留 6 个案例，其中 4 个由 `scenario.bindings` 选入主线。
- 网页从 `GET /api/cases` 获得场次。读取同批次的分级与工单时，使用 `/api/case/<id>?demo=1` 或 `/api/diagnose/<id>?demo=1`。演示包中的工单日期以导出日为准。未加查询参数的单例接口可用来检查最新推理和规则。
- `python export_cases.py --cases normal_01` 仅更新单例调试结果。确认单例后再做完整导出，网页巡检及 Unity 才会使用更新后的结果。

## 巡检和结算的数据

- 巡检显示模型预测、两位小数的置信度、图表和数据来源类型。出图标题使用图表名称，病例编号和真值留在数据层。 `synthetic: true` 表示基于 CWRU 窗口构造的加噪演示样本。
- 网页 `?demo=1` 响应仅保留 `provenance.dataset` 与 `provenance.synthetic`。结算页用 `GET /api/review/<id>` 获取 `label_true` 和完整 `provenance`。
- Unity 巡检界面使用 `CaseData.ConfidenceText` 和 `CaseData.SourceCN`。离线结算从同一对象读取 `TrueCN` 及 `provenance.description`，由场景流程在提交后显示。
