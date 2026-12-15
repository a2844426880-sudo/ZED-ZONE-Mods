using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedRV
{
    internal static class RvHudAndUpgradeUI
    {
        internal static bool UpgradePanelOpen { get; private set; }
        internal static bool AssemblyPadOpen { get; private set; }
        internal static bool RemotePanelOpen { get; private set; }
        internal static bool MusicPanelOpen { get; private set; }

        private static readonly List<Rect> _frameRects = new List<Rect>(8);
        private static readonly List<Rect> _liveRects = new List<Rect>(8);
        private static readonly List<RvVehicleAttachment> _rvListCache = new List<RvVehicleAttachment>(8);
        private static float _activeGuiScale = 1.0f;
        private static float _blockWorldMouseUntil;
        private static float _suppressPlayerPanelUntil;
        private static float _lastRemoteToggleAt = -10f;

        private static RvVehicleAttachment _upgradeTarget;
        private static TerrainObject _assemblyPadTarget;
        private static RvVehicleAttachment _remoteTarget;
        private static RvVehicleAttachment _musicTarget;
        private static int _dashboardTab = 0;          // 0 = Upgrades & Utilities, 1 = Rename & Paint, 2 = Music Hall, 3 = Security & Lock
        private static int _whitelistPage = 0;
        private static int _upgradeScrollOffset = 0;
        private static float _rightScrollY = 0f;
        private static readonly List<RvUpgradeDef> _visibleUpgradesCache = new List<RvUpgradeDef>(16);
        private static string _activeHoldTag;
        private static string _activeSliderId;
        private static bool _hadMouseHoldLastFrame;

        private static bool _stylesInit;
        private static Font _uiFont;
        private static GUIStyle[] _paintMainStyles;
        private static GUIStyle[] _paintAccentStyles;

        private static Texture2D _texBgDark;
        private static Texture2D _texBgCard;
        private static Texture2D _texBgHeader;
        private static Texture2D _texAmber;
        private static Texture2D _texBorder;
        private static Texture2D _texBarBg;
        private static Texture2D _texBarGreen;
        private static Texture2D _texBarBlue;
        private static Texture2D _texBtnNormal;
        private static Texture2D _texBtnPrimary;

        private static GUIStyle _stPanel;
        private static GUIStyle _stCard;
        private static GUIStyle _stHeader;
        private static GUIStyle _stAmberStrip;
        private static GUIStyle _stBorderLine;
        private static GUIStyle _stBarBg;
        private static GUIStyle _stBarAmber;
        private static GUIStyle _stBarGreen;
        private static GUIStyle _stBarBlue;
        private static GUIStyle _stBtn;
        private static GUIStyle _stBtnPrimary;
        private static GUIStyle _stTitle;
        private static GUIStyle _stSub;
        private static GUIStyle _stSubWrap;
        private static GUIStyle _stSubRight;
        private static GUIStyle _stSubCompact;
        private static GUIStyle _stBody;
        private static GUIStyle _stBodySingle;
        private static GUIStyle _stGood;
        private static GUIStyle _stGoodCompact;
        private static GUIStyle _stGoodWrap;
        private static GUIStyle _stBad;
        private static GUIStyle _stBadCompact;

        internal static GUIStyle StPanel => _stPanel;
        internal static GUIStyle StCard => _stCard;
        internal static GUIStyle StHeader => _stHeader;
        internal static GUIStyle StAmberStrip => _stAmberStrip;
        internal static GUIStyle StBorderLine => _stBorderLine;
        internal static GUIStyle StBarBg => _stBarBg;
        internal static GUIStyle StBarAmber => _stBarAmber;
        internal static GUIStyle StBtn => _stBtn;
        internal static GUIStyle StBtnPrimary => _stBtnPrimary;
        internal static GUIStyle StTitle => _stTitle;
        internal static GUIStyle StSub => _stSub;
        internal static GUIStyle StSubWrap => _stSubWrap;
        internal static GUIStyle StSubRight => _stSubRight;
        internal static GUIStyle StBody => _stBody;
        internal static GUIStyle StGood => _stGood;
        internal static GUIStyle StBad => _stBad;

        internal static void EnsureStylesPublic() => EnsureStyles();
        internal static void DrawFilledRectPublic(Rect r, GUIStyle st) => DrawFilledRect(r, st);
        internal static void DrawProgressBarPublic(Rect r, float ratio, GUIStyle fillStyle) => DrawProgressBar(r, ratio, fillStyle);

        internal static float ActiveGuiScale => Mathf.Max(0.5f, _activeGuiScale);
        internal static float UiScreenW => Screen.width / ActiveGuiScale;
        internal static float UiScreenH => Screen.height / ActiveGuiScale;

        internal static int GetConfiguredUiScaleMode()
        {
            int m = ZedRVPlugin.CfgUiScaleMode != null ? ZedRVPlugin.CfgUiScaleMode.Value : 0;
            return (m >= 0 && m <= 6) ? m : 0;
        }

        internal static float GetBaseUiScale()
        {
            switch (GetConfiguredUiScaleMode())
            {
                case 1: return 0.85f;
                case 2: return 1.00f;
                case 3: return 1.15f;
                case 4: return 1.25f;
                case 5: return 1.40f;
                case 6: return 1.60f;
                default:
                    float resRatio = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
                    if (resRatio >= 1.85f) return 1.45f; // 4K (3840x2160)
                    if (resRatio >= 1.28f) return 1.20f; // 2K / 1440p (2560x1440)
                    if (resRatio >= 0.96f) return 1.00f; // 1080p
                    return Mathf.Clamp(resRatio, 0.88f, 1.00f);
            }
        }

        internal static float GetEffectiveUiScale(float minLogicalW = 0f, float minLogicalH = 0f)
        {
            float s = GetBaseUiScale();
            if (minLogicalW > 1f)
            {
                float maxW = Mathf.Max(0.75f, (Screen.width - 16f) / minLogicalW);
                if (s > maxW) s = maxW;
            }
            if (minLogicalH > 1f)
            {
                float maxH = Mathf.Max(0.75f, (Screen.height - 16f) / minLogicalH);
                if (s > maxH) s = maxH;
            }
            return Mathf.Clamp(s, 0.75f, 1.65f);
        }

        internal static string GetScaleBadgeButtonText(bool compact = false)
        {
            int mode = GetConfiguredUiScaleMode();
            int pct = Mathf.RoundToInt(GetBaseUiScale() * 100f);
            if (mode == 0)
            {
                return compact
                    ? RvL10n.L($"自动{pct}%", $"自動{pct}%", $"Auto{pct}%")
                    : RvL10n.L($"缩放:自动", $"縮放:自動", "Scale:Auto");
            }
            return compact ? $"{pct}%" : RvL10n.L($"缩放:{pct}%", $"縮放:{pct}%", $"Scale:{pct}%");
        }

        internal static void CycleUiScaleMode()
        {
            int cur = GetConfiguredUiScaleMode();
            int next = (cur + 1) % 7;
            if (ZedRVPlugin.CfgUiScaleMode != null)
            {
                ZedRVPlugin.CfgUiScaleMode.Value = next;
            }
            int pct = Mathf.RoundToInt(GetBaseUiScale() * 100f);
            string toast = next == 0
                ? RvL10n.L($"房车界面缩放已切换为：随分辨率自动 ({pct}%)", $"房車介面縮放已切換為：隨解析度自動 ({pct}%)", $"RV UI Scale: Auto ({pct}%)")
                : RvL10n.L($"房车界面缩放已切换为：{pct}%", $"房車介面縮放已切換為：{pct}%", $"RV UI Scale set to {pct}%");
            RvManager.ShowToast(toast, true);
        }

        internal static Rect ScaleRectToPhysical(Rect r, float scale)
        {
            return new Rect(r.x * scale, r.y * scale, r.width * scale, r.height * scale);
        }

        internal static bool IsAnyModalOpen => UpgradePanelOpen || AssemblyPadOpen || MusicPanelOpen;

        internal static void ArmClickBlock(float duration = 0.25f)
        {
            _blockWorldMouseUntil = Mathf.Max(_blockWorldMouseUntil, Time.unscaledTime + duration);
        }

        internal static void SuppressPlayerPanelBrief(float duration = 0.18f)
        {
            _suppressPlayerPanelUntil = Mathf.Max(_suppressPlayerPanelUntil, Time.unscaledTime + duration);
        }

        internal static bool ShouldSuppressPlayerPanelOpen() => Time.unscaledTime < _suppressPlayerPanelUntil;

        internal static bool ShouldBlockWorldPointer()
        {
            if (Rv3DPaintStudio.IsOpen || IsAnyModalOpen || !string.IsNullOrEmpty(_activeSliderId)) return true;
            if (Time.unscaledTime < _blockWorldMouseUntil) return true;
            return IsScreenPointOverUI(Input.mousePosition);
        }

        internal static bool IsScreenPointOverUI(Vector2 mousePosScreen)
        {
            float guiY = Screen.height - mousePosScreen.y;
            Vector2 pt = new Vector2(mousePosScreen.x, guiY);
            if (Rv3DDecorateMode.IsActive && Rv3DDecorateMode.IsScreenPointOverUI(pt)) return true;
            for (int i = 0; i < _liveRects.Count; i++)
            {
                if (_liveRects[i].Contains(pt)) return true;
            }
            return false;
        }

        internal static void OpenUpgradePanel(RvVehicleAttachment rv, int initialTab = 0)
        {
            if (rv == null) return;
            ArmClickBlock(0.30f);
            _upgradeTarget = rv;
            _dashboardTab = Mathf.Clamp(initialTab, 0, 3);
            _rightScrollY = 0f;
            UpgradePanelOpen = true;
            AssemblyPadOpen = false;
            MusicPanelOpen = false;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        internal static void OpenMusicPanel(RvVehicleAttachment rv)
        {
            if (rv == null) return;
            ArmClickBlock(0.30f);
            _musicTarget = rv;
            MusicPanelOpen = true;
            UpgradePanelOpen = false;
            AssemblyPadOpen = false;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        internal static void ToggleMusicPanel(RvVehicleAttachment rv)
        {
            if (MusicPanelOpen)
            {
                CloseAllModals();
            }
            else if (rv != null)
            {
                OpenMusicPanel(rv);
            }
        }

        internal static void RequestOpenRenameDialog(RvVehicleAttachment rv, bool reopenDashboardAfter)
        {
            if (rv == null || rv.Vehicle == null) return;
            ArmClickBlock(0.35f);
            UpgradePanelOpen = false;
            AssemblyPadOpen = false;

            var tip = TextInputPanel.instance;
            if (tip == null)
            {
                RvManager.ShowToast(RvL10n.L(
                    "当前无法拉起文字输入框，可在后备箱标题处点铅笔图标改名，或在工坊中点选推荐灵感名称！",
                    "當前無法拉起文字輸入框，可在後車廂標題處點鉛筆圖示改名，或在工坊中點選推薦靈感名稱！",
                    "Cannot open text input right now. Rename from trunk header or pick a preset name in Workshop!"), true);
                if (reopenDashboardAfter) OpenUpgradePanel(rv, 1);
                return;
            }

            string initialText = rv.HasCustomName ? rv.GetCustomName() : "";
            var capturedRv = rv;
            bool shouldReopen = reopenDashboardAfter;
            tip.OpenPanel(initialText, (Action<string>)(newText =>
            {
                try
                {
                    if (capturedRv != null && capturedRv.Vehicle != null)
                    {
                        capturedRv.SetCustomName(newText, out string msg);
                        RvManager.ShowToast(msg, true);
                        if (shouldReopen) OpenUpgradePanel(capturedRv, 1);
                    }
                }
                catch { }
            }));
        }

        internal static void RequestOpenWhitelistAddDialog(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Vehicle == null) return;
            ArmClickBlock(0.35f);
            UpgradePanelOpen = false;
            AssemblyPadOpen = false;
            MusicPanelOpen = false;

            var tip = TextInputPanel.instance;
            if (tip == null)
            {
                RvManager.ShowToast(RvL10n.L(
                    "当前无法拉起文字输入框，请稍后重试或在联机队友列表中直接一键添加！",
                    "當前無法拉起文字輸入框，請稍後重試或在連線隊友清單中直接一鍵新增！",
                    "Cannot open text input right now. Retry later or add an online teammate with one click!"), true);
                OpenUpgradePanel(rv, 3);
                return;
            }

            var capturedRv = rv;
            tip.OpenPanel("", (Action<string>)(input =>
            {
                try
                {
                    if (capturedRv != null && capturedRv.Vehicle != null)
                    {
                        if (!string.IsNullOrWhiteSpace(input))
                        {
                            RvSecuritySystem.AddWhitelistEntry(capturedRv, input, out string msg);
                            RvManager.ShowToast(msg, true);
                        }
                        OpenUpgradePanel(capturedRv, 3);
                    }
                }
                catch { }
            }));
        }

        internal static void OpenAssemblyPadPanel(TerrainObject pad)
        {
            if (pad == null) return;
            ArmClickBlock(0.30f);
            _assemblyPadTarget = pad;
            AssemblyPadOpen = true;
            UpgradePanelOpen = false;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        internal static void OpenRemotePanel(RvVehicleAttachment preferred = null)
        {
            var player = GameController.instance?.playerCharacter;
            if (player != null && !RvCatalogAndAssets.PlayerHasRemoteItem(player))
            {
                RvManager.ShowToast(RvL10n.L(
                    "随身背包里没有【房车智能遥控器】！可在车内壁挂终端免费补领，或空手制作。",
                    "隨身背包裡沒有【房車智慧遙控器】！可在車內壁掛終端免費補領，或空手製作。",
                    "No [RV Smart Remote] in inventory! Claim one free at the cabin wall terminal or hand-craft one."), true);
                return;
            }
            ArmClickBlock(0.30f);
            if (preferred != null) _remoteTarget = preferred;
            RemotePanelOpen = true;
            _lastRemoteToggleAt = Time.unscaledTime;
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        internal static void CloseRemotePanel()
        {
            if (RemotePanelOpen) ArmClickBlock(0.25f);
            RemotePanelOpen = false;
            _activeHoldTag = null;
            _activeSliderId = null;
            _hadMouseHoldLastFrame = false;
            RvManager.StopKeyboardRcCapture();
            if (_remoteTarget != null && _remoteTarget.IsManualRcDrivingActive)
            {
                _remoteTarget.StopAllRemoteDriving(true);
            }
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        internal static void ToggleRemotePanel(RvVehicleAttachment preferred = null)
        {
            if (Time.unscaledTime - _lastRemoteToggleAt < 0.15f) return;
            _lastRemoteToggleAt = Time.unscaledTime;
            if (RemotePanelOpen) CloseRemotePanel();
            else OpenRemotePanel(preferred);
        }

        internal static void CloseAllModals()
        {
            if (IsAnyModalOpen) ArmClickBlock(0.25f);
            UpgradePanelOpen = false;
            AssemblyPadOpen = false;
            MusicPanelOpen = false;
            _activeSliderId = null;
            _rightScrollY = 0f;
            _upgradeTarget = null;
            _assemblyPadTarget = null;
            _musicTarget = null;
            try { MouseController.InvalidateCursorCache(); } catch { }
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            t.filterMode = FilterMode.Point;
            Color32 c32 = (Color32)c;
            t.SetPixels32(new Color32[] { c32, c32, c32, c32 });
            t.Apply(false, false);
            return t;
        }

        private static void EnsureStyles()
        {
            if (_stylesInit && _stPanel != null) return;
            _stylesInit = true;

            try { _uiFont = ToolSelectPanel.GetFont(); } catch { }
            if (_uiFont == null) _uiFont = GUI.skin.font;

            _texBgDark = MakeSolidTex(new Color(0.075f, 0.075f, 0.078f, 0.96f));
            _texBgCard = MakeSolidTex(new Color(0.110f, 0.114f, 0.125f, 0.98f));
            _texBgHeader = MakeSolidTex(new Color(0.135f, 0.138f, 0.148f, 1.0f));
            _texAmber = MakeSolidTex(new Color(0.85f, 0.50f, 0.16f, 1.0f));
            _texBorder = MakeSolidTex(new Color(0.24f, 0.24f, 0.26f, 1.0f));
            _texBarBg = MakeSolidTex(new Color(0.05f, 0.05f, 0.06f, 1.0f));
            _texBarGreen = MakeSolidTex(new Color(0.34f, 0.70f, 0.41f, 1.0f));
            _texBarBlue = MakeSolidTex(new Color(0.32f, 0.64f, 0.84f, 1.0f));
            _texBtnNormal = MakeSolidTex(new Color(0.16f, 0.165f, 0.18f, 0.98f));
            _texBtnPrimary = MakeSolidTex(new Color(0.28f, 0.19f, 0.09f, 0.98f));

            GUIStyle BoxFrom(Texture2D bg)
            {
                var st = new GUIStyle(GUI.skin.label);
                st.normal.background = bg;
                st.hover.background = bg;
                st.active.background = bg;
                st.font = _uiFont;
                return st;
            }

            _stPanel = BoxFrom(_texBgDark);
            _stCard = BoxFrom(_texBgCard);
            _stHeader = BoxFrom(_texBgHeader);
            _stAmberStrip = BoxFrom(_texAmber);
            _stBorderLine = BoxFrom(_texBorder);
            _stBarBg = BoxFrom(_texBarBg);
            _stBarAmber = BoxFrom(_texAmber);
            _stBarGreen = BoxFrom(_texBarGreen);
            _stBarBlue = BoxFrom(_texBarBlue);

            _stBtn = new GUIStyle(GUI.skin.button);
            _stBtn.font = _uiFont;
            _stBtn.fontSize = 13;
            _stBtn.normal.background = _texBtnNormal;
            _stBtn.hover.background = _texBorder;
            _stBtn.active.background = _texAmber;
            _stBtn.normal.textColor = new Color(0.95f, 0.93f, 0.90f, 1f);
            _stBtn.hover.textColor = new Color(1f, 0.86f, 0.60f, 1f);

            _stBtnPrimary = new GUIStyle(_stBtn);
            _stBtnPrimary.normal.background = _texBtnPrimary;
            _stBtnPrimary.normal.textColor = new Color(1f, 0.84f, 0.56f, 1f);

            _stTitle = new GUIStyle(GUI.skin.label);
            _stTitle.font = _uiFont;
            _stTitle.fontSize = 15;
            _stTitle.wordWrap = false;
            _stTitle.alignment = TextAnchor.MiddleLeft;
            _stTitle.padding.top = 1;
            _stTitle.padding.bottom = 1;
            _stTitle.normal.textColor = new Color(0.96f, 0.94f, 0.91f, 1f);

            _stSub = new GUIStyle(GUI.skin.label);
            _stSub.font = _uiFont;
            _stSub.fontSize = 12;
            _stSub.wordWrap = false;
            _stSub.alignment = TextAnchor.MiddleLeft;
            _stSub.padding.top = 1;
            _stSub.padding.bottom = 1;
            _stSub.normal.textColor = new Color(0.76f, 0.75f, 0.72f, 1f);

            _stSubCompact = new GUIStyle(_stSub);
            _stSubCompact.fontSize = 11;

            _stSubWrap = new GUIStyle(_stSub);
            _stSubWrap.wordWrap = true;
            _stSubWrap.alignment = TextAnchor.UpperLeft;

            _stSubRight = new GUIStyle(_stSub);
            _stSubRight.wordWrap = false;
            _stSubRight.alignment = TextAnchor.MiddleRight;

            _stBody = new GUIStyle(GUI.skin.label);
            _stBody.font = _uiFont;
            _stBody.fontSize = 13;
            _stBody.wordWrap = true;
            _stBody.alignment = TextAnchor.MiddleLeft;
            _stBody.padding.top = 1;
            _stBody.padding.bottom = 1;
            _stBody.normal.textColor = new Color(0.92f, 0.90f, 0.86f, 1f);

            _stBodySingle = new GUIStyle(_stBody);
            _stBodySingle.wordWrap = false;
            _stBodySingle.alignment = TextAnchor.MiddleLeft;

            _stGood = new GUIStyle(_stSub);
            _stGood.wordWrap = false;
            _stGood.normal.textColor = new Color(0.45f, 0.86f, 0.52f, 1f);

            _stGoodCompact = new GUIStyle(_stGood);
            _stGoodCompact.fontSize = 11;

            _stGoodWrap = new GUIStyle(_stGood);
            _stGoodWrap.wordWrap = true;
            _stGoodWrap.alignment = TextAnchor.UpperLeft;

            _stBad = new GUIStyle(_stSub);
            _stBad.wordWrap = false;
            _stBad.normal.textColor = new Color(0.92f, 0.42f, 0.36f, 1f);

            _stBadCompact = new GUIStyle(_stBad);
            _stBadCompact.fontSize = 11;

            int themeCount = RvPaintThemes.All.Length;
            _paintMainStyles = new GUIStyle[themeCount];
            _paintAccentStyles = new GUIStyle[themeCount];
            for (int i = 0; i < themeCount; i++)
            {
                _paintMainStyles[i] = BoxFrom(MakeSolidTex(RvPaintThemes.All[i].SwatchMain));
                _paintAccentStyles[i] = BoxFrom(MakeSolidTex(RvPaintThemes.All[i].SwatchAccent));
            }
        }

        private static void DrawFilledRect(Rect r, GUIStyle st)
        {
            if (r.width <= 0.5f || r.height <= 0.5f) return;
            GUI.Box(r, "", st);
        }

        private static void DrawWindowFrame(Rect r, string title, out Rect closeRect)
        {
            DrawFilledRect(r, _stPanel);
            DrawFilledRect(new Rect(r.x, r.y, r.width, 2f), _stBorderLine);
            DrawFilledRect(new Rect(r.x, r.yMax - 2f, r.width, 2f), _stBorderLine);
            DrawFilledRect(new Rect(r.x, r.y, 2f, r.height), _stBorderLine);
            DrawFilledRect(new Rect(r.xMax - 2f, r.y, 2f, r.height), _stBorderLine);

            DrawFilledRect(new Rect(r.x + 2f, r.y + 2f, r.width - 4f, 36f), _stHeader);
            DrawFilledRect(new Rect(r.x + 2f, r.y + 2f, 4f, 36f), _stAmberStrip);

            closeRect = new Rect(r.xMax - 38f, r.y + 6f, 30f, 26f);
            Rect langRect = new Rect(closeRect.x - 86f, r.y + 6f, 80f, 26f);
            if (GUI.Button(langRect, RvL10n.GetBadgeButtonText(), _stBtn))
            {
                ArmClickBlock(0.25f);
                RvL10n.CycleLanguageMode();
            }

            bool narrow = r.width < 460f;
            float scaleW = narrow ? 56f : 74f;
            Rect scaleRect = new Rect(langRect.x - scaleW - 4f, r.y + 6f, scaleW, 26f);
            if (GUI.Button(scaleRect, GetScaleBadgeButtonText(compact: narrow), _stBtn))
            {
                ArmClickBlock(0.25f);
                CycleUiScaleMode();
            }

            float hintW = narrow ? 36f : 102f;
            string hintTxt = narrow
                ? RvL10n.L("Esc关", "Esc關", "Esc")
                : RvL10n.L("Esc / Tab 关闭", "Esc / Tab 關閉", "Esc / Tab Close");
            GUI.Label(new Rect(scaleRect.x - hintW - 4f, r.y + 8f, hintW, 24f), hintTxt, _stSubRight);
            GUI.Label(new Rect(r.x + 14f, r.y + 8f, Mathf.Max(90f, scaleRect.x - hintW - r.x - 20f), 26f), title, _stTitle);
        }

        private static void DrawProgressBar(Rect r, float ratio, GUIStyle fillStyle)
        {
            DrawFilledRect(r, _stBarBg);
            float cl = Mathf.Clamp01(ratio);
            if (cl > 0.01f)
            {
                DrawFilledRect(new Rect(r.x + 1f, r.y + 1f, Mathf.Max(2f, (r.width - 2f) * cl), r.height - 2f), fillStyle);
            }
        }

        private static float DrawAmberSlider(
            Rect trackRect,
            string sliderId,
            float value,
            float minVal,
            float maxVal,
            out bool changed,
            out bool released)
        {
            changed = false;
            released = false;

            float span = Mathf.Max(1e-4f, maxVal - minVal);
            float cur = Mathf.Clamp(value, minVal, maxVal);
            float ratio = Mathf.Clamp01((cur - minVal) / span);

            float usableW = Mathf.Max(8f, trackRect.width - 10f);
            Rect hitRect = new Rect(trackRect.x - 4f, trackRect.y - 5f, trackRect.width + 8f, trackRect.height + 10f);
            var ev = Event.current;

            if (_activeSliderId == sliderId && !Input.GetMouseButton(0))
            {
                _activeSliderId = null;
                released = true;
            }

            if (ev != null)
            {
                if (ev.type == EventType.MouseDown && ev.button == 0 && hitRect.Contains(ev.mousePosition))
                {
                    _activeSliderId = sliderId;
                    float nextRatio = Mathf.Clamp01((ev.mousePosition.x - (trackRect.x + 5f)) / usableW);
                    float nextVal = minVal + span * nextRatio;
                    if (Mathf.Abs(nextVal - cur) > 0.002f)
                    {
                        cur = nextVal;
                        ratio = nextRatio;
                        changed = true;
                    }
                    ArmClickBlock(0.30f);
                    ev.Use();
                }
                else if (ev.type == EventType.MouseDrag && _activeSliderId == sliderId)
                {
                    float nextRatio = Mathf.Clamp01((ev.mousePosition.x - (trackRect.x + 5f)) / usableW);
                    float nextVal = minVal + span * nextRatio;
                    if (Mathf.Abs(nextVal - cur) > 0.002f)
                    {
                        cur = nextVal;
                        ratio = nextRatio;
                        changed = true;
                    }
                    ArmClickBlock(0.30f);
                    ev.Use();
                }
                else if (ev.type == EventType.MouseUp && _activeSliderId == sliderId)
                {
                    _activeSliderId = null;
                    released = true;
                    ArmClickBlock(0.25f);
                    ev.Use();
                }
            }

            // 绘制轨道底衬、琥珀填充条与滑块抓手（纯 GUI.Box 零裁剪写法）
            DrawFilledRect(trackRect, _stBarBg);
            float fillW = Mathf.Max(2f, (trackRect.width - 2f) * ratio);
            if (ratio > 0.005f)
            {
                DrawFilledRect(new Rect(trackRect.x + 1f, trackRect.y + 1f, fillW, Mathf.Max(2f, trackRect.height - 2f)), _stBarAmber);
            }
            const float knobW = 12f;
            float knobX = Mathf.Clamp(trackRect.x + ratio * (trackRect.width - knobW), trackRect.x, trackRect.xMax - knobW);
            Rect knobRect = new Rect(knobX, trackRect.y - 2f, knobW, trackRect.height + 4f);
            DrawFilledRect(knobRect, _stBorderLine);
            DrawFilledRect(new Rect(knobRect.x + 1f, knobRect.y + 1f, knobRect.width - 2f, knobRect.height - 2f), _stBtnPrimary);

            return cur;
        }

        private static void DrawCabinLightBrightnessRow(
            float x,
            float y,
            float w,
            RvVehicleAttachment rv,
            string sliderId,
            bool checkAccess)
        {
            var rec = rv?.Record;
            if (rec == null) return;

            float bright = rec.GetNormalizedCabinLightBrightness();
            int pct = Mathf.RoundToInt(bright * 100f);
            string lbl = RvL10n.L($"暖灯亮度 {pct}%", $"暖燈亮度 {pct}%", $"Warm {pct}%");
            float lblW = 86f;
            GUI.Label(new Rect(x, y + 1f, lblW, 22f), lbl, _stSub);

            Rect track = new Rect(x + lblW + 4f, y + 6f, Mathf.Max(60f, w - lblW - 6f), 12f);
            float next = DrawAmberSlider(track, sliderId, bright, 0.10f, 1.00f, out bool changed, out bool released);

            if (changed)
            {
                if (checkAccess && !RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
                {
                    _activeSliderId = null;
                    RvManager.ShowToast(deny, true);
                    return;
                }
                if (rv.CabinCtrl != null)
                    rv.CabinCtrl.SetCabinLightBrightness(next, saveNow: false);
                else
                    rec.CabinLightBrightness = Mathf.Clamp(next, 0.10f, 1.00f);
            }
            else if (released)
            {
                RvStatePersistence.SaveCurrentWorld();
            }
        }

        private static bool DrawHoldButton(Rect r, string tag, string label, bool highlight = false)
        {
            GUI.Button(r, label, highlight || _activeHoldTag == tag ? _stBtnPrimary : _stBtn);
            bool mouseDownNow = Input.GetMouseButton(0);
            if (!mouseDownNow)
            {
                if (_activeHoldTag == tag) _activeHoldTag = null;
                return false;
            }
            float s = ActiveGuiScale;
            Vector2 guiMouse = new Vector2(Input.mousePosition.x / s, (Screen.height - Input.mousePosition.y) / s);
            if (r.Contains(guiMouse) && string.IsNullOrEmpty(_activeHoldTag))
            {
                _activeHoldTag = tag;
            }
            if (_activeHoldTag == tag)
            {
                ArmClickBlock(0.25f);
                return true;
            }
            return false;
        }

        internal static void DrawOnGUI()
        {
            _frameRects.Clear();
            var gc = GameController.instance;
            var player = gc?.playerCharacter;
            if (gc == null || player == null || !GameController.initFinishFlag || RvManager.IsNonSoftPauseBlockingUIOpen())
            {
                _liveRects.Clear();
                return;
            }

            if (gc.isSoftPaused)
            {
                EnsureStyles();
                var activeArcRv = RvVehicleAttachment.ActiveArcFurnacePanelRv;
                float softScale = GetEffectiveUiScale(560f, 200f);
                _activeGuiScale = softScale;
                Matrix4x4 prevSoftMat = GUI.matrix;
                try
                {
                    if (Mathf.Abs(softScale - 1f) > 0.005f)
                        GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(softScale, softScale, 1f));
                    if (activeArcRv != null && activeArcRv.IsArcFurnacePanelOpen())
                    {
                        DrawArcFurnaceOverlay(activeArcRv, player);
                    }
                }
                finally
                {
                    GUI.matrix = prevSoftMat;
                }

                _liveRects.Clear();
                for (int i = 0; i < _frameRects.Count; i++) _liveRects.Add(ScaleRectToPhysical(_frameRects[i], softScale));
                var softEv = Event.current;
                if (softEv != null && (softEv.type == EventType.MouseDown || softEv.type == EventType.MouseUp))
                {
                    Vector2 physMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                    for (int i = 0; i < _liveRects.Count; i++)
                    {
                        if (_liveRects[i].Contains(physMouse) || _liveRects[i].Contains(softEv.mousePosition))
                        {
                            ArmClickBlock(0.28f);
                            break;
                        }
                    }
                }
                return;
            }

            var curEv = Event.current;
            if ((IsAnyModalOpen || RemotePanelOpen) && curEv != null &&
                (curEv.keyCode == KeyCode.Tab || curEv.character == '\t'))
            {
                if (curEv.type == EventType.KeyDown)
                {
                    try { GUIUtility.keyboardControl = 0; } catch { }
                    ArmClickBlock(0.25f);
                    SuppressPlayerPanelBrief(0.18f);
                    if (IsAnyModalOpen) CloseAllModals();
                    else if (RemotePanelOpen) CloseRemotePanel();
                }
                curEv.Use();
                return;
            }

            EnsureStyles();

            float reqW = 0f;
            float reqH = 0f;
            if (UpgradePanelOpen) { reqW = Mathf.Max(reqW, 920f); reqH = Mathf.Max(reqH, 756f); }
            if (MusicPanelOpen) { reqW = Mathf.Max(reqW, 656f); reqH = Mathf.Max(reqH, 626f); }
            if (AssemblyPadOpen) { reqW = Mathf.Max(reqW, 596f); reqH = Mathf.Max(reqH, 464f); }
            if (RemotePanelOpen) { reqW = Mathf.Max(reqW, 404f); reqH = Mathf.Max(reqH, 732f); }
            float s = GetEffectiveUiScale(reqW, reqH);
            _activeGuiScale = s;

            Matrix4x4 prevMat = GUI.matrix;
            try
            {
                if (Mathf.Abs(s - 1f) > 0.005f)
                    GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(s, s, 1f));

                // 0. Side Car-Audio Bar (only fallback when custom uGUI dashboard is inactive) & Cabin Top Rolling Lyrics
                if (!RvDashboardHud.IsActive)
                    RvMusicUI.DrawDrivingMiniBar(player, _frameRects);
                RvMusicUI.DrawCabinFloatingLyricBar(player, _frameRects);

                // 1. Handheld Remote Control Overlay (opened only via Remote Item in QuickBar/Inventory or [F7] while carried)
                if (RemotePanelOpen)
                {
                    if (!RvCatalogAndAssets.PlayerHasRemoteItem(player))
                    {
                        CloseRemotePanel();
                    }
                    else
                    {
                        DrawRemoteControlPanel(player);
                    }
                }

                // 2. Fixed Interior Wall Control Terminal / Upgrade & Utility Dashboard
                if (UpgradePanelOpen)
                {
                    if (_upgradeTarget == null || _upgradeTarget.Vehicle == null)
                    {
                        CloseAllModals();
                    }
                    else
                    {
                        DrawUpgradeDashboard(_upgradeTarget, player);
                    }
                }

                // 3. Heavy RV Assembly Pad Modal
                if (AssemblyPadOpen)
                {
                    if (_assemblyPadTarget == null || !_assemblyPadTarget.gameObject.activeInHierarchy)
                    {
                        CloseAllModals();
                    }
                    else
                    {
                        DrawAssemblyPadModal(_assemblyPadTarget, player);
                    }
                }

                // 4. Standalone Car Music Hall Modal (opened via [U] / Driving Mini Bar / Remote)
                if (MusicPanelOpen)
                {
                    if (_musicTarget == null || _musicTarget.Vehicle == null)
                    {
                        CloseAllModals();
                    }
                    else
                    {
                        DrawStandaloneMusicModal(_musicTarget);
                    }
                }

                // 5. Roof Turret Gunner HUD (only visible while seated in turret)
                RvRoofTurretSystem.DrawTurretHudOnGui(_frameRects);
            }
            finally
            {
                GUI.matrix = prevMat;
            }

            _liveRects.Clear();
            for (int i = 0; i < _frameRects.Count; i++) _liveRects.Add(ScaleRectToPhysical(_frameRects[i], s));

            if (IsAnyModalOpen || RemotePanelOpen || IsScreenPointOverUI(Input.mousePosition))
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }

            // Consume mouse down events falling inside any active ZedRV UI rect so IMGUI doesn't leak click-through
            var ev = Event.current;
            if (ev != null && (ev.type == EventType.MouseDown || ev.type == EventType.MouseUp))
            {
                Vector2 physMouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
                for (int i = 0; i < _liveRects.Count; i++)
                {
                    if (_liveRects[i].Contains(physMouse) || _liveRects[i].Contains(ev.mousePosition))
                    {
                        ArmClickBlock(0.28f);
                        break;
                    }
                }
            }
        }

        private static void DrawRemoteControlPanel(HumanCharacterController player)
        {
            RvManager.GetAllLiveRvs(_rvListCache, player);
            if (_rvListCache.Count == 0)
            {
                _remoteTarget = null;
            }
            else if (_remoteTarget == null || _remoteTarget.Vehicle == null || !_rvListCache.Contains(_remoteTarget))
            {
                _remoteTarget = RvManager.GetContextRvForPlayer(player) ?? _rvListCache[0];
            }

            float w = 384f;
            float h = 716f;
            float x = Mathf.Max(12f, UiScreenW - w - 16f);
            float y = Mathf.Clamp((UiScreenH - h) * 0.5f, 12f, Mathf.Max(12f, UiScreenH - h - 12f));
            Rect win = new Rect(x, y, w, h);
            _frameRects.Add(win);

            DrawWindowFrame(win, RvL10n.L("房车智能遥控终端", "房車智慧遙控終端", "RV Smart Remote"), out Rect closeBtn);
            if (GUI.Button(closeBtn, "X", _stBtn))
            {
                CloseRemotePanel();
                return;
            }

            if (_remoteTarget == null || _remoteTarget.Vehicle == null || _remoteTarget.Record == null)
            {
                var offLines = new List<string>(4);
                var store = RvStatePersistence.CurrentStore;
                if (store?.Records != null)
                {
                    Vector2 offPlayerPos = player.transform.position;
                    RvStatePersistence.GetCurrentIslandContext(out string curMapId, out int curIslandIdx, out bool curOnSecond);
                    var sameIslandRecs = new List<RvPersistentRecord>(4);
                    var otherIslandRecs = new List<RvPersistentRecord>(4);
                    foreach (var kv in store.Records)
                    {
                        var rRec = kv.Value;
                        if (rRec == null) continue;
                        if (RvStatePersistence.IsRecordOnCurrentIsland(rRec, curMapId, curIslandIdx, curOnSecond))
                            sameIslandRecs.Add(rRec);
                        else
                            otherIslandRecs.Add(rRec);
                    }

                    var orderedRecs = new List<RvPersistentRecord>(sameIslandRecs.Count + otherIslandRecs.Count);
                    orderedRecs.AddRange(sameIslandRecs);
                    orderedRecs.AddRange(otherIslandRecs);

                    for (int ri = 0; ri < orderedRecs.Count; ri++)
                    {
                        var rRec = orderedRecs[ri];
                        string rName = !string.IsNullOrEmpty(rRec.CustomName)
                            ? rRec.CustomName
                            : (rRec.Kind == RvKind.HeavyExpandable
                                ? RvL10n.L("重工领航者(重型)", "重工領航者(重型)", "Heavy RV (Heavy)")
                                : RvL10n.L("轻型露营房车(轻型)", "輕型露營房車(輕型)", "Light Camper (Light)"));
                        string islandBadge = RvStatePersistence.GetRecordIslandBadge(rRec);
                        bool onCurIsland = RvStatePersistence.IsRecordOnCurrentIsland(rRec, curMapId, curIslandIdx, curOnSecond);
                        bool hasP = rRec.HasLastWorldPos || (rRec.IsParked && (Mathf.Abs(rRec.ParkedX) > 0.01f || Mathf.Abs(rRec.ParkedY) > 0.01f));
                        Vector2 pos = hasP
                            ? (rRec.HasLastWorldPos ? new Vector2(rRec.LastWorldX, rRec.LastWorldY) : new Vector2(rRec.ParkedX, rRec.ParkedY))
                            : Vector2.zero;

                        if (!onCurIsland)
                        {
                            if (hasP)
                            {
                                offLines.Add(RvL10n.L(
                                    $"• {islandBadge} {rName}：位于其他岛屿 ({pos.x:F0}, {pos.y:F0})",
                                    $"• {islandBadge} {rName}：位於其他島嶼 ({pos.x:F0}, {pos.y:F0})",
                                    $"• {islandBadge} {rName}: On another island ({pos.x:F0}, {pos.y:F0})"));
                            }
                            else
                            {
                                offLines.Add(RvL10n.L(
                                    $"• {islandBadge} {rName}：位于其他岛屿",
                                    $"• {islandBadge} {rName}：位於其他島嶼",
                                    $"• {islandBadge} {rName}: On another island"));
                            }
                        }
                        else if (hasP)
                        {
                            float d = Vector2.Distance(offPlayerPos, pos);
                            string dir = RvCatalogAndAssets.FormatRelativeDirection(pos - offPlayerPos);
                            offLines.Add($"• {islandBadge} {rName}：{dir} {d:F0}m ({pos.x:F0}, {pos.y:F0})");
                        }
                        else
                        {
                            offLines.Add($"• {islandBadge} {rName}：" + RvL10n.L("坐标待同步", "座標待同步", "Coords pending"));
                        }
                        if (offLines.Count >= 4) break;
                    }
                }

                float cardH = offLines.Count > 0 ? (114f + offLines.Count * 22f) : 112f;
                Rect emptyCard = new Rect(win.x + 12f, win.y + 46f, w - 24f, cardH);
                DrawFilledRect(emptyCard, _stCard);
                GUI.Label(new Rect(emptyCard.x + 12f, emptyCard.y + 12f, emptyCard.width - 24f, 64f),
                    RvL10n.L(
                        "当前已加载区块内暂未发现你的房车。\n请朝房车位置走近，或通过野外翻新 / 在拼装台建造房车。",
                        "當前已載入區塊內暫未發現你的房車。\n請朝房車位置走近，或透過野外翻新 / 在拼裝台建造房車。",
                        "No RV in currently loaded chunks.\nMove closer to your RV, refurbish a wreck, or build at Assembly Pad."),
                    _stSubWrap);
                if (offLines.Count > 0)
                {
                    GUI.Label(new Rect(emptyCard.x + 12f, emptyCard.y + 78f, emptyCard.width - 24f, 22f),
                        RvL10n.L("已知房车档案位置（按岛屿区分）：", "已知房車檔案位置（按島嶼區分）：", "Known RV Records (By Island):"), _stBody);
                    for (int oi = 0; oi < offLines.Count; oi++)
                    {
                        GUI.Label(new Rect(emptyCard.x + 14f, emptyCard.y + 102f + oi * 22f, emptyCard.width - 28f, 20f),
                            offLines[oi], _stSub);
                    }
                }
                return;
            }

            var rv = _remoteTarget;
            var rec = rv.Record;
            int idx = Mathf.Max(0, _rvListCache.IndexOf(rv));

            // 1. Selector & Telemetry Card
            Rect teleCard = new Rect(win.x + 12f, win.y + 44f, w - 24f, 92f);
            DrawFilledRect(teleCard, _stCard);
            if (GUI.Button(new Rect(teleCard.x + 6f, teleCard.y + 6f, 26f, 24f), "<", _stBtn) && _rvListCache.Count > 1)
            {
                ArmClickBlock(0.25f);
                RvManager.StopKeyboardRcCapture();
                _remoteTarget = _rvListCache[(idx - 1 + _rvListCache.Count) % _rvListCache.Count];
                rv = _remoteTarget;
                rec = rv.Record;
            }
            string shortTitle = rv.GetShortDisplayTitle();
            string lockBadge = !RvSecuritySystem.CanLocalPlayerAccess(rv, out _)
                ? RvL10n.L(" [已锁·无权限]", " [已鎖·無權限]", " [Locked·Denied]")
                : (rec.IsSecurityLocked ? RvL10n.L(" [已锁]", " [已鎖]", " [Locked]") : "");
            GUI.Label(new Rect(teleCard.x + 36f, teleCard.y + 6f, teleCard.width - 128f, 24f),
                $"{shortTitle}{lockBadge} ({idx + 1}/{_rvListCache.Count})", _stBody);
            if (GUI.Button(new Rect(teleCard.xMax - 88f, teleCard.y + 6f, 54f, 24f), RvL10n.L("改名", "改名", "Name"), _stBtn))
            {
                ArmClickBlock(0.30f);
                if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
                {
                    RvManager.ShowToast(deny, true);
                }
                else
                {
                    RequestOpenRenameDialog(rv, reopenDashboardAfter: false);
                    return;
                }
            }
            if (GUI.Button(new Rect(teleCard.xMax - 32f, teleCard.y + 6f, 26f, 24f), ">", _stBtn) && _rvListCache.Count > 1)
            {
                ArmClickBlock(0.25f);
                RvManager.StopKeyboardRcCapture();
                _remoteTarget = _rvListCache[(idx + 1) % _rvListCache.Count];
                rv = _remoteTarget;
                rec = rv.Record;
            }

            Vector2 rvPos = rv.Vehicle.transform.position;
            Vector2 pPos = player.transform.position;
            float dist = Vector2.Distance(pPos, rvPos);
            string relDir = RvCatalogAndAssets.FormatRelativeDirection(rvPos - pPos);
            float fuelPct = rv.GetFuelPercent();
            float hullPct = rv.GetHullPercent();
            bool engOn = rv.IsEngineRunning();
            string engLabel = engOn
                ? RvL10n.L("引擎运转", "引擎運轉", "Eng ON")
                : RvL10n.L("已熄火", "已熄火", "Eng OFF");
            bool isExpanded = rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded;
            string parkLabel = rv.Kind == RvKind.HeavyExpandable
                ? (isExpanded ? RvL10n.L("3D拓展舱展开", "3D拓展艙展開", "Slide-Out OPEN") : RvL10n.L("3D一体巡航", "3D一體巡航", "Cabin Ready"))
                : RvL10n.L("3D一体房车", "3D一體房車", "3D Living Cabin");
            string modeStatus = (rv.IsRemoteAutopilotActive || rv.IsManualRcDrivingActive) ? rv.GetAutopilotStatusText() : parkLabel;

            GUI.Label(new Rect(teleCard.x + 8f, teleCard.y + 34f, teleCard.width - 16f, 22f),
                RvL10n.L(
                    $"方位：{relDir} {dist:F0}m  |  {engLabel}  |  油：{fuelPct:F0}%  |  耐久：{hullPct:F0}%",
                    $"方位：{relDir} {dist:F0}m  |  {engLabel}  |  油：{fuelPct:F0}%  |  耐久：{hullPct:F0}%",
                    $"{relDir} {dist:F0}m | {engLabel} | Fuel {fuelPct:F0}% | Hull {hullPct:F0}%"),
                engOn ? _stGood : _stSub);
            GUI.Label(new Rect(teleCard.x + 8f, teleCard.y + 59f, teleCard.width - 16f, 24f),
                RvL10n.L(
                    $"电：{rec.BatteryWh:F0}Wh | 水：{rec.CleanWaterLiters:F0}L | {modeStatus}",
                    $"電：{rec.BatteryWh:F0}Wh | 水：{rec.CleanWaterLiters:F0}L | {modeStatus}",
                    $"Bat: {rec.BatteryWh:F0}Wh | H2O: {rec.CleanWaterLiters:F0}L | {modeStatus}"), _stSub);

            // 2. Quick Remote Functions (Door, Slide-Out, Lights, Horn, Engine Ignition & Brightness Slider)
            Rect actCard = new Rect(win.x + 12f, win.y + 142f, w - 24f, 200f);
            DrawFilledRect(actCard, _stCard);
            float halfW = (actCard.width - 18f) * 0.5f;
            float col1 = actCard.x + 6f;
            float col2 = col1 + halfW + 6f;

            string doorText = rec.DoorOpen
                ? RvL10n.L("远程关闭 3D 舱门", "遠端關閉 3D 艙門", "Close 3D Cabin Door")
                : RvL10n.L("远程打开 3D 舱门", "遠端打開 3D 艙門", "Open 3D Cabin Door");
            if (GUI.Button(new Rect(col1, actCard.y + 6f, halfW, 26f), doorText, _stBtn))
            {
                ArmClickBlock(0.25f);
                rv.CabinCtrl?.ToggleDoor();
            }

            string deployText = rv.Kind == RvKind.HeavyExpandable
                ? (isExpanded ? RvL10n.L("收回 3D 液压拓展舱", "收回 3D 液壓拓展艙", "Retract 3D Slide-Outs") : RvL10n.L("展开 3D 液压拓展舱", "展開 3D 液壓拓展艙", "Extend 3D Slide-Outs"))
                : RvL10n.L("3D 一体车厢(免展开)", "3D 一體車廂(免展開)", "3D Cabin (Integrated)");
            if (GUI.Button(new Rect(col2, actCard.y + 6f, halfW, 26f), deployText, rv.Kind == RvKind.HeavyExpandable ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                if (rv.CabinCtrl != null && rv.CabinCtrl.ToggleSlideOut(out string msg))
                    RvManager.ShowToast(msg, true);
                else
                    RvManager.ShowToast(RvL10n.L("轻型一体房车已精装就绪，走近车门按 [F] 即可进 3D 车厢！", "輕型一體房車已精裝就緒，走近車門按 [F] 即可進 3D 車廂！", "Light RV cabin is integrated — press [F] at the door to enter!"), false);
            }

            bool headOn = rv.Vehicle.vehicleData != null && rv.Vehicle.vehicleData.isHeadLightOn;
            if (GUI.Button(new Rect(col1, actCard.y + 36f, halfW, 26f),
                headOn ? RvL10n.L("关闭车头大灯", "關閉車頭大燈", "Headlights OFF") : RvL10n.L("开启车头大灯", "開啟車頭大燈", "Headlights ON"),
                headOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                rv.ToggleRemoteHeadlights();
            }

            bool warnOn = rv.Vehicle.vehicleData != null && rv.Vehicle.vehicleData.isWarningLightOn;
            if (GUI.Button(new Rect(col2, actCard.y + 36f, halfW, 26f),
                warnOn ? RvL10n.L("关闭双闪警示灯", "關閉雙閃警示燈", "Hazards OFF") : RvL10n.L("开启双闪警示灯", "開啟雙閃警示燈", "Hazards ON"),
                warnOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                rv.ToggleRemoteWarningLights();
            }

            if (GUI.Button(new Rect(col1, actCard.y + 66f, halfW, 26f),
                rec.CabinLightsOn ? RvL10n.L("关闭车内暖光灯", "關閉車內暖光燈", "Cabin Light OFF") : RvL10n.L("开启车内暖光灯", "開啟車內暖光燈", "Cabin Light ON"), _stBtn))
            {
                ArmClickBlock(0.25f);
                if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
                    RvManager.ShowToast(deny, true);
                else
                    rv.CabinCtrl?.ToggleCabinLights();
            }

            if (GUI.Button(new Rect(col2, actCard.y + 66f, halfW, 26f), RvL10n.L("远程鸣笛引怪", "遠端鳴笛引怪", "Remote Horn Lure"), _stBtn))
            {
                ArmClickBlock(0.25f);
                rv.TriggerRemoteHorn();
            }

            string engBtnText = engOn
                ? RvL10n.L("引擎运转中 · 点此远程熄火", "引擎運轉中 · 點此遠端熄火", "Engine Running · Remote Stop")
                : RvL10n.L("引擎已熄火 · 点此远程点火", "引擎已熄火 · 點此遠端點火", "Engine OFF · Remote Start");
            if (GUI.Button(new Rect(col1, actCard.y + 96f, actCard.width - 12f, 26f), engBtnText, engOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                rv.ToggleRemoteEngine(out string engMsg);
                RvManager.ShowToast(engMsg, true);
            }

            DrawCabinLightBrightnessRow(col1, actCard.y + 128f, actCard.width - 12f, rv, "remote_cabin_bright", checkAccess: true);

            GUI.Label(new Rect(col1, actCard.y + 158f, actCard.width - 12f, 38f),
                RvL10n.L("真 3D 一体车厢：进舱后按 [B] 自由摆 3D 家具 · 巡航时按 [G] 离座住舱",
                         "真 3D 一體車廂：進艙後按 [B] 自由擺 3D 家具 · 巡航時按 [G] 離座住艙",
                         "True 3D Cabin: press [B] inside for 3D furniture · [G] during autopilot to roam cabin!"), _stSubWrap);

            // 3. Unmanned Autopilot Card
            Rect autoCard = new Rect(win.x + 12f, win.y + 348f, w - 24f, 98f);
            DrawFilledRect(autoCard, _stCard);
            GUI.Label(new Rect(autoCard.x + 8f, autoCard.y + 4f, autoCard.width - 16f, 20f),
                RvL10n.L("无人驾驶与自动寻路", "無人駕駛與自動尋路", "Unmanned Autopilot & Navigation"), _stBody);
            if (GUI.Button(new Rect(autoCard.x + 6f, autoCard.y + 26f, autoCard.width - 12f, 28f),
                RvL10n.L("一键召车到我身边（自动收车驶来）", "一鍵召車到我身邊（自動收車駛來）", "Summon RV to Me (Auto Pack & Drive)"), _stBtnPrimary))
            {
                ArmClickBlock(0.30f);
                RvManager.StopKeyboardRcCapture();
                float tooNear = rv.Kind == RvKind.HeavyExpandable ? 9.5f : 8.0f;
                if (dist <= tooNear)
                {
                    RvManager.ShowToast(RvL10n.L(
                        $"房车就在你身边附近（{dist:F0}m），如需微调请使用下方手动遥控挪车！",
                        $"房車就在你身邊附近（{dist:F0}m），如需微調請使用下方手動遙控挪車！",
                        $"RV is already right next to you ({dist:F0}m)! Use Manual RC below to nudge it."), true);
                }
                else
                {
                    Vector2 diff = rvPos - pPos;
                    Vector2 dir = diff.sqrMagnitude > 0.25f ? diff.normalized : Vector2.right;
                    float stopDist = rv.Kind == RvKind.HeavyExpandable ? 7.0f : 5.5f;
                    Vector2 summonGoal = pPos + dir * stopDist;
                    bool ok = rv.StartRemoteAutopilotTo(summonGoal, RvL10n.L("你身边", "你身邊", "Your Position"), out string msg);
                    if (ok && dist > 240f)
                    {
                        msg = RvL10n.L(
                            $"房车距离较远（{dist:F0}m），已发送寻路指令；若超出加载区块请先朝 {relDir} 方向走近些！",
                            $"房車距離較遠（{dist:F0}m），已發送尋路指令；若超出載入區塊請先朝 {relDir} 方向走近些！",
                            $"RV is far ({dist:F0}m); autopilot sent, walk {relDir} closer if outside loaded chunks!");
                    }
                    RvManager.ShowToast(msg, true);
                }
            }
            if (GUI.Button(new Rect(autoCard.x + 6f, autoCard.y + 58f, halfW, 28f), RvL10n.L("开往大地图标点", "開往大地圖標點", "Drive to Waypoint"), _stBtn))
            {
                ArmClickBlock(0.30f);
                RvManager.StopKeyboardRcCapture();
                if (PlayerWaypoint.TryGetLocal(out Vector2 wp, out _))
                {
                    rv.StartRemoteAutopilotTo(wp, RvL10n.L("大地图标点", "大地圖標點", "Map Waypoint"), out string msg);
                    RvManager.ShowToast(msg, true);
                }
                else
                {
                    RvManager.ShowToast(RvL10n.L("请先打开大地图 [M] 右键设置一个目标标点！", "請先打開大地圖 [M] 右鍵設定一個目標標點！", "Open Map [M] and right-click to set a waypoint first!"), true);
                }
            }
            if (GUI.Button(new Rect(autoCard.x + 12f + halfW, autoCard.y + 58f, halfW, 28f), RvL10n.L("紧急刹停", "緊急煞停", "Emergency Brake"), _stBtn))
            {
                ArmClickBlock(0.25f);
                if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
                {
                    RvManager.ShowToast(deny, true);
                }
                else
                {
                    RvManager.StopKeyboardRcCapture();
                    rv.StopAllRemoteDriving(true);
                    RvManager.ShowToast(RvL10n.L("房车已紧急刹停！", "房車已緊急煞停！", "RV emergency brake applied!"), true);
                }
            }

            // 4. Manual RC D-Pad Card (8-way hold buttons + Keyboard RC capture toggle)
            Rect rcCard = new Rect(win.x + 12f, win.y + 452f, w - 24f, 206f);
            DrawFilledRect(rcCard, _stCard);
            GUI.Label(new Rect(rcCard.x + 8f, rcCard.y + 4f, rcCard.width - 16f, 20f),
                RvL10n.L("手动遥控挪车（按住方向移动 / 键盘控车）", "手動遙控挪車（按住方向移動 / 鍵盤控車）", "Manual RC Driving (Hold / Keyboard)"), _stBody);

            float cellW = (rcCard.width - 20f) / 3f;
            float px0 = rcCard.x + 6f;
            float px1 = px0 + cellW + 4f;
            float px2 = px1 + cellW + 4f;
            float py0 = rcCard.y + 26f;
            float py1 = py0 + 36f;
            float py2 = py1 + 36f;

            bool hFwdL = DrawHoldButton(new Rect(px0, py0, cellW, 32f), "rc_fl", RvL10n.L("左前", "左前", "Fwd-L"));
            bool hFwd = DrawHoldButton(new Rect(px1, py0, cellW, 32f), "rc_f", RvL10n.L("前进", "前進", "Forward"));
            bool hFwdR = DrawHoldButton(new Rect(px2, py0, cellW, 32f), "rc_fr", RvL10n.L("右前", "右前", "Fwd-R"));
            bool hLeft = DrawHoldButton(new Rect(px0, py1, cellW, 32f), "rc_l", RvL10n.L("左转", "左轉", "Left"));
            bool hStop = GUI.Button(new Rect(px1, py1, cellW, 32f), RvL10n.L("刹停", "煞停", "Stop"), _stBtn);
            bool hRight = DrawHoldButton(new Rect(px2, py1, cellW, 32f), "rc_r", RvL10n.L("右转", "右轉", "Right"));
            bool hRevL = DrawHoldButton(new Rect(px0, py2, cellW, 32f), "rc_rl", RvL10n.L("左倒", "左倒", "Rev-L"));
            bool hRev = DrawHoldButton(new Rect(px1, py2, cellW, 32f), "rc_rev", RvL10n.L("倒车", "倒車", "Reverse"));
            bool hRevR = DrawHoldButton(new Rect(px2, py2, cellW, 32f), "rc_rr", RvL10n.L("右倒", "右倒", "Rev-R"));

            if (hStop)
            {
                ArmClickBlock(0.25f);
                RvManager.StopKeyboardRcCapture();
                rv.StopAllRemoteDriving(true);
            }

            float mThr = 0f, mSteer = 0f;
            bool anyHold = false;
            if (hFwdL) { mThr = 0.85f; mSteer = -1.0f; anyHold = true; }
            else if (hFwd) { mThr = 1.0f; mSteer = 0.0f; anyHold = true; }
            else if (hFwdR) { mThr = 0.85f; mSteer = 1.0f; anyHold = true; }
            else if (hLeft) { mThr = 0.55f; mSteer = -1.0f; anyHold = true; }
            else if (hRight) { mThr = 0.55f; mSteer = 1.0f; anyHold = true; }
            else if (hRevL) { mThr = -0.75f; mSteer = -1.0f; anyHold = true; }
            else if (hRev) { mThr = -0.85f; mSteer = 0.0f; anyHold = true; }
            else if (hRevR) { mThr = -0.75f; mSteer = 1.0f; anyHold = true; }

            if (anyHold)
            {
                if (!rv.IsManualRcDrivingActive)
                {
                    if (!rv.StartManualRc(out string errMsg))
                    {
                        _activeHoldTag = null;
                        RvManager.ShowToast(errMsg, true);
                    }
                }
                else if (!rv.IsEngineRunning())
                {
                    if (!rv.TryAutoRestartEngineDuringRc(out string errMsg))
                    {
                        _activeHoldTag = null;
                        RvManager.ShowToast(errMsg, true);
                    }
                }

                if (rv.IsManualRcDrivingActive)
                {
                    rv.SetManualRcInput(mThr, mSteer, false);
                }
                _hadMouseHoldLastFrame = true;
            }
            else if (_hadMouseHoldLastFrame)
            {
                _hadMouseHoldLastFrame = false;
                if (!RvManager.IsRcKeyboardCaptureActive && rv.IsManualRcDrivingActive)
                {
                    rv.SetManualRcInput(0f, 0f, true);
                }
            }

            bool kbdOn = RvManager.IsRcKeyboardCaptureActive && RvManager.RcKeyboardTarget == rv;
            string kbdText = kbdOn
                ? RvL10n.L("【键盘遥控已开启】WASD/方向键控车 · 点此关闭", "【鍵盤遙控已開啟】WASD/方向鍵控車 · 點此關閉", "[KBD RC ON] WASD/Arrows · Click to Exit")
                : RvL10n.L("开启键盘遥控模式 (WASD / 方向键控车)", "開啟鍵盤遙控模式 (WASD / 方向鍵控車)", "Enable Keyboard RC Mode (WASD / Arrows)");
            if (GUI.Button(new Rect(rcCard.x + 6f, rcCard.y + 136f, rcCard.width - 12f, 26f), kbdText, kbdOn ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                if (kbdOn)
                {
                    RvManager.StopKeyboardRcCapture();
                    RvManager.ShowToast(RvL10n.L("已关闭键盘遥控模式，恢复角色自由走动。", "已關閉鍵盤遙控模式，恢復角色自由走動。", "Keyboard RC stopped. Normal character movement restored."));
                }
                else if (rv.StartManualRc(out string m))
                {
                    RvManager.RcKeyboardTarget = rv;
                    RvManager.IsRcKeyboardCaptureActive = true;
                    RvManager.ShowToast(RvL10n.L(
                        "已开启键盘遥控！按 [W/S/A/D] 或方向键直接遥控房车，再按 [空格] 刹车。",
                        "已開啟鍵盤遙控！按 [W/S/A/D] 或方向鍵直接遙控房車，再按 [空格] 煞車。",
                        "Keyboard RC ON! Drive RV with [WASD]/Arrows, [Space] to brake."), true);
                }
                else
                {
                    RvManager.ShowToast(m, true);
                }
            }

            if (dist <= 9.0f)
            {
                float bw = (rcCard.width - 16f) * 0.5f;
                if (GUI.Button(new Rect(rcCard.x + 6f, rcCard.y + 167f, bw, 28f),
                    RvL10n.L("打开改装与水电台", "打開改裝與水電台", "Upgrades & Utility"), _stBtn))
                {
                    ArmClickBlock(0.25f);
                    OpenUpgradePanel(rv, 0);
                }
                if (GUI.Button(new Rect(rcCard.x + 10f + bw, rcCard.y + 167f, bw, 28f),
                    RvL10n.L("爱车改名与 DIY 涂装", "愛車改名與 DIY 塗裝", "Rename & DIY Paint"), _stBtnPrimary))
                {
                    ArmClickBlock(0.25f);
                    OpenUpgradePanel(rv, 1);
                }
            }
            else
            {
                GUI.Label(new Rect(rcCard.x + 8f, rcCard.y + 166f, rcCard.width - 16f, 34f),
                    RvL10n.L(
                        "提示：车体改装与补领遥控器请操作车内北墙中控终端",
                        "提示：車體改裝與補領遙控器請操作車內北牆中控終端",
                        "Tip: Use the cabin north-wall terminal for upgrades & spare remotes"), _stSubWrap);
            }

            // 5. Mini Car-Audio Control Strip at Bottom of Remote
            Rect musicStrip = new Rect(win.x + 12f, rcCard.yMax + 6f, w - 24f, 36f);
            DrawFilledRect(musicStrip, _stCard);
            var musCh = RvMusicSystem.GetChannel(rv.Uid, createIfMissing: false);
            bool musPlaying = musCh != null && musCh.State == RvPlayState.Playing;
            string musLbl = (musCh != null && musCh.CurrentTrack != null && musCh.State != RvPlayState.Stopped)
                ? $"♪ {musCh.CurrentTrack.Title}"
                : RvL10n.L("♪ 车载音响待机", "♪ 車載音響待機", "♪ Audio Standby");
            int maxLblChars = RvL10n.IsEn ? 18 : 13;
            if (musLbl.Length > maxLblChars) musLbl = musLbl.Substring(0, maxLblChars - 1) + "…";
            GUI.Label(new Rect(musicStrip.x + 8f, musicStrip.y + 7f, 156f, 22f), musLbl, musPlaying ? _stGood : _stSub);

            if (GUI.Button(new Rect(musicStrip.x + 168f, musicStrip.y + 6f, 52f, 24f),
                musPlaying ? RvL10n.L("暂停", "暫停", "Pause") : RvL10n.L("播放", "播放", "Play"),
                musPlaying ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                RvMusicSystem.TogglePlayPause(rv, broadcast: true);
            }
            if (GUI.Button(new Rect(musicStrip.x + 224f, musicStrip.y + 6f, 48f, 24f), RvL10n.L("下首", "下首", "Next"), _stBtn))
            {
                ArmClickBlock(0.25f);
                RvMusicSystem.NextTrack(rv, broadcast: true);
            }
            if (GUI.Button(new Rect(musicStrip.x + 276f, musicStrip.y + 6f, musicStrip.width - 282f, 24f), RvL10n.L("音乐厅", "音樂廳", "Music"), _stBtnPrimary))
            {
                ArmClickBlock(0.25f);
                OpenMusicPanel(rv);
            }
        }

        private static void DrawStandaloneMusicModal(RvVehicleAttachment rv)
        {
            float w = 640f, h = 610f;
            Rect win = new Rect((UiScreenW - w) * 0.5f, (UiScreenH - h) * 0.5f, w, h);
            _frameRects.Add(win);

            DrawWindowFrame(win, RvL10n.L(
                $"{rv.GetShortDisplayTitle()} · 车载音乐厅 (网易云 / 本地)",
                $"{rv.GetShortDisplayTitle()} · 車載音樂廳 (網易雲 / 本地)",
                $"{rv.GetShortDisplayTitle()} · Car Music Hall (NetEase / Local)"), out Rect closeBtn);
            if (GUI.Button(closeBtn, "X", _stBtn))
            {
                CloseAllModals();
                return;
            }

            Rect content = new Rect(win.x + 12f, win.y + 44f, win.width - 24f, win.height - 56f);
            DrawFilledRect(content, _stCard);
            RvMusicUI.DrawMusicHallContent(content, rv, isStandaloneModal: true);
        }

        private static void DrawUpgradeDashboard(RvVehicleAttachment rv, HumanCharacterController player)
        {
            float w = Mathf.Min(UiScreenW - 24f, 1020f);
            float h = Mathf.Min(UiScreenH - 24f, 756f);
            Rect win = new Rect((UiScreenW - w) * 0.5f, (UiScreenH - h) * 0.5f, w, h);
            _frameRects.Add(win);

            DrawWindowFrame(win, RvL10n.L(
                $"{rv.GetDisplayTitle()} · 车载中控终端",
                $"{rv.GetDisplayTitle()} · 車載中控終端",
                $"{rv.GetDisplayTitle()} · Cabin Terminal"), out Rect closeBtn);
            if (GUI.Button(closeBtn, "X", _stBtn))
            {
                CloseAllModals();
                return;
            }

            // Top Tab Bar: Upgrades / Rename & Paint / Music Hall / Security & Lock (152+6+152+6+144+6+94 = 560px)
            var rec = rv.Record;
            float tabY = win.y + 42f;
            float tx = win.x + 14f;
            if (GUI.Button(new Rect(tx, tabY, 152f, 28f), RvL10n.L("车体改装与外挂套件", "車體改裝與外掛套件", "Upgrades & Kits"), _dashboardTab == 0 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                _dashboardTab = 0;
            }
            tx += 158f;
            if (GUI.Button(new Rect(tx, tabY, 152f, 28f), RvL10n.L("爱车改名与涂装工坊", "愛車改名與塗裝工坊", "Rename & Paint"), _dashboardTab == 1 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                _dashboardTab = 1;
            }
            tx += 158f;
            if (GUI.Button(new Rect(tx, tabY, 144f, 28f), RvL10n.L("车载音乐厅(网易云)", "車載音樂廳(網易雲)", "Car Music Hall"), _dashboardTab == 2 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                _dashboardTab = 2;
            }
            tx += 150f;
            string secTabLabel = rec != null && rec.IsSecurityLocked
                ? RvL10n.L("门禁锁 [已锁]", "門禁鎖 [已鎖]", "Lock [ON]")
                : RvL10n.L("门禁锁", "門禁鎖", "Access Lock");
            if (GUI.Button(new Rect(tx, tabY, 94f, 28f), secTabLabel, _dashboardTab == 3 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                _dashboardTab = 3;
            }

            var cd = player.characterData;

            // Left Column (adaptive width: 548..628px)
            float leftW = Mathf.Clamp(Mathf.Floor(w * 0.615f), 548f, 628f);
            Rect left = new Rect(win.x + 14f, win.y + 74f, leftW, win.height - 88f);
            DrawFilledRect(left, _stCard);

            if (_dashboardTab == 0)
            {
                var counts = RvCatalogAndAssets.CountPlayerMaterials(cd, rv.Vehicle?.vehicleData);
                _visibleUpgradesCache.Clear();
                bool aeInstalled = RvAeTerminalBridge.IsAeTerminalModInstalled();
                for (int i = 0; i < RvCatalogAndAssets.Upgrades.Length; i++)
                {
                    var d = RvCatalogAndAssets.Upgrades[i];
                    if (d.Slot == RvUpgradeSlot.SmartTerminal && !aeInstalled)
                        continue;
                    _visibleUpgradesCache.Add(d);
                }

                int maxRows = Mathf.Max(4, Mathf.FloorToInt((left.height - 30f) / 59f));
                int maxStart = Mathf.Max(0, _visibleUpgradesCache.Count - maxRows);
                _upgradeScrollOffset = Mathf.Clamp(_upgradeScrollOffset, 0, maxStart);

                if (maxStart > 0 && Event.current != null && Event.current.type == EventType.ScrollWheel && left.Contains(Event.current.mousePosition))
                {
                    int delta = Event.current.delta.y > 0f ? 1 : (Event.current.delta.y < 0f ? -1 : 0);
                    if (delta != 0)
                    {
                        _upgradeScrollOffset = Mathf.Clamp(_upgradeScrollOffset + delta, 0, maxStart);
                        Event.current.Use();
                    }
                }

                float hdrW = Mathf.Max(220f, left.width - (maxStart > 0 ? 74f : 20f));
                GUI.Label(new Rect(left.x + 10f, left.y + 4f, hdrW, 24f),
                    RvL10n.L(
                        "外挂改装套件（实时显隐于车身与车顶 · 材料从背包或货舱扣除）",
                        "外掛改裝套件（即時顯隱於車身與車頂 · 材料從背包或貨艙扣除）",
                        "Exterior Upgrades (Live 3D/Cabin Visuals · Uses Pack or Trunk)"), _stSub);

                if (maxStart > 0)
                {
                    if (GUI.Button(new Rect(left.xMax - 54f, left.y + 4f, 22f, 18f), "▲", _stBtn) && _upgradeScrollOffset > 0)
                    {
                        ArmClickBlock(0.20f);
                        _upgradeScrollOffset--;
                    }
                    if (GUI.Button(new Rect(left.xMax - 29f, left.y + 4f, 22f, 18f), "▼", _stBtn) && _upgradeScrollOffset < maxStart)
                    {
                        ArmClickBlock(0.20f);
                        _upgradeScrollOffset++;
                    }
                }

                float rowY = left.y + 26f;
                int endIdx = Mathf.Min(_visibleUpgradesCache.Count, _upgradeScrollOffset + maxRows);
                for (int i = _upgradeScrollOffset; i < endIdx; i++)
                {
                    var def = _visibleUpgradesCache[i];
                    bool installed = rec.GetUpgrade(def.Slot);
                    Rect rr = new Rect(left.x + 8f, rowY, left.width - 16f, 56f);
                    DrawFilledRect(rr, _stPanel);

                    bool hasDualBtn = installed && (def.Slot == RvUpgradeSlot.ArcFurnace || def.Slot == RvUpgradeSlot.SmartTerminal);
                    float textW = Mathf.Max(220f, rr.width - (hasDualBtn ? 158f : 128f));

                    string stBadge = installed ? RvL10n.L("已安装", "已安裝", "Installed") : RvL10n.L("未安装", "未安裝", "Missing");
                    GUI.Label(new Rect(rr.x + 8f, rr.y + 1f, textW, 19f),
                        $"{def.GetName()}  [{stBadge}]", installed ? _stGood : _stBodySingle);
                    GUI.Label(new Rect(rr.x + 8f, rr.y + 19f, textW, 18f), def.GetEffect(), _stSub);

                    var ings = RvCatalogAndAssets.ResolveIngredients(def.Recipe);
                    if (!(installed && (def.Slot == RvUpgradeSlot.SmartTerminal || def.Slot == RvUpgradeSlot.ArcFurnace)))
                    {
                        float slotW = textW / Mathf.Max(1, ings.Count);
                        bool compactIng = ings.Count >= 4;
                        for (int k = 0; k < ings.Count; k++)
                        {
                            counts.TryGetValue(ings[k].ItemId, out int have);
                            GUIStyle ist = compactIng
                                ? (installed ? _stSubCompact : (have >= ings[k].RequiredCount ? _stGoodCompact : _stBadCompact))
                                : (installed ? _stSub : (have >= ings[k].RequiredCount ? _stGood : _stBad));
                            GUI.Label(new Rect(rr.x + 8f + k * slotW, rr.y + 37f, slotW - 4f, 18f),
                                $"{ings[k].Name} {have}/{ings[k].RequiredCount}", ist);
                        }
                    }
                    bool canAfford = RvCatalogAndAssets.HasAllIngredients(ings, counts);

                    Rect actBtn = new Rect(rr.xMax - 114f, rr.y + 13f, 108f, 30f);
                    if (!installed)
                    {
                        if (GUI.Button(actBtn, RvL10n.L("安装", "安裝", "Install"), canAfford ? _stBtnPrimary : _stBtn))
                        {
                            ArmClickBlock(0.30f);
                            if (!canAfford)
                            {
                                RvManager.ShowToast(RvL10n.L("材料不足，无法安装该改装件！", "材料不足，無法安裝該改裝件！", "Not enough materials to install this upgrade!"), true);
                            }
                            else if (RvCatalogAndAssets.ConsumeIngredients(cd, rv.Vehicle?.vehicleData, ings))
                            {
                                rec.SetUpgrade(def.Slot, true);
                                if (def.Slot == RvUpgradeSlot.Bullbar || def.Slot == RvUpgradeSlot.FrontSpikes)
                                    rv.ResetPlowDurabilityOnInstall();
                                rv.SyncUpgradesAndVisuals();
                                rv.CabinCtrl?.BroadcastCabinState(player);
                                if (def.Slot == RvUpgradeSlot.SmartTerminal) RvAeTerminalBridge.InvalidateQueryCache();
                                RvManager.ShowToast(RvL10n.L($"成功加装：{def.GetName()}！", $"成功加裝：{def.GetName()}！", $"Installed: {def.GetName()}!"), true);
                            }
                        }
                    }
                    else if (def.Slot == RvUpgradeSlot.ArcFurnace)
                    {
                        int tier = Mathf.Clamp(rec.ArcFurnaceTier, 0, 3);
                        int lv = tier + 1;
                        float spd = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(tier);
                        float watts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(tier);
                        bool canUpg = tier < 3;

                        if (canUpg)
                        {
                            int nextTier = tier + 1;
                            int nextLv = nextTier + 1;
                            var nextSpecs = RvCatalogAndAssets.GetArcFurnaceTierUpgradeSpecs(nextTier);
                            var nextIngs = RvCatalogAndAssets.ResolveIngredients(nextSpecs);
                            bool freeBuild = Rv3DFurnitureManager.IsDevFreeBuildEnabled();
                            bool canAffordNext = freeBuild || RvCatalogAndAssets.HasAllIngredients(nextIngs, counts);

                            Rect openFurnBtn = new Rect(rr.xMax - 196f, rr.y + 13f, 70f, 30f);
                            Rect upgFurnBtn = new Rect(rr.xMax - 122f, rr.y + 13f, 68f, 30f);
                            Rect remFurnBtn = new Rect(rr.xMax - 50f, rr.y + 13f, 46f, 30f);
                            float arcTextW = Mathf.Max(180f, rr.width - 208f);

                            if (GUI.Button(openFurnBtn, RvL10n.L($"开炉 Lv.{lv}", $"開爐 Lv.{lv}", $"Open Lv.{lv}"), _stBtnPrimary))
                            {
                                ArmClickBlock(0.30f);
                                CloseAllModals();
                                rv.OpenArcFurnacePanel();
                                return;
                            }
                            if (GUI.Button(upgFurnBtn, RvL10n.L($"升 Lv.{nextLv}", $"升 Lv.{nextLv}", $"Lv.{nextLv}"), canAffordNext ? _stBtnPrimary : _stBtn))
                            {
                                ArmClickBlock(0.30f);
                                rv.TryUpgradeArcFurnaceTier(player, out string upgMsg);
                                RvManager.ShowToast(upgMsg, canAffordNext);
                            }

                            var sbCost = new System.Text.StringBuilder(72);
                            for (int k = 0; k < nextIngs.Count; k++)
                            {
                                if (k > 0) sbCost.Append(" · ");
                                counts.TryGetValue(nextIngs[k].ItemId, out int have);
                                sbCost.Append(nextIngs[k].Name).Append(" ").Append(have).Append("/").Append(nextIngs[k].RequiredCount);
                            }
                            GUI.Label(new Rect(rr.x + 8f, rr.y + 37f, arcTextW, 18f),
                                RvL10n.L($"升 Lv.{nextLv} 需：{sbCost}", $"升 Lv.{nextLv} 需：{sbCost}", $"Lv.{nextLv} Cost: {sbCost}"),
                                canAffordNext ? _stGood : _stSub);

                            if (GUI.Button(remFurnBtn, RvL10n.L("拆下", "拆下", "Rem"), _stBtn))
                            {
                                ArmClickBlock(0.30f);
                                if (rv.HasArcFurnaceStoredItems())
                                {
                                    RvManager.ShowToast(RvL10n.L(
                                        "电弧熔炉进料或成品仓内仍有物品！请先点【开炉】取出后再拆下。",
                                        "電弧熔爐進料或成品倉內仍有物品！請先點【開爐】取出後再拆下。",
                                        "Arc Furnace input/output bays are not empty! Empty them before removing."), true);
                                }
                                else
                                {
                                    rec.SetUpgrade(def.Slot, false);
                                    RvCatalogAndAssets.RefundHalfIngredients(cd, player.transform.position, ings);
                                    rv.SyncUpgradesAndVisuals();
                                    rv.CabinCtrl?.BroadcastCabinState(player);
                                    RvManager.ShowToast(RvL10n.L(
                                        $"已拆下 {def.GetName()} 并返还一半材料。",
                                        $"已拆下 {def.GetName()} 並返還一半材料。",
                                        $"Removed {def.GetName()} (50% materials refunded)."), true);
                                }
                            }
                        }
                        else
                        {
                            Rect openFurnBtn = new Rect(rr.xMax - 144f, rr.y + 13f, 88f, 30f);
                            Rect remFurnBtn = new Rect(rr.xMax - 52f, rr.y + 13f, 48f, 30f);
                            if (GUI.Button(openFurnBtn, RvL10n.L($"开炉 Lv.{lv}", $"開爐 Lv.{lv}", $"Open Lv.{lv}"), _stBtnPrimary))
                            {
                                ArmClickBlock(0.30f);
                                CloseAllModals();
                                rv.OpenArcFurnacePanel();
                                return;
                            }
                            GUI.Label(new Rect(rr.x + 8f, rr.y + 37f, textW, 18f),
                                RvL10n.L($"已满级 Lv.{lv} ({spd:0.#}x 炼速 · {watts:0}W)", $"已滿級 Lv.{lv} ({spd:0.#}x 煉速 · {watts:0}W)", $"Max Tier Lv.{lv} ({spd:0.#}x · {watts:0}W)"),
                                _stGood);
                            if (GUI.Button(remFurnBtn, RvL10n.L("拆下", "拆下", "Rem"), _stBtn))
                            {
                                ArmClickBlock(0.30f);
                                if (rv.HasArcFurnaceStoredItems())
                                {
                                    RvManager.ShowToast(RvL10n.L(
                                        "电弧熔炉进料或成品仓内仍有物品！请先点【开炉】取出后再拆下。",
                                        "電弧熔爐進料或成品倉內仍有物品！請先點【開爐】取出後再拆下。",
                                        "Arc Furnace input/output bays are not empty! Empty them before removing."), true);
                                }
                                else
                                {
                                    rec.SetUpgrade(def.Slot, false);
                                    RvCatalogAndAssets.RefundHalfIngredients(cd, player.transform.position, ings);
                                    rv.SyncUpgradesAndVisuals();
                                    rv.CabinCtrl?.BroadcastCabinState(player);
                                    RvManager.ShowToast(RvL10n.L(
                                        $"已拆下 {def.GetName()} 并返还一半材料。",
                                        $"已拆下 {def.GetName()} 並返還一半材料。",
                                        $"Removed {def.GetName()} (50% materials refunded)."), true);
                                }
                            }
                        }
                    }
                    else if (def.Slot == RvUpgradeSlot.SmartTerminal)
                    {
                        bool linkOk = RvAeTerminalBridge.QueryBaseNetworkStatus(rv, out bool inNet, out string netLbl);
                        Rect openTermBtn = new Rect(rr.xMax - 144f, rr.y + 13f, 88f, 30f);
                        Rect remTermBtn = new Rect(rr.xMax - 52f, rr.y + 13f, 48f, 30f);
                        if (GUI.Button(openTermBtn, RvL10n.L("打开终端", "打開終端", "Open Hub"), _stBtnPrimary))
                        {
                            ArmClickBlock(0.30f);
                            CloseAllModals();
                            RvAeTerminalBridge.TryOpenSmartTerminalWithToast(rv);
                            return;
                        }
                        string subTxt = linkOk && !string.IsNullOrEmpty(netLbl)
                            ? netLbl
                            : RvL10n.L("离线车载局域网 · 车内按 [Y] 呼出", "離線車載區域網路 · 車內按 [Y] 呼出", "Vehicle LAN · Press [Y] inside");
                        GUI.Label(new Rect(rr.x + 8f, rr.y + 37f, textW, 18f), subTxt, inNet ? _stGood : _stSub);
                        if (GUI.Button(remTermBtn, RvL10n.L("拆下", "拆下", "Rem"), _stBtn))
                        {
                            ArmClickBlock(0.30f);
                            rec.SetUpgrade(def.Slot, false);
                            RvCatalogAndAssets.RefundHalfIngredients(cd, player.transform.position, ings);
                            rv.SyncUpgradesAndVisuals();
                            rv.CabinCtrl?.BroadcastCabinState(player);
                            RvAeTerminalBridge.InvalidateQueryCache();
                            RvManager.ShowToast(RvL10n.L(
                                $"已拆下 {def.GetName()} 并返还一半材料。",
                                $"已拆下 {def.GetName()} 並返還一半材料。",
                                $"Removed {def.GetName()} (50% materials refunded)."), true);
                        }
                    }
                    else
                    {
                        if (GUI.Button(actBtn, RvL10n.L("拆下退半料", "拆下退半料", "Remove -50%"), _stBtn))
                        {
                            ArmClickBlock(0.30f);
                            rec.SetUpgrade(def.Slot, false);
                            RvCatalogAndAssets.RefundHalfIngredients(cd, player.transform.position, ings);
                            rv.SyncUpgradesAndVisuals();
                            rv.CabinCtrl?.BroadcastCabinState(player);
                            RvManager.ShowToast(RvL10n.L(
                                $"已拆下 {def.GetName()} 并返还一半材料。",
                                $"已拆下 {def.GetName()} 並返還一半材料。",
                                $"Removed {def.GetName()} (50% materials refunded)."), true);
                        }
                    }

                    rowY += 59f;
                }
            }
            else if (_dashboardTab == 1)
            {
                DrawRenameAndPaintTab(left, rv);
            }
            else if (_dashboardTab == 2)
            {
                RvMusicUI.DrawMusicHallContent(left, rv, isStandaloneModal: false);
            }
            else
            {
                DrawSecurityAndLockTab(left, rv);
            }

            // Right Column: Water, Power, Paint Status, Cabin Actions & Remote Claim
            Rect right = new Rect(left.xMax + 12f, win.y + 74f, win.xMax - left.xMax - 26f, win.height - 88f);
            DrawFilledRect(right, _stCard);
            float rw = right.width - 24f;
            bool aeReady = RvAeTerminalBridge.IsAeTerminalModInstalled();

            float totalRightH = 416f
                + (rv.HasAnyFrontPlow() ? 60f : 0f)
                + (rv.Kind == RvKind.HeavyExpandable ? 26f : 0f)
                + ((rv.CabinCtrl != null && rv.CabinCtrl.IsLocalInsideCabin) ? 26f : 0f)
                + (rec.HasRoofTurret ? 45f : 0f)
                + (rec.HasArcFurnace ? 45f : 0f)
                + ((rec.HasSmartTerminal && aeReady) ? 45f : 0f)
                + (rv.CabinCtrl != null ? 26f : 0f);
            bool needsRightScroll = totalRightH > right.height - 6f;

            if (!needsRightScroll)
            {
                _rightScrollY = 0f;
                if (DrawDashboardRightContent(rv, rec, player, drawHeader: true, rx: right.x + 12f, ry: right.y + 8f, rw: rw, minBottomY: right.yMax - 6f))
                    return;
            }
            else
            {
                GUI.Label(new Rect(right.x + 12f, right.y + 6f, Mathf.Max(120f, rw - 54f), 20f),
                    RvL10n.L("车载能源与净水中心", "車載能源與淨水中心", "RV Power & Water Hub"), _stTitle);
                Rect scrollClip = new Rect(right.x, right.y + 28f, right.width, Mathf.Max(60f, right.height - 34f));
                float scrollContentH = Mathf.Max(scrollClip.height, totalRightH - 30f);
                float maxScrollY = Mathf.Max(0f, scrollContentH - scrollClip.height);
                _rightScrollY = Mathf.Clamp(_rightScrollY, 0f, maxScrollY);

                if (GUI.Button(new Rect(right.xMax - 54f, right.y + 6f, 22f, 18f), "▲", _stBtn) && _rightScrollY > 0f)
                {
                    ArmClickBlock(0.20f);
                    _rightScrollY = Mathf.Max(0f, _rightScrollY - 40f);
                }
                if (GUI.Button(new Rect(right.xMax - 29f, right.y + 6f, 22f, 18f), "▼", _stBtn) && _rightScrollY < maxScrollY)
                {
                    ArmClickBlock(0.20f);
                    _rightScrollY = Mathf.Min(maxScrollY, _rightScrollY + 40f);
                }
                if (Event.current != null && Event.current.type == EventType.ScrollWheel && scrollClip.Contains(Event.current.mousePosition))
                {
                    float delta = Event.current.delta.y > 0f ? 34f : (Event.current.delta.y < 0f ? -34f : 0f);
                    if (Mathf.Abs(delta) > 0.1f)
                    {
                        _rightScrollY = Mathf.Clamp(_rightScrollY + delta, 0f, maxScrollY);
                        Event.current.Use();
                    }
                }

                GUI.BeginGroup(scrollClip);
                try
                {
                    float startY = 2f - _rightScrollY;
                    if (DrawDashboardRightContent(rv, rec, player, drawHeader: false, rx: 12f, ry: startY, rw: rw, minBottomY: startY + scrollContentH))
                        return;
                }
                finally
                {
                    GUI.EndGroup();
                }
            }
        }

        private static bool DrawDashboardRightContent(
            RvVehicleAttachment rv,
            RvPersistentRecord rec,
            HumanCharacterController player,
            bool drawHeader,
            float rx,
            float ry,
            float rw,
            float minBottomY)
        {
            float effMaxBatt = rv.EffectiveMaxBatteryWh;
            if (drawHeader)
            {
                GUI.Label(new Rect(rx, ry, rw, 20f), RvL10n.L("车载能源与净水中心", "車載能源與淨水中心", "RV Power & Water Hub"), _stTitle); ry += 22f;
            }
            float arcW = rv.GetArcFurnaceDrainWatts();
            float totalGenW = rv.TotalGenerationWatts;
            string genSrcCn = rv.IsBaseGridCharging
                ? $"市电+{rv.CurrentGridChargeWatts:F0}W{(rv.CurrentSolarWatts > 1f ? $"/日+{rv.CurrentSolarWatts:F0}W" : "")}"
                : (rv.IsEmergencyFuelGenActive
                    ? $"油电+{rv.CurrentFuelGenWatts:F0}W{(rv.CurrentSolarWatts > 1f ? $"/日+{rv.CurrentSolarWatts:F0}W" : "")}"
                    : $"发电+{rv.CurrentSolarWatts:F0}W");
            string genSrcTw = rv.IsBaseGridCharging
                ? $"市電+{rv.CurrentGridChargeWatts:F0}W{(rv.CurrentSolarWatts > 1f ? $"/日+{rv.CurrentSolarWatts:F0}W" : "")}"
                : (rv.IsEmergencyFuelGenActive
                    ? $"油電+{rv.CurrentFuelGenWatts:F0}W{(rv.CurrentSolarWatts > 1f ? $"/日+{rv.CurrentSolarWatts:F0}W" : "")}"
                    : $"發電+{rv.CurrentSolarWatts:F0}W");
            string genSrcEn = rv.IsBaseGridCharging
                ? $"Grid+{rv.CurrentGridChargeWatts:F0}W"
                : (rv.IsEmergencyFuelGenActive
                    ? $"Fuel+{rv.CurrentFuelGenWatts:F0}W"
                    : $"Gen+{rv.CurrentSolarWatts:F0}W");

            string powerSummaryLine = (rv.IsExternalPowerActiveNow() && rv.ExternalExportBatteryDrainWatts > 0.1f)
                ? RvL10n.L(
                    $"{genSrcCn} | 外放-{rv.ExternalExportBatteryDrainWatts:F0}W{(arcW > 0.1f ? $" | 炉-{arcW:F0}W" : "")}",
                    $"{genSrcTw} | 外放-{rv.ExternalExportBatteryDrainWatts:F0}W{(arcW > 0.1f ? $" | 爐-{arcW:F0}W" : "")}",
                    $"{genSrcEn} | V2L-{rv.ExternalExportBatteryDrainWatts:F0}W{(arcW > 0.1f ? $" | Arc-{arcW:F0}W" : "")}")
                : (arcW > 0.1f || rv.IsBaseGridCharging || rv.IsEmergencyFuelGenActive
                    ? RvL10n.L(
                        $"{genSrcCn}{(arcW > 0.1f ? $" | 电弧炉 -{arcW:F0}W" : $" (合计 +{totalGenW:F0}W)")}",
                        $"{genSrcTw}{(arcW > 0.1f ? $" | 電弧爐 -{arcW:F0}W" : $" (合計 +{totalGenW:F0}W)")}",
                        $"{genSrcEn}{(arcW > 0.1f ? $" | Arc -{arcW:F0}W" : $" (Total +{totalGenW:F0}W)")}")
                    : RvL10n.L(
                        $"太阳能与引擎发电：+{rv.CurrentSolarWatts:F1} W",
                        $"太陽能與引擎發電：+{rv.CurrentSolarWatts:F1} W",
                        $"Solar & Engine Charge: +{rv.CurrentSolarWatts:F1} W"));
            GUI.Label(new Rect(rx, ry, rw, 19f), powerSummaryLine, _stBodySingle); ry += 20f;
            GUI.Label(new Rect(rx, ry, rw, 18f), RvL10n.L(
                $"蓄电池电量：{rec.BatteryWh:F0} / {effMaxBatt:F0} Wh",
                $"蓄電池電量：{rec.BatteryWh:F0} / {effMaxBatt:F0} Wh",
                $"Battery Storage: {rec.BatteryWh:F0} / {effMaxBatt:F0} Wh"), _stSub); ry += 19f;
            DrawProgressBar(new Rect(rx, ry, rw, 13f), effMaxBatt > 1f ? rec.BatteryWh / effMaxBatt : 0f, _stBarAmber); ry += 17f;

            // 驻车基地市电快充 & 野外应急油电双开关
            float halfPw = (rw - 6f) * 0.5f;
            string gridBtnTxt = !rec.GridChargeEnabled
                ? RvL10n.L("基地市电快充：已关", "基地市電快充：已關", "Base Grid: OFF")
                : (rv.IsBaseGridCharging
                    ? RvL10n.L($"市电快充中 +{rv.CurrentGridChargeWatts:F0}W", $"市電快充中 +{rv.CurrentGridChargeWatts:F0}W", $"Grid +{rv.CurrentGridChargeWatts:F0}W")
                    : RvL10n.L("市电快充：待机(未进网)", "市電快充：待機(未進網)", "Grid Charge: Ready"));
            if (GUI.Button(new Rect(rx, ry, halfPw, 24f), gridBtnTxt, rv.IsBaseGridCharging ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                rv.ToggleGridCharge(out string gmsg);
                RvManager.ShowToast(gmsg, true);
            }
            string fuelGenTxt = !rec.EmergencyFuelGenOn
                ? RvL10n.L("野外应急油电：已关", "野外應急油電：已關", "Fuel Gen: OFF")
                : (rv.IsEmergencyFuelGenActive
                    ? RvL10n.L($"油电发电中 +{rv.CurrentFuelGenWatts:F0}W", $"油電發電中 +{rv.CurrentFuelGenWatts:F0}W", $"FuelGen +{rv.CurrentFuelGenWatts:F0}W")
                    : RvL10n.L("油电：满电/市电休眠", "油電：滿電/市電休眠", "Fuel Gen: Standby"));
            if (GUI.Button(new Rect(rx + halfPw + 6f, ry, halfPw, 24f), fuelGenTxt, rv.IsEmergencyFuelGenActive ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                rv.ToggleEmergencyFuelGen(out string fmsg);
                RvManager.ShowToast(fmsg, true);
            }
            ry += 28f;

            float extRad = rv.GetExternalPowerRadius();
            float extMaxW = rv.GetExternalPowerMaxRatedWatts();
            bool extOn = rec.ExternalPowerExportOn;
            bool extActive = rv.IsExternalPowerActiveNow();
            string extBtnLabel;
            if (!extOn)
            {
                extBtnLabel = RvL10n.L("驻车对外供电 (V2L)：已关闭（点此开启）", "駐車對外供電 (V2L)：已關閉（點此開啟）", "Parked V2L Power: OFF (Enable)");
            }
            else if (extActive)
            {
                extBtnLabel = RvL10n.L(
                    $"驻车对外供电：供电中（{rv.ExternalExportDeviceCount}台 · {rv.ExternalExportRatedWatts:F0}W/{extMaxW:F0}W）",
                    $"駐車對外供電：供電中（{rv.ExternalExportDeviceCount}台 · {rv.ExternalExportRatedWatts:F0}W/{extMaxW:F0}W）",
                    $"Parked V2L: ON ({rv.ExternalExportDeviceCount} dev · {rv.ExternalExportRatedWatts:F0}/{extMaxW:F0}W)");
            }
            else
            {
                extBtnLabel = RvL10n.L("驻车对外供电：电量不足暂停（点此关闭）", "駐車對外供電：電量不足暫停（點此關閉）", "Parked V2L: Low Battery Paused (OFF)");
            }
            if (GUI.Button(new Rect(rx, ry, rw, 24f), extBtnLabel, extActive ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                rv.ToggleExternalPowerExport(out string extMsg);
                RvManager.ShowToast(extMsg, true);
            }
            ry += 26f;
            string extHint = extOn
                ? RvL10n.L(
                    $"免拉线覆盖 {extRad:F0}m 内周边/室内电器 · 挪车自动断开",
                    $"免拉線覆蓋 {extRad:F0}m 內周邊/室內電器 · 挪車自動斷開",
                    $"Wireless {extRad:F0}m nearby/indoor power · Auto-OFF on move")
                : RvL10n.L(
                    $"停稳可为 {extRad:F0}m 内周边/室内电器供电（上限 {extMaxW:F0}W）",
                    $"停穩可為 {extRad:F0}m 內周邊/室內電器供電（上限 {extMaxW:F0}W）",
                    $"Park steady to power {extRad:F0}m indoor/nearby gear (Max {extMaxW:F0}W)");
            GUI.Label(new Rect(rx, ry, rw, 17f), extHint, extActive ? _stGood : _stSub); ry += 19f;

            GUI.Label(new Rect(rx, ry, rw, 18f), RvL10n.L(
                $"过滤洁净水：{rec.CleanWaterLiters:F1} / {rec.MaxWaterLiters:F0} L",
                $"過濾潔淨水：{rec.CleanWaterLiters:F1} / {rec.MaxWaterLiters:F0} L",
                $"Clean Water: {rec.CleanWaterLiters:F1} / {rec.MaxWaterLiters:F0} L"), _stSub); ry += 19f;
            DrawProgressBar(new Rect(rx, ry, rw, 13f), rec.MaxWaterLiters > 1f ? rec.CleanWaterLiters / rec.MaxWaterLiters : 0f, _stBarBlue); ry += 17f;
            GUI.Label(new Rect(rx, ry, rw, 18f), RvL10n.L(
                $"雨天待过滤原水：{rec.RawRainWaterLiters:F1} L（自动耗电净化）",
                $"雨天待過濾原水：{rec.RawRainWaterLiters:F1} L（自動耗電淨化）",
                $"Raw Rainwater: {rec.RawRainWaterLiters:F1} L (Auto-Purify)"), _stSub); ry += 20f;

            if (GUI.Button(new Rect(rx, ry, rw, 25f), RvL10n.L("饮用 0.5L 车载净水", "飲用 0.5L 車載淨水", "Drink 0.5L Clean Water"), _stBtnPrimary))
            {
                ArmClickBlock(0.30f);
                rv.TryDrinkCleanWater(player, 0.5f, out string msg);
                RvManager.ShowToast(msg, true);
            }
            ry += 28f;

            if (GUI.Button(new Rect(rx, ry, rw, 24f),
                rec.CabinLightsOn ? RvL10n.L("关闭车内暖光灯", "關閉車內暖光燈", "Cabin Light: OFF") : RvL10n.L("开启车内暖光灯", "開啟車內暖光燈", "Cabin Light: ON"), _stBtn))
            {
                ArmClickBlock(0.30f);
                if (rv.CabinCtrl != null) rv.CabinCtrl.ToggleCabinLights();
                else { rec.CabinLightsOn = !rec.CabinLightsOn; rv.SyncUpgradesAndVisuals(); }
            }
            ry += 26f;

            DrawCabinLightBrightnessRow(rx, ry, rw, rv, "dash_cabin_bright", checkAccess: false);
            ry += 25f;

            if (GUI.Button(new Rect(rx, ry, rw, 24f),
                rec.ShuttersClosed ? RvL10n.L("打开装甲百叶窗", "打開裝甲百葉窗", "Open Armored Shutters") : RvL10n.L("闭合装甲百叶窗(需先安装)", "閉合裝甲百葉窗(需先安裝)", "Close Shutters (Requires Kit)"), _stBtn))
            {
                ArmClickBlock(0.30f);
                if (rec.HasWindowShutters && rv.CabinCtrl != null) rv.CabinCtrl.ToggleShutters();
                else if (rec.HasWindowShutters) { rec.ShuttersClosed = !rec.ShuttersClosed; rv.SyncUpgradesAndVisuals(); }
                else RvManager.ShowToast(RvL10n.L("请先在改装分页安装【车窗装甲百叶护板】！", "請先在改裝分頁安裝【車窗裝甲百葉護板】！", "Install [Armored Window Shutters] in Upgrades first!"), true);
            }
            ry += 26f;

            string gKey = RvManager.GetDeployPackKeyDisplayName();
            if (rv.Kind == RvKind.HeavyExpandable)
            {
                bool exp = rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded;
                if (GUI.Button(new Rect(rx, ry, rw, 24f),
                    exp ? RvL10n.L($"收回 3D 液压拓展舱 ({gKey})", $"收回 3D 液壓拓展艙 ({gKey})", $"Retract 3D Slide-Outs ({gKey})")
                        : RvL10n.L($"展开 3D 液压拓展舱 ({gKey})", $"展開 3D 液壓拓展艙 ({gKey})", $"Extend 3D Slide-Outs ({gKey})"), _stBtn))
                {
                    ArmClickBlock(0.30f);
                    if (rv.CabinCtrl != null && rv.CabinCtrl.ToggleSlideOut(out string msg))
                        RvManager.ShowToast(msg, true);
                }
                ry += 26f;
            }

            if (rv.CabinCtrl != null && rv.CabinCtrl.IsLocalInsideCabin)
            {
                if (GUI.Button(new Rect(rx, ry, rw, 24f), RvL10n.L("开启车内 3D 家具装修 (B)", "開啟車內 3D 家具裝修 (B)", "3D Cabin Decorate Mode (B)"), _stBtnPrimary))
                {
                    ArmClickBlock(0.30f);
                    CloseAllModals();
                    Rv3DDecorateMode.Open(rv);
                    return true;
                }
                ry += 26f;
            }

            if (rv.HasAnyFrontPlow())
            {
                float curPlow = rv.GetCurrentPlowDurability();
                float maxPlow = Mathf.Max(1f, rv.GetMaxPlowDurability());
                bool plowOk = curPlow > 0.5f;
                GUI.Label(new Rect(rx, ry, rw, 18f),
                    plowOk
                        ? (rec.PlowEnabled
                            ? RvL10n.L($"前部防撞铲耐久：{curPlow:F0}/{maxPlow:F0} (清障0伤车)", $"前部防撞鏟耐久：{curPlow:F0}/{maxPlow:F0} (清障0傷車)", $"Front Plow: {curPlow:F0}/{maxPlow:F0} (Active)")
                            : RvL10n.L($"前部防撞铲耐久：{curPlow:F0}/{maxPlow:F0} (清障已关闭)", $"前部防撞鏟耐久：{curPlow:F0}/{maxPlow:F0} (清障已關閉)", $"Front Plow: {curPlow:F0}/{maxPlow:F0} (OFF)"))
                        : RvL10n.L($"前部防撞铲耐久：0/{maxPlow:F0} (已损毁·请修复)", $"前部防撞鏟耐久：0/{maxPlow:F0} (已損毀·請修復)", $"Front Plow: 0/{maxPlow:F0} (BROKEN!)"),
                    plowOk ? (rec.PlowEnabled ? _stGood : _stSub) : _stBad);
                ry += 19f;
                DrawProgressBar(new Rect(rx, ry, rw, 11f), Mathf.Clamp01(curPlow / maxPlow), plowOk ? _stBarGreen : _stBarAmber);
                ry += 15f;
                float pw1 = (rw - 12f) * 0.34f;
                float pw2 = (rw - 12f) * 0.33f;
                float pw3 = rw - 12f - pw1 - pw2;
                string plowToggleTxt = rec.PlowEnabled
                    ? RvL10n.L("前铲：开启", "前鏟：開啟", "Plow: ON")
                    : RvL10n.L("前铲：已关", "前鏟：已關", "Plow: OFF");
                if (GUI.Button(new Rect(rx, ry, pw1, 24f), plowToggleTxt, rec.PlowEnabled ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    rec.PlowEnabled = !rec.PlowEnabled;
                    RvStatePersistence.SaveCurrentWorld();
                    RvManager.ShowToast(rec.PlowEnabled
                        ? RvL10n.L("车头前铲自动清障已开启：行驶碰撞障碍时可无伤清障。", "車頭前鏟自動清障已開啟：行駛碰撞障礙時可無傷清障。", "Front plow auto-clear ON.")
                        : RvL10n.L("车头前铲清障已关闭：开回基地或狭窄地带时不再误铲障碍（仍享防撞护甲）。", "車頭前鏟清障已關閉：開回基地或狹窄地帶時不再誤鏟障礙（仍享防撞護甲）。", "Front plow auto-clear OFF (safe around base)."), false);
                }
                string oreBtnTxt = rec.PlowAllowMineOre
                    ? RvL10n.L("铲矿：允许", "鏟礦：允許", "Ore: ON")
                    : RvL10n.L("铲矿：保护", "鏟礦：保護", "Ore: Safe");
                if (GUI.Button(new Rect(rx + pw1 + 6f, ry, pw2, 24f), oreBtnTxt, rec.PlowAllowMineOre ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    rec.PlowAllowMineOre = !rec.PlowAllowMineOre;
                    RvStatePersistence.SaveCurrentWorld();
                    RvManager.ShowToast(rec.PlowAllowMineOre
                        ? RvL10n.L("已允许车头前铲直接铲碎矿石开路（仍严禁破坏基地建筑）。", "已允許車頭前鏟直接鏟碎礦石開路（仍嚴禁破壞基地建築）。", "Front plow will now crush ore nodes in its path.")
                        : RvL10n.L("已开启防误铲矿保护：撞上矿石不会铲毁，将保留原矿石。", "已開啟防誤鏟礦保護：撞上礦石不會鏟毀，將保留原矿石。", "Ore protection ON: front plow won't break ore nodes."), false);
                }
                if (GUI.Button(new Rect(rx + pw1 + pw2 + 12f, ry, pw3, 24f), RvL10n.L("修前铲", "修前鏟", "Repair"), curPlow < maxPlow - 0.5f ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    rv.TryRepairPlow(player, out string pmsg);
                    RvManager.ShowToast(pmsg, true);
                }
                ry += 26f;
            }

            if (rec.HasRoofTurret)
            {
                int cap = RvRoofTurretSystem.GetMaxTurretAmmo(rv.Kind);
                string calTxt = RvRoofTurretSystem.GetAmmoModeShortLabel(RvRoofTurretSystem.GetEffectiveAmmoMode(rv));
                GUI.Label(new Rect(rx, ry, rw, 18f), RvL10n.L(
                    $"车顶机枪({calTxt})：{rec.TurretAmmoCount} / {cap} 发",
                    $"車頂機槍({calTxt})：{rec.TurretAmmoCount} / {cap} 發",
                    $"Turret ({calTxt}): {rec.TurretAmmoCount} / {cap}"), _stBodySingle);
                ry += 19f;
                float btnW1 = (rw - 6f) * 0.62f;
                float btnW2 = rw - 6f - btnW1;
                if (GUI.Button(new Rect(rx, ry, btnW1, 24f), RvL10n.L($"一键装填 {calTxt}", $"一鍵裝填 {calTxt}", $"Load {calTxt}"), _stBtn))
                {
                    ArmClickBlock(0.28f);
                    RvRoofTurretSystem.ReloadTurretBox(rv, player, showToast: true);
                }
                if (GUI.Button(new Rect(rx + btnW1 + 6f, ry, btnW2, 24f), RvL10n.L("切弹种", "切彈種", "Ammo"), _stBtn))
                {
                    ArmClickBlock(0.28f);
                    RvRoofTurretSystem.CycleTurretAmmoMode(rv, player);
                }
                ry += 26f;
            }

            if (rec.HasArcFurnace)
            {
                int tier = Mathf.Clamp(rec.ArcFurnaceTier, 0, 3);
                int lv = tier + 1;
                float spd = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(tier);
                float watts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(tier);
                int pct = Mathf.Clamp(Mathf.RoundToInt(rec.ArcFurnaceMeltProgress * 100f), 0, 100);
                GUIStyle arcSt = rv.IsArcFurnaceActiveNow
                    ? _stGood
                    : (rv.IsArcFurnaceLowBattPaused ? _stBad : _stBodySingle);
                string arcState = rv.IsArcFurnaceActiveNow
                    ? RvL10n.L($"电弧熔炉 Lv.{lv}：烧矿中 {spd:0.#}x/{watts:0}W · {pct}%", $"電弧熔爐 Lv.{lv}：燒礦中 {spd:0.#}x/{watts:0}W · {pct}%", $"Arc Lv.{lv}: {spd:0.#}x/{watts:0}W · {pct}%")
                    : (rv.IsArcFurnaceLowBattPaused
                        ? RvL10n.L($"电弧熔炉 Lv.{lv}：低电暂停（充至 15Wh 恢复）", $"電弧熔爐 Lv.{lv}：低電暫停（充至 15Wh 恢復）", $"Arc Lv.{lv}: Low Battery (<15Wh)")
                        : (rec.ArcFurnaceRunning
                            ? RvL10n.L($"电弧熔炉 Lv.{lv} ({spd:0.#}x)：通电待机中", $"電弧熔爐 Lv.{lv} ({spd:0.#}x)：通電待機中", $"Arc Lv.{lv} ({spd:0.#}x): Standby")
                            : RvL10n.L($"电弧熔炉 Lv.{lv}：已手动停炉", $"電弧熔爐 Lv.{lv}：已手動停爐", $"Arc Lv.{lv}: Stopped")));
                GUI.Label(new Rect(rx, ry, rw, 18f), arcState, arcSt);
                ry += 19f;
                bool canUpgRight = tier < 3;
                float bw1 = (rw - 18f) * 0.30f;
                float bw2 = (rw - 18f) * 0.24f;
                float bw3 = (rw - 18f) * 0.24f;
                float bw4 = rw - 18f - bw1 - bw2 - bw3;
                if (GUI.Button(new Rect(rx, ry, bw1, 24f), RvL10n.L("开炉进出仓", "開爐進出倉", "Smelt Bay"), _stBtnPrimary))
                {
                    ArmClickBlock(0.30f);
                    CloseAllModals();
                    rv.OpenArcFurnacePanel();
                    return true;
                }
                if (GUI.Button(new Rect(rx + bw1 + 6f, ry, bw2, 24f),
                    canUpgRight ? RvL10n.L($"升 Lv.{lv + 1}", $"升 Lv.{lv + 1}", $"Lv.{lv + 1}") : RvL10n.L("已满级", "已滿級", "MAX"),
                    canUpgRight ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.30f);
                    bool okUpg = rv.TryUpgradeArcFurnaceTier(player, out string upgMsg);
                    RvManager.ShowToast(upgMsg, okUpg || canUpgRight);
                }
                if (GUI.Button(new Rect(rx + bw1 + bw2 + 12f, ry, bw3, 24f),
                    rec.ArcFurnaceRunning ? RvL10n.L("停炉", "停爐", "Stop") : RvL10n.L("启炉", "啟爐", "Start"),
                    rec.ArcFurnaceRunning ? _stBtn : _stBtnPrimary))
                {
                    ArmClickBlock(0.25f);
                    rec.ArcFurnaceRunning = !rec.ArcFurnaceRunning;
                    RvStatePersistence.SaveCurrentWorld();
                    RvManager.ShowToast(rec.ArcFurnaceRunning
                        ? RvL10n.L("车载高频电弧熔炉已启动。", "車載高頻電弧熔爐已啟動。", "Arc Furnace started.")
                        : RvL10n.L("车载高频电弧熔炉已暂停。", "車載高頻電弧熔爐已暫停。", "Arc Furnace paused."), false);
                }
                if (GUI.Button(new Rect(rx + bw1 + bw2 + bw3 + 18f, ry, bw4, 24f), RvL10n.L("配方", "配方", "Recipes"), _stBtn))
                {
                    ArmClickBlock(0.30f);
                    CloseAllModals();
                    rv.OpenArcFurnaceCraftRecipes();
                    return true;
                }
                ry += 26f;
            }

            if (rec.HasSmartTerminal && RvAeTerminalBridge.IsAeTerminalModInstalled())
            {
                bool linkOk = RvAeTerminalBridge.QueryBaseNetworkStatus(rv, out bool inNet, out _);
                string termState = (linkOk && inNet)
                    ? RvL10n.L("车载终端：已接入基地终端大网", "車載終端：已接入基地終端大網", "AE Link: Base Grid Linked")
                    : RvL10n.L("车载终端：离线车载局域网就绪", "車載終端：離線車載區域網路就绪", "AE Link: Vehicle LAN Ready");
                GUI.Label(new Rect(rx, ry, rw, 18f), termState, (linkOk && inNet) ? _stGood : _stBodySingle);
                ry += 19f;
                if (GUI.Button(new Rect(rx, ry, rw, 24f),
                    RvL10n.L("打开车载智能仓储终端 (Y)", "打開車載智能倉儲終端 (Y)", "Open Smart Storage Terminal (Y)"),
                    (linkOk && inNet) ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.30f);
                    CloseAllModals();
                    RvAeTerminalBridge.TryOpenSmartTerminalWithToast(rv);
                    return true;
                }
                ry += 26f;
            }

            if (rv.CabinCtrl != null)
            {
                if (GUI.Button(new Rect(rx, ry, rw, 24f),
                    rv.CabinCtrl.IsLocalOnRoofDeck ? RvL10n.L("沿尾梯下至地面", "沿尾梯下至地面", "Climb Down Ladder") : RvL10n.L("爬上车顶露台", "爬上車頂露台", "Climb to Roof Deck"), _stBtn))
                {
                    ArmClickBlock(0.30f);
                    if (rv.CabinCtrl.IsLocalOnRoofDeck) rv.CabinCtrl.ExitRoofDeckToOutside(player);
                    else rv.CabinCtrl.EnterRoofDeckFromLadder(player);
                    CloseAllModals();
                    return true;
                }
                ry += 26f;
            }

            if (GUI.Button(new Rect(rx, ry, rw, 24f), RvL10n.L("领取/补领【房车智能遥控器】", "領取/補領【房車智慧遙控器】", "Claim Spare [RV Smart Remote]"), _stBtnPrimary))
            {
                ArmClickBlock(0.30f);
                if (RvCatalogAndAssets.PlayerHasRemoteItem(player))
                {
                    RvManager.ShowToast(RvL10n.L(
                        "你随身背包里已经携带【房车智能遥控器】啦！可直接拖到快捷栏或按 [F7] 打开！",
                        "你隨身背包裡已經攜帶【房車智慧遙控器】啦！可直接拖到快捷欄或按 [F7] 打開！",
                        "You already carry an [RV Smart Remote]! Put it on hotbar or press [F7]."), true);
                }
                else if (RvCatalogAndAssets.TryGiveRemoteToPlayerOrTrunk(player, rv.Vehicle, out string giveMsg))
                {
                    RvManager.ShowToast(giveMsg, true);
                }
                else
                {
                    RvManager.ShowToast(RvL10n.L("发放入库失败，请稍后重试。", "發放入庫失敗，請稍後重試。", "Failed to deliver remote item, please retry."), true);
                }
            }
            ry += 26f;

            string quickLockBtn = rec.IsSecurityLocked
                ? RvL10n.L("门禁状态：已上锁（点此解锁）", "門禁狀態：已上鎖（點此解鎖）", "Access Lock: LOCKED (Unlock)")
                : RvL10n.L("门禁状态：未上锁（点此锁门）", "門禁狀態：未上鎖（點此鎖門）", "Access Lock: OPEN (Lock)");
            if (GUI.Button(new Rect(rx, ry, rw, 24f), quickLockBtn, rec.IsSecurityLocked ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                RvSecuritySystem.SetLockState(rv, !rec.IsSecurityLocked, out string lockMsg);
                RvManager.ShowToast(lockMsg, true);
            }
            ry += 26f;

            var curTheme = RvPaintThemes.GetById(rv.GetCurrentPaintId());
            int savedCount = rec.Cabin3DFurniture != null ? rec.Cabin3DFurniture.Count : 0;
            int wlCount = rec.Whitelist != null ? rec.Whitelist.Count : 0;
            bool expNow = rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded;
            string statusLine = rv.Kind == RvKind.HeavyExpandable
                ? (expNow ? RvL10n.L("3D拓展舱已展开（车内按 B 装修）", "3D拓展艙已展開（車內按 B 裝修）", "3D Slide-Outs Open ([B] Decorate)")
                          : RvL10n.L("纯真3D巡航一体（停稳按 G 拓展）", "純真3D巡航一體（停穩按 G 拓展）", "True 3D Cabin ([G] Slide-Outs)"))
                : RvL10n.L("纯真3D一体房车（车内按 B 摆家具）", "純真3D一體房車（車內按 B 擺家具）", "True 3D Integrated ([B] Decorate)");
            string furnLine = RvL10n.L($"3D家具：{savedCount} 件", $"3D家具：{savedCount} 件", $"3D Furn: {savedCount}");
            string lockText = rec.IsSecurityLocked ? RvL10n.L("已锁", "已鎖", "Locked") : RvL10n.L("未锁", "未鎖", "Open");
            GUI.Label(new Rect(rx, ry, rw, Mathf.Max(54f, minBottomY - ry)),
                RvL10n.L(
                    $"车主：{RvSecuritySystem.GetOwnerDisplayName(rec)} | 门禁：{lockText}（白名单 {wlCount} 人）\n" +
                    $"主题底色：【{curTheme.GetName()}】 | 涂装：{rv.GetOfficialSpraySummaryCn()}\n" +
                    $"状态：{statusLine} | {furnLine}",
                    $"車主：{RvSecuritySystem.GetOwnerDisplayName(rec)} | 門禁：{lockText}（白名單 {wlCount} 人）\n" +
                    $"主題底色：【{curTheme.GetName()}】 | 塗裝：{rv.GetOfficialSpraySummaryCn()}\n" +
                    $"狀態：{statusLine} | {furnLine}",
                    $"Owner: {RvSecuritySystem.GetOwnerDisplayName(rec)} | {lockText} (WL: {wlCount})\n" +
                    $"Paint: [{curTheme.GetName()}] | DIY: {rv.GetOfficialSpraySummaryCn()}\n" +
                    $"State: {statusLine} | {furnLine}"), _stSubWrap);
            return false;
        }

        private static void DrawSecurityAndLockTab(Rect left, RvVehicleAttachment rv)
        {
            var rec = rv?.Record;
            if (rec == null) return;

            bool hasOwner = RvSecuritySystem.HasOwner(rec);
            bool canManage = RvSecuritySystem.CanLocalPlayerManageSecurity(rv);
            string ownerName = RvSecuritySystem.GetOwnerDisplayName(rec);
            RvSecuritySystem.GetLocalPlayerIdentity(out _, out string localName);

            // Card 1: Owner & Lock Toggle (height 134)
            Rect card1 = new Rect(left.x + 8f, left.y + 6f, left.width - 16f, 134f);
            DrawFilledRect(card1, _stPanel);
            float c1x = card1.x + 10f;
            float c1w = card1.width - 20f;

            GUI.Label(new Rect(c1x, card1.y + 6f, 250f, 22f),
                RvL10n.L("房车门禁锁与所有权管理", "房車門禁鎖與所有權管理", "Access Lock & Ownership"), _stTitle);
            GUI.Label(new Rect(c1x + 250f, card1.y + 6f, c1w - 250f, 22f),
                RvL10n.L($"当前操作者：{localName}", $"目前操作者：{localName}", $"Operator: {localName}"), _stSubRight);

            string statusTxt = rec.IsSecurityLocked
                ? RvL10n.L(
                    $"车主：{ownerName}   |   状态：【已上锁】（仅车主与白名单可操作）",
                    $"車主：{ownerName}   |   狀態：【已上鎖】（僅車主與白名單可操作）",
                    $"Owner: {ownerName} | [LOCKED] (Owner & Whitelist Only)")
                : (hasOwner
                    ? RvL10n.L(
                        $"车主：{ownerName}   |   状态：【未上锁】（所有人可开门及驾驶）",
                        $"車主：{ownerName}   |   狀態：【未上鎖】（所有人可開門及駕駛）",
                        $"Owner: {ownerName} | [UNLOCKED] (Public Access)")
                    : RvL10n.L(
                        "车主：未认领   |   状态：【未上锁】（任何人可操作或认领）",
                        "車主：未認領   |   狀態：【未上鎖】（任何人可操作或認領）",
                        "Owner: Unclaimed | [UNLOCKED] (Anyone Can Claim)"));
            GUI.Label(new Rect(c1x, card1.y + 30f, c1w, 22f), statusTxt, rec.IsSecurityLocked ? _stBad : _stGood);

            float btnY = card1.y + 56f;
            string lockBtnTxt = rec.IsSecurityLocked
                ? RvL10n.L("解锁门禁（允许他人使用）", "解鎖門禁（允許他人使用）", "Unlock Access (Allow All)")
                : RvL10n.L("立即上锁（仅车主与白名单可用）", "立即上鎖（僅車主與白名單可用）", "Lock Access (Whitelist Only)");
            if (GUI.Button(new Rect(c1x, btnY, 244f, 30f), lockBtnTxt, rec.IsSecurityLocked ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                RvSecuritySystem.SetLockState(rv, !rec.IsSecurityLocked, out string msg);
                RvManager.ShowToast(msg, true);
            }

            string ownerBtnTxt = !hasOwner
                ? RvL10n.L("认领为我的房车", "認領為我的房車", "Claim RV")
                : (canManage ? RvL10n.L("释放车主归属", "釋放車主歸屬", "Release Owner") : RvL10n.L("已属他人所有", "已屬他人所有", "Owned"));
            if (GUI.Button(new Rect(c1x + 252f, btnY, 132f, 30f), ownerBtnTxt, !hasOwner ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.25f);
                string msg;
                if (!hasOwner) RvSecuritySystem.ClaimOwnership(rv, out msg);
                else RvSecuritySystem.ReleaseOwnership(rv, out msg);
                RvManager.ShowToast(msg, true);
            }

            if (GUI.Button(new Rect(c1x + 392f, btnY, c1w - 392f, 30f), RvL10n.L("同步状态给队友", "同步狀態給隊友", "Sync Peers"), _stBtn))
            {
                ArmClickBlock(0.25f);
                RvSecuritySystem.BroadcastSecurityState(rv);
                RvManager.ShowToast(RvL10n.L(
                    "已向联机房间内所有在线玩家广播当前房车门禁与白名单设置！",
                    "已向連線房間內所有在線玩家廣播目前房車門禁與白名單設定！",
                    "Broadcasted RV lock & whitelist state to all online players!"), true);
            }

            GUI.Label(new Rect(c1x, card1.y + 92f, c1w, 36f),
                RvL10n.L(
                    "保护范围：车门开关、展开/收车、驾驶/副驾上车、壁挂终端、车尾攀爬梯、货舱搜刮、喷漆改装、遥控挪车与自动召车。",
                    "保護範圍：車門開關、展開/收車、駕駛/副駕上車、壁掛終端、車尾攀爬梯、貨艙搜刮、噴漆改裝、遙控挪車與自動召車。",
                    "Protected: doors, deploy/pack, driving/seats, wall terminal, roof ladder, trunk, paint/upgrades & remote/autopilot."),
                _stSubWrap);

            // Card 2: Online Multiplayer Teammates One-Click Toggle (height 128)
            Rect card2 = new Rect(left.x + 8f, card1.yMax + 8f, left.width - 16f, 128f);
            DrawFilledRect(card2, _stPanel);
            float c2x = card2.x + 10f;
            float c2w = card2.width - 20f;
            GUI.Label(new Rect(c2x, card2.y + 6f, c2w, 22f),
                RvL10n.L("在线队友快捷白名单（点击一键加入或移出）", "在線隊友快捷白名單（點擊一鍵加入或移出）", "Online Teammates Quick Whitelist"), _stTitle);

            var mates = RvSecuritySystem.GetOnlineTeammates();
            if (mates.Count == 0)
            {
                GUI.Label(new Rect(c2x, card2.y + 36f, c2w, 72f),
                    RvL10n.L(
                        "当前未检测到其他在线联机队友（单人模式或队友暂未加入房间）。\n你仍可使用下方【+ 手动输入玩家名/SteamID】提前登记好友名称，好友联机进房后立即自动生效！",
                        "目前未檢測到其他在線連線隊友（單人模式或隊友暫未加入房間）。\n你仍可使用下方【+ 手動輸入玩家名/SteamID】提前登記好友名稱，好友連線進房後立即自動生效！",
                        "No other online teammates detected right now.\nYou can pre-register friend names or SteamIDs below via [+ Add Name/SteamID]."),
                    _stSubWrap);
            }
            else
            {
                int showMates = Mathf.Min(mates.Count, 6);
                float colW = (c2w - 8f) * 0.5f;
                for (int i = 0; i < showMates; i++)
                {
                    int row = i / 2;
                    int col = i % 2;
                    var m = mates[i];
                    bool inWl = RvSecuritySystem.IsWhitelistedName(rec, m.Name);
                    string lbl = inWl
                        ? RvL10n.L($"[已授权·点击移出] {m.Name}", $"[已授權·點擊移出] {m.Name}", $"[Allowed · Remove] {m.Name}")
                        : RvL10n.L($"[+ 加入白名单] {m.Name}", $"[+ 加入白名單] {m.Name}", $"[+ Whitelist] {m.Name}");
                    Rect mr = new Rect(c2x + col * (colW + 8f), card2.y + 32f + row * 30f, colW, 26f);
                    if (GUI.Button(mr, lbl, inWl ? _stBtnPrimary : _stBtn))
                    {
                        ArmClickBlock(0.25f);
                        string msg;
                        if (inWl) RvSecuritySystem.RemoveWhitelistEntry(rv, m.Name, out msg);
                        else RvSecuritySystem.AddWhitelistEntry(rv, m.Name, out msg);
                        RvManager.ShowToast(msg, true);
                    }
                }
            }

            // Card 3: Manual Add & Whitelist Directory (remaining height ~258)
            float c3y = card2.yMax + 8f;
            Rect card3 = new Rect(left.x + 8f, c3y, left.width - 16f, Mathf.Max(140f, left.yMax - c3y - 6f));
            DrawFilledRect(card3, _stPanel);
            float c3x = card3.x + 10f;
            float c3w = card3.width - 20f;
            int totalWl = rec.Whitelist != null ? rec.Whitelist.Count : 0;

            GUI.Label(new Rect(c3x, card3.y + 8f, 220f, 24f),
                RvL10n.L($"白名单成员列表（共 {totalWl} 人）", $"白名單成員清單（共 {totalWl} 人）", $"Whitelist ({totalWl})"), _stTitle);
            if (GUI.Button(new Rect(c3x + 224f, card3.y + 6f, 200f, 26f),
                RvL10n.L("+ 手动输入玩家名/SteamID", "+ 手動輸入玩家名/SteamID", "+ Add Name / SteamID"), _stBtnPrimary))
            {
                ArmClickBlock(0.30f);
                if (!RvSecuritySystem.CanLocalPlayerManageSecurity(rv))
                    RvManager.ShowToast(RvL10n.L($"仅车主【{ownerName}】可编辑白名单！", $"僅車主【{ownerName}】可編輯白名單！", $"Only owner [{ownerName}] can edit whitelist!"), true);
                else
                    RequestOpenWhitelistAddDialog(rv);
                return;
            }
            if (GUI.Button(new Rect(c3x + 432f, card3.y + 6f, c3w - 432f, 26f), RvL10n.L("清空白名单", "清空白名單", "Clear List"), _stBtn))
            {
                ArmClickBlock(0.25f);
                RvSecuritySystem.ClearWhitelist(rv, out string msg);
                RvManager.ShowToast(msg, true);
            }

            const int perPage = 5;
            int totalPages = Mathf.Max(1, (totalWl + perPage - 1) / perPage);
            _whitelistPage = Mathf.Clamp(_whitelistPage, 0, totalPages - 1);

            if (totalWl == 0)
            {
                GUI.Label(new Rect(c3x, card3.y + 44f, c3w, 72f),
                    RvL10n.L(
                        "白名单当前为空。房车上锁后，除车主本人外所有人都无法开锁或驾驶此车；\n将好友加入白名单后，好友即可正常开门、出入并替你驾驶房车（但无权篡改你的锁门设置）。",
                        "白名單目前為空。房車上鎖後，除車主本人外所有人都無法開鎖或駕駛此車；\n將好友加入白名單後，好友即可正常開門、出入並替你駕駛房車（但無權竄改你的鎖門設定）。",
                        "Whitelist is empty. While locked, only the owner can operate or drive this RV.\nWhitelisted friends can enter, deploy/pack, and drive (cannot change lock settings)."),
                    _stSubWrap);
            }
            else
            {
                int startIdx = _whitelistPage * perPage;
                int endIdx = Mathf.Min(totalWl, startIdx + perPage);
                float ry = card3.y + 38f;
                for (int i = startIdx; i < endIdx; i++)
                {
                    string entry = rec.Whitelist[i];
                    DrawFilledRect(new Rect(c3x, ry, c3w, 30f), _stCard);
                    GUI.Label(new Rect(c3x + 10f, ry + 4f, c3w - 94f, 22f),
                        $"{i + 1}.  {entry}", _stBody);
                    if (GUI.Button(new Rect(c3x + c3w - 78f, ry + 3f, 72f, 24f), RvL10n.L("移出", "移出", "Remove"), _stBtn))
                    {
                        ArmClickBlock(0.25f);
                        RvSecuritySystem.RemoveWhitelistEntry(rv, entry, out string msg);
                        RvManager.ShowToast(msg, true);
                        break;
                    }
                    ry += 34f;
                }

                if (totalPages > 1)
                {
                    float py = card3.yMax - 32f;
                    if (GUI.Button(new Rect(c3x, py, 92f, 24f), RvL10n.L("上一页", "上一頁", "Prev"), _stBtn) && _whitelistPage > 0)
                    {
                        ArmClickBlock(0.20f);
                        _whitelistPage--;
                    }
                    GUI.Label(new Rect(c3x + 100f, py + 2f, c3w - 200f, 22f),
                        RvL10n.L($"第 {_whitelistPage + 1} / {totalPages} 页", $"第 {_whitelistPage + 1} / {totalPages} 頁", $"Page {_whitelistPage + 1} / {totalPages}"), _stSub);
                    if (GUI.Button(new Rect(c3x + c3w - 92f, py, 92f, 24f), RvL10n.L("下一页", "下一頁", "Next"), _stBtn) && _whitelistPage < totalPages - 1)
                    {
                        ArmClickBlock(0.20f);
                        _whitelistPage++;
                    }
                }
            }
        }

        private static void DrawRenameAndPaintTab(Rect left, RvVehicleAttachment rv)
        {
            // 1. Custom Name & Inspiration Presets (height 112px)
            Rect nameBox = new Rect(left.x + 8f, left.y + 6f, left.width - 16f, 112f);
            DrawFilledRect(nameBox, _stPanel);

            string curDisplay = rv.GetDisplayTitle();
            string defModel = rv.GetDefaultModelTitle();
            string badge;
            if (rv.HasCustomName)
            {
                badge = curDisplay.Length > 14
                    ? RvL10n.L($"当前爱称：{curDisplay}", $"目前愛稱：{curDisplay}", $"Custom Name: {curDisplay}")
                    : RvL10n.L($"当前爱称：{curDisplay}  （原厂：{rv.GetShortModelTitle()}）", $"目前愛稱：{curDisplay}  （原廠：{rv.GetShortModelTitle()}）", $"Name: {curDisplay} ({rv.GetShortModelTitle()})");
            }
            else
            {
                badge = RvL10n.L($"当前名称：{defModel}  [原厂默认]", $"目前名稱：{defModel}  [原廠預設]", $"Name: {defModel} [Factory Default]");
            }
            GUI.Label(new Rect(nameBox.x + 10f, nameBox.y + 4f, nameBox.width - 20f, 22f),
                badge, rv.HasCustomName ? _stGood : _stBodySingle);

            float nameBtn1W = Mathf.Floor((nameBox.width - 28f) * 0.62f);
            float nameBtn2W = nameBox.width - 28f - nameBtn1W;
            if (GUI.Button(new Rect(nameBox.x + 10f, nameBox.y + 28f, nameBtn1W, 26f),
                RvL10n.L("修改爱车专属名称（支持中文输入）", "修改愛車專屬名稱（支援中文輸入）", "Rename Your RV (Custom Input)"), _stBtnPrimary))
            {
                ArmClickBlock(0.35f);
                RequestOpenRenameDialog(rv, reopenDashboardAfter: true);
                return;
            }
            if (GUI.Button(new Rect(nameBox.x + 18f + nameBtn1W, nameBox.y + 28f, nameBtn2W, 26f), RvL10n.L("恢复原厂型号默认名", "恢復原廠型號預設名", "Reset Default Name"), _stBtn))
            {
                ArmClickBlock(0.30f);
                rv.SetCustomName("", out string msg);
                RvManager.ShowToast(msg, true);
            }

            GUI.Label(new Rect(nameBox.x + 10f, nameBox.y + 59f, 76f, 23f), RvL10n.L("起名灵感：", "起名靈感：", "Presets:"), _stSub);
            string[] ideas = RvPaintThemes.GetSuggestedNames(rv.Kind);
            float row0X = nameBox.x + 86f;
            float row0W = (nameBox.xMax - 10f - row0X - 10f) / 3f;
            float row1W = (nameBox.width - 30f) / 3f;
            for (int i = 0; i < ideas.Length && i < 6; i++)
            {
                int col = i % 3;
                int row = i / 3;
                Rect ib = row == 0
                    ? new Rect(row0X + col * (row0W + 5f), nameBox.y + 59f, row0W, 23f)
                    : new Rect(nameBox.x + 10f + col * (row1W + 5f), nameBox.y + 84f, row1W, 23f);
                if (GUI.Button(ib, ideas[i], _stBtn))
                {
                    ArmClickBlock(0.30f);
                    rv.SetCustomName(ideas[i], out string msg);
                    RvManager.ShowToast(msg, true);
                }
            }

            // 2. Official Gun-Paint Style DIY Workshop Card (height 98px)
            Rect diyBox = new Rect(left.x + 8f, nameBox.yMax + 6f, left.width - 16f, 98f);
            DrawFilledRect(diyBox, _stPanel);
            bool hasSpray = rv.HasOfficialSprayPaint();
            GUI.Label(new Rect(diyBox.x + 10f, diyBox.y + 4f, diyBox.width - 20f, 22f),
                RvL10n.L($"3D 实时旋转喷漆与痛车工坊  [{rv.GetOfficialSpraySummaryCn()}]", $"3D 即時旋轉噴漆與痛車工坊  [{rv.GetOfficialSpraySummaryCn()}]", $"3D Paint & Livery Studio [{rv.GetOfficialSpraySummaryCn()}]"),
                hasSpray ? _stGood : _stBodySingle);

            float diyBtn1W = Mathf.Floor((diyBox.width - 28f) * 0.72f);
            float diyBtn2W = diyBox.width - 28f - diyBtn1W;
            if (GUI.Button(new Rect(diyBox.x + 10f, diyBox.y + 28f, diyBtn1W, 32f),
                RvL10n.L("打开 3D 实时旋转喷漆与痛车工坊", "打開 3D 即時旋轉噴漆與痛車工坊", "Open 3D Rotate Spray & Livery Studio"), _stBtnPrimary))
            {
                ArmClickBlock(0.35f);
                Rv3DPaintStudio.Open(rv);
                return;
            }
            if (GUI.Button(new Rect(diyBox.x + 18f + diyBtn1W, diyBox.y + 28f, diyBtn2W, 32f),
                RvL10n.L("清空 DIY 喷漆", "清空 DIY 噴漆", "Clear DIY Spray"), _stBtn))
            {
                ArmClickBlock(0.30f);
                rv.ClearOfficialSprayPaint(out string msg);
                RvManager.ShowToast(msg, true);
            }
            GUI.Label(new Rect(diyBox.x + 10f, diyBox.y + 64f, diyBox.width - 20f, 30f),
                RvL10n.L(
                    "支持 360° 旋转 3D 车身：用画笔、喷枪、官方贴纸或导入电脑图片痛车，实时同步实车！",
                    "支援 360° 旋轉 3D 車身：用畫筆、噴槍、官方貼紙或匯入電腦圖片痛車，即時同步實車！",
                    "Rotate full 3D RV: paint, airbrush, stamp decals or import custom PNG/JPG liveries!"), _stSubWrap);

            // 3. Lower Card: 10 Quick Preset Base Themes (2 cols x 5 rows)
            Rect paintBox = new Rect(left.x + 8f, diyBox.yMax + 6f, left.width - 16f, left.yMax - diyBox.yMax - 12f);
            DrawFilledRect(paintBox, _stPanel);
            GUI.Label(new Rect(paintBox.x + 10f, paintBox.y + 3f, paintBox.width - 20f, 22f),
                RvL10n.L(
                    "快捷精选车身底色（可与上方官方 DIY 贴纸叠加 · 免费随时换色）",
                    "快捷精選車身底色（可與上方官方 DIY 貼紙疊加 · 免費隨時換色）",
                    "Quick Base Paint Themes (Stacks with DIY decals · Free anytime)"), _stSub);

            string curPaint = rv.GetCurrentPaintId();
            var themes = RvPaintThemes.All;
            float cw = (paintBox.width - 24f) * 0.5f;
            float ch = 52f;
            float startY = paintBox.y + 26f;
            for (int i = 0; i < themes.Length; i++)
            {
                var th = themes[i];
                int col = i % 2;
                int row = i / 2;
                Rect card = new Rect(paintBox.x + 8f + col * (cw + 8f), startY + row * (ch + 3f), cw, ch);
                bool active = string.Equals(curPaint, th.Id, StringComparison.Ordinal);

                DrawFilledRect(card, _stCard);
                if (active)
                {
                    DrawFilledRect(new Rect(card.x, card.y, 4f, card.height), _stAmberStrip);
                }

                // Two-tone color swatch preview rendered via GUIStyle DrawFilledRect
                DrawFilledRect(new Rect(card.x + 8f, card.y + 8f, 28f, 36f), _stBorderLine);
                DrawFilledRect(new Rect(card.x + 10f, card.y + 10f, 17f, 32f), _paintMainStyles[i]);
                DrawFilledRect(new Rect(card.x + 27f, card.y + 10f, 7f, 32f), _paintAccentStyles[i]);

                GUI.Label(new Rect(card.x + 42f, card.y + 5f, card.width - 114f, 21f),
                    th.GetName(), active ? _stGood : _stBodySingle);
                GUI.Label(new Rect(card.x + 42f, card.y + 27f, card.width - 114f, 21f),
                    th.GetDesc(), _stSub);

                Rect pBtn = new Rect(card.xMax - 68f, card.y + 12f, 62f, 28f);
                if (GUI.Button(pBtn, active ? RvL10n.L("使用中", "使用中", "Active") : RvL10n.L("底色", "底色", "Apply"), active ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.30f);
                    if (active)
                    {
                        RvManager.ShowToast(RvL10n.L($"当前已经在使用【{th.GetName()}】底色啦！", $"目前已經在使用【{th.GetName()}】底色啦！", $"Already using [{th.GetName()}] paint!"));
                    }
                    else
                    {
                        rv.SetPaintTheme(th.Id, out string msg);
                        RvManager.ShowToast(msg, true);
                    }
                }
            }
        }

        private static void DrawAssemblyPadModal(TerrainObject pad, HumanCharacterController player)
        {
            float w = 580f, h = 448f;
            Rect win = new Rect((UiScreenW - w) * 0.5f, (UiScreenH - h) * 0.5f, w, h);
            _frameRects.Add(win);

            DrawWindowFrame(win, RvL10n.L("重型房车总装拼装台 · 建造重工领航者", "重型房車總裝拼裝台 · 建造重工領航者", "Heavy RV Assembly Pad · Heavy Navigator"), out Rect closeBtn);
            if (GUI.Button(closeBtn, "X", _stBtn))
            {
                CloseAllModals();
                return;
            }

            GUI.Label(new Rect(win.x + 18f, win.y + 46f, w - 36f, 46f),
                RvL10n.L(
                    "重型重工拓展房车（画风 D）采用纯真 3D 揭盖一体构造，支持双侧液压拓展、高容量水电微网与车顶狙击平台。集齐下列材料即可当场总装出厂：",
                    "重型重工拓展房車（畫風 D）採用純真 3D 揭蓋一體構造，支援雙側液壓拓展、高容量水電微網與車頂狙擊平台。集齊下列材料即可當場總裝出厂：",
                    "Heavy Industrial Expandable RV (Style D): True 3D open-hull cutaway, dual slide-outs, high-capacity power/water microgrid & sniper roof deck:"),
                _stBody);

            var cd = player.characterData;
            var counts = RvCatalogAndAssets.CountPlayerMaterials(cd, null);
            var ings = RvCatalogAndAssets.ResolveIngredients(RvCatalogAndAssets.HeavyAssemblyRecipeSpecs);

            Rect listBox = new Rect(win.x + 18f, win.y + 100f, w - 36f, 240f);
            DrawFilledRect(listBox, _stCard);
            float y = listBox.y + 10f;
            for (int i = 0; i < ings.Count; i++)
            {
                var ing = ings[i];
                counts.TryGetValue(ing.ItemId, out int have);
                bool ok = have >= ing.RequiredCount;
                string tag = ing.IsModMaterial ? RvL10n.L(" [重工联动]", " [重工聯動]", " [ZedIndustry]") : "";
                GUI.Label(new Rect(listBox.x + 14f, y, listBox.width - 28f, 24f),
                    $"{ing.Name}{tag}：{have} / {ing.RequiredCount}", ok ? _stGood : _stBad);
                y += 30f;
            }

            bool ready = RvCatalogAndAssets.HasAllIngredients(ings, counts);
            bool netPending = RvManager.IsClientAssemblyPending;
            Rect buildBtn = new Rect(win.x + 18f, win.y + 356f, w - 36f, 42f);
            string buildBtnText = netPending
                ? RvL10n.L("正在向房主请求总装下线…（请稍候，未扣料）", "正在向房主請求總裝下線…（請稍候，未扣料）", "Requesting host assembly... (Materials untouched)")
                : (ready
                    ? RvL10n.L("开始总装：交付全新【重工领航者】房车", "開始總裝：交付全新【重工領航者】房車", "Assemble & Deliver Brand-New [Heavy Navigator]")
                    : RvL10n.L("材料尚未齐备（缺少红字材料）", "材料尚未齊備（缺少紅字材料）", "Insufficient Materials (Missing Red Items)"));
            if (GUI.Button(buildBtn, buildBtnText, (!netPending && ready) ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.30f);
                if (netPending)
                {
                    RvManager.ShowToast(RvL10n.L("正在等待房主响应总装结果，请稍候（尚未扣料）。", "正在等待房主回應總裝結果，請稍候（尚未扣料）。", "Waiting for host assembly response (materials not consumed)."), false);
                    return;
                }
                if (!ready)
                {
                    RvManager.ShowToast(RvL10n.L("总装材料不足，请先备齐红字材料！", "總裝材料不足，請先備齊紅字材料！", "Not enough materials! Gather the red-highlighted items first."), true);
                    return;
                }

                bool isOnlineClient = false;
                try
                {
                    isOnlineClient = ZedZone.Net.NetworkManager.isOnline &&
                                     ZedZone.Net.NetworkManager.isClient &&
                                     !ZedZone.Net.NetworkManager.isHost;
                }
                catch { isOnlineClient = false; }

                if (isOnlineClient)
                {
                    if (RvManager.RequestClientHeavyRvAssembly(pad, player, ings, out string netErr))
                    {
                        RvManager.ShowToast(RvL10n.L(
                            "已向房主发起总装请求：房主将在户外平地先行出车，确认下线后才会扣除你的材料（失败零损耗）。",
                            "已向房主發起總裝請求：房主將在戶外平地先行出車，確認下線後才會扣除你的材料（失敗零損耗）。",
                            "Sent assembly request to host: RV spawns first, materials consumed only on confirmation (zero loss on failure)."), false);
                    }
                    else
                    {
                        RvManager.ShowToast(string.IsNullOrEmpty(netErr)
                            ? RvL10n.L("无法发起联机总装请求（材料未扣除）。", "無法發起連線總裝請求（材料未扣除）。", "Failed to send remote assembly request (no materials consumed).")
                            : netErr, true);
                    }
                    return;
                }

                if (RvManager.TryAssembleHeavyRvLocally(pad, player, ings, out string localErr))
                {
                    CloseAllModals();
                    string gKey = RvManager.GetDeployPackKeyDisplayName();
                    RvManager.ShowToast(RvL10n.L(
                        $"【重工领航者】纯真 3D 重型拓展房车已在附近户外平地总装下线！遥控器已发放，停稳按 [{gKey}] 可伸出 3D 拓展舱，按 [F] 进舱装修！",
                        $"【重工領航者】純真 3D 重型拓展房車已在附近戶外平地總裝下線！遙控器已發放，停穩按 [{gKey}] 可伸出 3D 拓展艙，按 [F] 進艙裝修！",
                        $"[Heavy Navigator] 3D RV assembled on nearby open ground! Remote granted — press [{gKey}] for 3D slide-outs or [F] to enter!"), true);
                }
                else
                {
                    RvManager.ShowToast(string.IsNullOrEmpty(localErr)
                        ? RvL10n.L("周围未找到合适的户外平地，本次未扣除任何材料，请清理或移到开阔地面重试。", "周圍未找到合適的戶外平地，本次未扣除任何材料，請清理或移到開闊地面重試。", "No clear outdoor flat ground found nearby. No materials were consumed.")
                        : localErr, true);
                }
            }

            GUI.Label(new Rect(win.x + 18f, win.y + 404f, w - 36f, 34f),
                RvL10n.L(
                    "提示：材料可放在随身背包或身上容器内；如已安装《废土重工》，会自动切换为工业合金图纸。",
                    "提示：材料可放在隨身背包或身上容器內；如已安裝《廢土重工》，會自動切換為工業合金圖紙。",
                    "Tip: Counts items in backpack & worn bags. Automatically adapts to ZedIndustry industrial recipes if installed."), _stSubWrap);
        }

        private static bool TryGetArcFurnacePanelBounds(out float leftX, out float rightX, out float bottomGuiY)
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

        private static void DrawArcFurnaceOverlay(RvVehicleAttachment rv, HumanCharacterController player)
        {
            if (rv == null || rv.Record == null || player == null) return;
            var rec = rv.Record;

            int tier = Mathf.Clamp(rec.ArcFurnaceTier, 0, 3);
            int lv = tier + 1;
            float spd = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(tier);
            float watts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(tier);
            bool canUpgradeTier = tier < 3;

            float s = ActiveGuiScale;
            float logW = UiScreenW;
            float logH = UiScreenH;
            bool foundBounds = TryGetArcFurnacePanelBounds(out float colLeft, out float colRight, out float colBottomY);
            if (foundBounds)
            {
                colLeft /= s;
                colRight /= s;
                colBottomY /= s;
            }
            float pw = foundBounds
                ? Mathf.Clamp(Mathf.Max(colRight - colLeft, 500f), 500f, logW - 24f)
                : 540f;
            float px = foundBounds
                ? Mathf.Clamp(colLeft, 12f, logW - pw - 12f)
                : Mathf.Max(12f, logW - pw - 20f);
            float iw = pw - 24f;

            List<RvResolvedIngredient> nextIngs = null;
            Dictionary<int, int> matCounts = null;
            bool freeBuild = false;
            bool canAffordNext = false;
            string costFullText = "";
            GUIStyle costStyle = _stSubWrap;
            float costH = 0f;
            if (canUpgradeTier)
            {
                int nextTier = tier + 1;
                int nextLvForCost = tier + 2;
                nextIngs = RvCatalogAndAssets.ResolveIngredients(RvCatalogAndAssets.GetArcFurnaceTierUpgradeSpecs(nextTier));
                matCounts = RvCatalogAndAssets.CountPlayerMaterials(player.characterData, rv.Vehicle?.vehicleData);
                freeBuild = Rv3DFurnitureManager.IsDevFreeBuildEnabled();
                canAffordNext = freeBuild || RvCatalogAndAssets.HasAllIngredients(nextIngs, matCounts);
                var sb = new System.Text.StringBuilder(96);
                for (int i = 0; i < nextIngs.Count; i++)
                {
                    if (i > 0) sb.Append(" · ");
                    matCounts.TryGetValue(nextIngs[i].ItemId, out int have);
                    sb.Append(nextIngs[i].Name).Append(" ").Append(have).Append("/").Append(nextIngs[i].RequiredCount);
                }
                costFullText = RvL10n.L(
                    $"Lv.{nextLvForCost} 耗材（含背包/车舱）：{sb}",
                    $"Lv.{nextLvForCost} 耗材（含背包/車艙）：{sb}",
                    $"Lv.{nextLvForCost} Cost (Bag/Trunk): {sb}");
                costStyle = canAffordNext ? _stGoodWrap : _stSubWrap;
                costH = Mathf.Max(22f, Mathf.Ceil(costStyle.CalcHeight(new GUIContent(costFullText), iw)) + 4f);
            }

            float ph = canUpgradeTier ? (94f + costH) : 94f;
            float maxBottom = logH - 96f;
            float py = foundBounds ? (colBottomY + 8f) : (logH * 0.56f);
            if (py + ph > maxBottom) py = Mathf.Max(24f, maxBottom - ph);

            Rect card = new Rect(px, py, pw, ph);
            _frameRects.Add(card);

            DrawFilledRect(card, _stPanel);
            DrawFilledRect(new Rect(card.x, card.y, card.width, 3f), _stAmberStrip);

            float ix = card.x + 12f;
            float y = card.y + 8f;

            float maxWh = rv.EffectiveMaxBatteryWh;
            int battPct = maxWh > 1f ? Mathf.Clamp(Mathf.RoundToInt(rec.BatteryWh / maxWh * 100f), 0, 100) : 0;
            int pct = Mathf.Clamp(Mathf.RoundToInt(rec.ArcFurnaceMeltProgress * 100f), 0, 100);
            string activeName = rv.GetArcFurnaceActiveItemName();
            string shortActiveName = (!string.IsNullOrEmpty(activeName) && activeName.Length > 10)
                ? activeName.Substring(0, 9) + "…"
                : activeName;

            string statusTxt;
            GUIStyle statusStyle;
            if (!rec.ArcFurnaceRunning)
            {
                statusTxt = RvL10n.L($"电弧熔炉 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 已停炉", $"電弧熔爐 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 已停爐", $"Arc Furnace Lv.{lv} ({spd:0.#}x·{watts:0}W) · Stopped");
                statusStyle = _stBodySingle;
            }
            else if (rec.BatteryWh <= 1.0f)
            {
                statusTxt = RvL10n.L($"电弧熔炉 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 电池耗尽", $"電弧熔爐 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 電池耗盡", $"Arc Furnace Lv.{lv} ({spd:0.#}x·{watts:0}W) · Low Battery");
                statusStyle = _stBad;
            }
            else if (rv.IsArcFurnaceActiveNow && !string.IsNullOrEmpty(shortActiveName))
            {
                statusTxt = RvL10n.L($"电弧熔炉 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 冶炼: {shortActiveName}", $"電弧熔爐 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 冶煉: {shortActiveName}", $"Arc Furnace Lv.{lv} ({spd:0.#}x·{watts:0}W) · Smelting: {shortActiveName}");
                statusStyle = _stGood;
            }
            else
            {
                statusTxt = RvL10n.L($"电弧熔炉 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 通电待机", $"電弧熔爐 Lv.{lv} ({spd:0.#}x·{watts:0}W) · 通電待機", $"Arc Furnace Lv.{lv} ({spd:0.#}x·{watts:0}W) · Standby");
                statusStyle = _stBodySingle;
            }

            GUI.Label(new Rect(ix, y, iw - 158f, 22f), statusTxt, statusStyle);
            GUI.Label(new Rect(card.xMax - 164f, y, 152f, 22f),
                RvL10n.L($"蓄电 {battPct}% ({rec.BatteryWh:F0}Wh)", $"蓄電 {battPct}% ({rec.BatteryWh:F0}Wh)", $"Batt {battPct}% ({rec.BatteryWh:F0}Wh)"),
                _stSubRight);
            y += 22f;

            DrawProgressBar(new Rect(ix, y + 2f, iw - 54f, 16f), Mathf.Clamp01(rec.ArcFurnaceMeltProgress), rv.IsArcFurnaceActiveNow ? _stBarGreen : _stBarAmber);
            GUI.Label(new Rect(ix + iw - 48f, y, 48f, 20f), $"{pct}%", _stSubRight);
            y += 23f;

            float bw1 = (iw - 12f) * 0.28f;
            float bw2 = (iw - 12f) * 0.24f;
            float bw3 = iw - 12f - bw1 - bw2;

            if (GUI.Button(new Rect(ix, y, bw1, 28f),
                rec.ArcFurnaceRunning ? RvL10n.L("暂停停炉", "暫停停爐", "Pause Furnace") : RvL10n.L("通电启炉", "通電啟爐", "Start Furnace"),
                rec.ArcFurnaceRunning ? _stBtn : _stBtnPrimary))
            {
                ArmClickBlock(0.25f);
                rec.ArcFurnaceRunning = !rec.ArcFurnaceRunning;
                rv.RefreshArcFurnaceLivePanels(false);
                RvStatePersistence.SaveCurrentWorld();
            }

            if (GUI.Button(new Rect(ix + bw1 + 6f, y, bw2, 28f), RvL10n.L("熔炉配方", "熔爐配方", "Recipes"), _stBtn))
            {
                ArmClickBlock(0.30f);
                rv.OpenArcFurnaceCraftRecipes();
                return;
            }

            if (canUpgradeTier)
            {
                int nextLv = tier + 2;
                float nextSpd = RvCatalogAndAssets.GetArcFurnaceSpeedMultiplier(tier + 1);
                float nextWatts = RvCatalogAndAssets.GetArcFurnaceRatedWatts(tier + 1);
                string upgBtnText = freeBuild
                    ? RvL10n.L($"升级 Lv.{nextLv} ({nextSpd:0.#}x) [免费]", $"升級 Lv.{nextLv} ({nextSpd:0.#}x) [免費]", $"Upgrade Lv.{nextLv} ({nextSpd:0.#}x) [Free]")
                    : (canAffordNext
                        ? RvL10n.L($"升级 Lv.{nextLv} ({nextSpd:0.#}x · {nextWatts:0}W)", $"升級 Lv.{nextLv} ({nextSpd:0.#}x · {nextWatts:0}W)", $"Upgrade Lv.{nextLv} ({nextSpd:0.#}x)")
                        : RvL10n.L($"升 Lv.{nextLv} ({nextSpd:0.#}x) · 缺料", $"升 Lv.{nextLv} ({nextSpd:0.#}x) · 缺料", $"Lv.{nextLv} ({nextSpd:0.#}x) · Lack"));
                if (GUI.Button(new Rect(ix + bw1 + bw2 + 12f, y, bw3, 28f), upgBtnText, canAffordNext ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.30f);
                    rv.TryUpgradeArcFurnaceTier(player, out string upgMsg);
                    RvManager.ShowToast(upgMsg, canAffordNext);
                }
                y += 32f;

                GUI.Label(new Rect(ix, y, iw, costH), costFullText, costStyle);
            }
            else
            {
                if (GUI.Button(new Rect(ix + bw1 + bw2 + 12f, y, bw3, 28f),
                    RvL10n.L("已达极限 Lv.4 (10x 超频)", "已達極限 Lv.4 (10x 超頻)", "Max Lv.4 (10x Overclock)"), _stBtn))
                {
                    ArmClickBlock(0.25f);
                }
            }
        }
    }
}
