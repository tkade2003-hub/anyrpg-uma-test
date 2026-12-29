using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UMA;

// Stage 2 Phase A retry: UMA global library filters + rebuild.
public static class Stage2Library {

    private static StringBuilder log = new StringBuilder();

    private static void Log(string message) {
        log.AppendLine(message);
        Debug.Log("[Stage2Lib] " + message);
    }

    private static string ResultsPath {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "stage2-library-results.txt")); }
    }

    public static void Run() {
        try {
            Log("=== Stage2 library run started ===");
            AssetDatabase.Refresh();
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null) {
                Log("Instance null, creating fresh indexer at install path.");
                var fresh = ScriptableObject.CreateInstance<UMAAssetIndexer>();
                AssetDatabase.CreateAsset(fresh, "Assets/UMA/InternalDataStore/InGame/Resources/AssetIndexer.asset");
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                indexer = UMAAssetIndexer.Instance;
            }
            if (indexer == null) {
                Log("Indexer still NULL after create attempt.");
                return;
            }
            Log("Indexer path: " + AssetDatabase.GetAssetPath(indexer));
            Log("Serialized items before rebuild: " + indexer.SerializedItems.Count);
            if (indexer.TypeFolderSearch != null) {
                foreach (var kv in indexer.TypeFolderSearch) {
                    Log("Filter before: " + kv.Key + " -> [" + string.Join(", ", kv.Value) + "]");
                }
                indexer.TypeFolderSearch.Clear();
                EditorUtility.SetDirty(indexer);
                Log("Filters cleared.");
            }
            indexer.RebuildLibrary();
            indexer.ForceSave();
            Log("RebuildLibrary + ForceSave done.");
            Log("Serialized items after rebuild: " + indexer.SerializedItems.Count);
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
            Log("=== Stage2 library run finished ===");
        } catch (Exception ex) {
            Log("FATAL: " + ex.ToString());
        } finally {
            File.WriteAllText(ResultsPath, log.ToString());
        }
    }
}
