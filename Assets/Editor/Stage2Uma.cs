using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UMA;
using AnyRPG;

// Stage 2: UMA install verification, global library rebuild, and the
// AnyRPG UMA Support Wizard content creation for the Features Demo game,
// adapted to the demo's actual folder layout (Scenes/Game/... and the
// FeaturesDemoGameManager prefab name), mirroring UMASupportWizard.
public static class Stage2Uma {

    private static StringBuilder log = new StringBuilder();

    private static void Log(string message) {
        log.AppendLine(message);
        Debug.Log("[Stage2] " + message);
    }

    private static string ResultsPath {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "stage2-results.txt")); }
    }

    private static void Flush() {
        File.WriteAllText(ResultsPath, log.ToString());
    }

    public static void RunAll() {
        try {
            Log("=== Stage2 RunAll started ===");
            PhaseLibrary();
            PhaseWizard();
            PhaseVerify();
            Log("=== Stage2 RunAll finished ===");
        } catch (Exception ex) {
            Log("FATAL: " + ex.ToString());
        } finally {
            Flush();
        }
    }

    private static void PhaseLibrary() {
        Log("--- Phase A: UMA global library ---");
        try {
            AssetDatabase.Refresh();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null) {
                Log("Indexer: NULL (could not be created or loaded)");
                return;
            }
            Log("Indexer path: " + AssetDatabase.GetAssetPath(indexer));
            if (indexer.TypeFolderSearch != null) {
                foreach (var kv in indexer.TypeFolderSearch) {
                    Log("Filter before: " + kv.Key + " -> [" + string.Join(", ", kv.Value) + "]");
                }
                indexer.TypeFolderSearch.Clear();
                EditorUtility.SetDirty(indexer);
                Log("Filters cleared: all Global Library filters removed.");
            }
            indexer.RebuildLibrary();
            indexer.ForceSave();
            Log("RebuildLibrary + ForceSave done.");
            CountIndex(indexer);
        } catch (Exception ex) {
            Log("Phase A error: " + ex.ToString());
        } finally {
            Flush();
        }
    }

    private static void CountIndex(UMAAssetIndexer indexer) {
        var byType = new Dictionary<string, int>();
        int addonItems = 0;
        var raceNames = new List<string>();
        foreach (AssetItem item in indexer.SerializedItems) {
            if (item == null) continue;
            string t = item._BaseTypeName ?? "?";
            byType[t] = byType.ContainsKey(t) ? byType[t] + 1 : 1;
            if (item._Path != null && item._Path.Contains("anyrpg-uma")) addonItems++;
            if (t == "RaceData") raceNames.Add(item._Name + " @ " + item._Path);
        }
        foreach (var kv in byType) Log("Index count " + kv.Key + ": " + kv.Value);
        Log("Index items from anyrpg-uma addon: " + addonItems);
        foreach (string r in raceNames) Log("Race in index: " + r);
    }

    private static void PhaseWizard() {
        Log("--- Phase B: UMA support for Features Demo ---");
        try {
            // B1: GLIB shim. The wizard checks Assets/UMA/Getting Started/UMA_GLIB.prefab
            // (UMA 2 Asset Store layout). UMA 3 ships it at Assets/UMA/Core/Defaults/UMA_GLIB.prefab.
            string glibTarget = "Assets/UMA/Getting Started/UMA_GLIB.prefab";
            if (!File.Exists(Path.Combine(Application.dataPath, "UMA/Getting Started/UMA_GLIB.prefab"))) {
                AssetDatabase.CreateFolder("Assets/UMA", "Getting Started");
                bool copied = AssetDatabase.CopyAsset("Assets/UMA/Core/Defaults/UMA_GLIB.prefab", glibTarget);
                Log("GLIB shim copy from Core/Defaults: " + copied);
            } else {
                Log("GLIB shim already present.");
            }

            string gameParentFolder = "/AnyRPG/Core/Games/";
            string gameName = "FeaturesDemoGame";
            string loadScenePath = "Assets" + gameParentFolder + gameName + "/Scenes/Game/" + gameName + "/" + gameName + ".unity";
            string gameManagerPrefabPath = "Assets" + gameParentFolder + gameName + "/Prefab/GameManager/" + gameName + "Manager.prefab";
            string glibVariantPath = "Assets" + gameParentFolder + gameName + "/Prefab/GameManager/UMA_GLIB.prefab";

            // B2: open the game loading scene
            Scene loadScene = EditorSceneManager.OpenScene(loadScenePath);
            Log("Opened load scene: " + loadScenePath + " (isLoaded=" + loadScene.isLoaded + ")");

            // B3: GLIB prefab variant, mirroring UMASupportWizard.MakeUMAPrefabVariant
            if (File.Exists(Path.Combine(Application.dataPath, "AnyRPG/Core/Games/FeaturesDemoGame/Prefab/GameManager/UMA_GLIB.prefab"))) {
                Log("GLIB variant already exists, skipping creation.");
            } else {
                GameObject source = (GameObject)AssetDatabase.LoadMainAssetAtPath(glibTarget);
                if (source == null) { Log("GLIB source prefab load FAILED"); return; }
                GameObject instantiated = (GameObject)PrefabUtility.InstantiatePrefab(source);
                instantiated.name = gameName + instantiated.name;
                GameObject variant = PrefabUtility.SaveAsPrefabAsset(instantiated, glibVariantPath);
                UnityEngine.Object.DestroyImmediate(instantiated);
                GameObject sceneVariant = (GameObject)PrefabUtility.InstantiatePrefab(variant);
                sceneVariant.name = source.name;
                Log("GLIB variant created at " + glibVariantPath + " and instantiated in scene as '" + sceneVariant.name + "'");
                EditorSceneManager.SaveScene(loadScene);
                Log("Load scene saved.");
            }

            // B4: install the UMA player units template (same call the wizard makes)
            var templates = new List<ScriptableContentTemplate>();
            var template = (ScriptableContentTemplate)AssetDatabase.LoadMainAssetAtPath(
                "Assets/AnyRPG/Addons/anyrpg-uma/Content/TemplatePackages/UnitProfile/Player/UMAHumanPlayerUnitsTemplatePackage.asset");
            if (template == null) { Log("UMA player units template load FAILED"); return; }
            templates.Add(template);
            TemplateContentWizard.RunWizard(gameName, gameParentFolder, templates, true, true);
            Log("TemplateContentWizard.RunWizard completed.");

            // B5: game configuration: default player unit profile + available profiles list
            GameObject prefabRoot = PrefabUtility.LoadPrefabContents(gameManagerPrefabPath);
            try {
                SystemConfigurationManager scm = prefabRoot.GetComponent<SystemConfigurationManager>();
                if (scm == null) {
                    Log("SystemConfigurationManager not found on GameManager prefab.");
                } else {
                    scm.DefaultPlayerUnitProfileName = "UMA Human Male";
                    var so = new SerializedObject(scm);
                    SerializedProperty listProp = so.FindProperty("defaultUnitProfiles");
                    if (listProp != null) {
                        var existing = new List<string>();
                        for (int i = 0; i < listProp.arraySize; i++) existing.Add(listProp.GetArrayElementAtIndex(i).stringValue);
                        foreach (string profileName in new[] { "UMA Human Male", "UMA Human Female" }) {
                            if (!existing.Contains(profileName)) {
                                listProp.InsertArrayElementAtIndex(listProp.arraySize);
                                listProp.GetArrayElementAtIndex(listProp.arraySize - 1).stringValue = profileName;
                                Log("Added to defaultUnitProfiles: " + profileName);
                            } else {
                                Log("Already in defaultUnitProfiles: " + profileName);
                            }
                        }
                        so.ApplyModifiedProperties();
                    } else {
                        Log("defaultUnitProfiles property not found on SCM.");
                    }
                    EditorUtility.SetDirty(prefabRoot);
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, gameManagerPrefabPath);
                    Log("GameManager prefab configuration saved. DefaultPlayerUnitProfileName=" + scm.DefaultPlayerUnitProfileName);
                }
            } finally {
                PrefabUtility.UnloadPrefabContents(prefabRoot);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        } catch (Exception ex) {
            Log("Phase B error: " + ex.ToString());
        } finally {
            Flush();
        }
    }

    private static void PhaseVerify() {
        Log("--- Phase C: verification ---");
        try {
            string resourcesRoot = Path.Combine(Application.dataPath, "AnyRPG/Core/Games/FeaturesDemoGame/Resources/FeaturesDemoGame");
            foreach (string sub in new[] { "UnitProfile/Player", "CharacterRace" }) {
                string dir = Path.Combine(resourcesRoot, sub.Replace('/', Path.DirectorySeparatorChar));
                if (Directory.Exists(dir)) {
                    foreach (string f in Directory.GetFiles(dir, "*.asset")) {
                        string assetPath = "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Resources/FeaturesDemoGame/" + sub + "/" + Path.GetFileName(f);
                        UnityEngine.Object obj = AssetDatabase.LoadMainAssetAtPath(assetPath);
                        string extra = "";
                        if (obj != null) {
                            var so = new SerializedObject(obj);
                            SerializedProperty rn = so.FindProperty("resourceName");
                            if (rn != null) extra = " resourceName='" + rn.stringValue + "'";
                        }
                        Log("Created resource: " + assetPath + extra);
                    }
                } else {
                    Log("MISSING directory: " + sub);
                }
            }

            string glibVariantPath = "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Prefab/GameManager/UMA_GLIB.prefab";
            Log("GLIB variant exists: " + (AssetDatabase.LoadMainAssetAtPath(glibVariantPath) != null) + " at " + glibVariantPath);

            string loadScenePath = "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Scenes/Game/FeaturesDemoGame/FeaturesDemoGame.unity";
            Scene scene = EditorSceneManager.OpenScene(loadScenePath);
            bool foundGlib = false;
            foreach (GameObject root in scene.GetRootGameObjects()) {
                if (root.name.Contains("UMA_GLIB")) { foundGlib = true; Log("Scene root object: " + root.name); }
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true)) {
                    if (child.name.Contains("UMA_GLIB")) foundGlib = true;
                }
            }
            Log("UMA_GLIB present in loading scene: " + foundGlib);
        } catch (Exception ex) {
            Log("Phase C error: " + ex.ToString());
        } finally {
            Flush();
        }
    }
}
