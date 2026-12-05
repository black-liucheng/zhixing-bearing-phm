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
        CreateLight("Main Light", new Vector3(49, -35, 0), 1.25f, new Color(1, 0.94f, 0.86f));
        CreateLight("Fill Light", new Vector3(22, 135, 0), 0.80f, new Color(0.65f, 0.81f, 1));
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.48f, 0.54f, 0.61f);
        dashboard.track = CreateTrack();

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
        camera.backgroundColor = new Color32(31, 47, 62, 255);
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
    }

    static GameObject CreateTrack()
    {
        var track = new GameObject("Track");
        var rail = CreateMaterial("Rail steel", new Color32(100, 123, 140, 255));
        var sleeper = CreateMaterial("Sleeper", new Color32(46, 62, 74, 255));
        var baseMaterial = CreateMaterial("Track bed", new Color32(28, 42, 55, 255));
        AddBlock(track.transform, "Track bed", new Vector3(0, 0, 0), new Vector3(3.05f, 0.045f, 4.9f), baseMaterial);
        for (int i = -4; i <= 4; i++)
            AddBlock(track.transform, "Sleeper", new Vector3(0, 0.035f, i * 0.51f),
                new Vector3(2.4f, 0.045f, 0.16f), sleeper);
        foreach (float x in new[] { -0.718f, 0.718f })
            AddBlock(track.transform, "Rail", new Vector3(x, 0.068f, 0),
                new Vector3(0.085f, 0.04f, 4.7f), rail);
        return track;
    }

    static Material CreateMaterial(string name, Color color)
    {
        string path = "Assets/_Project/Materials/" + name.Replace(' ', '_') + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Standard")) { color = color };
        material.SetFloat("_Glossiness", 0.28f);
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
