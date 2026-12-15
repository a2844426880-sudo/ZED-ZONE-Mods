using System;
using System.Collections.Generic;
using UnityEngine;
using ZedZone.Net;

namespace ZedCloudWorld
{
    public sealed class CloudWorldUI
    {
        private enum MainTab
        {
            WorldList = 0,
            CreateWorld = 1,
            ImportToken = 2
        }

        private bool _mainWindowOpen = false;
        private bool _inGameMiniOpen = false;
        private MainTab _activeTab = MainTab.WorldList;

        // Window geometry
        private Rect _windowRect = new Rect(-1f, -1f, 840f, 590f);
        private bool _draggingWindow = false;
        private Vector2 _dragOffset = Vector2.zero;

        private Rect _miniRect = new Rect(-1f, 52f, 340f, 200f);

        // Shield rects for uGUI raycast blocking
        private readonly List<Rect> _shieldRects = new List<Rect>();

        // World List tab state
        private Vector2 _worldListScroll = Vector2.zero;
        private string _rollbackWorldId = "";
        private List<int> _rollbackSnapshots = new List<int>();
        private string _rollbackStatus = "";
        private string _confirmForceUnlockId = "";
        private float _confirmForceUnlockUntil = 0f;
        private string _confirmDeleteId = "";
        private float _confirmDeleteUntil = 0f;

        // Create tab state
        private List<LocalSandboxSaveInfo> _localSaves = new List<LocalSandboxSaveInfo>();
        private Vector2 _savesScroll = Vector2.zero;
        private int _selectedSaveIdx = 0;
        private string _createWorldName = "";
        private CloudBackendType _createBackend = CloudBackendType.Folder;
        private string _createFolderPath = "";
        private string _createWebDavUrl = "https://dav.jianguoyun.com/dav/";
        private string _createWebDavUser = "";
        private string _createWebDavPass = "";
        private string _createRoomPassword = "";
        private int _createMaxPlayers = 8;
        private bool _createFriendlyFire = false;
        private string _createFeedback = "";
        private bool _createFeedbackErr = false;
        private string _lastGeneratedToken = "";

        // Import tab state
        private string _importTokenText = "";
        private CloudWorldEntry _importPreviewEntry;
        private string _importDecodeError = "";
        private string _importFolderPath = "";
        private string _importFeedback = "";
        private bool _importFeedbackErr = false;

        // Cached styles & textures (Draw only via GUI.Box with pre-allocated Texture2D backgrounds)
        private bool _stylesInit = false;
        private Font _uiFont;
        private Texture2D _texPanel;
        private Texture2D _texHeader;
        private Texture2D _texCard;
        private Texture2D _texDivider;
        private Texture2D _texBtn;
        private Texture2D _texBtnHover;
        private Texture2D _texBtnActive;
        private Texture2D _texBtnAmber;
        private Texture2D _texBtnDanger;
        private Texture2D _texField;
        private Texture2D _texFieldFocus;
        private Texture2D _texBannerOk;
        private Texture2D _texBannerErr;

        private GUIStyle _boxPanel;
        private GUIStyle _boxHeader;
        private GUIStyle _boxCard;
        private GUIStyle _boxDivider;
        private GUIStyle _boxBannerOk;
        private GUIStyle _boxBannerErr;
        private GUIStyle _btnNormal;
        private GUIStyle _btnTabActive;
        private GUIStyle _btnAmber;
        private GUIStyle _btnDanger;
        private GUIStyle _btnSmall;
        private GUIStyle _fieldStyle;
        private GUIStyle _lblTitle;
        private GUIStyle _lblNormal;
        private GUIStyle _lblMuted;
        private GUIStyle _lblAmber;
        private GUIStyle _lblGreen;
        private GUIStyle _lblRed;
        private GUIStyle _lblWrap;

        public bool IsMainWindowOpen
        {
            get => _mainWindowOpen;
            set
            {
                _mainWindowOpen = value;
                if (!value) _draggingWindow = false;
            }
        }

        public void ToggleMainWindow()
        {
            _mainWindowOpen = !_mainWindowOpen;
            if (!_mainWindowOpen) _draggingWindow = false;
        }

        public void ToggleInGameMiniPanel()
        {
            _inGameMiniOpen = !_inGameMiniOpen;
        }

        public bool ShouldBlockVanillaUIRaycast(Vector2 screenPos)
        {
            if (_shieldRects.Count == 0) return false;
            float guiX = screenPos.x;
            float guiY = Screen.height - screenPos.y;
            for (int i = 0; i < _shieldRects.Count; i++)
            {
                if (_shieldRects[i].Contains(new Vector2(guiX, guiY))) return true;
            }
            return false;
        }

        public bool ShouldBlockVanillaWorldClickAtCurrentMouse()
        {
            return ShouldBlockVanillaUIRaycast(Input.mousePosition);
        }

        public void Draw(CloudWorldManager mgr)
        {
            _shieldRects.Clear();
            if (mgr == null) return;

            bool inMenu = CloudWorldManager.IsInMainMenu();
            bool inGame = CloudWorldManager.IsInGame();
            if (!inMenu && !inGame) return;

            InitStyles();

            if (inMenu)
            {
                DrawMainMenuPillAndOverlays(mgr);
                if (_mainWindowOpen)
                {
                    DrawMainWindow(mgr);
                }
            }
            else if (inGame && mgr.IsHostingCloudWorld)
            {
                DrawInGameHostOverlay(mgr);
            }
        }

