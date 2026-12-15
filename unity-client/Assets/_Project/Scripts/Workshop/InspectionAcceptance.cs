using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Zhixing.Model;

namespace Zhixing.Workshop
{
    // Explicit rehearsal only. The player's normal startup never enters this path.
    internal sealed class InspectionAcceptance
    {
        internal static bool Running { get; private set; }
        readonly InspectionStation station;
        readonly string mode;
        readonly string logs = Path.GetFullPath(Path.Combine(Application.dataPath,
            Application.isEditor ? "../Library/Rehearsal" : "../../Logs"));
        readonly List<double> requests = new List<double>();
        int errors, frame, rendered;
        bool Demo => mode == "demo" || mode == "toolsfilm";
        bool Visual => UseTools || mode == "visual" || mode == "fixed" || Demo;
        static void WalkTo(InspectionPlayer player, Vector3 goal)
        {
            for (int i=0; i<300; i++)
            {
                var delta=goal-player.transform.position;
                delta.y=0;
                if (delta.magnitude<.055f) return;
                var movement=player.transform.InverseTransformDirection(delta.normalized);
                player.Walk(new Vector2(movement.x,movement.z),Vector2.zero,.02f);
            }
            throw new InvalidOperationException("Blocked route to " + goal);
        }

        IEnumerator CheckKeys()
        {
            station.HandleKey(KeyCode.Escape);
            Require(station.CurrentView==InspectionStation.View.Paused && Time.timeScale==0,"pause");
            yield return Show("pause",3);
            station.HandleKey(KeyCode.Escape);
            station.HandleKey(KeyCode.Tab);
            while(station.Workflow.IsBusy) yield return null;
            Require(station.Workflow.Summary!=null && station.CurrentView==InspectionStation.View.Workflow,"Tab");
            yield return Show("progress",4);
            station.HandleKey(KeyCode.Escape);
            Require(station.CurrentView==InspectionStation.View.Walking && Time.timeScale>0,"resume");
        }

        IEnumerator Measure(InspectionPlayer player)
        {
            yield return Show("close",12);
            for(int k=0;k<15;k++) yield return null;
            double t0=Now;
            for(int k=0;k<90;k++) yield return null;
            Debug.Log($"[InspectionCheck] stationary_ms={(Now-t0)*1000/90:F3} camera={player.Eye.transform.position} fov={player.Eye.fieldOfView}");
        }
        static double Now => Time.realtimeSinceStartupAsDouble;

        InspectionAcceptance(InspectionStation station, string mode)
        {
            this.station = station;
            this.mode = mode;
        }

        internal static bool TryStart(InspectionStation station)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, "-inspection-check");
            if (index < 0 || index + 1 == args.Length) return false;
            Running = true;
            var check = new InspectionAcceptance(station, args[index + 1]);
            station.StartCoroutine(check.Run());
            return true;
        }

        static void Require(bool valid, string step)
        {
            if (!valid) throw new InvalidOperationException(step);
        }

        static void Exit(int code)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(code);
#else
            Application.Quit(code);
