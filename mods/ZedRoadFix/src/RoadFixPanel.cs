using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedRoadFix
{
    public sealed class RoadFixPanelBehaviour : MonoBehaviour
    {
        public RoadFixPanelBehaviour(IntPtr ptr) : base(ptr) { }

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
        }

        private void Update()
        {
            RoadFixPanelUI.HandleHotkeys();
        }

        private void LateUpdate()
        {
            RoadFixPanelUI.MaintainCursorWhenOpen();
        }

        private void OnGUI()
        {
            RoadFixPanelUI.DrawGUI();
        }

        private void OnDestroy()
        {
            RoadFixPanelUI.OnDestroyed();
        }
    }

    internal static class RoadFixPanelUI
    {
        public static bool IsPanelOpen { get; private set; }
        private static bool _hasClickBlockArm;
        private static float _blockWorldInputUntil = -10f;
        private static int _activeTab = 0; // 0 = Road Network & Map, 1 = Driving Comfort & Save Safety, 2 = Navigation & Autopilot
        private static string _toastMessage = "";
        private static float _toastUntil = -10f;

        private static bool _stylesInit;
        private static Font _uiFont;
        private static Texture2D _texBgDark;
        private static Texture2D _texBgCard;
        private static Texture2D _texBgHeader;
        private static Texture2D _texAmber;
        private static Texture2D _texBorder;
        private static Texture2D _texBtnNormal;
        private static Texture2D _texBtnPrimary;
        private static Texture2D _texBtnGood;

        private static GUIStyle _stPanel;
        private static GUIStyle _stCard;
        private static GUIStyle _stHeader;
        private static GUIStyle _stAmberStrip;
        private static GUIStyle _stBorderLine;
        private static GUIStyle _stBtn;
        private static GUIStyle _stBtnPrimary;
        private static GUIStyle _stBtnGood;
        private static GUIStyle _stTitle;
        private static GUIStyle _stSub;
        private static GUIStyle _stBody;
        private static GUIStyle _stGood;
        private static GUIStyle _stAmberText;
        private static GUIStyle _stWarnText;

        public static void ArmClickBlock(float seconds = 0.28f)
        {
            float t = Time.unscaledTime + seconds;
            if (t > _blockWorldInputUntil) _blockWorldInputUntil = t;
            _hasClickBlockArm = true;
        }

        public static bool ShouldBlockWorldInput()
        {
            if (IsPanelOpen) return true;
            if (!_hasClickBlockArm) return false;
            if (Time.unscaledTime < _blockWorldInputUntil) return true;
            _hasClickBlockArm = false;
            return false;
        }

        private static void SetPanelOpen(bool open)
        {
            if (IsPanelOpen == open) return;
            IsPanelOpen = open;
            if (open)
            {
                try
                {
                    Cursor.visible = true;
                    Cursor.lockState = CursorLockMode.None;
                    MouseController.InvalidateCursorCache();
                }
                catch { }
            }
            else
            {
                try
                {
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
                KeyCode toggleKey = ZedRoadFixPlugin.TogglePanelKey.Value;
                if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
                {
                    ArmClickBlock(0.30f);
                    SetPanelOpen(!IsPanelOpen);
                }
                else if (IsPanelOpen && Input.GetKeyDown(KeyCode.Escape))
                {
                    ArmClickBlock(0.30f);
                    SetPanelOpen(false);
                }
            }
            catch { }
        }

        public static void OnDestroyed()
        {
            IsPanelOpen = false;
            _hasClickBlockArm = false;
        }

        private static void ShowToast(string msg)
        {
            _toastMessage = msg ?? "";
            _toastUntil = Time.unscaledTime + 3.0f;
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
            Font fallbackFont = _uiFont != null ? _uiFont : GUI.skin.font;

            // Vanilla wasteland charcoal + amber gold palette (zero Emoji, zero GUI.DrawTexture, zero new RectOffset)
            _texBgDark = MakeSolidTex(new Color(0.075f, 0.075f, 0.078f, 0.96f));    // #131314
            _texBgCard = MakeSolidTex(new Color(0.110f, 0.114f, 0.125f, 0.96f));    // #1C1D20
            _texBgHeader = MakeSolidTex(new Color(0.094f, 0.098f, 0.110f, 0.98f));  // #18191C
            _texAmber = MakeSolidTex(new Color(0.851f, 0.502f, 0.161f, 1.00f));     // #D98029
            _texBorder = MakeSolidTex(new Color(0.28f, 0.29f, 0.32f, 1.00f));
            _texBtnNormal = MakeSolidTex(new Color(0.165f, 0.173f, 0.192f, 1.00f));
            _texBtnPrimary = MakeSolidTex(new Color(0.68f, 0.38f, 0.11f, 1.00f));
            _texBtnGood = MakeSolidTex(new Color(0.18f, 0.44f, 0.24f, 1.00f));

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
            _stBtn.hover.background = _texBorder;
            _stBtn.active.background = _texAmber;
            _stBtn.normal.textColor = new Color(0.92f, 0.91f, 0.89f, 1f);
            _stBtn.hover.textColor = Color.white;
            _stBtn.fontSize = 13;

            _stBtnPrimary = new GUIStyle(_stBtn);
            _stBtnPrimary.normal.background = _texBtnPrimary;
            _stBtnPrimary.hover.background = _texAmber;
            _stBtnPrimary.normal.textColor = new Color(1f, 0.97f, 0.92f, 1f);

            _stBtnGood = new GUIStyle(_stBtn);
            _stBtnGood.normal.background = _texBtnGood;
            _stBtnGood.normal.textColor = new Color(0.92f, 1f, 0.93f, 1f);

            _stTitle = new GUIStyle(GUI.skin.label);
            _stTitle.fontSize = 15;
            _stTitle.normal.textColor = new Color(0.96f, 0.92f, 0.85f, 1f);
            _stTitle.alignment = TextAnchor.MiddleLeft;

            _stBody = new GUIStyle(GUI.skin.label);
            _stBody.fontSize = 13;
            _stBody.normal.textColor = new Color(0.90f, 0.91f, 0.92f, 1f);
            _stBody.alignment = TextAnchor.MiddleLeft;

            _stSub = new GUIStyle(GUI.skin.label);
            _stSub.fontSize = 12;
            _stSub.normal.textColor = new Color(0.66f, 0.68f, 0.72f, 1f);
            _stSub.alignment = TextAnchor.MiddleLeft;

            _stGood = new GUIStyle(_stBody);
            _stGood.normal.textColor = new Color(0.36f, 0.84f, 0.48f, 1f);

            _stAmberText = new GUIStyle(_stBody);
            _stAmberText.normal.textColor = new Color(0.93f, 0.62f, 0.24f, 1f);

            _stWarnText = new GUIStyle(_stBody);
            _stWarnText.normal.textColor = new Color(0.95f, 0.44f, 0.38f, 1f);

            if (fallbackFont != null) ApplyFontToAllStyles(fallbackFont);
        }

        private static void ApplyFontToAllStyles(Font f)
        {
            if (f == null) return;
            _stBtn.font = f;
            _stBtnPrimary.font = f;
            _stBtnGood.font = f;
            _stTitle.font = f;
            _stBody.font = f;
            _stSub.font = f;
            _stGood.font = f;
            _stAmberText.font = f;
            _stWarnText.font = f;
        }

        private static void DrawFilledBox(Rect r, GUIStyle st)
        {
            GUI.Box(r, "", st);
        }

        public static void DrawGUI()
        {
            if (!IsPanelOpen) return;

            EnsureStyles();

            float w = 688f;
            float h = 576f;
            float x = (Screen.width - w) * 0.5f;
            float y = (Screen.height - h) * 0.5f;
            Rect win = new Rect(x, y, w, h);

            if (Event.current != null &&
                (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseUp) &&
                win.Contains(Event.current.mousePosition))
            {
                ArmClickBlock(0.28f);
            }

            // Outer frame & header
            DrawFilledBox(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), _stBorderLine);
            DrawFilledBox(win, _stPanel);
            DrawFilledBox(new Rect(x, y, w, 40f), _stHeader);
            DrawFilledBox(new Rect(x, y, w, 3f), _stAmberStrip);

            string hotkeyName = ZedRoadFixPlugin.TogglePanelKey.Value.ToString();
            GUI.Label(new Rect(x + 14f, y + 6f, w - 120f, 30f),
                $"废土公路畅行修复 ZedRoadFix v{ZedRoadFixPlugin.MOD_VERSION}  ·  路网体检与开关面板 [{hotkeyName}]", _stTitle);

            if (GUI.Button(new Rect(x + w - 42f, y + 7f, 30f, 26f), "X", _stBtn))
            {
                ArmClickBlock(0.30f);
                SetPanelOpen(false);
                return;
            }

            // Health Report Banner Card
            Rect repBox = new Rect(x + 12f, y + 48f, w - 24f, 94f);
            DrawFilledBox(repBox, _stCard);
            DrawHealthReportSummary(repBox);

            // Tabs (3 fixed tabs)
            float tabY = repBox.yMax + 8f;
            float tabW = (w - 36f) / 3f;
            if (GUI.Button(new Rect(x + 12f, tabY, tabW, 30f),
                "1. 路网缝合与大地图", _activeTab == 0 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                _activeTab = 0;
            }
            if (GUI.Button(new Rect(x + 18f + tabW, tabY, tabW, 30f),
                "2. 清障与存档保护", _activeTab == 1 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                _activeTab = 1;
            }
            if (GUI.Button(new Rect(x + 24f + tabW * 2f, tabY, tabW, 30f),
                "3. 导航与自动驾驶", _activeTab == 2 ? _stBtnPrimary : _stBtn))
            {
                ArmClickBlock(0.28f);
                _activeTab = 2;
            }

            // Main Settings Card (7 fixed rows, zero scrollbars)
            Rect bodyBox = new Rect(x + 12f, tabY + 36f, w - 24f, 294f);
            DrawFilledBox(bodyBox, _stCard);
            if (_activeTab == 0)
                DrawTabRoadNetwork(bodyBox);
            else if (_activeTab == 1)
                DrawTabComfortAndSafety(bodyBox);
            else
                DrawTabNavigationAndAutopilot(bodyBox);

            // Bottom Footer Bar (2 rows: status/toast line + action buttons row)
            float footY = bodyBox.yMax + 6f;
            string note = Time.unscaledTime < _toastUntil && !string.IsNullOrEmpty(_toastMessage)
                ? _toastMessage
                : "提示: 第 3 页导航与自动驾驶即时生效; 路网缝合与加宽项下次读档生效";
            GUI.Label(new Rect(x + 14f, footY, w - 28f, 24f),
                note, Time.unscaledTime < _toastUntil ? _stGood : _stSub);

            float btnY = footY + 28f;
            if (GUI.Button(new Rect(x + w - 196f, btnY, 100f, 30f), "保存配置", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.SaveConfigSafe();
                ShowToast("已将当前全部开关设置保存至 BepInEx 配置文件!");
            }
            if (GUI.Button(new Rect(x + w - 90f, btnY, 78f, 30f), "关闭", _stBtn))
            {
                ArmClickBlock(0.30f);
                SetPanelOpen(false);
            }
        }

        private static void DrawHealthReportSummary(Rect r)
        {
            var rep = RoadLegacyAndNemesisBridge.LastReport;
            bool showDetails = ZedRoadFixPlugin.EnableHealthSummaryBanner.Value;

            if (!showDetails)
            {
                GUI.Label(new Rect(r.x + 12f, r.y + 8f, r.width - 24f, 24f),
                    "路网体检摘要横幅当前已隐藏（可在第 2 页重新打开）。", _stSub);
                return;
            }

            if (rep == null)
            {
                GUI.Label(new Rect(r.x + 12f, r.y + 12f, r.width - 24f, 24f),
                    "当前尚未进入存档地图 — 进入世界后将自动运行一次无污染路网体检与修复。", _stAmberText);
                GUI.Label(new Rect(r.x + 12f, r.y + 42f, r.width - 24f, 24f),
                    "原版 RoadCache/road.bin 受到保护绝不被覆写；卸载模组即可随时无损还原。", _stSub);
                return;
            }

            string srcTag = rep.LoadedFromSidecar ? "独立缓存热载" : "实时计算";
            GUI.Label(new Rect(r.x + 12f, r.y + 6f, r.width - 24f, 22f),
                $"地图 [{rep.MapIdShort}]  {rep.MapWidth}x{rep.MapHeight} ({rep.ChunkCols}x{rep.ChunkRows}区块)  ·  耗时 {rep.ElapsedMs} ms ({srcTag})",
                _stAmberText);

            GUI.Label(new Rect(r.x + 12f, r.y + 32f, 315f, 22f),
                $"孤立碎片: {rep.BeforeFragments} -> {rep.AfterFragments} 块 (主网 {rep.BeforeMainSharePct:F1}% -> {rep.AfterMainSharePct:F1}%)",
                _stGood);
            GUI.Label(new Rect(r.x + 334f, r.y + 32f, 320f, 22f),
                $"断头端点: {rep.BeforeDeadEnds} -> {rep.AfterDeadEnds} (-{rep.DeadEndDropPct:F1}%)",
                _stGood);

            GUI.Label(new Rect(r.x + 12f, r.y + 58f, 315f, 22f),
                $"荒野真空区: {rep.BeforeWildernessGapWindows} -> {rep.AfterWildernessGapWindows} 片  |  含路区块 {rep.BeforeRoadChunks} -> {rep.AfterRoadChunks}",
                _stBody);
            GUI.Label(new Rect(r.x + 334f, r.y + 58f, 320f, 22f),
                $"新增公里: +{rep.EstimatedAddedKm:F2} km  |  安全保护玩家区: {rep.ProtectedPlayerChunks} 块",
                _stBody);
        }

        private static void DrawTabRoadNetwork(Rect r)
        {
            float rx = r.x + 10f;
            float rw = r.width - 20f;
            float ry = r.y + 8f;
            const float rh = 36f;
            const float gap = 4f;

            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 0, rw, rh),
                "模组总开关 (EnableRoadFix)",
                "关闭后所有路网增强、清障与显色均原样放行",
                ZedRoadFixPlugin.EnableRoadFix.Value,
                v =>
                {
                    ZedRoadFixPlugin.EnableRoadFix.Value = v;
                    if (MapController.instance != null) RoadDrivingComfortPatches.ApplyClearMapRoadColors(MapController.instance);
                    RoadAutopilotPatches.NotifyAutopilotTuningChanged();
                    RoadAutopilotPatches.RefreshNavigationNow();
                    ShowToast(v ? "已启用 ZedRoadFix 总开关，并同步更新配色、导航与自动驾驶！" : "已暂停 ZedRoadFix 总开关，导航与巡航已切回原版参数！");
                });

            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 1, rw, rh),
                "断头路与碎片自动缝合 (DeadEndStitching)",
                "扫描全图孤立路网与半途断头，避水避建筑缝合主干道",
                ZedRoadFixPlugin.EnableDeadEndStitching.Value,
                v => ZedRoadFixPlugin.EnableDeadEndStitching.Value = v);

            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 2, rw, rh),
                "荒野大真空区穿林补路 (WildernessHighways)",
                "探明成片纯无路林海并自动贯通两侧最近主干道",
                ZedRoadFixPlugin.EnableWildernessHighways.Value,
                v => ZedRoadFixPlugin.EnableWildernessHighways.Value = v);

            DrawIntStepRow(new Rect(rx, ry + (rh + gap) * 3, rw, rh),
                "荒野补路触发窗口大小 (GapChunkThreshold)",
                "连续 NxN 区块无路必贯通（默认 6 区块约 576x576 格）",
                ZedRoadFixPlugin.WildernessGapChunkThreshold.Value, 3, 12,
                v => ZedRoadFixPlugin.WildernessGapChunkThreshold.Value = v,
                " 区块");

            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 4, rw, rh),
                "孤立 POI 与钢铁秩序基地接网 (PoiAndNemesisLinks)",
                "打通未连路地点，并自动发现 ZedNemesis 前哨/司令部大门接通公路",
                ZedRoadFixPlugin.EnablePoiAndNemesisLinks.Value,
                v => ZedRoadFixPlugin.EnablePoiAndNemesisLinks.Value = v);

            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 5, rw, rh),
                "[可选] 环岛外环公路 (CoastalRingRoad)",
                "默认关闭；沿岛屿安全陆缘串联一条环岛通道，适合绕开中心尸潮",
                ZedRoadFixPlugin.EnableCoastalRingRoad.Value,
                v => ZedRoadFixPlugin.EnableCoastalRingRoad.Value = v);

            // Row 6: Clear map road colors + refresh loaded chunk textures button
            Rect row6 = new Rect(rx, ry + (rh + gap) * 6, rw, rh);
            DrawFilledBox(row6, _stHeader);
            GUI.Label(new Rect(row6.x + 8f, row6.y + 1f, rw - 232f, 18f), "大地图公路高对比清晰显色 (ClearMapRoadColors)", _stBody);
            GUI.Label(new Rect(row6.x + 8f, row6.y + 18f, rw - 232f, 16f), "增强柏油与土路辨识度；老档已探索区域可点右侧按钮即时刷亮", _stSub);

            bool clearColorOn = ZedRoadFixPlugin.EnableClearMapRoadColors.Value;
            if (GUI.Button(new Rect(row6.xMax - 220f, row6.y + 5f, 102f, 26f),
                clearColorOn ? "已开启" : "已关闭", clearColorOn ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                bool nextColor = !clearColorOn;
                ZedRoadFixPlugin.EnableClearMapRoadColors.Value = nextColor;
                if (MapController.instance != null) RoadDrivingComfortPatches.ApplyClearMapRoadColors(MapController.instance);
                ShowToast(nextColor ? "已应用大地图清晰公路配色（可点右侧「刷亮旧图」刷新已探索区域）!" : "已恢复原版地图公路配色!");
            }
            if (GUI.Button(new Rect(row6.xMax - 110f, row6.y + 5f, 102f, 26f), "刷亮旧图", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                var mc = MapController.instance;
                if (mc == null)
                {
                    ShowToast("请先进入存档世界后再点击「刷亮旧图」!");
                }
                else
                {
                    int refreshed = RoadDrivingComfortPatches.RefreshLoadedChunkMapTextures(mc);
                    ShowToast($"已重绘 {refreshed} 个已加载区块的大地图公路色彩！按 M 即可查看");
                }
            }
        }

        private static void DrawTabComfortAndSafety(Rect r)
        {
            float rx = r.x + 10f;
            float rw = r.width - 20f;
            float ry = r.y + 8f;
            const float rh = 36f;
            const float gap = 4f;

            // Row 0: AccidentWreckMode cycle button
            Rect row0 = new Rect(rx, ry + (rh + gap) * 0, rw, rh);
            DrawFilledBox(row0, _stHeader);
            GUI.Label(new Rect(row0.x + 8f, row0.y + 1f, rw - 175f, 18f), "路中车祸残骸处理策略 (AccidentWreckMode)", _stBody);
            GUI.Label(new Rect(row0.x + 8f, row0.y + 18f, rw - 175f, 16f), "默认靠边减薄：腾空路面中轴同时保留约三成可摸物资废车", _stSub);
            var curMode = ZedRoadFixPlugin.AccidentMode.Value;
            string modeLabel = curMode == AccidentWreckMode.Vanilla ? "原版不动" :
                               curMode == AccidentWreckMode.ShoulderThinning ? "靠边减薄" : "全部清空";
            if (GUI.Button(new Rect(row0.xMax - 150f, row0.y + 5f, 142f, 26f), modeLabel,
                curMode == AccidentWreckMode.Vanilla ? _stBtn : _stBtnGood))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.AccidentMode.Value = (AccidentWreckMode)(((int)curMode + 1) % 3);
            }

            // Row 1: Density + MinClearLaneTiles combined row
            Rect row1 = new Rect(rx, ry + (rh + gap) * 1, rw, rh);
            DrawFilledBox(row1, _stHeader);
            GUI.Label(new Rect(row1.x + 8f, row1.y + 8f, 148f, 20f), "减薄保留倍率/车道:", _stBody);
            int pct = Mathf.RoundToInt(ZedRoadFixPlugin.AccidentDensityMultiplier.Value * 100f);
            if (GUI.Button(new Rect(row1.x + 162f, row1.y + 6f, 28f, 24f), "-", _stBtn))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.AccidentDensityMultiplier.Value = Mathf.Clamp(ZedRoadFixPlugin.AccidentDensityMultiplier.Value - 0.10f, 0.05f, 1.0f);
            }
            GUI.Label(new Rect(row1.x + 194f, row1.y + 7f, 52f, 22f), $"{pct}%", _stAmberText);
            if (GUI.Button(new Rect(row1.x + 246f, row1.y + 6f, 28f, 24f), "+", _stBtn))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.AccidentDensityMultiplier.Value = Mathf.Clamp(ZedRoadFixPlugin.AccidentDensityMultiplier.Value + 0.10f, 0.05f, 1.0f);
            }

            GUI.Label(new Rect(row1.x + 296f, row1.y + 8f, 128f, 20f), "中轴畅通格宽:", _stBody);
            int lane = ZedRoadFixPlugin.MinClearLaneTiles.Value;
            if (GUI.Button(new Rect(row1.xMax - 150f, row1.y + 6f, 28f, 24f), "-", _stBtn))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.MinClearLaneTiles.Value = Math.Clamp(lane - 1, 1, 12);
            }
            GUI.Label(new Rect(row1.xMax - 114f, row1.y + 7f, 64f, 22f), $"{lane} 格", _stAmberText);
            if (GUI.Button(new Rect(row1.xMax - 40f, row1.y + 6f, 28f, 24f), "+", _stBtn))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.MinClearLaneTiles.Value = Math.Clamp(lane + 1, 1, 12);
            }

            // Row 2: Shoulder tree clearance + extra tiles
            DrawToggleWithStepRow(new Rect(rx, ry + (rh + gap) * 2, rw, rh),
                "路肩退树防剐蹭 (ShoulderClearance)",
                "把贴路密树与灌木向外额外推开，大车会车零剐蹭",
                ZedRoadFixPlugin.EnableShoulderClearance.Value,
                v => ZedRoadFixPlugin.EnableShoulderClearance.Value = v,
                ZedRoadFixPlugin.ShoulderExtraClearTiles.Value, 0, 4,
                v => ZedRoadFixPlugin.ShoulderExtraClearTiles.Value = v, "格");

            // Row 3: Wide roads for large vehicles + half width
            DrawToggleWithStepRow(new Rect(rx, ry + (rh + gap) * 3, rw, rh),
                "[可选] 大车 / 房车 / 机甲加宽公路 (WideRoads)",
                "在每侧额外拓宽路面宽度，重型车队与拖车掉头丝滑",
                ZedRoadFixPlugin.EnableWideRoadsForLargeVehicles.Value,
                v => ZedRoadFixPlugin.EnableWideRoadsForLargeVehicles.Value = v,
                ZedRoadFixPlugin.ExtraRoadHalfWidth.Value, 1, 2,
                v => ZedRoadFixPlugin.ExtraRoadHalfWidth.Value = v, "格");

            // Row 4: Roadside Facilities
            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 4, rw, rh),
                "[可选] 荒野长途路边休息区 / 加油亭 (RoadsideFacilities)",
                "默认关闭；在新贯通的漫长荒野路段中段少量点缀补给歇脚点",
                ZedRoadFixPlugin.EnableWildernessRoadsideFacilities.Value,
                v => ZedRoadFixPlugin.EnableWildernessRoadsideFacilities.Value = v);

            // Row 5: Legacy save safe patch + Never overwrite road.bin
            Rect row5 = new Rect(rx, ry + (rh + gap) * 5, rw, rh);
            DrawFilledBox(row5, _stHeader);
            GUI.Label(new Rect(row5.x + 8f, row5.y + 1f, rw - 290f, 18f), "老存档保护 (LegacyPatch / 原版缓存锁)", _stBody);
            GUI.Label(new Rect(row5.x + 8f, row5.y + 18f, rw - 290f, 16f), "自动避让玩家家12格，且绝不覆写原版 road.bin", _stSub);

            bool legOn = ZedRoadFixPlugin.EnableLegacySaveSafePatch.Value;
            if (GUI.Button(new Rect(row5.xMax - 270f, row5.y + 5f, 128f, 26f),
                legOn ? "老档增量:开" : "老档增量:关", legOn ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.EnableLegacySaveSafePatch.Value = !legOn;
            }
            bool lockOn = ZedRoadFixPlugin.NeverOverwriteVanillaRoadBin.Value;
            if (GUI.Button(new Rect(row5.xMax - 134f, row5.y + 5f, 126f, 26f),
                lockOn ? "零覆写锁:开" : "零覆写锁:关", lockOn ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                ZedRoadFixPlugin.NeverOverwriteVanillaRoadBin.Value = !lockOn;
            }

            // Row 6: Health Summary Banner Toggle
            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 6, rw, rh),
                "顶部路网体检对比摘要栏 (HealthSummaryBanner)",
                "展示碎片数、断头降幅、荒野清零与受保护玩家区计数",
                ZedRoadFixPlugin.EnableHealthSummaryBanner.Value,
                v => ZedRoadFixPlugin.EnableHealthSummaryBanner.Value = v);
        }

        private static void DrawTabNavigationAndAutopilot(Rect r)
        {
            float rx = r.x + 10f;
            float rw = r.width - 20f;
            float ry = r.y + 8f;
            const float rh = 36f;
            const float gap = 4f;

            // Row 0: Road Navigation Preference cycle button
            Rect row0 = new Rect(rx, ry + (rh + gap) * 0, rw, rh);
            DrawFilledBox(row0, _stHeader);
            GUI.Label(new Rect(row0.x + 8f, row0.y + 1f, rw - 178f, 18f), "导航公路优先策略 (NavRoadPreference)", _stBody);
            GUI.Label(new Rect(row0.x + 8f, row0.y + 18f, rw - 178f, 16f), "提高野地代价并禁止跨弯直切树林，封顶公路局部小障不抬价", _stSub);
            var curPref = ZedRoadFixPlugin.NavRoadPreference.Value;
            string prefLabel = curPref == RoadNavPreference.Vanilla ? "原版默认" :
                               curPref == RoadNavPreference.PreferRoads ? "公路优先(5x)" : "严格公路(12x)";
            if (GUI.Button(new Rect(row0.xMax - 152f, row0.y + 5f, 144f, 26f), prefLabel,
                curPref == RoadNavPreference.Vanilla ? _stBtn : _stBtnGood))
            {
                ArmClickBlock(0.28f);
                var nextPref = (RoadNavPreference)(((int)curPref + 1) % 3);
                ZedRoadFixPlugin.NavRoadPreference.Value = nextPref;
                RoadAutopilotPatches.RefreshNavigationNow();
                string nextText = nextPref == RoadNavPreference.Vanilla ? "原版默认（允许抄野地近路）" :
                                  nextPref == RoadNavPreference.PreferRoads ? "公路优先（5倍避野地+禁切树林）" : "严格公路（12倍坚定沿路走）";
                ShowToast("导航偏好已切换为: " + nextText + "，并已即时刷新路线！");
            }

            // Row 1: Map preview & walk waypoint route uses roads
            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 1, rw, rh),
                "大地图 / 徒步标点预览线沿公路走 (NavMapPreviewUseRoads)",
                "未上车按 M 标点时同步按驾车公路路网绘出预估蓝线，告别直穿林海",
                ZedRoadFixPlugin.NavMapPreviewUseRoads.Value,
                v =>
                {
                    ZedRoadFixPlugin.NavMapPreviewUseRoads.Value = v;
                    RoadAutopilotPatches.RefreshNavigationNow();
                    ShowToast(v ? "大地图与徒步预览线已开启沿公路规划并刷新！" : "大地图与徒步预览线已切回原版直穿路线！");
                });

            // Row 2: Autopilot driving style cycle button
            Rect row2 = new Rect(rx, ry + (rh + gap) * 2, rw, rh);
            DrawFilledBox(row2, _stHeader);
            GUI.Label(new Rect(row2.x + 8f, row2.y + 1f, rw - 178f, 18f), "自动驾驶巡航与过弯档位 (AutopilotDriveStyle)", _stBody);
            GUI.Label(new Rect(row2.x + 8f, row2.y + 18f, rw - 178f, 16f), "提升高速/土路巡航与过弯横向加速度，手动微调后更快无缝接管", _stSub);
            var curStyle = ZedRoadFixPlugin.AutopilotDriveStyle.Value;
            string styleLabel = curStyle == AutopilotDrivingStyle.Vanilla ? "原版保守" :
                                curStyle == AutopilotDrivingStyle.Cruising ? "顺畅巡航(推荐)" : "废土高速";
            if (GUI.Button(new Rect(row2.xMax - 152f, row2.y + 5f, 144f, 26f), styleLabel,
                curStyle == AutopilotDrivingStyle.Vanilla ? _stBtn : _stBtnGood))
            {
                ArmClickBlock(0.28f);
                var nextStyle = (AutopilotDrivingStyle)(((int)curStyle + 1) % 3);
                ZedRoadFixPlugin.AutopilotDriveStyle.Value = nextStyle;
                RoadAutopilotPatches.NotifyAutopilotTuningChanged();
                string nextText = nextStyle == AutopilotDrivingStyle.Vanilla ? "原版保守 (11 m/s)" :
                                  nextStyle == AutopilotDrivingStyle.Cruising ? "顺畅巡航 (16.5 m/s)" : "废土高速 (22 m/s)";
                ShowToast("自动驾驶档位已即时切换为: " + nextText + "！");
            }

            // Row 3: Smart wheelbase matching vehicle length
            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 3, rw, rh),
                "自适应车长轴距防画龙 (SmartWheelbase)",
                "自动读取车辆尺寸与碰撞箱计算转向轴距，长轴卡车和房车过弯更稳",
                ZedRoadFixPlugin.EnableAutopilotSmartWheelbase.Value,
                v =>
                {
                    ZedRoadFixPlugin.EnableAutopilotSmartWheelbase.Value = v;
                    RoadAutopilotPatches.NotifyAutopilotTuningChanged();
                    ShowToast(v ? "已启用自适应车长轴距调校！" : "已恢复原版统一 2.8m 轴距！");
                });

            // Row 4: Anti-stubborn stuck & flimsy prop tolerance
            DrawBoolRow(new Rect(rx, ry + (rh + gap) * 4, rw, rh),
                "防小杂物误卡 & 增强脱困耐心 (AntiStubbornStuck)",
                "对中等血量可碎小障碍少刹停，并额外保留脱困尝试机会减少轻易中断",
                ZedRoadFixPlugin.EnableAutopilotAntiStubbornStuck.Value,
                v =>
                {
                    ZedRoadFixPlugin.EnableAutopilotAntiStubbornStuck.Value = v;
                    ShowToast(v ? "已开启小障碍放行与增强脱困耐心保护！" : "已恢复原版障碍判定与退车次数上限！");
                });

            // Row 5: Immediate manual refresh route action
            Rect row5 = new Rect(rx, ry + (rh + gap) * 5, rw, rh);
            DrawFilledBox(row5, _stHeader);
            GUI.Label(new Rect(row5.x + 8f, row5.y + 1f, rw - 178f, 18f), "立即刷新导航路网并重算当前路线", _stBody);
            GUI.Label(new Rect(row5.x + 8f, row5.y + 18f, rw - 178f, 16f), "清空寻路底图缓存，立刻让正在行驶的车航或 M 图蓝线按当前偏好重算", _stSub);
            if (GUI.Button(new Rect(row5.xMax - 152f, row5.y + 5f, 144f, 26f), "立即刷新路线", _stBtnPrimary))
            {
                ArmClickBlock(0.28f);
                RoadAutopilotPatches.RefreshNavigationNow();
                ShowToast("已清空寻路缓存并立即触发当前路线重算！");
            }

            // Row 6: Live autopilot status readout
            Rect row6 = new Rect(rx, ry + (rh + gap) * 6, rw, rh);
            DrawFilledBox(row6, _stHeader);
            string liveText = RoadAutopilotPatches.GetLiveAutopilotStatusText();
            bool isDrivingAny = !liveText.Contains("未在驾驶位");
            GUI.Label(new Rect(row6.x + 10f, row6.y + 7f, rw - 20f, 22f), liveText, isDrivingAny ? _stAmberText : _stSub);
        }

        private static void DrawBoolRow(Rect row, string title, string desc, bool value, Action<bool> setter)
        {
            DrawFilledBox(row, _stHeader);
            GUI.Label(new Rect(row.x + 8f, row.y + 1f, row.width - 130f, 18f), title, _stBody);
            GUI.Label(new Rect(row.x + 8f, row.y + 18f, row.width - 130f, 16f), desc, _stSub);
            if (GUI.Button(new Rect(row.xMax - 110f, row.y + 5f, 102f, 26f),
                value ? "已开启" : "已关闭", value ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                setter(!value);
            }
        }

        private static void DrawIntStepRow(Rect row, string title, string desc, int cur, int min, int max, Action<int> setter, string unit)
        {
            DrawFilledBox(row, _stHeader);
            GUI.Label(new Rect(row.x + 8f, row.y + 1f, row.width - 175f, 18f), title, _stBody);
            GUI.Label(new Rect(row.x + 8f, row.y + 18f, row.width - 175f, 16f), desc, _stSub);

            if (GUI.Button(new Rect(row.xMax - 150f, row.y + 6f, 28f, 24f), "-", _stBtn))
            {
                ArmClickBlock(0.28f);
                setter(Math.Clamp(cur - 1, min, max));
            }
            GUI.Label(new Rect(row.xMax - 114f, row.y + 7f, 68f, 22f), $"{cur}{unit}", _stAmberText);
            if (GUI.Button(new Rect(row.xMax - 40f, row.y + 6f, 28f, 24f), "+", _stBtn))
            {
                ArmClickBlock(0.28f);
                setter(Math.Clamp(cur + 1, min, max));
            }
        }

        private static void DrawToggleWithStepRow(
            Rect row, string title, string desc,
            bool curBool, Action<bool> boolSetter,
            int curInt, int min, int max, Action<int> intSetter, string unit)
        {
            DrawFilledBox(row, _stHeader);
            GUI.Label(new Rect(row.x + 8f, row.y + 1f, row.width - 270f, 18f), title, _stBody);
            GUI.Label(new Rect(row.x + 8f, row.y + 18f, row.width - 270f, 16f), desc, _stSub);

            if (GUI.Button(new Rect(row.xMax - 252f, row.y + 5f, 94f, 26f),
                curBool ? "已开启" : "已关闭", curBool ? _stBtnGood : _stBtn))
            {
                ArmClickBlock(0.28f);
                boolSetter(!curBool);
            }
            if (GUI.Button(new Rect(row.xMax - 150f, row.y + 6f, 28f, 24f), "-", _stBtn))
            {
                ArmClickBlock(0.28f);
                intSetter(Math.Clamp(curInt - 1, min, max));
            }
            GUI.Label(new Rect(row.xMax - 114f, row.y + 7f, 64f, 22f), $"+{curInt}{unit}", _stAmberText);
            if (GUI.Button(new Rect(row.xMax - 40f, row.y + 6f, 28f, 24f), "+", _stBtn))
            {
                ArmClickBlock(0.28f);
                intSetter(Math.Clamp(curInt + 1, min, max));
            }
        }
    }

    internal static class RoadFixInputShieldPatches
    {
        [HarmonyPatch(
            typeof(GraphicRaycaster),
            nameof(GraphicRaycaster.Raycast),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterRaycastPrefix()
        {
            if (!RoadFixPanelUI.ShouldBlockWorldInput()) return true;
            return false;
        }

        [HarmonyPatch(
            typeof(EventSystem),
            nameof(EventSystem.RaycastAll),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnEventSystemRaycastAllPrefix(Il2CppSystem.Collections.Generic.List<RaycastResult> __1)
        {
            if (!RoadFixPanelUI.ShouldBlockWorldInput()) return true;
            if (__1 != null) __1.Clear();
            return false;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObject0Postfix(ref bool __result)
        {
            if (!__result && RoadFixPanelUI.ShouldBlockWorldInput())
                __result = true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObject1Postfix(ref bool __result)
        {
            if (!__result && RoadFixPanelUI.ShouldBlockWorldInput())
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenPostfix(ref bool __result)
        {
            if (!__result && RoadFixPanelUI.IsPanelOpen)
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMousePostfix(ref bool __result)
        {
            if (__result && RoadFixPanelUI.ShouldBlockWorldInput())
                __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsPostfix(ref bool __result)
        {
            if (__result && RoadFixPanelUI.ShouldBlockWorldInput())
                __result = false;
        }

        [HarmonyPatch(typeof(MouseController), nameof(MouseController.IsMouseOverUI))]
        [HarmonyPostfix]
        public static void OnMouseIsOverUIPostfix(ref bool __result)
        {
            if (!__result && RoadFixPanelUI.ShouldBlockWorldInput())
                __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnUpdateCharacterInputPrefix(CharacterInput __instance)
        {
            if (!RoadFixPanelUI.ShouldBlockWorldInput()) return true;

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