        private void DrawMainMenuPillAndOverlays(CloudWorldManager mgr)
        {
            float pillW = 196f;
            float pillH = 34f;
            Rect pillRect = new Rect(Screen.width - pillW - 18f, 16f, pillW, pillH);
            _shieldRects.Add(pillRect);

            string pillLabel = _mainWindowOpen ? "关闭共享云世界 (F7)" : "共享云世界 (F7)";
            if (GUI.Button(pillRect, pillLabel, _mainWindowOpen ? _btnTabActive : _btnAmber))
            {
                ToggleMainWindow();
                if (_mainWindowOpen)
                {
                    mgr.RefreshAllWorldsAsync();
                    _localSaves = mgr.GetLocalHostableSaves();
                }
            }

            float curTopY = 58f;

            // Retry failed upload banner (persistent until retried or dismissed)
            if (mgr.FailedUploadContext != null)
            {
                float rw = Mathf.Min(760f, Screen.width - 40f);
                Rect retryRect = new Rect((Screen.width - rw) * 0.5f, curTopY, rw, 44f);
                _shieldRects.Add(retryRect);
                GUI.Box(retryRect, "", _boxBannerErr);
                GUI.Label(new Rect(retryRect.x + 12f, retryRect.y + 4f, rw - 170f, 36f),
                    $"上次退服云上传失败（本地最新进度安全保留）：[{mgr.FailedUploadContext.Entry?.WorldName}]", _lblNormal);
                if (GUI.Button(new Rect(retryRect.x + rw - 150f, retryRect.y + 7f, 138f, 30f), "立即重试上传", _btnAmber))
                {
                    mgr.RetryFailedUpload();
                }
                curTopY += 52f;
            }

            // Joining overlay strip
            if (mgr.IsJoiningCloudWorld)
            {
                float jw = Mathf.Min(680f, Screen.width - 40f);
                Rect joinRect = new Rect((Screen.width - jw) * 0.5f, curTopY, jw, 44f);
                _shieldRects.Add(joinRect);
                GUI.Box(joinRect, "", _boxBannerOk);
                string statusText = "正在连入队友托管的共享云世界...";
                try
                {
                    var cc = NetCoordClient.instance;
                    if (cc != null && !string.IsNullOrWhiteSpace(cc.joinStatusLocalized))
                        statusText = cc.joinStatusLocalized;
                }
                catch { }
                GUI.Label(new Rect(joinRect.x + 12f, joinRect.y + 4f, jw - 130f, 36f), statusText, _lblAmber);
                if (GUI.Button(new Rect(joinRect.x + jw - 112f, joinRect.y + 7f, 100f, 30f), "取消连接", _btnDanger))
                {
                    mgr.CancelActiveJoin();
                }
                curTopY += 52f;
            }

            // Busy or toast banner
            string msg = mgr.IsBusy ? mgr.BusyMessage : mgr.BannerText;
            bool err = !mgr.IsBusy && mgr.BannerIsError;
            if (!string.IsNullOrEmpty(msg))
            {
                float bw = Mathf.Min(760f, Screen.width - 40f);
                Rect bannerRect = new Rect((Screen.width - bw) * 0.5f, curTopY, bw, 36f);
                _shieldRects.Add(bannerRect);
                GUI.Box(bannerRect, "", err ? _boxBannerErr : _boxBannerOk);
                GUI.Label(new Rect(bannerRect.x + 12f, bannerRect.y + 2f, bw - 24f, 32f), msg, err ? _lblRed : _lblAmber);
            }
        }

        private void DrawInGameHostOverlay(CloudWorldManager mgr)
        {
            var entry = mgr.ActiveHostedEntry;
            if (entry == null) return;

            string code = "";
            try { code = NetCoordClient.instance?.roomCode ?? ""; } catch { }
            string codeTag = string.IsNullOrEmpty(code) ? "码生成中" : code;

            float pillW = 240f;
            float pillH = 28f;
            Rect pillRect = new Rect(Screen.width - pillW - 14f, 10f, pillW, pillH);
            _shieldRects.Add(pillRect);

            if (GUI.Button(pillRect, $"[云世界托管中 | {codeTag}] (F7)", _inGameMiniOpen ? _btnTabActive : _btnSmall))
            {
                ToggleInGameMiniPanel();
            }

            if (!_inGameMiniOpen) return;

            _miniRect.x = Mathf.Clamp(Screen.width - _miniRect.width - 14f, 10f, Screen.width - _miniRect.width - 10f);
            _miniRect.y = 44f;
            _shieldRects.Add(_miniRect);

            GUI.Box(_miniRect, "", _boxPanel);
            GUI.Box(new Rect(_miniRect.x, _miniRect.y, _miniRect.width, 32f), "", _boxHeader);
            GUI.Label(new Rect(_miniRect.x + 10f, _miniRect.y + 4f, _miniRect.width - 50f, 24f),
                $"云世界托管: {entry.WorldName}", _lblAmber);
            if (GUI.Button(new Rect(_miniRect.x + _miniRect.width - 34f, _miniRect.y + 4f, 26f, 22f), "X", _btnSmall))
            {
                _inGameMiniOpen = false;
            }

            float y = _miniRect.y + 40f;
            GUI.Label(new Rect(_miniRect.x + 12f, y, 185f, 24f), $"房间码: {codeTag}", _lblNormal);
            if (!string.IsNullOrEmpty(code))
            {
                if (GUI.Button(new Rect(_miniRect.x + 204f, y, 122f, 24f), "复制房间码", _btnSmall))
                {
                    try { GUIUtility.systemCopyBuffer = code; } catch { }
                    mgr.ShowBanner("房间码已复制: " + code, false, 3f);
                }
            }

            y += 28f;
            int online = 1;
            try { online = Math.Max(1, NetworkManager.instance?.members?.Count ?? 1); } catch { }
            GUI.Label(new Rect(_miniRect.x + 12f, y, _miniRect.width - 24f, 22f),
                $"当前版本: v{entry.LastPulledVersion} | 在线人数: {online}/{entry.MaxPlayers}", _lblMuted);

            y += 30f;
            if (mgr.IsBusy)
            {
                GUI.Label(new Rect(_miniRect.x + 12f, y, _miniRect.width - 24f, 44f), mgr.BusyMessage, _lblAmber);
            }
            else
            {
                if (GUI.Button(new Rect(_miniRect.x + 12f, y, 150f, 32f), "立刻云端备份", _btnNormal))
                {
                    mgr.TriggerInGameCloudBackup();
                }
                if (GUI.Button(new Rect(_miniRect.x + 172f, y, 156f, 32f), "存盘并交棒", _btnAmber))
                {
                    mgr.TriggerInGameHandover();
                }
                y += 38f;
                GUI.Label(new Rect(_miniRect.x + 12f, y, _miniRect.width - 24f, 24f),
                    "提示: 正常经ESC退回主菜单也会自动上传并解锁", _lblMuted);
            }
        }

