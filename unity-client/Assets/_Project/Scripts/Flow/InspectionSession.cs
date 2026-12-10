using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Zhixing.Data;

namespace Zhixing.Flow
{
    [RequireComponent(typeof(BogieController))]
    public sealed class InspectionSession : MonoBehaviour
    {
        public enum Phase { Briefing, Inspection, Complete }

        public static readonly string[] Positions = { "1L", "1R", "2L", "2R" };
        public static readonly string[] Levels = { "normal", "attention", "warning", "severe" };
        public static readonly string[] Actions = { "继续监测", "复测", "计划修", "立即扣修" };
        public static readonly string[] Deadlines = { "不设时限", "7 天内", "48 小时内", "立即" };
        static readonly string[] ActionIds = { "continue", "recheck", "plan", "immediate" };
        static readonly string[] DeadlineIds = { "none", "7d", "48h", "now" };

        public sealed class AxleReview
        {
            public CaseData Result { get; internal set; }
            public int Action { get; internal set; } = -1;
            public int Deadline { get; internal set; } = -1;
            public string OrderPosition { get; internal set; }
            public string Finding { get; internal set; }
            internal readonly HashSet<string> Inspected = new HashSet<string>();
            public string Feedback { get; internal set; }
            public bool HasOrderFields => Deadline >= 0 && OrderPosition != null;
            public bool Done => Result != null && Action >= 0 && HasOrderFields;
            public SubmittedOrder Order { get; internal set; }
            public Weights Score { get; internal set; }
        }

        [Serializable]
        public sealed class SubmittedOrder
        {
            public string id, batch_id, position, action, deadline, owner, status;
            public OrderEvidence evidence;
            public WorkOrderSuggestion suggestion;
        }

        [Serializable]
        public sealed class OrderEvidence
        {
            public string label_pred, level, source;
            public float confidence;
            public bool synthetic;
        }

        [Serializable]
        public sealed class WorkOrderSuggestion
        {
            public string action, deadline;
        }

        [Serializable]
        public sealed class Weights
        {
            public float diagnosis, disposition, workorder, time;
            public float Total => diagnosis + disposition + workorder + time;
        }

        [Serializable]
        sealed class Grade
        {
            public int min;
            public string grade;
        }

        [Serializable]
        sealed class ScoreConfig
        {
            public int time_limit_sec;
            public Weights weights;
            public Grade[] grades;
            public LevelValues expected_action, expected_deadline, responsibility;
            public ScoringRules scoring;
        }

        [Serializable] sealed class DiagnosisRule { public float credit; }
        [Serializable] sealed class DispositionRule { public float match; }
        [Serializable] sealed class WorkorderRule { public float both_match; }
        [Serializable] sealed class TimeBand { public int max_sec; public float credit; }

        [Serializable]
        sealed class ScoringRules
        {
            public DiagnosisRule diagnosis;
            public DispositionRule disposition;
            public WorkorderRule workorder;
            public TimeBand[] time;
        }

        [Serializable]
        sealed class LevelValues
        {
            public string normal, attention, warning, severe;
            public string For(string level)
            {
                switch (level)
                {
                    case "normal": return normal;
                    case "attention": return attention;
                    case "warning": return warning;
                    case "severe": return severe;
                    default: return null;
                }
            }
        }

        [Serializable]
        sealed class ScenarioFile
        {
            public Scenario scenario;
        }

        [Serializable]
        sealed class Scenario
        {
            public string title;
            public Binding[] bindings;
            public Evidence[] evidence;
            public string debrief;
        }

        [Serializable]
        sealed class Binding
        {
            public string position;
            public string case_id;
        }

        [Serializable]
        sealed class Evidence
        {
            public string case_id;
            public string source;
            public bool synthetic;
        }

        [Serializable]
        internal sealed class Clue
        {
            public string part;
            public string mark;
            public int mark_count;
            public string observation;
        }

        [Serializable]
        sealed class CaseClues
        {
            public string case_id;
            public Clue[] clues;
        }

        [Serializable]
        sealed class ClueFile
        {
            public CaseClues[] cases;
        }

        readonly Dictionary<string, AxleReview> _reviews = new Dictionary<string, AxleReview>();
        readonly Dictionary<string, AxleReview> _caseReviews = new Dictionary<string, AxleReview>();
        readonly Dictionary<string, CaseData> _defaults = new Dictionary<string, CaseData>();
        readonly List<string> _order = new List<string>();
        readonly Dictionary<string, Clue[]> _clues = new Dictionary<string, Clue[]>();
        CaseData _pending;
        Scenario _scenario;
        ScoreConfig _config;
        float _started;

