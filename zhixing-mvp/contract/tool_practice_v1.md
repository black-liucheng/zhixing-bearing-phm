# I 阶段可选工具练习协议 tools-v1

已有的场次、诊断、拆检、信号、复盘和工单接口路径不变。练习只使用本机当前场次。未参加时 review 响应维持原字段。只有当前箱尚未开盖、未经提交才可开始。每箱只允许一次练习，主动退出后可继续普通八步。

## 请求

POST `/api/v1/review/practice`。先按原接口调用 review/start 得到 inspection_id。使用 JSON，每次提交一个已确认的动作。

| 字段 | 含义 |
| --- | --- |
| session_id、position、inspection_id | 三者对应同一拆检实例。跨箱返回 404。 |
| client_id、expected_version | 新操作生成独立 GUID，首次版本为 0，之后取响应的 practice.version。相同请求重传沿用原编号。 |
| op | start、take、section、expand、inspect、mark、undo、record、fit、leave。 |
| method | drag 或 assist，按动作实际选择写入。 |
| part、target | 分件 outer、inner、rollers、cage，另有 bolt、cover。取出目标为同名槽，归位目标为 home。其他操作默认目标等于 part，无对象时两者为 desk。 |
| tool | socket 或 glove。取放由服务端验证工具、顺序和目标。拖动轨迹与转动幅度由客户端教学交互处理。 |
| x、y、z、piece | 标记为模型局部坐标相对网格包围盒中心偏移除以包围盒对角线长度，piece 为滚子参考件 0 或组合件 1。其他操作坐标置零。 |

## 响应和恢复

返回现有 review 快照，附加 practice 的 protocol、phase、version、last_id、tray、marks、assisted。可随时以 review/start 重新读取，不揭示答案。失败沿用 error_code 和 message。先验证请求字段与实例，再在会话锁中检查同号重试、期望版本和步骤。完全相同的请求返回最新快照，编号复用但内容不同、版本冲突或非法动作均为 409，未执行。服务端只在确认的动作上递增版本。界面选择和未完成的拖动不写入。

实例记录写入工单目录的同级目录 `<目录名>_practice/<inspection_id>.json`，以临时文件替换完成后才更新内存。actions 按 number 递增，保留客户端请求、实例键、阶段和 accepted 结果。保存失败返回 503。练习进行中，普通 step、reveal 和 finalize 请求受阻。正常完成复装或明确 leave 后回到原有提交规则，已记录步骤和已锁判断不回退。

网络异常时先重新读取同一场次和箱位，匹配 last_id。无法确认时锁定操作，等待手动重新同步。服务端重启或场次过期时新开场次，存档仅作练习追溯，不回放到新题。
