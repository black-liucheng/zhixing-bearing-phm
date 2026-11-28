// DeepSeek Chat Completions 客户端（UnityWebRequest，非流式）。
// 归属：吴宣。放置：Assets/_Project/Scripts/AI/。
//
// 设计取舍：
// 1. 不用 SSE 流式：流式要自己解析 chunk 边界，失败模式多；离线兜底足够，
//    打字机效果在本地做（见 AiNarrativePanel），观感一样。
// 2. 用协程而不是 async/await：Unity 里协程更好接，也不牵扯 WebGL 的坑。
// 3. 只重试一次，且只对超时/网络/429/5xx 重试；4xx 直接报错，别烧配额。

using System;
using System.Diagnostics;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace Zhixing.AI
{
    [Serializable]
    public class ChatMessage
    {
        public string role;
        public string content;

        public ChatMessage() { }

        public ChatMessage(string r, string c)
        {
            role = r;
            content = c;
        }
    }

    [Serializable]
    public class ChatResponseFormat
    {
        public string type;
    }

    [Serializable]
    public class ChatThinking
    {
        public string type;
    }

    [Serializable]
    public class ChatRequest
    {
        public string model;
        public ChatMessage[] messages;
        public float temperature;
        public int max_tokens;
        public bool stream;
        public ChatThinking thinking;
        public ChatResponseFormat response_format;
    }

    [Serializable]
    public class ChatChoice
    {
        public int index;
        public ChatMessage message;
        public string finish_reason;
    }

    [Serializable]
    public class ChatUsage
    {
        public int prompt_tokens;
        public int completion_tokens;
        public int total_tokens;
    }

    [Serializable]
    public class DeepSeekError
    {
        public string message;
        public string type;
        public string code;
    }

    [Serializable]
    public class ChatResponse
    {
        public string id;
        public string model;
        public ChatChoice[] choices;
        public ChatUsage usage;
        public DeepSeekError error;
    }

    public class ChatResult
    {
        public bool ok;
        public string content;
        public string error;
        public long status_code;
        public int total_tokens;
        public long latency_ms;
        public bool retryable;

        public static ChatResult Fail(string message)
        {
            ChatResult r = new ChatResult();
            r.ok = false;
            r.error = message;
            r.retryable = false;
            return r;
        }
    }

    public class DeepSeekClient
    {
        private readonly DeepSeekConfigData _cfg;
        private UnityWebRequest _inflight;
        private bool _cancelled;

        public DeepSeekClient(DeepSeekConfigData cfg)
        {
            _cfg = cfg;
        }

        /// <summary>取消正在飞的请求；下一次 Chat 会自动复位。</summary>
        public void Abort()
        {
            _cancelled = true;
            if (_inflight != null)
            {
                try
                {
                    _inflight.Abort();
                }
                catch (Exception)
                {
                    // Abort 在请求已结束时可能抛，忽略即可
                }
            }
        }

        public System.Collections.IEnumerator Chat(string systemPrompt, string userPrompt, bool jsonMode, Action<ChatResult> onDone)
        {
            _cancelled = false;

            if (!DeepSeekConfig.IsConfigured)
            {
                if (onDone != null) onDone(ChatResult.Fail("未配置 API Key：请在 StreamingAssets/" + DeepSeekConfig.ConfigFileName + " 填 api_key，或设置环境变量 " + DeepSeekConfig.EnvKeyName));
                yield break;
            }

            if (_cfg == null)
            {
                if (onDone != null) onDone(ChatResult.Fail("配置为空"));
                yield break;
            }

            string url = JoinUrl(_cfg.base_url, "/chat/completions");
            byte[] body = Encoding.UTF8.GetBytes(BuildBody(systemPrompt, userPrompt, jsonMode));
            string key = DeepSeekConfig.ResolveApiKey();

            const int maxAttempts = 2;
            ChatResult last = null;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                ChatResult one = null;

                using (UnityWebRequest www = new UnityWebRequest(url, "POST"))
                {
                    www.uploadHandler = new UploadHandlerRaw(body);
                    www.downloadHandler = new DownloadHandlerBuffer();
                    www.SetRequestHeader("Content-Type", "application/json");
                    www.SetRequestHeader("Authorization", "Bearer " + key);
                    www.timeout = _cfg.timeout_seconds > 5 ? _cfg.timeout_seconds : 5;

                    _inflight = www;
                    Stopwatch sw = Stopwatch.StartNew();
                    yield return www.SendWebRequest();
                    sw.Stop();
                    _inflight = null;

                    one = Interpret(www, sw.ElapsedMilliseconds);
                }

                last = one;
                if (one.ok) break;
                if (_cancelled) break;
                if (!one.retryable) break;
                if (attempt >= maxAttempts) break;

                yield return new WaitForSeconds(0.8f * attempt);
            }

            if (onDone != null) onDone(last);
        }

        private string BuildBody(string systemPrompt, string userPrompt, bool jsonMode)
        {
            ChatRequest req = new ChatRequest();
            req.model = _cfg.model;
            req.messages = new ChatMessage[2];
            req.messages[0] = new ChatMessage("system", systemPrompt);
            req.messages[1] = new ChatMessage("user", userPrompt);
            req.temperature = _cfg.temperature;
            req.max_tokens = _cfg.max_tokens;
            req.stream = false;

            // 默认就是 thinking 模式，必须显式关掉，否则延迟翻几倍。
            req.thinking = new ChatThinking();
            req.thinking.type = _cfg.enable_thinking ? "enabled" : "disabled";

            if (jsonMode)
            {
                req.response_format = new ChatResponseFormat();
                req.response_format.type = "json_object";
            }

            return JsonUtility.ToJson(req);
        }

        private ChatResult Interpret(UnityWebRequest www, long latencyMs)
        {
            ChatResult r = new ChatResult();
            r.status_code = www.responseCode;
            r.latency_ms = latencyMs;

            if (_cancelled)
            {
                r.ok = false;
                r.error = "请求已取消";
                r.retryable = false;
                return r;
            }

            bool httpOk = www.result == UnityWebRequest.Result.Success;
            string text = www.downloadHandler == null ? "" : www.downloadHandler.text;

            if (!httpOk)
            {
                r.ok = false;
                r.retryable = www.result == UnityWebRequest.Result.ConnectionError
                              || www.responseCode == 429
                              || www.responseCode >= 500;
                r.error = DescribeError(www.responseCode, www.error, ExtractError(text));
                return r;
            }

            ChatResponse resp = null;
            try
            {
                resp = JsonUtility.FromJson<ChatResponse>(text);
            }
            catch (Exception)
            {
                resp = null;
            }

            if (resp == null)
            {
                r.ok = false;
                r.retryable = false;
                r.error = "响应不是合法 JSON";
                return r;
            }

            if (resp.choices == null || resp.choices.Length == 0)
            {
                r.ok = false;
                r.retryable = false;
                r.error = "响应缺少 choices";
                return r;
            }

            ChatChoice first = resp.choices[0];
            string content = (first != null && first.message != null) ? first.message.content : null;

            if (string.IsNullOrEmpty(content) || content.Trim().Length == 0)
            {
                r.ok = false;
                r.retryable = false;
                // JSON 模式下一个常见坑：模型输出不是 JSON 时，API 会把内容替换成空格，
                // 于是 finish_reason=stop 但 content 是空白。这个提示能省半小时排查。
                r.error = "模型返回空内容（finish_reason=" + (first == null ? "?" : first.finish_reason) + "，JSON 模式下常见于输出不合规）";
                return r;
            }

            r.ok = true;
            r.content = content;
            r.total_tokens = resp.usage == null ? 0 : resp.usage.total_tokens;
            return r;
        }

        private static string DescribeError(long code, string wwwError, string serverMessage)
        {
            string prefix;
            if (code == 401) prefix = "API Key 无效或已过期（401）";
            else if (code == 402) prefix = "账户余额不足（402）";
            else if (code == 429) prefix = "请求过于频繁（429），稍后重试";
            else if (code == 400) prefix = "请求参数错误（400）";
            else if (code == 404) prefix = "接口不存在（404），检查 base_url";
            else if (code >= 500) prefix = "DeepSeek 服务端错误（" + code + "）";
            else if (code == 0) prefix = "网络不可达：" + (string.IsNullOrEmpty(wwwError) ? "未知原因" : wwwError);
            else prefix = "请求失败（" + code + "）";

            if (!string.IsNullOrEmpty(serverMessage)) prefix = prefix + "：" + serverMessage;
            return prefix;
        }

        private static string ExtractError(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;

            try
            {
                ChatResponse resp = JsonUtility.FromJson<ChatResponse>(text);
                if (resp != null && resp.error != null && !string.IsNullOrEmpty(resp.error.message))
                {
                    return resp.error.message;
                }
            }
            catch (Exception)
            {
                // 落到底下截断原文
            }

            string trimmed = text.Trim();
            if (trimmed.Length > 200) trimmed = trimmed.Substring(0, 200) + "…";
            return trimmed;
        }

        private static string JoinUrl(string baseUrl, string path)
        {
            if (string.IsNullOrEmpty(baseUrl)) baseUrl = "https://api.deepseek.com";
            if (baseUrl.EndsWith("/")) baseUrl = baseUrl.Substring(0, baseUrl.Length - 1);
            return baseUrl + path;
        }
    }
}
