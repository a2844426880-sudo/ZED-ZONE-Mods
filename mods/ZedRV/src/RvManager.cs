using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    public sealed class RvManager : MonoBehaviour
    {
        internal static RvManager Instance;
        internal static bool IsLocalPlayerInsideAnyRv;
        internal static bool IsLocalPlayerOnAnyRvRoof;
        internal static RvVehicleAttachment LocalPlayerCurrentRv;
        internal static bool IsRcKeyboardCaptureActive;
        internal static RvVehicleAttachment RcKeyboardTarget;
        internal static bool IsFreeRvSpraySessionActive;
        internal static BasicVehicle FreeRvSprayVehicle;
        internal static RvVehicleAttachment FreeRvSprayReopenTarget;
        private static bool _hasAnyParkedRv;

        private static readonly List<RvVehicleAttachment> _scratchRvs = new List<RvVehicleAttachment>(8);
        private static int _cachedHostVehicleId = -1;
        private static int _lastClosedDrivingPanelInstanceId = 0;

        internal static void SafeCloseVanillaDrivingPanel()
        {
            try
            {
                var dp = DrivingPanel._instance;
                if (dp == null)
                {
                    _lastClosedDrivingPanelInstanceId = 0;
                    return;
                }
                var go = dp.gameObject;
                if (go == null || !go.activeInHierarchy) return;
                int id = dp.GetInstanceID();
                if (id == _lastClosedDrivingPanelInstanceId) return;
                _lastClosedDrivingPanelInstanceId = id;
                dp.ClosePanel();
            }
            catch { }
        }

        private static ParticleSystem _cachedRainRoot;
        private static ParticleSystem _cachedSnowRoot;
        private static readonly List<ParticleSystem> _cachedRainSystems = new List<ParticleSystem>(8);
        private static readonly List<ParticleSystem> _cachedSnowSystems = new List<ParticleSystem>(8);
        private static readonly List<RvShelterFastEntry> _shelterEntries = new List<RvShelterFastEntry>(8);
        private static Il2CppStructArray<ParticleSystem.Particle> _weatherParticleBuf;

        private static bool _padAttrInjected;
        private static TerrainObjectAttr _padAttr;
        private static RecipeData _padRecipe;
        private static string _padRecipeSummary = "";

        internal const string RV_DEPLOY_BUTTON_NAME = "ZedRV_DeployPack";
        internal const string RV_DOOR_TOGGLE_BUTTON_NAME = "ZedRV_DoorToggle";
        internal const string RV_PASSENGER_SEAT_BUTTON_NAME = "ZedRV_PassengerSeat";
        internal const string NET_VID_PREFIX = "__ZEDRV_VID__:";
        internal static float LastDeployPackAt = -10f;
        internal static int LastDeployKeyConsumedFrame = -1;
        internal static float DeployKeySuppressUntil = -10f;
        internal static KeyCode LastDeployKeyConsumedCode = KeyCode.None;

        private sealed class NetRvIdentity
        {
            public int NetId;
            public string Uid;
            public RvKind Kind;
            public bool DoorOpen;
            public bool SlideOut;
            public string PaintId;
        }

        private static readonly Dictionary<int, NetRvIdentity> _netRvIdentityByNetId = new Dictionary<int, NetRvIdentity>(16);
        private static readonly List<int> _netVidKeyScratch = new List<int>(16);
        private static readonly Dictionary<int, float> _hostLastVidSendAt = new Dictionary<int, float>(16);
        private static readonly List<RvVehicleAttachment> _vidScratchRvs = new List<RvVehicleAttachment>(8);
        private static readonly List<RvVehicleAttachment> _grassScratchRvs = new List<RvVehicleAttachment>(8);
        private static bool _vidWasOnline;
        private static float _vidClientReqAt = -1f;
        private static int _vidClientReqAttempts;
        private static bool _pendingNetAsmActive;
        private static string _pendingNetAsmReqKey = "";
        private static float _pendingNetAsmExpiresAt = -1f;
        private static readonly List<RvResolvedIngredient> _pendingNetAsmIngs = new List<RvResolvedIngredient>(8);
        private static readonly HashSet<string> _asmHandledKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> _asmHandledQueue = new Queue<string>(64);
        private static int _asmSeqCounter = 1;
        internal static bool IsClientAssemblyPending => _pendingNetAsmActive && Time.unscaledTime < _pendingNetAsmExpiresAt;
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _rvDeployActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _rvEnterCabinActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _rvTurretActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();

        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _padOpenActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _padDismantleActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();

        private float _nextScanAt = -1f;
        private float _lastHotkeyAt = -10f;
        private float _nextUpdateErrLogAt = -10f;
        private static string _starterCheckedWorldKey = "";
        private static float _starterCheckReadyAt = -1f;
        private static int _starterSpawnAttempts = 0;
        private static bool _starterCheckDoneThisSession = false;

        public RvManager(IntPtr ptr) : base(ptr) { }

        public void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public void OnDestroy()
        {
            ResetSession();
        }

        public void OnGUI()
        {
            try
            {
                RvHudAndUpgradeUI.DrawOnGUI();
                Rv3DDecorateMode.DrawOnGUI();
            }
            catch { }
        }

        public void Update()
        {
            try
            {
                ZedRvDirectNet.EnsureRegistered();
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                if (gc == null || !GameController.initFinishFlag || player == null)
                {
                    IsLocalPlayerInsideAnyRv = false;
                    LocalPlayerCurrentRv = null;
                    _starterCheckedWorldKey = "";
                    _starterCheckReadyAt = -1f;
                    _starterSpawnAttempts = 0;
                    _starterCheckDoneThisSession = false;
                    StopKeyboardRcCapture();
                    if (Rv3DPaintStudio.IsOpen) Rv3DPaintStudio.Close(saveChanges: false);
                    if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();
                    if (RvHudAndUpgradeUI.IsAnyModalOpen) RvHudAndUpgradeUI.CloseAllModals();
                    if (RvHudAndUpgradeUI.RemotePanelOpen) RvHudAndUpgradeUI.CloseRemotePanel();
                    RvDashboardHud.SyncHud(false, null, null);
                    RvRoofTurretSystem.ClearAll();
                    RvMusicSystem.Tick(null, isGamePausedOrBlocking: true);
                    return;
                }

                RvCatalogAndAssets.EnsureRemoteItemRegistered();
                RvL10n.RefreshAutoLanguageIfNeeded(force: false);
                var prePlayer = GameController.instance?.playerCharacter;
                if (prePlayer != null)
                {
                    RvCatalogAndAssets.EnsurePlayerCarriedRemotesGridSafety(prePlayer);
                }

                if (Time.unscaledTime >= _nextScanAt)
                {
                    _nextScanAt = Time.unscaledTime + 0.40f;
                    ScanAndAttachLiveRvs();
                }

                RefreshPlayerInsideRvState(player);
                Rv3DPaintStudio.TickUpdate();

                if (player.isDriving && player.drivingVehicle != null &&
                    !IsVanillaBlockingUIOpen() && !RvHudAndUpgradeUI.IsAnyModalOpen &&
                    RvVehicleAttachment.TryGet(player.drivingVehicle, out var drivenRvHud))
                {
                    SafeCloseVanillaDrivingPanel();
                    RvDashboardHud.SyncHud(true, drivenRvHud, player);
                }
                else
                {
                    RvDashboardHud.SyncHud(false, null, null);
                }

                // 若在 3D 房车内/车顶，仅通过静态 ._instance 字段检测原版建造面板并安全关闭，绝不触碰 .instance 或 SetActive(false)
                if (IsLocalPlayerInsideAnyRv || IsLocalPlayerOnAnyRvRoof)
                {
                    try
                    {
                        bool closedVanillaBuild = false;
                        var cons = ConstructionPanel._instance;
                        if (cons != null && cons.built && IsMonoActive(cons))
                        {
                            try { cons.ClosePanel(); } catch { }
                            closedVanillaBuild = true;
                        }
                        var bp = BuildPanel._instance;
                        if (bp != null && IsMonoActive(bp))
                        {
                            try { bp.ClosePanel(); } catch { }
                            closedVanillaBuild = true;
                        }
                        if (closedVanillaBuild && LocalPlayerCurrentRv != null && !Rv3DDecorateMode.IsActive && !Rv3DDecorateMode.WasToggledRecently)
                        {
                            if (RvSecuritySystem.CanLocalPlayerAccess(LocalPlayerCurrentRv, out string deny))
                                Rv3DDecorateMode.Open(LocalPlayerCurrentRv);
                            else
                                ShowToast(deny, true);
                        }
                    }
                    catch { }
                }

                bool blocking = Time.timeScale <= 0.001f || IsVanillaBlockingUIOpen();
                RvMusicSystem.Tick(player, isGamePausedOrBlocking: blocking);
                TickMultiplayerRvIdentitySync();
                RvPaintNetSync.TickUpdate();
                RvSecuritySystem.TickJoinSync();
                RvBunkBedSystem.Tick(player, blocking);
                RvFurnitureSystem.Tick(player, blocking);
                RvRoofTurretSystem.Tick(Time.deltaTime, player, blocking);

                if (blocking)
                {
                    if (Rv3DDecorateMode.IsActive) Rv3DDecorateMode.Close();
                    if (IsRcKeyboardCaptureActive) StopKeyboardRcCapture();
                    return;
                }

                // 在 3D 房车内/车顶直接按 [B] 键热切换专属 3D 家具装修模式
                if ((IsLocalPlayerInsideAnyRv || IsLocalPlayerOnAnyRvRoof) && LocalPlayerCurrentRv != null &&
                    !IsRcKeyboardCaptureActive && !Rv3DDecorateMode.WasToggledRecently &&
                    Input.GetKeyDown(KeyCode.B) && Time.unscaledTime - _lastHotkeyAt > 0.25f)
                {
                    _lastHotkeyAt = Time.unscaledTime;
                    if (Rv3DDecorateMode.IsActive)
                    {
                        Rv3DDecorateMode.Close();
                    }
                    else if (RvSecuritySystem.CanLocalPlayerAccess(LocalPlayerCurrentRv, out string deny))
                    {
                        Rv3DDecorateMode.Open(LocalPlayerCurrentRv);
                    }
                    else
                    {
                        ShowToast(deny, true);
                    }
                }

                Rv3DDecorateMode.Tick();
                TryTickStarterLightRvSpawn(player);
                TickKeyboardRcDriving(player);

                // F7: toggle Handheld Remote Control Panel (requires physical item 889906)
                if (Input.GetKeyDown(ZedRVPlugin.CfgRemoteKey.Value) && Time.unscaledTime - _lastHotkeyAt > 0.25f)
                {
                    _lastHotkeyAt = Time.unscaledTime;
                    if (RvHudAndUpgradeUI.RemotePanelOpen)
                    {
                        RvHudAndUpgradeUI.CloseRemotePanel();
                    }
                    else if (RvCatalogAndAssets.PlayerHasRemoteItem(player))
                    {
                        var preferred = GetContextRvForPlayer(player);
                        RvHudAndUpgradeUI.OpenRemotePanel(preferred);
                    }
                    else
                    {
                        ShowToast(RvL10n.L(
                            "随身背包里没有【房车智能遥控器】！可在车内壁挂终端免费补领，或空手制作。",
                            "隨身背包裡沒有【房車智慧遙控器】！可在車內壁掛終端免費補領，或空手製作。",
                            "No [RV Smart Remote] in inventory! Claim free at cabin wall terminal or hand-craft one."), true);
                    }
                }

                // G: From driver seat always enter 3D Cabin (keeping Autopilot cruise when enabled with a valid destination);
                // inside Heavy RV cabin toggle 3D slide-outs (outside near Heavy RV is handled by the InteractUI [G] card)
                if (!IsRcKeyboardCaptureActive &&
                    Input.GetKeyDown(ZedRVPlugin.CfgDeployPackKey.Value) &&
                    Time.unscaledTime - _lastHotkeyAt > 0.35f)
                {
                    if (player.isDriving && player.drivingVehicle != null &&
                        RvVehicleAttachment.TryGet(player.drivingVehicle, out var drivenRv) &&
                        drivenRv.CabinCtrl != null)
                    {
                        _lastHotkeyAt = Time.unscaledTime;
                        var ap = drivenRv.Vehicle != null ? drivenRv.Vehicle.autopilot : null;
                        bool keepCruise = ap != null && ap.IsEnabled &&
                            RvDashboardHud.TryResolveAutopilotDestination(ap, drivenRv, out _, out _);
                        LastDeployPackAt = Time.unscaledTime;
                        MarkDeployKeyConsumed(0.45f);
                        drivenRv.CabinCtrl.EnterCabinFromDriverSeat(player, keepAutopilotCruise: keepCruise);
                    }
                    else if (IsLocalPlayerInsideAnyRv && LocalPlayerCurrentRv != null &&
                             LocalPlayerCurrentRv.Kind == RvKind.HeavyExpandable)
                    {
                        _lastHotkeyAt = Time.unscaledTime;
                        MarkDeployKeyConsumed(0.45f);
                        TryToggleDeployPackWithCooldown(LocalPlayerCurrentRv);
                    }
                }

                // F8: toggle Upgrade & Water/Power Dashboard (optional shortcut near/in RV)
                if (Input.GetKeyDown(ZedRVPlugin.CfgUpgradePanelKey.Value) && Time.unscaledTime - _lastHotkeyAt > 0.25f)
                {
                    _lastHotkeyAt = Time.unscaledTime;
                    if (RvHudAndUpgradeUI.UpgradePanelOpen)
                    {
                        RvHudAndUpgradeUI.CloseAllModals();
                    }
                    else
                    {
                        var target = GetContextRvForPlayer(player);
                        if (target != null)
                        {
                            if (!RvSecuritySystem.CanLocalPlayerAccess(target, out string deny))
                                ShowToast(deny, true);
                            else
                                RvHudAndUpgradeUI.OpenUpgradePanel(target);
                        }
                        else ShowToast(RvL10n.L(
                            "请走近或进入房车操作壁挂控制终端（或在房车旁按 F8）！",
                            "請走近或進入房車操作壁掛控制終端（或在房車旁按 F8）！",
                            "Move near or inside an RV to open the wall terminal (or press [F8])!"), false);
                    }
                }

                // U: toggle Car Music Hall modal when driving or inside/near RV
                if (!IsRcKeyboardCaptureActive &&
                    ZedRVPlugin.CfgMusicPanelKey != null &&
                    Input.GetKeyDown(ZedRVPlugin.CfgMusicPanelKey.Value) &&
                    Time.unscaledTime - _lastHotkeyAt > 0.25f)
                {
                    _lastHotkeyAt = Time.unscaledTime;
                    if (RvHudAndUpgradeUI.MusicPanelOpen)
                    {
                        RvHudAndUpgradeUI.CloseAllModals();
                    }
                    else
                    {
                        var target = GetContextRvForPlayer(player);
                        if (target != null)
                        {
                            if (!RvSecuritySystem.CanLocalPlayerAccess(target, out string deny))
                                ShowToast(deny, true);
                            else
                                RvHudAndUpgradeUI.OpenMusicPanel(target);
                        }
                        else ShowToast(RvL10n.L(
                            "请坐进房车驾驶座或走近房车再按 [U] 打开车载音乐厅！",
                            "請坐進房車駕駛座或走近房車再按 [U] 打開車載音樂廳！",
                            "Sit in or stand near your RV and press [U] to open Car Music Hall!"), false);
                    }
                }
            }
            catch (Exception ex)
            {
                if (Time.unscaledTime >= _nextUpdateErrLogAt)
                {
                    _nextUpdateErrLogAt = Time.unscaledTime + 5f;
                    ZedRVPlugin.LogWarn("RvManager Update 异常: " + ex.Message);
                }
            }
        }

        [HideFromIl2Cpp]
        internal static void DevSpawnTestRv(RvKind kind)
        {
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || !GameController.initFinishFlag || player == null)
            {
                ShowToast(RvL10n.L("请先进入游戏存档后再召唤测试房车！", "請先進入遊戲存檔後再召喚測試房車！", "Load into a world save before spawning a test RV!"), false);
                return;
            }

            Vector2 pos = PickClearSpawnPosition(player, kind);
            var rv = SpawnRv(kind, pos, wreckedDefault: false, includeTestUpgradeKit: true);
            if (rv != null)
            {
                string gKey = GetDeployPackKeyDisplayName();
                ShowToast(RvL10n.L(
                    $"【真 3D 房车就绪】已召唤 {rv.GetDisplayTitle()}！走近车门按 [F] 即可进入 3D 车厢（内按 [B] 摆 3D 家具），自动驾驶时按 [{gKey}] 可巡航离座住舱！",
                    $"【真 3D 房車就緒】已召喚 {rv.GetDisplayTitle()}！走近車門按 [F] 即可進入 3D 車廂（內按 [B] 擺 3D 家具），自動駕駛時按 [{gKey}] 可巡航離座住艙！",
                    $"[True 3D RV Ready] Spawned {rv.GetDisplayTitle()}! Press [F] at cabin door to enter ([B] for 3D furniture), or [{gKey}] to cruise & roam!"), true);
            }
            else
            {
                ShowToast(RvL10n.L(
                    "当前区块暂未就绪或附近空间不足，请走到开阔平地再试！",
                    "目前區塊暫未就緒或附近空間不足，請走到開闊平地再試！",
                    "Chunk not ready or insufficient space nearby — move to open flat ground!"), true);
            }
        }

        public void LateUpdate()
        {
            try
            {
                CullWeatherParticlesInParkedRvs();
                RvDeckItemLayerSystem.TickLateUpdate();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void StopKeyboardRcCapture()
        {
            if (RcKeyboardTarget != null)
            {
                RcKeyboardTarget.StopAllRemoteDriving(true);
            }
            IsRcKeyboardCaptureActive = false;
            RcKeyboardTarget = null;
        }

        [HideFromIl2Cpp]
        private static void TickKeyboardRcDriving(HumanCharacterController player)
        {
            if (!IsRcKeyboardCaptureActive) return;
            if (RcKeyboardTarget == null || RcKeyboardTarget.Vehicle == null || RcKeyboardTarget.IsParked ||
                !RvHudAndUpgradeUI.RemotePanelOpen || player == null || player.isDriving ||
                !RvCatalogAndAssets.PlayerHasRemoteItem(player))
            {
                StopKeyboardRcCapture();
                return;
            }

            if (RcKeyboardTarget.Vehicle.driverCharacterController != null)
            {
                StopKeyboardRcCapture();
                return;
            }

            if (!RcKeyboardTarget.IsManualRcDrivingActive)
            {
                if (!RcKeyboardTarget.StartManualRc(out string m))
                {
                    ShowToast(m, true);
                    StopKeyboardRcCapture();
                    return;
                }
            }

            float thr = 0f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) thr += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) thr -= 1f;

            float st = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) st -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) st += 1f;

            bool hb = Input.GetKey(KeyCode.Space);

            // 若键盘遥控期间引擎意外熄火（如切换瞬间耗尽启动电），按键操作时自动节流重试点火或给出明示原因
            if ((Mathf.Abs(thr) > 0.05f || Mathf.Abs(st) > 0.05f) && !hb && !RcKeyboardTarget.IsEngineRunning())
            {
                if (!RcKeyboardTarget.TryAutoRestartEngineDuringRc(out string failReason))
                {
                    ShowToast(failReason, true);
                    StopKeyboardRcCapture();
                    return;
                }
            }

            RcKeyboardTarget.SetManualRcInput(thr, st, hb);
        }

        [HideFromIl2Cpp]
        internal static void GetAllLiveRvs(List<RvVehicleAttachment> results, HumanCharacterController sortByPlayer = null)
        {
            RvVehicleAttachment.PruneAndCollect(results);
            if (sortByPlayer != null && results.Count > 1)
            {
                Vector2 pPos = sortByPlayer.transform.position;
                results.Sort((a, b) =>
                {
                    float da = a.Vehicle != null ? Vector2.SqrMagnitude((Vector2)a.Vehicle.transform.position - pPos) : float.MaxValue;
                    float db = b.Vehicle != null ? Vector2.SqrMagnitude((Vector2)b.Vehicle.transform.position - pPos) : float.MaxValue;
                    return da.CompareTo(db);
                });
            }
        }

        [HideFromIl2Cpp]
        internal static void ResetSession()
        {
            IsLocalPlayerInsideAnyRv = false;
            IsLocalPlayerOnAnyRvRoof = false;
            LocalPlayerCurrentRv = null;
            _hasAnyParkedRv = false;
            _lastClosedDrivingPanelInstanceId = 0;
            ClearFreeSpraySession();
            StopKeyboardRcCapture();
            _cachedRainRoot = null;
            _cachedSnowRoot = null;
            _cachedRainSystems.Clear();
            _cachedSnowSystems.Clear();
            _shelterEntries.Clear();
            RvHudAndUpgradeUI.CloseAllModals();
            RvHudAndUpgradeUI.CloseRemotePanel();
            RvVehicleAttachment.ActiveArcFurnacePanelRv = null;
            RvDashboardHud.SyncHud(false, null, null);
            RvMusicSystem.ShutdownAll();
            RvSecuritySystem.ResetSession();
            RvPaintNetSync.ResetSession();
            RvAeTerminalBridge.ResetSession();
            Rv3DFurnitureManager.ResetClientSyncState();
            Rv3DCabinController.ResetNetSyncState();
            RvRespawnAnchorSystem.ResetSession();
            RvBunkBedSystem.ResetSession();
            RvRoofTurretSystem.ClearAll();
            RvCabinBallistics.Dispose();
            RvDeckItemLayerSystem.Dispose();
            Rv3DPaintStudio.Dispose();
            RvInteriorSurfaces.Dispose();
            RvFurnitureSystem.ResetSession();
            RvL10n.ResetSession();
            RvCatalogAndAssets.ResetSession();
            RvStatePersistence.ResetSession();
            _padAttrInjected = false;
            _padAttr = null;
            _padRecipe = null;
            _padOpenActions.Clear();
            _padDismantleActions.Clear();
            _rvDeployActions.Clear();
            LastDeployPackAt = -10f;
            LastDeployKeyConsumedFrame = -1;
            DeployKeySuppressUntil = -10f;
            LastDeployKeyConsumedCode = KeyCode.None;
            _starterCheckedWorldKey = "";
            _starterCheckReadyAt = -1f;
            _starterSpawnAttempts = 0;
            _starterCheckDoneThisSession = false;
            _netRvIdentityByNetId.Clear();
            _netVidKeyScratch.Clear();
            _hostLastVidSendAt.Clear();
            _vidScratchRvs.Clear();
            _grassScratchRvs.Clear();
            _vidWasOnline = false;
            _vidClientReqAt = -1f;
            _vidClientReqAttempts = 0;
            _pendingNetAsmActive = false;
            _pendingNetAsmReqKey = "";
            _pendingNetAsmExpiresAt = -1f;
            _pendingNetAsmIngs.Clear();
            _asmHandledKeys.Clear();
            _asmHandledQueue.Clear();
        }

        [HideFromIl2Cpp]
        internal static string GetDeployPackKeyDisplayName()
        {
            KeyCode kc = ZedRVPlugin.CfgDeployPackKey != null ? ZedRVPlugin.CfgDeployPackKey.Value : KeyCode.G;
            string s = kc.ToString();
            if (s.StartsWith("Alpha", StringComparison.Ordinal) && s.Length == 6)
                return s.Substring(5);
            return s;
        }

        [HideFromIl2Cpp]
        internal static void MarkDeployKeyConsumed(float suppressSeconds = 0.45f)
        {
            LastDeployKeyConsumedFrame = Time.frameCount;
            DeployKeySuppressUntil = Mathf.Max(DeployKeySuppressUntil, Time.unscaledTime + suppressSeconds);
            LastDeployKeyConsumedCode = ZedRVPlugin.CfgDeployPackKey != null ? ZedRVPlugin.CfgDeployPackKey.Value : KeyCode.G;
        }

        [HideFromIl2Cpp]
        internal static bool IsThrowSuppressedByRvAction()
        {
            return Time.frameCount == LastDeployKeyConsumedFrame || Time.unscaledTime < DeployKeySuppressUntil;
        }

        [HideFromIl2Cpp]
        internal static bool IsActiveRvDeployHotkeyBlockingVanillaKey(string actionName)
        {
            if (string.IsNullOrEmpty(actionName) || actionName.StartsWith("ZedRV_", StringComparison.Ordinal))
                return false;

            KeyCode deployKc = ZedRVPlugin.CfgDeployPackKey != null ? ZedRVPlugin.CfgDeployPackKey.Value : KeyCode.G;
            KeyCode actionKc = KeyCode.None;
            try { actionKc = GameInputManager.GetKeyMap(actionName); } catch { }

            if (IsThrowSuppressedByRvAction())
            {
                if (string.Equals(actionName, "Throw", StringComparison.Ordinal) ||
                    (LastDeployKeyConsumedCode != KeyCode.None && actionKc == LastDeployKeyConsumedCode) ||
                    (deployKc != KeyCode.None && actionKc == deployKc))
                    return true;
            }

            if (!IsRcKeyboardCaptureActive && !IsVanillaBlockingUIOpen() && deployKc != KeyCode.None && actionKc == deployKc)
            {
                if (IsLocalPlayerInsideAnyRv && LocalPlayerCurrentRv != null && LocalPlayerCurrentRv.Kind == RvKind.HeavyExpandable)
                    return true;

                var p = GameController.instance?.playerCharacter;
                if (p != null && p.isDriving && p.drivingVehicle != null && RvVehicleAttachment.TryGet(p.drivingVehicle, out _))
                    return true;
            }

            return false;
        }

        [HideFromIl2Cpp]
        internal static void TryToggleDeployPackWithCooldown(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Vehicle == null || rv.CabinCtrl == null) return;
            if (Time.unscaledTime - LastDeployPackAt < 0.45f) return;
            LastDeployPackAt = Time.unscaledTime;
            MarkDeployKeyConsumed(0.45f);
            rv.CabinCtrl.ToggleSlideOut(out string msg);
            ShowToast(msg, true);
        }

        [HideFromIl2Cpp]
        internal static void EnsureDeployInteractRow(InteractObjectData iod, RvVehicleAttachment rv)
        {
            if (iod == null || iod.interactDataList == null || rv == null || rv.CabinCtrl == null) return;
            if (rv.CabinCtrl.IsLocalInsideOrRoof) return;
            var list = iod.interactDataList;
            var ptr = rv.Pointer;

            // 1. 移除旧版 [T] 进入车厢行 与 原版 [Z] 喷涂涂装行；并将联机原版抢占 [Z] 键的「乘坐(乘客座)」重绑至 [V]，确保 [Z] 永久专属 3D 车门
            string zKeyBtn = "";
            try { zKeyBtn = GameConfigs.slaughterInteractKey; } catch { }
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var d = list[i];
                if (d == null) continue;
                if (string.Equals(d.interactButtonName, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, StringComparison.Ordinal))
                {
                    list.RemoveAt(i);
                    continue;
                }
                string s = d.interactStr ?? "";
                if (s.IndexOf("喷涂", StringComparison.Ordinal) >= 0 ||
                    s.IndexOf("喷漆", StringComparison.Ordinal) >= 0 ||
                    s.IndexOf("涂装", StringComparison.Ordinal) >= 0 ||
                    s.IndexOf("塗裝", StringComparison.Ordinal) >= 0 ||
                    s.IndexOf("Spray", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    s.IndexOf("Paint", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    list.RemoveAt(i);
                    continue;
                }
                if (!string.IsNullOrEmpty(zKeyBtn) &&
                    string.Equals(d.interactButtonName, zKeyBtn, StringComparison.Ordinal))
                {
                    d.interactButtonName = RV_PASSENGER_SEAT_BUTTON_NAME;
                }
            }

            // 2. 注入 [Z] 打开/关闭 3D 车门（开完门可直接走向门洞进入 3D 车厢）
            if (!_rvEnterCabinActions.TryGetValue(ptr, out var doorAct))
            {
                var captured = rv;
                doorAct = (Action<Il2CppSystem.Object>)(_ =>
                {
                    if (captured?.CabinCtrl == null) return;
                    captured.CabinCtrl.ToggleDoor();
                    var p = GameController.instance?.playerCharacter;
                    if (p != null && captured.Vehicle != null)
                    {
                        try { captured.Vehicle.OnPlayerExitRange(); captured.Vehicle.OnPlayerEnterRange(); } catch { }
                    }
                });
                _rvEnterCabinActions[ptr] = doorAct;
            }
            bool canAccess = RvSecuritySystem.CanLocalPlayerAccess(rv, out _);
            bool isDoorOpen = rv.Record != null && rv.Record.DoorOpen;
            string doorLabel = !canAccess
                ? RvL10n.L("房车已上锁 (仅车主/白名单)", "房車已上鎖 (僅車主/白名單)", "RV Locked (Owner/Whitelist)")
                : (isDoorOpen
                    ? RvL10n.L("关闭 3D 车门", "關閉 3D 車門", "Close 3D Door")
                    : RvL10n.L("打开 3D 车门", "打開 3D 車門", "Open 3D Door"));
            bool updatedDoor = false;
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d != null && string.Equals(d.interactButtonName, RV_DOOR_TOGGLE_BUTTON_NAME, StringComparison.Ordinal))
                {
                    d.interactStr = doorLabel;
                    d.interactAction = doorAct;
                    d.holdingTime = 0f;
                    updatedDoor = true;
                    break;
                }
            }
            if (!updatedDoor)
            {
                list.Add(new InteractData
                {
                    interactStr = doorLabel,
                    interactButtonName = RV_DOOR_TOGGLE_BUTTON_NAME,
                    holdingTime = 0f,
                    interactObjectTemp = iod.interactObject,
                    interactAction = doorAct,
                });
            }

            // 3. 若安装了车顶重机枪塔且本地尚未入座，注入 [T] 登上车顶机枪塔（支持联机队友开车时直接登塔！）
            if (rv.Record != null && rv.Record.HasRoofTurret && !RvRoofTurretSystem.IsLocalInTurret)
            {
                if (!_rvTurretActions.TryGetValue(ptr, out var turAct))
                {
                    var captured = rv;
                    turAct = (Action<Il2CppSystem.Object>)(_ =>
                    {
                        var p = GameController.instance?.playerCharacter;
                        if (p != null) RvRoofTurretSystem.TryEnterTurret(captured, p);
                    });
                    _rvTurretActions[ptr] = turAct;
                }
                string turLbl = rv.Kind == RvKind.HeavyExpandable
                    ? RvL10n.L("登上车顶双联重机枪塔", "登上車頂雙聯重機槍塔", "Man Roof Twin Heavy MG")
                    : RvL10n.L("登上车顶 7.62 机枪塔", "登上車頂 7.62 機槍塔", "Man Roof 7.62 MG");
                bool updatedTur = false;
                for (int i = 0; i < list.Count; i++)
                {
                    var d = list[i];
                    if (d != null && string.Equals(d.interactButtonName, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
                    {
                        d.interactStr = turLbl;
                        d.interactAction = turAct;
                        d.holdingTime = 0f;
                        updatedTur = true;
                        break;
                    }
                }
                if (!updatedTur)
                {
                    list.Add(new InteractData
                    {
                        interactStr = turLbl,
                        interactButtonName = RvRoofTurretSystem.RV_TURRET_BUTTON_NAME,
                        holdingTime = 0f,
                        interactObjectTemp = iod.interactObject,
                        interactAction = turAct,
                    });
                }
            }
            else
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var d = list[i];
                    if (d != null && string.Equals(d.interactButtonName, RvRoofTurretSystem.RV_TURRET_BUTTON_NAME, StringComparison.Ordinal))
                        list.RemoveAt(i);
                }
            }

            // 4. 重型房车额外注入 [G] 展开/收回 3D 液压拓展舱
            if (rv.Kind != RvKind.HeavyExpandable)
            {
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var d = list[i];
                    if (d != null && string.Equals(d.interactButtonName, RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
                        list.RemoveAt(i);
                }
                return;
            }

            if (!_rvDeployActions.TryGetValue(ptr, out var deployAct))
            {
                var captured = rv;
                deployAct = (Action<Il2CppSystem.Object>)(_ => TryToggleDeployPackWithCooldown(captured));
                _rvDeployActions[ptr] = deployAct;
            }

            string deployLabel = rv.CabinCtrl.IsSlideOutExpanded
                ? RvL10n.L("收回 3D 液压拓展舱", "收回 3D 液壓拓展艙", "Retract 3D Slide-Outs")
                : RvL10n.L("展开 3D 液压拓展舱", "展開 3D 液壓拓展艙", "Extend 3D Slide-Outs");
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d != null && string.Equals(d.interactButtonName, RV_DEPLOY_BUTTON_NAME, StringComparison.Ordinal))
                {
                    d.interactStr = deployLabel;
                    d.interactAction = deployAct;
                    d.holdingTime = 0f;
                    return;
                }
            }

            var entry = new InteractData();
            entry.interactStr = deployLabel;
            entry.interactButtonName = RV_DEPLOY_BUTTON_NAME;
            entry.holdingTime = 0f;
            entry.interactObjectTemp = iod.interactObject;
            entry.interactAction = deployAct;
            list.Add(entry);
        }

        [HideFromIl2Cpp]
        internal static RvVehicleAttachment FindLiveRvByUid(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv != null && string.Equals(rv.RvUid, uid, StringComparison.Ordinal))
                    return rv;
            }
            return null;
        }

        [HideFromIl2Cpp]
        internal static string ResolveRvDisplayTitleByInventoryId(string invId, out bool hasCustomName)
        {
            hasCustomName = false;
            if (!RvStatePersistence.TryParseInventoryId(invId, out string uid, out RvKind kind))
                return null;

            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv != null && string.Equals(rv.Uid, uid, StringComparison.Ordinal))
                {
                    hasCustomName = rv.HasCustomName;
                    return rv.GetDisplayTitle();
                }
            }

            RvStatePersistence.EnsureLoadedForCurrentWorld();
            if (RvStatePersistence.CurrentStore != null &&
                RvStatePersistence.CurrentStore.Records != null &&
                RvStatePersistence.CurrentStore.Records.TryGetValue(uid, out var rec) &&
                rec != null &&
                !string.IsNullOrWhiteSpace(rec.CustomName))
            {
                hasCustomName = true;
                return rec.CustomName.Trim();
            }

            return RvPaintThemes.GetDefaultModelTitle(kind);
        }

        [HideFromIl2Cpp]
        internal static void RefreshPlayerInsideRvState(HumanCharacterController player)
        {
            IsLocalPlayerInsideAnyRv = false;
            IsLocalPlayerOnAnyRvRoof = false;
            LocalPlayerCurrentRv = null;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            _hasAnyParkedRv = _scratchRvs.Count > 0;
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.CabinCtrl == null) continue;
                if (rv.CabinCtrl.IsLocalOnRoofDeck)
                {
                    IsLocalPlayerOnAnyRvRoof = true;
                    if (LocalPlayerCurrentRv == null) LocalPlayerCurrentRv = rv;
                }
                if (rv.CabinCtrl.IsLocalInsideCabin)
                {
                    IsLocalPlayerInsideAnyRv = true;
                    LocalPlayerCurrentRv = rv;
                }
            }
        }

        [HideFromIl2Cpp]
        internal static string GetInteractButtonName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.terrainObjectInteractKey)) return GameConfigs.terrainObjectInteractKey; } catch { }
            try { if (!string.IsNullOrEmpty(GameConfigs.itemInteractKey)) return GameConfigs.itemInteractKey; } catch { }
            return "InteractTerrainObject";
        }

        [HideFromIl2Cpp]
        internal static bool IsWorldPositionInsideAnyParkedRv(Vector2 worldPos)
        {
            if (!_hasAnyParkedRv) return false;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.CabinCtrl != null && rv.CabinCtrl.IsWorldPointInsideCabin(worldPos))
                    return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool IsWorldPositionShelteredByAnyParkedRv(Vector2 worldPos)
        {
            if (!_hasAnyParkedRv) return false;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.CabinCtrl == null) continue;
                if (rv.CabinCtrl.IsWorldPointInsideCabin(worldPos)) return true;
                if (rv.CabinCtrl.IsWorldPointUnder3DAwning(worldPos)) return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool IsPlayerHiddenByClosedRvShutters(HumanCharacterController p, out RvVehicleAttachment hidingRv)
        {
            hidingRv = null;
            if (p == null || !p.isPlayer) return false;
            var curRv = LocalPlayerCurrentRv;
            if (curRv != null && curRv.CabinCtrl != null && curRv.Record != null &&
                curRv.CabinCtrl.IsLocalInsideCabin &&
                curRv.Record.HasWindowShutters && curRv.Record.ShuttersClosed)
            {
                hidingRv = curRv;
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool ValidateTerrainObjectPlacement(TerrainObject to, out string blockReason)
        {
            blockReason = "";
            if (IsLocalPlayerInsideAnyRv || IsLocalPlayerOnAnyRvRoof)
            {
                blockReason = RvL10n.L(
                    "房车车厢内不再摆原版 2D 家具，请直接按 [B] 打开专属 3D 家具装修模式！",
                    "房車車廂內不再擺原版 2D 家具，請直接按 [B] 開啟專屬 3D 家具裝修模式！",
                    "Inside the RV cabin, press [B] to use the dedicated 3D Furniture Decorate Mode!");
                return false;
            }
            if (!_hasAnyParkedRv || to == null) return true;

            Vector2 center = to.transform.position;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.CabinCtrl != null && rv.CabinCtrl.IsWorldPointInsideCabinOrRoof(center))
                {
                    blockReason = RvL10n.L(
                        "不可从车外直接向 3D 房车车厢内摆放 2D 建筑，请进舱后按 [B] 摆放专属 3D 家具！",
                        "不可從車外直接向 3D 房車車廂內擺放 2D 建築，請進艙後按 [B] 擺放專屬 3D 家具！",
                        "Cannot place 2D buildings inside an RV — enter the 3D cabin and press [B] for 3D furniture!");
                    return false;
                }
            }
            return true;
        }

        [HideFromIl2Cpp]
        internal static bool IsVoxelStrokeBlockedByAnyRv(Il2CppSystem.Collections.Generic.List<VoxelBuildTool.StrokeCell> cells, out string blockReason)
        {
            blockReason = "";
            if (IsLocalPlayerInsideAnyRv || IsLocalPlayerOnAnyRvRoof)
            {
                blockReason = RvL10n.L(
                    "在 3D 房车车厢或车顶上无法使用方块建造，请下车到地面建造，或车内按 [B] 摆 3D 家具！",
                    "在 3D 房車車廂或車頂上無法使用方塊建造，請下車到地面建造，或車內按 [B] 擺 3D 家具！",
                    "Cannot use Voxel Build Tool inside or on top of an RV — use [B] for 3D cabin furniture!");
                return true;
            }
            if (!_hasAnyParkedRv || cells == null || cells.Count == 0) return false;

            float vs = VoxelGrid.voxelSize;
            if (vs <= 0.001f) vs = 0.25f;

            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int ci = 0; ci < cells.Count; ci++)
            {
                var c = cells[ci];
                Vector2 wp = new Vector2((c.globalVx + 0.5f) * vs, (c.globalVy + 0.5f) * vs);
                for (int ri = 0; ri < _scratchRvs.Count; ri++)
                {
                    var rv = _scratchRvs[ri];
                    if (rv?.CabinCtrl != null && rv.CabinCtrl.IsWorldPointInsideCabinOrRoof(wp))
                    {
                        blockReason = RvL10n.L(
                            "不可在房车 3D 车身或车顶区域进行方块建造！",
                            "不可在房車 3D 車身或車頂區域進行方塊建造！",
                            "Cannot place voxel blocks inside an RV 3D hull or roof footprint!");
                        return true;
                    }
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static void NotifyTerrainObjectChanged(TerrainObject to)
        {
        }

        [HideFromIl2Cpp]
        internal static void NotifyTerrainObjectRemoved(TerrainObject to)
        {
        }

        [HideFromIl2Cpp]
        private static void CollectParticleSystems(ParticleSystem root, List<ParticleSystem> dest)
        {
            dest.Clear();
            if (root == null) return;
            var arr = root.GetComponentsInChildren<ParticleSystem>(true);
            if (arr == null) return;
            for (int i = 0; i < arr.Length; i++)
            {
                var ps = arr[i];
                if (ps != null && !dest.Contains(ps)) dest.Add(ps);
            }
        }

        [HideFromIl2Cpp]
        private static void CullWeatherParticlesInParkedRvs()
        {
            if (!_hasAnyParkedRv || !GameController.initFinishFlag) return;
            var wc = WeatherController.instance;
            if (wc == null) return;
            bool raining = wc.isRaining;
            bool snowing = wc.snowFlag;
            if (!raining && !snowing) return;

            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            if (_scratchRvs.Count == 0) return;

            _shelterEntries.Clear();
            float allMinX = float.MaxValue, allMaxX = float.MinValue;
            float allMinY = float.MaxValue, allMaxY = float.MinValue;

            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.Vehicle == null || rv.CabinCtrl == null) continue;
                if (!rv.Vehicle.isInScreen || rv.Vehicle.layerHiddenFlag) continue;
                if (!rv.CabinCtrl.TryBuildShelterFastEntry(out var entry)) continue;

                _shelterEntries.Add(entry);
                if (entry.MinX < allMinX) allMinX = entry.MinX;
                if (entry.MaxX > allMaxX) allMaxX = entry.MaxX;
                if (entry.MinY < allMinY) allMinY = entry.MinY;
                if (entry.MaxY > allMaxY) allMaxY = entry.MaxY;
            }

            if (_shelterEntries.Count == 0) return;

            var rRoot = wc.rainParticle;
            var sRoot = wc.snowParticle;
            if (rRoot != _cachedRainRoot)
            {
                _cachedRainRoot = rRoot;
                CollectParticleSystems(rRoot, _cachedRainSystems);
            }
            if (sRoot != _cachedSnowRoot)
            {
                _cachedSnowRoot = sRoot;
                CollectParticleSystems(sRoot, _cachedSnowSystems);
            }

            if (raining && _cachedRainSystems.Count > 0)
                CullWeatherSystemList(_cachedRainSystems, allMinX, allMaxX, allMinY, allMaxY);
            if (snowing && _cachedSnowSystems.Count > 0)
                CullWeatherSystemList(_cachedSnowSystems, allMinX, allMaxX, allMinY, allMaxY);
        }

        [HideFromIl2Cpp]
        private static void CullWeatherSystemList(
            List<ParticleSystem> systems,
            float allMinX,
            float allMaxX,
            float allMinY,
            float allMaxY)
        {
            int shelterCount = _shelterEntries.Count;
            for (int k = 0; k < systems.Count; k++)
            {
                var ps = systems[k];
                if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                int pCount = ps.particleCount;
                if (pCount <= 0) continue;

                int maxRead = Mathf.Min(1024, pCount);
                if (_weatherParticleBuf == null || _weatherParticleBuf.Length < maxRead)
                    _weatherParticleBuf = new Il2CppStructArray<ParticleSystem.Particle>(Mathf.Max(1024, maxRead));

                int got = ps.GetParticles(_weatherParticleBuf, maxRead);
                if (got <= 0) continue;

                bool isWorld = ps.main.simulationSpace == ParticleSystemSimulationSpace.World;
                Matrix4x4 l2w = isWorld ? default : ps.transform.localToWorldMatrix;
                Span<ParticleSystem.Particle> span = _weatherParticleBuf.AsSpan();

                bool changed = false;
                for (int i = 0; i < got; i++)
                {
                    ref ParticleSystem.Particle pt = ref span[i];
                    if (pt.m_Lifetime <= 0f) continue;

                    Vector3 pos = pt.m_Position;
                    float wx, wy;
                    if (isWorld)
                    {
                        wx = pos.x;
                        wy = pos.y;
                    }
                    else
                    {
                        wx = l2w.m00 * pos.x + l2w.m01 * pos.y + l2w.m02 * pos.z + l2w.m03;
                        wy = l2w.m10 * pos.x + l2w.m11 * pos.y + l2w.m12 * pos.z + l2w.m13;
                    }

                    if (wx < allMinX || wx > allMaxX || wy < allMinY || wy > allMaxY)
                        continue;

                    for (int s = 0; s < shelterCount; s++)
                    {
                        if (_shelterEntries[s].IsSheltered(wx, wy))
                        {
                            pt.m_Lifetime = 0f;
                            changed = true;
                            break;
                        }
                    }
                }
                if (changed) ps.SetParticles(_weatherParticleBuf, got);
            }
        }

        [HideFromIl2Cpp]
        internal static RvVehicleAttachment GetContextRvForPlayer(HumanCharacterController player)
        {
            if (player == null) return null;
            if (player.isDriving && player.drivingVehicle != null &&
                RvVehicleAttachment.TryGet(player.drivingVehicle, out var driven))
            {
                return driven;
            }
            if (LocalPlayerCurrentRv != null) return LocalPlayerCurrentRv;

            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            Vector2 pPos = player.transform.position;
            sbyte pZ = player.characterData != null ? player.characterData.zLevel : (sbyte)0;
            RvVehicleAttachment best = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv.Vehicle == null || rv.Vehicle.vehicleData == null) continue;
                if (rv.Vehicle.vehicleData.zLevel != pZ) continue;
                if (rv.CabinCtrl != null && rv.CabinCtrl.IsPlayerNearAnyPart(pPos, 3.5f))
                {
                    return rv;
                }
                float d = Vector2.Distance(pPos, (Vector2)rv.Vehicle.transform.position);
                if (d <= 5.8f && d < bestDist)
                {
                    bestDist = d;
                    best = rv;
                }
            }
            return best;
        }

        [HideFromIl2Cpp]
        internal static bool IsWorldPositionPoweredByAnyParkedRv(Vector2 pos, sbyte zLayer)
        {
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.CabinCtrl == null || rv.Record == null || rv.Vehicle?.vehicleData == null) continue;
                if (rv.Vehicle.vehicleData.zLevel != zLayer) continue;
                if (rv.Record.BatteryWh > 2f && rv.CabinCtrl.IsWorldPointInsideCabinOrRoof(pos)) return true;
                if (rv.IsExternalPowerActiveNow())
                {
                    float rad = rv.GetExternalPowerRadius();
                    if (((Vector2)rv.Vehicle.transform.position - pos).sqrMagnitude <= rad * rad)
                        return true;
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool IsWorldPosInsideAnyParkedRvFootprint(Vector2 pos, sbyte zLayer)
        {
            return TryFindParkedRvAtPosition(pos, zLayer, out _);
        }

        [HideFromIl2Cpp]
        internal static bool TryFindParkedRvAtPosition(Vector2 pos, sbyte zLayer, out RvVehicleAttachment foundRv)
        {
            foundRv = null;
            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv?.CabinCtrl == null || rv.Record == null || rv.Vehicle?.vehicleData == null) continue;
                if (rv.Vehicle.vehicleData.zLevel != zLayer) continue;
                if (rv.CabinCtrl.IsWorldPointInsideCabinOrRoof(pos))
                {
                    foundRv = rv;
                    return true;
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static void RefreshAssemblyPadLocalization()
        {
            try
            {
                if (_padAttr != null)
                {
                    _padAttr.chineseName = GetAssemblyPadName();
                    _padAttr.chineseDescription = GetAssemblyPadDesc();
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void PowerAllParkedRvConsumers()
        {
            var pm = ProductionManager.instance;
            if (pm == null || pm.electricConsumingPDList == null) return;

            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            if (_scratchRvs.Count == 0) return;

            for (int r = 0; r < _scratchRvs.Count; r++)
            {
                _scratchRvs[r].ResetExternalExportPending();
            }

            for (int i = 0; i < pm.electricConsumingPDList.Count; i++)
            {
                var pd = pm.electricConsumingPDList[i];
                if (pd == null || pd.terrainObjectTemp == null || pd.terrainObjectTemp.objectData == null) continue;
                if (!pd.craftFinishFlag || pd.powerSwitchOff) continue;

                Vector2 pos = pd.terrainObjectTemp.transform.position;
                sbyte zLayer = pd.terrainObjectTemp.objectData.zLayer;

                bool insideAnyCabin = false;
                for (int r = 0; r < _scratchRvs.Count; r++)
                {
                    var rv = _scratchRvs[r];
                    if (rv?.CabinCtrl == null || rv.Record == null || rv.Vehicle?.vehicleData == null) continue;
                    if (rv.Record.BatteryWh <= 2f) continue;
                    if (rv.Vehicle.vehicleData.zLevel != zLayer) continue;
                    if (rv.CabinCtrl.IsWorldPointInsideCabinOrRoof(pos))
                    {
                        insideAnyCabin = true;
                        break;
                    }
                }

                if (insideAnyCabin)
                {
                    pd.powerInputSufficientFloat = Mathf.Max(pd.powerInputSufficientFloat, 1f);
                    pd.gridSupplyFactor = Mathf.Max(pd.gridSupplyFactor, 1f);
                    continue;
                }

                // 不抢占原版发电机电网已供足电的设备，避免白耗房车电量
                if (pd.powerInputSufficientFloat >= 0.99f && pd.gridSupplyFactor >= 0.99f) continue;

                float ratedW = (pd.terrainObjectAttr != null && pd.terrainObjectAttr.electricWattage > 1f)
                    ? pd.terrainObjectAttr.electricWattage
                    : 50f;

                RvVehicleAttachment bestRv = null;
                float bestDistSq = float.MaxValue;
                for (int r = 0; r < _scratchRvs.Count; r++)
                {
                    var rv = _scratchRvs[r];
                    if (rv == null || !rv.IsExternalPowerActiveNow()) continue;
                    if (rv.Vehicle?.vehicleData == null || rv.Vehicle.vehicleData.zLevel != zLayer) continue;

                    float rad = rv.GetExternalPowerRadius();
                    float distSq = ((Vector2)rv.Vehicle.transform.position - pos).sqrMagnitude;
                    if (distSq > rad * rad) continue;
                    if (!rv.CanAcceptExternalConsumer(ratedW)) continue;

                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
                        bestRv = rv;
                    }
                }

                if (bestRv != null)
                {
                    pd.powerInputSufficientFloat = Mathf.Max(pd.powerInputSufficientFloat, 1f);
                    pd.gridSupplyFactor = Mathf.Max(pd.gridSupplyFactor, 1f);
                    bestRv.AccumulateExternalConsumer(ratedW);
                }
            }

            for (int r = 0; r < _scratchRvs.Count; r++)
            {
                _scratchRvs[r].CommitExternalExportSnapshot();
            }
        }

        [HideFromIl2Cpp]
        internal static float QueryBaseGridChargeWattsForRv(RvVehicleAttachment rv, out bool hasLiveGrid)
        {
            hasLiveGrid = false;
            if (rv == null || rv.Vehicle == null || rv.Vehicle.vehicleData == null || rv.Record == null)
                return 0f;
            if (!rv.Record.GridChargeEnabled || rv.Record.ExternalPowerExportOn)
                return 0f;
            if (!rv.IsStationaryForExternalPower())
                return 0f;

            var pm = ProductionManager.instance;
            if (pm == null || pm.electricGrids == null || pm.electricGrids.Count == 0)
                return 0f;

            const float gridRange = 12.5f;
            const float gridRangeSq = gridRange * gridRange;
            Vector2 rvPos = rv.Vehicle.transform.position;
            sbyte zLayer = rv.Vehicle.vehicleData.zLevel;

            bool IsExteriorGridNodeNearRv(ProductionData pd)
            {
                if (pd == null || !pd.craftFinishFlag) return false;
                var to = pd.terrainObjectTemp;
                if (to == null || to.objectData == null || to.objectData.zLayer != zLayer) return false;
                Vector2 nPos = to.transform.position;
                if ((nPos - rvPos).sqrMagnitude > gridRangeSq) return false;
                if (rv.CabinCtrl != null && rv.CabinCtrl.IsWorldPointInsideCabinOrRoof(nPos)) return false;
                return true;
            }

            try
            {
                for (int g = 0; g < pm.electricGrids.Count; g++)
                {
                    var grid = pm.electricGrids[g];
                    if (grid == null) continue;

                    bool nearThisGrid = false;
                    if (grid.poles != null)
                    {
                        for (int i = 0; i < grid.poles.Count && !nearThisGrid; i++)
                            if (IsExteriorGridNodeNearRv(grid.poles[i])) nearThisGrid = true;
                    }
                    if (!nearThisGrid && grid.generators != null)
                    {
                        for (int i = 0; i < grid.generators.Count && !nearThisGrid; i++)
                            if (IsExteriorGridNodeNearRv(grid.generators[i])) nearThisGrid = true;
                    }
                    if (!nearThisGrid && grid.storages != null)
                    {
                        for (int i = 0; i < grid.storages.Count && !nearThisGrid; i++)
                            if (IsExteriorGridNodeNearRv(grid.storages[i])) nearThisGrid = true;
                    }
                    if (!nearThisGrid && grid.consumers != null)
                    {
                        for (int i = 0; i < grid.consumers.Count && !nearThisGrid; i++)
                            if (IsExteriorGridNodeNearRv(grid.consumers[i])) nearThisGrid = true;
                    }
                    if (!nearThisGrid) continue;

                    bool gridHasPower = false;
                    if (grid.generators != null)
                    {
                        for (int i = 0; i < grid.generators.Count; i++)
                        {
                            var gen = grid.generators[i];
                            if (gen == null || !gen.craftFinishFlag || gen.powerSwitchOff) continue;
                            if (gen.solarGenerationWatt > 5f || gen.reserveWattage > 5f ||
                                gen.isFurnaceBurning || gen.gridSupplyFactor >= 0.5f)
                            {
                                gridHasPower = true;
                                break;
                            }
                        }
                    }
                    if (!gridHasPower && grid.storages != null)
                    {
                        for (int i = 0; i < grid.storages.Count; i++)
                        {
                            var st = grid.storages[i];
                            if (st == null || !st.craftFinishFlag || st.powerSwitchOff) continue;
                            if (st.reserveWattage > 1f || st.storageDischargeWatt > 0.1f || st.gridSupplyFactor >= 0.5f)
                            {
                                gridHasPower = true;
                                break;
                            }
                        }
                    }
                    if (!gridHasPower && grid.consumers != null)
                    {
                        for (int i = 0; i < grid.consumers.Count; i++)
                        {
                            var con = grid.consumers[i];
                            if (con == null || !con.craftFinishFlag || con.powerSwitchOff) continue;
                            if (rv.CabinCtrl != null && con.terrainObjectTemp != null &&
                                rv.CabinCtrl.IsWorldPointInsideCabinOrRoof((Vector2)con.terrainObjectTemp.transform.position))
                                continue;
                            if (con.gridSupplyFactor >= 0.8f && con.powerInputSufficientFloat >= 0.8f)
                            {
                                gridHasPower = true;
                                break;
                            }
                        }
                    }

                    if (gridHasPower)
                    {
                        hasLiveGrid = true;
                        return rv.Kind == RvKind.HeavyExpandable ? 1200f : 750f;
                    }
                }
            }
            catch { }
            return 0f;
        }

        [HideFromIl2Cpp]
        internal static void ScanAndAttachLiveRvs()
        {
            try
            {
                var list = BasicVehicle.s_liveVehicles;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var v = list[i];
                        if (v == null || RvVehicleAttachment.TryGet(v, out _)) continue;
                        if (TryDetectRvVehicleData(v.vehicleData, out string uid, out RvKind kind))
                        {
                            EnsureRvAttached(v, uid, kind, wreckedDefault: false);
                        }
                    }
                }

                if (_netRvIdentityByNetId.Count > 0 && ZedZone.Net.NetworkManager.isOnline && !ZedZone.Net.NetworkManager.isHost)
                {
                    _netVidKeyScratch.Clear();
                    foreach (var kv in _netRvIdentityByNetId)
                        _netVidKeyScratch.Add(kv.Key);
                    for (int i = 0; i < _netVidKeyScratch.Count; i++)
                        TryAttachClientReplicaByNetId(_netVidKeyScratch[i]);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void OnHostVehicleSpawnSent(int netId, BasicVehicle vehicle)
        {
            try
            {
                if (netId <= 0 || vehicle == null) return;
                if (!ZedZone.Net.NetworkManager.isOnline || !ZedZone.Net.NetworkManager.isHost) return;

                string uid = "";
                RvKind kind = RvKind.LightCamper;
                RvVehicleAttachment.TryGet(vehicle, out var rv);
                if (rv != null)
                {
                    uid = rv.RvUid;
                    kind = rv.Kind;
                }
                else if (!TryDetectRvVehicleData(vehicle.vehicleData, out uid, out kind))
                {
                    return;
                }

                bool sent = HostBroadcastSingleRvIdentity(netId, uid, kind, rv, force: false, targetPeer: null);
                if (sent && rv != null)
                {
                    rv.CabinCtrl?.BroadcastCabinState(GameController.instance?.playerCharacter, targetPeer: null, isExplicitMutation: false);
                    Rv3DFurnitureManager.HostSendFullSnapshotForRv(rv, targetPeer: null);
                    RvPaintNetSync.HostBroadcastMetaForRv(rv, force: false);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void HostBroadcastAllRvIdentities(LiteNetLib.NetPeer targetPeer = null)
        {
            try
            {
                if (!ZedZone.Net.NetworkManager.isOnline || !ZedZone.Net.NetworkManager.isHost) return;
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs == null) return;

                RvVehicleAttachment.PruneAndCollect(_vidScratchRvs);
                var player = GameController.instance?.playerCharacter;
                for (int i = 0; i < _vidScratchRvs.Count; i++)
                {
                    var rv = _vidScratchRvs[i];
                    if (rv == null || rv.Vehicle == null) continue;
                    if (nvs.HostTryGetNetId(rv.Vehicle, out int netId) && netId > 0)
                    {
                        HostBroadcastSingleRvIdentity(netId, rv.RvUid, rv.Kind, rv, force: true, targetPeer: targetPeer);
                    }
                    rv.CabinCtrl?.BroadcastCabinState(player, targetPeer: targetPeer, isExplicitMutation: false);
                    Rv3DFurnitureManager.HostSendFullSnapshotForRv(rv, targetPeer: targetPeer);
                    RvPaintNetSync.HostBroadcastMetaForRv(rv, force: false);
                }
                if (targetPeer != null)
                {
                    RvRespawnAnchorSystem.HostSendBindingToPeer(targetPeer);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static bool HostBroadcastSingleRvIdentity(int netId, string uid, RvKind kind, RvVehicleAttachment rv, bool force, LiteNetLib.NetPeer targetPeer)
        {
            if (netId <= 0 || string.IsNullOrEmpty(uid)) return false;
            float now = Time.unscaledTime;
            if (!force && _hostLastVidSendAt.TryGetValue(netId, out float lastAt) && now - lastAt < 1.0f)
                return false;
            _hostLastVidSendAt[netId] = now;

            bool doorOpen = rv?.Record != null && rv.Record.DoorOpen;
            bool slideOut = rv?.Record != null && rv.Record.SlideOutExpanded;
            string paintId = rv != null ? rv.GetCurrentPaintId() : "default";
            if (string.IsNullOrEmpty(paintId)) paintId = "default";
            paintId = paintId.Replace('|', '_').Replace('\n', '_').Replace('\r', '_');

            string payload = $"{NET_VID_PREFIX}MAP|{netId}|{uid}|{(int)kind}|{(doorOpen ? 1 : 0)}|{(slideOut ? 1 : 0)}|{paintId}";
            if (targetPeer != null)
                ZedRvDirectNet.SendTextToPeer(payload, targetPeer);
            else
                ZedRvDirectNet.SendText(payload);
            return true;
        }

        [HideFromIl2Cpp]
        internal static void TickMultiplayerRvIdentitySync()
        {
            bool online = false;
            bool isClient = false;
            try
            {
                online = ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null;
                isClient = online && ZedZone.Net.NetworkManager.isClient && !ZedZone.Net.NetworkManager.isHost;
            }
            catch { online = false; isClient = false; }

            if (!online)
            {
                if (_vidWasOnline)
                {
                    Rv3DFurnitureManager.ResetClientSyncState();
                    Rv3DCabinController.ResetNetSyncState();
                    RvRespawnAnchorSystem.ResetClientState();
                }
                _vidWasOnline = false;
                _vidClientReqAt = -1f;
                _vidClientReqAttempts = 0;
                _pendingNetAsmActive = false;
                _pendingNetAsmReqKey = "";
                _pendingNetAsmExpiresAt = -1f;
                _pendingNetAsmIngs.Clear();
                return;
            }

            if (!_vidWasOnline)
            {
                _vidWasOnline = true;
                _vidClientReqAttempts = 0;
                _vidClientReqAt = isClient ? Time.unscaledTime + 1.2f : -1f;
            }

            if (isClient)
            {
                RvRespawnAnchorSystem.TickClientSyncIfNeeded();
            }

            if (isClient && _vidClientReqAttempts < 3 && _vidClientReqAt > 0f && Time.unscaledTime >= _vidClientReqAt)
            {
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs != null && ZedRvDirectNet.IsWorldMessagesReady())
                {
                    _vidClientReqAttempts++;
                    _vidClientReqAt = _vidClientReqAttempts == 1
                        ? Time.unscaledTime + 3.3f
                        : (_vidClientReqAttempts == 2 ? Time.unscaledTime + 5.5f : -1f);
                    ZedRvDirectNet.SendText($"{NET_VID_PREFIX}REQ");
                }
            }

            if (isClient && _pendingNetAsmActive && Time.unscaledTime >= _pendingNetAsmExpiresAt)
            {
                _pendingNetAsmActive = false;
                _pendingNetAsmReqKey = "";
                _pendingNetAsmExpiresAt = -1f;
                _pendingNetAsmIngs.Clear();
                ShowToast(RvL10n.L(
                    "向房主请求总装重型房车超时，本次未扣除任何材料。请确认房主在附近、周围有开阔户外平地，且双方均已安装 v2.1.0+ 后重试。",
                    "向房主請求總裝重型房車逾時，本次未扣除任何材料。請確認房主在附近、周圍有開闊戶外平地，且雙方均已安裝 v2.1.0+ 後重試。",
                    "Host assembly request timed out — NO materials were consumed. Ensure host is nearby with clear outdoor ground and updated to v2.1.0+."), true);
            }
        }

        [HideFromIl2Cpp]
        private static bool RememberAsmKey(string key)
        {
            if (string.IsNullOrEmpty(key) || !_asmHandledKeys.Add(key)) return false;
            _asmHandledQueue.Enqueue(key);
            while (_asmHandledQueue.Count > 128)
            {
                string old = _asmHandledQueue.Dequeue();
                _asmHandledKeys.Remove(old);
            }
            return true;
        }

        [HideFromIl2Cpp]
        private static void DestroyAbortedVehicle(RvVehicleAttachment rv, ChunkData chunkData)
        {
            if (rv == null || rv.Vehicle == null) return;
            try
            {
                var vd = rv.Vehicle.vehicleData;
                if (vd != null && chunkData != null && chunkData.vehicleDataList != null)
                {
                    chunkData.vehicleDataList.Remove(vd);
                }
                UnityEngine.Object.Destroy(rv.Vehicle.gameObject);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static bool TryPickAssemblySpawnPosition(
            Vector2 padPos,
            Vector2 playerPos,
            out Vector2 spawnPos,
            out ChunkData targetChunk,
            out string failReason)
        {
            spawnPos = Vector2.zero;
            targetChunk = null;
            failReason = "";

            var mc = MapController.instance;
            if (mc == null)
            {
                failReason = RvL10n.L(
                    "地图控制器未就绪，本次未扣除任何材料。",
                    "地圖控制器未就緒，本次未扣除任何材料。",
                    "MapController is not ready — no materials were consumed.");
                return false;
            }

            float bestDistSq = float.MaxValue;
            Vector2 bestPos = Vector2.zero;
            ChunkData bestChunk = null;
            bool foundLoadedChunk = false;

            // 优先测试拼装台四向贴近空地，随后围绕拼装台由近及远多圈扫描
            Vector2[] nearPad =
            {
                padPos + new Vector2(0f, -3.8f),
                padPos + new Vector2(0f, +3.8f),
                padPos + new Vector2(+5.5f, 0f),
                padPos + new Vector2(-5.5f, 0f),
            };
            for (int i = 0; i < nearPad.Length; i++)
            {
                Vector2 cand = nearPad[i];
                Vector2Int coord = mc.GetChunkCoordinateByPosition(cand);
                BasicChunk bc = mc.GetChunkByCoordinate(coord);
                ChunkData cd = bc != null ? bc.chunkData : null;
                if (cd == null && mc.chunkDataCache != null) mc.chunkDataCache.TryGetValue(coord, out cd);
                if (bc == null || cd == null) continue;
                foundLoadedChunk = true;
                if (!IsFootprintOutdoorAndDry(mc, cand, 3.3f, 1.9f)) continue;
                if (HasRvSpawnObstacle(cand, new Vector2(6.8f, 3.8f), null)) continue;
                float dSq = (cand - padPos).sqrMagnitude;
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPos = cand;
                    bestChunk = cd;
                }
            }

            if (bestChunk == null)
            {
                float[] padRadii = { 4.5f, 6.5f, 9.0f, 12.0f, 15.5f, 19.5f };
                for (int rIdx = 0; rIdx < padRadii.Length; rIdx++)
                {
                    float r = padRadii[rIdx];
                    for (int a = 0; a < 12; a++)
                    {
                        float rad = a * (Mathf.PI * 2f / 12f);
                        Vector2 cand = padPos + new Vector2(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r);
                        Vector2Int coord = mc.GetChunkCoordinateByPosition(cand);
                        BasicChunk bc = mc.GetChunkByCoordinate(coord);
                        ChunkData cd = bc != null ? bc.chunkData : null;
                        if (cd == null && mc.chunkDataCache != null) mc.chunkDataCache.TryGetValue(coord, out cd);
                        if (bc == null || cd == null) continue;
                        foundLoadedChunk = true;
                        if (!IsFootprintOutdoorAndDry(mc, cand, 3.3f, 1.9f)) continue;
                        if (HasRvSpawnObstacle(cand, new Vector2(6.8f, 3.8f), null)) continue;
                        float dSq = (cand - padPos).sqrMagnitude;
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestChunk = cd;
                        }
                    }
                    if (bestChunk != null) break;
                }
            }

            if (bestChunk == null && (playerPos - padPos).sqrMagnitude > 1.0f)
            {
                float[] pRadii = { 5.0f, 7.5f, 10.5f, 14.0f };
                for (int rIdx = 0; rIdx < pRadii.Length; rIdx++)
                {
                    float r = pRadii[rIdx];
                    for (int a = 0; a < 12; a++)
                    {
                        float rad = a * (Mathf.PI * 2f / 12f);
                        Vector2 cand = playerPos + new Vector2(Mathf.Cos(rad) * r, Mathf.Sin(rad) * r);
                        Vector2Int coord = mc.GetChunkCoordinateByPosition(cand);
                        BasicChunk bc = mc.GetChunkByCoordinate(coord);
                        ChunkData cd = bc != null ? bc.chunkData : null;
                        if (cd == null && mc.chunkDataCache != null) mc.chunkDataCache.TryGetValue(coord, out cd);
                        if (bc == null || cd == null) continue;
                        foundLoadedChunk = true;
                        if (!IsFootprintOutdoorAndDry(mc, cand, 3.3f, 1.9f)) continue;
                        if (HasRvSpawnObstacle(cand, new Vector2(6.8f, 3.8f), null)) continue;
                        float dSq = (cand - padPos).sqrMagnitude;
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            bestPos = cand;
                            bestChunk = cd;
                        }
                    }
                    if (bestChunk != null) break;
                }
            }

            if (bestChunk != null)
            {
                spawnPos = bestPos;
                targetChunk = bestChunk;
                return true;
            }

            failReason = foundLoadedChunk
                ? RvL10n.L(
                    "总装台周围 19m 内未找到足够的露天平地（请将总装台摆放在户外开阔地面，避开建筑室内、水面与树木/杂物遮挡）。本次未扣除任何材料！",
                    "總裝台周圍 19m 內未找到足夠的露天平地（請將總裝台擺放在戶外開闊地面，避開建築室內、水面與樹木/雜物遮擋）。本次未扣除任何材料！",
                    "No clear outdoor flat ground within 19m of the Assembly Pad (avoid indoors, water & obstacles). NO materials were consumed!")
                : RvL10n.L(
                    "总装台所在区域地块尚未加载（请让玩家靠近地表并稍候片刻）。本次未扣除任何材料！",
                    "總裝台所在區域地塊尚未載入（請讓玩家靠近地表並稍候片刻）。本次未扣除任何材料！",
                    "Target terrain chunks are not loaded yet. NO materials were consumed!");
            return false;
        }

        [HideFromIl2Cpp]
        internal static bool TryAssembleHeavyRvLocally(
            TerrainObject pad,
            HumanCharacterController player,
            List<RvResolvedIngredient> ings,
            out string errMsg)
        {
            errMsg = "";
            if (pad == null || player == null || player.characterData == null || ings == null)
            {
                errMsg = RvL10n.L("总装台或角色状态异常，未扣除任何材料。", "總裝台或角色狀態異常，未扣除任何材料。", "Invalid pad/player state — no materials consumed.");
                return false;
            }

            if (ZedZone.Net.NetZLayers.LocalZLevel() != 0)
            {
                errMsg = RvL10n.L(
                    "重型房车只能在主地表（地面层 z=0）总装下线，请勿在室内高层或地下室组装！本次未扣除任何材料。",
                    "重型房車只能在主地表（地面層 z=0）總裝下線，請勿在室內高層或地下室組裝！本次未扣除任何材料。",
                    "Heavy RVs can only be assembled on ground level (z=0 outdoors). NO materials were consumed!");
                return false;
            }

            var cd = player.characterData;
            var freshCounts = RvCatalogAndAssets.CountPlayerMaterials(cd, null);
            if (!RvCatalogAndAssets.HasAllIngredients(ings, freshCounts))
            {
                errMsg = RvL10n.L("总装材料不足，请先备齐红字材料！（未扣除任何物品）", "總裝材料不足，請先備齊紅字材料！（未扣除任何物品）", "Insufficient materials! No items were consumed.");
                return false;
            }

            Vector2 padPos = pad.transform.position;
            Vector2 pPos = player.transform.position;
            if (!TryPickAssemblySpawnPosition(padPos, pPos, out Vector2 spawnPos, out ChunkData targetChunk, out errMsg))
                return false;

            // 必须“先生成实车、再扣材料”；如果出车失败则一分不扣
            var rv = SpawnRv(RvKind.HeavyExpandable, spawnPos, wreckedDefault: false, explicitChunk: targetChunk, explicitZLevel: (sbyte)0);
            if (rv == null || rv.Vehicle == null)
            {
                errMsg = RvL10n.L(
                    "重型房车生成未能完成（区块或地形实体受限），本次未扣除任何材料，请移步户外空旷平地重试。",
                    "重型房車生成未能完成（區塊或地形實體受限），本次未扣除任何材料，請移步戶外空曠平地重試。",
                    "Failed to spawn Heavy RV (terrain/chunk restricted). NO materials were consumed — try clear flat ground.");
                return false;
            }

            if (!RvCatalogAndAssets.ConsumeIngredients(cd, null, ings))
            {
                DestroyAbortedVehicle(rv, targetChunk);
                errMsg = RvL10n.L("扣除总装材料时数量发生变动，已自动撤回未完成的车辆（未扣料）。", "扣除總裝材料時數量發生變動，已自動撤回未完成的車輛（未扣料）。", "Material counts changed during consumption — spawn rolled back cleanly.");
                return false;
            }

            try
            {
                if (ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.isHost)
                    HostBroadcastAllRvIdentities();
            }
            catch { }
            return true;
        }

        [HideFromIl2Cpp]
        internal static bool RequestClientHeavyRvAssembly(
            TerrainObject pad,
            HumanCharacterController player,
            List<RvResolvedIngredient> ings,
            out string errMsg)
        {
            errMsg = "";
            if (pad == null || player == null || player.characterData == null || ings == null)
            {
                errMsg = RvL10n.L("总装台或角色状态异常，未扣除任何材料。", "總裝台或角色狀態異常，未扣除任何材料。", "Invalid state — no materials consumed.");
                return false;
            }
            if (ZedZone.Net.NetZLayers.LocalZLevel() != 0)
            {
                errMsg = RvL10n.L(
                    "重型房车只能在主地表（地面层 z=0）总装下线，请移步户外地面层！本次未扣除任何材料。",
                    "重型房車只能在主地表（地面層 z=0）總裝下線，請移步戶外地面層！本次未扣除任何材料。",
                    "Heavy RVs can only be assembled on ground level (z=0). NO materials were consumed!");
                return false;
            }
            if (IsClientAssemblyPending)
            {
                errMsg = RvL10n.L("上一笔总装请求仍在等待房主确认，请稍候（尚未扣料）。", "上一筆總裝請求仍在等待房主確認，請稍候（尚未扣料）。", "Waiting for host response on previous request.");
                return false;
            }
            if (!ZedRvDirectNet.IsWorldMessagesReady())
            {
                errMsg = RvL10n.L("联机通道尚未就绪，请稍后再试（未扣料）。", "連線通道尚未就緒，請稍後再試（未扣料）。", "Network channel not ready (no materials consumed).");
                return false;
            }
            var freshCounts = RvCatalogAndAssets.CountPlayerMaterials(player.characterData, null);
            if (!RvCatalogAndAssets.HasAllIngredients(ings, freshCounts))
            {
                errMsg = RvL10n.L("总装材料不足，请先备齐红字材料！", "總裝材料不足，請先備齊紅字材料！", "Insufficient materials!");
                return false;
            }

            int localPid = 0;
            try { localPid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0; } catch { localPid = 0; }
            string reqKey = string.Format(CultureInfo.InvariantCulture, "{0}_{1}", localPid, _asmSeqCounter++);

            _pendingNetAsmActive = true;
            _pendingNetAsmReqKey = reqKey;
            _pendingNetAsmExpiresAt = Time.unscaledTime + 6.5f;
            _pendingNetAsmIngs.Clear();
            for (int i = 0; i < ings.Count; i++) _pendingNetAsmIngs.Add(ings[i]);

            Vector2 padPos = pad.transform.position;
            Vector2 pPos = player.transform.position;
            string msg = string.Format(CultureInfo.InvariantCulture,
                "{0}ASMREQ|{1}|{2}|{3:F2}|{4:F2}|{5:F2}|{6:F2}",
                NET_VID_PREFIX, reqKey, localPid, padPos.x, padPos.y, pPos.x, pPos.y);
            try
            {
                if (ZedRvDirectNet.SendText(msg)) return true;
            }
            catch { }
            _pendingNetAsmActive = false;
            _pendingNetAsmReqKey = "";
            _pendingNetAsmExpiresAt = -1f;
            _pendingNetAsmIngs.Clear();
            errMsg = RvL10n.L("发送联机总装请求失败，本次未扣除任何材料。", "發送連線總裝請求失敗，本次未扣除任何材料。", "Failed to send assembly request (no materials consumed).");
            return false;
        }

        [HideFromIl2Cpp]
        internal static void HandleNetVidMessage(string rawText, bool isOnHost)
        {
            try
            {
                if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(NET_VID_PREFIX, StringComparison.Ordinal)) return;
                string body = rawText.Substring(NET_VID_PREFIX.Length);
                if (body.StartsWith("REQ", StringComparison.Ordinal))
                {
                    if (isOnHost || ZedZone.Net.NetworkManager.isHost)
                        HostBroadcastAllRvIdentities(ZedRvDirectNet.CurrentRxPeer);
                    return;
                }

                if (body.StartsWith("ASMREQ|", StringComparison.Ordinal))
                {
                    if (!isOnHost && !ZedZone.Net.NetworkManager.isHost) return;
                    string[] ap = body.Split('|');
                    if (ap.Length < 7) return;
                    string reqKey = ap[1];
                    if (!RememberAsmKey("REQ|" + reqKey)) return;
                    if (!int.TryParse(ap[2], out int senderPid)) return;
                    float.TryParse(ap[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float padX);
                    float.TryParse(ap[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float padY);
                    float.TryParse(ap[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float pX);
                    float.TryParse(ap[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float pY);

                    Vector2 padPos = new Vector2(padX, padY);
                    Vector2 pPos = new Vector2(pX, pY);
                    if (TryPickAssemblySpawnPosition(padPos, pPos, out Vector2 spawnPos, out ChunkData targetChunk, out string failReason))
                    {
                        var rv = SpawnRv(RvKind.HeavyExpandable, spawnPos, wreckedDefault: false, explicitChunk: targetChunk, placeRemoteInTrunkOnly: true, explicitZLevel: (sbyte)0);
                        if (rv != null && rv.Vehicle != null)
                        {
                            HostBroadcastAllRvIdentities();
                            ZedRvDirectNet.SendText($"{NET_VID_PREFIX}ASMOK|{reqKey}|{senderPid}|{rv.Uid}");
                            return;
                        }
                        failReason = RvL10n.L(
                            "房主侧车辆生成受限，本次未扣除任何材料。",
                            "房主側車輛生成受限，本次未扣除任何材料。",
                            "Host failed to spawn Heavy RV — no materials consumed.");
                    }
                    string b64Fail = Convert.ToBase64String(Encoding.UTF8.GetBytes(failReason ?? ""));
                    ZedRvDirectNet.SendText($"{NET_VID_PREFIX}ASMFAIL|{reqKey}|{senderPid}|{b64Fail}");
                    return;
                }

                if (body.StartsWith("ASMOK|", StringComparison.Ordinal))
                {
                    if (ZedZone.Net.NetworkManager.isHost) return;
                    string[] ap = body.Split('|');
                    if (ap.Length < 4) return;
                    string reqKey = ap[1];
                    if (!int.TryParse(ap[2], out int targetPid)) return;
                    string rvUid = ap[3];
                    int localPid = 0;
                    try { localPid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0; } catch { localPid = 0; }
                    if (!_pendingNetAsmActive || targetPid != localPid || !string.Equals(reqKey, _pendingNetAsmReqKey, StringComparison.Ordinal))
                        return;

                    _pendingNetAsmActive = false;
                    _pendingNetAsmReqKey = "";
                    _pendingNetAsmExpiresAt = -1f;

                    var player = GameController.instance?.playerCharacter;
                    var cd = player?.characterData;
                    if (cd != null && _pendingNetAsmIngs.Count > 0)
                    {
                        RvCatalogAndAssets.ConsumeIngredients(cd, null, _pendingNetAsmIngs);
                    }
                    _pendingNetAsmIngs.Clear();

                    if (player != null && !RvCatalogAndAssets.PlayerHasRemoteItem(player))
                    {
                        var liveRv = FindLiveRvByUid(rvUid);
                        RvCatalogAndAssets.TryGiveRemoteToPlayerOrTrunk(player, liveRv?.Vehicle, out _);
                    }
                    RvHudAndUpgradeUI.CloseAllModals();
                    string gKey = GetDeployPackKeyDisplayName();
                    ShowToast(RvL10n.L(
                        $"【重工领航者】已由房主在地表总装下线！材料已确认扣除，遥控器已备好，停稳按 [{gKey}] 伸出拓展舱！",
                        $"【重工領航者】已由房主在地表總裝下線！材料已確認扣除，遙控器已備好，停穩按 [{gKey}] 伸出拓展艙！",
                        $"[Heavy Navigator] assembled by host! Materials consumed — press [{gKey}] to deploy slide-outs!"), true);
                    return;
                }

                if (body.StartsWith("ASMFAIL|", StringComparison.Ordinal))
                {
                    if (ZedZone.Net.NetworkManager.isHost) return;
                    string[] ap = body.Split('|');
                    if (ap.Length < 4) return;
                    string reqKey = ap[1];
                    if (!int.TryParse(ap[2], out int targetPid)) return;
                    int localPid = 0;
                    try { localPid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0; } catch { localPid = 0; }
                    if (!_pendingNetAsmActive || targetPid != localPid || !string.Equals(reqKey, _pendingNetAsmReqKey, StringComparison.Ordinal))
                        return;

                    _pendingNetAsmActive = false;
                    _pendingNetAsmReqKey = "";
                    _pendingNetAsmExpiresAt = -1f;
                    _pendingNetAsmIngs.Clear();

                    string msg = "";
                    try { msg = Encoding.UTF8.GetString(Convert.FromBase64String(ap[3])); } catch { msg = ""; }
                    if (string.IsNullOrEmpty(msg))
                        msg = RvL10n.L("总装位置异常，未扣除任何材料！", "總裝位置異常，未扣除任何材料！", "Assembly location invalid — no materials consumed!");
                    ShowToast(msg, true);
                    return;
                }

                if (!body.StartsWith("MAP|", StringComparison.Ordinal)) return;
                if (ZedZone.Net.NetworkManager.isHost) return;

                string[] parts = body.Split('|');
                if (parts.Length < 4) return;
                if (!int.TryParse(parts[1], out int netId) || netId <= 0) return;
                string uid = parts[2];
                if (string.IsNullOrEmpty(uid)) return;
                if (!int.TryParse(parts[3], out int kindInt)) return;
                RvKind kind = kindInt == (int)RvKind.HeavyExpandable ? RvKind.HeavyExpandable : RvKind.LightCamper;
                bool doorOpen = parts.Length >= 5 && parts[4] == "1";
                bool slideOut = parts.Length >= 6 && parts[5] == "1";
                string paintId = parts.Length >= 7 ? parts[6] : "default";

                _netRvIdentityByNetId[netId] = new NetRvIdentity
                {
                    NetId = netId,
                    Uid = uid,
                    Kind = kind,
                    DoorOpen = doorOpen,
                    SlideOut = slideOut,
                    PaintId = paintId,
                };
                TryAttachClientReplicaByNetId(netId, fromFreshMapPacket: true);
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void UpdateClientIdentityDoorSlideCache(string rvUid, bool doorOpen, bool slideOut)
        {
            if (string.IsNullOrEmpty(rvUid)) return;
            foreach (var kv in _netRvIdentityByNetId)
            {
                if (kv.Value != null && string.Equals(kv.Value.Uid, rvUid, StringComparison.Ordinal))
                {
                    kv.Value.DoorOpen = doorOpen;
                    kv.Value.SlideOut = slideOut;
                }
            }
        }

        [HideFromIl2Cpp]
        internal static void OnClientVehicleReplicaSpawned(int netId)
        {
            if (netId <= 0) return;
            if (_netRvIdentityByNetId.ContainsKey(netId))
            {
                TryAttachClientReplicaByNetId(netId, fromFreshMapPacket: false);
                return;
            }
            if (ZedRvDirectNet.IsOnline() && !ZedZone.Net.NetworkManager.isHost &&
                Time.unscaledTime >= _vidClientReqAt - 1.5f)
            {
                _vidClientReqAt = Time.unscaledTime + 3.0f;
                try { ZedRvDirectNet.SendText($"{NET_VID_PREFIX}REQ"); } catch { }
            }
        }

        [HideFromIl2Cpp]
        private static void TryAttachClientReplicaByNetId(int netId, bool fromFreshMapPacket = false)
        {
            if (netId <= 0 || !_netRvIdentityByNetId.TryGetValue(netId, out var info) || info == null) return;
            var nvs = ZedZone.Net.NetVehicleSync.instance;
            if (nvs == null) return;
            if (!nvs.ClientTryGetVehicleByNetId(netId, out BasicVehicle bv) || bv == null) return;

            if (bv.vehicleData?.inventoryData != null && string.IsNullOrEmpty(bv.vehicleData.inventoryData.inventoryId))
            {
                bv.vehicleData.inventoryData.inventoryId = RvStatePersistence.MakeInventoryId(info.Uid, info.Kind);
            }

            if (RvVehicleAttachment.TryGet(bv, out var existing))
            {
                // 关键防抽搐：0.40s 定时巡检严禁拿旧 MAP 快照反复覆写已绑定房车的车门与拓展舱状态！
                if (fromFreshMapPacket && !Rv3DCabinController.HasAppliedHigherOrEqualAuthoritativeState(info.Uid))
                {
                    existing.ApplySyncedNetState(info.DoorOpen, info.SlideOut, info.PaintId);
                }
                RvPaintNetSync.OnClientRvAttached(existing);
                Rv3DFurnitureManager.OnClientRvAttached(existing);
                return;
            }

            var att = EnsureRvAttached(bv, info.Uid, info.Kind, wreckedDefault: false);
            if (att != null)
            {
                bool doorApply = info.DoorOpen;
                bool slideApply = info.SlideOut;
                if (Rv3DCabinController.HasAppliedHigherOrEqualAuthoritativeState(info.Uid) && att.Record != null)
                {
                    doorApply = att.Record.DoorOpen;
                    slideApply = att.Record.SlideOutExpanded;
                }
                att.ApplySyncedNetState(doorApply, slideApply, info.PaintId);
                RvPaintNetSync.OnClientRvAttached(att);
                Rv3DFurnitureManager.OnClientRvAttached(att);
            }
        }

        [HideFromIl2Cpp]
        internal static void SuppressGrassFrontOverlapForActiveRvs(TerrainGrassController tgc)
        {
            try
            {
                if (tgc == null || tgc.frontActiveCells == null || tgc.frontActiveCells.Count == 0) return;

                RvVehicleAttachment.PruneAndCollect(_grassScratchRvs);
                if (_grassScratchRvs.Count == 0) return;

                bool anyActive = false;
                for (int r = 0; r < _grassScratchRvs.Count; r++)
                {
                    var rv = _grassScratchRvs[r];
                    if (rv == null || rv.Vehicle == null || !rv.Vehicle.isInScreen) continue;
                    if (rv.Vehicle.layerHiddenFlag || rv.Vehicle.isLayerHidden) continue;
                    if (rv.Vehicle.vehicleData != null && rv.Vehicle.vehicleData.zLevel != 0) continue;
                    anyActive = true;
                    break;
                }
                if (!anyActive) return;

                int cellSize = TerrainGrassCell.cellSize > 0 ? TerrainGrassCell.cellSize : 12;
                var cells = tgc.frontActiveCells;
                for (int c = 0; c < cells.Count; c++)
                {
                    var cell = cells[c];
                    if (cell?.frontRenderer == null || !cell.frontRenderer.enabled) continue;
                    float ox = cell.originCoordinate.x;
                    float oy = cell.originCoordinate.y;
                    float oxMax = ox + cellSize;
                    float oyMax = oy + cellSize;

                    for (int r = 0; r < _grassScratchRvs.Count; r++)
                    {
                        var rv = _grassScratchRvs[r];
                        if (rv == null || rv.Vehicle == null || !rv.Vehicle.isInScreen) continue;
                        if (rv.Vehicle.layerHiddenFlag || rv.Vehicle.isLayerHidden) continue;
                        if (rv.Vehicle.vehicleData != null && rv.Vehicle.vehicleData.zLevel != 0) continue;

                        Vector3 vp = rv.Vehicle.transform.position;
                        float pad = rv.Kind == RvKind.HeavyExpandable
                            ? ((rv.CabinCtrl != null && rv.CabinCtrl.SlideOutProgress > 0.1f) ? 8.5f : 7.0f)
                            : 5.0f;

                        if (!(oxMax < vp.x - pad || ox > vp.x + pad || oyMax < vp.y - pad || oy > vp.y + pad))
                        {
                            cell.frontRenderer.enabled = false;
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static bool IsVehicleDataInList(Il2CppSystem.Collections.Generic.List<VehicleData> list, VehicleData vd)
        {
            if (list == null || vd == null) return false;
            if (list.Contains(vd)) return true;
            string id = vd.inventoryData != null ? vd.inventoryData.inventoryId : null;
            if (string.IsNullOrEmpty(id)) return false;
            for (int i = 0; i < list.Count; i++)
            {
                var item = list[i];
                if (item?.inventoryData != null && string.Equals(item.inventoryData.inventoryId, id, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static void EnsureAllLiveRvsPersistedInGameData()
        {
            try
            {
                var gc = GameController.instance;
                var gd = gc != null ? (gc.gameData ?? gc._gameData) : null;
                if (gd == null) return;
                var mc = MapController.instance;
                var cdm = ChunkDataManager.instance;

                int maxPlayerVehs = 5;
                try
                {
                    int vMax = BasicVehicle.maxPlayersVehicleCount;
                    if (vMax > 0) maxPlayerVehs = vMax;
                }
                catch { }

                RvVehicleAttachment.PruneAndCollect(_scratchRvs);
                for (int i = 0; i < _scratchRvs.Count; i++)
                {
                    var rv = _scratchRvs[i];
                    var bv = rv != null ? rv.Vehicle : null;
                    var vd = bv != null ? bv.vehicleData : null;
                    if (rv == null || bv == null || vd == null) continue;

                    // Sync up-to-date coordinates, orientation and 3D cabin furniture inventories before vanilla writes save
                    rv.FurnitureMgr?.FlushAllRuntimeInventoriesToRecord();
                    rv.FlushArcFurnaceToRecord();
                    Vector3 p = bv.transform.position;
                    vd.coordinateX = p.x;
                    vd.coordinateY = p.y;
                    vd.eularAngleZ = bv.transform.eulerAngles.z;

                    bool inPlayerList = IsVehicleDataInList(gd.playersVehicles, vd);
                    if (!inPlayerList && vd.isPlayersVehicle &&
                        gd.playersVehicles != null && gd.playersVehicles.Count < maxPlayerVehs)
                    {
                        vd.isPlayersVehicle = false;
                        try { bv.SetPlayersVehicle(true); } catch { }
                        inPlayerList = IsVehicleDataInList(gd.playersVehicles, vd);
                    }

                    if (inPlayerList)
                    {
                        vd.isPlayersVehicle = true;
                    }
                    else
                    {
                        vd.isPlayersVehicle = false;
                        ChunkData chunkData = null;
                        if (mc != null)
                        {
                            Vector2Int coord = mc.GetChunkCoordinateByPosition(new Vector2(vd.coordinateX, vd.coordinateY));
                            var bc = mc.GetChunkByCoordinate(coord);
                            if (bc != null) chunkData = bc.chunkData;
                            if (chunkData == null && mc.chunkDataCache != null)
                                mc.chunkDataCache.TryGetValue(coord, out chunkData);
                            if (chunkData == null && cdm != null)
                                try { chunkData = cdm.LoadChunkDataFromCache(coord); } catch { }
                        }
                        if (chunkData == null && bv.currentChunk != null) chunkData = bv.currentChunk.chunkData;
                        if (chunkData == null) chunkData = bv.layerChunkData;

                        if (chunkData != null && chunkData.vehicleDataList != null)
                        {
                            if (!IsVehicleDataInList(chunkData.vehicleDataList, vd))
                                chunkData.vehicleDataList.Add(vd);
                            chunkData.pendingSaveFlag = true;
                        }
                    }
                }
                ConfirmStarterRvWorldSavedOnDisk(gd, mc);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("存盘前房车持久化校验异常: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static bool TryDetectRvVehicleData(VehicleData vd, out string uid, out RvKind kind)
        {
            uid = "";
            kind = RvKind.LightCamper;
            if (vd == null || vd.inventoryData == null) return false;
            return RvStatePersistence.TryParseInventoryId(vd.inventoryData.inventoryId, out uid, out kind);
        }

        [HideFromIl2Cpp]
        internal static RvVehicleAttachment EnsureRvAttached(BasicVehicle vehicle, string uid, RvKind kind, bool wreckedDefault = false)
        {
            if (vehicle == null) return null;
            if (!vehicle.initExecutedFlag)
            {
                try { vehicle.Init(); } catch { }
            }
            if (RvVehicleAttachment.TryGet(vehicle, out var existing)) return existing;

            var att = vehicle.gameObject.GetComponent<RvVehicleAttachment>();
            if (att == null) att = vehicle.gameObject.AddComponent<RvVehicleAttachment>();
            att.BindVehicle(vehicle, uid, kind, wreckedDefault);
            return att;
        }

        [HideFromIl2Cpp]
        internal static bool TryGetRvFromInteractObject(Il2CppSystem.Object obj, out RvVehicleAttachment rv)
        {
            rv = null;
            if (obj == null) return false;
            BasicVehicle veh = obj.TryCast<BasicVehicle>();
            if (veh == null)
            {
                var go = obj.TryCast<GameObject>();
                if (go != null)
                {
                    veh = go.GetComponentInParent<BasicVehicle>();
                    if (veh == null) { try { veh = BasicVehicle.FindByInteractAnchor(go); } catch { } }
                }
                else
                {
                    var comp = obj.TryCast<Component>();
                    if (comp != null)
                    {
                        veh = comp.GetComponentInParent<BasicVehicle>();
                        if (veh == null) { try { veh = BasicVehicle.FindByInteractAnchor(comp.gameObject); } catch { } }
                    }
                }
            }
            if (veh == null) return false;
            if (RvVehicleAttachment.TryGet(veh, out rv)) return true;
            if (TryDetectRvVehicleData(veh.vehicleData, out string uid, out RvKind kind))
            {
                rv = EnsureRvAttached(veh, uid, kind);
                return rv != null;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static RvVehicleAttachment SpawnRv(
            RvKind kind,
            Vector2 pos,
            bool wreckedDefault,
            ChunkData explicitChunk = null,
            bool includeTestUpgradeKit = false,
            bool includeStarterSupplies = false,
            bool placeRemoteInTrunkOnly = false,
            sbyte? explicitZLevel = null)
        {
            var gc = GameController.instance;
            var mc = MapController.instance;
            if (gc == null || mc == null) return null;

            int hostId = PickClosedCabinHostVehicleId(gc);
            if (hostId < 0) return null;

            Vector2Int coord = mc.GetChunkCoordinateByPosition(pos);
            BasicChunk targetChunk = mc.GetChunkByCoordinate(coord);
            ChunkData chunkData = explicitChunk ?? (targetChunk != null ? targetChunk.chunkData : null);
            if (chunkData == null && mc.chunkDataCache != null) mc.chunkDataCache.TryGetValue(coord, out chunkData);

            VehicleData vd = wreckedDefault
                ? (gc.GetRandomVehicleDataById(hostId, 0f, false) ?? gc.GetPristineVehicleData(hostId, 0f))
                : (gc.GetPristineVehicleData(hostId, 0f) ?? gc.GetRandomVehicleDataById(hostId, 0f, false));
            if (vd == null) return null;

            string uid = Guid.NewGuid().ToString("N").Substring(0, 12);
            vd.coordinateX = pos.x;
            vd.coordinateY = pos.y;
            vd.eularAngleZ = 0f;
            vd.zLevel = explicitZLevel ?? ZedZone.Net.NetZLayers.LocalZLevel();
            // Must initialize false BEFORE SetPlayersVehicle(true) so vanilla AddVehicle/SetPlayersVehicle registers it cleanly!
            vd.isPlayersVehicle = false;
            vd.autopilotOff = false;
            vd.isHeadLightOn = false;

            if (vd.inventoryData != null)
            {
                vd.inventoryData.inventoryId = RvStatePersistence.MakeInventoryId(uid, kind);
                vd.inventoryData.inventoryTitleName = RvPaintThemes.GetDefaultModelTitle(kind);
            }

            if (chunkData != null && chunkData.vehicleDataList != null && !chunkData.vehicleDataList.Contains(vd))
            {
                chunkData.vehicleDataList.Add(vd);
                chunkData.pendingSaveFlag = true;
            }

            BasicVehicle spawned = null;
            var igc = InGameController.instance;
            if (igc != null)
            {
                try { spawned = igc.AddVehicle(vd, targetChunk, false) ?? igc.AddVehicle(vd, targetChunk, true); } catch { }
            }
            if (spawned == null && chunkData != null)
            {
                try { spawned = chunkData.SpawnVehicleOnLayer(vd, false) ?? chunkData.SpawnVehicleOnLayer(vd, true); } catch { }
            }
            if (spawned == null) return null;

            if (!wreckedDefault)
            {
                try { spawned.SetPlayersVehicle(true); } catch { }
            }
            try { spawned.SetVehicleChunk(); } catch { }
            try { spawned.ApplyLayerVisibility(); } catch { }
            if (chunkData != null)
            {
                try { chunkData.pendingSaveFlag = true; } catch { }
            }

            var att = EnsureRvAttached(spawned, uid, kind, wreckedDefault);
            if (!wreckedDefault && att != null)
            {
                RvSecuritySystem.ClaimOwnerIfUnowned(att, broadcast: true);
                if (includeStarterSupplies && spawned.vehicleData != null)
                {
                    if (spawned.fuelTankData != null)
                    {
                        float minFuel = Mathf.Max(45f, spawned.vehicleFuelTankSize * 0.85f);
                        if (spawned.fuelTankData.fuel < minFuel)
                            spawned.fuelTankData.fuel = minFuel;
                    }
                    if (spawned.bodyworkData != null && spawned.bodyworkData.maxhp > 0f)
                    {
                        spawned.bodyworkData.hp = spawned.bodyworkData.maxhp;
                        spawned.vehicleBodyWorkHP = spawned.bodyworkData.hp;
                    }
                    int stockedStarter = RvCatalogAndAssets.StockStarterLightRvSuppliesIntoTrunk(spawned.vehicleData, out string summary);
                    ZedRVPlugin.LogInfo($"新档出生点轻型房车 {uid} 已往后备箱配发 {stockedStarter} 组初始物资与车钥匙：{summary}");
                }
                if (includeTestUpgradeKit && spawned.vehicleData != null)
                {
                    int stocked = RvCatalogAndAssets.StockTestUpgradeKitIntoTrunk(spawned.vehicleData);
                    ZedRVPlugin.LogInfo($"试驾房车 {uid} 已往货舱/后备箱自动配发 {stocked} 组测试升级材料");
                }
                if (!placeRemoteInTrunkOnly)
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p != null && !RvCatalogAndAssets.PlayerHasRemoteItem(p))
                    {
                        RvCatalogAndAssets.TryGiveRemoteToPlayerOrTrunk(p, spawned, out _);
                    }
                }
            }
            return att;
        }

        [HideFromIl2Cpp]
        private void TryTickStarterLightRvSpawn(HumanCharacterController player)
        {
            try
            {
                if (player == null) return;
                if (ZedRVPlugin.CfgSpawnStarterLightRv != null && !ZedRVPlugin.CfgSpawnStarterLightRv.Value)
                {
                    _starterCheckDoneThisSession = true;
                    return;
                }

                bool isHostOrSingle = ZedZone.Net.NetworkManager.instance == null ||
                                      !ZedZone.Net.NetworkManager.isOnline ||
                                      ZedZone.Net.NetworkManager.isHost;
                if (!isHostOrSingle)
                {
                    _starterCheckDoneThisSession = true;
                    return;
                }

                string worldKey = RvStatePersistence.GetCurrentWorldKey();
                if (!string.Equals(worldKey, _starterCheckedWorldKey, StringComparison.Ordinal))
                {
                    _starterCheckedWorldKey = worldKey;
                    _starterCheckDoneThisSession = false;
                    _starterSpawnAttempts = 0;
                    _starterCheckReadyAt = Time.unscaledTime + 1.8f;
                    return;
                }

                if (_starterCheckDoneThisSession) return;

                if (_starterCheckReadyAt < 0f)
                {
                    _starterCheckReadyAt = Time.unscaledTime + 1.8f;
                    return;
                }
                if (Time.unscaledTime < _starterCheckReadyAt) return;

                var gc = GameController.instance;
                var gd = gc != null ? (gc.gameData ?? gc._gameData) : null;
                var mc = MapController.instance;
                if (gc == null || gd == null || mc == null || player.characterData == null)
                    return;

                if (gd.isOnSecondIsland || player.characterData.zLevel != 0)
                    return;

                RvStatePersistence.EnsureLoadedForCurrentWorld();
                var store = RvStatePersistence.CurrentStore;
                if (store.StarterLightRvSpawned)
                {
                    if (!store.StarterLightRvWorldSaved && gd.playTime <= 180f)
                    {
                        ScanAndAttachLiveRvs();
                        if (!HasAnyPlayerOrStarterRvInGameWorld(gd, mc, player, store))
                        {
                            int cleanedCount = CleanupUnsavedStarterGhostRecords(gd, mc, player, store);
                            store.StarterLightRvSpawned = false;
                            store.StarterLightRvUid = "";
                            store.StarterLightRvWorldSaved = false;
                            RvStatePersistence.SaveCurrentWorld();
                            ZedRVPlugin.LogInfo($"检测到上次初始轻型房车生成后未保存游戏即退出（世界回档无车，已清理 {cleanedCount} 条幽灵记录），将在出生点重新补发初始房车！");
                        }
                        else
                        {
                            _starterCheckDoneThisSession = true;
                            return;
                        }
                    }
                    else
                    {
                        _starterCheckDoneThisSession = true;
                        return;
                    }
                }

                // 仅当存在非野外随机刷出的车辆（或游玩时长已超过 180s）时才判定为老存档，防止开新档瞬间远处区块刚生成野外车就误吞出生点赠车
                int wildSpawnedCount = Mathf.Max(0, store.WildLightSpawnCount) + Mathf.Max(0, store.WildHeavySpawnCount);
                bool hasPlayerOrNonWildRv = store.Records != null && store.Records.Count > wildSpawnedCount;
                if (gd.playTime > 180f || (hasPlayerOrNonWildRv && gd.playTime > 30f))
                {
                    store.StarterLightRvSpawned = true;
                    store.StarterLightRvWorldSaved = true;
                    RvStatePersistence.SaveCurrentWorld();
                    _starterCheckDoneThisSession = true;
                    return;
                }

                bool relaxed = _starterSpawnAttempts >= 8;
                if (!TryPickOutdoorStarterRvPosition(mc, player, relaxed, out Vector2 spawnPos))
                {
                    _starterSpawnAttempts++;
                    if (_starterSpawnAttempts < 12)
                    {
                        _starterCheckReadyAt = Time.unscaledTime + 1.0f;
                        return;
                    }
                    ZedRVPlugin.LogWarn("出生点附近暂未找到足够宽敞且安全的室外陆地停放初始轻型房车，将在下次进入空旷地带再试。");
                    _starterCheckDoneThisSession = true;
                    return;
                }

                var rv = SpawnRv(
                    RvKind.LightCamper,
                    spawnPos,
                    wreckedDefault: false,
                    explicitChunk: null,
                    includeTestUpgradeKit: false,
                    includeStarterSupplies: true,
                    placeRemoteInTrunkOnly: true);

                if (rv != null)
                {
                    store.StarterLightRvSpawned = true;
                    store.StarterLightRvUid = rv.RvUid ?? "";
                    store.StarterLightRvWorldSaved = false;
                    RvStatePersistence.SaveCurrentWorld();
                    _starterCheckDoneThisSession = true;

                    Vector2 delta = spawnPos - (Vector2)player.transform.position;
                    int distM = Mathf.Max(1, Mathf.RoundToInt(delta.magnitude));
                    string dirCn = DescribeCardinalDirectionCn(delta);
                    ZedRVPlugin.LogInfo($"已在出生点附近 ({spawnPos.x:F1}, {spawnPos.y:F1}) 生成初始轻型露营房车（{dirCn}约 {distM}m）！");
                    ShowToast(RvL10n.L(
                        $"【欢迎来到移动小家】一辆满状态【轻型复古露营房车】已停在{dirCn}方向约 {distM}m 空地！打开后备箱可取用智能遥控器（车钥匙）与新手物资，靠近按 [Z] 打开 3D 车门即可步入车厢，车内按 [B] 自由装修！",
                        $"【歡迎來到移動小家】一輛滿狀態【輕型復古露營房車】已停在{dirCn}方向約 {distM}m 空地！打開後車廂可取用智慧遙控器（車鑰匙）與新手物資，靠近按 [Z] 打開 3D 車門即可步入車廂，車內按 [B] 自由裝修！",
                        $"[Mobile Home Ready] A fueled [Wilderness Camper] awaits {distM}m {dirCn}! Grab the Smart Remote (Key) & starter supplies from its trunk; press [Z] at side door to enter and [B] to furnish!"), true);
                }
                else
                {
                    _starterSpawnAttempts++;
                    if (_starterSpawnAttempts < 10)
                        _starterCheckReadyAt = Time.unscaledTime + 1.0f;
                    else
                        _starterCheckDoneThisSession = true;
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("出生点初始房车检查异常: " + ex.Message);
                _starterCheckDoneThisSession = true;
            }
        }

        [HideFromIl2Cpp]
        private static void ScanChunkCoordForRvPresence(
            MapController mc,
            Vector2Int coord,
            string starterUid,
            HashSet<string> outAllUids,
            ref bool hasPlayerOrStarter)
        {
            if (mc == null) return;
            ChunkData cd = null;
            try
            {
                var bc = mc.GetChunkByCoordinate(coord);
                if (bc != null) cd = bc.chunkData;
                if (cd == null && mc.chunkDataCache != null)
                    mc.chunkDataCache.TryGetValue(coord, out cd);
            }
            catch { }
            if (cd == null || cd.vehicleDataList == null) return;

            for (int i = 0; i < cd.vehicleDataList.Count; i++)
            {
                var vd = cd.vehicleDataList[i];
                if (vd == null || !TryDetectRvVehicleData(vd, out string uid, out _)) continue;
                outAllUids?.Add(uid);
                if ((!string.IsNullOrEmpty(starterUid) && string.Equals(uid, starterUid, StringComparison.Ordinal)) ||
                    vd.isPlayersVehicle)
                {
                    hasPlayerOrStarter = true;
                }
            }
        }

        [HideFromIl2Cpp]
        private static bool CollectWorldRvPresence(
            GameData gd,
            MapController mc,
            HumanCharacterController player,
            RvWorldStore store,
            HashSet<string> outAllUids,
            out string detectedStarterUid)
        {
            detectedStarterUid = "";
            bool hasPlayerOrStarter = false;
            string starterUid = store != null ? (store.StarterLightRvUid ?? "") : "";

            RvVehicleAttachment.PruneAndCollect(_scratchRvs);
            for (int i = 0; i < _scratchRvs.Count; i++)
            {
                var rv = _scratchRvs[i];
                if (rv == null || rv.Vehicle == null) continue;
                var vd = rv.Vehicle.vehicleData;
                string uid = rv.RvUid ?? "";
                if (!string.IsNullOrEmpty(uid)) outAllUids?.Add(uid);

                bool isStarterOrPlayer =
                    (!string.IsNullOrEmpty(starterUid) && string.Equals(uid, starterUid, StringComparison.Ordinal)) ||
                    (vd != null && vd.isPlayersVehicle) ||
                    (rv.Record != null && !string.IsNullOrEmpty(rv.Record.OwnerKey));
                if (isStarterOrPlayer)
                {
                    hasPlayerOrStarter = true;
                    if (string.IsNullOrEmpty(detectedStarterUid) && !string.IsNullOrEmpty(uid))
                        detectedStarterUid = uid;
                }
            }

            if (gd != null && gd.playersVehicles != null)
            {
                for (int i = 0; i < gd.playersVehicles.Count; i++)
                {
                    var vd = gd.playersVehicles[i];
                    if (vd == null || !TryDetectRvVehicleData(vd, out string uid, out _)) continue;
                    outAllUids?.Add(uid);
                    hasPlayerOrStarter = true;
                    if (string.IsNullOrEmpty(detectedStarterUid) && !string.IsNullOrEmpty(uid))
                        detectedStarterUid = uid;
                }
            }

            if (mc != null)
            {
                if (player != null)
                {
                    Vector2Int centerCoord = mc.GetChunkCoordinateByPosition((Vector2)player.transform.position);
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            ScanChunkCoordForRvPresence(
                                mc,
                                new Vector2Int(centerCoord.x + dx, centerCoord.y + dy),
                                starterUid,
                                outAllUids,
                                ref hasPlayerOrStarter);
                        }
                    }
                }

                if (store != null && store.Records != null)
                {
                    RvStatePersistence.GetCurrentIslandContext(out string curMapId, out int curIslandIdx, out bool curOnSecond);
                    foreach (var kv in store.Records)
                    {
                        var rec = kv.Value;
                        if (rec == null || !rec.HasLastWorldPos) continue;
                        if (!RvStatePersistence.IsRecordOnCurrentIsland(rec, curMapId, curIslandIdx, curOnSecond)) continue;
                        Vector2Int recCoord = mc.GetChunkCoordinateByPosition(new Vector2(rec.LastWorldX, rec.LastWorldY));
                        ScanChunkCoordForRvPresence(mc, recCoord, starterUid, outAllUids, ref hasPlayerOrStarter);
                    }
                }
            }

            return hasPlayerOrStarter;
        }

        [HideFromIl2Cpp]
        private static bool HasAnyPlayerOrStarterRvInGameWorld(
            GameData gd,
            MapController mc,
            HumanCharacterController player,
            RvWorldStore store)
        {
            return CollectWorldRvPresence(gd, mc, player, store, outAllUids: null, out _);
        }

        [HideFromIl2Cpp]
        private static void ConfirmStarterRvWorldSavedOnDisk(GameData gd, MapController mc)
        {
            if (gd == null) return;
            RvStatePersistence.EnsureLoadedForCurrentWorld();
            var store = RvStatePersistence.CurrentStore;
            if (store == null || !store.StarterLightRvSpawned || store.StarterLightRvWorldSaved)
                return;

            var player = GameController.instance?.playerCharacter;
            if (CollectWorldRvPresence(gd, mc, player, store, outAllUids: null, out string detectedUid))
            {
                if (string.IsNullOrEmpty(store.StarterLightRvUid) && !string.IsNullOrEmpty(detectedUid))
                    store.StarterLightRvUid = detectedUid;
                store.StarterLightRvWorldSaved = true;
                return;
            }

            if (gd.playTime > 30f)
            {
                store.StarterLightRvWorldSaved = true;
            }
        }

        [HideFromIl2Cpp]
        private static int CleanupUnsavedStarterGhostRecords(
            GameData gd,
            MapController mc,
            HumanCharacterController player,
            RvWorldStore store)
        {
            if (store == null || store.Records == null || store.Records.Count == 0) return 0;

            var aliveUids = new HashSet<string>(StringComparer.Ordinal);
            CollectWorldRvPresence(gd, mc, player, store, aliveUids, out _);

            string starterUid = store.StarterLightRvUid ?? "";
            Vector2 playerPos = player != null ? (Vector2)player.transform.position : Vector2.zero;
            var toRemove = new List<string>(4);

            foreach (var kv in store.Records)
            {
                string uid = kv.Key;
                var rec = kv.Value;
                if (string.IsNullOrEmpty(uid) || aliveUids.Contains(uid)) continue;

                bool isExplicitStarter = !string.IsNullOrEmpty(starterUid) && string.Equals(uid, starterUid, StringComparison.Ordinal);
                bool isLegacyOrphanStarter =
                    rec != null &&
                    rec.Kind == RvKind.LightCamper &&
                    (
                        !string.IsNullOrEmpty(rec.OwnerKey) ||
                        rec.BatteryWh >= 100f ||
                        (rec.HasLastWorldPos && player != null && (new Vector2(rec.LastWorldX, rec.LastWorldY) - playerPos).sqrMagnitude <= 120f * 120f)
                    );

                if (isExplicitStarter || isLegacyOrphanStarter)
                    toRemove.Add(uid);
            }

            for (int i = 0; i < toRemove.Count; i++)
                store.Records.Remove(toRemove[i]);

            return toRemove.Count;
        }

        private static string DescribeCardinalDirectionCn(Vector2 delta)
        {
            if (delta.sqrMagnitude < 0.01f) return RvL10n.L("身旁", "身旁", "nearby");
            float deg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            if (deg >= -22.5f && deg < 22.5f) return RvL10n.L("正东", "正東", "East");
            if (deg >= 22.5f && deg < 67.5f) return RvL10n.L("东北", "東北", "Northeast");
            if (deg >= 67.5f && deg < 112.5f) return RvL10n.L("正北", "正北", "North");
            if (deg >= 112.5f && deg < 157.5f) return RvL10n.L("西北", "西北", "Northwest");
            if (deg >= 157.5f || deg < -157.5f) return RvL10n.L("正西", "正西", "West");
            if (deg >= -157.5f && deg < -112.5f) return RvL10n.L("西南", "西南", "Southwest");
            if (deg >= -112.5f && deg < -67.5f) return RvL10n.L("正南", "正南", "South");
            return RvL10n.L("东南", "東南", "Southeast");
        }

        private static bool IsFootprintOutdoorAndDry(MapController mc, Vector2 center, float halfW, float halfH)
        {
            Vector2[] pts =
            {
                center,
                center + new Vector2(halfW, halfH),
                center + new Vector2(-halfW, halfH),
                center + new Vector2(halfW, -halfH),
                center + new Vector2(-halfW, -halfH),
            };
            for (int i = 0; i < pts.Length; i++)
            {
                Vector2 pt = pts[i];
                if (mc.IsInBuilding(pt)) return false;
                if (mc.IsWaterTileAtCoordinate(Vector2Int.RoundToInt(pt))) return false;
            }
            return !mc.HasWaterTileNearby(new Vector3(center.x, center.y, 0f), 1.8f);
        }

        private static bool HasRvSpawnObstacle(Vector2 center, Vector2 boxSize, HumanCharacterController ignorePlayer)
        {
            try
            {
                var cols = Physics2D.OverlapBoxAll(center, boxSize, 0f);
                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var c = cols[i];
                        if (c == null || c.isTrigger) continue;
                        if (ignorePlayer != null && (c.transform == ignorePlayer.transform || c.transform.IsChildOf(ignorePlayer.transform)))
                            continue;
                        if (c.GetComponentInParent<BasicVehicle>() != null) return true;
                        if (c.GetComponentInParent<TerrainObject>() != null) return true;
                    }
                }

                var blockCols = Physics2D.OverlapBoxAll(center, new Vector2(boxSize.x - 0.3f, boxSize.y - 0.3f), 0f, GameConfigs.characterBlockLayerMask);
                if (blockCols != null)
                {
                    for (int i = 0; i < blockCols.Length; i++)
                    {
                        var c = blockCols[i];
                        if (c == null || c.isTrigger) continue;
                        if (ignorePlayer != null && (c.transform == ignorePlayer.transform || c.transform.IsChildOf(ignorePlayer.transform)))
                            continue;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool TryPickOutdoorStarterRvPosition(MapController mc, HumanCharacterController player, bool relaxedRadius, out Vector2 bestPos)
        {
            bestPos = Vector2.zero;
            if (mc == null || player == null) return false;

            Vector2 pPos = player.transform.position;
            float[] radii = relaxedRadius
                ? new[] { 6.5f, 8.5f, 11.0f, 14.0f, 17.5f, 21.5f, 26.0f, 31.5f, 38.0f, 45.0f }
                : new[] { 6.5f, 8.5f, 11.0f, 14.0f, 17.5f, 21.5f, 26.0f, 31.5f };

            int cw = Math.Max(16, (int)MapController.chunkWidth);
            int ch = Math.Max(16, (int)MapController.chunkHeight);
            float bestScore = -99999f;
            bool found = false;

            float fpHalfW = relaxedRadius ? 2.5f : 3.2f;
            float fpHalfH = relaxedRadius ? 1.4f : 1.8f;
            Vector2 obBox = relaxedRadius ? new Vector2(5.2f, 2.9f) : new Vector2(6.8f, 3.8f);

            for (int r = 0; r < radii.Length; r++)
            {
                float rad = radii[r];
                for (int a = 0; a < 24; a++)
                {
                    float ang = (a / 24f) * (Mathf.PI * 2f);
                    Vector2 cand = pPos + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);

                    Vector2Int cc = mc.GetChunkCoordinateByPosition(cand);
                    if (!mc.IsChunkCoordinateActive(cc) || !mc.IsChunkReadyForPhysics(cand)) continue;
                    var bc = mc.GetChunkByCoordinate(cc);
                    var cd = bc != null ? bc.chunkData : null;
                    if (cd == null) continue;

                    if (!IsFootprintOutdoorAndDry(mc, cand, fpHalfW, fpHalfH)) continue;
                    if (HasRvSpawnObstacle(cand, obBox, player)) continue;

                    float score = 100f - Mathf.Abs(rad - 10.5f) * 2.5f;
                    try
                    {
                        int lx = Mathf.FloorToInt(cand.x) - cc.x * cw;
                        int ly = Mathf.FloorToInt(cand.y) - cc.y * ch;
                        if (lx >= 0 && lx < cw && ly >= 0 && ly < ch)
                        {
                            var st = cd.GetSurfaceTileByLocalCoordinate(new Vector2Int(lx, ly));
                            if (st != null && st.tileId > 0)
                            {
                                if (st.tileId == 1 || st.tileId == MapController.ParkingLotSurfaceTileId)
                                    score += 45f;
                                else
                                    score += 18f;
                            }
                        }
                    }
                    catch { }

                    // Slightly prefer south/east/west over hidden far north behind tall buildings
                    if (cand.y <= pPos.y + 4f) score += 8f;

                    if (!found || score > bestScore)
                    {
                        found = true;
                        bestScore = score;
                        bestPos = cand;
                    }
                }
            }
            return found;
        }

        private static bool TryPickSafeWildRvPoint(MapController mc, Vector2 center, out Vector2 safePos)
        {
            safePos = center;
            if (mc == null) return false;
            Vector2[] offsets =
            {
                Vector2.zero,
                new Vector2(10f, 0f), new Vector2(-10f, 0f),
                new Vector2(0f, 10f), new Vector2(0f, -10f),
                new Vector2(16f, 10f), new Vector2(-16f, 10f),
                new Vector2(16f, -10f), new Vector2(-16f, -10f),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 cand = center + offsets[i];
                if (!IsFootprintOutdoorAndDry(mc, cand, 3.3f, 1.9f)) continue;
                if (HasRvSpawnObstacle(cand, new Vector2(6.8f, 3.8f), null)) continue;
                safePos = cand;
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        internal static void TryWildRvSpawnForChunk(ChunkData chunkData)
        {
            try
            {
                if (chunkData == null || chunkData.isSafeZone) return;
                if (string.Equals(chunkData.GetProperty("xiyue.rv.wild_v1"), "1", StringComparison.Ordinal)) return;

                var ct = chunkData.chunkType;
                if (ct == ChunkType.Born || ct == ChunkType.SafetyZone || ct == ChunkType.TradingCamp ||
                    ct == ChunkType.Ocean || ct == ChunkType.Lake ||
                    ct == ChunkType.CargoShip_Front || ct == ChunkType.CargoShip_Middle || ct == ChunkType.CargoShip_Back)
                {
                    return;
                }

                // Mark visited immediately so we roll each chunk once
                chunkData.SetProperty("xiyue.rv.wild_v1", "1");

                RvStatePersistence.EnsureLoadedForCurrentWorld();
                var store = RvStatePersistence.CurrentStore;

                bool eligibleLight = ct == ChunkType.Field || ct == ChunkType.Town || ct == ChunkType.GasStation ||
                                     ct == ChunkType.JunkYard || ct == ChunkType.CargoTransferStation;
                bool eligibleHeavy = ct == ChunkType.MilitaryBase || ct == ChunkType.MilitoryFactory ||
                                     ct == ChunkType.EngineFactory || ct == ChunkType.AutoFactory ||
                                     ct == ChunkType.CargoAirport || ct == ChunkType.Fortress;

                if (!eligibleLight && !eligibleHeavy) return;

                var mc = MapController.instance;
                if (mc == null) return;
                float cw = Mathf.Max(16f, MapController.chunkWidth);
                float ch = Mathf.Max(16f, MapController.chunkHeight);
                Vector2 center = new Vector2((chunkData.coordinateX + 0.5f) * cw, (chunkData.coordinateY + 0.5f) * ch);

                // Avoid spawning too close to an existing RV
                RvVehicleAttachment.PruneAndCollect(_scratchRvs);
                for (int i = 0; i < _scratchRvs.Count; i++)
                {
                    if (_scratchRvs[i].Vehicle == null) continue;
                    if (Vector2.Distance(center, _scratchRvs[i].Vehicle.transform.position) < 240f)
                        return;
                }

                int seed = (chunkData.coordinateX * 73856093) ^ (chunkData.coordinateY * 19349663) ^ 889901;
                var rng = new System.Random(seed);

                if (eligibleHeavy && store.WildHeavySpawnCount < 2 && rng.NextDouble() < 0.015)
                {
                    if (!TryPickSafeWildRvPoint(mc, center, out Vector2 safeCenter)) return;
                    if (SpawnRv(RvKind.HeavyExpandable, safeCenter, wreckedDefault: true, explicitChunk: chunkData) != null)
                    {
                        store.WildHeavySpawnCount++;
                        RvStatePersistence.SaveCurrentWorld();
                        ZedRVPlugin.LogInfo($"在区块 {chunkData.coordinate} ({ct}) 生成极稀有遗弃重型房车残骸彩蛋！");
                    }
                    return;
                }

                if (eligibleLight && rng.NextDouble() < 0.045)
                {
                    if (!TryPickSafeWildRvPoint(mc, center, out Vector2 safeCenter)) return;
                    if (SpawnRv(RvKind.LightCamper, safeCenter, wreckedDefault: true, explicitChunk: chunkData) != null)
                    {
                        store.WildLightSpawnCount++;
                        RvStatePersistence.SaveCurrentWorld();
                        ZedRVPlugin.LogInfo($"在区块 {chunkData.coordinate} ({ct}) 生成可翻新轻型露营房车！");
                    }
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static int PickClosedCabinHostVehicleId(GameController gc)
        {
            if (_cachedHostVehicleId >= 0 && gc.IsValidVehicleId(_cachedHostVehicleId))
                return _cachedHostVehicleId;

            int fallbackAny = -1, fallbackDoor = -1, bestClosedId = -1, bestCap = -1;
            int maxScan = Mathf.Max(48, GameController.vehiclePrefabCount + 8);
            for (int id = 0; id < maxScan; id++)
            {
                if (!gc.IsValidVehicleId(id)) continue;
                var pref = gc.GetVehiclePrefabConfig(id);
                if (pref == null) continue;
                if (fallbackAny < 0) fallbackAny = id;
                if (id == GameController.forkliftVehicleId || id == GameController.autoCarVehicleId ||
                    id == GameController.petrolKartVehicleId || id == GameController.electricKartVehicleId)
                    continue;
                if (pref.hasDoors && fallbackDoor < 0) fallbackDoor = id;
                if (!pref.hasDoors || pref.isOpenCabin || gc.IsElectricVehicleId(id)) continue;
                int cap = Mathf.Max(1, pref.inventorySize.x) * Mathf.Max(1, pref.inventorySize.y);
                if (cap > bestCap) { bestCap = cap; bestClosedId = id; }
            }
            _cachedHostVehicleId = bestClosedId >= 0 ? bestClosedId : (fallbackDoor >= 0 ? fallbackDoor : fallbackAny);
            return _cachedHostVehicleId;
        }

        [HideFromIl2Cpp]
        private static Vector2 PickClearSpawnPosition(HumanCharacterController player, RvKind kind = RvKind.LightCamper)
        {
            Vector2 pPos = player.transform.position;
            float dist = kind == RvKind.HeavyExpandable ? 6.2f : 4.8f;
            float diag = kind == RvKind.HeavyExpandable ? 2.6f : 2.2f;
            float checkRadius = kind == RvKind.HeavyExpandable ? 2.3f : 1.8f;
            Vector2[] offsets =
            {
                new Vector2(dist, -1.0f), new Vector2(-dist, -1.0f),
                new Vector2(0f, -dist), new Vector2(0f, dist),
                new Vector2(dist + 0.6f, diag), new Vector2(-(dist + 0.6f), diag),
            };
            for (int i = 0; i < offsets.Length; i++)
            {
                Vector2 cand = pPos + offsets[i];
                try
                {
                    var cols = Physics2D.OverlapCircleAll(cand, checkRadius);
                    bool blocked = false;
                    if (cols != null)
                    {
                        for (int k = 0; k < cols.Length; k++)
                        {
                            var c = cols[k];
                            if (c == null || c.isTrigger) continue;
                            if (c.GetComponentInParent<TerrainObject>() != null || c.GetComponentInParent<BasicVehicle>() != null)
                            {
                                blocked = true;
                                break;
                            }
                        }
                    }
                    if (!blocked) return cand;
                }
                catch { return cand; }
            }
            return pPos + new Vector2(dist, -1.0f);
        }

        // ---------------------------------------------------------------------
        // Assembly Pad 889905 Injection & Interaction
        // ---------------------------------------------------------------------

        [HideFromIl2Cpp]
        internal static bool IsAssemblyPadAttrId(int id) => id == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID;

        [HideFromIl2Cpp]
        internal static TerrainObjectAttr GetAssemblyPadAttr() => _padAttr;

        [HideFromIl2Cpp]
        internal static RecipeData GetAssemblyPadRecipe() => _padRecipe;

        [HideFromIl2Cpp]
        internal static string GetAssemblyPadName() => RvL10n.L(
            "重型房车总装拼装台",
            "重型房車總裝拼裝台",
            "Heavy RV Assembly Pad");

        [HideFromIl2Cpp]
        internal static string GetAssemblyPadDesc() => RvL10n.L(
            "重工业房车总装地台（[B]键建造）。集齐材料按 [F] 即可建造交付全新【重工领航者】重型拓展房车。",
            "重工業房車總裝地台（[B]鍵建造）。集齊材料按 [F] 即可建造交付全新【重工領航者】重型拓展房車。",
            "Heavy industrial RV pad ([B] Construction). Gather required parts and press [F] to build a brand-new [Heavy Navigator].");

        [HideFromIl2Cpp]
        internal static void EnsureAssemblyPadAttrInjected()
        {
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || gc.terrainObjectAttrDic == null || gc.terrainObjectAttrDic.Count == 0) return;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
                if (_padAttrInjected && _padAttr != null && gc.terrainObjectAttrDic.ContainsKey(RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID))
                    return;

                TerrainObjectAttr cloneBase = null;
                foreach (var kv in gc.terrainObjectAttrDic)
                {
                    var a = kv.Value;
                    if (a == null || a.recipeData == null || string.IsNullOrEmpty(a.spriteName)) continue;
                    string cn = a.chineseName ?? "";
                    if (cn.Contains("工作台") || cn.Contains("机床") || cn.Contains("电台"))
                    {
                        cloneBase = a;
                        break;
                    }
                    if (cloneBase == null) cloneBase = a;
                }
                if (cloneBase == null) return;

                var resolved = RvCatalogAndAssets.ResolveIngredients(RvCatalogAndAssets.AssemblyPadBuildRecipeSpecs);
                var recipe = new RecipeData();
                recipe.itemId = RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID;
                recipe.outputItemNumber = 1;
                recipe.craftTime = 8f;
                recipe.fatigueCost = 4f;
                recipe.iqReqiared = 0f;
                recipe.craftReqiared = 0f;
                recipe.craftDifficultyLevel = 1;
                recipe.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < resolved.Count; i++)
                {
                    if (resolved[i].ItemId < 0) continue; // Wood ID 0 is valid!
                    var rid = new RecipeItemData();
                    rid.itemId = resolved[i].ItemId;
                    rid.itemNumber = resolved[i].RequiredCount;
                    recipe.recipeItems.Add(rid);
                    if (sb.Length > 0) sb.Append(" + ");
                    sb.Append($"{resolved[i].Name}x{resolved[i].RequiredCount}");
                }
                _padRecipe = recipe;
                _padRecipeSummary = sb.ToString();

                TerrainObjectAttr attr = _padAttr ?? Instantiate<TerrainObjectAttr>(cloneBase);
                attr.hideFlags = HideFlags.HideAndDontSave;
                attr.id = RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID;
                attr.chineseName = GetAssemblyPadName();
                attr.englishName = "Heavy RV Assembly Pad";
                attr.chineseDescription = GetAssemblyPadDesc();
                attr.spriteName = cloneBase.spriteName ?? "";
                attr.spriteCount = 1;
                attr.defaultHP = 1800f;
                attr.onHitParticleColor = new Color(0.85f, 0.50f, 0.16f, 1f);
                attr.colliderSize = new Vector2(2.2f, 1.8f);
                attr.spriteOffset = Vector2.zero;
                attr.hasPrefab = false;
                attr.hasCollision = false;
                attr.generateShadow = false;
                attr.inSightColorUpdate = true;
                attr.destructible = true;
                attr.canMove = false;
                attr.weight = 45f; // Strictly <= 50kg!
                attr.isProductionObject = false;
                attr.unlockByDefault = true;
                attr.techGenre = TechGenre.Construction;
                attr.recipeData = recipe;

                _padAttr = attr;
                _padAttrInjected = true;

                gc.terrainObjectAttrDic[RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID] = attr;
                if (gc.terrainObjectPrefabDic != null && gc.defaultTerrainObjectPrefab != null)
                    gc.terrainObjectPrefabDic[RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID] = gc.defaultTerrainObjectPrefab;

                if (gc.allTerrainObjectRecipeList != null)
                {
                    bool found = false;
                    for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                    {
                        if (gc.allTerrainObjectRecipeList[i] != null && gc.allTerrainObjectRecipeList[i].itemId == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID)
                        {
                            gc.allTerrainObjectRecipeList[i] = recipe;
                            found = true;
                            break;
                        }
                    }
                    if (!found) gc.allTerrainObjectRecipeList.Add(recipe);
                }

                if (gc.terrainObjectAttrTechGenreDic != null && gc.terrainObjectAttrTechGenreDic.ContainsKey(TechGenre.Construction))
                {
                    var list = gc.terrainObjectAttrTechGenreDic[TechGenre.Construction];
                    if (list != null)
                    {
                        bool exists = false;
                        for (int i = 0; i < list.Count; i++)
                        {
                            if (list[i] != null && list[i].id == RvCatalogAndAssets.ASSEMBLY_PAD_ATTR_ID)
                            {
                                list[i] = attr;
                                exists = true;
                                break;
                            }
                        }
                        if (!exists) list.Add(attr);
                    }
                }
                ZedRVPlugin.LogInfo($"已注册重型房车总装拼装台 (889905): 配方=[{_padRecipeSummary}]");
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("注册拼装台失败: " + ex.Message);
            }
        }

        [HideFromIl2Cpp]
        internal static void InjectPadCardInteract(InteractObjectData iod)
        {
            if (iod == null || iod.interactObject == null || iod.interactDataList == null) return;
            var go = iod.interactObject.TryCast<GameObject>();
            if (go == null) return;
            var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
            if (to == null || to.objectData == null || !IsAssemblyPadAttrId(to.objectData.objectAttrId)) return;
            if (to.isDestroyed || to.destroyedFlag || to.isLifted || to.IsLifted) return;
            if (to.objectData.isPlayerBuilt && !to.objectData.craftFinishFlag && !to.IsBuildFinishApplied) return;

            var ptr = to.Pointer;
            if (!_padOpenActions.TryGetValue(ptr, out var openAct))
            {
                var captured = to;
                openAct = (Action<Il2CppSystem.Object>)(_ => RvHudAndUpgradeUI.OpenAssemblyPadPanel(captured));
                _padOpenActions[ptr] = openAct;
            }

            string openStr = RvL10n.L("打开重型房车总装拼装台", "打開重型房車總裝拼裝台", "Open Heavy RV Assembly Pad");
            for (int i = 0; i < iod.interactDataList.Count; i++)
            {
                var d = iod.interactDataList[i];
                if (d == null) continue;
                string s = d.interactStr ?? "";
                if (s.IndexOf("拆除", StringComparison.Ordinal) >= 0 || s.IndexOf("Dismantle", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                d.interactStr = openStr;
                d.interactAction = openAct;
                return;
            }

            var entry = new InteractData();
            entry.interactStr = openStr;
            entry.interactButtonName = GetInteractButtonName();
            entry.holdingTime = 0f;
            entry.interactObjectTemp = go;
            entry.interactAction = openAct;
            iod.interactDataList.Insert(0, entry);
        }

        [HideFromIl2Cpp]
        internal static void UntrackPad(TerrainObject to)
        {
            if (to == null) return;
            _padOpenActions.Remove(to.Pointer);
            _padDismantleActions.Remove(to.Pointer);
        }

        // ---------------------------------------------------------------------
        // Static Blocking UI Guard (ONLY static ._instance fields!)
        // ---------------------------------------------------------------------

        [HideFromIl2Cpp]
        internal static bool IsVanillaBlockingUIOpen()
        {
            if (Rv3DPaintStudio.IsOpen) return true;
            if (RvAeTerminalBridge.IsAnyTerminalWindowOpen()) return true;
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.isSoftPaused) return true;
            }
            catch { }
            return IsNonSoftPauseBlockingUIOpen();
        }

        [HideFromIl2Cpp]
        internal static bool IsNonSoftPauseBlockingUIOpen()
        {
            if (Rv3DPaintStudio.IsOpen) return true;
            try
            {
                if (IsMonoActive(PauseMenuPanel._instance)) return true;
                if (IsMonoActive(GameOptionsPanel._instance)) return true;
                if (IsMonoActive(GameplaySettingsPanel._instance)) return true;
                if (IsMonoActive(GamepadKeyMappingPanel._instance)) return true;
                if (IsMonoActive(CommonOptionPanel._instance)) return true;
                if (IsMonoActive(FeedbackCenterPanel._instance)) return true;
                if (IsMonoActive(MapPreviewPanel._instance)) return true;
                if (IsMonoActive(MissionGuidePanel._instance)) return true;
                if (IsMonoActive(KeyMappingPanel._instance)) return true;
                if (IsMonoActive(GameDataPanel_IngameSave._instance)) return true;
                if (IsMonoActive(GameDataPanel_IngameLoad._instance)) return true;
                if (IsMonoActive(WeaponModifyPanel._instance)) return true;
                if (IsMonoActive(VehicleInspectionPanel._instance)) return true;
                if (IsMonoActive(VehicleSprayPanel._instance)) return true;
                if (IsMonoActive(PaintCanvasPanel._instance)) return true;
                if (IsMonoActive(SprayDecalPanel._instance)) return true;
                if (IsMonoActive(TradePanel._instance)) return true;
                if (IsMonoActive(SkillTreePanel._instance)) return true;
                if (IsMonoActive(TechTreePanel._instance)) return true;
                if (IsMonoActive(NPCDialogPanel._instance)) return true;
                if (IsMonoActive(DialoguePanel._instance)) return true;
                if (IsMonoActive(SleepingPanel._instance)) return true;
                if (IsMonoActive(ComputerPanel._instance)) return true;
                if (IsMonoActive(DOSPanel._instance)) return true;

                var tip = TextInputPanel._instance;
                if (tip != null && !tip.closed && IsMonoActive(tip)) return true;

                var cons = ConstructionPanel._instance;
                if (cons != null && cons.built && IsMonoActive(cons)) return true;
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool IsMonoActive(MonoBehaviour mb)
        {
            return mb != null && mb.gameObject != null && mb.gameObject.activeInHierarchy;
        }

        [HideFromIl2Cpp]
        internal static void ClearFreeSpraySession()
        {
            IsFreeRvSpraySessionActive = false;
            FreeRvSprayVehicle = null;
            FreeRvSprayReopenTarget = null;
        }

        [HideFromIl2Cpp]
        internal static bool IsActiveFreeSprayPanel(VehicleSprayPanel panel)
        {
            return IsFreeRvSpraySessionActive &&
                   panel != null &&
                   panel.vehicle != null &&
                   FreeRvSprayVehicle != null &&
                   panel.vehicle.Pointer == FreeRvSprayVehicle.Pointer;
        }

        [HideFromIl2Cpp]
        internal static void OpenOfficialSprayWorkshop(RvVehicleAttachment rv, bool reopenDashboardAfter)
        {
            Rv3DPaintStudio.Open(rv);
        }

        [HideFromIl2Cpp]
        internal static void ShowToast(string msg, bool chime = false)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try { SystemNotificationPanel.ShowNotificationSafe(msg, chime); } catch { }
            ZedRVPlugin.LogInfo(msg);
        }
    }
}
