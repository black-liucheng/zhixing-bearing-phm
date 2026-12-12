using System;
using System.Collections;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    public class InspectionReview : MonoBehaviour
    {
        static readonly string[] Steps = { "inspect_outer", "inspect_inner", "inspect_rollers", "inspect_cage" };
        static readonly string[] Parts = { "外圈", "内圈", "滚动体", "保持架" };
        static readonly string[] PartChecks = { "观察外圈滚道表面", "观察内圈滚道表面",
            "比较各滚动体的表面和形状", "观察保持架隔梁与兜孔" };
        static readonly string[] Findings = { "normal", "inner", "outer", "ball", "unknown" };
        static readonly string[] FindingNames = { "正常", "内圈", "外圈", "滚动体", "不确定" };

        ScenarioSession session;
        ScenarioSlot slot;
        BearingReviewView preview;
        int generation, selected = -1, finding = -1, final = -1;
        GUIStyle note;

        public ReviewSnapshot Snapshot { get; private set; }
        public bool IsBusy { get; private set; }
        public bool IsOpen => session != null;
        public string Error { get; private set; }
        public Renderer EvidenceRenderer => preview?.EvidenceRenderer;

        public void Open(ScenarioSession currentSession, ScenarioSlot currentSlot, AxleBoxPart box)
        {
            Close();
            session = currentSession;
            slot = currentSlot;
            try { preview = new BearingReviewView(box); }
            catch (InvalidOperationException exception) { Error = exception.Message; return; }
            preview.Apply(null, -1);
            Send((ready, failed) => ScenarioClient.OpenReview(session, slot, ready, failed));
        }

        public void Close()
        {
            ++generation;
            preview?.Dispose();
            preview = null;
            session = null;
            slot = null;
            Snapshot = null;
            Error = null;
            IsBusy = false;
            selected = finding = final = -1;
        }

        void OnDestroy() => Close();

        public void PerformStep(string step)
        {
            if (Snapshot == null || Snapshot.Revealed || IsBusy || Snapshot.HasStep(step)) return;
            Send((ready, failed) => ScenarioClient.RecordReviewStep(session, slot, Snapshot, step, ready, failed),
                Array.IndexOf(Steps, step));
        }

        public void SubmitFinding(string value)
        {
            if (Snapshot?.state != "evidence_recorded" || IsBusy || Array.IndexOf(Findings, value) < 0) return;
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
            Snapshot = result;
            if (part >= 0) selected = part;
            preview.Apply(Snapshot, selected);
        }

        public void Draw(GUIStyle line, Action close)
        {
            if (note == null)
                note = new GUIStyle(GUI.skin.label) { font = line.font, fontSize = 15, wordWrap = true,
                    normal = { textColor = new Color32(190, 216, 228, 255) } };
            GUILayout.Label("人工拆检复核     /     " + slot?.position, line);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(356));
            if (preview?.Image != null)
            {
                var viewport = GUILayoutUtility.GetRect(356f, 270f);
                GUI.DrawTexture(viewport, preview.Image, ScaleMode.ScaleToFit);
            }
            if (selected >= 0 && Snapshot?.Revealed != true)
            {
                GUILayout.Label("当前观察     " + Parts[selected], line);
                GUILayout.Label(PartChecks[selected], note);
            }
            if (Snapshot?.Revealed == true)
                GUILayout.Label(EvidenceRenderer != null ? "红色部件对应揭示的模拟损伤" : "完整轴承预览", note);
            GUILayout.EndVertical();
            GUILayout.Space(20);

            GUILayout.BeginVertical();
            if (Snapshot != null)
            {
                var diagnosis = Snapshot.diagnosis;
                GUILayout.Label("AI 初诊     " + NameOf(diagnosis.label_pred) + "     置信度 " + diagnosis.confidence.ToString("P2"), line);
                if (Snapshot.Revealed) DrawRevealed(line);
                else DrawSteps(line);
            }
            if (!string.IsNullOrEmpty(Error)) GUILayout.Label(Error, note);
            if (IsBusy) GUILayout.Label("正在保存复核进度…", note);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("返回终端    [Esc]", GUILayout.Height(32))) close();
        }

        void DrawSteps(GUIStyle line)
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !IsBusy;
            switch (Snapshot.state)
            {
                case "not_started":
                    GUILayout.Label("先移开轴箱外罩", line);
                    if (GUILayout.Button("打开外罩", GUILayout.Height(34))) PerformStep("open_cover");
                    break;
                case "cover_opened":
                    GUILayout.Label("外罩已打开", line);
                    if (GUILayout.Button("暴露并展开轴承", GUILayout.Height(34))) PerformStep("expose_bearing");
                    break;
                case "bearing_exposed":
                case "component_inspection":
                    int inspected = 0;
                    GUILayout.Label("逐个检查四个零件", line);
                    for (int i = 0; i < Parts.Length; i++)
                    {
                        bool done = Snapshot.HasStep(Steps[i]);
                        if (done) inspected++;
                        if (GUILayout.Button(Parts[i] + (done ? "    已查看" : "    查看"), GUILayout.Height(32)))
                        {
                            if (done) { selected = i; preview.Apply(Snapshot, i); }
                            else PerformStep(Steps[i]);
                        }
                    }
                    GUI.enabled = enabled && !IsBusy && inspected == Parts.Length;
                    if (GUILayout.Button("记录检查完成", GUILayout.Height(34))) PerformStep("record_evidence");
                    break;
                case "evidence_recorded":
                    GUILayout.Label("选择你的人工判断", line);
                    finding = GUILayout.SelectionGrid(finding, FindingNames, 3, GUILayout.Height(64));
                    GUI.enabled = enabled && !IsBusy && finding >= 0;
                    if (GUILayout.Button("提交判断并揭示证据", GUILayout.Height(34))) SubmitFinding(Findings[finding]);
                    break;
            }
            GUI.enabled = enabled;
        }

        void DrawRevealed(GUIStyle line)
        {
            GUILayout.Label("人工判断     " + NameOf(Snapshot.operator_finding) +
                (Snapshot.operator_correct ? "    与真值一致" : "    与真值不一致"), line);
            GUILayout.Label("场次真值     " + NameOf(Snapshot.label_true), line);
            GUILayout.Label("仿真拆检证据由案例标签映射生成。CNN 初诊依据振动波形。", note);
            if (!string.IsNullOrEmpty(Snapshot.final_finding))
            {
                GUILayout.Label("复核后结论     " + NameOf(Snapshot.final_finding), line);
                return;
            }
            GUILayout.Label("记录复核后的结论", line);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !IsBusy;
            final = GUILayout.SelectionGrid(final, FindingNames, 3, GUILayout.Height(64));
            GUI.enabled = enabled && !IsBusy && final >= 0;
            if (GUILayout.Button("保存复核后结论", GUILayout.Height(34))) FinalizeFinding(Findings[final]);
            GUI.enabled = enabled;
        }

        static string NameOf(string finding) => finding == "unknown" ? "不确定" : LabelCN.Of(finding);
    }
}
