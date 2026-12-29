using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UMA;

// Stage 2 final verification: index metadata only (no asset loads beyond
// the indexer itself), plus FindAssets GUID counts for completeness.
public static class Stage2Verify {

    private static string ResultsPath {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "stage2-verify-results.txt")); }
    }

    private static void Log(string message) {
        Debug.Log("[Stage2Verify] " + message);
        File.AppendAllText(ResultsPath, message + "\n");
    }

    public static void Run() {
        File.WriteAllText(ResultsPath, "");
        UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
        if (indexer == null) { Log("Indexer NULL"); return; }
        Log("Indexer path: " + AssetDatabase.GetAssetPath(indexer));
        Log("Filters in TypeFolderSearch: " + (indexer.TypeFolderSearch == null ? -1 : indexer.TypeFolderSearch.Count));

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

        var indexByType = new Dictionary<string, int>();
        int addonItems = 0;
        var races = new List<string>();
        foreach (AssetItem item in indexer.SerializedItems) {
            if (item == null) continue;
            string t = item._BaseTypeName ?? "?";
            indexByType[t] = indexByType.ContainsKey(t) ? indexByType[t] + 1 : 1;
            if (item._Path != null && item._Path.Contains("anyrpg-uma")) addonItems++;
            if (t == "RaceData") races.Add(item._Name + " @ " + item._Path);
        }
        foreach (string typeName in typeNames) {
            int guidCount = 0;
            foreach (string folder in folders) {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                guidCount += AssetDatabase.FindAssets("t:" + typeName, new[] { folder }).Length;
            }
            int inIndex = indexByType.ContainsKey(typeName) ? indexByType[typeName] : 0;
            Log("Type " + typeName + ": assetsInScopedFolders=" + guidCount + " inIndex=" + inIndex);
        }
        Log("Total serialized items: " + indexer.SerializedItems.Count);
        Log("Items from anyrpg-uma addon: " + addonItems);
        foreach (string r in races) Log("Race: " + r);
        Log("Verify finished.");
    }
}
