// 轴箱轴承 AI 复核：把案例字段发给 DeepSeek，拿回一段解读 + 复核标签。
// 归属：吴宣。放置：Assets/_Project/Scripts/AI/。
//
// 三条铁律（写死在代码和 prompt 里）：
// 1. AI 结果不覆盖主判定，只作为"复核意见"并列展示；
// 2. AI 不得输出未提供的数值（准确率、寿命、成本），prompt 里明令禁止；
// 3. 断网 / 未配 Key / 超时，一律回落到 ai_narratives.json 的预生成文案，界面标"离线"。

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using Zhixing.Data;

namespace Zhixing.AI
{
    [Serializable]
    public class AiPayload
    {
        public string label;
        public float confidence;
        public string evidence;
        public string advice;
        public string caution;
    }

    [Serializable]
    public class OfflineNarrative
    {
        public string case_id;
        public string explain;
        public string advice;
    }

    [Serializable]
    public class OfflineNarrativeData
    {
        public string generated_at;
        public string note;
        public OfflineNarrative[] cases;
    }

    public class AiVerdict
    {
        public string case_id;
        public bool online;          // true=本次实时调用；false=离线预生成
        public string label;         // 离线时为空，不伪造 AI 结论
        public float confidence;
        public string evidence;
        public string advice;
        public string caution;
        public bool agrees;          // 与主判定是否一致
        public string error;
        public long latency_ms;
        public int total_tokens;
    }

    public class BearingAiAssistant : MonoBehaviour
    {
        public event Action<AiVerdict> OnVerdict;
        public event Action<string> OnStatus;

        [Tooltip("勾上后强制走离线文案，用于断网演练 / 录屏")]
        public bool forceOffline = false;

        [Tooltip("同一案例的结果缓存，避免重复计费；演示时建议保持勾选")]
        public bool cacheResults = true;

        private DeepSeekClient _client;
        private Coroutine _running;
        private bool _busy;
        private readonly Dictionary<string, AiVerdict> _cache = new Dictionary<string, AiVerdict>();
        private OfflineNarrativeData _narratives;

        private static readonly string[] ValidLabels = { "normal", "inner", "outer", "ball" };

        public bool IsBusy
        {
            get { return _busy; }
        }

        private void Awake()
        {
            _client = new DeepSeekClient(DeepSeekConfig.Data);
            LoadNarratives();
        }

        private void OnDisable()
        {
            if (_running != null)
            {
                StopCoroutine(_running);
                _running = null;
            }
            if (_client != null) _client.Abort();
            _busy = false;
        }

        /// <summary>主入口：传入当前案例，异步产出 AiVerdict（走 OnVerdict）。</summary>
        public void Request(CaseData data)
        {
            if (data == null)
            {
                EmitStatus("还没有选中案例");
                return;
            }

            if (_busy) Cancel();

            string key = data.case_id;
            AiVerdict cached;
            if (cacheResults && _cache.TryGetValue(key, out cached))
            {
                EmitStatus("使用缓存结果（不重复计费）");
                EmitVerdict(cached);
                return;
            }

            if (forceOffline)
            {
                EmitVerdict(OfflineVerdict(data, "已开启 forceOffline"));
                EmitStatus("离线模式：使用预生成解读");
                return;
            }

            if (!DeepSeekConfig.Data.enable_online)
            {
                EmitVerdict(OfflineVerdict(data, "配置 enable_online=false"));
                EmitStatus("离线模式：配置已关闭联网");
                return;
            }

            if (!DeepSeekConfig.IsConfigured)
            {
                EmitVerdict(OfflineVerdict(data, "未配置 API Key"));
                EmitStatus("离线模式：未配置 API Key");
                return;
            }

            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                EmitVerdict(OfflineVerdict(data, "系统报告网络不可达"));
                EmitStatus("离线模式：网络不可达");
                return;
            }

            _busy = true;
            EmitStatus("正在请求 DeepSeek…");
            _running = StartCoroutine(RunOnline(data));
        }

        public void Cancel()
        {
            if (_client != null) _client.Abort();
            if (_running != null)
            {
                StopCoroutine(_running);
                _running = null;
            }
            _busy = false;
            EmitStatus("已取消");
        }

        private IEnumerator RunOnline(CaseData data)
        {
            ChatResult result = null;

            yield return _client.Chat(SystemPrompt, BuildUserPrompt(data), true, delegate(ChatResult r)
            {
                result = r;
            });

            _running = null;
            _busy = false;

            AiVerdict verdict = null;

            if (result != null && result.ok)
            {
                AiPayload payload = ParsePayload(result.content);
                if (payload != null && IsValidLabel(payload.label))
                {
                    verdict = new AiVerdict();
                    verdict.case_id = data.case_id;
                    verdict.online = true;
                    verdict.label = payload.label;
                    verdict.confidence = Clamp01(payload.confidence);
                    verdict.evidence = Safe(payload.evidence);
                    verdict.advice = Safe(payload.advice);
                    verdict.caution = Safe(payload.caution);
                    verdict.agrees = string.Equals(payload.label, data.label_pred, StringComparison.Ordinal);
                    verdict.latency_ms = result.latency_ms;
                    verdict.total_tokens = result.total_tokens;

                    if (cacheResults) _cache[data.case_id] = verdict;
                }
            }

            if (verdict == null)
            {
                string why = result == null ? "未知错误" : result.error;
                verdict = OfflineVerdict(data, "联网失败：" + why);
            }

            EmitStatus(verdict.online
                ? "AI 复核完成（" + result.total_tokens + " tokens，" + verdict.latency_ms + " ms）"
                : "离线模式：使用预生成解读");

            EmitVerdict(verdict);
        }