        public BogieController Bogie { get; private set; }
        public Phase CurrentPhase { get; private set; }
        public string Error { get; private set; }
        public IReadOnlyList<string> OrderedPositions => _order;
        public string Title => _scenario?.title ?? "四箱巡检";
        public string Debrief => _scenario.debrief;
        public AxleReview Current => ReviewFor(Bogie.CurrentCase?.position);
        public CaseData Result => Current?.Result;
        public bool IsDiagnosing => _pending != null;
        public int CompletedCount
        {
            get
            {
                int count = 0;
                foreach (string position in _order)
                    if (MainBoxComplete(position)) count++;
                return count;
            }
        }
        public bool CanSubmit => CurrentPhase == Phase.Inspection && !IsDiagnosing &&
                                 _order.Count == Positions.Length && CompletedCount == _order.Count;

        public float Duration { get; private set; }
        public Weights Points { get; private set; }
        public Weights MaxPoints => _config.weights;
        public string Rating { get; private set; }
        public string TimeFeedback { get; private set; }
        public string BatchId { get; private set; }
        public float Total => Points?.Total ?? 0f;
        public float Elapsed => CurrentPhase == Phase.Briefing ? 0 :
            CurrentPhase == Phase.Complete ? Duration : Time.unscaledTime - _started;

        void Awake()
        {
            Bogie = GetComponent<BogieController>();
            if (Bogie.loader == null) Bogie.loader = GetComponent<CaseLoader>();
            try
            {
                _scenario = Read<ScenarioFile>("scenario.json")?.scenario;
                LoadBindings();
                foreach (var item in Read<ClueFile>("inspection_clues.json").cases)
                    _clues.Add(item.case_id, item.clues);
            }
            catch (Exception ex)
            {
                Error = "场次配置不可用。请检查 scenario.json、inspection_clues.json 和随包案例。";
                Debug.LogError(ex);
                return;
            }

            try
            {
                _config = Read<ScoreConfig>("score.json");
                if (_config == null || _config.weights == null || _config.grades == null ||
                    _config.grades.Length == 0 || _config.time_limit_sec <= 0 ||
                    _config.scoring?.diagnosis == null || _config.scoring.disposition == null ||
                    _config.scoring.workorder == null || _config.scoring.time == null ||
                    _config.scoring.time.Length == 0)
                    throw new InvalidDataException("评分配置不完整");
                foreach (string level in Levels)
                    if (Array.IndexOf(ActionIds, _config.expected_action?.For(level)) < 0 ||
                        Array.IndexOf(DeadlineIds, _config.expected_deadline?.For(level)) < 0 ||
                        string.IsNullOrEmpty(_config.responsibility?.For(level)))
                        throw new InvalidDataException("缺少等级处置、时限或岗位：" + level);
            }
            catch (Exception ex)
            {
                Error = "无法读取 score.json。请检查离线包。";
                Debug.LogError(ex);
            }
        }

