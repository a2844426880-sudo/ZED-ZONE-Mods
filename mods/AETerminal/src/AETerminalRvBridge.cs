using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using ZedZone.Net;

namespace AETerminal
{
    public static class AETerminalRvBridge
    {
        public static bool TryQueryRvNetworkStatus(
            BasicVehicle rvVeh,
            out bool inBaseNetwork,
            out string networkLabel,
            out int baseTerminalCount,
            out int connectedPoleCount)
        {
            inBaseNetwork = false;
            networkLabel = "";
            baseTerminalCount = 0;
            connectedPoleCount = 0;

            var mgr = AETerminalManager.Instance;
            if (mgr == null || rvVeh == null)
                return false;

            return mgr.TryQueryRvNetworkStatusInternal(rvVeh, out inBaseNetwork, out networkLabel, out baseTerminalCount, out connectedPoleCount);
        }

        public static bool TryOpenTerminalFromRv(BasicVehicle rvVeh, out string failReason)
        {
            failReason = "";
            var mgr = AETerminalManager.Instance;
            if (mgr == null)
            {
                failReason = "AETerminalManager not initialized.";
                return false;
            }
            return mgr.OpenTerminalFromRvInternal(rvVeh, out failReason);
        }

        public static bool IsAnyTerminalWindowOpen()
        {
            var mgr = AETerminalManager.Instance;
            return mgr != null && mgr.IsWindowOpenForExternalBridge;
        }

        public static bool HasActiveRvTerminalFor(BasicVehicle rvVeh)
        {
            var mgr = AETerminalManager.Instance;
            return mgr != null && mgr.HasActiveRvTerminalForInternal(rvVeh);
        }
    }

    public partial class AETerminalManager : MonoBehaviour
    {
        private const string RV_MOD_GUID = "com.xiyue.zedzone.rv";
        private const string RV3D_KEY_PREFIX = "RV3D_";
        private const string RVTRUNK_KEY_PREFIX = "RVTRUNK_";
        private const float RV_SESSION_MAX_DIST = 10.5f;

        private bool _isRvTerminalSession;
        private bool _isRvOfflineMode;
        private BasicVehicle _rvSessionVehicle;
        private string _rvSessionDisplayTitle = "";
        private float _nextRvNetProbeAt = -10f;

        private static bool _rvBridgeResolved;
        private static float _nextRvResolveAttemptAt = -10f;
        private static MethodInfo _miRvGetDisplayTitle;
        private static MethodInfo _miRvCollect3D;
        private static MethodInfo _miRvNotifyModified;

        private readonly List<string> _rvTmpKeys = new List<string>(16);
        private readonly List<string> _rvTmpTitles = new List<string>(16);
        private readonly List<InventoryData> _rvTmpInvs = new List<InventoryData>(16);
        private readonly List<bool> _rvTmpFridges = new List<bool>(16);
        private readonly List<bool> _rvTmpPowered = new List<bool>(16);

        internal bool IsWindowOpenForExternalBridge
        {
            [HideFromIl2Cpp]
            get => _windowOpen;
        }