        private void DrawMainWindow(CloudWorldManager mgr)
        {
            float w = Mathf.Min(840f, Screen.width - 32f);
            float h = Mathf.Min(590f, Screen.height - 80f);
            if (_windowRect.x < 0f || _windowRect.y < 0f)
            {
                _windowRect = new Rect((Screen.width - w) * 0.5f, Mathf.Max(62f, (Screen.height - h) * 0.5f), w, h);
            }
            _windowRect.width = w;
            _windowRect.height = h;
            _windowRect.x = Mathf.Clamp(_windowRect.x, 8f, Mathf.Max(8f, Screen.width - w - 8f));
            _windowRect.y = Mathf.Clamp(_windowRect.y, 8f, Mathf.Max(8f, Screen.height - h - 8f));

            _shieldRects.Add(_windowRect);

            // Title bar drag handling
            Rect headerRect = new Rect(_windowRect.x, _windowRect.y, w, 38f);
            HandleWindowDrag(new Rect(headerRect.x, headerRect.y, w - 180f, 38f));

            GUI.Box(_windowRect, "", _boxPanel);
            GUI.Box(headerRect, "", _boxHeader);
            GUI.Label(new Rect(_windowRect.x + 14f, _windowRect.y + 6f, 420f, 26f),
                "废土云境 - 共享云世界 (Mode 1 · 零成本接力开服) v1.0", _lblTitle);

            if (GUI.Button(new Rect(_windowRect.x + w - 182f, _windowRect.y + 6f, 92f, 26f), "刷新全部", _btnSmall))
            {
                mgr.RefreshAllWorldsAsync();
            }
            if (GUI.Button(new Rect(_windowRect.x + w - 82f, _windowRect.y + 6f, 70f, 26f), "关闭", _btnSmall))
            {
                _mainWindowOpen = false;
                return;
            }

            // Tab bar
            float tabY = _windowRect.y + 46f;
            if (GUI.Button(new Rect(_windowRect.x + 14f, tabY, 150f, 30f), "共享世界列表", _activeTab == MainTab.WorldList ? _btnTabActive : _btnNormal))
            {
                _activeTab = MainTab.WorldList;
            }
            if (GUI.Button(new Rect(_windowRect.x + 172f, tabY, 150f, 30f), "创建共享世界", _activeTab == MainTab.CreateWorld ? _btnTabActive : _btnNormal))
            {
                _activeTab = MainTab.CreateWorld;
                _localSaves = mgr.GetLocalHostableSaves();
                if (_localSaves.Count > 0 && _selectedSaveIdx >= _localSaves.Count) _selectedSaveIdx = 0;
                if (string.IsNullOrEmpty(_createWorldName) && _localSaves.Count > 0) _createWorldName = _localSaves[0].WorldName;
            }
            if (GUI.Button(new Rect(_windowRect.x + 330f, tabY, 150f, 30f), "口令导入世界", _activeTab == MainTab.ImportToken ? _btnTabActive : _btnNormal))
            {
                _activeTab = MainTab.ImportToken;
            }

            // Active MP Profile bar on top-right of tab row
            DrawMpProfileSelector(mgr, new Rect(_windowRect.x + 492f, tabY, w - 506f, 30f));

            GUI.Box(new Rect(_windowRect.x + 14f, tabY + 36f, w - 28f, 1f), "", _boxDivider);

            Rect bodyRect = new Rect(_windowRect.x + 14f, tabY + 42f, w - 28f, h - (tabY - _windowRect.y + 52f));

            switch (_activeTab)
            {
                case MainTab.WorldList:
                    DrawWorldListTab(mgr, bodyRect);
                    break;
                case MainTab.CreateWorld:
                    DrawCreateWorldTab(mgr, bodyRect);
                    break;
                case MainTab.ImportToken:
                    DrawImportTab(mgr, bodyRect);
                    break;
            }
        }

        private void DrawMpProfileSelector(CloudWorldManager mgr, Rect rect)
        {
            var profiles = mgr.GetLocalMpProfiles();
            if (profiles.Count == 0)
            {
                GUI.Label(rect, "无联机角色: 请先在原版【多人联机】建角色", _lblRed);
                return;
            }

            string curId = mgr.ResolveActiveMpProfileId(true);
            int curIdx = profiles.FindIndex(p => string.Equals(p.ProfileId, curId, StringComparison.OrdinalIgnoreCase));
            if (curIdx < 0) curIdx = 0;

            var cur = profiles[curIdx];
            string hcTag = cur.IsHardcore ? "[硬核]" : "";
            GUI.Label(new Rect(rect.x, rect.y + 2f, rect.width - 78f, 26f),
                $"出战角色: {cur.CharacterName}{hcTag}", _lblMuted);
            if (profiles.Count > 1)
            {
                if (GUI.Button(new Rect(rect.x + rect.width - 74f, rect.y + 2f, 74f, 26f), "切换角色", _btnSmall))
                {
                    int next = (curIdx + 1) % profiles.Count;
                    mgr.SetSelectedMpProfile(profiles[next].ProfileId);
                }
            }
        }

