using System;
using System.IO;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Model;

namespace Zhixing.Flow
{
    [RequireComponent(typeof(BogieController))]
    public sealed class InspectionSession : MonoBehaviour
    {
        public enum Phase { Briefing, Inspection, Diagnosis, Decision, Complete }

        public static readonly string[] Positions = { "1L", "1R", "2L", "2R" };
        public static readonly string[] Levels = { "normal", "attention", "warning", "severe" };
        public static readonly string[] Actions = { "继续监测", "安排复测", "专项检查", "立即扣修" };
        public static readonly string[] Deadlines = { "按计划", "7 天内", "48 小时内", "立即" };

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

        public BogieController Bogie { get; private set; }
        public Phase CurrentPhase { get; private set; }
        public CaseData Result { get; private set; }
        public string Error { get; private set; }
        public int Action { get; private set; } = -1;
        public int Deadline { get; private set; } = -1;
        public float Duration { get; private set; }
        public Weights Points { get; private set; }
        public Weights MaxPoints => _config.weights;
        public string Rating { get; private set; }
        public int Total => Points.diagnosis + Points.early_warning + Points.workorder + Points.time;
        public float Elapsed => CurrentPhase == Phase.Briefing ? 0 :
            CurrentPhase == Phase.Complete ? Duration : Time.unscaledTime - _started;
        public string Target => "2R";

        ScoreConfig _config;
        float _started;

        void Awake()
        {
            Bogie = GetComponent<BogieController>();
            Bogie.KeepFirstCasePerPosition = true;
            try
            {
                string json = File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "score.json"));
                _config = JsonUtility.FromJson<ScoreConfig>(json);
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

        void OnEnable()
        {
            Bogie.SelectionChanged += OnSelectionChanged;
            Bogie.DiagnosisCompleted += OnDiagnosisCompleted;
        }

        void OnDisable()
        {
            Bogie.SelectionChanged -= OnSelectionChanged;
            Bogie.DiagnosisCompleted -= OnDiagnosisCompleted;
        }

        public void Begin()
        {
            if (Error != null || CurrentPhase != Phase.Briefing) return;
            foreach (string position in Positions)
            {
                var data = Bogie.FindCaseByPosition(position);
                if (data != null && data.workorder != null && data.probs != null &&
                    Array.IndexOf(Levels, data.level) >= 0)
                    continue;
                Error = "轴箱 " + position + " 的案例缺失或不完整。请检查 cases.json。";
                return;
            }
            _started = Time.unscaledTime;
            CurrentPhase = Phase.Inspection;
            Bogie.SelectDefault();
        }

        public void Select(string position)
        {
            if (CurrentPhase == Phase.Inspection || CurrentPhase == Phase.Decision)
                Bogie.SelectBox(position);
        }

        public void Diagnose()
        {
            if (CurrentPhase != Phase.Inspection || Bogie.CurrentCase == null) return;
            CurrentPhase = Phase.Diagnosis;
            Bogie.RunDiagnosis();
        }

        public void SelectCase(CaseData data)
        {
            if (CurrentPhase == Phase.Inspection) Bogie.SelectCase(data);
        }

        void OnSelectionChanged(AxleBoxPart box, CaseData data)
        {
            if (CurrentPhase == Phase.Decision && data != Result)
            {
                Result = null;
                Action = Deadline = -1;
                CurrentPhase = Phase.Inspection;
            }
        }

        void OnDiagnosisCompleted(CaseData data)
        {
            if (CurrentPhase != Phase.Diagnosis) return;
            Result = data;
            CurrentPhase = Phase.Decision;
        }

        public void ChooseAction(int choice)
        {
            if (CurrentPhase == Phase.Decision && choice >= 0 && choice < Actions.Length)
                Action = choice;
        }

        public void ChooseDeadline(int choice)
        {
            if (CurrentPhase == Phase.Decision && choice >= 0 && choice < Deadlines.Length)
                Deadline = choice;
        }

        public void Submit()
        {
            if (CurrentPhase != Phase.Decision || Action < 0 || Deadline < 0) return;
            Duration = Elapsed;

            var weights = _config.weights;
            int expected = Array.IndexOf(Levels, Result.level);
            int distance = Math.Abs(expected - Action);
            bool target = Result.position == Target;
            int fields = (target ? 1 : 0) + (Action == expected ? 1 : 0) + (Deadline == expected ? 1 : 0);
            int overtime = Mathf.CeilToInt(Mathf.Max(0, Duration - _config.time_limit_sec) / 30f);
            Points = new Weights
            {
                diagnosis = target && Result.label_true == Result.label_pred ? weights.diagnosis : 0,
                early_warning = distance == 0 ? weights.early_warning :
                    distance == 1 ? Mathf.RoundToInt(weights.early_warning / 2f) : 0,
                workorder = Mathf.RoundToInt(weights.workorder * fields / 3f),
                time = Mathf.Max(0, weights.time - 5 * overtime)
            };
            Rating = "—";
            int best = int.MinValue;
            foreach (var grade in _config.grades)
            {
                if (Total < grade.min || grade.min <= best) continue;
                best = grade.min;
                Rating = grade.grade;
            }
            CurrentPhase = Phase.Complete;
        }

        public void Restart()
        {
            if (CurrentPhase != Phase.Complete) return;
            Duration = 0;
            Result = null;
            Points = null;
            Action = Deadline = -1;
            CurrentPhase = Phase.Briefing;
            Bogie.ApplyCases();
            Bogie.SelectDefault();
        }
    }
}
