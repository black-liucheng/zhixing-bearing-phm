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
        public float[] window_samples;
        public int sampling_rate;
        public LiveProvenance provenance;
    }

    [Serializable]
    public class LiveProvenance
    {
        public string dataset;
        public bool synthetic;
    }

    [Serializable]
    public class ReviewDiagnosis
    {
        public string request_id;
        public string label_pred;
        public float confidence;
        public Features features;
    }

    [Serializable]
    public class ReviewObservation
    {
        public string step;
        public string surface;
    }

    [Serializable]
    public class ReviewSignal
    {
        public string signal_version;
        public string position;
        public string inspection_id;
        public string part;
        public string source_type;
        public bool synthetic;
        public int sampling_rate;
        public int input_samples;
        public int rpm;
        public string reference_code;
        public float reference_hz;
        public float[] time_ms;
        public float[] frequency_hz;
        public int[] stft_colors;
        public int min_db;
        public float[] envelope_hz;
        public float[] envelope_amplitude;
        public float resolution_hz;
    }

    [Serializable]
    public class ReviewSection
    {
        public float roller_skew_degrees;
    }

    [Serializable]
    public class ReviewSnapshot
    {
        public PracticeState practice;
        public string inspection_id;
        public string position;
        public string sample_token;
        public string review_version;
        public string state;
        public string[] required_steps;
        public string[] steps_completed;
        public ReviewDiagnosis diagnosis;
        public ReviewObservation[] observations;
        public ReviewSection section;
        public string label_true;
        public string fault_part;
        public string evidence_kind;
        public string evidence_key;
        public string source_type;
        public string operator_finding;
        public bool operator_correct;
        public string final_finding;

        public bool Revealed => state == "truth_revealed";
        public bool HasStep(string step) => steps_completed != null && Array.IndexOf(steps_completed, step) >= 0;
    }

    static partial class ScenarioClient
    {
        internal static readonly int Port = LocalPort();
        static readonly string ApiRoot = "http://127.0.0.1:" + Port + "/api/v1/";

        static int LocalPort()
        {
            var args = Environment.GetCommandLineArgs();
            int flag = Array.IndexOf(args, "-inspection-port");
            return flag >= 0 && flag + 1 < args.Length && int.TryParse(args[flag + 1], out int value)
                && value >= 1024 && value <= 65535 ? value : 8001;
        }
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
        internal class ReviewRequest
        {
            public string session_id;
            public string position;
        }

        [Serializable]
        class StepRequest : ReviewRequest
        {
            public string inspection_id;
            public string step;
        }

        [Serializable]
        class RevealRequest : ReviewRequest
        {
            public string inspection_id;
            public string[] steps_completed;
            public string operator_finding;
        }

        [Serializable]
        class FinalizeRequest : ReviewRequest
        {
            public string inspection_id;
            public string final_finding;
        }

        [Serializable]
        class SignalRequest : ReviewRequest
        {
            public string inspection_id;
            public string part;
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

        public static IEnumerator OpenReview(ScenarioSession session, ScenarioSlot slot,
            Action<ReviewSnapshot> ready, Action<string> failed)
        {
            var payload = new ReviewRequest { session_id = session.session_id, position = slot.position };
            return PostReview("start", slot, payload, ready, failed);
        }

        public static IEnumerator RecordReviewStep(ScenarioSession session, ScenarioSlot slot, ReviewSnapshot snapshot,
            string step, Action<ReviewSnapshot> ready, Action<string> failed)
        {
            var payload = new StepRequest { session_id = session.session_id, position = slot.position,
                inspection_id = snapshot.inspection_id, step = step };
            return PostReview("step", slot, payload, ready, failed);
        }

        public static IEnumerator RevealReview(ScenarioSession session, ScenarioSlot slot, ReviewSnapshot snapshot,
            string finding, Action<ReviewSnapshot> ready, Action<string> failed)
        {
            var payload = new RevealRequest { session_id = session.session_id, position = slot.position,
                inspection_id = snapshot.inspection_id, steps_completed = snapshot.steps_completed, operator_finding = finding };
            return PostReview("reveal", slot, payload, ready, failed);
        }

        public static IEnumerator FinalizeReview(ScenarioSession session, ScenarioSlot slot, ReviewSnapshot snapshot,
            string finding, Action<ReviewSnapshot> ready, Action<string> failed)
        {
            var payload = new FinalizeRequest { session_id = session.session_id, position = slot.position,
                inspection_id = snapshot.inspection_id, final_finding = finding };
            return PostReview("finalize", slot, payload, ready, failed);
        }

        public static IEnumerator ReadReviewSignal(ScenarioSession session, ScenarioSlot slot, ReviewSnapshot snapshot,
            string part, Action<ReviewSignal> ready, Action<string> failed)
        {
            var payload = new SignalRequest { session_id = session.session_id, position = slot.position,
                inspection_id = snapshot.inspection_id, part = part };
            return Post<ReviewSignal>("review/signal", payload, 5,
                data => data != null && data.signal_version == "cwru-review-signal-v1"
                    && data.position == slot.position && data.inspection_id == snapshot.inspection_id
                    && data.part == part && data.source_type == slot.source_type && data.synthetic == slot.synthetic
                    && data.sampling_rate == slot.sampling_rate && data.reference_hz > 0
                    && data.time_ms?.Length > 1 && data.time_ms.Length <= 128
                    && data.frequency_hz?.Length > 1 && data.frequency_hz.Length <= 256
                    && data.stft_colors?.Length == data.time_ms.Length * data.frequency_hz.Length
                    && data.envelope_hz?.Length > 1 && data.envelope_hz.Length <= 512
                    && data.envelope_amplitude?.Length == data.envelope_hz.Length,
                ready, failed);
        }

        static IEnumerator PostReview(string action, ScenarioSlot slot, ReviewRequest payload,
            Action<ReviewSnapshot> ready, Action<string> failed)
        {
            return Post<ReviewSnapshot>("review/" + action, payload, 5, review =>
                review != null && review.position == slot.position && review.sample_token == slot.sample_token &&
                review.review_version == "simulated-review-v3" && !string.IsNullOrEmpty(review.inspection_id) &&
                review.diagnosis != null && review.required_steps?.Length == 8 && review.steps_completed != null &&
                Array.IndexOf(review.required_steps, "inspect_section") >= 0 &&
                (!review.HasStep("open_cover") || review.section != null &&
                    review.section.roller_skew_degrees >= 0 && review.section.roller_skew_degrees <= 45) &&
                (review.Revealed
                    ? review.evidence_kind == "simulated_label_mapping" && review.source_type == slot.source_type
                    : string.IsNullOrEmpty(review.evidence_key) && string.IsNullOrEmpty(review.label_true)),
                ready, failed);
        }

        static IEnumerator Post<T>(string route, object body, int timeout, Func<T, bool> isValid,
            Action<T> ready, Action<string> failed) where T : class
        {
            return SendJson(UnityWebRequest.Post(ApiRoot + route, JsonUtility.ToJson(body), "application/json"),
                timeout, isValid, ready, failed);
        }

        static IEnumerator SendJson<T>(UnityWebRequest request, int timeout, Func<T, bool> isValid,
            Action<T> ready, Action<string> failed) where T : class
        {
            using (request)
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
                    if (request.responseCode <= 0 || request.responseCode == 502)
                        failed("本机服务连接失败或超时，请重启检修程序。" +
                            (request.responseCode == 502 ? "（HTTP 502）" : "（端口 " + Port + "）"));
                    else
                        failed(error?.message ?? "本机服务返回错误（HTTP " + request.responseCode + "）");
                    yield break;
                }

                var response = Parse<T>(request.downloadHandler.text);
                if (!isValid(response))
                {
                    failed("本机服务返回的数据格式有误，请确认已重启本版本的场次服务");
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
