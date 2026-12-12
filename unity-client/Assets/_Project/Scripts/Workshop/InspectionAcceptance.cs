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
        bool Demo => mode == "demo";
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
            if (!Application.isEditor && !Demo) yield break;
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
            yield return Show("menu", 18);
            if (mode == "replay") station.Enter();
            else station.StartScenario("balanced", "20261211");
            while (station.IsCreatingScenario) yield return null;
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
                    player.Spawn(new Vector3(x, .04f, center.z), center);
                    Physics.SyncTransforms();
                    Require(player.Aim() == box, id + " ray");
                    station.Interact();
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
                Debug.Log($"[InspectionCheck] completed={n+1} mode={station.Session.mode} orders=4 " +
                    $"seconds={Now-roundStart:F2} camera_frames={rendered-roundFrame} fps={FrameRate(rendered-roundFrame, Now-roundStart)}");
                station.CloseWorkflow();
                station.ReturnToMenu();
                Require(station.Session == null && station.Workflow.Summary == null, "reset");
                yield return null;
            }
            requests.Sort();
            Debug.Log($"[InspectionCheck] sessions={ids.Count} diagnoses={requests.Count} " +
                $"http_mean_ms={requests.Average():F2} http_p95_ms={requests[(int)Math.Ceiling(requests.Count*.95)-1]:F2} " +
                $"fps={FrameRate(rendered, Now-start)}");
        }

        static string FrameRate(int frames, double seconds) => frames == 0 ? "not_rendered" : (frames / seconds).ToString("F1");

        IEnumerator Inspect(bool capture)
        {
            if (capture) yield return Show("terminal", 20);
            station.StartReview();
            var review = station.Review;
            while (review.IsBusy) yield return null;
            Require(review.Snapshot?.state == "not_started" && review.Snapshot.diagnosis.request_id ==
                station.LiveResult.request_id, "review " + review.Error);
            foreach (string step in review.Snapshot.required_steps)
            {
                review.PerformStep(step);
                while (review.IsBusy) yield return null;
                Require(review.Snapshot.HasStep(step) && !review.Snapshot.Revealed, step + " " + review.Error);
                if (step == "open_cover")
                {
                    Require(review.InSection, "longitudinal section");
                    review.ToggleSectionAxis();
                    if (capture) yield return Show("section", 35, () => review.OrbitSection(new Vector2(1.5f, -.5f)));
                    review.ShowSectionPlane(true);
                    if (capture) yield return Show("transverse", 26, () => review.OrbitSection(new Vector2(-1.2f, .5f)));
                }
                if (capture && step == "expose_bearing") yield return Show("expanded", 18);
                if (step == "inspect_rollers")
                {
                    review.SelectPart(2);
                    review.ToggleFocus();
                    if (capture) yield return Show("rollers", 20);
                    review.ShowTool(1);
                    double timeout = Now + 8;
                    while (review.CurrentSignal == null && Now < timeout) yield return null;
                    Require(review.CurrentSignal?.part == "rollers", "waveform charts");
                    if (capture) yield return Show("stft", 18);
                    review.ShowTool(2);
                    if (capture) yield return Show("envelope", 18);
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
            station.CloseWorkflow();
        }
    }
}
