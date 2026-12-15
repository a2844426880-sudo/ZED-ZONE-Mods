using System;
using System.Collections.Generic;
using System.Reflection;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedIndustry
{
    /// <summary>
    /// 手持地质矿脉雷达重做系统：10×6 专属地质岩芯样本舱 + 1:1 原版 M 键视野实时分块矿脉勘探地图。
    /// 严守零 GUI.DrawTexture、零 new RectOffset、零懒加载 .instance 静态规范与零被裁剪 Unity API。
    /// </summary>
    internal static class IndustryOreMapSystem
    {
        internal const string SAMPLE_BAY_INV_ID = "ZIND_RADAR_SAMPLE_BAY";
        internal const int SAMPLE_BAY_W = 10;
        internal const int SAMPLE_BAY_H = 9;

        internal static bool OreMapModeActive { get; private set; }

        private sealed class OreKindSpec
        {
            public string Key;
            public string ShortZh;
            public string ShortEn;
            public string NameZh;
            public string NameEn;
            public Color Tint;
        }

        private sealed class LoadedChunkSample
        {
            public string ChunkKey;
            public int ChunkX;
            public int ChunkY;
            public int TubeCount;
            public ChunkDepositRecord LiveDeposit;
            public IndustryWorldGen.CoreSampleParsedInfo FallbackInfo;

            public bool IsLive => LiveDeposit != null;
            public int Remaining => LiveDeposit != null ? LiveDeposit.RemainingReserves : FallbackInfo.SnapshotRem;
            public int Total => LiveDeposit != null ? Mathf.Max(1, LiveDeposit.TotalReserves) : Mathf.Max(1, FallbackInfo.SnapshotTotal);
            public float Ratio => Mathf.Clamp01((float)Remaining / Mathf.Max(1, Total));
        }

        private sealed class ChunkRigStats
        {
            public int ExcavatorsTotal;
            public int ExcavatorsRunning;
            public int DrillsTotal;
            public int DrillsRunning;
        }

        private static readonly OreKindSpec[] OreFilterSpecs =
        {
            new OreKindSpec { Key = "all", ShortZh = "全部", ShortEn = "All", NameZh = "全部矿脉", NameEn = "All Veins", Tint = new Color(0.95f, 0.70f, 0.25f, 1f) },
            new OreKindSpec { Key = "iron", ShortZh = "铁", ShortEn = "Fe", NameZh = "铁矿石", NameEn = "Iron Ore", Tint = new Color(0.84f, 0.45f, 0.30f, 1f) },
            new OreKindSpec { Key = "copper", ShortZh = "铜", ShortEn = "Cu", NameZh = "铜矿石", NameEn = "Copper Ore", Tint = new Color(0.94f, 0.56f, 0.22f, 1f) },
            new OreKindSpec { Key = "bauxite", ShortZh = "铝", ShortEn = "Al", NameZh = "铝土矿", NameEn = "Bauxite", Tint = new Color(0.82f, 0.34f, 0.24f, 1f) },
            new OreKindSpec { Key = "lead_zinc", ShortZh = "铅锌", ShortEn = "Pb", NameZh = "铅锌矿", NameEn = "Lead-Zinc", Tint = new Color(0.46f, 0.66f, 0.90f, 1f) },
            new OreKindSpec { Key = "quartz", ShortZh = "石英", ShortEn = "Si", NameZh = "石英砂", NameEn = "Quartz", Tint = new Color(0.76f, 0.90f, 0.96f, 1f) },
            new OreKindSpec { Key = "salt_sulfur", ShortZh = "盐/硫", ShortEn = "S/Na", NameZh = "盐/硫磺", NameEn = "Salt/Sulfur", Tint = new Color(0.90f, 0.84f, 0.36f, 1f) },
            new OreKindSpec { Key = "titanium", ShortZh = "钛", ShortEn = "Ti", NameZh = "钛铁矿", NameEn = "Titanium", Tint = new Color(0.72f, 0.50f, 0.94f, 1f) },
            new OreKindSpec { Key = "tungsten", ShortZh = "钨", ShortEn = "W", NameZh = "钨铬矿", NameEn = "Tungsten", Tint = new Color(0.36f, 0.80f, 0.74f, 1f) },
            new OreKindSpec { Key = "uranium", ShortZh = "铀", ShortEn = "U", NameZh = "沥青铀", NameEn = "Uranium", Tint = new Color(0.36f, 0.96f, 0.42f, 1f) },
        };

        private static readonly HashSet<IntPtr> _sampleBayPtrs = new HashSet<IntPtr>();
        private static readonly List<Rect> _overlayGuiRects = new List<Rect>(8);
        private static readonly Vector3[] _worldCornersScratch = new Vector3[4];

        private static readonly Dictionary<string, LoadedChunkSample> _sampleByKey = new Dictionary<string, LoadedChunkSample>(StringComparer.Ordinal);
        private static readonly Dictionary<long, LoadedChunkSample> _sampleByCoord = new Dictionary<long, LoadedChunkSample>();
        private static readonly Dictionary<long, ChunkRigStats> _rigStatsByCoord = new Dictionary<long, ChunkRigStats>();
        private static int _cachedTotalTubes;
        private static int _cachedBlankTubes;
        private static int _cachedOtherMapTubes;

        private static ItemData _activeRadarItem;
        private static ItemData _openBayRadarItem;
        private static float _openedBayAtTime;
        private static float _enteredOreMapAtTime;
        private static float _lastToastAt = -10f;

        private static BasicItemUI _activeMenuItemUI;
        private static GameObject _injectedOpenMapBtnGo;
        private static GameObject _injectedOpenBayBtnGo;

        private static bool _hasLockedSelection;
        private static int _lockedChunkX;
        private static int _lockedChunkY;
        private static bool _hasLastHoverChunk;
        private static int _lastHoverChunkX;
        private static int _lastHoverChunkY;
        private static string _filterOreKey = "all";

        private static bool _stylesReady;
        private static Font _uiFont;
        private static GUIStyle _stPanel;
        private static GUIStyle _stCard;
        private static GUIStyle _stHeader;
        private static GUIStyle _stBorder;
        private static GUIStyle _stAmber;
        private static GUIStyle _stBarBg;
        private static GUIStyle _stBarGreen;
        private static GUIStyle _stBarYellow;
        private static GUIStyle _stBarRed;
        private static GUIStyle _stBtn;
        private static GUIStyle _stBtnPrimary;
        private static GUIStyle _stTitle;
        private static GUIStyle _stLabel;
        private static GUIStyle _stLabelSingle;
        private static GUIStyle _stMuted;
        private static GUIStyle _stMutedSingle;
        private static GUIStyle _stGoodSingle;
        private static GUIStyle _stWarnSingle;
        private static GUIStyle _stBadSingle;
        private static GUIStyle _stChunkCenterTag;

        private static readonly Dictionary<uint, GUIStyle> _solidStyleCache = new Dictionary<uint, GUIStyle>();
        private static readonly Dictionary<IntPtr, Texture2D> _croppedSpriteTexCache = new Dictionary<IntPtr, Texture2D>();
        private static readonly Dictionary<IntPtr, GUIStyle> _iconStyleCache = new Dictionary<IntPtr, GUIStyle>();
        private static readonly Dictionary<IntPtr, Texture2D> _iconTexBySpritePtr = new Dictionary<IntPtr, Texture2D>();

        internal static void ResetSession()
        {
            OreMapModeActive = false;
            _activeRadarItem = null;
            _openBayRadarItem = null;
            _activeMenuItemUI = null;
            CleanupInjectedMenuButtons();
            _sampleBayPtrs.Clear();
            _sampleByKey.Clear();
            _sampleByCoord.Clear();
            _rigStatsByCoord.Clear();
            _overlayGuiRects.Clear();
            _hasLockedSelection = false;
            _hasLastHoverChunk = false;
            _filterOreKey = "all";
        }

        internal static bool IsRadarItem(ItemData item)
        {
            if (item == null) return false;
            int radarId = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_ORE_PROSPECTOR);
            return radarId >= 0 && item.itemId == radarId;
        }

        internal static bool IsRadarItemId(int itemId)
        {
            int radarId = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_ORE_PROSPECTOR);
            return radarId >= 0 && itemId == radarId;
        }

        internal static bool IsCoreSampleItem(ItemData item)
        {
            return item != null && IsCoreSampleItemId(item.itemId);
        }

        internal static bool IsCoreSampleItemId(int itemId)
        {
            int csId = IndustryCatalog.IdOf(IndustryCatalog.G_PART_CORE_SAMPLE);
            return csId >= 0 && itemId == csId;
        }

        internal static bool IsRadarSampleBay(InventoryData inv)
        {
            if (inv == null) return false;
            if (_sampleBayPtrs.Contains(inv.Pointer)) return true;
            try
            {
                if (string.Equals(inv.inventoryId, SAMPLE_BAY_INV_ID, StringComparison.Ordinal))
                {
                    if (inv.Pointer != IntPtr.Zero) _sampleBayPtrs.Add(inv.Pointer);
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal static bool IsScreenPointOverOverlay(Vector2 mousePos)
        {
            if (_overlayGuiRects.Count == 0) return false;
            Vector2 pt = new Vector2(mousePos.x, Screen.height - mousePos.y);
            for (int i = 0; i < _overlayGuiRects.Count; i++)
            {
                if (_overlayGuiRects[i].Contains(pt)) return true;
            }
            return false;
        }

        internal static void ShowSampleOnlyRejectedToast()
        {
            float now = Time.unscaledTime;
            if (now - _lastToastAt < 1.2f) return;
            _lastToastAt = now;
            ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                "【雷达样本舱】仅限放入【地质岩芯样本管】！",
                "[Radar Sample Bay] Only Geological Core Sample Tubes may be stored here!"), false);
        }

        internal static InventoryData EnsureRadarSampleBay(ItemData radarItem)
        {
            if (!IsRadarItem(radarItem)) return null;
            var inv = radarItem.inventoryData;
            if (inv == null || inv.itemList == null)
            {
                inv = new InventoryData();
                inv.inventorySizeX = SAMPLE_BAY_W;
                inv.inventorySizeY = SAMPLE_BAY_H;
                inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                inv.isPlayerInventory = false;
                inv.canHoldLiqiud = false;
                inv.disableStack = true;
                inv.isLocked = false;
                inv.inspected = true;
                radarItem.inventoryData = inv;
            }
            else if (inv.inventorySizeX != SAMPLE_BAY_W || inv.inventorySizeY != SAMPLE_BAY_H)
            {
                inv.inventorySizeX = Math.Max(SAMPLE_BAY_W, inv.inventorySizeX);
                inv.inventorySizeY = Math.Max(SAMPLE_BAY_H, inv.inventorySizeY);
                try { inv.SetOccupyDataDirty(); } catch { }
            }

            inv.inventoryId = SAMPLE_BAY_INV_ID;
            inv.isPlayerInventory = false;
            inv.canHoldLiqiud = false;
            inv.disableStack = true;
            inv.isLocked = false;
            inv.inspected = true;
            inv.inventoryTitleName = BuildSampleBayTitle(radarItem);
            try { inv.EnsureOccupyData(); } catch { }
            IndustryCatalog.EnsureInventoryModItemsNoOverlap(inv, GameController.instance?.playerCharacter);
            if (inv.Pointer != IntPtr.Zero) _sampleBayPtrs.Add(inv.Pointer);
            return inv;
        }

        private static string BuildSampleBayTitle(ItemData radarItem)
        {
            int count = CountValidOrTotalTubes(radarItem, out _);
            return IndustryL10n.L(
                $"雷达样本舱（仅限岩芯样本管 · {count} 根）",
                $"Radar Sample Bay (Core Tubes Only · {count})");
        }

        internal static int CountValidOrTotalTubes(ItemData radarItem, out int validChunks)
        {
            validChunks = 0;
            if (!IsRadarItem(radarItem) || radarItem.inventoryData?.itemList == null) return 0;
            int total = 0;
            var seenCoords = new HashSet<long>();
            string curMap = IndustryWorldGen.GetCurrentMapId();
            var list = radarItem.inventoryData.itemList;
            for (int i = 0; i < list.Count; i++)
            {
                var it = list[i];
                if (!IsCoreSampleItem(it)) continue;
                total++;
                try
                {
                    string raw = it.GetProperty("zind_cs_info");
                    if (IndustryWorldGen.TryParseCoreSamplePayload(raw, out var info) &&
                        IsMapCompatible(info.MapId, curMap))
                    {
                        seenCoords.Add(PackCoord(info.ChunkX, info.ChunkY));
                    }
                }
                catch { }
            }
            validChunks = seenCoords.Count;
            return total;
        }

        internal static void AppendRadarItemDetail(ItemData radarItem, ref string result)
        {
            if (!IsRadarItem(radarItem)) return;
            try
            {
                int total = CountValidOrTotalTubes(radarItem, out int chunks);
                string extra = "\n\n" +
                               IndustryL10n.L("[雷达专属样本舱]", "[Radar Sample Bay]") + "\n" +
                               IndustryL10n.L(
                                   $"容积：10×9 格（已装 {total} 根 1×3 岩芯样本管 / 覆盖当前地图 {chunks} 个区块）",
                                   $"Capacity: 10x9 ({total} Core Tubes / {chunks} chunks on this map)") + "\n" +
                               IndustryL10n.L(
                                   "操作：左键点选打开【矿脉地图】或【样本舱】；支持双击及拖入底部快捷栏按数字键使用。",
                                   "Use: Left-click for [Open Ore Map] / [Open Sample Bay]; supports double-click & hotbar.");
                result = (result ?? "").TrimEnd() + extra;
            }
            catch { }
        }

        private static bool IsMapCompatible(string sampleMapId, string currentMapId)
        {
            if (string.IsNullOrEmpty(sampleMapId) || string.Equals(sampleMapId, "xy", StringComparison.OrdinalIgnoreCase))
                return true;
            string cur = string.IsNullOrEmpty(currentMapId) ? "main" : currentMapId;
            return string.Equals(sampleMapId, cur, StringComparison.OrdinalIgnoreCase);
        }

        private static long PackCoord(int cx, int cy)
        {
            return ((long)cx << 32) ^ (uint)cy;
        }

        internal static void NotifyBeforeShowItemOptions(BasicItemUI ui)
        {
            _activeMenuItemUI = ui;
        }

        internal static void NotifyShowItemOptionsFinished()
        {
            // Retained through ButtonsPanel.ShowButtons / ClosePanel lifecycle.
        }

        internal static void CleanupInjectedMenuButtons()
        {
            DestroyButtonObj(ref _injectedOpenMapBtnGo);
            DestroyButtonObj(ref _injectedOpenBayBtnGo);
        }

        private static void DestroyButtonObj(ref GameObject go)
        {
            if (go == null) return;
            try
            {
                go.SetActive(false);
                go.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(go);
            }
            catch { }
            go = null;
        }

        internal static void OnBeforeButtonsPanelShowButtons(Il2CppSystem.Collections.Generic.List<Button> buttonList)
        {
            CleanupInjectedMenuButtons();
            if (_activeMenuItemUI == null || !IsRadarItem(_activeMenuItemUI.itemdata)) return;
            if (buttonList == null || buttonList.Count == 0) return;

            var radarItem = _activeMenuItemUI.itemdata;
            EnsureRadarSampleBay(radarItem);

            // Find clean button template (avoid Drop tint if another action exists)
            Button templateBtn = null;
            bool templateIsDangerous = false;
            for (int i = 0; i < buttonList.Count; i++)
            {
                var b = buttonList[i];
                if (b == null || !b.interactable) continue;
                var t = b.GetComponentInChildren<Text>(true);
                string txt = t != null ? (t.text ?? "").Trim() : "";
                if (txt.Length == 0 || txt.Contains("---") || txt.Contains("丢弃") || txt.Contains("丟棄") ||
                    txt.Contains("Drop") || txt.Contains("拆") || txt.Contains("Disassemble"))
                {
                    continue;
                }
                templateBtn = b;
                break;
            }
            if (templateBtn == null)
            {
                templateBtn = buttonList[0];
                templateIsDangerous = true;
            }
            if (templateBtn == null) return;

            int tubeCount = CountValidOrTotalTubes(radarItem, out _);
            string mapLabel = IndustryL10n.L("打开矿脉地图", "Open Ore Map");
            string bayLabel = tubeCount > 0
                ? IndustryL10n.L($"打开样本舱 ({tubeCount})", $"Sample Bay ({tubeCount})")
                : IndustryL10n.L("打开样本舱 (空)", "Sample Bay (Empty)");

            Button openMapBtn = CloneMenuButton(
                templateBtn, "ZIND_RadarOpenMapBtn", mapLabel,
                new Color(1.00f, 0.78f, 0.30f, 1.00f), templateIsDangerous,
                () => OpenOreMapForRadar(radarItem),
                out _injectedOpenMapBtnGo);

            Button openBayBtn = CloneMenuButton(
                templateBtn, "ZIND_RadarOpenBayBtn", bayLabel,
                new Color(0.46f, 0.92f, 1.00f, 1.00f), templateIsDangerous,
                () => OpenSampleBayForRadar(radarItem),
                out _injectedOpenBayBtnGo);

            // Insert at index 0 & 1 before ButtonsPanel.ShowButtons lays out sizes & parents
            if (openBayBtn != null) buttonList.Insert(0, openBayBtn);
            if (openMapBtn != null) buttonList.Insert(0, openMapBtn);
        }

        private static Button CloneMenuButton(
            Button templateBtn, string objName, string text, Color textColor,
            bool resetDangerousTint, Action onClick, out GameObject outGo)
        {
            outGo = null;
            try
            {
                var btnGo = UnityEngine.Object.Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
                btnGo.name = objName;
                btnGo.hideFlags = HideFlags.HideAndDontSave;
                btnGo.SetActive(true);
                var btn = btnGo.GetComponent<Button>();
                if (btn == null)
                {
                    UnityEngine.Object.Destroy(btnGo);
                    return null;
                }
                btn.interactable = true;

                if (resetDangerousTint)
                {
                    var bgImg = btn.GetComponent<Image>();
                    if (bgImg != null) bgImg.color = Color.white;
                    var cb = btn.colors;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.0f, 0.86f, 0.58f, 1.0f);
                    cb.pressedColor = new Color(0.86f, 0.65f, 0.30f, 1.0f);
                    cb.selectedColor = Color.white;
                    cb.colorMultiplier = 1f;
                    btn.colors = cb;
                }

                var label = btnGo.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = text;
                    label.color = textColor;
                }

                btn.onClick = new Button.ButtonClickedEvent();
                btn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(onClick));
                outGo = btnGo;
                return btn;
            }
            catch
            {
                return null;
            }
        }

        internal static void OnButtonsPanelClosing()
        {
            CleanupInjectedMenuButtons();
            _activeMenuItemUI = null;
        }

        internal static bool HandleDoubleClickItem(BasicItemUI ui)
        {
            if (ui == null || !IsRadarItem(ui.itemdata)) return false;
            OpenOreMapForRadar(ui.itemdata);
            return true;
        }

        internal static bool HandleShortcutTriggered(ShortcutData sc)
        {
            if (sc == null) return false;
            if (!IsRadarItemId(sc.id) && !IsRadarItem(sc.itemData)) return false;

            var player = GameController.instance?.playerCharacter;
            if (player == null) return true;

            ItemData targetRadar = null;
            if (IsRadarItem(sc.itemData) && IsItemCarriedByPlayer(player, sc.itemData))
                targetRadar = sc.itemData;
            else
                targetRadar = FindBestCarriedRadar(player);

            if (targetRadar == null)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "背包中未携带【手持地质矿脉雷达】！",
                    "You are not carrying a Handheld Mineral Prospector!"), false);
                return true;
            }

            if (OreMapModeActive && IsMapPanelCurrentlyOpen(out _))
            {
                if (_activeRadarItem == null || _activeRadarItem.Pointer == targetRadar.Pointer)
                {
                    ClosePdaPanelSafe();
                    return true;
                }
            }

            OpenOreMapForRadar(targetRadar);
            return true;
        }

        internal static void ToggleOreMapFromHotkey(HumanCharacterController player)
        {
            if (OreMapModeActive && IsMapPanelCurrentlyOpen(out _))
            {
                ClosePdaPanelSafe();
                return;
            }
            OpenOreMapFromDirectTrigger(player);
        }

        internal static void OpenOreMapFromDirectTrigger(HumanCharacterController player)
        {
            if (player == null) player = GameController.instance?.playerCharacter;
            if (player == null) return;

            var radar = FindBestCarriedRadar(player);
            if (radar == null)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "请先制作或领取并携带【手持地质矿脉雷达】！",
                    "Craft or obtain and carry a [Handheld Mineral Prospector] first!"), false);
                return;
            }
            OpenOreMapForRadar(radar);
        }

        internal static ItemData FindBestCarriedRadar(HumanCharacterController player)
        {
            if (player?.characterData?.inventoryData == null) return null;
            if (_activeRadarItem != null && IsRadarItem(_activeRadarItem) && IsItemCarriedByPlayer(player, _activeRadarItem))
                return _activeRadarItem;

            var carried = new List<ItemData>(4);
            try
            {
                var all = player.characterData.inventoryData.GetAllItemsIncludeBackpack();
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var it = all[i];
                        if (IsRadarItem(it)) carried.Add(it);
                    }
                }
            }
            catch { }

            if (carried.Count == 0)
            {
                try
                {
                    var list = player.characterData.inventoryData.itemList;
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (IsRadarItem(list[i])) carried.Add(list[i]);
                        }
                    }
                }
                catch { }
            }

            if (carried.Count == 0) return null;

            ItemData best = carried[0];
            int bestScore = -1;
            for (int i = 0; i < carried.Count; i++)
            {
                CountValidOrTotalTubes(carried[i], out int validChunks);
                int total = CountValidOrTotalTubes(carried[i], out _);
                int score = validChunks * 100 + total;
                if (score > bestScore)
                {
                    bestScore = score;
                    best = carried[i];
                }
            }
            return best;
        }

        private static bool IsItemCarriedByPlayer(HumanCharacterController player, ItemData target)
        {
            if (player?.characterData?.inventoryData == null || target == null) return false;
            try
            {
                var all = player.characterData.inventoryData.GetAllItemsIncludeBackpack();
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (all[i] != null && all[i].Pointer == target.Pointer) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal static void OpenSampleBayForRadar(ItemData radarItem)
        {
            if (!IsRadarItem(radarItem)) return;
            CloseMenusAndModalsBeforeBay();
            if (OreMapModeActive || IsPdaPanelOpen()) ClosePdaPanelSafe();

            var bayInv = EnsureRadarSampleBay(radarItem);
            if (bayInv == null) return;

            _openBayRadarItem = radarItem;
            _openedBayAtTime = Time.unscaledTime;

            var list = new Il2CppSystem.Collections.Generic.List<InventoryData>();
            list.Add(bayInv);

            try { PlayerPanel.instance?.OpenPanel(); } catch { }
            try { MultipleInventoryPanel.instance?.OpenPanel(list, null); } catch { }
            AttachFillPickerTriggerToBayPanel(bayInv);

            int cnt = CountValidOrTotalTubes(radarItem, out _);
            if (cnt == 0)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "已打开雷达样本舱 (10×9)：放入【地质岩芯样本管】后点下方【打开矿脉地图】即可实时查看区块矿产！",
                    "Opened Radar Sample Bay (10x9): insert Geological Core Tubes, then click [Open Ore Map]!"), false);
            }
        }

        private static void AttachFillPickerTriggerToBayPanel(InventoryData bayInv)
        {
            if (bayInv == null) return;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.inventoryPanels == null) return;
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp == null || cp.inventoryData == null || cp.inventoryData.Pointer != bayInv.Pointer)
                        continue;
                    var existing = cp.GetComponentInChildren<InventoryFillPickerTrigger>(true);
                    if (existing == null)
                    {
                        GameObject hostGo = cp.cellGrid != null ? cp.cellGrid.gameObject : cp.gameObject;
                        existing = hostGo.AddComponent<InventoryFillPickerTrigger>();
                    }
                    if (existing != null)
                    {
                        existing.panel = cp;
                        existing.enabled = true;
                    }
                }
            }
            catch { }
        }

        internal static void OpenOreMapForRadar(ItemData radarItem)
        {
            if (!IsRadarItem(radarItem)) return;
            EnsureRadarSampleBay(radarItem);
            _activeRadarItem = radarItem;
            _openBayRadarItem = null;
            _hasLockedSelection = false;
            _hasLastHoverChunk = false;

            CloseMenusAndModalsBeforeMap();

            var pda = GetOrCreatePdaPanelSafe();
            if (pda == null)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "无法初始化原版 PDA 地图面板，请先按 [M] 打开一次地图。",
                    "Could not open vanilla PDA map panel. Try pressing [M] once."), false);
                return;
            }

            OreMapModeActive = true;
            _enteredOreMapAtTime = Time.unscaledTime;

            string mapPanelName = ResolveMapPanelName(pda);
            try { pda.OpenPanel(mapPanelName); } catch { }

            if (!IsMapPanelCurrentlyOpen(out _))
            {
                PDANavigateUI mapNav = FindMapNavigateUI(pda);
                if (mapNav != null)
                {
                    try { pda.OpenNavigatePanel(mapNav); } catch { }
                }
                else if (!string.Equals(mapPanelName, "Map", StringComparison.Ordinal))
                {
                    try { pda.OpenPanel("Map"); } catch { }
                }
            }

            // Ensure an initial useful selection so the intel card immediately shows helpful data
            var player = GameController.instance?.playerCharacter;
            if (player != null && TryGetChunkCoordFromWorld(player.transform.position, out int pcx, out int pcy))
            {
                _lastHoverChunkX = pcx;
                _lastHoverChunkY = pcy;
                _hasLastHoverChunk = true;
            }
        }

        private static PDAPanel GetOrCreatePdaPanelSafe()
        {
            var pda = PDAPanel._instance;
            if (pda != null) return pda;
            try
            {
                var prop = typeof(PDAPanel).GetProperty("instance", BindingFlags.Public | BindingFlags.Static);
                if (prop != null) pda = prop.GetValue(null) as PDAPanel;
            }
            catch { }
            return pda;
        }

        private static PDANavigateUI FindMapNavigateUI(PDAPanel pda)
        {
            if (pda == null || pda.navigateUIAry == null) return null;
            for (int i = 0; i < pda.navigateUIAry.Length; i++)
            {
                var nav = pda.navigateUIAry[i];
                if (nav != null && !string.IsNullOrEmpty(nav.panelName) &&
                    nav.panelName.IndexOf("map", StringComparison.OrdinalIgnoreCase) >= 0)
                    return nav;
            }
            return null;
        }

        private static string ResolveMapPanelName(PDAPanel pda)
        {
            var nav = FindMapNavigateUI(pda);
            if (nav != null && !string.IsNullOrEmpty(nav.panelName)) return nav.panelName;
            return "MapPanel";
        }

        internal static void OnBeforePdaClosePanel()
        {
            OreMapModeActive = false;
            _hasLockedSelection = false;
            _overlayGuiRects.Clear();
        }

        private static bool IsPdaPanelOpen()
        {
            var pda = PDAPanel._instance;
            return pda != null && pda.gameObject != null && pda.gameObject.activeInHierarchy;
        }

        private static bool IsMapPanelCurrentlyOpen(out MapPanel mp)
        {
            mp = null;
            var pda = PDAPanel._instance;
            if (pda == null || pda.gameObject == null || !pda.gameObject.activeInHierarchy) return false;
            mp = pda.pdaContentPanel != null ? pda.pdaContentPanel.TryCast<MapPanel>() : null;
            if (mp == null || mp.gameObject == null || !mp.gameObject.activeInHierarchy || mp.mapParent == null)
                return false;
            return true;
        }

        private static void ClosePdaPanelSafe()
        {
            OreMapModeActive = false;
            _hasLockedSelection = false;
            _overlayGuiRects.Clear();
            try
            {
                var pda = PDAPanel._instance;
                if (pda != null && pda.gameObject != null && pda.gameObject.activeInHierarchy)
                    pda.ClosePanel();
            }
            catch { }
        }

        private static void CloseMenusAndModalsBeforeBay()
        {
            try
            {
                var bp = ButtonsPanel._instance;
                if (bp != null && bp.gameObject != null && bp.gameObject.activeInHierarchy) bp.ClosePanel();
            }
            catch { }
            if (IndustryMachineUI.IsAnyModalOpen)
            {
                if (IndustryMachineUI.IsSideChipPanelOpen)
                    IndustryMachineUI.CloseAllIncludingVanilla();
                else
                    IndustryMachineUI.Close();
            }
        }

        private static void CloseMenusAndModalsBeforeMap()
        {
            CloseMenusAndModalsBeforeBay();
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip != null && mip.gameObject != null && mip.gameObject.activeInHierarchy) mip.ClosePanel();
            }
            catch { }
            try
            {
                var lip = LootInventoryPanel._instance;
                if (lip != null && lip.gameObject != null && lip.gameObject.activeInHierarchy) lip.ClosePanel();
            }
            catch { }
            try
            {
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy) pp.ClosePanel();
            }
            catch { }
        }

        internal static void TickSync()
        {
            if (OreMapModeActive)
            {
                if (Time.unscaledTime - _enteredOreMapAtTime > 0.25f)
                {
                    if (!IsMapPanelCurrentlyOpen(out _))
                    {
                        OreMapModeActive = false;
                        _hasLockedSelection = false;
                        _overlayGuiRects.Clear();
                    }
                }
            }

            if (_openBayRadarItem != null && Time.unscaledTime - _openedBayAtTime > 0.25f)
            {
                bool stillOpen = false;
                try
                {
                    var mip = MultipleInventoryPanel._instance;
                    if (mip != null && mip.gameObject != null && mip.gameObject.activeInHierarchy &&
                        mip.inventoryPanels != null && mip.inventoryPanels.Count > 0)
                    {
                        for (int i = 0; i < mip.inventoryPanels.Count; i++)
                        {
                            var cp = mip.inventoryPanels[i];
                            if (cp != null && cp.inventoryData != null && _openBayRadarItem.inventoryData != null &&
                                cp.inventoryData.Pointer == _openBayRadarItem.inventoryData.Pointer)
                            {
                                stillOpen = true;
                                break;
                            }
                        }
                    }
                }
                catch { }

                if (!stillOpen)
                {
                    _openBayRadarItem = null;
                }
                else
                {
                    try
                    {
                        string expectedTitle = BuildSampleBayTitle(_openBayRadarItem);
                        if (_openBayRadarItem.inventoryData != null &&
                            !string.Equals(_openBayRadarItem.inventoryData.inventoryTitleName, expectedTitle, StringComparison.Ordinal))
                        {
                            _openBayRadarItem.inventoryData.inventoryTitleName = expectedTitle;
                            var mip = MultipleInventoryPanel._instance;
                            if (mip?.inventoryPanels != null)
                            {
                                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                                {
                                    var cp = mip.inventoryPanels[i];
                                    if (cp != null && cp.inventoryData != null &&
                                        cp.inventoryData.Pointer == _openBayRadarItem.inventoryData.Pointer)
                                        cp.RefreshTitle();
                                }
                            }
                        }
                    }
                    catch { }
                }
            }
        }

        internal static bool OnMapPanelPointerClickPrefix(MapPanel __instance, PointerEventData eventData)
        {
            if (!OreMapModeActive || __instance == null || eventData == null) return true;
            if (eventData.button != PointerEventData.InputButton.Left || eventData.dragging) return true;
            if (IsScreenPointOverOverlay(eventData.position)) return false;

            try
            {
                if (__instance.IsMarkerCardOpen || __instance.IsFilterPanelOpen ||
                    __instance.PointerOverFilterPanel())
                {
                    return true;
                }
            }
            catch { }

            Rect vp = GetMapViewportGuiRect(__instance);
            Vector2 guiPos = new Vector2(eventData.position.x, Screen.height - eventData.position.y);
            if (!vp.Contains(guiPos)) return true;

            if (TryGuiPointToChunkCoord(__instance, guiPos, out int cx, out int cy))
            {
                _lockedChunkX = cx;
                _lockedChunkY = cy;
                _hasLockedSelection = true;
                return false;
            }
            return true;
        }

        private static bool TryGetChunkCoordFromWorld(Vector2 worldPos, out int cx, out int cy)
        {
            cx = 0;
            cy = 0;
            var mc = MapController.instance;
            if (mc != null)
            {
                Vector2Int c = mc.GetChunkCoordinateByPosition(worldPos);
                cx = c.x;
                cy = c.y;
                return true;
            }
            float cw = Math.Max(16, (int)MapController.chunkWidth);
            float ch = Math.Max(16, (int)MapController.chunkHeight);
            cx = Mathf.RoundToInt(worldPos.x / cw);
            cy = Mathf.RoundToInt(worldPos.y / ch);
            return true;
        }

        private static Vector2 ChunkToWorldCenter(int cx, int cy)
        {
            int cw = Math.Max(16, (int)MapController.chunkWidth);
            int ch = Math.Max(16, (int)MapController.chunkHeight);
            return new Vector2(cx * cw, cy * ch);
        }

        private static Vector2 WorldToGuiPoint(MapPanel mp, Vector2 worldPos)
        {
            Vector2 local = worldPos + MapPanel.worldPositionOffset + mp.MapContentPivotOffset();
            Vector3 uiWorld = mp.mapParent.TransformPoint(new Vector3(local.x, local.y, 0f));
            Vector2 scr = RectTransformUtility.WorldToScreenPoint(mp.MapEventCamera, uiWorld);
            return new Vector2(scr.x, Screen.height - scr.y);
        }

        private static bool TryGuiPointToChunkCoord(MapPanel mp, Vector2 guiPos, out int cx, out int cy)
        {
            cx = 0;
            cy = 0;
            if (mp == null || mp.mapParent == null) return false;
            Vector2 scr = new Vector2(guiPos.x, Screen.height - guiPos.y);
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(mp.mapParent, scr, mp.MapEventCamera, out Vector2 localPt))
                return false;
            Vector2 worldPt = mp.MapLocalToWorld(localPt);
            return TryGetChunkCoordFromWorld(worldPt, out cx, out cy);
        }

        private static Rect GetMapViewportGuiRect(MapPanel mp)
        {
            RectTransform clipRt = null;
            try
            {
                clipRt = (mp.mapParent.parent as RectTransform) ?? (mp.transform as RectTransform);
            }
            catch { }

            if (clipRt == null)
                return new Rect(Screen.width * 0.10f, Screen.height * 0.14f, Screen.width * 0.80f, Screen.height * 0.72f);

            clipRt.GetWorldCorners(_worldCornersScratch);
            Camera cam = mp.MapEventCamera;
            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector2 s = RectTransformUtility.WorldToScreenPoint(cam, _worldCornersScratch[i]);
                float gx = s.x;
                float gy = Screen.height - s.y;
                if (gx < minX) minX = gx;
                if (gx > maxX) maxX = gx;
                if (gy < minY) minY = gy;
                if (gy > maxY) maxY = gy;
            }

            minX = Mathf.Max(4f, minX);
            minY = Mathf.Max(4f, minY);
            maxX = Mathf.Min(Screen.width - 4f, maxX);
            maxY = Mathf.Min(Screen.height - 4f, maxY);

            // Shrink top slightly if viewport spans full MapPanel above PDATopBar
            float pdaTop = 0f;
            try
            {
                if (clipRt.Pointer == mp.transform.Pointer)
                    pdaTop = Mathf.Max(0f, mp.PDATopBarSize);
            }
            catch { }

            minY += pdaTop;
            return new Rect(minX, minY, Mathf.Max(80f, maxX - minX), Mathf.Max(80f, maxY - minY));
        }

        internal static void DrawOnGUI()
        {
            _overlayGuiRects.Clear();

            var gc = GameController.instance;
            if (gc == null || !GameController.initFinishFlag || gc.playerCharacter == null)
            {
                OreMapModeActive = false;
                _openBayRadarItem = null;
                return;
            }

            if (_openBayRadarItem != null &&
                MultipleInventoryPanel._instance != null &&
                MultipleInventoryPanel._instance.gameObject != null &&
                MultipleInventoryPanel._instance.gameObject.activeInHierarchy)
            {
                EnsureStyles();
                DrawSampleBayHelperBar(_openBayRadarItem);
            }

            if (IsMapPanelCurrentlyOpen(out var mp))
            {
                EnsureStyles();
                if (OreMapModeActive)
                {
                    DrawOreMapExperience(gc.playerCharacter, mp);
                }
                else
                {
                    DrawVanillaMapQuickToggle(gc.playerCharacter, mp);
                }
            }
        }

        private static void DrawSampleBayHelperBar(ItemData radarItem)
        {
            int count = CountValidOrTotalTubes(radarItem, out int validChunks);
            float barW = Mathf.Min(540f, Screen.width - 40f);
            float barH = 44f;
            float barX = (Screen.width - barW) * 0.5f;
            float safeBottomY = IndustryMachineUI.GetBottomShortcutSafeTopGuiY(204f);
            float barY = Mathf.Max(16f, safeBottomY - barH);
            Rect r = new Rect(barX, barY, barW, barH);
            _overlayGuiRects.Add(r);

            GUI.Box(r, GUIContent.none, _stPanel);
            DrawRectBorder(r, new Color(0.851f, 0.502f, 0.161f, 0.95f), 1.5f);
            GUI.Box(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, 3f), GUIContent.none, _stAmber);

            string summary = IndustryL10n.L(
                $"雷达样本舱 · 已装 {count} 根（覆盖 {validChunks} 个区块）",
                $"Sample Bay · {count} Tubes ({validChunks} Chunks)");
            GUI.Label(new Rect(r.x + 12f, r.y + 11f, barW - 260f, 24f), summary, _stWarnSingle);

            Rect pullBtnR = new Rect(r.x + barW - 242f, r.y + 9f, 118f, 26f);
            if (GUI.Button(pullBtnR, IndustryL10n.L("存入背包样本管", "Insert All Tubes"), _stBtn))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                int moved = PullAllCoreSamplesFromPlayerBag(radarItem);
                ZedIndustryPlugin.ShowToast(
                    moved > 0
                        ? IndustryL10n.L($"已将背包中 {moved} 根【地质岩芯样本管】存入样本舱！", $"Inserted {moved} core tubes from bag!")
                        : IndustryL10n.L("背包内没有更多可放入的【地质岩芯样本管】。", "No available core sample tubes in bag."),
                    moved > 0);
            }

            Rect mapBtnR = new Rect(r.x + barW - 118f, r.y + 9f, 108f, 26f);
            if (GUI.Button(mapBtnR, IndustryL10n.L("打开矿脉地图", "Open Ore Map"), _stBtnPrimary))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                OpenOreMapForRadar(radarItem);
            }
        }

        private static int PullAllCoreSamplesFromPlayerBag(ItemData radarItem)
        {
            var player = GameController.instance?.playerCharacter;
            if (player?.characterData?.inventoryData == null || !IsRadarItem(radarItem)) return 0;
            var bayInv = EnsureRadarSampleBay(radarItem);
            if (bayInv == null) return 0;

            int csId = IndustryCatalog.IdOf(IndustryCatalog.G_PART_CORE_SAMPLE);
            if (csId < 0) return 0;

            var bagInvs = new List<InventoryData>(4);
            bagInvs.Add(player.characterData.inventoryData);
            try
            {
                var topList = player.characterData.inventoryData.itemList;
                if (topList != null)
                {
                    for (int i = 0; i < topList.Count; i++)
                    {
                        var childInv = topList[i]?.inventoryData;
                        if (childInv != null && childInv.Pointer != bayInv.Pointer && !IsRadarSampleBay(childInv))
                            bagInvs.Add(childInv);
                    }
                }
            }
            catch { }

            int moved = 0;
            for (int b = 0; b < bagInvs.Count; b++)
            {
                var src = bagInvs[b];
                if (src?.itemList == null) continue;
                for (int i = src.itemList.Count - 1; i >= 0; i--)
                {
                    var it = src.itemList[i];
                    if (it == null || it.itemId != csId) continue;
                    var clone = it.CopyItemData(null);
                    if (clone == null) continue;
                    clone.itemNumberFloat = 1f;
                    if (!bayInv.TryAddItem(clone, true, false)) break;
                    if (it.itemNumberFloat > 1.5f)
                    {
                        it.itemNumberFloat -= 1f;
                        src.NotifyDataChanged(true, it, false);
                    }
                    else
                    {
                        src.RemoveItem(it, true);
                    }
                    moved++;
                }
            }

            if (moved > 0)
            {
                bayInv.inventoryTitleName = BuildSampleBayTitle(radarItem);
                try
                {
                    GameController.instance?.RefreshInventoryPanels();
                }
                catch { }
            }
            return moved;
        }

        private static void DrawVanillaMapQuickToggle(HumanCharacterController player, MapPanel mp)
        {
            var radar = FindBestCarriedRadar(player);
            if (radar == null) return;

            Rect vp = GetMapViewportGuiRect(mp);
            CountValidOrTotalTubes(radar, out int chunks);
            string label = chunks > 0
                ? IndustryL10n.L($"矿脉图层 ({chunks}区)", $"Ore Veins ({chunks})")
                : IndustryL10n.L("切入矿脉地图", "Ore Map Mode");
            Rect btnR = new Rect(vp.xMax - 144f, vp.y + 8f, 134f, 28f);
            _overlayGuiRects.Add(btnR);

            if (GUI.Button(btnR, label, _stBtnPrimary))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                _activeRadarItem = radar;
                OreMapModeActive = true;
                _enteredOreMapAtTime = Time.unscaledTime;
                _hasLockedSelection = false;
                if (TryGetChunkCoordFromWorld(player.transform.position, out int cx, out int cy))
                {
                    _lastHoverChunkX = cx;
                    _lastHoverChunkY = cy;
                    _hasLastHoverChunk = true;
                }
            }
        }

        private static void DrawOreMapExperience(HumanCharacterController player, MapPanel mp)
        {
            if (!IsRadarItem(_activeRadarItem) || !IsItemCarriedByPlayer(player, _activeRadarItem))
            {
                var fallback = FindBestCarriedRadar(player);
                if (fallback != null) _activeRadarItem = fallback;
            }

            RebuildSampleAndRigCache(_activeRadarItem);

            Rect vp = GetMapViewportGuiRect(mp);
            if (vp.width < 120f || vp.height < 120f) return;

            // Define overlay control strip & intel card rects first so hover respects overlays
            float topBarH = 34f;
            Rect topBarR = new Rect(vp.x + 8f, vp.y + 6f, Mathf.Max(200f, vp.width - 16f), topBarH);
            float cardW = Mathf.Clamp(vp.width * 0.27f, 258f, 304f);
            float cardMaxH = Mathf.Max(220f, vp.height - topBarH - 22f);
            float cardH = Mathf.Min(404f, cardMaxH);
            Rect cardR = new Rect(vp.xMax - cardW - 10f, topBarR.yMax + 8f, cardW, cardH);

            _overlayGuiRects.Add(topBarR);
            _overlayGuiRects.Add(cardR);

            Vector2 mouseGui = Event.current != null ? Event.current.mousePosition : new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool pointerOverOverlay = topBarR.Contains(mouseGui) || cardR.Contains(mouseGui);
            bool vanillaOverlayBlocking = false;
            try { vanillaOverlayBlocking = mp.IsFilterPanelOpen || mp.IsMarkerCardOpen || mp.PointerOverFilterPanel(); } catch { }

            int hoverCx = 0, hoverCy = 0;
            bool hasPointerHover = false;
            if (!pointerOverOverlay && !vanillaOverlayBlocking && vp.Contains(mouseGui))
            {
                if (TryGuiPointToChunkCoord(mp, mouseGui, out hoverCx, out hoverCy))
                {
                    hasPointerHover = true;
                    _lastHoverChunkX = hoverCx;
                    _lastHoverChunkY = hoverCy;
                    _hasLastHoverChunk = true;
                }
            }

            // 1. Draw clipped chunk grid & sampled ore overlays inside PDA map viewport
            DrawChunkGridAndSamplesOverlay(mp, vp, hasPointerHover, hoverCx, hoverCy);

            // 2. Draw top mineral filter & quick action bar
            DrawTopControlBar(topBarR, player);

            // 3. Determine active chunk for right-hand real-time intel card
            int focusCx, focusCy;
            if (_hasLockedSelection)
            {
                focusCx = _lockedChunkX;
                focusCy = _lockedChunkY;
            }
            else if (_hasLastHoverChunk)
            {
                focusCx = _lastHoverChunkX;
                focusCy = _lastHoverChunkY;
            }
            else if (TryGetChunkCoordFromWorld(player.transform.position, out int pcx, out int pcy))
            {
                focusCx = pcx;
                focusCy = pcy;
            }
            else
            {
                focusCx = 0;
                focusCy = 0;
            }

            DrawChunkIntelCard(cardR, mp, focusCx, focusCy, hasPointerHover, hoverCx, hoverCy);
        }

        private static void RebuildSampleAndRigCache(ItemData radarItem)
        {
            _sampleByKey.Clear();
            _sampleByCoord.Clear();
            _rigStatsByCoord.Clear();
            _cachedTotalTubes = 0;
            _cachedBlankTubes = 0;
            _cachedOtherMapTubes = 0;

            string curMap = IndustryWorldGen.GetCurrentMapId();
            var store = IndustryPersistence.CurrentStore;

            if (radarItem?.inventoryData?.itemList != null)
            {
                var list = radarItem.inventoryData.itemList;
                for (int i = 0; i < list.Count; i++)
                {
                    var it = list[i];
                    if (!IsCoreSampleItem(it)) continue;
                    _cachedTotalTubes++;

                    string raw = "";
                    try { raw = it.GetProperty("zind_cs_info"); } catch { }
                    if (string.IsNullOrEmpty(raw) || !IndustryWorldGen.TryParseCoreSamplePayload(raw, out var info))
                    {
                        _cachedBlankTubes++;
                        continue;
                    }

                    if (!IsMapCompatible(info.MapId, curMap))
                    {
                        _cachedOtherMapTubes++;
                        continue;
                    }

                    long ckey = PackCoord(info.ChunkX, info.ChunkY);
                    if (_sampleByCoord.TryGetValue(ckey, out var existing))
                    {
                        existing.TubeCount++;
                        continue;
                    }

                    ChunkDepositRecord liveDep = null;
                    if (store.Deposits != null)
                    {
                        if (!store.Deposits.TryGetValue(info.ChunkKey, out liveDep) || liveDep == null)
                        {
                            string canonicalKey = IndustryWorldGen.BuildChunkKey(curMap, info.ChunkX, info.ChunkY);
                            store.Deposits.TryGetValue(canonicalKey, out liveDep);
                        }
                    }

                    var rec = new LoadedChunkSample
                    {
                        ChunkKey = liveDep != null && !string.IsNullOrEmpty(liveDep.ChunkKey)
                            ? liveDep.ChunkKey
                            : IndustryWorldGen.BuildChunkKey(curMap, info.ChunkX, info.ChunkY),
                        ChunkX = info.ChunkX,
                        ChunkY = info.ChunkY,
                        TubeCount = 1,
                        LiveDeposit = liveDep,
                        FallbackInfo = info,
                    };
                    _sampleByCoord[ckey] = rec;
                    _sampleByKey[rec.ChunkKey] = rec;
                }
            }

            // Live Deep Excavators & Core Drills across chunks
            var machines = IndustryManager.GetLiveMachinesSnapshot();
            if (machines != null)
            {
                for (int i = 0; i < machines.Count; i++)
                {
                    var m = machines[i];
                    if (m == null || m.objectData == null || !IndustryMachineRuntime.IsMachineBuiltAndReady(m))
                        continue;
                    int aid = m.objectData.objectAttrId;
                    if (aid != IndustryCatalog.M_DEEP_EXCAVATOR && aid != IndustryCatalog.M_CORE_DRILL)
                        continue;
                    if (!TryGetChunkCoordFromWorld(m.transform.position, out int mcx, out int mcy))
                        continue;

                    long k = PackCoord(mcx, mcy);
                    if (!_rigStatsByCoord.TryGetValue(k, out var rs))
                    {
                        rs = new ChunkRigStats();
                        _rigStatsByCoord[k] = rs;
                    }

                    var st = IndustryPowerAndGrid.GetCachedStatus(m);
                    var mrec = IndustryPersistence.GetOrCreateMachineState(m);
                    bool active = mrec != null && mrec.PowerSwitchOn && st != null && st.SpeedMultiplier > 0.01f;

                    if (aid == IndustryCatalog.M_DEEP_EXCAVATOR)
                    {
                        rs.ExcavatorsTotal++;
                        if (active)
                        {
                            string cKey = IndustryWorldGen.BuildChunkKey(curMap, mcx, mcy);
                            if (store.Deposits == null || !store.Deposits.TryGetValue(cKey, out var d) || d == null || d.RemainingReserves > 0)
                                rs.ExcavatorsRunning++;
                        }
                    }
                    else
                    {
                        rs.DrillsTotal++;
                        if (active && !string.IsNullOrEmpty(mrec.SelectedRecipeKey))
                            rs.DrillsRunning++;
                    }
                }
            }
        }

        private static void DrawChunkGridAndSamplesOverlay(
            MapPanel mp, Rect vp, bool hasPointerHover, int hoverCx, int hoverCy)
        {
            int cw = Math.Max(16, (int)MapController.chunkWidth);
            int ch = Math.Max(16, (int)MapController.chunkHeight);
            float halfW = cw * 0.5f;
            float halfH = ch * 0.5f;

            // Derive visible world bounds from viewport corners
            Vector2 tlScr = new Vector2(vp.x, Screen.height - vp.y);
            Vector2 brScr = new Vector2(vp.xMax, Screen.height - vp.yMax);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(mp.mapParent, tlScr, mp.MapEventCamera, out Vector2 tlLoc);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(mp.mapParent, brScr, mp.MapEventCamera, out Vector2 brLoc);
            Vector2 wA = mp.MapLocalToWorld(tlLoc);
            Vector2 wB = mp.MapLocalToWorld(brLoc);
            float wMinX = Mathf.Min(wA.x, wB.x);
            float wMaxX = Mathf.Max(wA.x, wB.x);
            float wMinY = Mathf.Min(wA.y, wB.y);
            float wMaxY = Mathf.Max(wA.y, wB.y);

            int minCx = Mathf.FloorToInt(wMinX / cw) - 1;
            int maxCx = Mathf.CeilToInt(wMaxX / cw) + 1;
            int minCy = Mathf.FloorToInt(wMinY / ch) - 1;
            int maxCy = Mathf.CeilToInt(wMaxY / ch) + 1;

            int mapChunksX = 0, mapChunksY = 0;
            try
            {
                if (MapController.mapSizeX > 0 && MapController.mapSizeY > 0)
                {
                    mapChunksX = MapController.mapSizeX;
                    mapChunksY = MapController.mapSizeY;
                }
            }
            catch { }

            if (mapChunksX > 0 && mapChunksY > 0)
            {
                int halfMapX = mapChunksX / 2;
                int halfMapY = mapChunksY / 2;
                minCx = Math.Max(minCx, -halfMapX - 1);
                maxCx = Math.Min(maxCx, halfMapX + 1);
                minCy = Math.Max(minCy, -halfMapY - 1);
                maxCy = Math.Min(maxCy, halfMapY + 1);
            }

            GUI.BeginGroup(vp);
            try
            {
                // Grid lines (subtle amber-gray tactical lattice; cap count when zoomed far out)
                int spanX = Math.Max(0, maxCx - minCx);
                int spanY = Math.Max(0, maxCy - minCy);
                if (spanX <= 70 && spanY <= 70)
                {
                    Color gridCol = new Color(0.86f, 0.72f, 0.42f, 0.22f);
                    for (int cx = minCx; cx <= maxCx + 1; cx++)
                    {
                        Vector2 gTop = WorldToGuiPoint(mp, new Vector2(cx * cw - halfW, (maxCy + 0.5f) * ch));
                        Vector2 gBot = WorldToGuiPoint(mp, new Vector2(cx * cw - halfW, (minCy - 0.5f) * ch));
                        float lx = gTop.x - vp.x;
                        if (lx < -2f || lx > vp.width + 2f) continue;
                        float ly0 = Mathf.Clamp(Mathf.Min(gTop.y, gBot.y) - vp.y, 0f, vp.height);
                        float ly1 = Mathf.Clamp(Mathf.Max(gTop.y, gBot.y) - vp.y, 0f, vp.height);
                        if (ly1 - ly0 > 2f)
                            DrawSolidRect(new Rect(lx, ly0, 1f, ly1 - ly0), gridCol);
                    }
                    for (int cy = minCy; cy <= maxCy + 1; cy++)
                    {
                        Vector2 gL = WorldToGuiPoint(mp, new Vector2((minCx - 0.5f) * cw, cy * ch - halfH));
                        Vector2 gR = WorldToGuiPoint(mp, new Vector2((maxCx + 0.5f) * cw, cy * ch - halfH));
                        float ly = gL.y - vp.y;
                        if (ly < -2f || ly > vp.height + 2f) continue;
                        float lx0 = Mathf.Clamp(Mathf.Min(gL.x, gR.x) - vp.x, 0f, vp.width);
                        float lx1 = Mathf.Clamp(Mathf.Max(gL.x, gR.x) - vp.x, 0f, vp.width);
                        if (lx1 - lx0 > 2f)
                            DrawSolidRect(new Rect(lx0, ly, lx1 - lx0, 1f), gridCol);
                    }
                }

                // Sampled chunk fills & badges
                foreach (var kv in _sampleByCoord)
                {
                    var s = kv.Value;
                    Rect cellLocal = ComputeChunkGuiRect(mp, vp, s.ChunkX, s.ChunkY, cw, ch, halfW, halfH);
                    if (cellLocal.xMax < -4f || cellLocal.x > vp.width + 4f ||
                        cellLocal.yMax < -4f || cellLocal.y > vp.height + 4f)
                    {
                        continue;
                    }

                    bool matchFilter = MatchesFilter(s, _filterOreKey, out string matchedRoleHint);
                    Color baseCol = GetSamplePrimaryColor(s, out string shortTag);
                    bool depleted = s.Remaining <= 0;
                    bool isSelected = _hasLockedSelection && s.ChunkX == _lockedChunkX && s.ChunkY == _lockedChunkY;
                    bool isHovered = hasPointerHover && s.ChunkX == hoverCx && s.ChunkY == hoverCy;

                    Color fillCol;
                    Color borderCol;
                    if (depleted)
                    {
                        fillCol = new Color(0.75f, 0.20f, 0.16f, matchFilter ? 0.34f : 0.10f);
                        borderCol = new Color(0.96f, 0.32f, 0.24f, matchFilter ? 0.92f : 0.35f);
                    }
                    else if (!matchFilter)
                    {
                        fillCol = new Color(baseCol.r * 0.4f, baseCol.g * 0.4f, baseCol.b * 0.4f, 0.10f);
                        borderCol = new Color(0.55f, 0.55f, 0.55f, 0.28f);
                    }
                    else
                    {
                        float alpha = (isSelected || isHovered) ? 0.44f : 0.28f;
                        fillCol = new Color(baseCol.r, baseCol.g, baseCol.b, alpha);
                        borderCol = new Color(Mathf.Min(1f, baseCol.r + 0.18f), Mathf.Min(1f, baseCol.g + 0.18f), Mathf.Min(1f, baseCol.b + 0.18f), 0.94f);
                    }

                    DrawSolidRect(cellLocal, fillCol);
                    DrawRectBorder(cellLocal, borderCol, (isSelected || isHovered) ? 2.5f : 1.5f);

                    if (isSelected)
                        DrawRectBorder(new Rect(cellLocal.x + 2f, cellLocal.y + 2f, Mathf.Max(2f, cellLocal.width - 4f), Mathf.Max(2f, cellLocal.height - 4f)),
                            new Color(1.0f, 0.86f, 0.24f, 0.98f), 2f);

                    // Ore icon / tag & reserve bar inside cell when big enough
                    if (cellLocal.width >= 26f && cellLocal.height >= 26f && (matchFilter || isSelected || isHovered))
                    {
                        if (cellLocal.width >= 44f && s.IsLive && s.LiveDeposit.PrimaryItemId >= 0)
                        {
                            float icoSz = Mathf.Clamp(cellLocal.width * 0.38f, 14f, 22f);
                            DrawCompactIcon(
                                new Rect(cellLocal.x + (cellLocal.width - icoSz) * 0.5f, cellLocal.y + Mathf.Max(2f, cellLocal.height * 0.14f), icoSz, icoSz),
                                GetItemSpriteSafe(s.LiveDeposit.PrimaryItemId), false);
                            GUI.Label(new Rect(cellLocal.x + 1f, cellLocal.yMax - 23f, cellLocal.width - 2f, 16f),
                                depleted ? IndustryL10n.L("枯竭", "Empty") : shortTag, _stChunkCenterTag);
                        }
                        else
                        {
                            GUI.Label(new Rect(cellLocal.x + 1f, cellLocal.y + (cellLocal.height - 18f) * 0.42f, cellLocal.width - 2f, 18f),
                                depleted ? "X" : shortTag, _stChunkCenterTag);
                        }

                        // Secondary match dot in top-left if matched by secondary/tertiary
                        if (!string.IsNullOrEmpty(matchedRoleHint) && matchedRoleHint != "primary" && cellLocal.width >= 20f)
                        {
                            DrawSolidRect(new Rect(cellLocal.x + 3f, cellLocal.y + 3f, 6f, 6f), new Color(1f, 0.85f, 0.25f, 0.95f));
                        }
                    }

                    // Bottom reserve progress strip
                    if (cellLocal.width >= 18f && cellLocal.height >= 14f && matchFilter)
                    {
                        float barW = Mathf.Max(6f, cellLocal.width - 6f);
                        float barX = cellLocal.x + 3f;
                        float barY = cellLocal.yMax - 6f;
                        DrawSolidRect(new Rect(barX, barY, barW, 4f), new Color(0.05f, 0.05f, 0.06f, 0.85f));
                        float frac = s.Ratio;
                        Color barCol = frac <= 0.01f
                            ? new Color(0.95f, 0.24f, 0.20f, 1f)
                            : (frac < 0.30f ? new Color(0.95f, 0.68f, 0.16f, 1f) : new Color(0.32f, 0.90f, 0.48f, 1f));
                        if (frac > 0.01f)
                            DrawSolidRect(new Rect(barX, barY, barW * frac, 4f), barCol);
                    }

                    // Active excavator green beacon in top-right corner
                    if (_rigStatsByCoord.TryGetValue(PackCoord(s.ChunkX, s.ChunkY), out var rs) && rs.ExcavatorsRunning > 0 && cellLocal.width >= 14f)
                    {
                        DrawSolidRect(new Rect(cellLocal.xMax - 9f, cellLocal.y + 3f, 6f, 6f), new Color(0.24f, 0.98f, 0.46f, 0.98f));
                    }
                }

                // Always show active pointer hover highlight frame (even on unsampled chunks)
                if (hasPointerHover)
                {
                    Rect hRect = ComputeChunkGuiRect(mp, vp, hoverCx, hoverCy, cw, ch, halfW, halfH);
                    DrawRectBorder(hRect, new Color(0.98f, 0.96f, 0.85f, 0.80f), 1.5f);
                }
                if (_hasLockedSelection && !_sampleByCoord.ContainsKey(PackCoord(_lockedChunkX, _lockedChunkY)))
                {
                    Rect sRect = ComputeChunkGuiRect(mp, vp, _lockedChunkX, _lockedChunkY, cw, ch, halfW, halfH);
                    DrawRectBorder(sRect, new Color(1.0f, 0.82f, 0.28f, 0.95f), 2.5f);
                }
            }
            finally
            {
                GUI.EndGroup();
            }
        }

        private static Rect ComputeChunkGuiRect(MapPanel mp, Rect vp, int cx, int cy, int cw, int ch, float halfW, float halfH)
        {
            Vector2 pMin = WorldToGuiPoint(mp, new Vector2(cx * cw - halfW, cy * ch - halfH));
            Vector2 pMax = WorldToGuiPoint(mp, new Vector2(cx * cw + halfW, cy * ch + halfH));
            float x0 = Mathf.Min(pMin.x, pMax.x) - vp.x;
            float x1 = Mathf.Max(pMin.x, pMax.x) - vp.x;
            float y0 = Mathf.Min(pMin.y, pMax.y) - vp.y;
            float y1 = Mathf.Max(pMin.y, pMax.y) - vp.y;
            return new Rect(x0, y0, Mathf.Max(2f, x1 - x0), Mathf.Max(2f, y1 - y0));
        }

        private static void DrawTopControlBar(Rect r, HumanCharacterController player)
        {
            GUI.Box(r, GUIContent.none, _stPanel);
            DrawRectBorder(r, new Color(0.851f, 0.502f, 0.161f, 0.88f), 1.2f);

            float x = r.x + 6f;
            float y = r.y + 4f;
            float rightReserved = 214f;
            float availFilterW = Mathf.Max(80f, r.width - rightReserved - 10f);

            // Ore species filter pills
            for (int i = 0; i < OreFilterSpecs.Length; i++)
            {
                var sp = OreFilterSpecs[i];
                string text = IndustryL10n.L(sp.ShortZh, sp.ShortEn);
                float bw = text.Length >= 3 ? 46f : (text.Length == 2 ? 38f : 30f);
                if (x + bw > r.x + availFilterW) break;
                bool active = string.Equals(_filterOreKey, sp.Key, StringComparison.Ordinal);
                if (GUI.Button(new Rect(x, y, bw, 26f), text, active ? _stBtnPrimary : _stBtn))
                {
                    _filterOreKey = sp.Key;
                }
                x += bw + 3f;
            }

            // Right utility buttons
            int totalTubes = _cachedTotalTubes;
            Rect bayBtnR = new Rect(r.xMax - 208f, y, 118f, 26f);
            if (GUI.Button(bayBtnR, IndustryL10n.L($"样本舱 ({totalTubes})", $"Samples ({totalTubes})"), _stBtn))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                if (_activeRadarItem != null) OpenSampleBayForRadar(_activeRadarItem);
            }

            Rect vanillaBtnR = new Rect(r.xMax - 86f, y, 80f, 26f);
            if (GUI.Button(vanillaBtnR, IndustryL10n.L("普通地图", "Standard"), _stBtn))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                OreMapModeActive = false;
                _hasLockedSelection = false;
            }
        }

        private static void DrawChunkIntelCard(
            Rect cardR, MapPanel mp, int focusCx, int focusCy,
            bool hasPointerHover, int hoverCx, int hoverCy)
        {
            GUI.Box(cardR, GUIContent.none, _stPanel);
            DrawRectBorder(cardR, new Color(0.851f, 0.502f, 0.161f, 0.92f), 1.5f);
            GUI.Box(new Rect(cardR.x + 2f, cardR.y + 2f, cardR.width - 4f, 4f), GUIContent.none, _stAmber);

            float pad = 10f;
            float ix = cardR.x + pad;
            float iw = cardR.width - pad * 2f;
            float y = cardR.y + 10f;

            // Header
            GUI.Label(new Rect(ix, y, iw - 66f, 22f),
                IndustryL10n.L($"矿脉勘探 · 区块 ({focusCx}, {focusCy})", $"Ore Survey · ({focusCx}, {focusCy})"),
                _stTitle);

            if (_hasLockedSelection)
            {
                if (GUI.Button(new Rect(cardR.xMax - 68f, y, 58f, 20f), IndustryL10n.L("跟随鼠标", "Follow"), _stBtn))
                    _hasLockedSelection = false;
            }
            else
            {
                GUI.Label(new Rect(cardR.xMax - 72f, y + 2f, 62f, 18f),
                    IndustryL10n.L("实时悬停", "Hover"), _stMutedSingle);
            }
            y += 24f;

            // Status / radar inventory quick stats line
            string baySummary = IndustryL10n.L(
                $"雷达已记录 {_sampleByCoord.Count} 区块（共 {_cachedTotalTubes} 管",
                $"Radar: {_sampleByCoord.Count} chunks ({_cachedTotalTubes} tubes") +
                (_cachedBlankTubes > 0 ? IndustryL10n.L($", {_cachedBlankTubes} 空", $", {_cachedBlankTubes} blank") : "") +
                (_cachedOtherMapTubes > 0 ? IndustryL10n.L($", {_cachedOtherMapTubes} 异图", $", {_cachedOtherMapTubes} other") : "") +
                ")";
            GUI.Label(new Rect(ix, y, iw, 18f), baySummary, _stMutedSingle);
            y += 20f;

            if (_hasLockedSelection && hasPointerHover && (hoverCx != focusCx || hoverCy != focusCy))
            {
                GUI.Label(new Rect(ix, y, iw, 16f),
                    IndustryL10n.L($"指针指向：区块 ({hoverCx}, {hoverCy})（左键点击切换）", $"Pointer: ({hoverCx}, {hoverCy}) (Click to switch)"),
                    _stMutedSingle);
                y += 18f;
            }

            GUI.Box(new Rect(ix, y, iw, 1f), GUIContent.none, _stBorder);
            y += 6f;

            _sampleByCoord.TryGetValue(PackCoord(focusCx, focusCy), out var sample);
            _rigStatsByCoord.TryGetValue(PackCoord(focusCx, focusCy), out var rigStats);

            if (sample != null)
            {
                // Biome & Source tag
                string biomeLabel = sample.IsLive
                    ? IndustryWorldGen.GetBiomeDisplayNameLocalized(sample.LiveDeposit.BiomeGroup, sample.LiveDeposit.BiomeGroupZh)
                    : IndustryWorldGen.GetBiomeDisplayNameLocalized("", sample.FallbackInfo.BiomeZh);

                GUI.Box(new Rect(ix, y, iw, 46f), GUIContent.none, _stCard);
                GUI.Label(new Rect(ix + 7f, y + 4f, iw - 14f, 18f),
                    IndustryL10n.L($"群落：{biomeLabel}", $"Biome: {biomeLabel}"), _stLabelSingle);

                string syncTag = sample.IsLive
                    ? IndustryL10n.L("来源：样本管 + 地下实时同步", "Source: Core Tube + Live Sync")
                    : IndustryL10n.L("来源：管内采样快照", "Source: Sample Tube Snapshot");
                GUI.Label(new Rect(ix + 7f, y + 24f, iw - 14f, 18f), syncTag, sample.IsLive ? _stGoodSingle : _stWarnSingle);
                y += 52f;

                // Real-time Reserves Bar
                int rem = sample.Remaining;
                int tot = sample.Total;
                float ratio = sample.Ratio;
                GUI.Label(new Rect(ix, y, iw * 0.45f, 18f), IndustryL10n.L("实时地下总储量：", "Live Reserves:"), _stLabelSingle);
                GUI.Label(new Rect(ix + iw * 0.42f, y, iw * 0.58f, 18f),
                    rem <= 0
                        ? IndustryL10n.L("0 / " + tot + " [已枯竭]", "0 / " + tot + " [Depleted]")
                        : $"{rem:N0} / {tot:N0} ({ratio * 100f:0.0}%)",
                    rem <= 0 ? _stBadSingle : (ratio < 0.25f ? _stWarnSingle : _stGoodSingle));
                y += 20f;

                Rect progBg = new Rect(ix, y, iw, 9f);
                GUI.Box(progBg, GUIContent.none, _stBarBg);
                GUIStyle fillSt = ratio <= 0.01f ? _stBarRed : (ratio < 0.25f ? _stBarYellow : _stBarGreen);
                if (ratio > 0.005f)
                    GUI.Box(new Rect(progBg.x + 1f, progBg.y + 1f, Mathf.Max(2f, (progBg.width - 2f) * ratio), progBg.height - 2f), GUIContent.none, fillSt);
                y += 15f;

                // Mineral composition rows (Primary / Secondary / Tertiary)
                if (sample.IsLive)
                {
                    var d = sample.LiveDeposit;
                    DrawMineralRow(ix, ref y, iw, IndustryL10n.L("主矿", "Primary"), d.PrimaryItemId, d.PrimaryPct, true);
                    DrawMineralRow(ix, ref y, iw, IndustryL10n.L("副矿", "Secondary"), d.SecondaryItemId, d.SecondaryPct, false);
                    DrawMineralRow(ix, ref y, iw, IndustryL10n.L("伴生", "Trace"), d.TertiaryItemId, d.TertiaryPct, false);
                }
                else
                {
                    DrawFallbackMineralRow(ix, ref y, iw, IndustryL10n.L("主矿", "Primary"), sample.FallbackInfo.PrimaryText);
                    DrawFallbackMineralRow(ix, ref y, iw, IndustryL10n.L("副矿", "Secondary"), sample.FallbackInfo.SecondaryText);
                    DrawFallbackMineralRow(ix, ref y, iw, IndustryL10n.L("伴生", "Trace"), sample.FallbackInfo.TertiaryText);
                }

                // Active drilling machines in chunk
                y += 2f;
                int excTot = rigStats != null ? rigStats.ExcavatorsTotal : 0;
                int excRun = rigStats != null ? rigStats.ExcavatorsRunning : 0;
                int drlTot = rigStats != null ? rigStats.DrillsTotal : 0;
                string rigText = IndustryL10n.L(
                    $"区块钻机：深层钻机 {excRun}/{excTot} 台运转 · 取样仪 {drlTot} 台",
                    $"Rigs Here: Excavators {excRun}/{excTot} active · Drills {drlTot}");
                GUI.Label(new Rect(ix, y, iw, 18f), rigText, excRun > 0 ? _stGoodSingle : _stMutedSingle);
                y += 20f;
            }
            else
            {
                float boxH = Mathf.Max(110f, cardR.yMax - y - 50f);
                GUI.Box(new Rect(ix, y, iw, boxH), GUIContent.none, _stCard);
                string emptyMsg = IndustryL10n.L(
                    $"区块 ({focusCx}, {focusCy}) 尚未录入雷达。\n\n获取矿脉资料步骤：\n1. 在该区块架设【地质钻探取样仪】通电钻取【地质岩芯样本管】；\n2. 打开此雷达的【样本舱 (10×9)】放入该样本管；\n3. 样本管生效期间，此地图将实时高亮并追踪该区块储量。",
                    $"Chunk ({focusCx}, {focusCy}) is not recorded in this radar.\n\nSteps:\n1. Run a [Core Sample Drill] in this chunk to extract a [Core Sample Tube];\n2. Open this radar's [Sample Bay] and insert the tube;\n3. Inserted tubes highlight & track live deposit reserves here.");
                GUI.Label(new Rect(ix + 8f, y + 8f, iw - 16f, boxH - 16f), emptyMsg, _stLabel);
            }

            // Bottom Action Buttons
            float footY = cardR.yMax - 36f;
            float bGap = 6f;
            float halfBtnW = (iw - bGap) * 0.5f;

            Vector2 centerWorld = ChunkToWorldCenter(focusCx, focusCy);
            if (GUI.Button(new Rect(ix, footY, halfBtnW, 28f), IndustryL10n.L("设为导航点", "Set Waypoint"), _stBtnPrimary))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                try
                {
                    mp.SetWaypointFromMap(centerWorld);
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"已将区块 ({focusCx}, {focusCy}) 中心设为地图导航点！",
                        $"Waypoint set to chunk ({focusCx}, {focusCy})!"), true);
                }
                catch { }
            }

            if (GUI.Button(new Rect(ix + halfBtnW + bGap, footY, halfBtnW, 28f), IndustryL10n.L("居中定位", "Center View"), _stBtn))
            {
                IndustryMachineUI.ArmClickBlock(0.25f);
                try
                {
                    mp.FocusWorldPosition(centerWorld, Mathf.Max(mp.mapScaleFloat, 1.5f));
                }
                catch { }
            }
        }

        private static void DrawMineralRow(float x, ref float y, float w, string role, int itemId, int pct, bool isPrimary)
        {
            GUI.Box(new Rect(x, y, w, 28f), GUIContent.none, _stCard);
            DrawCompactIcon(new Rect(x + 5f, y + 3f, 22f, 22f), GetItemSpriteSafe(itemId), false);
            string name = IndustryWorldGen.GetItemDisplayName(itemId);
            GUI.Label(new Rect(x + 32f, y + 4f, w - 88f, 20f), $"{role}：{name}", isPrimary ? _stWarnSingle : _stLabelSingle);
            GUI.Label(new Rect(x + w - 54f, y + 4f, 46f, 20f), $"{pct}%", _stGoodSingle);
            y += 31f;
        }

        private static void DrawFallbackMineralRow(float x, ref float y, float w, string role, string rawText)
        {
            GUI.Box(new Rect(x, y, w, 24f), GUIContent.none, _stCard);
            GUI.Label(new Rect(x + 8f, y + 2f, w - 16f, 20f), $"{role}：{rawText}", _stLabelSingle);
            y += 27f;
        }

        private static bool MatchesFilter(LoadedChunkSample s, string filterKey, out string roleHit)
        {
            roleHit = "";
            if (string.IsNullOrEmpty(filterKey) || string.Equals(filterKey, "all", StringComparison.Ordinal))
            {
                roleHit = "primary";
                return true;
            }

            if (s.IsLive)
            {
                var d = s.LiveDeposit;
                if (DoesItemIdMatchFilter(d.PrimaryItemId, filterKey)) { roleHit = "primary"; return true; }
                if (DoesItemIdMatchFilter(d.SecondaryItemId, filterKey)) { roleHit = "secondary"; return true; }
                if (DoesItemIdMatchFilter(d.TertiaryItemId, filterKey)) { roleHit = "tertiary"; return true; }
                return false;
            }

            if (DoesTextMatchFilter(s.FallbackInfo.PrimaryText, filterKey)) { roleHit = "primary"; return true; }
            if (DoesTextMatchFilter(s.FallbackInfo.SecondaryText, filterKey)) { roleHit = "secondary"; return true; }
            if (DoesTextMatchFilter(s.FallbackInfo.TertiaryText, filterKey)) { roleHit = "tertiary"; return true; }
            return false;
        }

        private static string ClassifyOreKeyFromItemId(int itemId)
        {
            if (itemId < 0) return "other";
            if (itemId == 3) return "iron";
            if (itemId == 4) return "copper";
            if (itemId == 38 || itemId == 40) return "salt_sulfur";
            if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_BAUXITE)) return "bauxite";
            if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_LEAD_ZINC)) return "lead_zinc";
            if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_QUARTZ)) return "quartz";
            if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_TITANIUM)) return "titanium";
            if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_TUNGSTEN)) return "tungsten";
            if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_ORE_URANIUM)) return "uranium";
            return ClassifyOreKeyFromName(IndustryWorldGen.GetItemDisplayName(itemId));
        }

        private static string ClassifyOreKeyFromName(string nm)
        {
            if (string.IsNullOrEmpty(nm)) return "other";
            if (nm.Contains("钛") || nm.Contains("鈦") || nm.IndexOf("Titanium", StringComparison.OrdinalIgnoreCase) >= 0) return "titanium";
            if (nm.Contains("钨") || nm.Contains("鎢") || nm.IndexOf("Tungsten", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Wolfram", StringComparison.OrdinalIgnoreCase) >= 0) return "tungsten";
            if (nm.Contains("铀") || nm.Contains("鈾") || nm.IndexOf("Uranium", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Pitchblende", StringComparison.OrdinalIgnoreCase) >= 0) return "uranium";
            if (nm.Contains("铅") || nm.Contains("鉛") || nm.Contains("锌") || nm.Contains("鋅") || nm.IndexOf("Lead", StringComparison.OrdinalIgnoreCase) >= 0) return "lead_zinc";
            if (nm.Contains("铝") || nm.Contains("鋁") || nm.IndexOf("Bauxite", StringComparison.OrdinalIgnoreCase) >= 0) return "bauxite";
            if (nm.Contains("石英") || nm.IndexOf("Quartz", StringComparison.OrdinalIgnoreCase) >= 0) return "quartz";
            if (nm.Contains("铜") || nm.Contains("銅") || nm.IndexOf("Copper", StringComparison.OrdinalIgnoreCase) >= 0) return "copper";
            if (nm.Contains("铁") || nm.Contains("鐵") || nm.IndexOf("Iron", StringComparison.OrdinalIgnoreCase) >= 0) return "iron";
            if (nm.Contains("盐") || nm.Contains("鹽") || nm.Contains("硫") || nm.IndexOf("Salt", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Sulfur", StringComparison.OrdinalIgnoreCase) >= 0) return "salt_sulfur";
            return "other";
        }

        private static bool DoesItemIdMatchFilter(int itemId, string filterKey)
        {
            return string.Equals(ClassifyOreKeyFromItemId(itemId), filterKey, StringComparison.Ordinal);
        }

        private static bool DoesTextMatchFilter(string txt, string filterKey)
        {
            return string.Equals(ClassifyOreKeyFromName(txt), filterKey, StringComparison.Ordinal);
        }

        private static Color GetSamplePrimaryColor(LoadedChunkSample s, out string shortTag)
        {
            string key = s.IsLive
                ? ClassifyOreKeyFromItemId(s.LiveDeposit.PrimaryItemId)
                : ClassifyOreKeyFromName(s.FallbackInfo.PrimaryText);

            for (int i = 0; i < OreFilterSpecs.Length; i++)
            {
                if (string.Equals(OreFilterSpecs[i].Key, key, StringComparison.Ordinal))
                {
                    shortTag = IndustryL10n.L(OreFilterSpecs[i].ShortZh, OreFilterSpecs[i].ShortEn);
                    return OreFilterSpecs[i].Tint;
                }
            }
            shortTag = IndustryL10n.L("矿", "Ore");
            return new Color(0.851f, 0.502f, 0.161f, 1f);
        }

        // --- Zero-GUI.DrawTexture / Zero-RectOffset Styling & Rendering Helpers ---

        private static Texture2D MakeSolidTex(Color c)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Point;
            Color32 c32 = (Color32)c;
            t.SetPixels32(new[] { c32, c32, c32, c32 });
            t.Apply(false, false);
            return t;
        }

        private static GUIStyle GetSolidStyle(Color col)
        {
            // Quantize to 6-bit per channel so hover/alpha variations never leak textures endlessly
            Color32 c32 = (Color32)col;
            uint key = ((uint)(c32.r >> 2) << 18) | ((uint)(c32.g >> 2) << 12) | ((uint)(c32.b >> 2) << 6) | (uint)(c32.a >> 2);
            if (_solidStyleCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            if (_solidStyleCache.Count > 256)
            {
                _solidStyleCache.Clear();
            }

            Color qCol = new Color((c32.r >> 2) / 63f, (c32.g >> 2) / 63f, (c32.b >> 2) / 63f, (c32.a >> 2) / 63f);
            var st = MakeBoxStyle(MakeSolidTex(qCol));
            _solidStyleCache[key] = st;
            return st;
        }

        private static void DrawSolidRect(Rect r, Color col)
        {
            if (r.width <= 0.1f || r.height <= 0.1f) return;
            GUI.Box(r, GUIContent.none, GetSolidStyle(col));
        }

        private static void DrawRectBorder(Rect r, Color col, float thickness)
        {
            if (r.width <= 0.5f || r.height <= 0.5f) return;
            float t = Mathf.Max(1f, thickness);
            GUIStyle st = GetSolidStyle(col);
            GUI.Box(new Rect(r.x, r.y, r.width, t), GUIContent.none, st);
            GUI.Box(new Rect(r.x, r.yMax - t, r.width, t), GUIContent.none, st);
            GUI.Box(new Rect(r.x, r.y, t, r.height), GUIContent.none, st);
            GUI.Box(new Rect(r.xMax - t, r.y, t, r.height), GUIContent.none, st);
        }

        private static GUIStyle MakeBoxStyle(Texture2D bg)
        {
            var s = new GUIStyle(GUI.skin.box);
            s.normal.background = bg;
            s.hover.background = bg;
            s.active.background = bg;
            s.focused.background = bg;
            return s;
        }

        private static void ZeroPad(GUIStyle s, TextAnchor align, bool wrap)
        {
            s.padding.top = 0;
            s.padding.bottom = 0;
            s.padding.left = 0;
            s.padding.right = 0;
            s.margin.top = 0;
            s.margin.bottom = 0;
            s.alignment = align;
            s.wordWrap = wrap;
        }

        private static GUIStyle MakeLabelStyle(int fontSize, Color col, TextAnchor align, bool wrap)
        {
            var s = new GUIStyle(GUI.skin.label);
            s.font = _uiFont;
            s.fontSize = fontSize;
            s.normal.textColor = col;
            ZeroPad(s, align, wrap);
            return s;
        }

        private static void EnsureStyles()
        {
            if (_stylesReady && _stPanel != null) return;
            _stylesReady = true;

            try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
            if (_uiFont == null) _uiFont = GUI.skin.font;

            _stPanel = MakeBoxStyle(MakeSolidTex(new Color(0.068f, 0.070f, 0.076f, 0.94f)));
            _stCard = MakeBoxStyle(MakeSolidTex(new Color(0.115f, 0.118f, 0.128f, 0.96f)));
            _stHeader = MakeBoxStyle(MakeSolidTex(new Color(0.145f, 0.148f, 0.158f, 1.0f)));
            _stAmber = MakeBoxStyle(MakeSolidTex(new Color(0.851f, 0.502f, 0.161f, 1.0f)));
            _stBorder = MakeBoxStyle(MakeSolidTex(new Color(0.32f, 0.28f, 0.22f, 0.90f)));
            _stBarBg = MakeBoxStyle(MakeSolidTex(new Color(0.05f, 0.05f, 0.055f, 1f)));
            _stBarGreen = MakeBoxStyle(MakeSolidTex(new Color(0.24f, 0.78f, 0.44f, 1f)));
            _stBarYellow = MakeBoxStyle(MakeSolidTex(new Color(0.94f, 0.70f, 0.18f, 1f)));
            _stBarRed = MakeBoxStyle(MakeSolidTex(new Color(0.92f, 0.26f, 0.22f, 1f)));

            var btnNormal = MakeSolidTex(new Color(0.18f, 0.19f, 0.21f, 1f));
            var btnHover = MakeSolidTex(new Color(0.32f, 0.28f, 0.22f, 1f));
            var btnPrimary = MakeSolidTex(new Color(0.82f, 0.48f, 0.14f, 1f));
            var btnPriHover = MakeSolidTex(new Color(0.92f, 0.56f, 0.18f, 1f));

            _stBtn = new GUIStyle(GUI.skin.button);
            _stBtn.font = _uiFont;
            _stBtn.fontSize = 12;
            _stBtn.normal.background = btnNormal;
            _stBtn.hover.background = btnHover;
            _stBtn.active.background = btnNormal;
            _stBtn.normal.textColor = new Color(0.92f, 0.92f, 0.90f, 1f);
            _stBtn.hover.textColor = Color.white;
            ZeroPad(_stBtn, TextAnchor.MiddleCenter, false);

            _stBtnPrimary = new GUIStyle(GUI.skin.button);
            _stBtnPrimary.font = _uiFont;
            _stBtnPrimary.fontSize = 12;
            _stBtnPrimary.normal.background = btnPrimary;
            _stBtnPrimary.hover.background = btnPriHover;
            _stBtnPrimary.active.background = btnPrimary;
            _stBtnPrimary.normal.textColor = new Color(0.07f, 0.07f, 0.07f, 1f);
            _stBtnPrimary.hover.textColor = Color.black;
            ZeroPad(_stBtnPrimary, TextAnchor.MiddleCenter, false);

            _stTitle = MakeLabelStyle(14, new Color(0.96f, 0.74f, 0.34f, 1f), TextAnchor.MiddleLeft, false);
            _stLabel = MakeLabelStyle(12, new Color(0.90f, 0.90f, 0.88f, 1f), TextAnchor.UpperLeft, true);
            _stLabelSingle = MakeLabelStyle(12, new Color(0.92f, 0.92f, 0.90f, 1f), TextAnchor.MiddleLeft, false);
            _stMuted = MakeLabelStyle(11, new Color(0.68f, 0.69f, 0.72f, 1f), TextAnchor.UpperLeft, true);
            _stMutedSingle = MakeLabelStyle(11, new Color(0.72f, 0.73f, 0.76f, 1f), TextAnchor.MiddleLeft, false);
            _stGoodSingle = MakeLabelStyle(12, new Color(0.45f, 0.92f, 0.56f, 1f), TextAnchor.MiddleLeft, false);
            _stWarnSingle = MakeLabelStyle(12, new Color(0.96f, 0.74f, 0.25f, 1f), TextAnchor.MiddleLeft, false);
            _stBadSingle = MakeLabelStyle(12, new Color(0.98f, 0.38f, 0.30f, 1f), TextAnchor.MiddleLeft, false);
            _stChunkCenterTag = MakeLabelStyle(11, new Color(0.98f, 0.98f, 0.96f, 1f), TextAnchor.MiddleCenter, false);
        }

        private static Sprite GetItemSpriteSafe(int itemId)
        {
            if (itemId < 0) return null;
            if (IndustryCatalog.ItemsById.TryGetValue(itemId, out var d) && d?.Sprite != null)
                return d.Sprite;
            try
            {
                var im = ItemManager.instance;
                if (im != null) return im.GetItemSprite(itemId);
            }
            catch { }
            return null;
        }

        private static GUIStyle GetIconStyle(Sprite sp, out Texture2D drawTex)
        {
            drawTex = null;
            if (sp == null || sp.texture == null) return null;
            IntPtr ptr = sp.Pointer;
            if (ptr == IntPtr.Zero) ptr = sp.texture.Pointer;
            if (_iconStyleCache.TryGetValue(ptr, out var cached) && cached != null &&
                _iconTexBySpritePtr.TryGetValue(ptr, out var cachedTex) && cachedTex != null)
            {
                drawTex = cachedTex;
                return cached;
            }

            Texture2D src = sp.texture;
            Texture2D finalTex = src;
            Rect tr = sp.textureRect;
            if (tr.width >= 1f && tr.height >= 1f &&
                (tr.width < src.width - 1.5f || tr.height < src.height - 1.5f))
            {
                if (!_croppedSpriteTexCache.TryGetValue(ptr, out finalTex) || finalTex == null)
                {
                    int rw = Mathf.Clamp(Mathf.RoundToInt(tr.width), 4, 256);
                    int rh = Mathf.Clamp(Mathf.RoundToInt(tr.height), 4, 256);
                    var prev = RenderTexture.active;
                    var rt = RenderTexture.GetTemporary(rw, rh, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 1);
                    try
                    {
                        Vector2 scale = new Vector2(tr.width / src.width, tr.height / src.height);
                        Vector2 offset = new Vector2(tr.x / src.width, tr.y / src.height);
                        Graphics.Blit(src, rt, scale, offset);
                        RenderTexture.active = rt;
                        var cropped = new Texture2D(rw, rh, TextureFormat.RGBA32, false);
                        cropped.hideFlags = HideFlags.HideAndDontSave;
                        cropped.filterMode = FilterMode.Point;
                        cropped.ReadPixels(new Rect(0, 0, rw, rh), 0, 0, false);
                        cropped.Apply(false, false);
                        finalTex = cropped;
                        _croppedSpriteTexCache[ptr] = finalTex;
                    }
                    catch
                    {
                        finalTex = src;
                    }
                    finally
                    {
                        RenderTexture.active = prev;
                        RenderTexture.ReleaseTemporary(rt);
                    }
                }
            }

            var st = MakeBoxStyle(finalTex);
            _iconStyleCache[ptr] = st;
            _iconTexBySpritePtr[ptr] = finalTex;
            drawTex = finalTex;
            return st;
        }

        private static void DrawCompactIcon(Rect slot, Sprite sp, bool drawBg)
        {
            if (drawBg)
            {
                GUI.Box(slot, GUIContent.none, _stBorder);
                GUI.Box(new Rect(slot.x + 1f, slot.y + 1f, slot.width - 2f, slot.height - 2f), GUIContent.none, _stBarBg);
            }
            var st = GetIconStyle(sp, out var tex);
            if (st == null || tex == null) return;
            float tw = Mathf.Max(1f, tex.width);
            float th = Mathf.Max(1f, tex.height);
            float pad = drawBg ? 3f : 1f;
            float availW = Mathf.Max(6f, slot.width - pad * 2f);
            float availH = Mathf.Max(6f, slot.height - pad * 2f);
            float scale = Mathf.Min(availW / tw, availH / th);
            float dw = tw * scale;
            float dh = th * scale;
            Rect ir = new Rect(slot.x + (slot.width - dw) * 0.5f, slot.y + (slot.height - dh) * 0.5f, dw, dh);
            GUI.Box(ir, GUIContent.none, st);
        }
    }
}