        private void DrawWorldListTab(CloudWorldManager mgr, Rect area)
        {
            var worlds = mgr.ConfigData?.Worlds;
            if (worlds == null || worlds.Count == 0)
            {
                GUI.Box(new Rect(area.x, area.y + 10f, area.width, 130f), "", _boxCard);
                GUI.Label(new Rect(area.x + 20f, area.y + 24f, area.width - 40f, 28f),
                    "还没有绑定任何共享云世界。", _lblAmber);
                GUI.Label(new Rect(area.x + 20f, area.y + 54f, area.width - 40f, 44f),
                    "队长可切到【创建共享世界】上传一个沙盒存档并生成小队口令；队友只需切到【口令导入世界】粘贴口令即可一键开玩！", _lblWrap);
                if (GUI.Button(new Rect(area.x + 20f, area.y + 98f, 160f, 30f), "去创建共享世界", _btnAmber))
                {
                    _activeTab = MainTab.CreateWorld;
                    _localSaves = mgr.GetLocalHostableSaves();
                }
                if (GUI.Button(new Rect(area.x + 194f, area.y + 98f, 160f, 30f), "我有口令去导入", _btnNormal))
                {
                    _activeTab = MainTab.ImportToken;
                }
                return;
            }

            float cardH = 114f;
            float rollbackExtra = string.IsNullOrEmpty(_rollbackWorldId) ? 0f : 112f;
            float totalH = worlds.Count * (cardH + 10f) + rollbackExtra + 8f;

            _worldListScroll = GUI.BeginScrollView(area, _worldListScroll, new Rect(0f, 0f, area.width - 20f, Mathf.Max(area.height - 4f, totalH)));
            float y = 4f;
            float cw = area.width - 24f;

            for (int i = 0; i < worlds.Count; i++)
            {
                var w = worlds[i];
                bool showRollback = string.Equals(_rollbackWorldId, w.WorldId, StringComparison.OrdinalIgnoreCase);
                float thisH = cardH + (showRollback ? 110f : 0f);

                Rect card = new Rect(0f, y, cw, thisH);
                GUI.Box(card, "", _boxCard);

                string backendTag = w.BackendType == CloudBackendType.WebDav ? "[WebDAV网盘]" : "[共享同步文件夹]";
                GUI.Label(new Rect(14f, y + 8f, 460f, 26f),
                    $"{w.WorldName}   <color=#D98029>{backendTag}</color>   <color=#999999>本地版本 v{w.LastPulledVersion}</color>", _lblTitle);

                GUIStyle statusStyle = _lblNormal;
                if (w.LiveStatus == CloudWorldLiveStatus.HostedByTeammate) statusStyle = _lblGreen;
                else if (w.LiveStatus == CloudWorldLiveStatus.Idle) statusStyle = _lblAmber;
                else if (w.LiveStatus == CloudWorldLiveStatus.Error) statusStyle = _lblRed;
                GUI.Label(new Rect(14f, y + 36f, cw - 200f, 24f), w.LastStatusMessage ?? "", statusStyle);

                string enterText = w.LiveStatus == CloudWorldLiveStatus.HostedByTeammate ? "一键加入队友" : "进入世界 (开服/加入)";
                bool canEnter = !mgr.IsBusy && !mgr.IsJoiningCloudWorld;
                GUI.enabled = canEnter;
                if (GUI.Button(new Rect(cw - 178f, y + 12f, 164f, 40f), enterText, _btnAmber))
                {
                    mgr.SmartEnterWorld(w);
                }
                GUI.enabled = true;

                // Action row
                float btnY = y + 70f;
                if (GUI.Button(new Rect(14f, btnY, 108f, 28f), "复制小队口令", _btnNormal))
                {
                    string token = ShareTokenCodec.Encode(w);
                    try { GUIUtility.systemCopyBuffer = token; } catch { }
                    mgr.ShowBanner($"已复制 [{w.WorldName}] 小队共享口令到剪贴板！", false, 5f);
                }

                if (GUI.Button(new Rect(130f, btnY, 96f, 28f), "刷新状态", _btnNormal))
                {
                    mgr.RefreshWorldStatusAsync(w);
                }

                if (GUI.Button(new Rect(234f, btnY, 106f, 28f), showRollback ? "收起历史回档" : "历史快照回档", _btnNormal))
                {
                    if (showRollback)
                    {
                        _rollbackWorldId = "";
                    }
                    else
                    {
                        _rollbackWorldId = w.WorldId;
                        _rollbackSnapshots.Clear();
                        _rollbackStatus = "正在拉取云端最近 5 份快照列表...";
                        mgr.ListCloudSnapshotsAsync(w, (vers, err) =>
                        {
                            _rollbackSnapshots = vers ?? new List<int>();
                            _rollbackStatus = string.IsNullOrEmpty(err)
                                ? (_rollbackSnapshots.Count == 0 ? "云端暂无可用快照。" : "选择要恢复的云端快照版本（会先自动备份本地存档）：")
                                : ("拉取快照失败: " + err);
                        });
                    }
                }

                bool confirmingUnlock = string.Equals(_confirmForceUnlockId, w.WorldId, StringComparison.OrdinalIgnoreCase) && Time.unscaledTime < _confirmForceUnlockUntil;
                if (GUI.Button(new Rect(348f, btnY, 118f, 28f), confirmingUnlock ? "确认强制解锁!" : "强制解锁", confirmingUnlock ? _btnDanger : _btnNormal))
                {
                    if (confirmingUnlock)
                    {
                        _confirmForceUnlockId = "";
                        mgr.ForceUnlockWorldAsync(w);
                    }
                    else
                    {
                        _confirmForceUnlockId = w.WorldId;
                        _confirmForceUnlockUntil = Time.unscaledTime + 4f;
                    }
                }

                bool confirmingDel = string.Equals(_confirmDeleteId, w.WorldId, StringComparison.OrdinalIgnoreCase) && Time.unscaledTime < _confirmDeleteUntil;
                if (GUI.Button(new Rect(cw - 114f, btnY, 100f, 28f), confirmingDel ? "确认移除!" : "移除绑定", confirmingDel ? _btnDanger : _btnSmall))
                {
                    if (confirmingDel)
                    {
                        _confirmDeleteId = "";
                        mgr.RemoveWorldEntry(w.WorldId);
                        break;
                    }
                    else
                    {
                        _confirmDeleteId = w.WorldId;
                        _confirmDeleteUntil = Time.unscaledTime + 4f;
                    }
                }

                if (showRollback)
                {
                    float ry = y + 110f;
                    GUI.Box(new Rect(14f, ry, cw - 28f, 1f), "", _boxDivider);
                    GUI.Label(new Rect(14f, ry + 6f, cw - 28f, 24f), _rollbackStatus, _lblMuted);
                    float rx = 14f;
                    for (int k = 0; k < _rollbackSnapshots.Count && k < 5; k++)
                    {
                        int ver = _rollbackSnapshots[k];
                        if (GUI.Button(new Rect(rx, ry + 36f, 110f, 30f), $"回档至 v{ver}", _btnNormal))
                        {
                            mgr.RollbackToSnapshotAsync(w, ver);
                            _rollbackWorldId = "";
                        }
                        rx += 118f;
                    }
                }

                y += thisH + 10f;
            }

            GUI.EndScrollView();
        }

