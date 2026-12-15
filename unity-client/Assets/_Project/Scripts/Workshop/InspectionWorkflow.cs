using System;
using System.Collections;
using UnityEngine;
using Zhixing.Data;

namespace Zhixing.Workshop
{
    public sealed class InspectionWorkflow : MonoBehaviour
    {
        public WorkflowSummary Summary { get; private set; }
        public bool IsBusy { get; private set; }
        public string Error { get; private set; }
        public WorkflowRow Current => position == null ? null : Summary?.Find(position);
        ScenarioSession session;
        string position, reason;
        int choice;
        internal bool Radar;
        Texture2D radarPlot;
        ScoreComponent[] plotted;

        void ClearPlot()
        {
            if (radarPlot != null) Destroy(radarPlot);
            radarPlot = null;
            plotted = null;
        }

        void OnDestroy() => ClearPlot();
        Vector2 reasonScroll;
        GUIStyle label, input;

        public void Open(ScenarioSession active, string target)
        {
            Close();
            session = active;
            Select(target);
            Refresh();
        }

        public void Close()
        {
            StopAllCoroutines();
            IsBusy = false;
            Error = null;
            Summary = null;
            Radar = false;
            ClearPlot();
            session = null;
            Select(null);
        }

        public void Select(string target)
        {
            position = target;
            choice = -1;
            reason = "";
            reasonScroll = Vector2.zero;
        }

        public void Refresh()
        {
            if (session != null && !IsBusy) StartCoroutine(Sync(null));
        }

        public void Decide(string action, string explanation)
        {
            var row = Current;
            if (IsBusy || row?.Finalized != true || row.Decided || string.IsNullOrWhiteSpace(explanation)) return;
            StartCoroutine(Sync(ScenarioClient.Decide(session, row, action, explanation, _ => { }, Fail)));
        }

        public void Issue()
        {
            var row = Current;
            if (IsBusy || row?.Decided != true || row.Issued) return;
            StartCoroutine(Sync(ScenarioClient.Issue(session, row, _ => { }, Fail)));
        }

        void Fail(string message) => Error = message;

        IEnumerator Sync(IEnumerator change)
        {
            IsBusy = true;
            Error = null;
            if (change != null) yield return change;
            // Read the server record after a lost response or a duplicate request as well.
            yield return ScenarioClient.Summary(session, report => Summary = report, Fail);
            IsBusy = false;
        }

        static readonly Color Ink = new Color32(235, 245, 248, 255);
        static readonly Color Muted = new Color32(163, 190, 201, 255);
        static readonly Color Teal = new Color32(96, 224, 205, 255);
        static readonly Color Gold = new Color32(255, 196, 105, 255);
        static readonly Color Tile = new Color32(23, 68, 72, 255);
        static readonly Color Border = new Color32(58, 98, 103, 255);
        static readonly Color Highlight = new Color32(31, 73, 75, 255);

        public void Draw(GUIStyle line, float width, Action close)
        {
            if (label == null)
            {
                label = new GUIStyle(line) { fixedHeight = 0, clipping = TextClipping.Clip,
                    padding = new RectOffset(), richText = false };
                input = new GUIStyle(GUI.skin.textField) { font = line.font, fontSize = 15,
                    alignment = TextAnchor.MiddleLeft, padding = new RectOffset(8, 8, 2, 2), richText = false };
            }
            var row = Current;
            bool overview = position == null;
            Text(0, 0, 340, 35, overview ? "四轴箱检修复盘" : position + "   /   处置与工单", 22, Ink);
            Text(width - 420, 2, 420, 31, "教学仿真     ·     本局种子  " + session.seed, 14, Muted, true);
            Fill(0, 42, width, 1, Border);
            if (Summary != null)
            {
                if (overview) Overview(width);
                else if (row != null && row.Finalized) Detail(width, row);
                else Text(16, 115, width - 32, 50, NextStep(row), 18, Gold);
            }
            Fill(0, 439, width, 1, Border);
            if (Button(0, 453, 166, 37, "返回   [Esc]")) close();
            else if (Button(width - 158, 453, 158, 37, "刷新记录")) Refresh();
            else if (!overview && Button(176, 453, 158, 37, "四轴箱复盘", true)) Select(null);
            float left = overview ? 184 : 348;
            Text(left, 451, width - left - 168, 40, IsBusy ? "正在同步记录…" : Error ??
                (overview ? Radar?"查看四箱明细可查处置依据":"点选轴箱行查看详情与处置依据" : ""), 13, Error == null ? Muted : Gold);
        }

