using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UMA;

// Stage 2 Phase A continuation: add the types listed in stage2-types.txt
// (one type name per line) to the existing fresh UMA global library,
// in small batches with saves and unloads, so each editor session's
// memory peak stays bounded on this 6 GB cell.
public static class Stage2Library3 {

    private static StringBuilder log = new StringBuilder();

    private static string TestRoot {
        get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); }
    }

    private static void Log(string message) {
        log.AppendLine(message);
        Debug.Log("[Stage2Lib3] " + message);
        File.AppendAllText(Path.Combine(TestRoot, "stage2-library-results.txt"), message + "\n");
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
            string typesFile = Path.Combine(TestRoot, "stage2-types.txt");
            string[] typeNames = File.ReadAllLines(typesFile);
            Log("=== Stage2Lib3 run: " + string.Join(",", typeNames) + " ===");
            UMAAssetIndexer indexer = UMAAssetIndexer.Instance;
            if (indexer == null) { Log("Indexer NULL."); return; }

            string[] folders = {
                "Assets/UMA/UMA2",
                "Assets/UMA/UMA3",
                "Assets/UMA/Core/Defaults",
                "Assets/AnyRPG/Addons/anyrpg-uma"
            };

            foreach (string rawName in typeNames) {
                string typeName = rawName.Trim();
                if (typeName.Length == 0) continue;
                if (typeName == "FINISH") {
                    try { indexer.RebuildRaceRecipes(); Log("RebuildRaceRecipes done."); } catch (Exception ex) { Log("RebuildRaceRecipes error: " + ex.Message); }
                    indexer.ForceSave();
                    continue;
                }
                bool topup = typeName.StartsWith("TOPUP:");
                if (topup) typeName = typeName.Substring(6);
                Type type = ResolveType(typeName);
                if (type == null) { Log("Type not found: " + typeName); continue; }
                int existing = -1;
                try { existing = indexer.GetAssetDictionary(type).Count; } catch { }
                if (existing > 0 && !topup) { Log("Type " + typeName + " already populated (" + existing + "), skipping."); continue; }

                int added = 0, seen = 0;
                foreach (string folder in folders) {
                    if (!AssetDatabase.IsValidFolder(folder)) continue;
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
                        if (seen % 25 == 0) {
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
            Log("Serialized items total: " + indexer.SerializedItems.Count);
            Log("=== Stage2Lib3 run finished ===");
        } catch (Exception ex) {
            Log("FATAL: " + ex.ToString());
        }
    }
}
