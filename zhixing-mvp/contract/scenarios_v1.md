# 场次与诊断服务 v1

运行 `python scenario_server.py`，默认监听本机 `127.0.0.1:8001`。服务启动时校验 `data/cases` 中的波形与元数据，并验证 `data/scenario.json` 的固定绑定。无效案例会记录在启动日志中；所选模式所需的案例不足时返回 503。需要重启服务才能读取更新后的案例库。

## 创建场次

`POST /api/v1/scenarios`，使用 `Content-Type: application/json`，请求体上限 4096 字节。

```json
{
  "mode": "balanced",
  "seed": 20261211,
  "positions": ["1L", "1R", "2L", "2R"]
}
```

| 模式 | 分配 |
|---|---|
| `balanced` | 从正常、内圈、外圈和滚动体各取一例，再打乱轴箱位置。 |
| `random` | 从可用案例中不重复抽取四例。 |
| `fixed_demo` | 使用 `data/scenario.json` 的固定案例与位置。种子随场次记录。 |

种子可以省略，服务会生成一个整数并在响应中返回。显式种子接受有符号 32 位整数。在相同场次模式及案例库版本下，相同种子对应同一组分配。四个位置必须各出现一次，请求顺序不影响分配。

成功返回 HTTP 201。顶层字段为 `session_id`、`mode`、`seed`、`case_library_version`、`slots`。每个位置只提供 `position`、`sample_token`、`data_status`、`source_type`、`synthetic`、`sampling_rate`。案例库版本包含案例摘要，场次 ID 和样本令牌每局各自生成。

波形路径、案例 ID、真实类别、故障部件、复核证据和来源细节由服务端管理。真实类别、故障部件和正式复核证据在提交人工判断后返回。已检查零件可先收到其仿真外观线索。会话位于内存，保留最近 256 局，重启后清空。旧 Web 回放服务仍使用自己的接口和端口。教学模式的真值隔离覆盖服务端场次 API 和 Unity 的场次入口。固定演示配置及原始训练资料本身可由有本地文件权限的人员查看。

| 状态码 | 含义 |
|---|---|
| 400 | JSON、模式、种子或位置不合法。 |
| 404 | 请求的路由不存在。 |
| 408 | 读取请求超时。 |
| 413 | 请求体超限。 |
| 415 | 请求内容类型错误。 |
| 503 | 所选模式的有效案例不足。 |

错误体包含 `error_code` 和 `message`。

## 服务自检

`GET /api/v1/health` 返回 `service_ready`、`model_ready`、`data_ready`、`model_version`、`model_error` 和版本信息。Python 启动时在 CPU 上读取并校验 `model/best.pt`，随后试跑一次前向。模型未就绪时仍可创建场次，诊断接口返回明确错误。

## 现场诊断

`POST /api/v1/diagnose`，请求体仅包含从场次获得的 `session_id` 和本次轴箱的 `position`。服务从这个绑定查找已登记的波形，核对文件的 SHA-256，再用内存中的 CNN 运行推理。预处理版本 `window1024-v1` 使用最后 1024 点，调用诊断接口的案例需要至少 1024 点并标注 12000 Hz。

HTTP 200 响应包含 `request_id`、`session_id`、`position`、`sample_token`、`status: "ok"`、`label_pred`、`confidence`、`probs`、`features`、`inference_ms`、`sampling_rate`、`input_length`、`provenance` 及各版本字段。概率顺序为 `normal`、`inner`、`outer`、`ball`。置信度为最大概率。来源只有数据集和加噪标记。服务日志还记录内部案例 ID、波形哈希和模型哈希，可与请求编号对应。

G 版诊断响应新增可选字段 `window_samples`，包含同次推理读取的最后 1024 个采样点，按原始顺序返回。终端以相对幅值绘制，时间按采样率换算。旧服务缺此字段时保留诊断结果并提示波形缺失。此数组不写入场次记录、诊断日志或复盘。

