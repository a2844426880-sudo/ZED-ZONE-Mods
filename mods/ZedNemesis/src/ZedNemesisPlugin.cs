using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

[assembly: System.Reflection.AssemblyVersion("0.8.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.8.0.0")]

namespace ZedNemesis
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public class ZedNemesisPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.nemesis";
        public const string MOD_NAME = "Wasteland Nemesis (反机甲多阵营强敌军团与专属基地)";
        public const string MOD_VERSION = "0.8.0";

        internal static ManualLogSource LogSource;
        internal static string ModDirectory;

        internal static ConfigEntry<bool> CfgEnableCitadelBases;
        internal static ConfigEntry<int> CfgIronOutpostCount;
        internal static ConfigEntry<bool> CfgEnableBaseRoadAutoLink;
        internal static ConfigEntry<bool> CfgEnableTacticalSandbagCover;
        internal static ConfigEntry<bool> CfgEnableExplosiveFuelBarrels;
        internal static ConfigEntry<bool> CfgEnable3DSearchlightTower;
        internal static ConfigEntry<bool> CfgEnableSearchlightRealLight2D;
        internal static ConfigEntry<bool> CfgEnableIronOrderWantedSystem;
        internal static ConfigEntry<bool> CfgEnableLivingFactionEcology;
        internal static ConfigEntry<bool> CfgEnableRaiderBaseRaids;
        internal static ConfigEntry<int> CfgMinRaiderRaidDay;
        internal static ConfigEntry<float> CfgRaiderRaidStartChance;
        internal static ConfigEntry<float> CfgRaiderRaidChanceStep;
        internal static ConfigEntry<int> CfgRaiderBaseSuppressDays;
        internal static ConfigEntry<bool> CfgEnableWildEncounters;
        internal static ConfigEntry<int> CfgMinWildSpawnDay;
        internal static ConfigEntry<bool> CfgEnableWildFactionSkirmish;
        internal static ConfigEntry<float> CfgHumanCorpseGearDurabilityScale;
        internal static ConfigEntry<bool> CfgShowFactionBadge;
        internal static ConfigEntry<bool> CfgEnableNpcStatusBubbles;
        internal static ConfigEntry<float> CfgGlobalHpScale;
        internal static ConfigEntry<float> CfgGlobalDamageScale;
        internal static ConfigEntry<float> CfgGlobalVisualScale;
        internal static ConfigEntry<bool> CfgRebalanceVanillaHumanCombat;
        internal static ConfigEntry<float> CfgVanillaHumanHpMultiplier;
        internal static ConfigEntry<float> CfgVanillaHumanDamageMultiplier;

        private Harmony _harmony;

        public override void Load()
        {
            LogSource = Log;
            ModDirectory = Path.GetDirectoryName(typeof(ZedNemesisPlugin).Assembly.Location);

            CfgEnableCitadelBases = Config.Bind("Citadel", "EnableCitadelBases", true,
                "开启钢铁秩序随机建筑群基地（一岛 1x1 前哨、二岛唯一 2x2 铁幕总司令部园区、夜间探照灯与供电站反制，默认 true）。");
            CfgIronOutpostCount = Config.Bind("Citadel", "IronOutpostCount", 3,
                "一岛每局规划生成的钢铁秩序 1x1 军事前哨数量（1~4，默认 3；二岛恒定唯一 1 座 2x2 司令部）。");
            CfgEnableBaseRoadAutoLink = Config.Bind("Citadel", "EnableBaseRoadAutoLink", true,
                "未安装 ZedRoadFix 时启用独立接路兜底：自动把钢铁秩序基地大门边界大道接进原版公路网（已装 ZedRoadFix 时自动协同）。");
            CfgEnableTacticalSandbagCover = Config.Bind("Citadel", "EnableTacticalSandbagCover", true,
                "启用基地战术沙袋掩体物理：贴近(<=2.45m)开火穿射、远程开火格挡保护后方、分口径增伤及炸弹摧毁。");
            CfgEnableExplosiveFuelBarrels = Config.Bind("Citadel", "EnableExplosiveFuelBarrels", true,
                "启用军用燃料油桶可击毁与半血喷火、邻近连锁爆炸机制。");
            CfgEnable3DSearchlightTower = Config.Bind("Citadel", "Enable3DSearchlightTower", true,
                "启用基地 3D 实时旋转高架探照灯哨塔模型（灯头随扫描角度 360° 实时转向+俯仰、被毁后呈现 3D 塌陷废墟）。");
            CfgEnableSearchlightRealLight2D = Config.Bind("Citadel", "EnableSearchlightRealLight2D", true,
                "为 3D 探照灯塔在夜间附加真实 URP 2D 聚光灯照明光束（随灯口同步转动照亮地面与障碍物）。");
            CfgEnableIronOrderWantedSystem = Config.Bind("Diplomacy", "EnableIronOrderWantedSystem", true,
                "开启钢铁秩序中立外交、方案A围墙基地闯入警告与 GTA 1~5星通缉/消星追捕系统（默认 true）。");
            CfgEnableLivingFactionEcology = Config.Bind("Diplomacy", "EnableLivingFactionEcology", true,
                "开启三阵营活态生态：钢铁秩序城区清尸与军官交易、黑曜雇佣兵对峙警告、疯狗强盗联盟与街头冲突（默认 true）。");
            CfgEnableRaiderBaseRaids = Config.Bind("Diplomacy", "EnableRaiderBaseRaids", true,
                "开启疯狗掠夺者周期性基地外围抄家突袭（仅在第 6 天后且严禁刷在玩家建筑内部，默认 true）。");
            CfgMinRaiderRaidDay = Config.Bind("Diplomacy", "MinRaiderRaidDay", 6,
                "疯狗掠夺者开始对玩家基地外围发动袭击的最低生存天数（默认第 6 天）。");
            CfgRaiderRaidStartChance = Config.Bind("Diplomacy", "RaiderRaidStartChance", 0.12f,
                "疯狗掠夺者抄家初始触发概率（0.05~0.80，默认 0.12 即 12%；每次检测未刷出将逐步递增）。");
            CfgRaiderRaidChanceStep = Config.Bind("Diplomacy", "RaiderRaidChanceStep", 0.10f,
                "疯狗抄家每次检测未触发后，下一次检查递增的概率步长（0.02~0.35，默认 0.10 即 +10%，封顶 95%）。");
            CfgRaiderBaseSuppressDays = Config.Bind("Diplomacy", "RaiderBaseSuppressDays", 5,
                "清剿疯狗基地后暂停抄家与野外疯狗刷新的压制天数（1~30，默认 5 天，基地复活后恢复）。");
            CfgEnableWildEncounters = Config.Bind("Gameplay", "EnableWildEncounters", false,
                "是否开启强敌野外/据点自动刷新（默认 false 纯手动/生存配置，正式版由生态逻辑控制）。");
            CfgMinWildSpawnDay = Config.Bind("Gameplay", "MinWildSpawnDay", 5,
                "低危/中危野外区域开始刷新强敌小队的最低生存天数（默认第 5 天起，前 4 天新手期禁刷）。");
            CfgEnableWildFactionSkirmish = Config.Bind("Gameplay", "EnableWildFactionSkirmish", false,
                "开启自动刷新后，野外高危地区及后期是否有几率触发多股势力遭遇混战（默认 false）。");
            CfgHumanCorpseGearDurabilityScale = Config.Bind("Balance", "HumanCorpseGearDurabilityScale", 0.50f,
                "精英人类敌人战死尸体装备的基础战损耐久比例（0.25~0.85，默认 0.50）。");
            CfgShowFactionBadge = Config.Bind("UI", "ShowFactionBadge", false,
                "是否保留旧版头顶小圆点（默认 false，现已全面改用原版三角标与头顶气泡对话显示状态）。");
            CfgEnableNpcStatusBubbles = Config.Bind("UI", "EnableNpcStatusBubbles", true,
                "是否使用游戏原版头顶气泡聊天框显示各阵营实时状态台词（带严格防刷屏冷却，默认 true）。");
            CfgGlobalHpScale = Config.Bind("Balance", "GlobalHpScale", 1.0f,
                "全员反机甲强敌生命附加倍率（默认 1.0；模组已按在线人数自动缩放：1人 38%、2人 69%、3人 100%、4人及以上每人 +30%，本配置项在其基础上相乘）。");
            CfgGlobalDamageScale = Config.Bind("Balance", "GlobalDamageScale", 1.0f,
                "全员反机甲强敌攻击伤害倍率（默认 1.0）。");
            CfgGlobalVisualScale = Config.Bind("Balance", "GlobalVisualScale", 1.0f,
                "全员反机甲强敌整体视觉体型倍率（默认 1.0）。");
            CfgRebalanceVanillaHumanCombat = Config.Bind("Balance", "RebalanceVanillaHumanCombat", true,
                "开启后同步改善原版敌对人类（强盗/掠夺者等）的「高攻低防」互秒问题：提升耐打度并压低对玩家秒杀爆发（不影响友军）。");
            CfgVanillaHumanHpMultiplier = Config.Bind("Balance", "VanillaHumanHpMultiplier", 2.2f,
                "原版敌对人类有效耐打倍率（默认 2.2，明显脆于钢铁秩序等精锐正规军，又避免手枪一发秒杀）。");
            CfgVanillaHumanDamageMultiplier = Config.Bind("Balance", "VanillaHumanDamageMultiplier", 0.45f,
                "原版敌对人类子弹命中步行玩家时的伤害缩放倍率（默认 0.45，配合连击保护窗防止瞬秒）。");

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<NemesisAcidPool>();
                ClassInjector.RegisterTypeInIl2Cpp<NemesisKamikazeDrone>();
                ClassInjector.RegisterTypeInIl2Cpp<NemesisUnitController>();
                ClassInjector.RegisterTypeInIl2Cpp<NemesisHumanUnit>();
                ClassInjector.RegisterTypeInIl2Cpp<NemesisZoneAnchor>();
                ClassInjector.RegisterTypeInIl2Cpp<NemesisCitadelRuntime>();
                ClassInjector.RegisterTypeInIl2Cpp<NemesisManager>();
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedNemesis] IL2CPP 类型注册提示: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                _harmony.PatchAll(typeof(NemesisPatches));
                LogSource.LogInfo("[ZedNemesis] Harmony 补丁注入成功！");
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedNemesis] Harmony 补丁注入失败: " + ex);
            }

            try
            {
                var mgrGo = new GameObject("ZedNemesisManager");
                mgrGo.hideFlags = HideFlags.HideAndDontSave;
                mgrGo.AddComponent<NemesisManager>();
                mgrGo.AddComponent<NemesisCitadelRuntime>();
                LogSource.LogInfo($"[ZedNemesis] v{MOD_VERSION} 加载完成！铁幕基地、三阵营生态与强敌系统已就绪。");
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedNemesis] 挂载管理组件失败: " + ex);
            }
        }
    }

    public static class NemesisPatches
    {
        [ThreadStatic]
        private static int _pendingArmorPen;

        private static bool _arsenalApBridgeResolved;
        private static Func<int> _getArsenalEffectiveAp;

        private static int ResolveEffectiveArmorPen(int rawArmorPen)
        {
            if (!_arsenalApBridgeResolved)
            {
                _arsenalApBridgeResolved = true;
                try
                {
                    var asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var asm = asms[i];
                        if (asm == null) continue;
                        try
                        {
                            var tp = asm.GetType("ZedArsenal.ArsenalArmorSystem", false);
                            if (tp == null) continue;
                            var mi = tp.GetMethod(
                                "GetActiveBulletEffectiveAp",
                                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                                null,
                                Type.EmptyTypes,
                                null);
                            if (mi != null && mi.ReturnType == typeof(int))
                            {
                                _getArsenalEffectiveAp = (Func<int>)Delegate.CreateDelegate(typeof(Func<int>), mi);
                                break;
                            }
                        }
                        catch { }
                    }
                }
                catch { }
            }

            if (_getArsenalEffectiveAp != null)
            {
                try
                {
                    int capped = _getArsenalEffectiveAp();
                    if (capped >= 0) return Math.Min(rawArmorPen, capped);
                }
                catch { }
            }
            return rawArmorPen;
        }

        [ThreadStatic]
        private static IntPtr _scaledOnHitTargetPtr;

        [ThreadStatic]
        internal static bool SuppressNuclearMutationOnSpawn;

        [ThreadStatic]
        internal static bool SuppressVanillaNpcBlockOnSpawn;

        [ThreadStatic]
        private static float _playerHpBeforeBullet;

        [ThreadStatic]
        private static IntPtr _bulletPlayerPtr;

        [ThreadStatic]
        private static bool _bulletScaledFlag;

        [ThreadStatic]
        private static float _bulletOrigRealDmg;

        private static float _lastPlayerMeleeTime = -99f;

        [ThreadStatic]
        private static float _bulletOrigBaseDmg;

        private static bool IsNemesisZombie(BasicCharacterController ch)
        {
            if (ch == null) return false;
            if (NemesisUnitController.TryGet(ch, out _)) return true;
            return ch.characterData != null && NemesisCatalog.IsNemesisName(ch.characterData.characterName);
        }

        private static bool IsNemesisHumanAgent(GOAPAgent agent)
        {
            if (agent == null) return false;
            var hum = agent.humanCharacter;
            if (hum != null)
            {
                if (NemesisHumanUnit.TryGet(hum, out _)) return true;
                if (hum.characterData != null && NemesisCatalog.IsNemesisName(hum.characterData.characterName)) return true;
            }
            var nd = agent.npcData;
            if (nd != null)
            {
                if (NemesisCatalog.IsNemesisNpcGuid(nd.npcGUID)) return true;
                if (nd.characterData != null && NemesisCatalog.IsNemesisName(nd.characterData.characterName)) return true;
            }
            return false;
        }

        // =====================================================================
        // Block Vanilla Nuclear/Tentacle Acid-Spit Mutation on Nemesis Hosts
        // =====================================================================
        [HarmonyPatch(typeof(NuclearMutation), nameof(NuclearMutation.SubstituteNuke))]
        [HarmonyPrefix]
        public static bool OnSubstituteNukePrefix(MonsterAttr __0, ref MonsterAttr __result)
        {
            if (SuppressNuclearMutationOnSpawn)
            {
                __result = __0;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(NuclearMutation), nameof(NuclearMutation.RollOnSpawn))]
        [HarmonyPrefix]
        public static bool OnRollNukeOnSpawnPrefix(BasicCharacterController __0)
        {
            return !(SuppressNuclearMutationOnSpawn || IsNemesisZombie(__0));
        }

        [HarmonyPatch(typeof(NuclearMutation), nameof(NuclearMutation.ApplyIfFlagged))]
        [HarmonyPrefix]
        public static bool OnApplyNukeIfFlaggedPrefix(BasicCharacterController __0)
        {
            return !(SuppressNuclearMutationOnSpawn || IsNemesisZombie(__0));
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.CanMutationVomit))]
        [HarmonyPrefix]
        public static bool OnCanMutationVomitPrefix(ZombieController __instance, ref bool __result)
        {
            if (NemesisUnitController.TryGet(__instance, out _))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.MutationVomitAttack))]
        [HarmonyPrefix]
        public static bool OnMutationVomitAttackPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.MutationDashAttack))]
        [HarmonyPrefix]
        public static bool OnMutationDashAttackPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController_TentacleLongRange), nameof(ZombieController_TentacleLongRange.Update))]
        [HarmonyPrefix]
        public static bool OnTentacleUpdatePrefix(ZombieController_TentacleLongRange __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController_TentacleLongRange), nameof(ZombieController_TentacleLongRange.VomitAttackExecute))]
        [HarmonyPrefix]
        public static bool OnTentacleVomitExecutePrefix(ZombieController_TentacleLongRange __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController_TentacleLongRange), nameof(ZombieController_TentacleLongRange.TentacleAttack))]
        [HarmonyPrefix]
        public static bool OnTentacleAttackPrefix(ZombieController_TentacleLongRange __instance, ref bool __result)
        {
            if (NemesisUnitController.TryGet(__instance, out _))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.Init))]
        [HarmonyPostfix]
        public static void OnZombieInitPostfix(ZombieController __instance)
        {
            if (__instance == null || __instance.characterData == null) return;
            if (NemesisUnitController.TryGet(__instance, out var existingCtrl))
            {
                existingCtrl.ReapplyPostInitState();
                return;
            }
            if (NemesisCatalog.TryParseNemesisId(__instance.characterData.characterName, out string eid))
            {
                if (NemesisCatalog.ById.TryGetValue(eid, out var def) &&
                    !def.IsHuman &&
                    NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory))
                {
                    var ctrl = __instance.gameObject.GetComponent<NemesisUnitController>() ??
                               __instance.gameObject.AddComponent<NemesisUnitController>();
                    ctrl.Bind(__instance, def, NemesisManager.ComputeEffectiveEnemyHpScale(), ZedNemesisPlugin.CfgGlobalDamageScale.Value);
                }
            }
        }

        // =====================================================================
        // Multi-Faction Camp Hostility & Friendly-Fire Prevention Patches
        // =====================================================================
        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.IsSameSideForDamage))]
        [HarmonyPostfix]
        public static void OnIsSameSideForDamagePostfix(BasicCharacterController __0, BasicCharacterController __1, ref bool __result)
        {
            if (__0 == null || __1 == null) return;
            NemesisFactionDiplomacy.ComputeIsSameSideForDamage(__0, __1, ref __result);
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.IsPlayerSideCharacter))]
        [HarmonyPostfix]
        public static void OnIsPlayerSideCharacterPostfix(BasicCharacterController __0, ref bool __result)
        {
            if (__0 == null || !__result) return;
            if (NemesisHumanUnit.TryGet(__0, out _) || NemesisUnitController.TryGet(__0, out _))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(CharacterData), nameof(CharacterData.IsHostileCamp))]
        [HarmonyPostfix]
        public static void OnCharacterDataIsHostileCampPostfix(int __0, ref bool __result)
        {
            if (__0 == NemesisCatalog.CampMadDogRaiders)
            {
                __result = true;
                return;
            }
            if (__0 == NemesisCatalog.CampIronOrder)
            {
                __result = NemesisFactionDiplomacy.WantedStars > 0;
                return;
            }
            if (__0 == NemesisCatalog.CampObsidianMercs)
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(CombatDrone), nameof(CombatDrone.AcquireTarget), new Type[0])]
        [HarmonyPostfix]
        public static void OnCombatDroneAcquireTargetPostfix(CombatDrone __instance)
        {
            if (__instance == null) return;
            var tgt = __instance.target;
            if (tgt == null || tgt.characterData == null) return;
            int camp = tgt.characterData.camp;
            if ((camp == NemesisCatalog.CampIronOrder || camp == NemesisCatalog.CampObsidianMercs) &&
                !NemesisFactionDiplomacy.IsCharacterDataHostileToPlayer(tgt.characterData))
            {
                __instance.target = null;
            }
        }

        [HarmonyPatch(typeof(CharacterFactionMarker), nameof(CharacterFactionMarker.Classify), new Type[0])]
        [HarmonyPostfix]
        public static void OnCharacterFactionMarkerClassifyPostfix(CharacterFactionMarker __instance, ref CharacterFactionMarker.Kind __result)
        {
            if (__instance == null || __instance.m_isPlayerMarker) return;
            var ch = __instance.m_character;
            if (ch != null && NemesisFactionDiplomacy.TryResolveFactionMarkerKind(ch, out var kind))
            {
                __result = kind;
            }
        }

        [HarmonyPatch(typeof(CharacterFactionMarker), nameof(CharacterFactionMarker.LateUpdate), new Type[0])]
        [HarmonyPostfix]
        public static void OnCharacterFactionMarkerLateUpdatePostfix(CharacterFactionMarker __instance)
        {
            if (__instance == null || __instance.m_isPlayerMarker) return;
            var ch = __instance.m_character;
            if (ch == null) return;
            if (!NemesisFactionDiplomacy.TryResolveFactionMarkerKind(ch, out var desired)) return;

            if (__instance.m_kind != desired || __instance.m_appliedKind != desired)
            {
                __instance.m_kind = desired;
                __instance.m_appliedKind = desired;
                try
                {
                    var sr = __instance.m_sr;
                    if (sr != null)
                    {
                        sr.color = desired == CharacterFactionMarker.Kind.Hostile
                            ? CharacterFactionMarker.colHostile
                            : CharacterFactionMarker.colNeutral;
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(GOAPAgent_Survivor), nameof(GOAPAgent_Survivor.InitSpawnEquipment))]
        [HarmonyPrefix]
        public static bool OnInitSpawnEquipmentPrefix(CharacterData __0)
        {
            if (__0 != null && NemesisCatalog.IsNemesisName(__0.characterName))
            {
                return false;
            }
            return true;
        }

        private static bool IsNemesisHumanCharacter(BasicCharacterController ch)
        {
            if (ch == null) return false;
            if (NemesisHumanUnit.TryGet(ch, out _)) return true;
            var cd = ch.characterData;
            return cd != null && (NemesisCatalog.IsNemesisName(cd.characterName) || NemesisCatalog.IsNemesisCustomCamp(cd.camp));
        }

        [HarmonyPatch(typeof(CharacterAidManager), nameof(CharacterAidManager.TryBeginDowned))]
        [HarmonyPrefix]
        public static bool OnTryBeginDownedPrefix(HumanCharacterController __0, ref bool __result)
        {
            if (IsNemesisHumanCharacter(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterAidManager), nameof(CharacterAidManager.CanEnterDowned), new[] { typeof(HumanCharacterController) })]
        [HarmonyPrefix]
        public static bool OnCanEnterDownedPrefix(HumanCharacterController __0, ref bool __result)
        {
            if (IsNemesisHumanCharacter(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterAidManager), nameof(CharacterAidManager.CanRescue), new[] { typeof(BasicCharacterController), typeof(HumanCharacterController) })]
        [HarmonyPostfix]
        public static void OnCanRescuePostfix(BasicCharacterController __0, HumanCharacterController __1, ref bool __result)
        {
            if (!__result) return;
            // Never allow ANYONE to rescue mod enemies (including rival Iron Order rescuing downed Mercs!)
            if (IsNemesisHumanCharacter(__1))
            {
                __result = false;
                return;
            }
            // Only peaceful 0-star Iron Order may rescue friendly humans (player / neutral survivors)
            if (IsNemesisHumanCharacter(__0))
            {
                int rescuerCamp = __0.characterData != null ? __0.characterData.camp : 0;
                if (rescuerCamp != NemesisCatalog.CampIronOrder || !NemesisFactionDiplomacy.IsPlayerFriendlyToIronOrder(null))
                {
                    __result = false;
                }
            }
        }

        [HarmonyPatch(typeof(GOAPGoal_WarningHumanEnemy), nameof(GOAPGoal_WarningHumanEnemy.IsValid), new[] { typeof(GOAPAgent) })]
        [HarmonyPrefix]
        public static bool OnWarningHumanEnemyIsValidPrefix(GOAPAgent __0, ref bool __result)
        {
            if (IsNemesisHumanAgent(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GOAPAction_EquipRangedWeapon), nameof(GOAPAction_EquipRangedWeapon.Execute), new[] { typeof(GOAPAgent) })]
        [HarmonyPrefix]
        public static bool OnEquipRangedWeaponExecutePrefix(GOAPAgent __0, ref bool __result)
        {
            if (__0 != null && __0.humanCharacter != null &&
                NemesisHumanUnit.TryGet(__0.humanCharacter, out var hu) && hu.ShouldStayHolstered())
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GOAPAction_EquipMeleeWeapon), nameof(GOAPAction_EquipMeleeWeapon.Execute), new[] { typeof(GOAPAgent) })]
        [HarmonyPrefix]
        public static bool OnEquipMeleeWeaponExecutePrefix(GOAPAgent __0, ref bool __result)
        {
            if (__0 != null && __0.humanCharacter != null &&
                NemesisHumanUnit.TryGet(__0.humanCharacter, out var hu) && hu.ShouldStayHolstered())
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.PullOutWeapon), new Type[0])]
        [HarmonyPrefix]
        public static bool OnPullOutWeaponPrefix(HumanCharacterController __instance)
        {
            if (NemesisHumanUnit.TryGet(__instance, out var hu))
            {
                if (hu.ShouldStayHolstered())
                {
                    return false;
                }
                bool alreadyDrawn = !__instance.holsterWeapon && !__instance.hosterRangedWeapon &&
                    ((__instance.rangedWeapon != null && __instance.rangedWeapon.gameObject != null && __instance.rangedWeapon.gameObject.activeInHierarchy) ||
                     (__instance.meleeWeapon != null && __instance.meleeWeapon.gameObject != null && __instance.meleeWeapon.gameObject.activeInHierarchy));
                if (hu.ShouldThrottlePullOutWeapon(alreadyDrawn))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool ShouldAllowSetThreat(GOAPAgent agent, BasicCharacterController target)
        {
            if (agent == null || target == null) return true;
            return NemesisFactionDiplomacy.ShouldAllowGoapThreat(agent, target);
        }

        private static bool HandleSetThreatPrefix(GOAPAgent agent, BasicCharacterController target, ref GOAPAgent.ThreatData result)
        {
            if (agent == null || target == null || target.deadFlag)
            {
                result = null;
                return false;
            }
            if (!ShouldAllowSetThreat(agent, target))
            {
                result = null;
                return false;
            }
            try
            {
                var dic = agent.threatDataDic;
                if (dic != null && dic.TryGetValue(target, out var existing))
                {
                    if (existing != null)
                    {
                        existing.position = target.transform.position;
                        existing.zLevel = target.standVz;
                        existing.memoryExpirationTimeFlag = Mathf.Max(existing.memoryExpirationTimeFlag, Time.time + 12f);
                        result = existing;
                        return false;
                    }
                    dic.Remove(target);
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(GOAPAgent), nameof(GOAPAgent.SetThreatData))]
        [HarmonyPrefix]
        public static bool OnGoapSetThreatPrefix(GOAPAgent __instance, BasicCharacterController __0, ref GOAPAgent.ThreatData __result)
        {
            return HandleSetThreatPrefix(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(GOAPAgent_Survivor), nameof(GOAPAgent_Survivor.SetThreatData))]
        [HarmonyPrefix]
        public static bool OnSurvivorSetThreatPrefix(GOAPAgent_Survivor __instance, BasicCharacterController __0, ref GOAPAgent.ThreatData __result)
        {
            return HandleSetThreatPrefix(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(GOAPAgent_Looter), nameof(GOAPAgent_Looter.SetThreatData))]
        [HarmonyPrefix]
        public static bool OnLooterSetThreatPrefix(GOAPAgent_Looter __instance, BasicCharacterController __0, ref GOAPAgent.ThreatData __result)
        {
            return HandleSetThreatPrefix(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(GOAPAgent), nameof(GOAPAgent.ReceiveThreatData), new[] { typeof(GOAPAgent.ThreatData) })]
        [HarmonyPrefix]
        public static bool OnReceiveThreatDataPrefix(GOAPAgent __instance, GOAPAgent.ThreatData __0)
        {
            if (__instance == null || __0 == null || __0.character == null) return true;
            return ShouldAllowSetThreat(__instance, __0.character);
        }

        [HarmonyPatch(typeof(GOAPAgent), nameof(GOAPAgent.isBanditAgent), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetIsBanditAgentPostfix(GOAPAgent __instance, ref bool __result)
        {
            if (!__result || __instance == null) return;
            CharacterData cd = __instance.humanCharacter != null
                ? __instance.humanCharacter.characterData
                : __instance.npcData?.characterData;
            if (cd != null && (cd.camp == NemesisCatalog.CampIronOrder || cd.camp == NemesisCatalog.CampObsidianMercs))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(GOAPAgent_Looter), nameof(GOAPAgent_Looter.InitLooterItems))]
        [HarmonyPrefix]
        public static bool OnLooterInitItemsPrefix(GOAPAgent_Looter __instance)
        {
            return !IsNemesisHumanAgent(__instance);
        }

        [HarmonyPatch(typeof(GOAPAgent_Looter), nameof(GOAPAgent_Looter.EquipRandomRifle))]
        [HarmonyPrefix]
        public static bool OnLooterEquipRiflePrefix(GOAPAgent_Looter __instance)
        {
            return !IsNemesisHumanAgent(__instance);
        }

        [HarmonyPatch(typeof(GOAPAgent_Looter), nameof(GOAPAgent_Looter.EquipRandomPistol))]
        [HarmonyPrefix]
        public static bool OnLooterEquipPistolPrefix(GOAPAgent_Looter __instance)
        {
            return !IsNemesisHumanAgent(__instance);
        }

        [HarmonyPatch(typeof(GOAPAgent_Looter), nameof(GOAPAgent_Looter.RandomBanditClothes))]
        [HarmonyPrefix]
        public static bool OnLooterRandomClothesPrefix(CharacterData __0)
        {
            return !(__0 != null && NemesisCatalog.IsNemesisName(__0.characterName));
        }

        // Prevent NPC underbarrel / flashlight Light2D without sorting layers from crashing URP Render2DLightingPass
        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.LightOnAndOff))]
        [HarmonyPrefix]
        public static bool OnHumanLightOnAndOffPrefix(HumanCharacterController __instance)
        {
            return !NemesisHumanUnit.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.TurnOnLight))]
        [HarmonyPrefix]
        public static bool OnHumanTurnOnLightPrefix(HumanCharacterController __instance)
        {
            return !NemesisHumanUnit.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.UpdateHandFlashLightAim))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Last)]
        public static void OnHumanUpdateHandFlashLightAimLastPostfix(HumanCharacterController __instance)
        {
            if (__instance == null) return;
            if (NemesisHumanUnit.TryGet(__instance, out _))
            {
                NemesisHumanUnit.SanitizeNpcLights(__instance);
                return;
            }
            if (__instance.rangedWeapon != null)
            {
                try
                {
                    var x400 = __instance.rangedWeapon.transform.Find("ZedArsenal_X400Light");
                    if (x400 != null && x400.gameObject.activeSelf)
                    {
                        var l2d = x400.GetComponent<Light2D>();
                        NemesisHumanUnit.EnsureValidLight2DSortingLayers(l2d);
                    }
                }
                catch { }
            }
        }

        // =====================================================================
        // Bullet Impact HP Sync for On-Foot Armor & Anti-Mech Hull Damage
        // =====================================================================
        private static void RestoreScaledBulletDamage(BasicBullet bullet)
        {
            if (_bulletScaledFlag && bullet != null)
            {
                try
                {
                    bullet.bulletDamage = _bulletOrigBaseDmg;
                }
                catch { }
            }
            _bulletScaledFlag = false;
            _bulletOrigRealDmg = 0f;
            _bulletOrigBaseDmg = 0f;
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitCharacter))]
        [HarmonyPrefix]
        public static void OnBasicBulletHitCharacterPrefix(BasicBullet __instance, RaycastHit2D __0)
        {
            _bulletPlayerPtr = IntPtr.Zero;
            _playerHpBeforeBullet = 0f;
            _bulletScaledFlag = false;
            _bulletOrigRealDmg = 0f;
            _bulletOrigBaseDmg = 0f;
            if (__instance == null || __instance.netVisualOnly || __0.collider == null) return;

            var shooter = __instance.fireCharacter;
            if (shooter == null) return;

            var player = GameController.instance?.playerCharacter;
            if (player == null || player.deadFlag) return;

            var victim = __0.collider.GetComponentInParent<BasicCharacterController>();
            if (victim == null)
            {
                var bp = __0.collider.GetComponent<CharacterBodyPart>();
                if (bp != null) victim = bp.character;
            }
            if (victim == null) return;

            if (shooter.Pointer == player.Pointer && victim.Pointer != player.Pointer)
            {
                NemesisFactionDiplomacy.MarkIronUnitDamagedByPlayer(victim);
                return;
            }

            if (player.isDriving || victim.Pointer != player.Pointer) return;

            float origReal = 0f;
            float origBase = 0f;
            try
            {
                origReal = __instance.realDamage;
                origBase = __instance.bulletDamage;
            }
            catch { }

            if (NemesisHumanUnit.TryGet(shooter, out var unit))
            {
                _bulletPlayerPtr = player.Pointer;
                _playerHpBeforeBullet = player.hp;
                _bulletOrigRealDmg = origReal;
                _bulletOrigBaseDmg = origBase;
                _bulletScaledFlag = true;
                float scaleMul = Mathf.Clamp(0.34f * unit.DamageScale, 0.08f, 1.50f);
                try
                {
                    __instance.bulletDamage = origBase * scaleMul;
                }
                catch { }
            }
            else if (ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat != null &&
                     ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat.Value &&
                     NemesisCombatEffects.IsVanillaHostileHuman(shooter))
            {
                _bulletOrigRealDmg = origReal;
                _bulletOrigBaseDmg = origBase;
                _bulletScaledFlag = true;
                float scaleMul = NemesisCombatEffects.ComputeVanillaHostileBulletScale();
                try
                {
                    __instance.bulletDamage = origBase * scaleMul;
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitCharacter))]
        [HarmonyPostfix]
        public static void OnBasicBulletHitCharacterPostfix(BasicBullet __instance, RaycastHit2D __0, bool __result)
        {
            float savedOrigReal = _bulletOrigRealDmg;
            try
            {
                RestoreScaledBulletDamage(__instance);
                if (__instance != null && !__instance.netVisualOnly)
                {
                    var shooter = __instance.fireCharacter;
                    var player = GameController.instance?.playerCharacter;
                    if (_bulletPlayerPtr != IntPtr.Zero &&
                        player != null && player.Pointer == _bulletPlayerPtr && !player.deadFlag &&
                        shooter != null && NemesisHumanUnit.TryGet(shooter, out var unit))
                    {
                        NemesisCombatEffects.OnNemesisBulletHitPlayer(
                            __instance, unit, shooter, player, _playerHpBeforeBullet, savedOrigReal, __0.point, __result);
                    }
                    else if (player != null && shooter != null && shooter.Pointer == player.Pointer && __0.collider != null)
                    {
                        var victim = __0.collider.GetComponentInParent<BasicCharacterController>();
                        if (victim == null)
                        {
                            var bp = __0.collider.GetComponent<CharacterBodyPart>();
                            if (bp != null) victim = bp.character;
                        }
                        if (victim != null && victim.Pointer != player.Pointer)
                        {
                            float dealt = Mathf.Max(savedOrigReal, __instance.realDamage);
                            if (dealt <= 0.1f) dealt = Mathf.Max(20f, __instance.bulletDamage);
                            if (NemesisHumanUnit.TryGet(victim, out var victimUnit))
                            {
                                NemesisFactionDiplomacy.ReportPlayerHitOnNemesisHuman(victimUnit, shooter, dealt);
                            }
                            else if (NemesisUnitController.TryGet(victim, out var victimMut) &&
                                     victimMut.GetDef()?.Kind == NemesisKind.IronWarHound)
                            {
                                NemesisFactionDiplomacy.ReportPlayerHitOnIronWarHound(victimMut, shooter, dealt);
                            }
                        }
                    }
                }
            }
            finally
            {
                _bulletPlayerPtr = IntPtr.Zero;
                _playerHpBeforeBullet = 0f;
            }
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitCharacter))]
        [HarmonyFinalizer]
        public static void OnBasicBulletHitCharacterFinalizer(BasicBullet __instance)
        {
            RestoreScaledBulletDamage(__instance);
            _bulletPlayerPtr = IntPtr.Zero;
            _playerHpBeforeBullet = 0f;
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitVehicle))]
        [HarmonyPostfix]
        public static void OnBasicBulletHitVehiclePostfix(BasicBullet __instance, RaycastHit2D __0)
        {
            if (__instance == null || __0.collider == null) return;
            var shooter = __instance.fireCharacter;
            if (shooter == null || !NemesisHumanUnit.TryGet(shooter, out var unit)) return;

            var veh = __0.collider.GetComponentInParent<BasicVehicle>();
            if (veh != null)
            {
                NemesisCombatEffects.OnNemesisBulletHitVehicle(__instance, unit, shooter, veh, __0.point);
            }
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.UpdateAnimation))]
        [HarmonyPrefix]
        public static bool OnZombieUpdateAnimationPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.UpdateMoving))]
        [HarmonyPrefix]
        public static bool OnZombieUpdateMovingPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.UpdateHitAnimation))]
        [HarmonyPrefix]
        public static bool OnZombieUpdateHitAnimPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.UpdateColor))]
        [HarmonyPrefix]
        public static bool OnZombieUpdateColorPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.UpdateColor))]
        [HarmonyPrefix]
        public static bool OnCharacterUpdateColorPrefix(BasicCharacterController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.CreateDeadCharacterSprites), new[] { typeof(Vector2) })]
        [HarmonyPrefix]
        public static bool OnCreateDeadSpritesPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.CreateRagdoll), new[] { typeof(Vector2), typeof(Vector2) })]
        [HarmonyPrefix]
        public static bool OnCreateRagdollPrefix(ZombieController __instance, ref BasicRagdoll __result)
        {
            if (NemesisUnitController.TryGet(__instance, out _))
            {
                __result = null;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.TryDismemberOnHit))]
        [HarmonyPrefix]
        public static bool OnTryDismemberPrefix(ZombieController __instance)
        {
            return !NemesisUnitController.TryGet(__instance, out _);
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnDirectedHit))]
        [HarmonyPrefix]
        public static void OnDirectedHitPrefix(BasicCharacterController __instance, int armorPenetration)
        {
            bool tracked = NemesisUnitController.TryGet(__instance, out _) ||
                           NemesisHumanUnit.TryGet(__instance, out _) ||
                           NemesisCombatEffects.IsVanillaHostileHuman(__instance);
            _pendingArmorPen = tracked ? ResolveEffectiveArmorPen(armorPenetration) : 0;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.OnDirectedHit))]
        [HarmonyFinalizer]
        public static void OnDirectedHitFinalizer()
        {
            _pendingArmorPen = 0;
            _scaledOnHitTargetPtr = IntPtr.Zero;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHit))]
        [HarmonyPrefix]
        public static bool OnHumanHitPrefix(
            HumanCharacterController __instance,
            ref float __0,
            Vector2 __1,
            Vector2 __2,
            CharacterBodyPart __3,
            ref bool __result)
        {
            float partDmgFloat = (__3 != null && __3.damageFloat > 0.05f) ? __3.damageFloat : 1.0f;
            if (NemesisHumanUnit.TryGet(__instance, out var unit))
            {
                if (unit.IsDeadOrDying())
                {
                    __0 = 0f;
                    __result = false;
                    return false;
                }
                if (_scaledOnHitTargetPtr != __instance.Pointer)
                {
                    _scaledOnHitTargetPtr = __instance.Pointer;
                    float filtered = unit.FilterIncomingDamage(__0, __1, __2, _pendingArmorPen, partDmgFloat);
                    if (__3 != null && __3.defenseFloat > 1.01f && filtered > 0f)
                    {
                        // 精确抵消原版 HumanCharacterController.OnHit (+0x6D8) 的 m_damage /= bodyPart.defenseFloat 二次护甲除法，
                        // 确保天谴人类护甲承伤由 FilterIncomingDamage 单一权威结算，不与穿戴的高阶原版军甲双重叠减
                        filtered *= Mathf.Clamp(__3.defenseFloat, 1.0f, 3.0f);
                    }
                    __0 = filtered;
                }
            }
            else if (ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat != null &&
                     ZedNemesisPlugin.CfgRebalanceVanillaHumanCombat.Value &&
                     NemesisCombatEffects.IsVanillaHostileHuman(__instance))
            {
                if (_scaledOnHitTargetPtr != __instance.Pointer)
                {
                    _scaledOnHitTargetPtr = __instance.Pointer;
                    __0 = NemesisCombatEffects.FilterVanillaHostileHumanIncomingDamage(__instance, __0, _pendingArmorPen, partDmgFloat);
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHit))]
        [HarmonyFinalizer]
        public static void OnHumanHitFinalizer()
        {
            _scaledOnHitTargetPtr = IntPtr.Zero;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHitByCharacter))]
        [HarmonyPostfix]
        public static void OnHumanHitByCharacterPostfix(HumanCharacterController __instance, BasicCharacterController offenseCharacter)
        {
            if (NemesisHumanUnit.TryGet(__instance, out var unit) && offenseCharacter != null)
            {
                NemesisFactionDiplomacy.ReportPlayerHitOnNemesisHuman(unit, offenseCharacter, 25f);
                if (unit.Squad != null)
                {
                    NemesisSquadDirector.NotifySquadUnderFire(unit.Squad, offenseCharacter);
                }
            }
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.OnHit))]
        [HarmonyPrefix]
        public static bool OnZombieHitPrefix(
            ZombieController __instance,
            ref float m_damage,
            Vector2 hitPoint,
            Vector2 m_force,
            ref bool m_hitAnimationFlag)
        {
            if (NemesisUnitController.TryGet(__instance, out var unit))
            {
                if (unit.IsDeadOrDying())
                {
                    m_damage = 0f;
                    return false;
                }
                if (_scaledOnHitTargetPtr != __instance.Pointer)
                {
                    _scaledOnHitTargetPtr = __instance.Pointer;
                    m_damage = unit.FilterIncomingDamage(m_damage, hitPoint, m_force, _pendingArmorPen);
                    if (m_damage > 0.1f && unit.GetDef()?.Kind == NemesisKind.IronWarHound)
                    {
                        var player = GameController.instance?.playerCharacter;
                        if (player != null && !player.deadFlag &&
                            Time.time - _lastPlayerMeleeTime <= 0.45f &&
                            Vector2.Distance((Vector2)player.transform.position, (Vector2)__instance.transform.position) <= 3.8f)
                        {
                            NemesisFactionDiplomacy.ReportPlayerHitOnIronWarHound(unit, player, m_damage);
                        }
                    }
                }
                m_hitAnimationFlag = false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.OnHitByVehicle))]
        [HarmonyPrefix]
        public static bool OnZombieHitByVehiclePrefix(ZombieController __instance, ref float m_damage, Vector2 hitPoint, Vector2 m_force)
        {
            if (NemesisUnitController.TryGet(__instance, out var unit))
            {
                if (unit.IsDeadOrDying())
                {
                    m_damage = 0f;
                    return false;
                }
                _scaledOnHitTargetPtr = __instance.Pointer;
                m_damage = unit.FilterIncomingDamage(m_damage, hitPoint, m_force, 2);
                if (m_damage > 0.1f && unit.GetDef()?.Kind == NemesisKind.IronWarHound)
                {
                    var player = GameController.instance?.playerCharacter;
                    if (player != null && !player.deadFlag && player.isDriving && player.drivingVehicle != null &&
                        Vector2.Distance((Vector2)player.drivingVehicle.transform.position, (Vector2)__instance.transform.position) <= 6.5f)
                    {
                        NemesisFactionDiplomacy.ReportPlayerHitOnIronWarHound(unit, player, m_damage);
                    }
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.OnHitByVehicle))]
        [HarmonyFinalizer]
        public static void OnZombieHitByVehicleFinalizer()
        {
            _scaledOnHitTargetPtr = IntPtr.Zero;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.TryEnterKnockdown))]
        [HarmonyPrefix]
        public static bool OnTryEnterKnockdownPrefix(
            BasicCharacterController __instance,
            BasicCharacterController.KnockdownCause cause,
            float duration,
            ref bool __result)
        {
            if (NemesisUnitController.TryGet(__instance, out var unit))
            {
                unit.OnExternalKnockdownRequested(cause, duration);
                __result = false;
                return false;
            }
            if (NemesisHumanUnit.TryGet(__instance, out var hUnit))
            {
                hUnit.OnExternalKnockdownRequested(cause, duration);
                return true;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CharacterDead))]
        [HarmonyPrefix]
        public static bool OnHumanDeadPrefix(HumanCharacterController __instance, Vector2 hitPoint, Vector2 force)
        {
            if (__instance != null && __instance.isPlayer)
            {
                NemesisFactionDiplomacy.OnPlayerDiedDuringActiveRaid();
            }
            if (NemesisHumanUnit.TryGet(__instance, out var unit))
            {
                unit.OnBeforeVanillaDeath(hitPoint, force);
            }
            else if (__instance != null && !__instance.isPlayer)
            {
                NemesisFactionDiplomacy.NotifyWorldEntityKilled(__instance);
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.CharacterDead))]
        [HarmonyPostfix]
        public static void OnHumanDeadPostfix(HumanCharacterController __instance)
        {
            if (__instance == null || __instance.characterData == null) return;
            if (!NemesisCatalog.IsNemesisName(__instance.characterData.characterName)) return;

            try
            {
                var cols = Physics2D.OverlapCircleAll(__instance.transform.position, 2.4f);
                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var col = cols[i];
                        if (col == null) continue;
                        var clo = col.GetComponentInParent<CharacterLootObject>();
                        if (clo != null)
                        {
                            clo.saveCorpseFlag = false;
                        }
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ZombieController), nameof(ZombieController.CharacterDead))]
        [HarmonyPrefix]
        public static bool OnZombieDeadPrefix(ZombieController __instance, Vector2 hitPoint, Vector2 force)
        {
            NemesisFactionDiplomacy.NotifyWorldEntityKilled(__instance);
            if (NemesisUnitController.TryGet(__instance, out var unit))
            {
                unit.HandleDeathOnce(hitPoint, force);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicCharacterController), nameof(BasicCharacterController.CharacterDead))]
        [HarmonyPrefix]
        public static bool OnCharacterDeadPrefix(BasicCharacterController __instance, Vector2 hitPoint, Vector2 force)
        {
            NemesisFactionDiplomacy.NotifyWorldEntityKilled(__instance);
            if (NemesisUnitController.TryGet(__instance, out var unit))
            {
                unit.HandleDeathOnce(hitPoint, force);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.FixedUpdate))]
        [HarmonyPostfix]
        [HarmonyPriority(Priority.Low)]
        public static void OnVehicleFixedUpdateLowPostfix(BasicVehicle __instance)
        {
            if (__instance == null || __instance.m_rigidbody == null) return;
            float mult = NemesisManager.GetVehicleMoveMultiplier(__instance);
            if (mult < 0.999f)
            {
                __instance.m_rigidbody.velocity *= mult;
            }
        }

        // Iron Law 11: Block underlying uGUI clicks strictly when pointer is over the open F7 tactical panel or when TradeHall uGUI is open
        [HarmonyPatch(typeof(GraphicRaycaster), nameof(GraphicRaycaster.Raycast), new[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterPrefix(GraphicRaycaster __instance)
        {
            if (NemesisTradeHallUI.IsOpen)
            {
                return __instance != null && __instance.Pointer == NemesisTradeHallUI.RaycasterPtr;
            }
            return !NemesisManager.IsMouseOverVisibleModPanel();
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.RaycastAll), new[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnEventSystemRaycastAllPrefix(Il2CppSystem.Collections.Generic.List<RaycastResult> raycastResults)
        {
            if (!NemesisManager.IsMouseOverVisibleModPanel()) return true;
            if (raycastResults != null) raycastResults.Clear();
            return false;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObjectPostfix(ref bool __result)
        {
            if (!__result && NemesisManager.IsMouseOverVisibleModPanel())
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObjectIntPostfix(ref bool __result)
        {
            if (!__result && NemesisManager.IsMouseOverVisibleModPanel())
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(MouseController), nameof(MouseController.IsMouseOverUI))]
        [HarmonyPostfix]
        public static void OnMouseIsOverUIPostfix(ref bool __result)
        {
            if (!__result && NemesisManager.ShouldBlockWorldInput())
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenPostfix(ref bool __result)
        {
            if (!__result && (NemesisManager.IsPanelOpen || NemesisTradeHallUI.IsOpen))
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMousePostfix(ref bool __result)
        {
            if (__result && NemesisManager.ShouldBlockWorldInput())
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsPostfix(ref bool __result)
        {
            if (__result && NemesisManager.ShouldBlockWorldInput())
            {
                __result = false;
            }
        }

        // ---- 人类三阵营定制像素外观拦截钩子 (v2.3.0) ----

        private static void PushHumanClothScope(HumanCharacterController human, out bool pushed)
        {
            pushed = false;
            if (human != null && NemesisHumanVisuals.TryResolveRoleId(human, out var roleId))
            {
                NemesisHumanVisuals.PushClothRole(roleId);
                pushed = true;
            }
        }

        private static void PopHumanClothScope(bool pushed)
        {
            if (pushed)
            {
                NemesisHumanVisuals.PopClothRole();
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetHumanClothingSheetSprites), new[] { typeof(int) })]
        [HarmonyPrefix]
        public static bool OnGetHumanClothingSheetSpritesPrefix(
            ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Sprite> __result)
        {
            if (NemesisHumanVisuals.TryGetActiveClothingSprites(out var sprites))
            {
                __result = sprites;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshTorseEquipmentsExecute", new Type[0])]
        [HarmonyPrefix]
        public static void OnRefreshTorseEquipmentsExecutePrefix(HumanCharacterController __instance, out bool __state)
            => PushHumanClothScope(__instance, out __state);

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshTorseEquipmentsExecute", new Type[0])]
        [HarmonyFinalizer]
        public static void OnRefreshTorseEquipmentsExecuteFinalizer(bool __state)
            => PopHumanClothScope(__state);

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshLegEquipmentsExecute", new Type[0])]
        [HarmonyPrefix]
        public static void OnRefreshLegEquipmentsExecutePrefix(HumanCharacterController __instance, out bool __state)
            => PushHumanClothScope(__instance, out __state);

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshLegEquipmentsExecute", new Type[0])]
        [HarmonyFinalizer]
        public static void OnRefreshLegEquipmentsExecuteFinalizer(bool __state)
            => PopHumanClothScope(__state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshAllEquippedItemVisuals), new Type[0])]
        [HarmonyPrefix]
        public static void OnRefreshAllEquippedItemVisualsPrefix(HumanCharacterController __instance, out bool __state)
            => PushHumanClothScope(__instance, out __state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshAllEquippedItemVisuals), new Type[0])]
        [HarmonyFinalizer]
        public static void OnRefreshAllEquippedItemVisualsFinalizer(bool __state)
            => PopHumanClothScope(__state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipClothing), new[] { typeof(ItemData) })]
        [HarmonyPrefix]
        public static void OnEquipClothingPrefix(HumanCharacterController __instance, out bool __state)
            => PushHumanClothScope(__instance, out __state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipClothing), new[] { typeof(ItemData) })]
        [HarmonyFinalizer]
        public static void OnEquipClothingFinalizer(bool __state)
            => PopHumanClothScope(__state);

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshOtherEquipments", new Type[0])]
        [HarmonyPrefix]
        public static void OnRefreshOtherEquipmentsPrefix(HumanCharacterController __instance, out bool __state)
            => PushHumanClothScope(__instance, out __state);

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshOtherEquipments", new Type[0])]
        [HarmonyFinalizer]
        public static void OnRefreshOtherEquipmentsFinalizer(bool __state)
            => PopHumanClothScope(__state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.LoadEquipments), new[] { typeof(bool) })]
        [HarmonyPrefix]
        public static void OnLoadEquipmentsBoolPrefix(HumanCharacterController __instance, out bool __state)
            => PushHumanClothScope(__instance, out __state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.LoadEquipments), new[] { typeof(bool) })]
        [HarmonyFinalizer]
        public static void OnLoadEquipmentsBoolFinalizer(bool __state)
            => PopHumanClothScope(__state);

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipHeadDecoration), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnEquipHeadDecorationPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyHeadgearOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshWornHeadDecorationSprites", new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnRefreshWornHeadDecorationSpritesPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyHeadgearOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshWornHatSprites", new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnRefreshWornHatSpritesPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyHeadgearOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(CharacterSpecialAttachment_Hat), nameof(CharacterSpecialAttachment_Hat.Init), new[] { typeof(BasicCharacterController) })]
        [HarmonyPostfix]
        public static void OnHatInitPostfix(CharacterSpecialAttachment_Hat __instance)
        {
            var human = __instance != null ? __instance.characterController?.TryCast<HumanCharacterController>() : null;
            if (human != null && NemesisHumanVisuals.TryResolveRoleId(human, out var roleId))
            {
                NemesisHumanVisuals.ApplyHeadgearOverride(human, roleId);
            }
        }

        [HarmonyPatch(typeof(CharacterSpecialAttachment_Hat), nameof(CharacterSpecialAttachment_Hat.ApplyPaint), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnHatApplyPaintPostfix(CharacterSpecialAttachment_Hat __instance)
        {
            var human = __instance != null ? __instance.characterController?.TryCast<HumanCharacterController>() : null;
            if (human != null && NemesisHumanVisuals.TryResolveRoleId(human, out var roleId))
            {
                NemesisHumanVisuals.ApplyHeadgearOverride(human, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshWornFaceMaskSprites", new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnRefreshWornFaceMaskSpritesPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyFaceMaskOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipBackpack), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnEquipBackpackPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyBackpackOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshWornBackpackSprites", new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnRefreshWornBackpackSpritesPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyBackpackOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipCloak), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnEquipCloakPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyCloakOverride(__instance, roleId);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), "RefreshWornCloakSprites", new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnRefreshWornCloakSpritesPostfix(HumanCharacterController __instance)
        {
            if (NemesisHumanVisuals.TryResolveRoleId(__instance, out var roleId))
            {
                NemesisHumanVisuals.ApplyCloakOverride(__instance, roleId);
            }
        }

        // =====================================================================
        // v3.0.0 Iron Order Citadel World Plan, Native Building Gen & Map Markers
        // =====================================================================
        [HarmonyPatch(typeof(MapController), nameof(MapController.LoadMapData), new Type[0])]
        [HarmonyPostfix]
        public static void OnMapLoadDataPostfix()
        {
            NemesisFactionDiplomacy.ResetAllState();
            NemesisIronCitadel.OnMapDataLoaded();
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.ReloadMapData), new Type[0])]
        [HarmonyPostfix]
        public static void OnMapReloadDataPostfix()
        {
            NemesisFactionDiplomacy.ResetAllState();
            NemesisIronCitadel.OnMapDataLoaded();
        }

        // NOTE: Do NOT Harmony-patch MapController.GenerateChunk(Vector2Int) —
        // hooking native->managed GenerateChunk returning ChunkData throws COMException (0x80004005) in IL2CPP.
        // Citadel injection is covered before vanilla InitTerrainObjects via LoadChunkData (x2) + ChunkData.BeginLayerInitRound Prefix + BasicChunk.Init Prefix.

        [HarmonyPatch(typeof(ChunkDataManager), nameof(ChunkDataManager.LoadChunkData), new[] { typeof(Vector2Int) })]
        [HarmonyPostfix]
        public static void OnLoadChunkData1Postfix(ChunkData __result)
        {
            if (__result != null) NemesisIronCitadel.TryBuildCitadelChunk(__result);
        }

        [HarmonyPatch(typeof(ChunkDataManager), nameof(ChunkDataManager.LoadChunkData), new[] { typeof(Vector2Int), typeof(ChunkLoadStatus) }, new[] { ArgumentType.Normal, ArgumentType.Out })]
        [HarmonyPostfix]
        public static void OnLoadChunkData2Postfix(ChunkData __result)
        {
            if (__result != null) NemesisIronCitadel.TryBuildCitadelChunk(__result);
        }

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.BeginLayerInitRound), new Type[0])]
        [HarmonyPrefix]
        public static void OnChunkBeginLayerInitRoundPrefix(ChunkData __instance)
        {
            if (__instance != null) NemesisIronCitadel.TryBuildCitadelChunk(__instance);
        }

        [HarmonyPatch(typeof(BasicChunk), nameof(BasicChunk.Init), new Type[0])]
        [HarmonyPrefix]
        public static void OnBasicChunkInitPrefix(BasicChunk __instance)
        {
            if (__instance != null) NemesisIronCitadel.OnChunkInitialized(__instance);
        }

        [HarmonyPatch(typeof(MapPanel), nameof(MapPanel.Init), new Type[0])]
        [HarmonyPostfix]
        public static void OnMapPanelInitPostfix(MapPanel __instance)
        {
            if (__instance != null) NemesisIronCitadel.AttachMapPanelMarkers(__instance);
        }

        // =====================================================================
        // v3.1.0 Citadel Road Anchor Ordering, Sandbag Ballistics & Fuel Barrels
        // =====================================================================
        [HarmonyPatch(typeof(MapController), nameof(MapController.BuildRoadCenterIndex), new Type[0])]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.High)]
        public static void OnBuildRoadCenterIndexHighPrefix(MapController __instance)
        {
            NemesisIronCitadel.OnBeforeBuildRoadCenterIndex(__instance);
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.BuildRoadCenterIndex), new Type[0])]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Low)]
        public static void OnBuildRoadCenterIndexLowPrefix(MapController __instance)
        {
            NemesisIronCitadel.TryStandaloneLinkCitadelRoads(__instance);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.Init))]
        [HarmonyPostfix]
        public static void OnBasicBulletInitPostfix(BasicBullet __instance)
        {
            if (__instance == null) return;
            IntPtr ptr = __instance.Pointer;
            NemesisBossEntities.OnBulletLifecycleReset(ptr);
            NemesisTacticalProps.OnBulletLifecycleReset(ptr);
            NemesisKamikazeDrone.OnBulletLifecycleReset(ptr);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.FixedUpdate))]
        [HarmonyPrefix]
        public static bool OnBasicBulletFixedUpdatePrefix(BasicBullet __instance)
        {
            if (__instance != null && NemesisBossEntities.IsBulletStopped(__instance.Pointer))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicBullet), "UpdateHitCheck", new Type[0])]
        [HarmonyPostfix]
        public static void OnBasicBulletUpdateHitCheckPostfix(BasicBullet __instance, ref RaycastHit2D __result)
        {
            NemesisTacticalProps.FilterUpdateHitCheckResult(__instance, ref __result);
            if (NemesisBossEntities.TryInterceptBulletHit(__instance, ref __result)) return;
            NemesisKamikazeDrone.TryInterceptBulletHit(__instance, ref __result);
            NemesisTacticalProps.TryInterceptBulletHitWatchtowerSniper(__instance, ref __result);
        }

        [HarmonyPatch(typeof(BasicArrow), nameof(BasicArrow.Init))]
        [HarmonyPostfix]
        public static void OnBasicArrowInitPostfix(BasicArrow __instance)
        {
            if (__instance == null) return;
            NemesisBossEntities.OnBulletLifecycleReset(__instance.Pointer);
        }

        [HarmonyPatch(typeof(BasicArrow), nameof(BasicArrow.FixedUpdate))]
        [HarmonyPrefix]
        public static bool OnBasicArrowFixedUpdatePrefix(BasicArrow __instance)
        {
            if (__instance != null && NemesisBossEntities.IsBulletStopped(__instance.Pointer))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicArrow), "UpdateHitCheck", new Type[0])]
        [HarmonyPostfix]
        public static void OnBasicArrowUpdateHitCheckPostfix(BasicArrow __instance, ref RaycastHit2D __result)
        {
            NemesisBossEntities.TryInterceptArrowHit(__instance, ref __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.HumanMeleeAttackExecute), new[] { typeof(float) })]
        [HarmonyPostfix]
        public static void OnHumanMeleeAttackExecutePostfix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer)
            {
                _lastPlayerMeleeTime = Time.time;
            }
            if (__instance != null && NemesisKamikazeDrone.ActiveDrones.Count > 0)
            {
                NemesisKamikazeDrone.TryHitByMelee(__instance);
            }
            if (__instance != null)
            {
                NemesisBossEntities.TryHitByMelee(__instance);
            }
        }

        [HarmonyPatch(typeof(BasicBullet), "OnHit", new[] { typeof(RaycastHit2D) })]
        [HarmonyPrefix]
        public static bool OnBasicBulletOnHitPrefix(BasicBullet __instance, RaycastHit2D __0, ref bool __result)
        {
            return NemesisTacticalProps.HandleBulletOnHit(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(BasicExplosion), nameof(BasicExplosion.ExplodeEffect), new Type[0])]
        [HarmonyPostfix]
        public static void OnBasicExplosionEffectPostfix(BasicExplosion __instance)
        {
            if (__instance == null || __instance.visualOnly) return;
            float rad = Mathf.Max(2.2f, Mathf.Max(__instance.ExplodeRange, __instance.explodeRange));
            float dmg = Mathf.Max(45f, __instance.explodeDamage);
            var player = GameController.instance?.playerCharacter;
            if (__instance.instigator != null && player != null && __instance.instigator.Pointer == player.Pointer)
            {
                NemesisFactionDiplomacy.MarkIronUnitsDamagedByPlayerExplosion(__instance.transform.position, rad);
            }
            NemesisTacticalProps.ApplyExplosionDamage(__instance.transform.position, rad, dmg, __instance.instigator);
            NemesisVoxelFortressBuilder.ApplyExplosionDamage(__instance.transform.position, rad, dmg, __instance.instigator);
            NemesisInteriorDevices.ApplyExplosionDamage(__instance.transform.position, rad, dmg, __instance.instigator);
            NemesisKamikazeDrone.ApplyExplosionDamage(__instance.transform.position, rad, dmg, __instance.instigator);
            NemesisBossEntities.ApplyExplosionDamage(__instance.transform.position, rad, dmg, __instance.instigator);
            if (dmg >= 35f)
            {
                NemesisHumanUnit.ApplyExplosionGuardBreak(__instance.transform.position, rad, dmg);
            }
        }

        // =====================================================================
        // v0.4.0 Living Faction Ecology & Iron Order Native TradePanel Stock Sync
        // =====================================================================
        [HarmonyPatch(typeof(TradePanel), nameof(TradePanel.OpenPanel), new[] { typeof(HumanCharacterController) })]
        [HarmonyPostfix]
        public static void OnTradePanelOpenPostfix(TradePanel __instance)
        {
            NemesisFactionDiplomacy.OnAfterTradePanelOpen(__instance);
        }

        // =====================================================================
        // v0.4.0 Iron Order Clean Military Perimeter Grass Ban & 8m Zombie No-Spawn
        // =====================================================================
        [HarmonyPatch(typeof(TerrainGrassController), nameof(TerrainGrassController.AddTerrainGrass),
            new[] { typeof(BasicChunk), typeof(Vector2Int), typeof(float), typeof(bool) })]
        [HarmonyPrefix]
        public static bool OnAddTerrainGrassPrefix(Vector2Int __1, ref bool __result)
        {
            if (NemesisIronCitadel.IsWorldTileGrassBanned(__1))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.CreateMonster),
            new[] { typeof(MonsterAttr), typeof(Vector3), typeof(sbyte), typeof(bool) })]
        [HarmonyPrefix]
        public static bool OnCreateMonsterPrefix(Vector3 __1, ref BasicCharacterController __result)
        {
            if (!SuppressNuclearMutationOnSpawn &&
                NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(new Vector2(__1.x, __1.y)))
            {
                __result = null;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(DirectorController), nameof(DirectorController.IsValidSpawnAnchor),
            new[] { typeof(Vector3) })]
        [HarmonyPostfix]
        public static void OnIsValidSpawnAnchorPostfix(Vector3 __0, ref bool __result)
        {
            if (__result && NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(new Vector2(__0.x, __0.y)))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.CreateHumanNPC),
            new[] { typeof(GOAPNPCData) })]
        [HarmonyPrefix]
        public static bool OnCreateHumanNpcPrefix(GOAPNPCData __0, ref HumanCharacterController __result)
        {
            if (SuppressVanillaNpcBlockOnSpawn || __0 == null) return true;
            if (!string.IsNullOrEmpty(__0.npcGUID) && NemesisCatalog.IsNemesisNpcGuid(__0.npcGUID)) return true;
            var cd = __0.characterData;
            if (cd != null && (NemesisCatalog.IsNemesisName(cd.characterName) || NemesisCatalog.IsNemesisCustomCamp(cd.camp)))
                return true;

            Vector2 pos = __0.npcPosition;
            if (pos == Vector2.zero && __0.npcStayPosition != Vector3.zero)
            {
                pos = new Vector2(__0.npcStayPosition.x, __0.npcStayPosition.y);
            }
            if (pos != Vector2.zero && NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(pos))
            {
                __result = null;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicChunk), nameof(BasicChunk.SpawnLocationBoss),
            new[] { typeof(MonsterAttr), typeof(Vector3) })]
        [HarmonyPrefix]
        public static bool OnSpawnLocationBossPrefix(BasicChunk __instance, Vector3 __1, ref BasicCharacterController __result)
        {
            if (SuppressNuclearMutationOnSpawn) return true;
            bool blockedByCoord = __instance != null && __instance.chunkData != null &&
                                  NemesisIronCitadel.IsChunkOwnedByCitadel(__instance.chunkData.coordinate);
            bool blockedByPos = __1 != Vector3.zero &&
                                NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(new Vector2(__1.x, __1.y));
            if (blockedByCoord || blockedByPos)
            {
                __result = null;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicChunk), nameof(BasicChunk.TrySpawnTestingGroundSpiderRobot), new Type[0])]
        [HarmonyPrefix]
        public static bool OnTrySpawnSpiderRobotPrefix(BasicChunk __instance)
        {
            if (__instance != null && __instance.chunkData != null &&
                NemesisIronCitadel.IsChunkOwnedByCitadel(__instance.chunkData.coordinate))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.InitMonsters), new Type[0])]
        [HarmonyPrefix]
        public static bool OnChunkDataInitMonstersPrefix(ChunkData __instance)
        {
            if (__instance != null && NemesisIronCitadel.IsChunkOwnedByCitadel(__instance.coordinate))
            {
                try { __instance.monsterDataList?.Clear(); } catch { }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterSpawner), nameof(CharacterSpawner.SpawnImmediate),
            new[] { typeof(ChunkData), typeof(Il2CppSystem.Object) })]
        [HarmonyPrefix]
        public static bool OnCharacterSpawnerImmediatePrefix(ChunkData __0, Il2CppSystem.Object __1, ref Il2CppSystem.Object __result)
        {
            if (SuppressVanillaNpcBlockOnSpawn || SuppressNuclearMutationOnSpawn) return true;
            var cd = __1 != null ? __1.TryCast<CharacterData>() : null;
            if (cd != null && (NemesisCatalog.IsNemesisName(cd.characterName) || NemesisCatalog.IsNemesisCustomCamp(cd.camp)))
                return true;

            if (__0 != null && NemesisIronCitadel.IsChunkOwnedByCitadel(__0.coordinate))
            {
                __result = null;
                return false;
            }
            if (cd != null)
            {
                Vector2 pos = cd.characterPosition;
                if (pos == Vector2.zero && (cd.positionX != 0f || cd.positionY != 0f))
                {
                    pos = new Vector2(cd.positionX, cd.positionY);
                }
                if (pos != Vector2.zero && NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(pos))
                {
                    __result = null;
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(SecondIslandNukeGarrison), nameof(SecondIslandNukeGarrison.Attach),
            new[] { typeof(Transform), typeof(ChunkData) })]
        [HarmonyPrefix]
        public static bool OnSecondIslandNukeGarrisonAttachPrefix(ChunkData __1)
        {
            if (__1 != null && NemesisIronCitadel.IsChunkOwnedByCitadel(__1.coordinate))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(MilitaryBaseIsland2View), nameof(MilitaryBaseIsland2View.Attach),
            new[] { typeof(ChunkData) })]
        [HarmonyPrefix]
        public static bool OnMilitaryBaseIsland2ViewAttachPrefix(ChunkData __0)
        {
            if (__0 != null && NemesisIronCitadel.IsChunkOwnedByCitadel(__0.coordinate))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(TerrainObject_BossArena), nameof(TerrainObject_BossArena.SpawnBoss), new Type[0])]
        [HarmonyPrefix]
        public static bool OnBossArenaSpawnBossPrefix(TerrainObject_BossArena __instance)
        {
            if (__instance != null &&
                NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(__instance.transform.position))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(TerrainObject_MonsterTrigger), nameof(TerrainObject_MonsterTrigger.TriggerTrap), new Type[0])]
        [HarmonyPrefix]
        public static bool OnMonsterTriggerTrapPrefix(TerrainObject_MonsterTrigger __instance)
        {
            if (__instance != null &&
                NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(__instance.transform.position))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HordeZombieManager), nameof(HordeZombieManager.CheckSpawnClearance),
            new[] { typeof(Vector2), typeof(float), typeof(bool), typeof(int) })]
        [HarmonyPostfix]
        public static void OnCheckSpawnClearancePostfix(Vector2 __0, ref bool __result)
        {
            if (__result && NemesisIronCitadel.IsWorldPosInAnyCitadelNoVanillaZone(__0))
            {
                __result = false;
            }
        }

        // =====================================================================
        // v0.4.0 Iron Order Interior Container & Direction Persistence Flushes
        // =====================================================================
        [HarmonyPatch(typeof(LootInventoryPanel), nameof(LootInventoryPanel.ClosePanel), new Type[0])]
        [HarmonyPostfix]
        public static void OnLootPanelCloseFlushPostfix()
        {
            NemesisInteriorContainers.FlushIfDirty();
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.OnApplicationQuit), new Type[0])]
        [HarmonyPostfix]
        public static void OnAppQuitFlushContainersPostfix()
        {
            NemesisInteriorContainers.FlushIfDirty();
            NemesisVoxelStyleEngine.SaveWorldLedger();
        }

        // =====================================================================
        // v0.5.0 Multi-Faction HD Voxel Style Engine (128x128 Atlas & BuildRow)
        // =====================================================================
        [HarmonyPatch(typeof(VoxelMaterialAtlas), nameof(VoxelMaterialAtlas.EnsureAtlas), new Type[0])]
        [HarmonyPostfix]
        public static void OnVoxelEnsureAtlasPostfix(ref Texture2D __result)
        {
            NemesisVoxelStyleEngine.OnEnsureAtlasPostfix(ref __result);
        }

        [HarmonyPatch(typeof(VoxelMaterialAtlas), nameof(VoxelMaterialAtlas.CreateSharedMaterial), new[] { typeof(string) })]
        [HarmonyPostfix]
        public static void OnVoxelCreateSharedMaterialPostfix(Material __result)
        {
            NemesisVoxelStyleEngine.OnCreateSharedMaterialPostfix(__result);
        }

        [HarmonyPatch(typeof(VoxelMeshBuilder), nameof(VoxelMeshBuilder.BuildRow),
            new[]
            {
                typeof(VoxelGrid), typeof(int), typeof(int),
                typeof(float), typeof(float),
                typeof(VoxelMeshBuilder.RowMeshData), typeof(VoxelMeshBuilder.RowMeshData)
            })]
        [HarmonyPostfix]
        public static void OnVoxelBuildRowPostfix(
            VoxelGrid __0,
            int __1,
            int __2,
            float __3,
            float __4,
            VoxelMeshBuilder.RowMeshData __5,
            VoxelMeshBuilder.RowMeshData __6)
        {
            NemesisVoxelStyleEngine.OnBuildRowPostfix(__0, __1, __2, __3, __4, __5, __6);
        }

        [HarmonyPatch(typeof(VoxelIndoorDetector), nameof(VoxelIndoorDetector.UploadCoverMask), new Type[0])]
        [HarmonyPrefix]
        public static void OnVoxelUploadCoverMaskPrefix()
        {
            NemesisVoxelFortressBuilder.OnBeforeUploadCoverMask();
        }

        // =====================================================================
        // v0.5.7 Iron Order Citadel Voxel Walls/Stairs Bullet-Proof (Explosives Only)
        // =====================================================================
        private static float _lastVoxelRicochetFxTime;

        [HarmonyPatch(typeof(VoxelDamageSystem), nameof(VoxelDamageSystem.TryHitWall),
            new[]
            {
                typeof(Collider2D), typeof(Vector2), typeof(Vector2),
                typeof(float), typeof(float), typeof(BasicCharacterController)
            })]
        [HarmonyPrefix]
        public static bool OnVoxelTryHitWallPrefix(Vector2 __1, Vector2 __2, ref bool __result)
        {
            if (!NemesisVoxelFortressBuilder.IsProtectedCitadelVoxelPos(__1))
                return true;

            try
            {
                if (VoxelDamageSystem.TryGetMaterialAt(__1, __2, out byte mat) && mat == 4)
                    return true;
            }
            catch { }

            if (Time.time - _lastVoxelRicochetFxTime >= 0.08f)
            {
                _lastVoxelRicochetFxTime = Time.time;
                NemesisTacticalProps.SpawnFireSparkBurst(__1, 2);
                NemesisAudioSynth.PlayAt(NemesisAudioSynth.ClipShieldRicochet, __1, 0.22f);
            }
            __result = true;
            return false;
        }

        [HarmonyPatch(typeof(VoxelDamageSystem), nameof(VoxelDamageSystem.ApplyDamageAtFootprint),
            new[]
            {
                typeof(Vector2), typeof(float), typeof(float),
                typeof(BasicCharacterController), typeof(int)
            })]
        [HarmonyPrefix]
        public static bool OnVoxelApplyDamageAtFootprintPrefix(Vector2 __0, ref int __result)
        {
            if (!NemesisVoxelFortressBuilder.IsProtectedCitadelVoxelPos(__0))
                return true;
            __result = 0;
            return false;
        }

        // =====================================================================
        // v0.7.8 Native Vanilla BossHealthBar Adapter
        // =====================================================================
        [HarmonyPatch(typeof(BossHealthBar), nameof(BossHealthBar.Update))]
        [HarmonyPrefix]
        public static bool OnBossHealthBarUpdatePrefix(BossHealthBar __instance)
        {
            try
            {
                if (NemesisBossDirector.TryOverrideVanillaBossBar(__instance))
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] BossHealthBar override error: " + ex.Message);
            }
            return true;
        }
    }
}