        void Overview(float w)
        {
            var report = Summary;
            var score = report.score;
            Fill(0, 55, w, 68, Tile);
            Text(15, 60, 110, 24, score.complete ? "玩家总分" : "当前得分", 14, Muted);
            Text(14, 78, 133, 41, score.total + " / 100", 25, Teal);
            Text(170, 60, 300, 24, "AI 初诊命中  ·  仅统计已揭示轴箱", 14, Muted);
            Text(170, 81, 290, 36, report.model.correct + " / " + report.model.evaluated + "    不计入玩家分", 17, Ink);
            int count = Array.FindAll(report.rows, r => r.Issued).Length;
            int seconds = score.elapsed_seconds;
            Text(w - 300, 60, 282, 24, score.complete ? "本局完成" : "巡检进行中", 14, score.complete ? Teal : Gold, true);
            Text(w - 300, 81, 282, 36, $"已开单  {count} / 4      用时  {seconds / 60:D2}:{seconds % 60:D2}", 17, Ink, true);
            bool comparable=score.breakdown!=null && score.breakdown.Length>=3 &&
                Array.TrueForAll(score.breakdown,p=>p!=null && p.maximum>0);
            if(comparable && Button(w*.55f,72,126,32,Radar?"查看四箱明细":"查看评分雷达",Radar)) Radar=!Radar;
            if(comparable && Radar)
            {
                DrawRadar(w,score.breakdown);
            }
            else
            {
                Column(w, 0, 130, "轴箱", Muted);
                Column(w, 1, 130, "AI 初诊", Muted);
                Column(w, 2, 130, "人工首判", Muted);
                Column(w, 3, 130, "场次答案", Muted);
                Column(w, 4, 130, "最终结论", Muted);
                Column(w, 5, 130, "处置 / 进度", Muted);
                for (int i = 0; i < report.rows.Length; i++)
                {
                    var r = report.rows[i];
                    float y = 163 + i * 43;
                    var rect = new Rect(0, y, w, 39);
                    bool hover = rect.Contains(Event.current.mousePosition);
                    Fill(0, y, w, 39, hover ? Highlight : Tile);
                    if (!IsBusy && GUI.Button(rect, GUIContent.none, GUIStyle.none)) Select(r.position);
                    Column(w, 0, y, r.position, Ink);
                    Column(w, 1, y, WithResult(r.diagnosis?.label_pred, r.model_error), ResultColor(r.model_error));
                    Column(w, 2, y, WithResult(r.review?.operator_finding, r.operator_error), ResultColor(r.operator_error));
                    Column(w, 3, y, Finding(r.review?.label_true), Ink);
                    Column(w, 4, y, Finding(r.review?.final_finding), ResultColor(r.final_error));
                    string state = r.Issued ? report.ActionName(r.decision.action) + (r.action_correct ? " · 已开单" : " · 已开单 / 偏离建议")
                        : r.Decided ? "待开单" : r.Finalized ? "待处置" : r.review?.Revealed == true ? "待定结论"
                        : r.Diagnosed ? "待复核" : r.visited ? "待诊断" : "未巡检";
                    Column(w, 5, y, state + "   ›", r.Issued && r.action_correct ? Teal : Gold);
                }
            }
            if(!comparable)
            {
                Text(0,365,w,32,"暂无完整评分维度和满分数据",14,Muted);
                return;
            }
            float step = w / score.breakdown.Length;
            for (int i = 0; i < score.breakdown.Length; i++)
            {
                var part = score.breakdown[i];
                float x = i * step, len = step - 12;
                Text(x, 345, len, 22, ItemName(part.item), 13, Muted);
                Text(x, 366, len, 25, $"{part.earned} / {part.maximum}", 16, Ink);
                Fill(x, 397, len, 4, Border);
                Fill(x, 397, len * part.earned / part.maximum, 4, Teal);
            }
            Text(0, 407, w, 28, "时间分在四张工单生成后结算。前 12 分钟得 4 分，之后每满或不足 3 分钟扣 1 分。", 13, Muted);
        }