        [HideFromIl2Cpp]
        internal bool HasActiveRvTerminalForInternal(BasicVehicle rvVeh)
        {
            if (!_windowOpen || !_isRvTerminalSession || rvVeh == null || _rvSessionVehicle == null)
                return false;
            try
            {
                return _rvSessionVehicle.Pointer == rvVeh.Pointer;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static bool IsFridgeContainerNode(ContainerNode c)
        {
            if (c == null) return false;
            if (c.IsRvFridge) return true;
            return c.TerrainObj != null && IsFridgeContainer(c.TerrainObj);
        }

        [HideFromIl2Cpp]
        private static bool IsPoweredFridgeNode(ContainerNode c)
        {
            if (c == null) return false;
            if (c.IsRvFridge) return c.IsRvFridgePowered;
            return c.TerrainObj != null && IsPoweredFridge(c.TerrainObj);
        }

        [HideFromIl2Cpp]
        private static bool IsFridgeSlot(ItemSourceSlot s)
        {
            if (s == null) return false;
            if (s.OwnerNode != null) return IsFridgeContainerNode(s.OwnerNode);
            return s.OwnerContainer != null && IsFridgeContainer(s.OwnerContainer);
        }

        [HideFromIl2Cpp]
        private static bool IsRvModInstalled()
        {
            try
            {
                var chain = IL2CPPChainloader.Instance;
                var plugins = chain != null ? chain.Plugins : null;
                return plugins != null && plugins.ContainsKey(RV_MOD_GUID);
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static bool EnsureRvBridgeResolved()
        {
            if (_rvBridgeResolved && _miRvGetDisplayTitle != null && _miRvCollect3D != null && _miRvNotifyModified != null)
                return true;

            if (!IsRvModInstalled())
                return false;

            float now = Time.unscaledTime;
            if (now < _nextRvResolveAttemptAt)
                return false;
            _nextRvResolveAttemptAt = now + 1.0f;

            try
            {
                Type bridgeType = null;
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                if (asms != null)
                {
                    for (int i = 0; i < asms.Length; i++)
                    {
                        var asm = asms[i];
                        if (asm == null) continue;
                        try
                        {
                            if (string.Equals(asm.GetName().Name, "ZedRV", StringComparison.OrdinalIgnoreCase))
                            {
                                bridgeType = asm.GetType("ZedRV.RvAeTerminalBridge", false);
                                if (bridgeType != null) break;
                            }
                        }
                        catch { }
                    }
                    if (bridgeType == null)
                    {
                        for (int i = 0; i < asms.Length; i++)
                        {
                            var asm = asms[i];
                            if (asm == null) continue;
                            try
                            {
                                bridgeType = asm.GetType("ZedRV.RvAeTerminalBridge", false);
                                if (bridgeType != null) break;
                            }
                            catch { }
                        }
                    }
                }

                if (bridgeType == null)
                    return false;

                var flags = BindingFlags.Public | BindingFlags.Static;
                var miTitle = bridgeType.GetMethod("GetRvDisplayTitle", flags);
                var miCol = bridgeType.GetMethod("CollectRv3DStorageContainers", flags);
                var miNot = bridgeType.GetMethod("NotifyRv3DContainerModified", flags);
                if (miTitle == null || miCol == null || miNot == null)
                    return false;

                _miRvGetDisplayTitle = miTitle;
                _miRvCollect3D = miCol;
                _miRvNotifyModified = miNot;
                _rvBridgeResolved = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static string ResolveRvTitleExternal(BasicVehicle rvVeh)
        {
            if (rvVeh == null || !EnsureRvBridgeResolved())
                return "";
            try
            {
                object ret = _miRvGetDisplayTitle.Invoke(null, new object[] { rvVeh });
                return ret as string ?? "";
            }
            catch
            {
                return "";
            }
        }

        [HideFromIl2Cpp]
        private bool CollectRv3DExternal(BasicVehicle rvVeh)
        {
            _rvTmpKeys.Clear();
            _rvTmpTitles.Clear();
            _rvTmpInvs.Clear();
            _rvTmpFridges.Clear();
            _rvTmpPowered.Clear();

            if (rvVeh == null || !EnsureRvBridgeResolved())
                return false;

            try
            {
                object ret = _miRvCollect3D.Invoke(null, new object[]
                {
                    rvVeh, _rvTmpKeys, _rvTmpTitles, _rvTmpInvs, _rvTmpFridges, _rvTmpPowered
                });
                return ret is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static bool NotifyRv3DExternal(string key)
        {
            if (string.IsNullOrEmpty(key) || !EnsureRvBridgeResolved())
                return false;
            try
            {
                object ret = _miRvNotifyModified.Invoke(null, new object[] { key });
                return ret is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        private static bool IsRvVehicleAlive(BasicVehicle v)
        {
            try
            {
                return v != null && v.vehicleData != null && v.gameObject != null && v.gameObject.activeInHierarchy;
            }
            catch
            {
                return false;
            }
        }

        [HideFromIl2Cpp]
        public bool FindTerminalNetworkForRv(
            BasicVehicle rvVeh,
            out TerrainObject anchorTerm,
            out int baseTerminalCount,
            out int connectedPoleCount)
        {
            anchorTerm = null;
            baseTerminalCount = 0;
            connectedPoleCount = 0;

            if (!IsRvVehicleAlive(rvVeh))
                return false;

            EnsureTerminalRegistry(false);
            Vector2 rvPos = rvVeh.transform.position;
            int rvZ = (int)rvVeh.ZLevel;

            // 1. 优先检查主终端直连半径（14m）
            TerrainObject bestDirect = null;
            float bestDirectDist = float.MaxValue;
            foreach (var obj in _terminalRegistry)
            {
                if (!IsTerminalAlive(obj)) continue;
                if (GetTerminalZ(obj) != rvZ) continue;
                float d = GetTerminalRangeMetric(obj.transform.position, rvPos);
                if (d <= MAX_VEHICLE_WIRE_RADIUS && d < bestDirectDist)
                {
                    bestDirectDist = d;
                    bestDirect = obj;
                }
            }

            if (bestDirect != null)
            {
                anchorTerm = bestDirect;
                if (ENABLE_ME_STORAGE_AND_FIBER)
                {
                    var terms = CollectFiberConnectedTerminalPositions(bestDirect);
                    baseTerminalCount = Mathf.Max(1, terms.Count);
                    connectedPoleCount = CountFiberPolesConnectedToTerminal(bestDirect);
                }
                else
                {
                    baseTerminalCount = 1;
                    connectedPoleCount = 0;
                }
                return true;
            }

            // 2. 检查 24m 光纤数据中继杆拓扑（车辆停在任一联网光纤杆 14m 半径内即并网）
            if (!ENABLE_ME_STORAGE_AND_FIBER || _liveFiberPoleObjs.Count == 0)
                return false;

            EnsureFiberTopologyLoadedForCurrentWorld();
            string g, curMapId, w; bool rem;
            GetCurrentWorldAndMapIdentity(out g, out curMapId, out w, out rem);

            TerrainObject bestPole = null;
            float bestPoleDist = float.MaxValue;
            for (int i = 0; i < _liveFiberPoleObjs.Count; i++)
            {
                var pole = _liveFiberPoleObjs[i];
                if (pole == null || pole.objectData == null || !IsBuiltFiberPole(pole)) continue;
                if (pole.objectData.zLayer != rvZ) continue;
                float d = GetTerminalRangeMetric(pole.transform.position, rvPos);
                if (d <= MAX_VEHICLE_WIRE_RADIUS && d < bestPoleDist)
                {
                    bestPoleDist = d;
                    bestPole = pole;
                }
            }

            if (bestPole == null)
                return false;

            string poleUid = "";
            try { poleUid = bestPole.objectData.GetProperty(1) ?? ""; } catch { poleUid = ""; }
            if (string.IsNullOrEmpty(poleUid))
                RegisterOrUpdateFiberNodeFromObject(bestPole, "", false);
            try { poleUid = bestPole.objectData.GetProperty(1) ?? ""; } catch { }

            FiberTopoNode startNode = null;
            if (!string.IsNullOrEmpty(poleUid))
                _fiberTopoNodes.TryGetValue(poleUid, out startNode);

            if (startNode == null)
            {
                Vector2 pPos = bestPole.transform.position;
                foreach (var kv in _fiberTopoNodes)
                {
                    var n = kv.Value;
                    if (n == null || n.IsBroken || n.Kind != 1 || n.ZLayer != rvZ) continue;
                    if (!string.IsNullOrEmpty(curMapId) && !string.IsNullOrEmpty(n.MapId) && n.MapId != curMapId) continue;
                    if ((n.Pos - pPos).sqrMagnitude < 1.0f)
                    {
                        startNode = n;
                        break;
                    }
                }
            }

            if (startNode == null || startNode.IsBroken)
                return false;

            var allNodes = new List<FiberTopoNode>();
            foreach (var kv in _fiberTopoNodes)
            {
                var n = kv.Value;
                if (n == null || n.IsBroken || n.ZLayer != rvZ) continue;
                if (!string.IsNullOrEmpty(curMapId) && !string.IsNullOrEmpty(n.MapId) && n.MapId != curMapId) continue;
                allNodes.Add(n);
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var q = new Queue<FiberTopoNode>();
            visited.Add(startNode.Uid);
            q.Enqueue(startNode);

            float maxDistSqr = (FIBER_LINK_MAX_DIST + 0.25f) * (FIBER_LINK_MAX_DIST + 0.25f);
            TerrainObject bestCompTerm = null;
            float bestCompDist = float.MaxValue;
            int termCount = 0;
            int poleCount = 0;

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                if (cur.Kind == 0)
                {
                    termCount++;
                    foreach (var t in _terminalRegistry)
                    {
                        if (!IsTerminalAlive(t)) continue;
                        if (GetTerminalZ(t) != rvZ) continue;
                        string tUid = GetOrAssignTerminalFiberUid(t);
                        bool match = (!string.IsNullOrEmpty(cur.Uid) && string.Equals(tUid, cur.Uid, StringComparison.Ordinal))
                            || (((Vector2)t.transform.position - cur.Pos).sqrMagnitude < 1.0f);
                        if (match)
                        {
                            float td = Vector2.Distance(t.transform.position, rvPos);
                            if (td < bestCompDist)
                            {
                                bestCompDist = td;
                                bestCompTerm = t;
                            }
                            break;
                        }
                    }
                }
                else
                {
                    poleCount++;
                }

                for (int i = 0; i < allNodes.Count; i++)
                {
                    var nxt = allNodes[i];
                    if (visited.Contains(nxt.Uid)) continue;
                    if ((cur.Pos - nxt.Pos).sqrMagnitude <= maxDistSqr)
                    {
                        visited.Add(nxt.Uid);
                        q.Enqueue(nxt);
                    }
                }
            }

            if (bestCompTerm != null)
            {
                anchorTerm = bestCompTerm;
                baseTerminalCount = Mathf.Max(1, termCount);
                connectedPoleCount = poleCount;
                return true;
            }

            return false;
        }

        [HideFromIl2Cpp]
        private int CountFiberPolesConnectedToTerminal(TerrainObject rootTerm)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER || !IsTerminalAlive(rootTerm)) return 0;
            EnsureFiberTopologyLoadedForCurrentWorld();
            string rootUid = GetOrAssignTerminalFiberUid(rootTerm);
            int rootZ = GetTerminalZ(rootTerm);
            string g, curMapId, w; bool rem;
            GetCurrentWorldAndMapIdentity(out g, out curMapId, out w, out rem);

            FiberTopoNode startNode;
            if (!_fiberTopoNodes.TryGetValue(rootUid, out startNode) || startNode == null || startNode.IsBroken)
                return 0;

            var allNodes = new List<FiberTopoNode>();
            foreach (var kv in _fiberTopoNodes)
            {
                var n = kv.Value;
                if (n == null || n.IsBroken || n.ZLayer != rootZ) continue;
                if (!string.IsNullOrEmpty(curMapId) && !string.IsNullOrEmpty(n.MapId) && n.MapId != curMapId) continue;
                allNodes.Add(n);
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var q = new Queue<FiberTopoNode>();
            visited.Add(startNode.Uid);
            q.Enqueue(startNode);
            int poleCount = 0;
            float maxDistSqr = (FIBER_LINK_MAX_DIST + 0.25f) * (FIBER_LINK_MAX_DIST + 0.25f);

            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                if (cur.Kind == 1) poleCount++;
                for (int i = 0; i < allNodes.Count; i++)
                {
                    var nxt = allNodes[i];
                    if (visited.Contains(nxt.Uid)) continue;
                    if ((cur.Pos - nxt.Pos).sqrMagnitude <= maxDistSqr)
                    {
                        visited.Add(nxt.Uid);
                        q.Enqueue(nxt);
                    }
                }
            }
            return poleCount;
        }

        [HideFromIl2Cpp]
        internal bool TryQueryRvNetworkStatusInternal(
            BasicVehicle rvVeh,
            out bool inBaseNetwork,
            out string networkLabel,
            out int baseTerminalCount,
            out int connectedPoleCount)
        {
            inBaseNetwork = FindTerminalNetworkForRv(rvVeh, out _, out baseTerminalCount, out connectedPoleCount);
            if (inBaseNetwork)
            {
#if !AE_HIDE_ME_AND_FIBER
                networkLabel = L(
                    $"已接入基地终端大网（终端 {baseTerminalCount} / 光纤杆 {connectedPoleCount}）",
                    $"已接入基地終端大網（終端 {baseTerminalCount} / 光纖桿 {connectedPoleCount}）",
                    $"Base AE Grid Linked ({baseTerminalCount} terminal / {connectedPoleCount} fiber)");
#else
                networkLabel = L(
                    $"已接入基地终端大网（终端 {baseTerminalCount}）",
                    $"已接入基地終端大網（終端 {baseTerminalCount}）",
                    $"Base AE Grid Linked ({baseTerminalCount} terminal)");
#endif
            }
            else
            {
                networkLabel = L(
                    "离线车载局域网（仅管理本车 3D 储物与后备箱）",
                    "離線車載區域網路（僅管理本車 3D 儲物與後備箱）",
                    "Offline Vehicle LAN (RV 3D Storage + Trunk Only)");
            }
            return true;
        }

        [HideFromIl2Cpp]
        public bool OpenTerminalFromRvInternal(BasicVehicle rvVeh, out string failReason)
        {
            failReason = "";
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null)
            {
                failReason = L("玩家尚未进入游戏世界！", "玩家尚未進入遊戲世界！", "Player not in world!");
                return false;
            }
            if (!IsRvVehicleAlive(rvVeh))
            {
                failReason = L("目标房车已离开当前区域！", "目標房車已離開當前區域！", "Target RV is not active!");
                return false;
            }

            float distToRv = Vector2.Distance(player.transform.position, rvVeh.transform.position);
            if (distToRv > RV_SESSION_MAX_DIST)
            {
                failReason = L(
                    $"距离房车过远（{distToRv:0.0}m），请靠近房车或进入车厢后再开启车载终端！",
                    $"距離房車過遠（{distToRv:0.0}m），請靠近房車或進入車廂後再開啟車載終端！",
                    $"Too far from RV ({distToRv:0.0}m). Move closer or enter the cabin first!");
                return false;
            }

            if (_isWiringMode) { _isWiringMode = false; _wiringTerminal = null; }
            if (_windowOpen) CloseWindowInternal(true);
            else RescueOrphanWindowItems();
            _isAirdropTerminalSession = false;
            _airdropWindowOpen = false;
            _pendingExternalWindowReopen = false;

            bool inNet = FindTerminalNetworkForRv(rvVeh, out var anchorTerm, out _, out _);
            _isRvTerminalSession = true;
            _isRvOfflineMode = !inNet || anchorTerm == null;
            _rvSessionVehicle = rvVeh;
            string rvTitle = ResolveRvTitleExternal(rvVeh);
            _rvSessionDisplayTitle = !string.IsNullOrEmpty(rvTitle) ? rvTitle : GetVehicleName(rvVeh);
            _nextRvNetProbeAt = Time.unscaledTime + 0.8f;

            if (!_isRvOfflineMode)
            {
                _currentTerminalObj = anchorTerm;
                _windowTerminal = anchorTerm;
                _lastOpenedWindowTerminal = anchorTerm;
            }
            else
            {
                _currentTerminalObj = null;
                _windowTerminal = null;
            }

            _forceRescan = true;
            ClearNumberOverrides();

            float curUiScale = GetEffectiveUiScale();
            int curCellSize = GetCurrentVanillaCellSize();
            _lastObservedWindowCellSize = curCellSize;
            bool haveFit = _fittedLayoutVer == 5 && _fittedCols > 0 && _fittedRows > 0
                && _fittedScreenW == Screen.width && _fittedScreenH == Screen.height
                && Mathf.Abs(_fittedUiScale - curUiScale) < 0.02f
                && (_fittedCellSize <= 0 || curCellSize <= 0 || _fittedCellSize == curCellSize);
            _viewCols = haveFit ? _fittedCols : Math.Min(WINDOW_BASE_COLS, _cfgMaxCols);
            _viewRows = haveFit ? _fittedRows : Math.Min(WINDOW_BASE_ROWS, _cfgMaxRows);
            _fitStage = haveFit ? 0 : 1;
            _fitWaitFrames = 0;
            _fitPasses = 0;
            _fitReopenTried = false;
            _fitResized = false;
            _fitNeedReopen = false;
            _fitLastRect = new Rect(0, 0, 0, 0);
            EnsureWindowInv();
            _windowStart = 0;
            _resetScrollViewTopPending = true;
            _windowPrevStarts.Clear();
            _pendingScroll = 0;
            _pendingScrollTop = false;
            _pendingActions.Clear();
            _searchBoxFocused = false;

            var pp = PlayerPanel.instance;
            if (pp != null) pp.OpenPanel();
            StopPlayerMovementLikeTab();

            if (!_oneShotTurretSeedDone) TryProcessOneShotTurretSeedFlag();
            if (!_oneShotMechSeedDone) TryProcessOneShotMechSeedFlag();
            bool isMultiplayerClient = (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient);
            if (!_isRvOfflineMode)
            {
                if (ENABLE_ME_STORAGE_AND_FIBER && isMultiplayerClient && Time.unscaledTime - _lastRemoteMeSyncRequestTime > 10f)
                {
                    _lastRemoteMeSyncRequestTime = Time.unscaledTime;
                    BroadcastAeNet("__AENET__:ME_SYNC_REQ");
                }
                if (isMultiplayerClient && anchorTerm != null && Time.unscaledTime - _lastRemoteBoxSnapReqTime > 2.5f)
                {
                    _lastRemoteBoxSnapReqTime = Time.unscaledTime;
                    Vector2 tPos = anchorTerm.transform.position;
                    int tZ = GetTerminalZ(anchorTerm);
                    BroadcastAeNet(string.Format(CultureInfo.InvariantCulture, "__AENET__:TERM_SNAP_REQ:{0:F1}:{1:F1}:{2}", tPos.x, tPos.y, tZ));
                }
            }

            RefreshAllData();
            if (!isMultiplayerClient)
            {
                BeginHostBatchSync();
                try
                {
                    if (_autoEmptyNestedBags)
                    {
                        int unpacked = UnpackConnectedContainersAndVehiclesCore();
                        if (unpacked > 0) RefreshAllData();
                    }
                    ConsolidateAllConnectedContainersCore(true);
                }
                finally
                {
                    EndHostBatchSync();
                }
            }
            RebuildWindow();
            if (!_isRvOfflineMode) EnqueueInitialDroneInspection();

            var lp = LootInventoryPanel.instance;
            if (lp == null)
            {
                _isRvTerminalSession = false;
                _isRvOfflineMode = false;
                _rvSessionVehicle = null;
                _rvSessionDisplayTitle = "";
                failReason = L("没找到原版箱子窗口，打开失败。", "沒找到原版箱子視窗，打開失敗。", "Container panel not found; failed to open.");
                return false;
            }

            _openingTerminalInternal = true;
            try
            {
                _pendingExternalWindowReopen = false;
                _expectExternalWindowRestore = false;
                _windowOpen = true;
                _windowRootShowing = true;
                _windowOpenFrame = Time.frameCount;
                _mouseFreeFrames = 0;
                _lastRangeUpdateTime = -10f;
                ResetLootPanelHorizontalOffset();
                lp.OpenPanel(_windowInv, BuildWindowTitle(), null);
                SyncLootTitleVisibility(lp);
                PerformSynchronousWindowFitOnOpen(lp);
            }
            catch
            {
                _windowOpen = false;
                _windowRootShowing = false;
                _isRvTerminalSession = false;
                _isRvOfflineMode = false;
                _rvSessionVehicle = null;
                _rvSessionDisplayTitle = "";
                throw;
            }
            finally
            {
                _openingTerminalInternal = false;
            }

            SetStatus(_isRvOfflineMode
                ? L($"已进入车载离线局域网：{(_rvSessionDisplayTitle)}（仅管理本车 {_connectedContainers.Count} 处储物）",
                    $"已進入車載離線區域網路：{(_rvSessionDisplayTitle)}（僅管理本車 {_connectedContainers.Count} 處儲物）",
                    $"Vehicle LAN active for {_rvSessionDisplayTitle} ({_connectedContainers.Count} onboard storage)")
                : L($"已接入基地智能终端大网（当前连入 {_connectedContainers.Count} 箱 / {_connectedVehicles.Count} 车）",
                    $"已接入基地智能終端大網（目前連入 {_connectedContainers.Count} 箱 / {_connectedVehicles.Count} 車）",
                    $"Linked to Base AE Grid ({_connectedContainers.Count} containers / {_connectedVehicles.Count} vehicles)"));
            return true;
        }

        [HideFromIl2Cpp]
        private void RefreshRvOfflineData()
        {
            if (!IsRvVehicleAlive(_rvSessionVehicle))
            {
                InvalidateItemCountSnapshot();
                return;
            }

            var seenInvPtrs = new HashSet<IntPtr>();
            var seenKeys = new HashSet<string>(StringComparer.Ordinal);
            Vector2 rvPos = _rvSessionVehicle.transform.position;
            int rvZ = (int)_rvSessionVehicle.ZLevel;
            string rvName = !string.IsNullOrEmpty(_rvSessionDisplayTitle) ? _rvSessionDisplayTitle : GetVehicleName(_rvSessionVehicle);

            // 1. 车内 3D 储物家具（冰箱 / 挂壁吊柜 / 战术枪柜）
            if (CollectRv3DExternal(_rvSessionVehicle))
            {
                for (int i = 0; i < _rvTmpKeys.Count; i++)
                {
                    var inv = _rvTmpInvs[i];
                    if (inv == null || inv.isLocked) continue;
                    if (!seenInvPtrs.Add(inv.Pointer)) continue;
                    HealZeroCountItemsInInventory(inv);
                    if (ENABLE_ME_STORAGE_AND_FIBER) EnsureStorageCell2x2GridSafetyInExternalContainer(inv, rvPos);

                    string key = _rvTmpKeys[i];
                    if (string.IsNullOrEmpty(key) || !seenKeys.Add(key)) continue;

                    string title = !string.IsNullOrEmpty(_rvTmpTitles[i]) ? _rvTmpTitles[i] : L("房车储物", "房車儲物", "RV Storage");
                    var node = new ContainerNode
                    {
                        Key = key,
                        DisplayName = title,
                        WorldPos = rvPos,
                        ZLayer = rvZ,
                        TerrainObj = null,
                        Inventory = inv,
                        DistanceToTerminal = 0.1f,
                        IsConnected = true,
                        IsRvContainer = true,
                        IsRvFridge = _rvTmpFridges[i],
                        IsRvFridgePowered = _rvTmpPowered[i],
                        IsRvTrunk = false,
                        RvVehicle = _rvSessionVehicle
                    };
                    _containerByKeyCache[key] = node;
                    _nearbyCandidateContainers.Add(node);
                    _connectedContainers.Add(node);
                }
            }

            // 2. 当前房车自身后备箱（仅写入 _connectedContainers，严禁同时加进 _connectedVehicles 防止双倍计数！）
            int vid = _rvSessionVehicle.vehicleData.vehicleId;
            if (_reusableVehicleInvs == null)
                _reusableVehicleInvs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
            else
                _reusableVehicleInvs.Clear();

            try
            {
                _rvSessionVehicle.vehicleData.CollectStorageInventories(_reusableVehicleInvs);
                int trunkIdx = 0;
                for (int k = 0; k < _reusableVehicleInvs.Count; k++)
                {
                    var vInv = _reusableVehicleInvs[k];
                    if (vInv == null || vInv.isLocked) continue;
                    if (!seenInvPtrs.Add(vInv.Pointer)) continue;
                    HealZeroCountItemsInInventory(vInv);
                    if (ENABLE_ME_STORAGE_AND_FIBER) EnsureStorageCell2x2GridSafetyInExternalContainer(vInv, rvPos);

                    string tKey = RVTRUNK_KEY_PREFIX + vid + "_" + trunkIdx;
                    trunkIdx++;
                    if (!seenKeys.Add(tKey)) continue;

                    string trunkName = trunkIdx == 1
                        ? L($"[后备箱] {rvName}", $"[後備箱] {rvName}", $"[Trunk] {rvName}")
                        : L($"[货舱#{trunkIdx}] {rvName}", $"[貨艙#{trunkIdx}] {rvName}", $"[Cargo#{trunkIdx}] {rvName}");
                    var node = new ContainerNode
                    {
                        Key = tKey,
                        DisplayName = trunkName,
                        WorldPos = rvPos,
                        ZLayer = rvZ,
                        TerrainObj = null,
                        Inventory = vInv,
                        DistanceToTerminal = 0.2f,
                        IsConnected = true,
                        IsRvContainer = false,
                        IsRvFridge = false,
                        IsRvFridgePowered = false,
                        IsRvTrunk = true,
                        RvVehicle = _rvSessionVehicle
                    };
                    _containerByKeyCache[tKey] = node;
                    _nearbyCandidateContainers.Add(node);
                    _connectedContainers.Add(node);
                }

                if (trunkIdx == 0 && _rvSessionVehicle.vehicleData.inventoryData != null)
                {
                    var vInv = _rvSessionVehicle.vehicleData.inventoryData;
                    if (!vInv.isLocked && seenInvPtrs.Add(vInv.Pointer))
                    {
                        HealZeroCountItemsInInventory(vInv);
                        if (ENABLE_ME_STORAGE_AND_FIBER) EnsureStorageCell2x2GridSafetyInExternalContainer(vInv, rvPos);
                        string tKey = RVTRUNK_KEY_PREFIX + vid + "_0";
                        if (seenKeys.Add(tKey))
                        {
                            var node = new ContainerNode
                            {
                                Key = tKey,
                                DisplayName = L($"[后备箱] {rvName}", $"[後備箱] {rvName}", $"[Trunk] {rvName}"),
                                WorldPos = rvPos,
                                ZLayer = rvZ,
                                TerrainObj = null,
                                Inventory = vInv,
                                DistanceToTerminal = 0.2f,
                                IsConnected = true,
                                IsRvContainer = false,
                                IsRvFridge = false,
                                IsRvFridgePowered = false,
                                IsRvTrunk = true,
                                RvVehicle = _rvSessionVehicle
                            };
                            _containerByKeyCache[tKey] = node;
                            _nearbyCandidateContainers.Add(node);
                            _connectedContainers.Add(node);
                        }
                    }
                }
            }
            catch { }
            finally
            {
                try { _reusableVehicleInvs.Clear(); } catch { }
            }

            InvalidateItemCountSnapshot();
        }

        [HideFromIl2Cpp]
        private void AppendRv3DContainersForVehicle(
            BasicVehicle v,
            Vector2 anchorPos,
            HashSet<IntPtr> seenInvPtrs,
            HashSet<string> seenKeys,
            List<ContainerNode> outNearby,
            List<ContainerNode> outConnected)
        {
            if (!IsRvVehicleAlive(v) || !CollectRv3DExternal(v))
                return;

            Vector2 rvPos = v.transform.position;
            int rvZ = (int)v.ZLevel;
            float baseDist = Vector2.Distance(anchorPos, rvPos);
            string rvTitle = ResolveRvTitleExternal(v);

            for (int i = 0; i < _rvTmpKeys.Count; i++)
            {
                var inv = _rvTmpInvs[i];
                if (inv == null || inv.isLocked) continue;
                if (!seenInvPtrs.Add(inv.Pointer)) continue;
                HealZeroCountItemsInInventory(inv);
                if (ENABLE_ME_STORAGE_AND_FIBER) EnsureStorageCell2x2GridSafetyInExternalContainer(inv, rvPos);

                string key = _rvTmpKeys[i];
                if (string.IsNullOrEmpty(key) || !seenKeys.Add(key)) continue;

                string furnTitle = !string.IsNullOrEmpty(_rvTmpTitles[i]) ? _rvTmpTitles[i] : L("房车储物", "房車儲物", "RV Storage");
                string display = string.IsNullOrEmpty(rvTitle) ? furnTitle : $"[{rvTitle}] {furnTitle}";
                var node = new ContainerNode
                {
                    Key = key,
                    DisplayName = display,
                    WorldPos = rvPos,
                    ZLayer = rvZ,
                    TerrainObj = null,
                    Inventory = inv,
                    DistanceToTerminal = baseDist + 0.05f * (i + 1),
                    IsConnected = !_disconnectedContainerKeys.Contains(key),
                    IsRvContainer = true,
                    IsRvFridge = _rvTmpFridges[i],
                    IsRvFridgePowered = _rvTmpPowered[i],
                    IsRvTrunk = false,
                    RvVehicle = v
                };
                _containerByKeyCache[key] = node;
                outNearby.Add(node);
                if (node.IsConnected) outConnected.Add(node);
            }
        }

        [HideFromIl2Cpp]
        private bool TryFindConnectedContainerByInv(InventoryData inv, out ContainerNode matched)
        {
            matched = null;
            if (inv == null) return false;
            IntPtr ptr = inv.Pointer;
            for (int i = 0; i < _connectedContainers.Count; i++)
            {
                var c = _connectedContainers[i];
                if (c != null && c.Inventory != null && c.Inventory.Pointer == ptr)
                {
                    matched = c;
                    return true;
                }
            }
            for (int i = 0; i < _nearbyCandidateContainers.Count; i++)
            {
                var c = _nearbyCandidateContainers[i];
                if (c != null && c.Inventory != null && c.Inventory.Pointer == ptr)
                {
                    matched = c;
                    return true;
                }
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void NotifyRvDirectInventoryModifiedIfMatched(InventoryData directInv, ref BasicVehicle vehicle)
        {
            if (directInv == null) return;
            if (!TryFindConnectedContainerByInv(directInv, out var cNode) || cNode == null)
                return;

            if (cNode.IsRvContainer && !string.IsNullOrEmpty(cNode.Key))
            {
                NotifyRv3DExternal(cNode.Key);
            }
            else if (cNode.IsRvTrunk && vehicle == null && cNode.RvVehicle != null)
            {
                vehicle = cNode.RvVehicle;
            }
        }

        [HideFromIl2Cpp]
        private void NotifyRvContainerNodeModified(ContainerNode cNode)
        {
            if (cNode == null) return;
            if (cNode.IsRvContainer && !string.IsNullOrEmpty(cNode.Key))
            {
                NotifyRv3DExternal(cNode.Key);
            }
            else if (cNode.IsRvTrunk && cNode.RvVehicle != null)
            {
                try
                {
                    if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient && NetVehicleSync.instance != null)
                        NetVehicleSync.instance.ClientUploadVehicleData(true);
                }
                catch { }
            }
        }

        [HideFromIl2Cpp]
        private void FlushAllActiveRvContainers()
        {
            bool hasRv3d = false;
            bool hasRvTrunk = false;
            for (int i = 0; i < _connectedContainers.Count; i++)
            {
                var c = _connectedContainers[i];
                if (c == null) continue;
                if (c.IsRvContainer) hasRv3d = true;
                if (c.IsRvTrunk) hasRvTrunk = true;
            }
            if (_isRvTerminalSession) hasRv3d = true;

            if (hasRv3d)
                NotifyRv3DExternal("RV3D_FLUSH_ALL");

            if (hasRvTrunk)
            {
                try
                {
                    if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient && NetVehicleSync.instance != null)
                        NetVehicleSync.instance.ClientUploadVehicleData(true);
                }
                catch { }
            }
        }
    }
}
