using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Networking;

namespace Zhixing.Workshop
{
    [Serializable]
    public class TrainingPolicy
    {
        public string policy_version, level, recommended_action, reason;
        public string data_quality, feature_anomaly, trend;
        public bool uncertain;
    }

    [Serializable]
    public class TrainingAction
    {
        public string action, name;
        public int hours;
    }

    [Serializable]
    public class TrainingDecision
    {
        public string session_id, position, decision_id, final_finding, action, reason;
        public bool saved;
    }

    [Serializable]
    public class TrainingOrder
    {
        public string session_id, position, decision_id, work_order_id, action, final_decision;
        public string status, deadline, created_at, policy_version;
    }

    [Serializable]
    public class WorkflowRow
    {
        public string position, sample_token, model_error, operator_error, final_error;
        public bool visited, action_correct;
        public ReviewDiagnosis diagnosis;
        public ReviewSnapshot review;
        public TrainingDecision decision;
        public TrainingOrder work_order;
        public TrainingPolicy policy;

        public bool Diagnosed => !string.IsNullOrEmpty(diagnosis?.request_id);
        public bool Finalized => !string.IsNullOrEmpty(review?.final_finding);
        public bool Decided => decision?.saved == true;
        public bool Issued => !string.IsNullOrEmpty(work_order?.work_order_id);
    }

    [Serializable]
    public class ScoreComponent
    {
        public string item;
        public int earned, maximum;
    }

    [Serializable]
    public class ProcessScore
    {
        public string score_version;
        public bool complete;
        public int elapsed_seconds, total;
        public ScoreComponent[] breakdown;
    }

    [Serializable]
    public class ModelPerformance
    {
        public int correct, evaluated;
    }

    [Serializable]
    public class WorkflowSummary
    {
        public string session_id, policy_version, summary_version;
        public WorkflowRow[] rows;
        public TrainingAction[] actions;
        public ProcessScore score;
        public ModelPerformance model;
        public WorkflowRow Find(string position) => Array.Find(rows, r => r.position == position);
        public string ActionName(string code) => Array.Find(actions, a => a.action == code)?.name ?? "—";
    }

    static partial class ScenarioClient
    {
        [Serializable]
        class DecisionRequest : ReviewRequest
        {
            public string final_finding, action, reason;
        }

        [Serializable]
        class OrderRequest : ReviewRequest
        {
            public string decision_id;
        }

        public static IEnumerator Visit(ScenarioSession session, ScenarioSlot slot,
            Action<ScenarioSlot> ready, Action<string> failed)
        {
            var payload = new ReviewRequest { session_id = session.session_id, position = slot.position };
            return Post<ScenarioSlot>("visits", payload, 5, value => value?.position == slot.position &&
                value.sample_token == slot.sample_token && value.data_status == "ready", ready, failed);
        }

        public static IEnumerator Decide(ScenarioSession session, WorkflowRow row, string action, string reason,
            Action<TrainingDecision> ready, Action<string> failed)
        {
            var payload = new DecisionRequest { session_id = session.session_id, position = row.position,
                final_finding = row.review.final_finding, action = action, reason = reason };
            return Post<TrainingDecision>("decisions", payload, 5, value => value?.saved == true &&
                value.session_id == session.session_id && value.position == row.position && value.action == action &&
                value.final_finding == payload.final_finding && !string.IsNullOrEmpty(value.decision_id), ready, failed);
        }

        public static IEnumerator Issue(ScenarioSession session, WorkflowRow row,
            Action<TrainingOrder> ready, Action<string> failed)
        {
            var payload = new OrderRequest { session_id = session.session_id, position = row.position,
                decision_id = row.decision.decision_id };
            return Post<TrainingOrder>("workorders", payload, 5, value => value?.session_id == session.session_id &&
                value.position == row.position && value.decision_id == payload.decision_id &&
                !string.IsNullOrEmpty(value.work_order_id) && DateTimeOffset.TryParse(value.created_at, out var at) &&
                DateTimeOffset.TryParse(value.deadline, out var due) && due > at, ready, failed);
        }

        public static IEnumerator Summary(ScenarioSession session, Action<WorkflowSummary> ready, Action<string> failed)
        {
            return SendJson<WorkflowSummary>(UnityWebRequest.Get(ApiRoot + "sessions/" +
                UnityWebRequest.EscapeURL(session.session_id) + "/summary"), 5,
                value => ValidSummary(value, session), ready, failed);
        }

        static bool ValidSummary(WorkflowSummary report, ScenarioSession session)
        {
            if (report?.session_id != session.session_id || report.summary_version != "inspection-summary-v1" ||
                report.policy_version != "inspection-training-v1" || report.rows?.Length != Positions.Length ||
                report.score?.score_version != "inspection-process-v1" || report.score.breakdown?.Length != 7 ||
                report.actions?.Length != 3 || report.model == null || report.model.evaluated > Positions.Length ||
                report.model.correct > report.model.evaluated || report.model.correct < 0) return false;
            var seen = new HashSet<string>();
            int sum = 0, maximum = 0;
            foreach (var part in report.score.breakdown)
            {
                if (part == null || part.earned < 0 || part.earned > part.maximum) return false;
                sum += part.earned;
                maximum += part.maximum;
            }
            if (sum != report.score.total || maximum != 100) return false;
            foreach (var option in report.actions)
                if (option == null || string.IsNullOrEmpty(option.name) || option.hours <= 0 ||
                    string.IsNullOrEmpty(option.action)) return false;
            foreach (var row in report.rows)
            {
                if (row == null || !seen.Add(row.position) || session.FindSlot(row.position) == null ||
                    session.FindSlot(row.position).sample_token != row.sample_token) return false;
                if (row.review?.Revealed == true)
                {
                    if (!row.Diagnosed || row.review.position != row.position ||
                        row.review.sample_token != row.sample_token || string.IsNullOrEmpty(row.review.label_true) ||
                        row.review.diagnosis?.request_id != row.diagnosis.request_id) return false;
                }
                else if (!string.IsNullOrEmpty(row.review?.label_true) || !string.IsNullOrEmpty(row.model_error) ||
                    row.Finalized || row.Decided || row.Issued) return false;
                if (row.Finalized && (row.policy?.policy_version != report.policy_version || row.diagnosis.features == null))
                    return false;
                if (row.Decided && (!row.Finalized || row.decision.position != row.position ||
                    row.decision.session_id != session.session_id || row.decision.final_finding != row.review.final_finding))
                    return false;
                if (row.Issued && (!row.Decided || row.work_order.position != row.position ||
                    row.work_order.session_id != session.session_id || row.work_order.decision_id != row.decision.decision_id))
                    return false;
            }
            return true;
        }
    }
}
