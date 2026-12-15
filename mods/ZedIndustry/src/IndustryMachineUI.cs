using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ZedIndustry
{
    internal static class IndustryMachineUI
    {
        internal static bool IsSideChipPanelOpen { get; private set; }
        internal static bool IsCncModalOpen { get; private set; }
        internal static bool IsDevKitOpen { get; private set; }
        internal static bool IsMasterConsoleOpen { get; private set; }
        internal static TerrainObject CurrentTarget { get; private set; }
        internal static float TabSuppressUntil { get; private set; }

        internal static bool IsExclusiveModalOpen => IsCncModalOpen || IsDevKitOpen || IsMasterConsoleOpen;
        internal static bool IsAnyModalOpen => IsExclusiveModalOpen || IsSideChipPanelOpen;

        private static readonly List<Rect> _liveRects = new List<Rect>(4);
        private static float _blockWorldPointerUntil;
        private static float _openedSideAtTime;
        private static bool _showSideRecipePicker;
        private static int _recipeOffset;
        private static int _cncOffset;
        private static string _cncCategory = "all";
        private static string _cncSearch = "";
        private static int _cncSelectedItemId = -1;
        private static int _cncActivePartSlot = -1;
        private static int _cncPartListOffset;
        private static readonly int[] _cncSelectedParts = { -1, -1, -1, -1, -1 };
        private static ItemData _cncPreviewWeaponData;
        private static Sprite _cncPreviewSprite;
        private static string _cncPreviewKey = "";
        private static int _consoleOffset;
        private static string _consoleCategory = "all";
        private static bool _consoleOnlyAlerts;
        private static int _supplyRowOffset;
        private static readonly List<(ItemAttr attr, RecipeData recipe)> _cncEntriesScratch = new List<(ItemAttr attr, RecipeData recipe)>(64);
        private static readonly List<ItemAttr> _cncPartsPoolScratch = new List<ItemAttr>(48);
        private static readonly List<(int itemId, int need)> _cncBomListScratch = new List<(int itemId, int need)>(16);
        private static readonly List<ItemAttr_GunPart> _cncAllGunPartsCache = new List<ItemAttr_GunPart>(64);
        private static readonly List<ItemAttr> _cncAllShellCollectorsCache = new List<ItemAttr>(8);
        private static readonly List<NetworkMachineEntry> _consoleFilteredScratch = new List<NetworkMachineEntry>(32);

        private static string _supplyCategory = "all";
        private static string _supplySearch = "";
        private static int _supplyQty = 10;
        private static readonly List<IndustryItemDef> _filteredSupplyItems = new List<IndustryItemDef>(64);
        private static readonly (string key, string cn, string en)[] _supplyCats =
        {
            ("all", "全部(63)", "All(63)"),
            ("tool", "工具(8)", "Tools(8)"),
            ("ore_raw", "原矿/林(9)", "Raw/Ore(9)"),
            ("dust", "矿粉(9)", "Dusts(9)"),
            ("ingot", "合金(6)", "Alloys(6)"),
            ("chem", "化工(4)", "Chem(4)"),
            ("part", "精密件(7)", "Parts(7)"),
            ("auto_chip", "管带储能(11)", "Pipes/Cells(11)"),
            ("nuc_bio", "核/生化(9)", "Nuc/Bio(9)"),
        };
        private static readonly int[] _supplyQtyChoices = { 1, 5, 10, 20, 50 };

        private static bool _stylesReady;
        private static Font _uiFont;

        private static Texture2D _texBgDark;
        private static Texture2D _texBgCard;
        private static Texture2D _texHeader;
        private static Texture2D _texAmber;
        private static Texture2D _texBorder;
        private static Texture2D _texBarBg;
        private static Texture2D _texBarGreen;
        private static Texture2D _texBarYellow;
        private static Texture2D _texBtnNormal;
        private static Texture2D _texBtnPrimary;
        private static Texture2D _texTooltipBg;
        private static Texture2D _texTooltipBorder;
        private static Texture2D _texTooltipSep;

        private static GUIStyle _stPanel;
        private static GUIStyle _stCard;
        private static GUIStyle _stHeader;
        private static GUIStyle _stAmber;
        private static GUIStyle _stBorder;
        private static GUIStyle _stBarBg;
        private static GUIStyle _stBarGreen;
        private static GUIStyle _stBarYellow;
        private static GUIStyle _stBtn;
        private static GUIStyle _stBtnPrimary;
        private static GUIStyle _stSearchField;
        private static GUIStyle _stTitle;
        private static GUIStyle _stLabel;
        private static GUIStyle _stLabelSingle;
        private static GUIStyle _stMuted;
        private static GUIStyle _stMutedSingle;
        private static GUIStyle _stDesc;
        private static GUIStyle _stGood;
        private static GUIStyle _stGoodSingle;
        private static GUIStyle _stWarn;
        private static GUIStyle _stWarnSingle;
        private static GUIStyle _stCardTextSel;
        private static GUIStyle _stBadgeOk;
        private static GUIStyle _stBadgeMiss;
        private static GUIStyle _stBadgeOkSel;
        private static GUIStyle _stBadgeMissSel;
        private static GUIStyle _stTipBg;
        private static GUIStyle _stTipBorder;
        private static GUIStyle _stTipSep;
        private static GUIStyle _stTipTitle;
        private static GUIStyle _stTipBody;
        private static GUIStyle _stTipGood;
        private static GUIStyle _stTipBad;
        private static GUIStyle _stTipGold;
        private static GUIStyle _stTipCyan;
        private static GUIStyle _stTipRightGood;
        private static GUIStyle _stTipRightBad;
        private static readonly Dictionary<IntPtr, Texture2D> _croppedSpriteTexCache = new Dictionary<IntPtr, Texture2D>();
        private static readonly Dictionary<IntPtr, Texture2D> _iconTexBySpritePtr = new Dictionary<IntPtr, Texture2D>();
        private static readonly Dictionary<IntPtr, GUIStyle> _iconStyleCache = new Dictionary<IntPtr, GUIStyle>();
        private static readonly Dictionary<int, Sprite> _cncFallbackSpriteCache = new Dictionary<int, Sprite>();

        private static MachineRecipeEntry _hoverRecipe;
        private static InventoryData _hoverRecipeInv;
        private static IndustryMachineDef _hoverMachineDef;
        private static MachineStateRecord _hoverMachineRec;
        private static string _hoverChipGuid;
        private static int _hoverChipCount;
        private static NetworkMachineEntry _hoverConsoleEntry;
        private static ItemAttr _hoverCncAttr;
        private static RecipeData _hoverCncRecipe;
        private static ItemAttr _hoverCncPartAttr;

        private static void ResetCncModalState()
        {
            _cncOffset = 0;
            _cncSelectedItemId = -1;
            _cncActivePartSlot = -1;
            _cncPartListOffset = 0;
            for (int i = 0; i < 5; i++) _cncSelectedParts[i] = -1;
            _cncPreviewWeaponData = null;
            _cncPreviewSprite = null;
            _cncPreviewKey = "";
        }

        internal static void ArmClickBlock(float sec = 0.25f)
        {
            _blockWorldPointerUntil = Mathf.Max(_blockWorldPointerUntil, Time.unscaledTime + sec);
        }

        internal static void SuppressTabBriefly(float sec = 0.20f)
        {
            TabSuppressUntil = Mathf.Max(TabSuppressUntil, Time.unscaledTime + sec);
        }

        internal static bool ShouldBlockWorldPointer()
        {
            if (IsExclusiveModalOpen) return true;
            if (Time.unscaledTime < _blockWorldPointerUntil) return true;
            return IsScreenPointOverUI(Input.mousePosition);
        }

        internal static bool IsScreenPointOverUI(Vector2 mousePos)
        {
            if (IndustryOreMapSystem.IsScreenPointOverOverlay(mousePos)) return true;
            if (IndustryConduitSystem.IsScreenPointOverOverlay(mousePos)) return true;
            if (_liveRects.Count == 0) return false;
            float guiY = Screen.height - mousePos.y;
            Vector2 pt = new Vector2(mousePos.x, guiY);
            for (int i = 0; i < _liveRects.Count; i++)
            {
                if (_liveRects[i].Contains(pt)) return true;
            }
            return false;
        }

        internal static void Open(TerrainObject obj)
        {
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) return;
            if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def)) return;

            if (def.AttrId == IndustryCatalog.M_ARSENAL_CNC)
            {
                CloseVanillaFurnacePanels();
                ArmClickBlock(0.30f);
                CurrentTarget = obj;
                IsCncModalOpen = true;
                IsMasterConsoleOpen = false;
                IsSideChipPanelOpen = false;
                IsDevKitOpen = false;
                ResetCncModalState();
                return;
            }

            if (def.Kind == IndustryMachineKind.MasterConsole)
            {
                CloseVanillaFurnacePanels();
                ArmClickBlock(0.30f);
                CurrentTarget = obj;
                IsMasterConsoleOpen = true;
                IsCncModalOpen = false;
                IsSideChipPanelOpen = false;
                IsDevKitOpen = false;
                _consoleOffset = 0;
                return;
            }

            if (IndustryNetSync.IsClientOnly)
            {
                CloseVanillaFurnacePanels();
                IndustryNetSync.ClientRequestOpenMachine(obj);
                return;
            }

            if (IndustryNetSync.IsHost && IndustryNetSync.IsMachineHeldByRemoteClient(obj))
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "队友正在操作该机器仓库，请稍候！",
                    "A teammate is currently accessing this machine!"), false);
                return;
            }

            OpenMachinePanelsCore(obj, def);
        }

        internal static void OpenLocalAfterNetGrant(TerrainObject obj)
        {
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) return;
            if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def)) return;
            OpenMachinePanelsCore(obj, def);
        }

        private static void OpenMachinePanelsCore(TerrainObject obj, IndustryMachineDef def)
        {
            var rec = IndustryPersistence.GetOrCreateMachineState(obj);
            if (rec == null) return;

            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, IndustryPowerAndGrid.GetCachedStatus(obj));

            var invList = new Il2CppSystem.Collections.Generic.List<InventoryData>();
            if (inInv != null) invList.Add(inInv);
            if (outInv != null && (inInv == null || outInv.Pointer != inInv.Pointer)) invList.Add(outInv);

            ArmClickBlock(0.25f);
            IsDevKitOpen = false;
            IsCncModalOpen = false;
            IsMasterConsoleOpen = false;
            CurrentTarget = obj;
            IsSideChipPanelOpen = true;
            _openedSideAtTime = Time.unscaledTime;
            _showSideRecipePicker = false;
            _recipeOffset = 0;

            try { PlayerPanel.instance?.OpenPanel(); } catch { }
            try { MultipleInventoryPanel.instance?.OpenPanel(invList, null); } catch { }
            EnsureFillPickerTriggers(inInv);
        }

        private static void EnsureFillPickerTriggers(InventoryData inputInv)
        {
            if (inputInv == null) return;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.inventoryPanels == null) return;
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp == null || cp.inventoryData == null || cp.inventoryData.Pointer != inputInv.Pointer)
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

        internal static void OpenDevKit()
        {
            if (IsSideChipPanelOpen) CloseVanillaFurnacePanels();
            ArmClickBlock(0.28f);
            IsDevKitOpen = true;
            IsCncModalOpen = false;
            IsMasterConsoleOpen = false;
            IsSideChipPanelOpen = false;
            CurrentTarget = null;
            _supplySearch = "";
            _supplyRowOffset = 0;
        }

        internal static void ToggleDevKit()
        {
            if (IsSideChipPanelOpen) CloseVanillaFurnacePanels();
            ArmClickBlock(0.28f);
            IsDevKitOpen = !IsDevKitOpen;
            if (IsDevKitOpen)
            {
                IsCncModalOpen = false;
                IsMasterConsoleOpen = false;
                IsSideChipPanelOpen = false;
                CurrentTarget = null;
                _supplySearch = "";
                _supplyRowOffset = 0;
            }
            else
            {
                try { GUIUtility.keyboardControl = 0; } catch { }
            }
        }

        private static void FinalizePanelCloseState(bool closeVanillaAfter)
        {
            var prev = CurrentTarget;
            if (prev != null)
            {
                IndustryNetSync.NotifyLocalMachinePanelClosing(prev);
                if (IndustryNetSync.IsAuthority)
                    IndustryMachineRuntime.MarkMachineChunkDirty(prev);
            }
            IndustryPersistence.SaveIfDirtyAsync();
            IsCncModalOpen = false;
            IsMasterConsoleOpen = false;
            IsDevKitOpen = false;
            IsSideChipPanelOpen = false;
            _showSideRecipePicker = false;
            CurrentTarget = null;
            ResetCncModalState();
            _liveRects.Clear();
            try { GUIUtility.keyboardControl = 0; } catch { }
            if (closeVanillaAfter) CloseVanillaFurnacePanels();
        }

        internal static void Close()
        {
            if (IsExclusiveModalOpen || IsSideChipPanelOpen) ArmClickBlock(0.25f);
            bool wasSide = IsSideChipPanelOpen;
            FinalizePanelCloseState(closeVanillaAfter: wasSide);
        }

        internal static void CloseAllIncludingVanilla()
        {
            var prev = CurrentTarget;
            if (prev != null) IndustryNetSync.NotifyLocalMachinePanelClosing(prev);
            CloseVanillaFurnacePanels();
            ArmClickBlock(0.25f);
            FinalizePanelCloseState(closeVanillaAfter: false);
        }

        private static void CloseVanillaFurnacePanels()
        {
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip != null && mip.gameObject != null && mip.gameObject.activeInHierarchy)
                    mip.ClosePanel();
            }
            catch { }
            try
            {
                var pp = PlayerPanel._instance;
                if (pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy)
                    pp.ClosePanel();
            }
            catch { }
        }

        internal static void SyncWithVanillaPanels()
        {
            if (!IsSideChipPanelOpen) return;
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(CurrentTarget))
            {
                CloseAllIncludingVanilla();
                return;
            }
            if (Time.unscaledTime - _openedSideAtTime < 0.25f) return;

            bool mipActive = false;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                mipActive = mip != null && mip.gameObject != null && mip.gameObject.activeInHierarchy;
            }
            catch { }

            if (!mipActive)
            {
                if (CurrentTarget != null) IndustryMachineRuntime.MarkMachineChunkDirty(CurrentTarget);
                IndustryPersistence.SaveIfDirtyAsync();
                IsSideChipPanelOpen = false;
                _showSideRecipePicker = false;
                CurrentTarget = null;
                _liveRects.Clear();
            }
        }

        private static void HandleManualScroll(Rect area, ref int offset, int maxOffset, int wheelStep)
        {
            if (maxOffset <= 0)
            {
                offset = 0;
                return;
            }
            var ev = Event.current;
            if (ev != null && ev.type == EventType.ScrollWheel && area.Contains(ev.mousePosition))
            {
                if (ev.delta.y > 0.01f) offset = Mathf.Min(maxOffset, offset + wheelStep);
                else if (ev.delta.y < -0.01f) offset = Mathf.Max(0, offset - wheelStep);
                ev.Use();
            }
            offset = Mathf.Clamp(offset, 0, maxOffset);
        }

        private static void DrawVerticalScrollBar(Rect area, int offset, int visibleCount, int totalCount)
        {
            if (totalCount <= visibleCount || totalCount <= 0) return;
            float trackH = Mathf.Max(20f, area.height - 32f);
            Rect track = new Rect(area.x + area.width - 10f, area.y + 4f, 6f, trackH);
            GUI.Box(track, GUIContent.none, _stBarBg);
            float thumbFrac = Mathf.Clamp((float)visibleCount / totalCount, 0.12f, 1f);
            float thumbH = Mathf.Max(18f, trackH * thumbFrac);
            int maxOff = Math.Max(1, totalCount - visibleCount);
            float posFrac = Mathf.Clamp01((float)offset / maxOff);
            float thumbY = track.y + posFrac * (trackH - thumbH);
            GUI.Box(new Rect(track.x, thumbY, track.width, thumbH), GUIContent.none, _stAmber);
        }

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

            _texBgDark = MakeSolidTex(new Color(0.075f, 0.075f, 0.078f, 0.96f));
            _texBgCard = MakeSolidTex(new Color(0.115f, 0.118f, 0.125f, 0.98f));
            _texHeader = MakeSolidTex(new Color(0.145f, 0.145f, 0.155f, 1.0f));
            _texAmber = MakeSolidTex(new Color(0.851f, 0.502f, 0.161f, 1.0f));
            _texBorder = MakeSolidTex(new Color(0.32f, 0.28f, 0.22f, 0.9f));
            _texBarBg = MakeSolidTex(new Color(0.05f, 0.05f, 0.055f, 1f));
            _texBarGreen = MakeSolidTex(new Color(0.24f, 0.72f, 0.42f, 1f));
            _texBarYellow = MakeSolidTex(new Color(0.92f, 0.70f, 0.18f, 1f));
            _texBtnNormal = MakeSolidTex(new Color(0.19f, 0.20f, 0.22f, 1f));
            _texBtnPrimary = MakeSolidTex(new Color(0.82f, 0.48f, 0.14f, 1f));
            _texTooltipBg = MakeSolidTex(new Color(0.02f, 0.02f, 0.025f, 0.96f));
            _texTooltipBorder = MakeSolidTex(new Color(0.42f, 0.42f, 0.44f, 0.95f));
            _texTooltipSep = MakeSolidTex(new Color(0.24f, 0.24f, 0.27f, 1f));

            _stPanel = MakeBoxStyle(_texBgDark);
            _stCard = MakeBoxStyle(_texBgCard);
            _stHeader = MakeBoxStyle(_texHeader);
            _stAmber = MakeBoxStyle(_texAmber);
            _stBorder = MakeBoxStyle(_texBorder);
            _stBarBg = MakeBoxStyle(_texBarBg);
            _stBarGreen = MakeBoxStyle(_texBarGreen);
            _stBarYellow = MakeBoxStyle(_texBarYellow);
            _stTipBg = MakeBoxStyle(_texTooltipBg);
            _stTipBorder = MakeBoxStyle(_texTooltipBorder);
            _stTipSep = MakeBoxStyle(_texTooltipSep);

            _stBtn = new GUIStyle(GUI.skin.button);
            _stBtn.font = _uiFont;
            _stBtn.fontSize = 13;
            _stBtn.normal.background = _texBtnNormal;
            _stBtn.hover.background = _texBorder;
            _stBtn.active.background = _texHeader;
            _stBtn.normal.textColor = new Color(0.92f, 0.92f, 0.90f, 1f);
            _stBtn.hover.textColor = Color.white;
            ZeroPad(_stBtn, TextAnchor.MiddleCenter, false);

            _stBtnPrimary = new GUIStyle(GUI.skin.button);
            _stBtnPrimary.font = _uiFont;
            _stBtnPrimary.fontSize = 13;
            _stBtnPrimary.normal.background = _texBtnPrimary;
            _stBtnPrimary.hover.background = _texAmber;
            _stBtnPrimary.active.background = _texBorder;
            _stBtnPrimary.normal.textColor = new Color(0.07f, 0.07f, 0.07f, 1f);
            _stBtnPrimary.hover.textColor = Color.black;
            ZeroPad(_stBtnPrimary, TextAnchor.MiddleCenter, false);

            _stSearchField = new GUIStyle(GUI.skin.textField);
            _stSearchField.font = _uiFont;
            _stSearchField.fontSize = 13;
            _stSearchField.alignment = TextAnchor.MiddleLeft;
            _stSearchField.normal.background = _texBarBg;
            _stSearchField.focused.background = _texBgCard;
            _stSearchField.normal.textColor = new Color(0.95f, 0.95f, 0.92f, 1f);
            _stSearchField.focused.textColor = Color.white;

            _stTitle = MakeLabelStyle(15, new Color(0.95f, 0.72f, 0.34f, 1f), TextAnchor.MiddleLeft, false);
            _stLabel = MakeLabelStyle(12, new Color(0.90f, 0.90f, 0.88f, 1f), TextAnchor.UpperLeft, true);
            _stLabelSingle = MakeLabelStyle(12, new Color(0.92f, 0.92f, 0.90f, 1f), TextAnchor.MiddleLeft, false);
            _stMuted = MakeLabelStyle(11, new Color(0.68f, 0.69f, 0.72f, 1f), TextAnchor.UpperLeft, true);
            _stMutedSingle = MakeLabelStyle(11, new Color(0.72f, 0.73f, 0.76f, 1f), TextAnchor.MiddleLeft, false);
            _stDesc = MakeLabelStyle(11, new Color(0.76f, 0.78f, 0.82f, 1f), TextAnchor.UpperLeft, true);
            _stGood = MakeLabelStyle(12, new Color(0.45f, 0.90f, 0.56f, 1f), TextAnchor.UpperLeft, true);
            _stGoodSingle = MakeLabelStyle(12, new Color(0.45f, 0.90f, 0.56f, 1f), TextAnchor.MiddleLeft, false);
            _stWarn = MakeLabelStyle(12, new Color(0.96f, 0.74f, 0.25f, 1f), TextAnchor.UpperLeft, true);
            _stWarnSingle = MakeLabelStyle(12, new Color(0.96f, 0.74f, 0.25f, 1f), TextAnchor.MiddleLeft, false);
            _stCardTextSel = MakeLabelStyle(12, new Color(0.06f, 0.06f, 0.06f, 1f), TextAnchor.MiddleLeft, false);

            _stBadgeOk = MakeLabelStyle(11, new Color(0.45f, 0.92f, 0.58f, 1f), TextAnchor.MiddleRight, false);
            _stBadgeMiss = MakeLabelStyle(11, new Color(0.98f, 0.62f, 0.28f, 1f), TextAnchor.MiddleRight, false);
            _stBadgeOkSel = MakeLabelStyle(11, new Color(0.04f, 0.28f, 0.08f, 1f), TextAnchor.MiddleRight, false);
            _stBadgeMissSel = MakeLabelStyle(11, new Color(0.45f, 0.06f, 0.02f, 1f), TextAnchor.MiddleRight, false);

            _stTipTitle = MakeLabelStyle(15, new Color(0.98f, 0.98f, 0.96f, 1f), TextAnchor.MiddleLeft, false);
            _stTipBody = MakeLabelStyle(12, new Color(0.88f, 0.89f, 0.90f, 1f), TextAnchor.UpperLeft, true);
            _stTipGood = MakeLabelStyle(12, new Color(0.42f, 0.92f, 0.54f, 1f), TextAnchor.MiddleLeft, false);
            _stTipBad = MakeLabelStyle(12, new Color(0.98f, 0.44f, 0.36f, 1f), TextAnchor.MiddleLeft, false);
            _stTipGold = MakeLabelStyle(12, new Color(0.96f, 0.74f, 0.28f, 1f), TextAnchor.MiddleLeft, false);
            _stTipCyan = MakeLabelStyle(12, new Color(0.70f, 0.82f, 0.88f, 1f), TextAnchor.MiddleLeft, false);
            _stTipRightGood = MakeLabelStyle(12, new Color(0.42f, 0.92f, 0.54f, 1f), TextAnchor.MiddleRight, false);
            _stTipRightBad = MakeLabelStyle(12, new Color(0.98f, 0.44f, 0.36f, 1f), TextAnchor.MiddleRight, false);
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

        private static int GetRecipePrimaryIconItemId(MachineRecipeEntry rep)
        {
            if (rep == null) return -1;
            if (rep.Outputs != null && rep.Outputs.Length > 0 && rep.Outputs[0].itemId >= 0)
                return rep.Outputs[0].itemId;
            if (rep.Inputs != null && rep.Inputs.Length > 0 && rep.Inputs[0].itemId >= 0)
                return rep.Inputs[0].itemId;
            return -1;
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
                    int rw = Mathf.Clamp(Mathf.RoundToInt(tr.width), 4, 512);
                    int rh = Mathf.Clamp(Mathf.RoundToInt(tr.height), 4, 512);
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

            var st = new GUIStyle(GUI.skin.box);
            st.normal.background = finalTex;
            st.hover.background = finalTex;
            st.active.background = finalTex;
            st.focused.background = finalTex;
            _iconStyleCache[ptr] = st;
            _iconTexBySpritePtr[ptr] = finalTex;
            drawTex = finalTex;
            return st;
        }

        private static void DrawCompactIcon(Rect slot, Sprite sp, bool drawBg = false)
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

        private static void DrawAspectIcon(Rect slot, Sprite sp)
        {
            DrawCompactIcon(slot, sp, drawBg: true);
        }

        internal static void DrawOnGUI()
        {
            _hoverRecipe = null;
            _hoverRecipeInv = null;
            _hoverMachineDef = null;
            _hoverMachineRec = null;
            _hoverChipGuid = null;
            _hoverChipCount = 0;
            _hoverConsoleEntry = null;
            _hoverCncAttr = null;
            _hoverCncRecipe = null;
            _hoverCncPartAttr = null;

            if (!IsAnyModalOpen)
            {
                _liveRects.Clear();
                return;
            }

            if (IsExclusiveModalOpen && Event.current != null && Event.current.type == EventType.KeyDown &&
                (Event.current.keyCode == KeyCode.Escape || Event.current.keyCode == KeyCode.Tab))
            {
                try { GUIUtility.keyboardControl = 0; } catch { }
                Event.current.Use();
                Close();
                SuppressTabBriefly(0.25f);
                return;
            }

            EnsureStyles();
            _liveRects.Clear();

            if (IsDevKitOpen)
            {
                DrawDevKitWindow();
                return;
            }

            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(CurrentTarget) ||
                !IndustryCatalog.MachinesById.TryGetValue(CurrentTarget.objectData.objectAttrId, out var def))
            {
                Close();
                return;
            }

            if (IsCncModalOpen)
            {
                DrawArsenalCncModal(CurrentTarget, def);
                DrawHoverTooltip();
                return;
            }

            if (IsMasterConsoleOpen)
            {
                DrawMasterConsoleModal(CurrentTarget, def);
                DrawHoverTooltip();
                return;
            }

            if (IsSideChipPanelOpen)
            {
                SyncWithVanillaPanels();
                if (!IsSideChipPanelOpen || CurrentTarget == null) return;
                DrawSideChipPanel(CurrentTarget, def);
                DrawHoverTooltip();
            }
        }

        private static void DrawPanelFrame(Rect r, string title, out Rect contentRect, out bool closeClicked, string closeTxt = null, bool showLangBtn = false)
        {
            if (string.IsNullOrEmpty(closeTxt)) closeTxt = IndustryL10n.L("关闭 [Esc]", "Close [Esc]");
            _liveRects.Add(r);
            GUI.Box(new Rect(r.x - 1, r.y - 1, r.width + 2, r.height + 2), GUIContent.none, _stBorder);
            GUI.Box(r, GUIContent.none, _stPanel);
            GUI.Box(new Rect(r.x, r.y, r.width, 34f), GUIContent.none, _stHeader);
            GUI.Box(new Rect(r.x, r.y + 34f, r.width, 2f), GUIContent.none, _stAmber);
            float titleW = showLangBtn ? r.width - 202f : r.width - 96f;
            GUI.Label(new Rect(r.x + 12f, r.y + 6f, Mathf.Max(80f, titleW), 24f), title, _stTitle);
            if (showLangBtn)
            {
                if (GUI.Button(new Rect(r.x + r.width - 188f, r.y + 5f, 104f, 24f), IndustryL10n.GetBadgeButtonText(), _stBtn))
                {
                    ArmClickBlock();
                    IndustryL10n.CycleLanguageMode();
                }
            }
            closeClicked = GUI.Button(new Rect(r.x + r.width - 78f, r.y + 5f, 68f, 24f), closeTxt, _stBtn);
            contentRect = new Rect(r.x + 12f, r.y + 42f, r.width - 24f, r.height - 52f);
        }

        internal static bool TryGetShortcutHudScreenBounds(out float minX, out float maxX, out float topGuiY)
        {
            minX = -1f;
            maxX = -1f;
            topGuiY = -1f;
            try
            {
                var sp = ShortcutPanel._instance;
                if (sp == null || sp.gameObject == null || !sp.gameObject.activeInHierarchy)
                    return false;

                var rts = sp.GetComponentsInChildren<RectTransform>(false);
                if (rts == null || rts.Length == 0) return false;

                float mMinX = float.MaxValue;
                float mMaxX = float.MinValue;
                float maxScreenTop = float.MinValue;

                for (int i = 0; i < rts.Length; i++)
                {
                    var rt = rts[i];
                    if (rt == null || rt.gameObject == null || !rt.gameObject.activeInHierarchy) continue;
                    var canvas = rt.GetComponentInParent<Canvas>();
                    Vector3 worldBL = rt.TransformPoint(new Vector3(rt.rect.xMin, rt.rect.yMin, 0f));
                    Vector3 worldTR = rt.TransformPoint(new Vector3(rt.rect.xMax, rt.rect.yMax, 0f));
                    Vector2 spBL = new Vector2(worldBL.x, worldBL.y);
                    Vector2 spTR = new Vector2(worldTR.x, worldTR.y);
                    if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay && canvas.worldCamera != null)
                    {
                        spBL = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, worldBL);
                        spTR = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, worldTR);
                    }

                    float sw = spTR.x - spBL.x;
                    float sh = spTR.y - spBL.y;
                    if (sw < 16f || sw > Screen.width * 0.96f || sh < 12f || sh > Screen.height * 0.45f) continue;
                    if (spBL.y < -20f || spBL.y >= Screen.height * 0.45f || spTR.y <= 4f || spTR.y >= Screen.height * 0.50f) continue;

                    if (spBL.x < mMinX) mMinX = spBL.x;
                    if (spTR.x > mMaxX) mMaxX = spTR.x;
                    if (spTR.y > maxScreenTop) maxScreenTop = spTR.y;
                }

                if (maxScreenTop > float.MinValue && mMaxX > mMinX)
                {
                    minX = mMinX;
                    maxX = mMaxX;
                    topGuiY = Screen.height - maxScreenTop;
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal static float GetBottomShortcutSafeTopGuiY(float fallbackFromBottom = 204f)
        {
            float fallbackTop = Screen.height - Mathf.Max(fallbackFromBottom, Screen.height * 0.19f);
            if (TryGetShortcutHudScreenBounds(out _, out _, out float topGuiY))
            {
                return Mathf.Clamp(Mathf.Min(topGuiY - 14f, fallbackTop), 60f, Screen.height - 80f);
            }
            return Mathf.Clamp(fallbackTop, 60f, Screen.height - 80f);
        }

        private static bool TryGetRightFurnaceColumnBounds(out float leftX, out float rightX, out float bottomGuiY)
        {
            leftX = -1f;
            rightX = -1f;
            bottomGuiY = -1f;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.inventoryPanels == null || mip.inventoryPanels.Count == 0) return false;
                float minLeft = float.MaxValue;
                float maxRight = float.MinValue;
                float minScreenBottom = float.MaxValue;
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp == null || cp.gameObject == null || !cp.gameObject.activeInHierarchy) continue;
                    var rt = cp.rectTransform;
                    if (rt == null) continue;
                    var canvas = cp.GetComponentInParent<Canvas>();
                    Vector3 worldBL = rt.TransformPoint(new Vector3(rt.rect.xMin, rt.rect.yMin, 0f));
                    Vector3 worldTR = rt.TransformPoint(new Vector3(rt.rect.xMax, rt.rect.yMax, 0f));
                    Vector2 spBL = new Vector2(worldBL.x, worldBL.y);
                    Vector2 spTR = new Vector2(worldTR.x, worldTR.y);
                    if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay && canvas.worldCamera != null)
                    {
                        spBL = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, worldBL);
                        spTR = RectTransformUtility.WorldToScreenPoint(canvas.worldCamera, worldTR);
                    }
                    if (spTR.x - spBL.x < 40f || spBL.x > Screen.width - 20f || spTR.x < 80f) continue;
                    if (spBL.x < minLeft) minLeft = spBL.x;
                    if (spTR.x > maxRight) maxRight = spTR.x;
                    if (spBL.y < minScreenBottom) minScreenBottom = spBL.y;
                }
                if (minLeft < float.MaxValue && maxRight > minLeft + 120f && minScreenBottom < float.MaxValue)
                {
                    leftX = minLeft;
                    rightX = maxRight;
                    bottomGuiY = Screen.height - minScreenBottom;
                    return true;
                }
                return false;
            }
            catch { return false; }
        }

        private static bool HasAnyItemInInv(InventoryData inv)
        {
            if (inv?.itemList == null) return false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && it.itemId >= 0 && it.itemNumberFloat > 0.01f) return true;
            }
            return false;
        }

        private static void DrawSideChipPanel(TerrainObject obj, IndustryMachineDef def)
        {
            var rec = IndustryPersistence.GetOrCreateMachineState(obj);
            if (rec == null) return;
            var pwr = IndustryPowerAndGrid.GetCachedStatus(obj);

            float px, pw, py;
            if (TryGetRightFurnaceColumnBounds(out float colLeft, out float colRight, out float colBottomY))
            {
                pw = Mathf.Clamp(Mathf.Max(colRight - colLeft, 540f), 500f, Screen.width - 24f);
                px = Mathf.Clamp(colLeft, 12f, Screen.width - pw - 12f);
                py = colBottomY + 8f;
            }
            else
            {
                pw = Mathf.Clamp(Screen.width * 0.34f, 520f, Screen.width - 24f);
                px = Mathf.Clamp(Screen.width - pw - 14f, 12f, Screen.width - pw - 12f);
                py = Screen.height * 0.540f;
            }

            bool isConsumerFieldSlot = def.WattageDelta < 0 && def.Kind != IndustryMachineKind.EnergyStorage;
            float maxBottom = Screen.height - 114f; // Keep bottom weapon slots clear
            if (TryGetShortcutHudScreenBounds(out float sxMin, out float sxMax, out float sTopGuiY) &&
                px < sxMax + 8f && (px + pw) > sxMin - 8f)
            {
                maxBottom = Mathf.Min(maxBottom, sTopGuiY - 12f);
            }
            float desiredH = (_showSideRecipePicker ? 464f : 310f) + (isConsumerFieldSlot ? 34f : 0f);
            float ph = Mathf.Min(desiredH, Mathf.Max(220f, maxBottom - 24f));
            if (py + ph > maxBottom)
                py = Mathf.Max(24f, maxBottom - ph);

            Rect r = new Rect(px, py, pw, ph);
            string machineTitle = IndustryL10n.Pick(def.NameZh, def.NameEn);
            DrawPanelFrame(r, $"{machineTitle} · {IndustryL10n.L("控制与芯片", "Control & Chips")}",
                out Rect c, out bool close, IndustryL10n.L("关闭", "Close"));
            if (close)
            {
                CloseAllIncludingVanilla();
                return;
            }

            // 1. Top Power & Fuel/Progress Strip (44px)
            GUI.Box(new Rect(c.x, c.y, c.width, 44f), GUIContent.none, _stCard);
            var stStyle = pwr.BrownoutYellowLight ? _stWarnSingle : (pwr.ConnectedToGrid ? _stGoodSingle : _stMutedSingle);
            float maxFuel = IndustryMachineRuntime.GetGeneratorMaxFuelSec(def, rec);
            string genWStr = IndustryPowerAndGrid.FormatWatts(def.WattageDelta, showSign: true);
            string topRightStat;
            float fillFrac;
            if (def.Kind == IndustryMachineKind.EnergyStorage &&
                IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float stMaxWh, out _))
            {
                float stCur = Mathf.Clamp(rec.StoredEnergyWh, 0f, stMaxWh);
                fillFrac = Mathf.Clamp01(stCur / Mathf.Max(1f, stMaxWh));
                topRightStat = IndustryL10n.L(
                    $"余电 {IndustryEnergyStorageSystem.FormatEnergyWh(stCur)}/{IndustryEnergyStorageSystem.FormatEnergyWh(stMaxWh)}",
                    $"{IndustryEnergyStorageSystem.FormatEnergyWh(stCur)}/{IndustryEnergyStorageSystem.FormatEnergyWh(stMaxWh)}");
            }
            else if (def.Kind == IndustryMachineKind.Generator)
            {
                fillFrac = Mathf.Clamp01(maxFuel > 0.01f ? rec.FuelSec / maxFuel : 0f);
                topRightStat = IndustryL10n.L($"余燃 {rec.FuelSec:F0}/{maxFuel:F0}s ({genWStr})",
                    $"Fuel {rec.FuelSec:F0}/{maxFuel:F0}s ({genWStr})");
            }
            else
            {
                fillFrac = Mathf.Clamp01(rec.Progress);
                topRightStat = IndustryL10n.L($"储水 {rec.WaterMl:F0}mL | 进度 {(rec.Progress * 100f):F0}%",
                    $"Water {rec.WaterMl:F0}mL | Prog {(rec.Progress * 100f):F0}%");
            }

            float btnW = 90f;
            float statW = Mathf.Clamp(c.width * 0.40f, 180f, 226f);
            GUI.Label(new Rect(c.x + 8f, c.y + 3f, Mathf.Max(90f, c.width - btnW - statW - 22f), 22f),
                IndustryL10n.L("电网：", "Grid: ") + pwr.StatusSummaryZh, stStyle);
            GUI.Label(new Rect(c.x + c.width - btnW - statW - 10f, c.y + 3f, statW, 22f),
                topRightStat, _stMutedSingle);

            if (GUI.Button(new Rect(c.x + c.width - btnW - 6f, c.y + 3f, btnW, 22f),
                rec.PowerSwitchOn ? IndustryL10n.L("电源：已开", "Power: ON") : IndustryL10n.L("电源：已关", "Power: OFF"),
                rec.PowerSwitchOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock();
                if (IndustryNetSync.IsClientOnly)
                {
                    IndustryNetSync.ClientSendPowerSwitch(obj, !rec.PowerSwitchOn);
                }
                else
                {
                    rec.PowerSwitchOn = !rec.PowerSwitchOn;
                    IndustryPersistence.Dirty = true;
                    if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                }
            }

            GUI.Box(new Rect(c.x + 8f, c.y + 30f, c.width - 16f, 9f), GUIContent.none, _stBarBg);
            float fillW = fillFrac * (c.width - 16f);
            if (fillW > 1f)
            {
                bool warnBar = def.Kind == IndustryMachineKind.EnergyStorage ? fillFrac < 0.25f : pwr.BrownoutYellowLight;
                GUI.Box(new Rect(c.x + 8f, c.y + 30f, fillW, 9f), GUIContent.none, warnBar ? _stBarYellow : _stBarGreen);
            }

            // 2. How-To Banner (38px, fits 2 lines cleanly without clipping)
            GUI.Box(new Rect(c.x, c.y + 48f, c.width, 38f), GUIContent.none, _stCard);
            string howTo = IndustryMachineRuntime.GetMachineHowToUseText(def);
            GUI.Label(new Rect(c.x + 8f, c.y + 50f, c.width - 16f, 34f), howTo, _stDesc);

            // 3. Dual-Column Body (58% Left: Machine Mode/Controls/Recipes | 42% Right: 3 Upgrade Chip Slots)
            float cy = c.y + 90f;
            float footBtnH = 26f;
            float cellStripH = isConsumerFieldSlot ? 30f : 0f;
            float bodyH = Mathf.Max(116f, (c.y + c.height - footBtnH - cellStripH - (isConsumerFieldSlot ? 10f : 6f)) - cy);
            float leftW = Mathf.Floor((c.width - 6f) * 0.58f);
            float rightX = c.x + leftW + 6f;
            float rightW = c.width - leftW - 6f;

            GUI.Box(new Rect(c.x, cy, leftW, bodyH), GUIContent.none, _stCard);
            DrawCompactMachineControls(new Rect(c.x + 8f, cy + 6f, leftW - 16f, bodyH - 12f), obj, def, rec);

            GUI.Box(new Rect(rightX, cy, rightW, bodyH), GUIContent.none, _stCard);
            GUI.Label(new Rect(rightX + 8f, cy + 5f, rightW - 16f, 22f),
                IndustryL10n.L("扩展芯片插槽 (拆机全退)", "Upgrade Chips (100% Refund)"), _stWarnSingle);
            float uy = cy + 29f;
            float chipAreaH = bodyH >= 152f ? bodyH - 80f : bodyH - 54f;
            float rowStep = Mathf.Clamp(chipAreaH / 3f, 25f, 30f);
            DrawUpgradeSlotCompact(obj, 0, rightX + 8f, uy, rightW - 16f, IndustryL10n.L("加速芯片", "Speed Chip"), IndustryCatalog.G_PART_UPG_SPEED,
                rec.UpgradeSpeed, v => { rec.UpgradeSpeed = v; IndustryPersistence.Dirty = true; });
            uy += rowStep;
            DrawUpgradeSlotCompact(obj, 1, rightX + 8f, uy, rightW - 16f, IndustryL10n.L("节能芯片", "Energy Chip"), IndustryCatalog.G_PART_UPG_ENERGY,
                rec.UpgradeEnergy, v => { rec.UpgradeEnergy = v; IndustryPersistence.Dirty = true; });
            uy += rowStep;
            DrawUpgradeSlotCompact(obj, 2, rightX + 8f, uy, rightW - 16f, IndustryL10n.L("消音扩域", "Muffler"), IndustryCatalog.G_PART_UPG_MUFFLER,
                rec.UpgradeMuffler, v => { rec.UpgradeMuffler = v; IndustryPersistence.Dirty = true; });

            if (bodyH >= 152f)
            {
                int sp = Mathf.Clamp(rec.UpgradeSpeed, 0, 4);
                int en = Mathf.Clamp(rec.UpgradeEnergy, 0, 4);
                int mf = Mathf.Clamp(rec.UpgradeMuffler, 0, 4);
                float spdMul = IndustryPowerAndGrid.CalcSpeedMultiplier(sp);
                float pwrMul = IndustryPowerAndGrid.CalcEffectivePowerMultiplier(sp, en);
                string bonusTxt = IndustryL10n.L(
                    $"加成: 速{spdMul:F2}x 耗{pwrMul:F2}x 域+{mf * 2}m",
                    $"Spd{spdMul:F2}x Pwr{pwrMul:F2}x Rng+{mf * 2}m");
                GUI.Label(new Rect(rightX + 8f, cy + bodyH - 46f, rightW - 16f, 22f), bonusTxt, _stGoodSingle);
                GUI.Label(new Rect(rightX + 8f, cy + bodyH - 24f, rightW - 16f, 22f),
                    IndustryL10n.L("悬停芯片或配方可查看详情", "Hover chips/recipes for details"), _stMutedSingle);
            }
            else if (bodyH >= 122f)
            {
                GUI.Label(new Rect(rightX + 8f, cy + bodyH - 24f, rightW - 16f, 22f),
                    IndustryL10n.L("悬停芯片或配方可查看详情", "Hover chips/recipes for details"), _stMutedSingle);
            }

            // 3b. Off-Grid Portable Cell Slot Strip (only for consumer machines)
            if (isConsumerFieldSlot)
            {
                float slotY = c.y + c.height - footBtnH - 34f;
                GUI.Box(new Rect(c.x, slotY, c.width, 30f), GUIContent.none, _stCard);
                float slotBtnW = 134f;
                bool hasCell = IndustryEnergyStorageSystem.HasInstalledCell(rec);
                if (hasCell && IndustryEnergyStorageSystem.TryGetPortableCellSpec(rec.InstalledCellItemId, out float cMaxWh, out float cRateW))
                {
                    float cPct = Mathf.Clamp01(rec.InstalledCellWh / Mathf.Max(1f, cMaxWh));
                    string cName = IndustryCatalog.ItemsById.TryGetValue(rec.InstalledCellItemId, out var cDef)
                        ? IndustryL10n.Pick(cDef.NameZh, cDef.NameEn)
                        : IndustryL10n.L("便携储能块", "Energy Cell");
                    DrawCompactIcon(new Rect(c.x + 6f, slotY + 5f, 20f, 20f), GetItemSpriteSafe(rec.InstalledCellItemId));
                    float infoW = Mathf.Max(90f, c.width - slotBtnW - 40f);
                    GUI.Label(new Rect(c.x + 30f, slotY + 2f, infoW, 18f),
                        IndustryL10n.L(
                            $"直插[{cName}]: {IndustryEnergyStorageSystem.FormatEnergyWh(rec.InstalledCellWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(cMaxWh)} ({cPct * 100f:F0}% | {IndustryPowerAndGrid.FormatWatts(cRateW)})",
                            $"Cell[{cName}]: {IndustryEnergyStorageSystem.FormatEnergyWh(rec.InstalledCellWh)} ({cPct * 100f:F0}%)"),
                        cPct < 0.20f ? _stWarnSingle : _stGoodSingle);
                    GUI.Box(new Rect(c.x + 30f, slotY + 21f, infoW - 6f, 5f), GUIContent.none, _stBarBg);
                    if (cPct > 0.005f)
                        GUI.Box(new Rect(c.x + 30f, slotY + 21f, (infoW - 6f) * cPct, 5f), GUIContent.none, cPct < 0.25f ? _stBarYellow : _stBarGreen);

                    if (GUI.Button(new Rect(c.x + c.width - slotBtnW - 4f, slotY + 3f, slotBtnW, 24f),
                        IndustryL10n.L("弹出便携储能块", "Eject Energy Cell"), _stBtn))
                    {
                        ArmClickBlock();
                        IndustryEnergyStorageSystem.TryEjectCellFromMachine(rec, obj.transform.position, false, obj);
                    }
                }
                else
                {
                    GUI.Label(new Rect(c.x + 8f, slotY + 5f, Mathf.Max(90f, c.width - slotBtnW - 18f), 20f),
                        IndustryL10n.L("野外便携供电槽：未接入（无电缆时也可插便携储能块独立运行）",
                            "Field Power Slot: Empty (plug Portable Energy Cell to run off-grid)"),
                        _stMutedSingle);
                    if (GUI.Button(new Rect(c.x + c.width - slotBtnW - 4f, slotY + 3f, slotBtnW, 24f),
                        IndustryL10n.L("插入背包储能块", "Insert Bag Cell"), _stBtnPrimary))
                    {
                        ArmClickBlock();
                        var player = GameController.instance?.playerCharacter;
                        if (player != null)
                            IndustryEnergyStorageSystem.TryInsertCellIntoMachine(rec, player, -1, obj);
                    }
                }
            }

            // 4. Bottom Lossless Dismantle
            if (GUI.Button(new Rect(c.x, c.y + c.height - footBtnH, c.width, footBtnH),
                IndustryL10n.L("无损打包拆收（返还机体 + 芯片 + 双仓物料）", "Lossless Pack-Up (Refund Machine + Chips + Inventories)"), _stBtn))
            {
                ArmClickBlock();
                IndustryMachineRuntime.LosslessPackUpMachine(obj);
                return;
            }
        }

        private static void DrawUpgradeSlotCompact(TerrainObject obj, int slotIdx, float x, float y, float w, string label, string chipGuid, int currentCount, Action<int> setVal)
        {
            int chipId = IndustryCatalog.IdOf(chipGuid);
            Rect rowHoverRect = new Rect(x, y, w, 24f);
            if (Event.current != null && rowHoverRect.Contains(Event.current.mousePosition))
            {
                _hoverChipGuid = chipGuid;
                _hoverChipCount = currentCount;
            }

            DrawCompactIcon(new Rect(x, y + 2f, 20f, 20f), GetItemSpriteSafe(chipId));
            GUI.Label(new Rect(x + 24f, y, Mathf.Max(56f, w - 108f), 24f), $"{label} [{currentCount}/4]", _stLabelSingle);

            if (GUI.Button(new Rect(x + w - 82f, y + 1f, 40f, 22f), IndustryL10n.L("+插", "+In"), _stBtnPrimary))
            {
                ArmClickBlock();
                if (currentCount >= 4)
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L("该芯片槽位已插满 4 张！", "Chip slot is full (4/4)!"), false);
                    return;
                }
                bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
                if (IndustryNetSync.IsClientOnly)
                {
                    if (freeBuild || TryConsumeOneFromPlayerOrNearby(chipId, 1))
                    {
                        IndustryNetSync.ClientSendChipAdd(obj, slotIdx, chipId, freeBuild);
                        if (freeBuild)
                        {
                            ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                                $"[免费建造] 已申请免费装入【{IndustryWorldGen.GetItemDisplayName(chipId)}】！",
                                $"[Free Build] Installing [{IndustryWorldGen.GetItemDisplayName(chipId)}] for free!"), true);
                        }
                    }
                    else
                    {
                        ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                            $"随身背包中缺少【{IndustryWorldGen.GetItemDisplayName(chipId)}】！",
                            $"Missing [{IndustryWorldGen.GetItemDisplayName(chipId)}] in bag!"), false);
                    }
                    return;
                }

                if (freeBuild)
                {
                    setVal(currentCount + 1);
                    if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"[免费建造] 已免费装入【{IndustryWorldGen.GetItemDisplayName(chipId)}】！",
                        $"[Free Build] Installed [{IndustryWorldGen.GetItemDisplayName(chipId)}] for free!"), true);
                }
                else if (TryConsumeOneFromPlayerOrNearby(chipId, 1))
                {
                    setVal(currentCount + 1);
                    if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                }
                else
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"背包及附近缺少【{IndustryWorldGen.GetItemDisplayName(chipId)}】！",
                        $"Missing [{IndustryWorldGen.GetItemDisplayName(chipId)}] in bag or nearby!"), false);
                }
            }
            if (GUI.Button(new Rect(x + w - 40f, y + 1f, 40f, 22f), IndustryL10n.L("-拔", "-Out"), _stBtn))
            {
                ArmClickBlock();
                if (currentCount > 0)
                {
                    if (IndustryNetSync.IsClientOnly)
                    {
                        IndustryNetSync.ClientSendChipRemove(obj, slotIdx);
                        return;
                    }
                    setVal(currentCount - 1);
                    if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                    Vector2 dropPos = GameController.instance?.playerCharacter != null
                        ? (Vector2)GameController.instance.playerCharacter.transform.position
                        : Vector2.zero;
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(chipId, 1, dropPos);
                }
            }
        }

        private static string GetFirstMissingShort(MachineRecipeEntry rep, InventoryData inInv)
        {
            if (rep == null || rep.Inputs == null || inInv == null) return "";
            for (int i = 0; i < rep.Inputs.Length; i++)
            {
                int iid = rep.Inputs[i].itemId;
                int req = rep.Inputs[i].count;
                if (iid < 0) continue;
                int have = IndustryMachineRuntime.CountItemInInventory(inInv, iid);
                if (have < req)
                    return $"{IndustryWorldGen.GetItemDisplayName(iid)} {have}/{req}";
            }
            return "";
        }

        private static void DrawCompactMachineControls(Rect r, TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec)
        {
            if (def.Kind == IndustryMachineKind.EnergyStorage)
            {
                IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float sMaxWh, out float sMaxRateW);
                float curWh = Mathf.Clamp(rec.StoredEnergyWh, 0f, Mathf.Max(1f, sMaxWh));
                float pct = Mathf.Clamp01(curWh / Mathf.Max(1f, sMaxWh));
                float rnW = IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
                string flowTxt = rnW > 5f
                    ? IndustryL10n.L($"充电 +{IndustryPowerAndGrid.FormatWatts(rnW)}", $"Charging +{IndustryPowerAndGrid.FormatWatts(rnW)}")
                    : (rnW < -5f
                        ? IndustryL10n.L($"放电 -{IndustryPowerAndGrid.FormatWatts(-rnW)}", $"Discharging -{IndustryPowerAndGrid.FormatWatts(-rnW)}")
                        : IndustryL10n.L("稳压待机", "Standby"));

                GUI.Label(new Rect(r.x, r.y, r.width, 22f),
                    IndustryL10n.L(
                        $"当前蓄能：{IndustryEnergyStorageSystem.FormatEnergyWh(curWh)} / {IndustryEnergyStorageSystem.FormatEnergyWh(sMaxWh)} ({pct * 100f:F1}%)",
                        $"Stored: {IndustryEnergyStorageSystem.FormatEnergyWh(curWh)} / {IndustryEnergyStorageSystem.FormatEnergyWh(sMaxWh)} ({pct * 100f:F1}%)"),
                    pct < 0.25f ? _stWarnSingle : _stGoodSingle);
                GUI.Label(new Rect(r.x, r.y + 22f, r.width, 20f),
                    IndustryL10n.L(
                        $"吞吐上限：{IndustryPowerAndGrid.FormatWatts(sMaxRateW)} | 状态：{flowTxt}",
                        $"Max Rate: {IndustryPowerAndGrid.FormatWatts(sMaxRateW)} | {flowTxt}"),
                    _stMutedSingle);

                GUI.Box(new Rect(r.x, r.y + 45f, r.width, 13f), GUIContent.none, _stBarBg);
                if (pct > 0.005f)
                {
                    if (pct < 0.25f) GUI.color = new Color(1.0f, 0.42f, 0.24f, 1f);
                    GUI.Box(new Rect(r.x, r.y + 45f, r.width * pct, 13f), GUIContent.none, pct < 0.55f ? _stBarYellow : _stBarGreen);
                    GUI.color = Color.white;
                }

                float modeY = r.y + 64f;
                float mGap = 4f;
                float mW = (r.width - mGap * 2f) / 3f;
                (int mode, string cn, string en)[] modeSpecs =
                {
                    (IndustryEnergyStorageSystem.MODE_AUTO, "自动均衡", "Auto"),
                    (IndustryEnergyStorageSystem.MODE_CHARGE_ONLY, "仅充电", "Charge Only"),
                    (IndustryEnergyStorageSystem.MODE_DISCHARGE_ONLY, "仅放电", "Discharge"),
                };
                for (int mi = 0; mi < modeSpecs.Length; mi++)
                {
                    var ms = modeSpecs[mi];
                    bool active = rec.BatteryMode == ms.mode;
                    if (GUI.Button(new Rect(r.x + mi * (mW + mGap), modeY, mW, 24f),
                        IndustryL10n.L(ms.cn, ms.en), active ? _stBtnPrimary : _stBtn))
                    {
                        ArmClickBlock();
                        if (IndustryNetSync.IsClientOnly)
                        {
                            IndustryNetSync.ClientSendBatteryMode(obj, ms.mode);
                        }
                        else
                        {
                            rec.BatteryMode = ms.mode;
                            IndustryPersistence.Dirty = true;
                            if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                        }
                    }
                }

                float actY = r.y + 93f;
                bool hasRv = IndustryCrossoverBridge.IsZedRvPresent();
                if (hasRv)
                {
                    float hW = (r.width - 5f) * 0.5f;
                    if (GUI.Button(new Rect(r.x, actY, hW, 25f), IndustryL10n.L("快充背包电池与装备", "Charge Bag Gear"), _stBtnPrimary))
                    {
                        ArmClickBlock();
                        IndustryEnergyStorageSystem.FastChargePlayerFromStorage(obj, rec);
                    }
                    if (GUI.Button(new Rect(r.x + hW + 5f, actY, hW, 25f), IndustryL10n.L("快充附近房车电瓶", "Charge Nearby RV"), _stBtn))
                    {
                        ArmClickBlock();
                        IndustryEnergyStorageSystem.FastChargeNearbyRvFromStorage(obj, rec);
                    }
                }
                else
                {
                    if (GUI.Button(new Rect(r.x, actY, r.width, 25f), IndustryL10n.L("一键快充背包电池与原版带电装备", "Fast-Charge Bag Cells & Gear"), _stBtnPrimary))
                    {
                        ArmClickBlock();
                        IndustryEnergyStorageSystem.FastChargePlayerFromStorage(obj, rec);
                    }
                }

                GUI.Label(new Rect(r.x, r.y + 123f, r.width, Mathf.Max(22f, r.height - 123f)),
                    IndustryL10n.L("左[充电槽]放电池或手电夜视仪自动充满；右[放电槽]放储能块补电；搬家无损保电！",
                        "Left [Charge Bay] refills cells & gear; Right [Discharge Bay] feeds grid. Relocation preserves charge!"),
                    _stMuted);
                return;
            }

            if (def.Kind == IndustryMachineKind.CoreDrill)
            {
                var dep = IndustryWorldGen.GetOrCreateDepositAtWorldPos(obj.transform.position);
                string info = dep == null ? IndustryL10n.L("区块未就绪", "Chunk not ready")
                    : IndustryL10n.L(
                        $"群落：{dep.BiomeGroupZh} | 储量：{dep.RemainingReserves}/{dep.TotalReserves}\n主矿：{IndustryWorldGen.GetItemDisplayName(dep.PrimaryItemId)} ({dep.PrimaryPct}%)",
                        $"Biome: {dep.BiomeGroup} | Reserves: {dep.RemainingReserves}/{dep.TotalReserves}\nPrimary: {IndustryWorldGen.GetItemDisplayName(dep.PrimaryItemId)} ({dep.PrimaryPct}%)");
                GUI.Label(new Rect(r.x, r.y, r.width, 46f), info, _stLabel);
                if (GUI.Button(new Rect(r.x, r.y + r.height - 28f, r.width, 28f),
                    IndustryL10n.L("开始 15 秒钻探取样（出岩芯管）", "Start 15s Core Drill (Yields Core Sample)"), _stBtnPrimary))
                {
                    ArmClickBlock();
                    if (IndustryNetSync.IsClientOnly)
                    {
                        IndustryNetSync.ClientSendRecipeSelect(obj, "drill_core", startProgress: true);
                    }
                    else
                    {
                        rec.SelectedRecipeKey = "drill_core";
                        rec.Progress = 0.01f;
                        IndustryPersistence.Dirty = true;
                        if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                    }
                }
                return;
            }

            if (def.Kind == IndustryMachineKind.DeepExcavator)
            {
                var dep = IndustryWorldGen.GetOrCreateDepositAtWorldPos(obj.transform.position);
                string info = dep == null ? IndustryL10n.L("区块未就绪", "Chunk not ready")
                    : IndustryL10n.L(
                        $"群落：{dep.BiomeGroupZh}\n地下剩余：{dep.RemainingReserves}/{dep.TotalReserves}\n",
                        $"Biome: {dep.BiomeGroup}\nUnderground Reserves: {dep.RemainingReserves}/{dep.TotalReserves}\n") +
                      (dep.RemainingReserves <= 0
                        ? IndustryL10n.L("[!] 矿床已枯竭，请拆机搬迁", "[!] Deposit depleted, relocate machine")
                        : IndustryL10n.L(
                            $"主副矿：{IndustryWorldGen.GetItemDisplayName(dep.PrimaryItemId)} / {IndustryWorldGen.GetItemDisplayName(dep.SecondaryItemId)}",
                            $"Primary/Sec: {IndustryWorldGen.GetItemDisplayName(dep.PrimaryItemId)} / {IndustryWorldGen.GetItemDisplayName(dep.SecondaryItemId)}"));
                GUI.Label(new Rect(r.x, r.y, r.width, r.height), info, dep != null && dep.RemainingReserves <= 0 ? _stWarn : _stLabel);
                return;
            }

            if (def.Kind == IndustryMachineKind.AutoFarm)
            {
                float rad = 3.2f + rec.UpgradeMuffler * 0.9f;
                GUI.Label(new Rect(r.x, r.y, r.width, 46f),
                    IndustryL10n.L($"管理半径：{rad:F1}m | 堆肥：{rec.CompostCharges}\n上方原料栏放种子，产出栏收菜！",
                        $"Radius: {rad:F1}m | Compost: {rec.CompostCharges}\nPlace seeds in [Input], collect crops from [Output]!"), _stLabel);
                if (GUI.Button(new Rect(r.x, r.y + r.height - 26f, r.width, 26f),
                    IndustryL10n.L("一键吸入种子与补水", "Pull Seeds & Refill Water"), _stBtnPrimary))
                {
                    ArmClickBlock();
                    PullSeedsAndWaterForFarm(obj, def, rec);
                }
                return;
            }

            if (def.Kind == IndustryMachineKind.Hydroponic)
            {
                var modes = IndustryAutomationEngine.CollectHydroponicModes();
                var inInvH = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
                int curMode = rec.HydroponicSeedId;
                if (curMode == -1)
                {
                    if (inInvH?.itemList != null && CropManager.instance != null)
                    {
                        var cmH = CropManager.instance;
                        for (int i = 0; i < inInvH.itemList.Count; i++)
                        {
                            var it = inInvH.itemList[i];
                            if (it != null && it.itemId >= 0 && cmH.IsCropSeed(it.itemId))
                            {
                                curMode = it.itemId;
                                break;
                            }
                        }
                    }
                    if (curMode == -1) curMode = -2;
                }

                var curHydroRep = IndustryAutomationEngine.BuildVirtualHydroponicRecipe(curMode)
                                  ?? IndustryAutomationEngine.BuildVirtualHydroponicRecipe(-2);
                int curIconId = GetRecipePrimaryIconItemId(curHydroRep);
                string curOutName = curIconId >= 0 ? IndustryWorldGen.GetItemDisplayName(curIconId) : IndustryL10n.L("水培作物", "Hydro Crop");

                Rect topHydroRect = new Rect(r.x, r.y, r.width, 24f);
                if (Event.current != null && topHydroRect.Contains(Event.current.mousePosition) && curHydroRep != null)
                {
                    _hoverRecipe = curHydroRep;
                    _hoverRecipeInv = inInvH;
                    _hoverMachineDef = def;
                    _hoverMachineRec = rec;
                }

                DrawCompactIcon(new Rect(r.x, r.y + 1f, 22f, 22f), GetItemSpriteSafe(curIconId));
                float durS = curHydroRep != null ? curHydroRep.DurationSec : 26f;
                GUI.Label(new Rect(r.x + 26f, r.y, Mathf.Max(80f, r.width - 26f), 24f),
                    IndustryL10n.L($"培育：{curOutName} ({durS:F0}s/轮)", $"Grow: {curOutName} ({durS:F0}s)"),
                    _stWarnSingle);

                string statusLine;
                bool statusGood = false;
                if (rec.WaterMl < 5f)
                {
                    statusLine = IndustryL10n.L("[!] 储水不足，请连接深井水泵供水！", "[!] Out of water, connect Water Pump!");
                }
                else
                {
                    string missH = GetFirstMissingShort(curHydroRep, inInvH);
                    statusGood = string.IsNullOrEmpty(missH);
                    statusLine = statusGood
                        ? IndustryL10n.L("[OK] 种子/基料与水电就绪 · 悬停查详情", "[OK] Seed, water & power ready · Hover info")
                        : IndustryL10n.L($"[!] 缺：{missH} · 请投至【原料栏】", $"[!] Miss: {missH} · Put in [Input]");
                }
                GUI.Label(new Rect(r.x, r.y + 26f, r.width, 22f), statusLine, statusGood ? _stGoodSingle : _stWarnSingle);

                float hwH = (r.width - 5f) * 0.5f;
                string pickTxtH = _showSideRecipePicker
                    ? IndustryL10n.L("收起作物", "Hide Crops")
                    : IndustryL10n.L($"选作物({modes.Count})", $"Crops({modes.Count})");
                if (GUI.Button(new Rect(r.x, r.y + 51f, hwH, 25f), pickTxtH, _stBtn))
                {
                    ArmClickBlock();
                    _showSideRecipePicker = !_showSideRecipePicker;
                }
                if (GUI.Button(new Rect(r.x + hwH + 5f, r.y + 51f, hwH, 25f),
                    IndustryL10n.L("自动补种/基料", "Auto-Fill Seed"), _stBtnPrimary))
                {
                    ArmClickBlock();
                    if (inInvH != null && curHydroRep?.Inputs != null)
                    {
                        for (int k = 0; k < curHydroRep.Inputs.Length; k++)
                            PullSpecificIntoInventory(inInvH, curHydroRep.Inputs[k].itemId, curHydroRep.Inputs[k].count * 4);
                    }
                }

                if (_showSideRecipePicker && modes.Count > 0)
                {
                    float py = r.y + 82f;
                    float listH = r.y + r.height - py;
                    bool needPager = modes.Count > 5 && listH >= 64f;
                    float cardsH = needPager ? (listH - 24f) : listH;
                    int visible = Mathf.Max(1, (int)(cardsH / 32f));
                    int maxOff = Math.Max(0, modes.Count - visible);
                    Rect listArea = new Rect(r.x, py, r.width, cardsH);
                    HandleManualScroll(listArea, ref _recipeOffset, maxOff, 1);

                    float cardW = modes.Count > visible ? (r.width - 12f) : r.width;
                    int endIdx = Math.Min(modes.Count, _recipeOffset + visible);
                    float cyCard = py;
                    for (int i = _recipeOffset; i < endIdx; i++)
                    {
                        int mid = modes[i];
                        bool sel = mid == curMode;
                        var vRep = IndustryAutomationEngine.BuildVirtualHydroponicRecipe(mid);
                        if (vRep == null) continue;
                        int outIconId = GetRecipePrimaryIconItemId(vRep);
                        bool hasReq = string.IsNullOrEmpty(GetFirstMissingShort(vRep, inInvH));
                        Rect cardRect = new Rect(r.x, cyCard, cardW, 30f);

                        if (Event.current != null && cardRect.Contains(Event.current.mousePosition))
                        {
                            _hoverRecipe = vRep;
                            _hoverRecipeInv = inInvH;
                            _hoverMachineDef = def;
                            _hoverMachineRec = rec;
                        }

                        if (GUI.Button(cardRect, "", sel ? _stBtnPrimary : _stBtn))
                        {
                            ArmClickBlock();
                            if (rec.HydroponicSeedId != mid)
                            {
                                if (IndustryNetSync.IsClientOnly)
                                {
                                    IndustryNetSync.ClientSendHydroponicSeed(obj, mid);
                                }
                                else
                                {
                                    rec.HydroponicSeedId = mid;
                                    rec.Progress = 0f;
                                    rec.ActiveRecipeKey = "";
                                    IndustryPersistence.Dirty = true;
                                    if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                                }
                            }
                        }

                        DrawCompactIcon(new Rect(cardRect.x + 4f, cardRect.y + 3f, 24f, 24f), GetItemSpriteSafe(outIconId));
                        GUI.Label(new Rect(cardRect.x + 32f, cardRect.y + 2f, Mathf.Max(60f, cardW - 96f), 26f),
                            vRep.GetDisplayLabel(), sel ? _stCardTextSel : _stLabelSingle);
                        string tagTxt = hasReq
                            ? IndustryL10n.L($"[有·{vRep.DurationSec:F0}s]", $"[OK·{vRep.DurationSec:F0}s]")
                            : $"[{vRep.DurationSec:F0}s]";
                        GUI.Label(new Rect(cardRect.x + cardW - 62f, cardRect.y + 2f, 58f, 26f),
                            tagTxt, sel ? (hasReq ? _stBadgeOkSel : _stBadgeMissSel) : (hasReq ? _stBadgeOk : _stMutedSingle));
                        cyCard += 32f;
                    }
                    if (modes.Count > visible)
                        DrawVerticalScrollBar(new Rect(r.x, py, r.width, cardsH), _recipeOffset, visible, modes.Count);

                    if (needPager && modes.Count > visible)
                    {
                        float pagerY = r.y + r.height - 22f;
                        float pbw = 60f;
                        if (GUI.Button(new Rect(r.x, pagerY, pbw, 22f), IndustryL10n.L("上一页", "Prev"), _stBtn))
                        {
                            ArmClickBlock();
                            _recipeOffset = Math.Max(0, _recipeOffset - visible);
                        }
                        GUI.Label(new Rect(r.x + pbw + 4f, pagerY, Mathf.Max(40f, r.width - pbw * 2f - 8f), 22f),
                            $"{(_recipeOffset + 1)}-{endIdx} / {modes.Count}", _stMutedSingle);
                        if (GUI.Button(new Rect(r.x + r.width - pbw, pagerY, pbw, 22f), IndustryL10n.L("下一页", "Next"), _stBtn))
                        {
                            ArmClickBlock();
                            _recipeOffset = Math.Min(maxOff, _recipeOffset + visible);
                        }
                    }
                }
                return;
            }

            if (def.Kind == IndustryMachineKind.AutoAmmoPress)
            {
                var ammoIds = IndustryAutomationEngine.CollectPressAmmoIds();
                int curId = rec.AutoAmmoItemId;
                if (curId < 0 || (ammoIds.Count > 0 && !ammoIds.Contains(curId)))
                    curId = ammoIds.Contains(102) ? 102 : (ammoIds.Count > 0 ? ammoIds[0] : 104);

                int pressMode = Mathf.Clamp(rec.AutoAmmoPressMode,
                    IndustryAutomationEngine.AMMO_MODE_DUAL,
                    IndustryAutomationEngine.AMMO_MODE_INDUSTRIAL_ONLY);
                var inInvA = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);

                bool hasShellSpec = IndustryAutomationEngine.TryGetAmmoShellSpec(curId, out _);
                bool trackReady = IndustryAutomationEngine.TrySelectActiveAmmoPressTrack(
                    curId, pressMode, inInvA, out var curAmmoRep, out bool activeIsShell);

                MachineRecipeEntry displayRep = curAmmoRep;
                bool displayIsShell = activeIsShell;
                if (rec.Progress > 0.001f && !string.IsNullOrEmpty(rec.ActiveRecipeKey))
                {
                    var runningRep = IndustryAutomationEngine.TryBuildDynamicAmmoPressRecipeFromKey(rec.ActiveRecipeKey);
                    if (runningRep != null)
                    {
                        displayRep = runningRep;
                        displayIsShell = rec.ActiveRecipeKey.StartsWith("ammo_shell:", StringComparison.Ordinal);
                    }
                }

                Rect topAmmoRect = new Rect(r.x, r.y, r.width, 22f);
                if (displayRep != null && Event.current != null && topAmmoRect.Contains(Event.current.mousePosition))
                {
                    _hoverRecipe = displayRep;
                    _hoverRecipeInv = inInvA;
                    _hoverMachineDef = def;
                    _hoverMachineRec = rec;
                }

                int curBatch = (displayRep?.Outputs != null && displayRep.Outputs.Length > 0) ? displayRep.Outputs[0].count : 1;
                string trackBadge = displayIsShell
                    ? IndustryL10n.L($"[复装x{curBatch}]", $"[Casing x{curBatch}]")
                    : IndustryL10n.L($"[工业x{curBatch}]", $"[Ind x{curBatch}]");

                DrawCompactIcon(new Rect(r.x, r.y + 1f, 20f, 20f), GetItemSpriteSafe(curId));
                GUI.Label(new Rect(r.x + 24f, r.y, Mathf.Max(80f, r.width - 24f), 22f),
                    IndustryL10n.L($"压装：{IndustryWorldGen.GetItemDisplayName(curId)} {trackBadge}",
                                   $"Press: {IndustryWorldGen.GetItemDisplayName(curId)} {trackBadge}"),
                    _stWarnSingle);

                string statusLineA;
                bool statusOkA;
                if (pressMode == IndustryAutomationEngine.AMMO_MODE_SHELL_ONLY && !hasShellSpec)
                {
                    statusLineA = IndustryL10n.L("[!] 该口径无空弹壳 · 请切[智能双轨]或[工业量产]",
                                               "[!] No casing for caliber · Switch to Dual/Ind");
                    statusOkA = false;
                }
                else if (rec.Progress > 0.001f && !string.IsNullOrEmpty(rec.ActiveRecipeKey))
                {
                    string modeTag = displayIsShell
                        ? IndustryL10n.L("弹壳复装中", "Reloading casings")
                        : IndustryL10n.L("工业量产中", "Industrial press");
                    statusLineA = IndustryL10n.L($"[OK] {modeTag} {(rec.Progress * 100f):F0}% · 悬停查原料",
                                               $"[OK] {modeTag} {(rec.Progress * 100f):F0}% · Hover details");
                    statusOkA = true;
                }
                else if (trackReady)
                {
                    string readyTag = pressMode == IndustryAutomationEngine.AMMO_MODE_DUAL
                        ? (activeIsShell ? IndustryL10n.L("双轨·优先复装就绪", "Dual -> Casing Ready") : IndustryL10n.L("双轨·工业量产就绪", "Dual -> Ind Ready"))
                        : (activeIsShell ? IndustryL10n.L("弹壳复装就绪", "Casing Reload Ready") : IndustryL10n.L("工业量产就绪", "Industrial Press Ready"));
                    statusLineA = IndustryL10n.L($"[OK] {readyTag} · 悬停查详情", $"[OK] {readyTag} · Hover details");
                    statusOkA = true;
                }
                else
                {
                    string missA = GetFirstMissingShort(curAmmoRep, inInvA);
                    statusLineA = (pressMode == IndustryAutomationEngine.AMMO_MODE_DUAL && hasShellSpec)
                        ? IndustryL10n.L($"[!] 双轨缺料（复装缺：{missA}）· 悬停详情", $"[!] Dual Miss ({missA}) · Hover details")
                        : IndustryL10n.L($"[!] 缺：{missA} · 悬停查详情", $"[!] Miss: {missA} · Hover details");
                    statusOkA = false;
                }
                GUI.Label(new Rect(r.x, r.y + 23f, r.width, 20f), statusLineA, statusOkA ? _stGoodSingle : _stWarnSingle);

                float mGapA = 4f;
                float mW = (r.width - mGapA * 2f) / 3f;
                (int m, string cn, string en)[] ammoModes =
                {
                    (IndustryAutomationEngine.AMMO_MODE_DUAL, "智能双轨", "Smart Dual"),
                    (IndustryAutomationEngine.AMMO_MODE_SHELL_ONLY, "仅弹壳复装", "Casing Only"),
                    (IndustryAutomationEngine.AMMO_MODE_INDUSTRIAL_ONLY, "仅工业量产", "Ind Only"),
                };
                for (int mi = 0; mi < ammoModes.Length; mi++)
                {
                    var am = ammoModes[mi];
                    bool act = pressMode == am.m;
                    if (GUI.Button(new Rect(r.x + mi * (mW + mGapA), r.y + 45f, mW, 22f),
                        IndustryL10n.L(am.cn, am.en), act ? _stBtnPrimary : _stBtn))
                    {
                        ArmClickBlock();
                        if (IndustryNetSync.IsClientOnly)
                        {
                            IndustryNetSync.ClientSendAutoAmmoConfig(obj, curId, am.m);
                        }
                        else
                        {
                            rec.AutoAmmoPressMode = am.m;
                            IndustryPersistence.Dirty = true;
                            if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                        }
                    }
                }

                float hwA = (r.width - 5f) * 0.5f;
                string ammoPickTxt = _showSideRecipePicker
                    ? IndustryL10n.L("收起口径", "Hide Calibers")
                    : IndustryL10n.L($"选口径({ammoIds.Count})", $"Caliber({ammoIds.Count})");
                if (GUI.Button(new Rect(r.x, r.y + 70f, hwA, 24f), ammoPickTxt, _stBtn))
                {
                    ArmClickBlock();
                    _showSideRecipePicker = !_showSideRecipePicker;
                }
                if (GUI.Button(new Rect(r.x + hwA + 5f, r.y + 70f, hwA, 24f),
                    IndustryL10n.L("自动补压弹料", "Auto-Fill Mat"), _stBtnPrimary))
                {
                    ArmClickBlock();
                    if (inInvA != null)
                    {
                        if (pressMode == IndustryAutomationEngine.AMMO_MODE_DUAL ||
                            pressMode == IndustryAutomationEngine.AMMO_MODE_SHELL_ONLY)
                        {
                            var sRep = IndustryAutomationEngine.BuildVirtualAmmoPressShellRecipe(curId);
                            if (sRep?.Inputs != null)
                            {
                                for (int k = 0; k < sRep.Inputs.Length; k++)
                                    PullSpecificIntoInventory(inInvA, sRep.Inputs[k].itemId, sRep.Inputs[k].count * 8);
                            }
                        }
                        if (pressMode == IndustryAutomationEngine.AMMO_MODE_DUAL ||
                            pressMode == IndustryAutomationEngine.AMMO_MODE_INDUSTRIAL_ONLY)
                        {
                            var iRep = IndustryAutomationEngine.BuildVirtualAmmoPressIndustrialRecipe(curId);
                            if (iRep?.Inputs != null)
                            {
                                for (int k = 0; k < iRep.Inputs.Length; k++)
                                    PullSpecificIntoInventory(inInvA, iRep.Inputs[k].itemId, iRep.Inputs[k].count * 8);
                            }
                        }
                    }
                }

                if (_showSideRecipePicker && ammoIds.Count > 0)
                {
                    float py = r.y + 98f;
                    float listH = r.y + r.height - py;
                    bool needPager = ammoIds.Count > 4 && listH >= 64f;
                    float cardsH = needPager ? (listH - 24f) : listH;
                    int visible = Mathf.Max(1, (int)(cardsH / 32f));
                    int maxOff = Math.Max(0, ammoIds.Count - visible);
                    Rect listArea = new Rect(r.x, py, r.width, cardsH);
                    HandleManualScroll(listArea, ref _recipeOffset, maxOff, 1);

                    float cardW = ammoIds.Count > visible ? (r.width - 12f) : r.width;
                    int endIdx = Math.Min(ammoIds.Count, _recipeOffset + visible);
                    float cyCard = py;
                    for (int i = _recipeOffset; i < endIdx; i++)
                    {
                        int cardAmmoId = ammoIds[i];
                        bool sel = cardAmmoId == curId;
                        bool heavy = IndustryAutomationEngine.IsHeavyAmmoRound(cardAmmoId);
                        bool hasShell = IndustryAutomationEngine.TryGetAmmoShellSpec(cardAmmoId, out _);
                        IndustryAutomationEngine.TrySelectActiveAmmoPressTrack(cardAmmoId, pressMode, inInvA, out var vRep, out _);
                        Rect cardRect = new Rect(r.x, cyCard, cardW, 30f);

                        if (vRep != null && Event.current != null && cardRect.Contains(Event.current.mousePosition))
                        {
                            _hoverRecipe = vRep;
                            _hoverRecipeInv = inInvA;
                            _hoverMachineDef = def;
                            _hoverMachineRec = rec;
                        }

                        if (GUI.Button(cardRect, "", sel ? _stBtnPrimary : _stBtn))
                        {
                            ArmClickBlock();
                            if (IndustryNetSync.IsClientOnly)
                            {
                                IndustryNetSync.ClientSendAutoAmmoConfig(obj, cardAmmoId, pressMode);
                            }
                            else
                            {
                                rec.AutoAmmoItemId = cardAmmoId;
                                IndustryPersistence.Dirty = true;
                                if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                            }
                        }

                        DrawCompactIcon(new Rect(cardRect.x + 4f, cardRect.y + 3f, 24f, 24f), GetItemSpriteSafe(cardAmmoId));
                        GUI.Label(new Rect(cardRect.x + 32f, cardRect.y + 2f, Mathf.Max(60f, cardW - 96f), 26f),
                            vRep != null ? vRep.GetDisplayLabel() : IndustryWorldGen.GetItemDisplayName(cardAmmoId),
                            sel ? _stCardTextSel : _stLabelSingle);
                        string tagTxt = hasShell
                            ? (heavy ? IndustryL10n.L("[壳/重]", "[Dual/AP]") : IndustryL10n.L("[双轨]", "[Dual]"))
                            : (heavy ? IndustryL10n.L("[重·工]", "[AP/Ind]") : IndustryL10n.L("[仅工业]", "[Ind]"));
                        GUI.Label(new Rect(cardRect.x + cardW - 62f, cardRect.y + 2f, 58f, 26f),
                            tagTxt, sel ? (heavy ? _stBadgeMissSel : _stBadgeOkSel) : (heavy ? _stWarnSingle : _stBadgeOk));
                        cyCard += 32f;
                    }
                    if (ammoIds.Count > visible)
                    {
                        DrawVerticalScrollBar(new Rect(r.x, py, r.width, cardsH), _recipeOffset, visible, ammoIds.Count);
                    }
                    if (needPager && ammoIds.Count > visible)
                    {
                        float pagerY = r.y + r.height - 22f;
                        float pbw = 60f;
                        if (GUI.Button(new Rect(r.x, pagerY, pbw, 22f), IndustryL10n.L("上一页", "Prev"), _stBtn))
                        {
                            ArmClickBlock();
                            _recipeOffset = Math.Max(0, _recipeOffset - visible);
                        }
                        GUI.Label(new Rect(r.x + pbw + 4f, pagerY, Mathf.Max(40f, r.width - pbw * 2f - 8f), 22f),
                            $"{(_recipeOffset + 1)}-{endIdx} / {ammoIds.Count}", _stMutedSingle);
                        if (GUI.Button(new Rect(r.x + r.width - pbw, pagerY, pbw, 22f), IndustryL10n.L("下一页", "Next"), _stBtn))
                        {
                            ArmClickBlock();
                            _recipeOffset = Math.Min(maxOff, _recipeOffset + visible);
                        }
                    }
                }
                return;
            }

            if (def.Kind == IndustryMachineKind.TurretLoader || def.Kind == IndustryMachineKind.LogisticsHub ||
                def.Kind == IndustryMachineKind.WaterPump || def.Kind == IndustryMachineKind.RvDock)
            {
                GUI.Label(new Rect(r.x, r.y, r.width, r.height - 28f),
                    IndustryL10n.L("直接往上方容器放/取物品，或点击空槽自动筛选！\n物流枢纽与供弹器会自动扫描周边。",
                        "Put/take items directly above or click empty slots to filter!\nHub & Turret Loader scan nearby grids automatically."), _stMuted);
                if (def.Kind == IndustryMachineKind.TurretLoader &&
                    GUI.Button(new Rect(r.x, r.y + r.height - 24f, r.width, 24f),
                        IndustryL10n.L("从背包装弹药进供弹栏", "Load Ammo from Bag"), _stBtnPrimary))
                {
                    ArmClickBlock();
                    PullAmmoFromPlayerToInventory(IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec));
                }
                return;
            }

            // HeavyProcess / Biotech / Generator: Single-line Icon Mode + Concise Status + Icon Recipe List with Hover Tooltip
            var recipes = IndustryMachineRuntime.GetRecipesForMachine(def.AttrId);
            var inInv2 = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var curPref = IndustryMachineRuntime.GetRecipeByKey(rec.SelectedRecipeKey);
            var activeRep = IndustryMachineRuntime.ResolveActiveRecipe(def, rec, inInv2);
            var diagRep = curPref ?? activeRep ?? (recipes.Count > 0 ? recipes[0] : null);

            Rect topModeRect = new Rect(r.x, r.y, r.width, 24f);
            if (diagRep != null && Event.current != null && topModeRect.Contains(Event.current.mousePosition))
            {
                _hoverRecipe = diagRep;
                _hoverRecipeInv = inInv2;
                _hoverMachineDef = def;
                _hoverMachineRec = rec;
            }

            float modeTextX = r.x;
            if (diagRep != null)
            {
                int mIconId = GetRecipePrimaryIconItemId(diagRep);
                var mSp = GetItemSpriteSafe(mIconId);
                if (mSp != null)
                {
                    DrawCompactIcon(new Rect(r.x, r.y + 1f, 22f, 22f), mSp);
                    modeTextX = r.x + 26f;
                }
            }

            string modeTxt;
            GUIStyle modeSt;
            if (curPref != null)
            {
                modeTxt = IndustryL10n.L("优先：", "Pref: ") + curPref.GetDisplayLabel();
                modeSt = _stWarnSingle;
            }
            else if (activeRep != null)
            {
                modeTxt = IndustryL10n.L("匹配：", "Match: ") + activeRep.GetDisplayLabel();
                modeSt = _stGoodSingle;
            }
            else if (HasAnyItemInInv(inInv2))
            {
                modeTxt = IndustryL10n.L("原料未匹配配方（请看下方列表）", "Inputs mismatch (check recipes)");
                modeSt = _stWarnSingle;
            }
            else
            {
                modeTxt = IndustryL10n.L("自动识别（放入原料即开工）", "Auto-Detect (add inputs to start)");
                modeSt = _stGoodSingle;
            }
            GUI.Label(new Rect(modeTextX, r.y, r.x + r.width - modeTextX, 24f), modeTxt, modeSt);

            string diagLine;
            GUIStyle diagSt;
            if (diagRep != null)
            {
                string miss = GetFirstMissingShort(diagRep, inInv2);
                if (string.IsNullOrEmpty(miss))
                {
                    diagLine = IndustryL10n.L("[OK] 原料齐备 · 悬停配方查详情", "[OK] Ready · Hover recipes for details");
                    diagSt = _stGoodSingle;
                }
                else
                {
                    diagLine = IndustryL10n.L($"[!] 缺：{miss} · 悬停查详情", $"[!] Miss: {miss} · Hover for details");
                    diagSt = _stWarnSingle;
                }
            }
            else
            {
                diagLine = "";
                diagSt = _stMutedSingle;
            }
            GUI.Label(new Rect(r.x, r.y + 26f, r.width, 22f), diagLine, diagSt);

            float halfW = (r.width - 5f) * 0.5f;
            string pickerBtnTxt = _showSideRecipePicker
                ? IndustryL10n.L("收起配方", "Hide List")
                : IndustryL10n.L($"选配方({recipes.Count})", $"Recipes({recipes.Count})");
            if (GUI.Button(new Rect(r.x, r.y + 51f, halfW, 25f), pickerBtnTxt, _stBtn))
            {
                ArmClickBlock();
                _showSideRecipePicker = !_showSideRecipePicker;
            }
            if (GUI.Button(new Rect(r.x + halfW + 5f, r.y + 51f, halfW, 25f), IndustryL10n.L("自动补料", "Auto-Fill"), _stBtnPrimary))
            {
                ArmClickBlock();
                if (diagRep != null && inInv2 != null)
                {
                    for (int k = 0; k < diagRep.Inputs.Length; k++)
                        PullSpecificIntoInventory(inInv2, diagRep.Inputs[k].itemId, diagRep.Inputs[k].count * 4);
                }
            }

            if (_showSideRecipePicker)
            {
                float py = r.y + 80f;
                if (GUI.Button(new Rect(r.x, py, r.width, 24f),
                    IndustryL10n.L("恢复：放任意原料自动识别", "Reset: Auto-Detect by Inputs"),
                    string.IsNullOrEmpty(rec.SelectedRecipeKey) ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock();
                    if (IndustryNetSync.IsClientOnly)
                    {
                        IndustryNetSync.ClientSendRecipeSelect(obj, "");
                    }
                    else
                    {
                        rec.SelectedRecipeKey = "";
                        IndustryPersistence.Dirty = true;
                        if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                    }
                }
                py += 27f;

                float listH = r.y + r.height - py;
                bool needPager = recipes.Count > 4 && listH >= 64f;
                float cardsH = needPager ? (listH - 24f) : listH;
                int visible = Mathf.Max(1, (int)(cardsH / 32f));
                int maxOff = Math.Max(0, recipes.Count - visible);
                Rect listArea = new Rect(r.x, py, r.width, cardsH);
                HandleManualScroll(listArea, ref _recipeOffset, maxOff, 1);

                float cardW = recipes.Count > visible ? (r.width - 12f) : r.width;
                int endIdx = Math.Min(recipes.Count, _recipeOffset + visible);
                float cyCard = py;
                string badgeOkTxt = def.Kind == IndustryMachineKind.Generator
                    ? IndustryL10n.L("[可燃]", "[OK]")
                    : IndustryL10n.L("[可炼]", "[OK]");
                string badgeMissTxt = IndustryL10n.L("[缺料]", "[Miss]");

                for (int i = _recipeOffset; i < endIdx; i++)
                {
                    var rep = recipes[i];
                    bool sel = string.Equals(rec.SelectedRecipeKey, rep.Key, StringComparison.Ordinal);
                    bool ready = IndustryMachineRuntime.HasAllInputsInInv(inInv2, rep.Inputs);
                    Rect cardRect = new Rect(r.x, cyCard, cardW, 30f);

                    if (Event.current != null && cardRect.Contains(Event.current.mousePosition))
                    {
                        _hoverRecipe = rep;
                        _hoverRecipeInv = inInv2;
                        _hoverMachineDef = def;
                        _hoverMachineRec = rec;
                    }

                    if (GUI.Button(cardRect, "", sel ? _stBtnPrimary : _stBtn))
                    {
                        ArmClickBlock();
                        if (inInv2 != null)
                        {
                            for (int k = 0; k < rep.Inputs.Length; k++)
                                PullSpecificIntoInventory(inInv2, rep.Inputs[k].itemId, rep.Inputs[k].count * 4);
                        }
                        if (IndustryNetSync.IsClientOnly)
                        {
                            IndustryNetSync.ClientSendRecipeSelect(obj, rep.Key);
                        }
                        else
                        {
                            rec.SelectedRecipeKey = rep.Key;
                            IndustryPersistence.Dirty = true;
                            if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
                        }
                    }

                    int iconId = GetRecipePrimaryIconItemId(rep);
                    DrawCompactIcon(new Rect(cardRect.x + 4f, cardRect.y + 3f, 24f, 24f), GetItemSpriteSafe(iconId));
                    GUI.Label(new Rect(cardRect.x + 32f, cardRect.y + 2f, Mathf.Max(60f, cardW - 82f), 26f),
                        rep.GetDisplayLabel(), sel ? _stCardTextSel : _stLabelSingle);
                    GUI.Label(new Rect(cardRect.x + cardW - 48f, cardRect.y + 2f, 44f, 26f),
                        ready ? badgeOkTxt : badgeMissTxt,
                        sel ? (ready ? _stBadgeOkSel : _stBadgeMissSel) : (ready ? _stBadgeOk : _stBadgeMiss));

                    cyCard += 32f;
                }
                if (recipes.Count > visible)
                {
                    DrawVerticalScrollBar(new Rect(r.x, py, r.width, cardsH), _recipeOffset, visible, recipes.Count);
                }
                if (needPager && recipes.Count > visible)
                {
                    float pagerY = r.y + r.height - 22f;
                    float pbw = 60f;
                    if (GUI.Button(new Rect(r.x, pagerY, pbw, 22f), IndustryL10n.L("上一页", "Prev"), _stBtn))
                    {
                        ArmClickBlock();
                        _recipeOffset = Math.Max(0, _recipeOffset - visible);
                    }
                    GUI.Label(new Rect(r.x + pbw + 4f, pagerY, Mathf.Max(40f, r.width - pbw * 2f - 8f), 22f),
                        $"{(_recipeOffset + 1)}-{endIdx} / {recipes.Count}", _stMutedSingle);
                    if (GUI.Button(new Rect(r.x + r.width - pbw, pagerY, pbw, 22f), IndustryL10n.L("下一页", "Next"), _stBtn))
                    {
                        ArmClickBlock();
                        _recipeOffset = Math.Min(maxOff, _recipeOffset + visible);
                    }
                }
            }
        }

        private static bool MatchesConsoleCategory(IndustryMachineDef def)
        {
            if (def == null) return false;
            return _consoleCategory switch
            {
                "power" => def.Kind == IndustryMachineKind.Generator ||
                           def.Kind == IndustryMachineKind.MasterConsole ||
                           def.Kind == IndustryMachineKind.EnergyStorage,
                "process" => def.Kind == IndustryMachineKind.HeavyProcess || def.Kind == IndustryMachineKind.Biotech || def.Kind == IndustryMachineKind.ArsenalCnc,
                "field" => def.Kind == IndustryMachineKind.CoreDrill || def.Kind == IndustryMachineKind.DeepExcavator ||
                           def.Kind == IndustryMachineKind.AutoFarm || def.Kind == IndustryMachineKind.WaterPump || def.Kind == IndustryMachineKind.Hydroponic,
                "auto" => def.Kind == IndustryMachineKind.LogisticsHub || def.Kind == IndustryMachineKind.AutoAmmoPress ||
                          def.Kind == IndustryMachineKind.TurretLoader || def.Kind == IndustryMachineKind.RvDock,
                _ => true,
            };
        }

        private static void DrawMasterConsoleModal(TerrainObject consoleObj, IndustryMachineDef consoleDef)
        {
            float pw = Mathf.Min(920f, Screen.width - 36f);
            float ph = Mathf.Min(650f, Screen.height - 36f);
            Rect r = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);

            string title = IndustryL10n.Pick(consoleDef.NameZh, consoleDef.NameEn);
            DrawPanelFrame(r, $"{IndustryL10n.L("废土重工", "ZedIndustry")} · {title}", out Rect c, out bool close, null, showLangBtn: true);
            if (close)
            {
                Close();
                return;
            }

            var snap = IndustryPowerAndGrid.BuildNetworkOverview(consoleObj);
            float totalSupply = snap.LocalGenW + snap.VanillaGridGenW;
            float netW = totalSupply - snap.LocalDemandW;

            // 1. Top Power & Network Summary Card (84px)
            GUI.Box(new Rect(c.x, c.y, c.width, 84f), GUIContent.none, _stCard);
            DrawAspectIcon(new Rect(c.x + 8f, c.y + 10f, 64f, 64f), consoleDef.Sprite);

            float sumX = c.x + 80f;
            float actW = 248f;
            float sumW = Mathf.Max(200f, c.width - 88f - actW);

            string supS = IndustryPowerAndGrid.FormatWatts(snap.LocalGenW, showSign: true);
            string vanS = IndustryPowerAndGrid.FormatWatts(snap.VanillaGridGenW, showSign: true);
            string demS = IndustryPowerAndGrid.FormatWatts(snap.LocalDemandW);
            string netS = IndustryPowerAndGrid.FormatWatts(netW, showSign: true);
            string powerLine = IndustryL10n.L(
                $"本地供电 {supS} (原版 {vanS})  |  本地负载 {demS}  |  余量 {netS}",
                $"Supply {supS} (Vanilla {vanS}) | Load {demS} | Net {netS}");
            GUI.Label(new Rect(sumX, c.y + 6f, sumW, 24f), powerLine, netW >= 0 ? _stGoodSingle : _stWarnSingle);

            float loadFrac = totalSupply > 1f ? Mathf.Clamp01(snap.LocalDemandW / totalSupply) : (snap.LocalDemandW > 1f ? 1f : 0f);
            GUI.Box(new Rect(sumX, c.y + 34f, sumW, 11f), GUIContent.none, _stBarBg);
            if (loadFrac > 0.005f)
            {
                GUI.Box(new Rect(sumX, c.y + 34f, loadFrac * sumW, 11f), GUIContent.none,
                    (totalSupply < snap.LocalDemandW || loadFrac > 0.88f) ? _stBarYellow : _stBarGreen);
            }

            string countLine = IndustryL10n.L(
                $"全网 {snap.TotalCount} 台：运行 {snap.RunningCount} · 待机 {snap.IdleCount} · 已关 {snap.OffCount} · 警报 {snap.AlertCount}",
                $"Total {snap.TotalCount}: Run {snap.RunningCount} | Idle {snap.IdleCount} | Off {snap.OffCount} | Alert {snap.AlertCount}");
            GUI.Label(new Rect(sumX, c.y + 47f, sumW, 19f), countLine, snap.AlertCount > 0 ? _stWarnSingle : _stMutedSingle);

            if (snap.StorageBuildingCount > 0 && snap.TotalStorageCapacityWh > 1f)
            {
                float batPct = Mathf.Clamp01(snap.TotalStorageStoredWh / snap.TotalStorageCapacityWh) * 100f;
                string sCur = IndustryEnergyStorageSystem.FormatEnergyWh(snap.TotalStorageStoredWh);
                string sCap = IndustryEnergyStorageSystem.FormatEnergyWh(snap.TotalStorageCapacityWh);
                string sNet = IndustryPowerAndGrid.FormatWatts(snap.TotalStorageNetW, showSign: true);
                GUI.Label(new Rect(sumX, c.y + 64f, sumW, 19f),
                    IndustryL10n.L($"全网储能({snap.StorageBuildingCount}座)：{sCur} / {sCap} ({batPct:F1}%) · 实时 {sNet}",
                        $"Grid Storage ({snap.StorageBuildingCount}): {sCur} / {sCap} ({batPct:F1}%) | {sNet}"),
                    batPct < 20f ? _stWarnSingle : _stGoodSingle);
            }

            float bx = c.x + c.width - actW - 6f;
            float bwHalf = (actW - 6f) * 0.5f;
            if (GUI.Button(new Rect(bx, c.y + 8f, bwHalf, 30f), IndustryL10n.L("全网开机(耗电)", "All Load ON"), _stBtnPrimary))
            {
                ArmClickBlock();
                IndustryPowerAndGrid.SetNetworkMachinesPowerSwitch(consoleObj, true, onlyConsumers: true);
            }
            if (GUI.Button(new Rect(bx + bwHalf + 6f, c.y + 8f, bwHalf, 30f), IndustryL10n.L("全网待机(耗电)", "All Load OFF"), _stBtn))
            {
                ArmClickBlock();
                IndustryPowerAndGrid.SetNetworkMachinesPowerSwitch(consoleObj, false, onlyConsumers: true);
            }
            if (GUI.Button(new Rect(bx, c.y + 44f, actW, 30f), IndustryL10n.L("无损打包拆收本控制台", "Lossless Pack Console"), _stBtn))
            {
                ArmClickBlock();
                IndustryMachineRuntime.LosslessPackUpMachine(consoleObj);
                return;
            }

            // 1b. Conduit, Eco-Standby & Compatibility Switch Strip (28px)
            float optY = c.y + 90f;
            float optGap = 6f;
            float optW = (c.width - optGap * 2f) / 3f;
            var store = IndustryPersistence.CurrentStore;
            bool pushOn = store != null && store.BeltPushCharacters;
            bool ecoOn = store != null && store.AutoSaveFuelWhenStorageFull;
            bool compatOn = store != null && store.LegacyWirelessPowerCompat;
            if (GUI.Button(new Rect(c.x, optY, optW, 26f),
                IndustryL10n.L($"传送带推人与陷阱: {(pushOn ? "开" : "关")}", $"Belt Push Trap: {(pushOn ? "ON" : "OFF")}"),
                pushOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock();
                if (IndustryNetSync.IsClientOnly)
                    IndustryNetSync.ClientSendGlobalOption(0, !pushOn);
                else if (store != null)
                {
                    store.BeltPushCharacters = !pushOn;
                    IndustryPersistence.Dirty = true;
                    IndustryNetSync.NotifyGlobalConfigChanged();
                }
            }
            if (GUI.Button(new Rect(c.x + optW + optGap, optY, optW, 26f),
                IndustryL10n.L($"储能满电省燃料: {(ecoOn ? "开" : "关")}", $"Eco-Standby Fuel Save: {(ecoOn ? "ON" : "OFF")}"),
                ecoOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock();
                if (IndustryNetSync.IsClientOnly)
                    IndustryNetSync.ClientSendGlobalOption(1, !ecoOn);
                else if (store != null)
                {
                    store.AutoSaveFuelWhenStorageFull = !ecoOn;
                    IndustryPersistence.Dirty = true;
                    IndustryNetSync.NotifyGlobalConfigChanged();
                }
            }
            if (GUI.Button(new Rect(c.x + (optW + optGap) * 2f, optY, optW, 26f),
                IndustryL10n.L($"旧档无线兼容: {(compatOn ? "开" : "关[真电缆]")}", $"Wireless Compat: {(compatOn ? "ON" : "OFF")}"),
                compatOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock();
                if (IndustryNetSync.IsClientOnly)
                    IndustryNetSync.ClientSendGlobalOption(2, !compatOn);
                else if (store != null)
                {
                    store.LegacyWirelessPowerCompat = !compatOn;
                    IndustryPersistence.Dirty = true;
                    IndustryConduitSystem.MarkTopologyDirty();
                    IndustryNetSync.NotifyGlobalConfigChanged();
                }
            }

            // 2. Category Tabs & Alert Filter (30px)
            float tabY = c.y + 122f;
            (string key, string cn, string en)[] cats =
            {
                ("all", $"全部({snap.TotalCount})", $"All({snap.TotalCount})"),
                ("power", "发电电网", "Power"),
                ("process", "加工冶炼", "Process"),
                ("field", "采矿农林", "Field"),
                ("auto", "物流防务", "Auto"),
            };
            float alertBtnW = 156f;
            float tabsAreaW = c.width - alertBtnW - 8f;
            float tGap = 4f;
            float tW = (tabsAreaW - tGap * (cats.Length - 1)) / cats.Length;
            for (int i = 0; i < cats.Length; i++)
            {
                bool sel = _consoleCategory == cats[i].key;
                if (GUI.Button(new Rect(c.x + i * (tW + tGap), tabY, tW, 28f),
                    IndustryL10n.L(cats[i].cn, cats[i].en), sel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock();
                    _consoleCategory = cats[i].key;
                    _consoleOffset = 0;
                }
            }
            string alertBtnTxt = _consoleOnlyAlerts
                ? IndustryL10n.L($"[x] 仅异常 ({snap.AlertCount})", $"[x] Alerts ({snap.AlertCount})")
                : IndustryL10n.L($"[ ] 仅异常 ({snap.AlertCount})", $"[ ] Alerts ({snap.AlertCount})");
            if (GUI.Button(new Rect(c.x + c.width - alertBtnW, tabY, alertBtnW, 28f),
                alertBtnTxt, _consoleOnlyAlerts ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock();
                _consoleOnlyAlerts = !_consoleOnlyAlerts;
                _consoleOffset = 0;
            }

            // 3. Machine Network List
            _consoleFilteredScratch.Clear();
            for (int i = 0; i < snap.Entries.Count; i++)
            {
                var ent = snap.Entries[i];
                if (!MatchesConsoleCategory(ent.Def)) continue;
                if (_consoleOnlyAlerts && !ent.IsAlert) continue;
                _consoleFilteredScratch.Add(ent);
            }

            float listY = tabY + 34f;
            float listH = c.y + c.height - listY;
            Rect listRect = new Rect(c.x, listY, c.width, listH);
            const float rowH = 58f;
            const float rowStride = 62f;
            float cardsAreaH = listH - 28f;
            int visible = Mathf.Max(1, (int)(cardsAreaH / rowStride));
            int maxOff = Math.Max(0, _consoleFilteredScratch.Count - visible);
            HandleManualScroll(listRect, ref _consoleOffset, maxOff, 1);

            if (_consoleFilteredScratch.Count == 0)
            {
                GUI.Label(new Rect(c.x + 12f, listY + 20f, c.width - 24f, 26f),
                    IndustryL10n.L("当前筛选下暂无设备记录。", "No machines match the current filter."), _stMutedSingle);
            }
            else
            {
                float cardW = _consoleFilteredScratch.Count > visible ? (c.width - 14f) : c.width;
                int endIdx = Math.Min(_consoleFilteredScratch.Count, _consoleOffset + visible);
                float ry = listY;
                for (int i = _consoleOffset; i < endIdx; i++)
                {
                    var ent = _consoleFilteredScratch[i];
                    Rect rowRect = new Rect(c.x, ry, cardW, rowH);
                    if (Event.current != null && rowRect.Contains(Event.current.mousePosition))
                    {
                        _hoverConsoleEntry = ent;
                    }

                    GUI.Box(rowRect, GUIContent.none, _stCard);
                    DrawAspectIcon(new Rect(rowRect.x + 7f, rowRect.y + 7f, 44f, 44f), ent.Def.Sprite);

                    float rightOpsW = ent.Def.Kind == IndustryMachineKind.MasterConsole ? 90f : 172f;
                    float midX = rowRect.x + 58f;
                    float midW = Mathf.Max(180f, cardW - 66f - rightOpsW);

                    string distTag = ent.InLocalGrid
                        ? IndustryL10n.L($"[同网 {ent.DistanceM:F1}m]", $"[Grid {ent.DistanceM:F1}m]")
                        : (ent.SameLayer
                            ? IndustryL10n.L($"[网外 {ent.DistanceM:F0}m]", $"[Far {ent.DistanceM:F0}m]")
                            : IndustryL10n.L("[异层]", "[Other Layer]"));
                    string chipTag = (ent.Rec.UpgradeSpeed > 0 || ent.Rec.UpgradeEnergy > 0 || ent.Rec.UpgradeMuffler > 0)
                        ? IndustryL10n.L($"  芯[速{ent.Rec.UpgradeSpeed} 能{ent.Rec.UpgradeEnergy} 静{ent.Rec.UpgradeMuffler}]",
                            $"  Chips[S{ent.Rec.UpgradeSpeed} E{ent.Rec.UpgradeEnergy} M{ent.Rec.UpgradeMuffler}]")
                        : "";
                    string nameLine = $"{IndustryL10n.Pick(ent.Def.NameZh, ent.Def.NameEn)}  {distTag}{chipTag}";
                    GUI.Label(new Rect(midX, rowRect.y + 4f, midW, 22f), nameLine,
                        ent.IsAlert ? _stWarnSingle : _stLabelSingle);

                    float subX = midX;
                    if (ent.IconItemId >= 0)
                    {
                        DrawCompactIcon(new Rect(midX, rowRect.y + 30f, 20f, 20f), GetItemSpriteSafe(ent.IconItemId));
                        subX += 24f;
                    }
                    string subText = string.IsNullOrEmpty(ent.RecipeLabel)
                        ? ent.StatusText
                        : $"{ent.RecipeLabel}  |  {ent.StatusText}";
                    float progBarW = 92f;
                    float subTextW = Mathf.Max(80f, (midX + midW) - subX - progBarW - 10f);
                    GUIStyle subStyle = ent.IsAlert ? _stWarnSingle : (ent.IsRunning ? _stGoodSingle : _stMutedSingle);
                    GUI.Label(new Rect(subX, rowRect.y + 29f, subTextW, 22f), subText, subStyle);

                    Rect pbRect = new Rect(midX + midW - progBarW - 4f, rowRect.y + 36f, progBarW, 9f);
                    GUI.Box(pbRect, GUIContent.none, _stBarBg);
                    if (ent.ProgressFrac > 0.01f)
                    {
                        GUI.Box(new Rect(pbRect.x, pbRect.y, Mathf.Clamp01(ent.ProgressFrac) * pbRect.width, pbRect.height),
                            GUIContent.none, ent.IsAlert ? _stBarYellow : _stBarGreen);
                    }

                    if (ent.Def.Kind != IndustryMachineKind.MasterConsole)
                    {
                        float opX = rowRect.x + cardW - rightOpsW;
                        if (GUI.Button(new Rect(opX, rowRect.y + 14f, 76f, 30f),
                            ent.Rec.PowerSwitchOn ? IndustryL10n.L("已开", "ON") : IndustryL10n.L("已关", "OFF"),
                            ent.Rec.PowerSwitchOn ? _stBtnPrimary : _stBtn))
                        {
                            ArmClickBlock();
                            if (IndustryNetSync.IsClientOnly)
                            {
                                IndustryNetSync.ClientSendPowerSwitch(ent.Obj, !ent.Rec.PowerSwitchOn);
                            }
                            else
                            {
                                ent.Rec.PowerSwitchOn = !ent.Rec.PowerSwitchOn;
                                IndustryPersistence.Dirty = true;
                                if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(ent.Obj);
                            }
                        }
                        if (GUI.Button(new Rect(opX + 82f, rowRect.y + 14f, 82f, 30f),
                            IndustryL10n.L("远程打开", "Open"), _stBtn))
                        {
                            ArmClickBlock();
                            Open(ent.Obj);
                            return;
                        }
                    }
                    else
                    {
                        float opX = rowRect.x + cardW - 88f;
                        GUI.Label(new Rect(opX, rowRect.y + 18f, 80f, 22f), IndustryL10n.L("[当前终端]", "[This]"), _stMutedSingle);
                    }

                    ry += rowStride;
                }

                DrawVerticalScrollBar(listRect, _consoleOffset, visible, _consoleFilteredScratch.Count);
                if (_consoleFilteredScratch.Count > visible)
                {
                    float py = listY + listH - 24f;
                    if (GUI.Button(new Rect(c.x, py, 78f, 24f), IndustryL10n.L("上一页", "Prev"), _stBtn))
                    {
                        ArmClickBlock();
                        _consoleOffset = Math.Max(0, _consoleOffset - visible);
                    }
                    GUI.Label(new Rect(c.x + 86f, py, cardW - 172f, 24f),
                        IndustryL10n.L($"滚轮或翻页：第 {(_consoleOffset + 1)}-{endIdx} / {_consoleFilteredScratch.Count} 台（悬停机器查看详情）",
                            $"Scroll/Page: {(_consoleOffset + 1)}-{endIdx} / {_consoleFilteredScratch.Count} (Hover machine for details)"), _stMutedSingle);
                    if (GUI.Button(new Rect(c.x + cardW - 78f, py, 78f, 24f), IndustryL10n.L("下一页", "Next"), _stBtn))
                    {
                        ArmClickBlock();
                        _consoleOffset = Math.Min(maxOff, _consoleOffset + visible);
                    }
                }
            }
        }

        private static string GetItemDescSafe(int itemId)
        {
            if (itemId < 0) return "";
            if (IndustryCatalog.ItemsById.TryGetValue(itemId, out var d))
                return IndustryL10n.Pick(d.DescZh, d.DescEn);
            try
            {
                var im = ItemManager.instance;
                var attr = im != null ? im.FindItemAttrById(itemId) : null;
                if (attr != null)
                {
                    string desc = attr.ItemDescription;
                    if (string.IsNullOrEmpty(desc)) desc = attr.itemDescription;
                    return desc ?? "";
                }
            }
            catch { }
            return "";
        }

        private static string GetItemVanillaAttrLine(int itemId)
        {
            if (itemId < 0) return "";
            try
            {
                var im = ItemManager.instance;
                var attr = im != null ? im.FindItemAttrById(itemId) : null;
                if (attr == null) return "";
                return IndustryL10n.L(
                    $"堆叠上限: {Math.Max(1, attr.stackNumber)}   重量: {attr.weight:F2}kg   价格: {attr.itemPrice:F0}",
                    $"Max Stack: {Math.Max(1, attr.stackNumber)}   Weight: {attr.weight:F2}kg   Value: {attr.itemPrice:F0}");
            }
            catch { return ""; }
        }

        private static string StripRichTags(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('<') < 0) return s ?? "";
            var sb = new StringBuilder(s.Length);
            bool inTag = false;
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '<') { inTag = true; continue; }
                if (ch == '>') { inTag = false; continue; }
                if (!inTag) sb.Append(ch);
            }
            return sb.ToString();
        }

        private static Sprite GetCncItemSpriteSafe(ItemAttr attr)
        {
            if (attr == null || attr.itemId < 0) return null;
            var sp = GetItemSpriteSafe(attr.itemId);
            if (sp != null) return sp;
            if (_cncFallbackSpriteCache.TryGetValue(attr.itemId, out var cached)) return cached;
            try
            {
                var im = ItemManager.instance;
                if (im != null)
                {
                    var data = im.GetRandomDataByAttr(attr, false, false);
                    if (data != null) sp = im.GetItemSprite(data);
                }
            }
            catch { sp = null; }
            _cncFallbackSpriteCache[attr.itemId] = sp;
            return sp;
        }

        private static string BuildCncShortStats(ItemAttr attr)
        {
            if (attr == null) return "";
            var rw = attr.TryCast<ItemAttr_RangedWeapon>();
            if (rw != null)
            {
                string dmg = rw.bulletNumber > 1 ? $"{rw.damage:F0}x{rw.bulletNumber}" : $"{rw.damage:F0}";
                int rpm = rw.fireInterval > 0.005f ? Mathf.RoundToInt(60f / rw.fireInterval) : 0;
                return IndustryL10n.L(
                    $"威力 {dmg} · 射速 {rpm}/分 · 射程 {rw.fireRange:F0}m · 弹容 {rw.magazineSize}",
                    $"Dmg {dmg} | {rpm} RPM | Rng {rw.fireRange:F0}m | Mag {rw.magazineSize}");
            }
            var mw = attr.TryCast<ItemAttr_MeleeWeapon>();
            if (mw != null)
            {
                return IndustryL10n.L(
                    $"近战威力 {mw.damage:F0} · 间隔 {mw.fireInterval:F2}s · 距离 {mw.weaponLength:F1}m",
                    $"Melee Dmg {mw.damage:F0} | Int {mw.fireInterval:F2}s | Reach {mw.weaponLength:F1}m");
            }
            var mag = attr.TryCast<ItemAttr_Magazine>();
            if (mag != null)
            {
                string ammoNm = mag.ammoId >= 0 ? IndustryWorldGen.GetItemDisplayName(mag.ammoId) : IndustryL10n.L("通用", "Std");
                return IndustryL10n.L($"弹匣容量 {mag.magazineSize} 发 · {ammoNm}", $"Cap {mag.magazineSize} · {ammoNm}");
            }
            var gp = attr.TryCast<ItemAttr_GunPart>();
            if (gp != null)
            {
                return IndustryL10n.L($"战术配件 ({gp.gunPartType})", $"Gun Part ({gp.gunPartType})");
            }
            return IndustryL10n.L($"重量 {attr.weight:F2}kg · 参考价 {attr.itemPrice:F0}", $"Wt {attr.weight:F2}kg | Val {attr.itemPrice:F0}");
        }

        private static void BuildCncDetailLines(ItemAttr attr, List<(string text, bool isGood)> outLines)
        {
            outLines.Clear();
            if (attr == null) return;

            var rw = attr.TryCast<ItemAttr_RangedWeapon>();
            if (rw != null)
            {
                string dmg = rw.bulletNumber > 1 ? $"{rw.damage:F0} x {rw.bulletNumber}" : $"{rw.damage:F0}";
                int rpm = rw.fireInterval > 0.005f ? Mathf.RoundToInt(60f / rw.fireInterval) : 0;
                string ammoNm = rw.ammoId >= 0 ? IndustryWorldGen.GetItemDisplayName(rw.ammoId) : IndustryL10n.L("内置/特种供能", "Built-in");
                outLines.Add((IndustryL10n.L($"单发威力：{dmg}   |   射速：{rpm} 发/分   |   射程：{rw.fireRange:F0}m",
                    $"Damage: {dmg}   |   Rate: {rpm} RPM   |   Range: {rw.fireRange:F0}m"), true));
                outLines.Add((IndustryL10n.L($"口径弹药：{ammoNm}   |   弹匣：{rw.magazineSize}发   |   换弹：{rw.reloadTime:F1}s   |   噪音：{rw.noiseRange:F0}",
                    $"Ammo: {ammoNm}   |   Mag: {rw.magazineSize}   |   Reload: {rw.reloadTime:F1}s   |   Noise: {rw.noiseRange:F0}"), false));
            }
            else if (attr.TryCast<ItemAttr_MeleeWeapon>() is var mw && mw != null)
            {
                outLines.Add((IndustryL10n.L($"近战威力：{mw.damage:F0}   |   攻击间隔：{mw.fireInterval:F2}s   |   攻击距离：{mw.weaponLength:F1}m",
                    $"Melee Dmg: {mw.damage:F0}   |   Interval: {mw.fireInterval:F2}s   |   Reach: {mw.weaponLength:F1}m"), true));
            }
            else if (attr.TryCast<ItemAttr_Magazine>() is var mag && mag != null)
            {
                string ammoNm = mag.ammoId >= 0 ? IndustryWorldGen.GetItemDisplayName(mag.ammoId) : IndustryL10n.L("通用", "Std");
                outLines.Add((IndustryL10n.L($"装弹容量：{mag.magazineSize} 发   |   适用口径：{ammoNm}",
                    $"Capacity: {mag.magazineSize} rds   |   Caliber: {ammoNm}"), true));
            }
            else if (attr.TryCast<ItemAttr_GunPart>() is var gp && gp != null)
            {
                var sb = new StringBuilder(64);
                sb.Append(IndustryL10n.L($"部位：{gp.gunPartType}", $"Slot: {gp.gunPartType}"));
                if (Mathf.Abs(gp.damageFloat - 1f) > 0.01f && gp.damageFloat > 0.01f)
                    sb.Append($"  |  {IndustryL10n.L("威力", "Dmg")} x{gp.damageFloat:F2}");
                if (Mathf.Abs(gp.fireIntervalFloat - 1f) > 0.01f && gp.fireIntervalFloat > 0.01f)
                    sb.Append($"  |  {IndustryL10n.L("间隔", "Int")} x{gp.fireIntervalFloat:F2}");
                if (Mathf.Abs(gp.noiseFloat - 1f) > 0.01f && gp.noiseFloat > 0.01f)
                    sb.Append($"  |  {IndustryL10n.L("噪音", "Noise")} x{gp.noiseFloat:F2}");
                if (Mathf.Abs(gp.sightRangeFloat - 1f) > 0.01f && gp.sightRangeFloat > 0.01f)
                    sb.Append($"  |  {IndustryL10n.L("视野", "Sight")} x{gp.sightRangeFloat:F2}");
                if (gp.sniperScopeMagnification > 0.1f)
                    sb.Append($"  |  {IndustryL10n.L("倍镜", "Zoom")} {gp.sniperScopeMagnification:F1}x");
                outLines.Add((sb.ToString(), true));
            }

            outLines.Add((IndustryL10n.L(
                $"堆叠上限: {Math.Max(1, attr.stackNumber)}   重量: {attr.weight:F2}kg   参考价: {attr.itemPrice:F0}",
                $"Max Stack: {Math.Max(1, attr.stackNumber)}   Weight: {attr.weight:F2}kg   Value: {attr.itemPrice:F0}"), false));
        }

        private static readonly List<(string text, bool isGood)> _cncDetailLinesScratch = new List<(string, bool)>(6);

        private static void DrawHoverTooltip()
        {
            if (_hoverRecipe == null && string.IsNullOrEmpty(_hoverChipGuid) && _hoverConsoleEntry == null &&
                (_hoverCncAttr == null || _hoverCncRecipe == null) && _hoverCncPartAttr == null)
                return;

            float tipW = 342f;
            float pad = 12f;
            float innerW = tipW - pad * 2f;

            if (_hoverCncPartAttr != null)
            {
                var partAttr = _hoverCncPartAttr;
                var gp = partAttr.TryCast<ItemAttr_GunPart>();
                string nm = !string.IsNullOrEmpty(partAttr.ItemName) ? partAttr.ItemName : partAttr.itemName;
                string rawDesc = StripRichTags(GetItemDescSafe(partAttr.itemId));
                float cTipW = 382f;
                float cInnerW = cTipW - pad * 2f;
                float descH = string.IsNullOrEmpty(rawDesc) ? 0f : Mathf.Max(20f, _stTipBody.CalcHeight(new GUIContent(rawDesc), cInnerW) + 6f);

                _cncDetailLinesScratch.Clear();
                if (gp != null)
                {
                    _cncDetailLinesScratch.Add((IndustryL10n.L($"配件部位：{GetGunPartSlotLabel((int)gp.gunPartType)}",
                        $"Slot: {GetGunPartSlotLabel((int)gp.gunPartType)}"), true));
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("伤害倍率", "Damage"), gp.damageFloat, true);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("射击间隔", "Fire Interval"), gp.fireIntervalFloat, false);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("出膛速度", "Muzzle Speed"), gp.speedFloat, true);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("扩散偏移", "Spread"), gp.accuracyFloat, false);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("后坐力", "Recoil"), gp.recoilIntensityFloat, false);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("射击噪音", "Noise"), gp.noiseFloat, false);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("视野距离", "Sight Range"), gp.sightRangeFloat, true);
                    AppendPctDelta(_cncDetailLinesScratch, IndustryL10n.L("视场角度", "Sight Angle"), gp.sightAngleFloat, true);
                    if (gp.sniperScopeEffect && gp.sniperScopeMagnification > 0.1f)
                        _cncDetailLinesScratch.Add((IndustryL10n.L($"狙击倍镜效果：{gp.sniperScopeMagnification:F1}x", $"Sniper Zoom: {gp.sniperScopeMagnification:F1}x"), true));
                    if (gp.laserEffect)
                        _cncDetailLinesScratch.Add((IndustryL10n.L("激光指示瞄准辅助", "Laser Aiming Aid"), true));
                    if (gp.thermalVision)
                        _cncDetailLinesScratch.Add((IndustryL10n.L("热成像探测视界", "Thermal Imaging"), true));
                    if (gp.nightVisionEffect)
                        _cncDetailLinesScratch.Add((IndustryL10n.L("夜视微光增强", "Night Vision"), true));
                }
                else
                {
                    _cncDetailLinesScratch.Add((IndustryL10n.L($"配件部位：{GetGunPartSlotLabel(3)}",
                        $"Slot: {GetGunPartSlotLabel(3)}"), true));
                    _cncDetailLinesScratch.Add((IndustryL10n.L("功能：自动回收击发后抛出的空弹壳", "Auto-collects ejected shell casings"), true));
                    _cncDetailLinesScratch.Add((IndustryL10n.L(
                        $"重量: {partAttr.weight:F2}kg   参考价: {partAttr.itemPrice:F0}",
                        $"Weight: {partAttr.weight:F2}kg   Value: {partAttr.itemPrice:F0}"), false));
                }

                var player = GameController.instance?.playerCharacter;
                int stock = player != null ? CountAvailableEverywhere(player, partAttr.itemId) : 0;
                var pRec = FindArsenalPartRecipe(partAttr);
                int matRows = (stock <= 0 && pRec?.recipeItems != null) ? pRec.recipeItems.Count : 0;

                float tipH = pad + 56f + (descH > 0f ? descH + 6f : 0f) + 8f +
                             _cncDetailLinesScratch.Count * 21f +
                             (matRows > 0 ? (8f + 22f + matRows * 24f + 6f) : 0f) + 26f + pad;

                Vector2 mPos = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float tx = mPos.x - cTipW - 18f;
                if (tx < 10f) tx = mPos.x + 18f;
                if (tx + cTipW > Screen.width - 10f) tx = Screen.width - cTipW - 10f;
                float ty = mPos.y + 14f;
                if (ty + tipH > Screen.height - 10f) ty = Screen.height - tipH - 10f;
                if (ty < 10f) ty = 10f;

                GUI.Box(new Rect(tx - 1f, ty - 1f, cTipW + 2f, tipH + 2f), GUIContent.none, _stTipBorder);
                GUI.Box(new Rect(tx, ty, cTipW, tipH), GUIContent.none, _stTipBg);

                float y = ty + pad;
                DrawCompactIcon(new Rect(tx + pad, y + 1f, 64f, 48f), GetCncItemSpriteSafe(partAttr), drawBg: true);
                GUI.Label(new Rect(tx + pad + 72f, y + 2f, cInnerW - 72f, 24f), nm, _stTipTitle);
                string stockStr = stock > 0
                    ? IndustryL10n.L($"全仓现货 x{stock}（直接装用，不另扣材料）", $"In Stock x{stock} (Used directly)")
                    : (pRec != null
                        ? IndustryL10n.L("无现货 · 可由 CNC 工坊并单连带精造", "No stock · Craftable together with gun")
                        : IndustryL10n.L("无现货且无配方 · 需自备或拆除后造", "No stock & non-craftable · Bring own"));
                GUI.Label(new Rect(tx + pad + 72f, y + 27f, cInnerW - 72f, 22f), stockStr, stock > 0 ? _stTipGood : _stTipGold);
                y += 54f;

                if (descH > 0f)
                {
                    GUI.Label(new Rect(tx + pad, y, cInnerW, descH), rawDesc, _stTipBody);
                    y += descH + 6f;
                }
                GUI.Box(new Rect(tx + pad, y + 2f, cInnerW, 1f), GUIContent.none, _stTipSep);
                y += 8f;

                for (int i = 0; i < _cncDetailLinesScratch.Count; i++)
                {
                    var dl = _cncDetailLinesScratch[i];
                    GUI.Label(new Rect(tx + pad, y, cInnerW, 21f), dl.text, dl.isGood ? _stTipGood : _stTipCyan);
                    y += 21f;
                }

                if (matRows > 0)
                {
                    GUI.Box(new Rect(tx + pad, y + 2f, cInnerW, 1f), GUIContent.none, _stTipSep);
                    y += 8f;
                    GUI.Label(new Rect(tx + pad, y, cInnerW, 20f),
                        IndustryL10n.L("并单精造追加材料（可用 / 需）：", "Extra Materials if Crafted Together:"), _stTipGold);
                    y += 22f;
                    for (int i = 0; i < pRec.recipeItems.Count; i++)
                    {
                        var ri = pRec.recipeItems[i];
                        int need = Mathf.RoundToInt(Mathf.Max(1f, ri.itemNumber));
                        int have = player != null ? CountAvailableEverywhere(player, ri.itemId) : 0;
                        bool ok = have >= need;
                        DrawCompactIcon(new Rect(tx + pad, y + 2f, 20f, 20f), GetItemSpriteSafe(ri.itemId));
                        GUI.Label(new Rect(tx + pad + 26f, y, cInnerW - 110f, 24f),
                            IndustryWorldGen.GetItemDisplayName(ri.itemId), _stLabelSingle);
                        GUI.Label(new Rect(tx + pad + cInnerW - 82f, y, 82f, 24f),
                            ok ? $"{have}/{need}" : IndustryL10n.L($"{have}/{need} [缺]", $"{have}/{need} [Miss]"),
                            ok ? _stTipRightGood : _stTipRightBad);
                        y += 24f;
                    }
                    y += 6f;
                }

                GUI.Label(new Rect(tx + pad, y + 2f, cInnerW, 22f),
                    IndustryL10n.L("点击右侧卡片立即预装至枪械并预览实时拼装效果", "Click to pre-install onto weapon & live-preview"), _stTipGold);
                return;
            }

            if (_hoverCncAttr != null && _hoverCncRecipe != null)
            {
                var attr = _hoverCncAttr;
                var recCnc = _hoverCncRecipe;
                float cTipW = 376f;
                float cInnerW = cTipW - pad * 2f;

                string nm = !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : attr.itemName;
                string sub = IndustryL10n.L(
                    $"单次制造产物：{nm} x{Math.Max(1, recCnc.outputItemNumber)}",
                    $"Craft Yield: {nm} x{Math.Max(1, recCnc.outputItemNumber)}");
                string rawDesc = StripRichTags(GetItemDescSafe(attr.itemId));
                float descH = string.IsNullOrEmpty(rawDesc) ? 0f : Mathf.Max(20f, _stTipBody.CalcHeight(new GUIContent(rawDesc), cInnerW) + 4f);

                BuildCncDetailLines(attr, _cncDetailLinesScratch);
                int matRows = recCnc.recipeItems != null ? recCnc.recipeItems.Count : 0;

                float cTipH = pad + 54f + (descH > 0f ? descH + 6f : 0f) + 8f + (_cncDetailLinesScratch.Count * 22f) + 8f;
                if (matRows > 0) cTipH += 20f + matRows * 24f + 6f;
                cTipH += 24f + pad;

                Vector2 mPos = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float tx = mPos.x - cTipW - 18f;
                if (tx < 10f) tx = mPos.x + 18f;
                if (tx + cTipW > Screen.width - 10f) tx = Screen.width - cTipW - 10f;
                float ty = Mathf.Clamp(mPos.y - 28f, 10f, Mathf.Max(10f, Screen.height - cTipH - 10f));

                Rect boxR = new Rect(tx, ty, cTipW, cTipH);
                GUI.Box(new Rect(boxR.x - 1f, boxR.y - 1f, boxR.width + 2f, boxR.height + 2f), GUIContent.none, _stTipBorder);
                GUI.Box(boxR, GUIContent.none, _stTipBg);

                float y = ty + pad;
                DrawCompactIcon(new Rect(tx + pad, y + 1f, 76f, 50f), GetCncItemSpriteSafe(attr), drawBg: true);
                GUI.Label(new Rect(tx + pad + 84f, y + 2f, cInnerW - 84f, 24f), nm, _stTipTitle);
                GUI.Label(new Rect(tx + pad + 84f, y + 27f, cInnerW - 84f, 22f), sub, _stTipGold);
                y += 54f;

                if (descH > 0f)
                {
                    GUI.Label(new Rect(tx + pad, y, cInnerW, descH), rawDesc, _stTipBody);
                    y += descH + 6f;
                }

                GUI.Box(new Rect(tx + pad, y + 2f, cInnerW, 1f), GUIContent.none, _stTipSep);
                y += 8f;

                for (int i = 0; i < _cncDetailLinesScratch.Count; i++)
                {
                    var dl = _cncDetailLinesScratch[i];
                    GUI.Label(new Rect(tx + pad, y, cInnerW, 22f), dl.text, dl.isGood ? _stTipGood : _stTipCyan);
                    y += 22f;
                }

                if (matRows > 0)
                {
                    GUI.Box(new Rect(tx + pad, y + 2f, cInnerW, 1f), GUIContent.none, _stTipSep);
                    y += 8f;
                    GUI.Label(new Rect(tx + pad, y, cInnerW, 20f),
                        IndustryL10n.L("所需原料（全仓可用 / 需求）", "Required Materials (Available / Need)"), _stTipGold);
                    y += 20f;

                    var player = GameController.instance?.playerCharacter;
                    for (int i = 0; i < recCnc.recipeItems.Count; i++)
                    {
                        var ri = recCnc.recipeItems[i];
                        int need = Mathf.RoundToInt(Mathf.Max(1f, ri.itemNumber));
                        int have = player != null ? CountAvailableEverywhere(player, ri.itemId) : 0;
                        bool ok = have >= need;
                        DrawCompactIcon(new Rect(tx + pad, y + 2f, 20f, 20f), GetItemSpriteSafe(ri.itemId));
                        GUI.Label(new Rect(tx + pad + 26f, y, cInnerW - 110f, 24f),
                            IndustryWorldGen.GetItemDisplayName(ri.itemId), _stLabelSingle);
                        string qtyStr = ok ? $"{have}/{need}" : IndustryL10n.L($"{have}/{need} [缺]", $"{have}/{need} [Miss]");
                        GUI.Label(new Rect(tx + pad + cInnerW - 82f, y, 82f, 24f),
                            qtyStr, ok ? _stTipRightGood : _stTipRightBad);
                        y += 24f;
                    }
                    y += 6f;
                }

                GUI.Label(new Rect(tx + pad, y + 2f, cInnerW, 22f),
                    IndustryL10n.L("点击右侧 [数控精造] 自动扣除背包/箱子/终端材料并出货", "Click [CNC Craft] to craft from bag/nearby chests/terminal"), _stTipGold);
                return;
            }

            if (_hoverRecipe != null)
            {
                var rep = _hoverRecipe;
                var inInv = _hoverRecipeInv;
                var def = _hoverMachineDef;
                var rec = _hoverMachineRec;

                int iconId = GetRecipePrimaryIconItemId(rep);
                string title = rep.GetDisplayLabel();
                string subTitle;
                if (rep.Outputs != null && rep.Outputs.Length > 0 && rep.Outputs[0].itemId >= 0)
                {
                    subTitle = IndustryL10n.L(
                        $"产物：{IndustryWorldGen.GetItemDisplayName(rep.Outputs[0].itemId)} x{rep.Outputs[0].count}",
                        $"Yield: {IndustryWorldGen.GetItemDisplayName(rep.Outputs[0].itemId)} x{rep.Outputs[0].count}");
                }
                else
                {
                    int wDelta = def != null ? def.WattageDelta : 600;
                    float burnS = IndustryMachineRuntime.GetGeneratorFuelDurationSec(def, rep);
                    string wFmt = IndustryPowerAndGrid.FormatWatts(wDelta, showSign: true);
                    subTitle = IndustryL10n.L($"供燃发电：{wFmt} · 持续 {burnS:F0} 秒", $"Fuel Power: {wFmt} · {burnS:F0}s");
                }

                string desc = GetItemDescSafe(iconId);
                float descH = string.IsNullOrEmpty(desc) ? 0f : Mathf.Max(20f, _stTipBody.CalcHeight(new GUIContent(desc), innerW) + 4f);
                int inRows = rep.Inputs != null ? rep.Inputs.Length : 0;
                int outRows = (rep.Outputs != null && rep.Outputs.Length > 1) ? rep.Outputs.Length : 0;
                string attrLine = GetItemVanillaAttrLine(iconId);

                float tipH = pad + 44f + (descH > 0f ? descH + 4f : 0f) + 8f;
                if (inRows > 0) tipH += 20f + inRows * 24f + 6f;
                if (outRows > 0) tipH += 8f + 20f + outRows * 24f;
                tipH += 8f + 22f; // time row
                if (rep.WaterCostMl > 0f) tipH += 22f;
                if (!string.IsNullOrEmpty(attrLine)) tipH += 22f;
                tipH += 24f + pad;

                Vector2 mPos = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float tx = mPos.x - tipW - 18f;
                if (tx < 10f) tx = mPos.x + 18f;
                if (tx + tipW > Screen.width - 10f) tx = Screen.width - tipW - 10f;
                float ty = Mathf.Clamp(mPos.y - 24f, 10f, Mathf.Max(10f, Screen.height - tipH - 10f));

                Rect boxR = new Rect(tx, ty, tipW, tipH);
                GUI.Box(new Rect(boxR.x - 1f, boxR.y - 1f, boxR.width + 2f, boxR.height + 2f), GUIContent.none, _stTipBorder);
                GUI.Box(boxR, GUIContent.none, _stTipBg);

                float y = ty + pad;
                DrawCompactIcon(new Rect(tx + pad, y + 2f, 38f, 38f), GetItemSpriteSafe(iconId), drawBg: true);
                GUI.Label(new Rect(tx + pad + 46f, y, innerW - 46f, 22f), title, _stTipTitle);
                GUI.Label(new Rect(tx + pad + 46f, y + 22f, innerW - 46f, 20f), subTitle, _stTipGold);
                y += 44f;

                if (descH > 0f)
                {
                    GUI.Label(new Rect(tx + pad, y, innerW, descH), desc, _stTipBody);
                    y += descH + 4f;
                }

                GUI.Box(new Rect(tx + pad, y + 2f, innerW, 1f), GUIContent.none, _stTipSep);
                y += 8f;

                if (inRows > 0)
                {
                    GUI.Label(new Rect(tx + pad, y, innerW, 20f),
                        IndustryL10n.L("所需原料（原料栏实持 / 需求）", "Required Inputs (In Slot / Need)"), _stTipGold);
                    y += 20f;
                    for (int i = 0; i < rep.Inputs.Length; i++)
                    {
                        int reqId = rep.Inputs[i].itemId;
                        int reqCnt = rep.Inputs[i].count;
                        int have = inInv != null ? IndustryMachineRuntime.CountItemInInventory(inInv, reqId) : 0;
                        bool ok = have >= reqCnt;
                        DrawCompactIcon(new Rect(tx + pad, y + 2f, 20f, 20f), GetItemSpriteSafe(reqId));
                        GUI.Label(new Rect(tx + pad + 26f, y, innerW - 104f, 24f),
                            IndustryWorldGen.GetItemDisplayName(reqId), _stLabelSingle);
                        string qtyStr = inInv != null
                            ? (ok ? $"{have}/{reqCnt}" : IndustryL10n.L($"{have}/{reqCnt} [缺]", $"{have}/{reqCnt} [Miss]"))
                            : $"x{reqCnt}";
                        GUI.Label(new Rect(tx + pad + innerW - 76f, y, 76f, 24f),
                            qtyStr, (inInv == null || ok) ? _stTipRightGood : _stTipRightBad);
                        y += 24f;
                    }
                    y += 6f;
                }

                if (outRows > 0)
                {
                    GUI.Box(new Rect(tx + pad, y + 2f, innerW, 1f), GUIContent.none, _stTipSep);
                    y += 8f;
                    GUI.Label(new Rect(tx + pad, y, innerW, 20f), IndustryL10n.L("全部产出物", "All Outputs"), _stTipCyan);
                    y += 20f;
                    for (int i = 0; i < rep.Outputs.Length; i++)
                    {
                        int outId = rep.Outputs[i].itemId;
                        int outCnt = rep.Outputs[i].count;
                        DrawCompactIcon(new Rect(tx + pad, y + 2f, 20f, 20f), GetItemSpriteSafe(outId));
                        GUI.Label(new Rect(tx + pad + 26f, y, innerW - 26f, 24f),
                            $"{IndustryWorldGen.GetItemDisplayName(outId)}  x{outCnt}", _stTipGood);
                        y += 24f;
                    }
                }

                GUI.Box(new Rect(tx + pad, y + 2f, innerW, 1f), GUIContent.none, _stTipSep);
                y += 8f;

                float upgSpd = IndustryPowerAndGrid.CalcSpeedMultiplier(rec != null ? rec.UpgradeSpeed : 0);
                float waterMul = (rep.WaterCostMl > 0f && rec != null && rec.WaterMl >= 20f) ? 1.35f : 1f;
                float effDur = rep.DurationSec / Mathf.Max(0.1f, upgSpd * waterMul);
                string timeTxt = Mathf.Abs(effDur - rep.DurationSec) > 0.2f
                    ? IndustryL10n.L($"加工耗时：{rep.DurationSec:F1}s  ->  加速后 {effDur:F1}s", $"Cycle Time: {rep.DurationSec:F1}s -> {effDur:F1}s boosted")
                    : IndustryL10n.L($"单次耗时：{rep.DurationSec:F1}s", $"Cycle Time: {rep.DurationSec:F1}s");
                GUI.Label(new Rect(tx + pad, y, innerW, 22f), timeTxt, _stTipBody);
                y += 22f;

                if (rep.WaterCostMl > 0f)
                {
                    bool hasW = rec != null && rec.WaterMl >= 20f;
                    GUI.Label(new Rect(tx + pad, y, innerW, 22f),
                        IndustryL10n.L($"水泵联动：需水 {rep.WaterCostMl:F0}mL (+35%提速 · {(hasW ? "当前有水" : "可接水泵")})",
                            $"Water Boost: {rep.WaterCostMl:F0}mL (+35% speed · {(hasW ? "Active" : "Optional")})"), _stTipCyan);
                    y += 22f;
                }

                if (!string.IsNullOrEmpty(attrLine))
                {
                    GUI.Label(new Rect(tx + pad, y, innerW, 22f), attrLine, _stMutedSingle);
                    y += 22f;
                }

                GUI.Label(new Rect(tx + pad, y + 2f, innerW, 22f),
                    IndustryL10n.L("点击配方设为优先，并自动从背包/箱子/终端补料", "Click to prioritize & auto-pull inputs"), _stTipGold);
                return;
            }

            if (!string.IsNullOrEmpty(_hoverChipGuid))
            {
                IndustryCatalog.ItemsByGuid.TryGetValue(_hoverChipGuid, out var cDef);
                int cid = IndustryCatalog.IdOf(_hoverChipGuid);
                string cName = cDef != null ? IndustryL10n.Pick(cDef.NameZh, cDef.NameEn) : IndustryWorldGen.GetItemDisplayName(cid);
                string cDesc = cDef != null ? IndustryL10n.Pick(cDef.DescZh, cDef.DescEn) : "";
                string effLine;
                if (_hoverChipGuid == IndustryCatalog.G_PART_UPG_SPEED)
                {
                    float curS = IndustryPowerAndGrid.CalcSpeedMultiplier(_hoverChipCount);
                    float curP = IndustryPowerAndGrid.CalcSpeedPowerMultiplier(_hoverChipCount);
                    effLine = IndustryL10n.L(
                        $"1~4张速: 1.75/2.75/4.0/5.5x (耗1.9~12x) | 当前: {curS:F2}x速 {curP:F1}x耗",
                        $"1-4x Spd: 1.75/2.75/4.0/5.5x (Pwr 1.9-12x) | Now: {curS:F2}x ({curP:F1}x Pwr)");
                }
                else if (_hoverChipGuid == IndustryCatalog.G_PART_UPG_ENERGY)
                {
                    float curE = IndustryPowerAndGrid.CalcEnergySavingMultiplier(_hoverChipCount) * 100f;
                    float curCap = IndustryPowerAndGrid.CalcCapBufferMaxWh(_hoverChipCount);
                    effLine = IndustryL10n.L(
                        $"1~4张耗: 68%/46%/31%/20% (+300~4500Wh) | 当前: {curE:F0}%耗 · {curCap:F0}Wh",
                        $"1-4x Pwr: 68/46/31/20% (300-4500Wh) | Now: {curE:F0}% Pwr · {curCap:F0}Wh");
                }
                else
                    effLine = IndustryL10n.L($"每张: 噪音 x0.68 · 覆盖域 +2m  |  当前: +{(_hoverChipCount * 2)}m", $"Each: 0.68x Noise · +2m Range | Now: +{_hoverChipCount * 2}m");

                float descH = string.IsNullOrEmpty(cDesc) ? 0f : Mathf.Max(20f, _stTipBody.CalcHeight(new GUIContent(cDesc), innerW) + 4f);
                float tipH = pad + 44f + descH + 8f + 22f + 24f + pad;

                Vector2 mPos = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float tx = mPos.x - tipW - 18f;
                if (tx < 10f) tx = mPos.x + 18f;
                if (tx + tipW > Screen.width - 10f) tx = Screen.width - tipW - 10f;
                float ty = Mathf.Clamp(mPos.y - 24f, 10f, Mathf.Max(10f, Screen.height - tipH - 10f));

                Rect boxR = new Rect(tx, ty, tipW, tipH);
                GUI.Box(new Rect(boxR.x - 1f, boxR.y - 1f, boxR.width + 2f, boxR.height + 2f), GUIContent.none, _stTipBorder);
                GUI.Box(boxR, GUIContent.none, _stTipBg);

                float y = ty + pad;
                DrawCompactIcon(new Rect(tx + pad, y + 2f, 38f, 38f), GetItemSpriteSafe(cid), drawBg: true);
                GUI.Label(new Rect(tx + pad + 46f, y, innerW - 46f, 22f), cName, _stTipTitle);
                GUI.Label(new Rect(tx + pad + 46f, y + 22f, innerW - 46f, 20f),
                    IndustryL10n.L($"当前已插：{_hoverChipCount} / 4 张", $"Installed: {_hoverChipCount} / 4"), _stTipGold);
                y += 44f;

                if (descH > 0f)
                {
                    GUI.Label(new Rect(tx + pad, y, innerW, descH), cDesc, _stTipBody);
                    y += descH + 4f;
                }
                GUI.Box(new Rect(tx + pad, y + 2f, innerW, 1f), GUIContent.none, _stTipSep);
                y += 8f;
                GUI.Label(new Rect(tx + pad, y, innerW, 22f), effLine, _stTipGood);
                y += 22f;
                GUI.Label(new Rect(tx + pad, y + 2f, innerW, 22f),
                    IndustryL10n.L("点 [+插] 自动取背包/附近箱子/终端；拆机全额退还", "Click [+In] to pull from bag/storage; 100% refunded on pack-up"), _stTipGold);
                return;
            }

            if (_hoverConsoleEntry != null && _hoverConsoleEntry.Def != null)
            {
                var ent = _hoverConsoleEntry;
                string mName = IndustryL10n.Pick(ent.Def.NameZh, ent.Def.NameEn);
                string mDesc = IndustryCatalog.GetMachineDescLocalized(ent.Def);
                float descH = string.IsNullOrEmpty(mDesc) ? 0f : Mathf.Max(20f, _stTipBody.CalcHeight(new GUIContent(mDesc), innerW) + 4f);
                float tipH = pad + 44f + descH + 8f + 22f + 22f + 24f + pad;

                Vector2 mPos = Event.current != null ? Event.current.mousePosition : Vector2.zero;
                float tx = mPos.x - tipW - 18f;
                if (tx < 10f) tx = mPos.x + 18f;
                if (tx + tipW > Screen.width - 10f) tx = Screen.width - tipW - 10f;
                float ty = Mathf.Clamp(mPos.y - 24f, 10f, Mathf.Max(10f, Screen.height - tipH - 10f));

                Rect boxR = new Rect(tx, ty, tipW, tipH);
                GUI.Box(new Rect(boxR.x - 1f, boxR.y - 1f, boxR.width + 2f, boxR.height + 2f), GUIContent.none, _stTipBorder);
                GUI.Box(boxR, GUIContent.none, _stTipBg);

                float y = ty + pad;
                DrawCompactIcon(new Rect(tx + pad, y + 2f, 38f, 38f), ent.Def.Sprite, drawBg: true);
                GUI.Label(new Rect(tx + pad + 46f, y, innerW - 46f, 22f), mName, _stTipTitle);
                GUI.Label(new Rect(tx + pad + 46f, y + 22f, innerW - 46f, 20f),
                    IndustryL10n.L($"电网：{ent.Power.StatusSummaryZh}", $"Grid: {ent.Power.StatusSummaryZh}"), _stTipGold);
                y += 44f;

                if (descH > 0f)
                {
                    GUI.Label(new Rect(tx + pad, y, innerW, descH), mDesc, _stTipBody);
                    y += descH + 4f;
                }
                GUI.Box(new Rect(tx + pad, y + 2f, innerW, 1f), GUIContent.none, _stTipSep);
                y += 8f;
                GUI.Label(new Rect(tx + pad, y, innerW, 22f),
                    IndustryL10n.L($"当前工况：{ent.StatusText}", $"Status: {ent.StatusText}"), ent.IsAlert ? _stTipBad : _stTipGood);
                y += 22f;
                GUI.Label(new Rect(tx + pad, y, innerW, 22f),
                    IndustryL10n.L($"已插芯片：加速 {ent.Rec.UpgradeSpeed} / 节能 {ent.Rec.UpgradeEnergy} / 消音 {ent.Rec.UpgradeMuffler}",
                        $"Chips: Speed {ent.Rec.UpgradeSpeed} / Energy {ent.Rec.UpgradeEnergy} / Muffler {ent.Rec.UpgradeMuffler}"), _stTipCyan);
                y += 22f;
                GUI.Label(new Rect(tx + pad, y + 2f, innerW, 22f),
                    IndustryL10n.L("点右侧 [已开/已关] 遥控电源，[远程打开] 直达操作面板", "Toggle power or click [Open] to operate remotely"), _stTipGold);
            }
        }

        private static bool MatchesCncFilter(ItemAttr attr)
        {
            if (attr == null) return false;
            switch (_cncCategory)
            {
                case "weapon":
                    if (attr.itemType != ItemType.RangedWeapon && attr.itemType != ItemType.MeleeWeapon) return false;
                    break;
                case "part":
                    if (attr.itemType != ItemType.GunPart) return false;
                    break;
                case "mag":
                    if (attr.itemType != ItemType.Magazine) return false;
                    break;
                case "other":
                    if (attr.itemType == ItemType.RangedWeapon || attr.itemType == ItemType.MeleeWeapon ||
                        attr.itemType == ItemType.GunPart || attr.itemType == ItemType.Magazine)
                        return false;
                    break;
            }
            if (!string.IsNullOrWhiteSpace(_cncSearch))
            {
                string kw = _cncSearch.Trim();
                string nm = (!string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : attr.itemName) ?? "";
                string nmEn = attr.ItemName_EN ?? "";
                if (nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0 &&
                    nmEn.IndexOf(kw, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            }
            return true;
        }

        private static bool CanCraftCncRecipe(HumanCharacterController player, RecipeData recipe)
        {
            if (player == null || recipe == null || recipe.recipeItems == null) return false;
            if (ZedIndustryDevBridge.IsDevFreeBuildEnabled()) return true;
            for (int i = 0; i < recipe.recipeItems.Count; i++)
            {
                var ri = recipe.recipeItems[i];
                int need = Mathf.RoundToInt(Mathf.Max(1f, ri.itemNumber));
                if (ri.itemId >= 0 && CountAvailableEverywhere(player, ri.itemId) < need)
                    return false;
            }
            return true;
        }

        private static string GetGunPartSlotLabel(int slot)
        {
            return slot switch
            {
                0 => IndustryL10n.L("枪管", "Barrel"),
                1 => IndustryL10n.L("瞄具", "Aimer"),
                2 => IndustryL10n.L("枪托", "Gunstock"),
                3 => IndustryL10n.L("弹壳收集器", "Catcher"),
                4 => IndustryL10n.L("下挂导轨", "Underbarrel"),
                _ => IndustryL10n.L("配件", "Part")
            };
        }

        private static bool IsCncSlotModifiable(ItemAttr_RangedWeapon rw, int slotIdx)
        {
            if (rw == null || slotIdx < 0 || slotIdx > 4) return false;
            try
            {
                return rw.IsSlotModifiable((GunPartType)slotIdx);
            }
            catch
            {
                return rw.partModifiable != null && slotIdx < rw.partModifiable.Length && rw.partModifiable[slotIdx];
            }
        }

        private static bool IsDefaultUnderbarrelLightOn(ItemAttr_GunPart gp)
        {
            if (gp == null) return false;
            if (gp.laserEffect) return true;
            string zh = gp.ItemName ?? "";
            string en = gp.ItemName_EN ?? "";
            return zh.IndexOf("灯", StringComparison.Ordinal) >= 0 ||
                   zh.IndexOf("激光", StringComparison.Ordinal) >= 0 ||
                   en.IndexOf("Light", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   en.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   en.IndexOf("X300", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   en.IndexOf("Perst", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void ApplyCncPreInstalledPartsToWeapon(ItemData weapon, ItemAttr_RangedWeapon rw, bool isFinalCraft)
        {
            if (weapon == null || rw == null) return;
            var im = ItemManager.instance;
            if (im == null) return;

            try { ItemManager.EnsureRangedWeaponProperties(weapon); } catch { }
            if (weapon.properties == null || weapon.properties.Length < 14)
            {
                var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(14);
                if (weapon.properties != null)
                {
                    for (int i = 0; i < weapon.properties.Length; i++) arr[i] = weapon.properties[i];
                }
                weapon.properties = arr;
            }

            for (int s = 0; s < 5; s++)
            {
                int pid = _cncSelectedParts[s];
                if (pid < 0 || !IsCncSlotModifiable(rw, s)) continue;
                var pAttr = im.FindItemAttrById(pid);
                if (pAttr == null) continue;

                var gp = pAttr.TryCast<ItemAttr_GunPart>();
                float maxShots = (gp != null && gp.firingDurability > 1f) ? gp.firingDurability : 1800f;

                if (s == 0)
                {
                    weapon.properties[8] = pid;
                    weapon.properties[9] = maxShots;
                }
                else if (s == 1)
                {
                    weapon.properties[10] = pid;
                    weapon.properties[11] = maxShots;
                }
                else if (s == 2)
                {
                    weapon.properties[12] = pid;
                    weapon.properties[13] = maxShots;
                }
                else if (s == 4)
                {
                    try
                    {
                        weapon.SetProperty("za_ub_id", pid.ToString(CultureInfo.InvariantCulture));
                        weapon.SetProperty("za_ub_shots", maxShots.ToString("0.###", CultureInfo.InvariantCulture));
                        weapon.SetProperty("za_ub_dur", "");
                        weapon.SetProperty("za_ub_paint", "");
                        weapon.SetProperty("za_ub_light", IsDefaultUnderbarrelLightOn(gp) ? "1" : "0");
                    }
                    catch { }
                }
                else if (s == 3 && isFinalCraft)
                {
                    var pData = im.GetRandomDataByAttr(pAttr, false, false);
                    if (pData != null)
                    {
                        // CRITICAL: ChangeGunPart signature is (newPart, slotType, weaponData)
                        try { ItemAttr_RangedWeapon.ChangeGunPart(pData, GunPartType.ShellCollector, weapon); } catch { }
                    }
                }
            }
        }

        private static void AppendPctDelta(List<(string text, bool isGood)> lines, string label, float mul, bool higherIsGood)
        {
            if (mul <= 0.001f || Mathf.Abs(mul - 1f) < 0.005f) return;
            float pct = (mul - 1f) * 100f;
            bool isGood = higherIsGood ? (pct > 0f) : (pct < 0f);
            string sign = pct >= 0f ? "+" : "";
            lines.Add(($"{label}：{sign}{pct:F0}%", isGood));
        }

        private static RecipeData FindArsenalPartRecipe(ItemAttr attr)
        {
            if (attr == null || attr.recipeDataAry == null) return null;
            RecipeData fallback = null;
            for (int k = 0; k < attr.recipeDataAry.Length; k++)
            {
                var cand = attr.recipeDataAry[k];
                if (cand == null || cand.recipeItems == null || cand.recipeItems.Count == 0) continue;
                if (cand.craftPlatform == IndustryCatalog.PLATFORM_ARSENAL_CNC) return cand;
                if (fallback == null) fallback = cand;
            }
            return fallback;
        }

        private static void CollectCompatibleSlotItems(ItemAttr_RangedWeapon rw, int slot, List<ItemAttr> outList)
        {
            outList.Clear();
            if (rw == null || slot < 0 || slot > 4) return;
            var im = ItemManager.instance;
            if (im == null) return;

            if (slot == 3) // ShellCollector candidates are ItemAttr_Backpack with isShellCollector == true
            {
                if (_cncAllShellCollectorsCache.Count == 0)
                {
                    try
                    {
                        if (im.itemTypeAttrDic != null && im.itemTypeAttrDic.ContainsKey(ItemType.Backpack))
                        {
                            var list = im.itemTypeAttrDic[ItemType.Backpack];
                            if (list != null)
                            {
                                for (int i = 0; i < list.Count; i++)
                                {
                                    var bp = list[i]?.TryCast<ItemAttr_Backpack>();
                                    if (bp != null && bp.isShellCollector && bp.itemId >= 0)
                                        _cncAllShellCollectorsCache.Add(bp);
                                }
                            }
                        }
                    }
                    catch { }
                }
                for (int i = 0; i < _cncAllShellCollectorsCache.Count; i++)
                    outList.Add(_cncAllShellCollectorsCache[i]);
                return;
            }

            if (_cncAllGunPartsCache.Count == 0)
            {
                try
                {
                    if (im.itemTypeAttrDic != null && im.itemTypeAttrDic.ContainsKey(ItemType.GunPart))
                    {
                        var list = im.itemTypeAttrDic[ItemType.GunPart];
                        if (list != null)
                        {
                            for (int i = 0; i < list.Count; i++)
                            {
                                var gp = list[i]?.TryCast<ItemAttr_GunPart>();
                                if (gp != null && gp.itemId >= 0)
                                    _cncAllGunPartsCache.Add(gp);
                            }
                        }
                    }
                }
                catch { }
            }

            for (int i = 0; i < _cncAllGunPartsCache.Count; i++)
            {
                var gp = _cncAllGunPartsCache[i];
                if ((int)gp.gunPartType != slot) continue;
                bool compat = false;
                try { compat = gp.IsAmmoCompatible(rw); } catch { }
                if (compat) outList.Add(gp);
            }
        }

        private static void EnsureCncWeaponPreview(ItemAttr baseAttr, ItemAttr_RangedWeapon rw)
        {
            if (baseAttr == null)
            {
                _cncPreviewWeaponData = null;
                _cncPreviewSprite = null;
                _cncPreviewKey = "";
                return;
            }

            string key = $"{baseAttr.itemId}:{_cncSelectedParts[0]}:{_cncSelectedParts[1]}:{_cncSelectedParts[2]}:{_cncSelectedParts[3]}:{_cncSelectedParts[4]}";
            if (_cncPreviewKey == key && _cncPreviewWeaponData != null)
                return;

            _cncPreviewKey = key;
            var im = ItemManager.instance;
            if (im == null) return;

            ItemData data = null;
            try
            {
                data = im.GetRandomDataByAttr(baseAttr, false, false);
                if (data != null && rw != null)
                    ApplyCncPreInstalledPartsToWeapon(data, rw, isFinalCraft: false);
            }
            catch { }

            _cncPreviewWeaponData = data;
            Sprite sp = null;
            if (data != null && rw != null)
            {
                try { sp = im.GetGeneratedGunSprite(data, false, false, null, null); } catch { sp = null; }
            }
            if (sp == null) sp = GetCncItemSpriteSafe(baseAttr);
            _cncPreviewSprite = sp;
        }

        private static void BuildCombinedCncBom(ItemAttr baseAttr, RecipeData baseRecipe, HumanCharacterController player, bool isGun,
            out int installedPartCount, out bool hasNonCraftableMissingPart)
        {
            _cncBomListScratch.Clear();
            installedPartCount = 0;
            hasNonCraftableMissingPart = false;

            void AddBom(int id, int count)
            {
                if (id < 0 || count <= 0) return;
                for (int i = 0; i < _cncBomListScratch.Count; i++)
                {
                    if (_cncBomListScratch[i].itemId == id)
                    {
                        _cncBomListScratch[i] = (id, _cncBomListScratch[i].need + count);
                        return;
                    }
                }
                _cncBomListScratch.Add((id, count));
            }

            if (baseRecipe?.recipeItems != null)
            {
                for (int i = 0; i < baseRecipe.recipeItems.Count; i++)
                {
                    var ri = baseRecipe.recipeItems[i];
                    AddBom(ri.itemId, Mathf.RoundToInt(Mathf.Max(1f, ri.itemNumber)));
                }
            }

            if (!isGun) return;
            var im = ItemManager.instance;
            var rw = baseAttr?.TryCast<ItemAttr_RangedWeapon>();
            if (im == null || rw == null) return;

            for (int s = 0; s < 5; s++)
            {
                int pid = _cncSelectedParts[s];
                if (pid < 0 || !IsCncSlotModifiable(rw, s))
                    continue;
                installedPartCount++;

                int stock = player != null ? CountAvailableEverywhere(player, pid) : 0;
                if (stock >= 1)
                {
                    AddBom(pid, 1);
                    continue;
                }

                var pAttr = im.FindItemAttrById(pid);
                var pRec = FindArsenalPartRecipe(pAttr);
                if (pRec?.recipeItems != null && pRec.recipeItems.Count > 0)
                {
                    for (int k = 0; k < pRec.recipeItems.Count; k++)
                    {
                        var pri = pRec.recipeItems[k];
                        AddBom(pri.itemId, Mathf.RoundToInt(Mathf.Max(1f, pri.itemNumber)));
                    }
                }
                else
                {
                    AddBom(pid, 1);
                    hasNonCraftableMissingPart = true;
                }
            }
        }

        private static bool CanCraftCombinedCnc(HumanCharacterController player, List<(int itemId, int need)> bom)
        {
            if (player == null || bom == null) return false;
            if (ZedIndustryDevBridge.IsDevFreeBuildEnabled()) return true;
            for (int i = 0; i < bom.Count; i++)
            {
                if (CountAvailableEverywhere(player, bom[i].itemId) < bom[i].need)
                    return false;
            }
            return true;
        }

        private static void DrawArsenalCncModal(TerrainObject obj, IndustryMachineDef def)
        {
            float pw = Mathf.Min(1160f, Screen.width - 28f);
            float ph = Mathf.Min(680f, Screen.height - 28f);
            Rect r = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);

            string cncTitle = IndustryL10n.Pick(def.NameZh, def.NameEn);
            DrawPanelFrame(r, $"{IndustryL10n.L("废土重工", "ZedIndustry")} · {cncTitle} (ID {def.AttrId})",
                out Rect c, out bool close, null, showLangBtn: true);
            if (close)
            {
                Close();
                return;
            }

            var ids = IndustryCrossoverBridge.GetArsenalCncItemIds();
            var im = ItemManager.instance;
            _cncEntriesScratch.Clear();
            int totalCncCount = 0;
            for (int i = 0; i < ids.Count && im != null; i++)
            {
                var attr = im.FindItemAttrById(ids[i]);
                if (attr == null || attr.recipeDataAry == null) continue;
                RecipeData found = null;
                for (int k = 0; k < attr.recipeDataAry.Length; k++)
                {
                    var cand = attr.recipeDataAry[k];
                    if (cand != null && cand.craftPlatform == IndustryCatalog.PLATFORM_ARSENAL_CNC)
                    {
                        found = cand;
                        break;
                    }
                }
                if (found != null)
                {
                    totalCncCount++;
                    if (MatchesCncFilter(attr))
                        _cncEntriesScratch.Add((attr, found));
                }
            }

            GUI.Label(new Rect(c.x, c.y, c.width - 144f, 24f),
                IndustryL10n.L($"军工精密枪械数控工坊 · 组装预装产线 (总计 {totalCncCount} 项，匹配 {_cncEntriesScratch.Count} 项)",
                    $"Arsenal Precision CNC Workbench · Assembly Line ({_cncEntriesScratch.Count}/{totalCncCount})"), _stTitle);
            if (GUI.Button(new Rect(c.x + c.width - 138f, c.y - 1f, 138f, 26f),
                IndustryL10n.L("无损打包拆收", "Lossless Pack-Up"), _stBtn))
            {
                ArmClickBlock();
                IndustryMachineRuntime.LosslessPackUpMachine(obj);
                return;
            }

            // Compact Top Filter Bar: Category Tabs (left) + Search (right)
            float tabY = c.y + 30f;
            (string key, string cn, string en)[] cats =
            {
                ("all", "全部", "All"),
                ("weapon", "枪械", "Weapons"),
                ("part", "配件", "Parts"),
                ("mag", "弹匣", "Mags"),
                ("other", "其他", "Other"),
            };
            float tabsTotalW = Mathf.Min(490f, c.width * 0.45f);
            float tGap = 4f;
            float tW = (tabsTotalW - tGap * (cats.Length - 1)) / cats.Length;
            for (int i = 0; i < cats.Length; i++)
            {
                bool sel = _cncCategory == cats[i].key;
                if (GUI.Button(new Rect(c.x + i * (tW + tGap), tabY, tW, 26f),
                    IndustryL10n.L(cats[i].cn, cats[i].en), sel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock();
                    _cncCategory = cats[i].key;
                    _cncOffset = 0;
                }
            }

            float sx = c.x + tabsTotalW + 12f;
            GUI.Label(new Rect(sx, tabY + 2f, 46f, 22f), IndustryL10n.L("筛选：", "Find:"), _stLabelSingle);
            float searchBoxW = Mathf.Max(140f, c.width - tabsTotalW - 126f);
            string nextSearch = GUI.TextField(new Rect(sx + 46f, tabY, searchBoxW, 26f), _cncSearch ?? "", _stSearchField);
            if (!string.IsNullOrEmpty(_cncSearch) || !string.IsNullOrEmpty(nextSearch))
            {
                if (!string.Equals(nextSearch, _cncSearch, StringComparison.Ordinal))
                {
                    _cncSearch = nextSearch;
                    _cncOffset = 0;
                }
            }
            if (GUI.Button(new Rect(sx + 52f + searchBoxW, tabY, 62f, 26f), IndustryL10n.L("清空", "Clear"), _stBtn))
            {
                ArmClickBlock();
                _cncSearch = "";
                _cncOffset = 0;
                try { GUIUtility.keyboardControl = 0; } catch { }
            }

            float mainY = tabY + 34f;
            float mainH = c.y + c.height - mainY;
            float leftW = Mathf.Clamp(c.width * 0.25f, 240f, 290f);
            float rightW = Mathf.Clamp(c.width * 0.30f, 300f, 350f);
            float midX = c.x + leftW + 10f;
            float midW = Mathf.Max(300f, c.width - leftW - rightW - 20f);
            float rightX = midX + midW + 10f;

            // Ensure selected item
            ItemAttr selAttr = null;
            RecipeData selRecipe = null;
            for (int i = 0; i < _cncEntriesScratch.Count; i++)
            {
                if (_cncEntriesScratch[i].attr.itemId == _cncSelectedItemId)
                {
                    selAttr = _cncEntriesScratch[i].attr;
                    selRecipe = _cncEntriesScratch[i].recipe;
                    break;
                }
            }
            if (selAttr == null && _cncEntriesScratch.Count > 0)
            {
                for (int i = 0; i < _cncEntriesScratch.Count; i++)
                {
                    if (_cncEntriesScratch[i].attr.TryCast<ItemAttr_RangedWeapon>() != null)
                    {
                        selAttr = _cncEntriesScratch[i].attr;
                        selRecipe = _cncEntriesScratch[i].recipe;
                        break;
                    }
                }
                if (selAttr == null)
                {
                    selAttr = _cncEntriesScratch[0].attr;
                    selRecipe = _cncEntriesScratch[0].recipe;
                }
                if (_cncSelectedItemId != selAttr.itemId)
                {
                    _cncSelectedItemId = selAttr.itemId;
                    _cncActivePartSlot = -1;
                    _cncPartListOffset = 0;
                    for (int s = 0; s < 5; s++) _cncSelectedParts[s] = -1;
                    _cncPreviewKey = "";
                }
            }

            var player = GameController.instance?.playerCharacter;

            // =========================================================
            // 1. LEFT COLUMN: Blueprint Catalog
            // =========================================================
            Rect leftRect = new Rect(c.x, mainY, leftW, mainH);
            GUI.Box(leftRect, GUIContent.none, _stBorder);
            GUI.Box(new Rect(leftRect.x + 1f, leftRect.y + 1f, leftRect.width - 2f, leftRect.height - 2f), GUIContent.none, _stPanel);

            float listPad = 6f;
            float listInnerW = leftW - listPad * 2f;
            float listInnerH = mainH - 36f;
            Rect catalogRect = new Rect(c.x + listPad, mainY + 6f, listInnerW, listInnerH);
            const float rowH = 44f;
            const float rowStride = 47f;
            int visible = Mathf.Max(1, (int)(listInnerH / rowStride));
            int maxOff = Math.Max(0, _cncEntriesScratch.Count - visible);
            HandleManualScroll(leftRect, ref _cncOffset, maxOff, 1);

            if (_cncEntriesScratch.Count == 0)
            {
                GUI.Label(new Rect(c.x + 12f, mainY + 20f, leftW - 24f, 40f),
                    IndustryL10n.L("没有匹配当前条件的军工蓝图。", "No matching CNC blueprints."), _stMuted);
            }
            else
            {
                float cardW = _cncEntriesScratch.Count > visible ? (listInnerW - 12f) : listInnerW;
                int endIdx = Math.Min(_cncEntriesScratch.Count, _cncOffset + visible);
                float ry = mainY + 6f;
                for (int i = _cncOffset; i < endIdx; i++)
                {
                    var attr = _cncEntriesScratch[i].attr;
                    var rec = _cncEntriesScratch[i].recipe;
                    bool isSel = selAttr != null && attr.itemId == selAttr.itemId;
                    Rect rowRect = new Rect(c.x + listPad, ry, cardW, rowH);

                    if (Event.current != null && rowRect.Contains(Event.current.mousePosition))
                    {
                        _hoverCncAttr = attr;
                        _hoverCncRecipe = rec;
                    }

                    if (GUI.Button(rowRect, "", isSel ? _stBtnPrimary : _stBtn))
                    {
                        ArmClickBlock();
                        if (_cncSelectedItemId != attr.itemId)
                        {
                            _cncSelectedItemId = attr.itemId;
                            _cncActivePartSlot = -1;
                            _cncPartListOffset = 0;
                            for (int s = 0; s < 5; s++) _cncSelectedParts[s] = -1;
                            _cncPreviewKey = "";
                            selAttr = attr;
                            selRecipe = rec;
                        }
                    }

                    DrawAspectIcon(new Rect(rowRect.x + 4f, rowRect.y + 4f, 48f, 36f), GetCncItemSpriteSafe(attr));
                    string nm = !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : attr.itemName;
                    bool ready = CanCraftCncRecipe(player, rec);
                    float txW = Mathf.Max(70f, cardW - 104f);
                    GUI.Label(new Rect(rowRect.x + 56f, rowRect.y + 4f, txW, 20f), nm, isSel ? _stCardTextSel : _stLabelSingle);
                    string shortInfo = BuildCncShortStats(attr);
                    GUI.Label(new Rect(rowRect.x + 56f, rowRect.y + 24f, txW, 18f),
                        string.IsNullOrEmpty(shortInfo) ? "" : shortInfo, isSel ? _stCardTextSel : _stMutedSingle);
                    GUI.Label(new Rect(rowRect.x + cardW - 44f, rowRect.y + 10f, 40f, 22f),
                        ready ? IndustryL10n.L("[齐]", "[OK]") : IndustryL10n.L("[缺]", "[No]"),
                        isSel ? (ready ? _stBadgeOkSel : _stBadgeMissSel) : (ready ? _stBadgeOk : _stWarnSingle));

                    ry += rowStride;
                }
                DrawVerticalScrollBar(catalogRect, _cncOffset, visible, _cncEntriesScratch.Count);

                float py = mainY + mainH - 28f;
                if (GUI.Button(new Rect(c.x + 6f, py, 64f, 22f), IndustryL10n.L("上一页", "Prev"), _stBtn))
                {
                    ArmClickBlock();
                    _cncOffset = Math.Max(0, _cncOffset - visible);
                }
                GUI.Label(new Rect(c.x + 74f, py, leftW - 148f, 22f),
                    $"{(_cncOffset + 1)}-{endIdx} / {_cncEntriesScratch.Count}", _stMutedSingle);
                if (GUI.Button(new Rect(c.x + leftW - 70f, py, 64f, 22f), IndustryL10n.L("下一页", "Next"), _stBtn))
                {
                    ArmClickBlock();
                    _cncOffset = Math.Min(maxOff, _cncOffset + visible);
                }
            }

            if (selAttr == null || selRecipe == null) return;

            var selRw = selAttr.TryCast<ItemAttr_RangedWeapon>();
            bool isGun = selRw != null;

            // =========================================================
            // 2. CENTER COLUMN: Physical Weapon Showcase, Mod Slots & Stats
            // =========================================================
            float stageH = isGun ? 276f : 230f;
            Rect stageRect = new Rect(midX, mainY, midW, stageH);
            GUI.Box(stageRect, GUIContent.none, _stBorder);
            GUI.Box(new Rect(stageRect.x + 1f, stageRect.y + 1f, stageRect.width - 2f, stageRect.height - 2f), GUIContent.none, _stPanel);

            string selName = !string.IsNullOrEmpty(selAttr.ItemName) ? selAttr.ItemName : selAttr.itemName;
            GUI.Label(new Rect(midX + 12f, mainY + 8f, midW - 24f, 24f),
                isGun ? IndustryL10n.L($"{selName} · 武器实物拼装预览台", $"{selName} · Weapon Assembly Stage") : selName,
                _stTitle);

            if (isGun)
            {
                EnsureCncWeaponPreview(selAttr, selRw);

                // Slot boxes layout matching vanilla + ZedArsenal 2+3 Weapon Modify Panel:
                // Top row (2): [Aimer(1)] [Barrel(0)]
                // Middle: Large assembled gun sprite
                // Bottom row (3): [ShellCollector(3)] [Gunstock(2)] [Underbarrel(4)]
                float topSlotW = Mathf.Clamp((midW - 44f) * 0.42f, 128f, 185f);
                float botSlotW = Mathf.Floor((midW - 36f - 12f) / 3f);
                float slotH = 56f;
                float topLeftX = midX + 20f;
                float topRightX = midX + midW - 20f - topSlotW;
                float botStartX = midX + 18f;
                float topSlotY = mainY + 38f;
                float botSlotY = mainY + stageH - slotH - 10f;

                void DrawGunModSlotBox(float sxBox, float syBox, float sBoxW, int slotIdx)
                {
                    bool modAllowed = IsCncSlotModifiable(selRw, slotIdx);
                    bool active = _cncActivePartSlot == slotIdx;
                    int pid = modAllowed ? _cncSelectedParts[slotIdx] : -1;
                    var pAttr = pid >= 0 && im != null ? im.FindItemAttrById(pid) : null;

                    Rect bRect = new Rect(sxBox, syBox, sBoxW, slotH);
                    if (pAttr != null && Event.current != null && bRect.Contains(Event.current.mousePosition))
                        _hoverCncPartAttr = pAttr;

                    if (!modAllowed)
                    {
                        GUI.Box(bRect, GUIContent.none, _stCard);
                        GUI.Label(new Rect(bRect.x + 6f, bRect.y + 6f, sBoxW - 12f, 18f),
                            GetGunPartSlotLabel(slotIdx), _stMutedSingle);
                        GUI.Label(new Rect(bRect.x + 6f, bRect.y + 28f, sBoxW - 12f, 20f),
                            IndustryL10n.L("不可改装", "Locked"), _stMutedSingle);
                        return;
                    }

                    if (GUI.Button(bRect, "", active ? _stBtnPrimary : (pAttr != null ? _stCard : _stBtn)))
                    {
                        ArmClickBlock();
                        _cncActivePartSlot = active ? -1 : slotIdx;
                        _cncPartListOffset = 0;
                    }

                    GUI.Label(new Rect(bRect.x + 6f, bRect.y + 3f, sBoxW - 12f, 18f),
                        GetGunPartSlotLabel(slotIdx), active ? _stCardTextSel : _stTipGold);
                    if (pAttr != null)
                    {
                        DrawCompactIcon(new Rect(bRect.x + 6f, bRect.y + 22f, 34f, 28f), GetCncItemSpriteSafe(pAttr));
                        string pn = !string.IsNullOrEmpty(pAttr.ItemName) ? pAttr.ItemName : pAttr.itemName;
                        GUI.Label(new Rect(bRect.x + 44f, bRect.y + 24f, sBoxW - 50f, 22f),
                            pn, active ? _stCardTextSel : _stGoodSingle);
                    }
                    else
                    {
                        GUI.Label(new Rect(bRect.x + 6f, bRect.y + 25f, sBoxW - 12f, 22f),
                            IndustryL10n.L("+ 点击预装", "+ Pre-install"), active ? _stCardTextSel : _stMutedSingle);
                    }
                }

                DrawGunModSlotBox(topLeftX, topSlotY, topSlotW, 1);  // Aimer
                DrawGunModSlotBox(topRightX, topSlotY, topSlotW, 0); // Barrel

                Rect weaponStage = new Rect(midX + 18f, topSlotY + slotH + 6f, midW - 36f, botSlotY - (topSlotY + slotH) - 12f);
                GUI.Box(weaponStage, GUIContent.none, _stBarBg);
                DrawCompactIcon(weaponStage, _cncPreviewSprite ?? GetCncItemSpriteSafe(selAttr), drawBg: false);

                DrawGunModSlotBox(botStartX, botSlotY, botSlotW, 3);                    // ShellCollector
                DrawGunModSlotBox(botStartX + botSlotW + 6f, botSlotY, botSlotW, 2);    // Gunstock
                DrawGunModSlotBox(botStartX + (botSlotW + 6f) * 2f, botSlotY, botSlotW, 4); // Underbarrel

                // Stats Comparison Table (Bottom of Center Column)
                float statsY = mainY + stageH + 8f;
                float statsH = mainH - stageH - 8f;
                Rect statsRect = new Rect(midX, statsY, midW, statsH);
                GUI.Box(statsRect, GUIContent.none, _stBorder);
                GUI.Box(new Rect(statsRect.x + 1f, statsRect.y + 1f, statsRect.width - 2f, statsRect.height - 2f), GUIContent.none, _stPanel);

                float dmgMul = 1f, intMul = 1f, spdMul = 1f, accMul = 1f, recMul = 1f, noiseMul = 1f, sightRMul = 1f, sightAMul = 1f;
                float scopeZoom = 0f;
                bool hasLaser = false, hasThermal = false, hasNight = false;
                if (_cncPreviewWeaponData != null)
                {
                    try
                    {
                        var agg = ItemAttr_GunPart.Aggregate(_cncPreviewWeaponData);
                        if (!object.Equals(agg, null))
                        {
                            if (agg.damageFloat > 0.01f) dmgMul = agg.damageFloat;
                            if (agg.fireIntervalFloat > 0.01f) intMul = agg.fireIntervalFloat;
                            if (agg.speedFloat > 0.01f) spdMul = agg.speedFloat;
                            if (agg.accuracyFloat > 0.01f) accMul = agg.accuracyFloat;
                            if (agg.recoilIntensityFloat > 0.01f) recMul = agg.recoilIntensityFloat;
                            if (agg.noiseFloat > 0.01f) noiseMul = agg.noiseFloat;
                            if (agg.sightRangeFloat > 0.01f) sightRMul = agg.sightRangeFloat;
                            if (agg.sightAngleFloat > 0.01f) sightAMul = agg.sightAngleFloat;
                            if (agg.sniperScopeEffect && agg.sniperScopeMagnification > 0.1f) scopeZoom = agg.sniperScopeMagnification;
                            hasLaser = agg.laserEffect;
                            hasThermal = agg.thermalVision;
                            hasNight = agg.nightVisionEffect;
                        }
                    }
                    catch { }
                }

                GUI.Label(new Rect(midX + 12f, statsY + 8f, midW - 24f, 22f),
                    IndustryL10n.L("实时枪械性能面板（含预装配件加成）", "Live Weapon Attributes (With Pre-Installed Parts)"), _stTipGold);

                float colW = (midW - 36f) * 0.5f;
                float c1X = midX + 12f;
                float c2X = c1X + colW + 12f;
                float sy = statsY + 34f;
                const float sRowH = 27f;

                void DrawStatRow(float rx, float ryRow, string lbl, string val, float deltaFactor, bool higherGood)
                {
                    GUI.Box(new Rect(rx, ryRow, colW, 24f), GUIContent.none, _stCard);
                    GUI.Label(new Rect(rx + 8f, ryRow + 2f, colW * 0.48f, 20f), lbl, _stMutedSingle);
                    GUIStyle vSt = _stLabelSingle;
                    if (Mathf.Abs(deltaFactor - 1f) > 0.005f)
                        vSt = (higherGood ? (deltaFactor > 1f) : (deltaFactor < 1f)) ? _stGoodSingle : _stWarnSingle;
                    GUI.Label(new Rect(rx + colW * 0.48f, ryRow + 2f, colW * 0.52f - 8f, 20f), val, vSt);
                }

                float effDmg = selRw.damage * dmgMul;
                string dmgVal = selRw.bulletNumber > 1 ? $"{effDmg:F0} x {selRw.bulletNumber}" : $"{effDmg:F0}";
                float effInt = Mathf.Max(0.01f, selRw.fireInterval * intMul);
                int rpm = Mathf.RoundToInt(60f / effInt);
                float effSpd = selRw.bulletSpeed * spdMul;
                float effAcc = selRw.fireAngle * accMul;
                float effRec = selRw.recoilIntensity * recMul;
                float effNoise = selRw.noiseRange * noiseMul;
                string ammoName = selRw.ammoId >= 0 ? IndustryWorldGen.GetItemDisplayName(selRw.ammoId) : IndustryL10n.L("特种供能", "Special");

                DrawStatRow(c1X, sy + 0f * sRowH, IndustryL10n.L("伤害", "Damage"), dmgVal, dmgMul, true);
                DrawStatRow(c1X, sy + 1f * sRowH, IndustryL10n.L("理论射速", "Rate (RPM)"), $"{rpm} /m", intMul, false);
                DrawStatRow(c1X, sy + 2f * sRowH, IndustryL10n.L("出膛速度", "Velocity"), $"{effSpd:F0}", spdMul, true);
                DrawStatRow(c1X, sy + 3f * sRowH, IndustryL10n.L("偏移度", "Spread"), $"{effAcc:F2}", accMul, false);
                DrawStatRow(c1X, sy + 4f * sRowH, IndustryL10n.L("后坐力", "Recoil"), $"{effRec:F2}", recMul, false);

                DrawStatRow(c2X, sy + 0f * sRowH, IndustryL10n.L("噪音", "Noise"), $"{effNoise:F0}", noiseMul, false);
                DrawStatRow(c2X, sy + 1f * sRowH, IndustryL10n.L("视野距离", "Sight Rng"), $"{sightRMul * 100f:F0}%", sightRMul, true);
                DrawStatRow(c2X, sy + 2f * sRowH, IndustryL10n.L("视场宽度", "FOV Width"), $"{sightAMul * 100f:F0}%", sightAMul, true);
                DrawStatRow(c2X, sy + 3f * sRowH, IndustryL10n.L("弹容/口径", "Mag/Ammo"), $"{selRw.magazineSize} · {ammoName}", 1f, true);
                DrawStatRow(c2X, sy + 4f * sRowH, IndustryL10n.L("射程/换弹", "Rng/Rld"), $"{selRw.fireRange:F0}m / {selRw.reloadTime:F1}s", 1f, true);

                float featY = sy + 5f * sRowH + 4f;
                if (featY + 20f <= statsY + statsH)
                {
                    var fSb = new StringBuilder(64);
                    if (scopeZoom > 0.1f) fSb.Append(IndustryL10n.L($"[狙击镜 {scopeZoom:F1}x] ", $"[Scope {scopeZoom:F1}x] "));
                    if (hasLaser) fSb.Append(IndustryL10n.L("[激光辅助] ", "[Laser] "));
                    if (hasThermal) fSb.Append(IndustryL10n.L("[热成像] ", "[Thermal] "));
                    if (hasNight) fSb.Append(IndustryL10n.L("[夜视增强] ", "[NVG] "));
                    GUI.Label(new Rect(c1X, featY, midW - 24f, 20f),
                        fSb.Length > 0 ? fSb.ToString() : IndustryL10n.L("提示：点击上方五个战术槽位框（含下挂导轨握把）可实时搭配配件", "Tip: Click any of the 5 mod slots above (incl. Underbarrel) to pre-install parts"),
                        fSb.Length > 0 ? _stGoodSingle : _stMutedSingle);
                }
            }
            else
            {
                // Non-weapon preview showcase
                Rect bigIconBox = new Rect(midX + (midW - 220f) * 0.5f, mainY + 46f, 220f, 150f);
                DrawCompactIcon(bigIconBox, GetCncItemSpriteSafe(selAttr), drawBg: true);

                float detY = mainY + stageH + 8f;
                float detH = mainH - stageH - 8f;
                Rect detRect = new Rect(midX, detY, midW, detH);
                GUI.Box(detRect, GUIContent.none, _stBorder);
                GUI.Box(new Rect(detRect.x + 1f, detRect.y + 1f, detRect.width - 2f, detRect.height - 2f), GUIContent.none, _stPanel);
                BuildCncDetailLines(selAttr, _cncDetailLinesScratch);
                float dy = detY + 12f;
                GUI.Label(new Rect(midX + 14f, dy, midW - 28f, 22f),
                    IndustryL10n.L("物品性能与规格", "Item Specifications"), _stTipGold);
                dy += 26f;
                for (int i = 0; i < _cncDetailLinesScratch.Count; i++)
                {
                    var dl = _cncDetailLinesScratch[i];
                    GUI.Label(new Rect(midX + 14f, dy, midW - 28f, 24f), dl.text, dl.isGood ? _stGood : _stLabel);
                    dy += 26f;
                }
            }

            // =========================================================
            // 3. RIGHT COLUMN: Part Selector / Info (Top) + Combined BOM & Craft (Bottom)
            // =========================================================
            float rTopH = isGun ? Mathf.Floor(mainH * 0.50f) - 4f : Mathf.Floor(mainH * 0.40f) - 4f;
            float rBotY = mainY + rTopH + 8f;
            float rBotH = mainH - rTopH - 8f;

            Rect rTopRect = new Rect(rightX, mainY, rightW, rTopH);
            GUI.Box(rTopRect, GUIContent.none, _stBorder);
            GUI.Box(new Rect(rTopRect.x + 1f, rTopRect.y + 1f, rTopRect.width - 2f, rTopRect.height - 2f), GUIContent.none, _stPanel);

            if (isGun && _cncActivePartSlot >= 0 && _cncActivePartSlot < 5)
            {
                string slotTitle = GetGunPartSlotLabel(_cncActivePartSlot);
                GUI.Label(new Rect(rightX + 10f, mainY + 8f, rightW - 96f, 22f),
                    IndustryL10n.L($"选装 · {slotTitle}", $"Install · {slotTitle}"), _stTipGold);
                if (GUI.Button(new Rect(rightX + rightW - 84f, mainY + 6f, 74f, 24f),
                    IndustryL10n.L("返回说明", "Back"), _stBtn))
                {
                    ArmClickBlock();
                    _cncActivePartSlot = -1;
                }

                // Clear slot button
                bool noneSel = _cncSelectedParts[_cncActivePartSlot] < 0;
                if (GUI.Button(new Rect(rightX + 8f, mainY + 34f, rightW - 16f, 26f),
                    IndustryL10n.L("无配件（卸下该槽位预装）", "No Part (Clear Slot)"), noneSel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock();
                    _cncSelectedParts[_cncActivePartSlot] = -1;
                    _cncPreviewKey = "";
                }

                CollectCompatibleSlotItems(selRw, _cncActivePartSlot, _cncPartsPoolScratch);
                float pListY = mainY + 66f;
                float pListH = rTopH - 72f;
                Rect pListArea = new Rect(rightX + 8f, pListY, rightW - 16f, pListH);
                const float pStride = 36f;
                int pVisible = Math.Max(1, (int)(pListH / pStride));
                int pMaxOff = Math.Max(0, _cncPartsPoolScratch.Count - pVisible);
                HandleManualScroll(pListArea, ref _cncPartListOffset, pMaxOff, 1);

                if (_cncPartsPoolScratch.Count == 0)
                {
                    GUI.Label(new Rect(rightX + 12f, pListY + 12f, rightW - 24f, 30f),
                        IndustryL10n.L("该枪械此部位无兼容配件。", "No compatible parts for this slot."), _stMuted);
                }
                else
                {
                    float pCardW = _cncPartsPoolScratch.Count > pVisible ? (rightW - 28f) : (rightW - 16f);
                    int pEnd = Math.Min(_cncPartsPoolScratch.Count, _cncPartListOffset + pVisible);
                    float py = pListY;
                    for (int i = _cncPartListOffset; i < pEnd; i++)
                    {
                        var partAttr = _cncPartsPoolScratch[i];
                        bool selPart = _cncSelectedParts[_cncActivePartSlot] == partAttr.itemId;
                        Rect pr = new Rect(rightX + 8f, py, pCardW, 33f);
                        if (Event.current != null && pr.Contains(Event.current.mousePosition))
                            _hoverCncPartAttr = partAttr;

                        if (GUI.Button(pr, "", selPart ? _stBtnPrimary : _stBtn))
                        {
                            ArmClickBlock();
                            _cncSelectedParts[_cncActivePartSlot] = partAttr.itemId;
                            _cncPreviewKey = "";
                        }

                        DrawCompactIcon(new Rect(pr.x + 4f, pr.y + 3f, 30f, 26f), GetCncItemSpriteSafe(partAttr));
                        string gpNm = !string.IsNullOrEmpty(partAttr.ItemName) ? partAttr.ItemName : partAttr.itemName;
                        int stock = player != null ? CountAvailableEverywhere(player, partAttr.itemId) : 0;
                        bool canAutoBuild = stock <= 0 && FindArsenalPartRecipe(partAttr) != null;
                        string badgeTxt = stock > 0
                            ? IndustryL10n.L($"[现货x{stock}]", $"[x{stock}]")
                            : (canAutoBuild ? IndustryL10n.L("[并单造]", "[Craft]") : IndustryL10n.L("[缺现货]", "[Need]"));

                        GUI.Label(new Rect(pr.x + 38f, pr.y + 5f, Mathf.Max(60f, pCardW - 106f), 22f),
                            gpNm, selPart ? _stCardTextSel : _stLabelSingle);
                        GUIStyle bSt = selPart
                            ? (stock > 0 || canAutoBuild ? _stBadgeOkSel : _stBadgeMissSel)
                            : (stock > 0 ? _stBadgeOk : (canAutoBuild ? _stTipGold : _stWarnSingle));
                        GUI.Label(new Rect(pr.x + pCardW - 64f, pr.y + 5f, 60f, 22f), badgeTxt, bSt);
                        py += pStride;
                    }
                    if (_cncPartsPoolScratch.Count > pVisible)
                        DrawVerticalScrollBar(pListArea, _cncPartListOffset, pVisible, _cncPartsPoolScratch.Count);
                }
            }
            else
            {
                GUI.Label(new Rect(rightX + 10f, mainY + 8f, rightW - 20f, 22f),
                    IndustryL10n.L("装备档案与加工说明", "Briefing & Description"), _stTipGold);
                string desc = StripRichTags(GetItemDescSafe(selAttr.itemId));
                if (string.IsNullOrEmpty(desc))
                    desc = IndustryL10n.L("军工数控精密成型装备，品质可靠，材料齐备即可一键加工出货。", "Precision CNC machined gear.");
                GUI.Label(new Rect(rightX + 10f, mainY + 34f, rightW - 20f, rTopH - 70f), desc, _stDesc);
                if (isGun)
                {
                    GUI.Label(new Rect(rightX + 10f, mainY + rTopH - 36f, rightW - 20f, 30f),
                        IndustryL10n.L("提示：点击中间武器五个槽位（含下挂导轨握把）可预装配件并连带精造！", "Tip: Click any of the 5 gun slots (incl. Underbarrel) to pre-install & craft together!"),
                        _stGood);
                }
            }

            // Bottom Right: Combined BOM & Craft Action
            Rect rBotRect = new Rect(rightX, rBotY, rightW, rBotH);
            GUI.Box(rBotRect, GUIContent.none, _stBorder);
            GUI.Box(new Rect(rBotRect.x + 1f, rBotRect.y + 1f, rBotRect.width - 2f, rBotRect.height - 2f), GUIContent.none, _stPanel);

            BuildCombinedCncBom(selAttr, selRecipe, player, isGun, out int installedCount, out bool hasMissingNonCraftable);
            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
            bool canCraftAll = freeBuild || (!hasMissingNonCraftable && CanCraftCombinedCnc(player, _cncBomListScratch));

            string bomHeader = freeBuild
                ? IndustryL10n.L("[免费建造已开启] 无需消耗任何材料与配件现货", "[Free Build Active] No materials or parts needed")
                : (installedCount > 0
                    ? IndustryL10n.L($"汇总用料清单（含 {installedCount} 件预装配件）", $"Total Materials (+{installedCount} Parts)")
                    : IndustryL10n.L("所需原材料（全仓可用 / 需求）", "Required Materials (Have / Need)"));
            GUI.Label(new Rect(rightX + 10f, rBotY + 8f, rightW - 20f, 22f), bomHeader, freeBuild ? _stGoodSingle : _stTipGold);

            float bomListY = rBotY + 32f;
            float craftBtnH = 38f;
            float bomListH = rBotH - 32f - craftBtnH - 14f;
            float by = bomListY;
            for (int i = 0; i < _cncBomListScratch.Count; i++)
            {
                if (by + 22f > bomListY + bomListH)
                {
                    GUI.Label(new Rect(rightX + 10f, by, rightW - 20f, 18f),
                        IndustryL10n.L($"…还有 {_cncBomListScratch.Count - i} 项材料", $"…+{_cncBomListScratch.Count - i} more"),
                        _stMutedSingle);
                    break;
                }
                var bItem = _cncBomListScratch[i];
                int have = player != null ? CountAvailableEverywhere(player, bItem.itemId) : 0;
                bool ok = freeBuild || have >= bItem.need;
                DrawCompactIcon(new Rect(rightX + 10f, by + 2f, 20f, 20f), GetItemSpriteSafe(bItem.itemId));
                GUI.Label(new Rect(rightX + 36f, by + 1f, rightW - 126f, 22f),
                    IndustryWorldGen.GetItemDisplayName(bItem.itemId), _stLabelSingle);
                GUI.Label(new Rect(rightX + rightW - 88f, by + 1f, 78f, 22f),
                    freeBuild ? IndustryL10n.L("免费", "Free") : (ok ? $"{have}/{bItem.need}" : IndustryL10n.L($"{have}/{bItem.need} 缺", $"{have}/{bItem.need}!")),
                    ok ? _stGoodSingle : _stWarnSingle);
                by += 24f;
            }

            string freeBtnSuffix = freeBuild ? IndustryL10n.L(" [免费]", " [Free]") : "";
            string craftBtnTxt = (installedCount > 0
                ? IndustryL10n.L($"数控精造配装枪械 (+{installedCount}配件)", $"Craft Kitted Gun (+{installedCount} Parts)")
                : IndustryL10n.L("数控精造并交付", "CNC Craft Now")) + freeBtnSuffix;
            if (GUI.Button(new Rect(rightX + 10f, rBotY + rBotH - craftBtnH - 8f, rightW - 20f, craftBtnH),
                craftBtnTxt, canCraftAll ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock();
                CraftCncWithPartsDirect(selAttr, selRecipe, obj.transform.position);
            }
        }

        private static void CraftCncWithPartsDirect(ItemAttr baseAttr, RecipeData baseRecipe, Vector2 fallbackPos)
        {
            if (baseAttr == null || baseRecipe == null) return;
            var player = GameController.instance?.playerCharacter;
            var im = ItemManager.instance;
            if (player == null || im == null) return;

            var rw = baseAttr.TryCast<ItemAttr_RangedWeapon>();
            bool isGun = rw != null;
            BuildCombinedCncBom(baseAttr, baseRecipe, player, isGun, out int installedCount, out _);

            bool freeBuild = ZedIndustryDevBridge.IsDevFreeBuildEnabled();
            if (!freeBuild)
            {
                for (int i = 0; i < _cncBomListScratch.Count; i++)
                {
                    var req = _cncBomListScratch[i];
                    if (req.itemId >= 0 && CountAvailableEverywhere(player, req.itemId) < req.need)
                    {
                        ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                            $"缺少【{IndustryWorldGen.GetItemDisplayName(req.itemId)} ×{req.need}】！",
                            $"Missing [{IndustryWorldGen.GetItemDisplayName(req.itemId)} x{req.need}]!"), false);
                        return;
                    }
                }

                for (int i = 0; i < _cncBomListScratch.Count; i++)
                {
                    var req = _cncBomListScratch[i];
                    if (req.itemId >= 0 && req.need > 0)
                        TryConsumeOneFromPlayerOrNearby(req.itemId, req.need);
                }
            }

            if (isGun && installedCount > 0)
            {
                var weapon = im.GetRandomDataByAttr(baseAttr, false, false) ?? new ItemData();
                weapon.itemId = baseAttr.itemId;
                weapon.itemNumberFloat = 1f;
                try { ItemManager.EnsureRangedWeaponProperties(weapon); } catch { }
                if (weapon.properties != null && weapon.properties.Length > 0 && weapon.properties[0] <= 0.01f)
                    weapon.properties[0] = rw.hp > 0f ? rw.hp : 100f;
                if (weapon.durability <= 0.01f)
                    weapon.durability = 100f;

                ApplyCncPreInstalledPartsToWeapon(weapon, rw, isFinalCraft: true);

                IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(weapon, fallbackPos);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"[CNC 军工工坊] 精造并预装 {installedCount} 件配件完成：【{IndustryWorldGen.GetItemDisplayName(baseAttr.itemId)}】！",
                    $"[Arsenal CNC] Crafted [{IndustryWorldGen.GetItemDisplayName(baseAttr.itemId)}] (+{installedCount} parts)!"), true);
            }
            else
            {
                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(baseRecipe.itemId, Math.Max(1, baseRecipe.outputItemNumber), fallbackPos);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"[CNC 军工工坊] 精密加工完成：【{IndustryWorldGen.GetItemDisplayName(baseRecipe.itemId)}】！",
                    $"[Arsenal CNC] Crafted [{IndustryWorldGen.GetItemDisplayName(baseRecipe.itemId)}]!"), true);
            }
        }

        private static bool MatchesSupplyFilter(IndustryItemDef d)
        {
            if (d == null) return false;
            bool isTool = d.Guid != null && d.Guid.StartsWith("xiyue.industry.tool.", StringComparison.Ordinal);
            switch (_supplyCategory)
            {
                case "tool": if (!isTool) return false; break;
                case "ore_raw": if (d.Category != "ore" && d.Category != "raw") return false; break;
                case "dust": if (d.Category != "dust") return false; break;
                case "ingot": if (d.Category != "ingot") return false; break;
                case "chem": if (d.Category != "chem") return false; break;
                case "part": if (d.Category != "part") return false; break;
                case "auto_chip": if (d.Category != "auto" || isTool) return false; break;
                case "nuc_bio": if (d.Category != "nuclear" && d.Category != "bio") return false; break;
            }

            if (!string.IsNullOrWhiteSpace(_supplySearch))
            {
                string kw = _supplySearch.Trim();
                bool match = (!string.IsNullOrEmpty(d.NameZh) && d.NameZh.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) ||
                             (!string.IsNullOrEmpty(d.NameEn) && d.NameEn.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) ||
                             (!string.IsNullOrEmpty(d.DescZh) && d.DescZh.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0) ||
                             (!string.IsNullOrEmpty(d.DescEn) && d.DescEn.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!match) return false;
            }
            return true;
        }

        private static void DrawDevKitWindow()
        {
            float pw = Mathf.Min(980f, Screen.width - 36f);
            float ph = Mathf.Min(650f, Screen.height - 36f);
            Rect r = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            DrawPanelFrame(r, IndustryL10n.L("废土重工 · 自由领料与勘探面板", "ZedIndustry · Supply & Prospector Panel"),
                out Rect c, out bool close, null, showLangBtn: true);
            if (close)
            {
                Close();
                return;
            }

            float tabGap = 4f;
            float tabW = (c.width - tabGap * (_supplyCats.Length - 1)) / _supplyCats.Length;
            for (int i = 0; i < _supplyCats.Length; i++)
            {
                bool sel = _supplyCategory == _supplyCats[i].key;
                string tabLbl = IndustryL10n.L(_supplyCats[i].cn, _supplyCats[i].en);
                if (GUI.Button(new Rect(c.x + i * (tabW + tabGap), c.y, tabW, 26f),
                    tabLbl, sel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock();
                    _supplyCategory = _supplyCats[i].key;
                    _supplyRowOffset = 0;
                }
            }

            float row2Y = c.y + 32f;
            GUI.Label(new Rect(c.x, row2Y + 3f, 48f, 22f), IndustryL10n.L("筛选：", "Find:"), _stLabel);
            string nextSearch = GUI.TextField(new Rect(c.x + 48f, row2Y, 168f, 26f), _supplySearch ?? "", _stSearchField);
            if (!string.IsNullOrEmpty(_supplySearch) || !string.IsNullOrEmpty(nextSearch))
            {
                if (!string.Equals(nextSearch, _supplySearch, StringComparison.Ordinal))
                {
                    _supplySearch = nextSearch;
                    _supplyRowOffset = 0;
                }
            }
            if (GUI.Button(new Rect(c.x + 220f, row2Y, 54f, 26f), IndustryL10n.L("清空", "Clear"), _stBtn))
            {
                ArmClickBlock();
                _supplySearch = "";
                _supplyRowOffset = 0;
                try { GUIUtility.keyboardControl = 0; } catch { }
            }

            GUI.Label(new Rect(c.x + 282f, row2Y + 3f, 66f, 22f), IndustryL10n.L("批量份数：", "Qty:"), _stLabel);
            float qx = c.x + 348f;
            for (int i = 0; i < _supplyQtyChoices.Length; i++)
            {
                int qv = _supplyQtyChoices[i];
                bool qSel = _supplyQty == qv;
                if (GUI.Button(new Rect(qx + i * 46f, row2Y, 42f, 26f), $"×{qv}", qSel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock();
                    _supplyQty = qv;
                }
            }

            IndustryCatalog.EnsureInitialized();
            IndustryCatalog.EnsureSpritesLoaded(ZedIndustryPlugin.ModDirectory);
            _filteredSupplyItems.Clear();
            for (int i = 0; i < IndustryCatalog.AllItems.Count; i++)
            {
                var d = IndustryCatalog.AllItems[i];
                if (MatchesSupplyFilter(d)) _filteredSupplyItems.Add(d);
            }
            GUI.Label(new Rect(c.x + 584f, row2Y + 3f, c.width - 584f, 22f),
                IndustryL10n.L($"共匹配 {_filteredSupplyItems.Count}/{IndustryCatalog.AllItems.Count} 款（满格自动掉地上可捡）",
                    $"Matched {_filteredSupplyItems.Count}/{IndustryCatalog.AllItems.Count} (drops on floor if bag full)"), _stMuted);

            float listY = c.y + 64f;
            float listH = c.height - 148f;
            Rect listRect = new Rect(c.x, listY, c.width, listH);

            const float cardH = 84f;
            const float rowStride = 90f;
            int totalRows = (_filteredSupplyItems.Count + 1) / 2;
            int visibleRows = Mathf.Max(1, (int)((listH - 32f) / rowStride));
            int maxRowOffset = Math.Max(0, totalRows - visibleRows);
            HandleManualScroll(listRect, ref _supplyRowOffset, maxRowOffset, 1);

            float viewW = c.width - 16f;
            float colGap = 10f;
            float cardW = (viewW - colGap) * 0.5f;
            Vector2 pPos = GameController.instance?.playerCharacter?.transform.position ?? Vector2.zero;

            if (_filteredSupplyItems.Count == 0)
            {
                GUI.Label(new Rect(c.x + 12f, listY + 24f, c.width - 24f, 28f),
                    IndustryL10n.L("当前筛选条件下没有匹配道具，可点【清空】或切换顶部页签。",
                        "No items match the current filter. Click [Clear] or switch category tabs."), _stMuted);
            }
            else
            {
                int endRow = Math.Min(totalRows, _supplyRowOffset + visibleRows);
                for (int rIdx = _supplyRowOffset; rIdx < endRow; rIdx++)
                {
                    int visIdx = rIdx - _supplyRowOffset;
                    float cy = listY + 4f + visIdx * rowStride;
                    for (int col = 0; col < 2; col++)
                    {
                        int itemIdx = (rIdx * 2) + col;
                        if (itemIdx >= _filteredSupplyItems.Count) break;
                        var itemDef = _filteredSupplyItems[itemIdx];
                        float cx = c.x + col * (cardW + colGap);

                        GUI.Box(new Rect(cx, cy, cardW, cardH), GUIContent.none, _stCard);
                        DrawAspectIcon(new Rect(cx + 8f, cy + 16f, 52f, 52f), itemDef.Sprite);

                        float btnW = 70f;
                        float btnX = cx + cardW - btnW - 8f;
                        float textX = cx + 68f;
                        float textW = Mathf.Max(60f, btnX - textX - 8f);

                        string dName = IndustryL10n.Pick(itemDef.NameZh, itemDef.NameEn);
                        string dDesc = IndustryL10n.Pick(itemDef.DescZh, itemDef.DescEn);
                        GUI.Label(new Rect(textX, cy + 5f, textW, 20f), $"[T{itemDef.Tier}] {dName}", _stWarn);
                        GUI.Label(new Rect(textX, cy + 26f, textW, 54f), dDesc, _stDesc);

                        if (GUI.Button(new Rect(btnX, cy + 9f, btnW, 30f), IndustryL10n.L("领 ×1", "Get ×1"), _stBtn))
                        {
                            ArmClickBlock();
                            if (IndustryEnergyStorageSystem.IsPortableCellItemId(itemDef.ItemId))
                                IndustryEnergyStorageSystem.GiveFullPortableCellToPlayerOrDrop(itemDef.ItemId, 1, pPos);
                            else
                                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(itemDef.ItemId, 1, pPos);
                            ZedIndustryPlugin.ShowToast(IndustryL10n.L($"已领取【{dName}】×1", $"Obtained [{dName}] x1"), true);
                        }
                        if (GUI.Button(new Rect(btnX, cy + 45f, btnW, 30f), IndustryL10n.L($"领×{_supplyQty}", $"Get×{_supplyQty}"), _stBtnPrimary))
                        {
                            ArmClickBlock();
                            if (IndustryEnergyStorageSystem.IsPortableCellItemId(itemDef.ItemId))
                                IndustryEnergyStorageSystem.GiveFullPortableCellToPlayerOrDrop(itemDef.ItemId, _supplyQty, pPos);
                            else
                                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(itemDef.ItemId, _supplyQty, pPos);
                            ZedIndustryPlugin.ShowToast(IndustryL10n.L($"已领取【{dName}】×{_supplyQty}", $"Obtained [{dName}] x{_supplyQty}"), true);
                        }
                    }
                }
                DrawVerticalScrollBar(listRect, _supplyRowOffset, visibleRows, totalRows);

                if (totalRows > visibleRows)
                {
                    float py = listY + listH - 26f;
                    int curPage = (_supplyRowOffset / visibleRows) + 1;
                    int totalPages = (totalRows + visibleRows - 1) / visibleRows;
                    if (GUI.Button(new Rect(c.x, py, 78f, 24f), IndustryL10n.L("上一页", "Prev"), _stBtn))
                    {
                        ArmClickBlock();
                        _supplyRowOffset = Math.Max(0, _supplyRowOffset - visibleRows);
                    }
                    GUI.Label(new Rect(c.x + 88f, py + 2f, viewW - 176f, 22f),
                        IndustryL10n.L($"鼠标滚轮或点两侧翻页：第 {curPage}/{totalPages} 页（第 {_supplyRowOffset + 1}-{endRow} / {totalRows} 行）",
                            $"Scroll or Page: {curPage}/{totalPages} (Rows {_supplyRowOffset + 1}-{endRow} / {totalRows})"),
                        _stMuted);
                    if (GUI.Button(new Rect(c.x + viewW - 78f, py, 78f, 24f), IndustryL10n.L("下一页", "Next"), _stBtn))
                    {
                        ArmClickBlock();
                        _supplyRowOffset = Math.Min(maxRowOffset, _supplyRowOffset + visibleRows);
                    }
                }
            }

            float footY = c.y + c.height - 78f;
            float qGap = 8f;
            float qBtnW = (c.width - qGap * 3f) / 4f;
            if (GUI.Button(new Rect(c.x, footY, qBtnW, 30f), IndustryL10n.L("一键领全套工具(8)", "All 8 Tools"), _stBtn))
            {
                ArmClickBlock();
                string[] tools =
                {
                    IndustryCatalog.G_TOOL_SAP_TAPPER, IndustryCatalog.G_TOOL_CHAINSAW,
                    IndustryCatalog.G_TOOL_JACKHAMMER, IndustryCatalog.G_TOOL_MINING_CHARGE,
                    IndustryCatalog.G_TOOL_MINING_LASER, IndustryCatalog.G_TOOL_ACID_SPRAYER,
                    IndustryCatalog.G_TOOL_CONFIG_WRENCH, IndustryCatalog.G_TOOL_ORE_PROSPECTOR,
                };
                for (int i = 0; i < tools.Length; i++)
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(tools[i]), tools[i] == IndustryCatalog.G_TOOL_MINING_CHARGE ? 5 : 1, pPos);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("已发放全 8 款工业采掘与自动化工具！", "Granted all 8 industrial tools!"), true);
            }
            if (GUI.Button(new Rect(c.x + (qBtnW + qGap) * 1f, footY, qBtnW, 30f), IndustryL10n.L("核心建厂料×8", "Core Mats ×8"), _stBtn))
            {
                ArmClickBlock();
                string[] mats =
                {
                    IndustryCatalog.G_RAW_LATEX, IndustryCatalog.G_CHEM_RUBBER, IndustryCatalog.G_INGOT_DURALUMIN,
                    IndustryCatalog.G_INGOT_SPRING_STEEL, IndustryCatalog.G_INGOT_TITANIUM, IndustryCatalog.G_INGOT_WC,
                    IndustryCatalog.G_PART_PCB, IndustryCatalog.G_PART_HV_CABLE, IndustryCatalog.G_PART_GEARBOX,
                    IndustryCatalog.G_PART_SILICON_WAFER, IndustryCatalog.G_NUC_FUEL_PELLET,
                };
                for (int i = 0; i < mats.Length; i++)
                    IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(mats[i]), 8, pPos);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("已发放全套核心工业材料与核燃料丸！", "Granted core industrial materials & nuclear fuel!"), true);
            }
            if (GUI.Button(new Rect(c.x + (qBtnW + qGap) * 2f, footY, qBtnW, 30f), IndustryL10n.L("三芯片各×4", "All Chips ×4"), _stBtn))
            {
                ArmClickBlock();
                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_SPEED), 4, pPos);
                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_ENERGY), 4, pPos);
                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_MUFFLER), 4, pPos);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("已发放加速 / 节能 / 消音扩域芯片各 ×4！", "Granted Speed / Energy / Muffler Chips x4 each!"), true);
            }
            if (GUI.Button(new Rect(c.x + (qBtnW + qGap) * 3f, footY, qBtnW, 30f), IndustryL10n.L("打开矿脉勘探地图", "Open Ore Survey Map"), _stBtnPrimary))
            {
                ArmClickBlock();
                Close();
                IndustryOreMapSystem.OpenOreMapFromDirectTrigger(GameController.instance?.playerCharacter);
                return;
            }

            float barY = footY + 36f;
            GUI.Box(new Rect(c.x, barY, c.width, 40f), GUIContent.none, _stCard);
            GUI.Label(new Rect(c.x + 8f, barY + 9f, c.width - 16f, 24f),
                IndustryL10n.L(
                    $"跨模组软联动：ZedArsenal(889670)={IndustryCrossoverBridge.IsZedArsenalPresent()} | ZedRV(889671)={IndustryCrossoverBridge.IsZedRvPresent()} | ZedNemesis={IndustryCrossoverBridge.IsZedNemesisPresent()} | AETerminal={IndustryCrossoverBridge.IsAeTerminalPresent()}",
                    $"Mod Bridges: ZedArsenal(889670)={IndustryCrossoverBridge.IsZedArsenalPresent()} | ZedRV(889671)={IndustryCrossoverBridge.IsZedRvPresent()} | ZedNemesis={IndustryCrossoverBridge.IsZedNemesisPresent()} | AETerminal={IndustryCrossoverBridge.IsAeTerminalPresent()}"),
                _stMuted);
        }

        private static int CountAvailableEverywhere(HumanCharacterController player, int itemId)
        {
            int sum = 0;
            try
            {
                var invs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                if (!IndustryNetSync.IsClientOnly)
                    NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(invs);
                var seen = new HashSet<IntPtr>();
                if (player?.characterData?.inventoryData != null) invs.Insert(0, player.characterData.inventoryData);
                if (IndustryNetSync.IsClientOnly && player?.characterData != null)
                {
                    try
                    {
                        var carried = player.characterData.GetCarriedInventoryList();
                        if (carried != null)
                        {
                            for (int ci = 0; ci < carried.Count; ci++)
                                if (carried[ci] != null) invs.Add(carried[ci]);
                        }
                    }
                    catch { }
                }
                for (int i = 0; i < invs.Count; i++)
                {
                    var inv = invs[i];
                    if (inv == null || inv.isLocked || inv.itemList == null || !seen.Add(inv.Pointer)) continue;
                    for (int j = 0; j < inv.itemList.Count; j++)
                    {
                        var it = inv.itemList[j];
                        if (it != null && it.itemId == itemId)
                            sum += Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    }
                }
            }
            catch { }
            return sum;
        }

        private static bool TryConsumeOneFromPlayerOrNearby(int itemId, int count)
        {
            if (itemId < 0 || count <= 0) return false;
            var player = GameController.instance?.playerCharacter;
            if (player == null) return false;
            if (player.HasItem(itemId, count))
            {
                player.RemoveItemsFromCharacter(itemId, count);
                return true;
            }
            if (IndustryNetSync.IsClientOnly) return false;
            if (CountAvailableEverywhere(player, itemId) < count) return false;

            int need = count;
            var invs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
            try { NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(invs); } catch { }
            if (player.characterData?.inventoryData != null) invs.Insert(0, player.characterData.inventoryData);
            var seen = new HashSet<IntPtr>();

            for (int i = 0; i < invs.Count && need > 0; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.isLocked || inv.itemList == null || !seen.Add(inv.Pointer)) continue;
                for (int j = inv.itemList.Count - 1; j >= 0 && need > 0; j--)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId != itemId) continue;
                    int q = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    if (q <= need)
                    {
                        need -= q;
                        inv.RemoveItem(it, true);
                    }
                    else
                    {
                        it.itemNumberFloat = q - need;
                        need = 0;
                        inv.NotifyDataChanged(true, it, false);
                    }
                }
            }
            return need == 0;
        }

        private static void PullSpecificIntoInventory(InventoryData targetInv, int itemId, int wantAdd)
        {
            if (targetInv == null || itemId < 0 || wantAdd <= 0) return;
            for (int i = 0; i < wantAdd; i++)
            {
                if (!TryConsumeOneFromPlayerOrNearby(itemId, 1)) break;
                IndustryMachineRuntime.AddItemToInventory(targetInv, itemId, 1, allowOverflowDrop: false, Vector2.zero);
            }
        }

        private static void PullSeedsAndWaterForFarm(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec)
        {
            var cm = CropManager.instance;
            var bag = GameController.instance?.playerCharacter?.characterData?.inventoryData?.itemList;
            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            if (bag != null && cm != null && inInv != null)
            {
                for (int i = bag.Count - 1; i >= 0; i--)
                {
                    var it = bag[i];
                    if (it == null || it.itemId < 0) continue;
                    if (cm.IsCropSeed(it.itemId) && TryConsumeOneFromPlayerOrNearby(it.itemId, 1))
                        IndustryMachineRuntime.AddItemToInventory(inInv, it.itemId, 1, false, obj.transform.position);
                }
            }
            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendQuickWater(obj);
            }
            else
            {
                rec.WaterMl = Mathf.Min(2000f, rec.WaterMl + 400f);
                IndustryPersistence.Dirty = true;
                if (IndustryNetSync.IsHost) IndustryNetSync.HostBroadcastSingleMachine(obj);
            }
        }

        private static void PullAmmoFromPlayerToInventory(InventoryData targetInv)
        {
            if (targetInv == null) return;
            var im = ItemManager.instance;
            var bag = GameController.instance?.playerCharacter?.characterData?.inventoryData?.itemList;
            if (bag == null || im == null) return;
            for (int i = bag.Count - 1; i >= 0; i--)
            {
                var it = bag[i];
                if (it == null || it.itemId < 0) continue;
                var attr = im.FindItemAttrById(it.itemId);
                if (attr != null && attr.itemType == ItemType.Ammo)
                {
                    int q = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                    int iid = it.itemId;
                    if (TryConsumeOneFromPlayerOrNearby(iid, q))
                        IndustryMachineRuntime.AddItemToInventory(targetInv, iid, q, false, Vector2.zero);
                }
            }
        }
    }
}