        void DrawRadar(float w,ScoreComponent[] scores)
        {
            var origin=new Vector2(w*.29f,233);
            if (scores != plotted)
            {
                ClearPlot();
                plotted = scores;
                radarPlot = Plot(scores);
            }
            GUI.DrawTexture(new Rect(origin.x - 150, origin.y - 84, 300, 168), radarPlot);
            for (int i = 0; i < scores.Length; i++)
            {
                var pos = origin + Vertex(i, scores.Length) * 1.22f;
                Text(pos.x - 29, pos.y - 11, 78, 22, ItemName(scores[i].item), 13, Ink);
            }
            Text(w*.58f,166,w*.39f,42,"本局操作评分",19,Ink);
            Text(w*.58f,213,w*.39f,48,"每个顶点表示该项得分占满分的比例。各项分值见下表。",15,Muted);
            Text(w*.58f,277,w*.39f,34,"仅用于教学练习，AI 命中率单独统计。",14,Gold);
        }

        static Vector2 Vertex(int i, int count)
        {
            float angle = 2 * Mathf.PI * i / count;
            return new Vector2(Mathf.Sin(angle) * 138, -Mathf.Cos(angle) * 77);
        }

        // Rasterize once in chart coordinates so scaled GUI groups cannot shift the spokes.
        static Texture2D Plot(ScoreComponent[] scores)
        {
            var canvas = new Texture2D(600, 336, TextureFormat.RGBA32, false);
            var pixels = new Color32[canvas.width * canvas.height];
            void Line(Vector2 from, Vector2 to, Color32 color, int radius)
            {
                int count = Mathf.Max(1, Mathf.CeilToInt((to - from).magnitude * 2));
                for (int i = 0; i <= count; i++)
                {
                    var p = Vector2.Lerp(from, to, i / (float)count);
                    int x = 300 + Mathf.RoundToInt(p.x * 2), y = 168 - Mathf.RoundToInt(p.y * 2);
                    for (int u = -radius; u <= radius; u++)
                        for (int v = -radius; v <= radius; v++)
                            pixels[(y + v) * 600 + x + u] = color;
                }
            }
            var points = new Vector2[scores.Length];
            for (int i = 0; i < scores.Length; i++)
            {
                Vector2 p = Vertex(i, scores.Length), q = Vertex(i + 1, scores.Length);
                for (int j = 1; j <= 3; j++) Line(p * j / 3, q * j / 3, Border, 1);
                Line(Vector2.zero, p, Border, 1);
                points[i] = p * Mathf.Clamp01((float)scores[i].earned / scores[i].maximum);
            }
            for (int i = 0; i < points.Length; i++)
                Line(points[i], points[(i + 1) % points.Length], Teal, 2);
            foreach (var p in points) Line(p, p, Gold, 5);
            canvas.SetPixels32(pixels);
            canvas.Apply(false, true);
            return canvas;
        }

        void Column(float w, int index, float y, string text, Color color)
        {
            float[] offsets = { .018f, .095f, .282f, .467f, .605f, .753f, 1f };
            Text(w * offsets[index], y, w * (offsets[index + 1] - offsets[index]), 36, text, 14, color);
        }

