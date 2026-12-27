using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Stage 3, step B: WebGL player build ONLY, in its own editor session,
// reusing the Addressables content built by Stage3BuildA.
public static class Stage3BuildB
{
    private const string OutputPath = "/home/hatch/workspace/gameforge/anyrpg-test/build-webgl-uma";
    private const string FeatureProfilePath = "Assets/AnyRPG/Core/Build Profiles/Features Demo Game.asset";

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

    public static void BuildPlayerOnly()
    {
        Directory.CreateDirectory(OutputPath);

        Debug.Log("STAGE3B stripEngineCode before: " + PlayerSettings.stripEngineCode);
        PlayerSettings.stripEngineCode = false;
        Debug.Log("STAGE3B stripEngineCode after: " + PlayerSettings.stripEngineCode);

        PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        Debug.Log("STAGE3B Il2CppCodeGeneration WebGL: " + PlayerSettings.GetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL));

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings != null)
        {
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            EditorUtility.SetDirty(settings);
            AssetDatabase.SaveAssets();
            Debug.Log("STAGE3B BuildAddressablesWithPlayerBuild = " + settings.BuildAddressablesWithPlayerBuild);
        }
        else
        {
            Debug.Log("STAGE3B Addressables settings: none found");
        }

        var scenes = ReadProfileScenes(FeatureProfilePath);
        if (scenes.Count == 0)
            throw new Exception("No scenes parsed from the Features Demo build profile at " + FeatureProfilePath);

        Debug.Log("STAGE3B Building WebGL with profile scenes: " + string.Join(", ", scenes));
        var options = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = OutputPath,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);

        var summary = report.summary;
        Debug.Log("STAGE3B BuildReport result=" + summary.result +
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