        private void DrawCreateWorldTab(CloudWorldManager mgr, Rect area)
        {
            float leftW = 280f;
            float rightX = area.x + leftW + 14f;
            float rightW = area.width - leftW - 14f;

            // Left: Local sandbox save list
            GUI.Label(new Rect(area.x, area.y, leftW, 24f), "1. 选择要共享的本地沙盒世界:", _lblAmber);
            Rect listArea = new Rect(area.x, area.y + 28f, leftW, area.height - 32f);
            GUI.Box(listArea, "", _boxCard);

            if (_localSaves.Count == 0)
            {
                GUI.Label(new Rect(listArea.x + 12f, listArea.y + 16f, leftW - 24f, 60f),
                    "未找到沙盒世界存档。\n请先在单人游戏建一个沙盒新档并保存退出，再回来刷新。", _lblWrap);
            }
            else
            {
                float viewH = _localSaves.Count * 58f + 6f;
                _savesScroll = GUI.BeginScrollView(
                    new Rect(listArea.x + 4f, listArea.y + 4f, leftW - 8f, listArea.height - 8f),
                    _savesScroll,
                    new Rect(0f, 0f, leftW - 26f, Mathf.Max(listArea.height - 10f, viewH)));
                float sy = 2f;
                for (int i = 0; i < _localSaves.Count; i++)
                {
                    var s = _localSaves[i];
                    bool sel = i == _selectedSaveIdx;
                    string i2 = s.HasSecondIsland ? " [含二岛]" : "";
                    string label = $"{s.WorldName}\n第 {s.InGameDay} 天{i2}";
                    if (GUI.Button(new Rect(2f, sy, leftW - 30f, 52f), label, sel ? _btnTabActive : _btnNormal))
                    {
                        _selectedSaveIdx = i;
                        _createWorldName = s.WorldName;
                    }
                    sy += 56f;
                }
                GUI.EndScrollView();
            }

            // Right: Backend configuration
            GUI.Label(new Rect(rightX, area.y, rightW, 24f), "2. 选择零成本云同步方式 & 房间参数:", _lblAmber);
            float y = area.y + 30f;

            GUI.Label(new Rect(rightX, y, 100f, 26f), "共享世界名称:", _lblNormal);
            _createWorldName = GUI.TextField(new Rect(rightX + 106f, y, rightW - 106f, 26f), _createWorldName ?? "", _fieldStyle);
            y += 34f;

            GUI.Label(new Rect(rightX, y, 100f, 28f), "云同步方式:", _lblNormal);
            if (GUI.Button(new Rect(rightX + 106f, y, 180f, 28f), "共享同步文件夹 (小白推荐)", _createBackend == CloudBackendType.Folder ? _btnTabActive : _btnNormal))
            {
                _createBackend = CloudBackendType.Folder;
            }
            if (GUI.Button(new Rect(rightX + 294f, y, 196f, 28f), "WebDAV 网盘直连 (免装客户端)", _createBackend == CloudBackendType.WebDav ? _btnTabActive : _btnNormal))
            {
                _createBackend = CloudBackendType.WebDav;
            }
            y += 36f;

            if (_createBackend == CloudBackendType.Folder)
            {
                GUI.Label(new Rect(rightX, y, rightW, 38f),
                    "提示: 选择你和队友共享的 OneDrive / 坚果云 / 谷歌云盘本地同步文件夹路径，模组会自动在内创建世界子目录。", _lblWrap);
                y += 40f;
                GUI.Label(new Rect(rightX, y, 100f, 26f), "同步文件夹路径:", _lblNormal);
                _createFolderPath = GUI.TextField(new Rect(rightX + 106f, y, rightW - 106f, 26f), _createFolderPath ?? "", _fieldStyle);
                y += 38f;
            }
            else
            {
                GUI.Label(new Rect(rightX, y, 100f, 26f), "WebDAV 地址:", _lblNormal);
                _createWebDavUrl = GUI.TextField(new Rect(rightX + 106f, y, rightW - 106f, 26f), _createWebDavUrl ?? "", _fieldStyle);
                y += 32f;
                GUI.Label(new Rect(rightX, y, 100f, 26f), "账号 (邮箱/名):", _lblNormal);
                _createWebDavUser = GUI.TextField(new Rect(rightX + 106f, y, rightW - 106f, 26f), _createWebDavUser ?? "", _fieldStyle);
                y += 32f;
                GUI.Label(new Rect(rightX, y, 100f, 26f), "应用密码:", _lblNormal);
                _createWebDavPass = GUI.PasswordField(new Rect(rightX + 106f, y, rightW - 106f, 26f), _createWebDavPass ?? "", '*', _fieldStyle);
                y += 34f;
            }

            GUI.Label(new Rect(rightX, y, 100f, 26f), "房间密码(可选):", _lblNormal);
            _createRoomPassword = GUI.TextField(new Rect(rightX + 106f, y, 150f, 26f), _createRoomPassword ?? "", _fieldStyle);

            GUI.Label(new Rect(rightX + 270f, y, 70f, 26f), "人数上限:", _lblNormal);
            int[] caps = new int[] { 4, 6, 8 };
            for (int c = 0; c < caps.Length; c++)
            {
                int cap = caps[c];
                if (GUI.Button(new Rect(rightX + 342f + c * 42f, y, 38f, 26f), cap.ToString(), _createMaxPlayers == cap ? _btnTabActive : _btnSmall))
                {
                    _createMaxPlayers = cap;
                }
            }
            y += 34f;

            if (GUI.Button(new Rect(rightX, y, 180f, 26f),
                _createFriendlyFire ? "队友伤害: 开启 (点击切换)" : "队友伤害: 关闭 (点击切换)",
                _createFriendlyFire ? _btnDanger : _btnNormal))
            {
                _createFriendlyFire = !_createFriendlyFire;
            }
            y += 36f;

            GUI.enabled = !mgr.IsBusy;
            if (GUI.Button(new Rect(rightX, y, 140f, 34f), "测试云连接", _btnNormal))
            {
                var draft = BuildCreateDraft();
                _createFeedback = "正在测试连接...";
                _createFeedbackErr = false;
                mgr.TestBackendAsync(draft, (ok, msg) =>
                {
                    _createFeedback = msg;
                    _createFeedbackErr = !ok;
                });
            }

            if (GUI.Button(new Rect(rightX + 152f, y, 220f, 34f), "上传存档并生成小队口令", _btnAmber))
            {
                var save = (_selectedSaveIdx >= 0 && _selectedSaveIdx < _localSaves.Count) ? _localSaves[_selectedSaveIdx] : null;
                var draft = BuildCreateDraft();
                _lastGeneratedToken = "";
                _createFeedback = "正在打包并上传世界存档...";
                _createFeedbackErr = false;
                mgr.CreateSharedWorldFromLocalAsync(save, draft, (ok, msg, token) =>
                {
                    _createFeedback = msg;
                    _createFeedbackErr = !ok;
                    if (ok)
                    {
                        _lastGeneratedToken = token;
                        _activeTab = MainTab.WorldList;
                    }
                });
            }
            GUI.enabled = true;

            y += 42f;
            if (!string.IsNullOrEmpty(_createFeedback))
            {
                GUI.Label(new Rect(rightX, y, rightW, 44f), _createFeedback, _createFeedbackErr ? _lblRed : _lblGreen);
            }
        }