        void Detail(float w, WorkflowRow row)
        {
            float left = w * .47f, x = left + 17, right = w - x;
            var review = row.review;
            var diagnosis = row.diagnosis;
            var policy = row.policy;
            Fill(0, 55, left, 370, Tile);
            Text(15, 62, left - 30, 32, "复核记录", 18, Ink);
            string confidence = (diagnosis.confidence * 100).ToString("F2") + "%";
            Pair(left, 100, "AI 初诊", WithResult(diagnosis.label_pred, row.model_error) + "   " + confidence, ResultColor(row.model_error));
            Pair(left, 130, "人工首判", WithResult(review.operator_finding, row.operator_error), ResultColor(row.operator_error));
            Pair(left, 160, "场次答案", Finding(review.label_true) + "   ·   仿真证据", Ink);
            Pair(left, 190, "最终结论", WithResult(review.final_finding, row.final_error), ResultColor(row.final_error));
            Fill(15, 229, left - 30, 1, Border);
            Text(15, 239, left - 30, 26, policy.data_quality == "noise_added" ?
                "CWRU 加噪派生   ·   波形校验通过" : "CWRU 原始记录   ·   波形校验通过", 14, Muted);
            var f = diagnosis.features;
            Text(15, 265, left - 30, 25, $"RMS  {f.rms:F3}    峭度  {f.kurtosis:F2}    BPFO  {f.bpfo_amp:F3}", 14, Ink);
            Text(15, 290, left - 30, 25, "特征阈值未标定   ·   无连续趋势", 14, Muted);
            Text(15, 316, left - 30, 25, policy.uncertain ? "前两类概率接近，请留意模型不确定性" :
                "置信度仅描述模型对分类的把握", 14, policy.uncertain ? Gold : Muted);
            Fill(15, 351, left - 30, 1, Border);
            Text(15, 362, left - 30, 26, "策略版本    " + policy.policy_version, 14, Muted);
            Text(15, 389, left - 30, 26, "处置动作和期限仅用于本次训练", 14, Gold);

            Text(x, 56, right, 33, LabelCN.LevelOf(policy.level) + "   /   建议" +
                Summary.ActionName(policy.recommended_action), 19, policy.level == "normal" ? Teal : Gold);
            Text(x, 89, right, 32, policy.reason, 15, Ink);
            Fill(x, 130, right, 1, Border);
            if (!row.Decided)
            {
                Text(x, 138, right, 33, "选择你的处置方式", 15, Muted);
                float span = (right + 6) / Summary.actions.Length;
                for (int i = 0; i < Summary.actions.Length; i++)
                {
                    var item = Summary.actions[i];
                    if (Button(x + i * span, 177, span - 6, 62, item.name + "\n" + item.hours + " 小时内", choice == i))
                        choice = i;
                }
                Text(x, 250, right, 28, "处置依据   ·   可填写或采用上方建议", 14, Muted);
                bool enabled = GUI.enabled;
                GUI.enabled = !IsBusy;
                reason = GUI.TextField(new Rect(x, 282, right, 36), reason, 160, input);
                GUI.enabled = enabled;
                if (Button(x, 329, 143, 31, "采用建议依据")) reason = policy.reason;
                Text(x + 150, 329, right - 150, 31, "提交后锁定本箱处置", 13, Muted, true);
                if (Button(x, 380, right, 44, "确认处置", true, choice >= 0 && !string.IsNullOrWhiteSpace(reason)))
                    Decide(Summary.actions[choice].action, reason);
                return;
            }
            Text(x, 138, right, 34, "已选   " + Summary.ActionName(row.decision.action) +
                (row.action_correct ? "    ·    与建议一致" : "    ·    与建议不符"), 16, row.action_correct ? Teal : Gold);
            string note = "依据   " + row.decision.reason;
            label.fontSize = 14;
            label.wordWrap = true;
            float lines = Mathf.Max(53, label.CalcHeight(new GUIContent(note), right - 24));
            reasonScroll = GUI.BeginScrollView(new Rect(x, 174, right, 54), reasonScroll, new Rect(0, 0, right - 24, lines));
            Text(0, 0, right - 24, lines, note, 14, Muted);
            GUI.EndScrollView();
            if (!row.Issued)
            {
                int hours = Array.Find(Summary.actions, a => a.action == row.decision.action).hours;
                Text(x, 254, right, 70, $"将按确认的处置方式开单。工单从生成时起计时，期限为 {hours} 小时。", 16, Ink);
                if (Button(x, 380, right, 44, "生成教学工单", true)) Issue();
                return;
            }
            var order = row.work_order;
            Fill(x, 238, right, 129, Tile);
            Text(x + 12, 245, right - 24, 30, order.work_order_id + "    ·    待处理", 16, Teal);
            Text(x + 12, 276, right - 24, 26, "开单时间     " + LocalTime(order.created_at), 14, Ink);
            Text(x + 12, 302, right - 24, 26, "截止时间     " + LocalTime(order.deadline), 14, Gold);
            Text(x + 12, 329, right - 24, 27, "本机时间   ·   工单已保存到本机", 13, Muted);
            if (Button(x, 380, right, 44, Summary.score.complete ? "查看本局结算" : "查看四轴箱进度", true)) Select(null);
        }

