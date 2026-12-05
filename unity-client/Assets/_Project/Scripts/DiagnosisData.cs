// 诊断数据结构：与 cases.json 一一对应。
// 归属：刘晨。改字段必须同步改 cases.json 和 contract/schema.md，并在群里公告。
// 放在 Assets/_Project/Scripts/Data/ 下。

using System;
using System.Globalization;

namespace Zhixing.Data
{
    [Serializable]
    public class Probs
    {
        public float normal;
        public float inner;
        public float outer;
        public float ball;
    }

    [Serializable]
    public class Features
    {
        public float rms;
        public float kurtosis;
        public float bpfo_amp;
    }

    [Serializable]
    public class WorkOrder
    {
        public string id;
        public string position;
        public string action;
        public string deadline;
        public string status;
    }

    [Serializable]
    public class Images
    {
        public string wave;
        public string cwt;
        public string envelope;
    }

    [Serializable]
    public class CaseProvenance
    {
        public string dataset;
        public int record;
        public bool synthetic;
        public string description;
    }

    [Serializable]
    public class CaseData
    {
        public string case_id;
        public string position;
        public string label_true;
        public string label_pred;
        public float confidence;
        public Probs probs;
        public Features features;
        public CaseProvenance provenance;
        public string level;
        public string reason;
        public WorkOrder workorder;
        public Images images;

        // 下面三个是给 UI 直接用的中文，避免每个面板各写一遍 switch
        public string PredCN { get { return LabelCN.Of(label_pred); } }
        public string TrueCN { get { return LabelCN.Of(label_true); } }
        public string LevelCN { get { return LabelCN.LevelOf(level); } }
        public string ConfidenceText { get { return (confidence * 100f).ToString("F2", CultureInfo.InvariantCulture) + "%"; } }
        public string SourceCN
        {
            get
            {
                if (provenance == null) return "来源未记录";
                return provenance.synthetic ? "基于 CWRU 的加噪演示样本" : "CWRU 原始记录窗口";
            }
        }

        public float ProbOf(string key)
        {
            if (probs == null) return 0f;
            switch (key)
            {
                case "normal": return probs.normal;
                case "inner": return probs.inner;
                case "outer": return probs.outer;
                case "ball": return probs.ball;
                default: return 0f;
            }
        }
    }

    [Serializable]
    public class CaseBinding
    {
        public string position;
        public string case_id;
    }

    [Serializable]
    public class CaseScenario
    {
        public string id;
        public string name;
        public CaseBinding[] bindings;
    }

    [Serializable]
    public class CaseList
    {
        public string generated_at;
        public CaseScenario scenario;
        public CaseData[] cases;
    }

    public static class LabelCN
    {
        public static string Of(string key)
        {
            switch (key)
            {
                case "normal": return "正常";
                case "inner": return "内圈";
                case "outer": return "外圈";
                case "ball": return "滚动体";
                default: return key;
            }
        }

        public static string LevelOf(string level)
        {
            switch (level)
            {
                case "normal": return "正常";
                case "attention": return "关注";
                case "warning": return "预警";
                case "severe": return "严重";
                default: return level;
            }
        }
    }
}
