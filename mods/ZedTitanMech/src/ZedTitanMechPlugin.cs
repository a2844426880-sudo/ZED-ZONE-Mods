using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedTitanMech
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public class ZedTitanMechPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.titanmech";
        public const string MOD_NAME = "Heavy Titan Mech (双足重装泰坦模块化机甲)";
        public const string MOD_VERSION = "2.3.4";

        internal static ZedTitanMechPlugin Instance;
        internal static ManualLogSource LogSource;
        internal static string ModDirectory;
        internal static bool IsPluginLoaded;

        internal static void LogInfo(string msg) => LogSource?.LogInfo("[ZedTitanMech] " + msg);
        internal static void LogError(string msg) => LogSource?.LogError("[ZedTitanMech] " + msg);

        internal static ConfigEntry<int> CfgLanguageMode;
        internal static ConfigEntry<KeyCode> CfgStompKey;
        internal static ConfigEntry<KeyCode> CfgHeadlightKey;
        internal static ConfigEntry<KeyCode> CfgEngineKey;
        internal static ConfigEntry<float> CfgWalkSpeed;
        internal static ConfigEntry<float> CfgTurnSpeed;
        internal static ConfigEntry<float> CfgVulcanDamage;
        internal static ConfigEntry<float> CfgGrenadeDamage;
        internal static ConfigEntry<float> CfgStompDamage;
        internal static ConfigEntry<float> CfgTrampleDamage;
        internal static ConfigEntry<bool> CfgRequireFactoryPower;
        internal static ConfigEntry<int> CfgVolReactorPct;
        internal static ConfigEntry<int> CfgVolServoPct;
        internal static ConfigEntry<int> CfgVolMovementPct;
        internal static ConfigEntry<int> CfgVolWeaponPct;

        internal static float GetVanillaSfxMasterScale()
        {
            float gcVol = 1f;
            bool hasGcVol = false;
            try
            {
                var gc = GameController.instance;
                if (gc != null)
                {
                    gcVol = Mathf.Clamp01(gc.soundVolume);
                    hasGcVol = true;
                }
            }
            catch { }

            float catVol = 1f;
            bool hasCatVol = false;
            try
            {
                catVol = Mathf.Clamp01(AudioController.CategoryVolume(AudioCategory.Sfx));
                hasCatVol = true;
            }
            catch { }

            if (hasCatVol)
            {
                if (catVol <= 0.001f) return 0f;
                return hasGcVol ? Mathf.Clamp01(catVol * Mathf.Lerp(0.65f, 1.0f, gcVol)) : catVol;
            }
            return hasGcVol ? gcVol : 1f;
        }

        internal static float GetReactorVolumeScale()
        {
            int pct = CfgVolReactorPct != null ? Mathf.Clamp(CfgVolReactorPct.Value, 0, 100) : 45;
            return GetVanillaSfxMasterScale() * (pct * 0.01f);
        }

        internal static float GetServoVolumeScale()
        {
            int pct = CfgVolServoPct != null ? Mathf.Clamp(CfgVolServoPct.Value, 0, 100) : 50;
            return GetVanillaSfxMasterScale() * (pct * 0.01f);
        }

        internal static float GetMovementVolumeScale()
        {
            int pct = CfgVolMovementPct != null ? Mathf.Clamp(CfgVolMovementPct.Value, 0, 100) : 60;
            return GetVanillaSfxMasterScale() * (pct * 0.01f);
        }

        internal static float GetWeaponVolumeScale()
        {
            int pct = CfgVolWeaponPct != null ? Mathf.Clamp(CfgVolWeaponPct.Value, 0, 100) : 75;
            return GetVanillaSfxMasterScale() * (pct * 0.01f);
        }

        internal static void BindVanillaSfxMixer(AudioSource src)
        {
            if (src == null) return;
            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.audioSource != null && ac.audioSource.outputAudioMixerGroup != null)
                {
                    src.outputAudioMixerGroup = ac.audioSource.outputAudioMixerGroup;
                }
            }
            catch { }
        }

        internal static float ClassifyClipVolumeScale(AudioClip clip)
        {
            if (clip == null) return 0f;
            IntPtr p = clip.Pointer;
            if ((TitanAudioSynth.ClipReactorHum != null && p == TitanAudioSynth.ClipReactorHum.Pointer) ||
                (TitanAudioSynth.ClipCoreFusionLoop != null && p == TitanAudioSynth.ClipCoreFusionLoop.Pointer))
            {
                return GetReactorVolumeScale();
            }
            if (TitanAudioSynth.ClipServoWhir != null && p == TitanAudioSynth.ClipServoWhir.Pointer)
            {
                return GetServoVolumeScale();
            }
            if ((TitanAudioSynth.ClipMechStep != null && p == TitanAudioSynth.ClipMechStep.Pointer) ||
                (TitanAudioSynth.ClipTrackRoll != null && p == TitanAudioSynth.ClipTrackRoll.Pointer) ||
                (TitanAudioSynth.ClipShockwaveStomp != null && p == TitanAudioSynth.ClipShockwaveStomp.Pointer) ||
                (TitanAudioSynth.ClipRhinoCharge != null && p == TitanAudioSynth.ClipRhinoCharge.Pointer) ||
                (TitanAudioSynth.ClipThrusterStep != null && p == TitanAudioSynth.ClipThrusterStep.Pointer) ||
                (TitanAudioSynth.ClipThrusterLeap != null && p == TitanAudioSynth.ClipThrusterLeap.Pointer))
            {
                return GetMovementVolumeScale();
            }
            var stepVars = TitanAudioSynth.ClipMechStepVariants;
            if (stepVars != null)
            {
                for (int i = 0; i < stepVars.Length; i++)
                {
                    if (stepVars[i] != null && p == stepVars[i].Pointer)
                        return GetMovementVolumeScale();
                }
            }
            return GetWeaponVolumeScale();
        }

        private Harmony _harmony;

        public override void Load()
        {
            Instance = this;
            LogSource = Log;
            ModDirectory = Path.GetDirectoryName(typeof(ZedTitanMechPlugin).Assembly.Location);

            CfgLanguageMode = Config.Bind("General", "LanguageMode", 0,
                "界面语言模式: 0=自动匹配游戏语言 (Auto), 1=简体中文 (zh-CN), 2=繁體中文 (zh-TW), 3=English (en)");
            CfgStompKey = Config.Bind("Hotkeys", "ShockwaveStompKey", KeyCode.Space,
                "驾驶时按此键发动下肢战术特技（震地重踏 / 野牛冲锋 / 矢量喷跃）。");
            CfgHeadlightKey = Config.Bind("Hotkeys", "HeadlightToggleKey", KeyCode.L,
                "驾驶时按此键开关上胸探照大灯。");
            CfgEngineKey = Config.Bind("Hotkeys", "EngineToggleKey", KeyCode.K,
                "驾驶时按此键开关机甲核心引擎（熄火后彻底静音并锁定移动火控）。");

            CfgWalkSpeed = Config.Bind("Balance", "WalkSpeed", 4.2f, "W/S 双足泰坦标准行军速度（米/秒，座舱拨档支持 I/II/III 三档）。");
            CfgTurnSpeed = Config.Bind("Balance", "LegTurnSpeedDeg", 96f, "A/D 下盘双足原地左右转向角速度（度/秒）。");
            CfgVulcanDamage = Config.Bind("Balance", "VulcanDamage", 520f, "右臂 30mm 六管火神机炮单发穿透伤害。");
            CfgGrenadeDamage = Config.Bind("Balance", "GrenadeDamage", 1280f, "左肩六联装高爆榴弹单发爆破伤害。");
            CfgStompDamage = Config.Bind("Balance", "StompDamage", 1650f, "液压铁足震地重踏范围伤害。");
            CfgTrampleDamage = Config.Bind("Balance", "TrampleDamage", 420f, "双足迈步顺脚践踏近身敌方目标伤害。");
            CfgRequireFactoryPower = Config.Bind("Balance", "RequireBasePowerForFactory", true,
                "重装泰坦总装龙门架（889550）在锻造新部件/弹药或电弧维修时是否需要接入 16 米内基地电网。");

            CfgVolReactorPct = Config.Bind("Audio", "ReactorVolumePercent", 45,
                "机甲动力炉待机与行军轰鸣音量百分比（0=彻底静音，100=全音量，默认45）。");
            CfgVolServoPct = Config.Bind("Audio", "ServoVolumePercent", 50,
                "机甲炮塔与底盘转向伺服音量百分比（0=彻底静音，100=全音量，默认50）。");
            CfgVolMovementPct = Config.Bind("Audio", "MovementVolumePercent", 60,
                "机甲双足迈步、履带滚动与落地重音音量百分比（0=彻底静音，100=全音量，默认60）。");
            CfgVolWeaponPct = Config.Bind("Audio", "WeaponVolumePercent", 75,
                "机甲武器开火、链锯、技能与交互提示音量百分比（0=彻底静音，100=全音量，默认75）。");

            TitanModularCatalog.EnsureCatalogInitialized();

            // Auto-migrate stale v1.0 / v1.1 cached config defaults
            bool migrated = false;
            if (CfgWalkSpeed.Value >= 6.0f) { CfgWalkSpeed.Value = 4.2f; migrated = true; }
            if (CfgTurnSpeed.Value >= 125f) { CfgTurnSpeed.Value = 96f; migrated = true; }
            if (CfgVulcanDamage.Value <= 150f) { CfgVulcanDamage.Value = 520f; migrated = true; }
            if (CfgGrenadeDamage.Value <= 400f) { CfgGrenadeDamage.Value = 1280f; migrated = true; }
            if (CfgStompDamage.Value <= 500f) { CfgStompDamage.Value = 1650f; migrated = true; }
            if (migrated) Config.Save();

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<TitanMechAttachment>();
                ClassInjector.RegisterTypeInIl2Cpp<TitanMechManager>();
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedTitanMech] IL2CPP 类型注册提示: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                _harmony.PatchAll(typeof(TitanMechPatches));
                LogSource.LogInfo("[ZedTitanMech] Harmony 补丁注入成功！");
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedTitanMech] Harmony 补丁注入失败: " + ex);
            }

            TitanDirectNet.Initialize();

            try
            {
                var mgrGo = new GameObject("ZedTitanMechManager");
                mgrGo.hideFlags = HideFlags.HideAndDontSave;
                mgrGo.AddComponent<TitanMechManager>();
                IsPluginLoaded = true;
                TitanL10n.RefreshAutoLanguageIfNeeded(force: true);
                LogSource.LogInfo($"[ZedTitanMech] v{MOD_VERSION} 加载完成！独立4号二进制专线、基地【重装泰坦总装龙门架】、3D 自由涂装、联机全同步与三语系统已就绪！");
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedTitanMech] 挂载管理组件失败: " + ex);
            }
        }
    }

    public static class TitanMechPatches
    {
        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.Init))]
        [HarmonyPostfix]
        public static void OnVehicleInitPostfix(BasicVehicle __instance)
        {
            try
            {
                if (__instance != null && TitanMechManager.IsMechVehicleData(__instance.vehicleData))
                {
                    TitanMechManager.EnsureMechAttached(__instance);
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] Init 挂载机甲异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.ApplyBodyVisual))]
        [HarmonyPostfix]
        public static void OnApplyBodyVisualPostfix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.HideOriginalCarRenderers();
                mech.EnforceRendererState();
                __instance.MarkVehicleVisualDirty(4);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshVehicleDisplay))]
        [HarmonyPostfix]
        public static void OnRefreshVehicleDisplayPostfix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.EnforceRendererState();
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshVehicleAppearance))]
        [HarmonyPostfix]
        public static void OnRefreshVehicleAppearancePostfix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.EnforceRendererState();
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.FixedUpdate))]
        [HarmonyPostfix]
        public static void OnVehicleFixedUpdatePostfix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.OnPostVehicleFixedUpdate();
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.Update))]
        [HarmonyPostfix]
        public static void OnVehicleUpdatePostfix(BasicVehicle __instance)
        {
            if (__instance == null || !__instance.initExecutedFlag) return;
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.MaintainStandingGrassOcclusion();
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.UpdateDynamics))]
        [HarmonyPrefix]
        public static bool OnUpdateDynamicsPrefix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out _))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.UpdateTires))]
        [HarmonyPrefix]
        public static bool OnUpdateTiresPrefix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out _))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.StartEngine))]
        [HarmonyPrefix]
        public static bool OnStartEnginePrefix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.SilenceHostVehicleAudio();
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnHit), new Type[] { typeof(float), typeof(BasicCharacterController) })]
        [HarmonyPrefix]
        public static void OnVehicleHitPrefix(BasicVehicle __instance, ref float __0)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                float mod = mech.ModifyIncomingDamage(__0);
                float avail = Mathf.Max(0f, mech.CurrentHullHp - TitanMechAttachment.ArmorDisableHpFloor);
                __0 = Mathf.Min(mod, avail);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnHit), new Type[] { typeof(float), typeof(BasicCharacterController) })]
        [HarmonyPostfix]
        public static void OnVehicleHitPostfix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                // Sealed cockpit protects pilot inside; clamp hull floor to enter overload-disabled protection
                __instance.inVehicleCharacterDamageTakenFloat = 0f;
                mech.ClampHullFloorAndCheckDisable();
            }
        }

        [ThreadStatic]
        private static bool _inSyntheticMechTerrainHit;
        private static readonly Dictionary<IntPtr, float> _mechTerrainPushCooldowns = new Dictionary<IntPtr, float>(64);

        private static bool IsAnyOreObject(TerrainObject to)
        {
            if (to == null) return false;
            try
            {
                if (to.TryCast<TerrainObject_Ore>() != null || to.GetComponent<TerrainObject_Ore>() != null)
                    return true;
            }
            catch { }
            return false;
        }

        private static bool IsVanillaPlainRock(TerrainObject to)
        {
            if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) return false;
            int aid = to.objectData.objectAttrId;
            if (aid >= 800000) return false;
            if (aid == 50 || aid == 51 || aid == 52 || aid == 650 || aid == 651) return false;
            if (aid == 49) return true;

            TerrainObjectAttr attr = null;
            try
            {
                attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(aid);
                if (attr != null)
                {
                    if (attr.isProductionObject) return false;
                    string sp = attr.spriteName ?? "";
                    if (sp.StartsWith("Ore_", StringComparison.OrdinalIgnoreCase)) return false;
                    if (string.Equals(sp, "Rock", StringComparison.OrdinalIgnoreCase) ||
                        sp.StartsWith("Rock_", StringComparison.OrdinalIgnoreCase))
                        return true;
                    if (string.Equals(attr.chineseName, "石头", StringComparison.Ordinal) ||
                        string.Equals(attr.englishName, "rock", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }

            try
            {
                var ore = to.TryCast<TerrainObject_Ore>() ?? to.GetComponent<TerrainObject_Ore>();
                if (ore != null && ore.oreItemIdAry != null && ore.oreItemIdAry.Length > 0 &&
                    attr != null && !attr.isProductionObject)
                {
                    bool allStone = true;
                    for (int i = 0; i < ore.oreItemIdAry.Length; i++)
                    {
                        if (ore.oreItemIdAry[i] != 2) { allStone = false; break; }
                    }
                    if (allStone) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsProtectedOreObject(TerrainObject to)
        {
            return IsAnyOreObject(to) && !IsVanillaPlainRock(to);
        }

        internal static bool IsProtectedPlayerOrBaseBuilding(TerrainObject to)
        {
            if (to == null || to.objectData == null) return false;
            if (to.objectData.isPlayerBuilt || to.isCreatedByBuilding) return true;
            if (to.objectData.objectAttrId >= 800000) return true;
            if (IsProtectedOreObject(to)) return true;
            try
            {
                var f = to.TryCast<TerrainObject_Furniture_Inventory>();
                if (f != null && f.isPlayerBuiltContainer) return true;
            }
            catch { }
            try
            {
                if (to.TryCast<TerrainObject_Production_Inventory>() != null) return true;
            }
            catch { }
            try
            {
                var fr = to.TryCast<TerrainObject_Production_Fridge>();
                if (fr != null && fr.isPlayerBuiltContainer) return true;
            }
            catch { }
            try
            {
                var attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(to.objectData.objectAttrId);
                if (attr != null && attr.isProductionObject) return true;
            }
            catch { }
            return false;
        }

        private static bool IsVanillaNaturalTree(TerrainObject to)
        {
            if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) return false;
            if (to.objectData.objectAttrId >= 800000) return false;
            if (IsAnyOreObject(to)) return false;
            try
            {
                if (to.TryCast<TerrainObject_Tree>() != null || to.GetComponent<TerrainObject_Tree>() != null)
                    return true;
            }
            catch { }
            try
            {
                var attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(to.objectData.objectAttrId);
                if (attr != null && !attr.isProductionObject && attr.efficientTool == ToolType.Chop)
                {
                    string sp = attr.spriteName ?? "";
                    if (sp.IndexOf("Chair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Table", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Window", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Box", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Shelf", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Sign", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Bench", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Cabinet", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Stump", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        sp.IndexOf("Desk", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return false;
                    }
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsVanillaVehicleCrushableProp(TerrainObject to, float maxCrushHp, out TerrainObjectAttr attr)
        {
            attr = null;
            if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) return false;
            if (to.objectData.objectAttrId >= 800000) return false;
            if (IsAnyOreObject(to)) return false;
            try
            {
                attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(to.objectData.objectAttrId);
                if (attr == null || !attr.destructible || attr.isProductionObject) return false;
                return attr.defaultHP <= maxCrushHp;
            }
            catch { }
            return false;
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.ApplyCollisionSelfDamage))]
        [HarmonyPrefix]
        public static void OnMechApplyCollisionSelfDamagePrefix(VehicleCollisionHandler __instance, ref float __0)
        {
            if (__instance?.vehicle != null && TitanMechAttachment.TryGet(__instance.vehicle, out var mech))
            {
                if (_inSyntheticMechTerrainHit)
                {
                    __0 = 0f;
                    return;
                }
                __0 *= mech.HasHeavyRamChassis() ? 0.08f : 0.20f;
            }
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyPrefix]
        public static bool OnMechHitTerrainObjectPrefix(VehicleCollisionHandler __instance, Collision2D __0)
        {
            try
            {
                if (__instance?.vehicle == null || __0?.collider == null) return true;
                if (!TitanMechAttachment.TryGet(__instance.vehicle, out _)) return true;
                var to = __0.collider.GetComponent<TerrainObject>() ?? __0.collider.GetComponentInParent<TerrainObject>();
                if (IsProtectedPlayerOrBaseBuilding(to)) return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyPostfix]
        public static void OnMechHitTerrainObjectPostfix(VehicleCollisionHandler __instance, Collision2D __0, Vector2 __1, float __2)
        {
            try
            {
                if (__instance?.vehicle == null || __0?.collider == null) return;
                if (!TitanMechAttachment.TryGet(__instance.vehicle, out var mech)) return;
                var to = __0.collider.GetComponent<TerrainObject>() ?? __0.collider.GetComponentInParent<TerrainObject>();
                if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) return;
                if (IsProtectedPlayerOrBaseBuilding(to)) return;

                bool heavyChassis = mech.HasHeavyRamChassis();
                bool pushing = mech.TryGetActivePushVelocity(out Vector2 pushVel);
                float vehSpeed = __instance.vehicle.realVelocity.magnitude;
                float effSpeed = pushing ? Mathf.Max(vehSpeed, pushVel.magnitude) : vehSpeed;
                Vector3 hitPos = to.transform != null ? to.transform.position : __instance.vehicle.transform.position;

                Vector2 dirNorm = Vector2.up;
                if (pushing && pushVel.sqrMagnitude > 0.01f)
                    dirNorm = pushVel.normalized;
                else if (__instance.vehicle.realVelocity.sqrMagnitude > 0.01f)
                    dirNorm = ((Vector2)__instance.vehicle.realVelocity).normalized;
                else if (__1.sqrMagnitude > 0.01f)
                    dirNorm = __1.normalized;

                if (IsVanillaNaturalTree(to))
                {
                    float treeThresh = heavyChassis ? 0.8f : 1.2f;
                    if (__2 < treeThresh && effSpeed < 1.2f) return;

                    float curHp = to.objectData.hp > 0f ? to.objectData.hp : 240f;
                    to.OnHit(Mathf.Max(240f, curHp + 100f), dirNorm * 7.5f, hitPos, 1f, 0);
                    mech.OnCrushedTerrainObstacle(true);
                    return;
                }

                if (IsVanillaPlainRock(to))
                {
                    float rockThresh = heavyChassis ? 0.8f : 1.2f;
                    if (__2 < rockThresh && effSpeed < 1.2f) return;

                    float curHp = to.objectData.hp > 0f ? to.objectData.hp : 1600f;
                    if (curHp > 0.01f)
                    {
                        to.OnHit(curHp, dirNorm * 7.5f, hitPos, 1f, 0);
                        mech.OnCrushedTerrainObstacle(true);
                    }
                    return;
                }

                float maxCrushHp = heavyChassis ? 480f : 320f;
                if (!IsVanillaVehicleCrushableProp(to, maxCrushHp, out var attr)) return;

                float propThresh = heavyChassis ? 0.9f : 1.4f;
                if (__2 < propThresh && effSpeed < propThresh) return;

                float curPropHp = to.objectData.hp > 0f ? to.objectData.hp : attr.defaultHP;
                if (curPropHp <= maxCrushHp + 60f)
                {
                    to.OnHit(Mathf.Max(180f, curPropHp + 80f), dirNorm * 6.5f, hitPos, 1f, 0);
                    mech.OnCrushedTerrainObstacle(false);
                }
            }
            catch { }
        }

        private static void TrySyntheticMechTerrainCrush(VehicleCollisionHandler handler, Collision2D col)
        {
            if (_inSyntheticMechTerrainHit) return;
            try
            {
                if (handler == null || handler.vehicle == null || col == null || col.collider == null) return;
                if (handler.vehicle.driverCharacterController == null) return;
                if (!TitanMechAttachment.TryGet(handler.vehicle, out var mech)) return;
                if (!mech.TryGetActivePushVelocity(out Vector2 pushVel) || pushVel.sqrMagnitude < 0.25f) return;

                var to = col.collider.GetComponent<TerrainObject>() ?? col.collider.GetComponentInParent<TerrainObject>();
                if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) return;
                if (IsProtectedPlayerOrBaseBuilding(to)) return;

                float maxCrushHp = mech.HasHeavyRamChassis() ? 480f : 320f;
                if (!IsVanillaNaturalTree(to) && !IsVanillaPlainRock(to) && !IsVanillaVehicleCrushableProp(to, maxCrushHp, out _)) return;

                if (to.transform != null)
                {
                    Vector2 toObj = (Vector2)to.transform.position - (Vector2)handler.vehicle.transform.position;
                    if (toObj.sqrMagnitude >= 0.01f && Vector2.Dot(pushVel.normalized, toObj.normalized) < 0.10f)
                        return;
                }

                float now = Time.unscaledTime;
                IntPtr ptr = to.Pointer;
                if (_mechTerrainPushCooldowns.TryGetValue(ptr, out float nextAt) && now < nextAt)
                    return;
                if (_mechTerrainPushCooldowns.Count > 128)
                    _mechTerrainPushCooldowns.Clear();
                _mechTerrainPushCooldowns[ptr] = now + 0.12f;

                _inSyntheticMechTerrainHit = true;
                try
                {
                    float pushSpd = pushVel.magnitude;
                    handler.OnHitTerrainObject(col, pushVel.normalized * Mathf.Max(4.5f, pushSpd), Mathf.Max(2.2f, pushSpd));
                }
                finally
                {
                    _inSyntheticMechTerrainHit = false;
                }
            }
            catch
            {
                _inSyntheticMechTerrainHit = false;
            }
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnCollisionEnter2D))]
        [HarmonyPostfix]
        public static void OnMechCollisionEnterTerrainPostfix(VehicleCollisionHandler __instance, Collision2D __0)
        {
            TrySyntheticMechTerrainCrush(__instance, __0);
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnCollisionStay2D))]
        [HarmonyPostfix]
        public static void OnMechCollisionStayTerrainPostfix(VehicleCollisionHandler __instance, Collision2D __0)
        {
            TrySyntheticMechTerrainCrush(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetInVehicle))]
        [HarmonyPrefix]
        public static bool OnHumanGetInVehiclePrefix(BasicVehicle __0)
        {
            if (__0 != null && TitanMechManager.IsVehicleDisassembled(__0))
            {
                try { TitanMechManager.RemoveVehicleCleanly(__0); } catch { }
                TitanMechManager.ShowToast("该机甲已拆解回收。", true);
                return false;
            }
            if (__0 != null && TitanMechAttachment.TryGet(__0, out var mech))
            {
                if (__0.gameObject == null || !__0.gameObject.activeInHierarchy)
                {
                    TitanMechManager.ShowToast("该机甲当前处于未激活状态，无法登舱。", true);
                    return false;
                }
                if (!mech.CanEnterDrive(out var reason))
                {
                    TitanMechManager.ShowToast(reason, true);
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnCharacterGetInVehicle))]
        [HarmonyPostfix]
        public static void OnGetInVehiclePostfix(BasicVehicle __instance, BasicCharacterController characterController)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                __instance.inVehicleCharacterDamageTakenFloat = 0f;
                mech.EnsureHostVehicleSystemsHealthy();
                mech.SilenceHostVehicleAudio();
                try { DrivingPanel._instance?.ClosePanel(); } catch { }
                mech.RefreshAtlasTexture();
                __instance.MarkVehicleVisualDirty(4);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnCharacterGetOutVehicle))]
        [HarmonyPostfix]
        public static void OnGetOutVehiclePostfix(BasicVehicle __instance, BasicCharacterController characterController)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.OnPilotExited();
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.LightOnAndOff))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        public static bool OnHumanLightOnAndOffPrefix(HumanCharacterController __instance)
        {
            try
            {
                if (__instance != null && __instance.isPlayer && __instance.isDriving && __instance.drivingVehicle != null &&
                    TitanMechAttachment.TryGet(__instance.drivingVehicle, out var mech))
                {
                    bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    if (!shiftHeld)
                    {
                        if (!TitanMechManager.IsBlockingUIOpen() && !TitanAudioSettingsUI.IsOpen)
                        {
                            mech.ToggleHeadlightsFromHotkey();
                        }
                        return false;
                    }
                }
            }
            catch { }
            return true;
        }

        private static bool HandleMechHeadlightPrefix(BasicVehicle vehicle, bool targetState)
        {
            if (TitanMechAttachment.TryGet(vehicle, out var mech))
            {
                bool isLocalPilot = vehicle.driverCharacterController != null && vehicle.driverCharacterController.isPlayer;
                if (isLocalPilot)
                {
                    bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                    if (!shiftHeld && !TitanMechManager.IsBlockingUIOpen() && !TitanAudioSettingsUI.IsOpen)
                    {
                        mech.ToggleHeadlightsFromHotkey();
                    }
                }
                else if (!mech.WasHeadlightToggledThisFrame())
                {
                    mech.SyncHeadlightState(targetState);
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OpenHeadLight))]
        [HarmonyPrefix]
        public static bool OnOpenHeadLightPrefix(BasicVehicle __instance)
        {
            return HandleMechHeadlightPrefix(__instance, true);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.CloseHeadLight))]
        [HarmonyPrefix]
        public static bool OnCloseHeadLightPrefix(BasicVehicle __instance)
        {
            return HandleMechHeadlightPrefix(__instance, false);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshHeadLightDisplay))]
        [HarmonyPrefix]
        public static bool OnRefreshHeadLightDisplayPrefix(BasicVehicle __instance)
        {
            if (TitanMechAttachment.TryGet(__instance, out var mech))
            {
                mech.SuppressHostVehicleHeadlights();
                mech.SyncHeadlightTransforms();
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(DrivingPanel), nameof(DrivingPanel.OpenPanel))]
        [HarmonyPrefix]
        public static bool OnDrivingPanelOpenPrefix(DrivingPanel __instance, BasicVehicle m_vehicle)
        {
            if (m_vehicle != null && TitanMechAttachment.TryGet(m_vehicle, out _))
            {
                try { __instance.ClosePanel(); } catch { }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Tire), nameof(Tire.UpdateTire))]
        [HarmonyPrefix]
        public static bool OnTireUpdateTirePrefix(Tire __instance)
        {
            if (__instance != null && TitanMechAttachment.TryGet(__instance.vehicle, out _))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Tire), nameof(Tire.OnEngineDrive))]
        [HarmonyPrefix]
        public static bool OnTireEngineDrivePrefix(Tire __instance)
        {
            if (__instance != null && TitanMechAttachment.TryGet(__instance.vehicle, out _))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Tire), nameof(Tire.UpdateTireMark))]
        [HarmonyPrefix]
        public static bool OnTireUpdateMarkPrefix(Tire __instance)
        {
            if (__instance != null && TitanMechAttachment.TryGet(__instance.vehicle, out _))
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.SpawnVehicleOnLayer))]
        [HarmonyPostfix]
        public static void OnChunkSpawnVehiclePostfix(BasicVehicle __result)
        {
            try
            {
                if (__result != null && TitanMechManager.IsMechVehicleData(__result.vehicleData))
                {
                    TitanMechManager.EnsureMechAttached(__result);
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] ChunkData.SpawnVehicleOnLayer 挂载机甲异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.AddVehicle))]
        [HarmonyPostfix]
        public static void OnAddVehiclePostfix(BasicVehicle __result)
        {
            try
            {
                if (__result != null && TitanMechManager.IsMechVehicleData(__result.vehicleData))
                {
                    TitanMechManager.EnsureMechAttached(__result);
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] InGameController.AddVehicle 挂载机甲异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.LoadPlayerVehicles))]
        [HarmonyPostfix]
        public static void OnLoadPlayerVehiclesPostfix()
        {
            try
            {
                _mechTerrainPushCooldowns.Clear();
                TitanMechManager.ScanAndAttachLiveMechs();
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] LoadPlayerVehicles 扫描挂载机甲异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.InitVehicles))]
        [HarmonyPrefix]
        public static void OnChunkInitVehiclesPrefix(ChunkData __instance)
        {
            try
            {
                TitanMechManager.RecoverStrandedChunkMechs(__instance);
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] ChunkData.InitVehicles Prefix 异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.InitVehiclesIncremental))]
        [HarmonyPrefix]
        public static void OnChunkInitVehiclesIncrementalPrefix(ChunkData __instance)
        {
            try
            {
                TitanMechManager.RecoverStrandedChunkMechs(__instance);
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] ChunkData.InitVehiclesIncremental Prefix 异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.SaveCurrentGameData))]
        [HarmonyPrefix]
        public static void OnSaveCurrentGameDataPrefix()
        {
            try
            {
                TitanMechManager.EnsureAllLiveMechsPersistedInGameData();
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] SaveCurrentGameData Prefix 异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.SaveWorldThenGameCoroutine))]
        [HarmonyPrefix]
        public static void OnSaveWorldThenGameCoroutinePrefix()
        {
            try
            {
                TitanMechManager.EnsureAllLiveMechsPersistedInGameData();
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] SaveWorldThenGameCoroutine Prefix 异常: " + ex.Message);
            }
        }

        private static bool RewriteMechInteractData(InteractData id, string carName)
        {
            if (id == null) return true;
            string s = id.interactStr ?? "";
            if (!string.IsNullOrEmpty(carName))
            {
                s = s.Replace(carName, "").Trim();
            }
            string btn = id.interactButtonName ?? "";
            if (s.IndexOf("喷涂", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("噴塗", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("Paint", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("Spray", StringComparison.OrdinalIgnoreCase) >= 0 ||
                string.Equals(btn, "VehicleSpray", StringComparison.OrdinalIgnoreCase))
            {
                id.interactStr = TitanL10n.L("3D 自由涂装", "3D 自由塗裝", "3D Paint Studio");
                return true;
            }
            if (s.IndexOf("上车", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("上車", StringComparison.Ordinal) >= 0 ||
                s.IndexOf("Enter Vehicle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("Get In", StringComparison.OrdinalIgnoreCase) >= 0 ||
                s.IndexOf("Board", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id.interactStr = TitanL10n.L("登舱驾驶", "登艙駕駛", "Board Mech");
            }
            else if (s.IndexOf("检视", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("檢視", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("Inspect", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id.interactStr = TitanL10n.L("检视机甲", "檢視機甲", "Inspect Mech");
            }
            else if (s.IndexOf("搜索", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("搜尋", StringComparison.Ordinal) >= 0 ||
                     s.IndexOf("Search", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     s.IndexOf("Trunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     s.IndexOf("Cargo", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                id.interactStr = TitanL10n.L("战术货舱", "戰術貨艙", "Cargo Bay");
            }
            else if (s.IndexOf("车辆", StringComparison.Ordinal) >= 0)
            {
                id.interactStr = TitanL10n.L2(s.Replace("车辆", "机甲"), s.Replace("车辆", "Mech"));
            }
            else
            {
                id.interactStr = TitanL10n.Tr(s);
            }
            return true;
        }

        [HarmonyPatch(typeof(InteractManager), nameof(InteractManager.AddInteractObjectData))]
        [HarmonyPrefix]
        public static void OnAddInteractObjectDataPrefix(InteractObjectData m_interactObjectData)
        {
            try
            {
                if (m_interactObjectData == null || m_interactObjectData.interactObject == null) return;
                var go = m_interactObjectData.interactObject.TryCast<GameObject>();
                if (go != null)
                {
                    var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
                    if (to != null && to.objectData != null && TitanFactoryManager.IsFactoryAttrId(to.objectData.objectAttrId))
                    {
                        TitanFactoryManager.InjectFactoryCardInteract(m_interactObjectData);
                        return;
                    }
                }
                if (!TitanMechManager.TryGetMechFromInteractObject(m_interactObjectData.interactObject, out var mech)) return;

                string carName = "";
                try
                {
                    var vd = mech.GetVehicle()?.vehicleData;
                    if (vd != null && TextManager.instance != null)
                        carName = TextManager.instance.GetText(vd.vehicleNameTextId) ?? "";
                }
                catch { }

                var list = m_interactObjectData.interactDataList;
                if (list == null) return;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    if (!RewriteMechInteractData(list[i], carName))
                    {
                        list.RemoveAt(i);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[ZedTitanMech] AddInteractObjectData 改写机甲交互异常: " + ex.Message);
            }
        }

        private static string BuildLiveMechDisplayTitle(TitanMechAttachment mech)
        {
            string baseTitle = TitanModularCatalog.BuildMechDisplayTitle(mech.Loadout);
            if (mech.IsArmorDisabled) return baseTitle + TitanL10n.L(" [装甲瘫痪·需焊补]", " [裝甲癱瘓·需焊補]", " [CRIPPLED·Weld]");
            if (mech.IsFuelDepleted) return baseTitle + TitanL10n.L(" [能源耗尽·需补能]", " [能源耗盡·需補能]", " [NO FUEL]");
            return baseTitle;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.GetDisplayName))]
        [HarmonyPostfix]
        public static void OnVehicleGetDisplayNamePostfix(BasicVehicle __instance, ref string __result)
        {
            try
            {
                if (__instance == null) return;
                if (TitanMechAttachment.TryGet(__instance, out var mech))
                {
                    __result = BuildLiveMechDisplayTitle(mech);
                }
                else if (TitanMechManager.IsMechVehicleData(__instance.vehicleData))
                {
                    __result = TitanModularCatalog.BuildMechDisplayTitle(
                        TitanModularCatalog.ParseFromVehicleData(__instance.vehicleData));
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(LootInventoryPanel), nameof(LootInventoryPanel.OpenPanel))]
        [HarmonyPrefix]
        public static void OnLootPanelOpenPrefix(InventoryData m_inventoryData, ref string m_name)
        {
            try
            {
                if (m_inventoryData != null && TitanMechManager.TryFindMechByInventory(m_inventoryData, out var mech))
                {
                    mech.SyncDynamicCargoSize(false);
                    string mechTitle = TitanModularCatalog.BuildMechCargoTitle(mech.Loadout);
                    m_name = mechTitle;
                    m_inventoryData.inventoryTitleName = mechTitle;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(LootInventoryPanel), nameof(LootInventoryPanel.OpenPanelCore))]
        [HarmonyPrefix]
        public static void OnLootPanelOpenCorePrefix(InventoryData m_inventoryData, ref string m_name)
        {
            try
            {
                if (m_inventoryData != null && TitanMechManager.TryFindMechByInventory(m_inventoryData, out var mech))
                {
                    string mechTitle = TitanModularCatalog.BuildMechCargoTitle(mech.Loadout);
                    m_name = mechTitle;
                    m_inventoryData.inventoryTitleName = mechTitle;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(LootInventoryPanel), nameof(LootInventoryPanel.SetTitle))]
        [HarmonyPrefix]
        public static void OnLootPanelSetTitlePrefix(LootInventoryPanel __instance, ref string title)
        {
            try
            {
                if (LootInventoryPanel.CurrentOpenInventoryData != null &&
                    TitanMechManager.TryFindMechByInventory(LootInventoryPanel.CurrentOpenInventoryData, out var mech))
                {
                    if (string.IsNullOrEmpty(title) || (!title.Contains("泰坦") && !title.Contains("Titan")))
                    {
                        title = TitanModularCatalog.BuildMechCargoTitle(mech.Loadout);
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(InteractUI), nameof(InteractUI.ResolveTargetInfo))]
        [HarmonyPostfix]
        public static void OnResolveTargetInfoPostfix(GameObject go, ref string title, ref string subRich, ref bool __result)
        {
            try
            {
                if (go != null && TitanMechManager.TryGetMechFromInteractObject(go, out var mech))
                {
                    title = BuildLiveMechDisplayTitle(mech);
                    __result = true;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(InteractUI), nameof(InteractUI.LateUpdateCore))]
        [HarmonyPostfix]
        public static void OnInteractUiLateUpdateCorePostfix(InteractUI __instance)
        {
            try
            {
                if (__instance == null || __instance.interactObject == null) return;
                if (!TitanMechManager.TryGetMechFromInteractObject(__instance.interactObject, out var mech)) return;
                string expected = BuildLiveMechDisplayTitle(mech);
                if (!string.Equals(__instance.headerTitlePlain, expected, StringComparison.Ordinal))
                {
                    __instance.SetHeader(expected, __instance.headerSubRich);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ToolSelectPanel), nameof(ToolSelectPanel.OpenPanel))]
        [HarmonyPrefix]
        public static void OnToolSelectOpenPrefix(ToolSelectData m_toolSelectData)
        {
            try
            {
                if (TitanInspectionPanelUI.SuppressDefaultMechToolInjection) return;
                if (m_toolSelectData?.targetGameObject != null &&
                    TitanMechManager.TryGetMechFromInteractObject(m_toolSelectData.targetGameObject, out var mech))
                {
                    m_toolSelectData.targetStr = BuildLiveMechDisplayTitle(mech);
                    var td = new ToolData();
                    td.interactStr = TitanL10n.L("打开机甲货舱与弹药仓", "開啟機甲貨艙與彈藥倉", "Open Mech Cargo & Ammo Bay");
                    td.onSelectToolAction = (Action<ToolData>)(_ =>
                    {
                        try { ToolSelectPanel._instance?.ClosePanel(false); } catch { }
                        mech.OpenCargoTrunk();
                    });
                    m_toolSelectData.AddToolData(0, td);

                    var tdEng = new ToolData();
                    tdEng.interactStr = mech.IsArmorDisabled
                        ? TitanL10n.L("引擎已锁定 [装甲瘫痪·需先焊补]", "引擎已鎖定 [裝甲癱瘓·需先焊補]", "Engine Locked [Crippled·Weld First]")
                        : (mech.IsFuelDepleted
                            ? TitanL10n.L("引擎已锁定 [能源耗尽·需补能]", "引擎已鎖定 [能源耗盡·需補能]", "Engine Locked [No Reactor Fuel]")
                            : (mech.IsEngineRunning
                                ? TitanL10n.L("关闭机甲引擎 [熄火静音]", "關閉機甲引擎 [熄火靜音]", "Shutdown Mech Reactor")
                                : TitanL10n.L("启动机甲引擎 [点火待命]", "啟動機甲引擎 [點火待命]", "Ignite Mech Reactor")));
                    tdEng.onSelectToolAction = (Action<ToolData>)(_ =>
                    {
                        try { ToolSelectPanel._instance?.ClosePanel(false); } catch { }
                        mech.ToggleEngine();
                    });
                    m_toolSelectData.AddToolData(1, tdEng);

                    int nextIdx = 2;
                    if (mech.ReactorFuelRatio < 0.98f)
                    {
                        var tdFuel = new ToolData();
                        string modeLbl = TitanPowerFuelSystem.GetActiveFuelModeLabel();
                        tdFuel.interactStr = TitanL10n.L(
                            $"★ 加注机甲能源 [当前 {mech.ReactorFuelRatio * 100f:F0}% · {modeLbl}]",
                            $"★ 加註機甲能源 [當前 {mech.ReactorFuelRatio * 100f:F0}% · {modeLbl}]",
                            $"★ Refuel Reactor [{mech.ReactorFuelRatio * 100f:F0}% · {modeLbl}]");
                        tdFuel.onSelectToolAction = (Action<ToolData>)(_ =>
                        {
                            try { ToolSelectPanel._instance?.ClosePanel(false); } catch { }
                            var invs = TitanFactoryManager.CollectAccessibleInventories(null, mech);
                            bool ok = TitanPowerFuelSystem.AutoRefuelMech(mech, invs, out string msg);
                            if (ok)
                            {
                                mech.PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.72f, 1.04f);
                                TitanNetSync.BroadcastMutation(mech);
                            }
                            TitanMechManager.ShowToast(msg, ok);
                        });
                        m_toolSelectData.AddToolData(nextIdx++, tdFuel);
                    }

                    if (mech.CurrentHullHp < mech.MaxHullHp - 1f)
                    {
                        var tdRep = new ToolData();
                        if (mech.IsArmorDisabled)
                            tdRep.interactStr = TitanL10n.L(
                                $"★ 野外应急焊补 [解除瘫痪 · 铁块×{TitanMechAttachment.FieldRepairIronCost}]",
                                $"★ 野外應急焊補 [解除癱瘓 · 鐵塊×{TitanMechAttachment.FieldRepairIronCost}]",
                                $"★ Field Weld [Clear Crippled · Iron×{TitanMechAttachment.FieldRepairIronCost}]");
                        else if (mech.CurrentHullHp < mech.MaxHullHp * TitanMechAttachment.FieldRepairMaxRatio - 1f)
                            tdRep.interactStr = TitanL10n.L(
                                $"野外应急焊补 [铁块×{TitanMechAttachment.FieldRepairIronCost} → +15%甲/上限50%]",
                                $"野外應急焊補 [鐵塊×{TitanMechAttachment.FieldRepairIronCost} → +15%甲/上限50%]",
                                $"Field Weld [Iron×{TitanMechAttachment.FieldRepairIronCost} → +15% HP/Cap 50%]");
                        else
                            tdRep.interactStr = TitanL10n.L(
                                "应急焊补已达 50% 上限 (完整大修请回龙门架)",
                                "應急焊補已達 50% 上限 (完整大修請回龍門架)",
                                "Field Weld Capped at 50% (Full Repair at Gantry)");
                        tdRep.onSelectToolAction = (Action<ToolData>)(_ =>
                        {
                            try { ToolSelectPanel._instance?.ClosePanel(false); } catch { }
                            mech.TryFieldEmergencyRepair();
                        });
                        m_toolSelectData.AddToolData(nextIdx++, tdRep);
                    }

                    var tdPaint = new ToolData();
                    tdPaint.interactStr = TitanL10n.L("★ 3D 自由涂装与痛机工坊", "★ 3D 自由塗裝與痛機工坊", "★ 3D Paint & Decal Studio");
                    tdPaint.onSelectToolAction = (Action<ToolData>)(_ =>
                    {
                        try { ToolSelectPanel._instance?.ClosePanel(false); } catch { }
                        Titan3DPaintStudio.Open(mech);
                    });
                    m_toolSelectData.AddToolData(nextIdx++, tdPaint);

                    var tdAudio = new ToolData();
                    tdAudio.interactStr = TitanL10n.L("★ 机甲音效与音量设置", "★ 機甲音效與音量設定", "★ Mech Audio & Volume Settings");
                    tdAudio.onSelectToolAction = (Action<ToolData>)(_ =>
                    {
                        try { ToolSelectPanel._instance?.ClosePanel(false); } catch { }
                        TitanAudioSettingsUI.Open();
                    });
                    m_toolSelectData.AddToolData(nextIdx++, tdAudio);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(VehicleInspectionPanel), nameof(VehicleInspectionPanel.OpenPanel), new Type[] { typeof(BasicVehicle) })]
        [HarmonyPostfix]
        public static void OnVehicleInspectionOpenPostfix(VehicleInspectionPanel __instance)
        {
            TitanInspectionPanelUI.OnInspectionPanelOpenOrRefresh(__instance);
        }

        [HarmonyPatch(typeof(VehicleInspectionPanel), nameof(VehicleInspectionPanel.RefreshDescriptionText))]
        [HarmonyPostfix]
        public static void OnVehicleInspectionRefreshDescPostfix(VehicleInspectionPanel __instance)
        {
            TitanInspectionPanelUI.OnInspectionPanelOpenOrRefresh(__instance);
        }

        private static float _pendingAcidBulletOrigDmg = -1f;

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.OnHit))]
        [HarmonyPrefix]
        public static bool OnBasicBulletHitPrefix(BasicBullet __instance, RaycastHit2D __0, ref bool __result)
        {
            _pendingAcidBulletOrigDmg = -1f;
            try
            {
                if (__instance == null) return true;
                var col = __0.collider;
                if (col == null) return true;

                if (TitanMechAttachment.TryGetTitanBulletOwner(__instance.Pointer, out var ownerVeh))
                {
                    var veh = TitanMechAttachment.ResolveVehicleFromCollider(col);
                    if (veh != null && veh == ownerVeh)
                    {
                        try { __instance.RegisterHitTarget(__0); } catch { }
                        __result = false;
                        return false;
                    }

                    var ch = col.GetComponentInParent<BasicCharacterController>();
                    if (ch != null)
                    {
                        var pilot = (__instance.fireCharacter != null ? __instance.fireCharacter.TryCast<HumanCharacterController>() : null)
                            ?? GameController.instance?.playerCharacter;
                        if (!TitanMechAttachment.IsHostileTarget(ch, pilot))
                        {
                            try { __instance.RegisterHitTarget(__0); } catch { }
                            __result = false;
                            return false;
                        }
                        if (TitanMechAttachment.HasAcidMeltDebuff(ch))
                        {
                            _pendingAcidBulletOrigDmg = __instance.bulletDamage;
                            __instance.bulletDamage *= 1.45f;
                        }
                    }

                    var to = col.GetComponentInParent<TerrainObject>();
                    if (to != null && to.isCreatedByBuilding)
                    {
                        try { __instance.EmitHitParticles(__0); } catch { }
                        try { __instance.DestroyBullet(); } catch { }
                        __result = true;
                        return false;
                    }
                    return true;
                }

                var hitVeh = TitanMechAttachment.ResolveVehicleFromCollider(col);
                if (hitVeh != null && TitanMechAttachment.TryGet(hitVeh, out var hitMech))
                {
                    var shooter = __instance.fireCharacter;
                    if (shooter != null &&
                        (shooter == hitVeh.driverCharacterController || BasicVehicle.ShouldIgnoreVehicleDamageFrom(shooter)))
                    {
                        try { __instance.RegisterHitTarget(__0); } catch { }
                        hitMech.RegisterOwnCollidersOnBullet(__instance);
                        __result = false;
                        return false;
                    }

                    // Official Factory Boss Mech style: raycast against live 2D-projected 3D armored silhouette
                    if (!hitMech.TryRayHitLiveSilhouette2D(__instance, __0, out Vector2 exactHitPoint, out Vector2 hitNormal))
                    {
                        // Bullet grazed air outside narrow waist / between legs / past barrel tip -> miss cleanly
                        try { __instance.RegisterHitTarget(__0); } catch { }
                        hitMech.RegisterOwnCollidersOnBullet(__instance);
                        __result = false;
                        return false;
                    }

                    // Solid armor hit: stop penetrating/bouncing rounds right at the exact steel surface
                    __instance.penetrateTime = 0;
                    __instance.bounceTime = 0;

                    Vector3 oldPos = __instance.transform.position;
                    __instance.transform.position = new Vector3(exactHitPoint.x, exactHitPoint.y, oldPos.z);
                    try
                    {
                        Vector2 prev2 = (Vector2)__instance.positionTemp;
                        if ((exactHitPoint - prev2).sqrMagnitude > 0.0025f && (exactHitPoint - prev2).sqrMagnitude < 400f)
                            __instance.BulletTrailEffect(prev2, exactHitPoint);
                    }
                    catch { }

                    RaycastHit2D adjHit = __0;
                    adjHit.point = exactHitPoint;
                    adjHit.normal = hitNormal;
                    try { __instance.EmitHitParticles(adjHit); } catch { }

                    float rawDamage = Mathf.Max(__instance.realDamage, __instance.bulletDamage);
                    float rawTargetWear = Mathf.Clamp(rawDamage * 0.85f, 8f, 95f);
                    float expectedWear = hitMech.ModifyIncomingDamage(rawTargetWear);
                    float hpBefore = hitVeh.vehicleBodyWorkHP;
                    try { hitVeh.OnHit(rawTargetWear, shooter); } catch { }
                    hitVeh.inVehicleCharacterDamageTakenFloat = 0f;
                    float vanillaDelta = Mathf.Max(0f, hpBefore - hitVeh.vehicleBodyWorkHP);
                    float extraWear = Mathf.Max(0f, expectedWear - vanillaDelta);
                    if (extraWear > 0.01f)
                    {
                        hitVeh.vehicleBodyWorkHP = Mathf.Max(TitanMechAttachment.ArmorDisableHpFloor, hitVeh.vehicleBodyWorkHP - extraWear);
                        if (hitVeh.bodyworkData != null)
                            hitVeh.bodyworkData.hp = hitVeh.vehicleBodyWorkHP;
                    }
                    hitMech.ClampHullFloorAndCheckDisable();
                    hitMech.OnEnemyBulletArmorImpact(exactHitPoint, Mathf.Max(vanillaDelta, expectedWear));
                    try { __instance.RegisterHitTarget(__0); } catch { }
                    hitMech.RegisterOwnCollidersOnBullet(__instance);
                    try { __instance.DestroyBullet(); } catch { }
                    __result = true;
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.OnHit))]
        [HarmonyPostfix]
        public static void OnBasicBulletHitPostfix(BasicBullet __instance)
        {
            if (_pendingAcidBulletOrigDmg >= 0f)
            {
                if (__instance != null)
                {
                    __instance.bulletDamage = _pendingAcidBulletOrigDmg;
                }
                _pendingAcidBulletOrigDmg = -1f;
            }
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.DestroyBullet))]
        [HarmonyPostfix]
        public static void OnBasicBulletDestroyPostfix(BasicBullet __instance)
        {
            if (__instance != null)
            {
                TitanMechAttachment.UnregisterTitanBullet(__instance.Pointer);
            }
        }

        [HarmonyPatch(typeof(CameraControl), nameof(CameraControl.LateUpdate))]
        [HarmonyPostfix]
        public static void OnCameraControlLateUpdatePostfix()
        {
            try
            {
                TitanMechAttachment.SyncAllActiveDistortionShields();
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // Stage 2B: Modular Custom Item Sprites, Tooltips, Base Gantry 889550 & IMGUI Shield
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(GameController), nameof(GameController.Init))]
        [HarmonyPostfix]
        public static void OnGameControllerInitPostfix()
        {
            try
            {
                TitanModularCatalog.EnsureItemsInjected();
                TitanFactoryManager.EnsureFactoryAttrInjected();
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByIntPostfix(int __0, ref Sprite __result)
        {
            try
            {
                if (TitanModularCatalog.TryGetCustomItemSprite(__0, out var sp) && sp != null)
                {
                    __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByDataPostfix(ItemData __0, ref Sprite __result)
        {
            try
            {
                if (__0 != null && TitanModularCatalog.TryGetCustomItemSprite(__0.itemId, out var sp) && sp != null)
                {
                    __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemDetailString), new Type[] { typeof(bool) })]
        [HarmonyPostfix]
        public static void OnItemDataDetailPostfix(ItemData __instance, ref string __result)
        {
            try
            {
                if (__instance == null) return;
                if (TitanModularCatalog.AmmosByItemId.TryGetValue(__instance.itemId, out var adef) && adef != null)
                {
                    int rem = TitanModularCatalog.GetCrateAmmoRemaining(__instance);
                    __result = (__result ?? "") + TitanL10n.L(
                        $"\n<color=#FBBF24>[剩余弹药/燃料: {rem} / {adef.Capacity}]</color>",
                        $"\n<color=#FBBF24>[剩餘彈藥/燃料: {rem} / {adef.Capacity}]</color>",
                        $"\n<color=#FBBF24>[Remaining Ammo/Fuel: {rem} / {adef.Capacity}]</color>");
                }
                else if (TitanModularCatalog.PartsByItemId.TryGetValue(__instance.itemId, out var pdef) && pdef != null && pdef.Slot == TitanSlotType.Torso)
                {
                    float r = TitanModularCatalog.GetTorsoHpRatio(__instance);
                    __result = (__result ?? "") + TitanL10n.L(
                        $"\n<color=#7CE89A>[躯干装甲完好度: {r * 100f:F0}%]</color>",
                        $"\n<color=#7CE89A>[軀幹裝甲完好度: {r * 100f:F0}%]</color>",
                        $"\n<color=#7CE89A>[Torso Armor Integrity: {r * 100f:F0}%]</color>");
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectRecipeDataById))]
        [HarmonyPostfix]
        public static void OnGetFactoryRecipeById(int m_terrainObjectId, ref RecipeData __result)
        {
            try
            {
                if (__result == null && TitanFactoryManager.IsFactoryAttrId(m_terrainObjectId))
                {
                    TitanFactoryManager.EnsureFactoryAttrInjected();
                    __result = TitanFactoryManager.GetFactoryRecipe();
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectAttrById))]
        [HarmonyPostfix]
        public static void OnGetFactoryAttrById(int __0, ref TerrainObjectAttr __result)
        {
            try
            {
                if (__result == null && TitanFactoryManager.IsFactoryAttrId(__0))
                {
                    TitanFactoryManager.EnsureFactoryAttrInjected();
                    __result = TitanFactoryManager.GetFactoryAttr();
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectPrefabById))]
        [HarmonyPostfix]
        public static void OnGetFactoryPrefabById(int __0, ref GameObject __result)
        {
            try
            {
                if (__result == null && TitanFactoryManager.IsFactoryAttrId(__0))
                {
                    TitanFactoryManager.EnsureFactoryAttrInjected();
                    __result = GameController.instance?.defaultTerrainObjectPrefab;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectIconSprite))]
        [HarmonyPostfix]
        public static void OnGetFactoryIconSprite(int __0, ref Sprite __result)
        {
            try
            {
                if (TitanFactoryManager.IsFactoryAttrId(__0))
                {
                    var sp = TitanFactoryManager.GetFactoryIconSprite();
                    if (sp != null) __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetAvailableTerrainObjectAttrsByTechGenre))]
        [HarmonyPostfix]
        public static void OnGetAvailableByGenrePostfix(TechGenre m_techGenre, ref Il2CppSystem.Collections.Generic.List<TerrainObjectAttr> __result)
        {
            try
            {
                if (__result == null) return;
                if (m_techGenre != TechGenre.Construction && m_techGenre != TechGenre.Electricity) return;
                TitanFactoryManager.EnsureFactoryAttrInjected();
                var attr = TitanFactoryManager.GetFactoryAttr();
                if (attr == null) return;
                for (int i = 0; i < __result.Count; i++)
                {
                    if (__result[i] != null && __result[i].id == TitanFactoryManager.FACTORY_ATTR_ID)
                        return;
                }
                __result.Add(attr);
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.GetDirectionSprites), new Type[] { typeof(TerrainObjectAttr), typeof(TerrainObjectData) })]
        [HarmonyPostfix]
        public static void OnGetFactoryDirectionSprites(TerrainObjectAttr __0, TerrainObjectData __1, ref Il2CppReferenceArray<Sprite> __result)
        {
            try
            {
                if (__0 != null && TitanFactoryManager.IsFactoryAttrId(__0.id))
                {
                    bool bp = (__1 == null) || !__1.craftFinishFlag;
                    var sp = TitanFactoryManager.GetFactoryDirectionSprite(bp);
                    if (sp != null)
                    {
                        var arr = new Il2CppReferenceArray<Sprite>(4);
                        for (int i = 0; i < 4; i++) arr[i] = sp;
                        __result = arr;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.BuildTerrainObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnBuildFactoryGhostPostfix(int __0, TerrainObject __result)
        {
            try
            {
                if (TitanFactoryManager.IsFactoryAttrId(__0) && __result != null)
                {
                    TitanFactoryManager.OnFactoryBuildGhostCreated(__result);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.canBeBuilt), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetFactoryCanBeBuilt(TerrainObjectAttr __instance, ref bool __result)
        {
            if (!__result && __instance != null && TitanFactoryManager.IsFactoryAttrId(__instance.id))
                __result = true;
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.name), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetFactoryAttrName(TerrainObjectAttr __instance, ref string __result)
        {
            if (__instance != null && TitanFactoryManager.IsFactoryAttrId(__instance.id))
                __result = TitanFactoryManager.GetFactoryName();
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.description), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetFactoryAttrDescription(TerrainObjectAttr __instance, ref string __result)
        {
            if (__instance != null && TitanFactoryManager.IsFactoryAttrId(__instance.id))
                __result = TitanFactoryManager.GetFactoryDescription();
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnBuildFinish))]
        [HarmonyPostfix]
        public static void OnFactoryBuildFinishPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
            {
                try { InteractManager.instance?.RemoveInteract(__instance.gameObject); } catch { }
                TitanFactoryManager.TrackFactoryObject(__instance);
                TitanFactoryManager.EnsureFactoryInteractRegistered(__instance);
                TitanFactoryManager.IgnoreAllMechCollisionsForFactory(__instance);
            }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.UpdateLifted))]
        [HarmonyPostfix]
        public static void OnFactoryUpdateLiftedPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
                TitanFactoryManager.SyncFactoryVisual(__instance, true);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.ApplySightColor))]
        [HarmonyPostfix]
        public static void OnFactoryApplySightColorPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
                TitanFactoryManager.SyncFactoryVisual(__instance, false);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnPushToPool))]
        [HarmonyPostfix]
        public static void OnFactoryPushToPoolPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
                TitanFactoryManager.UntrackFactoryObject(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.Init), new Type[0])]
        [HarmonyPostfix]
        public static void OnFactoryInitPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
                TitanFactoryManager.TrackFactoryObject(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.PlaceTerrainObject), new Type[] { typeof(Il2CppSystem.Object) })]
        [HarmonyPostfix]
        public static void OnFactoryPlacePostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
                TitanFactoryManager.SyncFactoryVisual(__instance, false);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.PlaceTerrainObjectWithoutCheck), new Type[0])]
        [HarmonyPostfix]
        public static void OnFactoryPlaceNoCheckPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData != null && TitanFactoryManager.IsFactoryAttrId(__instance.objectData.objectAttrId))
                TitanFactoryManager.SyncFactoryVisual(__instance, false);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.PlayerSprayPaintVehicle))]
        [HarmonyPrefix]
        public static bool OnPlayerSprayPaintVehiclePrefix(BasicVehicle __instance)
        {
            if (__instance != null && TitanMechAttachment.TryGet(__instance, out var mech))
            {
                Titan3DPaintStudio.Open(mech);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnUpdateCharacterInputPrefix(CharacterInput __instance)
        {
            if (TitanFactoryUI.ShouldBlockCharacterInput() || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.ShouldBlockCharacterInput())
            {
                if (__instance != null)
                {
                    __instance.movementInput = Vector2.zero;
                    __instance.keyboardSprintToggleFlag = false;
                    __instance.controllerSprintFlag = false;
                }
                var pc = GameController.instance?.playerCharacter;
                if (pc != null)
                {
                    pc.movementInput = Vector2.zero;
                    pc._movementInput = Vector2.zero;
                    pc.runningFrameFlag = 0;
                    try { pc.RunInput(false); } catch { }
                    if (pc.extraVelocity.sqrMagnitude < 0.01f)
                        pc.currentVelocity = Vector2.zero;
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]
        [HarmonyPrefix]
        public static bool OnTryClosePanelsPrefix(ref bool __result)
        {
            if (TitanAudioSettingsUI.IsOpen)
            {
                TitanAudioSettingsUI.Close();
                __result = true;
                return false;
            }
            if (Titan3DPaintStudio.IsOpen)
            {
                Titan3DPaintStudio.TryHandleEscape();
                __result = true;
                return false;
            }
            if (TitanFactoryUI.IsOpen)
            {
                TitanFactoryUI.Close();
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]
        [HarmonyPrefix]
        public static bool OnTryOpenPlayerPanelPrefix()
        {
            if (TitanFactoryUI.ShouldBlockPlayerPanelToggle() || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.ShouldBlockPlayerPanelToggle())
                return false;
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenPostfix(ref bool __result)
        {
            if (!__result && (TitanFactoryUI.IsOpen || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.IsOpen))
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpenExceptConsole), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenExceptConsolePostfix(ref bool __result)
        {
            if (!__result && (TitanFactoryUI.IsOpen || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.IsOpen))
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMousePostfix(ref bool __result)
        {
            if (__result && (TitanFactoryUI.ShouldBlockCharacterInput() || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.ShouldBlockCharacterInput()))
                __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsPostfix(ref bool __result)
        {
            if (__result && (TitanFactoryUI.ShouldBlockCharacterInput() || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.ShouldBlockCharacterInput()))
                __result = false;
        }

        [HarmonyPatch(typeof(CameraControl), nameof(CameraControl.canMoveCamera), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanMoveCameraPostfix(ref bool __result)
        {
            if (__result && Titan3DPaintStudio.IsOpen)
                __result = false;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseDown_Leven))]
        [HarmonyPrefix]
        public static bool OnPlayerMouseDownPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && Titan3DPaintStudio.IsOpen)
                return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseHold_Leven))]
        [HarmonyPrefix]
        public static bool OnPlayerMouseHoldPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && Titan3DPaintStudio.IsOpen)
                return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.HasRangedFireIntent))]
        [HarmonyPrefix]
        public static bool OnHasRangedFireIntentPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (__instance != null && __instance.isPlayer && Titan3DPaintStudio.IsOpen)
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(
            typeof(GraphicRaycaster),
            nameof(GraphicRaycaster.Raycast),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterRaycastPrefix(GraphicRaycaster __instance, PointerEventData __0)
        {
            if (Titan3DPaintStudio.IsOpen)
            {
                string n = __instance != null ? __instance.gameObject.name : "";
                return string.Equals(n, "ZedTitan_3DPaintStudioCanvas", StringComparison.Ordinal);
            }
            if (__0 != null && (TitanFactoryUI.IsScreenPointOverUI(__0.position) || TitanAudioSettingsUI.IsScreenPointOverUI(__0.position)))
                return false;
            return true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObject0Postfix(ref bool __result)
        {
            if (!__result && (TitanFactoryUI.IsScreenPointOverUI(Input.mousePosition) || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.IsScreenPointOverUI(Input.mousePosition)))
                __result = true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObject1Postfix(ref bool __result)
        {
            if (!__result && (TitanFactoryUI.IsScreenPointOverUI(Input.mousePosition) || Titan3DPaintStudio.IsOpen || TitanAudioSettingsUI.IsScreenPointOverUI(Input.mousePosition)))
                __result = true;
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnBeginDrag))]
        [HarmonyPostfix]
        public static void OnBasicItemUiBeginDragPostfix(BasicItemUI __instance)
        {
            try
            {
                TitanFactoryUI.NotifyItemDragBegin(__instance);
            }
            catch { }
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.DropOn))]
        [HarmonyPrefix]
        public static bool OnBasicItemUiDropOnPrefix(BasicItemUI __instance, PointerEventData __0)
        {
            try
            {
                if (TitanFactoryUI.TryHandleItemDropOnDockedAmmo(__instance, __0))
                    return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnEndDrag))]
        [HarmonyPostfix]
        public static void OnBasicItemUiEndDragPostfix()
        {
            try
            {
                TitanFactoryUI.NotifyItemDragEnd();
            }
            catch { }
        }

        // ---------------------------------------------------------------------
        // Stage 2B-34: Vehicle Spawn Sync Hooks (Channel 4 handles mod messages via TitanDirectNet)
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(ZedZone.Net.NetVehicleSync), nameof(ZedZone.Net.NetVehicleSync.HostSendSpawnTo))]
        [HarmonyPostfix]
        public static void OnHostSendVehicleSpawnToPostfix(int __1, BasicVehicle __2, bool __result)
        {
            try
            {
                TitanNetSync.OnHostSendSpawnToPostfix(__1, __2, __result);
            }
            catch { }
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetVehicleSync), nameof(ZedZone.Net.NetVehicleSync.OnClientReceiveSpawn))]
        [HarmonyPostfix]
        public static void OnClientReceiveVehicleSpawnPostfix(ZedZone.Net.MsgVehicleSpawn __0)
        {
            try
            {
                TitanNetSync.OnClientReceiveSpawnPostfix(__0);
            }
            catch { }
        }
    }
}
