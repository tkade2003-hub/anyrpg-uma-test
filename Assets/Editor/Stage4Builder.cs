#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CosmoReels.Stage4 {

    /// <summary>
    /// Stage 4 spec builder. Reads a build spec JSON (path from the
    /// -stage4Spec command line argument), validates it against the closed
    /// vocabularies in build-spec-schema.md, then composes real template
    /// assets by cloning proven demo assets and reconfiguring them through
    /// SerializedObject. Nothing is authored as a raw ScriptableObject and
    /// nothing is faked: every spec section ends up in the build report as
    /// composed, partial, or skipped with the reason.
    ///
    /// Outputs: composed assets and scenes in the project, a manifest file
    /// (stage4-manifest.txt in the project root) listing the build scenes,
    /// and the report JSON at the -stage4Report path.
    /// </summary>
    public static class Stage4Builder {

        private const string DemoRoot = "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Resources/FeaturesDemoGame";
        private const string SceneRoot = "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Scenes/Content";
        private const string GameManagerPrefabPath = "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Prefab/GameManager/FeaturesDemoGameManager.prefab";
        private const string UmaModelFolder = "Assets/AnyRPG/Addons/anyrpg-uma/Prefabs/Character/Model";
        private const string UmaColorTableFolder = "Assets/AnyRPG/Addons/anyrpg-uma/ColorTables";
        private const string SpawnNodeGuid = "7ff64ca283808244380f334a006b354f";

        private class Section {
            public string name;
            public string status = "composed";
            public List<string> details = new List<string>();
        }

        private static readonly List<Section> sections = new List<Section>();
        private static readonly List<string> skipped = new List<string>();
        private static readonly List<string> warnings = new List<string>();

        private static Section CurrentSection;

        private static void BeginSection(string name) {
            CurrentSection = new Section { name = name };
            sections.Add(CurrentSection);
        }

        private static void Detail(string text) {
            CurrentSection.details.Add(text);
            Debug.Log("[Stage4] " + CurrentSection.name + ": " + text);
        }

        private static void Skip(string section, string item, string reason) {
            string entry = section + " / " + item + ": " + reason;
            skipped.Add(entry);
            Debug.LogWarning("[Stage4] SKIPPED " + entry);
        }

        private static void Partial(string note) {
            CurrentSection.status = "partial";
            Detail(note);
        }

        public static void Compose() {
            sections.Clear();
            skipped.Clear();
            warnings.Clear();

            string specPath = GetArg("-stage4Spec");
            string reportPath = GetArg("-stage4Report");
            if (string.IsNullOrEmpty(specPath)) {
                Debug.LogError("[Stage4] missing -stage4Spec argument");
                EditorApplication.Exit(2);
                return;
            }

            string json = File.ReadAllText(specPath);
            Stage4Spec spec = JsonUtility.FromJson<Stage4Spec>(json);
            List<string> errors = Stage4Validator.Validate(spec);
            if (errors.Count > 0) {
                foreach (string error in errors) {
                    Debug.LogError("[Stage4] validation error: " + error);
                }
                WriteReport(reportPath, spec, errors, null);
                EditorApplication.Exit(1);
                return;
            }
            Debug.Log("[Stage4] spec validated: " + spec.gameName);

            Dictionary<string, string> zoneSceneNames = ComposeLootTables(spec);
            ComposeClasses(spec);
            ComposeAbilities(spec);
            ComposeEnemies(spec);
            ComposeNpcs(spec);
            ComposeQuests(spec);
            ComposeZones(spec, zoneSceneNames);
            ComposeScenes(spec, zoneSceneNames);
            string heroProfileName = ComposePlayer(spec);
            ComposeSystemConfiguration(spec, heroProfileName);
            ComposeEconomy(spec);
            ComposeCrafting(spec);
            ComposeProgressionAndMeta(spec);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            List<string> buildScenes = BuildSceneList(spec, zoneSceneNames);
            string manifestPath = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "stage4-manifest.txt");
            File.WriteAllLines(manifestPath, buildScenes.ToArray());
            Debug.Log("[Stage4] manifest written: " + manifestPath + " with " + buildScenes.Count + " scenes");

            WriteReport(reportPath, spec, new List<string>(), buildScenes);
            Debug.Log("[Stage4] compose complete");
        }

        // ------------------------------------------------------------------
        // Loot tables (composed first; enemies reference them by name)
        // ------------------------------------------------------------------

        private static Dictionary<string, string> ComposeLootTables(Stage4Spec spec) {
            Dictionary<string, string> zoneSceneNames = new Dictionary<string, string>();
            BeginSection("crafting.lootTables");
            if (spec.crafting == null || spec.crafting.lootTables == null || spec.crafting.lootTables.Length == 0) {
                Detail("no loot tables in spec");
                return zoneSceneNames;
            }
            string sourcePath = FindAssetByFileName(DemoRoot + "/LootTable", "BagsLoot");
            if (sourcePath == null) {
                foreach (LootTableSpec table in spec.crafting.lootTables) {
                    Skip("crafting.lootTables", table.name, "no demo LootTable asset found to clone");
                }
                CurrentSection.status = "skipped";
                return zoneSceneNames;
            }
            foreach (LootTableSpec table in spec.crafting.lootTables) {
                string destPath = DemoRoot + "/LootTable/" + FileSafe(table.name) + "LootTable.asset";
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", table.name);
                SetStr(so, "displayName", table.name);
                SerializedProperty groups = so.FindProperty("lootGroups");
                if (groups == null) {
                    Skip("crafting.lootTables", table.name, "LootTable asset has no lootGroups property");
                    continue;
                }
                groups.arraySize = 1;
                SerializedProperty group = groups.GetArrayElementAtIndex(0);
                SetBoolRel(group, "guaranteedDrop", false);
                SetIntRel(group, "groupChance", Mathf.Clamp(table.groupChancePercent, 0, 100));
                SetIntRel(group, "dropLimit", 0);
                SetIntRel(group, "uniqueLimit", 0);
                SerializedProperty loot = group.FindPropertyRelative("loot");
                if (loot == null) {
                    Skip("crafting.lootTables", table.name, "loot group has no loot list");
                    continue;
                }
                List<LootItemSpec> validItems = new List<LootItemSpec>();
                foreach (LootItemSpec item in table.items) {
                    if (FindAssetByResourceName(DemoRoot + "/Item", item.itemName) != null) {
                        validItems.Add(item);
                    } else {
                        Skip("crafting.lootTables", table.name + "/" + item.itemName, "item is not in the template Item library");
                    }
                }
                loot.arraySize = validItems.Count;
                for (int i = 0; i < validItems.Count; i++) {
                    SerializedProperty entry = loot.GetArrayElementAtIndex(i);
                    SetStrRel(entry, "itemName", validItems[i].itemName);
                    SetIntRel(entry, "dropChance", Mathf.Clamp(validItems[i].dropChancePercent, 0, 100));
                    SetIntRel(entry, "minDrops", validItems[i].minDrops);
                    SetIntRel(entry, "maxDrops", validItems[i].maxDrops);
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("loot table '" + table.name + "' composed from BagsLoot with " + validItems.Count + " items");
            }
            return zoneSceneNames;
        }

        // ------------------------------------------------------------------
        // Classes
        // ------------------------------------------------------------------

        private static void ComposeClasses(Stage4Spec spec) {
            BeginSection("classes");
            foreach (ClassSpec classSpec in spec.classes) {
                string sourceFile = classSpec.armorClass == "Plate" ? "WarriorCharacterClass"
                    : classSpec.armorClass == "Leather" ? "ThiefCharacterClass" : "MageCharacterClass";
                string sourcePath = FindAssetByFileName(DemoRoot + "/CharacterClass", sourceFile);
                if (sourcePath == null) {
                    Skip("classes", classSpec.name, "no clone source class asset '" + sourceFile + "' found");
                    CurrentSection.status = "partial";
                    continue;
                }
                string destPath = DemoRoot + "/CharacterClass/" + FileSafe(classSpec.name) + "CharacterClass.asset";
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", classSpec.name);
                SetStr(so, "displayName", classSpec.name);
                SetStrList(so, "powerResources", new string[] { classSpec.powerResource });
                List<string> equipment = new List<string>();
                if (classSpec.startingEquipment != null) {
                    foreach (string itemName in classSpec.startingEquipment) {
                        if (FindAssetByResourceName(DemoRoot + "/Item", itemName) != null) {
                            equipment.Add(itemName);
                        } else {
                            Skip("classes", classSpec.name + "/" + itemName, "starting equipment item is not in the template Item library");
                        }
                    }
                }
                SetStrList(so, "equipmentNames", equipment.ToArray());
                List<string> abilityNames = new List<string>();
                if (spec.abilities != null) {
                    foreach (AbilitySpec ability in spec.abilities) {
                        if (ability.className == classSpec.name) {
                            abilityNames.Add(ability.name);
                        }
                    }
                }
                SetStrList(so, "capabilities.abilityNames", abilityNames.ToArray());
                SetStrList(so, "capabilities.armorClassList", new string[] { classSpec.armorClass });
                SetStrList(so, "capabilities.weaponSkills", classSpec.weaponSkills ?? new string[0]);
                SerializedProperty primaryStats = so.FindProperty("primaryStats");
                if (primaryStats != null && classSpec.primaryStats != null) {
                    primaryStats.arraySize = classSpec.primaryStats.Length;
                    for (int i = 0; i < classSpec.primaryStats.Length; i++) {
                        SerializedProperty node = primaryStats.GetArrayElementAtIndex(i);
                        SetStrRel(node, "statName", classSpec.primaryStats[i].stat);
                        SetNumRel(node, "budgetPerLevel", classSpec.primaryStats[i].budgetPerLevel);
                    }
                }
                SetBool(so, "newGameOption", true);
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("class '" + classSpec.name + "' cloned from " + sourceFile + " with " + abilityNames.Count + " abilities and " + equipment.Count + " starting equipment items");
                if (classSpec.specialization != null && !string.IsNullOrEmpty(classSpec.specialization.name)) {
                    Detail("specialization '" + classSpec.specialization.name + "' named in spec; specialization assets are not composed in Stage 4 and the class carries no specialization link");
                    Skip("classes", classSpec.name + "/specialization", "ClassSpecialization composition is not implemented in Stage 4");
                }
            }
        }

        // ------------------------------------------------------------------
        // Abilities
        // ------------------------------------------------------------------

        private static readonly Dictionary<string, string> AbilitySources = new Dictionary<string, string> {
            { "directAttack", "AnimatedAttack/AttackAbility.asset" },
            { "projectile", "Attack/FireProjectileAbility.asset" },
            { "areaEffect", "Attack/BlizzardAbility.asset" },
            { "statusEffect", "Status/ShieldWallAbility.asset" },
            { "heal", "Restore/HealAbility.asset" },
            { "knockback", "AnimatedAttack/KnockBackAbility.asset" },
            { "channeled", "Attack/LifeDrainAbility.asset" },
            { "pet", "Pet/CaptureBeastAbility.asset" },
            { "mount", "Mount/DragonMountAbility.asset" },
        };

        private static void ComposeAbilities(Stage4Spec spec) {
            BeginSection("abilities");
            if (spec.abilities == null || spec.abilities.Length == 0) {
                Detail("no abilities in spec");
                return;
            }
            foreach (AbilitySpec ability in spec.abilities) {
                string sourcePath = null;
                string relative;
                if (AbilitySources.TryGetValue(ability.effectKind, out relative)) {
                    string candidate = DemoRoot + "/Ability/" + relative;
                    if (File.Exists(candidate)) {
                        sourcePath = candidate;
                    }
                }
                if (sourcePath == null) {
                    Skip("abilities", ability.name, "no clone source ability asset for effectKind '" + ability.effectKind + "' in the template library");
                    CurrentSection.status = "partial";
                    continue;
                }
                string destPath = DemoRoot + "/Ability/Stage4/" + FileSafe(ability.name) + "Ability.asset";
                EnsureFolder(DemoRoot + "/Ability/Stage4");
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", ability.name);
                SetStr(so, "displayName", ability.name);
                SetInt(so, "abilityProperties.requiredLevel", ability.learnLevel);
                SetStrList(so, "abilityProperties.characterClassRequirements", new string[] { ability.className });
                SetStr(so, "abilityProperties.powerResourceName", ability.powerResource);
                SetInt(so, "abilityProperties.baseResourceCost", ability.resourceCost);
                SetFloat(so, "abilityProperties.abilityCastingTime", ability.castTimeSeconds);
                SetFloat(so, "abilityProperties.abilityCoolDown", ability.cooldownSeconds);
                SetFloat(so, "abilityProperties.targetOptions.maxRange", ability.maxRangeMeters);
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("ability '" + ability.name + "' (" + ability.effectKind + ") cloned from " + relative);
            }
        }

        // ------------------------------------------------------------------
        // Enemies
        // ------------------------------------------------------------------

        private static void ComposeEnemies(Stage4Spec spec) {
            BeginSection("enemies");
            foreach (EnemySpec enemy in spec.enemies) {
                string sourceFile = enemy.boss ? "EnemyBossUnit" : "EnemyMinionUnit";
                string sourcePath = FindAssetByFileName(DemoRoot + "/UnitProfile", sourceFile);
                if (sourcePath == null) {
                    Skip("enemies", enemy.name, "no clone source unit profile '" + sourceFile + "' found");
                    CurrentSection.status = "partial";
                    continue;
                }
                string destPath = DemoRoot + "/UnitProfile/" + FileSafe(enemy.name) + "Unit.asset";
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", enemy.name);
                SetStr(so, "displayName", enemy.name);
                SetStr(so, "characterName", enemy.name);
                SetStr(so, "factionName", "Enemy");
                List<string> abilityNames = new List<string>();
                if (enemy.abilities != null) {
                    foreach (string abilityName in enemy.abilities) {
                        if (FindAssetByResourceName(DemoRoot + "/Ability", abilityName) != null) {
                            abilityNames.Add(abilityName);
                        } else {
                            Skip("enemies", enemy.name + "/" + abilityName, "enemy ability is not in the template Ability library");
                        }
                    }
                }
                SetStrList(so, "capabilities.abilityNames", abilityNames.ToArray());
                bool lootWired = false;
                if (!string.IsNullOrEmpty(enemy.lootTable)) {
                    SerializedProperty options = so.FindProperty("inlineInteractableOptions");
                    if (options != null) {
                        for (int i = 0; i < options.arraySize; i++) {
                            SerializedProperty element = options.GetArrayElementAtIndex(i);
                            if (element.managedReferenceFullTypename != null && element.managedReferenceFullTypename.Contains("LootableCharacterProps")) {
                                SetStrListRel(element, "lootTableNames", new string[] { enemy.lootTable });
                                lootWired = true;
                            }
                        }
                    }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("enemy '" + enemy.name + "' cloned from " + sourceFile + ", toughness kept from clone source (" + (enemy.boss ? "boss" : "minion") + "), loot table " + (lootWired ? "wired to '" + enemy.lootTable + "'" : "NOT wired"));
                if (!string.IsNullOrEmpty(enemy.lootTable) && !lootWired) {
                    Skip("enemies", enemy.name + "/lootTable", "clone source unit profile carries no LootableCharacterProps to attach the loot table to");
                }
                Detail("enemy '" + enemy.name + "' level range " + enemy.levelMin + " to " + enemy.levelMax + " from spec is not written: UnitProfile has no level fields in this template, spawn level derives from scene context");
            }
        }

        // ------------------------------------------------------------------
        // NPCs
        // ------------------------------------------------------------------

        private static void ComposeNpcs(Stage4Spec spec) {
            BeginSection("npcs");
            if (spec.npcs == null || spec.npcs.Length == 0) {
                Detail("no npcs in spec");
                return;
            }
            foreach (NpcSpec npc in spec.npcs) {
                string sourcePath = FindNpcSource(npc.role);
                if (sourcePath == null) {
                    Skip("npcs", npc.name, "no clone source unit profile for role '" + npc.role + "'");
                    CurrentSection.status = "partial";
                    continue;
                }
                string destPath = DemoRoot + "/UnitProfile/" + FileSafe(npc.name) + "Unit.asset";
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", npc.name);
                SetStr(so, "displayName", npc.name);
                SetStr(so, "characterName", npc.name);

                if (npc.role == "questGiver") {
                    List<QuestSpec> given = new List<QuestSpec>();
                    if (spec.quests != null) {
                        foreach (QuestSpec quest in spec.quests) {
                            if (quest.giver == npc.name) {
                                given.Add(quest);
                            }
                        }
                    }
                    bool wired = WireQuestGiver(so, given);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    if (wired) {
                        Detail("npc '" + npc.name + "' (questGiver) cloned from " + Path.GetFileName(sourcePath) + " with " + given.Count + " quests wired");
                    } else {
                        Skip("npcs", npc.name + "/quests", "clone source unit profile carries no QuestGiverProps to attach quests to");
                    }
                } else if (npc.role == "vendor" && !string.IsNullOrEmpty(npc.vendorCollection)) {
                    bool wired = false;
                    SerializedProperty options = so.FindProperty("inlineInteractableOptions");
                    if (options != null) {
                        for (int i = 0; i < options.arraySize; i++) {
                            SerializedProperty element = options.GetArrayElementAtIndex(i);
                            if (element.managedReferenceFullTypename != null && element.managedReferenceFullTypename.Contains("Vendor")) {
                                SerializedProperty collections = element.FindPropertyRelative("vendorCollectionNames");
                                if (collections != null) {
                                    SetStrListOnProperty(collections, new string[] { npc.vendorCollection });
                                    wired = true;
                                }
                            }
                        }
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Detail("npc '" + npc.name + "' (vendor) cloned, vendor collection " + (wired ? "wired to '" + npc.vendorCollection + "'" : "NOT wired"));
                    if (!wired) {
                        Skip("npcs", npc.name + "/vendorCollection", "no vendor interactable options with a vendorCollectionNames list on the clone source");
                    }
                } else {
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Detail("npc '" + npc.name + "' (" + npc.role + ") cloned from " + Path.GetFileName(sourcePath));
                    if (npc.dialogTopics != null && npc.dialogTopics.Length > 0) {
                        Skip("npcs", npc.name + "/dialogTopics", "dialog topic wiring by name is not implemented in Stage 4; the NPC carries the clone source dialog options");
                    }
                }
            }
        }

        private static bool WireQuestGiver(SerializedObject so, List<QuestSpec> quests) {
            SerializedProperty options = so.FindProperty("inlineInteractableOptions");
            if (options == null) {
                return false;
            }
            for (int i = 0; i < options.arraySize; i++) {
                SerializedProperty element = options.GetArrayElementAtIndex(i);
                if (element.managedReferenceFullTypename != null && element.managedReferenceFullTypename.Contains("QuestGiverProps")) {
                    SerializedProperty questList = element.FindPropertyRelative("quests");
                    if (questList == null) {
                        return false;
                    }
                    questList.arraySize = quests.Count;
                    for (int q = 0; q < quests.Count; q++) {
                        SerializedProperty node = questList.GetArrayElementAtIndex(q);
                        SetStrRel(node, "questName", quests[q].name);
                        SetBoolRel(node, "startQuest", true);
                        SetBoolRel(node, "endQuest", true);
                    }
                    return true;
                }
            }
            return false;
        }

        private static string FindNpcSource(string role) {
            string folder = DemoRoot + "/UnitProfile";
            switch (role) {
                case "questGiver": return FindAssetByFileName(folder, "QuestNPCUnit");
                case "bank": return FindAssetByFileName(folder, "BankNPCUnit");
                case "dialog": return FindAssetByFileName(folder, "DialogNPCUnit");
                case "characterCreator": return FindAssetByFileName(folder, "ChangeAppearanceNPCUnit");
                case "vendor": {
                    string byName = FindAssetByResourceName(folder, "Vendor NPC");
                    if (byName != null) {
                        return byName;
                    }
                    return FindAssetByFileName(folder, "VendorNPCUnit");
                }
                case "skillTrainer": return FirstAssetInFolder(folder + "/SkillTrainer");
                case "classTrainer": return FirstAssetInFolder(folder + "/ClassTrainer");
                default: return null;
            }
        }

        // ------------------------------------------------------------------
        // Quests
        // ------------------------------------------------------------------

        private static void ComposeQuests(Stage4Spec spec) {
            BeginSection("quests");
            if (spec.quests == null || spec.quests.Length == 0) {
                Detail("no quests in spec");
                return;
            }
            foreach (QuestSpec quest in spec.quests) {
                string sourcePath = FindQuestSource(quest.type);
                if (sourcePath == null) {
                    Skip("quests", quest.name, "no demo quest asset proves objective type '" + quest.type + "' in this template");
                    CurrentSection.status = "partial";
                    continue;
                }
                string destPath = DemoRoot + "/Quest/" + FileSafe(quest.name) + "Quest.asset";
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", quest.name);
                SetStr(so, "displayName", quest.name);
                SetBool(so, "repeatableQuest", quest.repeatable);
                SetInt(so, "baseExperienceReward", quest.xpReward);
                SetStr(so, "rewardCurrencyName", quest.currencyName);
                SetInt(so, "baseCurrencyReward", quest.currencyReward);
                List<string> itemRewards = new List<string>();
                if (quest.itemRewards != null) {
                    foreach (string itemName in quest.itemRewards) {
                        if (FindAssetByResourceName(DemoRoot + "/Item", itemName) != null) {
                            itemRewards.Add(itemName);
                        } else {
                            Skip("quests", quest.name + "/" + itemName, "quest reward item is not in the template Item library");
                        }
                    }
                }
                SetStrList(so, "itemRewardNames", itemRewards.ToArray());

                string objectiveNote = WireObjective(so, quest);
                string prerequisiteNote = WirePrerequisite(so, quest);
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("quest '" + quest.name + "' (" + quest.type + ") cloned from " + Path.GetFileName(sourcePath) + "; " + objectiveNote + "; " + prerequisiteNote);
            }
        }

        private static string FindQuestSource(string type) {
            string folder = DemoRoot + "/Quest";
            switch (type) {
                case "kill": return FindAssetByFileName(folder, "KillThingsQuest");
                case "collect": return FindAssetByFileName(folder, "CollectionQuest");
                case "dialog": return FindAssetByFileName(folder, "DialogObjectiveQuest");
                case "learnAbility": return FindAssetByFileName(folder, "LearnAbilityQuest");
                case "useAbility": return FindAssetByFileName(folder, "UseAbilityQuest");
                case "visitZone": {
                    string found = FindAssetByFileName(folder, "VisitZoneQuest");
                    return found;
                }
                case "useInteractable": {
                    string[] guids = AssetDatabase.FindAssets("t:ScriptableObject", new string[] { folder });
                    foreach (string guid in guids) {
                        string path = AssetDatabase.GUIDToAssetPath(guid);
                        if (path.Contains("Interactable")) {
                            return path;
                        }
                    }
                    return null;
                }
                default: return null;
            }
        }

        private static string WireObjective(SerializedObject so, QuestSpec quest) {
            SerializedProperty steps = so.FindProperty("steps");
            if (steps == null || steps.arraySize == 0) {
                return "no steps on clone source to wire the objective into";
            }
            SerializedProperty step = steps.GetArrayElementAtIndex(0);
            SerializedProperty objectives = step.FindPropertyRelative("questObjectives");
            if (objectives == null || objectives.arraySize == 0) {
                return "no objectives on the first step of the clone source";
            }
            SerializedProperty objective = objectives.GetArrayElementAtIndex(0);
            List<string> setFields = new List<string>();
            if (SetStrRelAny(objective, new string[] { "targetName", "itemName", "dialogName", "abilityName" }, quest.targetName)) {
                setFields.Add("target");
            }
            if (SetIntRelAny(objective, new string[] { "amount", "targetCount", "count" }, quest.targetCount)) {
                setFields.Add("count");
            }
            if (setFields.Count == 0) {
                return "objective fields did not match the clone source objective shape; objective kept from clone source";
            }
            return "objective wired (" + string.Join(" and ", setFields.ToArray()) + " set to '" + quest.targetName + "' x" + quest.targetCount + ")";
        }

        private static string WirePrerequisite(SerializedObject so, QuestSpec quest) {
            if (string.IsNullOrEmpty(quest.prerequisite)) {
                return "no prerequisite";
            }
            // Prerequisites live on QuestBase itself, not on the steps:
            // a plain serialized List<PrerequisiteConditions>.
            SerializedProperty conditions = so.FindProperty("prerequisiteConditions");
            if (conditions == null) {
                return "prerequisite NOT wired: quest has no prerequisiteConditions property";
            }
            conditions.arraySize = 1;
            SerializedProperty entry = conditions.GetArrayElementAtIndex(0);
            SerializedProperty prerequisites = entry.FindPropertyRelative("questPrerequisites");
            if (prerequisites == null) {
                return "prerequisite NOT wired: PrerequisiteConditions has no questPrerequisites list";
            }
            prerequisites.arraySize = 1;
            SerializedProperty prerequisite = prerequisites.GetArrayElementAtIndex(0);
            if (!SetStrRelAny(prerequisite, new string[] { "prerequisiteName", "questName" }, quest.prerequisite)) {
                return "prerequisite NOT wired: QuestPrerequisite has no prerequisiteName field";
            }
            SetBoolRel(prerequisite, "requireComplete", true);
            SetBoolRel(prerequisite, "requireTurnedIn", true);
            return "prerequisite wired to '" + quest.prerequisite + "'";
        }

        // ------------------------------------------------------------------
        // Zones (SceneNode assets)
        // ------------------------------------------------------------------

        private static void ComposeZones(Stage4Spec spec, Dictionary<string, string> zoneSceneNames) {
            BeginSection("zones");
            foreach (ZoneSpec zone in spec.zones) {
                string sourceFile = zone.sceneKit == "dungeon" ? "FeaturesDemoDungeonSceneNode"
                    : zone.sceneKit == "cutscene" ? "FeaturesDemoCutsceneSceneNode" : "FeaturesDemoZoneSceneNode";
                string sourcePath = FindAssetByFileName(DemoRoot + "/SceneNode", sourceFile);
                if (sourcePath == null) {
                    Skip("zones", zone.name, "no clone source SceneNode '" + sourceFile + "' found");
                    CurrentSection.status = "partial";
                    continue;
                }
                string sceneName = "Stage4" + FileSafe(zone.name);
                zoneSceneNames[zone.name] = sceneName;
                string destPath = DemoRoot + "/SceneNode/" + FileSafe(zone.name) + "SceneNode.asset";
                CloneAsset(sourcePath, destPath);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                SerializedObject so = new SerializedObject(asset);
                SetStr(so, "resourceName", zone.name);
                SetStr(so, "displayName", zone.name);
                SetStr(so, "sceneFile", sceneName);
                SetBool(so, "useDefaultSunAngle", false);
                SetFloat(so, "sunAngle", zone.sunAngle);
                SetInt(so, "noWeatherWeight", zone.noWeatherWeight);
                SetBool(so, "allowMount", zone.allowMount);
                SerializedProperty weights = so.FindProperty("weatherWeights");
                if (weights != null) {
                    WeatherSpec[] entries = zone.weather ?? new WeatherSpec[0];
                    weights.arraySize = entries.Length;
                    for (int i = 0; i < entries.Length; i++) {
                        SerializedProperty node = weights.GetArrayElementAtIndex(i);
                        SetStrRel(node, "weather", entries[i].profile);
                        SetIntRel(node, "weight", entries[i].weight);
                    }
                }
                if (!string.IsNullOrEmpty(zone.musicProfile)) {
                    if (FindAssetByResourceName(DemoRoot + "/AudioProfile", zone.musicProfile) != null) {
                        SetStr(so, "backgroundMusicProfile", zone.musicProfile);
                        Detail("zone '" + zone.name + "' music profile set to '" + zone.musicProfile + "'");
                    } else {
                        Skip("zones", zone.name + "/musicProfile", "audio profile '" + zone.musicProfile + "' is not in the template AudioProfile library; clone source music kept");
                    }
                }
                if (!string.IsNullOrEmpty(zone.ambientProfile)) {
                    if (FindAssetByResourceName(DemoRoot + "/AudioProfile", zone.ambientProfile) != null) {
                        SetStr(so, "dayAmbientSoundsProfile", zone.ambientProfile);
                        SetStr(so, "nightAmbientSoundsProfile", zone.ambientProfile);
                        Detail("zone '" + zone.name + "' ambient profile set to '" + zone.ambientProfile + "'");
                    } else {
                        Skip("zones", zone.name + "/ambientProfile", "audio profile '" + zone.ambientProfile + "' is not in the template AudioProfile library; clone source ambient kept");
                    }
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("zone '" + zone.name + "' (kit " + zone.sceneKit + ") SceneNode composed, scene file " + sceneName);
            }
        }

        // ------------------------------------------------------------------
        // Scenes: copy the kit scene, strip demo unit placements, place ours
        // ------------------------------------------------------------------

        private static void ComposeScenes(Stage4Spec spec, Dictionary<string, string> zoneSceneNames) {
            BeginSection("scenePlacement");
            string spawnNodePath = AssetDatabase.GUIDToAssetPath(SpawnNodeGuid);
            GameObject spawnNodePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(spawnNodePath);
            if (spawnNodePrefab == null) {
                Skip("scenePlacement", "all zones", "UnitSpawnNode prefab not found by GUID " + SpawnNodeGuid);
                CurrentSection.status = "skipped";
                return;
            }
            string portalPrefabPath = FindPortalPrefab();

            foreach (ZoneSpec zone in spec.zones) {
                string sceneName;
                if (!zoneSceneNames.TryGetValue(zone.name, out sceneName)) {
                    continue;
                }
                string kitSceneName = zone.sceneKit == "dungeon" ? "FeaturesDemoDungeon"
                    : zone.sceneKit == "cutscene" ? "FeaturesDemoCutsceneZone" : "FeaturesDemoZone";
                string sourceScenePath = FindScenePath(kitSceneName);
                if (sourceScenePath == null) {
                    Skip("scenePlacement", zone.name, "kit scene '" + kitSceneName + "' not found");
                    CurrentSection.status = "partial";
                    continue;
                }
                string destFolder = SceneRoot + "/" + sceneName;
                EnsureFolder(destFolder);
                string destScenePath = destFolder + "/" + sceneName + ".unity";
                if (File.Exists(destScenePath)) {
                    AssetDatabase.DeleteAsset(destScenePath);
                }
                if (!AssetDatabase.CopyAsset(sourceScenePath, destScenePath)) {
                    Skip("scenePlacement", zone.name, "scene copy failed from " + sourceScenePath);
                    CurrentSection.status = "partial";
                    continue;
                }
                AssetDatabase.Refresh();
                Scene scene = EditorSceneManager.OpenScene(destScenePath, OpenSceneMode.Single);

                List<Vector3> freePositions = new List<Vector3>();
                List<GameObject> toRemove = new List<GameObject>();
                Vector3 anchor = new Vector3(0f, 1f, 0f);
                GameObject[] allObjects = UnityEngine.Object.FindObjectsOfType<GameObject>();
                foreach (GameObject go in allObjects) {
                    if (go == null) {
                        continue;
                    }
                    if (go.name == "DefaultSpawnLocation") {
                        anchor = go.transform.position;
                        continue;
                    }
                    Component spawnController = FindComponentByTypeName(go, "UnitSpawnNode");
                    if (spawnController != null) {
                        freePositions.Add(go.transform.position);
                        toRemove.Add(go);
                        continue;
                    }
                    if (PrefabUtility.IsPartOfPrefabInstance(go) && PrefabUtility.GetNearestPrefabInstanceRoot(go) == go) {
                        UnityEngine.Object source = PrefabUtility.GetCorrespondingObjectFromSource(go);
                        string sourcePath = source != null ? AssetDatabase.GetAssetPath(source) : "";
                        if (sourcePath.Contains("/Prefabs/Unit/") || sourcePath.Contains("/UnitPrefabs/")) {
                            freePositions.Add(go.transform.position);
                            toRemove.Add(go);
                        }
                    }
                }
                foreach (GameObject go in toRemove) {
                    UnityEngine.Object.DestroyImmediate(go);
                }
                Detail("zone '" + zone.name + "': removed " + toRemove.Count + " demo unit placements, " + freePositions.Count + " placement positions recorded, player spawn anchor at " + anchor);

                List<string> npcPlacements = new List<string>();
                List<string> enemyPlacements = new List<string>();
                if (spec.npcs != null) {
                    foreach (NpcSpec npc in spec.npcs) {
                        if (npc.zone == zone.name) {
                            npcPlacements.Add(npc.name);
                        }
                    }
                }
                if (spec.enemies != null) {
                    foreach (EnemySpec enemy in spec.enemies) {
                        if (enemy.zone == zone.name) {
                            enemyPlacements.Add(enemy.name);
                        }
                    }
                }
                for (int i = 0; i < npcPlacements.Count; i++) {
                    Vector3 position = anchor + new Vector3(3f + i * 2.5f, 0f, 2f);
                    PlaceSpawnNode(scene, spawnNodePrefab, npcPlacements[i], position, zone.name);
                }
                for (int i = 0; i < enemyPlacements.Count; i++) {
                    Vector3 position;
                    if (i < freePositions.Count) {
                        position = freePositions[i];
                    } else {
                        position = anchor + new Vector3(10f + (i % 5) * 5f, 0f, 12f + (i / 5) * 5f);
                    }
                    PlaceSpawnNode(scene, spawnNodePrefab, enemyPlacements[i], position, zone.name);
                }

                if (zone.connections != null && zone.connections.Length > 0) {
                    if (portalPrefabPath != null) {
                        GameObject portalPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(portalPrefabPath);
                        int portalIndex = 0;
                        foreach (string connection in zone.connections) {
                            string targetSceneFile;
                            if (!zoneSceneNames.TryGetValue(connection, out targetSceneFile)) {
                                Skip("scenePlacement", zone.name + " -> " + connection, "connected zone was not composed");
                                continue;
                            }
                            Vector3 portalPosition = anchor + new Vector3(-4f - portalIndex * 3f, 0f, 4f);
                            GameObject portal = (GameObject)PrefabUtility.InstantiatePrefab(portalPrefab, scene);
                            portal.name = "PortalTo" + FileSafe(connection);
                            portal.transform.position = portalPosition;
                            bool wired = false;
                            List<Component> portalComponents = new List<Component>();
                            CollectComponents(portal, portalComponents);
                            foreach (Component component in portalComponents) {
                                if (component == null) {
                                    continue;
                                }
                                SerializedObject portalSo = new SerializedObject(component);
                                SerializedProperty sceneProp = portalSo.FindProperty("loadSceneProps.sceneName");
                                if (sceneProp != null) {
                                    sceneProp.stringValue = targetSceneFile;
                                    portalSo.ApplyModifiedPropertiesWithoutUndo();
                                    wired = true;
                                }
                            }
                            if (wired) {
                                Detail("zone '" + zone.name + "': portal placed at " + portalPosition + " with loadSceneProps.sceneName '" + targetSceneFile + "' (the demo portal to the dungeon uses the same field with the scene file name)");
                            } else {
                                Skip("scenePlacement", zone.name + " -> " + connection, "portal prefab instance has no loadSceneProps.sceneName property to set");
                            }
                            portalIndex++;
                        }
                    } else {
                        foreach (string connection in zone.connections) {
                            Skip("scenePlacement", zone.name + " -> " + connection, "no portal prefab found in the template libraries searched");
                        }
                    }
                }

                EditorSceneManager.SaveScene(scene);
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void PlaceSpawnNode(Scene scene, GameObject spawnNodePrefab, string profileName, Vector3 position, string zoneName) {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(spawnNodePrefab, scene);
            instance.name = FileSafe(profileName) + "UnitSpawnNode";
            instance.transform.position = position;
            Component controller = FindComponentByTypeName(instance, "UnitSpawnNode");
            if (controller != null) {
                SerializedObject so = new SerializedObject(controller);
                SetStrList(so, "unitProfileNames", new string[] { profileName });
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            Detail("zone '" + zoneName + "': placed spawn node for '" + profileName + "' at " + position);
        }

        private static string FindPortalPrefab() {
            string[] guids = AssetDatabase.FindAssets("Portal t:Prefab");
            foreach (string guid in guids) {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/AnyRPG")) {
                    return path;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Player character
        // ------------------------------------------------------------------

        private static string ComposePlayer(Stage4Spec spec) {
            BeginSection("playerCharacter");
            PlayerCharacterSpec player = spec.playerCharacter;
            string heroName = spec.gameName + " Hero";
            if (player == null) {
                Skip("playerCharacter", "all", "spec has no playerCharacter section");
                CurrentSection.status = "skipped";
                return "UMA Human Male";
            }

            bool female = player.unitProfile != null && player.unitProfile.Contains("Female");
            string bodyProfileName = female ? "UMA Human Female" : "UMA Human Male";
            if (player.unitProfile != bodyProfileName) {
                Skip("playerCharacter", "unitProfile", "spec unitProfile '" + player.unitProfile + "' is not one of the two template wired bodies (UMA Human Male, UMA Human Female); composing with " + bodyProfileName + ". Authoring a new wired UnitProfile for another body is a separate build step");
                CurrentSection.status = "partial";
            }

            string sourceProfilePath = FindAssetByResourceName(DemoRoot + "/UnitProfile", bodyProfileName);
            if (sourceProfilePath == null) {
                Skip("playerCharacter", "unitProfile", "wired body profile '" + bodyProfileName + "' not found in the library");
                CurrentSection.status = "skipped";
                return bodyProfileName;
            }

            // Clone and reconfigure the UMA character model (wardrobe + colors).
            string sourceModelName = female ? "DefaultUMAHumanFemaleCharacterModel" : "DefaultUMAHumanMaleCharacterModel";
            string sourceModelPath = UmaModelFolder + "/" + sourceModelName + ".prefab";
            string destModelPath = UmaModelFolder + "/Stage4" + FileSafe(spec.gameName) + "HeroModel.prefab";
            bool modelCloned = false;
            if (File.Exists(sourceModelPath)) {
                CloneAsset(sourceModelPath, destModelPath);
                GameObject modelRoot = PrefabUtility.LoadPrefabContents(destModelPath);
                try {
                    Component avatar = FindComponentInHierarchy(modelRoot, "DynamicCharacterAvatar");
                    if (avatar != null) {
                        SerializedObject so = new SerializedObject(avatar);
                        if (!string.IsNullOrEmpty(player.umaRaceData)) {
                            SetStr(so, "activeRace.name", player.umaRaceData);
                        }
                        ApplyWardrobe(so, player);
                        ApplyColors(so, player);
                        so.ApplyModifiedPropertiesWithoutUndo();
                        modelCloned = true;
                    } else {
                        Skip("playerCharacter", "model", "no UMADynamicCharacterAvatar component on the cloned model prefab");
                    }
                } finally {
                    PrefabUtility.SaveAsPrefabAsset(modelRoot, destModelPath);
                    PrefabUtility.UnloadPrefabContents(modelRoot);
                }
            } else {
                Skip("playerCharacter", "model", "UMA model prefab '" + sourceModelName + "' not found; hero keeps the template default model");
            }

            // Clone the body UnitProfile and point it at the composed model.
            string destProfilePath = DemoRoot + "/UnitProfile/Stage4HeroUnit.asset";
            CloneAsset(sourceProfilePath, destProfilePath);
            UnityEngine.Object profileAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destProfilePath);
            SerializedObject profileSo = new SerializedObject(profileAsset);
            SetStr(profileSo, "resourceName", heroName);
            SetStr(profileSo, "displayName", heroName);
            SetStr(profileSo, "characterName", heroName);
            if (modelCloned) {
                GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(destModelPath);
                SerializedProperty modelProp = FindPropertyBySuffix(profileSo, "modelPrefab");
                if (modelProp != null && modelPrefab != null) {
                    modelProp.objectReferenceValue = modelPrefab;
                    Detail("hero model wired to composed model prefab " + Path.GetFileName(destModelPath));
                } else {
                    Skip("playerCharacter", "modelPrefab", "no modelPrefab property found on the player UnitProfile clone; hero uses the template default model");
                }
            }
            profileSo.ApplyModifiedPropertiesWithoutUndo();
            Detail("hero profile '" + heroName + "' cloned from '" + bodyProfileName + "'");

            if (player.dna != null) {
                Skip("playerCharacter", "dna", "UMA DNA values live in the race recipe defaults in this template and there is no build time path that writes per character DNA into a UnitProfile or model prefab; the runtime UMA character creator is the DNA path, gated by the spec appearanceCreator flag. DNA from the spec was not applied");
            }
            Detail("appearanceCreator flag is " + player.appearanceCreator + "; it maps to the SystemConfigurationManager newGameAppearance toggle set in the systemConfiguration step");
            Detail("faction '" + player.faction + "': the player faction is assigned by the template new game flow from the Faction assets; the Blue faction asset is the template default and is unchanged");
            return heroName;
        }

        private static void ApplyWardrobe(SerializedObject avatarSo, PlayerCharacterSpec player) {
            if (player.startingWardrobe == null || player.startingWardrobe.Length == 0) {
                Detail("no starting wardrobe in spec; clone source wardrobe kept");
                return;
            }
            SerializedProperty recipes = avatarSo.FindProperty("preloadWardrobeRecipes.recipes");
            if (recipes == null) {
                Skip("playerCharacter", "startingWardrobe", "avatar has no preloadWardrobeRecipes.recipes property");
                return;
            }
            List<string> kept = new List<string>();
            for (int i = 0; i < recipes.arraySize; i++) {
                SerializedProperty entry = recipes.GetArrayElementAtIndex(i);
                SerializedProperty nameProp = entry.FindPropertyRelative("_recipeName");
                if (nameProp != null && nameProp.stringValue != null && nameProp.stringValue.Contains("Underwear")) {
                    kept.Add(nameProp.stringValue);
                }
            }
            List<string> accepted = new List<string>();
            foreach (string recipeName in player.startingWardrobe) {
                if (WardrobeRecipeExists(recipeName)) {
                    accepted.Add(recipeName);
                } else {
                    Skip("playerCharacter", "startingWardrobe/" + recipeName, "wardrobe recipe is not in the proven UMA index");
                }
            }
            recipes.arraySize = kept.Count + accepted.Count;
            int index = 0;
            foreach (string recipeName in kept) {
                WriteWardrobeEntry(recipes.GetArrayElementAtIndex(index), recipeName);
                index++;
            }
            foreach (string recipeName in accepted) {
                WriteWardrobeEntry(recipes.GetArrayElementAtIndex(index), recipeName);
                index++;
            }
            Detail("starting wardrobe set: " + string.Join(", ", accepted.ToArray()) + (kept.Count > 0 ? " (plus template underwear defaults)" : ""));
        }

        private static void WriteWardrobeEntry(SerializedProperty entry, string recipeName) {
            SetStrRel(entry, "_recipeName", recipeName);
            SetBoolRel(entry, "_enabledInDefaultWardrobe", true);
            SerializedProperty races = entry.FindPropertyRelative("_compatibleRaces");
            if (races != null) {
                races.arraySize = 0;
            }
        }

        private static bool WardrobeRecipeExists(string recipeName) {
            try {
                UMA.UMAAssetIndexer indexer = UMA.UMAAssetIndexer.Instance;
                if (indexer == null) {
                    warnings.Add("UMA asset indexer unavailable in editor; wardrobe recipe '" + recipeName + "' accepted unverified");
                    return true;
                }
                UnityEngine.Object found = indexer.GetAsset<UMA.CharacterSystem.UMAWardrobeRecipe>(recipeName);
                return found != null;
            } catch (Exception e) {
                warnings.Add("wardrobe validation for '" + recipeName + "' failed (" + e.Message + "); accepted unverified");
                return true;
            }
        }

        private static void ApplyColors(SerializedObject avatarSo, PlayerCharacterSpec player) {
            if (player.colors == null) {
                Detail("no colors in spec; clone source colors kept");
                return;
            }
            SerializedProperty colors = avatarSo.FindProperty("characterColors._colors");
            if (colors == null) {
                Skip("playerCharacter", "colors", "avatar has no characterColors._colors property");
                return;
            }
            Dictionary<string, string> wanted = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(player.colors.Skin)) wanted["Skin"] = player.colors.Skin;
            if (!string.IsNullOrEmpty(player.colors.Hair)) wanted["Hair"] = player.colors.Hair;
            if (!string.IsNullOrEmpty(player.colors.Eyes)) wanted["Eyes"] = player.colors.Eyes;
            if (!string.IsNullOrEmpty(player.colors.Lipstick)) wanted["Lipstick"] = player.colors.Lipstick;

            foreach (KeyValuePair<string, string> pair in wanted) {
                string channel = pair.Key;
                string value = pair.Value;
                int entryIndex = 0;
                string[] parts = value.Split(' ');
                if (parts.Length == 2) {
                    int parsed;
                    if (int.TryParse(parts[1], out parsed)) {
                        entryIndex = Mathf.Max(0, parsed - 1);
                    }
                }
                string tablePath = UmaColorTableFolder + "/" + channel + "ColorTable.asset";
                UnityEngine.Object tableAsset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(tablePath);
                if (tableAsset == null) {
                    Skip("playerCharacter", "colors/" + channel, "shared color table '" + channel + "ColorTable' not found");
                    continue;
                }
                SerializedObject tableSo = new SerializedObject(tableAsset);
                SerializedProperty tableColors = tableSo.FindProperty("colors");
                if (tableColors == null || entryIndex >= tableColors.arraySize) {
                    Skip("playerCharacter", "colors/" + channel, "color value '" + value + "' does not resolve to an entry in the " + channel + " shared color table (the table entries carry no per shade names, so values resolve by channel name plus optional 1 based index)");
                    continue;
                }
                SerializedProperty tableEntry = tableColors.GetArrayElementAtIndex(entryIndex);
                bool applied = false;
                for (int i = 0; i < colors.arraySize; i++) {
                    SerializedProperty avatarEntry = colors.GetArrayElementAtIndex(i);
                    SerializedProperty nameProp = avatarEntry.FindPropertyRelative("name");
                    if (nameProp != null && nameProp.stringValue == channel) {
                        CopyColorArray(tableEntry, avatarEntry, "channelMask");
                        CopyColorArray(tableEntry, avatarEntry, "channelAdditiveMask");
                        applied = true;
                    }
                }
                if (applied) {
                    Detail("color channel " + channel + " set from " + channel + "ColorTable entry " + (entryIndex + 1) + " (spec value '" + value + "')");
                } else {
                    Skip("playerCharacter", "colors/" + channel, "avatar has no color channel named '" + channel + "'");
                }
            }
        }

        private static void CopyColorArray(SerializedProperty sourceEntry, SerializedProperty destEntry, string propertyName) {
            SerializedProperty source = sourceEntry.FindPropertyRelative(propertyName);
            SerializedProperty dest = destEntry.FindPropertyRelative(propertyName);
            if (source == null || dest == null) {
                return;
            }
            dest.arraySize = source.arraySize;
            for (int i = 0; i < source.arraySize; i++) {
                dest.GetArrayElementAtIndex(i).colorValue = source.GetArrayElementAtIndex(i).colorValue;
            }
        }

        // ------------------------------------------------------------------
        // System configuration (game manager prefab)
        // ------------------------------------------------------------------

        private static void ComposeSystemConfiguration(Stage4Spec spec, string heroProfileName) {
            BeginSection("systemConfiguration");
            SystemConfigSpec config = spec.systemConfiguration;
            GameObject root = PrefabUtility.LoadPrefabContents(GameManagerPrefabPath);
            try {
                Component manager = FindComponentByTypeName(root, "SystemConfigurationManager");
                if (manager == null) {
                    Skip("systemConfiguration", "all", "no SystemConfigurationManager component on the game manager prefab");
                    CurrentSection.status = "skipped";
                    return;
                }
                SerializedObject so = new SerializedObject(manager);
                SetStr(so, "gameName", spec.gameName);
                SetInt(so, "maxLevel", config.maxLevel);
                SerializedProperty chart = so.FindProperty("experienceChart");
                if (chart != null && config.maxLevel > 0) {
                    chart.arraySize = config.maxLevel;
                    for (int level = 1; level <= config.maxLevel; level++) {
                        double xp = config.experienceBase * Math.Pow(1.0 + config.experienceGrowthPercent / 100.0, level - 1);
                        chart.GetArrayElementAtIndex(level - 1).intValue = (int)Math.Round(xp);
                    }
                    Detail("experience chart generated for " + config.maxLevel + " levels from base " + config.experienceBase + " and growth " + config.experienceGrowthPercent + " percent");
                }
                SetFloat(so, "walkSpeed", config.walkSpeed);
                SetFloat(so, "runSpeed", config.runSpeed);
                SetFloat(so, "swimSpeed", config.swimSpeed);
                SetEnumByName(so, "cameraViewMode", config.cameraViewMode);
                SetBool(so, "allowFirstPersonCamera", config.allowFirstPersonCamera);
                SetEnumByName(so, "characterSelectionType", config.characterSelectionType);
                SetBool(so, "useNewGameWindow", config.useNewGameWindow);
                if (spec.playerCharacter != null) {
                    SetBool(so, "newGameAppearance", spec.playerCharacter.appearanceCreator);
                }
                SetBool(so, "newGameFaction", config.newGameFaction);
                SetBool(so, "newGameRace", config.newGameRace);
                SetBool(so, "newGameClass", config.newGameClass);
                SetBool(so, "newGameSpecialization", config.newGameSpecialization);
                SetInt(so, "defaultInventorySlots", config.defaultInventorySlots);
                SetInt(so, "defaultBankSlots", config.defaultBankSlots);
                SetInt(so, "maxInventoryBags", config.maxInventoryBags);
                SetInt(so, "maxBankBags", config.maxBankBags);
                SetFloat(so, "vendorPriceMultiplier", config.vendorPriceMultiplier);
                SetInt(so, "killCurrencyAmountPerLevel", config.killCurrencyPerLevel);
                SetInt(so, "questCurrencyAmountPerLevel", config.questCurrencyPerLevel);
                SetInt(so, "killXPPerLevel", config.killXPPerLevel);
                SetInt(so, "questXPPerLevel", config.questXPPerLevel);
                SetInt(so, "questLogSize", config.questLogSize);
                SetFloat(so, "timeOfDaySpeed", config.timeOfDaySpeed);
                SetBool(so, "useFallDamage", config.useFallDamage);
                SetFloat(so, "fallDamagePerMeter", config.fallDamagePerMeter);
                SetFloat(so, "fallDamageMinDistance", config.fallDamageMinDistance);
                SetBool(so, "allowClickToMove", config.allowClickToMove);
                SetBool(so, "allowAutoAttack", config.allowAutoAttack);
                SetBool(so, "enableLeashing", config.enableLeashing);
                if (so.FindProperty("weaponDPSBudgetPerLevel") != null) {
                    SetFloat(so, "weaponDPSBudgetPerLevel", config.weaponDPSBudgetPerLevel);
                } else {
                    Skip("systemConfiguration", "weaponDPSBudgetPerLevel", "SystemConfigurationManager has no weaponDPSBudgetPerLevel field in this template version; weapon budgets ride on the item assets themselves");
                }
                SetStr(so, "defaultStartingZone", config.defaultStartingZone);
                SetStr(so, "defaultPlayerUnitProfile", heroProfileName);
                string otherBody = heroProfileName != null && spec.playerCharacter != null && spec.playerCharacter.unitProfile != null && spec.playerCharacter.unitProfile.Contains("Female")
                    ? "UMA Human Male" : "UMA Human Female";
                SetStrList(so, "defaultUnitProfiles", new string[] { heroProfileName, otherBody });
                so.ApplyModifiedPropertiesWithoutUndo();
                Detail("game manager configured: gameName '" + spec.gameName + "', starting zone '" + config.defaultStartingZone + "', hero profile '" + heroProfileName + "'");
            } finally {
                PrefabUtility.SaveAsPrefabAsset(root, GameManagerPrefabPath);
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ------------------------------------------------------------------
        // Economy, crafting, progression, meta
        // ------------------------------------------------------------------

        private static void ComposeEconomy(Stage4Spec spec) {
            BeginSection("economy");
            if (spec.economy == null || spec.economy.currencies == null || spec.economy.currencies.Length == 0) {
                Detail("no currencies in spec; template currency group kept");
                return;
            }
            foreach (CurrencySpec currency in spec.economy.currencies) {
                if (FindAssetByResourceName(DemoRoot + "/Currency", currency.name) != null) {
                    Detail("currency '" + currency.name + "' already exists in the template currency set");
                } else {
                    string sourcePath = FindAssetByFileName(DemoRoot + "/Currency", "CopperCurrency");
                    if (sourcePath == null) {
                        Skip("economy", currency.name, "no clone source currency asset found");
                        CurrentSection.status = "partial";
                        continue;
                    }
                    string destPath = DemoRoot + "/Currency/" + FileSafe(currency.name) + "Currency.asset";
                    CloneAsset(sourcePath, destPath);
                    UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                    SerializedObject so = new SerializedObject(asset);
                    SetStr(so, "resourceName", currency.name);
                    SetStr(so, "displayName", currency.name);
                    SetInt(so, "amountOfPreviousCurrency", currency.exchangeFromPrevious);
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Detail("currency '" + currency.name + "' created from the Copper clone with exchange rate " + currency.exchangeFromPrevious + "; note the template Gold currency group membership was not rewritten, so a brand new currency is not spendable until it joins a currency group");
                    Skip("economy", currency.name + "/currencyGroup", "new currencies are not added to a CurrencyGroup in Stage 4");
                }
            }
            if (spec.economy.sinks != null) {
                foreach (string sink in spec.economy.sinks) {
                    Skip("economy", "sinks/" + sink, "the template has no standalone sink asset; priced drains ride on item prices and the vendor price multiplier, which the systemConfiguration step sets");
                }
            }
        }

        private static void ComposeCrafting(Stage4Spec spec) {
            BeginSection("crafting");
            if (spec.crafting == null) {
                Detail("no crafting section in spec");
                return;
            }
            if (spec.crafting.skills != null) {
                foreach (string skill in spec.crafting.skills) {
                    if (FindAssetByResourceName(DemoRoot + "/Skill", skill) != null) {
                        Detail("crafting skill '" + skill + "' exists in the template Skill library");
                    } else {
                        Skip("crafting", "skills/" + skill, "skill is not in the template Skill library");
                    }
                }
            }
            if (spec.crafting.recipes != null) {
                foreach (RecipeSpec recipe in spec.crafting.recipes) {
                    string sourcePath = FirstAssetInFolder(DemoRoot + "/Recipe");
                    if (sourcePath == null) {
                        Skip("crafting", "recipes/" + recipe.name, "no demo Recipe asset found to clone");
                        continue;
                    }
                    if (FindAssetByResourceName(DemoRoot + "/Item", recipe.outputItem) == null) {
                        Skip("crafting", "recipes/" + recipe.name, "output item '" + recipe.outputItem + "' is not in the template Item library");
                        continue;
                    }
                    string destPath = DemoRoot + "/Recipe/" + FileSafe(recipe.name) + "Recipe.asset";
                    CloneAsset(sourcePath, destPath);
                    UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath);
                    SerializedObject so = new SerializedObject(asset);
                    SetStr(so, "resourceName", recipe.name);
                    SetStr(so, "displayName", recipe.name);
                    List<string> setFields = new List<string>();
                    if (SetStrAny(so, new string[] { "outputItemName", "itemName" }, recipe.outputItem)) setFields.Add("outputItem");
                    if (SetStrAny(so, new string[] { "skillName" }, recipe.skill)) setFields.Add("skill");
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Detail("recipe '" + recipe.name + "' cloned from " + Path.GetFileName(sourcePath) + "; fields set: " + (setFields.Count > 0 ? string.Join(", ", setFields.ToArray()) : "none matched the clone source shape") + ". Recipe materials and crafting station wiring are not composed in Stage 4");
                    Skip("crafting", "recipes/" + recipe.name + "/materials", "spec recipes carry no material list and the demo recipe material wiring was kept from the clone source");
                }
            }
            Detail("loot tables were composed in the crafting.lootTables step");
        }

        private static void ComposeProgressionAndMeta(Stage4Spec spec) {
            BeginSection("progression");
            if (spec.progression != null) {
                Skip("progression", "respawnZone", "no respawn zone field exists on SystemConfigurationManager or the Faction assets in this template version; death respawn follows the template default flow");
                Skip("progression", "deathCostPercent", "no death cost field exists in this template version");
                CurrentSection.status = "skipped";
            } else {
                Detail("no progression section in spec");
            }

            BeginSection("meta");
            if (spec.meta != null) {
                if (spec.meta.achievements != null) {
                    foreach (string achievement in spec.meta.achievements) {
                        if (FindAssetByResourceName(DemoRoot + "/Achievement", achievement) != null) {
                            Detail("achievement '" + achievement + "' exists in the template Achievement library");
                        } else {
                            Skip("meta", "achievements/" + achievement, "achievement is not in the template Achievement library and achievement objective wiring is not composed in Stage 4");
                        }
                    }
                }
                Detail("mailbox requested " + spec.meta.mailbox + " and worldMap requested " + spec.meta.worldMap + ": both are template built in features with no per game toggle found; they ship as the template provides them");
            } else {
                Detail("no meta section in spec");
            }
        }

        // ------------------------------------------------------------------
        // Build scene list
        // ------------------------------------------------------------------

        private static List<string> BuildSceneList(Stage4Spec spec, Dictionary<string, string> zoneSceneNames) {
            List<string> scenes = new List<string>();
            string init = FindScenePath("FeaturesDemoGame");
            string menu = FindScenePath("FeaturesDemoMainMenu");
            if (init != null) scenes.Add(init);
            if (menu != null) scenes.Add(menu);
            foreach (ZoneSpec zone in spec.zones) {
                string sceneName;
                if (zoneSceneNames.TryGetValue(zone.name, out sceneName)) {
                    scenes.Add(SceneRoot + "/" + sceneName + "/" + sceneName + ".unity");
                }
            }
            string dungeon = FindScenePath("FeaturesDemoDungeon");
            string cutscene = FindScenePath("FeaturesDemoCutsceneZone");
            if (dungeon != null) scenes.Add(dungeon);
            if (cutscene != null) scenes.Add(cutscene);
            return scenes;
        }

        private static string FindScenePath(string sceneName) {
            string[] guids = AssetDatabase.FindAssets(sceneName + " t:Scene", new string[] { "Assets/AnyRPG/Core/Games/FeaturesDemoGame/Scenes" });
            foreach (string guid in guids) {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == sceneName) {
                    return path;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Report
        // ------------------------------------------------------------------

        private static void WriteReport(string reportPath, Stage4Spec spec, List<string> validationErrors, List<string> buildScenes) {
            if (string.IsNullOrEmpty(reportPath)) {
                return;
            }
            StringBuilder sb = new StringBuilder();
            sb.Append("{\n");
            sb.Append("  \"gameName\": ").Append(JsonStr(spec != null ? spec.gameName : null)).Append(",\n");
            sb.Append("  \"validationErrors\": [");
            for (int i = 0; i < validationErrors.Count; i++) {
                if (i > 0) sb.Append(", ");
                sb.Append(JsonStr(validationErrors[i]));
            }
            sb.Append("],\n");
            sb.Append("  \"sections\": [\n");
            for (int i = 0; i < sections.Count; i++) {
                Section section = sections[i];
                sb.Append("    { \"name\": ").Append(JsonStr(section.name)).Append(", \"status\": ").Append(JsonStr(section.status)).Append(", \"details\": [");
                for (int d = 0; d < section.details.Count; d++) {
                    if (d > 0) sb.Append(", ");
                    sb.Append(JsonStr(section.details[d]));
                }
                sb.Append("] }");
                if (i < sections.Count - 1) sb.Append(",");
                sb.Append("\n");
            }
            sb.Append("  ],\n");
            sb.Append("  \"skipped\": [");
            for (int i = 0; i < skipped.Count; i++) {
                if (i > 0) sb.Append(", ");
                sb.Append(JsonStr(skipped[i]));
            }
            sb.Append("],\n");
            sb.Append("  \"warnings\": [");
            for (int i = 0; i < warnings.Count; i++) {
                if (i > 0) sb.Append(", ");
                sb.Append(JsonStr(warnings[i]));
            }
            sb.Append("],\n");
            sb.Append("  \"buildScenes\": [");
            if (buildScenes != null) {
                for (int i = 0; i < buildScenes.Count; i++) {
                    if (i > 0) sb.Append(", ");
                    sb.Append(JsonStr(buildScenes[i]));
                }
            }
            sb.Append("]\n");
            sb.Append("}\n");
            File.WriteAllText(reportPath, sb.ToString());
            Debug.Log("[Stage4] report written to " + reportPath);
        }

        private static string JsonStr(string value) {
            if (value == null) {
                return "null";
            }
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
        }

        // ------------------------------------------------------------------
        // Asset helpers
        // ------------------------------------------------------------------

        private static string GetArg(string name) {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) {
                if (args[i] == name) {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static string FileSafe(string name) {
            StringBuilder sb = new StringBuilder();
            foreach (char c in name) {
                if (char.IsLetterOrDigit(c)) {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        private static void EnsureFolder(string path) {
            if (AssetDatabase.IsValidFolder(path)) {
                return;
            }
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            string leaf = Path.GetFileName(path);
            if (!AssetDatabase.IsValidFolder(parent)) {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void CloneAsset(string sourcePath, string destPath) {
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(destPath) != null) {
                AssetDatabase.DeleteAsset(destPath);
            }
            if (!AssetDatabase.CopyAsset(sourcePath, destPath)) {
                throw new Exception("Stage4 clone failed: " + sourcePath + " -> " + destPath);
            }
        }

        private static string FindAssetByFileName(string folder, string fileNameWithoutExtension) {
            if (!AssetDatabase.IsValidFolder(folder)) {
                return null;
            }
            string[] guids = AssetDatabase.FindAssets("t:ScriptableObject", new string[] { folder });
            foreach (string guid in guids) {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == fileNameWithoutExtension) {
                    return path;
                }
            }
            return null;
        }

        private static string FirstAssetInFolder(string folder) {
            if (!AssetDatabase.IsValidFolder(folder)) {
                return null;
            }
            string[] guids = AssetDatabase.FindAssets("t:ScriptableObject", new string[] { folder });
            foreach (string guid in guids) {
                return AssetDatabase.GUIDToAssetPath(guid);
            }
            return null;
        }

        private static string FindAssetByResourceName(string folder, string resourceName) {
            if (!AssetDatabase.IsValidFolder(folder) || string.IsNullOrEmpty(resourceName)) {
                return null;
            }
            string[] guids = AssetDatabase.FindAssets("t:ScriptableObject", new string[] { folder });
            foreach (string guid in guids) {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ScriptableObject asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(path);
                if (asset == null) {
                    continue;
                }
                SerializedObject so = new SerializedObject(asset);
                SerializedProperty nameProp = so.FindProperty("resourceName");
                if (nameProp != null && nameProp.stringValue == resourceName) {
                    return path;
                }
            }
            return null;
        }

        private static Component FindComponentByTypeName(GameObject go, string typeName) {
            foreach (Component component in go.GetComponents<Component>()) {
                if (component != null && component.GetType().Name == typeName) {
                    return component;
                }
            }
            return null;
        }

        private static void CollectComponents(GameObject root, List<Component> into) {
            into.AddRange(root.GetComponents<Component>());
            foreach (Transform child in root.transform) {
                CollectComponents(child.gameObject, into);
            }
        }

        private static Component FindComponentInHierarchy(GameObject root, string typeName) {
            Component own = FindComponentByTypeName(root, typeName);
            if (own != null) {
                return own;
            }
            foreach (Transform child in root.transform) {
                Component found = FindComponentInHierarchy(child.gameObject, typeName);
                if (found != null) {
                    return found;
                }
            }
            return null;
        }

        private static SerializedProperty FindPropertyBySuffix(SerializedObject so, string suffix) {
            SerializedProperty iterator = so.GetIterator();
            while (iterator.NextVisible(true)) {
                if (iterator.propertyPath.EndsWith(suffix)) {
                    return so.FindProperty(iterator.propertyPath);
                }
            }
            return null;
        }

        // ------------------------------------------------------------------
        // SerializedObject setters (all null safe, all logged when missing)
        // ------------------------------------------------------------------

        private static void SetStr(SerializedObject so, string path, string value) {
            SerializedProperty prop = so.FindProperty(path);
            if (prop == null) { warnings.Add("missing property " + path + " on " + so.targetObject.name); return; }
            prop.stringValue = value ?? "";
        }

        private static bool SetStrAny(SerializedObject so, string[] paths, string value) {
            foreach (string path in paths) {
                SerializedProperty prop = so.FindProperty(path);
                if (prop != null) {
                    prop.stringValue = value ?? "";
                    return true;
                }
            }
            return false;
        }

        private static void SetInt(SerializedObject so, string path, int value) {
            SerializedProperty prop = so.FindProperty(path);
            if (prop == null) { warnings.Add("missing property " + path + " on " + so.targetObject.name); return; }
            prop.intValue = value;
        }

        private static void SetFloat(SerializedObject so, string path, float value) {
            SerializedProperty prop = so.FindProperty(path);
            if (prop == null) { warnings.Add("missing property " + path + " on " + so.targetObject.name); return; }
            prop.floatValue = value;
        }

        private static void SetBool(SerializedObject so, string path, bool value) {
            SerializedProperty prop = so.FindProperty(path);
            if (prop == null) { warnings.Add("missing property " + path + " on " + so.targetObject.name); return; }
            prop.boolValue = value;
        }

        private static void SetEnumByName(SerializedObject so, string path, string enumName) {
            SerializedProperty prop = so.FindProperty(path);
            if (prop == null) { warnings.Add("missing property " + path + " on " + so.targetObject.name); return; }
            if (prop.enumNames != null) {
                for (int i = 0; i < prop.enumNames.Length; i++) {
                    if (prop.enumNames[i] == enumName) {
                        prop.enumValueIndex = i;
                        return;
                    }
                }
            }
            warnings.Add("enum value '" + enumName + "' not found on property " + path);
        }

        private static void SetStrList(SerializedObject so, string path, string[] values) {
            SerializedProperty prop = so.FindProperty(path);
            if (prop == null) { warnings.Add("missing property " + path + " on " + so.targetObject.name); return; }
            SetStrListOnProperty(prop, values);
        }

        private static void SetStrListOnProperty(SerializedProperty prop, string[] values) {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) {
                prop.GetArrayElementAtIndex(i).stringValue = values[i];
            }
        }

        private static void SetStrRel(SerializedProperty parent, string name, string value) {
            SerializedProperty prop = parent.FindPropertyRelative(name);
            if (prop != null) prop.stringValue = value ?? "";
        }

        private static bool SetStrRelAny(SerializedProperty parent, string[] names, string value) {
            foreach (string name in names) {
                SerializedProperty prop = parent.FindPropertyRelative(name);
                if (prop != null && prop.propertyType == SerializedPropertyType.String) {
                    prop.stringValue = value ?? "";
                    return true;
                }
            }
            return false;
        }

        private static void SetIntRel(SerializedProperty parent, string name, int value) {
            SerializedProperty prop = parent.FindPropertyRelative(name);
            if (prop != null) prop.intValue = value;
        }

        private static bool SetIntRelAny(SerializedProperty parent, string[] names, int value) {
            foreach (string name in names) {
                SerializedProperty prop = parent.FindPropertyRelative(name);
                if (prop != null && prop.propertyType == SerializedPropertyType.Integer) {
                    prop.intValue = value;
                    return true;
                }
            }
            return false;
        }

        private static void SetBoolRel(SerializedProperty parent, string name, bool value) {
            SerializedProperty prop = parent.FindPropertyRelative(name);
            if (prop != null) prop.boolValue = value;
        }

        private static void SetNumRel(SerializedProperty parent, string name, float value) {
            SerializedProperty prop = parent.FindPropertyRelative(name);
            if (prop == null) return;
            if (prop.propertyType == SerializedPropertyType.Integer) {
                prop.intValue = Mathf.RoundToInt(value);
            } else if (prop.propertyType == SerializedPropertyType.Float) {
                prop.floatValue = value;
            }
        }

        private static void SetStrListRel(SerializedProperty parent, string name, string[] values) {
            SerializedProperty prop = parent.FindPropertyRelative(name);
            if (prop != null) {
                SetStrListOnProperty(prop, values);
            }
        }
    }
}
#endif
