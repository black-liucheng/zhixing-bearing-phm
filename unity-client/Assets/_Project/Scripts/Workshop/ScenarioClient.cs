using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using Zhixing.Data;

namespace Zhixing.Workshop
{
    [Serializable]
    public class ScenarioSlot
    {
        public string position;
        public string sample_token;
        public string data_status;
        public string source_type;
        public bool synthetic;
        public int sampling_rate;
    }

    [Serializable]
    public class ScenarioSession
    {
        public string session_id;
        public string mode;
        public int seed;
        public string case_library_version;
        public ScenarioSlot[] slots;

        public ScenarioSlot FindSlot(string position)
        {
            return Array.Find(slots, slot => slot.position == position);
        }
    }

    [Serializable]
    public class LiveDiagnosis
    {
        public string request_id;
        public string session_id;
        public string position;
        public string sample_token;
        public string status;
        public string label_pred;
        public float confidence;
        public Probs probs;
        public Features features;
        public float inference_ms;
        public string model_version;
        public string preprocess_version;
        public string case_library_version;
        public string policy_version;
        public int input_length;
        public int sampling_rate;
        public LiveProvenance provenance;
    }

    [Serializable]
    public class LiveProvenance
    {
        public string dataset;
        public bool synthetic;
    }

    static class ScenarioClient
    {
        const string ApiRoot = "http://127.0.0.1:8001/api/v1/";
        static readonly string[] Positions = { "1L", "1R", "2L", "2R" };

        [Serializable]
        class Request
        {
            public string mode;
            public int seed;
            public string[] positions;
        }

        [Serializable]
        class DiagnosisRequest
        {
            public string session_id;
            public string position;
        }

        [Serializable]
        class ErrorResponse
        {
            public string error_code;
            public string message;
        }

        public static IEnumerator Create(string mode, int seed, Action<ScenarioSession> ready, Action<string> failed)
        {
            var payload = new Request { mode = mode, seed = seed, positions = Positions };
            return Post<ScenarioSession>("scenarios", payload, 5, session => IsValid(session, mode, seed), ready, failed);
        }

        public static IEnumerator Diagnose(ScenarioSession session, ScenarioSlot slot,
            Action<LiveDiagnosis> ready, Action<string> failed)
        {
            var payload = new DiagnosisRequest { session_id = session.session_id, position = slot.position };
            return Post<LiveDiagnosis>("diagnose", payload, 8, result => IsValid(result, session, slot), ready, failed);
        }

        static IEnumerator Post<T>(string route, object body, int timeout, Func<T, bool> isValid,
            Action<T> ready, Action<string> failed) where T : class
        {
            using (var request = UnityWebRequest.Post(ApiRoot + route, JsonUtility.ToJson(body), "application/json"))
            {
                request.timeout = timeout;
                request.redirectLimit = 0;
                UnityWebRequestAsyncOperation pending;
                try { pending = request.SendWebRequest(); }
                catch (InvalidOperationException)
                {
                    failed("无法启动本机服务请求");
                    yield break;
                }
                yield return pending;
                if (request.result != UnityWebRequest.Result.Success)
                {
                    var error = Parse<ErrorResponse>(request.downloadHandler.text);
                    failed(request.responseCode > 0
                        ? (error?.message ?? "本机服务返回错误（HTTP " + request.responseCode + "）")
                        : "本机服务连接失败或超时（127.0.0.1:8001）");
                    yield break;
                }

                var response = Parse<T>(request.downloadHandler.text);
                if (!isValid(response))
                {
                    failed("本机服务返回的数据格式有误");
                    yield break;
                }
                ready(response);
            }
        }

        static bool IsValid(LiveDiagnosis result, ScenarioSession session, ScenarioSlot slot)
        {
            if (result == null || result.status != "ok" || string.IsNullOrEmpty(result.request_id)
                || result.session_id != session.session_id || result.position != slot.position
                || result.sample_token != slot.sample_token || result.case_library_version != session.case_library_version
                || string.IsNullOrEmpty(result.model_version) || string.IsNullOrEmpty(result.preprocess_version)
                || string.IsNullOrEmpty(result.policy_version) || result.features == null || result.probs == null
                || result.sampling_rate != slot.sampling_rate || result.input_length < 1024
                || !(result.inference_ms >= 0 && !float.IsInfinity(result.inference_ms))
                || result.provenance?.dataset != slot.source_type || result.provenance.synthetic != slot.synthetic)
                return false;

            var p = result.probs;
            if (!(p.normal >= 0 && p.inner >= 0 && p.outer >= 0 && p.ball >= 0)
                || Mathf.Abs(p.normal + p.inner + p.outer + p.ball - 1) > 0.0001f)
                return false;
            float predicted;
            switch (result.label_pred)
            {
                case "normal": predicted = p.normal; break;
                case "inner": predicted = p.inner; break;
                case "outer": predicted = p.outer; break;
                case "ball": predicted = p.ball; break;
                default: return false;
            }
            return Mathf.Abs(result.confidence - predicted) <= 0.00001f
                && predicted >= Mathf.Max(p.normal, p.inner, p.outer, p.ball);
        }

        static T Parse<T>(string json) where T : class
        {
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        static bool IsValid(ScenarioSession session, string mode, int seed)
        {
            if (session?.slots == null || session.slots.Length != Positions.Length
                || string.IsNullOrEmpty(session.session_id) || string.IsNullOrEmpty(session.case_library_version)
                || session.mode != mode || session.seed != seed) return false;
            var seen = new HashSet<string>();
            var tokens = new HashSet<string>();
            foreach (var slot in session.slots)
            {
                if (slot == null || Array.IndexOf(Positions, slot.position) < 0 || !seen.Add(slot.position)
                    || string.IsNullOrEmpty(slot.sample_token) || !tokens.Add(slot.sample_token)
                    || slot.data_status != "ready" || slot.sampling_rate != 12000
                    || slot.source_type != (slot.synthetic ? "CWRU-derived" : "CWRU"))
                    return false;
            }
            return true;
        }
    }
}
