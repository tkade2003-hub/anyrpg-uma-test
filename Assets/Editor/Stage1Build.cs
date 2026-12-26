using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Profile;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class Stage1Build
{
    private const string OutputPath = "build/WebGL";
    private const string FeatureProfilePath = "Assets/AnyRPG/Core/Build Profiles/Features Demo Game.asset";

    public static void PrintProjectInfo()
    {
        Debug.Log("STAGE1 Unity version: " + Application.unityVersion);
        Debug.Log("STAGE1 Active build target: " + EditorUserBuildSettings.activeBuildTarget);
        Debug.Log("STAGE1 stripEngineCode: " + PlayerSettings.stripEngineCode);
        var scenes = EditorBuildSettings.scenes;
        Debug.Log("STAGE1 EditorBuildSettings scene count: " + scenes.Length);
        foreach (var scene in scenes)
        {
            Debug.Log("STAGE1 Scene enabled=" + scene.enabled + " path=" + scene.path + " guid=" + scene.guid);
        }

        var profileGuids = AssetDatabase.FindAssets("t:BuildProfile");
        Debug.Log("STAGE1 BuildProfile count: " + profileGuids.Length);
        foreach (var guid in profileGuids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var profile = AssetDatabase.LoadAssetAtPath<BuildProfile>(path);
            Debug.Log("STAGE1 BuildProfile path=" + path + " name=" + (profile == null ? "<null>" : profile.name));
        }

        var featureScenes = ReadProfileScenes(FeatureProfilePath);
        Debug.Log("STAGE1 FeatureProfile scene count: " + featureScenes.Count);
        foreach (var s in featureScenes)
        {
            Debug.Log("STAGE1 FeatureProfile scene: " + s);
        }
    }

    private static List<string> ReadProfileScenes(string profileAssetPath)
    {
        var scenes = new List<string>();
        var fullPath = Path.Combine(Directory.GetCurrentDirectory(), profileAssetPath);
        if (!File.Exists(fullPath))
            return scenes;
        var text = File.ReadAllText(fullPath);
        foreach (Match m in Regex.Matches(text, @"m_path:\s*(Assets/[^\r\n]+\.unity)"))
        {
            var p = m.Groups[1].Value.Trim();
            if (!scenes.Contains(p))
                scenes.Add(p);
        }
        return scenes;
    }

    public static void BuildWebGL()
    {
        Directory.CreateDirectory(OutputPath);

        // AGENTS rule for our test projects: Strip Engine Code stays OFF.
        Debug.Log("STAGE1 stripEngineCode before: " + PlayerSettings.stripEngineCode);
        PlayerSettings.stripEngineCode = false;
        Debug.Log("STAGE1 stripEngineCode after: " + PlayerSettings.stripEngineCode);

        // Memory guard for this small build cell: size optimized IL2CPP code generation
        // lowers peak memory in the codegen and link steps.
        PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        Debug.Log("STAGE1 Il2CppCodeGeneration WebGL: " + PlayerSettings.GetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL));

        // Build Addressables content explicitly so the player does not ship stale content.
        try
        {
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings != null)
            {
                AddressableAssetSettings.BuildPlayerContent(out var aaResult);
                Debug.Log("STAGE1 Addressables build error: " + (aaResult == null ? "<null result>" : aaResult.Error));
            }
            else
            {
                Debug.Log("STAGE1 Addressables settings: none found, skipping content build");
            }
        }
        catch (Exception ex)
        {
            Debug.Log("STAGE1 Addressables build threw: " + ex.GetType().Name + ": " + ex.Message);
        }

        var scenes = ReadProfileScenes(FeatureProfilePath);
        if (scenes.Count == 0)
            throw new Exception("No scenes parsed from the Features Demo build profile at " + FeatureProfilePath);

        Debug.Log("STAGE1 Building WebGL with profile scenes: " + string.Join(", ", scenes));
        var options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);

        var summary = report.summary;
        Debug.Log("STAGE1 BuildReport result=" + summary.result +
                  " target=" + summary.platform +
                  " totalSize=" + summary.totalSize +
                  " totalErrors=" + summary.totalErrors +
                  " totalWarnings=" + summary.totalWarnings +
                  " totalTime=" + summary.totalTime +
                  " outputPath=" + summary.outputPath);

        if (summary.result != BuildResult.Succeeded)
            throw new Exception("Build failed: result=" + summary.result + " errors=" + summary.totalErrors);
    }
}
