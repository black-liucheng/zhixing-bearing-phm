// 编辑器一键工具（只编译进编辑器，不打进 exe）：
//   智行/轴箱模型/检查工程设置 —— 校验手册第 3 步三项设置 + cases.json 就位
//   智行/轴箱模型/生成或重建转向架模型 —— 在当前场景的 GameRoot 下生成/重建模型
//   智行/轴箱模型/新建 Main 场景并生成模型 —— 新建 Main.unity、摆相机、生成模型、加入 Build Settings
// 归属：吴宣。对应手册 2.2 节的建工程与工程设置步骤。
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Zhixing.Data;
using Zhixing.Flow;
using Zhixing.Model;

public static class BogieModelEditorMenu
{
    const string ScenePath = "Assets/_Project/Scenes/Main.unity";
    const string MenuRoot = "智行/轴箱模型/";

    // ---------- 工程设置检查（手册第 3 步） ----------
    [MenuItem(MenuRoot + "检查工程设置", false, 0)]
    public static void CheckProjectSettings()
    {
        int bad = 0;

        if (EditorSettings.serializationMode != SerializationMode.ForceText)
        {
            Debug.LogError("[工程检查] Asset Serialization ≠ Force Text：Edit → Project Settings → Editor 里改，否则 .unity/.prefab 进不了 git");
            bad++;
        }
        else Debug.Log("[工程检查] Asset Serialization = Force Text ✓");

        string vcs = GetVCSMode();
        if (vcs == "Disabled")
        {
            Debug.LogError("[工程检查] Version Control Mode = Disabled：请改为 Visible Meta Files");
            bad++;
        }
        else Debug.Log("[工程检查] Version Control Mode = " + vcs + " ✓");

        if (!Application.unityVersion.StartsWith("2022.3"))
        {
            Debug.LogWarning("[工程检查] 引擎 " + Application.unityVersion + " 不是 2022.3 系列，三个人版本必须完全一致");
            bad++;
        }
        else Debug.Log("[工程检查] 引擎版本 " + Application.unityVersion + " ✓");

        string cases = Path.Combine(Application.streamingAssetsPath, "cases.json");
        if (File.Exists(cases)) Debug.Log("[工程检查] cases.json 就位 ✓");
        else { Debug.LogError("[工程检查] 缺 " + cases); bad++; }

        EditorUtility.DisplayDialog("工程检查", bad == 0 ? "全部通过，可以生成模型" : bad + " 项不合规，看 Console", "好");
    }

    static string GetVCSMode()
    {
        try
        {
            var t = typeof(EditorSettings).Assembly.GetType("UnityEditor.VersionControlSettings");
            var p = t != null ? t.GetProperty("mode", BindingFlags.Public | BindingFlags.Static) : null;
            return p != null ? p.GetValue(null).ToString() : "未知";
        }
        catch { return "未知"; }
    }

    // ---------- 生成 / 重建模型 ----------
    [MenuItem(MenuRoot + "生成或重建转向架模型", false, 10)]
    public static void BuildIntoCurrentScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[轴箱模型] Play 中不重建，请先退出 Play");
            return;
        }
        EnsureTmpResources();
        var root = EnsureGameRoot();
        BuildModel(root);
    }

    // ---------- 刷新轴箱状态 ----------
    [MenuItem(MenuRoot + "刷新轴箱状态（重读 cases.json）", false, 12)]
    public static void RefreshAxleBoxStates()
    {
        var root = GameObject.Find("GameRoot");
        if (root == null)
        {
            Debug.LogWarning("[轴箱模型] 场景里没有 GameRoot，先执行「生成或重建转向架模型」");
            return;
        }
        var bogie = root.GetComponent<BogieController>();
        if (bogie == null)
        {
            Debug.LogWarning("[轴箱模型] GameRoot 上缺 BogieController");
            return;
        }
        bogie.ApplyCases();
        bogie.SelectDefault();
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[轴箱模型] 已按 cases.json 刷新四个轴箱的颜色与故障高亮");
    }

    // ---------- 新建 Main 场景 ----------
    [MenuItem(MenuRoot + "新建 Main 场景并生成模型", false, 20)]
    public static void CreateMainScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[轴箱模型] Play 中不能建场景，请先退出 Play");
            return;
        }
        EnsureTmpResources();
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var cam = Object.FindObjectOfType<Camera>();
        if (cam != null)
        {
            cam.transform.position = new Vector3(3.8f, 2.6f, 3.6f);
            cam.transform.LookAt(new Vector3(0f, 0.6f, 0f));
            cam.fieldOfView = 40f;
        }

        Directory.CreateDirectory(Path.Combine(Application.dataPath, "_Project", "Scenes"));
        var root = EnsureGameRoot();
        BuildModel(root);
        EditorSceneManager.SaveScene(scene, ScenePath);

        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        Debug.Log("[轴箱模型] Main 场景已创建并加入 Build Settings：" + ScenePath);
    }

    // ---------- 内部实现 ----------
    static GameObject EnsureGameRoot()
    {
        GameObject root = GameObject.Find("GameRoot");
        if (root == null) root = new GameObject("GameRoot");
        if (root.GetComponent<CaseLoader>() == null) root.AddComponent<CaseLoader>();
        var bogie = root.GetComponent<BogieController>();
        if (bogie == null) bogie = root.AddComponent<BogieController>();
        bogie.loader = root.GetComponent<CaseLoader>();
        return root;
    }

    static void BuildModel(GameObject root)
    {
        var existing = root.transform.Find("BogieRoot");
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        BogieBuilder.Build(root.transform, FindProjectFont());

        var bogie = root.GetComponent<BogieController>();
        if (bogie != null)
        {
            bogie.loader = root.GetComponent<CaseLoader>();
            bogie.ApplyCases();
            bogie.SelectDefault();
        }

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        Debug.Log("[轴箱模型] 生成完成：GameRoot/BogieRoot（2 轴 4 轮 4 轴箱）。保存场景后进 Play，点击轴箱即可验证。");
    }

    /// <summary>找 Assets/_Project/Fonts/ 里第一个 TMP 字体（思源黑体 SDF），找到才会生成中文轴号。</summary>
    static TMP_FontAsset FindProjectFont()
    {
        var guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets/_Project/Fonts" });
        foreach (var g in guids)
        {
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(AssetDatabase.GUIDToAssetPath(g));
            if (asset != null) return asset;
        }
        return null;
    }

    static bool _tmpChecked;
    /// <summary>自动导入 TMP Essential Resources（非交互，批处理可用）。失败只提示不阻断。</summary>
    static void EnsureTmpResources()
    {
        if (_tmpChecked) return;
        _tmpChecked = true;
        try
        {
            if (AssetDatabase.FindAssets("t:TMP_Settings").Length > 0)
            {
                Debug.Log("[轴箱模型] TMP 资源已存在，跳过导入");
                return;
            }
            // 注意：TMP 自带的 ImportProjectResourcesMenu 走的是交互式 ImportPackage(true)，
            // 批处理模式下对话框会被吞掉导致静默失败，所以这里直接非交互导入。
            AssetDatabase.ImportPackage(
                "Packages/com.unity.textmeshpro/Package Resources/TMP Essential Resources.unitypackage",
                false);
            Debug.Log("[轴箱模型] 已自动导入 TMP Essential Resources（非交互）");
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[轴箱模型] 自动导入 TMP 资源失败：" + e.Message
                + "，如编号不显示请手动：Window → TextMeshPro → Import TMP Essential Resources");
        }
    }
}
