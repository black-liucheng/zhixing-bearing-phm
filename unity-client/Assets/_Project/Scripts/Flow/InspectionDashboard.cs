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
        public MetroStationTraversal station;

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

        readonly Dictionary<int, GUIStyle> _styles = new Dictionary<int, GUIStyle>();
        readonly Texture2D[] _charts = new Texture2D[3];
        readonly Dictionary<string, AxleBoxPart> _boxes = new Dictionary<string, AxleBoxPart>();

        InspectionSession _session;
        BearingInspectionView _bearing;
        Font _font;
        CaseData _displayed;
        bool _orbiting;
        bool _dragged;
        Vector2 _pointerDown;
        float _yaw = 35;
        float _pitch = 30;
        float _scale;
        Vector2 _origin;
        int _chart = 2;
        bool _largeChart;
        bool _reviewOpen;

        void Awake()
        {
            _session = GetComponent<InspectionSession>();
            foreach (var part in GetComponentsInChildren<AxleBoxPart>())
            {
                part.SuppressFaultMarkers = true;
                _boxes.Add(part.position, part);
            }
            _bearing = new BearingInspectionView(bogieModel.GetComponentsInChildren<Renderer>(true), track);
            QualitySettings.antiAliasing = Mathf.Max(QualitySettings.antiAliasing, 4);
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
            if (_session.CurrentPhase != Phase.Complete) _reviewOpen = false;
            if (_bearing.Box != null &&
                (_bearing.Box != _session.Bogie.CurrentBox || _session.CurrentPhase == Phase.Briefing))
                _bearing.Close();
            if (_displayed != _session.Result)
            {
                _displayed = _session.Result;
                LoadCharts();
                RefreshBearingMarks();
            }

            _scale = Mathf.Min(Screen.width / 1600f, Screen.height / 900f);
            _origin = new Vector2((Screen.width - 1600 * _scale) / 2, (Screen.height - 900 * _scale) / 2);
            if (station != null && !station.Inspecting) return;
            modelCamera.pixelRect = new Rect(_origin.x + View.x * _scale,
                Screen.height - _origin.y - View.yMax * _scale, View.width * _scale, View.height * _scale);

            UpdateCamera();
        }

        void UpdateCamera()
        {
            modelCamera.orthographic = _bearing.Box != null;
            Vector3 center = new Vector3(0, 0.54f, 0);
            float distance = 5.65f;
            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0);
            if (modelCamera.orthographic)
            {
                center = _bearing.Closeup ? _bearing.Selected.Bounds.center : _bearing.Center;
                rotation = Quaternion.LookRotation(-new Vector3(_bearing.Side, 0.27f, -0.22f));
                center -= (rotation * Vector3.up) * (_bearing.Closeup ? 0.022f : 0.083f);
                modelCamera.orthographicSize = _bearing.Closeup ? 0.24f : 0.47f;
                distance = 1.65f;
            }
            modelCamera.transform.SetPositionAndRotation(center + rotation * Vector3.back * distance, rotation);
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
            if (station != null && !station.Inspecting)
            {
                DrawStation();
                GUI.matrix = previous;
                return;
            }
            bool modal = _largeChart;
            GUI.enabled = !modal;
            Fill(new Rect(0, 0, 1600, 143), Background);
            Fill(new Rect(0, 143, 32, 591), Background);
            Fill(new Rect(968, 143, 632, 591), Background);
            Fill(new Rect(0, 734, 1600, 166), Background);
            Header();
            if (_session.CurrentPhase == Phase.Complete && _bearing.Box == null) DrawSettlement();
            else Model();
            Sidebar();
            Footer();
            GUI.enabled = true;
            if (_largeChart) LargeChart();
            GUI.matrix = previous;
        }

        void DrawStation()
        {
            Fill(new Rect(32, 29, 393, 105), Background);
            Fill(new Rect(32, 29, 5, 105), Accent);
            Label(new Rect(52, 39, 350, 40), "智行站  ·  地铁列车巡检", 25, TextColor, true);
            Label(new Rect(52, 79, 350, 35),
                $"检修通道     已完成 {_session.CompletedCount}/4", 18, Accent);

            var nearby = station.Nearby;
            foreach (var box in _boxes.Values)
            {
                var anchor = box.bodyRenderer.bounds.center;
                if (!station.CanSeeTarget(box)) continue;
                anchor.x += Mathf.Sign(anchor.x) * 0.31f;
                var screen = station.viewCamera.WorldToScreenPoint(anchor + Vector3.up * 0.12f);
                var point = new Vector2((screen.x - _origin.x) / _scale,
                    (Screen.height - _origin.y - screen.y) / _scale);
                if (screen.z <= 0 || point.x < 30 || point.x > 1570 || point.y < 150 || point.y > 745) continue;
                bool active = nearby == box;
                var color = active ? Accent : TextColor;
                Label(new Rect(point.x - 22, point.y - 16, 60, 30), box.position, 18, color, true);
                Fill(new Rect(point.x - 31, point.y - 3, 5, 5), color);
            }

            string hint = "沿列车旁检修道靠近轴箱。另一侧可从车头前的横通道绕行。";
            if (_session.Error != null) hint = _session.Error;
            else if (_session.CurrentPhase == Phase.Briefing)
            {
                if (Button(new Rect(585, 750, 430, 55), "开始四箱巡检", Accent, Background))
                    _session.Begin();
                hint = "任务简报：诊断四箱，为每箱填写处置、工单轴箱和时限。开始后计时。";
            }
            else if (_session.CurrentPhase == Phase.Complete)
            {
                if (Button(new Rect(585, 750, 430, 55), "查看四箱结算", Accent, Background))
                    station.SetInspecting(true);
                hint = "继续查看列车，或打开四箱结算复核。";
            }
            else if (_session.CanSubmit)
            {
                if (Button(new Rect(585, 750, 430, 55), "提交四箱并查看结算", Accent, Background))
                {
                    _session.Submit();
                    station.SetInspecting(true);
                }
                hint = "四箱处置已保存。按 E 可复看附近轴箱，也可以提交结算。";
            }
            else if (nearby != null)
            {
                if (Button(new Rect(585, 750, 430, 55), "E    检查 " + nearby.position + " 轴箱", Accent, Background))
                    EnterStationTarget(nearby);
                hint = _session.ReviewFor(nearby.position)?.Done == true ? "本箱处置已记录，可重新查看。" :
                    "核对初检报告和拆检痕迹，再选择处置。";
            }
            Fill(new Rect(32, 812, 1536, 60), Background);
            Label(new Rect(53, 822, 997, 39), hint, 19, TextColor);
            Label(new Rect(1122, 822, 420, 39), "WASD 移动   ·   右键拖动视角", 18, Muted);
        }

        internal void EnterStationTarget(AxleBoxPart box)
        {
            if (_session.Error != null || _session.CurrentPhase != Phase.Inspection) return;
            _session.Select(box.position);
            station.SetInspecting(true);
            OpenBearing(box);
        }

        internal bool StationControlsReady => _session.CurrentPhase != Phase.Briefing;

        internal bool BeginStationBriefing()
        {
            if (StationControlsReady || _session.Error != null) return false;
            _session.Begin();
            return true;
        }

        internal void ReturnToStation()
        {
            if (_largeChart)
            {
                _largeChart = false;
                return;
            }
            _bearing.Close();
            station.SetInspecting(false);
        }

        void Header()
        {
            Label(new Rect(32, 20, 1000, 50), "智行轨检  /  轴箱轴承状态巡检", 34, TextColor, true);
            Label(new Rect(34, 77, 840, 27), "转向架巡检演示     ·     CWRU 离线案例回放", 19, Muted);
            if (station != null && Button(new Rect(785, 39, 245, 53), "Esc   返回地铁站", Tile))
                ReturnToStation();
            var elapsed = System.TimeSpan.FromSeconds(_session.Elapsed);
            Label(new Rect(1360, 35, 200, 32), "任务用时  " + elapsed.ToString(@"mm\:ss"), 21, Accent);
            string phase = _session.CurrentPhase == Phase.Complete ? "任务结算" :
                _session.CurrentPhase == Phase.Briefing ? "任务简报" : "四箱巡检";
            Label(new Rect(1110, 75, 245, 40), phase, 21, Muted);
            Label(new Rect(1360, 75, 200, 40), $"已完成 {_session.CompletedCount}/4", 26, Accent, true);
            Fill(new Rect(32, 121, 936, 2), Tile);
            Fill(new Rect(32, 121, 936 * _session.CompletedCount / 4f, 2), Accent);
        }

        void Model()
        {
            var inspectedBox = _bearing.Box;
            if (inspectedBox != null)
            {
                DrawBearing(inspectedBox);
                return;
            }

            Label(new Rect(50, 157, 400, 33), "转向架总览", 22, TextColor, true);
            var currentBox = _session.Bogie.CurrentBox;
            bool inspecting = _session.CurrentPhase == Phase.Inspection;
            if (inspecting && currentBox != null &&
                Button(new Rect(770, 157, 179, 35), "拆解 " + currentBox.position + " 轴承", Accent, Background))
                OpenBearing(currentBox);

            foreach (string position in _session.OrderedPositions)
            {
                var box = _boxes[position];
                var point = Project(box.bodyRenderer.bounds.center + Vector3.up * 0.21f);
                if (!View.Contains(point)) continue;
                bool selected = currentBox == box;
                if (Button(new Rect(point.x - 29, point.y - 17, 58, 34), position, selected ? Accent : Tile,
                    selected ? Background : TextColor))
                    _session.Select(position);
            }

            Fill(new Rect(49, 675, 900, 40), Panel);
            Label(new Rect(63, 678, 875, 32), "拖动旋转    /    点编号定位    /    点轴箱本体拆解轴承",
                17, Muted);
            HandleViewportInput(Event.current);
        }

        Vector2 Project(Vector3 world)
        {
            var point = modelCamera.WorldToScreenPoint(world);
            return new Vector2((point.x - _origin.x) / _scale,
                (Screen.height - _origin.y - point.y) / _scale);
        }

        void DrawBearing(AxleBoxPart box)
        {
            bool review = _session.CurrentPhase == Phase.Complete;
            var activeReview = _session.Current;
            Label(new Rect(50, 157, 640, 35), "轴承分解 · " + box.position, 26, TextColor, true);
            Label(new Rect(50, 202, 700, 34),
                $"模拟拆检  /  已检查 {activeReview.Inspected.Count}/3  /  点击零件或名称检查",
                18, Muted);
            string back = review ? "返回结算表" : station != null ? "返回地铁站" : "返回转向架";
            if (Button(new Rect(785, 157, 164, 36), back, Tile))
            {
                if (!review && station != null) ReturnToStation();
                else _bearing.Close();
                return;
            }

            if (_bearing.Selected != null && Button(new Rect(785, 201, 164, 36),
                    _bearing.Closeup ? "返回分解总览" : "放大检查", Tile))
                _bearing.SetCloseup(!_bearing.Closeup);

            foreach (var part in _bearing.Parts)
            {
                if (_bearing.Closeup && part != _bearing.Selected) continue;
                var point = Project(part.Bounds.center);
                var marker = new Rect(point.x - 95, 507, 190, 50);
                bool selected = _bearing.Selected == part;
                bool hasMark = !string.IsNullOrEmpty(part.Mark);
                string status = hasMark ? part.MarkLabel :
                    activeReview.Inspected.Contains(part.Code) ? "未见明显损伤" : "待检查";
                var statusColor = hasMark ? part.MarkColor : Muted;
                if (!_bearing.Closeup)
                {
                    if (Button(marker, "", selected ? new Color32(42, 63, 78, 255) : Panel))
                        SelectBearingPart(part);
                    Fill(new Rect(marker.x, marker.y, 4, marker.height), hasMark ? statusColor : part.Color);
                    Label(new Rect(marker.x + 12, marker.y + 1, 166, 25), part.Name, 18, TextColor, true);
                    Label(new Rect(marker.x + 12, marker.y + 25, 166, 21), status, 15, statusColor);
                }
                if (hasMark) DrawDamagePointer(part);
            }
            Fill(new Rect(49, 568, 900, 149), Panel);
            var focus = _bearing.Selected;
            var observation = focus == null ? null : _session.ObservationFor(focus.Code);
            string details = observation != null ? "模拟观察 · " + observation.observation : focus?.Description ??
                "先读取右侧初检报告，再选外圈、内圈或滚动体做目视检查。";
            Label(new Rect(65, 583, 865, 56), details, 19, TextColor, false, true);
            Label(new Rect(65, 657, 227, 39), "人工判断  " + FindingName(activeReview.Finding), 19, Accent, true);
            if (!review && focus != null && activeReview.Result != null && observation == null)
            {
                if (Button(new Rect(293, 652, 235, 44), "目视检查 " + focus.Name, Accent, Background))
                {
                    SelectBearingPart(focus);
                    _bearing.SetCloseup(true);
                }
            }
            if (!review && activeReview.Inspected.Count > 0)
            {
                if (observation != null &&
                    Button(new Rect(293, 652, 235, 44), "记为疑似" + focus.Name, Accent, Background))
                    _session.RecordFinding(focus.Code);
                if (Button(new Rect(541, 652, 172, 44), "暂无异常", Tile))
                    _session.RecordFinding("normal");
                if (Button(new Rect(726, 652, 205, 44), "证据不足，待复核", Tile))
                    _session.RecordFinding("uncertain");
            }
            HandleViewportInput(Event.current);
        }

        void DrawDamagePointer(BearingInspectionView.Part part)
        {
            var point = Project(part.ObservationPoint(_bearing.Side));
            var color = part.MarkColor;
            Fill(new Rect(point.x - 19, point.y - 19, 38, 3), color);
            Fill(new Rect(point.x - 19, point.y + 16, 38, 3), color);
            Fill(new Rect(point.x - 19, point.y - 16, 3, 32), color);
            Fill(new Rect(point.x + 16, point.y - 16, 3, 32), color);

            float labelX = Mathf.Clamp(point.x - 82, 50, 784);
            float labelY = Mathf.Max(244, point.y - 72);
            var label = new Rect(labelX, labelY, 164, 30);
            Fill(new Rect(point.x - 1, label.yMax, 2, Mathf.Max(0, point.y - 19 - label.yMax)), color);
            Fill(label, Background);
            Fill(new Rect(label.x, label.y, 3, label.height), color);
            Label(new Rect(label.x + 10, label.y, 148, label.height),
                part.Name + " · " + part.MarkLabel, 17, color, true);
        }

        void OpenBearing(AxleBoxPart box)
        {
            _bearing.Open(box);
            RefreshBearingMarks();
        }

        void RefreshBearingMarks()
        {
            foreach (var part in _bearing.Parts)
                _bearing.ShowMark(part, _session.ObservationFor(part.Code));
        }

        void SelectBearingPart(BearingInspectionView.Part part)
        {
            _bearing.Select(part);
            _session.InspectPart(part.Code);
            _bearing.ShowMark(part, _session.ObservationFor(part.Code));
        }

        static string FindingName(string code)
        {
            return code == null ? "未记录" : code == "uncertain" ? "待复核" :
                code == "normal" ? "暂无异常" : LabelCN.Of(code);
        }

        void HandleViewportInput(Event evt)
        {
            if (_largeChart || _session.CurrentPhase == Phase.Briefing) return;
            var clickable = new Rect(View.x, 240, View.width, _bearing.Box == null ? 429 : 324);
            if (evt.type == EventType.MouseDown && evt.button == 0 && clickable.Contains(evt.mousePosition))
            {
                _orbiting = true;
                _dragged = false;
                _pointerDown = evt.mousePosition;
                evt.Use();
            }
            if (!_orbiting) return;
            if (evt.type == EventType.MouseDrag)
            {
                _dragged |= (evt.mousePosition - _pointerDown).sqrMagnitude > 16f;
                if (_bearing.Box == null && _dragged)
                {
                    _yaw += evt.delta.x * 0.33f;
                    _pitch = Mathf.Clamp(_pitch - evt.delta.y * 0.28f, 8, 76);
                }
                evt.Use();
            }
            if (evt.rawType != EventType.MouseUp) return;
            _orbiting = false;
            if (_dragged || evt.type != EventType.MouseUp || !clickable.Contains(evt.mousePosition)) return;

            var pixel = _origin + evt.mousePosition * _scale;
            var ray = modelCamera.ScreenPointToRay(new Vector3(pixel.x, Screen.height - pixel.y, 0));
            if (_bearing.Box != null)
            {
                var part = _bearing.Pick(ray);
                if (part != null) SelectBearingPart(part);
            }
            else
            {
                AxleBoxPart hit = null;
                float closest = float.PositiveInfinity;
                foreach (var box in _boxes.Values)
                    if (box.bodyRenderer.bounds.IntersectRay(ray, out float distance) && distance < closest)
                    {
                        hit = box;
                        closest = distance;
                    }
                if (hit != null)
                {
                    _session.Select(hit.position);
                    if (_session.Bogie.CurrentBox == hit) OpenBearing(hit);
                }
            }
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

            if (_session.CurrentPhase == Phase.Briefing)
            {
                Label(new Rect(1012, 164, 525, 52), _session.Title, 32, TextColor, true);
                Label(new Rect(1012, 232, 518, 100),
                    "依次复核 " + string.Join(" → ", _session.OrderedPositions) +
                    "。先读取 1D-CNN 初检，再拆检零件，最后选择处置和时限。",
                    25, TextColor, false, true);
                Label(new Rect(1012, 355, 517, 85),
                    "可以切换轴箱继续操作。四箱都完成后统一提交，再核对处置与工单。",
                    20, Muted, false, true);
                if (Button(new Rect(1012, 649, 530, 53), "开始任务", Accent, Background)) _session.Begin();
                return;
            }
            if (_session.CurrentPhase == Phase.Complete)
            {
                if (_reviewOpen) DrawEvidenceReview();
                else Label(new Rect(1012, 170, 528, 80), "点击结算表的一行，复看该箱工单、诊断证据和样本真值。",
                    22, Muted, false, true);
                return;
            }
            if (_session.Result != null)
            {
                DrawDecision();
                return;
            }

            var selected = _session.Bogie.CurrentCase;
            Label(new Rect(1012, 165, 525, 52), (selected?.position ?? "请选择") + "  轴箱巡检",
                32, TextColor, true);
            Label(new Rect(1012, 232, 518, 85), "读取该轴箱的振动证据，再选择处置动作和时限。",
                23, Muted, false, true);
            bool running = _session.IsDiagnosing;
            if (!running && selected != null) DrawCaseChoices(selected);
            if (Button(new Rect(1012, 649, 530, 53), running ? "诊断进行中，可先查看其他轴箱" : "运行诊断",
                    running ? Tile : Accent, running ? Muted : Background) && !running)
                _session.Diagnose();
        }

        void DrawCaseChoices(CaseData selected, int y = 369, bool heading = true)
        {
            var all = _session.Bogie.loader.Load()?.cases;
            if (all == null) return;
            var choices = System.Array.FindAll(all, data => data.position == selected.position);
            if (choices.Length < 2) return;

            if (heading) Label(new Rect(1012, y - 39, 530, 31), "同一轴箱的离线案例", 18, Muted, true);
            for (int i = 0; i < choices.Length; i++)
            {
                var data = choices[i];
                bool active = data == selected;
                if (Button(new Rect(1012 + (i % 2) * 269, y + (i / 2) * 39, 260, 35),
                        data.case_id + (_session.IsMainCase(data) ? "  ·  主线" : "  ·  备用"), active ? Accent : Tile,
                        active ? Background : TextColor))
                    _session.SelectCase(data);
            }
        }

        void DrawEvidence(float chartHeight)
        {
            var result = _session.Result;
            Color level = LevelPalette.Of(result.level);
            Label(new Rect(1012, 160, 320, 47), result.position + "  1D-CNN · " + result.PredCN, 26, TextColor, true);
            Label(new Rect(1348, 167, 190, 33), result.LevelCN + "  /  " + result.confidence.ToString("P2"),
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
            Chart(new Rect(1012, 332, 530, chartHeight));

        }

        void DrawDecision()
        {
            DrawEvidence(132);
            var review = _session.Current;
            Label(new Rect(1012, 468, 530, 24), "处置动作", 16, Muted, true);
            Label(new Rect(1012, 522, 530, 24), "工单时限", 16, Muted, true);
            Label(new Rect(1012, 576, 530, 24), "工单轴箱", 16, Muted, true);
            for (int i = 0; i < InspectionSession.Actions.Length; i++)
            {
                float x = 1012 + i * 134;
                bool action = i == review.Action, deadline = i == review.Deadline;
                if (Button(new Rect(x, 491, 128, 29), InspectionSession.Actions[i],
                        action ? Accent : Tile, action ? Background : TextColor)) _session.ChooseAction(i);
                if (Button(new Rect(x, 545, 128, 29), InspectionSession.Deadlines[i],
                        deadline ? Accent : Tile, deadline ? Background : TextColor)) _session.ChooseDeadline(i);
                string position = InspectionSession.Positions[i];
                bool orderBox = review.OrderPosition == position;
                if (Button(new Rect(x, 599, 128, 29), position, orderBox ? Accent : Tile,
                        orderBox ? Background : TextColor)) _session.ChooseOrderPosition(position);
            }

            Label(new Rect(1012, 635, 530, 33), !_session.IsMainCase(review.Result)
                ? "备用案例仅供演示，主线记录会保留。"
                : review.Done ? "本箱处置和工单已记录" : "请选择处置、时限和工单轴箱",
                17, review.Done ? Accent : Muted, true);
            DrawCaseChoices(review.Result, 675, false);
        }

        void DrawEvidenceReview()
        {
            DrawEvidence(118);
            var review = _session.Current;
            var result = review.Result;
            var order = review.Order;
            bool agrees = result.label_true == result.label_pred;
            Label(new Rect(1012, 453, 530, 27),
                $"1D-CNN：{result.PredCN}    样本真值：{result.TrueCN}    {(agrees ? "一致" : "不一致")}",
                19, agrees ? Accent : Fault, true);
            Label(new Rect(1012, 480, 530, 25), $"玩家判断  {FindingName(review.Finding)}    拆检 {review.Inspected.Count}/3",
                17, TextColor);
            Label(new Rect(1012, 507, 530, 42), (order.evidence.synthetic ? "加噪构造  " : "原始记录  ") +
                order.evidence.source, 16, Muted, false, true);
            Label(new Rect(1012, 551, 530, 28), $"批次 {order.batch_id}   工单岗位 {order.owner}", 16, TextColor);
            Label(new Rect(1012, 581, 530, 25), $"诊断 {review.Score.diagnosis:0.#}   处置 {review.Score.disposition:0.#}   工单 {review.Score.workorder:0.#}",
                17, Accent, true);
            Label(new Rect(1012, 611, 530, 62), review.Feedback, 16, review.Score.Total < 22.5f ? Fault : Accent, false, true);
            if (_bearing.Box == null && Button(new Rect(1377, 679, 165, 35), "复看轴承分解", Tile))
                OpenBearing(_session.Bogie.CurrentBox);
        }

        void DrawSettlement()
        {
            Fill(View, Panel);
            Label(new Rect(55, 160, 530, 50), $"{_session.Total} 分  /  {_session.Rating} 级", 34, Accent, true);
            Label(new Rect(55, 218, 858, 31), "四箱巡检结算    ·    点击行复看诊断证据、来源与真值",
                20, TextColor, true);
            Label(new Rect(55, 269, 100, 31), "轴箱", 17, Muted);
            Label(new Rect(160, 269, 226, 31), "操作者选择", 17, Muted);
            Label(new Rect(400, 269, 218, 31), "参考处置", 17, Muted);
            Label(new Rect(639, 269, 296, 31), "玩家工单", 17, Muted);
            for (int i = 0; i < _session.OrderedPositions.Count; i++)
            {
                var position = _session.OrderedPositions[i];
                var row = _session.ReviewFor(position);
                float y = 306 + i * 64;
                bool selected = _reviewOpen && row == _session.Current;
                if (Button(new Rect(52, y, 896, 59), "", selected ? new Color32(30, 74, 71, 255) : Tile))
                    OpenReview(position);
                Label(new Rect(63, y, 91, 59), position, 23, selected ? Accent : TextColor, true);
                Label(new Rect(160, y, 224, 59), InspectionSession.Actions[row.Action] + " · " +
                    InspectionSession.Deadlines[row.Deadline], 17, TextColor);
                Label(new Rect(400, y, 230, 59), _session.ReferenceAction(row.Result.level) + " · " +
                    _session.ReferenceDeadline(row.Result.level), 17, TextColor);
                Label(new Rect(639, y + 2, 300, 26), $"{row.Order.id}   ·   {row.Order.position}", 16, TextColor);
                Label(new Rect(639, y + 28, 300, 25), $"{row.Order.owner}   ·   {row.Score.Total:0.#} 分", 15, Muted);
            }
            var p = _session.Points;
            var max = _session.MaxPoints;
            Label(new Rect(55, 577, 885, 30), $"诊断 {p.diagnosis:0.#}/{max.diagnosis}    处置 {p.disposition:0.#}/{max.disposition}    工单 {p.workorder:0.#}/{max.workorder}    用时 {p.time:0.#}/{max.time}    ·    {_session.TimeFeedback}",
                17, TextColor);
            Label(new Rect(55, 625, 885, 83), _session.Debrief, 20, Accent, false, true);
        }

        void OpenReview(string position)
        {
            _bearing.Close();
            _session.Select(position);
            _reviewOpen = true;
        }

        void Footer()
        {
            for (int i = 0; i < _session.OrderedPositions.Count; i++)
            {
                string position = _session.OrderedPositions[i];
                Rect tile = new Rect(32 + i * 237, 752, 224, 71);
                var review = _session.ReviewFor(position);
                bool selected = _session.Bogie.CurrentBox == _boxes[position];
                if (station != null && _session.CurrentPhase != Phase.Complete)
                    Fill(tile, selected ? new Color32(30, 74, 71, 255) : Panel);
                else if (Button(tile, "", selected ? new Color32(30, 74, 71, 255) : Panel))
                {
                    if (_session.CurrentPhase == Phase.Complete) OpenReview(position);
                    else _session.Select(position);
                }
                Fill(new Rect(tile.x, tile.y, 4, tile.height), LevelPalette.Of(review.Result?.level));
                Label(new Rect(tile.x + 15, tile.y + 9, 80, 53), position, 24, TextColor, true);
                Label(new Rect(tile.x + 91, tile.y + 10, 123, 51),
                    _session.MainBoxComplete(position) ? "已完成" : review.Result != null ? "待办主线" : "待诊断", 18, Muted);
            }
            Label(new Rect(32, 842, 932, 29), "等级   正常 / 关注 / 预警 / 严重     ·     保持架仅作结构展示",
                18, Muted);
            if (_session.Error != null) return;
            if (_session.CurrentPhase == Phase.Complete)
            {
                if (Button(new Rect(987, 752, 581, 71), "重新开始", Accent, Background))
                {
                    _bearing.Close();
                    _session.Restart();
                    if (station != null) station.ResetTraversal();
                }
            }
            else if (_session.CurrentPhase == Phase.Inspection)
            {
                bool ready = _session.CanSubmit;
                if (Button(new Rect(987, 752, 581, 71), ready ? "提交四箱并查看结算" : "完成四箱后统一提交",
                        ready ? Accent : Tile, ready ? Background : Muted) && ready)
                {
                    _bearing.Close();
                    _session.Submit();
                }
            }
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
