using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Zhixing.Flow;
using Zhixing.Model;

public static class MetroInspectionBuild
{
    const string BaseScene = "Assets/_Project/Scenes/InspectionDemo.unity";
    public const string ScenePath = "Assets/_Project/Scenes/MetroInspection.unity";
    const string SurfaceAsset = "Assets/_Project/Materials/MetroStation.asset";

    [MenuItem("智行/地铁巡检/生成地铁站场景")]
    public static void GenerateScene()
    {
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(BaseScene);
        var dashboard = UnityEngine.Object.FindObjectOfType<InspectionDashboard>();
        if (dashboard == null || dashboard.bogieModel == null)
            throw new InvalidOperationException("巡检演示场景缺少轴箱、转向架或巡检面板。");
        var targets = dashboard.bogieModel.GetComponentsInChildren<AxleBoxPart>();
        if (!targets.Select(box => box.position).OrderBy(id => id)
                .SequenceEqual(new[] { "1L", "1R", "2L", "2R" }))
            throw new InvalidOperationException("转向架必须包含 1L、1R、2L、2R 四个轴箱。");

        var station = dashboard.gameObject.AddComponent<MetroStationTraversal>();
        dashboard.station = station;
        station.dashboard = dashboard;
        station.targets = targets;
        station.inspectionLights = UnityEngine.Object.FindObjectsOfType<Light>();
        station.stationWorld = new GameObject("Zhixing Metro Station");

        var art = new StationArt();
        art.BuildStation(station.stationWorld.transform);
        art.BuildTrain(station.stationWorld.transform, dashboard.bogieModel);
        art.BuildInspector(station);

        var camera = new GameObject("Third-person Camera").AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(34, 52, 66, 255);
        camera.fieldOfView = 57;
        camera.nearClipPlane = 0.07f;
        camera.farClipPlane = 55f;
        var look = Quaternion.Euler(MetroStationTraversal.SpawnView.y, MetroStationTraversal.SpawnView.x, 0f);
        camera.transform.SetPositionAndRotation(MetroStationTraversal.SpawnPoint + Vector3.up * 1.22f +
            look * new Vector3(0.53f, 0f, -3.45f), look);
        station.viewCamera = camera;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = camera.backgroundColor;
        RenderSettings.fogStartDistance = 11f;
        RenderSettings.fogEndDistance = 43f;
        RenderSettings.fog = true;
        dashboard.modelCamera.enabled = false;
        foreach (var light in station.inspectionLights) light.enabled = false;
        if (dashboard.track != null) dashboard.track.SetActive(false);
        AssetDatabase.SaveAssets();
        if (!EditorSceneManager.SaveScene(scene, ScenePath, true))
            throw new IOException("无法保存地铁站巡检场景。");
        EditorSceneManager.OpenScene(ScenePath);
    }

    [MenuItem("智行/地铁巡检/打包 Windows 64 位")]
    public static void BuildWindows()
    {
        if (!File.Exists(ScenePath)) throw new FileNotFoundException("请先生成地铁站巡检场景。", ScenePath);
        string path = Environment.GetEnvironmentVariable("ZHIXING_BUILD_PATH");
        if (string.IsNullOrEmpty(path)) path = "../Build/MetroInspection/BearingPHM.exe";
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, path, BuildTarget.StandaloneWindows64,
            BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("地铁巡检打包失败：" + report.summary.result);
        Debug.Log("[地铁巡检] Windows 打包成功：" + path);
    }

    sealed class StationArt
    {
        readonly Material _tile = Paint("Ceramic", 169, 181, 181, 0.32f);
        readonly Material _floor = Paint("Platform terrazzo", 119, 134, 144, 0.59f);
        readonly Material _tileDark = Paint("Basalt", 59, 76, 86, 0.26f);
        readonly Material _concrete = Paint("Concrete", 114, 130, 137, 0.21f);
        readonly Material _night = Paint("Track charcoal", 24, 34, 46, 0.25f);
        readonly Material _steel = Paint("Brushed steel", 150, 174, 183, 0.52f, 0.30f);
        readonly Material _metal = Paint("Car enamel", 181, 206, 216, 0.53f, 0.22f);
        readonly Material _navy = Paint("Midnight blue", 21, 44, 60, 0.41f);
        readonly Material _teal = Paint("Metro turquoise", 0, 148, 143, 0.56f);
        readonly Material _glass = Paint("Smoked glazing", 20, 51, 70, 0.88f, 0.30f);
        readonly Material _glassLight = Paint("Glazing reflection", 68, 116, 137, 0.66f);
        readonly Material _yellow = Paint("Tactile yellow", 222, 157, 37, 0.32f);
        readonly Material _paper = Paint("Sign white", 224, 243, 234, 0.17f);
        readonly Material _lamp = Paint("Neutral LED", 212, 233, 248, 0.25f, 0f, true);
        readonly Material _cyanLamp = Paint("Teal guide light", 72, 231, 212, 0.28f, 0f, true);
        readonly Material _warmLamp = Paint("Warm white LED", 255, 222, 161, 0.28f, 0f, true);
        readonly Material _copper = Paint("Copper panel accent", 191, 116, 53, 0.44f, 0.22f);
        readonly Material _amber = Paint("Amber LED", 255, 183, 70, 0.34f, 0f, true);
        readonly Material _rust = Paint("Inspector jacket", 232, 110, 39, 0.26f);
        readonly Material _helmet = Paint("Safety helmet", 255, 204, 76, 0.56f);
        readonly Material _skin = Paint("Face and neck", 162, 111, 83, 0.37f);

