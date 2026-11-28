# DeepSeek 接入说明（Unity · AI 复核）

> 归属：吴宣　适用：Unity 2022.3 LTS + Windows 单机版
> 目标：让 AI 给检修工一段人话解读，**不改变主判定、不参与指标、断网不中断演示**。

---

## 0. 先看边界

| | 内容 |
| --- | --- |
| **做什么** | 把案例的 RMS / 峭度 / 外圈特征频率幅值 / 四类概率发给 DeepSeek，拿回「复核结论 + 依据 + 建议」 |
| **不做什么** | 不覆盖 `cases.json` 的主判定；不写回任何文件；不参与准确率统计；不预测寿命和成本 |
| **为什么** | 大模型读不了 1024 点波形，置信度不可复现，断网即废。它只能当“解释层”，主判定必须留在离线、确定、可复现的模型上 |
| **断网时** | 自动回落到 `ai_narratives.json` 的预生成文案，界面标「离线解读」，演示不中断 |

这条边界和第 7 节的口径是一套的。改代码前先确认没有越过它。

---

## 1. 文件清单

| 仓库里的文件 | 拷到 Unity 工程的位置 | 说明 |
| --- | --- | --- |
| `Scripts/AI/DeepSeekConfig.cs` | `Assets/_Project/Scripts/AI/` | 读配置，环境变量覆盖 |
| `Scripts/AI/DeepSeekClient.cs` | `Assets/_Project/Scripts/AI/` | HTTP 客户端，重试与报错 |
| `Scripts/AI/BearingAiAssistant.cs` | `Assets/_Project/Scripts/AI/` | 组 prompt、校验结果、离线兜底、缓存 |
| `Scripts/AI/AiNarrativePanel.cs` | `Assets/_Project/Scripts/AI/` | 按钮 + 文本 + 打字机 |
| `StreamingAssets/deepseek_config.json.example` | 参考，**不要直接改这个文件** | 配置模板 |
| `StreamingAssets/ai_narratives.json` | `Assets/StreamingAssets/` | 离线兜底文案，四案例 |

`DiagnosisData.cs` 里的 `CaseData` 是依赖项，已经在工程里就不用动。

---

## 2. 五步接线

**① 拷代码**：把 `Scripts/AI/` 四个 `.cs` 放进 `Assets/_Project/Scripts/AI/`。

**② 拷数据**：`StreamingAssets/` 下的 `ai_narratives.json` 放进 `Assets/StreamingAssets/`。

**③ 建配置**：复制 `deepseek_config.json.example` 为 `Assets/StreamingAssets/deepseek_config.json`，填 `api_key`。这个文件已经在 `.gitignore` 里，**不会进版本库**。

**④ 挂组件**：场景里建一个空物体 `AI`（位置随意），挂 `BearingAiAssistant`。

**⑤ 挂面板**：右侧诊断面板下新建一个面板，挂 `AiNarrativePanel`，在 Inspector 里拉引用：

```
assistant      → 第 ④ 步那台 AI 物体
requestButton  → 「AI 复核」按钮
badgeText      → 小字标签
bodyText       → 结果正文（TMP，需中文字体）
statusText     → 状态行（可选）
```

**⑥ HUD 里加一行**：切换案例时把当前案例交给面板，`AiNarrativePanel` 不自己读 JSON。

```csharp
public AiNarrativePanel aiPanel;   // Inspector 里拉进来

void ShowCase(CaseData data)
{
    // ……你原来的面板刷新逻辑……
    if (aiPanel != null) aiPanel.ShowCase(data);
}
```

这样就通了。第一次点「AI 复核」，Console 里应能看到 `[CaseLoader]` 之外没有任何报错，面板状态行显示 `AI 复核完成（xxx tokens, xxx ms）`。

---

## 3. 密钥怎么给

三种，优先级从高到低：

1. **环境变量** `DEEPSEEK_API_KEY`（优先级最高，适合你自己的开发机）
2. **`StreamingAssets/deepseek_config.json` 里的 `api_key`**（推荐，演示机用这个）
3. 都没有 → 只走离线文案，不报错、不弹窗

**三条硬规矩：**

- 永远不要把 key 写进 `.cs`。写进去就会被打进 exe，`strings` 一下就能捞出来。
- `deepseek_config.json` 必须保持被 gitignore 忽略。已经加到 `gitignore.txt` 了，**别手贱 `git add -f`**。
- 演示用的 key 单独申请一个、只充小额。StreamingAssets 里的 key 在打包后是明文的，这是客户端应用的固有问题，不值得为比赛去折腾加密。

---

## 4. 断网演练（每次彩排都要做，3 分钟）

