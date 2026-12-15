using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public partial class InspectionReview : MonoBehaviour
    {
        static readonly string[] Steps = { "inspect_outer", "inspect_inner", "inspect_rollers", "inspect_cage" };
        static readonly string[] PartIds = { "outer", "inner", "rollers", "cage" };
        static readonly string[] Parts = { "外圈", "内圈", "滚动体", "保持架" };
        static readonly string[] PartChecks = { "观察滚道两侧及承载区", "转动套圈，观察滚道和边缘",
            "比较各滚动体的表面和排列", "观察保持架隔梁与兜孔" };
        static readonly string[] Findings = { "normal", "inner", "outer", "ball", "unknown" };
        static readonly string[] FindingNames = { "正常", "内圈", "外圈", "滚动体", "不确定" };
        static readonly string[] Tools = { "三维观察", "时频图", "包络谱" };
        static readonly string[] SectionPlanes = { "纵切（沿车轴）", "横切（垂直车轴）" };
        static readonly string[] SectionParts = { "外壳", "外圈", "内圈", "滚动体", "保持架" };
        static readonly Color Muted = new Color32(167, 194, 204, 255);
        static readonly Color Accent = new Color32(117, 219, 220, 255);
        static readonly Color Border = new Color32(50, 74, 84, 255);
        static readonly Color ReferenceLine = new Color32(255, 203, 117, 255);
        static readonly Color ActualLine = new Color32(102, 237, 231, 255);

        readonly Dictionary<int, ReviewSignalView> charts = new Dictionary<int, ReviewSignalView>();
        readonly Dictionary<int, string> chartErrors = new Dictionary<int, string>();
        readonly HashSet<int> loadingCharts = new HashSet<int>();
        ScenarioSession session;
        ScenarioSlot slot;
        BearingReviewView preview;
        AxleBoxPart sourceBox;
        internal MotionLesson Lesson { get; private set; }
        internal static readonly bool MotionEnabled = Environment.GetEnvironmentVariable("ZHIXING_STATIC_SECTION") != "1" &&
            Array.IndexOf(Environment.GetCommandLineArgs(),"-static-section")<0;

        internal void StartLesson()
        {
            if (!MotionEnabled || (!InSection && Snapshot?.practice?.phase!="done") || Lesson!=null || IsBusy) return;
            EndDrag();
            try { Lesson=new MotionLesson(sourceBox); }
            catch (Exception ex)
            {
                Debug.LogWarning("[Motion] "+ex);
                Error="运转示意暂不可用，可继续静态剖面检查。";
            }
        }
        internal void StopLesson()
        {
            Lesson?.Dispose();
            Lesson=null;
        }
        void Update()
        {
            if (Lesson!=null && !Lesson.Manual) Lesson.Tick(Time.unscaledDeltaTime);
        }
        int generation, selected = -1, finding = -1, final = -1, tool;
        int dragged = -1, dragButton = -1, dragControl;
        bool showSectionAxis, lens;
        GUIStyle note, heading, small, progress, card, selectedCard;

        public ReviewSnapshot Snapshot { get; private set; }
        public bool IsBusy { get; private set; }
        public bool IsOpen => session != null;
        public string Error { get; private set; }
        public Renderer EvidenceRenderer => preview?.EvidenceRenderer;
        public ReviewSignal CurrentSignal => charts.TryGetValue(selected, out var chart) ? chart.Data : null;
        public bool InSection => preview?.IsSection == true;
        bool Exposed => Snapshot?.HasStep("expose_bearing") == true;

        public void Open(ScenarioSession currentSession, ScenarioSlot currentSlot, AxleBoxPart box)
        {
            Close();
            session = currentSession;
            slot = currentSlot;
            sourceBox = box;
            try { preview = new BearingReviewView(box); }
            catch (InvalidOperationException exception) { Error = exception.Message; return; }
            preview.Apply(null, -1);
            Send((ready, failed) => ScenarioClient.OpenReview(session, slot, ready, failed));
        }

        public void Close()
        {
            ClearPractice();
            StopLesson();
            sourceBox = null;
            ++generation;
            EndDrag();
            foreach (var chart in charts.Values) chart.Dispose();
            charts.Clear();
            chartErrors.Clear();
            loadingCharts.Clear();
            preview?.Dispose();
            preview = null;
            session = null;
            slot = null;
            Snapshot = null;
            Error = null;
            IsBusy = false;
            selected = finding = final = -1;
            tool = 0;
            showSectionAxis = lens = false;
        }

        void OnDestroy() => Close();

        public void SelectPart(int index)
        {
            if (!Exposed || index < 0 || index >= Parts.Length || IsBusy) return;
            if (index!=selected) Compare(false);
            selected = index;
            if (preview.IsFocused) preview.Focus(index);
            preview.Apply(Snapshot, selected);
            if (!Snapshot.HasStep(Steps[index])) PerformStep(Steps[index]);
            else if (tool != 0) EnsureSignal();
        }

        public void ToggleFocus()
        {
            if (Exposed && selected >= 0) preview.Focus(preview.IsFocused ? -1 : selected);
        }

        public void ShowTool(int index)
        {
            if (index != tool)
            {
                EndDrag();
                if(charts.TryGetValue(selected,out var current)) current.ResetRange();
            }
            tool = index;
            if (tool != 0) EnsureSignal();
        }

        public void ShowSectionPlane(bool transverse) => preview?.ShowSectionPlane(transverse);

        internal void OrbitSection(Vector2 delta) => preview?.RotateSection(delta);

        public void ToggleSectionAxis() => showSectionAxis = !showSectionAxis;

        public void PerformStep(string step)
        {
            if (InPractice || Lesson!=null || Snapshot == null || Snapshot.Revealed || IsBusy || Snapshot.HasStep(step)) return;
            Send((ready, failed) => ScenarioClient.RecordReviewStep(session, slot, Snapshot, step, ready, failed),
                Array.IndexOf(Steps, step));
        }

        public void SubmitFinding(string value)
        {
            if (InPractice || Snapshot?.state != "evidence_recorded" || IsBusy || Array.IndexOf(Findings, value) < 0) return;
            Send((ready, failed) => ScenarioClient.RevealReview(session, slot, Snapshot, value, ready, failed));
        }

        public void FinalizeFinding(string value)
        {
            if (Snapshot?.Revealed != true || !string.IsNullOrEmpty(Snapshot.final_finding) || IsBusy ||
                Array.IndexOf(Findings, value) < 0) return;
            Send((ready, failed) => ScenarioClient.FinalizeReview(session, slot, Snapshot, value, ready, failed));
        }

        void Send(Func<Action<ReviewSnapshot>, Action<string>, IEnumerator> request, int part = -1)
        {
            IsBusy = true;
            Error = null;
            StartCoroutine(Complete(request, generation, part));
        }

        IEnumerator Complete(Func<Action<ReviewSnapshot>, Action<string>, IEnumerator> request, int attempt, int part)
        {
            ReviewSnapshot result = null;
            string error = null;
            yield return request(snapshot => result = snapshot, message => error = message);
            if (attempt != generation) yield break;
            IsBusy = false;
            Error = error;
            if (result == null) yield break;
            bool opened=Snapshot?.state=="not_started" && result.state=="cover_opened";
            Snapshot = result;
            if(opened) GetComponent<DepotAudio>()?.Click(true);
            if (part >= 0) selected = part;
            try
            {
                if(preview.Healthy) preview.Compare(false,Snapshot,selected);
                else preview.Apply(Snapshot,selected);
            }
            catch (InvalidOperationException exception) { Error = exception.Message; }
            if(InPractice) SyncBoard();
            if (tool != 0) EnsureSignal();
        }

        void EnsureSignal()
        {
            if (selected < 0 || Snapshot?.HasStep(Steps[selected]) != true || charts.ContainsKey(selected)
                || chartErrors.ContainsKey(selected) || !loadingCharts.Add(selected)) return;
            StartCoroutine(LoadSignal(selected, generation));
        }

        IEnumerator LoadSignal(int part, int attempt)
        {
            ReviewSignal result = null;
            string error = null;
            yield return ScenarioClient.ReadReviewSignal(session, slot, Snapshot, PartIds[part],
                data => result = data, message => error = message);
            if (generation != attempt) yield break;
            loadingCharts.Remove(part);
            if (result == null) chartErrors[part] = error ?? "图谱暂不可用";
            else charts[part] = new ReviewSignalView(result);
        }

        public void Draw(GUIStyle line, Action close, Action openWorkflow, float width, float height)
        {
            PrepareStyles(line);
            if (Lesson!=null)
            {
                if (Lesson.Draw(width,height)) StopLesson();
                return;
            }
            if (InPractice) { DrawPractice(close); return; }
            GUILayout.BeginHorizontal();
            GUILayout.Label("轴箱拆检台   /   " + slot?.position, heading);
            GUILayout.FlexibleSpace();
            if(slot!=null) GUILayout.Label($"CWRU  {(slot.synthetic?"加噪派生":"原始记录")}    /    {slot.sampling_rate} Hz    ·    外观为教学仿真",small,GUILayout.Height(32));
            if (Snapshot != null)
                GUILayout.Label(InSection ? "装配剖面" : Snapshot.Revealed ? "已揭示" : $"已查零件 {InspectedCount()} / {Parts.Length}",
                    progress, GUILayout.Width(128), GUILayout.Height(32));
            GUILayout.EndHorizontal();
            var rule = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true));
            Fill(rule, Border);
            GUILayout.Space(9);

            float left = Mathf.Clamp(width * 0.57f, 300, width - 274);
            float right = width - left - 18;
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(left));
            float viewportHeight = Mathf.Max(198, height - 182);
            if (InSection) DrawSectionBench(left, viewportHeight);
            else DrawBench(left, viewportHeight);
            GUILayout.EndVertical();
            GUILayout.Space(18);

            GUILayout.BeginVertical(GUILayout.Width(right));
            if (Snapshot != null)
            {
                var diagnosis = Snapshot.diagnosis;
                GUILayout.Label("AI 初诊   " + NameOf(diagnosis.label_pred) + "   " + diagnosis.confidence.ToString("P2"), line);
                if (InSection)
                {
                    DrawSectionKey();
                    if(MotionEnabled && !IsBusy && GUILayout.Button("运转演示    /    独立教学",selectedCard,GUILayout.Height(35)))
                        StartLesson();
                    GUILayout.Label("拖动查看装配关系，切换轴线可比较滚子姿态。",note);
                }
                if (Exposed) DrawPartSelector(right);
                if (tool!=0 && Exposed && selected>=0) SignalPanel(right);
                else if (preview.Healthy) GUILayout.Label("点击「返回被检件」继续检查。", note);
                else if (Snapshot.Revealed) DrawRevealed(line, openWorkflow);
                else DrawSteps(line);
            }
            if (!string.IsNullOrEmpty(Error))
            {
                GUILayout.Label(Error, note);
                if(Snapshot==null && !IsBusy && preview!=null && GUILayout.Button("重试加载",GUILayout.Height(30)))
                    Send((ready, failed) => ScenarioClient.OpenReview(session, slot, ready, failed));
            }
            if (IsBusy) GUILayout.Label("正在保存复核进度…", note);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("返回终端  [Esc]", GUILayout.Height(32))) close();
        }

        void PrepareStyles(GUIStyle line)
        {
            if (note != null) return;
            note = new GUIStyle(GUI.skin.label) { font = line.font, fontSize = 15, wordWrap = true,
                normal = { textColor = Muted } };
            heading = new GUIStyle(line) { fontSize = 22, fixedHeight = 32 };
            small = new GUIStyle(note) { fontSize = 13, wordWrap = false };
            progress = new GUIStyle(note) { wordWrap = false, alignment = TextAnchor.MiddleRight };
            card = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = 15,
                padding = new RectOffset(9, 6, 2, 2) };
            selectedCard = new GUIStyle(card) { normal = { textColor = Accent }, hover = { textColor = Accent } };
        }

        void DrawBench(float width, float height)
        {
            bool enabled=GUI.enabled;
            GUI.enabled=enabled && Exposed && selected>=0;
            var next=GUILayout.Toolbar(tool,Tools,GUILayout.Height(30));
            if(next!=tool) ShowTool(next);
            GUI.enabled=enabled;
            bool rollerDetail=preview?.IsRollerFocused==true;
            var viewport=GUILayoutUtility.GetRect(width,height-(rollerDetail?34:0));
            Fill(viewport,new Color32(16,29,36,255));
            if(preview?.Image!=null)
            {
                Rect image=Fit(viewport,(float)preview.Image.width/preview.Image.height);
                GUI.DrawTexture(image,preview.Image);
                HandleViewport(image);
                if(Exposed) Lens(image);
            }
            GUILayout.BeginHorizontal();
            GUI.enabled=enabled && Exposed && selected>=0;
            if(GUILayout.Button(preview?.IsFocused==true?"返回全部分件":"聚焦选中件",GUILayout.Height(28))) ToggleFocus();
            ComparisonControls();
            GUI.enabled=enabled && preview!=null;
            if(GUILayout.Button("复位视图",GUILayout.Height(28))) preview.ResetView();
            GUI.enabled=enabled;
            GUILayout.EndHorizontal();
            if(rollerDetail)
            {
                GUILayout.BeginHorizontal();
                if(GUILayout.Button("上一颗",GUILayout.Height(25))) preview.ChangeRoller(-1);
                GUILayout.Label($"滚子 {preview.RollerIndex+1} / {preview.RollerCount}",small,GUILayout.Width(92));
                if(GUILayout.Button("下一颗",GUILayout.Height(25))) preview.ChangeRoller(1);
                GUILayout.EndHorizontal();
            }
            if(Exposed) GUILayout.Label("左拖移动   /   右拖旋转   /   滚轮缩放",note);
            else GUILayout.Label("先打开外罩观察剖面，再选择分件和图谱。",note);
        }

        internal void Compare(bool healthy)
        {
            if(preview==null || (!InSection && !Exposed)) return;
            preview.Compare(healthy,Snapshot,selected);
        }

        void ComparisonControls()
        {
            if(GUILayout.Button(preview?.Healthy==true?"返回被检件":"对照正常件",GUILayout.Height(28)))
                Compare(!preview.Healthy);
            if(GUILayout.Button(lens?"关闭局部镜":"局部镜 2×",GUILayout.Height(28))) lens=!lens;
        }

        void Lens(Rect image)
        {
            if(Event.current.type!=EventType.Repaint) return;
            if(preview.Healthy)
            {
                var box=new Rect(image.x+6,image.y+6,124,26);
                Fill(box,new Color32(21,80,83,255));
                GUI.Label(new Rect(box.x+8,box.y+2,115,23),"正常参考 · 同角度",small);
            }
            var mouse=Event.current.mousePosition;
            if(!lens || !image.Contains(mouse)) return;
            const float size=145;
            float u=Mathf.Min(.5f,size/(2*image.width)),v=Mathf.Min(.5f,size/(2*image.height));
            float x=Mathf.Clamp((mouse.x-image.x)/image.width-u*.5f,0,1-u);
            float y=Mathf.Clamp(1-(mouse.y-image.y)/image.height-v*.5f,0,1-v);
            var dest=new Rect(mouse.x<image.center.x?image.xMax-size-5:image.x+5,image.yMax-size-5,size,size);
            Fill(new Rect(dest.x-2,dest.y-2,size+4,size+4),Accent);
            GUI.DrawTextureWithTexCoords(dest,preview.Image,new Rect(x,y,u,v));
        }

        internal void ZoomSignal()
        {
            if(tool==2 && charts.TryGetValue(selected,out var chart)) chart.Zoom(0,22);
        }

        void SignalPanel(float width)
        {
            if(charts.TryGetValue(selected,out var current))
            {
                var chart=GUILayoutUtility.GetRect(width,222);
                current.Draw(chart,tool==2,small);
                float spacing=tool==2?current.Data.resolution_hz:current.Data.frequency_hz[1]-current.Data.frequency_hz[0];
                GUILayout.Label($"当前轴箱  /  {current.Data.rpm} rpm   ·   频率间距 {spacing:F2} Hz",small);
                GUILayout.BeginHorizontal();
                if(GUILayout.Button("复位图谱",GUILayout.Height(30))) current.ResetRange();
                if(GUILayout.Button("返回检查",GUILayout.Height(30))) ShowTool(0);
                GUILayout.EndHorizontal();
            }
            else if(chartErrors.TryGetValue(selected,out var error))
            {
                GUILayout.Label(error,note);
                if(GUILayout.Button("重试图谱",GUILayout.Height(30))) {chartErrors.Remove(selected); EnsureSignal();}
            }
            else GUILayout.Label("正在读取当前轴箱的图谱…",note);
        }

        void DrawSectionBench(float width, float height)
        {
            int orientation = preview.IsTransverse ? 1 : 0;
            int next = GUILayout.Toolbar(orientation, SectionPlanes, GUILayout.Height(30));
            if (next != orientation) ShowSectionPlane(next == 1);
            var viewport = GUILayoutUtility.GetRect(width, height);
            Fill(viewport, new Color32(13, 24, 31, 255));
            if (preview.Image != null)
            {
                Rect image = Fit(viewport, (float)preview.Image.width / preview.Image.height);
                GUI.DrawTexture(image, preview.Image);
                if (showSectionAxis && Event.current.type == EventType.Repaint) DrawSectionAxis(image);
                HandleViewport(image);
                Lens(image);
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(showSectionAxis ? "隐藏轴线对照" : "显示轴线对照", GUILayout.Height(28)))
                ToggleSectionAxis();
            ComparisonControls();
            if (GUILayout.Button("复位视图", GUILayout.Height(28))) preview.ResetView();
            GUILayout.EndHorizontal();
            GUILayout.Label("拖拽旋转  ·  滚轮缩放", note);
        }

        void DrawSectionKey()
        {
            GUILayout.Space(6);
            for (int i = 0; i < SectionParts.Length; i++)
            {
                GUILayout.BeginHorizontal();
                var chip = GUILayoutUtility.GetRect(12, 26, GUILayout.Width(12), GUILayout.Height(26));
                Fill(new Rect(chip.x, chip.y + 8, 12, 10), BearingSection.Colors[i]);
                GUILayout.Label(SectionParts[i], note, GUILayout.Height(26));
                GUILayout.EndHorizontal();
            }
            if (showSectionAxis)
            {
                GUILayout.Label("黄虚线  正常轴线    青实线  当前轴线", note);
            }
            GUILayout.Space(10);
        }

        void DrawSectionAxis(Rect image)
        {
            for (int i = 0; i < 2; i++)
            {
                bool actual = i == 0;
                if (!preview.ProjectRollerAxis(actual, out var from, out var to)) continue;
                var start = image.position + new Vector2(from.x * image.width, (1 - from.y) * image.height);
                var end = image.position + new Vector2(to.x * image.width, (1 - to.y) * image.height);
                var delta = end - start;
                if (actual) DrawLine(image, start, delta, ActualLine);
                else
                    for (int segment = 0; segment < 8; segment++)
                        DrawLine(image, start + delta * (segment / 8f), delta * 0.078f, ReferenceLine);
            }
        }

        static void DrawLine(Rect viewport, Vector2 from, Vector2 delta, Color color)
        {
            int length = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y))));
            for (int i = 0; i <= length; i++)
            {
                var point = from + delta * (i / (float)length);
                if (viewport.Contains(point))
                    Fill(new Rect(Mathf.Floor(point.x) - 1, Mathf.Floor(point.y) - 1, 2, 2), color);
            }
        }

        void DrawPartSelector(float width)
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !IsBusy;
            for (int row = 0; row < 2; row++)
            {
                GUILayout.BeginHorizontal();
                for (int col = 0; col < 2; col++)
                {
                    int i = 2 * row + col;
                    string status = Snapshot.HasStep(Steps[i]) ? "  已查" : "";
                    if (GUILayout.Button(Parts[i] + status, i == selected ? selectedCard : card,
                        GUILayout.Width((width - 8) / 2), GUILayout.Height(32)))
                        SelectPart(i);
                }
                GUILayout.EndHorizontal();
            }
            GUI.enabled = enabled;
            if (selected < 0) return;
            GUILayout.Label(PartChecks[selected], note);
            var cues = Snapshot.observations;
            var obs = cues == null ? null : Array.Find(cues, found => found?.step == Steps[selected]);
            if (preview.Healthy) GUILayout.Label("当前显示正常参考件，图谱仍来自被检轴箱。", note);
            else if (obs != null)
            {
                string cue;
                switch (obs.surface)
                {
                    case "local_pits": cue = "内侧滚道的局部金属呈片状脱落"; break;
                    case "surface_line": cue = "细裂线穿过端肩，延伸到内孔"; break;
                    case "scored_surface": cue = "个别滚子端面有弧形擦伤，排列略有偏斜"; break;
                    default: cue = "预览表面均匀"; break;
                }
                GUILayout.Label("仿真外观   " + cue, note);
            }
            GUILayout.Space(7);
        }

        void DrawSteps(GUIStyle line)
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !IsBusy && !preview.Healthy;
            switch (Snapshot.state)
            {
                case "not_started":
                    if(Snapshot.practice?.protocol!="tools-v1" && GUILayout.Button("工具与复装练习    /    可选",selectedCard,GUILayout.Height(39)))
                        Practice("start");
                    if (GUILayout.Button("打开外罩", GUILayout.Height(35))) PerformStep("open_cover");
                    break;
                case "cover_opened":
                    if (GUILayout.Button("完成剖面观察", GUILayout.Height(35))) PerformStep("inspect_section");
                    break;
                case "section_inspected":
                    if (GUILayout.Button("展开轴承，逐件检查", GUILayout.Height(35))) PerformStep("expose_bearing");
                    break;
                case "bearing_exposed":
                case "component_inspection":
                    GUI.enabled = enabled && !IsBusy && InspectedCount() == Parts.Length;
                    if (GUILayout.Button("记录检查完成", GUILayout.Height(35))) PerformStep("record_evidence");
                    break;
                case "evidence_recorded":
                    if(Snapshot.practice?.phase=="done")
                    {
                        GUILayout.Label("已复装  ·  6 件归位",note);
                        if(MotionEnabled && GUILayout.Button("复装后运转演示",GUILayout.Height(30))) StartLesson();
                    }
                    GUILayout.Label("选择你的人工判断", line);
                    finding = GUILayout.SelectionGrid(finding, FindingNames, 3, GUILayout.Height(62));
                    GUI.enabled = enabled && !IsBusy && finding >= 0;
                    if (GUILayout.Button("提交判断并揭示证据", GUILayout.Height(35))) SubmitFinding(Findings[finding]);
                    break;
            }
            GUI.enabled = enabled;
        }

        void DrawRevealed(GUIStyle line, Action openWorkflow)
        {
            GUILayout.Label("人工判断   " + NameOf(Snapshot.operator_finding) +
                (Snapshot.operator_correct ? "   与真值一致" : "   与真值不一致"), line);
            GUILayout.Label("场次真值   " + NameOf(Snapshot.label_true), line);
            GUILayout.Label("外观为案例仿真，图谱来自本局轴箱波形。", note);
            if (!string.IsNullOrEmpty(Snapshot.final_finding))
            {
                GUILayout.Label("复核后结论   " + NameOf(Snapshot.final_finding), line);
                if (GUILayout.Button("进入处置与工单", GUILayout.Height(35))) openWorkflow();
                return;
            }
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !IsBusy;
            final = GUILayout.SelectionGrid(final, FindingNames, 3, GUILayout.Height(62));
            GUI.enabled = enabled && !IsBusy && final >= 0;
            if (GUILayout.Button("保存复核后结论", GUILayout.Height(35))) FinalizeFinding(Findings[final]);
            GUI.enabled = enabled;
        }

        void HandleViewport(Rect image)
        {
            var evt = Event.current;
            int control = GUIUtility.GetControlID(FocusType.Passive, image);
            if (GUIUtility.hotControl == control && dragControl == control)
            {
                if (evt.type == EventType.MouseDrag)
                {
                    if (InSection) OrbitSection(evt.delta);
                    else if (dragButton == 0) preview.MovePart(dragged, new Vector2(evt.delta.x / image.width, evt.delta.y / image.height));
                    else preview.RotatePart(dragged, evt.delta);
                    evt.Use();
                }
                else if (evt.type == EventType.MouseUp && evt.button == dragButton)
                {
                    EndDrag();
                    evt.Use();
                }
                return;
            }
            if (!image.Contains(evt.mousePosition)) return;
            if (evt.type == EventType.ScrollWheel)
            {
                preview.AdjustZoom(evt.delta.y);
                evt.Use();
            }
            if (preview.Healthy && !InSection && !preview.IsFocused) return;
            if (evt.type != EventType.MouseDown || (evt.button != 0 && evt.button != 1) || IsBusy) return;
            if (InSection)
            {
                GUIUtility.hotControl = dragControl = control;
                dragButton = evt.button;
                evt.Use();
                return;
            }
            if (!Exposed) return;
            Vector2 local = evt.mousePosition - image.position;
            int hit = preview.Pick(new Vector2(local.x / image.width, local.y / image.height));
            int part = evt.button == 1 && selected >= 0 ? selected : hit;
            if (part < 0) return;
            if (part!=selected) SelectPart(part);
            GUIUtility.hotControl = dragControl = control;
            dragged = part;
            dragButton = evt.button;
            evt.Use();
        }

        void EndDrag()
        {
            if (dragControl != 0 && GUIUtility.hotControl == dragControl) GUIUtility.hotControl = 0;
            dragControl = 0;
            dragged = dragButton = -1;
        }

        int InspectedCount()
        {
            int count = 0;
            foreach (var step in Steps) if (Snapshot.HasStep(step)) count++;
            return count;
        }

        static Rect Fit(Rect rect, float aspect)
        {
            float width = Mathf.Min(rect.width, rect.height * aspect);
            float height = width / aspect;
            return new Rect(rect.center.x - width / 2, rect.center.y - height / 2, width, height);
        }

        static void Fill(Rect rect, Color color)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        static string NameOf(string finding) => finding == "unknown" ? "不确定" : LabelCN.Of(finding);
    }
}