        public StationArt()
        {
            ApplySurface(_floor, "Terrazzo and grout", (x, y) =>
            {
                float course = x * 6f;
                float edge = Mathf.Min(Mathf.Repeat(course, 1f), 1f - Mathf.Repeat(course, 1f));
                if (edge < 0.035f || y < 0.012f || y > 0.988f) return 0.54f;
                float tileTone = Mathf.PerlinNoise(Mathf.Floor(course) * 2.39f, 4.31f) * 0.12f;
                return 0.76f + tileTone + Mathf.PerlinNoise(x * 111f, y * 59f) * 0.19f;
            });
            ApplySurface(_tile, "Fine ceramic", (x, y) =>
                0.86f + Mathf.PerlinNoise(x * 47f, y * 49f) * 0.13f);
            ApplySurface(_steel, "Steel grain", (x, y) =>
                0.74f + Mathf.PerlinNoise(x * 3.4f, y * 96f) * 0.25f);
            ApplySurface(_night, "Ballast and dark hardware", (x, y) =>
                0.71f + Mathf.PerlinNoise(x * 36f, y * 50f) * 0.30f);
        }

        public void BuildStation(Transform world)
        {
            var tracks = Group(world, "Track and two service walkways");
            Block(tracks, "Slab track", 0, -0.16f, 5.5f, 3.1f, 0.16f, 31f, _night);
            for (int i = -15; i < 34; i++)
            {
                float z = 0.62f * i;
                Block(tracks, "Concrete sleeper", 0, -0.04f, z, 2.45f, 0.13f, 0.22f, _tileDark);
                foreach (float rail in new[] { -0.718f, 0.718f })
                    Block(tracks, "Rail fastener", rail, 0.026f, z, 0.23f, 0.04f, 0.15f, _navy);
            }
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * 0.718f;
                Block(tracks, "Running rail · top", x, 0.087f, 5.5f, 0.084f, 0.033f, 31f, _steel);
                Block(tracks, "Running rail · web", x, 0.046f, 5.5f, 0.034f, 0.076f, 31f, _navy);
                BuildPlatform(world, side);
            }

            Block(tracks, "Staff crossover", 0, 0.003f, -4.56f, 3.30f, 0.055f, 1.53f, _tileDark);
            for (int i = -7; i <= 7; i++)
            {
                Block(tracks, "Crossing chevron", i * 0.21f, 0.033f, -5.25f, 0.105f, 0.006f, 0.09f, _yellow);
                Block(tracks, "Crossing chevron", i * 0.21f, 0.033f, -3.86f, 0.105f, 0.006f, 0.09f, _yellow);
            }
            Barrier(tracks, "Protected track · train side", 0, 1.02f, 7.43f, 2.89f, 2.05f, 22.38f);
            Barrier(tracks, "Protected track · tunnel side", 0, 1.02f, -8.32f, 2.9f, 2.05f, 5.92f);
            Barrier(tracks, "Near corridor limit", 0, 1.02f, -9.07f, 14.8f, 2.05f, 0.24f);
            Barrier(tracks, "Far corridor limit", 0, 1.02f, 16.85f, 14.8f, 2.05f, 0.24f);
            BuildRoof(world);

