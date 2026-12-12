using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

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

    static class ScenarioClient
    {
        const string Endpoint = "http://127.0.0.1:8001/api/v1/scenarios";
        static readonly string[] Positions = { "1L", "1R", "2L", "2R" };

        [Serializable]
        class Request
        {
            public string mode;
            public int seed;
            public string[] positions;
        }

        [Serializable]
        class ErrorResponse
        {
            public string error_code;
            public string message;
        }

        public static IEnumerator Create(string mode, int seed, Action<ScenarioSession> ready, Action<string> failed)
        {
            string json = JsonUtility.ToJson(new Request { mode = mode, seed = seed, positions = Positions });
            using (var request = UnityWebRequest.Post(Endpoint, json, "application/json"))
            {
                request.timeout = 5;
                // The local service has a single endpoint and does not need redirects.
                request.redirectLimit = 0;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    var error = Parse<ErrorResponse>(request.downloadHandler.text);
                    failed(request.responseCode > 0
                        ? (error?.message ?? "场次服务返回错误（HTTP " + request.responseCode + "）")
                        : "连接本机场次服务失败或超时（127.0.0.1:8001）");
                    yield break;
                }

                var session = Parse<ScenarioSession>(request.downloadHandler.text);
                if (!IsValid(session, mode, seed))
                {
                    failed("场次服务返回的数据格式有误");
                    yield break;
                }
                ready(session);
            }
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