| 操作 | 期望结果 |
| --- | --- |
| 关掉 Wi-Fi / 拔网线，点「AI 复核」 | 状态行显示「离线模式：网络不可达」，正文是预生成文案，标签变「离线解读」 |
| 把 `deepseek_config.json` 改名 | 显示「离线模式：未配置 API Key」，不卡死 |
| 把 key 改成 `sk-wrong` | 约 1 秒后回落，正文末尾带 `（联网失败：API Key 无效或已过期（401））` |
| 把 `forceOffline` 勾上 | 永远走离线，用于录屏和网络不确定的场合 |

**断网必须做到“功能不消失、只是标签变了”**——这是答辩时的加分点，不是缺陷。

---

## 5. 参数说明

配置文件里的字段，照抄模板即可：

| 字段 | 值 | 说明 |
| --- | --- | --- |
| `base_url` | `https://api.deepseek.com` | 也可写 `.../v1`，兼容 OpenAI SDK 习惯 |
| `model` | `deepseek-flash` | 官方当前可用模型见 https://api-docs.deepseek.com ；换模型只改这里 |
| `enable_thinking` | `false` | **必须关**。默认是 thinking 模式，延迟会翻几倍，演示等不起 |
| `enable_online` | `true` | 改成 `false` = 强制离线 |
| `timeout_seconds` | `30` | 低于 5 会被抬到 5 |
| `max_tokens` | `600` | 一段解读足够；太长只是浪费钱 |
| `temperature` | `0.2` | 低温度让结论稳定，四场彩排说法一致 |

请求里固定带 `response_format: {"type":"json_object"}`，所以 prompt 里必须出现 “json” 字样——**改 prompt 时别把这句删了**，删了接口会直接返回 400。

---

## 6. 报错对照

| 现象 | 原因 | 处理 |
| --- | --- | --- |
| `401` | key 错、过期、复制时带了空格 | 重新粘，注意别带换行 |
| `402` | 余额不足 | 充值，或临时勾 `forceOffline` |
| `429` | 请求太密 | 客户端会自动重试一次；演示时开缓存基本不会遇到 |
| `400` | prompt 里没有 “json”，或参数越界 | 对照第 5 节 |
| `模型返回空内容（finish_reason=stop）` | JSON 模式下的典型坑：模型输出不合规，API 把内容替换成空格 | 看 Console 里的原始返回，通常是 prompt 被改坏了 |
| 一直显示离线，但 key 是对的 | 配置文件漏了 `enable_online` 字段，被当成 `false` | 整份复制 example 文件，别手写半份 |
| 中文显示成方块 | TMP 字体没做 | 见 `前置准备清单.md` 第 4 节，先生成思源黑体 SDF |

---

## 7. 答辩口径

这块和排期表「口径与QA」页必须一致，说错一句会被追问到底。

| 说法 | 能不能说 | 正确说法 |
| --- | --- | --- |
| “我们用大模型做故障诊断” | ❌ | “大模型只做辅助复核和文本生成，判定来自离线模型，演示断网可跑” |
| “DeepSeek 准确率 95%” | ❌ | 不存在的数字。AI 返回的 `confidence` 是它对自己的主观把握，不是准确率 |
| “检修建议由 AI 生成” | ⚠️ | “建议由规则引擎生成，AI 只负责把它翻译成检修工能读的话” |
| “断网也能演示” | ✅ | 这是真的，而且值得主动讲：`ai_narratives.json` 兜底 |

被问“为什么要接大模型”，答：**工单文案的可读性是真实痛点，但判定不能交给会漂移的东西**——这个回答本身就能加分。

---

## 8. 如果确实想让 AI 当主判定

先说结论：**不建议**。三个具体代价——

1. 断网演示直接失效，而这是你们写进决策记录的底线；
2. 答辩必被问“模型结构和准确率”，答不出来；
3. 同一份输入两次调用可能给出不同类别，彩排和正式演示对不上。

如果还是要试，改动只有两行：把 `AiVerdict` 的 `label` 接到你的主判定显示，并在 `Request` 里去掉了 `agrees` 的比较。**但请把这段限定在 `forceOffline == false` 的分支里**，保证拔网线时演示还能走完。

---

## 9. 已知限制

- 只支持 Windows 单机版：`File.ReadAllText` 读 StreamingAssets 在 Android / WebGL 上不可用，将来跨平台要换 `UnityWebRequest`。
- 非流式，一次 1–3 秒；靠本地打字机补观感。
- 不带图片输入。等 F3 的真实包络谱出来、且确认模型支持视觉输入后，再考虑把图一起发过去。
- 结果按 `case_id` 缓存，改完 `cases.json` 要重启 Play 才会重新请求。
