using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SmokeEditor
{
    private const string ScenePath = "Assets/Smoke.unity";

    [InitializeOnLoadMethod]
    private static void WatchPlayMode()
    {
        EditorApplication.playModeStateChanged += state =>
        {
            if (state != PlayModeStateChange.EnteredEditMode) return;
            int code = SessionState.GetInt("CsAsync.Smoke.Exit", -1);
            if (code < 0) return;
            SessionState.EraseInt("CsAsync.Smoke.Exit");
            EditorApplication.delayCall += () => EditorApplication.Exit(code);
        };
    }

    public static void Play()
    {
        var target = NamedBuildTarget.Standalone;
        PlayerSettings.SetApiCompatibilityLevel(target, ApiCompatibilityLevel.NET_Standard);
        PlayerSettings.SetScriptingBackend(target, ScriptingImplementation.Mono2x);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new InvalidOperationException("Failed to save smoke scene");
        AssetDatabase.SaveAssets();
        // Let the initial asset import and editor startup callbacks finish before play mode.
        EditorApplication.delayCall += () => EditorApplication.delayCall += EditorApplication.EnterPlaymode;
    }

    public static void Build()
    {
        var target = NamedBuildTarget.Standalone;
        if (PlayerSettings.GetApiCompatibilityLevel(target) != ApiCompatibilityLevel.NET_Standard ||
            PlayerSettings.GetScriptingBackend(target) != ScriptingImplementation.Mono2x)
            throw new InvalidOperationException("Expected .NET Standard 2.1 and Mono");
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            target = BuildTarget.StandaloneWindows64,
            locationPathName = Path.GetFullPath("Build/Smoke.exe")
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Build failed: " + report.summary.result);
        Debug.Log("CSASYNC BUILD PASS Windows64 Mono");
    }
}