        private CloudWorldEntry BuildCreateDraft()
        {
            return new CloudWorldEntry
            {
                WorldName = (_createWorldName ?? "").Trim(),
                BackendType = _createBackend,
                FolderPath = (_createFolderPath ?? "").Trim(),
                WebDavUrl = (_createWebDavUrl ?? "").Trim(),
                WebDavUsername = (_createWebDavUser ?? "").Trim(),
                WebDavPassword = _createWebDavPass ?? "",
                RoomPassword = _createRoomPassword ?? "",
                MaxPlayers = _createMaxPlayers,
                FriendlyFire = _createFriendlyFire
            };
        }

        private void DrawImportTab(CloudWorldManager mgr, Rect area)
        {
            float y = area.y + 8f;
            GUI.Label(new Rect(area.x, y, area.width, 24f),
                "粘贴队长发来的共享世界口令（ZZCW1:...），即可一键同步小队世界配置:", _lblAmber);
            y += 30f;

            string newToken = GUI.TextField(new Rect(area.x, y, area.width - 136f, 28f), _importTokenText ?? "", _fieldStyle);
            if (newToken != _importTokenText)
            {
                _importTokenText = newToken;
                DecodeImportPreview();
            }

            if (GUI.Button(new Rect(area.x + area.width - 126f, y, 126f, 28f), "从剪贴板粘贴", _btnNormal))
            {
                try { _importTokenText = GUIUtility.systemCopyBuffer ?? ""; } catch { }
                DecodeImportPreview();
            }
            y += 38f;

            if (!string.IsNullOrEmpty(_importDecodeError))
            {
                GUI.Label(new Rect(area.x, y, area.width, 28f), _importDecodeError, _lblRed);
                return;
            }

            if (_importPreviewEntry == null)
            {
                GUI.Label(new Rect(area.x, y, area.width, 40f),
                    "提示: 队长在【共享世界列表】点击【复制小队口令】后通过 QQ/微信 发给你即可。", _lblMuted);
                return;
            }

            GUI.Box(new Rect(area.x, y, area.width, 190f), "", _boxCard);
            string bName = _importPreviewEntry.BackendType == CloudBackendType.WebDav ? "WebDAV 网盘直连（免配置地址密码）" : "共享同步文件夹（需指定你本机的共享同步路径）";
            GUI.Label(new Rect(area.x + 14f, y + 12f, area.width - 28f, 26f),
                $"世界名称: {_importPreviewEntry.WorldName}   |   同步方式: {bName}", _lblTitle);
            GUI.Label(new Rect(area.x + 14f, y + 40f, area.width - 28f, 24f),
                $"人数上限: {_importPreviewEntry.MaxPlayers}   |   友伤: {(_importPreviewEntry.FriendlyFire ? "开启" : "关闭")}   |   房间密码: {(string.IsNullOrEmpty(_importPreviewEntry.RoomPassword) ? "无" : "已预设")}", _lblMuted);

            float iy = y + 74f;
            if (_importPreviewEntry.BackendType == CloudBackendType.Folder)
            {
                GUI.Label(new Rect(area.x + 14f, iy, 160f, 26f), "本机共享同步文件夹路径:", _lblNormal);
                _importFolderPath = GUI.TextField(new Rect(area.x + 178f, iy, area.width - 196f, 26f), _importFolderPath ?? "", _fieldStyle);
                iy += 36f;
            }
            else
            {
                GUI.Label(new Rect(area.x + 14f, iy, area.width - 28f, 26f),
                    $"云盘地址: {_importPreviewEntry.WebDavUrl} (子目录: {_importPreviewEntry.RemoteSubPath})", _lblNormal);
                iy += 36f;
            }

            GUI.enabled = !mgr.IsBusy;
            if (GUI.Button(new Rect(area.x + 14f, iy, 190f, 34f), "测试连接并导入到我的列表", _btnAmber))
            {
                var toImport = _importPreviewEntry.Clone();
                if (toImport.BackendType == CloudBackendType.Folder)
                {
                    toImport.FolderPath = (_importFolderPath ?? "").Trim();
                }
                _importFeedback = "正在验证连接...";
                _importFeedbackErr = false;
                mgr.ImportSharedWorld(toImport, (ok, msg) =>
                {
                    _importFeedback = msg;
                    _importFeedbackErr = !ok;
                    if (ok)
                    {
                        _activeTab = MainTab.WorldList;
                    }
                });
            }
            GUI.enabled = true;

            if (!string.IsNullOrEmpty(_importFeedback))
            {
                GUI.Label(new Rect(area.x + 14f, iy + 40f, area.width - 28f, 36f), _importFeedback, _importFeedbackErr ? _lblRed : _lblGreen);
            }
        }

