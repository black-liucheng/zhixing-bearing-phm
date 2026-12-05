using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Model;
using Zhixing.UI;
using Phase = Zhixing.Flow.InspectionSession.Phase;

namespace Zhixing.Flow
{
    [RequireComponent(typeof(InspectionSession))]
    public sealed class InspectionDashboard : MonoBehaviour
    {
        public Camera modelCamera;
        public Transform bogieModel;
        public GameObject track;

        static readonly Rect View = new Rect(32, 143, 936, 591);
        static readonly Color Background = new Color32(11, 19, 27, 255);
        static readonly Color Panel = new Color32(21, 33, 45, 255);
        static readonly Color Tile = new Color32(34, 51, 65, 255);
        static readonly Color TextColor = new Color32(233, 241, 247, 255);
        static readonly Color Muted = new Color32(159, 181, 195, 255);
        static readonly Color Accent = new Color32(111, 228, 196, 255);
        static readonly Color Fault = new Color32(247, 94, 70, 255);
        static readonly string[] Labels = { "normal", "inner", "outer", "ball" };
        static readonly string[] ChartLabels = { "振动波形", "时频图", "包络谱" };
        static readonly string[] PhaseLabels = { "任务简报", "轴箱巡检", "读取诊断", "处置决策", "任务结算" };

        readonly Dictionary<int, GUIStyle> _styles = new Dictionary<int, GUIStyle>();
        readonly Texture2D[] _charts = new Texture2D[3];
        readonly Dictionary<string, AxleBoxPart> _boxes = new Dictionary<string, AxleBoxPart>();

        InspectionSession _session;
        Renderer[] _renderers;
        Font _font;
        CaseData _displayed;
        Renderer _tinted;
        MaterialPropertyBlock _highlight;
        bool _section;
        bool _orbiting;
        float _yaw = 35;
        float _pitch = 26;
        float _scale;
        Vector2 _origin;
        int _chart = 2;
        bool _largeChart;

