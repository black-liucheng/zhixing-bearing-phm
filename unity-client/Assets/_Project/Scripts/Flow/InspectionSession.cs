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
        public static readonly string[] Actions = { "继续监测", "安排复测", "专项检查", "立即扣修" };
        public static readonly string[] Deadlines = { "按计划", "7 天内", "48 小时内", "立即" };

        public sealed class AxleReview
        {
            public CaseData Result { get; internal set; }
            public int Action { get; internal set; } = -1;
            public int Deadline { get; internal set; } = -1;
            public string Finding { get; internal set; }
            internal readonly HashSet<string> Inspected = new HashSet<string>();
            public string Feedback { get; internal set; }
            public bool Done => Result != null && Action >= 0 && Deadline >= 0;
            public WorkOrder Order => Done ? Result.workorder : null;
            public int Reference => Result == null ? -1 : Array.IndexOf(Levels, Result.level);
        }

        [Serializable]
        public sealed class Weights
        {
            public int diagnosis, early_warning, workorder, time;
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
        public string Debrief => _defaults.TryGetValue("2L", out var primary) &&
            ReviewFor("2L")?.Result == primary ? _scenario.debrief :
            "本局 2L 使用了备用案例。点击该行复看这一案例的证据与真值。";
        public AxleReview Current => ReviewFor(Bogie.CurrentCase?.position);
        public CaseData Result => Current?.Result;
        public bool IsDiagnosing => _pending != null;
        public int CompletedCount
        {
            get
            {
                int count = 0;
                foreach (var review in _reviews.Values)
                    if (review.Done) count++;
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
        public int Total => Points.diagnosis + Points.early_warning + Points.workorder + Points.time;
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
                    _config.grades.Length == 0 || _config.time_limit_sec <= 0)
                    throw new InvalidDataException("评分配置不完整");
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
                _reviews.Add(binding.position, new AxleReview());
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

        public string SourceFor(CaseData data)
        {
            if (_scenario?.evidence != null)
                foreach (var record in _scenario.evidence)
                    if (record?.case_id == data.case_id) return record.source;
            return "离线案例 " + data.case_id;
        }

        public void Begin()
        {
            if (Error != null || CurrentPhase != Phase.Briefing) return;
            _started = Time.unscaledTime;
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
            _reviews[data.position] = new AxleReview();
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
            Bogie.SelectBox("2L");
        }

        void ScoreRound()
        {
            // 现有 score.json 的权重与评级。四箱提交时，诊断项按证据是否齐全计分。
            float warningCredit = 0;
            int matchedFields = 0;
            foreach (string position in _order)
            {
                var review = _reviews[position];
                int expected = review.Reference;
                int distance = Math.Abs(expected - review.Action);
                warningCredit += distance == 0 ? 1 : distance == 1 ? 0.5f : 0;
                bool positionMatches = review.Order.position == position;
                if (positionMatches) matchedFields++;
                if (review.Action == expected) matchedFields++;
                if (review.Deadline == expected) matchedFields++;

                var notes = new List<string>();
                if (!positionMatches) notes.Add("工单部位与轴箱不一致");
                if (distance > 0)
                    notes.Add((review.Action > expected ? "处置偏重" : "处置偏轻") + "，参考为" + Actions[expected]);
                if (review.Deadline != expected) notes.Add("时限应为" + Deadlines[expected]);
                review.Feedback = notes.Count == 0 ? "处置和时限符合参考" : string.Join("；", notes);
            }
            var weights = _config.weights;
            int overtime = Mathf.CeilToInt(Mathf.Max(0, Duration - _config.time_limit_sec) / 30f);
            int timeDeduction = Mathf.Min(weights.time, 5 * overtime);
            Points = new Weights
            {
                diagnosis = weights.diagnosis,
                early_warning = Mathf.RoundToInt(weights.early_warning * warningCredit / _order.Count),
                workorder = Mathf.RoundToInt(weights.workorder * matchedFields / (3f * _order.Count)),
                time = weights.time - timeDeduction
            };
            TimeFeedback = timeDeduction == 0 ? "用时未扣分" : $"用时超出 {_config.time_limit_sec} 秒，扣 {timeDeduction} 分";
            Rating = "—";
            int best = int.MinValue;
            foreach (var grade in _config.grades)
            {
                if (Total < grade.min || grade.min <= best) continue;
                best = grade.min;
                Rating = grade.grade;
            }
        }

        public void Restart()
        {
            if (CurrentPhase != Phase.Complete) return;
            foreach (string position in _order)
                _reviews[position] = new AxleReview();
            _pending = null;
            Duration = _started = 0;
            Points = null;
            Rating = TimeFeedback = null;
            CurrentPhase = Phase.Briefing;
            Bogie.ApplyCases();
            Bogie.SelectBox(_order[0]);
        }
    }
}