            var entry = Group(world, "Wayfinding and platform furniture");
            Board(entry, "Staff crossover", new Vector3(0, 3.83f, -3.66f), 2.65f, 0.44f,
                "SERVICE CROSSOVER", _navy);
            Board(entry, "Line and platform", new Vector3(4.06f, 3.28f, -0.3f), 2.92f, 0.62f,
                "01   ZHIXING STATION", _navy);
            Board(entry, "Platform direction", new Vector3(4.42f, 3.19f, 8.65f), 2.75f, 0.46f,
                "01   PLATFORM   >", _navy);
            Board(entry, "Service gate", new Vector3(-3.53f, 2.47f, -1.4f), 1.7f, 0.36f,
                "MAINTENANCE", _navy);
            BuildServiceBay(entry);
            for (int i = 0; i < 3; i++)
            {
                float z = 1.84f + 4.83f * i;
                Block(entry, "Bench plinth", 6.12f, 0.19f, z, 0.50f, 0.38f, 2.17f, _navy);
                for (int slat = 0; slat < 5; slat++)
                    Block(entry, "Bench seat slat", 5.75f + slat * 0.136f, 0.43f, z,
                        0.127f, 0.08f, 2.34f, _steel);
                for (int slat = 0; slat < 3; slat++)
                    Block(entry, "Bench back slat", 6.42f, 0.57f + slat * 0.155f, z,
                        0.08f, 0.141f, 2.34f, _teal);
                Block(entry, "Timetable frame", 7.06f, 1.94f, z, 0.12f, 1.02f, 1.42f, _navy);
                Block(entry, "Timetable face", 6.98f, 1.94f, z, 0.04f, 0.86f, 1.24f, _paper);
                Block(entry, "Route line", 6.95f, 2.09f, z, 0.018f, 0.045f, 0.95f, _teal);
                for (int dot = -2; dot <= 2; dot++)
                    Block(entry, "Stop on route", 6.935f, 2.09f, z + dot * 0.20f, 0.017f, 0.075f, 0.07f, _navy);
            }
            for (int side = -1; side <= 1; side += 2)
            {
                Block(entry, "Crossover wayfinding panel", 2.55f * side, 0.025f, -4.61f,
                    1.27f, 0.004f, 0.52f, _navy);
                var floorLabel = Group(entry, "Crossover floor legend");
                floorLabel.localPosition = new Vector3(2.55f * side, 0.030f, -4.61f);
                floorLabel.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Caption(floorLabel, "Crossover direction", side > 0 ? "<  SERVICE" : "SERVICE  >",
                    Vector3.zero, 0.251f);
            }
        }

        void BuildServiceBay(Transform entry)
        {
            foreach (int side in new[] { -1, 1 })
            {
                var bay = Group(entry, side > 0 ? "East inspection bay" : "West inspection bay");
                float x = side * 6.79f;
                Block(bay, "Recessed service bay", x, 1.40f, -3.55f, 0.20f, 2.79f, 2.38f, _navy);
                Block(bay, "Equipment access doors", x - side * 0.105f, 1.22f, -3.55f, 0.086f, 2.12f, 1.82f, _steel);
                Block(bay, "Gasket and center seam", x - side * 0.152f, 1.20f, -3.55f,
                    0.023f, 2.12f, 0.032f, _navy);
                Block(bay, "Copper service handles", x - side * 0.17f, 1.07f, -3.55f,
                    0.06f, 0.028f, 0.29f, _copper);
                for (int i = 0; i < 4; i++)
                    Block(bay, "Vent slot", x - side * 0.152f, 0.47f + i * 0.064f, -3.55f,
                        0.024f, 0.028f, 1.22f, _tileDark);
                Block(bay, "Service bay lamp", x - side * 0.21f, 2.62f, -3.55f,
                    0.19f, 0.06f, 1.94f, _warmLamp);
                PointLight(bay, "Service bay reflected light", new Vector3(x - side * 0.38f, 2.54f, -3.55f),
                    new Color32(255, 203, 141, 255), 4.3f, 1.10f);

                var sign = Group(bay, "Service access sign");
                sign.localPosition = new Vector3(x - side * 0.12f, 2.50f, -3.55f);
                sign.localRotation = Quaternion.Euler(0f, 90f * side, 0f);
                Caption(sign, "Service access lettering", "INSPECTION BAY", Vector3.zero, 0.225f);
            }
        }

