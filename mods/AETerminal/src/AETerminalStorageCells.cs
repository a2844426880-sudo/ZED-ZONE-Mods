using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using ZedZone.Net;

namespace AETerminal
{
#if !AE_HIDE_ME_AND_FIBER
    public static partial class AETerminalPatches
    {
        // ==========================================
        // ME 磁盘驱动器 (889529) & 四阶实体存储卡 (128G / 512G / 2T / 8T) · Harmony 补丁
        // ==========================================

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetAvailableTerrainObjectAttrsByTechGenre))]
        [HarmonyPostfix]
        public static void OnGetAvailableStorageAndFiberByTechGenre(TechGenre m_techGenre, ref Il2CppSystem.Collections.Generic.List<TerrainObjectAttr> __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null || __result == null) return;
                mgr.TryInjectMeAndFiberBuildings();

                if (!mgr.IsZedIndustryLoaded()) return;
                if (m_techGenre != TechGenre.Construction && m_techGenre != TechGenre.Electricity) return;

                if (mgr.AeMeDriveAttr != null)
                    AETerminalManager.AppendAttrIfMissing(__result, mgr.AeMeDriveAttr);
                if (mgr.AeFiberPoleAttr != null)
                    AETerminalManager.AppendAttrIfMissing(__result, mgr.AeFiberPoleAttr);
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectRecipeDataById))]
        [HarmonyPostfix]
        public static void OnGetStorageAndFiberRecipeById(int m_terrainObjectId, ref RecipeData __result)
        {
            try
            {
                if (__result != null || AETerminalManager.Instance == null) return;
                var mgr = AETerminalManager.Instance;
                if (m_terrainObjectId == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID)
                {
                    mgr.EnsureMeAndFiberBuildingsInjectedImmediate();
                    if (mgr.AeMeDriveAttr != null) __result = mgr.AeMeDriveAttr.recipeData;
                }
                else if (m_terrainObjectId == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                {
                    mgr.EnsureMeAndFiberBuildingsInjectedImmediate();
                    if (mgr.AeFiberPoleAttr != null) __result = mgr.AeFiberPoleAttr.recipeData;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectAttrById))]
        [HarmonyPostfix]
        public static void OnGetStorageAndFiberTerrainAttrById(int __0, ref TerrainObjectAttr __result)
        {
            try
            {
                if (__result != null || AETerminalManager.Instance == null) return;
                var mgr = AETerminalManager.Instance;
                if (__0 == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID)
                {
                    mgr.EnsureMeAndFiberBuildingsInjectedImmediate();
                    __result = mgr.AeMeDriveAttr;
                }
                else if (__0 == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                {
                    mgr.EnsureMeAndFiberBuildingsInjectedImmediate();
                    __result = mgr.AeFiberPoleAttr;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectPrefabById))]
        [HarmonyPostfix]
        public static void OnGetStorageAndFiberPrefabById(int __0, ref GameObject __result)
        {
            try
            {
                if (__result != null || AETerminalManager.Instance == null) return;
                if (__0 == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID || __0 == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                {
                    AETerminalManager.Instance.EnsureMeAndFiberBuildingsInjectedImmediate();
                    var gc = GameController.instance;
                    if (gc != null)
                    {
                        if (gc.terrainObjectPrefabDic != null && gc.terrainObjectPrefabDic.ContainsKey(__0))
                            __result = gc.terrainObjectPrefabDic[__0];
                        if (__result == null)
                            __result = gc.defaultTerrainObjectPrefab;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectIconSprite))]
        [HarmonyPostfix]
        public static void OnGetStorageAndFiberIconSprite(int __0, ref Sprite __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                if (__0 == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID)
                {
                    var sp = mgr.GetMeDriveSprite(false);
                    if (sp != null) __result = sp;
                }
                else if (__0 == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                {
                    var sp = mgr.GetFiberPoleSprite(false);
                    if (sp != null) __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.GetDirectionSprites), new Type[] { typeof(TerrainObjectAttr), typeof(TerrainObjectData) })]
        [HarmonyPostfix]
        public static void OnGetMeAndFiberDirectionSprites(TerrainObjectAttr __0, TerrainObjectData __1, ref Il2CppReferenceArray<Sprite> __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;

                bool isDrive = AETerminalManager.IsMeDriveData(__1) || (__0 != null && __0.id == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID);
                bool isPole = !isDrive && (AETerminalManager.IsFiberPoleData(__1) || (__0 != null && __0.id == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID));
                if (!isDrive && !isPole) return;

                bool isBp = (__1 == null) || !__1.craftFinishFlag;
                Sprite sp = isDrive ? mgr.GetMeDriveSprite(isBp) : mgr.GetFiberPoleSprite(isBp);
                if (sp != null)
                {
                    var arr = new Il2CppReferenceArray<Sprite>(4);
                    for (int i = 0; i < 4; i++) arr[i] = sp;
                    __result = arr;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.BuildTerrainObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnBuildMeAndFiberGhostPostfix(int __0, TerrainObject __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null || __result == null) return;
                if (__0 == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID)
                    mgr.OnMeOrFiberGhostCreated(__result, true);
                else if (__0 == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                    mgr.OnMeOrFiberGhostCreated(__result, false);
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.UpdateLifted))]
        [HarmonyPostfix]
        public static void OnMeOrFiberUpdateLiftedPostfix(TerrainObject __instance)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null || __instance == null || __instance.objectData == null) return;
                if (AETerminalManager.IsMeDriveObject(__instance) || AETerminalManager.IsFiberPoleObject(__instance))
                    mgr.EnforceMeOrFiberVisual(__instance, true);
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.ApplySightColor))]
        [HarmonyPostfix]
        public static void OnMeOrFiberApplySightColorPostfix(TerrainObject __instance)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null || __instance == null || __instance.objectData == null) return;
                if (AETerminalManager.IsMeDriveObject(__instance) || AETerminalManager.IsFiberPoleObject(__instance))
                    mgr.EnforceMeOrFiberVisual(__instance, false);
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.canBeBuilt), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetMeAndFiberCanBeBuilt(TerrainObjectAttr __instance, ref bool __result)
        {
            try
            {
                if (!__result && __instance != null &&
                    (__instance.id == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID || __instance.id == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID))
                {
                    if (AETerminalManager.Instance != null && AETerminalManager.Instance.IsZedIndustryLoaded())
                        __result = true;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.name), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetMeAndFiberAttrName(TerrainObjectAttr __instance, ref string __result)
        {
            try
            {
                if (__instance == null) return;
                if (__instance.id == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID)
                    __result = AETerminalManager.GetLocalizedMeDriveName();
                else if (__instance.id == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                    __result = AETerminalManager.GetLocalizedFiberPoleName();
            }
            catch { }
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.description), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnGetMeAndFiberAttrDescription(TerrainObjectAttr __instance, ref string __result)
        {
            try
            {
                if (__instance == null) return;
                if (__instance.id == AETerminalManager.CUSTOM_ME_DRIVE_ATTR_ID)
                    __result = AETerminalManager.GetLocalizedMeDriveDescription();
                else if (__instance.id == AETerminalManager.CUSTOM_FIBER_POLE_ATTR_ID)
                    __result = AETerminalManager.GetLocalizedFiberPoleDescription();
            }
            catch { }
        }

        // 存储卡图标 / 名称 / 描述 / 详情 & 防“Mod缺失”热恢复补丁
        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnGetCellSpriteByIdPostfix(int __0, ref Sprite __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__0 == 0 || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__0);
                if (tier > 0)
                {
                    var sp = mgr.GetStorageCellSprite(tier);
                    if (sp != null) __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnGetCellSpriteByDataPostfix(ItemData __0, ref Sprite __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__0 == null || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__0.itemId);
                if (tier > 0)
                {
                    var sp = mgr.GetStorageCellSprite(tier);
                    if (sp != null) __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), "get_ItemName", new Type[0])]
        [HarmonyPostfix]
        public static void OnStorageCellGetNamePostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance == null || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__instance.itemId);
                if (tier > 0) __result = AETerminalManager.GetLocalizedCellName(tier);
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), "get_ItemDescription", new Type[0])]
        [HarmonyPostfix]
        public static void OnStorageCellGetPlainDescPostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance == null || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__instance.itemId);
                if (tier > 0) __result = AETerminalManager.GetLocalizedCellPlainDesc(tier);
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[0])]
        [HarmonyPostfix]
        public static void OnStorageCellGetDescPostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance == null || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__instance.itemId);
                if (tier > 0)
                {
                    string tip = AETerminalManager.GetLocalizedCellPlainDesc(tier);
                    if (string.IsNullOrEmpty(__result)) __result = tip;
                    else if (!__result.Contains("格容量") && !__result.Contains("格容") && __result.IndexOf("grid slots", StringComparison.OrdinalIgnoreCase) < 0)
                        __result = __result + "\n\n" + tip;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[] { typeof(string) })]
        [HarmonyPostfix]
        public static void OnStorageCellGetDescOverNamePostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance == null || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__instance.itemId);
                if (tier > 0)
                {
                    string tip = AETerminalManager.GetLocalizedCellPlainDesc(tier);
                    if (string.IsNullOrEmpty(__result)) __result = tip;
                    else if (!__result.Contains("格容量") && !__result.Contains("格容") && __result.IndexOf("grid slots", StringComparison.OrdinalIgnoreCase) < 0)
                        __result = __result + "\n\n" + tip;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemDetailString))]
        [HarmonyPostfix]
        public static void OnStorageCellGetDetailStringPostfix(ItemData __instance, ref string __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance == null || mgr == null) return;
                int tier = mgr.GetStorageCellTierByItemId(__instance.itemId);
                if (tier <= 0) return;

                string info = mgr.BuildStorageCellTooltipDetail(__instance, tier);
                if (string.IsNullOrEmpty(__result))
                {
                    __result = info;
                    return;
                }
                if (!__result.Contains("[ME存储卡]") && !__result.Contains("[ME存儲卡]") &&
                    __result.IndexOf("[ME Cell]", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    __result = __result + "\n\n" + info;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.FindItemAttrById), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnFindStorageCellAttrByIdFallbackPostfix(int __0, ref ItemAttr __result)
        {
            if (__result != null || __0 == 0) return;
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureCellRuntimeIdsComputed();
                int tier = mgr.GetStorageCellTierByItemId(__0);
                if (tier > 0)
                {
                    mgr.EnsureStorageCellsInjectedImmediate();
                    __result = mgr.GetStorageCellAttr(tier);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(NetCharacterSave), nameof(NetCharacterSave.RemapModItems))]
        [HarmonyPrefix]
        public static void OnNetCharacterRemapStorageCellsPrefix(CharacterData __0, Il2CppSystem.Collections.Generic.List<ProfileModIdEntry> __1)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureCellRuntimeIdsComputed();
                mgr.EnsureStorageCellsInjectedImmediate();
                if (__1 == null) return;
                for (int i = 0; i < __1.Count; i++)
                {
                    var e = __1[i];
                    if (e == null) continue;
                    int tier = mgr.GetStorageCellTierByItemId(e.runtimeId);
                    if (tier > 0)
                    {
                        string expectedGuid = AETerminalManager.GetStorageCellModGuid(tier);
                        if (!string.Equals(e.modGuid, expectedGuid, StringComparison.Ordinal))
                            e.modGuid = expectedGuid;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(NetCharacterSave), nameof(NetCharacterSave.LoadOrCreateJoinCharacter))]
        [HarmonyPrefix]
        public static void OnLoadJoinCharacterStorageCellsPrefix()
        {
            try { AETerminalManager.Instance?.EnsureStorageCellsInjectedImmediate(); } catch { }
        }

        // 受管虚拟磁盘 InventoryData 读写拦截（仅在 TargetInv 属于在线 ME 存储卡时接管，普通箱子 0 影响！）
        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.TryAddItem), new Type[] { typeof(ItemData), typeof(bool), typeof(bool) })]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        public static bool OnMeCellTryAddItemSimplePrefix(InventoryData __instance, ItemData __0, bool __1, bool __2, ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && __instance != null && mgr.IsManagedMeCellInventory(__instance))
                {
                    bool unusedPartial;
                    __result = mgr.TryAddItemToManagedMeCell(__instance, __0, out unusedPartial, false);
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(
            typeof(InventoryData),
            nameof(InventoryData.TryAddItem),
            new Type[] { typeof(ItemData), typeof(bool), typeof(bool), typeof(bool) },
            new ArgumentType[] { ArgumentType.Normal, ArgumentType.Out, ArgumentType.Normal, ArgumentType.Normal })]
        [HarmonyPrefix]
        [HarmonyPriority(Priority.First)]
        public static bool OnMeCellTryAddItemPartialPrefix(InventoryData __instance, ItemData __0, ref bool __1, bool __2, bool __3, ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && __instance != null && mgr.IsManagedMeCellInventory(__instance))
                {
                    bool partial;
                    __result = mgr.TryAddItemToManagedMeCell(__instance, __0, out partial, true);
                    __1 = partial;
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.RemoveItem), new Type[] { typeof(ItemData), typeof(bool) })]
        [HarmonyPostfix]
        public static void OnMeCellRemoveItemPostfix(InventoryData __instance, bool __result)
        {
            if (!__result || __instance == null) return;
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && mgr.IsManagedMeCellInventory(__instance))
                    mgr.OnManagedMeCellInventoryMutated(__instance);
            }
            catch { }
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.RemoveItems), new Type[] { typeof(int), typeof(float) })]
        [HarmonyPostfix]
        public static void OnMeCellRemoveItemsPostfix(InventoryData __instance, Il2CppSystem.Collections.Generic.List<ItemData> __result)
        {
            if (__result == null || __result.Count == 0 || __instance == null) return;
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && mgr.IsManagedMeCellInventory(__instance))
                    mgr.OnManagedMeCellInventoryMutated(__instance);
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]
        [HarmonyPrefix]
        public static bool OnTryOpenPlayerPanelForMeAndFiberPrefix()
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && (mgr.IsMeDriveWindowOpen || mgr.IsFiberWindowOpen || mgr.IsTabCloseInputSuppressed))
                    return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(CameraControl), nameof(CameraControl.canMoveCamera), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanMoveCameraForMeAndFiberPostfix(ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__result && mgr != null && (mgr.IsMeDriveWindowOpen || mgr.IsFiberWindowOpen))
                    __result = false;
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenForMeAndFiberPostfix(ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (!__result && mgr != null && (mgr.IsMeDriveWindowOpen || mgr.IsFiberWindowOpen))
                    __result = true;
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMouseForMeAndFiberPostfix(ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__result && mgr != null && (mgr.IsMeDriveWindowOpen || mgr.IsFiberWindowOpen))
                    __result = false;
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsForMeAndFiberPostfix(ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__result && mgr != null && (mgr.IsMeDriveWindowOpen || mgr.IsFiberWindowOpen))
                    __result = false;
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCameraZoom))]
        [HarmonyPrefix]
        public static bool OnUpdateCameraZoomForMeAndFiberPrefix()
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && (mgr.IsMeDriveWindowOpen || mgr.IsFiberWindowOpen))
                    return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.RemoveItems), new Type[] { typeof(int), typeof(float), typeof(Il2CppSystem.Collections.Generic.List<InventoryData>) })]
        [HarmonyPostfix]
        public static void OnMeCellRemoveItemsListPostfix(Il2CppSystem.Collections.Generic.List<InventoryData> __2, Il2CppSystem.Collections.Generic.List<ItemData> __result)
        {
            if (__result == null || __result.Count == 0 || __2 == null) return;
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                for (int i = 0; i < __2.Count; i++)
                {
                    var inv = __2[i];
                    if (inv != null && mgr.IsManagedMeCellInventory(inv))
                        mgr.OnManagedMeCellInventoryMutated(inv);
                }
            }
            catch { }
        }
    }