        void Pair(float w, float y, string title, string content, Color color)
        {
            Text(15, y, 92, 30, title, 15, Muted);
            Text(106, y, w - 118, 30, content, 16, color);
        }

        static string LocalTime(string value) => DateTimeOffset.TryParse(value, out var dt)
            ? dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "—";

        static string NextStep(WorkflowRow row)
        {
            if (row == null || !row.visited) return "请靠近这个轴箱，按 E 打开终端读取数据。";
            if (!row.Diagnosed) return "请先在该轴箱终端运行 CNN 诊断。";
            if (row.review?.Revealed == true) return "请回到该轴箱的人工拆检台，保存复核后结论。";
            return "请在该轴箱完成人工拆检，提交判断并保存复核后结论。";
        }

        static string Finding(string key) => string.IsNullOrEmpty(key) ? "—" : key == "unknown" ? "不确定" : LabelCN.Of(key);
        static Color ResultColor(string result) => string.IsNullOrEmpty(result) ? Muted : result == "correct" ? Teal : Gold;

        static string WithResult(string finding, string result)
        {
            string name = Finding(finding);
            switch (result)
            {
                case "missed": return name + " · 漏判";
                case "false_alarm": return name + " · 误报";
                case "wrong_part": return name + " · 部位错";
                case "correct": return name + " · 正确";
                default: return name;
            }
        }

        static string ItemName(string key)
        {
            switch (key)
            {
                case "visit": return "巡检读取";
                case "diagnosis": return "运行诊断";
                case "review": return "拆检复核";
                case "finding": return "人工首判";
                case "decision": return "最终处置";
                case "order": return "完整工单";
                case "time": return "完成用时";
                default: return key;
            }
        }

        void Text(float x, float y, float w, float h, string content, int size, Color color, bool right = false)
        {
            label.fontSize = size;
            label.wordWrap = true;
            label.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
            label.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), content, label);
        }

        bool Button(float x, float y, float w, float h, string content, bool active = false, bool enabled = true)
        {
            var rect = new Rect(x, y, w, h);
            bool allowed = enabled && !IsBusy;
            bool hover = allowed && rect.Contains(Event.current.mousePosition);
            Fill(x, y, w, h, !allowed ? Tile : hover ? Border : active ? Highlight : Tile);
            if (active && allowed) Fill(x, y + h - 2, w, 2, Teal);
            label.fontSize = 15;
            label.alignment = TextAnchor.MiddleCenter;
            label.normal.textColor = !allowed ? Muted : active ? Teal : Ink;
            GUI.Label(rect, content, label);
            return allowed && GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        static void Fill(float x, float y, float w, float h, Color color)
        {
            var tint = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = tint;
        }
    }
}
