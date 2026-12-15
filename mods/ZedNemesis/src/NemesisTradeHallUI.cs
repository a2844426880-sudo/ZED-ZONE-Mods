using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace ZedNemesis
{
    internal static class NemesisTradeHallUI
    {
        private enum HallTab
        {
            Buy = 0,
            Sell = 1,
            Bounties = 2,
            Services = 3,
        }

        private enum BuyFilter
        {
            All = 0,
            Ammo = 1,
            Weapons = 2,
            Gear = 3,
            Medical = 4,
        }

        internal static bool IsOpen { get; private set; }
        internal static IntPtr RaycasterPtr { get; private set; } = IntPtr.Zero;

        private static NemesisFaction _activeFaction = NemesisFaction.IronOrder;
        private static NemesisHumanUnit _activeMerchantUnit;
        private static HallTab _activeTab = HallTab.Buy;
        private static BuyFilter _buyFilter = BuyFilter.All;
        private static bool _sellOnlyHot;
        private static float _confirmBulkSellUntil;
        private static string _statusMessage = "欢迎来到多派系战地补给站，所有交易均使用原版废土钞票实时结算。";
        private static Color _statusColor = new Color(0.84f, 0.86f, 0.90f, 1f);
        private static float _uiSyncTimer;
        private static int _lastKnownCash = int.MinValue;

        // Strong references to prevent Il2Cpp GC collection
        private static readonly List<UnityEngine.Object> _pinnedAssets = new List<UnityEngine.Object>(32);
        private static readonly List<UnityAction> _staticActions = new List<UnityAction>(24);
        private static readonly List<UnityAction> _dynamicActions = new List<UnityAction>(128);
        private static readonly Dictionary<Texture2D, Sprite> _nineSliceCache = new Dictionary<Texture2D, Sprite>();

        private static GameObject _canvasGo;
        private static Canvas _canvas;
        private static GraphicRaycaster _raycaster;
        private static Font _uiFont;

        // Shared textures / sprites
        private static Texture2D _texDim;
        private static Texture2D _texPanelBg;
        private static Texture2D _texCardBg;
        private static Texture2D _texCardLockedBg;
        private static Texture2D _texHeaderBg;
        private static Texture2D _texBtnNormal;
        private static Texture2D _texBtnAccent;
        private static Texture2D _texBtnDanger;
        private static Texture2D _texBtnDisabled;
        private static Texture2D _texBarTrack;
        private static Texture2D _texWhite;

        // Persistent Header / Sidebar / Footer controls
        private static Image _factionBarImg;
        private static Text _titleTxt;
        private static Text _subTitleTxt;
        private static Text _presenceBadgeTxt;
        private static Button _switchIronBtn;
        private static Image _switchIronBg;
        private static Button _switchMercBtn;
        private static Image _switchMercBg;

        private static Text _trustBadgeTxt;
        private static Text _trustDetailTxt;
        private static Image _repBarFill;
        private static Text _cashTxt;
        private static Text _restockTxt;

        private static GameObject _iceBreakBannerGo;
        private static Text _iceBreakBannerTxt;
        private static Button _iceBreakBtn;
        private static Text _iceBreakBtnTxt;

        private static readonly Image[] _tabBtnBgs = new Image[4];
        private static readonly Text[] _tabBtnTxts = new Text[4];
        private static Text _quoteTxt;
        private static GameObject _vanillaTradeBtnGo;

        private static RectTransform _rightBodyRt;
        private static GameObject _filterBarGo;
        private static readonly Image[] _buyFilterBgs = new Image[5];
        private static readonly Text[] _buyFilterTxts = new Text[5];
        private static GameObject _sellTopBarGo;
        private static Text _sellHotBannerTxt;
        private static Button _sellHotToggleBtn;
        private static Text _sellHotToggleTxt;
        private static Button _sellAllMiscBtn;
        private static Text _sellAllMiscTxt;

        private static GameObject _bountyTopBarGo;
        private static Text _bountyBannerTxt;

        private static ScrollRect _scrollRect;
        private static RectTransform _viewportRt;
        private static RectTransform _contentRt;
        private static Text _footerStatusTxt;

        internal static void OpenForFaction(NemesisFaction faction, NemesisHumanUnit merchantUnit = null)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null || player.deadFlag)
                return;

            NemesisFactionTradeSystem.EnsureLoaded(gc);

            _activeFaction = NemesisFactionTradeSystem.Profiles.ContainsKey(faction)
                ? faction
                : NemesisFaction.IronOrder;
            _activeMerchantUnit = merchantUnit;
            if (_activeMerchantUnit != null && _activeMerchantUnit.IsAlive)
            {
                _activeMerchantUnit.PausePatrolForTrade(30f);
            }

            _confirmBulkSellUntil = 0f;
            _lastKnownCash = int.MinValue;

            EnsureUiBuilt();
            if (_canvasGo == null) return;

            IsOpen = true;
            _canvasGo.SetActive(true);
            try
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
                MouseController.InvalidateCursorCache();
            }
            catch { }

            if (_activeFaction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                _activeTab = HallTab.Services;
                SetStatus("你当前正在被钢铁秩序通缉！军官拒绝供货，可在【战术服务】缴纳和解金撤缉。", new Color(0.98f, 0.56f, 0.32f, 1f));
            }
            else if (!NemesisFactionTradeSystem.IsFactionTradingUnlocked(_activeFaction, gc))
            {
                SetStatus("黑曜雇佣兵尚未对你的频道开放：点击上方破冰按钮递交暗号即可解锁全阵营军火与服务。", new Color(0.86f, 0.72f, 1.00f, 1f));
            }
            else
            {
                string modeStr = _activeMerchantUnit != null ? "现场直连交易中" : "战地无线电档案终端";
                SetStatus($"已接通{NemesisFactionTradeSystem.GetProfile(_activeFaction).DisplayName}（{modeStr}）。", new Color(0.75f, 0.90f, 0.80f, 1f));
            }

            RefreshAllView(resetScroll: true);
            PlayOpenCloseClip();
        }

        internal static void Close(bool silent = false)
        {
            if (!IsOpen)
            {
                if (_canvasGo != null && _canvasGo.activeSelf) _canvasGo.SetActive(false);
                return;
            }

            IsOpen = false;
            _activeMerchantUnit = null;
            _confirmBulkSellUntil = 0f;
            NemesisManager.BlockClickUntil = Time.unscaledTime + 0.25f;

            if (_canvasGo != null)
            {
                _canvasGo.SetActive(false);
            }
            try
            {
                MouseController.InvalidateCursorCache();
            }
            catch { }

            if (!silent) PlayOpenCloseClip();
        }

        internal static void Tick(float dt)
        {
            if (!IsOpen) return;

            try
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            catch { }

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.deadFlag)
            {
                Close(silent: true);
                return;
            }

            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Tab))
            {
                Close();
                return;
            }

            // Close cleanly if merchant dies or turns hostile mid-conversation
            if (_activeMerchantUnit != null)
            {
                if (_activeMerchantUnit.IsDeadOrDying())
                {
                    Close();
                    NemesisManager.ShowAlertToast("对方人员已倒下，战地交易被迫中断！", true);
                    return;
                }
                if (_activeFaction == NemesisFaction.IronOrder && !NemesisFactionDiplomacy.IsPlayerFriendlyToIronOrder(_activeMerchantUnit))
                {
                    _activeMerchantUnit = null;
                    RefreshHeader();
                }
            }

            _uiSyncTimer -= dt;
            if (_uiSyncTimer <= 0f)
            {
                _uiSyncTimer = 0.25f;
                int curCash = player.characterData != null ? Mathf.FloorToInt(player.characterData.currency) : 0;
                if (curCash != _lastKnownCash)
                {
                    RefreshHeader();
                }
                if (_confirmBulkSellUntil > 0f && Time.unscaledTime > _confirmBulkSellUntil)
                {
                    _confirmBulkSellUntil = 0f;
                    if (_sellAllMiscTxt != null) _sellAllMiscTxt.text = "一键售出本页杂物";
                }
            }
        }

        private static void SetStatus(string msg, Color col)
        {
            _statusMessage = msg ?? string.Empty;
            _statusColor = col;
            if (_footerStatusTxt != null)
            {
                _footerStatusTxt.text = _statusMessage;
                _footerStatusTxt.color = _statusColor;
            }
        }

        private static void SwitchFaction(NemesisFaction target)
        {
            if (_activeFaction == target) return;
            _activeFaction = target;
            _activeMerchantUnit = null;
            _confirmBulkSellUntil = 0f;
            var prof = NemesisFactionTradeSystem.GetProfile(target);
            SetStatus($"已切换至 [{prof.DisplayName}] 档案视图。", new Color(0.84f, 0.88f, 0.94f, 1f));
            RefreshAllView(resetScroll: true);
        }

        private static void SwitchTab(HallTab tab)
        {
            _activeTab = tab;
            _confirmBulkSellUntil = 0f;
            RefreshAllView(resetScroll: true);
        }

        private static void RefreshAllView(bool resetScroll)
        {
            if (_canvasGo == null) return;
            RefreshHeader();
            RefreshSidebar();
            RefreshContentArea(resetScroll);
        }

        private static void RefreshHeader()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var prof = NemesisFactionTradeSystem.GetProfile(_activeFaction);
            var st = NemesisFactionTradeSystem.GetStanding(_activeFaction, gc);
            int trustLv = NemesisFactionTradeSystem.GetTrustLevel(_activeFaction, gc);
            float buyDisc = NemesisFactionTradeSystem.GetBuyDiscount(_activeFaction, gc);
            float sellMult = NemesisFactionTradeSystem.GetSellMultiplier(_activeFaction, gc);
            bool unlocked = NemesisFactionTradeSystem.IsFactionTradingUnlocked(_activeFaction, gc);

            if (_factionBarImg != null) _factionBarImg.color = prof.ThemeColor;
            if (_titleTxt != null)
            {
                _titleTxt.text = prof.DisplayName;
                _titleTxt.color = Color.Lerp(prof.ThemeColor, Color.white, 0.40f);
            }
            if (_subTitleTxt != null) _subTitleTxt.text = prof.SubTitle;

            if (_presenceBadgeTxt != null)
            {
                bool liveMerchant = _activeMerchantUnit != null && _activeMerchantUnit.IsAlive;
                _presenceBadgeTxt.text = liveMerchant ? "● 现场直连交易" : "○ 无线电总台档案";
                _presenceBadgeTxt.color = liveMerchant
                    ? new Color(0.45f, 0.92f, 0.62f, 1f)
                    : new Color(0.88f, 0.72f, 0.42f, 1f);
            }

            UpdateSwitchPillStyle(_switchIronBg, _activeFaction == NemesisFaction.IronOrder, new Color(0.18f, 0.44f, 0.60f, 1f));
            UpdateSwitchPillStyle(_switchMercBg, _activeFaction == NemesisFaction.ObsidianMercs, new Color(0.46f, 0.24f, 0.68f, 1f));

            int cash = (player != null && player.characterData != null) ? Mathf.FloorToInt(player.characterData.currency) : 0;
            _lastKnownCash = cash;
            if (_cashTxt != null) _cashTxt.text = $"随身现金：${cash:N0}";

            int restockDays = NemesisFactionTradeSystem.GetDaysUntilNextRestock(_activeFaction, gc);
            if (_restockTxt != null) _restockTxt.text = $"补货刷新：{restockDays} 天后 | 货架每日自动更新行情";

            if (_trustBadgeTxt != null)
            {
                _trustBadgeTxt.text = $"信任等级 LL{trustLv}/4";
                _trustBadgeTxt.color = trustLv >= 4
                    ? new Color(1.00f, 0.80f, 0.28f, 1f)
                    : new Color(0.95f, 0.88f, 0.72f, 1f);
            }

            float nextRep = NemesisFactionTradeSystem.GetNextLevelRepTarget(_activeFaction, trustLv);
            float nextVol = NemesisFactionTradeSystem.GetNextLevelVolTarget(_activeFaction, trustLv);
            if (_trustDetailTxt != null)
            {
                string nextInfo = trustLv >= 4
                    ? $"已达最高军阶声望 | 采购 {Mathf.RoundToInt(buyDisc * 100f)}% 折 · 回收 {Mathf.RoundToInt(sellMult * 100f)}%"
                    : $"声望 {st.Reputation:F0}/{nextRep:F0} 或 贸易额 ${st.TotalVolumeCash:N0}/${nextVol:N0} → 升 LL{trustLv + 1} | 买 {Mathf.RoundToInt(buyDisc * 100f)}% · 卖 {Mathf.RoundToInt(sellMult * 100f)}%";
                _trustDetailTxt.text = nextInfo;
            }

            if (_repBarFill != null)
            {
                float ratio = trustLv >= 4
                    ? 1f
                    : Mathf.Clamp01(Mathf.Max(st.Reputation / Math.Max(1f, nextRep), st.TotalVolumeCash / Math.Max(1f, nextVol)));
                var rt = _repBarFill.rectTransform;
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = new Vector2(ratio, 1f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
                _repBarFill.color = prof.ThemeColor;
            }

            if (_iceBreakBannerGo != null)
            {
                bool showIceBanner = prof.RequiresIceBreak && !unlocked;
                _iceBreakBannerGo.SetActive(showIceBanner);
                if (showIceBanner)
                {
                    int fee = NemesisFactionTradeSystem.GetMercIceBreakFee();
                    bool disc = NemesisFactionTradeSystem.HasMadDogCombatProof();
                    if (_iceBreakBannerTxt != null)
                    {
                        _iceBreakBannerTxt.text = disc
                            ? $"【黑曜暗号破冰（已获击杀疯狗减免！）】黑曜雇佣兵尚未与你建交，支付 ${fee:N0} 暗号定金即可解除全图对峙并开启黑曜军火线！"
                            : $"【黑曜雇佣兵尚未建交】野外靠近黑曜兵团会触发武装警告。支付 ${fee:N0} 暗号定金破冰（先在野外干掉 1 名疯狗可直降至 $1,200）！";
                    }
                    if (_iceBreakBtnTxt != null)
                    {
                        _iceBreakBtnTxt.text = $"递出暗号破冰 (-${fee:N0})";
                    }
                }
            }

            if (_rightBodyRt != null)
            {
                bool showIceBanner = prof.RequiresIceBreak && !unlocked;
                float topOffset = showIceBanner ? 164f : 108f;
                _rightBodyRt.offsetMin = new Vector2(226f, 48f);
                _rightBodyRt.offsetMax = new Vector2(-18f, -topOffset);
            }
        }

        private static void UpdateSwitchPillStyle(Image bg, bool active, Color activeCol)
        {
            if (bg == null) return;
            bg.color = active ? activeCol : new Color(0.16f, 0.17f, 0.21f, 0.96f);
        }

        private static void RefreshSidebar()
        {
            var prof = NemesisFactionTradeSystem.GetProfile(_activeFaction);
            for (int i = 0; i < 4; i++)
            {
                bool sel = (int)_activeTab == i;
                if (_tabBtnBgs[i] != null)
                {
                    _tabBtnBgs[i].color = sel
                        ? Color.Lerp(prof.ThemeColor, new Color(0.18f, 0.14f, 0.08f, 1f), 0.45f)
                        : new Color(0.14f, 0.15f, 0.18f, 0.96f);
                }
                if (_tabBtnTxts[i] != null)
                {
                    _tabBtnTxts[i].color = sel ? Color.white : new Color(0.76f, 0.78f, 0.82f, 1f);
                }
            }

            if (_quoteTxt != null)
            {
                _quoteTxt.text = $"“{prof.GreetingQuote}”\n\n提示：每 2 天自动补货并轮换 2 类急收高价品类；清剿敌对或交付委托可快速拉满 LL4 军衔折扣。";
            }

            if (_vanillaTradeBtnGo != null)
            {
                bool canOpenVanilla = _activeFaction == NemesisFaction.IronOrder &&
                                      _activeMerchantUnit != null && _activeMerchantUnit.IsAlive &&
                                      NemesisFactionDiplomacy.WantedStars == 0;
                _vanillaTradeBtnGo.SetActive(canOpenVanilla);
            }
        }

        private static void RefreshContentArea(bool resetScroll)
        {
            ClearDynamicContent();
            if (_contentRt == null || _viewportRt == null) return;

            bool showBuyBar = _activeTab == HallTab.Buy;
            bool showSellBar = _activeTab == HallTab.Sell;
            bool showBountyBar = _activeTab == HallTab.Bounties;

            if (_filterBarGo != null) _filterBarGo.SetActive(showBuyBar);
            if (_sellTopBarGo != null) _sellTopBarGo.SetActive(showSellBar);
            if (_bountyTopBarGo != null) _bountyTopBarGo.SetActive(showBountyBar);

            float topPad = (showBuyBar || showSellBar || showBountyBar) ? 46f : 4f;
            var vpParentRt = _viewportRt;
            vpParentRt.anchorMin = Vector2.zero;
            vpParentRt.anchorMax = Vector2.one;
            vpParentRt.offsetMin = new Vector2(0f, 0f);
            vpParentRt.offsetMax = new Vector2(0f, -topPad);

            float totalH = 440f;
            switch (_activeTab)
            {
                case HallTab.Buy:
                    UpdateBuyFilterButtons();
                    totalH = PopulateBuyTab();
                    break;
                case HallTab.Sell:
                    UpdateSellTopBar();
                    totalH = PopulateSellTab();
                    break;
                case HallTab.Bounties:
                    UpdateBountyTopBar();
                    totalH = PopulateBountiesTab();
                    break;
                case HallTab.Services:
                    totalH = PopulateServicesTab();
                    break;
            }

            _contentRt.sizeDelta = new Vector2(0f, Mathf.Max(460f, totalH));
            if (resetScroll && _scrollRect != null)
            {
                _scrollRect.verticalNormalizedPosition = 1f;
            }
        }

        private static void ClearDynamicContent()
        {
            _dynamicActions.Clear();
            if (_contentRt == null) return;
            for (int i = _contentRt.childCount - 1; i >= 0; i--)
            {
                var child = _contentRt.GetChild(i);
                if (child != null && child.gameObject != null)
                {
                    child.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }
        }

        private static void UpdateBuyFilterButtons()
        {
            var prof = NemesisFactionTradeSystem.GetProfile(_activeFaction);
            for (int i = 0; i < 5; i++)
            {
                bool sel = (int)_buyFilter == i;
                if (_buyFilterBgs[i] != null)
                    _buyFilterBgs[i].color = sel ? Color.Lerp(prof.ThemeColor, Color.black, 0.35f) : new Color(0.15f, 0.16f, 0.20f, 1f);
                if (_buyFilterTxts[i] != null)
                    _buyFilterTxts[i].color = sel ? Color.white : new Color(0.75f, 0.78f, 0.84f, 1f);
            }
        }

        private static float PopulateBuyTab()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            int cash = (player != null && player.characterData != null) ? Mathf.FloorToInt(player.characterData.currency) : 0;
            bool unlockedFaction = NemesisFactionTradeSystem.IsFactionTradingUnlocked(_activeFaction, gc);
            bool wantedBlocked = (_activeFaction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0);
            var offers = NemesisFactionTradeSystem.GetResolvedOffers(_activeFaction, gc);

            var filtered = new List<ResolvedOfferView>(offers.Count);
            for (int i = 0; i < offers.Count; i++)
            {
                var ov = offers[i];
                if (_buyFilter != BuyFilter.All)
                {
                    int cat = (int)ov.Spec.Category + 1;
                    if (cat != (int)_buyFilter) continue;
                }
                filtered.Add(ov);
            }

            if (filtered.Count == 0)
            {
                var emptyTxt = CreateText(_contentRt, "EmptyBuy", "该分类下暂无在售军需物资。", 16, TextAnchor.MiddleCenter, new Color(0.65f, 0.68f, 0.72f, 1f));
                SetTopLeft(emptyTxt.rectTransform, 20f, 30f, 890f, 60f);
                return 160f;
            }

            const float padX = 8f;
            const float gapX = 12f;
            const float gapY = 10f;
            const float cardW = 452f;
            const float cardH = 112f;

            for (int idx = 0; idx < filtered.Count; idx++)
            {
                var ov = filtered[idx];
                int col = idx % 2;
                int row = idx / 2;
                float cx = padX + col * (cardW + gapX);
                float cy = 8f + row * (cardH + gapY);

                bool canBuyBase = unlockedFaction && !wantedBlocked && ov.Unlocked && ov.StockLeft > 0;
                Color cardCol = canBuyBase ? new Color(0.13f, 0.145f, 0.17f, 0.98f) : new Color(0.10f, 0.105f, 0.125f, 0.96f);
                var cardImg = CreateImage(_contentRt, "OfferCard_" + idx, GetNineSlice(_texCardBg), cardCol, false);
                SetTopLeft(cardImg.rectTransform, cx, cy, cardW, cardH);

                // Item icon slot
                var iconSlot = CreateImage(cardImg.transform, "IconBg", GetNineSlice(_texCardLockedBg), new Color(0.08f, 0.09f, 0.11f, 1f), false);
                SetTopLeft(iconSlot.rectTransform, 10f, 12f, 68f, 68f);
                var iconSpr = GetSafeItemSprite(ov.ResolvedItemId, null);
                if (iconSpr != null)
                {
                    var itemImg = CreateRawSpriteImage(iconSlot.transform, "Icon", iconSpr, Color.white);
                    SetStretch(itemImg.rectTransform, 6f, 6f, 6f, 6f);
                }

                // Bundle badge inside icon
                if (ov.Spec.BundleCount > 1)
                {
                    var bTxt = CreateText(iconSlot.transform, "Bundle", $"×{ov.Spec.BundleCount}", 13, TextAnchor.LowerRight, new Color(0.98f, 0.85f, 0.42f, 1f));
                    SetStretch(bTxt.rectTransform, 2f, 2f, 4f, 2f);
                    AddShadow(bTxt);
                }

                // Title & Tag
                Color titleCol = canBuyBase ? new Color(0.95f, 0.96f, 0.98f, 1f) : new Color(0.62f, 0.64f, 0.68f, 1f);
                string bundleNote = ov.Spec.BundleCount > 1 ? $" ×{ov.Spec.BundleCount}" : string.Empty;
                var nameTxt = CreateText(cardImg.transform, "Name", ov.DisplayName + bundleNote, 15, TextAnchor.UpperLeft, titleCol);
                SetTopLeft(nameTxt.rectTransform, 88f, 10f, 240f, 26f);

                string stockColorHex = ov.StockLeft > 0 ? "#8EE29C" : "#EA6A6A";
                string llTag = ov.Unlocked ? $"<color=#63C7FF>LL{ov.Spec.RequiredTrustLevel}</color>" : $"<color=#F07855>需LL{ov.Spec.RequiredTrustLevel}</color>";
                var metaTxt = CreateText(cardImg.transform, "Meta",
                    $"{llTag} · {ov.Spec.ShortTagCn} · <color={stockColorHex}>余 {ov.StockLeft}</color>",
                    12, TextAnchor.UpperLeft, new Color(0.74f, 0.78f, 0.84f, 1f));
                SetTopLeft(metaTxt.rectTransform, 88f, 36f, 240f, 22f);

                string priceStr = ov.EffectivePrice < ov.BasePrice
                    ? $"<color=#FFB74D>${ov.EffectivePrice:N0}</color> <color=#787F8A>(原${ov.BasePrice})</color>"
                    : $"<color=#FFB74D>${ov.EffectivePrice:N0}</color>";
                var priceTxt = CreateText(cardImg.transform, "Price", priceStr, 15, TextAnchor.MiddleLeft, Color.white);
                SetTopLeft(priceTxt.rectTransform, 88f, 64f, 210f, 28f);

                // Buy x1 & Buy x5 buttons
                string offerIdCopy = ov.Spec.OfferId;
                bool afford1 = canBuyBase && cash >= ov.EffectivePrice;
                CreateActionButton(cardImg.transform, "Buy1",
                    ov.StockLeft <= 0 ? "售罄" : (!ov.Unlocked ? $"LL{ov.Spec.RequiredTrustLevel}" : "购买"),
                    336f, 16f, 104f, 36f, 13,
                    afford1 ? new Color(0.84f, 0.52f, 0.18f, 1f) : new Color(0.20f, 0.21f, 0.24f, 0.9f),
                    afford1 ? Color.black : new Color(0.55f, 0.57f, 0.62f, 1f),
                    () => HandleBuy(offerIdCopy, 1));

                int batchQty = Math.Min(5, Math.Max(2, ov.StockLeft));
                bool showBatch = ov.StockLeft > 1 && ov.Spec.MaxStockPerCycle >= 3;
                if (showBatch)
                {
                    int batchCost = ov.EffectivePrice * batchQty;
                    bool affordBatch = canBuyBase && cash >= batchCost;
                    CreateActionButton(cardImg.transform, "Buy5", $"×{batchQty} 整批",
                        336f, 60f, 104f, 32f, 12,
                        affordBatch ? new Color(0.22f, 0.48f, 0.34f, 1f) : new Color(0.18f, 0.19f, 0.22f, 0.9f),
                        affordBatch ? Color.white : new Color(0.55f, 0.57f, 0.62f, 1f),
                        () => HandleBuy(offerIdCopy, batchQty));
                }
            }

            int rows = (filtered.Count + 1) / 2;
            return 16f + rows * (cardH + gapY);
        }

        private static void HandleBuy(string offerId, int qty)
        {
            bool ok = NemesisFactionTradeSystem.TryBuyOffer(_activeFaction, offerId, qty, out string msg);
            SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
            RefreshAllView(resetScroll: false);
        }

        private static void UpdateSellTopBar()
        {
            if (_sellHotBannerTxt != null)
            {
                _sellHotBannerTxt.text = NemesisFactionTradeSystem.GetHotDemandHeadlineCn(_activeFaction, GameController.instance);
            }
            if (_sellHotToggleTxt != null)
            {
                _sellHotToggleTxt.text = _sellOnlyHot ? "筛选：仅看急收" : "筛选：全部可售";
            }
            if (_sellAllMiscTxt != null)
            {
                _sellAllMiscTxt.text = (_confirmBulkSellUntil > Time.unscaledTime)
                    ? "再点一次确认一键清仓！"
                    : (_sellOnlyHot ? "一键售出急收物品" : "一键售出非武器杂物");
            }
        }

        private static float PopulateSellTab()
        {
            var gc = GameController.instance;
            bool unlockedFaction = NemesisFactionTradeSystem.IsFactionTradingUnlocked(_activeFaction, gc);
            bool wantedBlocked = (_activeFaction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0);
            var rawEntries = NemesisFactionTradeSystem.CollectSellablePlayerItems(_activeFaction, gc);

            var entries = new List<SellableEntry>(rawEntries.Count);
            for (int i = 0; i < rawEntries.Count; i++)
            {
                if (_sellOnlyHot && !rawEntries[i].IsHotDemand) continue;
                entries.Add(rawEntries[i]);
            }

            if (entries.Count == 0)
            {
                string tip = _sellOnlyHot
                    ? "随身背包里暂无命中今日 1.55x 急收品类的物品（点击左侧按钮可切换为全部可售）。"
                    : "随身背包中没有可回收的物品（穿在身上的装备与装有物资的副背包已被自动保护）。";
                var emptyTxt = CreateText(_contentRt, "EmptySell", tip, 15, TextAnchor.MiddleCenter, new Color(0.72f, 0.75f, 0.80f, 1f));
                SetTopLeft(emptyTxt.rectTransform, 20f, 30f, 890f, 68f);
                return 180f;
            }

            const float padX = 8f;
            const float rowW = 916f;
            const float rowH = 66f;
            const float gapY = 8f;

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                float ry = 8f + i * (rowH + gapY);
                Color rowCol = e.IsHotDemand
                    ? new Color(0.18f, 0.15f, 0.11f, 0.98f)
                    : new Color(0.125f, 0.135f, 0.16f, 0.98f);
                var rowImg = CreateImage(_contentRt, "SellRow_" + i, GetNineSlice(_texCardBg), rowCol, false);
                SetTopLeft(rowImg.rectTransform, padX, ry, rowW, rowH);

                var iconSlot = CreateImage(rowImg.transform, "IconBg", GetNineSlice(_texCardLockedBg), new Color(0.08f, 0.09f, 0.11f, 1f), false);
                SetTopLeft(iconSlot.rectTransform, 8f, 8f, 50f, 50f);
                var sp = GetSafeItemSprite(e.ItemId, e.Item);
                if (sp != null)
                {
                    var iconImg = CreateRawSpriteImage(iconSlot.transform, "Icon", sp, Color.white);
                    SetStretch(iconImg.rectTransform, 4f, 4f, 4f, 4f);
                }

                string hotBadge = e.IsHotDemand ? " <color=#FFB74D>[★今日急收 1.55x]</color>" : string.Empty;
                var nameTxt = CreateText(rowImg.transform, "Name", $"{e.DisplayName} ×{e.Count}{hotBadge}", 15, TextAnchor.UpperLeft, Color.white);
                SetTopLeft(nameTxt.rectTransform, 70f, 8f, 510f, 26f);

                var subTxt = CreateText(rowImg.transform, "Sub", $"分类：{e.TypeLabel} · 折算单价 ${e.UnitPrice}", 12, TextAnchor.LowerLeft, new Color(0.72f, 0.76f, 0.82f, 1f));
                SetTopLeft(subTxt.rectTransform, 70f, 36f, 510f, 22f);

                var valTxt = CreateText(rowImg.transform, "Val", $"+${e.TotalPrice:N0}", 17, TextAnchor.MiddleRight, new Color(0.55f, 0.94f, 0.66f, 1f));
                SetTopLeft(valTxt.rectTransform, 600f, 14f, 150f, 38f);

                bool canSell = unlockedFaction && !wantedBlocked;
                var entryCopy = e;
                CreateActionButton(rowImg.transform, "SellBtn", "出售",
                    772f, 14f, 126f, 38f, 14,
                    canSell ? new Color(0.24f, 0.56f, 0.38f, 1f) : new Color(0.20f, 0.21f, 0.24f, 0.9f),
                    canSell ? Color.white : new Color(0.55f, 0.57f, 0.62f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TrySellItem(_activeFaction, entryCopy, out string msg);
                        SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    });
            }

            return 16f + entries.Count * (rowH + gapY);
        }

        private static void UpdateBountyTopBar()
        {
            if (_bountyBannerTxt != null)
            {
                _bountyBannerTxt.text = "完成战斗清剿或上交指定物资即可获得现金酬金与大量派系信任声望，每日自动更新委托。";
            }
        }

        private static float PopulateBountiesTab()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var st = NemesisFactionTradeSystem.GetStanding(_activeFaction, gc);
            bool unlockedFaction = NemesisFactionTradeSystem.IsFactionTradingUnlocked(_activeFaction, gc);
            bool wantedBlocked = (_activeFaction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0);

            if (st.Bounties == null || st.Bounties.Count == 0)
            {
                var emptyTxt = CreateText(_contentRt, "EmptyBounty", "暂无可用委托订单。", 15, TextAnchor.MiddleCenter, Color.gray);
                SetTopLeft(emptyTxt.rectTransform, 20f, 30f, 890f, 60f);
                return 160f;
            }

            const float cardW = 916f;
            const float cardH = 128f;
            const float gapY = 12f;

            for (int i = 0; i < st.Bounties.Count; i++)
            {
                var b = st.Bounties[i];
                if (b == null) continue;
                float cy = 8f + i * (cardH + gapY);

                Color cBg = b.Claimed
                    ? new Color(0.10f, 0.11f, 0.13f, 0.92f)
                    : new Color(0.135f, 0.145f, 0.175f, 0.98f);
                var cardImg = CreateImage(_contentRt, "Bounty_" + i, GetNineSlice(_texCardBg), cBg, false);
                SetTopLeft(cardImg.rectTransform, 8f, cy, cardW, cardH);

                int displayProgress = b.Progress;
                bool readyToClaim = b.Completed && !b.Claimed;
                if (b.Kind == FactionBountyKind.DeliverItem && !b.Claimed && player != null && player.characterData != null)
                {
                    float have = 0f;
                    try { have = player.characterData.GetCarriedTotalItemNumberByID(b.TargetItemId); } catch { }
                    displayProgress = Math.Min(b.TargetCount, Mathf.FloorToInt(have));
                    readyToClaim = have + 0.01f >= b.TargetCount;
                }

                string stateTag = b.Claimed
                    ? "<color=#848C98>[已完成结算]</color>"
                    : (readyToClaim ? "<color=#76E896>[★ 可交付领奖]</color>" : "<color=#63C7FF>[进行中]</color>");

                var titleTxt = CreateText(cardImg.transform, "Title", $"{b.TitleCn}  {stateTag}", 17, TextAnchor.UpperLeft, Color.white);
                SetTopLeft(titleTxt.rectTransform, 18f, 12f, 660f, 28f);

                var descTxt = CreateText(cardImg.transform, "Desc", b.DescCn, 13, TextAnchor.UpperLeft, new Color(0.76f, 0.80f, 0.85f, 1f), wrap: true);
                SetTopLeft(descTxt.rectTransform, 18f, 44f, 660f, 40f);

                var rewardTxt = CreateText(cardImg.transform, "Rew",
                    $"进度：{displayProgress} / {b.TargetCount}    |    报酬：<color=#FFB74D>${b.CashReward:N0}</color>  +  <color=#82D8FF>{b.RepReward:F0} 声望</color>",
                    14, TextAnchor.LowerLeft, Color.white);
                SetTopLeft(rewardTxt.rectTransform, 18f, 88f, 660f, 26f);

                bool canClick = unlockedFaction && !wantedBlocked && !b.Claimed && readyToClaim;
                string btnLbl = b.Claimed ? "已领赏" : (b.Kind == FactionBountyKind.DeliverItem ? "上交物资" : "领取赏金");
                string bidCopy = b.BountyId;
                CreateActionButton(cardImg.transform, "ClaimBtn", btnLbl,
                    728f, 38f, 166f, 48f, 15,
                    canClick ? new Color(0.84f, 0.52f, 0.18f, 1f) : new Color(0.19f, 0.20f, 0.24f, 0.92f),
                    canClick ? Color.black : new Color(0.55f, 0.58f, 0.62f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryClaimOrDeliverBounty(_activeFaction, bidCopy, out string msg);
                        SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    });
            }

            return 20f + st.Bounties.Count * (cardH + gapY);
        }

        private static float PopulateServicesTab()
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            int trustLv = NemesisFactionTradeSystem.GetTrustLevel(_activeFaction, gc);
            bool unlockedFaction = NemesisFactionTradeSystem.IsFactionTradingUnlocked(_activeFaction, gc);
            bool wantedBlocked = (_activeFaction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0);

            var cards = new List<(string title, string desc, string btnText, bool enabled, Color btnBg, Action onClick)>(6);

            // 1. Shared Tactical Gear Repair Service
            NemesisFactionTradeSystem.ComputeEquipmentRepairSummary(player, _activeFaction, out int damagedCnt, out int repCost);
            cards.Add((
                "战地军械精修",
                damagedCnt > 0
                    ? $"检测到你身上共有 {damagedCnt} 件武器/护甲/防具磨损，可一键整修回复至 100% 满耐久（已按 LL{trustLv} 折扣计算）。"
                    : "你当前身上的全部武装、防弹衣与头盔均为满耐久状态，无需整修。",
                damagedCnt > 0 ? $"一键全修 (-${repCost:N0})" : "状态完好",
                unlockedFaction && !wantedBlocked && damagedCnt > 0,
                new Color(0.24f, 0.56f, 0.38f, 1f),
                () =>
                {
                    bool ok = NemesisFactionTradeSystem.TryRepairAllEquipment(_activeFaction, out string msg);
                    SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                    RefreshAllView(resetScroll: false);
                }));

            if (_activeFaction == NemesisFaction.IronOrder)
            {
                // 2. Wanted Bail Service (1..3 stars)
                int stars = NemesisFactionDiplomacy.WantedStars;
                int bailCost = NemesisFactionTradeSystem.GetWantedBailCost(stars);
                string bailDesc = stars <= 0
                    ? "当前未被钢铁秩序通缉。若在野外误伤巡逻兵触发 1★~3★ 通缉，可在危机时花钱和解消星。"
                    : (stars >= 4
                        ? $"当前为 {stars}★ 重罪通缉！4★~5★ 期间铁幕执法部门拒收任何保释金，只能甩开视野躲藏消星。"
                        : $"当前背负 {stars}★ 铁幕通缉。缴纳 ${bailCost:N0} 执法和解金可当场撤销通缉（声望小幅扣减）。");
                cards.Add((
                    "交纳和解金撤缉（1★~3★）",
                    bailDesc,
                    stars > 0 && stars <= 3 ? $"支付撤缉 (-${bailCost:N0})" : (stars >= 4 ? "重罪拒保" : "无通缉"),
                    stars >= 1 && stars <= 3 && !NemesisBossDirector.IsEncounterActive,
                    new Color(0.84f, 0.52f, 0.18f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryPayIronWantedBail(out string msg);
                        SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    }));

                // 3. Outpost Pass (LL2)
                int passDays = NemesisFactionTradeSystem.GetIronPassRemainingDays(gc);
                cards.Add((
                    "一岛哨所外围通行证（LL2）",
                    passDays > 0
                        ? $"通行证生效中（剩余 {passDays} 天）：接近一岛前哨大院时哨兵警惕增速降低 75%，可续签延长 {NemesisFactionTradeSystem.IRON_PASS_DURATION_DAYS} 天。"
                        : $"花费 ${NemesisFactionTradeSystem.IRON_PASS_COST:N0} 办理 {NemesisFactionTradeSystem.IRON_PASS_DURATION_DAYS} 天期通行证：极大延缓一岛哨所巡逻曝光（二岛总司令部核禁区除外）。",
                    trustLv >= 2 ? $"办理/续签 (-${NemesisFactionTradeSystem.IRON_PASS_COST:N0})" : "需信任 LL2",
                    !wantedBlocked && trustLv >= 2,
                    new Color(0.22f, 0.48f, 0.68f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryBuyIronOutpostPass(out string msg);
                        SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    }));

                // 4. Iron Escort Squad (LL3)
                cards.Add((
                    "铁幕精锐协防护航小队（LL3）",
                    "召唤 3 名全副武装的钢铁秩序精锐（特战队长 + 防爆盾卫 + 重狙手）跟随护航 180 秒，自动清剿来犯丧尸与匪帮（每日限 1 次）。",
                    trustLv >= 3 ? $"呼叫护航 (-${NemesisFactionTradeSystem.IRON_ESCORT_COST:N0})" : "需信任 LL3",
                    !wantedBlocked && trustLv >= 3,
                    new Color(0.24f, 0.50f, 0.68f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryCallFactionEscort(NemesisFaction.IronOrder, out string msg);
                        SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    }));
            }
            else
            {
                // 2. Obsidian Escort Squad (LL2)
                cards.Add((
                    "签约黑曜保镖小队护航（LL2）",
                    "雇佣 3 名黑曜佣兵精英（幽灵突击 + 暗影精确射手 + 战地医护）跟随掩护 240 秒，并肩清扫高危区与疯狗匪帮（每日限 1 次）。",
                    trustLv >= 2 ? $"签约出动 (-${NemesisFactionTradeSystem.MERC_ESCORT_COST:N0})" : "需信任 LL2",
                    unlockedFaction && trustLv >= 2,
                    new Color(0.50f, 0.30f, 0.72f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryCallFactionEscort(NemesisFaction.ObsidianMercs, out string msg);
                        SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    }));

                // 3. Iron Order Garrison Intel (LL1)
                bool hasIronIntel = NemesisFactionTradeSystem.HasUnlockedIntel(NemesisFaction.ObsidianMercs, NemesisFactionTradeSystem.INTEL_IRON_CITADELS, gc);
                cards.Add((
                    "钢铁秩序据点布防情报（LL1）",
                    hasIronIntel
                        ? NemesisFactionTradeSystem.GetIronIntelSummaryText()
                        : $"购买黑曜斥候摸排的一/二岛钢铁秩序基地精确坐标分布图，并揭露总司令护盾与配电房的关键战术弱点。",
                    hasIronIntel ? "复阅布防情报" : $"买下线报 (-${NemesisFactionTradeSystem.MERC_IRON_INTEL_COST:N0})",
                    unlockedFaction,
                    hasIronIntel ? new Color(0.24f, 0.48f, 0.38f, 1f) : new Color(0.50f, 0.30f, 0.72f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryBuyObsidianIronIntel(out string msg);
                        SetStatus(msg, ok ? new Color(0.75f, 0.92f, 1.00f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    }));

                // 4. Mad Dog Black Market Lead (LL2, Phase 2 reserved hook)
                bool hasAuctionLead = NemesisFactionTradeSystem.HasUnlockedIntel(NemesisFaction.ObsidianMercs, NemesisFactionTradeSystem.INTEL_MADDOG_AUCTION_CODE, gc);
                cards.Add((
                    "疯狗地下拍卖场暗号档案（LL2 · 预备线报）",
                    hasAuctionLead
                        ? "★ 已收录接头暗语：「铁锈与血筹」。第 2 期疯狗地下黑市拍卖场实装开放时，你将可直接免战混入内场竞拍！"
                        : "花费少许线报费提前买断疯狗地下黑市的最新换防暗语凭证（为后续第 2 期地下拍卖场与赌场免杀混入预备直通线报）。",
                    hasAuctionLead ? "暗号已存档" : (trustLv >= 2 ? $"买断暗号 (-${NemesisFactionTradeSystem.MERC_MADDOG_CODE_COST:N0})" : "需信任 LL2"),
                    unlockedFaction && (hasAuctionLead || trustLv >= 2),
                    hasAuctionLead ? new Color(0.24f, 0.48f, 0.38f, 1f) : new Color(0.84f, 0.52f, 0.18f, 1f),
                    () =>
                    {
                        bool ok = NemesisFactionTradeSystem.TryBuyObsidianMadDogLead(out string msg);
                        SetStatus(msg, ok ? new Color(0.75f, 0.92f, 1.00f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                        RefreshAllView(resetScroll: false);
                    }));
            }

            const float cardW = 452f;
            const float cardH = 196f;
            const float gapX = 12f;
            const float gapY = 12f;

            for (int i = 0; i < cards.Count; i++)
            {
                var c = cards[i];
                int col = i % 2;
                int row = i / 2;
                float cx = 8f + col * (cardW + gapX);
                float cy = 8f + row * (cardH + gapY);

                var cardImg = CreateImage(_contentRt, "Svc_" + i, GetNineSlice(_texCardBg), new Color(0.13f, 0.145f, 0.17f, 0.98f), false);
                SetTopLeft(cardImg.rectTransform, cx, cy, cardW, cardH);

                var tTxt = CreateText(cardImg.transform, "Title", c.title, 16, TextAnchor.UpperLeft, new Color(0.96f, 0.84f, 0.50f, 1f));
                SetTopLeft(tTxt.rectTransform, 14f, 12f, 424f, 28f);

                var dTxt = CreateText(cardImg.transform, "Desc", c.desc, 13, TextAnchor.UpperLeft, new Color(0.80f, 0.84f, 0.88f, 1f), wrap: true);
                SetTopLeft(dTxt.rectTransform, 14f, 44f, 424f, 94f);

                CreateActionButton(cardImg.transform, "ActBtn", c.btnText,
                    14f, 146f, 424f, 38f, 14,
                    c.enabled ? c.btnBg : new Color(0.19f, 0.20f, 0.24f, 0.92f),
                    c.enabled ? Color.white : new Color(0.55f, 0.58f, 0.62f, 1f),
                    c.onClick);
            }

            int rows = (cards.Count + 1) / 2;
            return 20f + rows * (cardH + gapY);
        }

        private static void EnsureUiBuilt()
        {
            if (_canvasGo != null) return;

            EnsureAssetsAndFont();

            _canvasGo = new GameObject("ZedNemesis_TradeHallCanvas");
            _canvasGo.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_canvasGo);

            _canvas = _canvasGo.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 620;

            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            _raycaster = _canvasGo.AddComponent<GraphicRaycaster>();
            RaycasterPtr = _raycaster != null ? _raycaster.Pointer : IntPtr.Zero;

            // Fullscreen input-catching dim overlay
            var dimImg = CreateImage(_canvasGo.transform, "DimOverlay", GetNineSlice(_texDim), new Color(0f, 0f, 0f, 0.62f), true);
            SetStretch(dimImg.rectTransform);

            // Centered 1180x740 Wasteland Amber Window
            var winImg = CreateImage(_canvasGo.transform, "MainWindow", GetNineSlice(_texPanelBg), Color.white, true);
            var winRt = winImg.rectTransform;
            winRt.anchorMin = new Vector2(0.5f, 0.5f);
            winRt.anchorMax = new Vector2(0.5f, 0.5f);
            winRt.pivot = new Vector2(0.5f, 0.5f);
            winRt.sizeDelta = new Vector2(1180f, 740f);
            winRt.anchoredPosition = Vector2.zero;

            // Header Box
            var hdrBg = CreateImage(winImg.transform, "HeaderBg", GetNineSlice(_texHeaderBg), Color.white, false);
            SetTopLeft(hdrBg.rectTransform, 2f, 2f, 1176f, 98f);

            _factionBarImg = CreateImage(hdrBg.transform, "FactionStripe", GetNineSlice(_texWhite), new Color(0.24f, 0.78f, 0.96f, 1f), false);
            SetTopLeft(_factionBarImg.rectTransform, 0f, 0f, 8f, 98f);

            _titleTxt = CreateText(hdrBg.transform, "Title", "钢铁秩序 · 军需补给官", 21, TextAnchor.UpperLeft, Color.white);
            SetTopLeft(_titleTxt.rectTransform, 22f, 10f, 360f, 30f);

            _subTitleTxt = CreateText(hdrBg.transform, "SubTitle", "NORTHGUARD QUARTERMASTER", 11, TextAnchor.UpperLeft, new Color(0.62f, 0.68f, 0.76f, 1f));
            SetTopLeft(_subTitleTxt.rectTransform, 24f, 38f, 220f, 18f);

            _presenceBadgeTxt = CreateText(hdrBg.transform, "PresenceBadge", "● 现场直连交易", 12, TextAnchor.UpperLeft, new Color(0.45f, 0.92f, 0.62f, 1f));
            SetTopLeft(_presenceBadgeTxt.rectTransform, 218f, 37f, 160f, 20f);

            _switchIronBtn = CreateStaticButton(hdrBg.transform, "SwitchIron", "钢铁秩序", 24f, 62f, 128f, 26f, 12,
                out _switchIronBg, out _, () => SwitchFaction(NemesisFaction.IronOrder));
            _switchMercBtn = CreateStaticButton(hdrBg.transform, "SwitchMerc", "黑曜雇佣兵", 160f, 62f, 138f, 26f, 12,
                out _switchMercBg, out _, () => SwitchFaction(NemesisFaction.ObsidianMercs));

            // Center Trust Panel
            _trustBadgeTxt = CreateText(hdrBg.transform, "TrustBadge", "信任等级 LL1/4", 16, TextAnchor.UpperLeft, new Color(0.98f, 0.82f, 0.36f, 1f));
            SetTopLeft(_trustBadgeTxt.rectTransform, 404f, 12f, 390f, 24f);

            _trustDetailTxt = CreateText(hdrBg.transform, "TrustDetail", "", 12, TextAnchor.UpperLeft, new Color(0.76f, 0.80f, 0.86f, 1f));
            SetTopLeft(_trustDetailTxt.rectTransform, 404f, 40f, 420f, 20f);

            var barTrack = CreateImage(hdrBg.transform, "RepTrack", GetNineSlice(_texBarTrack), Color.white, false);
            SetTopLeft(barTrack.rectTransform, 404f, 66f, 406f, 14f);
            _repBarFill = CreateImage(barTrack.transform, "RepFill", GetNineSlice(_texWhite), new Color(0.24f, 0.78f, 0.96f, 1f), false);
            SetStretch(_repBarFill.rectTransform);

            // Right Cash & Close
            _cashTxt = CreateText(hdrBg.transform, "CashTxt", "随身现金：$0", 19, TextAnchor.MiddleRight, new Color(0.55f, 0.96f, 0.66f, 1f));
            SetTopLeft(_cashTxt.rectTransform, 825f, 12f, 248f, 32f);

            _restockTxt = CreateText(hdrBg.transform, "RestockTxt", "", 12, TextAnchor.MiddleRight, new Color(0.72f, 0.76f, 0.82f, 1f));
            SetTopLeft(_restockTxt.rectTransform, 825f, 52f, 336f, 24f);

            CreateStaticButton(hdrBg.transform, "CloseBtn", "× 关闭", 1084f, 12f, 78f, 32f, 13,
                out var closeBg, out _, () => Close());
            if (closeBg != null) closeBg.color = new Color(0.58f, 0.22f, 0.20f, 1f);

            // Obsidian Merc Ice-Break Banner (optional, shown directly under header when locked)
            var iceBanner = CreateImage(winImg.transform, "IceBreakBanner", GetNineSlice(_texCardBg), new Color(0.22f, 0.14f, 0.30f, 0.98f), false);
            _iceBreakBannerGo = iceBanner.gameObject;
            SetTopLeft(iceBanner.rectTransform, 226f, 106f, 936f, 48f);
            _iceBreakBannerTxt = CreateText(iceBanner.transform, "IceText", "", 13, TextAnchor.MiddleLeft, new Color(0.92f, 0.86f, 1.00f, 1f), wrap: true);
            SetTopLeft(_iceBreakBannerTxt.rectTransform, 12f, 4f, 690f, 40f);
            _iceBreakBtn = CreateStaticButton(iceBanner.transform, "IceBtn", "递出暗号破冰", 716f, 7f, 208f, 34f, 13,
                out var iceBtnBg, out _iceBreakBtnTxt, () =>
                {
                    bool ok = NemesisFactionTradeSystem.TryBreakMercIce(out string msg);
                    SetStatus(msg, ok ? new Color(0.76f, 0.94f, 0.68f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                    RefreshAllView(resetScroll: false);
                });
            if (iceBtnBg != null) iceBtnBg.color = new Color(0.68f, 0.40f, 0.92f, 1f);
            if (_iceBreakBtnTxt != null) _iceBreakBtnTxt.color = Color.white;
            _iceBreakBannerGo.SetActive(false);

            // Left Sidebar
            var sideBg = CreateImage(winImg.transform, "SidebarBg", GetNineSlice(_texHeaderBg), new Color(0.095f, 0.10f, 0.12f, 0.98f), false);
            SetTopLeft(sideBg.rectTransform, 14f, 108f, 198f, 584f);

            string[] tabLabels = { "  军需采购", "  战利品回收", "  派系悬赏", "  战术服务" };
            for (int i = 0; i < 4; i++)
            {
                int tabIdx = i;
                CreateStaticButton(sideBg.transform, "Tab_" + i, tabLabels[i], 10f, 12f + i * 54f, 178f, 44f, 15,
                    out _tabBtnBgs[i], out _tabBtnTxts[i], () => SwitchTab((HallTab)tabIdx));
            }

            var quoteBox = CreateImage(sideBg.transform, "QuoteBox", GetNineSlice(_texCardLockedBg), new Color(0.08f, 0.09f, 0.11f, 0.96f), false);
            SetTopLeft(quoteBox.rectTransform, 10f, 252f, 178f, 268f);
            _quoteTxt = CreateText(quoteBox.transform, "QuoteTxt", "", 12, TextAnchor.UpperLeft, new Color(0.74f, 0.78f, 0.84f, 1f), wrap: true);
            SetStretch(_quoteTxt.rectTransform, 10f, 10f, 10f, 10f);

            var vanillaBtn = CreateStaticButton(sideBg.transform, "VanillaTradeBtn", "切换原版自由交易窗", 10f, 532f, 178f, 38f, 12,
                out var vanBg, out _, () =>
                {
                    var u = _activeMerchantUnit;
                    Close(silent: true);
                    if (u != null && u.IsAlive)
                    {
                        NemesisFactionDiplomacy.OpenVanillaIronOrderTrade(u);
                    }
                });
            if (vanBg != null) vanBg.color = new Color(0.18f, 0.20f, 0.24f, 1f);
            _vanillaTradeBtnGo = vanillaBtn.gameObject;
            _vanillaTradeBtnGo.SetActive(false);

            // Right Body Container
            var bodyGo = new GameObject("RightBody");
            bodyGo.hideFlags = HideFlags.HideAndDontSave;
            bodyGo.transform.SetParent(winImg.transform, false);
            _rightBodyRt = bodyGo.AddComponent<RectTransform>();
            _rightBodyRt.anchorMin = Vector2.zero;
            _rightBodyRt.anchorMax = Vector2.one;
            _rightBodyRt.offsetMin = new Vector2(226f, 48f);
            _rightBodyRt.offsetMax = new Vector2(-18f, -108f);

            // Buy Filter Bar
            var fbImg = CreateImage(_rightBodyRt, "BuyFilterBar", GetNineSlice(_texHeaderBg), new Color(0.11f, 0.12f, 0.145f, 0.96f), false);
            _filterBarGo = fbImg.gameObject;
            SetTopLeftStretchWidth(fbImg.rectTransform, 0f, 0f, 40f);
            string[] fNames = { "全部军需", "弹药 / 弹匣", "枪械 / 爆炸物", "配件 / 防具", "医疗 / 口粮" };
            for (int i = 0; i < 5; i++)
            {
                int fIdx = i;
                CreateStaticButton(fbImg.transform, "Filter_" + i, fNames[i], 8f + i * 144f, 5f, 134f, 30f, 13,
                    out _buyFilterBgs[i], out _buyFilterTxts[i], () =>
                    {
                        _buyFilter = (BuyFilter)fIdx;
                        RefreshContentArea(resetScroll: true);
                    });
            }

            // Sell Top Bar
            var sbImg = CreateImage(_rightBodyRt, "SellTopBar", GetNineSlice(_texHeaderBg), new Color(0.11f, 0.12f, 0.145f, 0.96f), false);
            _sellTopBarGo = sbImg.gameObject;
            SetTopLeftStretchWidth(sbImg.rectTransform, 0f, 0f, 40f);
            _sellHotBannerTxt = CreateText(sbImg.transform, "HotTxt", "", 13, TextAnchor.MiddleLeft, new Color(0.98f, 0.80f, 0.42f, 1f));
            SetTopLeft(_sellHotBannerTxt.rectTransform, 12f, 4f, 520f, 32f);
            _sellHotToggleBtn = CreateStaticButton(sbImg.transform, "HotToggle", "筛选：全部可售", 550f, 5f, 174f, 30f, 12,
                out var hotTgBg, out _sellHotToggleTxt, () =>
                {
                    _sellOnlyHot = !_sellOnlyHot;
                    _confirmBulkSellUntil = 0f;
                    RefreshContentArea(resetScroll: true);
                });
            if (hotTgBg != null) hotTgBg.color = new Color(0.20f, 0.24f, 0.30f, 1f);

            _sellAllMiscBtn = CreateStaticButton(sbImg.transform, "SellAllMisc", "一键售出本页杂物", 734f, 5f, 194f, 30f, 12,
                out var sellAllBg, out _sellAllMiscTxt, () =>
                {
                    if (_confirmBulkSellUntil <= Time.unscaledTime)
                    {
                        _confirmBulkSellUntil = Time.unscaledTime + 3.5f;
                        UpdateSellTopBar();
                        SetStatus("确认防误卖：3.5 秒内再点击一次【再点一次确认一键清仓！】执行批量回收（不卖武器/配件）。", new Color(0.98f, 0.82f, 0.38f, 1f));
                        return;
                    }
                    _confirmBulkSellUntil = 0f;
                    bool ok = NemesisFactionTradeSystem.TrySellAllMisc(_activeFaction, _sellOnlyHot, out string msg);
                    SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                    RefreshAllView(resetScroll: false);
                });
            if (sellAllBg != null) sellAllBg.color = new Color(0.62f, 0.36f, 0.14f, 1f);
            _sellTopBarGo.SetActive(false);

            // Bounty Top Bar
            var bbImg = CreateImage(_rightBodyRt, "BountyTopBar", GetNineSlice(_texHeaderBg), new Color(0.11f, 0.12f, 0.145f, 0.96f), false);
            _bountyTopBarGo = bbImg.gameObject;
            SetTopLeftStretchWidth(bbImg.rectTransform, 0f, 0f, 40f);
            _bountyBannerTxt = CreateText(bbImg.transform, "BountyInfo", "", 13, TextAnchor.MiddleLeft, new Color(0.84f, 0.88f, 0.94f, 1f));
            SetTopLeft(_bountyBannerTxt.rectTransform, 12f, 4f, 680f, 32f);
            CreateStaticButton(bbImg.transform, "RerollBtn", $"刷新委托 (-${NemesisFactionTradeSystem.BOUNTY_REROLL_COST})", 734f, 5f, 194f, 30f, 12,
                out var rerollBg, out _, () =>
                {
                    bool ok = NemesisFactionTradeSystem.TryRerollBounties(_activeFaction, out string msg);
                    SetStatus(msg, ok ? new Color(0.45f, 0.92f, 0.62f, 1f) : new Color(0.98f, 0.54f, 0.34f, 1f));
                    RefreshAllView(resetScroll: true);
                });
            if (rerollBg != null) rerollBg.color = new Color(0.24f, 0.36f, 0.52f, 1f);
            _bountyTopBarGo.SetActive(false);

            // ScrollRect + RectMask2D Viewport
            var vpImg = CreateImage(_rightBodyRt, "Viewport", GetNineSlice(_texWhite), new Color(0.08f, 0.085f, 0.105f, 0.72f), true);
            _viewportRt = vpImg.rectTransform;
            _viewportRt.anchorMin = Vector2.zero;
            _viewportRt.anchorMax = Vector2.one;
            _viewportRt.offsetMin = Vector2.zero;
            _viewportRt.offsetMax = new Vector2(0f, -46f);
            vpImg.gameObject.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content");
            contentGo.hideFlags = HideFlags.HideAndDontSave;
            contentGo.transform.SetParent(_viewportRt, false);
            _contentRt = contentGo.AddComponent<RectTransform>();
            _contentRt.anchorMin = new Vector2(0f, 1f);
            _contentRt.anchorMax = new Vector2(1f, 1f);
            _contentRt.pivot = new Vector2(0.5f, 1f);
            _contentRt.anchoredPosition = Vector2.zero;
            _contentRt.sizeDelta = new Vector2(0f, 500f);

            _scrollRect = vpImg.gameObject.AddComponent<ScrollRect>();
            _scrollRect.viewport = _viewportRt;
            _scrollRect.content = _contentRt;
            _scrollRect.horizontal = false;
            _scrollRect.vertical = true;
            _scrollRect.movementType = ScrollRect.MovementType.Clamped;
            _scrollRect.scrollSensitivity = 38f;
            _scrollRect.inertia = true;
            _scrollRect.decelerationRate = 0.135f;

            // Footer Bar
            var footBg = CreateImage(winImg.transform, "FooterBg", GetNineSlice(_texHeaderBg), new Color(0.09f, 0.095f, 0.115f, 0.98f), false);
            footBg.rectTransform.anchorMin = new Vector2(0f, 0f);
            footBg.rectTransform.anchorMax = new Vector2(1f, 0f);
            footBg.rectTransform.pivot = new Vector2(0.5f, 0f);
            footBg.rectTransform.offsetMin = new Vector2(2f, 2f);
            footBg.rectTransform.offsetMax = new Vector2(-2f, 40f);

            _footerStatusTxt = CreateText(footBg.transform, "StatusTxt", _statusMessage, 13, TextAnchor.MiddleLeft, _statusColor);
            SetStretch(_footerStatusTxt.rectTransform, 14f, 2f, 180f, 2f);

            var escHint = CreateText(footBg.transform, "EscHint", "滚轮浏览 | Esc / Tab 关闭", 12, TextAnchor.MiddleRight, new Color(0.60f, 0.64f, 0.70f, 1f));
            escHint.rectTransform.anchorMin = new Vector2(1f, 0f);
            escHint.rectTransform.anchorMax = new Vector2(1f, 1f);
            escHint.rectTransform.pivot = new Vector2(1f, 0.5f);
            escHint.rectTransform.anchoredPosition = new Vector2(-14f, 0f);
            escHint.rectTransform.sizeDelta = new Vector2(170f, 0f);

            _canvasGo.SetActive(false);
        }

        private static void EnsureAssetsAndFont()
        {
            if (_texPanelBg == null)
            {
                _texDim = MakeSolidTex(8, 8, Color.white);
                _texWhite = MakeSolidTex(8, 8, Color.white);
                _texPanelBg = MakeBorderedTex(16, 16, new Color(0.08f, 0.085f, 0.10f, 0.97f), new Color(0.76f, 0.48f, 0.18f, 1f));
                _texCardBg = MakeBorderedTex(16, 16, Color.white, new Color(0.32f, 0.34f, 0.38f, 0.9f));
                _texCardLockedBg = MakeBorderedTex(16, 16, Color.white, new Color(0.22f, 0.24f, 0.28f, 0.9f));
                _texHeaderBg = MakeBorderedTex(16, 16, new Color(0.11f, 0.115f, 0.135f, 0.98f), new Color(0.24f, 0.25f, 0.30f, 1f));
                _texBtnNormal = MakeBorderedTex(16, 16, Color.white, new Color(0.40f, 0.42f, 0.48f, 0.92f));
                _texBtnAccent = MakeBorderedTex(16, 16, Color.white, new Color(0.96f, 0.72f, 0.32f, 1f));
                _texBtnDanger = MakeBorderedTex(16, 16, Color.white, new Color(0.86f, 0.36f, 0.32f, 1f));
                _texBtnDisabled = MakeBorderedTex(16, 16, Color.white, new Color(0.26f, 0.28f, 0.32f, 0.8f));
                _texBarTrack = MakeBorderedTex(16, 16, new Color(0.06f, 0.065f, 0.08f, 1f), new Color(0.26f, 0.28f, 0.34f, 1f));
            }

            if (_uiFont == null || !_uiFont.dynamic)
            {
                Font cand = null;
                try { cand = ToolSelectPanel.GetFont(); } catch { }
                if (cand == null || !cand.dynamic)
                {
                    try
                    {
                        var names = new Il2CppStringArray(new[]
                        {
                            "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Segoe UI", "Arial"
                        });
                        var df = Font.CreateDynamicFontFromOSFont(names, 14);
                        if (df != null && df.dynamic)
                        {
                            df.hideFlags = HideFlags.HideAndDontSave;
                            _pinnedAssets.Add(df);
                            cand = df;
                        }
                    }
                    catch { }
                }
                _uiFont = cand;
            }
        }

        private static Texture2D MakeSolidTex(int w, int h, Color c)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            var arr = new Il2CppStructArray<Color>(w * h);
            for (int i = 0; i < arr.Length; i++) arr[i] = c;
            tex.SetPixels(arr);
            tex.Apply(false, false);
            _pinnedAssets.Add(tex);
            return tex;
        }

        private static Texture2D MakeBorderedTex(int w, int h, Color fill, Color border)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            var arr = new Il2CppStructArray<Color>(w * h);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool b = (x == 0 || x == w - 1 || y == 0 || y == h - 1);
                    arr[y * w + x] = b ? border : fill;
                }
            }
            tex.SetPixels(arr);
            tex.Apply(false, false);
            _pinnedAssets.Add(tex);
            return tex;
        }

        private static Sprite GetNineSlice(Texture2D tex)
        {
            if (tex == null) return null;
            if (_nineSliceCache.TryGetValue(tex, out var sp) && sp != null) return sp;
            sp = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f,
                0u,
                SpriteMeshType.FullRect,
                new Vector4(2f, 2f, 2f, 2f));
            sp.hideFlags = HideFlags.HideAndDontSave;
            _pinnedAssets.Add(sp);
            _nineSliceCache[tex] = sp;
            return sp;
        }

        private static Sprite GetSafeItemSprite(int itemId, ItemData itemData)
        {
            try
            {
                var im = ItemManager.instance;
                if (im == null) return null;
                if (itemData != null)
                {
                    var sp = im.GetItemSprite(itemData);
                    if (sp != null) return sp;
                }
                if (itemId > 0)
                {
                    return im.GetItemSprite(itemId);
                }
            }
            catch { }
            return null;
        }

        private static void SetTopLeft(RectTransform rt, float x, float y, float w, float h)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(Mathf.Max(0f, w), Mathf.Max(0f, h));
        }

        private static void SetTopLeftStretchWidth(RectTransform rt, float padX, float y, float h)
        {
            if (rt == null) return;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(padX, -(y + h));
            rt.offsetMax = new Vector2(-padX, -y);
        }

        private static void SetStretch(RectTransform rt, float padL = 0f, float padB = 0f, float padR = 0f, float padT = 0f)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(padL, padB);
            rt.offsetMax = new Vector2(-padR, -padT);
        }

        private static Image CreateImage(Transform parent, string name, Sprite sprite, Color color, bool raycastTarget)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.fillCenter = true;
            img.color = color;
            img.raycastTarget = raycastTarget;
            return img;
        }

        private static Image CreateRawSpriteImage(Transform parent, string name, Sprite sprite, Color color)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = Image.Type.Simple;
            img.preserveAspect = true;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Text CreateText(
            Transform parent, string name, string content, int fontSize, TextAnchor align, Color color, bool wrap = false)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            var txt = go.AddComponent<Text>();
            if (_uiFont != null) txt.font = _uiFont;
            txt.fontSize = Mathf.Max(8, fontSize);
            txt.alignment = align;
            txt.color = color;
            txt.supportRichText = true;
            txt.text = content ?? string.Empty;
            txt.horizontalOverflow = wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
            txt.verticalOverflow = wrap ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            txt.resizeTextForBestFit = false;
            txt.raycastTarget = false;
            return txt;
        }

        private static void AddShadow(Text txt)
        {
            if (txt == null || txt.gameObject == null) return;
            try
            {
                var sh = txt.gameObject.GetComponent<Shadow>() ?? txt.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0f, 0f, 0f, 0.92f);
                sh.effectDistance = new Vector2(1.2f, -1.2f);
            }
            catch { }
        }

        private static Button CreateStaticButton(
            Transform parent, string name, string label, float x, float y, float w, float h, int fontSize,
            out Image bgImg, out Text labelTxt, Action onClick)
        {
            return CreateButtonInternal(
                parent, name, label, x, y, w, h, fontSize,
                new Color(0.15f, 0.16f, 0.20f, 1f), Color.white,
                _staticActions, out bgImg, out labelTxt, onClick);
        }

        private static Button CreateActionButton(
            Transform parent, string name, string label, float x, float y, float w, float h, int fontSize,
            Color bgCol, Color fgCol, Action onClick)
        {
            return CreateButtonInternal(
                parent, name, label, x, y, w, h, fontSize, bgCol, fgCol,
                _dynamicActions, out _, out _, onClick);
        }

        private static Button CreateButtonInternal(
            Transform parent, string name, string label, float x, float y, float w, float h, int fontSize,
            Color bgCol, Color fgCol, List<UnityAction> actionSink,
            out Image bgImg, out Text labelTxt, Action onClick)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(parent, false);
            bgImg = go.AddComponent<Image>();
            SetTopLeft(bgImg.rectTransform, x, y, w, h);
            bgImg.sprite = GetNineSlice(_texBtnNormal);
            bgImg.type = Image.Type.Sliced;
            bgImg.fillCenter = true;
            bgImg.color = bgCol;
            bgImg.raycastTarget = true;

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            btn.transition = Selectable.Transition.ColorTint;
            var cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.18f, 1.15f, 1.08f, 1f);
            cb.pressedColor = new Color(0.82f, 0.78f, 0.72f, 1f);
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.75f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.05f;
            btn.colors = cb;

            var nav = btn.navigation;
            nav.mode = Navigation.Mode.None;
            btn.navigation = nav;

            if (onClick != null)
            {
                var uAct = DelegateSupport.ConvertDelegate<UnityAction>(onClick);
                actionSink.Add(uAct);
                btn.onClick.AddListener(uAct);
            }

            labelTxt = CreateText(go.transform, "Label", label, fontSize, TextAnchor.MiddleCenter, fgCol);
            SetStretch(labelTxt.rectTransform, 4f, 0f, 4f, 0f);
            return btn;
        }

        private static void PlayOpenCloseClip()
        {
            try
            {
                var ac = AudioController.instance;
                if (ac != null && ac.PDAOpenAndCloseClip != null)
                    ac.PlayUI(ac.PDAOpenAndCloseClip);
            }
            catch { }
        }
    }
}