#endif
        }

        IEnumerator Run()
        {
            Application.logMessageReceived += (msg, trace, kind) =>
            {
                if (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert) errors++;
            };
            var stack = new Stack<IEnumerator>();
            stack.Push(Exercise());
            double stop = Now + 300;
            while (stack.Count > 0)
            {
                object current = null;
                try
                {
                    Require(Now < stop, "acceptance timeout");
                    Require(errors == 0, $"player errors={errors}");
                    if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
                    current = stack.Peek().Current;
                    if (current is IEnumerator child) { stack.Push(child); continue; }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[InspectionCheck] FAIL mode={mode} {ex}");
                    Exit(1);
                    yield break;
                }
                yield return current;
            }
            Debug.Log($"[InspectionCheck] PASS mode={mode} errors={errors} demoFrames={frame}");
            Exit(0);
        }

        IEnumerator Show(string tag, int count = 0, Action animate = null)
        {
            if (!Application.isEditor && !Visual) yield break;
            yield return null;
            for (int i = 0; i < (Demo ? count : 1); i++)
            {
                animate?.Invoke();
                yield return new WaitForEndOfFrame();
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                if (i == 0)
                {
                    var pixels = shot.GetPixels32();
                    Require(pixels.Any(p => p.r > 60 || p.g > 60 || p.b > 60), "empty screenshot " + tag);
                }
                if (i == 0 && tag != null) File.WriteAllBytes(Path.Combine(logs, tag + ".png"), shot.EncodeToPNG());
                if (Demo) File.WriteAllBytes(Path.Combine(logs, "frames", $"{frame++:D4}.jpg"), shot.EncodeToJPG(92));
                UnityEngine.Object.Destroy(shot);
            }
        }

        IEnumerator Exercise()
        {
            Directory.CreateDirectory(logs);
            if (Demo) Directory.CreateDirectory(Path.Combine(logs, "frames"));
            Debug.Log($"[InspectionCheck] mode={mode} engine={Application.unityVersion} size={Screen.width}x{Screen.height} gpu={SystemInfo.graphicsDeviceName}");
            if (Visual && !Demo) yield return Show("menu-control");
            station.OrbitMenu();
            yield return Show("menu", 22, () => station.OrbitMenu(Demo ? .65f : 0));
            if (mode == "replay") station.Enter();
            else station.StartScenario(mode=="fixed" ? "fixed_demo" : "balanced", "20261211");
            while (station.IsCreatingScenario) yield return null;
            if (mode == "retry")
            {
                Require(station.Session==null && station.ScenarioError!=null,"blocked on disconnect");
                File.WriteAllText(Path.Combine(logs,"retry.ready"),"ready");
                yield return new WaitForSecondsRealtime(1f);
                station.StartScenario("balanced","20261211");
                while(station.IsCreatingScenario) yield return null;
                Require(station.Session!=null,"retry create");
                Debug.Log("[InspectionCheck] reconnect passed");
            }
            if (mode == "unavailable" || mode == "invalid" || mode == "timeout")
            {
                Require(station.Session == null && station.CurrentView == InspectionStation.View.Menu &&
                    station.ScenarioError != null && station.ScenarioError.Contains(mode == "invalid" ? "格式" : "超时"),
                    "missing explicit startup error " + station.ScenarioError);
                Debug.Log("[InspectionCheck] blocked " + station.ScenarioError);
                yield return Show(mode);
                yield break;
            }
            Require(station.CurrentView == InspectionStation.View.Walking, "start workshop: " + station.ScenarioError);
            var player = UnityEngine.Object.FindObjectOfType<InspectionPlayer>();
            var boxes = station.GetComponentsInChildren<AxleBoxPart>().ToDictionary(box => box.position);
            var bounds = station.transform.Find("Inspection bay").GetComponent<BoxCollider>().bounds;
            Require(boxes.Count == 4 && Camera.main == player.Eye, "four positions and FPS camera");
            yield return Show("workshop", 14);
            if (Visual) yield return CheckKeys();
            var ids = new HashSet<string>();
            int rounds = mode == "live" ? 10 : 1;
            Camera.onPostRender += cam => { if (cam == player.Eye) rendered++; };
            double start = Now;
            for (int n = 0; n < rounds; n++)
            {
                if (n > 0)
                {
                    station.StartScenario(n % 3 == 1 ? "random" : n % 3 == 2 ? "fixed_demo" : "balanced", (20261211 + n).ToString());
                    while (station.IsCreatingScenario) yield return null;
                }
                if (mode != "replay") Require(station.Session != null && ids.Add(station.Session.session_id), "fresh session");
                int roundFrame = rendered;
                double roundStart = Now;
                foreach (string id in new[] { "1L", "2L", "2R", "1R" })
                {
                    var box = boxes[id];
                    var center = box.bodyRenderer.bounds.center;
                    float x = center.x < bounds.center.x ? bounds.min.x - .95f : bounds.max.x + .95f;
                    var goal=new Vector3(x,.04f,center.z);
                    if (Visual)
                    {
                        if (Mathf.Sign(x)!=Mathf.Sign(player.transform.position.x))
                        {
                            WalkTo(player,new Vector3(player.transform.position.x,0,bounds.min.z-.92f));
                            WalkTo(player,new Vector3(x,0,bounds.min.z-.92f));
                        }
                        WalkTo(player,goal);
                    }
                    // Align the camera after walking to make screenshots comparable.
                    player.Spawn(goal,center);
                    Physics.SyncTransforms();
                    Require(player.Aim() == box, id + " ray");
                    if(Visual && id=="2L") yield return Measure(player);
                    if(Demo && id!="2L") yield return Show("approach-"+id,8);
                    station.HandleKey(KeyCode.E);
                    if(Visual && id=="1L")
                    {
                        station.HandleKey(KeyCode.E);
                        Require(station.CurrentView==InspectionStation.View.Walking,"E return");
                        station.HandleKey(KeyCode.E);
                    }
                    Require(station.OpenBox == box && station.LiveResult == null && station.Result == null, id + " fresh terminal");
                    if (mode == "replay")
                    {
                        station.RunReplay();
                        while (station.Result == null) yield return null;
                        Require(station.Session == null && station.Result.position == id, "replay " + id);
                        Debug.Log("[InspectionCheck] replay " + id);
                        station.Resume();
                        continue;
                    }
                    double before = Now;
                    station.RunLiveDiagnosis();
                    while (station.IsDiagnosing) yield return null;
                    if (mode == "model")
                    {
                        Require(station.LiveResult == null && station.Result == null &&
                            station.DiagnosisError?.Contains("模型") == true, "model error");
                        Debug.Log("[InspectionCheck] blocked " + station.DiagnosisError);
                        yield return Show("model");
                        yield break;
                    }
                    var result = station.LiveResult;
                    Require(result?.position == id && result.session_id == station.Session.session_id,
                        id + " diagnosis: " + station.DiagnosisError);
                    if(Visual) Require(result.probs!=null && result.window_samples?.Length==1024, "live window");
                    if(mode=="fixed" && id=="2L")
                        Require(result.label_pred=="inner" && Mathf.Abs(result.confidence-.5801128f)<.00001f,"fixed 2L");
                    requests.Add((Now - before) * 1000);
                    Debug.Log($"[InspectionCheck] round={n+1} box={id} http_ms={requests.Last():F2} cnn_ms={result.inference_ms:F3}");
                    yield return Inspect(id == "2L" && n == 0);
                    station.Resume();
                }
                if (mode == "replay") yield break;
                station.OpenWorkflow();
                var desk = station.Workflow;
                while (desk.IsBusy) yield return null;
                var report = desk.Summary;
                Require(report != null && report.score.complete && report.model.evaluated == 4 &&
                    report.rows.All(r => r.Issued && r.visited && r.action_correct), "summary " + desk.Error);
                if (n == 0) yield return Show("summary", 32);
                if(Visual)
                {
                    desk.Radar=true;
                    yield return Show("radar",16);
                }
                Debug.Log($"[InspectionCheck] completed={n+1} mode={station.Session.mode} orders=4 " +
                    $"seconds={Now-roundStart:F2} camera_frames={rendered-roundFrame} fps={FrameRate(rendered-roundFrame, Now-roundStart)}");
                station.CloseWorkflow();
                station.ReturnToMenu();
                Require(station.Session == null && station.Workflow.Summary == null, "reset");
                yield return null;
                if(Visual)
                {
                    Require(UnityEngine.Object.FindObjectsOfType<DepotAudio>().Length==1 &&
                        UnityEngine.Object.FindObjectsOfType<DepotInterior>().Length==1 &&
                        GameObject.Find("Disassembly preview")==null, "single hall and released preview");
                    Debug.Log("[InspectionCheck] PASS movement, E/Tab/Esc handlers, reset and preview cleanup");
                }
            }
            requests.Sort();
            Debug.Log($"[InspectionCheck] sessions={ids.Count} diagnoses={requests.Count} " +
                $"http_mean_ms={requests.Average():F2} http_p95_ms={requests[(int)Math.Ceiling(requests.Count*.95)-1]:F2} " +
                $"fps={FrameRate(rendered, Now-start)}");
        }

        static string FrameRate(int frames, double seconds) => frames == 0 ? "not_rendered" : (frames / seconds).ToString("F1");

