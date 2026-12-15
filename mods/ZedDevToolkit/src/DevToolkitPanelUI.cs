using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedDevToolkit
{
    internal static class DevToolkitPanelUI
    {
        public static bool IsPanelOpen { get; private set; }
        public static bool IsNetStressTabActive => _activeTab == 6;
        private static float _blockWorldInputUntil = -10f;
        private static float _suppressPlayerPanelUntil = -10f;

        private static int _activeTab = 0; // 0=状态战斗, 1=角色成长, 2=建造时间世界, 3=传送载具, 4=物品刷取, 5=模组测试, 6=联机压测
        private static Rect _panelRect = new Rect(0f, 0f, 820f, 586f);
        private static bool _panelPosInit;
        private static bool _draggingPanel;
        private static Vector2 _dragOffset;

        private static bool _badgeVisibleLastFrame;
        private static Rect _lastBadgeRect;

        // 模组测试收口页签状态
        private static string _selectedModKey = "";
        private static int _modGroupScrollIdx;
        private static int _modActionRowOffset;

        // 传送页面输入与滚动状态
        private static string _tpInputX = "0";
        private static string _tpInputY = "0";
        private static string _bookmarkNameInput = "";
        private static int _bookmarkScrollIdx;

        // 物品刷取器状态
        private static string _itemSearch = "";
        private static int _itemCatFilter = 0; // 0=全部,1=武器,2=弹药配件,3=食物医疗,4=装备容器,5=材料杂物,6=Mod新增
        private static int _itemGiveCount = 1;
        private static int _itemScrollIdx;
        private static string _lastSearchKey = "";
        private static int _lastCatKey = -1;
        private static int _lastCatalogCount = -1;
        private static readonly List<ItemCatalogEntry> _filteredItems = new List<ItemCatalogEntry>(512);

        // 样式资源（全 HideAndDontSave，零 GUI.DrawTexture，零 new RectOffset）
        private static bool _stylesInit;
        private static Font _uiFont;
        private static Texture2D _texBgDark;
        private static Texture2D _texBgCard;
        private static Texture2D _texBgHeader;
        private static Texture2D _texAmber;
        private static Texture2D _texBorder;
        private static Texture2D _texBtnNormal;
        private static Texture2D _texBtnHover;
        private static Texture2D _texBtnPrimary;
        private static Texture2D _texBtnGood;
        private static Texture2D _texBtnGoodHover;
        private static Texture2D _texBtnDanger;
        private static Texture2D _texBtnDangerHover;
        private static Texture2D _texInputBg;

        private static GUIStyle _stPanel;
        private static GUIStyle _stCard;
        private static GUIStyle _stHeader;
        private static GUIStyle _stAmberStrip;
        private static GUIStyle _stBorderLine;
        private static GUIStyle _stBtn;
        private static GUIStyle _stBtnSmall;
        private static GUIStyle _stBtnPrimary;
        private static GUIStyle _stBtnGood;
        private static GUIStyle _stBtnDanger;
        private static GUIStyle _stTitle;
        private static GUIStyle _stSub;
        private static GUIStyle _stSubWrap;
        private static GUIStyle _stBody;
        private static GUIStyle _stGoodText;
        private static GUIStyle _stAmberText;
        private static GUIStyle _stWarnText;
        private static GUIStyle _stTextField;

        public static void ArmClickBlock(float seconds = 0.28f)
        {
            float t = Time.unscaledTime + seconds;
            if (t > _blockWorldInputUntil) _blockWorldInputUntil = t;
        }

        public static void ArmTabSuppress(float seconds = 0.22f)
        {
            float t = Time.unscaledTime + seconds;
            if (t > _suppressPlayerPanelUntil) _suppressPlayerPanelUntil = t;
        }

        public static bool ShouldSuppressPlayerPanel()
        {
            return IsPanelOpen || Time.unscaledTime < _suppressPlayerPanelUntil;
        }

        public static bool ShouldBlockWorldInput()
        {
            if (DevIslandTeleport.IsSwitching) return true;
            if (IsPanelOpen) return true;
            if (Time.unscaledTime < _blockWorldInputUntil) return true;
            if (!_badgeVisibleLastFrame) return false;
            try
            {
                Vector3 mp = Input.mousePosition;
                Vector2 guiPos = new Vector2(mp.x, Screen.height - mp.y);
                return _lastBadgeRect.Contains(guiPos);
            }
            catch
            {
                return false;
            }
        }

        public static void SetPanelOpen(bool open)
        {
            if (IsPanelOpen == open) return;
            IsPanelOpen = open;
            _draggingPanel = false;
            if (open)
            {
                try
                {
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                    MouseController.InvalidateCursorCache();
                    var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
                    if (player != null)
                    {
                        Vector3 pos = player.transform.position;
                        _tpInputX = Mathf.RoundToInt(pos.x).ToString();
                        _tpInputY = Mathf.RoundToInt(pos.y).ToString();
                    }
                }
                catch { }
            }
            else
            {
                try
                {
                    GUIUtility.keyboardControl = 0;
                    MouseController.InvalidateCursorCache();
                }
                catch { }
            }
        }

        public static void MaintainCursorWhenOpen()
        {
            if (!IsPanelOpen) return;
            try
            {
                Cursor.visible = true;
                Cursor.lockState = CursorLockMode.None;
            }
            catch { }
        }

        public static void HandleHotkeys()
        {
            try
            {
                KeyCode toggleKey = ZedDevToolkitPlugin.CfgTogglePanelKey != null
                    ? ZedDevToolkitPlugin.CfgTogglePanelKey.Value
                    : KeyCode.F4;
                if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
                {
                    ArmClickBlock(0.30f);
                    SetPanelOpen(!IsPanelOpen);
                    return;
                }

                if (IsPanelOpen && Input.GetKeyDown(KeyCode.Escape))
                {
                    ArmClickBlock(0.30f);
                    ArmTabSuppress(0.22f);
                    SetPanelOpen(false);
                    return;
                }

                KeyCode healKey = ZedDevToolkitPlugin.CfgQuickHealKey != null
                    ? ZedDevToolkitPlugin.CfgQuickHealKey.Value
                    : KeyCode.None;
                if (healKey != KeyCode.None && Input.GetKeyDown(healKey))
                {
                    DevStateAndCombatPatches.FullRestorePlayer();
                }

                KeyCode godKey = ZedDevToolkitPlugin.CfgToggleGodKey != null
                    ? ZedDevToolkitPlugin.CfgToggleGodKey.Value
                    : KeyCode.None;
                if (godKey != KeyCode.None && Input.GetKeyDown(godKey))
                {
                    DevCheatState.GodMode = !DevCheatState.GodMode;
                    DevCheatState.Notify(DevCheatState.GodMode ? "角色无敌已开启" : "角色无敌已关闭");
                }
            }
            catch { }
        }

        public static void OnDestroyed()
        {
            IsPanelOpen = false;
            _badgeVisibleLastFrame = false;
        }

        private static Texture2D MakeSolidTex(Color c)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            t.hideFlags = HideFlags.HideAndDontSave;
            var cols = new Color[4] { c, c, c, c };
            t.SetPixels(cols);
            t.Apply();
            return t;
        }

        private static Font ResolveGameFont()
        {
            try
            {
                Font f = ToolSelectPanel.GetFont();
                if (f != null) return f;
            }
            catch { }
            try
            {
                Font os = Font.CreateDynamicFontFromOSFont(new string[] { "Microsoft YaHei", "SimHei", "SimSun" }, 14);
                if (os != null) return os;
            }
            catch { }
            return null;
        }

        private static void EnsureStyles()
        {
            if (_stylesInit && _uiFont == null)
            {
                Font retry = ResolveGameFont();
                if (retry != null)
                {
                    _uiFont = retry;
                    ApplyFontToAllStyles(retry);
                }
            }
            if (_stylesInit) return;
            _stylesInit = true;

            _uiFont = ResolveGameFont();
            Font f = _uiFont != null ? _uiFont : GUI.skin.font;

            _texBgDark = MakeSolidTex(new Color(0.075f, 0.075f, 0.078f, 0.96f));     // #131314
            _texBgCard = MakeSolidTex(new Color(0.110f, 0.114f, 0.125f, 0.96f));     // #1C1D20
            _texBgHeader = MakeSolidTex(new Color(0.094f, 0.098f, 0.110f, 0.98f));   // #18191C
            _texAmber = MakeSolidTex(new Color(0.851f, 0.502f, 0.161f, 1.00f));      // #D98029
            _texBorder = MakeSolidTex(new Color(0.28f, 0.29f, 0.32f, 1.00f));
            _texBtnNormal = MakeSolidTex(new Color(0.165f, 0.173f, 0.192f, 1.00f));
            _texBtnHover = MakeSolidTex(new Color(0.25f, 0.26f, 0.29f, 1.00f));
            _texBtnPrimary = MakeSolidTex(new Color(0.68f, 0.38f, 0.11f, 1.00f));
            _texBtnGood = MakeSolidTex(new Color(0.18f, 0.44f, 0.24f, 1.00f));
            _texBtnGoodHover = MakeSolidTex(new Color(0.24f, 0.56f, 0.31f, 1.00f));
            _texBtnDanger = MakeSolidTex(new Color(0.55f, 0.17f, 0.16f, 1.00f));
            _texBtnDangerHover = MakeSolidTex(new Color(0.70f, 0.23f, 0.21f, 1.00f));
            _texInputBg = MakeSolidTex(new Color(0.05f, 0.052f, 0.058f, 1.00f));

            _stPanel = new GUIStyle(GUI.skin.box);
            _stPanel.normal.background = _texBgDark;

            _stCard = new GUIStyle(GUI.skin.box);
            _stCard.normal.background = _texBgCard;

            _stHeader = new GUIStyle(GUI.skin.box);
            _stHeader.normal.background = _texBgHeader;

            _stAmberStrip = new GUIStyle(GUI.skin.box);
            _stAmberStrip.normal.background = _texAmber;

            _stBorderLine = new GUIStyle(GUI.skin.box);
            _stBorderLine.normal.background = _texBorder;

            _stBtn = new GUIStyle(GUI.skin.button);
            _stBtn.normal.background = _texBtnNormal;
            _stBtn.hover.background = _texBtnHover;
            _stBtn.active.background = _texAmber;
            _stBtn.normal.textColor = new Color(0.92f, 0.91f, 0.89f, 1f);
            _stBtn.hover.textColor = Color.white;
            _stBtn.fontSize = 13;

            _stBtnSmall = new GUIStyle(_stBtn);
            _stBtnSmall.fontSize = 11;

            _stBtnPrimary = new GUIStyle(_stBtn);
            _stBtnPrimary.normal.background = _texBtnPrimary;
            _stBtnPrimary.hover.background = _texAmber;
            _stBtnPrimary.normal.textColor = new Color(1f, 0.97f, 0.92f, 1f);

            _stBtnGood = new GUIStyle(_stBtn);
            _stBtnGood.normal.background = _texBtnGood;
            _stBtnGood.hover.background = _texBtnGoodHover;
            _stBtnGood.normal.textColor = new Color(0.92f, 1f, 0.93f, 1f);

            _stBtnDanger = new GUIStyle(_stBtn);
            _stBtnDanger.normal.background = _texBtnDanger;
            _stBtnDanger.hover.background = _texBtnDangerHover;
            _stBtnDanger.normal.textColor = new Color(1f, 0.90f, 0.90f, 1f);

            _stTitle = new GUIStyle(GUI.skin.label);
            _stTitle.fontSize = 15;
            _stTitle.normal.textColor = new Color(0.96f, 0.92f, 0.85f, 1f);
            _stTitle.alignment = TextAnchor.MiddleLeft;

            _stBody = new GUIStyle(GUI.skin.label);
            _stBody.fontSize = 13;
            _stBody.normal.textColor = new Color(0.88f, 0.87f, 0.85f, 1f);
            _stBody.alignment = TextAnchor.MiddleLeft;

            _stSub = new GUIStyle(GUI.skin.label);
            _stSub.fontSize = 11;
            _stSub.normal.textColor = new Color(0.65f, 0.66f, 0.69f, 1f);
            _stSub.alignment = TextAnchor.MiddleLeft;

            _stSubWrap = new GUIStyle(_stSub);
            _stSubWrap.wordWrap = true;
            _stSubWrap.alignment = TextAnchor.UpperLeft;

            _stGoodText = new GUIStyle(_stBody);
            _stGoodText.normal.textColor = new Color(0.46f, 0.86f, 0.54f, 1f);

            _stAmberText = new GUIStyle(_stBody);
            _stAmberText.normal.textColor = new Color(0.95f, 0.66f, 0.28f, 1f);

            _stWarnText = new GUIStyle(_stBody);
            _stWarnText.normal.textColor = new Color(0.96f, 0.44f, 0.38f, 1f);

            _stTextField = new GUIStyle(GUI.skin.textField);
            _stTextField.normal.background = _texInputBg;
            _stTextField.focused.background = _texBgHeader;
            _stTextField.normal.textColor = Color.white;
            _stTextField.focused.textColor = Color.white;
            _stTextField.fontSize = 13;
            _stTextField.alignment = TextAnchor.MiddleLeft;

            ApplyFontToAllStyles(f);
        }

        private static void ApplyFontToAllStyles(Font f)
        {
            if (f == null) return;
            _stBtn.font = f;
            _stBtnSmall.font = f;
            _stBtnPrimary.font = f;
            _stBtnGood.font = f;
            _stBtnDanger.font = f;
            _stTitle.font = f;
            _stBody.font = f;
            _stSub.font = f;
            _stSubWrap.font = f;
            _stGoodText.font = f;
            _stAmberText.font = f;
            _stWarnText.font = f;
            _stTextField.font = f;
        }

        private static void DrawFilledBox(Rect r, GUIStyle st)
        {
            GUI.Box(r, GUIContent.none, st);
        }

        private static void DrawOutlinedCard(Rect r)
        {
            DrawFilledBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _stBorderLine);
            DrawFilledBox(r, _stCard);
        }

        public static void DrawGUI()
        {
            if (DevIslandTeleport.IsSwitching)
            {
                _badgeVisibleLastFrame = false;
                EnsureStyles();
                DrawIslandSwitchBanner();
                return;
            }

            bool shouldShowCorner = DevCheatState.ShowCornerBadge && !IsPanelOpen;
            if (!IsPanelOpen && !shouldShowCorner)
            {
                _badgeVisibleLastFrame = false;
                return;
            }

            // 仅在游戏世界内显示迷你角标，避免污染主菜单画面（主面板通过 F4 随时可看）
            if (!IsPanelOpen)
            {
                if (GameController.instance == null || GameController.instance.playerCharacter == null)
                {
                    _badgeVisibleLastFrame = false;
                    return;
                }
                var pda = PDAPanel._instance;
                if (pda != null && pda.gameObject != null && pda.gameObject.activeInHierarchy)
                {
                    _badgeVisibleLastFrame = false;
                    return;
                }
                EnsureStyles();
                DrawCornerBadge();
                return;
            }

            _badgeVisibleLastFrame = false;

            // 铁律 #26: 窗口开启时第一优先处理 Esc / Tab 干净关闭且绝不误弹背包
            var ev = Event.current;
            if (ev != null && ev.type == EventType.KeyDown &&
                (ev.keyCode == KeyCode.Tab || ev.character == '\t' || ev.keyCode == KeyCode.Escape))
            {
                GUIUtility.keyboardControl = 0;
                ArmClickBlock(0.28f);
                ArmTabSuppress(0.24f);
                SetPanelOpen(false);
                ev.Use();
                return;
            }

            EnsureStyles();
            DrawMainPanel(ev);
        }

        private static void DrawCornerBadge()
        {
            string summary = DevCheatState.GetActiveCheatSummary();
            bool hasActive = !string.Equals(summary, "未开启测试项", StringComparison.Ordinal);
            string keyLabel = ZedDevToolkitPlugin.CfgTogglePanelKey != null
                ? ZedDevToolkitPlugin.CfgTogglePanelKey.Value.ToString()
                : "F4";
            string text = hasActive ? $"[{keyLabel} 调试台] {summary}" : $"[{keyLabel} 测试调试台]";
            float w = Mathf.Clamp(text.Length * 9f + 26f, 128f, 380f);
            Rect r = new Rect(14f, 110f, w, 26f);
            _lastBadgeRect = r;
            _badgeVisibleLastFrame = true;

            DrawFilledBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _stBorderLine);
            if (GUI.Button(r, text, hasActive ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                SetPanelOpen(true);
            }
        }

        private static void DrawIslandSwitchBanner()
        {
            float w = Mathf.Min(460f, Screen.width - 40f);
            float h = 58f;
            Rect r = new Rect((Screen.width - w) * 0.5f, 34f, w, h);
            DrawFilledBox(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), _stBorderLine);
            DrawFilledBox(r, _stPanel);
            DrawFilledBox(new Rect(r.x + 2f, r.y + 2f, 4f, r.height - 4f), _stAmberStrip);
            string status = string.IsNullOrEmpty(DevIslandTeleport.StatusText)
                ? "正在跨岛传送中..."
                : DevIslandTeleport.StatusText;
            GUI.Label(new Rect(r.x + 14f, r.y + 6f, r.width - 24f, 24f), status, _stAmberText);
            GUI.Label(new Rect(r.x + 14f, r.y + 30f, r.width - 24f, 20f), "请稍候，地图与区块就绪后将自动恢复操作", _stSub);
        }

        private static void DrawMainPanel(Event ev)
        {
            float pw = Mathf.Min(820f, Screen.width - 36f);
            float ph = Mathf.Min(586f, Screen.height - 36f);
            if (!_panelPosInit)
            {
                _panelPosInit = true;
                _panelRect = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
            }
            _panelRect.width = pw;
            _panelRect.height = ph;
            _panelRect.x = Mathf.Clamp(_panelRect.x, 8f, Mathf.Max(8f, Screen.width - pw - 8f));
            _panelRect.y = Mathf.Clamp(_panelRect.y, 8f, Mathf.Max(8f, Screen.height - ph - 8f));

            Rect px = _panelRect;
            Rect headerRect = new Rect(px.x + 2f, px.y + 2f, px.width - 4f, 38f);
            Rect closeBtnRect = new Rect(px.xMax - 92f, px.y + 8f, 82f, 26f);
            Rect resetBtnRect = new Rect(px.xMax - 196f, px.y + 8f, 96f, 26f);

            // 标题栏拖拽处理
            if (ev != null)
            {
                if (ev.type == EventType.MouseDown && ev.button == 0 &&
                    headerRect.Contains(ev.mousePosition) &&
                    !closeBtnRect.Contains(ev.mousePosition) &&
                    !resetBtnRect.Contains(ev.mousePosition))
                {
                    _draggingPanel = true;
                    _dragOffset = ev.mousePosition - new Vector2(_panelRect.x, _panelRect.y);
                    ArmClickBlock(0.25f);
                    ev.Use();
                }
                else if (ev.type == EventType.MouseDrag && _draggingPanel)
                {
                    _panelRect.x = ev.mousePosition.x - _dragOffset.x;
                    _panelRect.y = ev.mousePosition.y - _dragOffset.y;
                    _panelRect.x = Mathf.Clamp(_panelRect.x, 8f, Mathf.Max(8f, Screen.width - pw - 8f));
                    _panelRect.y = Mathf.Clamp(_panelRect.y, 8f, Mathf.Max(8f, Screen.height - ph - 8f));
                    px = _panelRect;
                    ev.Use();
                }
                else if (ev.type == EventType.MouseUp && _draggingPanel)
                {
                    _draggingPanel = false;
                    ArmClickBlock(0.25f);
                    ev.Use();
                }
            }

            // 外框与底板
            DrawFilledBox(new Rect(px.x - 1f, px.y - 1f, px.width + 2f, px.height + 2f), _stBorderLine);
            DrawFilledBox(px, _stPanel);
            DrawFilledBox(new Rect(px.x + 2f, px.y + 2f, px.width - 4f, 38f), _stHeader);
            DrawFilledBox(new Rect(px.x + 2f, px.y + 2f, 4f, 38f), _stAmberStrip);

            GUI.Label(new Rect(px.x + 14f, px.y + 4f, 260f, 34f), "废土测试调试台 / ZedDevToolkit", _stTitle);
            GUI.Label(new Rect(px.x + 276f, px.y + 6f, 290f, 30f), "拖拽标题移动 · Esc / Tab 关闭", _stSub);

            if (GUI.Button(resetBtnRect, "关闭全部开关", _stBtnDanger))
            {
                ArmClickBlock(0.28f);
                DevCheatState.DisableAllCheats();
            }
            if (GUI.Button(closeBtnRect, "关闭", _stBtn))
            {
                ArmClickBlock(0.30f);
                ArmTabSuppress(0.22f);
                SetPanelOpen(false);
                return;
            }

            // 顶部急救快捷栏
            Rect quickRect = new Rect(px.x + 10f, px.y + 46f, px.width - 20f, 38f);
            DrawOutlinedCard(quickRect);
            float qbw = (quickRect.width - 30f) * 0.25f;
            if (GUI.Button(new Rect(quickRect.x + 6f, quickRect.y + 5f, qbw, 28f), "一键回满全状态", _stBtnGood))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.FullRestorePlayer();
            }
            if (GUI.Button(new Rect(quickRect.x + 12f + qbw, quickRect.y + 5f, qbw, 28f),
                DevCheatState.GodMode ? "角色无敌: [开]" : "角色无敌: [关]",
                DevCheatState.GodMode ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.GodMode = !DevCheatState.GodMode;
                DevCheatState.Notify(DevCheatState.GodMode ? "角色无敌已开启" : "角色无敌已关闭");
            }
            int histCnt = DevCheatState.HistoryCount;
            if (GUI.Button(new Rect(quickRect.x + 18f + qbw * 2f, quickRect.y + 5f, qbw, 28f),
                histCnt > 0 ? $"返回传送前 ({histCnt})" : "返回传送前 (无)",
                histCnt > 0 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevMapTeleportPatches.TeleportBackToPrevious();
            }
            if (GUI.Button(new Rect(quickRect.x + 24f + qbw * 3f, quickRect.y + 5f, qbw, 28f), "清周围敌怪与尸潮", _stBtnDanger))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.ClearNearbyHostileEnemies(120f);
            }

            // 页签导航栏
            string[] tabNames = { "状态与战斗", "角色与成长", "建造/时间/世界", "传送与载具", "物品刷取器", "模组测试", "联机压测" };
            float tabY = px.y + 92f;
            float tabW = (px.width - 20f - 36f) / 7f;
            for (int i = 0; i < 7; i++)
            {
                Rect tr = new Rect(px.x + 10f + i * (tabW + 6f), tabY, tabW, 28f);
                if (GUI.Button(tr, tabNames[i], _activeTab == i ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    GUIUtility.keyboardControl = 0;
                    _activeTab = i;
                }
            }

            // 主内容区
            Rect bodyRect = new Rect(px.x + 10f, tabY + 34f, px.width - 20f, px.height - (tabY - px.y) - 70f);
            DrawOutlinedCard(bodyRect);

            if (_activeTab == 0) DrawTabStateAndCombat(bodyRect);
            else if (_activeTab == 1) DrawTabCharacterAndGrowth(bodyRect);
            else if (_activeTab == 2) DrawTabBuildTimeWorld(bodyRect);
            else if (_activeTab == 3) DrawTabTeleportAndVehicle(bodyRect, ev);
            else if (_activeTab == 4) DrawTabItemSpawner(bodyRect, ev);
            else if (_activeTab == 5) DrawTabModTests(bodyRect, ev);
            else DrawTabNetStress(bodyRect);

            // 底部提示栏
            Rect footRect = new Rect(px.x + 10f, px.yMax - 30f, px.width - 20f, 22f);
            DrawFilledBox(footRect, _stHeader);
            if (!string.IsNullOrEmpty(DevCheatState.ToastMessage) && Time.unscaledTime < DevCheatState.ToastUntil)
            {
                GUI.Label(new Rect(footRect.x + 8f, footRect.y + 1f, footRect.width - 16f, 20f),
                    "提示: " + DevCheatState.ToastMessage, _stAmberText);
            }
            else
            {
                GUI.Label(new Rect(footRect.x + 8f, footRect.y + 1f, footRect.width - 16f, 20f),
                    "大地图按住 Shift + 鼠标左键即可秒传到目标位置（支持带车传送）", _stSub);
            }

            // 窗口内点击兜底吃掉剩余输入，避免穿透到场景
            if (ev != null && px.Contains(ev.mousePosition) &&
                (ev.type == EventType.MouseDown || ev.type == EventType.MouseUp || ev.type == EventType.ScrollWheel))
            {
                ArmClickBlock(0.26f);
            }
        }

        // ==================== Tab 0: 状态与战斗 ====================

        private static void DrawTabStateAndCombat(Rect area)
        {
            float colW = (area.width - 24f) * 0.5f;
            float lx = area.x + 8f;
            float rx = area.x + 16f + colW;
            float yL = area.y + 8f;
            float yR = area.y + 8f;
            float rowH = 42f;

            DrawToggleRow(new Rect(lx, yL, colW, 38f), "角色无敌模式", "免疫伤害、流血、摔伤与负面 Buff 扣血",
                DevCheatState.GodMode, v => { DevCheatState.GodMode = v; DevCheatState.Notify(v ? "角色无敌已开启" : "角色无敌已关闭"); });
            yL += rowH;

            DrawToggleRow(new Rect(lx, yL, colW, 38f), "状态锁定满值", "持续维持满血/饥饿/水分/精力/理智/零辐射",
                DevCheatState.LockVitals, v => { DevCheatState.LockVitals = v; if (v) DevStateAndCombatPatches.FullRestorePlayer(); });
            yL += rowH;

            DrawToggleRow(new Rect(lx, yL, colW, 38f), "无限体力与耐力", "奔跑、挥砍、翻滚与采集不耗体力精力",
                DevCheatState.InfiniteStamina, v => { DevCheatState.InfiniteStamina = v; });
            yL += rowH;

            DrawToggleRow(new Rect(lx, yL, colW, 38f), "零负重惩罚", "物品栏负载恒定按 0kg 计算，永不超重",
                DevCheatState.NoOverweight, v => { DevCheatState.NoOverweight = v; });
            yL += rowH;

            // 移速倍率卡片
            Rect spdRect = new Rect(lx, yL, colW, 56f);
            DrawFilledBox(spdRect, _stHeader);
            GUI.Label(new Rect(spdRect.x + 8f, spdRect.y + 2f, spdRect.width - 16f, 20f),
                $"角色移动速度倍率：{DevCheatState.MoveSpeedMultiplier:0.0}x", _stBody);
            float[] spdOpts = { 1.0f, 1.5f, 2.0f, 3.0f, 5.0f };
            float sbw = (spdRect.width - 16f - 16f) / spdOpts.Length;
            for (int i = 0; i < spdOpts.Length; i++)
            {
                float s = spdOpts[i];
                bool sel = Mathf.Abs(DevCheatState.MoveSpeedMultiplier - s) < 0.05f;
                if (GUI.Button(new Rect(spdRect.x + 8f + i * (sbw + 4f), spdRect.y + 25f, sbw, 24f),
                    $"{s:0.#}x", sel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    DevCheatState.MoveSpeedMultiplier = s;
                }
            }
            yL += 62f;

            // 实况状态显示卡
            Rect statRect = new Rect(lx, yL, colW, Mathf.Max(60f, area.yMax - yL - 8f));
            DrawFilledBox(statRect, _stHeader);
            var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
            if (player != null && player.characterData != null && player.characterData.characterStatusData != null)
            {
                var st = player.characterData.characterStatusData;
                Vector3 p = player.transform.position;
                GUI.Label(new Rect(statRect.x + 8f, statRect.y + 6f, statRect.width - 16f, 20f),
                    $"当前坐标: ({p.x:F1}, {p.y:F1})  楼层 Z={MapController.instance?.currentZLevel ?? 0}", _stAmberText);
                GUI.Label(new Rect(statRect.x + 8f, statRect.y + 28f, statRect.width - 16f, 20f),
                    $"HP: {st.hp:F0}/{st.maxhp:F0}  体力: {st.energy:F0}/{st.maxEnergy:F0}  精神: {st.fatigue:F0}/{st.maxFatigue:F0}", _stBody);
                GUI.Label(new Rect(statRect.x + 8f, statRect.y + 48f, statRect.width - 16f, 20f),
                    $"饱食: {st.hunger:F0}  水分: {st.thirst:F0}  理智: {st.sanity:F0}  辐射: {st.radiationDose:F1}", _stSub);
            }
            else
            {
                GUI.Label(new Rect(statRect.x + 8f, statRect.y + 16f, statRect.width - 16f, 22f),
                    "尚未进入游戏世界，进入存档后自动显示实时状态", _stSub);
            }

            // 右列
            DrawToggleRow(new Rect(rx, yR, colW, 38f), "载具无敌护盾", "玩家驾驶的任何载具免疫全部撞击与枪火伤害",
                DevCheatState.VehicleGodMode, v => { DevCheatState.VehicleGodMode = v; });
            yR += rowH;

            DrawToggleRow(new Rect(rx, yR, colW, 38f), "丧尸/敌对隐身", "AI 索敌与听觉侦测自动忽略玩家（适合安全巡图）",
                DevCheatState.StealthMode, v => { DevCheatState.StealthMode = v; });
            yR += rowH;

            DrawToggleRow(new Rect(rx, yR, colW, 38f), "一击必杀（秒怪）", "对一切敌对目标造成的伤害直接提升至 999,999",
                DevCheatState.OneHitKill, v => { DevCheatState.OneHitKill = v; });
            yR += rowH;

            DrawToggleRow(new Rect(rx, yR, colW, 38f), "无限弹药与防卡弹", "远程枪械/弓弩射击不耗弹药且绝不故障卡弹",
                DevCheatState.InfiniteAmmo, v => { DevCheatState.InfiniteAmmo = v; });
            yR += rowH;

            DrawToggleRow(new Rect(rx, yR, colW, 38f), "装备武器零耐久损耗", "武器、防具、工具使用及受击不掉耐久度",
                DevCheatState.NoDurabilityLoss, v => { DevCheatState.NoDurabilityLoss = v; });
            yR += rowH;

            // 玩家伤害倍率卡片
            Rect dmgRect = new Rect(rx, yR, colW, 56f);
            DrawFilledBox(dmgRect, _stHeader);
            GUI.Label(new Rect(dmgRect.x + 8f, dmgRect.y + 2f, dmgRect.width - 16f, 20f),
                $"玩家伤害倍率（未开秒杀时生效）：{DevCheatState.DamageMultiplier:0.0}x", _stBody);
            float[] dmgOpts = { 1f, 2f, 5f, 10f, 50f };
            float dbw = (dmgRect.width - 16f - 16f) / dmgOpts.Length;
            for (int i = 0; i < dmgOpts.Length; i++)
            {
                float d = dmgOpts[i];
                bool sel = Mathf.Abs(DevCheatState.DamageMultiplier - d) < 0.05f;
                if (GUI.Button(new Rect(dmgRect.x + 8f + i * (dbw + 4f), dmgRect.y + 25f, dbw, 24f),
                    $"{d:0.#}x", sel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    DevCheatState.DamageMultiplier = d;
                }
            }
        }

        // ==================== Tab 1: 角色与成长 ====================

        private static void DrawTabCharacterAndGrowth(Rect area)
        {
            float colW = (area.width - 24f) * 0.5f;
            float lx = area.x + 8f;
            float rx = area.x + 16f + colW;
            float y = area.y + 10f;

            // 左侧：点数与资源发放
            Rect pBox = new Rect(lx, y, colW, 250f);
            DrawFilledBox(pBox, _stHeader);
            GUI.Label(new Rect(pBox.x + 10f, pBox.y + 6f, pBox.width - 20f, 22f), "角色点数与资金快速发放", _stAmberText);

            DrawActionRow(new Rect(pBox.x + 8f, pBox.y + 34f, pBox.width - 16f, 36f), "属性点",
                "+5", () => DevStateAndCombatPatches.AddPlayerPoints(5, 0, 0),
                "+50", () => DevStateAndCombatPatches.AddPlayerPoints(50, 0, 0));

            DrawActionRow(new Rect(pBox.x + 8f, pBox.y + 76f, pBox.width - 16f, 36f), "技能点",
                "+5", () => DevStateAndCombatPatches.AddPlayerPoints(0, 5, 0),
                "+50", () => DevStateAndCombatPatches.AddPlayerPoints(0, 50, 0));

            DrawActionRow(new Rect(pBox.x + 8f, pBox.y + 118f, pBox.width - 16f, 36f), "专长/天赋点",
                "+5", () => DevStateAndCombatPatches.AddPlayerPoints(0, 0, 5),
                "+50", () => DevStateAndCombatPatches.AddPlayerPoints(0, 0, 50));

            DrawActionRow(new Rect(pBox.x + 8f, pBox.y + 160f, pBox.width - 16f, 36f), "科技研究点",
                "+100", () => DevStateAndCombatPatches.AddResearchPoints(100f),
                "+1000", () => DevStateAndCombatPatches.AddResearchPoints(1000f));

            DrawActionRow(new Rect(pBox.x + 8f, pBox.y + 202f, pBox.width - 16f, 36f), "交易资金",
                "+1000", () => DevStateAndCombatPatches.AddCurrency(1000f),
                "+50000", () => DevStateAndCombatPatches.AddCurrency(50000f));

            // 右侧：解锁与快速测试配装
            Rect uBox = new Rect(rx, y, colW, 250f);
            DrawFilledBox(uBox, _stHeader);
            GUI.Label(new Rect(uBox.x + 10f, uBox.y + 6f, uBox.width - 20f, 22f), "图鉴解锁与测试套装", _stAmberText);

            float bw = uBox.width - 20f;
            if (GUI.Button(new Rect(uBox.x + 10f, uBox.y + 38f, bw, 34f), "一键解锁全部制作配方与建筑蓝图", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.UnlockAllRecipesAndBuildings();
            }
            if (GUI.Button(new Rect(uBox.x + 10f, uBox.y + 82f, bw, 34f), "一键大幅提升全部基础技能等级", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.BoostAllSkillsExp();
            }
            if (GUI.Button(new Rect(uBox.x + 10f, uBox.y + 126f, bw, 34f), "一键穿戴全套测试外骨骼（含满燃料）", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.EquipTestExoskeleton();
            }
            if (GUI.Button(new Rect(uBox.x + 10f, uBox.y + 170f, bw, 34f), "一键穿戴全套巨蜥装备（含斗篷背包牙刃）", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.EquipTestLizardSuit();
            }
            GUI.Label(new Rect(uBox.x + 10f, uBox.y + 214f, bw, 28f),
                "提示：换装外骨骼/巨蜥时，原有旧装备会自动放回背包或落在脚边。", _stSub);

            // 下半部分：技能当前汇总提示
            Rect infoBox = new Rect(lx, y + 262f, area.width - 16f, Mathf.Max(80f, area.yMax - (y + 262f) - 10f));
            DrawFilledBox(infoBox, _stHeader);
            var cd = GameController.instance?.playerCharacter?.characterData;
            if (cd != null)
            {
                var gd = GameController.instance?.gameData;
                GUI.Label(new Rect(infoBox.x + 10f, infoBox.y + 10f, infoBox.width - 20f, 22f),
                    $"当前余量 -> 属性点: {cd.characterAttrPoint}  |  技能点: {cd.characterSkillPoint}  |  专长点: {cd.characterPerkPoint}  |  资金: {cd.currency:F0}  |  研究点: {(gd != null ? gd.researchPoint_remaining : 0f):F0}",
                    _stBody);
                GUI.Label(new Rect(infoBox.x + 10f, infoBox.y + 38f, infoBox.width - 20f, 22f),
                    $"已解锁配方数: {cd.unlockedCraftItems?.Count ?? 0}  |  已解锁建筑数: {cd.unlockedTerrainObjects?.Count ?? 0}",
                    _stSub);
            }
            else
            {
                GUI.Label(new Rect(infoBox.x + 10f, infoBox.y + 16f, infoBox.width - 20f, 22f),
                    "进入存档后可实时查看角色点数与解锁数量。", _stSub);
            }
        }

        // ==================== Tab 2: 建造、时间与世界 ====================

        private static void DrawTabBuildTimeWorld(Rect area)
        {
            float colW = (area.width - 24f) * 0.5f;
            float lx = area.x + 8f;
            float rx = area.x + 16f + colW;
            float yL = area.y + 8f;
            float yR = area.y + 8f;

            // 左列：建造与制作 + 天气 + 清理
            DrawToggleRow(new Rect(lx, yL, colW, 38f), "免费建造", "无视建筑材料放置蓝图，投入阶段自动免费补齐",
                DevCheatState.FreeBuild, v => { DevCheatState.FreeBuild = v; });
            yL += 42f;

            DrawToggleRow(new Rect(lx, yL, colW, 38f), "秒建完工", "按 F 开始建造瞬间直接完成建筑落地",
                DevCheatState.InstantBuild, v => { DevCheatState.InstantBuild = v; });
            yL += 42f;

            DrawToggleRow(new Rect(lx, yL, colW, 38f), "秒制作完工", "手搓与工作台队列一启动立即秒出成品",
                DevCheatState.InstantCraft, v => { DevCheatState.InstantCraft = v; });
            yL += 42f;

            if (GUI.Button(new Rect(lx, yL, colW, 30f), "一键补齐当前打开工作台所选配方材料", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevBuildCraftWorldPatches.SupplyCurrentCraftMaterials();
            }
            yL += 36f;

            // 世界地图视野 + 天气卡
            DrawToggleRow(new Rect(lx, yL, colW, 38f), "全图无迷雾测试视野", "按 M 看全岛地形与地标（纯内存，关闭即恢复原进度）",
                DevCheatState.RevealFullMap, v => { DevBuildCraftWorldPatches.SetFullMapReveal(v); });
            yL += 44f;

            Rect wBox = new Rect(lx, yL, colW, 86f);
            DrawFilledBox(wBox, _stHeader);
            GUI.Label(new Rect(wBox.x + 8f, wBox.y + 4f, wBox.width - 16f, 20f), "天气调控", _stAmberText);
            float wbw = (wBox.width - 24f) / 3f;
            if (GUI.Button(new Rect(wBox.x + 6f, wBox.y + 28f, wbw, 24f), "晴天", _stBtnGood))
            {
                ArmClickBlock(0.28f);
                DevBuildCraftWorldPatches.SetWeatherMode(0);
            }
            if (GUI.Button(new Rect(wBox.x + 12f + wbw, wBox.y + 28f, wbw, 24f), "降雨", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevBuildCraftWorldPatches.SetWeatherMode(1);
            }
            if (GUI.Button(new Rect(wBox.x + 18f + wbw * 2f, wBox.y + 28f, wbw, 24f), "血雨", _stBtnDanger))
            {
                ArmClickBlock(0.28f);
                DevBuildCraftWorldPatches.SetWeatherMode(2);
            }
            if (GUI.Button(new Rect(wBox.x + 6f, wBox.y + 56f, wBox.width - 12f, 24f),
                DevCheatState.LockClearWeather ? "锁定永久晴天: [开]" : "锁定永久晴天: [关]",
                DevCheatState.LockClearWeather ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.LockClearWeather = !DevCheatState.LockClearWeather;
                if (DevCheatState.LockClearWeather) DevBuildCraftWorldPatches.SetWeatherMode(0);
            }

            // 右列：时间控制 + 环境清理
            DrawToggleRow(new Rect(rx, yR, colW, 38f), "冻结游戏世界时间", "定格昼夜光照与饥饿/腐败时间流动",
                DevCheatState.FreezeTime, v => { DevCheatState.FreezeTime = v; });
            yR += 44f;

            Rect tBox = new Rect(rx, yR, colW, 136f);
            DrawFilledBox(tBox, _stHeader);
            var gd = GameController.instance?.gameData;
            string clockStr = gd != null ? $"第 {(int)Mathf.Floor(gd.inGameTime) + 1} 天  {DevBuildCraftWorldPatches.GetFormattedClock(gd.inGameTime)}" : "未进入世界";
            GUI.Label(new Rect(tBox.x + 8f, tBox.y + 4f, tBox.width - 16f, 20f), $"时间调整（当前: {clockStr}）", _stAmberText);

            float tbw4 = (tBox.width - 24f) * 0.25f;
            if (GUI.Button(new Rect(tBox.x + 6f, tBox.y + 28f, tbw4, 24f), "+1 小时", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.StepTimeHours(1f); }
            if (GUI.Button(new Rect(tBox.x + 10f + tbw4, tBox.y + 28f, tbw4, 24f), "+6 小时", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.StepTimeHours(6f); }
            if (GUI.Button(new Rect(tBox.x + 14f + tbw4 * 2f, tBox.y + 28f, tbw4, 24f), "+12 小时", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.StepTimeHours(12f); }
            if (GUI.Button(new Rect(tBox.x + 18f + tbw4 * 3f, tBox.y + 28f, tbw4, 24f), "+1 天", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.StepTimeHours(24f); }

            if (GUI.Button(new Rect(tBox.x + 6f, tBox.y + 56f, tbw4, 24f), "黎明 06:00", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.SetTimeOfDay(0.25f); }
            if (GUI.Button(new Rect(tBox.x + 10f + tbw4, tBox.y + 56f, tbw4, 24f), "正午 12:00", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.SetTimeOfDay(0.50f); }
            if (GUI.Button(new Rect(tBox.x + 14f + tbw4 * 2f, tBox.y + 56f, tbw4, 24f), "黄昏 18:00", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.SetTimeOfDay(0.75f); }
            if (GUI.Button(new Rect(tBox.x + 18f + tbw4 * 3f, tBox.y + 56f, tbw4, 24f), "午夜 00:00", _stBtn)) { ArmClickBlock(0.28f); DevBuildCraftWorldPatches.SetTimeOfDay(0.00f); }

            GUI.Label(new Rect(tBox.x + 8f, tBox.y + 84f, tBox.width - 16f, 20f), $"游戏引擎倍速（当前: {Time.timeScale:0.#}x）", _stSub);
            float[] scales = { 0.5f, 1.0f, 2.0f, 4.0f };
            for (int i = 0; i < scales.Length; i++)
            {
                float sc = scales[i];
                bool cur = Mathf.Abs(Time.timeScale - sc) < 0.08f;
                if (GUI.Button(new Rect(tBox.x + 6f + i * (tbw4 + 4f), tBox.y + 106f, tbw4, 24f), $"{sc:0.#}x", cur ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    if (GameController.instance != null) GameController.instance.SetTimeScale(sc);
                }
            }
            yR += 144f;

            // 环境清理卡
            Rect cBox = new Rect(rx, yR, colW, 130f);
            DrawFilledBox(cBox, _stHeader);
            GUI.Label(new Rect(cBox.x + 8f, cBox.y + 4f, cBox.width - 16f, 20f), "实机测试场清理工具", _stAmberText);
            float cbw = (cBox.width - 18f) * 0.5f;
            if (GUI.Button(new Rect(cBox.x + 6f, cBox.y + 30f, cbw, 28f), "清周围 120m 敌怪", _stBtnDanger))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.ClearNearbyHostileEnemies(120f);
            }
            if (GUI.Button(new Rect(cBox.x + 12f + cbw, cBox.y + 30f, cbw, 28f), "一键清空尸潮池", _stBtnDanger))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.ClearHordeOnly();
            }
            if (GUI.Button(new Rect(cBox.x + 6f, cBox.y + 66f, cbw, 28f), "清理全地面尸体", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.ClearAllCorpses();
            }
            if (GUI.Button(new Rect(cBox.x + 12f + cbw, cBox.y + 66f, cbw, 28f), "清理全地面物品", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevStateAndCombatPatches.ClearAllGroundItems();
            }
            GUI.Label(new Rect(cBox.x + 8f, cBox.y + 102f, cBox.width - 16f, 20f),
                "提示：清怪会忽略友方 NPC 与随从，仅清理敌对感染者与尸潮。", _stSub);

            // 底部横跨：性能与帧率体检卡
            Rect pBox = new Rect(lx, area.y + 334f, area.width - 16f, 82f);
            DrawFilledBox(pBox, _stHeader);
            string profTag = DevPerfDiagnostics.IsProfiling ? " | 正在2秒测速..." : "";
            GUI.Label(new Rect(pBox.x + 8f, pBox.y + 4f, pBox.width - 374f, 22f),
                $"性能与帧率体检  |  实时 {DevPerfDiagnostics.CurrentFps:F1} FPS ({DevPerfDiagnostics.AvgFrameMs:F1}ms){profTag}",
                _stAmberText);
            if (GUI.Button(new Rect(pBox.xMax - 364f, pBox.y + 4f, 122f, 22f),
                DevPerfDiagnostics.IsProfiling ? "正在采样2秒..." : "深度抓元凶(2秒)",
                DevPerfDiagnostics.IsProfiling ? _stBtnDanger : _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevPerfDiagnostics.StartDeepProfile("F4手动深度抓凶", true);
            }
            if (GUI.Button(new Rect(pBox.xMax - 236f, pBox.y + 4f, 118f, 22f),
                DevPerfDiagnostics.TempLightOffActive ? "恢复2D光影" : "临时关2D光影",
                DevPerfDiagnostics.TempLightOffActive ? _stBtnGood : _stBtnDanger))
            {
                ArmClickBlock(0.28f);
                DevPerfDiagnostics.ToggleTempDisable2DLighting();
            }
            if (GUI.Button(new Rect(pBox.xMax - 112f, pBox.y + 4f, 108f, 22f),
                DevPerfDiagnostics.TempOffscreenAnimOffActive ? "恢复屏外动画" : "测屏外停动画",
                DevPerfDiagnostics.TempOffscreenAnimOffActive ? _stBtnGood : _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevPerfDiagnostics.ToggleTempDisableOffscreenAnimators();
            }
            GUI.Label(new Rect(pBox.x + 8f, pBox.y + 30f, pBox.width - 16f, 20f),
                DevPerfDiagnostics.LastSummaryLine, _stBody);
            GUI.Label(new Rect(pBox.x + 8f, pBox.y + 52f, pBox.width - 16f, 22f),
                DevPerfDiagnostics.LastTopHotspotLine, _stSub);
        }

        // ==================== Tab 3: 传送与载具 ====================

        private static void DrawTabTeleportAndVehicle(Rect area, Event ev)
        {
            float colW = (area.width - 24f) * 0.5f;
            float lx = area.x + 8f;
            float rx = area.x + 16f + colW;
            float yL = area.y + 8f;

            // 左列：1 岛 / 2 岛跨岛直传 + 大地图传送设置 + 坐标传送 + 书签
            Rect islandBox = new Rect(lx, yL, colW, 92f);
            DrawFilledBox(islandBox, _stHeader);
            GUI.Label(new Rect(islandBox.x + 8f, islandBox.y + 4f, colW - 140f, 20f), "跨岛直传（1 岛 / 2 岛）", _stAmberText);

            int curIsland = DevIslandTeleport.GetCurrentIslandIndex();
            bool switching = DevIslandTeleport.IsSwitching;
            bool isStory = DevIslandTeleport.IsStoryModeActive();
            string islandStatusText;
            GUIStyle islandStatusStyle;
            if (switching)
            {
                islandStatusText = "切换中...";
                islandStatusStyle = _stAmberText;
            }
            else if (curIsland < 0)
            {
                islandStatusText = "未进入存档";
                islandStatusStyle = _stSub;
            }
            else if (isStory)
            {
                islandStatusText = curIsland == 1 ? "剧情第 2 岛" : "剧情第 1 岛";
                islandStatusStyle = _stWarnText;
            }
            else
            {
                islandStatusText = curIsland == 1 ? "当前: 第 2 岛" : "当前: 第 1 岛(主岛)";
                islandStatusStyle = _stGoodText;
            }
            GUI.Label(new Rect(islandBox.xMax - 134f, islandBox.y + 4f, 126f, 20f), islandStatusText, islandStatusStyle);

            float ibw = (islandBox.width - 18f) * 0.5f;
            string btn1Text = curIsland == 0 ? "当前在第 1 岛" : "立即传送到 1 岛";
            GUIStyle btn1Style = curIsland == 0 ? _stBtnGood : _stBtnPrimary;
            if (GUI.Button(new Rect(islandBox.x + 6f, islandBox.y + 28f, ibw, 28f), btn1Text, btn1Style))
            {
                ArmClickBlock(0.28f);
                DevIslandTeleport.RequestSwitchIsland(0);
            }

            string btn2Text = curIsland == 1 ? "当前在第 2 岛" : "立即传送到 2 岛";
            GUIStyle btn2Style = curIsland == 1 ? _stBtnGood : _stBtnPrimary;
            if (GUI.Button(new Rect(islandBox.x + 12f + ibw, islandBox.y + 28f, ibw, 28f), btn2Text, btn2Style))
            {
                ArmClickBlock(0.28f);
                DevIslandTeleport.RequestSwitchIsland(1);
            }

            if (GUI.Button(new Rect(islandBox.x + 6f, islandBox.y + 62f, 122f, 22f),
                DevCheatState.RememberIslandReturnPos ? "记忆离岛点: 开" : "记忆离岛点: 关",
                DevCheatState.RememberIslandReturnPos ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.RememberIslandReturnPos = !DevCheatState.RememberIslandReturnPos;
                ZedDevToolkitPlugin.SaveConfigSafe();
            }
            GUI.Label(new Rect(islandBox.x + 134f, islandBox.y + 63f, islandBox.width - 140f, 20f),
                "自动存盘与原岛泊车，不破坏岸边小船", _stSub);
            yL += 98f;

            // 大地图传送设置
            Rect optBox = new Rect(lx, yL, colW, 104f);
            DrawFilledBox(optBox, _stHeader);
            GUI.Label(new Rect(optBox.x + 8f, optBox.y + 3f, optBox.width - 16f, 18f), "大地图传送行为设置", _stAmberText);
            float obw = (optBox.width - 18f) * 0.5f;
            if (GUI.Button(new Rect(optBox.x + 6f, optBox.y + 24f, optBox.width - 12f, 22f),
                DevCheatState.EnableShiftClickMapTeleport ? "大地图 Shift + 左键秒传: 开" : "大地图 Shift + 左键秒传: 关",
                DevCheatState.EnableShiftClickMapTeleport ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.EnableShiftClickMapTeleport = !DevCheatState.EnableShiftClickMapTeleport;
                ZedDevToolkitPlugin.SaveConfigSafe();
            }
            if (GUI.Button(new Rect(optBox.x + 6f, optBox.y + 50f, obw, 22f),
                DevCheatState.TeleportWithVehicle ? "带车一起传: 开" : "带车一起传: 关",
                DevCheatState.TeleportWithVehicle ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.TeleportWithVehicle = !DevCheatState.TeleportWithVehicle;
                ZedDevToolkitPlugin.SaveConfigSafe();
            }
            if (GUI.Button(new Rect(optBox.x + 12f + obw, optBox.y + 50f, obw, 22f),
                DevCheatState.TeleportAvoidWater ? "避水自动上岸: 开" : "避水自动上岸: 关",
                DevCheatState.TeleportAvoidWater ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.TeleportAvoidWater = !DevCheatState.TeleportAvoidWater;
                ZedDevToolkitPlugin.SaveConfigSafe();
            }
            if (GUI.Button(new Rect(optBox.x + 6f, optBox.y + 76f, obw, 22f),
                DevCheatState.CloseMapAfterTeleport ? "传送后关地图: 开" : "传送后关地图: 关",
                DevCheatState.CloseMapAfterTeleport ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.CloseMapAfterTeleport = !DevCheatState.CloseMapAfterTeleport;
                ZedDevToolkitPlugin.SaveConfigSafe();
            }
            if (GUI.Button(new Rect(optBox.x + 12f + obw, optBox.y + 76f, obw, 22f),
                DevCheatState.ShowCornerBadge ? "屏幕状态角标: 开" : "屏幕状态角标: 关",
                DevCheatState.ShowCornerBadge ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.ShowCornerBadge = !DevCheatState.ShowCornerBadge;
                ZedDevToolkitPlugin.SaveConfigSafe();
            }
            yL += 110f;

            // 坐标直传
            Rect coordBox = new Rect(lx, yL, colW, 54f);
            DrawFilledBox(coordBox, _stHeader);
            GUI.Label(new Rect(coordBox.x + 8f, coordBox.y + 2f, coordBox.width - 16f, 18f), "输入世界坐标直接传送 (X / Y)", _stSub);
            _tpInputX = GUI.TextField(new Rect(coordBox.x + 8f, coordBox.y + 23f, 88f, 24f), _tpInputX ?? "", _stTextField);
            _tpInputY = GUI.TextField(new Rect(coordBox.x + 102f, coordBox.y + 23f, 88f, 24f), _tpInputY ?? "", _stTextField);
            if (GUI.Button(new Rect(coordBox.x + 196f, coordBox.y + 23f, 78f, 24f), "立即传送", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                GUIUtility.keyboardControl = 0;
                if (float.TryParse(_tpInputX, out float x) && float.TryParse(_tpInputY, out float y))
                {
                    DevMapTeleportPatches.TeleportToWorldPosition(new Vector2(x, y), false, null);
                }
                else
                {
                    DevCheatState.Notify("坐标格式无效，请输入数字");
                }
            }
            if (GUI.Button(new Rect(coordBox.x + 278f, coordBox.y + 23f, coordBox.width - 284f, 24f), "读当前", _stBtn))
            {
                ArmClickBlock(0.28f);
                GUIUtility.keyboardControl = 0;
                var pl = GameController.instance?.playerCharacter;
                if (pl != null)
                {
                    _tpInputX = Mathf.RoundToInt(pl.transform.position.x).ToString();
                    _tpInputY = Mathf.RoundToInt(pl.transform.position.y).ToString();
                }
            }
            yL += 60f;

            // 传送书签区
            Rect bmBox = new Rect(lx, yL, colW, Mathf.Max(96f, area.yMax - yL - 8f));
            DrawFilledBox(bmBox, _stHeader);
            GUI.Label(new Rect(bmBox.x + 8f, bmBox.y + 4f, bmBox.width - 16f, 18f), "传送书签（跨档永久保存常用测试坐标）", _stAmberText);
            _bookmarkNameInput = GUI.TextField(new Rect(bmBox.x + 8f, bmBox.y + 26f, bmBox.width - 110f, 24f), _bookmarkNameInput ?? "", _stTextField);
            if (GUI.Button(new Rect(bmBox.xMax - 96f, bmBox.y + 26f, 88f, 24f), "收藏当前点", _stBtnGood))
            {
                ArmClickBlock(0.28f);
                GUIUtility.keyboardControl = 0;
                var pl = GameController.instance?.playerCharacter;
                if (pl != null)
                {
                    sbyte z = MapController.instance != null ? MapController.instance.currentZLevel : (sbyte)0;
                    DevCheatState.AddBookmark(_bookmarkNameInput, pl.transform.position.x, pl.transform.position.y, z);
                    _bookmarkNameInput = "";
                }
                else
                {
                    DevCheatState.Notify("不在游戏世界内");
                }
            }

            var bms = DevCheatState.GetBookmarks();
            Rect bmListRect = new Rect(bmBox.x + 8f, bmBox.y + 56f, bmBox.width - 16f, bmBox.height - 62f);
            float rowH = 26f;
            int visRows = Mathf.Max(1, Mathf.FloorToInt(bmListRect.height / rowH));
            int maxBmScroll = Mathf.Max(0, bms.Count - visRows);
            _bookmarkScrollIdx = Mathf.Clamp(_bookmarkScrollIdx, 0, maxBmScroll);

            if (ev != null && ev.type == EventType.ScrollWheel && bmListRect.Contains(ev.mousePosition))
            {
                _bookmarkScrollIdx = Mathf.Clamp(_bookmarkScrollIdx + (ev.delta.y > 0f ? 1 : -1), 0, maxBmScroll);
                ev.Use();
            }

            if (bms.Count == 0)
            {
                GUI.Label(bmListRect, "暂无书签：输入名称点击「收藏当前点」即可保存位置", _stSub);
            }
            else
            {
                int end = Mathf.Min(bms.Count, _bookmarkScrollIdx + visRows);
                for (int idx = _bookmarkScrollIdx; idx < end; idx++)
                {
                    var b = bms[idx];
                    float ry = bmListRect.y + (idx - _bookmarkScrollIdx) * rowH;
                    GUI.Label(new Rect(bmListRect.x, ry, bmListRect.width - 96f, 22f),
                        $"{b.Name} ({b.X:F0},{b.Y:F0})", _stBody);
                    if (GUI.Button(new Rect(bmListRect.xMax - 92f, ry, 46f, 22f), "传送", _stBtnPrimary))
                    {
                        ArmClickBlock(0.28f);
                        DevMapTeleportPatches.TeleportToWorldPosition(new Vector2(b.X, b.Y), false, null);
                    }
                    if (GUI.Button(new Rect(bmListRect.xMax - 42f, ry, 40f, 22f), "删", _stBtnDanger))
                    {
                        ArmClickBlock(0.28f);
                        DevCheatState.RemoveBookmarkAt(idx);
                        break;
                    }
                }
            }

            // 右列：载具维护与刷车
            float yR = area.y + 8f;
            Rect vehMaintBox = new Rect(rx, yR, colW, 122f);
            DrawFilledBox(vehMaintBox, _stHeader);
            GUI.Label(new Rect(vehMaintBox.x + 8f, vehMaintBox.y + 4f, vehMaintBox.width - 16f, 20f), "载具实时维护（自动匹配所驾或附近车辆）", _stAmberText);
            if (GUI.Button(new Rect(vehMaintBox.x + 8f, vehMaintBox.y + 30f, vehMaintBox.width - 16f, 28f), "一键满修全部部件 + 满油 + 满电", _stBtnGood))
            {
                ArmClickBlock(0.28f);
                DevBuildCraftWorldPatches.RepairAndRefillNearestVehicle();
            }
            float vbw = (vehMaintBox.width - 22f) * 0.5f;
            if (GUI.Button(new Rect(vehMaintBox.x + 8f, vehMaintBox.y + 66f, vbw, 26f),
                DevCheatState.LockVehicleResources ? "锁定满油满电: 开" : "锁定满油满电: 关",
                DevCheatState.LockVehicleResources ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.LockVehicleResources = !DevCheatState.LockVehicleResources;
            }
            if (GUI.Button(new Rect(vehMaintBox.x + 14f + vbw, vehMaintBox.y + 66f, vbw, 26f),
                DevCheatState.VehicleGodMode ? "载具无敌: 开" : "载具无敌: 关",
                DevCheatState.VehicleGodMode ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                DevCheatState.VehicleGodMode = !DevCheatState.VehicleGodMode;
            }
            var nearVeh = DevBuildCraftWorldPatches.FindNearestOrDrivenVehicle(24f);
            string nearName = "附近无载具";
            if (nearVeh != null)
            {
                try { nearName = "当前目标: " + nearVeh.GetDisplayName(); } catch { nearName = "已锁定载具"; }
            }
            GUI.Label(new Rect(vehMaintBox.x + 8f, vehMaintBox.y + 96f, vehMaintBox.width - 16f, 20f), nearName, _stSub);
            yR += 128f;

            // 一键刷车
            Rect spawnBox = new Rect(rx, yR, colW, Mathf.Max(150f, area.yMax - yR - 8f));
            DrawFilledBox(spawnBox, _stHeader);
            GUI.Label(new Rect(spawnBox.x + 8f, spawnBox.y + 4f, spawnBox.width - 16f, 20f), "一键在身旁刷出满状态载具", _stAmberText);
            var vehs = DevBuildCraftWorldPatches.GetVehicleCatalog();
            if (vehs.Count == 0)
            {
                GUI.Label(new Rect(spawnBox.x + 8f, spawnBox.y + 34f, spawnBox.width - 16f, 24f),
                    "进入存档后自动加载全部原版与模组载具列表。", _stSub);
            }
            else
            {
                float gx = spawnBox.x + 8f;
                float gy = spawnBox.y + 28f;
                float btnW = (spawnBox.width - 24f) * 0.5f;
                float btnH = 26f;
                int maxDraw = Mathf.Min(vehs.Count, 18);
                for (int i = 0; i < maxDraw; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    float bx = gx + col * (btnW + 6f);
                    float by = gy + row * (btnH + 4f);
                    if (by + btnH > spawnBox.yMax - 4f) break;
                    var vc = vehs[i];
                    if (GUI.Button(new Rect(bx, by, btnW, btnH), $"[{vc.VehicleId}] {vc.DisplayName}", _stBtn))
                    {
                        ArmClickBlock(0.28f);
                        DevBuildCraftWorldPatches.SpawnVehicleNearPlayer(vc.VehicleId);
                    }
                }
            }
        }

        // ==================== Tab 4: 物品刷取器 ====================

        private static void DrawTabItemSpawner(Rect area, Event ev)
        {
            float sx = area.x + 8f;
            float sy = area.y + 8f;
            float sw = area.width - 16f;

            // 顶部搜索与数量控制栏
            GUI.Label(new Rect(sx, sy + 2f, 44f, 24f), "搜索:", _stBody);
            _itemSearch = GUI.TextField(new Rect(sx + 44f, sy + 2f, 210f, 24f), _itemSearch ?? "", _stTextField);
            if (GUI.Button(new Rect(sx + 258f, sy + 2f, 46f, 24f), "清空", _stBtn))
            {
                ArmClickBlock(0.28f);
                GUIUtility.keyboardControl = 0;
                _itemSearch = "";
            }

            GUI.Label(new Rect(sx + 318f, sy + 2f, 46f, 24f), "数量:", _stBody);
            int[] cntOpts = { 1, 5, 20, 50, -1 }; // -1 = 满一组
            string[] cntNames = { "x1", "x5", "x20", "x50", "满组" };
            for (int i = 0; i < cntOpts.Length; i++)
            {
                int c = cntOpts[i];
                bool sel = _itemGiveCount == c;
                if (GUI.Button(new Rect(sx + 366f + i * 54f, sy + 2f, 50f, 24f), cntNames[i], sel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    _itemGiveCount = c;
                }
            }

            // 分类过滤行
            string[] cats = { "全部", "武器", "弹药配件", "食物医疗", "装备容器", "材料杂物", "Mod新增" };
            float catY = sy + 32f;
            float catW = (sw - (cats.Length - 1) * 4f) / cats.Length;
            for (int i = 0; i < cats.Length; i++)
            {
                if (GUI.Button(new Rect(sx + i * (catW + 4f), catY, catW, 24f), cats[i], _itemCatFilter == i ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    _itemCatFilter = i;
                    _itemScrollIdx = 0;
                }
            }

            // 列表数据刷新
            var catalog = DevBuildCraftWorldPatches.GetItemCatalog();
            string curKey = (_itemSearch ?? "").Trim().ToLowerInvariant();
            if (curKey != _lastSearchKey || _itemCatFilter != _lastCatKey || catalog.Count != _lastCatalogCount)
            {
                _lastSearchKey = curKey;
                _lastCatKey = _itemCatFilter;
                _lastCatalogCount = catalog.Count;
                _filteredItems.Clear();

                for (int i = 0; i < catalog.Count; i++)
                {
                    var item = catalog[i];
                    if (!MatchesCategory(item, _itemCatFilter)) continue;
                    if (!string.IsNullOrEmpty(curKey) && !item.SearchLower.Contains(curKey)) continue;
                    _filteredItems.Add(item);
                }
                _itemScrollIdx = 0;
            }

            // 列表绘制（纯行切片 + 滑轮 + 自绘滚动条，严格禁用 GUI.BeginScrollView）
            Rect listBox = new Rect(sx, catY + 30f, sw, area.yMax - (catY + 30f) - 8f);
            DrawFilledBox(listBox, _stHeader);

            float rowH = 26f;
            int visRows = Mathf.Max(1, Mathf.FloorToInt((listBox.height - 8f) / rowH));
            int total = _filteredItems.Count;
            int maxScroll = Mathf.Max(0, total - visRows);
            _itemScrollIdx = Mathf.Clamp(_itemScrollIdx, 0, maxScroll);

            if (ev != null && ev.type == EventType.ScrollWheel && listBox.Contains(ev.mousePosition))
            {
                int step = ev.delta.y > 0f ? 3 : -3;
                _itemScrollIdx = Mathf.Clamp(_itemScrollIdx + step, 0, maxScroll);
                ev.Use();
            }

            if (total == 0)
            {
                string msg = catalog.Count == 0 ? "尚未进入游戏存档或物品表未加载。" : "未找到匹配的物品（支持中文名、英文名、拼音首字母、物品ID）。";
                GUI.Label(new Rect(listBox.x + 12f, listBox.y + 12f, listBox.width - 24f, 24f), msg, _stSub);
                return;
            }

            // 自绘右侧滚动条
            float sbX = listBox.xMax - 14f;
            Rect sbTrack = new Rect(sbX, listBox.y + 4f, 10f, listBox.height - 8f);
            DrawFilledBox(sbTrack, _stPanel);
            if (maxScroll > 0)
            {
                float ratio = Mathf.Clamp01((float)visRows / total);
                float thumbH = Mathf.Max(22f, sbTrack.height * ratio);
                float tPos = (float)_itemScrollIdx / maxScroll;
                float thumbY = sbTrack.y + tPos * (sbTrack.height - thumbH);
                DrawFilledBox(new Rect(sbTrack.x + 1f, thumbY, sbTrack.width - 2f, thumbH), _stAmberStrip);

                if (ev != null && (ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag) &&
                    ev.button == 0 && sbTrack.Contains(ev.mousePosition))
                {
                    float norm = Mathf.Clamp01((ev.mousePosition.y - sbTrack.y - thumbH * 0.5f) / Mathf.Max(1f, sbTrack.height - thumbH));
                    _itemScrollIdx = Mathf.RoundToInt(norm * maxScroll);
                    ev.Use();
                }
            }

            int end = Mathf.Min(total, _itemScrollIdx + visRows);
            float itemW = listBox.width - 24f;
            for (int i = _itemScrollIdx; i < end; i++)
            {
                var entry = _filteredItems[i];
                float ry = listBox.y + 4f + (i - _itemScrollIdx) * rowH;
                if (((i - _itemScrollIdx) & 1) == 1)
                {
                    DrawFilledBox(new Rect(listBox.x + 4f, ry, itemW, rowH - 1f), _stCard);
                }

                string modTag = entry.IsMod ? " [MOD]" : "";
                string labelText = $"[{entry.ItemId}] {entry.DisplayName}{modTag}";
                GUI.Label(new Rect(listBox.x + 10f, ry + 1f, itemW - 190f, 24f), labelText, _stBody);
                GUI.Label(new Rect(listBox.x + itemW - 180f, ry + 1f, 94f, 24f), entry.Type.ToString(), _stSub);

                int giveNum = _itemGiveCount < 0 ? entry.StackNumber : _itemGiveCount;
                if (GUI.Button(new Rect(listBox.x + itemW - 82f, ry + 2f, 76f, 22f), $"刷取 x{giveNum}", _stBtnPrimary))
                {
                    ArmClickBlock(0.28f);
                    int actual = DevBuildCraftWorldPatches.GiveItemToPlayer(entry.ItemId, giveNum);
                    if (actual > 0)
                    {
                        DevCheatState.Notify($"已刷入 [{entry.DisplayName}] x{actual}");
                    }
                }
            }
        }

        private static bool MatchesCategory(ItemCatalogEntry item, int cat)
        {
            switch (cat)
            {
                case 0: return true;
                case 1: return item.Type == ItemType.RangedWeapon || item.Type == ItemType.MeleeWeapon || item.Type == ItemType.Throwable;
                case 2: return item.Type == ItemType.Ammo || item.Type == ItemType.Magazine || item.Type == ItemType.Arrow || item.Type == ItemType.GunPart;
                case 3: return item.Type == ItemType.Food || item.Type == ItemType.Liqiud;
                case 4: return item.Type == ItemType.Clothing || item.Type == ItemType.Backpack || item.Type == ItemType.FaceMask || item.Type == ItemType.Cloak || item.Type == ItemType.Container;
                case 5: return item.Type == ItemType.Material || item.Type == ItemType.Deployable;
                case 6: return item.IsMod;
                default: return true;
            }
        }

        // ==================== Tab 5: 模组测试 ====================

        private static GUIStyle GetActionStyle(string styleName)
        {
            switch (styleName)
            {
                case "primary": return _stBtnPrimary;
                case "accent": return _stBtnGood;
                case "danger": return _stBtnDanger;
                default: return _stBtn;
            }
        }

        private static void DrawTabModTests(Rect area, Event ev)
        {
            DevModTestHub.EnsureDiscovered(false);
            var groups = DevModTestHub.Groups;

            float sx = area.x + 8f;
            float sy = area.y + 8f;
            float sw = area.width - 16f;

            string headMsg = groups.Count > 0
                ? $"已自动收录 {groups.Count} 个配套模组的测试功能（不装本调试台时，各模组自身彻底禁用测试热键与作弊项）"
                : "暂未检测到提供测试桥接的配套模组（点击右侧刷新可重新扫描）。";
            GUI.Label(new Rect(sx, sy + 2f, sw - 116f, 24f), headMsg, _stSub);

            if (GUI.Button(new Rect(area.xMax - 114f, sy, 106f, 26f), "刷新模组列表", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevModTestHub.EnsureDiscovered(true);
                groups = DevModTestHub.Groups;
                _modGroupScrollIdx = 0;
                _modActionRowOffset = 0;
                DevCheatState.Notify($"已重新扫描模组测试入口：共发现 {groups.Count} 个模组");
            }

            float topY = sy + 34f;
            float contentH = area.yMax - topY - 8f;
            Rect leftBox = new Rect(sx, topY, 215f, contentH);
            DrawFilledBox(leftBox, _stHeader);

            Rect rightBox = new Rect(leftBox.xMax + 8f, topY, area.xMax - leftBox.xMax - 16f, contentH);
            DrawFilledBox(rightBox, _stHeader);

            if (groups.Count == 0)
            {
                GUI.Label(new Rect(rightBox.x + 16f, rightBox.y + 18f, rightBox.width - 32f, 44f),
                    "未发现接入测试中枢的模组。请确认已安装最新版本的配套模组并放在 Mods 目录中。",
                    _stBody);
                return;
            }

            // 确保选中项有效
            ModTestGroup selected = null;
            for (int i = 0; i < groups.Count; i++)
            {
                if (string.Equals(groups[i].Key, _selectedModKey, StringComparison.Ordinal))
                {
                    selected = groups[i];
                    break;
                }
            }
            if (selected == null)
            {
                selected = groups[0];
                _selectedModKey = selected.Key;
                _modActionRowOffset = 0;
            }

            // 左侧模组列表切片与滚轮
            float gRowH = 34f;
            int visGroups = Mathf.Max(1, Mathf.FloorToInt((leftBox.height - 12f) / gRowH));
            int maxGroupScroll = Mathf.Max(0, groups.Count - visGroups);
            _modGroupScrollIdx = Mathf.Clamp(_modGroupScrollIdx, 0, maxGroupScroll);

            if (ev != null && ev.type == EventType.ScrollWheel && leftBox.Contains(ev.mousePosition) && maxGroupScroll > 0)
            {
                int step = ev.delta.y > 0f ? 1 : -1;
                _modGroupScrollIdx = Mathf.Clamp(_modGroupScrollIdx + step, 0, maxGroupScroll);
                ev.Use();
            }

            int gEnd = Mathf.Min(groups.Count, _modGroupScrollIdx + visGroups);
            for (int i = _modGroupScrollIdx; i < gEnd; i++)
            {
                var grp = groups[i];
                float gy = leftBox.y + 6f + (i - _modGroupScrollIdx) * gRowH;
                bool isSel = string.Equals(grp.Key, _selectedModKey, StringComparison.Ordinal);
                string btnLabel = $"{grp.Name} ({grp.Actions.Count})";
                if (GUI.Button(new Rect(leftBox.x + 6f, gy, leftBox.width - 12f, 28f), btnLabel, isSel ? _stBtnPrimary : _stBtn))
                {
                    ArmClickBlock(0.28f);
                    if (!isSel)
                    {
                        _selectedModKey = grp.Key;
                        _modActionRowOffset = 0;
                        selected = grp;
                    }
                }
            }

            // 右侧当前选中模组的动作卡片网格（2 列 + 行翻页）
            GUI.Label(new Rect(rightBox.x + 12f, rightBox.y + 6f, rightBox.width - 24f, 22f),
                selected.Name, _stTitle);
            GUI.Label(new Rect(rightBox.x + 12f, rightBox.y + 28f, rightBox.width - 24f, 20f),
                string.IsNullOrEmpty(selected.Desc) ? "点击下方任意按钮直接触发测试操作：" : selected.Desc,
                _stSub);

            float gridTop = rightBox.y + 52f;
            float footY = rightBox.yMax - 30f;
            float gridH = footY - gridTop - 6f;

            float cardH = 54f;
            float rowStep = 60f;
            int visActionRows = Mathf.Max(1, Mathf.FloorToInt(gridH / rowStep));
            int totalActions = selected.Actions.Count;
            int totalActionRows = (totalActions + 1) / 2;
            int maxActionRowOffset = Mathf.Max(0, totalActionRows - visActionRows);
            _modActionRowOffset = Mathf.Clamp(_modActionRowOffset, 0, maxActionRowOffset);

            if (ev != null && ev.type == EventType.ScrollWheel && rightBox.Contains(ev.mousePosition) && maxActionRowOffset > 0)
            {
                int step = ev.delta.y > 0f ? 1 : -1;
                _modActionRowOffset = Mathf.Clamp(_modActionRowOffset + step, 0, maxActionRowOffset);
                ev.Use();
            }

            float cardW = (rightBox.width - 26f) * 0.5f;
            int startRow = _modActionRowOffset;
            int endRow = Mathf.Min(totalActionRows, startRow + visActionRows);

            for (int r = startRow; r < endRow; r++)
            {
                float cy = gridTop + (r - startRow) * rowStep;
                for (int col = 0; col < 2; col++)
                {
                    int idx = r * 2 + col;
                    if (idx >= totalActions) break;

                    var act = selected.Actions[idx];
                    float cx = rightBox.x + 8f + col * (cardW + 10f);
                    Rect cardRect = new Rect(cx, cy, cardW, cardH);
                    DrawOutlinedCard(cardRect);

                    if (GUI.Button(new Rect(cx + 6f, cy + 5f, cardW - 12f, 25f), act.Label, GetActionStyle(act.Style)))
                    {
                        ArmClickBlock(0.30f);
                        DevModTestHub.InvokeAction(selected, act);
                    }

                    if (!string.IsNullOrEmpty(act.Hint))
                    {
                        GUI.Label(new Rect(cx + 8f, cy + 32f, cardW - 16f, 18f), act.Hint, _stSub);
                    }
                }
            }

            // 右栏底部分页栏
            bool ready = DevModTestHub.InGameReady();
            string statusTag = ready
                ? $"共 {totalActions} 项功能"
                : "请先进入存档后再点击测试按钮";
            GUI.Label(new Rect(rightBox.x + 12f, footY, rightBox.width - 170f, 24f),
                maxActionRowOffset > 0
                    ? $"{statusTag}（第 {startRow + 1}/{maxActionRowOffset + 1} 屏 · 滚轮或按钮翻页）"
                    : statusTag,
                ready ? _stSub : _stWarnText);

            if (maxActionRowOffset > 0)
            {
                if (GUI.Button(new Rect(rightBox.xMax - 152f, footY, 68f, 24f), "上一页", _stBtn) && _modActionRowOffset > 0)
                {
                    ArmClickBlock(0.28f);
                    _modActionRowOffset--;
                }
                if (GUI.Button(new Rect(rightBox.xMax - 78f, footY, 68f, 24f), "下一页", _stBtn) && _modActionRowOffset < maxActionRowOffset)
                {
                    ArmClickBlock(0.28f);
                    _modActionRowOffset++;
                }
            }
        }

        // ==================== Tab 6: 联机压测 ====================

        private static void DrawTabNetStress(Rect area)
        {
            bool online = ZedDirectNet.IsOnline();
            bool worldReady = ZedDirectNet.IsWorldMessagesReady();
            bool directReady = ZedDirectNet.IsHandlerRegistered;
            string roleName = ZedDirectNet.IsHost()
                ? "房主 (Host)"
                : (ZedDirectNet.IsClientOnly() ? "客机 (Client)" : "单机未联机");

            int memberCount = 1;
            try
            {
                var nm = ZedZone.Net.NetworkManager.instance;
                if (online && nm != null && nm.members != null) memberCount = nm.members.Count;
            }
            catch { }

            // 顶部状态条
            Rect topBar = new Rect(area.x + 8f, area.y + 6f, area.width - 16f, 28f);
            DrawFilledBox(topBar, _stHeader);
            string topInfo = $"身份: {roleName} | 在线人数: {memberCount} | 世界同步: {(worldReady ? "就绪" : "未就绪")} | 4号专线(MsgId={ZedDirectNet.MSG_ID}): {(directReady ? "已注册" : "未注册")} | MTU={DevNetStressTester.LiveMtu} | Ping={DevNetStressTester.LivePeerPingMs}ms";
            GUI.Label(new Rect(topBar.x + 8f, topBar.y + 3f, topBar.width - 16f, 22f), topInfo,
                (online && worldReady && directReady) ? _stGoodText : _stAmberText);

            float midY = area.y + 38f;
            float midH = area.height - 88f;

            // 左栏：配置区
            Rect leftBox = new Rect(area.x + 8f, midY, 374f, midH);
            DrawFilledBox(leftBox, _stHeader);
            float lx = leftBox.x + 8f;
            float lw = leftBox.width - 16f;
            float ly = leftBox.y + 5f;

            GUI.Label(new Rect(lx, ly, lw, 18f), "0. 单开免双开: " + DevLoopbackBot.StatusSummary,
                DevLoopbackBot.SeatedBotCount > 0 ? _stGoodText : _stAmberText);
            ly += 19f;
            float botBtnW = (lw - 10f) / 3f;
            if (GUI.Button(new Rect(lx, ly, botBtnW, 23f), "+1虚拟队友(2人)", _stBtnGood))
            {
                ArmClickBlock(0.28f);
                DevLoopbackBot.SpawnBots(1, out string msg);
                DevCheatState.Notify(msg);
            }
            if (GUI.Button(new Rect(lx + botBtnW + 5f, ly, botBtnW, 23f), "+3虚拟队友(4人)", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevLoopbackBot.SpawnBots(3, out string msg);
                DevCheatState.Notify(msg);
            }
            if (GUI.Button(new Rect(lx + (botBtnW + 5f) * 2f, ly, botBtnW, 23f), "断开虚拟队友", _stBtnSmall))
            {
                ArmClickBlock(0.28f);
                DevLoopbackBot.StopAllBots();
                DevCheatState.Notify("已断开全部本机虚拟队友");
            }
            ly += 27f;

            GUI.Label(new Rect(lx, ly, lw, 18f), "1. 传输通道选择（压测或摸底使用）", _stAmberText);
            ly += 19f;
            string[] modeLabels = { "原版聊天(192字)", "4号专线(有序)", "4号专线(无序)", "0号主车道(对照)" };
            float halfW = (lw - 6f) * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect mr = new Rect(lx + col * (halfW + 6f), ly + row * 25f, halfW, 22f);
                bool sel = (int)DevNetStressTester.SelectedMode == i;
                if (GUI.Button(mr, modeLabels[i], sel ? _stBtnPrimary : _stBtnSmall))
                {
                    ArmClickBlock(0.28f);
                    DevNetStressTester.SelectedMode = (DevNetStressTester.TransportMode)i;
                }
            }
            ly += 53f;

            bool isChatMode = DevNetStressTester.SelectedMode == DevNetStressTester.TransportMode.Chat192;
            GUI.Label(new Rect(lx, ly, lw, 18f),
                isChatMode ? "2. 单包大小（原版聊天固定截断 <=192字）" : "2. 单包载荷大小（突破200字限制）",
                _stAmberText);
            ly += 19f;
            string[] sizeLabels = { "128B", "1KB", "4KB", "16KB", "64KB" };
            float sizeBtnW = (lw - 20f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                Rect sr = new Rect(lx + i * (sizeBtnW + 5f), ly, sizeBtnW, 22f);
                bool sel = !isChatMode && DevNetStressTester.SelectedSizeIdx == i;
                if (GUI.Button(sr, sizeLabels[i], sel ? _stBtnPrimary : _stBtnSmall) && !isChatMode)
                {
                    ArmClickBlock(0.28f);
                    DevNetStressTester.SelectedSizeIdx = i;
                }
            }
            ly += 25f;

            GUI.Label(new Rect(lx, ly, lw, 18f), "3. 手动压测发包速率（包/秒）", _stAmberText);
            ly += 19f;
            float rateBtnW = (lw - 24f) / 7f;
            for (int i = 0; i < DevNetStressTester.RatePpsOptions.Length; i++)
            {
                Rect rr = new Rect(lx + i * (rateBtnW + 4f), ly, rateBtnW, 22f);
                bool sel = DevNetStressTester.SelectedRateIdx == i;
                if (GUI.Button(rr, DevNetStressTester.RatePpsOptions[i].ToString(), sel ? _stBtnPrimary : _stBtnSmall))
                {
                    ArmClickBlock(0.28f);
                    DevNetStressTester.SelectedRateIdx = i;
                }
            }
            ly += 25f;

            GUI.Label(new Rect(lx, ly, lw, 18f), "4. 公网延迟与丢包模拟器（原生 NetSim 立即生效）", _stAmberText);
            ly += 19f;
            for (int i = 0; i < 4; i++)
            {
                int col = i % 2;
                int row = i / 2;
                Rect nr = new Rect(lx + col * (halfW + 6f), ly + row * 25f, halfW, 22f);
                bool sel = DevNetStressTester.SelectedNetSimIdx == i;
                if (GUI.Button(nr, DevNetStressTester.NetSimNames[i], sel ? _stBtnPrimary : _stBtnSmall))
                {
                    ArmClickBlock(0.28f);
                    DevNetStressTester.ApplySelectedNetSim(i);
                }
            }
            ly += 52f;

            int effBytes = DevNetStressTester.GetEffectivePayloadBytes(DevNetStressTester.SelectedMode);
            int effPps = DevNetStressTester.GetSelectedRatePps();
            float targetKbps = (effBytes * (float)effPps) / 1024f;
            GUI.Label(new Rect(lx, ly, lw, 50f),
                $"手动目标: {effBytes}B x {effPps}包/s = {targetKbps:F1} KB/s\n" +
                "单开流程: 开房进世界 -> 点「+1虚拟队友」-> 点「双路连通自检」->「150KB痛车对比」->「自动阶梯摸底」。",
                _stSubWrap);

            // 右栏：实时仪表盘与结果区
            Rect rightBox = new Rect(area.x + 390f, midY, area.width - 398f, midH);
            DrawFilledBox(rightBox, _stHeader);
            float rx = rightBox.x + 10f;
            float rw = rightBox.width - 20f;
            float ry = rightBox.y + 6f;

            GUI.Label(new Rect(rx, ry, rw, 18f), "[一] 实时车道健康与帧率监控", _stAmberText);
            ry += 20f;

            int ch0Q = DevNetStressTester.LiveCh0Queue;
            int ch0Rtt = Math.Max(DevNetStressTester.LiveCh0RttMs, DevNetStressTester.LiveEchoRttMs);
            GUIStyle ch0Style = (ch0Q > 150 || ch0Rtt > 450)
                ? _stWarnText
                : ((ch0Q > 30 || ch0Rtt > 180) ? _stAmberText : _stGoodText);
            GUI.Label(new Rect(rx, ry, rw, 19f),
                $"0号主车道(开箱/战斗): 排队={ch0Q} 包 | 延迟={ch0Rtt} ms | Echo={DevNetStressTester.LiveEchoRttMs}ms",
                ch0Style);
            ry += 20f;

            GUI.Label(new Rect(rx, ry, rw, 19f),
                $"4号专线(Mod专用): 有序排队={DevNetStressTester.LiveCh4Queue} 包 | 无序排队={DevNetStressTester.LiveCh4UnordQueue} 包",
                _stBody);
            ry += 20f;

            string minFpsText = DevNetStressTester.ActiveRunMinFps > 900f
                ? "-"
                : DevNetStressTester.ActiveRunMinFps.ToString("F0");
            GUI.Label(new Rect(rx, ry, rw, 19f),
                $"帧率={DevNetStressTester.LiveFps:F1} (最低 {minFpsText}) | 发={DevNetStressTester.LiveTxKbps:F1} 收={DevNetStressTester.LiveRxKbps:F1} KB/s | 丢包={DevNetStressTester.LivePacketLossPct}%",
                _stSub);
            ry += 24f;

            GUI.Label(new Rect(rx, ry, rw, 18f), "[二] 当前测试状态与收发计数", _stAmberText);
            ry += 19f;
            GUI.Label(new Rect(rx, ry, rw, 30f), DevNetStressTester.StatusBanner, _stSubWrap);
            ry += 32f;
            GUI.Label(new Rect(rx, ry, rw, 19f),
                $"本轮: 已发 {DevNetStressTester.ActiveRunSentCount} 包 ({DevNetStressTester.ActiveRunSentBytes / 1024f:F1}KB) | 实收 {DevNetStressTester.ActiveRunAckRxCount} 包 | 损坏 {DevNetStressTester.ActiveRunCorruptCount}",
                DevNetStressTester.ActiveRunCorruptCount > 0 ? _stWarnText : _stBody);
            ry += 24f;

            GUI.Label(new Rect(rx, ry, rw, 18f), "[三] 双路连通自检结果", _stAmberText);
            ry += 19f;
            GUI.Label(new Rect(rx, ry, rw, 18f), "聊天190字: " + DevNetStressTester.LastSelfCheckChat,
                DevNetStressTester.LastSelfCheckChat.StartsWith("通!", StringComparison.Ordinal) ? _stGoodText : _stSub);
            ry += 19f;
            GUI.Label(new Rect(rx, ry, rw, 18f), "4号专线4KB: " + DevNetStressTester.LastSelfCheckDirect,
                DevNetStressTester.LastSelfCheckDirect.StartsWith("通!", StringComparison.Ordinal) ? _stGoodText : _stSub);
            ry += 23f;

            GUI.Label(new Rect(rx, ry, rw, 18f), "[四] 150KB痛车对比 & 阶梯摸底摘要", _stAmberText);
            ry += 19f;
            GUI.Label(new Rect(rx, ry, rw, 34f), DevNetStressTester.LastCompareSummary, _stSubWrap);
            ry += 35f;
            GUI.Label(new Rect(rx, ry, rw, 28f), DevNetStressTester.LastLadderConclusion, _stSubWrap);
            ry += 28f;
            if (!string.IsNullOrEmpty(DevNetStressTester.LastReportPath))
            {
                GUI.Label(new Rect(rx, ry, rw, 16f), "最新报告: " + System.IO.Path.GetFileName(DevNetStressTester.LastReportPath), _stGoodText);
            }

            // 底部 6 键操作栏
            float botY = area.yMax - 44f;
            float bw = (area.width - 16f - 30f) / 6f;
            bool isRunning = DevNetStressTester.Phase != DevNetStressTester.TestPhase.Idle;

            if (GUI.Button(new Rect(area.x + 8f, botY, bw, 34f), "双路连通自检", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevNetStressTester.RunConnectivitySelfCheck();
            }
            if (GUI.Button(new Rect(area.x + 8f + (bw + 6f) * 1f, botY, bw, 34f), "150KB痛车对比", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                DevNetStressTester.StartPaintCompareTest();
            }
            if (GUI.Button(new Rect(area.x + 8f + (bw + 6f) * 2f, botY, bw, 34f),
                isRunning ? "停止当前压测" : "开始手动压测",
                isRunning ? _stBtnDanger : _stBtnGood))
            {
                ArmClickBlock(0.28f);
                DevNetStressTester.StartManualStress();
            }
            if (GUI.Button(new Rect(area.x + 8f + (bw + 6f) * 3f, botY, bw, 34f), "自动阶梯摸底", _stBtnGood))
            {
                ArmClickBlock(0.28f);
                DevNetStressTester.StartAutoLadderStress();
            }
            if (GUI.Button(new Rect(area.x + 8f + (bw + 6f) * 4f, botY, bw, 34f), "导出中文报告", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevNetStressTester.ExportReportToDisk("手动导出快照");
            }
            if (GUI.Button(new Rect(area.x + 8f + (bw + 6f) * 5f, botY, bw, 34f), "恢复正常网络", _stBtn))
            {
                ArmClickBlock(0.28f);
                DevNetStressTester.ResetNetSim();
                DevCheatState.Notify("已恢复正常网络（0ms / 0% 丢包）");
            }
        }

        // ==================== 通用行控件 ====================

        private static void DrawToggleRow(Rect row, string title, string desc, bool value, Action<bool> setter)
        {
            DrawFilledBox(row, _stHeader);
            GUI.Label(new Rect(row.x + 8f, row.y + 1f, row.width - 110f, 18f), title, _stBody);
            GUI.Label(new Rect(row.x + 8f, row.y + 19f, row.width - 110f, 16f), desc, _stSub);
            if (GUI.Button(new Rect(row.xMax - 94f, row.y + 6f, 86f, 26f),
                value ? "已开启" : "已关闭", value ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                setter(!value);
            }
        }

        private static void DrawActionRow(Rect row, string label, string b1Text, Action b1Act, string b2Text, Action b2Act)
        {
            DrawFilledBox(row, _stCard);
            GUI.Label(new Rect(row.x + 8f, row.y + 7f, row.width - 154f, 22f), label, _stBody);
            if (GUI.Button(new Rect(row.xMax - 142f, row.y + 5f, 64f, 26f), b1Text, _stBtn))
            {
                ArmClickBlock(0.28f);
                b1Act();
            }
            if (GUI.Button(new Rect(row.xMax - 72f, row.y + 5f, 64f, 26f), b2Text, _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                b2Act();
            }
        }
    }

    internal static class DevToolkitInputShieldPatches
    {
        [HarmonyPatch(
            typeof(GraphicRaycaster),
            nameof(GraphicRaycaster.Raycast),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterRaycastPrefix()
        {
            if (!DevToolkitPanelUI.ShouldBlockWorldInput()) return true;
            return false;
        }

        [HarmonyPatch(
            typeof(EventSystem),
            nameof(EventSystem.RaycastAll),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnEventSystemRaycastAllPrefix(Il2CppSystem.Collections.Generic.List<RaycastResult> __1)
        {
            if (!DevToolkitPanelUI.ShouldBlockWorldInput()) return true;
            if (__1 != null) __1.Clear();
            return false;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObject0Postfix(ref bool __result)
        {
            if (!__result && DevToolkitPanelUI.ShouldBlockWorldInput())
                __result = true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObject1Postfix(ref bool __result)
        {
            if (!__result && DevToolkitPanelUI.ShouldBlockWorldInput())
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenPostfix(ref bool __result)
        {
            if (!__result && DevToolkitPanelUI.IsPanelOpen)
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMousePostfix(ref bool __result)
        {
            if (__result && DevToolkitPanelUI.ShouldBlockWorldInput())
                __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsPostfix(ref bool __result)
        {
            if (__result && DevToolkitPanelUI.ShouldBlockWorldInput())
                __result = false;
        }

        [HarmonyPatch(typeof(MouseController), nameof(MouseController.IsMouseOverUI))]
        [HarmonyPostfix]
        public static void OnMouseIsOverUIPostfix(ref bool __result)
        {
            if (!__result && DevToolkitPanelUI.ShouldBlockWorldInput())
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]
        [HarmonyPrefix]
        public static bool OnTryOpenPlayerPanelPrefix()
        {
            if (DevToolkitPanelUI.IsPanelOpen)
            {
                DevToolkitPanelUI.ArmClickBlock(0.28f);
                DevToolkitPanelUI.ArmTabSuppress(0.24f);
                DevToolkitPanelUI.SetPanelOpen(false);
                return false;
            }
            if (DevToolkitPanelUI.ShouldSuppressPlayerPanel())
            {
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]
        [HarmonyPrefix]
        public static bool OnTryClosePanelsPrefix(ref bool __result)
        {
            if (DevToolkitPanelUI.IsPanelOpen)
            {
                DevToolkitPanelUI.ArmClickBlock(0.28f);
                DevToolkitPanelUI.ArmTabSuppress(0.24f);
                DevToolkitPanelUI.SetPanelOpen(false);
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnUpdateCharacterInputPrefix(CharacterInput __instance)
        {
            if (!DevToolkitPanelUI.ShouldBlockWorldInput()) return true;

            if (__instance != null)
            {
                __instance.movementInput = Vector2.zero;
                __instance.keyboardSprintToggleFlag = false;
                __instance.controllerSprintFlag = false;
            }

            var player = GameController.instance != null ? GameController.instance.playerCharacter : null;
            if (player != null)
            {
                player.movementInput = Vector2.zero;
                player._movementInput = Vector2.zero;
                player.runningFrameFlag = 0;
                player.RunInput(false);
                player.currentVelocity = Vector2.zero;
            }
            return false;
        }
    }
}