        void BuildPlatform(Transform world, int side)
        {
            var platform = Group(world, side < 0 ? "West service platform" : "East service platform");
            Block(platform, "Platform slab", side * 4.36f, -0.15f, 5.12f, 5.75f, 0.30f, 29.8f, _tileDark);
            for (int i = 0; i < 24; i++)
            {
                float z = -8.81f + i * 1.22f;
                Block(platform, "Terrazzo tile course", 4.47f * side, 0.005f, z, 5.46f, 0.016f, 1.204f, _floor);
                Block(platform, "Edge treatment", side * 1.57f, 0.016f, z, 0.11f, 0.035f, 1.20f, _steel);
                Block(platform, "Tactile strip", side * 1.73f, 0.020f, z, 0.21f, 0.024f, 1.20f, _yellow);
                for (int j = -2; j <= 2; j++)
                    Block(platform, "Tactile ribs", side * 1.73f, 0.035f, z + 0.23f * j,
                        0.17f, 0.009f, 0.035f, _yellow);
            }
            Block(platform, "Dark service path border", side * 3.11f, 0.015f, 5.37f,
                0.062f, 0.006f, 29.1f, _tileDark);
            Block(platform, "Platform edge fascia", side * 1.519f, -0.10f, 5.37f,
                0.05f, 0.16f, 29.1f, _navy);
            Block(platform, "Wall foundation", 7.19f * side, 2.16f, 5.05f, 0.30f, 4.4f, 30.8f, _tileDark, true);
            for (int i = 0; i < 14; i++)
            {
                float z = -9.12f + i * 2.18f;
                Block(platform, "Wall cladding · upper", 7.01f * side, 2.97f, z, 0.09f, 2.31f, 2.149f, _tile);
                Block(platform, "Wall cladding · lower", 7.01f * side, 0.64f, z, 0.09f, 1.27f, 2.149f, _concrete);
            }
            Block(platform, "Continuous navy wall band", side * 6.94f, 1.50f, 5.0f, 0.095f, 0.41f, 30.7f, _navy);
            Block(platform, "Teal wall wayfinding line", side * 6.879f, 1.52f, 5.0f,
                0.040f, 0.07f, 30.7f, _teal);
            Block(platform, "Warm wall-wash strip", side * 6.94f, 3.87f, 5.0f,
                0.10f, 0.053f, 30.70f, _warmLamp);
            for (int i = 0; i < 5; i++)
            {
                float z = 0.65f + i * 4.05f;
                float x = 5.02f * side;
                Block(platform, "Column", x, 2.19f, z, 0.53f, 4.38f, 0.61f, _tile, true);
                Block(platform, "Column plinth", x, 0.20f, z, 0.64f, 0.40f, 0.72f, _tileDark);
                Block(platform, "Column band", x, 1.60f, z, 0.557f, 0.18f, 0.637f, _teal);
                Block(platform, "Column plate", x, 2.16f, z - 0.33f, 0.29f, 0.32f, 0.055f, _navy);
                Caption(platform, "Column number", "0" + (i + 1), new Vector3(x, 2.16f, z - 0.365f), 0.147f);
            }
        }

        void BuildRoof(Transform world)
        {
            var roof = Group(world, "Ceiling, lights and tunnel end");
            var overhead = new GameObject("Overhead soft light").AddComponent<Light>();
            overhead.transform.SetParent(roof, false);
            overhead.transform.localRotation = Quaternion.Euler(69f, -35f, 0f);
            overhead.type = LightType.Directional;
            overhead.color = new Color32(210, 231, 252, 255);
            overhead.intensity = 0.81f;
            overhead.shadows = LightShadows.Soft;
            overhead.shadowStrength = 0.58f;
            overhead.shadowBias = 0.13f;
            overhead.shadowNormalBias = 0.47f;
            Block(roof, "Suspended ceiling", 0, 4.59f, 5.96f, 14.6f, 0.24f, 32.7f, _tileDark, true);
            for (int i = 0; i < 21; i++)
            {
                float z = -9.05f + i * 1.57f;
                Block(roof, "Ceiling baffle", 0, 4.38f, z, 14.1f, 0.14f, 0.098f, _concrete);
            }
            foreach (float x in new[] { -5.87f, -2.40f, 2.40f, 5.87f })
            {
                Block(roof, "LED trunk", x, 4.35f, 4.94f, 0.29f, 0.19f, 29.8f, _navy);
                for (int i = 0; i < 12; i++)
                    Block(roof, "Linear LED", x, 4.241f, -8.4f + 2.46f * i,
                        0.145f, 0.055f, 2.33f, Mathf.Abs(x) > 4f ? _warmLamp : _lamp);
            }
            foreach (int side in new[] { -1, 1 })
            {
                PointLight(roof, "Car bay light", new Vector3(2.84f * side, 3.45f, -2.6f),
                    new Color32(209, 239, 255, 255), 8.4f, 1.43f);
                PointLight(roof, "Warm platform pool", new Vector3(5.78f * side, 3.35f, 2.98f),
                    new Color32(255, 215, 166, 255), 7.45f, 1.26f);
                PointLight(roof, "Platform light beyond the car", new Vector3(4.88f * side, 3.13f, 12.68f),
                    new Color32(157, 218, 240, 255), 9.8f, 0.94f);
            }
            foreach (int side in new[] { -1, 1 })
            {
                Block(roof, "End wall wing", 4.68f * side, 2.14f, 20.37f, 5.50f, 4.62f, 0.30f, _tileDark);
                Block(roof, "Tunnel side lining", 1.93f * side, 1.8f, 23.3f,
                    0.17f, 3.62f, 6.40f, _night);
                for (int i = 0; i < 3; i++)
                {
                    float z = 19.95f + i * 1.65f;
                    Block(roof, "Portal upright", 1.86f * side, 1.81f, z, 0.14f, 3.62f, 0.24f, _steel);
                    Block(roof, "Tunnel marker", 1.76f * side, 1.56f, z + 0.03f,
                        0.06f, 0.10f, 0.21f, _amber);
                }
            }
            Block(roof, "Tunnel header", 0, 4.0f, 20.35f, 4.04f, 0.80f, 0.36f, _navy);
            Block(roof, "Tunnel lintel light", 0, 3.62f, 20.08f, 3.70f, 0.055f, 0.15f, _cyanLamp);
            Block(roof, "Tunnel ceiling", 0, 3.64f, 23.3f, 4.04f, 0.18f, 6.40f, _night);
            Block(roof, "Tunnel darkness", 0, 1.80f, 26.51f, 4.04f, 3.60f, 0.22f, _night);
            foreach (var surface in roof.GetComponentsInChildren<Renderer>())
                surface.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void PointLight(Transform parent, string name, Vector3 position, Color color, float range, float intensity)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
        }

