# 接口契约 v1.0

前端只认 `data/results/*.json` 这一个文件。字段改动必须：① 群里公告 ② `schema_v1.json` 升版本 ③ 当天两端都改完。

| 字段 | 类型 | 示例 | 谁产生 | 说明 |
| --- | --- | --- | --- | --- |
| case_id | 字符串 | outer_01 | 吴宣 | 案例唯一名 |
| position | 字符串 | 2R | 吴宣 | 1L / 1R / 2L / 2R |
| label_true | 字符串 | outer | 吴宣 | normal / inner / outer / ball |
| label_pred | 字符串 | outer | 刘晨 | 同上 |
| confidence | 数字 | 0.94 | 刘晨 | 0 到 1 |
| probs | 对象 | {normal:0.01,...} | 刘晨 | 四类概率，和为 1 |
| features | 对象 | {rms, kurtosis, bpfo_amp} | 刘晨 | 解释用 |
| level | 字符串 | warning | 涂李康 | normal / attention / warning / severe |
| reason | 字符串 | 置信度 0.94 不低于 0.6 | 涂李康 | 一句话依据 |
| workorder | 对象 | {id, position, action, deadline, status} | 涂李康 | 工单 |

## 两个约定

1. `level` 与 `workorder` 不写进 `data/results/*.json` 源文件，由 `rules/` 在读取时算出来。这样规则改了不用重跑模型。
2. 图片路径统一 `/img/<case_id>_<wave|cwt|envelope>.png`，由 `server.py` 自动拼，前端不要写死。