        static T Read<T>(string name)
        {
            return JsonUtility.FromJson<T>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, name)));
        }

        void LoadBindings()
        {
            if (_scenario?.bindings == null || _scenario.bindings.Length != Positions.Length || Bogie.loader == null)
                throw new InvalidDataException("场次须提供四个轴箱绑定和案例读取器");
            foreach (var binding in _scenario.bindings)
            {
                if (binding == null || Array.IndexOf(Positions, binding.position) < 0 ||
                    string.IsNullOrWhiteSpace(binding.case_id) || _defaults.ContainsKey(binding.position))
                    throw new InvalidDataException("场次包含无效或重复的轴箱绑定");
                var data = Bogie.loader.Find(binding.case_id);
                if (!IsUsable(data) || data.position != binding.position)
                    throw new InvalidDataException("案例与轴箱位置不匹配或证据不完整：" + binding.case_id);
                _order.Add(binding.position);
                _defaults.Add(binding.position, data);
                var review = new AxleReview();
                _reviews.Add(binding.position, review);
                _caseReviews.Add(data.case_id, review);
            }
            Bogie.ScenarioCases = _defaults;
        }

        static bool IsUsable(CaseData data)
        {
            return data?.workorder != null && data.probs != null && data.images != null &&
                   Array.IndexOf(Levels, data.level) >= 0;
        }

        void OnEnable() => Bogie.DiagnosisCompleted += OnDiagnosisCompleted;
        void OnDisable() => Bogie.DiagnosisCompleted -= OnDiagnosisCompleted;

        public AxleReview ReviewFor(string position)
        {
            return position != null && _reviews.TryGetValue(position, out var review) ? review : null;
        }

        Evidence EvidenceFor(CaseData data) => _scenario?.evidence == null ? null :
            Array.Find(_scenario.evidence, record => record?.case_id == data.case_id);

        public string SourceFor(CaseData data) => EvidenceFor(data)?.source ?? "离线案例 " + data.case_id;
        public bool IsMainCase(CaseData data) => data != null && _defaults.TryGetValue(data.position, out var main)
            && main.case_id == data.case_id;
        public bool MainBoxComplete(string position)
        {
            var bound = _defaults[position];
            var review = _caseReviews[bound.case_id];
            return review.Done && DiagnosisMatches(review, bound);
        }

        static bool DiagnosisMatches(AxleReview review, CaseData bound) =>
            review.Result?.case_id == bound.case_id && review.Result.position == bound.position;
        public string ReferenceAction(string level) => Display(ActionIds, Actions, _config.expected_action.For(level));
        public string ReferenceDeadline(string level) => Display(DeadlineIds, Deadlines, _config.expected_deadline.For(level));

        static string Display(string[] ids, string[] labels, string id)
        {
            int index = Array.IndexOf(ids, id);
            return index < 0 ? "未填写" : labels[index];
        }

        public void Begin()
        {
            if (Error != null || CurrentPhase != Phase.Briefing) return;
            _started = Time.unscaledTime;
            BatchId = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
            CurrentPhase = Phase.Inspection;
            Bogie.SelectBox(_order[0]);
        }

        public void Select(string position)
        {
            if (CurrentPhase != Phase.Briefing && _reviews.ContainsKey(position))
                Bogie.SelectBox(position);
        }

        public void Diagnose()
        {
            var data = Bogie.CurrentCase;
            if (CurrentPhase != Phase.Inspection || IsDiagnosing || Bogie.IsRunning ||
                !IsUsable(data) || ReviewFor(data.position)?.Result != null)
                return;
            _pending = data;
            Bogie.RunDiagnosis();
        }

        public void SelectCase(CaseData data)
        {
            if (CurrentPhase != Phase.Inspection || !IsUsable(data) || data == Bogie.CurrentCase ||
                data.position != Bogie.CurrentCase?.position || data.position == _pending?.position)
                return;
            if (!_caseReviews.TryGetValue(data.case_id, out var review))
                _caseReviews.Add(data.case_id, review = new AxleReview());
            _reviews[data.position] = review;
            Bogie.SelectCase(data);
        }

        void OnDiagnosisCompleted(CaseData data)
        {
            if (CurrentPhase != Phase.Inspection || _pending != data) return;
            _reviews[data.position].Result = data;
            _pending = null;
        }

        public void ChooseAction(int choice)
        {
            var review = Current;
            if (CurrentPhase == Phase.Inspection && review?.Result != null && choice >= 0 && choice < Actions.Length)
                review.Action = choice;
        }

        public void ChooseDeadline(int choice)
        {
            var review = Current;
            if (CurrentPhase == Phase.Inspection && review?.Result != null && choice >= 0 && choice < Deadlines.Length)
                review.Deadline = choice;
        }

        public void ChooseOrderPosition(string position)
        {
            var review = Current;
            if (CurrentPhase == Phase.Inspection && review?.Result != null && Array.IndexOf(Positions, position) >= 0)
                review.OrderPosition = position;
        }

        public void RecordFinding(string label)
        {
            var review = Current;
            if (CurrentPhase != Phase.Inspection || review == null || review.Inspected.Count == 0) return;
            switch (label)
            {
                case "outer":
                case "inner":
                case "ball":
                    if (review.Inspected.Contains(label)) review.Finding = label;
                    break;
                case "normal":
                case "uncertain":
                    review.Finding = label;
                    break;
            }
        }

        internal void InspectPart(string part)
        {
            var review = Current;
            if (CurrentPhase != Phase.Inspection || review?.Result == null ||
                (part != "outer" && part != "inner" && part != "ball"))
                return;
            review.Inspected.Add(part);
        }

        internal Clue ObservationFor(string part)
        {
            var review = Current;
            if (review?.Result == null || !review.Inspected.Contains(part)) return null;
            if (!_clues.TryGetValue(review.Result.case_id, out var choices))
                return new Clue { observation = "此案例未配置模拟拆检记录。" };
            return Array.Find(choices, item => item.part == part) ??
                   new Clue { observation = "目视未见明显损伤，记录为暂无明显线索。" };
        }

        public void Submit()
        {
            if (!CanSubmit) return;
            Duration = Elapsed;
            ScoreRound();
            CurrentPhase = Phase.Complete;
            Bogie.ApplyCases();
            Bogie.SelectBox(_order[0]);
        }

        void ScoreRound()
        {
            var weights = _config.weights;
            Points = new Weights();
            foreach (string position in _order)
            {
                var bound = _defaults[position];
                var review = _caseReviews[bound.case_id];
                _reviews[position] = review;
                string expectedAction = _config.expected_action.For(bound.level);
                string expectedDeadline = _config.expected_deadline.For(bound.level);
                string action = review.Action >= 0 ? ActionIds[review.Action] : null;
                string deadline = review.Deadline >= 0 ? DeadlineIds[review.Deadline] : null;
                if (review.HasOrderFields)
                    review.Order = CreateOrder(review, bound, action, deadline, expectedAction, expectedDeadline);

                bool diagnosed = DiagnosisMatches(review, bound);
                bool actionMatches = action == expectedAction;
                bool positionMatches = review.Order?.position == position;
                bool deadlineMatches = review.Order?.deadline == expectedDeadline;
                var score = new Weights
                {
                    diagnosis = diagnosed ? weights.diagnosis * _config.scoring.diagnosis.credit / _order.Count : 0f,
                    disposition = actionMatches ? weights.disposition * _config.scoring.disposition.match / _order.Count : 0f,
                    workorder = positionMatches && deadlineMatches ?
                        weights.workorder * _config.scoring.workorder.both_match / _order.Count : 0f
                };
                review.Score = score;
                Points.diagnosis += score.diagnosis;
                Points.disposition += score.disposition;
                Points.workorder += score.workorder;

                var notes = new List<string>();
                if (!diagnosed)
                    notes.Add($"诊断 −{weights.diagnosis / _order.Count:0.#}  该箱诊断结果缺失或案例不符");
                if (!actionMatches)
                    notes.Add($"处置 −{weights.disposition / _order.Count:0.#}  选了{Display(ActionIds, Actions, action)}，参考{ReferenceAction(bound.level)}");
                if (!positionMatches || !deadlineMatches)
                {
                    var positionNote = positionMatches ? "" : $"部位填了{review.OrderPosition ?? "未填写"}，应为{position}";
                    var deadlineNote = deadlineMatches ? "" : $"时限选了{Display(DeadlineIds, Deadlines, deadline)}，参考{ReferenceDeadline(bound.level)}";
                    string separator = !positionMatches && !deadlineMatches ? " · " : "";
                    notes.Add($"工单 −{weights.workorder / _order.Count:0.#}  {positionNote}{separator}{deadlineNote}");
                }
                review.Feedback = notes.Count == 0 ? "本箱各项满分" : string.Join("\n", notes);
            }
            int seconds = Mathf.FloorToInt(Duration);
            foreach (var band in _config.scoring.time)
            {
                if (band.max_sec > 0 && seconds > band.max_sec) continue;
                Points.time = weights.time * band.credit;
                break;
            }
            float timeDeduction = weights.time - Points.time;
            TimeFeedback = timeDeduction == 0 ? $"{seconds} 秒内完成" :
                $"用时 {seconds} 秒，扣 {timeDeduction:0.#} 分";
            Rating = "—";
            int best = int.MinValue;
            foreach (var grade in _config.grades)
            {
                if (Total < grade.min || grade.min <= best) continue;
                best = grade.min;
                Rating = grade.grade;
            }
        }

        SubmittedOrder CreateOrder(AxleReview review, CaseData bound, string action, string deadline,
            string expectedAction, string expectedDeadline)
        {
            var result = review.Result;
            return new SubmittedOrder
            {
                id = "WO-" + BatchId + "-" + bound.position,
                batch_id = BatchId,
                position = review.OrderPosition,
                action = action,
                deadline = deadline,
                owner = _config.responsibility.For(bound.level),
                status = bound.level == "normal" && action == "continue" ? "closed" : "open",
                evidence = result == null ? null : new OrderEvidence
                {
                    label_pred = result.label_pred,
                    confidence = result.confidence,
                    level = result.level,
                    source = SourceFor(result),
                    synthetic = EvidenceFor(result)?.synthetic == true
                },
                suggestion = new WorkOrderSuggestion { action = expectedAction, deadline = expectedDeadline }
            };
        }

        public void Restart()
        {
            if (CurrentPhase != Phase.Complete) return;
            _caseReviews.Clear();
            foreach (string position in _order)
            {
                var review = new AxleReview();
                _reviews[position] = review;
                _caseReviews.Add(_defaults[position].case_id, review);
            }
            _pending = null;
            Duration = _started = 0;
            Points = null;
            Rating = TimeFeedback = BatchId = null;
            CurrentPhase = Phase.Briefing;
            Bogie.ApplyCases();
            Bogie.SelectBox(_order[0]);
        }
    }
}