        public void BuildTrain(Transform world, Transform bogie)
        {
            var train = Group(world, "Line 01 · metro car 0107");
            const float front = -2.69f, rear = 11.23f;
            var body = new GameObject("Chamfered aluminum car body", typeof(MeshFilter), typeof(MeshRenderer));
            body.transform.SetParent(train, false);
            body.GetComponent<MeshFilter>().sharedMesh = CarBody(front, rear);
            body.GetComponent<MeshRenderer>().sharedMaterial = _metal;
            Block(train, "Roof conductor cover", 0, 3.48f, 4.20f, 1.45f, 0.18f, 10.89f, _navy);
            Block(train, "Underfloor equipment cabinet", 0, 0.83f, 4.50f, 1.81f, 0.43f, 5.50f, _navy);
            for (int i = 0; i < 6; i++)
                Block(train, "Roof cooling fin", 0, 3.60f, 3.32f + i * 0.36f, 1.03f, 0.07f, 0.12f, _steel);
            foreach (int side in new[] { -1, 1 })
            {
                Block(train, "Teal line livery", side * 1.454f, 2.962f, 4.27f, 0.044f, 0.17f, 13.88f, _teal);
                Block(train, "Sill trim", side * 1.456f, 1.39f, 4.27f, 0.042f, 0.10f, 13.88f, _navy);
                Block(train, "Waist rail", side * 1.457f, 2.092f, 4.27f, 0.024f, 0.036f, 13.73f, _steel);
                Block(train, "Brushed aluminum sill", side * 1.417f, 1.30f, 4.27f,
                    0.036f, 0.065f, 13.86f, _steel);
                foreach (float z in new[] { -0.74f, 1.70f, 2.89f, 5.18f, 6.39f, 8.72f, 10.06f })
                {
                    Block(train, "Window gasket", side * 1.477f, 2.48f, z, 0.049f, 0.685f, 1.06f, _navy);
                    Block(train, "Passenger window", side * 1.505f, 2.48f, z, 0.026f, 0.573f, 0.95f, _glass);
                    Block(train, "Tinted window reflection", side * 1.523f, 2.69f, z,
                        0.007f, 0.046f, 0.84f, _glassLight);
                }
                foreach (float z in new[] { 0.46f, 4.02f, 7.56f })
                {
                    Block(train, "Double sliding door seal", side * 1.477f, 2.01f, z, 0.049f, 1.67f, 1.15f, _navy);
                    foreach (int leaf in new[] { -1, 1 })
                    {
                        float leafZ = z + leaf * 0.277f;
                        Block(train, "Door leaf", side * 1.511f, 2.01f, leafZ, 0.044f, 1.61f, 0.53f, _steel);
                        Block(train, "Door glazing", side * 1.537f, 2.43f, leafZ, 0.018f, 0.62f, 0.36f, _glass);
                    }
                    Block(train, "Door threshold", side * 1.485f, 1.17f, z, 0.15f, 0.055f, 1.14f, _steel);
                    Block(train, "Door indicator", side * 1.513f, 2.909f, z,
                        0.029f, 0.045f, 0.245f, _amber);
                }
                foreach (float z in new[] { 2.24f, 4.68f, 7.15f })
                {
                    for (int i = 0; i < 4; i++)
                        Block(train, "Equipment grille", side * 0.912f, 0.75f + i * 0.054f, z,
                            0.035f, 0.024f, 0.41f, _tileDark);
                }
            }
            Cab(train, front, -1);
            Cab(train, rear, 1);
            foreach (var axle in bogie.GetComponentsInChildren<AxleBoxPart>())
            {
                var center = axle.bodyRenderer.bounds.center;
                float side = Mathf.Sign(center.x);
                var lamp = new Vector3(side * 1.42f, 1.056f, center.z);
                Block(train, "Underframe inspection lamp", lamp.x, lamp.y, lamp.z,
                    0.12f, 0.044f, 0.33f, _lamp);
                PointLight(train, "Soft axle illumination", lamp + new Vector3(side * 0.03f, -0.12f, 0f),
                    new Color32(207, 237, 255, 255), 1.35f, 0.74f);
            }
            var trailing = UnityEngine.Object.Instantiate(bogie.gameObject, train);
            trailing.name = "Trailing bogie · static display";
            trailing.transform.position += Vector3.forward * 8.45f;
            foreach (var box in trailing.GetComponentsInChildren<AxleBoxPart>())
                UnityEngine.Object.DestroyImmediate(box);
        }

