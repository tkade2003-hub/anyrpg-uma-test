using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UMA;

// Stage 3: rebuild the UMA global library on the TRIMMED content set.
// Same scoped fresh index approach as Stage2Library2 (the shipped indexer
// OOMs on load in this cell and the stage 2 index points at trimmed assets).
// Scope folders are unchanged; Assets/UMA/UMA3 now holds only the remnant
// files that kept content references (see STAGE3-REPORT.md GUID cross check).
public static class Stage3Library {

    private static StringBuilder log = new StringBuilder();

    private static string ResultsPath {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "stage3-library-results.txt")); }
    }

    private static void Log(string message) {
        log.AppendLine(message);
        Debug.Log("[Stage3Lib] " + message);
        File.WriteAllText(ResultsPath, log.ToString());
    }

    private static Type ResolveType(string name) {
        foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies()) {
            Type[] types;
            try { types = asm.GetTypes(); } catch { continue; }
            foreach (Type t in types) {
                if (t.Name == name && (t.Namespace == "UMA" || t.Namespace == "UMA.CharacterSystem" || t.Namespace == "UnityEngine" || t.Namespace == "UnityEditor.Animations")) {
                    return t;
                }
            }
        }
        return null;
    }

    public static void Run() {
        try {
            Log("=== Stage3 library rebuild started ===");
            string indexerPath = "Assets/UMA/InternalDataStore/InGame/Resources/AssetIndexer.asset";

            if (AssetDatabase.LoadAssetAtPath<UMAAssetIndexer>(indexerPath) != null || File.Exists(Path.Combine(Application.dataPath, "UMA/InternalDataStore/InGame/Resources/AssetIndexer.asset"))) {
                AssetDatabase.DeleteAsset(indexerPath);
                Log("Deleted stage 2 indexer asset (shipped upstream backup kept in uma-indexer-backup).");
            }
            var fresh = ScriptableObject.CreateInstance<UMAAssetIndexer>();
            AssetDatabase.CreateAsset(fresh, indexerPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null) { Log("Indexer NULL after fresh create."); return; }
            Log("Fresh indexer path: " + AssetDatabase.GetAssetPath(indexer));
            if (indexer.TypeFolderSearch != null) {
                Log("Filters present: " + indexer.TypeFolderSearch.Count + " (fresh index, none expected)");
                indexer.TypeFolderSearch.Clear();
                EditorUtility.SetDirty(indexer);
            }
            try { indexer.BuildStringTypes(); } catch (Exception ex) { Log("BuildStringTypes note: " + ex.Message); }

            string[] folders = {
                "Assets/UMA/UMA2",
                "Assets/UMA/UMA3",
                "Assets/UMA/Core/Defaults",
                "Assets/AnyRPG/Addons/anyrpg-uma"
            };
            string[] typeNames = {
                "RaceData", "SlotDataAsset", "OverlayDataAsset", "UMAWardrobeRecipe",
                "UMATextRecipe", "UMAWardrobeCollection", "MeshHideAsset",
                "DynamicUMADnaAsset", "UMAMaterial", "UMAColorScheme",
                "RuntimeAnimatorController", "AnimatorOverrideController"
            };

            foreach (string typeName in typeNames) {
                Type type = ResolveType(typeName);
                if (type == null) { Log("Type not found: " + typeName); continue; }
                int added = 0, seen = 0;
                foreach (string folder in folders) {
                    if (!AssetDatabase.IsValidFolder(folder)) { Log("Folder missing, skipped: " + folder); continue; }
                    string[] guids = AssetDatabase.FindAssets("t:" + typeName, new[] { folder });
                    foreach (string guid in guids) {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        if (path.ToLower().Contains(".shader")) continue;
                        if (path.ToLower().Contains("backup")) continue;
                        UnityEngine.Object obj = AssetDatabase.LoadAssetAtPath(path, type);
                        if (obj == null) continue;
                        if (obj is IUMAIndexOptions opts && opts.NoAutoAdd) continue;
                        seen++;
                        if (indexer.AddAssetItem(new AssetItem(type, obj), true)) added++;
                        if (seen % 100 == 0) {
                            indexer.ForceSave();
                            Resources.UnloadUnusedAssets();
                        }
                    }
                }
                indexer.ForceSave();
                Resources.UnloadUnusedAssets();
                GC.Collect();
                int inIndex = -1;
                try { inIndex = indexer.GetAssetDictionary(type).Count; } catch { }
                Log("Type " + typeName + ": seen=" + seen + " added=" + added + " inIndex=" + inIndex);
            }

            try { indexer.RebuildRaceRecipes(); Log("RebuildRaceRecipes done."); } catch (Exception ex) { Log("RebuildRaceRecipes error: " + ex.Message); }
            indexer.ForceSave();
            Log("Serialized items total: " + indexer.SerializedItems.Count);
            int addonItems = 0;
            var raceNames = new List<string>();
            foreach (AssetItem item in indexer.SerializedItems) {
                if (item == null) continue;
                if (item._Path != null && item._Path.Contains("anyrpg-uma")) addonItems++;
                if (item._BaseTypeName == "RaceData") raceNames.Add(item._Name + " @ " + item._Path);
            }
            Log("Index items from anyrpg-uma addon: " + addonItems);
            foreach (string r in raceNames) Log("Race in index: " + r);
            Log("=== Stage3 library rebuild finished ===");
        } catch (Exception ex) {
            Log("FATAL: " + ex.ToString());
        }
    }
}
