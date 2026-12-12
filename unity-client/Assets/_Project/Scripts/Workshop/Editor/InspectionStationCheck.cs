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

    static void Begin(bool scenario, bool missingModel = false)
    {
        SessionState.SetBool(RunScenarioKey, scenario);
        SessionState.SetBool(MissingModelKey, missingModel);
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
            SessionState.GetBool(MissingModelKey, false))));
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

    static IEnumerator Visit(InspectionStation station, bool scenario, bool missingModel)
    {
        yield return null;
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
            Check(player.Aim() == box, id + " centre ray");
            if (!Application.isBatchMode && id == "1L")
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, scenario ? "../Library/phase-c-walking.png" : "../Library/phase-a-fbx-walking.png"));
                yield return null;
            }
            AimAt(player, box);
            station.Interact();
            Check(station.CurrentView == InspectionStation.View.Terminal && station.OpenBox == box &&
                station.Result == null, id + " terminal opened");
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
            if (!Application.isBatchMode && id == (scenario ? "2L" : "1L"))
            {
                yield return null;
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Application.dataPath, scenario ? "../Library/phase-c-terminal.png" : "../Library/phase-a-fbx-terminal.png"));
                yield return null;
            }
            station.Resume();
            Check(station.OpenBox == null && station.Result == null && station.LiveResult == null &&
                station.DiagnosisError == null, id + " terminal closed");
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
        }
        else station.Enter();
        Check(Object.FindObjectsOfType<CharacterController>().Length == 1 &&
            Vector3.Distance(player.transform.position, origin) < 0.01f, "re-enter at spawn without duplicate rig");
        station.ReturnToMenu();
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
