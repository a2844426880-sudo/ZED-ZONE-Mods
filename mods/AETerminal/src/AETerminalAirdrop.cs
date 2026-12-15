using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using ZedZone.Net;

namespace AETerminal
{
    /// <summary>
    /// 双层材料联动公共接口（供外部材料/怪物模组注册自定义空投舱升级材料；未注册或物品不存在时自动回退原版材料）
    /// </summary>
    public static class AETerminalMaterialBridge
    {
        internal struct SlotBinding
        {
            public string ItemKeyOrName;
            public int RuntimeItemIdOverride;
            public int CountOverride;
        }

        private static readonly Dictionary<string, SlotBinding> _apiBindings = new Dictionary<string, SlotBinding>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, SlotBinding> _cfgBindings = new Dictionary<string, SlotBinding>(StringComparer.OrdinalIgnoreCase);
        private static int _bindingVersion = 1;

        public static int BindingVersion { get { return _bindingVersion; } }

        public static void RegisterUpgradeMaterial(string slotKey, string modItemKey, int countOverride = 0)
        {
            if (string.IsNullOrWhiteSpace(slotKey) || string.IsNullOrWhiteSpace(modItemKey)) return;
            _apiBindings[slotKey.Trim().ToUpperInvariant()] = new SlotBinding
            {
                ItemKeyOrName = modItemKey.Trim(),
                RuntimeItemIdOverride = -1,
                CountOverride = countOverride > 0 ? countOverride : 0
            };
            _bindingVersion++;
        }

        public static void RegisterUpgradeMaterialById(string slotKey, int runtimeItemId, int countOverride = 0)
        {
            if (string.IsNullOrWhiteSpace(slotKey) || runtimeItemId < 0) return;
            _apiBindings[slotKey.Trim().ToUpperInvariant()] = new SlotBinding
            {
                ItemKeyOrName = "",
                RuntimeItemIdOverride = runtimeItemId,
                CountOverride = countOverride > 0 ? countOverride : 0
            };
            _bindingVersion++;
        }

        public static void RegisterTierRecipe(int targetTier, string[] modItemKeys, int[] counts = null)
        {
            if (targetTier < 2 || targetTier > 5 || modItemKeys == null) return;
            int n = Math.Min(4, modItemKeys.Length);
            for (int i = 0; i < n; i++)
            {
                if (string.IsNullOrWhiteSpace(modItemKeys[i])) continue;
                int cnt = (counts != null && i < counts.Length && counts[i] > 0) ? counts[i] : 0;
                RegisterUpgradeMaterial($"TIER{targetTier}_SLOT{i + 1}", modItemKeys[i], cnt);
            }
        }

        public static void ClearBindings()
        {
            _apiBindings.Clear();
            _bindingVersion++;
        }

        internal static void ReplaceConfigBindings(Dictionary<string, SlotBinding> nextCfg)
        {
            _cfgBindings.Clear();
            if (nextCfg != null)
            {
                foreach (var kv in nextCfg) _cfgBindings[kv.Key] = kv.Value;
            }
            _bindingVersion++;
        }

        internal static bool TryGetApiBinding(string slotKey, out SlotBinding binding)
        {
            if (!string.IsNullOrEmpty(slotKey) && _apiBindings.TryGetValue(slotKey, out binding))
                return true;
            binding = default(SlotBinding);
            return false;
        }

        internal static bool TryGetCfgBinding(string slotKey, out SlotBinding binding)
        {
            if (!string.IsNullOrEmpty(slotKey) && _cfgBindings.TryGetValue(slotKey, out binding))
                return true;
            binding = default(SlotBinding);
            return false;
        }
    }

    public static partial class AETerminalPatches
    {
        // ==========================================
        // 终端联动重型无人机双模式空投系统 · Harmony 补丁
        // ==========================================

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.TryReleaseActiveSkill))]
        [HarmonyPrefix]
        public static bool OnTryReleaseActiveSkillPrefix(HumanCharacterController __instance)
        {
            try
            {
                if (AETerminalManager.Instance == null || __instance == null) return true;
                var cd = __instance.characterData;
                var eq = cd != null ? cd.characterEquipmentData : null;
                var spec = eq != null ? eq.specialEquipmentItemData : null;
                if (spec != null && spec.itemId == AETerminalManager.Instance.AirdropCallerItemId && AETerminalManager.Instance.AirdropCallerItemId != 0)
                {
                    AETerminalManager.Instance.OnAirdropActiveSkillPressed();
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(Shortcut_ActiveSkillUI), nameof(Shortcut_ActiveSkillUI.OnButtonClick))]
        [HarmonyPrefix]
        public static bool OnActiveSkillButtonClickPrefix()
        {
            try
            {
                if (AETerminalManager.Instance == null) return true;
                if (AETerminalManager.Instance.IsPlayerEquippingAirdropCaller())
                {
                    AETerminalManager.Instance.OnAirdropActiveSkillPressed();
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(Shortcut_ActiveSkillUI), nameof(Shortcut_ActiveSkillUI.Refresh))]
        [HarmonyPostfix]
        public static void OnActiveSkillUIRefreshPostfix(Shortcut_ActiveSkillUI __instance)
        {
            try
            {
                if (AETerminalManager.Instance != null && __instance != null)
                {
                    AETerminalManager.Instance.RefreshAirdropActiveSkillSlotUI(__instance);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(Shortcut_ActiveSkillUI), nameof(Shortcut_ActiveSkillUI.OnHover))]
        [HarmonyPostfix]
        public static void OnActiveSkillUIHoverPostfix(Shortcut_ActiveSkillUI __instance, bool __0)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__0 && __instance != null && mgr != null && mgr.IsPlayerEquippingAirdropCaller())
                {
                    mgr.ShowAirdropActiveSkillHoverTooltip(__instance);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipSpecialEquipment))]
        [HarmonyPrefix]
        public static bool OnEquipSpecialEquipmentPrefix(HumanCharacterController __instance, InventoryData __0, ItemData __1, bool __2, ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance != null && __1 != null && mgr != null &&
                    mgr.AirdropCallerItemId != 0 && __1.itemId == mgr.AirdropCallerItemId)
                {
                    __result = mgr.TryHandleEquipAirdropCaller(__instance, __0, __1, __2);
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipSpecialEquipment))]
        [HarmonyPostfix]
        public static void OnEquipSpecialEquipmentPostfix()
        {
            try
            {
                var ui = Shortcut_ActiveSkillUI.instance;
                if (ui != null) ui.Refresh();
            }
            catch { }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.UnEquipEquipment), new Type[] { typeof(ItemData), typeof(bool) })]
        [HarmonyPostfix]
        public static void OnUnEquipEquipmentPostfix()
        {
            try
            {
                var ui = Shortcut_ActiveSkillUI.instance;
                if (ui != null) ui.Refresh();
            }
            catch { }
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseDown_Leven))]
        [HarmonyPrefix]
        public static bool OnBeaconSuppressMouseDownPrefix(HumanCharacterController __instance, int __0)
        {
            try
            {
                if (__0 == 0 && AETerminalManager.Instance != null && AETerminalManager.Instance.IsBeaconSuppressingPlayerAttack(__instance))
                    return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseHold_Leven))]
        [HarmonyPrefix]
        public static bool OnBeaconSuppressMouseHoldPrefix(HumanCharacterController __instance, int __0)
        {
            try
            {
                if (__0 == 0 && AETerminalManager.Instance != null && AETerminalManager.Instance.IsBeaconSuppressingPlayerAttack(__instance))
                    return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.HasRangedFireIntent))]
        [HarmonyPrefix]
        public static bool OnBeaconSuppressHasRangedFireIntentPrefix(HumanCharacterController __instance, ref bool __result)
        {
            try
            {
                if (AETerminalManager.Instance != null && AETerminalManager.Instance.IsBeaconSuppressingPlayerAttack(__instance))
                {
                    __result = false;
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.Fire))]
        [HarmonyPrefix]
        public static bool OnBeaconSuppressFirePrefix(HumanCharacterController __instance)
        {
            try
            {
                if (AETerminalManager.Instance != null && AETerminalManager.Instance.IsBeaconSuppressingPlayerAttack(__instance))
                    return false;
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(CharacterEquipmentPanel), nameof(CharacterEquipmentPanel.GetEquipRoute))]
        [HarmonyPostfix]
        public static void OnGetEquipRoutePostfix(EquipmentSlotCategory __1, ItemData __2, ref CharacterEquipmentPanel.EquipRoute __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__result == CharacterEquipmentPanel.EquipRoute.None &&
                    __1 == EquipmentSlotCategory.OtherEquipment &&
                    __2 != null && mgr != null && mgr.AirdropCallerItemId != 0 &&
                    __2.itemId == mgr.AirdropCallerItemId)
                {
                    __result = CharacterEquipmentPanel.EquipRoute.SpecialEquipment;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.IsEquippedOnRightClick))]
        [HarmonyPostfix]
        public static void OnIsEquippedOnRightClickPostfix(ItemAttr __0, ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (!__result && __0 != null && mgr != null && mgr.AirdropCallerItemId != 0 && __0.itemId == mgr.AirdropCallerItemId)
                    __result = true;
            }
            catch { }
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnRightMouseButtonDoubleClick))]
        [HarmonyPrefix]
        public static bool OnBasicItemUIRightDoubleClickPrefix(BasicItemUI __instance, ref bool __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null && mgr.IsAirdropTerminalSessionActive)
                {
                    __result = true;
                    return false;
                }
                if (__instance != null && __instance.itemdata != null &&
                    mgr != null && mgr.AirdropCallerItemId != 0 &&
                    __instance.itemdata.itemId == mgr.AirdropCallerItemId)
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p != null && p.characterData != null &&
                        EquipmentUI_New.FindOwnerInventoryData(p.characterData, __instance.itemdata) != null)
                    {
                        __instance.EquipSpecialEquipment();
                        __result = true;
                        return false;
                    }
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByIdPostfix(int __0, ref Sprite __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__0 != 0 && mgr != null && __0 == mgr.AirdropCallerItemId)
                {
                    var sp = mgr.GetAirdropCallerIconSprite();
                    if (sp != null) __result = sp;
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
                var mgr = AETerminalManager.Instance;
                if (__0 != null && __0.itemId != 0 && mgr != null && __0.itemId == mgr.AirdropCallerItemId)
                {
                    var sp = mgr.GetAirdropCallerIconSprite();
                    if (sp != null) __result = sp;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), "get_ItemName", new Type[0])]
        [HarmonyPostfix]
        public static void OnItemAttrGetNamePostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                if (__instance != null && AETerminalManager.Instance != null &&
                    AETerminalManager.Instance.AirdropCallerItemId != 0 &&
                    __instance.itemId == AETerminalManager.Instance.AirdropCallerItemId)
                {
                    __result = AETerminalManager.GetLocalizedAirdropCallerName();
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), "get_ItemDescription", new Type[0])]
        [HarmonyPostfix]
        public static void OnItemAttrGetItemDescriptionPropPostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                if (__instance != null && AETerminalManager.Instance != null &&
                    AETerminalManager.Instance.AirdropCallerItemId != 0 &&
                    __instance.itemId == AETerminalManager.Instance.AirdropCallerItemId)
                {
                    __result = AETerminalManager.Instance.GetLocalizedAirdropCallerPlainDescription();
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[0])]
        [HarmonyPostfix]
        public static void OnItemAttrGetDescriptionPostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                if (__instance != null && AETerminalManager.Instance != null &&
                    AETerminalManager.Instance.AirdropCallerItemId != 0 &&
                    __instance.itemId == AETerminalManager.Instance.AirdropCallerItemId)
                {
                    string tip = AETerminalManager.Instance.GetLocalizedAirdropCallerTooltipDescription();
                    if (string.IsNullOrEmpty(__result))
                    {
                        __result = tip;
                    }
                    else if (!__result.Contains("空投") && __result.IndexOf("airdrop", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        __result = __result + "\n\n" + tip;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[] { typeof(string) })]
        [HarmonyPostfix]
        public static void OnItemAttrGetDescriptionOverNamePostfix(ItemAttr __instance, ref string __result)
        {
            try
            {
                if (__instance != null && AETerminalManager.Instance != null &&
                    AETerminalManager.Instance.AirdropCallerItemId != 0 &&
                    __instance.itemId == AETerminalManager.Instance.AirdropCallerItemId)
                {
                    string tip = AETerminalManager.Instance.GetLocalizedAirdropCallerTooltipDescription();
                    if (string.IsNullOrEmpty(__result))
                    {
                        __result = tip;
                    }
                    else if (!__result.Contains("空投") && __result.IndexOf("airdrop", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        __result = __result + "\n\n" + tip;
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemDetailString))]
        [HarmonyPostfix]
        public static void OnItemDataGetItemDetailStringPostfix(ItemData __instance, ref string __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (__instance == null || mgr == null || mgr.AirdropCallerItemId == 0 ||
                    __instance.itemId != mgr.AirdropCallerItemId)
                    return;

                string plain = mgr.GetLocalizedAirdropCallerPlainDescription();
                string bindLine = mgr.GetLocalizedAirdropCallerBindBadgeLine();
                if (string.IsNullOrEmpty(__result))
                {
                    __result = plain + bindLine;
                    return;
                }

                if (!__result.Contains("远程空投") && !__result.Contains("遠程空投") &&
                    __result.IndexOf("remote airdrop", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    int idx = __result.IndexOf("\n物品特性", StringComparison.Ordinal);
                    if (idx < 0) idx = __result.IndexOf("\nItem Feature", StringComparison.Ordinal);
                    if (idx < 0) idx = __result.IndexOf("\nItem Trait", StringComparison.Ordinal);
                    if (idx >= 0)
                        __result = __result.Substring(0, idx) + "\n" + plain + "\n" + __result.Substring(idx);
                    else
                        __result = __result + "\n\n" + plain;
                }

                if (!__result.Contains("[已绑定基地终端]") && !__result.Contains("[已綁定基地終端]") &&
                    !__result.Contains("[Linked Base]") && !__result.Contains("[未绑定]") &&
                    !__result.Contains("[未綁定]") && !__result.Contains("[Unbound]"))
                {
                    string cleanBind = (bindLine ?? "").TrimStart('\r', '\n');
                    if (!string.IsNullOrEmpty(cleanBind))
                        __result = __result + "\n\n" + cleanBind;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.GetButtonDown))]
        [HarmonyPrefix]
        public static bool OnCharacterInputGetButtonDownPrefix(string __0, ref bool __result)
        {
            try
            {
                if (AETerminalManager.Instance != null && AETerminalManager.Instance.ShouldSuppressCharacterActionInput(__0))
                {
                    __result = false;
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.GetButton))]
        [HarmonyPrefix]
        public static bool OnCharacterInputGetButtonPrefix(string __0, ref bool __result)
        {
            try
            {
                if (AETerminalManager.Instance != null && AETerminalManager.Instance.ShouldSuppressCharacterActionInput(__0))
                {
                    __result = false;
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]
        [HarmonyPrefix]
        public static bool OnCharacterInputTryClosePanelsPrefix(ref bool __result)
        {
            try
            {
                if (AETerminalManager.Instance != null && AETerminalManager.Instance.TryHandleEscapeOnAirdrop())
                {
                    __result = true;
                    return false;
                }
            }
            catch { }
            return true;
        }

        // 11. 联机掉线/切房/重载物品库防“Mod 缺失”零延迟重注入与旧损坏存档自愈
        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.Init))]
        [HarmonyPostfix]
        public static void OnItemManagerInitReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.ReloadItemRegistry))]
        [HarmonyPostfix]
        public static void OnReloadItemRegistryReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.InitTerrainObjectAttrs))]
        [HarmonyPostfix]
        public static void OnInitTerrainObjectAttrsReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(ModLoader), nameof(ModLoader.LoadAll))]
        [HarmonyPostfix]
        public static void OnModLoaderLoadAllReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(ModLoader), nameof(ModLoader.LoadFromOverride))]
        [HarmonyPostfix]
        public static void OnModLoaderLoadOverrideReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(NetModSession), nameof(NetModSession.RestoreLocalModsCore))]
        [HarmonyPostfix]
        public static void OnNetModRestoreLocalReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(NetModSession), nameof(NetModSession.ApplyOverlay))]
        [HarmonyPostfix]
        public static void OnNetModApplyOverlayReinjectPostfix()
        {
            try { AETerminalManager.Instance?.ReinjectAllModContentAfterReset(); } catch { }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.FindItemAttrById), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnFindItemAttrByIdFallbackPostfix(int __0, ref ItemAttr __result)
        {
            if (__result != null || __0 == 0) return;
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureCallerRuntimeIdsComputed();
                if (__0 == mgr.AirdropCallerItemId)
                {
                    mgr.EnsureAirdropContentInjectedImmediate();
                    if (mgr.AeAirdropCallerAttr != null)
                        __result = mgr.AeAirdropCallerAttr;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(NetCharacterSave), nameof(NetCharacterSave.RemapModItems))]
        [HarmonyPrefix]
        public static void OnNetCharacterRemapModItemsPrefix(CharacterData __0, Il2CppSystem.Collections.Generic.List<ProfileModIdEntry> __1)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureCallerRuntimeIdsComputed();
                mgr.EnsureAirdropContentInjectedImmediate();
                if (__1 != null && mgr.AirdropCallerItemId != 0)
                {
                    for (int i = 0; i < __1.Count; i++)
                    {
                        var e = __1[i];
                        if (e != null && (e.runtimeId == mgr.AirdropCallerItemId || (mgr.LegacyBrokenCallerItemId != 0 && e.runtimeId == mgr.LegacyBrokenCallerItemId)) &&
                            string.Equals(e.modGuid, AETerminalPlugin.MOD_GUID, StringComparison.Ordinal))
                        {
                            e.modGuid = AETerminalManager.AIRDROP_CALLER_MOD_KEY;
                        }
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(NetCharacterSave), nameof(NetCharacterSave.RemapModItems))]
        [HarmonyPostfix]
        public static void OnNetCharacterRemapModItemsPostfix(CharacterData __0)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureAirdropContentInjectedImmediate();
                mgr.RepairLegacyBrokenCallerItemsInCharacter(__0);
            }
            catch { }
        }

        [HarmonyPatch(typeof(NetCharacterSave), nameof(NetCharacterSave.LoadOrCreateJoinCharacter))]
        [HarmonyPrefix]
        public static void OnLoadOrCreateJoinCharacterPrefix()
        {
            try { AETerminalManager.Instance?.EnsureAirdropContentInjectedImmediate(); } catch { }
        }

        [HarmonyPatch(typeof(NetCharacterSave), nameof(NetCharacterSave.LoadOrCreateJoinCharacter))]
        [HarmonyPostfix]
        public static void OnLoadOrCreateJoinCharacterPostfix(CharacterData __result)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureAirdropContentInjectedImmediate();
                mgr.RepairLegacyBrokenCallerItemsInCharacter(__result);
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.DetectMissingModForCharacter))]
        [HarmonyPrefix]
        public static void OnDetectMissingModForCharacterPrefix(CharacterData __0)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr == null) return;
                mgr.EnsureAirdropContentInjectedImmediate();
                mgr.RepairLegacyBrokenCallerItemsInCharacter(__0);
            }
            catch { }
        }
    }

    public partial class AETerminalManager
    {
        public const int CUSTOM_AIRDROP_PAD_ATTR_ID = 889528;
        internal const string AIRDROP_CALLER_MOD_KEY = "aeterm.airdrop.caller.v1";

        private const string PROP_AE_TERM_KEY = "AE_TERM_KEY";
        private const string PROP_AE_TERM_X = "AE_TERM_X";
        private const string PROP_AE_TERM_Y = "AE_TERM_Y";
        private const string PROP_AE_TERM_Z = "AE_TERM_Z";
        private const string PROP_AE_PAD_KEY = "AE_PAD_KEY";
        private const string PROP_AE_GAME_ID = "AE_GAME_ID";
        private const string PROP_AE_MAP_ID = "AE_MAP_ID";
        private const string PROP_AE_WORLD_LABEL = "AE_WORLD_LABEL";
        private const string REMOTE_HOST_GAME_ID = "REMOTE_HOST";
        private const int MAX_SAVED_HOME_BASES = 8;

        private const int SUPPLY_SLOT_COUNT = 16;
        private const int SUPPLY_GRID_COLS = 4;
        private const int TACTICAL_CORNER_COUNT = 4;
        private const float MAX_BEACON_THROW_DIST = 18.0f;

        private enum AirdropMode
        {
            Supply = 0,
            Tactical = 1,
            MechLift = 2
        }

        private enum AirdropStage
        {
            Idle = 0,
            Armed = 1,
            BeaconThrowing = 2,
            BeaconWaiting = 3,
            DroneApproaching = 4,
            Mode1PodLanded = 5,
            Mode1Returning = 6,
            Mode2Warning = 7,
            Mode2PostThrowWait = 8,
            DroneDeparting = 9,
            Mode3WinchLowering = 10
        }

        public class AirdropTerminalItemGroup
        {
            public int ItemId;
            public string Name;
            public ItemAttr Attr;
            public ItemData SampleCopy;
            public int TotalCount;
            public int CategoryIdx;
            public bool IsThrowable;
            public bool IsTurret;
            public bool IsBattery;
            public bool IsCompatibleAmmo;
            public int TurretAmmoCap;
        }

        public class AirdropStagedSlot
        {
            public int ItemId = -1;
            public string Name;
            public ItemAttr Attr;
            public ItemData SampleCopy;
            public int Count;
            public bool IsValid { get { return ItemId >= 0 && Count > 0; } }
            public void Clear()
            {
                ItemId = -1;
                Name = null;
                Attr = null;
                SampleCopy = null;
                Count = 0;
            }
        }

        private class AirdropHomeBaseRecord
        {
            public string GameId;
            public string MapId;
            public string WorldLabel;
            public string TerminalKey;
            public string PadKey;
            public Vector2 TerminalPos;
            public int TerminalZ;
            public long UpdatedTicks;
        }

        private class ExternalDiskChunkHandle
        {
            public ChunkData Cd;
            public string PrimaryPath;
            public string MirrorPath;
            public bool Dirty;
        }

        private class AirdropRemoteContainerTarget
        {
            public string Key;
            public InventoryData Inv;
            public TerrainObject LiveTerrainObj;
            public TerrainObjectData UnloadedTod;
            public BasicVehicle LiveVehicle;
            public VehicleData UnloadedVehicle;
            public ChunkData UnloadedChunk;
            public ExternalDiskChunkHandle ExternalDiskHandle;
            public bool IsFridge;
            public bool IsPoweredFridge;
            public bool IsVehicle;
            public bool IsLiveCoopHost;
            public Vector2 WorldPos;
            public float PendingColdCredit;
            public float ColdCreditNow;
            public bool ColdCreditSettledInPlace;
        }

        private struct PerishableWithdrawCandidate
        {
            public AirdropRemoteContainerTarget Tgt;
            public ItemData Item;
            public float EffScore;
            public int Order;
        }

        private class AirdropSmokePuff
        {
            public GameObject Go;
            public SpriteRenderer Sr;
            public Vector2 BasePos;
            public Vector2 DriftVel;
            public float Age;
            public float Lifetime;
            public float StartScale;
            public float EndScale;
            public Color BaseColor;
        }

        public TerrainObjectAttr AeAirdropPadAttr { get; private set; }
        public ItemAttr AeAirdropCallerAttr { get; private set; }
        public int AirdropCallerItemId { get; private set; }
        public int LegacyBrokenCallerItemId { get; private set; }
        public bool IsAirdropWindowOpen { [HideFromIl2Cpp] get { return _airdropWindowOpen; } }

        [ThreadStatic]
        private static bool s_inAirdropReinjectGuard;
        private bool _airdropContentInjected = false;
        private bool _airdropWindowOpen = false;
        private Rect _airdropWindowRect = new Rect(0, 0, 960f, 640f);
        private int _podReturnHeaderBtnFrame = -10;
        private Rect _podReturnHeaderBtnRect = new Rect(0, 0, 0, 0);
        private List<TerrainObject> _airdropPadRegistry = new List<TerrainObject>();

        // Visual & Sprite Caches (pinned for IL2CPP GC safety)
        private Sprite _airdropPadSprite = null;
        private Sprite _airdropPadBlueprintSprite = null;
        private Sprite _airdropCallerSprite = null;
        private Sprite _beaconBallSprite = null;
        private Sprite _beaconBallSupplySprite = null;
        private Sprite _beaconBallTacticalSprite = null;
        private Sprite _skyBeamSprite = null;
        private Sprite _heavyDroneSprite = null;
        private Sprite _heavyDroneSpriteAlt = null;
        private Sprite _heavyDroneShadowSprite = null;
        private Sprite _supplyPodSprite = null;
        private Sprite _smokePuffSprite = null;
        private Sprite _warningRingSprite = null;
        private Sprite _blastFillUnitSprite = null;
        private Sprite _blastReticleSprite = null;
        private readonly List<UnityEngine.Object> _pinnedAirdropAssets = new List<UnityEngine.Object>();
        private readonly Dictionary<int, Texture2D> _airdropIconTexCache = new Dictionary<int, Texture2D>();
        private readonly Dictionary<int, GUIStyle> _airdropIconStyleCache = new Dictionary<int, GUIStyle>();
        private readonly Dictionary<int, Vector2> _airdropIconAspectCache = new Dictionary<int, Vector2>();
        private Texture2D _texSlotBg = null;
        private Texture2D _texSlotEmpty = null;
        private Texture2D _texSlotSelected = null;
        private Texture2D _texBadgeRed = null;
        private Texture2D _texBadgeGreen = null;
        private GUIStyle _slotBgStyle = null;
        private GUIStyle _slotEmptyStyle = null;
        private GUIStyle _slotSelStyle = null;
        private GUIStyle _hudBadgeStyle = null;
        private GUIStyle _tinyRightStyle = null;

        // Bound Terminal & Pad Registry State
        private bool _hasBoundTerminal = false;
        private string _boundTerminalKey = "";
        private string _boundPadKey = "";
        private string _boundGameId = "";
        private string _boundMapId = "";
        private string _boundWorldLabel = "";
        private Vector2 _boundTerminalPos = Vector2.zero;
        private Vector2 _boundPadPos = Vector2.zero;
        private int _boundTerminalZ = 0;
        private readonly List<AirdropHomeBaseRecord> _savedHomeBases = new List<AirdropHomeBaseRecord>();
        private float _lastAutoBaseScanTime = -10f;

        // Mission Escrow Origin Identity (ensures cross-save recovery returns items strictly to the right save & map)
        private bool _hasEscrowOrigin = false;
        private string _escrowGameId = "";
        private string _escrowMapId = "";
        private string _escrowTermKey = "";
        private Vector2 _escrowTermPos = Vector2.zero;
        private int _escrowTermZ = 0;

        // 客机全图无视距离远程调用房主基地空投代理（AD_QRY / AD_TAKE / AD_RET / AD_UPG 分片异步协议）
        private sealed class PendingAirdropChunkBuf
        {
            public int Total;
            public string[] Chunks;
            public int ReceivedCount;
            public float CreatedAt;
        }

        private bool _usingRemoteHostAirdropProxy = false;
        private int _remoteHostAirdropBoxCount = 0;
        private float _remoteHostCacheReceivedTime = -100f;
        private Vector2 _remoteHostCachePos = Vector2.zero;
        private int _remoteHostCacheZ = 0;
        private string _remoteHostCacheMapId = "";
        private readonly Dictionary<int, int> _remoteHostCacheCounts = new Dictionary<int, int>();
        private readonly Dictionary<string, string> _hostRemoteResolvedMapCache = new Dictionary<string, string>();

        private string _pendingRemoteQryId = "";
        private float _pendingRemoteQrySentAt = 0f;

        private string _pendingRemoteTakeId = "";
        private float _pendingRemoteTakeSentAt = 0f;
        private Vector2 _pendingRemoteTakeTargetPos = Vector2.zero;
        private Vector2 _pendingRemoteTakePlayerPos = Vector2.zero;
        private AirdropMode _pendingRemoteTakeMode = AirdropMode.Supply;

        private string _pendingRemoteRetId = "";
        private float _pendingRemoteRetSentAt = 0f;
        private List<ItemData> _pendingRemoteRetItems = null;
        private Vector2 _pendingRemoteRetDropPos = Vector2.zero;

        private string _pendingRemoteUpgId = "";
        private float _pendingRemoteUpgSentAt = 0f;
        private bool _pendingRemoteUpgIsTactical = false;
        private int _pendingRemoteUpgTargetTier = 1;
        private readonly Dictionary<int, int> _pendingRemoteUpgCarriedReqs = new Dictionary<int, int>();

        private readonly Queue<string> _outgoingAirdropNetQueue = new Queue<string>();
        private float _nextAirdropSendAt = -10f;
        private readonly Dictionary<string, PendingAirdropChunkBuf> _incomingAirdropNetParts = new Dictionary<string, PendingAirdropChunkBuf>();
        private int _airdropRemoteSeq = 0;

        // Mode 3 Titan Mech Multiplayer Query / Escrow / Spectator Visual State
        private readonly List<AirdropMechCandidate> _remoteHostMechCandidates = new List<AirdropMechCandidate>();
        private float _remoteHostMechCacheTime = -100f;
        private string _pendingRemoteMechQryId = "";
        private float _pendingRemoteMechQrySentAt = 0f;

        private string _pendingRemoteMechCallId = "";
        private float _pendingRemoteMechCallSentAt = 0f;
        private Vector2 _pendingRemoteMechCallPlayerPos = Vector2.zero;
        private Vector2 _pendingRemoteMechCallTargetPos = Vector2.zero;
        private AirdropMechCandidate _pendingRemoteMechCallCand = null;
        private string _clientActiveMechCallId = "";

        private sealed class HostEscrowMechRecord
        {
            public string CallId;
            public string LockKey;
            public int SourceKind;
            public int TargetNetId;
            public int LiveInstanceId;
            public string InvId;
            public float Hp;
            public float Fuel;
            public Vector2 DropPos;
            public int DropZ;
            public float ExpiresAt;
        }

        private readonly Dictionary<string, HostEscrowMechRecord> _hostMechEscrows = new Dictionary<string, HostEscrowMechRecord>(StringComparer.Ordinal);
        private readonly HashSet<string> _hostLockedMechKeys = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<string, (string PrimaryPath, string MirrorPath)> _hostExtMechPathsByKey = new Dictionary<string, (string, string)>(StringComparer.Ordinal);

        private sealed class RemoteMechLiftVisual
        {
            public string CallTag;
            public GameObject RootGo;
            public Drone3DRigInstance Rig1;
            public Drone3DRigInstance Rig2;
            public SpriteRenderer Shadow1;
            public SpriteRenderer Shadow2;
            public GameObject SlungGo;
            public readonly LineRenderer[] Cables = new LineRenderer[4];
            public Vector2 StartPos;
            public Vector2 HoverPos;
            public Vector2 ExitPos;
            public Vector2 PrevPos;
            public Vector2 Heading2D;
            public float ApproachDur;
            public float DropDur;
            public float DepartDur;
            public float Elapsed;
            public int Phase; // 0=Approaching, 1=FreefallDrop, 2=Departing
            public float SlungLocalY;
            public float RotorDeg;
            public float RadarDeg;
            public float TrailNextAt;
        }

        private readonly List<RemoteMechLiftVisual> _remoteMechLiftVisuals = new List<RemoteMechLiftVisual>();

        private sealed class LandedSupplyPodInstance
        {
            public GameObject RootGo;
            public SpriteRenderer FallbackBodySr;
            public SpriteRenderer ShadowSr;
            public SpriteRenderer TopLampGlowSr;
            public Drone3DRigInstance Rig3D;
            public InventoryData Inventory;
            public Vector2 WorldPos;
            public bool ReturnExpired;
            public InteractObjectData InteractObjData;
            public InteractData OpenInteractData;
            public InteractData ReturnInteractData;
            public InteractManager.InteractDelegate OpenAction;
            public InteractManager.InteractDelegate ReturnAction;
            public bool HasOrigin;
            public string OriginGameId;
            public string OriginMapId;
            public string OriginTermKey;
            public Vector2 OriginTermPos;
            public int OriginTermZ;
        }

        // Landed Supply Pods (multi-pod list: cooldown completion automatically turns unreturned pods Red & loot-only)
        private readonly List<LandedSupplyPodInstance> _landedSupplyPods = new List<LandedSupplyPodInstance>();
        private LandedSupplyPodInstance _returningPod = null;

        // Pad Interaction & Telemetry Cables
        private sealed class ParkedPadDroneVisual
        {
            public GameObject RootGo;
            public SpriteRenderer BodySr;
            public SpriteRenderer ShadowSr;
            public Drone3DRigInstance Rig3D;
            public float RotorDeg;
            public bool PoseRenderedOnce;
        }

        private readonly HashSet<IntPtr> _padVisualAppliedPtrs = new HashSet<IntPtr>();
        private readonly Dictionary<IntPtr, int> _padInteractLangByPtr = new Dictionary<IntPtr, int>();
        private readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _padBindActionsByPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _padDismantleActionsByPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private readonly Dictionary<IntPtr, LineRenderer> _padWireByPtr = new Dictionary<IntPtr, LineRenderer>();
        private readonly Dictionary<IntPtr, ParkedPadDroneVisual> _padDroneByPtr = new Dictionary<IntPtr, ParkedPadDroneVisual>();
        private float _lastPadVisualRefreshTime = -10f;
        private float _lastUnlockSyncTime = -10f;

        // Dual-Mode Independent Cooldown State (per-save & per-coop-room independent)
        // Mode 1 (Supply): 6 / 7 / 8 / 10 min (default 6 min)
        // Mode 2 (Tactical Strike): 2 / 3 / 4 / 5 min (default 3 min)
        private int _airdropSupplyCooldownMinutes = 6;
        private int _airdropTacticalCooldownMinutes = 3;
        private int _airdropMechCooldownMinutes = 4;
        private float _airdropSupplyCooldownRemaining = 0f;
        private float _airdropTacticalCooldownRemaining = 0f;
        private float _airdropMechCooldownRemaining = 0f;
        private float _lastCooldownSaveTime = -10f;
        private int _lastHudCooldownSec = -1;
        private bool _lastHudArmedState = false;
        private readonly Dictionary<string, float> _airdropCooldownBySaveKey = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _airdropTacticalCooldownBySaveKey = new Dictionary<string, float>(StringComparer.Ordinal);
        private readonly Dictionary<string, float> _airdropMechCooldownBySaveKey = new Dictionary<string, float>(StringComparer.Ordinal);
        private string _activeCooldownSaveKey = "";
        private IntPtr _lastCooldownGameDataPtr = IntPtr.Zero;
        private bool _lastCooldownWasClient = false;

        // Progressive Pod Capacity Tiers (Per-Save: Lv.1 2x2 -> Lv.2 2x3 -> Lv.3 3x3 -> Lv.4 3x4 -> Lv.5 4x4, capped at 10x8 = 80 pod cells)
        private const int MAX_POD_TIER = 5;
        private const int POD_INV_COLS = 10;
        private const int POD_INV_ROWS = 8;
        private const int POD_INV_TOTAL_CELLS = 80;
        private static readonly int[] POD_TIER_COLS = new int[] { 2, 3, 3, 4, 4 };
        private static readonly int[] POD_TIER_ROWS = new int[] { 2, 2, 3, 3, 4 };
        private readonly Dictionary<string, int> _airdropPodTierBySaveKey = new Dictionary<string, int>(StringComparer.Ordinal);

        // Progressive Mode 2 Tactical Engine Speed Tiers (Per-Save: Lv.1 20s max -> Lv.5 ~5.0s anywhere)
        private const int MAX_TACTICAL_TIER = 5;
        private static readonly float[] TACTICAL_TIER_MAX_ETA = new float[] { 20.0f, 15.0f, 11.0f, 7.5f, 5.0f };
        private static readonly float[] TACTICAL_TIER_CROSS_ISLAND_ETA = new float[] { 20.0f, 15.0f, 11.0f, 7.5f, 5.0f };
        private static readonly float[] TACTICAL_TIER_CROSS_SAVE_ETA = new float[] { 18.0f, 14.0f, 10.0f, 7.5f, 5.0f };
        private static readonly float[] TACTICAL_TIER_SPEED_MPS = new float[] { 45.0f, 65.0f, 95.0f, 160.0f, 99999.0f };
        private readonly Dictionary<string, int> _airdropTacticalTierBySaveKey = new Dictionary<string, int>(StringComparer.Ordinal);
        private int _tacticalPresetMode = 0; // 0=手雷, 1=炸弹, 2=医疗弹, 3=自定义混搭
        private readonly int[] _tacticalCustomCornerItemIds = new int[] { -1, -1, -1, -1 };

        private struct PodUpgradeIngredientSpec
        {
            public string SlotKey;
            public string CustomItemKey;
            public string[] ModItemKeys;
            public int ModCount;
            public string[] CnKeywords;
            public string[] EnKeywords;
            public int FallbackIndex; // 0=Metal, 1=Wire, 2=Elec, 3=Battery
            public int Count;
        }

        private struct ResolvedPodUpgradeIngredient
        {
            public int ItemId;
            public string Name;
            public int RequiredCount;
            public bool IsModdedMaterial;
        }

        // 双层材料升级配方表：优先识别外部模组/Cfg自定义材料 (SlotKey / ModItemKeys / AETerminalMaterialBridge)，缺失时自动无缝回退原版占位材料
        private static readonly PodUpgradeIngredientSpec[][] POD_UPGRADE_PLACEHOLDER_RECIPES = new PodUpgradeIngredientSpec[][]
        {
            // Lv.1 (2x2) -> Lv.2 (2x3)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TIER2_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_monster_chitin", "tbk_monster_chitin", "xiyue_chitin_plate" }, ModCount = 6, CnKeywords = new string[] { "废金属", "金属废料", "废铁", "铁块", "铁锭", "铁板", "钉子" }, EnKeywords = new string[] { "Scrap Metal", "Metal Scrap", "Iron Ingot", "Metal Plate" }, FallbackIndex = 0, Count = 20 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER2_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_mutant_tendon", "tbk_mutant_tendon", "xiyue_sinew_fiber" }, ModCount = 6, CnKeywords = new string[] { "铁丝", "电线", "铜线", "导线", "线缆" }, EnKeywords = new string[] { "Iron Wire", "Electric Wire", "Copper Wire", "Wire", "Cable" }, FallbackIndex = 1, Count = 16 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER2_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t1", "tbk_bio_core_t1", "xiyue_monster_core_t1" }, ModCount = 3, CnKeywords = new string[] { "电子零件", "电子元件", "电路板", "集成电路", "芯片" }, EnKeywords = new string[] { "Electronic Part", "Electronic", "Circuit", "Chip" }, FallbackIndex = 2, Count = 8 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER2_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_alloy_shard", "tbk_alloy_shard", "xiyue_reinforced_scrap" }, ModCount = 4, CnKeywords = new string[] { "木板", "木材", "塑料", "塑胶", "布料", "橡胶" }, EnKeywords = new string[] { "Plank", "Wood", "Plastic", "Cloth", "Rubber" }, FallbackIndex = 0, Count = 14 }
            },
            // Lv.2 (2x3) -> Lv.3 (3x3)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TIER3_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_heavy_carapace", "tbk_heavy_carapace", "xiyue_armored_shell" }, ModCount = 10, CnKeywords = new string[] { "钢锭", "钢块", "钢板", "金属板", "铁锭", "铁块", "废金属" }, EnKeywords = new string[] { "Steel", "Metal Plate", "Iron Ingot" }, FallbackIndex = 0, Count = 32 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER3_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_energy_gland", "tbk_energy_gland", "xiyue_mutant_organ" }, ModCount = 8, CnKeywords = new string[] { "齿轮", "弹簧", "机械零件", "金属零件", "螺丝", "螺母", "零件" }, EnKeywords = new string[] { "Gear", "Spring", "Mechanical", "Screw", "Part" }, FallbackIndex = 0, Count = 18 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER3_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t2", "tbk_bio_core_t2", "xiyue_monster_core_t2" }, ModCount = 5, CnKeywords = new string[] { "电子零件", "电子元件", "电路板", "芯片" }, EnKeywords = new string[] { "Electronic", "Circuit", "Chip" }, FallbackIndex = 2, Count = 14 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER3_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_refined_crystal", "tbk_refined_crystal", "xiyue_unstable_core" }, ModCount = 6, CnKeywords = new string[] { "电池", "蓄电池", "火药" }, EnKeywords = new string[] { "Battery", "Cell", "Gunpowder" }, FallbackIndex = 3, Count = 8 }
            },
            // Lv.3 (3x3) -> Lv.4 (3x4)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TIER4_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_tyrant_plate", "tbk_tyrant_plate", "xiyue_titan_armor" }, ModCount = 14, CnKeywords = new string[] { "钢锭", "钢块", "钢板", "金属板", "铁锭", "废金属" }, EnKeywords = new string[] { "Steel", "Metal Plate", "Iron Ingot" }, FallbackIndex = 0, Count = 48 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER4_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_neural_synapse", "tbk_neural_synapse", "xiyue_abyssal_nerve" }, ModCount = 10, CnKeywords = new string[] { "芯片", "集成电路", "电路板", "电子零件", "电子元件" }, EnKeywords = new string[] { "Chip", "Circuit", "Electronic" }, FallbackIndex = 2, Count = 24 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER4_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t3", "tbk_bio_core_t3", "xiyue_monster_core_t3" }, ModCount = 8, CnKeywords = new string[] { "电线", "电缆", "铜线", "铁丝" }, EnKeywords = new string[] { "Electric Wire", "Cable", "Wire" }, FallbackIndex = 1, Count = 30 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER4_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_void_capacitor", "tbk_void_capacitor", "xiyue_high_energy_cell" }, ModCount = 8, CnKeywords = new string[] { "电池", "蓄电池", "火药" }, EnKeywords = new string[] { "Battery", "Cell", "Gunpowder" }, FallbackIndex = 3, Count = 12 }
            },
            // Lv.4 (3x4) -> Lv.5 (4x4 MAX)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TIER5_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_apex_dragonscale", "tbk_apex_dragonscale", "xiyue_boss_scale" }, ModCount = 20, CnKeywords = new string[] { "钢锭", "钢块", "钢板", "金属板", "铁锭", "废金属" }, EnKeywords = new string[] { "Steel", "Metal Plate", "Iron Ingot" }, FallbackIndex = 0, Count = 72 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER5_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_overlord_heart", "tbk_overlord_heart", "xiyue_boss_heart" }, ModCount = 14, CnKeywords = new string[] { "芯片", "集成电路", "电路板", "电子零件", "电子元件" }, EnKeywords = new string[] { "Chip", "Circuit", "Electronic" }, FallbackIndex = 2, Count = 36 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER5_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t4", "tbk_bio_core_t4", "xiyue_monster_core_t4" }, ModCount = 12, CnKeywords = new string[] { "齿轮", "弹簧", "机械零件", "橡胶", "塑料", "零件" }, EnKeywords = new string[] { "Gear", "Mechanical", "Rubber", "Plastic" }, FallbackIndex = 0, Count = 32 },
                new PodUpgradeIngredientSpec { SlotKey = "TIER5_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_quantum_cell", "tbk_quantum_cell", "xiyue_apex_powercore" }, ModCount = 10, CnKeywords = new string[] { "电池", "蓄电池", "火药" }, EnKeywords = new string[] { "Battery", "Cell", "Gunpowder" }, FallbackIndex = 3, Count = 18 }
            }
        };

        private int _resolvedUpgradeTierCache = -1;
        private bool _resolvedUpgradeEnCache = false;
        private int _resolvedUpgradeBridgeVersionCache = -1;
        private bool _customMaterialCfgBootstrapped = false;
        private readonly List<ResolvedPodUpgradeIngredient> _resolvedUpgradeReqs = new List<ResolvedPodUpgradeIngredient>(4);

        // 模式二【雷霆火力引擎】五级提速升级配方表（与补给舱独立，支持双层材料桥接）
        private static readonly PodUpgradeIngredientSpec[][] TACTICAL_UPGRADE_PLACEHOLDER_RECIPES = new PodUpgradeIngredientSpec[][]
        {
            // Lv.1 (最远20s) -> Lv.2 (最远15s)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER2_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_mutant_tendon", "tbk_mutant_tendon", "xiyue_sinew_fiber" }, ModCount = 6, CnKeywords = new string[] { "废金属", "金属废料", "废铁", "铁块", "铁锭", "铁板" }, EnKeywords = new string[] { "Scrap Metal", "Metal Scrap", "Iron Ingot", "Metal Plate" }, FallbackIndex = 0, Count = 18 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER2_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_monster_chitin", "tbk_monster_chitin", "xiyue_chitin_plate" }, ModCount = 6, CnKeywords = new string[] { "铁丝", "电线", "铜线", "导线", "线缆" }, EnKeywords = new string[] { "Iron Wire", "Electric Wire", "Copper Wire", "Wire", "Cable" }, FallbackIndex = 1, Count = 14 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER2_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t1", "tbk_bio_core_t1", "xiyue_monster_core_t1" }, ModCount = 3, CnKeywords = new string[] { "电子零件", "电子元件", "电路板", "集成电路", "芯片" }, EnKeywords = new string[] { "Electronic Part", "Electronic", "Circuit", "Chip" }, FallbackIndex = 2, Count = 8 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER2_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_alloy_shard", "tbk_alloy_shard", "xiyue_reinforced_scrap" }, ModCount = 4, CnKeywords = new string[] { "火药", "燃料", "电池", "蓄电池", "塑料", "橡胶" }, EnKeywords = new string[] { "Gunpowder", "Fuel", "Battery", "Plastic", "Rubber" }, FallbackIndex = 3, Count = 10 }
            },
            // Lv.2 (最远15s) -> Lv.3 (最远11s)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER3_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_heavy_carapace", "tbk_heavy_carapace", "xiyue_armored_shell" }, ModCount = 10, CnKeywords = new string[] { "钢锭", "钢块", "钢板", "金属板", "铁锭", "废金属" }, EnKeywords = new string[] { "Steel", "Metal Plate", "Iron Ingot" }, FallbackIndex = 0, Count = 28 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER3_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_energy_gland", "tbk_energy_gland", "xiyue_mutant_organ" }, ModCount = 8, CnKeywords = new string[] { "齿轮", "弹簧", "机械零件", "金属零件", "螺丝", "零件" }, EnKeywords = new string[] { "Gear", "Spring", "Mechanical", "Screw", "Part" }, FallbackIndex = 0, Count = 16 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER3_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t2", "tbk_bio_core_t2", "xiyue_monster_core_t2" }, ModCount = 5, CnKeywords = new string[] { "电子零件", "电子元件", "电路板", "芯片" }, EnKeywords = new string[] { "Electronic", "Circuit", "Chip" }, FallbackIndex = 2, Count = 14 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER3_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_refined_crystal", "tbk_refined_crystal", "xiyue_unstable_core" }, ModCount = 6, CnKeywords = new string[] { "电池", "蓄电池", "火药" }, EnKeywords = new string[] { "Battery", "Cell", "Gunpowder" }, FallbackIndex = 3, Count = 8 }
            },
            // Lv.3 (最远11s) -> Lv.4 (最远7.5s)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER4_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_tyrant_plate", "tbk_tyrant_plate", "xiyue_titan_armor" }, ModCount = 14, CnKeywords = new string[] { "钢锭", "钢块", "钢板", "金属板", "铁锭", "废金属" }, EnKeywords = new string[] { "Steel", "Metal Plate", "Iron Ingot" }, FallbackIndex = 0, Count = 42 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER4_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_neural_synapse", "tbk_neural_synapse", "xiyue_abyssal_nerve" }, ModCount = 10, CnKeywords = new string[] { "芯片", "集成电路", "电路板", "电子零件", "电子元件" }, EnKeywords = new string[] { "Chip", "Circuit", "Electronic" }, FallbackIndex = 2, Count = 22 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER4_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t3", "tbk_bio_core_t3", "xiyue_monster_core_t3" }, ModCount = 8, CnKeywords = new string[] { "电线", "电缆", "铜线", "铁丝" }, EnKeywords = new string[] { "Electric Wire", "Cable", "Wire" }, FallbackIndex = 1, Count = 26 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER4_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_void_capacitor", "tbk_void_capacitor", "xiyue_high_energy_cell" }, ModCount = 8, CnKeywords = new string[] { "电池", "蓄电池", "火药" }, EnKeywords = new string[] { "Battery", "Cell", "Gunpowder" }, FallbackIndex = 3, Count = 12 }
            },
            // Lv.4 (最远7.5s) -> Lv.5 (全图极速5s)
            new PodUpgradeIngredientSpec[]
            {
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER5_SLOT1", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_apex_dragonscale", "tbk_apex_dragonscale", "xiyue_boss_scale" }, ModCount = 20, CnKeywords = new string[] { "钢锭", "钢块", "钢板", "金属板", "铁锭", "废金属" }, EnKeywords = new string[] { "Steel", "Metal Plate", "Iron Ingot" }, FallbackIndex = 0, Count = 64 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER5_SLOT2", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_overlord_heart", "tbk_overlord_heart", "xiyue_boss_heart" }, ModCount = 14, CnKeywords = new string[] { "芯片", "集成电路", "电路板", "电子零件", "电子元件" }, EnKeywords = new string[] { "Chip", "Circuit", "Electronic" }, FallbackIndex = 2, Count = 32 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER5_SLOT3", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_bio_core_t4", "tbk_bio_core_t4", "xiyue_monster_core_t4" }, ModCount = 12, CnKeywords = new string[] { "齿轮", "弹簧", "机械零件", "橡胶", "塑料", "零件" }, EnKeywords = new string[] { "Gear", "Mechanical", "Rubber", "Plastic" }, FallbackIndex = 0, Count = 28 },
                new PodUpgradeIngredientSpec { SlotKey = "TACT_TIER5_SLOT4", CustomItemKey = "", ModItemKeys = new string[] { "xiyue_quantum_cell", "tbk_quantum_cell", "xiyue_apex_powercore" }, ModCount = 10, CnKeywords = new string[] { "电池", "蓄电池", "火药" }, EnKeywords = new string[] { "Battery", "Cell", "Gunpowder" }, FallbackIndex = 3, Count = 16 }
            }
        };

        private int _resolvedTactUpgradeTierCache = -1;
        private bool _resolvedTactUpgradeEnCache = false;
        private int _resolvedTactUpgradeBridgeVersionCache = -1;
        private readonly List<ResolvedPodUpgradeIngredient> _resolvedTactUpgradeReqs = new List<ResolvedPodUpgradeIngredient>(4);

        // Native uGUI Left Airdrop Panel (renders behind DescriptionTipPanel & ItemComparisonPanel tooltips)
        private GameObject _airdropUguiRoot = null;
        private RectTransform _airdropUguiRootRt = null;
        private Transform _airdropUguiParent = null;
        private Font _airdropUguiFont = null;
        private readonly List<UnityEngine.Events.UnityAction> _airdropUguiActions = new List<UnityEngine.Events.UnityAction>();
        private readonly Dictionary<Texture2D, Sprite> _airdropNineSliceSprites = new Dictionary<Texture2D, Sprite>();

        private UnityEngine.UI.Text _uguiHeaderTitleText = null;
        private UnityEngine.UI.Button _uguiSwitchBaseBtn = null;
        private UnityEngine.UI.Text _uguiSwitchBaseText = null;
        private UnityEngine.UI.Button _uguiDeleteBaseBtn = null;
        private UnityEngine.UI.Image _uguiDeleteBaseBtnBg = null;
        private UnityEngine.UI.Text _uguiDeleteBaseText = null;
        private string _confirmDeleteHomeBaseKey = "";
        private float _confirmDeleteHomeBaseUntil = -100f;
        private UnityEngine.UI.Button _uguiCloseBtn = null;
        private UnityEngine.UI.Text _uguiInfoLineText = null;

        private UnityEngine.UI.Button _uguiMode1Btn = null;
        private UnityEngine.UI.Image _uguiMode1Bg = null;
        private UnityEngine.UI.Text _uguiMode1Text = null;
        private UnityEngine.UI.Button _uguiMode2Btn = null;
        private UnityEngine.UI.Image _uguiMode2Bg = null;
        private UnityEngine.UI.Text _uguiMode2Text = null;
        private UnityEngine.UI.Button _uguiMode3Btn = null;
        private UnityEngine.UI.Image _uguiMode3Bg = null;
        private UnityEngine.UI.Text _uguiMode3Text = null;

        private UnityEngine.UI.Button _uguiCdPopupBtn = null;
        private UnityEngine.UI.Image _uguiCdPopupBtnBg = null;
        private UnityEngine.UI.Text _uguiCdPopupBtnText = null;
        private bool _airdropCooldownPopupOpen = false;
        private Rect _airdropCooldownPopupRect = new Rect(0, 0, 0, 0);
        private int _airdropCooldownPopupOpenedFrame = -10;
        private Rect _toolbarAirdropCdBtnRect = new Rect(0, 0, 0, 0);
        private Rect _uguiCdPopupBtnGuiRect = new Rect(0, 0, 0, 0);

        private RectTransform _uguiBodyCardRt = null;
        private GameObject _uguiMode1Group = null;
        private UnityEngine.UI.Text _uguiSupplyTitleText = null;
        private UnityEngine.UI.Text _uguiSupplyCapText = null;
        private readonly GameObject[] _uguiSupplySlotGos = new GameObject[SUPPLY_SLOT_COUNT];
        private readonly RectTransform[] _uguiSupplySlotRts = new RectTransform[SUPPLY_SLOT_COUNT];
        private readonly UnityEngine.UI.Image[] _uguiSupplySlotBgs = new UnityEngine.UI.Image[SUPPLY_SLOT_COUNT];
        private readonly UnityEngine.UI.Image[] _uguiSupplySlotIcons = new UnityEngine.UI.Image[SUPPLY_SLOT_COUNT];
        private readonly UnityEngine.UI.Text[] _uguiSupplySlotCounts = new UnityEngine.UI.Text[SUPPLY_SLOT_COUNT];

        private GameObject _uguiUpgradeBoxGo = null;
        private RectTransform _uguiUpgradeBoxRt = null;
        private UnityEngine.UI.Text _uguiUpgradeTitleText = null;
        private readonly UnityEngine.UI.Text[] _uguiUpgradeMatTexts = new UnityEngine.UI.Text[4];
        private UnityEngine.UI.Button _uguiUpgradeBtn = null;
        private UnityEngine.UI.Image _uguiUpgradeBtnBg = null;
        private UnityEngine.UI.Text _uguiUpgradeBtnText = null;
        private UnityEngine.UI.Text _uguiSupplyMaxNoteText = null;

        private GameObject _uguiMode2Group = null;
        private UnityEngine.UI.Text _uguiTactTitleText = null;
        private readonly RectTransform[] _uguiCornerRts = new RectTransform[TACTICAL_CORNER_COUNT];
        private readonly UnityEngine.UI.Image[] _uguiCornerBgs = new UnityEngine.UI.Image[TACTICAL_CORNER_COUNT];
        private readonly UnityEngine.UI.Image[] _uguiCornerIcons = new UnityEngine.UI.Image[TACTICAL_CORNER_COUNT];
        private readonly UnityEngine.UI.Text[] _uguiCornerLabels = new UnityEngine.UI.Text[TACTICAL_CORNER_COUNT];
        private RectTransform _uguiTurretRt = null;
        private UnityEngine.UI.Image _uguiTurretBg = null;
        private UnityEngine.UI.Image _uguiTurretIcon = null;
        private UnityEngine.UI.Text _uguiTurretLabel = null;
        private RectTransform _uguiBatRt = null;
        private UnityEngine.UI.Image _uguiBatBg = null;
        private UnityEngine.UI.Image _uguiBatIcon = null;
        private UnityEngine.UI.Text _uguiBatLabel = null;
        private RectTransform _uguiAmmoRt = null;
        private UnityEngine.UI.Image _uguiAmmoBg = null;
        private UnityEngine.UI.Image _uguiAmmoIcon = null;
        private UnityEngine.UI.Text _uguiAmmoLabel = null;
        private RectTransform _uguiAutoFillRt = null;
        private UnityEngine.UI.Button _uguiAutoFillBtn = null;
        private UnityEngine.UI.Image _uguiAutoFillBg = null;
        private UnityEngine.UI.Text _uguiAutoFillText = null;
        private readonly UnityEngine.UI.Button[] _uguiTactPresetBtns = new UnityEngine.UI.Button[4];
        private readonly UnityEngine.UI.Image[] _uguiTactPresetBgs = new UnityEngine.UI.Image[4];
        private readonly UnityEngine.UI.Text[] _uguiTactPresetTexts = new UnityEngine.UI.Text[4];
        private RectTransform _uguiTactFillBtnRt = null;
        private UnityEngine.UI.Button _uguiTactFillBtn = null;
        private UnityEngine.UI.Image _uguiTactFillBtnBg = null;
        private UnityEngine.UI.Text _uguiTactFillBtnText = null;
        private RectTransform _uguiTactSaveCustomBtnRt = null;
        private UnityEngine.UI.Button _uguiTactSaveCustomBtn = null;
        private UnityEngine.UI.Image _uguiTactSaveCustomBtnBg = null;
        private UnityEngine.UI.Text _uguiTactSaveCustomBtnText = null;
        private GameObject _uguiTactUpgradeBoxGo = null;
        private RectTransform _uguiTactUpgradeBoxRt = null;
        private UnityEngine.UI.Text _uguiTactUpgradeTitleText = null;
        private readonly UnityEngine.UI.Text[] _uguiTactUpgradeMatTexts = new UnityEngine.UI.Text[4];
        private UnityEngine.UI.Button _uguiTactUpgradeBtn = null;
        private UnityEngine.UI.Image _uguiTactUpgradeBtnBg = null;
        private UnityEngine.UI.Text _uguiTactUpgradeBtnText = null;
        private UnityEngine.UI.Text _uguiTactMaxNoteText = null;

        private GameObject _uguiMode3Group = null;
        private UnityEngine.UI.Text _uguiMechTitleText = null;
        private UnityEngine.UI.Text _uguiMechNavText = null;
        private UnityEngine.UI.Button _uguiMechPrevBtn = null;
        private UnityEngine.UI.Text _uguiMechPrevText = null;
        private UnityEngine.UI.Button _uguiMechNextBtn = null;
        private UnityEngine.UI.Text _uguiMechNextText = null;
        private UnityEngine.UI.Button _uguiMechRefreshBtn = null;
        private UnityEngine.UI.Text _uguiMechRefreshText = null;
        private RectTransform _uguiMechCardRt = null;
        private UnityEngine.UI.Text _uguiMechCardTitleText = null;
        private UnityEngine.UI.Text _uguiMechCardDetailText = null;
        private UnityEngine.UI.Text _uguiMechCardStatusText = null;

        private class AirdropMechCandidate
        {
            public int SourceKind; // 0=Live, 1=UnloadedChunk, 2=ExternalDiskChunk, 3=RemoteHost
            public int NetId;
            public string RemoteKey;
            public int LiveInstanceId;
            public Vector2 ChunkCoord;
            public string PrimaryChunkPath;
            public string MirrorChunkPath;
            public Vector2 VehiclePos;
            public string InvId;
            public float Hp;
            public float Fuel;
            public string Title;
            public string Detail;
            public string LocationTag;
        }

        private readonly List<AirdropMechCandidate> _mechCandidates = new List<AirdropMechCandidate>();
        private int _selectedMechIdx = 0;

        private bool _escrowMechValid = false;
        private int _escrowMechNetId = 0;
        private int _escrowMechLiveInstanceId = 0;
        private string _escrowMechInvId = "";
        private float _escrowMechHp = 25000f;
        private float _escrowMechFuel = 100f;

        private Drone3DRigInstance _airdropMechDroneRig2 = null;
        private SpriteRenderer _airdropMechShadowSr2 = null;
        private GameObject _airdropMechSlungGo = null;
        private float _slungMechCurrentLocalY = 10.55f;
        private float _mechDropTrailNextAt = 0f;
        private readonly LineRenderer[] _mechHoistCables = new LineRenderer[4];
        private Material _mechHoistCableMat = null;

        private RectTransform _uguiFooterNoteRt = null;
        private UnityEngine.UI.Text _uguiFooterNoteText = null;
        private RectTransform _uguiClearBtnRt = null;
        private UnityEngine.UI.Button _uguiClearBtn = null;
        private UnityEngine.UI.Text _uguiClearText = null;
        private RectTransform _uguiConfirmBtnRt = null;
        private UnityEngine.UI.Button _uguiConfirmBtn = null;
        private UnityEngine.UI.Image _uguiConfirmBg = null;
        private UnityEngine.UI.Text _uguiConfirmText = null;

        // UI State
        private AirdropMode _airdropMode = AirdropMode.Supply;
        private readonly AirdropStagedSlot[] _supplySlots = new AirdropStagedSlot[SUPPLY_SLOT_COUNT];
        private readonly AirdropStagedSlot[] _tacticalCornerSlots = new AirdropStagedSlot[TACTICAL_CORNER_COUNT];
        private readonly AirdropStagedSlot _tacticalTurretSlot = new AirdropStagedSlot();
        private readonly AirdropStagedSlot _tacticalBatterySlot = new AirdropStagedSlot();
        private readonly AirdropStagedSlot _tacticalAmmoSlot = new AirdropStagedSlot();
        private int _selectedCornerFocus = 0;
        private string _airdropSearchQuery = "";
        private int _airdropCatTab = 0; // 0=All, 1=Weapons/Ammo, 2=Throw/Turret, 3=Med/Food, 4=Mat/Tool
        private readonly List<AirdropTerminalItemGroup> _airdropTermItems = new List<AirdropTerminalItemGroup>();
        private readonly List<AirdropTerminalItemGroup> _airdropFilteredItems = new List<AirdropTerminalItemGroup>();
        private string _airdropTermSourceLabel = "";
        private int _airdropTermTargetCount = 0;
        private float _lastRemoteSnapshotTime = -10f;
        private string _airdropPadRecipeSummary = "";

        // Active Mission Runtime State
        private AirdropStage _airdropStage = AirdropStage.Idle;
        private float _stageElapsed = 0f;
        private float _stageDuration = 0f;
        private Vector2 _beaconStartPos = Vector2.zero;
        private Vector2 _beaconLandPos = Vector2.zero;
        private Vector2 _droneStartPos = Vector2.zero;
        private Vector2 _droneHoverPos = Vector2.zero;
        private Vector2 _droneExitPos = Vector2.zero;
        private AirdropMode _activeMissionMode = AirdropMode.Supply;
        private bool _mode2ThrowablesLaunched = false;
        private bool _mode1DroneDeparting = false;
        private float _mode1DroneDepartElapsed = 0f;
        private float _mode1DroneDepartDuration = 1.15f;
        private float _lastPodLayerSyncTime = -10f;

        // Real Committed / Escrowed Payloads
        private readonly List<ItemData> _escrowMode1Items = new List<ItemData>();
        private readonly ItemData[] _escrowCornerThrowables = new ItemData[TACTICAL_CORNER_COUNT];
        private ItemData _escrowTurretItem = null;
        private ItemData _escrowBatteryItem = null;
        private ItemData _escrowAmmoItem = null;
        private readonly List<KeyValuePair<int, int>> _pendingEscrowRecovery = new List<KeyValuePair<int, int>>();
        private bool _oneShotTurretSeedDone = false;
        private bool _oneShotMechSeedDone = false;
        private bool _mechSeedProvisionedThisSession = false;
        private long _mechSeedSaveGenAtProvision = -1L;

        // World Visual Entities for Active Airdrop
        private GameObject _beaconWorldGo = null;
        private SpriteRenderer _beaconBallSr = null;
        private SpriteRenderer _beaconShadowSr = null;
        private SpriteRenderer _beaconGroundGlowSr = null;
        private SpriteRenderer _skyBeamSr = null;
        private SpriteRenderer _skyBeamCoreSr = null;
        private GameObject _airdropDroneGo = null;
        private SpriteRenderer _airdropDroneBodySr = null;
        private SpriteRenderer _airdropDroneShadowSr = null;
        private SpriteRenderer _airdropDronePodSr = null;
        private Drone3DRigInstance _airdropDrone3DRig = null;
        private bool _airdropDroneCarryPayload3D = false;
        private bool _airdropDroneIsGunship = false;
        private bool _turretAimManualLocked = false;
        private int _turretAimStep16 = 0;
        private int _lockedMissionTurretDir = 0;
        private int _lockedMissionTurretArcHalf = 0;
        private bool _turretRangePreviewActive = false;
        private Vector2 _airdropDroneHeading2D = new Vector2(0.55f, -0.83f);
        private Vector2 _airdropDronePrevPos = Vector2.zero;
        private bool _airdropDroneHasPrevPos = false;
        private float _airdropDroneRotorDeg = 0f;
        private float _airdropDroneRadarDeg = 0f;
        private static readonly Vector2[] MODE2_CORNER_OFFSETS = new Vector2[]
        {
            new Vector2(-2.6f, 2.6f),
            new Vector2(-2.6f, -2.6f),
            new Vector2(2.6f, 2.6f),
            new Vector2(2.6f, -2.6f)
        };

        private struct ThrowableBlastSpec
        {
            public float Radius;
            public float ExplodeDelay;
            public Color RingColor;
        }

        private sealed class Mode2BlastZoneVisual
        {
            public GameObject RootGo;
            public SpriteRenderer AreaSr;
            public SpriteRenderer ReticleSr;
            public Vector2 WorldPos;
            public float Radius;
            public float DetonateAfterLaunchSec;
            public Color BaseColor;
        }

        private GameObject _warningRingGo = null;
        private SpriteRenderer _warningRingSr = null;
        private readonly Dictionary<int, ThrowableBlastSpec> _throwableSpecCache = new Dictionary<int, ThrowableBlastSpec>();
        private readonly List<Mode2BlastZoneVisual> _mode2BlastZones = new List<Mode2BlastZoneVisual>(4);
        private float _mode2MaxDetonateWait = 1.6f;
        private float _mode2PostLaunchElapsed = 0f;
        private LineRenderer _armedAimLine = null;
        private GameObject _armedHandBeaconGo = null;
        private SpriteRenderer _armedHandBeaconSr = null;
        private GameObject _armedTargetReticleGo = null;
        private SpriteRenderer _armedTargetReticleSr = null;
        private bool _armedHolsteredWeaponPrev = false;
        private bool _armedDidHolsterWeapon = false;
        private bool _pendingRestoreHolsteredWeapon = false;
        private float _restoreHolsteredWeaponReadyAt = -10f;
        private float _suppressBeaconWeaponAttackUntil = -10f;

        // Ambient Smoke Puffs
        private readonly List<AirdropSmokePuff> _smokePuffs = new List<AirdropSmokePuff>();

        // Static UI Layout Constants
        private static readonly int[] SUPPLY_COOLDOWN_CHOICES = new int[] { 6, 7, 8, 10 };
        private static readonly int[] TACTICAL_COOLDOWN_CHOICES = new int[] { 2, 3, 4, 5 };
        private static readonly int[] MECH_COOLDOWN_CHOICES = new int[] { 2, 4, 6, 8 };

        // Soft reflection bridge to optional ZedTitanMech ("com.xiyue.zedzone.titanmech")
        private static bool _titanBridgeChecked = false;
        private static bool _titanBridgeAvailable = false;
        private static System.Reflection.MethodInfo _tmIsMechInvId;
        private static System.Reflection.MethodInfo _tmIsMechDriveReady;
        private static System.Reflection.MethodInfo _tmDescribeMech;
        private static System.Reflection.MethodInfo _tmCreateSlungMech3D;
        private static System.Reflection.MethodInfo _tmSyncSlungMechSorting;
        private static System.Reflection.MethodInfo _tmDestroySlungMech3D;
        private static System.Reflection.MethodInfo _tmDeployMechAt;
        private static System.Reflection.MethodInfo _tmGetVehicleNetId;
        private static System.Reflection.MethodInfo _tmDeployMechAuthoritative;
        private static System.Reflection.MethodInfo _tmIsTitanModReady;
        private static System.Reflection.MethodInfo _tmIsModularPartItemId;
        private static System.Reflection.MethodInfo _tmCreateFullMechSeedPack;

        [HideFromIl2Cpp]
        private static bool IsTitanMechAvailable()
        {
            if (_titanBridgeChecked) return _titanBridgeAvailable;
            try
            {
                bool hasPlugin = BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance != null &&
                    BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins != null &&
                    BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.ContainsKey("com.xiyue.zedzone.titanmech");
                if (hasPlugin)
                {
                    Type bridgeType = null;
                    var asms = AppDomain.CurrentDomain.GetAssemblies();
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var t = asms[i].GetType("ZedTitanMech.TitanMechAirdropBridge", false);
                        if (t != null) { bridgeType = t; break; }
                    }
                    if (bridgeType != null)
                    {
                        _tmIsMechInvId = bridgeType.GetMethod("IsMechInventoryId");
                        _tmIsMechDriveReady = bridgeType.GetMethod("IsMechDriveReady");
                        _tmDescribeMech = bridgeType.GetMethod("DescribeMechForAirdrop");
                        _tmCreateSlungMech3D = bridgeType.GetMethod("CreateSlungMech3DVisual");
                        _tmSyncSlungMechSorting = bridgeType.GetMethod("SyncSlungMechSorting");
                        _tmDestroySlungMech3D = bridgeType.GetMethod("DestroySlungMech3DVisual");
                        _tmDeployMechAt = bridgeType.GetMethod("DeployAirliftedMechAt");
                        _tmGetVehicleNetId = bridgeType.GetMethod("GetVehicleNetId");
                        _tmDeployMechAuthoritative = bridgeType.GetMethod("DeployAirliftedMechAuthoritative");
                        _tmIsTitanModReady = bridgeType.GetMethod("IsTitanModReady");
                        _tmIsModularPartItemId = bridgeType.GetMethod("IsTitanModularPartItemId");
                        _tmCreateFullMechSeedPack = bridgeType.GetMethod("CreateFullMechSeedPack");

                        bool modReady = (_tmIsTitanModReady == null) || (bool)_tmIsTitanModReady.Invoke(null, null);
                        _titanBridgeAvailable = (_tmIsMechInvId != null && _tmIsMechDriveReady != null && (_tmDeployMechAuthoritative != null || _tmDeployMechAt != null) && modReady);
                    }
                }
                if (_titanBridgeAvailable || (GameController.instance != null && GameController.initFinishFlag))
                    _titanBridgeChecked = true;
            }
            catch
            {
                _titanBridgeAvailable = false;
                if (GameController.instance != null && GameController.initFinishFlag)
                    _titanBridgeChecked = true;
            }
            return _titanBridgeAvailable;
        }

        [HideFromIl2Cpp]
        private static bool BridgeIsTitanModularPartItemId(int itemId)
        {
            if (!IsTitanMechAvailable() || _tmIsModularPartItemId == null || itemId < 0) return false;
            try { return (bool)_tmIsModularPartItemId.Invoke(null, new object[] { itemId }); } catch { return false; }
        }

        [HideFromIl2Cpp]
        private static List<ItemData> BridgeCreateFullMechSeedPack(int partCopiesEach, int ammoCratesEach)
        {
            if (!IsTitanMechAvailable() || _tmCreateFullMechSeedPack == null) return null;
            try { return _tmCreateFullMechSeedPack.Invoke(null, new object[] { partCopiesEach, ammoCratesEach }) as List<ItemData>; }
            catch { return null; }
        }

        [HideFromIl2Cpp]
        private static bool BridgeIsMechInventoryId(string invId)
        {
            if (!IsTitanMechAvailable() || string.IsNullOrEmpty(invId)) return false;
            try { return (bool)_tmIsMechInvId.Invoke(null, new object[] { invId }); } catch { return false; }
        }

        [HideFromIl2Cpp]
        private static bool BridgeIsMechDriveReady(string invId)
        {
            if (!IsTitanMechAvailable() || string.IsNullOrEmpty(invId)) return false;
            try { return (bool)_tmIsMechDriveReady.Invoke(null, new object[] { invId }); } catch { return false; }
        }

        [HideFromIl2Cpp]
        private static void BridgeDescribeMech(string invId, float hp, out string titleOut, out string detailOut)
        {
            titleOut = "重装泰坦机甲";
            detailOut = "";
            if (!IsTitanMechAvailable() || _tmDescribeMech == null) return;
            try
            {
                object[] args = new object[] { invId ?? "", hp, null, null };
                _tmDescribeMech.Invoke(null, args);
                if (args[2] is string t && !string.IsNullOrEmpty(t)) titleOut = t;
                if (args[3] is string d) detailOut = d;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static GameObject BridgeCreateSlungMech3D(string invId, Transform parent, float localYOffset)
        {
            if (!IsTitanMechAvailable() || _tmCreateSlungMech3D == null) return null;
            try { return _tmCreateSlungMech3D.Invoke(null, new object[] { invId ?? "", parent, localYOffset }) as GameObject; }
            catch { return null; }
        }

        [HideFromIl2Cpp]
        private static void BridgeSyncSlungMechSorting(GameObject go, int layer, int sortingLayerId, int sortingOrder)
        {
            if (!IsTitanMechAvailable() || _tmSyncSlungMechSorting == null || go == null) return;
            try { _tmSyncSlungMechSorting.Invoke(null, new object[] { go, layer, sortingLayerId, sortingOrder }); } catch { }
        }

        [HideFromIl2Cpp]
        private static void BridgeDestroySlungMech3D(GameObject go)
        {
            if (!IsTitanMechAvailable() || _tmDestroySlungMech3D == null || go == null) return;
            try { _tmDestroySlungMech3D.Invoke(null, new object[] { go }); } catch { }
        }

        [HideFromIl2Cpp]
        private static int BridgeGetVehicleNetId(BasicVehicle v)
        {
            if (!IsTitanMechAvailable() || _tmGetVehicleNetId == null || v == null) return 0;
            try { return (int)_tmGetVehicleNetId.Invoke(null, new object[] { v }); }
            catch { return 0; }
        }

        [HideFromIl2Cpp]
        private static bool BridgeDeployMechAuthoritative(
            Vector2 dropPos,
            int zLevel,
            int targetNetId,
            int liveVehId,
            string invId,
            float hp,
            float fuel)
        {
            if (!IsTitanMechAvailable()) return false;
            if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                return false;
            if (_tmDeployMechAuthoritative != null)
            {
                try { return (bool)_tmDeployMechAuthoritative.Invoke(null, new object[] { dropPos, zLevel, targetNetId, liveVehId, invId ?? "", hp, fuel }); }
                catch { return false; }
            }
            return BridgeDeployMechAt(dropPos, liveVehId, invId, hp, fuel);
        }

        [HideFromIl2Cpp]
        private static bool BridgeDeployMechAt(Vector2 dropPos, int liveVehId, string invId, float hp, float fuel)
        {
            if (!IsTitanMechAvailable() || _tmDeployMechAt == null) return false;
            try { return (bool)_tmDeployMechAt.Invoke(null, new object[] { dropPos, liveVehId, invId ?? "", hp, fuel }); }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedAirdropPadBuildingName()
        {
            return L("重型空投调度台", "重型空投調度台", "Heavy Airdrop Dispatch Pad");
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedAirdropPadDescription()
        {
            return L(
                "建造在【避难所智能仓储终端】10米范围内即可自动关联终端。手持【空投战术呼叫器】与之交互绑定后，外出到地面露天区域按 V 键即可远程调拨终端物资或呼叫战术炮塔清场空投！",
                "建造在【避難所智能倉儲終端】10米範圍內即可自動關聯終端。手持【空投戰術呼叫器】與之互動綁定後，外出到地面露天區域按 V 鍵即可遠程調撥終端物資或呼叫戰術砲塔清場空投！",
                "Build within 10m of a Smart Storage Terminal to link. Interact to bind your Airdrop Tactical Caller, then press [V] outdoors to call remote supply pods or tactical turret strikes!"
            );
        }

        [HideFromIl2Cpp]
        public static string GetLocalizedAirdropCallerName()
        {
            return L("空投战术呼叫器", "空投戰術呼叫器", "Airdrop Tactical Caller");
        }

        [HideFromIl2Cpp]
        public string GetLocalizedAirdropCallerPlainDescription()
        {
            int tier = GetCurrentPodTier();
            int tCols, tRows, tSlots;
            string tLbl;
            GetPodTierLayout(tier, out tCols, out tRows, out tSlots, out tLbl);
            int tactTier = GetCurrentTacticalTier();
            float tactMaxEta = TACTICAL_TIER_MAX_ETA[tactTier - 1];

            return L(
                $"战术卫星远程空投信标呼叫器。装入角色【特殊装备】栏后，可在地图任意地面露天区域按 [V] 键开启远程补给/火力空投配置。\n• 模式一：可升级物资空投舱（当前 Lv.{tier}: {tLbl}={tSlots}槽，2×2 起步至 4×4，落地 10×8）+ 冷却内绿灯支持装仓返航\n• 模式二：四角投掷物清场（支持一键方案）+ 中心炮塔，独立 Lv.{tactTier} 提速引擎（当前最远 {tactMaxEta:0.#} 秒，满级全图 ~5 秒）\n• 严禁在室内或地下层呼叫。",
                $"戰術衛星遠程空投信標呼叫器。裝入角色【特殊裝備】欄後，可在地圖任意地面露天區域按 [V] 鍵開啟遠程補給/火力空投配置。\n• 模式一：可升級物資空投艙（當前 Lv.{tier}: {tLbl}={tSlots}槽，2×2 起步至 4×4，落地 10×8）+ 冷卻內綠燈支援裝倉返航\n• 模式二：四角投擲物清場（支援一鍵方案）+ 中心砲塔，獨立 Lv.{tactTier} 提速引擎（當前最遠 {tactMaxEta:0.#} 秒，滿級全圖 ~5 秒）\n• 嚴禁在室內或地下層呼叫。",
                $"Tactical satellite remote airdrop beacon caller. Equip in the Special Equipment slot and press [V] outdoors to configure Supply or Strike drops.\n• Mode 1: Upgradeable Supply Pod (Lv.{tier}: {tLbl}={tSlots} slots, 2x2 to 4x4, 10x8 crate) + Green Lamp Return-Home during cooldown\n• Mode 2: 4x Corner Throwables (Preset Quick-Fill) + Auto-Turret, independent Lv.{tactTier} Strike Engine (max {tactMaxEta:0.#}s, ~5s anywhere at Lv.5)\n• Blocked indoors or underground."
            );
        }

        [HideFromIl2Cpp]
        public string GetLocalizedAirdropCallerBindBadgeLine()
        {
            if (_hasBoundTerminal)
            {
                string worldTag = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("基地", "基地", "Base");
                return L(
                    $"\n\n<color=#4CE08A>[已绑定基地终端] {worldTag} ({_boundTerminalPos.x:F0}, {_boundTerminalPos.y:F0})（支持跨岛屿与跨存档/联机房直连）</color>",
                    $"\n\n<color=#4CE08A>[已綁定基地終端] {worldTag} ({_boundTerminalPos.x:F0}, {_boundTerminalPos.y:F0})（支援跨島嶼與跨存檔/連線房直連）</color>",
                    $"\n\n<color=#4CE08A>[Linked Base] {worldTag} ({_boundTerminalPos.x:F0}, {_boundTerminalPos.y:F0}) (Cross-Island & Cross-Save Ready)</color>"
                );
            }
            return L(
                "\n\n<color=#FF7043>[未绑定] 请在基地智能终端 10m 内建造【重型空投调度台】并按交互键绑定</color>",
                "\n\n<color=#FF7043>[未綁定] 請在基地智能終端 10m 內建造【重型空投調度台】並按互動鍵綁定</color>",
                "\n\n<color=#FF7043>[Unbound] Interact with a Heavy Airdrop Dispatch Pad near your Terminal</color>"
            );
        }

        [HideFromIl2Cpp]
        public string GetLocalizedAirdropCallerTooltipDescription()
        {
            return GetLocalizedAirdropCallerPlainDescription() + GetLocalizedAirdropCallerBindBadgeLine();
        }

        [HideFromIl2Cpp]
        private void EnsureStagedSlotObjects()
        {
            for (int i = 0; i < SUPPLY_SLOT_COUNT; i++)
            {
                if (_supplySlots[i] == null) _supplySlots[i] = new AirdropStagedSlot();
            }
            for (int i = 0; i < TACTICAL_CORNER_COUNT; i++)
            {
                if (_tacticalCornerSlots[i] == null) _tacticalCornerSlots[i] = new AirdropStagedSlot();
            }
        }

        // ==========================================
        // 1. 内容注入：建筑 889528 + 特殊装备空投呼叫器
        // ==========================================
        [HideFromIl2Cpp]
        public void EnsureCallerRuntimeIdsComputed()
        {
            if (AirdropCallerItemId == 0)
                AirdropCallerItemId = BaseModData.ComputeRuntimeId(AIRDROP_CALLER_MOD_KEY);
            if (LegacyBrokenCallerItemId == 0)
                LegacyBrokenCallerItemId = BaseModData.ComputeRuntimeId(AETerminalPlugin.MOD_GUID);
        }

        [HideFromIl2Cpp]
        public void ReinjectAllModContentAfterReset()
        {
            if (s_inAirdropReinjectGuard) return;
            s_inAirdropReinjectGuard = true;
            try
            {
                _airdropContentInjected = false;
                _computerBuildInjected = false;
                _meBuildingsInjected = false;
                _meCellsInjected = false;
                _injectAllowed = true;
                TryInjectBuildableComputer();
                EnsureAirdropContentInjectedImmediate();
                TryInjectMeAndFiberBuildings();

                var gc = GameController.instance;
                var p = gc != null ? gc.playerCharacter : null;
                if (p != null && p.characterData != null)
                    RepairLegacyBrokenCallerItemsInCharacter(p.characterData);
            }
            catch { }
            finally
            {
                s_inAirdropReinjectGuard = false;
            }
        }

        [HideFromIl2Cpp]
        public int RepairLegacyBrokenCallerItemsInCharacter(CharacterData cd)
        {
            EnsureCallerRuntimeIdsComputed();
            if (cd == null || AirdropCallerItemId == 0 || LegacyBrokenCallerItemId == 0 || LegacyBrokenCallerItemId == AirdropCallerItemId)
                return 0;

            int fixedCount = 0;
            try
            {
                var visitedInvs = new HashSet<IntPtr>();
                var queue = new List<InventoryData>(16);

                Action<ItemData> fixSingleItem = null;
                Action<InventoryData> enqueueInv = inv =>
                {
                    if (inv != null && visitedInvs.Add(inv.Pointer))
                        queue.Add(inv);
                };
                fixSingleItem = it =>
                {
                    if (it == null) return;
                    if (it.itemId == LegacyBrokenCallerItemId)
                    {
                        it.itemId = AirdropCallerItemId;
                        fixedCount++;
                    }
                    if (it.inventoryData != null)
                        enqueueInv(it.inventoryData);
                };

                enqueueInv(cd.inventoryData);
                var eq = cd.characterEquipmentData;
                if (eq != null)
                {
                    fixSingleItem(eq.backpackItemData);
                    fixSingleItem(eq.exoskeletonItemData);
                    fixSingleItem(eq.thrusterItemData);
                    fixSingleItem(eq.shieldItemData);
                    fixSingleItem(eq.hatItemData);
                    fixSingleItem(eq.faceMaskItemData);
                    fixSingleItem(eq.torseItemData);
                    fixSingleItem(eq.legItemData);
                    fixSingleItem(eq.feetItemData);
                    fixSingleItem(eq.cloakItemData);
                    fixSingleItem(eq.headDecorationItemData);
                    fixSingleItem(eq.specialEquipmentItemData);
                    fixSingleItem(eq.lightingToolItemData);
                    if (eq.torseItemList != null)
                    {
                        for (int i = 0; i < eq.torseItemList.Count; i++) fixSingleItem(eq.torseItemList[i]);
                    }
                    if (eq.legItemList != null)
                    {
                        for (int i = 0; i < eq.legItemList.Count; i++) fixSingleItem(eq.legItemList[i]);
                    }
                }
                fixSingleItem(cd.equippedGrappleHookItemData);

                int head = 0;
                while (head < queue.Count)
                {
                    var curInv = queue[head++];
                    if (curInv == null || curInv.itemList == null) continue;
                    for (int i = 0; i < curInv.itemList.Count; i++)
                        fixSingleItem(curInv.itemList[i]);
                }

                if (cd.shortcutDataList != null)
                {
                    for (int i = 0; i < cd.shortcutDataList.Count; i++)
                    {
                        var sd = cd.shortcutDataList[i];
                        if (sd == null) continue;
                        if (sd.id == LegacyBrokenCallerItemId)
                        {
                            sd.id = AirdropCallerItemId;
                            fixedCount++;
                        }
                        if (sd.itemData != null)
                            fixSingleItem(sd.itemData);
                    }
                }

                if (fixedCount > 0)
                {
                    var im = ItemManager.instance;
                    if (im != null)
                    {
                        try { im._missingModCache?.Remove(LegacyBrokenCallerItemId); } catch { }
                        try { im._unresolvedIdLogged?.Remove(LegacyBrokenCallerItemId); } catch { }
                        try { im._missingModCache?.Remove(AirdropCallerItemId); } catch { }
                        try { im._unresolvedIdLogged?.Remove(AirdropCallerItemId); } catch { }
                    }
                    AETerminalPlugin.LogSource?.LogInfo(
                        $"[SmartTerminal] 已从旧档/断线重连缓存自动抢救 {fixedCount} 处损坏的【空投战术呼叫器】(ID {LegacyBrokenCallerItemId} -> {AirdropCallerItemId})！");
                }
            }
            catch { }
            return fixedCount;
        }

        [HideFromIl2Cpp]
        public void TryInjectAirdropContentIfNeeded()
        {
            EnsureAirdropContentInjectedImmediate();
        }

        [HideFromIl2Cpp]
        public void EnsureAirdropContentInjectedImmediate()
        {
            try
            {
                EnsureCallerRuntimeIdsComputed();

                var gc = GameController.instance;
                var im = ItemManager.instance;
                bool imReady = (im != null && im.itemAttrDic != null && im.itemAttrDic.Count > 0);
                bool gcReady = (_injectAllowed && gc != null && gc.terrainObjectAttrDic != null && gc.terrainObjectAttrDic.Count > 0);
                if (!imReady && !gcReady) return;

                EnsureStagedSlotObjects();
                EnsureAirdropWorldSprites();
                EnsureAndLoadCustomMaterialBindingsCfg(false);

                ItemAttr curCallerAttr = null;
                bool hasValidCaller = imReady
                    && im.itemAttrDic.TryGetValue(AirdropCallerItemId, out curCallerAttr)
                    && curCallerAttr != null
                    && !curCallerAttr.isMissingMod
                    && string.Equals(curCallerAttr.modGuid, AIRDROP_CALLER_MOD_KEY, StringComparison.Ordinal)
                    && AeAirdropCallerAttr != null;

                bool needPad = gcReady && (AeAirdropPadAttr == null || !gc.terrainObjectAttrDic.ContainsKey(CUSTOM_AIRDROP_PAD_ATTR_ID));
                bool needCaller = imReady && !hasValidCaller;

                if (_airdropContentInjected && !needPad && !needCaller)
                    return;

                var sortedItemIds = new List<int>();
                if (imReady)
                {
                    foreach (var kv in im.itemAttrDic) sortedItemIds.Add(kv.Key);
                    sortedItemIds.Sort();
                }

                int idElec = imReady ? FindMaterialItemId(im, sortedItemIds, new string[] { "电子元件", "电路板", "芯片" }, new string[] { "Electronic", "Circuit", "Chip" }) : -1;
                int idMetal = imReady ? FindMaterialItemId(im, sortedItemIds, new string[] { "废金属", "金属板", "铁片", "废铁", "铁块", "铁锭", "铁板", "金属" }, new string[] { "Iron", "Steel", "Metal" }) : -1;
                int idWire = imReady ? FindMaterialItemId(im, sortedItemIds, new string[] { "电线", "铜线", "线缆" }, new string[] { "Wire", "Cable", "Copper" }) : -1;
                int idBattery = imReady ? FindMaterialItemId(im, sortedItemIds, new string[] { "电池", "蓄电池" }, new string[] { "Battery", "Cell" }) : -1;

                // 1) 注册建筑：重型空投调度台 (889528)
                if (needPad && imReady)
                {
                    var padRecipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                    var padSummary = new List<string>();
                    var padUsed = new HashSet<int>();
                    AddRecipeRequirement(im, padRecipeItems, padSummary, padUsed, idElec, 4f);
                    AddRecipeRequirement(im, padRecipeItems, padSummary, padUsed, idMetal, 8f);
                    AddRecipeRequirement(im, padRecipeItems, padSummary, padUsed, idWire, 6f);
                    AddRecipeRequirement(im, padRecipeItems, padSummary, padUsed, idBattery, 1f);
                    if (padRecipeItems.Count == 0 && sortedItemIds.Count > 0)
                    {
                        for (int i = 0; i < sortedItemIds.Count && padRecipeItems.Count < 2; i++)
                        {
                            var a = im.GetItemAttrById(sortedItemIds[i]);
                            if (a != null && a.itemType == ItemType.Material && !a.hiddenItem)
                                AddRecipeRequirement(im, padRecipeItems, padSummary, padUsed, sortedItemIds[i], 4f);
                        }
                    }
                    _airdropPadRecipeSummary = string.Join(" + ", padSummary);

                    var padRecipe = new RecipeData();
                    padRecipe.itemId = CUSTOM_AIRDROP_PAD_ATTR_ID;
                    padRecipe.outputItemNumber = 1;
                    padRecipe.craftTime = 14f;
                    padRecipe.fatigueCost = 5f;
                    padRecipe.iqReqiared = 0f;
                    padRecipe.craftReqiared = 0f;
                    padRecipe.craftDifficultyLevel = 1;
                    padRecipe.recipeItems = padRecipeItems;

                    TerrainObjectAttr padCloneBase = AeComputerAttr;
                    if (padCloneBase == null)
                    {
                        foreach (var kv in gc.terrainObjectAttrDic)
                        {
                            if (kv.Key != CUSTOM_TERMINAL_ATTR_ID && kv.Key != CUSTOM_AIRDROP_PAD_ATTR_ID &&
                                kv.Value != null && kv.Value.recipeData != null)
                            {
                                padCloneBase = kv.Value;
                                break;
                            }
                        }
                    }

                    if (padCloneBase != null)
                    {
                        TerrainObjectAttr padAttr = AeAirdropPadAttr;
                        if (padAttr == null)
                        {
                            padAttr = UnityEngine.Object.Instantiate<TerrainObjectAttr>(padCloneBase);
                            padAttr.hideFlags = HideFlags.HideAndDontSave;
                        }
                        padAttr.id = CUSTOM_AIRDROP_PAD_ATTR_ID;
                        padAttr.chineseName = GetLocalizedAirdropPadBuildingName();
                        padAttr.englishName = "Heavy Airdrop Dispatch Pad";
                        padAttr.chineseDescription = GetLocalizedAirdropPadDescription();
                        padAttr.defaultHP = 350f;
                        padAttr.colliderSize = new Vector2(1.75f, 1.65f);
                        padAttr.spriteOffset = Vector2.zero;
                        padAttr.randomSize = false;
                        padAttr.isHollow = false;
                        padAttr.hasPrefab = false;
                        padAttr.hasCollision = true;
                        padAttr.generateShadow = true;
                        padAttr.inSightColorUpdate = true;
                        padAttr.destructible = true;
                        padAttr.canMove = true;
                        padAttr.weight = 20f;
                        padAttr.isProductionObject = false;
                        padAttr.unlockByDefault = true;
                        padAttr.techGenre = TechGenre.Construction;
                        padAttr.recipeData = padRecipe;
                        AeAirdropPadAttr = padAttr;

                        gc.terrainObjectAttrDic[CUSTOM_AIRDROP_PAD_ATTR_ID] = padAttr;
                        if (gc.terrainObjectPrefabDic != null && gc.defaultTerrainObjectPrefab != null)
                            gc.terrainObjectPrefabDic[CUSTOM_AIRDROP_PAD_ATTR_ID] = gc.defaultTerrainObjectPrefab;

                        if (gc.allTerrainObjectRecipeList != null)
                        {
                            bool exists = false;
                            for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                            {
                                if (gc.allTerrainObjectRecipeList[i] != null && gc.allTerrainObjectRecipeList[i].itemId == CUSTOM_AIRDROP_PAD_ATTR_ID)
                                {
                                    gc.allTerrainObjectRecipeList[i] = padRecipe;
                                    exists = true;
                                    break;
                                }
                            }
                            if (!exists) gc.allTerrainObjectRecipeList.Add(padRecipe);
                        }

                        if (gc.terrainObjectAttrTechGenreDic != null)
                        {
                            foreach (var genre in new TechGenre[] { TechGenre.Construction, TechGenre.Electricity })
                            {
                                if (gc.terrainObjectAttrTechGenreDic.ContainsKey(genre))
                                {
                                    var list = gc.terrainObjectAttrTechGenreDic[genre];
                                    if (list != null)
                                    {
                                        bool hasPad = false;
                                        for (int i = 0; i < list.Count; i++)
                                        {
                                            if (list[i] != null && list[i].id == CUSTOM_AIRDROP_PAD_ATTR_ID)
                                            {
                                                list[i] = padAttr;
                                                hasPad = true;
                                                break;
                                            }
                                        }
                                        if (!hasPad) list.Add(padAttr);
                                    }
                                }
                            }
                        }
                    }
                }

                // 2) 注册特殊装备：【空投战术呼叫器】
                if (needCaller)
                {
                    ItemAttr cloneItemBase = im.GetItemAttrById(1093) ?? im.GetItemAttrById(1086) ?? im.GetItemAttrById(1092);
                    if (cloneItemBase == null)
                    {
                        foreach (int id in sortedItemIds)
                        {
                            if (id <= 0 || id == AirdropCallerItemId) continue;
                            var candidate = im.GetItemAttrById(id);
                            if (candidate != null && !candidate.isMissingMod && candidate.itemType == ItemType.Material && candidate.itemSize.x == 1 && candidate.itemSize.y == 1)
                            {
                                cloneItemBase = candidate;
                                break;
                            }
                        }
                    }
                    if (cloneItemBase == null && sortedItemIds.Count > 0)
                        cloneItemBase = im.GetItemAttrById(sortedItemIds[0]);

                    if (cloneItemBase != null)
                    {
                        ItemAttr callerAttr = AeAirdropCallerAttr;
                        if (callerAttr == null)
                        {
                            callerAttr = UnityEngine.Object.Instantiate<ItemAttr>(cloneItemBase);
                            callerAttr.hideFlags = HideFlags.HideAndDontSave;
                        }
                        callerAttr.modGuid = AIRDROP_CALLER_MOD_KEY;
                        callerAttr.itemId = AirdropCallerItemId;
                        callerAttr.isMissingMod = false;
                        callerAttr.hiddenItem = false;
                        callerAttr.generateItemInRoom = false;
                        callerAttr.generateItemInField = false;
                        callerAttr.generateItemInCoastFloat = 0f;
                        callerAttr.unlockByDefault = true;
                        callerAttr.itemType = ItemType.Material;
                        callerAttr.itemSize = new Vector2Int(1, 2);
                        callerAttr.stackNumber = 1;
                        callerAttr.maxGenerationNumber = 1;
                        callerAttr.weight = 0.6f;
                        callerAttr.itemPrice = 180f;

                        var feats = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                        feats.Add(ItemFeatureType.SpecialEquipment);
                        callerAttr.itemFeatures = feats;

                        var cfgs = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                        var cfg = new ItemFeatureConfigData();
                        cfg.featureType = ItemFeatureType.SpecialEquipment;
                        cfg.itemFeatureClassName = "ItemFeature";
                        cfg.ItemFeatureFieldConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData.ItemFeatureFieldConfigData>();
                        cfgs.Add(cfg);
                        callerAttr.itemFeatureConfigDatas = cfgs;
                        callerAttr.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                        try { callerAttr.InitItemAttr(); } catch { }

                        SyncCallerAttrLocalizationStrings(callerAttr);

                        // 配方：同时允许徒手/工作台制作，避免前置科技卡死
                        var cReq = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                        var cSum = new List<string>();
                        var cUsed = new HashSet<int>();
                        int idPlastic = FindMaterialItemId(im, sortedItemIds, new string[] { "塑料", "塑胶" }, new string[] { "Plastic", "Polymer" });
                        int idScrap = FindMaterialItemId(im, sortedItemIds, new string[] { "废金属", "金属碎片", "废铁", "铁" }, new string[] { "Scrap", "Metal", "Iron" });
                        AddRecipeRequirement(im, cReq, cSum, cUsed, idElec, 2f);
                        AddRecipeRequirement(im, cReq, cSum, cUsed, idWire, 3f);
                        AddRecipeRequirement(im, cReq, cSum, cUsed, idPlastic >= 0 ? idPlastic : idScrap, 3f);
                        if (cReq.Count == 0 && sortedItemIds.Count > 1)
                            AddRecipeRequirement(im, cReq, cSum, cUsed, sortedItemIds[1], 3f);

                        var rWorkbench = new RecipeData();
                        rWorkbench.itemId = AirdropCallerItemId;
                        rWorkbench.outputItemNumber = 1;
                        rWorkbench.craftPlatform = CraftPlatform.workbench;
                        rWorkbench.craftTime = 5f / 1440f;
                        rWorkbench.fatigueCost = 2f;
                        rWorkbench.iqReqiared = 0f;
                        rWorkbench.craftReqiared = 0f;
                        rWorkbench.craftDifficultyLevel = 0;
                        rWorkbench.recipeItems = cReq;

                        var rByhand = new RecipeData();
                        rByhand.itemId = AirdropCallerItemId;
                        rByhand.outputItemNumber = 1;
                        rByhand.craftPlatform = CraftPlatform.byhand;
                        rByhand.craftTime = 6f / 1440f;
                        rByhand.fatigueCost = 3f;
                        rByhand.iqReqiared = 0f;
                        rByhand.craftReqiared = 0f;
                        rByhand.craftDifficultyLevel = 0;
                        rByhand.recipeItems = cReq;

                        var rAry = new Il2CppReferenceArray<RecipeData>(2);
                        rAry[0] = rWorkbench;
                        rAry[1] = rByhand;
                        callerAttr.recipeDataAry = rAry;

                        AeAirdropCallerAttr = callerAttr;
                        im.itemAttrDic[AirdropCallerItemId] = callerAttr;
                        try { im._missingModCache?.Remove(AirdropCallerItemId); } catch { }
                        try { im._unresolvedIdLogged?.Remove(AirdropCallerItemId); } catch { }
                        if (LegacyBrokenCallerItemId != 0 && LegacyBrokenCallerItemId != AirdropCallerItemId)
                        {
                            try { im._missingModCache?.Remove(LegacyBrokenCallerItemId); } catch { }
                            try { im._unresolvedIdLogged?.Remove(LegacyBrokenCallerItemId); } catch { }
                        }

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
                                    if (tList[i] != null && tList[i].itemId == AirdropCallerItemId) { tList[i] = callerAttr; found = true; break; }
                                }
                                if (!found) tList.Add(callerAttr);
                            }
                        }

                        if (im.itemFeatureAttrDic != null)
                        {
                            if (!im.itemFeatureAttrDic.ContainsKey(ItemFeatureType.SpecialEquipment))
                                im.itemFeatureAttrDic[ItemFeatureType.SpecialEquipment] = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
                            var fList = im.itemFeatureAttrDic[ItemFeatureType.SpecialEquipment];
                            if (fList != null)
                            {
                                bool found = false;
                                for (int i = 0; i < fList.Count; i++)
                                {
                                    if (fList[i] != null && fList[i].itemId == AirdropCallerItemId) { fList[i] = callerAttr; found = true; break; }
                                }
                                if (!found) fList.Add(callerAttr);
                            }
                        }

                        try { im.RegisterModRecipes(callerAttr); } catch { }

                        if (im.allRecipeList != null)
                        {
                            int wbIdx = -1, bhIdx = -1;
                            for (int i = 0; i < im.allRecipeList.Count; i++)
                            {
                                var rc = im.allRecipeList[i];
                                if (rc == null || rc.itemId != AirdropCallerItemId) continue;
                                if (rc.craftPlatform == CraftPlatform.workbench) wbIdx = i;
                                else if (rc.craftPlatform == CraftPlatform.byhand) bhIdx = i;
                            }
                            if (wbIdx >= 0) im.allRecipeList[wbIdx] = rWorkbench; else im.allRecipeList.Add(rWorkbench);
                            if (bhIdx >= 0) im.allRecipeList[bhIdx] = rByhand; else im.allRecipeList.Add(rByhand);
                        }

                        ModSpriteRegistry.Register(AirdropCallerItemId, "Main", _airdropCallerSprite);
                        ModSpriteRegistry.RegisterPPU(AirdropCallerItemId, 48);
                        try { ItemManager.ClearItemDataSpriteCache(); } catch { }
                        UnlockAirdropCallerRecipeForPlayer();
                    }
                }

                bool padOkNow = !gcReady || (AeAirdropPadAttr != null && gc.terrainObjectAttrDic.ContainsKey(CUSTOM_AIRDROP_PAD_ATTR_ID));
                bool callerOkNow = !imReady || (AeAirdropCallerAttr != null && im.itemAttrDic.ContainsKey(AirdropCallerItemId));
                bool wasInjected = _airdropContentInjected;
                _airdropContentInjected = (gcReady && imReady && padOkNow && callerOkNow);
                if (_airdropContentInjected && (!wasInjected || needPad || needCaller))
                {
                    AETerminalPlugin.LogSource.LogInfo($"[SmartTerminal] 已注入空投系统建筑【重型空投调度台】(ID={CUSTOM_AIRDROP_PAD_ATTR_ID}) 与特殊装备【空投战术呼叫器】(ID={AirdropCallerItemId})。");
                }
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] EnsureAirdropContentInjectedImmediate 异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private void SyncCallerAttrLocalizationStrings(ItemAttr callerAttr)
        {
            if (callerAttr == null) return;
            string n = GetLocalizedAirdropCallerName();
            string d = GetLocalizedAirdropCallerPlainDescription();
            callerAttr.itemName = n;
            callerAttr.modLocaleName = n;
            callerAttr.itemDescription = d;
            callerAttr.modLocaleDescription = d;
            callerAttr.itemName_Runtime = n;
            callerAttr.itemDescription_WithLanguage = d;
            callerAttr.runtimeItemDescription = d;
            try
            {
                string langCode = s_effectiveLang == 3 ? "en" : (s_effectiveLang == 2 ? "zh-TW" : "zh-CN");
                var loc = new ModLocaleData();
                loc.langCode = langCode;
                loc.modGuid = AIRDROP_CALLER_MOD_KEY;
                loc.itemName = n;
                loc.itemDescription = d;
                ModLocaleManager.UpdateCache(AIRDROP_CALLER_MOD_KEY, loc);
            }
            catch { }
            try { callerAttr.InvalidateDescriptionCache(); } catch { }
        }

        [HideFromIl2Cpp]
        private void UnlockAirdropCallerRecipeForPlayer()
        {
            if (AirdropCallerItemId == 0) return;
            try
            {
                var gc = GameController.instance;
                var p = gc != null ? gc.playerCharacter : null;
                var cd = p != null ? p.characterData : null;
                var ul = cd != null ? cd.unlockedCraftItems : null;
                if (ul != null && !ul.Contains(AirdropCallerItemId))
                {
                    ul.Add(AirdropCallerItemId);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void OnAirdropLanguageChanged()
        {
            try
            {
                if (AeAirdropPadAttr != null)
                {
                    AeAirdropPadAttr.chineseName = GetLocalizedAirdropPadBuildingName();
                    AeAirdropPadAttr.englishName = "Heavy Airdrop Dispatch Pad";
                    AeAirdropPadAttr.chineseDescription = GetLocalizedAirdropPadDescription();
                }
                if (AeAirdropCallerAttr != null)
                {
                    SyncCallerAttrLocalizationStrings(AeAirdropCallerAttr);
                }
                if (InteractManager.instance != null && InteractManager.instance.interactObjectDataList != null)
                {
                    var list = InteractManager.instance.interactObjectDataList;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var iod = list[i];
                        if (iod == null || iod.interactObject == null) continue;
                        var go = iod.interactObject.TryCast<GameObject>();
                        if (go == null) continue;
                        var tobj = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
                        TryInjectAirdropCardInteract(iod, go, tobj);
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void InvalidateAirdropHeaderRectFrames()
        {
            _podReturnHeaderBtnFrame = -10;
        }

        // ==========================================
        // 2. 调度台管理、绑定与连线
        // ==========================================
        [HideFromIl2Cpp]
        private void OnAirdropPadTerrainInitialized(TerrainObject obj)
        {
            if (obj == null) return;
            IntPtr ptr = obj.Pointer;
            _padVisualAppliedPtrs.Remove(ptr);
            _padInteractLangByPtr.Remove(ptr);
            _padBindActionsByPtr.Remove(ptr);
            _padDismantleActionsByPtr.Remove(ptr);

            bool found = false;
            for (int i = 0; i < _airdropPadRegistry.Count; i++)
            {
                if (_airdropPadRegistry[i] != null && _airdropPadRegistry[i].Pointer == ptr) { found = true; break; }
            }
            if (!found) _airdropPadRegistry.Add(obj);

            ApplyAirdropPadVisualIfNeeded(obj);
        }

        [HideFromIl2Cpp]
        private void OnAirdropPadTopologyChanged(TerrainObject changedObj, IntPtr ptr, bool isRemoved, bool isBuildFinish = false)
        {
            if (isRemoved)
            {
                _padVisualAppliedPtrs.Remove(ptr);
                _padInteractLangByPtr.Remove(ptr);
                _padBindActionsByPtr.Remove(ptr);
                _padDismantleActionsByPtr.Remove(ptr);
                DestroyParkedPadDrone(ptr);
                LineRenderer lr;
                if (_padWireByPtr.TryGetValue(ptr, out lr))
                {
                    if (lr != null && lr.gameObject != null) UnityEngine.Object.Destroy(lr.gameObject);
                    _padWireByPtr.Remove(ptr);
                }
                for (int i = _airdropPadRegistry.Count - 1; i >= 0; i--)
                {
                    if (_airdropPadRegistry[i] == null || _airdropPadRegistry[i].Pointer == ptr)
                        _airdropPadRegistry.RemoveAt(i);
                }
            }
            else if (changedObj != null)
            {
                if (isBuildFinish)
                {
                    try
                    {
                        if (InteractManager.instance != null && changedObj.gameObject != null)
                            InteractManager.instance.RemoveInteract(changedObj.gameObject);
                    }
                    catch { }
                }
                OnAirdropPadTerrainInitialized(changedObj);
            }
        }

        [HideFromIl2Cpp]
        private void DestroyParkedPadDrone(IntPtr ptr)
        {
            ParkedPadDroneVisual dv;
            if (_padDroneByPtr.TryGetValue(ptr, out dv))
            {
                if (dv != null)
                {
                    dv.Rig3D?.Dispose();
                    dv.Rig3D = null;
                    if (dv.RootGo != null) UnityEngine.Object.Destroy(dv.RootGo);
                }
                _padDroneByPtr.Remove(ptr);
            }
        }

        [HideFromIl2Cpp]
        private void DestroyAllParkedPadDrones()
        {
            foreach (var kv in _padDroneByPtr)
            {
                if (kv.Value != null)
                {
                    kv.Value.Rig3D?.Dispose();
                    kv.Value.Rig3D = null;
                    if (kv.Value.RootGo != null)
                        UnityEngine.Object.Destroy(kv.Value.RootGo);
                }
            }
            _padDroneByPtr.Clear();
        }

        [HideFromIl2Cpp]
        private bool IsBuiltAirdropPad(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || obj.gameObject == null) return false;
            if (!obj.gameObject.activeInHierarchy || !obj.isInUse) return false;
            if (obj.objectData.objectAttrId != CUSTOM_AIRDROP_PAD_ATTR_ID) return false;
            if (obj.isDestroyed || obj.destroyedFlag) return false;
            if (IsTerrainObjectCurrentlyLifted(obj)) return false;
            return IsCompletedPlayerBuiltObject(obj);
        }

        [HideFromIl2Cpp]
        private TerrainObject FindLinkedTerminalForPad(TerrainObject padObj)
        {
            if (padObj == null || padObj.objectData == null) return null;
            int padZ = padObj.objectData.zLayer;
            Vector2 padPos = padObj.transform.position;
            TerrainObject best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < _terminalRegistry.Count; i++)
            {
                var term = _terminalRegistry[i];
                if (!IsBuiltAeTerminal(term)) continue;
                if (GetTerminalZ(term) != padZ) continue;
                float d = GetTerminalRangeMetric(term.transform.position, padPos);
                if (d <= MAX_CONTAINER_WIRE_RADIUS && d < bestDist)
                {
                    bestDist = d;
                    best = term;
                }
            }
            return best;
        }

        [HideFromIl2Cpp]
        public Sprite GetAirdropPadDirectionSprite(bool isBlueprint)
        {
            EnsureAirdropWorldSprites();
            return isBlueprint ? (_airdropPadBlueprintSprite ?? _airdropPadSprite) : _airdropPadSprite;
        }

        [HideFromIl2Cpp]
        public void OnAirdropPadBuildGhostCreated(TerrainObject ghost)
        {
            try
            {
                if (ghost == null || ghost.objectData == null || ghost.objectData.objectAttrId != CUSTOM_AIRDROP_PAD_ATTR_ID) return;
                EnsureAirdropWorldSprites();
                if (ghost.attr == null && AeAirdropPadAttr != null) ghost.attr = AeAirdropPadAttr;
                ghost.craftingColor = new Color(0.42f, 0.84f, 1.0f, 0.80f);
                ghost.defaultSpriteColor = Color.white;
                EnforceAirdropPadBlueprintOrBuiltVisual(ghost, IsTerrainObjectCurrentlyLifted(ghost));
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void EnforceAirdropPadBlueprintOrBuiltVisual(TerrainObject pad, bool isLiftedStep)
        {
            try
            {
                if (pad == null || pad.objectData == null || pad.objectData.objectAttrId != CUSTOM_AIRDROP_PAD_ATTR_ID) return;
                EnsureAirdropWorldSprites();
                var sr = pad.spriteRenderer;
                if (sr == null) return;

                bool lifted = isLiftedStep || IsTerrainObjectCurrentlyLifted(pad);
                bool finished = !lifted && IsCompletedPlayerBuiltObject(pad);
                SyncCustomBuildingCollider(pad, AeAirdropPadAttr, finished);

                if (lifted)
                {
                    _padVisualAppliedPtrs.Remove(pad.Pointer);
                    Sprite bpSp = _airdropPadBlueprintSprite ?? _airdropPadSprite;
                    if (bpSp != null && sr.sprite != bpSp) sr.sprite = bpSp;
                    if (pad.shadowObj != null || pad.outlineGO != null)
                        RefreshCustomBuildingShadowAfterSprite(pad, AeAirdropPadAttr, false);
                    Color cur = sr.color;
                    bool blockedRed = (cur.r > 0.70f && cur.g < 0.50f && cur.b < 0.50f);
                    sr.color = blockedRed
                        ? new Color(1.0f, 0.28f, 0.28f, 0.84f)
                        : new Color(0.45f, 0.86f, 1.0f, 0.84f);
                    return;
                }

                if (!finished)
                {
                    _padVisualAppliedPtrs.Remove(pad.Pointer);
                    Sprite bpSp = _airdropPadBlueprintSprite ?? _airdropPadSprite;
                    if (bpSp != null && sr.sprite != bpSp) sr.sprite = bpSp;
                    if (pad.shadowObj != null || pad.outlineGO != null)
                        RefreshCustomBuildingShadowAfterSprite(pad, AeAirdropPadAttr, false);
                    Color bpCol = new Color(0.42f, 0.82f, 1.0f, 0.78f);
                    pad.craftingColor = bpCol;
                    sr.color = bpCol;
                    return;
                }

                if (_airdropPadSprite != null && sr.sprite != _airdropPadSprite)
                    sr.sprite = _airdropPadSprite;

                if (!_padVisualAppliedPtrs.Contains(pad.Pointer))
                {
                    pad.defaultSpriteColor = Color.white;
                    sr.color = Color.white;
                    RefreshCustomBuildingShadowAfterSprite(pad, AeAirdropPadAttr, true);
                    _padVisualAppliedPtrs.Add(pad.Pointer);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void ApplyAirdropPadVisualIfNeeded(TerrainObject pad)
        {
            try
            {
                if (pad == null || pad.objectData == null) return;
                if (pad.objectData.objectAttrId != CUSTOM_AIRDROP_PAD_ATTR_ID) return;
                EnsureAirdropWorldSprites();
                if (pad.attr == null && AeAirdropPadAttr != null) pad.attr = AeAirdropPadAttr;
                if (pad.interactSqrRange < 14.44f) pad.interactSqrRange = 14.44f;
                if (pad.activeRange < 18f) pad.activeRange = 18f;
                EnforceAirdropPadBlueprintOrBuiltVisual(pad, IsTerrainObjectCurrentlyLifted(pad));
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void UpdateParkedDronesOnAirdropPads(HumanCharacterController player)
        {
            if (player == null || player.characterData == null) return;
            EnsureAirdropWorldSprites();
            Vector2 playerPos = player.transform.position;
            int playerZ = player.characterData.zLevel;

            bool missionDroneAirborne =
                _airdropStage == AirdropStage.BeaconWaiting ||
                _airdropStage == AirdropStage.DroneApproaching ||
                _airdropStage == AirdropStage.Mode2Warning ||
                _airdropStage == AirdropStage.Mode2PostThrowWait ||
                _airdropStage == AirdropStage.DroneDeparting ||
                _airdropStage == AirdropStage.Mode1Returning ||
                _mode1DroneDeparting;

            var activePadPtrs = new HashSet<IntPtr>();
            for (int i = 0; i < _airdropPadRegistry.Count; i++)
            {
                var pad = _airdropPadRegistry[i];
                if (pad == null || pad.gameObject == null) continue;
                IntPtr ptr = pad.Pointer;
                activePadPtrs.Add(ptr);

                if (!IsBuiltAirdropPad(pad) || pad.objectData.zLayer != playerZ)
                {
                    ParkedPadDroneVisual hideDv;
                    if (_padDroneByPtr.TryGetValue(ptr, out hideDv) && hideDv != null)
                    {
                        hideDv.Rig3D?.SetActive(false);
                        if (hideDv.RootGo != null && hideDv.RootGo.activeSelf) hideDv.RootGo.SetActive(false);
                    }
                    continue;
                }

                Vector2 padPos = pad.transform.position;
                if ((padPos - playerPos).sqrMagnitude > 1764f) // 42m
                {
                    ParkedPadDroneVisual farDv;
                    if (_padDroneByPtr.TryGetValue(ptr, out farDv) && farDv != null)
                    {
                        farDv.Rig3D?.SetActive(false);
                        if (farDv.RootGo != null && farDv.RootGo.activeSelf) farDv.RootGo.SetActive(false);
                    }
                    continue;
                }

                bool thisPadDroneOut = false;
                if (missionDroneAirborne)
                {
                    string pKey = GetTerrainObjectKey(pad);
                    if (!string.IsNullOrEmpty(_boundPadKey) && !string.IsNullOrEmpty(pKey))
                        thisPadDroneOut = (pKey == _boundPadKey);
                    else if (_hasBoundTerminal)
                        thisPadDroneOut = Vector2.Distance(padPos, _boundPadPos) < 1.5f;
                }

                if (thisPadDroneOut)
                {
                    ParkedPadDroneVisual outDv;
                    if (_padDroneByPtr.TryGetValue(ptr, out outDv) && outDv != null)
                    {
                        outDv.Rig3D?.SetActive(false);
                        if (outDv.RootGo != null && outDv.RootGo.activeSelf) outDv.RootGo.SetActive(false);
                    }
                    continue;
                }

                ParkedPadDroneVisual dv;
                if (!_padDroneByPtr.TryGetValue(ptr, out dv) || dv == null || dv.RootGo == null)
                {
                    dv = new ParkedPadDroneVisual();
                    dv.RootGo = new GameObject("AE_ParkedPadDrone");
                    dv.RootGo.hideFlags = HideFlags.HideAndDontSave;

                    var shGo = new GameObject("Shadow");
                    shGo.transform.SetParent(dv.RootGo.transform, false);
                    shGo.transform.localPosition = new Vector3(0f, -0.02f, 0f);
                    shGo.transform.localScale = new Vector3(1.02f, 0.72f, 1f);
                    dv.ShadowSr = shGo.AddComponent<SpriteRenderer>();
                    dv.ShadowSr.sprite = _heavyDroneShadowSprite;
                    dv.ShadowSr.color = new Color(0f, 0f, 0f, 0.62f);

                    var bodyGo = new GameObject("Body");
                    bodyGo.transform.SetParent(dv.RootGo.transform, false);
                    bodyGo.transform.localScale = new Vector3(0.76f, 0.76f, 1f);
                    dv.BodySr = bodyGo.AddComponent<SpriteRenderer>();
                    dv.BodySr.sprite = _heavyDroneSprite;
                    dv.RotorDeg = 22.5f;

                    dv.Rig3D = Drone3DRigInstance.TryCreate(
                        "heavy_skycrane",
                        "wasteland_olive",
                        dv.RootGo.transform,
                        worldQuadSize: 3.10f,
                        orthoHalfSize: 2.65f,
                        camFocusOffsetY: -0.25f,
                        rtPixels: 240,
                        renderInterval: 0.25f,
                        quadLocalPos: new Vector3(0f, 0.14f, 0f));
                    if (dv.Rig3D != null && dv.BodySr != null)
                        dv.BodySr.enabled = false;

                    _padDroneByPtr[ptr] = dv;
                }

                bool justActivated = !dv.RootGo.activeSelf;
                if (justActivated) dv.RootGo.SetActive(true);
                bool has3D = _enableDrone3DMode && dv.Rig3D != null;
                dv.Rig3D?.SetActive(has3D);
                dv.RootGo.transform.position = new Vector3(padPos.x, padPos.y, 0f);

                if (dv.BodySr != null)
                {
                    dv.BodySr.enabled = !has3D;
                    if (!has3D)
                    {
                        if (_heavyDroneSprite != null && dv.BodySr.sprite != _heavyDroneSprite)
                            dv.BodySr.sprite = _heavyDroneSprite;
                        dv.BodySr.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                    }
                }

                var padSr = pad.spriteRenderer;
                if (padSr != null)
                {
                    int layer = padSr.gameObject.layer;
                    int sLayerId = padSr.sortingLayerID;
                    int padOrder = padSr.sortingOrder;
                    if (dv.RootGo.layer != layer) dv.RootGo.layer = layer;
                    if (dv.ShadowSr != null)
                    {
                        if (dv.ShadowSr.gameObject.layer != layer) dv.ShadowSr.gameObject.layer = layer;
                        dv.ShadowSr.sortingLayerID = sLayerId;
                        dv.ShadowSr.sortingOrder = padOrder + 1;
                    }
                    if (dv.BodySr != null)
                    {
                        if (dv.BodySr.gameObject.layer != layer) dv.BodySr.gameObject.layer = layer;
                        dv.BodySr.sortingLayerID = sLayerId;
                        dv.BodySr.sortingOrder = padOrder + 6;
                    }
                    dv.Rig3D?.SyncSorting(layer, sLayerId, padOrder + 6);
                }
                else
                {
                    int pOrder = SyncAirdropWorldEntityLayer(dv.RootGo, 6, true);
                    if (dv.ShadowSr != null) dv.ShadowSr.sortingOrder = pOrder + 1;
                    if (dv.BodySr != null) dv.BodySr.sortingOrder = pOrder + 6;
                    if (dv.Rig3D != null)
                    {
                        int layer = dv.RootGo.layer;
                        int sLayerId = dv.ShadowSr != null ? dv.ShadowSr.sortingLayerID : 0;
                        dv.Rig3D.SyncSorting(layer, sLayerId, pOrder + 6);
                    }
                }

                if (has3D)
                {
                    const float parkedAng = -132f;
                    Vector2 parkedDir = new Vector2(Mathf.Cos(parkedAng * Mathf.Deg2Rad), Mathf.Sin(parkedAng * Mathf.Deg2Rad));
                    dv.Rig3D.SetQuadLocalPosition(new Vector3(0f, 0.14f, 0f));
                    dv.Rig3D.UpdatePoseAndRender(
                        parkedDir,
                        0f,
                        0f,
                        dv.RotorDeg,
                        0f,
                        false,
                        Time.unscaledTime,
                        forceRenderNow: !dv.PoseRenderedOnce || justActivated);
                    dv.PoseRenderedOnce = true;
                }
                else if (justActivated)
                {
                    dv.PoseRenderedOnce = false;
                }
            }

            if (_padDroneByPtr.Count > activePadPtrs.Count)
            {
                var stale = new List<IntPtr>();
                foreach (var kv in _padDroneByPtr)
                {
                    if (!activePadPtrs.Contains(kv.Key)) stale.Add(kv.Key);
                }
                for (int i = 0; i < stale.Count; i++) DestroyParkedPadDrone(stale[i]);
            }
        }

        [HideFromIl2Cpp]
        private void MaintainNearbyAirdropPads(Vector2 playerPos)
        {
            try
            {
                bool refreshWires = Time.unscaledTime - _lastPadVisualRefreshTime >= 0.45f;
                if (refreshWires) _lastPadVisualRefreshTime = Time.unscaledTime;

                for (int i = _airdropPadRegistry.Count - 1; i >= 0; i--)
                {
                    var pad = _airdropPadRegistry[i];
                    if (pad == null || pad.gameObject == null)
                    {
                        _airdropPadRegistry.RemoveAt(i);
                        continue;
                    }
                    if (!IsBuiltAirdropPad(pad))
                    {
                        ApplyAirdropPadVisualIfNeeded(pad);
                        LineRenderer offLr;
                        if (_padWireByPtr.TryGetValue(pad.Pointer, out offLr) && offLr != null)
                            offLr.gameObject.SetActive(false);
                        continue;
                    }

                    ApplyAirdropPadVisualIfNeeded(pad);
                    float d = Vector2.Distance(playerPos, pad.transform.position);
                    if (d <= 3.8f) pad.isPlayerInRange = true;
                    if (d <= 6f) EnsureAirdropPadInteractRegistered(pad);

                    if (refreshWires)
                    {
                        var term = FindLinkedTerminalForPad(pad);
                        UpdatePadToTerminalWire(pad, term);
                        if (term != null && Time.unscaledTime - _lastAutoBaseScanTime >= 3.0f)
                        {
                            _lastAutoBaseScanTime = Time.unscaledTime;
                            string gid, mid, wlbl;
                            bool isRem;
                            GetCurrentWorldAndMapIdentity(out gid, out mid, out wlbl, out isRem);
                            if (!isRem && !string.IsNullOrEmpty(gid) && !string.IsNullOrEmpty(mid))
                            {
                                UpsertSavedHomeBase(gid, mid, wlbl, GetTerrainObjectKey(term), GetTerrainObjectKey(pad), term.transform.position, GetTerminalZ(term), false);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void UpdatePadToTerminalWire(TerrainObject pad, TerrainObject term)
        {
            try
            {
                IntPtr ptr = pad.Pointer;
                LineRenderer lr;
                if (term == null || _hideSensorWires || GetTerminalZ(term) != (GameController.instance?.playerCharacter?.characterData?.zLevel ?? 0))
                {
                    if (_padWireByPtr.TryGetValue(ptr, out lr) && lr != null) lr.gameObject.SetActive(false);
                    return;
                }

                if (!_padWireByPtr.TryGetValue(ptr, out lr) || lr == null)
                {
                    var go = new GameObject("AE_AirdropPadWire");
                    go.hideFlags = HideFlags.HideAndDontSave;
                    lr = go.AddComponent<LineRenderer>();
                    lr.useWorldSpace = true;
                    lr.positionCount = 2;
                    lr.startWidth = 0.055f;
                    lr.endWidth = 0.055f;
                    var mat = new Material(Shader.Find("Sprites/Default"));
                    mat.hideFlags = HideFlags.HideAndDontSave;
                    lr.material = mat;
                    _pinnedAirdropAssets.Add(mat);
                    lr.sortingOrder = 4;
                    _padWireByPtr[ptr] = lr;
                }
                if (!lr.gameObject.activeSelf) lr.gameObject.SetActive(true);
                Color col = new Color(0.95f, 0.56f, 0.16f, 0.85f);
                lr.startColor = new Color(0.22f, 0.85f, 0.95f, 0.85f);
                lr.endColor = col;
                Vector3 a = term.transform.position + new Vector3(0f, -0.10f, 0f);
                Vector3 b = pad.transform.position + new Vector3(0f, -0.10f, 0f);
                lr.SetPosition(0, a);
                lr.SetPosition(1, b);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private InteractManager.InteractDelegate GetOrCreatePadBindAction(TerrainObject pad)
        {
            IntPtr ptr = pad.Pointer;
            InteractManager.InteractDelegate act;
            if (!_padBindActionsByPtr.TryGetValue(ptr, out act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => { BindCallerToPad(pad); });
                _padBindActionsByPtr[ptr] = act;
            }
            return act;
        }

        [HideFromIl2Cpp]
        private InteractManager.InteractDelegate GetOrCreatePadDismantleAction(TerrainObject pad)
        {
            IntPtr ptr = pad.Pointer;
            InteractManager.InteractDelegate act;
            if (!_padDismantleActionsByPtr.TryGetValue(ptr, out act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => { DismantleAirdropPadSafely(pad); });
                _padDismantleActionsByPtr[ptr] = act;
            }
            return act;
        }

        [HideFromIl2Cpp]
        private void EnsureAirdropPadInteractRegistered(TerrainObject pad)
        {
            try
            {
                if (pad == null || !IsBuiltAirdropPad(pad) || InteractManager.instance == null) return;
                GameObject go = pad.gameObject;
                if (go == null) return;
                IntPtr ptr = pad.Pointer;

                bool hasData = InteractManager.instance.HasInteractData(go);
                int readyLang;
                if (hasData && _padInteractLangByPtr.TryGetValue(ptr, out readyLang) && readyLang == s_effectiveLang)
                    return;

                if (!hasData)
                {
                    try { pad.TryAddDismantleInteract(); } catch { }
                    hasData = InteractManager.instance.HasInteractData(go);
                }

                if (!hasData)
                {
                    var iod = new InteractObjectData();
                    iod.interactObject = go;
                    iod.interactType = InteractType.TerrainObject;
                    iod.interactRange = 3.8f;
                    iod.maxPlayerInteractRange = 4.2f;
                    iod.mouseInteractRange = 4.0f;
                    iod.inSightInteractFlag = false;
                    iod.outOfRangeHint = false;
                    iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

                    var bindData = new InteractData();
                    bindData.interactStr = L("绑定【空投战术呼叫器】至终端", "綁定【空投戰術呼叫器】至終端", "Bind Airdrop Caller to Terminal");
                    bindData.interactButtonName = GetInteractButtonName();
                    bindData.holdingTime = 0f;
                    bindData.interactObjectTemp = go;
                    bindData.interactAction = GetOrCreatePadBindAction(pad);
                    iod.interactDataList.Add(bindData);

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
                            if (iod == null || iod.interactObject == null) continue;
                            var iGo = iod.interactObject.TryCast<GameObject>();
                            if (iGo != null && iGo.Pointer == go.Pointer)
                            {
                                TryInjectAirdropCardInteract(iod, go, pad);
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private bool TryInjectAirdropCardInteract(InteractObjectData iod, GameObject go, TerrainObject terrainObj)
        {
            if (iod == null || go == null || iod.interactDataList == null) return false;

            // A. 空投调度台
            if (terrainObj != null && terrainObj.objectData != null && terrainObj.objectData.objectAttrId == CUSTOM_AIRDROP_PAD_ATTR_ID)
            {
                if (!IsBuiltAirdropPad(terrainObj)) return true;

                if (iod.interactRange < 3.8f) iod.interactRange = 3.8f;
                if (iod.maxPlayerInteractRange < 4.2f) iod.maxPlayerInteractRange = 4.2f;
                if (iod.mouseInteractRange < 4.0f) iod.mouseInteractRange = 4.0f;
                iod.inSightInteractFlag = false;
                iod.outOfRangeHint = false;

                var linked = FindLinkedTerminalForPad(terrainObj);
                string bindStr = linked != null
                    ? L("绑定【空投战术呼叫器】至终端", "綁定【空投戰術呼叫器】至終端", "Bind Airdrop Caller to Terminal")
                    : L("绑定呼叫器（需建在终端10米内）", "綁定呼叫器（需建在終端10米內）", "Bind Caller (Place <=10m of Terminal)");
                string disStr = L($"拆除{GetLocalizedAirdropPadBuildingName()}", $"拆除{GetLocalizedAirdropPadBuildingName()}", "Dismantle Heavy Airdrop Dispatch Pad");

                int bindIdx = -1;
                bool hasDis = false;
                var bindAct = GetOrCreatePadBindAction(terrainObj);
                for (int i = 0; i < iod.interactDataList.Count; i++)
                {
                    var d = iod.interactDataList[i];
                    if (d == null || d.interactStr == null) continue;
                    bool isDis = d.interactStr.Contains("拆除") || d.interactStr.IndexOf("Dismantle", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isDis)
                    {
                        hasDis = true;
                        d.interactStr = disStr;
                        d.interactButtonName = GetDismantleButtonName();
                        if (d.holdingTime < 0.8f) d.holdingTime = 1.0f;
                        d.interactObjectTemp = go;
                        d.interactAction = GetOrCreatePadDismantleAction(terrainObj);
                    }
                    else if (d.interactStr.Contains("绑定") || d.interactStr.Contains("綁定") || d.interactStr.IndexOf("Bind", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        bindIdx = i;
                        d.interactStr = bindStr;
                        d.interactButtonName = GetInteractButtonName();
                        d.holdingTime = 0f;
                        d.interactObjectTemp = go;
                        d.interactAction = bindAct;
                    }
                }
                if (bindIdx > 0)
                {
                    var item = iod.interactDataList[bindIdx];
                    iod.interactDataList.RemoveAt(bindIdx);
                    iod.interactDataList.Insert(0, item);
                }
                else if (bindIdx < 0)
                {
                    var d = new InteractData();
                    d.interactStr = bindStr;
                    d.interactButtonName = GetInteractButtonName();
                    d.holdingTime = 0f;
                    d.interactObjectTemp = go;
                    d.interactAction = bindAct;
                    iod.interactDataList.Insert(0, d);
                }
                if (!hasDis)
                {
                    var dd = new InteractData();
                    dd.interactStr = disStr;
                    dd.interactButtonName = GetDismantleButtonName();
                    dd.holdingTime = 1.0f;
                    dd.interactObjectTemp = go;
                    dd.interactAction = GetOrCreatePadDismantleAction(terrainObj);
                    iod.interactDataList.Add(dd);
                }
                _padInteractLangByPtr[terrainObj.Pointer] = s_effectiveLang;
                return true;
            }

            // B. 已降落的物资空投舱
            var hitPod = FindSupplyPodByGameObject(go);
            if (hitPod != null)
            {
                iod.interactRange = 3.8f;
                iod.maxPlayerInteractRange = 4.2f;
                iod.mouseInteractRange = 4.0f;
                iod.inSightInteractFlag = false;
                iod.outOfRangeHint = false;
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private bool TryInjectAirdropInteractOptions(ToolSelectData selectData, GameObject targetGo)
        {
            if (selectData == null || targetGo == null) return false;

            // A. 已降落物资空投舱右键/T菜单
            var hitPod = FindSupplyPodByGameObject(targetGo);
            if (hitPod != null)
            {
                var capturedPod = hitPod;
                if (!capturedPod.ReturnExpired)
                {
                    AddToolOption(selectData, L("打开空投物资舱（取出补给/放入返航战利品）", "打開空投物資艙（取出補給/放入返航戰利品）", "Open Supply Pod (Loot / Load Return Cargo)"), td =>
                    {
                        if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                        OpenLandedSupplyPod(capturedPod);
                    });
                    AddToolOption(selectData, L("▲ 装仓返航（召唤无人机把舱内物资寄回基地终端）", "▲ 裝倉返航（召喚無人機把艙內物資寄回基地終端）", "▲ Return Pod to Base Terminal"), td =>
                    {
                        if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                        TriggerSupplyPodReturnFlight(capturedPod);
                    });
                }
                else
                {
                    AddToolOption(selectData, L("打开重型空投物资舱（返航已过期 · 仅限取回物资）", "打開重型空投物資艙（返航已過期 · 僅限取回物資）", "Open Supply Pod (Expired · Loot Only)"), td =>
                    {
                        if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                        OpenLandedSupplyPod(capturedPod);
                    });
                }
                return true;
            }

            // B. 重型空投调度台右键/T菜单
            TerrainObject tobj = targetGo.GetComponent<TerrainObject>() ?? targetGo.GetComponentInParent<TerrainObject>();
            if (tobj != null && tobj.objectData != null && tobj.objectData.objectAttrId == CUSTOM_AIRDROP_PAD_ATTR_ID && IsBuiltAirdropPad(tobj))
            {
                var pad = tobj;
                AddToolOption(selectData, L("绑定身上的【空投战术呼叫器】至此调度台", "綁定身上的【空投戰術呼叫器】至此調度台", "Bind Carried Airdrop Caller Here"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    BindCallerToPad(pad);
                });
                AddToolOption(selectData, L("打开空投配装台与冷却设置", "打開空投配裝台與冷卻設定", "Open Airdrop Loadout & Cooldown Settings"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    OpenAirdropConsoleAtPad(pad);
                });
                int curPodTier = GetCurrentPodTier();
                if (curPodTier < MAX_POD_TIER)
                {
                    int nc, nr, ns;
                    string nl;
                    GetPodTierLayout(curPodTier + 1, out nc, out nr, out ns, out nl);
                    AddToolOption(selectData,
                        L($"升级空投补给舱 (Lv.{curPodTier}→Lv.{curPodTier + 1} · {nl}={ns}槽)",
                          $"升級空投補給艙 (Lv.{curPodTier}→Lv.{curPodTier + 1} · {nl}={ns}槽)",
                          $"Upgrade Supply Pod (Lv.{curPodTier}→Lv.{curPodTier + 1} · {nl}={ns} slots)"),
                        td =>
                        {
                            if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                            _airdropMode = AirdropMode.Supply;
                            OpenAirdropConsoleAtPad(pad);
                        });
                }
                int curTactTier = GetCurrentTacticalTier();
                if (curTactTier < MAX_TACTICAL_TIER)
                {
                    float nextTactEta = TACTICAL_TIER_MAX_ETA[Mathf.Clamp(curTactTier, 0, MAX_TACTICAL_TIER - 1)];
                    AddToolOption(selectData,
                        L($"升级火力引擎 (Lv.{curTactTier}→Lv.{curTactTier + 1} · 最远{nextTactEta:0.#}秒)",
                          $"升級火力引擎 (Lv.{curTactTier}→Lv.{curTactTier + 1} · 最遠{nextTactEta:0.#}秒)",
                          $"Upgrade Strike Engine (Lv.{curTactTier}→Lv.{curTactTier + 1} · Max {nextTactEta:0.#}s)"),
                        td =>
                        {
                            if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                            _airdropMode = AirdropMode.Tactical;
                            OpenAirdropConsoleAtPad(pad);
                        });
                }
                AddToolOption(selectData, L($"拆除{GetLocalizedAirdropPadBuildingName()}（返还材料）", $"拆除{GetLocalizedAirdropPadBuildingName()}（返還材料）", "Dismantle Dispatch Pad (Refund)"), td =>
                {
                    if (ToolSelectPanel.instance != null) ToolSelectPanel.instance.ClosePanel(false);
                    DismantleAirdropPadSafely(pad);
                });
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void DismantleAirdropPadSafely(TerrainObject padObj)
        {
            if (padObj == null || !IsBuiltAirdropPad(padObj)) return;
            try
            {
                IntPtr ptr = padObj.Pointer;
                LineRenderer lr;
                if (_padWireByPtr.TryGetValue(ptr, out lr))
                {
                    if (lr != null && lr.gameObject != null) UnityEngine.Object.Destroy(lr.gameObject);
                    _padWireByPtr.Remove(ptr);
                }
                _airdropPadRegistry.Remove(padObj);
                padObj.PlayerDismantleInteract(padObj.gameObject);
                ShowToast(L(
                    $"已拆除【{GetLocalizedAirdropPadBuildingName()}】，建造材料已返还！",
                    $"已拆除【{GetLocalizedAirdropPadBuildingName()}】，建造材料已返還！",
                    "Dismantled Heavy Airdrop Dispatch Pad and refunded materials!"
                ), 3.0f);
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] 拆除空投调度台异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        private List<ItemData> CollectPlayerAirdropCallerItems()
        {
            var res = new List<ItemData>();
            if (AirdropCallerItemId == 0) return res;
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            var cd = p != null ? p.characterData : null;
            if (cd == null) return res;

            var eq = cd.characterEquipmentData;
            if (eq != null && eq.specialEquipmentItemData != null && eq.specialEquipmentItemData.itemId == AirdropCallerItemId)
                res.Add(eq.specialEquipmentItemData);

            var invs = new List<InventoryData>();
            CollectPlayerCarryInventoriesForAirdrop(invs);
            for (int i = 0; i < invs.Count; i++)
            {
                var list = invs[i]?.itemList;
                if (list == null) continue;
                for (int j = 0; j < list.Count; j++)
                {
                    var it = list[j];
                    if (it != null && it.itemId == AirdropCallerItemId && !res.Contains(it))
                        res.Add(it);
                }
            }
            return res;
        }

        [HideFromIl2Cpp]
        private void CollectPlayerCarryInventoriesForAirdrop(List<InventoryData> dst)
        {
            var p = GameController.instance?.playerCharacter;
            var cd = p?.characterData;
            if (cd == null) return;
            if (cd.inventoryData != null && !dst.Contains(cd.inventoryData)) dst.Add(cd.inventoryData);
            var bp = cd.characterEquipmentData?.backpackItemData?.inventoryData;
            if (bp != null && !dst.Contains(bp)) dst.Add(bp);
        }

        [HideFromIl2Cpp]
        private void PlayUiSfx(AudioClip clip)
        {
            try
            {
                if (clip != null && AudioController.instance != null)
                    AudioController.instance.PlayUI(clip);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void PlayWorldSfx(AudioClip clip, Vector2 pos, float vol = 0.85f)
        {
            try
            {
                if (clip != null && AudioController.instance != null)
                    AudioController.instance.PlayAudioclip3D(clip, new Vector3(pos.x, pos.y, 0f), 0f, vol);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void GetCurrentWorldAndMapIdentity(out string gameId, out string mapId, out string worldLabel, out bool isRemoteClient)
        {
            gameId = "";
            mapId = "";
            worldLabel = "";
            isRemoteClient = false;
            try
            {
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                {
                    isRemoteClient = true;
                    gameId = REMOTE_HOST_GAME_ID;
                    var rGd = GameController.instance != null ? GameController.instance.gameData : null;
                    mapId = rGd?.mapData?.mapId ?? rGd?.mapConfigData?.mapId ?? "";
                    worldLabel = L("当前联机房间", "當前連線房間", "Current Co-op Room");
                    return;
                }

                var gd = GameController.instance != null ? GameController.instance.gameData : null;
                if (gd != null)
                {
                    gameId = gd.id ?? "";
                    mapId = gd.mapData?.mapId ?? gd.mapConfigData?.mapId ?? "";
                    string mName = gd.mapConfigData != null ? gd.mapConfigData.mapName : null;
                    string cName = gd.playerData != null ? gd.playerData.characterName : null;
                    string islandSuffix = "";
                    try
                    {
                        if (gd.isStoryMode && gd.storyModeData != null && gd.storyModeData.islandList != null)
                        {
                            for (int i = 0; i < gd.storyModeData.islandList.Count; i++)
                            {
                                var isl = gd.storyModeData.islandList[i];
                                if (isl != null && isl.islandIndex == gd.activeIslandIndex && !string.IsNullOrEmpty(isl.islandName))
                                {
                                    islandSuffix = "·" + isl.islandName;
                                    break;
                                }
                            }
                        }
                        else if (gd.isOnSecondIsland)
                        {
                            islandSuffix = L("·第二岛", "·第二島", "·Island2");
                        }
                    }
                    catch { }

                    string baseTitle = !string.IsNullOrEmpty(mName) ? mName : (!string.IsNullOrEmpty(cName) ? cName : (gameId.Length > 6 ? gameId.Substring(0, 6) : "Save"));
                    worldLabel = SanitizeConfigFieldText(baseTitle + islandSuffix);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private string GetCurrentAirdropCooldownKey()
        {
            try
            {
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                {
                    var rGd = GameController.instance != null ? GameController.instance.gameData : null;
                    string rMapId = rGd?.mapData?.mapId ?? rGd?.mapConfigData?.mapId ?? "";
                    return "COOP:" + (string.IsNullOrEmpty(rMapId) ? "ROOM" : SanitizeConfigFieldText(rMapId));
                }

                var gd = GameController.instance != null ? GameController.instance.gameData : null;
                if (gd == null) return "";
                if (!string.IsNullOrEmpty(gd.id))
                    return "SAVE:" + SanitizeConfigFieldText(gd.id);

                string mid = gd.mapData?.mapId ?? gd.mapConfigData?.mapId ?? "";
                if (!string.IsNullOrEmpty(mid))
                    return "MAP:" + SanitizeConfigFieldText(mid);
            }
            catch { }
            return "";
        }

        [HideFromIl2Cpp]
        private int[] GetModeCooldownChoices(AirdropMode mode)
        {
            if (mode == AirdropMode.Tactical) return TACTICAL_COOLDOWN_CHOICES;
            if (mode == AirdropMode.MechLift) return MECH_COOLDOWN_CHOICES;
            return SUPPLY_COOLDOWN_CHOICES;
        }

        [HideFromIl2Cpp]
        private int GetModeCooldownMinutes(AirdropMode mode)
        {
            if (mode == AirdropMode.Tactical) return _airdropTacticalCooldownMinutes;
            if (mode == AirdropMode.MechLift) return _airdropMechCooldownMinutes;
            return _airdropSupplyCooldownMinutes;
        }

        [HideFromIl2Cpp]
        private void SetModeCooldownMinutes(AirdropMode mode, int mins)
        {
            int[] choices = GetModeCooldownChoices(mode);
            bool valid = false;
            for (int i = 0; i < choices.Length; i++)
            {
                if (choices[i] == mins) { valid = true; break; }
            }
            if (!valid) mins = mode == AirdropMode.Tactical ? 3 : (mode == AirdropMode.MechLift ? 4 : 6);
            if (mode == AirdropMode.Tactical) _airdropTacticalCooldownMinutes = mins;
            else if (mode == AirdropMode.MechLift) _airdropMechCooldownMinutes = mins;
            else _airdropSupplyCooldownMinutes = mins;
        }

        [HideFromIl2Cpp]
        private float GetModeCooldownRemaining(AirdropMode mode)
        {
            if (mode == AirdropMode.Tactical) return _airdropTacticalCooldownRemaining;
            if (mode == AirdropMode.MechLift) return _airdropMechCooldownRemaining;
            return _airdropSupplyCooldownRemaining;
        }

        [HideFromIl2Cpp]
        private void SetModeCooldownRemaining(AirdropMode mode, float sec)
        {
            float clamped = Mathf.Max(0f, sec);
            if (mode == AirdropMode.Tactical) _airdropTacticalCooldownRemaining = clamped;
            else if (mode == AirdropMode.MechLift) _airdropMechCooldownRemaining = clamped;
            else _airdropSupplyCooldownRemaining = clamped;
        }

        [HideFromIl2Cpp]
        private int GetBothModesBlockedHudSeconds()
        {
            bool supplyCd = _airdropSupplyCooldownRemaining > 0.05f;
            bool supplyBlocked = supplyCd || HasUnexpiredSupplyPodOnGround();
            bool tactBlocked = _airdropTacticalCooldownRemaining > 0.05f;
            bool mechAvailable = IsTitanMechAvailable();
            bool mechBlocked = !mechAvailable || _airdropMechCooldownRemaining > 0.05f;
            if (!(supplyBlocked && tactBlocked && mechBlocked)) return 0;
            float rem = (!supplyCd && HasUnexpiredSupplyPodOnGround())
                ? _airdropTacticalCooldownRemaining
                : Mathf.Min(_airdropSupplyCooldownRemaining, _airdropTacticalCooldownRemaining);
            if (mechAvailable) rem = Mathf.Min(rem, _airdropMechCooldownRemaining);
            return Mathf.Max(1, Mathf.CeilToInt(rem));
        }

        [HideFromIl2Cpp]
        private void FlushActiveCooldownToSaveMap()
        {
            if (string.IsNullOrEmpty(_activeCooldownSaveKey)) return;
            if (_airdropSupplyCooldownRemaining > 0.05f)
                _airdropCooldownBySaveKey[_activeCooldownSaveKey] = _airdropSupplyCooldownRemaining;
            else
                _airdropCooldownBySaveKey.Remove(_activeCooldownSaveKey);

            if (_airdropTacticalCooldownRemaining > 0.05f)
                _airdropTacticalCooldownBySaveKey[_activeCooldownSaveKey] = _airdropTacticalCooldownRemaining;
            else
                _airdropTacticalCooldownBySaveKey.Remove(_activeCooldownSaveKey);

            if (_airdropMechCooldownRemaining > 0.05f)
                _airdropMechCooldownBySaveKey[_activeCooldownSaveKey] = _airdropMechCooldownRemaining;
            else
                _airdropMechCooldownBySaveKey.Remove(_activeCooldownSaveKey);
        }

        [HideFromIl2Cpp]
        private void SyncActiveSaveCooldownContext(bool forceRecompute)
        {
            bool isClient = false;
            IntPtr gdPtr = IntPtr.Zero;
            try
            {
                isClient = (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient);
                var gd = GameController.instance != null ? GameController.instance.gameData : null;
                gdPtr = gd != null ? gd.Pointer : IntPtr.Zero;
            }
            catch { }

            if (!forceRecompute && gdPtr == _lastCooldownGameDataPtr && isClient == _lastCooldownWasClient && !string.IsNullOrEmpty(_activeCooldownSaveKey))
                return;

            string newKey = GetCurrentAirdropCooldownKey();
            _lastCooldownGameDataPtr = gdPtr;
            _lastCooldownWasClient = isClient;
            if (string.IsNullOrEmpty(newKey)) return;

            if (!string.Equals(newKey, _activeCooldownSaveKey, StringComparison.Ordinal))
            {
                FlushActiveCooldownToSaveMap();
                _activeCooldownSaveKey = newKey;
                float savedSupRem;
                _airdropSupplyCooldownRemaining = (_airdropCooldownBySaveKey.TryGetValue(newKey, out savedSupRem) && savedSupRem > 0.05f)
                    ? savedSupRem
                    : 0f;
                float savedTactRem;
                _airdropTacticalCooldownRemaining = (_airdropTacticalCooldownBySaveKey.TryGetValue(newKey, out savedTactRem) && savedTactRem > 0.05f)
                    ? savedTactRem
                    : 0f;
                float savedMechRem;
                _airdropMechCooldownRemaining = (_airdropMechCooldownBySaveKey.TryGetValue(newKey, out savedMechRem) && savedMechRem > 0.05f)
                    ? savedMechRem
                    : 0f;
                _lastHudCooldownSec = -1;
                TrimStagingSlotsToUnlockedTier();
                try
                {
                    var hud = Shortcut_ActiveSkillUI.instance;
                    if (hud != null) hud.Refresh();
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private string GetCurrentPodUpgradeSaveKey()
        {
            string key = GetCurrentAirdropCooldownKey();
            if (!string.IsNullOrEmpty(key)) return key;
            if (!string.IsNullOrEmpty(_activeCooldownSaveKey)) return _activeCooldownSaveKey;
            if (_hasBoundTerminal && !string.IsNullOrEmpty(_boundGameId) && _boundGameId != REMOTE_HOST_GAME_ID)
                return "SAVE:" + SanitizeConfigFieldText(_boundGameId);
            return "DEFAULT";
        }

        [HideFromIl2Cpp]
        private int GetCurrentPodTier()
        {
            string key = GetCurrentPodUpgradeSaveKey();
            int tier;
            if (!string.IsNullOrEmpty(key) && _airdropPodTierBySaveKey.TryGetValue(key, out tier))
                return Mathf.Clamp(tier, 1, MAX_POD_TIER);
            return 1;
        }

        [HideFromIl2Cpp]
        private int GetCurrentTacticalTier()
        {
            string key = GetCurrentPodUpgradeSaveKey();
            int tier;
            if (!string.IsNullOrEmpty(key) && _airdropTacticalTierBySaveKey.TryGetValue(key, out tier))
                return Mathf.Clamp(tier, 1, MAX_TACTICAL_TIER);
            return 1;
        }

        [HideFromIl2Cpp]
        private static void GetPodTierLayout(int tier, out int cols, out int rows, out int slotCount, out string displayLabel)
        {
            int t = Mathf.Clamp(tier, 1, MAX_POD_TIER);
            cols = POD_TIER_COLS[t - 1];
            rows = POD_TIER_ROWS[t - 1];
            slotCount = cols * rows;
            // 显示规格始终按用户习惯排序：2×2、2×3、3×3、3×4、4×4
            displayLabel = $"{Math.Min(cols, rows)}×{Math.Max(cols, rows)}";
        }

        [HideFromIl2Cpp]
        private int GetActiveSupplySlotCount()
        {
            int c, r, s;
            string lbl;
            GetPodTierLayout(GetCurrentPodTier(), out c, out r, out s, out lbl);
            return s;
        }

        [HideFromIl2Cpp]
        private void TrimStagingSlotsToUnlockedTier()
        {
            int unlocked = GetActiveSupplySlotCount();
            bool cleared = false;
            for (int i = unlocked; i < SUPPLY_SLOT_COUNT; i++)
            {
                if (_supplySlots[i] != null && _supplySlots[i].IsValid)
                {
                    _supplySlots[i].Clear();
                    cleared = true;
                }
            }
            if (cleared) _windowDirty = true;
        }

        [HideFromIl2Cpp]
        private static Vector2Int GetItemPodFootprint(ItemAttr attr)
        {
            if (attr == null) return new Vector2Int(1, 1);
            return new Vector2Int(Mathf.Max(1, attr.itemSize.x), Mathf.Max(1, attr.itemSize.y));
        }

        [HideFromIl2Cpp]
        private int GetCurrentStagedPodCellsUsed()
        {
            int activeCount = GetActiveSupplySlotCount();
            int cells = 0;
            for (int i = 0; i < activeCount; i++)
            {
                var sl = _supplySlots[i];
                if (sl == null || !sl.IsValid) continue;
                Vector2Int sz = GetItemPodFootprint(sl.Attr);
                cells += sz.x * sz.y;
            }
            return cells;
        }

        [HideFromIl2Cpp]
        private static bool CanPlacePodRectAt(bool[,] grid, int px, int py, int rw, int rh)
        {
            if (px < 0 || py < 0 || px + rw > POD_INV_COLS || py + rh > POD_INV_ROWS) return false;
            for (int x = px; x < px + rw; x++)
            {
                for (int y = py; y < py + rh; y++)
                {
                    if (grid[x, y]) return false;
                }
            }
            return true;
        }

        [HideFromIl2Cpp]
        private static void SetPodRectOccupied(bool[,] grid, int px, int py, int rw, int rh, bool state)
        {
            for (int x = px; x < px + rw; x++)
            {
                for (int y = py; y < py + rh; y++)
                {
                    grid[x, y] = state;
                }
            }
        }

        [HideFromIl2Cpp]
        private static bool TryPackPodRectsGreedy(bool[,] grid, List<Vector2Int> sortedRects)
        {
            for (int i = 0; i < sortedRects.Count; i++)
            {
                int w = sortedRects[i].x;
                int h = sortedRects[i].y;
                bool placed = false;
                for (int y = 0; y < POD_INV_ROWS && !placed; y++)
                {
                    for (int x = 0; x < POD_INV_COLS && !placed; x++)
                    {
                        if (CanPlacePodRectAt(grid, x, y, w, h))
                        {
                            SetPodRectOccupied(grid, x, y, w, h, true);
                            placed = true;
                        }
                        else if (w != h && CanPlacePodRectAt(grid, x, y, h, w))
                        {
                            SetPodRectOccupied(grid, x, y, h, w, true);
                            placed = true;
                        }
                    }
                }
                if (!placed) return false;
            }
            return true;
        }

        [HideFromIl2Cpp]
        private static bool TryPackPodRectsDfs(bool[,] grid, List<Vector2Int> sortedRects, int idx, int[] suffixCells, int freeCells, ref int stepsRemaining)
        {
            if (idx >= sortedRects.Count) return true;
            if (suffixCells[idx] > freeCells || stepsRemaining <= 0) return false;
            stepsRemaining--;

            Vector2Int sz = sortedRects[idx];
            int area = sz.x * sz.y;

            // 先按原方向，再按旋转方向尝试放进最先可放的空位
            for (int ori = 0; ori < (sz.x == sz.y ? 1 : 2); ori++)
            {
                int rw = ori == 0 ? sz.x : sz.y;
                int rh = ori == 0 ? sz.y : sz.x;
                if (rw > POD_INV_COLS || rh > POD_INV_ROWS) continue;

                int limitX = POD_INV_COLS - rw;
                int limitY = POD_INV_ROWS - rh;
                for (int y = 0; y <= limitY; y++)
                {
                    for (int x = 0; x <= limitX; x++)
                    {
                        if (grid[x, y]) continue;
                        if (!CanPlacePodRectAt(grid, x, y, rw, rh)) continue;
                        SetPodRectOccupied(grid, x, y, rw, rh, true);
                        if (TryPackPodRectsDfs(grid, sortedRects, idx + 1, suffixCells, freeCells - area, ref stepsRemaining))
                            return true;
                        SetPodRectOccupied(grid, x, y, rw, rh, false);
                        if (stepsRemaining <= 0) return false;
                    }
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool CanPackSupplyPodRects(List<Vector2Int> rects)
        {
            if (rects == null || rects.Count == 0) return true;
            int totalCells = 0;
            for (int i = 0; i < rects.Count; i++)
            {
                int w = Mathf.Max(1, rects[i].x);
                int h = Mathf.Max(1, rects[i].y);
                if (Mathf.Min(w, h) > POD_INV_ROWS || Mathf.Max(w, h) > POD_INV_COLS)
                    return false;
                totalCells += w * h;
            }
            if (totalCells > POD_INV_TOTAL_CELLS) return false;

            var sorted = new List<Vector2Int>(rects.Count);
            for (int i = 0; i < rects.Count; i++)
                sorted.Add(new Vector2Int(Mathf.Max(1, rects[i].x), Mathf.Max(1, rects[i].y)));

            sorted.Sort((a, b) =>
            {
                int cmpArea = (b.x * b.y).CompareTo(a.x * a.y);
                if (cmpArea != 0) return cmpArea;
                int cmpMax = Mathf.Max(b.x, b.y).CompareTo(Mathf.Max(a.x, a.y));
                if (cmpMax != 0) return cmpMax;
                return b.x.CompareTo(a.x);
            });

            var grid = new bool[POD_INV_COLS, POD_INV_ROWS];
            if (TryPackPodRectsGreedy(grid, sorted)) return true;

            Array.Clear(grid, 0, grid.Length);
            int[] suffixCells = new int[sorted.Count + 1];
            for (int i = sorted.Count - 1; i >= 0; i--)
                suffixCells[i] = suffixCells[i + 1] + (sorted[i].x * sorted[i].y);
            int budget = 4096;
            return TryPackPodRectsDfs(grid, sorted, 0, suffixCells, POD_INV_TOTAL_CELLS, ref budget);
        }

        [HideFromIl2Cpp]
        private int FindDistinctUpgradeMaterialId(ItemManager im, List<int> sortedIds, HashSet<int> usedIds, string[] cnKeywords, string[] enKeywords)
        {
            if (im == null || im.itemAttrDic == null || sortedIds == null) return -1;

            bool wantBat = false;
            if (cnKeywords != null)
            {
                for (int k = 0; k < cnKeywords.Length; k++)
                    if (cnKeywords[k] != null && cnKeywords[k].Contains("电池")) { wantBat = true; break; }
            }

            // 1) 中文全名精确匹配
            if (cnKeywords != null)
            {
                foreach (string kw in cnKeywords)
                {
                    if (string.IsNullOrEmpty(kw)) continue;
                    foreach (int id in sortedIds)
                    {
                        if (usedIds != null && usedIds.Contains(id)) continue;
                        var a = im.itemAttrDic[id];
                        if (a == null || a.hiddenItem || a.isMissingMod) continue;
                        bool isMat = a.itemType == ItemType.Material || (wantBat && DeployableItem_Turret.IsBatteryItem(a));
                        if (!isMat) continue;
                        string cn = !string.IsNullOrEmpty(a.ItemName) ? a.ItemName : (a.itemName ?? "");
                        if (cn.Contains("拟饵") || cn.Contains("鱼饵") || cn.Contains("矿石") || cn.Contains("钞票")) continue;
                        if (cn == kw || (a.itemName ?? "") == kw) return id;
                    }
                }
            }

            // 2) 中文子串匹配（选名字最短的纯材料，排除铁管/水管等杂项）
            if (cnKeywords != null)
            {
                foreach (string kw in cnKeywords)
                {
                    if (string.IsNullOrEmpty(kw)) continue;
                    bool allowPipe = kw.Contains("管");
                    int bestId = -1;
                    int bestLen = int.MaxValue;
                    foreach (int id in sortedIds)
                    {
                        if (usedIds != null && usedIds.Contains(id)) continue;
                        var a = im.itemAttrDic[id];
                        if (a == null || a.hiddenItem || a.isMissingMod) continue;
                        bool isMat = a.itemType == ItemType.Material || (wantBat && DeployableItem_Turret.IsBatteryItem(a));
                        if (!isMat) continue;
                        string cn = !string.IsNullOrEmpty(a.ItemName) ? a.ItemName : (a.itemName ?? "");
                        if (cn.Contains("拟饵") || cn.Contains("鱼饵") || cn.Contains("矿石") || cn.Contains("钞票")) continue;
                        if (!allowPipe && cn.Contains("管")) continue;
                        if (cn.Contains(kw) || (a.itemName ?? "").Contains(kw))
                        {
                            int len = cn.Length;
                            if (len < bestLen) { bestLen = len; bestId = id; }
                        }
                    }
                    if (bestId >= 0) return bestId;
                }
            }

            // 3) 英文名匹配（同样选最短纯材料名并避开 Pipe）
            if (enKeywords != null)
            {
                foreach (string kw in enKeywords)
                {
                    if (string.IsNullOrEmpty(kw)) continue;
                    bool allowPipe = kw.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0;
                    int bestId = -1;
                    int bestLen = int.MaxValue;
                    foreach (int id in sortedIds)
                    {
                        if (usedIds != null && usedIds.Contains(id)) continue;
                        var a = im.itemAttrDic[id];
                        if (a == null || a.hiddenItem || a.isMissingMod) continue;
                        bool isMat = a.itemType == ItemType.Material || (wantBat && DeployableItem_Turret.IsBatteryItem(a));
                        if (!isMat) continue;
                        string cn = !string.IsNullOrEmpty(a.ItemName) ? a.ItemName : (a.itemName ?? "");
                        if (cn.Contains("拟饵") || cn.Contains("鱼饵") || cn.Contains("矿石") || cn.Contains("钞票")) continue;
                        string en = a.ItemName_EN ?? "";
                        if (!allowPipe && en.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                        if (en.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            int len = en.Length;
                            if (len < bestLen) { bestLen = len; bestId = id; }
                        }
                    }
                    if (bestId >= 0) return bestId;
                }
            }

            return -1;
        }

        [HideFromIl2Cpp]
        private void EnsureAndLoadCustomMaterialBindingsCfg(bool forceReload)
        {
            if (_customMaterialCfgBootstrapped && !forceReload) return;
            _customMaterialCfgBootstrapped = true;
            try
            {
                string dllDir = "";
                try { dllDir = Path.GetDirectoryName(typeof(AETerminalPlugin).Assembly.Location) ?? ""; } catch { dllDir = ""; }
                string modCfgPath = !string.IsNullOrEmpty(dllDir) ? Path.Combine(dllDir, "CustomMaterialBindings.cfg") : "";
                string bepinDir = Path.Combine(BepInEx.Paths.ConfigPath, "AETerminal");
                string bepinCfgPath = Path.Combine(bepinDir, "CustomMaterialBindings.cfg");

                string primaryTemplatePath = !string.IsNullOrEmpty(modCfgPath) ? modCfgPath : bepinCfgPath;
                if (!File.Exists(modCfgPath) && !File.Exists(bepinCfgPath) && !string.IsNullOrEmpty(primaryTemplatePath))
                {
                    try
                    {
                        string parent = Path.GetDirectoryName(primaryTemplatePath);
                        if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                        string tpl =
                            "# ==========================================================\r\n" +
                            "# AETerminal 双层材料联动配置文件 (Mod 优先 / 无联动自动回退原版)\r\n" +
                            "# ==========================================================\r\n" +
                            "# 说明：\r\n" +
                            "# 1) 若您安装了【夕月自定义材料/额外怪物模组】，可直接在此填写模组物品 Key（或运行时数字 ID）与所需数量；\r\n" +
                            "# 2) 取消行首 '#' 并保存，如：TIER2_SLOT1 = your_mod_item_key, 6\r\n" +
                            "# 3) 也可以在外部 C# 模组中调用公共接口：\r\n" +
                            "#    AETerminal.AETerminalMaterialBridge.RegisterUpgradeMaterial(\"TIER2_SLOT1\", \"your_item_key\", 6);\r\n" +
                            "# 4) 若对应模组未启用或物品不存在，本终端会自动无缝回退为原版高耗材料，绝不报错！\r\n" +
                            "# ----------------------------------------------------------\r\n" +
                            "# Lv.1 (2x2) -> Lv.2 (2x3)\r\n" +
                            "# TIER2_SLOT1 = xiyue_monster_chitin, 6\r\n" +
                            "# TIER2_SLOT2 = xiyue_mutant_tendon, 6\r\n" +
                            "# TIER2_SLOT3 = xiyue_bio_core_t1, 3\r\n" +
                            "# TIER2_SLOT4 = xiyue_alloy_shard, 4\r\n" +
                            "#\r\n" +
                            "# Lv.2 (2x3) -> Lv.3 (3x3)\r\n" +
                            "# TIER3_SLOT1 = xiyue_heavy_carapace, 10\r\n" +
                            "# TIER3_SLOT2 = xiyue_energy_gland, 8\r\n" +
                            "# TIER3_SLOT3 = xiyue_bio_core_t2, 5\r\n" +
                            "# TIER3_SLOT4 = xiyue_refined_crystal, 6\r\n" +
                            "#\r\n" +
                            "# Lv.3 (3x3) -> Lv.4 (3x4)\r\n" +
                            "# TIER4_SLOT1 = xiyue_tyrant_plate, 14\r\n" +
                            "# TIER4_SLOT2 = xiyue_neural_synapse, 10\r\n" +
                            "# TIER4_SLOT3 = xiyue_bio_core_t3, 8\r\n" +
                            "# TIER4_SLOT4 = xiyue_void_capacitor, 8\r\n" +
                            "#\r\n" +
                            "# Lv.4 (3x4) -> Lv.5 (4x4 MAX)\r\n" +
                            "# TIER5_SLOT1 = xiyue_apex_dragonscale, 20\r\n" +
                            "# TIER5_SLOT2 = xiyue_overlord_heart, 14\r\n" +
                            "# TIER5_SLOT3 = xiyue_bio_core_t4, 12\r\n" +
                            "# TIER5_SLOT4 = xiyue_quantum_cell, 10\r\n";
                        File.WriteAllText(primaryTemplatePath, tpl, Encoding.UTF8);
                    }
                    catch { }
                }

                var parsed = new Dictionary<string, AETerminalMaterialBridge.SlotBinding>(StringComparer.OrdinalIgnoreCase);
                string[] cfgPaths = new string[] { modCfgPath, bepinCfgPath };
                for (int pIdx = 0; pIdx < cfgPaths.Length; pIdx++)
                {
                    string path = cfgPaths[pIdx];
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                    for (int li = 0; li < lines.Length; li++)
                    {
                        string raw = lines[li];
                        if (string.IsNullOrWhiteSpace(raw)) continue;
                        string trimmed = raw.Trim();
                        if (trimmed.StartsWith("#") || trimmed.StartsWith("//") || trimmed.StartsWith(";")) continue;
                        int eq = trimmed.IndexOf('=');
                        if (eq <= 0) continue;
                        string sKey = trimmed.Substring(0, eq).Trim().ToUpperInvariant();
                        string sVal = trimmed.Substring(eq + 1).Trim();
                        int hashComment = sVal.IndexOf('#');
                        if (hashComment >= 0) sVal = sVal.Substring(0, hashComment).Trim();
                        if (string.IsNullOrEmpty(sKey) || string.IsNullOrEmpty(sVal)) continue;

                        string itemPart = sVal;
                        int cntOverride = 0;
                        int comma = sVal.LastIndexOf(',');
                        if (comma <= 0) comma = sVal.LastIndexOf('|');
                        if (comma > 0)
                        {
                            string maybeCnt = sVal.Substring(comma + 1).Trim();
                            int parsedCnt;
                            if (int.TryParse(maybeCnt, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsedCnt) && parsedCnt > 0)
                            {
                                cntOverride = parsedCnt;
                                itemPart = sVal.Substring(0, comma).Trim();
                            }
                        }
                        if (string.IsNullOrEmpty(itemPart)) continue;
                        int explicitId = -1;
                        int tmpId;
                        if (int.TryParse(itemPart, NumberStyles.Integer, CultureInfo.InvariantCulture, out tmpId) && tmpId >= 0)
                            explicitId = tmpId;

                        parsed[sKey] = new AETerminalMaterialBridge.SlotBinding
                        {
                            ItemKeyOrName = explicitId >= 0 ? "" : itemPart,
                            RuntimeItemIdOverride = explicitId,
                            CountOverride = cntOverride
                        };
                    }
                }
                AETerminalMaterialBridge.ReplaceConfigBindings(parsed);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static int ResolveSingleModdedMaterialId(ItemManager im, List<int> sortedIds, HashSet<int> usedIds, string keyOrName, int explicitRuntimeId)
        {
            if (im == null) return -1;
            if (explicitRuntimeId >= 0 && !usedIds.Contains(explicitRuntimeId))
            {
                var a = im.GetItemAttrById(explicitRuntimeId);
                if (a != null && !a.isMissingMod && !a.hiddenItem) return explicitRuntimeId;
            }
            if (string.IsNullOrWhiteSpace(keyOrName)) return -1;
            string k = keyOrName.Trim();

            int numericId;
            if (int.TryParse(k, NumberStyles.Integer, CultureInfo.InvariantCulture, out numericId) && numericId >= 0 && !usedIds.Contains(numericId))
            {
                var a = im.GetItemAttrById(numericId);
                if (a != null && !a.isMissingMod && !a.hiddenItem) return numericId;
            }

            try
            {
                int cid = BaseModData.ComputeRuntimeId(k);
                if (cid >= 0 && !usedIds.Contains(cid))
                {
                    var a = im.GetItemAttrById(cid);
                    if (a != null && !a.isMissingMod && !a.hiddenItem) return cid;
                }
            }
            catch { }

            if (sortedIds != null)
            {
                for (int i = 0; i < sortedIds.Count; i++)
                {
                    int id = sortedIds[i];
                    if (usedIds.Contains(id)) continue;
                    var a = im.GetItemAttrById(id);
                    if (a == null || a.isMissingMod || a.hiddenItem) continue;
                    if (string.Equals(a.itemName, k, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(a.ItemName, k, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(a.ItemName_EN, k, StringComparison.OrdinalIgnoreCase))
                        return id;
                }
            }
            return -1;
        }

        [HideFromIl2Cpp]
        private List<ResolvedPodUpgradeIngredient> ResolvePodUpgradeRequirements(int targetTier)
        {
            return ResolveUpgradeRequirementsCore(
                targetTier,
                MAX_POD_TIER,
                POD_UPGRADE_PLACEHOLDER_RECIPES,
                _resolvedUpgradeReqs,
                ref _resolvedUpgradeTierCache,
                ref _resolvedUpgradeEnCache,
                ref _resolvedUpgradeBridgeVersionCache);
        }

        [HideFromIl2Cpp]
        private List<ResolvedPodUpgradeIngredient> ResolveTacticalUpgradeRequirements(int targetTier)
        {
            return ResolveUpgradeRequirementsCore(
                targetTier,
                MAX_TACTICAL_TIER,
                TACTICAL_UPGRADE_PLACEHOLDER_RECIPES,
                _resolvedTactUpgradeReqs,
                ref _resolvedTactUpgradeTierCache,
                ref _resolvedTactUpgradeEnCache,
                ref _resolvedTactUpgradeBridgeVersionCache);
        }

        [HideFromIl2Cpp]
        private List<ResolvedPodUpgradeIngredient> ResolveUpgradeRequirementsCore(
            int targetTier,
            int maxTier,
            PodUpgradeIngredientSpec[][] recipeTable,
            List<ResolvedPodUpgradeIngredient> outReqs,
            ref int tierCache,
            ref bool enCache,
            ref int bridgeVersionCache)
        {
            bool curEn = IsEnStatic();
            if (targetTier < 2 || targetTier > maxTier)
            {
                outReqs.Clear();
                tierCache = targetTier;
                enCache = curEn;
                return outReqs;
            }

            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null)
                return outReqs;

            EnsureAndLoadCustomMaterialBindingsCfg(false);
            int curBridgeVer = AETerminalMaterialBridge.BindingVersion;

            bool cacheValid = (tierCache == targetTier
                && enCache == curEn
                && bridgeVersionCache == curBridgeVer
                && outReqs.Count > 0);
            if (cacheValid)
            {
                for (int i = 0; i < outReqs.Count; i++)
                {
                    if (im.GetItemAttrById(outReqs[i].ItemId) == null)
                    {
                        cacheValid = false;
                        break;
                    }
                }
                if (cacheValid) return outReqs;
            }

            outReqs.Clear();
            tierCache = targetTier;
            enCache = curEn;
            bridgeVersionCache = curBridgeVer;

            var sortedIds = new List<int>();
            foreach (var kv in im.itemAttrDic) sortedIds.Add(kv.Key);
            sortedIds.Sort();

            var usedIds = new HashSet<int>();
            var specs = recipeTable[targetTier - 2];

            // 构建常用建材兜底池（仅挑选可堆叠的材料，且绝不重复选取同一物品）
            var commonRecipeMatIds = new List<int>();
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.allTerrainObjectRecipeList != null)
                {
                    for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                    {
                        var r = gc.allTerrainObjectRecipeList[i];
                        if (r == null || r.recipeItems == null) continue;
                        for (int k = 0; k < r.recipeItems.Count; k++)
                        {
                            var ri = r.recipeItems[k];
                            if (ri == null || ri.itemId < 0 || commonRecipeMatIds.Contains(ri.itemId)) continue;
                            var a = im.GetItemAttrById(ri.itemId);
                            if (a != null && !a.hiddenItem && !a.isMissingMod && a.itemType == ItemType.Material && a.stackNumber >= 5)
                                commonRecipeMatIds.Add(ri.itemId);
                        }
                    }
                }
            }
            catch { }

            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                int resolvedId = -1;
                bool isModdedMat = false;
                int finalRequiredCount = sp.Count;

                // 第一层：外部联动模组材料（优先级：C# API注册 -> CustomMaterialBindings.cfg -> 内置候选 ModItemKeys）
                AETerminalMaterialBridge.SlotBinding bind;
                if (AETerminalMaterialBridge.TryGetApiBinding(sp.SlotKey, out bind))
                {
                    resolvedId = ResolveSingleModdedMaterialId(im, sortedIds, usedIds, bind.ItemKeyOrName, bind.RuntimeItemIdOverride);
                    if (resolvedId >= 0)
                    {
                        isModdedMat = true;
                        finalRequiredCount = bind.CountOverride > 0 ? bind.CountOverride : (sp.ModCount > 0 ? sp.ModCount : sp.Count);
                    }
                }
                if (resolvedId < 0 && AETerminalMaterialBridge.TryGetCfgBinding(sp.SlotKey, out bind))
                {
                    resolvedId = ResolveSingleModdedMaterialId(im, sortedIds, usedIds, bind.ItemKeyOrName, bind.RuntimeItemIdOverride);
                    if (resolvedId >= 0)
                    {
                        isModdedMat = true;
                        finalRequiredCount = bind.CountOverride > 0 ? bind.CountOverride : (sp.ModCount > 0 ? sp.ModCount : sp.Count);
                    }
                }
                if (resolvedId < 0 && !string.IsNullOrEmpty(sp.CustomItemKey))
                {
                    resolvedId = ResolveSingleModdedMaterialId(im, sortedIds, usedIds, sp.CustomItemKey, -1);
                    if (resolvedId >= 0)
                    {
                        isModdedMat = true;
                        finalRequiredCount = sp.ModCount > 0 ? sp.ModCount : sp.Count;
                    }
                }
                if (resolvedId < 0 && sp.ModItemKeys != null)
                {
                    for (int mk = 0; mk < sp.ModItemKeys.Length; mk++)
                    {
                        resolvedId = ResolveSingleModdedMaterialId(im, sortedIds, usedIds, sp.ModItemKeys[mk], -1);
                        if (resolvedId >= 0)
                        {
                            isModdedMat = true;
                            finalRequiredCount = sp.ModCount > 0 ? sp.ModCount : sp.Count;
                            break;
                        }
                    }
                }

                // 第二层：未安装联动材料模组时，无缝回退原版高耗占位材料
                if (resolvedId < 0)
                    resolvedId = FindDistinctUpgradeMaterialId(im, sortedIds, usedIds, sp.CnKeywords, sp.EnKeywords);
                if (resolvedId < 0)
                {
                    for (int c = 0; c < commonRecipeMatIds.Count; c++)
                    {
                        if (!usedIds.Contains(commonRecipeMatIds[c])) { resolvedId = commonRecipeMatIds[c]; break; }
                    }
                }
                if (resolvedId < 0)
                {
                    for (int s = 0; s < sortedIds.Count; s++)
                    {
                        int cand = sortedIds[s];
                        if (usedIds.Contains(cand)) continue;
                        var a = im.GetItemAttrById(cand);
                        if (a != null && !a.hiddenItem && !a.isMissingMod && a.itemType == ItemType.Material && a.stackNumber >= 5)
                        {
                            resolvedId = cand;
                            break;
                        }
                    }
                }
                if (resolvedId < 0) continue;

                usedIds.Add(resolvedId);
                var attr = im.GetItemAttrById(resolvedId);
                string nm = attr != null
                    ? (curEn
                        ? (!string.IsNullOrEmpty(attr.ItemName_EN) ? attr.ItemName_EN : (!string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : (attr.itemName ?? $"#{resolvedId}")))
                        : (!string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : (attr.itemName ?? $"#{resolvedId}")))
                    : $"#{resolvedId}";
                outReqs.Add(new ResolvedPodUpgradeIngredient
                {
                    ItemId = resolvedId,
                    Name = nm,
                    RequiredCount = finalRequiredCount,
                    IsModdedMaterial = isModdedMat
                });
            }
            return outReqs;
        }

        [HideFromIl2Cpp]
        private int CountSupplyStagedItemQuantity(int itemId)
        {
            if (itemId < 0) return 0;
            int total = 0;
            int activeSlots = GetActiveSupplySlotCount();
            for (int i = 0; i < activeSlots; i++)
            {
                if (_supplySlots[i] != null && _supplySlots[i].ItemId == itemId)
                    total += _supplySlots[i].Count;
            }
            return total;
        }

        [HideFromIl2Cpp]
        private int CountTacticalStagedItemQuantity(int itemId)
        {
            if (itemId < 0) return 0;
            int total = 0;
            for (int i = 0; i < TACTICAL_CORNER_COUNT; i++)
            {
                if (_tacticalCornerSlots[i] != null && _tacticalCornerSlots[i].ItemId == itemId)
                    total += _tacticalCornerSlots[i].Count;
            }
            if (_tacticalTurretSlot != null && _tacticalTurretSlot.ItemId == itemId) total += _tacticalTurretSlot.Count;
            if (_tacticalBatterySlot != null && _tacticalBatterySlot.ItemId == itemId) total += _tacticalBatterySlot.Count;
            if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.ItemId == itemId) total += _tacticalAmmoSlot.Count;
            return total;
        }

        [HideFromIl2Cpp]
        private int CountAvailableUpgradeMaterial(int itemId, out int baseAvail, out int carriedAvail)
        {
            baseAvail = 0;
            carriedAvail = 0;
            if (itemId < 0) return 0;

            int stagedReserved = CountSupplyStagedItemQuantity(itemId) + CountTacticalStagedItemQuantity(itemId);
            if (_hasBoundTerminal)
            {
                for (int i = 0; i < _airdropTermItems.Count; i++)
                {
                    var g = _airdropTermItems[i];
                    if (g != null && g.ItemId == itemId)
                    {
                        baseAvail = Math.Max(0, g.TotalCount - stagedReserved);
                        break;
                    }
                }
            }

            var p = GameController.instance?.playerCharacter;
            if (p != null)
            {
                EnsurePlayerItemSnapshotFresh(p);
                float pf;
                if (_snapshotPlayerOnlyCounts.TryGetValue(itemId, out pf) && pf > 0.0001f)
                    carriedAvail = Mathf.FloorToInt(pf + 0.001f);
            }
            return baseAvail + carriedAvail;
        }

        [HideFromIl2Cpp]
        private bool TryConsumeUpgradeMaterials(List<ResolvedPodUpgradeIngredient> reqs, HumanCharacterController player)
        {
            if (reqs == null || reqs.Count == 0)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                return false;
            }

            var missingParts = new List<string>();
            for (int i = 0; i < reqs.Count; i++)
            {
                var req = reqs[i];
                int ba, ca;
                int have = CountAvailableUpgradeMaterial(req.ItemId, out ba, out ca);
                if (have < req.RequiredCount)
                    missingParts.Add($"{req.Name} {have}/{req.RequiredCount}");
            }

            if (missingParts.Count > 0)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                string missStr = string.Join("，", missingParts);
                string msg = L(
                    $"升级材料不足（终端+背包合计）：{missStr}",
                    $"升級材料不足（終端+背包合計）：{missStr}",
                    $"Missing upgrade materials (Terminal + Carried): {missStr}");
                SetStatus(msg);
                ShowToast(msg, 3.2f);
                return false;
            }

            var targets = new List<AirdropRemoteContainerTarget>();
            var touchedUnloaded = new HashSet<ChunkData>();
            var dirtyUnloaded = new HashSet<ChunkData>();
            var allExternalHandles = new HashSet<ExternalDiskChunkHandle>();
            var dirtyExternalChunks = new HashSet<ExternalDiskChunkHandle>();
            if (_hasBoundTerminal)
                CollectBoundTerminalTargets(targets, touchedUnloaded, allExternalHandles);

            var rootInvs = new List<InventoryData>(8);
            var visitedInvs = new HashSet<IntPtr>();
            var trashSink = new Il2CppSystem.Collections.Generic.List<ItemData>();
            if (player != null && player.characterData != null)
                CollectPlayerRootInventories(player.characterData, rootInvs);

            for (int i = 0; i < reqs.Count; i++)
            {
                var req = reqs[i];
                int rem = req.RequiredCount;
                if (_hasBoundTerminal && targets.Count > 0 && rem > 0)
                {
                    var takenBase = WithdrawItemsFromBoundTerminal(req.ItemId, rem, targets, dirtyUnloaded, dirtyExternalChunks);
                    for (int k = 0; k < takenBase.Count; k++)
                    {
                        if (takenBase[k] != null)
                            rem = Math.Max(0, rem - Mathf.Max(1, Mathf.RoundToInt(takenBase[k].itemNumberFloat)));
                    }
                }
                if (rem > 0 && rootInvs.Count > 0)
                {
                    visitedInvs.Clear();
                    float missing = rem;
                    for (int invIdx = 0; invIdx < rootInvs.Count && missing > 0.0001f; invIdx++)
                    {
                        if (rootInvs[invIdx] != null)
                            ExtractItemFromInventoryRecursive(rootInvs[invIdx], req.ItemId, ref missing, trashSink, visitedInvs, 0, false);
                    }
                }
            }

            FlushTouchedUnloadedChunks(dirtyUnloaded);
            FlushModifiedExternalDiskChunks(dirtyExternalChunks);
            return true;
        }

        [HideFromIl2Cpp]
        private void CompleteAirdropTierUpgrade(bool isTactical, int targetTier, bool allowRemoteQueryAfter)
        {
            string saveKey = GetCurrentPodUpgradeSaveKey();
            if (!string.IsNullOrEmpty(saveKey))
            {
                if (isTactical) _airdropTacticalTierBySaveKey[saveKey] = targetTier;
                else _airdropPodTierBySaveKey[saveKey] = targetTier;
            }
            if (AeAirdropCallerAttr != null) SyncCallerAttrLocalizationStrings(AeAirdropCallerAttr);

            InvalidateItemCountSnapshot();
            if (_hasBoundTerminal) RefreshAirdropTerminalSnapshot(allowRemoteQueryAfter);
            SaveNetworkConfig();
            SortAndFilterAirdropTermItems();
            _windowDirty = true;
            if (_windowOpen && _isAirdropTerminalSession) RebuildWindow();
            if (_airdropWindowOpen) SyncAirdropUguiPanel();

            PlayUiSfx(AudioController.instance?.confirmAudioClip ?? AudioController.instance?.deployClip);
            string okMsg;
            if (isTactical)
            {
                float newMaxEta = TACTICAL_TIER_MAX_ETA[Mathf.Clamp(targetTier - 1, 0, MAX_TACTICAL_TIER - 1)];
                okMsg = targetTier >= MAX_TACTICAL_TIER
                    ? L(
                        "★ 模式二引擎已升满 Lv.5！全地图及跨岛/跨档仅需约 5.0 秒火速支援！",
                        "★ 模式二引擎已升滿 Lv.5！全地圖及跨島/跨檔僅需約 5.0 秒火速支援！",
                        "★ Tactical Engine maxed at Lv.5! ~5.0s ETA anywhere (all maps/saves)!")
                    : L(
                        $"★ 模式二火力引擎已升级至 Lv.{targetTier}（同图/跨区最远降至 {newMaxEta:0.#} 秒）！",
                        $"★ 模式二火力引擎已升級至 Lv.{targetTier}（同圖/跨區最遠降至 {newMaxEta:0.#} 秒）！",
                        $"★ Tactical Engine upgraded to Lv.{targetTier} (max ETA {newMaxEta:0.#}s)!");
            }
            else
            {
                int nc, nr, ns;
                string nLbl;
                GetPodTierLayout(targetTier, out nc, out nr, out ns, out nLbl);
                okMsg = L(
                    $"★ 空投补给舱已升级至 Lv.{targetTier}（{nLbl} = {ns} 槽）！",
                    $"★ 空投補給艙已升級至 Lv.{targetTier}（{nLbl} = {ns} 槽）！",
                    $"★ Supply Pod upgraded to Lv.{targetTier} ({nLbl} = {ns} slots)!");
            }
            SetStatus(okMsg);
            ShowToast(okMsg, 3.4f);
        }

        [HideFromIl2Cpp]
        private bool TryExecuteAirdropUpgradeCore(bool isTactical)
        {
            int curTier = isTactical ? GetCurrentTacticalTier() : GetCurrentPodTier();
            int maxTier = isTactical ? MAX_TACTICAL_TIER : MAX_POD_TIER;
            if (curTier >= maxTier) return false;
            int targetTier = curTier + 1;

            if (_hasBoundTerminal) RefreshAirdropTerminalSnapshot(false);
            InvalidateItemCountSnapshot();
            var gc = GameController.instance;
            var player = gc?.playerCharacter;
            if (player != null) EnsurePlayerItemSnapshotFresh(player);

            var reqs = isTactical ? ResolveTacticalUpgradeRequirements(targetTier) : ResolvePodUpgradeRequirements(targetTier);
            if (reqs == null || reqs.Count == 0)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                return false;
            }

            if (GetBoundLinkMode() == 3 && _hasBoundTerminal)
            {
                var localTargets = new List<AirdropRemoteContainerTarget>();
                CollectBoundTerminalTargets(localTargets, null, null);
                if (localTargets.Count == 0)
                {
                    var missingParts = new List<string>();
                    var baseReqParts = new List<string>();
                    var carriedMap = new Dictionary<int, int>();
                    for (int i = 0; i < reqs.Count; i++)
                    {
                        var req = reqs[i];
                        int ba, ca;
                        int have = CountAvailableUpgradeMaterial(req.ItemId, out ba, out ca);
                        if (have < req.RequiredCount)
                            missingParts.Add($"{req.Name} {have}/{req.RequiredCount}");
                        int fromBase = Math.Min(req.RequiredCount, ba);
                        int fromCarried = req.RequiredCount - fromBase;
                        if (fromBase > 0) baseReqParts.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1}", req.ItemId, fromBase));
                        if (fromCarried > 0) carriedMap[req.ItemId] = fromCarried;
                    }
                    if (missingParts.Count > 0)
                    {
                        PlayUiSfx(AudioController.instance?.failedAudioClip);
                        string msg = L(
                            $"升级材料不足（终端+背包合计）：{string.Join("，", missingParts)}",
                            $"升級材料不足（終端+背包合計）：{string.Join("，", missingParts)}",
                            $"Missing upgrade materials (Terminal + Carried): {string.Join(", ", missingParts)}");
                        SetStatus(msg);
                        ShowToast(msg, 3.2f);
                        return false;
                    }
                    if (baseReqParts.Count > 0)
                    {
                        if (!string.IsNullOrEmpty(_pendingRemoteUpgId))
                        {
                            ShowToast(L("正在等待房主基地扣除升级材料，请稍候...", "正在等待房主基地扣除升級材料，請稍候...", "Waiting for Host base material check..."), 2.0f);
                            return false;
                        }
                        _pendingRemoteUpgId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
                        _pendingRemoteUpgSentAt = Time.unscaledTime;
                        _pendingRemoteUpgIsTactical = isTactical;
                        _pendingRemoteUpgTargetTier = targetTier;
                        _pendingRemoteUpgCarriedReqs.Clear();
                        foreach (var kv in carriedMap) _pendingRemoteUpgCarriedReqs[kv.Key] = kv.Value;

                        string meta = FormatAirdropTermAnchorMeta(_boundTerminalPos, _boundTerminalZ, _boundMapId);
                        SendAirdropNetChunked("AD_UPG", _pendingRemoteUpgId, meta, string.Join(",", baseReqParts));
                        ShowToast(L("⏳ 正在从房主基地远程核销升级材料...", "⏳ 正在從房主基地遠程核銷升級材料...", "⏳ Deducting upgrade mats from Host base..."), 2.2f);
                        return false;
                    }
                }
            }

            if (!TryConsumeUpgradeMaterials(reqs, player)) return false;
            CompleteAirdropTierUpgrade(isTactical, targetTier, true);
            return true;
        }

        [HideFromIl2Cpp]
        private bool TryExecutePodTierUpgrade()
        {
            return TryExecuteAirdropUpgradeCore(false);
        }

        [HideFromIl2Cpp]
        private bool TryExecuteTacticalTierUpgrade()
        {
            return TryExecuteAirdropUpgradeCore(true);
        }

        [HideFromIl2Cpp]
        private void UpsertSavedHomeBase(string gameId, string mapId, string worldLabel, string termKey, string padKey, Vector2 termPos, int termZ, bool saveNow)
        {
            if (string.IsNullOrEmpty(gameId) || gameId == REMOTE_HOST_GAME_ID || string.IsNullOrEmpty(mapId)) return;
            AirdropHomeBaseRecord hit = null;
            for (int i = 0; i < _savedHomeBases.Count; i++)
            {
                var r = _savedHomeBases[i];
                if (r != null && r.GameId == gameId && r.MapId == mapId)
                {
                    hit = r;
                    break;
                }
            }
            long nowTicks = DateTime.UtcNow.Ticks;
            if (hit == null)
            {
                hit = new AirdropHomeBaseRecord
                {
                    GameId = gameId,
                    MapId = mapId
                };
                _savedHomeBases.Add(hit);
            }
            hit.WorldLabel = !string.IsNullOrEmpty(worldLabel) ? worldLabel : hit.WorldLabel;
            hit.TerminalKey = termKey ?? "";
            hit.PadKey = padKey ?? "";
            hit.TerminalPos = termPos;
            hit.TerminalZ = termZ;
            hit.UpdatedTicks = nowTicks;

            _savedHomeBases.Sort((a, b) => b.UpdatedTicks.CompareTo(a.UpdatedTicks));
            while (_savedHomeBases.Count > MAX_SAVED_HOME_BASES)
                _savedHomeBases.RemoveAt(_savedHomeBases.Count - 1);

            if (saveNow) SaveNetworkConfig();
        }

        [HideFromIl2Cpp]
        private void StampCallerItemProperties(ItemData it)
        {
            if (it == null || it.itemId != AirdropCallerItemId) return;
            it.SetProperty(PROP_AE_TERM_KEY, _boundTerminalKey ?? "");
            it.SetProperty(PROP_AE_TERM_X, _boundTerminalPos.x.ToString("F2", CultureInfo.InvariantCulture));
            it.SetProperty(PROP_AE_TERM_Y, _boundTerminalPos.y.ToString("F2", CultureInfo.InvariantCulture));
            it.SetProperty(PROP_AE_TERM_Z, _boundTerminalZ.ToString(CultureInfo.InvariantCulture));
            it.SetProperty(PROP_AE_PAD_KEY, _boundPadKey ?? "");
            it.SetProperty(PROP_AE_GAME_ID, _boundGameId ?? "");
            it.SetProperty(PROP_AE_MAP_ID, _boundMapId ?? "");
            it.SetProperty(PROP_AE_WORLD_LABEL, _boundWorldLabel ?? "");
        }

        [HideFromIl2Cpp]
        private void ApplyBoundHomeBaseRecord(AirdropHomeBaseRecord r, bool stampEquippedCaller, bool saveCfg)
        {
            if (r == null) return;
            _hasBoundTerminal = true;
            _boundGameId = r.GameId ?? "";
            _boundMapId = r.MapId ?? "";
            _boundWorldLabel = r.WorldLabel ?? "";
            _boundTerminalKey = r.TerminalKey ?? "";
            _boundPadKey = r.PadKey ?? "";
            _boundTerminalPos = r.TerminalPos;
            _boundTerminalZ = r.TerminalZ;

            if (stampEquippedCaller)
            {
                var callers = CollectPlayerAirdropCallerItems();
                for (int i = 0; i < callers.Count; i++) StampCallerItemProperties(callers[i]);
            }
            if (AeAirdropCallerAttr != null) SyncCallerAttrLocalizationStrings(AeAirdropCallerAttr);
            if (saveCfg) SaveNetworkConfig();
        }

        [HideFromIl2Cpp]
        private void BindCallerToPad(TerrainObject pad)
        {
            if (pad == null || !IsBuiltAirdropPad(pad)) return;
            EnsureTerminalRegistry(true);
            var linkedTerm = FindLinkedTerminalForPad(pad);
            if (linkedTerm == null)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "调度台未关联终端！请将【重型空投调度台】建在【避难所智能仓储终端】10米范围内。",
                    "調度台未關聯終端！請將【重型空投調度台】建在【避難所智能倉儲終端】10米範圍內。",
                    "Dispatch Pad is not linked! Build it within 10m of a Smart Storage Terminal."
                ), 4.0f);
                return;
            }

            string tKey = GetTerrainObjectKey(linkedTerm);
            Vector2 tPos = linkedTerm.transform.position;
            int tZ = GetTerminalZ(linkedTerm);
            string pKey = GetTerrainObjectKey(pad);
            Vector2 pPos = pad.transform.position;
            string gid, mid, wlbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out gid, out mid, out wlbl, out isRem);

            _hasBoundTerminal = true;
            _boundGameId = gid;
            _boundMapId = mid;
            _boundWorldLabel = wlbl;
            _boundTerminalKey = tKey;
            _boundTerminalPos = tPos;
            _boundTerminalZ = tZ;
            _boundPadKey = pKey;
            _boundPadPos = pPos;

            if (!isRem) UpsertSavedHomeBase(gid, mid, wlbl, tKey, pKey, tPos, tZ, false);

            var callers = CollectPlayerAirdropCallerItems();
            if (callers.Count == 0)
            {
                SaveNetworkConfig();
                PlayUiSfx(AudioController.instance?.notificationClip);
                ShowToast(L(
                    $"调度台已关联 [{wlbl}] 终端({tPos.x:F0},{tPos.y:F0})！请先徒手或工作台制作【{GetLocalizedAirdropCallerName()}】，再来交互绑定。",
                    $"調度台已關聯 [{wlbl}] 終端({tPos.x:F0},{tPos.y:F0})！請先徒手或工作台製作【{GetLocalizedAirdropCallerName()}】，再來互動綁定。",
                    $"Dispatch Pad linked to [{wlbl}] ({tPos.x:F0},{tPos.y:F0})! Craft an [Airdrop Tactical Caller] then interact to bind it."
                ), 4.2f);
                return;
            }

            for (int i = 0; i < callers.Count; i++)
            {
                StampCallerItemProperties(callers[i]);
            }
            if (AeAirdropCallerAttr != null) SyncCallerAttrLocalizationStrings(AeAirdropCallerAttr);
            SaveNetworkConfig();
            PlayUiSfx(AudioController.instance?.confirmAudioClip);
            ShowToast(L(
                $"成功绑定 {callers.Count} 台呼叫器至【{wlbl}】终端({tPos.x:F0},{tPos.y:F0})！跨岛屿或去其他存档/联机房都能随时按 [V] 调货或返航！",
                $"成功綁定 {callers.Count} 台呼叫器至【{wlbl}】終端({tPos.x:F0},{tPos.y:F0})！跨島嶼或去其他存檔/連線房都能隨時按 [V] 調貨或返航！",
                $"Bound {callers.Count} Caller(s) to [{wlbl}] ({tPos.x:F0},{tPos.y:F0})! Works across islands, saves & co-op rooms!"
            ), 4.4f);
        }

        [HideFromIl2Cpp]
        private void OpenAirdropConsoleAtPad(TerrainObject pad)
        {
            if (pad == null || !IsBuiltAirdropPad(pad)) return;
            EnsureTerminalRegistry(true);
            var linked = FindLinkedTerminalForPad(pad);
            if (linked == null)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L("调度台尚未关联任何10米内的智能终端。", "調度台尚未關聯任何10米內的智能終端。", "Dispatch Pad is not within 10m of any Smart Terminal."), 3.0f);
                return;
            }
            string gid, mid, wlbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out gid, out mid, out wlbl, out isRem);

            _hasBoundTerminal = true;
            _boundGameId = gid;
            _boundMapId = mid;
            _boundWorldLabel = wlbl;
            _boundTerminalKey = GetTerrainObjectKey(linked);
            _boundTerminalPos = linked.transform.position;
            _boundTerminalZ = GetTerminalZ(linked);
            _boundPadKey = GetTerrainObjectKey(pad);
            _boundPadPos = pad.transform.position;
            if (!isRem) UpsertSavedHomeBase(gid, mid, wlbl, _boundTerminalKey, _boundPadKey, _boundTerminalPos, _boundTerminalZ, false);
            SaveNetworkConfig();

            OpenAirdropLoadoutWindow();
        }

        [HideFromIl2Cpp]
        public bool IsPlayerEquippingAirdropCaller()
        {
            if (AirdropCallerItemId == 0) return false;
            var spec = GameController.instance?.playerCharacter?.characterData?.characterEquipmentData?.specialEquipmentItemData;
            return spec != null && spec.itemId == AirdropCallerItemId;
        }

        [HideFromIl2Cpp]
        public bool TryHandleEquipAirdropCaller(HumanCharacterController hcc, InventoryData srcInv, ItemData item, bool unloadOriginal)
        {
            if (hcc == null || hcc.characterData == null || hcc.characterData.characterEquipmentData == null || item == null)
                return false;
            var eq = hcc.characterData.characterEquipmentData;
            if (eq.specialEquipmentItemData != null && eq.specialEquipmentItemData.Pointer == item.Pointer)
                return true;

            InventoryData invToRemove = srcInv;
            if (invToRemove == null)
                invToRemove = EquipmentUI_New.FindOwnerInventoryData(hcc.characterData, item);
            if (invToRemove != null)
                invToRemove.RemoveItem(item, true);
            else if (hcc.characterData.inventoryData != null)
                hcc.characterData.inventoryData.RemoveItem(item, true);

            var prev = eq.specialEquipmentItemData;
            eq.specialEquipmentItemData = null;
            if (unloadOriginal && prev != null)
            {
                try { hcc.ReturnSpecialEquipmentItem(prev); } catch { }
            }

            eq.specialEquipmentItemData = item;
            hcc.specialEquipmentFrameFlag = 2;

            try { hcc.RefreshOtherEquipments(); } catch { }
            try { hcc.RefreshEquipmentGains(); } catch { }
            try { hcc.OnEquipmentChange?.Invoke(); } catch { }

            if (!hcc.isRestoringEquipmentState)
            {
                PlayUiSfx(AudioController.instance?.equipClip);
                try { GameController.instance?.RefreshInventoryPanels(); } catch { }
            }

            ResolveBindingFromEquippedCaller();
            var ui = Shortcut_ActiveSkillUI.instance;
            if (ui != null) ui.Refresh();
            return true;
        }

        [HideFromIl2Cpp]
        private bool ResolveBindingFromEquippedCaller()
        {
            var spec = GameController.instance?.playerCharacter?.characterData?.characterEquipmentData?.specialEquipmentItemData;
            if (spec == null || spec.itemId != AirdropCallerItemId)
            {
                if (!_hasBoundTerminal && _savedHomeBases.Count > 0)
                    ApplyBoundHomeBaseRecord(_savedHomeBases[0], false, false);
                return _hasBoundTerminal;
            }

            try
            {
                string tk = spec.GetProperty(PROP_AE_TERM_KEY);
                string sx = spec.GetProperty(PROP_AE_TERM_X);
                string sy = spec.GetProperty(PROP_AE_TERM_Y);
                string sz = spec.GetProperty(PROP_AE_TERM_Z);
                string gid = spec.GetProperty(PROP_AE_GAME_ID);
                string mid = spec.GetProperty(PROP_AE_MAP_ID);
                string wlbl = spec.GetProperty(PROP_AE_WORLD_LABEL);
                float px, py;
                int pz = 0;
                if (!string.IsNullOrEmpty(sx) && !string.IsNullOrEmpty(sy) &&
                    float.TryParse(sx, NumberStyles.Float, CultureInfo.InvariantCulture, out px) &&
                    float.TryParse(sy, NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                {
                    if (!string.IsNullOrEmpty(sz)) int.TryParse(sz, NumberStyles.Integer, CultureInfo.InvariantCulture, out pz);

                    // 兼容老版本无 AE_GAME_ID 的呼叫器：优先从已保存基地列表匹配，否则若在本地存档补齐当前世界ID
                    if (string.IsNullOrEmpty(gid))
                    {
                        for (int i = 0; i < _savedHomeBases.Count; i++)
                        {
                            var r = _savedHomeBases[i];
                            if (r == null) continue;
                            if ((!string.IsNullOrEmpty(tk) && r.TerminalKey == tk) || Vector2.Distance(r.TerminalPos, new Vector2(px, py)) < 1.5f)
                            {
                                gid = r.GameId;
                                mid = r.MapId;
                                wlbl = r.WorldLabel;
                                break;
                            }
                        }
                        if (string.IsNullOrEmpty(gid))
                        {
                            string cg, cm, cw;
                            bool isRem;
                            GetCurrentWorldAndMapIdentity(out cg, out cm, out cw, out isRem);
                            if (!isRem && !string.IsNullOrEmpty(cg))
                            {
                                gid = cg;
                                mid = cm;
                                wlbl = cw;
                            }
                        }
                    }

                    _hasBoundTerminal = true;
                    _boundTerminalKey = tk ?? "";
                    _boundTerminalPos = new Vector2(px, py);
                    _boundTerminalZ = pz;
                    _boundPadKey = spec.GetProperty(PROP_AE_PAD_KEY) ?? _boundPadKey;
                    _boundGameId = gid ?? "";
                    _boundMapId = mid ?? "";
                    _boundWorldLabel = wlbl ?? "";

                    if (!string.IsNullOrEmpty(_boundGameId) && _boundGameId != REMOTE_HOST_GAME_ID && !string.IsNullOrEmpty(_boundMapId))
                    {
                        UpsertSavedHomeBase(_boundGameId, _boundMapId, _boundWorldLabel, _boundTerminalKey, _boundPadKey, _boundTerminalPos, _boundTerminalZ, false);
                    }
                    return true;
                }

                // 若该呼叫器尚无任何坐标属性（例如在好友联机房临时现造的，或旧档初次带入），自动继承本机最近使用的基地！
                if (_savedHomeBases.Count > 0)
                {
                    ApplyBoundHomeBaseRecord(_savedHomeBases[0], true, true);
                    return true;
                }
            }
            catch { }

            if (!_hasBoundTerminal && _savedHomeBases.Count > 0)
            {
                ApplyBoundHomeBaseRecord(_savedHomeBases[0], false, false);
            }
            return _hasBoundTerminal;
        }

        [HideFromIl2Cpp]
        private List<AirdropHomeBaseRecord> BuildSwitchableBaseList()
        {
            var list = new List<AirdropHomeBaseRecord>();
            for (int i = 0; i < _savedHomeBases.Count; i++)
            {
                if (_savedHomeBases[i] != null) list.Add(_savedHomeBases[i]);
            }

            // 若当前在联机客机中，列入当前联机房主基地（视野内实时获取，超出视野则从呼叫器已绑定的 REMOTE_HOST 属性兜底恢复，方便随时切回）
            bool isRemoteClient = NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient;
            if (isRemoteClient)
            {
                bool addedRemote = false;
                for (int i = 0; i < _airdropPadRegistry.Count; i++)
                {
                    var pad = _airdropPadRegistry[i];
                    if (!IsBuiltAirdropPad(pad)) continue;
                    var term = FindLinkedTerminalForPad(pad);
                    if (term != null)
                    {
                        string curMap = GameController.instance?.gameData?.mapData?.mapId ?? "";
                        list.Add(new AirdropHomeBaseRecord
                        {
                            GameId = REMOTE_HOST_GAME_ID,
                            MapId = curMap,
                            WorldLabel = L("当前联机房间", "當前連線房間", "Current Co-op Room"),
                            TerminalKey = GetTerrainObjectKey(term),
                            PadKey = GetTerrainObjectKey(pad),
                            TerminalPos = term.transform.position,
                            TerminalZ = GetTerminalZ(term),
                            UpdatedTicks = 0
                        });
                        addedRemote = true;
                        break;
                    }
                }
                if (!addedRemote)
                {
                    try
                    {
                        var spec = GameController.instance?.playerCharacter?.characterData?.characterEquipmentData?.specialEquipmentItemData;
                        string sGid = (spec != null && spec.itemId == AirdropCallerItemId) ? spec.GetProperty(PROP_AE_GAME_ID) : "";
                        float px = 0f, py = 0f;
                        int pz = 0;
                        bool hasCallerRem = (sGid == REMOTE_HOST_GAME_ID
                            && float.TryParse(spec.GetProperty(PROP_AE_TERM_X), NumberStyles.Float, CultureInfo.InvariantCulture, out px)
                            && float.TryParse(spec.GetProperty(PROP_AE_TERM_Y), NumberStyles.Float, CultureInfo.InvariantCulture, out py));
                        if (hasCallerRem)
                        {
                            int.TryParse(spec.GetProperty(PROP_AE_TERM_Z), NumberStyles.Integer, CultureInfo.InvariantCulture, out pz);
                            string sMid = spec.GetProperty(PROP_AE_MAP_ID);
                            list.Add(new AirdropHomeBaseRecord
                            {
                                GameId = REMOTE_HOST_GAME_ID,
                                MapId = !string.IsNullOrEmpty(sMid) ? sMid : (GameController.instance?.gameData?.mapData?.mapId ?? ""),
                                WorldLabel = L("当前联机房间", "當前連線房間", "Current Co-op Room"),
                                TerminalKey = spec.GetProperty(PROP_AE_TERM_KEY) ?? "",
                                PadKey = spec.GetProperty(PROP_AE_PAD_KEY) ?? "",
                                TerminalPos = new Vector2(px, py),
                                TerminalZ = pz,
                                UpdatedTicks = 0
                            });
                        }
                        else if (_hasBoundTerminal && _boundGameId == REMOTE_HOST_GAME_ID)
                        {
                            list.Add(new AirdropHomeBaseRecord
                            {
                                GameId = REMOTE_HOST_GAME_ID,
                                MapId = _boundMapId ?? "",
                                WorldLabel = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("当前联机房间", "當前連線房間", "Current Co-op Room"),
                                TerminalKey = _boundTerminalKey ?? "",
                                PadKey = _boundPadKey ?? "",
                                TerminalPos = _boundTerminalPos,
                                TerminalZ = _boundTerminalZ,
                                UpdatedTicks = 0
                            });
                        }
                    }
                    catch { }
                }
            }
            return list;
        }

        [HideFromIl2Cpp]
        private void CycleBoundHomeBase()
        {
            var opts = BuildSwitchableBaseList();
            if (opts.Count == 0) return;

            int curIdx = -1;
            for (int i = 0; i < opts.Count; i++)
            {
                var o = opts[i];
                if (o.GameId == _boundGameId && (o.GameId == REMOTE_HOST_GAME_ID || o.MapId == _boundMapId))
                {
                    curIdx = i;
                    break;
                }
            }
            int nextIdx = (curIdx + 1) % opts.Count;
            var picked = opts[nextIdx];
            _pendingRemoteQryId = "";
            _remoteHostCacheCounts.Clear();
            _remoteHostCacheReceivedTime = -100f;
            _remoteHostAirdropBoxCount = 0;
            _pendingRemoteMechQryId = "";
            _remoteHostMechCandidates.Clear();
            _remoteHostMechCacheTime = -100f;
            ApplyBoundHomeBaseRecord(picked, true, true);
            if (_isAirdropTerminalSession)
            {
                ClearCurrentModeStaging();
                _windowStart = 0;
                _resetScrollViewTopPending = true;
                _windowPrevStarts.Clear();
                _windowDirty = true;
            }
            RefreshAirdropTerminalSnapshot();
            PlayUiSfx(AudioController.instance?.switchClickClip ?? AudioController.instance?.buttonClickAudioClip);
            ShowToast(L(
                $"已切换空投源基地：{picked.WorldLabel} ({picked.TerminalPos.x:F0},{picked.TerminalPos.y:F0})",
                $"已切換空投源基地：{picked.WorldLabel} ({picked.TerminalPos.x:F0},{picked.TerminalPos.y:F0})",
                $"Switched Airdrop Base: {picked.WorldLabel} ({picked.TerminalPos.x:F0},{picked.TerminalPos.y:F0})"
            ), 2.8f);
        }

        [HideFromIl2Cpp]
        private bool IsSavedHomeBaseDiskMissing(AirdropHomeBaseRecord rec)
        {
            if (rec == null || string.IsNullOrEmpty(rec.GameId) || rec.GameId == REMOTE_HOST_GAME_ID)
                return false;
            try
            {
                string cg, cm, cw;
                bool isRem;
                GetCurrentWorldAndMapIdentity(out cg, out cm, out cw, out isRem);
                if (!isRem && !string.IsNullOrEmpty(cg) && cg == rec.GameId)
                    return false;

                string saveDir = GameConfigs.gameDataSavingPath;
                if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
                    return false;

                string prefix = rec.GameId + "_SlotIndex";
                string[] gameFiles = Directory.GetFiles(saveDir, prefix + "*.game");
                if (gameFiles != null && gameFiles.Length > 0)
                    return false;

                string mapBasePath = null;
                try { mapBasePath = GameConfigs.mapDataSavingPath; } catch { mapBasePath = null; }
                if (!string.IsNullOrEmpty(mapBasePath) && !string.IsNullOrEmpty(rec.MapId))
                {
                    string mapRoot = Path.Combine(mapBasePath, rec.MapId);
                    if (Directory.Exists(mapRoot) && IsMapExclusivelyOwnedByGame(mapRoot, rec.GameId))
                    {
                        string liveDir = Path.Combine(mapRoot, "Chunks");
                        if (Directory.Exists(liveDir) && ChunkDataManager.FolderHasChunkFiles(liveDir))
                            return false;
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private bool CanRemoveCurrentBoundHomeBase(out AirdropHomeBaseRecord targetRec)
        {
            targetRec = null;
            if (!_hasBoundTerminal || string.IsNullOrEmpty(_boundGameId) || _boundGameId == REMOTE_HOST_GAME_ID)
                return false;
            for (int i = 0; i < _savedHomeBases.Count; i++)
            {
                var r = _savedHomeBases[i];
                if (r != null && r.GameId == _boundGameId && r.MapId == _boundMapId)
                {
                    targetRec = r;
                    return true;
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void RequestOrConfirmRemoveCurrentBoundHomeBase()
        {
            AirdropHomeBaseRecord targetRec;
            if (!CanRemoveCurrentBoundHomeBase(out targetRec)) return;

            string key = targetRec.GameId + "|" + targetRec.MapId;
            string label = !string.IsNullOrEmpty(targetRec.WorldLabel) ? targetRec.WorldLabel : targetRec.MapId;
            if (_confirmDeleteHomeBaseKey != key || Time.unscaledTime > _confirmDeleteHomeBaseUntil)
            {
                _confirmDeleteHomeBaseKey = key;
                _confirmDeleteHomeBaseUntil = Time.unscaledTime + 4.0f;
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                ShowToast(L(
                    $"再次点击确认移除空投记录「{label}」（仅移出列表，不会删除磁盘存档）",
                    $"再次點擊確認移除空投記錄「{label}」（僅移出列表，不會刪除磁碟存檔）",
                    $"Click again within 4s to unlink \"{label}\" (save files remain untouched)"
                ), 3.6f);
                SyncAirdropUguiPanel();
                return;
            }

            _confirmDeleteHomeBaseKey = "";
            _confirmDeleteHomeBaseUntil = -100f;
            for (int i = _savedHomeBases.Count - 1; i >= 0; i--)
            {
                var r = _savedHomeBases[i];
                if (r != null && r.GameId == targetRec.GameId && r.MapId == targetRec.MapId)
                {
                    _savedHomeBases.RemoveAt(i);
                }
            }

            _pendingRemoteQryId = "";
            _remoteHostCacheCounts.Clear();
            _remoteHostCacheReceivedTime = -100f;
            _remoteHostAirdropBoxCount = 0;
            _pendingRemoteMechQryId = "";
            _remoteHostMechCandidates.Clear();
            _remoteHostMechCacheTime = -100f;
            if (_isAirdropTerminalSession)
            {
                ClearCurrentModeStaging();
                _windowStart = 0;
                _resetScrollViewTopPending = true;
                _windowPrevStarts.Clear();
                _windowDirty = true;
            }

            var nextOpts = BuildSwitchableBaseList();
            if (nextOpts.Count > 0)
            {
                ApplyBoundHomeBaseRecord(nextOpts[0], true, true);
            }
            else
            {
                _hasBoundTerminal = false;
                _boundGameId = "";
                _boundMapId = "";
                _boundWorldLabel = "";
                _boundTerminalKey = "";
                _boundPadKey = "";
                _boundTerminalPos = Vector2.zero;
                _boundTerminalZ = 0;
                var callers = CollectPlayerAirdropCallerItems();
                for (int i = 0; i < callers.Count; i++) StampCallerItemProperties(callers[i]);
                if (AeAirdropCallerAttr != null) SyncCallerAttrLocalizationStrings(AeAirdropCallerAttr);
                SaveNetworkConfig();
            }

            RefreshAirdropTerminalSnapshot();
            SyncAirdropUguiPanel();
            PlayUiSfx(AudioController.instance?.switchClickClip ?? AudioController.instance?.buttonClickAudioClip);
            ShowToast(L(
                $"已从空投源列表移除「{label}」（游戏存档文件未被修改）",
                $"已從空投源列表移除「{label}」（遊戲存檔檔案未被修改）",
                $"Removed \"{label}\" from Airdrop base list (save files untouched)"
            ), 3.0f);
        }

        [HideFromIl2Cpp]
        private int GetBoundLinkMode()
        {
            // 0 = 同图本地 (含未加载区块), 1 = 同存档跨岛屿/新地图, 2 = 跨存档/联机客机连本地电脑基地, 3 = 联机客机连当前房主基地
            if (!_hasBoundTerminal) return 0;
            string cg, cm, cw;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out cg, out cm, out cw, out isRem);

            if (isRem)
            {
                if (_boundGameId == REMOTE_HOST_GAME_ID) return 3;
                return 2;
            }
            if (!string.IsNullOrEmpty(_boundGameId) && !string.IsNullOrEmpty(cg) && _boundGameId != cg)
                return 2;
            if (!string.IsNullOrEmpty(_boundMapId) && !string.IsNullOrEmpty(cm) && _boundMapId != cm)
                return 1;
            return 0;
        }

        [HideFromIl2Cpp]
        private float ComputeAirdropFlightEtaSeconds(Vector2 targetWorldPos, out int linkMode, AirdropMode? modeOverride = null)
        {
            linkMode = GetBoundLinkMode();
            AirdropMode effectiveMode = modeOverride.HasValue ? modeOverride.Value : _airdropMode;
            if (effectiveMode == AirdropMode.Tactical)
            {
                int tactTier = GetCurrentTacticalTier();
                int idx = Mathf.Clamp(tactTier - 1, 0, MAX_TACTICAL_TIER - 1);
                if (tactTier >= MAX_TACTICAL_TIER) return 5.0f;
                if (linkMode == 2) return TACTICAL_TIER_CROSS_SAVE_ETA[idx];
                if (linkMode == 1) return TACTICAL_TIER_CROSS_ISLAND_ETA[idx];
                float tDist = Vector2.Distance(targetWorldPos, _boundTerminalPos);
                return Mathf.Clamp(5.0f + tDist / TACTICAL_TIER_SPEED_MPS[idx], 5.0f, TACTICAL_TIER_MAX_ETA[idx]);
            }
            if (linkMode == 2) return 20.0f;
            if (linkMode == 1) return 22.0f;
            float dist = Vector2.Distance(targetWorldPos, _boundTerminalPos);
            return Mathf.Clamp(5.0f + dist / 45.0f, 5.0f, 25.0f);
        }

        // ==========================================
        // 3. 户外校验、V 键触发 & 特殊装备 HUD 刷新
        // ==========================================
        [HideFromIl2Cpp]
        private bool CanCallAirdropAtPosition(Vector2 targetWorldPos, out string blockReason)
        {
            blockReason = null;
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            var cd = p != null ? p.characterData : null;
            if (gc == null || p == null || cd == null)
            {
                blockReason = L("角色状态未就绪。", "角色狀態未就緒。", "Player is not ready.");
                return false;
            }
            if (cd.zLevel != 0)
            {
                blockReason = L(
                    "头顶信号受阻！无人机无法进入地下或多层室内（需前往地面露天区 Z=0）。",
                    "頭頂信號受阻！無人機無法進入地下或高層室內（需前往地面露天區 Z=0）。",
                    "Signal blocked! Heavy Drone cannot enter underground or upper floors (surface Z=0 required)."
                );
                return false;
            }
            bool playerIndoors = gc.isPlayerInHouse;
            try { if (IndoorArbiter.s_applied) playerIndoors = true; } catch { }
            if (playerIndoors)
            {
                blockReason = L(
                    "当前处于室内/屋顶遮蔽下！无人机无法穿透建筑，请走到屋外露天地面呼叫。",
                    "當前處於室內/屋頂遮蔽下！無人機無法穿透建築，請走到屋外露天地面呼叫。",
                    "Signal blocked by roof! Heavy Drone cannot enter buildings — move outdoors to call."
                );
                return false;
            }

            var mc = MapController.instance;
            if (mc != null)
            {
                Vector2 playerPos = p.transform.position;
                bool checkingRemoteThrowTarget = Vector2.Distance(targetWorldPos, playerPos) > 0.25f;
                if (checkingRemoteThrowTarget)
                {
                    bool inBldT = false, isWater = false;
                    try { inBldT = mc.IsInBuilding(targetWorldPos); } catch { }
                    try { isWater = mc.IsWaterTileAtCoordinate(Vector2Int.RoundToInt(targetWorldPos)); } catch { }

                    if (inBldT)
                    {
                        blockReason = L(
                            "目标落点处于建筑物内部！请对准屋外空旷露天地面投掷信标。",
                            "目標落點處於建築物內部！請對準屋外空曠露天地面投擲信標。",
                            "Target spot is inside a building! Aim at open outdoor ground."
                        );
                        return false;
                    }
                    if (isWater)
                    {
                        blockReason = L(
                            "目标位置是水域，空投舱无法稳定着陆，请选择干燥陆地！",
                            "目標位置是水域，空投艙無法穩定著陸，請選擇乾燥陸地！",
                            "Target spot is water — choose solid dry ground!"
                        );
                        return false;
                    }
                }
            }
            return true;
        }

        [HideFromIl2Cpp]
        public void OnAirdropActiveSkillPressed()
        {
            if (!_cachedPlayerAlive || _cachedModalCoveringInventoryUi) return;
            EnsureAirdropContentInjectedImmediate();
            SyncActiveSaveCooldownContext(false);

            if (_airdropWindowOpen)
            {
                CloseAirdropLoadoutWindow();
                return;
            }

            if (_airdropStage == AirdropStage.Armed)
            {
                DisarmAirdropBeacon(true);
                return;
            }

            if (_airdropStage == AirdropStage.Mode1Returning)
            {
                float rem = Mathf.Max(0f, _stageDuration - _stageElapsed);
                ShowToast(L(
                    $"重型无人机正在吊运空投舱返航，预计 {rem:F1} 秒后完成！",
                    $"重型無人機正在吊運空投艙返航，預計 {rem:F1} 秒後完成！",
                    $"Heavy Drone hauling Supply Pod home — ETA {rem:F1}s!"
                ), 2.5f);
                return;
            }

            if (_airdropStage != AirdropStage.Idle)
            {
                float rem = Mathf.Max(0f, _stageDuration - _stageElapsed);
                ShowToast(L(
                    $"当前已有空投正在赶来，预计 {rem:F1} 秒后到达！",
                    $"當前已有空投正在趕來，預計 {rem:F1} 秒後到達！",
                    $"Airdrop already inbound — ETA {rem:F1}s!"
                ), 2.5f);
                return;
            }

            if (!ResolveBindingFromEquippedCaller())
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "【空投战术呼叫器】尚未绑定调度台！请回基地智能终端 10m 内与【重型空投调度台】交互绑定。",
                    "【空投戰術呼叫器】尚未綁定調度台！請回基地智能終端 10m 內與【重型空投調度台】互動綁定。",
                    "Airdrop Caller is unbound! Interact with a Heavy Airdrop Dispatch Pad near your Terminal first."
                ), 4.0f);
                return;
            }

            var p = GameController.instance?.playerCharacter;
            Vector2 pPos = p != null ? (Vector2)p.transform.position : Vector2.zero;
            string reason;
            if (!CanCallAirdropAtPosition(pPos, out reason))
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(reason, 3.8f);
                return;
            }

            bool supCd = _airdropSupplyCooldownRemaining > 0.05f;
            bool supPodBlock = HasUnexpiredSupplyPodOnGround();
            bool supReady = !supCd && !supPodBlock;
            bool tactReady = _airdropTacticalCooldownRemaining <= 0.05f;

            if (!supReady && !tactReady)
            {
                int sec = GetBothModesBlockedHudSeconds();
                ShowToast(L(
                    $"双模式空投均在冷却中（最快 {sec / 60}分{sec % 60:D2}秒 后就绪）：可先查看基地库存与预装物资。",
                    $"雙模式空投均在冷卻中（最快 {sec / 60}分{sec % 60:D2}秒 後就緒）：可先查看基地庫存與預裝物資。",
                    $"Both modes on cooldown ({sec / 60}m {sec % 60:D2}s): you may pre-stage items now."
                ), 3.4f);
            }
            else if (_airdropMode == AirdropMode.Supply && !supReady && tactReady)
            {
                if (supPodBlock)
                {
                    ShowToast(L(
                        "地面已有未返航补给舱：当前可直接切至【模式二：5槽火力】呼叫战术支援！",
                        "地面已有未返航補給艙：當前可直接切至【模式二：5槽火力】呼叫戰術支援！",
                        "Supply Pod on ground — switch to Mode 2 (Tactical Strike) to call ordnance now!"
                    ), 3.2f);
                }
                else
                {
                    int sec = Mathf.CeilToInt(_airdropSupplyCooldownRemaining);
                    ShowToast(L(
                        $"物资模式冷却中（剩余 {sec / 60}分{sec % 60:D2}秒），当前可切至【模式二：5槽火力】立即呼叫！",
                        $"物資模式冷卻中（剩餘 {sec / 60}分{sec % 60:D2}秒），當前可切至【模式二：5槽火力】立即呼叫！",
                        $"Supply on CD ({sec / 60}m {sec % 60:D2}s) — Mode 2 (Tactical Strike) is READY!"
                    ), 3.2f);
                }
            }
            else if (_airdropMode == AirdropMode.Tactical && !tactReady && supReady)
            {
                int sec = Mathf.CeilToInt(_airdropTacticalCooldownRemaining);
                ShowToast(L(
                    $"火力模式冷却中（剩余 {sec / 60}分{sec % 60:D2}秒），当前可切至【模式一：补给】呼叫物资！",
                    $"火力模式冷卻中（剩餘 {sec / 60}分{sec % 60:D2}秒），當前可切至【模式一：補給】呼叫物資！",
                    $"Tactical on CD ({sec / 60}m {sec % 60:D2}s) — Mode 1 (Supply Pod) is READY!"
                ), 3.2f);
            }

            OpenAirdropLoadoutWindow();
        }

        [HideFromIl2Cpp]
        public void RefreshAirdropActiveSkillSlotUI(Shortcut_ActiveSkillUI ui)
        {
            if (ui == null) return;
            SyncActiveSaveCooldownContext(false);
            var spec = GameController.instance?.playerCharacter?.characterData?.characterEquipmentData?.specialEquipmentItemData;
            if (spec == null || AirdropCallerItemId == 0 || spec.itemId != AirdropCallerItemId) return;

            EnsureAirdropWorldSprites();
            try
            {
                if (!ui.gameObject.activeSelf) ui.gameObject.SetActive(true);
                var parentT = ui.transform.Find("specialSkillUIParent");
                if (parentT != null && !parentT.gameObject.activeSelf) parentT.gameObject.SetActive(true);
                var tipT = ui.transform.Find("TipText");
                if (tipT != null) tipT.gameObject.SetActive(false);

                int bothBlockedSec = GetBothModesBlockedHudSeconds();

                if (ui.iconImage != null)
                {
                    if (_airdropCallerSprite != null) ui.iconImage.sprite = _airdropCallerSprite;
                    ui.iconImage.preserveAspect = true;
                    ui.iconImage.enabled = true;
                    if (_airdropStage == AirdropStage.Armed)
                        ui.iconImage.color = new Color(1.0f, 0.55f, 0.25f, 1.0f);
                    else if (bothBlockedSec > 0)
                        ui.iconImage.color = new Color(0.45f, 0.45f, 0.48f, 0.85f);
                    else
                        ui.iconImage.color = Color.white;
                }

                if (ui.keyText != null)
                {
                    if (_airdropStage == AirdropStage.Armed)
                    {
                        ui.keyText.text = "THROW";
                    }
                    else if (bothBlockedSec > 0)
                    {
                        ui.keyText.text = bothBlockedSec >= 60 ? $"{bothBlockedSec / 60}:{bothBlockedSec % 60:D2}" : $"{bothBlockedSec}s";
                    }
                    else
                    {
                        ui.RefreshKeyText();
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void ShowAirdropActiveSkillHoverTooltip(Shortcut_ActiveSkillUI ui)
        {
            if (ui == null || !IsPlayerEquippingAirdropCaller()) return;
            try
            {
                var rt = ui.GetComponent<RectTransform>();
                var tipPanel = DescriptionTipPanel.instance;
                if (rt == null || tipPanel == null) return;
                string desc = BuildAirdropActiveSkillHoverDescription();
                if (!string.IsNullOrEmpty(desc))
                {
                    tipPanel.ShowDescription(rt, desc, Vector2.zero, false);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private string BuildAirdropActiveSkillHoverDescription()
        {
            SyncActiveSaveCooldownContext(false);
            bool bound = ResolveBindingFromEquippedCaller();
            string title = L(
                "<b><color=#F09B38>重型无人机战术空投 [V]</color></b>",
                "<b><color=#F09B38>重型無人機戰術空投 [V]</color></b>",
                "<b><color=#F09B38>Heavy Drone Tactical Airdrop [V]</color></b>"
            );

            string bindLine;
            if (bound)
            {
                string wName = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("基地", "基地", "Base");
                bindLine = L(
                    $"<color=#88D8B0>已绑定终端：[{wName}] ({_boundTerminalPos.x:F0}, {_boundTerminalPos.y:F0})</color>",
                    $"<color=#88D8B0>已綁定終端：[{wName}] ({_boundTerminalPos.x:F0}, {_boundTerminalPos.y:F0})</color>",
                    $"<color=#88D8B0>Linked Terminal: [{wName}] ({_boundTerminalPos.x:F0}, {_boundTerminalPos.y:F0})</color>"
                );
            }
            else
            {
                bindLine = L(
                    "<color=#FF7070>未绑定基地调度台（请回基地与【重型空投调度台】交互绑定）</color>",
                    "<color=#FF7070>未綁定基地調度台（請回基地與【重型空投調度台】互動綁定）</color>",
                    "<color=#FF7070>Unbound (interact with a Heavy Airdrop Dispatch Pad at base)</color>"
                );
            }

            string supStatus;
            if (_airdropSupplyCooldownRemaining > 0.05f)
            {
                int s1 = Mathf.CeilToInt(_airdropSupplyCooldownRemaining);
                supStatus = L(
                    $"<color=#FF8A80>冷却剩余 {s1 / 60}分{s1 % 60:D2}秒（档位 {_airdropSupplyCooldownMinutes}分）</color>",
                    $"<color=#FF8A80>冷卻剩餘 {s1 / 60}分{s1 % 60:D2}秒（檔位 {_airdropSupplyCooldownMinutes}分）</color>",
                    $"<color=#FF8A80>CD {s1 / 60}m {s1 % 60:D2}s ({_airdropSupplyCooldownMinutes}m)</color>"
                );
            }
            else if (HasUnexpiredSupplyPodOnGround())
            {
                supStatus = L(
                    $"<color=#FFD54F>地面有未返航补给舱（档位 {_airdropSupplyCooldownMinutes}分）</color>",
                    $"<color=#FFD54F>地面有未返航補給艙（檔位 {_airdropSupplyCooldownMinutes}分）</color>",
                    $"<color=#FFD54F>Pod on Ground ({_airdropSupplyCooldownMinutes}m)</color>"
                );
            }
            else
            {
                supStatus = L(
                    $"<color=#80FFAA>就绪（冷却 {_airdropSupplyCooldownMinutes}分）</color>",
                    $"<color=#80FFAA>就緒（冷卻 {_airdropSupplyCooldownMinutes}分）</color>",
                    $"<color=#80FFAA>Ready ({_airdropSupplyCooldownMinutes}m CD)</color>"
                );
            }

            string tactStatus;
            if (_airdropTacticalCooldownRemaining > 0.05f)
            {
                int s2 = Mathf.CeilToInt(_airdropTacticalCooldownRemaining);
                tactStatus = L(
                    $"<color=#FF8A80>冷却剩余 {s2 / 60}分{s2 % 60:D2}秒（档位 {_airdropTacticalCooldownMinutes}分）</color>",
                    $"<color=#FF8A80>冷卻剩餘 {s2 / 60}分{s2 % 60:D2}秒（檔位 {_airdropTacticalCooldownMinutes}分）</color>",
                    $"<color=#FF8A80>CD {s2 / 60}m {s2 % 60:D2}s ({_airdropTacticalCooldownMinutes}m)</color>"
                );
            }
            else
            {
                tactStatus = L(
                    $"<color=#80FFAA>就绪（冷却 {_airdropTacticalCooldownMinutes}分）</color>",
                    $"<color=#80FFAA>就緒（冷卻 {_airdropTacticalCooldownMinutes}分）</color>",
                    $"<color=#80FFAA>Ready ({_airdropTacticalCooldownMinutes}m CD)</color>"
                );
            }

            string stateLine = (_airdropStage == AirdropStage.Armed)
                ? L(
                    "<color=#FFCA28>当前手持信标球：左键投出呼叫，右键/ESC 无损取消</color>\n",
                    "<color=#FFCA28>當前手持信標球：左鍵投出呼叫，右鍵/ESC 無損取消</color>\n",
                    "<color=#FFCA28>Beacon Armed: LMB throw / RMB or ESC cancel</color>\n"
                )
                : "";

            int pTier = GetCurrentPodTier();
            int tc, tr, ts;
            string tLbl;
            GetPodTierLayout(pTier, out tc, out tr, out ts, out tLbl);
            string modesLine = L(
                $"• 物资模式 [Lv.{pTier} {tLbl}={ts}格]：{supStatus}\n• 火力模式 [四角爆炸+自动炮塔]：{tactStatus}\n• 双模式冷却独立计算 · 需在地面露天区域呼叫",
                $"• 物資模式 [Lv.{pTier} {tLbl}={ts}格]：{supStatus}\n• 火力模式 [四角爆炸+自動砲塔]：{tactStatus}\n• 雙模式冷卻獨立計算 · 需在地面露天區域呼叫",
                $"• Mode 1 Supply [Lv.{pTier} {tLbl}={ts}]: {supStatus}\n• Mode 2 Strike [4x Frag + Turret]: {tactStatus}\n• Independent Cooldowns · Outdoor surface required"
            );

            return $"{title}\n{bindLine}\n{stateLine}{modesLine}";
        }

        [HideFromIl2Cpp]
        public bool ShouldSuppressCharacterActionInput(string btnName)
        {
            if (_airdropWindowOpen || Time.unscaledTime < _suppressCharacterInputUntil) return true;
            if (_airdropStage != AirdropStage.Armed) return false;
            return btnName == "Fire1" || btnName == "Fire2" || btnName == "Fire" ||
                   btnName == "Attack" || btnName == "Aim" || btnName == "Reload" ||
                   btnName == "Throw" || btnName == "Rolling" ||
                   btnName == "Holster Weapon" || btnName == "Holster";
        }

        [HideFromIl2Cpp]
        public bool TryHandleEscapeOnAirdrop()
        {
            if (_droneAudioPopupOpen)
            {
                CloseDroneAudioSettingsPopup();
                return true;
            }
            if (_airdropCooldownPopupOpen)
            {
                CloseAirdropCooldownSettingsPopup();
                return true;
            }
            if (_airdropWindowOpen)
            {
                CloseAirdropLoadoutWindow();
                return true;
            }
            if (_airdropStage == AirdropStage.Armed)
            {
                DisarmAirdropBeacon(true);
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void CloseAirdropUiAndDisarmOnModal()
        {
            if (_airdropWindowOpen) CloseAirdropLoadoutWindow();
            if (_airdropStage == AirdropStage.Armed) DisarmAirdropBeacon(false);
        }

        // ==========================================
        // 4. 远距离/实时基地终端读写（支持已加载与未加载区块）
        // ==========================================
        [HideFromIl2Cpp]
        private static bool IsFridgeNameHeuristic(string cn, string en)
        {
            if (!string.IsNullOrEmpty(cn) && (cn.Contains("冰箱") || cn.Contains("冰柜") || cn.Contains("冷藏") || cn.Contains("保鲜")))
                return true;
            if (!string.IsNullOrEmpty(en) && (en.IndexOf("Fridge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Freezer", StringComparison.OrdinalIgnoreCase) >= 0 ||
                en.IndexOf("Cooler", StringComparison.OrdinalIgnoreCase) >= 0))
                return true;
            return false;
        }

        [HideFromIl2Cpp]
        private void ResolveExternalDiskChunkDirs(string targetGameId, string targetMapId, string curGameId, string curMapId, bool isRemoteClient, out string primaryReadDir, out string mirrorWriteDir)
        {
            primaryReadDir = null;
            mirrorWriteDir = null;
            if (string.IsNullOrEmpty(targetMapId)) return;

            string mapBasePath = null;
            try { mapBasePath = GameConfigs.mapDataSavingPath; } catch { mapBasePath = null; }
            if (string.IsNullOrEmpty(mapBasePath)) return;

            string mapRoot = Path.Combine(mapBasePath, targetMapId);
            if (!Directory.Exists(mapRoot)) return;
            string liveDir = Path.Combine(mapRoot, "Chunks");

            // 1) 同存档跨岛屿 / 新地图
            if (!isRemoteClient && !string.IsNullOrEmpty(curGameId) && curGameId == targetGameId)
            {
                int curSlot = 5;
                try { if (GameController.instance?.gameData != null) curSlot = GameController.instance.gameData.saveSlotIndex; } catch { }
                string slotDir = null;
                try { slotDir = ChunkDataManager.GetSlotBackupFolderPath(targetMapId, targetGameId, curSlot); } catch { }

                bool liveAuth = false;
                try
                {
                    liveAuth = ChunkDataManager.instance?.liveAuthoritativeMapIds != null &&
                               ChunkDataManager.instance.liveAuthoritativeMapIds.Contains(targetMapId);
                }
                catch { liveAuth = false; }

                bool hasLive = Directory.Exists(liveDir) && ChunkDataManager.FolderHasChunkFiles(liveDir);
                bool hasSlot = !string.IsNullOrEmpty(slotDir) && Directory.Exists(slotDir) && ChunkDataManager.FolderHasChunkFiles(slotDir);

                if (liveAuth && hasLive)
                {
                    primaryReadDir = liveDir;
                    mirrorWriteDir = hasSlot ? slotDir : null;
                }
                else if (hasSlot)
                {
                    primaryReadDir = slotDir;
                    mirrorWriteDir = hasLive ? liveDir : null;
                }
                else if (hasLive)
                {
                    primaryReadDir = liveDir;
                }
                return;
            }

            // 2) 跨存档 / 好友联机客机连本地电脑存档
            string bestSlotDir = null;
            try
            {
                string saveDir = GameConfigs.gameDataSavingPath;
                if (!string.IsNullOrEmpty(saveDir) && Directory.Exists(saveDir) && !string.IsNullOrEmpty(targetGameId))
                {
                    string prefix = targetGameId + "_SlotIndex";
                    DateTime newestTime = DateTime.MinValue;
                    int bestSlot = -1;
                    string[] files = Directory.GetFiles(saveDir, prefix + "*.game");
                    for (int i = 0; i < files.Length; i++)
                    {
                        string fp = files[i];
                        if (!string.Equals(Path.GetExtension(fp), ".game", StringComparison.OrdinalIgnoreCase)) continue;
                        string fn = Path.GetFileNameWithoutExtension(fp);
                        if (!fn.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        int slotNum;
                        if (int.TryParse(fn.Substring(prefix.Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out slotNum))
                        {
                            DateTime wt = File.GetLastWriteTimeUtc(fp);
                            if (wt >= newestTime)
                            {
                                newestTime = wt;
                                bestSlot = slotNum;
                            }
                        }
                    }
                    if (bestSlot >= 0)
                    {
                        string candidate = ChunkDataManager.GetSlotBackupFolderPath(targetMapId, targetGameId, bestSlot);
                        if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate) && ChunkDataManager.FolderHasChunkFiles(candidate))
                            bestSlotDir = candidate;
                    }
                }
            }
            catch { bestSlotDir = null; }

            bool liveOk = Directory.Exists(liveDir) && ChunkDataManager.FolderHasChunkFiles(liveDir);
            if (!string.IsNullOrEmpty(bestSlotDir))
            {
                if (liveOk && !string.Equals(curMapId, targetMapId, StringComparison.OrdinalIgnoreCase))
                {
                    if (IsMapExclusivelyOwnedByGame(mapRoot, targetGameId) &&
                        GetLatestChunkWriteTimeUtc(liveDir) > GetLatestChunkWriteTimeUtc(bestSlotDir))
                    {
                        primaryReadDir = liveDir;
                        mirrorWriteDir = bestSlotDir;
                    }
                    else
                    {
                        primaryReadDir = bestSlotDir;
                        mirrorWriteDir = liveDir;
                    }
                }
                else
                {
                    primaryReadDir = bestSlotDir;
                }
            }
            else if (liveOk && !string.Equals(curMapId, targetMapId, StringComparison.OrdinalIgnoreCase))
            {
                primaryReadDir = liveDir;
            }
        }

        [HideFromIl2Cpp]
        private static DateTime GetLatestChunkWriteTimeUtc(string folder)
        {
            DateTime latest = DateTime.MinValue;
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return latest;
                string[] files = Directory.GetFiles(folder, "*.chunk");
                for (int i = 0; i < files.Length; i++)
                {
                    DateTime t = File.GetLastWriteTimeUtc(files[i]);
                    if (t > latest) latest = t;
                }
            }
            catch { }
            return latest;
        }

        [HideFromIl2Cpp]
        private static bool IsMapExclusivelyOwnedByGame(string mapRoot, string targetGameId)
        {
            try
            {
                if (string.IsNullOrEmpty(mapRoot) || string.IsNullOrEmpty(targetGameId) || !Directory.Exists(mapRoot))
                    return false;
                string ownPrefix = "Chunks_" + targetGameId + "_";
                string[] dirs = Directory.GetDirectories(mapRoot, "Chunks_*");
                for (int i = 0; i < dirs.Length; i++)
                {
                    string name = Path.GetFileName(dirs[i]);
                    if (string.IsNullOrEmpty(name)) continue;
                    if (!name.StartsWith(ownPrefix, StringComparison.OrdinalIgnoreCase))
                        return false;
                }
                return true;
            }
            catch { return false; }
        }

        private readonly Dictionary<int, sbyte> _todAttrContainerKindCache = new Dictionary<int, sbyte>();
        private readonly Dictionary<int, float> _todAttrFridgeAgingRateCache = new Dictionary<int, float>();

        [HideFromIl2Cpp]
        private sbyte GetTerrainObjectAttrStorageKind(GameController gc, int attrId, TerrainObjectAttr attr, out bool isFridgePrefab)
        {
            isFridgePrefab = false;
            if (attrId == CUSTOM_TERMINAL_ATTR_ID || attrId == CUSTOM_AIRDROP_PAD_ATTR_ID)
                return -1;

            sbyte cached;
            if (_todAttrContainerKindCache.TryGetValue(attrId, out cached))
            {
                if (cached >= 10)
                {
                    isFridgePrefab = true;
                    return (sbyte)(cached - 10);
                }
                return cached;
            }

            try { if (TerrainObject_Corpse.IsCorpseAttrId(attrId)) { _todAttrContainerKindCache[attrId] = -1; return -1; } } catch { }

            if (attr != null)
            {
                if (HasBlacklistedContainerKeyword(attr.chineseName, false) ||
                    HasBlacklistedContainerKeyword(attr.name, false) ||
                    HasBlacklistedContainerKeyword(attr.englishName, true) ||
                    HasBlacklistedContainerKeyword(attr.name, true))
                {
                    _todAttrContainerKindCache[attrId] = -1;
                    return -1;
                }
            }

            sbyte resolved = -1;
            try
            {
                GameObject prefabGo = gc != null ? gc.GetTerrainObjectPrefabById(attrId) : null;
                TerrainObject prefabObj = prefabGo != null ? prefabGo.GetComponent<TerrainObject>() : null;
                if (prefabObj != null)
                {
                    bool excluded = false;
                    if (prefabObj.TryCast<TerrainObject_Corpse>() != null ||
                        prefabObj.TryCast<TerrainObject_HordeCorpseHeap>() != null ||
                        prefabObj.TryCast<TerrainObject_CorpsePile>() != null ||
                        prefabObj.TryCast<TerrainObject_Furniture_Inventory_LootObject>() != null ||
                        prefabObj.TryCast<TerrainObject_Furniture_Inventory_VehicleWreckage>() != null ||
                        prefabObj.TryCast<TerrainObject_Furniture_Inventory_RailWreck>() != null ||
                        prefabObj.TryCast<TerrainObject_Furniture_Inventory_GasDispenser>() != null ||
                        prefabObj.TryCast<TerrainObject_Furniture_Inventory_Grinder>() != null ||
                        prefabObj.TryCast<TerrainObject_NppCoreVault>() != null ||
                        prefabObj.TryCast<TerrainObject_SupplyBox>() != null ||
                        prefabObj.TryCast<TerrainObject_Production_BatteryCharger>() != null ||
                        prefabObj.TryCast<TerrainObject_DestroyedMech>() != null ||
                        prefabObj.TryCast<TerrainObject_LizardNest>() != null ||
                        prefabObj.TryCast<TerrainObject_PythonLair>() != null ||
                        prefabObj.TryCast<TerrainObject_SporeNest>() != null ||
                        prefabObj.TryCast<TerrainObject_ScavengerCamp>() != null ||
                        prefabObj.TryCast<TerrainObject_DogCage>() != null ||
                        prefabObj.TryCast<TerrainObject_PlantingPot>() != null ||
                        prefabObj.TryCast<TerrainObject_Crop>() != null ||
                        prefabObj.TryCast<TerrainObject_WaterWell>() != null)
                    {
                        excluded = true;
                    }
                    if (!excluded) { try { if (NearbyStorageLocator.IsCraftStation(prefabObj)) excluded = true; } catch { } }
                    if (!excluded)
                    {
                        try
                        {
                            if (prefabObj.GetComponent<CharacterLootObject>() != null ||
                                prefabObj.GetComponent<LootObject>() != null ||
                                prefabObj.GetComponent<PhysicalCorpseFX>() != null ||
                                HasBlacklistedContainerKeyword(prefabObj.gameObject.name, true))
                            {
                                excluded = true;
                            }
                        }
                        catch { }
                    }
                    if (!excluded)
                    {
                        var furn = prefabObj.TryCast<TerrainObject_Furniture_Inventory>();
                        var prodInv = prefabObj.TryCast<TerrainObject_Production_Inventory>();
                        var fridge = prefabObj.TryCast<TerrainObject_Production_Fridge>();
                        if (furn != null || prodInv != null || fridge != null)
                        {
                            isFridgePrefab = (fridge != null);
                            if (fridge != null)
                                _todAttrFridgeAgingRateCache[attrId] = Mathf.Clamp01(fridge.foodAgingRateWhenPowered);
                            resolved = (prodInv != null || (furn != null && furn.isPlayerBuiltContainer) || (fridge != null && fridge.isPlayerBuiltContainer))
                                ? (sbyte)1 : (sbyte)2;
                        }
                    }
                }
                else if (attr != null)
                {
                    bool fridgeName = IsFridgeNameHeuristic(attr.chineseName ?? "", attr.englishName ?? "");
                    if (!attr.isProductionObject || attr.productionObjectType == ProductionObjectType.StorageBox || fridgeName)
                    {
                        isFridgePrefab = fridgeName;
                        resolved = attr.canBeBuilt ? (sbyte)1 : (sbyte)2;
                    }
                }
            }
            catch { }

            if (resolved <= 0)
            {
                _todAttrContainerKindCache[attrId] = -1;
                return -1;
            }
            _todAttrContainerKindCache[attrId] = isFridgePrefab ? (sbyte)(resolved + 10) : resolved;
            return resolved;
        }

        [HideFromIl2Cpp]
        private float GetFridgeAgingRateForAttr(GameController gc, int attrId)
        {
            float cached;
            if (_todAttrFridgeAgingRateCache.TryGetValue(attrId, out cached))
                return cached;

            float rate = 0f;
            try
            {
                GameObject prefabGo = gc != null ? gc.GetTerrainObjectPrefabById(attrId) : null;
                var fridge = prefabGo != null ? prefabGo.GetComponent<TerrainObject_Production_Fridge>() : null;
                if (fridge != null)
                    rate = Mathf.Clamp01(fridge.foodAgingRateWhenPowered);
            }
            catch { rate = 0f; }

            _todAttrFridgeAgingRateCache[attrId] = rate;
            return rate;
        }

        [HideFromIl2Cpp]
        private static void ApplyOfflineFridgeColdCreditToCopy(ItemData copy, AirdropRemoteContainerTarget tgt)
        {
            if (copy == null || tgt == null || tgt.ColdCreditSettledInPlace || tgt.PendingColdCredit <= 0f)
                return;

            try
            {
                FoodRefrigeration.ApplyColdCreditToItem(copy, tgt.PendingColdCredit, tgt.ColdCreditNow);
                if (copy.inventoryData != null)
                    FoodRefrigeration.ApplyColdCredit(copy.inventoryData, tgt.PendingColdCredit, tgt.ColdCreditNow);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static bool SettleOfflineFridgeInPlaceBeforeDeposit(AirdropRemoteContainerTarget tgt)
        {
            if (tgt == null || tgt.LiveTerrainObj != null || tgt.UnloadedTod == null || tgt.Inv == null)
                return false;
            if (tgt.ColdCreditSettledInPlace || tgt.PendingColdCredit <= 0f)
                return false;

            try
            {
                FoodRefrigeration.ApplyColdCredit(tgt.Inv, tgt.PendingColdCredit, tgt.ColdCreditNow);
                tgt.UnloadedTod.SetProperty(
                    TerrainObject_Production_Fridge.PROP_LAST_REFRIGERATION_TIME,
                    tgt.ColdCreditNow.ToString(CultureInfo.InvariantCulture));
                tgt.PendingColdCredit = 0f;
                tgt.ColdCreditSettledInPlace = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static float GetEffectivePerishableFreshScore(ItemData it, AirdropRemoteContainerTarget tgt)
        {
            if (it == null || it.properties == null || it.properties.Length <= 0)
                return float.MinValue;
            float prod = it.properties[0];
            if (tgt != null && !tgt.ColdCreditSettledInPlace && tgt.PendingColdCredit > 0f)
                return Mathf.Min(prod + tgt.PendingColdCredit, tgt.ColdCreditNow);
            return prod;
        }

        [HideFromIl2Cpp]
        private void ExtractTargetsFromChunkData(
            ChunkData cd,
            Vector2Int cc,
            Vector2 termPos,
            int termZ,
            float cw,
            float ch,
            bool en,
            GameController gc,
            HashSet<IntPtr> seenInvPtrs,
            ChunkData unloadedOwner,
            ExternalDiskChunkHandle diskHandle,
            List<AirdropRemoteContainerTarget> targets,
            bool sameSaveTimeline)
        {
            if (cd == null) return;
            Vector2 chunkOrigin;
            try { chunkOrigin = -MapController.WorldToChunkLocal(Vector2.zero, cc); }
            catch { chunkOrigin = new Vector2(cc.x * cw, cc.y * ch); }

            if (cd.terrainObjectList != null)
            {
                for (int i = 0; i < cd.terrainObjectList.Count; i++)
                {
                    var tod = cd.terrainObjectList[i];
                    if (tod == null) continue;
                    if (tod.zLayer != termZ) continue;
                    if (tod.objectAttrId == CUSTOM_TERMINAL_ATTR_ID || tod.objectAttrId == CUSTOM_AIRDROP_PAD_ATTR_ID) continue;

                    TerrainObjectAttr attr = null;
                    if (gc != null && gc.terrainObjectAttrDic != null && gc.terrainObjectAttrDic.ContainsKey(tod.objectAttrId))
                        attr = gc.terrainObjectAttrDic[tod.objectAttrId];

                    bool isFridgePrefab;
                    sbyte kind = GetTerrainObjectAttrStorageKind(gc, tod.objectAttrId, attr, out isFridgePrefab);
                    if (kind <= 0) continue;

                    string cn = attr != null ? (attr.chineseName ?? "") : "";
                    string enName = attr != null ? (attr.englishName ?? "") : "";
                    string custom = tod.customName ?? "";
                    if (HasBlacklistedContainerKeyword(custom, false) || HasBlacklistedContainerKeyword(custom, true))
                        continue;

                    InventoryData inv = tod.inventoryData;
                    if (inv == null && tod.productionData != null)
                        inv = tod.productionData.inventoryData1;
                    if (inv == null || inv.isLocked) continue;

                    if (tod.isPlayerBuilt || kind == 1)
                    {
                        if (!tod.craftFinishFlag && (inv.itemList == null || inv.itemList.Count == 0))
                            continue;
                    }
                    else
                    {
                        if (!tod.initFlag && (inv.itemList == null || inv.itemList.Count == 0))
                            continue;
                    }

                    if (string.IsNullOrEmpty(custom) &&
                        (HasBlacklistedContainerKeyword(inv.inventoryTitleName, false) ||
                         HasBlacklistedContainerKeyword(inv.inventoryTitleName, true)))
                        continue;

                    if (!seenInvPtrs.Add(inv.Pointer)) continue;

                    bool isFridge = isFridgePrefab || IsFridgeNameHeuristic(cn, enName) || IsFridgeNameHeuristic(custom, custom);
                    bool isPoweredFridge = false;
                    float pendingColdCredit = 0f;
                    float coldCreditNow = 0f;
                    if (isFridge)
                    {
                        if (isFridgePrefab)
                        {
                            string poweredStr = null;
                            try { poweredStr = tod.GetProperty(TerrainObject_Production_Fridge.PROP_POWERED_AT_LAST_TICK); } catch { poweredStr = null; }
                            isPoweredFridge = string.Equals(poweredStr, "1", StringComparison.Ordinal);

                            if (isPoweredFridge && sameSaveTimeline && gc != null && gc.gameData != null)
                            {
                                coldCreditNow = gc.gameData.inGameTime;
                                float lastTime = coldCreditNow;
                                string lastStr = null;
                                try { lastStr = tod.GetProperty(TerrainObject_Production_Fridge.PROP_LAST_REFRIGERATION_TIME); } catch { lastStr = null; }
                                if (!string.IsNullOrEmpty(lastStr))
                                {
                                    float parsedLast;
                                    if (float.TryParse(lastStr, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out parsedLast))
                                        lastTime = parsedLast;
                                }
                                float elapsed = coldCreditNow - lastTime;
                                if (elapsed > 0f)
                                {
                                    float agingRate = GetFridgeAgingRateForAttr(gc, tod.objectAttrId);
                                    float credit = (1f - Mathf.Clamp01(agingRate)) * elapsed;
                                    if (credit > 0f)
                                        pendingColdCredit = credit;
                                }
                            }
                        }
                        else
                        {
                            isPoweredFridge = true;
                        }
                    }

                    Vector2 lp = tod.localPosition;
                    if (Mathf.Abs(lp.x) < 0.0001f && Mathf.Abs(lp.y) < 0.0001f &&
                        (Mathf.Abs(tod.localPositionX) > 0.0001f || Mathf.Abs(tod.localPositionY) > 0.0001f))
                    {
                        lp = new Vector2(tod.localPositionX, tod.localPositionY);
                    }
                    float maxLocalX = cw * 0.65f + 6f;
                    float maxLocalY = ch * 0.65f + 6f;
                    Vector2 worldPos = (lp.x >= -maxLocalX && lp.x <= cw + 6f && lp.y >= -maxLocalY && lp.y <= ch + 6f)
                        ? (chunkOrigin + lp)
                        : lp;
                    float d = GetTerminalRangeMetric(termPos, worldPos);
                    if (d > MAX_CONTAINER_WIRE_RADIUS) continue;

                    string key = !string.IsNullOrEmpty(tod.terrainObejctGUID)
                        ? ("G_" + tod.terrainObejctGUID.Replace(":", "_"))
                        : string.Format(CultureInfo.InvariantCulture, "P_{0:F1},{1:F1},{2}", worldPos.x, worldPos.y, tod.zLayer);
                    if (_disconnectedContainerKeys.Contains(key)) continue;

                    targets.Add(new AirdropRemoteContainerTarget
                    {
                        Key = key,
                        Inv = inv,
                        UnloadedTod = tod,
                        UnloadedChunk = unloadedOwner,
                        ExternalDiskHandle = diskHandle,
                        IsFridge = isFridge,
                        IsPoweredFridge = isPoweredFridge,
                        IsVehicle = false,
                        WorldPos = worldPos,
                        PendingColdCredit = pendingColdCredit,
                        ColdCreditNow = coldCreditNow,
                        ColdCreditSettledInPlace = false
                    });
                }
            }

            if (cd.vehicleDataList != null)
            {
                var vInvs = new List<InventoryData>();
                for (int i = 0; i < cd.vehicleDataList.Count; i++)
                {
                    var vd = cd.vehicleDataList[i];
                    if (vd == null || vd.zLevel != termZ) continue;
                    if (_disconnectedVehicleIds.Contains(vd.vehicleId)) continue;
                    Vector2 vPos = vd.worldCoordinate;
                    if (GetTerminalRangeMetric(termPos, vPos) > MAX_VEHICLE_WIRE_RADIUS) continue;

                    vInvs.Clear();
                    if (vd.inventoryData != null) vInvs.Add(vd.inventoryData);
                    try
                    {
                        var tmp = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                        vd.CollectStorageInventories(tmp);
                        for (int k = 0; k < tmp.Count; k++)
                        {
                            if (tmp[k] != null && !vInvs.Contains(tmp[k])) vInvs.Add(tmp[k]);
                        }
                    }
                    catch { }

                    for (int j = 0; j < vInvs.Count; j++)
                    {
                        var inv = vInvs[j];
                        if (inv == null || inv.isLocked || !seenInvPtrs.Add(inv.Pointer)) continue;
                        targets.Add(new AirdropRemoteContainerTarget
                        {
                            Key = "VEH_" + vd.vehicleId,
                            Inv = inv,
                            UnloadedVehicle = vd,
                            UnloadedChunk = unloadedOwner,
                            ExternalDiskHandle = diskHandle,
                            IsVehicle = true,
                            WorldPos = vPos
                        });
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void CollectBoundTerminalTargets(
            List<AirdropRemoteContainerTarget> targets,
            HashSet<ChunkData> touchedUnloadedChunks,
            HashSet<ExternalDiskChunkHandle> externalHandlesOut)
        {
            CollectBoundTerminalTargetsForBase(
                _hasBoundTerminal,
                _boundGameId,
                _boundMapId,
                _boundTerminalPos,
                _boundTerminalZ,
                targets,
                touchedUnloadedChunks,
                externalHandlesOut);
        }

        [HideFromIl2Cpp]
        private void CollectBoundTerminalTargetsForBase(
            bool hasBase,
            string targetGameId,
            string targetMapId,
            Vector2 termPos,
            int termZ,
            List<AirdropRemoteContainerTarget> targets,
            HashSet<ChunkData> touchedUnloadedChunks,
            HashSet<ExternalDiskChunkHandle> externalHandlesOut)
        {
            targets.Clear();
            if (!hasBase) return;

            var mc = MapController.instance;
            var cdm = ChunkDataManager.instance;
            var gc = GameController.instance;
            if (mc == null) return;

            string curGameId, curMapId, curWorldLabel;
            bool isRemoteClient;
            GetCurrentWorldAndMapIdentity(out curGameId, out curMapId, out curWorldLabel, out isRemoteClient);

            bool sameLiveMap = false;
            bool isCoopHostTarget = false;
            if (isRemoteClient)
            {
                if (targetGameId == REMOTE_HOST_GAME_ID &&
                    (string.IsNullOrEmpty(targetMapId) || string.IsNullOrEmpty(curMapId) || targetMapId == curMapId))
                {
                    sameLiveMap = true;
                    isCoopHostTarget = true;
                }
            }
            else if (!string.IsNullOrEmpty(curGameId) &&
                     (string.IsNullOrEmpty(targetGameId) || targetGameId == curGameId) &&
                     (string.IsNullOrEmpty(targetMapId) || string.IsNullOrEmpty(curMapId) || targetMapId == curMapId))
            {
                sameLiveMap = true;
            }

            var minChunk = MapController.WorldToChunkCoordinate(termPos + new Vector2(-16f, -16f));
            var maxChunk = MapController.WorldToChunkCoordinate(termPos + new Vector2(16f, 16f));
            int cMinX = Mathf.Min(minChunk.x, maxChunk.x);
            int cMaxX = Mathf.Max(minChunk.x, maxChunk.x);
            int cMinY = Mathf.Min(minChunk.y, maxChunk.y);
            int cMaxY = Mathf.Max(minChunk.y, maxChunk.y);

            var seenInvPtrs = new HashSet<IntPtr>();
            bool en = IsEnStatic();
            float cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 32f;
            float ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 32f;

            // Mode A/B: 当前正在玩的这张地图（活跃区块实时对象 + 未加载区块由 ChunkDataManager 读取）
            if (sameLiveMap)
            {
                bool anyActiveChunk = false;
                for (int cx = cMinX; cx <= cMaxX; cx++)
                {
                    for (int cy = cMinY; cy <= cMaxY; cy++)
                    {
                        if (mc.IsChunkCoordinateActive(new Vector2Int(cx, cy)))
                        {
                            anyActiveChunk = true;
                            break;
                        }
                    }
                    if (anyActiveChunk) break;
                }

                if (anyActiveChunk)
                {
                    try
                    {
                        var allTerrain = UnityEngine.Object.FindObjectsOfType<TerrainObject>(true);
                        if (allTerrain != null)
                        {
                            for (int i = 0; i < allTerrain.Length; i++)
                            {
                                var obj = allTerrain[i];
                                if (obj == null || obj.objectData == null) continue;
                                if (obj.objectData.zLayer != termZ) continue;
                                if (!IsStorageContainer(obj)) continue;
                                float d = GetTerminalRangeMetric(termPos, obj.transform.position);
                                if (d > MAX_CONTAINER_WIRE_RADIUS) continue;
                                string key = GetTerrainObjectKey(obj);
                                if (_disconnectedContainerKeys.Contains(key)) continue;
                                var inv = ResolveContainerInventory(obj);
                                if (inv == null || inv.isLocked || !seenInvPtrs.Add(inv.Pointer)) continue;

                                targets.Add(new AirdropRemoteContainerTarget
                                {
                                    Key = key,
                                    Inv = inv,
                                    LiveTerrainObj = obj,
                                    IsFridge = IsFridgeContainer(obj),
                                    IsPoweredFridge = IsPoweredFridge(obj),
                                    IsVehicle = false,
                                    IsLiveCoopHost = isCoopHostTarget,
                                    WorldPos = obj.transform.position
                                });
                            }
                        }
                    }
                    catch { }

                    try
                    {
                        var allVeh = UnityEngine.Object.FindObjectsOfType<BasicVehicle>();
                        if (allVeh != null)
                        {
                            var vInvs = new List<InventoryData>();
                            for (int i = 0; i < allVeh.Length; i++)
                            {
                                var v = allVeh[i];
                                if (v == null || v.vehicleData == null || !v.gameObject.activeInHierarchy) continue;
                                if (v.vehicleData.zLevel != termZ) continue;
                                float d = GetTerminalRangeMetric(termPos, v.transform.position);
                                if (d > MAX_VEHICLE_WIRE_RADIUS) continue;
                                if (_disconnectedVehicleIds.Contains(v.vehicleData.vehicleId)) continue;

                                vInvs.Clear();
                                if (v.vehicleData.inventoryData != null) vInvs.Add(v.vehicleData.inventoryData);
                                try
                                {
                                    var tmp = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                                    v.vehicleData.CollectStorageInventories(tmp);
                                    for (int k = 0; k < tmp.Count; k++)
                                    {
                                        if (tmp[k] != null && !vInvs.Contains(tmp[k])) vInvs.Add(tmp[k]);
                                    }
                                }
                                catch { }

                                for (int j = 0; j < vInvs.Count; j++)
                                {
                                    var inv = vInvs[j];
                                    if (inv == null || inv.isLocked || !seenInvPtrs.Add(inv.Pointer)) continue;
                                    targets.Add(new AirdropRemoteContainerTarget
                                    {
                                        Key = "VEH_" + v.vehicleData.vehicleId,
                                        Inv = inv,
                                        LiveVehicle = v,
                                        UnloadedVehicle = v.vehicleData,
                                        IsVehicle = true,
                                        IsLiveCoopHost = isCoopHostTarget,
                                        WorldPos = v.transform.position
                                    });
                                }
                            }
                        }
                    }
                    catch { }
                }

                // 仅房主/单机才读取当前地图的 ChunkData；绝不可跳过活跃区块，因为玩家在地面(Z=0)而终端在地下室(Z=-1)时
                // 活跃区块仅实例化当前楼层对象，地下室容器数据仍完整保存在 BasicChunk.chunkData.terrainObjectList 中！
                if (!isRemoteClient)
                {
                    for (int cx = cMinX; cx <= cMaxX; cx++)
                    {
                        for (int cy = cMinY; cy <= cMaxY; cy++)
                        {
                            var cc = new Vector2Int(cx, cy);
                            ChunkData cd = null;
                            bool isActive = false;
                            try { isActive = mc.IsChunkCoordinateActive(cc); } catch { isActive = false; }
                            if (isActive)
                            {
                                try
                                {
                                    var bc = mc.GetChunkByCoordinate(cc);
                                    if (bc != null) cd = bc.chunkData;
                                }
                                catch { cd = null; }
                                if (cd == null && cdm != null)
                                {
                                    try { cd = cdm.LoadChunkDataFromCache(cc); } catch { cd = null; }
                                }
                            }
                            else if (cdm != null)
                            {
                                bool existsOnDisk = false;
                                try { existsOnDisk = cdm.HasChunkDataOrRecoverable(cc); } catch { existsOnDisk = false; }
                                if (!existsOnDisk) continue;
                                try { cd = cdm.LoadChunkDataFromCache(cc) ?? cdm.LoadChunkData(cc); } catch { cd = null; }
                            }
                            if (cd == null) continue;

                            int beforeCount = targets.Count;
                            ExtractTargetsFromChunkData(cd, cc, termPos, termZ, cw, ch, en, gc, seenInvPtrs, cd, null, targets, true);
                            if (touchedUnloadedChunks != null && targets.Count > beforeCount)
                                touchedUnloadedChunks.Add(cd);
                        }
                    }
                }
                return;
            }

            // Mode C: 同存档跨岛屿新地图 OR 跨存档/联机客机连本地电脑存档基地
            string primaryReadDir, mirrorWriteDir;
            ResolveExternalDiskChunkDirs(targetGameId, targetMapId, curGameId, curMapId, isRemoteClient, out primaryReadDir, out mirrorWriteDir);
            if (string.IsNullOrEmpty(primaryReadDir) || !Directory.Exists(primaryReadDir)) return;

            bool sameSaveTimeline = !isRemoteClient &&
                !string.IsNullOrEmpty(curGameId) &&
                (string.IsNullOrEmpty(targetGameId) || string.Equals(targetGameId, curGameId, StringComparison.Ordinal));

            for (int cx = cMinX; cx <= cMaxX; cx++)
            {
                for (int cy = cMinY; cy <= cMaxY; cy++)
                {
                    var cc = new Vector2Int(cx, cy);
                    string fn = string.Format(CultureInfo.InvariantCulture, "{0}_{1}.chunk", cx, cy);
                    string fullPath = Path.Combine(primaryReadDir, fn);
                    if (!File.Exists(fullPath)) continue;
                    try
                    {
                        if (ChunkDataManager.IsZeroFilledChunkFile(fullPath)) continue;
                        byte[] raw = File.ReadAllBytes(fullPath);
                        if (raw == null || raw.Length == 0) continue;
                        var il2cppBuf = new Il2CppStructArray<byte>(raw);
                        var stream = new Il2CppSystem.IO.MemoryStream(il2cppBuf);
                        ChunkData cd = ZZProtoModel.Deserialize<ChunkData>(stream);
                        InventoryData.RunDeferredDeserializeRepairs();
                        if (cd == null) continue;

                        var handle = new ExternalDiskChunkHandle
                        {
                            Cd = cd,
                            PrimaryPath = fullPath,
                            MirrorPath = !string.IsNullOrEmpty(mirrorWriteDir) ? Path.Combine(mirrorWriteDir, fn) : null,
                            Dirty = false
                        };
                        if (externalHandlesOut != null) externalHandlesOut.Add(handle);
                        ExtractTargetsFromChunkData(cd, cc, termPos, termZ, cw, ch, en, gc, seenInvPtrs, null, handle, targets, sameSaveTimeline);
                    }
                    catch (Exception ex)
                    {
                        AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] 读取跨地图/跨存档区块失败 (" + fn + "): " + ex.Message);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void FlushModifiedExternalDiskChunks(HashSet<ExternalDiskChunkHandle> externalHandles)
        {
            if (externalHandles == null || externalHandles.Count == 0) return;
            foreach (var h in externalHandles)
            {
                if (h == null || !h.Dirty || h.Cd == null || string.IsNullOrEmpty(h.PrimaryPath)) continue;
                Il2CppStructArray<byte> buf = null;
                try
                {
                    int len = 0;
                    buf = ChunkDataManager.SerializeChunkToBuffer(h.Cd, out len);
                    if (buf != null && len > 0)
                    {
                        var err = ChunkDataManager.WriteChunkFileWithRetry(h.PrimaryPath, h.PrimaryPath + ".aetmp", buf, len, true);
                        if (err != null)
                        {
                            AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] 写入外部区块文件警告: " + err.Message);
                        }
                        if (!string.IsNullOrEmpty(h.MirrorPath))
                        {
                            string mDir = Path.GetDirectoryName(h.MirrorPath);
                            if (!string.IsNullOrEmpty(mDir) && Directory.Exists(mDir))
                                ChunkDataManager.WriteChunkFileWithRetry(h.MirrorPath, h.MirrorPath + ".aetmp", buf, len, true);
                        }
                    }
                }
                catch (Exception ex)
                {
                    AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] FlushExternalDiskChunk 异常: " + ex.Message);
                }
                finally
                {
                    if (buf != null)
                    {
                        try { ChunkDataManager.ReturnChunkBuffer(buf); } catch { }
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void FlushTouchedUnloadedChunks(HashSet<ChunkData> touchedUnloadedChunks)
        {
            if (touchedUnloadedChunks == null || touchedUnloadedChunks.Count == 0) return;
            var cdm = ChunkDataManager.instance;
            if (cdm == null) return;
            var mc = MapController.instance;
            foreach (var cd in touchedUnloadedChunks)
            {
                if (cd == null) continue;
                try
                {
                    cd.pendingSaveFlag = true;
                    bool isActive = false;
                    try { isActive = mc != null && mc.IsChunkCoordinateActive(cd.coordinate); } catch { isActive = false; }
                    if (isActive)
                    {
                        cd.SaveChunk(true);
                    }
                    else
                    {
                        if (!cdm.SaveChunkDataAsync(cd))
                            cdm.SaveChunkData(cd);
                    }
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private static void MarkTargetInventoryDirty(AirdropRemoteContainerTarget t, ItemData changedItem)
        {
            if (t == null || t.Inv == null) return;
            try { t.Inv.SetOccupyDataDirty(); } catch { }
            try { t.Inv.RefreshTotalItemWeight(); } catch { }
            if (t.ExternalDiskHandle != null)
            {
                t.ExternalDiskHandle.Dirty = true;
                return;
            }
            try
            {
                if (changedItem != null) t.Inv.NotifyDataChanged(true, changedItem, false);
                else t.Inv.NotifyDataChanged(false, null, true);
            }
            catch { }
            if (t.UnloadedChunk != null) t.UnloadedChunk.pendingSaveFlag = true;
        }

        [HideFromIl2Cpp]
        private static string ComputeShortStringHashHex(string s)
        {
            uint h = 2166136261u;
            if (!string.IsNullOrEmpty(s))
            {
                for (int i = 0; i < s.Length; i++)
                {
                    h ^= s[i];
                    h *= 16777619u;
                }
            }
            return h.ToString("X8", CultureInfo.InvariantCulture);
        }

        [HideFromIl2Cpp]
        private bool IsRemoteClientHostMechProxyMode()
        {
            if (NetworkManager.instance == null || !NetworkManager.isOnline || !NetworkManager.isClient)
                return false;
            return GetBoundLinkMode() == 3 || !_hasBoundTerminal || _boundGameId == REMOTE_HOST_GAME_ID;
        }

        [HideFromIl2Cpp]
        private void RequestRemoteHostMechQuery(bool force)
        {
            if (NetworkManager.instance == null || !NetworkManager.isOnline || !NetworkManager.isClient) return;
            if (!string.IsNullOrEmpty(_pendingRemoteMechQryId)) return;
            float now = Time.unscaledTime;
            if (!force && _remoteHostMechCacheTime > 0f && (now - _remoteHostMechCacheTime) < 2.2f) return;

            _pendingRemoteMechQryId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
            _pendingRemoteMechQrySentAt = now;
            string meta = FormatAirdropTermAnchorMeta(_boundTerminalPos, _boundTerminalZ, _boundMapId);
            SendAirdropNetChunked("AD_MQRY", _pendingRemoteMechQryId, meta, "");
        }

        [HideFromIl2Cpp]
        private void ScanAuthoritativeTitanMechs(
            bool hasTerm,
            string boundGameId,
            string boundMapId,
            Vector2 boundTermPos,
            bool skipLiveVehicles,
            bool respectHostLocks,
            List<AirdropMechCandidate> outList,
            Dictionary<string, (string PrimaryPath, string MirrorPath)> outExtPaths)
        {
            outList.Clear();
            if (!IsTitanMechAvailable()) return;

            var seenLiveVdPtrs = new HashSet<IntPtr>();

            // 1) Scan live unoccupied Titan Mechs on current active map (Host / Singleplayer only)
            if (!skipLiveVehicles)
            {
                try
                {
                    var liveVehs = BasicVehicle.s_liveVehicles;
                    if (liveVehs != null)
                    {
                        for (int i = 0; i < liveVehs.Count; i++)
                        {
                            var v = liveVehs[i];
                            if (v == null || v.vehicleData == null || v.vehicleData.inventoryData == null) continue;
                            seenLiveVdPtrs.Add(v.vehicleData.Pointer);
                            if (v.driverCharacterController != null) continue;
                            string invId = v.vehicleData.inventoryData.inventoryId;
                            if (!BridgeIsMechInventoryId(invId) || !BridgeIsMechDriveReady(invId)) continue;

                            int netId = BridgeGetVehicleNetId(v);
                            string rKey = netId > 0
                                ? ("L_" + netId.ToString(CultureInfo.InvariantCulture))
                                : ("I_" + v.GetInstanceID().ToString(CultureInfo.InvariantCulture));
                            if (respectHostLocks && _hostLockedMechKeys.Contains(rKey)) continue;

                            string mTitle, mDetail;
                            BridgeDescribeMech(invId, v.vehicleBodyWorkHP, out mTitle, out mDetail);
                            bool nearBase = hasTerm && Vector2.Distance(v.transform.position, boundTermPos) <= 32f;
                            outList.Add(new AirdropMechCandidate
                            {
                                SourceKind = 0,
                                NetId = netId,
                                RemoteKey = rKey,
                                LiveInstanceId = v.GetInstanceID(),
                                VehiclePos = v.transform.position,
                                InvId = invId,
                                Hp = v.vehicleBodyWorkHP,
                                Fuel = v.fuelTankData != null ? v.fuelTankData.fuel : 100f,
                                Title = mTitle,
                                Detail = mDetail,
                                LocationTag = nearBase
                                    ? L("基地驻留机甲 (可立即调运)", "基地駐留機甲 (可立即調運)", "At Base (Ready)")
                                    : L("当前地图待命机甲 (跨区调遣)", "當前地圖待命機甲 (跨區調遣)", "Active Map Standby"),
                            });
                        }
                    }
                }
                catch { }
            }

            // 2) Scan Bound Base unloaded / cross-island chunks (3x3 around bound terminal)
            if (hasTerm)
            {
                try
                {
                    var mc = MapController.instance;
                    var cdm = ChunkDataManager.instance;
                    string curGameId, curMapId, curWorldLabel;
                    bool isRemoteClient;
                    GetCurrentWorldAndMapIdentity(out curGameId, out curMapId, out curWorldLabel, out isRemoteClient);

                    bool sameLiveMap = !isRemoteClient && !string.IsNullOrEmpty(curGameId) &&
                        (string.IsNullOrEmpty(boundGameId) || boundGameId == curGameId) &&
                        (string.IsNullOrEmpty(boundMapId) || string.IsNullOrEmpty(curMapId) || boundMapId == curMapId);

                    var minC = MapController.WorldToChunkCoordinate(boundTermPos + new Vector2(-24f, -24f));
                    var maxC = MapController.WorldToChunkCoordinate(boundTermPos + new Vector2(24f, 24f));
                    int cMinX = Mathf.Min(minC.x, maxC.x), cMaxX = Mathf.Max(minC.x, maxC.x);
                    int cMinY = Mathf.Min(minC.y, maxC.y), cMaxY = Mathf.Max(minC.y, maxC.y);

                    if (sameLiveMap && mc != null && cdm != null)
                    {
                        for (int cx = cMinX; cx <= cMaxX; cx++)
                        {
                            for (int cy = cMinY; cy <= cMaxY; cy++)
                            {
                                var cc = new Vector2Int(cx, cy);
                                if (mc.IsChunkCoordinateActive(cc)) continue;
                                bool exists = false;
                                try { exists = cdm.HasChunkDataOrRecoverable(cc); } catch { exists = false; }
                                if (!exists) continue;
                                ChunkData cd = null;
                                try { cd = cdm.LoadChunkDataFromCache(cc) ?? cdm.LoadChunkData(cc); } catch { cd = null; }
                                if (cd?.vehicleDataList == null) continue;

                                for (int k = 0; k < cd.vehicleDataList.Count; k++)
                                {
                                    var vd = cd.vehicleDataList[k];
                                    if (vd == null || seenLiveVdPtrs.Contains(vd.Pointer) || vd.inventoryData == null) continue;
                                    string invId = vd.inventoryData.inventoryId;
                                    if (!BridgeIsMechInventoryId(invId) || !BridgeIsMechDriveReady(invId)) continue;

                                    string invHash = ComputeShortStringHashHex(invId);
                                    string rKey = string.Format(CultureInfo.InvariantCulture, "U_{0}_{1}_{2}_{3}", cx, cy, k, invHash);
                                    if (respectHostLocks && _hostLockedMechKeys.Contains(rKey)) continue;

                                    Vector2 vp = new Vector2(vd.coordinateX, vd.coordinateY);
                                    float hp = vd.vehicleDurabilityTemp > 1f ? vd.vehicleDurabilityTemp : 25000f;
                                    string mTitle, mDetail;
                                    BridgeDescribeMech(invId, hp, out mTitle, out mDetail);
                                    outList.Add(new AirdropMechCandidate
                                    {
                                        SourceKind = 1,
                                        NetId = 0,
                                        RemoteKey = rKey,
                                        ChunkCoord = cc,
                                        VehiclePos = vp,
                                        InvId = invId,
                                        Hp = hp,
                                        Fuel = 100f,
                                        Title = mTitle,
                                        Detail = mDetail,
                                        LocationTag = L($"基地未加载区块 ({cx},{cy})", $"基地未加載區塊 ({cx},{cy})", $"Base Unloaded ({cx},{cy})"),
                                    });
                                }
                            }
                        }
                    }
                    else if (!sameLiveMap && !string.IsNullOrEmpty(boundGameId) && boundGameId != REMOTE_HOST_GAME_ID)
                    {
                        string primaryReadDir, mirrorWriteDir;
                        ResolveExternalDiskChunkDirs(boundGameId, boundMapId, curGameId, curMapId, isRemoteClient, out primaryReadDir, out mirrorWriteDir);
                        if (!string.IsNullOrEmpty(primaryReadDir) && Directory.Exists(primaryReadDir))
                        {
                            for (int cx = cMinX; cx <= cMaxX; cx++)
                            {
                                for (int cy = cMinY; cy <= cMaxY; cy++)
                                {
                                    string fn = string.Format(CultureInfo.InvariantCulture, "{0}_{1}.chunk", cx, cy);
                                    string fullPath = Path.Combine(primaryReadDir, fn);
                                    if (!File.Exists(fullPath) || ChunkDataManager.IsZeroFilledChunkFile(fullPath)) continue;
                                    try
                                    {
                                        byte[] raw = File.ReadAllBytes(fullPath);
                                        if (raw == null || raw.Length == 0) continue;
                                        var il2cppBuf = new Il2CppStructArray<byte>(raw);
                                        var stream = new Il2CppSystem.IO.MemoryStream(il2cppBuf);
                                        ChunkData cd = ZZProtoModel.Deserialize<ChunkData>(stream);
                                        if (cd?.vehicleDataList == null) continue;
                                        string mirrorPath = !string.IsNullOrEmpty(mirrorWriteDir) ? Path.Combine(mirrorWriteDir, fn) : null;
                                        for (int k = 0; k < cd.vehicleDataList.Count; k++)
                                        {
                                            var vd = cd.vehicleDataList[k];
                                            if (vd?.inventoryData == null) continue;
                                            string invId = vd.inventoryData.inventoryId;
                                            if (!BridgeIsMechInventoryId(invId) || !BridgeIsMechDriveReady(invId)) continue;

                                            string invHash = ComputeShortStringHashHex(invId);
                                            string pathHash = ComputeShortStringHashHex(fullPath);
                                            string rKey = string.Format(CultureInfo.InvariantCulture, "E_{0}_{1}_{2}_{3}_{4}", pathHash, cx, cy, k, invHash);
                                            if (respectHostLocks && _hostLockedMechKeys.Contains(rKey)) continue;
                                            if (outExtPaths != null) outExtPaths[rKey] = (fullPath, mirrorPath);

                                            float hp = vd.vehicleDurabilityTemp > 1f ? vd.vehicleDurabilityTemp : 25000f;
                                            string mTitle, mDetail;
                                            BridgeDescribeMech(invId, hp, out mTitle, out mDetail);
                                            outList.Add(new AirdropMechCandidate
                                            {
                                                SourceKind = 2,
                                                NetId = 0,
                                                RemoteKey = rKey,
                                                ChunkCoord = new Vector2(cx, cy),
                                                PrimaryChunkPath = fullPath,
                                                MirrorChunkPath = mirrorPath,
                                                VehiclePos = new Vector2(vd.coordinateX, vd.coordinateY),
                                                InvId = invId,
                                                Hp = hp,
                                                Fuel = 100f,
                                                Title = mTitle,
                                                Detail = mDetail,
                                                LocationTag = L("跨海域/跨档基地机库", "跨海域/跨檔基地機庫", "Cross-Island / Base Hangar"),
                                            });
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                    }
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private void ScanAvailableTitanMechsForAirlift(bool allowRemoteQuery = true, bool forceRemoteRefresh = false)
        {
            _mechCandidates.Clear();
            if (!IsTitanMechAvailable())
            {
                _selectedMechIdx = 0;
                return;
            }

            if (IsRemoteClientHostMechProxyMode())
            {
                for (int i = 0; i < _remoteHostMechCandidates.Count; i++)
                {
                    if (_remoteHostMechCandidates[i] != null)
                        _mechCandidates.Add(_remoteHostMechCandidates[i]);
                }
                if (allowRemoteQuery)
                    RequestRemoteHostMechQuery(forceRemoteRefresh);
            }
            else
            {
                bool isClientOwnSave = NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient;
                ScanAuthoritativeTitanMechs(
                    _hasBoundTerminal,
                    _boundGameId,
                    _boundMapId,
                    _boundTerminalPos,
                    skipLiveVehicles: isClientOwnSave,
                    respectHostLocks: false,
                    outList: _mechCandidates,
                    outExtPaths: null);
            }

            if (_mechCandidates.Count == 0) _selectedMechIdx = 0;
            else _selectedMechIdx = Mathf.Clamp(_selectedMechIdx, 0, _mechCandidates.Count - 1);
        }

        [HideFromIl2Cpp]
        private void RefreshAirdropTerminalSnapshot(bool allowRemoteQuery = true)
        {
            ScanAvailableTitanMechsForAirlift();
            _airdropTermItems.Clear();
            var targets = new List<AirdropRemoteContainerTarget>();
            CollectBoundTerminalTargets(targets, null, null);
            _airdropTermTargetCount = targets.Count;
            _lastRemoteSnapshotTime = Time.unscaledTime;

            var im = ItemManager.instance;
            if (im == null) return;

            int linkMode = GetBoundLinkMode();
            var byId = new Dictionary<int, AirdropTerminalItemGroup>();
            var bestFoodScoreById = new Dictionary<int, float>();
            var nonPerishableIds = new HashSet<int>();
            int liveBoxes = 0, unloadedBoxes = 0, diskBoxes = 0;

            if (targets.Count > 0)
            {
                _usingRemoteHostAirdropProxy = false;
                for (int t = 0; t < targets.Count; t++)
                {
                    var tgt = targets[t];
                    if (tgt.ExternalDiskHandle != null) diskBoxes++;
                    else if (tgt.UnloadedChunk != null) unloadedBoxes++;
                    else liveBoxes++;
                    var items = tgt.Inv?.itemList;
                    if (items == null) continue;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        if (it == null || it.itemId < 0 || it.itemNumberFloat <= 0.0001f) continue;

                        AirdropTerminalItemGroup grp;
                        if (!byId.TryGetValue(it.itemId, out grp))
                        {
                            var attr = im.GetItemAttrById(it.itemId);
                            // 跨存档调用安全过滤：跳过当前房间/环境不存在或缺失模组的物品
                            if (attr == null || attr.isMissingMod) continue;

                            string itemName = SafeGetItemName(it, attr);
                            bool isThrow = attr.itemType == ItemType.Throwable;
                            bool isTur = false;
                            int tCap = 0;
                            try
                            {
                                var pt = DeployableItem_Turret.GetPrefabTurret(it.itemId);
                                if (pt != null) { isTur = true; tCap = pt.ammoCapacity; }
                            }
                            catch { }
                            bool isBat = false;
                            try { isBat = DeployableItem_Turret.IsBatteryItem(attr); } catch { }

                            var sampleCopy = SafeCopyItemData(it);
                            ApplyOfflineFridgeColdCreditToCopy(sampleCopy, tgt);
                            bool isPerishFirst = false;
                            try { isPerishFirst = FoodRefrigeration.IsPerishableFood(it); } catch { isPerishFirst = false; }
                            if (isPerishFirst)
                                bestFoodScoreById[it.itemId] = GetEffectivePerishableFreshScore(it, tgt);
                            else
                                nonPerishableIds.Add(it.itemId);

                            grp = new AirdropTerminalItemGroup
                            {
                                ItemId = it.itemId,
                                Name = itemName,
                                Attr = attr,
                                SampleCopy = sampleCopy,
                                TotalCount = 0,
                                CategoryIdx = GetCategoryIndex(it.itemId, attr),
                                IsThrowable = isThrow,
                                IsTurret = isTur,
                                IsBattery = isBat,
                                IsCompatibleAmmo = false,
                                TurretAmmoCap = tCap
                            };
                            byId[it.itemId] = grp;
                            _airdropTermItems.Add(grp);
                        }
                        else
                        {
                            float prevScore;
                            bool hasPrev = bestFoodScoreById.TryGetValue(it.itemId, out prevScore);
                            if (hasPrev || (!nonPerishableIds.Contains(it.itemId) && TryIsPerishableFoodSafe(it)))
                            {
                                float basePrev = hasPrev ? prevScore : float.MinValue;
                                float curScore = GetEffectivePerishableFreshScore(it, tgt);
                                if (curScore > basePrev + 0.001f)
                                {
                                    var betterSample = SafeCopyItemData(it);
                                    ApplyOfflineFridgeColdCreditToCopy(betterSample, tgt);
                                    if (betterSample != null)
                                    {
                                        grp.SampleCopy = betterSample;
                                        bestFoodScoreById[it.itemId] = curScore;
                                    }
                                }
                            }
                        }
                        grp.TotalCount += Mathf.Max(1, Mathf.RoundToInt(it.itemId >= 0 ? it.itemNumberFloat : 0f));
                    }
                }
            }
            else if (linkMode == 3 && _hasBoundTerminal)
            {
                _usingRemoteHostAirdropProxy = true;
                if (Vector2.SqrMagnitude(_remoteHostCachePos - _boundTerminalPos) > 1.5f
                    || _remoteHostCacheZ != _boundTerminalZ
                    || !string.Equals(_remoteHostCacheMapId ?? "", _boundMapId ?? "", StringComparison.Ordinal))
                {
                    _remoteHostCacheCounts.Clear();
                    _remoteHostCacheReceivedTime = -100f;
                    _remoteHostAirdropBoxCount = 0;
                    _pendingRemoteQryId = "";
                }

                if (_remoteHostCacheReceivedTime > 0f && _remoteHostCacheCounts.Count > 0)
                {
                    foreach (var kv in _remoteHostCacheCounts)
                    {
                        if (kv.Key < 0 || kv.Value <= 0) continue;
                        var attr = im.GetItemAttrById(kv.Key);
                        if (attr == null || attr.isMissingMod) continue;

                        var sample = CreateCleanAirdropProxySampleItem(im, attr);
                        string itemName = SafeGetItemName(sample, attr);
                        bool isThrow = attr.itemType == ItemType.Throwable;
                        bool isTur = false;
                        int tCap = 0;
                        try
                        {
                            var pt = DeployableItem_Turret.GetPrefabTurret(kv.Key);
                            if (pt != null) { isTur = true; tCap = pt.ammoCapacity; }
                        }
                        catch { }
                        bool isBat = false;
                        try { isBat = DeployableItem_Turret.IsBatteryItem(attr); } catch { }

                        var grp = new AirdropTerminalItemGroup
                        {
                            ItemId = kv.Key,
                            Name = itemName,
                            Attr = attr,
                            SampleCopy = sample,
                            TotalCount = kv.Value,
                            CategoryIdx = GetCategoryIndex(kv.Key, attr),
                            IsThrowable = isThrow,
                            IsTurret = isTur,
                            IsBattery = isBat,
                            IsCompatibleAmmo = false,
                            TurretAmmoCap = tCap
                        };
                        _airdropTermItems.Add(grp);
                    }
                    _airdropTermTargetCount = _remoteHostAirdropBoxCount;
                }

                if (allowRemoteQuery && NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                {
                    if (string.IsNullOrEmpty(_pendingRemoteQryId) &&
                        (_remoteHostCacheReceivedTime < 0f || (Time.unscaledTime - _remoteHostCacheReceivedTime) > 1.2f))
                    {
                        _remoteHostCachePos = _boundTerminalPos;
                        _remoteHostCacheZ = _boundTerminalZ;
                        _remoteHostCacheMapId = _boundMapId ?? "";
                        _pendingRemoteQryId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
                        _pendingRemoteQrySentAt = Time.unscaledTime;
                        string meta = FormatAirdropTermAnchorMeta(_boundTerminalPos, _boundTerminalZ, _boundMapId);
                        SendAirdropNetChunked("AD_QRY", _pendingRemoteQryId, meta, "");
                    }
                }
            }
            else
            {
                _usingRemoteHostAirdropProxy = false;
            }

            UpdateCompatibleAmmoFlagsOnTermItems();
            SortAndFilterAirdropTermItems();

            string wTag = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("基地", "基地", "Base");
            if (targets.Count == 0)
            {
                if (linkMode == 3)
                {
                    if (_remoteHostCacheReceivedTime > 0f && _remoteHostAirdropBoxCount > 0)
                    {
                        _airdropTermSourceLabel = L(
                            $"◆ 联机跨图直连 [房主基地]：{_remoteHostAirdropBoxCount} 容器 / {_airdropTermItems.Count} 种物资",
                            $"◆ 聯機跨圖直連 [房主基地]：{_remoteHostAirdropBoxCount} 容器 / {_airdropTermItems.Count} 種物資",
                            $"◆ Remote Host Link [Host Base]: {_remoteHostAirdropBoxCount} box(es) / {_airdropTermItems.Count} types"
                        );
                    }
                    else if (_remoteHostCacheReceivedTime > 0f)
                    {
                        _airdropTermSourceLabel = L(
                            "房主基地未检测到已连线箱子（点左上【切基地】可连你本地存档老家）",
                            "房主基地未檢測到已連線箱子（點左上【切基地】可連你本地存檔老家）",
                            "No linked chests at Host Base (click [Base] above for your own save!)"
                        );
                    }
                    else if (!string.IsNullOrEmpty(_pendingRemoteQryId))
                    {
                        _airdropTermSourceLabel = L(
                            "⏳ 正在向房主基地远程读取仓库清单（跨距离直连中）...",
                            "⏳ 正在向房主基地遠程讀取倉庫清單（跨距離直連中）...",
                            "⏳ Fetching Host Base Terminal inventory over network..."
                        );
                    }
                    else
                    {
                        _airdropTermSourceLabel = L(
                            "等待房主基地响应（请确认房主已更新 v2.0.8，或点左上【切基地】连本地存档）",
                            "等待房主基地響應（請確認房主已更新 v2.0.8，或點左上【切基地】連本地存檔）",
                            "Waiting for Host Base (ensure Host runs v2.0.8 or click [Base] for local save!)"
                        );
                    }
                }
                else
                {
                    _airdropTermSourceLabel = L("未检测到已连线箱子（请确认目标存档已保存过且坐标旁有箱子）", "未檢測到已連線箱子（請確認目標存檔已保存過）", "No linked containers found");
                }
            }
            else if (diskBoxes > 0 && linkMode == 2)
            {
                _airdropTermSourceLabel = L(
                    $"◆ 跨存档次元直连 [{wTag}]：{targets.Count} 容器 / {_airdropTermItems.Count} 种物资",
                    $"◆ 跨存檔次元直連 [{wTag}]：{targets.Count} 容器 / {_airdropTermItems.Count} 種物資",
                    $"◆ Cross-Save Link [{wTag}]: {targets.Count} box(es) / {_airdropTermItems.Count} types"
                );
            }
            else if (diskBoxes > 0 && linkMode == 1)
            {
                _airdropTermSourceLabel = L(
                    $"◆ 跨海岛直连老家 [{wTag}]：{targets.Count} 容器 / {_airdropTermItems.Count} 种物资",
                    $"◆ 跨海島直連老家 [{wTag}]：{targets.Count} 容器 / {_airdropTermItems.Count} 種物資",
                    $"◆ Cross-Island Link [{wTag}]: {targets.Count} box(es) / {_airdropTermItems.Count} types"
                );
            }
            else if (unloadedBoxes > 0 && liveBoxes == 0)
            {
                int curZ = 0;
                try { curZ = MapController.instance != null ? (int)MapController.instance.currentZLevel : 0; } catch { curZ = 0; }
                if (curZ != _boundTerminalZ)
                {
                    _airdropTermSourceLabel = L(
                        $"◆ 跨楼层直连 [{wTag} · Z={_boundTerminalZ}]：{unloadedBoxes} 个容器 / {_airdropTermItems.Count} 种物资",
                        $"◆ 跨樓層直連 [{wTag} · Z={_boundTerminalZ}]：{unloadedBoxes} 個容器 / {_airdropTermItems.Count} 種物資",
                        $"◆ Cross-Floor Link [{wTag} · Z={_boundTerminalZ}]: {unloadedBoxes} box(es) / {_airdropTermItems.Count} types"
                    );
                }
                else
                {
                    _airdropTermSourceLabel = L(
                        $"◆ 卫星远程直连 [{wTag}]：{unloadedBoxes} 个离岸容器 / {_airdropTermItems.Count} 种物资",
                        $"◆ 衛星遠程直連 [{wTag}]：{unloadedBoxes} 個離岸容器 / {_airdropTermItems.Count} 種物資",
                        $"◆ Remote Satellite Link [{wTag}]: {unloadedBoxes} box(es) / {_airdropTermItems.Count} types"
                    );
                }
            }
            else
            {
                _airdropTermSourceLabel = L(
                    $"基地终端已连接 [{wTag}]：{targets.Count} 个容器 / {_airdropTermItems.Count} 种物资",
                    $"基地終端已連接 [{wTag}]：{targets.Count} 個容器 / {_airdropTermItems.Count} 種物資",
                    $"Terminal Linked [{wTag}]: {targets.Count} container(s) / {_airdropTermItems.Count} types"
                );
            }
        }

        private readonly Dictionary<int, int> _airdropTacticalScoreById = new Dictionary<int, int>();

        [HideFromIl2Cpp]
        private static bool IsTurretAmmoCompatibleSafe(DeployableItem_Turret prefabTurret, ItemAttr candidateAttr, out int mgCaliberIdx)
        {
            mgCaliberIdx = -1;
            if (prefabTurret == null || candidateAttr == null || candidateAttr.isMissingMod) return false;
            if (prefabTurret.ammoKind != DeployableItem_Turret.AmmoKind.Item) return false;

            try
            {
                var mg = prefabTurret.TryCast<DeployableItem_Turret_MachineGun>();
                if (mg != null)
                {
                    var cals = DeployableItem_Turret_MachineGun.calibers;
                    if (cals != null && cals.Length > 0)
                    {
                        for (int k = 0; k < cals.Length; k++)
                        {
                            var cal = cals[k];
                            if (cal != null && cal.ammoId == candidateAttr.itemId)
                            {
                                mgCaliberIdx = k;
                                return true;
                            }
                        }
                        return false;
                    }
                    if (candidateAttr.itemId == 102)
                    {
                        mgCaliberIdx = 0;
                        return true;
                    }
                    return false;
                }

                var cb = prefabTurret.TryCast<DeployableItem_Turret_Crossbow>();
                if (cb != null)
                {
                    return candidateAttr.TryCast<ItemAttr_Arrow>() != null;
                }

                return prefabTurret.IsAmmoItem(candidateAttr);
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static void SyncMachineGunTurretCaliberForAmmo(ItemData turItemData, int ammoItemId)
        {
            if (turItemData == null || ammoItemId < 0) return;
            try
            {
                var pt = DeployableItem_Turret.GetPrefabTurret(turItemData.itemId);
                if (pt == null || pt.TryCast<DeployableItem_Turret_MachineGun>() == null) return;
                var cals = DeployableItem_Turret_MachineGun.calibers;
                if (cals == null || cals.Length == 0) return;
                int matchedAmmoId = -1;
                for (int k = 0; k < cals.Length; k++)
                {
                    var cal = cals[k];
                    if (cal != null && cal.ammoId == ammoItemId)
                    {
                        matchedAmmoId = cal.ammoId;
                        break;
                    }
                }
                if (matchedAmmoId >= 0)
                {
                    string propKey = DeployableItem_Turret_MachineGun.PROP_CALIBER;
                    if (string.IsNullOrEmpty(propKey)) propKey = "caliber";
                    // 原版 DeployableItem_Turret_MachineGun.get_currentCaliberIndex 用 PROP_CALIBER 解析出的整数匹配 cal.ammoId！
                    turItemData.SetProperty(propKey, matchedAmmoId.ToString(CultureInfo.InvariantCulture));
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void UpdateCompatibleAmmoFlagsOnTermItems()
        {
            DeployableItem_Turret prefabTurret = null;
            if (_tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
            {
                try { prefabTurret = DeployableItem_Turret.GetPrefabTurret(_tacticalTurretSlot.ItemId); } catch { }
            }
            int activeCap = (prefabTurret != null && prefabTurret.ammoKind == DeployableItem_Turret.AmmoKind.Item)
                ? Mathf.Max(1, prefabTurret.ammoCapacity)
                : 0;
            _airdropTacticalScoreById.Clear();
            for (int i = 0; i < _airdropTermItems.Count; i++)
            {
                var grp = _airdropTermItems[i];
                if (grp == null) continue;
                int dummyCal;
                bool compat = IsTurretAmmoCompatibleSafe(prefabTurret, grp.Attr, out dummyCal);
                grp.IsCompatibleAmmo = compat;
                if (!grp.IsTurret) grp.TurretAmmoCap = compat ? activeCap : 0;
                int score = grp.IsTurret ? 3 : (grp.IsThrowable ? 2 : ((grp.IsCompatibleAmmo || grp.IsBattery) ? 1 : 0));
                if (score > 0) _airdropTacticalScoreById[grp.ItemId] = score;
            }
        }

        [HideFromIl2Cpp]
        private void SortAndFilterAirdropTermItems()
        {
            _airdropFilteredItems.Clear();
            string normQ = NormalizeSearchQueryPure(_airdropSearchQuery);
            for (int i = 0; i < _airdropTermItems.Count; i++)
            {
                var g = _airdropTermItems[i];
                if (g == null || g.TotalCount <= 0) continue;

                // 右侧可用数量需要减去当前暂存空投槽里已预约的数量
                int avail = g.TotalCount - CountStagedItemQuantity(g.ItemId);
                if (avail <= 0) continue;

                if (_airdropCatTab == 1)
                {
                    if (g.CategoryIdx != 1 && !g.IsCompatibleAmmo && !g.IsBattery) continue;
                }
                else if (_airdropCatTab == 2)
                {
                    if (!g.IsThrowable && !g.IsTurret && !g.IsBattery && !g.IsCompatibleAmmo) continue;
                }
                else if (_airdropCatTab == 3)
                {
                    if (g.CategoryIdx != 2 && g.CategoryIdx != 3) continue;
                }
                else if (_airdropCatTab == 4)
                {
                    if (g.CategoryIdx != 4 && g.CategoryIdx != 5 && g.CategoryIdx != 0) continue;
                }

                if (!string.IsNullOrEmpty(normQ))
                {
                    if (!MatchesSearchKeywordOnly(g.ItemId, g.Name, g.Attr, _airdropSearchQuery, normQ)) continue;
                }
                _airdropFilteredItems.Add(g);
            }

            if (_airdropSortComparison == null) _airdropSortComparison = CompareAirdropFilteredItems;
            _airdropFilteredItems.Sort(_airdropSortComparison);
        }

        private Comparison<AirdropTerminalItemGroup> _airdropSortComparison;

        [HideFromIl2Cpp]
        private int CompareAirdropFilteredItems(AirdropTerminalItemGroup a, AirdropTerminalItemGroup b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            if (_airdropMode == AirdropMode.Tactical)
            {
                int sa = (a.IsTurret ? 4 : 0) + (a.IsCompatibleAmmo ? 3 : 0) + (a.IsBattery ? 2 : 0) + (a.IsThrowable ? 1 : 0);
                int sb = (b.IsTurret ? 4 : 0) + (b.IsCompatibleAmmo ? 3 : 0) + (b.IsBattery ? 2 : 0) + (b.IsThrowable ? 1 : 0);
                if (sa != sb) return sb.CompareTo(sa);
            }
            if (a.CategoryIdx != b.CategoryIdx) return a.CategoryIdx.CompareTo(b.CategoryIdx);
            return string.Compare(a.Name, b.Name, StringComparison.Ordinal);
        }

        [HideFromIl2Cpp]
        private int CountStagedItemQuantity(int itemId)
        {
            int total = 0;
            if (_airdropMode == AirdropMode.Supply)
            {
                int activeSlots = GetActiveSupplySlotCount();
                for (int i = 0; i < activeSlots; i++)
                {
                    if (_supplySlots[i] != null && _supplySlots[i].ItemId == itemId)
                        total += _supplySlots[i].Count;
                }
            }
            else
            {
                for (int i = 0; i < TACTICAL_CORNER_COUNT; i++)
                {
                    if (_tacticalCornerSlots[i] != null && _tacticalCornerSlots[i].ItemId == itemId)
                        total += _tacticalCornerSlots[i].Count;
                }
                if (_tacticalTurretSlot != null && _tacticalTurretSlot.ItemId == itemId) total += _tacticalTurretSlot.Count;
                if (_tacticalBatterySlot != null && _tacticalBatterySlot.ItemId == itemId) total += _tacticalBatterySlot.Count;
                if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.ItemId == itemId) total += _tacticalAmmoSlot.Count;
            }
            return total;
        }

        [HideFromIl2Cpp]
        private static bool TryIsPerishableFoodSafe(ItemData it)
        {
            if (it == null) return false;
            try { return FoodRefrigeration.IsPerishableFood(it); }
            catch { return false; }
        }

        [HideFromIl2Cpp]
        private int WithdrawFromSingleStack(
            AirdropRemoteContainerTarget tgt,
            ItemData it,
            int itemId,
            int remaining,
            HashSet<ChunkData> touchedUnloaded,
            HashSet<ExternalDiskChunkHandle> dirtyExternalChunks,
            List<ItemData> taken)
        {
            var inv = tgt?.Inv;
            if (inv == null || it == null || remaining <= 0) return 0;

            int avail = Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
            int deltaTaken;
            var copy = SafeCopyItemData(it);
            if (copy == null) return 0;

            if (avail <= remaining)
            {
                deltaTaken = avail;
                copy.itemNumberFloat = avail;
                ApplyOfflineFridgeColdCreditToCopy(copy, tgt);
                inv.RemoveItem(it, true);
                MarkTargetInventoryDirty(tgt, null);
            }
            else
            {
                deltaTaken = remaining;
                copy.itemNumberFloat = remaining;
                ApplyOfflineFridgeColdCreditToCopy(copy, tgt);
                it.itemNumberFloat = avail - remaining;
                MarkTargetInventoryDirty(tgt, it);
            }

            if (tgt.UnloadedChunk != null && touchedUnloaded != null) touchedUnloaded.Add(tgt.UnloadedChunk);
            if (tgt.ExternalDiskHandle != null && dirtyExternalChunks != null) dirtyExternalChunks.Add(tgt.ExternalDiskHandle);
            taken.Add(copy);

            if (tgt.ExternalDiskHandle == null && (tgt.LiveTerrainObj != null || tgt.LiveVehicle != null))
                NotifyContainerOrVehicleModified(tgt.LiveTerrainObj, tgt.LiveVehicle, itemId, -deltaTaken, null);

            return deltaTaken;
        }

        [HideFromIl2Cpp]
        private List<ItemData> WithdrawItemsFromBoundTerminal(
            int itemId,
            int wantedQty,
            List<AirdropRemoteContainerTarget> targets,
            HashSet<ChunkData> touchedUnloaded,
            HashSet<ExternalDiskChunkHandle> dirtyExternalChunks)
        {
            var taken = new List<ItemData>();
            if (itemId < 0 || wantedQty <= 0 || targets == null || targets.Count == 0) return taken;

            bool isPerishableItem = false;
            bool checkedFirstMatch = false;
            for (int t = 0; t < targets.Count && !checkedFirstMatch; t++)
            {
                var list = targets[t]?.Inv?.itemList;
                if (list == null) continue;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var it = list[i];
                    if (it == null || it.itemId != itemId || it.itemNumberFloat <= 0.0001f) continue;
                    checkedFirstMatch = true;
                    isPerishableItem = TryIsPerishableFoodSafe(it);
                    break;
                }
            }

            int remaining = wantedQty;
            BeginHostBatchSync();
            try
            {
                if (isPerishableItem)
                {
                    var candidates = new List<PerishableWithdrawCandidate>();
                    int order = 0;
                    for (int t = 0; t < targets.Count; t++)
                    {
                        var tgt = targets[t];
                        var list = tgt?.Inv?.itemList;
                        if (list == null) continue;
                        for (int i = list.Count - 1; i >= 0; i--)
                        {
                            var it = list[i];
                            if (it == null || it.itemId != itemId || it.itemNumberFloat <= 0.0001f) continue;
                            candidates.Add(new PerishableWithdrawCandidate
                            {
                                Tgt = tgt,
                                Item = it,
                                EffScore = GetEffectivePerishableFreshScore(it, tgt),
                                Order = order++
                            });
                        }
                    }

                    candidates.Sort((a, b) =>
                    {
                        int cmp = b.EffScore.CompareTo(a.EffScore);
                        if (cmp != 0) return cmp;
                        cmp = b.Tgt.IsPoweredFridge.CompareTo(a.Tgt.IsPoweredFridge);
                        if (cmp != 0) return cmp;
                        return a.Order.CompareTo(b.Order);
                    });

                    for (int c = 0; c < candidates.Count && remaining > 0; c++)
                    {
                        var cand = candidates[c];
                        int took = WithdrawFromSingleStack(cand.Tgt, cand.Item, itemId, remaining, touchedUnloaded, dirtyExternalChunks, taken);
                        remaining -= took;
                    }
                }
                else
                {
                    for (int t = 0; t < targets.Count && remaining > 0; t++)
                    {
                        var tgt = targets[t];
                        var list = tgt?.Inv?.itemList;
                        if (list == null) continue;

                        for (int i = list.Count - 1; i >= 0 && remaining > 0; i--)
                        {
                            var it = list[i];
                            if (it == null || it.itemId != itemId || it.itemNumberFloat <= 0.0001f) continue;
                            int took = WithdrawFromSingleStack(tgt, it, itemId, remaining, touchedUnloaded, dirtyExternalChunks, taken);
                            remaining -= took;
                        }
                    }
                }
            }
            finally
            {
                EndHostBatchSync();
            }
            return taken;
        }

        [HideFromIl2Cpp]
        private int DepositItemListToBoundTerminal(List<ItemData> items, List<ItemData> overflowOut)
        {
            return DepositItemListToSpecificBase(
                _hasBoundTerminal,
                _boundGameId,
                _boundMapId,
                _boundTerminalPos,
                _boundTerminalZ,
                items,
                overflowOut);
        }

        [HideFromIl2Cpp]
        private int DepositItemListToSpecificBase(
            bool hasBase,
            string targetGameId,
            string targetMapId,
            Vector2 termPos,
            int termZ,
            List<ItemData> items,
            List<ItemData> overflowOut)
        {
            int depositedUnits = 0;
            if (!hasBase || items == null || items.Count == 0) return 0;

            var targets = new List<AirdropRemoteContainerTarget>();
            var touchedUnloaded = new HashSet<ChunkData>();
            var dirtyUnloaded = new HashSet<ChunkData>();
            var allExternalHandles = new HashSet<ExternalDiskChunkHandle>();
            var dirtyExternalHandles = new HashSet<ExternalDiskChunkHandle>();
            CollectBoundTerminalTargetsForBase(hasBase, targetGameId, targetMapId, termPos, termZ, targets, touchedUnloaded, allExternalHandles);

            var im = ItemManager.instance;
            BeginHostBatchSync();
            try
            {
                for (int idx = 0; idx < items.Count; idx++)
                {
                    var item = items[idx];
                    if (item == null || item.itemId < 0 || item.itemNumberFloat <= 0.0001f) continue;

                    int origUnits = Mathf.Max(1, Mathf.RoundToInt(item.itemNumberFloat));
                    ItemData work = SafeCopyItemData(item);
                    work.itemNumberFloat = origUnits;

                    ItemAttr attr = im != null ? im.GetItemAttrById(work.itemId) : null;
                    string fg = GetFineGroupKey(work.itemId, attr);
                    string fs = GetFineSubGroupKey(work.itemId, attr);
                    bool isPerishableFood = (fg == "FOOD" && (fs == "FOOD_RAW" || fs == "FOOD_COOKED"));
                    bool needsColdCheck = isPerishableFood || TryIsPerishableFoodSafe(work) || HasNestedItems(work);

                    for (int pass = 0; pass < 4 && work.itemNumberFloat > 0.0001f; pass++)
                    {
                        for (int t = 0; t < targets.Count && work.itemNumberFloat > 0.0001f; t++)
                        {
                            var tgt = targets[t];
                            if (tgt.Inv == null || tgt.Inv.isLocked) continue;
                            if (tgt.IsVehicle && pass < 3) continue;
                            if (!tgt.IsVehicle && pass == 3) continue;

                            if (pass == 0)
                            {
                                var rule = GetEffectiveContainerFilter(tgt.Key, tgt.IsFridge);
                                if (rule == null || !rule.Enabled) continue;
                                if (!AllowsItemByRule(rule, work.itemId, fg, fs)) continue;
                            }
                            else if (pass == 1)
                            {
                                if (!isPerishableFood || !tgt.IsFridge) continue;
                                var rule = GetEffectiveContainerFilter(tgt.Key, tgt.IsFridge);
                                if (rule != null && rule.Enabled && !AllowsItemByRule(rule, work.itemId, fg, fs)) continue;
                            }
                            else if (pass == 2)
                            {
                                var rule = GetEffectiveContainerFilter(tgt.Key, tgt.IsFridge);
                                if (rule != null && rule.Enabled && !AllowsItemByRule(rule, work.itemId, fg, fs)) continue;
                            }

                            try
                            {
                                if (attr != null)
                                {
                                    if (attr.itemType == ItemType.Liqiud && !tgt.Inv.canHoldLiqiud) continue;
                                    if (!tgt.Inv.PassesFeatureLimit(attr)) continue;
                                }
                            }
                            catch { }

                            if (needsColdCheck && tgt.LiveTerrainObj == null && tgt.PendingColdCredit > 0f && !tgt.ColdCreditSettledInPlace)
                            {
                                if (SettleOfflineFridgeInPlaceBeforeDeposit(tgt))
                                {
                                    MarkTargetInventoryDirty(tgt, null);
                                    if (tgt.UnloadedChunk != null) dirtyUnloaded.Add(tgt.UnloadedChunk);
                                    if (tgt.ExternalDiskHandle != null) dirtyExternalHandles.Add(tgt.ExternalDiskHandle);
                                }
                            }

                            float before = work.itemNumberFloat;
                            if (tgt.ExternalDiskHandle == null)
                            {
                                TopUpExistingStacks(tgt.Inv, work, tgt.LiveTerrainObj, tgt.LiveVehicle);
                            }
                            else
                            {
                                TopUpExistingStacks(tgt.Inv, work, null, null);
                            }

                            if (work.itemNumberFloat > 0.0001f)
                            {
                                int maxStack = GetItemMaxStackSafe(work, attr);
                                if (maxStack <= 1 || HasNestedItems(work))
                                {
                                    var soloCopy = SafeCopyItemData(work);
                                    if (TryPlaceNoStack(tgt.Inv, soloCopy))
                                    {
                                        if (tgt.ExternalDiskHandle == null && (tgt.LiveTerrainObj != null || tgt.LiveVehicle != null))
                                            NotifyContainerOrVehicleModified(tgt.LiveTerrainObj, tgt.LiveVehicle, work.itemId, soloCopy.itemNumberFloat, soloCopy);
                                        work.itemNumberFloat = 0f;
                                    }
                                }
                                else
                                {
                                    int rem = Mathf.RoundToInt(work.itemNumberFloat);
                                    while (rem > 0)
                                    {
                                        int chunkAmt = Mathf.Min(rem, maxStack);
                                        var slotCopy = SafeCopyItemData(work);
                                        slotCopy.itemNumberFloat = chunkAmt;
                                        if (TryPlaceNoStack(tgt.Inv, slotCopy))
                                        {
                                            if (tgt.ExternalDiskHandle == null && (tgt.LiveTerrainObj != null || tgt.LiveVehicle != null))
                                                NotifyContainerOrVehicleModified(tgt.LiveTerrainObj, tgt.LiveVehicle, work.itemId, chunkAmt, slotCopy);
                                            rem -= chunkAmt;
                                            work.itemNumberFloat = rem;
                                        }
                                        else
                                        {
                                            break;
                                        }
                                    }
                                }
                            }

                            if (work.itemNumberFloat < before - 0.0001f)
                            {
                                MarkTargetInventoryDirty(tgt, null);
                                if (tgt.UnloadedChunk != null) dirtyUnloaded.Add(tgt.UnloadedChunk);
                                if (tgt.ExternalDiskHandle != null) dirtyExternalHandles.Add(tgt.ExternalDiskHandle);
                            }
                        }
                    }

                    int leftoverUnits = work.itemNumberFloat > 0.0001f ? Mathf.Max(1, Mathf.RoundToInt(work.itemNumberFloat)) : 0;
                    depositedUnits += Mathf.Max(0, origUnits - leftoverUnits);
                    if (leftoverUnits > 0 && overflowOut != null)
                    {
                        work.itemNumberFloat = leftoverUnits;
                        overflowOut.Add(work);
                    }
                }
            }
            finally
            {
                EndHostBatchSync();
            }

            FlushTouchedUnloadedChunks(dirtyUnloaded);
            FlushModifiedExternalDiskChunks(dirtyExternalHandles);
            InvalidateItemCountSnapshot();
            RefreshAllData();
            return depositedUnits;
        }

        // ==========================================
        // 5. 空投配装分屏界面 (Split-Screen Loadout UI) & 图标裁剪缓存
        // ==========================================
        [HideFromIl2Cpp]
        private void OpenAirdropLoadoutWindow()
        {
            EnsureAirdropContentInjectedImmediate();
            EnsureStagedSlotObjects();
            if (!_oneShotTurretSeedDone) TryProcessOneShotTurretSeedFlag();
            if (!_oneShotMechSeedDone) TryProcessOneShotMechSeedFlag();
            if (!IsTitanMechAvailable())
            {
                if (_airdropMode == AirdropMode.MechLift) _airdropMode = AirdropMode.Supply;
            }
            else if (_airdropMode == AirdropMode.MechLift)
            {
                ScanAvailableTitanMechsForAirlift();
            }
            RefreshAirdropTerminalSnapshot();

            try
            {
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject.activeInHierarchy) pp.ClosePanel();
            }
            catch { }

            if (_isWiringMode) { _isWiringMode = false; _wiringTerminal = null; }
            if (_windowOpen) CloseWindowInternal(true);
            else RescueOrphanWindowItems();

            _isAirdropTerminalSession = true;
            _airdropWindowOpen = true;
            _pendingExternalWindowReopen = false;
            StopPlayerMovementLikeTab();
            ClearNumberOverrides();

            float curUiScale = GetEffectiveUiScale();
            int curCellSize = GetCurrentVanillaCellSize();
            _lastObservedWindowCellSize = curCellSize;
            bool haveFit = _airdropFittedCols > 0 && _airdropFittedRows > 0
                && _airdropFittedScreenW == Screen.width && _airdropFittedScreenH == Screen.height
                && Mathf.Abs(_airdropFittedUiScale - curUiScale) < 0.02f
                && _airdropFittedCellSize > 0 && _airdropFittedCellSize == curCellSize;
            _viewCols = haveFit ? _airdropFittedCols : Math.Min(WINDOW_BASE_COLS, _cfgMaxCols);
            _viewRows = haveFit ? _airdropFittedRows : Math.Min(WINDOW_BASE_ROWS, _cfgMaxRows);
            _fitStage = haveFit ? 0 : 1;
            _fitWaitFrames = 0;
            _fitPasses = 0;
            _fitReopenTried = false;
            _fitResized = false;
            _fitNeedReopen = false;
            _fitLastRect = new Rect(0, 0, 0, 0);

            EnsureWindowInv();
            _windowStart = 0;
            _resetScrollViewTopPending = true;
            _windowPrevStarts.Clear();
            _pendingScroll = 0;
            _pendingScrollTop = false;
            _pendingActions.Clear();
            _searchBoxFocused = false;
            RebuildWindow();

            var lp = LootInventoryPanel.instance;
            if (lp == null)
            {
                _isAirdropTerminalSession = false;
                _airdropWindowOpen = false;
                SetStatus(L("没找到原版箱子窗口，空投调度面板打开失败。", "沒找到原版箱子視窗，空投調度面板打開失敗。", "Container panel not found; failed to open Airdrop Terminal."));
                return;
            }

            _openingTerminalInternal = true;
            try
            {
                _windowOpen = true;
                _windowRootShowing = true;
                _windowOpenFrame = Time.frameCount;
                ResetLootPanelHorizontalOffset();
                lp.OpenPanel(_windowInv, BuildWindowTitle(), null);
                SyncLootTitleVisibility(lp);
                PerformSynchronousWindowFitOnOpen(lp);
            }
            catch (Exception ex)
            {
                _windowOpen = false;
                _isAirdropTerminalSession = false;
                _airdropWindowOpen = false;
                LogThrottled("OpenAirdropLoadoutWindow", ex);
                return;
            }
            finally
            {
                _openingTerminalInternal = false;
            }

            TrimStagingSlotsToUnlockedTier();
            UpdateLootRect();
            AlignAirdropLootPanelPosition();
            ApplyNumberOverrides();
            SyncAirdropUguiPanel();
            SetStatus(L(
                "已连接基地终端仓库：左键可选数量，右键或 Shift+左键快速装入左侧空投舱。",
                "已連接基地終端倉庫：左鍵可選數量，右鍵或 Shift+左鍵快速裝入左側空投艙。",
                "Connected to Base Terminal: LMB picks qty, RMB or Shift+Click stages directly into Pod."));
            _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
            PlayUiSfx(AudioController.instance?.PDAOpenAndCloseClip);
        }

        [HideFromIl2Cpp]
        public void OpenAirdropCooldownSettingsPopup(Vector2 anchorGuiPos)
        {
            if (_qtyPopupOpen) CloseQuantityPopup();
            if (_filterWindowOpen) CloseContainerFilterWindow();
            _autoPickupPopupOpen = false;
            _rangePopupOpen = false;
            _droneAudioPopupOpen = false;
            _droneVolDraggingIdx = -1;

            float s = GetEffectiveUiScale();
            float topSafe = Mathf.Max(8f, Mathf.Round(36f * GetVanillaHudScale()));
            float pw = Mathf.Min(Mathf.Round(356f * s), Screen.width - 16f);
            float baseH = IsTitanMechAvailable() ? 248f : 186f;
            float ph = Mathf.Min(Mathf.Round(baseH * s), Screen.height - 16f);
            float px;
            if (anchorGuiPos.x >= Screen.width * 0.58f)
                px = Mathf.Clamp(anchorGuiPos.x - pw - Mathf.Round(8f * s), 8f, Mathf.Max(8f, Screen.width - pw - 8f));
            else
                px = Mathf.Clamp(anchorGuiPos.x, 8f, Mathf.Max(8f, Screen.width - pw - 8f));
            float py = Mathf.Max(topSafe, anchorGuiPos.y);
            if (py + ph > Screen.height - 8f)
                py = Mathf.Max(topSafe, Screen.height - ph - 8f);
            _airdropCooldownPopupRect = new Rect(Mathf.Round(px), Mathf.Round(py), pw, ph);
            _airdropCooldownPopupOpenedFrame = Time.frameCount;
            _airdropCooldownPopupOpen = true;
            _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
        }

        [HideFromIl2Cpp]
        public void CloseAirdropCooldownSettingsPopup()
        {
            _airdropCooldownPopupOpen = false;
            _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
        }

        [HideFromIl2Cpp]
        public void ClampAirdropCooldownPopupRect(float s, float topSafe)
        {
            if (!_airdropCooldownPopupOpen) return;
            float pw = Mathf.Min(Mathf.Round(356f * s), Screen.width - 16f);
            float baseH = IsTitanMechAvailable() ? 248f : 186f;
            float ph = Mathf.Min(Mathf.Round(baseH * s), Screen.height - 16f);
            float px = Mathf.Clamp(_airdropCooldownPopupRect.x, 8f, Mathf.Max(8f, Screen.width - pw - 8f));
            float py = Mathf.Clamp(_airdropCooldownPopupRect.y, topSafe, Mathf.Max(topSafe, Screen.height - ph - 8f));
            _airdropCooldownPopupRect = new Rect(Mathf.Round(px), Mathf.Round(py), pw, ph);
        }

        [HideFromIl2Cpp]
        private void CloseAirdropLoadoutWindow()
        {
            if (!_airdropWindowOpen && !(_windowOpen && _isAirdropTerminalSession)) return;
            _airdropWindowOpen = false;
            _isAirdropTerminalSession = false;
            _airdropCooldownPopupOpen = false;
            _droneAudioPopupOpen = false;
            _droneVolDraggingIdx = -1;
            _toolbarAirdropCdBtnRect = new Rect(0, 0, 0, 0);
            _uguiCdPopupBtnGuiRect = new Rect(0, 0, 0, 0);
            SetAirdropUguiVisible(false);
            _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
            if (_windowOpen)
            {
                CloseWindowInternal(true);
            }
            try { GUIUtility.keyboardControl = 0; } catch { }
            PlayUiSfx(AudioController.instance?.PDAOpenAndCloseClip);
        }

        [HideFromIl2Cpp]
        private GUIStyle GetAirdropIconStyle(int itemId, out Vector2 naturalAspect)
        {
            naturalAspect = new Vector2(1f, 1f);
            GUIStyle cached;
            if (_airdropIconStyleCache.TryGetValue(itemId, out cached) && cached != null)
            {
                if (_airdropIconAspectCache.TryGetValue(itemId, out naturalAspect))
                    return cached;
                return cached;
            }

            Texture2D iconTex = null;
            try
            {
                Sprite sp = null;
                if (itemId == AirdropCallerItemId && _airdropCallerSprite != null) sp = _airdropCallerSprite;
                else if (ItemManager.instance != null) sp = ItemManager.instance.GetItemSprite(itemId);

                if (sp != null && sp.texture != null)
                {
                    Rect tr = sp.textureRect;
                    if (tr.width > 1f && tr.height > 1f)
                    {
                        int tw = Mathf.Clamp(Mathf.RoundToInt(tr.width), 8, 64);
                        int th = Mathf.Clamp(Mathf.RoundToInt(tr.height), 8, 64);
                        naturalAspect = new Vector2(tr.width, tr.height);
                        Texture2D srcTex = sp.texture;
                        float sw = srcTex.width;
                        float sh = srcTex.height;
                        if (sw > 1f && sh > 1f)
                        {
                            RenderTexture prev = RenderTexture.active;
                            RenderTexture rt = RenderTexture.GetTemporary(tw, th, 0, RenderTextureFormat.ARGB32);
                            try
                            {
                                Vector2 scale = new Vector2(tr.width / sw, tr.height / sh);
                                Vector2 offset = new Vector2(tr.x / sw, tr.y / sh);
                                Graphics.Blit(srcTex, rt, scale, offset);
                                RenderTexture.active = rt;
                                iconTex = new Texture2D(tw, th, TextureFormat.RGBA32, false);
                                iconTex.hideFlags = HideFlags.HideAndDontSave;
                                iconTex.filterMode = FilterMode.Point;
                                iconTex.ReadPixels(new Rect(0, 0, tw, th), 0, 0);
                                iconTex.Apply();
                            }
                            finally
                            {
                                RenderTexture.active = prev;
                                RenderTexture.ReleaseTemporary(rt);
                            }
                        }
                    }
                }
            }
            catch { iconTex = null; }

            if (iconTex == null)
            {
                iconTex = MakeBorderTex(new Color(0.24f, 0.20f, 0.16f, 0.9f), new Color(0.85f, 0.50f, 0.16f, 0.9f), 2, new Color(0.95f, 0.65f, 0.25f, 1f));
                naturalAspect = new Vector2(1f, 1f);
            }

            if (_airdropIconTexCache.Count > 512)
            {
                foreach (var kv in _airdropIconTexCache)
                {
                    if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
                }
                _airdropIconTexCache.Clear();
                _airdropIconStyleCache.Clear();
                _airdropIconAspectCache.Clear();
            }

            var st = new GUIStyle(_labelStyle != null ? _labelStyle : GUI.skin.label);
            st.normal.background = iconTex;

            _airdropIconTexCache[itemId] = iconTex;
            _airdropIconStyleCache[itemId] = st;
            _airdropIconAspectCache[itemId] = naturalAspect;
            return st;
        }

        [HideFromIl2Cpp]
        private void EnsureAirdropImStyles(float s)
        {
            if (_texSlotBg == null)
            {
                _texSlotBg = MakeBorderTex(new Color(0.08f, 0.085f, 0.095f, 0.98f), new Color(0.32f, 0.30f, 0.28f, 1f), 0, Color.clear);
                _texSlotEmpty = MakeBorderTex(new Color(0.055f, 0.058f, 0.064f, 0.92f), new Color(0.20f, 0.20f, 0.22f, 1f), 0, Color.clear);
                _texSlotSelected = MakeBorderTex(new Color(0.16f, 0.11f, 0.06f, 0.98f), new Color(0.95f, 0.58f, 0.18f, 1f), 2, new Color(1f, 0.72f, 0.26f, 1f));
                _texBadgeRed = MakeBorderTex(new Color(0.26f, 0.07f, 0.06f, 0.94f), new Color(0.95f, 0.32f, 0.22f, 1f), 3, new Color(1f, 0.42f, 0.25f, 1f));
                _texBadgeGreen = MakeBorderTex(new Color(0.06f, 0.18f, 0.11f, 0.94f), new Color(0.25f, 0.85f, 0.50f, 1f), 3, new Color(0.35f, 0.95f, 0.58f, 1f));
            }
            if (_slotBgStyle == null)
            {
                _slotBgStyle = new GUIStyle(GUI.skin.button);
                _slotBgStyle.normal.background = _texSlotBg;
                _slotBgStyle.hover.background = _texSlotSelected;
                _slotBgStyle.active.background = _texSlotSelected;
                _slotBgStyle.font = _uiFont;

                _slotEmptyStyle = new GUIStyle(_slotBgStyle);
                _slotEmptyStyle.normal.background = _texSlotEmpty;

                _slotSelStyle = new GUIStyle(_slotBgStyle);
                _slotSelStyle.normal.background = _texSlotSelected;

                _hudBadgeStyle = new GUIStyle(GUI.skin.box);
                _hudBadgeStyle.normal.background = _texBadgeRed;
                _hudBadgeStyle.normal.textColor = new Color(0.94f, 0.92f, 0.88f, 1f);
                _hudBadgeStyle.font = _uiFont;
                _hudBadgeStyle.alignment = TextAnchor.MiddleCenter;
                _hudBadgeStyle.wordWrap = false;
                _hudBadgeStyle.clipping = TextClipping.Clip;
                _hudBadgeStyle.richText = true;

                _tinyRightStyle = new GUIStyle(GUI.skin.label);
                _tinyRightStyle.font = _uiFont;
                _tinyRightStyle.alignment = TextAnchor.LowerRight;
                _tinyRightStyle.richText = true;
                _tinyRightStyle.normal.textColor = new Color(1f, 0.92f, 0.65f, 1f);
            }
            if (_tinyRightStyle != null) _tinyRightStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * s));
            if (_hudBadgeStyle != null) _hudBadgeStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s));
        }

        [HideFromIl2Cpp]
        private void DrawSlotIconCentered(Rect containerRect, int itemId)
        {
            if (itemId < 0) return;
            Vector2 nat;
            var iconStyle = GetAirdropIconStyle(itemId, out nat);
            if (iconStyle == null || iconStyle.normal.background == null) return;

            float maxW = Mathf.Max(8f, containerRect.width - 8f);
            float maxH = Mathf.Max(8f, containerRect.height - 8f);
            float aspect = (nat.y > 0.01f) ? (nat.x / nat.y) : 1f;
            float w = maxW;
            float h = w / Mathf.Max(0.25f, aspect);
            if (h > maxH)
            {
                h = maxH;
                w = h * aspect;
            }
            Rect drawRect = new Rect(
                containerRect.x + (containerRect.width - w) * 0.5f,
                containerRect.y + (containerRect.height - h) * 0.5f,
                w, h);
            GUI.Box(drawRect, GUIContent.none, iconStyle);
        }

        [HideFromIl2Cpp]
        private bool ShouldDrawAirdropOnGUI()
        {
            if (_airdropCooldownPopupOpen) return true;
            if (_airdropWindowOpen) return true;
            if (_airdropStage != AirdropStage.Idle) return true;
            return false;
        }

        [HideFromIl2Cpp]
        private bool HandleAirdropGuiEvents(Event e)
        {
            if (e == null) return false;
            if (_airdropCooldownPopupOpen)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    CloseAirdropCooldownSettingsPopup();
                    e.Use();
                    return true;
                }
                if (e.type == EventType.MouseDown)
                {
                    if (_airdropCooldownPopupRect.Contains(e.mousePosition))
                    {
                        _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                    }
                    else if ((_toolbarAirdropCdBtnRect.width > 1f && _toolbarAirdropCdBtnRect.Contains(e.mousePosition))
                          || (_uguiCdPopupBtnGuiRect.width > 1f && _uguiCdPopupBtnGuiRect.Contains(e.mousePosition)))
                    {
                        _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                    }
                    else if (Time.frameCount > _airdropCooldownPopupOpenedFrame)
                    {
                        CloseAirdropCooldownSettingsPopup();
                    }
                }
            }
            if (_airdropWindowOpen)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && !_qtyPopupOpen && !_searchBoxFocused && !_droneAudioPopupOpen)
                {
                    CloseAirdropLoadoutWindow();
                    e.Use();
                    return true;
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void DrawAirdropCooldownSettingsPopup()
        {
            if (!_airdropCooldownPopupOpen) return;
            if (!_airdropWindowOpen || !_windowOpen || !_windowRootShowing)
            {
                _airdropCooldownPopupOpen = false;
                return;
            }

            Rect r = _airdropCooldownPopupRect;
            float hs = r.width / 356f;
            float vs = r.height / 186f;
            GUI.Box(r, "", _boxStyle);
            float hdrH = Mathf.Round(28f * vs);
            if (_headerBoxStyle != null)
            {
                GUI.Box(new Rect(r.x, r.y, r.width, hdrH), "", _headerBoxStyle);
            }

            float padX = Mathf.Round(10f * hs);
            float closeW = Mathf.Round(24f * hs);
            float hBtnH = Mathf.Round(22f * vs);
            float hBtnY = r.y + Mathf.Round((hdrH - hBtnH) * 0.5f);
            float closeX = r.xMax - closeW - Mathf.Round(5f * hs);
            GUI.Label(
                new Rect(r.x + padX, r.y + Mathf.Round(3f * vs), Mathf.Max(40f, closeX - (r.x + padX) - Mathf.Round(4f * hs)), Mathf.Round(22f * vs)),
                L("空投冷却档位设置", "空投冷卻檔位設定", "Airdrop Cooldown Settings"),
                _headerStyle);
            if (GUI.Button(new Rect(closeX, hBtnY, closeW, hBtnH), "X", _btnSmallStyle))
            {
                CloseAirdropCooldownSettingsPopup();
                return;
            }

            float cx = r.x + padX;
            float cw = r.width - padX * 2f;
            float cy = r.y + hdrH + Mathf.Round(4f * vs);
            float lblH = Mathf.Round(22f * vs);
            float btnH = Mathf.Round(25f * vs);
            float gapX = Mathf.Round(5f * hs);
            float btnW = Mathf.Floor((cw - gapX * 3f) / 4f);

            // 1. 模式一：物资补给舱 (6 / 7 / 8 / 10 分钟)
            string supStateTag;
            if (_airdropSupplyCooldownRemaining > 0.05f)
            {
                int s1 = Mathf.CeilToInt(_airdropSupplyCooldownRemaining);
                supStateTag = L($"<color=#FF8A80>冷却剩 {s1 / 60}:{s1 % 60:D2}</color>", $"<color=#FF8A80>冷卻剩 {s1 / 60}:{s1 % 60:D2}</color>", $"<color=#FF8A80>CD {s1 / 60}:{s1 % 60:D2}</color>");
            }
            else if (HasUnexpiredSupplyPodOnGround())
            {
                supStateTag = L("<color=#FFD54F>地面待返</color>", "<color=#FFD54F>地面待返</color>", "<color=#FFD54F>Pod Out</color>");
            }
            else
            {
                supStateTag = L("<color=#80FFAA>就绪</color>", "<color=#80FFAA>就緒</color>", "<color=#80FFAA>Ready</color>");
            }
            GUI.Label(new Rect(cx, cy, cw, lblH),
                L($"<color=#EAE6DF>模式一 · 物资补给舱</color>  <color=#6B7280>|</color>  {supStateTag}  <color=#9CA3AF>(默认 6分)</color>",
                  $"<color=#EAE6DF>模式一 · 物資補給艙</color>  <color=#6B7280>|</color>  {supStateTag}  <color=#9CA3AF>(預設 6分)</color>",
                  $"<color=#EAE6DF>Mode 1 · Supply Pod</color>  <color=#6B7280>|</color>  {supStateTag}  <color=#9CA3AF>(Def. 6m)</color>"),
                _clipLabelStyle ?? _labelStyle);
            cy += lblH + Mathf.Round(2f * vs);

            for (int i = 0; i < SUPPLY_COOLDOWN_CHOICES.Length; i++)
            {
                int mins = SUPPLY_COOLDOWN_CHOICES[i];
                bool sel = (_airdropSupplyCooldownMinutes == mins);
                string txt = (sel ? "<color=#E58A2E><b>●</b></color> " : "") + (IsEnStatic() ? $"{mins}m" : $"{mins}分");
                if (GUI.Button(new Rect(cx + i * (btnW + gapX), cy, btnW, btnH), txt, sel ? _btnSmallActiveStyle : _btnSmallStyle))
                {
                    _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                    _airdropSupplyCooldownMinutes = mins;
                    SaveNetworkConfig();
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }
            cy += btnH + Mathf.Round(6f * vs);

            // 2. 模式二：5槽战术火力支援 (2 / 3 / 4 / 5 分钟)
            string tactStateTag;
            if (_airdropTacticalCooldownRemaining > 0.05f)
            {
                int s2 = Mathf.CeilToInt(_airdropTacticalCooldownRemaining);
                tactStateTag = L($"<color=#FF8A80>冷却剩 {s2 / 60}:{s2 % 60:D2}</color>", $"<color=#FF8A80>冷卻剩 {s2 / 60}:{s2 % 60:D2}</color>", $"<color=#FF8A80>CD {s2 / 60}:{s2 % 60:D2}</color>");
            }
            else
            {
                tactStateTag = L("<color=#80FFAA>就绪</color>", "<color=#80FFAA>就緒</color>", "<color=#80FFAA>Ready</color>");
            }
            GUI.Label(new Rect(cx, cy, cw, lblH),
                L($"<color=#EAE6DF>模式二 · 5槽火力支援</color>  <color=#6B7280>|</color>  {tactStateTag}  <color=#9CA3AF>(默认 3分)</color>",
                  $"<color=#EAE6DF>模式二 · 5槽火力支援</color>  <color=#6B7280>|</color>  {tactStateTag}  <color=#9CA3AF>(預設 3分)</color>",
                  $"<color=#EAE6DF>Mode 2 · Tactical Strike</color>  <color=#6B7280>|</color>  {tactStateTag}  <color=#9CA3AF>(Def. 3m)</color>"),
                _clipLabelStyle ?? _labelStyle);
            cy += lblH + Mathf.Round(2f * vs);

            for (int i = 0; i < TACTICAL_COOLDOWN_CHOICES.Length; i++)
            {
                int mins = TACTICAL_COOLDOWN_CHOICES[i];
                bool sel = (_airdropTacticalCooldownMinutes == mins);
                string txt = (sel ? "<color=#E58A2E><b>●</b></color> " : "") + (IsEnStatic() ? $"{mins}m" : $"{mins}分");
                if (GUI.Button(new Rect(cx + i * (btnW + gapX), cy, btnW, btnH), txt, sel ? _btnSmallActiveStyle : _btnSmallStyle))
                {
                    _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                    _airdropTacticalCooldownMinutes = mins;
                    SaveNetworkConfig();
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }
            cy += btnH + Mathf.Round(4f * vs);

            if (IsTitanMechAvailable())
            {
                string mechStateTag;
                if (_airdropMechCooldownRemaining > 0.05f)
                {
                    int s3 = Mathf.CeilToInt(_airdropMechCooldownRemaining);
                    mechStateTag = L($"<color=#FF8A80>冷却剩 {s3 / 60}:{s3 % 60:D2}</color>", $"<color=#FF8A80>冷卻剩 {s3 / 60}:{s3 % 60:D2}</color>", $"<color=#FF8A80>CD {s3 / 60}:{s3 % 60:D2}</color>");
                }
                else
                {
                    mechStateTag = L("<color=#80FFAA>就绪</color>", "<color=#80FFAA>就緒</color>", "<color=#80FFAA>Ready</color>");
                }
                GUI.Label(new Rect(cx, cy, cw, lblH),
                    L($"<color=#EAE6DF>模式三 · 双机吊运泰坦机甲</color>  <color=#6B7280>|</color>  {mechStateTag}  <color=#9CA3AF>(默认 4分)</color>",
                      $"<color=#EAE6DF>模式三 · 雙機吊運泰坦機甲</color>  <color=#6B7280>|</color>  {mechStateTag}  <color=#9CA3AF>(預設 4分)</color>",
                      $"<color=#EAE6DF>Mode 3 · Titan Mech Airlift</color>  <color=#6B7280>|</color>  {mechStateTag}  <color=#9CA3AF>(Def. 4m)</color>"),
                    _clipLabelStyle ?? _labelStyle);
                cy += lblH + Mathf.Round(2f * vs);

                for (int i = 0; i < MECH_COOLDOWN_CHOICES.Length; i++)
                {
                    int mins = MECH_COOLDOWN_CHOICES[i];
                    bool sel = (_airdropMechCooldownMinutes == mins);
                    string txt = (sel ? "<color=#E58A2E><b>●</b></color> " : "") + (IsEnStatic() ? $"{mins}m" : $"{mins}分");
                    if (GUI.Button(new Rect(cx + i * (btnW + gapX), cy, btnW, btnH), txt, sel ? _btnSmallActiveStyle : _btnSmallStyle))
                    {
                        _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                        _airdropMechCooldownMinutes = mins;
                        SaveNetworkConfig();
                        PlayUiSfx(AudioController.instance?.switchClickClip);
                        SyncAirdropUguiPanel();
                    }
                }
                cy += btnH + Mathf.Round(4f * vs);
            }

            GUI.Label(new Rect(cx, cy, cw, Mathf.Round(22f * vs)),
                L("<color=#9CA3AF>各模式独立计时、各存档互不干扰（点外部或 ESC 关闭）</color>",
                  "<color=#9CA3AF>各模式獨立計時、各存檔互不干擾（點外部或 ESC 關閉）</color>",
                  "<color=#9CA3AF>Independent timers per mode & save (click outside / ESC)</color>"),
                _clipLabelStyle ?? _labelStyle);
        }

        [HideFromIl2Cpp]
        private void DrawAirdropWorldAndHudGUI()
        {
            if (!_cachedPlayerAlive) return;
            float s = GetEffectiveUiScale();
            EnsureAirdropImStyles(s);

            if (_airdropStage == AirdropStage.Armed)
            {
                float bw = Mathf.Min(Mathf.Round(820f * s), Screen.width - 24f);
                float bh = Mathf.Round(38f * s);
                Rect bar = new Rect(Mathf.Round((Screen.width - bw) * 0.5f), Mathf.Round(48f * s), bw, bh);
                _hudBadgeStyle.normal.background = _texBadgeRed;
                string modeTag = _activeMissionMode == AirdropMode.Supply
                    ? L("模式一：物资补给空投", "模式一：物資補給空投", "Mode 1: Supply Pod")
                    : (_activeMissionMode == AirdropMode.MechLift
                        ? L("模式三：重装泰坦双机吊运", "模式三：重裝泰坦雙機吊運", "Mode 3: Titan Mech Airlift")
                        : L("模式二：战术火力+炮塔空投", "模式二：戰術火力+砲塔空投", "Mode 2: Ordnance + Turret"));
                GUI.Box(bar, L(
                    $"<b><color=#FF9E44>● 空投战术信标已握在手中</color></b>  |  {modeTag}  |  <color=#FFE082>左键：投掷至露天地面</color>  |  <color=#90CAF9>右键 / ESC：取消（全额退还）</color>",
                    $"<b><color=#FF9E44>● 空投戰術信標已握在手中</color></b>  |  {modeTag}  |  <color=#FFE082>左鍵：投擲至露天地面</color>  |  <color=#90CAF9>右鍵 / ESC：取消（全額退還）</color>",
                    $"<b><color=#FF9E44>● Beacon Armed</color></b> | {modeTag} | <color=#FFE082>LMB: Throw Outdoors</color> | <color=#90CAF9>RMB/ESC: Cancel (0 Loss)</color>"
                ), _hudBadgeStyle);
            }
            else if (_airdropStage == AirdropStage.BeaconThrowing ||
                     _airdropStage == AirdropStage.BeaconWaiting ||
                     _airdropStage == AirdropStage.DroneApproaching ||
                     _airdropStage == AirdropStage.Mode3WinchLowering ||
                     _airdropStage == AirdropStage.Mode2Warning ||
                     _airdropStage == AirdropStage.Mode2PostThrowWait)
            {
                float rem = Mathf.Max(0f, _stageDuration - _stageElapsed);
                if (_airdropStage == AirdropStage.BeaconThrowing) rem = _stageDuration + 5f;
                float dist = Vector2.Distance(_beaconLandPos, _boundTerminalPos);
                float bw = Mathf.Min(Mathf.Round(640f * s), Screen.width - 24f);
                float bh = Mathf.Round(34f * s);
                Rect bar = new Rect(Mathf.Round((Screen.width - bw) * 0.5f), Mathf.Round(48f * s), bw, bh);
                _hudBadgeStyle.normal.background = _texBadgeRed;
                string txt;
                if (_airdropStage == AirdropStage.Mode3WinchLowering)
                    txt = L("<b><color=#4CE08A>▲ 双天钩无人机已高空脱钩！重装泰坦正自由落体直坠砸地 — 请撤离着陆点！</color></b>", "<b><color=#4CE08A>▲ 雙天鉤無人機已高空脫鉤！重裝泰坦正自由落體直墜砸地 — 請撤離著陸點！</color></b>", "<b><color=#4CE08A>▲ Skycranes released Titan! High-altitude Titanfall impact imminent — CLEAR DROP ZONE!</color></b>");
                else if (_airdropStage == AirdropStage.Mode2Warning)
                    txt = L("<b><color=#FF5252>[!] 火力投掷物清场覆盖即将触爆！请注意避让！</color></b>", "<b><color=#FF5252>[!] 火力投擲物清場覆蓋即將觸爆！請注意避讓！</color></b>", "<b><color=#FF5252>[!] ORDNANCE IMPACT IMMINENT — CLEAR THE ZONE!</color></b>");
                else if (_airdropStage == AirdropStage.Mode2PostThrowWait)
                    txt = L($"<b><color=#FFCA28>[*] 爆炸清场中，约 {rem:F1} 秒后放下中央自动炮塔！</color></b>", $"<b><color=#FFCA28>[*] 爆炸清場中，約 {rem:F1} 秒後放下中央自動砲塔！</color></b>", $"<b><color=#FFCA28>[*] Clearing perimeter — Turret deploying in {rem:F1}s</color></b>");
                else if (_airdropStage == AirdropStage.DroneApproaching)
                    txt = _activeMissionMode == AirdropMode.MechLift
                        ? L("<b><color=#4CE08A>▲ 双联重型天钩高空编队已携带泰坦抵近空域，准备高空投落！</color></b>", "<b><color=#4CE08A>▲ 雙聯重型天鉤高空編隊已攜帶泰坦抵近空域，準備高空投落！</color></b>", "<b><color=#4CE08A>▲ High-altitude Twin Skycranes inbound — preparing Titanfall drop!</color></b>")
                        : L("<b><color=#4CE08A>▲ 重型空投运输无人机已抵达空域，正在投放！</color></b>", "<b><color=#4CE08A>▲ 重型空投運輸無人機已抵達空域，正在投放！</color></b>", "<b><color=#4CE08A>▲ Heavy Cargo Drone on final approach!</color></b>");
                else
                {
                    int lk = GetBoundLinkMode();
                    string distText = lk == 2
                        ? L("跨存档次元支援", "跨存檔次元支援", "Cross-Save Link")
                        : (lk == 1 ? L("跨海域远洋支援", "跨海域遠洋支援", "Cross-Island Link") : L($"距基地 {dist:F0}m", $"距基地 {dist:F0}m", $"{dist:F0}m from Base"));
                    txt = L($"<b><color=#FFB74D>● 卫星信标引导中 · 重型无人机预计 {rem:F1} 秒后抵达（{distText}）</color></b>",
                            $"<b><color=#FFB74D>● 衛星信標引導中 · 重型無人機預計 {rem:F1} 秒後抵達（{distText}）</color></b>",
                            $"<b><color=#FFB74D>● Heavy Drone Inbound — ETA {rem:F1}s ({distText})</color></b>");
                }
                GUI.Box(bar, txt, _hudBadgeStyle);
            }
            else if (_airdropStage == AirdropStage.Mode1Returning)
            {
                float bw = Mathf.Min(Mathf.Round(580f * s), Screen.width - 24f);
                float bh = Mathf.Round(34f * s);
                Rect bar = new Rect(Mathf.Round((Screen.width - bw) * 0.5f), Mathf.Round(48f * s), bw, bh);
                _hudBadgeStyle.normal.background = _texBadgeGreen;
                GUI.Box(bar, L(
                    "<b><color=#80FFAA>▲ 重型运输无人机正在吊运空投舱返回基地终端...</color></b>",
                    "<b><color=#80FFAA>▲ 重型運輸無人機正在吊運空投艙返回基地終端...</color></b>",
                    "<b><color=#80FFAA>▲ Heavy Cargo Drone hauling Supply Pod back to Base Terminal...</color></b>"
                ), _hudBadgeStyle);
            }
        }

        [HideFromIl2Cpp]
        private void PruneDestroyedSupplyPods()
        {
            for (int i = _landedSupplyPods.Count - 1; i >= 0; i--)
            {
                var pod = _landedSupplyPods[i];
                if (pod == null || pod.RootGo == null)
                {
                    if (pod == _returningPod) _returningPod = null;
                    _landedSupplyPods.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        private LandedSupplyPodInstance FindSupplyPodByGameObject(GameObject go)
        {
            if (go == null) return null;
            IntPtr ptr = go.Pointer;
            for (int i = 0; i < _landedSupplyPods.Count; i++)
            {
                var pod = _landedSupplyPods[i];
                if (pod != null && pod.RootGo != null && pod.RootGo.Pointer == ptr)
                    return pod;
            }
            return null;
        }

        [HideFromIl2Cpp]
        private LandedSupplyPodInstance FindSupplyPodByInventory(InventoryData inv)
        {
            if (inv == null) return null;
            IntPtr ptr = inv.Pointer;
            for (int i = 0; i < _landedSupplyPods.Count; i++)
            {
                var pod = _landedSupplyPods[i];
                if (pod != null && pod.RootGo != null && pod.Inventory != null && pod.Inventory.Pointer == ptr)
                    return pod;
            }
            return null;
        }

        [HideFromIl2Cpp]
        private LandedSupplyPodInstance GetActiveReturnableSupplyPod()
        {
            PruneDestroyedSupplyPods();
            for (int i = _landedSupplyPods.Count - 1; i >= 0; i--)
            {
                var pod = _landedSupplyPods[i];
                if (pod != null && pod.RootGo != null && !pod.ReturnExpired && pod != _returningPod)
                    return pod;
            }
            return null;
        }

        [HideFromIl2Cpp]
        private bool HasUnexpiredSupplyPodOnGround()
        {
            return GetActiveReturnableSupplyPod() != null;
        }

        [HideFromIl2Cpp]
        private bool IsActiveAirdropPodInventory(InventoryData inv)
        {
            return FindSupplyPodByInventory(inv) != null;
        }

        [HideFromIl2Cpp]
        private bool IsExpiredAirdropPodInventory(InventoryData inv)
        {
            var pod = FindSupplyPodByInventory(inv);
            return pod != null && pod.ReturnExpired;
        }

        [HideFromIl2Cpp]
        private void ExpireAllReturnableSupplyPods(bool showToastNotice)
        {
            PruneDestroyedSupplyPods();
            int expiredNow = 0;
            for (int i = 0; i < _landedSupplyPods.Count; i++)
            {
                var pod = _landedSupplyPods[i];
                if (pod == null || pod.RootGo == null || pod.ReturnExpired || pod == _returningPod)
                    continue;

                pod.ReturnExpired = true;
                expiredNow++;

                if (pod.Inventory != null)
                {
                    pod.Inventory.inventoryTitleName = L(
                        "重型空投物资舱（红灯已过期 · 仅限取回）",
                        "重型空投物資艙（紅燈已過期 · 僅限取回）",
                        "Supply Pod (Red Lamp · Expired / Loot Only)");
                }
                if (pod.Rig3D != null)
                    pod.Rig3D.SetStatusLampExpired(true, true);
                if (pod.TopLampGlowSr != null)
                    pod.TopLampGlowSr.color = new Color(1.0f, 0.18f, 0.16f, 0.65f);

                try
                {
                    if (pod.InteractObjData != null && pod.InteractObjData.interactDataList != null && pod.ReturnInteractData != null)
                        pod.InteractObjData.interactDataList.Remove(pod.ReturnInteractData);
                }
                catch { }
            }

            if (expiredNow > 0 && showToastNotice)
            {
                ShowToast(L(
                    "物资空投冷却已完成：地面未返航补给舱已亮红灯锁定返航（舱内物资仍可安全取出）。",
                    "物資空投冷卻已完成：地面未返航補給艙已亮紅燈鎖定返航（艙內物資仍可安全取出）。",
                    "Supply Pod cooldown ready: unreturned pod lamp turned RED (return locked; items stay safe to loot)."
                ), 3.8f);
            }
        }

        [HideFromIl2Cpp]
        private void DrawSupplyPodLootHeaderButton(LootInventoryPanel lp, float s)
        {
            if (lp == null) return;
            var openInv = LootInventoryPanel.CurrentOpenInventoryData ?? lp.inventoryData;
            var pod = FindSupplyPodByInventory(openInv);
            if (pod == null || pod.Inventory == null) return;
            EnsureAirdropImStyles(s);
            try
            {
                Rect anchor = new Rect(0, 0, 0, 0);
                float dummy;
                if (lp.rectTransform != null && TryGetScreenGuiRect(lp.rectTransform, out anchor, out dummy))
                {
                    float topEdge = anchor.yMin;
                    Rect titleGui;
                    float d2;
                    if (lp.titleRect != null && TryGetScreenGuiRect(lp.titleRect, out titleGui, out d2) && titleGui.height > 4f)
                        topEdge = Mathf.Min(topEdge, titleGui.yMin);

                    float bw = Mathf.Round((IsEnStatic() ? 276f : 254f) * s);
                    float bh = Mathf.Round(30f * s);
                    float bx, by;
                    if (topEdge >= bh + 10f)
                    {
                        bx = Mathf.Clamp(anchor.xMin + (anchor.width - bw) * 0.5f, 8f, Screen.width - bw - 8f);
                        by = topEdge - bh - Mathf.Round(6f * s);
                    }
                    else
                    {
                        bx = anchor.xMax + Mathf.Round(8f * s);
                        if (bx + bw > Screen.width - 8f)
                            bx = Mathf.Max(8f, anchor.xMin - bw - Mathf.Round(8f * s));
                        by = Mathf.Clamp(anchor.yMin, 8f, Mathf.Max(8f, Screen.height - bh - 8f));
                    }
                    Rect btnRect = new Rect(bx, by, bw, bh);
                    _podReturnHeaderBtnRect = btnRect;
                    _podReturnHeaderBtnFrame = Time.frameCount;

                    int itemCnt = 0;
                    if (pod.Inventory.itemList != null)
                    {
                        for (int i = 0; i < pod.Inventory.itemList.Count; i++)
                        {
                            var it = pod.Inventory.itemList[i];
                            if (it != null && it.itemNumberFloat > 0.0001f) itemCnt++;
                        }
                    }

                    if (!pod.ReturnExpired)
                    {
                        string label = L(
                            $"● 绿灯可返航 · ▲ 装仓返航 ({itemCnt}格)",
                            $"● 綠燈可返航 · ▲ 裝倉返航 ({itemCnt}格)",
                            $"● Green: ▲ Return Pod to Base ({itemCnt})"
                        );
                        if (GUI.Button(btnRect, label, _btnActionStyle ?? _btnStyle))
                        {
                            _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
                            TriggerSupplyPodReturnFlight(pod);
                        }
                    }
                    else
                    {
                        string expiredLabel = L(
                            $"<color=#FF8A80>● 返航已过期（红灯）· 仅限取出物资 ({itemCnt}格)</color>",
                            $"<color=#FF8A80>● 返航已過期（紅燈）· 僅限取出物資 ({itemCnt}格)</color>",
                            $"<color=#FF8A80>● Red Lamp (Expired) · Loot Only ({itemCnt})</color>"
                        );
                        GUI.Box(btnRect, "", _btnStyle ?? GUI.skin.box);
                        GUI.Label(btnRect, expiredLabel, _hudBadgeStyle ?? _labelStyle);
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void SetAirdropUguiVisible(bool visible)
        {
            try
            {
                if (_airdropUguiRoot != null && _airdropUguiRoot.activeSelf != visible)
                    _airdropUguiRoot.SetActive(visible);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private Sprite GetOrCreateNineSliceSprite(Texture2D tex, float leftBorder = 4f, float otherBorder = 2f)
        {
            if (tex == null) return null;
            Sprite sp;
            if (_airdropNineSliceSprites.TryGetValue(tex, out sp) && sp != null) return sp;
            sp = Sprite.Create(
                tex,
                new Rect(0, 0, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                new Vector4(leftBorder, otherBorder, otherBorder, otherBorder));
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinnedAirdropAssets.Add(sp);
            _airdropNineSliceSprites[tex] = sp;
            return sp;
        }

        [HideFromIl2Cpp]
        private Sprite GetAirdropUguiItemSprite(int itemId)
        {
            if (itemId < 0) return null;
            if (itemId == AirdropCallerItemId && _airdropCallerSprite != null) return _airdropCallerSprite;
            try
            {
                if (ItemManager.instance != null)
                {
                    var sp = ItemManager.instance.GetItemSprite(itemId);
                    if (sp != null) return sp;
                }
            }
            catch { }
            return GetOrCreateNineSliceSprite(_texSlotSelected, 2f, 2f);
        }

        [HideFromIl2Cpp]
        private static void SetRtTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(Mathf.Max(0f, w), Mathf.Max(0f, h));
        }

        [HideFromIl2Cpp]
        private static void SetRtStretch(RectTransform rt, float padL = 0f, float padB = 0f, float padR = 0f, float padT = 0f)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(padL, padB);
            rt.offsetMax = new Vector2(-padR, -padT);
        }

        [HideFromIl2Cpp]
        private UnityEngine.UI.Image CreateUguiImage(Transform parent, string name, Sprite sprite, Color color, bool raycastTarget)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<UnityEngine.UI.Image>();
            img.sprite = sprite;
            img.type = UnityEngine.UI.Image.Type.Sliced;
            img.fillCenter = true;
            img.color = color;
            img.raycastTarget = raycastTarget;
            return img;
        }

        [HideFromIl2Cpp]
        private static void ApplyUguiTextSize(UnityEngine.UI.Text txt, int px)
        {
            if (txt == null) return;
            int clamped = Mathf.Max(6, px);
            txt.fontSize = clamped;
            if (txt.resizeTextForBestFit)
            {
                txt.resizeTextMaxSize = clamped;
                txt.resizeTextMinSize = Mathf.Max(8, clamped - 2);
            }
        }

        [HideFromIl2Cpp]
        private static void ApplyUguiSingleLineFit(UnityEngine.UI.Text txt, int targetFontSize, float maxLocalWidth)
        {
            if (txt == null) return;
            txt.resizeTextForBestFit = false;
            txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            int sz = Mathf.Max(8, targetFontSize);
            txt.fontSize = sz;
            if (maxLocalWidth > 12f)
            {
                float pw = txt.preferredWidth;
                if (pw > maxLocalWidth && pw > 1f)
                {
                    int fitted = Mathf.FloorToInt(sz * (maxLocalWidth / pw));
                    txt.fontSize = Mathf.Max(8, fitted);
                }
            }
        }

        [HideFromIl2Cpp]
        private UnityEngine.UI.Text CreateUguiText(Transform parent, string name, int fontSize, TextAnchor align, Color color, bool wrap = false, bool bestFit = false)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<UnityEngine.UI.Text>();
            if (_airdropUguiFont != null) txt.font = _airdropUguiFont;
            txt.fontSize = Mathf.Max(6, fontSize);
            txt.alignment = align;
            txt.color = color;
            txt.supportRichText = true;
            if (wrap)
            {
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                txt.verticalOverflow = VerticalWrapMode.Truncate;
                txt.resizeTextForBestFit = false;
            }
            else if (bestFit && _airdropUguiFont != null && _airdropUguiFont.dynamic)
            {
                txt.horizontalOverflow = HorizontalWrapMode.Wrap;
                txt.verticalOverflow = VerticalWrapMode.Truncate;
                txt.resizeTextForBestFit = true;
                txt.resizeTextMaxSize = Mathf.Max(6, fontSize);
                txt.resizeTextMinSize = Mathf.Max(8, fontSize - 2);
            }
            else
            {
                txt.horizontalOverflow = HorizontalWrapMode.Overflow;
                txt.verticalOverflow = VerticalWrapMode.Overflow;
                txt.resizeTextForBestFit = false;
            }
            txt.raycastTarget = false;
            return txt;
        }

        [HideFromIl2Cpp]
        private UnityEngine.UI.Button CreateUguiButton(
            Transform parent,
            string name,
            Sprite bgSprite,
            Action onClick,
            out UnityEngine.UI.Image bgImg,
            out UnityEngine.UI.Text labelTxt,
            int fontSize = 11,
            bool bestFitLabel = false)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);

            bgImg = go.AddComponent<UnityEngine.UI.Image>();
            bgImg.sprite = bgSprite;
            bgImg.type = UnityEngine.UI.Image.Type.Sliced;
            bgImg.fillCenter = true;
            bgImg.color = Color.white;
            bgImg.raycastTarget = true;

            var btn = go.AddComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = bgImg;
            btn.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.18f, 1.13f, 1.05f, 1f);
            cb.pressedColor = new Color(0.82f, 0.76f, 0.68f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.70f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.05f;
            btn.colors = cb;

            var nav = btn.navigation;
            nav.mode = UnityEngine.UI.Navigation.Mode.None;
            btn.navigation = nav;

            var uAct = Il2CppInterop.Runtime.DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(onClick);
            _airdropUguiActions.Add(uAct);
            btn.onClick.AddListener(uAct);

            labelTxt = CreateUguiText(go.transform, "Label", fontSize, TextAnchor.MiddleCenter, new Color(0.92f, 0.90f, 0.86f, 1f), false, bestFitLabel);
            SetRtStretch(labelTxt.gameObject.GetComponent<RectTransform>(), 4f, 0f, 4f, 0f);
            return btn;
        }

        [HideFromIl2Cpp]
        private static void AddSlotOverlayTextShadow(UnityEngine.UI.Text txt)
        {
            if (txt == null || txt.gameObject == null) return;
            try
            {
                var sh = txt.gameObject.GetComponent<UnityEngine.UI.Shadow>();
                if (sh == null) sh = txt.gameObject.AddComponent<UnityEngine.UI.Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.92f);
                sh.effectDistance = new Vector2(1.2f, -1.2f);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void EnsureAirdropUguiSiblingOrder(LootInventoryPanel lp)
        {
            if (lp == null || lp.rectTransform == null || _airdropUguiRootRt == null) return;
            Transform targetParent = lp.rectTransform.parent;
            if (targetParent == null) return;

            if (_airdropUguiRootRt.parent != targetParent)
            {
                _airdropUguiRootRt.SetParent(targetParent, false);
                _airdropUguiParent = targetParent;
            }

            // 将本面板排序置于 LootInventoryPanel、DescriptionTipPanel 与 ItemComparisonPanel 之前，确保原版悬浮详情/对比卡永远盖在最上方！
            int minSiblingIdx = lp.rectTransform.GetSiblingIndex();
            try
            {
                var dtp = DescriptionTipPanel._instance;
                if (dtp != null && dtp.rectTransform != null && dtp.rectTransform.parent == targetParent)
                    minSiblingIdx = Mathf.Min(minSiblingIdx, dtp.rectTransform.GetSiblingIndex());

                var icm = ItemComparisonManager._instance;
                if (icm != null && icm._pool != null)
                {
                    for (int i = 0; i < icm._pool.Count; i++)
                    {
                        var cmp = icm._pool[i];
                        if (cmp != null && cmp.rectTransform != null && cmp.rectTransform.parent == targetParent)
                            minSiblingIdx = Mathf.Min(minSiblingIdx, cmp.rectTransform.GetSiblingIndex());
                    }
                }
            }
            catch { }

            int curIdx = _airdropUguiRootRt.GetSiblingIndex();
            if (curIdx > minSiblingIdx)
                _airdropUguiRootRt.SetSiblingIndex(Mathf.Max(0, minSiblingIdx));
        }

        [HideFromIl2Cpp]
        private void EnsureAirdropUguiPanelBuilt(LootInventoryPanel lp)
        {
            if (lp == null || lp.rectTransform == null || lp.rectTransform.parent == null) return;

            InitStyles();
            EnsureAirdropImStyles(GetEffectiveUiScale());

            // 优先直接共用与右侧终端口径 100% 相同的动态字体 (_uiFont = ToolSelectPanel.GetFont())
            if (_airdropUguiFont == null || !_airdropUguiFont.dynamic || (_uiFont != null && _uiFont.dynamic && _airdropUguiFont != _uiFont))
            {
                Font prevFont = _airdropUguiFont;
                Font cand = null;
                try { if (_uiFont != null && _uiFont.dynamic) cand = _uiFont; } catch { }
                if (cand == null)
                {
                    try
                    {
                        if (lp.titleText != null && lp.titleText.font != null && lp.titleText.font.dynamic)
                            cand = lp.titleText.font;
                    }
                    catch { }
                }
                if (cand == null)
                {
                    try
                    {
                        var osFontNames = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStringArray(
                            new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Segoe UI", "Arial" });
                        var df = Font.CreateDynamicFontFromOSFont(osFontNames, 14);
                        if (df != null && df.dynamic)
                        {
                            df.hideFlags = HideFlags.HideAndDontSave;
                            _pinnedAirdropAssets.Add(df);
                            cand = df;
                        }
                    }
                    catch { }
                }
                if (cand == null) cand = _uiFont;
                if (cand == null) { try { cand = Font.GetDefault(); } catch { } }
                _airdropUguiFont = cand;
                if (_airdropUguiRoot != null && _airdropUguiFont != null && prevFont != _airdropUguiFont)
                {
                    try
                    {
                        var allTxts = _airdropUguiRoot.GetComponentsInChildren<UnityEngine.UI.Text>(true);
                        if (allTxts != null)
                        {
                            for (int i = 0; i < allTxts.Length; i++)
                            {
                                if (allTxts[i] != null) allTxts[i].font = _airdropUguiFont;
                            }
                        }
                    }
                    catch { }
                }
            }

            if (_airdropUguiRoot != null)
            {
                EnsureAirdropUguiSiblingOrder(lp);
                return;
            }

            _airdropUguiActions.Clear();
            var rootGo = new GameObject("AE_AirdropUguiPanel");
            rootGo.hideFlags = HideFlags.HideAndDontSave;
            _airdropUguiParent = lp.rectTransform.parent;
            rootGo.transform.SetParent(_airdropUguiParent, false);

            var rootImg = rootGo.AddComponent<UnityEngine.UI.Image>();
            rootImg.sprite = GetOrCreateNineSliceSprite(_texPanel, 2f, 2f);
            rootImg.type = UnityEngine.UI.Image.Type.Sliced;
            rootImg.fillCenter = true;
            rootImg.color = Color.white;
            rootImg.raycastTarget = true;

            var le = rootGo.AddComponent<UnityEngine.UI.LayoutElement>();
            le.ignoreLayout = true;

            _airdropUguiRoot = rootGo;
            _airdropUguiRootRt = rootGo.GetComponent<RectTransform>();
            EnsureAirdropUguiSiblingOrder(lp);

            // 1. 顶部标题栏
            var hdrBg = CreateUguiImage(rootGo.transform, "HeaderBg", GetOrCreateNineSliceSprite(_texHeaderBar, 4f, 2f), Color.white, false);
            _uguiHeaderTitleText = CreateUguiText(hdrBg.transform, "HeaderTitle", 14, TextAnchor.MiddleLeft, new Color(0.94f, 0.61f, 0.22f, 1f), false, false);

            UnityEngine.UI.Image swBg, clsBg;
            UnityEngine.UI.Text clsTxt;
            _uguiSwitchBaseBtn = CreateUguiButton(hdrBg.transform, "SwitchBaseBtn", GetOrCreateNineSliceSprite(_texBtnActive, 4f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                CycleBoundHomeBase();
                SyncAirdropUguiPanel();
            }, out swBg, out _uguiSwitchBaseText, 12);

            _uguiDeleteBaseBtn = CreateUguiButton(hdrBg.transform, "DeleteBaseBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                RequestOrConfirmRemoveCurrentBoundHomeBase();
            }, out _uguiDeleteBaseBtnBg, out _uguiDeleteBaseText, 12);

            _uguiCdPopupBtn = CreateUguiButton(hdrBg.transform, "CdPopupBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                if (_airdropCooldownPopupOpen)
                {
                    CloseAirdropCooldownSettingsPopup();
                }
                else
                {
                    float sNow = GetEffectiveUiScale();
                    OpenAirdropCooldownSettingsPopup(new Vector2(
                        _airdropWindowRect.x + Mathf.Round(10f * sNow),
                        _airdropWindowRect.y + Mathf.Round(36f * sNow)));
                }
                SyncAirdropUguiPanel();
            }, out _uguiCdPopupBtnBg, out _uguiCdPopupBtnText, 12);

            _uguiCloseBtn = CreateUguiButton(hdrBg.transform, "CloseBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
                CloseAirdropLoadoutWindow();
            }, out clsBg, out clsTxt, 12);
            clsTxt.text = L("关闭 X", "關閉 X", "Close X");

            // 2. 基地直连与预估时间行
            _uguiInfoLineText = CreateUguiText(rootGo.transform, "InfoLine", 12, TextAnchor.MiddleLeft, new Color(0.84f, 0.82f, 0.78f, 1f), false, false);

            // 3. 模式一 / 模式二 切换标签
            _uguiMode1Btn = CreateUguiButton(rootGo.transform, "Mode1Btn", GetOrCreateNineSliceSprite(_texBtnActive, 4f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_airdropMode != AirdropMode.Supply)
                {
                    _airdropMode = AirdropMode.Supply;
                    _windowStart = 0;
                    _resetScrollViewTopPending = true;
                    _windowPrevStarts.Clear();
                    _windowDirty = true;
                    SortAndFilterAirdropTermItems();
                    RebuildWindow();
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }, out _uguiMode1Bg, out _uguiMode1Text, 13, false);

            _uguiMode2Btn = CreateUguiButton(rootGo.transform, "Mode2Btn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_airdropMode != AirdropMode.Tactical)
                {
                    _airdropMode = AirdropMode.Tactical;
                    _windowStart = 0;
                    _resetScrollViewTopPending = true;
                    _windowPrevStarts.Clear();
                    _windowDirty = true;
                    SortAndFilterAirdropTermItems();
                    RebuildWindow();
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }, out _uguiMode2Bg, out _uguiMode2Text, 13, false);

            _uguiMode3Btn = CreateUguiButton(rootGo.transform, "Mode3Btn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                if (!IsTitanMechAvailable()) return;
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_airdropMode != AirdropMode.MechLift)
                {
                    _airdropMode = AirdropMode.MechLift;
                    ScanAvailableTitanMechsForAirlift();
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }, out _uguiMode3Bg, out _uguiMode3Text, 13, false);
            _uguiMode3Btn.gameObject.SetActive(IsTitanMechAvailable());

            // 4. 配装主体卡片容器（冷却档位已收纳进顶部【冷却】左键悬浮窗，大幅释放高度）
            var bodyCard = CreateUguiImage(rootGo.transform, "BodyCard", GetOrCreateNineSliceSprite(_texCardBg, 3f, 2f), Color.white, false);
            _uguiBodyCardRt = bodyCard.gameObject.GetComponent<RectTransform>();

            // 5A. 模式一（物资补给舱 + 扩容升级卡）
            _uguiMode1Group = new GameObject("Mode1Group");
            _uguiMode1Group.hideFlags = HideFlags.HideAndDontSave;
            _uguiMode1Group.transform.SetParent(rootGo.transform, false);
            SetRtStretch(_uguiMode1Group.AddComponent<RectTransform>());

            _uguiSupplyTitleText = CreateUguiText(_uguiMode1Group.transform, "SupplyTitle", 12, TextAnchor.MiddleLeft, new Color(0.94f, 0.61f, 0.22f, 1f), false);
            _uguiSupplyCapText = CreateUguiText(_uguiMode1Group.transform, "SupplyCap", 11, TextAnchor.MiddleRight, new Color(0.50f, 1f, 0.67f, 1f), false);

            for (int i = 0; i < SUPPLY_SLOT_COUNT; i++)
            {
                int slotIdx = i;
                UnityEngine.UI.Text dummyTxt;
                var slotBtn = CreateUguiButton(_uguiMode1Group.transform, "SupplySlot_" + i, GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), () =>
                {
                    _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                    var sl = _supplySlots[slotIdx];
                    if (sl != null && sl.IsValid)
                    {
                        sl.Clear();
                        SortAndFilterAirdropTermItems();
                        _windowDirty = true;
                        RebuildWindow();
                        PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                        SyncAirdropUguiPanel();
                    }
                }, out _uguiSupplySlotBgs[i], out dummyTxt, 10);
                dummyTxt.gameObject.SetActive(false);

                _uguiSupplySlotGos[i] = slotBtn.gameObject;
                _uguiSupplySlotRts[i] = slotBtn.gameObject.GetComponent<RectTransform>();

                var iconGo = new GameObject("Icon");
                iconGo.hideFlags = HideFlags.HideAndDontSave;
                iconGo.transform.SetParent(slotBtn.transform, false);
                var iconImg = iconGo.AddComponent<UnityEngine.UI.Image>();
                iconImg.preserveAspect = true;
                iconImg.raycastTarget = false;
                SetRtStretch(iconGo.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
                iconGo.SetActive(false);
                _uguiSupplySlotIcons[i] = iconImg;

                var cntTxt = CreateUguiText(slotBtn.transform, "Count", 10, TextAnchor.LowerRight, new Color(1f, 0.92f, 0.65f, 1f), false);
                SetRtStretch(cntTxt.gameObject.GetComponent<RectTransform>(), 2f, 1f, 3f, 1f);
                cntTxt.transform.SetAsLastSibling();
                AddSlotOverlayTextShadow(cntTxt);
                _uguiSupplySlotCounts[i] = cntTxt;
            }

            var upBoxImg = CreateUguiImage(_uguiMode1Group.transform, "UpgradeBox", GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), new Color(1f, 1f, 1f, 0.92f), false);
            _uguiUpgradeBoxGo = upBoxImg.gameObject;
            _uguiUpgradeBoxRt = upBoxImg.gameObject.GetComponent<RectTransform>();
            _uguiUpgradeTitleText = CreateUguiText(_uguiUpgradeBoxGo.transform, "UpTitle", 12, TextAnchor.MiddleLeft, new Color(0.94f, 0.61f, 0.22f, 1f), false, false);
            for (int m = 0; m < 4; m++)
            {
                _uguiUpgradeMatTexts[m] = CreateUguiText(_uguiUpgradeBoxGo.transform, "UpMat_" + m, 12, TextAnchor.MiddleLeft, Color.white, false, false);
            }
            _uguiUpgradeBtn = CreateUguiButton(_uguiUpgradeBoxGo.transform, "UpgradeBtn", GetOrCreateNineSliceSprite(_texBtnWarn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
                TryExecutePodTierUpgrade();
                SyncAirdropUguiPanel();
            }, out _uguiUpgradeBtnBg, out _uguiUpgradeBtnText, 13, false);

            _uguiSupplyMaxNoteText = CreateUguiText(_uguiMode1Group.transform, "MaxTierNote", 11, TextAnchor.MiddleCenter, new Color(0.50f, 1f, 0.67f, 1f), false);

            // 5B. 模式二（5 槽十字战术火力）
            _uguiMode2Group = new GameObject("Mode2Group");
            _uguiMode2Group.hideFlags = HideFlags.HideAndDontSave;
            _uguiMode2Group.transform.SetParent(rootGo.transform, false);
            SetRtStretch(_uguiMode2Group.AddComponent<RectTransform>());

            _uguiTactTitleText = CreateUguiText(_uguiMode2Group.transform, "TactTitle", 12, TextAnchor.MiddleLeft, new Color(0.94f, 0.61f, 0.22f, 1f), false);

            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                int cornerIdx = c;
                var cBtn = CreateUguiButton(_uguiMode2Group.transform, "Corner_" + c, GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), () =>
                {
                    _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                    var sl = _tacticalCornerSlots[cornerIdx];
                    if (sl != null && sl.IsValid)
                    {
                        sl.Clear();
                        SortAndFilterAirdropTermItems();
                        _windowDirty = true;
                        RebuildWindow();
                        PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                    }
                    else
                    {
                        _selectedCornerFocus = cornerIdx;
                    }
                    SyncAirdropUguiPanel();
                }, out _uguiCornerBgs[c], out _uguiCornerLabels[c], 10);
                _uguiCornerRts[c] = cBtn.gameObject.GetComponent<RectTransform>();

                var cIconGo = new GameObject("Icon");
                cIconGo.hideFlags = HideFlags.HideAndDontSave;
                cIconGo.transform.SetParent(cBtn.transform, false);
                var cIcon = cIconGo.AddComponent<UnityEngine.UI.Image>();
                cIcon.preserveAspect = true;
                cIcon.raycastTarget = false;
                SetRtStretch(cIconGo.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
                cIconGo.SetActive(false);
                _uguiCornerIcons[c] = cIcon;
                _uguiCornerLabels[c].transform.SetAsLastSibling();
                AddSlotOverlayTextShadow(_uguiCornerLabels[c]);
            }

            var turBtn = CreateUguiButton(_uguiMode2Group.transform, "TurretSlot", GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
                {
                    _tacticalTurretSlot.Clear();
                    _tacticalBatterySlot.Clear();
                    _tacticalAmmoSlot.Clear();
                    UpdateCompatibleAmmoFlagsOnTermItems();
                    SortAndFilterAirdropTermItems();
                    _windowDirty = true;
                    RebuildWindow();
                    PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                    SyncAirdropUguiPanel();
                }
            }, out _uguiTurretBg, out _uguiTurretLabel, 10);
            _uguiTurretRt = turBtn.gameObject.GetComponent<RectTransform>();
            var tIconGo = new GameObject("Icon");
            tIconGo.hideFlags = HideFlags.HideAndDontSave;
            tIconGo.transform.SetParent(turBtn.transform, false);
            _uguiTurretIcon = tIconGo.AddComponent<UnityEngine.UI.Image>();
            _uguiTurretIcon.preserveAspect = true;
            _uguiTurretIcon.raycastTarget = false;
            SetRtStretch(tIconGo.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
            tIconGo.SetActive(false);
            _uguiTurretLabel.transform.SetAsLastSibling();
            AddSlotOverlayTextShadow(_uguiTurretLabel);

            var batBtn = CreateUguiButton(_uguiMode2Group.transform, "BatSlot", GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_tacticalBatterySlot != null && _tacticalBatterySlot.IsValid)
                {
                    _tacticalBatterySlot.Clear();
                    SortAndFilterAirdropTermItems();
                    _windowDirty = true;
                    RebuildWindow();
                    PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                    SyncAirdropUguiPanel();
                }
            }, out _uguiBatBg, out _uguiBatLabel, 10);
            _uguiBatRt = batBtn.gameObject.GetComponent<RectTransform>();
            var bIconGo = new GameObject("Icon");
            bIconGo.hideFlags = HideFlags.HideAndDontSave;
            bIconGo.transform.SetParent(batBtn.transform, false);
            _uguiBatIcon = bIconGo.AddComponent<UnityEngine.UI.Image>();
            _uguiBatIcon.preserveAspect = true;
            _uguiBatIcon.raycastTarget = false;
            SetRtStretch(bIconGo.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
            bIconGo.SetActive(false);
            _uguiBatLabel.transform.SetAsLastSibling();
            AddSlotOverlayTextShadow(_uguiBatLabel);

            var ammoBtn = CreateUguiButton(_uguiMode2Group.transform, "AmmoSlot", GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.IsValid)
                {
                    _tacticalAmmoSlot.Clear();
                    SortAndFilterAirdropTermItems();
                    _windowDirty = true;
                    RebuildWindow();
                    PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                    SyncAirdropUguiPanel();
                }
            }, out _uguiAmmoBg, out _uguiAmmoLabel, 10);
            _uguiAmmoRt = ammoBtn.gameObject.GetComponent<RectTransform>();
            var aIconGo = new GameObject("Icon");
            aIconGo.hideFlags = HideFlags.HideAndDontSave;
            aIconGo.transform.SetParent(ammoBtn.transform, false);
            _uguiAmmoIcon = aIconGo.AddComponent<UnityEngine.UI.Image>();
            _uguiAmmoIcon.preserveAspect = true;
            _uguiAmmoIcon.raycastTarget = false;
            SetRtStretch(aIconGo.GetComponent<RectTransform>(), 4f, 4f, 4f, 4f);
            aIconGo.SetActive(false);
            SetRtStretch(_uguiAmmoLabel.gameObject.GetComponent<RectTransform>(), 2f, 2f, 4f, 2f);
            _uguiAmmoLabel.transform.SetAsLastSibling();
            AddSlotOverlayTextShadow(_uguiAmmoLabel);

            _uguiAutoFillBtn = CreateUguiButton(_uguiMode2Group.transform, "AutoFillBtn", GetOrCreateNineSliceSprite(_texBtnAction, 4f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                AutoFillTurretBatteryAndAmmo();
                _windowDirty = true;
                RebuildWindow();
                SyncAirdropUguiPanel();
            }, out _uguiAutoFillBg, out _uguiAutoFillText, 13, false);
            _uguiAutoFillRt = _uguiAutoFillBtn.gameObject.GetComponent<RectTransform>();

            for (int p = 0; p < 4; p++)
            {
                int presetIdx = p;
                var pBtn = CreateUguiButton(_uguiMode2Group.transform, "TactPreset_" + p, GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
                {
                    _modUiBlockClickUntil = Time.unscaledTime + 0.18f;
                    _tacticalPresetMode = presetIdx;
                    SaveNetworkConfig();
                    PlayUiSfx(AudioController.instance?.switchClickClip ?? AudioController.instance?.buttonClickAudioClip);
                    SyncAirdropUguiPanel();
                }, out _uguiTactPresetBgs[p], out _uguiTactPresetTexts[p], 12, false);
                _uguiTactPresetBtns[p] = pBtn;
            }

            _uguiTactFillBtn = CreateUguiButton(_uguiMode2Group.transform, "TactQuickFillBtn", GetOrCreateNineSliceSprite(_texBtnAction, 4f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                AutoFillMode2ThrowablesByPreset(_tacticalPresetMode);
                _windowDirty = true;
                RebuildWindow();
                SyncAirdropUguiPanel();
            }, out _uguiTactFillBtnBg, out _uguiTactFillBtnText, 13, false);
            _uguiTactFillBtnRt = _uguiTactFillBtn.gameObject.GetComponent<RectTransform>();

            _uguiTactSaveCustomBtn = CreateUguiButton(_uguiMode2Group.transform, "TactSaveCustomBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                SaveCurrentMode2CornersAsCustomPreset();
                SyncAirdropUguiPanel();
            }, out _uguiTactSaveCustomBtnBg, out _uguiTactSaveCustomBtnText, 12, false);
            _uguiTactSaveCustomBtnRt = _uguiTactSaveCustomBtn.gameObject.GetComponent<RectTransform>();

            var tactUpBoxImg = CreateUguiImage(_uguiMode2Group.transform, "TactUpgradeBox", GetOrCreateNineSliceSprite(_texSlotEmpty, 2f, 2f), new Color(1f, 1f, 1f, 0.92f), false);
            _uguiTactUpgradeBoxGo = tactUpBoxImg.gameObject;
            _uguiTactUpgradeBoxRt = tactUpBoxImg.gameObject.GetComponent<RectTransform>();
            _uguiTactUpgradeTitleText = CreateUguiText(_uguiTactUpgradeBoxGo.transform, "TactUpTitle", 12, TextAnchor.MiddleLeft, new Color(0.94f, 0.61f, 0.22f, 1f), false, false);
            for (int m = 0; m < 4; m++)
            {
                _uguiTactUpgradeMatTexts[m] = CreateUguiText(_uguiTactUpgradeBoxGo.transform, "TactUpMat_" + m, 12, TextAnchor.MiddleLeft, Color.white, false, false);
            }
            _uguiTactUpgradeBtn = CreateUguiButton(_uguiTactUpgradeBoxGo.transform, "TactUpgradeBtn", GetOrCreateNineSliceSprite(_texBtnWarn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
                TryExecuteTacticalTierUpgrade();
                SyncAirdropUguiPanel();
            }, out _uguiTactUpgradeBtnBg, out _uguiTactUpgradeBtnText, 13, false);

            _uguiTactMaxNoteText = CreateUguiText(_uguiMode2Group.transform, "TactMaxTierNote", 11, TextAnchor.MiddleCenter, new Color(0.50f, 1f, 0.67f, 1f), false);

            // 5C. 模式三（双机重型天钩编队吊运 · 重装泰坦机甲空降）
            _uguiMode3Group = new GameObject("Mode3Group");
            _uguiMode3Group.hideFlags = HideFlags.HideAndDontSave;
            _uguiMode3Group.transform.SetParent(rootGo.transform, false);
            SetRtStretch(_uguiMode3Group.AddComponent<RectTransform>());
            _uguiMode3Group.SetActive(false);

            _uguiMechTitleText = CreateUguiText(_uguiMode3Group.transform, "MechTitle", 13, TextAnchor.MiddleLeft, new Color(0.94f, 0.61f, 0.22f, 1f), false);
            _uguiMechNavText = CreateUguiText(_uguiMode3Group.transform, "MechNav", 12, TextAnchor.MiddleRight, new Color(0.76f, 0.84f, 0.90f, 1f), false);

            UnityEngine.UI.Image dummyMechImg;
            _uguiMechPrevBtn = CreateUguiButton(_uguiMode3Group.transform, "MechPrevBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_mechCandidates.Count > 1)
                {
                    _selectedMechIdx = (_selectedMechIdx - 1 + _mechCandidates.Count) % _mechCandidates.Count;
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }, out dummyMechImg, out _uguiMechPrevText, 12);

            _uguiMechNextBtn = CreateUguiButton(_uguiMode3Group.transform, "MechNextBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                if (_mechCandidates.Count > 1)
                {
                    _selectedMechIdx = (_selectedMechIdx + 1) % _mechCandidates.Count;
                    PlayUiSfx(AudioController.instance?.switchClickClip);
                    SyncAirdropUguiPanel();
                }
            }, out dummyMechImg, out _uguiMechNextText, 12);

            _uguiMechRefreshBtn = CreateUguiButton(_uguiMode3Group.transform, "MechRefreshBtn", GetOrCreateNineSliceSprite(_texBtnAction, 4f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.20f;
                ScanAvailableTitanMechsForAirlift(true, true);
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                SyncAirdropUguiPanel();
            }, out dummyMechImg, out _uguiMechRefreshText, 12);

            var mechCardImg = CreateUguiImage(_uguiMode3Group.transform, "MechCardBox", GetOrCreateNineSliceSprite(_texSlotSelected, 3f, 2f), Color.white, false);
            _uguiMechCardRt = mechCardImg.gameObject.GetComponent<RectTransform>();
            _uguiMechCardTitleText = CreateUguiText(_uguiMechCardRt, "MechCardTitle", 14, TextAnchor.UpperLeft, new Color(0.98f, 0.85f, 0.45f, 1f), false, false);
            _uguiMechCardDetailText = CreateUguiText(_uguiMechCardRt, "MechCardDetail", 12, TextAnchor.UpperLeft, new Color(0.86f, 0.90f, 0.94f, 1f), true, false);
            _uguiMechCardStatusText = CreateUguiText(_uguiMechCardRt, "MechCardStatus", 12, TextAnchor.LowerLeft, new Color(0.50f, 1f, 0.67f, 1f), false, false);

            // 6. 底部状态 + 清空 / 确认手拿信标球栏
            _uguiFooterNoteText = CreateUguiText(rootGo.transform, "FooterNote", 12, TextAnchor.MiddleLeft, new Color(0.75f, 0.80f, 0.84f, 1f), false, false);
            _uguiFooterNoteRt = _uguiFooterNoteText.gameObject.GetComponent<RectTransform>();

            UnityEngine.UI.Image clrBg;
            _uguiClearBtn = CreateUguiButton(rootGo.transform, "ClearBtn", GetOrCreateNineSliceSprite(_texBtn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                ClearCurrentModeStaging();
                SortAndFilterAirdropTermItems();
                _windowDirty = true;
                RebuildWindow();
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                SyncAirdropUguiPanel();
            }, out clrBg, out _uguiClearText, 13);
            _uguiClearBtnRt = _uguiClearBtn.gameObject.GetComponent<RectTransform>();

            _uguiConfirmBtn = CreateUguiButton(rootGo.transform, "ConfirmBtn", GetOrCreateNineSliceSprite(_texBtnWarn, 2f, 2f), () =>
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
                ArmBeaconAndCloseLoadoutWindow();
            }, out _uguiConfirmBg, out _uguiConfirmText, 13, false);
            _uguiConfirmBtnRt = _uguiConfirmBtn.gameObject.GetComponent<RectTransform>();
        }

        [HideFromIl2Cpp]
        private void SyncAirdropUguiPanel()
        {
            var lp = LootInventoryPanel._instance;
            if (!_airdropWindowOpen || !_windowOpen || !_windowRootShowing || !_cachedLootPanelActive ||
                _cachedModalCoveringInventoryUi || lp == null || lp.gameObject == null || !lp.gameObject.activeInHierarchy)
            {
                SetAirdropUguiVisible(false);
                return;
            }

            EnsureAirdropUguiPanelBuilt(lp);
            if (_airdropUguiRoot == null || _airdropUguiRootRt == null) return;
            SetAirdropUguiVisible(true);
            EnsureAirdropUguiSiblingOrder(lp);

            float s = GetEffectiveUiScale();
            float hudS = GetVanillaHudScale();
            Rect lr = _lootRectValid ? _lootGuiRect : new Rect(Screen.width * 0.60f, 80f, Screen.width * 0.34f, 460f);

            float minSafeX = Mathf.Max(8f, Mathf.Round(10f * hudS));
            float gapToLoot = Mathf.Round(8f * s);
            float availW = Mathf.Max(340f * s, lr.xMin - minSafeX - gapToLoot);
            float winW = Mathf.Clamp(Mathf.Round(432f * s), Mathf.Round(340f * s), availW);

            float pad = Mathf.Round(12f * s);
            float innerW = winW - pad * 2f;
            float cPad = Mathf.Round(10f * s);
            float cInnerW = innerW - cPad * 2f;

            int podTier = GetCurrentPodTier();
            int tCols, tRows, activeSlots;
            string tierLbl;
            GetPodTierLayout(podTier, out tCols, out tRows, out activeSlots, out tierLbl);
            int tactTier = GetCurrentTacticalTier();

            // 动态计算宽松舒展布局高度（字号与右侧终端 1:1 严格对齐，彻底告别拥挤遮挡）
            float hdrH = Mathf.Round(32f * s);
            float infoH = Mathf.Round(22f * s);
            float modeH = Mathf.Round(30f * s);
            float bodyY = 2f + hdrH + Mathf.Round(4f * s) + infoH + Mathf.Round(4f * s) + modeH + Mathf.Round(6f * s);

            float bodyCardHdrH = Mathf.Round(24f * s);
            float bodyContentH;
            float slotGap = Mathf.Round(6f * s);
            float supplyCell = 54f * s;
            float supplyGridH = 0f;
            float upgradeBoxH = Mathf.Round(112f * s);
            float tactCell = Mathf.Round(48f * s);
            float tactGapX = Mathf.Round(14f * s);
            float tactGapY = Mathf.Round(5f * s);
            float tactAuxSize = Mathf.Round(44f * s);
            float tactPresetH = Mathf.Round(24f * s);
            float tactFillH = Mathf.Round(26f * s);
            float tactRowGap = Mathf.Round(4f * s);
            float tactCrossTopGap = Mathf.Round(6f * s);
            float tactAuxTopGap = Mathf.Round(8f * s);
            float tactUpTopGap = Mathf.Round(8f * s);
            float tactUpBoxH = Mathf.Round(100f * s);

            bool hasMechMod = IsTitanMechAvailable();
            if (!hasMechMod && _airdropMode == AirdropMode.MechLift)
                _airdropMode = AirdropMode.Supply;

            if (_airdropMode == AirdropMode.Supply)
            {
                float maxFromW = Mathf.Floor((cInnerW - slotGap * (tCols - 1)) / tCols);
                float targetCell = (tRows <= 3) ? Mathf.Round(54f * s) : Mathf.Round(46f * s);
                supplyCell = Mathf.Clamp(Mathf.Min(maxFromW, targetCell), Mathf.Round(38f * s), Mathf.Round(60f * s));
                supplyGridH = tRows * supplyCell + (tRows - 1) * slotGap;
                float extraH = (podTier < MAX_POD_TIER) ? upgradeBoxH : Mathf.Round(24f * s);
                bodyContentH = cPad + bodyCardHdrH + Mathf.Round(6f * s) + supplyGridH + Mathf.Round(8f * s) + extraH + cPad;
            }
            else if (_airdropMode == AirdropMode.Tactical)
            {
                float maxWinH = Mathf.Max(340f * s, Screen.height - Mathf.Round(34f * hudS) - Mathf.Round(66f * hudS));
                float nonBodyH = bodyY + Mathf.Round(6f * s) + Mathf.Round(22f * s) + Mathf.Round(5f * s) + Mathf.Round(30f * s) + pad;
                float maxBodyH = Mathf.Max(220f * s, maxWinH - nonBodyH);

                float tactExtraH = (tactTier < MAX_TACTICAL_TIER) ? tactUpBoxH : Mathf.Round(24f * s);
                float maxCrossFromW = Mathf.Floor((cInnerW - tactGapX * 2f) / 3f);
                tactCell = Mathf.Clamp(Mathf.Min(maxCrossFromW, Mathf.Round(48f * s)), Mathf.Round(36f * s), Mathf.Round(54f * s));

                float estBodyH = cPad * 2f + bodyCardHdrH + tactRowGap + tactPresetH + tactRowGap + tactFillH
                    + tactCrossTopGap + (tactCell * 3f + tactGapY * 2f) + tactAuxTopGap + tactAuxSize + tactUpTopGap + tactExtraH;
                if (estBodyH > maxBodyH)
                {
                    if (tactTier < MAX_TACTICAL_TIER)
                    {
                        tactUpBoxH = Mathf.Round(90f * s);
                        tactExtraH = tactUpBoxH;
                    }
                    tactRowGap = Mathf.Round(3f * s);
                    tactGapY = Mathf.Round(3f * s);
                    tactPresetH = Mathf.Round(22f * s);
                    tactFillH = Mathf.Round(24f * s);
                    tactCrossTopGap = Mathf.Round(4f * s);
                    tactAuxTopGap = Mathf.Round(6f * s);
                    tactUpTopGap = Mathf.Round(6f * s);
                    tactAuxSize = Mathf.Round(38f * s);
                    float fixedInnerH = cPad * 2f + bodyCardHdrH + tactRowGap + tactPresetH + tactRowGap + tactFillH
                        + tactCrossTopGap + tactAuxTopGap + tactAuxSize + tactUpTopGap + tactExtraH;
                    float availForCrossH = Mathf.Max(96f * s, maxBodyH - fixedInnerH);
                    float availCell = Mathf.Floor((availForCrossH - tactGapY * 2f) / 3f);
                    tactCell = Mathf.Clamp(Mathf.Min(maxCrossFromW, availCell), Mathf.Round(30f * s), Mathf.Round(48f * s));
                }

                float crossH = tactCell * 3f + tactGapY * 2f;
                bodyContentH = cPad + bodyCardHdrH + tactRowGap + tactPresetH + tactRowGap + tactFillH
                    + tactCrossTopGap + crossH + tactAuxTopGap + tactAuxSize + tactUpTopGap + tactExtraH + cPad;
            }
            else
            {
                bodyContentH = cPad + bodyCardHdrH + Mathf.Round(186f * s) + cPad;
            }

            float ftNoteH = Mathf.Round(22f * s);
            float actH = Mathf.Round(30f * s);
            float winH = bodyY + bodyContentH + Mathf.Round(6f * s) + ftNoteH + Mathf.Round(5f * s) + actH + pad;

            float winX = Mathf.Max(minSafeX, lr.xMin - gapToLoot - winW);
            float minY = Mathf.Round(34f * hudS);
            float maxY = Mathf.Max(minY, Screen.height - Mathf.Round(66f * hudS) - winH);
            float winY = Mathf.Clamp(lr.yMin, minY, maxY);
            _airdropWindowRect = new Rect(winX, winY, winW, winH);

            var parentRt = _airdropUguiRootRt.parent as RectTransform;
            if (parentRt == null) parentRt = _airdropUguiRootRt.parent != null ? _airdropUguiRootRt.parent.GetComponent<RectTransform>() : null;
            if (parentRt == null) return;

            Canvas rootCanvas = null;
            try { rootCanvas = parentRt.GetComponentInParent<Canvas>(); if (rootCanvas != null) rootCanvas = rootCanvas.rootCanvas; } catch { }
            Camera cam = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay) ? rootCanvas.worldCamera : null;

            Vector2 localTL, localBR;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, new Vector2(winX, Screen.height - winY), cam, out localTL);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRt, new Vector2(winX + winW, Screen.height - (winY + winH)), cam, out localBR);

            float localW = Mathf.Abs(localBR.x - localTL.x);
            float localH = Mathf.Abs(localTL.y - localBR.y);
            if (localW < 40f || localH < 40f) return;

            // 抵消父节点缩放到 exact K (= rootCanvas.scaleFactor)，让 Text 像素比例与右侧 IMGUI 完全 1:1 匹配且保持字体锐利
            float sc = Mathf.Clamp(localW / Mathf.Max(1f, winW), 0.20f, 4f);
            float K = (rootCanvas != null && rootCanvas.scaleFactor > 0.05f) ? rootCanvas.scaleFactor : 1f;
            float rootLocalScale = sc * K;
            _airdropUguiRootRt.anchorMin = new Vector2(0.5f, 0.5f);
            _airdropUguiRootRt.anchorMax = new Vector2(0.5f, 0.5f);
            _airdropUguiRootRt.pivot = new Vector2(0f, 1f);
            _airdropUguiRootRt.localScale = new Vector3(rootLocalScale, rootLocalScale, 1f);
            _airdropUguiRootRt.anchoredPosition = localTL;
            _airdropUguiRootRt.sizeDelta = new Vector2(winW / K, winH / K);

            Func<float, float> u = px => px / K;
            int fs12Px = Mathf.Max(10, Mathf.RoundToInt(12f * s));
            int fs13Px = Mathf.Max(11, Mathf.RoundToInt(13f * s));
            int fs14Px = Mathf.Max(12, Mathf.RoundToInt(14f * s));
            int uFs12 = Mathf.Max(8, Mathf.RoundToInt(fs12Px / K));
            int uFs13 = Mathf.Max(9, Mathf.RoundToInt(fs13Px / K));
            int uFs14 = Mathf.Max(10, Mathf.RoundToInt(fs14Px / K));

            // Header 布局与内容（u() 转换到 K 基准本地单位）
            var hdrRt = _uguiHeaderTitleText.transform.parent.gameObject.GetComponent<RectTransform>();
            SetRtTopLeft(hdrRt, u(2f), u(2f), u(winW - 4f), u(hdrH));

            bool canSwitch = BuildSwitchableBaseList().Count > 1;
            AirdropHomeBaseRecord removableRec;
            bool canDelete = CanRemoveCurrentBoundHomeBase(out removableRec);
            bool isConfirmDel = canDelete &&
                _confirmDeleteHomeBaseKey == (removableRec.GameId + "|" + removableRec.MapId) &&
                Time.unscaledTime <= _confirmDeleteHomeBaseUntil;
            float clsW = Mathf.Round(58f * s);
            float cdBtnW = Mathf.Round((IsEnStatic() ? 92f : 88f) * s);
            float delW = canDelete ? Mathf.Round((isConfirmDel ? 64f : 54f) * s) : 0f;
            float swW = canSwitch ? Mathf.Round(68f * s) : 0f;
            float btnGap = Mathf.Round(6f * s);
            float topBtnH = Mathf.Round(24f * s);
            float topBtnY = (hdrH - topBtnH) * 0.5f;
            float hdrInnerW = winW - 4f;
            float clsX = hdrInnerW - clsW - btnGap;
            float cdBtnX = clsX - cdBtnW - btnGap;
            float delX = canDelete ? (cdBtnX - delW - btnGap) : cdBtnX;
            float swX = canSwitch ? (delX - swW - btnGap) : delX;
            float leftEndX = canSwitch ? swX : delX;

            SetRtTopLeft(_uguiHeaderTitleText.gameObject.GetComponent<RectTransform>(), u(10f), u(2f), u(Mathf.Max(56f, leftEndX - 14f)), u(hdrH - 4f));
            _uguiHeaderTitleText.text = L("<b>空投配装</b>", "<b>空投配裝</b>", "<b>Airdrop Pod</b>");
            ApplyUguiSingleLineFit(_uguiHeaderTitleText, uFs14, u(Mathf.Max(56f, leftEndX - 14f)));

            _uguiSwitchBaseBtn.gameObject.SetActive(canSwitch);
            if (canSwitch)
            {
                SetRtTopLeft(_uguiSwitchBaseBtn.gameObject.GetComponent<RectTransform>(), u(swX), u(topBtnY), u(swW), u(topBtnH));
                _uguiSwitchBaseText.text = L("★ 切基地", "★ 切基地", "★ Base");
                ApplyUguiSingleLineFit(_uguiSwitchBaseText, uFs12, u(swW - 8f * s));
            }

            if (_uguiDeleteBaseBtn != null)
            {
                _uguiDeleteBaseBtn.gameObject.SetActive(canDelete);
                if (canDelete)
                {
                    SetRtTopLeft(_uguiDeleteBaseBtn.gameObject.GetComponent<RectTransform>(), u(delX), u(topBtnY), u(delW), u(topBtnH));
                    _uguiDeleteBaseBtnBg.sprite = GetOrCreateNineSliceSprite(isConfirmDel ? _texBtnWarn : _texBtn, 2f, 2f);
                    _uguiDeleteBaseText.text = isConfirmDel
                        ? L("确认删?", "確認刪?", "Confirm?")
                        : L("删此源", "刪此源", "Unlink");
                    ApplyUguiSingleLineFit(_uguiDeleteBaseText, uFs12, u(delW - 8f * s));
                }
            }

            SetRtTopLeft(_uguiCdPopupBtn.gameObject.GetComponent<RectTransform>(), u(cdBtnX), u(topBtnY), u(cdBtnW), u(topBtnH));
            _uguiCdPopupBtnBg.sprite = GetOrCreateNineSliceSprite(_airdropCooldownPopupOpen ? _texBtnActive : _texBtn, _airdropCooldownPopupOpen ? 4f : 2f, 2f);
            _uguiCdPopupBtnText.text = hasMechMod
                ? (IsEnStatic()
                    ? $"CD:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}/{_airdropMechCooldownMinutes}m"
                    : L($"冷却:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}/{_airdropMechCooldownMinutes}分",
                        $"冷卻:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}/{_airdropMechCooldownMinutes}分",
                        $"CD:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}/{_airdropMechCooldownMinutes}m"))
                : (IsEnStatic()
                    ? $"CD:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}m"
                    : L($"冷却:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}分",
                        $"冷卻:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}分",
                        $"CD:{_airdropSupplyCooldownMinutes}/{_airdropTacticalCooldownMinutes}m"));
            ApplyUguiSingleLineFit(_uguiCdPopupBtnText, uFs12, u(cdBtnW - 8f * s));
            _uguiCdPopupBtnGuiRect = new Rect(winX + 2f + cdBtnX, winY + 2f + topBtnY, cdBtnW, topBtnH);

            SetRtTopLeft(_uguiCloseBtn.gameObject.GetComponent<RectTransform>(), u(clsX), u(topBtnY), u(clsW), u(topBtnH));
            var closeBtnTxt = _uguiCloseBtn.GetComponentInChildren<UnityEngine.UI.Text>();
            ApplyUguiSingleLineFit(closeBtnTxt, uFs12, u(clsW - 8f * s));

            // Info Strip
            float y = 2f + hdrH + Mathf.Round(4f * s);
            int linkMode;
            Vector2 pPos = GameController.instance?.playerCharacter != null ? (Vector2)GameController.instance.playerCharacter.transform.position : _boundTerminalPos;
            float estEta = ComputeAirdropFlightEtaSeconds(pPos, out linkMode);
            string baseTag = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("基地", "基地", "Base");
            if (baseTag.Length > 16) baseTag = baseTag.Substring(0, 15) + "…";
            bool diskMissing = canDelete && IsSavedHomeBaseDiskMissing(removableRec);
            string modeDistTag = linkMode == 2
                ? (diskMissing ? L("[跨存档·存档已删]", "[跨存檔·存檔已刪]", "[Missing Save]") : L("[跨存档]", "[跨存檔]", "[Cross-Save]"))
                : (linkMode == 1
                    ? L("[跨岛屿]", "[跨島嶼]", "[Cross-Island]")
                    : L($"距基地 {Vector2.Distance(pPos, _boundTerminalPos):F0}m", $"距基地 {Vector2.Distance(pPos, _boundTerminalPos):F0}m", $"{Vector2.Distance(pPos, _boundTerminalPos):F0}m"));

            SetRtTopLeft(_uguiInfoLineText.gameObject.GetComponent<RectTransform>(), u(pad), u(y), u(innerW), u(infoH));
            _uguiInfoLineText.text = L(
                $"<color=#88D8B0>[{baseTag}]</color> · {modeDistTag} · 预计 {estEta:F1}s",
                $"<color=#88D8B0>[{baseTag}]</color> · {modeDistTag} · 預計 {estEta:F1}s",
                $"<color=#88D8B0>[{baseTag}]</color> · {modeDistTag} · ETA {estEta:F1}s");
            ApplyUguiSingleLineFit(_uguiInfoLineText, uFs12, u(innerW - 4f * s));
            y += infoH + Mathf.Round(4f * s);

            // Mode Tabs
            float modeGap = Mathf.Round(hasMechMod ? 5f * s : 8f * s);
            float mBtnW = hasMechMod ? (innerW - modeGap * 2f) / 3f : (innerW - modeGap) * 0.5f;
            SetRtTopLeft(_uguiMode1Btn.gameObject.GetComponent<RectTransform>(), u(pad), u(y), u(mBtnW), u(modeH));
            SetRtTopLeft(_uguiMode2Btn.gameObject.GetComponent<RectTransform>(), u(pad + mBtnW + modeGap), u(y), u(mBtnW), u(modeH));
            if (_uguiMode3Btn != null)
            {
                _uguiMode3Btn.gameObject.SetActive(hasMechMod);
                if (hasMechMod)
                    SetRtTopLeft(_uguiMode3Btn.gameObject.GetComponent<RectTransform>(), u(pad + (mBtnW + modeGap) * 2f), u(y), u(mBtnW), u(modeH));
            }

            _uguiMode1Bg.sprite = GetOrCreateNineSliceSprite(_airdropMode == AirdropMode.Supply ? _texBtnActive : _texBtn, _airdropMode == AirdropMode.Supply ? 4f : 2f, 2f);
            _uguiMode2Bg.sprite = GetOrCreateNineSliceSprite(_airdropMode == AirdropMode.Tactical ? _texBtnActive : _texBtn, _airdropMode == AirdropMode.Tactical ? 4f : 2f, 2f);
            if (_uguiMode3Bg != null)
                _uguiMode3Bg.sprite = GetOrCreateNineSliceSprite(_airdropMode == AirdropMode.MechLift ? _texBtnActive : _texBtn, _airdropMode == AirdropMode.MechLift ? 4f : 2f, 2f);

            string m1Badge = "";
            if (_airdropSupplyCooldownRemaining > 0.05f)
            {
                int s1 = Mathf.CeilToInt(_airdropSupplyCooldownRemaining);
                m1Badge = $" <color=#FF8A80>{s1 / 60}:{s1 % 60:D2}</color>";
            }
            else if (HasUnexpiredSupplyPodOnGround())
            {
                m1Badge = L(" <color=#FFD54F>[待返]</color>", " <color=#FFD54F>[待返]</color>", " <color=#FFD54F>[Out]</color>");
            }
            else if (_airdropTacticalCooldownRemaining > 0.05f || (hasMechMod && _airdropMechCooldownRemaining > 0.05f))
            {
                m1Badge = L(" <color=#80FFAA>[就绪]</color>", " <color=#80FFAA>[就緒]</color>", " <color=#80FFAA>[OK]</color>");
            }

            string m2Badge = "";
            if (_airdropTacticalCooldownRemaining > 0.05f)
            {
                int s2 = Mathf.CeilToInt(_airdropTacticalCooldownRemaining);
                m2Badge = $" <color=#FF8A80>{s2 / 60}:{s2 % 60:D2}</color>";
            }
            else if (_airdropSupplyCooldownRemaining > 0.05f || HasUnexpiredSupplyPodOnGround() || (hasMechMod && _airdropMechCooldownRemaining > 0.05f))
            {
                m2Badge = L(" <color=#80FFAA>[就绪]</color>", " <color=#80FFAA>[就緒]</color>", " <color=#80FFAA>[OK]</color>");
            }

            string m3Badge = "";
            if (_airdropMechCooldownRemaining > 0.05f)
            {
                int s3 = Mathf.CeilToInt(_airdropMechCooldownRemaining);
                m3Badge = $" <color=#FF8A80>{s3 / 60}:{s3 % 60:D2}</color>";
            }
            else
            {
                m3Badge = L(" <color=#80FFAA>[就绪]</color>", " <color=#80FFAA>[就緒]</color>", " <color=#80FFAA>[OK]</color>");
            }

            _uguiMode1Text.text = (hasMechMod ? L($"一·补给({tierLbl})", $"一·補給({tierLbl})", $"1·Supply({tierLbl})") : L($"模式一：补给 ({tierLbl})", $"模式一：補給 ({tierLbl})", $"Mode 1: Supply ({tierLbl})")) + m1Badge;
            _uguiMode2Text.text = (hasMechMod ? L($"二·火力(Lv.{tactTier})", $"二·火力(Lv.{tactTier})", $"2·Strike(Lv.{tactTier})") : L($"模式二：火力 (Lv.{tactTier})", $"模式二：火力 (Lv.{tactTier})", $"Mode 2: Strike (Lv.{tactTier})")) + m2Badge;
            if (_uguiMode3Text != null)
            {
                _uguiMode3Text.text = L("三·呼叫机甲", "三·呼叫機甲", "3·Titan Mech") + m3Badge;
                ApplyUguiSingleLineFit(_uguiMode3Text, uFs13, u(mBtnW - 8f * s));
            }
            ApplyUguiSingleLineFit(_uguiMode1Text, uFs13, u(mBtnW - 8f * s));
            ApplyUguiSingleLineFit(_uguiMode2Text, uFs13, u(mBtnW - 8f * s));

            // Body Card
            SetRtTopLeft(_uguiBodyCardRt, u(pad), u(bodyY), u(innerW), u(bodyContentH));

            bool isSupply = (_airdropMode == AirdropMode.Supply);
            bool isTactical = (_airdropMode == AirdropMode.Tactical);
            bool isMechLift = (_airdropMode == AirdropMode.MechLift);
            _uguiMode1Group.SetActive(isSupply);
            _uguiMode2Group.SetActive(isTactical);
            if (_uguiMode3Group != null) _uguiMode3Group.SetActive(isMechLift);

            int usedCells = GetCurrentStagedPodCellsUsed();
            if (isSupply)
            {
                float cy = bodyY + cPad;
                SetRtTopLeft(_uguiSupplyTitleText.gameObject.GetComponent<RectTransform>(), u(pad + cPad), u(cy), u(cInnerW * 0.65f), u(bodyCardHdrH));
                _uguiSupplyTitleText.text = L(
                    $"<b>空投舱 Lv.{podTier}（{tierLbl}={activeSlots}槽）</b>",
                    $"<b>空投艙 Lv.{podTier}（{tierLbl}={activeSlots}槽）</b>",
                    $"<b>Supply Pod Lv.{podTier} ({tierLbl}={activeSlots})</b>");
                ApplyUguiSingleLineFit(_uguiSupplyTitleText, uFs13, u(cInnerW * 0.65f));

                SetRtTopLeft(_uguiSupplyCapText.gameObject.GetComponent<RectTransform>(), u(pad + cPad + cInnerW * 0.65f), u(cy), u(cInnerW * 0.35f), u(bodyCardHdrH));
                string capCol = usedCells >= POD_INV_TOTAL_CELLS ? "#FF8A80" : (usedCells >= 64 ? "#FFD54F" : "#80FFAA");
                _uguiSupplyCapText.text = L(
                    $"箱容: <color={capCol}><b>{usedCells}</b></color>/80格",
                    $"箱容: <color={capCol}><b>{usedCells}</b></color>/80格",
                    $"Crate: <color={capCol}><b>{usedCells}</b></color>/80");
                ApplyUguiSingleLineFit(_uguiSupplyCapText, uFs12, u(cInnerW * 0.35f));

                float gridTop = cy + bodyCardHdrH + Mathf.Round(6f * s);
                float gridW = tCols * supplyCell + (tCols - 1) * slotGap;
                float gridStartX = pad + (innerW - gridW) * 0.5f;

                for (int i = 0; i < SUPPLY_SLOT_COUNT; i++)
                {
                    bool active = i < activeSlots;
                    _uguiSupplySlotGos[i].SetActive(active);
                    if (!active) continue;

                    int row = i / tCols;
                    int col = i % tCols;
                    SetRtTopLeft(_uguiSupplySlotRts[i], u(gridStartX + col * (supplyCell + slotGap)), u(gridTop + row * (supplyCell + slotGap)), u(supplyCell), u(supplyCell));

                    var sl = _supplySlots[i];
                    bool occ = sl != null && sl.IsValid;
                    _uguiSupplySlotBgs[i].sprite = GetOrCreateNineSliceSprite(occ ? _texSlotBg : _texSlotEmpty, 2f, 2f);
                    if (occ)
                    {
                        _uguiSupplySlotIcons[i].sprite = GetAirdropUguiItemSprite(sl.ItemId);
                        _uguiSupplySlotIcons[i].gameObject.SetActive(true);
                        ApplyUguiTextSize(_uguiSupplySlotCounts[i], uFs12);
                        _uguiSupplySlotCounts[i].text = $"<b>{sl.Count}</b>";
                    }
                    else
                    {
                        _uguiSupplySlotIcons[i].gameObject.SetActive(false);
                        _uguiSupplySlotCounts[i].text = "";
                    }
                }

                float afterGridY = gridTop + supplyGridH + Mathf.Round(8f * s);
                if (podTier < MAX_POD_TIER)
                {
                    _uguiUpgradeBoxGo.SetActive(true);
                    _uguiSupplyMaxNoteText.gameObject.SetActive(false);

                    int nc, nr, ns;
                    string nLbl;
                    GetPodTierLayout(podTier + 1, out nc, out nr, out ns, out nLbl);
                    var reqs = ResolvePodUpgradeRequirements(podTier + 1);

                    SetRtTopLeft(_uguiUpgradeBoxRt, u(pad + cPad), u(afterGridY), u(cInnerW), u(upgradeBoxH));
                    float upPad = Mathf.Round(10f * s);
                    float upInW = cInnerW - upPad * 2f;
                    SetRtTopLeft(_uguiUpgradeTitleText.gameObject.GetComponent<RectTransform>(), u(upPad), u(Mathf.Round(6f * s)), u(upInW), u(Mathf.Round(22f * s)));
                    _uguiUpgradeTitleText.text = L(
                        $"<b>▲ 扩容升级 Lv.{podTier} → Lv.{podTier + 1}（{nLbl} = {ns}槽）</b>",
                        $"<b>▲ 擴容升級 Lv.{podTier} → Lv.{podTier + 1}（{nLbl} = {ns}槽）</b>",
                        $"<b>▲ Upgrade Lv.{podTier} → Lv.{podTier + 1} ({nLbl} = {ns} slots)</b>");
                    ApplyUguiSingleLineFit(_uguiUpgradeTitleText, uFs12, u(upInW - 4f * s));

                    bool allMet = reqs.Count > 0;
                    float matColW = (upInW - Mathf.Round(10f * s)) * 0.5f;
                    float matRowY0 = Mathf.Round(32f * s);
                    float matRowH = Mathf.Round(22f * s);

                    for (int m = 0; m < 4; m++)
                    {
                        if (m < reqs.Count)
                        {
                            _uguiUpgradeMatTexts[m].gameObject.SetActive(true);
                            var req = reqs[m];
                            int ba, ca;
                            int have = CountAvailableUpgradeMaterial(req.ItemId, out ba, out ca);
                            if (have < req.RequiredCount) allMet = false;
                            string colHex = have >= req.RequiredCount ? "#80FFAA" : "#FF8A80";
                            string shortNm = (!string.IsNullOrEmpty(req.Name) && req.Name.Length > 10) ? (req.Name.Substring(0, 9) + "…") : (req.Name ?? "?");
                            int mc = m % 2;
                            int mr = m / 2;
                            SetRtTopLeft(_uguiUpgradeMatTexts[m].gameObject.GetComponent<RectTransform>(),
                                u(upPad + mc * (matColW + Mathf.Round(10f * s))),
                                u(matRowY0 + mr * matRowH),
                                u(matColW), u(matRowH));
                            _uguiUpgradeMatTexts[m].text = $"<color=#D1D5DB>{shortNm}</color> <color={colHex}>{have}/{req.RequiredCount}</color>";
                            ApplyUguiSingleLineFit(_uguiUpgradeMatTexts[m], uFs12, u(matColW - 4f * s));
                        }
                        else
                        {
                            _uguiUpgradeMatTexts[m].gameObject.SetActive(false);
                        }
                    }

                    float upBtnY = upgradeBoxH - Mathf.Round(32f * s);
                    SetRtTopLeft(_uguiUpgradeBtn.gameObject.GetComponent<RectTransform>(), u(upPad), u(upBtnY), u(upInW), u(Mathf.Round(26f * s)));
                    _uguiUpgradeBtnBg.sprite = GetOrCreateNineSliceSprite(allMet ? _texBtnWarn : _texBtn, 2f, 2f);
                    _uguiUpgradeBtnText.text = allMet
                        ? L($"▲ 立即升级至 {nLbl} ({ns}槽)", $"▲ 立即升級至 {nLbl} ({ns}槽)", $"▲ Upgrade Pod to {nLbl} ({ns})")
                        : L("材料不足（扣基地终端 + 随身背包）", "材料不足（扣基地終端 + 隨身背包）", "Need More Mats (Base + Carried)");
                    ApplyUguiSingleLineFit(_uguiUpgradeBtnText, uFs13, u(upInW - 12f * s));
                }
                else
                {
                    _uguiUpgradeBoxGo.SetActive(false);
                    _uguiSupplyMaxNoteText.gameObject.SetActive(true);
                    SetRtTopLeft(_uguiSupplyMaxNoteText.gameObject.GetComponent<RectTransform>(), u(pad + cPad), u(afterGridY), u(cInnerW), u(Mathf.Round(24f * s)));
                    _uguiSupplyMaxNoteText.text = L("★ 已达满级 (4×4 = 16槽 · 落地10×8容器)", "★ 已達滿級 (4×4 = 16槽 · 落地10×8容器)", "★ Max Tier (4x4 = 16 Slots · 10x8 Crate)");
                    ApplyUguiSingleLineFit(_uguiSupplyMaxNoteText, uFs12, u(cInnerW - 4f * s));
                }
            }
            else if (isTactical)
            {
                float cy = bodyY + cPad;
                SetRtTopLeft(_uguiTactTitleText.gameObject.GetComponent<RectTransform>(), u(pad + cPad), u(cy), u(cInnerW), u(bodyCardHdrH));
                float maxEtaCap = TACTICAL_TIER_MAX_ETA[Mathf.Clamp(tactTier - 1, 0, MAX_TACTICAL_TIER - 1)];
                _uguiTactTitleText.text = (tactTier >= MAX_TACTICAL_TIER)
                    ? L("<b>5槽火力 Lv.5（全图极速 ~5.0s · 4爆炸+1炮塔）</b>", "<b>5槽火力 Lv.5（全圖極速 ~5.0s · 4爆炸+1砲塔）</b>", "<b>5-Slot Strike Lv.5 (~5.0s Anywhere)</b>")
                    : L($"<b>5槽火力 Lv.{tactTier}（最远 {maxEtaCap:0.#}s · 4爆炸+1炮塔）</b>", $"<b>5槽火力 Lv.{tactTier}（最遠 {maxEtaCap:0.#}s · 4爆炸+1砲塔）</b>", $"<b>5-Slot Strike Lv.{tactTier} (Max {maxEtaCap:0.#}s)</b>");
                ApplyUguiSingleLineFit(_uguiTactTitleText, uFs13, u(cInnerW - 4f * s));

                float presetY = cy + bodyCardHdrH + tactRowGap;
                float presetGap = Mathf.Round(4f * s);
                float presetBtnW = (cInnerW - presetGap * 3f) * 0.25f;
                int pm = Mathf.Clamp(_tacticalPresetMode, 0, 3);
                string[] presetNames = new string[]
                {
                    L("手雷", "手雷", "Grenade"),
                    L("炸弹", "炸彈", "Bomb"),
                    L("医疗弹", "醫療彈", "Medical"),
                    L("自定义", "自訂", "Custom")
                };
                for (int p = 0; p < 4; p++)
                {
                    SetRtTopLeft(_uguiTactPresetBtns[p].gameObject.GetComponent<RectTransform>(),
                        u(pad + cPad + p * (presetBtnW + presetGap)), u(presetY), u(presetBtnW), u(tactPresetH));
                    bool selPreset = (pm == p);
                    _uguiTactPresetBgs[p].sprite = GetOrCreateNineSliceSprite(selPreset ? _texBtnActive : _texBtn, selPreset ? 4f : 2f, 2f);
                    _uguiTactPresetTexts[p].text = presetNames[p];
                    ApplyUguiSingleLineFit(_uguiTactPresetTexts[p], uFs12, u(presetBtnW - 6f * s));
                }

                float fillY = presetY + tactPresetH + tactRowGap;
                float fillGap = Mathf.Round(6f * s);
                float fillBtnW = Mathf.Round((cInnerW - fillGap) * 0.66f);
                float saveCustomBtnW = (cInnerW - fillGap) - fillBtnW;
                SetRtTopLeft(_uguiTactFillBtnRt, u(pad + cPad), u(fillY), u(fillBtnW), u(tactFillH));
                _uguiTactFillBtnBg.sprite = GetOrCreateNineSliceSprite(_texBtnAction, 4f, 2f);
                _uguiTactFillBtnText.text = L($"⚡ 一键装填（{presetNames[pm]}）", $"⚡ 一鍵裝填（{presetNames[pm]}）", $"⚡ Quick Fill ({presetNames[pm]})");
                ApplyUguiSingleLineFit(_uguiTactFillBtnText, uFs13, u(fillBtnW - 8f * s));

                SetRtTopLeft(_uguiTactSaveCustomBtnRt, u(pad + cPad + fillBtnW + fillGap), u(fillY), u(saveCustomBtnW), u(tactFillH));
                _uguiTactSaveCustomBtnBg.sprite = GetOrCreateNineSliceSprite(_texBtn, 2f, 2f);
                _uguiTactSaveCustomBtnText.text = L("存为自定义", "存為自訂", "Save Custom");
                ApplyUguiSingleLineFit(_uguiTactSaveCustomBtnText, uFs12, u(saveCustomBtnW - 6f * s));

                float crossTop = fillY + tactFillH + tactCrossTopGap;
                float totalCrossW = tactCell * 3f + tactGapX * 2f;
                float cx0 = pad + (innerW - totalCrossW) * 0.5f;
                string[] cornerNames = IsEnStatic() ? new string[] { "NW", "SW", "NE", "SE" } : new string[] { "左上", "左下", "右上", "右下" };
                Vector2[] cornerOffsets = new Vector2[]
                {
                    new Vector2(cx0, crossTop),
                    new Vector2(cx0, crossTop + (tactCell + tactGapY) * 2f),
                    new Vector2(cx0 + (tactCell + tactGapX) * 2f, crossTop),
                    new Vector2(cx0 + (tactCell + tactGapX) * 2f, crossTop + (tactCell + tactGapY) * 2f)
                };

                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    SetRtTopLeft(_uguiCornerRts[c], u(cornerOffsets[c].x), u(cornerOffsets[c].y), u(tactCell), u(tactCell));
                    var sl = _tacticalCornerSlots[c];
                    bool occ = sl != null && sl.IsValid;
                    bool sel = (_selectedCornerFocus == c);
                    _uguiCornerBgs[c].sprite = GetOrCreateNineSliceSprite(sel ? _texSlotSelected : (occ ? _texSlotBg : _texSlotEmpty), sel ? 3f : 2f, 2f);
                    ApplyUguiTextSize(_uguiCornerLabels[c], uFs12);
                    if (occ)
                    {
                        _uguiCornerIcons[c].sprite = GetAirdropUguiItemSprite(sl.ItemId);
                        _uguiCornerIcons[c].gameObject.SetActive(true);
                        _uguiCornerLabels[c].alignment = TextAnchor.UpperRight;
                        _uguiCornerLabels[c].text = $"<color=#FFB74D><b>{cornerNames[c]}</b></color>";
                    }
                    else
                    {
                        _uguiCornerIcons[c].gameObject.SetActive(false);
                        _uguiCornerLabels[c].alignment = TextAnchor.MiddleCenter;
                        _uguiCornerLabels[c].text = $"<color=#78909C>{cornerNames[c]}</color>";
                    }
                }

                SetRtTopLeft(_uguiTurretRt, u(cx0 + tactCell + tactGapX), u(crossTop + tactCell + tactGapY), u(tactCell), u(tactCell));
                bool hasTur = _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid;
                _uguiTurretBg.sprite = GetOrCreateNineSliceSprite(hasTur ? _texSlotSelected : _texSlotEmpty, hasTur ? 3f : 2f, 2f);
                ApplyUguiTextSize(_uguiTurretLabel, uFs12);
                if (hasTur)
                {
                    _uguiTurretIcon.sprite = GetAirdropUguiItemSprite(_tacticalTurretSlot.ItemId);
                    _uguiTurretIcon.gameObject.SetActive(true);
                    _uguiTurretLabel.alignment = TextAnchor.LowerRight;
                    _uguiTurretLabel.text = L("<b><color=#80FFAA>炮塔</color></b>", "<b><color=#80FFAA>砲塔</color></b>", "<b><color=#80FFAA>Turret</color></b>");
                }
                else
                {
                    _uguiTurretIcon.gameObject.SetActive(false);
                    _uguiTurretLabel.alignment = TextAnchor.MiddleCenter;
                    _uguiTurretLabel.text = L("<color=#F09B38>中心\n炮塔</color>", "<color=#F09B38>中心\n砲塔</color>", "<color=#F09B38>Center\nTurret</color>");
                }

                DeployableItem_Turret stagedPt = null;
                if (hasTur)
                {
                    try { stagedPt = DeployableItem_Turret.GetPrefabTurret(_tacticalTurretSlot.ItemId); } catch { }
                }

                float auxY = crossTop + tactCell * 3f + tactGapY * 2f + tactAuxTopGap;
                float batX = pad + cPad;
                SetRtTopLeft(_uguiBatRt, u(batX), u(auxY), u(tactAuxSize), u(tactAuxSize));
                bool hasBat = _tacticalBatterySlot != null && _tacticalBatterySlot.IsValid;
                _uguiBatBg.sprite = GetOrCreateNineSliceSprite(hasBat ? _texSlotBg : _texSlotEmpty, 2f, 2f);
                _uguiBatIcon.gameObject.SetActive(hasBat);
                if (hasBat)
                {
                    _uguiBatIcon.sprite = GetAirdropUguiItemSprite(_tacticalBatterySlot.ItemId);
                    _uguiBatLabel.text = "";
                }
                else
                {
                    ApplyUguiTextSize(_uguiBatLabel, uFs12);
                    bool batNotNeeded = stagedPt != null
                        && stagedPt.ammoKind == DeployableItem_Turret.AmmoKind.Item
                        && stagedPt.energyPerShot <= 0.0001f;
                    _uguiBatLabel.text = batNotNeeded
                        ? L("<color=#6B7280>免电池</color>", "<color=#6B7280>免電池</color>", "<color=#6B7280>No Bat</color>")
                        : L("<color=#81D4FA>电池</color>", "<color=#81D4FA>電池</color>", "<color=#81D4FA>Bat</color>");
                }

                float ammoX = batX + tactAuxSize + Mathf.Round(8f * s);
                SetRtTopLeft(_uguiAmmoRt, u(ammoX), u(auxY), u(tactAuxSize), u(tactAuxSize));
                bool hasAmmo = _tacticalAmmoSlot != null && _tacticalAmmoSlot.IsValid;
                _uguiAmmoBg.sprite = GetOrCreateNineSliceSprite(hasAmmo ? _texSlotBg : _texSlotEmpty, 2f, 2f);
                _uguiAmmoIcon.gameObject.SetActive(hasAmmo);
                ApplyUguiTextSize(_uguiAmmoLabel, uFs12);
                if (hasAmmo)
                {
                    _uguiAmmoIcon.sprite = GetAirdropUguiItemSprite(_tacticalAmmoSlot.ItemId);
                    _uguiAmmoLabel.transform.SetAsLastSibling();
                    _uguiAmmoLabel.color = new Color(1f, 0.92f, 0.65f, 1f);
                    _uguiAmmoLabel.alignment = TextAnchor.LowerRight;
                    _uguiAmmoLabel.text = $"<b>{_tacticalAmmoSlot.Count}</b>";
                }
                else
                {
                    _uguiAmmoLabel.color = Color.white;
                    _uguiAmmoLabel.alignment = TextAnchor.MiddleCenter;
                    bool ammoNotNeeded = stagedPt != null && stagedPt.ammoKind == DeployableItem_Turret.AmmoKind.Battery;
                    _uguiAmmoLabel.text = ammoNotNeeded
                        ? L("<color=#6B7280>免弹药</color>", "<color=#6B7280>免彈藥</color>", "<color=#6B7280>No Ammo</color>")
                        : L("<color=#FFCC80>弹药</color>", "<color=#FFCC80>彈藥</color>", "<color=#FFCC80>Ammo</color>");
                }

                float autoX = ammoX + tactAuxSize + Mathf.Round(10f * s);
                float autoW = Mathf.Max(Mathf.Round(110f * s), cInnerW - tactAuxSize * 2f - Mathf.Round(18f * s));
                SetRtTopLeft(_uguiAutoFillRt, u(autoX), u(auxY + Mathf.Round(4f * s)), u(autoW), u(tactAuxSize - Mathf.Round(8f * s)));
                _uguiAutoFillBtn.interactable = hasTur;
                _uguiAutoFillBg.sprite = GetOrCreateNineSliceSprite(hasTur ? _texBtnAction : _texBtn, hasTur ? 4f : 2f, 2f);
                _uguiAutoFillText.text = L("[+] 自动配齐电/弹", "[+] 自動配齊電/彈", "[+] Auto-Fill Bat/Ammo");
                ApplyUguiSingleLineFit(_uguiAutoFillText, uFs13, u(autoW - 10f * s));

                float afterTactAuxY = auxY + tactAuxSize + tactUpTopGap;
                if (tactTier < MAX_TACTICAL_TIER)
                {
                    _uguiTactUpgradeBoxGo.SetActive(true);
                    _uguiTactMaxNoteText.gameObject.SetActive(false);

                    float nextMaxEta = TACTICAL_TIER_MAX_ETA[Mathf.Clamp(tactTier, 0, MAX_TACTICAL_TIER - 1)];
                    var reqs = ResolveTacticalUpgradeRequirements(tactTier + 1);

                    SetRtTopLeft(_uguiTactUpgradeBoxRt, u(pad + cPad), u(afterTactAuxY), u(cInnerW), u(tactUpBoxH));
                    bool tactCompact = tactUpBoxH < Mathf.Round(96f * s);
                    float upPad = Mathf.Round(8f * s);
                    float upInW = cInnerW - upPad * 2f;
                    float titleY = Mathf.Round((tactCompact ? 4f : 5f) * s);
                    float titleH = Mathf.Round((tactCompact ? 19f : 20f) * s);
                    SetRtTopLeft(_uguiTactUpgradeTitleText.gameObject.GetComponent<RectTransform>(), u(upPad), u(titleY), u(upInW), u(titleH));
                    _uguiTactUpgradeTitleText.text = (tactTier + 1 >= MAX_TACTICAL_TIER)
                        ? L($"<b>▲ 引擎超频 Lv.{tactTier} → Lv.5（全图/跨岛固定 ~5.0s！）</b>",
                            $"<b>▲ 引擎超頻 Lv.{tactTier} → Lv.5（全圖/跨島固定 ~5.0s！）</b>",
                            $"<b>▲ Engine Lv.{tactTier} → Lv.5 (~5.0s Anywhere!)</b>")
                        : L($"<b>▲ 引擎提速 Lv.{tactTier} → Lv.{tactTier + 1}（最远降至 {nextMaxEta:0.#}s）</b>",
                            $"<b>▲ 引擎提速 Lv.{tactTier} → Lv.{tactTier + 1}（最遠降至 {nextMaxEta:0.#}s）</b>",
                            $"<b>▲ Engine Lv.{tactTier} → Lv.{tactTier + 1} (Max {nextMaxEta:0.#}s)</b>");
                    ApplyUguiSingleLineFit(_uguiTactUpgradeTitleText, uFs12, u(upInW - 4f * s));

                    bool allMet = reqs.Count > 0;
                    float matColW = (upInW - Mathf.Round(10f * s)) * 0.5f;
                    float matRowY0 = titleY + titleH + Mathf.Round(1f * s);
                    float matRowH = Mathf.Round((tactCompact ? 18f : 20f) * s);
                    for (int m = 0; m < 4; m++)
                    {
                        if (m < reqs.Count)
                        {
                            _uguiTactUpgradeMatTexts[m].gameObject.SetActive(true);
                            var req = reqs[m];
                            int ba, ca;
                            int have = CountAvailableUpgradeMaterial(req.ItemId, out ba, out ca);
                            if (have < req.RequiredCount) allMet = false;
                            string colHex = have >= req.RequiredCount ? "#80FFAA" : "#FF8A80";
                            string shortNm = (!string.IsNullOrEmpty(req.Name) && req.Name.Length > 10) ? (req.Name.Substring(0, 9) + "…") : (req.Name ?? "?");
                            int mc = m % 2;
                            int mr = m / 2;
                            SetRtTopLeft(_uguiTactUpgradeMatTexts[m].gameObject.GetComponent<RectTransform>(),
                                u(upPad + mc * (matColW + Mathf.Round(10f * s))),
                                u(matRowY0 + mr * matRowH),
                                u(matColW), u(matRowH));
                            _uguiTactUpgradeMatTexts[m].text = $"<color=#D1D5DB>{shortNm}</color> <color={colHex}>{have}/{req.RequiredCount}</color>";
                            ApplyUguiSingleLineFit(_uguiTactUpgradeMatTexts[m], uFs12, u(matColW - 4f * s));
                        }
                        else
                        {
                            _uguiTactUpgradeMatTexts[m].gameObject.SetActive(false);
                        }
                    }

                    float upBtnH = Mathf.Round((tactCompact ? 23f : 25f) * s);
                    float upBtnY = tactUpBoxH - upBtnH - Mathf.Round(4f * s);
                    SetRtTopLeft(_uguiTactUpgradeBtn.gameObject.GetComponent<RectTransform>(), u(upPad), u(upBtnY), u(upInW), u(upBtnH));
                    _uguiTactUpgradeBtnBg.sprite = GetOrCreateNineSliceSprite(allMet ? _texBtnWarn : _texBtn, 2f, 2f);
                    _uguiTactUpgradeBtnText.text = allMet
                        ? ((tactTier + 1 >= MAX_TACTICAL_TIER)
                            ? L("▲ 升满极速引擎 Lv.5（全图 ~5.0s）", "▲ 升滿極速引擎 Lv.5（全圖 ~5.0s）", "▲ Max Out Engine Lv.5 (~5s)")
                            : L($"▲ 升级火力引擎 Lv.{tactTier + 1} (最远 {nextMaxEta:0.#}s)", $"▲ 升級火力引擎 Lv.{tactTier + 1} (最遠 {nextMaxEta:0.#}s)", $"▲ Upgrade Engine Lv.{tactTier + 1} ({nextMaxEta:0.#}s)"))
                        : L("材料不足（扣基地终端 + 随身背包）", "材料不足（扣基地終端 + 隨身背包）", "Need More Mats (Base + Carried)");
                    ApplyUguiSingleLineFit(_uguiTactUpgradeBtnText, uFs13, u(upInW - 12f * s));
                }
                else
                {
                    _uguiTactUpgradeBoxGo.SetActive(false);
                    _uguiTactMaxNoteText.gameObject.SetActive(true);
                    SetRtTopLeft(_uguiTactMaxNoteText.gameObject.GetComponent<RectTransform>(), u(pad + cPad), u(afterTactAuxY), u(cInnerW), u(Mathf.Round(24f * s)));
                    _uguiTactMaxNoteText.text = L("★ 模式二极速引擎满级 Lv.5 · 全图/跨岛/跨档仅需 ~5.0 秒", "★ 模式二極速引擎滿級 Lv.5 · 全圖/跨島/跨檔僅需 ~5.0 秒", "★ Strike Engine Max Lv.5 · ~5.0s Anywhere");
                    ApplyUguiSingleLineFit(_uguiTactMaxNoteText, uFs12, u(cInnerW - 4f * s));
                }
            }
            else
            {
                if (IsRemoteClientHostMechProxyMode() &&
                    (_remoteHostMechCacheTime < 0f || (Time.unscaledTime - _remoteHostMechCacheTime) > 2.2f))
                {
                    ScanAvailableTitanMechsForAirlift(true, false);
                }

                float cy = bodyY + cPad;
                SetRtTopLeft(_uguiMechTitleText.gameObject.GetComponent<RectTransform>(), u(pad + cPad), u(cy), u(cInnerW * 0.68f), u(bodyCardHdrH));
                _uguiMechTitleText.text = L("<b>双天钩重型无人机 · 指定泰坦机甲吊运</b>", "<b>雙天鉤重型無人機 · 指定泰坦機甲吊運</b>", "<b>Twin Heavy Skycranes · Titan Mech Airlift</b>");
                ApplyUguiSingleLineFit(_uguiMechTitleText, uFs13, u(cInnerW * 0.68f));

                SetRtTopLeft(_uguiMechNavText.gameObject.GetComponent<RectTransform>(), u(pad + cPad + cInnerW * 0.68f), u(cy), u(cInnerW * 0.32f), u(bodyCardHdrH));
                _uguiMechNavText.text = _mechCandidates.Count > 0 ? $"{_selectedMechIdx + 1} / {_mechCandidates.Count}" : "0 / 0";
                ApplyUguiSingleLineFit(_uguiMechNavText, uFs12, u(cInnerW * 0.32f));

                float navY = cy + bodyCardHdrH + Mathf.Round(6f * s);
                float navH = Mathf.Round(28f * s);
                float navGap = Mathf.Round(6f * s);
                float navW = (cInnerW - navGap * 2f) / 3f;
                SetRtTopLeft(_uguiMechPrevBtn.gameObject.GetComponent<RectTransform>(), u(pad + cPad), u(navY), u(navW), u(navH));
                SetRtTopLeft(_uguiMechNextBtn.gameObject.GetComponent<RectTransform>(), u(pad + cPad + navW + navGap), u(navY), u(navW), u(navH));
                SetRtTopLeft(_uguiMechRefreshBtn.gameObject.GetComponent<RectTransform>(), u(pad + cPad + (navW + navGap) * 2f), u(navY), u(navW), u(navH));
                _uguiMechPrevText.text = L("< 上一台", "< 上一台", "< Prev");
                _uguiMechNextText.text = L("下一台 >", "下一台 >", "Next >");
                _uguiMechRefreshText.text = L("刷新扫描", "刷新掃描", "Refresh");
                bool canCycle = _mechCandidates.Count > 1;
                _uguiMechPrevBtn.interactable = canCycle;
                _uguiMechNextBtn.interactable = canCycle;

                float cardY = navY + navH + Mathf.Round(8f * s);
                float cardH = Mathf.Round(132f * s);
                SetRtTopLeft(_uguiMechCardRt, u(pad + cPad), u(cardY), u(cInnerW), u(cardH));
                float cardInW = cInnerW - Mathf.Round(16f * s);
                SetRtTopLeft(_uguiMechCardTitleText.gameObject.GetComponent<RectTransform>(), u(Mathf.Round(8f * s)), u(Mathf.Round(8f * s)), u(cardInW), u(Mathf.Round(24f * s)));
                SetRtTopLeft(_uguiMechCardDetailText.gameObject.GetComponent<RectTransform>(), u(Mathf.Round(8f * s)), u(Mathf.Round(36f * s)), u(cardInW), u(Mathf.Round(56f * s)));
                SetRtTopLeft(_uguiMechCardStatusText.gameObject.GetComponent<RectTransform>(), u(Mathf.Round(8f * s)), u(cardH - Mathf.Round(32f * s)), u(cardInW), u(Mathf.Round(24f * s)));

                if (_mechCandidates.Count == 0)
                {
                    if (IsRemoteClientHostMechProxyMode() && !string.IsNullOrEmpty(_pendingRemoteMechQryId))
                    {
                        _uguiMechCardTitleText.text = L("⏳ 正在向房主主机查询全机库列表...", "⏳ 正在向房主主機查詢全機庫列表...", "⏳ Syncing Titan Hangar from Host...");
                        _uguiMechCardDetailText.text = L(
                            "正在检索房主当前地图与绑定基地存档中的待命泰坦机甲，请稍候 1~2 秒...",
                            "正在檢索房主當前地圖與綁定基地存檔中的待命泰坦機甲，請稍候 1~2 秒...",
                            "Scanning Host map and base chunks for standby Titan Mechs...");
                        _uguiMechCardStatusText.text = L("<color=#80D8FF>联机远程检索中...</color>", "<color=#80D8FF>連線遠程檢索中...</color>", "<color=#80D8FF>Querying Host Hangar...</color>");
                    }
                    else
                    {
                        _uguiMechCardTitleText.text = L("未检测到已总装的待命泰坦机甲", "未檢測到已總裝的待命泰坦機甲", "No Standby Titan Mech Found");
                        _uguiMechCardDetailText.text = L(
                            "请先在基地建造【重装泰坦总装龙门架】组装至少一台具备 [躯干 + 下肢 + 炉心] 的泰坦机甲，再通过本呼叫器点刷新召唤！",
                            "請先在基地建造【重裝泰坦總裝龍門架】組裝至少一台具備 [軀幹 + 下肢 + 爐心] 的泰坦機甲，再透過本呼叫器點刷新召喚！",
                            "Build a Heavy Titan Assembly Gantry at your base and assemble a drive-ready Mech (Torso + Legs + Core) first.");
                        _uguiMechCardStatusText.text = L("<color=#FF8A80>无可用空降机甲（无人驾驶的在编机甲才可吊运）</color>", "<color=#FF8A80>無可用空降機甲</color>", "<color=#FF8A80>No unoccupied Titan Mech available</color>");
                    }
                }
                else
                {
                    var mc = _mechCandidates[Mathf.Clamp(_selectedMechIdx, 0, _mechCandidates.Count - 1)];
                    _uguiMechCardTitleText.text = $"<b>{mc.Title}</b>";
                    _uguiMechCardDetailText.text = mc.Detail;
                    _uguiMechCardStatusText.text = $"<color=#80FFAA>位置：{mc.LocationTag}</color>";
                }
                ApplyUguiSingleLineFit(_uguiMechCardTitleText, uFs14, u(cardInW));
                ApplyUguiTextSize(_uguiMechCardDetailText, uFs12);
                ApplyUguiSingleLineFit(_uguiMechCardStatusText, uFs12, u(cardInW));
            }

            // Footer
            int totalLoadItems = CountAllCurrentStagedItems();
            bool hasPayload = totalLoadItems > 0;
            float curModeRem = GetModeCooldownRemaining(_airdropMode);
            bool onCooldown = curModeRem > 0.05f;
            bool podOnGroundBlock = (_airdropMode == AirdropMode.Supply && HasUnexpiredSupplyPodOnGround());
            bool otherModeReady = (_airdropMode == AirdropMode.Supply)
                ? (_airdropTacticalCooldownRemaining <= 0.05f || (hasMechMod && _airdropMechCooldownRemaining <= 0.05f))
                : (_airdropSupplyCooldownRemaining <= 0.05f && !HasUnexpiredSupplyPodOnGround());

            float ftY = bodyY + bodyContentH + Mathf.Round(6f * s);
            SetRtTopLeft(_uguiFooterNoteRt, u(pad), u(ftY), u(innerW), u(ftNoteH));

            if (podOnGroundBlock)
            {
                _uguiFooterNoteText.text = L(
                    "<color=#FFB74D>地面有未返航补给舱（可先切模式二火力，或回箱返航）</color>",
                    "<color=#FFB74D>地面有未返航補給艙（可先切模式二火力，或回箱返航）</color>",
                    "<color=#FFB74D>Supply Pod on ground (switch to Mode 2 or return pod)</color>");
            }
            else if (onCooldown)
            {
                int sec = Mathf.CeilToInt(curModeRem);
                string altHint = otherModeReady
                    ? (_airdropMode == AirdropMode.Supply
                        ? L(" · <color=#80FFAA>其他模式就绪</color>", " · <color=#80FFAA>其他模式就緒</color>", " · <color=#80FFAA>Other Mode Ready</color>")
                        : L(" · <color=#80FFAA>补给模式就绪</color>", " · <color=#80FFAA>補給模式就緒</color>", " · <color=#80FFAA>Mode 1 Ready</color>"))
                    : "";
                _uguiFooterNoteText.text = L(
                    $"<color=#FF7043>冷却中：{sec / 60}分{sec % 60:D2}秒</color>{altHint}",
                    $"<color=#FF7043>冷卻中：{sec / 60}分{sec % 60:D2}秒</color>{altHint}",
                    $"<color=#FF7043>CD: {sec / 60}m {sec % 60:D2}s</color>{altHint}");
            }
            else if (!hasPayload)
            {
                _uguiFooterNoteText.text = _airdropMode == AirdropMode.MechLift
                    ? L("<color=#B0BEC5>请先在基地龙门架组装无人占用机甲后刷新选择</color>", "<color=#B0BEC5>請先在基地龍門架組裝機甲後刷新選擇</color>", "<color=#B0BEC5>Assemble an unoccupied Mech at Base Gantry first</color>")
                    : L("<color=#B0BEC5>右侧左键选数 / 右键直接装舱（点槽位卸回）</color>", "<color=#B0BEC5>右側左鍵選數 / 右鍵直接裝艙（點槽位卸回）</color>", "<color=#B0BEC5>LMB/RMB right items to load (click bay slots to unload)</color>");
            }
            else if (_airdropMode == AirdropMode.Supply)
            {
                _uguiFooterNoteText.text = L(
                    $"<color=#80FFAA>已装 {totalLoadItems} 件 · 占箱 {usedCells}/80格（未投不扣物）</color>",
                    $"<color=#80FFAA>已裝 {totalLoadItems} 件 · 占箱 {usedCells}/80格（未投不扣物）</color>",
                    $"<color=#80FFAA>{totalLoadItems} staged · {usedCells}/80 cells (free until thrown)</color>");
            }
            else if (_airdropMode == AirdropMode.Tactical)
            {
                bool hasStagedTurret = (_tacticalTurretSlot != null && _tacticalTurretSlot.IsValid);
                string rotTip = hasStagedTurret
                    ? L(" · [R] 可转炮塔射界", " · [R] 可轉砲塔射界", " · [R] rotate turret arc")
                    : "";
                _uguiFooterNoteText.text = L(
                    $"<color=#80FFAA>已装战术配置 {totalLoadItems} 件{rotTip}（确认取出信标球）</color>",
                    $"<color=#80FFAA>已裝戰術配置 {totalLoadItems} 件{rotTip}（確認取出信標球）</color>",
                    $"<color=#80FFAA>{totalLoadItems} tactical items staged{rotTip}</color>");
            }
            else
            {
                _uguiFooterNoteText.text = L(
                    "<color=#80FFAA>双天钩重型无人机待命！投出信标后将吊运该机甲直达着陆</color>",
                    "<color=#80FFAA>雙天鉤重型無人機待命！投出信標後將吊運該機甲直達著陸</color>",
                    "<color=#80FFAA>Twin Skycranes Ready! Throw beacon to airlift selected Mech</color>");
            }
            ApplyUguiSingleLineFit(_uguiFooterNoteText, uFs12, u(innerW - 4f * s));

            float actY = ftY + ftNoteH + Mathf.Round(5f * s);
            float clearW = Mathf.Round((innerW - modeGap) * 0.30f);
            float confirmW = (innerW - modeGap) - clearW;
            SetRtTopLeft(_uguiClearBtnRt, u(pad), u(actY), u(clearW), u(actH));
            _uguiClearText.text = _airdropMode == AirdropMode.MechLift ? L("刷新机库", "刷新機庫", "Rescan") : L("清空配装", "清空配裝", "Clear");
            ApplyUguiSingleLineFit(_uguiClearText, uFs13, u(clearW - 8f * s));

            SetRtTopLeft(_uguiConfirmBtnRt, u(pad + clearW + modeGap), u(actY), u(confirmW), u(actH));
            bool readyToArm = hasPayload && !onCooldown && !podOnGroundBlock;
            _uguiConfirmBtn.interactable = readyToArm;
            _uguiConfirmBg.sprite = GetOrCreateNineSliceSprite(readyToArm ? _texBtnWarn : _texBtn, 2f, 2f);
            _uguiConfirmText.text = _airdropMode == AirdropMode.MechLift
                ? L("确定 · 手持机甲空投信标", "確定 · 手持機甲空投信標", "Confirm · Arm Mech Beacon")
                : L("确定 · 手持空投信标球", "確定 · 手持空投信標球", "Confirm · Arm Beacon");
            ApplyUguiSingleLineFit(_uguiConfirmText, uFs13, u(confirmW - 10f * s));
        }

        [HideFromIl2Cpp]
        private List<SourceItem> BuildAirdropWindowSourceList()
        {
            var list = new List<SourceItem>();
            var im = ItemManager.instance;
            string rawQ = (_searchQuery ?? "").Trim();
            string normQ = !string.IsNullOrEmpty(rawQ) ? NormalizeSearchQueryPure(rawQ) : "";

            if (_categorySeenIdSets == null)
            {
                _categorySeenIdSets = new HashSet<int>[9];
                for (int k = 0; k < 9; k++) _categorySeenIdSets[k] = new HashSet<int>();
            }
            else
            {
                for (int k = 0; k < 9; k++) _categorySeenIdSets[k].Clear();
            }

            for (int i = 0; i < _airdropTermItems.Count; i++)
            {
                var g = _airdropTermItems[i];
                if (g == null || g.ItemId < 0) continue;
                int rem = g.TotalCount - CountStagedItemQuantity(g.ItemId);
                if (rem <= 0) continue;

                var attr = g.Attr ?? (im != null ? im.GetItemAttrById(g.ItemId) : null);
                string itemName = !string.IsNullOrEmpty(g.Name) ? g.Name : SafeGetItemName(g.SampleCopy, attr);
                if (!MatchesSearchKeywordOnly(g.ItemId, itemName, attr, rawQ, normQ)) continue;

                int cat = GetCategoryIndex(g.ItemId, attr);
                _categorySeenIdSets[0].Add(g.ItemId);
                if (cat >= 1 && cat <= 8) _categorySeenIdSets[cat].Add(g.ItemId);
                if (_categoryFilter != 0 && cat != _categoryFilter) continue;

                ItemData disp = g.SampleCopy != null ? SafeCopyItemData(g.SampleCopy) : new ItemData { itemId = g.ItemId, durability = 100f };
                if (disp == null) continue;
                disp.itemId = g.ItemId;
                disp.itemNumberFloat = rem;

                list.Add(new SourceItem
                {
                    Item = disp,
                    Owner = null,
                    Container = null,
                    Vehicle = null,
                    Name = itemName,
                    Category = cat,
                    Favorite = _favoriteItemIds.Contains(g.ItemId)
                });
            }

            for (int k = 0; k < 9; k++)
                _categoryTypeCounts[k] = _categorySeenIdSets[k].Count;

            return list;
        }

        [HideFromIl2Cpp]
        private string BuildAirdropTerminalWindowTitle()
        {
            string filterTag = "";
            if (_categoryFilter != 0) filterTag += $"[{GetCategoryShortLabel(_categoryFilter)}]";
            if (!string.IsNullOrWhiteSpace(_searchQuery))
                filterTag += L($"[搜:{_searchQuery.Trim()}]", $"[搜:{_searchQuery.Trim()}]", $"[Q:{_searchQuery.Trim()}]");
            if (!string.IsNullOrEmpty(filterTag)) filterTag += "·";

            string baseTag = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("基地", "基地", "Base");
            if (_windowTotal <= 0)
            {
                return L(
                    $"空投源[{baseTag}]（{_airdropTermTargetCount}箱·{filterTag}空）",
                    $"空投源[{baseTag}]（{_airdropTermTargetCount}箱·{filterTag}空）",
                    $"Airdrop[{baseTag}] ({_airdropTermTargetCount}B · {filterTag}Empty)");
            }
            if (_windowStart == 0 && _windowEnd >= _windowTotal)
            {
                return L(
                    $"空投源[{baseTag}]（{_airdropTermTargetCount}箱·{filterTag}共{_windowTotal}种）",
                    $"空投源[{baseTag}]（{_airdropTermTargetCount}箱·{filterTag}共{_windowTotal}種）",
                    $"Airdrop[{baseTag}] ({_airdropTermTargetCount}B · {filterTag}{_windowTotal} Types)");
            }
            return L(
                $"空投源[{baseTag}]（{_airdropTermTargetCount}箱·{filterTag}第{_windowStart + 1}-{_windowEnd}种/共{_windowTotal}种）",
                $"空投源[{baseTag}]（{_airdropTermTargetCount}箱·{filterTag}第{_windowStart + 1}-{_windowEnd}種/共{_windowTotal}種）",
                $"Airdrop[{baseTag}] ({_airdropTermTargetCount}B · {filterTag}{_windowStart + 1}-{_windowEnd}/{_windowTotal})");
        }

        [HideFromIl2Cpp]
        private int GetAirdropTacticalPriorityScore(int itemId)
        {
            int score;
            return _airdropTacticalScoreById.TryGetValue(itemId, out score) ? score : 0;
        }

        [HideFromIl2Cpp]
        public void NotifyAirdropCollectAllBlocked()
        {
            ShowToast(L(
                "远程空投配装界面的终端仅支持选货装舱，不支持 [F] 全部拾取！请左键选数量，或右键 / Shift+左键装入左侧空投舱。",
                "遠程空投配裝介面的終端僅支援選貨裝艙，不支援 [F] 全部拾取！請左鍵選數量，或右鍵 / Shift+左鍵裝入左側空投艙。",
                "Take All [F] is disabled in Remote Airdrop view. LMB to choose qty, or RMB / Shift+Click to stage into Pod."), 3.0f);
        }

        [HideFromIl2Cpp]
        private AirdropTerminalItemGroup FindAirdropTermGroupById(int itemId)
        {
            for (int i = 0; i < _airdropTermItems.Count; i++)
            {
                var g = _airdropTermItems[i];
                if (g != null && g.ItemId == itemId) return g;
            }
            return null;
        }

        [HideFromIl2Cpp]
        private int ComputeMaxStageableForAirdropItem(AirdropTerminalItemGroup grp, int avail, out string blockReason)
        {
            blockReason = "";
            if (grp == null || avail <= 0)
            {
                blockReason = L("该物品在源基地库存已全部装舱。", "該物品在源基地庫存已全部裝艙。", "All base stock of this item is already staged.");
                return 0;
            }

            if (_airdropMode == AirdropMode.Supply)
            {
                int tier = GetCurrentPodTier();
                int tc, tr, activeSlots;
                string tierLbl;
                GetPodTierLayout(tier, out tc, out tr, out activeSlots, out tierLbl);

                int maxStack = grp.Attr != null ? Mathf.Max(1, grp.Attr.stackNumber) : 1;
                long freeCap = 0;
                int occupiedSlots = 0;
                var baseRects = new List<Vector2Int>(activeSlots);

                for (int i = 0; i < activeSlots; i++)
                {
                    var sl = _supplySlots[i];
                    if (sl == null || !sl.IsValid) continue;
                    occupiedSlots++;
                    baseRects.Add(GetItemPodFootprint(sl.Attr));
                    if (sl.ItemId == grp.ItemId && sl.Count < maxStack)
                        freeCap += (maxStack - sl.Count);
                }

                Vector2Int itemSize = GetItemPodFootprint(grp.Attr);
                int emptySlots = Math.Max(0, activeSlots - occupiedSlots);
                bool podGridBlocked = false;
                if (emptySlots > 0 && freeCap < avail)
                {
                    var testRects = new List<Vector2Int>(baseRects.Count + emptySlots);
                    testRects.AddRange(baseRects);
                    for (int e = 0; e < emptySlots; e++)
                    {
                        testRects.Add(itemSize);
                        if (!CanPackSupplyPodRects(testRects))
                        {
                            podGridBlocked = true;
                            break;
                        }
                        freeCap += maxStack;
                        if (freeCap >= avail) break;
                    }
                }

                int res = (int)Math.Min((long)avail, freeCap);
                if (res <= 0)
                {
                    if (emptySlots <= 0)
                    {
                        blockReason = tier < MAX_POD_TIER
                            ? L($"当前空投舱 ({tierLbl}={activeSlots}槽) 已满！升级空投舱可解锁更多槽位。",
                                $"當前空投艙 ({tierLbl}={activeSlots}槽) 已滿！升級空投艙可解鎖更多槽位。",
                                $"Current Pod ({tierLbl}={activeSlots} slots) is full! Upgrade pod for more slots.")
                            : L($"左侧物资空投舱（{activeSlots}槽）已满！",
                                $"左側物資空投艙（{activeSlots}槽）已滿！",
                                $"All {activeSlots} Supply Pod slots are full!");
                    }
                    else if (podGridBlocked)
                    {
                        blockReason = L(
                            $"落地空投箱 (10×8 = 80格) 空间已满，无法再塞入 {itemSize.x}×{itemSize.y} 物品（已用 {GetCurrentStagedPodCellsUsed()}/80格）！",
                            $"落地空投箱 (10×8 = 80格) 空間已滿，無法再塞入 {itemSize.x}×{itemSize.y} 物品（已用 {GetCurrentStagedPodCellsUsed()}/80格）！",
                            $"Drop Pod (10x8 = 80 cells) lacks space for {itemSize.x}x{itemSize.y} ({GetCurrentStagedPodCellsUsed()}/80 used)!");
                    }
                    else
                    {
                        blockReason = L("左侧物资空投舱已满！", "左側物資空投艙已滿！", "Supply Pod is full!");
                    }
                }
                return res;
            }

            if (grp.IsTurret || grp.IsBattery || grp.IsThrowable) return 1;
            if (grp.IsCompatibleAmmo && _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
            {
                int cap = grp.TurretAmmoCap > 0 ? grp.TurretAmmoCap : 100;
                if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.IsValid && _tacticalAmmoSlot.ItemId == grp.ItemId)
                {
                    int room = Math.Max(0, cap - _tacticalAmmoSlot.Count);
                    if (room <= 0)
                    {
                        blockReason = L($"炮塔弹药槽已装满上限 ({cap})！", $"砲塔彈藥槽已裝滿上限 ({cap})！", $"Turret ammo slot already full ({cap})!");
                        return 0;
                    }
                    return Math.Min(avail, room);
                }
                return Math.Min(avail, cap);
            }

            if (grp.Attr != null && (grp.Attr.TryCast<ItemAttr_Ammo>() != null || grp.Attr.TryCast<ItemAttr_Arrow>() != null))
            {
                if (_tacticalTurretSlot == null || !_tacticalTurretSlot.IsValid)
                {
                    blockReason = L(
                        "请先在中心槽位放入一座【自动炮塔】，再装填对应弹药！",
                        "請先在中心槽位放入一座【自動砲塔】，再裝填對應彈藥！",
                        "Stage a Turret in the Center slot first before loading ammo!");
                    return 0;
                }
                DeployableItem_Turret stagedPt = null;
                try { stagedPt = DeployableItem_Turret.GetPrefabTurret(_tacticalTurretSlot.ItemId); } catch { }
                if (stagedPt != null && stagedPt.ammoKind == DeployableItem_Turret.AmmoKind.Battery)
                {
                    blockReason = L(
                        "当前装入的是纯电池驱动炮塔（激光/电磁），无需装填子弹！请直接配装电池。",
                        "當前裝入的是純電池驅動砲塔（雷射/電磁），無需裝填子彈！請直接配裝電池。",
                        "The staged Laser/Tesla turret runs on battery only and does not take ammo.");
                    return 0;
                }
                blockReason = L(
                    "该弹药口径与当前中心炮塔不匹配！",
                    "該彈藥口徑與當前中心砲塔不匹配！",
                    "This ammo caliber does not match the staged Center Turret!");
                return 0;
            }

            blockReason = L(
                "模式二仅支持：四角放入投掷爆炸物、中心放入自动炮塔，或配齐兼容电池与弹药！",
                "模式二僅支持：四角放入投擲爆炸物、中心放入自動砲塔，或配齊相容電池與彈藥！",
                "Mode 2 only accepts Throwables (corners), Turrets (center), Batteries, or matching Ammo.");
            return 0;
        }

        [HideFromIl2Cpp]
        private bool StageAirdropItemByQuantity(int itemId, int wantedQty, bool allowRebuildNow)
        {
            if (itemId < 0 || wantedQty <= 0) return false;
            var grp = FindAirdropTermGroupById(itemId);
            if (grp == null) return false;

            int avail = grp.TotalCount - CountStagedItemQuantity(grp.ItemId);
            string blockReason;
            int maxTake = ComputeMaxStageableForAirdropItem(grp, avail, out blockReason);
            if (maxTake <= 0)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                if (!string.IsNullOrEmpty(blockReason)) ShowToast(blockReason, 2.5f);
                return false;
            }

            int want = Math.Min(wantedQty, maxTake);
            if (_airdropMode == AirdropMode.Supply)
            {
                int activeSlots = GetActiveSupplySlotCount();
                int maxStack = grp.Attr != null ? Mathf.Max(1, grp.Attr.stackNumber) : 1;
                int rem = want;
                for (int i = 0; i < activeSlots && rem > 0; i++)
                {
                    var sl = _supplySlots[i];
                    if (sl != null && sl.IsValid && sl.ItemId == grp.ItemId && sl.Count < maxStack)
                    {
                        int add = Math.Min(rem, maxStack - sl.Count);
                        sl.Count += add;
                        rem -= add;
                    }
                }
                for (int i = 0; i < activeSlots && rem > 0; i++)
                {
                    var sl = _supplySlots[i];
                    if (sl != null && !sl.IsValid)
                    {
                        int add = Math.Min(rem, maxStack);
                        sl.ItemId = grp.ItemId;
                        sl.Name = grp.Name;
                        sl.Attr = grp.Attr;
                        sl.SampleCopy = grp.SampleCopy;
                        sl.Count = add;
                        rem -= add;
                    }
                }
                int placed = want - rem;
                if (placed <= 0)
                {
                    PlayUiSfx(AudioController.instance?.failedAudioClip);
                    return false;
                }
                SortAndFilterAirdropTermItems();
                _windowDirty = true;
                if (allowRebuildNow && _windowOpen && _isAirdropTerminalSession) RebuildWindow();
                SyncAirdropUguiPanel();
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                SetStatus(L($"已装入空投舱：{grp.Name} x{placed}", $"已裝入空投艙：{grp.Name} x{placed}", $"Staged to Pod: {grp.Name} x{placed}"));
                return true;
            }

            if (grp.IsTurret)
            {
                _tacticalTurretSlot.ItemId = grp.ItemId;
                _tacticalTurretSlot.Name = grp.Name;
                _tacticalTurretSlot.Attr = grp.Attr;
                _tacticalTurretSlot.SampleCopy = grp.SampleCopy;
                _tacticalTurretSlot.Count = 1;
                _tacticalAmmoSlot.Clear();
                UpdateCompatibleAmmoFlagsOnTermItems();
                SortAndFilterAirdropTermItems();
                _windowDirty = true;
                if (allowRebuildNow && _windowOpen && _isAirdropTerminalSession) RebuildWindow();
                SyncAirdropUguiPanel();
                PlayUiSfx(AudioController.instance?.equipClip ?? AudioController.instance?.buttonClickAudioClip);
                SetStatus(L($"已装入中心炮塔：{grp.Name}", $"已裝入中心砲塔：{grp.Name}", $"Staged Center Turret: {grp.Name}"));
                return true;
            }
            if (grp.IsBattery)
            {
                _tacticalBatterySlot.ItemId = grp.ItemId;
                _tacticalBatterySlot.Name = grp.Name;
                _tacticalBatterySlot.Attr = grp.Attr;
                _tacticalBatterySlot.SampleCopy = grp.SampleCopy;
                _tacticalBatterySlot.Count = 1;
                SortAndFilterAirdropTermItems();
                _windowDirty = true;
                if (allowRebuildNow && _windowOpen && _isAirdropTerminalSession) RebuildWindow();
                SyncAirdropUguiPanel();
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                SetStatus(L($"已配装炮塔电池：{grp.Name}", $"已配裝砲塔電池：{grp.Name}", $"Staged Turret Battery: {grp.Name}"));
                return true;
            }
            if (grp.IsCompatibleAmmo && _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
            {
                DeployableItem_Turret pt = null;
                try { pt = DeployableItem_Turret.GetPrefabTurret(_tacticalTurretSlot.ItemId); } catch { }
                int cap = pt != null ? Mathf.Max(1, pt.ammoCapacity) : 100;
                int add = Math.Min(want, cap);
                if (_tacticalAmmoSlot.IsValid && _tacticalAmmoSlot.ItemId == grp.ItemId)
                    _tacticalAmmoSlot.Count = Math.Min(cap, _tacticalAmmoSlot.Count + add);
                else
                {
                    _tacticalAmmoSlot.ItemId = grp.ItemId;
                    _tacticalAmmoSlot.Name = grp.Name;
                    _tacticalAmmoSlot.Attr = grp.Attr;
                    _tacticalAmmoSlot.SampleCopy = grp.SampleCopy;
                    _tacticalAmmoSlot.Count = add;
                }
                SortAndFilterAirdropTermItems();
                _windowDirty = true;
                if (allowRebuildNow && _windowOpen && _isAirdropTerminalSession) RebuildWindow();
                SyncAirdropUguiPanel();
                PlayUiSfx(AudioController.instance?.moveAmmoItemClip ?? AudioController.instance?.buttonClickAudioClip);
                SetStatus(L($"已装填炮塔弹药：{grp.Name} x{_tacticalAmmoSlot.Count}", $"已裝填砲塔彈藥：{grp.Name} x{_tacticalAmmoSlot.Count}", $"Staged Turret Ammo: {grp.Name} x{_tacticalAmmoSlot.Count}"));
                return true;
            }
            if (grp.IsThrowable)
            {
                int targetCorner = -1;
                if (_selectedCornerFocus >= 0 && _selectedCornerFocus < TACTICAL_CORNER_COUNT && !_tacticalCornerSlots[_selectedCornerFocus].IsValid)
                    targetCorner = _selectedCornerFocus;
                else
                {
                    for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                    {
                        if (!_tacticalCornerSlots[c].IsValid) { targetCorner = c; break; }
                    }
                }
                if (targetCorner < 0) targetCorner = Mathf.Clamp(_selectedCornerFocus, 0, TACTICAL_CORNER_COUNT - 1);

                var sl = _tacticalCornerSlots[targetCorner];
                sl.ItemId = grp.ItemId;
                sl.Name = grp.Name;
                sl.Attr = grp.Attr;
                sl.SampleCopy = grp.SampleCopy;
                sl.Count = 1;
                _selectedCornerFocus = (targetCorner + 1) % TACTICAL_CORNER_COUNT;
                SortAndFilterAirdropTermItems();
                _windowDirty = true;
                if (allowRebuildNow && _windowOpen && _isAirdropTerminalSession) RebuildWindow();
                SyncAirdropUguiPanel();
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                SetStatus(L($"已装入战术投掷角：{grp.Name}", $"已裝入戰術投擲角：{grp.Name}", $"Staged Corner Throwable: {grp.Name}"));
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        public void HandleAirdropTerminalLeftClick(BasicItemUI ui, InventoryPanel panel, ItemData item)
        {
            if (item == null || !_isAirdropTerminalSession) return;
            var grp = FindAirdropTermGroupById(item.itemId);
            if (grp == null) return;
            int avail = grp.TotalCount - CountStagedItemQuantity(grp.ItemId);
            string blockReason;
            int maxTake = ComputeMaxStageableForAirdropItem(grp, avail, out blockReason);
            if (maxTake <= 0)
            {
                CloseQuantityPopup();
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                if (!string.IsNullOrEmpty(blockReason)) ShowToast(blockReason, 2.5f);
                return;
            }
            if (maxTake > 1)
            {
                OpenQuantityPopup(QtySourceKind.AirdropTerminal, ui, panel, _windowInv, item, maxTake, maxTake);
                return;
            }
            CloseQuantityPopup();
            StageAirdropItemByQuantity(grp.ItemId, 1, true);
        }

        [HideFromIl2Cpp]
        public bool HandleAirdropTerminalQuickStage(BasicItemUI ui, InventoryPanel panel, ItemData item)
        {
            if (item == null || !_isAirdropTerminalSession) return false;
            var grp = FindAirdropTermGroupById(item.itemId);
            if (grp == null) return false;
            int avail = grp.TotalCount - CountStagedItemQuantity(grp.ItemId);
            string blockReason;
            int maxTake = ComputeMaxStageableForAirdropItem(grp, avail, out blockReason);
            if (maxTake <= 0)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                if (!string.IsNullOrEmpty(blockReason)) ShowToast(blockReason, 2.5f);
                return false;
            }
            int want;
            if (_airdropMode == AirdropMode.Supply)
            {
                int maxStack = grp.Attr != null ? Mathf.Max(1, grp.Attr.stackNumber) : 1;
                want = Math.Min(maxTake, maxStack);
            }
            else
            {
                want = maxTake;
            }
            return StageAirdropItemByQuantity(grp.ItemId, want, true);
        }

        [HideFromIl2Cpp]
        private void ExecuteQuantityStageToAirdropPod()
        {
            if (!_qtyPopupOpen || _qtySourceKind != QtySourceKind.AirdropTerminal)
            {
                CloseQuantityPopup();
                return;
            }
            int targetId = _qtyItemId;
            int qty = Mathf.Clamp(_qtyPopupVal, 1, Mathf.Max(1, _qtyPopupMax));
            CloseQuantityPopup();
            StageAirdropItemByQuantity(targetId, qty, false);
        }

        [HideFromIl2Cpp]
        private void GetAirdropToolbarSummaryLines(out string line1, out string line2)
        {
            string baseTag = !string.IsNullOrEmpty(_boundWorldLabel) ? _boundWorldLabel : L("基地", "基地", "Base");
            int staged = CountAllCurrentStagedItems();
            line1 = L(
                $"<color=#38BDF8>空投源：</color><color=#EAE6DF>{baseTag}</color>",
                $"<color=#38BDF8>空投源：</color><color=#EAE6DF>{baseTag}</color>",
                $"<color=#38BDF8>Source: </color><color=#EAE6DF>{baseTag}</color>");
            if (_airdropMode == AirdropMode.Supply)
            {
                int cells = GetCurrentStagedPodCellsUsed();
                line2 = L(
                    $"<color=#9CA3AF>库存：</color>{_airdropTermTargetCount}箱 / {_windowTotal}种 · {cells}/80格",
                    $"<color=#9CA3AF>庫存：</color>{_airdropTermTargetCount}箱 / {_windowTotal}種 · {cells}/80格",
                    $"<color=#9CA3AF>Stock:</color> {_airdropTermTargetCount}B/{_windowTotal}T · {cells}/80");
            }
            else
            {
                line2 = L(
                    $"<color=#9CA3AF>库存：</color>{_airdropTermTargetCount} 箱 · {_windowTotal} 种 · 已装 {staged}",
                    $"<color=#9CA3AF>庫存：</color>{_airdropTermTargetCount} 箱 · {_windowTotal} 種 · 已裝 {staged}",
                    $"<color=#9CA3AF>Stock: </color>{_airdropTermTargetCount} Box · {_windowTotal} Types · Staged {staged}");
            }
        }

        [HideFromIl2Cpp]
        private float DrawAirdropToolbarControls(float cx, float cy, float cw, float vs, float s)
        {
            float btnH = Mathf.Round(24f * vs);
            float gap = Mathf.Round(3.5f * vs);

            if (GUI.Button(new Rect(cx, cy, cw, btnH), L("刷新远程基地库存", "刷新遠程基地庫存", "Refresh Base Stock"), _btnActionStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                QueueAction(() =>
                {
                    RefreshAirdropTerminalSnapshot();
                    _windowStart = 0;
                    _resetScrollViewTopPending = true;
                    _windowPrevStarts.Clear();
                    PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                    SyncAirdropUguiPanel();
                });
            }
            cy += btnH + gap;

            bool canSwitch = BuildSwitchableBaseList().Count > 1;
            AirdropHomeBaseRecord removableImGui;
            bool canDelete = CanRemoveCurrentBoundHomeBase(out removableImGui);
            bool isConfirmDel = canDelete &&
                _confirmDeleteHomeBaseKey == (removableImGui.GameId + "|" + removableImGui.MapId) &&
                Time.unscaledTime <= _confirmDeleteHomeBaseUntil;
            float splitGap = Mathf.Round(4f * s);
            float swBtnW = canDelete ? Mathf.Round(cw * 0.62f) : cw;
            float delBtnW = canDelete ? (cw - swBtnW - splitGap) : 0f;

            GUI.enabled = canSwitch;
            if (GUI.Button(new Rect(cx, cy, swBtnW, btnH),
                canSwitch
                    ? (canDelete ? L("★ 切换空投源", "★ 切換空投源", "★ Switch Hub") : L("★ 切换空投源基地", "★ 切換空投源基地", "★ Switch Base Hub"))
                    : L("★ 空投源(仅1座)", "★ 空投源(僅1座)", "★ Hub (1 only)"),
                canSwitch ? _btnActiveStyle : _btnStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                QueueAction(() =>
                {
                    CycleBoundHomeBase();
                    SyncAirdropUguiPanel();
                });
            }
            GUI.enabled = true;
            if (canDelete && delBtnW > 10f)
            {
                string delLabel = isConfirmDel
                    ? L("确认移除?", "確認移除?", "Confirm?")
                    : L("删此源", "刪此源", "Unlink");
                if (GUI.Button(new Rect(cx + swBtnW + splitGap, cy, delBtnW, btnH), delLabel, isConfirmDel ? _btnWarnStyle : _btnStyle))
                {
                    _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                    QueueAction(() =>
                    {
                        RequestOrConfirmRemoveCurrentBoundHomeBase();
                    });
                }
            }
            cy += btnH + Mathf.Round(4.5f * vs);

            if (_dividerBoxStyle != null) GUI.Box(new Rect(cx, cy, cw, 1f), "", _dividerBoxStyle);
            cy += Mathf.Round(4.5f * vs);

            Rect cdBtnRect = new Rect(cx, cy, cw, btnH);
            _toolbarAirdropCdBtnRect = cdBtnRect;
            string cdBtnText = L(
                $"冷却档位：物资{_airdropSupplyCooldownMinutes}分 · 火力{_airdropTacticalCooldownMinutes}分",
                $"冷卻檔位：物資{_airdropSupplyCooldownMinutes}分 · 火力{_airdropTacticalCooldownMinutes}分",
                $"Cooldowns: Sup {_airdropSupplyCooldownMinutes}m · Tac {_airdropTacticalCooldownMinutes}m");
            if (GUI.Button(cdBtnRect, cdBtnText, _airdropCooldownPopupOpen ? _btnActiveStyle : _btnStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                if (_airdropCooldownPopupOpen)
                    CloseAirdropCooldownSettingsPopup();
                else
                    OpenAirdropCooldownSettingsPopup(new Vector2(cdBtnRect.x, cdBtnRect.yMin));
            }
            cy += btnH + gap;

            Rect volBtnRect = new Rect(cx, cy, cw, btnH);
            _toolbarDroneAudioBtnRect = volBtnRect;
            if (GUI.Button(volBtnRect, GetDroneAudioToolbarButtonLabel(), _droneAudioPopupOpen ? _btnSmallActiveStyle : _btnActionStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
                if (_droneAudioPopupOpen)
                    CloseDroneAudioSettingsPopup();
                else
                    OpenDroneAudioSettingsPopup(new Vector2(volBtnRect.xMin, volBtnRect.yMin));
            }
            cy += btnH + gap;

            if (GUI.Button(new Rect(cx, cy, cw, btnH), L("关闭空投配装 (ESC)", "關閉空投配裝 (ESC)", "Close Airdrop Panel (ESC)"), _btnStyle))
            {
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                QueueAction(() => CloseAirdropLoadoutWindow());
            }
            cy += btnH + Mathf.Round(4f * vs);
            return cy;
        }

        [HideFromIl2Cpp]
        private void AutoFillTurretBatteryAndAmmo()
        {
            if (!_tacticalTurretSlot.IsValid) return;
            DeployableItem_Turret pt = null;
            try { pt = DeployableItem_Turret.GetPrefabTurret(_tacticalTurretSlot.ItemId); } catch { }
            if (pt == null) return;

            UpdateCompatibleAmmoFlagsOnTermItems();

            bool needBattery = (pt.ammoKind == DeployableItem_Turret.AmmoKind.Battery || pt.energyPerShot > 0.0001f);
            bool needItemAmmo = (pt.ammoKind == DeployableItem_Turret.AmmoKind.Item);

            if (!needBattery && _tacticalBatterySlot.IsValid) _tacticalBatterySlot.Clear();
            if (!needItemAmmo && _tacticalAmmoSlot.IsValid) _tacticalAmmoSlot.Clear();

            bool gotBattery = false;
            bool gotAmmo = false;
            if (needBattery && !_tacticalBatterySlot.IsValid)
            {
                for (int i = 0; i < _airdropTermItems.Count; i++)
                {
                    var g = _airdropTermItems[i];
                    if (g.IsBattery && (g.TotalCount - CountStagedItemQuantity(g.ItemId)) > 0)
                    {
                        _tacticalBatterySlot.ItemId = g.ItemId;
                        _tacticalBatterySlot.Name = g.Name;
                        _tacticalBatterySlot.Attr = g.Attr;
                        _tacticalBatterySlot.SampleCopy = g.SampleCopy;
                        _tacticalBatterySlot.Count = 1;
                        gotBattery = true;
                        break;
                    }
                }
            }
            if (needItemAmmo && !_tacticalAmmoSlot.IsValid)
            {
                int defAmmoId = -1;
                try
                {
                    if (pt.TryCast<DeployableItem_Turret_MachineGun>() != null)
                    {
                        var cals = DeployableItem_Turret_MachineGun.calibers;
                        int defIdx = DeployableItem_Turret_MachineGun.DEFAULT_CALIBER;
                        if (cals != null && defIdx >= 0 && defIdx < cals.Length && cals[defIdx] != null)
                            defAmmoId = cals[defIdx].ammoId;
                    }
                }
                catch { }

                AirdropTerminalItemGroup defAmmo = null;
                int defAvail = 0;
                AirdropTerminalItemGroup bestAmmo = null;
                int bestAvail = 0;
                for (int i = 0; i < _airdropTermItems.Count; i++)
                {
                    var g = _airdropTermItems[i];
                    if (!g.IsCompatibleAmmo) continue;
                    int av = g.TotalCount - CountStagedItemQuantity(g.ItemId);
                    if (av <= 0) continue;
                    if (defAmmoId >= 0 && g.ItemId == defAmmoId && av >= 10)
                    {
                        defAmmo = g;
                        defAvail = av;
                    }
                    if (av > bestAvail)
                    {
                        bestAvail = av;
                        bestAmmo = g;
                    }
                }
                if (defAmmo != null)
                {
                    bestAmmo = defAmmo;
                    bestAvail = defAvail;
                }
                if (bestAmmo != null && bestAvail > 0)
                {
                    int cap = Mathf.Max(1, pt.ammoCapacity);
                    _tacticalAmmoSlot.ItemId = bestAmmo.ItemId;
                    _tacticalAmmoSlot.Name = bestAmmo.Name;
                    _tacticalAmmoSlot.Attr = bestAmmo.Attr;
                    _tacticalAmmoSlot.SampleCopy = bestAmmo.SampleCopy;
                    _tacticalAmmoSlot.Count = Mathf.Min(bestAvail, cap);
                    gotAmmo = true;
                }
            }
            bool gotAny = gotBattery || gotAmmo;
            SortAndFilterAirdropTermItems();
            if (_isAirdropTerminalSession) _windowDirty = true;
            PlayUiSfx(gotAny ? AudioController.instance?.confirmAudioClip : AudioController.instance?.failedAudioClip);

            if (gotAny)
            {
                string detail;
                if (gotBattery && gotAmmo)
                    detail = L($"电池：{_tacticalBatterySlot.Name} + 弹药：{_tacticalAmmoSlot.Name} x{_tacticalAmmoSlot.Count}",
                        $"電池：{_tacticalBatterySlot.Name} + 彈藥：{_tacticalAmmoSlot.Name} x{_tacticalAmmoSlot.Count}",
                        $"Battery: {_tacticalBatterySlot.Name} + Ammo: {_tacticalAmmoSlot.Name} x{_tacticalAmmoSlot.Count}");
                else if (gotBattery)
                    detail = L($"电池：{_tacticalBatterySlot.Name}", $"電池：{_tacticalBatterySlot.Name}", $"Battery: {_tacticalBatterySlot.Name}");
                else
                    detail = L($"弹药：{_tacticalAmmoSlot.Name} x{_tacticalAmmoSlot.Count}", $"彈藥：{_tacticalAmmoSlot.Name} x{_tacticalAmmoSlot.Count}", $"Ammo: {_tacticalAmmoSlot.Name} x{_tacticalAmmoSlot.Count}");
                SetStatus(L("已自动配齐：" + detail, "已自動配齊：" + detail, "Auto-filled " + detail));
            }
            else
            {
                bool missingBat = needBattery && !_tacticalBatterySlot.IsValid;
                bool missingAmmo = needItemAmmo && !_tacticalAmmoSlot.IsValid;
                string failMsg;
                if (missingBat && missingAmmo)
                    failMsg = L("基地仓库中没有可用的配套电池或兼容弹药！", "基地倉庫中沒有可用的配套電池或相容彈藥！", "No compatible battery or ammo found in Base Terminal!");
                else if (missingAmmo)
                    failMsg = L("基地仓库中没有与该炮塔口径匹配的兼容弹药！", "基地倉庫中沒有與該砲塔口徑匹配的相容彈藥！", "No compatible ammo found for this turret in Base Terminal!");
                else if (missingBat)
                    failMsg = L("基地仓库中没有可用的电池！", "基地倉庫中沒有可用的電池！", "No battery found in Base Terminal!");
                else
                    failMsg = L("该炮塔所需电池/弹药已配齐。", "該砲塔所需電池/彈藥已配齊。", "Turret battery/ammo already filled.");
                SetStatus(failMsg);
                if (missingBat || missingAmmo) ShowToast(failMsg, 2.5f);
            }
        }

        [HideFromIl2Cpp]
        private int ClassifyMode2ThrowableKind(AirdropTerminalItemGroup grp, out int subScore)
        {
            subScore = 0;
            if (grp == null) return 0;

            string rawName = ((grp.Name ?? "") + " " + (grp.Attr != null ? (grp.Attr.ItemName ?? "") : "") + " " + (grp.Attr != null ? (grp.Attr.ItemName_EN ?? "") : "")).ToLowerInvariant();
            if (rawName.Contains("医疗") || rawName.Contains("醫療") || rawName.Contains("治疗") || rawName.Contains("治療")
                || rawName.Contains("急救") || rawName.Contains("回血") || rawName.Contains("回复") || rawName.Contains("回復")
                || rawName.Contains("疗伤") || rawName.Contains("療傷") || rawName.Contains("药剂") || rawName.Contains("藥劑")
                || rawName.Contains("medic") || rawName.Contains("heal") || rawName.Contains("cure")
                || rawName.Contains("aid") || rawName.Contains("recovery") || rawName.Contains("stim"))
            {
                subScore = 1000;
                if (rawName.Contains("医疗") || rawName.Contains("醫療") || rawName.Contains("med")) subScore += 200;
                return 2;
            }

            bool isExplicitBomb = rawName.Contains("炸弹") || rawName.Contains("炸彈") || rawName.Contains("炸药") || rawName.Contains("炸藥")
                || rawName.Contains("爆破") || rawName.Contains("地雷") || rawName.Contains("阔剑") || rawName.Contains("闊劍")
                || rawName.Contains("燃烧瓶") || rawName.Contains("燃燒瓶") || rawName.Contains("汽油弹") || rawName.Contains("汽油彈")
                || rawName.Contains("tnt") || rawName.Contains("c4") || rawName.Contains("bomb")
                || rawName.Contains("dynamite") || rawName.Contains("satchel") || rawName.Contains("pipe")
                || rawName.Contains("ied") || rawName.Contains("mine") || rawName.Contains("claymore")
                || rawName.Contains("molotov") || rawName.Contains("napalm") || rawName.Contains("incen") || rawName.Contains("plasma");

            bool isExplicitGrenade = rawName.Contains("手雷") || rawName.Contains("手榴弹") || rawName.Contains("手榴彈")
                || rawName.Contains("grenade") || rawName.Contains("frag") || rawName.Contains("flash")
                || rawName.Contains("smoke") || rawName.Contains("stun") || rawName.Contains("破片");

            bool isLowTactical = rawName.Contains("smoke") || rawName.Contains("flash") || rawName.Contains("stun")
                || rawName.Contains("flare") || rawName.Contains("decoy") || rawName.Contains("烟雾")
                || rawName.Contains("煙霧") || rawName.Contains("闪光") || rawName.Contains("閃光")
                || rawName.Contains("照明") || rawName.Contains("诱饵") || rawName.Contains("誘餌");

            var spec = GetThrowableBlastSpec(grp.ItemId);
            float explodeDmg = 0f;
            bool hasFireBomb = false;
            bool hasAcid = false;
            try
            {
                var prefab = Resources.Load<GameObject>("Item/Throwable/" + grp.ItemId);
                if (prefab != null)
                {
                    try { if (prefab.GetComponent<BasicFireBomb>() != null) hasFireBomb = true; } catch { }
                    BasicGrenade gr = null;
                    try { gr = prefab.GetComponent<BasicGrenade>(); } catch { }
                    if (gr != null && gr.explodePref != null)
                    {
                        BasicExplosion exp = null;
                        try { exp = gr.explodePref.GetComponent<BasicExplosion>(); } catch { }
                        if (exp == null) { try { exp = gr.explodePref.GetComponentInChildren<BasicExplosion>(true); } catch { } }
                        if (exp != null)
                        {
                            explodeDmg = Mathf.Max(explodeDmg, exp.explodeDamage);
                            if (exp.igniteTerrainRate > 0.1f) hasFireBomb = true;
                        }
                        try
                        {
                            var boomer = gr.explodePref.GetComponent<BoomerExplosionEffect>() ?? gr.explodePref.GetComponentInChildren<BoomerExplosionEffect>(true);
                            if (boomer != null) hasAcid = true;
                        }
                        catch { }
                    }
                }
            }
            catch { }

            if (isExplicitBomb || (!isExplicitGrenade && (hasFireBomb || hasAcid || spec.Radius >= 4.2f || explodeDmg >= 120f)))
            {
                subScore = 1000 + Mathf.RoundToInt(Mathf.Min(5000f, explodeDmg)) + Mathf.RoundToInt(spec.Radius * 25f);
                if (isExplicitBomb) subScore += 300;
                if (hasFireBomb && !rawName.Contains("炸") && !rawName.Contains("bomb") && !rawName.Contains("c4") && !rawName.Contains("tnt"))
                    subScore -= 250;
                return 1;
            }

            subScore = (isLowTactical ? 100 : 1000) + Mathf.RoundToInt(Mathf.Min(5000f, explodeDmg)) + Mathf.RoundToInt(spec.Radius * 15f);
            if (!isLowTactical && (rawName.Contains("破片") || rawName.Contains("高爆") || rawName.Contains("frag") || rawName.Contains("he")))
                subScore += 250;
            return 0;
        }

        [HideFromIl2Cpp]
        private void SaveCurrentMode2CornersAsCustomPreset()
        {
            int count = 0;
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                if (_tacticalCornerSlots[c] != null && _tacticalCornerSlots[c].IsValid) count++;
            }
            if (count <= 0)
            {
                string emptyMsg = L("请先在四角至少放入 1 个投掷物，再点【存为自定义】！", "請先在四角至少放入 1 個投擲物，再點【存為自訂】！", "Stage at least 1 corner throwable before saving Custom preset!");
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                SetStatus(emptyMsg);
                ShowToast(emptyMsg, 2.5f);
                return;
            }

            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                var sl = _tacticalCornerSlots[c];
                _tacticalCustomCornerItemIds[c] = (sl != null && sl.IsValid) ? sl.ItemId : -1;
            }
            _tacticalPresetMode = 3;
            SaveNetworkConfig();
            PlayUiSfx(AudioController.instance?.confirmAudioClip ?? AudioController.instance?.buttonClickAudioClip);
            string okMsg = L($"已将当前 {count} 个投掷角存为【自定义】方案！", $"已將當前 {count} 個投擲角存為【自訂】方案！", $"Saved current {count} corner slot(s) as Custom preset!");
            SetStatus(okMsg);
            ShowToast(okMsg, 2.5f);
        }

        [HideFromIl2Cpp]
        private void AutoFillMode2ThrowablesByPreset(int presetMode)
        {
            int pm = Mathf.Clamp(presetMode, 0, 3);
            var availById = new Dictionary<int, int>();
            var groupById = new Dictionary<int, AirdropTerminalItemGroup>();
            for (int i = 0; i < _airdropTermItems.Count; i++)
            {
                var g = _airdropTermItems[i];
                if (g == null || !g.IsThrowable) continue;
                int usedNonCorner = ((_tacticalTurretSlot != null && _tacticalTurretSlot.ItemId == g.ItemId) ? _tacticalTurretSlot.Count : 0)
                    + ((_tacticalBatterySlot != null && _tacticalBatterySlot.ItemId == g.ItemId) ? _tacticalBatterySlot.Count : 0)
                    + ((_tacticalAmmoSlot != null && _tacticalAmmoSlot.ItemId == g.ItemId) ? _tacticalAmmoSlot.Count : 0);
                int av = Mathf.Max(0, g.TotalCount - usedNonCorner);
                availById[g.ItemId] = av;
                groupById[g.ItemId] = g;
            }

            if (pm == 3)
            {
                int configured = 0;
                int availableSlots = 0;
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    int cid = _tacticalCustomCornerItemIds[c];
                    if (cid >= 0) configured++;
                }
                if (configured <= 0)
                {
                    string noCfg = L("尚未保存自定义四角方案！请先手动摆好四角，再点【存为自定义】。", "尚未保存自訂四角方案！請先手動擺好四角，再點【存為自訂】。", "No Custom preset saved yet! Stage throwables in corners and click Save Custom first.");
                    PlayUiSfx(AudioController.instance?.failedAudioClip);
                    SetStatus(noCfg);
                    ShowToast(noCfg, 2.6f);
                    return;
                }

                var simRem = new Dictionary<int, int>(availById);
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    int cid = _tacticalCustomCornerItemIds[c];
                    int rem;
                    if (cid >= 0 && simRem.TryGetValue(cid, out rem) && rem > 0)
                    {
                        availableSlots++;
                        simRem[cid] = rem - 1;
                    }
                }
                if (availableSlots <= 0)
                {
                    string noStock = L("自定义方案中的投掷物在基地仓库均无库存！", "自訂方案中的投擲物在基地倉庫均無庫存！", "None of your saved Custom throwables are in stock at Base Terminal!");
                    PlayUiSfx(AudioController.instance?.failedAudioClip);
                    SetStatus(noStock);
                    ShowToast(noStock, 2.5f);
                    return;
                }

                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) _tacticalCornerSlots[c].Clear();
                int filled = 0;
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    int cid = _tacticalCustomCornerItemIds[c];
                    int rem;
                    AirdropTerminalItemGroup grp;
                    if (cid >= 0 && availById.TryGetValue(cid, out rem) && rem > 0 && groupById.TryGetValue(cid, out grp))
                    {
                        var sl = _tacticalCornerSlots[c];
                        sl.ItemId = grp.ItemId;
                        sl.Name = grp.Name;
                        sl.Attr = grp.Attr;
                        sl.SampleCopy = grp.SampleCopy;
                        sl.Count = 1;
                        availById[cid] = rem - 1;
                        filled++;
                    }
                }
                SortAndFilterAirdropTermItems();
                if (_isAirdropTerminalSession) _windowDirty = true;
                PlayUiSfx(AudioController.instance?.confirmAudioClip ?? AudioController.instance?.buttonClickAudioClip);
                string cMsg = filled < configured
                    ? L($"已按【自定义】装填 {filled}/{configured} 角（部分库存不足）", $"已按【自訂】裝填 {filled}/{configured} 角（部分庫存不足）", $"Filled Custom preset: {filled}/{configured} corner(s) (some out of stock)")
                    : L($"已按【自定义】一键装填 {filled} 个投掷角！", $"已按【自訂】一鍵裝填 {filled} 個投擲角！", $"Quick-filled Custom preset ({filled} corner(s))!");
                SetStatus(cMsg);
                if (filled < configured) ShowToast(cMsg, 2.5f);
                return;
            }

            string[] modeLabels = new string[]
            {
                L("手雷", "手雷", "Grenade"),
                L("炸弹", "炸彈", "Bomb"),
                L("医疗弹", "醫療彈", "Medical")
            };
            var cands = new List<(AirdropTerminalItemGroup Grp, int Avail, int Score)>();
            for (int i = 0; i < _airdropTermItems.Count; i++)
            {
                var g = _airdropTermItems[i];
                if (g == null || !g.IsThrowable) continue;
                int av;
                if (!availById.TryGetValue(g.ItemId, out av) || av <= 0) continue;
                int sc;
                int kind = ClassifyMode2ThrowableKind(g, out sc);
                if (kind == pm) cands.Add((g, av, sc));
            }
            if (cands.Count == 0)
            {
                string emptyKindMsg = L($"基地仓库中没有可用的【{modeLabels[pm]}】类投掷物！", $"基地倉庫中沒有可用的【{modeLabels[pm]}】類投擲物！", $"No available {modeLabels[pm]} throwables in Base Terminal!");
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                SetStatus(emptyKindMsg);
                ShowToast(emptyKindMsg, 2.5f);
                return;
            }

            cands.Sort((a, b) =>
            {
                int cmp = b.Score.CompareTo(a.Score);
                if (cmp != 0) return cmp;
                cmp = b.Avail.CompareTo(a.Avail);
                if (cmp != 0) return cmp;
                return a.Grp.ItemId.CompareTo(b.Grp.ItemId);
            });

            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) _tacticalCornerSlots[c].Clear();
            int idx = 0;
            int candRem = cands[0].Avail;
            int totalFilled = 0;
            string firstChosenName = cands[0].Grp.Name;
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                while (idx < cands.Count && candRem <= 0)
                {
                    idx++;
                    if (idx < cands.Count) candRem = cands[idx].Avail;
                }
                if (idx >= cands.Count) break;
                var grp = cands[idx].Grp;
                var sl = _tacticalCornerSlots[c];
                sl.ItemId = grp.ItemId;
                sl.Name = grp.Name;
                sl.Attr = grp.Attr;
                sl.SampleCopy = grp.SampleCopy;
                sl.Count = 1;
                candRem--;
                totalFilled++;
            }

            SortAndFilterAirdropTermItems();
            if (_isAirdropTerminalSession) _windowDirty = true;
            PlayUiSfx(AudioController.instance?.confirmAudioClip ?? AudioController.instance?.buttonClickAudioClip);
            string okFillMsg = totalFilled < TACTICAL_CORNER_COUNT
                ? L($"已按【{modeLabels[pm]}】装填 {totalFilled}/4 角（仓库同类库存仅 {totalFilled} 个）",
                    $"已按【{modeLabels[pm]}】裝填 {totalFilled}/4 角（倉庫同類庫存僅 {totalFilled} 個）",
                    $"Quick-filled {totalFilled}/4 {modeLabels[pm]} corner(s) (low stock)")
                : L($"已按【{modeLabels[pm]}】填满四角：{firstChosenName}" + (idx > 0 ? L(" 等", " 等", " +") : ""),
                    $"已按【{modeLabels[pm]}】填滿四角：{firstChosenName}" + (idx > 0 ? L(" 等", " 等", " +") : ""),
                    $"Quick-filled all 4 corners ({modeLabels[pm]}): {firstChosenName}" + (idx > 0 ? " +" : ""));
            SetStatus(okFillMsg);
            if (totalFilled < TACTICAL_CORNER_COUNT) ShowToast(okFillMsg, 2.5f);
        }

        [HideFromIl2Cpp]
        private int CountAllCurrentStagedItems()
        {
            if (_airdropMode == AirdropMode.MechLift)
            {
                return (IsTitanMechAvailable() && _mechCandidates.Count > 0 && _selectedMechIdx >= 0 && _selectedMechIdx < _mechCandidates.Count) ? 1 : 0;
            }
            int c = 0;
            if (_airdropMode == AirdropMode.Supply)
            {
                int activeSlots = GetActiveSupplySlotCount();
                for (int i = 0; i < activeSlots; i++)
                    if (_supplySlots[i] != null && _supplySlots[i].IsValid) c += _supplySlots[i].Count;
            }
            else
            {
                for (int i = 0; i < TACTICAL_CORNER_COUNT; i++)
                    if (_tacticalCornerSlots[i] != null && _tacticalCornerSlots[i].IsValid) c += _tacticalCornerSlots[i].Count;
                if (_tacticalTurretSlot != null && _tacticalTurretSlot.IsValid) c += _tacticalTurretSlot.Count;
                if (_tacticalBatterySlot != null && _tacticalBatterySlot.IsValid) c += _tacticalBatterySlot.Count;
                if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.IsValid) c += _tacticalAmmoSlot.Count;
            }
            return c;
        }

        [HideFromIl2Cpp]
        private void ClearCurrentModeStaging()
        {
            if (_airdropMode == AirdropMode.MechLift)
            {
                ScanAvailableTitanMechsForAirlift();
                return;
            }
            if (_airdropMode == AirdropMode.Supply)
            {
                for (int i = 0; i < SUPPLY_SLOT_COUNT; i++) _supplySlots[i]?.Clear();
            }
            else
            {
                for (int i = 0; i < TACTICAL_CORNER_COUNT; i++) _tacticalCornerSlots[i]?.Clear();
                _tacticalTurretSlot?.Clear();
                _tacticalBatterySlot?.Clear();
                _tacticalAmmoSlot?.Clear();
                UpdateCompatibleAmmoFlagsOnTermItems();
            }
        }

        // ==========================================
        // 6. 战术空投信标球 -> 无人机空降 -> 返航/火力炮塔全流程
        // ==========================================
        [HideFromIl2Cpp]
        private bool IsPointerOverUiBlockingBeaconThrow()
        {
            if (Time.unscaledTime < _modUiBlockClickUntil) return true;
            if (_windowOpen || _airdropWindowOpen || _filterWindowOpen || _autoPickupPopupOpen || _airdropCooldownPopupOpen || _droneAudioPopupOpen || _cachedModalCoveringInventoryUi)
                return true;
            try
            {
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy) return true;
            }
            catch { }
            try
            {
                var lp = LootInventoryPanel._instance;
                if (lp != null && lp.gameObject != null && lp.gameObject.activeInHierarchy) return true;
            }
            catch { }
            try
            {
                if (UnityEngine.EventSystems.EventSystem.current != null &&
                    UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject())
                    return true;
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static int WorldAngleToTurretStep16(float angleDeg)
        {
            int raw = Mathf.RoundToInt(-angleDeg / 22.5f);
            return ((raw % 16) + 16) % 16;
        }

        [HideFromIl2Cpp]
        private static float TurretStep16ToCenterAngleDeg(int step16)
        {
            int s = ((step16 % 16) + 16) % 16;
            int dir8 = (s / 2) & 7;
            int half = s & 1;
            return DeployableItem_Turret.DirectionToAngle(dir8) - half * 22.5f;
        }

        [HideFromIl2Cpp]
        private void HideAirdropTurretArcPreview()
        {
            if (!_turretRangePreviewActive) return;
            _turretRangePreviewActive = false;
            try { TurretRangeIndicator.HideDeployPreview(); } catch { }
        }

        [HideFromIl2Cpp]
        private void ArmBeaconAndCloseLoadoutWindow()
        {
            if (CountAllCurrentStagedItems() <= 0 || GetModeCooldownRemaining(_airdropMode) > 0.05f) return;
            if (_airdropMode == AirdropMode.Supply && HasUnexpiredSupplyPodOnGround()) return;
            _airdropWindowOpen = false;
            _isAirdropTerminalSession = false;
            _airdropCooldownPopupOpen = false;
            _droneAudioPopupOpen = false;
            _droneVolDraggingIdx = -1;
            _toolbarAirdropCdBtnRect = new Rect(0, 0, 0, 0);
            _uguiCdPopupBtnGuiRect = new Rect(0, 0, 0, 0);
            SetAirdropUguiVisible(false);
            if (_windowOpen) CloseWindowInternal(true);
            _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
            try { GUIUtility.keyboardControl = 0; } catch { }

            _activeMissionMode = _airdropMode;
            _airdropStage = AirdropStage.Armed;
            _stageElapsed = 0f;
            _turretAimManualLocked = false;

            var p = GameController.instance?.playerCharacter;
            if (p != null)
            {
                _armedHolsteredWeaponPrev = _pendingRestoreHolsteredWeapon ? false : p.holsterWeapon;
                _pendingRestoreHolsteredWeapon = false;
                _armedDidHolsterWeapon = false;
                if (!p.holsterWeapon)
                {
                    try { p.HolsterWeapon(true, false); _armedDidHolsterWeapon = true; } catch { }
                }
                try { p.SetHandPoseOverride(HandSide.Main, HandPoseId.Carry); } catch { }
                UpdateArmedBeaconVisuals(p.transform.position);
            }

            if (_activeMissionMode == AirdropMode.Tactical && _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
            {
                ShowToast(L(
                    "手持火力信标：地面扇形为炮塔射界（默认朝投掷前方迎敌 · 按 [R] 键旋转锁定朝向，[T] 键恢复跟随）",
                    "手持火力信標：地面扇形為砲塔射界（默認朝投擲前方迎敵 · 按 [R] 鍵旋轉鎖定朝向，[T] 鍵恢復跟隨）",
                    "Strike Beacon: Ground cone shows Turret firing arc (faces throw dir · [R] rotate/lock, [T] auto-follow)"
                ), 3.8f);
            }

            PlayUiSfx(AudioController.instance?.equipClip ?? AudioController.instance?.confirmAudioClip);
            var ui = Shortcut_ActiveSkillUI.instance;
            if (ui != null) ui.Refresh();
        }

        [HideFromIl2Cpp]
        private void DisarmAirdropBeacon(bool showToastMsg)
        {
            CleanupArmedVisuals();
            if (_airdropStage == AirdropStage.Armed)
                _airdropStage = AirdropStage.Idle;
            var ui = Shortcut_ActiveSkillUI.instance;
            if (ui != null) ui.Refresh();
            if (showToastMsg)
            {
                PlayUiSfx(AudioController.instance?.cancelAudioClip);
                ShowToast(L(
                    "已收起空投信标球（基地库存与冷却均未消耗）。",
                    "已收起空投信標球（基地庫存與冷卻均未消耗）。",
                    "Beacon disarmed safely (0 items deducted, 0 cooldown)."
                ), 2.5f);
            }
        }

        [HideFromIl2Cpp]
        private void TryThrowArmedBeacon()
        {
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            if (p == null) return;

            Vector2 playerPos = p.transform.position;
            Vector2 targetPos = playerPos + Vector2.right * 3f;
            try
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
                    targetPos = new Vector2(wp.x, wp.y);
                }
            }
            catch { }

            Vector2 delta = targetPos - playerPos;
            float dist = delta.magnitude;
            if (dist < 0.8f) targetPos = playerPos + Vector2.right * 1.5f;
            else if (dist > MAX_BEACON_THROW_DIST) targetPos = playerPos + delta.normalized * MAX_BEACON_THROW_DIST;

            string blockReason;
            if (!CanCallAirdropAtPosition(targetPos, out blockReason))
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(blockReason, 3.2f);
                return;
            }

            if (_activeMissionMode == AirdropMode.Tactical && _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
            {
                if (!_turretAimManualLocked)
                {
                    Vector2 throwVec = targetPos - playerPos;
                    float aimDeg = throwVec.sqrMagnitude > 0.001f ? Mathf.Atan2(throwVec.y, throwVec.x) * Mathf.Rad2Deg : 0f;
                    _turretAimStep16 = WorldAngleToTurretStep16(aimDeg);
                }
                _lockedMissionTurretDir = (_turretAimStep16 / 2) & 7;
                _lockedMissionTurretArcHalf = _turretAimStep16 & 1;
            }
            else
            {
                _lockedMissionTurretDir = 0;
                _lockedMissionTurretArcHalf = 0;
            }

            // 联机客机模式三呼叫机甲：无论目标来自房主全机库或客机跨档老家，一律委托房主原子锁车托管并在落地由房主权威投放
            if (_activeMissionMode == AirdropMode.MechLift && NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
            {
                TryRequestRemoteHostAirdropMechCall(playerPos, targetPos);
                return;
            }

            // 若当前为联机客机且超出房主基地同步范围(140~200m)，改为委托房主原子代扣并发回真品物品后再抛信标起飞
            if (_activeMissionMode != AirdropMode.MechLift && GetBoundLinkMode() == 3 && _hasBoundTerminal)
            {
                var probeTargets = new List<AirdropRemoteContainerTarget>();
                CollectBoundTerminalTargets(probeTargets, null, null);
                if (probeTargets.Count == 0)
                {
                    TryRequestRemoteHostAirdropTake(playerPos, targetPos);
                    return;
                }
            }

            // 真正从基地终端扣取物品并生成飞行保管账单
            if (!CommitBoundTerminalDeductionForMission())
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "基地终端内对应物资不足（可能已在基地被拿走），请重新打开界面确认库存！",
                    "基地終端內對應物資不足（可能已在基地被拿走），請重新打開介面確認庫存！",
                    "Staged items are no longer available in Base Terminal!"
                ), 3.6f);
                DisarmAirdropBeacon(false);
                return;
            }

            FinalizeArmedBeaconLaunch(playerPos, targetPos);
        }

        [HideFromIl2Cpp]
        private void FinalizeArmedBeaconLaunch(Vector2 playerPos, Vector2 targetPos)
        {
            // 清除已预约格子（已真实转入 _escrow*）
            ClearCurrentModeStaging();
            PersistEscrowBackup();

            // 开启当前所投模式在本存档的独立冷却（物资与火力互不影响）
            SyncActiveSaveCooldownContext(false);
            SetModeCooldownRemaining(_activeMissionMode, GetModeCooldownMinutes(_activeMissionMode) * 60f);
            FlushActiveCooldownToSaveMap();
            SaveNetworkConfig();

            Vector2 handWorldStart = playerPos + new Vector2(0f, 0.55f);
            try
            {
                if (_armedHandBeaconGo != null)
                    handWorldStart = _armedHandBeaconGo.transform.position;
            }
            catch { }

            CleanupArmedVisuals();
            _beaconStartPos = handWorldStart;
            _beaconLandPos = targetPos;
            _airdropStage = AirdropStage.BeaconThrowing;
            _stageElapsed = 0f;
            _stageDuration = Mathf.Clamp(0.28f + Vector2.Distance(_beaconStartPos, _beaconLandPos) * 0.015f, 0.28f, 0.50f);

            SpawnBeaconWorldObject(_beaconStartPos);
            PlayWorldSfx(AudioController.instance?.switchClickClip ?? AudioController.instance?.buttonClickAudioClip, playerPos, 0.9f);
            var ui = Shortcut_ActiveSkillUI.instance;
            if (ui != null) ui.Refresh();
        }

        [HideFromIl2Cpp]
        private bool CommitBoundTerminalDeductionForMission()
        {
            _escrowMode1Items.Clear();
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) _escrowCornerThrowables[c] = null;
            _escrowTurretItem = null;
            _escrowBatteryItem = null;
            _escrowAmmoItem = null;

            _hasEscrowOrigin = _hasBoundTerminal;
            _escrowGameId = _boundGameId ?? "";
            _escrowMapId = _boundMapId ?? "";
            _escrowTermKey = _boundTerminalKey ?? "";
            _escrowTermPos = _boundTerminalPos;
            _escrowTermZ = _boundTerminalZ;

            var targets = new List<AirdropRemoteContainerTarget>();
            var touchedUnloaded = new HashSet<ChunkData>();
            var dirtyUnloaded = new HashSet<ChunkData>();
            var allExternalHandles = new HashSet<ExternalDiskChunkHandle>();
            var dirtyExternalChunks = new HashSet<ExternalDiskChunkHandle>();
            CollectBoundTerminalTargets(targets, touchedUnloaded, allExternalHandles);

            _escrowMechValid = false;
            _escrowMechNetId = 0;
            _escrowMechLiveInstanceId = 0;
            _escrowMechInvId = "";
            if (_activeMissionMode == AirdropMode.MechLift)
            {
                if (_mechCandidates.Count == 0 || _selectedMechIdx < 0 || _selectedMechIdx >= _mechCandidates.Count)
                    return false;

                var cand = _mechCandidates[_selectedMechIdx];
                if (cand.SourceKind == 0)
                {
                    var liveList = BasicVehicle.s_liveVehicles;
                    BasicVehicle foundV = null;
                    if (liveList != null)
                    {
                        for (int i = 0; i < liveList.Count; i++)
                        {
                            if (liveList[i] != null && liveList[i].GetInstanceID() == cand.LiveInstanceId)
                            {
                                foundV = liveList[i];
                                break;
                            }
                        }
                    }
                    if (foundV == null || foundV.driverCharacterController != null || foundV.vehicleData?.inventoryData == null)
                        return false;
                    _escrowMechValid = true;
                    _escrowMechNetId = cand.NetId > 0 ? cand.NetId : BridgeGetVehicleNetId(foundV);
                    _escrowMechLiveInstanceId = foundV.GetInstanceID();
                    _escrowMechInvId = foundV.vehicleData.inventoryData.inventoryId;
                    _escrowMechHp = foundV.vehicleBodyWorkHP;
                    _escrowMechFuel = foundV.fuelTankData != null ? foundV.fuelTankData.fuel : 100f;
                    return true;
                }
                else if (cand.SourceKind == 1)
                {
                    var cdm = ChunkDataManager.instance;
                    if (cdm == null) return false;
                    var cc = new Vector2Int(Mathf.RoundToInt(cand.ChunkCoord.x), Mathf.RoundToInt(cand.ChunkCoord.y));
                    ChunkData cd = null;
                    try { cd = cdm.LoadChunkDataFromCache(cc) ?? cdm.LoadChunkData(cc); } catch { cd = null; }
                    if (cd?.vehicleDataList == null) return false;
                    for (int k = cd.vehicleDataList.Count - 1; k >= 0; k--)
                    {
                        var vd = cd.vehicleDataList[k];
                        if (vd?.inventoryData == null) continue;
                        if (string.Equals(vd.inventoryData.inventoryId, cand.InvId, StringComparison.Ordinal))
                        {
                            _escrowMechValid = true;
                            _escrowMechLiveInstanceId = 0;
                            _escrowMechInvId = cand.InvId;
                            _escrowMechHp = cand.Hp;
                            _escrowMechFuel = cand.Fuel;
                            cd.vehicleDataList.RemoveAt(k);
                            touchedUnloaded.Add(cd);
                            dirtyUnloaded.Add(cd);
                            FlushTouchedUnloadedChunks(dirtyUnloaded);
                            return true;
                        }
                    }
                    return false;
                }
                else if (cand.SourceKind == 2 && !string.IsNullOrEmpty(cand.PrimaryChunkPath) && File.Exists(cand.PrimaryChunkPath))
                {
                    try
                    {
                        byte[] raw = File.ReadAllBytes(cand.PrimaryChunkPath);
                        var il2cppBuf = new Il2CppStructArray<byte>(raw);
                        var stream = new Il2CppSystem.IO.MemoryStream(il2cppBuf);
                        ChunkData cd = ZZProtoModel.Deserialize<ChunkData>(stream);
                        if (cd?.vehicleDataList != null)
                        {
                            for (int k = cd.vehicleDataList.Count - 1; k >= 0; k--)
                            {
                                var vd = cd.vehicleDataList[k];
                                if (vd?.inventoryData != null && string.Equals(vd.inventoryData.inventoryId, cand.InvId, StringComparison.Ordinal))
                                {
                                    _escrowMechValid = true;
                                    _escrowMechLiveInstanceId = 0;
                                    _escrowMechInvId = cand.InvId;
                                    _escrowMechHp = cand.Hp;
                                    _escrowMechFuel = cand.Fuel;
                                    cd.vehicleDataList.RemoveAt(k);
                                    var handle = new ExternalDiskChunkHandle
                                    {
                                        Cd = cd,
                                        PrimaryPath = cand.PrimaryChunkPath,
                                        MirrorPath = cand.MirrorChunkPath,
                                        Dirty = true,
                                    };
                                    dirtyExternalChunks.Add(handle);
                                    FlushModifiedExternalDiskChunks(dirtyExternalChunks);
                                    return true;
                                }
                            }
                        }
                    }
                    catch { }
                    return false;
                }
                return false;
            }

            if (_activeMissionMode == AirdropMode.Supply)
            {
                int activeSlots = GetActiveSupplySlotCount();
                var reqById = new Dictionary<int, int>();
                for (int i = 0; i < activeSlots; i++)
                {
                    var sl = _supplySlots[i];
                    if (sl == null || !sl.IsValid) continue;
                    int cur;
                    reqById.TryGetValue(sl.ItemId, out cur);
                    reqById[sl.ItemId] = cur + sl.Count;
                }
                foreach (var kv in reqById)
                {
                    var taken = WithdrawItemsFromBoundTerminal(kv.Key, kv.Value, targets, dirtyUnloaded, dirtyExternalChunks);
                    _escrowMode1Items.AddRange(taken);
                }
                FlushTouchedUnloadedChunks(dirtyUnloaded);
                FlushModifiedExternalDiskChunks(dirtyExternalChunks);
                InvalidateItemCountSnapshot();
                RefreshAllData();
                return _escrowMode1Items.Count > 0;
            }
            else
            {
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    var sl = _tacticalCornerSlots[c];
                    if (sl == null || !sl.IsValid) continue;
                    var t = WithdrawItemsFromBoundTerminal(sl.ItemId, 1, targets, dirtyUnloaded, dirtyExternalChunks);
                    if (t.Count > 0) _escrowCornerThrowables[c] = t[0];
                }
                if (_tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
                {
                    var t = WithdrawItemsFromBoundTerminal(_tacticalTurretSlot.ItemId, 1, targets, dirtyUnloaded, dirtyExternalChunks);
                    if (t.Count > 0) _escrowTurretItem = t[0];
                }
                if (_tacticalBatterySlot != null && _tacticalBatterySlot.IsValid)
                {
                    var t = WithdrawItemsFromBoundTerminal(_tacticalBatterySlot.ItemId, 1, targets, dirtyUnloaded, dirtyExternalChunks);
                    if (t.Count > 0) _escrowBatteryItem = t[0];
                }
                if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.IsValid)
                {
                    var t = WithdrawItemsFromBoundTerminal(_tacticalAmmoSlot.ItemId, _tacticalAmmoSlot.Count, targets, dirtyUnloaded, dirtyExternalChunks);
                    if (t.Count > 0)
                    {
                        var merged = t[0];
                        int total = 0;
                        for (int k = 0; k < t.Count; k++) total += Mathf.Max(1, Mathf.RoundToInt(t[k].itemNumberFloat));
                        merged.itemNumberFloat = total;
                        _escrowAmmoItem = merged;
                    }
                }
                FlushTouchedUnloadedChunks(dirtyUnloaded);
                FlushModifiedExternalDiskChunks(dirtyExternalChunks);
                InvalidateItemCountSnapshot();
                RefreshAllData();

                bool anyCorner = false;
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) if (_escrowCornerThrowables[c] != null) anyCorner = true;
                return anyCorner || _escrowTurretItem != null;
            }
        }

        [HideFromIl2Cpp]
        public bool IsBeaconSuppressingPlayerAttack(HumanCharacterController hcc)
        {
            if (_airdropStage != AirdropStage.Armed && !_pendingRestoreHolsteredWeapon && Time.unscaledTime >= _suppressBeaconWeaponAttackUntil)
                return false;
            var p = GameController.instance?.playerCharacter;
            return p != null && hcc != null && hcc.Pointer == p.Pointer;
        }

        [HideFromIl2Cpp]
        private void UpdatePendingBeaconWeaponRestore(HumanCharacterController p)
        {
            if (!_pendingRestoreHolsteredWeapon) return;
            if (p == null || p.deadFlag)
            {
                _pendingRestoreHolsteredWeapon = false;
                return;
            }
            if (Time.unscaledTime >= _restoreHolsteredWeaponReadyAt && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
            {
                _pendingRestoreHolsteredWeapon = false;
                _suppressBeaconWeaponAttackUntil = Time.unscaledTime + 0.08f;
                try
                {
                    if (p.holsterWeapon) p.RestoreHolsteredWeapon();
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private void UpdateAirdropSystem()
        {
            PumpRemoteHostAirdropNetwork();
            var curPlayer = GameController.instance?.playerCharacter;
            UpdatePendingBeaconWeaponRestore(curPlayer);

            if (!_cachedPlayerAlive)
            {
                if (_airdropStage == AirdropStage.Armed) DisarmAirdropBeacon(false);
                SetAirdropUguiVisible(false);
                return;
            }
            SyncActiveSaveCooldownContext(false);
            SyncAirdropUguiPanel();

            if (_airdropWindowOpen && !_cachedModalCoveringInventoryUi && Input.GetKeyDown(KeyCode.Tab))
            {
                _searchBoxFocused = false;
                try { GUIUtility.keyboardControl = 0; } catch { }
                _suppressCharacterInputUntil = Time.unscaledTime + 0.22f;
                _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
                if (_qtyPopupOpen) CloseQuantityPopup();
                else if (_airdropCooldownPopupOpen) CloseAirdropCooldownSettingsPopup();
                else if (_droneAudioPopupOpen) CloseDroneAudioSettingsPopup();
                else CloseAirdropLoadoutWindow();
                return;
            }

            if (Time.unscaledTime - _lastUnlockSyncTime > 2.5f)
            {
                _lastUnlockSyncTime = Time.unscaledTime;
                UnlockAirdropCallerRecipeForPlayer();
                if (!_oneShotTurretSeedDone) TryProcessOneShotTurretSeedFlag();
                if (!_oneShotMechSeedDone) TryProcessOneShotMechSeedFlag();
                if (_mechSeedProvisionedThisSession && _mechSeedSaveGenAtProvision >= 0)
                {
                    try
                    {
                        var curGd = GameController.instance != null ? GameController.instance.gameData : null;
                        if (curGd != null && curGd.saveGeneration != _mechSeedSaveGenAtProvision)
                        {
                            string cfgDir = Path.GetDirectoryName(ConfigFilePath);
                            if (!string.IsNullOrEmpty(cfgDir))
                            {
                                string mf = Path.Combine(cfgDir, "seed_titan_mech_parts_once.flag");
                                if (File.Exists(mf)) File.Delete(mf);
                            }
                            _mechSeedProvisionedThisSession = false;
                            AETerminalPlugin.LogSource.LogInfo("[SmartTerminal] One-shot Titan Mech seed flag retired after save generation advance.");
                        }
                    }
                    catch { }
                }
                if (IsPlayerEquippingAirdropCaller())
                {
                    var hud = Shortcut_ActiveSkillUI.instance;
                    if (hud != null && (hud.iconImage == null || hud.iconImage.sprite != _airdropCallerSprite))
                        hud.Refresh();
                }
            }

            // 双模式独立冷却同时倒计时：模式一冷却一旦归零，地面未返航补给舱立即自动亮红灯锁定返航
            bool supWasActive = _airdropSupplyCooldownRemaining > 0f;
            bool tactWasActive = _airdropTacticalCooldownRemaining > 0f;
            bool mechWasActive = _airdropMechCooldownRemaining > 0f;
            if (supWasActive)
                _airdropSupplyCooldownRemaining = Mathf.Max(0f, _airdropSupplyCooldownRemaining - Time.deltaTime);
            if (tactWasActive)
                _airdropTacticalCooldownRemaining = Mathf.Max(0f, _airdropTacticalCooldownRemaining - Time.deltaTime);
            if (mechWasActive)
                _airdropMechCooldownRemaining = Mathf.Max(0f, _airdropMechCooldownRemaining - Time.deltaTime);

            bool anyTicked = supWasActive || tactWasActive || mechWasActive;
            bool completedNow = (supWasActive && _airdropSupplyCooldownRemaining <= 0.001f)
                || (tactWasActive && _airdropTacticalCooldownRemaining <= 0.001f)
                || (mechWasActive && _airdropMechCooldownRemaining <= 0.001f);

            if (_airdropSupplyCooldownRemaining <= 0.05f && HasUnexpiredSupplyPodOnGround())
            {
                ExpireAllReturnableSupplyPods(supWasActive);
            }

            int hudSec = GetBothModesBlockedHudSeconds();
            if (hudSec != _lastHudCooldownSec)
            {
                _lastHudCooldownSec = hudSec;
                var ui = Shortcut_ActiveSkillUI.instance;
                if (ui != null && IsPlayerEquippingAirdropCaller()) ui.Refresh();
            }

            if (completedNow || (anyTicked && Time.unscaledTime - _lastCooldownSaveTime > 12f))
            {
                _lastCooldownSaveTime = Time.unscaledTime;
                FlushActiveCooldownToSaveMap();
                SaveNetworkConfig();
            }

            bool armedNow = (_airdropStage == AirdropStage.Armed);
            if (armedNow != _lastHudArmedState)
            {
                _lastHudArmedState = armedNow;
                var ui = Shortcut_ActiveSkillUI.instance;
                if (ui != null && IsPlayerEquippingAirdropCaller()) ui.Refresh();
            }

            UpdateSmokePuffs();
            UpdateMode1DepartingDroneVisual();
            UpdateRemoteMechLiftVisuals();

            var p = GameController.instance?.playerCharacter;
            if (p != null)
            {
                UpdateParkedDronesOnAirdropPads(p);
                var liftedObj = p.liftingTerrainObject;
                if (liftedObj != null && liftedObj.objectData != null && liftedObj.objectData.objectAttrId == CUSTOM_AIRDROP_PAD_ATTR_ID)
                {
                    EnforceAirdropPadBlueprintOrBuiltVisual(liftedObj, true);
                }
            }
            // 地面停放的物资补给舱与模式二火力空投完全解耦：持续维护绿/红状态灯、层级与近距交互，不再因走远 90m 自动触发返航
            PruneDestroyedSupplyPods();
            if (_landedSupplyPods.Count > 0 && p != null)
            {
                bool periodicSync = (Time.unscaledTime - _lastPodLayerSyncTime > 0.5f);
                if (periodicSync) _lastPodLayerSyncTime = Time.unscaledTime;

                float pulseBase = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 4.2f);
                for (int i = 0; i < _landedSupplyPods.Count; i++)
                {
                    var pod = _landedSupplyPods[i];
                    if (pod == null || pod.RootGo == null || pod == _returningPod) continue;
                    bool usePod3D = _enableDrone3DMode && pod.Rig3D != null;
                    pod.Rig3D?.SetActive(usePod3D);
                    if (pod.FallbackBodySr != null && pod.FallbackBodySr.enabled == usePod3D)
                        pod.FallbackBodySr.enabled = !usePod3D;
                    SyncSupplyPodInstanceLayers(pod, periodicSync);
                    if (pod.TopLampGlowSr != null)
                    {
                        pod.TopLampGlowSr.color = pod.ReturnExpired
                            ? new Color(1.0f, 0.18f, 0.16f, 0.58f)
                            : new Color(0.12f, 0.98f, 0.44f, 0.44f * pulseBase + 0.18f);
                    }
                }

                var lp = LootInventoryPanel._instance;
                if (lp != null && lp.gameObject.activeInHierarchy)
                {
                    var openInv = LootInventoryPanel.CurrentOpenInventoryData ?? lp.inventoryData;
                    var openPod = FindSupplyPodByInventory(openInv);
                    if (openPod != null && Vector2.Distance(p.transform.position, openPod.WorldPos) > MAX_PLAYER_INTERACT_DIST + 0.8f)
                    {
                        try { lp.ClosePanel(); } catch { }
                        try
                        {
                            var pp = PlayerPanel._instance;
                            if (pp != null && pp.gameObject.activeInHierarchy) pp.ClosePanel();
                        }
                        catch { }
                        ShowToast(L(
                            "离开【重型空投物资舱】太远，背包与物资舱已自动关闭。",
                            "離開【重型空投物資艙】太遠，背包與物資艙已自動關閉。",
                            "Moved too far from the Supply Pod; panels closed."), 2.4f);
                    }
                }
            }

            if (_airdropStage == AirdropStage.Idle || p == null) return;

            if (_airdropStage == AirdropStage.Armed)
            {
                // 如果玩家脱掉了特殊装备或倒地，自动取消手持信标
                if (!IsPlayerEquippingAirdropCaller() || p.deadFlag)
                {
                    DisarmAirdropBeacon(false);
                    return;
                }
                if (_activeMissionMode == AirdropMode.Tactical && _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
                {
                    if (Input.GetKeyDown(KeyCode.R))
                    {
                        _turretAimManualLocked = true;
                        int stepDelta = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) ? 1 : 2;
                        _turretAimStep16 = (_turretAimStep16 + stepDelta) % 16;
                        PlayUiSfx(AudioController.instance?.switchClickClip ?? AudioController.instance?.buttonClickAudioClip);
                    }
                    else if (_turretAimManualLocked && Input.GetKeyDown(KeyCode.T))
                    {
                        _turretAimManualLocked = false;
                        PlayUiSfx(AudioController.instance?.switchClickClip ?? AudioController.instance?.buttonClickAudioClip);
                        ShowToast(L(
                            "炮塔射界已恢复自动朝向投掷前方",
                            "砲塔射界已恢復自動朝向投擲前方",
                            "Turret arc restored to auto-follow throw direction"
                        ), 1.8f);
                    }
                }
                UpdateArmedBeaconVisuals(p.transform.position);
                if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape))
                {
                    DisarmAirdropBeacon(true);
                    return;
                }
                if (Input.GetMouseButtonDown(0) && !IsPointerOverUiBlockingBeaconThrow())
                {
                    TryThrowArmedBeacon();
                    return;
                }
                return;
            }

            _stageElapsed += Time.deltaTime;

            if (_airdropStage == AirdropStage.BeaconThrowing)
            {
                float t = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.05f, _stageDuration));
                Vector2 flat = Vector2.Lerp(_beaconStartPos, _beaconLandPos, t);
                float arcY = Mathf.Sin(t * Mathf.PI) * 1.45f;
                if (_beaconWorldGo != null)
                    _beaconWorldGo.transform.position = new Vector3(flat.x, flat.y, 0f);
                if (_beaconBallSr != null)
                {
                    _beaconBallSr.transform.localPosition = new Vector3(0f, arcY, 0f);
                    _beaconBallSr.transform.Rotate(0f, 0f, -540f * Time.deltaTime);
                }
                if (_beaconShadowSr != null)
                {
                    float sc = Mathf.Lerp(1.0f, 0.55f, Mathf.Sin(t * Mathf.PI));
                    _beaconShadowSr.transform.localScale = new Vector3(sc, sc * 0.5f, 1f);
                }
                if (t >= 1f)
                {
                    if (_beaconBallSr != null)
                    {
                        _beaconBallSr.transform.localPosition = Vector3.zero;
                        _beaconBallSr.transform.localRotation = Quaternion.identity;
                    }
                    ActivateBeaconSkyBeamAndSmoke();
                    if (_activeMissionMode == AirdropMode.Tactical)
                    {
                        SpawnMode2BlastWarningZones(_beaconLandPos);
                    }
                    int linkMode;
                    float totalWait = ComputeAirdropFlightEtaSeconds(_beaconLandPos, out linkMode, _activeMissionMode);
                    float distFromBase = Vector2.Distance(_beaconLandPos, _boundTerminalPos);
                    _airdropStage = AirdropStage.BeaconWaiting;
                    _stageElapsed = 0f;
                    _stageDuration = Mathf.Max(2.5f, totalWait - 1.35f);
                    PlayWorldSfx(AudioController.instance?.metalAudioClip ?? AudioController.instance?.notificationClip, _beaconLandPos, 0.9f);
                    string distInfo = linkMode == 2
                        ? L("跨存档次元连线", "跨存檔次元連線", "Cross-Save Link")
                        : (linkMode == 1 ? L("跨海域远洋连线", "跨海域遠洋連線", "Cross-Island Link") : L($"距基地 {distFromBase:F0}m", $"距基地 {distFromBase:F0}m", $"{distFromBase:F0}m from Base"));
                    ShowToast(L(
                        $"信标激活！{distInfo}，重型无人机约 {totalWait:F1} 秒后抵达空降点！",
                        $"信標激活！{distInfo}，重型無人機約 {totalWait:F1} 秒後抵達空降點！",
                        $"Beacon deployed ({distInfo}) — Heavy Drone arriving in {totalWait:F1}s!"
                    ), 3.6f);
                }
            }
            else if (_airdropStage == AirdropStage.BeaconWaiting)
            {
                PulseBeaconLaserAndSpawnSmoke();
                if (_activeMissionMode == AirdropMode.Tactical)
                    UpdateWarningRingPulse(false, 0f);
                if (_stageElapsed >= _stageDuration)
                {
                    BeginHeavyDroneApproach();
                }
            }
            else if (_airdropStage == AirdropStage.DroneApproaching)
            {
                PulseBeaconLaserAndSpawnSmoke();
                if (_activeMissionMode == AirdropMode.Tactical)
                    UpdateWarningRingPulse(false, 0f);
                float t = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration));
                float ease = 1f - (1f - t) * (1f - t);
                Vector2 pos = Vector2.Lerp(_droneStartPos, _droneHoverPos, ease);
                float approachH = _activeMissionMode == AirdropMode.MechLift ? 12.2f : 3.2f;
                if (_activeMissionMode == AirdropMode.MechLift)
                {
                    _slungMechCurrentLocalY = 10.55f;
                }
                UpdateHeavyDroneTransform(pos, approachH);

                if (t >= 1f)
                {
                    DestroyBeaconVisuals();
                    if (_activeMissionMode == AirdropMode.Supply)
                    {
                        LandMode1SupplyPod();
                    }
                    else if (_activeMissionMode == AirdropMode.MechLift)
                    {
                        _airdropStage = AirdropStage.Mode3WinchLowering;
                        _stageElapsed = 0f;
                        _stageDuration = 0.78f;
                        _mechDropTrailNextAt = 0f;
                        for (int c = 0; c < _mechHoistCables.Length; c++)
                        {
                            if (_mechHoistCables[c] != null && _mechHoistCables[c].gameObject != null)
                                _mechHoistCables[c].gameObject.SetActive(false);
                        }
                        PlayWorldSfx(AudioController.instance?.airpressureClip ?? AudioController.instance?.deployClip, _beaconLandPos, 0.95f);
                    }
                    else
                    {
                        _airdropStage = AirdropStage.Mode2Warning;
                        _stageElapsed = 0f;
                        _stageDuration = 0.65f;
                        if (_mode2BlastZones.Count == 0)
                            SpawnMode2BlastWarningZones(_beaconLandPos);
                        PlayWorldSfx(AudioController.instance?.warningClip, _beaconLandPos, 0.95f);
                    }
                }
            }
            else if (_airdropStage == AirdropStage.Mode3WinchLowering)
            {
                float t = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration));
                // Gravity cubic drop from high-altitude twin skycranes straight into crater impact
                _slungMechCurrentLocalY = Mathf.Lerp(10.55f, 0.0f, t * t * t);
                UpdateHeavyDroneTransform(_droneHoverPos, 12.2f);
                if (Time.unscaledTime >= _mechDropTrailNextAt)
                {
                    _mechDropTrailNextAt = Time.unscaledTime + 0.055f;
                    Vector2 trailPos = _beaconLandPos + new Vector2(UnityEngine.Random.Range(-0.35f, 0.35f), _slungMechCurrentLocalY + 0.35f);
                    SpawnSingleSmokePuff(trailPos,
                        new Vector2(UnityEngine.Random.Range(-0.55f, 0.55f), UnityEngine.Random.Range(1.2f, 2.5f)),
                        0.72f, new Color(0.84f, 0.87f, 0.90f, 0.58f));
                }
                if (t >= 1f)
                {
                    if (_escrowMechValid)
                    {
                        var curP = GameController.instance?.playerCharacter;
                        int dropZ = (curP != null && curP.characterData != null) ? (int)curP.characterData.zLevel : 0;
                        if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                        {
                            if (!string.IsNullOrEmpty(_clientActiveMechCallId))
                            {
                                string dropReqId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
                                string dropPayload = string.Format(CultureInfo.InvariantCulture, "{0}^{1:F2}^{2:F2}^{3}",
                                    _clientActiveMechCallId, _beaconLandPos.x, _beaconLandPos.y, dropZ);
                                SendAirdropNetChunked("AD_MDROP", dropReqId, "", dropPayload);
                            }
                            _clientActiveMechCallId = "";
                        }
                        else
                        {
                            BridgeDeployMechAuthoritative(_beaconLandPos, dropZ, _escrowMechNetId, _escrowMechLiveInstanceId, _escrowMechInvId, _escrowMechHp, _escrowMechFuel);
                        }
                    }
                    _escrowMechValid = false;
                    _escrowMechNetId = 0;
                    if (_airdropMechSlungGo != null)
                    {
                        BridgeDestroySlungMech3D(_airdropMechSlungGo);
                        _airdropMechSlungGo = null;
                    }
                    for (int c = 0; c < _mechHoistCables.Length; c++)
                    {
                        if (_mechHoistCables[c] != null && _mechHoistCables[c].gameObject != null)
                            _mechHoistCables[c].gameObject.SetActive(false);
                    }
                    PlayWorldSfx(AudioController.instance?.airpressureClip ?? AudioController.instance?.deployClip, _beaconLandPos, 0.96f);
                    for (int i = 0; i < 16; i++)
                    {
                        float a = (i / 16f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.18f, 0.18f);
                        Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.68f);
                        SpawnSingleSmokePuff(_beaconLandPos + dir * UnityEngine.Random.Range(0.4f, 1.5f),
                            dir * UnityEngine.Random.Range(1.8f, 4.6f) + Vector2.up * UnityEngine.Random.Range(0.25f, 0.95f),
                            UnityEngine.Random.Range(0.95f, 1.45f), new Color(0.76f, 0.72f, 0.66f, 0.84f));
                    }
                    ShowToast(L(
                        "● 泰坦陨落！重装泰坦高空砸地重创周围敌军，走近按 [F] 即可登舱出战！",
                        "● 泰坦隕落！重裝泰坦高空砸地重創周圍敵軍，走近按 [F] 即可登艙出戰！",
                        "● TITANFALL! Mech slammed onto the zone — approach and press [F] to board!"
                    ), 4.4f);
                    _mode1DroneDeparting = true;
                    _mode1DroneDepartElapsed = 0f;
                    _mode1DroneDepartDuration = 1.25f;
                    _airdropStage = AirdropStage.Idle;
                    var hudUi = Shortcut_ActiveSkillUI.instance;
                    if (hudUi != null && IsPlayerEquippingAirdropCaller()) hudUi.Refresh();
                }
            }
            else if (_airdropStage == AirdropStage.Mode1Returning)
            {
                if (_returningPod == null || _returningPod.RootGo == null)
                {
                    CompleteSupplyPodReturnFlight();
                    return;
                }
                // Phase: 0..0.45 fly in to pod, 0.45..1.0 lift pod and fly off-screen
                float t = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration));
                if (t < 0.45f)
                {
                    float u = t / 0.45f;
                    Vector2 pos = Vector2.Lerp(_droneStartPos, _returningPod.WorldPos, 1f - (1f - u) * (1f - u));
                    UpdateHeavyDroneTransform(pos, 3.0f);
                    SetHeavyDroneSlungPodVisible(false);
                }
                else
                {
                    float u = (t - 0.45f) / 0.55f;
                    Vector2 pos = Vector2.Lerp(_returningPod.WorldPos, _droneExitPos, u * u);
                    float liftY = u * 4.5f;
                    UpdateHeavyDroneTransform(pos, 3.0f + liftY);
                    if (_returningPod.RootGo.activeSelf)
                        _returningPod.RootGo.SetActive(false);
                    SetHeavyDroneSlungPodVisible(true);
                }

                if (t >= 1f)
                {
                    CompleteSupplyPodReturnFlight();
                }
            }
            else if (_airdropStage == AirdropStage.Mode2Warning)
            {
                UpdateWarningRingPulse(false, 0f);
                UpdateHeavyDroneTransform(_droneHoverPos, 3.2f);
                if (_stageElapsed >= _stageDuration)
                {
                    if (!_mode2ThrowablesLaunched)
                    {
                        _mode2ThrowablesLaunched = true;
                        LaunchMode2CornerThrowables();
                    }
                    _airdropStage = AirdropStage.Mode2PostThrowWait;
                    _stageElapsed = 0f;
                    _mode2PostLaunchElapsed = 0f;
                    _stageDuration = Mathf.Clamp(_mode2MaxDetonateWait + 0.25f, 1.2f, 6.5f);
                }
            }
            else if (_airdropStage == AirdropStage.Mode2PostThrowWait)
            {
                _mode2PostLaunchElapsed += Time.deltaTime;
                UpdateWarningRingPulse(true, _mode2PostLaunchElapsed);
                UpdateHeavyDroneTransform(_droneHoverPos, Mathf.Lerp(3.2f, 2.0f, Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration))));
                if (_stageElapsed >= _stageDuration)
                {
                    DestroyWarningRing();
                    DeployOrDropMode2CenterTurret();
                    SetHeavyDroneSlungPodVisible(false);
                    _pendingEscrowRecovery.Clear();
                    PersistEscrowBackup();
                    _airdropStage = AirdropStage.DroneDeparting;
                    _stageElapsed = 0f;
                    _stageDuration = 1.15f;
                }
            }
            else if (_airdropStage == AirdropStage.DroneDeparting)
            {
                float t = Mathf.Clamp01(_stageElapsed / Mathf.Max(0.1f, _stageDuration));
                Vector2 pos = Vector2.Lerp(_droneHoverPos, _droneExitPos, t * t);
                UpdateHeavyDroneTransform(pos, 2.8f + t * 5.0f);
                if (t >= 1f)
                {
                    DestroyHeavyDrone();
                    _airdropStage = AirdropStage.Idle;
                }
            }
        }

        [HideFromIl2Cpp]
        private void BeginHeavyDroneApproach()
        {
            Vector2 dirFromBase = (_boundTerminalPos - _beaconLandPos);
            if (dirFromBase.sqrMagnitude < 4f) dirFromBase = new Vector2(-1f, 0.65f);
            else dirFromBase.Normalize();

            _droneStartPos = _beaconLandPos + dirFromBase * 28f;
            _droneHoverPos = _beaconLandPos;
            _droneExitPos = _beaconLandPos - dirFromBase * 30f;
            _mode2ThrowablesLaunched = false;
            _mode1DroneDeparting = false;

            bool useGunship = (_activeMissionMode == AirdropMode.Tactical);
            bool carryPod = (_activeMissionMode == AirdropMode.Supply);
            bool isMechLift = (_activeMissionMode == AirdropMode.MechLift);
            SpawnHeavyDrone(_droneStartPos, carryPod, useGunship, isMechLift);
            _airdropStage = AirdropStage.DroneApproaching;
            _stageElapsed = 0f;
            _stageDuration = 1.35f;

            if (isMechLift && AETerminalDirectNet.IsOnline())
            {
                string visReqId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
                string visPayload = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:F2}^{1:F2}^{2:F2}^{3:F2}^{4:F2}^{5:F2}^1.35^0.78^1.25^{6}",
                    _droneStartPos.x, _droneStartPos.y,
                    _droneHoverPos.x, _droneHoverPos.y,
                    _droneExitPos.x, _droneExitPos.y,
                    EncodeBase64Utf8(_escrowMechInvId ?? ""));
                SendAirdropNetChunked("AD_MVIS", visReqId, _aeNetSessionTag, visPayload);
            }
        }

        [HideFromIl2Cpp]
        private void LandMode1SupplyPod()
        {
            ExpireAllReturnableSupplyPods(false);
            EnsureAirdropWorldSprites();

            var podInv = new InventoryData();
            podInv.inventorySize = new Vector2Int(10, 8);
            podInv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
            podInv.inventoryTitleName = L("重型空投物资舱（绿灯可装仓返航）", "重型空投物資艙（綠燈可裝倉返航）", "Heavy Supply Pod (Green · Returnable)");
            podInv.disableStack = false;
            podInv.canHoldLiqiud = true;

            var im = ItemManager.instance;
            if (_escrowMode1Items.Count > 1)
            {
                _escrowMode1Items.Sort((a, b) =>
                {
                    if (ReferenceEquals(a, b)) return 0;
                    if (a == null) return 1;
                    if (b == null) return -1;
                    Vector2Int sa = GetItemPodFootprint(im != null ? im.GetItemAttrById(a.itemId) : null);
                    Vector2Int sb = GetItemPodFootprint(im != null ? im.GetItemAttrById(b.itemId) : null);
                    int cmpArea = (sb.x * sb.y).CompareTo(sa.x * sa.y);
                    if (cmpArea != 0) return cmpArea;
                    int cmpMax = Mathf.Max(sb.x, sb.y).CompareTo(Mathf.Max(sa.x, sa.y));
                    if (cmpMax != 0) return cmpMax;
                    return a.itemId.CompareTo(b.itemId);
                });
            }

            var overflow = new List<ItemData>();
            for (int i = 0; i < _escrowMode1Items.Count; i++)
            {
                var it = _escrowMode1Items[i];
                if (it == null || it.itemNumberFloat <= 0.0001f) continue;
                var copy = SafeCopyItemData(it);
                if (copy == null) continue;
                if (copy.inventoryData == null && !HasNestedItems(copy))
                    TopUpExistingStacks(podInv, copy, null, null);
                if (copy.itemNumberFloat > 0.0001f && !TryPlaceNoStack(podInv, copy))
                    overflow.Add(copy);
            }
            _escrowMode1Items.Clear();
            _pendingEscrowRecovery.Clear();
            PersistEscrowBackup();

            if (overflow.Count > 0)
            {
                var gc = GameController.instance;
                var p = gc?.playerCharacter;
                InIntentionalPlayerDropDepth++;
                try
                {
                    for (int i = 0; i < overflow.Count; i++)
                        DropSingleOverflowItemAtFeet(gc, p, overflow[i], _beaconLandPos, 0);
                }
                finally { InIntentionalPlayerDropDepth--; }
            }

            var podGo = new GameObject("AE_AirdropSupplyPod");
            podGo.hideFlags = HideFlags.HideAndDontSave;
            podGo.layer = ResolveSolidObstacleLayer();
            podGo.transform.position = new Vector3(_beaconLandPos.x, _beaconLandPos.y, 0f);

            var fbGo = new GameObject("Body2DFallback");
            fbGo.transform.SetParent(podGo.transform, false);
            var fallbackSr = fbGo.AddComponent<SpriteRenderer>();
            fallbackSr.sprite = _supplyPodSprite;

            var shGo = new GameObject("Shadow");
            shGo.transform.SetParent(podGo.transform, false);
            shGo.transform.localPosition = new Vector3(0f, -0.32f, 0f);
            shGo.transform.localScale = new Vector3(1.28f, 0.78f, 1f);
            var shSr = shGo.AddComponent<SpriteRenderer>();
            shSr.sprite = _heavyDroneShadowSprite;
            shSr.color = new Color(1f, 1f, 1f, 0.65f);

            var lampGo = new GameObject("TopLampGlow");
            lampGo.transform.SetParent(podGo.transform, false);
            lampGo.transform.localPosition = new Vector3(0f, 0.92f, 0f);
            lampGo.transform.localScale = new Vector3(0.65f, 0.45f, 1f);
            var lampSr = lampGo.AddComponent<SpriteRenderer>();
            lampSr.sprite = _smokePuffSprite;
            lampSr.color = new Color(0.12f, 0.98f, 0.44f, 0.58f);

            var rig3D = Drone3DRigInstance.TryCreate(
                "supply_pod",
                "wasteland_olive",
                podGo.transform,
                worldQuadSize: 2.35f,
                orthoHalfSize: 1.15f,
                camFocusOffsetY: 0.36f,
                rtPixels: 224,
                renderInterval: 0.08f,
                quadLocalPos: new Vector3(0f, 0.42f, 0f));
            if (rig3D != null)
            {
                bool usePod3D = _enableDrone3DMode;
                fallbackSr.enabled = !usePod3D;
                rig3D.SetStatusLampExpired(false, false);
                rig3D.UpdatePoseAndRender(new Vector2(0.55f, -0.83f), 0f, 0f, 0f, 0f, true, Time.unscaledTime, true);
                rig3D.SetActive(usePod3D);
            }

            var col = podGo.AddComponent<BoxCollider2D>();
            col.isTrigger = false;
            col.size = new Vector2(1.26f, 0.94f);
            col.offset = new Vector2(0f, 0.04f);
            PushPlayerOutOfSupplyPodFootprint(_beaconLandPos);

            var pod = new LandedSupplyPodInstance
            {
                RootGo = podGo,
                FallbackBodySr = fallbackSr,
                ShadowSr = shSr,
                TopLampGlowSr = lampSr,
                Rig3D = rig3D,
                Inventory = podInv,
                WorldPos = _beaconLandPos,
                ReturnExpired = false,
                HasOrigin = _hasEscrowOrigin,
                OriginGameId = _escrowGameId ?? "",
                OriginMapId = _escrowMapId ?? "",
                OriginTermKey = _escrowTermKey ?? "",
                OriginTermPos = _escrowTermPos,
                OriginTermZ = _escrowTermZ
            };
            _landedSupplyPods.Add(pod);

            SyncSupplyPodInstanceLayers(pod, true);
            _lastPodLayerSyncTime = Time.unscaledTime;

            RegisterSupplyPodInteractions(pod);
            PlayWorldSfx(AudioController.instance?.airpressureClip ?? AudioController.instance?.deployClip, pod.WorldPos, 0.95f);

            for (int i = 0; i < 6; i++)
                SpawnSingleSmokePuff(pod.WorldPos + new Vector2(UnityEngine.Random.Range(-0.8f, 0.8f), UnityEngine.Random.Range(-0.4f, 0.4f)),
                    new Vector2(UnityEngine.Random.Range(-1.2f, 1.2f), UnityEngine.Random.Range(0.2f, 1.0f)), 1.0f, new Color(0.75f, 0.72f, 0.68f, 0.72f));

            ShowToast(L(
                "● 重型物资补给舱已着陆（顶部绿灯）！冷却结束前可装入战利品按 [Z] / 点【▲ 装仓返航】寄回基地，冷却结束后将自动亮红灯锁定返航。",
                "● 重型物資補給艙已著陸（頂部綠燈）！冷卻結束前可裝入戰利品按 [Z] / 點【▲ 裝倉返航】寄回基地，冷卻結束後將自動亮紅燈鎖定返航。",
                "● Heavy Supply Pod landed (GREEN light)! Pack loot & press [Z] / [▲ Return Pod] before cooldown ends (turns RED afterward)."
            ), 4.5f);

            _hasEscrowOrigin = false;

            if (_airdropDroneGo != null)
            {
                SetHeavyDroneSlungPodVisible(false);
                _mode1DroneDeparting = true;
                _mode1DroneDepartElapsed = 0f;
                _mode1DroneDepartDuration = 1.15f;
            }
            _airdropStage = AirdropStage.Idle;
            PersistEscrowBackup();
            var hudUi = Shortcut_ActiveSkillUI.instance;
            if (hudUi != null && IsPlayerEquippingAirdropCaller()) hudUi.Refresh();
        }

        [HideFromIl2Cpp]
        private void RegisterSupplyPodInteractions(LandedSupplyPodInstance pod)
        {
            if (pod == null || pod.RootGo == null || InteractManager.instance == null) return;
            var iod = new InteractObjectData();
            iod.interactObject = pod.RootGo;
            iod.interactType = InteractType.TerrainObject;
            iod.interactRange = 3.8f;
            iod.maxPlayerInteractRange = 4.2f;
            iod.mouseInteractRange = 4.0f;
            iod.inSightInteractFlag = false;
            iod.outOfRangeHint = false;
            iod.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();

            var capturedPod = pod;
            pod.OpenAction = (Action<Il2CppSystem.Object>)(_ => { OpenLandedSupplyPod(capturedPod); });
            pod.ReturnAction = (Action<Il2CppSystem.Object>)(_ => { TriggerSupplyPodReturnFlight(capturedPod); });

            var dOpen = new InteractData();
            dOpen.interactStr = L("打开重型空投物资舱", "打開重型空投物資艙", "Open Supply Pod");
            dOpen.interactButtonName = GetInteractButtonName();
            dOpen.holdingTime = 0f;
            dOpen.interactObjectTemp = pod.RootGo;
            dOpen.interactAction = pod.OpenAction;
            iod.interactDataList.Add(dOpen);
            pod.OpenInteractData = dOpen;

            var dRet = new InteractData();
            dRet.interactStr = L("▲ 装仓返航（无人机运回基地终端）", "▲ 裝倉返航（無人機運回基地終端）", "▲ Return Pod to Base Terminal");
            dRet.interactButtonName = GetDismantleButtonName();
            dRet.holdingTime = 0.6f;
            dRet.interactObjectTemp = pod.RootGo;
            dRet.interactAction = pod.ReturnAction;
            iod.interactDataList.Add(dRet);
            pod.ReturnInteractData = dRet;

            pod.InteractObjData = iod;
            InteractManager.instance.AddInteractObjectData(iod);
        }

        [HideFromIl2Cpp]
        private void OpenLandedSupplyPod(LandedSupplyPodInstance pod = null)
        {
            if (pod == null) pod = GetActiveReturnableSupplyPod();
            if (pod == null && _landedSupplyPods.Count > 0) pod = _landedSupplyPods[_landedSupplyPods.Count - 1];
            if (pod == null || pod.RootGo == null || pod.Inventory == null) return;
            try
            {
                if (_windowOpen) CloseWindowInternal(true);
                _airdropWindowOpen = false;
                _isAirdropTerminalSession = false;

                var pp = PlayerPanel.instance;
                if (pp != null) pp.OpenPanel();

                var lp = LootInventoryPanel.instance;
                if (lp != null)
                {
                    string panelTitle = !pod.ReturnExpired
                        ? L("重型空投物资舱（绿灯 · 可点【▲ 装仓返航】）", "重型空投物資艙（綠燈 · 可點【▲ 裝倉返航】）", "Supply Pod (Green · Returnable)")
                        : L("重型空投物资舱（红灯已过期 · 仅限取回）", "重型空投物資艙（紅燈已過期 · 僅限取回）", "Supply Pod (Red · Loot Only)");
                    lp.OpenPanel(pod.Inventory, panelTitle, null);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void TriggerSupplyPodReturnFlight(LandedSupplyPodInstance pod = null)
        {
            if (pod == null) pod = GetActiveReturnableSupplyPod();
            if (pod == null || pod.RootGo == null || pod.Inventory == null) return;
            if (pod.ReturnExpired)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "该空投物资舱返航窗口已过期（红灯），无法再返航！请直接取出舱内剩余物资。",
                    "該空投物資艙返航窗口已過期（紅燈），無法再返航！請直接取出艙內剩餘物資。",
                    "This Supply Pod's return window expired (Red Light) — please loot remaining items manually."
                ), 3.0f);
                return;
            }
            if (_airdropStage == AirdropStage.Armed)
            {
                DisarmAirdropBeacon(false);
            }
            if (_airdropStage != AirdropStage.Idle)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "重型无人机正在执行空投任务，请稍候几秒再呼叫返航！",
                    "重型無人機正在執行空投任務，請稍候幾秒再呼叫返航！",
                    "Heavy Drone is busy with an active drop — retry in a few seconds!"
                ), 2.8f);
                return;
            }
            try
            {
                LootInventoryPanel.CloseIfShowing(pod.Inventory);
            }
            catch { }
            try
            {
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject.activeInHierarchy) pp.ClosePanel();
            }
            catch { }

            try
            {
                if (InteractManager.instance != null && pod.RootGo != null)
                    InteractManager.instance.RemoveInteract(pod.RootGo);
            }
            catch { }

            _returningPod = pod;
            Vector2 originPos = pod.HasOrigin ? pod.OriginTermPos : _boundTerminalPos;
            Vector2 dirFromBase = (originPos - pod.WorldPos);
            if (dirFromBase.sqrMagnitude < 4f) dirFromBase = new Vector2(-1f, 0.7f);
            else dirFromBase.Normalize();

            _mode1DroneDeparting = false;
            _droneStartPos = pod.WorldPos + dirFromBase * 24f;
            _droneHoverPos = pod.WorldPos;
            _droneExitPos = pod.WorldPos + dirFromBase * 28f;
            SpawnHeavyDrone(_droneStartPos, false, false);
            PlayWorldSfx(AudioController.instance?.deployClip, pod.WorldPos, 0.85f);

            _airdropStage = AirdropStage.Mode1Returning;
            _stageElapsed = 0f;
            _stageDuration = 2.0f;
        }

        [HideFromIl2Cpp]
        private void CompleteSupplyPodReturnFlight()
        {
            var pod = _returningPod;
            _returningPod = null;
            var toDeposit = new List<ItemData>();
            if (pod != null && pod.Inventory != null && pod.Inventory.itemList != null)
            {
                for (int i = 0; i < pod.Inventory.itemList.Count; i++)
                {
                    var it = pod.Inventory.itemList[i];
                    if (it != null && it.itemId >= 0 && it.itemNumberFloat > 0.0001f)
                        toDeposit.Add(SafeCopyItemData(it));
                }
                pod.Inventory.itemList.Clear();
            }

            if (toDeposit.Count > 0 && NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient &&
                (pod == null || !pod.HasOrigin || pod.OriginGameId == REMOTE_HOST_GAME_ID))
            {
                Vector2 tPos = (pod != null && pod.HasOrigin) ? pod.OriginTermPos : _boundTerminalPos;
                int tZ = (pod != null && pod.HasOrigin) ? pod.OriginTermZ : _boundTerminalZ;
                string tMap = (pod != null && pod.HasOrigin && !string.IsNullOrEmpty(pod.OriginMapId)) ? pod.OriginMapId : _boundMapId;
                var localTargets = new List<AirdropRemoteContainerTarget>();
                CollectBoundTerminalTargetsForBase(true, REMOTE_HOST_GAME_ID, tMap, tPos, tZ, localTargets, null, null);
                if (localTargets.Count == 0)
                {
                    Vector2 fbDrop = pod != null ? pod.WorldPos : Vector2.zero;
                    if (pod != null) DestroySupplyPodInstance(pod);
                    SaveNetworkConfig();
                    DestroyHeavyDrone();
                    _airdropStage = AirdropStage.Idle;
                    var hudUiRet = Shortcut_ActiveSkillUI.instance;
                    if (hudUiRet != null && IsPlayerEquippingAirdropCaller()) hudUiRet.Refresh();
                    SendRemoteHostAirdropReturnDeposit(tPos, tZ, tMap, toDeposit, fbDrop);
                    return;
                }
            }

            var overflow = new List<ItemData>();
            int stored = (pod != null && pod.HasOrigin)
                ? DepositItemListToSpecificBase(true, pod.OriginGameId, pod.OriginMapId, pod.OriginTermPos, pod.OriginTermZ, toDeposit, overflow)
                : DepositItemListToBoundTerminal(toDeposit, overflow);

            Vector2 fallbackDropPos = pod != null ? pod.WorldPos : Vector2.zero;
            bool baseLoadedNearPlayer = false;
            Vector2 baseDropPos = Vector2.zero;
            int baseDropZ = 0;
            if (pod != null && pod.HasOrigin)
            {
                string curGid, curMid, curWlbl;
                bool isRem;
                GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curWlbl, out isRem);
                var pc = GameController.instance?.playerCharacter;
                if (pc != null && curGid == pod.OriginGameId && curMid == pod.OriginMapId &&
                    Vector2.Distance(pc.transform.position, pod.OriginTermPos) <= 85f)
                {
                    baseLoadedNearPlayer = true;
                    baseDropPos = pod.OriginTermPos;
                    baseDropZ = pod.OriginTermZ;
                }
            }

            if (pod != null) DestroySupplyPodInstance(pod);
            SaveNetworkConfig();
            DestroyHeavyDrone();
            _airdropStage = AirdropStage.Idle;
            var hudUi = Shortcut_ActiveSkillUI.instance;
            if (hudUi != null && IsPlayerEquippingAirdropCaller()) hudUi.Refresh();

            if (overflow.Count > 0)
            {
                var gc = GameController.instance;
                var p = gc?.playerCharacter;
                Vector2 dropAt = baseLoadedNearPlayer ? baseDropPos : (p != null ? (Vector2)p.transform.position : fallbackDropPos);
                int dropZ = baseLoadedNearPlayer ? baseDropZ : 0;
                InIntentionalPlayerDropDepth++;
                try
                {
                    for (int i = 0; i < overflow.Count; i++)
                        DropSingleOverflowItemAtFeet(gc, p, overflow[i], dropAt, (sbyte)dropZ);
                }
                finally { InIntentionalPlayerDropDepth--; }
                if (baseLoadedNearPlayer)
                {
                    ShowToast(L(
                        $"[!] 基地终端容器已满！已入库 {stored} 件，其余 {overflow.Count} 组无法塞入的物资已安全掉落在基地终端旁。",
                        $"[!] 基地終端容器已滿！已入庫 {stored} 件，其餘 {overflow.Count} 組無法塞入的物資已安全掉落在基地終端旁。",
                        $"[!] Base Terminal Full! Stored {stored} item(s); {overflow.Count} overflow stack(s) dropped beside Base Terminal."
                    ), 4.5f);
                }
                else
                {
                    ShowToast(L(
                        $"[!] 基地终端容器已满！已入库 {stored} 件，其余 {overflow.Count} 组无法塞入的物资已安全掉落在你脚下。",
                        $"[!] 基地終端容器已滿！已入庫 {stored} 件，其餘 {overflow.Count} 組無法塞入的物資已安全掉落在你腳下。",
                        $"[!] Base Terminal Full! Stored {stored} item(s); {overflow.Count} overflow stack(s) dropped safely at your feet."
                    ), 4.5f);
                }
            }
            else if (stored > 0)
            {
                PlayUiSfx(AudioController.instance?.successAudioClip ?? AudioController.instance?.confirmAudioClip);
                ShowToast(L(
                    $"▲ 空投舱返航完毕！共 {stored} 件物资已自动归类寄回基地智能终端！",
                    $"▲ 空投艙返航完畢！共 {stored} 件物資已自動歸類寄回基地智能終端！",
                    $"▲ Supply Pod returned! {stored} item(s) deposited into Base Terminal!"
                ), 3.8f);
            }
            else
            {
                ShowToast(L("空投舱已回收返航。", "空投艙已回收返航。", "Empty Supply Pod recovered."), 2.2f);
            }
        }

        [HideFromIl2Cpp]
        private void LaunchMode2CornerThrowables()
        {
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;

            int launched = 0;
            Vector2 hoverOrigin = _droneHoverPos + new Vector2(0f, 1.5f);

            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                var it = _escrowCornerThrowables[c];
                _escrowCornerThrowables[c] = null;
                if (it == null || it.itemId < 0) continue;

                Vector2 targetPt = _beaconLandPos + MODE2_CORNER_OFFSETS[c];
                bool thrownOk = false;
                try
                {
                    var prefab = Resources.Load<GameObject>("Item/Throwable/" + it.itemId);
                    if (prefab != null)
                    {
                        var go = UnityEngine.Object.Instantiate(prefab);
                        go.transform.position = new Vector3(hoverOrigin.x, hoverOrigin.y, 0f);
                        var bto = go.GetComponent<BasicThrowableObject>();
                        if (bto != null)
                        {
                            bto.sourceItemId = it.itemId;
                            bto.throwerCharacter = p;
                            bto.throwerStandVz = 0;
                            bto.netVisualOnly = false;
                            bto.Init(hoverOrigin, targetPt, 12.0f);
                            try
                            {
                                if (NetworkManager.instance != null && NetworkManager.isOnline && p != null)
                                    NetThrowSync.ReportThrow(p, it.itemId, hoverOrigin, targetPt, 12.0f, 1.5f);
                            }
                            catch { }
                            thrownOk = true;
                            launched++;
                        }
                        else
                        {
                            UnityEngine.Object.Destroy(go);
                        }
                    }
                }
                catch { thrownOk = false; }

                if (!thrownOk && gc != null)
                {
                    InIntentionalPlayerDropDepth++;
                    try { DropSingleOverflowItemAtFeet(gc, p, it, targetPt, 0); }
                    finally { InIntentionalPlayerDropDepth--; }
                }
            }
            if (launched > 0)
            {
                PlayWorldSfx(AudioController.instance?.airpressureClip ?? AudioController.instance?.deployClip, _beaconLandPos, 0.9f);
            }
        }

        [HideFromIl2Cpp]
        private void DeployOrDropMode2CenterTurret()
        {
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            var mc = MapController.instance;

            var tur = _escrowTurretItem;
            var bat = _escrowBatteryItem;
            var ammo = _escrowAmmoItem;
            _escrowTurretItem = null;
            _escrowBatteryItem = null;
            _escrowAmmoItem = null;

            if (tur == null || tur.itemId < 0) return;

            bool deployed = false;
            try
            {
                Vector2Int cell = Vector2Int.RoundToInt(_beaconLandPos);
                Vector2 cellPos = new Vector2(cell.x, cell.y);
                int deployVz = 0;
                bool okCell = HumanCharacterController.IsDeployCellOk(cellPos, 0, out deployVz);
                if (okCell && mc != null)
                {
                    Vector2Int cc = MapController.WorldToChunkCoordinate(cellPos);
                    BasicChunk bc = mc.IsChunkCoordinateActive(cc) ? mc.GetChunkByCoordinate(cc) : null;
                    ChunkData cd = bc != null ? bc.chunkData : null;
                    if (cd != null && cd.CanDeployItem(cell, deployVz) && !mc.IsInBuilding(cellPos) && !mc.IsWaterTileAtCoordinate(cell))
                    {
                        bool isClientOnline = NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient;
                        if (isClientOnline)
                        {
                            var turCopy = SafeCopyItemData(tur);
                            turCopy.itemNumberFloat = 1f;
                            turCopy.zLevel = 0;
                            turCopy.position = cellPos;
                            turCopy.deployedFlag = true;
                            turCopy.deployedDirection = _lockedMissionTurretDir;
                            turCopy.deployedCamp = p != null && p.characterData != null ? p.characterData.camp : 0;
                            turCopy.standVz = deployVz;
                            turCopy.SetProperty(DeployableItem_Turret.PROP_ARC_HALF, _lockedMissionTurretArcHalf != 0 ? "1" : "0");

                            if (bat != null)
                            {
                                turCopy.SetProperty(DeployableItem_Turret.PROP_BATTERY_ITEM, bat.itemId.ToString(CultureInfo.InvariantCulture));
                                turCopy.SetProperty(DeployableItem_Turret.PROP_BATTERY_WH, Mathf.Max(1f, ItemData.GetBatteryEnergy(bat)).ToString("F2", CultureInfo.InvariantCulture));
                                turCopy.SetProperty(DeployableItem_Turret.PROP_BATTERY_DURABILITY, bat.durability.ToString("F2", CultureInfo.InvariantCulture));
                            }
                            if (ammo != null)
                            {
                                SyncMachineGunTurretCaliberForAmmo(turCopy, ammo.itemId);
                                int cap = 100;
                                try
                                {
                                    var pt = DeployableItem_Turret.GetPrefabTurret(turCopy.itemId);
                                    if (pt != null) cap = Mathf.Max(1, pt.ammoCapacity);
                                }
                                catch { }
                                int reqAmt = Mathf.Max(1, Mathf.RoundToInt(ammo.itemNumberFloat));
                                int loadAmt = Mathf.Min(reqAmt, cap);
                                turCopy.SetProperty(DeployableItem_Turret.PROP_AMMO_ITEM, ammo.itemId.ToString(CultureInfo.InvariantCulture));
                                turCopy.SetProperty(DeployableItem_Turret.PROP_AMMO, loadAmt.ToString(CultureInfo.InvariantCulture));
                                if (NetItemSync.ClientInterceptDeploy(turCopy, cellPos))
                                {
                                    bat = null;
                                    int rem = reqAmt - loadAmt;
                                    if (rem <= 0) ammo = null;
                                    else ammo.itemNumberFloat = rem;
                                    deployed = true;
                                }
                            }
                            else
                            {
                                if (NetItemSync.ClientInterceptDeploy(turCopy, cellPos))
                                {
                                    bat = null;
                                    deployed = true;
                                }
                            }
                        }
                        else
                        {
                            var prefab = Resources.Load<GameObject>("Item/Deployable/" + tur.itemId);
                            if (prefab != null)
                            {
                                var go = UnityEngine.Object.Instantiate(prefab, cd.itemParent);
                                go.transform.position = new Vector3(cellPos.x, cellPos.y, 0f);
                                var bi = go.GetComponent<BasicItem>();
                                if (bi != null)
                                {
                                    var turCopy = SafeCopyItemData(tur);
                                    turCopy.itemNumberFloat = 1f;
                                    turCopy.zLevel = 0;
                                    turCopy.position = cellPos;
                                    turCopy.deployedFlag = true;
                                    turCopy.deployedDirection = _lockedMissionTurretDir;
                                    turCopy.deployedCamp = p != null && p.characterData != null ? p.characterData.camp : 0;
                                    turCopy.standVz = deployVz;
                                    turCopy.SetProperty(DeployableItem_Turret.PROP_ARC_HALF, _lockedMissionTurretArcHalf != 0 ? "1" : "0");

                                    if (ammo != null)
                                        SyncMachineGunTurretCaliberForAmmo(turCopy, ammo.itemId);

                                    bi.itemData = turCopy;
                                    bi.SetStandVz(deployVz);
                                    bi.Init();
                                    cd.AddItem(bi);
                                    try { NetItemSync.HostRegisterGroundItem(bi); } catch { }

                                    var dt = bi.TryCast<DeployableItem_Turret>();
                                    if (dt != null)
                                    {
                                        Il2CppSystem.Collections.Generic.List<ItemData> retList = null;
                                        if (bat != null)
                                        {
                                            try
                                            {
                                                if (dt.NetHostInsertBattery(SafeCopyItemData(bat), out retList)) bat = null;
                                            }
                                            catch { }
                                        }
                                        if (ammo != null)
                                        {
                                            try
                                            {
                                                int loaded = 0;
                                                int reqAmt = Mathf.Max(1, Mathf.RoundToInt(ammo.itemNumberFloat));
                                                if (dt.NetHostLoadAmmo(ammo.itemId, reqAmt, out loaded, out retList))
                                                {
                                                    int rem = reqAmt - loaded;
                                                    if (rem <= 0) ammo = null;
                                                    else ammo.itemNumberFloat = rem;
                                                }
                                            }
                                            catch { }
                                        }
                                        try { dt.AfterHostOp(); } catch { }
                                        try { dt.RefreshScreen(); } catch { }
                                    }
                                    deployed = true;
                                }
                                else
                                {
                                    UnityEngine.Object.Destroy(go);
                                }
                            }
                        }
                    }
                }
            }
            catch { deployed = false; }

            if (deployed)
            {
                PlayWorldSfx(AudioController.instance?.deployClip ?? AudioController.instance?.confirmAudioClip, _beaconLandPos, 0.95f);
                ShowToast(L(
                    "◎ 火力清场完毕，中央自动炮塔已全副武装就位！",
                    "◎ 火力清場完畢，中央自動砲塔已全副武裝就位！",
                    "◎ Perimeter cleared! Auto-Turret deployed and armed!"
                ), 3.6f);
            }
            else if (gc != null)
            {
                InIntentionalPlayerDropDepth++;
                try { DropSingleOverflowItemAtFeet(gc, p, tur, _beaconLandPos, 0); }
                finally { InIntentionalPlayerDropDepth--; }
                ShowToast(L(
                    "[!] 落点地面地形无法部署炮塔，炮塔与备弹已完好转为地面掉落物！",
                    "[!] 落點地面地形無法部署砲塔，砲塔與備彈已完好轉為地面掉落物！",
                    "[!] Terrain blocked turret placement — dropped turret & supplies intact!"
                ), 3.8f);
            }

            // 未消耗的电池/多余弹药安全放落地上（绝不凭空吞掉）
            if (gc != null && (bat != null || ammo != null))
            {
                InIntentionalPlayerDropDepth++;
                try
                {
                    if (bat != null) DropSingleOverflowItemAtFeet(gc, p, bat, _beaconLandPos + new Vector2(0.4f, 0f), 0);
                    if (ammo != null) DropSingleOverflowItemAtFeet(gc, p, ammo, _beaconLandPos + new Vector2(-0.4f, 0f), 0);
                }
                finally { InIntentionalPlayerDropDepth--; }
            }
        }

        // ==========================================
        // 7. 崩溃安全托管恢复与清理
        // ==========================================
        [HideFromIl2Cpp]
        private void PersistEscrowBackup()
        {
            SaveNetworkConfig();
        }

        [HideFromIl2Cpp]
        private void FlushAirdropEscrowOnExit()
        {
            try
            {
                var recoverFlight = new List<ItemData>();
                if (_escrowMode1Items.Count > 0)
                {
                    recoverFlight.AddRange(_escrowMode1Items);
                    _escrowMode1Items.Clear();
                }
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    if (_escrowCornerThrowables[c] != null)
                    {
                        recoverFlight.Add(_escrowCornerThrowables[c]);
                        _escrowCornerThrowables[c] = null;
                    }
                }
                if (_escrowTurretItem != null) { recoverFlight.Add(_escrowTurretItem); _escrowTurretItem = null; }
                if (_escrowBatteryItem != null) { recoverFlight.Add(_escrowBatteryItem); _escrowBatteryItem = null; }
                if (_escrowAmmoItem != null) { recoverFlight.Add(_escrowAmmoItem); _escrowAmmoItem = null; }

                if (recoverFlight.Count > 0)
                {
                    if (_hasEscrowOrigin)
                        DepositItemListToSpecificBase(true, _escrowGameId, _escrowMapId, _escrowTermPos, _escrowTermZ, recoverFlight, null);
                    else if (_hasBoundTerminal)
                        DepositItemListToBoundTerminal(recoverFlight, null);
                }

                for (int idx = 0; idx < _landedSupplyPods.Count; idx++)
                {
                    var pod = _landedSupplyPods[idx];
                    if (pod == null || pod.Inventory == null || pod.Inventory.itemList == null) continue;
                    var recoverPod = new List<ItemData>();
                    for (int i = 0; i < pod.Inventory.itemList.Count; i++)
                    {
                        var it = pod.Inventory.itemList[i];
                        if (it != null && it.itemId >= 0 && it.itemNumberFloat > 0.0001f)
                            recoverPod.Add(SafeCopyItemData(it));
                    }
                    pod.Inventory.itemList.Clear();
                    if (recoverPod.Count > 0)
                    {
                        if (pod.HasOrigin)
                            DepositItemListToSpecificBase(true, pod.OriginGameId, pod.OriginMapId, pod.OriginTermPos, pod.OriginTermZ, recoverPod, null);
                        else if (_hasEscrowOrigin)
                            DepositItemListToSpecificBase(true, _escrowGameId, _escrowMapId, _escrowTermPos, _escrowTermZ, recoverPod, null);
                        else if (_hasBoundTerminal)
                            DepositItemListToBoundTerminal(recoverPod, null);
                    }
                }

                _hasEscrowOrigin = false;
                _pendingEscrowRecovery.Clear();
                SaveNetworkConfig();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void OnAirdropSessionReset(bool armPostLoadRescans)
        {
            FlushActiveCooldownToSaveMap();
            _airdropCooldownPopupOpen = false;
            _droneAudioPopupOpen = false;
            _droneVolDraggingIdx = -1;
            _toolbarAirdropCdBtnRect = new Rect(0, 0, 0, 0);
            _uguiCdPopupBtnGuiRect = new Rect(0, 0, 0, 0);
            CloseAirdropUiAndDisarmOnModal();
            SetAirdropUguiVisible(false);

            bool hasLivePodItems = false;
            for (int idx = 0; idx < _landedSupplyPods.Count; idx++)
            {
                var pod = _landedSupplyPods[idx];
                if (pod != null && pod.Inventory != null && pod.Inventory.itemList != null && pod.Inventory.itemList.Count > 0)
                {
                    hasLivePodItems = true;
                    break;
                }
            }
            bool hasLiveCorner = false;
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                if (_escrowCornerThrowables[c] != null) { hasLiveCorner = true; break; }
            }
            bool hasLiveEscrow = _escrowMode1Items.Count > 0 || hasLiveCorner || _escrowTurretItem != null || _escrowBatteryItem != null || _escrowAmmoItem != null || hasLivePodItems;
            if (hasLiveEscrow)
            {
                FlushAirdropEscrowOnExit();
            }
            else if (!string.IsNullOrEmpty(_activeCooldownSaveKey))
            {
                SaveNetworkConfig();
            }

            for (int i = 0; i < SUPPLY_SLOT_COUNT; i++) _supplySlots[i]?.Clear();
            for (int i = 0; i < TACTICAL_CORNER_COUNT; i++) _tacticalCornerSlots[i]?.Clear();
            _tacticalTurretSlot?.Clear();
            _tacticalBatterySlot?.Clear();
            _tacticalAmmoSlot?.Clear();

            if (armPostLoadRescans) EnsureAndLoadCustomMaterialBindingsCfg(true);

            DestroyBeaconVisuals();
            DestroyHeavyDrone();
            DestroyAllRemoteMechLiftVisuals();
            DestroyAllSupplyPodEntities();
            DestroyWarningRing();
            ClearAllSmokePuffs();
            DestroyAllParkedPadDrones();
            SilenceAllDroneAudioImmediate();
            HideAirdropTurretArcPreview();
            _hostMechEscrows.Clear();
            _hostLockedMechKeys.Clear();
            _hostExtMechPathsByKey.Clear();
            _remoteHostMechCandidates.Clear();
            _remoteHostMechCacheTime = -100f;
            _pendingRemoteMechQryId = "";
            _pendingRemoteMechCallId = "";
            _pendingRemoteMechCallCand = null;
            _clientActiveMechCallId = "";
            _escrowMechValid = false;
            _escrowMechNetId = 0;
            _turretAimManualLocked = false;
            _pendingRestoreHolsteredWeapon = false;
            _suppressBeaconWeaponAttackUntil = -10f;
            _oneShotTurretSeedDone = false;
            _oneShotMechSeedDone = false;
            _mechSeedProvisionedThisSession = false;
            _mechSeedSaveGenAtProvision = -1L;
            _mode1DroneDeparting = false;
            _mode1DroneDepartElapsed = 0f;
            _activeCooldownSaveKey = "";
            _lastCooldownGameDataPtr = IntPtr.Zero;
            _lastCooldownWasClient = false;
            _airdropSupplyCooldownRemaining = 0f;
            _airdropTacticalCooldownRemaining = 0f;
            _lastHudCooldownSec = -1;
            foreach (var kv in _padWireByPtr)
            {
                if (kv.Value != null && kv.Value.gameObject != null) UnityEngine.Object.Destroy(kv.Value.gameObject);
            }
            _padWireByPtr.Clear();
            _padVisualAppliedPtrs.Clear();
            _padInteractLangByPtr.Clear();
            _padBindActionsByPtr.Clear();
            _padDismantleActionsByPtr.Clear();
            _airdropPadRegistry.Clear();
            _airdropStage = AirdropStage.Idle;

            if (armPostLoadRescans && _pendingEscrowRecovery.Count > 0 && (_hasEscrowOrigin || _hasBoundTerminal))
            {
                try
                {
                    var items = new List<ItemData>();
                    var im = ItemManager.instance;
                    for (int i = 0; i < _pendingEscrowRecovery.Count; i++)
                    {
                        var kv = _pendingEscrowRecovery[i];
                        if (kv.Key < 0 || kv.Value <= 0) continue;
                        var attr = im != null ? im.GetItemAttrById(kv.Key) : null;
                        int maxS = attr != null ? Mathf.Max(1, attr.stackNumber) : 1;
                        int rem = kv.Value;
                        while (rem > 0)
                        {
                            int n = Mathf.Min(rem, maxS);
                            var idata = new ItemData();
                            idata.itemId = kv.Key;
                            idata.itemNumberFloat = n;
                            idata.durability = 100f;
                            items.Add(idata);
                            rem -= n;
                        }
                    }
                    _pendingEscrowRecovery.Clear();
                    if (items.Count > 0)
                    {
                        if (_hasEscrowOrigin)
                            DepositItemListToSpecificBase(true, _escrowGameId, _escrowMapId, _escrowTermPos, _escrowTermZ, items, null);
                        else
                            DepositItemListToBoundTerminal(items, null);
                    }
                    _hasEscrowOrigin = false;
                    SaveNetworkConfig();
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private static ItemData CreateFreshProvisionItem(ItemManager im, ItemAttr attr, int count)
        {
            if (attr == null) return null;
            ItemData item = null;
            try
            {
                if (im != null) item = im.GetRandomDataByAttr(attr, false, false);
            }
            catch { item = null; }
            if (item == null)
            {
                item = new ItemData();
                item.itemId = attr.itemId;
            }
            float maxDur = InventoryData.MAX_ITEM_DURABILITY > 0f ? InventoryData.MAX_ITEM_DURABILITY : 100f;
            item.durability = maxDur;
            if (attr.stackNumber > 1)
                item.itemNumberFloat = Mathf.Clamp(count, 1, attr.stackNumber);
            else
                item.itemNumberFloat = 1f;
            return item;
        }

        [HideFromIl2Cpp]
        private int CountExistingTurretsInBase(bool hasBase, string targetGameId, string targetMapId, Vector2 termPos, int termZ)
        {
            if (!hasBase) return 0;
            int total = 0;
            try
            {
                var targets = new List<AirdropRemoteContainerTarget>();
                CollectBoundTerminalTargetsForBase(hasBase, targetGameId, targetMapId, termPos, termZ, targets, null, null);
                for (int t = 0; t < targets.Count; t++)
                {
                    var items = targets[t]?.Inv?.itemList;
                    if (items == null) continue;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        if (it == null || it.itemId < 0 || it.itemNumberFloat <= 0.0001f) continue;
                        try
                        {
                            if (DeployableItem_Turret.GetPrefabTurret(it.itemId) != null)
                                total += Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return total;
        }

        [HideFromIl2Cpp]
        private void TryProcessOneShotTurretSeedFlag()
        {
            if (_oneShotTurretSeedDone) return;
            try
            {
                string cfgDir = Path.GetDirectoryName(ConfigFilePath);
                if (string.IsNullOrEmpty(cfgDir)) { _oneShotTurretSeedDone = true; return; }
                string flagPath = Path.Combine(cfgDir, "seed_turrets_once.flag");
                if (!File.Exists(flagPath))
                {
                    _oneShotTurretSeedDone = true;
                    return;
                }

                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || !GameController.initFinishFlag || im == null || gc.playerCharacter == null) return;
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient) return;

                string curGid, curMid, curWlbl;
                bool isRem;
                GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curWlbl, out isRem);

                var localTerm = FindNearestBuiltAeTerminal(150f);
                if (!_hasBoundTerminal && localTerm == null) return;

                bool sameAsBound = localTerm != null
                    && _hasBoundTerminal
                    && (string.IsNullOrEmpty(_boundGameId) || _boundGameId == curGid)
                    && (string.IsNullOrEmpty(_boundMapId) || string.IsNullOrEmpty(curMid) || _boundMapId == curMid)
                    && Vector2.Distance(localTerm.transform.position, _boundTerminalPos) <= 2f
                    && GetTerminalZ(localTerm) == _boundTerminalZ;

                int existingTurrets = 0;
                if (_hasBoundTerminal)
                    existingTurrets += CountExistingTurretsInBase(true, _boundGameId, _boundMapId, _boundTerminalPos, _boundTerminalZ);
                if (localTerm != null && !sameAsBound)
                    existingTurrets += CountExistingTurretsInBase(true, curGid, curMid, localTerm.transform.position, GetTerminalZ(localTerm));

                if (existingTurrets > 0)
                {
                    try { if (File.Exists(flagPath)) File.Delete(flagPath); } catch { }
                    _oneShotTurretSeedDone = true;
                    AETerminalPlugin.LogSource.LogInfo($"[SmartTerminal] One-shot turret seed flag retired (existingTurrets={existingTurrets} already persisted in terminal storage).");
                    return;
                }

                int[] knownIds = new int[] { 961, 962, 963, 960 };
                int[] knownCounts = new int[] { 3, 2, 2, 2 };
                var turretIds = new List<int>();
                var turretCounts = new List<int>();
                var seenTurretIds = new HashSet<int>();
                for (int i = 0; i < knownIds.Length; i++)
                {
                    int tid = knownIds[i];
                    ItemAttr tAttr = null;
                    try { tAttr = im.GetItemAttrById(tid); } catch { tAttr = null; }
                    if (tAttr == null || tAttr.isMissingMod) continue;
                    DeployableItem_Turret pt = null;
                    try { pt = DeployableItem_Turret.GetPrefabTurret(tid); } catch { pt = null; }
                    if (pt == null) continue;
                    if (seenTurretIds.Add(tid))
                    {
                        turretIds.Add(tid);
                        turretCounts.Add(knownCounts[i]);
                    }
                }
                if (im.itemAttrDic != null)
                {
                    foreach (var kv in im.itemAttrDic)
                    {
                        var a = kv.Value;
                        if (a == null || a.isMissingMod || !seenTurretIds.Add(a.itemId)) continue;
                        try
                        {
                            if (DeployableItem_Turret.GetPrefabTurret(a.itemId) != null)
                            {
                                turretIds.Add(a.itemId);
                                turretCounts.Add(1);
                            }
                        }
                        catch { }
                    }
                }
                if (turretIds.Count == 0) return;

                DeployableItem_Turret pt960 = null;
                try { pt960 = DeployableItem_Turret.GetPrefabTurret(960); } catch { pt960 = null; }
                ItemAttr bestBatAttr = null;
                float bestBatWh = -1f;
                ItemAttr arrowAttr = null;
                if (im.itemAttrDic != null)
                {
                    foreach (var kv in im.itemAttrDic)
                    {
                        var a = kv.Value;
                        if (a == null || a.isMissingMod) continue;
                        try
                        {
                            if (DeployableItem_Turret.IsBatteryItem(a))
                            {
                                float wh = 0f;
                                try
                                {
                                    var sampleBat = im.GetRandomDataByAttr(a, false, false);
                                    if (sampleBat != null) wh = ItemData.GetBatteryEnergy(sampleBat);
                                }
                                catch { }
                                if (bestBatAttr == null || wh > bestBatWh)
                                {
                                    bestBatAttr = a;
                                    bestBatWh = wh;
                                }
                            }
                        }
                        catch { }
                        if (arrowAttr == null && pt960 != null)
                        {
                            try { if (pt960.IsAmmoItem(a)) arrowAttr = a; } catch { }
                        }
                    }
                }

                Func<List<ItemData>> buildPack = () =>
                {
                    var list = new List<ItemData>();
                    for (int i = 0; i < turretIds.Count; i++)
                    {
                        ItemAttr ta = null;
                        try { ta = im.GetItemAttrById(turretIds[i]); } catch { }
                        if (ta == null) continue;
                        int cnt = turretCounts[i];
                        if (ta.stackNumber <= 1)
                        {
                            for (int k = 0; k < cnt; k++)
                            {
                                var item = CreateFreshProvisionItem(im, ta, 1);
                                if (item != null) list.Add(item);
                            }
                        }
                        else
                        {
                            var item = CreateFreshProvisionItem(im, ta, cnt);
                            if (item != null) list.Add(item);
                        }
                    }
                    if (bestBatAttr != null)
                    {
                        const int batUnits = 3;
                        if (bestBatAttr.stackNumber <= 1)
                        {
                            for (int k = 0; k < batUnits; k++)
                            {
                                var b = CreateFreshProvisionItem(im, bestBatAttr, 1);
                                if (b != null) list.Add(b);
                            }
                        }
                        else
                        {
                            var b = CreateFreshProvisionItem(im, bestBatAttr, batUnits);
                            if (b != null) list.Add(b);
                        }
                    }
                    if (arrowAttr != null)
                    {
                        int arrAmt = Mathf.Min(60, Mathf.Max(1, arrowAttr.stackNumber));
                        var ar = CreateFreshProvisionItem(im, arrowAttr, arrAmt);
                        if (ar != null) list.Add(ar);
                    }
                    return list;
                };

                int depositedTotal = 0;
                var overflowAll = new List<ItemData>();

                if (_hasBoundTerminal)
                {
                    var pack = buildPack();
                    var ov = new List<ItemData>();
                    depositedTotal += DepositItemListToBoundTerminal(pack, ov);
                    if (ov.Count > 0) overflowAll.AddRange(ov);
                }

                if (localTerm != null && !sameAsBound)
                {
                    var localPack = buildPack();
                    var localOv = new List<ItemData>();
                    int d2 = DepositItemListToSpecificBase(true, curGid, curMid, localTerm.transform.position, GetTerminalZ(localTerm), localPack, localOv);
                    depositedTotal += d2;
                    if (depositedTotal == 0 && localOv.Count > 0) overflowAll.AddRange(localOv);
                }

                bool delivered = depositedTotal > 0;
                if (!delivered && localTerm != null && overflowAll.Count > 0 &&
                    Vector2.Distance(gc.playerCharacter.transform.position, localTerm.transform.position) <= 16f)
                {
                    for (int i = 0; i < overflowAll.Count; i++)
                    {
                        var ov = overflowAll[i];
                        if (ov != null) ReturnItemToPlayerOrGround(ov);
                    }
                    delivered = true;
                }

                if (!delivered) return;

                // Hold flag on disk during the session so quit-without-save retries on next launch; retired once existingTurrets > 0 is persisted.
                _oneShotTurretSeedDone = true;
                _forceRescan = true;
                InvalidateItemCountSnapshot();
                RefreshAllData();
                if (_isAirdropTerminalSession) RefreshAirdropTerminalSnapshot();
                _windowDirty = true;

                string msg = L(
                    "已向终端仓库补入自动炮塔测试包（机枪×3 / 激光×2 / 电磁×2 / 弩箭×2，附配套电池与箭矢；请记得保存存档）！",
                    "已向終端倉庫補入自動砲塔測試包（機槍×3 / 雷射×2 / 電磁×2 / 弩箭×2，附配套電池與箭矢；請記得保存存檔）！",
                    "Provisioned Auto-Turret test kit to Terminal storage (MGx3, Laserx2, Teslax2, Crossbowx2 + batteries & arrows; please save your game)!");
                AETerminalPlugin.LogSource.LogInfo("[SmartTerminal] One-shot turret provision completed: " + msg + $" (depositedUnits={depositedTotal})");
                ShowToast(msg, 5.5f);
                SetStatus(msg);
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] TryProcessOneShotTurretSeedFlag 异常: " + ex);
            }
        }

        [HideFromIl2Cpp]
        private int CountExistingMechPartsInBase(bool hasBase, string targetGameId, string targetMapId, Vector2 termPos, int termZ)
        {
            if (!hasBase || !IsTitanMechAvailable()) return 0;
            int total = 0;
            try
            {
                var targets = new List<AirdropRemoteContainerTarget>();
                CollectBoundTerminalTargetsForBase(hasBase, targetGameId, targetMapId, termPos, termZ, targets, null, null);
                for (int t = 0; t < targets.Count; t++)
                {
                    var items = targets[t]?.Inv?.itemList;
                    if (items == null) continue;
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        if (it == null || it.itemId < 0 || it.itemNumberFloat <= 0.0001f) continue;
                        if (BridgeIsTitanModularPartItemId(it.itemId))
                            total += Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
                    }
                }
            }
            catch { }
            return total;
        }

        [HideFromIl2Cpp]
        private void TryProcessOneShotMechSeedFlag()
        {
            if (_oneShotMechSeedDone) return;
            try
            {
                string cfgDir = Path.GetDirectoryName(ConfigFilePath);
                if (string.IsNullOrEmpty(cfgDir)) { _oneShotMechSeedDone = true; return; }
                string flagPath = Path.Combine(cfgDir, "seed_titan_mech_parts_once.flag");
                if (!File.Exists(flagPath))
                {
                    _oneShotMechSeedDone = true;
                    return;
                }

                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || !GameController.initFinishFlag || im == null || gc.playerCharacter == null) return;
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient) return;

                if (!IsTitanMechAvailable())
                {
                    _oneShotMechSeedDone = true;
                    return;
                }

                string curGid, curMid, curWlbl;
                bool isRem;
                GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curWlbl, out isRem);

                var localTerm = FindNearestBuiltAeTerminal(150f);
                if (!_hasBoundTerminal && localTerm == null) return;

                bool sameAsBound = localTerm != null
                    && _hasBoundTerminal
                    && (string.IsNullOrEmpty(_boundGameId) || _boundGameId == curGid)
                    && (string.IsNullOrEmpty(_boundMapId) || string.IsNullOrEmpty(curMid) || _boundMapId == curMid)
                    && Vector2.Distance(localTerm.transform.position, _boundTerminalPos) <= 2f
                    && GetTerminalZ(localTerm) == _boundTerminalZ;

                int existingParts = 0;
                if (_hasBoundTerminal)
                    existingParts += CountExistingMechPartsInBase(true, _boundGameId, _boundMapId, _boundTerminalPos, _boundTerminalZ);
                if (localTerm != null && !sameAsBound)
                    existingParts += CountExistingMechPartsInBase(true, curGid, curMid, localTerm.transform.position, GetTerminalZ(localTerm));

                if (existingParts > 0)
                {
                    try { if (File.Exists(flagPath)) File.Delete(flagPath); } catch { }
                    _oneShotMechSeedDone = true;
                    AETerminalPlugin.LogSource.LogInfo($"[SmartTerminal] One-shot Titan Mech seed flag retired (existingParts={existingParts} already present in terminal storage).");
                    return;
                }

                var pack = BridgeCreateFullMechSeedPack(1, 3);
                if (pack == null || pack.Count == 0) return;

                int depositedTotal = 0;
                var overflowAll = new List<ItemData>();

                if (localTerm != null)
                {
                    var ov1 = new List<ItemData>();
                    depositedTotal += DepositItemListToSpecificBase(true, curGid, curMid, localTerm.transform.position, GetTerminalZ(localTerm), pack, ov1);
                    if (ov1.Count > 0) overflowAll.AddRange(ov1);
                }
                else if (_hasBoundTerminal)
                {
                    var ov2 = new List<ItemData>();
                    depositedTotal += DepositItemListToBoundTerminal(pack, ov2);
                    if (ov2.Count > 0) overflowAll.AddRange(ov2);
                }

                if (localTerm != null && !sameAsBound && _hasBoundTerminal && overflowAll.Count > 0)
                {
                    var remList = new List<ItemData>(overflowAll);
                    overflowAll.Clear();
                    depositedTotal += DepositItemListToBoundTerminal(remList, overflowAll);
                }

                bool playerNearLocal = (localTerm != null && Vector2.Distance(gc.playerCharacter.transform.position, localTerm.transform.position) <= 24f);
                if (overflowAll.Count > 0 && (depositedTotal > 0 || playerNearLocal))
                {
                    for (int i = 0; i < overflowAll.Count; i++)
                    {
                        var ov = overflowAll[i];
                        if (ov != null) ReturnItemToPlayerOrGround(ov);
                    }
                    if (depositedTotal == 0) depositedTotal = overflowAll.Count;
                }

                if (depositedTotal <= 0) return;

                _oneShotMechSeedDone = true;
                _mechSeedProvisionedThisSession = true;
                _mechSeedSaveGenAtProvision = gc.gameData != null ? gc.gameData.saveGeneration : -1L;
                _forceRescan = true;
                InvalidateItemCountSnapshot();
                RefreshAllData();
                if (_isAirdropTerminalSession) RefreshAirdropTerminalSnapshot();
                _windowDirty = true;

                string msg = L(
                    "已向智能终端箱子一次性放入全套 17 款泰坦机甲部件与 12 箱专用重型弹药（请记得保存存档）！",
                    "已向智慧終端箱子一次性放入全套 17 款泰坦機甲部件與 12 箱專用重型彈藥（請記得保存存檔）！",
                    "Provisioned all 17 Titan Mech modular parts + 12 heavy ammo crates into Terminal storage (please save your game)!");
                AETerminalPlugin.LogSource.LogInfo("[SmartTerminal] One-shot Titan Mech provision completed: " + msg + $" (depositedUnits={depositedTotal})");
                ShowToast(msg, 6.0f);
                SetStatus(msg);
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource.LogWarning("[SmartTerminal] TryProcessOneShotMechSeedFlag 异常: " + ex);
            }
        }

        [HideFromIl2Cpp]
        private void AppendAirdropConfigLines(StringBuilder sb)
        {
            FlushActiveCooldownToSaveMap();
            sb.AppendLine("AIRDROP_CD_SUPPLY_MIN=" + _airdropSupplyCooldownMinutes.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("AIRDROP_CD_TACT_MIN=" + _airdropTacticalCooldownMinutes.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("AIRDROP_CD_MECH_MIN=" + _airdropMechCooldownMinutes.ToString(CultureInfo.InvariantCulture));
            foreach (var kv in _airdropCooldownBySaveKey)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0.1f) continue;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "AIRDROP_CD_SAVE={0}|{1:0.0}", kv.Key, kv.Value));
            }
            foreach (var kv in _airdropTacticalCooldownBySaveKey)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0.1f) continue;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "AIRDROP_CD_TACT_SAVE={0}|{1:0.0}", kv.Key, kv.Value));
            }
            foreach (var kv in _airdropMechCooldownBySaveKey)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0.1f) continue;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "AIRDROP_CD_MECH_SAVE={0}|{1:0.0}", kv.Key, kv.Value));
            }
            foreach (var kv in _airdropPodTierBySaveKey)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 1 || kv.Value > MAX_POD_TIER) continue;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "AIRDROP_POD_TIER={0}|{1}", kv.Key, kv.Value));
            }
            foreach (var kv in _airdropTacticalTierBySaveKey)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 1 || kv.Value > MAX_TACTICAL_TIER) continue;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "AIRDROP_TACT_TIER={0}|{1}", kv.Key, kv.Value));
            }
            sb.AppendLine("AIRDROP_TACT_PRESET=" + Mathf.Clamp(_tacticalPresetMode, 0, 3));
            sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "AIRDROP_TACT_CUSTOM={0},{1},{2},{3}",
                _tacticalCustomCornerItemIds[0], _tacticalCustomCornerItemIds[1], _tacticalCustomCornerItemIds[2], _tacticalCustomCornerItemIds[3]));
            if (_hasBoundTerminal)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "AIRDROP_BOUND_TERM={0}|{1:F2}|{2:F2}|{3}|{4}|{5}|{6}|{7}",
                    SanitizeConfigFieldText(_boundTerminalKey),
                    _boundTerminalPos.x, _boundTerminalPos.y, _boundTerminalZ,
                    SanitizeConfigFieldText(_boundPadKey),
                    SanitizeConfigFieldText(_boundGameId),
                    SanitizeConfigFieldText(_boundMapId),
                    SanitizeConfigFieldText(_boundWorldLabel)));
            }

            for (int i = 0; i < _savedHomeBases.Count; i++)
            {
                var r = _savedHomeBases[i];
                if (r == null || string.IsNullOrEmpty(r.GameId) || string.IsNullOrEmpty(r.MapId)) continue;
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "AIRDROP_HOME={0}|{1}|{2}|{3}|{4:F2}|{5:F2}|{6}|{7}|{8}",
                    SanitizeConfigFieldText(r.GameId),
                    SanitizeConfigFieldText(r.MapId),
                    SanitizeConfigFieldText(r.WorldLabel),
                    SanitizeConfigFieldText(r.TerminalKey),
                    r.TerminalPos.x, r.TerminalPos.y, r.TerminalZ,
                    SanitizeConfigFieldText(r.PadKey),
                    r.UpdatedTicks));
            }

            // 崩溃托管备份：若游戏中途强退，记录待退回物品 (id:count) 与精确源基地坐标
            var escrowPairs = new Dictionary<int, int>();
            Action<ItemData> addEsc = it =>
            {
                if (it == null || it.itemId < 0 || it.itemNumberFloat <= 0.0001f) return;
                int cur;
                escrowPairs.TryGetValue(it.itemId, out cur);
                escrowPairs[it.itemId] = cur + Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
            };
            for (int i = 0; i < _escrowMode1Items.Count; i++) addEsc(_escrowMode1Items[i]);
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) addEsc(_escrowCornerThrowables[c]);
            addEsc(_escrowTurretItem);
            addEsc(_escrowBatteryItem);
            addEsc(_escrowAmmoItem);
            LandedSupplyPodInstance originFallbackPod = null;
            for (int idx = 0; idx < _landedSupplyPods.Count; idx++)
            {
                var pod = _landedSupplyPods[idx];
                if (pod == null || pod.Inventory == null || pod.Inventory.itemList == null) continue;
                bool podHasItems = false;
                for (int i = 0; i < pod.Inventory.itemList.Count; i++)
                {
                    var it = pod.Inventory.itemList[i];
                    if (it != null && it.itemId >= 0 && it.itemNumberFloat > 0.0001f)
                    {
                        addEsc(it);
                        podHasItems = true;
                    }
                }
                if (podHasItems && pod.HasOrigin && originFallbackPod == null)
                    originFallbackPod = pod;
            }
            if (escrowPairs.Count > 0)
            {
                var parts = new List<string>();
                foreach (var kv in escrowPairs) parts.Add(kv.Key + ":" + kv.Value);
                sb.AppendLine("AIRDROP_ESCROW=" + string.Join(",", parts));
                if (_hasEscrowOrigin || originFallbackPod != null)
                {
                    bool useEsc = _hasEscrowOrigin;
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "AIRDROP_ESCROW_TARGET={0}|{1}|{2:F2}|{3:F2}|{4}|{5}",
                        SanitizeConfigFieldText(useEsc ? _escrowGameId : originFallbackPod.OriginGameId),
                        SanitizeConfigFieldText(useEsc ? _escrowMapId : originFallbackPod.OriginMapId),
                        useEsc ? _escrowTermPos.x : originFallbackPod.OriginTermPos.x,
                        useEsc ? _escrowTermPos.y : originFallbackPod.OriginTermPos.y,
                        useEsc ? _escrowTermZ : originFallbackPod.OriginTermZ,
                        SanitizeConfigFieldText(useEsc ? _escrowTermKey : originFallbackPod.OriginTermKey)));
                }
            }
        }

        [HideFromIl2Cpp]
        private void ResetAirdropConfigBeforeLoad()
        {
            _airdropSupplyCooldownMinutes = 6;
            _airdropTacticalCooldownMinutes = 3;
            _airdropMechCooldownMinutes = 4;
            _airdropSupplyCooldownRemaining = 0f;
            _airdropTacticalCooldownRemaining = 0f;
            _airdropMechCooldownRemaining = 0f;
            _airdropCooldownBySaveKey.Clear();
            _airdropTacticalCooldownBySaveKey.Clear();
            _airdropMechCooldownBySaveKey.Clear();
            _airdropPodTierBySaveKey.Clear();
            _airdropTacticalTierBySaveKey.Clear();
            _tacticalPresetMode = 0;
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) _tacticalCustomCornerItemIds[c] = -1;
            _activeCooldownSaveKey = "";
            _lastCooldownGameDataPtr = IntPtr.Zero;
            _lastCooldownWasClient = false;
            _hasBoundTerminal = false;
            _boundTerminalKey = "";
            _boundPadKey = "";
            _boundGameId = "";
            _boundMapId = "";
            _boundWorldLabel = "";
            _savedHomeBases.Clear();
            _hasEscrowOrigin = false;
            _escrowGameId = "";
            _escrowMapId = "";
            _escrowTermKey = "";
            _pendingEscrowRecovery.Clear();
        }

        [HideFromIl2Cpp]
        private void TryParseAirdropConfigLine(string k, string v)
        {
            int n;
            float fv;
            if (k == "AIRDROP_CD_SUPPLY_MIN" && int.TryParse(v, out n))
            {
                if (n == 6 || n == 7 || n == 8 || n == 10) _airdropSupplyCooldownMinutes = n;
            }
            else if (k == "AIRDROP_CD_MIN" && int.TryParse(v, out n))
            {
                if (n == 5) _airdropSupplyCooldownMinutes = 6;
                else if (n == 6 || n == 7 || n == 8 || n == 10) _airdropSupplyCooldownMinutes = n;
            }
            else if (k == "AIRDROP_CD_TACT_MIN" && int.TryParse(v, out n))
            {
                if (n == 2 || n == 3 || n == 4 || n == 5) _airdropTacticalCooldownMinutes = n;
            }
            else if (k == "AIRDROP_CD_MECH_MIN" && int.TryParse(v, out n))
            {
                if (n == 2 || n == 4 || n == 6 || n == 8) _airdropMechCooldownMinutes = n;
            }
            else if (k == "AIRDROP_CD_MECH_SAVE" && !string.IsNullOrEmpty(v))
            {
                int sep = v.LastIndexOf('|');
                if (sep > 0)
                {
                    string saveKey = v.Substring(0, sep).Trim();
                    string remStr = v.Substring(sep + 1).Trim();
                    if (!string.IsNullOrEmpty(saveKey) &&
                        float.TryParse(remStr, NumberStyles.Float, CultureInfo.InvariantCulture, out fv) &&
                        fv > 0.1f)
                    {
                        _airdropMechCooldownBySaveKey[saveKey] = fv;
                    }
                }
            }
            else if (k == "AIRDROP_CD_SAVE" && !string.IsNullOrEmpty(v))
            {
                int sep = v.LastIndexOf('|');
                if (sep > 0)
                {
                    string saveKey = v.Substring(0, sep).Trim();
                    string remStr = v.Substring(sep + 1).Trim();
                    if (!string.IsNullOrEmpty(saveKey) &&
                        float.TryParse(remStr, NumberStyles.Float, CultureInfo.InvariantCulture, out fv) &&
                        fv > 0.1f)
                    {
                        _airdropCooldownBySaveKey[saveKey] = fv;
                    }
                }
            }
            else if (k == "AIRDROP_CD_TACT_SAVE" && !string.IsNullOrEmpty(v))
            {
                int sep = v.LastIndexOf('|');
                if (sep > 0)
                {
                    string saveKey = v.Substring(0, sep).Trim();
                    string remStr = v.Substring(sep + 1).Trim();
                    if (!string.IsNullOrEmpty(saveKey) &&
                        float.TryParse(remStr, NumberStyles.Float, CultureInfo.InvariantCulture, out fv) &&
                        fv > 0.1f)
                    {
                        _airdropTacticalCooldownBySaveKey[saveKey] = fv;
                    }
                }
            }
            else if (k == "AIRDROP_POD_TIER" && !string.IsNullOrEmpty(v))
            {
                int sep = v.LastIndexOf('|');
                if (sep > 0)
                {
                    string saveKey = v.Substring(0, sep).Trim();
                    string tierStr = v.Substring(sep + 1).Trim();
                    if (!string.IsNullOrEmpty(saveKey) && int.TryParse(tierStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                    {
                        _airdropPodTierBySaveKey[saveKey] = Mathf.Clamp(n, 1, MAX_POD_TIER);
                    }
                }
            }
            else if (k == "AIRDROP_TACT_TIER" && !string.IsNullOrEmpty(v))
            {
                int sep = v.LastIndexOf('|');
                if (sep > 0)
                {
                    string saveKey = v.Substring(0, sep).Trim();
                    string tierStr = v.Substring(sep + 1).Trim();
                    if (!string.IsNullOrEmpty(saveKey) && int.TryParse(tierStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                    {
                        _airdropTacticalTierBySaveKey[saveKey] = Mathf.Clamp(n, 1, MAX_TACTICAL_TIER);
                    }
                }
            }
            else if (k == "AIRDROP_TACT_PRESET" && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
            {
                _tacticalPresetMode = Mathf.Clamp(n, 0, 3);
            }
            else if (k == "AIRDROP_TACT_CUSTOM" && !string.IsNullOrEmpty(v))
            {
                string[] segs = v.Split(',');
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    int cid = -1;
                    if (c < segs.Length) int.TryParse(segs[c].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out cid);
                    _tacticalCustomCornerItemIds[c] = cid >= 0 ? cid : -1;
                }
            }
            else if (k == "AIRDROP_BOUND_TERM" && !string.IsNullOrEmpty(v))
            {
                string[] segs = v.Split('|');
                float px, py;
                int pz = 0;
                if (segs.Length >= 4 &&
                    float.TryParse(segs[1], NumberStyles.Float, CultureInfo.InvariantCulture, out px) &&
                    float.TryParse(segs[2], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                {
                    int.TryParse(segs[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out pz);
                    _hasBoundTerminal = true;
                    _boundTerminalKey = segs[0].Trim();
                    _boundTerminalPos = new Vector2(px, py);
                    _boundTerminalZ = pz;
                    _boundPadKey = segs.Length >= 5 ? segs[4].Trim() : "";
                    _boundGameId = segs.Length >= 6 ? segs[5].Trim() : "";
                    _boundMapId = segs.Length >= 7 ? segs[6].Trim() : "";
                    _boundWorldLabel = segs.Length >= 8 ? segs[7].Trim() : "";
                }
            }
            else if (k == "AIRDROP_HOME" && !string.IsNullOrEmpty(v))
            {
                string[] segs = v.Split('|');
                float px, py;
                int pz = 0;
                long ticks = 0;
                if (segs.Length >= 8 &&
                    float.TryParse(segs[4], NumberStyles.Float, CultureInfo.InvariantCulture, out px) &&
                    float.TryParse(segs[5], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                {
                    int.TryParse(segs[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out pz);
                    if (segs.Length >= 9) long.TryParse(segs[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks);
                    string gid = segs[0].Trim();
                    string mid = segs[1].Trim();
                    if (!string.IsNullOrEmpty(gid) && gid != REMOTE_HOST_GAME_ID && !string.IsNullOrEmpty(mid))
                    {
                        _savedHomeBases.Add(new AirdropHomeBaseRecord
                        {
                            GameId = gid,
                            MapId = mid,
                            WorldLabel = segs[2].Trim(),
                            TerminalKey = segs[3].Trim(),
                            TerminalPos = new Vector2(px, py),
                            TerminalZ = pz,
                            PadKey = segs[7].Trim(),
                            UpdatedTicks = ticks
                        });
                    }
                }
            }
            else if (k == "AIRDROP_ESCROW" && !string.IsNullOrEmpty(v))
            {
                string[] entries = v.Split(',');
                for (int i = 0; i < entries.Length; i++)
                {
                    string[] kv = entries[i].Split(':');
                    int iid, cnt;
                    if (kv.Length == 2 && int.TryParse(kv[0], out iid) && int.TryParse(kv[1], out cnt) && iid >= 0 && cnt > 0)
                        _pendingEscrowRecovery.Add(new KeyValuePair<int, int>(iid, cnt));
                }
            }
            else if (k == "AIRDROP_ESCROW_TARGET" && !string.IsNullOrEmpty(v))
            {
                string[] segs = v.Split('|');
                float px, py;
                int pz = 0;
                if (segs.Length >= 5 &&
                    float.TryParse(segs[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px) &&
                    float.TryParse(segs[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py))
                {
                    int.TryParse(segs[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out pz);
                    _hasEscrowOrigin = true;
                    _escrowGameId = segs[0].Trim();
                    _escrowMapId = segs[1].Trim();
                    _escrowTermPos = new Vector2(px, py);
                    _escrowTermZ = pz;
                    _escrowTermKey = segs.Length >= 6 ? segs[5].Trim() : "";
                }
            }
        }

        // ==========================================
        // 8. 世界实体视觉效果生成与销毁（云端定制高清图嵌入 + 纯代码兜底，零外部文件依赖）
        // ==========================================
        private const string CALLER_ICON_PNG_B64 = "iVBORw0KGgoAAAANSUhEUgAAADAAAABgCAYAAABbjPFwAAAOcUlEQVR4nO1b7W9b5RU/iV1f36R24sRJmjQhL21KmgJJy0jbQUuZtLENVg2JVezDGEzTNk2apk2atg8T2oftL9i3aRL7MKQN8QEx2IaqCVAHfVFpSzTSUCBpm/fYqWM7iX1NjKffuT7Xj28c+9pOCZX4SVe2r6/vfc5zzvmdl+cx0RfYXtRU8qNTT53MuPwN/D46O8+v/3z1dEX3qha1lfxoZSVB/R1NfEx8dI2PkZGhDG0D3JX8KLy4SLNLnRSemqZQOM7nDGOd7hgNaLpOHc1+8nh10jQX+X14rWgutkcAI5HIvTfSZKRStF2orVQD1nvNRduJ2mp+7PVu7+CrMqHx8UmKLa+Q5vHwuVh8jbYD7kp+FGioy85+znm3yw9qK/nRWipDHl8jxwOhT9HEHeUDwHYyUEUCDAx0Z4RGPe7tm/mKfaClrZ1f08bq50IL7kp+BA0szEYobazkzhlpumN8INjaSgfu6aWG5hZmIZgR0ok7RoB4PE66V7f4/45KJQwlDwLuOCe2o9jsP/e7n3ONMLsUoz//8fkNBc+zPzqVcWn1Bb/7zASABiCEKgiKm69/8wT1dPXx52jkHFdxL/7tFR7o0888kTlx7IR1feqZJzKBBi/FEml6/k8v1txWASQTTSTzTUllIVwTjSzSSxfH2F9gdkZyzRIumUzThQtv0eTEHJ+LRNdouKGGzk5FPhsnrvPUWE5cCBiwR/cxzTYHfDx4SfZCoTClkgnSvBqnJHr9Thb4SjRTUUJYtgZCC3NsNqNXxmh2dpFi8XxNABhQPBLmmcUgNW8daYqJoZIzkgbfC5NRDcoW4NRT37ZsG/j36f/wKxK7eDyeOfPWuZrpm1P0YPOn9ItH+ukvl2YoFslpYHJypsbvq8v85htDNPKrX9K1116gy3EXGQmiluZGmp0J3T4BYL9vvHGenn06J8D1iRvW+48npqz3Q/13UWLfMfru/Kv0DiXoPBHdO7g349J2smnhO2DA10CX4yvsA1f1ZiL6kMqBI/398GfPZr48PFzwu9PnL1K95qbVbFqN9wCKfmjq6ofv82e7z4BaY6Elfj83t0g+n4/f79xpXieMtSUamBofp3eISBXi+tQED0IGLIOHIDtSKzQeWqKLF8esARXCiml27PQwu5aWIM3cXGOfcYqSUiLYdHW082DVWVVnFJTZEGjl97guUL+j4L1SiTizk7xGVj/h85gYTAgERs8JuRZS9ZdfLt3tK6mB1ViSpmiO/LqLopEkUVcfD0AdlMQFvK+vxbnkhvuAdUCdcj1YKmVkCDHhvdFzFIkmucNXboOspADg7Hq/15o5zJTMNqBqolBsgGDqeQmAuJ8vOwGIwBCkkrzKMQvJzMGEMGNvvnGxZBYqaYa8B+y/0TweOnTkIFWKsmgUswb89YXXqSXos6oze6YqaQMGK/xvGDmzs+Pw5DWq7913ewRA1IQfaDVuFgAmBBw8fpw6m0zTEGdUIbRaDPWam0bPX6IbpNOA7jKTQmOdJ8AfQEyoMhd69KtHM+j/dPfsovmFXBEDpGNR6zNYRw51cMUO+Z2m62abRvextlDh3T24n9OMofv6M1VpALmMS1shl2cHLUXiBfuhhWbfqRYiq5+w2aFRJoAGENjQtoeZVqWBgUEzZUABXyh1tqfUWwlNczlipaICgNqQtyCoiIOqiVyxmXfiA6XgpNYuKgBCPZBYzbVPxIk3Q7kD15RWvR1OglpJFkL2aD4okxeUIJxq/1sx45WgqAakcQUTKgQ765SLQIGcqdwWTW0pFgJSBSYXWSQ0IPZu1wBodjPgOxwRRYOiWdVxq/YBiaibaQCDlsEUArRSTJBVRWiV0YQw/L7SaXVRve++q4fNaCleOJ5w/p9d8LYDC+EYoCyI278DOpt0mrblWltqQihG4MSFCm97h64SRAoEQZiQMJMTFioqwOiV99h8EOqr7R6UA6OMySkqgN/fyA6MehVCfJbQHNYGJRtb8IFide1WwKXttFL1cuEokElEVkvJrUTaWMm7d7HoXJYGevq6N1Co8LVQ7FbBo2hAfMDJ/ouiVyCtBeADcGL1IWh9bNZ9cIpA/Q6+r+pfKo3CB4lyjbOyBUCvZv+BQX6Ph0DN0ACWk6ZnZumlv7+W99Bijodr1O8xu0aWJr/3/SdpanYu952um9WZAy0XFeCBw/fzK3xApdGTJ4/zK7oJQLCpsWRxI9oK31omLGoAqfgyte1q4RQdWxfUJoDTXTBFBUDfE7Oh0ihCPno8vkCQgrrp2IXaKRsdfgef02rWSatN8j3cWg33h94882bBjSNVp9Po5Q8NmSYkGsBgZWgYEBpSkehNqtPyA52RcVM6ldNIQGluCXyBYFZQg9aMTL79+0wzqtqEMDPh8Eqeo+HB586O0tj716haPPb4w4TlJQhhZyEn7XZHJoRVFtUHMGsY/JcO3k0dvV0UWczVzN3dQdYKtuLwtetEwaBZFMk5VHhYmWldDVFTbIYSDXvynotnYuGk6nQ6Flu22t4qMEAU3W27d7GZYJCB1gBNTly3BopB4kAUHx+b4FlGjwnXYvD47ko0Q4mu/MELnC6cFxWgb+8+DmRqQQMnFnvnxuyl/3Fxg+YXL3onDb5+fiFsMRh8Cfhg7Cp3n+V+sdgyX79ZGgETqkoADAzrYHbA4YCmBjftaguyzWJw6O/DScVkUNHN3LxuEUFvXw9zO4SAgAMD+yyTvBXNzRLM1akJld0bVSkTgmC/hEtL5GkKmhk6dA+bEhpiMB0e6LopBCDnNa9mxROJA+VkvrWlIvFmwMMw0OhSiDUV7Ork2WYTUspDEAC0A4j5YODwrQ+y51W6te6vuaxNtVXRqGSiMAc1aGGmQLGjU7MsDJahQkvLlnldOHcpL3WA9mA+WMRAjgP77+7qsL6HOQpgkqiH/bsbaSl8q3IBZA1LZSK1+AazwNGRDkPtIw8Mc2qA82ozDGwFoGkLjQEdHa3kbzR9BaQggguNhiamqm8tXrl8hWcDVKjm6Gj24uY3boSprSPAtNje3soODy3NLaxyHSEHaBQpA4BrhUYXZuat6AxzFOCZMKHp2aXqBBg+OMwLbrBpNZVQbfajD25anWvQJWKE+IVAaBSBUVgNJjm/EOaobjchABPU2VF6jaCoCWEQGHiKTFWrgA8geGFAvBcissR2C/NJJltofuwqn8N1nXd1WTkQhIH9A91dHawZNT+SzjdotOqCBiyEh9fRSp4PwITUqg0a4iibzVTh3LB3IQCJC7gWtg+Ajfr3BPn6QnDKQrWlWAi2LS1G1YSgYuRAMBfYs7+lmVMJBCTwvxAA4gOiNUwL54RG4fjjY2bqoQohiye4/56+rpIClGQhvpmuW0IIC8E0JGVAebk2epWd7uhRN80nyaLLWewVSqWYaWQdGFqVXS/33X8vFzlIRazKLpvMadpydQKAhfbs3ZN1YN1aK8Zg2MmMEHn6elgDEPDYQ2YFB3pEmoBsEwt4hw6aCRvOCb3C/nv72lmjWk2YNLsTb0UgAwuBQnmPdNSkSF6MS6Tp0a8dZu7uRpap9+ZVYeseL58nCtKAcr/ubs26VpDIalTNhZhGPR5qaa6rLpCpVKjGAag77XWxJmC/EAh+gSCGGTVbt/4N98M+ish8rkBJJtMWfcorWChnQu7qcyFZIwPEhORh0AAODB7CYPDYTwSgUJcDOP/2BS7iAVyLoyl7H9CoqoEtzYUAMA3UKiaESAuqlBQAr1hH9gUS9Mgjh7lFggPdCulCHH5whM8h8B0YyOVAm2FLciE0tqTxpPZo1A4CBt/a3kUjIxtXLzH7sigomoBQC/Mhqyha4xzI2BCJncx+SQE+/uhjZiG1M2dvlzSGpqln5GH67XO/37ABXF0Ql+/A7QeG76ZPJ66RPrif1owCW3OyRf2WsZBkkOrg2YEzblpu6eRZBmt858njdPbsmDl4Xc9rBECLMB3YO0wwSjr1FojCIjRqYlR4pUyoZEmJwctSq0RM5DtQPZpUqs2+/vo7vG3gK50a7fck6aAvTd2U4AN50acTub1GZgDUNjxTzYUkCaw6F2pv1mkOdUG2EYW0YMODsztNfurHLd1E/uzgsq+P+X306/dv0qkCz1nLEoGdsgvtSS1LAGnsquk0/KAuaXbSVHA9a6zT8trGhzbW6XnnhQSMpMHatE+I1APoSlRtQrz4kLUUKUpU2AXBYIt9Bnh7WXZnYsQ2ePEBp83d4uvEyp998nuZphMDHbEZ5eHuvIHbBy81MDQqW2ySSiW24fnVrlKKLUIDakotERiY9e/esL1MBr62t806AGl2SZsFUAOi1MDy3KoLGlMDOo1dfpf7oHYazSvEPR56fDBAf5iK5TYwXZphBmryeehfM1EucgTc2BrsISOTJtwm0ODiATP7INXWXI52s5dsr4sdookr6wKUtVtVCLRUao/eSz3Rdc5epdG16N5J0ymiQ0d6OGdanJviWTdXYAxKpzJc4am+gAAGAZz8M6qoANhpjg3fKOzxcMxHq20xA9UXssyHjh3lfAgNru6e/LUzJHlImz8cn6QT33qcXvnHq+aKvFfjSIx4civrC8I+EHB85kb1O3dz22525jV16zQ3zz7sGU2trgEz85ftyXYgWvcP9NKZ82/Tmf++y8WPgVR8eYVcrVj+qGy/UdmbfDA4mAEAgVweLzU1tNP81DSNj18zO9RFVI8U4fCR+2lXm8+aAAC7g2+bAEglUKxgVRJ5e3tbPdssl5bZdAILGzjssC8rSUIov08mifdl86LI7foLCgLa/v4DdPJknHft3k74y/xHYFkmNHTfET5gx/b/Upa7GUTdphzL/hvQigPeOsf7hhztoQET/eTHP8g7J//MUNeG1X+4btY2tyMcXrH+BCFA5258vDQDAY43AVl0aqxYEbUQZCY327VeqOMcy9q+RF6ng/8C9DnA/wHdQV8rjug26gAAAABJRU5ErkJggg==";
        private const string PAD_SPRITE_PNG_B64 = "iVBORw0KGgoAAAANSUhEUgAAAGAAAABgCAYAAADimHc4AAA0OElEQVR42u29Z7hs6Vmeea9v5VU57No5ndQnde6WoBW6lSUUMJKFJMtgEcZg2RaXbWyPPRiBA4wZ2xoLLMOAR4yxsWQsQIBRQkKNWlK3Oup0OPmcnfeuXLVyXvNjtzU2oxGhFRrmPNdVP+rPWl99zxfe93lDwQ3cwA3cwA3cwA3cwA3cwA3cwA3cwA3cwDcN0jf7hUKW1XKzdWdnafFd1XL1TaqstNLQv//KxYs/Ph2PHrxBwDcIsqpqzdWV1x3/9he9b2Z+cV12A4w0J08TCnI0TfCp3/zo6w8O9n73/08EyF/Ph1Xm5mbOfPfb/t70oHcg5dlY1TWpyAupPDOzfvqNb/z0rW9804/Mzi1WKoWSGqpRlExdqEKmKIo4CiNpZr5z16Xz538ByL+Ow1IlEF/nZ37doHw9H3b27W//9/f+6Hte63aH701999N6o3QxtH2zedPxd1YbdW18+ZofGLpmGqamIJEXBUUWoxm6EsWhkIXS1HV9NQrDq8/5h6lqpbW4+DrNLL23yJLRpNv9p75jP5DnhQ8Ufy4JuPCxT/xb/6D/ylapbO9NpkfK7dl75+9cVpIgCkPPj7M0tsb7fTIvQE4LRJaRhAEnT5zCMi2c6ahMUbSA50RAuV5fu+2l935h/fjReaHI8dSLtH63+/GDSxdGw+3N/82znf+cpNk2kPy5ImB88fxvtecWH3cKcavcbIzbx48Nm/NLFaEpmhCykscxme+SThz86RRZkimmDvVKhXA4JE1TEUWReE6XvBDy0Ztv/vHT6zOz9Y2PdWdnZlr78lJsdRppY/a+qme7Pz3Z3frp0dbGhwcH+/9H4HoP50Xh/LkgAEDWlQ/XVlbv9jV53UcS87MtUkCWBZoso+jLyElGEEQ0JBnV8ZhubJH0ewSOmwLxc3l/qVar1evV75CuPxS/9Agzs3OJ2Og+xUFQ0gZqJx0uLLvO6j3CvePutw13t9+2f+GpZ7qb13/em7ofS9J0A0j/TBPgTu2bF1aXmCtXwqBatg48hzzLWDp1nFTTSBUNNc1QJi7eQQ9dFrhRQJZG7O5sTyVJ6hXFn/6INiu10/Pt6uxCUNhbY9noJhGNqkXdHpEdbCt182LZMzv5tLLiV5fnqbZmTy/fPH7/eGeDg43rPz/u9j8c+t6jeZ47f+asoJkzZ192/M1vel9qe+nR227XqVj0hgPyJCGvV2meuRm92kQyFDRVRUoysijEu3S5GG1cl65fvLAVhsH7gOxPZVMLScwfOfbXTsxZL+4EW0nPFtrjF8dc33HYkVt4zSVys4ImEqnh7KiN6XW1psSxrFeDyvJRFk+ceWF9rvOuIs/uiV1XS9P0yT/tWL7pBAhNr977Uz/14Ey7JabdrmzMtKTGygKZIkjCiGA4IYwyzGoVuWSSFRlqVjA5fwH/2tXs6pfPCdf1fi0MvN/+047BsErW8bOnf3lNs3UjspW9cSbcNCdYPgaVGmbmIxU5pUoFuzpD4U+pDDbkRWWkNeJBkSRZWJ5byrRK7RiS/MYkCL8YhcGVb6hj+vV60Nob3/TTC6dvqqu2gyQrInI9FE1l6c7bqZ06TaVeJxt2Of/x32G8s49WbeE6U4hjNi9dFFEc+a4z/eBzMvgN61inpHdKwTBOckUZTQOKtSOoqqDWvYa0v4M2PkDpbZFsXWdfnWM3rxGMXe5ZDZU3Ns9bM7sPaoaqTeaOHg3LterfEkLoz3sCVLO0eOvb3/rDdAepaZY1kWXErkuBhFBVls6eQW41iKYTkomDZpTxRkPiXpfdc0/lydQXURhcSZP48ecyjmar9bqaGudGHuTTaUTWaGKWS8w5PWI/IBEqWSHYn6TgTDhuTvHnVrg+SvnC0x7OtGCh6IumlhhCVozAndbzPC8Ds8CJ5+0lvHznnX/TCmLh9Ye5oqjIcYhzsE/o+ojBhMqRJrKq4k0dTrz8lSiWhvfoY7hPnqf/5FMgFWl3d/f7n4u3qmqa1q5Vflj2hrmsyobt+0idEoXvIaURnVaF7Z5Pd5BilXTKlorWHRHVm0SKjnd9ijvWaXQsVFXV/GmfLM/Wb331qz/TmZ9vxeOpefncl39pb+P633++7QCtc/z4XzLHUypBpFhxih6lJDtdakGGEcZEwwGz6+u84C+/k3K9SvDoY/iPn+P6xz+DiGMGvX0hyyJ9jp7vkXbNXLUyJ6QQihce+lhCAj/OGNgRQZQRJjlpkiEJmd4kJQpjvEIhSTIKKWOcmwx9IYY7GzSPHG/PV8Ut5eneYmV2rnz3q17792rN1pueVwSout5pWFZNtqeIIMQoCkq6ReG6iCBCm7rkF6+i9sc458/j3f8A6ePnuPZb/xXFdTnY3kJTDTG3sPRzz8n+L5mv0UmYMRIx1zSYbemIMEJSdWRFJk0zZhsGhi5Tq2iYsoSmKQTIFH6ELEtoqsBRavT7A0JngmaVOKUM8u+a3chni6mSaaX47le88qOKoq4/fwjQdF1xvVwEMYQxuB6WoZH6Pu71DVTHQxm72A89SvLpz2Pf/3nO/+dfR/VCRuMBnjMVEjlC5HcISTrxp5O4hVyvNb+H2M/nGpqy1FF5yV2z3NZKSLMCtdmiYQhMTWKxaaAUGUkQsp9bZAXEUxtdU1AsE1vUmA6HZMh01JSmoYhGsym+Xb8qqqmtlDpz3PbiF/8+UHpeEFBkaUYQaokXpFKa5YUXoMUZWRAyvr5BvHPA+KEHc/H0+XzvC1/kiU98EnyPfv8A17bpLC6jG1aqa7q1vjz7vj/NGPK8KJIkHipWTVzaT9KRm6dpnGOkEQtul6LehkYLTZaQZdA0GcdqkC0dIbl6BUNVMJSCUDaZJgaRP0VYZRpSSKle5sFtiUl3xM3FeZF4Xrp49NjqsVOn/uPzwg9Ik8SbW1h8e6vdnpVyKZOFHJPn+d72ZqYURVKMR9jbu/L1C+el7vYWsizR6+6RZzmaYVBttomTEKNel5Qk1CYT+9/nRRH8yddBemV2cekHnbyk7o4yESZSXK8ZRV0KBL5L3l6gqDfx9TIjq0VUnSG9fBHFHlMpaTQtibExw46vMe7toZeq3DxToOoK3f0xvVHInBagaLLYT+v5wvzMqUGvtxu47mPfakcsHw16v9ee6bxAoljxPUdxnYlsGKYsZZmys3FNXLl6adeejrckRW3ak5GgAFVVidOUzrGjhI5dyIYhyZE37A9GH8iLP1oPkmW51urMvdMqVV4QBv7FKIqu7e51P5Epmq5Wmp1YqdX7riQ8oVAVCY14hCnF6JKE6tjEly8iPBfdNGgaEvWGzkY+w17Pxg98Fpolbp6VcBMwspBmTeZgCivqlNRsFVOlns3ONF+9fe36b2ZZ2v+WR8QkSVSWj6zfp8jKy9IkriVJKodRshsG7qNZHO/FcXzf6tk7/pGuKUbq+4x7XaHX68wdOUp40M2FkETLTAcPPvLU65Ms/9LXeJXVmul8x8kzd/6bueX1DpJg4/L53pULT/z16Xj4m8+KaQtraytvnJnpvNVUlJe1qpqYLecsaA41QuIgptIoU2nobOy4aFlOVi7zycEiW9eu4heCu5d07j7dJk4ynK0thCKRIyiRsbJQ4bP5HenBNBD7F545d/6Jx+4Bgm+xFlTE0/H40ng4/MR0Mvkd17Z/I/TdzxQFW835xRfrmvqjpVqjEzl2kUSBSJOE2vwChmmReZ5Ub7byPPJLXhi/pdVujxzb3vhDP0qvN5r3nb7lzg/f/sKXvqdUqZv725vOeNSN2nNL1fVjN73dNIw3ZVl6Lo7CS6PR+OGDbi9Ty5W3RIWculQ5iErSXqQhWRaGnLLQlLn5WA01jTlvm2z6ZSaDAyTV4GQloVo1cBvzpL0+UZxhmApICic6EmGcssGCqDXr1sYzT36Cotj9lotx/z0bQGXh5Ok3n7n3FR9tzc2/S9LURjixsadDSTdLqJpOqd1ClSSIIpI8k5zxiBxhrh09+qaF2c5fJE83bNcbqrp1+ra7v+1f3fHC+/7XZntubmdrw97fvqropmkWRaYf7FxNVVV3bjpz15qq6j8wGOydnp1fOHry5tvfrZdqnSQt2L5+jYltS6lSph+aHMRVtgcSB/sjrg8jrhZLuHHOZDKlbumc6UC0cZ2d1MBcWUF1xhiqjCpLNKsK+3ZebElzUrlsZlvnn/mPaRxvP1+C8trM2toL12+762dqnflvG1+/xv7mlXz1nhen+cTTRvs71NvzjPd2MJo1cschGo8Jk4hytcZ42EvTOA5vOnm63CjrDAYHl/a7oxNLx26nUmm4B7uXNUWWtUq1jqwILMtCVg12Nq/T3duNW7Pz6cz8rDUzu4hje9jTIaHvMDzYo1SrMXFCypaBoSuUTB1TlRFGCS9OufrMOTJhcPtandvLI/Zjla6oUj15ktZ0jxlnFzvKWa4UnIvn8se9ukhHB4OLjz12XxKFT3+r4wHCarXuWL3l1r+9cvLMOxI/ZOOhh9g+f64nFPX83HB0b/vYcarzc0iFTBwEjHu7xPYUq1xjbnWN2J0SbrpuHEXO1WtXNV2R86XFhRO337KQTvo76WNPPVheP34rc3PzyEWALvlowiHLQypqgrLQ1ObWjiqVxmyY5Flq1RuGaljKlx/8NKduv4PUszlS3WIQC/aGAePxEFNTyHKZ6XhAmqboZZOWCJBrNfIj92AUKsP7P0lx6hT1akB4bZupYrCfW3kynYpJt3clicLL33I5ulKr/S93f9ebf+XsS15xq7vXDT//ax9KuzvX/i1CvCFJkt8v4vCteqlcyXUlLjRF1i2L2HEwajUq7RkSz2Xa2ycMA1bXj6pIWOPhUBw5cixp1Suy707U0Bkh61VmWxYr9Zi5ZJ9FtY9kb3HLqSPMrN9MmKmS64eKrClaudoSV596jDPHFshzaPvnufVIhbbwMXSZQKuDWkFkEUgFsmlhKoJT7ZySyLADiaTWINjvEqcF4cwSxnAXvVrnajKTB/ZEjA96Hwh85/5vOQHza0d/Vs7y+XAy9evLK+rqTWe03A02Bt3dT5ola6XW6vzVLM5lIal5HkVJ6tiKggRhYKEhJJcrhbzJJFmsT4ngcSh1qTaiBJMkkaE4U+eV4w01mgPTNHIWW4zoRqtcLNd9zDypGTjMYjpnuPsW48Qbc7JS5M7jwpM1PNuLiVEmQ6JSXlD57I0ksH5XB+cUXTVKEOe7uPH3T33p0kya/8YYniq5mhThJHHx9093/DnXYrzYZ+Z2dxTak3m26RxeK2dV+85WU5Qhh86Hdz3vehhCeu6sRhQkXaQ5f26U4FS2vHaM/M4kxGTIZdsjyh3miR5Rm+M6HZmkPTVFx7iGGZLK6uIysKrjNFAkyrTF4cBlmKgkOnSJJAOtT4JSTyLEdRlEMvugAhq8hCQxYKSPLh5ZsXZFlOEseUqzXKlSauPcUZ90nSEFXVUWWFpIiRioJRb59edxOKnKMnTrG0fituEHL14hN0rz3MG2/d5diCygPPqEikvOZuGVVIfOpLLopqMrAVtkYa9XpZG/b2xzs71/+OY0//fpHnj381feiPSs7VhCTf21mY/+fHT99+e729mI66w7CpXbXyaCy2ehaZXKFRjnnV3fAX7pWZa/p84pEav/PoAnpjhVZrntC2uXb5Aq47oVyvk+cCVRFIgKYZlKs1kigiikMM0yTPisOQIhJ5npHlBXmeAQVZXiAokIVC8WwTECSJPAdZGOT54TH13/pNZHlGURQIBAU5EgWqZmDbA4b9fUqVOtVaHcexmQy6yDLMLaxz7ORZpn5Kb+scmX2ec+cHnFrVePebVJ64nPLLvwdHFyTe8IKcLz4DD10QcadlhKapWBs7Y9t3nQ94nveLwNZz0YKyguKa69j/qbu7/Xgceq+pNppVJ5tz+k6p8ANPueuoy7/8EYO/+FqZthVzaUvm6as5z1zy2d4aMpoMwWyxsHockYWMugd0D7apNVssrR7Hc2ymkyGyIqPrBkmSkGfZV3LchSwOJ1+CIs0OlVBJoBs6sjgcfpzEFBRIkkxBjjjswkWapofBm8NCnq/snjiOKfIMs1QhSRL2ty4jS9CZm+f4mduYXVzk/Pnz2Dtf4DUnLyMylwu7BiuzgrPrOV1b5bGLIUkccWnPTDdHLdcqV6wgmOqVkip6/dEPOI77s19LA/qTytFRlqXPjAa9D466W56upK9ZWV1U2gur7jRQRO+gL7yJy0f+oMTPf1TlN+5PSFN46S0pb7nXwZL3ub7jYrXWWFxcxlJkPHtKb38boarML61CAXESoas6QlEo8pw8y8gpnj3zCxRNRVEUFE1FSIIsy4jTw3pgWVGhEEjSoVydpinFs1YRSEiSjJAFxbN+QpK45EWBbprsbV9mMurSnJlh/dhxlo+fIc1ynnjofravXQRJoIiCwRSqVs7+GAY2NEspDzwJG+NW3GzPFUISujM+kHvdnb/kec7/nOf5M7YTnJvvtH5OQhKO6//+N7JAQ8iyfGZuYfGDS2sn7jTL7dxzndifbBvf99qE97zDwvPhtx7I+OjnDDQ55t3fLRHlMh/+bJ1+uMbCbIfEmbLf7WL7DrpuUqk3UDWDIssQQgYBURhS5AVCkpCEIM8L8iKlyItDzV8SxElClmQIof0/x5cQpPGhQiqRMBjs44xHVGo15leOsLCyTpTC9QuPcuHxB1EVg3Ktgee6pFFAlCvctJwzGAzpjmXKlWYq9Aq6Kiu+O6a3v/MDcRx9GPD+u/ksNE2599azRz/b601/bHPn4Ke/VnDm61Eho8qq+l1LS8v/1+rxM4ail/NRv5culbuaIGRjUMf1Jf7RuyLe9ZdUrl8q+MXfVvjMwzJodZaPnmWu02QyGXGwv4s77h+mGc4t4do2ge8gSQJNN4jCkDAMDvV9XSGJEyQhkaWHF2+aJIdRK2F8xXoqVWs4zpj9zUsYpkl7bpH2/BJCL3GweQXVfYLLV7o4AZilKvbUJghcTKuCYVoIWSaJwrxUrqe5JGm+PWbY774/DP1fsCwjb7dr364p+qty8vU0ykjT5EteEF6G4odOnVg6O5n6v3Tx8s67C4rkG12iVCqXy+9ZP372pzqLa7hBijPcy4f9vjixmPGP313n/KbgVz9RMLIPdfq7TsksdASPbs3TWTlLvVJmOhyxef08oW8zt7CMaVaI44g4OYwVy7KCpqkgQZ5lZM+e9xSQ51AUGVmaYpUaSLJgd/sSSRgwt7TG7MI6Vq3KsL/PtScf4GUntpltKnzgtyVaFRndqnDxmoOuhMS5RBhELK8ezxVVFc50zKB78IRtD/+KaerNMyeP/ANFFbf5QdQJo5g0zSEvQIBpaLmQRDoc2fn6asfodqe/eHVj94eKr9IK7BtRIzbb6nR+cmnl2A802x1FVs08sneZdDeEGxu0WzWOLRV8xz3wijsy5uZVHnpS8E9+WSBVbuLITWeIg4jJsEd3b4s0CphfWScKAvIsxSxXkci/1YKclean/n14hSWu4wkP/z+Cim/WjmWrvtSWdf1BVVTVoBqkRdplmWjNMt24zjZi+PU/+OWrz7fCfhKaFTTtFfNzS99aOXEqbJhNuLR/rYiKbLI85R+f5CWylWRhp7o7W8/7rn29+RFfv75+r8xfxYJ+IpprmvG93fml352bnGZLEmQZJkoDtnbuGo7jvM9SRJ97Pnw1yR/3jFTqdR+dW5xtZhbWClKldpPAOUb03IDN3ADN3ADN3ADN3ADN3ADN3ADN3ADN3ADz2f835CYO803fBUqAAAAAElFTkSuQmCC";

        private const string SUPPLY_POD_PNG_B64 = "iVBORw0KGgoAAAANSUhEUgAAAGAAAABgCAYAAADimHc4AAA89ElEQVR42u29ebxd51nf+33fNe55n1nnHJ0jWbKswZIs2ZaH2E5sZwCHJG7CkAS4FEJpSy8tFNq0tOGSQAO9BW5py4XSUtrCbSkQIENJiOMhjmdbsiTLmmfp6MzjHtf4vv1jrb3P3kdHtkKB9vO52c7Wydlrn7XXfp/nfYbf83ueBd96fOvxrce3Ht96/P/1YfxVf2Amk+t7z4c//B8++re/7w82bdv+0fnJueeqleXZ/xVffmR0fPcHf+hjz7z/4x/5N6Vi/45rFy8/HYaB91d5DeKv8sMcJ2N/8Ht/4OVSWNpfOoHnbZK23m6pz//Of9w8NTlx7a/yWoY2jIw//v2fOG+d19K4FAT+HdKt2NVDf/yffvsdfuAFf1XXYf4lnTdbLPe6aKVAC2mYwve8eNfuO/9aZKj9i394xnu//Jj7tdefalz+rpq76867/lG9Vv20MEyF1qJLNXTrH7GqMnr1gzQgOtVIv63KaRXFxu59d33yyrmzcuvny95DxYezv3Pm9zzn+zfctWffXR8/cfzoFxzHNWIVKTQahKyuLPka6v/b74B8sfzI5lu3/eKDjz426OaLqlGrSmnaKvS82G9WRq5dvpzdMLJZljcOsjw9z8yVCwxuGFKlvg1XTduNQKPRUohkpQUSBAghEYYAZNflSzQKAAVao1UiA60VKJ281n67UABRGMjF6Ymx5YV5c3BsC6XBPioz88xOXVXDG0cbRrY8lbFtO4pClc3mVLO2Il94+quLly+d/0x1efFL/zsIYPT2O+787XLf4PzSwtyztcrK0enJiQvlnv7vvfsdD/+qNAykQN227x7Z9AMsw2RpYZbZK+eo1WpU6its3b6byxdO4UiLck+PKg9slIOjmwijABDdF9ZSca2TK+5QeZG+3Kn6GoFAk/6v/aoGTMtmcXqCpakranlpUTbjkM1bt3PxzEnKxR5c12ZwbDt9AwMEQUg263Lq8KuEsUICh1/5+qfmZ6f/3fDGTbfk88W9hd7+R6pL8+XjRw/9TeDaX7oARjZuvP+u+x768tnTp8rCsHAcBxWH3HH3/ZXZqcmiEGZkO65aWZiXuVKeLbvuJNZw+fRRvMq8bHq+FFrw3g99nCOvPs/li6cZHduoqtWm2nHXAwSBjxBrLyvR5FTV1whBJNqP6DZbovvrCUBpjW07nD36MhnblFOTU3J8y23su/dBnvj8fyPWMcV8XrmFPrXptt2YpuD88SNUl1Yo9Q+ooNnANIQ9OLqxcuilbxSRJn4QIIi5dfvty4eef+qxyWsTL/ect/73Zntubmdrw97fvqropmkWRaYf7FxNVVV3bjpz15qq6j8wGOydnp1fOHry5tvfrZdqnSQt2L5+jYltS6lSph+aHMRVtgcSB/sjrg8jrhZLuHHOZDKlbumc6UC0cZ2d1MBcWUF1xhiqjCpLNKsK+3ZebElzUrlsZlvnn/mPaRxvP1+C8trM2toL12+762dqnflvG1+/xv7mlXz1nhen+cTTRvs71NvzjPd2MJo1cschGo8Jk4hytcZ42EvTOA5vOnm63CjrDAYHl/a7oxNLx26nUmm4B7uXNUWWtUq1jqwILMtCVg12Nq/T3duNW7Pz6cz8rDUzu4hje9jTIaHvMDzYo1SrMXFCypaBoSuUTB1TlRFGCS9OufrMOTJhcPtandvLI/Zjla6oUj15ktZ0jxlnFzvKWa4UnIvn8se9ukhHB4OLjz12XxKFT3+r4wHCarXuWL3l1r+9cvLMOxI/ZOOhh9g+f64nFPX83HB0b/vYcarzc0iFTBwEjHu7xPYUq1xjbnWN2J0SbrpuHEXO1WtXNV2R86XFhRO337KQTvo76WNPPVheP34rc3PzyEWALvlowiHLQypqgrLQ1ObWjiqVxmyY5Flq1RuGaljKlx/8NKduv4PUszlS3WIQC/aGAePxEFNTyHKZ6XhAmqboZZOWCJBrNfIj92AUKsP7P0lx6hT1akB4bZupYrCfW3kynYpJt3clicLL33I5ulKr/S93f9ebf+XsS15xq7vXDT//ax9KuzvX/i1CvCFJkt8v4vCteqlcyXUlLjRF1i2L2HEwajUq7RkSz2Xa2ycMA1bXj6pIWOPhUBw5cixp1Suy707U0Bkh61VmWxYr9Zi5ZJ9FtY9kb3HLqSPMrN9MmKmS64eKrClaudoSV596jDPHFshzaPvnufVIhbbwMXSZQKuDWkFkEUgFsmlhKoJT7ZySyLADiaTWINjvEqcF4cwSxnAXvVrnajKTB/ZEjA96Hwh85/5vOQHza0d/Vs7y+XAy9evLK+rqTWe03A02Bt3dT5ola6XW6vzVLM5lIal5HkVJ6tiKggRhYKEhJJcrhbzJJFmsT4ngcSh1qTaiBJMkkaE4U+eV4w01mgPTNHIWW4zoRqtcLNd9zDypGTjMYjpnuPsW48Qbc7JS5M7jwpM1PNuLiVEmQ6JSXlD57I0ksH5XB+cUXTVKEOe7uPH3T33p0kya/8YYniq5mhThJHHx9093/DnXYrzYZ+Z2dxTak3m26RxeK2dV+85WU5Qhh86Hdz3vehhCeu6sRhQkXaQ5f26U4FS2vHaM/M4kxGTIZdsjyh3miR5Rm+M6HZmkPTVFx7iGGZLK6uIysKrjNFAkyrTF4cBlmKgkOnSJJAOtT4JSTyLEdRlEMvugAhq8hCQxYKSPLh5ZsXZFlOEseUqzXKlSauPcUZ90nSEFXVUWWFpIiRioJRb59edxOKnKMnTrG0fituEHL14hN0rz3MG2/d5diCygPPqEikvOZuGVVIfOpLLopqMrAVtkYa9XpZG/b2xzs71/+OY0//fpHnj381feiPSs7VhCTf21mY/+fHT99+e729mI66w7CpXbXyaCy2ehaZXKFRjnnV3fAX7pWZa/p84pEav/PoAnpjhVZrntC2uXb5Aq47oVyvk+cCVRFIgKYZlKs1kigiikMM0yTPisOQIhJ5npHlBXmeAQVZXiAokIVC8WwTECSJPAdZGOT54TH13/pNZHlGURQIBAU5EgWqZmDbA4b9fUqVOtVaHcexmQy6yDLMLaxz7ORZpn5Kb+scmX2ec+cHnFrVePebVJ64nPLLvwdHFyTe8IKcLz4DD10QcadlhKapWBs7Y9t3nQ94nveLwNZz0YKyguKa69j/qbu7/Xgceq+pNppVJ5tz+k6p8ANPueuoy7/8EYO/+FqZthVzaUvm6as5z1zy2d4aMpoMwWyxsHockYWMugd0D7apNVssrR7Hc2ymkyGyIqPrBkmSkGfZV3LchSwOJ1+CIs0OlVBJoBs6sjgcfpzEFBRIkkxBjjjswkWapofBm8NCnq/snjiOKfIMs1QhSRL2ty4jS9CZm+f4mduYXVzk/Pnz2Dtf4DUnLyMylwu7BiuzgrPrOV1b5bGLIUkccWnPTDdHLdcqV6wgmOqVkip6/dEPOI77s19LA/qTytFRlqXPjAa9D466W56upK9ZWV1U2gur7jRQRO+gL7yJy0f+oMTPf1TlN+5PSFN46S0pb7nXwZL3ub7jYrXWWFxcxlJkPHtKb38boarML61CAXESoas6QlEo8pw8y8gpnj3zCxRNRVEUFE1FSIIsy4jTw3pgWVGhEEjSoVydpinFs1YRSEiSjJAFxbN+QpK45EWBbprsbV9mMurSnJlh/dhxlo+fIc1ynnjofravXQRJoIiCwRSqVs7+GAY2NEspDzwJG+NW3GzPFUISujM+kHvdnb/kec7/nOf5M7YTnJvvtH5OQhKO6//+N7JAQ8iyfGZuYfGDS2sn7jTL7dxzndifbBvf99qE97zDwvPhtx7I+OjnDDQ55t3fLRHlMh/+bJ1+uMbCbIfEmbLf7WL7DrpuUqk3UDWDIssQQgYBURhS5AVCkpCEIM8L8iKlyItDzV8SxElClmQIof0/x5cQpPGhQiqRMBjs44xHVGo15leOsLCyTpTC9QuPcuHxB1EVg3Ktgee6pFFAlCvctJwzGAzpjmXKlWYq9Aq6Kiu+O6a3v/MDcRx9GPD+u/ksNE2599azRz/b601/bHPn4Ke/VnDm61Eho8qq+l1LS8v/1+rxM4ail/NRv5culbuaIGRjUMf1Jf7RuyLe9ZdUrl8q+MXfVvjMwzJodZaPnmWu02QyGXGwv4s77h+mGc4t4do2ge8gSQJNN4jCkDAMDvV9XSGJEyQhkaWHF2+aJIdRK2F8xXoqVWs4zpj9zUsYpkl7bpH2/BJCL3GweQXVfYLLV7o4AZilKvbUJghcTKuCYVoIWSaJwrxUrqe5JGm+PWbY774/DP1fsCwjb7dr364p+qty8vU0ykjT5EteEF6G4odOnVg6O5n6v3Tx8s67C4rkG12iVCqXy+9ZP372pzqLa7hBijPcy4f9vjixmPGP313n/KbgVz9RMLIPdfq7TsksdASPbs3TWTlLvVJmOhyxef08oW8zt7CMaVaI44g4OYwVy7KCpqkgQZ5lZM+e9xSQ51AUGVmaYpUaSLJgd/sSSRgwt7TG7MI6Vq3KsL/PtScf4GUntpltKnzgtyVaFRndqnDxmoOuhMS5RBhELK8ezxVVFc50zKB78IRtD/+KaerNMyeP/ANFFbf5QdQJo5g0zSEvQIBpaLmQRDoc2fn6asfodqe/eHVj94eKr9IK7BtRIzbb6nR+cmnl2A802x1FVs08sneZdDeEGxu0WzWOLRV8xz3wijsy5uZVHnpS8E9+WSBVbuLITWeIg4jJsEd3b4s0CphfWScKAvIsxSxXkci/1YKclean/n14hSWu4wkP/z+Cim/WjmWrvtSWdf1BVVTVoBqkRdplmWjNMt24zjZi+PU/+OWrz7fCfhKaFTTtFfNzS99aOXEqbJhNuLR/rYiKbLI85R+f5CWylWRhp7o7W8/7rn29+RFfv75+r8xfxYJ+IpprmvG93fml352bnGZLEmQZJkoDtnbuGo7jvM9SRJ97Pnw1yR/3jFTqdR+dW5xtZhbWClKldpPAOUb03IDN3ADN3ADN3ADN3ADN3ADN3ADN3ADN3ADN3ADz2f835CYO803fBUqAAAAAElFTkSuQmCC";

        [HideFromIl2Cpp]
        public Sprite GetAirdropPadBuildingSprite()
        {
            EnsureAirdropWorldSprites();
            return _airdropPadSprite;
        }

        [HideFromIl2Cpp]
        public Sprite GetAirdropCallerIconSprite()
        {
            EnsureAirdropWorldSprites();
            return _airdropCallerSprite;
        }

        [HideFromIl2Cpp]
        private Sprite LoadEmbeddedPngSprite(string b64, float ppu, bool pointFilter = false, float pivotY = 0.5f)
        {
            try
            {
                if (string.IsNullOrEmpty(b64)) return null;
                byte[] raw = Convert.FromBase64String(b64);
                var il2cppBytes = new Il2CppStructArray<byte>(raw.Length);
                for (int i = 0; i < raw.Length; i++) il2cppBytes[i] = raw[i];

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = pointFilter ? FilterMode.Point : FilterMode.Bilinear;
                if (!ImageConversion.LoadImage(tex, il2cppBytes, false))
                {
                    UnityEngine.Object.Destroy(tex);
                    return null;
                }
                _pinnedAirdropAssets.Add(tex);
                var sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, pivotY), ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAirdropAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        [HideFromIl2Cpp]
        private Sprite CreateProceduralSprite(int w, int h, float ppu, Func<int, int, Color> pixelFn)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    cols[y * w + x] = pixelFn(x, y);
            tex.SetPixels(cols);
            tex.Apply();
            _pinnedAirdropAssets.Add(tex);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), ppu);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinnedAirdropAssets.Add(sp);
            return sp;
        }

        [HideFromIl2Cpp]
        private void EnsureAirdropWorldSprites()
        {
            if (_airdropPadSprite != null && _airdropPadBlueprintSprite != null && _heavyDroneSpriteAlt != null && _supplyPodSprite != null && _blastFillUnitSprite != null)
                return;

            // 1) 重型空投调度台 96x96 (PPU=48 -> 2x2m战术调度坪，优先加载嵌入高清图)
            _airdropPadSprite = LoadEmbeddedPngSprite(PAD_SPRITE_PNG_B64, 48f);
            if (_airdropPadSprite == null)
            {
                _airdropPadSprite = CreateProceduralSprite(96, 96, 48f, (x, y) =>
                {
                    float dx = x - 47.5f, dy = y - 47.5f;
                    float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                    float maxA = Mathf.Max(ax, ay);
                    if (maxA > 44f) return Color.clear;
                    if (maxA > 41f) return new Color(0.14f, 0.16f, 0.18f, 1f);
                    // 工业警示黄黑边角
                    bool corner = (ax > 26f && ay > 26f) && (ax > 35f || ay > 35f);
                    if (corner) return ((x + y) / 4) % 2 == 0 ? new Color(0.95f, 0.62f, 0.12f, 1f) : new Color(0.16f, 0.16f, 0.18f, 1f);
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(r - 22f) < 1.8f) return new Color(0.20f, 0.85f, 0.98f, 0.95f);
                    if (r < 7.5f) return new Color(0.96f, 0.52f, 0.14f, 1f);
                    if ((ax < 2f && ay > 9f && ay < 19f) || (ay < 2f && ax > 9f && ax < 19f))
                        return new Color(0.95f, 0.72f, 0.22f, 1f);
                    return ((x + y) % 9 == 0) ? new Color(0.24f, 0.26f, 0.29f, 1f) : new Color(0.19f, 0.21f, 0.24f, 1f);
                });
            }

            // 1b) 全息蓝图版调度台贴图（放置/建造未完成时固定呈现鲜明科研全息蓝）
            if (_airdropPadBlueprintSprite == null && _airdropPadSprite != null && _airdropPadSprite.texture != null)
            {
                try
                {
                    var srcTex = _airdropPadSprite.texture;
                    int w = srcTex.width;
                    int h = srcTex.height;
                    Color[] px = srcTex.GetPixels();
                    var bpTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                    bpTex.hideFlags = HideFlags.HideAndDontSave;
                    bpTex.wrapMode = TextureWrapMode.Clamp;
                    bpTex.filterMode = FilterMode.Point;
                    var outPx = new Color[px.Length];
                    for (int y = 0; y < h; y++)
                    {
                        for (int x = 0; x < w; x++)
                        {
                            int idx = y * w + x;
                            Color sc = px[idx];
                            if (sc.a < 0.08f) { outPx[idx] = Color.clear; continue; }
                            float lum = sc.r * 0.299f + sc.g * 0.587f + sc.b * 0.114f;
                            bool isEdge = (x == 0 || x == w - 1 || y == 0 || y == h - 1)
                                || px[idx - 1].a < 0.08f || px[idx + 1].a < 0.08f
                                || px[idx - w].a < 0.08f || px[idx + w].a < 0.08f;
                            if (isEdge)
                            {
                                outPx[idx] = new Color(0.58f, 0.95f, 1.0f, sc.a * 0.98f);
                            }
                            else
                            {
                                bool grid = (x % 8 == 0) || (y % 8 == 0);
                                float boost = Mathf.Clamp01(0.32f + lum * 0.68f);
                                outPx[idx] = grid
                                    ? new Color(0.34f, 0.86f, 1.0f, sc.a * 0.92f)
                                    : new Color(0.16f + boost * 0.24f, 0.58f + boost * 0.34f, 1.0f, sc.a * 0.85f);
                            }
                        }
                    }
                    bpTex.SetPixels(outPx);
                    bpTex.Apply(false, true);
                    _pinnedAirdropAssets.Add(bpTex);
                    _airdropPadBlueprintSprite = Sprite.Create(bpTex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 48f);
                    _airdropPadBlueprintSprite.hideFlags = HideFlags.HideAndDontSave;
                    _pinnedAirdropAssets.Add(_airdropPadBlueprintSprite);
                }
                catch { }
            }

            // 2) 空投战术呼叫器 48x96 1x2 战术卫星电话图标（优先加载嵌入高清图）
            _airdropCallerSprite = LoadEmbeddedPngSprite(CALLER_ICON_PNG_B64, 48f);
            if (_airdropCallerSprite == null)
            {
                _airdropCallerSprite = CreateProceduralSprite(48, 48, 48f, (x, y) =>
                {
                    float dx = x - 23.5f, dy = y - 23.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // 天线
                    if (x >= 31 && x <= 34 && y >= 32 && y <= 44)
                        return y >= 41 ? new Color(1.0f, 0.35f, 0.20f, 1f) : new Color(0.35f, 0.38f, 0.42f, 1f);
                    // 机身圆角方形 + 发光指示核心球
                    if (Mathf.Abs(dx) > 15f || Mathf.Abs(dy) > 15f) return Color.clear;
                    if (Mathf.Abs(dx) > 13f || Mathf.Abs(dy) > 13f) return new Color(0.15f, 0.17f, 0.20f, 1f);
                    if (r <= 8.5f && r > 6.5f) return new Color(0.28f, 0.30f, 0.34f, 1f);
                    if (r <= 6.5f)
                        return dy > 0 ? new Color(1.0f, 0.42f, 0.18f, 1f) : new Color(0.82f, 0.22f, 0.14f, 1f);
                    if (y > 30 && x >= 11 && x <= 25 && (x % 4 != 0))
                        return new Color(0.25f, 0.90f, 0.95f, 1f);
                    return new Color(0.24f, 0.26f, 0.30f, 1f);
                });
            }

            // 3) 战术双色空投信标球 32x32（模式一补给=天青蓝 / 模式二火力=赤红）
            _beaconBallSupplySprite = CreateProceduralSprite(32, 32, 32f, (x, y) =>
            {
                float dx = x - 15.5f, dy = y - 15.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 12f) return Color.clear;
                if (r > 10f) return new Color(0.10f, 0.13f, 0.16f, 1f);
                if (Mathf.Abs(dy) < 2.2f) return new Color(0.22f, 0.86f, 1.0f, 1f);
                if (r < 4.4f) return new Color(0.75f, 0.96f, 1.0f, 1f);
                return dy > 0 ? new Color(0.32f, 0.36f, 0.42f, 1f) : new Color(0.20f, 0.23f, 0.28f, 1f);
            });
            _beaconBallTacticalSprite = CreateProceduralSprite(32, 32, 32f, (x, y) =>
            {
                float dx = x - 15.5f, dy = y - 15.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 12f) return Color.clear;
                if (r > 10f) return new Color(0.14f, 0.11f, 0.12f, 1f);
                if (Mathf.Abs(dy) < 2.2f) return new Color(1.0f, 0.24f, 0.18f, 1f);
                if (r < 4.4f) return new Color(1.0f, 0.72f, 0.65f, 1f);
                return dy > 0 ? new Color(0.36f, 0.34f, 0.38f, 1f) : new Color(0.22f, 0.21f, 0.24f, 1f);
            });
            _beaconBallSprite = _beaconBallSupplySprite;

            // 4) 纯白渐变轨道光柱 24x128（由外挂 SpriteRenderer.color 精确染色：支援蓝 / 火力红）
            _skyBeamSprite = CreateProceduralSprite(24, 128, 16f, (x, y) =>
            {
                float cx = Mathf.Abs(x - 11.5f) / 11.5f;
                float alphaH = Mathf.Pow(Mathf.Max(0f, 1f - cx), 2.15f);
                float v = y / 127f;
                float fadeTop = v < 0.82f ? 1f : Mathf.Clamp01((1f - v) / 0.18f);
                float fadeBot = v > 0.04f ? 1f : Mathf.Clamp01(v / 0.04f);
                float alpha = alphaH * fadeTop * fadeBot;
                if (alpha <= 0.005f) return Color.clear;
                return new Color(1f, 1f, 1f, alpha);
            });

            // 5) 重型运输无人机双帧旋翼 128x128 (PPU=48，高对比四旋翼+螺旋桨动画帧)
            float[] rotorOffsetsX = new float[] { -36f, 36f, -36f, 36f };
            float[] rotorOffsetsY = new float[] { -34f, -34f, 34f, 34f };
            for (int frame = 0; frame < 2; frame++)
            {
                bool diagBlades = (frame == 1);
                Sprite dSp = CreateProceduralSprite(128, 128, 48f, (x, y) =>
                {
                    float dx = x - 63.5f, dy = y - 63.5f;
                    float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                    // 机身中央重型货舱骨架与指示灯
                    if (ax < 18f && ay < 24f)
                    {
                        if (ax > 15f || ay > 21f) return new Color(0.11f, 0.13f, 0.16f, 1f);
                        if (ay < 5f && ax < 10f) return new Color(0.98f, 0.56f, 0.16f, 1f);
                        if (dy > 14f && ax < 6f) return new Color(0.22f, 0.92f, 1.0f, 1f);
                        if (dy < -13f && ax < 5f) return new Color(0.98f, 0.30f, 0.18f, 1f);
                        return new Color(0.25f, 0.28f, 0.33f, 1f);
                    }
                    // 4条机臂与四旋翼圆盘（带交替旋转桨叶）
                    for (int k = 0; k < 4; k++)
                    {
                        float lx = dx - rotorOffsetsX[k];
                        float ly = dy - rotorOffsetsY[k];
                        float rd = Mathf.Sqrt(lx * lx + ly * ly);
                        if (rd <= 21.5f && rd >= 19.2f) return new Color(0.96f, 0.58f, 0.16f, 0.98f);
                        if (rd <= 4.6f) return new Color(0.15f, 0.17f, 0.20f, 1f);
                        if (rd < 19.2f && rd > 4.6f)
                        {
                            bool onBlade = diagBlades
                                ? (Mathf.Abs(lx - ly) < 2.5f || Mathf.Abs(lx + ly) < 2.5f)
                                : (Mathf.Abs(lx) < 2.1f || Mathf.Abs(ly) < 2.1f);
                            if (onBlade) return new Color(0.18f, 0.22f, 0.26f, 0.85f);
                            return new Color(0.55f, 0.68f, 0.78f, 0.24f);
                        }
                    }
                    if (Mathf.Abs(Mathf.Abs(dx) - Mathf.Abs(dy)) < 3.8f && ax >= 14f && ax <= 36f)
                        return new Color(0.18f, 0.20f, 0.24f, 1f);
                    return Color.clear;
                });
                if (frame == 0) _heavyDroneSprite = dSp;
                else _heavyDroneSpriteAlt = dSp;
            }

            _heavyDroneShadowSprite = CreateProceduralSprite(64, 32, 32f, (x, y) =>
            {
                float nx = (x - 31.5f) / 31.5f;
                float ny = (y - 15.5f) / 15.5f;
                float d2 = nx * nx + ny * ny;
                if (d2 >= 1f) return Color.clear;
                return new Color(0f, 0f, 0f, (1f - d2) * 0.45f);
            });

            // 6) 云端绘制 96x96 3/4 俯视重型空投物资箱 (PPU=52, Point滤镜, pivot=(0.5, 0.42))
            _supplyPodSprite = LoadEmbeddedPngSprite(SUPPLY_POD_PNG_B64, 52f, true, 0.42f);
            if (_supplyPodSprite == null)
            {
                _supplyPodSprite = CreateProceduralSprite(64, 64, 48f, (x, y) =>
                {
                    float dx = x - 31.5f, dy = y - 31.5f;
                    float ax = Mathf.Abs(dx), ay = Mathf.Abs(dy);
                    if (ax > 25f || ay > 27f) return Color.clear;
                    if (ax + ay * 0.5f > 32f) return Color.clear;
                    if (ax > 22f || ay > 24f || ax + ay * 0.5f > 29.5f) return new Color(0.14f, 0.15f, 0.18f, 1f);
                    if (Mathf.Abs(dy + 16f) < 3.5f && ((x / 4) % 2 == 0)) return new Color(0.95f, 0.62f, 0.12f, 1f);
                    if (ax < 7f && ay < 8f) return new Color(0.22f, 0.88f, 0.96f, 1f);
                    return new Color(0.32f, 0.36f, 0.41f, 1f);
                });
            }

            // 7) 烟雾粒子 32x32
            _smokePuffSprite = CreateProceduralSprite(32, 32, 32f, (x, y) =>
            {
                float nx = (x - 15.5f) / 15.5f;
                float ny = (y - 15.5f) / 15.5f;
                float r2 = nx * nx + ny * ny;
                if (r2 >= 1f) return Color.clear;
                return new Color(1f, 1f, 1f, Mathf.Pow(1f - r2, 1.4f));
            });

            // 8) 真实爆炸范围单位圆环 128x128 (PPU=64 -> localScale=(R, R, 1) 精确对应 R 米真实杀伤半径)
            _blastFillUnitSprite = CreateProceduralSprite(128, 128, 64f, (x, y) =>
            {
                float dx = x - 63.5f, dy = y - 63.5f;
                float rNorm = Mathf.Sqrt(dx * dx + dy * dy) / 62f;
                if (rNorm > 1.0f) return Color.clear;
                if (rNorm >= 0.935f) return new Color(1f, 1f, 1f, 0.96f);
                if (rNorm >= 0.72f && rNorm <= 0.75f)
                {
                    float ang = Mathf.Atan2(dy, dx);
                    int seg = Mathf.FloorToInt((ang + Mathf.PI) * 6f);
                    if ((seg & 1) == 0) return new Color(1f, 1f, 1f, 0.65f);
                }
                return new Color(1f, 1f, 1f, 0.16f);
            });

            // 9) 爆炸精确落点准星 48x48 (PPU=48 -> 1m 战术靶标)
            _blastReticleSprite = CreateProceduralSprite(48, 48, 48f, (x, y) =>
            {
                float dx = x - 23.5f, dy = y - 23.5f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                if (r > 18f) return Color.clear;
                if (r < 2.2f) return new Color(1f, 1f, 1f, 0.95f);
                if (r >= 9.5f && r <= 11.5f) return new Color(1f, 1f, 1f, 0.85f);
                bool cross = ((Mathf.Abs(dx) < 1.3f && Mathf.Abs(dy) > 4f && Mathf.Abs(dy) < 16f)
                    || (Mathf.Abs(dy) < 1.3f && Mathf.Abs(dx) > 4f && Mathf.Abs(dx) < 16f));
                return cross ? new Color(1f, 1f, 1f, 0.90f) : Color.clear;
            });

            // 兼容旧引用兜底
            _warningRingSprite = _blastFillUnitSprite;
        }

        [HideFromIl2Cpp]
        private int SyncAirdropWorldEntityLayer(GameObject go, int orderOffset, bool syncChildren)
        {
            int resolvedPlayerOrder = 10;
            if (go == null) return resolvedPlayerOrder;
            try
            {
                SpriteRenderer refSr = null;
                var gc = GameController.instance;
                if (gc != null && gc.playerCharacter != null)
                    refSr = GetCachedPlayerSpriteRenderer(gc.playerCharacter);
                if (refSr == null && gc != null && gc.defaultTerrainObjectPrefab != null)
                    refSr = gc.defaultTerrainObjectPrefab.GetComponentInChildren<SpriteRenderer>(true);
                if (refSr == null) return resolvedPlayerOrder;

                resolvedPlayerOrder = refSr.sortingOrder;
                int targetLayer = refSr.gameObject.layer;
                int targetSortingLayerId = refSr.sortingLayerID;
                int baseOrder = resolvedPlayerOrder + orderOffset;

                if (go.layer != targetLayer) go.layer = targetLayer;
                var ownSr = go.GetComponent<SpriteRenderer>();
                if (ownSr != null)
                {
                    if (ownSr.sortingLayerID != targetSortingLayerId) ownSr.sortingLayerID = targetSortingLayerId;
                    ownSr.sortingOrder = baseOrder;
                }
                if (syncChildren)
                {
                    var srs = go.GetComponentsInChildren<SpriteRenderer>(true);
                    if (srs != null)
                    {
                        for (int i = 0; i < srs.Length; i++)
                        {
                            var csr = srs[i];
                            if (csr == null) continue;
                            if (csr.gameObject.layer != targetLayer) csr.gameObject.layer = targetLayer;
                            if (csr.sortingLayerID != targetSortingLayerId) csr.sortingLayerID = targetSortingLayerId;
                            if (ownSr == null || csr.Pointer != ownSr.Pointer)
                                csr.sortingOrder = baseOrder;
                        }
                    }
                    var lrs = go.GetComponentsInChildren<LineRenderer>(true);
                    if (lrs != null)
                    {
                        for (int i = 0; i < lrs.Length; i++)
                        {
                            var lr = lrs[i];
                            if (lr == null) continue;
                            if (lr.gameObject.layer != targetLayer) lr.gameObject.layer = targetLayer;
                            if (lr.sortingLayerID != targetSortingLayerId) lr.sortingLayerID = targetSortingLayerId;
                            lr.sortingOrder = baseOrder;
                        }
                    }
                }
            }
            catch { }
            return resolvedPlayerOrder;
        }

        [HideFromIl2Cpp]
        private static int ResolveSolidObstacleLayer()
        {
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.defaultTerrainObjectPrefab != null)
                    return gc.defaultTerrainObjectPrefab.layer;
                int mask = GameConfigs.terrainObjectLayerMask & GameConfigs.characterBlockLayerMask;
                if (mask == 0) mask = GameConfigs.terrainObjectLayerMask;
                for (int b = 0; b < 32; b++)
                {
                    if ((mask & (1 << b)) != 0) return b;
                }
            }
            catch { }
            return 0;
        }

        [HideFromIl2Cpp]
        private static void PushPlayerOutOfSupplyPodFootprint(Vector2 podCenter)
        {
            try
            {
                var p = GameController.instance?.playerCharacter;
                if (p == null || p.deadFlag) return;
                Vector2 pPos = p.transform.position;
                Vector2 delta = pPos - podCenter;
                if (Mathf.Abs(delta.x) < 0.92f && Mathf.Abs(delta.y - 0.04f) < 0.76f)
                {
                    Vector2 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : Vector2.down;
                    Vector2 safePos = podCenter + dir * 1.18f;
                    p.transform.position = new Vector3(safePos.x, safePos.y, p.transform.position.z);
                    var rb = p.m_rigidbody ?? p.GetComponent<Rigidbody2D>();
                    if (rb != null) rb.position = safePos;
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SyncSupplyPodInstanceLayers(LandedSupplyPodInstance pod, bool forceLayerAssign)
        {
            if (pod == null || pod.RootGo == null) return;
            try
            {
                int obstacleLayer = ResolveSolidObstacleLayer();
                if (pod.RootGo.layer != obstacleLayer) pod.RootGo.layer = obstacleLayer;

                var gc = GameController.instance;
                SpriteRenderer refSr = null;
                if (gc != null && gc.playerCharacter != null)
                    refSr = GetCachedPlayerSpriteRenderer(gc.playerCharacter);
                if (refSr == null && gc != null && gc.defaultTerrainObjectPrefab != null)
                    refSr = gc.defaultTerrainObjectPrefab.GetComponentInChildren<SpriteRenderer>(true);

                int visualLayer = refSr != null ? refSr.gameObject.layer : 0;
                int sortLayerId = refSr != null ? refSr.sortingLayerID : 0;
                int playerOrder = refSr != null ? refSr.sortingOrder : 10;

                bool playerBehindPod = (gc != null && gc.playerCharacter != null) &&
                                       (gc.playerCharacter.transform.position.y >= pod.WorldPos.y + 0.05f);
                int bodyOrder = playerBehindPod ? (playerOrder + 3) : (playerOrder - 3);
                int lampOrder = playerBehindPod ? (playerOrder + 6) : (playerOrder - 1);
                int shadowOrder = Mathf.Min(playerOrder, bodyOrder) - 2;

                if (pod.ShadowSr != null)
                {
                    if (forceLayerAssign || pod.ShadowSr.gameObject.layer != visualLayer)
                        pod.ShadowSr.gameObject.layer = visualLayer;
                    if (pod.ShadowSr.sortingLayerID != sortLayerId) pod.ShadowSr.sortingLayerID = sortLayerId;
                    pod.ShadowSr.sortingOrder = shadowOrder;
                }
                if (pod.FallbackBodySr != null)
                {
                    if (forceLayerAssign || pod.FallbackBodySr.gameObject.layer != visualLayer)
                        pod.FallbackBodySr.gameObject.layer = visualLayer;
                    if (pod.FallbackBodySr.sortingLayerID != sortLayerId) pod.FallbackBodySr.sortingLayerID = sortLayerId;
                    pod.FallbackBodySr.sortingOrder = bodyOrder;
                }
                if (pod.Rig3D != null) pod.Rig3D.SyncSorting(visualLayer, sortLayerId, bodyOrder);
                if (pod.TopLampGlowSr != null)
                {
                    if (forceLayerAssign || pod.TopLampGlowSr.gameObject.layer != visualLayer)
                        pod.TopLampGlowSr.gameObject.layer = visualLayer;
                    if (pod.TopLampGlowSr.sortingLayerID != sortLayerId) pod.TopLampGlowSr.sortingLayerID = sortLayerId;
                    pod.TopLampGlowSr.sortingOrder = lampOrder;
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SyncDroneChildOrders(int playerOrder)
        {
            if (_airdropDroneGo == null) return;
            try
            {
                if (_airdropDroneBodySr != null) _airdropDroneBodySr.sortingOrder = playerOrder + 15;
                if (_airdropDronePodSr != null) _airdropDronePodSr.sortingOrder = playerOrder + 12;
                if (_airdropDroneShadowSr != null) _airdropDroneShadowSr.sortingOrder = playerOrder - 1;
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SetHeavyDroneSlungPodVisible(bool visible)
        {
            _airdropDroneCarryPayload3D = visible;
            if (_airdropDronePodSr == null) return;
            try
            {
                bool show2D = visible && _airdropDrone3DRig == null;
                if (_airdropDronePodSr.gameObject.activeSelf != show2D)
                    _airdropDronePodSr.gameObject.SetActive(show2D);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void UpdateMode1DepartingDroneVisual()
        {
            if (!_mode1DroneDeparting) return;
            if (_airdropDroneGo == null)
            {
                _mode1DroneDeparting = false;
                return;
            }
            _mode1DroneDepartElapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_mode1DroneDepartElapsed / Mathf.Max(0.1f, _mode1DroneDepartDuration));
            Vector2 pos = Vector2.Lerp(_droneHoverPos, _droneExitPos, t * t);
            float baseH = _airdropMechDroneRig2 != null ? 12.2f : 2.8f;
            UpdateHeavyDroneTransform(pos, baseH + t * 5.2f);
            if (t >= 1f)
            {
                _mode1DroneDeparting = false;
                DestroyHeavyDrone();
            }
        }

        [HideFromIl2Cpp]
        private void UpdateArmedBeaconVisuals(Vector2 playerPos)
        {
            EnsureAirdropWorldSprites();
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            if (p != null)
            {
                if (!p.holsterWeapon)
                {
                    try { p.HolsterWeapon(true, false); _armedDidHolsterWeapon = true; } catch { }
                }
                try { p.SetHandPoseOverride(HandSide.Main, HandPoseId.Carry); } catch { }
            }

            Vector2 aimTarget = playerPos + Vector2.right * 3f;
            try
            {
                var cam = Camera.main;
                if (cam != null)
                {
                    Vector3 wp = cam.ScreenToWorldPoint(Input.mousePosition);
                    aimTarget = new Vector2(wp.x, wp.y);
                }
            }
            catch { }

            Vector2 d = aimTarget - playerPos;
            if (d.magnitude > MAX_BEACON_THROW_DIST) aimTarget = playerPos + d.normalized * MAX_BEACON_THROW_DIST;
            string dummy;
            bool validSpot = CanCallAirdropAtPosition(aimTarget, out dummy);
            bool isTact = (_activeMissionMode == AirdropMode.Tactical);
            Color modeCol = isTact ? new Color(1.0f, 0.24f, 0.18f, 0.85f) : new Color(0.20f, 0.82f, 1.0f, 0.84f);
            Color lineCol = validSpot ? modeCol : new Color(1.0f, 0.15f, 0.15f, 0.88f);

            Transform handAnchor = null;
            SpriteRenderer refHandSr = null;
            if (p != null)
            {
                SpriteRenderer handItemSr = null;
                try { handItemSr = p.GetHandHeldRenderer(HandSide.Main); } catch { }
                if (handItemSr == null) handItemSr = p.handHeldItemRenderer;
                handAnchor = (handItemSr != null ? handItemSr.transform : null) ?? p.hand2Transform ?? p.hand1Transform ?? p.transform;
                refHandSr = (handItemSr != null && handItemSr.enabled) ? handItemSr : (p.arm2_2SR ?? GetCachedPlayerSpriteRenderer(p));
            }

            if (_armedHandBeaconGo == null)
            {
                _armedHandBeaconGo = new GameObject("AE_ArmedBeaconInHand");
                _armedHandBeaconGo.hideFlags = HideFlags.HideAndDontSave;
                _armedHandBeaconSr = _armedHandBeaconGo.AddComponent<SpriteRenderer>();
            }
            if (_armedHandBeaconSr != null)
                _armedHandBeaconSr.sprite = isTact ? (_beaconBallTacticalSprite ?? _beaconBallSprite) : (_beaconBallSupplySprite ?? _beaconBallSprite);

            float pulse = 0.90f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f);
            if (handAnchor != null)
            {
                if (_armedHandBeaconGo.transform.parent != handAnchor)
                    _armedHandBeaconGo.transform.SetParent(handAnchor, false);
                _armedHandBeaconGo.transform.localPosition = new Vector3(0.02f, 0.01f, 0f);
                _armedHandBeaconGo.transform.localRotation = Quaternion.identity;
                _armedHandBeaconGo.transform.localScale = new Vector3(pulse * 0.44f, pulse * 0.44f, 1f);
            }
            else
            {
                Vector2 dir = d.sqrMagnitude > 0.01f ? d.normalized : Vector2.right;
                _armedHandBeaconGo.transform.position = new Vector3(playerPos.x + dir.x * 0.32f, playerPos.y + 0.48f + dir.y * 0.18f, 0f);
                _armedHandBeaconGo.transform.localScale = new Vector3(pulse * 0.44f, pulse * 0.44f, 1f);
            }

            if (refHandSr != null && _armedHandBeaconSr != null)
            {
                _armedHandBeaconGo.layer = refHandSr.gameObject.layer;
                _armedHandBeaconSr.sortingLayerID = refHandSr.sortingLayerID;
                _armedHandBeaconSr.sortingOrder = refHandSr.sortingOrder + 1;
            }
            else
            {
                SyncAirdropWorldEntityLayer(_armedHandBeaconGo, 14, false);
            }

            if (_armedTargetReticleGo == null)
            {
                _armedTargetReticleGo = new GameObject("AE_ArmedTargetReticle");
                _armedTargetReticleGo.hideFlags = HideFlags.HideAndDontSave;
                _armedTargetReticleSr = _armedTargetReticleGo.AddComponent<SpriteRenderer>();
                _armedTargetReticleSr.sprite = _blastReticleSprite ?? _smokePuffSprite;
            }
            SyncAirdropWorldEntityLayer(_armedTargetReticleGo, 2, false);
            _armedTargetReticleGo.transform.position = new Vector3(aimTarget.x, aimTarget.y, 0f);
            _armedTargetReticleGo.transform.localScale = new Vector3(0.55f * pulse, 0.40f * pulse, 1f);
            if (_armedTargetReticleSr != null) _armedTargetReticleSr.color = lineCol;

            if (_armedAimLine == null)
            {
                var lGo = new GameObject("AE_ArmedAimLine");
                lGo.hideFlags = HideFlags.HideAndDontSave;
                _armedAimLine = lGo.AddComponent<LineRenderer>();
                _armedAimLine.useWorldSpace = true;
                _armedAimLine.positionCount = 2;
                _armedAimLine.startWidth = 0.035f;
                _armedAimLine.endWidth = 0.075f;
                var mat = new Material(Shader.Find("Sprites/Default"));
                mat.hideFlags = HideFlags.HideAndDontSave;
                _armedAimLine.material = mat;
                _pinnedAirdropAssets.Add(mat);
            }
            SyncAirdropWorldEntityLayer(_armedAimLine.gameObject, 13, true);
            _armedAimLine.startColor = new Color(lineCol.r, lineCol.g, lineCol.b, 0.35f);
            _armedAimLine.endColor = lineCol;
            _armedAimLine.SetPosition(0, _armedHandBeaconGo.transform.position);
            _armedAimLine.SetPosition(1, new Vector3(aimTarget.x, aimTarget.y, 0f));

            if (isTact && _tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
            {
                if (!_turretAimManualLocked)
                {
                    float aimDeg = d.sqrMagnitude > 0.001f ? Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg : 0f;
                    _turretAimStep16 = WorldAngleToTurretStep16(aimDeg);
                }
                float centerDeg = TurretStep16ToCenterAngleDeg(_turretAimStep16);
                DeployableItem_Turret pt = null;
                try { pt = DeployableItem_Turret.GetPrefabTurret(_tacticalTurretSlot.ItemId); } catch { pt = null; }
                float fireRange = (pt != null && pt.fireRange > 0.5f) ? pt.fireRange : 9.0f;
                float arcWidth = (pt != null && pt.arcWidthDeg > 5f) ? pt.arcWidthDeg : 180f;
                try
                {
                    TurretRangeIndicator.ShowDeployPreview(aimTarget, fireRange, centerDeg, arcWidth, validSpot);
                    _turretRangePreviewActive = true;
                }
                catch { }
            }
            else
            {
                HideAirdropTurretArcPreview();
            }
        }

        [HideFromIl2Cpp]
        private void CleanupArmedVisuals(bool deferWeaponUnholster = true)
        {
            HideAirdropTurretArcPreview();
            _turretAimManualLocked = false;
            if (_armedHandBeaconGo != null)
            {
                try { _armedHandBeaconGo.transform.SetParent(null, false); } catch { }
                UnityEngine.Object.Destroy(_armedHandBeaconGo);
                _armedHandBeaconGo = null;
                _armedHandBeaconSr = null;
            }
            if (_armedTargetReticleGo != null)
            {
                UnityEngine.Object.Destroy(_armedTargetReticleGo);
                _armedTargetReticleGo = null;
                _armedTargetReticleSr = null;
            }
            if (_armedAimLine != null && _armedAimLine.gameObject != null)
            {
                UnityEngine.Object.Destroy(_armedAimLine.gameObject);
                _armedAimLine = null;
            }

            _suppressBeaconWeaponAttackUntil = Time.unscaledTime + 0.30f;
            try
            {
                var p = GameController.instance?.playerCharacter;
                if (p != null)
                {
                    try { p.ClearHandPoseOverride(HandSide.Main); } catch { }
                    if (_armedDidHolsterWeapon && !_armedHolsteredWeaponPrev && !p.deadFlag)
                    {
                        if (deferWeaponUnholster)
                        {
                            _pendingRestoreHolsteredWeapon = true;
                            _restoreHolsteredWeaponReadyAt = Time.unscaledTime + 0.22f;
                        }
                        else
                        {
                            try { p.RestoreHolsteredWeapon(); } catch { }
                        }
                    }
                }
            }
            catch { }
            _armedDidHolsterWeapon = false;
            _armedHolsteredWeaponPrev = false;
        }

        [HideFromIl2Cpp]
        private void SpawnBeaconWorldObject(Vector2 pos)
        {
            DestroyBeaconVisuals();
            EnsureAirdropWorldSprites();

            _beaconWorldGo = new GameObject("AE_AirdropBeacon");
            _beaconWorldGo.hideFlags = HideFlags.HideAndDontSave;
            _beaconWorldGo.transform.position = new Vector3(pos.x, pos.y, 0f);

            var ballGo = new GameObject("Ball");
            ballGo.transform.SetParent(_beaconWorldGo.transform, false);
            _beaconBallSr = ballGo.AddComponent<SpriteRenderer>();
            _beaconBallSr.sprite = (_activeMissionMode == AirdropMode.Tactical)
                ? (_beaconBallTacticalSprite ?? _beaconBallSprite)
                : (_beaconBallSupplySprite ?? _beaconBallSprite);
            ballGo.transform.localScale = new Vector3(0.50f, 0.50f, 1f);

            var shGo = new GameObject("Shadow");
            shGo.transform.SetParent(_beaconWorldGo.transform, false);
            shGo.transform.localPosition = new Vector3(0f, -0.14f, 0f);
            _beaconShadowSr = shGo.AddComponent<SpriteRenderer>();
            _beaconShadowSr.sprite = _heavyDroneShadowSprite;
            shGo.transform.localScale = new Vector3(0.55f, 0.35f, 1f);

            int pOrder = SyncAirdropWorldEntityLayer(_beaconWorldGo, 6, true);
            if (_beaconBallSr != null) _beaconBallSr.sortingOrder = pOrder + 6;
            if (_beaconShadowSr != null) _beaconShadowSr.sortingOrder = pOrder - 1;
        }

        [HideFromIl2Cpp]
        private void ActivateBeaconSkyBeamAndSmoke()
        {
            if (_beaconWorldGo == null) return;
            EnsureAirdropWorldSprites();

            bool isTact = (_activeMissionMode == AirdropMode.Tactical);
            Color outerCol = isTact ? new Color(1.0f, 0.18f, 0.16f, 0.88f) : new Color(0.15f, 0.78f, 1.0f, 0.86f);
            Color coreCol = isTact ? new Color(1.0f, 0.85f, 0.82f, 0.96f) : new Color(0.84f, 0.98f, 1.0f, 0.96f);
            Color glowCol = isTact ? new Color(1.0f, 0.20f, 0.15f, 0.45f) : new Color(0.15f, 0.82f, 1.0f, 0.42f);

            var glowGo = new GameObject("GroundGlow");
            glowGo.transform.SetParent(_beaconWorldGo.transform, false);
            glowGo.transform.localPosition = Vector3.zero;
            glowGo.transform.localScale = new Vector3(1.25f, 0.65f, 1f);
            _beaconGroundGlowSr = glowGo.AddComponent<SpriteRenderer>();
            _beaconGroundGlowSr.sprite = _smokePuffSprite;
            _beaconGroundGlowSr.color = glowCol;

            var beamGo = new GameObject("SkyBeam");
            beamGo.transform.SetParent(_beaconWorldGo.transform, false);
            beamGo.transform.localPosition = new Vector3(0f, 13.5f, 0f);
            beamGo.transform.localScale = new Vector3(0.78f, 3.4f, 1f);
            _skyBeamSr = beamGo.AddComponent<SpriteRenderer>();
            _skyBeamSr.sprite = _skyBeamSprite;
            _skyBeamSr.color = outerCol;

            var coreGo = new GameObject("SkyBeamCore");
            coreGo.transform.SetParent(_beaconWorldGo.transform, false);
            coreGo.transform.localPosition = new Vector3(0f, 13.5f, 0f);
            coreGo.transform.localScale = new Vector3(0.24f, 3.4f, 1f);
            _skyBeamCoreSr = coreGo.AddComponent<SpriteRenderer>();
            _skyBeamCoreSr.sprite = _skyBeamSprite;
            _skyBeamCoreSr.color = coreCol;

            int pOrder = SyncAirdropWorldEntityLayer(_beaconWorldGo, 6, true);
            if (_beaconShadowSr != null) _beaconShadowSr.sortingOrder = pOrder - 1;
            if (_beaconGroundGlowSr != null) _beaconGroundGlowSr.sortingOrder = pOrder + 1;
            if (_beaconBallSr != null) _beaconBallSr.sortingOrder = pOrder + 6;
            if (_skyBeamSr != null) _skyBeamSr.sortingOrder = pOrder + 14;
            if (_skyBeamCoreSr != null) _skyBeamCoreSr.sortingOrder = pOrder + 15;
        }

        [HideFromIl2Cpp]
        private void PulseBeaconLaserAndSpawnSmoke()
        {
            bool isTact = (_activeMissionMode == AirdropMode.Tactical);
            float p = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 7.5f);
            if (_skyBeamSr != null)
            {
                _skyBeamSr.color = isTact
                    ? new Color(1.0f, 0.18f, 0.16f, p * 0.90f)
                    : new Color(0.15f, 0.78f, 1.0f, p * 0.88f);
            }
            if (_skyBeamCoreSr != null)
            {
                _skyBeamCoreSr.color = isTact
                    ? new Color(1.0f, 0.85f, 0.82f, 0.92f + 0.08f * p)
                    : new Color(0.84f, 0.98f, 1.0f, 0.92f + 0.08f * p);
            }
            if (_beaconGroundGlowSr != null)
            {
                _beaconGroundGlowSr.color = isTact
                    ? new Color(1.0f, 0.20f, 0.15f, p * 0.45f)
                    : new Color(0.15f, 0.82f, 1.0f, p * 0.42f);
            }
        }

        [HideFromIl2Cpp]
        private void DestroyBeaconVisuals()
        {
            if (_beaconWorldGo != null) { UnityEngine.Object.Destroy(_beaconWorldGo); _beaconWorldGo = null; }
            _beaconBallSr = null;
            _beaconShadowSr = null;
            _beaconGroundGlowSr = null;
            _skyBeamSr = null;
            _skyBeamCoreSr = null;
        }

        [HideFromIl2Cpp]
        private void SpawnHeavyDrone(Vector2 startPos, bool carrySupplyPod = false, bool useGunshipModel = false, bool isMechLift = false)
        {
            DestroyHeavyDrone();
            EnsureAirdropWorldSprites();

            _airdropDroneGo = new GameObject("AE_HeavyCargoDrone");
            _airdropDroneGo.hideFlags = HideFlags.HideAndDontSave;
            _airdropDroneGo.transform.position = new Vector3(startPos.x, startPos.y, 0f);

            var bodyGo = new GameObject("Body");
            bodyGo.transform.SetParent(_airdropDroneGo.transform, false);
            bodyGo.transform.localPosition = new Vector3(0f, 3.2f, 0f);
            bodyGo.transform.localScale = new Vector3(1.15f, 1.15f, 1f);
            _airdropDroneBodySr = bodyGo.AddComponent<SpriteRenderer>();
            _airdropDroneBodySr.sprite = _heavyDroneSprite;

            var podGo = new GameObject("SlungPod");
            podGo.transform.SetParent(_airdropDroneGo.transform, false);
            podGo.transform.localPosition = new Vector3(0f, 1.85f, 0f);
            podGo.transform.localScale = new Vector3(0.88f, 0.88f, 1f);
            _airdropDronePodSr = podGo.AddComponent<SpriteRenderer>();
            _airdropDronePodSr.sprite = _supplyPodSprite;

            var shGo = new GameObject("Shadow");
            shGo.transform.SetParent(_airdropDroneGo.transform, false);
            _airdropDroneShadowSr = shGo.AddComponent<SpriteRenderer>();
            _airdropDroneShadowSr.sprite = _heavyDroneShadowSprite;
            shGo.transform.localScale = new Vector3(1.4f, 1.1f, 1f);

            _airdropDroneCarryPayload3D = carrySupplyPod;
            _airdropDroneIsGunship = useGunshipModel;
            _airdropDronePrevPos = startPos;
            _airdropDroneHasPrevPos = true;
            Vector2 initVec = _droneHoverPos - startPos;
            _airdropDroneHeading2D = initVec.sqrMagnitude > 0.25f ? initVec.normalized : new Vector2(0.55f, -0.83f);

            string modelId = useGunshipModel ? "heavy_gunship" : "heavy_skycrane";
            string liveryId = useGunshipModel ? "obsidian_guard" : "wasteland_olive";
            float quadSize = useGunshipModel ? 4.85f : 4.65f;
            float camFocusY = useGunshipModel ? -0.20f : -0.35f;

            _airdropDrone3DRig = Drone3DRigInstance.TryCreate(
                modelId,
                liveryId,
                _airdropDroneGo.transform,
                worldQuadSize: quadSize,
                orthoHalfSize: 2.75f,
                camFocusOffsetY: camFocusY,
                rtPixels: 300,
                renderInterval: 0.030f,
                quadLocalPos: new Vector3(0f, 3.2f, 0f));

            if (isMechLift)
            {
                // Twin Heavy Skycrane Drone #2
                _airdropMechDroneRig2 = Drone3DRigInstance.TryCreate(
                    "heavy_skycrane",
                    "wasteland_olive",
                    _airdropDroneGo.transform,
                    worldQuadSize: 4.65f,
                    orthoHalfSize: 2.75f,
                    camFocusOffsetY: -0.35f,
                    rtPixels: 300,
                    renderInterval: 0.030f,
                    quadLocalPos: new Vector3(1.9f, 3.65f, 0f));

                var shGo2 = new GameObject("Shadow2");
                shGo2.transform.SetParent(_airdropDroneGo.transform, false);
                _airdropMechShadowSr2 = shGo2.AddComponent<SpriteRenderer>();
                _airdropMechShadowSr2.sprite = _heavyDroneShadowSprite;
                shGo2.transform.localScale = new Vector3(1.35f, 1.0f, 1f);

                _slungMechCurrentLocalY = 10.55f;
                _airdropMechSlungGo = BridgeCreateSlungMech3D(_escrowMechInvId, _airdropDroneGo.transform, _slungMechCurrentLocalY);

                // 4 Taut Steel Hoist Cables
                if (_mechHoistCableMat == null)
                {
                    Shader cSh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                    _mechHoistCableMat = new Material(cSh != null ? cSh : Shader.Find("Standard"));
                    _mechHoistCableMat.hideFlags = HideFlags.HideAndDontSave;
                }
                for (int c = 0; c < _mechHoistCables.Length; c++)
                {
                    var cGo = new GameObject("HoistCable_" + c);
                    cGo.hideFlags = HideFlags.HideAndDontSave;
                    cGo.transform.SetParent(_airdropDroneGo.transform, false);
                    var lr = cGo.AddComponent<LineRenderer>();
                    lr.useWorldSpace = false;
                    lr.positionCount = 2;
                    lr.startWidth = 0.045f;
                    lr.endWidth = 0.045f;
                    Color cableCol = new Color(0.72f, 0.76f, 0.80f, 0.92f);
                    lr.startColor = cableCol;
                    lr.endColor = cableCol;
                    lr.sharedMaterial = _mechHoistCableMat;
                    _mechHoistCables[c] = lr;
                }
            }

            bool has3D = _enableDrone3DMode && _airdropDrone3DRig != null;
            _airdropDrone3DRig?.SetActive(has3D);
            _airdropMechDroneRig2?.SetActive(has3D && _airdropMechDroneRig2 != null);
            if (has3D)
            {
                _airdropDroneBodySr.enabled = false;
                podGo.SetActive(false);
            }
            else
            {
                _airdropDroneBodySr.enabled = true;
                podGo.SetActive(carrySupplyPod);
            }

            int pOrder = SyncAirdropWorldEntityLayer(_airdropDroneGo, 15, true);
            SyncDroneChildOrders(pOrder);
            int targetSortId = _airdropDroneShadowSr != null ? _airdropDroneShadowSr.sortingLayerID : 0;
            if (_airdropDrone3DRig != null)
            {
                _airdropDrone3DRig.SyncSorting(_airdropDroneGo.layer, targetSortId, pOrder + 15);
                if (has3D)
                {
                    _airdropDrone3DRig.UpdatePoseAndRender(
                        _airdropDroneHeading2D, 10f, 0f, _airdropDroneRotorDeg, _airdropDroneRadarDeg,
                        _airdropDroneCarryPayload3D, Time.unscaledTime, true);
                }
            }
            if (_airdropMechDroneRig2 != null)
            {
                _airdropMechDroneRig2.SyncSorting(_airdropDroneGo.layer, targetSortId, pOrder + 16);
                if (has3D)
                {
                    _airdropMechDroneRig2.UpdatePoseAndRender(
                        _airdropDroneHeading2D, 10f, 0f, _airdropDroneRotorDeg + 45f, _airdropDroneRadarDeg,
                        false, Time.unscaledTime, true);
                }
            }
            if (_airdropMechSlungGo != null)
            {
                BridgeSyncSlungMechSorting(_airdropMechSlungGo, _airdropDroneGo.layer, targetSortId, pOrder + 12);
            }
            if (_airdropMechShadowSr2 != null) _airdropMechShadowSr2.sortingOrder = pOrder - 1;
        }

        [HideFromIl2Cpp]
        private void UpdateHeavyDroneTransform(Vector2 groundPos, float height)
        {
            if (_airdropDroneGo == null) return;
            _airdropDroneGo.transform.position = new Vector3(groundPos.x, groundPos.y, 0f);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            float hoverBob = Mathf.Sin(Time.unscaledTime * 8f) * 0.08f;
            bool has3D = _enableDrone3DMode && _airdropDrone3DRig != null;
            _airdropDrone3DRig?.SetActive(has3D);
            _airdropMechDroneRig2?.SetActive(has3D && _airdropMechDroneRig2 != null);
            bool isTwinMechLift = _airdropMechDroneRig2 != null;

            bool isMoving = false;
            if (_airdropDroneHasPrevPos)
            {
                Vector2 delta = groundPos - _airdropDronePrevPos;
                if (delta.sqrMagnitude > 0.0004f)
                {
                    isMoving = true;
                    _airdropDroneHeading2D = Vector2.Lerp(_airdropDroneHeading2D, delta.normalized, Mathf.Clamp01(dt * 8f)).normalized;
                }
            }
            _airdropDronePrevPos = groundPos;
            _airdropDroneHasPrevPos = true;

            Vector2 side = new Vector2(-_airdropDroneHeading2D.y, _airdropDroneHeading2D.x);
            if (side.sqrMagnitude < 0.01f) side = Vector2.right;
            else side.Normalize();

            if (_airdropDroneBodySr != null)
            {
                _airdropDroneBodySr.enabled = !has3D;
                if (!has3D)
                {
                    Sprite rotorSprite = ((int)(Time.unscaledTime * 18f) & 1) == 0
                        ? _heavyDroneSprite
                        : (_heavyDroneSpriteAlt ?? _heavyDroneSprite);
                    if (rotorSprite != null && _airdropDroneBodySr.sprite != rotorSprite)
                        _airdropDroneBodySr.sprite = rotorSprite;
                    _airdropDroneBodySr.transform.localPosition = new Vector3(0f, height + hoverBob, 0f);
                }
            }
            if (_airdropDronePodSr != null)
            {
                if (!has3D && _airdropDroneCarryPayload3D)
                {
                    if (!_airdropDronePodSr.gameObject.activeSelf) _airdropDronePodSr.gameObject.SetActive(true);
                    float sway = Mathf.Sin(Time.unscaledTime * 5f) * 0.04f;
                    _airdropDronePodSr.transform.localPosition = new Vector3(sway, Mathf.Max(0.4f, height - 1.35f + hoverBob * 0.6f), 0f);
                }
                else if (_airdropDronePodSr.gameObject.activeSelf)
                {
                    _airdropDronePodSr.gameObject.SetActive(false);
                }
            }
            if (_airdropDroneShadowSr != null)
            {
                float sc = Mathf.Clamp(1.6f - height * 0.1f, 0.55f, 1.5f);
                _airdropDroneShadowSr.transform.localScale = new Vector3(sc, sc * 0.8f, 1f);
                _airdropDroneShadowSr.transform.localPosition = isTwinMechLift
                    ? new Vector3(-side.x * 1.85f, -side.y * 0.75f, 0f)
                    : Vector3.zero;
            }
            if (_airdropMechShadowSr2 != null)
            {
                float sc = Mathf.Clamp(1.6f - height * 0.1f, 0.55f, 1.5f);
                _airdropMechShadowSr2.transform.localScale = new Vector3(sc, sc * 0.8f, 1f);
                _airdropMechShadowSr2.transform.localPosition = new Vector3(side.x * 1.85f, side.y * 0.75f, 0f);
            }

            int pOrder = SyncAirdropWorldEntityLayer(_airdropDroneGo, 15, true);
            SyncDroneChildOrders(pOrder);
            int targetSortId = _airdropDroneShadowSr != null ? _airdropDroneShadowSr.sortingLayerID : 0;
            if (_airdropMechShadowSr2 != null) _airdropMechShadowSr2.sortingOrder = pOrder - 1;

            if (has3D)
            {
                _airdropDroneRotorDeg = (_airdropDroneRotorDeg + dt * 1180f) % 3600f;
                _airdropDroneRadarDeg = (_airdropDroneRadarDeg + dt * 210f) % 3600f;

                Vector3 d1Pos = isTwinMechLift
                    ? new Vector3(-side.x * 1.85f, height + hoverBob - side.y * 0.35f, 0f)
                    : new Vector3(0f, height + hoverBob, 0f);

                _airdropDrone3DRig.SyncSorting(_airdropDroneGo.layer, targetSortId, pOrder + 15);
                _airdropDrone3DRig.SetQuadLocalPosition(d1Pos);
                _airdropDrone3DRig.UpdatePoseAndRender(
                    _airdropDroneHeading2D,
                    isMoving ? 10.5f : 2.5f,
                    0f,
                    _airdropDroneRotorDeg,
                    _airdropDroneRadarDeg,
                    _airdropDroneCarryPayload3D,
                    Time.unscaledTime);

                if (isTwinMechLift)
                {
                    float hoverBob2 = Mathf.Sin(Time.unscaledTime * 8f + 1.1f) * 0.08f;
                    Vector3 d2Pos = new Vector3(side.x * 1.85f, height + hoverBob2 + side.y * 0.35f, 0f);
                    _airdropMechDroneRig2.SyncSorting(_airdropDroneGo.layer, targetSortId, pOrder + 16);
                    _airdropMechDroneRig2.SetQuadLocalPosition(d2Pos);
                    _airdropMechDroneRig2.UpdatePoseAndRender(
                        _airdropDroneHeading2D,
                        isMoving ? 10.5f : 2.5f,
                        0f,
                        _airdropDroneRotorDeg + 55f,
                        _airdropDroneRadarDeg,
                        false,
                        Time.unscaledTime);

                    if (_airdropMechSlungGo != null)
                    {
                        bool isFreefallDrop = _airdropStage == AirdropStage.Mode3WinchLowering;
                        float sway = isFreefallDrop ? 0f : Mathf.Sin(Time.unscaledTime * 4.5f) * 0.05f;
                        Vector3 mechPos = new Vector3(sway, _slungMechCurrentLocalY + (isFreefallDrop ? 0f : hoverBob * 0.4f), 0f);
                        _airdropMechSlungGo.transform.localPosition = mechPos;
                        BridgeSyncSlungMechSorting(_airdropMechSlungGo, _airdropDroneGo.layer, targetSortId, pOrder + 12);

                        if (isFreefallDrop)
                        {
                            float dropProg = Mathf.Clamp01(1f - _slungMechCurrentLocalY / 10.55f);
                            if (_airdropDroneShadowSr != null)
                            {
                                float sc = Mathf.Lerp(0.45f, 1.65f, dropProg);
                                _airdropDroneShadowSr.transform.localScale = new Vector3(sc, sc * 0.8f, 1f);
                                _airdropDroneShadowSr.transform.localPosition = Vector3.zero;
                            }
                            if (_airdropMechShadowSr2 != null)
                            {
                                _airdropMechShadowSr2.transform.localScale = new Vector3(0.45f, 0.36f, 1f);
                            }
                            for (int c = 0; c < _mechHoistCables.Length; c++)
                            {
                                var lr = _mechHoistCables[c];
                                if (lr != null && lr.gameObject.activeSelf) lr.gameObject.SetActive(false);
                            }
                        }
                        else
                        {
                            // Update 4 taut steel hoist cables from Twin Drones to Mech shoulder rigging lugs
                            Vector3 shL = mechPos + new Vector3(-0.52f, 1.05f, 0f);
                            Vector3 shR = mechPos + new Vector3(0.52f, 1.05f, 0f);
                            Vector3 wFore = new Vector3(_airdropDroneHeading2D.x * 0.25f, _airdropDroneHeading2D.y * 0.14f - 0.18f, 0f);
                            Vector3[] topPts = { d1Pos + wFore, d1Pos - wFore, d2Pos + wFore, d2Pos - wFore };
                            Vector3[] botPts = { shL, shL, shR, shR };
                            for (int c = 0; c < _mechHoistCables.Length; c++)
                            {
                                var lr = _mechHoistCables[c];
                                if (lr == null || !lr.gameObject.activeSelf) continue;
                                lr.sortingLayerID = targetSortId;
                                lr.sortingOrder = pOrder + 13;
                                lr.SetPosition(0, topPts[c]);
                                lr.SetPosition(1, botPts[c]);
                            }
                        }
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void DestroyHeavyDrone()
        {
            _airdropDrone3DRig?.Dispose();
            _airdropDrone3DRig = null;
            _airdropMechDroneRig2?.Dispose();
            _airdropMechDroneRig2 = null;
            if (_airdropMechSlungGo != null)
            {
                BridgeDestroySlungMech3D(_airdropMechSlungGo);
                _airdropMechSlungGo = null;
            }
            for (int c = 0; c < _mechHoistCables.Length; c++)
            {
                if (_mechHoistCables[c] != null && _mechHoistCables[c].gameObject != null)
                    UnityEngine.Object.Destroy(_mechHoistCables[c].gameObject);
                _mechHoistCables[c] = null;
            }
            _airdropMechShadowSr2 = null;
            _airdropDroneHasPrevPos = false;
            _airdropDroneIsGunship = false;
            if (_airdropDroneGo != null) { UnityEngine.Object.Destroy(_airdropDroneGo); _airdropDroneGo = null; }
            _airdropDroneBodySr = null;
            _airdropDroneShadowSr = null;
            _airdropDronePodSr = null;
        }

        [HideFromIl2Cpp]
        private void DestroySupplyPodInstance(LandedSupplyPodInstance pod)
        {
            if (pod == null) return;
            try
            {
                if (pod.Inventory != null) LootInventoryPanel.CloseIfShowing(pod.Inventory);
            }
            catch { }
            try { pod.Rig3D?.Dispose(); } catch { }
            pod.Rig3D = null;
            if (pod.RootGo != null)
            {
                try { if (InteractManager.instance != null) InteractManager.instance.RemoveInteract(pod.RootGo); } catch { }
                UnityEngine.Object.Destroy(pod.RootGo);
                pod.RootGo = null;
            }
            pod.FallbackBodySr = null;
            pod.ShadowSr = null;
            pod.TopLampGlowSr = null;
            pod.Inventory = null;
            pod.InteractObjData = null;
            pod.OpenInteractData = null;
            pod.ReturnInteractData = null;
            _landedSupplyPods.Remove(pod);
            if (_returningPod == pod) _returningPod = null;
        }

        [HideFromIl2Cpp]
        private void DestroyAllSupplyPodEntities()
        {
            for (int i = _landedSupplyPods.Count - 1; i >= 0; i--)
            {
                DestroySupplyPodInstance(_landedSupplyPods[i]);
            }
            _landedSupplyPods.Clear();
            _returningPod = null;
        }

        [HideFromIl2Cpp]
        private ThrowableBlastSpec GetThrowableBlastSpec(int itemId)
        {
            ThrowableBlastSpec cached;
            if (_throwableSpecCache.TryGetValue(itemId, out cached))
                return cached;

            var spec = new ThrowableBlastSpec
            {
                Radius = 3.2f,
                ExplodeDelay = 1.5f,
                RingColor = new Color(1.0f, 0.22f, 0.16f, 1f)
            };

            try
            {
                var prefab = Resources.Load<GameObject>("Item/Throwable/" + itemId);
                if (prefab != null)
                {
                    float r = 0f;
                    float delay = 1.5f;
                    bool isFire = false;
                    bool isAcid = false;
                    bool isLowDmg = false;

                    try { if (prefab.GetComponent<BasicFireBomb>() != null) isFire = true; } catch { }

                    BasicGrenade grenade = null;
                    try { grenade = prefab.GetComponent<BasicGrenade>(); } catch { }
                    if (grenade != null)
                    {
                        if (grenade.explodeDelay > 0.05f)
                            delay = Mathf.Clamp(grenade.explodeDelay, 0.15f, 8.0f);

                        if (grenade.explodePref != null)
                        {
                            BasicExplosion exp = null;
                            try { exp = grenade.explodePref.GetComponent<BasicExplosion>(); } catch { }
                            if (exp == null) { try { exp = grenade.explodePref.GetComponentInChildren<BasicExplosion>(true); } catch { } }
                            if (exp != null)
                            {
                                r = Mathf.Max(exp.ExplodeRange, exp.explodeRange);
                                if (exp.igniteTerrainRate > 0.1f) isFire = true;
                                if (exp.explodeDamage <= 1.0f && !isFire) isLowDmg = true;
                            }

                            BoomerExplosionEffect boomer = null;
                            try { boomer = grenade.explodePref.GetComponent<BoomerExplosionEffect>(); } catch { }
                            if (boomer == null) { try { boomer = grenade.explodePref.GetComponentInChildren<BoomerExplosionEffect>(true); } catch { } }
                            if (boomer != null)
                            {
                                if (boomer.acidRange > r) r = boomer.acidRange;
                                isAcid = true;
                            }
                        }

                        if (r < 0.25f && grenade.ExplodeRangeHint > 0.25f)
                            r = grenade.ExplodeRangeHint;
                    }

                    if (isFire && r < 2.2f) r = 2.6f;
                    if (r < 0.25f) r = 3.2f;

                    spec.Radius = Mathf.Clamp(r, 1.2f, 16.0f);
                    spec.ExplodeDelay = delay;
                    if (isAcid)
                        spec.RingColor = new Color(0.32f, 0.98f, 0.38f, 1f);
                    else if (isFire)
                        spec.RingColor = new Color(1.0f, 0.52f, 0.12f, 1f);
                    else if (isLowDmg)
                        spec.RingColor = new Color(0.30f, 0.88f, 1.0f, 1f);
                    else
                        spec.RingColor = new Color(1.0f, 0.22f, 0.16f, 1f);
                }
            }
            catch { }

            _throwableSpecCache[itemId] = spec;
            return spec;
        }

        [HideFromIl2Cpp]
        private void SpawnMode2BlastWarningZones(Vector2 centerPos)
        {
            DestroyWarningRing();
            EnsureAirdropWorldSprites();

            _mode2MaxDetonateWait = 1.6f;
            float maxWait = 0f;
            Vector2 dropOrigin = centerPos + new Vector2(0f, 1.5f);

            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
            {
                var it = _escrowCornerThrowables[c];
                if (it == null || it.itemId < 0) continue;

                ThrowableBlastSpec spec = GetThrowableBlastSpec(it.itemId);
                Vector2 targetPt = centerPos + MODE2_CORNER_OFFSETS[c];
                float flightSec = Vector2.Distance(dropOrigin, targetPt) / 12.0f;
                float detWait = flightSec + spec.ExplodeDelay + 0.12f;
                if (detWait > maxWait) maxWait = detWait;

                var zoneGo = new GameObject("AE_Mode2BlastZone_" + c);
                zoneGo.hideFlags = HideFlags.HideAndDontSave;
                zoneGo.transform.position = new Vector3(targetPt.x, targetPt.y, 0f);

                var areaGo = new GameObject("Area");
                areaGo.transform.SetParent(zoneGo.transform, false);
                areaGo.transform.localScale = new Vector3(spec.Radius, spec.Radius, 1f);
                var areaSr = areaGo.AddComponent<SpriteRenderer>();
                areaSr.sprite = _blastFillUnitSprite ?? _warningRingSprite;
                areaSr.color = spec.RingColor;

                var retGo = new GameObject("Reticle");
                retGo.transform.SetParent(zoneGo.transform, false);
                retGo.transform.localScale = new Vector3(0.95f, 0.95f, 1f);
                var retSr = retGo.AddComponent<SpriteRenderer>();
                retSr.sprite = _blastReticleSprite;
                retSr.color = spec.RingColor;

                int pOrder = SyncAirdropWorldEntityLayer(zoneGo, -1, true);
                areaSr.sortingOrder = pOrder - 2;
                retSr.sortingOrder = pOrder - 1;

                _mode2BlastZones.Add(new Mode2BlastZoneVisual
                {
                    RootGo = zoneGo,
                    AreaSr = areaSr,
                    ReticleSr = retSr,
                    WorldPos = targetPt,
                    Radius = spec.Radius,
                    DetonateAfterLaunchSec = detWait,
                    BaseColor = spec.RingColor
                });
            }

            if (maxWait > 0f)
                _mode2MaxDetonateWait = maxWait;

            if (_mode2BlastZones.Count == 0)
            {
                // 纯中心炮塔空投未装角位爆炸物时，显示中心 1.6m 安全落点圈
                var dropGo = new GameObject("AE_Mode2TurretDropZone");
                dropGo.hideFlags = HideFlags.HideAndDontSave;
                dropGo.transform.position = new Vector3(centerPos.x, centerPos.y, 0f);
                var areaGo = new GameObject("Area");
                areaGo.transform.SetParent(dropGo.transform, false);
                areaGo.transform.localScale = new Vector3(1.6f, 1.6f, 1f);
                var areaSr = areaGo.AddComponent<SpriteRenderer>();
                areaSr.sprite = _blastFillUnitSprite ?? _warningRingSprite;
                Color cCol = new Color(0.28f, 0.88f, 1.0f, 1f);
                areaSr.color = cCol;

                var retGo = new GameObject("Reticle");
                retGo.transform.SetParent(dropGo.transform, false);
                retGo.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
                var retSr = retGo.AddComponent<SpriteRenderer>();
                retSr.sprite = _blastReticleSprite;
                retSr.color = cCol;

                int pOrder = SyncAirdropWorldEntityLayer(dropGo, -1, true);
                areaSr.sortingOrder = pOrder - 2;
                retSr.sortingOrder = pOrder - 1;

                _mode2BlastZones.Add(new Mode2BlastZoneVisual
                {
                    RootGo = dropGo,
                    AreaSr = areaSr,
                    ReticleSr = retSr,
                    WorldPos = centerPos,
                    Radius = 1.6f,
                    DetonateAfterLaunchSec = 999f,
                    BaseColor = cCol
                });
            }
        }

        [HideFromIl2Cpp]
        private void SpawnWarningRing(Vector2 pos)
        {
            SpawnMode2BlastWarningZones(pos);
        }

        [HideFromIl2Cpp]
        private void UpdateWarningRingPulse(bool postLaunch = false, float postLaunchElapsed = 0f)
        {
            float pulse = 0.58f + 0.42f * Mathf.Sin(Time.unscaledTime * 14f);
            if (_warningRingSr != null)
            {
                _warningRingSr.color = new Color(1f, 0.25f, 0.15f, pulse);
            }
            for (int i = 0; i < _mode2BlastZones.Count; i++)
            {
                var z = _mode2BlastZones[i];
                if (z == null || z.RootGo == null) continue;
                if (postLaunch && postLaunchElapsed >= z.DetonateAfterLaunchSec)
                {
                    if (z.RootGo.activeSelf) z.RootGo.SetActive(false);
                    continue;
                }
                if (!z.RootGo.activeSelf) z.RootGo.SetActive(true);
                float urgentPulse = postLaunch
                    ? (0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 22f + i))
                    : pulse;
                if (z.AreaSr != null)
                {
                    z.AreaSr.color = new Color(z.BaseColor.r, z.BaseColor.g, z.BaseColor.b, urgentPulse);
                    if (z.AreaSr.transform != null)
                        z.AreaSr.transform.Rotate(0f, 0f, 24f * Time.deltaTime);
                }
                if (z.ReticleSr != null)
                {
                    float rScale = 0.88f + 0.14f * Mathf.Sin(Time.unscaledTime * 16f + i);
                    z.ReticleSr.transform.localScale = new Vector3(rScale, rScale, 1f);
                    z.ReticleSr.color = new Color(z.BaseColor.r, z.BaseColor.g, z.BaseColor.b, Mathf.Clamp01(urgentPulse + 0.15f));
                }
            }
        }

        [HideFromIl2Cpp]
        private void DestroyWarningRing()
        {
            if (_warningRingGo != null) { UnityEngine.Object.Destroy(_warningRingGo); _warningRingGo = null; }
            _warningRingSr = null;
            for (int i = 0; i < _mode2BlastZones.Count; i++)
            {
                var z = _mode2BlastZones[i];
                if (z != null && z.RootGo != null)
                    UnityEngine.Object.Destroy(z.RootGo);
            }
            _mode2BlastZones.Clear();
        }

        [HideFromIl2Cpp]
        private void SpawnSingleSmokePuff(Vector2 pos, Vector2 vel, float lifetime, Color col)
        {
            if (_smokePuffs.Count >= 18) return;
            EnsureAirdropWorldSprites();
            var go = new GameObject("AE_SmokePuff");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = _smokePuffSprite;
            sr.color = col;
            SyncAirdropWorldEntityLayer(go, 10, false);
            _smokePuffs.Add(new AirdropSmokePuff
            {
                Go = go,
                Sr = sr,
                BasePos = pos,
                DriftVel = vel,
                Age = 0f,
                Lifetime = lifetime,
                StartScale = 0.28f,
                EndScale = 1.35f,
                BaseColor = col
            });
        }

        [HideFromIl2Cpp]
        private void UpdateSmokePuffs()
        {
            float dt = Time.deltaTime;
            for (int i = _smokePuffs.Count - 1; i >= 0; i--)
            {
                var sp = _smokePuffs[i];
                if (sp == null || sp.Go == null) { _smokePuffs.RemoveAt(i); continue; }
                sp.Age += dt;
                if (sp.Age >= sp.Lifetime)
                {
                    UnityEngine.Object.Destroy(sp.Go);
                    _smokePuffs.RemoveAt(i);
                    continue;
                }
                float t = sp.Age / sp.Lifetime;
                Vector2 p = sp.BasePos + sp.DriftVel * sp.Age;
                sp.Go.transform.position = new Vector3(p.x, p.y, 0f);
                float sc = Mathf.Lerp(sp.StartScale, sp.EndScale, t);
                sp.Go.transform.localScale = new Vector3(sc, sc, 1f);
                if (sp.Sr != null)
                {
                    var c = sp.BaseColor;
                    c.a = sp.BaseColor.a * (1f - t);
                    sp.Sr.color = c;
                }
            }
        }

        [HideFromIl2Cpp]
        private void ClearAllSmokePuffs()
        {
            for (int i = 0; i < _smokePuffs.Count; i++)
            {
                if (_smokePuffs[i] != null && _smokePuffs[i].Go != null)
                    UnityEngine.Object.Destroy(_smokePuffs[i].Go);
            }
            _smokePuffs.Clear();
        }

        // ==========================================
        // 12. 客机全图无视距离远程调用房主基地空投代理
        // ==========================================
        [HideFromIl2Cpp]
        private static ItemData CreateCleanAirdropProxySampleItem(ItemManager im, ItemAttr attr)
        {
            if (attr == null) return null;
            var item = new ItemData
            {
                itemId = attr.itemId,
                itemNumberFloat = 1f,
                durability = 100f
            };
            if (attr.itemType == ItemType.RangedWeapon)
            {
                try { ItemManager.EnsureRangedWeaponProperties(item); } catch { }
            }
            return item;
        }

        [HideFromIl2Cpp]
        private static string SerializeAirdropItemToken(ItemData item)
        {
            if (item == null || item.itemId < 0) return "";
            try
            {
                if (NetSharedInventory.instance != null)
                {
                    var bytes = NetSharedInventory.SerializeItem(item);
                    if (bytes != null && bytes.Length > 0)
                    {
                        byte[] managed = new byte[bytes.Length];
                        for (int i = 0; i < bytes.Length; i++) managed[i] = bytes[i];
                        return "B|" + Convert.ToBase64String(managed);
                    }
                }
            }
            catch { }
            return string.Format(CultureInfo.InvariantCulture, "S|{0}|{1:0.##}|{2:0.##}",
                item.itemId,
                Mathf.Max(1f, item.itemNumberFloat),
                item.durability);
        }

        [HideFromIl2Cpp]
        private static ItemData DeserializeAirdropItemToken(string token)
        {
            if (string.IsNullOrEmpty(token)) return null;
            var im = ItemManager.instance;
            if (token.StartsWith("B|", StringComparison.Ordinal))
            {
                try
                {
                    byte[] raw = Convert.FromBase64String(token.Substring(2));
                    var il2cppBytes = new Il2CppStructArray<byte>(raw.Length);
                    for (int i = 0; i < raw.Length; i++) il2cppBytes[i] = raw[i];
                    var item = NetSharedInventory.DeserializeItem(il2cppBytes);
                    if (item != null && item.itemId >= 0) return item;
                }
                catch { }
                return null;
            }
            if (token.StartsWith("S|", StringComparison.Ordinal) && im != null)
            {
                string[] segs = token.Split('|');
                int itemId;
                float cnt, dur;
                if (segs.Length >= 4 &&
                    int.TryParse(segs[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out itemId) &&
                    TryParseInvariantFloat(segs[2], out cnt) &&
                    TryParseInvariantFloat(segs[3], out dur))
                {
                    var attr = im.GetItemAttrById(itemId);
                    if (attr == null || attr.isMissingMod) return null;
                    if (attr.itemType == ItemType.RangedWeapon || attr.itemType == ItemType.MeleeWeapon)
                    {
                        var item = new ItemData
                        {
                            itemId = itemId,
                            itemNumberFloat = Mathf.Max(1f, cnt),
                            durability = dur
                        };
                        if (attr.itemType == ItemType.RangedWeapon)
                        {
                            try { ItemManager.EnsureRangedWeaponProperties(item); } catch { }
                        }
                        return item;
                    }
                    var rnd = im.GetRandomDataByAttr(attr, false, false);
                    if (rnd != null)
                    {
                        rnd.itemNumberFloat = Mathf.Max(1f, cnt);
                        rnd.durability = dur;
                    }
                    return rnd;
                }
            }
            return null;
        }

        [HideFromIl2Cpp]
        private static string FormatAirdropTermAnchorMeta(Vector2 pos, int z, string mapId)
        {
            string cleanMap = string.IsNullOrEmpty(mapId)
                ? ""
                : mapId.Replace("|", "").Replace("~", "").Replace(":", "").Replace("\r", "").Replace("\n", "").Trim();
            if (!string.IsNullOrEmpty(cleanMap))
                return string.Format(CultureInfo.InvariantCulture, "{0:0.##}|{1:0.##}|{2}|{3}", pos.x, pos.y, z, cleanMap);
            return string.Format(CultureInfo.InvariantCulture, "{0:0.##}|{1:0.##}|{2}", pos.x, pos.y, z);
        }

        [HideFromIl2Cpp]
        private static bool ParseAirdropTermAnchorMeta(string meta, out Vector2 pos, out int z)
        {
            string unusedMapId;
            return ParseAirdropTermAnchorMeta(meta, out pos, out z, out unusedMapId);
        }

        [HideFromIl2Cpp]
        private static bool ParseAirdropTermAnchorMeta(string meta, out Vector2 pos, out int z, out string mapId)
        {
            pos = Vector2.zero;
            z = 0;
            mapId = "";
            if (string.IsNullOrEmpty(meta)) return false;
            string[] segs = meta.Split('|');
            float px, py;
            if (segs.Length >= 2 &&
                TryParseInvariantFloat(segs[0], out px) &&
                TryParseInvariantFloat(segs[1], out py))
            {
                if (segs.Length >= 3) int.TryParse(segs[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out z);
                if (segs.Length >= 4) mapId = (segs[3] ?? "").Trim();
                pos = new Vector2(px, py);
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void SendAirdropNetChunked(string cmd, string reqId, string metaHeader, string payload)
        {
            if (!AETerminalDirectNet.IsOnline()) return;
            string fullBody = (metaHeader ?? "") + "~" + (payload ?? "");
            const int maxSlice = 3600;
            var slices = new List<string>();
            if (fullBody.Length == 0)
            {
                slices.Add("");
            }
            else
            {
                for (int i = 0; i < fullBody.Length; i += maxSlice)
                {
                    slices.Add(fullBody.Substring(i, Math.Min(maxSlice, fullBody.Length - i)));
                }
            }
            if (slices.Count > 1024)
            {
                AETerminalPlugin.LogSource?.LogWarning($"[SmartTerminal] 空投联机指令 {cmd} 体积超限({slices.Count}片)，取消发送。");
                return;
            }
            for (int i = 0; i < slices.Count; i++)
            {
                _outgoingAirdropNetQueue.Enqueue($"__AENET__:{cmd}:{reqId}:{i}:{slices.Count}:{slices[i]}");
            }
            DrainAirdropOutgoingQueue(4, slices.Count == 1 && _outgoingAirdropNetQueue.Count == 1);
        }

        [HideFromIl2Cpp]
        private void DrainAirdropOutgoingQueue(int maxPerTick, bool forceImmediateSingle = false)
        {
            if (_outgoingAirdropNetQueue.Count == 0) return;
            if (!AETerminalDirectNet.IsOnline())
            {
                _outgoingAirdropNetQueue.Clear();
                return;
            }
            float now = Time.unscaledTime;
            if (!forceImmediateSingle && now < _nextAirdropSendAt) return;
            BroadcastAeNet(_outgoingAirdropNetQueue.Dequeue());
            _nextAirdropSendAt = now + 0.04f;
        }

        [HideFromIl2Cpp]
        private void FlushPendingRemoteReturnFallbackToFeet(string reasonMsg)
        {
            if (_pendingRemoteRetItems == null || _pendingRemoteRetItems.Count == 0)
            {
                _pendingRemoteRetItems = null;
                _pendingRemoteRetId = "";
                return;
            }
            var gc = GameController.instance;
            var p = gc != null ? gc.playerCharacter : null;
            Vector2 dropPos = p != null ? (Vector2)p.transform.position : _pendingRemoteRetDropPos;
            sbyte dropZ = (p != null && p.characterData != null) ? p.characterData.zLevel : (sbyte)0;
            InIntentionalPlayerDropDepth++;
            try
            {
                for (int i = 0; i < _pendingRemoteRetItems.Count; i++)
                {
                    if (_pendingRemoteRetItems[i] != null)
                        DropSingleOverflowItemAtFeet(gc, p, _pendingRemoteRetItems[i], dropPos, dropZ);
                }
            }
            finally { InIntentionalPlayerDropDepth--; }
            _pendingRemoteRetItems = null;
            _pendingRemoteRetId = "";
            if (!string.IsNullOrEmpty(reasonMsg)) ShowToast(reasonMsg, 4.2f);
        }

        [HideFromIl2Cpp]
        private void PumpRemoteHostAirdropNetwork()
        {
            bool online = (NetworkManager.instance != null && NetworkManager.isOnline);
            if (!online)
            {
                _outgoingAirdropNetQueue.Clear();
                _incomingAirdropNetParts.Clear();
                _pendingRemoteQryId = "";
                _pendingRemoteTakeId = "";
                _pendingRemoteUpgId = "";
                _pendingRemoteUpgCarriedReqs.Clear();
                _pendingRemoteMechQryId = "";
                _pendingRemoteMechCallId = "";
                _pendingRemoteMechCallCand = null;
                _clientActiveMechCallId = "";
                _hostMechEscrows.Clear();
                _hostLockedMechKeys.Clear();
                _hostExtMechPathsByKey.Clear();
                DestroyAllRemoteMechLiftVisuals();
                if (_pendingRemoteRetItems != null && _pendingRemoteRetItems.Count > 0)
                {
                    FlushPendingRemoteReturnFallbackToFeet(L(
                        "⚠ 联机已断开！返航中的空投舱物资已安全掉落在你脚下（零丢失）",
                        "⚠ 連線已斷開！返航中的空投艙物資已安全掉落在你腳下（零丟失）",
                        "⚠ Disconnected: returning Supply Pod items dropped safely at your feet!"
                    ));
                }
                return;
            }

            DrainAirdropOutgoingQueue(12);

            float now = Time.unscaledTime;
            if (_incomingAirdropNetParts.Count > 0)
            {
                var expired = new List<string>();
                foreach (var kv in _incomingAirdropNetParts)
                {
                    if (kv.Value == null || now - kv.Value.CreatedAt > 25.0f) expired.Add(kv.Key);
                }
                for (int i = 0; i < expired.Count; i++) _incomingAirdropNetParts.Remove(expired[i]);
            }

            // Host watchdog: if a client crashes/disconnects mid-airlift, safely drop their escrowed mech on target spot
            if (NetworkManager.isHost && !NetworkManager.isClient && _hostMechEscrows.Count > 0)
            {
                List<string> expiredEscrows = null;
                foreach (var kv in _hostMechEscrows)
                {
                    if (kv.Value == null || now >= kv.Value.ExpiresAt)
                    {
                        if (expiredEscrows == null) expiredEscrows = new List<string>(2);
                        expiredEscrows.Add(kv.Key);
                    }
                }
                if (expiredEscrows != null)
                {
                    for (int i = 0; i < expiredEscrows.Count; i++)
                    {
                        string ek = expiredEscrows[i];
                        HostEscrowMechRecord rec;
                        if (_hostMechEscrows.TryGetValue(ek, out rec))
                        {
                            _hostMechEscrows.Remove(ek);
                            if (rec != null)
                            {
                                _hostLockedMechKeys.Remove(rec.LockKey);
                                BridgeDeployMechAuthoritative(rec.DropPos, rec.DropZ, rec.TargetNetId, rec.LiveInstanceId, rec.InvId, rec.Hp, rec.Fuel);
                                AETerminalPlugin.LogSource?.LogInfo($"[SmartTerminal] 客机空投机甲({ek})超时/断线，房主已自动完成托管机甲安全落地。");
                            }
                        }
                    }
                }
            }

            if (!string.IsNullOrEmpty(_pendingRemoteQryId) && now - _pendingRemoteQrySentAt > 4.5f)
            {
                _pendingRemoteQryId = "";
                if (_usingRemoteHostAirdropProxy && _remoteHostCacheReceivedTime < 0f)
                {
                    RefreshAirdropTerminalSnapshot(false);
                    _windowDirty = true;
                    if (_windowOpen && _isAirdropTerminalSession) RebuildWindow();
                    if (_airdropWindowOpen) SyncAirdropUguiPanel();
                }
            }

            if (!string.IsNullOrEmpty(_pendingRemoteMechQryId) && now - _pendingRemoteMechQrySentAt > 4.5f)
            {
                _pendingRemoteMechQryId = "";
                if (_airdropWindowOpen && _airdropMode == AirdropMode.MechLift)
                    SyncAirdropUguiPanel();
            }

            if (!string.IsNullOrEmpty(_pendingRemoteMechCallId) && now - _pendingRemoteMechCallSentAt > 5.0f)
            {
                _pendingRemoteMechCallId = "";
                _pendingRemoteMechCallCand = null;
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "等待房主响应空投机甲呼叫超时（请确认房主同样已更新至最新版本）",
                    "等待房主響應空投機甲呼叫超時（請確認房主同樣已更新至最新版本）",
                    "Host mech airlift timeout (please ensure Host is on the latest version)"
                ), 3.4f);
            }

            if (!string.IsNullOrEmpty(_pendingRemoteTakeId) && now - _pendingRemoteTakeSentAt > 4.5f)
            {
                _pendingRemoteTakeId = "";
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "等待房主基地调拨物资超时（请确认房主同样已更新至最新版本）",
                    "等待房主基地調撥物資超時（請確認房主同樣已更新至最新版本）",
                    "Host base airdrop timeout (please ensure Host is on the latest version)"
                ), 3.4f);
            }

            if (!string.IsNullOrEmpty(_pendingRemoteRetId) && now - _pendingRemoteRetSentAt > 5.0f)
            {
                FlushPendingRemoteReturnFallbackToFeet(L(
                    "⚠ 返航寄回房主基地超时！空投舱物资已安全掉落在你脚下（零丢失）",
                    "⚠ 返航寄回房主基地超時！空投艙物資已安全掉落在你腳下（零丟失）",
                    "⚠ Host return deposit timed out! Cargo dropped safely at your feet."
                ));
            }

            if (!string.IsNullOrEmpty(_pendingRemoteUpgId) && now - _pendingRemoteUpgSentAt > 4.5f)
            {
                _pendingRemoteUpgId = "";
                _pendingRemoteUpgCarriedReqs.Clear();
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "等待房主基地扣除升级材料超时（背包材料未消耗）",
                    "等待房主基地扣除升級材料超時（背包材料未消耗）",
                    "Host base upgrade timeout (no carried materials spent)"
                ), 3.2f);
            }
        }

        [HideFromIl2Cpp]
        private void TryRequestRemoteHostAirdropTake(Vector2 playerPos, Vector2 targetPos)
        {
            if (!string.IsNullOrEmpty(_pendingRemoteTakeId))
            {
                ShowToast(L("正在从房主基地调拨空投物资，请稍候...", "正在從房主基地調撥空投物資，請稍候...", "Requesting airdrop cargo from Host..."), 2.0f);
                return;
            }

            string spec;
            if (_activeMissionMode == AirdropMode.Supply)
            {
                int activeSlots = GetActiveSupplySlotCount();
                var reqById = new Dictionary<int, int>();
                for (int i = 0; i < activeSlots; i++)
                {
                    var sl = _supplySlots[i];
                    if (sl == null || !sl.IsValid) continue;
                    int cur;
                    reqById.TryGetValue(sl.ItemId, out cur);
                    reqById[sl.ItemId] = cur + sl.Count;
                }
                if (reqById.Count == 0)
                {
                    DisarmAirdropBeacon(false);
                    return;
                }
                var segs = new List<string>(reqById.Count);
                foreach (var kv in reqById) segs.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1}", kv.Key, kv.Value));
                spec = "S|" + string.Join(",", segs);
            }
            else
            {
                var segs = new List<string>(8);
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    var sl = _tacticalCornerSlots[c];
                    if (sl != null && sl.IsValid) segs.Add($"C{c}={sl.ItemId}=1");
                }
                if (_tacticalTurretSlot != null && _tacticalTurretSlot.IsValid)
                    segs.Add($"TU={_tacticalTurretSlot.ItemId}=1");
                if (_tacticalBatterySlot != null && _tacticalBatterySlot.IsValid)
                    segs.Add($"BA={_tacticalBatterySlot.ItemId}=1");
                if (_tacticalAmmoSlot != null && _tacticalAmmoSlot.IsValid && _tacticalAmmoSlot.Count > 0)
                    segs.Add($"AM={_tacticalAmmoSlot.ItemId}={_tacticalAmmoSlot.Count}");
                if (segs.Count == 0)
                {
                    DisarmAirdropBeacon(false);
                    return;
                }
                spec = "T|" + string.Join(",", segs);
            }

            _pendingRemoteTakeId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
            _pendingRemoteTakeSentAt = Time.unscaledTime;
            _pendingRemoteTakePlayerPos = playerPos;
            _pendingRemoteTakeTargetPos = targetPos;
            _pendingRemoteTakeMode = _activeMissionMode;

            string meta = FormatAirdropTermAnchorMeta(_boundTerminalPos, _boundTerminalZ, _boundMapId);
            SendAirdropNetChunked("AD_TAKE", _pendingRemoteTakeId, meta, spec);
            ShowToast(L("⏳ 正在从房主基地远程调拨空投物资...", "⏳ 正在從房主基地遠程調撥空投物資...", "⏳ Fetching airdrop cargo from Host Base..."), 2.2f);
        }

        [HideFromIl2Cpp]
        private void SendRemoteHostAirdropReturnDeposit(Vector2 termPos, int termZ, string originMapId, List<ItemData> toDeposit, Vector2 fallbackDropPos)
        {
            if (toDeposit == null || toDeposit.Count == 0) return;
            if (_pendingRemoteRetItems != null && _pendingRemoteRetItems.Count > 0)
            {
                FlushPendingRemoteReturnFallbackToFeet(null);
            }

            _pendingRemoteRetId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
            _pendingRemoteRetSentAt = Time.unscaledTime;
            _pendingRemoteRetItems = toDeposit;
            _pendingRemoteRetDropPos = fallbackDropPos;

            var tokens = new List<string>(toDeposit.Count);
            for (int i = 0; i < toDeposit.Count; i++)
            {
                string tk = SerializeAirdropItemToken(toDeposit[i]);
                if (!string.IsNullOrEmpty(tk)) tokens.Add(tk);
            }
            string meta = FormatAirdropTermAnchorMeta(termPos, termZ, originMapId);
            SendAirdropNetChunked("AD_RET", _pendingRemoteRetId, meta, string.Join(";", tokens));
            ShowToast(L("⏳ 空投舱战利品正飞向房主基地入库...", "⏳ 空投艙戰利品正飛向房主基地入庫...", "⏳ Sending Supply Pod cargo to Host Base..."), 2.5f);
        }

        [HideFromIl2Cpp]
        public bool TryHandleAirdropAeNetMessage(string cmd, string[] parts, bool isOnHost)
        {
            if (string.IsNullOrEmpty(cmd) || parts == null || parts.Length < 5) return false;
            bool isMechVis = (cmd == "AD_MVIS");
            bool isHostCmd = (cmd == "AD_QRY" || cmd == "AD_TAKE" || cmd == "AD_RET" || cmd == "AD_UPG" ||
                              cmd == "AD_MQRY" || cmd == "AD_MCALL" || cmd == "AD_MDROP");
            bool isClientReply = (cmd == "AD_QRY_R" || cmd == "AD_TAKE_R" || cmd == "AD_RET_R" || cmd == "AD_UPG_R" ||
                                  cmd == "AD_MQRY_R" || cmd == "AD_MCALL_R");
            if (!isHostCmd && !isClientReply && !isMechVis) return false;
            if (isHostCmd && (!isOnHost || NetworkManager.isClient)) return true;
            if (isClientReply && (isOnHost || !NetworkManager.isClient)) return true;

            string reqId = parts[1];
            int idx, total;
            if (string.IsNullOrEmpty(reqId) ||
                !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) ||
                !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out total) ||
                total < 1 || total > 1024 || idx < 0 || idx >= total)
                return true;

            if (isClientReply &&
                !string.Equals(reqId, _pendingRemoteQryId, StringComparison.Ordinal) &&
                !string.Equals(reqId, _pendingRemoteTakeId, StringComparison.Ordinal) &&
                !string.Equals(reqId, _pendingRemoteRetId, StringComparison.Ordinal) &&
                !string.Equals(reqId, _pendingRemoteUpgId, StringComparison.Ordinal) &&
                !string.Equals(reqId, _pendingRemoteMechQryId, StringComparison.Ordinal) &&
                !string.Equals(reqId, _pendingRemoteMechCallId, StringComparison.Ordinal))
            {
                return true;
            }

            float now = Time.unscaledTime;
            string bufKey = cmd + ":" + reqId;
            PendingAirdropChunkBuf buf;
            if (!_incomingAirdropNetParts.TryGetValue(bufKey, out buf) || buf == null || buf.Total != total)
            {
                if (_incomingAirdropNetParts.Count >= 64) _incomingAirdropNetParts.Clear();
                buf = new PendingAirdropChunkBuf
                {
                    Total = total,
                    Chunks = new string[total],
                    ReceivedCount = 0,
                    CreatedAt = now
                };
                _incomingAirdropNetParts[bufKey] = buf;
            }
            if (buf.Chunks[idx] == null) buf.ReceivedCount++;
            buf.Chunks[idx] = parts[4];
            buf.CreatedAt = now;

            if (buf.ReceivedCount < buf.Total) return true;
            _incomingAirdropNetParts.Remove(bufKey);

            string fullBody = string.Concat(buf.Chunks);
            int sep = fullBody.IndexOf('~');
            string meta = sep >= 0 ? fullBody.Substring(0, sep) : fullBody;
            string payload = sep >= 0 ? fullBody.Substring(sep + 1) : "";

            try
            {
                if (cmd == "AD_QRY") OnHostHandleRemoteAirdropQuery(reqId, meta);
                else if (cmd == "AD_QRY_R") OnClientHandleRemoteAirdropQueryReply(reqId, meta, payload);
                else if (cmd == "AD_TAKE") OnHostHandleRemoteAirdropTake(reqId, meta, payload);
                else if (cmd == "AD_TAKE_R") OnClientHandleRemoteAirdropTakeReply(reqId, meta, payload);
                else if (cmd == "AD_RET") OnHostHandleRemoteAirdropReturn(reqId, meta, payload);
                else if (cmd == "AD_RET_R") OnClientHandleRemoteAirdropReturnReply(reqId, meta, payload);
                else if (cmd == "AD_UPG") OnHostHandleRemoteAirdropUpgrade(reqId, meta, payload);
                else if (cmd == "AD_UPG_R") OnClientHandleRemoteAirdropUpgradeReply(reqId, meta);
                else if (cmd == "AD_MQRY") OnHostHandleRemoteMechQuery(reqId, meta);
                else if (cmd == "AD_MQRY_R") OnClientHandleRemoteMechQueryReply(reqId, payload);
                else if (cmd == "AD_MCALL") OnHostHandleRemoteMechCall(reqId, meta, payload);
                else if (cmd == "AD_MCALL_R") OnClientHandleRemoteMechCallReply(reqId, payload);
                else if (cmd == "AD_MDROP") OnHostHandleRemoteMechDrop(payload);
                else if (cmd == "AD_MVIS")
                {
                    if (!string.Equals(meta, _aeNetSessionTag, StringComparison.Ordinal))
                    {
                        SpawnRemoteMechLiftVisual(meta, payload);
                        if (isOnHost && !NetworkManager.isClient)
                        {
                            for (int si = 0; si < buf.Chunks.Length; si++)
                            {
                                BroadcastAeNet($"__AENET__:AD_MVIS:{reqId}:{si}:{buf.Chunks.Length}:{buf.Chunks[si]}", true);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 处理空投联机包异常: " + ex.Message);
            }
            return true;
        }

        [HideFromIl2Cpp]
        private static void AddCandidateMapId(List<string> candidates, HashSet<string> seen, string mapId)
        {
            if (!string.IsNullOrEmpty(mapId) && seen.Add(mapId))
                candidates.Add(mapId);
        }

        [HideFromIl2Cpp]
        private void ResolveHostRemoteAirdropBaseTargets(
            string curGid,
            string curMid,
            string requestedMapId,
            Vector2 termPos,
            int termZ,
            List<AirdropRemoteContainerTarget> targets,
            HashSet<ChunkData> touchedUnloaded,
            HashSet<ExternalDiskChunkHandle> externalHandles,
            out string resolvedMapId)
        {
            resolvedMapId = !string.IsNullOrEmpty(requestedMapId) ? requestedMapId : (curMid ?? "");
            targets.Clear();
            if (touchedUnloaded != null) touchedUnloaded.Clear();
            if (externalHandles != null) externalHandles.Clear();

            var candidates = new List<string>(8);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string anchorKey = string.Format(CultureInfo.InvariantCulture, "{0}|{1:0.##}|{2:0.##}|{3}", curGid ?? "", termPos.x, termPos.y, termZ);
            AddCandidateMapId(candidates, seen, requestedMapId);
            string cachedMid;
            if (_hostRemoteResolvedMapCache.TryGetValue(anchorKey, out cachedMid))
                AddCandidateMapId(candidates, seen, cachedMid);
            AddCandidateMapId(candidates, seen, curMid);

            for (int i = 0; i < _savedHomeBases.Count; i++)
            {
                var r = _savedHomeBases[i];
                if (r != null && r.GameId == curGid && r.TerminalZ == termZ && Vector2.Distance(r.TerminalPos, termPos) <= 3.5f)
                    AddCandidateMapId(candidates, seen, r.MapId);
            }

            try
            {
                var gd = GameController.instance?.gameData;
                if (gd != null)
                {
                    try
                    {
                        var s2 = gd.secondIslandData;
                        if (s2 != null)
                        {
                            AddCandidateMapId(candidates, seen, s2.inactiveMapConfigData?.mapId);
                            AddCandidateMapId(candidates, seen, s2.island2MapId);
                        }
                    }
                    catch { }

                    try
                    {
                        var islList = gd.storyModeData?.islandList;
                        if (islList != null)
                        {
                            for (int i = 0; i < islList.Count; i++)
                            {
                                var isl = islList[i];
                                if (isl == null) continue;
                                AddCandidateMapId(candidates, seen, isl.mapId);
                                AddCandidateMapId(candidates, seen, isl.mapConfigData?.mapId);
                            }
                        }
                    }
                    catch { }
                }
            }
            catch { }

            for (int i = 0; i < _savedHomeBases.Count; i++)
            {
                var r = _savedHomeBases[i];
                if (r != null && r.GameId == curGid)
                    AddCandidateMapId(candidates, seen, r.MapId);
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                string candMid = candidates[i];
                targets.Clear();
                if (touchedUnloaded != null) touchedUnloaded.Clear();
                if (externalHandles != null) externalHandles.Clear();
                CollectBoundTerminalTargetsForBase(true, curGid, candMid, termPos, termZ, targets, touchedUnloaded, externalHandles);
                if (targets.Count > 0)
                {
                    resolvedMapId = candMid;
                    _hostRemoteResolvedMapCache[anchorKey] = candMid;
                    return;
                }
            }

            // 磁盘兜底：专救老存档或非常规跨岛迁移（仅扫属于当前存档 curGid 且坐标周围含有效非零 .chunk 的地图目录）
            int fastCount = candidates.Count;
            try
            {
                string mapBasePath = GameConfigs.mapDataSavingPath;
                if (!string.IsNullOrEmpty(mapBasePath) && Directory.Exists(mapBasePath) && !string.IsNullOrEmpty(curGid))
                {
                    int curSlot = 5;
                    try { if (GameController.instance?.gameData != null) curSlot = GameController.instance.gameData.saveSlotIndex; } catch { }
                    var minChunk = MapController.WorldToChunkCoordinate(termPos + new Vector2(-16f, -16f));
                    var maxChunk = MapController.WorldToChunkCoordinate(termPos + new Vector2(16f, 16f));
                    int cMinX = Mathf.Min(minChunk.x, maxChunk.x);
                    int cMaxX = Mathf.Max(minChunk.x, maxChunk.x);
                    int cMinY = Mathf.Min(minChunk.y, maxChunk.y);
                    int cMaxY = Mathf.Max(minChunk.y, maxChunk.y);

                    string[] mapDirs = Directory.GetDirectories(mapBasePath);
                    int checkedDirs = 0;
                    for (int i = 0; i < mapDirs.Length && checkedDirs < 32; i++)
                    {
                        string subDir = mapDirs[i];
                        string dirName = Path.GetFileName(subDir);
                        if (string.IsNullOrEmpty(dirName) || seen.Contains(dirName)) continue;
                        checkedDirs++;

                        bool belongsToCurGame = false;
                        try
                        {
                            string slotDir = ChunkDataManager.GetSlotBackupFolderPath(dirName, curGid, curSlot);
                            if (!string.IsNullOrEmpty(slotDir) && Directory.Exists(slotDir) && ChunkDataManager.FolderHasChunkFiles(slotDir))
                            {
                                belongsToCurGame = true;
                            }
                            else
                            {
                                string liveDir = Path.Combine(subDir, "Chunks");
                                bool hasLive = Directory.Exists(liveDir) && ChunkDataManager.FolderHasChunkFiles(liveDir);
                                bool liveAuth = false;
                                try
                                {
                                    liveAuth = ChunkDataManager.instance?.liveAuthoritativeMapIds != null &&
                                               ChunkDataManager.instance.liveAuthoritativeMapIds.Contains(dirName);
                                }
                                catch { liveAuth = false; }
                                if (hasLive && (liveAuth || IsMapExclusivelyOwnedByGame(subDir, curGid)))
                                    belongsToCurGame = true;
                            }
                        }
                        catch { }
                        if (!belongsToCurGame) continue;

                        string pDir, mDir;
                        ResolveExternalDiskChunkDirs(curGid, dirName, curGid, curMid, false, out pDir, out mDir);
                        if (string.IsNullOrEmpty(pDir) || !Directory.Exists(pDir)) continue;

                        bool hasAnchorChunk = false;
                        for (int cx = cMinX; cx <= cMaxX && !hasAnchorChunk; cx++)
                        {
                            for (int cy = cMinY; cy <= cMaxY && !hasAnchorChunk; cy++)
                            {
                                string fn = string.Format(CultureInfo.InvariantCulture, "{0}_{1}.chunk", cx, cy);
                                string fp = Path.Combine(pDir, fn);
                                if (File.Exists(fp) && !ChunkDataManager.IsZeroFilledChunkFile(fp))
                                    hasAnchorChunk = true;
                            }
                        }
                        if (hasAnchorChunk)
                            AddCandidateMapId(candidates, seen, dirName);
                    }
                }
            }
            catch { }

            for (int i = fastCount; i < candidates.Count; i++)
            {
                string candMid = candidates[i];
                targets.Clear();
                if (touchedUnloaded != null) touchedUnloaded.Clear();
                if (externalHandles != null) externalHandles.Clear();
                CollectBoundTerminalTargetsForBase(true, curGid, candMid, termPos, termZ, targets, touchedUnloaded, externalHandles);
                if (targets.Count > 0)
                {
                    resolvedMapId = candMid;
                    _hostRemoteResolvedMapCache[anchorKey] = candMid;
                    return;
                }
            }
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteAirdropQuery(string reqId, string meta)
        {
            Vector2 termPos;
            int termZ;
            string reqMapId;
            if (!ParseAirdropTermAnchorMeta(meta, out termPos, out termZ, out reqMapId))
            {
                SendAirdropNetChunked("AD_QRY_R", reqId, "", "0|");
                return;
            }
            string curGid, curMid, curLbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curLbl, out isRem);
            if (isRem) return;

            var targets = new List<AirdropRemoteContainerTarget>();
            string resolvedMapId;
            ResolveHostRemoteAirdropBaseTargets(curGid, curMid, reqMapId, termPos, termZ, targets, null, null, out resolvedMapId);

            var counts = new Dictionary<int, int>();
            for (int t = 0; t < targets.Count; t++)
            {
                var items = targets[t].Inv?.itemList;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it == null || it.itemId < 0 || it.itemNumberFloat <= 0.0001f) continue;
                    int prev;
                    counts.TryGetValue(it.itemId, out prev);
                    counts[it.itemId] = prev + Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
                }
            }

            var pairs = new List<string>(counts.Count);
            foreach (var kv in counts)
                pairs.Add(string.Format(CultureInfo.InvariantCulture, "{0}={1}", kv.Key, kv.Value));

            string payload = targets.Count.ToString(CultureInfo.InvariantCulture) + "|" + string.Join(",", pairs);
            SendAirdropNetChunked("AD_QRY_R", reqId, targets.Count > 0 ? (resolvedMapId ?? "") : "", payload);
        }

        [HideFromIl2Cpp]
        private void OnClientHandleRemoteAirdropQueryReply(string reqId, string meta, string payload)
        {
            if (!string.Equals(reqId, _pendingRemoteQryId, StringComparison.Ordinal)) return;
            _pendingRemoteQryId = "";

            int bar = payload != null ? payload.IndexOf('|') : -1;
            int boxCount = 0;
            string mapStr = "";
            if (bar >= 0)
            {
                int.TryParse(payload.Substring(0, bar), NumberStyles.Integer, CultureInfo.InvariantCulture, out boxCount);
                mapStr = payload.Substring(bar + 1);
            }

            _remoteHostAirdropBoxCount = Math.Max(0, boxCount);
            _remoteHostCacheCounts.Clear();
            if (!string.IsNullOrEmpty(mapStr))
            {
                string[] pairs = mapStr.Split(',');
                for (int i = 0; i < pairs.Length; i++)
                {
                    int eq = pairs[i].IndexOf('=');
                    if (eq <= 0) continue;
                    int id, cnt;
                    if (int.TryParse(pairs[i].Substring(0, eq), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) &&
                        int.TryParse(pairs[i].Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) &&
                        id >= 0 && cnt > 0)
                    {
                        _remoteHostCacheCounts[id] = cnt;
                    }
                }
            }

            if (boxCount > 0 && !string.IsNullOrEmpty(meta) && _hasBoundTerminal && _boundGameId == REMOTE_HOST_GAME_ID &&
                !string.Equals(_boundMapId, meta, StringComparison.Ordinal))
            {
                _boundMapId = meta;
                try
                {
                    var spec = GameController.instance?.playerCharacter?.characterData?.characterEquipmentData?.specialEquipmentItemData;
                    if (spec != null && spec.itemId == AirdropCallerItemId &&
                        string.Equals(spec.GetProperty(PROP_AE_GAME_ID), REMOTE_HOST_GAME_ID, StringComparison.Ordinal))
                    {
                        spec.SetProperty(PROP_AE_MAP_ID, meta);
                    }
                }
                catch { }
                SaveNetworkConfig();
            }

            _remoteHostCacheMapId = _boundMapId ?? "";
            _remoteHostCacheReceivedTime = Time.unscaledTime;

            RefreshAirdropTerminalSnapshot(false);
            _windowDirty = true;
            if (_windowOpen && _isAirdropTerminalSession) RebuildWindow();
            if (_airdropWindowOpen) SyncAirdropUguiPanel();
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteAirdropTake(string reqId, string meta, string payload)
        {
            Vector2 termPos;
            int termZ;
            string reqMapId;
            if (!ParseAirdropTermAnchorMeta(meta, out termPos, out termZ, out reqMapId) || string.IsNullOrEmpty(payload))
            {
                SendAirdropNetChunked("AD_TAKE_R", reqId, "NO_STOCK", "");
                return;
            }
            string curGid, curMid, curLbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curLbl, out isRem);
            if (isRem) return;

            var requests = new List<(string Tag, int ItemId, int Qty)>();
            var wantedTotal = new Dictionary<int, int>();
            if (payload.StartsWith("S|", StringComparison.Ordinal))
            {
                string[] pairs = payload.Substring(2).Split(',');
                for (int i = 0; i < pairs.Length; i++)
                {
                    int eq = pairs[i].IndexOf('=');
                    if (eq <= 0) continue;
                    int id, cnt;
                    if (int.TryParse(pairs[i].Substring(0, eq), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) &&
                        int.TryParse(pairs[i].Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) &&
                        id >= 0 && cnt > 0)
                    {
                        requests.Add(("M1", id, cnt));
                        int cur;
                        wantedTotal.TryGetValue(id, out cur);
                        wantedTotal[id] = cur + cnt;
                    }
                }
            }
            else if (payload.StartsWith("T|", StringComparison.Ordinal))
            {
                string[] entries = payload.Substring(2).Split(',');
                for (int i = 0; i < entries.Length; i++)
                {
                    string[] segs = entries[i].Split('=');
                    int id, cnt;
                    if (segs.Length >= 3 &&
                        !string.IsNullOrEmpty(segs[0]) &&
                        int.TryParse(segs[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out id) &&
                        int.TryParse(segs[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) &&
                        id >= 0 && cnt > 0)
                    {
                        requests.Add((segs[0], id, cnt));
                        int cur;
                        wantedTotal.TryGetValue(id, out cur);
                        wantedTotal[id] = cur + cnt;
                    }
                }
            }

            if (requests.Count == 0 || wantedTotal.Count == 0)
            {
                SendAirdropNetChunked("AD_TAKE_R", reqId, "NO_STOCK", "");
                return;
            }

            var targets = new List<AirdropRemoteContainerTarget>();
            var touchedUnloaded = new HashSet<ChunkData>();
            var dirtyUnloaded = new HashSet<ChunkData>();
            var allExternalHandles = new HashSet<ExternalDiskChunkHandle>();
            var dirtyExternalChunks = new HashSet<ExternalDiskChunkHandle>();
            string resolvedMapId;
            ResolveHostRemoteAirdropBaseTargets(curGid, curMid, reqMapId, termPos, termZ, targets, touchedUnloaded, allExternalHandles, out resolvedMapId);

            var availTotal = new Dictionary<int, int>();
            for (int t = 0; t < targets.Count; t++)
            {
                var items = targets[t].Inv?.itemList;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it == null || it.itemId < 0 || !wantedTotal.ContainsKey(it.itemId) || it.itemNumberFloat <= 0.0001f) continue;
                    int prev;
                    availTotal.TryGetValue(it.itemId, out prev);
                    availTotal[it.itemId] = prev + Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
                }
            }

            foreach (var kv in wantedTotal)
            {
                int have;
                availTotal.TryGetValue(kv.Key, out have);
                if (have < kv.Value)
                {
                    SendAirdropNetChunked("AD_TAKE_R", reqId, "NO_STOCK", "");
                    return;
                }
            }

            var outTokens = new List<string>();
            for (int r = 0; r < requests.Count; r++)
            {
                var req = requests[r];
                var taken = WithdrawItemsFromBoundTerminal(req.ItemId, req.Qty, targets, dirtyUnloaded, dirtyExternalChunks);
                for (int k = 0; k < taken.Count; k++)
                {
                    string tk = SerializeAirdropItemToken(taken[k]);
                    if (!string.IsNullOrEmpty(tk))
                        outTokens.Add(req.Tag + "^" + tk);
                }
            }

            FlushTouchedUnloadedChunks(dirtyUnloaded);
            FlushModifiedExternalDiskChunks(dirtyExternalChunks);
            InvalidateItemCountSnapshot();
            RefreshAllData();

            if (outTokens.Count == 0)
            {
                SendAirdropNetChunked("AD_TAKE_R", reqId, "NO_STOCK", "");
                return;
            }
            SendAirdropNetChunked("AD_TAKE_R", reqId, "OK", string.Join(";", outTokens));
        }

        [HideFromIl2Cpp]
        private void OnClientHandleRemoteAirdropTakeReply(string reqId, string meta, string payload)
        {
            if (!string.Equals(reqId, _pendingRemoteTakeId, StringComparison.Ordinal)) return;
            _pendingRemoteTakeId = "";
            Vector2 targetPos = _pendingRemoteTakeTargetPos;
            Vector2 playerPos = _pendingRemoteTakePlayerPos;
            AirdropMode launchMode = _pendingRemoteTakeMode;

            if (!string.Equals(meta, "OK", StringComparison.Ordinal) || string.IsNullOrEmpty(payload))
            {
                _remoteHostCacheReceivedTime = -100f;
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "房主基地终端内对应物资不足（可能已被队友拿走），请重新打开界面确认库存！",
                    "房主基地終端內對應物資不足（可能已被隊友拿走），請重新打開介面確認庫存！",
                    "Host Base Terminal does not have enough staged items!"
                ), 3.6f);
                DisarmAirdropBeacon(false);
                return;
            }

            _escrowMode1Items.Clear();
            for (int c = 0; c < TACTICAL_CORNER_COUNT; c++) _escrowCornerThrowables[c] = null;
            _escrowTurretItem = null;
            _escrowBatteryItem = null;
            _escrowAmmoItem = null;

            _hasEscrowOrigin = _hasBoundTerminal;
            _escrowGameId = _boundGameId ?? "";
            _escrowMapId = _boundMapId ?? "";
            _escrowTermKey = _boundTerminalKey ?? "";
            _escrowTermPos = _boundTerminalPos;
            _escrowTermZ = _boundTerminalZ;
            _escrowMechValid = false;
            _escrowMechLiveInstanceId = 0;
            _escrowMechInvId = "";

            string[] segs = payload.Split(';');
            for (int i = 0; i < segs.Length; i++)
            {
                int caret = segs[i].IndexOf('^');
                if (caret <= 0) continue;
                string tag = segs[i].Substring(0, caret);
                ItemData item = DeserializeAirdropItemToken(segs[i].Substring(caret + 1));
                if (item == null || item.itemId < 0) continue;

                if (tag == "M1")
                {
                    _escrowMode1Items.Add(item);
                }
                else if (tag == "TU")
                {
                    _escrowTurretItem = item;
                }
                else if (tag == "BA")
                {
                    _escrowBatteryItem = item;
                }
                else if (tag == "AM")
                {
                    if (_escrowAmmoItem == null) _escrowAmmoItem = item;
                    else _escrowAmmoItem.itemNumberFloat += Mathf.Max(1, Mathf.RoundToInt(item.itemNumberFloat));
                }
                else if (tag.StartsWith("C", StringComparison.Ordinal))
                {
                    int cIdx;
                    if (int.TryParse(tag.Substring(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out cIdx) &&
                        cIdx >= 0 && cIdx < TACTICAL_CORNER_COUNT)
                    {
                        _escrowCornerThrowables[cIdx] = item;
                    }
                }
            }

            bool hasAny = _escrowMode1Items.Count > 0 || _escrowTurretItem != null;
            if (!hasAny)
            {
                for (int c = 0; c < TACTICAL_CORNER_COUNT; c++)
                {
                    if (_escrowCornerThrowables[c] != null) { hasAny = true; break; }
                }
            }
            if (!hasAny)
            {
                _remoteHostCacheReceivedTime = -100f;
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L("房主发回空投物品解析失败，请稍后重试！", "房主發回空投物品解析失敗，請稍後重試！", "Failed to decode remote airdrop items."), 3.0f);
                DisarmAirdropBeacon(false);
                return;
            }

            var p = GameController.instance?.playerCharacter;
            if (p != null)
            {
                playerPos = p.transform.position;
                Vector2 delta = targetPos - playerPos;
                if (delta.magnitude > MAX_BEACON_THROW_DIST && delta.sqrMagnitude > 0.001f)
                    targetPos = playerPos + delta.normalized * MAX_BEACON_THROW_DIST;
            }

            _activeMissionMode = launchMode;
            _remoteHostCacheReceivedTime = -100f;
            FinalizeArmedBeaconLaunch(playerPos, targetPos);
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteAirdropReturn(string reqId, string meta, string payload)
        {
            Vector2 termPos;
            int termZ;
            string reqMapId;
            if (!ParseAirdropTermAnchorMeta(meta, out termPos, out termZ, out reqMapId))
            {
                SendAirdropNetChunked("AD_RET_R", reqId, "0", payload ?? "");
                return;
            }
            string curGid, curMid, curLbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curLbl, out isRem);
            if (isRem) return;

            var items = new List<ItemData>();
            if (!string.IsNullOrEmpty(payload))
            {
                string[] segs = payload.Split(';');
                for (int i = 0; i < segs.Length; i++)
                {
                    var it = DeserializeAirdropItemToken(segs[i]);
                    if (it != null && it.itemId >= 0 && it.itemNumberFloat > 0.0001f)
                        items.Add(it);
                }
            }

            var probeTargets = new List<AirdropRemoteContainerTarget>();
            string resolvedMapId;
            ResolveHostRemoteAirdropBaseTargets(curGid, curMid, reqMapId, termPos, termZ, probeTargets, null, null, out resolvedMapId);

            var overflow = new List<ItemData>();
            int stored = DepositItemListToSpecificBase(true, curGid, resolvedMapId, termPos, termZ, items, overflow);

            var overflowTokens = new List<string>(overflow.Count);
            for (int i = 0; i < overflow.Count; i++)
            {
                string tk = SerializeAirdropItemToken(overflow[i]);
                if (!string.IsNullOrEmpty(tk)) overflowTokens.Add(tk);
            }
            SendAirdropNetChunked("AD_RET_R", reqId, stored.ToString(CultureInfo.InvariantCulture), string.Join(";", overflowTokens));
        }

        [HideFromIl2Cpp]
        private void OnClientHandleRemoteAirdropReturnReply(string reqId, string meta, string payload)
        {
            if (!string.Equals(reqId, _pendingRemoteRetId, StringComparison.Ordinal)) return;
            _pendingRemoteRetId = "";
            _pendingRemoteRetItems = null;
            _remoteHostCacheReceivedTime = -100f;

            int stored = 0;
            int.TryParse(meta, NumberStyles.Integer, CultureInfo.InvariantCulture, out stored);

            var overflow = new List<ItemData>();
            if (!string.IsNullOrEmpty(payload))
            {
                string[] segs = payload.Split(';');
                for (int i = 0; i < segs.Length; i++)
                {
                    var it = DeserializeAirdropItemToken(segs[i]);
                    if (it != null && it.itemId >= 0) overflow.Add(it);
                }
            }

            if (overflow.Count > 0)
            {
                var gc = GameController.instance;
                var p = gc != null ? gc.playerCharacter : null;
                Vector2 dropAt = p != null ? (Vector2)p.transform.position : _pendingRemoteRetDropPos;
                sbyte dropZ = (p != null && p.characterData != null) ? p.characterData.zLevel : (sbyte)0;
                InIntentionalPlayerDropDepth++;
                try
                {
                    for (int i = 0; i < overflow.Count; i++)
                        DropSingleOverflowItemAtFeet(gc, p, overflow[i], dropAt, dropZ);
                }
                finally { InIntentionalPlayerDropDepth--; }
                ShowToast(L(
                    $"[!] 房主基地终端已满！已远程入库 {stored} 件，其余 {overflow.Count} 组物资已安全掉落在你脚下。",
                    $"[!] 房主基地終端已滿！已遠程入庫 {stored} 件，其餘 {overflow.Count} 組物資已安全掉落在你腳下。",
                    $"[!] Host Terminal Full! Deposited {stored} item(s); {overflow.Count} overflow stack(s) dropped at your feet."
                ), 4.5f);
            }
            else if (stored > 0)
            {
                PlayUiSfx(AudioController.instance?.successAudioClip ?? AudioController.instance?.confirmAudioClip);
                ShowToast(L(
                    $"▲ 空投舱返航完毕！共 {stored} 件战利品已远程寄回房主基地智能终端！",
                    $"▲ 空投艙返航完畢！共 {stored} 件戰利品已遠程寄回房主基地智能終端！",
                    $"▲ Supply Pod returned! {stored} item(s) remotely deposited into Host Terminal!"
                ), 3.8f);
            }
            else
            {
                ShowToast(L("空投舱已回收返航。", "空投艙已回收返航。", "Empty Supply Pod recovered."), 2.2f);
            }
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteAirdropUpgrade(string reqId, string meta, string payload)
        {
            Vector2 termPos;
            int termZ;
            string reqMapId;
            if (!ParseAirdropTermAnchorMeta(meta, out termPos, out termZ, out reqMapId) || string.IsNullOrEmpty(payload))
            {
                SendAirdropNetChunked("AD_UPG_R", reqId, "FAIL", "");
                return;
            }
            string curGid, curMid, curLbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curLbl, out isRem);
            if (isRem) return;

            var reqMap = new Dictionary<int, int>();
            string[] pairs = payload.Split(',');
            for (int i = 0; i < pairs.Length; i++)
            {
                int eq = pairs[i].IndexOf('=');
                if (eq <= 0) continue;
                int id, cnt;
                if (int.TryParse(pairs[i].Substring(0, eq), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) &&
                    int.TryParse(pairs[i].Substring(eq + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out cnt) &&
                    id >= 0 && cnt > 0)
                {
                    int cur;
                    reqMap.TryGetValue(id, out cur);
                    reqMap[id] = cur + cnt;
                }
            }
            if (reqMap.Count == 0)
            {
                SendAirdropNetChunked("AD_UPG_R", reqId, "FAIL", "");
                return;
            }

            var targets = new List<AirdropRemoteContainerTarget>();
            var touchedUnloaded = new HashSet<ChunkData>();
            var dirtyUnloaded = new HashSet<ChunkData>();
            var allExternalHandles = new HashSet<ExternalDiskChunkHandle>();
            var dirtyExternalChunks = new HashSet<ExternalDiskChunkHandle>();
            string resolvedMapId;
            ResolveHostRemoteAirdropBaseTargets(curGid, curMid, reqMapId, termPos, termZ, targets, touchedUnloaded, allExternalHandles, out resolvedMapId);

            var availTotal = new Dictionary<int, int>();
            for (int t = 0; t < targets.Count; t++)
            {
                var items = targets[t].Inv?.itemList;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    var it = items[i];
                    if (it == null || it.itemId < 0 || !reqMap.ContainsKey(it.itemId) || it.itemNumberFloat <= 0.0001f) continue;
                    int prev;
                    availTotal.TryGetValue(it.itemId, out prev);
                    availTotal[it.itemId] = prev + Mathf.Max(1, Mathf.RoundToInt(it.itemNumberFloat));
                }
            }

            foreach (var kv in reqMap)
            {
                int have;
                availTotal.TryGetValue(kv.Key, out have);
                if (have < kv.Value)
                {
                    SendAirdropNetChunked("AD_UPG_R", reqId, "FAIL", "");
                    return;
                }
            }

            foreach (var kv in reqMap)
                WithdrawItemsFromBoundTerminal(kv.Key, kv.Value, targets, dirtyUnloaded, dirtyExternalChunks);

            FlushTouchedUnloadedChunks(dirtyUnloaded);
            FlushModifiedExternalDiskChunks(dirtyExternalChunks);
            InvalidateItemCountSnapshot();
            RefreshAllData();
            SendAirdropNetChunked("AD_UPG_R", reqId, "OK", "");
        }

        [HideFromIl2Cpp]
        private void OnClientHandleRemoteAirdropUpgradeReply(string reqId, string meta)
        {
            if (!string.Equals(reqId, _pendingRemoteUpgId, StringComparison.Ordinal)) return;
            _pendingRemoteUpgId = "";
            bool isTactical = _pendingRemoteUpgIsTactical;
            int targetTier = _pendingRemoteUpgTargetTier;
            var carriedReqs = new Dictionary<int, int>(_pendingRemoteUpgCarriedReqs);
            _pendingRemoteUpgCarriedReqs.Clear();

            if (!string.Equals(meta, "OK", StringComparison.Ordinal))
            {
                _remoteHostCacheReceivedTime = -100f;
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L(
                    "房主基地升级材料不足（可能已被消耗），已取消本次升级！",
                    "房主基地升級材料不足（可能已被消耗），已取消本次升級！",
                    "Host base lacks required upgrade materials!"
                ), 3.2f);
                if (_hasBoundTerminal) RefreshAirdropTerminalSnapshot(true);
                return;
            }

            var player = GameController.instance?.playerCharacter;
            if (player != null && player.characterData != null && carriedReqs.Count > 0)
            {
                var rootInvs = new List<InventoryData>(8);
                var visitedInvs = new HashSet<IntPtr>();
                var trashSink = new Il2CppSystem.Collections.Generic.List<ItemData>();
                CollectPlayerRootInventories(player.characterData, rootInvs);
                foreach (var kv in carriedReqs)
                {
                    if (kv.Value <= 0) continue;
                    float missing = kv.Value;
                    visitedInvs.Clear();
                    for (int invIdx = 0; invIdx < rootInvs.Count && missing > 0.0001f; invIdx++)
                    {
                        if (rootInvs[invIdx] != null)
                            ExtractItemFromInventoryRecursive(rootInvs[invIdx], kv.Key, ref missing, trashSink, visitedInvs, 0, false);
                    }
                }
            }

            _remoteHostCacheReceivedTime = -100f;
            CompleteAirdropTierUpgrade(isTactical, targetTier, true);
        }

        // =====================================================================
        // Mode 3 Titan Mech Airlift Multiplayer Escrow & Spectator Sync
        // =====================================================================

        [HideFromIl2Cpp]
        private static string EncodeBase64Utf8(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            try { return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)); }
            catch { return ""; }
        }

        [HideFromIl2Cpp]
        private static string DecodeBase64Utf8(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try { return System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
            catch { return ""; }
        }

        [HideFromIl2Cpp]
        private void TryRequestRemoteHostAirdropMechCall(Vector2 playerPos, Vector2 targetPos)
        {
            if (!string.IsNullOrEmpty(_pendingRemoteMechCallId))
            {
                ShowToast(L("正在等待房主调度泰坦机甲，请稍候...", "正在等待房主調度泰坦機甲，請稍候...", "Waiting for Host Mech dispatch..."), 2.0f);
                return;
            }
            if (_mechCandidates.Count == 0 || _selectedMechIdx < 0 || _selectedMechIdx >= _mechCandidates.Count)
            {
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(L("当前没有可呼叫的待命泰坦机甲！", "當前沒有可呼叫的待命泰坦機甲！", "No standby Titan Mech selected!"), 2.6f);
                DisarmAirdropBeacon(false);
                return;
            }

            var cand = _mechCandidates[_selectedMechIdx];
            var curP = GameController.instance?.playerCharacter;
            int dropZ = (curP != null && curP.characterData != null) ? (int)curP.characterData.zLevel : 0;
            bool isClientDisk = (cand.SourceKind == 2 && !IsRemoteClientHostMechProxyMode());

            _pendingRemoteMechCallId = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
            _pendingRemoteMechCallSentAt = Time.unscaledTime;
            _pendingRemoteMechCallPlayerPos = playerPos;
            _pendingRemoteMechCallTargetPos = targetPos;
            _pendingRemoteMechCallCand = cand;

            string modeTag = isClientDisk ? "CDISK" : "HOST";
            string meta = FormatAirdropTermAnchorMeta(_boundTerminalPos, _boundTerminalZ, _boundMapId);
            string payload = string.Format(
                CultureInfo.InvariantCulture,
                "{0}^{1}^{2}^{3:F2}^{4:F2}^{5}^{6}",
                modeTag,
                cand.RemoteKey ?? "",
                cand.NetId,
                targetPos.x,
                targetPos.y,
                dropZ,
                EncodeBase64Utf8(cand.InvId ?? ""));
            SendAirdropNetChunked("AD_MCALL", _pendingRemoteMechCallId, meta, payload);
            ShowToast(L("⏳ 正在向房主调度锁定泰坦机甲...", "⏳ 正在向房主調度鎖定泰坦機甲...", "⏳ Requesting Host Mech dispatch lock..."), 2.2f);
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteMechQuery(string reqId, string meta)
        {
            string curGid, curMid, curLbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curLbl, out isRem);
            if (isRem) return;

            Vector2 termPos = Vector2.zero;
            int termZ = 0;
            string reqMapId = "";
            bool hasTerm = ParseAirdropTermAnchorMeta(meta, out termPos, out termZ, out reqMapId);
            string resolvedMapId = !string.IsNullOrEmpty(reqMapId) ? reqMapId : (curMid ?? "");
            if (hasTerm)
            {
                var tmpTargets = new List<AirdropRemoteContainerTarget>();
                string probeMap;
                ResolveHostRemoteAirdropBaseTargets(curGid, curMid, reqMapId, termPos, termZ, tmpTargets, null, null, out probeMap);
                if (!string.IsNullOrEmpty(probeMap)) resolvedMapId = probeMap;
            }

            var found = new List<AirdropMechCandidate>();
            _hostExtMechPathsByKey.Clear();
            ScanAuthoritativeTitanMechs(
                hasTerm,
                curGid,
                resolvedMapId,
                termPos,
                skipLiveVehicles: false,
                respectHostLocks: true,
                outList: found,
                outExtPaths: _hostExtMechPathsByKey);

            var rows = new List<string>(found.Count);
            for (int i = 0; i < found.Count; i++)
            {
                var c = found[i];
                if (c == null || string.IsNullOrEmpty(c.InvId)) continue;
                string locCode = "A";
                if (c.SourceKind == 0)
                    locCode = (hasTerm && Vector2.Distance(c.VehiclePos, termPos) <= 32f) ? "B" : "A";
                else if (c.SourceKind == 1)
                    locCode = "U";
                else if (c.SourceKind == 2)
                    locCode = "D";

                rows.Add(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}^{1}^{2:F1}^{3:F1}^{4}^{5}",
                    c.RemoteKey ?? "",
                    c.NetId,
                    c.Hp,
                    c.Fuel,
                    locCode,
                    EncodeBase64Utf8(c.InvId)));
            }
            SendAirdropNetChunked("AD_MQRY_R", reqId, resolvedMapId ?? "", string.Join(";", rows));
        }

        [HideFromIl2Cpp]
        private void OnClientHandleRemoteMechQueryReply(string reqId, string payload)
        {
            if (!string.Equals(reqId, _pendingRemoteMechQryId, StringComparison.Ordinal)) return;
            _pendingRemoteMechQryId = "";
            _remoteHostMechCandidates.Clear();
            _remoteHostMechCacheTime = Time.unscaledTime;

            if (!string.IsNullOrEmpty(payload) && IsTitanMechAvailable())
            {
                string[] rows = payload.Split(';');
                for (int i = 0; i < rows.Length; i++)
                {
                    if (string.IsNullOrEmpty(rows[i])) continue;
                    string[] segs = rows[i].Split('^');
                    if (segs.Length < 6) continue;
                    string rKey = segs[0];
                    int netId;
                    float hp, fuel;
                    if (!int.TryParse(segs[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out netId)) netId = 0;
                    if (!TryParseInvariantFloat(segs[2], out hp)) hp = 25000f;
                    if (!TryParseInvariantFloat(segs[3], out fuel)) fuel = 100f;
                    string locCode = segs[4];
                    string invId = DecodeBase64Utf8(segs[5]);
                    if (string.IsNullOrEmpty(invId) || !BridgeIsMechInventoryId(invId) || !BridgeIsMechDriveReady(invId)) continue;

                    string mTitle, mDetail;
                    BridgeDescribeMech(invId, hp, out mTitle, out mDetail);
                    string locTag;
                    if (locCode == "B")
                        locTag = L("房主基地驻留机甲 (远程可调)", "房主基地駐留機甲 (遠程可調)", "Host Base (Ready)");
                    else if (locCode == "U")
                        locTag = L("房主基地休眠区块机库", "房主基地休眠區塊機庫", "Host Base Unloaded Chunk");
                    else if (locCode == "D")
                        locTag = L("房主跨区/跨海基地机库", "房主跨區/跨海基地機庫", "Host Cross-Island Hangar");
                    else
                        locTag = L("房主地图待命机甲 (跨区调遣)", "房主地圖待命機甲 (跨區調遣)", "Host Active Map Standby");

                    _remoteHostMechCandidates.Add(new AirdropMechCandidate
                    {
                        SourceKind = 3,
                        NetId = netId,
                        RemoteKey = rKey,
                        LiveInstanceId = 0,
                        InvId = invId,
                        Hp = hp,
                        Fuel = fuel,
                        Title = mTitle,
                        Detail = mDetail,
                        LocationTag = locTag,
                    });
                }
            }

            ScanAvailableTitanMechsForAirlift(false, false);
            _windowDirty = true;
            if (_airdropWindowOpen) SyncAirdropUguiPanel();
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteMechCall(string reqId, string meta, string payload)
        {
            string curGid, curMid, curLbl;
            bool isRem;
            GetCurrentWorldAndMapIdentity(out curGid, out curMid, out curLbl, out isRem);
            if (isRem) return;

            if (!IsTitanMechAvailable() || string.IsNullOrEmpty(payload))
            {
                SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^NO_MOD");
                return;
            }
            string[] segs = payload.Split('^');
            if (segs.Length < 7)
            {
                SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^BAD_REQ");
                return;
            }

            string modeTag = segs[0];
            string remoteKey = segs[1];
            int targetNetId;
            float dropX, dropY;
            int dropZ;
            int.TryParse(segs[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out targetNetId);
            if (!TryParseInvariantFloat(segs[3], out dropX)) dropX = 0f;
            if (!TryParseInvariantFloat(segs[4], out dropY)) dropY = 0f;
            if (!int.TryParse(segs[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out dropZ)) dropZ = 0;
            string reqInvId = DecodeBase64Utf8(segs[6]);

            if (modeTag == "CDISK")
            {
                if (string.IsNullOrEmpty(reqInvId) || !BridgeIsMechInventoryId(reqInvId) || !BridgeIsMechDriveReady(reqInvId))
                {
                    SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^BAD_MECH");
                    return;
                }
                string cLock = "CDISK_" + reqId;
                _hostLockedMechKeys.Add(cLock);
                _hostMechEscrows[reqId] = new HostEscrowMechRecord
                {
                    CallId = reqId,
                    LockKey = cLock,
                    SourceKind = 2,
                    TargetNetId = 0,
                    LiveInstanceId = 0,
                    InvId = reqInvId,
                    Hp = 25000f,
                    Fuel = 100f,
                    DropPos = new Vector2(dropX, dropY),
                    DropZ = dropZ,
                    ExpiresAt = Time.unscaledTime + 25.0f,
                };
                SendAirdropNetChunked("AD_MCALL_R", reqId, "", "OK^25000^100^" + EncodeBase64Utf8(reqInvId));
                return;
            }

            if (string.IsNullOrEmpty(remoteKey) || _hostLockedMechKeys.Contains(remoteKey))
            {
                SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^LOCKED");
                return;
            }

            if (remoteKey.StartsWith("L_", StringComparison.Ordinal) || remoteKey.StartsWith("I_", StringComparison.Ordinal))
            {
                BasicVehicle foundV = null;
                try
                {
                    var liveList = BasicVehicle.s_liveVehicles;
                    if (liveList != null)
                    {
                        for (int i = 0; i < liveList.Count; i++)
                        {
                            var v = liveList[i];
                            if (v == null || v.vehicleData?.inventoryData == null) continue;
                            int vNet = BridgeGetVehicleNetId(v);
                            if ((targetNetId > 0 && vNet == targetNetId) ||
                                remoteKey == ("L_" + vNet.ToString(CultureInfo.InvariantCulture)) ||
                                remoteKey == ("I_" + v.GetInstanceID().ToString(CultureInfo.InvariantCulture)))
                            {
                                foundV = v;
                                break;
                            }
                        }
                    }
                }
                catch { foundV = null; }

                if (foundV == null || foundV.driverCharacterController != null || foundV.vehicleData?.inventoryData == null)
                {
                    SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^MISSING");
                    return;
                }
                string invId = foundV.vehicleData.inventoryData.inventoryId;
                if (!BridgeIsMechInventoryId(invId) || !BridgeIsMechDriveReady(invId))
                {
                    SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^MISSING");
                    return;
                }
                float hp = foundV.vehicleBodyWorkHP;
                float fuel = foundV.fuelTankData != null ? foundV.fuelTankData.fuel : 100f;
                int finalNetId = BridgeGetVehicleNetId(foundV);
                _hostLockedMechKeys.Add(remoteKey);
                _hostMechEscrows[reqId] = new HostEscrowMechRecord
                {
                    CallId = reqId,
                    LockKey = remoteKey,
                    SourceKind = 0,
                    TargetNetId = finalNetId,
                    LiveInstanceId = foundV.GetInstanceID(),
                    InvId = invId,
                    Hp = hp,
                    Fuel = fuel,
                    DropPos = new Vector2(dropX, dropY),
                    DropZ = dropZ,
                    ExpiresAt = Time.unscaledTime + 25.0f,
                };
                SendAirdropNetChunked("AD_MCALL_R", reqId, "",
                    string.Format(CultureInfo.InvariantCulture, "OK^{0:F1}^{1:F1}^{2}", hp, fuel, EncodeBase64Utf8(invId)));
                return;
            }

            if (remoteKey.StartsWith("U_", StringComparison.Ordinal))
            {
                string[] uParts = remoteKey.Split('_');
                int cx, cy;
                if (uParts.Length >= 4 &&
                    int.TryParse(uParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out cx) &&
                    int.TryParse(uParts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out cy))
                {
                    var cdm = ChunkDataManager.instance;
                    ChunkData cd = null;
                    try { cd = cdm != null ? (cdm.LoadChunkDataFromCache(new Vector2Int(cx, cy)) ?? cdm.LoadChunkData(new Vector2Int(cx, cy))) : null; } catch { cd = null; }
                    if (cd?.vehicleDataList != null)
                    {
                        int removeIdx = -1;
                        for (int k = cd.vehicleDataList.Count - 1; k >= 0; k--)
                        {
                            var vd = cd.vehicleDataList[k];
                            if (vd?.inventoryData == null) continue;
                            if (string.Equals(vd.inventoryData.inventoryId, reqInvId, StringComparison.Ordinal))
                            {
                                removeIdx = k;
                                break;
                            }
                        }
                        if (removeIdx >= 0)
                        {
                            var vd = cd.vehicleDataList[removeIdx];
                            float hp = vd.vehicleDurabilityTemp > 1f ? vd.vehicleDurabilityTemp : 25000f;
                            string invId = vd.inventoryData.inventoryId;
                            cd.vehicleDataList.RemoveAt(removeIdx);
                            var dirty = new HashSet<ChunkData> { cd };
                            FlushTouchedUnloadedChunks(dirty);

                            _hostLockedMechKeys.Add(remoteKey);
                            _hostMechEscrows[reqId] = new HostEscrowMechRecord
                            {
                                CallId = reqId,
                                LockKey = remoteKey,
                                SourceKind = 1,
                                TargetNetId = 0,
                                LiveInstanceId = 0,
                                InvId = invId,
                                Hp = hp,
                                Fuel = 100f,
                                DropPos = new Vector2(dropX, dropY),
                                DropZ = dropZ,
                                ExpiresAt = Time.unscaledTime + 25.0f,
                            };
                            SendAirdropNetChunked("AD_MCALL_R", reqId, "",
                                string.Format(CultureInfo.InvariantCulture, "OK^{0:F1}^100^{1}", hp, EncodeBase64Utf8(invId)));
                            return;
                        }
                    }
                }
                SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^MISSING");
                return;
            }

            if (remoteKey.StartsWith("E_", StringComparison.Ordinal))
            {
                if (!_hostExtMechPathsByKey.ContainsKey(remoteKey))
                {
                    Vector2 termPos; int termZ; string reqMapId;
                    if (ParseAirdropTermAnchorMeta(meta, out termPos, out termZ, out reqMapId))
                    {
                        var tmpTargets = new List<AirdropRemoteContainerTarget>();
                        string resolvedMid = reqMapId;
                        ResolveHostRemoteAirdropBaseTargets(curGid, curMid, reqMapId, termPos, termZ, tmpTargets, null, null, out resolvedMid);
                        ScanAuthoritativeTitanMechs(true, curGid, resolvedMid, termPos, true, true, new List<AirdropMechCandidate>(), _hostExtMechPathsByKey);
                    }
                }

                (string PrimaryPath, string MirrorPath) pInfo;
                if (_hostExtMechPathsByKey.TryGetValue(remoteKey, out pInfo) && !string.IsNullOrEmpty(pInfo.PrimaryPath) && File.Exists(pInfo.PrimaryPath))
                {
                    try
                    {
                        byte[] raw = File.ReadAllBytes(pInfo.PrimaryPath);
                        var il2cppBuf = new Il2CppStructArray<byte>(raw);
                        var stream = new Il2CppSystem.IO.MemoryStream(il2cppBuf);
                        ChunkData cd = ZZProtoModel.Deserialize<ChunkData>(stream);
                        if (cd?.vehicleDataList != null)
                        {
                            for (int k = cd.vehicleDataList.Count - 1; k >= 0; k--)
                            {
                                var vd = cd.vehicleDataList[k];
                                if (vd?.inventoryData != null && string.Equals(vd.inventoryData.inventoryId, reqInvId, StringComparison.Ordinal))
                                {
                                    float hp = vd.vehicleDurabilityTemp > 1f ? vd.vehicleDurabilityTemp : 25000f;
                                    string invId = vd.inventoryData.inventoryId;
                                    cd.vehicleDataList.RemoveAt(k);
                                    var dirtyExt = new HashSet<ExternalDiskChunkHandle>
                                    {
                                        new ExternalDiskChunkHandle
                                        {
                                            Cd = cd,
                                            PrimaryPath = pInfo.PrimaryPath,
                                            MirrorPath = pInfo.MirrorPath,
                                            Dirty = true,
                                        }
                                    };
                                    FlushModifiedExternalDiskChunks(dirtyExt);

                                    _hostLockedMechKeys.Add(remoteKey);
                                    _hostMechEscrows[reqId] = new HostEscrowMechRecord
                                    {
                                        CallId = reqId,
                                        LockKey = remoteKey,
                                        SourceKind = 2,
                                        TargetNetId = 0,
                                        LiveInstanceId = 0,
                                        InvId = invId,
                                        Hp = hp,
                                        Fuel = 100f,
                                        DropPos = new Vector2(dropX, dropY),
                                        DropZ = dropZ,
                                        ExpiresAt = Time.unscaledTime + 25.0f,
                                    };
                                    SendAirdropNetChunked("AD_MCALL_R", reqId, "",
                                        string.Format(CultureInfo.InvariantCulture, "OK^{0:F1}^100^{1}", hp, EncodeBase64Utf8(invId)));
                                    return;
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            SendAirdropNetChunked("AD_MCALL_R", reqId, "", "FAIL^MISSING");
        }

        [HideFromIl2Cpp]
        private void OnClientHandleRemoteMechCallReply(string reqId, string payload)
        {
            if (!string.Equals(reqId, _pendingRemoteMechCallId, StringComparison.Ordinal)) return;
            _pendingRemoteMechCallId = "";
            var cand = _pendingRemoteMechCallCand;
            _pendingRemoteMechCallCand = null;

            string[] segs = !string.IsNullOrEmpty(payload) ? payload.Split('^') : Array.Empty<string>();
            if (segs.Length < 4 || !string.Equals(segs[0], "OK", StringComparison.Ordinal))
            {
                string reason = segs.Length >= 2 ? segs[1] : "FAIL";
                _remoteHostMechCacheTime = -100f;
                PlayUiSfx(AudioController.instance?.failedAudioClip);
                ShowToast(reason == "LOCKED"
                    ? L("该泰坦机甲刚刚已被队友调度呼叫，请刷新重选！", "該泰坦機甲剛剛已被隊友調度呼叫，請刷新重選！", "That Mech was just locked by another player!")
                    : L("房主基地未找到该待命机甲（可能已被开走或驾驶中），请刷新机库！", "房主基地未找到該待命機甲（可能已被開走或駕駛中），請刷新機庫！", "Mech is no longer available at Host Base!"), 3.6f);
                DisarmAirdropBeacon(false);
                ScanAvailableTitanMechsForAirlift(true, true);
                return;
            }

            float hp, fuel;
            if (!TryParseInvariantFloat(segs[1], out hp)) hp = 25000f;
            if (!TryParseInvariantFloat(segs[2], out fuel)) fuel = 100f;
            string invId = DecodeBase64Utf8(segs[3]);

            // If client selected their own external historical save hangar, consume from local disk file atomically now
            if (cand != null && cand.SourceKind == 2 && !IsRemoteClientHostMechProxyMode())
            {
                bool removed = false;
                if (!string.IsNullOrEmpty(cand.PrimaryChunkPath) && File.Exists(cand.PrimaryChunkPath))
                {
                    try
                    {
                        byte[] raw = File.ReadAllBytes(cand.PrimaryChunkPath);
                        var il2cppBuf = new Il2CppStructArray<byte>(raw);
                        var stream = new Il2CppSystem.IO.MemoryStream(il2cppBuf);
                        ChunkData cd = ZZProtoModel.Deserialize<ChunkData>(stream);
                        if (cd?.vehicleDataList != null)
                        {
                            for (int k = cd.vehicleDataList.Count - 1; k >= 0; k--)
                            {
                                var vd = cd.vehicleDataList[k];
                                if (vd?.inventoryData != null && string.Equals(vd.inventoryData.inventoryId, cand.InvId, StringComparison.Ordinal))
                                {
                                    hp = vd.vehicleDurabilityTemp > 1f ? vd.vehicleDurabilityTemp : hp;
                                    cd.vehicleDataList.RemoveAt(k);
                                    var dirtyExt = new HashSet<ExternalDiskChunkHandle>
                                    {
                                        new ExternalDiskChunkHandle
                                        {
                                            Cd = cd,
                                            PrimaryPath = cand.PrimaryChunkPath,
                                            MirrorPath = cand.MirrorChunkPath,
                                            Dirty = true,
                                        }
                                    };
                                    FlushModifiedExternalDiskChunks(dirtyExt);
                                    removed = true;
                                    break;
                                }
                            }
                        }
                    }
                    catch { removed = false; }
                }
                if (!removed)
                {
                    string cancelReq = _aeNetSessionTag + (++_airdropRemoteSeq).ToString("X", CultureInfo.InvariantCulture);
                    SendAirdropNetChunked("AD_MDROP", cancelReq, "", "CANCEL^" + reqId);
                    PlayUiSfx(AudioController.instance?.failedAudioClip);
                    ShowToast(L("本地历史存档对应机甲未能扣除，已安全取消本次呼叫！", "本地歷史存檔對應機甲未能扣除，已安全取消本次呼叫！", "Failed to consume mech from local save chunk; cancelled cleanly."), 3.2f);
                    DisarmAirdropBeacon(false);
                    return;
                }
            }

            _clientActiveMechCallId = reqId;
            _escrowMechValid = true;
            _escrowMechNetId = cand != null ? cand.NetId : 0;
            _escrowMechLiveInstanceId = 0;
            _escrowMechInvId = invId;
            _escrowMechHp = hp;
            _escrowMechFuel = fuel;
            _remoteHostMechCacheTime = -100f;
            FinalizeArmedBeaconLaunch(_pendingRemoteMechCallPlayerPos, _pendingRemoteMechCallTargetPos);
        }

        [HideFromIl2Cpp]
        private void OnHostHandleRemoteMechDrop(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            string[] segs = payload.Split('^');
            if (segs.Length >= 2 && string.Equals(segs[0], "CANCEL", StringComparison.Ordinal))
            {
                string cancelId = segs[1];
                HostEscrowMechRecord cancelRec;
                if (_hostMechEscrows.TryGetValue(cancelId, out cancelRec))
                {
                    _hostMechEscrows.Remove(cancelId);
                    if (cancelRec != null) _hostLockedMechKeys.Remove(cancelRec.LockKey);
                }
                return;
            }
            if (segs.Length < 4) return;
            string callId = segs[0];
            HostEscrowMechRecord rec;
            if (!_hostMechEscrows.TryGetValue(callId, out rec) || rec == null) return;
            _hostMechEscrows.Remove(callId);
            _hostLockedMechKeys.Remove(rec.LockKey);

            float dx, dy;
            int dz;
            if (!TryParseInvariantFloat(segs[1], out dx)) dx = rec.DropPos.x;
            if (!TryParseInvariantFloat(segs[2], out dy)) dy = rec.DropPos.y;
            if (!int.TryParse(segs[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out dz)) dz = rec.DropZ;

            BridgeDeployMechAuthoritative(new Vector2(dx, dy), dz, rec.TargetNetId, rec.LiveInstanceId, rec.InvId, rec.Hp, rec.Fuel);
        }

        [HideFromIl2Cpp]
        private void SpawnRemoteMechLiftVisual(string senderTag, string payload)
        {
            if (string.IsNullOrEmpty(payload) || !IsTitanMechAvailable()) return;
            string[] segs = payload.Split('^');
            if (segs.Length < 10) return;

            float sx, sy, hx, hy, ex, ey, appDur, dropDur, depDur;
            if (!TryParseInvariantFloat(segs[0], out sx) || !TryParseInvariantFloat(segs[1], out sy) ||
                !TryParseInvariantFloat(segs[2], out hx) || !TryParseInvariantFloat(segs[3], out hy) ||
                !TryParseInvariantFloat(segs[4], out ex) || !TryParseInvariantFloat(segs[5], out ey))
                return;
            if (!TryParseInvariantFloat(segs[6], out appDur)) appDur = 1.35f;
            if (!TryParseInvariantFloat(segs[7], out dropDur)) dropDur = 0.78f;
            if (!TryParseInvariantFloat(segs[8], out depDur)) depDur = 1.25f;
            string invId = DecodeBase64Utf8(segs[9]);
            if (string.IsNullOrEmpty(invId)) return;

            if (_remoteMechLiftVisuals.Count >= 6)
            {
                DestroySingleRemoteMechLiftVisual(_remoteMechLiftVisuals[0]);
                _remoteMechLiftVisuals.RemoveAt(0);
            }

            EnsureAirdropWorldSprites();
            var rootGo = new GameObject("AE_RemoteMechLiftDrone");
            rootGo.hideFlags = HideFlags.HideAndDontSave;
            rootGo.transform.position = new Vector3(sx, sy, 0f);

            var rig1 = Drone3DRigInstance.TryCreate(
                "heavy_skycrane", "wasteland_olive", rootGo.transform,
                worldQuadSize: 4.65f, orthoHalfSize: 2.75f, camFocusOffsetY: -0.35f,
                rtPixels: 300, renderInterval: 0.030f, quadLocalPos: new Vector3(0f, 3.2f, 0f));
            var rig2 = Drone3DRigInstance.TryCreate(
                "heavy_skycrane", "wasteland_olive", rootGo.transform,
                worldQuadSize: 4.65f, orthoHalfSize: 2.75f, camFocusOffsetY: -0.35f,
                rtPixels: 300, renderInterval: 0.030f, quadLocalPos: new Vector3(1.9f, 3.65f, 0f));

            var shGo1 = new GameObject("Shadow1");
            shGo1.transform.SetParent(rootGo.transform, false);
            var sh1 = shGo1.AddComponent<SpriteRenderer>();
            sh1.sprite = _heavyDroneShadowSprite;
            shGo1.transform.localScale = new Vector3(1.4f, 1.1f, 1f);

            var shGo2 = new GameObject("Shadow2");
            shGo2.transform.SetParent(rootGo.transform, false);
            var sh2 = shGo2.AddComponent<SpriteRenderer>();
            sh2.sprite = _heavyDroneShadowSprite;
            shGo2.transform.localScale = new Vector3(1.35f, 1.0f, 1f);

            var slungGo = BridgeCreateSlungMech3D(invId, rootGo.transform, 10.55f);

            if (_mechHoistCableMat == null)
            {
                Shader cSh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                _mechHoistCableMat = new Material(cSh != null ? cSh : Shader.Find("Standard"));
                _mechHoistCableMat.hideFlags = HideFlags.HideAndDontSave;
            }

            Vector2 startPos = new Vector2(sx, sy);
            Vector2 hoverPos = new Vector2(hx, hy);
            Vector2 initVec = hoverPos - startPos;
            var vis = new RemoteMechLiftVisual
            {
                CallTag = senderTag ?? "",
                RootGo = rootGo,
                Rig1 = rig1,
                Rig2 = rig2,
                Shadow1 = sh1,
                Shadow2 = sh2,
                SlungGo = slungGo,
                StartPos = startPos,
                HoverPos = hoverPos,
                ExitPos = new Vector2(ex, ey),
                PrevPos = startPos,
                Heading2D = initVec.sqrMagnitude > 0.25f ? initVec.normalized : new Vector2(0.55f, -0.83f),
                ApproachDur = Mathf.Max(0.2f, appDur),
                DropDur = Mathf.Max(0.2f, dropDur),
                DepartDur = Mathf.Max(0.2f, depDur),
                Elapsed = 0f,
                Phase = 0,
                SlungLocalY = 10.55f,
                RotorDeg = 0f,
                RadarDeg = 0f,
                TrailNextAt = 0f,
            };

            for (int c = 0; c < vis.Cables.Length; c++)
            {
                var cGo = new GameObject("RemoteHoistCable_" + c);
                cGo.hideFlags = HideFlags.HideAndDontSave;
                cGo.transform.SetParent(rootGo.transform, false);
                var lr = cGo.AddComponent<LineRenderer>();
                lr.useWorldSpace = false;
                lr.positionCount = 2;
                lr.startWidth = 0.045f;
                lr.endWidth = 0.045f;
                Color cableCol = new Color(0.72f, 0.76f, 0.80f, 0.92f);
                lr.startColor = cableCol;
                lr.endColor = cableCol;
                lr.sharedMaterial = _mechHoistCableMat;
                vis.Cables[c] = lr;
            }

            vis.Rig1?.SetActive(true);
            vis.Rig2?.SetActive(true);
            SyncAirdropWorldEntityLayer(rootGo, 15, true);
            _remoteMechLiftVisuals.Add(vis);
        }

        [HideFromIl2Cpp]
        private void UpdateRemoteMechLiftVisuals()
        {
            if (_remoteMechLiftVisuals.Count == 0) return;
            float dt = Time.deltaTime;
            float unscaledNow = Time.unscaledTime;

            for (int idx = _remoteMechLiftVisuals.Count - 1; idx >= 0; idx--)
            {
                var vis = _remoteMechLiftVisuals[idx];
                if (vis == null || vis.RootGo == null)
                {
                    DestroySingleRemoteMechLiftVisual(vis);
                    _remoteMechLiftVisuals.RemoveAt(idx);
                    continue;
                }

                vis.Elapsed += dt;
                Vector2 groundPos = vis.HoverPos;
                float height = 12.2f;

                if (vis.Phase == 0)
                {
                    float t = Mathf.Clamp01(vis.Elapsed / vis.ApproachDur);
                    float ease = 1f - (1f - t) * (1f - t);
                    groundPos = Vector2.Lerp(vis.StartPos, vis.HoverPos, ease);
                    vis.SlungLocalY = 10.55f;
                    if (t >= 1f)
                    {
                        vis.Phase = 1;
                        vis.Elapsed = 0f;
                        for (int c = 0; c < vis.Cables.Length; c++)
                        {
                            if (vis.Cables[c] != null && vis.Cables[c].gameObject != null)
                                vis.Cables[c].gameObject.SetActive(false);
                        }
                        PlayWorldSfx(AudioController.instance?.airpressureClip ?? AudioController.instance?.deployClip, vis.HoverPos, 0.88f);
                    }
                }
                else if (vis.Phase == 1)
                {
                    float t = Mathf.Clamp01(vis.Elapsed / vis.DropDur);
                    groundPos = vis.HoverPos;
                    vis.SlungLocalY = Mathf.Lerp(10.55f, 0.0f, t * t * t);
                    if (unscaledNow >= vis.TrailNextAt)
                    {
                        vis.TrailNextAt = unscaledNow + 0.055f;
                        Vector2 trailPos = vis.HoverPos + new Vector2(UnityEngine.Random.Range(-0.35f, 0.35f), vis.SlungLocalY + 0.35f);
                        SpawnSingleSmokePuff(trailPos,
                            new Vector2(UnityEngine.Random.Range(-0.55f, 0.55f), UnityEngine.Random.Range(1.2f, 2.5f)),
                            0.72f, new Color(0.84f, 0.87f, 0.90f, 0.58f));
                    }
                    if (t >= 1f)
                    {
                        if (vis.SlungGo != null)
                        {
                            BridgeDestroySlungMech3D(vis.SlungGo);
                            vis.SlungGo = null;
                        }
                        PlayWorldSfx(AudioController.instance?.airpressureClip ?? AudioController.instance?.deployClip, vis.HoverPos, 0.92f);
                        for (int k = 0; k < 14; k++)
                        {
                            float a = (k / 14f) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.18f, 0.18f);
                            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.68f);
                            SpawnSingleSmokePuff(vis.HoverPos + dir * UnityEngine.Random.Range(0.4f, 1.5f),
                                dir * UnityEngine.Random.Range(1.8f, 4.6f) + Vector2.up * UnityEngine.Random.Range(0.25f, 0.95f),
                                UnityEngine.Random.Range(0.95f, 1.45f), new Color(0.76f, 0.72f, 0.66f, 0.84f));
                        }
                        vis.Phase = 2;
                        vis.Elapsed = 0f;
                    }
                }
                else
                {
                    float t = Mathf.Clamp01(vis.Elapsed / vis.DepartDur);
                    groundPos = Vector2.Lerp(vis.HoverPos, vis.ExitPos, t * t);
                    height = 12.2f + t * 5.2f;
                    if (t >= 1f)
                    {
                        DestroySingleRemoteMechLiftVisual(vis);
                        _remoteMechLiftVisuals.RemoveAt(idx);
                        continue;
                    }
                }

                vis.RootGo.transform.position = new Vector3(groundPos.x, groundPos.y, 0f);
                Vector2 delta = groundPos - vis.PrevPos;
                bool isMoving = delta.sqrMagnitude > 0.0004f;
                if (isMoving)
                    vis.Heading2D = Vector2.Lerp(vis.Heading2D, delta.normalized, Mathf.Clamp01(dt * 8f)).normalized;
                vis.PrevPos = groundPos;

                Vector2 side = new Vector2(-vis.Heading2D.y, vis.Heading2D.x);
                if (side.sqrMagnitude < 0.01f) side = Vector2.right;
                else side.Normalize();

                int pOrder = SyncAirdropWorldEntityLayer(vis.RootGo, 15, true);
                int targetSortId = vis.Shadow1 != null ? vis.Shadow1.sortingLayerID : 0;
                float hoverBob = Mathf.Sin(unscaledNow * 8f) * 0.08f;
                float hoverBob2 = Mathf.Sin(unscaledNow * 8f + 1.1f) * 0.08f;

                if (vis.Shadow1 != null)
                {
                    vis.Shadow1.sortingOrder = pOrder - 1;
                    if (vis.Phase == 1)
                    {
                        float prog = Mathf.Clamp01(1f - vis.SlungLocalY / 10.55f);
                        float sc = Mathf.Lerp(0.45f, 1.65f, prog);
                        vis.Shadow1.transform.localScale = new Vector3(sc, sc * 0.8f, 1f);
                        vis.Shadow1.transform.localPosition = Vector3.zero;
                    }
                    else
                    {
                        float sc = Mathf.Clamp(1.6f - height * 0.1f, 0.55f, 1.5f);
                        vis.Shadow1.transform.localScale = new Vector3(sc, sc * 0.8f, 1f);
                        vis.Shadow1.transform.localPosition = new Vector3(-side.x * 1.85f, -side.y * 0.75f, 0f);
                    }
                }
                if (vis.Shadow2 != null)
                {
                    vis.Shadow2.sortingOrder = pOrder - 1;
                    float sc2 = vis.Phase == 1 ? 0.45f : Mathf.Clamp(1.6f - height * 0.1f, 0.55f, 1.5f);
                    vis.Shadow2.transform.localScale = new Vector3(sc2, sc2 * 0.8f, 1f);
                    vis.Shadow2.transform.localPosition = new Vector3(side.x * 1.85f, side.y * 0.75f, 0f);
                }

                vis.RotorDeg = (vis.RotorDeg + dt * 1180f) % 3600f;
                vis.RadarDeg = (vis.RadarDeg + dt * 210f) % 3600f;

                Vector3 d1Pos = new Vector3(-side.x * 1.85f, height + hoverBob - side.y * 0.35f, 0f);
                Vector3 d2Pos = new Vector3(side.x * 1.85f, height + hoverBob2 + side.y * 0.35f, 0f);

                if (vis.Rig1 != null)
                {
                    vis.Rig1.SyncSorting(vis.RootGo.layer, targetSortId, pOrder + 15);
                    vis.Rig1.SetQuadLocalPosition(d1Pos);
                    vis.Rig1.UpdatePoseAndRender(vis.Heading2D, isMoving ? 10.5f : 2.5f, 0f, vis.RotorDeg, vis.RadarDeg, false, unscaledNow);
                }
                if (vis.Rig2 != null)
                {
                    vis.Rig2.SyncSorting(vis.RootGo.layer, targetSortId, pOrder + 16);
                    vis.Rig2.SetQuadLocalPosition(d2Pos);
                    vis.Rig2.UpdatePoseAndRender(vis.Heading2D, isMoving ? 10.5f : 2.5f, 0f, vis.RotorDeg + 55f, vis.RadarDeg, false, unscaledNow);
                }

                if (vis.SlungGo != null)
                {
                    bool isFreefall = vis.Phase == 1;
                    float sway = isFreefall ? 0f : Mathf.Sin(unscaledNow * 4.5f) * 0.05f;
                    Vector3 mechPos = new Vector3(sway, vis.SlungLocalY + (isFreefall ? 0f : hoverBob * 0.4f), 0f);
                    vis.SlungGo.transform.localPosition = mechPos;
                    BridgeSyncSlungMechSorting(vis.SlungGo, vis.RootGo.layer, targetSortId, pOrder + 12);
                    if (!isFreefall)
                    {
                        Vector3 shL = mechPos + new Vector3(-0.52f, 1.05f, 0f);
                        Vector3 shR = mechPos + new Vector3(0.52f, 1.05f, 0f);
                        Vector3 wFore = new Vector3(vis.Heading2D.x * 0.25f, vis.Heading2D.y * 0.14f - 0.18f, 0f);
                        Vector3[] topPts = { d1Pos + wFore, d1Pos - wFore, d2Pos + wFore, d2Pos - wFore };
                        Vector3[] botPts = { shL, shL, shR, shR };
                        for (int c = 0; c < vis.Cables.Length; c++)
                        {
                            var lr = vis.Cables[c];
                            if (lr == null || !lr.gameObject.activeSelf) continue;
                            lr.sortingLayerID = targetSortId;
                            lr.sortingOrder = pOrder + 13;
                            lr.SetPosition(0, topPts[c]);
                            lr.SetPosition(1, botPts[c]);
                        }
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void DestroySingleRemoteMechLiftVisual(RemoteMechLiftVisual vis)
        {
            if (vis == null) return;
            try { vis.Rig1?.Dispose(); } catch { }
            vis.Rig1 = null;
            try { vis.Rig2?.Dispose(); } catch { }
            vis.Rig2 = null;
            if (vis.SlungGo != null)
            {
                try { BridgeDestroySlungMech3D(vis.SlungGo); } catch { }
                vis.SlungGo = null;
            }
            for (int c = 0; c < vis.Cables.Length; c++)
            {
                if (vis.Cables[c] != null && vis.Cables[c].gameObject != null)
                    UnityEngine.Object.Destroy(vis.Cables[c].gameObject);
                vis.Cables[c] = null;
            }
            if (vis.RootGo != null)
            {
                UnityEngine.Object.Destroy(vis.RootGo);
                vis.RootGo = null;
            }
        }

        [HideFromIl2Cpp]
        private void DestroyAllRemoteMechLiftVisuals()
        {
            for (int i = 0; i < _remoteMechLiftVisuals.Count; i++)
                DestroySingleRemoteMechLiftVisual(_remoteMechLiftVisuals[i]);
            _remoteMechLiftVisuals.Clear();
        }
    }
}