        void Cab(Transform train, float z, int end)
        {
            var cab = Group(train, end < 0 ? "Leading cab" : "Trailing cab");
            Block(cab, "Sculpted dark front mask", 0, 2.35f, z + end * 0.034f,
                2.50f, 1.59f, 0.10f, _navy);
            Block(cab, "Wide windscreen", 0, 2.61f, z + end * 0.095f, 2.24f, 0.665f, 0.037f, _glass);
            Block(cab, "Windscreen mullion", 0, 2.57f, z + end * 0.124f, 0.047f, 0.62f, 0.020f, _navy);
            Block(cab, "Windscreen reflection", 0, 2.85f, z + end * 0.120f, 2.08f, 0.035f, 0.012f, _glassLight);
            Block(cab, "Teal nose panel", 0, 1.90f, z + end * 0.113f, 2.54f, 0.23f, 0.095f, _teal);
            Block(cab, "Pilot and buffer", 0, 1.14f, z + end * 0.17f, 1.94f, 0.24f, 0.26f, _navy);
            foreach (int side in new[] { -1, 1 })
            {
                Block(cab, "Headlamp housing", side * 0.94f, 1.90f, z + end * 0.18f,
                    0.41f, 0.133f, 0.057f, _navy);
                Block(cab, "Signal lamp", side * 0.94f, 1.91f, z + end * 0.214f, 0.31f, 0.052f, 0.025f,
                    end < 0 ? _lamp : _amber);
            }
            if (end < 0)
            {
                Caption(cab, "Route display", "01   ZHIXING", new Vector3(0, 3.035f, z - 0.10f), 0.187f);
                Caption(cab, "Fleet number", "0107", new Vector3(0, 1.89f, z - 0.171f), 0.13f);
                PointLight(cab, "Soft headlamp spill", new Vector3(0, 1.82f, z - 0.38f),
                    new Color32(178, 220, 254, 255), 4.1f, 0.61f);
            }
        }

        public void BuildInspector(MetroStationTraversal station)
        {
            var controller = new GameObject("Inspector").AddComponent<CharacterController>();
            controller.gameObject.layer = 2;
            controller.radius = 0.29f;
            controller.height = 1.78f;
            controller.center = new Vector3(0, 0.90f, 0);
            controller.stepOffset = 0.09f;
            controller.transform.position = MetroStationTraversal.SpawnPoint;
            station.player = controller;
            var avatar = Group(controller.transform, "Inspection technician");
            avatar.localRotation = Quaternion.Euler(0f, -16f, 0f);
            station.avatar = avatar;
            Shape(avatar, "Coverall", PrimitiveType.Capsule, 0, 1.16f, 0, 0.48f, 0.32f, 0.33f, _rust);
            Block(avatar, "High-visibility vest hem", 0, 1.00f, 0, 0.44f, 0.07f, 0.33f, _yellow);
            Block(avatar, "Utility belt", 0, 0.889f, 0, 0.41f, 0.126f, 0.28f, _navy);
            Shape(avatar, "Neck", PrimitiveType.Sphere, 0, 1.45f, 0, 0.15f, 0.17f, 0.15f, _skin);
            Shape(avatar, "Head", PrimitiveType.Sphere, 0, 1.57f, 0.018f, 0.245f, 0.275f, 0.24f, _skin);
            Shape(avatar, "Hard hat", PrimitiveType.Sphere, 0, 1.697f, -0.004f, 0.324f, 0.185f, 0.328f, _helmet);
            Shape(avatar, "Helmet brim", PrimitiveType.Cylinder, 0, 1.641f, 0.023f, 0.342f, 0.015f, 0.40f, _helmet);
            Block(avatar, "Instrument backpack", 0, 1.19f, -0.19f, 0.337f, 0.405f, 0.143f, _navy);
            Block(avatar, "Backpack reflector", 0, 1.23f, -0.265f, 0.282f, 0.058f, 0.018f, _paper);
            Block(avatar, "Backpack lower flap", 0, 1.05f, -0.266f, 0.281f, 0.122f, 0.022f, _tileDark);
            foreach (int side in new[] { -1, 1 })
            {
                Block(avatar, "Harness webbing", side * 0.119f, 1.31f, -0.16f, 0.041f, 0.235f, 0.075f, _navy);
                var arm = Group(avatar, side < 0 ? "Left shoulder" : "Right shoulder");
                arm.localPosition = new Vector3(side * 0.235f, 1.34f, 0);
                Shape(arm, "Sleeve", PrimitiveType.Capsule, 0, -0.185f, 0, 0.146f, 0.218f, 0.145f, _rust);
                Block(arm, "Sleeve reflector", 0, -0.304f, 0, 0.143f, 0.052f, 0.142f, _paper);
                Shape(arm, "Work glove", PrimitiveType.Sphere, 0, -0.425f, 0.014f, 0.116f, 0.15f, 0.12f, _navy);

                var leg = Group(avatar, side < 0 ? "Left hip" : "Right hip");
                leg.localPosition = new Vector3(side * 0.118f, 0.861f, 0);
                Shape(leg, "Work trousers", PrimitiveType.Capsule, 0, -0.34f, 0, 0.192f, 0.372f, 0.196f, _navy);
                Shape(leg, "Boot", PrimitiveType.Capsule, 0, -0.714f, 0.050f, 0.198f, 0.146f, 0.33f, _night);
                if (side < 0)
                {
                    station.leftArm = arm;
                    station.leftLeg = leg;
                }
                else
                {
                    station.rightArm = arm;
                    station.rightLeg = leg;
                }
            }
        }