`inference_ms` 记录输入整理、CNN 前向和概率计算耗时。服务的 5 秒时限覆盖后台任务中的波形读取、推理和特征提取。若任务超时，仍在运行的底层计算会占住工作线程直至结束，期间额外请求会返回繁忙状态。 `policy_version` 为 `inspection-training-v1`。诊断接口只给出模型结果。保存人工复核结论后，复盘接口才提供教学处置建议。

| 状态码 | 诊断相关错误 |
|---|---|
| 400 | 请求字段、位置或场次编号格式错误。 |
| 404 | 场次不存在或已失效，或登记的波形文件缺失。 |
| 409 | 波形内容已变化，需重启服务并新建场次。 |
| 422 | 波形或采样率不符合预处理要求。 |
| 500 | 推理失败。 |
| 503 | 模型不可用、模型繁忙，或波形无法读取。 |
| 504 | 推理任务超时。 |

团结的场次和诊断 HTTP 客户端均固定到 `127.0.0.1:8001`，并禁用重定向。为让独立程序访问这个本机 HTTP 服务，Player Settings 允许明文 HTTP。[Unity 2022.3 的 HTTP 设置说明](https://docs.unity3d.com/cn/2022.3/ScriptReference/InsecureHttpOption.html)

## 人工拆检复核

在同一场次中，轴箱完成实时诊断后可以开始拆检。拆检以 `session_id`、`position` 和服务端返回的 `inspection_id` 标识，诊断快照在首次开始复核时冻结。后续重新运行 CNN 不会覆盖复核引用的原诊断。

| POST 路由 | 请求字段 | 行为 |
|---|---|---|
| `/api/v1/review/start` | `session_id`、`position` | 开始或继续同一轴箱的复核，返回当前步骤和原诊断。 |
| `/api/v1/review/step` | 以上字段、`inspection_id`、`step` | 记录一次合法步骤。打开外罩后才可展开，四个零件可以按任意顺序检查，检查完才可记录完成。 |
| `/api/v1/review/reveal` | `session_id`、`position`、`inspection_id`、`steps_completed`、`operator_finding` | 同时核对客户端步骤清单与服务端进度，然后记录人工判断并揭示真值。 |
| `/api/v1/review/finalize` | `session_id`、`position`、`inspection_id`、`final_finding` | 揭示后保存复核后的结论。 |

步骤是 `open_cover`、`inspect_section`、`expose_bearing`、`inspect_outer`、`inspect_inner`、`inspect_rollers`、`inspect_cage`、`record_evidence`。状态顺序为 `not_started` → `cover_opened` → `section_inspected` → `bearing_exposed` → `component_inspection` → `evidence_recorded` → `review_submitted` → `truth_revealed`。最后两次状态写入在同一个请求中完成。

成功响应为 HTTP 200，包含 `inspection_id`、`position`、`sample_token`、`review_version`、`state`、`required_steps`、`steps_completed`、`observations` 及原 `diagnosis`。每项观察为已检查零件的 `step` 和仿真外观 `surface`。`simulated-review-v3` 从 `open_cover` 起返回 `section.roller_skew_degrees`，用于装配剖面的教学姿态。只有揭示后才返回 `label_true`、`fault_part`、`evidence_key`、`evidence_kind`、`source_type`、`operator_finding`、`operator_correct` 和 `final_finding`。其中 `evidence_kind` 为 `simulated_label_mapping`，`final_finding` 在保存前为 null。两种人工结论都可选 CNN 四类或 `unknown`。保持架可以观察，分类仍为现有四类。

跳步、缺少诊断和试图改写已提交的判断返回 409。错误轴箱或拆检编号返回 404。相同提交可安全重试。进度、原判断与最终结论随场次保存在内存中，服务会记录各次状态变化。

### 分件图谱

`POST /api/v1/review/signal` 接收 `session_id`、`position`、`inspection_id` 和 `part`。零件接受 `outer`、`inner`、`rollers`、`cage`，且对应查看步骤已记录。响应版本为 `cwru-review-signal-v1`，以本轴箱登记波形的最新 1024 点计算 STFT 与包络谱。返回采样率、转速、来源、时频坐标、按频率行排列的强度，以及包络谱频率和相对幅值。包络谱 `resolution_hz` 是 FFT 原始频点间距。

同一轴箱的各分件图谱共用同一驱动端信号。选中分件时，标记从 CWRU 驱动端 6205-2RS 参数表取得对应倍频，并按该案例的转速换算成 Hz。图中虚线为频率参考。图谱响应无场次答案、仿真线索或案例文件路径。 [CWRU 轴承与故障倍频](https://engineering.case.edu/bearingdatacenter/bearing-information)

## 教学处置与复盘

下列接口均使用 `/api/v1` 前缀。POST 都需要 `session_id` 和 `position`。成功返回 200。

| 接口 | 其他请求字段 | 返回与约束 |
|---|---|---|
| POST `/visits` | 无 | 打开终端，返回该箱公开数据。每箱只计一次读取。 |
| POST `/decisions` | `final_finding`、`action`、`reason` | 需已读取、走完八步拆检、提交判断并保存同一结论。依据为 1 至 160 字的单行文字。返回 `saved`、`decision_id`、动作、依据、策略和时间。相同内容可重试，改写返回 409。 |
| POST `/workorders` | `decision_id` | 匹配场次、轴箱、决策后生成唯一教学工单。其他轴箱的编号返回 404，重复开单返回 409，写入失败返回 500，可重试。 |
| GET `/sessions/{session_id}/summary` | 无 | 返回 `inspection-summary-v1`。含场次、版本、`rows`、`events`、`actions`、`score`、`model`。不存在的场次返回 404。 |

每个 `rows` 条目记录读取、诊断、复核、处置与工单。仅在对应轴箱已提交人工判断后返回答案并计入模型命中统计。错误类型包括 `missed` 漏判、`false_alarm` 误报、`wrong_part` 部位错误和 `undecided` 不确定，正确为 `correct`。复核和工单引用开始拆检时冻结的诊断，保留请求编号、四类概率、特征与版本。

### 训练规则

服务端 `inspection-training-v1` 用前两类概率差小于 0.20 提醒分类不确定。RMS、峭度和 BPFO 幅值仅供查看，特征阈值未标定，单窗口无连续趋势。教学建议按已揭示的仿真证据、最终结论及数据加噪标记生成。

| 条件 | 建议 | 从开单时起的模拟期限 |
|---|---|---|
| 人工确认损伤且与仿真证据一致 | 预警，专项检查 `inspect` | 48 小时 |
| 结论不确定、与证据冲突，或正常结论使用了加噪样本 | 关注，安排复测 `retest` | 24 小时 |
| 正常结论、证据一致、原始样本 | 正常，继续监测 `monitor` | 168 小时 |

允许玩家选用不同动作，复盘标记与建议的差异。工单按玩家选择生成，包含轴箱、初诊、人工首判、最终结论、部位、处置、理由、仿真证据、数据源、策略版本、创建与到期时间、状态 `open`。正常部位为 `none`，未定部位为 `undetermined`。工单时间使用带 UTC 偏移量的 ISO 8601，团结显示本机时间。命令行启动的场次服务保存到 `data/results/inspection_orders/WO-*.json`，由服务端分配文件名。服务重启后文件保留，内存场次失效。以上规则仅用于训练，不可用于实际车辆的处置或放行。

### 玩家过程分

`inspection-process-v1` 每箱 24 分。读取 2 分、诊断 3 分、完成拆检并提交判断 5 分、首判命中 6 分、提交处置时最终结论正确 2 分且动作与建议一致另得 3 分、生成完整工单 3 分。四箱完成后结算时间分，12 分钟内 4 分，超时每开始 3 分钟扣 1 分，最低为零。服务器从创建场次计时，含暂停时间，在第四次开单后固定。模型命中率独立统计。
