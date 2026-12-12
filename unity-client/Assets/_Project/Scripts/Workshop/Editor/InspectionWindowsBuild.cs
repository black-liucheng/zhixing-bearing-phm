using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class InspectionWindowsBuild
{
    public static void Rehearse()
    {
        UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/_Project/Scenes/InspectionWorkshop.unity");
        var game = EditorWindow.GetWindow(typeof(Editor).Assembly.GetType("UnityEditor.GameView"));
        game.Focus();
        game.maximized = true;
        EditorApplication.EnterPlaymode();
    }

    [MenuItem("检修工位/构建 Windows 64 位")]
    public static void Run()
    {
        const string scene = "Assets/_Project/Scenes/InspectionWorkshop.unity";
        var scenes = EditorBuildSettings.scenes.Where(item => item.enabled).Select(item => item.path).ToArray();
        if (scenes.Length != 1 || scenes[0] != scene || !File.Exists(scene))
            throw new InvalidOperationException("Expected only the current inspection workshop in Build Settings");
        if (!File.Exists("Assets/StreamingAssets/cases.json") ||
            !File.Exists("Assets/_Project/Models/InspectionBogie.fbx") ||
            Resources.Load<Shader>("ReviewBearingSurface") == null || Resources.Load<Shader>("BearingSectionSurface") == null)
            throw new InvalidOperationException("Check the replay, model and inspection shaders");
        const string path = "Builds/InspectionWin64/BearingPHM.exe";
        Debug.Log("[WinBuild] engine=" + Application.unityVersion + " scene=" + scene + " target=StandaloneWindows64");
        var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
            scenes = scenes, locationPathName = path, target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        });
        var info = result.summary;
        Debug.Log($"[WinBuild] result={info.result} errors={info.totalErrors} warnings={info.totalWarnings} " +
            $"bytes={info.totalSize} duration_s={info.totalTime.TotalSeconds:F1}");
        foreach (var step in result.steps)
            foreach (var message in step.messages)
                if (message.type == LogType.Error || message.type == LogType.Warning)
                    Debug.Log("[WinBuild] " + message.type + " " + message.content);
        if (info.result != BuildResult.Succeeded || !File.Exists(path) ||
            !File.Exists("Builds/InspectionWin64/BearingPHM_Data/StreamingAssets/cases.json"))
            throw new Exception("Standalone build or replay verification failed");
        Debug.Log("[WinBuild] PASS player and StreamingAssets");
    }
}
