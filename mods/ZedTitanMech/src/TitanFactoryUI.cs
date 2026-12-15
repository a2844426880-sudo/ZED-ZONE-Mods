using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    internal static class TitanFactoryUI
    {
        private enum UiTab
        {
            Assembly = 0,
            AmmoBay = 1,
            Craft = 2,
        }

        private enum CraftFilter
        {
            All = 0,
            Torso = 1,
            RightArm = 2,
            LeftShoulder = 3,
            Legs = 4,
            Core = 5,
            Ammo = 6,
        }

        internal static bool IsOpen { get; private set; }
        internal static bool StandaloneAmmoMode { get; private set; }
        internal static bool SandboxBuilderMode { get; private set; }

        private static TerrainObject _activeFactory;
        private static TitanMechAttachment _standaloneMech;
        private static UiTab _activeTab = UiTab.Assembly;
        private static CraftFilter _craftFilter = CraftFilter.All;
        private static TitanSlotType _selectedInstallSlot = TitanSlotType.Torso;

        // Sandbox builder draft state (free testing mode in ZedDevToolkit)
        private static string _sbLiveryId = "wasteland_olive";
        private static string _sbTorsoId = "torso_standard";
        private static string _sbRightArmId = "arm_vulcan";
        private static string _sbLeftShoulderId = "left_grenade";
        private static string _sbLegsId = "legs_hydraulic";
        private static string _sbCoreId = "core_diesel";
        private static bool _sbAutoFillAmmo = true;
        private static int _sbRightRowOffset;

        private static string _draftLiveryId = "wasteland_olive";
        private static TitanOwnedItemRef _draftTorso;
        private static TitanOwnedItemRef _draftRightArm;
        private static TitanOwnedItemRef _draftLeftShoulder;
        private static TitanOwnedItemRef _draftLegs;
        private static TitanOwnedItemRef _draftCore;

        private static bool _confirmDisassemblePending;
        private static float _confirmDisassembleUntil;
        private static string _feedbackMsg = "";
        private static float _feedbackUntil;

        // Manual row-slice scroll offsets (Unity 2023 IL2CPP strips GUI.BeginScrollView)
        private static int _dockedLeftRowOffset;
        private static int _dockedRightRowOffset;
        private static int _emptyRightRowOffset;
        private static int _ammoRightArmRackOffset;
        private static int _ammoLeftArmRackOffset;
        private static int _ammoBagRowOffset;
        private static int _craftRowOffset;

        private static Rect _windowRect = new Rect(60f, 50f, 980f, 680f);

        // Snapshot caches so DrawOnGUI never scans terrain/carried containers per IMGUI event pass
        private static TitanFactoryPowerInfo _cachedPowerInfo;
        private static TitanMechAttachment _cachedDockedMech;
        private static List<InventoryData> _cachedInvs;
        private static float _nextUiCacheRefreshAt;

        // Integrated docked ammo panel alongside vanilla LootInventoryPanel
        private static bool _dockedAmmoVisible;
        private static Rect _dockedAmmoRect;
        private static Rect _dockedRightArmCardRect;
        private static Rect _dockedLeftArmCardRect;
        private static bool _dockedCollapsed;
        private static int _dockedRightArmRackOffset;
        private static int _dockedLeftArmRackOffset;
        private static Il2CppStructArray<Vector3> _cornerBuf;
        private static readonly Dictionary<IntPtr, Canvas> _canvasByRtPtr = new Dictionary<IntPtr, Canvas>();
        private static IntPtr _dockedCacheMechPtr;
        private static float _dockedCacheNextAt;
        private static List<TitanOwnedItemRef> _dockedOwnedCrates = new List<TitanOwnedItemRef>(12);
        private static List<TitanFuelCandidate> _dockedFuelCandidates = new List<TitanFuelCandidate>(16);
        private static bool _dockedFuelPickerOpen;
        private static int _dockedFuelPickerOffset;
        private static TitanMechAttachment _dockedActiveMech;

        // Drag-drop from player backpack / trunk onto docked ammo panel
        private static BasicItemUI _draggingItemUi;
        private static ItemData _draggingItemData;
        private static bool _isDraggingItem;

        // World character input shield (prevents left-click punch/fire & movement bleedthrough)
        private static float _blockWorldInputUntil;
        private static float _blockTabToggleUntil;
        private static float _openedAtUnscaled;

        // Per-frame hover tooltip state (hand-wrapped, zero GUIStyle.CalcHeight / CalcSize)
        private static bool _hasHoverTip;
        private static string _hoverTipTitle = "";
        private static string _hoverTipSub = "";
        private static string _hoverTipBody = "";

        internal static void ArmWorldInputShield(float seconds = 0.28f)
        {
            float until = Time.unscaledTime + seconds;
            if (until > _blockWorldInputUntil)
                _blockWorldInputUntil = until;
        }

        internal static void ClearWorldInputShield()
        {
            _blockWorldInputUntil = 0f;
            _blockTabToggleUntil = 0f;
        }

        internal static void ArmTabToggleShield(float seconds = 0.28f)
        {
            float until = Time.unscaledTime + seconds;
            if (until > _blockTabToggleUntil)
                _blockTabToggleUntil = until;
        }

        internal static bool ShouldBlockPlayerPanelToggle()
        {
            return IsOpen || Time.unscaledTime < _blockTabToggleUntil;
        }

        internal static bool ShouldBlockCharacterInput()
        {
            if (IsOpen) return true;
            if (Time.unscaledTime < _blockWorldInputUntil) return true;
            if (_dockedAmmoVisible)
            {
                Vector2 guiPt = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                Rect padRect = new Rect(_dockedAmmoRect.x - 2f, _dockedAmmoRect.y - 2f, _dockedAmmoRect.width + 4f, _dockedAmmoRect.height + 4f);
                if (padRect.Contains(guiPt))
                {
                    if (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0) ||
                        Input.GetMouseButton(1) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonUp(1))
                    {
                        ArmWorldInputShield(0.28f);
                    }
                    return true;
                }
            }
            return false;
        }

        // Cached solid textures & styles (STRONG REFERENCES ONLY - zero GUI.DrawTexture, zero MakeBorderTex, zero stripped Unity 2023 calls!)
        private static bool _stylesReady;
        private static Font _uiFont;
        private static Font _lastAppliedFont;
        private static readonly List<Texture2D> _pinnedTex = new List<Texture2D>(28);
        private static readonly Dictionary<IntPtr, GUIStyle> _iconStyleCache = new Dictionary<IntPtr, GUIStyle>();

        private static GUIStyle _stPanelBg;
        private static GUIStyle _stHeaderBg;
        private static GUIStyle _stCardBg;
        private static GUIStyle _stCardAltBg;
        private static GUIStyle _stCardHoverBg;
        private static GUIStyle _stSlotSelBg;
        private static GUIStyle _stBorder;
        private static GUIStyle _stBorderAmber;
        private static GUIStyle _stAccentAmber;
        private static GUIStyle _stAccentGreen;
        private static GUIStyle _stBarTrack;
        private static GUIStyle _stBarFillGreen;
        private static GUIStyle _stBarFillAmber;
        private static GUIStyle _stBarFillCyan;
        private static GUIStyle _stBarFillRed;

        private static GUIStyle _stBtnNormal;
        private static GUIStyle _stBtnActive;
        private static GUIStyle _stBtnWarn;
        private static GUIStyle _stBtnDanger;
        private static GUIStyle _stBtnGhost;

        private static GUIStyle _stLblTitle;
        private static GUIStyle _stLblSection;
        private static GUIStyle _stLblBody;
        private static GUIStyle _stLblBodySingle;
        private static GUIStyle _stLblMuted;
        private static GUIStyle _stLblMutedSingle;
        private static GUIStyle _stLblGood;
        private static GUIStyle _stLblWarn;
        private static GUIStyle _stLblDanger;
        private static GUIStyle _stLblCyan;
        private static GUIStyle _stLblRightCyan;
        private static GUIStyle _stLblRightDanger;
        private static GUIStyle _stLblRightMuted;
        private static GUIStyle _stLblSlotBadge;

        internal static void OpenAtFactory(TerrainObject factory)
        {
            if (factory == null) return;
            TitanModularCatalog.EnsureItemsInjected();
            _activeFactory = factory;
            _standaloneMech = null;
            StandaloneAmmoMode = false;
            SandboxBuilderMode = false;
            _activeTab = UiTab.Assembly;
            _selectedInstallSlot = TitanSlotType.Torso;
            _confirmDisassemblePending = false;
            _dockedLeftRowOffset = 0;
            _dockedRightRowOffset = 0;
            _emptyRightRowOffset = 0;
            _ammoRightArmRackOffset = 0;
            _ammoLeftArmRackOffset = 0;
            _dockedRightArmRackOffset = 0;
            _dockedLeftArmRackOffset = 0;
            _ammoBagRowOffset = 0;
            _craftRowOffset = 0;
            IsOpen = true;
            _openedAtUnscaled = Time.unscaledTime;
            _feedbackMsg = "";
            _cachedPowerInfo = TitanFactoryManager.EvaluateFactoryPower(factory);
            _cachedDockedMech = TitanFactoryManager.FindDockedMech(factory);
            _cachedInvs = TitanFactoryManager.CollectAccessibleInventories(factory, _cachedDockedMech);
            _nextUiCacheRefreshAt = Time.unscaledTime + 0.25f;
            TitanFactoryManager.LogStorageDiagnosticsOnce(factory, _cachedInvs);
            ArmWorldInputShield(0.30f);
            CenterWindow();
        }

        internal static void OpenSandboxBuilder()
        {
            TitanModularCatalog.EnsureItemsInjected();
            _activeFactory = null;
            _standaloneMech = null;
            StandaloneAmmoMode = false;
            SandboxBuilderMode = true;
            _activeTab = UiTab.Assembly;
            _selectedInstallSlot = TitanSlotType.Torso;
            _confirmDisassemblePending = false;
            _sbRightRowOffset = 0;
            _cachedPowerInfo = null;
            _cachedDockedMech = null;
            _cachedInvs = null;
            _feedbackMsg = "";
            IsOpen = true;
            _openedAtUnscaled = Time.unscaledTime;
            ArmWorldInputShield(0.30f);
            CenterWindow();
        }

        internal static void OpenStandaloneAmmoBay(TitanMechAttachment mech)
        {
            if (mech == null) return;
            Close();
            ArmWorldInputShield(0.28f);
            mech.OpenCargoTrunk();
        }

        internal static bool IsOpenForFactory(TerrainObject factory)
        {
            return IsOpen && !StandaloneAmmoMode && !SandboxBuilderMode && _activeFactory != null && factory != null && _activeFactory.Pointer == factory.Pointer;
        }

        internal static void Close()
        {
            if (IsOpen)
            {
                ArmTabToggleShield(0.28f);
            }
            IsOpen = false;
            StandaloneAmmoMode = false;
            SandboxBuilderMode = false;
            _activeFactory = null;
            _standaloneMech = null;
            _confirmDisassemblePending = false;
            try { GUIUtility.keyboardControl = 0; } catch { }
            ArmWorldInputShield(0.30f);
        }

        internal static void HandleUpdateHotkeys()
        {
            if (TitanAudioSettingsUI.IsOpen) return;
            if (!IsOpen) return;
            if (Time.unscaledTime - _openedAtUnscaled < 0.08f) return;
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                Close();
            }
        }

        internal static bool IsScreenPointOverUI(Vector2 screenPointBottomLeft)
        {
            if (IsOpen || Time.unscaledTime < _blockWorldInputUntil) return true;
            Vector2 guiPt = new Vector2(screenPointBottomLeft.x, Screen.height - screenPointBottomLeft.y);
            if (_dockedAmmoVisible && _dockedAmmoRect.Contains(guiPt)) return true;
            return false;
        }

        private static void CenterWindow()
        {
            float w = StandaloneAmmoMode ? 780f : 980f;
            float h = StandaloneAmmoMode ? 540f : 680f;
            w = Mathf.Min(w, Screen.width - 40f);
            h = Mathf.Min(h, Screen.height - 40f);
            _windowRect = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        }

        internal static void ForceRefreshCacheSoon()
        {
            _nextUiCacheRefreshAt = 0f;
            _dockedCacheNextAt = 0f;
        }

        private static void SetFeedback(string msg)
        {
            _feedbackMsg = TitanL10n.Tr(msg ?? "");
            _feedbackUntil = Time.unscaledTime + 4.5f;
            _nextUiCacheRefreshAt = 0f;
        }

        private static Font ResolveChineseFont()
        {
            try
            {
                var f = ToolSelectPanel.GetFont();
                if (f != null) return f;
            }
            catch { }
            try
            {
                var f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (f != null) return f;
            }
            catch { }
            try { return GUI.skin?.font; } catch { return null; }
        }

        private static Texture2D MakeSolidTex(Color col)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            Color32 c32 = (Color32)col;
            tex.SetPixels32(new[] { c32, c32, c32, c32 });
            tex.Apply(false, false);
            _pinnedTex.Add(tex);
            return tex;
        }

        private static GUIStyle MakeBoxStyle(Texture2D bg)
        {
            var st = new GUIStyle(GUI.skin.box);
            if (_uiFont != null) st.font = _uiFont;
            st.normal.background = bg;
            st.hover.background = bg;
            st.active.background = bg;
            st.focused.background = bg;
            st.alignment = TextAnchor.MiddleCenter;
            return st;
        }

        private static GUIStyle MakeLabelStyle(int fontSize, Color textCol, TextAnchor align = TextAnchor.MiddleLeft, bool wordWrap = false)
        {
            var st = new GUIStyle(GUI.skin.label);
            if (_uiFont != null) st.font = _uiFont;
            st.fontSize = fontSize;
            st.alignment = align;
            st.wordWrap = wordWrap;
            st.normal.textColor = textCol;
            st.hover.textColor = textCol;
            st.active.textColor = textCol;
            st.focused.textColor = textCol;
            return st;
        }

        private static GUIStyle MakeBtnStyle(Texture2D normalBg, Texture2D hoverBg, Texture2D activeBg, Color textCol, Color hoverTextCol, int fontSize = 13)
        {
            var st = new GUIStyle(GUI.skin.button);
            if (_uiFont != null) st.font = _uiFont;
            st.normal.background = normalBg;
            st.hover.background = hoverBg;
            st.active.background = activeBg;
            st.focused.background = normalBg;
            st.normal.textColor = textCol;
            st.hover.textColor = hoverTextCol;
            st.active.textColor = hoverTextCol;
            st.focused.textColor = textCol;
            st.alignment = TextAnchor.MiddleCenter;
            st.fontSize = fontSize;
            st.wordWrap = false;
            return st;
        }

        private static void ApplyFontToAllStyles(Font f)
        {
            if (f == null) return;
            _lastAppliedFont = f;
            GUIStyle[] arr =
            {
                _stPanelBg, _stHeaderBg, _stCardBg, _stCardAltBg, _stCardHoverBg, _stSlotSelBg,
                _stBtnNormal, _stBtnActive, _stBtnWarn, _stBtnDanger, _stBtnGhost,
                _stLblTitle, _stLblSection, _stLblBody, _stLblBodySingle,
                _stLblMuted, _stLblMutedSingle, _stLblGood, _stLblWarn, _stLblDanger,
                _stLblCyan, _stLblRightCyan, _stLblRightDanger, _stLblRightMuted, _stLblSlotBadge
            };
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null) arr[i].font = f;
            }
        }

        private static void EnsureStyles()
        {
            if (_uiFont == null)
            {
                _uiFont = ResolveChineseFont();
            }

            if (_stylesReady)
            {
                if (_uiFont != null && _lastAppliedFont != _uiFont)
                    ApplyFontToAllStyles(_uiFont);
                return;
            }
            _stylesReady = true;

            var texPanel = MakeSolidTex(new Color(0.075f, 0.080f, 0.090f, 0.97f));
            var texHeader = MakeSolidTex(new Color(0.115f, 0.110f, 0.105f, 1.00f));
            var texCard = MakeSolidTex(new Color(0.100f, 0.110f, 0.128f, 0.98f));
            var texCardAlt = MakeSolidTex(new Color(0.130f, 0.142f, 0.165f, 0.98f));
            var texCardHover = MakeSolidTex(new Color(0.165f, 0.175f, 0.200f, 0.98f));
            var texSlotSel = MakeSolidTex(new Color(0.200f, 0.145f, 0.080f, 0.98f));

            var texBorder = MakeSolidTex(new Color(0.26f, 0.27f, 0.30f, 1.00f));
            var texBorderAmber = MakeSolidTex(new Color(0.88f, 0.54f, 0.16f, 1.00f));
            var texAccentAmber = MakeSolidTex(new Color(0.95f, 0.62f, 0.18f, 1.00f));
            var texAccentGreen = MakeSolidTex(new Color(0.28f, 0.84f, 0.50f, 1.00f));

            var texTrack = MakeSolidTex(new Color(0.050f, 0.052f, 0.060f, 1.00f));
            var texGreen = MakeSolidTex(new Color(0.30f, 0.85f, 0.44f, 1.00f));
            var texAmber = MakeSolidTex(new Color(0.95f, 0.64f, 0.18f, 1.00f));
            var texCyan = MakeSolidTex(new Color(0.24f, 0.82f, 0.95f, 1.00f));
            var texRed = MakeSolidTex(new Color(0.90f, 0.24f, 0.22f, 1.00f));

            var texBtn = MakeSolidTex(new Color(0.19f, 0.21f, 0.25f, 1.00f));
            var texBtnHover = MakeSolidTex(new Color(0.28f, 0.31f, 0.37f, 1.00f));
            var texBtnAct = MakeSolidTex(new Color(0.76f, 0.46f, 0.12f, 1.00f));
            var texBtnActH = MakeSolidTex(new Color(0.88f, 0.56f, 0.18f, 1.00f));
            var texBtnWarn = MakeSolidTex(new Color(0.14f, 0.46f, 0.29f, 1.00f));
            var texBtnWarnH = MakeSolidTex(new Color(0.19f, 0.58f, 0.37f, 1.00f));
            var texBtnDanger = MakeSolidTex(new Color(0.56f, 0.17f, 0.16f, 1.00f));
            var texBtnDangerH = MakeSolidTex(new Color(0.72f, 0.23f, 0.21f, 1.00f));
            var texClear = MakeSolidTex(new Color(0f, 0f, 0f, 0f));
            var texGhostHover = MakeSolidTex(new Color(0.96f, 0.68f, 0.24f, 0.09f));
            var texGhostActive = MakeSolidTex(new Color(0.96f, 0.68f, 0.24f, 0.16f));

            _stPanelBg = MakeBoxStyle(texPanel);
            _stHeaderBg = MakeBoxStyle(texHeader);
            _stCardBg = MakeBoxStyle(texCard);
            _stCardAltBg = MakeBoxStyle(texCardAlt);
            _stCardHoverBg = MakeBoxStyle(texCardHover);
            _stSlotSelBg = MakeBoxStyle(texSlotSel);
            _stBorder = MakeBoxStyle(texBorder);
            _stBorderAmber = MakeBoxStyle(texBorderAmber);
            _stAccentAmber = MakeBoxStyle(texAccentAmber);
            _stAccentGreen = MakeBoxStyle(texAccentGreen);
            _stBarTrack = MakeBoxStyle(texTrack);
            _stBarFillGreen = MakeBoxStyle(texGreen);
            _stBarFillAmber = MakeBoxStyle(texAmber);
            _stBarFillCyan = MakeBoxStyle(texCyan);
            _stBarFillRed = MakeBoxStyle(texRed);

            _stBtnNormal = MakeBtnStyle(texBtn, texBtnHover, texBtnAct, new Color(0.90f, 0.90f, 0.88f, 1f), Color.white, 13);
            _stBtnActive = MakeBtnStyle(texBtnAct, texBtnActH, texBtnAct, Color.white, Color.white, 13);
            _stBtnWarn = MakeBtnStyle(texBtnWarn, texBtnWarnH, texBtnWarn, Color.white, Color.white, 13);
            _stBtnDanger = MakeBtnStyle(texBtnDanger, texBtnDangerH, texBtnDanger, Color.white, Color.white, 13);
            _stBtnGhost = MakeBtnStyle(texClear, texGhostHover, texGhostActive, new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0f), 12);

            _stLblTitle = MakeLabelStyle(16, new Color(0.96f, 0.72f, 0.26f, 1f), TextAnchor.MiddleLeft, false);
            _stLblSection = MakeLabelStyle(14, new Color(0.95f, 0.76f, 0.42f, 1f), TextAnchor.MiddleLeft, false);
            _stLblBody = MakeLabelStyle(13, new Color(0.92f, 0.91f, 0.88f, 1f), TextAnchor.UpperLeft, true);
            _stLblBodySingle = MakeLabelStyle(13, new Color(0.92f, 0.91f, 0.88f, 1f), TextAnchor.MiddleLeft, false);
            _stLblMuted = MakeLabelStyle(12, new Color(0.68f, 0.72f, 0.76f, 1f), TextAnchor.UpperLeft, true);
            _stLblMutedSingle = MakeLabelStyle(12, new Color(0.68f, 0.72f, 0.76f, 1f), TextAnchor.MiddleLeft, false);
            _stLblGood = MakeLabelStyle(12, new Color(0.48f, 0.91f, 0.60f, 1f), TextAnchor.MiddleLeft, false);
            _stLblWarn = MakeLabelStyle(12, new Color(0.98f, 0.74f, 0.28f, 1f), TextAnchor.MiddleLeft, false);
            _stLblDanger = MakeLabelStyle(12, new Color(0.97f, 0.45f, 0.45f, 1f), TextAnchor.MiddleLeft, false);
            _stLblCyan = MakeLabelStyle(12, new Color(0.36f, 0.86f, 0.96f, 1f), TextAnchor.MiddleLeft, false);
            _stLblRightCyan = MakeLabelStyle(12, new Color(0.48f, 0.91f, 0.60f, 1f), TextAnchor.MiddleRight, false);
            _stLblRightDanger = MakeLabelStyle(12, new Color(0.97f, 0.45f, 0.45f, 1f), TextAnchor.MiddleRight, false);
            _stLblRightMuted = MakeLabelStyle(12, new Color(0.68f, 0.72f, 0.76f, 1f), TextAnchor.MiddleRight, false);
            _stLblSlotBadge = MakeLabelStyle(11, new Color(0.76f, 0.78f, 0.82f, 1f), TextAnchor.MiddleCenter, true);

            if (_uiFont != null)
                ApplyFontToAllStyles(_uiFont);
        }

        private static GUIStyle GetIconStyle(Sprite sp)
        {
            if (sp == null || sp.texture == null) return null;
            IntPtr ptr = sp.texture.Pointer;
            if (_iconStyleCache.TryGetValue(ptr, out var cached) && cached != null) return cached;
            var st = new GUIStyle(GUI.skin.box);
            st.normal.background = sp.texture;
            st.hover.background = sp.texture;
            st.active.background = sp.texture;
            st.focused.background = sp.texture;
            _iconStyleCache[ptr] = st;
            return st;
        }

        private static void DrawBorderedBox(Rect r, GUIStyle fillStyle, GUIStyle borderStyle, float leftAccentW = 0f, GUIStyle leftAccentStyle = null)
        {
            GUI.Box(r, GUIContent.none, borderStyle);
            if (r.width > 2f && r.height > 2f)
            {
                GUI.Box(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), GUIContent.none, fillStyle);
                if (leftAccentW > 0f && leftAccentStyle != null && r.width > leftAccentW + 2f)
                {
                    GUI.Box(new Rect(r.x + 1f, r.y + 1f, leftAccentW, r.height - 2f), GUIContent.none, leftAccentStyle);
                }
            }
        }

        private static void DrawAspectIcon(Rect slot, Sprite sp, string emptyTag)
        {
            DrawBorderedBox(slot, _stBarTrack, _stBorder);
            var st = GetIconStyle(sp);
            if (st == null || sp == null || sp.texture == null)
            {
                if (!string.IsNullOrEmpty(emptyTag))
                    GUI.Label(slot, emptyTag, _stLblSlotBadge);
                return;
            }

            float tw = Mathf.Max(1f, sp.texture.width);
            float th = Mathf.Max(1f, sp.texture.height);
            float pad = 4f;
            float availW = Mathf.Max(8f, slot.width - pad * 2f);
            float availH = Mathf.Max(8f, slot.height - pad * 2f);
            float scale = Mathf.Min(availW / tw, availH / th);
            float dw = tw * scale;
            float dh = th * scale;
            Rect ir = new Rect(slot.x + (slot.width - dw) * 0.5f, slot.y + (slot.height - dh) * 0.5f, dw, dh);
            GUI.Box(ir, GUIContent.none, st);
        }

        private static void DrawProgressBar(Rect r, float ratio, GUIStyle fillStyle)
        {
            DrawBorderedBox(r, _stBarTrack, _stBorder);
            float cl = Mathf.Clamp01(ratio);
            if (cl > 0.005f && r.width > 4f && r.height > 4f)
            {
                GUI.Box(new Rect(r.x + 2f, r.y + 2f, Mathf.Max(2f, (r.width - 4f) * cl), r.height - 4f), GUIContent.none, fillStyle);
            }
        }

        private static void HandleManualScroll(Rect area, ref int offset, int totalCount, int visibleCount)
        {
            if (TitanAudioSettingsUI.IsOpen) return;
            int maxOffset = Math.Max(0, totalCount - Math.Max(1, visibleCount));
            if (maxOffset <= 0)
            {
                offset = 0;
                return;
            }
            var ev = Event.current;
            if (ev != null && ev.type == EventType.ScrollWheel && area.Contains(ev.mousePosition))
            {
                if (ev.delta.y > 0.01f) offset = Math.Min(maxOffset, offset + 1);
                else if (ev.delta.y < -0.01f) offset = Math.Max(0, offset - 1);
                ev.Use();
            }
            offset = Mathf.Clamp(offset, 0, maxOffset);
        }

        private static void DrawVerticalScrollBar(Rect area, int offset, int visibleCount, int totalCount)
        {
            if (totalCount <= visibleCount || totalCount <= 0) return;
            float trackH = Mathf.Max(24f, area.height - 8f);
            Rect track = new Rect(area.xMax - 8f, area.y + 4f, 6f, trackH);
            GUI.Box(track, GUIContent.none, _stBarTrack);
            float thumbFrac = Mathf.Clamp((float)visibleCount / totalCount, 0.14f, 1f);
            float thumbH = Mathf.Max(20f, trackH * thumbFrac);
            int maxOff = Math.Max(1, totalCount - visibleCount);
            float posFrac = Mathf.Clamp01((float)offset / maxOff);
            float thumbY = track.y + posFrac * (trackH - thumbH);
            GUI.Box(new Rect(track.x, thumbY, track.width, thumbH), GUIContent.none, _stAccentAmber);
        }

        private static string ShortSlotBadge(TitanSlotType sl)
        {
            switch (sl)
            {
                case TitanSlotType.Torso: return TitanL10n.L("躯干", "軀幹", "TORSO");
                case TitanSlotType.RightArm: return TitanL10n.L2("右臂", "R-ARM");
                case TitanSlotType.LeftShoulder: return TitanL10n.L2("左肩", "L-POD");
                case TitanSlotType.Legs: return TitanL10n.L2("下肢", "LEGS");
                case TitanSlotType.Core: return TitanL10n.L("炉心", "爐心", "CORE");
                default: return TitanL10n.L2("空槽", "EMPTY");
            }
        }

        private static float EstimateTextWidth(string text, float cjkPx = 12.5f, float asciiPx = 7.2f)
        {
            if (string.IsNullOrEmpty(text)) return 0f;
            float w = 0f;
            for (int i = 0; i < text.Length; i++)
            {
                w += text[i] > 127 ? cjkPx : asciiPx;
            }
            return w + 4f;
        }

        private static string FitSingleLineText(string text, float maxW, int fontSize = 12)
        {
            if (string.IsNullOrEmpty(text) || maxW <= 18f) return text ?? "";
            float cjkPx = fontSize >= 14 ? 14.5f : (fontSize >= 13 ? 13.5f : 12.5f);
            float asciiPx = fontSize >= 14 ? 8.2f : (fontSize >= 13 ? 7.7f : 7.2f);
            if (EstimateTextWidth(text, cjkPx, asciiPx) <= maxW) return text;
            float targetW = Mathf.Max(10f, maxW - 14f);
            float acc = 0f;
            int cut = 0;
            for (int i = 0; i < text.Length; i++)
            {
                float cw = text[i] > 127 ? cjkPx : asciiPx;
                if (acc + cw > targetW) break;
                acc += cw;
                cut = i + 1;
            }
            return cut <= 0 ? "…" : text.Substring(0, cut) + "…";
        }

        private static void RegisterHoverTip(Rect hitRect, string title, string sub, string body)
        {
            var ev = Event.current;
            if (ev != null && hitRect.Contains(ev.mousePosition))
            {
                _hasHoverTip = true;
                _hoverTipTitle = title ?? "";
                _hoverTipSub = sub ?? "";
                _hoverTipBody = body ?? "";
            }
        }

        private static List<string> WrapTooltipLines(string text, float maxLineW, int fontSize)
        {
            var lines = new List<string>(6);
            if (string.IsNullOrEmpty(text)) return lines;
            float cjkPx = fontSize >= 13 ? 13.5f : 12.6f;
            float asciiPx = fontSize >= 13 ? 7.7f : 7.2f;
            string[] paragraphs = text.Split('\n');
            for (int p = 0; p < paragraphs.Length; p++)
            {
                string para = paragraphs[p];
                if (string.IsNullOrEmpty(para))
                {
                    lines.Add("");
                    continue;
                }
                int start = 0;
                while (start < para.Length)
                {
                    float acc = 0f;
                    int end = start;
                    int lastBreak = -1;
                    while (end < para.Length)
                    {
                        char ch = para[end];
                        float cw = ch > 127 ? cjkPx : asciiPx;
                        if (acc + cw > maxLineW && end > start)
                        {
                            break;
                        }
                        acc += cw;
                        if (ch == ' ' || ch == '|' || ch == '｜' || ch == '，' || ch == '、' || ch == '；' || ch == '。')
                            lastBreak = end + 1;
                        end++;
                    }
                    if (end < para.Length && lastBreak > start + 4 && (end - lastBreak) <= 10)
                    {
                        end = lastBreak;
                    }
                    lines.Add(para.Substring(start, end - start).TrimEnd());
                    start = end;
                    while (start < para.Length && para[start] == ' ') start++;
                }
            }
            return lines;
        }

        private static void DrawHoverTooltip()
        {
            if (!_hasHoverTip || Event.current == null) return;
            Vector2 mPos = Event.current.mousePosition;

            float tipW = 368f;
            float innerW = tipW - 24f;
            var bodyLines = WrapTooltipLines(_hoverTipBody, innerW, 12);
            bool hasSub = !string.IsNullOrEmpty(_hoverTipSub);

            float tipH = 14f + 22f + (hasSub ? 20f : 0f) + 6f + Mathf.Max(1, bodyLines.Count) * 19f + 12f;
            float tx = mPos.x + 18f;
            float ty = mPos.y + 16f;
            if (tx + tipW > Screen.width - 12f)
                tx = Mathf.Max(12f, mPos.x - tipW - 14f);
            if (ty + tipH > Screen.height - 12f)
                ty = Mathf.Max(12f, Screen.height - tipH - 12f);

            Rect tipRect = new Rect(tx, ty, tipW, tipH);
            DrawBorderedBox(tipRect, _stPanelBg, _stBorderAmber, 3f, _stAccentAmber);

            float cy = tipRect.y + 10f;
            GUI.Label(new Rect(tipRect.x + 12f, cy, innerW, 22f), FitSingleLineText(_hoverTipTitle, innerW, 13), _stLblWarn);
            cy += 22f;
            if (hasSub)
            {
                GUI.Label(new Rect(tipRect.x + 12f, cy, innerW, 19f), FitSingleLineText(_hoverTipSub, innerW, 12), _stLblCyan);
                cy += 20f;
            }
            GUI.Box(new Rect(tipRect.x + 12f, cy + 1f, innerW, 1f), GUIContent.none, _stBorder);
            cy += 6f;

            for (int i = 0; i < bodyLines.Count; i++)
            {
                GUI.Label(new Rect(tipRect.x + 12f, cy, innerW, 19f), bodyLines[i], _stLblBodySingle);
                cy += 19f;
            }
        }

        internal static void DrawOnGUI()
        {
            _hasHoverTip = false;
            _dockedAmmoVisible = false;
            if (!IsOpen)
            {
                DrawDockedCargoAmmoPanel();
                return;
            }

            // Keyboard close handling BEFORE anything else so ESC / TAB always exits cleanly
            var preEv = Event.current;
            if (!TitanAudioSettingsUI.IsOpen && preEv != null)
            {
                if (preEv.type == EventType.KeyDown && (preEv.keyCode == KeyCode.Escape || preEv.keyCode == KeyCode.Tab))
                {
                    if (Time.unscaledTime - _openedAtUnscaled >= 0.08f)
                    {
                        preEv.Use();
                        Close();
                        return;
                    }
                    preEv.Use();
                }
                else if (preEv.keyCode == KeyCode.Tab || preEv.character == '\t')
                {
                    preEv.Use();
                }
            }

            // Auto close if detached or player moved too far away
            var gc = GameController.instance;
            var player = gc?.playerCharacter;
            if (player == null)
            {
                Close();
                return;
            }
            if (!StandaloneAmmoMode && !SandboxBuilderMode)
            {
                if (_activeFactory == null || !TitanFactoryManager.IsCompletedFactory(_activeFactory) ||
                    Vector2.Distance(player.transform.position, _activeFactory.transform.position) > 8.5f)
                {
                    Close();
                    return;
                }
            }
            else if (StandaloneAmmoMode && (_standaloneMech == null || _standaloneMech.Vehicle == null || _standaloneMech.Vehicle.gameObject == null || !_standaloneMech.Vehicle.gameObject.activeInHierarchy || _standaloneMech.Vehicle.vehicleBodyWorkHP <= 0f))
            {
                Close();
                return;
            }

            if (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0) ||
                Input.GetMouseButton(1) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonUp(1))
            {
                ArmWorldInputShield(0.28f);
            }

            EnsureStyles();

            bool prevGuiEnabled = GUI.enabled;
            if (TitanAudioSettingsUI.IsOpen) GUI.enabled = false;
            try
            {
                // Outer frame & header
                DrawBorderedBox(_windowRect, _stPanelBg, _stBorder);
                float x = _windowRect.x;
                float y = _windowRect.y;
                float w = _windowRect.width;
                float h = _windowRect.height;

                GUI.Box(new Rect(x + 1f, y + 1f, w - 2f, 42f), GUIContent.none, _stHeaderBg);
                GUI.Box(new Rect(x + 1f, y + 43f, w - 2f, 2f), GUIContent.none, _stAccentAmber);

                string title = SandboxBuilderMode
                    ? TitanL10n.L2("重装泰坦自助拼装工坊 (测试自由配装台)", "Heavy Titan Sandbox Builder (Free Testbench)")
                    : (StandaloneAmmoMode
                        ? TitanL10n.L2("泰坦机甲专属弹药与能源储备仓 (随身装填面板)", "Titan Dedicated Ammo & Reactor Bay")
                        : TitanL10n.L2("重装泰坦总装龙门架 · 模块化改装工坊", "Heavy Titan Assembly Gantry · Modular Workshop"));
                GUI.Label(new Rect(x + 16f, y + 6f, w - 342f, 32f), FitSingleLineText(title, w - 342f, 16), _stLblTitle);

                if (GUI.Button(new Rect(x + w - 326f, y + 8f, 94f, 28f),
                    TitanL10n.L("♪ 音效", "♪ 音效", "♪ Audio"),
                    TitanAudioSettingsUI.IsOpen ? _stBtnActive : _stBtnNormal))
                {
                    TitanAudioSettingsUI.Toggle();
                }

                if (GUI.Button(new Rect(x + w - 226f, y + 8f, 102f, 28f), TitanL10n.GetBadgeButtonText(), _stBtnNormal))
                {
                    TitanL10n.CycleLanguageMode();
                }

                if (GUI.Button(new Rect(x + w - 118f, y + 8f, 106f, 28f), TitanL10n.L2("关闭 [ESC/TAB]", "Close [ESC/TAB]"), _stBtnDanger))
                {
                    Close();
                    return;
                }

            float curY = y + 51f;
            if (!StandaloneAmmoMode && !SandboxBuilderMode)
            {
                // Tab bar
                float tabGap = 8f;
                float tabW = (w - 24f - tabGap * 2f) / 3f;
                if (GUI.Button(new Rect(x + 12f, curY, tabW, 32f), TitanL10n.L2("1. 机甲总装与拆解", "1. Assembly & Refit"), _activeTab == UiTab.Assembly ? _stBtnActive : _stBtnNormal))
                {
                    _activeTab = UiTab.Assembly;
                    _confirmDisassemblePending = false;
                    _nextUiCacheRefreshAt = 0f;
                }
                if (GUI.Button(new Rect(x + 12f + tabW + tabGap, curY, tabW, 32f), TitanL10n.L2("2. 专用弹药能源仓", "2. Ammo & Reactor Bay"), _activeTab == UiTab.AmmoBay ? _stBtnActive : _stBtnNormal))
                {
                    _activeTab = UiTab.AmmoBay;
                    _nextUiCacheRefreshAt = 0f;
                }
                if (GUI.Button(new Rect(x + 12f + (tabW + tabGap) * 2f, curY, tabW, 32f), TitanL10n.L2("3. 部件与弹药锻造", "3. Forge Parts & Ammo"), _activeTab == UiTab.Craft ? _stBtnActive : _stBtnNormal))
                {
                    _activeTab = UiTab.Craft;
                    _nextUiCacheRefreshAt = 0f;
                }
                curY += 38f;
            }

            // Status / Power Banner (0.25s snapshot cache to keep Layout/Repaint passes allocation-free)
            if (SandboxBuilderMode)
            {
                _cachedPowerInfo = null;
                _cachedDockedMech = null;
                _cachedInvs = null;
            }
            else if (_cachedInvs == null || Time.unscaledTime >= _nextUiCacheRefreshAt)
            {
                _nextUiCacheRefreshAt = Time.unscaledTime + 0.25f;
                _cachedPowerInfo = StandaloneAmmoMode ? null : TitanFactoryManager.EvaluateFactoryPower(_activeFactory);
                _cachedDockedMech = StandaloneAmmoMode ? _standaloneMech : TitanFactoryManager.FindDockedMech(_activeFactory);
                _cachedInvs = TitanFactoryManager.CollectAccessibleInventories(_activeFactory, _cachedDockedMech);
            }
            TitanFactoryPowerInfo pInfo = _cachedPowerInfo;
            TitanMechAttachment dockedMech = _cachedDockedMech;
            var invs = _cachedInvs;

            if (pInfo != null)
            {
                Rect barRect = new Rect(x + 12f, curY, w - 24f, 28f);
                DrawBorderedBox(barRect, _stCardBg, _stBorder);

                float powerW = Mathf.Floor(barRect.width * 0.58f);
                float linkW = barRect.width - powerW - 22f;
                string powerTxt = TitanL10n.L2($"[电力状态] {TitanL10n.Tr(pInfo.StatusTextCn)}", $"[Power Grid] {TitanL10n.Tr(pInfo.StatusTextCn)}");
                GUI.Label(new Rect(barRect.x + 10f, barRect.y + 3f, powerW, 22f),
                    FitSingleLineText(powerTxt, powerW, 12), pInfo.IsPowered ? _stLblGood : _stLblWarn);

                bool aeOn = TitanFactoryManager.LastTerminalInvCount > 0;
                string linkTxt = aeOn
                    ? TitanL10n.L2(
                        $"智能终端已连 ({TitanFactoryManager.LastTerminalInvCount}箱 · 共{TitanFactoryManager.LastTotalInvCount}容器)",
                        $"AE Terminal Linked ({TitanFactoryManager.LastTerminalInvCount} AE · {TitanFactoryManager.LastTotalInvCount} containers)")
                    : TitanL10n.L2(
                        $"周围容器联动 (共{TitanFactoryManager.LastTotalInvCount}容器)",
                        $"Nearby Storage Linked ({TitanFactoryManager.LastTotalInvCount} containers)");
                GUI.Label(new Rect(barRect.xMax - linkW - 10f, barRect.y + 3f, linkW, 22f),
                    FitSingleLineText(linkTxt, linkW, 12), aeOn ? _stLblRightCyan : _stLblRightMuted);

                curY += 34f;
            }

            float footerH = 26f;
            float bodyH = (y + h - footerH - 12f) - curY;
            var bodyRect = new Rect(x + 12f, curY, w - 24f, bodyH);

            if (SandboxBuilderMode)
            {
                DrawSandboxBuilderBody(bodyRect, player);
            }
            else if (!StandaloneAmmoMode && _activeTab == UiTab.Assembly)
            {
                DrawAssemblyTab(bodyRect, dockedMech, pInfo, invs);
            }
            else if (_activeTab == UiTab.AmmoBay)
            {
                DrawAmmoBayTab(bodyRect, dockedMech, invs);
            }
            else
            {
                DrawCraftTab(bodyRect, pInfo, invs);
            }

            // Footer toast feedback bar
            Rect footRect = new Rect(x + 12f, y + h - footerH - 6f, w - 24f, footerH);
            DrawBorderedBox(footRect, _stCardBg, _stBorder);
            bool hasFb = !string.IsNullOrEmpty(_feedbackMsg) && Time.unscaledTime < _feedbackUntil;
            string foot = hasFb
                ? _feedbackMsg
                : (SandboxBuilderMode
                    ? TitanL10n.L2(
                        "提示：测试工坊免材料免电网；可自由混搭 5 大部件与涂装并原地改装/生成或直接登舱体验。",
                        "Tip: Sandbox is free of materials/power; mix 5 parts & liveries, apply nearby, spawn, or board directly.")
                    : (StandaloneAmmoMode
                        ? TitanL10n.L2(
                            "提示：可从右侧直接将背包里的重型弹药/燃料箱装入机甲；部件更换与整机拆解请前往基地【重装泰坦总装龙门架】。",
                            "Tip: Load heavy ammo/fuel crates from bags on the right; refit parts or disassemble at a base [Titan Gantry].")
                        : TitanL10n.L2(
                            "提示：把机甲走入龙门架中心即可停靠改装；拆换下部件或整机拆解时请先下机（无驾驶占用）。",
                            "Tip: Walk a Titan into the gantry center to dock; disembark first before swapping parts or disassembling.")));
            GUI.Label(new Rect(footRect.x + 10f, footRect.y + 2f, footRect.width - 20f, footRect.height - 4f),
                FitSingleLineText(foot, footRect.width - 20f, 12), hasFb ? _stLblWarn : _stLblMutedSingle);

            DrawHoverTooltip();

                var postEv = Event.current;
                if (!TitanAudioSettingsUI.IsOpen && postEv != null && _windowRect.Contains(postEv.mousePosition) &&
                    (postEv.type == EventType.MouseDown || postEv.type == EventType.MouseUp || postEv.type == EventType.ScrollWheel))
                {
                    ArmWorldInputShield(0.28f);
                    postEv.Use();
                }
            }
            finally
            {
                GUI.enabled = prevGuiEnabled;
            }
        }

        // ---------------------------------------------------------------------
        // TAB 1: ASSEMBLY, LIVE 5-SLOT SWAP & FULL DISASSEMBLY
        // ---------------------------------------------------------------------

        private static void DrawAssemblyTab(Rect area, TitanMechAttachment dockedMech, TitanFactoryPowerInfo pInfo, List<InventoryData> invs)
        {
            float leftW = Mathf.Floor((area.width - 12f) * 0.48f);
            float rightW = area.width - leftW - 12f;
            var leftRect = new Rect(area.x, area.y, leftW, area.height);
            var rightRect = new Rect(area.x + leftW + 12f, area.y, rightW, area.height);

            DrawBorderedBox(leftRect, _stCardBg, _stBorder);
            DrawBorderedBox(rightRect, _stCardBg, _stBorder);

            var ownedParts = TitanFactoryManager.FindOwnedItems(invs, true, null);

            if (dockedMech == null)
            {
                DrawEmptyBayWizard(leftRect, rightRect, ownedParts);
                return;
            }

            bool seated = dockedMech.Vehicle != null && dockedMech.Vehicle.driverCharacterController != null;
            var loadout = dockedMech.Loadout;

            GUI.Label(new Rect(leftRect.x + 12f, leftRect.y + 8f, leftRect.width - 24f, 22f),
                FitSingleLineText(TitanL10n.L2($"已停靠机甲：{TitanModularCatalog.BuildMechDisplayTitle(loadout)}", $"Docked Mech: {TitanModularCatalog.BuildMechDisplayTitle(loadout)}"), leftRect.width - 24f, 14), _stLblSection);

            float ly = leftRect.y + 34f;
            float hpRatio = dockedMech.MaxHullHp > 1f ? Mathf.Clamp01(dockedMech.CurrentHullHp / dockedMech.MaxHullHp) : 1f;
            float stateLblW = 148f;
            GUI.Label(new Rect(leftRect.x + 12f, ly, leftRect.width - stateLblW - 24f, 20f),
                TitanL10n.L2($"车体装甲：{dockedMech.CurrentHullHp:F0} / {dockedMech.MaxHullHp:F0} ({hpRatio * 100f:F0}%)", $"Hull Armor: {dockedMech.CurrentHullHp:F0} / {dockedMech.MaxHullHp:F0} ({hpRatio * 100f:F0}%)"), _stLblBodySingle);
            GUI.Label(new Rect(leftRect.xMax - stateLblW - 12f, ly, stateLblW, 20f),
                seated ? TitanL10n.L2("[舱内有人·仅查看]", "[Piloted · View Only]") : TitanL10n.L2("[空载锁定·可拆装]", "[Unmanned · Unlocked]"),
                seated ? _stLblDanger : _stLblGood);
            ly += 22f;
            DrawProgressBar(new Rect(leftRect.x + 12f, ly, leftRect.width - 24f, 9f), hpRatio, _stBarFillGreen);
            ly += 13f;

            // Reactor Fuel bar + Grid Charge / Quick Refuel buttons
            float fuelRatio = dockedMech.ReactorFuelRatio;
            string fuelModeLbl = TitanPowerFuelSystem.GetActiveFuelModeLabel();
            float fuelBtnW = 72f;
            float fuelLblW = leftRect.width - 24f - fuelBtnW * 2f - 10f;
            GUI.Label(new Rect(leftRect.x + 12f, ly, fuelLblW, 20f),
                FitSingleLineText(TitanL10n.L2($"动力：{dockedMech.ReactorFuel:F0}/{dockedMech.MaxReactorFuel:F0} ({fuelRatio * 100f:F0}%) · {fuelModeLbl}", $"Fuel: {dockedMech.ReactorFuel:F0}/{dockedMech.MaxReactorFuel:F0} ({fuelRatio * 100f:F0}%) · {fuelModeLbl}"), fuelLblW, 12),
                fuelRatio > 0.20f ? _stLblCyan : _stLblDanger);
            if (GUI.Button(new Rect(leftRect.xMax - 12f - fuelBtnW * 2f - 4f, ly, fuelBtnW, 22f), TitanL10n.L2("电网直充", "Charge"),
                (pInfo != null && pInfo.IsPowered) ? _stBtnActive : _stBtnNormal))
            {
                bool ok = TitanPowerFuelSystem.TryGridChargeOnGantry(dockedMech, pInfo, out string msg);
                if (ok)
                {
                    dockedMech.PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.72f, 1.06f);
                    TitanNetSync.BroadcastMutation(dockedMech);
                }
                SetFeedback(msg);
            }
            if (GUI.Button(new Rect(leftRect.xMax - 12f - fuelBtnW, ly, fuelBtnW, 22f), TitanL10n.L2("加注燃料", "Refuel"), _stBtnWarn))
            {
                bool ok = TitanPowerFuelSystem.AutoRefuelMech(dockedMech, invs, out string msg);
                if (ok)
                {
                    dockedMech.PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.72f, 1.02f);
                    TitanNetSync.BroadcastMutation(dockedMech);
                }
                SetFeedback(msg);
            }
            ly += 24f;
            DrawProgressBar(new Rect(leftRect.x + 12f, ly, leftRect.width - 24f, 8f), fuelRatio,
                fuelRatio > 0.25f ? _stBarFillAmber : _stBarFillRed);
            ly += 13f;

            // Quick utility action row (4 buttons: Repair / Livery / Disassemble / Immediate Board)
            float btnW4 = (leftRect.width - 39f) / 4f;
            bool needRepair = dockedMech.CurrentHullHp < dockedMech.MaxHullHp - 10f;
            if (GUI.Button(new Rect(leftRect.x + 12f, ly, btnW4, 28f),
                needRepair ? TitanL10n.L2("电弧修复", "Arc Repair") : TitanL10n.L2("装甲完好", "Full Armor"),
                needRepair ? _stBtnWarn : _stBtnNormal))
            {
                if (!needRepair) SetFeedback(TitanL10n.L2("机甲装甲已处于满状态。", "Mech hull armor is already at full capacity."));
                else if (pInfo == null || !pInfo.IsPowered) SetFeedback(TitanL10n.L2("需要龙门架通电才能启动电弧焊机维修！", "Gantry requires grid power to run the arc welder!"));
                else TryRepairDockedMech(dockedMech, invs);
            }

            if (GUI.Button(new Rect(leftRect.x + 17f + btnW4, ly, btnW4, 28f), TitanL10n.L2("3D 涂装工坊", "3D Paint"), seated ? _stBtnNormal : _stBtnWarn))
            {
                if (seated) SetFeedback(TitanL10n.L2("请先离开驾驶舱再进入 3D 涂装工坊！", "Exit cockpit before opening 3D Paint Studio!"));
                else
                {
                    var targetMech = dockedMech;
                    Close();
                    ClearWorldInputShield();
                    Titan3DPaintStudio.Open(targetMech);
                    return;
                }
            }

            if (_confirmDisassemblePending && Time.unscaledTime > _confirmDisassembleUntil)
                _confirmDisassemblePending = false;
            bool disPendingNet = TitanNetSync.IsClientDisPending;
            string disLbl = disPendingNet
                ? TitanL10n.L2("拆解请求中", "Waiting...")
                : (_confirmDisassemblePending
                    ? TitanL10n.L2("再点拆解!", "Confirm!")
                    : TitanL10n.L2("整机拆解", "Disassemble"));
            if (GUI.Button(new Rect(leftRect.x + 22f + btnW4 * 2f, ly, btnW4, 28f), disLbl, (_confirmDisassemblePending || disPendingNet) ? _stBtnDanger : _stBtnNormal))
            {
                if (seated)
                {
                    SetFeedback(TitanL10n.L2("驾驶员在机舱内时无法拆解整机！", "Cannot disassemble while a pilot is in the cockpit!"));
                }
                else if (disPendingNet)
                {
                    SetFeedback(TitanL10n.L2("正在等待房主确认拆解请求，请稍候…", "Waiting for host disassembly confirmation..."));
                }
                else if (!_confirmDisassemblePending)
                {
                    _confirmDisassemblePending = true;
                    _confirmDisassembleUntil = Time.unscaledTime + 4.0f;
                    SetFeedback(TitanL10n.L2("再点一次【再点拆解!】即可把 5 大模块和弹药全部拆进背包。", "Click [Confirm!] again to pack all 5 modules & ammo into your bag."));
                }
                else
                {
                    _confirmDisassemblePending = false;
                    if (TitanFactoryManager.FullDisassembleMech(dockedMech, _activeFactory))
                    {
                        if (TitanNetSync.IsClientOnly())
                        {
                            SetFeedback(TitanL10n.L2("已向房主发送整机拆解请求，等待确认…", "Disassembly request sent to host, awaiting confirmation..."));
                        }
                        else
                        {
                            _cachedDockedMech = null;
                            _nextUiCacheRefreshAt = 0f;
                            SetFeedback(TitanL10n.L2("整机拆解完成！全部模块与弹药已回收。", "Full disassembly complete! All modules & ammo recovered."));
                        }
                    }
                    return;
                }
            }

            if (GUI.Button(new Rect(leftRect.x + 27f + btnW4 * 3f, ly, btnW4, 28f),
                seated ? TitanL10n.L2("驾驶中", "Driving") : TitanL10n.L2("立即登舱", "Board Now"),
                seated ? _stBtnNormal : _stBtnActive))
            {
                if (seated)
                {
                    SetFeedback(TitanL10n.L2("驾驶员已经在机甲座舱内。", "Pilot is already seated in the cockpit."));
                }
                else
                {
                    var targetMech = dockedMech;
                    Close();
                    ClearWorldInputShield();
                    TitanMechManager.QueueBoardMechImmediate(targetMech);
                    return;
                }
            }
            ly += 36f;

            // 5 Modular Slots with manual slice scroll
            TitanSlotType[] slots = new[]
            {
                TitanSlotType.Torso, TitanSlotType.RightArm, TitanSlotType.LeftShoulder, TitanSlotType.Legs, TitanSlotType.Core
            };
            Rect slotListArea = new Rect(leftRect.x + 8f, ly, leftRect.width - 16f, leftRect.yMax - ly - 10f);
            float rowH = 70f;
            float stride = 76f;
            int visSlots = Mathf.Max(1, Mathf.FloorToInt((slotListArea.height + 6f) / stride));
            bool needSlotBar = slots.Length > visSlots;
            HandleManualScroll(slotListArea, ref _dockedLeftRowOffset, slots.Length, visSlots);

            float rowW = slotListArea.width - (needSlotBar ? 12f : 0f);
            int slotEnd = Math.Min(slots.Length, _dockedLeftRowOffset + visSlots);
            for (int k = 0; k < slotEnd - _dockedLeftRowOffset; k++)
            {
                var sl = slots[_dockedLeftRowOffset + k];
                bool isSel = _selectedInstallSlot == sl;
                var rr = new Rect(slotListArea.x, slotListArea.y + k * stride, rowW, rowH);
                DrawBorderedBox(rr, isSel ? _stSlotSelBg : _stCardAltBg, isSel ? _stBorderAmber : _stBorder,
                    isSel ? 3f : 0f, isSel ? _stAccentAmber : null);

                string curId = loadout.GetPartIdForSlot(sl);
                TitanPartDef curDef = (!string.IsNullOrEmpty(curId) && TitanModularCatalog.PartsById.TryGetValue(curId, out var pd)) ? pd : null;

                float rightBtnZoneW = curDef != null ? 132f : 78f;
                Rect hitArea = new Rect(rr.x + 4f, rr.y + 2f, rr.width - rightBtnZoneW - 6f, rr.height - 4f);
                if (GUI.Button(hitArea, "", _stBtnGhost))
                {
                    _selectedInstallSlot = sl;
                    _dockedRightRowOffset = 0;
                }

                DrawAspectIcon(new Rect(rr.x + 8f, rr.y + 9f, 52f, 52f), curDef?.IconSprite, ShortSlotBadge(sl));

                int slotAvail = 0;
                for (int m = 0; m < ownedParts.Count; m++)
                {
                    if (TitanModularCatalog.PartsByItemId.TryGetValue(ownedParts[m].ItemId, out var apd) && apd.Slot == sl)
                        slotAvail++;
                }

                float tx = rr.x + 68f;
                float tw = rr.width - 68f - rightBtnZoneW - 4f;
                string slotTitle = TitanModularCatalog.GetSlotNameCn(sl);
                float availW = 78f;
                GUI.Label(new Rect(tx, rr.y + 6f, tw - availW - 4f, 18f), $"[{slotTitle}]", _stLblWarn);
                GUI.Label(new Rect(tx + tw - availW, rr.y + 6f, availW, 18f),
                    slotAvail > 0 ? TitanL10n.L2($"可选 {slotAvail} 件", $"{slotAvail} avail") : TitanL10n.L2("暂无备件", "No spare"),
                    slotAvail > 0 ? _stLblRightCyan : _stLblRightMuted);

                string partTitle = curDef != null ? TitanModularCatalog.GetPartDisplayName(curDef) : TitanL10n.L2("[空缺 · 点击右侧配件装入]", "[Empty · Install from Right]");
                GUI.Label(new Rect(tx, rr.y + 24f, tw, 20f), FitSingleLineText(partTitle, tw, 13), curDef != null ? _stLblBodySingle : _stLblDanger);

                string statsLine = curDef != null ? TitanModularCatalog.GetPartDisplayStats(curDef) : TitanL10n.L2("该部位暂无模块，请在右侧选取可用配件装入。", "No module installed; pick an available part from the right list.");
                GUI.Label(new Rect(tx, rr.y + 44f, tw, 20f), FitSingleLineText(statsLine, tw, 12), _stLblMutedSingle);

                if (curDef != null)
                {
                    string partNm = TitanModularCatalog.GetPartDisplayName(curDef);
                    string partSt = TitanModularCatalog.GetPartDisplayStats(curDef);
                    RegisterHoverTip(rr,
                        $"[{slotTitle}] {partNm}",
                        TitanL10n.L2($"占位 {curDef.GridSize.x}×{curDef.GridSize.y}格 | 自重 {curDef.WeightKg:F0}kg | 仓库可选 {slotAvail} 件", $"Grid {curDef.GridSize.x}x{curDef.GridSize.y} | Weight {curDef.WeightKg:F0}kg | Spare {slotAvail}"),
                        partSt + TitanL10n.L2("\n\n左键点击此槽位可在右侧筛选并替换配件。", "\n\nLeft-click to filter and swap spare parts on the right."));
                }
                else
                {
                    RegisterHoverTip(rr,
                        TitanL10n.L2($"[{slotTitle}] 当前未装配", $"[{slotTitle}] Empty Slot"),
                        slotAvail > 0 ? TitanL10n.L2($"仓库/背包中有 {slotAvail} 件可用备件", $"{slotAvail} compatible part(s) available") : TitanL10n.L2("当前仓库暂无该部位配件", "No compatible parts in storage"),
                        statsLine);
                }

                if (curDef != null)
                {
                    if (GUI.Button(new Rect(rr.xMax - 126f, rr.y + 20f, 58f, 28f), isSel ? TitanL10n.L2("换装中", "Active") : TitanL10n.L2("换装", "Swap"), isSel ? _stBtnActive : _stBtnNormal))
                    {
                        _selectedInstallSlot = sl;
                        _dockedRightRowOffset = 0;
                    }
                    if (GUI.Button(new Rect(rr.xMax - 64f, rr.y + 20f, 56f, 28f), TitanL10n.L2("卸下", "Remove"), _stBtnNormal))
                    {
                        if (seated)
                            SetFeedback(TitanL10n.L2("请先下机再卸下部件！", "Disembark before removing parts!"));
                        else
                            UnloadSlotToPlayer(dockedMech, sl);
                    }
                }
                else
                {
                    if (GUI.Button(new Rect(rr.xMax - 76f, rr.y + 20f, 68f, 28f), isSel ? TitanL10n.L2("选配中", "Active") : TitanL10n.L2("选配", "Select"), isSel ? _stBtnActive : _stBtnNormal))
                    {
                        _selectedInstallSlot = sl;
                        _dockedRightRowOffset = 0;
                    }
                }
            }
            if (needSlotBar)
                DrawVerticalScrollBar(slotListArea, _dockedLeftRowOffset, visSlots, slots.Length);

            // Right column: Owned matching parts in bags/terminal/nearby boxes
            var filtered = new List<TitanOwnedItemRef>();
            for (int i = 0; i < ownedParts.Count; i++)
            {
                if (TitanModularCatalog.PartsByItemId.TryGetValue(ownedParts[i].ItemId, out var pdef) && pdef.Slot == _selectedInstallSlot)
                    filtered.Add(ownedParts[i]);
            }

            GUI.Label(new Rect(rightRect.x + 12f, rightRect.y + 8f, rightRect.width - 124f, 22f),
                TitanL10n.L2($"配件库筛选：{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}", $"Spare Parts Filter: {TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}"), _stLblSection);
            GUI.Label(new Rect(rightRect.xMax - 112f, rightRect.y + 8f, 100f, 22f),
                TitanL10n.L2($"可用 {filtered.Count} 件", $"{filtered.Count} Ready"), filtered.Count > 0 ? _stLblRightCyan : _stLblRightMuted);

            if (filtered.Count == 0)
            {
                GUI.Label(new Rect(rightRect.x + 16f, rightRect.y + 44f, rightRect.width - 32f, 64f),
                    TitanL10n.L2("背包、智能终端及周围储物箱中暂无此部位可用配件。\n可前往上方【3. 部件与弹药锻造】标签页现造一个！", "No spare parts found for this slot in bags, AE terminal, or nearby containers.\nCraft one in Tab [3. Forge Parts & Ammo]!"), _stLblMuted);
                return;
            }

            Rect rListRect = new Rect(rightRect.x + 8f, rightRect.y + 36f, rightRect.width - 16f, rightRect.height - 64f);
            float cardH = 82f;
            float cardStride = 88f;
            int visCards = Mathf.Max(1, Mathf.FloorToInt((rListRect.height + 6f) / cardStride));
            HandleManualScroll(rListRect, ref _dockedRightRowOffset, filtered.Count, visCards);

            bool needRightBar = filtered.Count > visCards;
            float cw = rListRect.width - (needRightBar ? 12f : 0f);
            int cEnd = Math.Min(filtered.Count, _dockedRightRowOffset + visCards);
            for (int k = 0; k < cEnd - _dockedRightRowOffset; k++)
            {
                var ore = filtered[_dockedRightRowOffset + k];
                if (!TitanModularCatalog.PartsByItemId.TryGetValue(ore.ItemId, out var pdef)) continue;
                var cr = new Rect(rListRect.x, rListRect.y + k * cardStride, cw, cardH);
                DrawBorderedBox(cr, _stCardAltBg, _stBorder);

                DrawAspectIcon(new Rect(cr.x + 8f, cr.y + 11f, 60f, 60f), pdef.IconSprite, ShortSlotBadge(pdef.Slot));

                float tx = cr.x + 76f;
                float tw = cr.width - 76f - 96f;
                string extra = pdef.Slot == TitanSlotType.Torso ? TitanL10n.L2($" | 完好度 {ore.RemainingOrPct}%", $" | Cond {ore.RemainingOrPct}%") : "";
                string subInfo = TitanL10n.L2($"来源：{ore.SourceLabel}{extra}", $"From: {ore.SourceLabel}{extra}");
                string pName = TitanModularCatalog.GetPartDisplayName(pdef);
                string pStats = TitanModularCatalog.GetPartDisplayStats(pdef);
                GUI.Label(new Rect(tx, cr.y + 7f, tw, 20f), FitSingleLineText(pName, tw, 13), _stLblBodySingle);
                GUI.Label(new Rect(tx, cr.y + 27f, tw, 18f), FitSingleLineText(subInfo, tw, 12), _stLblCyan);
                GUI.Label(new Rect(tx, cr.y + 47f, tw, 20f), FitSingleLineText(pStats, tw, 12), _stLblMutedSingle);

                RegisterHoverTip(cr,
                    $"[{TitanModularCatalog.GetSlotNameCn(pdef.Slot)}] {pName}",
                    TitanL10n.L2($"{subInfo} | 占位 {pdef.GridSize.x}×{pdef.GridSize.y}格 | 自重 {pdef.WeightKg:F0}kg", $"{subInfo} | Grid {pdef.GridSize.x}x{pdef.GridSize.y} | Weight {pdef.WeightKg:F0}kg"),
                    pStats);

                if (GUI.Button(new Rect(cr.xMax - 88f, cr.y + 24f, 80f, 34f), TitanL10n.L2("装上替换", "Equip"), _stBtnWarn))
                {
                    if (seated)
                        SetFeedback(TitanL10n.L2("请先下机再换装模块！", "Disembark before swapping modules!"));
                    else
                        InstallPartOntoDockedMech(dockedMech, ore, pdef);
                }
            }
            if (needRightBar)
                DrawVerticalScrollBar(rListRect, _dockedRightRowOffset, visCards, filtered.Count);

            GUI.Label(new Rect(rightRect.x + 12f, rightRect.yMax - 24f, rightRect.width - 24f, 18f),
                needRightBar
                    ? TitanL10n.L2($"显示第 {_dockedRightRowOffset + 1}-{cEnd} / 共 {filtered.Count} 件（鼠标滚轮翻页）", $"Showing {_dockedRightRowOffset + 1}-{cEnd} of {filtered.Count} (Mouse Wheel to scroll)")
                    : TitanL10n.L2($"共检测到 {filtered.Count} 件可用配件", $"{filtered.Count} compatible part(s) found"),
                _stLblMutedSingle);
        }

        private static void DrawEmptyBayWizard(Rect leftRect, Rect rightRect, List<TitanOwnedItemRef> ownedParts)
        {
            bool StillOwned(TitanOwnedItemRef r)
            {
                if (r == null || r.Item == null) return false;
                for (int i = 0; i < ownedParts.Count; i++)
                    if (ownedParts[i].Item != null && ownedParts[i].Item.Pointer == r.Item.Pointer) return true;
                return false;
            }
            if (!StillOwned(_draftTorso)) _draftTorso = null;
            if (!StillOwned(_draftRightArm)) _draftRightArm = null;
            if (!StillOwned(_draftLeftShoulder)) _draftLeftShoulder = null;
            if (!StillOwned(_draftLegs)) _draftLegs = null;
            if (!StillOwned(_draftCore)) _draftCore = null;

            GUI.Label(new Rect(leftRect.x + 12f, leftRect.y + 8f, leftRect.width - 24f, 22f),
                TitanL10n.L2("龙门架空闲中 · 组装新泰坦机甲", "Gantry Idle · Assemble New Titan Mech"), _stLblSection);
            GUI.Label(new Rect(leftRect.x + 12f, leftRect.y + 32f, leftRect.width - 24f, 32f),
                TitanL10n.L2("可将已有泰坦走入龙门架停靠改装；或点击下方槽位，从右侧选择【躯干 + 下肢 + 炉心】从零组装：", "Walk an existing Titan into the gantry to refit, or pick [Torso + Legs + Core] from the right to build one:"),
                _stLblMuted);

            TitanSlotType[] slots = new[]
            {
                TitanSlotType.Torso, TitanSlotType.Legs, TitanSlotType.Core, TitanSlotType.RightArm, TitanSlotType.LeftShoulder
            };
            TitanOwnedItemRef GetDraft(TitanSlotType s)
            {
                switch (s)
                {
                    case TitanSlotType.Torso: return _draftTorso;
                    case TitanSlotType.Legs: return _draftLegs;
                    case TitanSlotType.Core: return _draftCore;
                    case TitanSlotType.RightArm: return _draftRightArm;
                    case TitanSlotType.LeftShoulder: return _draftLeftShoulder;
                    default: return null;
                }
            }
            void SetDraft(TitanSlotType s, TitanOwnedItemRef v)
            {
                switch (s)
                {
                    case TitanSlotType.Torso: _draftTorso = v; break;
                    case TitanSlotType.Legs: _draftLegs = v; break;
                    case TitanSlotType.Core: _draftCore = v; break;
                    case TitanSlotType.RightArm: _draftRightArm = v; break;
                    case TitanSlotType.LeftShoulder: _draftLeftShoulder = v; break;
                }
            }

            float listTop = leftRect.y + 68f;
            float bottomBtnsH = 48f;
            float availListH = Mathf.Max(220f, leftRect.yMax - bottomBtnsH - listTop);
            float rowStride = Mathf.Min(78f, Mathf.Floor((availListH - 4f) / 5f));
            float slotRowH = Mathf.Max(54f, rowStride - 6f);

            for (int i = 0; i < slots.Length; i++)
            {
                var sl = slots[i];
                bool req = (sl == TitanSlotType.Torso || sl == TitanSlotType.Legs || sl == TitanSlotType.Core);
                var cur = GetDraft(sl);
                bool sel = _selectedInstallSlot == sl;
                var rr = new Rect(leftRect.x + 10f, listTop + i * rowStride, leftRect.width - 20f, slotRowH);

                DrawBorderedBox(rr, sel ? _stSlotSelBg : _stCardAltBg, sel ? _stBorderAmber : _stBorder,
                    sel ? 3f : 0f, sel ? _stAccentAmber : null);

                TitanPartDef pdef = (cur != null && TitanModularCatalog.PartsByItemId.TryGetValue(cur.ItemId, out var d)) ? d : null;
                float rightBtnZoneW = cur != null ? 124f : 86f;

                Rect hitArea = new Rect(rr.x + 4f, rr.y + 2f, rr.width - rightBtnZoneW - 6f, rr.height - 4f);
                if (GUI.Button(hitArea, "", _stBtnGhost))
                {
                    _selectedInstallSlot = sl;
                    _emptyRightRowOffset = 0;
                }

                float iconSz = Mathf.Min(50f, rr.height - 14f);
                DrawAspectIcon(new Rect(rr.x + 8f, rr.y + (rr.height - iconSz) * 0.5f, iconSz, iconSz),
                    pdef?.IconSprite, ShortSlotBadge(sl));

                int slotAvail = 0;
                for (int k = 0; k < ownedParts.Count; k++)
                {
                    if (TitanModularCatalog.PartsByItemId.TryGetValue(ownedParts[k].ItemId, out var apd) && apd.Slot == sl)
                        slotAvail++;
                }

                float tx = rr.x + iconSz + 16f;
                float tw = rr.width - iconSz - 16f - rightBtnZoneW - 4f;
                string slotName = TitanModularCatalog.GetSlotNameCn(sl);
                float namePrefixW = Mathf.Min(EstimateTextWidth(slotName + TitanL10n.L2("：", ": "), 12.6f, 7.2f) + 2f, tw * 0.46f);

                GUI.Label(new Rect(tx, rr.y + 8f, namePrefixW, 20f), slotName + TitanL10n.L2("：", ": "), _stLblWarn);

                string stateText = pdef != null
                    ? TitanModularCatalog.GetPartDisplayName(pdef)
                    : (req ? TitanL10n.L2("[必选 · 点此选配]", "[Required · Select]") : TitanL10n.L2("[可选武装]", "[Optional Weapon]"));
                GUIStyle stateStyle = pdef != null
                    ? _stLblBodySingle
                    : (req ? _stLblDanger : _stLblMutedSingle);
                GUI.Label(new Rect(tx + namePrefixW, rr.y + 8f, Mathf.Max(30f, tw - namePrefixW), 20f),
                    FitSingleLineText(stateText, Mathf.Max(30f, tw - namePrefixW), 13), stateStyle);

                string subLine = pdef != null
                    ? TitanL10n.L2($"已选入 ({cur.SourceLabel}) | 仓库余 {slotAvail} 件", $"Picked ({cur.SourceLabel}) | {slotAvail} left")
                    : (slotAvail > 0
                        ? TitanL10n.L2($"背包/终端可选：{slotAvail} 件（点击右侧放入）", $"Available: {slotAvail} in bags/terminal (select right)")
                        : TitanL10n.L2("当前仓库暂无该部位配件", "No compatible parts in storage"));
                GUI.Label(new Rect(tx, rr.y + 30f, tw, 20f), FitSingleLineText(subLine, tw, 12),
                    pdef != null ? _stLblCyan : (slotAvail > 0 ? _stLblGood : _stLblMutedSingle));

                if (pdef != null)
                {
                    string pNm = TitanModularCatalog.GetPartDisplayName(pdef);
                    string pSt = TitanModularCatalog.GetPartDisplayStats(pdef);
                    RegisterHoverTip(rr,
                        $"[{slotName}] {pNm}",
                        TitanL10n.L2($"{subLine} | 占位 {pdef.GridSize.x}×{pdef.GridSize.y}格 | 自重 {pdef.WeightKg:F0}kg", $"{subLine} | Grid {pdef.GridSize.x}x{pdef.GridSize.y} | Weight {pdef.WeightKg:F0}kg"),
                        pSt);
                }
                else
                {
                    RegisterHoverTip(rr,
                        $"[{slotName}] " + (req ? TitanL10n.L2("核心必选槽位", "Required Core Slot") : TitanL10n.L2("可选武装槽位", "Optional Weapon Slot")),
                        subLine,
                        req ? TitanL10n.L2("装配重装泰坦必须装入【躯干座舱】【双足底盘】【动力核心】三件核心模块。", "Required modules for assembly: [Torso], [Legs], and [Power Core].")
                            : TitanL10n.L2("可选装左/右臂武装模块，也可先留空，组装出厂后再随时补装。", "Optional weapon module; can also be left empty and installed later."));
                }

                float btnY = rr.y + (rr.height - 28f) * 0.5f;
                if (cur != null)
                {
                    if (GUI.Button(new Rect(rr.xMax - 118f, btnY, 54f, 28f), sel ? TitanL10n.L2("选配中", "Active") : TitanL10n.L2("换选", "Swap"), sel ? _stBtnActive : _stBtnNormal))
                    {
                        _selectedInstallSlot = sl;
                        _emptyRightRowOffset = 0;
                    }
                    if (GUI.Button(new Rect(rr.xMax - 60f, btnY, 52f, 28f), TitanL10n.L2("清空", "Clear"), _stBtnNormal))
                    {
                        SetDraft(sl, null);
                    }
                }
                else
                {
                    if (GUI.Button(new Rect(rr.xMax - 80f, btnY, 72f, 28f), sel ? TitanL10n.L2("选配中", "Active") : TitanL10n.L2("选配", "Select"), sel ? _stBtnActive : _stBtnNormal))
                    {
                        _selectedInstallSlot = sl;
                        _emptyRightRowOffset = 0;
                    }
                }
            }

            // Bottom anchored livery & assemble row
            float bY = leftRect.yMax - 42f;
            float livW = 166f;
            string livTxt = _draftLiveryId == "obsidian_guard"
                ? TitanL10n.L2("初始涂装：黑曜禁卫", "Livery: Obsidian")
                : TitanL10n.L2("初始涂装：废土绿甲", "Livery: Wasteland");
            if (GUI.Button(new Rect(leftRect.x + 10f, bY, livW, 34f), livTxt, _stBtnNormal))
                _draftLiveryId = _draftLiveryId == "obsidian_guard" ? "wasteland_olive" : "obsidian_guard";

            bool ready = _draftTorso != null && _draftLegs != null && _draftCore != null;
            bool asmPendingNet = TitanNetSync.IsClientAsmPending;
            string asmBtnText = asmPendingNet
                ? TitanL10n.L2("等待房主总装确认…", "Awaiting Host Confirm...")
                : (ready
                    ? TitanL10n.L2("总装下线 · 生成重装泰坦机甲", "Assemble & Roll Out Titan")
                    : TitanL10n.L2("请先选配 [躯干 + 下肢 + 炉心]", "Select [Torso + Legs + Core] First"));
            if (GUI.Button(new Rect(leftRect.x + 16f + livW, bY, leftRect.width - 26f - livW, 34f),
                asmBtnText, (ready && !asmPendingNet) ? _stBtnWarn : _stBtnNormal))
            {
                if (!ready) SetFeedback(TitanL10n.L2("必须先选中【躯干座舱】【双足底盘】【动力核心】三件套才能组装出厂！", "Must select [Torso], [Legs], and [Core] before assembling!"));
                else if (asmPendingNet) SetFeedback(TitanL10n.L2("正在等待房主确认总装请求，请稍候…", "Waiting for host assembly confirmation..."));
                else
                {
                    var spawned = TitanFactoryManager.AssembleNewMechOnFactory(
                        _activeFactory, _draftTorso, _draftLegs, _draftCore, _draftRightArm, _draftLeftShoulder, _draftLiveryId);
                    if (spawned != null)
                    {
                        _draftTorso = _draftLegs = _draftCore = _draftRightArm = _draftLeftShoulder = null;
                        SetFeedback(TitanL10n.L2("新机甲已在龙门架中央完成总装！", "New Titan Mech assembled in the gantry!"));
                    }
                    else if (TitanNetSync.IsClientOnly() && TitanNetSync.IsClientAsmPending)
                    {
                        SetFeedback(TitanL10n.L2("已向房主发送总装请求，等待确认…", "Assembly request sent to host, awaiting confirmation..."));
                    }
                    else
                    {
                        SetFeedback(TitanL10n.L2("组装失败：部分所选配件已不在背包或终端仓内。", "Assembly failed: some selected parts are missing from bags/terminal."));
                    }
                }
            }

            // Right column: candidate owned parts for _selectedInstallSlot
            var filtered = new List<TitanOwnedItemRef>();
            for (int i = 0; i < ownedParts.Count; i++)
            {
                if (TitanModularCatalog.PartsByItemId.TryGetValue(ownedParts[i].ItemId, out var pd) && pd.Slot == _selectedInstallSlot)
                    filtered.Add(ownedParts[i]);
            }

            GUI.Label(new Rect(rightRect.x + 12f, rightRect.y + 8f, rightRect.width - 132f, 22f),
                TitanL10n.L2($"从背包 / 智能终端挑选部件：{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}", $"Pick Part from Storage: {TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}"), _stLblSection);
            GUI.Label(new Rect(rightRect.xMax - 116f, rightRect.y + 8f, 104f, 22f),
                TitanL10n.L2($"可用 {filtered.Count} 件", $"{filtered.Count} Ready"), filtered.Count > 0 ? _stLblRightCyan : _stLblRightMuted);

            if (filtered.Count == 0)
            {
                GUI.Label(new Rect(rightRect.x + 16f, rightRect.y + 46f, rightRect.width - 32f, 72f),
                    TitanL10n.L2("背包、智能终端及周围储物箱中暂未检测到该部位配件。\n请确认箱子未上锁且处于终端 10m / 龙门架 12m 范围内，或前往【3. 部件与弹药锻造】现造！", "No compatible parts found in bags, AE terminal, or nearby containers.\nEnsure containers are unlocked within 10m AE / 12m gantry, or craft in Tab [3. Forge]!"),
                    _stLblMuted);
                return;
            }

            Rect rListArea = new Rect(rightRect.x + 8f, rightRect.y + 36f, rightRect.width - 16f, rightRect.height - 64f);
            float cardH = 82f;
            float cardStride = 88f;
            int visCards = Mathf.Max(1, Mathf.FloorToInt((rListArea.height + 6f) / cardStride));
            HandleManualScroll(rListArea, ref _emptyRightRowOffset, filtered.Count, visCards);

            bool needBar = filtered.Count > visCards;
            float cw = rListArea.width - (needBar ? 12f : 0f);
            var curDraft = GetDraft(_selectedInstallSlot);
            int cEnd = Math.Min(filtered.Count, _emptyRightRowOffset + visCards);

            for (int k = 0; k < cEnd - _emptyRightRowOffset; k++)
            {
                var ore = filtered[_emptyRightRowOffset + k];
                if (!TitanModularCatalog.PartsByItemId.TryGetValue(ore.ItemId, out var pd)) continue;
                bool isPicked = curDraft != null && curDraft.Item != null && ore.Item != null && curDraft.Item.Pointer == ore.Item.Pointer;
                var cr = new Rect(rListArea.x, rListArea.y + k * cardStride, cw, cardH);

                DrawBorderedBox(cr, isPicked ? _stSlotSelBg : _stCardAltBg, isPicked ? _stBorderAmber : _stBorder,
                    isPicked ? 3f : 0f, isPicked ? _stAccentGreen : null);

                DrawAspectIcon(new Rect(cr.x + 8f, cr.y + 11f, 60f, 60f), pd.IconSprite, ShortSlotBadge(pd.Slot));

                float tx = cr.x + 76f;
                float tw = cr.width - 76f - 96f;
                string extra = pd.Slot == TitanSlotType.Torso ? TitanL10n.L2($" | 完好度 {ore.RemainingOrPct}%", $" | Cond {ore.RemainingOrPct}%") : "";
                string subInfo = TitanL10n.L2($"来源：{ore.SourceLabel}{extra}", $"From: {ore.SourceLabel}{extra}");
                string pdNm = TitanModularCatalog.GetPartDisplayName(pd);
                string pdSt = TitanModularCatalog.GetPartDisplayStats(pd);
                GUI.Label(new Rect(tx, cr.y + 7f, tw, 20f), FitSingleLineText(pdNm, tw, 13), _stLblBodySingle);
                GUI.Label(new Rect(tx, cr.y + 27f, tw, 18f), FitSingleLineText(subInfo, tw, 12), _stLblCyan);
                GUI.Label(new Rect(tx, cr.y + 47f, tw, 20f), FitSingleLineText(pdSt, tw, 12), _stLblMutedSingle);

                RegisterHoverTip(cr,
                    $"[{TitanModularCatalog.GetSlotNameCn(pd.Slot)}] {pdNm}",
                    TitanL10n.L2($"{subInfo} | 占位 {pd.GridSize.x}×{pd.GridSize.y}格 | 自重 {pd.WeightKg:F0}kg", $"{subInfo} | Grid {pd.GridSize.x}x{pd.GridSize.y} | Weight {pd.WeightKg:F0}kg"),
                    pdSt);

                if (GUI.Button(new Rect(cr.xMax - 88f, cr.y + 24f, 80f, 34f), isPicked ? TitanL10n.L2("已选中", "Picked") : TitanL10n.L2("选入槽位", "Select"), isPicked ? _stBtnWarn : _stBtnActive))
                {
                    SetDraft(_selectedInstallSlot, ore);
                    SetFeedback(TitanL10n.L2($"已为【{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}】选入：{pdNm}", $"Selected [{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}]: {pdNm}"));
                }
            }
            if (needBar)
                DrawVerticalScrollBar(rListArea, _emptyRightRowOffset, visCards, filtered.Count);

            GUI.Label(new Rect(rightRect.x + 12f, rightRect.yMax - 24f, rightRect.width - 24f, 18f),
                needBar
                    ? TitanL10n.L2($"显示第 {_emptyRightRowOffset + 1}-{cEnd} / 共 {filtered.Count} 件（鼠标滚轮翻页）", $"Showing {_emptyRightRowOffset + 1}-{cEnd} of {filtered.Count} (Mouse Wheel to scroll)")
                    : TitanL10n.L2($"共检测到 {filtered.Count} 件可用部件，点击右侧按钮装入左侧槽位", $"{filtered.Count} compatible part(s) found; select one on the right"),
                _stLblMutedSingle);
        }

        private static void UnloadSlotToPlayer(TitanMechAttachment mech, TitanSlotType slot)
        {
            var loadout = mech.Loadout;
            string curId = loadout.GetPartIdForSlot(slot);
            if (string.IsNullOrEmpty(curId)) return;

            float ratio = mech.MaxHullHp > 1f ? Mathf.Clamp01(mech.CurrentHullHp / mech.MaxHullHp) : 1f;
            var item = TitanModularCatalog.CreatePartItemData(curId, slot == TitanSlotType.Torso ? ratio : 1f);
            Vector2 dropPos = _activeFactory != null ? (Vector2)_activeFactory.transform.position : (Vector2)mech.Vehicle.transform.position;
            TitanFactoryManager.GiveItemToPlayerSafely(item, dropPos);

            string partNm = TitanModularCatalog.PartsById.TryGetValue(curId, out var pd) ? TitanModularCatalog.GetPartDisplayName(pd) : curId;
            var next = loadout.Clone();
            next.SetPartIdForSlot(slot, "");
            mech.ApplyLoadoutAndRebuild3D(next);
            SetFeedback(TitanL10n.L2($"已卸下 {partNm} 并存入随身背包（满包则放于脚边）。", $"Removed {partNm} and placed in your bag (or at your feet if full)."));
        }

        private static void InstallPartOntoDockedMech(TitanMechAttachment mech, TitanOwnedItemRef newItemRef, TitanPartDef newDef)
        {
            float curHpRatio = mech.MaxHullHp > 1f ? Mathf.Clamp01(mech.CurrentHullHp / mech.MaxHullHp) : 1f;
            float newHpRatio = newDef.Slot == TitanSlotType.Torso ? TitanModularCatalog.GetTorsoHpRatio(newItemRef.Item) : curHpRatio;

            if (!TitanFactoryManager.RemoveSpecificItem(newItemRef))
            {
                SetFeedback(TitanL10n.L2("更换失败：未能扣除选中的配件物品。", "Swap failed: could not consume selected part item."));
                return;
            }

            var next = mech.Loadout.Clone();
            string oldId = next.GetPartIdForSlot(newDef.Slot);
            if (!string.IsNullOrEmpty(oldId))
            {
                var oldItem = TitanModularCatalog.CreatePartItemData(oldId, newDef.Slot == TitanSlotType.Torso ? curHpRatio : 1f);
                Vector2 dropPos = _activeFactory != null ? (Vector2)_activeFactory.transform.position : (Vector2)mech.Vehicle.transform.position;
                TitanFactoryManager.GiveItemToPlayerSafely(oldItem, dropPos);
            }

            next.SetPartIdForSlot(newDef.Slot, newDef.Id);
            mech.ApplyLoadoutAndRebuild3D(next, newDef.Slot == TitanSlotType.Torso ? newHpRatio : (float?)null);
            SetFeedback(TitanL10n.L2($"已换装【{TitanModularCatalog.GetPartDisplayName(newDef)}】并实时同步 3D 骨架与属性！", $"Equipped [{TitanModularCatalog.GetPartDisplayName(newDef)}] & synced 3D rig/stats!"));
        }

        private static void TryRepairDockedMech(TitanMechAttachment mech, List<InventoryData> invs)
        {
            var counts = TitanFactoryManager.CountMaterialsInInventories(invs);
            int ironId = 8;
            var resolved = TitanModularCatalog.ResolveIngredients(new[]
            {
                new TitanMatReqSpec { VanillaPreferredId = 8, VanillaCnKeywords = new[] { "铁块", "金属板材" }, VanillaEnKeywords = new[] { "Iron" }, VanillaCount = 6, LabelCn = TitanL10n.L2("铁块", "Iron Ingot") }
            });
            if (resolved.Count > 0) ironId = resolved[0].ItemId;
            counts.TryGetValue(ironId, out int have);
            int need = 6;
            if (have < need)
            {
                SetFeedback(TitanL10n.L2(
                    $"电弧维修需要 {(resolved.Count > 0 ? resolved[0].Name : "金属材料")} x{need}（当前共有 {have}）。",
                    $"Arc repair requires {(resolved.Count > 0 ? resolved[0].Name : "Metal")} x{need} (have {have})."));
                return;
            }
            if (!TitanFactoryManager.ConsumeIngredients(invs, resolved))
            {
                SetFeedback(TitanL10n.L2("维修扣料失败，请检查材料是否在随身、终端或周围容器内。", "Failed to consume repair materials. Check bags, terminal, or nearby containers."));
                return;
            }
            float add = mech.MaxHullHp * 0.25f;
            mech.SetHullHpAndPersist(Mathf.Min(mech.MaxHullHp, mech.CurrentHullHp + add));
            TitanNetSync.BroadcastMutation(mech);
            SetFeedback(TitanL10n.L2($"电弧焊接完成！机甲恢复 {add:F0} 点装甲。", $"Arc welding complete! Restored {add:F0} hull armor."));
        }

        // ---------------------------------------------------------------------
        // SANDBOX FREE BUILDER (ZedDevToolkit Test Panel)
        // ---------------------------------------------------------------------

        private static string GetSandboxSlotPartId(TitanSlotType slot)
        {
            switch (slot)
            {
                case TitanSlotType.Torso: return _sbTorsoId;
                case TitanSlotType.RightArm: return _sbRightArmId;
                case TitanSlotType.LeftShoulder: return _sbLeftShoulderId;
                case TitanSlotType.Legs: return _sbLegsId;
                case TitanSlotType.Core: return _sbCoreId;
                default: return null;
            }
        }

        private static void SetSandboxSlotPartId(TitanSlotType slot, string partId)
        {
            switch (slot)
            {
                case TitanSlotType.Torso:
                    if (!string.IsNullOrEmpty(partId)) _sbTorsoId = partId;
                    break;
                case TitanSlotType.RightArm:
                    _sbRightArmId = partId ?? "";
                    break;
                case TitanSlotType.LeftShoulder:
                    _sbLeftShoulderId = partId ?? "";
                    break;
                case TitanSlotType.Legs:
                    if (!string.IsNullOrEmpty(partId)) _sbLegsId = partId;
                    break;
                case TitanSlotType.Core:
                    if (!string.IsNullOrEmpty(partId)) _sbCoreId = partId;
                    break;
            }
        }

        private static TitanLoadoutState BuildSandboxLoadout(bool withFullAmmo)
        {
            var st = new TitanLoadoutState
            {
                LiveryId = _sbLiveryId == "obsidian_guard" ? "obsidian_guard" : "wasteland_olive",
                TorsoId = string.IsNullOrEmpty(_sbTorsoId) ? "torso_standard" : _sbTorsoId,
                RightArmId = _sbRightArmId ?? "",
                LeftShoulderId = _sbLeftShoulderId ?? "",
                LegsId = string.IsNullOrEmpty(_sbLegsId) ? "legs_hydraulic" : _sbLegsId,
                CoreId = string.IsNullOrEmpty(_sbCoreId) ? "core_diesel" : _sbCoreId,
            };

            if (withFullAmmo)
            {
                int cap = st.MaxAmmoCrateSlots;
                string prim = TitanModularCatalog.GetPrimaryAmmoIdForArm(st.RightArmId);
                string sec = TitanModularCatalog.GetSecondaryAmmoIdForShoulder(st.LeftShoulderId);

                if (!string.IsNullOrEmpty(prim) && TitanModularCatalog.AmmosById.TryGetValue(prim, out var pDef))
                {
                    int primCrates = !string.IsNullOrEmpty(sec) ? cap / 2 : cap;
                    for (int i = 0; i < primCrates && st.AmmoRack.Count < cap; i++)
                    {
                        st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = pDef.Id, Remaining = pDef.Capacity });
                    }
                }
                if (!string.IsNullOrEmpty(sec) && TitanModularCatalog.AmmosById.TryGetValue(sec, out var sDef))
                {
                    while (st.AmmoRack.Count < cap)
                    {
                        st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = sDef.Id, Remaining = sDef.Capacity });
                    }
                }
            }
            return st;
        }

        private static void ApplySandboxRandomMix()
        {
            string PickRandom(TitanSlotType slot)
            {
                var pool = new List<string>(8);
                for (int i = 0; i < TitanModularCatalog.AllParts.Count; i++)
                {
                    var p = TitanModularCatalog.AllParts[i];
                    if (p != null && p.Slot == slot) pool.Add(p.Id);
                }
                if (pool.Count == 0) return "";
                return pool[UnityEngine.Random.Range(0, pool.Count)];
            }

            _sbTorsoId = PickRandom(TitanSlotType.Torso);
            _sbRightArmId = PickRandom(TitanSlotType.RightArm);
            _sbLeftShoulderId = PickRandom(TitanSlotType.LeftShoulder);
            _sbLegsId = PickRandom(TitanSlotType.Legs);
            _sbCoreId = PickRandom(TitanSlotType.Core);
            _sbLiveryId = UnityEngine.Random.Range(0, 2) == 0 ? "wasteland_olive" : "obsidian_guard";
            SetFeedback(TitanL10n.L2("已随机混搭全套 5 部位模块与涂装！", "Randomized all 5 modular slots & livery!"));
        }

        private static void DrawSandboxBuilderBody(Rect area, HumanCharacterController player)
        {
            TitanModularCatalog.EnsureItemsInjected();

            // Top preset toolbar
            float presetH = 40f;
            Rect presetBar = new Rect(area.x, area.y, area.width, presetH);
            DrawBorderedBox(presetBar, _stCardBg, _stBorder);

            GUI.Label(new Rect(presetBar.x + 10f, presetBar.y + 9f, 76f, 22f), TitanL10n.L2("流派预设:", "Presets:"), _stLblSection);
            float bx = presetBar.x + 88f;
            float toggleW = 122f;
            float presetAvailW = presetBar.width - 88f - toggleW - 22f;
            float pGap = 6f;
            float pBtnW = Mathf.Floor((presetAvailW - pGap * 3f) / 4f);
            float pBtnY = presetBar.y + 6f;

            if (GUI.Button(new Rect(bx, pBtnY, pBtnW, 28f), TitanL10n.L2("磐石·制式均衡", "Bulwark · Balanced"), _stBtnNormal))
            {
                _sbLiveryId = "wasteland_olive";
                _sbTorsoId = "torso_standard";
                _sbRightArmId = "arm_vulcan";
                _sbLeftShoulderId = "left_grenade";
                _sbLegsId = "legs_hydraulic";
                _sbCoreId = "core_diesel";
                SetFeedback(TitanL10n.L2("已载入【磐石】制式均衡预设。", "Loaded [Bulwark] Balanced Standard preset."));
            }
            if (GUI.Button(new Rect(bx + (pBtnW + pGap), pBtnY, pBtnW, 28f), TitanL10n.L2("夜枭·聚能狙击", "Night Owl · Railgun"), _stBtnNormal))
            {
                _sbLiveryId = "obsidian_guard";
                _sbTorsoId = "torso_recon";
                _sbRightArmId = "arm_railgun";
                _sbLeftShoulderId = "left_swarm";
                _sbLegsId = "legs_thruster";
                _sbCoreId = "core_fusion";
                SetFeedback(TitanL10n.L2("已载入【夜枭】聚能狙击高速预设。", "Loaded [Night Owl] High-Speed Sniper preset."));
            }
            if (GUI.Button(new Rect(bx + (pBtnW + pGap) * 2f, pBtnY, pBtnW, 28f), TitanL10n.L2("破城犀·堡垒防", "Rhino · Siege Shield"), _stBtnNormal))
            {
                _sbLiveryId = "obsidian_guard";
                _sbTorsoId = "torso_fortress";
                _sbRightArmId = "arm_blade";
                _sbLeftShoulderId = "left_emp_shield";
                _sbLegsId = "legs_tracked";
                _sbCoreId = "core_autoloader";
                SetFeedback(TitanL10n.L2("已载入【破城犀】堡垒盾锯预设。", "Loaded [Rhino] Fortress Shield & Saw preset."));
            }
            if (GUI.Button(new Rect(bx + (pBtnW + pGap) * 3f, pBtnY, pBtnW, 28f), TitanL10n.L2("随机混搭一套", "Randomize Build"), _stBtnWarn))
            {
                ApplySandboxRandomMix();
            }

            if (GUI.Button(new Rect(presetBar.xMax - toggleW - 8f, pBtnY, toggleW, 28f),
                _sbAutoFillAmmo ? TitanL10n.L2("携带满弹:开", "Full Ammo: ON") : TitanL10n.L2("携带满弹:关", "Full Ammo: OFF"),
                _sbAutoFillAmmo ? _stBtnActive : _stBtnNormal))
            {
                _sbAutoFillAmmo = !_sbAutoFillAmmo;
            }

            // Dual column main area
            float bodyTop = presetBar.yMax + 8f;
            float bodyH = Mathf.Max(240f, area.yMax - bodyTop);
            float leftW = Mathf.Floor((area.width - 12f) * 0.48f);
            float rightW = area.width - leftW - 12f;
            var leftRect = new Rect(area.x, bodyTop, leftW, bodyH);
            var rightRect = new Rect(area.x + leftW + 12f, bodyTop, rightW, bodyH);

            DrawBorderedBox(leftRect, _stCardBg, _stBorder);
            DrawBorderedBox(rightRect, _stCardBg, _stBorder);

            // LEFT COLUMN: Draft Loadout + Stats + 5 Slots + Spawn/Board Actions
            var previewLoadout = BuildSandboxLoadout(_sbAutoFillAmmo);
            float maxHp = TitanModularCatalog.GetTorsoMaxHp(previewLoadout.TorsoId);
            float maxEnergy = previewLoadout.CoreId == "core_fusion" ? 150f : 100f;
            var cargoSz = TitanModularCatalog.ComputeCargoGridSize(previewLoadout, out _);

            GUI.Label(new Rect(leftRect.x + 12f, leftRect.y + 8f, leftRect.width - 120f, 22f),
                TitanL10n.L2("当前自助拼装方案", "Sandbox Build Plan"), _stLblSection);
            GUI.Label(new Rect(leftRect.xMax - 116f, leftRect.y + 8f, 104f, 22f),
                _sbLiveryId == "obsidian_guard" ? TitanL10n.L2("黑曜禁卫", "Obsidian") : TitanL10n.L2("废土绿甲", "Wasteland"), _stLblRightCyan);

            GUI.Label(new Rect(leftRect.x + 12f, leftRect.y + 30f, leftRect.width - 24f, 20f),
                FitSingleLineText(TitanL10n.L2($"装甲 {maxHp:F0} | 储能 {maxEnergy:F0} | 弹药仓 {previewLoadout.MaxAmmoCrateSlots} 格 | 货舱 {cargoSz.x}x{cargoSz.y}", $"Armor {maxHp:F0} | Core {maxEnergy:F0} | Rack {previewLoadout.MaxAmmoCrateSlots} | Cargo {cargoSz.x}x{cargoSz.y}"), leftRect.width - 24f, 12),
                _stLblGood);

            float actionsH = 74f;
            float slotsTop = leftRect.y + 54f;
            float slotsAvailH = Mathf.Max(180f, (leftRect.yMax - actionsH - 10f) - slotsTop);

            TitanSlotType[] slots = new[]
            {
                TitanSlotType.Torso, TitanSlotType.RightArm, TitanSlotType.LeftShoulder, TitanSlotType.Legs, TitanSlotType.Core
            };
            float slotGap = 5f;
            float slotH = Mathf.Floor((slotsAvailH - slotGap * (slots.Length - 1)) / slots.Length);

            for (int i = 0; i < slots.Length; i++)
            {
                TitanSlotType sl = slots[i];
                bool sel = (_selectedInstallSlot == sl);
                string curId = GetSandboxSlotPartId(sl);
                TitanPartDef curDef = (!string.IsNullOrEmpty(curId) && TitanModularCatalog.PartsById.TryGetValue(curId, out var pd)) ? pd : null;
                bool isReq = (sl == TitanSlotType.Torso || sl == TitanSlotType.Legs || sl == TitanSlotType.Core);

                Rect sr = new Rect(leftRect.x + 10f, slotsTop + i * (slotH + slotGap), leftRect.width - 20f, slotH);
                DrawBorderedBox(sr, sel ? _stSlotSelBg : _stCardAltBg, sel ? _stBorderAmber : _stBorder);

                float iconSz = Mathf.Clamp(slotH - 12f, 34f, 52f);
                DrawAspectIcon(new Rect(sr.x + 8f, sr.y + (sr.height - iconSz) * 0.5f, iconSz, iconSz),
                    curDef?.IconSprite, ShortSlotBadge(sl));

                float btnRightW = !isReq && curDef != null ? 54f : 0f;
                float tx = sr.x + 14f + iconSz;
                float tw = Mathf.Max(60f, sr.width - (tx - sr.x) - btnRightW - 10f);

                string tagStr = isReq ? TitanL10n.L2("[核心]", "[CORE]") : TitanL10n.L2("[选装]", "[OPT]");
                string titleLine = curDef != null
                    ? $"{TitanModularCatalog.GetSlotNameCn(sl)} · {TitanModularCatalog.GetPartDisplayName(curDef)}"
                    : TitanL10n.L2($"{TitanModularCatalog.GetSlotNameCn(sl)} · (未装配 / 空载)", $"{TitanModularCatalog.GetSlotNameCn(sl)} · (Empty / Unarmed)");
                GUI.Label(new Rect(tx, sr.y + 5f, tw, 20f),
                    FitSingleLineText($"{tagStr} {titleLine}", tw, 12), curDef != null ? (sel ? _stLblWarn : _stLblBodySingle) : _stLblMutedSingle);

                string subLine = curDef != null
                    ? TitanModularCatalog.GetPartDisplayStats(curDef)
                    : TitanL10n.L2("点击此行后从右侧选择武器，也可保持空载", "Select this row and pick a weapon on the right, or leave empty");
                GUI.Label(new Rect(tx, sr.y + 25f, tw, 20f),
                    FitSingleLineText(subLine, tw, 11), _stLblMutedSingle);

                if (curDef != null)
                {
                    RegisterHoverTip(sr,
                        $"[{TitanModularCatalog.GetSlotNameCn(sl)}] {TitanModularCatalog.GetPartDisplayName(curDef)}",
                        TitanL10n.L2($"占位 {curDef.GridSize.x}×{curDef.GridSize.y}格 | 自重 {curDef.WeightKg:F0}kg", $"Grid {curDef.GridSize.x}x{curDef.GridSize.y} | Weight {curDef.WeightKg:F0}kg"),
                        TitanModularCatalog.GetPartDisplayStats(curDef));
                }

                Rect rowHit = new Rect(sr.x, sr.y, !isReq && curDef != null ? sr.width - 62f : sr.width, sr.height);
                if (!isReq && curDef != null)
                {
                    if (GUI.Button(new Rect(sr.xMax - 58f, sr.y + (sr.height - 26f) * 0.5f, 50f, 26f), TitanL10n.L2("卸空", "Clear"), _stBtnNormal))
                    {
                        SetSandboxSlotPartId(sl, "");
                        _selectedInstallSlot = sl;
                        _sbRightRowOffset = 0;
                        SetFeedback(TitanL10n.L2($"已清空【{TitanModularCatalog.GetSlotNameCn(sl)}】槽位。", $"Cleared [{TitanModularCatalog.GetSlotNameCn(sl)}] slot."));
                    }
                }
                if (GUI.Button(rowHit, GUIContent.none, _stBtnGhost))
                {
                    _selectedInstallSlot = sl;
                    _sbRightRowOffset = 0;
                }
            }

            // Bottom action buttons in Left Column (Row 1: 3 buttons, Row 2: 2 buttons)
            float actY1 = leftRect.yMax - actionsH - 4f;
            float actY2 = actY1 + 35f;
            float actW = (leftRect.width - 28f) * 0.5f;
            float actW3 = (leftRect.width - 32f) / 3f;

            string sbLivLabel = _sbLiveryId == "obsidian_guard" ? TitanL10n.L2("底色:黑曜", "Livery: Obsidian") : TitanL10n.L2("底色:绿甲", "Livery: Green");
            if (GUI.Button(new Rect(leftRect.x + 10f, actY1, actW3, 30f), sbLivLabel, _stBtnNormal))
            {
                _sbLiveryId = _sbLiveryId == "obsidian_guard" ? "wasteland_olive" : "obsidian_guard";
                SetFeedback(_sbLiveryId == "obsidian_guard"
                    ? TitanL10n.L2("新建默认底色切换为【黑曜禁卫】。", "Default spawn livery set to [Obsidian Guard].")
                    : TitanL10n.L2("新建默认底色切换为【废土绿甲】。", "Default spawn livery set to [Wasteland Olive]."));
            }

            var nearMech = player != null ? TitanMechManager.FindNearestMech(player.transform.position, 10.0f) : null;
            bool nearSeated = nearMech != null && nearMech.Vehicle != null && nearMech.Vehicle.driverCharacterController != null;
            bool canModNear = nearMech != null && !nearSeated;

            if (GUI.Button(new Rect(leftRect.x + 16f + actW3, actY1, actW3, 30f),
                canModNear ? TitanL10n.L2("3D涂装身旁机甲", "3D Paint Nearby") : TitanL10n.L2("涂装(身旁无空机)", "Paint (None Near)"),
                canModNear ? _stBtnActive : _stBtnNormal))
            {
                if (nearMech == null)
                {
                    SetFeedback(TitanL10n.L2("身旁 10 米内没有可涂装的机甲，请先生成一台或走近机甲！", "No Titan Mech within 10m to paint. Spawn one or walk closer!"));
                }
                else if (nearSeated)
                {
                    SetFeedback(TitanL10n.L2("身旁机甲当前有人驾驶，请先下机再进入 3D 涂装工坊！", "Nearby mech is piloted. Disembark before opening 3D Paint Studio!"));
                }
                else
                {
                    var targetMech = nearMech;
                    Close();
                    ClearWorldInputShield();
                    Titan3DPaintStudio.Open(targetMech);
                    return;
                }
            }

            if (GUI.Button(new Rect(leftRect.x + 22f + actW3 * 2f, actY1, actW3, 30f),
                canModNear ? TitanL10n.L2("改造身旁机甲", "Refit Nearby") : TitanL10n.L2("无空机可改", "Refit (None)"),
                canModNear ? _stBtnWarn : _stBtnNormal))
            {
                if (nearMech == null)
                {
                    SetFeedback(TitanL10n.L2("身旁 10 米内没有可改造的机甲，请使用下方【生成在身旁】！", "No Titan Mech within 10m to refit. Use [Spawn Nearby] below!"));
                }
                else if (nearSeated)
                {
                    SetFeedback(TitanL10n.L2("身旁机甲当前有人驾驶，无法原地改装。", "Nearby mech is piloted; cannot refit in place."));
                }
                else
                {
                    var applySt = BuildSandboxLoadout(_sbAutoFillAmmo);
                    if (nearMech.Loadout != null)
                    {
                        applySt.PaintUid = nearMech.Loadout.PaintUid ?? "";
                        applySt.CustomThemeId = nearMech.Loadout.CustomThemeId ?? "";
                        applySt.PaintRealisticShade = nearMech.Loadout.PaintRealisticShade;
                        if (!string.IsNullOrEmpty(applySt.CustomThemeId) &&
                            !string.Equals(applySt.CustomThemeId, "default", StringComparison.Ordinal))
                        {
                            applySt.LiveryId = nearMech.Loadout.LiveryId;
                        }
                    }
                    nearMech.ApplyLoadoutAndRebuild3D(applySt, 1.0f);
                    nearMech.SetHullHpAndPersist(nearMech.MaxHullHp);
                    nearMech.AddReactorFuel(nearMech.MaxReactorFuel);
                    nearMech.CoreEnergy = nearMech.MaxCoreEnergy;
                    TitanNetSync.BroadcastMutation(nearMech);
                    SetFeedback(TitanL10n.L2("已把当前拼装方案实时应用到身旁机甲（保留自定义涂装，满血满能）！", "Applied build plan to nearby mech (custom paint kept, full HP/Energy)!"));
                }
            }

            if (GUI.Button(new Rect(leftRect.x + 10f, actY2, actW, 32f), TitanL10n.L2("生成在身旁", "Spawn Nearby"), _stBtnNormal))
            {
                if (player != null)
                {
                    var st = BuildSandboxLoadout(_sbAutoFillAmmo);
                    Vector2 pos = TitanMechManager.PickClearSpawnPosition(player);
                    int z = player.characterData != null ? player.characterData.zLevel : 0;
                    if (TitanNetSync.IsClientOnly())
                    {
                        TitanNetSync.RequestClientSandboxSpawn(st, pos, z);
                        SetFeedback(TitanL10n.L2("已向房主请求在身旁生成沙盒机甲，请稍候！", "Requested sandbox mech spawn from Host!"));
                    }
                    else
                    {
                        float e = st.CoreId == "core_fusion" ? 150f : 100f;
                        TitanMechManager.SpawnTitanMechWithLoadout(pos, z, st, 1.0f, e);
                        SetFeedback(TitanL10n.L2("新拼装机甲已空投在身旁，可继续拼下一台或走近按 E 驾驶！", "Airdropped new mech nearby! Keep building or press [E] to board."));
                    }
                }
            }

            if (GUI.Button(new Rect(leftRect.x + 18f + actW, actY2, actW, 32f), TitanL10n.L2("拼装并立即登舱", "Spawn & Board Now"), _stBtnActive))
            {
                if (player != null)
                {
                    var st = BuildSandboxLoadout(_sbAutoFillAmmo);
                    Vector2 pos = TitanMechManager.PickClearSpawnPosition(player);
                    int z = player.characterData != null ? player.characterData.zLevel : 0;
                    if (TitanNetSync.IsClientOnly())
                    {
                        TitanNetSync.RequestClientSandboxSpawn(st, pos, z);
                        Close();
                        ClearWorldInputShield();
                        TitanMechManager.ShowToast(TitanL10n.L2("已向房主请求在身旁生成机甲，稍候走近按 E 登舱！", "Requested mech spawn from Host! Approach and press [E] once landed."), true);
                        return;
                    }
                    else
                    {
                        float e = st.CoreId == "core_fusion" ? 150f : 100f;
                        var spawned = TitanMechManager.SpawnTitanMechWithLoadout(pos, z, st, 1.0f, e);
                        Close();
                        ClearWorldInputShield();
                        if (spawned != null)
                        {
                            TitanMechManager.QueueBoardMechImmediate(spawned);
                        }
                        return;
                    }
                }
            }

            // RIGHT COLUMN: All Parts for Selected Slot (free switch, click to equip)
            GUI.Label(new Rect(rightRect.x + 12f, rightRect.y + 8f, rightRect.width - 120f, 22f),
                TitanL10n.L2($"模块选择：{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}", $"Select Module: {TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}"), _stLblSection);

            bool selOptional = _selectedInstallSlot == TitanSlotType.RightArm || _selectedInstallSlot == TitanSlotType.LeftShoulder;
            if (selOptional)
            {
                if (GUI.Button(new Rect(rightRect.xMax - 110f, rightRect.y + 6f, 98f, 24f), TitanL10n.L2("卸空此武器槽", "Empty Slot"), _stBtnNormal))
                {
                    SetSandboxSlotPartId(_selectedInstallSlot, "");
                    SetFeedback(TitanL10n.L2($"已卸空【{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}】槽位。", $"Cleared [{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}] slot."));
                }
            }

            var slotParts = new List<TitanPartDef>(8);
            for (int i = 0; i < TitanModularCatalog.AllParts.Count; i++)
            {
                var p = TitanModularCatalog.AllParts[i];
                if (p != null && p.Slot == _selectedInstallSlot)
                    slotParts.Add(p);
            }

            Rect rListRect = new Rect(rightRect.x + 10f, rightRect.y + 36f, rightRect.width - 20f, rightRect.height - 46f);
            float cardH = 80f;
            float cardGap = 6f;
            int visCards = Mathf.Max(1, Mathf.FloorToInt((rListRect.height + cardGap) / (cardH + cardGap)));
            HandleManualScroll(rListRect, ref _sbRightRowOffset, slotParts.Count, visCards);

            float sbReserve = slotParts.Count > visCards ? 12f : 0f;
            string activePartId = GetSandboxSlotPartId(_selectedInstallSlot);
            int endIdx = Mathf.Min(slotParts.Count, _sbRightRowOffset + visCards);

            for (int idx = _sbRightRowOffset; idx < endIdx; idx++)
            {
                var pd = slotParts[idx];
                int row = idx - _sbRightRowOffset;
                bool equipped = string.Equals(pd.Id, activePartId, StringComparison.Ordinal);

                Rect cr = new Rect(rListRect.x, rListRect.y + row * (cardH + cardGap), rListRect.width - sbReserve, cardH);
                DrawBorderedBox(cr, equipped ? _stSlotSelBg : _stCardAltBg, equipped ? _stBorderAmber : _stBorder);

                DrawAspectIcon(new Rect(cr.x + 8f, cr.y + 10f, 60f, 60f), pd.IconSprite, ShortSlotBadge(pd.Slot));

                float btnW = 78f;
                float cx = cr.x + 76f;
                float cw = Mathf.Max(60f, cr.width - 76f - btnW - 14f);

                string pNm = TitanModularCatalog.GetPartDisplayName(pd);
                string pSt = TitanModularCatalog.GetPartDisplayStats(pd);
                GUI.Label(new Rect(cx, cr.y + 7f, cw, 20f),
                    FitSingleLineText(pNm, cw, 13), equipped ? _stLblWarn : _stLblBodySingle);
                GUI.Label(new Rect(cx, cr.y + 28f, cw, 20f),
                    FitSingleLineText(TitanL10n.L2($"占位 {pd.GridSize.x}x{pd.GridSize.y} | 自重 {pd.WeightKg:F0}kg | 测试免费切换", $"Grid {pd.GridSize.x}x{pd.GridSize.y} | Weight {pd.WeightKg:F0}kg | Free Test Swap"), cw, 11), _stLblCyan);
                GUI.Label(new Rect(cx, cr.y + 49f, cw, 22f),
                    FitSingleLineText(pSt, cw, 11), _stLblMutedSingle);

                RegisterHoverTip(cr,
                    $"[{TitanModularCatalog.GetSlotNameCn(pd.Slot)}] {pNm}",
                    TitanL10n.L2($"占位 {pd.GridSize.x}×{pd.GridSize.y}格 | 自重 {pd.WeightKg:F0}kg | 测试免费切换", $"Grid {pd.GridSize.x}x{pd.GridSize.y} | Weight {pd.WeightKg:F0}kg | Free Test Swap"),
                    pSt);

                if (GUI.Button(new Rect(cr.xMax - btnW - 8f, cr.y + (cr.height - 30f) * 0.5f, btnW, 30f),
                    equipped ? TitanL10n.L2("已装配", "Equipped") : TitanL10n.L2("装入此槽", "Equip"), equipped ? _stBtnActive : _stBtnNormal))
                {
                    SetSandboxSlotPartId(_selectedInstallSlot, pd.Id);
                    SetFeedback(TitanL10n.L2($"已为【{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}】换装：{pNm}", $"Equipped [{TitanModularCatalog.GetSlotNameCn(_selectedInstallSlot)}]: {pNm}"));
                }
            }

            if (slotParts.Count > visCards)
            {
                DrawVerticalScrollBar(rListRect, _sbRightRowOffset, visCards, slotParts.Count);
            }
        }

        // ---------------------------------------------------------------------
        // TAB 2: DEDICATED AMMO & ENERGY RACK (8 / 16 CRATES)
        // ---------------------------------------------------------------------

        private static void DrawAmmoBayTab(Rect area, TitanMechAttachment dockedMech, List<InventoryData> invs)
        {
            float leftW = Mathf.Floor((area.width - 12f) * 0.50f);
            float rightW = area.width - leftW - 12f;
            var leftRect = new Rect(area.x, area.y, leftW, area.height);
            var rightRect = new Rect(area.x + leftW + 12f, area.y, rightW, area.height);

            DrawBorderedBox(leftRect, _stCardBg, _stBorder);
            DrawBorderedBox(rightRect, _stCardBg, _stBorder);

            if (dockedMech == null)
            {
                GUI.Label(new Rect(leftRect.x + 16f, leftRect.y + 24f, leftRect.width - 32f, 60f),
                    TitanL10n.L2("请先将泰坦机甲走入龙门架中心停靠，方可管理专属重型弹药与能源储备区。", "Walk a Titan Mech into the gantry center to manage its heavy ammo & energy bay."), _stLblMuted);
                return;
            }

            var st = dockedMech.Loadout;
            int maxSlots = st.MaxAmmoCrateSlots;
            string reqPrim = TitanModularCatalog.GetPrimaryAmmoIdForArm(st.RightArmId);
            string reqSec = TitanModularCatalog.GetSecondaryAmmoIdForShoulder(st.LeftShoulderId);

            GUI.Label(new Rect(leftRect.x + 12f, leftRect.y + 8f, leftRect.width - 134f, 22f),
                FitSingleLineText(TitanL10n.L2($"机甲专属弹药储备区（已装 {st.AmmoRack.Count} / {maxSlots} 箱）", $"Mech Ammo Rack ({st.AmmoRack.Count} / {maxSlots} crates)"), leftRect.width - 134f, 14), _stLblSection);
            GUI.Label(new Rect(leftRect.xMax - 124f, leftRect.y + 8f, 112f, 22f),
                TitanL10n.L2($"炉心 {dockedMech.CoreEnergy:F0}/{dockedMech.MaxCoreEnergy:F0}", $"Core {dockedMech.CoreEnergy:F0}/{dockedMech.MaxCoreEnergy:F0}"), _stLblRightCyan);

            var ownedCrates = TitanFactoryManager.FindOwnedItems(invs, false, null);

            TitanPartDef rightDef = (!string.IsNullOrEmpty(st.RightArmId) && TitanModularCatalog.PartsById.TryGetValue(st.RightArmId, out var rpd)) ? rpd : null;
            TitanPartDef leftDef = (!string.IsNullOrEmpty(st.LeftShoulderId) && TitanModularCatalog.PartsById.TryGetValue(st.LeftShoulderId, out var lpd)) ? lpd : null;

            int otherFirstIdx = -1;
            int otherCount = 0;
            for (int i = 0; i < st.AmmoRack.Count; i++)
            {
                var e = st.AmmoRack[i];
                if (e == null) continue;
                bool isPrim = !string.IsNullOrEmpty(reqPrim) && string.Equals(e.AmmoId, reqPrim, StringComparison.Ordinal);
                bool isSec = !string.IsNullOrEmpty(reqSec) && string.Equals(e.AmmoId, reqSec, StringComparison.Ordinal);
                if (!isPrim && !isSec)
                {
                    if (otherFirstIdx < 0) otherFirstIdx = i;
                    otherCount++;
                }
            }

            float otherBarH = otherCount > 0 ? 32f : 0f;
            float cardsTop = leftRect.y + 34f;
            float cardsAvailH = Mathf.Max(220f, (leftRect.yMax - otherBarH - 8f) - cardsTop);
            float cardGap = 8f;
            float singleCardH = Mathf.Floor((cardsAvailH - cardGap) * 0.5f);

            var rightArmCard = new Rect(leftRect.x + 8f, cardsTop, leftRect.width - 16f, singleCardH);
            var leftArmCard = new Rect(leftRect.x + 8f, cardsTop + singleCardH + cardGap, leftRect.width - 16f, singleCardH);

            DrawWeaponAmmoCard(
                rightArmCard,
                _stAccentAmber,
                _stBarFillAmber,
                _stLblWarn,
                TitanL10n.L2("右手武器", "Right Arm"),
                TitanL10n.L2("右手", "R-Arm"),
                TitanL10n.L2("右臂", "R-ARM"),
                rightDef,
                reqPrim,
                dockedMech,
                null,
                ownedCrates,
                ref _ammoRightArmRackOffset,
                false,
                false,
                false);

            DrawWeaponAmmoCard(
                leftArmCard,
                _stBarFillCyan,
                _stBarFillCyan,
                _stLblCyan,
                TitanL10n.L2("左手武器", "Left Shoulder"),
                TitanL10n.L2("左手", "L-Pod"),
                TitanL10n.L2("左肩", "L-POD"),
                leftDef,
                reqSec,
                dockedMech,
                null,
                ownedCrates,
                ref _ammoLeftArmRackOffset,
                false,
                false,
                false);

            if (otherCount > 0 && otherFirstIdx >= 0)
            {
                float oy = leftArmCard.yMax + 4f;
                Rect otherRect = new Rect(leftRect.x + 8f, oy, leftRect.width - 16f, 26f);
                DrawBorderedBox(otherRect, _stCardAltBg, _stBorder);
                GUI.Label(new Rect(otherRect.x + 8f, otherRect.y + 4f, otherRect.width - 96f, 18f),
                    FitSingleLineText(TitanL10n.L2($"其他备用口径弹箱：{otherCount} 箱 (占仓位)", $"Other reserve calibers: {otherCount} crate(s)"), otherRect.width - 96f, 12), _stLblMutedSingle);
                if (GUI.Button(new Rect(otherRect.xMax - 84f, otherRect.y + 3f, 78f, 20f), TitanL10n.L2("取出回包", "Eject"), _stBtnNormal))
                {
                    var oe = st.AmmoRack[otherFirstIdx];
                    if (oe != null && TitanModularCatalog.AmmosById.TryGetValue(oe.AmmoId, out var oad))
                    {
                        var crate = TitanModularCatalog.CreateAmmoCrateItemData(oe.AmmoId, oe.Remaining);
                        Vector2 dropPos = GameController.instance?.playerCharacter != null
                            ? (Vector2)GameController.instance.playerCharacter.transform.position
                            : (Vector2)dockedMech.Vehicle.transform.position;
                        TitanFactoryManager.GiveItemToPlayerSafely(crate, dropPos);
                        st.AmmoRack.RemoveAt(otherFirstIdx);
                        dockedMech.MarkLoadoutDirtyAndPersist();
                        TitanNetSync.BroadcastMutation(dockedMech);
                        TitanFactoryManager.NotifyAETerminalSnapshotDirty();
                        _nextUiCacheRefreshAt = 0f;
                        string oNm = TitanModularCatalog.GetAmmoDisplayName(oad);
                        SetFeedback(TitanL10n.L2($"已取出备用 {oNm} ({oe.Remaining}发) 至随身背包。", $"Removed reserve {oNm} ({oe.Remaining} rds) to your bag."));
                    }
                }
            }

            // Right: available heavy ammo crates
            GUI.Label(new Rect(rightRect.x + 12f, rightRect.y + 8f, rightRect.width - 124f, 22f),
                StandaloneAmmoMode
                    ? TitanL10n.L2("可装入弹药箱（随身 + 货舱 + 终端）", "Available Crates (Bag + Cargo + AE)")
                    : TitanL10n.L2("可装入弹药箱（背包 + 智能终端 + 附近箱）", "Available Crates (Bag + AE + Nearby)"),
                _stLblSection);
            GUI.Label(new Rect(rightRect.xMax - 112f, rightRect.y + 8f, 100f, 22f),
                TitanL10n.L2($"可用 {ownedCrates.Count} 箱", $"{ownedCrates.Count} Ready"), ownedCrates.Count > 0 ? _stLblRightCyan : _stLblRightMuted);

            if (ownedCrates.Count == 0)
            {
                GUI.Label(new Rect(rightRect.x + 16f, rightRect.y + 46f, rightRect.width - 32f, 60f),
                    StandaloneAmmoMode
                        ? TitanL10n.L2("当前背包、机甲货舱与终端中没有可用的重型弹药/燃料箱。", "No heavy ammo/fuel crates found in bag, mech cargo, or AE terminal.")
                        : TitanL10n.L2("当前背包、终端及附近容器中没有重型弹药箱，可切到【3. 部件与弹药锻造】制造弹药箱！", "No heavy ammo crates found in bags, AE, or nearby boxes. Craft some in Tab [3. Forge]!"),
                    _stLblMuted);
                return;
            }

            Rect bArea = new Rect(rightRect.x + 8f, rightRect.y + 36f, rightRect.width - 16f, rightRect.height - 64f);
            float crH = 68f;
            float crStride = 74f;
            int visBag = Mathf.Max(1, Mathf.FloorToInt((bArea.height + 6f) / crStride));
            HandleManualScroll(bArea, ref _ammoBagRowOffset, ownedCrates.Count, visBag);

            bool needBagBar = ownedCrates.Count > visBag;
            float bw = bArea.width - (needBagBar ? 12f : 0f);
            int bEnd = Math.Min(ownedCrates.Count, _ammoBagRowOffset + visBag);
            for (int k = 0; k < bEnd - _ammoBagRowOffset; k++)
            {
                var ore = ownedCrates[_ammoBagRowOffset + k];
                if (!TitanModularCatalog.AmmosByItemId.TryGetValue(ore.ItemId, out var ad)) continue;
                var rr = new Rect(bArea.x, bArea.y + k * crStride, bw, crH);
                DrawBorderedBox(rr, _stCardAltBg, _stBorder);

                DrawAspectIcon(new Rect(rr.x + 8f, crH > 60f ? rr.y + 10f : rr.y + 6f, 48f, 48f), ad.IconSprite, TitanL10n.L2("弹箱", "AMMO"));

                bool matchPrim = !string.IsNullOrEmpty(reqPrim) && string.Equals(ad.Id, reqPrim, StringComparison.Ordinal);
                bool matchSec = !string.IsNullOrEmpty(reqSec) && string.Equals(ad.Id, reqSec, StringComparison.Ordinal);
                string tagStr = matchPrim ? TitanL10n.L2("[右手匹配]", "[R-Match]") : (matchSec ? TitanL10n.L2("[左手匹配]", "[L-Match]") : TitanL10n.L2("[备用兼容]", "[Reserve]"));
                GUIStyle tagSt = matchPrim ? _stLblGood : (matchSec ? _stLblCyan : _stLblMutedSingle);

                float tx = rr.x + 64f;
                float tw = rr.width - 64f - 96f;
                float tagW = 74f;
                string adNm = TitanModularCatalog.GetAmmoDisplayName(ad);
                string adDesc = TitanModularCatalog.GetAmmoDisplayDesc(ad);
                GUI.Label(new Rect(tx, rr.y + 8f, tagW, 20f), tagStr, tagSt);
                GUI.Label(new Rect(tx + tagW, rr.y + 8f, Mathf.Max(40f, tw - tagW), 20f), FitSingleLineText(adNm, Mathf.Max(40f, tw - tagW), 13), _stLblBodySingle);
                GUI.Label(new Rect(tx, rr.y + 34f, tw, 20f), FitSingleLineText(TitanL10n.L2($"余量：{ore.RemainingOrPct} / {ad.Capacity} · {ore.SourceLabel}", $"Rem: {ore.RemainingOrPct} / {ad.Capacity} · {ore.SourceLabel}"), tw, 12), _stLblCyan);

                RegisterHoverTip(rr,
                    $"{tagStr} {adNm}",
                    TitanL10n.L2($"余量：{ore.RemainingOrPct} / {ad.Capacity} | 来源：{ore.SourceLabel} | 自重 {ad.WeightKg:F0}kg", $"Rem: {ore.RemainingOrPct} / {ad.Capacity} | From: {ore.SourceLabel} | {ad.WeightKg:F0}kg"),
                    adDesc);

                bool hasSpace = st.AmmoRack.Count < maxSlots;
                if (GUI.Button(new Rect(rr.xMax - 88f, rr.y + 18f, 80f, 32f), hasSpace ? TitanL10n.L2("装入弹药仓", "Load") : TitanL10n.L2("已满", "Full"), hasSpace ? _stBtnWarn : _stBtnNormal))
                {
                    if (!hasSpace)
                    {
                        SetFeedback(TitanL10n.L2($"弹药仓已满 ({maxSlots}/{maxSlots}箱)！换装【重型自动装填与纳米自修背囊】可扩展至 16 箱。", $"Ammo rack full ({maxSlots}/{maxSlots})! Equip Autoloader Core to expand to 16 crates."));
                    }
                    else if (TitanFactoryManager.RemoveSpecificItem(ore))
                    {
                        st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = ad.Id, Remaining = ore.RemainingOrPct });
                        dockedMech.MarkLoadoutDirtyAndPersist();
                        TitanNetSync.BroadcastMutation(dockedMech);
                        TitanFactoryManager.NotifyAETerminalSnapshotDirty();
                        _nextUiCacheRefreshAt = 0f;
                        SetFeedback(TitanL10n.L2($"已装入 {adNm} ({ore.RemainingOrPct} 发)！", $"Loaded {adNm} ({ore.RemainingOrPct} rds)!"));
                        break;
                    }
                }
            }
            if (needBagBar)
                DrawVerticalScrollBar(bArea, _ammoBagRowOffset, visBag, ownedCrates.Count);

            GUI.Label(new Rect(rightRect.x + 12f, rightRect.yMax - 24f, rightRect.width - 24f, 18f),
                needBagBar
                    ? TitanL10n.L2($"显示第 {_ammoBagRowOffset + 1}-{bEnd} / 共 {ownedCrates.Count} 箱（鼠标滚轮翻页）", $"Showing {_ammoBagRowOffset + 1}-{bEnd} of {ownedCrates.Count} crates (Mouse Wheel)")
                    : TitanL10n.L2($"共检测到 {ownedCrates.Count} 箱可用重型弹药/燃油", $"{ownedCrates.Count} heavy ammo/fuel crate(s) detected"),
                _stLblMutedSingle);
        }

        // ---------------------------------------------------------------------
        // TAB 3: CRAFT ALL 17 MODULAR PARTS + 4 HEAVY AMMO CRATES
        // ---------------------------------------------------------------------

        private static void DrawCraftTab(Rect area, TitanFactoryPowerInfo pInfo, List<InventoryData> invs)
        {
            // Filter pills
            string[] labels = {
                TitanL10n.L2("全部(21)", "All (21)"),
                TitanL10n.L2("核心躯干", "Torso"),
                TitanL10n.L2("右臂武器", "Right Arm"),
                TitanL10n.L2("左肩挂架", "Left Pod"),
                TitanL10n.L2("机动下肢", "Legs"),
                TitanL10n.L2("动力炉心", "Core"),
                TitanL10n.L2("重型弹药", "Ammo")
            };
            float fw = (area.width - 36f) / 7f;
            for (int f = 0; f < 7; f++)
            {
                if (GUI.Button(new Rect(area.x + f * (fw + 6f), area.y, fw, 28f), labels[f],
                    (int)_craftFilter == f ? _stBtnActive : _stBtnNormal))
                {
                    _craftFilter = (CraftFilter)f;
                    _craftRowOffset = 0;
                }
            }

            var matCounts = TitanFactoryManager.CountMaterialsInInventories(invs);
            bool powered = pInfo != null && pInfo.IsPowered;

            var cards = new List<(string title, string desc, Sprite icon, Vector2Int size, TitanMatReqSpec[] specs, int outItemId, bool isAmmo, string id)>();
            for (int i = 0; i < TitanModularCatalog.AllParts.Count; i++)
            {
                var p = TitanModularCatalog.AllParts[i];
                bool include = _craftFilter == CraftFilter.All
                    || (_craftFilter == CraftFilter.Torso && p.Slot == TitanSlotType.Torso)
                    || (_craftFilter == CraftFilter.RightArm && p.Slot == TitanSlotType.RightArm)
                    || (_craftFilter == CraftFilter.LeftShoulder && p.Slot == TitanSlotType.LeftShoulder)
                    || (_craftFilter == CraftFilter.Legs && p.Slot == TitanSlotType.Legs)
                    || (_craftFilter == CraftFilter.Core && p.Slot == TitanSlotType.Core);
                if (!include) continue;
                cards.Add(($"[{TitanModularCatalog.GetSlotNameCn(p.Slot)}] {TitanModularCatalog.GetPartDisplayName(p)}", TitanModularCatalog.GetPartDisplayStats(p), p.IconSprite, p.GridSize, p.Recipe, p.RuntimeItemId, false, p.Id));
            }
            if (_craftFilter == CraftFilter.All || _craftFilter == CraftFilter.Ammo)
            {
                for (int i = 0; i < TitanModularCatalog.AllAmmos.Count; i++)
                {
                    var a = TitanModularCatalog.AllAmmos[i];
                    cards.Add((TitanL10n.L2($"[专用弹药] {TitanModularCatalog.GetAmmoDisplayName(a)}", $"[Ammo] {TitanModularCatalog.GetAmmoDisplayName(a)}"), TitanModularCatalog.GetAmmoDisplayDesc(a), a.IconSprite, new Vector2Int(2, 2), a.Recipe, a.RuntimeItemId, true, a.Id));
                }
            }

            var listArea = new Rect(area.x, area.y + 34f, area.width, area.height - 34f);
            DrawBorderedBox(listArea, _stCardBg, _stBorder);

            Rect innerList = new Rect(listArea.x + 8f, listArea.y + 8f, listArea.width - 16f, listArea.height - 34f);
            float rowH = 88f;
            float stride = 94f;
            int visCards = Mathf.Max(1, Mathf.FloorToInt((innerList.height + 6f) / stride));
            HandleManualScroll(innerList, ref _craftRowOffset, cards.Count, visCards);

            bool needBar = cards.Count > visCards;
            float cw = innerList.width - (needBar ? 12f : 0f);
            int cEnd = Math.Min(cards.Count, _craftRowOffset + visCards);

            for (int k = 0; k < cEnd - _craftRowOffset; k++)
            {
                var c = cards[_craftRowOffset + k];
                var cr = new Rect(innerList.x, innerList.y + k * stride, cw, rowH);
                DrawBorderedBox(cr, _stCardAltBg, _stBorder);

                DrawAspectIcon(new Rect(cr.x + 10f, cr.y + 12f, 64f, 64f), c.icon, TitanL10n.L2("图纸", "BP"));

                var ings = TitanModularCatalog.ResolveIngredients(c.specs);
                bool hasMats = TitanFactoryManager.HasAllIngredients(ings, matCounts);
                bool canCraft = powered && hasMats;

                float tx = cr.x + 84f;
                float tw = cr.width - 84f - 126f;

                GUI.Label(new Rect(tx, cr.y + 6f, tw - 76f, 20f), FitSingleLineText(c.title, tw - 76f, 13), _stLblBodySingle);
                GUI.Label(new Rect(tx + tw - 72f, cr.y + 6f, 72f, 20f), TitanL10n.L2($"({c.size.x}×{c.size.y}格)", $"({c.size.x}x{c.size.y})"), _stLblRightMuted);
                GUI.Label(new Rect(tx, cr.y + 30f, tw, 20f), FitSingleLineText(c.desc, tw, 12), _stLblMutedSingle);

                RegisterHoverTip(cr,
                    c.title,
                    TitanL10n.L2($"网格占位 {c.size.x}×{c.size.y} 格 | {(powered ? "电网已就绪" : "需接通基地电网(16m内)")}", $"Grid {c.size.x}x{c.size.y} | {(powered ? "Grid Ready" : "Needs Power Grid (16m)")}"),
                    c.desc);

                // Individually colored materials strip (zero richText!)
                float mx = tx;
                GUI.Label(new Rect(mx, cr.y + 61f, 40f, 20f), TitanL10n.L2("材料:", "Mats:"), _stLblMutedSingle);
                mx += 42f;
                float maxMx = tx + tw;
                for (int m = 0; m < ings.Count && mx < maxMx - 30f; m++)
                {
                    var ing = ings[m];
                    matCounts.TryGetValue(ing.ItemId, out int have);
                    string seg = $"{ing.Name} {have}/{ing.RequiredCount}";
                    float segW = Mathf.Min(maxMx - mx, Mathf.Max(68f, EstimateTextWidth(seg)));
                    GUI.Label(new Rect(mx, cr.y + 61f, segW, 20f), seg, have >= ing.RequiredCount ? _stLblGood : _stLblDanger);
                    mx += segW + 10f;
                }

                string btnText = !powered ? TitanL10n.L2("需接通电网", "No Power") : (hasMats ? TitanL10n.L2("锻造制造", "Craft") : TitanL10n.L2("材料不足", "Low Mats"));
                if (GUI.Button(new Rect(cr.xMax - 116f, cr.y + 25f, 106f, 38f), btnText, canCraft ? _stBtnWarn : _stBtnNormal))
                {
                    if (!powered)
                    {
                        SetFeedback(TitanL10n.L2("锻造失败：重装泰坦总装龙门架需要 16 米内接通基地发电机/蓄电池供电！", "Craft failed: Gantry requires base Generator/Battery power within 16m!"));
                    }
                    else if (!hasMats)
                    {
                        SetFeedback(TitanL10n.L2("锻造失败：背包、智能终端与周围 12m 容器中的材料不足。", "Craft failed: insufficient materials in bags, AE terminal, or 12m containers."));
                    }
                    else if (TitanFactoryManager.ConsumeIngredients(invs, ings))
                    {
                        ItemData produced = c.isAmmo
                            ? TitanModularCatalog.CreateAmmoCrateItemData(c.id, -1)
                            : TitanModularCatalog.CreatePartItemData(c.id, 1f);
                        Vector2 dropPos = _activeFactory != null
                            ? (Vector2)_activeFactory.transform.position
                            : (Vector2)GameController.instance.playerCharacter.transform.position;
                        TitanFactoryManager.GiveItemToPlayerSafely(produced, dropPos);
                        SetFeedback(TitanL10n.L2($"锻造成功！已获得【{c.title}】，存入随身背包。", $"Crafted [{c.title}]! Placed into your bag."));
                    }
                }
            }

            if (needBar)
                DrawVerticalScrollBar(innerList, _craftRowOffset, visCards, cards.Count);

            GUI.Label(new Rect(listArea.x + 12f, listArea.yMax - 22f, listArea.width - 24f, 18f),
                needBar
                    ? TitanL10n.L2($"显示第 {_craftRowOffset + 1}-{cEnd} / 共 {cards.Count} 项蓝图（鼠标滚轮翻页）", $"Showing {_craftRowOffset + 1}-{cEnd} of {cards.Count} blueprints (Mouse Wheel)")
                    : TitanL10n.L2($"当前分类共 {cards.Count} 项锻造蓝图", $"{cards.Count} crafting blueprint(s) in category"),
                _stLblMutedSingle);
        }

        // ---------------------------------------------------------------------
        // INTEGRATED DOCKED AMMO BAY ALONGSIDE VANILLA LOOT INVENTORY PANEL
        // ---------------------------------------------------------------------

        internal static void NotifyItemDragBegin(BasicItemUI ui)
        {
            if (ui == null) return;
            var it = ui.itemdataTemp ?? ui.itemdata;
            if (it == null) return;
            _draggingItemUi = ui;
            _draggingItemData = it;
            _isDraggingItem = true;
        }

        internal static void NotifyItemDragEnd()
        {
            _draggingItemUi = null;
            _draggingItemData = null;
            _isDraggingItem = false;
        }

        internal static bool IsDraggingOverDockedAmmo()
        {
            return _isDraggingItem && _dockedAmmoVisible && !_dockedCollapsed;
        }

        internal static bool TryHandleItemDropOnDockedAmmo(BasicItemUI ui, UnityEngine.EventSystems.PointerEventData ev)
        {
            try
            {
                if (!_dockedAmmoVisible || _dockedCollapsed || _dockedActiveMech == null || ui == null)
                    return false;

                Vector2 guiPt = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                if (!_dockedAmmoRect.Contains(guiPt))
                    return false;

                if (ui.IsMultiDragging)
                {
                    SetFeedback(TitanL10n.L2("批量装弹请直接点击对应武器的【一键填装】按钮！", "Use the weapon's [Load All] button for batch reloading!"));
                    NotifyItemDragEnd();
                    return false;
                }

                ItemData it = ui.itemdataTemp ?? ui.itemdata;
                if (it == null)
                {
                    NotifyItemDragEnd();
                    return false;
                }

                if (ui.drag_icon != null)
                {
                    try { UnityEngine.Object.DestroyImmediate(ui.drag_icon); } catch { }
                    ui.drag_icon = null;
                }

                TitanModularCatalog.EnsureItemsInjected();
                if (!TitanModularCatalog.AmmosByItemId.TryGetValue(it.itemId, out var adef) || adef == null)
                {
                    try { ui.RestoreDraggedItemToSource(); } catch { }
                    try { ui.ClearDragOwnerFlag(); } catch { }
                    try { ui.inventoryPanel?.Refresh(); } catch { }
                    SetFeedback(TitanL10n.L2("仅支持把机甲专用重型弹药/燃油箱拖入此弹药仓！", "Only Titan heavy ammo or fuel crates can be dropped here!"));
                    NotifyItemDragEnd();
                    ArmWorldInputShield(0.28f);
                    return true;
                }

                var st = _dockedActiveMech.Loadout;
                int maxSlots = st.MaxAmmoCrateSlots;
                if (st.AmmoRack.Count >= maxSlots)
                {
                    try { ui.RestoreDraggedItemToSource(); } catch { }
                    try { ui.ClearDragOwnerFlag(); } catch { }
                    try { ui.inventoryPanel?.Refresh(); } catch { }
                    SetFeedback(TitanL10n.L2($"弹药仓已满 ({st.AmmoRack.Count}/{maxSlots})，已退回原位！", $"Ammo rack full ({st.AmmoRack.Count}/{maxSlots}); returned crate!"));
                    NotifyItemDragEnd();
                    ArmWorldInputShield(0.28f);
                    return true;
                }

                int rem = TitanModularCatalog.GetCrateAmmoRemaining(it);
                if (rem <= 0)
                {
                    try { ui.RestoreDraggedItemToSource(); } catch { }
                    try { ui.ClearDragOwnerFlag(); } catch { }
                    try { ui.inventoryPanel?.Refresh(); } catch { }
                    SetFeedback(TitanL10n.L2("该弹药箱已耗尽为空箱，已退回原位！", "Crate is empty; returned!"));
                    NotifyItemDragEnd();
                    ArmWorldInputShield(0.28f);
                    return true;
                }

                // Commit 1-in-1-out crate load into mech ammo rack
                st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = adef.Id, Remaining = rem });
                _dockedActiveMech.MarkLoadoutDirtyAndPersist();
                _dockedActiveMech.SyncDynamicCargoSize(false);
                TitanNetSync.BroadcastMutation(_dockedActiveMech);
                _dockedCacheNextAt = 0f;

                try { ui.draggingGroupMembers?.Clear(); } catch { }
                try { ui.itemdataTemp = null; } catch { }
                try { ui.ClearDragOwnerFlag(); } catch { }

                InventoryData srcInv = BasicItemUI.dragDropSourceInventory;
                InventoryData panelInv = ui.inventoryPanel != null ? ui.inventoryPanel.inventoryData : null;
                if (srcInv != null)
                {
                    TitanFactoryManager.NotifyInventoryMutated(srcInv, it, false);
                }
                if (panelInv != null && (srcInv == null || panelInv.Pointer != srcInv.Pointer))
                {
                    TitanFactoryManager.NotifyInventoryMutated(panelInv, it, false);
                }
                if (srcInv == null && panelInv == null)
                {
                    TitanFactoryManager.NotifyAETerminalSnapshotDirty();
                }

                try { ui.inventoryPanel?.Refresh(); } catch { }
                try { LootInventoryPanel._instance?.Refresh(); } catch { }

                string reqPrim = TitanModularCatalog.GetPrimaryAmmoIdForArm(st.RightArmId);
                string reqSec = TitanModularCatalog.GetSecondaryAmmoIdForShoulder(st.LeftShoulderId);
                string adNm = TitanModularCatalog.GetAmmoDisplayName(adef);
                if (string.Equals(adef.Id, reqPrim, StringComparison.Ordinal))
                    SetFeedback(TitanL10n.L2($"已拖入【右手武器】弹仓：{adNm} ({rem}发)", $"Loaded into [Right Arm]: {adNm} ({rem})"));
                else if (string.Equals(adef.Id, reqSec, StringComparison.Ordinal))
                    SetFeedback(TitanL10n.L2($"已拖入【左手武器】弹仓：{adNm} ({rem}发)", $"Loaded into [Left Pod]: {adNm} ({rem})"));
                else
                    SetFeedback(TitanL10n.L2($"已拖入备弹架：{adNm} ({rem}发)", $"Loaded into reserve rack: {adNm} ({rem})"));

                NotifyItemDragEnd();
                ArmWorldInputShield(0.28f);
                return true;
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogError("拖拽装弹异常: " + ex.Message);
                NotifyItemDragEnd();
                return false;
            }
        }

        private static bool TryGetRectTransformGuiRect(RectTransform rt, out Rect r)
        {
            r = new Rect(0f, 0f, 0f, 0f);
            if (rt == null) return false;
            try
            {
                if (_cornerBuf == null || _cornerBuf.Length < 4)
                    _cornerBuf = new Il2CppStructArray<Vector3>(4);
                rt.GetWorldCorners(_cornerBuf);

                IntPtr ptr = rt.Pointer;
                if (!_canvasByRtPtr.TryGetValue(ptr, out var canvas) || canvas == null)
                {
                    if (_canvasByRtPtr.Count > 128) _canvasByRtPtr.Clear();
                    canvas = rt.GetComponentInParent<Canvas>();
                    if (canvas != null) _canvasByRtPtr[ptr] = canvas;
                }
                Camera cam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay) ? canvas.worldCamera : null;

                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                for (int i = 0; i < 4; i++)
                {
                    Vector2 sp = RectTransformUtility.WorldToScreenPoint(cam, _cornerBuf[i]);
                    minX = Mathf.Min(minX, sp.x); maxX = Mathf.Max(maxX, sp.x);
                    minY = Mathf.Min(minY, sp.y); maxY = Mathf.Max(maxY, sp.y);
                }
                if (maxX - minX < 24f || maxY - minY < 24f) return false;
                r = Rect.MinMaxRect(minX, Screen.height - maxY, maxX, Screen.height - minY);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool TryGetLootPanelVisualRect(LootInventoryPanel lp, out Rect r)
        {
            r = new Rect(0f, 0f, 0f, 0f);
            if (lp == null) return false;

            Rect a = default;
            bool okA = lp.rectTransform != null && TryGetRectTransformGuiRect(lp.rectTransform, out a);
            if (okA && (a.width > Screen.width * 0.72f || a.xMax > Screen.width * 0.96f))
            {
                okA = false;
            }

            Rect b = default;
            bool okB = false;
            try
            {
                var gsv = lp.gridScrollView;
                RectTransform g = (gsv != null && gsv.scrollingFlag && gsv.Viewport != null) ? gsv.Viewport : lp.itemUIParent;
                if (g != null && TryGetRectTransformGuiRect(g, out b))
                {
                    if (b.width <= Screen.width * 0.85f && b.height <= Screen.height * 1.4f)
                        okB = true;
                }
            }
            catch { okB = false; }

            if (okA && okB)
            {
                r = Rect.MinMaxRect(Mathf.Min(a.xMin, b.xMin), Mathf.Min(a.yMin, b.yMin), Mathf.Max(a.xMax, b.xMax), Mathf.Max(a.yMax, b.yMax));
                return true;
            }
            if (okA)
            {
                r = a;
                return true;
            }
            if (okB)
            {
                r = Rect.MinMaxRect(b.xMin - 12f, b.yMin - 38f, b.xMax + 14f, b.yMax + 44f);
                return true;
            }
            return false;
        }

        private static List<TitanOwnedItemRef> CollectPlayerAndTrunkCrates(TitanMechAttachment mech)
        {
            var result = new List<TitanOwnedItemRef>(12);
            TitanModularCatalog.EnsureItemsInjected();
            var seen = new HashSet<IntPtr>();

            void ScanInv(InventoryData inv, string label, int depth)
            {
                if (inv == null || inv.itemList == null || inv.isLocked || !seen.Add(inv.Pointer)) return;
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0 || TitanFactoryManager.IsItemLockedByMod(it)) continue;
                    if (depth < 2 && it.inventoryData != null && it.inventoryData.itemList != null && it.inventoryData.itemList.Count > 0 && !it.inventoryData.isLocked)
                    {
                        string innerTag = TitanL10n.L2("·包内", " (Bag)");
                        string subLbl = label.EndsWith(innerTag, StringComparison.Ordinal) ? label : label + innerTag;
                        ScanInv(it.inventoryData, subLbl, depth + 1);
                    }
                    if (!TitanModularCatalog.AmmosByItemId.TryGetValue(it.itemId, out var adef) || adef == null) continue;
                    int rem = TitanModularCatalog.GetCrateAmmoRemaining(it);
                    if (rem <= 0) continue;
                    result.Add(new TitanOwnedItemRef
                    {
                        Item = it,
                        OwnerInventory = inv,
                        ItemId = it.itemId,
                        RemainingOrPct = rem,
                        SourceLabel = label,
                    });
                }
            }

            var playerData = GameController.instance?.playerCharacter?.characterData;
            if (playerData != null)
            {
                var carried = playerData.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++)
                        ScanInv(carried[i], i == 0 ? TitanL10n.L2("随身", "Inventory") : TitanL10n.L2("随身包", "Backpack"), 0);
                }
            }

            var trunkInv = mech?.Vehicle?.vehicleData?.inventoryData;
            if (trunkInv != null)
                ScanInv(trunkInv, TitanL10n.L2("机甲货舱", "Mech Cargo"), 0);

            TitanFactoryManager.CollectAETerminalInventories(null, (inv, lbl) => ScanInv(inv, lbl, 0));

            try
            {
                var nearbyInvs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(nearbyInvs);
                for (int i = 0; i < nearbyInvs.Count; i++)
                    ScanInv(nearbyInvs[i], TitanL10n.L2("终端·附近箱", "Nearby Crate"), 0);
            }
            catch { }

            return result;
        }

        private static bool ReturnCrateToPlayerOrTrunk(ItemData crate, InventoryData trunkInv, Vector2 dropPos, out string destLabel)
        {
            destLabel = TitanL10n.L2("随身背包", "Bag");
            if (crate == null) return false;
            var gc = GameController.instance;
            if (gc != null)
            {
                try
                {
                    if (gc.AddItemToPlayer(crate, true))
                        return true;
                }
                catch { }
            }
            if (trunkInv != null)
            {
                try
                {
                    bool partial = false;
                    if (trunkInv.TryAddItem(crate, out partial, true, false) && !partial)
                    {
                        trunkInv.onChangeAction?.Invoke(trunkInv);
                        destLabel = TitanL10n.L2("机甲货舱", "Mech Cargo");
                        return true;
                    }
                }
                catch { }
            }
            if (gc != null)
            {
                try
                {
                    int z = gc.playerCharacter?.characterData != null ? gc.playerCharacter.characterData.zLevel : 0;
                    gc.DropItem(crate, dropPos, 0f, 0f, false, 0f, (sbyte)z, 0);
                    destLabel = TitanL10n.L2("脚边地面", "Ground");
                    return true;
                }
                catch { }
            }
            return false;
        }

        private static string GetWeaponCaliberSubline(TitanPartDef weaponDef, TitanAmmoDef reqAmmoDef)
        {
            if (weaponDef == null) return "";
            switch (weaponDef.Id)
            {
                case "arm_vulcan": return TitanL10n.L2("30mm弹链 · 单发520×4极速扫射", "30mm Belt · 520x4 Rapid Fire");
                case "arm_railgun": return TitanL10n.L2("105mm穿甲弹 · +14能量/发(4800伤)", "105mm APFSDS · +14 Energy (4800 DMG)");
                case "arm_flamer": return TitanL10n.L2("高压铝热燃料 · 扇形9.5m熔甲", "Thermite Fuel · 9.5m Cone Melt");
                case "left_grenade": return TitanL10n.L2("60mm弹匣 · 每次耗6发 / 6联高爆", "60mm Mag · 6 rds/salvo · 6x HE");
                case "left_acid_mortar": return TitanL10n.L2("60mm弹匣 · 每次耗4发 / +45%易伤", "60mm Mag · 4 rds/shot · +45% Fragile");
                case "left_swarm": return TitanL10n.L2("60mm弹匣 · 每次耗6发(12枚追踪)", "60mm Mag · 6 rds (12 Homing)");
                default: return reqAmmoDef != null ? TitanModularCatalog.GetAmmoDisplayName(reqAmmoDef) : "";
            }
        }

        private static void DrawWeaponAmmoCard(
            Rect cardRect,
            GUIStyle sideAccentStyle,
            GUIStyle barFillStyle,
            GUIStyle ammoSubStyle,
            string armTag,
            string armShort,
            string emptyBadge,
            TitanPartDef weaponDef,
            string reqAmmoId,
            TitanMechAttachment mech,
            InventoryData curInv,
            List<TitanOwnedItemRef> crates,
            ref int rowOffset,
            bool dragMatchHighlight,
            bool dragGeneralHighlight,
            bool isDockedCargoPanel = true)
        {
            var st = mech.Loadout;
            int maxSlots = st.MaxAmmoCrateSlots;

            GUIStyle cardBorder = dragMatchHighlight
                ? _stAccentGreen
                : (dragGeneralHighlight ? _stBorderAmber : _stBorder);
            DrawBorderedBox(cardRect, _stCardBg, cardBorder, 3f, sideAccentStyle);

            // 1) Weapon header (42px)
            DrawAspectIcon(new Rect(cardRect.x + 10f, cardRect.y + 8f, 38f, 38f), weaponDef?.IconSprite, emptyBadge);

            float tx = cardRect.x + 54f;
            float tw = Mathf.Max(60f, cardRect.width - 62f);
            string titleLine = weaponDef != null
                ? $"{armTag} · {TitanModularCatalog.GetPartDisplayName(weaponDef)}"
                : TitanL10n.L2($"{armTag}：未装配", $"{armTag}: Empty");
            GUI.Label(new Rect(tx, cardRect.y + 7f, tw, 19f), FitSingleLineText(titleLine, tw, 13), _stLblBodySingle);

            bool isBallistic = !string.IsNullOrEmpty(reqAmmoId);
            TitanAmmoDef reqAmmoDef = (isBallistic && TitanModularCatalog.AmmosById.TryGetValue(reqAmmoId, out var adTmp)) ? adTmp : null;

            if (isBallistic && reqAmmoDef != null)
            {
                int totalAmmo = st.GetTotalAmmo(reqAmmoId);
                float countW = 72f;
                string subDesc = GetWeaponCaliberSubline(weaponDef, reqAmmoDef);
                GUI.Label(new Rect(tx, cardRect.y + 27f, Mathf.Max(40f, tw - countW - 4f), 18f),
                    FitSingleLineText(subDesc, Mathf.Max(40f, tw - countW - 4f), 12), ammoSubStyle);
                GUI.Label(new Rect(tx + tw - countW, cardRect.y + 27f, countW, 18f),
                    TitanL10n.L2($"余 {totalAmmo}", $"{totalAmmo} rds"), totalAmmo > 0 ? _stLblRightCyan : _stLblRightDanger);
            }
            else if (weaponDef != null && string.Equals(weaponDef.Id, "arm_blade", StringComparison.Ordinal))
            {
                float tempPct = Mathf.Clamp(mech.ChainsawTemp, 0f, 100f);
                bool hot = mech.ChainsawOverheated || tempPct >= 75f;
                float statW = 74f;
                string subStr = mech.ChainsawOverheated
                    ? TitanL10n.L2("过热停机冷却中！", "Overheated! Cooling down!")
                    : TitanL10n.L2("持续热锯 · 0 弹药消耗", "Thermal Saw · 0 Ammo Cost");
                GUI.Label(new Rect(tx, cardRect.y + 27f, Mathf.Max(40f, tw - statW - 4f), 18f),
                    FitSingleLineText(subStr, Mathf.Max(40f, tw - statW - 4f), 12),
                    mech.ChainsawOverheated ? _stLblDanger : _stLblGood);
                GUI.Label(new Rect(tx + tw - statW, cardRect.y + 27f, statW, 18f),
                    TitanL10n.L2($"温度 {tempPct:F0}%", $"Temp {tempPct:F0}%"), hot ? _stLblRightDanger : _stLblRightCyan);

                // Dual live telemetry bars: Core Energy + Chainsaw Temperature
                float barY = cardRect.y + 52f;
                float maxE = Mathf.Max(1f, mech.MaxCoreEnergy);
                float eRatio = Mathf.Clamp01(mech.CoreEnergy / maxE);
                GUI.Label(new Rect(cardRect.x + 10f, barY, 102f, 16f),
                    TitanL10n.L2($"炉心能量 {mech.CoreEnergy:F0}/{maxE:F0}", $"Core {mech.CoreEnergy:F0}/{maxE:F0}"), _stLblCyan);
                DrawProgressBar(new Rect(cardRect.x + 114f, barY + 2f, Mathf.Max(40f, cardRect.width - 124f), 12f),
                    eRatio, _stBarFillCyan);

                float barY2 = barY + 20f;
                GUI.Label(new Rect(cardRect.x + 10f, barY2, 102f, 16f),
                    TitanL10n.L2($"锯刃温度 {tempPct:F0}%", $"Heat {tempPct:F0}%"), hot ? _stLblDanger : _stLblWarn);
                DrawProgressBar(new Rect(cardRect.x + 114f, barY2 + 2f, Mathf.Max(40f, cardRect.width - 124f), 12f),
                    tempPct / 100f, hot ? _stBarFillRed : _stBarFillAmber);

                float descTop = barY2 + 22f;
                bool hasFusion = string.Equals(st.CoreId, "core_fusion", StringComparison.Ordinal);
                GUI.Label(new Rect(cardRect.x + 10f, descTop, cardRect.width - 20f, 17f),
                    FitSingleLineText(TitanL10n.L2("按住左键持续热锯 · 躯干/扫头 1.8×暴击 · 高温增伤", "Hold LMB to saw · 1.8x Critical Hit · Higher temp deals more DMG"), cardRect.width - 20f, 12), _stLblBodySingle);
                GUI.Label(new Rect(cardRect.x + 10f, descTop + 18f, cardRect.width - 20f, 17f),
                    FitSingleLineText(TitanL10n.L2("可极速锯倒树木与野外路障 (保护基地建筑)", "Cuts trees & wild barricades rapidly (base structures protected)"), cardRect.width - 20f, 12), _stLblMutedSingle);
                if (descTop + 52f <= cardRect.yMax)
                {
                    GUI.Label(new Rect(cardRect.x + 10f, descTop + 36f, cardRect.width - 20f, 17f),
                        FitSingleLineText(hasFusion
                            ? TitanL10n.L2("[冷核加成] 散热 +40% / 升温 -25% · 极难过热", "[Fusion Core] Cooling +40% / Heat -25% · Rarely overheats")
                            : TitanL10n.L2("满100%过热需冷却至35%解锁 (可装冷核核心降热)", "100% Overheat locks until cooled to 35% (Fusion Core helps)"), cardRect.width - 20f, 12),
                        hasFusion ? _stLblGood : _stLblMutedSingle);
                }
                return;
            }
            else if (weaponDef != null && string.Equals(weaponDef.Id, "left_emp_shield", StringComparison.Ordinal))
            {
                float cd = Mathf.Max(0f, mech.GrenadeCooldown);
                bool ready = cd <= 0.05f && mech.CoreEnergy >= 32f;
                float statW = 74f;
                GUI.Label(new Rect(tx, cardRect.y + 27f, Mathf.Max(40f, tw - statW - 4f), 18f),
                    FitSingleLineText(TitanL10n.L2("能量驱动 · 无需实弹 (耗32能)", "Energy Powered · 0 Ammo (Cost 32 E)"), Mathf.Max(40f, tw - statW - 4f), 12), _stLblGood);
                GUI.Label(new Rect(tx + tw - statW, cardRect.y + 27f, statW, 18f),
                    cd > 0.05f ? TitanL10n.L2($"冷却 {cd:F1}s", $"CD {cd:F1}s") : (ready ? TitanL10n.L2("已就绪", "Ready") : TitanL10n.L2("待充能", "Low E")),
                    ready ? _stLblRightCyan : _stLblRightMuted);

                float barY = cardRect.y + 52f;
                float maxE = Mathf.Max(1f, mech.MaxCoreEnergy);
                float eRatio = Mathf.Clamp01(mech.CoreEnergy / maxE);
                GUI.Label(new Rect(cardRect.x + 10f, barY, 102f, 16f),
                    TitanL10n.L2($"炉心能量 {mech.CoreEnergy:F0}/{maxE:F0}", $"Core {mech.CoreEnergy:F0}/{maxE:F0}"), _stLblCyan);
                DrawProgressBar(new Rect(cardRect.x + 114f, barY + 2f, Mathf.Max(40f, cardRect.width - 124f), 12f),
                    eRatio, _stBarFillCyan);

                float barY2 = barY + 20f;
                float cdRatio = cd > 0.05f ? Mathf.Clamp01(1f - cd / 12f) : 1f;
                GUI.Label(new Rect(cardRect.x + 10f, barY2, 102f, 16f),
                    cd > 0.05f ? TitanL10n.L2($"重充进度 {cdRatio * 100f:F0}%", $"Recharge {cdRatio * 100f:F0}%") : TitanL10n.L2("磁暴护盾 就绪", "Shield Ready"),
                    ready ? _stLblGood : _stLblWarn);
                DrawProgressBar(new Rect(cardRect.x + 114f, barY2 + 2f, Mathf.Max(40f, cardRect.width - 124f), 12f),
                    cdRatio, ready ? _stBarFillGreen : _stBarFillAmber);

                float descTop = barY2 + 22f;
                GUI.Label(new Rect(cardRect.x + 10f, descTop, cardRect.width - 20f, 17f),
                    FitSingleLineText(TitanL10n.L2("右键展开 5 秒 80% 偏转护盾＋连锁电弧环", "RMB deploys 5s 80% Deflection Shield + Arc Ring"), cardRect.width - 20f, 12), _stLblBodySingle);
                GUI.Label(new Rect(cardRect.x + 10f, descTop + 18f, cardRect.width - 20f, 17f),
                    FitSingleLineText(TitanL10n.L2("同步释放 7.5m 950 伤 EMP 电磁眩晕脉冲", "Emits 7.5m 950 DMG EMP stun pulse on activation"), cardRect.width - 20f, 12), _stLblMutedSingle);
                return;
            }
            else if (weaponDef != null)
            {
                GUI.Label(new Rect(tx, cardRect.y + 27f, tw, 18f),
                    FitSingleLineText(TitanL10n.L2("纯能量驱动 · 无需实弹", "Energy Powered · No Ammo Needed"), tw, 12), _stLblGood);
            }
            else
            {
                GUI.Label(new Rect(tx, cardRect.y + 27f, tw, 18f),
                    FitSingleLineText(TitanL10n.L2("请前往总装龙门架装配武器", "Visit Titan Gantry to install a weapon"), tw, 12), _stLblMutedSingle);
            }

            // 2) Per-arm independent [一键填装] button (26px)
            int matchAvail = 0;
            if (isBallistic)
            {
                for (int i = 0; i < crates.Count; i++)
                {
                    if (TitanModularCatalog.AmmosByItemId.TryGetValue(crates[i].ItemId, out var cd) &&
                        string.Equals(cd.Id, reqAmmoId, StringComparison.Ordinal))
                    {
                        matchAvail++;
                    }
                }
            }

            bool hasSlotSpace = st.AmmoRack.Count < maxSlots;
            bool canFillThis = isBallistic && hasSlotSpace && matchAvail > 0;
            string fillBtnText;
            if (!isBallistic)
                fillBtnText = TitanL10n.L2("无需填装实弹", "No Ammo Needed");
            else if (!hasSlotSpace)
                fillBtnText = TitanL10n.L2($"弹药仓已满 ({st.AmmoRack.Count}/{maxSlots})", $"Rack Full ({st.AmmoRack.Count}/{maxSlots})");
            else if (matchAvail <= 0)
                fillBtnText = TitanL10n.L2($"暂无{armShort}可用弹箱", $"No {armShort} Crates");
            else
                fillBtnText = TitanL10n.L2($"一键填装{armShort}弹药 (可用 {matchAvail} 箱)", $"Load All {armShort} ({matchAvail} avail)");

            float btnY = cardRect.y + 52f;
            if (GUI.Button(new Rect(cardRect.x + 8f, btnY, cardRect.width - 16f, 26f),
                FitSingleLineText(fillBtnText, cardRect.width - 26f, 12),
                canFillThis ? _stBtnWarn : _stBtnNormal))
            {
                if (canFillThis)
                {
                    int added = 0;
                    for (int i = 0; i < crates.Count && st.AmmoRack.Count < maxSlots; i++)
                    {
                        var ore = crates[i];
                        if (!TitanModularCatalog.AmmosByItemId.TryGetValue(ore.ItemId, out var cd)) continue;
                        if (!string.Equals(cd.Id, reqAmmoId, StringComparison.Ordinal)) continue;
                        if (TitanFactoryManager.RemoveSpecificItem(ore))
                        {
                            st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = cd.Id, Remaining = ore.RemainingOrPct });
                            added++;
                        }
                    }
                    if (added > 0)
                    {
                        mech.MarkLoadoutDirtyAndPersist();
                        mech.SyncDynamicCargoSize(false);
                        TitanNetSync.BroadcastMutation(mech);
                        TitanFactoryManager.NotifyAETerminalSnapshotDirty();
                        if (isDockedCargoPanel) _dockedCacheNextAt = 0f;
                        else _nextUiCacheRefreshAt = 0f;
                        SetFeedback(TitanL10n.L2($"已一键填装{armShort}弹药 {added} 箱！", $"Loaded {added} {armShort} ammo crate(s)!"));
                    }
                }
                else if (isBallistic && !hasSlotSpace)
                {
                    SetFeedback(TitanL10n.L2($"弹药仓已满 ({maxSlots}/{maxSlots})，可先取出旧弹箱！", $"Ammo rack full ({maxSlots}/{maxSlots}); eject old crates first!"));
                }
                else if (isBallistic)
                {
                    SetFeedback(TitanL10n.L2($"背包、货舱及终端中暂无{armShort}适配弹箱。", $"No compatible {armShort} crates in bag, cargo, or AE terminal."));
                }
            }

            // 3) Installed crates list for this weapon (takeable + manual wheel scroll)
            Rect listRect = new Rect(cardRect.x + 8f, cardRect.y + 82f, cardRect.width - 16f, Mathf.Max(28f, cardRect.yMax - (cardRect.y + 82f) - 6f));
            var matchingRackIndices = new List<int>(st.AmmoRack.Count);
            if (isBallistic)
            {
                for (int i = 0; i < st.AmmoRack.Count; i++)
                {
                    var e = st.AmmoRack[i];
                    if (e != null && string.Equals(e.AmmoId, reqAmmoId, StringComparison.Ordinal))
                        matchingRackIndices.Add(i);
                }
            }

            float rowH = 38f;
            float stride = 42f;
            int visRows = Mathf.Max(1, Mathf.FloorToInt((listRect.height + 4f) / stride));
            HandleManualScroll(listRect, ref rowOffset, matchingRackIndices.Count, visRows);

            if (!isBallistic)
            {
                GUI.Label(new Rect(listRect.x + 4f, listRect.y + 8f, listRect.width - 8f, 36f),
                    weaponDef != null
                        ? TitanL10n.L2("该能量武器无需装入实弹箱。", "This energy weapon does not require ammo crates.")
                        : TitanL10n.L2("未装配武器，暂无对应弹仓条目。", "No weapon installed in this slot."),
                    _stLblMuted);
                return;
            }

            if (matchingRackIndices.Count == 0)
            {
                GUI.Label(new Rect(listRect.x + 4f, listRect.y + 8f, listRect.width - 8f, 44f),
                    isDockedCargoPanel
                        ? TitanL10n.L2("暂无已装弹箱：可点上方一键填装，或直接从背包/货舱把弹药拖入此处！", "No crates loaded: click [Load All] above or drag crates here!")
                        : TitanL10n.L2("暂无已装弹箱：可点击上方「一键填装」，或从右侧弹药列表中装入！", "No crates loaded: click [Load All] or load from the right list!"),
                    _stLblMuted);
                return;
            }

            bool needBar = matchingRackIndices.Count > visRows;
            float rw = listRect.width - (needBar ? 10f : 0f);
            int rEnd = Math.Min(matchingRackIndices.Count, rowOffset + visRows);
            for (int k = 0; k < rEnd - rowOffset; k++)
            {
                int rackIdx = matchingRackIndices[rowOffset + k];
                var e = st.AmmoRack[rackIdx];
                if (e == null || !TitanModularCatalog.AmmosById.TryGetValue(e.AmmoId, out var cd)) continue;

                var rr = new Rect(listRect.x, listRect.y + k * stride, rw, rowH);
                DrawBorderedBox(rr, _stCardAltBg, _stBorder);
                DrawAspectIcon(new Rect(rr.x + 4f, rr.y + 4f, 30f, 30f), cd.IconSprite, TitanL10n.L2("弹", "AM"));

                float rtx = rr.x + 40f;
                float rtw = Mathf.Max(36f, rr.width - 96f);
                GUI.Label(new Rect(rtx, rr.y + 3f, rtw, 17f),
                    FitSingleLineText(TitanL10n.L2($"剩余 {e.Remaining} / {cd.Capacity}", $"Rem {e.Remaining} / {cd.Capacity}"), rtw, 12), _stLblBodySingle);
                DrawProgressBar(new Rect(rtx, rr.y + 22f, rtw, 10f),
                    cd.Capacity > 0 ? (float)e.Remaining / cd.Capacity : 0f, barFillStyle);

                if (GUI.Button(new Rect(rr.xMax - 52f, rr.y + 6f, 48f, 26f), TitanL10n.L2("取出", "Take"), _stBtnNormal))
                {
                    var crate = TitanModularCatalog.CreateAmmoCrateItemData(e.AmmoId, e.Remaining);
                    Vector2 dropPos = GameController.instance?.playerCharacter != null
                        ? (Vector2)GameController.instance.playerCharacter.transform.position
                        : (Vector2)mech.Vehicle.transform.position;
                    string dest;
                    if (isDockedCargoPanel)
                    {
                        ReturnCrateToPlayerOrTrunk(crate, curInv, dropPos, out dest);
                        _dockedCacheNextAt = 0f;
                    }
                    else
                    {
                        TitanFactoryManager.GiveItemToPlayerSafely(crate, dropPos);
                        dest = TitanL10n.L2("随身背包", "Bag");
                        _nextUiCacheRefreshAt = 0f;
                    }
                    st.AmmoRack.RemoveAt(rackIdx);
                    mech.MarkLoadoutDirtyAndPersist();
                    mech.SyncDynamicCargoSize(false);
                    TitanNetSync.BroadcastMutation(mech);
                    TitanFactoryManager.NotifyAETerminalSnapshotDirty();
                    string cdNm = TitanModularCatalog.GetAmmoDisplayName(cd);
                    SetFeedback(TitanL10n.L2($"已取出 {cdNm} ({e.Remaining}发) → {dest}", $"Ejected {cdNm} ({e.Remaining} rds) -> {dest}"));
                    break;
                }
            }

            if (needBar)
                DrawVerticalScrollBar(listRect, rowOffset, visRows, matchingRackIndices.Count);
        }

        private static void DrawDockedCargoAmmoPanel()
        {
            var lp = LootInventoryPanel._instance;
            if (lp == null || lp.gameObject == null || !lp.gameObject.activeInHierarchy)
            {
                _dockedActiveMech = null;
                return;
            }
            var cg = lp.GetComponentInParent<CanvasGroup>();
            if (cg != null && cg.alpha <= 0.05f)
            {
                _dockedActiveMech = null;
                return;
            }

            var curInv = LootInventoryPanel.CurrentOpenInventoryData;
            if (curInv == null || !TitanMechManager.TryFindMechByInventory(curInv, out var mech) || mech == null)
            {
                _dockedActiveMech = null;
                return;
            }

            EnsureStyles();
            _dockedActiveMech = mech;

            // Clear stale drag indicator if pointer button was already released
            if (_isDraggingItem && !Input.GetMouseButton(0) && !Input.GetMouseButton(1))
            {
                NotifyItemDragEnd();
            }

            Rect lootRect;
            if (!TryGetLootPanelVisualRect(lp, out lootRect))
            {
                lootRect = new Rect(Screen.width * 0.52f, 80f, 340f, 520f);
            }

            var st = mech.Loadout;
            int maxSlots = st.MaxAmmoCrateSlots;

            float rightX = lootRect.xMax + 8f;
            float availRight = Screen.width - rightX - 8f;
            float panelY = Mathf.Clamp(lootRect.yMin, 42f, Screen.height - 220f);

            if (_dockedCollapsed)
            {
                float bw = 164f;
                float bh = 32f;
                float bx = availRight >= bw
                    ? rightX
                    : Mathf.Max(8f, lootRect.xMin - bw - 8f);
                float by = Mathf.Clamp(panelY, 12f, Screen.height - bh - 12f);
                _dockedAmmoRect = new Rect(bx, by, bw, bh);
                _dockedAmmoVisible = true;

                Vector2 guiPtCol = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                if (_dockedAmmoRect.Contains(guiPtCol) &&
                    (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0)))
                {
                    ArmWorldInputShield(0.28f);
                }

                if (GUI.Button(_dockedAmmoRect, TitanL10n.L2($"[展开弹药仓 {st.AmmoRack.Count}/{maxSlots}]", $"[Ammo Bay {st.AmmoRack.Count}/{maxSlots}]"), _stBtnActive))
                {
                    ArmWorldInputShield(0.28f);
                    _dockedCollapsed = false;
                }
                return;
            }

            // Cargo width is locked <= 12 cols so right space (~320-420px) is always roomy; keep top aligned with LootInventoryPanel
            bool expandRight = availRight >= 224f;
            float panelW = expandRight
                ? Mathf.Clamp(availRight, 240f, 356f)
                : Mathf.Clamp(lootRect.xMin - 16f, 232f, 326f);
            float panelH = Mathf.Clamp(Mathf.Max(lootRect.height, 556f), 556f, Screen.height - panelY - 12f);
            float panelX = expandRight
                ? rightX
                : Mathf.Max(8f, lootRect.xMin - panelW - 8f);

            _dockedAmmoRect = new Rect(panelX, panelY, panelW, panelH);
            _dockedAmmoVisible = true;

            Vector2 guiPtPanel = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            bool pointerInsidePanel = _dockedAmmoRect.Contains(guiPtPanel);
            if (!_isDraggingItem && pointerInsidePanel &&
                (Input.GetMouseButton(0) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonUp(0) ||
                 Input.GetMouseButton(1) || Input.GetMouseButtonDown(1) || Input.GetMouseButtonUp(1)))
            {
                ArmWorldInputShield(0.28f);
            }

            float x = _dockedAmmoRect.x;
            float y = _dockedAmmoRect.y;
            float w = _dockedAmmoRect.width;
            float h = _dockedAmmoRect.height;

            DrawBorderedBox(_dockedAmmoRect, _stPanelBg, _stBorder);
            GUI.Box(new Rect(x + 1f, y + 1f, w - 2f, 34f), GUIContent.none, _stHeaderBg);
            GUI.Box(new Rect(x + 1f, y + 35f, w - 2f, 2f), GUIContent.none, _stAccentAmber);
            GUI.Label(new Rect(x + 10f, y + 5f, w - 72f, 24f),
                FitSingleLineText(TitanL10n.L2($"专用弹药储备区 ({st.AmmoRack.Count}/{maxSlots})", $"Heavy Ammo Bay ({st.AmmoRack.Count}/{maxSlots})"), w - 72f, 14), _stLblSection);
            if (GUI.Button(new Rect(x + w - 58f, y + 5f, 50f, 24f), TitanL10n.L2("收起", "Hide"), _stBtnNormal))
            {
                ArmWorldInputShield(0.28f);
                _dockedCollapsed = true;
                return;
            }

            // Compact cargo spec strip (24px normal / 42px shrink guard)
            float cy = y + 41f;
            TitanModularCatalog.ComputeCargoGridSize(st, out string cargoBreakdown);
            Vector2Int actCargo = mech.LastActualCargoSize;
            float infoH = mech.LastCargoShrinkClamped ? 42f : 24f;
            DrawBorderedBox(new Rect(x + 8f, cy, w - 16f, infoH), _stCardBg, _stBorder);
            GUI.Label(new Rect(x + 12f, cy + 3f, w - 98f, 18f),
                FitSingleLineText(TitanL10n.L2($"货舱 {actCargo.x}×{actCargo.y} ({actCargo.x * actCargo.y}格) | {cargoBreakdown}", $"Cargo {actCargo.x}x{actCargo.y} ({actCargo.x * actCargo.y}) | {cargoBreakdown}"), w - 98f, 12),
                _stLblWarn);
            GUI.Label(new Rect(x + w - 92f, cy + 3f, 80f, 18f),
                TitanL10n.L2($"炉心 {mech.CoreEnergy:F0}/{mech.MaxCoreEnergy:F0}", $"Core {mech.CoreEnergy:F0}/{mech.MaxCoreEnergy:F0}"), _stLblRightCyan);
            if (mech.LastCargoShrinkClamped)
            {
                GUI.Label(new Rect(x + 12f, cy + 21f, w - 24f, 18f),
                    FitSingleLineText(TitanL10n.L2("右侧列仍有物品暂未缩宽，移出右列即自动缩至12列", "Clear right columns to auto-shrink cargo to 12 cols"), w - 24f, 12),
                    _stLblMutedSingle);
            }
            cy += infoH + 6f;

            // Throttled crate + fuel candidate cache refresh
            IntPtr mechPtr = mech.Pointer;
            if (_dockedCacheMechPtr != mechPtr || Time.unscaledTime >= _dockedCacheNextAt)
            {
                if (_dockedCacheMechPtr != mechPtr) _dockedFuelPickerOffset = 0;
                _dockedCacheMechPtr = mechPtr;
                _dockedCacheNextAt = Time.unscaledTime + 0.25f;
                _dockedOwnedCrates = CollectPlayerAndTrunkCrates(mech);
                var fuelInvs = TitanFactoryManager.CollectAccessibleInventories(null, mech);
                _dockedFuelCandidates = TitanPowerFuelSystem.CollectFuelCandidates(mech, fuelInvs);
            }
            var crates = _dockedOwnedCrates;

            // Reactor Power Furnace Card (58px) with One-Click Refuel + Fuel Picker toggle
            float fuelCardH = 58f;
            Rect fuelCardRect = new Rect(x + 8f, cy, w - 16f, fuelCardH);
            DrawBorderedBox(fuelCardRect, _stCardBg, _dockedFuelPickerOpen ? _stAccentAmber : _stBorder);
            float fRatio = mech.ReactorFuelRatio;
            string fModeLbl = TitanPowerFuelSystem.GetActiveFuelModeLabel();
            float bAutoW = 74f;
            float bPickW = 66f;
            float fTxtW = fuelCardRect.width - 14f - bAutoW - bPickW - 10f;
            GUI.Label(new Rect(fuelCardRect.x + 8f, fuelCardRect.y + 4f, fTxtW, 20f),
                FitSingleLineText(TitanL10n.L2($"能源：{mech.ReactorFuel:F0}/{mech.MaxReactorFuel:F0} ({fRatio * 100f:F0}%) · {fModeLbl}", $"Fuel: {mech.ReactorFuel:F0}/{mech.MaxReactorFuel:F0} ({fRatio * 100f:F0}%) · {fModeLbl}"), fTxtW, 12),
                fRatio > 0.20f ? _stLblCyan : _stLblDanger);
            if (GUI.Button(new Rect(fuelCardRect.xMax - 8f - bAutoW - bPickW - 4f, fuelCardRect.y + 4f, bAutoW, 24f), TitanL10n.L2("一键加注", "Auto Fuel"), _stBtnWarn))
            {
                ArmWorldInputShield(0.28f);
                var refInvs = TitanFactoryManager.CollectAccessibleInventories(null, mech);
                bool ok = TitanPowerFuelSystem.AutoRefuelMech(mech, refInvs, out string fmsg);
                if (ok)
                {
                    mech.PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.72f, 1.04f);
                    TitanNetSync.BroadcastMutation(mech);
                }
                _dockedCacheNextAt = 0f;
                SetFeedback(fmsg);
            }
            if (GUI.Button(new Rect(fuelCardRect.xMax - 8f - bPickW, fuelCardRect.y + 4f, bPickW, 24f),
                _dockedFuelPickerOpen ? TitanL10n.L2("回弹药", "Ammo") : TitanL10n.L2($"选燃料({_dockedFuelCandidates.Count})", $"Pick ({_dockedFuelCandidates.Count})"),
                _dockedFuelPickerOpen ? _stBtnActive : _stBtnNormal))
            {
                ArmWorldInputShield(0.28f);
                _dockedFuelPickerOpen = !_dockedFuelPickerOpen;
                _dockedFuelPickerOffset = 0;
            }
            DrawProgressBar(new Rect(fuelCardRect.x + 8f, fuelCardRect.y + 32f, fuelCardRect.width - 16f, 9f), fRatio,
                fRatio > 0.25f ? _stBarFillAmber : _stBarFillRed);
            GUI.Label(new Rect(fuelCardRect.x + 8f, fuelCardRect.y + 42f, fuelCardRect.width - 16f, 16f),
                FitSingleLineText(TitanL10n.L2($"支持：{TitanPowerFuelSystem.GetActiveFuelHintText()}", $"Accepts: {TitanPowerFuelSystem.GetActiveFuelHintText()}"), fuelCardRect.width - 16f, 10),
                _stLblMutedSingle);
            cy += fuelCardH + 6f;

            if (_dockedFuelPickerOpen)
            {
                float footH2 = 24f;
                Rect pickerArea = new Rect(x + 8f, cy, w - 16f, Mathf.Max(140f, (y + h - footH2 - 8f) - cy));
                DrawBorderedBox(pickerArea, _stCardBg, _stBorder);
                GUI.Label(new Rect(pickerArea.x + 8f, pickerArea.y + 5f, pickerArea.width - 82f, 20f),
                    FitSingleLineText(TitanL10n.L2($"可用能源补给 ({_dockedFuelCandidates.Count} 项)", $"Available Fuel ({_dockedFuelCandidates.Count})"), pickerArea.width - 82f, 12),
                    _stLblSection);
                if (GUI.Button(new Rect(pickerArea.xMax - 72f, pickerArea.y + 4f, 66f, 22f), TitanL10n.L2("返回弹药", "Back"), _stBtnNormal))
                {
                    ArmWorldInputShield(0.28f);
                    _dockedFuelPickerOpen = false;
                }

                Rect listArea = new Rect(pickerArea.x + 6f, pickerArea.y + 30f, pickerArea.width - 12f, pickerArea.height - 36f);
                if (_dockedFuelCandidates.Count == 0)
                {
                    GUI.Label(new Rect(listArea.x + 8f, listArea.y + 16f, listArea.width - 16f, 64f),
                        TitanL10n.L2(
                            $"随身、机甲货舱与周围箱子内暂无可用燃料。\n当前模式【{fModeLbl}】支持：\n{TitanPowerFuelSystem.GetActiveFuelHintText()}",
                            $"No fuel found in bag, cargo, or nearby boxes.\nMode [{fModeLbl}] accepts:\n{TitanPowerFuelSystem.GetActiveFuelHintText()}"),
                        _stLblMuted);
                }
                else
                {
                    float rowStride = 44f;
                    int visRows = Mathf.Max(1, Mathf.FloorToInt((listArea.height + 4f) / rowStride));
                    HandleManualScroll(listArea, ref _dockedFuelPickerOffset, _dockedFuelCandidates.Count, visRows);
                    bool needBar = _dockedFuelCandidates.Count > visRows;
                    float rowW = listArea.width - (needBar ? 12f : 0f);
                    int endIdx = Math.Min(_dockedFuelCandidates.Count, _dockedFuelPickerOffset + visRows);
                    for (int idx = 0; idx < endIdx - _dockedFuelPickerOffset; idx++)
                    {
                        var cand = _dockedFuelCandidates[_dockedFuelPickerOffset + idx];
                        Rect rr = new Rect(listArea.x, listArea.y + idx * rowStride, rowW, 40f);
                        DrawBorderedBox(rr, _stCardAltBg, _stBorder);
                        float actBtnW = 54f;
                        float rtW = rr.width - actBtnW - 14f;
                        string line1 = $"[{cand.CategoryTag}] {cand.DisplayName}" + (cand.StackCount > 1 ? $" x{cand.StackCount}" : "");
                        string line2 = TitanL10n.L2($"{cand.SourceLabel} · 每次约 +{cand.EnergyPerUnit:F0}", $"{cand.SourceLabel} · +{cand.EnergyPerUnit:F0}/use");
                        GUI.Label(new Rect(rr.x + 6f, rr.y + 2f, rtW, 19f), FitSingleLineText(line1, rtW, 12), _stLblBodySingle);
                        GUI.Label(new Rect(rr.x + 6f, rr.y + 20f, rtW, 18f), FitSingleLineText(line2, rtW, 11), _stLblCyan);
                        if (GUI.Button(new Rect(rr.xMax - actBtnW - 4f, rr.y + 8f, actBtnW, 24f), TitanL10n.L2("投入", "Feed"), _stBtnActive))
                        {
                            ArmWorldInputShield(0.28f);
                            if (TitanPowerFuelSystem.ConsumeSingleCandidate(mech, cand, out float gained, out string desc))
                            {
                                mech.PlayClip(TitanAudioSynth.ClipCoreNaniteRepair, 0.72f, 1.06f);
                                TitanNetSync.BroadcastMutation(mech);
                                _dockedCacheNextAt = 0f;
                                SetFeedback(TitanL10n.L2($"{desc} · 动力 {mech.ReactorFuelRatio * 100f:F0}%", $"{desc} · Fuel {mech.ReactorFuelRatio * 100f:F0}%"));
                            }
                            else
                            {
                                SetFeedback(mech.ReactorFuel >= mech.MaxReactorFuel - 1f
                                    ? TitanL10n.L2("泰坦能源炉已满！", "Reactor fuel tank is full!")
                                    : TitanL10n.L2("该燃料无法抽取或已耗尽。", "Cannot draw from this fuel or already empty."));
                            }
                        }
                    }
                    if (needBar) DrawVerticalScrollBar(listArea, _dockedFuelPickerOffset, visRows, _dockedFuelCandidates.Count);
                }

                Rect dockFootPicker = new Rect(x + 8f, y + h - footH2 - 2f, w - 16f, footH2 - 2f);
                DrawBorderedBox(dockFootPicker, _stCardBg, _stBorder);
                string fpMsg = (!string.IsNullOrEmpty(_feedbackMsg) && Time.unscaledTime < _feedbackUntil)
                    ? _feedbackMsg
                    : TitanL10n.L2("点击右侧【投入】按单次消耗为你补充核心动力", "Click [Feed] to replenish core reactor fuel per unit");
                GUI.Label(new Rect(dockFootPicker.x + 8f, dockFootPicker.y + 2f, dockFootPicker.width - 16f, dockFootPicker.height - 4f),
                    FitSingleLineText(fpMsg, dockFootPicker.width - 16f, 12),
                    (!string.IsNullOrEmpty(_feedbackMsg) && Time.unscaledTime < _feedbackUntil) ? _stLblWarn : _stLblMutedSingle);

                var evP = Event.current;
                if (!_isDraggingItem && evP != null && pointerInsidePanel &&
                    (evP.type == EventType.MouseDown || evP.type == EventType.MouseUp || evP.type == EventType.ScrollWheel))
                {
                    ArmWorldInputShield(0.28f);
                    evP.Use();
                }
                return;
            }

            string reqPrim = TitanModularCatalog.GetPrimaryAmmoIdForArm(st.RightArmId);
            string reqSec = TitanModularCatalog.GetSecondaryAmmoIdForShoulder(st.LeftShoulderId);
            TitanPartDef rightDef = (!string.IsNullOrEmpty(st.RightArmId) && TitanModularCatalog.PartsById.TryGetValue(st.RightArmId, out var rpd)) ? rpd : null;
            TitanPartDef leftDef = (!string.IsNullOrEmpty(st.LeftShoulderId) && TitanModularCatalog.PartsById.TryGetValue(st.LeftShoulderId, out var lpd)) ? lpd : null;

            // Count any extra ammo crates in rack that don't match currently installed weapons
            int otherFirstIdx = -1;
            int otherCount = 0;
            for (int i = 0; i < st.AmmoRack.Count; i++)
            {
                var e = st.AmmoRack[i];
                if (e == null) continue;
                bool isPrim = !string.IsNullOrEmpty(reqPrim) && string.Equals(e.AmmoId, reqPrim, StringComparison.Ordinal);
                bool isSec = !string.IsNullOrEmpty(reqSec) && string.Equals(e.AmmoId, reqSec, StringComparison.Ordinal);
                if (!isPrim && !isSec)
                {
                    if (otherFirstIdx < 0) otherFirstIdx = i;
                    otherCount++;
                }
            }

            float footH = 24f;
            float otherBarH = otherCount > 0 ? 30f : 0f;
            float cardsAvailH = Mathf.Max(220f, (y + h - footH - otherBarH - 8f) - cy);
            float cardGap = 6f;
            float singleCardH = Mathf.Floor((cardsAvailH - cardGap) * 0.5f);

            _dockedRightArmCardRect = new Rect(x + 8f, cy, w - 16f, singleCardH);
            _dockedLeftArmCardRect = new Rect(x + 8f, cy + singleCardH + cardGap, w - 16f, singleCardH);

            TitanAmmoDef dragAmmoDef = null;
            int dragRem = 0;
            bool dragHoverPanel = false;
            if (_isDraggingItem && _draggingItemData != null && pointerInsidePanel)
            {
                dragHoverPanel = true;
                if (TitanModularCatalog.AmmosByItemId.TryGetValue(_draggingItemData.itemId, out var dAd))
                {
                    dragAmmoDef = dAd;
                    dragRem = TitanModularCatalog.GetCrateAmmoRemaining(_draggingItemData);
                }
            }

            bool rightDragMatch = dragHoverPanel && dragAmmoDef != null && !string.IsNullOrEmpty(reqPrim) &&
                string.Equals(dragAmmoDef.Id, reqPrim, StringComparison.Ordinal) && st.AmmoRack.Count < maxSlots;
            bool leftDragMatch = dragHoverPanel && dragAmmoDef != null && !string.IsNullOrEmpty(reqSec) &&
                string.Equals(dragAmmoDef.Id, reqSec, StringComparison.Ordinal) && st.AmmoRack.Count < maxSlots;
            bool genDragValid = dragHoverPanel && dragAmmoDef != null && !rightDragMatch && !leftDragMatch && st.AmmoRack.Count < maxSlots;

            DrawWeaponAmmoCard(
                _dockedRightArmCardRect,
                _stAccentAmber,
                _stBarFillAmber,
                _stLblWarn,
                TitanL10n.L2("右手武器", "Right Arm"),
                TitanL10n.L2("右手", "R-Arm"),
                TitanL10n.L2("右臂", "R-ARM"),
                rightDef,
                reqPrim,
                mech,
                curInv,
                crates,
                ref _dockedRightArmRackOffset,
                rightDragMatch,
                genDragValid);

            DrawWeaponAmmoCard(
                _dockedLeftArmCardRect,
                _stBarFillCyan,
                _stBarFillCyan,
                _stLblCyan,
                TitanL10n.L2("左手武器", "Left Shoulder"),
                TitanL10n.L2("左手", "L-Pod"),
                TitanL10n.L2("左肩", "L-POD"),
                leftDef,
                reqSec,
                mech,
                curInv,
                crates,
                ref _dockedLeftArmRackOffset,
                leftDragMatch,
                genDragValid);

            // Optional compact bar for extra non-active caliber crates in rack
            if (otherCount > 0 && otherFirstIdx >= 0)
            {
                float oy = _dockedLeftArmCardRect.yMax + 4f;
                Rect otherRect = new Rect(x + 8f, oy, w - 16f, 24f);
                DrawBorderedBox(otherRect, _stCardBg, _stBorder);
                GUI.Label(new Rect(otherRect.x + 8f, otherRect.y + 3f, otherRect.width - 78f, 18f),
                    FitSingleLineText(TitanL10n.L2($"其他备用口径：{otherCount} 箱 (占仓位)", $"Other reserve calibers: {otherCount} crate(s)"), otherRect.width - 78f, 12), _stLblMutedSingle);
                if (GUI.Button(new Rect(otherRect.xMax - 66f, otherRect.y + 2f, 62f, 20f), TitanL10n.L2("取出1箱", "Take 1"), _stBtnNormal))
                {
                    var oe = st.AmmoRack[otherFirstIdx];
                    if (oe != null && TitanModularCatalog.AmmosById.TryGetValue(oe.AmmoId, out var oad))
                    {
                        var crate = TitanModularCatalog.CreateAmmoCrateItemData(oe.AmmoId, oe.Remaining);
                        Vector2 dropPos = GameController.instance?.playerCharacter != null
                            ? (Vector2)GameController.instance.playerCharacter.transform.position
                            : (Vector2)mech.Vehicle.transform.position;
                        ReturnCrateToPlayerOrTrunk(crate, curInv, dropPos, out string dest);
                        st.AmmoRack.RemoveAt(otherFirstIdx);
                        mech.MarkLoadoutDirtyAndPersist();
                        mech.SyncDynamicCargoSize(false);
                        TitanNetSync.BroadcastMutation(mech);
                        TitanFactoryManager.NotifyAETerminalSnapshotDirty();
                        _dockedCacheNextAt = 0f;
                        string oNm = TitanModularCatalog.GetAmmoDisplayName(oad);
                        SetFeedback(TitanL10n.L2($"已取出备用 {oNm} ({oe.Remaining}发) → {dest}", $"Removed reserve {oNm} ({oe.Remaining} rds) -> {dest}"));
                    }
                }
            }

            // Footer feedback / drag-drop guide bar
            Rect dockFoot = new Rect(x + 8f, y + h - footH - 2f, w - 16f, footH - 2f);
            DrawBorderedBox(dockFoot, _stCardBg, dragHoverPanel && dragAmmoDef != null ? _stAccentGreen : _stBorder);

            string footTxt;
            GUIStyle footStyle;
            if (dragHoverPanel && dragAmmoDef != null)
            {
                string dNm = TitanModularCatalog.GetAmmoDisplayName(dragAmmoDef);
                footTxt = st.AmmoRack.Count < maxSlots
                    ? TitanL10n.L2($"松手装入【{dNm}】({dragRem}发)", $"Drop to load [{dNm}] ({dragRem})")
                    : TitanL10n.L2($"弹药仓已满 ({maxSlots}/{maxSlots})，松手退回", $"Rack full ({maxSlots}/{maxSlots}), drop cancels");
                footStyle = st.AmmoRack.Count < maxSlots ? _stLblGood : _stLblWarn;
            }
            else if (dragHoverPanel)
            {
                footTxt = TitanL10n.L2("仅支持拖入机甲专用重型弹药/燃油箱", "Only Titan heavy ammo or fuel crates allowed");
                footStyle = _stLblWarn;
            }
            else if (!string.IsNullOrEmpty(_feedbackMsg) && Time.unscaledTime < _feedbackUntil)
            {
                footTxt = _feedbackMsg;
                footStyle = _stLblWarn;
            }
            else
            {
                footTxt = TitanL10n.L2("支持从背包/货舱直接拖拽弹药箱放入", "Drag heavy ammo crates from bag/cargo here");
                footStyle = _stLblMutedSingle;
            }
            GUI.Label(new Rect(dockFoot.x + 8f, dockFoot.y + 2f, dockFoot.width - 16f, dockFoot.height - 4f),
                FitSingleLineText(footTxt, dockFoot.width - 16f, 12), footStyle);

            var ev = Event.current;
            if (!_isDraggingItem && ev != null && pointerInsidePanel &&
                (ev.type == EventType.MouseDown || ev.type == EventType.MouseUp || ev.type == EventType.ScrollWheel))
            {
                ArmWorldInputShield(0.28f);
                ev.Use();
            }
        }
    }
}
