using System;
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

namespace ZedRV
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public class ZedRVPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.rv";
        public const string MOD_NAME = "房车与移动小家 (ZedRV)";
        public const string MOD_VERSION = "2.1.10";

        internal static ManualLogSource LogSource;
        internal static string ModDirectory;

        internal static ConfigEntry<KeyCode> CfgRemoteKey;
        internal static ConfigEntry<KeyCode> CfgDeployPackKey;
        internal static ConfigEntry<KeyCode> CfgUpgradePanelKey;
        internal static ConfigEntry<KeyCode> CfgMusicPanelKey;
        internal static ConfigEntry<KeyCode> CfgBunkLowerKey;
        internal static ConfigEntry<bool> CfgSpawnStarterLightRv;
        internal static ConfigEntry<int> CfgLanguageMode;
        internal static ConfigEntry<int> CfgUiScaleMode;
        internal static ConfigEntry<float> CfgRoofTurretDamageMultiplier;

        private Harmony _harmony;

        internal static void LogInfo(string msg) => LogSource?.LogInfo("[ZedRV] " + msg);
        internal static void LogWarn(string msg) => LogSource?.LogWarning("[ZedRV] " + msg);
        internal static void LogError(string msg) => LogSource?.LogError("[ZedRV] " + msg);

        public override void Load()
        {
            LogSource = Log;
            ModDirectory = Path.GetDirectoryName(typeof(ZedRVPlugin).Assembly.Location);

            CfgRemoteKey = Config.Bind("Hotkeys", "RemoteControlKey", KeyCode.F7,
                "随身携带【房车智能遥控器】时，一键打开或关闭掌上遥控面板快捷键。");
            CfgDeployPackKey = Config.Bind("Hotkeys", "DeployOrPackKey", KeyCode.G,
                "驾驶房车时一键从驾驶室进入 3D 车厢（开启自动驾驶时自动保持巡航）；在车内/车外时控制重型房车 3D 液压拓展舱展开或收回。");
            CfgUpgradePanelKey = Config.Bind("Hotkeys", "UpgradeAndWaterPowerKey", KeyCode.F8,
                "可选快捷键：靠近或进入房车时直接打开车载控制台（常规请操作车内北墙终端）。");
            CfgMusicPanelKey = Config.Bind("Hotkeys", "MusicHallKey", KeyCode.U,
                "驾驶或靠近房车时，一键打开或关闭【车载音乐厅】点歌台快捷键。");
            CfgBunkLowerKey = Config.Bind("Hotkeys", "BunkBedLowerKey", KeyCode.T,
                "靠近【紧凑双层上下铺】时，选择睡下铺的快捷交互键（主交互键默认为睡上铺）。");
            CfgSpawnStarterLightRv = Config.Bind("Gameplay", "SpawnStarterLightRvOnNewWorld", true,
                "新开存档时，是否在出生点附近空地默认停放一辆轻型复古露营房车（后备箱内置房车智能遥控器/车钥匙与基础生存物资）。");
            CfgLanguageMode = Config.Bind("UI", "LanguageMode", 0,
                "界面与交互文本语言（0=跟随游戏自动识别, 1=简体中文, 2=繁體中文, 3=English）。");
            CfgUiScaleMode = Config.Bind("UI", "UiScaleMode", 0,
                "房车全套界面与字体缩放（0=随分辨率自动适配, 1=85%, 2=100%, 3=115%, 4=125%, 5=140%, 6=160%）。");
            CfgRoofTurretDamageMultiplier = Config.Bind("Gameplay", "RoofTurretDamageMultiplier", 1.0f,
                "车顶可操控重机枪塔伤害倍率（默认 1.0；可调范围 0.25~5.0）。");

            RvCatalogAndAssets.EnsureSpritesLoaded(ModDirectory);
            Rv3DMeshBuilder.StartBackgroundAssetPreload(ModDirectory);
            RvMusicSystem.EnsureLocalMusicFolder(ModDirectory);

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<RvVehicleAttachment>();
                ClassInjector.RegisterTypeInIl2Cpp<RvManager>();
            }
            catch (Exception ex)
            {
                LogWarn("IL2CPP 类型注册提示: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                _harmony.PatchAll(typeof(RvHarmonyPatches));
                LogInfo("Harmony 补丁注入成功！");
            }
            catch (Exception ex)
            {
                LogError("Harmony 补丁注入失败: " + ex);
            }

            ZedRvDirectNet.Initialize();

            try
            {
                var go = new GameObject("ZedRVManager");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.AddComponent<RvManager>();
                LogInfo($"v{MOD_VERSION} 已加载！独立4号二进制专线 / 纯真 3D 揭盖一体房车 / 车内 [B] 专属 3D 自由装修 / [G] 巡航进舱与拓展舱");
            }
            catch (Exception ex)
            {
                LogError("挂载 RvManager 失败: " + ex);
            }
        }
    }

    public static class RvHarmonyPatches
    {
        // ---------------------------------------------------------------------
        // 1. Vehicle Attach, Visual Enforcement, Grass & Armor/Spike Combat
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.Init))]
        [HarmonyPostfix]
        public static void OnVehicleInitPostfix(BasicVehicle __instance)
        {
            if (__instance != null && RvManager.TryDetectRvVehicleData(__instance.vehicleData, out string uid, out RvKind kind))
                RvManager.EnsureRvAttached(__instance, uid, kind);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.ApplyBodyVisual))]
        [HarmonyPostfix]
        public static void OnApplyBodyVisualPostfix(BasicVehicle __instance)
        {
            if (RvVehicleAttachment.TryGet(__instance, out var rv))
            {
                rv.EnforceRendererState();
                __instance.MarkVehicleVisualDirty(4);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshVehicleDisplay))]
        [HarmonyPostfix]
        public static void OnRefreshVehicleDisplayPostfix(BasicVehicle __instance)
        {
            if (RvVehicleAttachment.TryGet(__instance, out var rv)) rv.EnforceRendererState();
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshVehicleAppearance))]
        [HarmonyPostfix]
        public static void OnRefreshVehicleAppearancePostfix(BasicVehicle __instance)
        {
            if (RvVehicleAttachment.TryGet(__instance, out var rv)) rv.EnforceRendererState();
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.Update))]
        [HarmonyPostfix]
        public static void OnVehicleUpdatePostfix(BasicVehicle __instance)
        {
            if (__instance != null && __instance.initExecutedFlag && RvVehicleAttachment.TryGet(__instance, out var rv))
                rv.MaintainStandingGrassOcclusion();
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnBeginVehicleCameraRendering))]
        [HarmonyPostfix]
        public static void OnBeginVehicleCameraRenderingPostfix(Camera __1)
        {
            RvVehicleAttachment.OnBeginAnyVehicleCameraRendering(__1);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnEndVehicleCameraRendering))]
        [HarmonyPrefix]
        public static void OnEndVehicleCameraRenderingPrefix(Camera __1)
        {
            RvVehicleAttachment.OnEndAnyVehicleCameraRendering(__1);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnHit), new Type[] { typeof(float), typeof(BasicCharacterController) })]
        [HarmonyPrefix]
        public static void OnVehicleHitPrefix(BasicVehicle __instance, ref float __0)
        {
            if (RvVehicleAttachment.TryGet(__instance, out var rv))
                __0 = rv.ModifyIncomingDamage(__0);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.OnHit), new Type[] { typeof(float), typeof(BasicCharacterController) })]
        [HarmonyPostfix]
        public static void OnVehicleHitPostfix(BasicVehicle __instance)
        {
            if (RvVehicleAttachment.TryGet(__instance, out var rv) && rv.Record != null && rv.Record.HasCompositeArmor)
                __instance.inVehicleCharacterDamageTakenFloat = 0f;
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.ApplyCollisionSelfDamage))]
        [HarmonyPrefix]
        public static bool OnApplyCollisionSelfDamagePrefix(VehicleCollisionHandler __instance, ref float __0)
        {
            if (__instance?.vehicle != null && RvVehicleAttachment.TryGet(__instance.vehicle, out var rv) && rv.Record != null)
            {
                if (rv.IsInPlowZeroDamageWindow)
                {
                    __0 = 0f;
                    return false;
                }
                if (rv.HasActivePlow())
                {
                    __0 *= 0.25f;
                    rv.ConsumePlowDurability(Mathf.Clamp(__0 * 0.08f, 0.5f, 8f));
                }
                else if (rv.Record.HasCompositeArmor)
                {
                    __0 *= 0.60f;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.HandleZombieImpact))]
        [HarmonyPrefix]
        public static void OnHandleZombieImpactPrefix(VehicleCollisionHandler __instance, BasicCharacterController __0, Vector2 __1)
        {
            try
            {
                if (__instance?.vehicle == null || __0 == null || __0.isPlayer || __0.deadFlag) return;
                if (!RvVehicleAttachment.TryGet(__instance.vehicle, out var rv) || rv.Record == null) return;
                if (!rv.Record.HasFrontSpikes) return;
                if (__instance.vehicle.speedFloat < 2.2f) return;

                // Front spikes one-shot regular zombies on frontal impact
                var zc = __0.TryCast<ZombieController>();
                var hz = __0.TryCast<HordeZombieController>();
                if (zc != null || hz != null)
                {
                    Vector2 push = __instance.vehicle.realVelocity.sqrMagnitude > 0.1f
                        ? __instance.vehicle.realVelocity.normalized * 6f
                        : Vector2.right * 4f;
                    __0.OnHitByVehicle(9999f, __1, push);
                }
            }
            catch { }
        }

        internal static bool IsAnyOreObject(TerrainObject to)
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

        internal static bool IsVanillaPlainRock(TerrainObject to)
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

        internal static bool IsProtectedOreObject(TerrainObject to)
        {
            return IsAnyOreObject(to) && !IsVanillaPlainRock(to);
        }

        internal static bool IsVanillaNaturalTree(TerrainObject to)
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
                    return true;
            }
            catch { }
            return false;
        }

        internal static bool IsProtectedPlayerOrBaseBuilding(TerrainObject to)
        {
            if (to == null || to.objectData == null) return false;
            if (to.objectData.isPlayerBuilt || to.isCreatedByBuilding) return true;
            if (to.objectData.objectAttrId >= 800000) return true;
            // 任何带容器库存、门窗或室内墙体/家具的结构一律保护，防止误拆玩家利用现成建筑改造的基地
            if (to.objectData.inventoryData != null || to.objectData.inventoryData2 != null || to.objectData.inventoryData3 != null)
                return true;
            try
            {
                if (to.TryCast<TerrainObject_Furniture_Inventory>() != null ||
                    to.TryCast<TerrainObject_Furniture_Bed>() != null ||
                    to.TryCast<TerrainObject_Furniture>() != null ||
                    to.TryCast<TerrainObject_Production_Inventory>() != null ||
                    to.TryCast<TerrainObject_Production_Fridge>() != null ||
                    to.TryCast<TerrainObject_Door>() != null ||
                    to.TryCast<TerrainObject_Window>() != null ||
                    to.TryCast<TerrainObject_InsideDoor>() != null ||
                    to.TryCast<TerrainObject_InsideWall>() != null)
                {
                    return true;
                }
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

        private static bool _isRvPlowClearingNow;
        private static IntPtr _plowClearTargetPtr;
        private static float _plowClearExactDamage;

        private enum PlowObstacleKind
        {
            None = 0,
            Tree,
            PlainRock,
            Ore,
            DestructibleProp
        }

        private static PlowObstacleKind ClassifyPlowTarget(RvVehicleAttachment rv, TerrainObject to, out float exactDamage, out float durCost)
        {
            exactDamage = 0f;
            durCost = 0f;
            if (rv == null || rv.Vehicle == null || rv.Record == null || !rv.HasActivePlow()) return PlowObstacleKind.None;
            if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) return PlowObstacleKind.None;
            if (IsProtectedPlayerOrBaseBuilding(to)) return PlowObstacleKind.None;

            bool isHeavy = rv.Kind == RvKind.HeavyExpandable;
            float rawHp = to.objectData.hp;

            if (IsVanillaNaturalTree(to))
            {
                exactDamage = rawHp > 0.01f ? rawHp : 200f;
                durCost = isHeavy ? 2.0f : 2.5f;
                return PlowObstacleKind.Tree;
            }

            if (IsVanillaPlainRock(to))
            {
                if (rawHp <= 0.01f) return PlowObstacleKind.None;
                exactDamage = rawHp; // strictly <= curHp (Pitfall 15.84)
                durCost = isHeavy ? 3.2f : 4.0f;
                return PlowObstacleKind.PlainRock;
            }

            if (IsProtectedOreObject(to))
            {
                if (!rv.Record.PlowAllowMineOre || rawHp <= 0.01f) return PlowObstacleKind.None;
                exactDamage = rawHp; // strictly <= curHp (Pitfall 15.84)
                durCost = isHeavy ? 5.0f : 6.5f;
                return PlowObstacleKind.Ore;
            }

            if (to.objectData.isPlayerBuilt || to.objectData.objectAttrId >= 800000) return PlowObstacleKind.None;
            try
            {
                var attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(to.objectData.objectAttrId);
                if (attr == null || !attr.destructible || attr.isProductionObject) return PlowObstacleKind.None;
                if (attr.defaultHP > 600f) return PlowObstacleKind.None;
                float curHp = rawHp > 0.01f ? rawHp : attr.defaultHP;
                if (curHp <= 0.01f || curHp > 640f) return PlowObstacleKind.None;
                exactDamage = curHp;
                durCost = 1.5f;
                return PlowObstacleKind.DestructibleProp;
            }
            catch { }
            return PlowObstacleKind.None;
        }

        internal static bool IsEligibleForPlowClear(RvVehicleAttachment rv, TerrainObject to)
        {
            return ClassifyPlowTarget(rv, to, out _, out _) != PlowObstacleKind.None;
        }

        internal static bool TryPlowClearTerrainObject(RvVehicleAttachment rv, TerrainObject to, Vector2 moveDir, out float durCost)
        {
            PlowObstacleKind kind = ClassifyPlowTarget(rv, to, out float exactDmg, out durCost);
            if (kind == PlowObstacleKind.None) return false;

            float forceMag = kind switch
            {
                PlowObstacleKind.Tree => 6.5f,
                PlowObstacleKind.PlainRock => 7.5f,
                PlowObstacleKind.Ore => 8.0f,
                _ => 5.5f
            };
            Vector2 fDir = moveDir.sqrMagnitude > 1e-4f ? moveDir.normalized : Vector2.up;
            Vector3 hitPos = to.transform != null ? to.transform.position : rv.Vehicle.transform.position;

            bool prevClearing = _isRvPlowClearingNow;
            IntPtr prevPtr = _plowClearTargetPtr;
            float prevDmg = _plowClearExactDamage;
            try
            {
                _isRvPlowClearingNow = true;
                _plowClearTargetPtr = to.Pointer;
                _plowClearExactDamage = exactDmg;
                to.OnHit(exactDmg, fDir * forceMag, hitPos, 1f, 0);
                return true;
            }
            catch
            {
                durCost = 0f;
                return false;
            }
            finally
            {
                _isRvPlowClearingNow = prevClearing;
                _plowClearTargetPtr = prevPtr;
                _plowClearExactDamage = prevDmg;
            }
        }

        [HarmonyPatch(typeof(TerrainObject_Ore), nameof(TerrainObject_Ore.OnHit))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        public static void OnRvPlowOreHitPrefix(TerrainObject_Ore __instance, ref float __0)
        {
            if (_isRvPlowClearingNow && __instance != null && __instance.Pointer == _plowClearTargetPtr)
            {
                __0 = _plowClearExactDamage;
            }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnHit))]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.Last)]
        public static void OnRvPlowTerrainHitPrefix(TerrainObject __instance, ref float __0)
        {
            if (_isRvPlowClearingNow && __instance != null && __instance.Pointer == _plowClearTargetPtr)
            {
                __0 = _plowClearExactDamage;
            }
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyPrefix]
        public static bool OnRvHitTerrainObjectPrefix(VehicleCollisionHandler __instance, Collision2D __0, Vector2 __1)
        {
            try
            {
                if (__instance?.vehicle == null || __0?.collider == null) return true;
                if (!RvVehicleAttachment.TryGet(__instance.vehicle, out var rv)) return true;
                var to = __0.collider.GetComponent<TerrainObject>() ?? __0.collider.GetComponentInParent<TerrainObject>();
                if (to == null) return true;
                if (IsProtectedPlayerOrBaseBuilding(to)) return false;

                if (IsProtectedOreObject(to))
                {
                    if (!rv.HasActivePlow() || rv.Record == null || !rv.Record.PlowAllowMineOre)
                        return false;
                }

                if (rv.HasActivePlow() && __instance.vehicle.realVelocity.magnitude >= 1.0f && IsEligibleForPlowClear(rv, to))
                {
                    rv.EnqueueDeferredPlowClear(to, __instance.vehicle.realVelocity);
                    rv.ArmPlowZeroDamageWindow(0.45f);
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyPostfix]
        public static void OnRvHitTerrainObjectPostfix(VehicleCollisionHandler __instance, Collision2D __0, Vector2 __1, float __2)
        {
            try
            {
                if (__instance?.vehicle == null || __0?.collider == null) return;
                if (!RvVehicleAttachment.TryGet(__instance.vehicle, out var rv)) return;
                var to = __0.collider.GetComponent<TerrainObject>() ?? __0.collider.GetComponentInParent<TerrainObject>();
                if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) return;
                if (IsProtectedPlayerOrBaseBuilding(to)) return;
                if (IsProtectedOreObject(to) && (!rv.HasActivePlow() || rv.Record == null || !rv.Record.PlowAllowMineOre)) return;

                bool hasArmorKit = rv.HasActivePlow();
                float vehSpeed = __instance.vehicle.realVelocity.magnitude;

                if (hasArmorKit && vehSpeed >= 1.0f && IsEligibleForPlowClear(rv, to))
                {
                    rv.EnqueueDeferredPlowClear(to, __instance.vehicle.realVelocity);
                    rv.ArmPlowZeroDamageWindow(0.45f);
                    return;
                }

                if (IsVanillaNaturalTree(to))
                {
                    float treeThresh = hasArmorKit ? 1.1f : 1.8f;
                    if (__2 < treeThresh && vehSpeed < 1.8f) return;

                    Vector2 force = __instance.vehicle.realVelocity.sqrMagnitude > 0.1f
                        ? __instance.vehicle.realVelocity.normalized * 6f
                        : Vector2.up * 4f;
                    float curHp = to.objectData.hp > 0f ? to.objectData.hp : 200f;
                    to.OnHit(Mathf.Max(200f, curHp + 80f), force, (Vector3)__1, 1f, 0);
                    return;
                }

                if (IsVanillaPlainRock(to))
                {
                    float rockThresh = hasArmorKit ? 1.1f : 1.8f;
                    if (__2 < rockThresh && vehSpeed < 1.8f) return;

                    Vector2 force = __instance.vehicle.realVelocity.sqrMagnitude > 0.1f
                        ? __instance.vehicle.realVelocity.normalized * 7.5f
                        : Vector2.up * 5f;
                    float curHp = to.objectData.hp > 0f ? to.objectData.hp : 1600f;
                    if (curHp > 0.01f)
                    {
                        Vector3 hitPos = to.transform != null ? to.transform.position : __instance.vehicle.transform.position;
                        to.OnHit(curHp, force, hitPos, 1f, 0);
                    }
                    return;
                }

                // 保证重装房车整个 3D 建模碰撞到原版可撞碎物品（木栅栏/路标/灌木/路障/杂物）都能干脆撞碎（跳过玩家建筑与生产设备）
                if (to.objectData.isPlayerBuilt || to.objectData.objectAttrId >= 800000) return;
                var attr = to.attr ?? GameController.instance?.GetTerrainObjectAttrById(to.objectData.objectAttrId);
                if (attr == null || !attr.destructible || attr.isProductionObject) return;
                float maxCrushHp = hasArmorKit ? 480f : 260f;
                if (attr.defaultHP > maxCrushHp) return;

                float propThresh = hasArmorKit ? 1.2f : 2.0f;
                if (__2 < propThresh && vehSpeed < propThresh) return;

                Vector2 crushForce = __instance.vehicle.realVelocity.sqrMagnitude > 0.1f
                    ? __instance.vehicle.realVelocity.normalized * 5.5f
                    : Vector2.up * 3.5f;
                float curPropHp = to.objectData.hp > 0f ? to.objectData.hp : attr.defaultHP;
                if (curPropHp <= maxCrushHp + 40f)
                {
                    to.OnHit(Mathf.Max(160f, curPropHp + 60f), crushForce, (Vector3)__1, 1f, 0);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetInVehicle))]
        [HarmonyPrefix]
        public static bool OnGetInVehiclePrefix(BasicVehicle __0)
        {
            if (__0 != null && RvVehicleAttachment.TryGet(__0, out var rv))
            {
                if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
                {
                    RvManager.ShowToast(deny, true);
                    return false;
                }
                if (rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded)
                {
                    rv.CabinCtrl.AutoRetractSlideOutForDriving();
                }
                rv.EnsureNativeAutopilotConfigured();
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetInVehicle))]
        [HarmonyPostfix]
        public static void OnGetInVehiclePostfix(HumanCharacterController __instance, BasicVehicle __0)
        {
            if (__instance != null && __instance.isPlayer && __instance.isDriving &&
                __0 != null && __instance.drivingVehicle == __0 &&
                RvVehicleAttachment.TryGet(__0, out var rv))
            {
                RvManager.SafeCloseVanillaDrivingPanel();
                string gKey = RvManager.GetDeployPackKeyDisplayName();
                RvManager.ShowToast(RvL10n.L(
                    $"已进入{rv.GetDisplayTitle()}驾驶座：按 [{gKey}] 可随时进入 3D 车厢（开启自动驾驶大地图[M]标点启航后按 [{gKey}] 可边巡航边在车内休息）；走进车厢前墙按 [F] 返回驾驶室！",
                    $"已進入{rv.GetDisplayTitle()}駕駛座：按 [{gKey}] 可隨時進入 3D 車廂（開啟自動駕駛大地圖[M]標點啟航後按 [{gKey}] 可邊巡航邊在車內休息）；走進車廂前牆按 [F] 返回駕駛室！",
                    $"Driving {rv.GetDisplayTitle()}: press [{gKey}] anytime to enter the 3D cabin (keep Autopilot cruising if enabled via Map [M]); walk to the front wall and press [F] to return to the cab!"),
                    false);
            }
        }

        // ---------------------------------------------------------------------
        // 2. Chunk Spawn, Save Persistence & Vehicle Interaction Labels
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.SpawnVehicleOnLayer))]
        [HarmonyPostfix]
        public static void OnChunkSpawnVehiclePostfix(BasicVehicle __result)
        {
            if (__result != null && RvManager.TryDetectRvVehicleData(__result.vehicleData, out string uid, out RvKind kind))
                RvManager.EnsureRvAttached(__result, uid, kind);
        }

        [HarmonyPatch(typeof(ChunkData), nameof(ChunkData.InitVehicles))]
        [HarmonyPostfix]
        public static void OnChunkInitVehiclesPostfix(ChunkData __instance)
        {
            RvManager.TryWildRvSpawnForChunk(__instance);
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.AddVehicle))]
        [HarmonyPostfix]
        public static void OnAddVehiclePostfix(BasicVehicle __result)
        {
            if (__result != null && RvManager.TryDetectRvVehicleData(__result.vehicleData, out string uid, out RvKind kind))
                RvManager.EnsureRvAttached(__result, uid, kind);
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.LoadPlayerVehicles))]
        [HarmonyPostfix]
        public static void OnLoadPlayerVehiclesPostfix()
        {
            RvManager.ScanAndAttachLiveRvs();
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.SaveCurrentGameData))]
        [HarmonyPrefix]
        public static void OnSaveCurrentGameDataPrefix()
        {
            RvManager.EnsureAllLiveRvsPersistedInGameData();
            RvStatePersistence.SaveCurrentWorld();
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.SaveWorldThenGameCoroutine))]
        [HarmonyPrefix]
        public static void OnSaveWorldThenGameCoroutinePrefix()
        {
            RvManager.EnsureAllLiveRvsPersistedInGameData();
            RvStatePersistence.SaveCurrentWorld();
        }

        [HarmonyPatch(typeof(InteractManager), nameof(InteractManager.AddInteractObjectData))]
        [HarmonyPrefix]
        public static bool OnAddInteractObjectDataPrefix(InteractObjectData m_interactObjectData)
        {
            try
            {
                if (m_interactObjectData == null || m_interactObjectData.interactObject == null) return true;
                var go = m_interactObjectData.interactObject.TryCast<GameObject>();
                if (go != null)
                {
                    if ((RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret) &&
                        !Rv3DCabinController.IsCabinAnchorObject(go) &&
                        !Rv3DFurnitureManager.IsFurnAnchorObject(go))
                    {
                        var extTo = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
                        var extVeh = go.GetComponent<BasicVehicle>() ?? go.GetComponentInParent<BasicVehicle>();
                        if (extTo != null || extVeh != null)
                            return false;
                    }
                    var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
                    if (to != null && to.objectData != null)
                    {
                        if (RvManager.IsAssemblyPadAttrId(to.objectData.objectAttrId))
                        {
                            RvManager.InjectPadCardInteract(m_interactObjectData);
                            return true;
                        }
                        if (RvBunkBedSystem.IsBunkBedAttrId(to.objectData.objectAttrId))
                        {
                            RvBunkBedSystem.InjectBunkCardInteract(m_interactObjectData);
                            return true;
                        }
                        if (RvFurnitureSystem.IsCustomFurnitureAttrId(to.objectData.objectAttrId))
                        {
                            RvFurnitureSystem.InjectFurnitureCardInteract(m_interactObjectData);
                            return true;
                        }
                    }
                }
                if (RvManager.TryGetRvFromInteractObject(m_interactObjectData.interactObject, out var rv))
                {
                    if (rv.CabinCtrl != null && rv.CabinCtrl.IsLocalInsideOrRoof)
                        return false;

                    var list = m_interactObjectData.interactDataList;
                    if (list == null) return true;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var d = list[i];
                        if (d == null) continue;
                        string s = d.interactStr ?? "";
                        if (s.IndexOf("搜索", StringComparison.Ordinal) >= 0 || s.IndexOf("Search", StringComparison.OrdinalIgnoreCase) >= 0)
                            d.interactStr = RvL10n.L("房车外部货舱", "房車外部貨艙", "RV Exterior Trunk");
                        else if (s.IndexOf("检视", StringComparison.Ordinal) >= 0 || s.IndexOf("Inspect", StringComparison.OrdinalIgnoreCase) >= 0)
                            d.interactStr = RvL10n.L("检视房车车况", "檢視房車車況", "Inspect RV Status");
                    }
                    RvManager.EnsureDeployInteractRow(m_interactObjectData, rv);
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(InteractUI), nameof(InteractUI.ResolveTargetInfo))]
        [HarmonyPostfix]
        public static void OnResolveTargetInfoPostfix(GameObject go, ref string title, ref string subRich, ref bool __result)
        {
            if (go == null) return;
            if (Rv3DCabinController.TryGetAnchorInfo(go, out _, out _, out string cabTitle))
            {
                title = cabTitle;
                __result = true;
                return;
            }
            if (Rv3DFurnitureManager.TryGetAnchorLabel(go, out string f3dTitle))
            {
                title = f3dTitle;
                __result = true;
                return;
            }
            if (RvBunkBedSystem.TryGetInteractTitle(go, out string bunkTitle))
            {
                title = bunkTitle;
                __result = true;
                return;
            }
            if (RvFurnitureSystem.TryGetInteractTitle(go, out string furnTitle))
            {
                title = furnTitle;
                __result = true;
                return;
            }
            if (RvManager.TryGetRvFromInteractObject(go, out var rv))
            {
                title = rv.GetDisplayTitle();
                __result = true;
            }
        }

        [HarmonyPatch(typeof(InteractUI), nameof(InteractUI.LateUpdateCore))]
        [HarmonyPostfix]
        public static void OnInteractUiLateUpdatePostfix(InteractUI __instance)
        {
            if (__instance?.interactObject == null) return;
            var go = __instance.interactObject.TryCast<GameObject>();
            if (go != null)
            {
                if (Rv3DCabinController.TryGetAnchorInfo(go, out _, out _, out string cabTitle))
                {
                    if (!string.Equals(__instance.headerTitlePlain, cabTitle, StringComparison.Ordinal))
                        __instance.SetHeader(cabTitle, __instance.headerSubRich);
                    return;
                }
                if (Rv3DFurnitureManager.TryGetAnchorLabel(go, out string f3dTitle))
                {
                    if (!string.Equals(__instance.headerTitlePlain, f3dTitle, StringComparison.Ordinal))
                        __instance.SetHeader(f3dTitle, __instance.headerSubRich);
                    return;
                }
                if (RvBunkBedSystem.TryGetInteractTitle(go, out string bunkTitle))
                {
                    if (!string.Equals(__instance.headerTitlePlain, bunkTitle, StringComparison.Ordinal))
                        __instance.SetHeader(bunkTitle, __instance.headerSubRich);
                    return;
                }
                if (RvFurnitureSystem.TryGetInteractTitle(go, out string furnTitle))
                {
                    if (!string.Equals(__instance.headerTitlePlain, furnTitle, StringComparison.Ordinal))
                        __instance.SetHeader(furnTitle, __instance.headerSubRich);
                    return;
                }
            }
            if (RvManager.TryGetRvFromInteractObject(__instance.interactObject, out var rv))
            {
                string exp = rv.GetDisplayTitle();
                if (!string.Equals(__instance.headerTitlePlain, exp, StringComparison.Ordinal))
                    __instance.SetHeader(exp, __instance.headerSubRich);
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.GetDisplayName))]
        [HarmonyPostfix]
        public static void OnVehicleGetDisplayNamePostfix(BasicVehicle __instance, ref string __result)
        {
            if (__instance == null || !RvVehicleAttachment.TryGet(__instance, out var rv)) return;
            __result = rv.GetDisplayTitle();
        }

        [HarmonyPatch(
            typeof(LootInventoryPanel),
            nameof(LootInventoryPanel.OpenPanel),
            new Type[] { typeof(InventoryData), typeof(string), typeof(ItemRenaming.ItemRenameContext) })]
        [HarmonyPrefix]
        public static void OnLootInventoryOpenPanelPrefix(InventoryData __0, ref string __1)
        {
            if (__0 == null || string.IsNullOrEmpty(__0.inventoryId)) return;
            string rvTitle = RvManager.ResolveRvDisplayTitleByInventoryId(__0.inventoryId, out _);
            if (!string.IsNullOrEmpty(rvTitle))
            {
                __1 = rvTitle;
            }
        }

        private static int _rvInspectLayoutPanelId;
        private static Vector2 _rvInspectOrigBasicPos;
        private static Vector2 _rvInspectOrigBasicSize;
        private static Vector2 _rvInspectOrigBgPos;
        private static Vector2 _rvInspectOrigBgSize;
        private static Vector2 _rvInspectOrigCondPos;
        private static Vector2 _rvInspectOrigDescSize;
        private static VerticalWrapMode _rvInspectOrigDescVOverflow = VerticalWrapMode.Truncate;
        private static string _rvInspectLastAppliedText;
        private static float _rvInspectLastHealAt = -10f;

        private static void ApplyRvInspectionLayout(VehicleInspectionPanel panel, bool forRv)
        {
            if (panel == null) return;
            try
            {
                var rootTf = panel.transform;
                var basicRt = rootTf != null ? rootTf.Find("VehicleBasicDescription")?.GetComponent<RectTransform>() : null;
                var bgRt = rootTf != null ? rootTf.Find("VehicleConditionUIBG")?.GetComponent<RectTransform>() : null;
                var condRt = rootTf != null ? rootTf.Find("VehicleConditionUI")?.GetComponent<RectTransform>() : null;
                var desc = panel.vehicleDescriptionText;
                var descRt = desc != null ? desc.rectTransform : null;

                int pid = panel.GetInstanceID();
                if (_rvInspectLayoutPanelId != pid)
                {
                    _rvInspectLayoutPanelId = pid;
                    _rvInspectLastAppliedText = null;
                    if (basicRt != null)
                    {
                        _rvInspectOrigBasicPos = basicRt.anchoredPosition;
                        _rvInspectOrigBasicSize = basicRt.sizeDelta;
                    }
                    if (bgRt != null)
                    {
                        _rvInspectOrigBgPos = bgRt.anchoredPosition;
                        _rvInspectOrigBgSize = bgRt.sizeDelta;
                    }
                    if (condRt != null)
                    {
                        _rvInspectOrigCondPos = condRt.anchoredPosition;
                    }
                    if (descRt != null)
                    {
                        _rvInspectOrigDescSize = descRt.sizeDelta;
                    }
                    if (desc != null)
                    {
                        _rvInspectOrigDescVOverflow = desc.verticalOverflow;
                    }
                }

                if (forRv)
                {
                    const float extraH = 26f;
                    if (basicRt != null)
                    {
                        basicRt.sizeDelta = new Vector2(_rvInspectOrigBasicSize.x, _rvInspectOrigBasicSize.y + extraH);
                        basicRt.anchoredPosition = new Vector2(_rvInspectOrigBasicPos.x, _rvInspectOrigBasicPos.y - extraH * 0.5f);
                    }
                    if (bgRt != null)
                    {
                        bgRt.sizeDelta = new Vector2(_rvInspectOrigBgSize.x, Mathf.Max(200f, _rvInspectOrigBgSize.y - extraH));
                        bgRt.anchoredPosition = new Vector2(_rvInspectOrigBgPos.x, _rvInspectOrigBgPos.y - extraH * 0.5f);
                    }
                    if (condRt != null)
                    {
                        condRt.anchoredPosition = new Vector2(_rvInspectOrigCondPos.x, _rvInspectOrigCondPos.y - 10f);
                    }
                    if (descRt != null)
                    {
                        descRt.sizeDelta = new Vector2(_rvInspectOrigDescSize.x, Mathf.Max(_rvInspectOrigDescSize.y, -6f));
                    }
                }
                else
                {
                    _rvInspectLastAppliedText = null;
                    if (basicRt != null)
                    {
                        basicRt.anchoredPosition = _rvInspectOrigBasicPos;
                        basicRt.sizeDelta = _rvInspectOrigBasicSize;
                    }
                    if (bgRt != null)
                    {
                        bgRt.anchoredPosition = _rvInspectOrigBgPos;
                        bgRt.sizeDelta = _rvInspectOrigBgSize;
                    }
                    if (condRt != null)
                    {
                        condRt.anchoredPosition = _rvInspectOrigCondPos;
                    }
                    if (descRt != null)
                    {
                        descRt.sizeDelta = _rvInspectOrigDescSize;
                    }
                    if (desc != null)
                    {
                        desc.verticalOverflow = _rvInspectOrigDescVOverflow;
                        var swapMark = desc.GetComponent<UIFontSwapMark>();
                        if (swapMark != null)
                        {
                            swapMark.forceOverflow = false;
                            swapMark.originalVerticalOverflow = _rvInspectOrigDescVOverflow;
                        }
                    }
                }
            }
            catch { }
        }

        private static void ApplyRvInspectionNames(VehicleInspectionPanel panel, bool appendEnergyLine)
        {
            if (panel?.vehicle == null) return;
            if (!RvVehicleAttachment.TryGet(panel.vehicle, out var rv) || rv.Record == null)
            {
                ApplyRvInspectionLayout(panel, forRv: false);
                return;
            }

            ApplyRvInspectionLayout(panel, forRv: true);

            string rvName = rv.GetDisplayTitle();

            string hostName = null;
            try
            {
                int nameTextId = panel.vehicle.vehicleNameTextId;
                if (nameTextId <= 0 && panel.vehicle.vehicleData != null)
                    nameTextId = panel.vehicle.vehicleData.vehicleNameTextId;
                if (nameTextId > 0) hostName = TextManager.instance?.GetText(nameTextId);
            }
            catch { }

            if (panel.vehicleDescriptionText != null)
            {
                var desc = panel.vehicleDescriptionText;
                string cur = desc.text ?? "";
                if (!string.IsNullOrEmpty(hostName) && cur.IndexOf(hostName, StringComparison.Ordinal) >= 0)
                    cur = cur.Replace(hostName, rvName);

                bool hasEnergyLine = cur.IndexOf("电量:", StringComparison.Ordinal) >= 0 ||
                                     cur.IndexOf("電量:", StringComparison.Ordinal) >= 0 ||
                                     cur.IndexOf("Batt:", StringComparison.Ordinal) >= 0 ||
                                     cur.IndexOf("蓄电池:", StringComparison.Ordinal) >= 0 ||
                                     cur.IndexOf("蓄電池:", StringComparison.Ordinal) >= 0 ||
                                     cur.IndexOf("Battery:", StringComparison.Ordinal) >= 0;
                if (appendEnergyLine && !hasEnergyLine)
                {
                    float effMaxBatt = rv.EffectiveMaxBatteryWh;
                    string energy = RvL10n.L(
                        $"电量: {rv.Record.BatteryWh:F0}/{effMaxBatt:F0}Wh | 净水: {rv.Record.CleanWaterLiters:F0}/{rv.Record.MaxWaterLiters:F0}L",
                        $"電量: {rv.Record.BatteryWh:F0}/{effMaxBatt:F0}Wh | 淨水: {rv.Record.CleanWaterLiters:F0}/{rv.Record.MaxWaterLiters:F0}L",
                        $"Batt: {rv.Record.BatteryWh:F0}/{effMaxBatt:F0}Wh | Water: {rv.Record.CleanWaterLiters:F0}/{rv.Record.MaxWaterLiters:F0}L");
                    if (cur.IndexOf(rvName, StringComparison.Ordinal) >= 0)
                    {
                        int nl = cur.IndexOf('\n');
                        if (nl >= 0)
                            cur = cur.Substring(0, nl + 1) + energy + "\n" + cur.Substring(nl + 1);
                        else
                            cur = cur + "\n" + energy;
                    }
                    else
                    {
                        cur = rvName + "\n" + energy + "\n" + cur;
                    }
                }
                desc.text = cur;
                _rvInspectLastAppliedText = cur;

                try
                {
                    desc.verticalOverflow = VerticalWrapMode.Overflow;
                    bool wantVector = false;
                    try { wantVector = UIFontPolicy.VectorMode; } catch { }
                    if (wantVector)
                    {
                        try { UIFontPolicy.Apply(desc); } catch { }
                    }
                    desc.verticalOverflow = VerticalWrapMode.Overflow;
                    var swapMark = desc.GetComponent<UIFontSwapMark>();
                    if (swapMark != null)
                    {
                        swapMark.forceOverflow = true;
                        swapMark.originalVerticalOverflow = VerticalWrapMode.Overflow;
                    }
                    if (!desc.enabled) desc.enabled = true;
                    var c = desc.color;
                    if (c.a < 0.9f)
                    {
                        c.a = 1f;
                        desc.color = c;
                    }
                    desc.SetLayoutDirty();
                    desc.SetVerticesDirty();
                }
                catch { }
            }

            if (!string.IsNullOrEmpty(hostName))
            {
                try
                {
                    var allTexts = panel.gameObject.GetComponentsInChildren<Text>(true);
                    if (allTexts != null)
                    {
                        for (int i = 0; i < allTexts.Length; i++)
                        {
                            var t = allTexts[i];
                            if (t == null || t == panel.vehicleDescriptionText) continue;
                            string s = t.text;
                            if (!string.IsNullOrEmpty(s) && s.IndexOf(hostName, StringComparison.Ordinal) >= 0)
                                t.text = s.Replace(hostName, rvName);
                        }
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(VehicleInspectionPanel), nameof(VehicleInspectionPanel.OpenPanel), new Type[] { typeof(BasicVehicle) })]
        [HarmonyPostfix]
        public static void OnVehicleInspectionOpenPostfix(VehicleInspectionPanel __instance)
        {
            ApplyRvInspectionNames(__instance, appendEnergyLine: true);
        }

        [HarmonyPatch(typeof(VehicleInspectionPanel), nameof(VehicleInspectionPanel.RefreshDescriptionText))]
        [HarmonyPostfix]
        public static void OnVehicleInspectionDescPostfix(VehicleInspectionPanel __instance)
        {
            ApplyRvInspectionNames(__instance, appendEnergyLine: true);
        }

        [HarmonyPatch(typeof(VehicleInspectionPanel), nameof(VehicleInspectionPanel.Update))]
        [HarmonyPostfix]
        public static void OnVehicleInspectionUpdatePostfix(VehicleInspectionPanel __instance)
        {
            if (__instance == null || !__instance.isPanelInitialized || __instance.vehicle == null) return;
            var desc = __instance.vehicleDescriptionText;
            if (desc == null) return;
            if (!RvVehicleAttachment.TryGet(__instance.vehicle, out _)) return;

            bool broken =
                desc.verticalOverflow != VerticalWrapMode.Overflow ||
                !desc.enabled ||
                string.IsNullOrEmpty(desc.text) ||
                (!string.IsNullOrEmpty(_rvInspectLastAppliedText) && !string.Equals(desc.text, _rvInspectLastAppliedText, StringComparison.Ordinal));
            if (!broken)
            {
                try
                {
                    if (UIFontPolicy.VectorMode && UIFontPolicy.IsPixelFont(desc.font))
                        broken = true;
                }
                catch { }
            }

            if (broken && Time.unscaledTime - _rvInspectLastHealAt >= 0.15f)
            {
                _rvInspectLastHealAt = Time.unscaledTime;
                ApplyRvInspectionNames(__instance, appendEnergyLine: true);
            }
        }

        // ---------------------------------------------------------------------
        // 3. Heavy RV Assembly Pad (889905) Construction Menu Hooks
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(GameController), nameof(GameController.Init))]
        [HarmonyPostfix]
        public static void OnGameControllerInitPostfix()
        {
            RvL10n.RefreshAutoLanguageIfNeeded(force: true);
            RvManager.EnsureAssemblyPadAttrInjected();
            RvBunkBedSystem.EnsureBunkBedAttrInjected();
            RvFurnitureSystem.EnsureAllFurnitureInjected();
            RvCatalogAndAssets.EnsureRemoteItemRegistered();
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectAttrById))]
        [HarmonyPostfix]
        public static void OnGetAttrById(int __0, ref TerrainObjectAttr __result)
        {
            if (__result == null && RvManager.IsAssemblyPadAttrId(__0))
            {
                RvManager.EnsureAssemblyPadAttrInjected();
                __result = RvManager.GetAssemblyPadAttr();
            }
            else if (__result == null && RvBunkBedSystem.IsBunkBedAttrId(__0))
            {
                RvBunkBedSystem.EnsureBunkBedAttrInjected();
                __result = RvBunkBedSystem.GetBunkBedAttr();
            }
            else if (__result == null && RvFurnitureSystem.IsCustomFurnitureAttrId(__0))
            {
                RvFurnitureSystem.EnsureAllFurnitureInjected();
                __result = RvFurnitureSystem.GetAttr(__0);
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectRecipeDataById))]
        [HarmonyPostfix]
        public static void OnGetRecipeById(int m_terrainObjectId, ref RecipeData __result)
        {
            if (__result == null && RvManager.IsAssemblyPadAttrId(m_terrainObjectId))
            {
                RvManager.EnsureAssemblyPadAttrInjected();
                __result = RvManager.GetAssemblyPadRecipe();
            }
            else if (__result == null && RvBunkBedSystem.IsBunkBedAttrId(m_terrainObjectId))
            {
                RvBunkBedSystem.EnsureBunkBedAttrInjected();
                __result = RvBunkBedSystem.GetBunkBedRecipe();
            }
            else if (__result == null && RvFurnitureSystem.IsCustomFurnitureAttrId(m_terrainObjectId))
            {
                RvFurnitureSystem.EnsureAllFurnitureInjected();
                __result = RvFurnitureSystem.GetRecipe(m_terrainObjectId);
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectPrefabById))]
        [HarmonyPostfix]
        public static void OnGetPrefabById(int __0, ref GameObject __result)
        {
            if (__result == null && RvManager.IsAssemblyPadAttrId(__0))
            {
                RvManager.EnsureAssemblyPadAttrInjected();
                __result = GameController.instance?.defaultTerrainObjectPrefab;
            }
            else if (__result == null && RvBunkBedSystem.IsBunkBedAttrId(__0))
            {
                RvBunkBedSystem.EnsureBunkBedAttrInjected();
                __result = GameController.instance?.defaultTerrainObjectPrefab;
            }
            else if (__result == null && RvFurnitureSystem.IsCustomFurnitureAttrId(__0))
            {
                RvFurnitureSystem.EnsureAllFurnitureInjected();
                var gc = GameController.instance;
                if (gc?.terrainObjectPrefabDic != null && gc.terrainObjectPrefabDic.TryGetValue(__0, out var pf) && pf != null)
                    __result = pf;
                else
                    __result = gc?.defaultTerrainObjectPrefab;
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectIconSprite))]
        [HarmonyPostfix]
        public static void OnGetIconSprite(int __0, ref Sprite __result)
        {
            if (RvManager.IsAssemblyPadAttrId(__0) && RvCatalogAndAssets.AssemblyPadSprite != null)
                __result = RvCatalogAndAssets.AssemblyPadSprite;
            else if (RvBunkBedSystem.IsBunkBedAttrId(__0) && RvCatalogAndAssets.BunkBedIconSprite != null)
                __result = RvCatalogAndAssets.BunkBedIconSprite;
            else if (RvFurnitureSystem.IsCustomFurnitureAttrId(__0))
            {
                var sp = RvFurnitureSystem.GetIconSpriteForId(__0);
                if (sp != null) __result = sp;
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetAvailableTerrainObjectAttrsByTechGenre))]
        [HarmonyPostfix]
        public static void OnGetAvailableByGenre(TechGenre m_techGenre, ref Il2CppSystem.Collections.Generic.List<TerrainObjectAttr> __result)
        {
            if (__result == null || m_techGenre != TechGenre.Construction) return;
            RvManager.EnsureAssemblyPadAttrInjected();
            RvBunkBedSystem.EnsureBunkBedAttrInjected();
            RvFurnitureSystem.EnsureAllFurnitureInjected();
            bool hasPad = false;
            bool hasBunk = false;
            for (int i = 0; i < __result.Count; i++)
            {
                var it = __result[i];
                if (it == null) continue;
                if (it.id == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID) hasPad = true;
                else if (it.id == RvCatalogAndAssets.BUNK_BED_ATTR_ID) hasBunk = true;
            }
            if (!hasPad)
            {
                var padAttr = RvManager.GetAssemblyPadAttr();
                if (padAttr != null) __result.Add(padAttr);
            }
            if (!hasBunk)
            {
                var bunkAttr = RvBunkBedSystem.GetBunkBedAttr();
                if (bunkAttr != null) __result.Add(bunkAttr);
            }
            RvFurnitureSystem.AppendAvailableConstructionAttrs(__result);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.GetDirectionSprites), new Type[] { typeof(TerrainObjectAttr), typeof(TerrainObjectData) })]
        [HarmonyPostfix]
        public static void OnGetDirectionSprites(TerrainObjectAttr __0, TerrainObjectData __1, ref Il2CppReferenceArray<Sprite> __result)
        {
            if (__0 == null) return;
            if (RvManager.IsAssemblyPadAttrId(__0.id) && RvCatalogAndAssets.AssemblyPadSprite != null)
            {
                var arr = new Il2CppReferenceArray<Sprite>(4);
                for (int i = 0; i < 4; i++) arr[i] = RvCatalogAndAssets.AssemblyPadSprite;
                __result = arr;
                return;
            }
            if (RvBunkBedSystem.IsBunkBedAttrId(__0.id))
            {
                RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
                if (RvCatalogAndAssets.BunkBedDirSprites[0] != null)
                {
                    var arr = new Il2CppReferenceArray<Sprite>(4);
                    for (int i = 0; i < 4; i++)
                        arr[i] = RvCatalogAndAssets.BunkBedDirSprites[i] ?? RvCatalogAndAssets.BunkBedDirSprites[0];
                    __result = arr;
                }
                return;
            }
            if (RvFurnitureSystem.IsCustomFurnitureAttrId(__0.id))
            {
                var sprites = RvFurnitureSystem.GetDirectionSpritesForId(__0.id);
                if (sprites != null && sprites[0] != null)
                {
                    var arr = new Il2CppReferenceArray<Sprite>(4);
                    for (int i = 0; i < 4; i++)
                        arr[i] = sprites[i] ?? sprites[0];
                    __result = arr;
                }
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.BuildTerrainObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnBuildTerrainObject(int __0, TerrainObject __result)
        {
            if (__result == null) return;
            if (RvManager.IsAssemblyPadAttrId(__0) && __result.spriteRenderer != null && RvCatalogAndAssets.AssemblyPadSprite != null)
                __result.spriteRenderer.sprite = RvCatalogAndAssets.AssemblyPadSprite;
            else if (RvBunkBedSystem.IsBunkBedAttrId(__0))
                RvBunkBedSystem.ApplyBunkBedVisual(__result);
            else if (RvFurnitureSystem.IsCustomFurnitureAttrId(__0))
                RvFurnitureSystem.ApplyFurnitureVisualAndSetup(__result);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnBuildFinish))]
        [HarmonyPostfix]
        public static void OnBuildFinish(TerrainObject __instance)
        {
            if (__instance?.objectData != null)
            {
                if (RvManager.IsAssemblyPadAttrId(__instance.objectData.objectAttrId) &&
                    __instance.spriteRenderer != null && RvCatalogAndAssets.AssemblyPadSprite != null)
                {
                    __instance.spriteRenderer.sprite = RvCatalogAndAssets.AssemblyPadSprite;
                }
                else if (RvBunkBedSystem.IsBunkBedAttrId(__instance.objectData.objectAttrId))
                {
                    RvBunkBedSystem.ApplyBunkBedVisual(__instance);
                }
                else if (RvFurnitureSystem.IsCustomFurnitureAttrId(__instance.objectData.objectAttrId))
                {
                    RvFurnitureSystem.ApplyFurnitureVisualAndSetup(__instance);
                }
            }
            RvManager.NotifyTerrainObjectChanged(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnPushToPool))]
        [HarmonyPostfix]
        public static void OnPushToPool(TerrainObject __instance)
        {
            if (__instance?.objectData != null)
            {
                if (RvManager.IsAssemblyPadAttrId(__instance.objectData.objectAttrId))
                    RvManager.UntrackPad(__instance);
                else if (RvBunkBedSystem.IsBunkBedAttrId(__instance.objectData.objectAttrId))
                    RvBunkBedSystem.UntrackBunkBed(__instance);
                else if (RvFurnitureSystem.IsCustomFurnitureAttrId(__instance.objectData.objectAttrId))
                    RvFurnitureSystem.UntrackFurniture(__instance);
            }
            RvManager.NotifyTerrainObjectRemoved(__instance);
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.canBeBuilt), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnPadCanBeBuilt(TerrainObjectAttr __instance, ref bool __result)
        {
            if (!__result && __instance != null &&
                (RvManager.IsAssemblyPadAttrId(__instance.id) || RvBunkBedSystem.IsBunkBedAttrId(__instance.id) || RvFurnitureSystem.IsCustomFurnitureAttrId(__instance.id)))
                __result = true;
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.name), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnPadName(TerrainObjectAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (RvManager.IsAssemblyPadAttrId(__instance.id)) __result = RvManager.GetAssemblyPadName();
            else if (RvBunkBedSystem.IsBunkBedAttrId(__instance.id)) __result = RvBunkBedSystem.GetBunkBedName();
            else if (RvFurnitureSystem.IsCustomFurnitureAttrId(__instance.id) && RvFurnitureSystem.TryGetDef(__instance.id, out var fDef)) __result = fDef.GetName();
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.description), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnPadDesc(TerrainObjectAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (RvManager.IsAssemblyPadAttrId(__instance.id)) __result = RvManager.GetAssemblyPadDesc();
            else if (RvBunkBedSystem.IsBunkBedAttrId(__instance.id)) __result = RvBunkBedSystem.GetBunkBedDesc();
            else if (RvFurnitureSystem.IsCustomFurnitureAttrId(__instance.id) && RvFurnitureSystem.TryGetDef(__instance.id, out var fDef)) __result = fDef.GetDesc();
        }

        // ---------------------------------------------------------------------
        // 4. Indoor Shelter Claim + Micro-Grid Power + IMGUI Clickthrough Shield
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(IndoorArbiter), nameof(IndoorArbiter.Apply))]
        [HarmonyPrefix]
        public static void OnIndoorArbiterApplyPrefix()
        {
            if (RvManager.IsLocalPlayerInsideAnyRv)
            {
                IndoorArbiter.s_buildingClaim = true;
                if (GameController.instance != null) GameController.instance.isPlayerInHouse = true;
            }
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.IsInBuilding), new Type[] { typeof(Vector2) })]
        [HarmonyPostfix]
        public static void OnMapIsInBuildingPostfix(Vector2 __0, ref bool __result)
        {
            if (!__result && RvManager.IsWorldPositionInsideAnyParkedRv(__0))
                __result = true;
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.IsInBuilding), new Type[] { typeof(Vector3) })]
        [HarmonyPostfix]
        public static void OnInGameIsInBuildingPostfix(Vector3 __0, ref bool __result)
        {
            if (!__result && RvManager.IsWorldPositionInsideAnyParkedRv(new Vector2(__0.x, __0.y)))
                __result = true;
        }

        [HarmonyPatch(typeof(WeatherController), nameof(WeatherController.IsShelteredFromSky), new Type[] { typeof(HumanCharacterController) })]
        [HarmonyPostfix]
        public static void OnIsShelteredFromSkyPostfix(HumanCharacterController __0, ref bool __result)
        {
            if (!__result && __0 != null && RvManager.IsWorldPositionShelteredByAnyParkedRv(__0.transform.position))
                __result = true;
        }

        [HarmonyPatch(typeof(TerrainObject_Production_Fridge), nameof(TerrainObject_Production_Fridge.IsPoweredNow))]
        [HarmonyPostfix]
        public static void OnFridgeIsPoweredNowPostfix(TerrainObject_Production_Fridge __instance, ref bool __result)
        {
            if (!__result && __instance?.objectData != null &&
                RvManager.IsWorldPositionPoweredByAnyParkedRv(__instance.transform.position, __instance.objectData.zLayer))
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(ProductionManager), nameof(ProductionManager.SolveElectricGrids))]
        [HarmonyPostfix]
        public static void OnSolveElectricGridsPostfix()
        {
            RvManager.PowerAllParkedRvConsumers();
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]
        [HarmonyPrefix]
        public static bool OnTryClosePanelsPrefix(ref bool __result)
        {
            if (RvHudAndUpgradeUI.IsAnyModalOpen)
            {
                RvHudAndUpgradeUI.CloseAllModals();
                __result = true;
                return false;
            }
            if (RvHudAndUpgradeUI.RemotePanelOpen)
            {
                RvHudAndUpgradeUI.CloseRemotePanel();
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]
        [HarmonyPrefix]
        public static bool OnTryOpenPlayerPanelPrefix()
        {
            if (RvHudAndUpgradeUI.IsAnyModalOpen)
            {
                RvHudAndUpgradeUI.CloseAllModals();
                RvHudAndUpgradeUI.SuppressPlayerPanelBrief(0.18f);
                return false;
            }
            if (RvHudAndUpgradeUI.RemotePanelOpen)
            {
                RvHudAndUpgradeUI.CloseRemotePanel();
                RvHudAndUpgradeUI.SuppressPlayerPanelBrief(0.18f);
                return false;
            }
            if (RvHudAndUpgradeUI.ShouldSuppressPlayerPanelOpen())
                return false;
            try
            {
                var pp = PlayerPanel._instance;
                var lp = LootInventoryPanel._instance;
                bool ppActive = pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy;
                bool lpActive = lp != null && lp.gameObject != null && lp.gameObject.activeInHierarchy;
                if (!ppActive && lpActive)
                {
                    lp.ClosePanel();
                    RvHudAndUpgradeUI.SuppressPlayerPanelBrief(0.18f);
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(
            typeof(GraphicRaycaster),
            nameof(GraphicRaycaster.Raycast),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterRaycastPrefix(PointerEventData __0)
        {
            if (RvManager.IsVanillaBlockingUIOpen()) return true;
            if (__0 != null && RvHudAndUpgradeUI.IsScreenPointOverUI(__0.position)) return false;
            if (RvHudAndUpgradeUI.IsAnyModalOpen) return false;
            return true;
        }

        [HarmonyPatch(
            typeof(EventSystem),
            nameof(EventSystem.RaycastAll),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnEventSystemRaycastAllPrefix(PointerEventData __0)
        {
            if (RvManager.IsVanillaBlockingUIOpen()) return true;
            if (__0 != null && RvHudAndUpgradeUI.IsScreenPointOverUI(__0.position)) return false;
            if (RvHudAndUpgradeUI.IsAnyModalOpen) return false;
            return true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOver0Postfix(ref bool __result)
        {
            if (!__result && RvHudAndUpgradeUI.ShouldBlockWorldPointer()) __result = true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOver1Postfix(ref bool __result)
        {
            if (!__result && RvHudAndUpgradeUI.ShouldBlockWorldPointer()) __result = true;
        }

        [HarmonyPatch(typeof(MouseController), nameof(MouseController.IsMouseOverUI))]
        [HarmonyPostfix]
        public static void OnMouseIsOverUIPostfix(ref bool __result)
        {
            if (!__result && (Rv3DDecorateMode.IsActive || RvHudAndUpgradeUI.ShouldBlockWorldPointer())) __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMousePostfix(ref bool __result)
        {
            if (__result && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret)) __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsPostfix(ref bool __result)
        {
            if (__result && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret)) __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenPostfix(ref bool __result)
        {
            if (!__result && (RvHudAndUpgradeUI.IsAnyModalOpen || Rv3DPaintStudio.IsOpen)) __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpenExceptConsole), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenExceptConsolePostfix(ref bool __result)
        {
            if (!__result && (RvHudAndUpgradeUI.IsAnyModalOpen || Rv3DPaintStudio.IsOpen)) __result = true;
        }

        [HarmonyPatch(typeof(CameraControl), nameof(CameraControl.canMoveCamera), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanMoveCameraPostfix(ref bool __result)
        {
            if (__result && Rv3DPaintStudio.IsOpen) __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnUpdateCharacterInputPrefix()
        {
            if (Rv3DPaintStudio.IsOpen) return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseDown_Leven))]
        [HarmonyPrefix]
        public static bool OnPlayerMouseDownPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret)) return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseHold_Leven))]
        [HarmonyPrefix]
        public static bool OnPlayerMouseHoldPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret)) return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.HasRangedFireIntent))]
        [HarmonyPrefix]
        public static bool OnHasRangedFireIntentPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (__instance != null && __instance.isPlayer && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.Fire))]
        [HarmonyPrefix]
        public static bool OnPlayerFirePrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret)) return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMeleeWeaponFireHold))]
        [HarmonyPrefix]
        public static bool OnPlayerMeleeHoldPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && (RvHudAndUpgradeUI.ShouldBlockWorldPointer() || Rv3DDecorateMode.IsActive || RvRoofTurretSystem.IsLocalInTurret)) return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHit))]
        [HarmonyPrefix]
        public static void OnHumanCharacterOnHitPrefix(HumanCharacterController __instance, ref float __0, Vector2 __1)
        {
            try
            {
                if (__instance != null && __instance.isPlayer)
                    __0 = RvRoofTurretSystem.ModifyPlayerIncomingDamage(__instance, __0, __1);
            }
            catch { }
        }

        [HarmonyPatch(typeof(GOAPAgent), nameof(GOAPAgent.SetThreatData))]
        [HarmonyPrefix]
        public static bool OnGoapSetThreatDataPrefix(GOAPAgent __instance, BasicCharacterController __0)
        {
            try
            {
                if (__instance == null || __0 == null) return true;
                var hc = __0.TryCast<HumanCharacterController>();
                if (hc != null && RvManager.IsPlayerHiddenByClosedRvShutters(hc, out var hidingRv))
                {
                    if (hidingRv?.CabinCtrl != null && !hidingRv.CabinCtrl.IsWorldPointInsideCabin(__instance.transform.position))
                        return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(GOAPAgent), nameof(GOAPAgent.ReceiveThreatData))]
        [HarmonyPrefix]
        public static bool OnGoapReceiveThreatDataPrefix(GOAPAgent __instance, GOAPAgent.ThreatData __0)
        {
            try
            {
                if (__instance == null || __0 == null || __0.character == null) return true;
                var hc = __0.character.TryCast<HumanCharacterController>();
                if (hc != null && RvManager.IsPlayerHiddenByClosedRvShutters(hc, out var hidingRv))
                {
                    if (hidingRv?.CabinCtrl != null && !hidingRv.CabinCtrl.IsWorldPointInsideCabin(__instance.transform.position))
                        return false;
                }
            }
            catch { }
            return true;
        }

        // ---------------------------------------------------------------------
        // 5. Roof Build Block & Cabin Interior Placement Clamp + Voxel Block
        // ---------------------------------------------------------------------

        private static bool TryInterceptVanillaBuildPanelOpen()
        {
            if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof)
            {
                if (Rv3DDecorateMode.WasToggledRecently)
                    return false;
                if (Rv3DDecorateMode.IsActive)
                {
                    Rv3DDecorateMode.Close();
                    return false;
                }
                var rv = RvManager.LocalPlayerCurrentRv;
                if (rv != null && rv.CabinCtrl != null)
                {
                    if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
                    {
                        RvManager.ShowToast(deny, true);
                        return false;
                    }
                    Rv3DDecorateMode.Open(rv);
                    return false;
                }
            }
            return true;
        }

        [HarmonyPatch(typeof(ConstructionPanel), nameof(ConstructionPanel.OpenPanel))]
        [HarmonyPrefix]
        public static bool OnConstructionPanelOpenPrefix()
        {
            return TryInterceptVanillaBuildPanelOpen();
        }

        [HarmonyPatch(typeof(BuildPanel), nameof(BuildPanel.OpenPanel))]
        [HarmonyPrefix]
        public static bool OnBuildPanelOpenPrefix()
        {
            return TryInterceptVanillaBuildPanelOpen();
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.CanPlace), new Type[0])]
        [HarmonyPostfix]
        public static void OnTerrainObjectCanPlacePostfix(TerrainObject __instance, ref bool __result)
        {
            if (__result && !RvManager.ValidateTerrainObjectPlacement(__instance, out _))
                __result = false;
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.PlaceTerrainObject), new Type[] { typeof(Il2CppSystem.Object) })]
        [HarmonyPrefix]
        public static bool OnTerrainObjectPlacePrefix(TerrainObject __instance)
        {
            if (!RvManager.ValidateTerrainObjectPlacement(__instance, out string reason))
            {
                RvManager.ShowToast(reason, true);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.PlaceTerrainObject), new Type[] { typeof(Il2CppSystem.Object) })]
        [HarmonyPostfix]
        public static void OnTerrainObjectPlacePostfix(TerrainObject __instance)
        {
            RvManager.NotifyTerrainObjectChanged(__instance);
        }

        [HarmonyPatch(typeof(VoxelBuildTool), nameof(VoxelBuildTool.Activate), new Type[0])]
        [HarmonyPrefix]
        public static bool OnVoxelBuildActivate0Prefix()
        {
            if (RvManager.IsLocalPlayerOnAnyRvRoof)
            {
                RvManager.ShowToast(RvL10n.L(
                    "在房车车顶上无法开启方块建造！",
                    "在房車車頂上無法開啟方塊建造！",
                    "Cannot activate Voxel Build Tool on the RV roof!"), true);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(VoxelBuildTool), nameof(VoxelBuildTool.Activate), new Type[] { typeof(byte) })]
        [HarmonyPrefix]
        public static bool OnVoxelBuildActivate1Prefix()
        {
            if (RvManager.IsLocalPlayerOnAnyRvRoof)
            {
                RvManager.ShowToast(RvL10n.L(
                    "在房车车顶上无法开启方块建造！",
                    "在房車車頂上無法開啟方塊建造！",
                    "Cannot activate Voxel Build Tool on the RV roof!"), true);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(VoxelBuildTool), nameof(VoxelBuildTool.ClientRequestPlaceBatched))]
        [HarmonyPrefix]
        public static bool OnVoxelClientRequestPlaceBatchedPrefix(
            Il2CppSystem.Collections.Generic.List<VoxelBuildTool.StrokeCell> __0,
            ref bool __result)
        {
            if (RvManager.IsVoxelStrokeBlockedByAnyRv(__0, out string reason))
            {
                RvManager.ShowToast(reason, true);
                __result = false;
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------
        // 6. Physical Remote Item (889906): Icons, Text, QuickBar & DoubleClick
        // ---------------------------------------------------------------------

        private static bool IsRemoteShortcut(ShortcutData sd)
        {
            if (sd == null) return false;
            if (sd.id == RvCatalogAndAssets.REMOTE_ITEM_ID) return true;
            return sd.itemData != null && sd.itemData.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID;
        }

        private static bool TryActivateRemoteFromItem()
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || !GameController.initFinishFlag) return false;
            if (!RvCatalogAndAssets.PlayerHasRemoteItem(player))
            {
                RvManager.ShowToast(RvL10n.L(
                    "随身背包里没有【房车智能遥控器】！可在车内壁挂终端免费补领，或空手制作。",
                    "隨身背包裡沒有【房車智慧遙控器】！可在車內壁掛終端免費補領，或空手製作。",
                    "No [RV Smart Remote] in inventory! Claim free at cabin wall terminal or hand-craft one."), true);
                return false;
            }
            var preferred = RvManager.GetContextRvForPlayer(player);
            RvHudAndUpgradeUI.ToggleRemotePanel(preferred);
            return true;
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByIdPostfix(int __0, ref Sprite __result)
        {
            if (__0 == RvCatalogAndAssets.REMOTE_ITEM_ID && RvCatalogAndAssets.RemoteItemSprite != null)
                __result = RvCatalogAndAssets.RemoteItemSprite;
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByDataPostfix(ItemData __0, ref Sprite __result)
        {
            if (__0 != null && __0.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID && RvCatalogAndAssets.RemoteItemSprite != null)
                __result = RvCatalogAndAssets.RemoteItemSprite;
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.ItemName), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnRemoteItemNamePostfix(ItemAttr __instance, ref string __result)
        {
            if (__instance != null && __instance.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
                __result = RvCatalogAndAssets.GetRemoteName();
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.ItemDescription), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnRemoteItemDescPropPostfix(ItemAttr __instance, ref string __result)
        {
            if (__instance != null && __instance.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
                __result = RvCatalogAndAssets.GetRemoteDesc();
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[0])]
        [HarmonyPostfix]
        public static void OnRemoteItemDesc0Postfix(ItemAttr __instance, ref string __result)
        {
            if (__instance != null && __instance.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
                __result = RvCatalogAndAssets.GetRemoteDesc();
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[] { typeof(string) })]
        [HarmonyPostfix]
        public static void OnRemoteItemDesc1Postfix(ItemAttr __instance, ref string __result)
        {
            if (__instance != null && __instance.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
                __result = RvCatalogAndAssets.GetRemoteDesc();
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemDetailString), new Type[] { typeof(bool) })]
        [HarmonyPostfix]
        public static void OnItemGetDetailStringPostfix(ItemData __instance, ref string __result)
        {
            if (__instance != null && __instance.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
                __result = RvCatalogAndAssets.AppendLiveRvTelemetryToRemoteTooltip(__result);
        }

        [HarmonyPatch(typeof(ShortcutManager), nameof(ShortcutManager.GetIconSprite), new Type[] { typeof(ShortcutData) })]
        [HarmonyPostfix]
        public static void OnShortcutGetIconSpritePostfix(ShortcutData __0, ref Sprite __result)
        {
            if (IsRemoteShortcut(__0) && RvCatalogAndAssets.RemoteItemSprite != null)
                __result = RvCatalogAndAssets.RemoteItemSprite;
        }

        private static float _lastWeaponSlotWarnAt = -10f;

        [HarmonyPatch(typeof(ShortcutUI), nameof(ShortcutUI.Refresh))]
        [HarmonyPostfix]
        public static void OnShortcutRefreshPostfix(ShortcutUI __instance)
        {
            try
            {
                if (__instance != null && IsRemoteShortcut(__instance.shortcutData))
                {
                    if (__instance.shortcutData.cookState >= 0)
                    {
                        __instance.shortcutData.cookState = -1;
                    }
                    if (__instance.iconImage != null)
                    {
                        __instance.iconImage.preserveAspect = true;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ShortcutUI), nameof(ShortcutUI.SetShortcut), new Type[] { typeof(ItemData) })]
        [HarmonyPrefix]
        public static bool OnShortcutSetItemPrefix(ShortcutUI __instance, ItemData __0, ref bool __result)
        {
            if (__0 == null || __0.itemId != RvCatalogAndAssets.REMOTE_ITEM_ID) return true;
            if (__instance == null || __instance.shortcutData == null) return true;

            if (__instance.TryCast<ShortcutUI_WeaponSlot>() != null)
            {
                if (Time.unscaledTime - _lastWeaponSlotWarnAt > 0.35f)
                {
                    _lastWeaponSlotWarnAt = Time.unscaledTime;
                    RvManager.ShowToast(RvL10n.L(
                        "房车智能遥控器不是武器，请拖入普通数字快捷栏！",
                        "房車智能遙控器不是武器，請拖入普通數字快捷欄！",
                        "RV Smart Remote is not a weapon — drag it to a normal number hotbar slot!"), true);
                }
                __result = false;
                return false;
            }

            int cookBucket = -1;
            try
            {
                if (ItemManager.instance != null)
                    cookBucket = ItemManager.instance.GetCookStateBucket(__0);
            }
            catch { cookBucket = -1; }

            __instance.shortcutData.id = RvCatalogAndAssets.REMOTE_ITEM_ID;
            __instance.shortcutData.actionType = ActionType.Item;
            __instance.shortcutData.itemData = __0;
            __instance.shortcutData.cookState = cookBucket;

            try { __instance.Refresh(); } catch { }
            try { ShortcutPanel._instance?.ClearDuplicateBindings(__instance); } catch { }
            try { if (__instance.iconImage != null) __instance.iconImage.preserveAspect = true; } catch { }
            // 返回 false 与原版 ShortcutUI.SetShortcut 一致，防止 BasicItemUI.DropOn 误判为消耗并销毁钥匙
            __result = false;
            return false;
        }

        [HarmonyPatch(typeof(ShortcutPanel), nameof(ShortcutPanel.SelectShotcut), new Type[] { typeof(ShortcutUI) })]
        [HarmonyPrefix]
        public static bool OnShortcutPanelSelectPrefix(ShortcutUI __0)
        {
            if (__0 == null || !IsRemoteShortcut(__0.shortcutData)) return true;
            // Allow right-click to keep vanilla unbind/menu behavior; left-click opens Remote Terminal
            if (Input.GetMouseButtonUp(1) || Input.GetMouseButton(1)) return true;
            TryActivateRemoteFromItem();
            return false;
        }

        [HarmonyPatch(typeof(ShortcutManager), nameof(ShortcutManager.SelectShortcut), new Type[] { typeof(ShortcutData) })]
        [HarmonyPrefix]
        public static bool OnSelectShortcutPrefix(ShortcutData __0)
        {
            if (!IsRemoteShortcut(__0)) return true;
            TryActivateRemoteFromItem();
            return false;
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnRightMouseButtonDoubleClick))]
        [HarmonyPrefix]
        public static bool OnItemRightDoubleClickPrefix(BasicItemUI __instance, ref bool __result)
        {
            var idata = __instance?.itemdata ?? __instance?.itemdataTemp;
            if (idata != null && idata.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
            {
                TryActivateRemoteFromItem();
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnLeftMouseButtonDoubleClick))]
        [HarmonyPrefix]
        public static bool OnItemLeftDoubleClickPrefix(BasicItemUI __instance, ref bool __result)
        {
            var idata = __instance?.itemdata ?? __instance?.itemdataTemp;
            if (idata != null && idata.itemId == RvCatalogAndAssets.REMOTE_ITEM_ID)
            {
                TryActivateRemoteFromItem();
                __result = true;
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------
        // 7. Unmanned Remote RC & Autopilot Scoped-Driver Hooks
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.HasLocalDriver))]
        [HarmonyPostfix]
        public static void OnAutopilotHasLocalDriverPostfix(VehicleAutopilot __instance, ref bool __result)
        {
            if (!__result && __instance?.vehicle != null &&
                RvVehicleAttachment.TryGet(__instance.vehicle, out var rv) &&
                rv.IsRemoteAutopilotActive && !rv.IsParked)
            {
                __result = true;
            }
        }

        public struct AutopilotFixState
        {
            public bool InjectedDriver;
            public RvVehicleAttachment.AutopilotScopedBoundsState Bounds;
        }

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.FixedUpdate))]
        [HarmonyPrefix]
        public static void OnAutopilotFixedUpdatePrefix(VehicleAutopilot __instance, out AutopilotFixState __state)
        {
            __state = default;
            var veh = __instance?.vehicle;
            if (veh == null || !RvVehicleAttachment.TryGet(veh, out var rv)) return;

            // 让房车智能驾驶在合理窄道下正常通过（避免过度放大的 3D 尺寸把标准马路判死），结束后立即恢复原值绝不影响其他车辆
            rv.BeginAutopilotCompactBounds(out __state.Bounds);

            if (!rv.IsRemoteAutopilotActive || rv.IsParked) return;
            if (veh.driverCharacterController != null) return;

            var player = GameController.instance?.playerCharacter;
            if (player == null || player.isDriving) return;

            veh.driverCharacterController = player;
            player.drivingVehicle = veh;
            __state.InjectedDriver = true;
        }

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.FixedUpdate))]
        [HarmonyFinalizer]
        public static void OnAutopilotFixedUpdateFinalizer(VehicleAutopilot __instance, AutopilotFixState __state)
        {
            var veh = __instance?.vehicle;
            if (__state.Bounds.Applied && veh != null && RvVehicleAttachment.TryGet(veh, out var rv))
            {
                rv.EndAutopilotCompactBounds(__state.Bounds);
            }
            if (!__state.InjectedDriver) return;
            var player = GameController.instance?.playerCharacter;
            if (player != null && player.drivingVehicle == veh)
                player.drivingVehicle = null;
            if (veh != null && veh.driverCharacterController == player)
                veh.driverCharacterController = null;
        }

        [HarmonyPatch(typeof(AutopilotSensors), nameof(AutopilotSensors.IsHard))]
        [HarmonyPostfix]
        public static void OnAutopilotSensorIsHardPostfix(AutopilotSensors __instance, Collider2D __0, ref bool __result)
        {
            if (!__result || __instance?.vehicle == null || __0 == null) return;
            if (!RvVehicleAttachment.TryGet(__instance.vehicle, out var rv)) return;
            try
            {
                if (rv.IsExteriorHullCollider(__0) || __0.transform.IsChildOf(rv.Vehicle.transform))
                {
                    __result = false;
                    return;
                }
                var to = __0.GetComponent<TerrainObject>() ?? __0.GetComponentInParent<TerrainObject>();
                if (to != null && rv.IsTerrainObjectRammableByAutopilot(to))
                {
                    __result = false;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(AutopilotSensors), nameof(AutopilotSensors.IsRammable))]
        [HarmonyPostfix]
        public static void OnAutopilotSensorIsRammablePostfix(AutopilotSensors __instance, Collider2D __0, ref bool __result)
        {
            if (__result || __instance?.vehicle == null || __0 == null) return;
            if (!RvVehicleAttachment.TryGet(__instance.vehicle, out var rv)) return;
            try
            {
                var to = __0.GetComponent<TerrainObject>() ?? __0.GetComponentInParent<TerrainObject>();
                if (to != null && rv.IsTerrainObjectRammableByAutopilot(to))
                {
                    __result = true;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.Arrive))]
        [HarmonyPostfix]
        public static void OnAutopilotArrivePostfix(VehicleAutopilot __instance)
        {
            if (__instance?.vehicle != null &&
                RvVehicleAttachment.TryGet(__instance.vehicle, out var rv) &&
                rv.IsRemoteAutopilotActive)
            {
                rv.OnRemoteAutopilotArrived();
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.FixedUpdate))]
        [HarmonyPrefix]
        public static void OnBasicVehicleFixedUpdatePrefix(BasicVehicle __instance, out bool __state)
        {
            __state = false;
            if (__instance == null || !RvVehicleAttachment.TryGet(__instance, out var rv) || rv.IsParked) return;
            if (!rv.IsRemoteAutopilotActive && !rv.IsManualRcDrivingActive) return;

            bool activelyDriving = rv.IsRemoteAutopilotActive ||
                (rv.IsManualRcDrivingActive && (Mathf.Abs(rv.RcThrottle) > 0.05f || Mathf.Abs(rv.RcSteer) > 0.05f) && !rv.RcHandbrake);

            if (activelyDriving)
            {
                if (__instance.m_rigidbody != null)
                {
                    if (__instance.m_rigidbody.bodyType != RigidbodyType2D.Dynamic)
                        __instance.m_rigidbody.bodyType = RigidbodyType2D.Dynamic;
                    if (__instance.m_rigidbody.IsSleeping())
                        __instance.m_rigidbody.WakeUp();
                }
                __instance.handbrakeInputFrame = -999;

                if ((rv.IsRemoteAutopilotActive || Mathf.Abs(rv.RcThrottle) > 0.05f) && !rv.IsEngineRunning())
                {
                    if (!rv.TryAutoRestartEngineDuringRc(out string failReason))
                    {
                        RvManager.StopKeyboardRcCapture();
                        if (!string.IsNullOrEmpty(failReason)) RvManager.ShowToast(failReason, true);
                        return;
                    }
                }
            }

            if (rv.IsManualRcDrivingActive)
            {
                __instance.accelerationFloat = rv.RcThrottle;
                __instance.steeringFloat = rv.RcSteer;
                if (rv.RcHandbrake) __instance.handbrakeInputFrame = Time.frameCount;
                else if (activelyDriving) __instance.handbrakeInputFrame = -999;
            }

            if (__instance.driverCharacterController == null)
            {
                var player = GameController.instance?.playerCharacter;
                if (player != null && !player.isDriving)
                {
                    __instance.driverCharacterController = player;
                    player.drivingVehicle = __instance;
                    __state = true;
                }
            }
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.FixedUpdate))]
        [HarmonyFinalizer]
        public static void OnBasicVehicleFixedUpdateFinalizer(BasicVehicle __instance, bool __state)
        {
            if (!__state) return;
            var player = GameController.instance?.playerCharacter;
            if (player != null && player.drivingVehicle == __instance)
                player.drivingVehicle = null;
            if (__instance != null && __instance.driverCharacterController == player)
                __instance.driverCharacterController = null;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.UpdateDriving))]
        [HarmonyPrefix]
        public static void OnBasicVehicleUpdateDrivingPrefix(BasicVehicle __instance)
        {
            if (__instance == null || !RvVehicleAttachment.TryGet(__instance, out var rv) || rv.IsParked) return;
            if (!rv.IsManualRcDrivingActive) return;

            __instance.accelerationFloat = rv.RcThrottle;
            __instance.steeringFloat = rv.RcSteer;
            if (rv.RcHandbrake) __instance.handbrakeInputFrame = Time.frameCount;
            else if (Mathf.Abs(rv.RcThrottle) > 0.05f || Mathf.Abs(rv.RcSteer) > 0.05f)
                __instance.handbrakeInputFrame = -999;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnUpdateCharacterInputPrefix(CharacterInput __instance)
        {
            if (!RvManager.IsRcKeyboardCaptureActive) return true;
            if (__instance != null) __instance.movementInput = Vector2.zero;
            return false;
        }

        // ---------------------------------------------------------------------
        // 8. Custom Deploy/Pack Prompt Keycap & Hotkey Dispatch on InteractUI
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetButtonKeycodeName), new Type[] { typeof(string) })]
        [HarmonyPrefix]
        public static bool OnGetButtonKeycodeName1Prefix(string __0, ref string __result)
        {
            if (string.Equals(__0, RvManager.RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = RvManager.GetDeployPackKeyDisplayName();
                return false;
            }
            if (string.Equals(__0, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "Z";
                return false;
            }
            if (string.Equals(__0, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = RvBunkBedSystem.GetLowerKeyDisplayName();
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "Y";
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "T";
                return false;
            }
            if (string.Equals(__0, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "T";
                return false;
            }
            if (string.Equals(__0, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "V";
                return false;
            }
            if (string.Equals(__0, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "Y";
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetButtonKeycodeName), new Type[] { typeof(string), typeof(bool) })]
        [HarmonyPrefix]
        public static bool OnGetButtonKeycodeName2Prefix(string __0, ref string __result)
        {
            if (string.Equals(__0, RvManager.RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = RvManager.GetDeployPackKeyDisplayName();
                return false;
            }
            if (string.Equals(__0, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "Z";
                return false;
            }
            if (string.Equals(__0, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = RvBunkBedSystem.GetLowerKeyDisplayName();
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "Y";
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "T";
                return false;
            }
            if (string.Equals(__0, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "T";
                return false;
            }
            if (string.Equals(__0, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "V";
                return false;
            }
            if (string.Equals(__0, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = "Y";
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetButtonDown), new Type[] { typeof(string) })]
        [HarmonyPrefix]
        public static bool OnGetButtonDownPrefix(string __0, ref bool __result)
        {
            if (string.Equals(__0, RvManager.RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           Time.unscaledTime - RvManager.LastDeployPackAt >= 0.45f &&
                           ZedRVPlugin.CfgDeployPackKey != null &&
                           Input.GetKeyDown(ZedRVPlugin.CfgDeployPackKey.Value);
                return false;
            }
            if (string.Equals(__0, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           Input.GetKeyDown(KeyCode.Z);
                return false;
            }
            if (string.Equals(__0, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           ZedRVPlugin.CfgBunkLowerKey != null &&
                           Input.GetKeyDown(ZedRVPlugin.CfgBunkLowerKey.Value);
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !Rv3DDecorateMode.IsActive &&
                           Input.GetKeyDown(KeyCode.Y);
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !Rv3DDecorateMode.IsActive &&
                           Input.GetKeyDown(KeyCode.T);
                return false;
            }
            if (string.Equals(__0, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !RvRoofTurretSystem.IsLocalInTurret &&
                           Input.GetKeyDown(KeyCode.T);
                return false;
            }
            if (string.Equals(__0, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           Input.GetKeyDown(KeyCode.V);
                return false;
            }
            if (string.Equals(__0, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !Rv3DDecorateMode.IsActive &&
                           Input.GetKeyDown(KeyCode.Y);
                return false;
            }
            if (RvManager.IsActiveRvDeployHotkeyBlockingVanillaKey(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetButton), new Type[] { typeof(string) })]
        [HarmonyPrefix]
        public static bool OnGetButtonPrefix(string __0, ref bool __result)
        {
            if (string.Equals(__0, RvManager.RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           ZedRVPlugin.CfgDeployPackKey != null &&
                           Input.GetKey(ZedRVPlugin.CfgDeployPackKey.Value);
                return false;
            }
            if (string.Equals(__0, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           Input.GetKey(KeyCode.Z);
                return false;
            }
            if (string.Equals(__0, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           ZedRVPlugin.CfgBunkLowerKey != null &&
                           Input.GetKey(ZedRVPlugin.CfgBunkLowerKey.Value);
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !Rv3DDecorateMode.IsActive &&
                           Input.GetKey(KeyCode.Y);
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !Rv3DDecorateMode.IsActive &&
                           Input.GetKey(KeyCode.T);
                return false;
            }
            if (string.Equals(__0, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !RvRoofTurretSystem.IsLocalInTurret &&
                           Input.GetKey(KeyCode.T);
                return false;
            }
            if (string.Equals(__0, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           Input.GetKey(KeyCode.V);
                return false;
            }
            if (string.Equals(__0, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = !RvManager.IsRcKeyboardCaptureActive &&
                           !RvManager.IsVanillaBlockingUIOpen() &&
                           !Rv3DDecorateMode.IsActive &&
                           Input.GetKey(KeyCode.Y);
                return false;
            }
            if (RvManager.IsActiveRvDeployHotkeyBlockingVanillaKey(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetButtonUp), new Type[] { typeof(string) })]
        [HarmonyPrefix]
        public static bool OnGetButtonUpPrefix(string __0, ref bool __result)
        {
            if (RvManager.IsActiveRvDeployHotkeyBlockingVanillaKey(__0))
            {
                __result = false;
                return false;
            }
            return true;
        }

        private static void AddUniqueButtonName(Il2CppSystem.Collections.Generic.List<string> list, string name)
        {
            if (list != null && !string.IsNullOrEmpty(name) && !list.Contains(name))
                list.Add(name);
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetButtonNamesByKeycode), new Type[] { typeof(KeyCode) })]
        [HarmonyPostfix]
        public static void OnGetButtonNamesByKeycodePostfix(KeyCode __0, Il2CppSystem.Collections.Generic.List<string> __result)
        {
            if (__result == null || __0 == KeyCode.None) return;

            KeyCode deployKc = ZedRVPlugin.CfgDeployPackKey != null ? ZedRVPlugin.CfgDeployPackKey.Value : KeyCode.G;
            if (__0 == deployKc)
                AddUniqueButtonName(__result, RvManager.RV_DEPLOY_BUTTON_NAME);
            if (__0 == KeyCode.Z)
                AddUniqueButtonName(__result, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME);
            if (__0 == KeyCode.V)
                AddUniqueButtonName(__result, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME);

            KeyCode bunkKc = ZedRVPlugin.CfgBunkLowerKey != null ? ZedRVPlugin.CfgBunkLowerKey.Value : KeyCode.T;
            if (__0 == bunkKc)
                AddUniqueButtonName(__result, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME);
            if (__0 == KeyCode.T)
            {
                AddUniqueButtonName(__result, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME);
                AddUniqueButtonName(__result, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME);
            }
            if (__0 == KeyCode.Y)
            {
                AddUniqueButtonName(__result, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME);
                AddUniqueButtonName(__result, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.Throw), new Type[] { typeof(Vector3) })]
        [HarmonyPrefix]
        public static bool OnHumanCharacterThrowPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (__instance != null && __instance.isPlayer &&
                (RvManager.IsThrowSuppressedByRvAction() || RvManager.IsActiveRvDeployHotkeyBlockingVanillaKey("Throw")))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetKeyMap), new Type[] { typeof(string) })]
        [HarmonyPrefix]
        public static bool OnGetKeyMap1Prefix(string __0, ref KeyCode __result)
        {
            if (string.Equals(__0, RvManager.RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = ZedRVPlugin.CfgDeployPackKey != null ? ZedRVPlugin.CfgDeployPackKey.Value : KeyCode.G;
                return false;
            }
            if (string.Equals(__0, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.Z;
                return false;
            }
            if (string.Equals(__0, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = ZedRVPlugin.CfgBunkLowerKey != null ? ZedRVPlugin.CfgBunkLowerKey.Value : KeyCode.T;
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.Y;
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.T;
                return false;
            }
            if (string.Equals(__0, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.T;
                return false;
            }
            if (string.Equals(__0, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.V;
                return false;
            }
            if (string.Equals(__0, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.Y;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.GetKeyMap), new Type[] { typeof(string), typeof(bool) })]
        [HarmonyPrefix]
        public static bool OnGetKeyMap2Prefix(string __0, ref KeyCode __result)
        {
            if (string.Equals(__0, RvManager.RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = ZedRVPlugin.CfgDeployPackKey != null ? ZedRVPlugin.CfgDeployPackKey.Value : KeyCode.G;
                return false;
            }
            if (string.Equals(__0, RvManager.RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.Z;
                return false;
            }
            if (string.Equals(__0, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = ZedRVPlugin.CfgBunkLowerKey != null ? ZedRVPlugin.CfgBunkLowerKey.Value : KeyCode.T;
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_DISMANTLE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.Y;
                return false;
            }
            if (string.Equals(__0, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.T;
                return false;
            }
            if (string.Equals(__0, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.T;
                return false;
            }
            if (string.Equals(__0, RvManager.RV_PASSENGER_SEAT_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.V;
                return false;
            }
            if (string.Equals(__0, RvRespawnAnchorSystem.RV_BED_RESPAWN_BUTTON_NAME, StringComparison.Ordinal))
            {
                __result = KeyCode.Y;
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------
        // 9. Official VehicleSprayPanel & 3D/2.5D Projection Paint Bridge
        // ---------------------------------------------------------------------

        public struct SnapshotSuspendState
        {
            public bool Active;
            public float PrevEnabled;
            public Texture PrevTex;
        }

        [HarmonyPatch(
            typeof(BasicVehicle),
            nameof(BasicVehicle.CaptureCanonicalSnapshot))]
        [HarmonyPrefix]
        public static void OnCaptureCanonicalSnapshotPrefix(BasicVehicle __instance, out SnapshotSuspendState __state)
        {
            __state = default;
            if (__instance == null || !RvVehicleAttachment.TryGet(__instance, out var rv)) return;
            rv.PrepareForCanonicalSnapshot(out float prevEn, out Texture prevTex);
            __state = new SnapshotSuspendState
            {
                Active = true,
                PrevEnabled = prevEn,
                PrevTex = prevTex,
            };
        }

        [HarmonyPatch(
            typeof(BasicVehicle),
            nameof(BasicVehicle.CaptureCanonicalSnapshot))]
        [HarmonyFinalizer]
        public static void OnCaptureCanonicalSnapshotFinalizer(BasicVehicle __instance, Il2CppStructArray<Color> __0, SnapshotSuspendState __state)
        {
            if (!__state.Active || __instance == null) return;
            if (RvVehicleAttachment.TryGet(__instance, out var rv))
                rv.FinishCanonicalSnapshot(__state.PrevEnabled, __state.PrevTex, __0);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshVehiclePaint))]
        [HarmonyPostfix]
        public static void OnRefreshVehiclePaintPostfix(BasicVehicle __instance)
        {
            if (__instance != null && RvVehicleAttachment.TryGet(__instance, out var rv))
                rv.SyncOfficialVehiclePaint();
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.RefreshPaintProjectionParams))]
        [HarmonyPostfix]
        public static void OnRefreshPaintProjectionParamsPostfix(BasicVehicle __instance)
        {
            if (__instance != null && RvVehicleAttachment.TryGet(__instance, out var rv))
                rv.SyncOfficialVehiclePaint();
        }

        [HarmonyPatch(typeof(VehicleSprayPanel), nameof(VehicleSprayPanel.GetChargeUnits))]
        [HarmonyPostfix]
        public static void OnSprayGetChargeUnitsPostfix(VehicleSprayPanel __instance, ref int __result)
        {
            if (RvManager.IsActiveFreeSprayPanel(__instance))
                __result = 0;
        }

        [HarmonyPatch(typeof(VehicleSprayPanel), nameof(VehicleSprayPanel.RefreshCostText))]
        [HarmonyPrefix]
        public static bool OnSprayRefreshCostTextPrefix(VehicleSprayPanel __instance)
        {
            if (!RvManager.IsActiveFreeSprayPanel(__instance)) return true;
            if (__instance.costText != null)
                __instance.costText.text = RvL10n.L(
                    "房车涂装工坊 · 免费随心创作（支持手绘 / 导入图片 / 贴纸）",
                    "房車塗裝工坊 · 免費隨心創作（支援手繪 / 匯入圖片 / 貼紙）",
                    "RV Paint Studio · Free Creation (Draw / Import / Decals)");
            return false;
        }

        [HarmonyPatch(typeof(VehicleSprayPanel), nameof(VehicleSprayPanel.OnConfirmClicked))]
        [HarmonyPrefix]
        public static bool OnSprayConfirmClickedPrefix(VehicleSprayPanel __instance)
        {
            if (!RvManager.IsActiveFreeSprayPanel(__instance)) return true;

            try
            {
                var veh = __instance.vehicle;
                if (veh == null || veh.vehicleData == null) return false;

                veh.vehicleData.paintTextureDataID = __instance.workingBaseCoatID ?? "";
                veh.vehicleData.decalDataList = __instance.BuildDecalDataList();

                try { ZedZone.Net.NetPaintTextureSync.EnsurePublishedForVehicle(veh.vehicleData); } catch { }
                try { ZedZone.Net.NetVehicleSync.HostBroadcastVehiclePaint(veh); } catch { }
                try
                {
                    if (!string.IsNullOrEmpty(__instance.draftKey))
                        SprayPaintDraftStore.RemoveDecalDraft(__instance.draftKey);
                }
                catch { }

                try { veh.RefreshVehiclePaint(); } catch { }

                try
                {
                    var ac = AudioController.instance;
                    if (ac != null && ac.sprayPaintAudioClips != null && ac.sprayPaintAudioClips.Length > 0)
                        ac.Play(ac.sprayPaintAudioClips[UnityEngine.Random.Range(0, ac.sprayPaintAudioClips.Length)]);
                }
                catch { }

                __instance.confirmedFlag = true;
                try { __instance.onApplied?.Invoke(); } catch { }
                __instance.ClosePanel();
                RvStatePersistence.SaveCurrentWorld();

                if (RvVehicleAttachment.TryGet(veh, out var rv))
                    RvManager.ShowToast(RvL10n.L(
                        $"已为「{rv.GetDisplayTitle()}」应用官方 DIY 喷漆与贴纸涂装！（3D 车身已同步生效）",
                        $"已為「{rv.GetDisplayTitle()}」套用官方 DIY 噴漆與貼紙塗裝！（3D 車身已同步生效）",
                        $"Applied official DIY spray & decals to [{rv.GetDisplayTitle()}] (3D chassis synced)!"), true);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("应用房车免费自由喷漆失败: " + ex.Message);
            }
            return false;
        }

        [HarmonyPatch(typeof(VehicleSprayPanel), nameof(VehicleSprayPanel.ClosePanel))]
        [HarmonyPostfix]
        public static void OnSprayClosePanelPostfix()
        {
            if (RvManager.IsFreeRvSpraySessionActive)
                RvManager.ClearFreeSpraySession();
        }

        // ---------------------------------------------------------------------
        // 10. In-Cab Autopilot Power Support & Lock/Whitelist Access Control
        // NOTE: Never hook PlayerRequestDriverSeat / PlayerRequestPassengerSeat
        // (both are 7-byte jump thunks); hook NetVehicleSync.RequestSeat &
        // OnHostReceiveSeatRequest plus BasicVehicle.Player* methods instead.
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.HasPackPower))]
        [HarmonyPostfix]
        public static void OnVehicleHasPackPowerPostfix(BasicVehicle __instance, ref bool __result)
        {
            if (__result || __instance == null) return;
            if (!RvVehicleAttachment.TryGet(__instance, out var rv) || rv.IsParked) return;
            if (__instance.vehicleBodyWorkHP <= 0f) return;

            bool isElec = false;
            try
            {
                isElec = GameController.instance != null && __instance.vehicleData != null &&
                         GameController.instance.IsElectricVehicleId(__instance.vehicleData.vehicleId);
            }
            catch { }
            if (isElec) return;

            if (__instance.fuelTankData == null || __instance.fuelTankData.fuel <= 0.01f) return;
            var eng = __instance.vehicleData != null ? __instance.vehicleData.GetPartDataByPartType(VehiclePartType.Engine) : null;
            if (eng != null && eng.hp <= 0f) return;
            if (__instance.batteryData != null && !__instance.batteryData.CanStartEngine()) return;

            __result = true;
        }

        private static bool CheckLocalVehicleSecurity(BasicVehicle veh)
        {
            if (veh == null || !RvVehicleAttachment.TryGet(veh, out var rv)) return true;
            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.PlayerGetInVehicle))]
        [HarmonyPrefix]
        public static bool OnPlayerGetInVehicleSecurityPrefix(BasicVehicle __instance)
        {
            return CheckLocalVehicleSecurity(__instance);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.PlayerSearchVehicle))]
        [HarmonyPrefix]
        public static bool OnPlayerSearchVehicleSecurityPrefix(BasicVehicle __instance)
        {
            return CheckLocalVehicleSecurity(__instance);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.PlayerInspectVehicle))]
        [HarmonyPrefix]
        public static bool OnPlayerInspectVehicleSecurityPrefix(BasicVehicle __instance)
        {
            return CheckLocalVehicleSecurity(__instance);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.PlayerSprayPaintVehicle))]
        [HarmonyPrefix]
        public static bool OnPlayerSprayPaintVehicleSecurityPrefix(BasicVehicle __instance)
        {
            if (!CheckLocalVehicleSecurity(__instance)) return false;
            if (__instance != null && RvVehicleAttachment.TryGet(__instance, out var rv))
            {
                Rv3DPaintStudio.Open(rv);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetVehicleSync), nameof(ZedZone.Net.NetVehicleSync.RequestSeat))]
        [HarmonyPrefix]
        public static bool OnNetVehicleRequestSeatPrefix(BasicVehicle __0, int __1)
        {
            if (__0 == null || !RvVehicleAttachment.TryGet(__0, out var rv)) return true;
            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return false;
            }
            if (rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded)
            {
                rv.CabinCtrl.AutoRetractSlideOutForDriving();
            }
            rv.EnsureNativeAutopilotConfigured();
            return true;
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetVehicleSync), nameof(ZedZone.Net.NetVehicleSync.OnHostReceiveSeatRequest))]
        [HarmonyPrefix]
        public static bool OnHostReceiveSeatRequestPrefix(ZedZone.Net.MsgVehicleSeatRequest __0, LiteNetLib.NetPeer __1)
        {
            try
            {
                if (__0 == null || !__0.enter) return true;
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs == null) return true;
                if (!nvs.HostTryGetVehicleByNetId(__0.netId, out BasicVehicle veh) || veh == null) return true;
                if (!RvVehicleAttachment.TryGet(veh, out var rv)) return true;

                if (!RvSecuritySystem.CanPeerAccess(rv, __1, out string deny))
                {
                    RvSecuritySystem.SendDenyToPeer(__1, deny);
                    return false;
                }
            }
            catch { }
            return true;
        }

        // ---------------------------------------------------------------------
        // 12. Compact Bunk Bed (889912): 4-Dir Sprites, Dual Sleep & Co-Sleep
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.Init))]
        [HarmonyPrefix]
        public static void OnTerrainObjectInitPrefix(TerrainObject __instance)
        {
            if (__instance != null)
                RvFurnitureSystem.OnBeforeFurnitureInit(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.Init))]
        [HarmonyPostfix]
        public static void OnTerrainObjectInitBunkPostfix(TerrainObject __instance)
        {
            if (__instance != null)
            {
                RvBunkBedSystem.ApplyBunkBedVisual(__instance);
                RvFurnitureSystem.ApplyFurnitureVisualAndSetup(__instance);
            }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnPlayerEnterRange))]
        [HarmonyPostfix]
        public static void OnTerrainObjectEnterRangeBunkPostfix(TerrainObject __instance)
        {
            if (__instance != null)
            {
                if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret)
                    return;
                RvBunkBedSystem.EnsureBunkEnterRangeInteract(__instance);
                RvFurnitureSystem.EnsureFurnitureEnterRangeInteract(__instance);
            }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.StartSleeping))]
        [HarmonyPrefix]
        public static void OnHumanStartSleepingPrefix(
            HumanCharacterController __instance,
            float __0,
            ref Vector3 __1,
            ref int __2,
            ref float __3)
        {
            RvBunkBedSystem.OnBeforeCharacterStartSleeping(__instance, __0, ref __1, ref __2, ref __3);
            Rv3DCabinController.OnBeforeCharacterStartSleeping(__instance, __0, ref __1, ref __2, ref __3);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.StartSleeping))]
        [HarmonyPostfix]
        public static void OnHumanStartSleepingPostfix(HumanCharacterController __instance)
        {
            RvBunkBedSystem.OnAfterCharacterStartSleeping(__instance);
            Rv3DCabinController.OnAfterCharacterStartSleeping(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.Wakeup))]
        [HarmonyPostfix]
        public static void OnHumanWakeupPostfix(HumanCharacterController __instance)
        {
            RvBunkBedSystem.OnAfterCharacterWakeup(__instance);
            Rv3DCabinController.OnAfterCharacterWakeup(__instance);
        }

        // ---------------------------------------------------------------------
        // 13. Custom RV Dashboard HUD (Suppress Vanilla DrivingPanel for RVs)
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(DrivingPanel), nameof(DrivingPanel.OpenPanel))]
        [HarmonyPrefix]
        public static bool OnDrivingPanelOpenPrefix(DrivingPanel __instance, BasicVehicle m_vehicle)
        {
            if (m_vehicle != null && RvVehicleAttachment.TryGet(m_vehicle, out _))
            {
                try { __instance.ClosePanel(); } catch { }
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------
        // 14. Cabin Armored Wall Ballistics (Only Open Windows / Doors Passable)
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.Init))]
        [HarmonyPostfix]
        public static void OnBasicBulletInitPostfix(BasicBullet __instance)
        {
            RvCabinBallistics.OnBulletInitPostfix(__instance);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.FixedUpdate))]
        [HarmonyPrefix]
        public static bool OnBasicBulletFixedUpdatePrefix(BasicBullet __instance)
        {
            return RvCabinBallistics.OnBulletFixedUpdatePrefix(__instance);
        }

        [HarmonyPatch(typeof(BasicBullet), "UpdateHitCheck", new Type[0])]
        [HarmonyPostfix]
        public static void OnBasicBulletUpdateHitCheckPostfix(BasicBullet __instance, ref RaycastHit2D __result)
        {
            RvCabinBallistics.OnBulletUpdateHitCheckPostfix(__instance, ref __result);
        }

        [HarmonyPatch(typeof(BasicBullet), "OnHit", new Type[] { typeof(RaycastHit2D) })]
        [HarmonyPrefix]
        public static bool OnBasicBulletOnHitPrefix(BasicBullet __instance, RaycastHit2D __0, ref bool __result)
        {
            return RvCabinBallistics.OnBulletOnHitPrefix(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.DestroyBullet))]
        [HarmonyPrefix]
        public static void OnBasicBulletDestroyPrefix(BasicBullet __instance)
        {
            RvCabinBallistics.OnBulletDestroyPrefix(__instance);
        }

        [HarmonyPatch(typeof(BasicArrow), nameof(BasicArrow.Init))]
        [HarmonyPostfix]
        public static void OnBasicArrowInitPostfix(BasicArrow __instance)
        {
            RvCabinBallistics.OnArrowInitPostfix(__instance);
        }

        // ---------------------------------------------------------------------
        // 15. 3D Cabin Craft Stations & Storage Linking (CraftPanel / NetSync)
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(ZedZone.Net.NetProductionSync), nameof(ZedZone.Net.NetProductionSync.InterceptCraftStationOpen))]
        [HarmonyPrefix]
        public static bool OnInterceptCraftStationOpenPrefix(GameObject __1, ref bool __result)
        {
            if (__1 != null && __1.name != null && __1.name.StartsWith("ZedRV_3DStation_", StringComparison.Ordinal))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CraftPanel), nameof(CraftPanel.AppendNearbyInventories))]
        [HarmonyPostfix]
        public static void OnCraftPanelAppendNearbyInventoriesPostfix(Il2CppSystem.Collections.Generic.List<InventoryData> __0)
        {
            Rv3DFurnitureManager.AppendLocalRvInventoriesToList(__0);
        }

        [HarmonyPatch(typeof(CraftPanel), nameof(CraftPanel.AppendDepositTargets))]
        [HarmonyPostfix]
        public static void OnCraftPanelAppendDepositTargetsPostfix(Il2CppSystem.Collections.Generic.List<InventoryData> __0)
        {
            Rv3DFurnitureManager.AppendLocalRvInventoriesToList(__0);
        }

        [HarmonyPatch(typeof(WorkSequenceManager), nameof(WorkSequenceManager.AddWorkSequence))]
        [HarmonyPrefix]
        public static void OnWorkSequenceManagerAddPrefix(WorkSequenceData __0)
        {
            RvFurnitureSystem.OnWorkSequenceAddedPrefix(__0);
        }

        // ---------------------------------------------------------------------
        // 16. 3-Layer Ground / Cabin / Roof Item & Casing Layering
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(BasicItem), nameof(BasicItem.Init))]
        [HarmonyPostfix]
        public static void OnBasicItemInitPostfix(BasicItem __instance)
        {
            RvDeckItemLayerSystem.OnBasicItemInitPostfix(__instance);
        }

        [HarmonyPatch(typeof(BasicItem), nameof(BasicItem.ShowOutline))]
        [HarmonyPrefix]
        public static bool OnBasicItemShowOutlinePrefix(BasicItem __instance)
        {
            if (RvDeckItemLayerSystem.ShouldSuppressOutline(__instance))
            {
                try
                {
                    if (__instance?.outlineGO != null && __instance.outlineGO.activeSelf)
                        __instance.outlineGO.SetActive(false);
                }
                catch { }
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------
        // 17. v2.0.3 Fixes: Multiplayer RV Identity Sync, Grass Overlap & Fridge Chill
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(ZedZone.Net.NetVehicleSync), nameof(ZedZone.Net.NetVehicleSync.HostSendSpawnTo))]
        [HarmonyPostfix]
        public static void OnHostSendVehicleSpawnPostfix(int __1, BasicVehicle __2, bool __result)
        {
            if (__result && __2 != null)
                RvManager.OnHostVehicleSpawnSent(__1, __2);
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetVehicleSync), nameof(ZedZone.Net.NetVehicleSync.OnClientReceiveSpawn))]
        [HarmonyPostfix]
        public static void OnClientReceiveVehicleSpawnPostfix(ZedZone.Net.MsgVehicleSpawn __0)
        {
            if (__0 != null)
                RvManager.OnClientVehicleReplicaSpawned(__0.netId);
        }

        [HarmonyPatch(typeof(TerrainGrassController), nameof(TerrainGrassController.UploadPressers))]
        [HarmonyPostfix]
        public static void OnGrassUploadPressersPostfix(TerrainGrassController __instance)
        {
            RvManager.SuppressGrassFrontOverlapForActiveRvs(__instance);
        }

        [HarmonyPatch(typeof(FoodRefrigeration), "ComputeInventoryChillScope", new Type[] { typeof(InventoryData) })]
        [HarmonyPostfix]
        public static void OnComputeInventoryChillScopePostfix(InventoryData __0, ref FoodRefrigeration.ChillScope __result)
        {
            if (__0 == null || __result == FoodRefrigeration.ChillScope.Active) return;
            if (Rv3DFurnitureManager.TryGet3DFridgeChillScope(__0, out var scope3D))
            {
                __result = scope3D;
                return;
            }
            if (RvFurnitureSystem.TryGet2DFridgeChillScope(__0, out var scope2D))
            {
                __result = scope2D;
            }
        }

        // ---------------------------------------------------------------------
        // 18. v2.1.6 RV Bed Dynamic Respawn Anchors (Singleplayer & Multiplayer)
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(CataclysmDeathFlow), "ResolveRespawnPoint")]
        [HarmonyPrefix]
        public static bool OnCataclysmResolveRespawnPointPrefix(
            ref int __2,
            ref int __3,
            ref bool __4,
            ref Vector2 __result)
        {
            if (ZedZone.Net.NetworkManager.isOnline) return true;
            if (RvRespawnAnchorSystem.TryResolveRespawnPosForKey("local", out Vector2 rvPos, out int rvZ, out bool invalidated))
            {
                __2 = rvZ;
                __3 = CataclysmDeathFlow.sourceWorldPoint;
                __4 = false;
                __result = rvPos;
                return false;
            }
            if (invalidated)
            {
                RvManager.ShowToast(RvL10n.L(
                    "绑定的房车床铺已拆除或房车损毁，已自动回落默认复活点。",
                    "綁定的房車床鋪已拆除或房車損毀，已自動回落預設復活點。",
                    "Bound RV bed was dismantled or destroyed — falling back to default respawn."), true);
            }
            return true;
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetRespawnAnchors), nameof(ZedZone.Net.NetRespawnAnchors.HostResolveAnchorForRespawn))]
        [HarmonyPrefix]
        public static bool OnHostResolveRespawnAnchorPrefix(int __0, ref Vector2 __1, ref int __2, ref int __result)
        {
            if (RvRespawnAnchorSystem.BypassHostResolveHook) return true;
            if (RvRespawnAnchorSystem.TryResolveRespawnPosForPlayerId(__0, out Vector2 rvPos, out int rvZ, out _))
            {
                __1 = rvPos;
                __2 = rvZ;
                __result = ZedZone.Net.NetRespawnAnchors.resolveValid;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetRespawnAnchors), nameof(ZedZone.Net.NetRespawnAnchors.HostHandleAnchorRequest))]
        [HarmonyPostfix]
        public static void OnHostHandleAnchorRequestPostfix(int __0, ZedZone.Net.MsgRespawnAnchorRequest __1)
        {
            if (__1 == null || __1.kind != ZedZone.Net.NetRespawnAnchors.kindSet) return;
            try
            {
                RvRespawnAnchorSystem.BypassHostResolveHook = true;
                if (ZedZone.Net.NetRespawnAnchors.HostResolveAnchorForRespawn(__0, out _, out _) == ZedZone.Net.NetRespawnAnchors.resolveValid)
                {
                    RvRespawnAnchorSystem.OnVanillaAnchorSet(__0);
                }
            }
            catch { }
            finally
            {
                RvRespawnAnchorSystem.BypassHostResolveHook = false;
            }
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetRespawnAnchors), nameof(ZedZone.Net.NetRespawnAnchors.TryGetLocalAnchor))]
        [HarmonyPostfix]
        public static void OnTryGetLocalRespawnAnchorPostfix(ref Vector2 __0, ref int __1, ref int __2, ref bool __result)
        {
            if (__result) return;
            if (RvRespawnAnchorSystem.TryResolveLocalAnchorForMap(out Vector2 rvPos, out int rvZ, requireCurrentIsland: false))
            {
                __0 = rvPos;
                __1 = rvZ;
                __2 = ZedZone.Net.NetRespawnAnchors.anchorTypeBed;
                __result = true;
            }
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetRespawnAnchors), nameof(ZedZone.Net.NetRespawnAnchors.TryGetLocalAnchorOnCurrentIsland))]
        [HarmonyPostfix]
        public static void OnTryGetLocalRespawnAnchorOnIslandPostfix(ref Vector2 __0, ref bool __result)
        {
            if (__result) return;
            if (RvRespawnAnchorSystem.TryResolveLocalAnchorForMap(out Vector2 rvPos, out _, requireCurrentIsland: true))
            {
                __0 = rvPos;
                __result = true;
            }
        }

        // ---------------------------------------------------------------------
        // 19. v2.1.7 Anti-Stuck: Block Lifting Exterior Objects / Corpses in RV
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(TerrainObject_Corpse), nameof(TerrainObject_Corpse.OnPlayerEnterRange))]
        [HarmonyPrefix]
        public static bool OnCorpseEnterRangePrefix()
        {
            if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret)
                return false;
            return true;
        }

        [HarmonyPatch(typeof(TerrainObject_Corpse), nameof(TerrainObject_Corpse.LiftCorpse))]
        [HarmonyPrefix]
        public static bool OnCorpseLiftPrefix()
        {
            if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret)
            {
                RvManager.ShowToast(RvL10n.L(
                    "在房车内或车顶无法隔空举起车外尸体，请先下车！",
                    "在房車內或車頂無法隔空舉起車外屍體，請先下車！",
                    "Cannot lift exterior corpses from inside the RV or roof deck!"), true);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.LiftTerrainObject))]
        [HarmonyPrefix]
        public static bool OnTerrainObjectLiftPrefix()
        {
            if (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret)
            {
                RvManager.ShowToast(RvL10n.L(
                    "在房车内或车顶无法隔空举起车外物体，请先下车！",
                    "在房車內或車頂無法隔空舉起車外物體，請先下車！",
                    "Cannot lift exterior objects from inside the RV or roof deck!"), true);
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnLiftObject))]
        [HarmonyPrefix]
        public static bool OnHumanLiftObjectPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer &&
                (RvManager.IsLocalPlayerInsideAnyRv || RvManager.IsLocalPlayerOnAnyRvRoof || RvRoofTurretSystem.IsLocalInTurret))
            {
                return false;
            }
            return true;
        }

        // ---------------------------------------------------------------------
        // 20. v2.1.7 Multiplayer 3D Container & Station Immediate Close Sync
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(LootInventoryPanel), nameof(LootInventoryPanel.ClosePanel))]
        [HarmonyPostfix]
        public static void OnLootInventoryPanelClosePostfix()
        {
            Rv3DFurnitureManager.OnAnyLootOrCraftPanelClosed();
        }

        [HarmonyPatch(typeof(CraftPanel), nameof(CraftPanel.ClosePanel))]
        [HarmonyPostfix]
        public static void OnCraftPanelClosePostfix()
        {
            Rv3DFurnitureManager.OnAnyLootOrCraftPanelClosed();
        }

        // ---------------------------------------------------------------------
        // 21. v2.1.10 DrivingPanel Suppression & Steam Cloud Save Mirror Sync
        // ---------------------------------------------------------------------

        [HarmonyPatch(typeof(DrivingPanel), nameof(DrivingPanel.OpenPanel))]
        [HarmonyPrefix]
        public static bool OnDrivingPanelOpenPanelPrefix(BasicVehicle __0)
        {
            try
            {
                if (__0 != null && RvVehicleAttachment.TryGet(__0, out _))
                {
                    RvManager.SafeCloseVanillaDrivingPanel();
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(
            typeof(GameDataManager),
            nameof(GameDataManager.SaveGameData),
            new Type[] { typeof(GameData), typeof(int), typeof(bool), typeof(long) })]
        [HarmonyPrefix]
        public static void OnSaveGameDataPrefix(GameData __0)
        {
            try
            {
                if (__0 != null)
                {
                    RvStatePersistence.SyncStoreToGameDataCloudMirror(__0);
                }
            }
            catch { }
        }
    }
}
