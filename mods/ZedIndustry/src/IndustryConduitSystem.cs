using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace ZedIndustry
{
    internal enum ConduitKind
    {
        Belt = 0,
        ItemPipe = 1,
        FluidPipe = 2,
        PowerCable = 3,
    }

    internal enum ConduitPortMode
    {
        Auto = 0,
        Extract = 1,
        Insert = 2,
        Disabled = 3,
    }

    internal enum WrenchMode
    {
        LayBelt = 0,
        LayItemPipe = 1,
        LayFluidPipe = 2,
        LayPowerCable = 3,
        Configure = 4,
        Dismantle = 5,
    }

    /// <summary>
    /// 通用机械风三色管网（物流管 / 输水管 / 高压电缆）× 机械动力风可视化滚轴传送带 × 全能配置扳手系统。
    /// </summary>
    internal static class IndustryConduitSystem
    {
        private readonly struct CellKey : IEquatable<CellKey>
        {
            public readonly int X;
            public readonly int Y;
            public readonly int Z;

            public CellKey(int x, int y, int z)
            {
                X = x;
                Y = y;
                Z = z;
            }

            public bool Equals(CellKey other) => X == other.X && Y == other.Y && Z == other.Z;
            public override bool Equals(object obj) => obj is CellKey other && Equals(other);
            public override int GetHashCode() => unchecked(((X * 73856093) ^ (Y * 19349663)) ^ (Z * 83492791));
        }

        private enum EndpointKind
        {
            Machine = 0,
            Chest = 1,
            Turret = 2,
            VanillaPower = 3,
        }

        private sealed class EndpointEntry
        {
            public EndpointKind Kind;
            public IntPtr Ptr;
            public TerrainObject Obj;
            public IndustryMachineDef Def;
            public MachineStateRecord Rec;
            public DeployableItem_Turret Turret;
            public TerrainObject_Production ProdNode;
            public ProductionData ProdData;
            public InventoryData InputInv;
            public InventoryData OutputInv;
            public Vector2 Center;
            public int ZLayer;
            public int MinGx;
            public int MaxGx;
            public int MinGy;
            public int MaxGy;
        }

        private static readonly int[] DirDx = { 1, 0, -1, 0 };
        private static readonly int[] DirDy = { 0, 1, 0, -1 };

        private static int OppositeDir(int d) => (d + 2) & 3;

        private static readonly Dictionary<CellKey, ConduitCellRecord>[] _cells =
        {
            new Dictionary<CellKey, ConduitCellRecord>(128),
            new Dictionary<CellKey, ConduitCellRecord>(128),
            new Dictionary<CellKey, ConduitCellRecord>(128),
            new Dictionary<CellKey, ConduitCellRecord>(128),
        };

        private static bool _cellsIndexed;
        private static bool _topologyDirty = true;
        private static bool _endpointsDirty = true;
        private static float _nextTopologyAt;
        private static float _nextEndpointAt;
        private static float _nextExtractAt;
        private static float _nextNetVisualLitAt;

        // Topological network groupings
        private static readonly Dictionary<CellKey, int> _powerNetByCell = new Dictionary<CellKey, int>(128);
        private static readonly Dictionary<CellKey, int> _fluidNetByCell = new Dictionary<CellKey, int>(128);
        private static readonly Dictionary<IntPtr, int> _powerNetByObj = new Dictionary<IntPtr, int>(64);
        private static readonly Dictionary<IntPtr, int> _fluidNetByObj = new Dictionary<IntPtr, int>(64);
        private static readonly HashSet<int> _poweredNets = new HashSet<int>();
        private static readonly HashSet<int> _pressurizedFluidNets = new HashSet<int>();
        private static readonly List<EndpointEntry> _endpoints = new List<EndpointEntry>(64);
        private static readonly Dictionary<CellKey, List<EndpointEntry>> _endpointsAtFootprintOrAdj = new Dictionary<CellKey, List<EndpointEntry>>(128);
        private static readonly Dictionary<CellKey, string> _equipmentBlockedCells = new Dictionary<CellKey, string>(128);

        private sealed class FadedEquipmentState
        {
            public TerrainObject Obj;
            public SpriteRenderer TargetSr;
            public bool IsIndustryMachine;
            public float CurAlpha = 1f;
            public float TargetAlpha = 1f;
        }

        private static readonly Dictionary<IntPtr, FadedEquipmentState> _fadedEquipments = new Dictionary<IntPtr, FadedEquipmentState>(32);
        private static readonly HashSet<IntPtr> _fadeWantedThisFrame = new HashSet<IntPtr>();
        private static readonly List<IntPtr> _fadeRemoveScratch = new List<IntPtr>(16);

        private const int MAX_TRANSIT_PER_CELL = 2;

        private readonly struct TransitCellKey : IEquatable<TransitCellKey>
        {
            public readonly int Kind;
            public readonly int X;
            public readonly int Y;
            public readonly int Z;

            public TransitCellKey(int kind, int x, int y, int z)
            {
                Kind = kind;
                X = x;
                Y = y;
                Z = z;
            }

            public bool Equals(TransitCellKey other) => Kind == other.Kind && X == other.X && Y == other.Y && Z == other.Z;
            public override bool Equals(object obj) => obj is TransitCellKey other && Equals(other);
            public override int GetHashCode() => unchecked((((Kind * 397) ^ (X * 73856093)) ^ (Y * 19349663)) ^ (Z * 83492791));
        }

        private struct TransitCellStats
        {
            public int Count;
            public int EntranceCount;
        }

        private static readonly Dictionary<TransitCellKey, TransitCellStats> _transitCellStats =
            new Dictionary<TransitCellKey, TransitCellStats>(128);
        private static bool _transitStatsValid;
        private static bool _needsInitialCoalesce;
        private static readonly Dictionary<(int kind, int gx, int gy, int z, int itemId), ConduitTransitItemRecord> _coalesceHeadMap =
            new Dictionary<(int, int, int, int, int), ConduitTransitItemRecord>(128);
        private static readonly HashSet<CellKey> _bfsVisited = new HashSet<CellKey>();
        private static readonly Queue<(ConduitCellRecord cell, int firstDir)> _bfsQueue =
            new Queue<(ConduitCellRecord, int)>(64);
        private static readonly Dictionary<(int gx, int gy, int z, int itemId), int> _pipeBfsFrameCache =
            new Dictionary<(int, int, int, int), int>(64);
        private static readonly List<RenderTransitGroup> _renderGroupPool = new List<RenderTransitGroup>(64);

        private static float _nextCoalesceAt;
        private static float _nextGroundAbsorbAt;
        private static float _nextGroundChunkSyncAt;

        private sealed class RenderTransitGroup
        {
            public int Kind;
            public int GridX;
            public int GridY;
            public int ItemId;
            public int TotalCount;
            public float SumProgress;
            public int Samples;
            public int MoveDir;
        }

        private struct TransitBadgeInfo
        {
            public Vector3 WorldPos;
            public int Count;
        }

        private static readonly Dictionary<(int kind, int gx, int gy, int itemId, int bucket), RenderTransitGroup> _renderTransitGroups =
            new Dictionary<(int, int, int, int, int), RenderTransitGroup>(64);
        private static readonly List<RenderTransitGroup> _renderTransitList = new List<RenderTransitGroup>(64);
        private static readonly List<TransitBadgeInfo> _transitBadgeQueue = new List<TransitBadgeInfo>(48);

        // Wrench runtime state
        private static WrenchMode _wrenchMode = WrenchMode.LayBelt;
        private static int _configLayerFilter = -1; // -1=Auto/All, 0..3=specific ConduitKind
        private static bool _isDraggingLine;
        private static bool _dragWaitSecondClick;
        private static bool _dragHorizontalFirst = true;
        private static int _dragStartX;
        private static int _dragStartY;
        private static int _dragStartZ;
        private static float _dragStartScreenDistCheckX;
        private static float _dragStartScreenDistCheckY;
        private static readonly List<(int x, int y, int dir)> _dragPreviewPath = new List<(int x, int y, int dir)>(64);

        private static bool _hasSelectedConfigCell;
        private static ConduitKind _selectedConfigKind;
        private static int _selectedConfigX;
        private static int _selectedConfigY;
        private static int _selectedConfigZ;
        private static int _roundRobinCursor;

        // Backpack menu injection
        private static BasicItemUI _activeMenuItemUI;
        private static GameObject _injectedWrenchBtnGo;

        // Visuals (pooled zero-GC runtime SpriteRenderers)
        private static readonly List<UnityEngine.Object> _pinnedGfx = new List<UnityEngine.Object>(96);
        private static bool _gfxReady;
        private static Sprite[] _beltFrames;
        private static Sprite[,] _pipeSprites; // [0=ItemPipe,1=FluidPipe,2=PowerCable, mask 0..15]
        private static Sprite[] _portSprites; // [0=Extract, 1=Insert, 2=Disabled]
        private static Sprite _previewArrowSprite;
        private static Sprite _previewNodeSprite;

        private static Transform _worldPoolRoot;
        private static readonly List<SpriteRenderer> _conduitSrPool = new List<SpriteRenderer>(128);
        private static readonly List<SpriteRenderer> _previewSrPool = new List<SpriteRenderer>(64);
        private static readonly List<SpriteRenderer> _transitSrPool = new List<SpriteRenderer>(64);
        private static readonly Dictionary<IntPtr, Sprite> _normalizedItemSpriteCache = new Dictionary<IntPtr, Sprite>();

        // HUD GUI styles (zero GUI.DrawTexture, zero new RectOffset!)
        private static readonly List<Rect> _hudRects = new List<Rect>(4);
        private static bool _stylesReady;
        private static Font _uiFont;
        private static GUIStyle _stPanel;
        private static GUIStyle _stBorder;
        private static GUIStyle _stHeader;
        private static GUIStyle _stAmber;
        private static GUIStyle _stBtn;
        private static GUIStyle _stBtnActive;
        private static GUIStyle _stLabel;
        private static GUIStyle _stMuted;
        private static GUIStyle _stWarn;
        private static GUIStyle _stBadgeShadow;
        private static GUIStyle _stBadgeText;

        private static void RestoreAllFadedEquipmentsImmediate()
        {
            foreach (var kv in _fadedEquipments)
            {
                var st = kv.Value;
                if (st == null) continue;
                try
                {
                    if (st.TargetSr != null)
                    {
                        Color c = st.TargetSr.color;
                        st.TargetSr.color = new Color(c.r, c.g, c.b, 1f);
                    }
                    if (st.IsIndustryMachine && st.Obj != null)
                        IndustryMachineAnimator.SetVisualAlphaMul(st.Obj, 1f);
                }
                catch { }
            }
            _fadedEquipments.Clear();
            _fadeWantedThisFrame.Clear();
            _fadeRemoveScratch.Clear();
        }

        internal static void ResetSession()
        {
            RestoreAllFadedEquipmentsImmediate();
            IndustryMachineAnimator.ClearAllVisualAlphaOverrides();
            for (int k = 0; k < 4; k++) _cells[k].Clear();
            _cellsIndexed = false;
            _topologyDirty = true;
            _endpointsDirty = true;
            _nextNetVisualLitAt = 0f;
            _nextCoalesceAt = 0f;
            _nextGroundAbsorbAt = 0f;
            _nextGroundChunkSyncAt = 0f;
            _powerNetByCell.Clear();
            _fluidNetByCell.Clear();
            _powerNetByObj.Clear();
            _fluidNetByObj.Clear();
            _poweredNets.Clear();
            _pressurizedFluidNets.Clear();
            _endpoints.Clear();
            _endpointsAtFootprintOrAdj.Clear();
            _equipmentBlockedCells.Clear();
            _renderTransitGroups.Clear();
            _renderTransitList.Clear();
            _renderGroupPool.Clear();
            _transitBadgeQueue.Clear();
            _transitCellStats.Clear();
            _transitStatsValid = false;
            _needsInitialCoalesce = false;
            _coalesceHeadMap.Clear();
            _bfsVisited.Clear();
            _bfsQueue.Clear();
            _pipeBfsFrameCache.Clear();
            CancelDragPreview(silent: true);
            _hasSelectedConfigCell = false;
            _hudRects.Clear();
            CleanupInjectedMenuButtons();
            _activeMenuItemUI = null;

            _conduitSrPool.Clear();
            _previewSrPool.Clear();
            _transitSrPool.Clear();
            _normalizedItemSpriteCache.Clear();
            if (_worldPoolRoot != null)
            {
                try { UnityEngine.Object.Destroy(_worldPoolRoot.gameObject); } catch { }
                _worldPoolRoot = null;
            }
        }

        internal static void MarkTopologyDirty()
        {
            _topologyDirty = true;
            _endpointsDirty = true;
        }

        internal static void MarkLoadedStoreNeedsCoalesce()
        {
            _needsInitialCoalesce = true;
            _transitStatsValid = false;
        }

        internal static void RebuildIndexFromStore()
        {
            _cellsIndexed = false;
            EnsureCellsIndexed();
            MarkTopologyDirty();
            _transitStatsValid = false;
            _nextNetVisualLitAt = 0f;
        }

        internal static string GetPartGuidForKindPublic(ConduitKind kind) => GetPartGuidForKind(kind);

        internal static bool IsWrenchItemId(int id)
        {
            if (id < 0) return false;
            int wid = IndustryCatalog.IdOf(IndustryCatalog.G_TOOL_CONFIG_WRENCH);
            return wid >= 0 && id == wid;
        }

        internal static bool IsWrenchItem(ItemData item)
            => item != null && IsWrenchItemId(item.itemId);

        internal static bool IsHoldingWrench(HumanCharacterController player)
        {
            if (player == null) return false;
            try { return IsWrenchItem(player.HoldingItemData ?? player.holdingItemData); }
            catch { return false; }
        }

        internal static bool IsWorldOverlayHiddenByUi(HumanCharacterController player)
        {
            if (IndustryMachineUI.IsExclusiveModalOpen || IndustryOreMapSystem.OreMapModeActive) return true;
            if (IndustryManager.IsVanillaUiBlocking()) return true;
            try
            {
                if (player != null && player.isDriving) return true;
                if (PlayerPanel._instance != null && PlayerPanel._instance.gameObject.activeInHierarchy) return true;
                if (MultipleInventoryPanel._instance != null && MultipleInventoryPanel._instance.gameObject.activeInHierarchy) return true;
                if (LootInventoryPanel._instance != null && LootInventoryPanel._instance.gameObject.activeInHierarchy) return true;
                if (PDAPanel._instance != null && PDAPanel._instance.gameObject.activeInHierarchy) return true;
            }
            catch { }
            return false;
        }

        internal static bool IsWrenchInteractionActive(HumanCharacterController player)
        {
            if (player == null || !IsHoldingWrench(player)) return false;
            return !IsWorldOverlayHiddenByUi(player);
        }

        internal static bool IsScreenPointOverOverlay(Vector2 mousePos)
        {
            if (_hudRects.Count == 0) return false;
            float guiY = Screen.height - mousePos.y;
            Vector2 pt = new Vector2(mousePos.x, guiY);
            for (int i = 0; i < _hudRects.Count; i++)
            {
                if (_hudRects[i].Contains(pt)) return true;
            }
            return false;
        }

        internal static void NotifyBeforeShowItemOptions(BasicItemUI ui)
        {
            _activeMenuItemUI = ui;
        }

        internal static void CleanupInjectedMenuButtons()
        {
            if (_injectedWrenchBtnGo == null) return;
            try
            {
                _injectedWrenchBtnGo.SetActive(false);
                _injectedWrenchBtnGo.transform.SetParent(null, false);
                UnityEngine.Object.Destroy(_injectedWrenchBtnGo);
            }
            catch { }
            _injectedWrenchBtnGo = null;
        }

        internal static void OnBeforeButtonsPanelShowButtons(Il2CppSystem.Collections.Generic.List<Button> buttonList)
        {
            CleanupInjectedMenuButtons();
            if (_activeMenuItemUI == null || !IsWrenchItem(_activeMenuItemUI.itemdata)) return;
            if (buttonList == null || buttonList.Count == 0) return;

            var wrenchItem = _activeMenuItemUI.itemdata;
            var srcInv = _activeMenuItemUI.inventoryPanel?.inventoryData;
            var player = GameController.instance?.playerCharacter;
            bool alreadyHolding = player != null && IsHoldingWrench(player);

            Button templateBtn = null;
            bool danger = false;
            for (int i = 0; i < buttonList.Count; i++)
            {
                var b = buttonList[i];
                if (b == null || !b.interactable) continue;
                var t = b.GetComponentInChildren<Text>(true);
                string txt = t != null ? (t.text ?? "").Trim() : "";
                if (txt.Length == 0 || txt.Contains("---") || txt.Contains("丢弃") || txt.Contains("丟棄") ||
                    txt.Contains("Drop") || txt.Contains("拆") || txt.Contains("Disassemble"))
                    continue;
                templateBtn = b;
                break;
            }
            if (templateBtn == null)
            {
                templateBtn = buttonList[0];
                danger = true;
            }
            if (templateBtn == null) return;

            string lbl = alreadyHolding
                ? IndustryL10n.L("收起配置扳手", "Holster Wrench")
                : IndustryL10n.L("手持配置扳手 (开始拉管/传送带)", "Equip Configurator Wrench");

            try
            {
                var btnGo = UnityEngine.Object.Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
                btnGo.name = "ZIND_WrenchEquipBtn";
                btnGo.hideFlags = HideFlags.HideAndDontSave;
                btnGo.SetActive(true);
                var btn = btnGo.GetComponent<Button>();
                if (btn == null)
                {
                    UnityEngine.Object.Destroy(btnGo);
                    return;
                }
                btn.interactable = true;
                if (danger)
                {
                    var img = btn.GetComponent<Image>();
                    if (img != null) img.color = Color.white;
                    var cb = btn.colors;
                    cb.normalColor = Color.white;
                    cb.highlightedColor = new Color(1.0f, 0.86f, 0.58f, 1f);
                    cb.pressedColor = new Color(0.86f, 0.65f, 0.30f, 1f);
                    cb.selectedColor = Color.white;
                    cb.colorMultiplier = 1f;
                    btn.colors = cb;
                }
                var label = btnGo.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.text = lbl;
                    label.color = new Color(1.00f, 0.78f, 0.28f, 1.00f);
                }
                btn.onClick = new Button.ButtonClickedEvent();
                Action act = () => ToggleEquipWrenchFromUI(wrenchItem, srcInv);
                btn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(act));
                _injectedWrenchBtnGo = btnGo;
                buttonList.Insert(0, btn);
            }
            catch { }
        }

        internal static void OnButtonsPanelClosing()
        {
            CleanupInjectedMenuButtons();
            _activeMenuItemUI = null;
        }

        internal static bool HandleDoubleClickItem(BasicItemUI ui)
        {
            if (ui == null || !IsWrenchItem(ui.itemdata)) return false;
            ToggleEquipWrenchFromUI(ui.itemdata, ui.inventoryPanel?.inventoryData);
            return true;
        }

        internal static bool HandleShortcutTriggered(ShortcutData sc)
        {
            if (sc == null) return false;
            if (!IsWrenchItemId(sc.id) && !IsWrenchItem(sc.itemData)) return false;
            var player = GameController.instance?.playerCharacter;
            if (player == null) return true;

            if (IsHoldingWrench(player))
            {
                try { player.UnEquipHoldingItem(); } catch { }
                CancelDragPreview(silent: true);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("已收起【工业配置扳手】。", "Holstered Configurator Wrench."), false);
                return true;
            }

            ItemData item = FindBestCarriedWrench(player, sc.itemData, out var srcInv);
            if (item == null)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("背包中没有可用的【工业配置扳手】！", "No Configurator Wrench found in bag!"), false);
                return true;
            }
            EquipWrenchNow(player, item, srcInv, closeBag: false);
            return true;
        }

        private static void ToggleEquipWrenchFromUI(ItemData wrenchItem, InventoryData srcInv)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null) return;
            if (IsHoldingWrench(player))
            {
                try { player.UnEquipHoldingItem(); } catch { }
                CancelDragPreview(silent: true);
                CloseMenuAndBackpack();
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("已收起【工业配置扳手】。", "Holstered Configurator Wrench."), false);
                return;
            }
            var inv = srcInv ?? player.characterData?.inventoryData;
            EquipWrenchNow(player, wrenchItem, inv, closeBag: true);
        }

        private static void CloseMenuAndBackpack()
        {
            try
            {
                var bp = ButtonsPanel._instance;
                if (bp != null && bp.gameObject.activeInHierarchy) bp.ClosePanel();
            }
            catch { }
            try
            {
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject.activeInHierarchy) pp.ClosePanel();
            }
            catch { }
        }

        private static void EquipWrenchNow(HumanCharacterController player, ItemData wrenchItem, InventoryData srcInv, bool closeBag)
        {
            if (player == null || wrenchItem == null) return;
            try
            {
                player.EquipHoldingItem(wrenchItem, srcInv ?? player.characterData?.inventoryData);
                if (closeBag) CloseMenuAndBackpack();
                IndustryMachineUI.ArmClickBlock(0.22f);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"已手持【工业配置扳手】· 当前：{GetWrenchModeName(_wrenchMode)}（左键拉设 / 右键切换模式 / [R]切换拐角）",
                    $"Equipped Wrench · Mode: {GetWrenchModeName(_wrenchMode)} (LMB lay / RMB switch / [R] flip turn)"), false);
            }
            catch { }
        }

        private static ItemData FindBestCarriedWrench(HumanCharacterController player, ItemData hint, out InventoryData sourceInv)
        {
            sourceInv = player?.characterData?.inventoryData;
            if (player?.characterData?.inventoryData == null) return null;
            if (hint != null && IsWrenchItem(hint)) return hint;
            try
            {
                var all = player.characterData.inventoryData.GetAllItemsIncludeBackpack();
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (IsWrenchItem(all[i])) return all[i];
                    }
                }
            }
            catch { }
            return null;
        }

        private static void EnsureCellsIndexed()
        {
            if (_cellsIndexed) return;
            _cellsIndexed = true;
            for (int k = 0; k < 4; k++) _cells[k].Clear();
            var store = IndustryPersistence.CurrentStore;
            if (store?.ConduitCells == null) return;
            for (int i = 0; i < store.ConduitCells.Count; i++)
            {
                var c = store.ConduitCells[i];
                if (c == null || c.Kind < 0 || c.Kind > 3) continue;
                _cells[c.Kind][new CellKey(c.GridX, c.GridY, c.ZLayer)] = c;
            }
            _topologyDirty = true;
            _endpointsDirty = true;
        }

        private static ConduitCellRecord GetCell(ConduitKind kind, int gx, int gy, int z)
        {
            EnsureCellsIndexed();
            _cells[(int)kind].TryGetValue(new CellKey(gx, gy, z), out var rec);
            return rec;
        }

        private static ConduitCellRecord AddOrGetCell(ConduitKind kind, int gx, int gy, int z, out bool created)
        {
            EnsureCellsIndexed();
            var key = new CellKey(gx, gy, z);
            if (_cells[(int)kind].TryGetValue(key, out var rec) && rec != null)
            {
                created = false;
                return rec;
            }
            created = true;
            rec = new ConduitCellRecord
            {
                Kind = (int)kind,
                GridX = gx,
                GridY = gy,
                ZLayer = z,
                Dir = 0,
                FilterItemId = -1,
            };
            _cells[(int)kind][key] = rec;
            IndustryPersistence.CurrentStore.ConduitCells.Add(rec);
            IndustryPersistence.Dirty = true;
            _topologyDirty = true;
            return rec;
        }

        private static bool RemoveCell(ConduitKind kind, int gx, int gy, int z)
        {
            EnsureCellsIndexed();
            var key = new CellKey(gx, gy, z);
            if (!_cells[(int)kind].TryGetValue(key, out var rec)) return false;
            _cells[(int)kind].Remove(key);
            IndustryPersistence.CurrentStore.ConduitCells.Remove(rec);
            IndustryPersistence.Dirty = true;
            _topologyDirty = true;
            return true;
        }

        private static string GetPartGuidForKind(ConduitKind kind) => kind switch
        {
            ConduitKind.Belt => IndustryCatalog.G_PART_CONVEYOR_BELT,
            ConduitKind.ItemPipe => IndustryCatalog.G_PART_LOGISTICS_PIPE,
            ConduitKind.FluidPipe => IndustryCatalog.G_PART_FLUID_PIPE,
            ConduitKind.PowerCable => IndustryCatalog.G_PART_POWER_CABLE,
            _ => IndustryCatalog.G_PART_CONVEYOR_BELT,
        };

        private static string GetWrenchModeName(WrenchMode m) => m switch
        {
            WrenchMode.LayBelt => IndustryL10n.L("铺·传送带", "Lay Belt"),
            WrenchMode.LayItemPipe => IndustryL10n.L("铺·物流管", "Lay Item Pipe"),
            WrenchMode.LayFluidPipe => IndustryL10n.L("铺·输水管", "Lay Fluid Pipe"),
            WrenchMode.LayPowerCable => IndustryL10n.L("铺·高压电缆", "Lay Cable"),
            WrenchMode.Configure => IndustryL10n.L("调口/转向", "Configure"),
            WrenchMode.Dismantle => IndustryL10n.L("无损快拆", "Dismantle"),
            _ => "",
        };

        private static int WorldToGridCoord(float v) => Mathf.FloorToInt(v);

        private static Vector2 GridCenter(int gx, int gy) => new Vector2(gx + 0.5f, gy + 0.5f);

        private static bool TryGetMouseWorldGrid(HumanCharacterController player, out Vector2 worldPos, out int gx, out int gy, out int z)
        {
            worldPos = Vector2.zero;
            gx = 0;
            gy = 0;
            z = player?.characterData != null ? player.characterData.zLevel : 0;
            try
            {
                var cam = CameraControl.mainCam ?? Camera.main;
                if (cam == null) return false;
                Vector3 mp = Input.mousePosition;
                mp.z = Mathf.Abs(cam.transform.position.z);
                Vector3 wp = cam.ScreenToWorldPoint(mp);
                worldPos = new Vector2(wp.x, wp.y);
                gx = WorldToGridCoord(wp.x);
                gy = WorldToGridCoord(wp.y);
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static void CancelDragPreview(bool silent)
        {
            bool was = _isDraggingLine;
            _isDraggingLine = false;
            _dragWaitSecondClick = false;
            _dragPreviewPath.Clear();
            if (was && !silent)
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("已取消当前拉线预览。", "Cancelled line placement."), false);
        }

        internal static bool TryHandleMouseDown(HumanCharacterController player, int mouseIndex)
        {
            if (!IsWrenchInteractionActive(player)) return false;
            if (IsScreenPointOverOverlay(Input.mousePosition)) return true;

            if (mouseIndex == 1)
            {
                if (_isDraggingLine)
                {
                    CancelDragPreview(silent: false);
                }
                else
                {
                    _wrenchMode = (WrenchMode)(((int)_wrenchMode + 1) % 6);
                    _hasSelectedConfigCell = false;
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"扳手模式切换 -> 【{GetWrenchModeName(_wrenchMode)}】",
                        $"Wrench Mode -> [{GetWrenchModeName(_wrenchMode)}]"), false);
                }
                return true;
            }

            if (mouseIndex != 0) return true;
            if (!TryGetMouseWorldGrid(player, out var worldPos, out int gx, out int gy, out int z)) return true;

            if (_wrenchMode <= WrenchMode.LayPowerCable)
            {
                if (!_isDraggingLine)
                {
                    _isDraggingLine = true;
                    _dragWaitSecondClick = false;
                    _dragStartX = gx;
                    _dragStartY = gy;
                    _dragStartZ = z;
                    _dragStartScreenDistCheckX = Input.mousePosition.x;
                    _dragStartScreenDistCheckY = Input.mousePosition.y;
                    RebuildDragPreview(gx, gy);
                }
                else
                {
                    CommitDragLine(player, (ConduitKind)(int)_wrenchMode, gx, gy, z);
                    _isDraggingLine = false;
                    _dragWaitSecondClick = false;
                    _dragPreviewPath.Clear();
                }
                return true;
            }

            if (_wrenchMode == WrenchMode.Configure)
            {
                HandleConfigureClick(player, worldPos, gx, gy, z);
                return true;
            }

            if (_wrenchMode == WrenchMode.Dismantle)
            {
                HandleDismantleClick(player, worldPos, gx, gy, z);
                return true;
            }

            return true;
        }

        internal static bool TryHandleMouseHold(HumanCharacterController player, int mouseIndex)
        {
            return IsWrenchInteractionActive(player) && (mouseIndex == 0 || mouseIndex == 1);
        }

        internal static bool TryHandleMouseUp(HumanCharacterController player, int mouseIndex)
        {
            if (!IsWrenchInteractionActive(player)) return false;
            if (mouseIndex == 1) return true;
            if (mouseIndex != 0) return true;

            if (_isDraggingLine && _wrenchMode <= WrenchMode.LayPowerCable && !_dragWaitSecondClick)
            {
                float screenDrag = Vector2.Distance(
                    new Vector2(_dragStartScreenDistCheckX, _dragStartScreenDistCheckY),
                    (Vector2)Input.mousePosition);
                if (TryGetMouseWorldGrid(player, out _, out int gx, out int gy, out int z))
                {
                    // If user dragged at least 1 cell (or noticeable screen drag), commit on release;
                    // otherwise keep preview alive for convenient 2-click placement!
                    if (Mathf.Abs(gx - _dragStartX) + Mathf.Abs(gy - _dragStartY) >= 1 && screenDrag > 22f)
                    {
                        CommitDragLine(player, (ConduitKind)(int)_wrenchMode, gx, gy, z);
                        _isDraggingLine = false;
                        _dragPreviewPath.Clear();
                    }
                    else
                    {
                        _dragWaitSecondClick = true;
                    }
                }
            }
            return true;
        }

        private static void RebuildDragPreview(int endX, int endY)
        {
            _dragPreviewPath.Clear();
            int sx = _dragStartX;
            int sy = _dragStartY;
            int dx = endX - sx;
            int dy = endY - sy;
            int total = Mathf.Abs(dx) + Mathf.Abs(dy);
            if (total > 63)
            {
                // Clamp L-shape length cleanly to 64 cells max
                int rem = 63;
                if (_dragHorizontalFirst)
                {
                    int ax = Mathf.Min(Mathf.Abs(dx), rem);
                    endX = sx + (dx >= 0 ? ax : -ax);
                    rem -= ax;
                    int ay = Mathf.Min(Mathf.Abs(dy), rem);
                    endY = sy + (dy >= 0 ? ay : -ay);
                }
                else
                {
                    int ay = Mathf.Min(Mathf.Abs(dy), rem);
                    endY = sy + (dy >= 0 ? ay : -ay);
                    rem -= ay;
                    int ax = Mathf.Min(Mathf.Abs(dx), rem);
                    endX = sx + (dx >= 0 ? ax : -ax);
                }
            }

            int cx = sx, cy = sy;
            var raw = new List<(int x, int y)>(64);
            raw.Add((cx, cy));

            void StepX()
            {
                int step = endX > cx ? 1 : -1;
                while (cx != endX && raw.Count < 64)
                {
                    cx += step;
                    raw.Add((cx, cy));
                }
            }
            void StepY()
            {
                int step = endY > cy ? 1 : -1;
                while (cy != endY && raw.Count < 64)
                {
                    cy += step;
                    raw.Add((cx, cy));
                }
            }

            if (_dragHorizontalFirst) { StepX(); StepY(); }
            else { StepY(); StepX(); }

            int lastDir = 0;
            for (int i = 0; i < raw.Count; i++)
            {
                int dir = lastDir;
                if (i + 1 < raw.Count)
                {
                    int nx = raw[i + 1].x - raw[i].x;
                    int ny = raw[i + 1].y - raw[i].y;
                    dir = DeltaToDir(nx, ny, lastDir);
                    lastDir = dir;
                }
                else if (raw.Count == 1)
                {
                    dir = InferPlayerLookDir();
                }
                _dragPreviewPath.Add((raw[i].x, raw[i].y, dir));
            }
        }

        private static int DeltaToDir(int dx, int dy, int fallback)
        {
            if (dx > 0) return 0;
            if (dy > 0) return 1;
            if (dx < 0) return 2;
            if (dy < 0) return 3;
            return fallback;
        }

        private static int InferPlayerLookDir()
        {
            try
            {
                var player = GameController.instance?.playerCharacter;
                if (player == null) return 0;
                var cam = CameraControl.mainCam ?? Camera.main;
                if (cam == null) return 0;
                Vector3 mp = Input.mousePosition;
                mp.z = Mathf.Abs(cam.transform.position.z);
                Vector2 wp = cam.ScreenToWorldPoint(mp);
                Vector2 diff = wp - (Vector2)player.transform.position;
                if (Mathf.Abs(diff.x) >= Mathf.Abs(diff.y))
                    return diff.x >= 0f ? 0 : 2;
                return diff.y >= 0f ? 1 : 3;
            }
            catch
            {
                return 0;
            }
        }

        private static int CountCarriedItemByGuid(HumanCharacterController player, string guid)
        {
            int itemId = IndustryCatalog.IdOf(guid);
            if (itemId < 0 || player?.characterData?.inventoryData == null) return 0;
            int sum = 0;
            try
            {
                var all = player.characterData.inventoryData.GetAllItemsIncludeBackpack();
                if (all != null)
                {
                    for (int i = 0; i < all.Count; i++)
                    {
                        var it = all[i];
                        if (it != null && it.itemId == itemId)
                            sum += Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    }
                }
            }
            catch { }
            return sum;
        }

        private static bool ConsumeOneFromBag(HumanCharacterController player, int itemId)
        {
            if (player == null || itemId < 0) return false;
            try
            {
                if (player.HasItem(itemId, 1))
                {
                    player.RemoveItemsFromCharacter(itemId, 1);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static void CommitDragLine(HumanCharacterController player, ConduitKind kind, int endX, int endY, int z)
        {
            RebuildDragPreview(endX, endY);
            if (_dragPreviewPath.Count == 0) return;

            EnsureCellsIndexed();
            _endpointsDirty = true;
            EnsureEndpointsFresh();

            // Single-cell click on an existing Belt rotates it cleanly without spending extra belt items!
            if (_dragPreviewPath.Count == 1 && kind == ConduitKind.Belt)
            {
                var single = _dragPreviewPath[0];
                var existing = GetCell(ConduitKind.Belt, single.x, single.y, z);
                if (existing != null)
                {
                    if (IndustryNetSync.IsClientOnly)
                    {
                        IndustryNetSync.ClientSendConduitConfig(0, ConduitKind.Belt, single.x, single.y, z, 0);
                        return;
                    }
                    existing.Dir = (existing.Dir + 1) & 3;
                    IndustryPersistence.Dirty = true;
                    _topologyDirty = true;
                    if (IndustryNetSync.IsHost)
                        IndustryNetSync.NotifyCellUpsert(new[] { existing });
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"传送带已顺时针旋转 -> {GetDirName(existing.Dir)}",
                        $"Belt rotated -> {GetDirName(existing.Dir)}"), false);
                    return;
                }
            }

            if (_dragPreviewPath.Count == 1)
            {
                var single = _dragPreviewPath[0];
                if (IsCellBlockedByEquipment(single.x, single.y, z, out string singleBlk))
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"【{singleBlk}】占地内禁止铺设管线！请贴着设备边缘格子铺设连接。",
                        $"Cannot lay conduits inside [{singleBlk}]! Place along its outer edge."), false);
                    return;
                }
            }

            string partGuid = GetPartGuidForKind(kind);
            int partId = IndustryCatalog.IdOf(partGuid);
            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
            int avail = freeBuild ? int.MaxValue : CountCarriedItemByGuid(player, partGuid);

            if (IndustryNetSync.IsClientOnly)
            {
                int clientNew = 0;
                int clientUpd = 0;
                int clientMiss = 0;
                int clientSkippedBlocked = 0;
                var sendList = new List<(int x, int y, int dir)>(_dragPreviewPath.Count);

                for (int i = 0; i < _dragPreviewPath.Count; i++)
                {
                    var step = _dragPreviewPath[i];
                    if (IsCellBlockedByEquipment(step.x, step.y, z, out _))
                    {
                        clientSkippedBlocked++;
                        continue;
                    }
                    var old = GetCell(kind, step.x, step.y, z);
                    if (old == null)
                    {
                        if (!freeBuild)
                        {
                            if (avail <= 0 || !ConsumeOneFromBag(player, partId))
                            {
                                clientMiss = _dragPreviewPath.Count - i;
                                break;
                            }
                            avail--;
                        }
                        clientNew++;
                        sendList.Add(step);
                    }
                    else
                    {
                        clientUpd++;
                        sendList.Add(step);
                    }
                }

                if (clientNew == 0 && clientUpd == 0 && clientSkippedBlocked > 0)
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        "整条路径均与设备占地重叠，已拦截！请贴着设备边缘铺设。",
                        "All cells overlap equipment footprint! Place along equipment outer edges."), false);
                    return;
                }

                try { GameController.instance?.RefreshInventoryPanels(); } catch { }
                if (sendList.Count > 0)
                    IndustryNetSync.ClientSendConduitLay(kind, z, freeBuild, clientNew, sendList);

                string cpName = IndustryWorldGen.GetItemDisplayName(partId);
                string skipCn = clientSkippedBlocked > 0 ? $"（自动跳过设备占地 {clientSkippedBlocked} 格）" : "";
                string skipEn = clientSkippedBlocked > 0 ? $" (skipped {clientSkippedBlocked} blocked)" : "";
                if (clientMiss > 0)
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"【{cpName}】材料不足！已申请铺设 {clientNew} 节，还差 {clientMiss} 节{skipCn}。",
                        $"Short on [{cpName}]! Laying {clientNew}, need {clientMiss} more{skipEn}."), false);
                }
                else if (clientNew > 0)
                {
                    string fbCn = freeBuild ? "[免费建造] " : "";
                    string fbEn = freeBuild ? "[Free Build] " : "";
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"{fbCn}已铺设 {clientNew} 节【{cpName}】" + (clientUpd > 0 ? $"（沿线对齐 {clientUpd} 节）" : "") + skipCn,
                        $"{fbEn}Laid {clientNew}x [{cpName}]" + (clientUpd > 0 ? $" (+{clientUpd} aligned)" : "") + skipEn), false);
                }
                else if (clientUpd > 0 && kind == ConduitKind.Belt)
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L($"已重新对齐 {clientUpd} 节传送带流向{skipCn}。", $"Aligned {clientUpd} belt cells{skipEn}."), false);
                }
                return;
            }

            int placedNew = 0;
            int updatedOld = 0;
            int missing = 0;
            int skippedBlocked = 0;
            var changed = new List<ConduitCellRecord>(_dragPreviewPath.Count);
            ConduitCellRecord firstCell = null;
            ConduitCellRecord lastCell = null;

            for (int i = 0; i < _dragPreviewPath.Count; i++)
            {
                var step = _dragPreviewPath[i];
                if (IsCellBlockedByEquipment(step.x, step.y, z, out _))
                {
                    skippedBlocked++;
                    continue;
                }
                var old = GetCell(kind, step.x, step.y, z);
                if (old == null)
                {
                    if (!freeBuild)
                    {
                        if (avail <= 0)
                        {
                            missing = _dragPreviewPath.Count - i;
                            break;
                        }
                        if (!ConsumeOneFromBag(player, partId))
                        {
                            missing = _dragPreviewPath.Count - i;
                            break;
                        }
                        avail--;
                    }
                    var rec = AddOrGetCell(kind, step.x, step.y, z, out _);
                    rec.Dir = step.dir;
                    changed.Add(rec);
                    placedNew++;
                    if (firstCell == null) firstCell = rec;
                    lastCell = rec;
                }
                else
                {
                    if (kind == ConduitKind.Belt)
                    {
                        old.Dir = step.dir;
                        IndustryPersistence.Dirty = true;
                        changed.Add(old);
                    }
                    updatedOld++;
                    if (firstCell == null) firstCell = old;
                    lastCell = old;
                }
            }

            if (placedNew == 0 && updatedOld == 0 && skippedBlocked > 0)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "整条路径均与设备占地重叠，已拦截！请贴着设备边缘铺设。",
                    "All cells overlap equipment footprint! Place along equipment outer edges."), false);
                return;
            }

            // Smart auto-port assignment at endpoints for Belts and ItemPipes
            if (kind == ConduitKind.Belt || kind == ConduitKind.ItemPipe)
            {
                if (firstCell != null && AutoAssignEndpointPort(firstCell, preferExtract: true) && !changed.Contains(firstCell))
                    changed.Add(firstCell);
                if (lastCell != null && (_dragPreviewPath.Count > 1 || firstCell != lastCell))
                {
                    if (AutoAssignEndpointPort(lastCell, preferExtract: false) && !changed.Contains(lastCell))
                        changed.Add(lastCell);
                }
                else if (lastCell != null)
                {
                    if (AutoAssignEndpointPort(lastCell, preferExtract: true, allowBoth: true) && !changed.Contains(lastCell))
                        changed.Add(lastCell);
                }
            }

            if (IndustryNetSync.IsHost && changed.Count > 0)
                IndustryNetSync.NotifyCellUpsert(changed);

            try { GameController.instance?.RefreshInventoryPanels(); } catch { }
            _topologyDirty = true;

            string pName = IndustryWorldGen.GetItemDisplayName(partId);
            string hostSkipCn = skippedBlocked > 0 ? $"（自动跳过设备占地 {skippedBlocked} 格）" : "";
            string hostSkipEn = skippedBlocked > 0 ? $" (skipped {skippedBlocked} blocked)" : "";
            if (missing > 0)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"【{pName}】材料不足！已新铺 {placedNew} 节，还差 {missing} 节{hostSkipCn}。",
                    $"Short on [{pName}]! Placed {placedNew}, need {missing} more{hostSkipEn}."), false);
            }
            else if (placedNew > 0)
            {
                string freeTagCn = freeBuild ? "[免费建造] " : "";
                string freeTagEn = freeBuild ? "[Free Build] " : "";
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"{freeTagCn}已铺设 {placedNew} 节【{pName}】" + (updatedOld > 0 ? $"（沿线对齐 {updatedOld} 节）" : "") + hostSkipCn,
                    $"{freeTagEn}Laid {placedNew}x [{pName}]" + (updatedOld > 0 ? $" (+{updatedOld} aligned)" : "") + hostSkipEn), false);
            }
            else if (updatedOld > 0 && kind == ConduitKind.Belt)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L($"已重新对齐 {updatedOld} 节传送带流向{hostSkipCn}。", $"Aligned {updatedOld} belt cells{hostSkipEn}."), false);
            }
        }

        internal static void HostApplyLayConduits(
            int senderPid, ConduitKind kind, int z, bool freeBuild,
            List<(int x, int y, int dir)> cells,
            List<ConduitCellRecord> outChanged, out int placedNew, out int duplicateRefund)
        {
            placedNew = 0;
            duplicateRefund = 0;
            outChanged.Clear();
            if (cells == null || cells.Count == 0) return;

            EnsureCellsIndexed();
            _endpointsDirty = true;
            EnsureEndpointsFresh();

            ConduitCellRecord firstCell = null;
            ConduitCellRecord lastCell = null;

            for (int i = 0; i < cells.Count; i++)
            {
                var step = cells[i];
                if (IsCellBlockedByEquipment(step.x, step.y, z, out _))
                    continue;
                var old = GetCell(kind, step.x, step.y, z);
                if (old == null)
                {
                    var rec = AddOrGetCell(kind, step.x, step.y, z, out _);
                    rec.Dir = step.dir & 3;
                    outChanged.Add(rec);
                    placedNew++;
                    if (firstCell == null) firstCell = rec;
                    lastCell = rec;
                }
                else
                {
                    if (kind == ConduitKind.Belt && old.Dir != (step.dir & 3))
                    {
                        old.Dir = step.dir & 3;
                        IndustryPersistence.Dirty = true;
                        outChanged.Add(old);
                    }
                    if (firstCell == null) firstCell = old;
                    lastCell = old;
                }
            }

            if (kind == ConduitKind.Belt || kind == ConduitKind.ItemPipe)
            {
                if (firstCell != null && AutoAssignEndpointPort(firstCell, preferExtract: true) && !outChanged.Contains(firstCell))
                    outChanged.Add(firstCell);
                if (lastCell != null && (cells.Count > 1 || firstCell != lastCell))
                {
                    if (AutoAssignEndpointPort(lastCell, preferExtract: false) && !outChanged.Contains(lastCell))
                        outChanged.Add(lastCell);
                }
                else if (lastCell != null)
                {
                    if (AutoAssignEndpointPort(lastCell, preferExtract: true, allowBoth: true) && !outChanged.Contains(lastCell))
                        outChanged.Add(lastCell);
                }
            }

            _topologyDirty = true;
        }

        private static bool AutoAssignEndpointPort(ConduitCellRecord cell, bool preferExtract, bool allowBoth = false)
        {
            if (cell == null) return false;
            bool changed = false;
            for (int d = 0; d < 4; d++)
            {
                int nx = cell.GridX + DirDx[d];
                int ny = cell.GridY + DirDy[d];
                var eps = FindEndpointsInCell(nx, ny, cell.ZLayer);
                if (eps == null || eps.Count == 0) continue;
                bool hasOtherConduit = GetCell((ConduitKind)cell.Kind, nx, ny, cell.ZLayer) != null;
                if (hasOtherConduit) continue;

                bool canOut = false, canIn = false;
                for (int e = 0; e < eps.Count; e++)
                {
                    var ep = eps[e];
                    if (ep.Kind == EndpointKind.VanillaPower) continue;
                    if (ep.OutputInv != null) canOut = true;
                    if (ep.InputInv != null || ep.Kind == EndpointKind.Turret) canIn = true;
                }

                if (preferExtract && canOut && GetPortMode(cell, d) == ConduitPortMode.Auto)
                {
                    SetPortMode(cell, d, ConduitPortMode.Extract);
                    changed = true;
                    if (!allowBoth) break;
                }
                else if (!preferExtract && canIn && GetPortMode(cell, d) == ConduitPortMode.Auto)
                {
                    SetPortMode(cell, d, ConduitPortMode.Insert);
                    changed = true;
                    if (!allowBoth) break;
                }
            }
            return changed;
        }

        private static string GetDirName(int dir) => dir switch
        {
            0 => IndustryL10n.L("右 (+X)", "East (+X)"),
            1 => IndustryL10n.L("上 (+Y)", "North (+Y)"),
            2 => IndustryL10n.L("左 (-X)", "West (-X)"),
            3 => IndustryL10n.L("下 (-Y)", "South (-Y)"),
            _ => "",
        };

        private static string GetPortModeName(ConduitPortMode mode) => mode switch
        {
            ConduitPortMode.Auto => IndustryL10n.L("自动", "Auto"),
            ConduitPortMode.Extract => IndustryL10n.L("抽出 [出]", "Extract"),
            ConduitPortMode.Insert => IndustryL10n.L("导入 [入]", "Insert"),
            ConduitPortMode.Disabled => IndustryL10n.L("断开 [封]", "Disabled"),
            _ => "Auto",
        };

        private static ConduitPortMode GetPortMode(ConduitCellRecord c, int dir)
        {
            if (c == null) return ConduitPortMode.Auto;
            int raw = dir switch { 0 => c.PortE, 1 => c.PortN, 2 => c.PortW, 3 => c.PortS, _ => 0 };
            return (ConduitPortMode)Mathf.Clamp(raw, 0, 3);
        }

        private static void SetPortMode(ConduitCellRecord c, int dir, ConduitPortMode mode)
        {
            if (c == null) return;
            int v = (int)mode;
            switch (dir)
            {
                case 0: c.PortE = v; break;
                case 1: c.PortN = v; break;
                case 2: c.PortW = v; break;
                case 3: c.PortS = v; break;
            }
            IndustryPersistence.Dirty = true;
            _topologyDirty = true;
        }

        private static ConduitCellRecord PickCellAtForEdit(int gx, int gy, int z)
        {
            if (_configLayerFilter >= 0 && _configLayerFilter <= 3)
                return GetCell((ConduitKind)_configLayerFilter, gx, gy, z);

            ConduitKind[] order = { ConduitKind.Belt, ConduitKind.ItemPipe, ConduitKind.FluidPipe, ConduitKind.PowerCable };
            for (int i = 0; i < order.Length; i++)
            {
                var c = GetCell(order[i], gx, gy, z);
                if (c != null) return c;
            }
            return null;
        }

        private static void HandleConfigureClick(HumanCharacterController player, Vector2 worldPos, int gx, int gy, int z)
        {
            EnsureCellsIndexed();
            EnsureEndpointsFresh();

            var cell = PickCellAtForEdit(gx, gy, z);
            if (cell == null)
            {
                var m = FindBuiltMachineNear(worldPos, z, 1.15f);
                if (m != null)
                {
                    var rec = IndustryPersistence.GetOrCreateMachineState(m);
                    if (rec != null)
                    {
                        if (IndustryNetSync.IsClientOnly)
                        {
                            IndustryNetSync.ClientSendPowerSwitch(m, !rec.PowerSwitchOn);
                            return;
                        }
                        rec.PowerSwitchOn = !rec.PowerSwitchOn;
                        IndustryPersistence.Dirty = true;
                        if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(m);
                        string mName = IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var md)
                            ? IndustryL10n.Pick(md.NameZh, md.NameEn)
                            : m.name;
                        ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                            $"[配置扳手] 【{mName}】电源已{(rec.PowerSwitchOn ? "开启" : "关闭")}",
                            $"[Wrench] [{mName}] Power {(rec.PowerSwitchOn ? "ON" : "OFF")}"), false);
                    }
                }
                return;
            }

            _hasSelectedConfigCell = true;
            _selectedConfigKind = (ConduitKind)cell.Kind;
            _selectedConfigX = gx;
            _selectedConfigY = gy;
            _selectedConfigZ = z;

            float lx = worldPos.x - (gx + 0.5f);
            float ly = worldPos.y - (gy + 0.5f);
            if (Mathf.Max(Mathf.Abs(lx), Mathf.Abs(ly)) >= 0.22f)
            {
                int side = Mathf.Abs(lx) >= Mathf.Abs(ly) ? (lx >= 0f ? 0 : 2) : (ly >= 0f ? 1 : 3);
                var nextMode = (ConduitPortMode)(((int)GetPortMode(cell, side) + 1) % 4);
                if (IndustryNetSync.IsClientOnly)
                {
                    IndustryNetSync.ClientSendConduitConfig(2, (ConduitKind)cell.Kind, gx, gy, z, side * 10 + (int)nextMode);
                    return;
                }
                SetPortMode(cell, side, nextMode);
                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyCellUpsert(new[] { cell });
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"[{GetConduitKindName((ConduitKind)cell.Kind)}] {GetDirName(side)}侧接口 -> {GetPortModeName(nextMode)}",
                    $"[{GetConduitKindName((ConduitKind)cell.Kind)}] {GetDirName(side)} port -> {GetPortModeName(nextMode)}"), false);
            }
            else if ((ConduitKind)cell.Kind == ConduitKind.Belt)
            {
                if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift))
                {
                    if (IndustryNetSync.IsClientOnly)
                    {
                        IndustryNetSync.ClientSendConduitConfig(1, ConduitKind.Belt, gx, gy, z, 0);
                        return;
                    }
                    var changed = new List<ConduitCellRecord>(64);
                    int flipped = ReverseConnectedBeltChain(cell, changed);
                    if (IndustryNetSync.IsHost && changed.Count > 0) IndustryNetSync.NotifyCellUpsert(changed);
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"整条传送带已一键反转方向！（共 {flipped} 节）",
                        $"Reversed belt chain direction ({flipped} cells)!"), false);
                }
                else
                {
                    if (IndustryNetSync.IsClientOnly)
                    {
                        IndustryNetSync.ClientSendConduitConfig(0, ConduitKind.Belt, gx, gy, z, 0);
                        return;
                    }
                    cell.Dir = (cell.Dir + 1) & 3;
                    IndustryPersistence.Dirty = true;
                    _topologyDirty = true;
                    if (IndustryNetSync.IsHost) IndustryNetSync.NotifyCellUpsert(new[] { cell });
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"传送带旋转 -> {GetDirName(cell.Dir)}",
                        $"Belt rotated -> {GetDirName(cell.Dir)}"), false);
                }
            }
            else
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"已选中【{GetConduitKindName((ConduitKind)cell.Kind)}】({gx},{gy})，点击格边缘可调四向接口！",
                    $"Selected [{GetConduitKindName((ConduitKind)cell.Kind)}] ({gx},{gy}); click edges to tune ports!"), false);
            }
        }

        internal static void HostApplyConfigureConduit(
            int action, ConduitKind kind, int gx, int gy, int z, int param,
            List<ConduitCellRecord> outChanged, out string toastZh, out string toastEn)
        {
            toastZh = "";
            toastEn = "";
            outChanged.Clear();
            EnsureCellsIndexed();
            var cell = GetCell(kind, gx, gy, z);
            if (cell == null) return;

            if (action == 0 && kind == ConduitKind.Belt)
            {
                cell.Dir = (cell.Dir + 1) & 3;
                IndustryPersistence.Dirty = true;
                _topologyDirty = true;
                outChanged.Add(cell);
                toastZh = $"传送带旋转 -> {GetDirName(cell.Dir)}";
                toastEn = $"Belt rotated -> {GetDirName(cell.Dir)}";
            }
            else if (action == 1 && kind == ConduitKind.Belt)
            {
                int flipped = ReverseConnectedBeltChain(cell, outChanged);
                toastZh = $"整条传送带已一键反转方向！（共 {flipped} 节）";
                toastEn = $"Reversed belt chain direction ({flipped} cells)!";
            }
            else if (action == 2)
            {
                int side = Mathf.Clamp(param / 10, 0, 3);
                var nextMode = (ConduitPortMode)Mathf.Clamp(param % 10, 0, 3);
                SetPortMode(cell, side, nextMode);
                outChanged.Add(cell);
                toastZh = $"[{GetConduitKindName(kind)}] {GetDirName(side)}侧接口 -> {GetPortModeName(nextMode)}";
                toastEn = $"[{GetConduitKindName(kind)}] {GetDirName(side)} port -> {GetPortModeName(nextMode)}";
            }
            else if (action == 3)
            {
                cell.FilterItemId = param >= 0 ? param : -1;
                IndustryPersistence.Dirty = true;
                outChanged.Add(cell);
                if (cell.FilterItemId >= 0)
                {
                    string nm = IndustryWorldGen.GetItemDisplayName(cell.FilterItemId);
                    toastZh = $"已设过滤物品：【{nm}】";
                    toastEn = $"Filter set: [{nm}]";
                }
                else
                {
                    toastZh = "已清除过滤（允许所有物品）";
                    toastEn = "Filter cleared (allow all)";
                }
            }
        }

        private static string GetConduitKindName(ConduitKind k) => k switch
        {
            ConduitKind.Belt => IndustryL10n.L("传送带", "Belt"),
            ConduitKind.ItemPipe => IndustryL10n.L("物流管", "Item Pipe"),
            ConduitKind.FluidPipe => IndustryL10n.L("输水管", "Fluid Pipe"),
            ConduitKind.PowerCable => IndustryL10n.L("高压电缆", "Power Cable"),
            _ => "",
        };

        private static int ReverseConnectedBeltChain(ConduitCellRecord start, List<ConduitCellRecord> outModified = null)
        {
            var visited = new HashSet<CellKey>();
            var q = new Queue<ConduitCellRecord>();
            var list = new List<ConduitCellRecord>(64);
            var startKey = new CellKey(start.GridX, start.GridY, start.ZLayer);
            visited.Add(startKey);
            q.Enqueue(start);
            while (q.Count > 0 && list.Count < 120)
            {
                var cur = q.Dequeue();
                list.Add(cur);
                for (int d = 0; d < 4; d++)
                {
                    if (GetPortMode(cur, d) == ConduitPortMode.Disabled) continue;
                    var nk = new CellKey(cur.GridX + DirDx[d], cur.GridY + DirDy[d], cur.ZLayer);
                    if (visited.Contains(nk)) continue;
                    var nb = GetCell(ConduitKind.Belt, nk.X, nk.Y, nk.Z);
                    if (nb == null || GetPortMode(nb, OppositeDir(d)) == ConduitPortMode.Disabled) continue;
                    visited.Add(nk);
                    q.Enqueue(nb);
                }
            }
            for (int i = 0; i < list.Count; i++)
            {
                list[i].Dir = OppositeDir(list[i].Dir);
                outModified?.Add(list[i]);
                // Also flip any transit item direction on reversed cells
                var transit = IndustryPersistence.CurrentStore.TransitItems;
                for (int t = 0; t < transit.Count; t++)
                {
                    var ti = transit[t];
                    if (ti.Kind == (int)ConduitKind.Belt && ti.GridX == list[i].GridX &&
                        ti.GridY == list[i].GridY && ti.ZLayer == list[i].ZLayer)
                    {
                        ti.MoveDir = list[i].Dir;
                        ti.Progress = 1f - Mathf.Clamp01(ti.Progress);
                    }
                }
            }
            IndustryPersistence.Dirty = true;
            return list.Count;
        }

        private static void HandleDismantleClick(HumanCharacterController player, Vector2 worldPos, int gx, int gy, int z)
        {
            EnsureCellsIndexed();
            Vector2 dropPos = player != null ? (Vector2)player.transform.position : worldPos;
            bool wholeChain = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

            var targetCell = PickCellAtForEdit(gx, gy, z);
            if (targetCell != null)
            {
                if (IndustryNetSync.IsClientOnly)
                {
                    IndustryNetSync.ClientSendConduitDismantle((ConduitKind)targetCell.Kind, gx, gy, z, wholeChain, _configLayerFilter);
                    _hasSelectedConfigCell = false;
                    return;
                }

                var refundBundle = new List<ItemData>(16);
                var removedCells = new List<(int kind, int gx, int gy, int z)>(64);
                HostApplyDismantleConduits((ConduitKind)targetCell.Kind, gx, gy, z, wholeChain, _configLayerFilter,
                    refundBundle, removedCells, out string msgZh, out string msgEn);

                for (int i = 0; i < refundBundle.Count; i++)
                    IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(refundBundle[i], dropPos);
                if (IndustryNetSync.IsHost && removedCells.Count > 0)
                    IndustryNetSync.NotifyCellRemoved(removedCells);
                if (!string.IsNullOrEmpty(msgZh))
                    ZedIndustryPlugin.ShowToast(IndustryL10n.Pick(msgZh, msgEn), true);
                _hasSelectedConfigCell = false;
                try { GameController.instance?.RefreshInventoryPanels(); } catch { }
                return;
            }

            var machine = FindBuiltMachineNear(worldPos, z, 1.25f);
            if (machine != null)
            {
                IndustryMachineRuntime.LosslessPackUpMachine(machine);
            }
        }

        internal static void HostApplyDismantleConduits(
            ConduitKind kindHint, int gx, int gy, int z, bool wholeChain, int layerFilter,
            List<ItemData> refundBundle, List<(int kind, int gx, int gy, int z)> outRemoved,
            out string toastZh, out string toastEn)
        {
            toastZh = "";
            toastEn = "";
            EnsureCellsIndexed();

            if (!wholeChain)
            {
                int removedCount = 0;
                int transitRecovered = 0;
                if (layerFilter >= 0 && layerFilter <= 3)
                {
                    if (RemoveCellAndCollectRefund((ConduitKind)layerFilter, gx, gy, z, refundBundle, outRemoved, out int tr))
                    {
                        removedCount++;
                        transitRecovered += tr;
                    }
                }
                else
                {
                    for (int k = 0; k < 4; k++)
                    {
                        if (RemoveCellAndCollectRefund((ConduitKind)k, gx, gy, z, refundBundle, outRemoved, out int tr))
                        {
                            removedCount++;
                            transitRecovered += tr;
                        }
                    }
                }
                if (removedCount > 0)
                {
                    toastZh = $"已无损拆收该格 {removedCount} 层管带" + (transitRecovered > 0 ? $"（连同 {transitRecovered} 件在途物资）" : "");
                    toastEn = $"Packed {removedCount} conduit(s)" + (transitRecovered > 0 ? $" (+{transitRecovered} items)" : "");
                }
                return;
            }

            var kind = kindHint;
            if (GetCell(kind, gx, gy, z) == null) return;
            var visited = new HashSet<CellKey>();
            var q = new Queue<CellKey>();
            var toRemove = new List<CellKey>(64);
            var sk = new CellKey(gx, gy, z);
            visited.Add(sk);
            q.Enqueue(sk);
            while (q.Count > 0 && toRemove.Count < 120)
            {
                var cur = q.Dequeue();
                toRemove.Add(cur);
                for (int d = 0; d < 4; d++)
                {
                    var nk = new CellKey(cur.X + DirDx[d], cur.Y + DirDy[d], cur.Z);
                    if (!visited.Contains(nk) && GetCell(kind, nk.X, nk.Y, nk.Z) != null)
                    {
                        visited.Add(nk);
                        q.Enqueue(nk);
                    }
                }
            }
            int trSum = 0;
            for (int i = 0; i < toRemove.Count; i++)
            {
                if (RemoveCellAndCollectRefund(kind, toRemove[i].X, toRemove[i].Y, toRemove[i].Z, refundBundle, outRemoved, out int tr))
                    trSum += tr;
            }
            if (toRemove.Count > 0)
            {
                toastZh = $"整条无损快拆完成：收回 {toRemove.Count} 节【{GetConduitKindName(kind)}】" + (trSum > 0 ? $"及 {trSum} 件货品" : "");
                toastEn = $"Dismantled entire line: {toRemove.Count}x [{GetConduitKindName(kind)}]" + (trSum > 0 ? $" + {trSum} items" : "");
            }
        }

        private static bool RemoveCellAndCollectRefund(
            ConduitKind kind, int gx, int gy, int z,
            List<ItemData> refundBundle, List<(int kind, int gx, int gy, int z)> outRemoved, out int transitRecovered)
        {
            transitRecovered = 0;
            if (!RemoveCell(kind, gx, gy, z)) return false;
            outRemoved?.Add(((int)kind, gx, gy, z));

            var im = ItemManager.instance;
            int partId = IndustryCatalog.IdOf(GetPartGuidForKind(kind));
            var pAttr = (im != null && partId >= 0) ? im.FindItemAttrById(partId) : null;
            if (im != null && pAttr != null && refundBundle != null)
            {
                var pItem = im.GetRandomDataByAttr(pAttr, false, false) ?? new ItemData();
                pItem.itemId = partId;
                pItem.itemNumberFloat = 1f;
                refundBundle.Add(pItem);
            }

            var transit = IndustryPersistence.CurrentStore.TransitItems;
            for (int i = transit.Count - 1; i >= 0; i--)
            {
                var ti = transit[i];
                if (ti.Kind == (int)kind && ti.GridX == gx && ti.GridY == gy && ti.ZLayer == z)
                {
                    if (ti.ItemId >= 0)
                    {
                        CollectTransitRecordItemData(ti, refundBundle);
                        transitRecovered += Mathf.Max(1, ti.Count);
                    }
                    transit.RemoveAt(i);
                    IndustryPersistence.Dirty = true;
                }
            }
            return true;
        }

        private static void CollectTransitRecordItemData(ConduitTransitItemRecord ti, List<ItemData> dst)
        {
            if (ti == null || ti.ItemId < 0 || dst == null) return;
            if (IndustryEnergyStorageSystem.IsPortableCellItemId(ti.ItemId) && ti.EnergyWh >= 0f)
            {
                var cell = IndustryEnergyStorageSystem.CreatePortableCellItem(ti.ItemId, ti.EnergyWh);
                if (cell != null)
                {
                    dst.Add(cell);
                    return;
                }
            }
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(ti.ItemId) : null;
            if (im == null || attr == null) return;
            if (!string.IsNullOrEmpty(ti.CoreSampleInfo))
            {
                try
                {
                    var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                    item.itemId = ti.ItemId;
                    item.itemNumberFloat = Mathf.Max(1, ti.Count);
                    item.SetProperty("zind_cs_info", ti.CoreSampleInfo);
                    dst.Add(item);
                    return;
                }
                catch { }
            }
            int maxStack = Math.Max(1, attr.stackNumber);
            int rem = Math.Max(1, ti.Count);
            while (rem > 0)
            {
                int batch = Math.Min(rem, maxStack);
                rem -= batch;
                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = ti.ItemId;
                item.itemNumberFloat = batch;
                dst.Add(item);
            }
        }

        private static TerrainObject FindBuiltMachineNear(Vector2 worldPos, int z, float radius)
        {
            var list = IndustryManager.GetLiveMachinesSnapshot();
            if (list == null) return null;
            TerrainObject best = null;
            float bestDist = radius;
            for (int i = 0; i < list.Count; i++)
            {
                var m = list[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m) || m.objectData.zLayer != z) continue;
                float d = Vector2.Distance(worldPos, m.transform.position);
                if (d <= bestDist)
                {
                    bestDist = d;
                    best = m;
                }
            }
            return best;
        }

        // =====================================================================
        // Endpoint Collection & Topology Graph (Power Cables & Fluid Pipes)
        // =====================================================================

        private static void EnsureEndpointsFresh()
        {
            float now = Time.unscaledTime;
            if (!_endpointsDirty && now < _nextEndpointAt) return;
            _endpointsDirty = false;
            _nextEndpointAt = now + 0.50f;

            _endpoints.Clear();
            _endpointsAtFootprintOrAdj.Clear();
            _equipmentBlockedCells.Clear();

            var seenPtrs = new HashSet<IntPtr>();
            var live = IndustryManager.GetLiveMachinesSnapshot();
            if (live != null)
            {
                for (int i = 0; i < live.Count; i++)
                {
                    var m = live[i];
                    if (m == null || m.objectData == null || m.isDestroyed || m.destroyedFlag || m.isLifted || m.IsLifted) continue;
                    if (!IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var def)) continue;
                    if (!seenPtrs.Add(m.Pointer)) continue;

                    Vector2 cPos = m.transform != null ? (Vector2)m.transform.position : Vector2.zero;
                    ComputeFootprintGridRange(m, def.ColliderSize, cPos, out int x0, out int x1, out int y0, out int y1);
                    if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m))
                    {
                        // Block conduit laying over unfinished blueprints WITHOUT exposing them as endpoints!
                        MarkFootprintBlocked(x0, x1, y0, y1, m.objectData.zLayer,
                            IndustryL10n.L($"{def.NameZh}(施工蓝图)", $"{def.NameEn}(Blueprint)"));
                        continue;
                    }

                    var rec = IndustryPersistence.GetOrCreateMachineState(m);
                    var ep = new EndpointEntry
                    {
                        Kind = EndpointKind.Machine,
                        Ptr = m.Pointer,
                        Obj = m,
                        Def = def,
                        Rec = rec,
                        InputInv = rec != null && IndustryMachineRuntime.MachineHasInputSlot(def) ? IndustryMachineRuntime.GetMachineInputInventory(m, def, rec) : null,
                        OutputInv = rec != null && IndustryMachineRuntime.MachineHasOutputSlot(def) ? IndustryMachineRuntime.GetMachineOutputInventory(m, def, rec) : null,
                        Center = cPos,
                        ZLayer = m.objectData.zLayer,
                        MinGx = x0,
                        MaxGx = x1,
                        MinGy = y0,
                        MaxGy = y1,
                    };
                    RegisterEndpoint(ep);
                }
            }

            // Vanilla chests & workstations via LiveInstancesForLookup
            try
            {
                var allWorld = TerrainObject.LiveInstancesForLookup;
                if (allWorld != null)
                {
                    for (int i = 0; i < allWorld.Count; i++)
                    {
                        var t = allWorld[i];
                        if (t == null || t.objectData == null || !t.isInUse || t.isDestroyed || t.destroyedFlag) continue;
                        if (t.isLifted || t.IsLifted || t.isNetUnplacedBlueprint || !t.objectData.craftFinishFlag) continue;
                        if (IndustryCatalog.IsIndustryMachineId(t.objectData.objectAttrId)) continue;
                        if (!seenPtrs.Add(t.Pointer)) continue;

                        if (!NearbyStorageLocator.IsEligible(t)) continue;
                        if (!NearbyStorageLocator.TryGetInventoryNoRoll(t, out InventoryData boxInv) || boxInv == null) continue;
                        if (boxInv.isLocked || boxInv.isPlayerInventory) continue;
                        string title = boxInv.inventoryTitleName ?? "";
                        if (title.IndexOf("粉碎", StringComparison.Ordinal) >= 0 || title.IndexOf("Grinder", StringComparison.OrdinalIgnoreCase) >= 0)
                            continue;

                        Vector2 cPos = t.transform != null ? (Vector2)t.transform.position : Vector2.zero;
                        ComputeFootprintGridRange(t, new Vector2(0.95f, 0.95f), cPos, out int x0, out int x1, out int y0, out int y1);
                        RegisterEndpoint(new EndpointEntry
                        {
                            Kind = EndpointKind.Chest,
                            Ptr = t.Pointer,
                            Obj = t,
                            InputInv = boxInv,
                            OutputInv = boxInv,
                            Center = cPos,
                            ZLayer = t.objectData.zLayer,
                            MinGx = x0,
                            MaxGx = x1,
                            MinGy = y0,
                            MaxGy = y1,
                        });
                    }
                }
            }
            catch { }

            // Vanilla ElectricGrid nodes (Generators, SolarPanels, EnergyStorage)
            try
            {
                var pm = ProductionManager.instance;
                var prodNodes = TerrainObject_Production.activeObjects_Production;
                if (pm != null && prodNodes != null)
                {
                    for (int i = 0; i < prodNodes.Count; i++)
                    {
                        var pn = prodNodes[i];
                        if (pn == null || pn.objectData == null || !pn.objectData.craftFinishFlag) continue;
                        if (!seenPtrs.Add(pn.Pointer)) continue;
                        var pd = pn.objectData.productionData ?? pm.GetProductionDataById(pn.objectData.productionObjectId);
                        if (pd == null) continue;
                        Vector2 cPos = pn.transform != null ? (Vector2)pn.transform.position : Vector2.zero;
                        ComputeFootprintGridRange(pn, new Vector2(1.0f, 1.0f), cPos, out int x0, out int x1, out int y0, out int y1);
                        RegisterEndpoint(new EndpointEntry
                        {
                            Kind = EndpointKind.VanillaPower,
                            Ptr = pn.Pointer,
                            Obj = pn,
                            ProdNode = pn,
                            ProdData = pd,
                            Center = cPos,
                            ZLayer = pn.objectData.zLayer,
                            MinGx = x0,
                            MaxGx = x1,
                            MinGy = y0,
                            MaxGy = y1,
                        });
                    }
                }
            }
            catch { }

            // Deployable Turrets
            try
            {
                var turrets = DeployableItem.ActiveDeployableItems;
                if (turrets != null)
                {
                    for (int i = 0; i < turrets.Count; i++)
                    {
                        var dItem = turrets[i];
                        if (dItem == null || dItem.isDestroyed || dItem.gameObject == null || !dItem.gameObject.activeInHierarchy) continue;
                        var tur = dItem.TryCast<DeployableItem_Turret>();
                        if (tur == null) continue;
                        if (!seenPtrs.Add(tur.Pointer)) continue;
                        int curPz = 0;
                        try { curPz = GameController.instance?.playerCharacter?.characterData?.zLevel ?? 0; } catch { }
                        Vector2 cPos = tur.transform.position;
                        int tx = WorldToGridCoord(cPos.x);
                        int ty = WorldToGridCoord(cPos.y);
                        int tz = curPz;
                        RegisterEndpoint(new EndpointEntry
                        {
                            Kind = EndpointKind.Turret,
                            Ptr = tur.Pointer,
                            Turret = tur,
                            Center = cPos,
                            ZLayer = tz,
                            MinGx = tx,
                            MaxGx = tx,
                            MinGy = ty,
                            MaxGy = ty,
                        });
                    }
                }
            }
            catch { }
        }

        private static void ComputeFootprintGridRange(TerrainObject t, Vector2 fallbackSize, Vector2 center, out int x0, out int x1, out int y0, out int y1)
        {
            Vector2 sz = fallbackSize;
            try
            {
                if (t != null && t.m_collider != null && t.m_collider.enabled)
                {
                    Bounds b = t.m_collider.bounds;
                    if (b.size.x > 0.1f && b.size.y > 0.1f)
                    {
                        x0 = WorldToGridCoord(b.min.x + 0.06f);
                        x1 = WorldToGridCoord(b.max.x - 0.06f);
                        y0 = WorldToGridCoord(b.min.y + 0.06f);
                        y1 = WorldToGridCoord(b.max.y - 0.06f);
                        return;
                    }
                }
            }
            catch { }
            float hw = Mathf.Max(0.35f, sz.x * 0.45f);
            float hh = Mathf.Max(0.35f, sz.y * 0.45f);
            x0 = WorldToGridCoord(center.x - hw);
            x1 = WorldToGridCoord(center.x + hw);
            y0 = WorldToGridCoord(center.y - hh);
            y1 = WorldToGridCoord(center.y + hh);
        }

        private static string GetBlockerDisplayName(EndpointEntry ep)
        {
            if (ep == null) return IndustryL10n.L("设备", "Equipment");
            if (ep.Kind == EndpointKind.Machine && ep.Def != null)
                return IndustryL10n.L(ep.Def.NameZh, ep.Def.NameEn);
            if (ep.Kind == EndpointKind.Turret)
                return IndustryL10n.L("防御炮台", "Turret");
            if (ep.Kind == EndpointKind.VanillaPower)
                return IndustryL10n.L("电力设施", "Power Device");
            string title = ep.InputInv?.inventoryTitleName;
            return !string.IsNullOrEmpty(title) ? title : IndustryL10n.L("储物/工台设备", "Storage / Station");
        }

        private static void MarkFootprintBlocked(int minGx, int maxGx, int minGy, int maxGy, int zLayer, string label)
        {
            string name = string.IsNullOrEmpty(label) ? IndustryL10n.L("设备", "Equipment") : label;
            for (int gx = minGx; gx <= maxGx; gx++)
            {
                for (int gy = minGy; gy <= maxGy; gy++)
                {
                    var k = new CellKey(gx, gy, zLayer);
                    if (!_equipmentBlockedCells.ContainsKey(k))
                        _equipmentBlockedCells[k] = name;
                }
            }
        }

        private static bool IsCellBlockedByEquipment(int gx, int gy, int z, out string blockerName)
        {
            EnsureEndpointsFresh();
            return _equipmentBlockedCells.TryGetValue(new CellKey(gx, gy, z), out blockerName);
        }

        private static void RegisterEndpoint(EndpointEntry ep)
        {
            _endpoints.Add(ep);
            string blkLabel = GetBlockerDisplayName(ep);
            for (int gx = ep.MinGx; gx <= ep.MaxGx; gx++)
            {
                for (int gy = ep.MinGy; gy <= ep.MaxGy; gy++)
                {
                    var k = new CellKey(gx, gy, ep.ZLayer);
                    if (!_endpointsAtFootprintOrAdj.TryGetValue(k, out var lst))
                    {
                        lst = new List<EndpointEntry>(2);
                        _endpointsAtFootprintOrAdj[k] = lst;
                    }
                    lst.Add(ep);
                    if (!_equipmentBlockedCells.ContainsKey(k))
                        _equipmentBlockedCells[k] = blkLabel;
                }
            }
        }

        private static List<EndpointEntry> FindEndpointsInCell(int gx, int gy, int z)
        {
            _endpointsAtFootprintOrAdj.TryGetValue(new CellKey(gx, gy, z), out var lst);
            return lst;
        }

        private static void EnsureTopologyFresh()
        {
            EnsureCellsIndexed();
            EnsureEndpointsFresh();
            float now = Time.unscaledTime;
            if (!_topologyDirty && now < _nextTopologyAt) return;
            _topologyDirty = false;
            _nextTopologyAt = now + 0.50f;
            _nextNetVisualLitAt = 0f;

            ComputeUnionNetworks(ConduitKind.PowerCable, _powerNetByCell, _powerNetByObj);
            ComputeUnionNetworks(ConduitKind.FluidPipe, _fluidNetByCell, _fluidNetByObj);
        }

        private static void ComputeUnionNetworks(
            ConduitKind kind,
            Dictionary<CellKey, int> netByCell,
            Dictionary<IntPtr, int> netByObj)
        {
            netByCell.Clear();
            netByObj.Clear();

            var map = _cells[(int)kind];
            if (map.Count == 0) return;

            int nextId = 1;
            var q = new Queue<CellKey>();

            foreach (var kv in map)
            {
                if (netByCell.ContainsKey(kv.Key)) continue;
                int id = nextId++;
                netByCell[kv.Key] = id;
                q.Enqueue(kv.Key);
                while (q.Count > 0)
                {
                    var curKey = q.Dequeue();
                    var curCell = map[curKey];
                    for (int d = 0; d < 4; d++)
                    {
                        if (GetPortMode(curCell, d) == ConduitPortMode.Disabled) continue;
                        var nk = new CellKey(curKey.X + DirDx[d], curKey.Y + DirDy[d], curKey.Z);
                        if (netByCell.ContainsKey(nk)) continue;
                        if (map.TryGetValue(nk, out var nCell) && GetPortMode(nCell, OppositeDir(d)) != ConduitPortMode.Disabled)
                        {
                            netByCell[nk] = id;
                            q.Enqueue(nk);
                        }
                    }
                }
            }

            // Merge conduit networks that touch the same endpoint footprint (+1-cell rim)
            var parent = new Dictionary<int, int>();
            int Find(int x)
            {
                if (!parent.TryGetValue(x, out int p)) { parent[x] = x; return x; }
                while (p != parent[p]) p = parent[p];
                int cur = x;
                while (cur != p) { int nxt = parent[cur]; parent[cur] = p; cur = nxt; }
                return p;
            }
            void Union(int a, int b)
            {
                int ra = Find(a), rb = Find(b);
                if (ra != rb) parent[rb] = ra;
            }

            for (int i = 0; i < _endpoints.Count; i++)
            {
                var ep = _endpoints[i];
                if (kind == ConduitKind.FluidPipe && ep.Kind != EndpointKind.Machine) continue;
                int firstNet = 0;
                for (int gx = ep.MinGx - 1; gx <= ep.MaxGx + 1; gx++)
                {
                    for (int gy = ep.MinGy - 1; gy <= ep.MaxGy + 1; gy++)
                    {
                        // Check footprint & orthogonal rim touching endpoints
                        bool inside = gx >= ep.MinGx && gx <= ep.MaxGx && gy >= ep.MinGy && gy <= ep.MaxGy;
                        bool corner = !inside && (gx < ep.MinGx || gx > ep.MaxGx) && (gy < ep.MinGy || gy > ep.MaxGy);
                        if (corner) continue;

                        var ck = new CellKey(gx, gy, ep.ZLayer);
                        if (!netByCell.TryGetValue(ck, out int cid)) continue;
                        if (firstNet == 0) firstNet = cid;
                        else Union(firstNet, cid);
                    }
                }
                if (firstNet != 0)
                    netByObj[ep.Ptr] = firstNet;
            }

            // Unify directly adjacent power endpoints (<= 2.25m on same zLayer) even without intermediate cable tile
            if (kind == ConduitKind.PowerCable && _endpoints.Count > 1)
            {
                int virtId = nextId;
                int EnsureEpNet(EndpointEntry ep)
                {
                    if (netByObj.TryGetValue(ep.Ptr, out int id)) return id;
                    id = virtId++;
                    parent[id] = id;
                    netByObj[ep.Ptr] = id;
                    return id;
                }

                for (int i = 0; i < _endpoints.Count; i++)
                {
                    var ea = _endpoints[i];
                    if (ea.Kind != EndpointKind.Machine && ea.Kind != EndpointKind.VanillaPower) continue;
                    for (int j = i + 1; j < _endpoints.Count; j++)
                    {
                        var eb = _endpoints[j];
                        if ((eb.Kind != EndpointKind.Machine && eb.Kind != EndpointKind.VanillaPower) || ea.ZLayer != eb.ZLayer) continue;
                        if (Vector2.Distance(ea.Center, eb.Center) <= 2.25f)
                        {
                            int na = EnsureEpNet(ea);
                            int nb = EnsureEpNet(eb);
                            Union(na, nb);
                        }
                    }
                }
            }

            if (parent.Count > 0)
            {
                var cellKeys = new List<CellKey>(netByCell.Keys);
                for (int i = 0; i < cellKeys.Count; i++)
                    netByCell[cellKeys[i]] = Find(netByCell[cellKeys[i]]);
                var objPtrs = new List<IntPtr>(netByObj.Keys);
                for (int i = 0; i < objPtrs.Count; i++)
                    netByObj[objPtrs[i]] = Find(netByObj[objPtrs[i]]);
            }
        }

        internal static bool ArePowerConnected(TerrainObject a, TerrainObject b, int zLayer)
        {
            if (a == null || b == null) return false;
            if (a.Pointer == b.Pointer) return true;
            if (Vector2.Distance(a.transform.position, b.transform.position) <= 2.15f) return true;
            EnsureTopologyFresh();
            if (_powerNetByObj.TryGetValue(a.Pointer, out int netA) &&
                _powerNetByObj.TryGetValue(b.Pointer, out int netB))
            {
                return netA == netB;
            }
            return false;
        }

        internal static int GetPowerNetId(TerrainObject obj)
        {
            if (obj == null) return -1;
            return _powerNetByObj.TryGetValue(obj.Pointer, out int id) ? id : -1;
        }

        internal static float GetClusterVanillaSupplyW(int netId)
        {
            if (netId < 0) return 0f;
            var pm = ProductionManager.instance;
            var prodNodes = TerrainObject_Production.activeObjects_Production;
            if (pm == null || prodNodes == null) return 0f;
            float sum = 0f;
            for (int i = 0; i < prodNodes.Count; i++)
            {
                var node = prodNodes[i];
                if (node == null || node.objectData == null || !node.objectData.craftFinishFlag) continue;
                if (_powerNetByObj.TryGetValue(node.Pointer, out int nNet) && nNet == netId)
                {
                    var pd = node.objectData.productionData ?? pm.GetProductionDataById(node.objectData.productionObjectId);
                    if (pd != null)
                    {
                        float vs = IndustryPowerAndGrid.EvaluateVanillaGridSupplyPublic(pm, node, pd);
                        if (vs > 0f) return vs; // Matches EvaluateCablePowerStatus single-grid contribution
                    }
                }
            }
            return sum;
        }

        internal static bool EvaluateCablePowerStatus(
            TerrainObject host,
            IndustryMachineDef def,
            MachineStateRecord rec,
            IReadOnlyList<TerrainObject> liveMachines,
            ProductionManager pm,
            Il2CppSystem.Collections.Generic.List<TerrainObject_Production> prodNodes,
            out GridPowerStatus status)
        {
            EnsureTopologyFresh();

            Vector2 pos = host.transform.position;
            int z = host.objectData.zLayer;
            bool hasNet = _powerNetByObj.TryGetValue(host.Pointer, out int hostNetId);

            float noiseMul = Mathf.Pow(0.68f, Mathf.Clamp(rec.UpgradeMuffler, 0, 4));
            float myBaseDemand = def.WattageDelta < 0
                ? Mathf.Abs(def.WattageDelta) * IndustryPowerAndGrid.CalcEffectivePowerMultiplier(rec.UpgradeSpeed, rec.UpgradeEnergy)
                : 0f;

            float supplyW = 0f;
            float demandW = 0f;
            bool linked = hasNet;

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var other = liveMachines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(other)) continue;
                if (other.objectData.zLayer != z) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(other.objectData.objectAttrId, out var odef)) continue;

                bool connected = other.Pointer == host.Pointer ||
                                 (hasNet && _powerNetByObj.TryGetValue(other.Pointer, out int oNet) && oNet == hostNetId) ||
                                 Vector2.Distance(pos, other.transform.position) <= 2.15f;
                if (!connected) continue;

                if (other.Pointer != host.Pointer) linked = true;
                var orec = IndustryPersistence.GetOrCreateMachineState(other);
                if (orec == null || !orec.PowerSwitchOn) continue;

                if (odef.WattageDelta > 0)
                {
                    if (IndustryPowerAndGrid.IsGeneratorActive(odef, orec))
                        supplyW += odef.WattageDelta;
                }
                else if (odef.WattageDelta < 0 && (!string.IsNullOrEmpty(orec.ActiveRecipeKey) || !string.IsNullOrEmpty(orec.SelectedRecipeKey) || orec.Progress > 0.001f))
                {
                    demandW += Mathf.Abs(odef.WattageDelta) * IndustryPowerAndGrid.CalcEffectivePowerMultiplier(orec.UpgradeSpeed, orec.UpgradeEnergy);
                }
            }

            if (pm != null && prodNodes != null)
            {
                for (int i = 0; i < prodNodes.Count; i++)
                {
                    var node = prodNodes[i];
                    if (node == null || node.objectData == null || !node.objectData.craftFinishFlag) continue;
                    if (node.objectData.zLayer != z) continue;
                    bool connected = (hasNet && _powerNetByObj.TryGetValue(node.Pointer, out int nNet) && nNet == hostNetId) ||
                                     Vector2.Distance(pos, node.transform.position) <= 2.15f;
                    if (!connected) continue;

                    var pd = node.objectData.productionData ?? pm.GetProductionDataById(node.objectData.productionObjectId);
                    if (pd == null) continue;
                    float vs = IndustryPowerAndGrid.EvaluateVanillaGridSupplyPublic(pm, node, pd);
                    if (vs > 0f)
                    {
                        supplyW += vs;
                        linked = true;
                        break;
                    }
                }
            }

            float rvPower = IndustryCrossoverBridge.SampleNearbyRvWildernessPower(pos, z, out _);
            if (rvPower > 0f)
            {
                supplyW += rvPower;
                linked = true;
            }

            if (def.WattageDelta > 0)
            {
                bool hasFuel = IndustryPowerAndGrid.HasGeneratorFuel(def, rec);
                bool eco = rec.PowerSwitchOn && rec.StorageEcoStandby && hasFuel;
                bool activeGen = rec.PowerSwitchOn && !eco && hasFuel;
                if ((activeGen || eco) && hasNet) _poweredNets.Add(hostNetId);

                string gSum;
                if (!rec.PowerSwitchOn)
                    gSum = IndustryL10n.L("电源开关已手动关闭", "Power Switch Off");
                else if (eco)
                    gSum = IndustryL10n.L($"满电智能待机（储能 >=95% 自动省燃料）| 网内负载 {IndustryPowerAndGrid.FormatWatts(demandW)}",
                        $"Eco-Standby (Storage >=95%, Fuel Saved) | Net Load {IndustryPowerAndGrid.FormatWatts(demandW)}");
                else if (activeGen)
                    gSum = IndustryL10n.L($"电缆输出 {IndustryPowerAndGrid.FormatWatts(def.WattageDelta, true)} | 网内负载 {IndustryPowerAndGrid.FormatWatts(demandW)}",
                        $"Cable Out {IndustryPowerAndGrid.FormatWatts(def.WattageDelta, true)} | Net Load {IndustryPowerAndGrid.FormatWatts(demandW)}");
                else
                    gSum = IndustryL10n.L("待机/缺燃料（连【高压输电电缆】至机器供电）",
                        "Idle / Needs Fuel (wire HV Cables to machines)");

                status = new GridPowerStatus
                {
                    ConnectedToGrid = activeGen || eco,
                    TotalSupplyW = supplyW,
                    TotalDemandW = demandW,
                    EffectiveDemandW = 0f,
                    SupplyRatio = activeGen ? 1f : 0f,
                    NoiseMultiplier = noiseMul,
                    HasSourceLink = false,
                    SpeedMultiplier = activeGen ? 1f : 0f,
                    StorageEcoStandby = eco,
                    StatusSummaryZh = gSum,
                };
                return true;
            }

            if (def.Kind == IndustryMachineKind.EnergyStorage &&
                IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float sMaxWh, out float sMaxRateW))
            {
                float storedWh = Mathf.Clamp(rec.StoredEnergyWh, 0f, sMaxWh);
                float pct = Mathf.Clamp01(storedWh / Mathf.Max(1f, sMaxWh)) * 100f;
                float rnW = IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
                string modeLbl = IndustryEnergyStorageSystem.GetBatteryModeLabel(rec.BatteryMode);
                string flowTxt = rnW > 5f
                    ? IndustryL10n.L($"充电 +{IndustryPowerAndGrid.FormatWatts(rnW)}", $"Charging +{IndustryPowerAndGrid.FormatWatts(rnW)}")
                    : (rnW < -5f
                        ? IndustryL10n.L($"放电 -{IndustryPowerAndGrid.FormatWatts(-rnW)}", $"Discharging -{IndustryPowerAndGrid.FormatWatts(-rnW)}")
                        : IndustryL10n.L("稳压待机", "Standby"));

                if (rec.PowerSwitchOn && storedWh > 0.5f && rec.BatteryMode != IndustryEnergyStorageSystem.MODE_CHARGE_ONLY && hasNet)
                    _poweredNets.Add(hostNetId);

                status = new GridPowerStatus
                {
                    ConnectedToGrid = linked || rec.PowerSwitchOn,
                    TotalSupplyW = supplyW,
                    TotalDemandW = demandW,
                    EffectiveDemandW = 0f,
                    SupplyRatio = rec.PowerSwitchOn ? 1f : 0f,
                    NoiseMultiplier = 0.08f,
                    HasSourceLink = false,
                    SpeedMultiplier = rec.PowerSwitchOn ? 1f : 0f,
                    StorageStoredWh = storedWh,
                    StorageCapacityWh = sMaxWh,
                    StorageNetW = rnW,
                    StatusSummaryZh = !rec.PowerSwitchOn
                        ? IndustryL10n.L($"已关机 | 余电 {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)} ({pct:F0}%)",
                            $"Switched Off | {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)} ({pct:F0}%)")
                        : IndustryL10n.L($"[{modeLbl}] {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(sMaxWh)} ({pct:F0}%) | {flowTxt}",
                            $"[{modeLbl}] {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(sMaxWh)} ({pct:F0}%) | {flowTxt}"),
                };
                return true;
            }

            if (!rec.PowerSwitchOn)
            {
                status = new GridPowerStatus
                {
                    ConnectedToGrid = linked,
                    TotalSupplyW = supplyW,
                    TotalDemandW = demandW,
                    EffectiveDemandW = myBaseDemand,
                    SupplyRatio = 0f,
                    NoiseMultiplier = noiseMul,
                    SpeedMultiplier = 0f,
                    StatusSummaryZh = IndustryL10n.L("电源开关已手动关闭", "Power Switch Off"),
                };
                return true;
            }

            if (IndustryEnergyStorageSystem.TryGetMachineClusterSummary(host, out var storageSum) &&
                storageSum.TotalDischargePowerW > 0.5f)
            {
                supplyW += storageSum.TotalDischargePowerW;
                linked = true;
            }

            if (demandW < myBaseDemand) demandW = myBaseDemand;
            float ratio = supplyW <= 0.5f ? 0f : (demandW <= 0.5f ? 1f : Mathf.Clamp01(supplyW / demandW));
            if (supplyW > 0.5f && hasNet) _poweredNets.Add(hostNetId);

            float maxCapWh = IndustryPowerAndGrid.CalcCapBufferMaxWh(rec.UpgradeEnergy);
            if (IndustryNetSync.IsAuthority && ratio >= 0.99f && maxCapWh > 0f && rec.CapBufferWh < maxCapWh)
            {
                rec.CapBufferWh = Mathf.Min(maxCapWh, rec.CapBufferWh + Mathf.Max(12f, maxCapWh * 0.025f));
                IndustryPersistence.Dirty = true;
            }

            bool usingCap = false, usingCell = false, brownout = false;
            float cellSupplyW = 0f;
            float speedMul;
            string summary;
            if (ratio >= 0.99f)
            {
                speedMul = 1f;
                summary = IndustryL10n.L($"电缆供电正常 ({IndustryPowerAndGrid.FormatWatts(supplyW)} / 需{IndustryPowerAndGrid.FormatWatts(demandW)})",
                    $"Cable Power OK ({IndustryPowerAndGrid.FormatWatts(supplyW)} / {IndustryPowerAndGrid.FormatWatts(demandW)})");
            }
            else if (ratio >= 0.12f)
            {
                brownout = true;
                speedMul = ratio;
                summary = IndustryL10n.L($"欠压降速 ({IndustryPowerAndGrid.FormatWatts(supplyW)}/{IndustryPowerAndGrid.FormatWatts(demandW)} · {(ratio * 100f):F0}%)",
                    $"Brownout ({IndustryPowerAndGrid.FormatWatts(supplyW)}/{IndustryPowerAndGrid.FormatWatts(demandW)} · {(ratio * 100f):F0}%)");
            }
            else if (IndustryEnergyStorageSystem.HasInstalledCell(rec) && rec.InstalledCellWh > 0.01f &&
                     IndustryEnergyStorageSystem.GetInstalledCellMaxRateW(rec) >= myBaseDemand * 0.12f)
            {
                float cellRateW = IndustryEnergyStorageSystem.GetInstalledCellMaxRateW(rec);
                float cellRatio = Mathf.Clamp01(cellRateW / Mathf.Max(1f, myBaseDemand));
                usingCell = true;
                cellSupplyW = Mathf.Min(cellRateW, myBaseDemand);
                speedMul = cellRatio;
                brownout = cellRatio < 0.99f;
                summary = IndustryL10n.L(
                    $"便携储能直供 ({IndustryEnergyStorageSystem.FormatEnergyWh(rec.InstalledCellWh)} · {(cellRatio * 100f):F0}%速度)",
                    $"Portable Cell ({IndustryEnergyStorageSystem.FormatEnergyWh(rec.InstalledCellWh)} · {(cellRatio * 100f):F0}%)");
            }
            else if (rec.CapBufferWh > 1.0f)
            {
                usingCap = true;
                speedMul = 0.85f;
                summary = IndustryL10n.L($"电容缓冲供电 (余{rec.CapBufferWh:F0}Wh)", $"Capacitor Backup ({rec.CapBufferWh:F0}Wh)");
            }
            else
            {
                speedMul = 0f;
                summary = hasNet
                    ? IndustryL10n.L($"电缆网电源不足 ({IndustryPowerAndGrid.FormatWatts(supplyW)}，需{IndustryPowerAndGrid.FormatWatts(myBaseDemand)})",
                        $"Insufficient Cable Power ({IndustryPowerAndGrid.FormatWatts(supplyW)} avail)")
                    : IndustryL10n.L($"未接入高压电缆（用扳手拉设【高压输电电缆】连电源，或插入便携储能块）",
                        $"No Power Cable (wire HV Cable or plug Portable Energy Cell)");
            }

            status = new GridPowerStatus
            {
                ConnectedToGrid = linked || usingCap || usingCell,
                TotalSupplyW = supplyW,
                TotalDemandW = demandW,
                EffectiveDemandW = myBaseDemand,
                SupplyRatio = ratio,
                UsingCapacitorBuffer = usingCap,
                UsingPortableCell = usingCell,
                PortableCellSupplyW = cellSupplyW,
                BrownoutYellowLight = brownout,
                SpeedMultiplier = speedMul,
                NoiseMultiplier = noiseMul,
                HasSourceLink = false,
                StatusSummaryZh = summary,
            };
            return true;
        }

        internal static void DistributeWaterFromPump(
            TerrainObject pumpObj,
            MachineStateRecord pumpRec,
            IReadOnlyList<TerrainObject> liveMachines,
            float dt)
        {
            if (pumpObj == null || pumpRec == null || pumpRec.WaterMl < 40f || liveMachines == null) return;
            EnsureTopologyFresh();
            bool hasNet = _fluidNetByObj.TryGetValue(pumpObj.Pointer, out int pumpFluidNet);
            if (hasNet) _pressurizedFluidNets.Add(pumpFluidNet);
            Vector2 pPos = pumpObj.transform.position;

            for (int i = 0; i < liveMachines.Count && pumpRec.WaterMl >= 20f; i++)
            {
                var other = liveMachines[i];
                if (other == null || other.Pointer == pumpObj.Pointer || !IndustryMachineRuntime.IsMachineBuiltAndReady(other)) continue;
                if (other.objectData.zLayer != pumpRec.ZLayer) continue;

                bool connected = (hasNet && _fluidNetByObj.TryGetValue(other.Pointer, out int oNet) && oNet == pumpFluidNet) ||
                                 Vector2.Distance(pPos, other.transform.position) <= 2.15f;
                if (!connected) continue;

                var orec = IndustryPersistence.GetOrCreateMachineState(other);
                if (orec == null || orec.WaterMl >= 1500f) continue;
                if (orec.AttrId == IndustryCatalog.M_AUTO_FARM ||
                    orec.AttrId == IndustryCatalog.M_HYDROPONIC_POD ||
                    orec.AttrId == IndustryCatalog.M_CRUSHER ||
                    orec.AttrId == IndustryCatalog.M_CHEM_CRACKER ||
                    orec.AttrId == IndustryCatalog.M_BIOTECH_INCUBATOR ||
                    orec.AttrId == IndustryCatalog.M_RV_DOCK)
                {
                    float xfer = Mathf.Min(pumpRec.WaterMl, 220f * dt);
                    pumpRec.WaterMl -= xfer;
                    orec.WaterMl += xfer;
                    IndustryPersistence.Dirty = true;
                }
            }
        }

        // =====================================================================
        // Logistics Simulation: Conveyor Belts + Pneumatic Item Pipes
        // =====================================================================

        private static void RefreshNetworkVisualLitSets(IReadOnlyList<TerrainObject> liveMachines, float now)
        {
            if (now < _nextNetVisualLitAt) return;
            _nextNetVisualLitAt = now + 0.45f;
            _poweredNets.Clear();
            _pressurizedFluidNets.Clear();
            if (liveMachines != null)
            {
                for (int i = 0; i < liveMachines.Count; i++)
                {
                    var m = liveMachines[i];
                    if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m)) continue;
                    if (!IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var md)) continue;
                    var mrec = IndustryPersistence.GetOrCreateMachineState(m);
                    if (mrec == null || !mrec.PowerSwitchOn) continue;
                    if (md.WattageDelta > 0 && IndustryPowerAndGrid.IsGeneratorActive(md, mrec) &&
                        _powerNetByObj.TryGetValue(m.Pointer, out int pNet))
                        _poweredNets.Add(pNet);
                    if (md.Kind == IndustryMachineKind.WaterPump && mrec.WaterMl >= 20f &&
                        IndustryPowerAndGrid.GetCachedStatus(m).SpeedMultiplier > 0.01f &&
                        _fluidNetByObj.TryGetValue(m.Pointer, out int fNet))
                        _pressurizedFluidNets.Add(fNet);
                }
            }
            var pm = ProductionManager.instance;
            if (pm != null)
            {
                for (int i = 0; i < _endpoints.Count; i++)
                {
                    var ep = _endpoints[i];
                    if (ep.Kind != EndpointKind.VanillaPower || ep.ProdNode == null || ep.ProdData == null) continue;
                    if (!_powerNetByObj.TryGetValue(ep.Ptr, out int pNet)) continue;
                    if (IndustryPowerAndGrid.EvaluateVanillaGridSupplyPublic(pm, ep.ProdNode, ep.ProdData) > 0f)
                        _poweredNets.Add(pNet);
                }
            }
        }

        internal static void TickClientVisualOnly(IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            EnsureTopologyFresh();
            RefreshNetworkVisualLitSets(liveMachines, Time.unscaledTime);
            var transit = IndustryPersistence.CurrentStore.TransitItems;
            if (transit == null || transit.Count == 0 || dt <= 0.0001f) return;
            for (int i = 0; i < transit.Count; i++)
            {
                var ti = transit[i];
                if (ti == null || ti.ItemId < 0) continue;
                float spd = ti.Kind == (int)ConduitKind.ItemPipe ? 2.6f : 1.55f;
                ti.Progress = Mathf.Min(0.95f, ti.Progress + spd * dt);
            }
        }

        private static string GetSafeItemProp(ItemData data, string key)
        {
            if (data == null || string.IsNullOrEmpty(key)) return "";
            try { return data.GetProperty(key) ?? ""; } catch { return ""; }
        }

        private static int GetTransitMergeCap(int itemId)
        {
            if (itemId < 0) return 1;
            try
            {
                var attr = ItemManager.instance?.FindItemAttrById(itemId);
                if (attr != null)
                    return Mathf.Min(Mathf.Max(1, attr.stackNumber), 64);
            }
            catch { }
            return 1;
        }

        private static bool CanMergeTransitItem(int itemId, string coreInfo, float energyWh)
        {
            if (itemId < 0) return false;
            if (!string.IsNullOrEmpty(coreInfo) || energyWh >= 0f) return false;
            if (IndustryEnergyStorageSystem.IsPortableCellItemId(itemId)) return false;
            return GetTransitMergeCap(itemId) > 1;
        }

        private static bool CanMergeTransitRecords(ConduitTransitItemRecord a, ConduitTransitItemRecord b)
        {
            if (a == null || b == null || ReferenceEquals(a, b)) return false;
            if (a.Kind != b.Kind || a.ZLayer != b.ZLayer || a.ItemId != b.ItemId) return false;
            return CanMergeTransitItem(a.ItemId, a.CoreSampleInfo, a.EnergyWh) &&
                   CanMergeTransitItem(b.ItemId, b.CoreSampleInfo, b.EnergyWh);
        }

        private static bool CanSafelyAbsorbGroundItemIntoTransit(ItemData data, ItemAttr attr)
        {
            if (data == null || attr == null) return false;
            if (data.inventoryData != null) return false;
            if (!string.IsNullOrEmpty(data.paintTextureDataID) ||
                !string.IsNullOrEmpty(data.magazinePaintTextureDataID) ||
                !string.IsNullOrEmpty(data.combinationPassword))
                return false;
            if (data.decalDataList != null && data.decalDataList.Count > 0) return false;
            if (data.magazineDecalDataList != null && data.magazineDecalDataList.Count > 0) return false;
            if (attr.itemType == ItemType.RangedWeapon ||
                attr.itemType == ItemType.MeleeWeapon ||
                attr.itemType == ItemType.Clothing ||
                attr.itemType == ItemType.FaceMask ||
                attr.itemType == ItemType.Cloak ||
                attr.itemType == ItemType.Backpack ||
                attr.itemType == ItemType.Container ||
                attr.itemType == ItemType.Magazine ||
                attr.itemType == ItemType.Deployable)
                return false;

            if (data.itemPropertyPairs != null && data.itemPropertyPairs.Count > 0)
            {
                for (int i = 0; i < data.itemPropertyPairs.Count; i++)
                {
                    var pair = data.itemPropertyPairs[i];
                    if (pair == null || string.IsNullOrEmpty(pair.key)) continue;
                    if (!string.Equals(pair.key, "zind_cs_info", StringComparison.Ordinal) &&
                        !string.Equals(pair.key, "zind_ec_wh", StringComparison.Ordinal))
                        return false;
                }
            }

            if (!string.IsNullOrEmpty(GetSafeItemProp(data, "zind_cs_info"))) return true;
            if (IndustryEnergyStorageSystem.IsPortableCellItem(data)) return true;
            return attr.stackNumber > 1;
        }

        private static void CoalesceTransitItems()
        {
            var transit = IndustryPersistence.CurrentStore.TransitItems;
            if (transit == null || transit.Count <= 1) return;

            bool changed = false;

            // Pass 1 (strictly O(N)): merge stackable same-type records sharing the same cell
            _coalesceHeadMap.Clear();
            for (int i = 0; i < transit.Count; i++)
            {
                var cur = transit[i];
                if (cur == null || cur.Count <= 0 || !CanMergeTransitItem(cur.ItemId, cur.CoreSampleInfo, cur.EnergyWh))
                    continue;

                int cap = GetTransitMergeCap(cur.ItemId);
                var key = (cur.Kind, cur.GridX, cur.GridY, cur.ZLayer, cur.ItemId);
                if (_coalesceHeadMap.TryGetValue(key, out var head) && head != null && head.Count > 0 && head.Count < cap)
                {
                    int room = cap - head.Count;
                    int move = Math.Min(room, cur.Count);
                    if (move > 0)
                    {
                        head.Count += move;
                        cur.Count -= move;
                        head.Progress = Mathf.Max(head.Progress, cur.Progress);
                        head.NextRouteCheckAt = 0f;
                        changed = true;
                    }
                    if (head.Count >= cap && cur.Count > 0 && cur.Count < cap)
                        _coalesceHeadMap[key] = cur;
                }
                else if (cur.Count < cap)
                {
                    _coalesceHeadMap[key] = cur;
                }
            }

            int write1 = 0;
            for (int i = 0; i < transit.Count; i++)
            {
                var t = transit[i];
                if (t != null && t.Count > 0)
                    transit[write1++] = t;
                else
                    changed = true;
            }
            if (write1 < transit.Count) transit.RemoveRange(write1, transit.Count - write1);

            // Pass 2 (strictly O(N)): merge jammed end-of-cell items forward into the queued head item of the next cell
            _coalesceHeadMap.Clear();
            for (int i = 0; i < transit.Count; i++)
            {
                var t = transit[i];
                if (t == null || t.Count <= 0 || t.Progress < 0.80f ||
                    !CanMergeTransitItem(t.ItemId, t.CoreSampleInfo, t.EnergyWh))
                    continue;
                int cap = GetTransitMergeCap(t.ItemId);
                if (t.Count >= cap) continue;
                var key = (t.Kind, t.GridX, t.GridY, t.ZLayer, t.ItemId);
                if (!_coalesceHeadMap.ContainsKey(key))
                    _coalesceHeadMap[key] = t;
            }

            for (int i = 0; i < transit.Count; i++)
            {
                var cur = transit[i];
                if (cur == null || cur.Count <= 0 || cur.Progress < 0.80f ||
                    !CanMergeTransitItem(cur.ItemId, cur.CoreSampleInfo, cur.EnergyWh))
                    continue;

                var kind = (ConduitKind)cur.Kind;
                var cell = GetCell(kind, cur.GridX, cur.GridY, cur.ZLayer);
                int nextDir = kind == ConduitKind.Belt && cell != null ? cell.Dir : Mathf.Clamp(cur.MoveDir, 0, 3);
                int nx = cur.GridX + DirDx[nextDir];
                int ny = cur.GridY + DirDy[nextDir];
                var fKey = (cur.Kind, nx, ny, cur.ZLayer, cur.ItemId);

                if (!_coalesceHeadMap.TryGetValue(fKey, out var front) ||
                    front == null || front.Count <= 0 || ReferenceEquals(front, cur))
                    continue;

                int cap = GetTransitMergeCap(cur.ItemId);
                if (front.Count >= cap) continue;

                int room = cap - front.Count;
                int move = Math.Min(room, cur.Count);
                if (move <= 0) continue;

                front.Count += move;
                front.NextRouteCheckAt = 0f;
                cur.Count -= move;
                changed = true;
            }

            int write2 = 0;
            for (int i = 0; i < transit.Count; i++)
            {
                var t = transit[i];
                if (t != null && t.Count > 0)
                    transit[write2++] = t;
                else
                    changed = true;
            }
            if (write2 < transit.Count) transit.RemoveRange(write2, transit.Count - write2);

            _coalesceHeadMap.Clear();
            if (changed)
            {
                _transitStatsValid = false;
                IndustryPersistence.Dirty = true;
            }
        }

        private static void TickBeltGroundItems(float dt, float now)
        {
            var belts = _cells[(int)ConduitKind.Belt];
            if (belts.Count == 0) return;

            var groundItems = BasicItem.ActiveObjects;
            if (groundItems == null || groundItems.Count == 0) return;
            var im = ItemManager.instance;
            var gc = GameController.instance;
            if (im == null || gc == null) return;

            bool doAbsorbScan = now >= _nextGroundAbsorbAt;
            if (doAbsorbScan) _nextGroundAbsorbAt = now + 0.18f;

            bool doChunkSync = now >= _nextGroundChunkSyncAt;
            if (doChunkSync) _nextGroundChunkSyncAt = now + 0.25f;

            var transit = IndustryPersistence.CurrentStore.TransitItems;
            float curTime = Time.time;

            for (int i = groundItems.Count - 1; i >= 0; i--)
            {
                try
                {
                    var bi = groundItems[i];
                    if (bi == null || bi.gameObject == null || !bi.gameObject.activeInHierarchy) continue;
                    var data = bi.itemData;
                    if (data == null || data.itemId < 0) continue;
                    if (bi.TryCast<DeployableItem>() != null) continue;
                    if (bi.stuckHost != null) continue;
                    if (curTime - bi.initTime < 0.28f) continue;

                    Vector2 pos = bi.transform.position;
                    int z = data.zLevel;
                    int gx = WorldToGridCoord(pos.x);
                    int gy = WorldToGridCoord(pos.y);
                    if (!belts.TryGetValue(new CellKey(gx, gy, z), out var cell) || cell == null) continue;

                    var attr = im.FindItemAttrById(data.itemId);
                    if (attr == null) continue;

                    bool absorbedAll = false;
                    if (doAbsorbScan && CanSafelyAbsorbGroundItemIntoTransit(data, attr))
                    {
                        string csInfo = GetSafeItemProp(data, "zind_cs_info");
                        float ecWh = IndustryEnergyStorageSystem.IsPortableCellItem(data)
                            ? IndustryEnergyStorageSystem.GetPortableCellWh(data)
                            : -1f;
                        int totalQ = Mathf.RoundToInt(Mathf.Max(1f, data.itemNumberFloat));
                        int rem = totalQ;
                        int mergeCap = GetTransitMergeCap(data.itemId);
                        bool canMerge = CanMergeTransitItem(data.itemId, csInfo, ecWh);

                        if (canMerge && CountTransitOnCell(ConduitKind.Belt, gx, gy, z) > 0)
                        {
                            for (int t = 0; t < transit.Count && rem > 0; t++)
                            {
                                var ti = transit[t];
                                if (ti == null || ti.Kind != (int)ConduitKind.Belt ||
                                    ti.GridX != gx || ti.GridY != gy || ti.ZLayer != z ||
                                    ti.ItemId != data.itemId || !CanMergeTransitItem(ti.ItemId, ti.CoreSampleInfo, ti.EnergyWh))
                                    continue;
                                if (ti.Count >= mergeCap) continue;
                                int add = Math.Min(mergeCap - ti.Count, rem);
                                ti.Count += add;
                                rem -= add;
                                IndustryPersistence.Dirty = true;
                            }
                        }

                        if (rem > 0 && CountTransitOnCell(ConduitKind.Belt, gx, gy, z) < MAX_TRANSIT_PER_CELL)
                        {
                            int take = canMerge ? Math.Min(rem, mergeCap) : 1;
                            Vector2 dirVecA = new Vector2(DirDx[cell.Dir], DirDy[cell.Dir]);
                            float initProg = Mathf.Clamp(0.5f + Vector2.Dot(pos - GridCenter(gx, gy), dirVecA), 0.10f, 0.85f);
                            transit.Add(new ConduitTransitItemRecord
                            {
                                Kind = (int)ConduitKind.Belt,
                                GridX = gx,
                                GridY = gy,
                                ZLayer = z,
                                MoveDir = cell.Dir,
                                Progress = initProg,
                                ItemId = data.itemId,
                                Count = take,
                                CoreSampleInfo = csInfo,
                                EnergyWh = ecWh,
                            });
                            AdjustTransitCellStats((int)ConduitKind.Belt, gx, gy, z, initProg < 0.45f, +1);
                            rem -= take;
                            IndustryPersistence.Dirty = true;
                        }

                        if (rem <= 0)
                        {
                            absorbedAll = true;
                            if (IndustryNetSync.IsHost)
                                try { ZedZone.Net.NetItemSync.HostReleaseGroundItem(data); } catch { }
                            try { gc.RemoveItemFromGround(bi); } catch { }
                        }
                        else if (rem < totalQ)
                        {
                            data.itemNumberFloat = rem;
                            if (IndustryNetSync.IsHost)
                            {
                                try
                                {
                                    if (ZedZone.Net.NetItemSync.HostTryGetNetId(data, out int nid))
                                        ZedZone.Net.NetItemSync.HostForcePushItemUpdate(nid);
                                }
                                catch { }
                            }
                        }
                    }

                    if (absorbedAll) continue;

                    // Branch B: smooth physical transport for complex containers/weapons/gear or waiting stacks
                    float spd = GetCellMoveSpeed(cell, ConduitKind.Belt);
                    Vector2 dirVec = new Vector2(DirDx[cell.Dir], DirDy[cell.Dir]);
                    Vector2 perp = new Vector2(-dirVec.y, dirVec.x);
                    Vector2 center = GridCenter(gx, gy);
                    Vector2 rel = pos - center;
                    float along = Vector2.Dot(rel, dirVec);

                    int fx = gx + DirDx[cell.Dir];
                    int fy = gy + DirDy[cell.Dir];
                    var nextBelt = GetCell(ConduitKind.Belt, fx, fy, z);
                    bool blockedAhead = nextBelt == null ||
                                        nextBelt.Dir == OppositeDir(cell.Dir) ||
                                        GetPortMode(cell, cell.Dir) == ConduitPortMode.Disabled ||
                                        GetPortMode(nextBelt, OppositeDir(cell.Dir)) == ConduitPortMode.Disabled;
                    if (blockedAhead && along >= 0.08f) continue;

                    float perpOff = Vector2.Dot(rel, perp);
                    float nextPerp = Mathf.MoveTowards(perpOff, 0f, dt * 1.8f);
                    float nextAlong = along + spd * dt;
                    if (blockedAhead && nextAlong > 0.12f) nextAlong = 0.12f;

                    Vector2 nextPos = center + dirVec * nextAlong + perp * nextPerp;
                    bi.transform.position = new Vector3(nextPos.x, nextPos.y, bi.transform.position.z);
                    data.position = nextPos;
                    if (data.positionAry != null && data.positionAry.Length >= 2)
                    {
                        data.positionAry[0] = nextPos.x;
                        data.positionAry[1] = nextPos.y;
                    }
                    if (doChunkSync)
                        try { bi.EnsureRegisteredInChunk(); } catch { }
                }
                catch { }
            }
        }

        internal static void TickSimulation(IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            EnsureTopologyFresh();
            float now = Time.unscaledTime;

            // Rebuild lit cable nets set cleanly for visuals
            RefreshNetworkVisualLitSets(liveMachines, now);

            var transit = IndustryPersistence.CurrentStore.TransitItems;
            if (_needsInitialCoalesce)
            {
                _needsInitialCoalesce = false;
                CoalesceTransitItems();
            }
            RebuildTransitCellStats(transit);
            _pipeBfsFrameCache.Clear();

            // 1. Extraction tick (every 0.55s)
            if (now >= _nextExtractAt)
            {
                _nextExtractAt = now + 0.55f;
                ExtractIntoKind(ConduitKind.Belt);
                ExtractIntoKind(ConduitKind.ItemPipe);
            }

            // 2. Ground item pickup & physical transport on belts
            TickBeltGroundItems(dt, now);

            // 3. Movement & Delivery tick (with O(1) cell stats + stalled item sleep cooldown)
            for (int i = transit.Count - 1; i >= 0; i--)
            {
                var ti = transit[i];
                if (ti == null || ti.ItemId < 0)
                {
                    transit.RemoveAt(i);
                    continue;
                }

                var kind = (ConduitKind)ti.Kind;
                var cell = GetCell(kind, ti.GridX, ti.GridY, ti.ZLayer);
                if (cell == null)
                {
                    // Orphans safety drop so items are never lost if chunk unloaded weirdly
                    AdjustTransitCellStats(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer, ti.Progress < 0.45f, -1);
                    transit.RemoveAt(i);
                    continue;
                }

                float oldProg = ti.Progress;
                bool wasEnt = oldProg < 0.45f;
                if (oldProg >= 0.88f && now < ti.NextRouteCheckAt)
                    continue;

                float speed = GetCellMoveSpeed(cell, kind);
                ti.Progress = oldProg + speed * dt;

                if (ti.Progress >= 0.92f)
                {
                    if (now < ti.NextRouteCheckAt)
                    {
                        ti.Progress = 0.88f;
                        if (wasEnt) UpdateTransitEntranceStats(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer, true, false);
                        continue;
                    }

                    bool delivered = kind == ConduitKind.Belt
                        ? TryDeliverFromBeltCell(cell, ti)
                        : TryDeliverFromItemPipeCell(cell, ti);
                    if (delivered)
                    {
                        AdjustTransitCellStats(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer, wasEnt, -1);
                        transit.RemoveAt(i);
                        IndustryPersistence.Dirty = true;
                        continue;
                    }

                    int oldKind = ti.Kind;
                    int oldGx = ti.GridX;
                    int oldGy = ti.GridY;
                    int oldZ = ti.ZLayer;
                    bool advanced = kind == ConduitKind.Belt
                        ? TryAdvanceBeltItem(cell, ti)
                        : TryAdvanceItemPipeItem(cell, ti);
                    if (advanced)
                    {
                        AdjustTransitCellStats(oldKind, oldGx, oldGy, oldZ, wasEnt, -1);
                        AdjustTransitCellStats(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer, ti.Progress < 0.45f, +1);
                        ti.NextRouteCheckAt = 0f;
                        IndustryPersistence.Dirty = true;
                        continue;
                    }

                    ti.Progress = 0.88f; // Queue neatly at conduit end and sleep briefly before retrying
                    if (wasEnt) UpdateTransitEntranceStats(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer, true, false);
                    ti.NextRouteCheckAt = now + (kind == ConduitKind.ItemPipe ? 0.35f : 0.20f) + ((i & 7) * 0.015f);
                }
                else
                {
                    bool nowEnt = ti.Progress < 0.45f;
                    if (wasEnt != nowEnt)
                        UpdateTransitEntranceStats(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer, wasEnt, nowEnt);
                }
            }

            if (now >= _nextCoalesceAt)
            {
                _nextCoalesceAt = now + 0.12f;
                CoalesceTransitItems();
            }
        }

        private static float GetCellMoveSpeed(ConduitCellRecord cell, ConduitKind kind)
        {
            if (kind == ConduitKind.ItemPipe) return 3.20f;
            if (IsBeltCellPowered(cell)) return 2.15f;
            return 1.15f;
        }

        private static bool IsBeltCellPowered(ConduitCellRecord cell)
        {
            if (cell == null) return false;
            var ck = new CellKey(cell.GridX, cell.GridY, cell.ZLayer);
            if (_powerNetByCell.TryGetValue(ck, out int netId) && _poweredNets.Contains(netId)) return true;
            for (int d = 0; d < 4; d++)
            {
                var nk = new CellKey(cell.GridX + DirDx[d], cell.GridY + DirDy[d], cell.ZLayer);
                if (_powerNetByCell.TryGetValue(nk, out int nNet) && _poweredNets.Contains(nNet)) return true;
            }
            return false;
        }

        private static void RebuildTransitCellStats(List<ConduitTransitItemRecord> transit)
        {
            _transitCellStats.Clear();
            if (transit != null)
            {
                for (int i = 0; i < transit.Count; i++)
                {
                    var ti = transit[i];
                    if (ti == null || ti.ItemId < 0) continue;
                    var tk = new TransitCellKey(ti.Kind, ti.GridX, ti.GridY, ti.ZLayer);
                    _transitCellStats.TryGetValue(tk, out var st);
                    st.Count++;
                    if (ti.Progress < 0.45f) st.EntranceCount++;
                    _transitCellStats[tk] = st;
                }
            }
            _transitStatsValid = true;
        }

        private static void AdjustTransitCellStats(int kind, int gx, int gy, int z, bool atEntrance, int delta)
        {
            if (!_transitStatsValid || delta == 0) return;
            var tk = new TransitCellKey(kind, gx, gy, z);
            _transitCellStats.TryGetValue(tk, out var st);
            st.Count += delta;
            if (atEntrance) st.EntranceCount += delta;
            if (st.Count <= 0)
            {
                _transitCellStats.Remove(tk);
            }
            else
            {
                if (st.EntranceCount < 0) st.EntranceCount = 0;
                _transitCellStats[tk] = st;
            }
        }

        private static void UpdateTransitEntranceStats(int kind, int gx, int gy, int z, bool wasAtEntrance, bool nowAtEntrance)
        {
            if (!_transitStatsValid || wasAtEntrance == nowAtEntrance) return;
            var tk = new TransitCellKey(kind, gx, gy, z);
            if (!_transitCellStats.TryGetValue(tk, out var st)) return;
            st.EntranceCount = Math.Max(0, st.EntranceCount + (nowAtEntrance ? 1 : -1));
            _transitCellStats[tk] = st;
        }

        private static bool HasTransitAtEntrance(ConduitKind kind, int gx, int gy, int z)
        {
            if (_transitStatsValid)
            {
                return _transitCellStats.TryGetValue(new TransitCellKey((int)kind, gx, gy, z), out var st) &&
                       st.EntranceCount > 0;
            }
            var transit = IndustryPersistence.CurrentStore.TransitItems;
            for (int i = 0; i < transit.Count; i++)
            {
                var ti = transit[i];
                if (ti != null && ti.Kind == (int)kind && ti.GridX == gx && ti.GridY == gy && ti.ZLayer == z && ti.Progress < 0.45f)
                    return true;
            }
            return false;
        }

        private static int CountTransitOnCell(ConduitKind kind, int gx, int gy, int z)
        {
            if (_transitStatsValid)
            {
                return _transitCellStats.TryGetValue(new TransitCellKey((int)kind, gx, gy, z), out var st)
                    ? st.Count
                    : 0;
            }
            int c = 0;
            var transit = IndustryPersistence.CurrentStore.TransitItems;
            for (int i = 0; i < transit.Count; i++)
            {
                var ti = transit[i];
                if (ti != null && ti.Kind == (int)kind && ti.GridX == gx && ti.GridY == gy && ti.ZLayer == z) c++;
            }
            return c;
        }

        private static bool CanEnterTransitCell(ConduitKind kind, int gx, int gy, int z)
        {
            return CountTransitOnCell(kind, gx, gy, z) < MAX_TRANSIT_PER_CELL &&
                   !HasTransitAtEntrance(kind, gx, gy, z);
        }

        private static bool TryExtractFromEndpointList(ConduitKind kind, ConduitCellRecord cell, int moveDir, List<EndpointEntry> eps)
        {
            if (eps == null || eps.Count == 0) return false;
            for (int e = 0; e < eps.Count; e++)
            {
                var ep = eps[e];
                if (ep.OutputInv?.itemList == null || ep.OutputInv.itemList.Count == 0) continue;
                for (int idx = ep.OutputInv.itemList.Count - 1; idx >= 0; idx--)
                {
                    var it = ep.OutputInv.itemList[idx];
                    if (it == null || it.itemId < 0) continue;
                    if (cell.FilterItemId >= 0 && it.itemId != cell.FilterItemId) continue;

                    int take = 1;
                    string csInfo = "";
                    try { csInfo = it.GetProperty("zind_cs_info") ?? ""; } catch { }
                    float ecWh = IndustryEnergyStorageSystem.IsPortableCellItem(it)
                        ? IndustryEnergyStorageSystem.GetPortableCellWh(it)
                        : -1f;
                    int q = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    int itemId = it.itemId;
                    if (q <= take)
                    {
                        ep.OutputInv.RemoveItem(it, true);
                    }
                    else
                    {
                        it.itemNumberFloat = q - take;
                        ep.OutputInv.NotifyDataChanged(true, it, false);
                    }
                    IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(ep.OutputInv);

                    var transit = IndustryPersistence.CurrentStore.TransitItems;
                    bool mergedIntoExisting = false;
                    if (CanMergeTransitItem(itemId, csInfo, ecWh))
                    {
                        int mergeCap = GetTransitMergeCap(itemId);
                        for (int t = 0; t < transit.Count; t++)
                        {
                            var ex = transit[t];
                            if (ex == null || ex.Kind != (int)kind ||
                                ex.GridX != cell.GridX || ex.GridY != cell.GridY || ex.ZLayer != cell.ZLayer ||
                                ex.ItemId != itemId || !CanMergeTransitItem(ex.ItemId, ex.CoreSampleInfo, ex.EnergyWh))
                                continue;
                            if ((ex.Progress < 0.55f || ex.Progress >= 0.78f) && ex.Count < mergeCap)
                            {
                                ex.Count += take;
                                mergedIntoExisting = true;
                                break;
                            }
                        }
                    }

                    if (!mergedIntoExisting)
                    {
                        transit.Add(new ConduitTransitItemRecord
                        {
                            Kind = (int)kind,
                            GridX = cell.GridX,
                            GridY = cell.GridY,
                            ZLayer = cell.ZLayer,
                            MoveDir = moveDir,
                            Progress = 0.08f,
                            ItemId = itemId,
                            Count = take,
                            CoreSampleInfo = csInfo,
                            EnergyWh = ecWh,
                        });
                        AdjustTransitCellStats((int)kind, cell.GridX, cell.GridY, cell.ZLayer, atEntrance: true, +1);
                    }
                    IndustryPersistence.Dirty = true;
                    return true;
                }
            }
            return false;
        }

        private static int CountAdjacentConduits(ConduitKind kind, int gx, int gy, int z)
        {
            int cnt = 0;
            for (int d = 0; d < 4; d++)
            {
                if (GetCell(kind, gx + DirDx[d], gy + DirDy[d], z) != null) cnt++;
            }
            return cnt;
        }

        private static bool HasAnyExplicitPort(ConduitCellRecord cell, ConduitPortMode target)
        {
            if (cell == null) return false;
            for (int d = 0; d < 4; d++)
                if (GetPortMode(cell, d) == target) return true;
            return false;
        }

        private static bool CanUseSameCellChestForExtract(ConduitKind kind, ConduitCellRecord cell)
        {
            if (HasAnyExplicitPort(cell, ConduitPortMode.Insert)) return false;
            if (kind == ConduitKind.Belt)
            {
                int back = OppositeDir(cell.Dir);
                return GetCell(ConduitKind.Belt, cell.GridX + DirDx[back], cell.GridY + DirDy[back], cell.ZLayer) == null;
            }
            return CountAdjacentConduits(kind, cell.GridX, cell.GridY, cell.ZLayer) <= 1;
        }

        private static bool CanDeliverToSameCellEndpoint(ConduitKind kind, ConduitCellRecord cell, EndpointEntry ep)
        {
            if (ep == null) return false;
            if (ep.Kind == EndpointKind.Machine || ep.Kind == EndpointKind.Turret) return true;
            if (ep.Kind != EndpointKind.Chest) return false;
            if (HasAnyExplicitPort(cell, ConduitPortMode.Insert)) return true;
            if (kind == ConduitKind.Belt)
                return GetCell(ConduitKind.Belt, cell.GridX + DirDx[cell.Dir], cell.GridY + DirDy[cell.Dir], cell.ZLayer) == null &&
                       GetCell(ConduitKind.ItemPipe, cell.GridX + DirDx[cell.Dir], cell.GridY + DirDy[cell.Dir], cell.ZLayer) == null;
            return false;
        }

        private static void ExtractIntoKind(ConduitKind kind)
        {
            var map = _cells[(int)kind];
            if (map.Count == 0) return;

            foreach (var kv in map)
            {
                var cell = kv.Value;
                if (cell == null || !CanEnterTransitCell(kind, cell.GridX, cell.GridY, cell.ZLayer)) continue;

                bool spawned = false;
                for (int d = 0; d < 4 && !spawned; d++)
                {
                    var pmode = GetPortMode(cell, d);
                    if (pmode != ConduitPortMode.Extract && !(kind == ConduitKind.Belt && pmode == ConduitPortMode.Auto && OppositeDir(d) == cell.Dir))
                        continue;

                    int nx = cell.GridX + DirDx[d];
                    int ny = cell.GridY + DirDy[d];
                    if (GetCell(kind, nx, ny, cell.ZLayer) != null) continue;

                    var eps = FindEndpointsInCell(nx, ny, cell.ZLayer);
                    int moveDir = kind == ConduitKind.Belt ? cell.Dir : OppositeDir(d);
                    spawned = TryExtractFromEndpointList(kind, cell, moveDir, eps);
                }

                // Fallback: allow starting directly over a machine/chest cell
                if (!spawned && CanUseSameCellChestForExtract(kind, cell))
                {
                    var selfEps = FindEndpointsInCell(cell.GridX, cell.GridY, cell.ZLayer);
                    int outDir = cell.Dir;
                    if (kind == ConduitKind.ItemPipe)
                    {
                        for (int d = 0; d < 4; d++)
                        {
                            if (GetPortMode(cell, d) != ConduitPortMode.Disabled &&
                                GetCell(ConduitKind.ItemPipe, cell.GridX + DirDx[d], cell.GridY + DirDy[d], cell.ZLayer) != null)
                            {
                                outDir = d;
                                break;
                            }
                        }
                    }
                    TryExtractFromEndpointList(kind, cell, outDir, selfEps);
                }
            }
        }

        private static bool TryDeliverItemToEndpoint(EndpointEntry ep, ConduitTransitItemRecord ti)
        {
            if (ep == null || ti == null || ti.ItemId < 0) return false;
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(ti.ItemId) : null;
            if (im == null || attr == null) return false;

            if (ep.Kind == EndpointKind.Turret && ep.Turret != null)
            {
                if (!ep.Turret.IsAmmoItem(attr)) return false;
                int need = Mathf.Max(0, ep.Turret.ammoCapacity - ep.Turret.ammoCount);
                if (need <= 0) return false;
                try
                {
                    if (ep.Turret.NetHostLoadAmmo(ti.ItemId, Math.Max(1, ti.Count), out int loaded, out _) && loaded > 0)
                    {
                        ti.Count = Math.Max(0, ti.Count - loaded);
                        IndustryPersistence.Dirty = true;
                        return ti.Count <= 0;
                    }
                }
                catch { }
                return false;
            }

            if (ep.Kind == EndpointKind.Machine)
            {
                if (ep.InputInv == null || ep.Def == null) return false;
                if (!IndustryMachineRuntime.IsAcceptedInputItemForMachine(ep.Def.AttrId, ti.ItemId, attr)) return false;
            }
            else if (ep.InputInv == null)
            {
                return false;
            }

            ItemData MakeDeliveryItem(int count)
            {
                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = ti.ItemId;
                item.itemNumberFloat = Math.Max(1, count);
                if (!string.IsNullOrEmpty(ti.CoreSampleInfo))
                    item.SetProperty("zind_cs_info", ti.CoreSampleInfo);
                if (ti.EnergyWh >= 0f && IndustryEnergyStorageSystem.IsPortableCellItemId(ti.ItemId))
                    IndustryEnergyStorageSystem.SetPortableCellWh(item, ti.EnergyWh);
                return item;
            }

            try
            {
                int total = Math.Max(1, ti.Count);
                if (ep.InputInv.TryAddItem(MakeDeliveryItem(total), true, true))
                {
                    ti.Count = 0;
                    IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(ep.InputInv);
                    return true;
                }

                if (total > 1)
                {
                    int partial = Math.Max(1, total / 2);
                    if (ep.InputInv.TryAddItem(MakeDeliveryItem(partial), true, true))
                    {
                        ti.Count = total - partial;
                        IndustryPersistence.Dirty = true;
                        IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(ep.InputInv);
                        return ti.Count <= 0;
                    }
                    if (partial > 1 && ep.InputInv.TryAddItem(MakeDeliveryItem(1), true, true))
                    {
                        ti.Count = total - 1;
                        IndustryPersistence.Dirty = true;
                        IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(ep.InputInv);
                        return false;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool TryDeliverFromBeltCell(ConduitCellRecord cell, ConduitTransitItemRecord ti)
        {
            if (cell.FilterItemId >= 0 && ti.ItemId != cell.FilterItemId) return false;
            // 1. Check explicit Insert sides first, then front cell
            for (int pass = 0; pass < 2; pass++)
            {
                for (int d = 0; d < 4; d++)
                {
                    var pm = GetPortMode(cell, d);
                    bool match = (pass == 0 && pm == ConduitPortMode.Insert) ||
                                 (pass == 1 && d == cell.Dir && pm != ConduitPortMode.Disabled && pm != ConduitPortMode.Extract);
                    if (!match) continue;

                    var eps = FindEndpointsInCell(cell.GridX + DirDx[d], cell.GridY + DirDy[d], cell.ZLayer);
                    if (eps == null) continue;
                    for (int e = 0; e < eps.Count; e++)
                    {
                        if (TryDeliverItemToEndpoint(eps[e], ti))
                            return true;
                    }
                }
            }
            // 2. Check endpoint overlapping this cell (belt ending right on machine/turret/chest center)
            var selfEps = FindEndpointsInCell(cell.GridX, cell.GridY, cell.ZLayer);
            if (selfEps != null)
            {
                for (int e = 0; e < selfEps.Count; e++)
                {
                    if (CanDeliverToSameCellEndpoint(ConduitKind.Belt, cell, selfEps[e]) &&
                        TryDeliverItemToEndpoint(selfEps[e], ti))
                        return true;
                }
            }
            return false;
        }

        private static bool TryAdvanceBeltItem(ConduitCellRecord cell, ConduitTransitItemRecord ti)
        {
            ConduitCellRecord chosen = null;
            int chosenKind = (int)ConduitKind.Belt;
            int chosenDir = cell.Dir;

            bool CanFeedNeighborBelt(int d, out ConduitCellRecord nb)
            {
                nb = null;
                if (GetPortMode(cell, d) == ConduitPortMode.Disabled) return false;
                int nx = cell.GridX + DirDx[d];
                int ny = cell.GridY + DirDy[d];
                nb = GetCell(ConduitKind.Belt, nx, ny, cell.ZLayer);
                if (nb == null || GetPortMode(nb, OppositeDir(d)) == ConduitPortMode.Disabled) return false;
                if (nb.Dir == OppositeDir(d)) return false; // Never enter a belt pointing directly back at us
                if (!CanEnterTransitCell(ConduitKind.Belt, nx, ny, cell.ZLayer)) return false;
                return true;
            }

            // Pass 0: Priority to adjacent filtered side/front belts matching this item
            for (int k = 0; k < 4; k++)
            {
                int d = (cell.Dir + k) & 3;
                if (!CanFeedNeighborBelt(d, out var nb)) continue;
                if (nb.FilterItemId >= 0 && nb.FilterItemId == ti.ItemId)
                {
                    chosen = nb;
                    chosenDir = nb.Dir;
                    break;
                }
            }

            // Pass 1: Strictly go straight ahead (never jump sideways onto adjacent parallel belts!)
            if (chosen == null && CanFeedNeighborBelt(cell.Dir, out var frontNb))
            {
                if (frontNb.FilterItemId < 0 || frontNb.FilterItemId == ti.ItemId)
                {
                    chosen = frontNb;
                    chosenDir = frontNb.Dir;
                }
            }

            // Pass 2: Explicit Insert-tagged side belt splitter (round-robin) or front ItemPipe handoff
            if (chosen == null)
            {
                for (int k = 0; k < 4; k++)
                {
                    int d = (cell.Dir + k + _roundRobinCursor) & 3;
                    if (d == cell.Dir || GetPortMode(cell, d) != ConduitPortMode.Insert) continue;
                    if (!CanFeedNeighborBelt(d, out var sideNb)) continue;
                    if (sideNb.FilterItemId < 0 || sideNb.FilterItemId == ti.ItemId)
                    {
                        chosen = sideNb;
                        chosenDir = sideNb.Dir;
                        break;
                    }
                }
            }

            if (chosen == null)
            {
                int fx = cell.GridX + DirDx[cell.Dir];
                int fy = cell.GridY + DirDy[cell.Dir];
                var np = GetCell(ConduitKind.ItemPipe, fx, fy, cell.ZLayer);
                if (np != null && GetPortMode(cell, cell.Dir) != ConduitPortMode.Disabled &&
                    GetPortMode(np, OppositeDir(cell.Dir)) != ConduitPortMode.Disabled &&
                    CanEnterTransitCell(ConduitKind.ItemPipe, fx, fy, cell.ZLayer))
                {
                    chosen = np;
                    chosenKind = (int)ConduitKind.ItemPipe;
                    chosenDir = cell.Dir;
                }
            }

            if (chosen == null) return false;
            _roundRobinCursor = (_roundRobinCursor + 1) & 3;
            ti.Kind = chosenKind;
            ti.GridX = chosen.GridX;
            ti.GridY = chosen.GridY;
            ti.MoveDir = chosenDir;
            ti.Progress = Mathf.Clamp(ti.Progress - 1f, 0.02f, 0.35f);
            return true;
        }

        private static bool TryDeliverFromItemPipeCell(ConduitCellRecord cell, ConduitTransitItemRecord ti)
        {
            if (cell.FilterItemId >= 0 && ti.ItemId != cell.FilterItemId) return false;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int d = 0; d < 4; d++)
                {
                    var pm = GetPortMode(cell, d);
                    bool match = (pass == 0 && pm == ConduitPortMode.Insert) ||
                                 (pass == 1 && pm == ConduitPortMode.Auto && d == ti.MoveDir);
                    if (!match) continue;

                    var eps = FindEndpointsInCell(cell.GridX + DirDx[d], cell.GridY + DirDy[d], cell.ZLayer);
                    if (eps == null) continue;
                    for (int e = 0; e < eps.Count; e++)
                    {
                        if (TryDeliverItemToEndpoint(eps[e], ti))
                            return true;
                    }
                }
            }
            var selfEps = FindEndpointsInCell(cell.GridX, cell.GridY, cell.ZLayer);
            if (selfEps != null)
            {
                for (int e = 0; e < selfEps.Count; e++)
                {
                    if (CanDeliverToSameCellEndpoint(ConduitKind.ItemPipe, cell, selfEps[e]) &&
                        TryDeliverItemToEndpoint(selfEps[e], ti))
                        return true;
                }
            }
            return false;
        }

        private static bool TryAdvanceItemPipeItem(ConduitCellRecord cell, ConduitTransitItemRecord ti)
        {
            int nextDir = FindBfsNextPipeStep(cell, ti);
            if (nextDir < 0)
            {
                // Fallback continue straight / turn onto any adjacent non-backwards pipe
                for (int k = 0; k < 4; k++)
                {
                    int d = (ti.MoveDir + k) & 3;
                    if (d == OppositeDir(ti.MoveDir)) continue;
                    if (GetPortMode(cell, d) == ConduitPortMode.Disabled) continue;
                    int nx = cell.GridX + DirDx[d];
                    int ny = cell.GridY + DirDy[d];
                    var np = GetCell(ConduitKind.ItemPipe, nx, ny, cell.ZLayer);
                    if (np != null && GetPortMode(np, OppositeDir(d)) != ConduitPortMode.Disabled &&
                        CanEnterTransitCell(ConduitKind.ItemPipe, nx, ny, cell.ZLayer))
                    {
                        nextDir = d;
                        break;
                    }
                }
            }
            if (nextDir < 0) return false;

            int tx = cell.GridX + DirDx[nextDir];
            int ty = cell.GridY + DirDy[nextDir];
            var target = GetCell(ConduitKind.ItemPipe, tx, ty, cell.ZLayer);
            if (target == null || !CanEnterTransitCell(ConduitKind.ItemPipe, tx, ty, cell.ZLayer)) return false;

            ti.GridX = tx;
            ti.GridY = ty;
            ti.MoveDir = nextDir;
            ti.Progress = Mathf.Clamp(ti.Progress - 1f, 0.02f, 0.35f);
            return true;
        }

        private static int FindBfsNextPipeStep(ConduitCellRecord start, ConduitTransitItemRecord ti)
        {
            var cacheKey = (start.GridX, start.GridY, start.ZLayer, ti.ItemId);
            if (_pipeBfsFrameCache.TryGetValue(cacheKey, out int cachedDir))
                return cachedDir;

            int result = -1;
            _bfsVisited.Clear();
            _bfsQueue.Clear();
            _bfsVisited.Add(new CellKey(start.GridX, start.GridY, start.ZLayer));

            for (int d = 0; d < 4; d++)
            {
                if (GetPortMode(start, d) == ConduitPortMode.Disabled) continue;
                int nx = start.GridX + DirDx[d];
                int ny = start.GridY + DirDy[d];
                var np = GetCell(ConduitKind.ItemPipe, nx, ny, start.ZLayer);
                if (np == null || GetPortMode(np, OppositeDir(d)) == ConduitPortMode.Disabled) continue;
                var nk = new CellKey(nx, ny, start.ZLayer);
                if (_bfsVisited.Add(nk)) _bfsQueue.Enqueue((np, d));
            }

            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(ti.ItemId) : null;
            int safety = 0;
            while (_bfsQueue.Count > 0 && safety++ < 96 && result < 0)
            {
                var (cur, fdir) = _bfsQueue.Dequeue();
                if (cur.FilterItemId < 0 || cur.FilterItemId == ti.ItemId)
                {
                    var selfEps = FindEndpointsInCell(cur.GridX, cur.GridY, cur.ZLayer);
                    if (selfEps != null)
                    {
                        for (int e = 0; e < selfEps.Count; e++)
                        {
                            var ep = selfEps[e];
                            if (!CanDeliverToSameCellEndpoint(ConduitKind.ItemPipe, cur, ep)) continue;
                            bool selfAccepts = (ep.Kind == EndpointKind.Turret && ep.Turret != null && attr != null && ep.Turret.IsAmmoItem(attr) && ep.Turret.ammoCount < ep.Turret.ammoCapacity) ||
                                               (ep.Kind == EndpointKind.Machine && ep.InputInv != null && ep.Def != null && attr != null && IndustryMachineRuntime.IsAcceptedInputItemForMachine(ep.Def.AttrId, ti.ItemId, attr)) ||
                                               (ep.Kind == EndpointKind.Chest && ep.InputInv != null);
                            if (selfAccepts) { result = fdir; break; }
                        }
                        if (result >= 0) break;
                    }
                }
                for (int d = 0; d < 4; d++)
                {
                    var pm = GetPortMode(cur, d);
                    if (pm == ConduitPortMode.Disabled || pm == ConduitPortMode.Extract) continue;
                    int nx = cur.GridX + DirDx[d];
                    int ny = cur.GridY + DirDy[d];

                    var eps = FindEndpointsInCell(nx, ny, cur.ZLayer);
                    if (eps != null && (pm == ConduitPortMode.Insert || pm == ConduitPortMode.Auto))
                    {
                        if (cur.FilterItemId < 0 || cur.FilterItemId == ti.ItemId)
                        {
                            for (int e = 0; e < eps.Count; e++)
                            {
                                var ep = eps[e];
                                bool accepts = (ep.Kind == EndpointKind.Turret && ep.Turret != null && attr != null && ep.Turret.IsAmmoItem(attr) && ep.Turret.ammoCount < ep.Turret.ammoCapacity) ||
                                               (ep.Kind == EndpointKind.Machine && ep.InputInv != null && ep.Def != null && attr != null && IndustryMachineRuntime.IsAcceptedInputItemForMachine(ep.Def.AttrId, ti.ItemId, attr)) ||
                                               (ep.Kind == EndpointKind.Chest && ep.InputInv != null && pm == ConduitPortMode.Insert);
                                if (accepts) { result = fdir; break; }
                            }
                            if (result >= 0) break;
                        }
                    }

                    var np = GetCell(ConduitKind.ItemPipe, nx, ny, cur.ZLayer);
                    if (np != null && GetPortMode(np, OppositeDir(d)) != ConduitPortMode.Disabled)
                    {
                        var nk = new CellKey(nx, ny, cur.ZLayer);
                        if (_bfsVisited.Add(nk)) _bfsQueue.Enqueue((np, fdir));
                    }
                }
            }
            _bfsVisited.Clear();
            _bfsQueue.Clear();
            _pipeBfsFrameCache[cacheKey] = result;
            return result;
        }

        // =====================================================================
        // Conveyor Belt Physical Push (Player + Zombies / NPCs -> Traps!)
        // =====================================================================

        internal static void TickBeltCharacterPush(float dt)
        {
            if (dt <= 0.0001f || Time.timeScale <= 0.001f) return;
            var store = IndustryPersistence.CurrentStore;
            if (store == null || !store.BeltPushCharacters) return;
            EnsureCellsIndexed();
            var belts = _cells[(int)ConduitKind.Belt];
            if (belts.Count == 0) return;

            var gc = GameController.instance;
            var charList = gc?.characterList;
            if (charList == null) return;

            for (int i = 0; i < charList.Count; i++)
            {
                var c = charList[i];
                if (c == null || c.gameObject == null || !c.gameObject.activeInHierarchy) continue;
                if (c.deadFlag || c.netDeadFlag || c.scriptedMoveFreezeActive) continue;
                if (IndustryNetSync.IsClientOnly && !c.isPlayer) continue;

                var hc = c.TryCast<HumanCharacterController>();
                if (hc != null && hc.isDriving) continue;

                int z = 0;
                try { z = c.characterData != null ? c.characterData.zLevel : 0; } catch { }
                Vector2 p = c.transform.position;
                int gx = WorldToGridCoord(p.x);
                int gy = WorldToGridCoord(p.y);
                if (!belts.TryGetValue(new CellKey(gx, gy, z), out var cell) || cell == null) continue;

                bool powered = IsBeltCellPowered(cell);
                float realSpd = Mathf.Max(1.0f, c.realMoveSpeed);
                float rawBelt = c.isPlayer ? (powered ? 1.65f : 1.15f) : (powered ? 2.25f : 1.45f);
                float maxShare = c.isPlayer ? (powered ? 0.44f : 0.30f) : (powered ? 0.58f : 0.42f);
                float beltSpd = Mathf.Min(rawBelt, realSpd * maxShare);
                Vector2 dirVec = new Vector2(DirDx[cell.Dir], DirDy[cell.Dir]);
                Vector2 beltVec = dirVec * beltSpd;

                try
                {
                    var rb = c.m_rigidbody;
                    if (rb == null || rb.isKinematic) continue;

                    Vector2 inp = c.movementInput;
                    if (inp.sqrMagnitude < 0.01f)
                    {
                        if (c.isPlayer || rb.velocity.sqrMagnitude < 0.05f)
                            rb.velocity = Vector2.MoveTowards(rb.velocity, beltVec, dt * 18f);
                    }
                    else
                    {
                        float intensity = c.movementIntensity > 0.01f ? Mathf.Clamp01(c.movementIntensity) : 1f;
                        Vector2 walkDir = inp.normalized;
                        Vector2 desiredWalk = walkDir * (realSpd * intensity);
                        Vector2 targetVel = desiredWalk + beltVec;

                        if (Vector2.Dot(desiredWalk, dirVec) < -0.05f)
                        {
                            // Guarantee reverse movement remains possible (slowed, never locked!)
                            float minForward = realSpd * intensity * 0.45f;
                            float proj = Vector2.Dot(targetVel, walkDir);
                            if (proj < minForward)
                                targetVel += walkDir * (minForward - proj);
                        }
                        else if (targetVel.magnitude > realSpd * 1.48f)
                        {
                            targetVel = targetVel.normalized * (realSpd * 1.48f);
                        }
                        rb.velocity = Vector2.Lerp(rb.velocity, targetVel, Mathf.Clamp01(dt * 20f));
                    }
                }
                catch { }
            }
        }

        // =====================================================================
        // Frame Sync, Input Hotkeys & Visual Pooling (16-way Auto-Tiling + Animated Belts)
        // =====================================================================

        private static SpriteRenderer ResolveEquipmentSpriteRenderer(TerrainObject obj)
        {
            if (obj == null) return null;
            if (obj.spriteRenderer != null) return obj.spriteRenderer;
            try { return obj.GetComponentInChildren<SpriteRenderer>(true); } catch { return null; }
        }

        private static bool IsPointInsideExpandedBounds2D(Bounds b, Vector2 pt, float pad)
        {
            return pt.x >= b.min.x - pad && pt.x <= b.max.x + pad &&
                   pt.y >= b.min.y - pad && pt.y <= b.max.y + pad;
        }

        private static void UpdateWrenchEquipmentTransparency(HumanCharacterController player, bool allowFade)
        {
            _fadeWantedThisFrame.Clear();

            if (allowFade && player != null && TryGetMouseWorldGrid(player, out Vector2 mouseWp, out _, out _, out int pz))
            {
                EnsureEndpointsFresh();

                bool hasPreview1 = _isDraggingLine && _dragPreviewPath.Count > 0;
                Vector2 pv1 = Vector2.zero;
                Vector2 pv2 = Vector2.zero;
                bool hasPreview2 = false;
                if (hasPreview1)
                {
                    var last = _dragPreviewPath[_dragPreviewPath.Count - 1];
                    pv1 = GridCenter(last.x, last.y);
                    if (_dragPreviewPath.Count >= 2)
                    {
                        var prev = _dragPreviewPath[_dragPreviewPath.Count - 2];
                        pv2 = GridCenter(prev.x, prev.y);
                        hasPreview2 = true;
                    }
                }

                void EvaluateCandidate(TerrainObject obj, bool isIndustryMachine)
                {
                    if (obj == null || obj.objectData == null || obj.gameObject == null || !obj.gameObject.activeInHierarchy)
                        return;
                    if (!obj.isInUse || obj.isDestroyed || obj.destroyedFlag || obj.isLifted || obj.IsLifted)
                        return;
                    if (obj.objectData.zLayer != pz) return;

                    if (isIndustryMachine)
                    {
                        if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) return;
                    }
                    else
                    {
                        if (obj.isNetUnplacedBlueprint || !obj.objectData.craftFinishFlag) return;
                    }

                    var sr = ResolveEquipmentSpriteRenderer(obj);
                    if (sr == null) return;

                    Bounds b = sr.bounds;
                    const float pad = 0.45f;
                    bool hit = IsPointInsideExpandedBounds2D(b, mouseWp, pad) ||
                               (hasPreview1 && IsPointInsideExpandedBounds2D(b, pv1, pad)) ||
                               (hasPreview2 && IsPointInsideExpandedBounds2D(b, pv2, pad));
                    if (!hit) return;

                    IntPtr ptr = obj.Pointer;
                    _fadeWantedThisFrame.Add(ptr);
                    if (!_fadedEquipments.TryGetValue(ptr, out var st) || st == null)
                    {
                        st = new FadedEquipmentState
                        {
                            Obj = obj,
                            TargetSr = sr,
                            IsIndustryMachine = isIndustryMachine,
                            CurAlpha = sr.color.a,
                            TargetAlpha = 0.26f,
                        };
                        _fadedEquipments[ptr] = st;
                    }
                    else
                    {
                        st.Obj = obj;
                        st.TargetSr = sr;
                        st.IsIndustryMachine = isIndustryMachine;
                    }
                }

                var live = IndustryManager.GetLiveMachinesSnapshot();
                if (live != null)
                {
                    for (int i = 0; i < live.Count; i++)
                        EvaluateCandidate(live[i], true);
                }

                for (int i = 0; i < _endpoints.Count; i++)
                {
                    var ep = _endpoints[i];
                    if (ep != null && ep.Kind != EndpointKind.Machine && ep.Obj != null && !_fadeWantedThisFrame.Contains(ep.Obj.Pointer))
                        EvaluateCandidate(ep.Obj, false);
                }
            }

            if (_fadedEquipments.Count == 0) return;

            _fadeRemoveScratch.Clear();
            float step = Mathf.Max(0.01f, Time.unscaledDeltaTime * 5.2f);
            foreach (var kv in _fadedEquipments)
            {
                IntPtr ptr = kv.Key;
                var st = kv.Value;
                if (st == null || st.Obj == null || st.Obj.objectData == null || st.Obj.gameObject == null ||
                    !st.Obj.gameObject.activeInHierarchy || st.Obj.isDestroyed || st.Obj.destroyedFlag ||
                    st.Obj.isLifted || st.Obj.IsLifted || st.TargetSr == null)
                {
                    if (st != null && st.IsIndustryMachine && st.Obj != null)
                        try { IndustryMachineAnimator.SetVisualAlphaMul(st.Obj, 1f); } catch { }
                    _fadeRemoveScratch.Add(ptr);
                    continue;
                }

                if (st.IsIndustryMachine && !IndustryMachineRuntime.IsMachineBuiltAndReady(st.Obj))
                {
                    Color rc = st.TargetSr.color;
                    st.TargetSr.color = new Color(rc.r, rc.g, rc.b, 1f);
                    try { IndustryMachineAnimator.SetVisualAlphaMul(st.Obj, 1f); } catch { }
                    _fadeRemoveScratch.Add(ptr);
                    continue;
                }

                st.TargetAlpha = _fadeWantedThisFrame.Contains(ptr) ? 0.26f : 1.0f;
                st.CurAlpha = Mathf.MoveTowards(st.CurAlpha, st.TargetAlpha, step);

                Color c = st.TargetSr.color;
                st.TargetSr.color = new Color(c.r, c.g, c.b, st.CurAlpha);
                if (st.IsIndustryMachine)
                    IndustryMachineAnimator.SetVisualAlphaMul(st.Obj, st.CurAlpha);

                if (st.TargetAlpha >= 0.999f && st.CurAlpha >= 0.999f)
                {
                    st.TargetSr.color = new Color(c.r, c.g, c.b, 1f);
                    if (st.IsIndustryMachine)
                        IndustryMachineAnimator.SetVisualAlphaMul(st.Obj, 1f);
                    _fadeRemoveScratch.Add(ptr);
                }
            }

            for (int i = 0; i < _fadeRemoveScratch.Count; i++)
                _fadedEquipments.Remove(_fadeRemoveScratch[i]);
            _fadeRemoveScratch.Clear();
        }

        internal static void TickFrame(HumanCharacterController player, bool uiBlocked)
        {
            if (player == null) return;
            bool wrenchActive = IsWrenchInteractionActive(player);

            if (!wrenchActive)
            {
                if (_isDraggingLine) CancelDragPreview(silent: true);
            }
            else
            {
                if (_isDraggingLine)
                {
                    if (Input.GetKeyDown(KeyCode.Escape))
                    {
                        CancelDragPreview(silent: false);
                    }
                    else
                    {
                        if (Input.GetKeyDown(KeyCode.R))
                        {
                            _dragHorizontalFirst = !_dragHorizontalFirst;
                            ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                                _dragHorizontalFirst ? "折线拐向：先横向 -> 后纵向" : "折线拐向：先纵向 -> 后横向",
                                _dragHorizontalFirst ? "Turn Order: Horizontal -> Vertical" : "Turn Order: Vertical -> Horizontal"), false);
                        }
                        if (TryGetMouseWorldGrid(player, out _, out int gx, out int gy, out _))
                            RebuildDragPreview(gx, gy);
                    }
                }
            }

            bool allowPreview = wrenchActive && !uiBlocked;
            UpdateWrenchEquipmentTransparency(player, allowPreview);
            RenderWorldConduitsAndPreview(player, allowPreview);
        }

        private static void EnsureGraphicsBuilt()
        {
            if (_gfxReady) return;
            _gfxReady = true;

            string modDir = ZedIndustryPlugin.ModDirectory ?? "";
            string conduitDir = !string.IsNullOrEmpty(modDir) ? Path.Combine(modDir, "assets", "conduits") : "";

            Sprite LoadConduitDiskSprite(string fileName, float ppu = 32f)
            {
                if (string.IsNullOrEmpty(conduitDir)) return null;
                return IndustryCatalog.LoadSpriteFromDisk(Path.Combine(conduitDir, fileName), ppu, new Vector2(0.5f, 0.5f));
            }

            _beltFrames = new Sprite[4];
            for (int f = 0; f < 4; f++)
                _beltFrames[f] = LoadConduitDiskSprite("belt_frame_" + f + ".png", 32f) ?? BuildBeltFrameSprite(f);

            string[] pipePrefixes = { "item_pipe_m", "fluid_pipe_m", "power_cable_m" };
            _pipeSprites = new Sprite[3, 16];
            for (int kindIdx = 0; kindIdx < 3; kindIdx++)
            {
                for (int mask = 0; mask < 16; mask++)
                    _pipeSprites[kindIdx, mask] = LoadConduitDiskSprite(pipePrefixes[kindIdx] + mask + ".png", 32f)
                                                  ?? BuildPipeTileSprite((ConduitKind)(kindIdx + 1), mask);
            }

            _portSprites = new Sprite[3];
            _portSprites[0] = LoadConduitDiskSprite("port_extract.png", 32f)
                              ?? BuildPortMarkerSprite(new Color(0.78f, 0.52f, 0.22f, 1f), isArrowIn: false, isDisabled: false);
            _portSprites[1] = LoadConduitDiskSprite("port_insert.png", 32f)
                              ?? BuildPortMarkerSprite(new Color(0.32f, 0.62f, 0.38f, 1f), isArrowIn: true, isDisabled: false);
            _portSprites[2] = LoadConduitDiskSprite("port_disabled.png", 32f)
                              ?? BuildPortMarkerSprite(new Color(0.68f, 0.26f, 0.24f, 1f), isArrowIn: false, isDisabled: true);

            _previewArrowSprite = BuildPreviewGhostSprite(withArrow: true);
            _previewNodeSprite = BuildPreviewGhostSprite(withArrow: false);
        }

        private static Sprite TextureToWorldSprite(Texture2D tex, float ppu = 64f)
        {
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinnedGfx.Add(tex);
            _pinnedGfx.Add(sp);
            return sp;
        }

        private static Sprite BuildBeltFrameSprite(int frame)
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var px = new Color32[64 * 64];
            int shift = frame * 16;
            Color32 outline = new Color32(18, 20, 24, 255);
            Color32 rail = new Color32(84, 92, 104, 255);
            Color32 railHi = new Color32(132, 142, 156, 255);
            Color32 rivet = new Color32(236, 172, 54, 255);
            Color32 rubberA = new Color32(42, 46, 52, 255);
            Color32 rubberB = new Color32(58, 63, 72, 255);
            Color32 arrowHi = new Color32(252, 198, 72, 255);
            Color32 arrowBase = new Color32(230, 126, 24, 255);

            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    if (y < 4 || y > 59) continue;
                    Color32 c;
                    if (y == 4 || y == 59) c = outline;
                    else if (y == 6 || y == 57) c = railHi;
                    else if (y < 10 || y > 53)
                    {
                        c = (x % 16 == 4 && (y == 7 || y == 56)) ? rivet : rail;
                    }
                    else
                    {
                        int dy = Mathf.Abs(y - 31);
                        int pat = (x - shift + dy + 256) % 16;
                        c = pat < 8 ? rubberA : rubberB;
                        int cx1 = (18 + shift) % 64;
                        int cx2 = (50 + shift) % 64;
                        int needOff = 7 - dy / 2;
                        for (int k = 0; k < 2; k++)
                        {
                            int cx = k == 0 ? cx1 : cx2;
                            int dx = ((x - (cx + needOff)) + 64) % 64;
                            if (dy <= 14 && dx >= 0 && dx <= 3)
                                c = dx <= 1 ? arrowHi : arrowBase;
                        }
                    }
                    px[y * 64 + x] = c;
                }
            }
            tex.SetPixels32(px);
            return TextureToWorldSprite(tex);
        }

        private static Sprite BuildPipeTileSprite(ConduitKind kind, int mask)
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var px = new Color32[64 * 64];

            Color32 outline = new Color32(18, 20, 26, 255);
            Color32 shellDark, shellLight, coreDark, coreBright;
            int halfW;
            if (kind == ConduitKind.ItemPipe)
            {
                shellDark = new Color32(82, 92, 106, 255);
                shellLight = new Color32(142, 156, 174, 255);
                coreDark = new Color32(34, 114, 138, 255);
                coreBright = new Color32(106, 214, 232, 255);
                halfW = 10;
            }
            else if (kind == ConduitKind.FluidPipe)
            {
                shellDark = new Color32(142, 82, 38, 255);
                shellLight = new Color32(218, 146, 78, 255);
                coreDark = new Color32(26, 98, 178, 255);
                coreBright = new Color32(84, 198, 255, 255);
                halfW = 7;
            }
            else
            {
                shellDark = new Color32(42, 44, 50, 255);
                shellLight = new Color32(86, 90, 98, 255);
                coreDark = new Color32(196, 136, 24, 255);
                coreBright = new Color32(248, 202, 56, 255);
                halfW = 6;
            }

            void DrawBox(int x0, int y0, int x1, int y1, bool horiz)
            {
                for (int y = Mathf.Max(0, y0); y <= Mathf.Min(63, y1); y++)
                {
                    for (int x = Mathf.Max(0, x0); x <= Mathf.Min(63, x1); x++)
                    {
                        int dEdge = horiz ? Mathf.Min(y - y0, y1 - y) : Mathf.Min(x - x0, x1 - x);
                        Color32 c;
                        if (dEdge == 0 || x == 0 || x == 63 || y == 0 || y == 63) c = shellDark;
                        else if (dEdge <= 2) c = (horiz ? y < (y0 + y1) / 2 : x < (x0 + x1) / 2) ? shellLight : shellDark;
                        else
                        {
                            if (kind == ConduitKind.PowerCable)
                                c = (((x + y) / 4) % 2 == 0) ? coreBright : coreDark;
                            else
                                c = dEdge >= halfW - 2 ? coreBright : coreDark;
                        }
                        px[y * 64 + x] = c;
                    }
                }
            }

            int cLo = 32 - halfW - 2;
            int cHi = 32 + halfW + 1;
            if ((mask & 1) != 0) DrawBox(32, 32 - halfW, 63, 32 + halfW - 1, true);
            if ((mask & 4) != 0) DrawBox(0, 32 - halfW, 32, 32 + halfW - 1, true);
            if ((mask & 2) != 0) DrawBox(32 - halfW, 32, 32 + halfW - 1, 63, false);
            if ((mask & 8) != 0) DrawBox(32 - halfW, 0, 32 + halfW - 1, 32, false);
            DrawBox(cLo, cLo, cHi, cHi, true);

            // Outer 1px crisp dark border
            var outPx = (Color32[])px.Clone();
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    if (px[y * 64 + x].a == 0)
                    {
                        bool touch = (x > 0 && px[y * 64 + x - 1].a > 0) ||
                                     (x < 63 && px[y * 64 + x + 1].a > 0) ||
                                     (y > 0 && px[(y - 1) * 64 + x].a > 0) ||
                                     (y < 63 && px[(y + 1) * 64 + x].a > 0);
                        if (touch) outPx[y * 64 + x] = outline;
                    }
                }
            }

            tex.SetPixels32(outPx);
            return TextureToWorldSprite(tex);
        }

        private static Sprite BuildPortMarkerSprite(Color tint, bool isArrowIn, bool isDisabled)
        {
            var tex = new Texture2D(24, 24, TextureFormat.RGBA32, false);
            var px = new Color32[24 * 24];
            Color32 col = (Color32)tint;
            Color32 dark = new Color32(16, 18, 22, 255);

            for (int y = 4; y < 20; y++)
            {
                for (int x = 4; x < 20; x++)
                {
                    if (isDisabled)
                    {
                        int dy = Mathf.Abs(y - 12);
                        int dx = Mathf.Abs(x - 12);
                        if (Mathf.Abs(dx - dy) <= 1 && dx <= 6)
                            px[y * 24 + x] = col;
                        else if (Mathf.Abs(dx - dy) <= 2 && dx <= 7)
                            px[y * 24 + x] = dark;
                    }
                    else
                    {
                        int dy = Mathf.Abs(y - 12);
                        int tipX = isArrowIn ? (8 + dy) : (16 - dy);
                        bool inside = isArrowIn ? (x >= tipX && x <= 17 && dy <= 6) : (x >= 7 && x <= tipX && dy <= 6);
                        if (inside) px[y * 24 + x] = col;
                    }
                }
            }
            tex.SetPixels32(px);
            return TextureToWorldSprite(tex, 48f);
        }

        private static Sprite BuildPreviewGhostSprite(bool withArrow)
        {
            var tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            var px = new Color32[32 * 32];
            Color32 border = new Color32(255, 255, 255, 235);
            Color32 fill = new Color32(255, 255, 255, 115);

            for (int y = 2; y < 30; y++)
            {
                for (int x = 2; x < 30; x++)
                {
                    bool edge = x <= 3 || x >= 28 || y <= 3 || y >= 28;
                    Color32 c = edge ? border : fill;
                    if (withArrow)
                    {
                        int dy = Mathf.Abs(y - 16);
                        if (dy <= 6 && x >= 11 && x <= 21 - dy) c = border;
                    }
                    px[y * 32 + x] = c;
                }
            }
            tex.SetPixels32(px);
            return TextureToWorldSprite(tex, 32f);
        }

        private static void EnsureWorldPoolRoot()
        {
            if (_worldPoolRoot != null) return;
            var go = new GameObject("ZInd_ConduitWorldRoot");
            go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            _worldPoolRoot = go.transform;
        }

        private static SpriteRenderer RentSr(List<SpriteRenderer> pool, ref int usedCount, string prefix)
        {
            EnsureWorldPoolRoot();
            while (pool.Count <= usedCount)
            {
                var go = new GameObject(prefix + "_" + pool.Count);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetParent(_worldPoolRoot, false);
                var sr = go.AddComponent<SpriteRenderer>();
                pool.Add(sr);
            }
            var ret = pool[usedCount++];
            if (!ret.gameObject.activeSelf) ret.gameObject.SetActive(true);
            return ret;
        }

        private static void RenderWorldConduitsAndPreview(HumanCharacterController player, bool allowPreview)
        {
            EnsureCellsIndexed();
            EnsureGraphicsBuilt();

            int pz = player?.characterData != null ? player.characterData.zLevel : 0;
            Vector2 pPos = player != null ? (Vector2)player.transform.position : Vector2.zero;
            int minGx = WorldToGridCoord(pPos.x - 24f);
            int maxGx = WorldToGridCoord(pPos.x + 24f);
            int minGy = WorldToGridCoord(pPos.y - 18f);
            int maxGy = WorldToGridCoord(pPos.y + 18f);

            int groundLayerId = 0;
            int groundBaseOrder = 10;
            try
            {
                var mc = MapController.instance;
                var tr = mc?.tilemap_surfaceDecal?.GetComponent<Renderer>()
                      ?? mc?.tilemap_surface?.GetComponent<Renderer>();
                if (tr != null)
                {
                    groundLayerId = tr.sortingLayerID;
                    groundBaseOrder = tr.sortingOrder + 2;
                }
            }
            catch { }

            int srIdx = 0;
            int beltFrame = Mathf.FloorToInt(Time.unscaledTime * 8f) & 3;
            int beltFastFrame = Mathf.FloorToInt(Time.unscaledTime * 14f) & 3;

            for (int k = 0; k < 4; k++)
            {
                var kind = (ConduitKind)k;
                var map = _cells[k];
                if (map.Count == 0) continue;

                foreach (var kv in map)
                {
                    var key = kv.Key;
                    if (key.Z != pz || key.X < minGx || key.X > maxGx || key.Y < minGy || key.Y > maxGy) continue;
                    var cell = kv.Value;
                    Vector3 center = new Vector3(key.X + 0.5f, key.Y + 0.5f, 0f);

                    var sr = RentSr(_conduitSrPool, ref srIdx, "ZInd_C");
                    sr.sortingLayerID = groundLayerId;
                    sr.transform.localScale = Vector3.one;

                    if (kind == ConduitKind.Belt)
                    {
                        bool powered = IsBeltCellPowered(cell);
                        sr.sprite = _beltFrames[powered ? beltFastFrame : beltFrame];
                        sr.color = powered ? new Color(1.0f, 0.98f, 0.92f, 1f) : Color.white;
                        sr.sortingOrder = groundBaseOrder;
                        sr.transform.position = center;
                        sr.transform.rotation = Quaternion.Euler(0f, 0f, cell.Dir * 90f);
                    }
                    else
                    {
                        int mask = ComputePipeVisualMask(kind, cell);
                        sr.sprite = _pipeSprites[k - 1, mask];
                        sr.transform.rotation = Quaternion.identity;
                        Vector3 off = Vector3.zero;
                        int orderOff = 4;
                        Color tint = Color.white;
                        if (kind == ConduitKind.FluidPipe)
                        {
                            off = new Vector3(-0.14f, -0.14f, 0f);
                            orderOff = 1;
                            bool wet = _fluidNetByCell.TryGetValue(key, out int fn) && _pressurizedFluidNets.Contains(fn);
                            tint = wet ? Color.white : new Color(0.84f, 0.85f, 0.87f, 0.96f);
                        }
                        else if (kind == ConduitKind.PowerCable)
                        {
                            off = new Vector3(0.14f, -0.14f, 0f);
                            orderOff = 2;
                            bool lit = _powerNetByCell.TryGetValue(key, out int pn) && _poweredNets.Contains(pn);
                            tint = lit ? Color.white : new Color(0.82f, 0.81f, 0.80f, 0.96f);
                        }
                        sr.color = tint;
                        sr.sortingOrder = groundBaseOrder + orderOff;
                        sr.transform.position = center + off;
                    }

                    // Render explicit Port markers (Extract / Insert / Disabled)
                    for (int d = 0; d < 4; d++)
                    {
                        var pm = GetPortMode(cell, d);
                        if (pm == ConduitPortMode.Auto) continue;
                        var psr = RentSr(_conduitSrPool, ref srIdx, "ZInd_C");
                        psr.sprite = _portSprites[(int)pm - 1];
                        psr.color = Color.white;
                        psr.sortingLayerID = groundLayerId;
                        psr.sortingOrder = groundBaseOrder + 5;
                        psr.transform.localScale = Vector3.one;
                        psr.transform.rotation = Quaternion.Euler(0f, 0f, d * 90f);
                        psr.transform.position = center + new Vector3(DirDx[d] * 0.34f, DirDy[d] * 0.34f, 0f);
                    }
                }
            }
            for (int i = srIdx; i < _conduitSrPool.Count; i++)
                if (_conduitSrPool[i].gameObject.activeSelf) _conduitSrPool[i].gameObject.SetActive(false);

            // Transit items visual pool (group nearby same-type stacks & render layered icons + badge queue)
            int trIdx = 0;
            int grpPoolIdx = 0;
            _renderTransitGroups.Clear();
            _renderTransitList.Clear();
            _transitBadgeQueue.Clear();

            var transit = IndustryPersistence.CurrentStore.TransitItems;
            for (int i = 0; i < transit.Count; i++)
            {
                var ti = transit[i];
                if (ti == null || ti.ItemId < 0 || ti.ZLayer != pz) continue;
                if (ti.GridX < minGx || ti.GridX > maxGx || ti.GridY < minGy || ti.GridY > maxGy) continue;

                float clampedProg = Mathf.Clamp01(ti.Progress);
                int bucket = Mathf.Clamp(Mathf.FloorToInt(clampedProg * 3f), 0, 2);
                var gKey = (ti.Kind, ti.GridX, ti.GridY, ti.ItemId, bucket);
                if (!_renderTransitGroups.TryGetValue(gKey, out var grp) || grp == null)
                {
                    if (grpPoolIdx < _renderGroupPool.Count)
                    {
                        grp = _renderGroupPool[grpPoolIdx];
                    }
                    else
                    {
                        grp = new RenderTransitGroup();
                        _renderGroupPool.Add(grp);
                    }
                    grpPoolIdx++;
                    grp.Kind = ti.Kind;
                    grp.GridX = ti.GridX;
                    grp.GridY = ti.GridY;
                    grp.ItemId = ti.ItemId;
                    grp.TotalCount = 0;
                    grp.SumProgress = 0f;
                    grp.Samples = 0;
                    grp.MoveDir = Mathf.Clamp(ti.MoveDir, 0, 3);
                    _renderTransitGroups[gKey] = grp;
                    _renderTransitList.Add(grp);
                }
                grp.TotalCount += Math.Max(1, ti.Count);
                grp.SumProgress += clampedProg;
                grp.Samples++;
                grp.MoveDir = Mathf.Clamp(ti.MoveDir, 0, 3);
            }

            for (int i = 0; i < _renderTransitList.Count; i++)
            {
                var g = _renderTransitList[i];
                Sprite isp = ResolveNormalizedItemSprite(g.ItemId);
                if (isp == null) continue;

                float avgProg = g.SumProgress / Math.Max(1, g.Samples);
                float dShift = Mathf.Clamp01(avgProg) - 0.5f;
                Vector3 pos = new Vector3(g.GridX + 0.5f + DirDx[g.MoveDir] * dShift, g.GridY + 0.5f + DirDy[g.MoveDir] * dShift, 0f);

                float maxDim = Mathf.Max(isp.bounds.size.x, isp.bounds.size.y);
                float scale = maxDim > 0.01f ? (0.42f / maxDim) : 0.42f;
                Color baseTint = g.Kind == (int)ConduitKind.ItemPipe ? new Color(1f, 0.96f, 0.85f, 0.92f) : Color.white;
                int layers = g.TotalCount >= 8 ? 3 : (g.TotalCount >= 2 ? 2 : 1);

                for (int l = layers - 1; l >= 0; l--)
                {
                    var sr = RentSr(_transitSrPool, ref trIdx, "ZInd_T");
                    sr.sprite = isp;
                    sr.sortingLayerID = groundLayerId;
                    sr.sortingOrder = groundBaseOrder + 3 + (layers - 1 - l);
                    float shade = l == 0 ? 1.0f : (l == 1 ? 0.78f : 0.60f);
                    sr.color = new Color(baseTint.r * shade, baseTint.g * shade, baseTint.b * shade, baseTint.a);
                    sr.transform.rotation = Quaternion.identity;
                    sr.transform.position = pos + new Vector3(l * 0.032f, -l * 0.032f, 0f);
                    sr.transform.localScale = new Vector3(scale, scale, 1f);
                }

                if (g.TotalCount > 1 && _transitBadgeQueue.Count < 48)
                {
                    _transitBadgeQueue.Add(new TransitBadgeInfo
                    {
                        WorldPos = pos + new Vector3(0.16f, -0.14f, 0f),
                        Count = g.TotalCount,
                    });
                }
            }
            for (int i = trIdx; i < _transitSrPool.Count; i++)
                if (_transitSrPool[i].gameObject.activeSelf) _transitSrPool[i].gameObject.SetActive(false);

            // Drag preview pool (above machines so path is crystal clear!)
            int pvIdx = 0;
            if (allowPreview && _wrenchMode <= WrenchMode.LayPowerCable && _isDraggingLine && _dragPreviewPath.Count > 0)
            {
                Color pvCol = _wrenchMode switch
                {
                    WrenchMode.LayBelt => new Color(0.82f, 0.56f, 0.22f, 0.72f),
                    WrenchMode.LayItemPipe => new Color(0.42f, 0.64f, 0.72f, 0.72f),
                    WrenchMode.LayFluidPipe => new Color(0.34f, 0.52f, 0.68f, 0.72f),
                    _ => new Color(0.78f, 0.64f, 0.26f, 0.72f),
                };
                Color blockedCol = new Color(0.95f, 0.22f, 0.18f, 0.88f);
                int pLayerId = groundLayerId;
                int pOrder = groundBaseOrder + 60;
                try
                {
                    if (player?.srList != null && player.srList.Count > 0 && player.srList[0] != null)
                    {
                        pLayerId = player.srList[0].sortingLayerID;
                        pOrder = player.srList[0].sortingOrder + 30;
                    }
                }
                catch { }

                for (int i = 0; i < _dragPreviewPath.Count; i++)
                {
                    var st = _dragPreviewPath[i];
                    var sr = RentSr(_previewSrPool, ref pvIdx, "ZInd_P");
                    sr.sprite = _wrenchMode == WrenchMode.LayBelt ? _previewArrowSprite : _previewNodeSprite;
                    bool blocked = IsCellBlockedByEquipment(st.x, st.y, _dragStartZ, out _);
                    sr.color = blocked ? blockedCol : pvCol;
                    sr.sortingLayerID = pLayerId;
                    sr.sortingOrder = pOrder;
                    sr.transform.localScale = Vector3.one;
                    sr.transform.position = new Vector3(st.x + 0.5f, st.y + 0.5f, 0f);
                    sr.transform.rotation = _wrenchMode == WrenchMode.LayBelt ? Quaternion.Euler(0f, 0f, st.dir * 90f) : Quaternion.identity;
                }
            }
            for (int i = pvIdx; i < _previewSrPool.Count; i++)
                if (_previewSrPool[i].gameObject.activeSelf) _previewSrPool[i].gameObject.SetActive(false);
        }

        private static Sprite ResolveNormalizedItemSprite(int itemId)
        {
            if (IndustryCatalog.ItemsById.TryGetValue(itemId, out var def) && def?.Sprite != null)
                return def.Sprite;
            try
            {
                var im = ItemManager.instance;
                var sp = im != null ? im.GetItemSprite(itemId) : null;
                if (sp != null)
                {
                    if (_normalizedItemSpriteCache.TryGetValue(sp.Pointer, out var cached)) return cached;
                    _normalizedItemSpriteCache[sp.Pointer] = sp;
                    return sp;
                }
            }
            catch { }
            return null;
        }

        private static int ComputePipeVisualMask(ConduitKind kind, ConduitCellRecord cell)
        {
            int mask = 0;
            for (int d = 0; d < 4; d++)
            {
                if (GetPortMode(cell, d) == ConduitPortMode.Disabled) continue;
                int nx = cell.GridX + DirDx[d];
                int ny = cell.GridY + DirDy[d];
                var nb = GetCell(kind, nx, ny, cell.ZLayer);
                if (nb != null && GetPortMode(nb, OppositeDir(d)) != ConduitPortMode.Disabled)
                {
                    mask |= 1 << d;
                    continue;
                }
                var eps = FindEndpointsInCell(nx, ny, cell.ZLayer);
                if (eps != null && eps.Count > 0)
                {
                    for (int e = 0; e < eps.Count; e++)
                    {
                        var ep = eps[e];
                        if ((kind == ConduitKind.PowerCable && (ep.Kind == EndpointKind.Machine || ep.Kind == EndpointKind.VanillaPower)) ||
                            (kind == ConduitKind.FluidPipe && ep.Kind == EndpointKind.Machine) ||
                            (kind == ConduitKind.ItemPipe && ep.Kind != EndpointKind.VanillaPower))
                        {
                            mask |= 1 << d;
                            break;
                        }
                    }
                }
            }
            return mask;
        }

        // =====================================================================
        // Wasteland Dark-Amber Wrench HUD (OnGUI)
        // =====================================================================

        private static Texture2D MakeSolidTex(Color c)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Point;
            Color32 c32 = (Color32)c;
            t.SetPixels32(new[] { c32, c32, c32, c32 });
            t.Apply(false, false);
            _pinnedGfx.Add(t);
            return t;
        }

        private static void EnsureStyles()
        {
            if (_stylesReady && _stPanel != null) return;
            _stylesReady = true;
            try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
            if (_uiFont == null) _uiFont = GUI.skin.font;

            Texture2D bgDark = MakeSolidTex(new Color(0.075f, 0.075f, 0.080f, 0.94f));
            Texture2D border = MakeSolidTex(new Color(0.35f, 0.29f, 0.22f, 0.95f));
            Texture2D hdr = MakeSolidTex(new Color(0.14f, 0.14f, 0.15f, 1f));
            Texture2D amber = MakeSolidTex(new Color(0.851f, 0.502f, 0.161f, 1f));
            Texture2D btnN = MakeSolidTex(new Color(0.18f, 0.19f, 0.21f, 1f));

            GUIStyle Box(Texture2D tex)
            {
                var s = new GUIStyle(GUI.skin.box);
                s.normal.background = tex;
                s.hover.background = tex;
                s.active.background = tex;
                s.focused.background = tex;
                return s;
            }
            _stPanel = Box(bgDark);
            _stBorder = Box(border);
            _stHeader = Box(hdr);
            _stAmber = Box(amber);

            _stBtn = new GUIStyle(GUI.skin.button);
            _stBtn.font = _uiFont;
            _stBtn.fontSize = 12;
            _stBtn.normal.background = btnN;
            _stBtn.hover.background = border;
            _stBtn.active.background = hdr;
            _stBtn.normal.textColor = new Color(0.92f, 0.92f, 0.90f, 1f);
            _stBtn.hover.textColor = Color.white;
            _stBtn.alignment = TextAnchor.MiddleCenter;

            _stBtnActive = new GUIStyle(_stBtn);
            _stBtnActive.normal.background = amber;
            _stBtnActive.hover.background = amber;
            _stBtnActive.normal.textColor = new Color(0.07f, 0.07f, 0.07f, 1f);

            GUIStyle Lbl(int sz, Color col)
            {
                var s = new GUIStyle(GUI.skin.label);
                s.font = _uiFont;
                s.fontSize = sz;
                s.normal.textColor = col;
                s.padding.top = 0;
                s.padding.bottom = 0;
                s.alignment = TextAnchor.MiddleLeft;
                return s;
            }
            _stLabel = Lbl(12, new Color(0.95f, 0.93f, 0.88f, 1f));
            _stMuted = Lbl(11, new Color(0.72f, 0.74f, 0.78f, 1f));
            _stWarn = Lbl(11, new Color(0.98f, 0.76f, 0.26f, 1f));

            _stBadgeShadow = Lbl(11, new Color(0.03f, 0.03f, 0.04f, 0.95f));
            _stBadgeShadow.alignment = TextAnchor.MiddleCenter;

            _stBadgeText = Lbl(11, new Color(1.0f, 0.92f, 0.56f, 1f));
            _stBadgeText.alignment = TextAnchor.MiddleCenter;
        }

        private static void DrawTransitStackBadges(HumanCharacterController player)
        {
            if (_transitBadgeQueue.Count == 0 || player == null) return;
            if (IsWorldOverlayHiddenByUi(player)) return;
            var cam = CameraControl.mainCam ?? Camera.main;
            if (cam == null) return;

            EnsureStyles();

            int sw = Screen.width;
            int sh = Screen.height;
            for (int i = 0; i < _transitBadgeQueue.Count; i++)
            {
                var b = _transitBadgeQueue[i];
                if (b.Count <= 1) continue;
                Vector3 sp = cam.WorldToScreenPoint(b.WorldPos);
                if (sp.z <= 0f) continue;
                float guiX = sp.x;
                float guiY = sh - sp.y;
                if (guiX < -30f || guiX > sw + 30f || guiY < -30f || guiY > sh + 30f) continue;

                string txt = "×" + b.Count;
                Rect rMain = new Rect(guiX - 20f, guiY - 9f, 40f, 18f);
                Rect rShadow = new Rect(guiX - 19f, guiY - 8f, 40f, 18f);
                GUI.Label(rShadow, txt, _stBadgeShadow);
                GUI.Label(rMain, txt, _stBadgeText);
            }
        }

        internal static void DrawOnGUI()
        {
            _hudRects.Clear();
            var player = GameController.instance?.playerCharacter;
            DrawTransitStackBadges(player);
            if (!IsWrenchInteractionActive(player)) return;

            EnsureStyles();

            float w = Mathf.Min(780f, Screen.width - 24f);
            float h = (_wrenchMode == WrenchMode.Configure || _wrenchMode == WrenchMode.Dismantle) ? 94f : 72f;
            float x = (Screen.width - w) * 0.5f;
            float safeBottomY = IndustryMachineUI.GetBottomShortcutSafeTopGuiY(204f);
            float y = Mathf.Max(16f, safeBottomY - h);
            Rect r = new Rect(x, y, w, h);
            _hudRects.Add(r);

            GUI.Box(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), GUIContent.none, _stBorder);
            GUI.Box(r, GUIContent.none, _stPanel);
            GUI.Box(new Rect(r.x, r.y, r.width, 2f), GUIContent.none, _stAmber);

            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
            int cntBelt = freeBuild ? 0 : CountCarriedItemByGuid(player, IndustryCatalog.G_PART_CONVEYOR_BELT);
            int cntPipe = freeBuild ? 0 : CountCarriedItemByGuid(player, IndustryCatalog.G_PART_LOGISTICS_PIPE);
            int cntFluid = freeBuild ? 0 : CountCarriedItemByGuid(player, IndustryCatalog.G_PART_FLUID_PIPE);
            int cntCable = freeBuild ? 0 : CountCarriedItemByGuid(player, IndustryCatalog.G_PART_POWER_CABLE);

            (WrenchMode mode, string label)[] tabs =
            {
                (WrenchMode.LayBelt, freeBuild ? IndustryL10n.L("传送带 (免费)", "Belt (Free)") : IndustryL10n.L($"传送带 ({cntBelt})", $"Belt ({cntBelt})")),
                (WrenchMode.LayItemPipe, freeBuild ? IndustryL10n.L("物流管 (免费)", "Item Pipe (Free)") : IndustryL10n.L($"物流管 ({cntPipe})", $"Item Pipe ({cntPipe})")),
                (WrenchMode.LayFluidPipe, freeBuild ? IndustryL10n.L("输水管 (免费)", "Fluid (Free)") : IndustryL10n.L($"输水管 ({cntFluid})", $"Fluid ({cntFluid})")),
                (WrenchMode.LayPowerCable, freeBuild ? IndustryL10n.L("电缆 (免费)", "Cable (Free)") : IndustryL10n.L($"电缆 ({cntCable})", $"Cable ({cntCable})")),
                (WrenchMode.Configure, IndustryL10n.L("调口/转向", "Configure")),
                (WrenchMode.Dismantle, IndustryL10n.L("无损快拆", "Dismantle")),
            };

            float gap = 5f;
            float bw = (r.width - 16f - gap * (tabs.Length - 1)) / tabs.Length;
            for (int i = 0; i < tabs.Length; i++)
            {
                bool sel = _wrenchMode == tabs[i].mode;
                if (GUI.Button(new Rect(r.x + 8f + i * (bw + gap), r.y + 6f, bw, 28f), tabs[i].label, sel ? _stBtnActive : _stBtn))
                {
                    IndustryMachineUI.ArmClickBlock(0.18f);
                    CancelDragPreview(silent: true);
                    _wrenchMode = tabs[i].mode;
                }
            }

            string hint;
            if (_wrenchMode <= WrenchMode.LayPowerCable)
            {
                string fbPreCn = freeBuild ? "[免费建造] " : "";
                string fbPreEn = freeBuild ? "[Free Build] " : "";
                int blockedCnt = 0;
                if (_isDraggingLine)
                {
                    for (int i = 0; i < _dragPreviewPath.Count; i++)
                        if (IsCellBlockedByEquipment(_dragPreviewPath[i].x, _dragPreviewPath[i].y, _dragStartZ, out _))
                            blockedCnt++;
                }
                string blkCn = blockedCnt > 0 ? $" | 红格 {blockedCnt} 处与设备重叠(自动跳过)" : "";
                string blkEn = blockedCnt > 0 ? $" | {blockedCnt} red overlap(skipped)" : "";
                hint = _isDraggingLine
                    ? IndustryL10n.L(
                        $"{fbPreCn}预铺中：共 {_dragPreviewPath.Count} 格 | 左键落地 | [R] 拐向 | 右键取消{blkCn}",
                        $"{fbPreEn}Preview {_dragPreviewPath.Count} | LMB Place | [R] Turn | RMB Cancel{blkEn}")
                    : IndustryL10n.L(
                        $"{fbPreCn}操作：左键两点/拖拽直角秒铺 | [R] 切拐向 | 右键切模式 | 移到设备可半透明透视",
                        $"{fbPreEn}LMB drag/2-click L-lay | [R] Turn | RMB Mode | Aim at machines for see-through");
            }
            else if (_wrenchMode == WrenchMode.Configure)
            {
                hint = IndustryL10n.L(
                    "操作：点格边缘调接口(抽出/导入/断开) | 点带中心旋转 / [Shift+左键]整条反转 | 点机器开关电",
                    "Click cell edge: Extract/Insert/Disabled | Center: Rotate / [Shift] Reverse belt | Machine: Power ON/OFF");
            }
            else
            {
                hint = IndustryL10n.L(
                    "操作：左键无损拆单节管带或打包机器（在途物资全退包）| [Shift+左键] 一键整条无损快拆",
                    "LMB: Pack single conduit/machine losslessly | [Shift+LMB]: Pack entire connected line");
            }

            GUI.Label(new Rect(r.x + 10f, r.y + 38f, r.width - 20f, 22f), hint, _isDraggingLine ? _stWarn : _stMuted);

            if (_wrenchMode == WrenchMode.Configure || _wrenchMode == WrenchMode.Dismantle)
            {
                float row3Y = r.y + 63f;
                string layerName = _configLayerFilter switch
                {
                    0 => IndustryL10n.L("对象层: 仅传送带", "Layer: Belts"),
                    1 => IndustryL10n.L("对象层: 仅物流管", "Layer: Item Pipes"),
                    2 => IndustryL10n.L("对象层: 仅输水管", "Layer: Fluid Pipes"),
                    3 => IndustryL10n.L("对象层: 仅电缆", "Layer: Cables"),
                    _ => IndustryL10n.L("对象层: 自动优先级", "Layer: Auto"),
                };
                if (GUI.Button(new Rect(r.x + 8f, row3Y, 175f, 24f), layerName, _stBtn))
                {
                    IndustryMachineUI.ArmClickBlock(0.18f);
                    _configLayerFilter = _configLayerFilter >= 3 ? -1 : _configLayerFilter + 1;
                }

                if (_wrenchMode == WrenchMode.Configure && _hasSelectedConfigCell &&
                    (_selectedConfigKind == ConduitKind.Belt || _selectedConfigKind == ConduitKind.ItemPipe))
                {
                    var selCell = GetCell(_selectedConfigKind, _selectedConfigX, _selectedConfigY, _selectedConfigZ);
                    if (selCell != null)
                    {
                        string fText = selCell.FilterItemId >= 0
                            ? IndustryL10n.L($"过滤: {IndustryWorldGen.GetItemDisplayName(selCell.FilterItemId)}", $"Filter: {IndustryWorldGen.GetItemDisplayName(selCell.FilterItemId)}")
                            : IndustryL10n.L("过滤: 全部通行", "Filter: All Allowed");
                        GUI.Label(new Rect(r.x + 195f, row3Y + 1f, 250f, 22f), fText, _stLabel);
                        if (GUI.Button(new Rect(r.x + r.width - 322f, row3Y, 196f, 24f),
                            IndustryL10n.L("轮选包内物品为过滤", "Cycle Bag Filter Item"), _stBtn))
                        {
                            IndustryMachineUI.ArmClickBlock(0.18f);
                            CycleBagFilterForCell(player, selCell);
                        }
                        if (GUI.Button(new Rect(r.x + r.width - 118f, row3Y, 110f, 24f),
                            IndustryL10n.L("清除过滤", "Clear Filter"), _stBtn))
                        {
                            IndustryMachineUI.ArmClickBlock(0.18f);
                            if (IndustryNetSync.IsClientOnly)
                            {
                                IndustryNetSync.ClientSendConduitConfig(3, _selectedConfigKind, _selectedConfigX, _selectedConfigY, _selectedConfigZ, -1);
                            }
                            else
                            {
                                selCell.FilterItemId = -1;
                                IndustryPersistence.Dirty = true;
                                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyCellUpsert(new[] { selCell });
                            }
                        }
                    }
                }
            }
        }

        private static void CycleBagFilterForCell(HumanCharacterController player, ConduitCellRecord cell)
        {
            if (player?.characterData?.inventoryData == null || cell == null) return;
            var ids = new List<int>(16);
            var seen = new HashSet<int>();
            try
            {
                var list = player.characterData.inventoryData.itemList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var it = list[i];
                        if (it == null || it.itemId < 0 || IsWrenchItemId(it.itemId)) continue;
                        if (seen.Add(it.itemId)) ids.Add(it.itemId);
                    }
                }
            }
            catch { }

            int nextFilter = -1;
            if (ids.Count > 0)
            {
                int curIdx = ids.IndexOf(cell.FilterItemId);
                int nextIdx = curIdx + 1;
                nextFilter = nextIdx >= ids.Count ? -1 : ids[nextIdx];
            }

            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendConduitConfig(3, (ConduitKind)cell.Kind, cell.GridX, cell.GridY, cell.ZLayer, nextFilter);
                return;
            }

            cell.FilterItemId = nextFilter;
            IndustryPersistence.Dirty = true;
            if (IndustryNetSync.IsHost) IndustryNetSync.NotifyCellUpsert(new[] { cell });
            ZedIndustryPlugin.ShowToast(cell.FilterItemId >= 0
                ? IndustryL10n.L($"已设过滤物品：【{IndustryWorldGen.GetItemDisplayName(cell.FilterItemId)}】", $"Filter set: [{IndustryWorldGen.GetItemDisplayName(cell.FilterItemId)}]")
                : IndustryL10n.L("已清除过滤（允许所有物品）", "Filter cleared (allow all)"), false);
        }
    }
}