#endif

    public partial class AETerminalManager : MonoBehaviour
    {
        // ==========================================
        // ME 磁盘驱动器与四阶存储卡常量与核心数据结构
        // ==========================================
#if AE_HIDE_ME_AND_FIBER
        public static readonly bool ENABLE_ME_STORAGE_AND_FIBER = false;
#else
        public static readonly bool ENABLE_ME_STORAGE_AND_FIBER = true;
#endif
        public const int CUSTOM_ME_DRIVE_ATTR_ID = 889529;
        public const int CUSTOM_FIBER_POLE_ATTR_ID = 889530;

        public const string ME_CELL_GUID_128G = "xiyue.aeterminal.cell.128g";
        public const string ME_CELL_GUID_512G = "xiyue.aeterminal.cell.512g";
        public const string ME_CELL_GUID_2T = "xiyue.aeterminal.cell.2t";
        public const string ME_CELL_GUID_8T = "xiyue.aeterminal.cell.8t";

        public const string PROP_AE_ME_DRIVE_TAG = "AE_ME_DRIVE=1";
        public const string PROP_AE_FIBER_POLE_TAG = "AE_FIBER_POLE=1";

        public const string PROP_CELL_UID = "AE_CELL_UID";
        public const string PROP_CELL_TIER = "AE_CELL_TIER";
        public const string PROP_CELL_ALIAS = "AE_CELL_ALIAS";
        public const string PROP_CELL_FILTER = "AE_CELL_FLT";
        public const string PROP_CELL_PRIORITY = "AE_CELL_PRI";
        public const string PROP_CELL_USED = "AE_CELL_USED";
        public const string PROP_CELL_ITEMS = "AE_CELL_ITEMS";

        public const int ME_DRIVE_SLOT_COUNT = 10;
        public static readonly int[] ME_CELL_CAPACITIES = new int[] { 0, 128, 512, 2048, 8192 };

        public TerrainObjectAttr AeMeDriveAttr { get; private set; }
        public TerrainObjectAttr AeFiberPoleAttr { get; private set; }
        public bool IsMeDriveWindowOpen { [HideFromIl2Cpp] get { return _meDriveWindowOpen; } }
        public bool IsFiberWindowOpen { [HideFromIl2Cpp] get { return _fiberWindowOpen; } }
        public bool IsMeRenameFocused { [HideFromIl2Cpp] get { return _meDriveWindowOpen && _meRenameFocused; } }

        private int _fiberRemoteConnectedTerms = 0;
        private int _fiberRemoteLoadedBoxes = 0;
        private int _fiberRemoteSleepingTerms = 0;

        private readonly int[] _meCellItemIds = new int[5];
        private readonly ItemAttr[] _meCellAttrs = new ItemAttr[5];
        private readonly Sprite[] _meCellSprites = new Sprite[5];

        private Sprite _meDriveSprite = null;
        private Sprite _meDriveBlueprintSprite = null;
        private Sprite _fiberPoleSprite = null;
        private Sprite _fiberPoleBlueprintSprite = null;
        private Texture2D _ledPixelTex = null;
        private Sprite _ledPixelSprite = null;

        private bool _meBuildingsInjected = false;
        private bool _meCellsInjected = false;
        private bool _lastKnownIndustryLoaded = false;

        private int _vanillaCabinetShellAttrId = -1;
        private int _vanillaPoleShellAttrId = -1;

        private sealed class MeLedSlotCoord
        {
            public int Slot;
            public int Row;
            public int Col;
            public int X;
            public int Y;
            public int W;
            public int H;
        }
        private readonly List<MeLedSlotCoord> _ledSlotCoords = new List<MeLedSlotCoord>(10);
        private bool _ledCoordsLoaded = false;

        internal sealed class MeCellRecord
        {
            public string CellUid = "";
            public int Tier = 1;
            public string Alias = "";
            public int FilterCat = 0; // 0=全部, 1=材料, 2=武器, 3=弹药, 4=食物, 5=医疗, 6=护甲, 7=背包, 8=部署
            public int Priority = 1;  // 0=高, 1=中, 2=低
            public int MaxSlots = 128;
            public int UsedSlots = 0;
            public List<string> SerializedItems = new List<string>();
            public InventoryData ManagedInv = null;
            public bool NeedsReserialize = false;
            public string OwnerDriveUid = "";
            public int OwnerSlotIndex = -1;
            public float RemoteSyncedUsedRatio = -1f; // 客户端远程摘要兜底
            public int RemoteSyncedItemCount = 0;
            public string CachedSampleSummary = null;
            public int CachedSampleCount = -1;
            public int CachedSampleUsed = -1;
            public int CachedSampleLang = -1;
        }

        internal sealed class MeDriveRecord
        {
            public string DriveUid = "";
            public string Alias = "";
            public Vector2 Pos = Vector2.zero;
            public int ZLayer = 0;
            public string MapId = "";
            public string NearestTerminalUid = "";
            public bool OnlinePowered = true;
            public string PowerSourceLabel = "";
            public bool NearbyGeneratorIdle = false;
            public string[] SlotCellUids = new string[ME_DRIVE_SLOT_COUNT];
            public int[] SlotCellTiers = new int[ME_DRIVE_SLOT_COUNT];
        }

        private sealed class MeDriveVisualRig
        {
            public GameObject LedRootGo;
            public SpriteRenderer[] LedRenderers = new SpriteRenderer[ME_DRIVE_SLOT_COUNT];
            public LineRenderer PowerWireLr;
            public int LastPoweredFlag = -1;
            public int[] LastLedColorCode = new int[ME_DRIVE_SLOT_COUNT];
        }

        private readonly Dictionary<string, MeCellRecord> _meCellsByUid = new Dictionary<string, MeCellRecord>(StringComparer.Ordinal);
        private readonly Dictionary<IntPtr, MeCellRecord> _meCellsByInvPtr = new Dictionary<IntPtr, MeCellRecord>();
        private readonly Dictionary<string, MeDriveRecord> _meDrivesByUid = new Dictionary<string, MeDriveRecord>(StringComparer.Ordinal);
        private readonly List<TerrainObject> _liveMeDriveObjs = new List<TerrainObject>();
        private readonly Dictionary<IntPtr, MeDriveVisualRig> _meDriveRigByPtr = new Dictionary<IntPtr, MeDriveVisualRig>();
        private readonly HashSet<IntPtr> _meDriveVisualAppliedPtrs = new HashSet<IntPtr>();
        private readonly Dictionary<IntPtr, int> _meDriveInteractLangByPtr = new Dictionary<IntPtr, int>();
        private readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _meDriveOpenActionsByPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _meDriveDismantleActionsByPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>();

        private bool _meVaultDirty = false;
        private float _meVaultLastDirtyTime = -100f;
        private string _meVaultLoadedSaveKey = "";
        private float _lastLedRefreshTime = -10f;
        private float _lastRemoteMeSyncRequestTime = -100f;
        private float _lastDriveWinPowerPollTime = -10f;

        // 《废土重工》电网零硬依赖缓存反射桥接
        private static bool _indPowerBridgeProbed = false;
        private static MethodInfo _miIndGetLiveMachines = null;
        private static MethodInfo _miIndGetCachedStatus = null;
        private static FieldInfo _fiIndStatusConnected = null;
        private static MethodInfo _miIndSampleRvPower = null;
        private float _lastFallbackGenScanTime = -10f;
        private bool _cachedFallbackGenOnline = false;
        private string _cachedFallbackGenLabel = "";
        private Vector2 _cachedFallbackGenPos = Vector2.zero;
        private Material _meDrivePowerWireMat = null;

        // 磁盘驱动器 UI 弹窗状态
        private bool _meDriveWindowOpen = false;
        private Rect _meDriveWindowRect = new Rect(0, 0, 700f, 540f);
        private string _activeMeDriveUid = "";
        private int _selectedMeDriveSlot = 0;
        private string _meRenameInput = "";
        private bool _meRenameFocused = false;
        private bool _meDismantleConfirm = false;
        private float _meDismantleConfirmUntil = 0f;
        private int _meUpgradeConfirmSlot = -1;
        private float _meUpgradeConfirmUntil = 0f;
        private float _meBagCellScrollY = 0f;
        private bool _meBagScrollbarDragging = false;
        private readonly GUIStyle[] _meCellIconStyles = new GUIStyle[5];
        private GUIStyle _meRowLeftStyle = null;
        private GUIStyle _meRowRightStyle = null;
        private GUIStyle _meTipTitleStyle = null;
        private GUIStyle _meTipBodyStyle = null;
        private GUIStyle _meTipBorderStyle = null;
        private GUIStyle _meBarBgStyle = null;
        private readonly GUIStyle[] _meBarFillStyles = new GUIStyle[4]; // 0=绿 1=蓝 2=橙 3=红
        private GUIStyle _meScrollTrackStyle = null;
        private GUIStyle _meScrollThumbStyle = null;
        private float _meExtraStylesScale = -1f;
        private readonly List<ItemData> _reusableBagCellScratch = new List<ItemData>();
        private readonly HashSet<IntPtr> _migrated2x2CellInvPtrs = new HashSet<IntPtr>();


        // ==========================================
        // 1. 软联动探测与资产加载
        // ==========================================
        [HideFromIl2Cpp]
        public bool IsZedIndustryLoaded()
        {
            try
            {
                var plugins = IL2CPPChainloader.Instance?.Plugins;
                return plugins != null && plugins.ContainsKey("com.xiyue.zedzone.industry");
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        public void EnsureCellRuntimeIdsComputed()
        {
            if (_meCellItemIds[1] == 0) _meCellItemIds[1] = BaseModData.ComputeRuntimeId(ME_CELL_GUID_128G);
            if (_meCellItemIds[2] == 0) _meCellItemIds[2] = BaseModData.ComputeRuntimeId(ME_CELL_GUID_512G);
            if (_meCellItemIds[3] == 0) _meCellItemIds[3] = BaseModData.ComputeRuntimeId(ME_CELL_GUID_2T);
            if (_meCellItemIds[4] == 0) _meCellItemIds[4] = BaseModData.ComputeRuntimeId(ME_CELL_GUID_8T);
        }

        [HideFromIl2Cpp]
        public int GetStorageCellTierByItemId(int itemId)
        {
            if (itemId == 0) return 0;
            EnsureCellRuntimeIdsComputed();
            for (int t = 1; t <= 4; t++)
            {
                if (_meCellItemIds[t] == itemId) return t;
            }
            return 0;
        }

        [HideFromIl2Cpp]
        public static string GetStorageCellModGuid(int tier)
        {
            switch (tier)
            {
                case 1: return ME_CELL_GUID_128G;
                case 2: return ME_CELL_GUID_512G;
                case 3: return ME_CELL_GUID_2T;
                case 4: return ME_CELL_GUID_8T;
                default: return "";
            }
        }

        [HideFromIl2Cpp]
        public ItemAttr GetStorageCellAttr(int tier)
        {
            return (tier >= 1 && tier <= 4) ? _meCellAttrs[tier] : null;
        }

        [HideFromIl2Cpp]
        public Sprite GetStorageCellSprite(int tier)
        {
            EnsureStorageAndFiberSpritesLoaded();
            return (tier >= 1 && tier <= 4) ? _meCellSprites[tier] : null;
        }

        [HideFromIl2Cpp]
        public Sprite GetMeDriveSprite(bool isBlueprint)
        {
            EnsureStorageAndFiberSpritesLoaded();
            return isBlueprint ? (_meDriveBlueprintSprite ?? _meDriveSprite) : _meDriveSprite;
        }

        [HideFromIl2Cpp]
        public Sprite GetFiberPoleSprite(bool isBlueprint)
        {
            EnsureStorageAndFiberSpritesLoaded();
            return isBlueprint ? (_fiberPoleBlueprintSprite ?? _fiberPoleSprite) : _fiberPoleSprite;
        }

        [HideFromIl2Cpp]
        private static string GetStorageAssetsSpriteDir()
        {
            try
            {
                string dllDir = Path.GetDirectoryName(typeof(AETerminalPlugin).Assembly.Location);
                if (!string.IsNullOrEmpty(dllDir))
                {
                    string cand = Path.Combine(dllDir, "assets", "sprites");
                    if (Directory.Exists(cand)) return cand;
                }
            }
            catch { }
            return Path.Combine(Paths.GameRootPath ?? "", "Mods", "AETerminal", "assets", "sprites");
        }

        [HideFromIl2Cpp]
        private void EnsureStorageAndFiberSpritesLoaded()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (_meDriveSprite != null && _fiberPoleSprite != null && _meCellSprites[4] != null)
            {
                LoadLedSlotCoordsIfNeeded();
                return;
            }

            string dir = GetStorageAssetsSpriteDir();
            if (_meDriveSprite == null)
                _meDriveSprite = LoadExternalSpriteSafe(Path.Combine(dir, "world_me_drive_cabinet.png"), 32f, new Vector2(0.484f, 0.16f));
            if (_meDriveBlueprintSprite == null && _meDriveSprite != null)
                _meDriveBlueprintSprite = CreateBlueprintGhostSprite(_meDriveSprite);

            if (_fiberPoleSprite == null)
                _fiberPoleSprite = LoadExternalSpriteSafe(Path.Combine(dir, "world_fiber_relay_pole.png"), 32f, new Vector2(0.477f, 0.08f));
            if (_fiberPoleBlueprintSprite == null && _fiberPoleSprite != null)
                _fiberPoleBlueprintSprite = CreateBlueprintGhostSprite(_fiberPoleSprite);

            string[] cellFiles = new string[]
            {
                "",
                "item_storage_cell_1k.png",
                "item_storage_cell_4k.png",
                "item_storage_cell_16k.png",
                "item_storage_cell_64k.png"
            };
            for (int t = 1; t <= 4; t++)
            {
                if (_meCellSprites[t] == null)
                    _meCellSprites[t] = LoadExternalSpriteSafe(Path.Combine(dir, cellFiles[t]), 64f, new Vector2(0.5f, 0.5f));
            }

            if (_ledPixelTex == null)
            {
                _ledPixelTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                _ledPixelTex.filterMode = FilterMode.Point;
                _ledPixelTex.hideFlags = HideFlags.HideAndDontSave;
                var px = new Color32[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) };
                _ledPixelTex.SetPixels32(px);
                _ledPixelTex.Apply();
                _pinnedAirdropAssets.Add(_ledPixelTex);
                _ledPixelSprite = Sprite.Create(_ledPixelTex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 32f);
                _ledPixelSprite.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAirdropAssets.Add(_ledPixelSprite);
            }

            LoadLedSlotCoordsIfNeeded();
        }

        [HideFromIl2Cpp]
        private Sprite LoadExternalSpriteSafe(string fullPath, float ppu, Vector2 pivot)
        {
            try
            {
                if (!File.Exists(fullPath)) return null;
                byte[] bytes = File.ReadAllBytes(fullPath);
                if (bytes == null || bytes.Length < 16) return null;
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, bytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                _pinnedAirdropAssets.Add(tex);
                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAirdropAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        [HideFromIl2Cpp]
        private Sprite CreateBlueprintGhostSprite(Sprite src)
        {
            if (src == null || src.texture == null) return null;
            try
            {
                var tex = src.texture;
                var bpSp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(src.pivot.x / Mathf.Max(1f, src.rect.width), src.pivot.y / Mathf.Max(1f, src.rect.height)), src.pixelsPerUnit);
                bpSp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAirdropAssets.Add(bpSp);
                return bpSp;
            }
            catch { return src; }
        }

        [HideFromIl2Cpp]
        private void LoadLedSlotCoordsIfNeeded()
        {
            if (_ledCoordsLoaded) return;
            _ledCoordsLoaded = true;
            _ledSlotCoords.Clear();

            try
            {
                string p = Path.Combine(GetStorageAssetsSpriteDir(), "led_slots.json");
                if (File.Exists(p))
                {
                    string txt = File.ReadAllText(p, Encoding.UTF8);
                    int pos = 0;
                    while (true)
                    {
                        int ob = txt.IndexOf('{', pos);
                        if (ob < 0) break;
                        int cb = txt.IndexOf('}', ob);
                        if (cb < 0) break;
                        string block = txt.Substring(ob + 1, cb - ob - 1);
                        var c = new MeLedSlotCoord { W = 2, H = 2 };
                        c.Slot = ExtractSimpleJsonInt(block, "slot", _ledSlotCoords.Count);
                        c.Row = ExtractSimpleJsonInt(block, "row", _ledSlotCoords.Count / 2);
                        c.Col = ExtractSimpleJsonInt(block, "col", _ledSlotCoords.Count % 2);
                        c.X = ExtractSimpleJsonInt(block, "x", 26);
                        c.Y = ExtractSimpleJsonInt(block, "y", 36);
                        c.W = ExtractSimpleJsonInt(block, "w", 2);
                        c.H = ExtractSimpleJsonInt(block, "h", 2);
                        _ledSlotCoords.Add(c);
                        pos = cb + 1;
                    }
                }
            }
            catch { }

            if (_ledSlotCoords.Count < ME_DRIVE_SLOT_COUNT)
            {
                _ledSlotCoords.Clear();
                int[] xs = new int[] { 29, 48 };
                int[] ys = new int[] { 39, 46, 52, 58, 65 };
                for (int r = 0; r < 5; r++)
                {
                    for (int col = 0; col < 2; col++)
                    {
                        _ledSlotCoords.Add(new MeLedSlotCoord
                        {
                            Slot = r * 2 + col,
                            Row = r,
                            Col = col,
                            X = xs[col],
                            Y = ys[r],
                            W = 2,
                            H = 2
                        });
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private static int ExtractSimpleJsonInt(string block, string key, int fallback)
        {
            string pat = "\"" + key + "\"";
            int idx = block.IndexOf(pat, StringComparison.Ordinal);
            if (idx < 0) return fallback;
            int colon = block.IndexOf(':', idx + pat.Length);
            if (colon < 0) return fallback;
            int s = colon + 1;
            while (s < block.Length && (block[s] == ' ' || block[s] == '\t')) s++;
            int e = s;
            while (e < block.Length && (char.IsDigit(block[e]) || block[e] == '-')) e++;
            int val;
            return int.TryParse(block.Substring(s, e - s), NumberStyles.Integer, CultureInfo.InvariantCulture, out val) ? val : fallback;
        }

        // ==========================================
        // 2. 本地化文案 & 物品/建筑识别
        // ==========================================
        [HideFromIl2Cpp]
        public static string GetLocalizedMeDriveName()
        {
            return L("ME 磁盘驱动器", "ME 磁碟驅動器", "ME Drive Cabinet");
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedMeDriveDescription()
        {
            return L(
                "接入基地供电即可插装 10 张高密度数字化存储卡，机身 10 颗 LED 灯实时显示每张卡的负载（绿/蓝/橙/红/暗），1 格占地顶数十个大箱子，支持一键吸收附近箱子、安全退盘装箱与黑匣子防丢。\n（联动《废土重工》解锁建造；卸载工业模组后已建驱动器与存储卡依然正常可用）",
                "接入基地供電即可插裝 10 張高密度數位化存儲卡，機身 10 顆 LED 燈即時顯示每張卡負載（綠/藍/橙/紅/暗），支援一鍵吸收箱子與三重防丟。\n（聯動《廢土重工》解鎖建造；卸載工業模組後依然正常可用）",
                "Powers up to 10 high-density digital storage cells with real-time 10-LED load indicators, 1-click box ingestion, and triple anti-loss protection. (Unlocked by ZedIndustry; existing drives stay usable even if ZedIndustry is removed)"
            );
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedFiberPoleName()
        {
            return L("光纤数据中继杆", "光纖數據中繼杆", "Fiber Data Relay Pole");
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedFiberPoleDescription()
        {
            return L(
                "拉线间距 24 米、杆身零耗电！沿途架设可把多座【智能仓储终端】跨基地并网，远端 ME 存储卡物资无视区块卸载实时共享；野外断缆瞬间全网告警并支持箭头导航与残骸虚影一键原位修复。\n（联动《废土重工》解锁建造）",
                "連線間距 24 米、杆身零耗電！沿途架設可將多座【智能倉儲終端】跨基地並網，遠端 ME 存儲卡物資無視區塊卸載即時共享；斷纜支援導航搶修。\n（聯動《廢土重工》解鎖建造）",
                "24m zero-power optical relay pole linking multiple Smart Terminals across bases! ME Cell storage syncs across unloaded chunks; damaged poles trigger instant outage alerts, directional navigation, and in-place ghost repair. (Unlocked by ZedIndustry)"
            );
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedCellName(int tier)
        {
            switch (tier)
            {
                case 1: return L("128G 硅基存储卡", "128G 矽基存儲卡", "128G Silicon Storage Cell");
                case 2: return L("512G 工业存储卡", "512G 工業存儲卡", "512G Industrial Storage Cell");
                case 3: return L("2T 钛金高密存储卡", "2T 鈦金高密存儲卡", "2T Titanium Storage Cell");
                case 4: return L("8T 量子神经旗舰卡", "8T 量子神經旗艦卡", "8T Quantum Neural Storage Cell");
                default: return L("ME 存储卡", "ME 存儲卡", "ME Storage Cell");
            }
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedCellPlainDesc(int tier)
        {
            int cap = (tier >= 1 && tier <= 4) ? ME_CELL_CAPACITIES[tier] : 128;
            return L(
                $"ME 数字化实体存储卡（本体占 2×2 格，总容量 {cap} 格，1 格物品 = 1 点容量，不限物品种类；一组满堆叠 1×1 材料仅占 1 格）。插入【ME 磁盘驱动器】即可联网存取，亦可拔卡随身携带搬家或交给队友。",
                $"ME 數位化實體存儲卡（本體佔 2×2 格，總容量 {cap} 格，1 格物品 = 1 點容量，不限種類；一組滿堆疊 1×1 材料僅佔 1 格）。插入【ME 磁碟驅動器】即可聯網存取。",
                $"ME digital storage cell (2x2 item size, {cap} grid-slot capacity, unlimited item types; 1 full stack of 1x1 materials = 1 slot). Insert into any powered ME Drive Cabinet, or carry between bases."
            );
        }

        [HideFromIl2Cpp]
        private string BuildStorageCellSamplePreview(MeCellRecord rec, int maxItems = 5)
        {
            if (rec == null)
            {
                return L("（全新空卡，暂未存入物品）", "（全新空卡，暫未存入物品）", "(Brand-new empty cell)");
            }

            if (rec.ManagedInv == null && rec.SerializedItems != null && rec.SerializedItems.Count > 0)
                EnsureCellManagedInventory(rec);

            int curCount = (rec.ManagedInv != null && rec.ManagedInv.itemList != null) ? rec.ManagedInv.itemList.Count : rec.RemoteSyncedItemCount;
            if (rec.CachedSampleSummary != null &&
                rec.CachedSampleUsed == rec.UsedSlots &&
                rec.CachedSampleCount == curCount &&
                rec.CachedSampleLang == s_effectiveLang)
            {
                return rec.CachedSampleSummary;
            }

            string result;
            var list = rec.ManagedInv?.itemList;
            if (list == null || list.Count == 0)
            {
                result = rec.RemoteSyncedItemCount > 0
                    ? L($"（远端存储卡内含 {rec.RemoteSyncedItemCount} 组物品）", $"（遠端存儲卡內含 {rec.RemoteSyncedItemCount} 組物品）", $"(Remote cell holds {rec.RemoteSyncedItemCount} stack(s))")
                    : L("（空卡，暂未存入物品）", "（空卡，暫未存入物品）", "(Empty cell, no items stored)");
            }
            else
            {
                var im = ItemManager.instance;
                var agg = new Dictionary<int, (string Name, float TotalCount, int StackCount)>();
                for (int i = 0; i < list.Count; i++)
                {
                    var it = list[i];
                    if (it == null || it.itemId < 0 || it.itemNumberFloat <= 0.0001f) continue;
                    string nm = null;
                    if (!agg.TryGetValue(it.itemId, out var cur))
                    {
                        var ia = im != null ? im.GetItemAttrById(it.itemId) : null;
                        if (ia != null) nm = !string.IsNullOrEmpty(ia.ItemName) ? ia.ItemName : ia.itemName;
                        if (string.IsNullOrEmpty(nm)) nm = "#" + it.itemId;
                        agg[it.itemId] = (nm, it.itemNumberFloat, 1);
                    }
                    else
                    {
                        agg[it.itemId] = (cur.Name, cur.TotalCount + it.itemNumberFloat, cur.StackCount + 1);
                    }
                }

                if (agg.Count == 0)
                {
                    result = L("（空卡，暂未存入物品）", "（空卡，暫未存入物品）", "(Empty cell, no items stored)");
                }
                else
                {
                    var sorted = new List<(string Name, float TotalCount, int StackCount)>(agg.Count);
                    foreach (var kv in agg) sorted.Add(kv.Value);
                    sorted.Sort((a, b) =>
                    {
                        int c = b.StackCount.CompareTo(a.StackCount);
                        if (c != 0) return c;
                        return b.TotalCount.CompareTo(a.TotalCount);
                    });

                    int showN = Mathf.Min(maxItems, sorted.Count);
                    var sb = new StringBuilder();
                    for (int i = 0; i < showN; i++)
                    {
                        var e = sorted[i];
                        if (i > 0) sb.Append('\n');
                        int whole = Mathf.RoundToInt(e.TotalCount);
                        string qtyStr = Mathf.Abs(e.TotalCount - whole) < 0.05f
                            ? whole.ToString(CultureInfo.InvariantCulture)
                            : e.TotalCount.ToString("0.#", CultureInfo.InvariantCulture);
                        if (e.StackCount == 1 && whole == 1 && Mathf.Abs(e.TotalCount - 1f) < 0.05f)
                            sb.Append("• ").Append(e.Name);
                        else
                            sb.Append("• ").Append(e.Name).Append(" ×").Append(qtyStr);
                    }
                    if (sorted.Count > showN)
                    {
                        sb.Append('\n').Append(L(
                            $"<color=#9CA3AF>… 另有其余 {sorted.Count - showN} 种物品（共 {list.Count} 组）</color>",
                            $"<color=#9CA3AF>… 另有其餘 {sorted.Count - showN} 種物品（共 {list.Count} 組）</color>",
                            $"<color=#9CA3AF>… +{sorted.Count - showN} more item types ({list.Count} stacks total)</color>"
                        ));
                    }
                    result = sb.ToString();
                }
            }

            rec.CachedSampleSummary = result;
            rec.CachedSampleCount = curCount;
            rec.CachedSampleUsed = rec.UsedSlots;
            rec.CachedSampleLang = s_effectiveLang;
            return result;
        }

        [HideFromIl2Cpp]
        public string BuildStorageCellTooltipDetail(ItemData it, int tier)
        {
            int cap = ME_CELL_CAPACITIES[tier];
            string uid = SafeGetItemProp(it, PROP_CELL_UID);
            int used = 0;
            int itemCount = 0;
            string alias = SafeGetItemProp(it, PROP_CELL_ALIAS);
            int filterCat = 0;
            int.TryParse(SafeGetItemProp(it, PROP_CELL_FILTER), out filterCat);

            MeCellRecord rec = null;
            if (!string.IsNullOrEmpty(uid) && _meCellsByUid.TryGetValue(uid, out rec) && rec != null)
            {
                used = rec.UsedSlots;
                itemCount = rec.ManagedInv != null && rec.ManagedInv.itemList != null ? rec.ManagedInv.itemList.Count : rec.RemoteSyncedItemCount;
                if (!string.IsNullOrEmpty(rec.Alias)) alias = rec.Alias;
                filterCat = rec.FilterCat;
            }
            else
            {
                int.TryParse(SafeGetItemProp(it, PROP_CELL_USED), out used);
                int.TryParse(SafeGetItemProp(it, PROP_CELL_ITEMS), out itemCount);
            }

            string aliasStr = string.IsNullOrEmpty(alias) ? L("未命名", "未命名", "Unnamed") : alias;
            string fltStr = GetCategoryShortLabel(filterCat);
            string colorHex = used >= cap ? "#EF4444" : (used >= cap * 0.85f ? "#F59E0B" : "#38BDF8");
            string preview = BuildStorageCellSamplePreview(rec, 5);
            return L(
                $"<color=#E58A2E>[ME存储卡]</color> 备注：{aliasStr} | 过滤：{fltStr}\n容量：<color={colorHex}>{used} / {cap} 格</color>（{itemCount} 组物品，不限种类）\n<color=#9CA3AF>卡内代表物品：</color>\n{preview}",
                $"<color=#E58A2E>[ME存儲卡]</color> 備註：{aliasStr} | 過濾：{fltStr}\n容量：<color={colorHex}>{used} / {cap} 格</color>（{itemCount} 組物品，不限種類）\n<color=#9CA3AF>卡內代表物品：</color>\n{preview}",
                $"<color=#E58A2E>[ME Cell]</color> Tag: {aliasStr} | Filter: {fltStr}\nLoad: <color={colorHex}>{used} / {cap} slots</color> ({itemCount} stacks, any types)\n<color=#9CA3AF>Sample Contents:</color>\n{preview}"
            );
        }

        [HideFromIl2Cpp]
        public static bool IsMeDriveData(TerrainObjectData od)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (od == null) return false;
            try
            {
                int aid = od.objectAttrId;
                if (aid == CUSTOM_ME_DRIVE_ATTR_ID) return true;
                if (!od.isPlayerBuilt) return false;
                var mgr = Instance;
                if (mgr != null && mgr._vanillaCabinetShellAttrId >= 0 && aid != mgr._vanillaCabinetShellAttrId) return false;
                return string.Equals(od.GetProperty(0), PROP_AE_ME_DRIVE_TAG, StringComparison.Ordinal);
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        public static bool IsMeDriveObject(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            return obj != null && IsMeDriveData(obj.objectData);
        }

        [HideFromIl2Cpp]
        public static bool IsFiberPoleData(TerrainObjectData od)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (od == null) return false;
            try
            {
                int aid = od.objectAttrId;
                if (aid == CUSTOM_FIBER_POLE_ATTR_ID) return true;
                if (!od.isPlayerBuilt) return false;
                var mgr = Instance;
                if (mgr != null && mgr._vanillaPoleShellAttrId >= 0 && aid != mgr._vanillaPoleShellAttrId) return false;
                return string.Equals(od.GetProperty(0), PROP_AE_FIBER_POLE_TAG, StringComparison.Ordinal);
            }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        public static bool IsFiberPoleObject(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            return obj != null && IsFiberPoleData(obj.objectData);
        }

        [HideFromIl2Cpp]
        public static bool IsBuiltMeDrive(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (obj == null || obj.objectData == null || obj.gameObject == null) return false;
            if (!obj.gameObject.activeInHierarchy || !obj.isInUse) return false;
            if (!IsMeDriveData(obj.objectData)) return false;
            if (obj.isDestroyed || obj.destroyedFlag || obj.isNetUnplacedBlueprint) return false;
            if (IsTerrainObjectCurrentlyLifted(obj)) return false;
            return obj.objectData.craftFinishFlag || obj.IsBuildFinishApplied;
        }

        [HideFromIl2Cpp]
        public static bool IsBuiltFiberPole(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (obj == null || obj.objectData == null || obj.gameObject == null) return false;
            if (!obj.gameObject.activeInHierarchy || !obj.isInUse) return false;
            if (!IsFiberPoleData(obj.objectData)) return false;
            if (obj.isDestroyed || obj.destroyedFlag || obj.isNetUnplacedBlueprint) return false;
            if (IsTerrainObjectCurrentlyLifted(obj)) return false;
            return obj.objectData.craftFinishFlag || obj.IsBuildFinishApplied;
        }

        // ==========================================
        // 3. 原版合法建筑骨架查找 + 动态注册建造配方 & 4 张存储卡物品
        // ==========================================
        [HideFromIl2Cpp]
        public static void AppendAttrIfMissing(Il2CppSystem.Collections.Generic.List<TerrainObjectAttr> list, TerrainObjectAttr target)
        {
            if (list == null || target == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].id == target.id) return;
            }
            list.Add(target);
        }

        [HideFromIl2Cpp]
        private void ResolveVanillaShellAttrIds(GameController gc)
        {
            if (gc == null || gc.terrainObjectAttrDic == null) return;
            if (_vanillaCabinetShellAttrId >= 0 && _vanillaPoleShellAttrId >= 0) return;

            int fallbackAny = -1;
            var keys = new List<int>();
            foreach (var kv in gc.terrainObjectAttrDic) keys.Add(kv.Key);
            keys.Sort();

            foreach (int id in keys)
            {
                if (id < 0 || id >= 880000) continue; // 仅选用纯粹原版低 ID 实体，卸载任何 Mod 后 100% 合法！
                var a = gc.terrainObjectAttrDic[id];
                if (a == null || a.hasPrefab || a.isProductionObject) continue;
                string cn = a.chineseName ?? "";
                string en = a.englishName ?? "";
                if (fallbackAny < 0 && a.unlockByDefault && a.destructible) fallbackAny = id;

                if (_vanillaCabinetShellAttrId < 0 &&
                    (cn.Contains("木箱") || cn.Contains("储物箱") || cn.Contains("储藏箱") || cn.Contains("铁柜") || cn.Contains("金属柜") ||
                     en.IndexOf("Wooden Crate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     en.IndexOf("Storage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     en.IndexOf("Locker", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    _vanillaCabinetShellAttrId = id;
                }
                if (_vanillaPoleShellAttrId < 0 &&
                    (cn.Contains("木栅栏") || cn.Contains("路障") || cn.Contains("栅栏") || cn.Contains("灯柱") ||
                     en.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     en.IndexOf("Barricade", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    _vanillaPoleShellAttrId = id;
                }
            }
            if (_vanillaCabinetShellAttrId < 0) _vanillaCabinetShellAttrId = fallbackAny;
            if (_vanillaPoleShellAttrId < 0) _vanillaPoleShellAttrId = fallbackAny;
        }

        [HideFromIl2Cpp]
        private int ResolveIndustryOrVanillaMaterialId(ItemManager im, string indGuid, int vanillaFallbackId, string[] cnFallbackKeys, string[] enFallbackKeys)
        {
            if (im == null || im.itemAttrDic == null) return -1;
            if (!string.IsNullOrEmpty(indGuid))
            {
                int rid = BaseModData.ComputeRuntimeId(indGuid);
                if (rid != 0 && im.itemAttrDic.TryGetValue(rid, out var indAttr) && indAttr != null && !indAttr.isMissingMod)
                    return rid;
            }
            if (vanillaFallbackId >= 0 && im.itemAttrDic.ContainsKey(vanillaFallbackId))
                return vanillaFallbackId;

            foreach (var kv in im.itemAttrDic)
            {
                var a = kv.Value;
                if (a == null || a.isMissingMod) continue;
                string cn = a.ItemName ?? a.itemName ?? "";
                string en = a.ItemName_EN ?? "";
                if (cnFallbackKeys != null)
                {
                    for (int i = 0; i < cnFallbackKeys.Length; i++)
                        if (!string.IsNullOrEmpty(cnFallbackKeys[i]) && cn.Contains(cnFallbackKeys[i])) return kv.Key;
                }
                if (enFallbackKeys != null)
                {
                    for (int i = 0; i < enFallbackKeys.Length; i++)
                        if (!string.IsNullOrEmpty(enFallbackKeys[i]) && en.IndexOf(enFallbackKeys[i], StringComparison.OrdinalIgnoreCase) >= 0) return kv.Key;
                }
            }
            return -1;
        }

        [HideFromIl2Cpp]
        public void TryInjectMeAndFiberBuildings()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            EnsureMeAndFiberBuildingsInjectedImmediate();
            EnsureStorageCellsInjectedImmediate();
        }

        [HideFromIl2Cpp]
        public void EnsureMeAndFiberBuildingsInjectedImmediate()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            try
            {
                if (!_injectAllowed) return;
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || gc.terrainObjectAttrDic == null || gc.terrainObjectAttrDic.Count == 0) return;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                bool indLoaded = IsZedIndustryLoaded();
                if (_meBuildingsInjected && _lastKnownIndustryLoaded == indLoaded &&
                    gc.terrainObjectAttrDic.ContainsKey(CUSTOM_ME_DRIVE_ATTR_ID) &&
                    gc.terrainObjectAttrDic.ContainsKey(CUSTOM_FIBER_POLE_ATTR_ID) &&
                    AeMeDriveAttr != null && AeFiberPoleAttr != null)
                {
                    return;
                }

                _lastKnownIndustryLoaded = indLoaded;
                EnsureStorageAndFiberSpritesLoaded();
                ResolveVanillaShellAttrIds(gc);

                TerrainObjectAttr cloneBase = AeComputerAttr;
                if (cloneBase == null)
                {
                    foreach (var kv in gc.terrainObjectAttrDic)
                    {
                        if (kv.Key >= 0 && kv.Key < 880000 && kv.Value != null && kv.Value.recipeData != null && !kv.Value.hasPrefab)
                        {
                            cloneBase = kv.Value;
                            break;
                        }
                    }
                }
                if (cloneBase == null) return;

                int idAlu = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.ingot.duralumin", -1, new[] { "航空硬铝", "铝" }, new[] { "Duralumin", "Aluminum" });
                int idPcb = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.part.pcb_board", -1, new[] { "精密电路板", "电路板", "电子元件" }, new[] { "PCB", "Electronic" });
                int idSi = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.part.silicon_wafer", -1, new[] { "单晶硅", "晶圆" }, new[] { "Silicon Wafer", "Wafer" });
                int idCable = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.part.hv_cable", -1, new[] { "高压电缆", "电线", "线缆" }, new[] { "HV Cable", "Cable", "Wire" });
                if (idAlu < 0 || idPcb < 0 || idSi < 0 || idCable < 0) return;

                // 1) 注册 ME 磁盘驱动器 (889529)
                var driveRecipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                driveRecipeItems.Add(new RecipeItemData { itemId = idAlu, itemNumber = 6f });
                driveRecipeItems.Add(new RecipeItemData { itemId = idPcb, itemNumber = 3f });
                driveRecipeItems.Add(new RecipeItemData { itemId = idSi, itemNumber = 2f });
                driveRecipeItems.Add(new RecipeItemData { itemId = idCable, itemNumber = 2f });
                var driveRecipe = new RecipeData
                {
                    itemId = CUSTOM_ME_DRIVE_ATTR_ID,
                    outputItemNumber = 1,
                    craftTime = 16f,
                    fatigueCost = 5f,
                    iqReqiared = 0f,
                    craftReqiared = 0f,
                    craftDifficultyLevel = 1,
                    recipeItems = driveRecipeItems
                };

                TerrainObjectAttr dAttr = AeMeDriveAttr;
                if (dAttr == null)
                {
                    dAttr = UnityEngine.Object.Instantiate<TerrainObjectAttr>(cloneBase);
                    dAttr.hideFlags = HideFlags.HideAndDontSave;
                }
                dAttr.id = CUSTOM_ME_DRIVE_ATTR_ID;
                dAttr.chineseName = GetLocalizedMeDriveName();
                dAttr.englishName = "ME Drive Cabinet";
                dAttr.chineseDescription = GetLocalizedMeDriveDescription();
                dAttr.defaultHP = 380f;
                dAttr.colliderSize = new Vector2(1.42f, 0.90f);
                dAttr.spriteOffset = Vector2.zero;
                dAttr.randomSize = false;
                dAttr.isHollow = false;
                dAttr.hasPrefab = false;
                dAttr.hasCollision = true;
                dAttr.generateShadow = true;
                dAttr.inSightColorUpdate = true;
                dAttr.destructible = true;
                dAttr.canMove = true;
                dAttr.weight = 32f;
                dAttr.isProductionObject = false;
                dAttr.unlockByDefault = indLoaded;
                dAttr.techGenre = TechGenre.Electricity;
                dAttr.recipeData = driveRecipe;
                AeMeDriveAttr = dAttr;
                RegisterTerrainObjectAttrGlobal(gc, CUSTOM_ME_DRIVE_ATTR_ID, dAttr, driveRecipe, indLoaded);

                // 2) 注册 光纤数据中继杆 (889530)
                var poleRecipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                poleRecipeItems.Add(new RecipeItemData { itemId = idAlu, itemNumber = 2f });
                poleRecipeItems.Add(new RecipeItemData { itemId = idCable, itemNumber = 2f });
                poleRecipeItems.Add(new RecipeItemData { itemId = idSi, itemNumber = 1f });
                var poleRecipe = new RecipeData
                {
                    itemId = CUSTOM_FIBER_POLE_ATTR_ID,
                    outputItemNumber = 1,
                    craftTime = 6f,
                    fatigueCost = 2f,
                    iqReqiared = 0f,
                    craftReqiared = 0f,
                    craftDifficultyLevel = 0,
                    recipeItems = poleRecipeItems
                };

                TerrainObjectAttr pAttr = AeFiberPoleAttr;
                if (pAttr == null)
                {
                    pAttr = UnityEngine.Object.Instantiate<TerrainObjectAttr>(cloneBase);
                    pAttr.hideFlags = HideFlags.HideAndDontSave;
                }
                pAttr.id = CUSTOM_FIBER_POLE_ATTR_ID;
                pAttr.chineseName = GetLocalizedFiberPoleName();
                pAttr.englishName = "Fiber Data Relay Pole";
                pAttr.chineseDescription = GetLocalizedFiberPoleDescription();
                pAttr.defaultHP = 320f;
                pAttr.colliderSize = new Vector2(0.58f, 0.44f);
                pAttr.spriteOffset = Vector2.zero;
                pAttr.randomSize = false;
                pAttr.isHollow = false;
                pAttr.hasPrefab = false;
                pAttr.hasCollision = true;
                pAttr.generateShadow = true;
                pAttr.inSightColorUpdate = true;
                pAttr.destructible = true;
                pAttr.canMove = true;
                pAttr.weight = 14f;
                pAttr.isProductionObject = false;
                pAttr.unlockByDefault = indLoaded;
                pAttr.techGenre = TechGenre.Electricity;
                pAttr.recipeData = poleRecipe;
                AeFiberPoleAttr = pAttr;
                RegisterTerrainObjectAttrGlobal(gc, CUSTOM_FIBER_POLE_ATTR_ID, pAttr, poleRecipe, indLoaded);

                _meBuildingsInjected = true;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void RegisterTerrainObjectAttrGlobal(GameController gc, int attrId, TerrainObjectAttr attr, RecipeData recipe, bool addToBuildMenu)
        {
            gc.terrainObjectAttrDic[attrId] = attr;
            if (gc.terrainObjectPrefabDic != null && gc.defaultTerrainObjectPrefab != null)
                gc.terrainObjectPrefabDic[attrId] = gc.defaultTerrainObjectPrefab;

            if (gc.allTerrainObjectRecipeList != null)
            {
                bool found = false;
                for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                {
                    if (gc.allTerrainObjectRecipeList[i] != null && gc.allTerrainObjectRecipeList[i].itemId == attrId)
                    {
                        if (addToBuildMenu) gc.allTerrainObjectRecipeList[i] = recipe;
                        else gc.allTerrainObjectRecipeList.RemoveAt(i);
                        found = true;
                        break;
                    }
                }
                if (!found && addToBuildMenu) gc.allTerrainObjectRecipeList.Add(recipe);
            }

            if (gc.terrainObjectAttrTechGenreDic != null)
            {
                foreach (var genre in new TechGenre[] { TechGenre.Construction, TechGenre.Electricity })
                {
                    if (!gc.terrainObjectAttrTechGenreDic.ContainsKey(genre)) continue;
                    var list = gc.terrainObjectAttrTechGenreDic[genre];
                    if (list == null) continue;
                    int hitIdx = -1;
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i] != null && list[i].id == attrId) { hitIdx = i; break; }
                    }
                    if (addToBuildMenu)
                    {
                        if (hitIdx >= 0) list[hitIdx] = attr;
                        else list.Add(attr);
                    }
                    else if (hitIdx >= 0)
                    {
                        list.RemoveAt(hitIdx);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        public void EnsureStorageCellsInjectedImmediate()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            try
            {
                EnsureCellRuntimeIdsComputed();
                var im = ItemManager.instance;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                EnsureStorageAndFiberSpritesLoaded();
                bool indLoaded = IsZedIndustryLoaded();

                bool allOk = true;
                for (int t = 1; t <= 4; t++)
                {
                    ItemAttr cur;
                    if (_meCellItemIds[t] == 0 || !im.itemAttrDic.TryGetValue(_meCellItemIds[t], out cur) ||
                        cur == null || cur.isMissingMod || !string.Equals(cur.modGuid, GetStorageCellModGuid(t), StringComparison.Ordinal) ||
                        _meCellAttrs[t] == null)
                    {
                        allOk = false;
                        break;
                    }
                }
                if (_meCellsInjected && allOk && _lastKnownIndustryLoaded == indLoaded) return;

                ItemAttr cloneBase = im.GetItemAttrById(1093) ?? im.GetItemAttrById(1086) ?? im.GetItemAttrById(1092);
                if (cloneBase == null)
                {
                    foreach (var kv in im.itemAttrDic)
                    {
                        var a = kv.Value;
                        if (a != null && !a.isMissingMod && a.itemType == ItemType.Material && a.itemSize.x == 1 && a.itemSize.y == 1)
                        {
                            cloneBase = a;
                            break;
                        }
                    }
                }
                if (cloneBase == null) return;

                int idAlu = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.ingot.duralumin", -1, null, null);
                int idSi = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.part.silicon_wafer", -1, null, null);
                int idPcb = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.part.pcb_board", -1, null, null);
                int idBrass = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.ingot.brass", -1, null, null);
                int idAcid = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.chem.etching_acid", -1, null, null);
                int idTi = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.ingot.titanium", -1, null, null);
                int idCable = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.part.hv_cable", -1, null, null);
                int idBiolum = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.bio.biolum_fluid", -1, null, null);
                int idWc = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.ingot.tungsten_carbide", -1, null, null);
                int idNeural = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.bio.neural_bundle", -1, null, null);
                int idRtg = ResolveIndustryOrVanillaMaterialId(im, "xiyue.industry.nuclear.rtg_cell", -1, null, null);

                float[] weights = new float[] { 0f, 0.25f, 0.30f, 0.38f, 0.45f };
                float[] prices = new float[] { 0f, 160f, 580f, 1980f, 6400f };

                for (int t = 1; t <= 4; t++)
                {
                    int itemId = _meCellItemIds[t];
                    string modGuid = GetStorageCellModGuid(t);
                    ItemAttr attr = _meCellAttrs[t];
                    if (attr == null)
                    {
                        attr = UnityEngine.Object.Instantiate<ItemAttr>(cloneBase);
                        attr.hideFlags = HideFlags.HideAndDontSave;
                    }
                    attr.modGuid = modGuid;
                    attr.itemId = itemId;
                    attr.isMissingMod = false;
                    attr.hiddenItem = false;
                    attr.generateItemInRoom = false;
                    attr.generateItemInField = false;
                    attr.generateItemInCoastFloat = 0f;
                    attr.unlockByDefault = true;
                    attr.itemType = ItemType.Material;
                    attr.itemSize = new Vector2Int(2, 2);
                    attr.stackNumber = 1;
                    attr.maxGenerationNumber = 1;
                    attr.weight = weights[t];
                    attr.itemPrice = prices[t];
                    attr.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                    attr.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                    attr.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                    try { attr.InitItemAttr(); } catch { }

                    attr.itemName = GetLocalizedCellName(t);
                    attr.modLocaleName = attr.itemName;
                    attr.itemName_Runtime = attr.itemName;
                    attr.itemDescription = GetLocalizedCellPlainDesc(t);
                    attr.modLocaleDescription = attr.itemDescription;
                    attr.itemDescription_WithLanguage = attr.itemDescription;

                    RecipeData cellRecipe = BuildStorageCellRecipe(t, itemId, indLoaded, idAlu, idSi, idPcb, idBrass, idAcid, idTi, idCable, idBiolum, idWc, idNeural, idRtg);
                    if (cellRecipe != null)
                    {
                        var rAry = new Il2CppReferenceArray<RecipeData>(1);
                        rAry[0] = cellRecipe;
                        attr.recipeDataAry = rAry;
                    }
                    else
                    {
                        attr.recipeDataAry = new Il2CppReferenceArray<RecipeData>(0);
                    }

                    _meCellAttrs[t] = attr;
                    im.itemAttrDic[itemId] = attr;
                    try { im._missingModCache?.Remove(itemId); } catch { }
                    try { im._unresolvedIdLogged?.Remove(itemId); } catch { }

                    if (im.itemTypeAttrDic != null)
                    {
                        if (!im.itemTypeAttrDic.ContainsKey(ItemType.Material))
                            im.itemTypeAttrDic[ItemType.Material] = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
                        var tList = im.itemTypeAttrDic[ItemType.Material];
                        if (tList != null)
                        {
                            bool found = false;
                            for (int i = 0; i < tList.Count; i++)
                            {
                                if (tList[i] != null && tList[i].itemId == itemId) { tList[i] = attr; found = true; break; }
                            }
                            if (!found) tList.Add(attr);
                        }
                    }

                    if (cellRecipe != null)
                    {
                        try { im.RegisterModRecipes(attr); } catch { }
                        if (im.allRecipeList != null)
                        {
                            int hit = -1;
                            for (int i = 0; i < im.allRecipeList.Count; i++)
                            {
                                var rc = im.allRecipeList[i];
                                if (rc != null && rc.itemId == itemId) { hit = i; break; }
                            }
                            if (hit >= 0) im.allRecipeList[hit] = cellRecipe;
                            else im.allRecipeList.Add(cellRecipe);
                        }
                    }
                    else if (im.allRecipeList != null)
                    {
                        for (int i = im.allRecipeList.Count - 1; i >= 0; i--)
                        {
                            var rc = im.allRecipeList[i];
                            if (rc != null && rc.itemId == itemId) im.allRecipeList.RemoveAt(i);
                        }
                    }

                    if (_meCellSprites[t] != null)
                    {
                        ModSpriteRegistry.Register(itemId, "Main", _meCellSprites[t]);
                        ModSpriteRegistry.RegisterPPU(itemId, 64);
                    }
                }

                _meCellsInjected = true;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private RecipeData BuildStorageCellRecipe(
            int tier, int outItemId, bool indLoaded,
            int idAlu, int idSi, int idPcb, int idBrass, int idAcid, int idTi, int idCable, int idBiolum, int idWc, int idNeural, int idRtg)
        {
            if (!indLoaded) return null;
            var req = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
            CraftPlatform plat = CraftPlatform.workbench;

            if (tier == 1)
            {
                if (idAlu < 0 || idSi < 0 || idPcb < 0) return null;
                req.Add(new RecipeItemData { itemId = idAlu, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idSi, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idPcb, itemNumber = 1f });
            }
            else if (tier == 2)
            {
                if (_meCellItemIds[1] == 0 || idBrass < 0 || idAcid < 0 || idPcb < 0) return null;
                req.Add(new RecipeItemData { itemId = _meCellItemIds[1], itemNumber = 3f });
                req.Add(new RecipeItemData { itemId = idBrass, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idAcid, itemNumber = 1f });
                req.Add(new RecipeItemData { itemId = idPcb, itemNumber = 1f });
            }
            else if (tier == 3)
            {
                if (_meCellItemIds[2] == 0 || idTi < 0 || idCable < 0 || idBiolum < 0) return null;
                req.Add(new RecipeItemData { itemId = _meCellItemIds[2], itemNumber = 3f });
                req.Add(new RecipeItemData { itemId = idTi, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idCable, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idBiolum, itemNumber = 1f });
            }
            else if (tier == 4)
            {
                if (_meCellItemIds[3] == 0 || idWc < 0 || idNeural < 0 || idRtg < 0) return null;
                req.Add(new RecipeItemData { itemId = _meCellItemIds[3], itemNumber = 3f });
                req.Add(new RecipeItemData { itemId = idWc, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idNeural, itemNumber = 2f });
                req.Add(new RecipeItemData { itemId = idRtg, itemNumber = 1f });
            }

            return new RecipeData
            {
                itemId = outItemId,
                outputItemNumber = 1,
                craftPlatform = plat,
                craftTime = (4f + tier * 2f) / 1440f,
                fatigueCost = 2f + tier,
                iqReqiared = 0f,
                craftReqiared = 0f,
                craftDifficultyLevel = tier - 1,
                recipeItems = req
            };
        }

        // ==========================================
        // 4. 借壳转换 + 外观与 10 颗 LED 灯控制
        // ==========================================
        [HideFromIl2Cpp]
        public void OnMeOrFiberGhostCreated(TerrainObject ghost, bool isDrive)
        {
            if (ghost == null || ghost.objectData == null) return;
            EnsureStorageAndFiberSpritesLoaded();
            if (ghost.attr == null)
                ghost.attr = isDrive ? AeMeDriveAttr : AeFiberPoleAttr;
            ghost.craftingColor = new Color(0.42f, 0.84f, 1.0f, 0.80f);
            ghost.defaultSpriteColor = Color.white;
            EnforceMeOrFiberVisual(ghost, IsTerrainObjectCurrentlyLifted(ghost));
        }

        [HideFromIl2Cpp]
        public void OnMeOrFiberBuildFinishedOrInitialized(TerrainObject obj, bool justBuilt)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (obj == null || obj.objectData == null) return;
            var od = obj.objectData;
            bool isDrive = IsMeDriveData(od);
            bool isPole = !isDrive && IsFiberPoleData(od);
            if (!isDrive && !isPole) return;

            ResolveVanillaShellAttrIds(GameController.instance);
            EnsureStorageAndFiberSpritesLoaded();

            bool lifted = IsTerrainObjectCurrentlyLifted(obj);
            bool canFinish = !obj.isDestroyed && !obj.destroyedFlag && !obj.isNetUnplacedBlueprint && !lifted &&
                             (justBuilt || od.craftFinishFlag || obj.IsBuildFinishApplied);

            if (!canFinish)
            {
                if (isDrive)
                {
                    _liveMeDriveObjs.Remove(obj);
                    SetMeDriveLedActive(obj.Pointer, false);
                }
                else
                {
                    _liveFiberPoleObjs.Remove(obj);
                }
                EnforceMeOrFiberVisual(obj, lifted);
                return;
            }

            // 确认为真正建造完工（或读档已完工实例）：固化标记并在完工瞬间清除旧蓝图交互缓存
            od.craftFinishFlag = true;
            od.isPlayerBuilt = true;
            if (justBuilt)
            {
                if (isDrive) _meDriveInteractLangByPtr.Remove(obj.Pointer);
                else _fiberPoleInteractLangByPtr.Remove(obj.Pointer);
                _meDriveVisualAppliedPtrs.Remove(obj.Pointer);
                try
                {
                    if (InteractManager.instance != null && obj.gameObject != null)
                        InteractManager.instance.RemoveInteract(obj.gameObject);
                }
                catch { }
            }

            if (isDrive)
            {
                if (!string.Equals(od.GetProperty(0), PROP_AE_ME_DRIVE_TAG, StringComparison.Ordinal))
                    od.SetProperty(0, PROP_AE_ME_DRIVE_TAG);

                string uid = od.GetProperty(1);
                if (string.IsNullOrEmpty(uid))
                {
                    uid = "DRV_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                    od.SetProperty(1, uid);
                }
                if (string.IsNullOrEmpty(od.customName))
                    od.customName = GetLocalizedMeDriveName();

                // 第一重防丢：借壳原版合法家具柜 ID，删模组绝不报缺失或坏档！
                if (_vanillaCabinetShellAttrId >= 0 && od.objectAttrId == CUSTOM_ME_DRIVE_ATTR_ID)
                    od.objectAttrId = _vanillaCabinetShellAttrId;

                EnsureMeDriveLoadedAndSynced(obj, uid);
            }
            else
            {
                if (!string.Equals(od.GetProperty(0), PROP_AE_FIBER_POLE_TAG, StringComparison.Ordinal))
                    od.SetProperty(0, PROP_AE_FIBER_POLE_TAG);

                string uid = od.GetProperty(1);
                if (string.IsNullOrEmpty(uid))
                {
                    uid = "FBR_" + Guid.NewGuid().ToString("N").Substring(0, 10);
                    od.SetProperty(1, uid);
                }
                if (string.IsNullOrEmpty(od.customName))
                    od.customName = GetLocalizedFiberPoleName();

                if (_vanillaPoleShellAttrId >= 0 && od.objectAttrId == CUSTOM_FIBER_POLE_ATTR_ID)
                    od.objectAttrId = _vanillaPoleShellAttrId;

                RegisterOrUpdateFiberNodeFromObject(obj, uid, false);
            }

            EnforceMeOrFiberVisual(obj, lifted);
        }

        [HideFromIl2Cpp]
        public void EnforceMeOrFiberVisual(TerrainObject obj, bool isLiftedStep)
        {
            if (obj == null || obj.objectData == null) return;
            bool isDrive = IsMeDriveData(obj.objectData);
            bool isPole = !isDrive && IsFiberPoleData(obj.objectData);
            if (!isDrive && !isPole) return;

            EnsureStorageAndFiberSpritesLoaded();
            var sr = obj.spriteRenderer;
            if (sr == null) return;

            bool lifted = isLiftedStep || IsTerrainObjectCurrentlyLifted(obj);
            bool finished = !lifted && !obj.isNetUnplacedBlueprint && (obj.objectData.craftFinishFlag || obj.IsBuildFinishApplied);
            if ((isDrive && AeMeDriveAttr == null) || (isPole && AeFiberPoleAttr == null))
                TryInjectMeAndFiberBuildings();
            TerrainObjectAttr targetAttr = isDrive ? AeMeDriveAttr : AeFiberPoleAttr;
            SyncCustomBuildingCollider(obj, targetAttr, finished);

            if (lifted || !finished)
            {
                _meDriveVisualAppliedPtrs.Remove(obj.Pointer);
                Sprite bpSp = isDrive ? GetMeDriveSprite(true) : GetFiberPoleSprite(true);
                if (bpSp != null && sr.sprite != bpSp) sr.sprite = bpSp;
                if (obj.shadowObj != null || obj.outlineGO != null)
                    RefreshCustomBuildingShadowAfterSprite(obj, targetAttr, false);
                Color cur = sr.color;
                bool blockedRed = lifted && (cur.r > 0.70f && cur.g < 0.50f && cur.b < 0.50f);
                Color bpCol = blockedRed
                    ? new Color(1.0f, 0.28f, 0.28f, 0.84f)
                    : new Color(0.42f, 0.84f, 1.0f, 0.80f);
                if (!lifted) obj.craftingColor = bpCol;
                sr.color = bpCol;
                SetMeDriveLedActive(obj.Pointer, false);
                return;
            }

            Sprite solidSp = isDrive ? GetMeDriveSprite(false) : GetFiberPoleSprite(false);
            if (solidSp != null && sr.sprite != solidSp)
                sr.sprite = solidSp;

            if (!_meDriveVisualAppliedPtrs.Contains(obj.Pointer))
            {
                obj.defaultSpriteColor = Color.white;
                sr.color = Color.white;
                RefreshCustomBuildingShadowAfterSprite(obj, targetAttr, true);
                _meDriveVisualAppliedPtrs.Add(obj.Pointer);
            }
        }

        [HideFromIl2Cpp]
        private void SetMeDriveLedActive(IntPtr ptr, bool active)
        {
            MeDriveVisualRig rig;
            if (_meDriveRigByPtr.TryGetValue(ptr, out rig) && rig != null)
            {
                if (rig.LedRootGo != null && rig.LedRootGo.activeSelf != active)
                    rig.LedRootGo.SetActive(active);
                if (!active && rig.PowerWireLr != null && rig.PowerWireLr.gameObject != null && rig.PowerWireLr.gameObject.activeSelf)
                    rig.PowerWireLr.gameObject.SetActive(false);
            }
        }

        [HideFromIl2Cpp]
        private void DestroyMeDrivePowerWire(IntPtr ptr)
        {
            MeDriveVisualRig rig;
            if (_meDriveRigByPtr.TryGetValue(ptr, out rig) && rig != null && rig.PowerWireLr != null)
            {
                try
                {
                    if (rig.PowerWireLr.gameObject != null)
                        UnityEngine.Object.Destroy(rig.PowerWireLr.gameObject);
                }
                catch { }
                rig.PowerWireLr = null;
            }
        }

        [HideFromIl2Cpp]
        private void UpdateMeDrivePowerWire(TerrainObject driveObj, MeDriveVisualRig rig, SpriteRenderer hostSr, bool powered, bool hasSourceLink, Vector2 sourcePos)
        {
            if (rig == null) return;
            bool showWire = powered && hasSourceLink && !_hideSensorWires && driveObj != null && hostSr != null && hostSr.gameObject.activeInHierarchy;
            if (!showWire)
            {
                if (rig.PowerWireLr != null && rig.PowerWireLr.gameObject != null && rig.PowerWireLr.gameObject.activeSelf)
                    rig.PowerWireLr.gameObject.SetActive(false);
                return;
            }

            if (rig.PowerWireLr == null)
            {
                var wgo = new GameObject("AE_MeDrivePowerWire");
                wgo.hideFlags = HideFlags.HideAndDontSave;
                wgo.transform.SetParent(hostSr.transform, false);
                var lr = wgo.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.045f;
                lr.endWidth = 0.045f;
                if (_meDrivePowerWireMat == null)
                {
                    var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                    if (sh != null)
                    {
                        _meDrivePowerWireMat = new Material(sh);
                        _meDrivePowerWireMat.hideFlags = HideFlags.HideAndDontSave;
                        _pinnedAirdropAssets.Add(_meDrivePowerWireMat);
                    }
                }
                if (_meDrivePowerWireMat != null) lr.material = _meDrivePowerWireMat;
                Color wireColor = new Color(0.85f, 0.50f, 0.16f, 0.78f);
                lr.startColor = wireColor;
                lr.endColor = wireColor;
                rig.PowerWireLr = lr;
            }

            if (!rig.PowerWireLr.gameObject.activeSelf) rig.PowerWireLr.gameObject.SetActive(true);
            rig.PowerWireLr.gameObject.layer = hostSr.gameObject.layer;
            rig.PowerWireLr.sortingLayerID = hostSr.sortingLayerID;
            rig.PowerWireLr.sortingOrder = hostSr.sortingOrder + 1;
            rig.PowerWireLr.SetPosition(0, (Vector3)driveObj.transform.position + new Vector3(0f, 0.48f, 0f));
            rig.PowerWireLr.SetPosition(1, new Vector3(sourcePos.x, sourcePos.y + 0.25f, 0f));
        }

        [HideFromIl2Cpp]
        private void UpdateAllMeDriveLedVisuals()
        {
            if (Time.unscaledTime - _lastLedRefreshTime < 0.35f) return;
            _lastLedRefreshTime = Time.unscaledTime;

            EnsureStorageAndFiberSpritesLoaded();
            if (_ledPixelSprite == null) return;

            for (int i = _liveMeDriveObjs.Count - 1; i >= 0; i--)
            {
                var obj = _liveMeDriveObjs[i];
                if (obj == null || obj.gameObject == null || !IsBuiltMeDrive(obj))
                {
                    if (obj != null) SetMeDriveLedActive(obj.Pointer, false);
                    _liveMeDriveObjs.RemoveAt(i);
                    continue;
                }
                EnforceMeOrFiberVisual(obj, false);

                string driveUid = obj.objectData.GetProperty(1);
                MeDriveRecord drv = null;
                if (!string.IsNullOrEmpty(driveUid)) _meDrivesByUid.TryGetValue(driveUid, out drv);
                if (drv == null) continue;

                drv.Pos = obj.transform.position;
                drv.ZLayer = obj.objectData.zLayer;
                string srcLabel;
                Vector2 srcPos;
                bool hasSrcLink, genIdle;
                bool powered = EvaluateMeDrivePowerOnline(obj, out srcLabel, out srcPos, out hasSrcLink, out genIdle);
                drv.OnlinePowered = powered;
                drv.PowerSourceLabel = srcLabel;
                drv.NearbyGeneratorIdle = genIdle;

                var sr = obj.spriteRenderer;
                if (sr == null || !sr.gameObject.activeInHierarchy) continue;

                IntPtr ptr = obj.Pointer;
                MeDriveVisualRig rig;
                if (!_meDriveRigByPtr.TryGetValue(ptr, out rig) || rig == null || rig.LedRootGo == null)
                {
                    rig = CreateMeDriveLedRig(obj, sr);
                    _meDriveRigByPtr[ptr] = rig;
                }
                if (rig == null || rig.LedRootGo == null) continue;
                if (!rig.LedRootGo.activeSelf) rig.LedRootGo.SetActive(true);
                UpdateMeDrivePowerWire(obj, rig, sr, powered, hasSrcLink, srcPos);

                // Sync sprite bounds -> LED local positions (64x96, PPU=32, pivot=(0.484, 0.16))
                float spW = sr.sprite != null ? sr.sprite.rect.width : 64f;
                float spH = sr.sprite != null ? sr.sprite.rect.height : 96f;
                float ppu = sr.sprite != null ? sr.sprite.pixelsPerUnit : 32f;
                float pivX = sr.sprite != null ? sr.sprite.pivot.x : spW * 0.484f;
                float pivY = sr.sprite != null ? sr.sprite.pivot.y : spH * 0.16f;

                for (int s = 0; s < ME_DRIVE_SLOT_COUNT && s < _ledSlotCoords.Count; s++)
                {
                    var ledSr = rig.LedRenderers[s];
                    if (ledSr == null) continue;
                    var coord = _ledSlotCoords[s];
                    // Image coords have top-left (0,0), Unity sprite space has bottom-left (0,0)
                    float pxCenter = coord.X + coord.W * 0.5f;
                    float pyCenterFromBottom = spH - (coord.Y + coord.H * 0.5f);
                    float lx = (pxCenter - pivX) / ppu;
                    float ly = (pyCenterFromBottom - pivY) / ppu;
                    ledSr.transform.localPosition = new Vector3(lx, ly, 0f);
                    ledSr.transform.localScale = new Vector3(coord.W / 2f, coord.H / 2f, 1f);
                    ledSr.gameObject.layer = sr.gameObject.layer;
                    ledSr.sortingLayerID = sr.sortingLayerID;
                    ledSr.sortingOrder = sr.sortingOrder + 2;

                    string cellUid = drv.SlotCellUids[s];
                    if (!powered || string.IsNullOrEmpty(cellUid))
                    {
                        if (ledSr.enabled) ledSr.enabled = false;
                        continue;
                    }

                    MeCellRecord cell = null;
                    _meCellsByUid.TryGetValue(cellUid, out cell);
                    if (cell == null)
                    {
                        if (ledSr.enabled) ledSr.enabled = false;
                        continue;
                    }

                    if (!ledSr.enabled) ledSr.enabled = true;
                    float ratio = cell.MaxSlots > 0 ? (cell.UsedSlots / (float)cell.MaxSlots) : 0f;
                    if (ratio >= 0.999f)
                        ledSr.color = new Color32(226, 58, 56, 255);    // 红：彻底写满
                    else if (ratio >= 0.85f)
                        ledSr.color = new Color32(236, 148, 48, 255);   // 橙：将满
                    else if (ratio >= 0.50f)
                        ledSr.color = new Color32(66, 178, 245, 255);   // 蓝：已用半数以上
                    else
                        ledSr.color = new Color32(76, 224, 118, 255);   // 绿：空盘/充裕
                }
            }
        }

        [HideFromIl2Cpp]
        private MeDriveVisualRig CreateMeDriveLedRig(TerrainObject driveObj, SpriteRenderer hostSr)
        {
            var rig = new MeDriveVisualRig();
            rig.LedRootGo = new GameObject("AE_MeDriveLeds");
            rig.LedRootGo.hideFlags = HideFlags.HideAndDontSave;
            rig.LedRootGo.transform.SetParent(hostSr.transform, false);
            rig.LedRootGo.transform.localPosition = Vector3.zero;
            rig.LedRootGo.transform.localRotation = Quaternion.identity;
            rig.LedRootGo.transform.localScale = Vector3.one;

            for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
            {
                var g = new GameObject("Led_" + s);
                g.hideFlags = HideFlags.HideAndDontSave;
                g.transform.SetParent(rig.LedRootGo.transform, false);
                var lsr = g.AddComponent<SpriteRenderer>();
                lsr.sprite = _ledPixelSprite;
                lsr.enabled = false;
                rig.LedRenderers[s] = lsr;
            }
            return rig;
        }

        private static void EnsureZedIndustryPowerBridge()
        {
            if (_indPowerBridgeProbed) return;
            _indPowerBridgeProbed = true;
            try
            {
                Assembly indAsm = null;
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    var a = asms[i];
                    if (a != null && string.Equals(a.GetName().Name, "ZedIndustry", StringComparison.OrdinalIgnoreCase))
                    {
                        indAsm = a;
                        break;
                    }
                }
                if (indAsm == null) return;

                const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                var mgrType = indAsm.GetType("ZedIndustry.IndustryManager", false);
                if (mgrType != null)
                    _miIndGetLiveMachines = mgrType.GetMethod("GetLiveMachinesSnapshot", flags);

                var gridType = indAsm.GetType("ZedIndustry.IndustryPowerAndGrid", false);
                if (gridType != null)
                    _miIndGetCachedStatus = gridType.GetMethod("GetCachedStatus", flags, null, new Type[] { typeof(TerrainObject) }, null);

                var statusType = indAsm.GetType("ZedIndustry.GridPowerStatus", false);
                if (statusType != null)
                    _fiIndStatusConnected = statusType.GetField("ConnectedToGrid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                var bridgeType = indAsm.GetType("ZedIndustry.IndustryCrossoverBridge", false);
                if (bridgeType != null)
                    _miIndSampleRvPower = bridgeType.GetMethod("SampleNearbyRvWildernessPower", flags, null, new Type[] { typeof(Vector2), typeof(int), typeof(Vector2).MakeByRefType() }, null);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public bool EvaluateMeDrivePowerOnline(TerrainObject driveObj)
        {
            string srcLabel;
            Vector2 srcPos;
            bool hasSrcLink, genIdle;
            return EvaluateMeDrivePowerOnline(driveObj, out srcLabel, out srcPos, out hasSrcLink, out genIdle);
        }

        [HideFromIl2Cpp]
        public bool EvaluateMeDrivePowerOnline(TerrainObject driveObj, out string sourceLabel, out Vector2 sourcePos, out bool hasSourceLink, out bool nearbyGenIdle)
        {
            sourceLabel = "";
            sourcePos = Vector2.zero;
            hasSourceLink = false;
            nearbyGenIdle = false;
            if (driveObj == null || driveObj.objectData == null) return false;

            Vector2 pos = driveObj.transform.position;
            int z = driveObj.objectData.zLayer;

            try
            {
                // 1) 《废土重工 (ZedIndustry)》实时微电网电源：核反应堆 (889644) / 生物质发电机 (889651)
                EnsureZedIndustryPowerBridge();
                if (_miIndGetLiveMachines != null)
                {
                    var liveEnum = _miIndGetLiveMachines.Invoke(null, null) as IEnumerable;
                    if (liveEnum != null)
                    {
                        float bestDist = float.MaxValue;
                        int bestAid = -1;
                        Vector2 bestPos = Vector2.zero;

                        foreach (var item in liveEnum)
                        {
                            var o = item as TerrainObject;
                            if (o == null || o.objectData == null || o.gameObject == null) continue;
                            if (!o.gameObject.activeInHierarchy || !o.isInUse) continue;
                            if (o.isDestroyed || o.destroyedFlag || o.isNetUnplacedBlueprint) continue;
                            if (IsTerrainObjectCurrentlyLifted(o)) continue;

                            bool built = o.objectData.craftFinishFlag || o.IsBuildFinishApplied ||
                                         string.Equals(o.objectData.GetProperty(0), "zind_built", StringComparison.Ordinal);
                            if (!built || o.objectData.zLayer != z) continue;

                            int aid = o.objectData.objectAttrId;
                            if (aid != 889644 && aid != 889651) continue;

                            float d = Vector2.Distance(pos, o.transform.position);
                            if (d > 24f) continue;

                            bool genRunning = false;
                            if (_miIndGetCachedStatus != null && _fiIndStatusConnected != null)
                            {
                                object st = _miIndGetCachedStatus.Invoke(null, new object[] { o });
                                if (st != null)
                                    genRunning = (bool)_fiIndStatusConnected.GetValue(st);
                            }

                            if (genRunning)
                            {
                                if (d < bestDist)
                                {
                                    bestDist = d;
                                    bestAid = aid;
                                    bestPos = o.transform.position;
                                }
                            }
                            else
                            {
                                nearbyGenIdle = true;
                            }
                        }

                        if (bestAid > 0)
                        {
                            sourceLabel = bestAid == 889644
                                ? L("核反应堆", "核反應堆", "Nuclear Reactor")
                                : L("生物质发电机", "生物質發電機", "Biomass Generator");
                            sourcePos = bestPos;
                            hasSourceLink = true;
                            return true;
                        }
                    }
                }
                else if (IsZedIndustryLoaded())
                {
                    // 极少数反射签名不匹配时：3秒冷却兜底查找已建成且 <= 24m 的 889644 / 889651
                    if (Time.unscaledTime - _lastFallbackGenScanTime >= 3.0f)
                    {
                        _lastFallbackGenScanTime = Time.unscaledTime;
                        _cachedFallbackGenOnline = false;
                        _cachedFallbackGenLabel = "";
                        _cachedFallbackGenPos = Vector2.zero;

                        var liveObjs = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                        if (liveObjs != null)
                        {
                            float bestDist = float.MaxValue;
                            for (int i = 0; i < liveObjs.Length; i++)
                            {
                                var o = liveObjs[i];
                                if (o == null || o.objectData == null || o.gameObject == null || !o.gameObject.activeInHierarchy || !o.isInUse) continue;
                                if (o.isDestroyed || o.destroyedFlag || o.isNetUnplacedBlueprint) continue;
                                bool built = o.objectData.craftFinishFlag || o.IsBuildFinishApplied ||
                                             string.Equals(o.objectData.GetProperty(0), "zind_built", StringComparison.Ordinal);
                                if (!built || o.objectData.zLayer != z) continue;
                                int aid = o.objectData.objectAttrId;
                                if (aid != 889644 && aid != 889651) continue;
                                float d = Vector2.Distance(pos, o.transform.position);
                                if (d <= 24f && d < bestDist)
                                {
                                    bestDist = d;
                                    _cachedFallbackGenOnline = true;
                                    _cachedFallbackGenPos = o.transform.position;
                                    _cachedFallbackGenLabel = aid == 889644
                                        ? L("核反应堆", "核反應堆", "Nuclear Reactor")
                                        : L("生物质发电机", "生物質發電機", "Biomass Generator");
                                }
                            }
                        }
                    }

                    if (_cachedFallbackGenOnline)
                    {
                        sourceLabel = _cachedFallbackGenLabel;
                        sourcePos = _cachedFallbackGenPos;
                        hasSourceLink = true;
                        return true;
                    }
                }

                // 2) 原版发电厂 / 太阳能 / 蓄电池与电站电网（含电线杆传导）
                var pm = ProductionManager.instance;
                if (pm != null && pm.electricGrids != null)
                {
                    for (int g = 0; g < pm.electricGrids.Count; g++)
                    {
                        var grid = pm.electricGrids[g];
                        if (grid == null) continue;
                        bool gridHasJuice = false;
                        if (grid.generators != null)
                        {
                            for (int i = 0; i < grid.generators.Count; i++)
                            {
                                var gen = grid.generators[i];
                                if (gen == null || gen.powerSwitchOff) continue;
                                if (gen.isFurnaceBurning || gen.solarGenerationWatt > 1f || gen.reserveWattage > 1f)
                                {
                                    gridHasJuice = true;
                                    break;
                                }
                            }
                        }
                        if (!gridHasJuice && grid.storages != null)
                        {
                            for (int i = 0; i < grid.storages.Count; i++)
                            {
                                var st = grid.storages[i];
                                if (st != null && !st.powerSwitchOff && st.storedWh > 0.5f) { gridHasJuice = true; break; }
                            }
                        }
                        if (!gridHasJuice) continue;

                        float bestDist = float.MaxValue;
                        Vector2 bestPos = Vector2.zero;
                        bool foundNode = false;
                        foundNode |= TryFindNearestProductionPos(grid.generators, pos, z, 26f, ref bestPos, ref bestDist);
                        foundNode |= TryFindNearestProductionPos(grid.storages, pos, z, 26f, ref bestPos, ref bestDist);
                        foundNode |= TryFindNearestProductionPos(grid.poles, pos, z, 22f, ref bestPos, ref bestDist);
                        foundNode |= TryFindNearestProductionPos(grid.consumers, pos, z, 22f, ref bestPos, ref bestDist);
                        if (foundNode)
                        {
                            sourceLabel = L("基地电网", "基地電網", "Base Grid");
                            sourcePos = bestPos;
                            hasSourceLink = true;
                            return true;
                        }
                    }
                }

                // 3) 未入 grid 的独立运行原版发电机（兼容刚放好的单台发电机）
                var prods = TerrainObject_Production.activeObjects_Production;
                if (prods != null)
                {
                    float bestDist = float.MaxValue;
                    Vector2 bestPos = Vector2.zero;
                    for (int i = 0; i < prods.Count; i++)
                    {
                        var p = prods[i];
                        if (p == null || p.objectData == null || !p.objectData.craftFinishFlag) continue;
                        if (p.objectData.zLayer != z) continue;
                        float d = Vector2.Distance(pos, p.transform.position);
                        if (d > 26f) continue;
                        var pd = p.objectData.productionData ?? pm?.GetProductionDataById(p.objectData.productionObjectId);
                        if (pd != null && !pd.powerSwitchOff && (pd.isFurnaceBurning || pd.solarGenerationWatt > 1f || pd.storedWh > 0.5f))
                        {
                            if (d < bestDist)
                            {
                                bestDist = d;
                                bestPos = p.transform.position;
                            }
                        }
                    }
                    if (bestDist < float.MaxValue)
                    {
                        sourceLabel = L("基地电网", "基地電網", "Base Grid");
                        sourcePos = bestPos;
                        hasSourceLink = true;
                        return true;
                    }
                }

                // 4) 《废土房车 (ZedRV)》野外逆向供电兼容
                if (_miIndSampleRvPower != null)
                {
                    object[] args = new object[] { pos, z, Vector2.zero };
                    object ret = _miIndSampleRvPower.Invoke(null, args);
                    if (ret is float rvW && rvW > 0f)
                    {
                        sourceLabel = L("房车供电", "房車供電", "RV Power");
                        sourcePos = (Vector2)args[2];
                        hasSourceLink = true;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool TryFindNearestProductionPos(Il2CppSystem.Collections.Generic.List<ProductionData> list, Vector2 pos, int z, float radius, ref Vector2 bestPos, ref float bestDist)
        {
            if (list == null) return false;
            bool hit = false;
            for (int i = 0; i < list.Count; i++)
            {
                var pd = list[i];
                if (pd == null) continue;
                var to = pd.terrainObjectTemp;
                if (to != null && to.objectData != null && to.objectData.zLayer == z)
                {
                    float d = Vector2.Distance(pos, to.transform.position);
                    if (d <= radius && d < bestDist)
                    {
                        bestDist = d;
                        bestPos = to.transform.position;
                        hit = true;
                    }
                }
            }
            return hit;
        }

        // ==========================================
        // 5. 「1 格物品 = 1 点容量、不限种类」账本与虚拟 InventoryData 引擎
        // ==========================================
        [HideFromIl2Cpp]
        private static int GetItemGridArea(ItemAttr attr)
        {
            if (attr == null) return 1;
            int w = Mathf.Max(1, attr.itemSize.x);
            int h = Mathf.Max(1, attr.itemSize.y);
            return w * h;
        }

        [HideFromIl2Cpp]
        private static bool IsStackableFlatItemForMeCell(ItemData it, ItemAttr attr)
        {
            if (it == null || attr == null) return false;
            if (attr.stackNumber <= 1) return false;
            if (it.inventoryData != null) return false;
            if (attr.itemType == ItemType.RangedWeapon || attr.itemType == ItemType.MeleeWeapon ||
                attr.itemType == ItemType.Backpack || attr.itemType == ItemType.Clothing)
                return false;
            return true;
        }

        [HideFromIl2Cpp]
        private void RecalculateMeCellUsedSlots(MeCellRecord cell)
        {
            if (cell == null) return;
            cell.CachedSampleSummary = null;
            EnsureCellManagedInventory(cell);
            var inv = cell.ManagedInv;
            if (inv == null || inv.itemList == null)
            {
                cell.UsedSlots = 0;
                return;
            }

            var im = ItemManager.instance;
            var stackTotals = new Dictionary<int, float>();
            int nonStackSlots = 0;

            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it == null || it.itemNumberFloat <= 0.0001f) continue;
                var attr = im != null ? im.GetItemAttrById(it.itemId) : null;
                int area = GetItemGridArea(attr);
                if (IsStackableFlatItemForMeCell(it, attr))
                {
                    float prev;
                    stackTotals.TryGetValue(it.itemId, out prev);
                    stackTotals[it.itemId] = prev + it.itemNumberFloat;
                }
                else
                {
                    nonStackSlots += area;
                }
            }

            int stackSlots = 0;
            foreach (var kv in stackTotals)
            {
                var attr = im != null ? im.GetItemAttrById(kv.Key) : null;
                int maxStack = (attr != null && attr.stackNumber > 0) ? attr.stackNumber : 1;
                int area = GetItemGridArea(attr);
                int stacksNeeded = Mathf.CeilToInt(kv.Value / (float)maxStack);
                stackSlots += Mathf.Max(1, stacksNeeded) * area;
            }

            cell.UsedSlots = nonStackSlots + stackSlots;
            cell.RemoteSyncedItemCount = inv.itemList.Count;
        }

        [HideFromIl2Cpp]
        private int ComputeProjectedSlotsAfterAdding(MeCellRecord cell, ItemData candidate, float addCount)
        {
            if (cell == null || candidate == null) return int.MaxValue;
            EnsureCellManagedInventory(cell);
            var im = ItemManager.instance;
            var attr = im != null ? im.GetItemAttrById(candidate.itemId) : null;
            int area = GetItemGridArea(attr);

            if (!IsStackableFlatItemForMeCell(candidate, attr))
                return cell.UsedSlots + area;

            int maxStack = (attr != null && attr.stackNumber > 0) ? attr.stackNumber : 1;
            float curQty = 0f;
            var list = cell.ManagedInv?.itemList;
            if (list != null)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var x = list[i];
                    if (x != null && x.itemId == candidate.itemId && x.itemNumberFloat > 0.0001f)
                        curQty += x.itemNumberFloat;
                }
            }
            int prevSlots = curQty > 0.0001f ? Mathf.Max(1, Mathf.CeilToInt(curQty / (float)maxStack)) * area : 0;
            int nextSlots = Mathf.Max(1, Mathf.CeilToInt((curQty + addCount) / (float)maxStack)) * area;
            return cell.UsedSlots - prevSlots + nextSlots;
        }

        [HideFromIl2Cpp]
        private void EnsureCellManagedInventory(MeCellRecord cell)
        {
            if (cell == null) return;
            if (cell.ManagedInv != null)
            {
                _meCellsByInvPtr[cell.ManagedInv.Pointer] = cell;
                return;
            }

            var inv = new InventoryData();
            inv.inventoryId = "AE_MECELL_" + cell.CellUid;
            inv.inventorySizeX = 128;
            inv.inventorySizeY = 128;
            inv.inventoryTitleName = string.IsNullOrEmpty(cell.Alias) ? GetLocalizedCellName(cell.Tier) : cell.Alias;
            if (inv.itemList == null) inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
            cell.ManagedInv = inv;
            _meCellsByInvPtr[inv.Pointer] = cell;

            if (cell.SerializedItems != null && cell.SerializedItems.Count > 0)
            {
                for (int i = 0; i < cell.SerializedItems.Count; i++)
                {
                    try
                    {
                        byte[] raw = Convert.FromBase64String(cell.SerializedItems[i]);
                        var il = new Il2CppStructArray<byte>(raw);
                        var it = NetSharedInventory.DeserializeItem(il);
                        if (it != null && it.itemNumberFloat > 0.0001f)
                            inv.itemList.Add(it);
                    }
                    catch { }
                }
            }
            RecalculateMeCellUsedSlots(cell);
        }

        [HideFromIl2Cpp]
        public bool IsManagedMeCellInventory(InventoryData inv)
        {
            return inv != null && _meCellsByInvPtr.ContainsKey(inv.Pointer);
        }

        [HideFromIl2Cpp]
        public bool TryAddItemToManagedMeCell(InventoryData inv, ItemData item, out bool partiallyAdded, bool allowPartial)
        {
            partiallyAdded = false;
            if (inv == null || item == null || item.itemNumberFloat <= 0.0001f) return false;
            MeCellRecord cell;
            if (!_meCellsByInvPtr.TryGetValue(inv.Pointer, out cell) || cell == null) return false;

            // 严禁把存储卡套娃塞进存储卡自己！
            if (GetStorageCellTierByItemId(item.itemId) > 0) return false;

            // 可选分类过滤（默认 0 = 不限制种类全放行！）
            var im = ItemManager.instance;
            var attr = im != null ? im.GetItemAttrById(item.itemId) : null;
            if (cell.FilterCat != 0)
            {
                int cat = GetCategoryIndex(item.itemId, attr);
                if (cat != cell.FilterCat) return false;
            }

            float wantQty = item.itemNumberFloat;
            if (!IsStackableFlatItemForMeCell(item, attr))
            {
                if (ComputeProjectedSlotsAfterAdding(cell, item, wantQty) > cell.MaxSlots)
                    return false;
                var clone = CloneItemForMeCell(item);
                if (clone == null) return false;
                inv.itemList.Add(clone);
                item.itemNumberFloat = 0f;
                OnManagedMeCellInventoryMutated(inv);
                return true;
            }

            int maxStack = (attr != null && attr.stackNumber > 0) ? attr.stackNumber : 1;
            int area = GetItemGridArea(attr);
            int curUsedBefore = cell.UsedSlots;
            if (curUsedBefore > cell.MaxSlots) return false;

            // 计算在不超 MaxSlots 的前提下最多能接收多少数量
            float curSameQty = 0f;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var x = inv.itemList[i];
                if (x != null && x.itemId == item.itemId && x.itemNumberFloat > 0.0001f)
                    curSameQty += x.itemNumberFloat;
            }
            int prevSameStacks = curSameQty > 0.0001f ? Mathf.Max(1, Mathf.CeilToInt(curSameQty / (float)maxStack)) : 0;
            int maxAddWholeStacks = Mathf.Max(0, (cell.MaxSlots - cell.UsedSlots) / area);
            float maxAcceptableQty = (prevSameStacks + maxAddWholeStacks) * (float)maxStack - curSameQty;
            if (maxAcceptableQty <= 0.0001f) return false;

            float acceptQty = wantQty;
            if (acceptQty > maxAcceptableQty)
            {
                if (!allowPartial) return false;
                acceptQty = Mathf.Floor(maxAcceptableQty);
                if (acceptQty <= 0.0001f) return false;
                partiallyAdded = true;
            }

            float rem = acceptQty;
            for (int i = 0; i < inv.itemList.Count && rem > 0.0001f; i++)
            {
                var ex = inv.itemList[i];
                if (ex == null || ex.itemId != item.itemId || ex.itemNumberFloat >= maxStack - 0.0001f) continue;
                float room = maxStack - ex.itemNumberFloat;
                float addHere = Mathf.Min(rem, room);
                ex.itemNumberFloat += addHere;
                rem -= addHere;
            }
            while (rem > 0.0001f)
            {
                float batch = Mathf.Min(rem, maxStack);
                var neu = CloneItemForMeCell(item);
                if (neu == null) break;
                neu.itemNumberFloat = batch;
                inv.itemList.Add(neu);
                rem -= batch;
            }

            float actuallyAdded = acceptQty - rem;
            if (actuallyAdded <= 0.0001f) return false;
            item.itemNumberFloat = Mathf.Max(0f, wantQty - actuallyAdded);
            partiallyAdded = item.itemNumberFloat > 0.0001f;
            OnManagedMeCellInventoryMutated(inv);
            return true;
        }

        [HideFromIl2Cpp]
        private static ItemData CloneItemForMeCell(ItemData src)
        {
            if (src == null) return null;
            try
            {
                var bytes = NetSharedInventory.SerializeItem(src);
                if (bytes != null && bytes.Length > 0)
                {
                    var clone = NetSharedInventory.DeserializeItem(bytes);
                    if (clone != null) return clone;
                }
            }
            catch { }
            try { return AETerminalManager.Instance != null ? AETerminalManager.Instance.SafeCopyItemData(src) : null; }
            catch { return null; }
        }

        [HideFromIl2Cpp]
        public void OnManagedMeCellInventoryMutated(InventoryData inv)
        {
            MeCellRecord cell;
            if (inv == null || !_meCellsByInvPtr.TryGetValue(inv.Pointer, out cell) || cell == null) return;
            if (inv.itemList != null)
            {
                for (int i = inv.itemList.Count - 1; i >= 0; i--)
                {
                    if (inv.itemList[i] == null || inv.itemList[i].itemNumberFloat <= 0.0001f)
                        inv.itemList.RemoveAt(i);
                }
            }
            RecalculateMeCellUsedSlots(cell);
            cell.NeedsReserialize = true;
            MarkMeVaultDirty();
            _lastLedRefreshTime = -10f;
            InvalidateItemCountSnapshot();
        }

        [HideFromIl2Cpp]
        private static string SafeGetItemProp(ItemData it, string key)
        {
            if (it == null || string.IsNullOrEmpty(key)) return "";
            try { return it.GetProperty(key) ?? ""; } catch { return ""; }
        }

        [HideFromIl2Cpp]
        private static void SafeSetItemProp(ItemData it, string key, string val)
        {
            if (it == null || string.IsNullOrEmpty(key)) return;
            try { it.SetProperty(key, val ?? ""); } catch { }
        }

        [HideFromIl2Cpp]
        private MeCellRecord GetOrCreateRecordFromCellItem(ItemData cellItem)
        {
            if (cellItem == null) return null;
            int tier = GetStorageCellTierByItemId(cellItem.itemId);
            if (tier <= 0) return null;

            string uid = SafeGetItemProp(cellItem, PROP_CELL_UID);
            if (string.IsNullOrEmpty(uid))
            {
                uid = "CELL_" + Guid.NewGuid().ToString("N").Substring(0, 12);
                SafeSetItemProp(cellItem, PROP_CELL_UID, uid);
            }
            SafeSetItemProp(cellItem, PROP_CELL_TIER, tier.ToString(CultureInfo.InvariantCulture));

            MeCellRecord rec;
            if (!_meCellsByUid.TryGetValue(uid, out rec) || rec == null)
            {
                rec = new MeCellRecord
                {
                    CellUid = uid,
                    Tier = tier,
                    MaxSlots = ME_CELL_CAPACITIES[tier],
                    Alias = SafeGetItemProp(cellItem, PROP_CELL_ALIAS)
                };
                int flt = 0; int.TryParse(SafeGetItemProp(cellItem, PROP_CELL_FILTER), out flt);
                int pri = 1; if (!int.TryParse(SafeGetItemProp(cellItem, PROP_CELL_PRIORITY), out pri)) pri = 1;
                rec.FilterCat = Mathf.Clamp(flt, 0, 8);
                rec.Priority = Mathf.Clamp(pri, 0, 2);
                _meCellsByUid[uid] = rec;
                MarkMeVaultDirty();
            }
            else
            {
                rec.Tier = tier;
                rec.MaxSlots = ME_CELL_CAPACITIES[tier];
            }

            EnsureCellManagedInventory(rec);
            StampCellItemSummary(cellItem, rec);
            return rec;
        }

        [HideFromIl2Cpp]
        private static void StampCellItemSummary(ItemData cellItem, MeCellRecord rec)
        {
            if (cellItem == null || rec == null) return;
            SafeSetItemProp(cellItem, PROP_CELL_UID, rec.CellUid);
            SafeSetItemProp(cellItem, PROP_CELL_TIER, rec.Tier.ToString(CultureInfo.InvariantCulture));
            SafeSetItemProp(cellItem, PROP_CELL_ALIAS, rec.Alias ?? "");
            SafeSetItemProp(cellItem, PROP_CELL_FILTER, rec.FilterCat.ToString(CultureInfo.InvariantCulture));
            SafeSetItemProp(cellItem, PROP_CELL_PRIORITY, rec.Priority.ToString(CultureInfo.InvariantCulture));
            SafeSetItemProp(cellItem, PROP_CELL_USED, rec.UsedSlots.ToString(CultureInfo.InvariantCulture));
            int cnt = rec.ManagedInv != null && rec.ManagedInv.itemList != null ? rec.ManagedInv.itemList.Count : rec.SerializedItems.Count;
            SafeSetItemProp(cellItem, PROP_CELL_ITEMS, cnt.ToString(CultureInfo.InvariantCulture));
        }

        // ==========================================
        // 6. 并入终端 ContainerNode & 交互接管 & 安全拆除
        // ==========================================
        [HideFromIl2Cpp]
        public void AppendOnlineMeCellsToTerminal(TerrainObject currentTerminal, List<ContainerNode> targetConnected, HashSet<IntPtr> seenInvPtrs, HashSet<string> seenKeys)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            EnsureMeVaultLoadedForCurrentWorld();
            var onlineDriveUids = CollectOnlineConnectedDriveUids(currentTerminal);
            if (onlineDriveUids.Count == 0) return;

            var cellNodes = new List<ContainerNode>();
            foreach (var dUid in onlineDriveUids)
            {
                MeDriveRecord drv;
                if (!_meDrivesByUid.TryGetValue(dUid, out drv) || drv == null) continue;
                for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
                {
                    string cUid = drv.SlotCellUids[s];
                    if (string.IsNullOrEmpty(cUid)) continue;
                    MeCellRecord cell;
                    if (!_meCellsByUid.TryGetValue(cUid, out cell) || cell == null) continue;

                    EnsureCellManagedInventory(cell);
                    if (cell.ManagedInv == null || !seenInvPtrs.Add(cell.ManagedInv.Pointer)) continue;
                    string key = "MECELL_" + cell.CellUid;
                    if (!seenKeys.Add(key)) continue;

                    string label = string.IsNullOrEmpty(cell.Alias)
                        ? string.Format("{0} [{1}/{2}]", GetLocalizedCellName(cell.Tier), cell.UsedSlots, cell.MaxSlots)
                        : string.Format("{0} [{1}/{2}]", cell.Alias, cell.UsedSlots, cell.MaxSlots);

                    cellNodes.Add(new ContainerNode
                    {
                        Key = key,
                        DisplayName = label,
                        WorldPos = drv.Pos,
                        ZLayer = drv.ZLayer,
                        TerrainObj = null,
                        Inventory = cell.ManagedInv,
                        DistanceToTerminal = 0f,
                        IsConnected = true,
                        IsMeStorageCell = true,
                        MeCellPriority = cell.Priority,
                        MeCellUid = cell.CellUid
                    });
                }
            }

            // 按优先级高->中->低排序并追加进连通仓储列表
            cellNodes.Sort((a, b) => a.MeCellPriority.CompareTo(b.MeCellPriority));
            for (int i = 0; i < cellNodes.Count; i++)
                targetConnected.Add(cellNodes[i]);
        }

        [HideFromIl2Cpp]
        public string TryGetMeCellKeyByInv(InventoryData inv)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return "";
            if (inv == null) return "";
            MeCellRecord rec;
            if (_meCellsByInvPtr.TryGetValue(inv.Pointer, out rec) && rec != null && !string.IsNullOrEmpty(rec.CellUid))
                return "MECELL_" + rec.CellUid;
            return "";
        }

        [HideFromIl2Cpp]
        public ContainerNode TryFindMeCellContainerNodeByKey(string key)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return null;
            if (string.IsNullOrEmpty(key) || !key.StartsWith("MECELL_", StringComparison.Ordinal)) return null;
            string cellUid = key.Substring(7);
            if (string.IsNullOrEmpty(cellUid)) return null;
            MeCellRecord cell;
            if (!_meCellsByUid.TryGetValue(cellUid, out cell) || cell == null) return null;
            EnsureCellManagedInventory(cell);
            if (cell.ManagedInv == null) return null;
            return new ContainerNode
            {
                Key = key,
                DisplayName = string.IsNullOrEmpty(cell.Alias) ? GetLocalizedCellName(cell.Tier) : cell.Alias,
                WorldPos = Vector2.zero,
                ZLayer = 0,
                TerrainObj = null,
                Inventory = cell.ManagedInv,
                DistanceToTerminal = 0f,
                IsConnected = true,
                IsMeStorageCell = true,
                MeCellPriority = cell.Priority,
                MeCellUid = cell.CellUid
            };
        }

        [HideFromIl2Cpp]
        public void NotifyMeCellNetSyncedIfOnline(InventoryData inv, bool isOnHost)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            MeCellRecord cell;
            if (inv == null || !_meCellsByInvPtr.TryGetValue(inv.Pointer, out cell) || cell == null) return;
            RecalculateMeCellUsedSlots(cell);
            cell.NeedsReserialize = true;
            _lastLedRefreshTime = -10f;
            if (isOnHost)
            {
                MarkMeVaultDirty();
                BroadcastMeDriveSyncIfOnline();
            }
        }

        [HideFromIl2Cpp]
        private List<string> CollectOnlineConnectedDriveUids(TerrainObject currentTerminal)
        {
            var result = new List<string>();
            var added = new HashSet<string>(StringComparer.Ordinal);

            // 1) 本地当前终端及其光纤网络连通的终端位置列表
            var termAnchors = CollectFiberConnectedTerminalPositions(currentTerminal);

            foreach (var kv in _meDrivesByUid)
            {
                var drv = kv.Value;
                if (drv == null) continue;
                bool matched = false;

                // 本地附近已加载驱动器优先做实时通电判断
                TerrainObject liveObj = FindLiveMeDriveObjectByUid(drv.DriveUid);
                if (liveObj != null)
                {
                    if (!EvaluateMeDrivePowerOnline(liveObj)) continue;
                    drv.OnlinePowered = true;
                    drv.Pos = liveObj.transform.position;
                    drv.ZLayer = liveObj.objectData.zLayer;
                }
                else
                {
                    // 远端区块未加载（通过光纤跨区连通的基地）：若记录断电则跳过，通电即实时直连！
                    if (!drv.OnlinePowered) continue;
                }

                for (int i = 0; i < termAnchors.Count; i++)
                {
                    var ta = termAnchors[i];
                    if (ta.ZLayer == drv.ZLayer && Vector2.Distance(ta.Pos, drv.Pos) <= MAX_CONTAINER_WIRE_RADIUS + 4f)
                    {
                        matched = true;
                        break;
                    }
                }
                if (matched && added.Add(drv.DriveUid))
                    result.Add(drv.DriveUid);
            }
            return result;
        }

        [HideFromIl2Cpp]
        private TerrainObject FindLiveMeDriveObjectByUid(string driveUid)
        {
            if (string.IsNullOrEmpty(driveUid)) return null;
            for (int i = 0; i < _liveMeDriveObjs.Count; i++)
            {
                var o = _liveMeDriveObjs[i];
                if (IsBuiltMeDrive(o) && string.Equals(o.objectData.GetProperty(1), driveUid, StringComparison.Ordinal))
                    return o;
            }
            return null;
        }

        [HideFromIl2Cpp]
        private void EnsureMeDriveLoadedAndSynced(TerrainObject obj, string driveUid)
        {
            if (obj == null || string.IsNullOrEmpty(driveUid)) return;
            EnsureMeVaultLoadedForCurrentWorld();

            bool foundLive = false;
            for (int i = 0; i < _liveMeDriveObjs.Count; i++)
            {
                if (_liveMeDriveObjs[i] != null && _liveMeDriveObjs[i].Pointer == obj.Pointer)
                {
                    foundLive = true;
                    break;
                }
            }
            if (!foundLive) _liveMeDriveObjs.Add(obj);

            MeDriveRecord drv;
            string srcLabel;
            Vector2 srcPos;
            bool hasSrcLink, genIdle;
            bool powered = EvaluateMeDrivePowerOnline(obj, out srcLabel, out srcPos, out hasSrcLink, out genIdle);

            if (!_meDrivesByUid.TryGetValue(driveUid, out drv) || drv == null)
            {
                string g, mid, w; bool rem;
                GetCurrentWorldAndMapIdentity(out g, out mid, out w, out rem);
                drv = new MeDriveRecord
                {
                    DriveUid = driveUid,
                    Alias = obj.objectData != null && !string.IsNullOrEmpty(obj.objectData.customName) ? obj.objectData.customName : GetLocalizedMeDriveName(),
                    Pos = obj.transform.position,
                    ZLayer = obj.objectData != null ? obj.objectData.zLayer : 0,
                    MapId = mid ?? "",
                    OnlinePowered = powered,
                    PowerSourceLabel = srcLabel,
                    NearbyGeneratorIdle = genIdle
                };
                _meDrivesByUid[driveUid] = drv;
                MarkMeVaultDirty();
            }
            else
            {
                drv.Pos = obj.transform.position;
                if (obj.objectData != null) drv.ZLayer = obj.objectData.zLayer;
                drv.OnlinePowered = powered;
                drv.PowerSourceLabel = srcLabel;
                drv.NearbyGeneratorIdle = genIdle;
            }
        }

        [HideFromIl2Cpp]
        public void MaintainNearbyMeDrivesAndFiberPoles()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            if (p == null) return;
            Vector2 pPos = p.transform.position;

            EnsureMeVaultLoadedForCurrentWorld();
            UpdateAllMeDriveLedVisuals();
            MaintainFiberNetworkTick(p);

            for (int i = 0; i < _liveMeDriveObjs.Count; i++)
            {
                var d = _liveMeDriveObjs[i];
                if (!IsBuiltMeDrive(d)) continue;
                float sqr = ((Vector2)d.transform.position - pPos).sqrMagnitude;
                if (sqr <= 14.44f) d.isPlayerInRange = true;
                if (sqr <= 36f) EnsureMeDriveInteractRegistered(d);
            }

            for (int i = 0; i < _liveFiberPoleObjs.Count; i++)
            {
                var fp = _liveFiberPoleObjs[i];
                if (!IsBuiltFiberPole(fp)) continue;
                float sqr = ((Vector2)fp.transform.position - pPos).sqrMagnitude;
                if (sqr <= 14.44f) fp.isPlayerInRange = true;
                if (sqr <= 36f) EnsureFiberPoleInteractRegistered(fp);
            }

            if (_meVaultDirty && Time.unscaledTime - _meVaultLastDirtyTime >= 1.2f)
                SaveMeVaultNow();
            if (_fiberTopoDirty && Time.unscaledTime - _fiberTopoLastDirtyTime >= 1.2f)
                SaveFiberTopologyNow();
        }

        [HideFromIl2Cpp]
        private void EnsureMeDriveInteractRegistered(TerrainObject driveObj)
        {
            if (driveObj == null || !IsBuiltMeDrive(driveObj) || InteractManager.instance == null || driveObj.gameObject == null) return;
            GameObject go = driveObj.gameObject;
            IntPtr ptr = driveObj.Pointer;

            bool hasData = InteractManager.instance.HasInteractData(go);
            int readyLang;
            if (hasData && _meDriveInteractLangByPtr.TryGetValue(ptr, out readyLang) && readyLang == s_effectiveLang)
                return;

            if (!hasData)
            {
                try { driveObj.TryAddDismantleInteract(); } catch { }
                hasData = InteractManager.instance.HasInteractData(go);
            }
            if (!hasData)
            {
                var iod = new InteractObjectData
                {
                    interactObject = go,
                    interactType = InteractType.TerrainObject,
                    interactRange = 3.6f,
                    maxPlayerInteractRange = 4.0f,
                    mouseInteractRange = 3.8f,
                    inSightInteractFlag = false,
                    outOfRangeHint = false,
                    interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>()
                };
                InjectMeOrFiberCardInteract(iod, go, driveObj);
                InteractManager.instance.AddInteractObjectData(iod);
            }
            else
            {
                var list = InteractManager.instance.interactObjectDataList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var iod = list[i];
                        var iGo = iod?.interactObject?.TryCast<GameObject>();
                        if (iGo != null && iGo.Pointer == go.Pointer)
                        {
                            InjectMeOrFiberCardInteract(iod, go, driveObj);
                            break;
                        }
                    }
                }
            }
            _meDriveInteractLangByPtr[ptr] = s_effectiveLang;
        }

        [HideFromIl2Cpp]
        public bool InjectMeOrFiberCardInteract(InteractObjectData iod, GameObject go, TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (iod == null || go == null || obj == null || obj.objectData == null || iod.interactDataList == null)
                return false;

            bool isDrive = IsMeDriveData(obj.objectData);
            bool isPole = !isDrive && IsFiberPoleData(obj.objectData);
            if (!isDrive && !isPole) return false;

            if ((isDrive && !IsBuiltMeDrive(obj)) || (isPole && !IsBuiltFiberPole(obj)))
                return true; // 未建成蓝图留给原版建造动作

            iod.interactRange = Mathf.Max(iod.interactRange, 3.6f);
            iod.maxPlayerInteractRange = Mathf.Max(iod.maxPlayerInteractRange, 4.0f);
            iod.mouseInteractRange = Mathf.Max(iod.mouseInteractRange, 3.8f);
            iod.inSightInteractFlag = false;
            iod.outOfRangeHint = false;

            iod.interactDataList.Clear();
            if (isDrive)
            {
                var openD = new InteractData
                {
                    interactStr = L("打开【ME 磁盘驱动器】", "打開【ME 磁碟驅動器】", "Open ME Drive Cabinet"),
                    interactButtonName = GetInteractButtonName(),
                    holdingTime = 0f,
                    interactObjectTemp = go,
                    interactAction = GetOrCreateMeDriveOpenAction(obj)
                };
                iod.interactDataList.Add(openD);

                var disD = new InteractData
                {
                    interactStr = L("安全拆除【ME 磁盘驱动器】（自动退回所有存储卡）", "安全拆除【ME 磁碟驅動器】（自動退回所有存儲卡）", "Safely Dismantle ME Drive (Returns all cells)"),
                    interactButtonName = GetDismantleButtonName(),
                    holdingTime = 1.0f,
                    interactObjectTemp = go,
                    interactAction = GetOrCreateMeDriveDismantleAction(obj)
                };
                iod.interactDataList.Add(disD);
                _meDriveInteractLangByPtr[obj.Pointer] = s_effectiveLang;
            }
            else
            {
                var openD = new InteractData
                {
                    interactStr = L("查看【光纤数据网络】", "查看【光纖數據網路】", "Inspect Fiber Data Network"),
                    interactButtonName = GetInteractButtonName(),
                    holdingTime = 0f,
                    interactObjectTemp = go,
                    interactAction = GetOrCreateFiberPoleInspectAction(obj)
                };
                iod.interactDataList.Add(openD);

                var disD = new InteractData
                {
                    interactStr = L("拆除【光纤数据中继杆】（不触发断缆报警）", "拆除【光纖數據中繼杆】（不觸發斷纜報警）", "Dismantle Fiber Relay Pole (No outage alarm)"),
                    interactButtonName = GetDismantleButtonName(),
                    holdingTime = 0.8f,
                    interactObjectTemp = go,
                    interactAction = GetOrCreateFiberPoleDismantleAction(obj)
                };
                iod.interactDataList.Add(disD);
                _fiberPoleInteractLangByPtr[obj.Pointer] = s_effectiveLang;
            }
            return true;
        }

        [HideFromIl2Cpp]
        public bool TryInjectMeOrFiberInteractOptions(ToolSelectData selectData, TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (selectData == null || obj == null || obj.objectData == null) return false;
            if (IsBuiltMeDrive(obj))
            {
                var captured = obj;
                AddToolOption(selectData, L("打开【ME 磁盘驱动器】管理存储卡", "打開【ME 磁碟驅動器】管理存儲卡", "Open ME Drive Cabinet"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    OpenMeDriveWindowForObject(captured);
                });
                AddToolOption(selectData, L("安全拆除【ME 磁盘驱动器】（自动退卡与返料）", "安全拆除【ME 磁碟驅動器】（自動退卡與返料）", "Safely Dismantle ME Drive (Refund cells & mats)"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    DismantleMeDriveSafely(captured);
                });
                return true;
            }
            if (IsBuiltFiberPole(obj))
            {
                var captured = obj;
                AddToolOption(selectData, L("打开【光纤数据网络】诊断与断缆抢修", "打開【光纖數據網路】診斷與斷纜搶修", "Open Fiber Network Diagnostics"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    OpenFiberNetworkWindow();
                });
                AddToolOption(selectData, L("安全拆除【光纤中继杆】（不误报断缆）", "安全拆除【光纖中繼杆】（不誤報斷纜）", "Safely Dismantle Fiber Pole"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    DismantleFiberPoleSafely(captured);
                });
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private InteractManager.InteractDelegate GetOrCreateMeDriveOpenAction(TerrainObject obj)
        {
            IntPtr ptr = obj.Pointer;
            InteractManager.InteractDelegate act;
            if (!_meDriveOpenActionsByPtr.TryGetValue(ptr, out act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => { OpenMeDriveWindowForObject(obj); });
                _meDriveOpenActionsByPtr[ptr] = act;
            }
            return act;
        }

        [HideFromIl2Cpp]
        private InteractManager.InteractDelegate GetOrCreateMeDriveDismantleAction(TerrainObject obj)
        {
            IntPtr ptr = obj.Pointer;
            InteractManager.InteractDelegate act;
            if (!_meDriveDismantleActionsByPtr.TryGetValue(ptr, out act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => { DismantleMeDriveSafely(obj); });
                _meDriveDismantleActionsByPtr[ptr] = act;
            }
            return act;
        }

        [HideFromIl2Cpp]
        public void OpenMeDriveWindowForObject(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (obj == null || obj.objectData == null || !IsBuiltMeDrive(obj)) return;
            string uid = obj.objectData.GetProperty(1);
            if (string.IsNullOrEmpty(uid)) uid = "DRV_" + Guid.NewGuid().ToString("N").Substring(0, 10);
            EnsureMeDriveLoadedAndSynced(obj, uid);
            _lastDriveWinPowerPollTime = Time.unscaledTime;
            OpenMeDriveWindowByUid(uid);
        }

        [HideFromIl2Cpp]
        public void OpenMeDriveWindowByUid(string driveUid)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            EnsureMeVaultLoadedForCurrentWorld();
            if (string.IsNullOrEmpty(driveUid))
            {
                // Auto pick first known drive near player/terminal
                foreach (var kv in _meDrivesByUid)
                {
                    if (kv.Value != null) { driveUid = kv.Key; break; }
                }
            }
            if (string.IsNullOrEmpty(driveUid))
            {
                ShowToast(L(
                    "附近还没有建造【ME 磁盘驱动器】！安装《废土重工》后按 [B] 在电力分类即可建造。",
                    "附近還沒有建造【ME 磁碟驅動器】！安裝《廢土重工》後按 [B] 在電力分類即可建造。",
                    "No ME Drive Cabinet built yet! Craft & place one via [B] -> Electricity (requires ZedIndustry)."
                ), 3.0f);
                return;
            }

            _activeMeDriveUid = driveUid;
            _meDriveWindowOpen = true;
            _meDismantleConfirm = false;
            _meUpgradeConfirmSlot = -1;
            _meRenameFocused = false;
            MeDriveRecord drv;
            if (_meDrivesByUid.TryGetValue(driveUid, out drv) && drv != null)
            {
                SyncRenameFieldToSelectedSlot(drv);
            }
            StopPlayerMovementLikeTab();
            _modUiBlockClickUntil = Time.unscaledTime + 0.25f;

            if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
            {
                BroadcastAeNet("__AENET__:ME_SYNC_REQ");
            }
        }

        [HideFromIl2Cpp]
        public void CloseMeDriveWindow()
        {
            _meDriveWindowOpen = false;
            _meRenameFocused = false;
            _meDismantleConfirm = false;
            _meUpgradeConfirmSlot = -1;
            try { GUIUtility.keyboardControl = 0; } catch { }
            _suppressCharacterInputUntil = Time.unscaledTime + 0.22f;
            _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
        }

        [HideFromIl2Cpp]
        private void SyncRenameFieldToSelectedSlot(MeDriveRecord drv)
        {
            _meRenameInput = "";
            if (drv == null || _selectedMeDriveSlot < 0 || _selectedMeDriveSlot >= ME_DRIVE_SLOT_COUNT) return;
            string cUid = drv.SlotCellUids[_selectedMeDriveSlot];
            if (!string.IsNullOrEmpty(cUid) && _meCellsByUid.TryGetValue(cUid, out var cell) && cell != null)
                _meRenameInput = cell.Alias ?? "";
        }

        [HideFromIl2Cpp]
        public void DismantleMeDriveSafely(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || !IsBuiltMeDrive(obj)) return;
            try
            {
                string uid = obj.objectData.GetProperty(1);
                EjectAllCellsFromDriveToPlayerOrGround(uid, obj.transform.position);
                if (!string.IsNullOrEmpty(uid))
                {
                    _meDrivesByUid.Remove(uid);
                    MarkMeVaultDirty();
                    SaveMeVaultNow();
                    if (NetworkManager.instance != null && NetworkManager.isOnline)
                        BroadcastAeNet("__AENET__:ME_DRV_DEL:" + uid);
                }

                // Restore real ME Drive recipe materials when dismantling
                var gc = GameController.instance;
                if (gc != null)
                {
                    var p = gc.playerCharacter;
                    var attr = AeMeDriveAttr;
                    if (attr != null && attr.recipeData != null && attr.recipeData.recipeItems != null && p != null)
                    {
                        for (int i = 0; i < attr.recipeData.recipeItems.Count; i++)
                        {
                            var ri = attr.recipeData.recipeItems[i];
                            if (ri != null && ri.itemId >= 0 && ri.itemNumber > 0)
                                GiveOrDropItemToPlayer(p, CreateItemCountSafe(ri.itemId, ri.itemNumber), obj.transform.position);
                        }
                    }
                }

                if (_meDriveWindowOpen && _activeMeDriveUid == uid) CloseMeDriveWindow();
                _liveMeDriveObjs.Remove(obj);
                SetMeDriveLedActive(obj.Pointer, false);
                DestroyMeDrivePowerWire(obj.Pointer);
                _meDriveRigByPtr.Remove(obj.Pointer);

                // Clear shell custom property and safely remove object
                try { obj.objectData.SetProperty(0, ""); } catch { }
                try { obj.DestroyTerrainObject(Vector2.zero, 0); } catch { try { obj.gameObject.SetActive(false); } catch { } }
                ShowToast(L(
                    "已安全拆除【ME 磁盘驱动器】，卡槽内全部存储卡与材料已退还！",
                    "已安全拆除【ME 磁碟驅動器】，卡槽內全部存儲卡與材料已退還！",
                    "Safely dismantled ME Drive Cabinet and returned all storage cells & materials!"
                ), 3.2f);
                InvalidateItemCountSnapshot();
                _forceRescan = true;
                RefreshAllData();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void OnMeDriveDestroyedUnexpectedly(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (obj == null || obj.objectData == null) return;
            string uid = obj.objectData.GetProperty(1);
            if (!string.IsNullOrEmpty(uid))
                EjectAllCellsFromDriveToPlayerOrGround(uid, obj.transform.position);
            SetMeDriveLedActive(obj.Pointer, false);
            DestroyMeDrivePowerWire(obj.Pointer);
        }

        [HideFromIl2Cpp]
        private void EjectAllCellsFromDriveToPlayerOrGround(string driveUid, Vector2 dropPos)
        {
            if (string.IsNullOrEmpty(driveUid)) return;
            MeDriveRecord drv;
            if (!_meDrivesByUid.TryGetValue(driveUid, out drv) || drv == null) return;
            var p = GameController.instance?.playerCharacter;
            for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
            {
                string cUid = drv.SlotCellUids[s];
                if (string.IsNullOrEmpty(cUid)) continue;
                int tier = Mathf.Clamp(drv.SlotCellTiers[s], 1, 4);
                MeCellRecord cell;
                if (_meCellsByUid.TryGetValue(cUid, out cell) && cell != null)
                {
                    tier = cell.Tier;
                    cell.OwnerDriveUid = "";
                    cell.OwnerSlotIndex = -1;
                }
                var item = CreateStorageCellItemEntity(tier, cell, cUid);
                if (item != null) GiveOrDropItemToPlayer(p, item, dropPos);
                drv.SlotCellUids[s] = "";
                drv.SlotCellTiers[s] = 0;
            }
            MarkMeVaultDirty();
        }

        [HideFromIl2Cpp]
        private ItemData CreateStorageCellItemEntity(int tier, MeCellRecord cell, string fallbackUid)
        {
            EnsureStorageCellsInjectedImmediate();
            int id = _meCellItemIds[Mathf.Clamp(tier, 1, 4)];
            var im = ItemManager.instance;
            if (im == null || id == 0) return null;
            var attr = im.GetItemAttrById(id) ?? _meCellAttrs[Mathf.Clamp(tier, 1, 4)];
            if (attr == null) return null;
            var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData { itemId = id, itemNumberFloat = 1f };
            item.itemId = id;
            item.itemNumberFloat = 1f;
            if (cell != null)
                StampCellItemSummary(item, cell);
            else if (!string.IsNullOrEmpty(fallbackUid))
                SafeSetItemProp(item, PROP_CELL_UID, fallbackUid);
            return item;
        }

        [HideFromIl2Cpp]
        private static ItemData CreateItemCountSafe(int itemId, float count)
        {
            var im = ItemManager.instance;
            if (im == null || itemId < 0) return null;
            var attr = im.GetItemAttrById(itemId);
            if (attr == null) return null;
            var it = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData { itemId = itemId, itemNumberFloat = count };
            it.itemId = itemId;
            it.itemNumberFloat = count;
            return it;
        }

        [HideFromIl2Cpp]
        private static void GiveOrDropItemToPlayer(HumanCharacterController p, ItemData it, Vector2 fallbackPos)
        {
            if (it == null) return;
            var gc = GameController.instance;
            if (gc != null && p != null)
            {
                try
                {
                    if (gc.TryAddItemToCharacter(p, it, true, true))
                        return;
                }
                catch { }
            }
            try
            {
                if (gc != null) gc.DropItem(it, fallbackPos);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void ResetStorageCell2x2MigrationCache()
        {
            _migrated2x2CellInvPtrs.Clear();
        }

        [HideFromIl2Cpp]
        public int MigrateLegacy1x1StorageCellsForCharacter(HumanCharacterController p)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER || p == null || p.characterData == null) return 0;
            EnsureStorageCellsInjectedImmediate();

            int totalMoved = 0;
            int totalDropped = 0;
            try
            {
                var rootInvs = new List<InventoryData>(16);
                var rootVisited = new HashSet<IntPtr>();
                CollectPlayerRootInventories(p.characterData, rootInvs, rootVisited);

                var recursionVisited = new HashSet<IntPtr>();
                for (int i = 0; i < rootInvs.Count; i++)
                {
                    int moved, dropped;
                    EnsureStorageCell2x2GridSafetyInInventory(
                        rootInvs[i],
                        p,
                        p.transform.position,
                        true,
                        recursionVisited,
                        0,
                        out moved,
                        out dropped);
                    totalMoved += moved;
                    totalDropped += dropped;
                }

                if (totalDropped > 0)
                {
                    ShowToast(L(
                        "【ME 存储卡】已升级为 2×2 格，原格位过窄已安全放到脚下避免重叠！",
                        "【ME 存儲卡】已升級為 2×2 格，原格位過窄已安全放到腳下避免重疊！",
                        "[ME Storage Cell] Upgraded to 2x2 slots; tight bag items were safely dropped at your feet!"), 4.0f);
                }
                else if (totalMoved > 0)
                {
                    ShowToast(L(
                        "【ME 存储卡】已升级为 2×2 格，已自动顺延挪至可用空位。",
                        "【ME 存儲卡】已升級為 2×2 格，已自動順延挪至可用空位。",
                        "[ME Storage Cell] Upgraded to 2x2 slots and automatically relocated to an open slot."), 3.2f);
                }
            }
            catch { }
            return totalMoved + totalDropped;
        }

        [HideFromIl2Cpp]
        public int EnsureStorageCell2x2GridSafetyInExternalContainer(InventoryData inv, Vector2 containerPos)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER || inv == null || _migrated2x2CellInvPtrs.Contains(inv.Pointer)) return 0;
            EnsureStorageCellsInjectedImmediate();

            int moved = 0;
            int dropped = 0;
            try
            {
                var p = GameController.instance?.playerCharacter;
                var recursionVisited = new HashSet<IntPtr>();
                EnsureStorageCell2x2GridSafetyInInventory(
                    inv,
                    p,
                    containerPos,
                    false,
                    recursionVisited,
                    0,
                    out moved,
                    out dropped);

                if (dropped > 0)
                {
                    ShowToast(L(
                        "【ME 存储卡】已升级为 2×2 格，箱内旧卡空间不足已安全落到地上，请注意拾取！",
                        "【ME 存儲卡】已升級為 2×2 格，箱內舊卡空間不足已安全落到地上，請注意拾取！",
                        "[ME Storage Cell] Upgraded to 2x2 slots; box was tight so a cell was safely dropped outside!"), 4.2f);
                }
            }
            catch { }
            return moved + dropped;
        }

        [HideFromIl2Cpp]
        private int EnsureStorageCell2x2GridSafetyInInventory(
            InventoryData inv,
            HumanCharacterController dropFallbackPlayer,
            Vector2 fallbackDropPos,
            bool allowMoveToPlayerBags,
            HashSet<IntPtr> recursionVisited,
            int depth,
            out int movedCount,
            out int droppedCount)
        {
            movedCount = 0;
            droppedCount = 0;
            if (!ENABLE_ME_STORAGE_AND_FIBER || inv == null || inv.itemList == null || depth > 3) return 0;
            if (!recursionVisited.Add(inv.Pointer)) return 0;

            bool firstCheckForInv = _migrated2x2CellInvPtrs.Add(inv.Pointer);
            List<ItemData> cells = null;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it == null || it.itemId < 0) continue;
                if (it.inventoryData != null && depth < 2)
                {
                    int subMoved, subDropped;
                    EnsureStorageCell2x2GridSafetyInInventory(
                        it.inventoryData,
                        dropFallbackPlayer,
                        fallbackDropPos,
                        allowMoveToPlayerBags,
                        recursionVisited,
                        depth + 1,
                        out subMoved,
                        out subDropped);
                    movedCount += subMoved;
                    droppedCount += subDropped;
                }
                if (firstCheckForInv && GetStorageCellTierByItemId(it.itemId) > 0 && it.itemNumberFloat > 0.001f)
                {
                    if (cells == null) cells = new List<ItemData>(4);
                    cells.Add(it);
                }
            }

            if (!firstCheckForInv || cells == null || cells.Count == 0) return movedCount + droppedCount;

            var im = ItemManager.instance;
            var gc = GameController.instance;
            var pDrop = dropFallbackPlayer ?? gc?.playerCharacter;

            for (int c = 0; c < cells.Count; c++)
            {
                var cell = cells[c];
                if (cell == null) continue;

                Vector2Int rc = cell.inventoryCoordinate;
                const int rw = 2;
                const int rh = 2;
                bool conflict = rc.x < 0 || rc.y < 0 || inv.inventorySizeX < 2 || inv.inventorySizeY < 2 ||
                                (rc.x + rw > inv.inventorySizeX) || (rc.y + rh > inv.inventorySizeY);

                if (!conflict)
                {
                    for (int j = 0; j < inv.itemList.Count; j++)
                    {
                        var other = inv.itemList[j];
                        if (other == null || other.itemId < 0 || other.Pointer == cell.Pointer) continue;
                        Vector2Int oc = other.inventoryCoordinate;
                        int ow = 1, oh = 1;
                        try
                        {
                            var oa = im != null ? im.FindItemAttrById(other.itemId) : null;
                            if (oa != null)
                            {
                                ow = Mathf.Max(1, other.rotateFlag ? oa.itemSize.y : oa.itemSize.x);
                                oh = Mathf.Max(1, other.rotateFlag ? oa.itemSize.x : oa.itemSize.y);
                            }
                            else if (GetStorageCellTierByItemId(other.itemId) > 0)
                            {
                                ow = 2;
                                oh = 2;
                            }
                        }
                        catch { }

                        if (rc.x < oc.x + ow && rc.x + rw > oc.x && rc.y < oc.y + oh && rc.y + rh > oc.y)
                        {
                            conflict = true;
                            break;
                        }
                    }
                }

                if (!conflict) continue;

                try
                {
                    inv.RemoveItem(cell, false);
                    inv.SetOccupyDataDirty();
                    inv.EnsureOccupyData();

                    cell.rotateFlag = false;
                    bool placed = false;
                    try { placed = inv.TryAddItemWithoutChangeItem(cell); } catch { placed = false; }
                    if (!placed)
                    {
                        try { placed = inv.TryAddItem(cell, false, false); } catch { placed = false; }
                    }

                    if (!placed && gc != null)
                    {
                        bool movedToOtherBag = false;
                        if (allowMoveToPlayerBags && pDrop != null && pDrop.characterData != null)
                        {
                            try
                            {
                                movedToOtherBag = gc.TryAddItemToCharacter(pDrop, cell, true, true);
                            }
                            catch { movedToOtherBag = false; }
                        }

                        if (movedToOtherBag)
                        {
                            movedCount++;
                        }
                        else
                        {
                            try { gc.DropItem(cell, fallbackDropPos); } catch { }
                            droppedCount++;
                        }
                    }
                    else if (placed)
                    {
                        movedCount++;
                        try { inv.SetOccupyDataDirty(); inv.EnsureOccupyData(); inv.onChangeAction?.Invoke(inv); } catch { }
                    }
                }
                catch { }
            }
            return movedCount + droppedCount;
        }

        // ==========================================
        // 7. 卡槽插拔 / 原地升阶 / 一键收箱 / 三重防丢操作
        // ==========================================
        [HideFromIl2Cpp]
        private List<ItemData> CollectCarriedStorageCells(HumanCharacterController p)
        {
            _reusableBagCellScratch.Clear();
            if (p == null || p.characterData == null) return _reusableBagCellScratch;
            var cd = p.characterData;
            var visited = new HashSet<IntPtr>();
            var queue = new List<InventoryData>();
            CollectPlayerRootInventories(cd, queue, visited);

            int head = 0;
            while (head < queue.Count)
            {
                var iv = queue[head++];
                if (iv == null || iv.itemList == null) continue;
                for (int i = 0; i < iv.itemList.Count; i++)
                {
                    var it = iv.itemList[i];
                    if (it == null) continue;
                    if (it.inventoryData != null && head < 64 && visited.Add(it.inventoryData.Pointer))
                        queue.Add(it.inventoryData);
                    if (GetStorageCellTierByItemId(it.itemId) > 0)
                        _reusableBagCellScratch.Add(it);
                }
            }
            return _reusableBagCellScratch;
        }

        [HideFromIl2Cpp]
        private static InventoryData FindOwnerInventoryDeep(
            CharacterData cd,
            ItemData targetItem,
            out ItemData parentContainerItem,
            out InventoryData parentContainerOwnerInv)
        {
            parentContainerItem = null;
            parentContainerOwnerInv = null;
            if (cd == null || targetItem == null) return null;

            try
            {
                var fastInv = EquipmentUI_New.FindOwnerInventoryData(cd, targetItem);
                if (fastInv != null) return fastInv;
            }
            catch { }

            IntPtr targetPtr = targetItem.Pointer;
            var visited = new HashSet<IntPtr>();
            var queue = new List<(InventoryData Inv, ItemData ContainerItem, InventoryData ContainerOwnerInv)>();
            void Enq(InventoryData iv, ItemData cItem, InventoryData cOwner)
            {
                if (iv != null && visited.Add(iv.Pointer))
                    queue.Add((iv, cItem, cOwner));
            }
            void EnqSlot(ItemData equipItem)
            {
                if (equipItem != null && equipItem.inventoryData != null)
                    Enq(equipItem.inventoryData, equipItem, null);
            }

            Enq(cd.inventoryData, null, null);
            var eq = cd.characterEquipmentData;
            if (eq != null)
            {
                EnqSlot(eq.backpackItemData);
                EnqSlot(eq.exoskeletonItemData);
                EnqSlot(eq.thrusterItemData);
                EnqSlot(eq.shieldItemData);
                EnqSlot(eq.hatItemData);
                EnqSlot(eq.faceMaskItemData);
                EnqSlot(eq.torseItemData);
                EnqSlot(eq.legItemData);
                EnqSlot(eq.feetItemData);
                EnqSlot(eq.cloakItemData);
                EnqSlot(eq.headDecorationItemData);
                EnqSlot(eq.specialEquipmentItemData);
                EnqSlot(eq.lightingToolItemData);
                if (eq.torseItemList != null)
                {
                    for (int i = 0; i < eq.torseItemList.Count; i++) EnqSlot(eq.torseItemList[i]);
                }
                if (eq.legItemList != null)
                {
                    for (int i = 0; i < eq.legItemList.Count; i++) EnqSlot(eq.legItemList[i]);
                }
            }

            int head = 0;
            while (head < queue.Count)
            {
                var cur = queue[head++];
                var list = cur.Inv?.itemList;
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    var it = list[i];
                    if (it == null) continue;
                    if (it.Pointer == targetPtr)
                    {
                        parentContainerItem = cur.ContainerItem;
                        parentContainerOwnerInv = cur.ContainerOwnerInv;
                        return cur.Inv;
                    }
                    if (it.inventoryData != null && head < 64)
                        Enq(it.inventoryData, it, cur.Inv);
                }
            }
            return null;
        }

        [HideFromIl2Cpp]
        private bool InsertCellItemIntoDriveSlot(string driveUid, int slotIdx, ItemData bagCellItem)
        {
            if (string.IsNullOrEmpty(driveUid) || slotIdx < 0 || slotIdx >= ME_DRIVE_SLOT_COUNT || bagCellItem == null) return false;
            MeDriveRecord drv;
            if (!_meDrivesByUid.TryGetValue(driveUid, out drv) || drv == null) return false;
            if (!string.IsNullOrEmpty(drv.SlotCellUids[slotIdx]))
            {
                ShowToast(L("该卡槽已插有存储卡，请换一个空槽位！", "該卡槽已插有存儲卡，請換一個空槽位！", "Slot is already occupied!"), 2.4f);
                return false;
            }

            var rec = GetOrCreateRecordFromCellItem(bagCellItem);
            if (rec == null) return false;

            var p = GameController.instance?.playerCharacter;
            if (p == null || p.characterData == null) return false;
            ItemData parentItem;
            InventoryData parentOwnerInv;
            var ownerInv = FindOwnerInventoryDeep(p.characterData, bagCellItem, out parentItem, out parentOwnerInv);
            if (ownerInv == null)
            {
                ShowToast(L("未在背包或随身口袋内找到该存储卡，请先将卡移到主背包再试！", "未在背包或口袋找到該存儲卡！", "Could not locate storage cell in inventory!"), 2.6f);
                return false;
            }

            if (!ownerInv.RemoveItem(bagCellItem, true))
            {
                ShowToast(L("从背包取出存储卡失败，请关闭占用面板后重试！", "從背包取出存儲卡失敗！", "Failed to remove storage cell from inventory!"), 2.6f);
                return false;
            }
            ownerInv.SetOccupyDataDirty();
            ownerInv.RefreshTotalItemWeight();
            if (parentOwnerInv != null && parentItem != null)
            {
                try
                {
                    parentOwnerInv.NotifyDataChanged(true, parentItem, false);
                    parentOwnerInv.RefreshTotalItemWeight();
                }
                catch { }
            }
            try { GameController.instance?.RefreshInventoryPanels(); } catch { }

            drv.SlotCellUids[slotIdx] = rec.CellUid;
            drv.SlotCellTiers[slotIdx] = rec.Tier;
            rec.OwnerDriveUid = driveUid;
            rec.OwnerSlotIndex = slotIdx;
            MarkMeVaultDirty();
            SaveMeVaultNow();
            _lastLedRefreshTime = -10f;
            _forceRescan = true;
            RefreshAllData();
            BroadcastMeDriveSyncIfOnline();
            PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
            string showName = !string.IsNullOrEmpty(rec.Alias) ? rec.Alias : GetLocalizedCellName(rec.Tier);
            ShowToast(L(
                $"已将【{showName}】插入槽位 {slotIdx + 1:00}！",
                $"已將【{showName}】插入槽位 {slotIdx + 1:00}！",
                $"Inserted [{showName}] into Bay {slotIdx + 1:00}!"
            ), 2.2f);
            return true;
        }

        [HideFromIl2Cpp]
        private bool EjectCellFromDriveSlot(string driveUid, int slotIdx)
        {
            if (string.IsNullOrEmpty(driveUid) || slotIdx < 0 || slotIdx >= ME_DRIVE_SLOT_COUNT) return false;
            MeDriveRecord drv;
            if (!_meDrivesByUid.TryGetValue(driveUid, out drv) || drv == null) return false;
            string cUid = drv.SlotCellUids[slotIdx];
            if (string.IsNullOrEmpty(cUid)) return false;

            int tier = Mathf.Clamp(drv.SlotCellTiers[slotIdx], 1, 4);
            MeCellRecord cell;
            if (_meCellsByUid.TryGetValue(cUid, out cell) && cell != null)
            {
                tier = cell.Tier;
                RecalculateMeCellUsedSlots(cell);
                cell.OwnerDriveUid = "";
                cell.OwnerSlotIndex = -1;
                if (cell.ManagedInv != null && _windowInv != null)
                    _meCellsByInvPtr[cell.ManagedInv.Pointer] = cell;
            }

            var p = GameController.instance?.playerCharacter;
            var cellItem = CreateStorageCellItemEntity(tier, cell, cUid);
            if (cellItem == null) return false;
            GiveOrDropItemToPlayer(p, cellItem, drv.Pos);

            drv.SlotCellUids[slotIdx] = "";
            drv.SlotCellTiers[slotIdx] = 0;
            MarkMeVaultDirty();
            SaveMeVaultNow();
            _lastLedRefreshTime = -10f;
            _forceRescan = true;
            RefreshAllData();
            BroadcastMeDriveSyncIfOnline();
            PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
            return true;
        }

        [HideFromIl2Cpp]
        private void TryInPlaceUpgradeCellInDrive(string driveUid, int slotIdx)
        {
            if (!IsZedIndustryLoaded())
            {
                ShowToast(L("需要《废土重工》解锁存储卡升阶融合！", "需要《廢土重工》解鎖存儲卡升階融合！", "Install ZedIndustry to unlock cell upgrading!"), 2.5f);
                return;
            }
            if (string.IsNullOrEmpty(driveUid) || slotIdx < 0 || slotIdx >= ME_DRIVE_SLOT_COUNT) return;
            MeDriveRecord drv;
            if (!_meDrivesByUid.TryGetValue(driveUid, out drv) || drv == null) return;
            string mainUid = drv.SlotCellUids[slotIdx];
            if (string.IsNullOrEmpty(mainUid)) return;
            MeCellRecord mainCell;
            if (!_meCellsByUid.TryGetValue(mainUid, out mainCell) || mainCell == null) return;
            if (mainCell.Tier >= 4)
            {
                ShowToast(L("该卡已是最高 T4 量子神经旗舰卡！", "該卡已是最高 T4 量子神經旗艦卡！", "Already at max Tier 4 Quantum Neural Cell!"), 2.2f);
                return;
            }

            int targetTier = mainCell.Tier + 1;
            var im = ItemManager.instance;
            var p = GameController.instance?.playerCharacter;
            if (im == null || p == null || _meCellAttrs[targetTier] == null || _meCellAttrs[targetTier].recipeDataAry == null || _meCellAttrs[targetTier].recipeDataAry.Length == 0)
                return;

            var recipe = _meCellAttrs[targetTier].recipeDataAry[0];
            if (recipe == null || recipe.recipeItems == null) return;

            // 查找另外两张相同旧阶的祭品卡（优先找空卡：先从背包找，再从机柜空同阶槽位找）
            int oldTierId = _meCellItemIds[mainCell.Tier];
            var sacrificeBagItems = new List<ItemData>();
            var carriedCells = CollectCarriedStorageCells(p);
            for (int i = 0; i < carriedCells.Count && sacrificeBagItems.Count < 2; i++)
            {
                var it = carriedCells[i];
                if (it != null && it.itemId == oldTierId)
                    sacrificeBagItems.Add(it);
            }

            var sacrificeDriveSlots = new List<KeyValuePair<string, int>>();
            if (sacrificeBagItems.Count < 2)
            {
                foreach (var kv in _meDrivesByUid)
                {
                    var d = kv.Value;
                    if (d == null) continue;
                    for (int s = 0; s < ME_DRIVE_SLOT_COUNT && sacrificeBagItems.Count + sacrificeDriveSlots.Count < 2; s++)
                    {
                        if (d.DriveUid == driveUid && s == slotIdx) continue;
                        string sUid = d.SlotCellUids[s];
                        if (string.IsNullOrEmpty(sUid)) continue;
                        MeCellRecord sc;
                        if (_meCellsByUid.TryGetValue(sUid, out sc) && sc != null && sc.Tier == mainCell.Tier)
                            sacrificeDriveSlots.Add(new KeyValuePair<string, int>(d.DriveUid, s));
                    }
                }
            }

            if (sacrificeBagItems.Count + sacrificeDriveSlots.Count < 2)
            {
                ShowToast(L(
                    $"升阶需要一共 3 张 T{mainCell.Tier} 存储卡（当前额外还差 {2 - (sacrificeBagItems.Count + sacrificeDriveSlots.Count)} 张同阶卡在背包或机柜中）！",
                    $"升階需要一共 3 張 T{mainCell.Tier} 存儲卡（目前還差 {2 - (sacrificeBagItems.Count + sacrificeDriveSlots.Count)} 張）！",
                    $"Upgrade requires 3x T{mainCell.Tier} cells total (missing {2 - (sacrificeBagItems.Count + sacrificeDriveSlots.Count)} extra cells)."
                ), 3.0f);
                return;
            }

            // 检查非卡材料（背包+当前终端）
            var reqMats = new List<KeyValuePair<int, int>>();
            for (int i = 0; i < recipe.recipeItems.Count; i++)
            {
                var ri = recipe.recipeItems[i];
                if (ri == null || ri.itemId < 0 || ri.itemId == oldTierId) continue;
                int need = Mathf.CeilToInt(ri.itemNumber);
                if (need <= 0) continue;
                int have = Mathf.FloorToInt(p.GetTotalItemNumberByID(ri.itemId));
                if (have < need)
                {
                    var a = im.GetItemAttrById(ri.itemId);
                    string mName = a != null ? (a.ItemName ?? a.itemName) : ("#" + ri.itemId);
                    ShowToast(L(
                        $"升阶材料不足：缺少【{mName}】x{need - have}",
                        $"升階材料不足：缺少【{mName}】x{need - have}",
                        $"Missing upgrade material: {mName} x{need - have}"
                    ), 2.8f);
                    return;
                }
                reqMats.Add(new KeyValuePair<int, int>(ri.itemId, need));
            }

            // 全部校验通过！正式扣除材料与祭品卡，并将祭品卡万一装有的少量物品无损并入主卡！
            for (int i = 0; i < reqMats.Count; i++)
                p.RemoveItemsFromCharacter(reqMats[i].Key, reqMats[i].Value);

            EnsureCellManagedInventory(mainCell);
            mainCell.Tier = targetTier;
            mainCell.MaxSlots = ME_CELL_CAPACITIES[targetTier];
            drv.SlotCellTiers[slotIdx] = targetTier;

            // 先把背包祭品卡物资吸并进来再删除背包卡
            for (int i = 0; i < sacrificeBagItems.Count; i++)
            {
                var bi = sacrificeBagItems[i];
                string bUid = SafeGetItemProp(bi, PROP_CELL_UID);
                MeCellRecord bRec = null;
                if (!string.IsNullOrEmpty(bUid)) _meCellsByUid.TryGetValue(bUid, out bRec);
                if (bRec != null) AbsorbCellContentsInto(bRec, mainCell);
                ItemData parentItem;
                InventoryData parentOwnerInv;
                var oInv = FindOwnerInventoryDeep(p.characterData, bi, out parentItem, out parentOwnerInv);
                if (oInv != null)
                {
                    oInv.RemoveItem(bi, true);
                    oInv.SetOccupyDataDirty();
                    oInv.RefreshTotalItemWeight();
                    if (parentOwnerInv != null && parentItem != null)
                    {
                        try { parentOwnerInv.NotifyDataChanged(true, parentItem, false); parentOwnerInv.RefreshTotalItemWeight(); } catch { }
                    }
                }
                if (!string.IsNullOrEmpty(bUid)) _meCellsByUid.Remove(bUid);
            }
            // 再合并机柜里额外消耗的祭品卡
            for (int i = 0; i < sacrificeDriveSlots.Count; i++)
            {
                var kv = sacrificeDriveSlots[i];
                if (_meDrivesByUid.TryGetValue(kv.Key, out var sd) && sd != null)
                {
                    string sUid = sd.SlotCellUids[kv.Value];
                    if (!string.IsNullOrEmpty(sUid) && _meCellsByUid.TryGetValue(sUid, out var sRec) && sRec != null)
                        AbsorbCellContentsInto(sRec, mainCell);
                    sd.SlotCellUids[kv.Value] = "";
                    sd.SlotCellTiers[kv.Value] = 0;
                    if (!string.IsNullOrEmpty(sUid)) _meCellsByUid.Remove(sUid);
                }
            }

            RecalculateMeCellUsedSlots(mainCell);
            mainCell.NeedsReserialize = true;
            MarkMeVaultDirty();
            SaveMeVaultNow();
            _lastLedRefreshTime = -10f;
            _forceRescan = true;
            RefreshAllData();
            BroadcastMeDriveSyncIfOnline();
            PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
            ShowToast(L(
                $"升阶融合成功！已原地升级为【{GetLocalizedCellName(targetTier)}】（{mainCell.UsedSlots}/{mainCell.MaxSlots} 格），原卡物资 100% 无损保留！",
                $"升階融合成功！已原地升級為【{GetLocalizedCellName(targetTier)}】（{mainCell.UsedSlots}/{mainCell.MaxSlots} 格），原卡物資 100% 無損保留！",
                $"Upgraded in-place to [{GetLocalizedCellName(targetTier)}] ({mainCell.UsedSlots}/{mainCell.MaxSlots} slots), 100% items preserved!"
            ), 3.4f);
        }

        [HideFromIl2Cpp]
        private void AbsorbCellContentsInto(MeCellRecord fromCell, MeCellRecord dstCell)
        {
            if (fromCell == null || dstCell == null || fromCell.CellUid == dstCell.CellUid) return;
            EnsureCellManagedInventory(fromCell);
            EnsureCellManagedInventory(dstCell);
            var list = fromCell.ManagedInv?.itemList;
            if (list == null) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var it = list[i];
                if (it == null || it.itemNumberFloat <= 0.0001f) continue;
                bool partial;
                if (TryAddItemToManagedMeCell(dstCell.ManagedInv, it, out partial, true) && it.itemNumberFloat <= 0.0001f)
                    list.RemoveAt(i);
                else if (it.itemNumberFloat > 0.0001f)
                {
                    var p = GameController.instance?.playerCharacter;
                    GiveOrDropItemToPlayer(p, it, p != null ? (Vector2)p.transform.position : Vector2.zero);
                    list.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        private int IngestNearbyVanillaBoxesIntoDrives(string priorityDriveUid)
        {
            RefreshAllData();
            var onlineCells = new List<MeCellRecord>();
            foreach (var c in _connectedContainers)
            {
                if (c != null && c.IsMeStorageCell && !string.IsNullOrEmpty(c.MeCellUid) && _meCellsByUid.TryGetValue(c.MeCellUid, out var rec) && rec != null)
                    onlineCells.Add(rec);
            }
            if (onlineCells.Count == 0)
            {
                ShowToast(L("没有通电且已插卡的驱动器槽位可接收物资！", "沒有通電且已插卡的驅動器槽位可接收物資！", "No powered & loaded ME cells available to ingest items!"), 2.6f);
                return 0;
            }

            // Priority sort: active drive first, then high->low priority cells
            onlineCells.Sort((a, b) =>
            {
                bool aAct = (a.OwnerDriveUid == priorityDriveUid);
                bool bAct = (b.OwnerDriveUid == priorityDriveUid);
                if (aAct != bAct) return aAct ? -1 : 1;
                return a.Priority.CompareTo(b.Priority);
            });

            int movedStacks = 0;
            int skippedFridges = 0;
            int skippedPerishables = 0;
            var modifiedHostBoxes = new List<TerrainObject>();

            for (int cIdx = 0; cIdx < _connectedContainers.Count; cIdx++)
            {
                var c = _connectedContainers[cIdx];
                if (c == null || c.IsMeStorageCell || c.Inventory == null || c.Inventory.itemList == null || c.Inventory.isLocked) continue;
                if (_meIngestSkipFridges && (IsFridgeContainer(c.TerrainObj) || IsPortableFridgeInventory(c.Inventory)))
                {
                    skippedFridges++;
                    continue;
                }
                var inv = c.Inventory;
                bool boxModified = false;

                for (int i = inv.itemList.Count - 1; i >= 0; i--)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemNumberFloat <= 0.0001f) continue;
                    if (GetStorageCellTierByItemId(it.itemId) > 0) continue; // 不把存储卡自己吸走
                    if (IsItemInstanceLocked(it)) continue; // 尊重物品锁！
                    if (it.inventoryData != null && it.inventoryData.isLocked) continue; // 尊重嵌套子包小锁！

                    ItemAttr itAttr = null;
                    if (_meIngestSkipFridges || _meIngestSkipPerishables)
                    {
                        try { itAttr = ItemManager.instance != null ? ItemManager.instance.GetItemAttrById(it.itemId) : null; } catch { }
                    }
                    if (_meIngestSkipFridges && IsPortableFridgeItem(it, itAttr))
                    {
                        skippedFridges++;
                        continue;
                    }
                    if (_meIngestSkipPerishables && itAttr != null && IsPerishableFoodItem(it.itemId, itAttr))
                    {
                        skippedPerishables++;
                        continue;
                    }

                    bool inserted = false;
                    for (int k = 0; k < onlineCells.Count; k++)
                    {
                        var cell = onlineCells[k];
                        EnsureCellManagedInventory(cell);
                        bool partial;
                        float before = it.itemNumberFloat;
                        if (TryAddItemToManagedMeCell(cell.ManagedInv, it, out partial, true))
                        {
                            boxModified = true;
                            movedStacks++;
                            if (it.itemNumberFloat <= 0.0001f)
                            {
                                inv.RemoveItem(it, true);
                                inserted = true;
                                break;
                            }
                            if (Mathf.Abs(before - it.itemNumberFloat) > 0.0001f)
                                inv.NotifyDataChanged(true, it, false);
                        }
                    }
                    if (!inserted && it.itemNumberFloat > 0.0001f) continue;
                }

                if (boxModified)
                {
                    inv.SetOccupyDataDirty();
                    inv.RefreshTotalItemWeight();
                    if (c.TerrainObj != null) modifiedHostBoxes.Add(c.TerrainObj);
                }
            }

            if (NetworkManager.isOnline && NetworkManager.isHost)
            {
                for (int i = 0; i < modifiedHostBoxes.Count; i++)
                {
                    if (NetSharedInventory.instance != null)
                    {
                        string cKey = NetContainerSync.GetContainerKey(modifiedHostBoxes[i]);
                        if (!string.IsNullOrEmpty(cKey)) NetSharedInventory.HostNotifyChanged(cKey);
                    }
                    EnqueueHostBoxSnapshotBroadcast(modifiedHostBoxes[i]);
                }
            }

            string skipSummary = "";
            if (skippedFridges > 0 && skippedPerishables > 0)
            {
                skipSummary = L(
                    $"（已跳过 {skippedFridges} 个冰箱/保温箱、{skippedPerishables} 批易腐食物）",
                    $"（已跳過 {skippedFridges} 個冰箱/保溫箱、{skippedPerishables} 批易腐食物）",
                    $" (skipped {skippedFridges} fridges, {skippedPerishables} perishables)"
                );
            }
            else if (skippedFridges > 0)
            {
                skipSummary = L(
                    $"（已跳过 {skippedFridges} 个冰箱/保温箱）",
                    $"（已跳過 {skippedFridges} 個冰箱/保溫箱）",
                    $" (skipped {skippedFridges} fridges)"
                );
            }
            else if (skippedPerishables > 0)
            {
                skipSummary = L(
                    $"（已跳过 {skippedPerishables} 批易腐食物）",
                    $"（已跳過 {skippedPerishables} 批易腐食物）",
                    $" (skipped {skippedPerishables} perishables)"
                );
            }

            if (movedStacks > 0)
            {
                SaveMeVaultNow();
                _lastLedRefreshTime = -10f;
                InvalidateItemCountSnapshot();
                _windowDirty = true;
                ShowToast(L(
                    $"一键入盘完成！已将周围未锁箱子内的 {movedStacks} 批物资吸入 ME 存储卡！{skipSummary}",
                    $"一鍵入盤完成！已將周圍未鎖箱子內的 {movedStacks} 批物資吸入 ME 存儲卡！{skipSummary}",
                    $"Ingested {movedStacks} item batches into ME Storage Cells!{skipSummary}"
                ), 3.6f);
            }
            else
            {
                ShowToast(L(
                    $"周围箱子里没有符合筛选条件的新物资（或存储卡已满）。{skipSummary}",
                    $"周圍箱子裡沒有符合篩選條件的新物資（或存儲卡已滿）。{skipSummary}",
                    $"No eligible unlocked items match filter (or cells full).{skipSummary}"
                ), 2.8f);
            }
            return movedStacks;
        }

        // 第二重防丢：卸载前一键将所有存储卡物资 100% 退回附近箱子（满箱自动在脚边安全掉落）
        [HideFromIl2Cpp]
        private int EjectAllVaultItemsBackToVanillaBoxes(bool onlyActiveDrive)
        {
            EnsureMeVaultLoadedForCurrentWorld();
            RefreshAllData();
            var p = GameController.instance?.playerCharacter;
            Vector2 dropPos = p != null ? (Vector2)p.transform.position : Vector2.zero;

            var vanillaBoxes = new List<ContainerNode>();
            for (int i = 0; i < _connectedContainers.Count; i++)
            {
                var c = _connectedContainers[i];
                if (c != null && !c.IsMeStorageCell && c.Inventory != null && !c.Inventory.isLocked)
                    vanillaBoxes.Add(c);
            }

            int restored = 0;
            int droppedAtFeet = 0;

            foreach (var kv in _meCellsByUid)
            {
                var cell = kv.Value;
                if (cell == null) continue;
                if (onlyActiveDrive && !string.IsNullOrEmpty(_activeMeDriveUid) && cell.OwnerDriveUid != _activeMeDriveUid)
                    continue;
                EnsureCellManagedInventory(cell);
                var list = cell.ManagedInv?.itemList;
                if (list == null || list.Count == 0) continue;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var it = list[i];
                    if (it == null || it.itemNumberFloat <= 0.0001f) { list.RemoveAt(i); continue; }
                    bool placed = false;
                    for (int b = 0; b < vanillaBoxes.Count; b++)
                    {
                        var boxInv = vanillaBoxes[b].Inventory;
                        try
                        {
                            if (boxInv.TryAddItem(it, true, true))
                            {
                                boxInv.SetOccupyDataDirty();
                                boxInv.RefreshTotalItemWeight();
                                placed = true;
                                restored++;
                                break;
                            }
                        }
                        catch { }
                    }
                    if (!placed)
                    {
                        try
                        {
                            GameController.instance?.DropItem(it, dropPos);
                            droppedAtFeet++;
                            restored++;
                        }
                        catch { }
                    }
                    list.RemoveAt(i);
                }
                RecalculateMeCellUsedSlots(cell);
                cell.NeedsReserialize = true;
            }

            if (restored > 0)
            {
                MarkMeVaultDirty();
                SaveMeVaultNow();
                _lastLedRefreshTime = -10f;
                InvalidateItemCountSnapshot();
                _windowDirty = true;
                ShowToast(L(
                    $"安全退盘完成！已将 {restored} 组存储卡物资全部退回实体箱子（超出箱容 {droppedAtFeet} 组已放在脚边），现在保存即可安心卸载模组！",
                    $"安全退盤完成！已將 {restored} 組存儲卡物資全部退回實體箱子（超出箱容 {droppedAtFeet} 組已放腳邊），現在存檔即可安心卸載模組！",
                    $"Safe eject complete! Returned {restored} item stacks to chests ({droppedAtFeet} dropped at feet). Save now before removing mod!"
                ), 4.5f);
            }
            else
            {
                ShowToast(L("所有存储卡里当前均无遗留物资，随时可安全保存卸载！", "所有存儲卡裡目前均無遺留物資，隨時可安全存檔卸載！", "All ME Cells are already empty. Safe to save & uninstall!"), 2.8f);
            }
            return restored;
        }

        // 第三重防丢：从黑匣子快照对比并一键找回所有失联非空存储卡（防直删 Mod 后重装救回）
        [HideFromIl2Cpp]
        private int RecoverLostNonEmptyCellsFromBlackbox()
        {
            EnsureMeVaultLoadedForCurrentWorld();
            var p = GameController.instance?.playerCharacter;
            if (p == null) return 0;

            var aliveUids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var kv in _meDrivesByUid)
            {
                if (kv.Value == null) continue;
                for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
                    if (!string.IsNullOrEmpty(kv.Value.SlotCellUids[s])) aliveUids.Add(kv.Value.SlotCellUids[s]);
            }
            var bagCells = CollectCarriedStorageCells(p);
            for (int i = 0; i < bagCells.Count; i++)
            {
                string uid = SafeGetItemProp(bagCells[i], PROP_CELL_UID);
                if (!string.IsNullOrEmpty(uid)) aliveUids.Add(uid);
            }

            int recovered = 0;
            foreach (var kv in _meCellsByUid)
            {
                var cell = kv.Value;
                if (cell == null || aliveUids.Contains(cell.CellUid)) continue;
                EnsureCellManagedInventory(cell);
                int cnt = cell.ManagedInv != null && cell.ManagedInv.itemList != null ? cell.ManagedInv.itemList.Count : 0;
                if (cnt <= 0) continue;

                var item = CreateStorageCellItemEntity(cell.Tier, cell, cell.CellUid);
                if (item != null)
                {
                    GiveOrDropItemToPlayer(p, item, p.transform.position);
                    recovered++;
                }
            }

            if (recovered > 0)
            {
                ShowToast(L(
                    $"黑匣子找回成功！已为你复活 {recovered} 张失联的非空存储卡（放进驱动器即可立取全部原有物资）！",
                    $"黑匣子找回成功！已為你復活 {recovered} 張失聯的非空存儲卡！",
                    $"Blackbox recovery complete! Restored {recovered} missing non-empty storage cells to your inventory!"
                ), 4.0f);
            }
            else
            {
                ShowToast(L("黑匣子扫描完毕：所有非空存储卡均在架或在背包里，没有失联磁盘！", "黑匣子掃描完畢：所有非空存儲卡均在架或在背包裡！", "Blackbox check clean: no orphaned non-empty cells found."), 2.5f);
            }
            return recovered;
        }

        // ==========================================
        // 8. 黑匣子磁盘持久化 (`AE_MeStorageVault_<saveKey>.json` + `.prev`)
        // ==========================================
        [HideFromIl2Cpp]
        private string GetMeVaultSaveKey()
        {
            string gid, mid, wl; bool isRem;
            GetCurrentWorldAndMapIdentity(out gid, out mid, out wl, out isRem);
            if (isRem) return "REMOTE_HOST_" + (mid ?? "DEFAULT");
            if (!string.IsNullOrEmpty(gid)) return SanitizeFileSegment(gid);
            return "DEFAULT";
        }

        [HideFromIl2Cpp]
        private static string SanitizeFileSegment(string s)
        {
            if (string.IsNullOrEmpty(s)) return "DEFAULT";
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (char.IsLetterOrDigit(ch) || ch == '_' || ch == '-') sb.Append(ch);
                else sb.Append('_');
            }
            return sb.ToString();
        }

        [HideFromIl2Cpp]
        private string GetMeVaultFilePath(string saveKey)
        {
            string dir = Path.Combine(Paths.ConfigPath, "AETerminal", "Vaults");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "AE_MeVault_" + SanitizeFileSegment(saveKey) + ".txt");
        }

        [HideFromIl2Cpp]
        private void MarkMeVaultDirty()
        {
            _meVaultDirty = true;
            _meVaultLastDirtyTime = Time.unscaledTime;
        }

        [HideFromIl2Cpp]
        private void EnsureMeVaultLoadedForCurrentWorld()
        {
            string key = GetMeVaultSaveKey();
            if (string.Equals(_meVaultLoadedSaveKey, key, StringComparison.Ordinal)) return;

            _meVaultLoadedSaveKey = key;
            _meCellsByUid.Clear();
            _meCellsByInvPtr.Clear();
            _meDrivesByUid.Clear();
            _meVaultDirty = false;

            if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                return; // 客户端由房主网络同步供给真实账本

            string path = GetMeVaultFilePath(key);
            if (!File.Exists(path) && File.Exists(path + ".prev"))
                path = path + ".prev";
            if (!File.Exists(path)) return;

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                MeCellRecord curCell = null;
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (string.IsNullOrEmpty(ln)) continue;
                    if (ln.StartsWith("DRV|", StringComparison.Ordinal))
                    {
                        string[] p = ln.Split('|');
                        if (p.Length >= 7)
                        {
                            var drv = new MeDriveRecord
                            {
                                DriveUid = p[1],
                                Alias = UnescapePipeStr(p[2]),
                                OnlinePowered = (p[6] == "1")
                            };
                            float px, py; int pz;
                            if (float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out px)) drv.Pos.x = px;
                            if (float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out py)) drv.Pos.y = py;
                            if (int.TryParse(p[5], out pz)) drv.ZLayer = pz;
                            if (p.Length >= 8) drv.MapId = p[7];
                            for (int s = 0; s < ME_DRIVE_SLOT_COUNT && 8 + s < p.Length; s++)
                            {
                                string tok = p[8 + s];
                                if (string.IsNullOrEmpty(tok)) continue;
                                int colon = tok.IndexOf(':');
                                if (colon > 0)
                                {
                                    drv.SlotCellUids[s] = tok.Substring(0, colon);
                                    int tr; int.TryParse(tok.Substring(colon + 1), out tr);
                                    drv.SlotCellTiers[s] = Mathf.Clamp(tr, 1, 4);
                                }
                            }
                            if (!string.IsNullOrEmpty(drv.DriveUid)) _meDrivesByUid[drv.DriveUid] = drv;
                        }
                    }
                    else if (ln.StartsWith("CELL|", StringComparison.Ordinal))
                    {
                        string[] p = ln.Split('|');
                        if (p.Length >= 6)
                        {
                            int tr = 1; int.TryParse(p[2], out tr); tr = Mathf.Clamp(tr, 1, 4);
                            int flt = 0; int.TryParse(p[4], out flt);
                            int pri = 1; int.TryParse(p[5], out pri);
                            curCell = new MeCellRecord
                            {
                                CellUid = p[1],
                                Tier = tr,
                                MaxSlots = ME_CELL_CAPACITIES[tr],
                                Alias = UnescapePipeStr(p[3]),
                                FilterCat = Mathf.Clamp(flt, 0, 8),
                                Priority = Mathf.Clamp(pri, 0, 2)
                            };
                            if (p.Length >= 8)
                            {
                                curCell.OwnerDriveUid = p[6];
                                int os = -1; int.TryParse(p[7], out os);
                                curCell.OwnerSlotIndex = os;
                            }
                            if (!string.IsNullOrEmpty(curCell.CellUid)) _meCellsByUid[curCell.CellUid] = curCell;
                        }
                    }
                    else if (ln.StartsWith("ITEM|", StringComparison.Ordinal) && curCell != null)
                    {
                        string b64 = ln.Substring(5);
                        if (!string.IsNullOrEmpty(b64)) curCell.SerializedItems.Add(b64);
                    }
                }
                foreach (var kv in _meCellsByUid)
                    EnsureCellManagedInventory(kv.Value);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void SaveMeVaultNow()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            try
            {
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                {
                    _meVaultDirty = false;
                    return;
                }
                string key = string.IsNullOrEmpty(_meVaultLoadedSaveKey) ? GetMeVaultSaveKey() : _meVaultLoadedSaveKey;
                string path = GetMeVaultFilePath(key);
                var sb = new StringBuilder(4096);
                sb.AppendLine("VER=1");

                foreach (var kv in _meDrivesByUid)
                {
                    var d = kv.Value;
                    if (d == null || string.IsNullOrEmpty(d.DriveUid)) continue;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "DRV|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6}",
                        d.DriveUid, EscapePipeStr(d.Alias), d.Pos.x, d.Pos.y, d.ZLayer, d.OnlinePowered ? "1" : "0", d.MapId ?? "");
                    for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
                    {
                        sb.Append('|');
                        if (!string.IsNullOrEmpty(d.SlotCellUids[s]))
                            sb.Append(d.SlotCellUids[s]).Append(':').Append(d.SlotCellTiers[s]);
                    }
                    sb.AppendLine();
                }

                foreach (var kv in _meCellsByUid)
                {
                    var c = kv.Value;
                    if (c == null || string.IsNullOrEmpty(c.CellUid)) continue;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "CELL|{0}|{1}|{2}|{3}|{4}|{5}|{6}",
                        c.CellUid, c.Tier, EscapePipeStr(c.Alias), c.FilterCat, c.Priority, c.OwnerDriveUid ?? "", c.OwnerSlotIndex);
                    sb.AppendLine();

                    if (c.ManagedInv != null && c.ManagedInv.itemList != null)
                    {
                        c.SerializedItems.Clear();
                        for (int i = 0; i < c.ManagedInv.itemList.Count; i++)
                        {
                            var it = c.ManagedInv.itemList[i];
                            if (it == null || it.itemNumberFloat <= 0.0001f) continue;
                            try
                            {
                                var bytes = NetSharedInventory.SerializeItem(it);
                                if (bytes != null && bytes.Length > 0)
                                {
                                    byte[] managed = new byte[bytes.Length];
                                    for (int b = 0; b < bytes.Length; b++) managed[b] = bytes[b];
                                    string b64 = Convert.ToBase64String(managed);
                                    c.SerializedItems.Add(b64);
                                    sb.Append("ITEM|").AppendLine(b64);
                                }
                            }
                            catch { }
                        }
                    }
                    else if (c.SerializedItems != null)
                    {
                        for (int i = 0; i < c.SerializedItems.Count; i++)
                            sb.Append("ITEM|").AppendLine(c.SerializedItems[i]);
                    }
                }

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(path))
                {
                    try { File.Copy(path, path + ".prev", true); } catch { }
                    File.Delete(path);
                }
                File.Move(tmp, path);
                _meVaultDirty = false;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static string EscapePipeStr(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("|", "/").Replace("\r", "").Replace("\n", "").Replace(":", " ");
        }

        [HideFromIl2Cpp]
        private static string UnescapePipeStr(string s) => s ?? "";

        // ==========================================
        // 9. IMGUI 废土暗黑琥珀风【ME 磁盘驱动器控制台】界面（支持 Esc / Tab 关闭 & 防穿透）
        // ==========================================
        [HideFromIl2Cpp]
        private GUIStyle MakeSolidColorBoxStyle(Color32 col)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels32(new Color32[] { col, col, col, col });
            tex.Apply();
            _pinnedAirdropAssets.Add(tex);

            var st = new GUIStyle(GUI.skin.label);
            st.padding.left = 0; st.padding.right = 0; st.padding.top = 0; st.padding.bottom = 0;
            st.margin.left = 0; st.margin.right = 0; st.margin.top = 0; st.margin.bottom = 0;
            st.normal.background = tex;
            return st;
        }

        [HideFromIl2Cpp]
        private GUIStyle GetMeCellIconStyle(int tier)
        {
            int t = Mathf.Clamp(tier, 1, 4);
            var sp = GetStorageCellSprite(t);
            if (_meCellIconStyles[t] == null || _meCellIconStyles[t].normal.background == null)
            {
                var st = new GUIStyle(GUI.skin.label);
                st.padding.left = 0; st.padding.right = 0; st.padding.top = 0; st.padding.bottom = 0;
                st.margin.left = 0; st.margin.right = 0; st.margin.top = 0; st.margin.bottom = 0;
                if (sp != null && sp.texture != null) st.normal.background = sp.texture;
                _meCellIconStyles[t] = st;
            }
            return _meCellIconStyles[t];
        }

        [HideFromIl2Cpp]
        private void EnsureMeDriveExtraStyles(float s)
        {
            if (_meTipBorderStyle == null || _meBarBgStyle == null || _meScrollTrackStyle == null || _meBarFillStyles[0] == null)
            {
                _meTipBorderStyle = MakeSolidColorBoxStyle(new Color32(217, 128, 41, 210));
                _meBarBgStyle = MakeSolidColorBoxStyle(new Color32(28, 30, 34, 240));
                _meBarFillStyles[0] = MakeSolidColorBoxStyle(new Color32(76, 224, 118, 255));
                _meBarFillStyles[1] = MakeSolidColorBoxStyle(new Color32(66, 178, 245, 255));
                _meBarFillStyles[2] = MakeSolidColorBoxStyle(new Color32(236, 148, 48, 255));
                _meBarFillStyles[3] = MakeSolidColorBoxStyle(new Color32(226, 58, 56, 255));
                _meScrollTrackStyle = MakeSolidColorBoxStyle(new Color32(22, 24, 28, 220));
                _meScrollThumbStyle = MakeSolidColorBoxStyle(new Color32(217, 128, 41, 215));
            }

            if (_meRowLeftStyle == null || Mathf.Abs(_meExtraStylesScale - s) > 0.01f)
            {
                _meExtraStylesScale = s;
                int fs12 = Mathf.Max(10, Mathf.RoundToInt(12f * s));
                int fs13 = Mathf.Max(11, Mathf.RoundToInt(13f * s));

                _meRowLeftStyle = new GUIStyle(_labelStyle ?? GUI.skin.label);
                _meRowLeftStyle.alignment = TextAnchor.MiddleLeft;
                _meRowLeftStyle.wordWrap = false;
                _meRowLeftStyle.richText = true;
                _meRowLeftStyle.fontSize = fs12;
                _meRowLeftStyle.padding.left = 0; _meRowLeftStyle.padding.right = 0; _meRowLeftStyle.padding.top = 0; _meRowLeftStyle.padding.bottom = 0;

                _meRowRightStyle = new GUIStyle(_labelStyle ?? GUI.skin.label);
                _meRowRightStyle.alignment = TextAnchor.MiddleRight;
                _meRowRightStyle.wordWrap = false;
                _meRowRightStyle.richText = true;
                _meRowRightStyle.fontSize = fs12;
                _meRowRightStyle.padding.left = 0; _meRowRightStyle.padding.right = 0; _meRowRightStyle.padding.top = 0; _meRowRightStyle.padding.bottom = 0;

                _meTipTitleStyle = new GUIStyle(_labelStyle ?? GUI.skin.label);
                _meTipTitleStyle.alignment = TextAnchor.MiddleLeft;
                _meTipTitleStyle.wordWrap = true;
                _meTipTitleStyle.richText = true;
                _meTipTitleStyle.fontSize = fs13;
                _meTipTitleStyle.padding.left = 0; _meTipTitleStyle.padding.right = 0; _meTipTitleStyle.padding.top = 0; _meTipTitleStyle.padding.bottom = 0;

                _meTipBodyStyle = new GUIStyle(_wrapLabelStyle ?? GUI.skin.label);
                _meTipBodyStyle.alignment = TextAnchor.UpperLeft;
                _meTipBodyStyle.wordWrap = true;
                _meTipBodyStyle.richText = true;
                _meTipBodyStyle.fontSize = fs12;
                _meTipBodyStyle.padding.left = 0; _meTipBodyStyle.padding.right = 0; _meTipBodyStyle.padding.top = 0; _meTipBodyStyle.padding.bottom = 0;
            }
        }

        [HideFromIl2Cpp]
        private void DrawMeDriveCellHoverTooltip(float s, int tier, string alias, MeCellRecord rec, ItemData bagItem)
        {
            int t = Mathf.Clamp(tier, 1, 4);
            int cap = ME_CELL_CAPACITIES[t];
            int used = 0;
            int itemCount = 0;
            int pri = 1;
            int flt = 0;
            string displayAlias = alias;

            if (rec != null)
            {
                used = rec.UsedSlots;
                itemCount = rec.ManagedInv != null && rec.ManagedInv.itemList != null ? rec.ManagedInv.itemList.Count : rec.RemoteSyncedItemCount;
                if (!string.IsNullOrEmpty(rec.Alias)) displayAlias = rec.Alias;
                pri = rec.Priority;
                flt = rec.FilterCat;
            }
            else if (bagItem != null)
            {
                int.TryParse(SafeGetItemProp(bagItem, PROP_CELL_USED), out used);
                int.TryParse(SafeGetItemProp(bagItem, PROP_CELL_ITEMS), out itemCount);
                int.TryParse(SafeGetItemProp(bagItem, PROP_CELL_FILTER), out flt);
            }

            string tierHex = t == 4 ? "#C084FC" : (t == 3 ? "#F59E0B" : (t == 2 ? "#38BDF8" : "#E5E7EB"));
            string baseName = GetLocalizedCellName(t);
            string titleLine = (!string.IsNullOrEmpty(displayAlias) && displayAlias != baseName)
                ? $"<b><color={tierHex}>{baseName}</color></b>  <color=#D1D5DB>· {displayAlias}</color>"
                : $"<b><color={tierHex}>{baseName}</color></b>";

            string priTxt = pri == 0 ? L("高", "高", "High") : (pri == 1 ? L("中", "中", "Mid") : L("低", "低", "Low"));
            string fltTxt = flt == 0 ? L("全部", "全部", "All") : GetCategoryShortLabel(flt);
            string subLine = L($"过滤：{fltTxt}  |  存入优先级：{priTxt}", $"過濾：{fltTxt}  |  優先級：{priTxt}", $"Filter: {fltTxt} | Priority: {priTxt}");

            float ratio = cap > 0 ? Mathf.Clamp01(used / (float)cap) : 0f;
            int barIdx = ratio >= 0.999f ? 3 : (ratio >= 0.85f ? 2 : (ratio >= 0.50f ? 1 : 0));
            string capHex = ratio >= 0.999f ? "#EF4444" : (ratio >= 0.85f ? "#EC9430" : (ratio >= 0.50f ? "#42B2F5" : "#4CE076"));
            string capLine = L(
                $"已用容量：<color={capHex}><b>{used} / {cap} 格</b></color>（共 {itemCount} 组，1 格物品 = 1 点）",
                $"已用容量：<color={capHex}><b>{used} / {cap} 格</b></color>（共 {itemCount} 組）",
                $"Capacity: <color={capHex}><b>{used} / {cap} slots</b></color> ({itemCount} stacks, 1 slot = 1 pt)"
            );

            string samplePreview = BuildStorageCellSamplePreview(rec, 5);
            string sampleHeader = L("<color=#E58A2E>卡内代表物品：</color>", "<color=#E58A2E>卡內代表物品：</color>", "<color=#E58A2E>Representative Contents:</color>");
            string sampleBlock = sampleHeader + "\n" + samplePreview;

            float tipW = Mathf.Min(Mathf.Round(332f * s), Screen.width - 24f);
            float pad = Mathf.Round(10f * s);
            float iconSz = Mathf.Round(34f * s);
            float innerW = tipW - pad * 2f;
            float hdrTextW = innerW - iconSz - Mathf.Round(8f * s);

            float titleH = Mathf.Max(Mathf.Round(20f * s), _meTipTitleStyle.CalcHeight(new GUIContent(titleLine), hdrTextW));
            float subH = Mathf.Round(18f * s);
            float topBlockH = Mathf.Max(iconSz, titleH + subH);
            float capH = Mathf.Round(20f * s);
            float barH = Mathf.Round(6f * s);
            float sampleH = Mathf.Max(Mathf.Round(22f * s), _meTipBodyStyle.CalcHeight(new GUIContent(sampleBlock), innerW));

            float tipH = pad + topBlockH + Mathf.Round(8f * s) + capH + Mathf.Round(4f * s) + barH + Mathf.Round(8f * s) + sampleH + pad;

            Vector2 mp = Event.current != null ? Event.current.mousePosition : Vector2.zero;
            float tx = mp.x + Mathf.Round(18f * s);
            float ty = mp.y + Mathf.Round(12f * s);
            if (tx + tipW > Screen.width - 8f) tx = mp.x - tipW - Mathf.Round(14f * s);
            if (tx < 8f) tx = 8f;
            if (ty + tipH > Screen.height - 8f) ty = Screen.height - tipH - 8f;
            if (ty < 8f) ty = 8f;

            float bdr = Mathf.Max(1f, Mathf.Round(1.5f * s));
            Rect outerR = new Rect(tx - bdr, ty - bdr, tipW + bdr * 2f, tipH + bdr * 2f);
            Rect boxR = new Rect(tx, ty, tipW, tipH);
            GUI.Box(outerR, "", _meTipBorderStyle);
            GUI.Box(boxR, "", _boxStyle);

            float cx = tx + pad;
            float cy = ty + pad;
            var iconStyle = GetMeCellIconStyle(t);
            GUI.Box(new Rect(cx, cy + (topBlockH - iconSz) * 0.5f, iconSz, iconSz), "", iconStyle);
            float hx = cx + iconSz + Mathf.Round(8f * s);
            GUI.Label(new Rect(hx, cy, hdrTextW, titleH), titleLine, _meTipTitleStyle);
            GUI.Label(new Rect(hx, cy + titleH, hdrTextW, subH), subLine, _meTipBodyStyle);
            cy += topBlockH + Mathf.Round(8f * s);

            GUI.Label(new Rect(cx, cy, innerW, capH), capLine, _meTipBodyStyle);
            cy += capH + Mathf.Round(4f * s);

            Rect barBgR = new Rect(cx, cy, innerW, barH);
            GUI.Box(barBgR, "", _meBarBgStyle);
            if (ratio > 0.001f)
            {
                GUI.Box(new Rect(cx, cy, Mathf.Max(Mathf.Round(3f * s), innerW * ratio), barH), "", _meBarFillStyles[barIdx]);
            }
            cy += barH + Mathf.Round(8f * s);

            GUI.Label(new Rect(cx, cy, innerW, sampleH + 4f), sampleBlock, _meTipBodyStyle);
        }

        [HideFromIl2Cpp]
        private void DrawMeDriveWindow()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (!_meDriveWindowOpen) return;
            EnsureMeVaultLoadedForCurrentWorld();

            MeDriveRecord drv = null;
            if (!string.IsNullOrEmpty(_activeMeDriveUid)) _meDrivesByUid.TryGetValue(_activeMeDriveUid, out drv);
            if (drv == null)
            {
                CloseMeDriveWindow();
                return;
            }

            if (Time.unscaledTime - _lastDriveWinPowerPollTime >= 0.50f)
            {
                _lastDriveWinPowerPollTime = Time.unscaledTime;
                var liveDrive = FindLiveMeDriveObjectByUid(drv.DriveUid);
                if (liveDrive != null)
                {
                    string srcLabel;
                    Vector2 srcPos;
                    bool hasSrcLink, genIdle;
                    drv.OnlinePowered = EvaluateMeDrivePowerOnline(liveDrive, out srcLabel, out srcPos, out hasSrcLink, out genIdle);
                    drv.PowerSourceLabel = srcLabel;
                    drv.NearbyGeneratorIdle = genIdle;
                }
            }

            float s = GetEffectiveUiScale();
            EnsureMeDriveExtraStyles(s);
            EnsureStorageAndFiberSpritesLoaded();
            Vector2 guiMouse = Event.current != null ? Event.current.mousePosition : new Vector2(-9999f, -9999f);

            int hoverTier = 0;
            string hoverAlias = "";
            MeCellRecord hoverRec = null;
            ItemData hoverBagItem = null;

            float w = Mathf.Min(Mathf.Round(720f * s), Screen.width - 24f);
            float h = Mathf.Min(Mathf.Round(548f * s), Screen.height - 24f);
            float x = Mathf.Round((Screen.width - w) * 0.5f);
            float y = Mathf.Round((Screen.height - h) * 0.5f);
            Rect r = new Rect(x, y, w, h);
            _meDriveWindowRect = r;
            GUI.Box(r, "", _boxStyle);

            // Header
            float hdrH = Mathf.Round(34f * s);
            if (_headerBoxStyle != null) GUI.Box(new Rect(x, y, w, hdrH), "", _headerBoxStyle);
            float closeW = Mathf.Round(28f * s);
            string pwrBadge;
            if (drv.OnlinePowered)
            {
                string srcSuffix = string.IsNullOrEmpty(drv.PowerSourceLabel) ? "" : (" · " + drv.PowerSourceLabel);
                pwrBadge = L($"<color=#4CE076>[通电在线{srcSuffix}]</color>", $"<color=#4CE076>[通電在線{srcSuffix}]</color>", $"<color=#4CE076>[ONLINE{srcSuffix}]</color>");
            }
            else if (drv.NearbyGeneratorIdle)
            {
                pwrBadge = L("<color=#F59E0B>[未接通电源 · 发电机待机/缺料]</color>", "<color=#F59E0B>[未接通電源 · 發電機待機/缺料]</color>", "<color=#F59E0B>[NO POWER · Generator Idle]</color>");
            }
            else
            {
                pwrBadge = L("<color=#EF4444>[未接通电源]</color>", "<color=#EF4444>[未接通電源]</color>", "<color=#EF4444>[NO POWER]</color>");
            }
            string title = L(
                $"ME 磁盘驱动器控制台 · {drv.DriveUid}  {pwrBadge}   <color=#9CA3AF>Esc / Tab 关闭</color>",
                $"ME 磁碟驅動器控制台 · {drv.DriveUid}  {pwrBadge}   <color=#9CA3AF>Esc / Tab 關閉</color>",
                $"ME Drive Console · {drv.DriveUid}  {pwrBadge}   <color=#9CA3AF>Esc / Tab to Close</color>"
            );
            GUI.Label(new Rect(x + Mathf.Round(12f * s), y + Mathf.Round(6f * s), w - closeW - Mathf.Round(24f * s), Mathf.Round(24f * s)), title, _headerStyle);
            if (GUI.Button(new Rect(x + w - closeW - Mathf.Round(4f * s), y + Mathf.Round(4f * s), closeW, Mathf.Round(26f * s)), "X", _btnSmallStyle))
            {
                CloseMeDriveWindow();
                return;
            }

            float pad = Mathf.Round(10f * s);
            float bodyY = y + hdrH + pad;
            float leftW = Mathf.Round(w * 0.52f);
            float rightX = x + pad + leftW + pad;
            float rightW = w - pad * 3f - leftW;

            // Left: 10 Drive Slots
            float slotH = Mathf.Round(38f * s);
            float slotGap = Mathf.Round(4f * s);
            float slotIconSz = Mathf.Round(24f * s);
            for (int i = 0; i < ME_DRIVE_SLOT_COUNT; i++)
            {
                Rect sr = new Rect(x + pad, bodyY + i * (slotH + slotGap), leftW, slotH);
                bool sel = (_selectedMeDriveSlot == i);
                if (sel && _cardBoxStyle != null) GUI.Box(sr, "", _cardBoxStyle);

                string cUid = drv.SlotCellUids[i];
                if (string.IsNullOrEmpty(cUid))
                {
                    string slotLbl = L($"槽位 {i + 1:00}  ·  <color=#6B7280>[空卡槽 - 选中右侧可插入背包存储卡]</color>",
                                       $"槽位 {i + 1:00}  ·  <color=#6B7280>[空卡槽]</color>",
                                       $"Bay {i + 1:00}  ·  <color=#6B7280>[Empty Slot]</color>");
                    if (GUI.Button(sr, slotLbl, sel ? _btnSmallActiveStyle : _btnSmallStyle))
                    {
                        _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                        _selectedMeDriveSlot = i;
                        _meUpgradeConfirmSlot = -1;
                        SyncRenameFieldToSelectedSlot(drv);
                    }
                }
                else
                {
                    MeCellRecord cell = null;
                    _meCellsByUid.TryGetValue(cUid, out cell);
                    int tier = cell != null ? cell.Tier : Mathf.Clamp(drv.SlotCellTiers[i], 1, 4);
                    int used = cell != null ? cell.UsedSlots : 0;
                    int cap = ME_CELL_CAPACITIES[tier];
                    string dotCol = !drv.OnlinePowered ? "#6B7280" : (used >= cap ? "#E23A38" : (used >= cap * 0.85f ? "#EC9430" : (used >= cap * 0.50f ? "#42B2F5" : "#4CE076")));
                    string alias = (cell != null && !string.IsNullOrEmpty(cell.Alias)) ? cell.Alias : GetLocalizedCellName(tier);

                    if (GUI.Button(sr, "", sel ? _btnSmallActiveStyle : _btnSmallStyle))
                    {
                        _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                        _selectedMeDriveSlot = i;
                        _meUpgradeConfirmSlot = -1;
                        SyncRenameFieldToSelectedSlot(drv);
                    }

                    float sx = sr.x + Mathf.Round(7f * s);
                    GUI.Label(new Rect(sx, sr.y, Mathf.Round(13f * s), sr.height), $"<color={dotCol}>●</color>", _meRowLeftStyle);
                    float icX = sx + Mathf.Round(14f * s);
                    GUI.Box(new Rect(icX, sr.y + (sr.height - slotIconSz) * 0.5f, slotIconSz, slotIconSz), "", GetMeCellIconStyle(tier));
                    float capW = Mathf.Round(78f * s);
                    float txtX = icX + slotIconSz + Mathf.Round(6f * s);
                    float txtW = Mathf.Max(40f, sr.xMax - capW - Mathf.Round(10f * s) - txtX);
                    GUI.Label(new Rect(txtX, sr.y, txtW, sr.height), $"{i + 1:00}. {alias}", _meRowLeftStyle);
                    GUI.Label(new Rect(sr.xMax - capW - Mathf.Round(8f * s), sr.y, capW, sr.height),
                        $"<color=#D1D5DB>{used}/{cap} 格</color>", _meRowRightStyle);

                    if (sr.Contains(guiMouse))
                    {
                        hoverTier = tier;
                        hoverAlias = alias;
                        hoverRec = cell;
                        hoverBagItem = null;
                    }
                }
            }

            // Right Top: Selected Slot Details & Bag Cell Insert List
            float ry = bodyY;
            float cardDetailH = Mathf.Round(246f * s);
            if (_cardBoxStyle != null) GUI.Box(new Rect(rightX, ry, rightW, cardDetailH), "", _cardBoxStyle);

            float ix = rightX + Mathf.Round(8f * s);
            float iw = rightW - Mathf.Round(16f * s);
            float iy = ry + Mathf.Round(8f * s);

            string selUid = (_selectedMeDriveSlot >= 0 && _selectedMeDriveSlot < ME_DRIVE_SLOT_COUNT) ? drv.SlotCellUids[_selectedMeDriveSlot] : "";
            MeCellRecord selCell = null;
            if (!string.IsNullOrEmpty(selUid)) _meCellsByUid.TryGetValue(selUid, out selCell);

            if (selCell != null)
            {
                float headIconSz = Mathf.Round(24f * s);
                Rect headHitR = new Rect(ix, iy, iw, Mathf.Round(26f * s));
                GUI.Box(new Rect(ix, iy + (headHitR.height - headIconSz) * 0.5f, headIconSz, headIconSz), "", GetMeCellIconStyle(selCell.Tier));
                GUI.Label(new Rect(ix + headIconSz + Mathf.Round(6f * s), iy, iw - headIconSz - Mathf.Round(6f * s), headHitR.height),
                    L($"<b><color=#E58A2E>槽位 {_selectedMeDriveSlot + 1:00} · {GetLocalizedCellName(selCell.Tier)}</color></b>",
                      $"<b><color=#E58A2E>槽位 {_selectedMeDriveSlot + 1:00} · {GetLocalizedCellName(selCell.Tier)}</color></b>",
                      $"<b><color=#E58A2E>Bay {_selectedMeDriveSlot + 1:00} · {GetLocalizedCellName(selCell.Tier)}</color></b>"), _meRowLeftStyle);
                if (headHitR.Contains(guiMouse))
                {
                    hoverTier = selCell.Tier;
                    hoverAlias = selCell.Alias;
                    hoverRec = selCell;
                    hoverBagItem = null;
                }
                iy += Mathf.Round(28f * s);

                int cnt = selCell.ManagedInv != null && selCell.ManagedInv.itemList != null ? selCell.ManagedInv.itemList.Count : selCell.RemoteSyncedItemCount;
                Rect statR = new Rect(ix, iy, iw, Mathf.Round(20f * s));
                GUI.Label(statR,
                    L($"已用空间：{selCell.UsedSlots} / {selCell.MaxSlots} 格（共 {cnt} 组 · 悬停槽位查看内容）",
                      $"已用空間：{selCell.UsedSlots} / {selCell.MaxSlots} 格（共 {cnt} 組）",
                      $"Used: {selCell.UsedSlots} / {selCell.MaxSlots} slots ({cnt} stacks)"), _labelStyle);
                if (statR.Contains(guiMouse))
                {
                    hoverTier = selCell.Tier;
                    hoverAlias = selCell.Alias;
                    hoverRec = selCell;
                    hoverBagItem = null;
                }
                iy += Mathf.Round(24f * s);

                // Rename Tag
                float renBtnW = Mathf.Round(66f * s);
                Rect renRect = new Rect(ix, iy, iw - renBtnW - Mathf.Round(4f * s), Mathf.Round(25f * s));
                GUI.SetNextControlName("MeCellAliasInput");
                _meRenameInput = GUI.TextField(renRect, _meRenameInput ?? "", 20, _searchFieldStyle) ?? "";
                _meRenameFocused = (GUI.GetNameOfFocusedControl() == "MeCellAliasInput");
                if (GUI.Button(new Rect(renRect.xMax + Mathf.Round(4f * s), iy, renBtnW, Mathf.Round(25f * s)), L("改备注", "改備註", "Tag"), _btnSmallStyle))
                {
                    selCell.Alias = (_meRenameInput ?? "").Trim();
                    if (selCell.ManagedInv != null)
                        selCell.ManagedInv.inventoryTitleName = string.IsNullOrEmpty(selCell.Alias) ? GetLocalizedCellName(selCell.Tier) : selCell.Alias;
                    MarkMeVaultDirty();
                    BroadcastMeDriveSyncIfOnline();
                }
                iy += Mathf.Round(30f * s);

                // Priority & Category Filter toggles
                float halfW = (iw - Mathf.Round(6f * s)) * 0.5f;
                string priLbl = selCell.Priority == 0 ? L("存入优先级：高", "存入優先級：高", "Priority: High") : (selCell.Priority == 1 ? L("存入优先级：中", "存入優先級：中", "Priority: Mid") : L("存入优先级：低", "存入優先級：低", "Priority: Low"));
                if (GUI.Button(new Rect(ix, iy, halfW, Mathf.Round(26f * s)), priLbl, _btnSmallStyle))
                {
                    selCell.Priority = (selCell.Priority + 1) % 3;
                    MarkMeVaultDirty();
                    BroadcastMeDriveSyncIfOnline();
                }
                string fltLbl = L("过滤：", "過濾：", "Filter: ") + (selCell.FilterCat == 0 ? L("全部放行", "全部放行", "Any Type") : GetCategoryShortLabel(selCell.FilterCat));
                if (GUI.Button(new Rect(ix + halfW + Mathf.Round(6f * s), iy, halfW, Mathf.Round(26f * s)), fltLbl, selCell.FilterCat == 0 ? _btnSmallStyle : _btnSmallActiveStyle))
                {
                    selCell.FilterCat = (selCell.FilterCat + 1) % 9;
                    MarkMeVaultDirty();
                    BroadcastMeDriveSyncIfOnline();
                }
                iy += Mathf.Round(32f * s);

                // Eject Cell & In-Place Upgrade Buttons
                if (GUI.Button(new Rect(ix, iy, iw, Mathf.Round(28f * s)), L("拔出此存储卡（带走/放入房车/交给队友）", "拔出此存儲卡", "Eject Storage Cell"), _btnActionStyle))
                {
                    QueueAction(() =>
                    {
                        EjectCellFromDriveSlot(drv.DriveUid, _selectedMeDriveSlot);
                        SyncRenameFieldToSelectedSlot(drv);
                    });
                }
                iy += Mathf.Round(33f * s);

                if (selCell.Tier < 4 && IsZedIndustryLoaded())
                {
                    bool upgConfirm = (_meUpgradeConfirmSlot == _selectedMeDriveSlot && Time.unscaledTime < _meUpgradeConfirmUntil);
                    string upgLbl = upgConfirm
                        ? L($"确认消耗 2 张同阶卡+材料 原地升至 T{selCell.Tier + 1}?", $"確認原地升至 T{selCell.Tier + 1}?", $"Confirm Upgrade to T{selCell.Tier + 1}?")
                        : L($"【原地升阶融合】升为 T{selCell.Tier + 1}（免倒箱 100% 留物）", $"【原地升階融合】升為 T{selCell.Tier + 1}", $"In-Place Upgrade -> T{selCell.Tier + 1}");
                    if (GUI.Button(new Rect(ix, iy, iw, Mathf.Round(28f * s)), upgLbl, upgConfirm ? _btnWarnStyle : _btnSmallActiveStyle))
                    {
                        if (!upgConfirm)
                        {
                            _meUpgradeConfirmSlot = _selectedMeDriveSlot;
                            _meUpgradeConfirmUntil = Time.unscaledTime + 3.5f;
                        }
                        else
                        {
                            _meUpgradeConfirmSlot = -1;
                            int capSlot = _selectedMeDriveSlot;
                            QueueAction(() => TryInPlaceUpgradeCellInDrive(drv.DriveUid, capSlot));
                        }
                    }
                }
            }
            else
            {
                var p = GameController.instance?.playerCharacter;
                var bagCells = CollectCarriedStorageCells(p);
                string bagHint = bagCells.Count > 6
                    ? L($"<b><color=#E58A2E>槽位 {_selectedMeDriveSlot + 1:00}（空闲）· 背包共 {bagCells.Count} 张卡（滚轮翻看）</color></b>",
                        $"<b><color=#E58A2E>槽位 {_selectedMeDriveSlot + 1:00}（空閒）· 背包共 {bagCells.Count} 張卡</color></b>",
                        $"<b><color=#E58A2E>Bay {_selectedMeDriveSlot + 1:00} (Empty) · {bagCells.Count} cells (Scroll)</color></b>")
                    : L($"<b><color=#E58A2E>槽位 {_selectedMeDriveSlot + 1:00}（空闲）— 点击下方背包存储卡直接插入</color></b>",
                        $"<b><color=#E58A2E>槽位 {_selectedMeDriveSlot + 1:00}（空閒）— 點擊下方插入</color></b>",
                        $"<b><color=#E58A2E>Bay {_selectedMeDriveSlot + 1:00} (Empty) — Insert from Bag below</color></b>");
                GUI.Label(new Rect(ix, iy, iw, Mathf.Round(22f * s)), bagHint, _labelStyle);
                iy += Mathf.Round(25f * s);

                if (bagCells.Count == 0)
                {
                    _meBagCellScrollY = 0f;
                    GUI.Label(new Rect(ix, iy + Mathf.Round(10f * s), iw, Mathf.Round(60f * s)),
                        L("<color=#9CA3AF>背包里暂无存储卡。\n安装《废土重工》后，在工作台使用【硬铝+晶圆+电路板】制作！</color>",
                          "<color=#9CA3AF>背包裡暫無存儲卡。在工作台即可製作！</color>",
                          "<color=#9CA3AF>No storage cells in bag. Craft one at Workbench (Duralumin + Silicon Wafer + PCB).</color>"), _wrapLabelStyle);
                }
                else
                {
                    float listH = Mathf.Max(Mathf.Round(90f * s), ry + cardDetailH - Mathf.Round(8f * s) - iy);
                    Rect listRect = new Rect(ix, iy, iw, listH);

                    float rowH = Mathf.Round(28f * s);
                    float rowGap = Mathf.Round(3f * s);
                    float step = rowH + rowGap;
                    int visibleRows = Mathf.Max(1, Mathf.FloorToInt((listH + rowGap) / step));
                    int maxFirstRow = Mathf.Max(0, bagCells.Count - visibleRows);
                    float maxScroll = maxFirstRow * step;
                    bool needScrollbar = maxFirstRow > 0;

                    float trackW = needScrollbar ? Mathf.Round(9f * s) : 0f;
                    float rowW = needScrollbar ? (iw - trackW - Mathf.Round(5f * s)) : iw;
                    Rect trackRect = new Rect(ix + iw - trackW, iy, trackW, listH);

                    Event ev = Event.current;
                    if (ev != null)
                    {
                        if (ev.type == EventType.ScrollWheel && listRect.Contains(ev.mousePosition))
                        {
                            float deltaRows = ev.delta.y > 0f ? 1f : (ev.delta.y < 0f ? -1f : 0f);
                            _meBagCellScrollY = Mathf.Clamp(_meBagCellScrollY + deltaRows * step, 0f, maxScroll);
                            ev.Use();
                        }
                        if (needScrollbar && ev.type == EventType.MouseDown && ev.button == 0 && trackRect.Contains(ev.mousePosition))
                        {
                            _meBagScrollbarDragging = true;
                            float frac = Mathf.Clamp01((ev.mousePosition.y - trackRect.y) / Mathf.Max(1f, trackRect.height));
                            _meBagCellScrollY = Mathf.Round((frac * maxScroll) / step) * step;
                            ev.Use();
                        }
                        else if (_meBagScrollbarDragging && ev.type == EventType.MouseDrag)
                        {
                            float frac = Mathf.Clamp01((ev.mousePosition.y - trackRect.y) / Mathf.Max(1f, trackRect.height));
                            _meBagCellScrollY = Mathf.Round((frac * maxScroll) / step) * step;
                            ev.Use();
                        }
                        else if (_meBagScrollbarDragging && (ev.type == EventType.MouseUp || ev.rawType == EventType.MouseUp))
                        {
                            _meBagScrollbarDragging = false;
                        }
                    }

                    int firstIdx = maxScroll > 0.5f ? Mathf.Clamp(Mathf.RoundToInt(_meBagCellScrollY / step), 0, maxFirstRow) : 0;
                    _meBagCellScrollY = firstIdx * step;
                    int endIdx = Mathf.Min(bagCells.Count, firstIdx + visibleRows);

                    float bagIconSz = Mathf.Round(21f * s);
                    for (int bi = firstIdx; bi < endIdx; bi++)
                    {
                        int visIdx = bi - firstIdx;
                        Rect rowR = new Rect(ix, iy + visIdx * step, rowW, rowH);

                        var cellIt = bagCells[bi];
                        int bTier = GetStorageCellTierByItemId(cellIt.itemId);
                        string bUid = SafeGetItemProp(cellIt, PROP_CELL_UID);
                        string bAlias = SafeGetItemProp(cellIt, PROP_CELL_ALIAS);
                        int bUsed = 0;
                        MeCellRecord br = null;
                        if (!string.IsNullOrEmpty(bUid) && _meCellsByUid.TryGetValue(bUid, out br) && br != null)
                        {
                            bUsed = br.UsedSlots;
                            if (!string.IsNullOrEmpty(br.Alias)) bAlias = br.Alias;
                        }
                        else
                        {
                            int.TryParse(SafeGetItemProp(cellIt, PROP_CELL_USED), out bUsed);
                        }

                        if (GUI.Button(rowR, "", _btnSmallStyle))
                        {
                            var capItem = cellIt;
                            int capSlot = _selectedMeDriveSlot;
                            QueueAction(() =>
                            {
                                InsertCellItemIntoDriveSlot(drv.DriveUid, capSlot, capItem);
                                SyncRenameFieldToSelectedSlot(drv);
                            });
                            break;
                        }

                        GUI.Box(new Rect(rowR.x + Mathf.Round(6f * s), rowR.y + (rowH - bagIconSz) * 0.5f, bagIconSz, bagIconSz), "", GetMeCellIconStyle(bTier));
                        float capW = Mathf.Round(68f * s);
                        float nameX = rowR.x + Mathf.Round(6f * s) + bagIconSz + Mathf.Round(6f * s);
                        float nameW = Mathf.Max(36f, rowR.xMax - capW - Mathf.Round(8f * s) - nameX);
                        string showName = string.IsNullOrEmpty(bAlias) ? GetLocalizedCellName(bTier) : bAlias;
                        GUI.Label(new Rect(nameX, rowR.y, nameW, rowH), "[+] " + showName, _meRowLeftStyle);
                        GUI.Label(new Rect(rowR.xMax - capW - Mathf.Round(6f * s), rowR.y, capW, rowH),
                            $"<color=#D1D5DB>{bUsed}/{ME_CELL_CAPACITIES[bTier]}</color>", _meRowRightStyle);

                        if (rowR.Contains(guiMouse))
                        {
                            hoverTier = bTier;
                            hoverAlias = bAlias;
                            hoverRec = br;
                            hoverBagItem = cellIt;
                        }
                    }

                    if (needScrollbar)
                    {
                        GUI.Box(trackRect, "", _meScrollTrackStyle);
                        float thumbFrac = Mathf.Clamp(visibleRows / (float)bagCells.Count, 0.16f, 0.90f);
                        float thumbH = Mathf.Max(Mathf.Round(18f * s), trackRect.height * thumbFrac);
                        float posFrac = maxFirstRow > 0 ? (firstIdx / (float)maxFirstRow) : 0f;
                        float thumbY = trackRect.y + (trackRect.height - thumbH) * posFrac;
                        GUI.Box(new Rect(trackRect.x + 1f, thumbY, Mathf.Max(4f, trackRect.width - 2f), thumbH), "", _meScrollThumbStyle);
                    }
                }
            }

            // Right Bottom: Ingest Filter Toggles + Bulk Ingest + Triple Anti-Loss Tools + Dismantle
            float by = ry + cardDetailH + Mathf.Round(8f * s);
            float filterH = Mathf.Round(26f * s);
            float btnH = Mathf.Round(30f * s);
            float bGap = Mathf.Round(5f * s);
            float halfBw = (rightW - Mathf.Round(6f * s)) * 0.5f;

            string skipFridgeLbl = _meIngestSkipFridges
                ? L("[√] 跳过冰箱", "[√] 跳過冰箱", "[√] Skip Fridges")
                : L("[ ] 跳过冰箱", "[ ] 跳過冰箱", "[ ] Skip Fridges");
            if (GUI.Button(new Rect(rightX, by, halfBw, filterH), skipFridgeLbl, _meIngestSkipFridges ? _btnSmallActiveStyle : _btnSmallStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                _meIngestSkipFridges = !_meIngestSkipFridges;
                SaveNetworkConfig();
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
            }

            string skipPerishLbl = _meIngestSkipPerishables
                ? L("[√] 跳过易腐食物", "[√] 跳過易腐食物", "[√] Skip Perishables")
                : L("[ ] 跳过易腐食物", "[ ] 跳過易腐食物", "[ ] Skip Perishables");
            if (GUI.Button(new Rect(rightX + halfBw + Mathf.Round(6f * s), by, halfBw, filterH), skipPerishLbl, _meIngestSkipPerishables ? _btnSmallActiveStyle : _btnSmallStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                _meIngestSkipPerishables = !_meIngestSkipPerishables;
                SaveNetworkConfig();
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
            }
            by += filterH + bGap;

            string ingestLbl;
            if (_meIngestSkipFridges && _meIngestSkipPerishables)
                ingestLbl = L("【一键入盘】吸入未锁箱子（跳过冰箱与易腐）", "【一鍵入盤】吸入未鎖箱子（跳過冰箱與易腐）", "Ingest Chests (Skip Fridges & Perishables)");
            else if (_meIngestSkipFridges)
                ingestLbl = L("【一键入盘】吸入未锁箱子（已跳过冰箱）", "【一鍵入盤】吸入未鎖箱子（已跳過冰箱）", "Ingest Chests (Skip Fridges)");
            else if (_meIngestSkipPerishables)
                ingestLbl = L("【一键入盘】吸入未锁箱子（跳过易腐食物）", "【一鍵入盤】吸入未鎖箱子（跳過易腐食物）", "Ingest Chests (Skip Perishables)");
            else
                ingestLbl = L("【一键入盘】将周围未锁箱子全吸入存储卡", "【一鍵入盤】將周圍未鎖箱子全吸入存儲卡", "Ingest All Nearby Unlocked Chests");

            if (GUI.Button(new Rect(rightX, by, rightW, btnH), ingestLbl, _btnActiveStyle))
                QueueAction(() => IngestNearbyVanillaBoxesIntoDrives(drv.DriveUid));
            by += btnH + bGap;

            if (GUI.Button(new Rect(rightX, by, rightW, btnH), L("【卸载准备】一键把所有磁盘物资吐回实体箱子", "【卸載準備】一鍵把磁碟物資吐回實體箱子", "Uninstall Prep: Eject All Items Back to Chests"), _btnActionStyle))
                QueueAction(() => EjectAllVaultItemsBackToVanillaBoxes(false));
            by += btnH + bGap;

            if (GUI.Button(new Rect(rightX, by, rightW, btnH), L("【黑匣子找回】一键复活意外失联的非空存储卡", "【黑匣子找回】一鍵復活失聯的非空存儲卡", "Blackbox Recovery: Restore Missing Non-Empty Cells"), _btnActionStyle))
                QueueAction(() => RecoverLostNonEmptyCellsFromBlackbox());
            by += btnH + bGap;
            bool confirmDis = _meDismantleConfirm && Time.unscaledTime < _meDismantleConfirmUntil;
            string disLbl = confirmDis ? L("确认安全拆除?", "確認安全拆除?", "Confirm Dismantle?") : L("安全拆除驱动器", "安全拆除驅動器", "Dismantle Drive");
            if (GUI.Button(new Rect(rightX, by, halfBw, btnH), disLbl, confirmDis ? _btnWarnStyle : _btnStyle))
            {
                if (!confirmDis)
                {
                    _meDismantleConfirm = true;
                    _meDismantleConfirmUntil = Time.unscaledTime + 3.5f;
                }
                else
                {
                    _meDismantleConfirm = false;
                    var liveObj = FindLiveMeDriveObjectByUid(drv.DriveUid);
                    if (liveObj != null) QueueAction(() => DismantleMeDriveSafely(liveObj));
                    else CloseMeDriveWindow();
                }
            }
            if (GUI.Button(new Rect(rightX + halfBw + Mathf.Round(6f * s), by, halfBw, btnH), L("关闭窗口", "關閉視窗", "Close"), _btnStyle))
            {
                CloseMeDriveWindow();
            }

            if (hoverTier > 0)
            {
                DrawMeDriveCellHoverTooltip(s, hoverTier, hoverAlias, hoverRec, hoverBagItem);
            }
        }

        [HideFromIl2Cpp]
        public string GetMeDriveSummaryBadgeText()
        {
            var drives = CollectOnlineConnectedDriveUids(IsTerminalAlive(_windowTerminal) ? _windowTerminal : _currentTerminalObj);
            int used = 0, total = 0, loadedCards = 0;
            for (int i = 0; i < drives.Count; i++)
            {
                if (_meDrivesByUid.TryGetValue(drives[i], out var d) && d != null)
                {
                    for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
                    {
                        string cUid = d.SlotCellUids[s];
                        if (!string.IsNullOrEmpty(cUid) && _meCellsByUid.TryGetValue(cUid, out var c) && c != null)
                        {
                            loadedCards++;
                            used += c.UsedSlots;
                            total += c.MaxSlots;
                        }
                    }
                }
            }
            if (total <= 0)
                return L("ME盘: 0/0", "ME盤: 0/0", "ME: 0/0");
            return L($"ME盘:{used}/{total}({loadedCards}卡)", $"ME盤:{used}/{total}({loadedCards}卡)", $"ME:{used}/{total}({loadedCards})");
        }
    }
}