        void Awake()
        {
            _session = GetComponent<InspectionSession>();
            foreach (var part in GetComponentsInChildren<AxleBoxPart>())
                _boxes.Add(part.position, part);
            _renderers = bogieModel.GetComponentsInChildren<Renderer>(true);
            _highlight = new MaterialPropertyBlock();
            _font = Font.CreateDynamicFontFromOSFont(
                new[] { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial" }, 28);
        }

        void OnDestroy()
        {
            ClearCharts();
            if (_font != null) Destroy(_font);
        }

        void LateUpdate()
        {
            if (_displayed != _session.Result)
            {
                _displayed = _session.Result;
                LoadCharts();
                SetSection(false);
            }

            _scale = Mathf.Min(Screen.width / 1600f, Screen.height / 900f);
            _origin = new Vector2((Screen.width - 1600 * _scale) / 2, (Screen.height - 900 * _scale) / 2);
            modelCamera.pixelRect = new Rect(_origin.x + View.x * _scale,
                Screen.height - _origin.y - View.yMax * _scale, View.width * _scale, View.height * _scale);

            Vector3 center = new Vector3(0, 0.58f, 0);
            float distance = 5.0f;
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0);
            if (_section && _boxes.TryGetValue(_displayed.position, out var box))
            {
                center = box.transform.Find("Bearing/Outer").GetComponent<Renderer>().bounds.center;
                float side = Mathf.Sign(box.bodyRenderer.bounds.center.x);
                rotation = Quaternion.LookRotation(-new Vector3(side, 0.3f, 0.5f));
                distance = 0.98f;
            }
            modelCamera.transform.SetPositionAndRotation(center + rotation * Vector3.back * distance, rotation);
        }

        void SetSection(bool show)
        {
            _section = show;
            var bearing = show ? _boxes[_displayed.position].transform.Find("Bearing") : null;
            foreach (var renderer in _renderers)
                renderer.forceRenderingOff = show && !renderer.transform.IsChildOf(bearing);
            if (_tinted != null) _tinted.SetPropertyBlock(null);
            _tinted = null;
            if (track != null) track.SetActive(!show);
            if (!show) return;

            string part;
            switch (_displayed.label_pred)
            {
                case "outer": part = "Outer"; break;
                case "inner": part = "Inner"; break;
                case "ball": part = "Rollers/Roller_0"; break;
                default: return;
            }
            if (part != "Outer")
                bearing.Find("Outer").GetComponent<Renderer>().forceRenderingOff = true;
            _tinted = bearing.Find(part).GetComponent<Renderer>();
            _highlight.SetColor("_Color", Fault);
            _highlight.SetColor("_BaseColor", Fault);
            _tinted.SetPropertyBlock(_highlight);
        }

        void ClearCharts()
        {
            for (int i = 0; i < _charts.Length; i++)
            {
                if (_charts[i] != null) Destroy(_charts[i]);
                _charts[i] = null;
            }
        }

        void LoadCharts()
        {
            ClearCharts();
            _largeChart = false;
            _chart = 2;
            var images = _displayed?.images;
            if (images == null) return;
            _charts[0] = LoadImage(images.wave);
            _charts[1] = LoadImage(images.cwt);
            _charts[2] = LoadImage(images.envelope);
        }

        static Texture2D LoadImage(string url)
        {
            if (string.IsNullOrEmpty(url)) return null;
            string path = Path.Combine(Application.streamingAssetsPath, "img", Path.GetFileName(url));
            if (!File.Exists(path)) return null;
            var image = new Texture2D(2, 2);
            try
            {
                if (image.LoadImage(File.ReadAllBytes(path), true)) return image;
            }
            catch (IOException ex)
            {
                Debug.LogWarning("无法读取特征图：" + ex.Message);
            }
            Destroy(image);
            return null;
        }

        void OnGUI()
        {
            if (_scale <= 0) return;
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(_origin, Quaternion.identity, new Vector3(_scale, _scale, 1));
            bool modal = _largeChart;
            GUI.enabled = !modal;
            Fill(new Rect(0, 0, 1600, 143), Background);
            Fill(new Rect(0, 143, 32, 591), Background);
            Fill(new Rect(968, 143, 632, 591), Background);
            Fill(new Rect(0, 734, 1600, 166), Background);
            Header();
            Model();
            Sidebar();
            Footer();
            GUI.enabled = true;
            if (_largeChart) LargeChart();
            GUI.matrix = previous;
        }

        void Header()
        {
            Label(new Rect(32, 20, 1000, 50), "智行轨检  /  轴箱轴承状态巡检", 34, TextColor, true);
            Label(new Rect(34, 77, 840, 27), "转向架巡检演示     ·     CWRU 离线案例回放", 19, Muted);
            var elapsed = System.TimeSpan.FromSeconds(_session.Elapsed);
            Label(new Rect(1360, 35, 200, 32), "任务用时  " + elapsed.ToString(@"mm\:ss"), 21, Accent);
            for (int i = 0; i < PhaseLabels.Length; i++)
                Label(new Rect(993 + i * 115, 104, 111, 29), PhaseLabels[i], 17,
                    (int)_session.CurrentPhase == i ? Accent : Muted, true);
            Fill(new Rect(32, 121, 936, 1), Tile);
        }

        void Model()
        {
            Label(new Rect(50, 157, 400, 33), _section ? "轴承结构 · " + _displayed.position : "转向架总览",
                22, TextColor, true);
            if (_displayed != null && Button(new Rect(789, 157, 160, 35),
                    _section ? "返回转向架" : "查看轴承结构", Tile))
                SetSection(!_section);

            if (!_section)
            {
                foreach (string position in InspectionSession.Positions)
                {
                    var box = _boxes[position];
                    var world = modelCamera.WorldToScreenPoint(box.bodyRenderer.bounds.center + Vector3.up * 0.24f);
                    var point = new Vector2((world.x - _origin.x) / _scale,
                        (Screen.height - _origin.y - world.y) / _scale);
                    if (!View.Contains(point) || world.z <= 0) continue;
                    bool selected = _session.Bogie.CurrentBox == box;
                    if (Button(new Rect(point.x - 25, point.y - 15, 50, 30), position, selected ? Accent : Tile,
                        selected ? Background : TextColor))
                        _session.Select(position);
                }
                Label(new Rect(50, 680, 520, 30), "拖动查看转向架 · 点击编号选择轴箱", 17, Muted);
                Orbit(Event.current);
            }
            else
            {
                string caption = _displayed.label_pred == "normal" ? "结构展示 · 正常样本" :
                    "红色标记 · " + _displayed.PredCN + "故障部位";
                Label(new Rect(50, 680, 520, 30), caption, 18, _displayed.label_pred == "normal" ? Muted : Fault);
            }
        }

        void Orbit(Event evt)
        {
            if (_largeChart) return;
            if (evt.type == EventType.MouseDown && evt.button == 0 && View.Contains(evt.mousePosition))
            {
                _orbiting = true;
                evt.Use();
            }
            if (evt.type == EventType.MouseUp || evt.rawType == EventType.MouseUp)
                _orbiting = false;
            if (!_orbiting || evt.type != EventType.MouseDrag) return;
            _yaw += evt.delta.x * 0.33f;
            _pitch = Mathf.Clamp(_pitch - evt.delta.y * 0.28f, 8, 76);
            evt.Use();
        }

        void Sidebar()
        {
            Fill(new Rect(987, 143, 581, 591), Panel);
            if (_session.Error != null)
            {
                Label(new Rect(1010, 177, 529, 80), _session.Error, 23, Fault, true, true);
                return;
            }

            switch (_session.CurrentPhase)
            {
                case Phase.Briefing:
                    Label(new Rect(1012, 164, 525, 52), "出库前复核", 32, TextColor, true);
                    Label(new Rect(1012, 232, 518, 88),
                        "值班人员收到 2R 轴箱异常提示。请检查四个轴箱，运行诊断并提交检修处置。",
                        25, TextColor, false, true);
                    Label(new Rect(1012, 345, 517, 85),
                        "根据振动图与预警依据选择处置动作和时限，评分将在提交后显示。",
                        20, Muted, false, true);
                    if (Button(new Rect(1012, 649, 530, 53), "开始任务", Accent, Background)) _session.Begin();
                    break;
                case Phase.Inspection:
                case Phase.Diagnosis:
                    CaseData selected = _session.Bogie.CurrentCase;
                    Label(new Rect(1012, 165, 525, 52),
                        (selected == null ? "请选择" : selected.position) + "  轴箱巡检", 32, TextColor, true);
                    Label(new Rect(1012, 232, 518, 85), "本次复核目标为 2R。选择相应轴箱，再读取振动诊断结果。",
                        23, Muted, false, true);
                    bool running = _session.CurrentPhase == Phase.Diagnosis;
                    if (!running && selected != null) DrawCaseChoices(selected);
                    if (Button(new Rect(1012, 649, 530, 53), running ? "正在读取离线诊断…" : "运行诊断",
                            running ? Tile : Accent, running ? Muted : Background) && !running)
                        _session.Diagnose();
                    break;
                case Phase.Decision:
                    DrawDecision();
                    break;
                case Phase.Complete:
                    DrawWorkOrder();
                    break;
            }
        }

        void DrawCaseChoices(CaseData selected)
        {
            var all = _session.Bogie.loader.Load()?.cases;
            if (all == null) return;
            var choices = System.Array.FindAll(all, data => data.position == selected.position);
            if (choices.Length < 2) return;

            Label(new Rect(1012, 330, 530, 31), "同一轴箱的离线案例", 18, Muted, true);
            for (int i = 0; i < choices.Length; i++)
            {
                var data = choices[i];
                bool active = data == selected;
                if (Button(new Rect(1012 + (i % 2) * 269, 369 + (i / 2) * 44, 260, 35),
                        data.case_id + "  ·  " + data.LevelCN, active ? Accent : Tile,
                        active ? Background : TextColor))
                    _session.SelectCase(data);
            }
        }

        void DrawDecision()
        {
            var result = _session.Result;
            Color level = LevelPalette.Of(result.level);
            Label(new Rect(1012, 160, 320, 47), result.position + "  " + result.PredCN, 31, TextColor, true);
            Label(new Rect(1348, 167, 190, 33), result.LevelCN + "  /  " + result.confidence.ToString("P1"),
                23, level, true);
            Label(new Rect(1012, 211, 528, 34), result.reason, 18, Muted, false, true);
            for (int i = 0; i < Labels.Length; i++)
            {
                float x = 1012 + i * 134;
                float probability = result.ProbOf(Labels[i]);
                Fill(new Rect(x, 250, 121, 5), Tile);
                Fill(new Rect(x, 250, 121 * Mathf.Clamp01(probability), 5), level);
                Label(new Rect(x, 260, 127, 23), LabelCN.Of(Labels[i]) + " " + probability.ToString("P0"), 15, TextColor);
            }

            for (int i = 0; i < ChartLabels.Length; i++)
                if (Button(new Rect(1012 + i * 134, 294, 122, 31), ChartLabels[i], _chart == i ? Accent : Tile,
                        _chart == i ? Background : TextColor)) _chart = i;
            if (Button(new Rect(1414, 294, 128, 31), "放大查看", Tile)) _largeChart = true;
            Chart(new Rect(1012, 332, 530, 173));

            Label(new Rect(1012, 509, 530, 25), "选择工单动作", 16, Muted, true);
            Label(new Rect(1012, 573, 530, 25), "选择处理时限", 16, Muted, true);
            for (int i = 0; i < InspectionSession.Actions.Length; i++)
            {
                float x = 1012 + i * 134;
                bool action = i == _session.Action, deadline = i == _session.Deadline;
                if (Button(new Rect(x, 538, 128, 31), InspectionSession.Actions[i],
                        action ? Accent : Tile, action ? Background : TextColor)) _session.ChooseAction(i);
                if (Button(new Rect(x, 602, 128, 31), InspectionSession.Deadlines[i],
                        deadline ? Accent : Tile, deadline ? Background : TextColor)) _session.ChooseDeadline(i);
            }
            bool ready = _session.Action >= 0 && _session.Deadline >= 0;
            if (Button(new Rect(1012, 652, 530, 47), "提交处置并查看工单",
                    ready ? Accent : Tile, ready ? Background : Muted) && ready) _session.Submit();
        }

        void DrawWorkOrder()
        {
            var result = _session.Result;
            var order = result.workorder;
            Label(new Rect(1012, 164, 520, 53), _session.Total + " 分   /   " + _session.Rating + " 级",
                34, Accent, true);
            Label(new Rect(1012, 222, 531, 28),
                "提交处置   " + InspectionSession.Actions[_session.Action] + " · " +
                InspectionSession.Deadlines[_session.Deadline], 20, TextColor);
            Label(new Rect(1012, 270, 530, 30), "系统建议工单   " + order.id, 22, TextColor, true);
            Label(new Rect(1012, 309, 530, 33),
                "轴箱 " + order.position + "    " + result.PredCN + "    " + result.LevelCN, 19, Muted);
            Label(new Rect(1012, 350, 530, 52), order.action, 24, TextColor, true, true);
            Label(new Rect(1012, 409, 530, 29),
                "样例截止  " + (string.IsNullOrEmpty(order.deadline) ? "按计划" : order.deadline) +
                "    ·    " + (order.status == "closed" ? "已关闭" : "待处理"), 18, Muted);
            Fill(new Rect(1012, 457, 530, 1), Tile);
            var p = _session.Points;
            var max = _session.MaxPoints;
            Label(new Rect(1012, 475, 530, 36),
                $"诊断 {p.diagnosis}/{max.diagnosis}      预警处置 {p.early_warning}/{max.early_warning}",
                20, TextColor);
            Label(new Rect(1012, 518, 530, 36), $"工单 {p.workorder}/{max.workorder}      用时 {p.time}/{max.time}",
                20, TextColor);
            if (Button(new Rect(1012, 652, 530, 47), "重新开始", Accent, Background)) _session.Restart();
        }

        void Footer()
        {
            bool canSelect = _session.CurrentPhase == Phase.Inspection || _session.CurrentPhase == Phase.Decision;
            for (int i = 0; i < InspectionSession.Positions.Length; i++)
            {
                string position = InspectionSession.Positions[i];
                Rect tile = new Rect(32 + i * 237, 752, 224, 71);
                var data = _session.Bogie.FindCaseByPosition(position);
                bool selected = _session.Bogie.CurrentBox == _boxes[position];
                if (Button(tile, "", selected ? new Color32(30, 74, 71, 255) : Panel) && canSelect)
                    _session.Select(position);
                Fill(new Rect(tile.x, tile.y, 4, tile.height), LevelPalette.Of(data?.level));
                Label(new Rect(tile.x + 15, tile.y + 9, 80, 53), position, 24, TextColor, true);
                Label(new Rect(tile.x + 109, tile.y + 10, 106, 51), data?.LevelCN ?? "待接入", 18, Muted);
            }
            Label(new Rect(32, 842, 932, 29), "等级   正常 / 关注 / 预警 / 严重     ·     保持架仅作结构展示",
                18, Muted);
            Label(new Rect(993, 770, 565, 40), "离线案例  /  " + (_session.Bogie.CurrentCase?.case_id ?? "—"),
                20, Accent);
        }

        void Chart(Rect rect)
        {
            Fill(rect, Background);
            if (_charts[_chart] != null) GUI.DrawTexture(rect, _charts[_chart], ScaleMode.ScaleToFit);
            else Label(new Rect(rect.x + 18, rect.y + 14, rect.width - 36, 45), "当前案例缺少此图", 20, Muted);
        }

        void LargeChart()
        {
            Fill(new Rect(0, 0, 1600, 900), new Color(0, 0, 0, 0.85f));
            Fill(new Rect(136, 52, 1328, 796), Panel);
            Label(new Rect(171, 77, 890, 49), _displayed.position + "  /  " + ChartLabels[_chart],
                30, TextColor, true);
            if (Button(new Rect(1280, 82, 146, 41), "关闭", Tile) ||
                (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape))
                _largeChart = false;
            Chart(new Rect(171, 144, 1255, 655));
        }

        bool Button(Rect rect, string text, Color fill, Color? foreground = null)
        {
            Fill(rect, fill);
            GUI.Label(rect, text, Style(17, foreground ?? TextColor, true, false, TextAnchor.MiddleCenter));
            return GUI.Button(rect, GUIContent.none, GUIStyle.none);
        }

        void Label(Rect rect, string text, int size, Color color, bool bold = false, bool wrap = false)
        {
            GUI.Label(rect, text, Style(size, color, bold, wrap, wrap ? TextAnchor.UpperLeft : TextAnchor.MiddleLeft));
        }

        GUIStyle Style(int size, Color color, bool bold, bool wrap, TextAnchor alignment)
        {
            int key = (size, (Color32)color, bold, wrap, alignment).GetHashCode();
            if (_styles.TryGetValue(key, out var style)) return style;
            style = new GUIStyle(GUI.skin.label)
            {
                font = _font, fontSize = size, fontStyle = bold ? FontStyle.Bold : FontStyle.Normal,
                wordWrap = wrap, alignment = alignment, clipping = TextClipping.Clip,
                padding = new RectOffset()
            };
            style.normal.textColor = color;
            _styles.Add(key, style);
            return style;
        }

        static void Fill(Rect rect, Color color)
        {
            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
        }
    }
}