IEnumerator CheckMotion(InspectionReview review,string id)
        {
            var saved=review.Snapshot;
            if(!InspectionReview.MotionEnabled)
            {
                review.StartLesson();
                Require(review.Lesson==null,"motion disabled");
                Debug.Log("[Motion] static-only PASS "+id);
                yield break;
            }
            if(id=="2L")
            {
                review.ShowSectionPlane(true);
                review.OrbitSection(new Vector2(18,-13));
                yield return Show("motion-before",7);
            }
            review.StartLesson();
            var m=review.Lesson;
            Require(m!=null,"motion entry "+review.Error);
            yield return null;
            yield return null;
            Require(m.Time>0,"automatic play");
            m.Manual=true;
            var rig=m.Rig;
            rig.CheckCircuit();
            for(int i=0;i<12;i++) {m.Plane(i%2==1);m.Render();}
            m.Plane(true);
            m.Seek(.125);
            m.Render();
            var p=rig.Position;var a=rig.Axis;var stripe=rig.Stripe;
            Require(Mathf.Abs(Vector3.Angle(a,Vector3.right)-14)<.01f,"skew");
            m.Seek(.96);m.Render();
            m.Plane(false);m.Render();
            m.Plane(true);m.Seek(.125);m.Render();
            Require(Vector3.Distance(rig.Position,p)<.00001f && Vector3.Distance(rig.Stripe,stripe)<.00001f,"scrub");
            foreach(int fps in new[]{30,60,144})
            {
                m.Seek(0);m.Rate=2;m.Playing=true;
                for(int i=0;i<fps*3;i++)m.Tick(1.0/fps);
                Require(Math.Abs(m.Time-.25)<.000001,"delta");
                m.Render();
                Require(Vector3.Distance(rig.Axis,a)>.01f && Vector3.Distance(rig.InnerMark,Vector3.down)<.001f &&
                    Vector3.Distance(rig.OuterMark,Vector3.up)<.001f,"registration");
            }
            m.Seek(0);m.Render();
            var start=rig.Position;var line=rig.Stripe;
            m.Seek(1);m.Render();
            Require(Vector3.Distance(start,rig.Position)<.00001f && Vector3.Distance(line,rig.Stripe)<.00001f,"wrap");
            review.PerformStep(saved.required_steps[1]);
            Require(!review.IsBusy,"locked steps");
            if(id=="2L")
            {
                m.Plane(false);m.Seek(.04);m.Rate=0;
                yield return Show("motion-entry",18);
                m.Plane(true);
                for(int i=0;i<4;i++)
                {
                    m.Choose(i);m.Seek(.1);m.Render();
                    if(i<3)Require(Vector3.Distance(rig.Axis,Vector3.right)<.00001f,"unskewed");
                    yield return Show("motion-"+i,13);
                }
                m.Plane(false);m.Seek(.08);
                yield return Show("motion-long",14);
                m.Rate=0;m.Playing=true;
                yield return Show("motion-slow",56,()=>m.Tick(1.0/12));
                m.Playing=false;
                for(int j=0;j<5;j++)
                {
                    double before=m.Time;
                    m.Step();
                    Require(Math.Abs(m.Time-before-1.0/120)<.000001 && !m.Playing,"step");
                    yield return Show("motion-step"+j,6);
                }
                m.Plane(true);m.Rate=1;m.Playing=true;
                yield return Show("motion-cross",68,()=>m.Tick(1.0/12));
            }
            station.HandleKey(KeyCode.Escape);
            Require(review.InSection && review.Lesson==null && review.Snapshot==saved && !saved.Revealed,"Esc restored");
            yield return null;
            Require(GameObject.Find("Motion / independent exhibit")==null,"release rig");
            if(id=="2L")
            {
                yield return Show("motion-after",7);
                review.StartLesson();
                Require(review.Lesson!=null && review.Lesson.Time==0,"restart");
                review.StopLesson();
                review.ShowSectionPlane(false);
                yield return Show("motion-return",8);
            }
            Debug.Log("[Motion] "+id+" PASS auto play, 361 x 20 poses, 12 plane changes, 14 degrees, scrub, 30/60/144 simulation, wrap, lock, Esc, release");
        }

