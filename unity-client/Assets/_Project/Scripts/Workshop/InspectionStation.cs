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
        GUIStyle panelText;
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
            audioDesk = gameObject.AddComponent<DepotAudio>();
        }

        void Start()
        {
            overview = Camera.main;
            if (player==null) PrepareBay();
            if (InspectionAcceptance.TryStart(this)) return;
            OrbitMenu();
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
            if (overview == null) overview = Camera.main;
            if (overview == null) return;
            priorLock = Cursor.lockState;
            priorCursorVisible = Cursor.visible;
            overview.gameObject.SetActive(false);
            if (player==null) PrepareBay();
            player.gameObject.SetActive(true);
            player.Spawn(spawn, new Vector3(firstHousing.x,.8f,0));
            SetView(View.Walking);
        }

        void PrepareBay()
        {
            bay = new GameObject("Inspection bay");
            bay.transform.SetParent(transform, false);
            var boxes = locations = bogieModel.GetComponentsInChildren<AxleBoxPart>();
            var bounds = InspectionBay.Build(bay.transform, bogieModel, boxes);
            firstHousing = System.Array.Find(boxes, box => box.position == "1L").bodyRenderer.bounds.center;
            float side = Mathf.Sign(firstHousing.x - bounds.center.x);
            float edge = side < 0 ? bounds.min.x : bounds.max.x;
            spawn = new Vector3(edge + side * 1.65f, 0.04f, firstHousing.z);
            var rig = new GameObject("Inspector");
            rig.transform.SetParent(bay.transform, false);
            player = rig.AddComponent<InspectionPlayer>();
            player.gameObject.SetActive(false);
        }

        void Update()
        {
            audioDesk.Tick(CurrentView==View.Walking,0);
            if (CurrentView==View.Menu) { if(!InspectionAcceptance.Running) OrbitMenu(); return; }
            if (InspectionAcceptance.Running) return;
            if (CurrentView == View.Walking) frameTime = Mathf.Lerp(frameTime, Time.unscaledDeltaTime, 0.08f);
            if (Input.GetKeyDown(KeyCode.Escape)) { HandleKey(KeyCode.Escape); return; }
            if (CurrentView==View.Terminal && Input.GetKeyDown(KeyCode.E)) { HandleKey(KeyCode.E); return; }
            if (CurrentView != View.Walking) return;
            if (Session!=null && Input.GetKeyDown(KeyCode.Tab)) { HandleKey(KeyCode.Tab); return; }
            // Locking the cursor can recenter the system pointer on the next frame.
            var look = Time.frameCount > lockFrame + 1
                ? new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) : Vector2.zero;
            var prior=player.transform.position;
            player.Walk(new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")), look, Time.deltaTime);
            audioDesk.Tick(true,Vector3.Distance(prior,player.transform.position));
            hover=player.Aim();
            if (Input.GetKeyDown(KeyCode.E)) HandleKey(KeyCode.E);
        }

        internal void HandleKey(KeyCode key)
        {
            if (key==KeyCode.Escape)
            {
                if (CurrentView==View.Walking) Pause();
                else if (CurrentView==View.Review && Review.Lesson!=null) Review.StopLesson();
                else if (CurrentView==View.Review) { if(!Review.CancelPracticeAction()) CloseReview(); }
                else if (CurrentView==View.Workflow) CloseWorkflow();
                else Resume();
            }
            else if (key==KeyCode.Tab && CurrentView==View.Walking) OpenWorkflow();
            else if (key==KeyCode.E)
            {
                if (CurrentView==View.Terminal) Resume();
                else Interact();
            }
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
            player.gameObject.SetActive(false);
            overview.gameObject.SetActive(true);
            Session = null;
            diagnosedBoxes.Clear();
            bogie.ClearReplay();
            Cursor.lockState = priorLock;
            Cursor.visible = priorCursorVisible;
        }

        void SetView(View view)
        {
            hover=null;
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
            Destroy(skin); Destroy(dark); Destroy(teal); Destroy(gold); Destroy(bright); Destroy(pressed);
        }

        DepotAudio audioDesk;
        AxleBoxPart[] locations;
        GUISkin skin;
        GUIStyle title, minor, mainAction, badge, heading;
        Texture2D dark, teal, gold, bright, pressed;
        bool freeze;
        float angle = -38;
        static readonly Color Pine = new Color32(18,56,61,255);
        static readonly Color Mist = new Color32(187,216,215,255);
        static readonly Color Amber = new Color32(255,196,90,255);
        static readonly Color Mint = new Color32(100,224,207,255);

        internal void OrbitMenu(float step=0)
        {
            if (overview == null) return;
            if (!freeze) angle += InspectionAcceptance.Running ? step : Time.unscaledDeltaTime*5;
            var center = new Vector3(0, .61f, 0);
            overview.transform.position = center + Quaternion.Euler(0, angle, 0) * new Vector3(0, 2.32f, -5.8f);
            overview.transform.LookAt(center);
            overview.transform.position -= overview.transform.right * 1.26f;
        }

        static Texture2D Swatch(Color c)
        {
            var t = new Texture2D(1,1,TextureFormat.RGBA32,false);
            t.SetPixel(0,0,c); t.Apply(false,true);
            return t;
        }

        void Theme()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Arial" }, 18);
            skin = Instantiate(GUI.skin);
            skin.font = font;
            dark = Swatch(new Color32(10,37,42,255));
            teal = Swatch(new Color32(32,84,88,255));
            gold = Swatch(Amber);
            bright = Swatch(new Color32(42,111,114,255));
            pressed = Swatch(new Color32(39,122,120,255));
            skin.button = new GUIStyle {
                font=font,fontSize=14, alignment=TextAnchor.MiddleCenter, margin=new RectOffset(2,2,3,3),
                padding=new RectOffset(4,4,2,2), stretchWidth=true,richText=false,
                normal={background=teal,textColor=Color.white}, hover={background=bright,textColor=Color.white},
                active={background=pressed,textColor=Color.white}, onNormal={background=pressed,textColor=Color.white},
                onHover={background=bright,textColor=Mint},onActive={background=pressed,textColor=Mint}
            };
            skin.textField = new GUIStyle(skin.textField) {
                font=font,fontSize=16,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(12,10,2,2),
                normal={background=dark,textColor=Color.white}, focused={background=dark,textColor=Mint}
            };
            panelText = new GUIStyle(skin.label) {font=font,fontSize=15, fixedHeight=27,richText=false,
                alignment=TextAnchor.MiddleLeft,normal={textColor=Color.white}};
            title = new GUIStyle(panelText){fontSize=29,fixedHeight=0,fontStyle=FontStyle.Bold};
            heading = new GUIStyle(title){fontSize=20};
            minor = new GUIStyle(panelText){fontSize=13,fixedHeight=0,wordWrap=true,normal={textColor=Mist}};
            badge = new GUIStyle(minor){alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,normal={textColor=Mint}};
            mainAction = new GUIStyle(skin.button){fontStyle=FontStyle.Bold,fontSize=16,
                normal={background=gold,textColor=Pine},hover={background=gold,textColor=Color.black}};
        }

        static void Block(float x,float y,float w,float h,Color color)
        {
            var prior=GUI.color;
            GUI.color=color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color=prior;
        }

        void OnGUI()
        {
            if (skin==null) Theme();
            var original=GUI.skin;
            GUI.skin=skin;
            float scale=Mathf.Min(Screen.width/1152f, Screen.height/648f);
            var matrix=GUI.matrix;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            float width=Screen.width/scale, height=Screen.height/scale;
            var evt=Event.current;
            bool click=evt.type==EventType.MouseUp && evt.button==0;
            if (CurrentView==View.Menu) DrawMenu(width,height);
            else if(CurrentView==View.Walking) DrawWalk(width,height);
            else
            {
                Block(0,0,width,height,new Color(0,.045f,.065f,.69f));
                bool workflow=CurrentView==View.Workflow, review=CurrentView==View.Review;
                float w=review?1116:workflow?1080:CurrentView==View.Terminal && Session!=null?860:440;
                float h=review?616:workflow?534:CurrentView==View.Terminal && Session!=null?456:394;
                float x=(width-w)/2, y=(height-h)/2;
                Block(x,y,w,h,Pine);
                Block(x,y,76,4,Amber);
                if (!review && !workflow && Session!=null && CurrentView==View.Terminal)
                {
                    GUI.BeginGroup(new Rect(x,y,w,h));
                    LivePanel();
                    GUI.EndGroup();
                }
                else
                {
                    GUILayout.BeginArea(new Rect(x+20,y+14,w-40,h-28));
                    if(CurrentView==View.Terminal) DrawTerminal();
                    else if(review) Review.Draw(panelText,CloseReview,OpenWorkflow,w-40,h-28);
                    else if(workflow) Workflow.Draw(panelText,w-40,CloseWorkflow);
                    else DrawPause();
                    GUILayout.EndArea();
                }
            }
            if(click && evt.type==EventType.Used && CurrentView!=View.Walking) audioDesk.Click();
            if(audioDesk.Caption!=null && (CurrentView==View.Review && Review.InSection || CurrentView==View.Walking && audioDesk.Caption=="脚步"))
                GUI.Label(new Rect(width-172,0,156,22),audioDesk.Caption,badge);
            GUI.matrix=matrix;
            GUI.skin=original;
        }

        void DrawMenu(float w,float h)
        {
            float x=36, y=(h-510)/2;
            Block(0,0,374,h,new Color32(12,43,48,252));
            Block(x,y,34,4,Amber);
            GUI.Label(new Rect(x,y+14,310,26),"智行轨检     /     车辆检修库    02",minor);
            GUI.Label(new Rect(x,y+49,320,54),"轴箱检修训练",title);
            GUI.Label(new Rect(x,y+106,308,26),"振动诊断     /     人工拆检     /     工单复盘",minor);
            Block(x,y+150,302,1,new Color32(46,87,90,255));
            GUI.Label(new Rect(x,y+164,300,28),"场次分配",minor);
            GUI.enabled=!IsCreatingScenario;
            for(int i=0;i<3;i++)
            {
                var r=new Rect(x+i*102,y+197,98,37);
                if(GUI.Toggle(r,i==selectedMode,ModeNames[i],skin.button)) selectedMode=i;
                if(i==selectedMode) Block(r.x,r.yMax-3,r.width,3,Amber);
            }
            GUI.Label(new Rect(x,y+249,302,25),"场次种子   ·   使用相同种子可复练",minor);
            seedText=GUI.TextField(new Rect(x,y+278,302,36),seedText,12);
            if(GUI.Button(new Rect(x,y+335,302,46),IsCreatingScenario?"正在连接本机服务…":ScenarioError!=null?"重新创建场次":"进入检修工位   ›",mainAction))
                StartScenario(ModeIds[selectedMode],seedText);
            if(GUI.Button(new Rect(x,y+390,302,35),"仅回放已发布案例")) Enter();
            GUI.enabled=true;
            GUI.contentColor=ScenarioError==null?Color.white:new Color32(255,163,137,255);
            GUI.Label(new Rect(x,y+432,310,67),ScenarioError??"靠近轴箱后按 E 查看信号。\n本机 CNN 需通过「启动检修」开启。",minor);
            GUI.contentColor=Color.white;
            if(!Application.isEditor && GUI.Button(new Rect(x,h-50,90,30),"退出程序")) Application.Quit();
            if(GUI.Button(new Rect(w-176,h-61,150,34),freeze?"继续旋转预览":"暂停旋转预览")) freeze=!freeze;
            if(GUI.Button(new Rect(w-276,h-61,90,34),audioDesk.Muted?"声音  关":"声音  开")) audioDesk.Muted=!audioDesk.Muted;
        }

        void DrawWalk(float w,float h)
        {
            var eye=player.Eye;
            foreach(var box in locations)
            {
                var center=box.bodyRenderer.bounds.center;
                if(center.x*eye.transform.position.x<0) continue;
                var pos=eye.WorldToViewportPoint(center+Vector3.up*.39f);
                if(pos.z<.2f || pos.x<.025f || pos.x>.975f || pos.y>.91f) continue;
                float x=Mathf.Clamp(pos.x*w,25,w-25),y=(1-pos.y)*h;
                Block(x-23,y-26,46,25,Pine);
                Block(x-1,y-1,2,14,Amber);
                GUI.Label(new Rect(x-23,y-26,46,25),box.position,badge);
            }
            Block(22,20,298,40,Pine); Block(22,20,4,40,Amber);
            GUI.Label(new Rect(37,27,275,26),Session==null?"02    /    仅回放     ·     无实时推理":
                $"02    /    已诊断  {diagnosedBoxes.Count} / 4      [Tab] 巡检进度",panelText);
            Block(22,h-52,331,32,Pine);
            GUI.Label(new Rect(33,h-52,316,32),"WASD  移动       鼠标转向       Esc  暂停",minor);
            Block(w/2-3,h/2-3,6,6,Pine); Block(w/2-2,h/2-2,4,4,Color.white);
            var target=InspectionAcceptance.Running ? player.Aim() : hover;
            if(target==null) return;
            float distance=Vector3.Distance(eye.transform.position,target.bodyRenderer.bounds.center);
            Block(w/2-119,h*.79f,238,37,Pine);
            GUI.Label(new Rect(w/2-112,h*.79f,224,37),$"{target.position}    {distance:F1} m      [E]  打开终端",badge);
        }
        void LivePanel()
        {
            var slot=OpenSlot;
            var result=LiveResult;
            GUI.Label(new Rect(28,18,380,40),OpenBox.position+"    /    轴箱检查终端",heading);
            GUI.Label(new Rect(551,22,297,30),"本机推理     ·     教学仿真",badge);
            Block(28,68,804,1,new Color32(49,91,94,255));
            GUI.Label(new Rect(28,81,520,28),$"CWRU  {(slot.synthetic?"加噪派生":"原始记录")}     /     {slot.sampling_rate} Hz",panelText);
            GUI.Label(new Rect(535,81,300,28),"CNN    /    四类概率",panelText);
            var plot=new Rect(28,125,475,151);
            Block(plot.x,plot.y,plot.width,plot.height,new Color32(9,34,39,255));
            var samples=result?.window_samples;
            if(samples?.Length==1024 && result.sampling_rate>0)
            {
                if(Event.current.type==EventType.Repaint)
                {
                    float peak=0;
                    foreach(var v in samples) peak=Mathf.Max(peak,Mathf.Abs(v));
                    float amp=66/Mathf.Max(peak,1e-10f);
                    for(int j=0;j<5;j++) Block(plot.x,plot.y+15+30*j,plot.width,1,new Color32(26,63,67,255));
                    // Draw each column's extrema, preserving narrow impacts.
                    for(int j=0;j<475;j++)
                    {
                        int start=j*samples.Length/475;
                        float lo=samples[start],hi=lo;
                        for(int k=start+1;k<=Mathf.Min(samples.Length-1,(j+1)*samples.Length/475);k++)
                        {lo=Mathf.Min(lo,samples[k]);hi=Mathf.Max(hi,samples[k]);}
                        Block(plot.x+j,plot.center.y-amp*hi,1,1+amp*(hi-lo),Mint);
                    }
                }
                GUI.Label(new Rect(28,279,500,28),$"振动波形    ·    相对幅值     /     0 – {1000f*(samples.Length-1)/result.sampling_rate:F2} ms    ·    {samples.Length} 点",minor);
            }
            else GUI.Label(plot,result==null?"运行诊断后显示当前窗口":"服务未提供对应波形",badge);
            var probs=result?.probs;
            if(probs!=null)
            {
                Probability(0,"正常",probs.normal);Probability(1,"内圈",probs.inner);
                Probability(2,"外圈",probs.outer);Probability(3,"滚动体",probs.ball);
            }
            else GUI.Label(new Rect(535,172,290,64),IsDiagnosing?"正在推理…":"暂无分类结果",minor);
            GUI.Label(new Rect(28,313,804,42),DiagnosisError??VisitError??(result==null?
                "先运行诊断，再进入拆检台核对零件与图谱。":
                $"初诊    {LabelCN.Of(result.label_pred)}     /     {100*result.confidence:F2}%       ·       {result.inference_ms:F2} ms       ·       {result.model_version}"),panelText);
            if(VisitError!=null && GUI.Button(new Rect(697,315,135,32),"重读轴箱数据")) ReadSlot();
            GUI.enabled=!IsDiagnosing;
            if(GUI.Button(new Rect(28,380,204,46),IsDiagnosing?"正在诊断…":result==null?"运行 CNN 诊断":"重新诊断",result==null?mainAction:skin.button)) RunLiveDiagnosis();
            GUI.enabled=LiveResult!=null && !IsDiagnosing;
            if(GUI.Button(new Rect(244,380,211,46),"进入人工拆检",result!=null?mainAction:skin.button)) StartReview();
            GUI.enabled=true;
            if(GUI.Button(new Rect(467,380,202,46),"处置与工单    /    复盘")) OpenWorkflow();
            if(GUI.Button(new Rect(681,380,151,46),"返回   [E / Esc]")) Resume();
        }

        void Probability(int index,string name,float value)
        {
            float y=123+index*45;
            GUI.Label(new Rect(535,y,120,24),name,minor);
            GUI.Label(new Rect(757,y,78,24),value.ToString("P2",CultureInfo.InvariantCulture),minor);
            Block(537,y+29,292,5,new Color32(39,81,85,255));
            Block(537,y+29,292*Mathf.Clamp01(value),5,Mint);
        }

        void DrawTerminal()
        {
            GUILayout.Label("仅回放    /    "+OpenBox.position,heading,GUILayout.Height(44));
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
            GUILayout.Label(audioDesk.Muted?"声音已关闭":"音量    "+audioDesk.Gain.ToString("P0"),panelText);
            audioDesk.Gain=GUILayout.HorizontalSlider(audioDesk.Gain,0,1);
            if(GUILayout.Button(audioDesk.Muted?"恢复声音":"静音",GUILayout.Height(30))) audioDesk.Muted=!audioDesk.Muted;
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
