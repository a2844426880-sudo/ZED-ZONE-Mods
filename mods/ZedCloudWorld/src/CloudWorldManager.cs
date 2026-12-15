using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.Attributes;
using Steamworks;
using UnityEngine;
using ZedZone.Net;

namespace ZedCloudWorld
{
    public enum PendingSaveKind
    {
        None = 0,
        CloudBackupInGame = 1
    }

    public sealed class LocalSandboxSaveInfo
    {
        public string GameId { get; set; } = "";
        public int SlotIndex { get; set; } = 0;
        public string WorldName { get; set; } = "";
        public int InGameDay { get; set; } = 1;
        public long SavingDateTime { get; set; } = 0;
        public string MainMapId { get; set; } = "";
        public string SecondIslandMapId { get; set; } = "";
        public bool HasSecondIsland { get; set; } = false;
    }

    public sealed class MpProfileSummary
    {
        public string ProfileId { get; set; } = "";
        public string CharacterName { get; set; } = "";
        public bool IsHardcore { get; set; } = false;
        public bool IsDead { get; set; } = false;
        public string LastWorldName { get; set; } = "";
    }

    public sealed class PendingUploadContext
    {
        public CloudWorldEntry Entry { get; set; }
        public string SessionNonce { get; set; } = "";
        public string GameId { get; set; } = "";
        public int SlotIndex { get; set; } = 0;
        public long SaveGeneration { get; set; } = 0;
        public string MainMapId { get; set; } = "";
        public string SecondIslandMapId { get; set; } = "";
        public List<string> ExtraMapIds { get; set; } = new List<string>();
        public int InGameDay { get; set; } = 1;
        public float InGameTime { get; set; } = 0f;
        public string WorldName { get; set; } = "";
    }

    public sealed class CloudWorldManager : MonoBehaviour
    {
        public static CloudWorldManager Instance { [HideFromIl2Cpp] get; [HideFromIl2Cpp] private set; }

        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();
        private readonly CloudWorldUI _ui = new CloudWorldUI();

        private CloudWorldConfig _config = new CloudWorldConfig();
        private string _dataRoot = "";
        private string _configPath = "";
        private string _safetyBackupRoot = "";

        // Active hosting / joining / uploading state
        private CloudWorldEntry _activeHostedEntry;
        private string _activeSessionNonce = "";
        private bool _isHostingCloudWorld = false;
        private string _lastPublishedRoomCode = "";
        private float _nextHeartbeatTime = 0f;
        private bool _heartbeatInFlight = false;

        private CloudWorldEntry _activeJoinedEntry;
        private bool _isJoiningCloudWorld = false;
        private float _joinStartRealtime = 0f;

        private PendingSaveKind _pendingSaveKind = PendingSaveKind.None;
        private float _pendingSaveTimeoutAt = 0f;

        private bool _pendingUploadOnReturnToMenu = false;
        private float _menuUploadTriggerAfter = 0f;
        private PendingUploadContext _pendingUploadCtx;
        private PendingUploadContext _failedUploadCtx;

        private bool _isBusy = false;
        private string _busyMessage = "";
        private string _bannerText = "";
        private bool _bannerIsError = false;
        private float _bannerUntil = 0f;

        private string _lastSceneKind = "";
        private float _lastSceneEnteredAt = 0f;

        public CloudWorldManager(IntPtr ptr) : base(ptr) { }

        [HideFromIl2Cpp]
        public CloudWorldConfig ConfigData => _config;

        [HideFromIl2Cpp]
        public bool IsBusy => _isBusy;

        [HideFromIl2Cpp]
        public string BusyMessage => _busyMessage;

        [HideFromIl2Cpp]
        public string BannerText => Time.unscaledTime <= _bannerUntil ? _bannerText : "";

        [HideFromIl2Cpp]
        public bool BannerIsError => _bannerIsError;

        [HideFromIl2Cpp]
        public bool IsHostingCloudWorld => _isHostingCloudWorld;

        [HideFromIl2Cpp]
        public CloudWorldEntry ActiveHostedEntry => _activeHostedEntry;

        [HideFromIl2Cpp]
        public bool IsJoiningCloudWorld => _isJoiningCloudWorld;

        [HideFromIl2Cpp]
        public PendingUploadContext FailedUploadContext => _failedUploadCtx;

        [HideFromIl2Cpp]
        public bool IsWindowOpen => _ui.IsMainWindowOpen;

        public void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);