bool UseTools=>mode=="drag" || mode=="assist" || mode=="toolsfilm";
        IEnumerator Settle()
        {
            while(station.Review.IsBusy)yield return null;
            Require(station.Review.Error==null,"tool request "+station.Review.Error);
        }

        IEnumerator TransferTool(InspectionReview r,int i,bool fit,bool film)
        {
            int old=r.Snapshot.practice.version;
            Vector2 from=fit?InspectionReview.Cell(i).center:InspectionReview.Seat(i);
            Vector2 to=fit?InspectionReview.Seat(5):InspectionReview.Cell(i).center;
            if(!r.assist && !fit && i==4)to=from+Vector2.right*182;
            r.socket=i==4;
            r.PressAt(from);
            if(r.assist)
            {
                r.PressAt(to);
                if(film)yield return Show((fit?"assist-fit-":"assist-pick-")+i,0);
                r.ConfirmPick();
            }
            else
            {
                Require(r.drag==i,"part source "+i+" "+r.hint);
                float progress=0;
                if(film)yield return Show((fit?"fit":"take")+i,10,()=>{
                    progress+=.09f;r.MoveTo(Vector2.Lerp(from,to,progress+.1f));});
                r.ReleaseAt(to);
            }
            yield return Settle();
            Require(r.Snapshot.practice.version==old+1 && r.Snapshot.practice.Has(i)!=fit,
                "tool transfer "+i+" "+r.hint);
        }

        IEnumerator ExerciseTools(InspectionReview r,bool capture)
        {
            bool assisted=mode=="assist";
            string id=station.OpenBox.position;
            r.Practice("start");
            yield return Settle();
            Require(r.InPractice,"practice entry");
            var initial=r.Snapshot.inspection_id;
            var hub=InspectionReview.Seat(4);
            r.SetMethod(assisted);
            if(capture)
            {
                r.socket=false;
                r.PressAt(hub);
                Require(r.drag==-1 && r.hint!=null,"wrong tool feedback");
                yield return Show("wrong-tool",17);
                r.socket=true;
                if(!assisted)
                {
                    r.PressAt(hub);
                    r.MoveTo(hub+Vector2.right*64);
                    yield return Show("turn-half",9);
                    r.ReleaseAt(hub+Vector2.right*64);
                    Require(r.hint!=null && r.Snapshot.practice.tray.Length==0,"early release");
                    r.PressAt(hub);
                    station.HandleKey(KeyCode.Escape);
                    Require(r.drag==-1 && r.InPractice,"cancel");
                    r.PressAt(hub);r.OnApplicationFocus(false);
                    Require(r.drag==-1,"focus loss");
                }
            }
            yield return TransferTool(r,4,false,capture);
            yield return TransferTool(r,5,false,capture);
            if(capture)
            {
                r.Practice("expand");
                yield return Settle();
                Require(r.Snapshot.practice.phase=="section" && r.hint!=null,"skip section");
                yield return Show("skip-section",15);
                r.StartLesson();
                Require(r.Lesson!=null,"motion while assembled");
                station.HandleKey(KeyCode.Escape);
            }
            r.Practice("section");yield return Settle();
            r.Practice("expand");yield return Settle();
            r.StartLesson();
            Require(r.Lesson==null,"no motion while exposed");
            if(capture)
            {
                r.socket=false;
                r.PressAt(InspectionReview.Seat(0));
                if(assisted){r.PressAt(InspectionReview.Cell(1).center);r.ConfirmPick();r.CancelPracticeAction();}
                else r.ReleaseAt(InspectionReview.Cell(1).center);
                Require(r.Snapshot.practice.tray.Length==2 && r.hint!=null,"wrong slot");
                yield return Show("wrong-slot",16);
                r.CheckCover();yield return Show("early-cover",12);
            }
            for(int i=0;i<4;i++)
            {
                yield return TransferTool(r,i,false,capture);
                r.PressAt(InspectionReview.Cell(i).center);
                yield return Settle();
                Require(r.practiceFocus==i && r.Snapshot.HasStep(r.Snapshot.required_steps[i+3]),"in tray "+i);
                if(capture && i==0)
                {
                    r.RotateTrayPart(new Vector2(25,-21));r.ZoomTrayPart(-1);
                    r.lightOn=true;r.grease=true;
                    bool marked=false;
                    for(int x=2;x<=8 && !marked;x++)
                        for(int y=2;y<=8 && !marked;y++)marked=r.SaveMark(new Vector2(x*.1f,y*.1f));
                    Require(marked,"ray hit");
                    yield return Settle();
                    Require(r.Snapshot.practice.marks.Length==1,"mark stored");
                    yield return Show("grease",16);
                    r.grease=false;r.lightOn=false;
                    r.ShowTool(1);
                    double timeout=Now+10;
                    while(r.CurrentSignal==null && Now<timeout)yield return null;
                    Require(r.CurrentSignal?.part=="outer","tool signal");
                    yield return Show("chart",13);
                    r.ShowTool(2);yield return Show("envelope-tools",9);
                    r.ShowTool(0);
                    r.Practice("undo",0);yield return Settle();
                    Require(!r.Snapshot.practice.Has(0),"undo");
                    yield return TransferTool(r,0,false,false);
                    station.Resume();
                    var player=UnityEngine.Object.FindObjectOfType<InspectionPlayer>();
                    foreach(string pos in new[]{"1L","2L"})
                    {
                        var box=station.GetComponentsInChildren<AxleBoxPart>().Single(b=>b.position==pos);
                        Vector3 center=box.bodyRenderer.bounds.center;
                        var bounds=station.transform.Find("Inspection bay").GetComponent<BoxCollider>().bounds;
                        var goal=new Vector3(bounds.max.x+.95f,.04f,center.z);
                        WalkTo(player,goal);
                        player.Spawn(goal,center);Physics.SyncTransforms();
                        station.HandleKey(KeyCode.E);
                        Require(station.OpenBox==box && station.LiveResult!=null,"resume diagnosis "+pos);
                        station.StartReview();
                        yield return Settle();
                        if(pos=="1L")
                        {
                            Require(!r.InPractice && r.Snapshot.Revealed && r.Snapshot.inspection_id!=initial,"no cross-box state");
                            station.Resume();
                        }
                    }
                    Require(r.InPractice && r.Snapshot.inspection_id==initial && r.Snapshot.practice.Has(0) &&
                        r.Snapshot.practice.marks.Length==1,"reopen");
                    r.SetMethod(assisted);
                }
                else r.BackToTray();
            }
            if(capture)yield return Show("full-tray",16);
            r.Practice("record");yield return Settle();
            Require(r.Snapshot.state=="evidence_recorded" && r.InPractice,"evidence gate");
            r.SubmitFinding("normal");Require(!r.IsBusy && !r.Snapshot.Revealed,"no early submit");
            r.PressAt(InspectionReview.Cell(5).center);
            Require(r.hint!=null,"premature lid");
            if(capture)yield return Show("wrong-order",15);
            foreach(int index in new[]{3,2,1,0,5,4})
            {
                yield return TransferTool(r,index,true,capture);
                if(index==0 && capture)yield return Show("seated",15);
            }
            Require(!r.InPractice && r.Snapshot.practice.phase=="done" &&
                r.Snapshot.practice.tray.Length==0 && r.Snapshot.steps_completed.Length==8,"restore complete");
            r.StartLesson();Require(r.Lesson!=null,"motion restored");r.StopLesson();
            if(capture)yield return Show("ready-finding",17);
            Debug.Log("[Tools] PASS "+id+" method="+mode+" version="+r.Snapshot.practice.version+" restored=6 steps=8");
            if(capture)Debug.Log("[Tools] PASS 2L to 1L to 2L, mark, undo, wrong tool, skip, wrong slot, early cover, motion lock");
        }

        IEnumerator Inspect(bool capture)
        {
            if (capture) yield return Show("terminal", 20);
            station.StartReview();
            var review = station.Review;
            while (review.IsBusy) yield return null;
            Require(review.Snapshot?.state == "not_started" && review.Snapshot.diagnosis.request_id ==
                station.LiveResult.request_id, "review " + review.Error);
            if (Visual) yield return Show(station.OpenBox.position+"-exterior", capture ? 22 : 6);
            if (mode=="leave" && capture)
            {
                review.Practice("start");yield return Settle();
                yield return TransferTool(review,4,false,false);
                review.Practice("leave");yield return Settle();
                Require(!review.InPractice && review.Snapshot.steps_completed.Length==0,"leave restores old path");
                Debug.Log("[Tools] leave with one fastener, return to original steps PASS");
            }
            if (UseTools) yield return ExerciseTools(review, capture);
            else foreach (string step in review.Snapshot.required_steps)
            {
                review.PerformStep(step);
                while (review.IsBusy) yield return null;
                Require(review.Snapshot.HasStep(step) && !review.Snapshot.Revealed, step + " " + review.Error);
                if (step == "open_cover")
                {
                    Require(review.InSection, "longitudinal section");
                    if (Visual) yield return CheckMotion(review,station.OpenBox.position);
                    review.ToggleSectionAxis();
                    if (capture) yield return Show("section", 35, () => review.OrbitSection(new Vector2(1.5f, -.5f)));
                    if(capture && Visual)
                    {
                        review.Compare(true);
                        yield return Show("nominal-section",10);
                        review.Compare(false);
                    }
                    review.ShowSectionPlane(true);
                    if (capture) yield return Show("transverse", 26, () => review.OrbitSection(new Vector2(-1.2f, .5f)));
                }
                if (capture && step == "expose_bearing") yield return Show("expanded", 18);
                if(Visual && (step=="inspect_inner" || step=="inspect_outer"))
                {
                    review.SelectPart(step=="inspect_inner"?1:0);
                    review.ToggleFocus();
                    yield return Show(station.OpenBox.position+step,3);
                    review.ToggleFocus();
                }
                if (step == "inspect_rollers")
                {
                    review.SelectPart(2);
                    review.ToggleFocus();
                    if (capture) yield return Show("rollers", 20);
                    if(capture && Visual)
                    {
                        review.Compare(true);
                        yield return Show("nominal",10);
                        review.Compare(false);
                        yield return Show("restored",6);
                    }
                    review.ShowTool(1);
                    double timeout = Now + 8;
                    while (review.CurrentSignal == null && Now < timeout) yield return null;
                    Require(review.CurrentSignal?.part == "rollers", "waveform charts");
                    if (capture) yield return Show("stft", 18);
                    review.ShowTool(2);
                    if (capture) yield return Show("envelope", 18);
                    if(capture && Visual)
                    {
                        review.ZoomSignal();
                        yield return Show("zoom",10);
                    }
                    review.ShowTool(0);
                    review.ToggleFocus();
                }
            }
            // The test player reads the visible simulation cues. No answer is supplied by a fixture.
            string finding = "normal";
            foreach (var cue in review.Snapshot.observations)
            {
                if (cue.surface == "scored_surface") finding = "ball";
                if (cue.surface == "local_pits") finding = "outer";
                if (cue.surface == "surface_line") finding = "inner";
            }
            review.SubmitFinding(finding);
            while (review.IsBusy) yield return null;
            Require(review.Snapshot.Revealed && review.Snapshot.operator_correct, "evidence mapping");
            review.FinalizeFinding(finding);
            while (review.IsBusy) yield return null;
            Require(review.Snapshot.final_finding == finding, "final finding");
            if (capture) yield return Show("review", 21);
            station.OpenWorkflow();
            var desk = station.Workflow;
            while (desk.IsBusy) yield return null;
            Require(desk.Current?.Finalized == true && !desk.Current.Decided && desk.Current.visited,
                "clean decision " + desk.Error);
            var policy = desk.Current.policy;
            if (capture) yield return Show("decision", 19);
            desk.Decide(policy.recommended_action, policy.reason);
            while (desk.IsBusy) yield return null;
            Require(desk.Current.Decided, "decide " + desk.Error);
            desk.Issue();
            while (desk.IsBusy) yield return null;
            Require(desk.Current.Issued, "order " + desk.Error);
            if (capture) yield return Show("order", 22);
            if(Demo && !capture) yield return Show("issued-"+station.OpenBox.position,7);
            station.CloseWorkflow();
        }
    }
}
