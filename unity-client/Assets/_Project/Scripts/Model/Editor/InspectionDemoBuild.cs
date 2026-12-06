using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using Zhixing.Data;
using Zhixing.Flow;
using Zhixing.Model;

public static class InspectionDemoBuild
{
    const string ScenePath = "Assets/_Project/Scenes/InspectionDemo.unity";
    const string ModelPath = "Assets/_Project/Models/InspectionBogie.fbx";

    [MenuItem("智行/巡检演示/生成演示场景")]
    public static void GenerateScene()
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (asset == null) throw new FileNotFoundException("缺少 Blender 导出的转向架模型", ModelPath);
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("Inspection");
        var bogie = root.AddComponent<BogieController>();
        bogie.loader = root.AddComponent<CaseLoader>();
        var dashboard = root.AddComponent<InspectionDashboard>();
        dashboard.bogieModel = ((GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform)).transform;

        foreach (string position in InspectionSession.Positions)
        {
            var box = dashboard.bogieModel.GetComponentsInChildren<Transform>()
                .Single(item => item.name == "AxleBox_" + position);
            foreach (var piece in box.GetComponentsInChildren<Transform>().Where(item => item != box))
            {
                string suffix = "_" + position;
                if (piece.name.EndsWith(suffix, StringComparison.Ordinal))
                    piece.name = piece.name.Substring(0, piece.name.Length - suffix.Length);
            }
            var part = box.gameObject.AddComponent<AxleBoxPart>();
            part.position = position;
            part.bodyRenderer = box.Find("Housing").GetComponent<Renderer>();
            box.Find("Bearing/FaultOuter").gameObject.SetActive(false);
            box.Find("Bearing/FaultInner").gameObject.SetActive(false);
            Debug.Log($"[巡检演示] {position}: {part.bodyRenderer.bounds.center} / {part.bodyRenderer.bounds.size}");
        }

        dashboard.modelCamera = CreateCamera();
        CreateLight("Main Light", new Vector3(49, -35, 0), 1.32f, new Color(1, 0.91f, 0.80f));
        CreateLight("Fill Light", new Vector3(18, 138, 0), 0.82f, new Color(0.54f, 0.72f, 1));
        CreateLight("Rim Light", new Vector3(30, 220, 0), 0.68f, new Color(0.65f, 0.96f, 1));
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.34f, 0.42f, 0.51f);
        dashboard.track = CreateTrack();
        ApplyBogieMaterials(dashboard.bogieModel);

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException("无法保存巡检演示场景");
        var scenes = EditorBuildSettings.scenes.Where(item => item.path != ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(scenes).ToArray();
    }

    static Camera CreateCamera()
    {
        var camera = new GameObject("Model Camera").AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(new Vector3(2.6f, 2.8f, -3.7f), Quaternion.Euler(26, -35, 0));
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color32(26, 42, 57, 255);
        camera.fieldOfView = 37;
        camera.nearClipPlane = 0.03f;
        camera.farClipPlane = 40;
        return camera;
    }

    static void CreateLight(string name, Vector3 angles, float intensity, Color color)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(angles);
        light.intensity = intensity;
        light.color = color;
        if (name == "Main Light")
        {
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.65f;
        }
    }

    static void ApplyBogieMaterials(Transform model)
    {
        var frame = CreateMaterial("Bogie enamel", new Color32(73, 117, 143, 255), 0.32f);
        var steel = CreateMaterial("Bogie steel", new Color32(147, 168, 191, 255), 0.48f);
        var rubber = CreateMaterial("Bogie dark steel", new Color32(52, 70, 85, 255), 0.22f);
        foreach (var mesh in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            var materials = mesh.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                switch (materials[i]?.name)
                {
                    case "M_Frame": materials[i] = frame; break;
                    case "M_Metal":
                    case "M_Steel":
                    case "M_Roller": materials[i] = steel; break;
                    case "M_Seal":
                    case "M_Dark": materials[i] = rubber; break;
                }
            }
            mesh.sharedMaterials = materials;
        }
    }

    static GameObject CreateTrack()
    {
        var track = new GameObject("Track");
        var rail = CreateMaterial("Rail steel", new Color32(100, 123, 140, 255));
        var sleeper = CreateMaterial("Sleeper", new Color32(46, 62, 74, 255));
        var baseMaterial = CreateMaterial("Track bed", new Color32(28, 42, 55, 255));
        var platform = CreateMaterial("Depot deck", new Color32(55, 75, 92, 255));
        var safetyStripe = CreateMaterial("Depot safety stripe", new Color32(199, 151, 64, 255));
        AddBlock(track.transform, "Depot floor", new Vector3(0, -0.11f, 0),
            new Vector3(4.06f, 0.15f, 5.05f), platform);
        AddBlock(track.transform, "Track bed", new Vector3(0, 0, 0), new Vector3(3.05f, 0.045f, 4.9f), baseMaterial);
        for (int i = -4; i <= 4; i++)
            AddBlock(track.transform, "Sleeper", new Vector3(0, 0.035f, i * 0.51f),
                new Vector3(2.4f, 0.045f, 0.16f), sleeper);
        foreach (float x in new[] { -0.718f, 0.718f })
            AddBlock(track.transform, "Rail", new Vector3(x, 0.068f, 0),
                new Vector3(0.085f, 0.04f, 4.7f), rail);
        foreach (float x in new[] { -1.72f, 1.72f })
            AddBlock(track.transform, "Safety stripe", new Vector3(x, -0.031f, 0),
                new Vector3(0.05f, 0.006f, 4.72f), safetyStripe);
        return track;
    }

    static Material CreateMaterial(string name, Color color, float smoothness = 0.28f)
    {
        string path = "Assets/_Project/Materials/" + name.Replace(' ', '_') + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Standard")) { color = color };
        material.SetFloat("_Glossiness", smoothness);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static void AddBlock(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent);
        block.transform.localPosition = position;
        block.transform.localScale = size;
        block.GetComponent<Renderer>().sharedMaterial = material;
        UnityEngine.Object.DestroyImmediate(block.GetComponent<Collider>());
    }

    [MenuItem("智行/巡检演示/打包 Windows 64 位")]
    public static void BuildWindows()
    {
        if (!File.Exists(ScenePath)) throw new FileNotFoundException("请先生成巡检演示场景", ScenePath);
        string path = Environment.GetEnvironmentVariable("ZHIXING_BUILD_PATH");
        if (string.IsNullOrWhiteSpace(path)) path = "../Build/BearingPHM/BearingPHM.exe";
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var report = BuildPipeline.BuildPlayer(new[] { ScenePath }, path, BuildTarget.StandaloneWindows64,
            BuildOptions.None);
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("巡检演示打包失败：" + report.summary.result);
        Debug.Log("[巡检演示] Windows 打包成功：" + path);
    }
}