        private void DecodeImportPreview()
        {
            _importFeedback = "";
            if (string.IsNullOrWhiteSpace(_importTokenText))
            {
                _importPreviewEntry = null;
                _importDecodeError = "";
                return;
            }
            if (ShareTokenCodec.TryDecode(_importTokenText, out var parsed, out string err))
            {
                _importPreviewEntry = parsed;
                _importDecodeError = "";
            }
            else
            {
                _importPreviewEntry = null;
                _importDecodeError = err;
            }
        }

        private void HandleWindowDrag(Rect dragArea)
        {
            Event ev = Event.current;
            if (ev == null) return;
            if (ev.type == EventType.MouseDown && ev.button == 0 && dragArea.Contains(ev.mousePosition))
            {
                _draggingWindow = true;
                _dragOffset = ev.mousePosition - new Vector2(_windowRect.x, _windowRect.y);
                ev.Use();
            }
            else if (ev.type == EventType.MouseDrag && _draggingWindow)
            {
                _windowRect.x = ev.mousePosition.x - _dragOffset.x;
                _windowRect.y = ev.mousePosition.y - _dragOffset.y;
                ev.Use();
            }
            else if (ev.type == EventType.MouseUp && _draggingWindow)
            {
                _draggingWindow = false;
                ev.Use();
            }
        }

