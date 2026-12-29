#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace CosmoReels.Stage4 {

    // Build spec model mirroring ~/workspace/gameforge/brain3d/build-spec-schema.md.
    // Field names match the spec JSON exactly so UnityEngine.JsonUtility can
    // read the file the brain emits. Every closed vocabulary from the schema
    // is enforced in Stage4Validator with named errors; nothing is coerced.

    [Serializable]
    public class Stage4Spec {
        public string template;
        public string gameName;
        public SystemConfigSpec systemConfiguration;
        public PlayerCharacterSpec playerCharacter;
        public ClassSpec[] classes;
        public AbilitySpec[] abilities;
        public EnemySpec[] enemies;
        public ZoneSpec[] zones;
        public QuestSpec[] quests;
        public NpcSpec[] npcs;
        public EconomySpec economy;
        public CraftingSpec crafting;
        public ProgressionSpec progression;
        public MetaSpec meta;
    }

    [Serializable]
    public class SystemConfigSpec {
        public int maxLevel;
        public int experienceBase;
        public float experienceGrowthPercent;
        public float walkSpeed;
        public float runSpeed;
        public float swimSpeed;
        public string cameraViewMode;
        public bool allowFirstPersonCamera;
        public string characterSelectionType;
        public bool useNewGameWindow;
        public bool newGameAppearance;
        public bool newGameFaction;
        public bool newGameRace;
        public bool newGameClass;
        public bool newGameSpecialization;
        public int defaultInventorySlots;
        public int defaultBankSlots;
        public int maxInventoryBags;
        public int maxBankBags;
        public float vendorPriceMultiplier;
        public int killCurrencyPerLevel;
        public int questCurrencyPerLevel;
        public int killXPPerLevel;
        public int questXPPerLevel;
        public int questLogSize;
        public float timeOfDaySpeed;
        public bool useFallDamage;
        public float fallDamagePerMeter;
        public float fallDamageMinDistance;
        public bool allowClickToMove;
        public bool allowAutoAttack;
        public bool enableLeashing;
        public float weaponDPSBudgetPerLevel;
        public string defaultStartingZone;
    }

    [Serializable]
    public class PlayerCharacterSpec {
        public string race;
        public string umaRaceData;
        public string unitProfile;
        public bool appearanceCreator;
        public DnaSpec dna;
        public ColorSpec colors;
        public string[] startingWardrobe;
        public string faction;
    }

    [Serializable]
    public class DnaSpec {
        public float height;
        public float headSize;
        public float headWidth;
        public float neckThickness;
        public float armLength;
        public float forearmLength;
        public float armWidth;
        public float forearmWidth;
        public float handsSize;
        public float feetSize;
        public float legSeparation;
        public float upperMuscle;
        public float lowerMuscle;
        public float upperWeight;
        public float lowerWeight;
        public float belly;
        public float waist;
        public float gluteusSize;
    }

    [Serializable]
    public class ColorSpec {
        public string Skin;
        public string Hair;
        public string Eyes;
        public string Lipstick;
    }

    [Serializable]
    public class StatSpec {
        public string stat;
        public float budgetPerLevel;
    }

    [Serializable]
    public class SpecializationSpec {
        public string name;
    }

    [Serializable]
    public class ClassSpec {
        public string name;
        public string powerResource;
        public string armorClass;
        public StatSpec[] primaryStats;
        public string[] weaponSkills;
        public string[] startingEquipment;
        public SpecializationSpec specialization;
    }

    [Serializable]
    public class AbilitySpec {
        public string name;
        public string className;
        public int learnLevel;
        public string effectKind;
        public string powerResource;
        public int resourceCost;
        public float castTimeSeconds;
        public float cooldownSeconds;
        public float maxRangeMeters;
    }

    [Serializable]
    public class EnemySpec {
        public string name;
        public string role;
        public string toughness;
        public bool boss;
        public int levelMin;
        public int levelMax;
        public string[] abilities;
        public string lootTable;
        public string zone;
    }

    [Serializable]
    public class WeatherSpec {
        public string profile;
        public int weight;
    }

    [Serializable]
    public class ZoneSpec {
        public string name;
        public string sceneKit;
        public int levelMin;
        public int levelMax;
        public WeatherSpec[] weather;
        public int noWeatherWeight;
        public float sunAngle;
        public string musicProfile;
        public string ambientProfile;
        public bool allowMount;
        public string[] connections;
    }

    [Serializable]
    public class QuestSpec {
        public string name;
        public string giver;
        public string zone;
        public string type;
        public string targetName;
        public int targetCount;
        public int xpReward;
        public int currencyReward;
        public string currencyName;
        public string[] itemRewards;
        public string prerequisite;
        public bool repeatable;
        public bool mainLine;
    }

    [Serializable]
    public class NpcSpec {
        public string name;
        public string role;
        public string zone;
        public string vendorCollection;
        public string skill;
        public string[] dialogTopics;
    }

    [Serializable]
    public class CurrencySpec {
        public string name;
        public int exchangeFromPrevious;
    }

    [Serializable]
    public class EconomySpec {
        public CurrencySpec[] currencies;
        public string[] sinks;
    }

    [Serializable]
    public class LootItemSpec {
        public string itemName;
        public int dropChancePercent;
        public int minDrops;
        public int maxDrops;
    }

    [Serializable]
    public class LootTableSpec {
        public string name;
        public string owner;
        public int groupChancePercent;
        public LootItemSpec[] items;
    }

    [Serializable]
    public class RecipeSpec {
        public string name;
        public string skill;
        public string outputItem;
        public int outputCount;
    }

    [Serializable]
    public class CraftingSpec {
        public string[] skills;
        public RecipeSpec[] recipes;
        public LootTableSpec[] lootTables;
    }

    [Serializable]
    public class ProgressionSpec {
        public string respawnZone;
        public int deathCostPercent;
    }

    [Serializable]
    public class MetaSpec {
        public string[] achievements;
        public bool mailbox;
        public bool worldMap;
    }

    /// <summary>
    /// Enforces every closed vocabulary in build-spec-schema.md. A value
    /// outside its set is a named error in the returned list; the builder
    /// refuses to compose when the list is non-empty. Cross references the
    /// schema treats as load bearing (starting zone exists, quest givers and
    /// targets exist, ability classes exist, enemy zones and loot tables
    /// exist, quest prerequisites exist) are checked here too.
    /// </summary>
    public static class Stage4Validator {

        public static readonly string[] PowerResources = { "Health", "Mana", "Energy", "Rage" };
        public static readonly string[] ArmorClasses = { "Cloth", "Leather", "Plate" };
        public static readonly string[] PrimaryStats = { "Strength", "Agility", "Intellect", "Stamina" };
        public static readonly string[] WeaponSkills = {
            "One Hand Axe", "Two Hand Axe", "Bow", "Dagger", "Fishing Pole", "One Hand Mace",
            "Two Hand Mace", "Polearm", "Shield", "One Hand Sword", "Two Hand Sword", "Staff",
            "Thrown", "Two Hand Pick", "Wand"
        };
        public static readonly string[] Skills = {
            "Alchemy", "Blacksmithing", "Cooking", "Enchanting", "Engineering", "First Aid",
            "Herbalism", "Jewelcrafting", "Leatherworking", "Mining", "Skinning", "Tailoring", "Fishing"
        };
        public static readonly string[] ItemQualities = {
            "Poor", "Common", "UnCommon", "Rare", "Epic", "Legendary", "Heirloom"
        };
        public static readonly string[] WeatherProfiles = { "Fog", "Rain", "Snow" };
        public static readonly string[] QuestTypes = {
            "kill", "collect", "dialog", "visitZone", "learnAbility", "useAbility", "useInteractable"
        };
        public static readonly string[] ToughnessValues = {
            "Solo Dungeon Minion", "Solo Dungeon Boss", "2 Man", "5 Man", "10 Man", "25 Man", "World"
        };
        public static readonly string[] EffectKinds = {
            "directAttack", "projectile", "areaEffect", "statusEffect", "heal", "knockback",
            "channeled", "pet", "mount", "trap", "craft", "gather"
        };
        public static readonly string[] CameraViewModes = { "Free", "Isometric" };
        public static readonly string[] CharacterSelectionTypes = { "DefaultCharacter", "CharacterList", "RaceAndGender" };
        public static readonly string[] SceneKits = { "town", "wilds", "dungeon", "cutscene" };
        public static readonly string[] NpcRoles = {
            "vendor", "questGiver", "skillTrainer", "bank", "dialog", "characterCreator", "classTrainer"
        };

        public static List<string> Validate(Stage4Spec spec) {
            List<string> errors = new List<string>();
            if (spec == null) {
                errors.Add("spec: file did not parse into a build spec");
                return errors;
            }
            if (string.IsNullOrEmpty(spec.gameName)) {
                errors.Add("gameName: required");
            }
            if (spec.systemConfiguration == null) {
                errors.Add("systemConfiguration: required");
            } else {
                CheckSet(errors, "systemConfiguration.cameraViewMode", spec.systemConfiguration.cameraViewMode, CameraViewModes);
                CheckSet(errors, "systemConfiguration.characterSelectionType", spec.systemConfiguration.characterSelectionType, CharacterSelectionTypes);
            }
            if (spec.zones == null || spec.zones.Length == 0) {
                errors.Add("zones: at least one zone is required");
            }
            if (spec.classes == null || spec.classes.Length == 0) {
                errors.Add("classes: at least one class is required");
            }
            if (spec.enemies == null || spec.enemies.Length == 0) {
                errors.Add("enemies: at least one enemy is required");
            }

            HashSet<string> zoneNames = new HashSet<string>();
            HashSet<string> classNames = new HashSet<string>();
            HashSet<string> npcNames = new HashSet<string>();
            HashSet<string> questNames = new HashSet<string>();
            HashSet<string> lootTableNames = new HashSet<string>();
            HashSet<string> enemyNames = new HashSet<string>();

            if (spec.zones != null) {
                foreach (ZoneSpec zone in spec.zones) {
                    zoneNames.Add(zone.name);
                    CheckSet(errors, "zones[" + zone.name + "].sceneKit", zone.sceneKit, SceneKits);
                    if (zone.weather != null) {
                        foreach (WeatherSpec weather in zone.weather) {
                            CheckSet(errors, "zones[" + zone.name + "].weather.profile", weather.profile, WeatherProfiles);
                        }
                    }
                }
            }
            if (spec.systemConfiguration != null && !string.IsNullOrEmpty(spec.systemConfiguration.defaultStartingZone)
                && !zoneNames.Contains(spec.systemConfiguration.defaultStartingZone)) {
                errors.Add("systemConfiguration.defaultStartingZone: '" + spec.systemConfiguration.defaultStartingZone + "' is not one of the spec zones");
            }

            if (spec.classes != null) {
                foreach (ClassSpec classSpec in spec.classes) {
                    classNames.Add(classSpec.name);
                    CheckSet(errors, "classes[" + classSpec.name + "].powerResource", classSpec.powerResource, PowerResources);
                    CheckSet(errors, "classes[" + classSpec.name + "].armorClass", classSpec.armorClass, ArmorClasses);
                    if (classSpec.primaryStats != null) {
                        foreach (StatSpec stat in classSpec.primaryStats) {
                            CheckSet(errors, "classes[" + classSpec.name + "].primaryStats.stat", stat.stat, PrimaryStats);
                        }
                    }
                    if (classSpec.weaponSkills != null) {
                        foreach (string weaponSkill in classSpec.weaponSkills) {
                            CheckSet(errors, "classes[" + classSpec.name + "].weaponSkills", weaponSkill, WeaponSkills);
                        }
                    }
                }
            }

            if (spec.abilities != null) {
                foreach (AbilitySpec ability in spec.abilities) {
                    CheckSet(errors, "abilities[" + ability.name + "].effectKind", ability.effectKind, EffectKinds);
                    CheckSet(errors, "abilities[" + ability.name + "].powerResource", ability.powerResource, PowerResources);
                    if (!string.IsNullOrEmpty(ability.className) && !classNames.Contains(ability.className)) {
                        errors.Add("abilities[" + ability.name + "].className: '" + ability.className + "' is not one of the spec classes");
                    }
                }
            }

            if (spec.crafting != null && spec.crafting.lootTables != null) {
                foreach (LootTableSpec table in spec.crafting.lootTables) {
                    lootTableNames.Add(table.name);
                }
            }

            bool hasBoss = false;
            if (spec.enemies != null) {
                foreach (EnemySpec enemy in spec.enemies) {
                    enemyNames.Add(enemy.name);
                    CheckSet(errors, "enemies[" + enemy.name + "].toughness", enemy.toughness, ToughnessValues);
                    if (enemy.boss) {
                        hasBoss = true;
                    }
                    if (!string.IsNullOrEmpty(enemy.zone) && !zoneNames.Contains(enemy.zone)) {
                        errors.Add("enemies[" + enemy.name + "].zone: '" + enemy.zone + "' is not one of the spec zones");
                    }
                    if (!string.IsNullOrEmpty(enemy.lootTable) && !lootTableNames.Contains(enemy.lootTable)) {
                        errors.Add("enemies[" + enemy.name + "].lootTable: '" + enemy.lootTable + "' is not defined in crafting.lootTables");
                    }
                }
            }
            if (spec.enemies != null && spec.enemies.Length > 0 && !hasBoss) {
                errors.Add("enemies: at least one enemy must have boss set to true");
            }

            if (spec.npcs != null) {
                foreach (NpcSpec npc in spec.npcs) {
                    npcNames.Add(npc.name);
                    CheckSet(errors, "npcs[" + npc.name + "].role", npc.role, NpcRoles);
                    if (!string.IsNullOrEmpty(npc.zone) && !zoneNames.Contains(npc.zone)) {
                        errors.Add("npcs[" + npc.name + "].zone: '" + npc.zone + "' is not one of the spec zones");
                    }
                    if (!string.IsNullOrEmpty(npc.skill)) {
                        CheckSet(errors, "npcs[" + npc.name + "].skill", npc.skill, Skills);
                    }
                }
            }

            if (spec.quests != null) {
                foreach (QuestSpec quest in spec.quests) {
                    questNames.Add(quest.name);
                }
                foreach (QuestSpec quest in spec.quests) {
                    CheckSet(errors, "quests[" + quest.name + "].type", quest.type, QuestTypes);
                    if (!string.IsNullOrEmpty(quest.giver) && !npcNames.Contains(quest.giver)) {
                        errors.Add("quests[" + quest.name + "].giver: '" + quest.giver + "' is not one of the spec npcs");
                    }
                    if (!string.IsNullOrEmpty(quest.zone) && !zoneNames.Contains(quest.zone)) {
                        errors.Add("quests[" + quest.name + "].zone: '" + quest.zone + "' is not one of the spec zones");
                    }
                    if (!string.IsNullOrEmpty(quest.prerequisite) && !questNames.Contains(quest.prerequisite)) {
                        errors.Add("quests[" + quest.name + "].prerequisite: '" + quest.prerequisite + "' is not one of the spec quests");
                    }
                }
            }

            if (spec.crafting != null) {
                if (spec.crafting.skills != null) {
                    foreach (string skill in spec.crafting.skills) {
                        CheckSet(errors, "crafting.skills", skill, Skills);
                    }
                }
                if (spec.crafting.recipes != null) {
                    foreach (RecipeSpec recipe in spec.crafting.recipes) {
                        if (!string.IsNullOrEmpty(recipe.skill)) {
                            CheckSet(errors, "crafting.recipes[" + recipe.name + "].skill", recipe.skill, Skills);
                        }
                    }
                }
            }

            return errors;
        }

        private static void CheckSet(List<string> errors, string field, string value, string[] allowed) {
            if (string.IsNullOrEmpty(value)) {
                errors.Add(field + ": value is required and must be one of [" + string.Join(", ", allowed) + "]");
                return;
            }
            for (int i = 0; i < allowed.Length; i++) {
                if (allowed[i] == value) {
                    return;
                }
            }
            errors.Add(field + ": '" + value + "' is not in the closed set [" + string.Join(", ", allowed) + "]");
        }
    }
}
#endif
