#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace CosmoReels.Stage4 {

    /// <summary>
    /// Stage 4 build steps, split the way Stage 3 proved on this project:
    /// BuildAddressables in one editor run, BuildPlayer in a second run.
    /// The player build reads its scene list from stage4-manifest.txt in the
    /// project root (written by Stage4Builder.Compose) and writes to the
    /// directory passed with -stage4Out.
    /// </summary>
    public static class Stage4Build {

        public static void BuildAddressables() {
            Debug.Log("[Stage4] addressables build start");
            AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings == null) {
                Debug.LogError("[Stage4] addressables settings missing");
                EditorApplication.Exit(1);
                return;
            }
            AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
            if (!string.IsNullOrEmpty(result.Error)) {
                Debug.LogError("[Stage4] addressables build error: " + result.Error);
                EditorApplication.Exit(1);
                return;
            }
            Debug.Log("[Stage4] addressables build OK: " + result.OutputPath);
        }

        public static void BuildPlayer() {
            string outDir = GetArg("-stage4Out");
            if (string.IsNullOrEmpty(outDir)) {
                Debug.LogError("[Stage4] missing -stage4Out argument");
                EditorApplication.Exit(2);
                return;
            }
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string manifestPath = Path.Combine(projectRoot, "stage4-manifest.txt");
            if (!File.Exists(manifestPath)) {
                Debug.LogError("[Stage4] manifest not found: " + manifestPath + " (run Stage4Builder.Compose first)");
                EditorApplication.Exit(2);
                return;
            }
            string[] scenes = File.ReadAllLines(manifestPath);
            Debug.Log("[Stage4] building player with " + scenes.Length + " scenes to " + outDir);

            // Driftworld rule: strip engine code stays OFF.
            PlayerSettings.stripEngineCode = false;
            PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.WebGL, ScriptingImplementation.IL2CPP);
            PlayerSettings.WebGL.template = "APPLICATION:Default";

            BuildPlayerOptions options = new BuildPlayerOptions();
            options.scenes = scenes;
            options.locationPathName = outDir;
            options.target = BuildTarget.WebGL;
            options.options = BuildOptions.None;

            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
            UnityEditor.Build.Reporting.BuildSummary summary = report.summary;
            Debug.Log("[Stage4] build result: " + summary.result + " size=" + summary.totalSize + " errors=" + summary.totalErrors + " time=" + summary.totalTime);
            if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) {
                EditorApplication.Exit(1);
            }
        }

        private static string GetArg(string name) {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) {
                if (args[i] == name) {
                    return args[i + 1];
                }
            }
            return null;
        }
    }
}
#endif
