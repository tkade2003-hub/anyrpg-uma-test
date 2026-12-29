using System;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

// Stage 3, step A: Addressables content build ONLY, in its own editor
// session, so the memory peak of the content build never shares a process
// with the player build (the combined session OOM died twice in stage 2).
public static class Stage3BuildA
{
    public static void BuildAddressablesOnly()
    {
        Debug.Log("STAGE3A stripEngineCode before: " + PlayerSettings.stripEngineCode);
        PlayerSettings.stripEngineCode = false;
        Debug.Log("STAGE3A stripEngineCode after: " + PlayerSettings.stripEngineCode);

        PlayerSettings.SetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL, UnityEditor.Build.Il2CppCodeGeneration.OptimizeSize);
        Debug.Log("STAGE3A Il2CppCodeGeneration WebGL: " + PlayerSettings.GetIl2CppCodeGeneration(UnityEditor.Build.NamedBuildTarget.WebGL));

        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
            throw new Exception("STAGE3A Addressables settings not found");

        // The player build in step B must reuse this content build, not rebuild.
        settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        Debug.Log("STAGE3A BuildAddressablesWithPlayerBuild set to DoNotBuildWithPlayer");

        AddressableAssetSettings.BuildPlayerContent(out var result);
        if (result == null)
            throw new Exception("STAGE3A Addressables build returned null result");
        Debug.Log("STAGE3A Addressables build error: '" + result.Error + "' duration=" + result.Duration + " outputPath=" + result.OutputPath);
        if (!string.IsNullOrEmpty(result.Error))
            throw new Exception("STAGE3A Addressables build failed: " + result.Error);
        Debug.Log("STAGE3A Addressables content build SUCCEEDED");
    }
}
