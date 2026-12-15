using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedArsenal
{
    /// <summary>
    /// ZedArsenal v2.0.0 原生 uGUI 战术护甲插板/内衬改造台与 Altyn 护面视效控制器：
    /// - 100% 纯原生 UnityEngine.UI（Canvas + Image + Text + Outline），零 IMGUI / 零富文本 GUIStyle / 零被裁剪 API
    /// - 双重纯净入口：原版左键物品展开菜单【改造护甲】（单件锁定、互不干扰）+ 穿戴状态 Shift+B 快捷呼出
    /// - 全屏射线屏蔽层 + Tab/Esc 冷却锁，彻底防止点击穿透与面板串键
    /// </summary>
    public static class ArsenalArmorModifyUI
    {
        // ======================================================================
        // 1. 废土暗黑琥珀色调色板（与 WeaponModifyPanel / Affix 按钮一脉相承）
        // ======================================================================
        private static readonly Color ColBackdrop = new Color(0.02f, 0.02f, 0.03f, 0.56f);
        private static readonly Color ColWindowBg = new Color(0.08f, 0.08f, 0.09f, 0.96f);
        private static readonly Color ColBlockBg = new Color(0.13f, 0.13f, 0.15f, 0.96f);
        private static readonly Color ColCardIdle = new Color(0.16f, 0.16f, 0.18f, 0.96f);
        private static readonly Color ColCardHover = new Color(0.24f, 0.21f, 0.15f, 0.98f);
        private static readonly Color ColBtnIdle = new Color(0.16f, 0.16f, 0.18f, 0.95f);
        private static readonly Color ColBtnHover = new Color(0.28f, 0.23f, 0.14f, 0.98f);
        private static readonly Color ColBtnDanger = new Color(0.32f, 0.13f, 0.13f, 0.95f);
        private static readonly Color ColBtnDangerHover = new Color(0.48f, 0.17f, 0.17f, 0.98f);
        private static readonly Color ColBorderAmber = new Color(0.86f, 0.63f, 0.24f, 0.92f);
        private static readonly Color ColBorderMuted = new Color(0.34f, 0.34f, 0.38f, 0.90f);
        private static readonly Color ColTextAmber = new Color(0.95f, 0.80f, 0.45f, 1.0f);
        private static readonly Color ColTextLight = new Color(0.92f, 0.92f, 0.90f, 1.0f);
        private static readonly Color ColTextMuted = new Color(0.66f, 0.68f, 0.72f, 1.0f);
        private static readonly Color ColTextGood = new Color(0.45f, 0.85f, 0.45f, 1.0f);
        private static readonly Color ColTextBad = new Color(0.94f, 0.42f, 0.40f, 1.0f);
        private static readonly Color ColDurBg = new Color(0.06f, 0.06f, 0.07f, 0.95f);
        private static readonly Color ColVisorSteel = new Color(0.03f, 0.03f, 0.04f, 0.78f);
        private static readonly Color ColVisorEdge = new Color(0.06f, 0.07f, 0.08f, 0.48f);

        private const int CARDS_PER_PAGE = 4;

        private sealed class ClickTarget
        {
            public RectTransform Rect;
            public Image Bg;
            public Color IdleColor;
            public Color HoverColor;
            public Action OnClick;
            public bool LastHover;
        }

        private sealed class CandidateCardRow
        {
            public GameObject Root;
            public Image Bg;
            public Image Icon;
            public Text Title;
            public Text Sub;
            public Text BtnLabel;
            public ClickTarget HitTarget;
        }

        private sealed class CandidateEntry
        {
            public ItemData Item;
            public bool IsCarried;
            public string Name;
            public string SubInfo;
        }

        // ======================================================================
        // 2. UI 实例与状态
        // ======================================================================
        internal static bool IsOpen { get; private set; }
        private static float _closeSuppressUntil = -10f;
        private static float _lastHotKeyTime = -10f;

        private static Font _cachedFont;
        private static GameObject _canvasGO;
        private static Canvas _canvas;
        private static Camera _uiCam;

        // 主窗口控件
        private static Text _titleText;
        private static Text _vestSwitchLabel;
        private static Image _vestIcon;
        private static Text _vestNameText;
        private static Text _vestStatsText;
        private static Text _statusBannerText;
        private static Image _plateSlotIcon;
        private static Text _plateSlotTitle;
        private static Text _plateSlotSub;
        private static RectTransform _plateDurFillRT;
        private static Image _plateDurFillImg;
        private static GameObject _btnRemovePlateGO;
        private static Image _linerSlotIcon;
        private static Text _linerSlotTitle;
        private static Text _linerSlotSub;
        private static GameObject _btnRemoveLinerGO;
        private static Text _platePageText;
        private static Text _linerPageText;

        private static readonly List<ClickTarget> _clickTargets = new List<ClickTarget>(24);
        private static readonly List<CandidateCardRow> _plateRows = new List<CandidateCardRow>(CARDS_PER_PAGE);
        private static readonly List<CandidateCardRow> _linerRows = new List<CandidateCardRow>(CARDS_PER_PAGE);

        private static readonly List<ItemData> _editableVests = new List<ItemData>(6);
        private static readonly List<CandidateEntry> _plateCandidates = new List<CandidateEntry>(16);
        private static readonly List<CandidateEntry> _linerCandidates = new List<CandidateEntry>(16);
        private static ItemData _lockedTargetVest;
        private static int _selectedVestIdx;
        private static int _platePage;
        private static int _linerPage;
        private static string _feedbackMsg = "";

        private static GameObject _vestPrevBtnGO;
        private static GameObject _vestNextBtnGO;

        // 左键物品展开选项栏（ButtonsPanel）注入状态
        internal static BasicItemUI ActiveOptionItemUI;
        private static GameObject _customVestMenuBtnGo;

        // 写实双头盔光学视野遮罩（Altyn 电焊盔3层结构 + GPNVG-18 四目微弧视野框）
        private static GameObject _helmetOverlayCanvasGO;
        private static Canvas _helmetOverlayCanvas;
        private static bool _helmetOverlayOrderSynced;
        private static RectTransform _altynOverlayGroupRT;
        private static Image _altynVisorImg;
        private static Image _altynFogImg;
        private static Image _altynCrackImg;
        private static Image _gpnvgFrameImg;
        private static Sprite _spAltynVisor;
        private static Sprite _spAltynFog;
        private static Sprite _spAltynCrackLight;
        private static Sprite _spAltynCrackHeavy;
        private static Sprite _spGpnvgFrame;
        private static readonly List<UnityEngine.Object> _pinnedOverlayAssets = new List<UnityEngine.Object>();
        private static bool _overlaySpritesLoaded;
        private static float _altynVisorAnim;
        private static float _gpnvgOverlayAnim;

        internal static bool IsInCloseCooldown => Time.unscaledTime < _closeSuppressUntil;

        internal static bool IsTextInputFocused()
        {
            try
            {
                var es = EventSystem.current;
                if (es == null || es.currentSelectedGameObject == null) return false;
                return es.currentSelectedGameObject.GetComponent<InputField>() != null;
            }
            catch
            {
                return false;
            }
        }

        // ======================================================================
        // 3. 生命周期与热键轮询（由 ZedArsenalHotkeyManager.Update 调用）
        // ======================================================================
        internal static void TickUI()
        {
            if (!ArsenalArmorSystem.IsSystemEnabled || !ArsenalArmorSystem.IsRegistered)
            {
                if (IsOpen) Close();
                SetVisorOverlayVisible(false);
                return;
            }

            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            if (player == null || player.deadFlag)
            {
                if (IsOpen) Close();
                SetVisorOverlayVisible(false);
                return;
            }

            UpdateVisorOverlayState(player);

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool allowHotkey = ZedArsenalPlugin.CfgEnableArmorHotkeyShiftB == null || ZedArsenalPlugin.CfgEnableArmorHotkeyShiftB.Value;
            if (allowHotkey && shiftHeld && Input.GetKeyDown(KeyCode.B) && !IsTextInputFocused() && !ArsenalDevSupplyUI.IsTextInputFocused() && Time.unscaledTime - _lastHotKeyTime >= 0.22f)
            {
                _lastHotKeyTime = Time.unscaledTime;
                if (IsOpen) Close();
                else OpenByHotkey();
                return;
            }

            if (!IsOpen) return;

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                Close();
                return;
            }

            UpdateClickTargetsHoverAndClicks();
        }

        internal static void Open(ItemData preferredVest = null)
        {
            if (preferredVest != null && ArsenalArmorSystem.IsVestItem(preferredVest.itemId))
            {
                OpenForVest(preferredVest);
                return;
            }
            OpenByHotkey();
        }

        internal static void OpenByHotkey()
        {
            if (!ArsenalArmorSystem.IsSystemEnabled || !ArsenalArmorSystem.IsRegistered) return;
            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            if (player == null || player.deadFlag) return;

            var worn = ArsenalArmorSystem.CollectWornVests(player);
            if (worn.Count > 0)
            {
                OpenForVest(worn[0]);
                return;
            }

            bool zh = LanguageRegistry.IsCurrentChinese();
            SystemNotificationPanel.ShowNotificationSafe(
                zh ? "请先穿戴携板背心，或在背包/箱子中左键点击任意模块化防弹衣并选择【改造护甲】。"
                   : "Equip a modular vest first, or click any modular vest in inventory and pick [Modify Armor].",
                true);
        }

        internal static void OpenForVest(ItemData targetVest)
        {
            if (!ArsenalArmorSystem.IsSystemEnabled || !ArsenalArmorSystem.IsRegistered) return;
            if (targetVest == null || !ArsenalArmorSystem.IsVestItem(targetVest.itemId)) return;
            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            if (player == null || player.deadFlag) return;

            if (ArsenalDevSupplyUI.IsOpen) ArsenalDevSupplyUI.Close();

            EnsureWorkbenchCanvas();
            _lockedTargetVest = targetVest;
            _feedbackMsg = "";
            _platePage = 0;
            _linerPage = 0;
            IsOpen = true;
            _canvasGO.SetActive(true);
            RefreshDataAndView(targetVest);
        }

        internal static void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _lockedTargetVest = null;
            _closeSuppressUntil = Time.unscaledTime + 0.22f;
            if (_canvasGO != null) _canvasGO.SetActive(false);
        }

        // ======================================================================
        // 4. 原版左键物品展开选项栏（ButtonsPanel）独立注入【改造护甲】按钮
        // ======================================================================
        internal static void OnBeforeShowItemOptions(BasicItemUI ui)
        {
            ActiveOptionItemUI = ui;
        }

        internal static void CleanupInjectedVestMenuButton()
        {
            if (_customVestMenuBtnGo != null)
            {
                try
                {
                    _customVestMenuBtnGo.SetActive(false);
                    _customVestMenuBtnGo.transform.SetParent(null, false);
                }
                catch { }
                UnityEngine.Object.Destroy(_customVestMenuBtnGo);
                _customVestMenuBtnGo = null;
            }
        }

        internal static void InjectVestModifyMenuButton(RectTransform targetRect, Il2CppSystem.Collections.Generic.List<Button> buttonList)
        {
            CleanupInjectedVestMenuButton();

            if (!ArsenalArmorSystem.IsSystemEnabled || !ArsenalArmorSystem.IsRegistered) return;
            var ui = ActiveOptionItemUI;
            var item = ui != null ? ui.itemdata : null;
            if (item == null || buttonList == null || buttonList.Count == 0) return;
            if (!ArsenalArmorSystem.IsVestItem(item.itemId)) return;

            var panel = ui.inventoryPanel;
            InventoryData srcInv = panel != null ? panel.inventoryData : null;
            if (srcInv != null && srcInv.isLocked) return;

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

            var btnGo = UnityEngine.Object.Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
            btnGo.name = "ZA_VestModifyMenuBtn";
            btnGo.hideFlags = HideFlags.HideAndDontSave;
            btnGo.SetActive(true);
            _customVestMenuBtnGo = btnGo;

            var cloneBtn = btnGo.GetComponent<Button>();
            if (cloneBtn == null)
            {
                CleanupInjectedVestMenuButton();
                return;
            }
            cloneBtn.interactable = true;

            if (templateIsDangerous)
            {
                var bgImg = cloneBtn.GetComponent<Image>();
                if (bgImg != null) bgImg.color = Color.white;

                var cb = cloneBtn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.0f, 0.86f, 0.58f, 1.0f);
                cb.pressedColor = new Color(0.86f, 0.65f, 0.30f, 1.0f);
                cb.selectedColor = Color.white;
                cb.colorMultiplier = 1f;
                cloneBtn.colors = cb;
            }

            bool zh = LanguageRegistry.IsCurrentChinese();
            var labelComp = btnGo.GetComponentInChildren<Text>(true);
            if (labelComp != null)
            {
                labelComp.text = zh ? "改造护甲" : "Modify Armor";
                labelComp.color = new Color(1.00f, 0.80f, 0.34f, 1.00f);
            }

            ItemData capturedItem = item;
            cloneBtn.onClick = new Button.ButtonClickedEvent();
            cloneBtn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(new Action(() =>
            {
                try { ButtonsPanel._instance?.ClosePanel(); } catch { }
                OpenForVest(capturedItem);
            })));

            // 优先紧跟在「修复 / Repair」之后；否则放到「丢弃 / 锁定」前避免误操作
            int insertIdx = buttonList.Count;
            for (int i = 0; i < buttonList.Count; i++)
            {
                var b = buttonList[i];
                if (b == null) continue;
                var t = b.GetComponentInChildren<Text>(true);
                string txt = t != null ? (t.text ?? "") : "";
                if (txt.Contains("修复") || txt.Contains("修理") || txt.Contains("Repair"))
                {
                    insertIdx = i + 1;
                    break;
                }
            }
            if (insertIdx == buttonList.Count)
            {
                for (int i = 0; i < buttonList.Count; i++)
                {
                    var b = buttonList[i];
                    if (b == null) continue;
                    var t = b.GetComponentInChildren<Text>(true);
                    string txt = t != null ? (t.text ?? "") : "";
                    if (txt.Contains("锁定") || txt.Contains("Lock") || txt.Contains("丢弃") || txt.Contains("丟棄") || txt.Contains("Drop"))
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
            }

            if (insertIdx < buttonList.Count)
            {
                var anchorBtn = buttonList[insertIdx];
                int targetSiblingIdx = anchorBtn != null ? anchorBtn.transform.GetSiblingIndex() : -1;
                buttonList.Insert(insertIdx, cloneBtn);
                if (targetSiblingIdx >= 0) btnGo.transform.SetSiblingIndex(targetSiblingIdx);
                else btnGo.transform.SetSiblingIndex(insertIdx);
            }
            else
            {
                buttonList.Add(cloneBtn);
                btnGo.transform.SetAsLastSibling();
            }
        }

        // ======================================================================
        // 5. 构建主改造台原生 uGUI（760 x 520 废土暗黑琥珀面板）
        // ======================================================================
        private static void EnsureWorkbenchCanvas()
        {
            if (_canvasGO != null) return;

            Font font = ResolveUiFont(null);

            _canvasGO = new GameObject("ZA_ArmorModifyCanvas");
            _canvasGO.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_canvasGO);

            _canvas = _canvasGO.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 520;

            var scaler = _canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasGO.AddComponent<GraphicRaycaster>();
            _uiCam = null;

            // 全屏射线阻塞遮罩（彻底阻止穿透底层 EquipmentUI_New / BasicItemUI）
            var backdropGO = new GameObject("BackdropBlocker");
            var backdropRT = backdropGO.AddComponent<RectTransform>();
            backdropRT.SetParent(_canvasGO.transform, false);
            backdropRT.anchorMin = Vector2.zero;
            backdropRT.anchorMax = Vector2.one;
            backdropRT.offsetMin = Vector2.zero;
            backdropRT.offsetMax = Vector2.zero;
            var backdropImg = backdropGO.AddComponent<Image>();
            backdropImg.color = ColBackdrop;
            backdropImg.raycastTarget = true;

            // 居中主面板 (760 x 520)
            var winGO = new GameObject("Window");
            var winRT = winGO.AddComponent<RectTransform>();
            winRT.SetParent(backdropRT, false);
            winRT.anchorMin = new Vector2(0.5f, 0.5f);
            winRT.anchorMax = new Vector2(0.5f, 0.5f);
            winRT.pivot = new Vector2(0.5f, 0.5f);
            winRT.sizeDelta = new Vector2(760f, 520f);
            var winBg = winGO.AddComponent<Image>();
            winBg.color = ColWindowBg;
            var winOutline = winGO.AddComponent<Outline>();
            winOutline.effectColor = ColBorderAmber;
            winOutline.effectDistance = new Vector2(1.5f, -1.5f);

            // 顶栏
            var headerImg = CreateBox(winRT, "HeaderBar", 0f, 0f, 760f, 40f, ColBlockBg, ColBorderMuted);
            _titleText = CreateLabel(headerImg, "Title", 16f, 0f, 560f, 40f, font, 16, ColTextAmber, TextAnchor.MiddleLeft);
            RegisterClickBox(winRT, "BtnClose", 714f, 6f, 36f, 28f, font, "X", ColBtnDanger, ColBtnDangerHover, ColBorderMuted, ColTextLight, 14, Close);

            // 左栏：当前单件背心独立预览与面板数值 (252 x 436)
            var leftBox = CreateBox(winRT, "LeftColumn", 12f, 48f, 254f, 434f, ColBlockBg, ColBorderMuted);
            _vestPrevBtnGO = RegisterClickBox(leftBox, "BtnPrevVest", 8f, 8f, 34f, 26f, font, "<", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextAmber, 14, () => SwitchVest(-1));
            _vestSwitchLabel = CreateLabel(leftBox, "VestIdxLabel", 10f, 8f, 234f, 26f, font, 12, ColTextLight, TextAnchor.MiddleCenter);
            _vestNextBtnGO = RegisterClickBox(leftBox, "BtnNextVest", 212f, 8f, 34f, 26f, font, ">", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextAmber, 14, () => SwitchVest(1));

            var iconFrame = CreateBox(leftBox, "VestIconFrame", 79f, 42f, 96f, 96f, ColDurBg, ColBorderMuted);
            _vestIcon = CreateIconImage(iconFrame, "VestIconImg", 8f);
            _vestNameText = CreateLabel(leftBox, "VestName", 10f, 144f, 234f, 38f, font, 13, ColTextAmber, TextAnchor.MiddleCenter);
            _vestStatsText = CreateLabel(leftBox, "VestStats", 12f, 186f, 230f, 200f, font, 12, ColTextLight, TextAnchor.UpperLeft);

            RegisterClickBox(leftBox, "BtnRepairPlate", 12f, 392f, 230f, 32f, font,
                LanguageRegistry.IsCurrentChinese() ? "修补当前插板 (至100%)" : "Repair Plate (100%)",
                ColBtnIdle, ColBtnHover, ColBorderAmber, ColTextAmber, 13, OnClickRepairPlate);

            // 右上区：防弹插板槽 + 候选列表 (472 x 238)
            var plateBox = CreateBox(winRT, "PlateSection", 276f, 48f, 472f, 240f, ColBlockBg, ColBorderMuted);
            CreateLabel(plateBox, "PlateHdr", 10f, 4f, 260f, 22f, font, 13, ColTextAmber, TextAnchor.MiddleLeft,
                LanguageRegistry.IsCurrentChinese() ? "【槽位 A】防弹插板 (NIJ 核心防弹)" : "[Slot A] Ballistic Plate");

            var pSlotFrame = CreateBox(plateBox, "PlateCurSlot", 10f, 28f, 452f, 44f, ColCardIdle, ColBorderAmber);
            _plateSlotIcon = CreateIconImage(CreateBox(pSlotFrame, "PIconBox", 6f, 4f, 36f, 36f, ColDurBg, ColBorderMuted), "PIcon", 2f);
            _plateSlotTitle = CreateLabel(pSlotFrame, "PTitle", 48f, 4f, 260f, 20f, font, 12, ColTextLight, TextAnchor.MiddleLeft);
            _plateSlotSub = CreateLabel(pSlotFrame, "PSub", 48f, 22f, 260f, 18f, font, 11, ColTextMuted, TextAnchor.MiddleLeft);

            var pDurBg = CreateBox(pSlotFrame, "PDurBg", 312f, 16f, 64f, 10f, ColDurBg, ColBorderMuted);
            var pDurFillGO = new GameObject("PDurFill");
            _plateDurFillRT = pDurFillGO.AddComponent<RectTransform>();
            _plateDurFillRT.SetParent(pDurBg, false);
            _plateDurFillRT.anchorMin = new Vector2(0f, 0f);
            _plateDurFillRT.anchorMax = new Vector2(1f, 1f);
            _plateDurFillRT.offsetMin = Vector2.zero;
            _plateDurFillRT.offsetMax = Vector2.zero;
            _plateDurFillImg = pDurFillGO.AddComponent<Image>();
            _plateDurFillImg.color = ColTextGood;

            _btnRemovePlateGO = RegisterClickBox(pSlotFrame, "BtnRemPlate", 384f, 9f, 60f, 26f, font,
                LanguageRegistry.IsCurrentChinese() ? "卸下" : "Eject",
                ColBtnDanger, ColBtnDangerHover, ColBorderMuted, ColTextLight, 12, OnClickRemovePlate);

            BuildCandidateRows(plateBox, "PlateCand", 76f, _plateRows, OnClickPlateCandidate);
            _platePageText = CreateLabel(plateBox, "PlatePageTxt", 340f, 214f, 68f, 20f, font, 11, ColTextMuted, TextAnchor.MiddleCenter);
            RegisterClickBox(plateBox, "BtnPlatePrev", 306f, 214f, 30f, 20f, font, "<", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 11, () => ChangePlatePage(-1));
            RegisterClickBox(plateBox, "BtnPlateNext", 412f, 214f, 30f, 20f, font, ">", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 11, () => ChangePlatePage(1));

            // 右下区：功能内衬槽 + 候选列表 (472 x 186)
            var linerBox = CreateBox(winRT, "LinerSection", 276f, 296f, 472f, 186f, ColBlockBg, ColBorderMuted);
            CreateLabel(linerBox, "LinerHdr", 10f, 4f, 260f, 22f, font, 13, ColTextAmber, TextAnchor.MiddleLeft,
                LanguageRegistry.IsCurrentChinese() ? "【槽位 B】功能内衬 (战术增益插件)" : "[Slot B] Functional Liner");

            var lSlotFrame = CreateBox(linerBox, "LinerCurSlot", 10f, 28f, 452f, 40f, ColCardIdle, ColBorderAmber);
            _linerSlotIcon = CreateIconImage(CreateBox(lSlotFrame, "LIconBox", 6f, 4f, 32f, 32f, ColDurBg, ColBorderMuted), "LIcon", 2f);
            _linerSlotTitle = CreateLabel(lSlotFrame, "LTitle", 44f, 2f, 320f, 18f, font, 12, ColTextLight, TextAnchor.MiddleLeft);
            _linerSlotSub = CreateLabel(lSlotFrame, "LSub", 44f, 20f, 320f, 16f, font, 11, ColTextMuted, TextAnchor.MiddleLeft);
            _btnRemoveLinerGO = RegisterClickBox(lSlotFrame, "BtnRemLiner", 384f, 7f, 60f, 26f, font,
                LanguageRegistry.IsCurrentChinese() ? "卸下" : "Eject",
                ColBtnDanger, ColBtnDangerHover, ColBorderMuted, ColTextLight, 12, OnClickRemoveLiner);

            BuildCandidateRows(linerBox, "LinerCand", 72f, _linerRows, OnClickLinerCandidate, compact: true);
            _linerPageText = CreateLabel(linerBox, "LinerPageTxt", 340f, 162f, 68f, 20f, font, 11, ColTextMuted, TextAnchor.MiddleCenter);
            RegisterClickBox(linerBox, "BtnLinerPrev", 306f, 162f, 30f, 20f, font, "<", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 11, () => ChangeLinerPage(-1));
            RegisterClickBox(linerBox, "BtnLinerNext", 412f, 162f, 30f, 20f, font, ">", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 11, () => ChangeLinerPage(1));

            // 底部提示栏
            _statusBannerText = CreateLabel(winRT, "FooterTip", 14f, 488f, 732f, 24f, font, 12, ColTextMuted, TextAnchor.MiddleLeft);

            _canvasGO.SetActive(false);
        }

        private static void BuildCandidateRows(
            RectTransform parent,
            string prefix,
            float startY,
            List<CandidateCardRow> dst,
            Action<int> onRowClick,
            bool compact = false)
        {
            Font font = ResolveUiFont(null);
            float rowH = compact ? 21f : 32f;
            float gap = compact ? 2f : 3f;
            for (int i = 0; i < CARDS_PER_PAGE; i++)
            {
                int rowIdx = i;
                float y = startY + i * (rowH + gap);
                var rowRT = CreateBox(parent, prefix + "_" + i, 10f, y, 452f, rowH, ColCardIdle, ColBorderMuted);
                var rowImg = rowRT.GetComponent<Image>();

                var iconFrame = CreateBox(rowRT, "IconBox", 4f, 2f, rowH - 4f, rowH - 4f, ColDurBg, ColBorderMuted);
                var iconImg = CreateIconImage(iconFrame, "Icon", 1f);
                var titleTxt = CreateLabel(rowRT, "Name", rowH + 6f, compact ? 1f : 2f, compact ? 175f : 270f, compact ? 18f : 16f, font, 11, ColTextLight, TextAnchor.MiddleLeft);
                var subTxt = CreateLabel(rowRT, "Sub", compact ? rowH + 184f : rowH + 6f, compact ? 1f : 17f, compact ? 185f : 335f, compact ? 18f : 14f, font, 10, ColTextMuted, TextAnchor.MiddleLeft);
                var btnLabel = CreateLabel(rowRT, "Act", 392f, 2f, 54f, rowH - 4f, font, 11, ColTextAmber, TextAnchor.MiddleCenter,
                    LanguageRegistry.IsCurrentChinese() ? "[装配]" : "[Equip]");

                var hit = new ClickTarget
                {
                    Rect = rowRT,
                    Bg = rowImg,
                    IdleColor = ColCardIdle,
                    HoverColor = ColCardHover,
                    OnClick = () => onRowClick(rowIdx)
                };
                _clickTargets.Add(hit);

                dst.Add(new CandidateCardRow
                {
                    Root = rowRT.gameObject,
                    Bg = rowImg,
                    Icon = iconImg,
                    Title = titleTxt,
                    Sub = subTxt,
                    BtnLabel = btnLabel,
                    HitTarget = hit
                });
            }
        }

        // ======================================================================
        // 6. 刷新逻辑与玩家交互
        // ======================================================================
        private static void RefreshDataAndView(ItemData preferredVest = null)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null) return;

            bool zh = LanguageRegistry.IsCurrentChinese();
            if (_titleText != null)
            {
                _titleText.text = zh ? "废土军械 · 模块化战术护甲改造台 (Shift+B)" : "Wasteland Arsenal · Modular Armor Workbench (Shift+B)";
            }

            var invs = ArsenalWeaponAffixSystem.GatherAccessibleInventories(out int carriedCount);
            _editableVests.Clear();
            ItemData target = _lockedTargetVest ?? preferredVest;
            if (target != null && ArsenalArmorSystem.IsVestItem(target.itemId))
            {
                _lockedTargetVest = target;
                _editableVests.Add(target);
                _selectedVestIdx = 0;
            }
            else
            {
                _editableVests.AddRange(ArsenalArmorSystem.CollectAllEditableVests(player, invs));
                if (_selectedVestIdx >= _editableVests.Count) _selectedVestIdx = Math.Max(0, _editableVests.Count - 1);
            }

            bool allowSwitch = _lockedTargetVest == null && _editableVests.Count > 1;
            if (_vestPrevBtnGO != null) _vestPrevBtnGO.SetActive(allowSwitch);
            if (_vestNextBtnGO != null) _vestNextBtnGO.SetActive(allowSwitch);

            ScanPartCandidates(invs, carriedCount, zh);

            if (_editableVests.Count == 0)
            {
                RenderEmptyVestState(zh);
                RenderCandidatePages(zh);
                return;
            }

            var vest = _editableVests[_selectedVestIdx];
            ArsenalArmorSystem.TryGetVestSpec(vest.itemId, out var vs);
            bool isWorn = false;
            var wornList = ArsenalArmorSystem.CollectWornVests(player);
            for (int i = 0; i < wornList.Count; i++)
            {
                if (wornList[i].Pointer == vest.Pointer) { isWorn = true; break; }
            }
            bool isCarried = false;
            if (!isWorn && invs != null)
            {
                for (int i = 0; i < carriedCount && i < invs.Count && !isCarried; i++)
                {
                    var inv = invs[i];
                    if (inv == null || inv.itemList == null) continue;
                    for (int j = 0; j < inv.itemList.Count; j++)
                    {
                        if (inv.itemList[j] != null && inv.itemList[j].Pointer == vest.Pointer) { isCarried = true; break; }
                    }
                }
            }

            if (_vestSwitchLabel != null)
            {
                string tag = isWorn
                    ? (zh ? "[已穿戴 · 独立改造]" : "[Worn · Independent]")
                    : (isCarried
                        ? (zh ? "[背包内 · 独立改造]" : "[Bag · Independent]")
                        : (zh ? "[容器/外部 · 独立改造]" : "[Box · Independent]"));
                _vestSwitchLabel.text = _lockedTargetVest != null
                    ? tag
                    : $"{_selectedVestIdx + 1}/{_editableVests.Count} {(isWorn ? (zh ? "[已穿戴]" : "[Worn]") : (zh ? "[背包]" : "[Bag]"))}";
            }

            if (_vestIcon != null)
            {
                var sp = ArsenalArmorSystem.GetIconSprite(vest.itemId);
                _vestIcon.sprite = sp;
                _vestIcon.enabled = sp != null;
            }
            if (_vestNameText != null && vs != null)
            {
                _vestNameText.text = zh ? vs.NameCn : vs.NameEn;
            }

            UpdateLeftStatsPanel(vest, vs, zh);
            UpdateRightSlots(vest, zh);
            RenderCandidatePages(zh);

            if (_statusBannerText != null)
            {
                _statusBannerText.text = !string.IsNullOrEmpty(_feedbackMsg)
                    ? _feedbackMsg
                    : (zh ? "提示：支持直接从随身背包、附近储物箱与智能仓储网内抽取插板或材料（已锁格自动跳过）。"
                          : "Tip: Pulls plates, liners, and repair materials from backpack, nearby chests, or Smart Storage.");
                _statusBannerText.color = !string.IsNullOrEmpty(_feedbackMsg) ? ColTextAmber : ColTextMuted;
            }
        }

        private static void ScanPartCandidates(Il2CppSystem.Collections.Generic.List<InventoryData> invs, int carriedCount, bool zh)
        {
            _plateCandidates.Clear();
            _linerCandidates.Clear();
            if (invs == null) return;

            var seen = new HashSet<IntPtr>();
            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null) continue;
                bool skipLocked = i >= carriedCount;
                if (skipLocked && inv.isLocked) continue;
                bool carried = i < carriedCount;

                for (int j = 0; j < inv.itemList.Count; j++)
                {
                    var it = inv.itemList[j];
                    if (it == null || !seen.Add(it.Pointer)) continue;
                    if (skipLocked && SafeGetProp(it, "AE_ITEM_LOCK") == "1") continue;

                    if (ArsenalArmorSystem.TryGetPlateSpec(it.itemId, out var plate))
                    {
                        float dur = it.durability > 0f ? Mathf.Clamp(it.durability, 0f, plate.MaxDur) : plate.MaxDur;
                        int pct = Mathf.RoundToInt(dur / Math.Max(1f, plate.MaxDur) * 100f);
                        string src = carried ? (zh ? "随身" : "Bag") : (zh ? "容器" : "Box");
                        _plateCandidates.Add(new CandidateEntry
                        {
                            Item = it,
                            IsCarried = carried,
                            Name = zh ? plate.NameCn : plate.NameEn,
                            SubInfo = zh
                                ? $"[{src}] NIJ {ArsenalArmorSystem.ToRoman(plate.NijTier)} | 防+{plate.BonusDef:0} | 耐久 {pct}% | {plate.Weight:0.0}kg"
                                : $"[{src}] NIJ {ArsenalArmorSystem.ToRoman(plate.NijTier)} | Def+{plate.BonusDef:0} | {pct}% | {plate.Weight:0.0}kg"
                        });
                    }
                    else if (ArsenalArmorSystem.TryGetLinerSpec(it.itemId, out var liner))
                    {
                        string src = carried ? (zh ? "随身" : "Bag") : (zh ? "容器" : "Box");
                        _linerCandidates.Add(new CandidateEntry
                        {
                            Item = it,
                            IsCarried = carried,
                            Name = zh ? liner.NameCn : liner.NameEn,
                            SubInfo = zh
                                ? $"[{src}] 重 {liner.Weight:0.0}kg"
                                : $"[{src}] {liner.Weight:0.0}kg"
                        });
                    }
                }
            }
        }

        private static void RenderEmptyVestState(bool zh)
        {
            if (_vestSwitchLabel != null) _vestSwitchLabel.text = "0 / 0";
            if (_vestIcon != null) _vestIcon.enabled = false;
            if (_vestNameText != null) _vestNameText.text = zh ? "未持有模块化携板背心" : "No Modular Vest Found";
            if (_vestStatsText != null)
            {
                _vestStatsText.text = zh
                    ? "请先获取并穿戴或携带以下任一携板背心：\n- JPC 轻量化快拆携板背心\n- 6B43 俄制重型战术防弹衣\n- Crye AVS 联合作战模块化护甲"
                    : "Carry or equip one of:\n- Crye JPC Plate Carrier\n- 6B43 Zabralo Heavy Vest\n- Crye AVS Modular Rig";
            }
            if (_plateSlotIcon != null) _plateSlotIcon.enabled = false;
            if (_plateSlotTitle != null) _plateSlotTitle.text = "-";
            if (_plateSlotSub != null) _plateSlotSub.text = "";
            if (_btnRemovePlateGO != null) _btnRemovePlateGO.SetActive(false);
            if (_linerSlotIcon != null) _linerSlotIcon.enabled = false;
            if (_linerSlotTitle != null) _linerSlotTitle.text = "-";
            if (_linerSlotSub != null) _linerSlotSub.text = "";
            if (_btnRemoveLinerGO != null) _btnRemoveLinerGO.SetActive(false);
        }

        private static void UpdateLeftStatsPanel(ItemData vest, ArsenalArmorSystem.VestSpec vs, bool zh)
        {
            if (_vestStatsText == null || vs == null) return;

            float baseArmor = vs.BaseDef * Mathf.Lerp(0.2f, 1.0f, Mathf.Clamp01(vest.durability / 100f));
            float plateBonus = ArsenalArmorSystem.GetEffectivePlateBonusDef(vest);
            float totalArmor = Mathf.Clamp(baseArmor + plateBonus, 0f, 120f);
            float weight = vest.GetItemTotalWeight();
            int effNij = ArsenalArmorSystem.GetVestEffectiveNijTier(vest);

            var sb = new StringBuilder(220);
            sb.AppendLine(zh ? $"背心自身耐久: {Mathf.RoundToInt(vest.durability)}%" : $"Vest Condition: {Mathf.RoundToInt(vest.durability)}%");
            sb.AppendLine(zh ? $"裸背心防弹分: {baseArmor:0.0} (NIJ {ArsenalArmorSystem.ToRoman(vs.BaseNijTier)})" : $"Base Armor: {baseArmor:0.0} (NIJ {ArsenalArmorSystem.ToRoman(vs.BaseNijTier)})");
            sb.AppendLine(zh ? $"插板贡献加防: +{plateBonus:0.0}" : $"Plate Bonus: +{plateBonus:0.0}");
            sb.AppendLine(zh ? $"背心有效护甲: {totalArmor:0.0}" : $"Effective Armor: {totalArmor:0.0}");
            sb.AppendLine(zh ? $"有效拦截等级: NIJ {ArsenalArmorSystem.ToRoman(effNij)}" : $"Effective Tier: NIJ {ArsenalArmorSystem.ToRoman(effNij)}");
            sb.AppendLine(zh ? $"配置总重: {weight:0.1} kg{(vs.PlateWeightScale < 0.99f ? " (AVS插板减重50%)" : "")}"
                             : $"Total Weight: {weight:0.1} kg{(vs.PlateWeightScale < 0.99f ? " (AVS -50%)" : "")}");
            sb.AppendLine(zh ? $"口袋容量: {vs.InvW}x{vs.InvH} 格 | 移速修正: {vs.SpeedGain:0}%"
                             : $"Pockets: {vs.InvW}x{vs.InvH} | Speed: {vs.SpeedGain:0}%");

            if (ArsenalArmorSystem.TryGetInstalledPlate(vest, out var plate, out float dur) && dur > 0f)
            {
                if (plate.RadPassScale < 0.99f)
                    sb.AppendLine(zh ? $"[板] 穿透辐射 -{Mathf.RoundToInt((1f - plate.RadPassScale) * 100f)}%" : $"[Plate] Rad -{Mathf.RoundToInt((1f - plate.RadPassScale) * 100f)}%");
                if (plate.HpRegen > 0f)
                    sb.AppendLine(zh ? $"[板] 生命再生 +{plate.HpRegen:0.2}/s | 甲壳自愈" : $"[Plate] HP +{plate.HpRegen:0.2}/s | Self-Heal");
            }
            if (ArsenalArmorSystem.TryGetInstalledLiner(vest, out var liner))
            {
                if (liner.BluntDamageMul < 0.99f)
                    sb.AppendLine(zh ? $"[衬] 钝伤破片 -14%" : "[Liner] Blunt/Spall -14%");
                if (liner.ReloadTimeMul < 0.99f)
                    sb.AppendLine(zh ? $"[衬] 换弹耗时 -12%" : "[Liner] Reload -12%");
                if (liner.StaminaRegenBonus > 0f)
                    sb.AppendLine(zh ? $"[衬] 耐力恢复 +{liner.StaminaRegenBonus:0.1}/s" : $"[Liner] Stamina +{liner.StaminaRegenBonus:0.1}/s");
                if (liner.StealthSightScale < 0.99f)
                    sb.AppendLine(zh ? $"[衬] 潜行隐蔽 +14%" : "[Liner] Stealth +14%");
            }

            _vestStatsText.text = sb.ToString();
        }

        private static void UpdateRightSlots(ItemData vest, bool zh)
        {
            if (ArsenalArmorSystem.TryGetInstalledPlate(vest, out var plate, out float dur))
            {
                var pSp = ArsenalArmorSystem.GetIconSprite(plate.RuntimeId);
                if (_plateSlotIcon != null) { _plateSlotIcon.sprite = pSp; _plateSlotIcon.enabled = pSp != null; }
                int pct = Mathf.RoundToInt(Mathf.Clamp01(dur / Math.Max(1f, plate.MaxDur)) * 100f);
                if (_plateSlotTitle != null)
                {
                    _plateSlotTitle.text = zh ? plate.NameCn : plate.NameEn;
                    _plateSlotTitle.color = dur > 0f ? ColTextLight : ColTextBad;
                }
                if (_plateSlotSub != null)
                {
                    _plateSlotSub.text = dur > 0f
                        ? (zh ? $"NIJ {ArsenalArmorSystem.ToRoman(plate.NijTier)} | 有效加防 +{ArsenalArmorSystem.GetEffectivePlateBonusDef(vest):0.0} | 耐久 {pct}%"
                              : $"NIJ {ArsenalArmorSystem.ToRoman(plate.NijTier)} | Def+{ArsenalArmorSystem.GetEffectivePlateBonusDef(vest):0.0} | {pct}%")
                        : (zh ? "【已击碎】急需拆下或修补！" : "[BROKEN] Repair or Eject!");
                }
                if (_plateDurFillRT != null)
                {
                    _plateDurFillRT.anchorMax = new Vector2(Mathf.Clamp01(dur / Math.Max(1f, plate.MaxDur)), 1f);
                    if (_plateDurFillImg != null)
                        _plateDurFillImg.color = pct >= 45 ? ColTextGood : (pct >= 15 ? ColTextAmber : ColTextBad);
                }
                if (_btnRemovePlateGO != null) _btnRemovePlateGO.SetActive(true);
            }
            else
            {
                if (_plateSlotIcon != null) _plateSlotIcon.enabled = false;
                if (_plateSlotTitle != null) { _plateSlotTitle.text = zh ? "空插板槽（未装配防弹插板）" : "Empty Plate Slot"; _plateSlotTitle.color = ColTextMuted; }
                if (_plateSlotSub != null) _plateSlotSub.text = zh ? "点击下方列表中的防弹插板即可直接插入" : "Click a plate below to insert";
                if (_plateDurFillRT != null) _plateDurFillRT.anchorMax = new Vector2(0f, 1f);
                if (_btnRemovePlateGO != null) _btnRemovePlateGO.SetActive(false);
            }

            if (ArsenalArmorSystem.TryGetInstalledLiner(vest, out var liner))
            {
                var lSp = ArsenalArmorSystem.GetIconSprite(liner.RuntimeId);
                if (_linerSlotIcon != null) { _linerSlotIcon.sprite = lSp; _linerSlotIcon.enabled = lSp != null; }
                if (_linerSlotTitle != null) { _linerSlotTitle.text = zh ? liner.NameCn : liner.NameEn; _linerSlotTitle.color = ColTextAmber; }
                if (_linerSlotSub != null) _linerSlotSub.text = zh ? $"已装配功能内衬 ({liner.Weight:0.1}kg)" : $"Installed Liner ({liner.Weight:0.1}kg)";
                if (_btnRemoveLinerGO != null) _btnRemoveLinerGO.SetActive(true);
            }
            else
            {
                if (_linerSlotIcon != null) _linerSlotIcon.enabled = false;
                if (_linerSlotTitle != null) { _linerSlotTitle.text = zh ? "空内衬槽（未装配功能内衬）" : "Empty Liner Slot"; _linerSlotTitle.color = ColTextMuted; }
                if (_linerSlotSub != null) _linerSlotSub.text = zh ? "点击下方列表中的功能内衬即可装配" : "Click a liner below to attach";
                if (_btnRemoveLinerGO != null) _btnRemoveLinerGO.SetActive(false);
            }
        }

        private static void RenderCandidatePages(bool zh)
        {
            int pMaxPage = Math.Max(0, (_plateCandidates.Count - 1) / CARDS_PER_PAGE);
            if (_platePage > pMaxPage) _platePage = pMaxPage;
            if (_platePageText != null) _platePageText.text = $"{_platePage + 1}/{pMaxPage + 1} ({_plateCandidates.Count})";

            int pStart = _platePage * CARDS_PER_PAGE;
            for (int i = 0; i < _plateRows.Count; i++)
            {
                int idx = pStart + i;
                var row = _plateRows[i];
                if (idx < _plateCandidates.Count)
                {
                    var entry = _plateCandidates[idx];
                    row.Root.SetActive(true);
                    var sp = ArsenalArmorSystem.GetIconSprite(entry.Item.itemId);
                    row.Icon.sprite = sp;
                    row.Icon.enabled = sp != null;
                    row.Title.text = entry.Name;
                    row.Sub.text = entry.SubInfo;
                    row.BtnLabel.text = _editableVests.Count > 0 ? (zh ? "[插入]" : "[Fit]") : "";
                }
                else
                {
                    row.Root.SetActive(false);
                }
            }

            int lMaxPage = Math.Max(0, (_linerCandidates.Count - 1) / CARDS_PER_PAGE);
            if (_linerPage > lMaxPage) _linerPage = lMaxPage;
            if (_linerPageText != null) _linerPageText.text = $"{_linerPage + 1}/{lMaxPage + 1} ({_linerCandidates.Count})";

            int lStart = _linerPage * CARDS_PER_PAGE;
            for (int i = 0; i < _linerRows.Count; i++)
            {
                int idx = lStart + i;
                var row = _linerRows[i];
                if (idx < _linerCandidates.Count)
                {
                    var entry = _linerCandidates[idx];
                    row.Root.SetActive(true);
                    var sp = ArsenalArmorSystem.GetIconSprite(entry.Item.itemId);
                    row.Icon.sprite = sp;
                    row.Icon.enabled = sp != null;
                    row.Title.text = entry.Name;
                    row.Sub.text = entry.SubInfo;
                    row.BtnLabel.text = _editableVests.Count > 0 ? (zh ? "[装配]" : "[Fit]") : "";
                }
                else
                {
                    row.Root.SetActive(false);
                }
            }
        }

        private static void SwitchVest(int delta)
        {
            if (_editableVests.Count <= 1) return;
            _selectedVestIdx = (_selectedVestIdx + delta + _editableVests.Count) % _editableVests.Count;
            _feedbackMsg = "";
            RefreshDataAndView();
        }

        private static void ChangePlatePage(int delta)
        {
            int maxPage = Math.Max(0, (_plateCandidates.Count - 1) / CARDS_PER_PAGE);
            if (maxPage == 0) return;
            _platePage = (_platePage + delta + maxPage + 1) % (maxPage + 1);
            RefreshDataAndView(_lockedTargetVest);
        }

        private static void ChangeLinerPage(int delta)
        {
            int maxPage = Math.Max(0, (_linerCandidates.Count - 1) / CARDS_PER_PAGE);
            if (maxPage == 0) return;
            _linerPage = (_linerPage + delta + maxPage + 1) % (maxPage + 1);
            RefreshDataAndView(_lockedTargetVest);
        }

        private static void NotifyUiAfterVestModified(HumanCharacterController player, ItemData vest)
        {
            try { player?.characterData?.inventoryData?.RefreshTotalItemWeight(); } catch { }
            try
            {
                var eqInv = player?.characterData?.characterEquipmentData?.backpackItemData?.inventoryData;
                eqInv?.RefreshTotalItemWeight();
            }
            catch { }
            try { GameController.instance?.RefreshInventoryPanels(); } catch { }
            RefreshDataAndView(vest);
        }

        private static void OnClickPlateCandidate(int rowIndex)
        {
            if (_editableVests.Count == 0) return;
            int idx = _platePage * CARDS_PER_PAGE + rowIndex;
            if (idx < 0 || idx >= _plateCandidates.Count) return;

            var player = GameController.instance?.playerCharacter;
            var vest = _editableVests[_selectedVestIdx];
            var invs = ArsenalWeaponAffixSystem.GatherAccessibleInventories(out int carried);
            bool ok = ArsenalArmorSystem.InstallPlateFromItem(player, vest, _plateCandidates[idx].Item, invs, carried);
            if (ok)
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                _feedbackMsg = zh ? $"已为背心装入【{_plateCandidates[idx].Name}】！" : $"Installed [{_plateCandidates[idx].Name}]!";
                SystemNotificationPanel.ShowNotificationSafe(_feedbackMsg, true);
                NotifyUiAfterVestModified(player, vest);
            }
        }

        private static void OnClickRemovePlate()
        {
            if (_editableVests.Count == 0) return;
            var player = GameController.instance?.playerCharacter;
            var vest = _editableVests[_selectedVestIdx];
            if (ArsenalArmorSystem.UninstallPlate(player, vest))
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                _feedbackMsg = zh ? "已将防弹插板安全拆回背包。" : "Returned ballistic plate to inventory.";
                SystemNotificationPanel.ShowNotificationSafe(_feedbackMsg, true);
                NotifyUiAfterVestModified(player, vest);
            }
        }

        private static void OnClickLinerCandidate(int rowIndex)
        {
            if (_editableVests.Count == 0) return;
            int idx = _linerPage * CARDS_PER_PAGE + rowIndex;
            if (idx < 0 || idx >= _linerCandidates.Count) return;

            var player = GameController.instance?.playerCharacter;
            var vest = _editableVests[_selectedVestIdx];
            var invs = ArsenalWeaponAffixSystem.GatherAccessibleInventories(out _);
            if (ArsenalArmorSystem.InstallLinerFromItem(player, vest, _linerCandidates[idx].Item, invs))
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                _feedbackMsg = zh ? $"已装配功能内衬【{_linerCandidates[idx].Name}】！" : $"Attached liner [{_linerCandidates[idx].Name}]!";
                SystemNotificationPanel.ShowNotificationSafe(_feedbackMsg, true);
                NotifyUiAfterVestModified(player, vest);
            }
        }

        private static void OnClickRemoveLiner()
        {
            if (_editableVests.Count == 0) return;
            var player = GameController.instance?.playerCharacter;
            var vest = _editableVests[_selectedVestIdx];
            if (ArsenalArmorSystem.UninstallLiner(player, vest))
            {
                bool zh = LanguageRegistry.IsCurrentChinese();
                _feedbackMsg = zh ? "已将功能内衬安全拆回背包。" : "Returned liner to inventory.";
                SystemNotificationPanel.ShowNotificationSafe(_feedbackMsg, true);
                NotifyUiAfterVestModified(player, vest);
            }
        }

        private static void OnClickRepairPlate()
        {
            if (_editableVests.Count == 0) return;
            var player = GameController.instance?.playerCharacter;
            var vest = _editableVests[_selectedVestIdx];
            var invs = ArsenalWeaponAffixSystem.GatherAccessibleInventories(out int carried);
            bool ok = ArsenalArmorSystem.TryRepairInstalledPlate(player, vest, invs, carried, out string msg);
            _feedbackMsg = msg;
            if (!string.IsNullOrEmpty(msg)) SystemNotificationPanel.ShowNotificationSafe(msg, true);
            if (ok) NotifyUiAfterVestModified(player, vest);
            else if (_statusBannerText != null)
            {
                _statusBannerText.text = msg;
                _statusBannerText.color = ColTextBad;
            }
        }

        // ======================================================================
        // 7. 塔科夫级写实双头盔全屏视觉遮罩（Altyn 弧面护框/呼吸雾/弹痕 + GPNVG-18 四目框，绝不阻挡鼠标操作）
        // ======================================================================
        private static void UpdateVisorOverlayState(HumanCharacterController player)
        {
            bool invOpen = false;
            try
            {
                var pp = PlayerPanel._instance;
                invOpen = pp != null && pp.gameObject != null && pp.gameObject.activeInHierarchy;
            }
            catch { invOpen = false; }

            bool hideAll = IsOpen || ArsenalDevSupplyUI.IsOpen || invOpen || player == null || player.deadFlag;
            bool altynEnabled = ZedArsenalPlugin.CfgEnableAltynVisorOverlay == null || ZedArsenalPlugin.CfgEnableAltynVisorOverlay.Value;
            bool gpnvgEnabled = ZedArsenalPlugin.CfgEnableGpnvgOverlay == null || ZedArsenalPlugin.CfgEnableGpnvgOverlay.Value;

            bool wantAltyn = !hideAll && altynEnabled && ArsenalArmorSystem.IsWearingAltyn(player) && ArsenalArmorSystem.IsAltynVisorDown;
            bool wantGpnvg = !hideAll && gpnvgEnabled && ArsenalArmorSystem.IsWearingGpnvg18(player) && ArsenalArmorSystem.IsGpnvgNvgActive;

            float dt = Time.unscaledDeltaTime;
            _altynVisorAnim = Mathf.MoveTowards(_altynVisorAnim, wantAltyn ? 1f : 0f, dt * 5.0f);
            _gpnvgOverlayAnim = Mathf.MoveTowards(_gpnvgOverlayAnim, wantGpnvg ? 1f : 0f, dt * 6.5f);

            if (_altynVisorAnim <= 0.005f && _gpnvgOverlayAnim <= 0.005f)
            {
                if (_helmetOverlayCanvasGO != null && _helmetOverlayCanvasGO.activeSelf)
                {
                    _helmetOverlayCanvasGO.SetActive(false);
                }
                return;
            }

            EnsureHelmetOverlayCanvas();
            if (_helmetOverlayCanvasGO == null) return;
            if (!_helmetOverlayOrderSynced && _helmetOverlayCanvas != null)
            {
                try
                {
                    var pp = PlayerPanel._instance;
                    var mainCanvas = pp != null ? pp.GetComponentInParent<Canvas>()?.rootCanvas : null;
                    if (mainCanvas != null && mainCanvas.renderMode == RenderMode.ScreenSpaceOverlay)
                    {
                        _helmetOverlayCanvas.sortingOrder = Math.Min(-100, mainCanvas.sortingOrder - 50);
                        _helmetOverlayOrderSynced = true;
                    }
                }
                catch { }
            }
            if (!_helmetOverlayCanvasGO.activeSelf) _helmetOverlayCanvasGO.SetActive(true);

            // 更新 Altyn 3 层结构（金属铆钉面罩 + 呼气下沿薄雾 + 耐久裂纹）
            bool showAltyn = _altynVisorAnim > 0.005f;
            if (_altynOverlayGroupRT != null)
            {
                _altynOverlayGroupRT.gameObject.SetActive(showAltyn);
                if (showAltyn)
                {
                    // 平滑由上方滑落扣合动画（与机械锁扣音效节奏呼应）
                    float dropY = (1f - _altynVisorAnim) * 220f;
                    _altynOverlayGroupRT.anchoredPosition = new Vector2(0f, dropY);
                    if (_altynVisorImg != null)
                    {
                        _altynVisorImg.enabled = _spAltynVisor != null;
                        _altynVisorImg.color = new Color(1f, 1f, 1f, _altynVisorAnim);
                    }
                    if (_altynFogImg != null)
                    {
                        float fogA = _altynVisorAnim * Mathf.Clamp01(ArsenalArmorSystem.AltynBreathFogPulse) * 0.16f;
                        _altynFogImg.enabled = _spAltynFog != null && fogA > 0.004f;
                        _altynFogImg.color = new Color(1f, 1f, 1f, fogA);
                    }
                    if (_altynCrackImg != null)
                    {
                        float durRatio = ArsenalArmorSystem.GetAltynDurabilityRatio(player);
                        Sprite crackSp = durRatio < 0.40f
                            ? _spAltynCrackHeavy
                            : (durRatio < 0.70f ? _spAltynCrackLight : null);
                        if (crackSp != null)
                        {
                            if (_altynCrackImg.sprite != crackSp) _altynCrackImg.sprite = crackSp;
                            _altynCrackImg.enabled = true;
                            _altynCrackImg.color = new Color(1f, 1f, 1f, _altynVisorAnim * 0.90f);
                        }
                        else
                        {
                            _altynCrackImg.enabled = false;
                        }
                    }
                }
            }

            // 更新 GPNVG-18 四目宽景边框
            if (_gpnvgFrameImg != null)
            {
                bool showGpnvg = _gpnvgOverlayAnim > 0.005f && _spGpnvgFrame != null;
                _gpnvgFrameImg.enabled = showGpnvg;
                if (showGpnvg)
                {
                    _gpnvgFrameImg.color = new Color(1f, 1f, 1f, _gpnvgOverlayAnim);
                }
            }
        }

        private static void SetVisorOverlayVisible(bool show)
        {
            if (!show)
            {
                _altynVisorAnim = 0f;
                _gpnvgOverlayAnim = 0f;
                if (_helmetOverlayCanvasGO != null && _helmetOverlayCanvasGO.activeSelf)
                {
                    _helmetOverlayCanvasGO.SetActive(false);
                }
                return;
            }
        }

        private static void EnsureHelmetOverlayAssets()
        {
            if (_overlaySpritesLoaded) return;
            _overlaySpritesLoaded = true;

            string dir = ResolveOverlaysDir();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;

            _spAltynVisor = LoadOverlaySprite(Path.Combine(dir, "overlay_altyn_visor.png"), "za_ov_altyn_visor");
            _spAltynFog = LoadOverlaySprite(Path.Combine(dir, "overlay_altyn_breath_fog.png"), "za_ov_altyn_fog");
            _spAltynCrackLight = LoadOverlaySprite(Path.Combine(dir, "overlay_altyn_crack_light.png"), "za_ov_altyn_crack_l");
            _spAltynCrackHeavy = LoadOverlaySprite(Path.Combine(dir, "overlay_altyn_crack_heavy.png"), "za_ov_altyn_crack_h");
            _spGpnvgFrame = LoadOverlaySprite(Path.Combine(dir, "overlay_gpnvg18_frame.png"), "za_ov_gpnvg18");
        }

        private static string ResolveOverlaysDir()
        {
            string dir = Path.Combine(Phase2PilotContent.ResolveAssetsDirPath() ?? "", "overlays");
            if (Directory.Exists(dir)) return dir;
            string asmDir = Path.GetDirectoryName(typeof(ArsenalArmorModifyUI).Assembly.Location) ?? "";
            return Path.Combine(asmDir, "assets", "overlays");
        }

        private static Sprite LoadOverlaySprite(string fullPath, string spName)
        {
            if (!File.Exists(fullPath)) return null;
            try
            {
                byte[] rawBytes = File.ReadAllBytes(fullPath);
                var il2cppBytes = new Il2CppStructArray<byte>(rawBytes.Length);
                for (int i = 0; i < rawBytes.Length; i++) il2cppBytes[i] = rawBytes[i];

                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, il2cppBytes, false)) return null;
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                _pinnedOverlayAssets.Add(tex);

                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
                if (sp == null) return null;
                sp.hideFlags = HideFlags.HideAndDontSave;
                sp.name = spName;
                _pinnedOverlayAssets.Add(sp);
                return sp;
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureHelmetOverlayCanvas()
        {
            EnsureHelmetOverlayAssets();
            if (_helmetOverlayCanvasGO != null) return;

            _helmetOverlayCanvasGO = new GameObject("ZA_HelmetOpticalOverlay");
            _helmetOverlayCanvasGO.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_helmetOverlayCanvasGO);

            var c = _helmetOverlayCanvasGO.AddComponent<Canvas>();
            _helmetOverlayCanvas = c;
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = -100; // 位于原版 sortingOrder = 0 的全部主 HUD 下方、但在游戏 2D/3D 世界画面之上

            var sc = _helmetOverlayCanvasGO.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            sc.referenceResolution = new Vector2(1920f, 1080f);
            sc.matchWidthOrHeight = 0.5f;

            var rootRT = _helmetOverlayCanvasGO.GetComponent<RectTransform>();

            // 1) GPNVG-18 四目全景宽景黑羽框架
            _gpnvgFrameImg = CreateFullscreenOverlayLayer(rootRT, "GpnvgFrame", _spGpnvgFrame);

            // 2) Altyn 3 层结构容器（支持滑落动效）
            var altynGo = new GameObject("AltynGroup");
            _altynOverlayGroupRT = altynGo.AddComponent<RectTransform>();
            _altynOverlayGroupRT.SetParent(rootRT, false);
            _altynOverlayGroupRT.anchorMin = Vector2.zero;
            _altynOverlayGroupRT.anchorMax = Vector2.one;
            _altynOverlayGroupRT.offsetMin = Vector2.zero;
            _altynOverlayGroupRT.offsetMax = Vector2.zero;

            _altynFogImg = CreateFullscreenOverlayLayer(_altynOverlayGroupRT, "AltynBreathFog", _spAltynFog);
            _altynCrackImg = CreateFullscreenOverlayLayer(_altynOverlayGroupRT, "AltynCrack", _spAltynCrackLight);
            _altynVisorImg = CreateFullscreenOverlayLayer(_altynOverlayGroupRT, "AltynBaseVisor", _spAltynVisor);
            if (_altynCrackImg != null) _altynCrackImg.enabled = false;
        }

        private static Image CreateFullscreenOverlayLayer(RectTransform parent, string name, Sprite sprite)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = false;
            img.raycastTarget = false;
            img.enabled = sprite != null;
            return img;
        }

        // ======================================================================
        // 8. 统一点选响应与 uGUI 构建辅助工具（复用一套构建与命中逻辑）
        // ======================================================================
        private static void UpdateClickTargetsHoverAndClicks()
        {
            Vector2 mousePos = Input.mousePosition;
            bool clicked = Input.GetMouseButtonDown(0);

            for (int i = 0; i < _clickTargets.Count; i++)
            {
                var t = _clickTargets[i];
                if (t == null || t.Rect == null || !t.Rect.gameObject.activeInHierarchy) continue;

                bool hover = RectTransformUtility.RectangleContainsScreenPoint(t.Rect, mousePos, _uiCam);
                if (hover != t.LastHover)
                {
                    t.LastHover = hover;
                    if (t.Bg != null) t.Bg.color = hover ? t.HoverColor : t.IdleColor;
                }
                if (clicked && hover)
                {
                    t.OnClick?.Invoke();
                    return;
                }
            }
        }

        private static Font ResolveUiFont(Font preferred)
        {
            if (preferred != null)
            {
                _cachedFont = preferred;
                return preferred;
            }
            if (_cachedFont != null) return _cachedFont;
            try { _cachedFont = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return _cachedFont;
        }

        private static RectTransform CreateBox(RectTransform parent, string name, float x, float yTopDown, float w, float h, Color bgColor, Color borderColor)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -yTopDown);
            rt.sizeDelta = new Vector2(w, h);

            var img = go.AddComponent<Image>();
            img.color = bgColor;
            var ol = go.AddComponent<Outline>();
            ol.effectColor = borderColor;
            ol.effectDistance = new Vector2(1f, -1f);
            return rt;
        }

        private static Text CreateLabel(
            RectTransform parent,
            string name,
            float x,
            float yTopDown,
            float w,
            float h,
            Font font,
            int fontSize,
            Color color,
            TextAnchor align,
            string text = "")
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -yTopDown);
            rt.sizeDelta = new Vector2(w, h);

            var txt = go.AddComponent<Text>();
            if (font != null) txt.font = font;
            txt.fontSize = fontSize;
            txt.alignment = align;
            txt.color = color;
            txt.text = text ?? "";
            txt.raycastTarget = false;
            return txt;
        }

        private static Image CreateIconImage(RectTransform parent, string name, float pad)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(pad, pad);
            rt.offsetMax = new Vector2(-pad, -pad);

            var img = go.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        private static GameObject RegisterClickBox(
            RectTransform parent,
            string name,
            float x,
            float yTopDown,
            float w,
            float h,
            Font font,
            string label,
            Color idleColor,
            Color hoverColor,
            Color borderColor,
            Color textColor,
            int fontSize,
            Action onClick)
        {
            var rt = CreateBox(parent, name, x, yTopDown, w, h, idleColor, borderColor);
            var lbl = CreateLabel(rt, "Label", 2f, 0f, w - 4f, h, font, fontSize, textColor, TextAnchor.MiddleCenter, label);
            _clickTargets.Add(new ClickTarget
            {
                Rect = rt,
                Bg = rt.GetComponent<Image>(),
                IdleColor = idleColor,
                HoverColor = hoverColor,
                OnClick = onClick
            });
            return rt.gameObject;
        }

        private static string SafeGetProp(ItemData item, string key)
        {
            if (item == null || string.IsNullOrEmpty(key)) return "";
            try { return item.GetProperty(key) ?? ""; } catch { return ""; }
        }
    }
}