        private void InitStyles()
        {
            if (_stylesInit && _texPanel != null && _boxPanel != null && _fieldStyle != null) return;

            try { if (_uiFont == null) _uiFont = ToolSelectPanel.GetFont(); } catch { }
            if (_uiFont == null) { try { _uiFont = GUI.skin.font; } catch { } }

            Color colBg = new Color(0.075f, 0.075f, 0.078f, 0.97f);
            Color colBorder = new Color(0.22f, 0.22f, 0.24f, 1.0f);
            Color colHeaderBg = new Color(0.115f, 0.115f, 0.125f, 1.0f);
            Color colAmber = new Color(0.85f, 0.50f, 0.16f, 1.0f);
            Color colAmberBright = new Color(0.95f, 0.60f, 0.22f, 1.0f);

            _texPanel = MakeBorderTex(colBg, colBorder, 0, Color.clear);
            _texHeader = MakeBorderTex(colHeaderBg, colBorder, 3, colAmber);
            _texCard = MakeBorderTex(new Color(0.05f, 0.05f, 0.055f, 0.98f), colBorder, 2, colAmber);
            _texDivider = MakeSolidTex(colBorder);
            _texBtn = MakeBorderTex(new Color(0.13f, 0.13f, 0.14f, 0.98f), colBorder, 0, Color.clear);
            _texBtnHover = MakeBorderTex(new Color(0.18f, 0.18f, 0.20f, 0.98f), new Color(0.36f, 0.36f, 0.38f, 1.0f), 0, Color.clear);
            _texBtnActive = MakeBorderTex(new Color(0.20f, 0.14f, 0.09f, 0.98f), colAmber, 3, colAmberBright);
            _texBtnAmber = MakeBorderTex(new Color(0.72f, 0.41f, 0.12f, 0.98f), colAmberBright, 0, Color.clear);
            _texBtnDanger = MakeBorderTex(new Color(0.58f, 0.16f, 0.14f, 0.98f), new Color(0.85f, 0.30f, 0.25f, 1f), 0, Color.clear);
            _texField = MakeBorderTex(new Color(0.045f, 0.045f, 0.05f, 0.98f), colBorder, 0, Color.clear);
            _texFieldFocus = MakeBorderTex(new Color(0.08f, 0.065f, 0.05f, 0.98f), colAmber, 0, Color.clear);
            _texBannerOk = MakeBorderTex(new Color(0.09f, 0.08f, 0.07f, 0.96f), colAmber, 3, colAmberBright);
            _texBannerErr = MakeBorderTex(new Color(0.18f, 0.06f, 0.06f, 0.96f), new Color(0.86f, 0.28f, 0.25f, 1f), 3, new Color(0.95f, 0.35f, 0.30f, 1f));

            _boxPanel = new GUIStyle(GUI.skin.box);
            _boxPanel.normal.background = _texPanel;

            _boxHeader = new GUIStyle(GUI.skin.box);
            _boxHeader.normal.background = _texHeader;

            _boxCard = new GUIStyle(GUI.skin.box);
            _boxCard.normal.background = _texCard;

            _boxBannerOk = new GUIStyle(GUI.skin.box);
            _boxBannerOk.normal.background = _texBannerOk;

            _boxBannerErr = new GUIStyle(GUI.skin.box);
            _boxBannerErr.normal.background = _texBannerErr;

            _lblNormal = new GUIStyle(GUI.skin.label);
            if (_uiFont != null) _lblNormal.font = _uiFont;
            _lblNormal.fontSize = 13;
            _lblNormal.richText = true;
            _lblNormal.wordWrap = false;
            _lblNormal.alignment = TextAnchor.MiddleLeft;
            _lblNormal.clipping = TextClipping.Clip;
            _lblNormal.normal.textColor = new Color(0.88f, 0.86f, 0.82f);

            _boxDivider = new GUIStyle(_lblNormal);
            _boxDivider.normal.background = _texDivider;

            _lblTitle = new GUIStyle(_lblNormal);
            _lblTitle.fontSize = 14;
            _lblTitle.fontStyle = FontStyle.Bold;
            _lblTitle.normal.textColor = new Color(0.95f, 0.92f, 0.86f);

            _lblMuted = new GUIStyle(_lblNormal);
            _lblMuted.fontSize = 12;
            _lblMuted.normal.textColor = new Color(0.65f, 0.65f, 0.67f);

            _lblAmber = new GUIStyle(_lblNormal);
            _lblAmber.fontStyle = FontStyle.Bold;
            _lblAmber.normal.textColor = new Color(0.94f, 0.62f, 0.24f);

            _lblGreen = new GUIStyle(_lblNormal);
            _lblGreen.fontStyle = FontStyle.Bold;
            _lblGreen.normal.textColor = new Color(0.45f, 0.88f, 0.52f);

            _lblRed = new GUIStyle(_lblNormal);
            _lblRed.fontStyle = FontStyle.Bold;
            _lblRed.normal.textColor = new Color(0.96f, 0.42f, 0.38f);

            _lblWrap = new GUIStyle(_lblNormal);
            _lblWrap.fontSize = 12;
            _lblWrap.wordWrap = true;
            _lblWrap.alignment = TextAnchor.UpperLeft;
            _lblWrap.normal.textColor = new Color(0.78f, 0.76f, 0.72f);

            _btnNormal = new GUIStyle(GUI.skin.button);
            if (_uiFont != null) _btnNormal.font = _uiFont;
            _btnNormal.fontSize = 13;
            _btnNormal.richText = true;
            _btnNormal.normal.background = _texBtn;
            _btnNormal.hover.background = _texBtnHover;
            _btnNormal.active.background = _texBtnActive;
            _btnNormal.normal.textColor = new Color(0.88f, 0.86f, 0.82f);
            _btnNormal.hover.textColor = Color.white;

            _btnTabActive = new GUIStyle(_btnNormal);
            _btnTabActive.normal.background = _texBtnActive;
            _btnTabActive.hover.background = _texBtnActive;
            _btnTabActive.normal.textColor = new Color(1.0f, 0.92f, 0.78f);

            _btnAmber = new GUIStyle(_btnNormal);
            _btnAmber.fontStyle = FontStyle.Bold;
            _btnAmber.normal.background = _texBtnAmber;
            _btnAmber.hover.background = _texBtnAmber;
            _btnAmber.normal.textColor = Color.white;
            _btnAmber.hover.textColor = Color.white;

            _btnDanger = new GUIStyle(_btnNormal);
            _btnDanger.fontStyle = FontStyle.Bold;
            _btnDanger.normal.background = _texBtnDanger;
            _btnDanger.hover.background = _texBtnDanger;
            _btnDanger.normal.textColor = Color.white;

            _btnSmall = new GUIStyle(_btnNormal);
            _btnSmall.fontSize = 12;

            _fieldStyle = new GUIStyle(GUI.skin.textField);
            if (_uiFont != null) _fieldStyle.font = _uiFont;
            _fieldStyle.fontSize = 13;
            _fieldStyle.alignment = TextAnchor.MiddleLeft;
            _fieldStyle.clipping = TextClipping.Clip;
            _fieldStyle.normal.background = _texField;
            _fieldStyle.focused.background = _texFieldFocus;
            _fieldStyle.hover.background = _texFieldFocus;
            _fieldStyle.normal.textColor = new Color(0.92f, 0.90f, 0.86f);
            _fieldStyle.focused.textColor = Color.white;

            _stylesInit = true;
        }

        private static Texture2D MakeSolidTex(Color col)
        {
            var pix = new Color[4];
            for (int i = 0; i < pix.Length; i++) pix[i] = col;
            var tex = new Texture2D(2, 2);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels(pix);
            tex.Apply();
            return tex;
        }

        private static Texture2D MakeBorderTex(Color fill, Color border, int leftAccentWidth, Color leftAccent)
        {
            const int W = 64;
            const int H = 28;
            var pix = new Color[W * H];
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    bool isEdge = (x == 0 || x == W - 1 || y == 0 || y == H - 1);
                    if (leftAccentWidth > 0 && x >= 1 && x <= leftAccentWidth && y >= 1 && y < H - 1)
                        pix[y * W + x] = leftAccent;
                    else if (isEdge)
                        pix[y * W + x] = border;
                    else
                        pix[y * W + x] = fill;
                }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.SetPixels(pix);
            tex.Apply();
            return tex;
        }
    }
}