        private AiVerdict OfflineVerdict(CaseData data, string reason)
        {
            AiVerdict v = new AiVerdict();
            v.case_id = data.case_id;
            v.online = false;
            v.label = "";
            v.confidence = 0f;
            v.agrees = true;
            v.error = reason;

            OfflineNarrative n = FindNarrative(data.case_id);
            if (n != null && !string.IsNullOrEmpty(n.explain))
            {
                v.evidence = n.explain;
                v.advice = n.advice;
            }
            else
            {
                v.evidence = "本案例没有预生成解读。主判定为「" + LabelCN.Of(data.label_pred) +
                             "」，置信度 " + data.confidence.ToString("0.00") + "。";
                v.advice = "请参考右侧规则引擎给出的处置建议。";
            }

            v.caution = "离线模式：以上为演示前预生成、人工校对过的文本，不是本次实时推理结果。";
            return v;
        }

        private OfflineNarrative FindNarrative(string caseId)
        {
            if (_narratives == null || _narratives.cases == null) return null;
            for (int i = 0; i < _narratives.cases.Length; i++)
            {
                OfflineNarrative n = _narratives.cases[i];
                if (n != null && n.case_id == caseId) return n;
            }
            return null;
        }

        private void LoadNarratives()
        {
            _narratives = null;
            string path = Path.Combine(Application.streamingAssetsPath, DeepSeekConfig.NarrativesFileName);
            try
            {
                if (!File.Exists(path))
                {
                    Debug.LogWarning("[AI] 缺少离线兜底文案：" + path + "，断网时只能显示主判定。");
                    return;
                }
                string json = File.ReadAllText(path, System.Text.Encoding.UTF8);
                _narratives = JsonUtility.FromJson<OfflineNarrativeData>(json);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[AI] 离线文案读取失败：" + e.Message);
            }
        }

        private static AiPayload ParsePayload(string content)
        {
            if (string.IsNullOrEmpty(content)) return null;

            // 模型偶尔会加 ```json 围栏，容忍一下
            string s = content.Trim();
            int start = s.IndexOf('{');
            int end = s.LastIndexOf('}');
            if (start < 0 || end <= start) return null;
            s = s.Substring(start, end - start + 1);

            try
            {
                return JsonUtility.FromJson<AiPayload>(s);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static bool IsValidLabel(string label)
        {
            if (string.IsNullOrEmpty(label)) return false;
            for (int i = 0; i < ValidLabels.Length; i++)
            {
                if (ValidLabels[i] == label) return true;
            }
            return false;
        }

        private static float Clamp01(float v)
        {
            if (v < 0f) return 0f;
            if (v > 1f) return 1f;
            return v;
        }

        private static string Safe(string s)
        {
            return s == null ? "" : s.Trim();
        }

        private void EmitVerdict(AiVerdict v)
        {
            if (OnVerdict != null) OnVerdict(v);
        }

        private void EmitStatus(string s)
        {
            if (OnStatus != null) OnStatus(s);
        }

        private const string SystemPrompt =
            "你是城轨车辆轴箱轴承的检修决策助手，服务于一个教学演示系统。" +
            "你会收到一个案例的振动特征与主判定结果，请给出一段面向检修工的复核解读。\n" +
            "硬性要求：\n" +
            "1. 只能使用用户消息里给出的数值和类别。不得编造、换算或推测任何未给出的数据，" +
            "准确率、剩余寿命、成本、故障时间一概不许出现。\n" +
            "2. 只输出一个 JSON 对象，不要 Markdown 代码块，不要 JSON 以外的任何文字。\n" +
            "3. JSON 字段固定为：label（normal/inner/outer/ball 之一，你的复核结论）、" +
            "confidence（0 到 1 的小数，你对结论的主观把握，不是模型准确率）、" +
            "evidence（一句话，引用给定特征值说明依据）、" +
            "advice（一句话检修建议，必须与 label 匹配）、" +
            "caution（一句话风险提示，没有就填空字符串）。\n" +
            "4. 简体中文，每条不超过 60 字。";

        private static string BuildUserPrompt(CaseData d)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("请依据以下字段做一次轴承状态复核，输出 JSON。\n");
            sb.Append("案例编号：").Append(d.case_id).Append("\n");
            sb.Append("轴位：").Append(d.position).Append("\n");
            sb.Append("主判定：").Append(d.label_pred)
              .Append("，置信度 ").Append(d.confidence.ToString("0.00")).Append("\n");

            if (d.probs != null)
            {
                sb.Append("四类概率：normal=").Append(d.probs.normal.ToString("0.00"))
                  .Append("，inner=").Append(d.probs.inner.ToString("0.00"))
                  .Append("，outer=").Append(d.probs.outer.ToString("0.00"))
                  .Append("，ball=").Append(d.probs.ball.ToString("0.00")).Append("\n");
            }

            if (d.features != null)
            {
                sb.Append("时域特征：RMS=").Append(d.features.rms.ToString("0.000"))
                  .Append("，峭度=").Append(d.features.kurtosis.ToString("0.00"))
                  .Append("，外圈特征频率幅值=").Append(d.features.bpfo_amp.ToString("0.000")).Append("\n");
            }
            else
            {
                sb.Append("时域特征：本案例未提供\n");
            }

            sb.Append("采集口径：CWRU 公开数据集，12 kHz 驱动端加速度信号。\n");
            sb.Append("注意：这是四个案例中的同一个轴箱，特征值之间可以直接对比。\n");
            return sb.ToString();
        }
    }
}
