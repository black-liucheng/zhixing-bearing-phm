using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Zhixing.Flow;
using Zhixing.Model;
using Zhixing.Workshop;
using Object = UnityEngine.Object;

// -batchmode -executeMethod InspectionStationCheck.Run. SessionState survives domain reload.
[InitializeOnLoad]
public static class InspectionStationCheck
{
    const string Pending = "Zhixing.InspectionStationCheck.Pending";
    const string RunScenarioKey = "Zhixing.InspectionStationCheck.Scenario";
    const string MissingModelKey = "Zhixing.InspectionStationCheck.MissingModel";
    const string RunReviewKey = "Zhixing.InspectionStationCheck.Review";
    const string RunWorkflowKey = "Zhixing.InspectionStationCheck.Workflow";
    static int errors;

    static InspectionStationCheck()
    {
        EditorApplication.playModeStateChanged += OnPlayState;
        Application.logMessageReceived += (message, trace, kind) =>
        {
            if (SessionState.GetBool(Pending, false) &&
                (kind == LogType.Error || kind == LogType.Exception || kind == LogType.Assert)) errors++;
        };
    }

    public static void Run() => Begin(false);
    public static void RunScenario() => Begin(true);

    public static void RunMissingModel() => Begin(true, true);

    public static void RunReview() => Begin(true, false, true);
    public static void RunWorkflow() => Begin(true, false, true, true);

    static void Begin(bool scenario, bool missingModel = false, bool review = false, bool workflow = false)
    {
        SessionState.SetBool(RunScenarioKey, scenario);
        SessionState.SetBool(MissingModelKey, missingModel);
        SessionState.SetBool(RunReviewKey, review);
        SessionState.SetBool(RunWorkflowKey, workflow);
        EditorSceneManager.OpenScene("Assets/_Project/Scenes/InspectionWorkshop.unity");
        SessionState.SetBool(Pending, true);
        if (!Application.isBatchMode) EditorApplication.ExecuteMenuItem("Window/General/Game");
        EditorApplication.EnterPlaymode();
    }

    static void OnPlayState(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
        var station = Object.FindObjectOfType<InspectionStation>();
        if (station == null) { Finish("missing station"); return; }
        station.StartCoroutine(Guard(Visit(station, SessionState.GetBool(RunScenarioKey, false),
            SessionState.GetBool(MissingModelKey, false), SessionState.GetBool(RunReviewKey, false))));
    }

    static IEnumerator Guard(IEnumerator checks)
    {
        while (true)
        {
            bool next;
            try { next = checks.MoveNext(); }
            catch (Exception e) { Finish(e.ToString()); yield break; }
            if (!next) break;
            yield return checks.Current;
        }
        Finish(errors == 0 ? null : "Console errors: " + errors);
    }

