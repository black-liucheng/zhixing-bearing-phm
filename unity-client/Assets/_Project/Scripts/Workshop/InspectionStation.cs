using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using Zhixing.Data;
using Zhixing.Flow;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    [RequireComponent(typeof(BogieController))]
    public class InspectionStation : MonoBehaviour
    {
        public enum View { Menu, Walking, Terminal, Paused, Review, Workflow }
        public View CurrentView { get; private set; }
        public AxleBoxPart OpenBox { get; private set; }
        public CaseData Result { get; private set; }
        public LiveDiagnosis LiveResult { get; private set; }
        public string DiagnosisError { get; private set; }
        public bool IsDiagnosing { get; private set; }
        int diagnosisAttempt;
        public ScenarioSession Session { get; private set; }
        public InspectionReview Review { get; private set; }
        public InspectionWorkflow Workflow { get; private set; }
        public string VisitError { get; private set; }
        readonly Dictionary<string, LiveDiagnosis> diagnosedBoxes = new Dictionary<string, LiveDiagnosis>();
        public string ScenarioError { get; private set; }
        public bool IsCreatingScenario { get; private set; }
        public ScenarioSlot OpenSlot => Session?.FindSlot(OpenBox?.position);

        static readonly string[] ModeIds = { "balanced", "random", "fixed_demo" };
        static readonly string[] ModeNames = { "四类均衡", "随机抽样", "固定演示" };
        bool scenarioMenu;
        int selectedMode;
        string seedText = "20261211";

        [SerializeField] Transform bogieModel;

        InspectionPlayer player;
        BogieController bogie;
        Camera overview;
        GameObject bay;
        Vector3 spawn, firstHousing;
        AxleBoxPart hover;
        CaseData pendingReplay;
        Font font;
        GUIStyle panelText, menuHeading, menuNote;
        float priorTimeScale;
        CursorLockMode priorLock;
        bool priorCursorVisible;
        float frameTime;
        int lockFrame;

        void Awake()
        {
            bogie = GetComponent<BogieController>();
            Review = gameObject.AddComponent<InspectionReview>();
            Workflow = gameObject.AddComponent<InspectionWorkflow>();
            bogie.DiagnosisCompleted += OnReplay;
            scenarioMenu = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-inspection-port") >= 0;
        }

        void Start()
        {
            if (InspectionAcceptance.TryStart(this)) return;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-inspection-replay") >= 0) Enter();
        }

        public void Enter()
        {
            if (CurrentView != View.Menu || IsCreatingScenario) return;
            ScenarioError = null;
            bogie.ApplyCases();
            bogie.SelectDefault();
            EnterWorkshop();
        }

        public void StartScenario(string mode, string seedValue)
        {
            if (CurrentView != View.Menu || IsCreatingScenario) return;
            ScenarioError = null;
            if (!int.TryParse(seedValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seed))
            {
                ScenarioError = "请输入 32 位整数种子";
                return;
            }
            IsCreatingScenario = true;
            StartCoroutine(CreateScenario(mode, seed));
        }

        IEnumerator CreateScenario(string mode, int seed)
        {
            yield return ScenarioClient.Create(mode, seed, session => Session = session, error => ScenarioError = error);
            IsCreatingScenario = false;
            if (Session != null) EnterWorkshop();
        }

        void EnterWorkshop()
        {
            overview = Camera.main;
            if (overview == null) return;
            priorLock = Cursor.lockState;
            priorCursorVisible = Cursor.visible;
            overview.gameObject.SetActive(false);
            if (bay == null)
            {
                bay = new GameObject("Inspection bay");
                bay.transform.SetParent(transform, false);
                var boxes = bogieModel.GetComponentsInChildren<AxleBoxPart>();
                var bounds = InspectionBay.Build(bay.transform, bogieModel, boxes);
                firstHousing = System.Array.Find(boxes, box => box.position == "1L").bodyRenderer.bounds.center;
                float side = Mathf.Sign(firstHousing.x - bounds.center.x);
                float edge = side < 0 ? bounds.min.x : bounds.max.x;
                spawn = new Vector3(edge + side * 1.65f, 0.04f, firstHousing.z);
                var rig = new GameObject("Inspector");
                rig.transform.SetParent(bay.transform, false);
                player = rig.AddComponent<InspectionPlayer>();
            }
            bay.SetActive(true);
            player.Spawn(spawn, firstHousing);
            SetView(View.Walking);
        }

        void Update()
        {
            if (CurrentView == View.Menu || InspectionAcceptance.Running) return;
            if (CurrentView == View.Walking) frameTime = Mathf.Lerp(frameTime, Time.unscaledDeltaTime, 0.08f);
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (CurrentView == View.Walking) Pause();
                else if (CurrentView == View.Review) CloseReview();
                else if (CurrentView == View.Workflow) CloseWorkflow();
                else Resume();
                return;
            }
            if (CurrentView == View.Terminal && Input.GetKeyDown(KeyCode.E)) { Resume(); return; }
            if (CurrentView != View.Walking) return;
            if (Session != null && Input.GetKeyDown(KeyCode.Tab)) { OpenWorkflow(); return; }
            // Locking the cursor can recenter the system pointer on the next frame.
            var look = Time.frameCount > lockFrame + 1
                ? new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) : Vector2.zero;
            player.Walk(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), look, Time.deltaTime);
            SetHover(player.Aim());
            if (Input.GetKeyDown(KeyCode.E)) Interact();
        }

        public void Interact()
        {
            if (CurrentView != View.Walking) return;
            var part = player.Aim();
            if (part == null) return;
            OpenBox = part;
            Result = null;
            if (Session == null) bogie.Select(part);
            if (Session != null && diagnosedBoxes.TryGetValue(part.position, out var diagnosis))
                LiveResult = diagnosis;
            SetView(View.Terminal);
            if (Session != null) ReadSlot();
        }

        void ReadSlot()
        {
            var session = Session;
            var slot = OpenSlot;
            VisitError = null;
            StartCoroutine(ScenarioClient.Visit(session, slot, _ => { }, message =>
            {
                if (session == Session && OpenSlot == slot) VisitError = message;
            }));
        }

        public void OpenWorkflow()
        {
            if (Session == null) return;
            if (CurrentView == View.Review)
            {
                if (string.IsNullOrEmpty(Review.Snapshot?.final_finding)) return;
                Review.Close();
            }
            else if (CurrentView != View.Walking && CurrentView != View.Terminal) return;
            Workflow.Open(Session, OpenSlot?.position);
            SetView(View.Workflow);
        }

        public void CloseWorkflow()
        {
            if (CurrentView != View.Workflow) return;
            Workflow.Close();
            SetView(OpenBox == null ? View.Walking : View.Terminal);
        }

        public void RunReplay()
        {
            if (Session == null && CurrentView == View.Terminal && bogie.CurrentBox == OpenBox && !bogie.IsRunning)
            {
                pendingReplay = bogie.CurrentCase;
                bogie.RunDiagnosis();
            }
        }

        public void RunLiveDiagnosis()
        {
            if (CurrentView != View.Terminal || OpenSlot == null || IsDiagnosing) return;
            LiveResult = null;
            DiagnosisError = null;
            IsDiagnosing = true;
            StartCoroutine(Diagnose(Session, OpenSlot, ++diagnosisAttempt));
        }

        IEnumerator Diagnose(ScenarioSession session, ScenarioSlot slot, int attempt)
        {
            LiveDiagnosis result = null;
            string error = null;
            yield return ScenarioClient.Diagnose(session, slot, data => result = data, message => error = message);
            // A response from a closed terminal must not affect another box or session.
            if (attempt != diagnosisAttempt) yield break;
            LiveResult = result;
            if (result != null) diagnosedBoxes[slot.position] = result;
            DiagnosisError = error;
            IsDiagnosing = false;
        }

        public void StartReview()
        {
            if (CurrentView != View.Terminal || OpenSlot == null || LiveResult == null || IsDiagnosing) return;
            Review.Open(Session, OpenSlot, OpenBox);
            SetView(View.Review);
        }

        public void CloseReview()
        {
            if (CurrentView != View.Review) return;
            Review.Close();
            SetView(View.Terminal);
        }

        void OnReplay(CaseData data)
        {
            if (CurrentView == View.Terminal && data == pendingReplay && data.position == OpenBox.position) Result = data;
            pendingReplay = null;
        }

        public void Pause()
        {
            if (CurrentView != View.Walking) return;
            priorTimeScale = Time.timeScale;
            Time.timeScale = 0;
            SetView(View.Paused);
        }

        public void Resume()
        {
            if (CurrentView == View.Menu || CurrentView == View.Walking) return;
            if (CurrentView == View.Paused) Time.timeScale = priorTimeScale;
            if (CurrentView == View.Review) Review.Close();
            if (CurrentView == View.Workflow) Workflow.Close();
            pendingReplay = null;
            OpenBox = null;
            Result = null;
            ++diagnosisAttempt;
            LiveResult = null;
            DiagnosisError = null;
            IsDiagnosing = false;
            SetView(View.Walking);
        }

        public void ReturnToMenu()
        {
            if (CurrentView == View.Menu) return;
            Resume();
            SetView(View.Menu);
            bay.SetActive(false);
            overview.gameObject.SetActive(true);
            Session = null;
            diagnosedBoxes.Clear();
            bogie.ClearReplay();
            Cursor.lockState = priorLock;
            Cursor.visible = priorCursorVisible;
        }

        void SetHover(AxleBoxPart part)
        {
            if (part == hover) return;
            if (hover != null) hover.SetHover(false);
            hover = part;
            if (hover != null) hover.SetHover(true);
        }

        void SetView(View view)
        {
            SetHover(null);
            CurrentView = view;
            bool walking = view == View.Walking && !InspectionAcceptance.Running;
            if (walking) lockFrame = Time.frameCount;
            Cursor.lockState = walking ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !walking;
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && CurrentView == View.Walking && !InspectionAcceptance.Running) Pause();
        }

        void OnDestroy()
        {
            bogie.DiagnosisCompleted -= OnReplay;
            if (CurrentView == View.Paused) Time.timeScale = priorTimeScale;
            if (CurrentView != View.Menu)
            {
                Cursor.lockState = priorLock;
                Cursor.visible = priorCursorVisible;
            }
            if (font != null) Destroy(font);
        }

        void OnGUI()
        {
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 18);
            var oldFont = GUI.skin.font;
            GUI.skin.font = font;
            float scale = Mathf.Clamp(Mathf.Min(Screen.width / 850f, Screen.height / 540f), 0.4f, 1.65f);
            var savedMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float width = Screen.width / scale, height = Screen.height / scale;
            if (CurrentView == View.Menu)
            {
                DrawMenu(height);
            }
            else if (CurrentView == View.Walking)
            {
                GUI.Box(new Rect(16, 16, 252, 32), Session == null ? "检修工位   /   离线回放" : "检修工位   /   服务端场次");
                if (Session != null)
                {
                    GUI.Box(new Rect(16, 54, 252, 30), "本局种子   " + Session.seed);
                    GUI.Box(new Rect(16, 90, 252, 30), "[Tab]  巡检进度与复盘");
                }
                GUI.Box(new Rect(16, height - 45, 360, 30), "WASD 移动     鼠标转向     Esc 暂停");
                GUI.DrawTexture(new Rect(width / 2 - 2, height / 2 - 2, 4, 4), Texture2D.whiteTexture);
                if (hover != null)
                    GUI.Box(new Rect(width / 2 - 115, height / 2 + 15, 230, 34), hover.position + " 轴箱    [E] 打开终端");
            }
            else
            {
                bool wide = CurrentView == View.Review || CurrentView == View.Workflow;
                float panelWidth = wide ? Mathf.Min(width - 24, 1008) : 410;
                float panelHeight = wide ? Mathf.Min(height - 20, 520) :
                    Session != null && CurrentView == View.Terminal ? 472 : 316;
                var panel = new Rect((width - panelWidth) / 2, (height - panelHeight) / 2, panelWidth, panelHeight);
                var tint = GUI.color;
                GUI.color = new Color(0.07f, 0.12f, 0.14f, 1f);
                GUI.DrawTexture(panel, Texture2D.whiteTexture);
                GUI.color = new Color(0.96f, 0.68f, 0.18f);
                GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, 4), Texture2D.whiteTexture);
                GUI.color = tint;
                if (panelText == null)
                    panelText = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, fixedHeight = 29,
                        alignment = TextAnchor.MiddleLeft, normal = { textColor = Color.white } };
                GUILayout.BeginArea(new Rect(panel.x + 18, panel.y + 12, panel.width - 36, panel.height - 24));
                if (CurrentView == View.Terminal) DrawTerminal();
                else if (CurrentView == View.Review) Review.Draw(panelText, CloseReview, OpenWorkflow, panel.width - 36, panel.height - 24);
                else if (CurrentView == View.Workflow) Workflow.Draw(panelText, panel.width - 36, CloseWorkflow);
                else DrawPause();
                GUILayout.EndArea();
            }
            GUI.matrix = savedMatrix;
            GUI.skin.font = oldFont;
        }

        void DrawMenu(float height)
        {
            if (!Application.isEditor && GUI.Button(new Rect(18, 16, 112, 32), "退出程序"))
                Application.Quit();
            if (!scenarioMenu)
            {
                if (GUI.Button(new Rect(18, height - 110, 210, 38), "服务端场次")) scenarioMenu = true;
                if (GUI.Button(new Rect(18, height - 62, 210, 44), "进入离线回放工位")) Enter();
                return;
            }

            if (menuHeading == null)
            {
                menuHeading = new GUIStyle(GUI.skin.label) { font = font, fontSize = 22,
                    alignment = TextAnchor.MiddleLeft, normal = { textColor = Color.white } };
                menuNote = new GUIStyle(menuHeading) { fontSize = 14, wordWrap = true, richText = false,
                    normal = { textColor = new Color32(183, 209, 216, 255) } };
            }
            var menu = new Rect(18, height - 322, 374, 304);
            var tint = GUI.color;
            GUI.color = new Color(0.07f, 0.12f, 0.14f, 0.97f);
            GUI.DrawTexture(menu, Texture2D.whiteTexture);
            GUI.color = new Color32(244, 174, 46, 255);
            GUI.DrawTexture(new Rect(menu.x, menu.y, menu.width, 4), Texture2D.whiteTexture);
            GUI.color = tint;
            GUILayout.BeginArea(new Rect(menu.x + 14, menu.y + 10, menu.width - 28, menu.height - 20));
            GUILayout.Label("轴箱检修训练", menuHeading, GUILayout.Height(32));
            GUILayout.Label("本机 CNN 诊断   /   人工拆检   /   工单复盘", menuNote, GUILayout.Height(25));
            GUILayout.Space(4);
            GUI.enabled = !IsCreatingScenario;
            selectedMode = GUILayout.Toolbar(selectedMode, ModeNames, GUILayout.Height(32));
            GUILayout.Label("场次种子   ·   保留相同种子可重复训练", menuNote, GUILayout.Height(27));
            seedText = GUILayout.TextField(seedText, 12, GUILayout.Height(28));
            if (GUILayout.Button(IsCreatingScenario ? "正在创建…" : "创建场次并进入工位", GUILayout.Height(33)))
                StartScenario(ModeIds[selectedMode], seedText);
            GUILayout.Label(ScenarioError ?? "进入工位后用 WASD 移动，靠近轴箱按 E。", menuNote, GUILayout.Height(44));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("返回入口", GUILayout.Height(30)))
            {
                ScenarioError = null;
                scenarioMenu = false;
            }
            GUI.enabled = true;
            GUILayout.EndArea();
        }

        void DrawTerminal()
        {
            GUILayout.Label("轴箱检查终端     /     " + OpenBox.position, panelText);
            GUILayout.Space(10);
            if (Session != null)
            {
                var slot = OpenSlot;
                GUILayout.Label("数据状态     已分配", panelText);
                GUILayout.Label(slot.synthetic ? "样本来源     CWRU 加噪派生" : "样本来源     CWRU 原始记录", panelText);
                GUILayout.Label("采样率         " + slot.sampling_rate + " Hz", panelText);
                GUILayout.Label("诊断模式     实时 CNN", panelText);
                if (LiveResult != null)
                {
                    var result = LiveResult;
                    var confidence = result.confidence.ToString("P2", CultureInfo.InvariantCulture);
                    GUILayout.Label("预测     " + LabelCN.Of(result.label_pred) + "      置信度 " + confidence, panelText);
                    GUILayout.Label("推理耗时     " + result.inference_ms.ToString("F2") + " ms", panelText);
                    GUILayout.Label(result.model_version, panelText);
                }
                if (!string.IsNullOrEmpty(DiagnosisError)) GUILayout.Label(DiagnosisError, panelText);
                if (!string.IsNullOrEmpty(VisitError) && GUILayout.Button("重读轴箱数据   " + VisitError)) ReadSlot();
                GUILayout.FlexibleSpace();
                GUI.enabled = !IsDiagnosing;
                if (GUILayout.Button(IsDiagnosing ? "正在运行 CNN…" : "运行 CNN 诊断", GUILayout.Height(34)))
                    RunLiveDiagnosis();
                GUI.enabled = LiveResult != null && !IsDiagnosing;
                if (GUILayout.Button("进入人工拆检", GUILayout.Height(34))) StartReview();
                GUI.enabled = true;
                if (GUILayout.Button("处置与工单   /   本局复盘", GUILayout.Height(34))) OpenWorkflow();
                if (GUILayout.Button("返回工位    [E / Esc]", GUILayout.Height(32))) Resume();
                return;
            }
            var data = bogie.FindCaseByPosition(OpenBox.position);
            GUILayout.Label("数据状态     " + (data == null ? "未绑定" : "已载入"), panelText);
            if (data != null) GUILayout.Label("样本来源     " + data.SourceCN, panelText);
            GUILayout.Label("诊断模式     已发布案例回放", panelText);
            GUILayout.Space(8);
            if (Result != null) GUILayout.Label("预测部位     " + Result.PredCN + "      置信度 " + Result.ConfidenceText, panelText);
            GUILayout.FlexibleSpace();
            GUI.enabled = data != null && !bogie.IsRunning;
            if (GUILayout.Button(bogie.IsRunning ? "正在读取回放…" : "运行诊断回放", GUILayout.Height(34))) RunReplay();
            GUI.enabled = true;
            if (GUILayout.Button("返回工位    [E / Esc]", GUILayout.Height(32))) Resume();
        }

        void DrawPause()
        {
            GUILayout.Label("检修已暂停", panelText);
            GUILayout.Space(10);
            GUILayout.Label("鼠标灵敏度     " + player.Sensitivity.ToString("F1"), panelText);
            player.Sensitivity = GUILayout.HorizontalSlider(player.Sensitivity, 0.6f, 5f);
            var levels = QualitySettings.names;
            int quality = QualitySettings.GetQualityLevel();
            if (GUILayout.Button("画质     " + levels[quality] + "     ›", GUILayout.Height(30)))
                QualitySettings.SetQualityLevel((quality + 1) % levels.Length);
            if (frameTime > 0) GUILayout.Label("帧率     " + Mathf.RoundToInt(1f / frameTime) + " FPS", panelText);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("继续检修    [Esc]", GUILayout.Height(34))) Resume();
            if (GUILayout.Button("返回主菜单", GUILayout.Height(32))) ReturnToMenu();
            if (!Application.isEditor && GUILayout.Button("退出程序", GUILayout.Height(30))) Application.Quit();
        }
    }
}