            try
            {
                _dataRoot = Path.Combine(Application.persistentDataPath, "ZedCloudWorld");
                Directory.CreateDirectory(_dataRoot);
                _configPath = Path.Combine(_dataRoot, "config.json");
                _safetyBackupRoot = Path.Combine(_dataRoot, "Backups");
                Directory.CreateDirectory(_safetyBackupRoot);

                LoadConfig();
                ZedCloudWorldPlugin.LogSource?.LogInfo("[ZedCloudWorld] 管理器初始化完成，数据目录: " + _dataRoot);
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogError("[ZedCloudWorld] 初始化异常: " + ex);
            }
        }

        public void Update()
        {
            try
            {
                DrainMainThreadQueue();

                if (Input.GetKeyDown(ZedCloudWorldPlugin.CfgToggleKey.Value))
                {
                    ToggleWindow();
                }

                bool inMenu = IsInMainMenu();
                bool inGame = IsInGame();
                string sceneKind = inGame ? "InGame" : (inMenu ? "MainMenu" : "Transition");
                if (sceneKind != _lastSceneKind)
                {
                    _lastSceneKind = sceneKind;
                    _lastSceneEnteredAt = Time.unscaledTime;
                    OnSceneKindChanged(sceneKind);
                }

                TickJoinWatcher(inGame);
                TickPendingInGameSave(inGame);
                TickHostingHeartbeat(inGame);
                TickMenuReturnUpload(inMenu, inGame);
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogWarning("[ZedCloudWorld] Update 异常: " + ex.Message);
            }
        }

        public void OnGUI()
        {
            try
            {
                _ui.Draw(this);
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogWarning("[ZedCloudWorld] OnGUI 异常: " + ex.Message);
            }
        }

        public void OnApplicationQuit()
        {
            try
            {
                if (_isHostingCloudWorld && _activeHostedEntry != null && !_pendingUploadOnReturnToMenu)
                {
                    // Best-effort quick lock release when closing the game directly without returning to menu
                    var entry = _activeHostedEntry.Clone();
                    string nonce = _activeSessionNonce;
                    TryReleaseLockSyncBestEffort(entry, nonce);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public bool ShouldBlockVanillaUIRaycast(Vector2 screenPos)
        {
            return _ui.ShouldBlockVanillaUIRaycast(screenPos);
        }

        [HideFromIl2Cpp]
        public bool ShouldBlockVanillaWorldClickAtCurrentMouse()
        {
            return _ui.ShouldBlockVanillaWorldClickAtCurrentMouse();
        }

        [HideFromIl2Cpp]
        public void ToggleWindow()
        {
            if (IsInMainMenu())
            {
                _ui.ToggleMainWindow();
                if (_ui.IsMainWindowOpen)
                {
                    RefreshAllWorldsAsync();
                }
            }
            else if (IsInGame() && _isHostingCloudWorld)
            {
                _ui.ToggleInGameMiniPanel();
            }
        }

        [HideFromIl2Cpp]
        public static bool IsInMainMenu()
        {
            return MainMenuSceneController.instance != null && InGameController.instance == null;
        }

        [HideFromIl2Cpp]
        public static bool IsInGame()
        {
            return InGameController.instance != null && GameController.instance != null && GameController.instance.gameData != null;
        }

        [HideFromIl2Cpp]
        private void EnqueueMain(Action act)
        {
            if (act != null) _mainThreadQueue.Enqueue(act);
        }

        [HideFromIl2Cpp]
        private void DrainMainThreadQueue()
        {
            int limit = 32;
            while (limit-- > 0 && _mainThreadQueue.TryDequeue(out var act))
            {
                try { act(); }
                catch (Exception ex)
                {
                    ZedCloudWorldPlugin.LogSource?.LogError("[ZedCloudWorld] 主线程回调异常: " + ex);
                }
            }
        }

        [HideFromIl2Cpp]
        public void ShowBanner(string text, bool isError = false, float durationSec = 6f)
        {
            _bannerText = text ?? "";
            _bannerIsError = isError;
            _bannerUntil = Time.unscaledTime + durationSec;
            if (isError)
            {
                ZedCloudWorldPlugin.LogSource?.LogWarning("[ZedCloudWorld] " + _bannerText);
            }
            else
            {
                ZedCloudWorldPlugin.LogSource?.LogInfo("[ZedCloudWorld] " + _bannerText);
            }
            try
            {
                if (IsInGame())
                {
                    SystemNotificationPanel.ShowNotificationSafe("[共享云世界] " + _bannerText, false);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private void SetBusy(bool busy, string message = "")
        {
            _isBusy = busy;
            _busyMessage = message ?? "";
        }

        [HideFromIl2Cpp]
        public void LoadConfig()
        {
            try
            {
                if (File.Exists(_configPath))
                {
                    string json = File.ReadAllText(_configPath);
                    var loaded = CloudJson.Deserialize<CloudWorldConfig>(json);
                    if (loaded != null)
                    {
                        _config = loaded;
                        if (_config.Worlds == null) _config.Worlds = new List<CloudWorldEntry>();
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogWarning("[ZedCloudWorld] 读取配置失败，将使用空配置: " + ex.Message);
            }
            _config = new CloudWorldConfig();
        }

        [HideFromIl2Cpp]
        public void SaveConfig()
        {
            try
            {
                Directory.CreateDirectory(_dataRoot);
                string tmp = _configPath + ".tmp." + Guid.NewGuid().ToString("N");
                File.WriteAllText(tmp, CloudJson.Serialize(_config));
                File.Move(tmp, _configPath, overwrite: true);
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogError("[ZedCloudWorld] 保存配置失败: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        public static (string gameDataRoot, string mapDataRoot) ResolveGameSaveRoots()
        {
            string gd = "";
            string md = "";
            try { gd = GameConfigs.gameDataSavingPath; } catch { }
            try { md = GameConfigs.mapDataSavingPath; } catch { }
            if (string.IsNullOrWhiteSpace(gd))
            {
                gd = Path.Combine(Application.persistentDataPath, "GameData", "GameData");
            }
            if (string.IsNullOrWhiteSpace(md))
            {
                md = Path.Combine(Application.persistentDataPath, "GameData", "MapData");
            }
            return (gd, md);
        }

        [HideFromIl2Cpp]
        public static string GetLocalSteamId()
        {
            try
            {
                if (SteamManager.Initialized)
                {
                    string id = SteamUser.GetSteamID().ToString();
                    if (!string.IsNullOrWhiteSpace(id) && id != "0") return id;
                }
            }
            catch { }
            return "LOCAL_" + Environment.MachineName;
        }

        [HideFromIl2Cpp]
        public static string GetLocalPlayerName()
        {
            try
            {
                string n = NetworkManager.ResolveLocalPlayerName();
                if (!string.IsNullOrWhiteSpace(n)) return n;
            }
            catch { }
            try
            {
                if (SteamManager.Initialized)
                {
                    string sn = SteamFriends.GetPersonaName();
                    if (!string.IsNullOrWhiteSpace(sn)) return sn;
                }
            }
            catch { }
            return Environment.UserName;
        }

        [HideFromIl2Cpp]
        public List<LocalSandboxSaveInfo> GetLocalHostableSaves()
        {
            var result = new List<LocalSandboxSaveInfo>();
            try
            {
                if (GameDataManager.instance == null) return result;
                var list = GameDataManager.instance.GetGameDatas(true);
                if (list == null) return result;

                for (int i = 0; i < list.Count; i++)
                {
                    var gd = list[i];
                    if (gd == null || string.IsNullOrWhiteSpace(gd.id)) continue;
                    bool hostable = false;
                    try { hostable = MultiplayerPanel.IsHostableSandbox(gd); }
                    catch { hostable = !gd.isStoryMode; }
                    if (!hostable) continue;

                    string name = gd.mapConfigData != null && !string.IsNullOrWhiteSpace(gd.mapConfigData.mapName)
                        ? gd.mapConfigData.mapName
                        : gd.id;
                    string mainMapId = gd.mapData != null && !string.IsNullOrWhiteSpace(gd.mapData.mapId)
                        ? gd.mapData.mapId
                        : (gd.mapConfigData != null ? (gd.mapConfigData.mapId ?? "") : "");
                    string island2Id = gd.secondIslandData != null ? (gd.secondIslandData.island2MapId ?? "") : "";

                    result.Add(new LocalSandboxSaveInfo
                    {
                        GameId = gd.id,
                        SlotIndex = gd.saveSlotIndex,
                        WorldName = name,
                        InGameDay = Mathf.Max(1, Mathf.FloorToInt(gd.inGameTime) + 1),
                        SavingDateTime = gd.savingDateTime,
                        MainMapId = mainMapId,
                        SecondIslandMapId = island2Id,
                        HasSecondIsland = !string.IsNullOrWhiteSpace(island2Id)
                    });
                }
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogWarning("[ZedCloudWorld] 读取本地存档列表失败: " + ex.Message);
            }
            return result;
        }

        [HideFromIl2Cpp]
        public List<MpProfileSummary> GetLocalMpProfiles()
        {
            var result = new List<MpProfileSummary>();
            try
            {
                var list = NetCharacterSave.ListProfiles();
                if (list == null) return result;
                for (int i = 0; i < list.Count; i++)
                {
                    var p = list[i];
                    if (p == null || string.IsNullOrWhiteSpace(p.profileName)) continue;
                    bool isDead = false;
                    try { isDead = CharacterArchive.IsDead(p.profileName); } catch { }
                    result.Add(new MpProfileSummary
                    {
                        ProfileId = p.profileName,
                        CharacterName = string.IsNullOrWhiteSpace(p.characterName) ? p.profileName : p.characterName,
                        IsHardcore = p.isHardcore,
                        IsDead = isDead,
                        LastWorldName = p.lastWorldName ?? ""
                    });
                }
            }
            catch (Exception ex)
            {
                ZedCloudWorldPlugin.LogSource?.LogWarning("[ZedCloudWorld] 读取联机角色列表失败: " + ex.Message);
            }
            return result;
        }

        [HideFromIl2Cpp]
        public string ResolveActiveMpProfileId(bool allowHardcore)
        {
            var profiles = GetLocalMpProfiles();
            if (profiles.Count == 0) return "";

            string selected = "";
            try { selected = NetCharacterSave.selectedProfile ?? ""; } catch { }
            if (!string.IsNullOrWhiteSpace(selected))
            {
                foreach (var p in profiles)
                {
                    if (string.Equals(p.ProfileId, selected, StringComparison.OrdinalIgnoreCase) && !p.IsDead && (allowHardcore || !p.IsHardcore))
                    {
                        return p.ProfileId;
                    }
                }
            }

            foreach (var p in profiles)
            {
                if (!p.IsDead && (allowHardcore || !p.IsHardcore)) return p.ProfileId;
            }
            return "";
        }

        [HideFromIl2Cpp]
        public void SetSelectedMpProfile(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) return;
            try { NetCharacterSave.selectedProfile = profileId; } catch { }
        }

        [HideFromIl2Cpp]
        private void OnSceneKindChanged(string sceneKind)
        {
            if (sceneKind == "MainMenu")
            {
                if (_isJoiningCloudWorld)
                {
                    _isJoiningCloudWorld = false;
                }

                if (_pendingUploadOnReturnToMenu && _pendingUploadCtx != null)
                {
                    _menuUploadTriggerAfter = Time.unscaledTime + 1.2f;
                    ShowBanner("已退回主菜单，正在准备将最新世界存档同步至云端...", false, 15f);
                }
                else if (_isHostingCloudWorld && _activeHostedEntry != null)
                {
                    // Host exited without ReturnToMainMenuWithSave (e.g. abort or disconnect) -> release lock cleanly
                    var entry = _activeHostedEntry.Clone();
                    string nonce = _activeSessionNonce;
                    ClearHostingState();
                    Task.Run(() => ReleaseLockIfOwnedAsync(entry, nonce, CancellationToken.None));
                }

                if (_ui.IsMainWindowOpen)
                {
                    RefreshAllWorldsAsync();
                }
            }
            else if (sceneKind == "InGame")
            {
                if (_isJoiningCloudWorld)
                {
                    _isJoiningCloudWorld = false;
                    ShowBanner("已成功连入共享云世界！", false, 5f);
                }
                if (_isHostingCloudWorld)
                {
                    _nextHeartbeatTime = Time.unscaledTime + 2f;
                    _lastPublishedRoomCode = "";
                }
            }
        }

        [HideFromIl2Cpp]
        private void ClearHostingState()
        {
            _isHostingCloudWorld = false;
            _activeHostedEntry = null;
            _activeSessionNonce = "";
            _lastPublishedRoomCode = "";
            _heartbeatInFlight = false;
            _pendingSaveKind = PendingSaveKind.None;
        }

        // Harmony hook callback when host triggers ReturnToMainMenuWithSave
        [HideFromIl2Cpp]
        public void NotifyHostReturningToMenuWithSave()
        {
            if (!_isHostingCloudWorld || _activeHostedEntry == null) return;
            CapturePendingUploadFromLiveWorld("正在保存本地世界并标记云端交棒上传...");
        }

        [HideFromIl2Cpp]
        private void CapturePendingUploadFromLiveWorld(string bannerMsg)
        {
            if (_activeHostedEntry == null) return;
            var gd = GameController.instance != null ? GameController.instance.gameData : null;
            var entry = _activeHostedEntry.Clone();

            _pendingUploadCtx = new PendingUploadContext
            {
                Entry = entry,
                SessionNonce = _activeSessionNonce,
                GameId = gd != null && !string.IsNullOrWhiteSpace(gd.id) ? gd.id : entry.GameId,
                SlotIndex = gd != null ? gd.saveSlotIndex : entry.SaveSlotIndex,
                SaveGeneration = gd != null ? gd.saveGeneration : 0,
                MainMapId = gd?.mapData?.mapId ?? gd?.mapConfigData?.mapId ?? "",
                SecondIslandMapId = gd?.secondIslandData?.island2MapId ?? "",
                ExtraMapIds = CollectExtraMapIds(gd),
                InGameDay = gd != null ? Mathf.Max(1, Mathf.FloorToInt(gd.inGameTime) + 1) : 1,
                InGameTime = gd != null ? gd.inGameTime : 0f,
                WorldName = !string.IsNullOrWhiteSpace(gd?.mapConfigData?.mapName) ? gd.mapConfigData.mapName : entry.WorldName
            };
            _pendingUploadOnReturnToMenu = true;
            _isHostingCloudWorld = false;
            ShowBanner(bannerMsg, false, 15f);

            var lockEntry = entry.Clone();
            string nonce = _activeSessionNonce;
            string mySteamId = GetLocalSteamId();
            string myName = GetLocalPlayerName();
            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(lockEntry);
                    await WriteLockStateAsync(backend, lockEntry, CloudLockState.StateUploading, nonce, mySteamId, myName, "", 0, _pendingUploadCtx.InGameDay, 0, CancellationToken.None).ConfigureAwait(false);
                }
                catch { }
            });
        }

        [HideFromIl2Cpp]
        private static List<string> CollectExtraMapIds(GameData gd)
        {
            var list = new List<string>();
            if (gd?.secondIslandData?.inactiveMapConfigData != null &&
                !string.IsNullOrWhiteSpace(gd.secondIslandData.inactiveMapConfigData.mapId))
            {
                list.Add(gd.secondIslandData.inactiveMapConfigData.mapId);
            }
            return list;
        }

        // =========================================================================
        // 1. Test Connection
        // =========================================================================
        [HideFromIl2Cpp]
        public void TestBackendAsync(CloudWorldEntry draft, Action<bool, string> onDone)
        {
            var clone = draft.Clone();
            Task.Run(async () =>
            {
                bool ok = false;
                string msg = "";
                try
                {
                    var backend = CloudStorageFactory.Create(clone);
                    (ok, msg) = await backend.TestConnectionAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    ok = false;
                    msg = "连接测试失败: " + ex.Message;
                }
                EnqueueMain(() => onDone?.Invoke(ok, msg));
            });
        }

        // =========================================================================
        // 2. Refresh World Status
        // =========================================================================
        [HideFromIl2Cpp]
        public void RefreshAllWorldsAsync()
        {
            if (_config?.Worlds == null) return;
            foreach (var w in _config.Worlds)
            {
                RefreshWorldStatusAsync(w);
            }
        }

        [HideFromIl2Cpp]
        public void RefreshWorldStatusAsync(CloudWorldEntry entry)
        {
            if (entry == null) return;
            entry.LiveStatus = CloudWorldLiveStatus.Checking;
            entry.LastStatusMessage = "正在查询云端状态...";
            var snapshot = entry.Clone();
            string mySteamId = GetLocalSteamId();

            Task.Run(async () =>
            {
                CloudWorldManifest manifest = null;
                CloudLockState lockState = null;
                CloudWorldLiveStatus status = CloudWorldLiveStatus.Idle;
                string msg = "空闲（可点击一键接力开服）";

                try
                {
                    var backend = CloudStorageFactory.Create(snapshot);
                    string mJson = await backend.ReadTextAsync("manifest.json", CancellationToken.None).ConfigureAwait(false);
                    string lJson = await backend.ReadTextAsync("lock.json", CancellationToken.None).ConfigureAwait(false);
                    manifest = CloudJson.Deserialize<CloudWorldManifest>(mJson);
                    lockState = CloudJson.Deserialize<CloudLockState>(lJson);

                    DateTime now = DateTime.UtcNow;
                    if (lockState != null && lockState.IsUploadingFresh(now))
                    {
                        status = CloudWorldLiveStatus.Uploading;
                        msg = $"队友 {lockState.HolderName} 正在上传最新存档...";
                    }
                    else if (lockState != null && lockState.IsActiveHosting(now))
                    {
                        if (string.Equals(lockState.HolderSteamId, mySteamId, StringComparison.OrdinalIgnoreCase))
                        {
                            status = CloudWorldLiveStatus.HostingBySelf;
                            msg = $"本机上次托管未正常释放 (房间码: {lockState.RoomCode})，可直接进入或强制解锁";
                        }
                        else
                        {
                            status = CloudWorldLiveStatus.HostedByTeammate;
                            string codePart = string.IsNullOrWhiteSpace(lockState.RoomCode) ? "房间码生成中" : ("房间码: " + lockState.RoomCode);
                            msg = $"队友 [{lockState.HolderName}] 托管中 | {codePart} | 在线 {Math.Max(1, lockState.OnlinePlayers)}/{Math.Max(1, lockState.MaxPlayers)} 人";
                        }
                    }
                    else if (manifest == null)
                    {
                        status = CloudWorldLiveStatus.Error;
                        msg = "云端尚未找到世界存档 (manifest.json 缺失)";
                    }
                    else
                    {
                        status = CloudWorldLiveStatus.Idle;
                        msg = $"空闲 | 云端 v{manifest.Version} · 第 {manifest.InGameDay} 天 (上次托管: {manifest.UploadedByName})";
                    }
                }
                catch (Exception ex)
                {
                    status = CloudWorldLiveStatus.Error;
                    msg = "查询失败: " + ex.Message;
                }

                EnqueueMain(() =>
                {
                    entry.CachedManifest = manifest;
                    entry.CachedLock = lockState;
                    entry.LiveStatus = status;
                    entry.LastStatusMessage = msg;
                    if (manifest != null)
                    {
                        entry.LastKnownHostName = manifest.UploadedByName ?? entry.LastKnownHostName;
                    }
                });
            });
        }

        // =========================================================================
        // 3. Create & Upload Shared World from Local Save
        // =========================================================================
        [HideFromIl2Cpp]
        public void CreateSharedWorldFromLocalAsync(LocalSandboxSaveInfo save, CloudWorldEntry draft, Action<bool, string, string> onDone)
        {
            if (_isBusy)
            {
                onDone?.Invoke(false, "正在执行另一项同步任务，请稍候。", "");
                return;
            }
            if (save == null || string.IsNullOrWhiteSpace(save.GameId))
            {
                onDone?.Invoke(false, "请先选择一个本地沙盒存档。", "");
                return;
            }

            // Read latest GameData on main thread
            var (gameDataRoot, mapDataRoot) = ResolveGameSaveRoots();
            int actualSlot = WorldSavePackager.DetectLatestSlotIndex(gameDataRoot, save.GameId, save.SlotIndex);
            GameData gd = null;
            try { gd = GameDataManager.instance?.LoadGameData(save.GameId, actualSlot); } catch { }
            if (gd == null)
            {
                onDone?.Invoke(false, "无法读取该存档文件，请确认存档完整。", "");
                return;
            }

            string worldId = Guid.NewGuid().ToString("N").Substring(0, 12);
            var entry = draft.Clone();
            entry.WorldId = worldId;
            entry.WorldName = string.IsNullOrWhiteSpace(draft.WorldName) ? save.WorldName : draft.WorldName.Trim();
            entry.GameId = gd.id;
            entry.SaveSlotIndex = actualSlot;
            if (string.IsNullOrWhiteSpace(entry.RemoteSubPath))
            {
                entry.RemoteSubPath = "ZedCloudWorlds/" + worldId;
            }

            var req = new WorldPackRequest
            {
                GameDataRoot = gameDataRoot,
                MapDataRoot = mapDataRoot,
                GameId = gd.id,
                SaveSlotIndex = actualSlot,
                MainMapId = gd.mapData?.mapId ?? gd.mapConfigData?.mapId ?? save.MainMapId,
                SecondIslandMapId = gd.secondIslandData?.island2MapId ?? save.SecondIslandMapId,
                ExtraMapIds = CollectExtraMapIds(gd)
            };
            long saveGen = gd.saveGeneration;
            int day = Mathf.Max(1, Mathf.FloorToInt(gd.inGameTime) + 1);
            float inGameTime = gd.inGameTime;
            string mySteamId = GetLocalSteamId();
            string myName = GetLocalPlayerName();

            SetBusy(true, $"正在打包并上传 [{entry.WorldName}] 到云端...");

            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(entry);
                    var (ok, testMsg) = await backend.TestConnectionAsync(CancellationToken.None).ConfigureAwait(false);
                    if (!ok)
                    {
                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            onDone?.Invoke(false, testMsg, "");
                        });
                        return;
                    }

                    await backend.EnsureWorldLayoutAsync(CancellationToken.None).ConfigureAwait(false);

                    var pack = WorldSavePackager.PackWorldToBytes(req);
                    string bundleRel = "snapshots/world_v1.zip";
                    await backend.WriteBytesAsync(bundleRel, pack.ZipBytes, CancellationToken.None).ConfigureAwait(false);

                    var manifest = new CloudWorldManifest
                    {
                        SchemaVersion = 1,
                        WorldId = entry.WorldId,
                        WorldName = entry.WorldName,
                        Version = 1,
                        GameId = req.GameId,
                        SaveSlotIndex = req.SaveSlotIndex,
                        SaveGeneration = saveGen,
                        MainMapId = req.MainMapId,
                        SecondIslandMapId = req.SecondIslandMapId,
                        ExtraMapIds = req.ExtraMapIds,
                        InGameDay = day,
                        InGameTime = inGameTime,
                        BundleFileName = bundleRel,
                        BundleSha256 = pack.Sha256,
                        BundleSizeBytes = pack.ZipBytes.Length,
                        UploadedBySteamId = mySteamId,
                        UploadedByName = myName,
                        UploadedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                    };
                    await backend.WriteTextAsync("manifest.json", CloudJson.Serialize(manifest), CancellationToken.None).ConfigureAwait(false);
                    await WriteLockStateAsync(backend, entry, CloudLockState.StateIdle, "", "", "", "", 0, day, 0, CancellationToken.None).ConfigureAwait(false);

                    entry.LastPulledVersion = 1;
                    entry.LastKnownHostName = myName;
                    entry.LastSyncUtc = manifest.UploadedUtc;
                    entry.CachedManifest = manifest;

                    string token = ShareTokenCodec.Encode(entry);
                    double mb = pack.ZipBytes.Length / (1024.0 * 1024.0);

                    EnqueueMain(() =>
                    {
                        UpsertWorldEntry(entry);
                        SaveConfig();
                        try { GUIUtility.systemCopyBuffer = token; } catch { }
                        SetBusy(false);
                        ShowBanner($"共享世界 [{entry.WorldName}] 创建并上传成功 ({mb:F2} MB)！口令已复制到剪贴板。", false, 7f);
                        RefreshWorldStatusAsync(entry);
                        onDone?.Invoke(true, $"上传成功（{mb:F2} MB，共 {pack.IncludedFiles} 个文件），小队口令已自动复制！", token);
                    });
                }
                catch (Exception ex)
                {
                    EnqueueMain(() =>
                    {
                        SetBusy(false);
                        onDone?.Invoke(false, "创建共享世界失败: " + ex.Message, "");
                    });
                }
            });
        }

        [HideFromIl2Cpp]
        private void UpsertWorldEntry(CloudWorldEntry entry)
        {
            if (_config.Worlds == null) _config.Worlds = new List<CloudWorldEntry>();
            int idx = _config.Worlds.FindIndex(w => string.Equals(w.WorldId, entry.WorldId, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                _config.Worlds[idx] = entry;
            }
            else
            {
                _config.Worlds.Add(entry);
            }
            _config.LastSelectedWorldId = entry.WorldId;
        }

        [HideFromIl2Cpp]
        public void ImportSharedWorld(CloudWorldEntry entry, Action<bool, string> onDone)
        {
            if (entry == null)
            {
                onDone?.Invoke(false, "导入配置为空。");
                return;
            }
            if (entry.BackendType == CloudBackendType.Folder && string.IsNullOrWhiteSpace(entry.FolderPath))
            {
                onDone?.Invoke(false, "共享文件夹模式需要填写你本机的共享同步文件夹路径。");
                return;
            }

            SetBusy(true, "正在验证共享世界连接...");
            TestBackendAsync(entry, (ok, msg) =>
            {
                SetBusy(false);
                if (!ok)
                {
                    onDone?.Invoke(false, msg);
                    return;
                }
                UpsertWorldEntry(entry);
                SaveConfig();
                RefreshWorldStatusAsync(entry);
                ShowBanner($"已导入共享世界 [{entry.WorldName}]！", false, 5f);
                onDone?.Invoke(true, "导入成功，现在可以在世界列表点击【进入世界】！");
            });
        }

        [HideFromIl2Cpp]
        public void RemoveWorldEntry(string worldId)
        {
            if (_config?.Worlds == null) return;
            _config.Worlds.RemoveAll(w => string.Equals(w.WorldId, worldId, StringComparison.OrdinalIgnoreCase));
            SaveConfig();
            ShowBanner("已从列表移除该共享世界（云端文件不会被删除）。", false, 4f);
        }

        // =========================================================================
        // 4. Smart Enter World (Auto-Join Teammate OR Auto-Pull & Host)
        // =========================================================================
        [HideFromIl2Cpp]
        public void SmartEnterWorld(CloudWorldEntry entry)
        {
            if (entry == null) return;
            if (!IsInMainMenu())
            {
                ShowBanner("请先回到主菜单再进入共享云世界！", true, 5f);
                return;
            }
            if (NetworkManager.isOnline || _isJoiningCloudWorld)
            {
                ShowBanner("当前正在联机或连接中，请先取消或断开当前连接。", true, 5f);
                return;
            }
            if (_isBusy)
            {
                ShowBanner("正在同步中，请稍候...", true, 4f);
                return;
            }

            string profileId = ResolveActiveMpProfileId(!entry.ForbidHardcore);
            if (string.IsNullOrWhiteSpace(profileId))
            {
                ShowBanner("请先点击主菜单原版【多人联机】创建至少 1 个存活的联机角色档！", true, 8f);
                return;
            }

            var (gameDataRoot, mapDataRoot) = ResolveGameSaveRoots();
            string safetyBackupRoot = _safetyBackupRoot;
            string mySteamId = GetLocalSteamId();
            string myName = GetLocalPlayerName();
            string nonce = Guid.NewGuid().ToString("N");
            var entrySnapshot = entry.Clone();

            SetBusy(true, $"正在检查 [{entry.WorldName}] 云端状态...");

            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(entrySnapshot);
                    string lockJson = await backend.ReadTextAsync("lock.json", CancellationToken.None).ConfigureAwait(false);
                    string manifestJson = await backend.ReadTextAsync("manifest.json", CancellationToken.None).ConfigureAwait(false);

                    var lockState = CloudJson.Deserialize<CloudLockState>(lockJson);
                    var manifest = CloudJson.Deserialize<CloudWorldManifest>(manifestJson);
                    DateTime utcNow = DateTime.UtcNow;

                    // Case B: Uploading in progress
                    if (lockState != null && lockState.IsUploadingFresh(utcNow))
                    {
                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            ShowBanner($"队友 [{lockState.HolderName}] 正在上传最新存档，请稍等几秒再点进入！", true, 6f);
                            RefreshWorldStatusAsync(entry);
                        });
                        return;
                    }

                    // Case A: Active teammate hosting -> Auto-Join!
                    if (lockState != null && lockState.IsActiveHosting(utcNow) &&
                        !string.Equals(lockState.HolderSteamId, mySteamId, StringComparison.OrdinalIgnoreCase))
                    {
                        if (string.IsNullOrWhiteSpace(lockState.RoomCode) && string.IsNullOrWhiteSpace(lockState.DirectAddress))
                        {
                            EnqueueMain(() =>
                            {
                                SetBusy(false);
                                ShowBanner($"队友 [{lockState.HolderName}] 正在启动房间但房间码尚未就绪，请过 3 秒再点一次进入！", true, 5f);
                                RefreshWorldStatusAsync(entry);
                            });
                            return;
                        }

                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            JoinTeammateHost(entry, lockState, profileId);
                        });
                        return;
                    }

                    // Case C: Idle or expired lock (or stale self lock) -> Acquire optimistic lock & Host!
                    if (manifest == null)
                    {
                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            ShowBanner("云端找不到世界清单 (manifest.json)，请确认队长已完成首次上传。", true, 6f);
                        });
                        return;
                    }

                    EnqueueMain(() => SetBusy(true, $"无人在线，正在为 [{entry.WorldName}] 锁定托管权..."));

                    await WriteLockStateAsync(backend, entrySnapshot, CloudLockState.StateStarting, nonce, mySteamId, myName, "", 0, manifest.InGameDay, 1, CancellationToken.None).ConfigureAwait(false);
                    await Task.Delay(500).ConfigureAwait(false);

                    string verifyJson = await backend.ReadTextAsync("lock.json", CancellationToken.None).ConfigureAwait(false);
                    var verifyLock = CloudJson.Deserialize<CloudLockState>(verifyJson);
                    if (verifyLock == null || !string.Equals(verifyLock.SessionNonce, nonce, StringComparison.Ordinal))
                    {
                        string winner = verifyLock?.HolderName ?? "其他队友";
                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            ShowBanner($"[{winner}] 刚才比你先一步抢到开房权，请等几秒后直接点【进入世界】加入他！", true, 6f);
                            RefreshWorldStatusAsync(entry);
                        });
                        return;
                    }

                    bool needDownload = manifest.Version > entrySnapshot.LastPulledVersion ||
                                        !File.Exists(Path.Combine(gameDataRoot, WorldSavePackager.BuildGameFileName(manifest.GameId, manifest.SaveSlotIndex)));

                    if (needDownload)
                    {
                        EnqueueMain(() => SetBusy(true, $"正在从云端拉取最新世界 v{manifest.Version} ({manifest.BundleSizeBytes / 1024.0 / 1024.0:F2} MB)..."));
                        string rel = string.IsNullOrWhiteSpace(manifest.BundleFileName)
                            ? $"snapshots/world_v{manifest.Version}.zip"
                            : manifest.BundleFileName;
                        byte[] zipBytes = await backend.ReadBytesAsync(rel, CancellationToken.None).ConfigureAwait(false);
                        if (zipBytes == null || zipBytes.Length == 0)
                        {
                            await ReleaseLockIfOwnedAsync(entrySnapshot, nonce).ConfigureAwait(false);
                            EnqueueMain(() =>
                            {
                                SetBusy(false);
                                ShowBanner("下载云端存档失败，找不到快照文件: " + rel, true, 6f);
                            });
                            return;
                        }

                        EnqueueMain(() => SetBusy(true, "正在校验 SHA256 并安全覆盖本地存档（旧档已备份）..."));
                        WorldSavePackager.UnpackWorldFromBytes(
                            zipBytes,
                            manifest,
                            gameDataRoot,
                            mapDataRoot,
                            safetyBackupRoot,
                            (backupDir, gen, gId, slot) =>
                            {
                                // Defer ChunkDataManager.WriteBackupManifest to main thread safely? No: wait - IL2CPP static calls must run on main thread or attached thread!
                                // We'll execute WriteBackupManifest on main thread right before WorldEntry.Enter!
                            });
                    }

                    EnqueueMain(() =>
                    {
                        try
                        {
                            // Sync ChunkDataManager BackupManifest strictly on Unity main thread!
                            WriteSlotBackupManifestsOnMainThread(manifest, mapDataRoot);

                            entry.LastPulledVersion = manifest.Version;
                            entry.GameId = manifest.GameId;
                            entry.SaveSlotIndex = manifest.SaveSlotIndex;
                            entry.LastSyncUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
                            entry.CachedManifest = manifest;
                            SaveConfig();

                            StartLocalHostForCloudWorld(entry, manifest, nonce, profileId);
                        }
                        catch (Exception ex)
                        {
                            SetBusy(false);
                            ShowBanner("本地加载世界失败: " + ex.Message, true, 7f);
                            var eSnap = entry.Clone();
                            Task.Run(() => ReleaseLockIfOwnedAsync(eSnap, nonce, CancellationToken.None));
                        }
                    });
                }
                catch (Exception ex)
                {
                    await ReleaseLockIfOwnedAsync(entrySnapshot, nonce).ConfigureAwait(false);
                    EnqueueMain(() =>
                    {
                        SetBusy(false);
                        ShowBanner("进入共享世界失败: " + ex.Message, true, 7f);
                    });
                }
            });
        }

        [HideFromIl2Cpp]
        private static void WriteSlotBackupManifestsOnMainThread(CloudWorldManifest manifest, string mapDataRoot)
        {
            if (manifest == null) return;
            var mapIds = new List<string>();
            if (!string.IsNullOrWhiteSpace(manifest.MainMapId)) mapIds.Add(manifest.MainMapId);
            if (!string.IsNullOrWhiteSpace(manifest.SecondIslandMapId)) mapIds.Add(manifest.SecondIslandMapId);
            if (manifest.ExtraMapIds != null) mapIds.AddRange(manifest.ExtraMapIds);

            foreach (string mapId in mapIds)
            {
                if (string.IsNullOrWhiteSpace(mapId)) continue;
                string slotBackupDir = ChunkDataManager.GetSlotBackupFolderPath(mapId, manifest.GameId, manifest.SaveSlotIndex);
                if (string.IsNullOrWhiteSpace(slotBackupDir))
                {
                    slotBackupDir = Path.Combine(mapDataRoot, mapId, $"Chunks_{manifest.GameId}_SlotIndex{manifest.SaveSlotIndex}");
                }
                if (Directory.Exists(slotBackupDir))
                {
                    ChunkDataManager.WriteBackupManifest(slotBackupDir, manifest.SaveGeneration, manifest.GameId, manifest.SaveSlotIndex);
                }
            }
        }

        [HideFromIl2Cpp]
        private void StartLocalHostForCloudWorld(CloudWorldEntry entry, CloudWorldManifest manifest, string nonce, string profileId)
        {
            if (GameDataManager.instance == null)
            {
                throw new InvalidOperationException("GameDataManager.instance 为空。");
            }

            GameData gd = GameDataManager.instance.LoadGameData(manifest.GameId, manifest.SaveSlotIndex);
            if (gd == null)
            {
                var all = GameDataManager.instance.LoadAllGameDatas(manifest.GameId);
                if (all != null && all.Count > 0) gd = all[0];
            }
            if (gd == null)
            {
                throw new FileNotFoundException($"本地找不到世界存档 {manifest.GameId} (Slot {manifest.SaveSlotIndex})。");
            }

            NetworkManager.EnsureInstance();
            NetCharacterSave.selectedProfile = profileId;

            NetSessionConfig.maxPlayers = Mathf.Clamp(entry.MaxPlayers, 2, 16);
            NetSessionConfig.friendlyFire = entry.FriendlyFire;
            NetSessionConfig.respawnDelaySeconds = Math.Max(0, entry.RespawnDelaySeconds);
            NetSessionConfig.forbidHardcore = entry.ForbidHardcore;

            if (NetCoordClient.instance != null)
            {
                NetCoordClient.instance.hostRegisterEnabled = true;
                NetCoordClient.instance.hostRoomPublic = false;
                NetCoordClient.instance.hostRoomPassword = entry.RoomPassword ?? "";
            }

            _activeHostedEntry = entry;
            _activeSessionNonce = nonce;
            _isHostingCloudWorld = true;
            _lastPublishedRoomCode = "";
            _pendingUploadOnReturnToMenu = false;

            SetBusy(false);
            ShowBanner($"正在为你启动共享世界 [{entry.WorldName}]（v{manifest.Version}）...", false, 6f);

            bool ok = WorldEntry.Enter(gd, profileId, CharacterSource.LiveArchive, true, false);
            if (!ok)
            {
                ClearHostingState();
                var eSnap = entry.Clone();
                Task.Run(() => ReleaseLockIfOwnedAsync(eSnap, nonce, CancellationToken.None));
                ShowBanner("启动游戏世界失败（WorldEntry.Enter 返回 false），已自动释放云端锁。", true, 7f);
            }
            else
            {
                _ui.IsMainWindowOpen = false;
            }
        }

        [HideFromIl2Cpp]
        private void JoinTeammateHost(CloudWorldEntry entry, CloudLockState lockState, string profileId)
        {
            NetworkManager.EnsureInstance();
            NetCharacterSave.selectedProfile = profileId;
            _activeJoinedEntry = entry;
            _isJoiningCloudWorld = true;
            _joinStartRealtime = Time.realtimeSinceStartup;

            bool started = false;
            if (!string.IsNullOrWhiteSpace(lockState.RoomCode) && NetCoordClient.instance != null)
            {
                started = NetCoordClient.instance.JoinByCode(lockState.RoomCode.Trim(), entry.RoomPassword ?? "", false);
                ShowBanner($"正在连入 [{lockState.HolderName}] 托管的 [{entry.WorldName}]（房间码: {lockState.RoomCode}）...", false, 12f);
            }
            else if (!string.IsNullOrWhiteSpace(lockState.DirectAddress) && lockState.HostPort > 0 && NetworkManager.instance != null)
            {
                started = NetworkManager.instance.StartClient(lockState.DirectAddress.Trim(), lockState.HostPort);
                ShowBanner($"正在直连 [{lockState.HolderName}] ({lockState.DirectAddress}:{lockState.HostPort})...", false, 12f);
            }

            if (!started)
            {
                _isJoiningCloudWorld = false;
                ShowBanner("发起连接失败，请确认联机状态或房间码有效后重试。", true, 6f);
            }
        }

        [HideFromIl2Cpp]
        public void CancelActiveJoin()
        {
            _isJoiningCloudWorld = false;
            try
            {
                if (NetworkManager.isOnline && NetworkManager.instance != null)
                {
                    NetworkManager.instance.Shutdown();
                }
            }
            catch { }
            ShowBanner("已取消加入。", false, 3f);
        }

        [HideFromIl2Cpp]
        private void TickJoinWatcher(bool inGame)
        {
            if (!_isJoiningCloudWorld) return;
            if (inGame)
            {
                _isJoiningCloudWorld = false;
                return;
            }

            var coord = NetCoordClient.instance;
            if (coord != null && coord.joinPhase == NetCoordClient.JoinPhase.Failed)
            {
                _isJoiningCloudWorld = false;
                string reason = string.IsNullOrWhiteSpace(coord.joinStatusLocalized) ? coord.joinStatus : coord.joinStatusLocalized;
                ShowBanner("连接队友房主失败: " + reason, true, 8f);
                return;
            }

            if (Time.realtimeSinceStartup - _joinStartRealtime > 45f && !NetworkManager.isOnline)
            {
                _isJoiningCloudWorld = false;
                ShowBanner("连接超时，请刷新状态确认队友房间是否仍在线。", true, 6f);
            }
        }

        // =========================================================================
        // 5. Hosting Heartbeat & Room Code Publication
        // =========================================================================
        [HideFromIl2Cpp]
        private void TickHostingHeartbeat(bool inGame)
        {
            if (!_isHostingCloudWorld || !inGame || _activeHostedEntry == null) return;
            if (!NetworkManager.isHost) return;

            string code = "";
            try { code = NetCoordClient.instance?.roomCode ?? ""; } catch { }
            bool codeChanged = !string.IsNullOrEmpty(code) && !string.Equals(code, _lastPublishedRoomCode, StringComparison.Ordinal);

            if (!codeChanged && Time.unscaledTime < _nextHeartbeatTime) return;
            if (_heartbeatInFlight) return;

            _heartbeatInFlight = true;
            _nextHeartbeatTime = Time.unscaledTime + 25f;
            if (codeChanged) _lastPublishedRoomCode = code;

            var entry = _activeHostedEntry.Clone();
            string nonce = _activeSessionNonce;
            string mySteamId = GetLocalSteamId();
            string myName = GetLocalPlayerName();
            int port = NetworkManager.instance != null ? NetworkManager.instance.hostPort : 0;
            int onlinePlayers = 1;
            try { onlinePlayers = Math.Max(1, NetworkManager.instance?.members?.Count ?? 1); } catch { }
            var gd = GameController.instance?.gameData;
            int day = gd != null ? Mathf.Max(1, Mathf.FloorToInt(gd.inGameTime) + 1) : 1;

            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(entry);
                    await WriteLockStateAsync(backend, entry, CloudLockState.StateHosting, nonce, mySteamId, myName, code, port, day, onlinePlayers, CancellationToken.None).ConfigureAwait(false);
                }
                catch { }
                finally
                {
                    EnqueueMain(() => _heartbeatInFlight = false);
                }
            });
        }

        // =========================================================================
        // 6. In-Game Backup ("立刻云备份") & Handover ("存盘并交棒") & Auto-Upload
        // =========================================================================
        [HideFromIl2Cpp]
        public void TriggerInGameCloudBackup()
        {
            if (!_isHostingCloudWorld || !IsInGame() || _activeHostedEntry == null)
            {
                ShowBanner("当前未处于共享云世界托管状态。", true, 4f);
                return;
            }
            if (_pendingSaveKind != PendingSaveKind.None || _isBusy)
            {
                ShowBanner("正在保存或上传中，请稍候...", true, 4f);
                return;
            }

            var igc = InGameController.instance;
            if (igc == null) return;

            SetBusy(true, "正在将当前世界存盘落盘...");
            _pendingSaveKind = PendingSaveKind.CloudBackupInGame;
            _pendingSaveTimeoutAt = Time.unscaledTime + 30f;

            try
            {
                igc.AutoSaveImmediately();
            }
            catch (Exception ex)
            {
                _pendingSaveKind = PendingSaveKind.None;
                SetBusy(false);
                ShowBanner("触发游戏存盘失败: " + ex.Message, true, 6f);
            }
        }

        [HideFromIl2Cpp]
        public void TriggerInGameHandover()
        {
            if (!_isHostingCloudWorld || !IsInGame() || _activeHostedEntry == null)
            {
                ShowBanner("当前未处于共享云世界托管状态。", true, 4f);
                return;
            }

            try
            {
                if (NetChatSync.instance != null)
                {
                    NetChatSync.instance.SendChat("[共享云世界] 房主正在存盘上传并交棒，请大家稍等几秒后在共享云世界面板一键接力开服！");
                }
            }
            catch { }

            CapturePendingUploadFromLiveWorld("正在存盘并退回主菜单上传交棒...");
            try
            {
                InGameController.instance?.ReturnToMainMenuWithSave();
            }
            catch (Exception ex)
            {
                ShowBanner("退回主菜单失败: " + ex.Message, true, 6f);
            }
        }

        [HideFromIl2Cpp]
        private void TickPendingInGameSave(bool inGame)
        {
            if (_pendingSaveKind == PendingSaveKind.None) return;
            if (!inGame || InGameController.instance == null)
            {
                _pendingSaveKind = PendingSaveKind.None;
                SetBusy(false);
                return;
            }

            bool stillSaving = InGameController.instance.isSaveInProgress;
            try
            {
                if (ChunkDataManager.instance != null)
                {
                    if (ChunkDataManager.instance.HasPendingChunkSavesInFlight() || !ChunkDataManager.instance.IsBackupComplete)
                    {
                        stillSaving = true;
                    }
                }
            }
            catch { }

            if (stillSaving && Time.unscaledTime < _pendingSaveTimeoutAt) return;

            _pendingSaveKind = PendingSaveKind.None;
            if (_activeHostedEntry == null)
            {
                SetBusy(false);
                return;
            }

            var gd = GameController.instance.gameData;
            var (gameDataRoot, mapDataRoot) = ResolveGameSaveRoots();
            int latestSlot = WorldSavePackager.DetectLatestSlotIndex(gameDataRoot, gd.id, GameDataManager.autoSaveSlotIndex);

            var ctx = new PendingUploadContext
            {
                Entry = _activeHostedEntry.Clone(),
                SessionNonce = _activeSessionNonce,
                GameId = gd.id,
                SlotIndex = latestSlot,
                SaveGeneration = gd.saveGeneration,
                MainMapId = gd.mapData?.mapId ?? gd.mapConfigData?.mapId ?? "",
                SecondIslandMapId = gd.secondIslandData?.island2MapId ?? "",
                ExtraMapIds = CollectExtraMapIds(gd),
                InGameDay = Mathf.Max(1, Mathf.FloorToInt(gd.inGameTime) + 1),
                InGameTime = gd.inGameTime,
                WorldName = !string.IsNullOrWhiteSpace(gd.mapConfigData?.mapName) ? gd.mapConfigData.mapName : _activeHostedEntry.WorldName
            };

            UploadSnapshotAndUpdateManifestAsync(ctx, releaseLockToIdle: false);
        }

        [HideFromIl2Cpp]
        private void TickMenuReturnUpload(bool inMenu, bool inGame)
        {
            if (!_pendingUploadOnReturnToMenu || !inMenu || inGame || _pendingUploadCtx == null) return;
            if (Time.unscaledTime < _menuUploadTriggerAfter) return;

            _pendingUploadOnReturnToMenu = false;
            var ctx = _pendingUploadCtx;
            _pendingUploadCtx = null;

            // Refresh exact slot & generation from disk on main thread after ReturnToMainMenuWithSave finished writing
            var (gameDataRoot, _) = ResolveGameSaveRoots();
            ctx.SlotIndex = WorldSavePackager.DetectLatestSlotIndex(gameDataRoot, ctx.GameId, ctx.SlotIndex);
            try
            {
                var latestGd = GameDataManager.instance?.LoadGameData(ctx.GameId, ctx.SlotIndex);
                if (latestGd != null)
                {
                    ctx.SaveGeneration = latestGd.saveGeneration;
                    ctx.MainMapId = latestGd.mapData?.mapId ?? latestGd.mapConfigData?.mapId ?? ctx.MainMapId;
                    ctx.SecondIslandMapId = latestGd.secondIslandData?.island2MapId ?? ctx.SecondIslandMapId;
                    ctx.ExtraMapIds = CollectExtraMapIds(latestGd);
                    ctx.InGameDay = Mathf.Max(1, Mathf.FloorToInt(latestGd.inGameTime) + 1);
                    ctx.InGameTime = latestGd.inGameTime;
                    if (!string.IsNullOrWhiteSpace(latestGd.mapConfigData?.mapName))
                    {
                        ctx.WorldName = latestGd.mapConfigData.mapName;
                    }
                }
            }
            catch { }

            UploadSnapshotAndUpdateManifestAsync(ctx, releaseLockToIdle: true);
        }

        [HideFromIl2Cpp]
        public void RetryFailedUpload()
        {
            if (_failedUploadCtx == null || _isBusy) return;
            var ctx = _failedUploadCtx;
            _failedUploadCtx = null;
            UploadSnapshotAndUpdateManifestAsync(ctx, releaseLockToIdle: true);
        }

        [HideFromIl2Cpp]
        private void UploadSnapshotAndUpdateManifestAsync(PendingUploadContext ctx, bool releaseLockToIdle)
        {
            var (gameDataRoot, mapDataRoot) = ResolveGameSaveRoots();
            string mySteamId = GetLocalSteamId();
            string myName = GetLocalPlayerName();

            SetBusy(true, $"正在压缩并上传 [{ctx.Entry.WorldName}] 最新世界进度...");

            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(ctx.Entry);
                    await backend.EnsureWorldLayoutAsync(CancellationToken.None).ConfigureAwait(false);

                    string oldManifestJson = await backend.ReadTextAsync("manifest.json", CancellationToken.None).ConfigureAwait(false);
                    var oldManifest = CloudJson.Deserialize<CloudWorldManifest>(oldManifestJson);
                    int nextVersion = Math.Max((oldManifest?.Version ?? 0) + 1, ctx.Entry.LastPulledVersion + 1);

                    var req = new WorldPackRequest
                    {
                        GameDataRoot = gameDataRoot,
                        MapDataRoot = mapDataRoot,
                        GameId = ctx.GameId,
                        SaveSlotIndex = ctx.SlotIndex,
                        MainMapId = ctx.MainMapId,
                        SecondIslandMapId = ctx.SecondIslandMapId,
                        ExtraMapIds = ctx.ExtraMapIds
                    };

                    var pack = WorldSavePackager.PackWorldToBytes(req);
                    string bundleRel = $"snapshots/world_v{nextVersion}.zip";
                    await backend.WriteBytesAsync(bundleRel, pack.ZipBytes, CancellationToken.None).ConfigureAwait(false);

                    var newManifest = new CloudWorldManifest
                    {
                        SchemaVersion = 1,
                        WorldId = ctx.Entry.WorldId,
                        WorldName = ctx.WorldName,
                        Version = nextVersion,
                        GameId = ctx.GameId,
                        SaveSlotIndex = ctx.SlotIndex,
                        SaveGeneration = ctx.SaveGeneration,
                        MainMapId = ctx.MainMapId,
                        SecondIslandMapId = ctx.SecondIslandMapId,
                        ExtraMapIds = ctx.ExtraMapIds,
                        InGameDay = ctx.InGameDay,
                        InGameTime = ctx.InGameTime,
                        BundleFileName = bundleRel,
                        BundleSha256 = pack.Sha256,
                        BundleSizeBytes = pack.ZipBytes.Length,
                        UploadedBySteamId = mySteamId,
                        UploadedByName = myName,
                        UploadedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                    };
                    await backend.WriteTextAsync("manifest.json", CloudJson.Serialize(newManifest), CancellationToken.None).ConfigureAwait(false);

                    if (releaseLockToIdle)
                    {
                        await ReleaseLockIfOwnedAsync(ctx.Entry, ctx.SessionNonce, CancellationToken.None).ConfigureAwait(false);
                    }

                    await WorldSavePackager.PruneCloudSnapshotsAsync(backend, 5, CancellationToken.None).ConfigureAwait(false);

                    double mb = pack.ZipBytes.Length / (1024.0 * 1024.0);
                    EnqueueMain(() =>
                    {
                        _failedUploadCtx = null;
                        var localEntry = _config?.Worlds?.Find(w => string.Equals(w.WorldId, ctx.Entry.WorldId, StringComparison.OrdinalIgnoreCase));
                        if (localEntry != null)
                        {
                            localEntry.LastPulledVersion = nextVersion;
                            localEntry.SaveSlotIndex = ctx.SlotIndex;
                            localEntry.LastKnownHostName = myName;
                            localEntry.LastSyncUtc = newManifest.UploadedUtc;
                            localEntry.CachedManifest = newManifest;
                            SaveConfig();
                            if (IsInMainMenu()) RefreshWorldStatusAsync(localEntry);
                        }
                        if (releaseLockToIdle) ClearHostingState();
                        SetBusy(false);
                        string actionLabel = releaseLockToIdle ? "上传并解锁成功" : "云端即时备份成功";
                        ShowBanner($"[{ctx.WorldName}] v{nextVersion} {actionLabel}（{mb:F2} MB）！", false, 6f);
                    });
                }
                catch (Exception ex)
                {
                    EnqueueMain(() =>
                    {
                        SetBusy(false);
                        if (releaseLockToIdle)
                        {
                            _failedUploadCtx = ctx;
                            ClearHostingState();
                            ShowBanner($"上传云端存档失败（本地进度完整保留）: {ex.Message} — 请检查网络后点【重试上传】！", true, 15f);
                        }
                        else
                        {
                            ShowBanner("云端备份失败: " + ex.Message, true, 8f);
                        }
                    });
                }
            });
        }

        // =========================================================================
        // 7. Snapshot History, Rollback & Force Unlock
        // =========================================================================
        [HideFromIl2Cpp]
        public void ListCloudSnapshotsAsync(CloudWorldEntry entry, Action<List<int>, string> onDone)
        {
            var snap = entry.Clone();
            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(snap);
                    var files = await backend.ListFilesAsync("snapshots", CancellationToken.None).ConfigureAwait(false);
                    var versions = WorldSavePackager.ParseSortedSnapshotVersions(files);
                    EnqueueMain(() => onDone?.Invoke(versions, ""));
                }
                catch (Exception ex)
                {
                    EnqueueMain(() => onDone?.Invoke(new List<int>(), ex.Message));
                }
            });
        }

        [HideFromIl2Cpp]
        public void RollbackToSnapshotAsync(CloudWorldEntry entry, int targetVersion)
        {
            if (_isBusy || entry == null) return;
            if (!IsInMainMenu())
            {
                ShowBanner("请先回到主菜单再执行云端回档！", true, 5f);
                return;
            }

            var (gameDataRoot, mapDataRoot) = ResolveGameSaveRoots();
            string safetyBackupRoot = _safetyBackupRoot;
            string mySteamId = GetLocalSteamId();
            string myName = GetLocalPlayerName();
            var snap = entry.Clone();

            SetBusy(true, $"正在从云端拉取历史快照 v{targetVersion} 并回档...");

            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(snap);
                    string lockJson = await backend.ReadTextAsync("lock.json", CancellationToken.None).ConfigureAwait(false);
                    var lockState = CloudJson.Deserialize<CloudLockState>(lockJson);
                    if (lockState != null && lockState.IsActiveHosting(DateTime.UtcNow))
                    {
                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            ShowBanner($"队友 [{lockState.HolderName}] 正在托管中，请先让对方下线或强制解锁后再回档。", true, 7f);
                        });
                        return;
                    }

                    byte[] oldZip = await backend.ReadBytesAsync($"snapshots/world_v{targetVersion}.zip", CancellationToken.None).ConfigureAwait(false);
                    if (oldZip == null || oldZip.Length == 0)
                    {
                        EnqueueMain(() =>
                        {
                            SetBusy(false);
                            ShowBanner($"云端不存在快照 world_v{targetVersion}.zip。", true, 6f);
                        });
                        return;
                    }

                    string curManifestJson = await backend.ReadTextAsync("manifest.json", CancellationToken.None).ConfigureAwait(false);
                    var curManifest = CloudJson.Deserialize<CloudWorldManifest>(curManifestJson);
                    int nextVersion = Math.Max((curManifest?.Version ?? targetVersion) + 1, targetVersion + 1);

                    // Unpack with SHA check disabled since older snapshot hash differs from latest manifest
                    var unpackMeta = new CloudWorldManifest
                    {
                        WorldId = snap.WorldId,
                        WorldName = snap.WorldName,
                        Version = targetVersion,
                        GameId = curManifest?.GameId ?? snap.GameId,
                        SaveSlotIndex = curManifest?.SaveSlotIndex ?? snap.SaveSlotIndex,
                        SaveGeneration = curManifest?.SaveGeneration ?? DateTime.UtcNow.Ticks,
                        MainMapId = curManifest?.MainMapId ?? "",
                        SecondIslandMapId = curManifest?.SecondIslandMapId ?? "",
                        ExtraMapIds = curManifest?.ExtraMapIds ?? new List<string>(),
                        BundleSha256 = ""
                    };

                    WorldSavePackager.UnpackWorldFromBytes(oldZip, unpackMeta, gameDataRoot, mapDataRoot, safetyBackupRoot, null);

                    string newRel = $"snapshots/world_v{nextVersion}.zip";
                    await backend.WriteBytesAsync(newRel, oldZip, CancellationToken.None).ConfigureAwait(false);

                    var newManifest = new CloudWorldManifest
                    {
                        SchemaVersion = 1,
                        WorldId = snap.WorldId,
                        WorldName = snap.WorldName,
                        Version = nextVersion,
                        GameId = unpackMeta.GameId,
                        SaveSlotIndex = unpackMeta.SaveSlotIndex,
                        SaveGeneration = unpackMeta.SaveGeneration,
                        MainMapId = unpackMeta.MainMapId,
                        SecondIslandMapId = unpackMeta.SecondIslandMapId,
                        ExtraMapIds = unpackMeta.ExtraMapIds,
                        InGameDay = curManifest?.InGameDay ?? 1,
                        InGameTime = curManifest?.InGameTime ?? 0f,
                        BundleFileName = newRel,
                        BundleSha256 = WorldSavePackager.ComputeSha256Hex(oldZip),
                        BundleSizeBytes = oldZip.Length,
                        UploadedBySteamId = mySteamId,
                        UploadedByName = myName + $" (回档自 v{targetVersion})",
                        UploadedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                    };
                    await backend.WriteTextAsync("manifest.json", CloudJson.Serialize(newManifest), CancellationToken.None).ConfigureAwait(false);
                    await WorldSavePackager.PruneCloudSnapshotsAsync(backend, 5, CancellationToken.None).ConfigureAwait(false);

                    EnqueueMain(() =>
                    {
                        try
                        {
                            var rolledGd = GameDataManager.instance?.LoadGameData(newManifest.GameId, newManifest.SaveSlotIndex);
                            if (rolledGd != null)
                            {
                                newManifest.SaveGeneration = rolledGd.saveGeneration;
                                newManifest.InGameDay = Mathf.Max(1, Mathf.FloorToInt(rolledGd.inGameTime) + 1);
                                newManifest.InGameTime = rolledGd.inGameTime;
                                var mSnap = newManifest;
                                var eSnap = snap;
                                Task.Run(async () =>
                                {
                                    try
                                    {
                                        var b = CloudStorageFactory.Create(eSnap);
                                        await b.WriteTextAsync("manifest.json", CloudJson.Serialize(mSnap), CancellationToken.None).ConfigureAwait(false);
                                    }
                                    catch { }
                                });
                            }
                        }
                        catch { }

                        WriteSlotBackupManifestsOnMainThread(newManifest, mapDataRoot);
                        entry.LastPulledVersion = nextVersion;
                        entry.SaveSlotIndex = newManifest.SaveSlotIndex;
                        entry.CachedManifest = newManifest;
                        SaveConfig();
                        SetBusy(false);
                        ShowBanner($"已回档至 v{targetVersion} 并发布为云端最新 v{nextVersion}！", false, 7f);
                        RefreshWorldStatusAsync(entry);
                    });
                }
                catch (Exception ex)
                {
                    EnqueueMain(() =>
                    {
                        SetBusy(false);
                        ShowBanner("回档失败: " + ex.Message, true, 7f);
                    });
                }
            });
        }

        [HideFromIl2Cpp]
        public void ForceUnlockWorldAsync(CloudWorldEntry entry)
        {
            if (entry == null) return;
            var snap = entry.Clone();
            SetBusy(true, $"正在强制解除 [{entry.WorldName}] 的云端托管锁...");
            Task.Run(async () =>
            {
                try
                {
                    var backend = CloudStorageFactory.Create(snap);
                    await WriteLockStateAsync(backend, snap, CloudLockState.StateIdle, "", "", "", "", 0, snap.CachedManifest?.InGameDay ?? 1, 0, CancellationToken.None).ConfigureAwait(false);
                    EnqueueMain(() =>
                    {
                        SetBusy(false);
                        ShowBanner($"已强制解除 [{entry.WorldName}] 云端锁！", false, 5f);
                        RefreshWorldStatusAsync(entry);
                    });
                }
                catch (Exception ex)
                {
                    EnqueueMain(() =>
                    {
                        SetBusy(false);
                        ShowBanner("解锁失败: " + ex.Message, true, 6f);
                    });
                }
            });
        }

        // =========================================================================
        // Lock File Helpers
        // =========================================================================
        [HideFromIl2Cpp]
        private static async Task WriteLockStateAsync(
            ICloudStorageBackend backend,
            CloudWorldEntry entry,
            string state,
            string nonce,
            string holderSteamId,
            string holderName,
            string roomCode,
            int hostPort,
            int inGameDay,
            int onlinePlayers,
            CancellationToken ct)
        {
            string now = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            var lockObj = new CloudLockState
            {
                WorldId = entry.WorldId,
                State = state,
                HolderSteamId = holderSteamId ?? "",
                HolderName = holderName ?? "",
                SessionNonce = nonce ?? "",
                RoomCode = roomCode ?? "",
                DirectAddress = "",
                HostPort = hostPort,
                HasPassword = !string.IsNullOrEmpty(entry.RoomPassword),
                InGameDay = inGameDay,
                OnlinePlayers = onlinePlayers,
                MaxPlayers = entry.MaxPlayers,
                AcquiredUtc = now,
                HeartbeatUtc = now,
                Version = entry.CachedManifest?.Version ?? entry.LastPulledVersion
            };
            await backend.WriteTextAsync("lock.json", CloudJson.Serialize(lockObj), ct).ConfigureAwait(false);
        }

        [HideFromIl2Cpp]
        private static async Task ReleaseLockIfOwnedAsync(CloudWorldEntry entry, string nonce, CancellationToken ct = default)
        {
            if (entry == null) return;
            try
            {
                var backend = CloudStorageFactory.Create(entry);
                string curJson = await backend.ReadTextAsync("lock.json", ct).ConfigureAwait(false);
                var cur = CloudJson.Deserialize<CloudLockState>(curJson);
                if (cur != null && !string.IsNullOrEmpty(nonce) &&
                    !string.IsNullOrEmpty(cur.SessionNonce) &&
                    !string.Equals(cur.SessionNonce, nonce, StringComparison.Ordinal))
                {
                    return; // Someone else already owns it
                }
                await WriteLockStateAsync(backend, entry, CloudLockState.StateIdle, "", "", "", "", 0, cur?.InGameDay ?? 1, 0, ct).ConfigureAwait(false);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void TryReleaseLockSyncBestEffort(CloudWorldEntry entry, string nonce)
        {
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4)))
                {
                    ReleaseLockIfOwnedAsync(entry, nonce, cts.Token).GetAwaiter().GetResult();
                }
            }
            catch { }
        }
    }
}