    static void Finish(string failure)
    {
        SessionState.SetBool(Pending, false);
        if (failure != null) Debug.LogError("[StationCheck] FAIL " + failure);
        else Debug.Log("[StationCheck] PASS Console errors=0");
        EditorApplication.Exit(failure == null ? 0 : 1);
    }

    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
        Debug.Log("[StationCheck] PASS " + message);
    }

    static IEnumerator Visit(InspectionStation station, bool scenario, bool missingModel, bool review)
    {
        yield return null;
        bool workflow = SessionState.GetBool(RunWorkflowKey, false);
        var legacyCamera = Camera.main;
        var bogie = station.GetComponent<BogieController>();
        Check(bogie.CurrentCase == null && bogie.FindCaseByPosition("1L") == null, "no replay loaded at startup");
        station.Enter();
        if (scenario)
        {
            Check(bogie.CurrentCase != null, "explicit offline replay still loads");
            station.ReturnToMenu();
            Check(bogie.CurrentCase == null && bogie.FindCaseByPosition("1L") == null, "old replay cleared on return");
            station.StartScenario("invalid-mode", "20261211");
            while (station.IsCreatingScenario) yield return null;
            Check(station.Session == null && station.CurrentView == InspectionStation.View.Menu &&
                !string.IsNullOrEmpty(station.ScenarioError), "server error stays on menu");
            station.StartScenario("fixed_demo", "20261211");
            while (station.IsCreatingScenario) yield return null;
            Check(station.Session != null && station.ScenarioError == null &&
                station.Session.seed == 20261211, "created local session");
        }
        var player = Object.FindObjectOfType<InspectionPlayer>();
        var boxes = station.GetComponentsInChildren<AxleBoxPart>().ToDictionary(p => p.position);
        Physics.SyncTransforms();
        Check(Camera.main == player.Eye && Camera.allCamerasCount == 1, "single inspection camera");
        Check(boxes.Count == 4 && station.GetComponentsInChildren<AxleBoxInteractable>().Length == 4, "four interaction targets");
        const string expectedAsset = "Assets/_Project/Models/InspectionBogie.fbx";
        foreach (var box in boxes.Values.OrderBy(box => box.position))
        {
            var mesh = box.bodyRenderer.GetComponent<MeshFilter>().sharedMesh;
            var path = AssetDatabase.GetAssetPath(mesh);
            Check(path == expectedAsset, box.position + " visual housing uses " + path);
        }
        var barrier = station.transform.Find("Inspection bay").GetComponent<BoxCollider>().bounds;
        Debug.Log("[StationCheck] Imported model bounds " + barrier);
        var origin = player.transform.position;

        // Push into the bogie. Its central envelope must block the capsule before the camera enters.
        for (int i = 0; i < 80; i++) player.Walk(Vector2.up, Vector2.zero, 0.02f);
        var end = player.transform.position;
        float gap = end.x < barrier.center.x ? barrier.min.x - end.x : end.x - barrier.max.x;
        Check(gap >= 0.20f && gap < 0.42f && Vector3.Distance(end, origin) > 1f, "walk and imported bogie collision");
        station.Pause();
        Check(station.CurrentView == InspectionStation.View.Paused && Time.timeScale == 0, "pause");
        station.Resume();
        Check(Time.timeScale > 0 && station.CurrentView == InspectionStation.View.Walking, "resume");

        double start = Time.realtimeSinceStartupAsDouble;
        int rendered = 0;
        Camera.CameraCallback countRender = cam => { if (cam == player.Eye) rendered++; };
        Camera.onPostRender += countRender;
        foreach (var id in new[] { "1L", "2L", "2R", "1R" })
        {
            var box = boxes[id];
            ApproachBox(player, box, barrier);
            Check(player.Aim() == box, id + " centre ray");
            if (!review && !Application.isBatchMode && id == "1L")
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, scenario ? "../Library/phase-c-walking.png" : "../Library/phase-a-fbx-walking.png"));
                yield return null;
            }
            AimAt(player, box);
            station.Interact();
            Check(station.CurrentView == InspectionStation.View.Terminal && station.OpenBox == box &&
                station.Result == null, id + " terminal opened");
            if (review)
            {
                station.StartReview();
                Check(station.CurrentView == InspectionStation.View.Terminal, id + " review requires successful diagnosis");
            }
            station.RunReplay();
            if (scenario)
            {
                Check(station.OpenSlot?.position == id && station.OpenSlot.sampling_rate == 12000 &&
                    bogie.CurrentCase == null && bogie.FindCaseByPosition(id) == null &&
                    !bogie.IsRunning && station.Result == null, id + " reads only its session slot");
                station.RunLiveDiagnosis();
                double timeout = Time.realtimeSinceStartupAsDouble + 12;
                while (station.IsDiagnosing && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
                Check(!station.IsDiagnosing && station.Result == null, id + " real request completed without replay");
                if (missingModel)
                {
                    Check(station.LiveResult == null && !string.IsNullOrEmpty(station.DiagnosisError) &&
                        station.DiagnosisError.Contains("模型"), id + " explicit missing model error: " + station.DiagnosisError);
                }
                else
                {
                    var result = station.LiveResult;
                    Check(result != null && result.position == id &&
                        result.sample_token == station.OpenSlot.sample_token && station.DiagnosisError == null,
                        id + " live inference response " + station.DiagnosisError);
                    if (id == "2L")
                        Check(result.label_pred == "inner" && Mathf.Abs(result.confidence - 0.5801128f) < 0.00001f,
                            "synthetic validation case matches baseline live model");
                    Debug.Log($"[StationCheck] live {id} {result.label_pred} {result.confidence:F6} {result.model_version} {result.inference_ms:F3} ms");
                }
            }
            else
            {
                Check(bogie.CurrentCase?.position == id, id + " replay case binding");
                double timeout = Time.realtimeSinceStartupAsDouble + 12;
                while (station.Result == null && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
                Check(station.Result != null && station.Result == bogie.FindCaseByPosition(id), id + " replay result");
            }
            if (review && (workflow || id == "1L" || id == "2L"))
            {
                var exercise = ReviewAt(station, player, box, workflow);
                while (exercise.MoveNext()) yield return exercise.Current;
            }
            if (!review && !Application.isBatchMode && id == (scenario ? "2L" : "1L"))
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, scenario ? "../Library/phase-c-terminal.png" : "../Library/phase-a-fbx-terminal.png"));
                yield return null;
            }
            station.Resume();
            Check(station.OpenBox == null && station.Result == null && station.LiveResult == null &&
                station.DiagnosisError == null, id + " terminal closed");
        }
        if (workflow)
        {
            station.OpenWorkflow();
            var desk = station.Workflow;
            while (desk.IsBusy) yield return null;
            var report = desk.Summary;
            Check(report != null && desk.Error == null && report.score.complete && report.score.total == 100 &&
                report.model.correct == 3 && report.model.evaluated == 4 && report.rows.All(r => r.Issued && r.visited),
                "four orders, player 100/100, AI 3/4: " + desk.Error);
            Check(report.Find("2L").model_error == "wrong_part" && report.Find("2L").operator_error == "correct",
                "2L correction retained independently of AI");
            Debug.Log("[StationCheck] completed session " + report.session_id);
            if (!Application.isBatchMode)
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-e-summary.png"));
                yield return null;
                yield return null;
            }
            station.CloseWorkflow();
            Check(station.CurrentView == InspectionStation.View.Walking, "return from summary to workshop");
        }
        if (review)
        {
            foreach (var mapping in new[] {
                ("outer_damage", "Outer", "inspect_outer", "local_pits", 1f),
                ("inner_damage", "Inner", "inspect_inner", "surface_line", 2f),
                ("roller_damage", "Roller_0", "inspect_rollers", "scored_surface", 3f),
                ("normal", (string)null, "", "", 0f) })
            {
                using (var preview = new BearingReviewView(boxes["2L"]))
                {
                    var observations = mapping.Item5 == 0 ? Array.Empty<ReviewObservation>() :
                        new[] { new ReviewObservation { step = mapping.Item3, surface = mapping.Item4 } };
                    preview.Apply(new ReviewSnapshot { state = "truth_revealed", evidence_key = mapping.Item1,
                        steps_completed = new[] { "open_cover", "inspect_section", "expose_bearing" },
                        section = new ReviewSection { roller_skew_degrees = mapping.Item5 == 3 ? 14 : 0 },
                        observations = observations }, -1);
                    Check(preview.EvidenceRenderer?.name == mapping.Item2, "FBX evidence target " + mapping.Item1);
                    if (mapping.Item5 > 0)
                    {
                        var material = preview.EvidenceRenderer.sharedMaterial;
                        Check(material.shader.name == "Zhixing/Review Bearing Surface" &&
                            material.GetFloat("_Mode") == mapping.Item5, "individual surface style " + mapping.Item1);
                        CheckSurfacePixels(preview, (int)mapping.Item5 - 1, mapping.Item1);
                    }
                    if (mapping.Item1 == "outer_damage")
                    {
                        var ring = preview.EvidenceRenderer.transform;
                        var before = ring.position;
                        var angle = ring.rotation;
                        preview.Focus(0);
                        Check(preview.IsFocused, "focus isolates selected review part");
                        preview.MovePart(0, new Vector2(0.08f, 0.05f));
                        Check(Vector3.Distance(before, ring.position) > 0.03f, "drag moves selected ring");
                        preview.RotatePart(0, new Vector2(35, 20));
                        Check(Quaternion.Angle(angle, ring.rotation) > 10, "rotate changes selected ring pose");
                        var camera = GameObject.Find("Disassembly preview/Review close-up")?.GetComponent<Camera>();
                        if (camera != null)
                        {
                            var size = camera.orthographicSize;
                            preview.AdjustZoom(-2);
                            Check(camera.orthographicSize < size, "scroll zooms the review image");
                        }
                        preview.Focus(-1);
                        preview.ResetView();
                        Check(Vector3.Distance(before, ring.position) < 0.001f && Quaternion.Angle(angle, ring.rotation) < 0.1f,
                            "reset restores ring pose");
                    }
                    if (mapping.Item1 == "roller_damage")
                    {
                        Check(preview.EvidenceRenderer.transform.parent.Find("Roller") != null,
                            "FBX reference roller moves with the other rolling elements");
                        preview.Focus(2);
                        Check(preview.IsRollerFocused && preview.RollerCount > 1 && !preview.EvidenceRenderer.forceRenderingOff,
                            "roller close-up opens on the first roller");
                        preview.ChangeRoller(1);
                        Check(preview.RollerIndex == 1 && preview.EvidenceRenderer.forceRenderingOff,
                            "roller navigation isolates the next roller");
                        preview.ChangeRoller(-1);
                        Check(preview.RollerIndex == 0 && !preview.EvidenceRenderer.forceRenderingOff,
                            "roller navigation returns to the first roller");
                    }
                }
                yield return null;
            }
            var surfaceSession = InspectAllSurfaces(station, player, boxes, barrier);
            while (surfaceSession.MoveNext()) yield return surfaceSession.Current;
        }
        double elapsed = Time.realtimeSinceStartupAsDouble - start;
        Camera.onPostRender -= countRender;
        if (rendered > 0)
            Debug.LogFormat("[StationCheck] Game camera {0} renders / {1:F2}s = {2:F1} FPS; graphics={3}; size={4}x{5}",
                rendered, elapsed, rendered / elapsed, SystemInfo.graphicsDeviceName, Screen.width, Screen.height);
        var priorSessionId = station.Session?.session_id;
        station.Pause();
        station.ReturnToMenu();
        Check(Camera.main == legacyCamera && Camera.allCamerasCount == 1 && Time.timeScale > 0, "restore overview");
        Check(station.Session == null && bogie.CurrentCase == null, "return resets case state");
        if (scenario)
        {
            station.StartScenario("fixed_demo", "20261211");
            while (station.IsCreatingScenario) yield return null;
            Check(station.Session != null && station.Session.session_id != priorSessionId, "new session after re-entering");
            if (workflow)
            {
                station.OpenWorkflow();
                while (station.Workflow.IsBusy) yield return null;
                Check(station.Workflow.Summary?.score.total == 0 && station.Workflow.Summary.rows.All(r =>
                    !r.Issued && !r.Diagnosed && !r.visited), "next session has no stale orders or points");
                station.CloseWorkflow();
            }
        }
        else station.Enter();
        Check(Object.FindObjectsOfType<CharacterController>().Length == 1 &&
            Vector3.Distance(player.transform.position, origin) < 0.01f, "re-enter at spawn without duplicate rig");
        station.ReturnToMenu();
    }

    static IEnumerator InspectAllSurfaces(InspectionStation station, InspectionPlayer player,
        System.Collections.Generic.Dictionary<string, AxleBoxPart> boxes, Bounds barrier)
    {
        station.ReturnToMenu();
        station.StartScenario("balanced", "20261211");
        while (station.IsCreatingScenario) yield return null;
        Check(station.Session != null, "balanced inspection session");
        foreach (var entry in new[] {
            (Box: "1R", Part: 1, Step: "inspect_inner", Cue: "surface_line", Capture: "inner"),
            (Box: "2L", Part: 2, Step: "inspect_rollers", Cue: "scored_surface", Capture: "roller"),
            (Box: "2R", Part: 0, Step: "inspect_outer", Cue: "local_pits", Capture: "outer") })
        {
            ApproachBox(player, boxes[entry.Box], barrier);
            station.Interact();
            Check(station.OpenBox == boxes[entry.Box], "balanced terminal " + entry.Box);
            station.RunLiveDiagnosis();
            while (station.IsDiagnosing) yield return null;
            Check(station.LiveResult != null, "balanced diagnosis " + entry.Box);
            station.StartReview();
            var review = station.Review;
            while (review.IsBusy) yield return null;
            foreach (var step in new[] { "open_cover", "inspect_section", "expose_bearing" })
            {
                review.PerformStep(step);
                while (review.IsBusy) yield return null;
                if (step == "open_cover" && entry.Box == "2L")
                {
                    var check = InspectSection(review, boxes[entry.Box]);
                    while (check.MoveNext()) yield return check.Current;
                }
            }
            review.SelectPart(entry.Part);
            while (review.IsBusy) yield return null;
            Check(!review.Snapshot.Revealed && review.Snapshot.observations.Any(observation =>
                observation.step == entry.Step && observation.surface == entry.Cue),
                "balanced " + entry.Box + " observation before submission " + entry.Cue);
            review.ToggleFocus();
            if (!Application.isBatchMode)
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath,
                    "../Library/phase-d3-" + entry.Capture + ".png"));
                yield return null;
                yield return null;
            }
            station.CloseReview();
            station.Resume();
        }
    }

    static IEnumerator InspectSection(InspectionReview review, AxleBoxPart box)
    {
        Check(review.InSection && !review.Snapshot.Revealed && review.Snapshot.observations.Length == 0,
            "assembled section is available before component inspection");
        var rig = GameObject.Find("Disassembly preview");
        var renderers = rig.GetComponentsInChildren<Renderer>();
        var housing = renderers.Single(renderer => renderer.name == "Housing").GetComponent<MeshFilter>();
        var outer = renderers.Single(renderer => renderer.name == "Outer").GetComponent<MeshFilter>();
        Check(outer.sharedMesh.GetIndexCount(1) > 0 && housing.sharedMesh.GetIndexCount(1) > 0,
            "longitudinal cut includes the original ring mesh and half of the original housing");
        var sourceRoller = box.transform.Find("Bearing/Rollers/Roller_0");
        var roller = renderers.Single(renderer => renderer.name == "Roller_0").transform;
        Check(Mathf.Abs(Quaternion.Angle(sourceRoller.rotation, roller.rotation) - 14) < 0.1f,
            "assembled reference roller mesh is tilted by 14 degrees");
        float longitudinalHousingLength = housing.sharedMesh.bounds.size.magnitude;
        if (!Application.isBatchMode)
        {
            yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d4-longitudinal.png"));
            yield return null;
            review.ToggleSectionAxis();
            yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d4-axis.png"));
            yield return null;
        }
        review.ShowSectionPlane(true);
        Check(outer.sharedMesh.GetIndexCount(1) > 0 && housing.sharedMesh.GetIndexCount(1) > 0 &&
            Mathf.Abs(longitudinalHousingLength - housing.sharedMesh.bounds.size.magnitude) > 0.0001f,
            "transverse cut recuts the original parts");
        if (!Application.isBatchMode)
        {
            review.ToggleSectionAxis();
            yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d4-transverse.png"));
            yield return null;
        }
    }

    static void CheckSurfacePixels(BearingReviewView preview, int part, string cue)
    {
        if (!(preview.Image is RenderTexture target)) return;
        preview.Focus(part);
        var camera = GameObject.Find("Disassembly preview/Review close-up").GetComponent<Camera>();
        var material = preview.EvidenceRenderer.sharedMaterial;
        float mode = material.GetFloat("_Mode");
        var previousTarget = RenderTexture.active;
        var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            var rect = new Rect(0, 0, target.width, target.height);
            RenderTexture.active = target;
            pixels.ReadPixels(rect, 0, 0, false);
            var damaged = pixels.GetPixels32();
            material.SetFloat("_Mode", 0);
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(rect, 0, 0, false);
            var clean = pixels.GetPixels32();
            int changed = 0;
            for (int i = 0; i < clean.Length; i++)
                if (Mathf.Abs(clean[i].r - damaged[i].r) > 22) changed++;
            Check(changed >= 120, cue + " is visible from the initial close-up (" + changed + " pixels)");
        }
        finally
        {
            material.SetFloat("_Mode", mode);
            RenderTexture.active = previousTarget;
            Object.Destroy(pixels);
            preview.Focus(-1);
        }
    }

    static IEnumerator ReviewAt(InspectionStation station, InspectionPlayer player, AxleBoxPart box, bool workflow)
    {
        var id = box.position;
        var diagnosis = station.LiveResult;
        var review = station.Review;
        station.StartReview();
        while (review.IsBusy) yield return null;
        Check(review.Snapshot?.state == "not_started" && review.EvidenceRenderer == null &&
            string.IsNullOrEmpty(review.Snapshot.label_true), id + " opens intact review without truth: " + review.Error);
        review.SubmitFinding("normal");
        Check(!review.IsBusy && !review.Snapshot.Revealed, id + " cannot submit before steps");

        foreach (var step in new[] { "open_cover", "inspect_section", "expose_bearing", "inspect_inner", "inspect_outer",
            "inspect_rollers", "inspect_cage", "record_evidence" })
        {
            review.PerformStep(step);
            while (review.IsBusy) yield return null;
            Check(review.Snapshot.HasStep(step) && review.EvidenceRenderer == null &&
                string.IsNullOrEmpty(review.Snapshot.label_true), id + " recorded " + step + " with truth hidden");
            if (id == "2L" && step == "inspect_inner")
            {
                station.CloseReview();
                station.Resume();
                AimAt(player, box);
                station.Interact();
                Check(station.LiveResult == diagnosis, id + " keeps diagnosis on reopening box");
                station.StartReview();
                while (review.IsBusy) yield return null;
                Check(review.Snapshot.HasStep(step), id + " resumes recorded inspection steps");
            }
            if (!Application.isBatchMode && id == "2L" && step == "inspect_cage")
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d2-inspection.png"));
                yield return null;
            }
        }

        if (id == "2L")
        {
            Check(review.Snapshot.observations.Single(item => item.step == "inspect_outer").surface == "local_pits" &&
                review.Snapshot.observations.Single(item => item.step == "inspect_inner").surface == "even_surface",
                "2L simulated surface observations precede truth reveal");
            review.SelectPart(0);
            review.ShowTool(1);
            double timeout = Time.realtimeSinceStartupAsDouble + 8;
            while (review.CurrentSignal == null && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
            var outer = review.CurrentSignal;
            Check(outer != null && outer.reference_code == "BPFO" && Mathf.Abs(outer.reference_hz - 104.56f) < 0.02f &&
                outer.synthetic && outer.input_samples == 1024 && outer.stft_colors.Length == outer.time_ms.Length * outer.frequency_hz.Length,
                "2L outer analysis uses the current waveform");
            if (!Application.isBatchMode)
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d2-spectrogram.png"));
                yield return null;
            }
            review.ShowTool(2);
            if (!Application.isBatchMode)
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d2-envelope.png"));
                yield return null;
            }
            review.SelectPart(1);
            timeout = Time.realtimeSinceStartupAsDouble + 8;
            while (review.CurrentSignal == null && Time.realtimeSinceStartupAsDouble < timeout) yield return null;
            var inner = review.CurrentSignal;
            Check(inner != null && inner.reference_code == "BPFI" && inner.stft_colors.SequenceEqual(outer.stft_colors),
                "part reference changes while sensor data stays the same");
            review.SelectPart(0);
            review.ShowTool(0);
        }

        if (!Application.isBatchMode && id == "2L")
        {
            review.ToggleFocus();
            yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d2-focus.png"));
            yield return null;
            review.ToggleFocus();
        }

        string finding = id == "1L" ? "normal" : "outer";
        review.SubmitFinding(finding);
        while (review.IsBusy) yield return null;
        var result = review.Snapshot;
        Check(result.Revealed && result.operator_correct && result.operator_finding == finding &&
            result.label_true == finding && result.diagnosis.request_id == diagnosis.request_id &&
            result.diagnosis.label_pred == diagnosis.label_pred, id + " reveals truth after operator submission: " + review.Error);
        if (finding == "normal")
            Check(review.EvidenceRenderer == null, id + " normal has no damage overlay");
        else
            Check(review.EvidenceRenderer?.name == "Outer", id + " highlights the FBX outer ring");
        review.FinalizeFinding(finding);
        while (review.IsBusy) yield return null;
        Check(review.Snapshot.final_finding == finding && review.Snapshot.operator_finding == finding &&
            station.LiveResult == diagnosis, id + " stores model, operator and final independently");
        if (!Application.isBatchMode && id == "2L")
        {
            yield return null;
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-d2-review.png"));
            yield return null;
        }
        if (workflow)
        {
            station.OpenWorkflow();
            var desk = station.Workflow;
            while (desk.IsBusy) yield return null;
            Check(desk.Current?.Finalized == true && desk.Current.visited && !desk.Current.Decided &&
                desk.Current.diagnosis.request_id == diagnosis.request_id && desk.Error == null,
                id + " opens matching decision record: " + desk.Error);
            if (!Application.isBatchMode && id == "2L")
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-e-decision.png"));
                yield return null;
            }
            desk.Decide(finding == "normal" ? "monitor" : "inspect",
                finding == "normal" ? "各分件表面均匀，按计划监测。" : "外圈滚道可见局部剥落，安排专项检查。");
            while (desk.IsBusy) yield return null;
            Check(desk.Current.Decided && !desk.Current.Issued && desk.Current.action_correct && desk.Error == null,
                id + " decision saved separately from work order: " + desk.Error);
            desk.Issue();
            while (desk.IsBusy) yield return null;
            Check(desk.Current.Issued && desk.Error == null && desk.Current.work_order.final_decision == finding &&
                DateTimeOffset.Parse(desk.Current.work_order.deadline) > DateTimeOffset.Parse(desk.Current.work_order.created_at),
                id + " persisted order with dynamic deadline: " + desk.Error);
            if (!Application.isBatchMode && id == "2L")
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, "../Library/phase-e-order.png"));
                yield return null;
                yield return null;
            }
            station.CloseWorkflow();
        }
        else station.CloseReview();
        Check(station.CurrentView == InspectionStation.View.Terminal && !review.IsOpen, id + " closes review preview");
    }

    static void AimAt(InspectionPlayer player, AxleBoxPart box)
    {
        var toward = box.bodyRenderer.bounds.center - player.Eye.transform.position;
        var rotation = Quaternion.LookRotation(toward).eulerAngles;
        var yaw = Mathf.DeltaAngle(player.transform.eulerAngles.y, rotation.y);
        var pitch = Mathf.DeltaAngle(player.Eye.transform.localEulerAngles.x, rotation.x);
        player.Walk(Vector2.zero, new Vector2(yaw, -pitch) / player.Sensitivity, 0);
        Physics.SyncTransforms();
    }

    static void ApproachBox(InspectionPlayer player, AxleBoxPart box, Bounds barrier)
    {
        var housing = box.bodyRenderer.bounds.center;
        float side = Mathf.Sign(housing.x - barrier.center.x);
        var goal = new Vector3((side < 0 ? barrier.min.x : barrier.max.x) + side * 0.95f, 0, housing.z);
        if (side != Mathf.Sign(player.transform.position.x - barrier.center.x))
        {
            float aisle = barrier.min.z - 0.9f;
            WalkTo(player, new Vector3(player.transform.position.x, 0, aisle));
            WalkTo(player, new Vector3(goal.x, 0, aisle));
        }
        WalkTo(player, goal);
        AimAt(player, box);
    }

    static void WalkTo(InspectionPlayer player, Vector3 goal)
    {
        for (int i = 0; i < 300; i++)
        {
            var offset = goal - player.transform.position;
            offset.y = 0;
            if (offset.magnitude < 0.06f) return;
            var local = player.transform.InverseTransformDirection(offset.normalized);
            player.Walk(new Vector2(local.x, local.z), Vector2.zero, 0.02f);
        }
        throw new InvalidOperationException("blocked walking to " + goal + " at " + player.transform.position);
    }
}