        static Mesh CarBody(float front, float rear)
        {
            var mesh = AssetDatabase.LoadAllAssetsAtPath(SurfaceAsset).OfType<Mesh>()
                .FirstOrDefault(asset => asset.name == "Metro car section");
            if (mesh == null)
            {
                mesh = new Mesh { name = "Metro car section" };
                AssetDatabase.AddObjectToAsset(mesh, SurfaceAsset);
            }
            Vector2[] section =
            {
                new Vector2(-1.25f, 1.03f), new Vector2(1.25f, 1.03f),
                new Vector2(1.45f, 1.24f), new Vector2(1.45f, 3.00f),
                new Vector2(1.27f, 3.29f), new Vector2(0.87f, 3.46f),
                new Vector2(-0.87f, 3.46f), new Vector2(-1.27f, 3.29f),
                new Vector2(-1.45f, 3.00f), new Vector2(-1.45f, 1.24f)
            };
            int count = section.Length;
            var vertices = new Vector3[count * 6];
            var triangles = new int[count * 6 + (count - 2) * 6];
            for (int i = 0; i < count; i++)
            {
                var a = section[i];
                var b = section[(i + 1) % count];
                int v = i * 4, t = i * 6;
                vertices[v] = new Vector3(a.x, a.y, front);
                vertices[v + 1] = new Vector3(b.x, b.y, front);
                vertices[v + 2] = new Vector3(b.x, b.y, rear);
                vertices[v + 3] = new Vector3(a.x, a.y, rear);
                triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
                triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
                vertices[count * 4 + i] = new Vector3(a.x, a.y, front);
                vertices[count * 5 + i] = new Vector3(a.x, a.y, rear);
            }
            for (int i = 1; i < count - 1; i++)
            {
                int t = count * 6 + (i - 1) * 6;
                triangles[t] = count * 4;
                triangles[t + 1] = count * 4 + i + 1;
                triangles[t + 2] = count * 4 + i;
                triangles[t + 3] = count * 5;
                triangles[t + 4] = count * 5 + i;
                triangles[t + 5] = count * 5 + i + 1;
            }
            mesh.Clear();
            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static Material Paint(string name, byte r, byte g, byte b, float smoothness,
            float metal = 0f, bool emissive = false)
        {
            var material = AssetDatabase.LoadAllAssetsAtPath(SurfaceAsset).OfType<Material>()
                .FirstOrDefault(asset => asset.name == name);
            if (material == null)
            {
                material = new Material(Shader.Find("Standard")) { name = name };
                if (AssetDatabase.LoadMainAssetAtPath(SurfaceAsset) == null)
                    AssetDatabase.CreateAsset(material, SurfaceAsset);
                else AssetDatabase.AddObjectToAsset(material, SurfaceAsset);
            }
            material.color = new Color32(r, g, b, 255);
            material.SetFloat("_Glossiness", smoothness);
            material.SetFloat("_Metallic", metal);
            if (emissive)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", material.color * 0.68f);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static void ApplySurface(Material material, string name, Func<float, float, float> sample)
        {
            const int width = 256, height = 128;
            var texture = AssetDatabase.LoadAllAssetsAtPath(SurfaceAsset).OfType<Texture2D>()
                .FirstOrDefault(asset => asset.name == name);
            if (texture == null)
            {
                texture = new Texture2D(width, height, TextureFormat.RGBA32, true, true) { name = name };
                AssetDatabase.AddObjectToAsset(texture, SurfaceAsset);
            }
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                byte intensity = (byte)Mathf.RoundToInt(Mathf.Clamp01(
                    sample((x + 0.5f) / width, (y + 0.5f) / height)) * 255f);
                pixels[y * width + x] = new Color32(intensity, intensity, intensity, 255);
            }
            texture.SetPixels32(pixels);
            texture.filterMode = FilterMode.Trilinear;
            texture.wrapMode = TextureWrapMode.Repeat;
            texture.anisoLevel = 4;
            texture.Apply();
            material.mainTexture = texture;
            EditorUtility.SetDirty(texture);
            EditorUtility.SetDirty(material);
        }

        void Board(Transform parent, string name, Vector3 position, float width, float height,
            string label, Material material)
        {
            var board = Group(parent, name);
            board.localPosition = position;
            Block(board, "Sign housing", 0, 0, 0, width, height, 0.12f, material);
            const string linePrefix = "01   ";
            bool numbered = label.StartsWith(linePrefix, StringComparison.Ordinal);
            float badgeWidth = width * (numbered ? 0.133f : 0.034f);
            Block(board, "Teal platform badge", -width * 0.465f + badgeWidth * 0.5f, 0, -0.065f,
                badgeWidth, height * 0.69f, 0.016f, _teal);
            if (numbered)
            {
                Caption(board, "Line number", "01", new Vector3(-width * 0.40f, 0.015f, -0.078f), height * 0.43f);
                label = label.Substring(linePrefix.Length);
            }
            if (position.y > 2.5f)
            {
                float bracketHeight = 4.44f - position.y - height * 0.5f;
                foreach (int side in new[] { -1, 1 })
                    Block(board, "Ceiling hanger", side * width * 0.38f, (height + bracketHeight) * 0.5f,
                        0f, 0.041f, bracketHeight, 0.041f, _steel);
            }
            Block(board, "Sign rule", 0, -height * 0.38f, -0.064f,
                width - 0.13f, 0.021f, 0.016f, _cyanLamp);
            Caption(board, "Platform legend", label, new Vector3(numbered ? width * 0.07f : 0f, 0.025f, -0.076f),
                height * 0.48f);
        }

        static void Caption(Transform parent, string name, string value, Vector3 position, float height)
        {
            var sign = new GameObject(name, typeof(RectTransform), typeof(Canvas));
            var canvas = sign.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            var container = (RectTransform)sign.transform;
            container.SetParent(parent, false);
            container.localPosition = position;
            container.localScale = Vector3.one * (height / 135f);
            container.sizeDelta = new Vector2(1500f, 108f);

            var text = new GameObject("Lettering", typeof(RectTransform), typeof(CanvasRenderer))
                .AddComponent<UnityEngine.UI.Text>();
            text.rectTransform.SetParent(container, false);
            text.rectTransform.sizeDelta = container.sizeDelta;
            text.text = value;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 88;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = new Color32(239, 250, 247, 255);
            text.raycastTarget = false;
        }

        static Transform Group(Transform parent, string name)
        {
            var item = new GameObject(name).transform;
            item.SetParent(parent, false);
            return item;
        }

        static void Barrier(Transform parent, string name, float x, float y, float z,
            float width, float height, float length)
        {
            var barrier = Group(parent, name);
            barrier.localPosition = new Vector3(x, y, z);
            barrier.gameObject.AddComponent<BoxCollider>().size = new Vector3(width, height, length);
        }

        static void Block(Transform parent, string name, float x, float y, float z,
            float width, float height, float length, Material material, bool collision = false) =>
            Shape(parent, name, PrimitiveType.Cube, x, y, z, width, height, length, material, collision);

        static void Shape(Transform parent, string name, PrimitiveType type, float x, float y, float z,
            float width, float height, float length, Material material, bool collision = false)
        {
            var item = GameObject.CreatePrimitive(type);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = new Vector3(x, y, z);
            item.transform.localScale = new Vector3(width, height, length);
            item.GetComponent<Renderer>().sharedMaterial = material;
            item.isStatic = type == PrimitiveType.Cube && parent.GetComponentInParent<CharacterController>() == null;
            if (!collision) UnityEngine.Object.DestroyImmediate(item.GetComponent<Collider>());
        }
    }
}
