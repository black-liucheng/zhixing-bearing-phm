// DeepSeek 配置读取：StreamingAssets/deepseek_config.json → 环境变量覆盖。
// 归属：吴宣。放置：Assets/_Project/Scripts/AI/。
//
// 注意一个 Unity 坑：JsonUtility.FromJson 不执行字段初始化器，
// JSON 里没写的字段会留成 null / 0 / false，所以缺省值必须在这里补。

using System;
using System.IO;
using UnityEngine;

namespace Zhixing.AI
{
    [Serializable]
    public class DeepSeekConfigData
    {
        public string api_key = "";
        public string base_url = "https://api.deepseek.com";
        public string model = "deepseek-flash";
        public bool enable_thinking = false;
        public bool enable_online = true;
        public int timeout_seconds = 30;
        public int max_tokens = 600;
        public float temperature = 0.2f;
    }

    public static class DeepSeekConfig
    {
        public const string ConfigFileName = "deepseek_config.json";
        public const string NarrativesFileName = "ai_narratives.json";
        public const string EnvKeyName = "DEEPSEEK_API_KEY";
        public const string PlaceholderKey = "sk-put-your-key-here";

        private static bool _loaded;
        private static DeepSeekConfigData _data;
        private static string _apiKey;

        public static DeepSeekConfigData Data
        {
            get
            {
                EnsureLoaded();
                return _data;
            }
        }

        public static string ResolveApiKey()
        {
            EnsureLoaded();
            return _apiKey;
        }

        /// <summary>Key 是否可用（非空、不是占位符、长度合理）。</summary>
        public static bool IsConfigured
        {
            get
            {
                EnsureLoaded();
                if (string.IsNullOrEmpty(_apiKey)) return false;
                if (_apiKey == PlaceholderKey) return false;
                return _apiKey.Length >= 10;
            }
        }

        /// <summary>改完配置文件后调用，不用重启 Unity。</summary>
        public static void Reload()
        {
            _loaded = false;
            _data = null;
            _apiKey = null;
            EnsureLoaded();
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            LoadInternal();
        }

        private static void LoadInternal()
        {
            _data = new DeepSeekConfigData();
            string path = Path.Combine(Application.streamingAssetsPath, ConfigFileName);

            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, System.Text.Encoding.UTF8);

                    // 这个字段漏了会被 JsonUtility 当成 false，导致"明明有 Key 却一直离线"，
                    // 坑很深，所以显式提醒一次。
                    if (json.IndexOf("\"enable_online\"", StringComparison.Ordinal) < 0)
                    {
                        Debug.LogWarning("[DeepSeek] 配置文件缺少 enable_online 字段，将按 false 处理（始终离线）。建议整份复制 deepseek_config.json.example。");
                    }

                    DeepSeekConfigData fromFile = JsonUtility.FromJson<DeepSeekConfigData>(json);
                    if (fromFile != null) ApplyDefaults(fromFile);
                }
                else
                {
                    Debug.LogWarning("[DeepSeek] 未找到配置文件：" + path + "，将只走离线文案。");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DeepSeek] 读取配置失败，只走离线文案：" + e.Message);
            }

            string env = null;
            try
            {
                env = Environment.GetEnvironmentVariable(EnvKeyName);
            }
            catch (Exception)
            {
                env = null;
            }

            string fromEnv = env == null ? "" : env.Trim();
            string fromFileKey = _data.api_key == null ? "" : _data.api_key.Trim();
            _apiKey = fromEnv.Length > 0 ? fromEnv : fromFileKey;

            if (!string.IsNullOrEmpty(_apiKey) && _apiKey != PlaceholderKey && !_data.enable_online)
            {
                Debug.LogWarning("[DeepSeek] enable_online=false：即使配置了 Key，也只走离线文案。");
            }
        }

        private static void ApplyDefaults(DeepSeekConfigData c)
        {
            if (c.api_key == null) c.api_key = "";
            if (string.IsNullOrEmpty(c.base_url)) c.base_url = "https://api.deepseek.com";
            if (string.IsNullOrEmpty(c.model)) c.model = "deepseek-flash";
            if (c.timeout_seconds <= 0) c.timeout_seconds = 30;
            if (c.max_tokens <= 0) c.max_tokens = 600;
            if (c.temperature <= 0f) c.temperature = 0.2f;
            _data = c;
        }
    }
}
