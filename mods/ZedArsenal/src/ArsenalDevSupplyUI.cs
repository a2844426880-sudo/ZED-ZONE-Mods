using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedArsenal
{
    /// <summary>
    /// ZedArsenal v2.0.0 原生 uGUI「废土军械 · 自由自选补给台」：
    /// - 对齐《废土重工》自由领料台交互体验（分类页签、关键词检索、批量数量切换、分页网格、真实图标与快捷套装）
    /// - 100% 纯原生 UnityEngine.UI，零 IMGUI / 零富文本样式 / 零被裁剪 API
    /// - 严守零剧透隔离：仅当检测到《废土重工》解锁时才展示对应联动军械与生物甲壳板页内条目及联动套装按钮
    /// </summary>
    public static class ArsenalDevSupplyUI
    {
        private static readonly Color ColBackdrop = new Color(0.02f, 0.02f, 0.03f, 0.58f);
        private static readonly Color ColWindowBg = new Color(0.08f, 0.08f, 0.09f, 0.96f);
        private static readonly Color ColBlockBg = new Color(0.12f, 0.12f, 0.14f, 0.96f);
        private static readonly Color ColCardBg = new Color(0.15f, 0.15f, 0.17f, 0.96f);
        private static readonly Color ColBtnIdle = new Color(0.16f, 0.16f, 0.18f, 0.96f);
        private static readonly Color ColBtnHover = new Color(0.28f, 0.23f, 0.14f, 0.98f);
        private static readonly Color ColBtnActive = new Color(0.32f, 0.24f, 0.10f, 0.98f);
        private static readonly Color ColBtnDanger = new Color(0.34f, 0.13f, 0.13f, 0.96f);
        private static readonly Color ColBtnDangerHover = new Color(0.50f, 0.17f, 0.17f, 0.98f);
        private static readonly Color ColBorderAmber = new Color(0.86f, 0.63f, 0.24f, 0.95f);
        private static readonly Color ColBorderMuted = new Color(0.34f, 0.34f, 0.38f, 0.90f);
        private static readonly Color ColTextAmber = new Color(0.95f, 0.80f, 0.45f, 1.0f);
        private static readonly Color ColTextLight = new Color(0.92f, 0.92f, 0.90f, 1.0f);
        private static readonly Color ColTextMuted = new Color(0.66f, 0.68f, 0.72f, 1.0f);
        private static readonly Color ColTextGood = new Color(0.48f, 0.88f, 0.50f, 1.0f);
        private static readonly Color ColInputBg = new Color(0.06f, 0.06f, 0.08f, 0.98f);

        private const int CARDS_PER_PAGE = 10; // 2 列 x 5 行
        private static readonly int[] BatchQtyChoices = { 1, 5, 10, 30, 60 };
        private static readonly string[] CategoryKeys = { "all", "armor", "plates", "guns", "parts", "ammo" };

        private sealed class SupplyEntry
        {
            public int ItemId;
            public string Category;
            public string Name;
            public string Desc;
            public Sprite Icon;
            public bool IsVest;
            public bool IsStackable;
        }

        private sealed class ClickTarget
        {
            public RectTransform Rect;
            public Image Bg;
            public Color IdleColor;
            public Color HoverColor;
            public Func<bool> IsSelected;
            public Color SelectedColor;
            public Action OnClick;
            public bool LastHover;
        }

        private sealed class CardSlot
        {
            public GameObject Root;
            public Image Icon;
            public Text NameTxt;
            public Text DescTxt;
            public Text BtnOneTxt;
            public Text BtnBatchTxt;
        }

        internal static bool IsOpen { get; private set; }
        private static float _closeSuppressUntil = -10f;
        private static float _lastToggleTime = -10f;

        private static GameObject _canvasGO;
        private static Font _cachedFont;
        private static Text _titleText;
        private static InputField _searchInput;
        private static string _lastSearchText = "";
        private static Text _matchStatText;
        private static Text _pageInfoText;
        private static Text _statusBannerText;
        private static GameObject _btnCrossoverKitGO;
        private static GameObject _btnAltCloseGO;

        private static string _activeCategory = "all";
        private static int _batchQty = 10;
        private static int _pageIndex;
        private static string _feedbackMsg = "";

        private static readonly List<ClickTarget> _clickTargets = new List<ClickTarget>(64);
        private static readonly List<Text> _categoryLabels = new List<Text>(6);
        private static readonly List<CardSlot> _cardSlots = new List<CardSlot>(CARDS_PER_PAGE);
        private static readonly List<SupplyEntry> _allEntries = new List<SupplyEntry>(96);
        private static readonly List<SupplyEntry> _filteredEntries = new List<SupplyEntry>(96);

        internal static bool IsInCloseCooldown => Time.unscaledTime < _closeSuppressUntil;

        internal static bool IsTextInputFocused()
        {
            try
            {
                if (_searchInput != null && _searchInput.isFocused) return true;
                var es = EventSystem.current;
                if (es != null && es.currentSelectedGameObject != null &&
                    es.currentSelectedGameObject.GetComponent<InputField>() != null)
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        internal static void Toggle(string initialCategory = null)
        {
            if (Time.unscaledTime - _lastToggleTime < 0.18f) return;
            _lastToggleTime = Time.unscaledTime;
            if (IsOpen) Close();
            else Open(initialCategory);
        }

        internal static void Open(string initialCategory = null)
        {
            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            var im = ItemManager.instance;
            if (player == null || player.deadFlag || im == null) return;

            if (ArsenalArmorModifyUI.IsOpen) ArsenalArmorModifyUI.Close();

            Phase2PilotContent.EnsureRegisteredInItemManager(im);
            ArsenalOverhaulCore.TryApply(im);
            ArsenalArmorSystem.EnsureRegistered(im);

            EnsureCanvas();
            if (!string.IsNullOrEmpty(initialCategory))
            {
                _activeCategory = initialCategory;
            }
            _pageIndex = 0;
            _feedbackMsg = "";
            IsOpen = true;
            _canvasGO.SetActive(true);
            RebuildCatalog(im);
            RefreshView();
        }

        internal static void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            _closeSuppressUntil = Time.unscaledTime + 0.22f;
            try
            {
                var es = EventSystem.current;
                if (es != null && es.currentSelectedGameObject != null)
                {
                    es.SetSelectedGameObject(null);
                }
            }
            catch { }
            if (_canvasGO != null) _canvasGO.SetActive(false);
        }

        internal static void TickUI()
        {
            if (!IsOpen) return;

            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            if (player == null || player.deadFlag)
            {
                Close();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                Close();
                return;
            }

            if (_searchInput != null)
            {
                string cur = _searchInput.text ?? "";
                if (!string.Equals(cur, _lastSearchText, StringComparison.Ordinal))
                {
                    _lastSearchText = cur;
                    _pageIndex = 0;
                    ApplyFilter();
                    RenderPage();
                }
            }

            // 鼠标滚轮翻页
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.05f)
            {
                int totalPages = Math.Max(1, (_filteredEntries.Count + CARDS_PER_PAGE - 1) / CARDS_PER_PAGE);
                if (totalPages > 1)
                {
                    int delta = wheel > 0f ? -1 : 1;
                    _pageIndex = Mathf.Clamp(_pageIndex + delta, 0, totalPages - 1);
                    RenderPage();
                }
            }

            UpdateClickTargets();
        }

        private static void RebuildCatalog(ItemManager im)
        {
            _allEntries.Clear();
            if (im == null) return;

            bool crossover = ArsenalIndustryBridge.IsCrossoverUnlocked(im);
            void Add(int itemId, string cat, string name, string desc, Sprite icon, bool isVest, bool isStackable)
            {
                if (itemId < 1) return;
                _allEntries.Add(new SupplyEntry
                {
                    ItemId = itemId,
                    Category = cat ?? "guns",
                    Name = string.IsNullOrEmpty(name) ? $"Item#{itemId}" : name,
                    Desc = desc ?? "",
                    Icon = icon,
                    IsVest = isVest,
                    IsStackable = isStackable
                });
            }

            ArsenalArmorSystem.CollectArmorSupplyEntries(Add, crossover);
            Phase2PilotContent.CollectArsenalCatalogEntries(im, Add);

            if (_btnCrossoverKitGO != null && _btnAltCloseGO != null)
            {
                _btnCrossoverKitGO.SetActive(crossover);
                _btnAltCloseGO.SetActive(!crossover);
            }
        }

        private static void ApplyFilter()
        {
            _filteredEntries.Clear();
            string kw = (_lastSearchText ?? "").Trim();
            for (int i = 0; i < _allEntries.Count; i++)
            {
                var e = _allEntries[i];
                if (!string.Equals(_activeCategory, "all", StringComparison.Ordinal) &&
                    !string.Equals(e.Category, _activeCategory, StringComparison.Ordinal))
                {
                    continue;
                }
                if (kw.Length > 0)
                {
                    bool hitName = e.Name != null && e.Name.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool hitDesc = e.Desc != null && e.Desc.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hitName && !hitDesc) continue;
                }
                _filteredEntries.Add(e);
            }
        }

        private static void RefreshView()
        {
            bool zh = LanguageRegistry.IsCurrentChinese();
            if (_titleText != null)
            {
                _titleText.text = zh
                    ? "废土军械 v2.0 · 自由自选补给台"
                    : "Wasteland Arsenal v2.0 · Supply Picker";
            }

            UpdateCategoryCounts(zh);
            ApplyFilter();
            RenderPage();
            UpdateStatusText(zh);
        }

        private static void UpdateCategoryCounts(bool zh)
        {
            int[] cnt = new int[CategoryKeys.Length];
            cnt[0] = _allEntries.Count;
            for (int i = 0; i < _allEntries.Count; i++)
            {
                string cat = _allEntries[i].Category;
                for (int k = 1; k < CategoryKeys.Length; k++)
                {
                    if (string.Equals(cat, CategoryKeys[k], StringComparison.Ordinal))
                    {
                        cnt[k]++;
                        break;
                    }
                }
            }
            string[] cnNames = { "全部", "2.0护具", "插板/内衬", "定制枪械", "战术配件", "弹药/弹匣" };
            string[] enNames = { "All", "2.0 Armor", "Plates/Liners", "Custom Guns", "Attachments", "Ammo/Mags" };
            for (int k = 0; k < _categoryLabels.Count && k < CategoryKeys.Length; k++)
            {
                string nm = zh ? cnNames[k] : enNames[k];
                _categoryLabels[k].text = $"{nm} ({cnt[k]})";
            }
        }

        private static void RenderPage()
        {
            bool zh = LanguageRegistry.IsCurrentChinese();
            int totalPages = Math.Max(1, (_filteredEntries.Count + CARDS_PER_PAGE - 1) / CARDS_PER_PAGE);
            if (_pageIndex >= totalPages) _pageIndex = totalPages - 1;
            if (_pageIndex < 0) _pageIndex = 0;

            if (_matchStatText != null)
            {
                _matchStatText.text = zh
                    ? $"共匹配 {_filteredEntries.Count}/{_allEntries.Count} 款（满包自动掉脚边）"
                    : $"Matched {_filteredEntries.Count}/{_allEntries.Count} (full bag drops at feet)";
            }

            int startIdx = _pageIndex * CARDS_PER_PAGE;
            int endIdx = Math.Min(_filteredEntries.Count, startIdx + CARDS_PER_PAGE);
            for (int i = 0; i < _cardSlots.Count; i++)
            {
                var slot = _cardSlots[i];
                int idx = startIdx + i;
                if (idx < _filteredEntries.Count)
                {
                    var e = _filteredEntries[idx];
                    slot.Root.SetActive(true);
                    slot.Icon.sprite = e.Icon;
                    slot.Icon.enabled = e.Icon != null;
                    slot.NameTxt.text = e.Name;
                    slot.DescTxt.text = e.Desc;
                    slot.BtnOneTxt.text = zh ? "领 ×1" : "Get ×1";
                    slot.BtnBatchTxt.text = zh ? $"领 ×{_batchQty}" : $"Get ×{_batchQty}";
                }
                else
                {
                    slot.Root.SetActive(false);
                }
            }

            if (_pageInfoText != null)
            {
                if (_filteredEntries.Count == 0)
                {
                    _pageInfoText.text = zh ? "当前筛选条件无匹配物品，可点【清空】或切换顶部页签" : "No matching items.";
                }
                else
                {
                    _pageInfoText.text = zh
                        ? $"滚轮或点两侧翻页：第 {_pageIndex + 1}/{totalPages} 页（显示 {startIdx + 1}-{endIdx} / {_filteredEntries.Count} 项）"
                        : $"Page {_pageIndex + 1}/{totalPages} (Items {startIdx + 1}-{endIdx} of {_filteredEntries.Count})";
                }
            }
        }

        private static void UpdateStatusText(bool zh)
        {
            if (_statusBannerText == null) return;
            if (!string.IsNullOrEmpty(_feedbackMsg))
            {
                _statusBannerText.text = _feedbackMsg;
                _statusBannerText.color = ColTextGood;
            }
            else
            {
                _statusBannerText.text = zh
                    ? "提示：可单独挑选单件防弹衣/插板/枪械，或用下方一键套装；领出的战术背心默认不带插板，便于左键【改造护甲】测试。"
                    : "Tip: Spawn single vests, plates, guns, or full kits below. Spawned vests start with empty plate slots for clean testing.";
                _statusBannerText.color = ColTextMuted;
            }
        }

        private static void OnClickGiveCardItem(int slotIdx, int count)
        {
            int idx = _pageIndex * CARDS_PER_PAGE + slotIdx;
            if (idx < 0 || idx >= _filteredEntries.Count) return;

            var im = ItemManager.instance;
            if (im == null) return;
            var e = _filteredEntries[idx];
            int given = Phase2PilotContent.GiveSingleArsenalItemToPlayer(im, e.ItemId, count, e.IsVest);
            bool zh = LanguageRegistry.IsCurrentChinese();
            _feedbackMsg = zh
                ? $"已发放【{e.Name}】×{given}（优先进包，满格已自动放脚边可捡）"
                : $"Granted [{e.Name}] ×{given}";
            UpdateStatusText(zh);
        }

        private static void EnsureCanvas()
        {
            if (_canvasGO != null) return;

            Font font = ResolveUiFont();
            bool zh = LanguageRegistry.IsCurrentChinese();

            _canvasGO = new GameObject("ZA_DevSupplyCanvas");
            _canvasGO.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_canvasGO);

            var canvas = _canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 525;

            var scaler = _canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            _canvasGO.AddComponent<GraphicRaycaster>();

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

            var winRT = CreateCenteredWindow(backdropRT, 960f, 640f);

            // 顶栏
            var hdr = CreateBox(winRT, "HeaderBar", 0f, 0f, 960f, 42f, ColBlockBg, ColBorderMuted);
            _titleText = CreateLabel(hdr, "Title", 16f, 0f, 760f, 42f, font, 16, ColTextAmber, TextAnchor.MiddleLeft);
            RegisterButton(winRT, "BtnClose", 864f, 7f, 84f, 28f, font,
                zh ? "关闭 [Esc]" : "Close [Esc]", ColBtnDanger, ColBtnDangerHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnDanger, Close);

            // 第 1 行：6 分类页签
            float tabW = (936f - 5f * 6f) / 6f;
            _categoryLabels.Clear();
            for (int i = 0; i < CategoryKeys.Length; i++)
            {
                string key = CategoryKeys[i];
                float x = 12f + i * (tabW + 6f);
                var (_, lbl) = RegisterButton(winRT, "Tab_" + key, x, 50f, tabW, 30f, font, key,
                    ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                    () => string.Equals(_activeCategory, key, StringComparison.Ordinal), ColBtnActive,
                    () =>
                    {
                        _activeCategory = key;
                        _pageIndex = 0;
                        ApplyFilter();
                        RenderPage();
                    });
                _categoryLabels.Add(lbl);
            }

            // 第 2 行：搜索框 + 清空 + 批量份数 + 匹配统计
            CreateLabel(winRT, "FilterLbl", 12f, 91f, 46f, 24f, font, 12, ColTextLight, TextAnchor.MiddleLeft,
                zh ? "筛选：" : "Find:");
            _searchInput = CreateInputField(winRT, 60f, 88f, 224f, 28f, font,
                zh ? "输入名称或关键词筛选..." : "Search name or keyword...");

            RegisterButton(winRT, "BtnClearSearch", 290f, 88f, 54f, 28f, font,
                zh ? "清空" : "Clear", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnIdle,
                () =>
                {
                    if (_searchInput != null) _searchInput.text = "";
                    _lastSearchText = "";
                    _pageIndex = 0;
                    ApplyFilter();
                    RenderPage();
                });

            CreateLabel(winRT, "BatchLbl", 356f, 91f, 66f, 24f, font, 12, ColTextLight, TextAnchor.MiddleLeft,
                zh ? "批量份数：" : "Batch:");
            for (int i = 0; i < BatchQtyChoices.Length; i++)
            {
                int qv = BatchQtyChoices[i];
                float bx = 424f + i * 52f;
                RegisterButton(winRT, "Qty_" + qv, bx, 88f, 48f, 28f, font, $"×{qv}",
                    ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextAmber, 12,
                    () => _batchQty == qv, ColBtnActive,
                    () =>
                    {
                        _batchQty = qv;
                        RenderPage();
                    });
            }

            _matchStatText = CreateLabel(winRT, "MatchStat", 690f, 91f, 258f, 24f, font, 11, ColTextMuted, TextAnchor.MiddleRight);

            // 中部：2 列 x 5 行固定对象池卡片网格
            _cardSlots.Clear();
            float cardW = 462f;
            float cardH = 74f;
            float colGap = 12f;
            float rowStride = 79f;
            for (int i = 0; i < CARDS_PER_PAGE; i++)
            {
                int slotIdx = i;
                int row = i / 2;
                int col = i % 2;
                float cx = 12f + col * (cardW + colGap);
                float cy = 126f + row * rowStride;

                var cardRT = CreateBox(winRT, "SupplyCard_" + i, cx, cy, cardW, cardH, ColCardBg, ColBorderMuted);
                var iconFrame = CreateBox(cardRT, "IconFrame", 8f, 8f, 58f, 58f, ColInputBg, ColBorderMuted);
                var iconImg = CreateIconImage(iconFrame, "Icon", 3f);

                var nameTxt = CreateLabel(cardRT, "Name", 74f, 6f, 300f, 20f, font, 12, ColTextAmber, TextAnchor.MiddleLeft);
                var descTxt = CreateLabel(cardRT, "Desc", 74f, 27f, 300f, 42f, font, 10, ColTextLight, TextAnchor.UpperLeft);

                var (_, btnOneLbl) = RegisterButton(cardRT, "BtnOne", 382f, 6f, 72f, 29f, font, "领 ×1",
                    ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 11,
                    null, ColBtnIdle, () => OnClickGiveCardItem(slotIdx, 1));
                var (_, btnBatchLbl) = RegisterButton(cardRT, "BtnBatch", 382f, 39f, 72f, 29f, font, "领 ×10",
                    ColBtnIdle, ColBtnHover, ColBorderAmber, ColTextAmber, 11,
                    null, ColBtnIdle, () => OnClickGiveCardItem(slotIdx, _batchQty));

                _cardSlots.Add(new CardSlot
                {
                    Root = cardRT.gameObject,
                    Icon = iconImg,
                    NameTxt = nameTxt,
                    DescTxt = descTxt,
                    BtnOneTxt = btnOneLbl,
                    BtnBatchTxt = btnBatchLbl
                });
            }

            // 翻页栏
            RegisterButton(winRT, "BtnPrevPage", 12f, 526f, 88f, 26f, font,
                zh ? "上一页" : "Prev", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnIdle, () => ChangePage(-1));
            _pageInfoText = CreateLabel(winRT, "PageInfo", 108f, 526f, 744f, 26f, font, 12, ColTextMuted, TextAnchor.MiddleCenter);
            RegisterButton(winRT, "BtnNextPage", 860f, 526f, 88f, 26f, font,
                zh ? "下一页" : "Next", ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnIdle, () => ChangePage(1));

            // 底部快捷套装栏（4 等分）
            float qW = (936f - 3f * 8f) / 4f;
            RegisterButton(winRT, "BtnKitArmorAll", 12f, 562f, qW, 34f, font,
                zh ? "一键领 2.0 全套护具(20)" : "All 2.0 Armor Kit (20)",
                ColBtnIdle, ColBtnHover, ColBorderAmber, ColTextAmber, 12,
                null, ColBtnIdle, () =>
                {
                    Phase2PilotContent.SpawnArmorOnlyTestKitByHotkey(onlyVestsAndMods: false);
                    _feedbackMsg = zh ? "已触发发放 2.0 全套基础战术护具（20件）！" : "Spawned full 2.0 armor kit!";
                    UpdateStatusText(zh);
                });
            RegisterButton(winRT, "BtnKitVestMod", 12f + (qW + 8f) * 1f, 562f, qW, 34f, font,
                zh ? "仅领 3背心+全插板/内衬" : "3 Vests + Plates & Liners",
                ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnIdle, () =>
                {
                    Phase2PilotContent.SpawnArmorOnlyTestKitByHotkey(onlyVestsAndMods: true);
                    _feedbackMsg = zh ? "已发放 3 件洁净携板背心及全套基础插板与内衬！" : "Spawned 3 clean vests + plates/liners!";
                    UpdateStatusText(zh);
                });
            RegisterButton(winRT, "BtnKitArsenalAll", 12f + (qW + 8f) * 2f, 562f, qW, 34f, font,
                zh ? "一键领 定制枪+配件+护具全套" : "Full Arsenal + Armor Kit",
                ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnIdle, () =>
                {
                    Phase2PilotContent.SpawnPilotTestKitByHotkey();
                    _feedbackMsg = zh ? "已触发发放全套定制枪械、配件与 2.0 护具测试包！" : "Spawned full Arsenal test kit!";
                    UpdateStatusText(zh);
                });

            var (crossGo, _) = RegisterButton(winRT, "BtnKitCrossover", 12f + (qW + 8f) * 3f, 562f, qW, 34f, font,
                zh ? "一键领 重工联动重武+生物板" : "Crossover Kit",
                ColBtnIdle, ColBtnHover, ColBorderAmber, ColTextAmber, 12,
                null, ColBtnIdle, () =>
                {
                    Phase2PilotContent.SpawnCrossoverTestKitByHotkey();
                    _feedbackMsg = zh ? "已发放重工联动重型武器与活体甲壳板套装！" : "Spawned crossover kit!";
                    UpdateStatusText(zh);
                });
            _btnCrossoverKitGO = crossGo;

            var (altCloseGo, _) = RegisterButton(winRT, "BtnKitAltClose", 12f + (qW + 8f) * 3f, 562f, qW, 34f, font,
                zh ? "完成领取并关闭" : "Done & Close",
                ColBtnIdle, ColBtnHover, ColBorderMuted, ColTextLight, 12,
                null, ColBtnIdle, Close);
            _btnAltCloseGO = altCloseGo;

            _statusBannerText = CreateLabel(winRT, "FooterStatus", 14f, 604f, 932f, 24f, font, 12, ColTextMuted, TextAnchor.MiddleLeft);
            _canvasGO.SetActive(false);
        }

        private static void ChangePage(int delta)
        {
            int totalPages = Math.Max(1, (_filteredEntries.Count + CARDS_PER_PAGE - 1) / CARDS_PER_PAGE);
            if (totalPages <= 1) return;
            _pageIndex = (_pageIndex + delta + totalPages) % totalPages;
            RenderPage();
        }

        private static void UpdateClickTargets()
        {
            Vector2 mousePos = Input.mousePosition;
            bool clicked = Input.GetMouseButtonDown(0);

            for (int i = 0; i < _clickTargets.Count; i++)
            {
                var t = _clickTargets[i];
                if (t == null || t.Rect == null || !t.Rect.gameObject.activeInHierarchy) continue;

                bool selected = t.IsSelected != null && t.IsSelected();
                bool hover = RectTransformUtility.RectangleContainsScreenPoint(t.Rect, mousePos, null);
                Color desired = selected ? t.SelectedColor : (hover ? t.HoverColor : t.IdleColor);
                if (t.Bg != null && t.Bg.color != desired)
                {
                    t.Bg.color = desired;
                }
                t.LastHover = hover;

                if (clicked && hover)
                {
                    t.OnClick?.Invoke();
                    return;
                }
            }
        }

        private static RectTransform CreateCenteredWindow(RectTransform parent, float w, float h)
        {
            var go = new GameObject("Window");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);

            var bg = go.AddComponent<Image>();
            bg.color = ColWindowBg;
            var ol = go.AddComponent<Outline>();
            ol.effectColor = ColBorderAmber;
            ol.effectDistance = new Vector2(1.5f, -1.5f);
            return rt;
        }

        private static InputField CreateInputField(RectTransform parent, float x, float yTopDown, float w, float h, Font font, string placeholder)
        {
            var rt = CreateBox(parent, "SearchInput", x, yTopDown, w, h, ColInputBg, ColBorderAmber);
            var img = rt.GetComponent<Image>();
            img.raycastTarget = true;

            var phTxt = CreateLabel(rt, "Placeholder", 8f, 0f, w - 16f, h, font, 12, ColTextMuted, TextAnchor.MiddleLeft, placeholder);
            var txtComp = CreateLabel(rt, "Text", 8f, 0f, w - 16f, h, font, 12, ColTextLight, TextAnchor.MiddleLeft, "");
            txtComp.supportRichText = false;

            var input = rt.gameObject.AddComponent<InputField>();
            input.targetGraphic = img;
            input.textComponent = txtComp;
            input.placeholder = phTxt;
            input.text = "";
            return input;
        }

        private static Font ResolveUiFont()
        {
            if (_cachedFont != null) return _cachedFont;
            try
            {
                var cep = UnityEngine.Object.FindObjectOfType<CharacterEquipmentPanel>();
                if (cep != null && cep.defaultTextFont != null)
                {
                    _cachedFont = cep.defaultTextFont;
                    return _cachedFont;
                }
            }
            catch { }
            try
            {
                var fonts = Resources.FindObjectsOfTypeAll<Font>();
                if (fonts != null && fonts.Length > 0)
                {
                    for (int i = 0; i < fonts.Length; i++)
                    {
                        if (fonts[i] != null && !string.Equals(fonts[i].name, "Arial", StringComparison.OrdinalIgnoreCase))
                        {
                            _cachedFont = fonts[i];
                            return _cachedFont;
                        }
                    }
                    _cachedFont = fonts[0];
                    return _cachedFont;
                }
            }
            catch { }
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
            txt.supportRichText = false;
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

        private static (GameObject go, Text lbl) RegisterButton(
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
            Func<bool> isSelected,
            Color selectedColor,
            Action onClick)
        {
            var rt = CreateBox(parent, name, x, yTopDown, w, h, idleColor, borderColor);
            var lbl = CreateLabel(rt, "Label", 3f, 0f, w - 6f, h, font, fontSize, textColor, TextAnchor.MiddleCenter, label);
            _clickTargets.Add(new ClickTarget
            {
                Rect = rt,
                Bg = rt.GetComponent<Image>(),
                IdleColor = idleColor,
                HoverColor = hoverColor,
                IsSelected = isSelected,
                SelectedColor = selectedColor,
                OnClick = onClick
            });
            return (rt.gameObject, lbl);
        }
    }
}
