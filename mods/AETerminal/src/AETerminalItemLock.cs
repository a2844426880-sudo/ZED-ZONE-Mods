using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;

namespace AETerminal
{
    public static partial class AETerminalPatches
    {
        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.ShowItemOptions))]
        [HarmonyPrefix]
        public static void OnBasicItemUIShowItemOptionsPrefix(BasicItemUI __instance)
        {
            AETerminalManager.ActiveShowOptionsItemUI = __instance;
        }

        [HarmonyPatch(typeof(ButtonsPanel), nameof(ButtonsPanel.ShowButtons), new Type[]
        {
            typeof(RectTransform),
            typeof(Il2CppSystem.Collections.Generic.List<Button>)
        })]
        [HarmonyPrefix]
        public static void OnButtonsPanelShowButtonsPrefix(RectTransform __0, Il2CppSystem.Collections.Generic.List<Button> __1)
        {
            try
            {
                if (AETerminalManager.Instance != null)
                {
                    AETerminalManager.Instance.InjectItemLockMenuButton(__0, __1);
                }
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 注入物品锁菜单按钮异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(ButtonsPanel), nameof(ButtonsPanel.ClosePanel))]
        [HarmonyPostfix]
        public static void OnButtonsPanelClosePanelPostfix()
        {
            try
            {
                if (AETerminalManager.Instance != null)
                {
                    var bp = ButtonsPanel._instance;
                    if (bp == null || !bp.gameObject.activeInHierarchy)
                        AETerminalManager.Instance.CleanupInjectedItemLockMenuButton();
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.Init), new Type[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnBasicItemUIInitPostfix(BasicItemUI __instance)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null)
                {
                    mgr.RefreshBasicItemUILockBadge(__instance);
                    mgr.ApplySingleItemUiNumberOverrideIfTerminal(__instance);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.RefreshItemUI))]
        [HarmonyPostfix]
        public static void OnBasicItemUIRefreshItemUIPostfix(BasicItemUI __instance)
        {
            try
            {
                var mgr = AETerminalManager.Instance;
                if (mgr != null)
                {
                    mgr.RefreshBasicItemUILockBadge(__instance);
                    mgr.ApplySingleItemUiNumberOverrideIfTerminal(__instance);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.ObjectPoolInit))]
        [HarmonyPostfix]
        public static void OnBasicItemUIObjectPoolInitPostfix(BasicItemUI __instance)
        {
            try
            {
                AETerminalManager.HideLockBadgeOnPooledItemUI(__instance);
            }
            catch { }
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.AutoSorting), new Type[]
        {
            typeof(bool), typeof(bool), typeof(AutoSortMode), typeof(bool)
        })]
        [HarmonyPrefix]
        public static bool OnInventoryDataAutoSortingPrefix(InventoryData __instance, ref bool __result)
        {
            try
            {
                if (AETerminalManager.Instance != null &&
                    AETerminalManager.Instance.TryAutoSortPreservingLockedItems(__instance, out __result))
                {
                    return false;
                }
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 保留锁定物品整理异常: " + ex.Message);
            }
            return true;
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.TryAddItemWithAutoSorting), new Type[]
        {
            typeof(ItemData)
        })]
        [HarmonyPrefix]
        public static void OnInventoryDataTryAddWithAutoSortPrefix(ItemData __0)
        {
            try { AETerminalManager.EnterTryAddItemWithAutoSorting(__0); } catch { }
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.TryAddItemWithAutoSorting), new Type[]
        {
            typeof(ItemData)
        })]
        [HarmonyFinalizer]
        public static void OnInventoryDataTryAddWithAutoSortFinalizer()
        {
            try { AETerminalManager.ExitTryAddItemWithAutoSorting(); } catch { }
        }

        [HarmonyPatch(typeof(NearbyStorageLocator), nameof(NearbyStorageLocator.QuickStack), new Type[]
        {
            typeof(Il2CppSystem.Collections.Generic.List<InventoryData>),
            typeof(Il2CppSystem.Collections.Generic.List<InventoryData>)
        })]
        [HarmonyPrefix]
        public static void OnNearbyQuickStackListPrefix(Il2CppSystem.Collections.Generic.List<InventoryData> __0)
        {
            try { AETerminalManager.HoldBackLockedItemsBeforeQuickStack(__0); } catch { }
        }

        [HarmonyPatch(typeof(NearbyStorageLocator), nameof(NearbyStorageLocator.QuickStack), new Type[]
        {
            typeof(Il2CppSystem.Collections.Generic.List<InventoryData>),
            typeof(Il2CppSystem.Collections.Generic.List<InventoryData>)
        })]
        [HarmonyFinalizer]
        public static void OnNearbyQuickStackListFinalizer()
        {
            try { AETerminalManager.RestoreHeldBackLockedItemsAfterQuickStack(); } catch { }
        }

        [HarmonyPatch(typeof(NearbyStorageLocator), nameof(NearbyStorageLocator.QuickStack), new Type[]
        {
            typeof(InventoryData),
            typeof(Il2CppSystem.Collections.Generic.List<InventoryData>)
        })]
        [HarmonyPrefix]
        public static void OnNearbyQuickStackSinglePrefix(InventoryData __0)
        {
            try { AETerminalManager.HoldBackLockedItemsFromSingleSource(__0); } catch { }
        }

        [HarmonyPatch(typeof(NearbyStorageLocator), nameof(NearbyStorageLocator.QuickStack), new Type[]
        {
            typeof(InventoryData),
            typeof(Il2CppSystem.Collections.Generic.List<InventoryData>)
        })]
        [HarmonyFinalizer]
        public static void OnNearbyQuickStackSingleFinalizer()
        {
            try { AETerminalManager.RestoreHeldBackLockedItemsAfterQuickStack(); } catch { }
        }
    }

    public partial class AETerminalManager
    {
        public const string ITEM_LOCK_PROP_KEY = "AE_ITEM_LOCK";
        private const string LOCK_BADGE_OBJ_NAME = "AE_ItemLockBadge";

        internal static BasicItemUI ActiveShowOptionsItemUI;
        private GameObject _customLockMenuBtnGo;
        private static Sprite _itemPadlockBadgeSprite;
        private static Texture2D _itemPadlockBadgeTex;
        private static bool _inPinnedAutoSort;

        private sealed class QuickStackHeldItem
        {
            public InventoryData Inv;
            public ItemData Item;
            public Vector2Int Coord;
            public bool Rot;
        }

        [ThreadStatic]
        private static Stack<List<QuickStackHeldItem>> _quickStackHeldStack;

        [ThreadStatic]
        private static Stack<IntPtr> _tryAddAutoSortItemStack;

        private static bool IsInTryAddItemWithAutoSorting =>
            _tryAddAutoSortItemStack != null && _tryAddAutoSortItemStack.Count > 0;

        private static IntPtr CurrentTryAddPendingItemPtr =>
            (_tryAddAutoSortItemStack != null && _tryAddAutoSortItemStack.Count > 0)
                ? _tryAddAutoSortItemStack.Peek()
                : IntPtr.Zero;

        [HideFromIl2Cpp]
        public static void EnterTryAddItemWithAutoSorting(ItemData item)
        {
            if (_tryAddAutoSortItemStack == null) _tryAddAutoSortItemStack = new Stack<IntPtr>(4);
            _tryAddAutoSortItemStack.Push(item != null ? item.Pointer : IntPtr.Zero);
        }

        [HideFromIl2Cpp]
        public static void ExitTryAddItemWithAutoSorting()
        {
            if (_tryAddAutoSortItemStack != null && _tryAddAutoSortItemStack.Count > 0)
                _tryAddAutoSortItemStack.Pop();
        }

        [HideFromIl2Cpp]
        public static bool IsItemInstanceLocked(ItemData item)
        {
            if (item == null) return false;
            try
            {
                return string.Equals(item.GetProperty(ITEM_LOCK_PROP_KEY), "1", StringComparison.Ordinal);
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        public static bool IsItemOrUiGroupLocked(BasicItemUI ui, ItemData primaryItem)
        {
            if (IsItemInstanceLocked(primaryItem)) return true;
            try
            {
                if (ui != null && ui.isFoodGroup && ui.FoodGroupMembers != null)
                {
                    for (int i = 0; i < ui.FoodGroupMembers.Count; i++)
                    {
                        if (IsItemInstanceLocked(ui.FoodGroupMembers[i])) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        public static void SetItemInstanceLocked(ItemData item, bool locked)
        {
            if (item == null) return;
            try
            {
                if (locked)
                {
                    item.SetProperty(ITEM_LOCK_PROP_KEY, "1");
                }
                else
                {
                    item.SetProperty(ITEM_LOCK_PROP_KEY, "");
                    if (item.itemPropertyPairs != null)
                    {
                        for (int i = item.itemPropertyPairs.Count - 1; i >= 0; i--)
                        {
                            var pair = item.itemPropertyPairs[i];
                            if (pair != null && string.Equals(pair.key, ITEM_LOCK_PROP_KEY, StringComparison.Ordinal))
                                item.itemPropertyPairs.RemoveAt(i);
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public static void StripItemInstanceLock(ItemData item)
        {
            if (item == null) return;
            if (IsItemInstanceLocked(item))
                SetItemInstanceLocked(item, false);
        }

        [HideFromIl2Cpp]
        public static bool HasAnyInstanceLockedItem(InventoryData inv)
        {
            if (inv == null || inv.itemList == null) return false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it == null) continue;
                if (IsItemInstanceLocked(it)) return true;
                if (it.inventoryData != null && HasAnyInstanceLockedItemRecursive(it.inventoryData, 0, null))
                    return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        public static bool HasAnyInstanceLockedItemRecursive(InventoryData inv, int depth, HashSet<IntPtr> seen)
        {
            if (inv == null || inv.itemList == null || depth > 2) return false;
            if (seen == null) seen = new HashSet<IntPtr>();
            if (!seen.Add(inv.Pointer)) return false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it == null) continue;
                if (IsItemInstanceLocked(it)) return true;
                if (it.inventoryData != null && HasAnyInstanceLockedItemRecursive(it.inventoryData, depth + 1, seen))
                    return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        public static bool HasAnyInstanceLockedPlayerItem(CharacterData cd)
        {
            if (cd == null) return false;
            var roots = new List<InventoryData>(12);
            CollectPlayerRootInventories(cd, roots, null);
            for (int i = 0; i < roots.Count; i++)
            {
                if (HasAnyInstanceLockedItemRecursive(roots[i], 0, null))
                    return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool ShouldProtectLockedItemFromAutoDeposit(ItemData item)
        {
            if (item == null) return false;
            if (IsItemInstanceLocked(item)) return true;
            if (item.inventoryData != null && HasAnyInstanceLockedItemRecursive(item.inventoryData, 0, null))
                return true;
            return false;
        }

        [HideFromIl2Cpp]
        public static void HoldBackLockedItemsBeforeQuickStack(Il2CppSystem.Collections.Generic.List<InventoryData> sources)
        {
            if (_quickStackHeldStack == null) _quickStackHeldStack = new Stack<List<QuickStackHeldItem>>(4);
            var frame = new List<QuickStackHeldItem>(16);
            _quickStackHeldStack.Push(frame);
            if (sources == null) return;
            for (int i = 0; i < sources.Count; i++)
            {
                HoldBackLockedFromInvInternal(sources[i], frame);
            }
        }

        [HideFromIl2Cpp]
        public static void HoldBackLockedItemsFromSingleSource(InventoryData source)
        {
            if (_quickStackHeldStack == null) _quickStackHeldStack = new Stack<List<QuickStackHeldItem>>(4);
            var frame = new List<QuickStackHeldItem>(8);
            _quickStackHeldStack.Push(frame);
            if (source == null) return;
            HoldBackLockedFromInvInternal(source, frame);
        }

        [HideFromIl2Cpp]
        private static void HoldBackLockedFromInvInternal(InventoryData inv, List<QuickStackHeldItem> frame)
        {
            if (frame == null || inv == null || inv.itemList == null) return;
            for (int i = inv.itemList.Count - 1; i >= 0; i--)
            {
                var it = inv.itemList[i];
                if (it == null) continue;
                if (IsItemInstanceLocked(it) || (it.inventoryData != null && HasAnyInstanceLockedItemRecursive(it.inventoryData, 0, null)))
                {
                    frame.Add(new QuickStackHeldItem
                    {
                        Inv = inv,
                        Item = it,
                        Coord = it.inventoryCoordinate,
                        Rot = it.rotateFlag
                    });
                    inv.itemList.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        public static void RestoreHeldBackLockedItemsAfterQuickStack()
        {
            if (_quickStackHeldStack == null || _quickStackHeldStack.Count == 0) return;
            var frame = _quickStackHeldStack.Pop();
            if (frame == null || frame.Count == 0) return;

            var dirtyInvs = new HashSet<IntPtr>();
            var invRefs = new List<InventoryData>();

            for (int i = frame.Count - 1; i >= 0; i--)
            {
                var h = frame[i];
                if (h == null || h.Inv == null || h.Item == null || h.Inv.itemList == null) continue;
                h.Item.inventoryCoordinate = h.Coord;
                h.Item.rotateFlag = h.Rot;
                if (!ListContains(h.Inv.itemList, h.Item))
                    h.Inv.itemList.Add(h.Item);
                if (dirtyInvs.Add(h.Inv.Pointer))
                    invRefs.Add(h.Inv);
            }

            for (int i = 0; i < invRefs.Count; i++)
            {
                var inv = invRefs[i];
                try
                {
                    inv.SetOccupyDataDirty();
                    inv.RefreshOccupyData();
                    inv.RefreshTotalItemWeight();
                    inv.NotifyDataChanged(true, null, false);
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private static Sprite GetOrCreateItemPadlockBadgeSprite()
        {
            if (_itemPadlockBadgeSprite != null) return _itemPadlockBadgeSprite;
            const int W = 16;
            const int H = 16;
            _itemPadlockBadgeTex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            _itemPadlockBadgeTex.name = "AE_ItemPadlockBadgeTex";
            _itemPadlockBadgeTex.filterMode = FilterMode.Point;
            _itemPadlockBadgeTex.wrapMode = TextureWrapMode.Clamp;
            _itemPadlockBadgeTex.hideFlags = HideFlags.HideAndDontSave;

            var pix = new Color[W * H];
            for (int i = 0; i < pix.Length; i++) pix[i] = Color.clear;

            Color outline = new Color(0.08f, 0.09f, 0.11f, 0.96f);
            Color gold = new Color(1.00f, 0.72f, 0.24f, 1.00f);
            Color goldHi = new Color(1.00f, 0.88f, 0.56f, 1.00f);
            Color shackle = new Color(0.84f, 0.90f, 0.96f, 1.00f);
            Color keyhole = new Color(0.14f, 0.11f, 0.08f, 1.00f);

            void SetPx(int x, int y, Color c)
            {
                if (x >= 0 && x < W && y >= 0 && y < H)
                    pix[y * W + x] = c;
            }

            // Padlock shackle arch (top rows y = 9..14)
            for (int y = 9; y <= 14; y++)
            {
                for (int x = 4; x <= 11; x++)
                {
                    bool outer = (y == 14 && x >= 5 && x <= 10)
                              || (y == 13 && (x == 4 || x == 5 || x == 10 || x == 11))
                              || (y >= 9 && y <= 12 && (x == 4 || x == 11));
                    bool inner = (y == 13 && x >= 6 && x <= 9)
                              || (y >= 9 && y <= 12 && (x == 5 || x == 10));
                    if (outer) SetPx(x, y, outline);
                    else if (inner) SetPx(x, y, shackle);
                }
            }
            for (int x = 5; x <= 10; x++)
            {
                SetPx(x, 13, x == 5 || x == 10 ? shackle : shackle);
            }
            SetPx(6, 14, shackle); SetPx(7, 14, shackle); SetPx(8, 14, shackle); SetPx(9, 14, shackle);
            for (int x = 6; x <= 9; x++) SetPx(x, 15, outline);
            SetPx(5, 14, outline); SetPx(10, 14, outline);
            SetPx(6, 12, outline); SetPx(7, 12, outline); SetPx(8, 12, outline); SetPx(9, 12, outline);
            SetPx(6, 11, outline); SetPx(9, 11, outline);
            SetPx(6, 10, outline); SetPx(9, 10, outline);

            // Padlock body (rows y = 1..9, cols x = 2..13)
            for (int y = 1; y <= 9; y++)
            {
                for (int x = 2; x <= 13; x++)
                {
                    bool border = (y == 1 || y == 9 || x == 2 || x == 13);
                    if (border) SetPx(x, y, outline);
                    else if (y == 8 || x == 3) SetPx(x, y, goldHi);
                    else SetPx(x, y, gold);
                }
            }

            // Keyhole center
            SetPx(7, 6, keyhole); SetPx(8, 6, keyhole);
            SetPx(7, 5, keyhole); SetPx(8, 5, keyhole);
            SetPx(7, 4, keyhole); SetPx(8, 4, keyhole);
            SetPx(7, 3, keyhole); SetPx(8, 3, keyhole);

            _itemPadlockBadgeTex.SetPixels(pix);
            _itemPadlockBadgeTex.Apply(false, false);

            _itemPadlockBadgeSprite = Sprite.Create(
                _itemPadlockBadgeTex,
                new Rect(0f, 0f, W, H),
                new Vector2(0.5f, 0.5f),
                16f);
            _itemPadlockBadgeSprite.hideFlags = HideFlags.HideAndDontSave;
            return _itemPadlockBadgeSprite;
        }

        [HideFromIl2Cpp]
        public static void HideLockBadgeOnPooledItemUI(BasicItemUI ui)
        {
            if (ui == null) return;
            var tr = ui.transform.Find(LOCK_BADGE_OBJ_NAME);
            if (tr != null && tr.gameObject.activeSelf)
                tr.gameObject.SetActive(false);
        }

        [HideFromIl2Cpp]
        public void RefreshBasicItemUILockBadge(BasicItemUI ui)
        {
            if (ui == null || ui.gameObject == null) return;

            var panel = ui.inventoryPanel;
            var inv = panel != null ? panel.inventoryData : null;
            bool isTerminalSlot = (_windowInv != null && inv != null && inv.Pointer == _windowInv.Pointer);

            bool showLock = !isTerminalSlot
                         && ui.itemdata != null
                         && (IsItemOrUiGroupLocked(ui, ui.itemdata)
                             || (ui.itemdata.inventoryData != null && HasAnyInstanceLockedItemRecursive(ui.itemdata.inventoryData, 0, null)));

            Transform existing = ui.transform.Find(LOCK_BADGE_OBJ_NAME);
            if (!showLock)
            {
                if (existing != null && existing.gameObject.activeSelf)
                    existing.gameObject.SetActive(false);
                return;
            }

            GameObject badgeGo;
            RectTransform badgeRt;
            Image badgeImg;
            if (existing == null)
            {
                badgeGo = new GameObject(LOCK_BADGE_OBJ_NAME);
                badgeGo.hideFlags = HideFlags.HideAndDontSave;
                badgeGo.transform.SetParent(ui.transform, false);
                badgeRt = badgeGo.AddComponent<RectTransform>();
                badgeRt.anchorMin = new Vector2(0f, 1f);
                badgeRt.anchorMax = new Vector2(0f, 1f);
                badgeRt.pivot = new Vector2(0f, 1f);
                badgeRt.anchoredPosition = new Vector2(2f, -2f);
                badgeRt.sizeDelta = new Vector2(14f, 14f);

                badgeImg = badgeGo.AddComponent<Image>();
                badgeImg.sprite = GetOrCreateItemPadlockBadgeSprite();
                badgeImg.color = Color.white;
                badgeImg.raycastTarget = false;
                badgeImg.preserveAspect = true;
            }
            else
            {
                badgeGo = existing.gameObject;
                badgeRt = badgeGo.GetComponent<RectTransform>();
                badgeImg = badgeGo.GetComponent<Image>();
                if (badgeImg != null && badgeImg.sprite == null)
                    badgeImg.sprite = GetOrCreateItemPadlockBadgeSprite();
            }

            if (badgeRt != null && ui.rectTransform != null)
            {
                // Keep padlock upright even if the parent weapon slot is rotated 90 degrees
                badgeRt.localRotation = Quaternion.Inverse(ui.rectTransform.localRotation);
            }
            badgeGo.transform.SetAsLastSibling();
            if (!badgeGo.activeSelf) badgeGo.SetActive(true);
        }

        [HideFromIl2Cpp]
        public void CleanupInjectedItemLockMenuButton()
        {
            if (_customLockMenuBtnGo != null)
            {
                try
                {
                    _customLockMenuBtnGo.SetActive(false);
                    _customLockMenuBtnGo.transform.SetParent(null, false);
                }
                catch { }
                UnityEngine.Object.Destroy(_customLockMenuBtnGo);
                _customLockMenuBtnGo = null;
            }
        }

        [HideFromIl2Cpp]
        public void InjectItemLockMenuButton(RectTransform targetRect, Il2CppSystem.Collections.Generic.List<Button> buttonList)
        {
            CleanupInjectedItemLockMenuButton();

            var ui = ActiveShowOptionsItemUI;
            if (ui == null || ui.itemdata == null || buttonList == null || buttonList.Count == 0)
                return;

            var panel = ui.inventoryPanel;
            InventoryData srcInv = panel != null ? panel.inventoryData : null;
            if (srcInv == null) srcInv = FindPlayerInventoryContainingItem(ui.itemdata);
            if (srcInv == null) return;

            if (_windowInv != null && srcInv.Pointer == _windowInv.Pointer) return;
            try
            {
                if (NearbyItemInventoryPanel.IsGroundPseudoInventory(srcInv)) return;
            }
            catch { }

            if (!IsPlayerSideInventory(srcInv, panel)) return;

            // Pick a clean non-dangerous button as our clone template
            Button templateBtn = null;
            bool templateIsDangerous = false;
            for (int i = 0; i < buttonList.Count; i++)
            {
                var b = buttonList[i];
                if (b == null || !b.interactable) continue;
                var t = b.GetComponentInChildren<Text>(true);
                string txt = t != null ? (t.text ?? "").Trim() : "";
                if (txt.Length == 0 || txt.Contains("---") || txt.Contains("丢弃") || txt.Contains("丟棄") || txt.Contains("Drop") || txt.Contains("拆") || txt.Contains("Disassemble"))
                    continue;
                templateBtn = b;
                break;
            }
            if (templateBtn == null)
            {
                templateBtn = buttonList[0];
                templateIsDangerous = true;
            }
            if (templateBtn == null) return;

            var targets = new List<ItemData>(4);
            if (ui.isFoodGroup && ui.FoodGroupMembers != null && ui.FoodGroupMembers.Count > 0)
            {
                for (int i = 0; i < ui.FoodGroupMembers.Count; i++)
                {
                    if (ui.FoodGroupMembers[i] != null) targets.Add(ui.FoodGroupMembers[i]);
                }
            }
            else
            {
                targets.Add(ui.itemdata);
            }
            if (targets.Count == 0) return;

            bool allLocked = true;
            for (int i = 0; i < targets.Count; i++)
            {
                if (!IsItemInstanceLocked(targets[i]))
                {
                    allLocked = false;
                    break;
                }
            }

            var btnGo = UnityEngine.Object.Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
            btnGo.name = "AE_LockItemMenuBtn";
            btnGo.hideFlags = HideFlags.HideAndDontSave;
            btnGo.SetActive(true);
            _customLockMenuBtnGo = btnGo;

            var cloneBtn = btnGo.GetComponent<Button>();
            if (cloneBtn == null)
            {
                CleanupInjectedItemLockMenuButton();
                return;
            }
            cloneBtn.interactable = true;

            // Preserve exact vanilla button tint/hover colors unless we had to fall back to a dangerous button
            if (templateIsDangerous)
            {
                var bgImg = cloneBtn.GetComponent<Image>();
                if (bgImg != null)
                    bgImg.color = Color.white;

                var cb = cloneBtn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.0f, 0.86f, 0.58f, 1.0f);
                cb.pressedColor = new Color(0.86f, 0.65f, 0.30f, 1.0f);
                cb.selectedColor = Color.white;
                cb.colorMultiplier = 1f;
                cloneBtn.colors = cb;
            }

            string labelText = allLocked
                ? L("解锁物品", "解鎖物品", "Unlock Item")
                : L("锁定物品", "鎖定物品", "Lock Item");

            var labelComp = btnGo.GetComponentInChildren<Text>(true);
            if (labelComp != null)
            {
                labelComp.text = labelText;
                labelComp.color = allLocked
                    ? new Color(0.46f, 0.92f, 1.00f, 1.00f)
                    : new Color(1.00f, 0.76f, 0.32f, 1.00f);
            }

            bool nextLockState = !allLocked;
            BasicItemUI capturedUi = ui;
            cloneBtn.onClick = new Button.ButtonClickedEvent();
            cloneBtn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(new Action(() =>
            {
                ApplyItemLockToggleFromMenu(capturedUi, targets, nextLockState);
            })));

            // Place right before the separator row above Drop (or right before Drop) so normal actions stay grouped together
            int insertIdx = buttonList.Count;
            for (int i = 0; i < buttonList.Count; i++)
            {
                var b = buttonList[i];
                if (b == null) continue;
                var t = b.GetComponentInChildren<Text>(true);
                string txt = t != null ? (t.text ?? "") : "";
                if (txt.Contains("丢弃") || txt.Contains("丟棄") || txt.Contains("Drop"))
                {
                    insertIdx = i;
                    break;
                }
            }

            if (insertIdx > 0 && insertIdx < buttonList.Count)
            {
                var prevBtn = buttonList[insertIdx - 1];
                if (prevBtn != null)
                {
                    var prevT = prevBtn.GetComponentInChildren<Text>(true);
                    string prevTxt = prevT != null ? (prevT.text ?? "").Trim() : "";
                    if (!prevBtn.interactable || prevTxt.Length == 0 || prevTxt.Contains("---"))
                        insertIdx--;
                }
            }

            if (insertIdx < buttonList.Count)
            {
                var anchorBtn = buttonList[insertIdx];
                int targetSiblingIdx = anchorBtn != null ? anchorBtn.transform.GetSiblingIndex() : -1;
                buttonList.Insert(insertIdx, cloneBtn);
                if (targetSiblingIdx >= 0)
                    btnGo.transform.SetSiblingIndex(targetSiblingIdx);
                else
                    btnGo.transform.SetSiblingIndex(insertIdx);
            }
            else
            {
                buttonList.Add(cloneBtn);
                btnGo.transform.SetAsLastSibling();
            }
        }

        [HideFromIl2Cpp]
        private void ApplyItemLockToggleFromMenu(BasicItemUI ui, List<ItemData> targets, bool locked)
        {
            if (targets == null || targets.Count == 0) return;
            ItemData firstItem = null;
            for (int i = 0; i < targets.Count; i++)
            {
                var it = targets[i];
                if (it == null) continue;
                if (firstItem == null) firstItem = it;
                SetItemInstanceLocked(it, locked);
            }

            if (ui != null) RefreshBasicItemUILockBadge(ui);

            try
            {
                if (ui != null && ui.inventoryPanel != null)
                    ui.inventoryPanel.Refresh();
                var fsp = FoodStackPanel._instance;
                if (fsp != null && fsp.gameObject.activeInHierarchy && fsp.ownerPanel != null)
                    fsp.ownerPanel.Refresh();
            }
            catch { }

            if (ui != null) CloseVanillaItemOptionsAndButtons(ui);
            CloseQuantityPopup();
            try
            {
                var bp = ButtonsPanel._instance;
                if (bp != null) bp.ClosePanel();
            }
            catch { }
            CleanupInjectedItemLockMenuButton();

            string itemName = SafeGetItemName(firstItem, null);
            if (locked)
            {
                ShowToast(L(
                    $"已单独锁定【{itemName}】：整理背包与自动存入将跳过此物品。",
                    $"已單獨鎖定【{itemName}】：整理背包與自動存入將跳過此物品。",
                    $"Locked [{itemName}]: skipped by AutoSort and Auto-Deposit."), 2.8f);
            }
            else
            {
                ShowToast(L(
                    $"已解锁【{itemName}】：恢复参与整理与自动存入。",
                    $"已解鎖【{itemName}】：恢復參與整理與自動存入。",
                    $"Unlocked [{itemName}]: included in AutoSort and Auto-Deposit."), 2.4f);
            }
        }

        [HideFromIl2Cpp]
        private bool HasLockedItemDirectInInventory(InventoryData inv)
        {
            if (inv == null || inv.itemList == null) return false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && IsItemInstanceLocked(it)) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        public bool TryAutoSortPreservingLockedItems(InventoryData inv, out bool sortResult)
        {
            sortResult = false;
            if (_inPinnedAutoSort || inv == null || inv.itemList == null) return false;
            if (_windowInv != null && inv.Pointer == _windowInv.Pointer) return false;
            try
            {
                if (NearbyItemInventoryPanel.IsGroundPseudoInventory(inv)) return false;
            }
            catch { }

            if (!HasLockedItemDirectInInventory(inv))
                return false;

            int gridW = Mathf.Max(1, inv.inventorySizeX);
            int gridH = Mathf.Max(1, inv.inventorySizeY);
            if (gridW <= 1 && inv.inventorySize.x > 0) gridW = inv.inventorySize.x;
            if (gridH <= 1 && inv.inventorySize.y > 0) gridH = inv.inventorySize.y;

            _inPinnedAutoSort = true;
            var snapshot = new List<(ItemData Item, Vector2Int Coord, bool Rot, float Count)>(inv.itemList.Count);
            try
            {
                var pinnedItems = new List<ItemData>();
                var pinnedHeadByCoord = new Dictionary<(int x, int y), ItemData>();
                var unlockedItems = new List<ItemData>();
                var expectedCountById = new Dictionary<int, float>();
                var expectedContainerPtrs = new HashSet<IntPtr>();

                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null) continue;
                    snapshot.Add((it, it.inventoryCoordinate, it.rotateFlag, it.itemNumberFloat));
                    float prevIdCount;
                    expectedCountById.TryGetValue(it.itemId, out prevIdCount);
                    expectedCountById[it.itemId] = prevIdCount + it.itemNumberFloat;
                    if (it.inventoryData != null)
                        expectedContainerPtrs.Add(it.Pointer);

                    if (IsItemInstanceLocked(it))
                    {
                        pinnedItems.Add(it);
                        var pKey = (it.inventoryCoordinate.x, it.inventoryCoordinate.y);
                        if (!pinnedHeadByCoord.ContainsKey(pKey))
                            pinnedHeadByCoord[pKey] = it;
                    }
                }

                // 仅当未上锁物品确属同一 Food/Tool 分组同格成员且非 TryAddItemWithAutoSorting 待置入新物品时，才随锁定主物固定原位
                bool inTryAdd = IsInTryAddItemWithAutoSorting;
                IntPtr tryAddPendingPtr = CurrentTryAddPendingItemPtr;
                for (int i = 0; i < snapshot.Count; i++)
                {
                    var entry = snapshot[i];
                    var it = entry.Item;
                    if (IsItemInstanceLocked(it)) continue;
                    bool isTryAddPending = inTryAdd && tryAddPendingPtr != IntPtr.Zero && it.Pointer == tryAddPendingPtr;
                    ItemData pinnedHead;
                    if (!isTryAddPending && pinnedHeadByCoord.TryGetValue((entry.Coord.x, entry.Coord.y), out pinnedHead))
                    {
                        bool isLegitCellMate = false;
                        try
                        {
                            isLegitCellMate = InventoryData.CanGroupFood(pinnedHead, it) ||
                                              (InventoryData.IsToolGroupable(pinnedHead) &&
                                               InventoryData.IsToolGroupable(it) &&
                                               pinnedHead.itemId == it.itemId);
                        }
                        catch { isLegitCellMate = false; }

                        if (isLegitCellMate)
                            pinnedItems.Add(it);
                        else
                            unlockedItems.Add(it);
                    }
                    else
                    {
                        unlockedItems.Add(it);
                    }
                }

                if (unlockedItems.Count == 0)
                {
                    try { inv.lastSortingOverflowCount = 0; } catch { }
                    sortResult = false;
                    return true;
                }

                var expectedPinnedState = new Dictionary<IntPtr, (Vector2Int Coord, bool Rot, float Count)>(pinnedItems.Count);
                for (int i = 0; i < pinnedItems.Count; i++)
                {
                    var p = pinnedItems[i];
                    if (p != null)
                        expectedPinnedState[p.Pointer] = (p.inventoryCoordinate, p.rotateFlag, p.itemNumberFloat);
                }

                var im = ItemManager.instance;
                Vector2Int GetItemBaseSize(ItemData it)
                {
                    ItemAttr attr = im != null ? im.GetItemAttrById(it.itemId) : null;
                    Vector2Int sz = attr != null ? attr.itemSize : new Vector2Int(1, 1);
                    if (sz.x < 1) sz.x = 1;
                    if (sz.y < 1) sz.y = 1;
                    return sz;
                }

                // Clear and re-register ONLY pinned items first so inv.occupyAry marks all locked footprints accurately
                inv.itemList.Clear();
                for (int i = 0; i < pinnedItems.Count; i++)
                {
                    inv.itemList.Add(pinnedItems[i]);
                }
                inv.SetOccupyDataDirty();
                inv.RefreshOccupyData();

                // Merge stackable unlocked items without touching locked items
                if (!inv.disableStack)
                {
                    for (int i = 0; i < unlockedItems.Count; i++)
                    {
                        var a = unlockedItems[i];
                        if (a == null || a.itemNumberFloat <= 0.0001f || a.inventoryData != null) continue;
                        ItemAttr attrA = im != null ? im.GetItemAttrById(a.itemId) : null;
                        int maxStack = (attrA != null && attrA.stackNumber > 1 && inv.IsStackAllowed(attrA)) ? attrA.stackNumber : 1;
                        if (maxStack <= 1) continue;
                        if (a.itemNumberFloat >= maxStack - 0.0001f) continue;

                        for (int j = unlockedItems.Count - 1; j > i; j--)
                        {
                            var b = unlockedItems[j];
                            if (b == null || b.itemNumberFloat <= 0.0001f || b.inventoryData != null) continue;
                            if (a.itemId != b.itemId) continue;
                            bool canMerge = false;
                            try { canMerge = InventoryData.CanMergeStack(a, b); } catch { canMerge = false; }
                            if (!canMerge) continue;

                            float space = maxStack - a.itemNumberFloat;
                            if (space <= 0.0001f) break;
                            float move = Mathf.Min(space, b.itemNumberFloat);
                            a.itemNumberFloat += move;
                            b.itemNumberFloat -= move;
                            if (b.itemNumberFloat <= 0.0001f)
                                unlockedItems.RemoveAt(j);
                        }
                    }
                }

                // Sort unlocked items: largest area first so big guns find gaps cleanly, then type/id/count
                unlockedItems.Sort((a, b) =>
                {
                    if (ReferenceEquals(a, b)) return 0;
                    if (a == null) return 1;
                    if (b == null) return -1;
                    Vector2Int sa = GetItemBaseSize(a);
                    Vector2Int sb = GetItemBaseSize(b);
                    int areaCmp = (sb.x * sb.y).CompareTo(sa.x * sa.y);
                    if (areaCmp != 0) return areaCmp;

                    ItemAttr aa = im != null ? im.GetItemAttrById(a.itemId) : null;
                    ItemAttr ab = im != null ? im.GetItemAttrById(b.itemId) : null;
                    int typeA = aa != null ? (int)aa.itemType : 99;
                    int typeB = ab != null ? (int)ab.itemType : 99;
                    int typeCmp = typeA.CompareTo(typeB);
                    if (typeCmp != 0) return typeCmp;

                    int idCmp = a.itemId.CompareTo(b.itemId);
                    if (idCmp != 0) return idCmp;

                    return b.itemNumberFloat.CompareTo(a.itemNumberFloat);
                });

                bool allowFoodGroup = false;
                try { allowFoodGroup = inv.IsFoodGroupEnabled(); } catch { allowFoodGroup = false; }

                bool allFit = true;
                for (int i = 0; i < unlockedItems.Count; i++)
                {
                    var u = unlockedItems[i];
                    if (u == null || u.itemNumberFloat <= 0.0001f) continue;

                    // Join an existing unlocked food/tool group cell if possible
                    bool placed = false;
                    if (allowFoodGroup && u.inventoryData == null)
                    {
                        try
                        {
                            bool groupable = InventoryData.IsFoodGroupable(u) || InventoryData.IsToolGroupable(u);
                            if (groupable)
                            {
                                var head = inv.FindJoinableFoodGroupHead(u);
                                if (head != null && !IsItemInstanceLocked(head))
                                {
                                    placed = inv.AddItemSharingCell(u, head);
                                }
                            }
                        }
                        catch { placed = false; }
                    }

                    if (!placed)
                    {
                        Vector2Int baseSz = GetItemBaseSize(u);
                        bool origRot = u.rotateFlag;
                        bool trySecondRot = (baseSz.x != baseSz.y);

                        for (int pass = 0; pass < (trySecondRot ? 2 : 1) && !placed; pass++)
                        {
                            bool rot = (pass == 0) ? origRot : !origRot;
                            int w = rot ? baseSz.y : baseSz.x;
                            int h = rot ? baseSz.x : baseSz.y;

                            for (int y = 0; y <= gridH - h && !placed; y++)
                            {
                                for (int x = 0; x <= gridW - w && !placed; x++)
                                {
                                    var coord = new Vector2Int(x, y);
                                    try
                                    {
                                        if (inv.destroyZoneStartRow > 0 && inv.TouchesDestroyZone(coord, baseSz, rot))
                                            continue;
                                        if (!inv.IsOccupied(coord, baseSz, rot))
                                        {
                                            u.inventoryCoordinate = coord;
                                            u.rotateFlag = rot;
                                            inv.itemList.Add(u);
                                            inv.SetOccupyDataDirty();
                                            inv.RefreshOccupyData();
                                            placed = true;
                                        }
                                    }
                                    catch { }
                                }
                            }
                        }
                    }

                    if (!placed)
                    {
                        allFit = false;
                        break;
                    }
                }

                if (allFit)
                {
                    bool conserved = true;
                    var actualByPtr = new Dictionary<IntPtr, ItemData>(inv.itemList.Count);
                    var actualCountById = new Dictionary<int, float>();
                    for (int i = 0; i < inv.itemList.Count; i++)
                    {
                        var it = inv.itemList[i];
                        if (it == null) continue;
                        actualByPtr[it.Pointer] = it;
                        float prevAct;
                        actualCountById.TryGetValue(it.itemId, out prevAct);
                        actualCountById[it.itemId] = prevAct + it.itemNumberFloat;
                    }

                    foreach (var kv in expectedPinnedState)
                    {
                        ItemData pinIt;
                        if (!actualByPtr.TryGetValue(kv.Key, out pinIt) ||
                            pinIt.inventoryCoordinate != kv.Value.Coord ||
                            pinIt.rotateFlag != kv.Value.Rot ||
                            Mathf.Abs(pinIt.itemNumberFloat - kv.Value.Count) > 0.01f)
                        {
                            conserved = false;
                            break;
                        }
                    }

                    if (conserved)
                    {
                        foreach (var cPtr in expectedContainerPtrs)
                        {
                            if (!actualByPtr.ContainsKey(cPtr))
                            {
                                conserved = false;
                                break;
                            }
                        }
                    }

                    if (conserved)
                    {
                        foreach (var kv in expectedCountById)
                        {
                            float act = 0f;
                            actualCountById.TryGetValue(kv.Key, out act);
                            if (Mathf.Abs(act - kv.Value) > 0.01f)
                            {
                                conserved = false;
                                break;
                            }
                        }
                    }

                    if (conserved)
                    {
                        foreach (var kv in actualCountById)
                        {
                            float exp = 0f;
                            expectedCountById.TryGetValue(kv.Key, out exp);
                            if (Mathf.Abs(kv.Value - exp) > 0.01f)
                            {
                                conserved = false;
                                break;
                            }
                        }
                    }

                    if (!conserved)
                    {
                        AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 锁定保留整理守恒校验未通过，已自动回滚原布局！");
                        allFit = false;
                    }
                }

                if (!allFit)
                {
                    // Atomic rollback so locked items never cause any item loss or overflow drop
                    inv.itemList.Clear();
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        var s = snapshot[i];
                        if (s.Item == null) continue;
                        s.Item.inventoryCoordinate = s.Coord;
                        s.Item.rotateFlag = s.Rot;
                        s.Item.itemNumberFloat = s.Count;
                        inv.itemList.Add(s.Item);
                    }
                    inv.SetOccupyDataDirty();
                    inv.RefreshOccupyData();
                    inv.RefreshTotalItemWeight();
                    if (inTryAdd)
                    {
                        try { inv.lastSortingOverflowCount = 1; } catch { }
                        sortResult = true;
                    }
                    else
                    {
                        try { inv.lastSortingOverflowCount = 0; } catch { }
                        inv.NotifyDataChanged(true, null, false);
                        ShowToast(L(
                            "锁定物品占住了关键格位，剩余空隙不足以重新排布所有装备，已安全保持原位！",
                            "鎖定物品佔住了關鍵格位，剩餘空隙不足以重新排布所有裝備，已安全保持原位！",
                            "Locked items fragment the grid too much to re-pack all gear — layout left unchanged!"), 3.0f);
                        sortResult = false;
                    }
                    return true;
                }

                try { inv.lastSortingOverflowCount = 0; } catch { }
                inv.SetOccupyDataDirty();
                inv.RefreshOccupyData();
                inv.RefreshTotalItemWeight();
                if (!inTryAdd)
                {
                    inv.NotifyDataChanged(true, null, false);
                    try { GameController.instance?.RefreshInventoryPanels(); } catch { }
                }
                sortResult = false;
                return true;
            }
            catch (Exception ex)
            {
                AETerminalPlugin.LogSource?.LogWarning("[SmartTerminal] 锁定保留整理回滚: " + ex.Message);
                bool rollbackTryAdd = IsInTryAddItemWithAutoSorting;
                try
                {
                    inv.itemList.Clear();
                    for (int i = 0; i < snapshot.Count; i++)
                    {
                        var s = snapshot[i];
                        if (s.Item == null) continue;
                        s.Item.inventoryCoordinate = s.Coord;
                        s.Item.rotateFlag = s.Rot;
                        s.Item.itemNumberFloat = s.Count;
                        inv.itemList.Add(s.Item);
                    }
                    inv.SetOccupyDataDirty();
                    inv.RefreshOccupyData();
                    inv.RefreshTotalItemWeight();
                    if (!rollbackTryAdd)
                        inv.NotifyDataChanged(true, null, false);
                }
                catch { }
                try { inv.lastSortingOverflowCount = rollbackTryAdd ? 1 : 0; } catch { }
                sortResult = rollbackTryAdd;
                return true;
            }
            finally
            {
                _inPinnedAutoSort = false;
            }
        }
    }
}
