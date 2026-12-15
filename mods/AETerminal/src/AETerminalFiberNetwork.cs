using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using ZedZone.Net;

namespace AETerminal
{
#if !AE_HIDE_ME_AND_FIBER
    public static partial class AETerminalPatches
    {
        // 防路过游荡丧尸无端啃打野外光纤中继杆：仅在爆炸/车祸/交火等非普通挠咬时受损
        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnHit), new Type[] { typeof(float), typeof(Vector2), typeof(Vector3), typeof(float), typeof(int) })]
        [HarmonyPrefix]
        public static void OnFiberPoleReduceWildZombieChipDamagePrefix(TerrainObject __instance, ref float __0)
        {
            try
            {
                if (__instance != null && AETerminalManager.IsFiberPoleObject(__instance))
                {
                    // 单发小爪挠（<=18伤害）降低为极轻微刮擦；爆炸/重击/载具碰撞正常生效
                    if (__0 > 0f && __0 <= 18f) __0 *= 0.15f;
                }
            }
            catch { }
        }
    }
#endif

    public partial class AETerminalManager : MonoBehaviour
    {
        // ==========================================
        // 光纤数据中继杆 (889530) · 24m 跨基地并网 · 断缆告警与残骸虚影一键抢修
        // ==========================================
        public const float FIBER_LINK_MAX_DIST = 24.0f;

        internal struct AnchorPosZ
        {
            public string Uid;
            public Vector2 Pos;
            public int ZLayer;
        }

        internal sealed class FiberTopoNode
        {
            public string Uid = "";
            public int Kind = 0; // 0=Terminal, 1=FiberPole
            public Vector2 Pos = Vector2.zero;
            public int ZLayer = 0;
            public string MapId = "";
            public string Alias = "";
            public bool IsBroken = false;
        }

        private readonly Dictionary<string, FiberTopoNode> _fiberTopoNodes = new Dictionary<string, FiberTopoNode>(StringComparer.Ordinal);
        private readonly List<TerrainObject> _liveFiberPoleObjs = new List<TerrainObject>();
        private readonly Dictionary<IntPtr, int> _fiberPoleInteractLangByPtr = new Dictionary<IntPtr, int>();
        private readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _fiberPoleInspectActionsByPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _fiberPoleDismantleActionsByPtr = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private readonly List<LineRenderer> _fiberWirePool = new List<LineRenderer>();

        private bool _fiberTopoDirty = false;
        private float _fiberTopoLastDirtyTime = -100f;
        private string _fiberTopoLoadedSaveKey = "";
        private float _lastFiberWireRefreshTime = -10f;

        // 断缆追踪导航 & 残骸虚影抢修
        private string _trackedBrokenPoleUid = "";
        private GameObject _brokenGhostGo = null;
        private SpriteRenderer _brokenGhostSr = null;
        private bool _fiberWindowOpen = false;
        private Rect _fiberWindowRect = new Rect(0, 0, 620f, 470f);
        private int _fiberBrokenListPage = 0;
        private float _lastQuickRepairHintTime = -10f;

        // 联机分片发送/接收队列（用于 ME_SYNC 与 FB_SYNC）
        private readonly Queue<string> _outgoingMeFiberNetQueue = new Queue<string>();
        private float _nextMeFiberSendAt = -10f;
        private sealed class PendingMeChunkBuf
        {
            public int Total;
            public string[] Chunks;
            public int Received;
            public float CreatedAt;
        }
        private readonly Dictionary<string, PendingMeChunkBuf> _incomingMeChunks = new Dictionary<string, PendingMeChunkBuf>();
        private int _meNetChunkSeq = 0;

        [HideFromIl2Cpp]
        public string GetOrAssignTerminalFiberUid(TerrainObject termObj)
        {
            if (termObj == null || termObj.objectData == null) return "";
            string uid = "";
            try { uid = termObj.objectData.GetProperty(1); } catch { uid = ""; }
            if (string.IsNullOrEmpty(uid))
            {
                uid = "TRM_" + GetTerrainObjectKey(termObj).Replace(":", "_");
                try { termObj.objectData.SetProperty(1, uid); } catch { }
            }
            return uid;
        }

        [HideFromIl2Cpp]
        public void RegisterOrUpdateFiberNodeFromObject(TerrainObject obj, string uidOverride, bool isTerminal)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (obj == null || obj.objectData == null) return;
            if (isTerminal ? !IsBuiltAeTerminal(obj) : !IsBuiltFiberPole(obj)) return;
            EnsureFiberTopologyLoadedForCurrentWorld();

            string uid = !string.IsNullOrEmpty(uidOverride) ? uidOverride : (isTerminal ? GetOrAssignTerminalFiberUid(obj) : (obj.objectData.GetProperty(1) ?? ""));
            if (string.IsNullOrEmpty(uid)) return;

            if (!isTerminal)
            {
                bool found = false;
                for (int i = 0; i < _liveFiberPoleObjs.Count; i++)
                {
                    if (_liveFiberPoleObjs[i] != null && _liveFiberPoleObjs[i].Pointer == obj.Pointer)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found) _liveFiberPoleObjs.Add(obj);
            }

            string g, mid, w; bool rem;
            GetCurrentWorldAndMapIdentity(out g, out mid, out w, out rem);

            FiberTopoNode node;
            if (!_fiberTopoNodes.TryGetValue(uid, out node) || node == null)
            {
                node = new FiberTopoNode
                {
                    Uid = uid,
                    Kind = isTerminal ? 0 : 1,
                    MapId = mid ?? "",
                    Alias = isTerminal ? L("智能终端", "智能終端", "Terminal") : L("光纤中继杆", "光纖中繼杆", "Fiber Pole")
                };
                _fiberTopoNodes[uid] = node;
            }
            node.Pos = obj.transform.position;
            node.ZLayer = obj.objectData.zLayer;
            node.IsBroken = false;
            if (_trackedBrokenPoleUid == uid) _trackedBrokenPoleUid = "";

            MarkFiberTopoDirty();
            BroadcastFiberTopoIfHost();
        }

        [HideFromIl2Cpp]
        public void OnFiberPoleDestroyedUnexpectedly(TerrainObject obj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (obj == null || obj.objectData == null) return;
            EnsureFiberTopologyLoadedForCurrentWorld();
            string uid = obj.objectData.GetProperty(1);
            if (string.IsNullOrEmpty(uid)) return;

            FiberTopoNode node;
            if (_fiberTopoNodes.TryGetValue(uid, out node) && node != null)
            {
                node.IsBroken = true;
                node.Pos = obj.transform.position;
                node.ZLayer = obj.objectData.zLayer;
                MarkFiberTopoDirty();

                if (string.IsNullOrEmpty(_trackedBrokenPoleUid))
                    _trackedBrokenPoleUid = uid;

                var p = GameController.instance?.playerCharacter;
                string dirDesc = p != null ? FormatCompassDirAndDist(p.transform.position, node.Pos) : string.Format("({0:F0},{1:F0})", node.Pos.x, node.Pos.y);
                string alert = L(
                    $"【光纤网络中断】位于{dirDesc}的中继杆已损毁！打开终端点【光纤网】可导航原位抢修！",
                    $"【光纖網路中斷】位於{dirDesc}的中繼杆已損毀！打開終端點【光纖網】可導航原位搶修！",
                    $"[Fiber Outage] Relay pole destroyed ({dirDesc})! Open [Fiber Net] in Terminal to navigate & repair!"
                );
                ShowToast(alert, 5.0f);
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isHost)
                {
                    BroadcastAeNet(string.Format(CultureInfo.InvariantCulture, "__AENET__:FB_BRK:{0}:{1:F1}:{2:F1}:{3}", uid, node.Pos.x, node.Pos.y, node.ZLayer));
                    BroadcastFiberTopoIfHost();
                }
            }
            _liveFiberPoleObjs.Remove(obj);
            _forceRescan = true;
            InvalidateItemCountSnapshot();
        }

        [HideFromIl2Cpp]
        public void OnTerminalRemovedFromFiberTopology(TerrainObject termObj)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (termObj == null || termObj.objectData == null) return;
            EnsureFiberTopologyLoadedForCurrentWorld();
            string uid = termObj.objectData.GetProperty(1);
            if (!string.IsNullOrEmpty(uid) && _fiberTopoNodes.Remove(uid))
            {
                MarkFiberTopoDirty();
                BroadcastFiberTopoIfHost();
            }
        }

        [HideFromIl2Cpp]
        public void DismantleFiberPoleSafely(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || !IsBuiltFiberPole(obj)) return;
            try
            {
                string uid = obj.objectData.GetProperty(1);
                if (!string.IsNullOrEmpty(uid))
                {
                    _fiberTopoNodes.Remove(uid);
                    if (_trackedBrokenPoleUid == uid) _trackedBrokenPoleUid = "";
                    MarkFiberTopoDirty();
                    SaveFiberTopologyNow();
                    BroadcastFiberTopoIfHost();
                }

                var p = GameController.instance?.playerCharacter;
                var attr = AeFiberPoleAttr;
                if (attr != null && attr.recipeData != null && attr.recipeData.recipeItems != null && p != null)
                {
                    for (int i = 0; i < attr.recipeData.recipeItems.Count; i++)
                    {
                        var ri = attr.recipeData.recipeItems[i];
                        if (ri != null && ri.itemId >= 0 && ri.itemNumber > 0)
                            GiveOrDropItemToPlayer(p, CreateItemCountSafe(ri.itemId, ri.itemNumber), obj.transform.position);
                    }
                }

                _liveFiberPoleObjs.Remove(obj);
                try { obj.objectData.SetProperty(0, ""); } catch { }
                try { obj.DestroyTerrainObject(Vector2.zero, 0); } catch { try { obj.gameObject.SetActive(false); } catch { } }
                ShowToast(L(
                    "已安全拆除【光纤数据中继杆】，材料已返还（未触发断缆告警）。",
                    "已安全拆除【光纖數據中繼杆】，材料已返還。",
                    "Safely dismantled Fiber Relay Pole and refunded materials."
                ), 2.8f);
                _forceRescan = true;
                RefreshAllData();
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private List<AnchorPosZ> CollectFiberConnectedTerminalPositions(TerrainObject rootTerm)
        {
            var outList = new List<AnchorPosZ>();
            EnsureFiberTopologyLoadedForCurrentWorld();

            if (!IsTerminalAlive(rootTerm)) return outList;
            string rootUid = GetOrAssignTerminalFiberUid(rootTerm);
            Vector2 rootPos = rootTerm.transform.position;
            int rootZ = GetTerminalZ(rootTerm);
            RegisterOrUpdateFiberNodeFromObject(rootTerm, rootUid, true);

            // BFS 拓扑搜索所有同层连通节点（彻底无视中间几十根杆子或远端基地区块是否卸载！）
            var allNodes = new List<FiberTopoNode>();
            string curMapId = "";
            string g, w; bool rem;
            GetCurrentWorldAndMapIdentity(out g, out curMapId, out w, out rem);

            foreach (var kv in _fiberTopoNodes)
            {
                var n = kv.Value;
                if (n == null || n.IsBroken || n.ZLayer != rootZ) continue;
                if (!string.IsNullOrEmpty(curMapId) && !string.IsNullOrEmpty(n.MapId) && n.MapId != curMapId) continue;
                allNodes.Add(n);
            }

            var visited = new HashSet<string>(StringComparer.Ordinal);
            var q = new Queue<FiberTopoNode>();

            FiberTopoNode startNode;
            if (_fiberTopoNodes.TryGetValue(rootUid, out startNode) && startNode != null)
            {
                visited.Add(startNode.Uid);
                q.Enqueue(startNode);
            }
            outList.Add(new AnchorPosZ { Uid = rootUid, Pos = rootPos, ZLayer = rootZ });

            float maxDistSqr = (FIBER_LINK_MAX_DIST + 0.25f) * (FIBER_LINK_MAX_DIST + 0.25f);
            while (q.Count > 0)
            {
                var cur = q.Dequeue();
                for (int i = 0; i < allNodes.Count; i++)
                {
                    var nxt = allNodes[i];
                    if (visited.Contains(nxt.Uid)) continue;
                    if ((cur.Pos - nxt.Pos).sqrMagnitude <= maxDistSqr)
                    {
                        visited.Add(nxt.Uid);
                        q.Enqueue(nxt);
                        if (nxt.Kind == 0 && nxt.Uid != rootUid)
                        {
                            outList.Add(new AnchorPosZ { Uid = nxt.Uid, Pos = nxt.Pos, ZLayer = nxt.ZLayer });
                        }
                    }
                }
            }

            return outList;
        }

        [HideFromIl2Cpp]
        public bool TryInjectFiberConnectedVanillaContainers(
            TerrainObject rootTerm,
            HashSet<IntPtr> seenInvPtrs,
            HashSet<string> seenKeys,
            List<ContainerNode> outNearbyCandidates,
            List<ContainerNode> outConnected,
            out int remoteConnectedTerminals,
            out int remoteLoadedBoxes,
            out int remoteSleepingTerminals)
        {
            remoteConnectedTerminals = 0;
            remoteLoadedBoxes = 0;
            remoteSleepingTerminals = 0;
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;

            var anchors = CollectFiberConnectedTerminalPositions(rootTerm);
            if (anchors.Count <= 1) return false;
            remoteConnectedTerminals = anchors.Count - 1;

            var allObjs = _storageObjCache;
            for (int a = 1; a < anchors.Count; a++)
            {
                var anc = anchors[a];
                int boxesFoundNearThis = 0;
                if (allObjs != null)
                {
                    for (int i = 0; i < allObjs.Count; i++)
                    {
                        var obj = allObjs[i];
                        if (obj == null || obj.objectData == null || obj.objectData.zLayer != anc.ZLayer) continue;
                        if (GetTerminalRangeMetric(anc.Pos, obj.transform.position) > MAX_CONTAINER_WIRE_RADIUS) continue;
                        if (!IsStorageContainer(obj)) continue;

                        var inv = ResolveContainerInventory(obj);
                        if (inv == null || inv.isLocked) continue;
                        if (!seenInvPtrs.Add(inv.Pointer)) continue;
                        HealZeroCountItemsInInventory(inv);

                        string key = GetTerrainObjectKey(obj);
                        if (!seenKeys.Add(key)) continue;

                        boxesFoundNearThis++;
                        remoteLoadedBoxes++;
                        var node = new ContainerNode
                        {
                            Key = key,
                            DisplayName = "[光纤] " + GetTerrainObjectName(obj),
                            WorldPos = obj.transform.position,
                            ZLayer = obj.objectData.zLayer,
                            TerrainObj = obj,
                            Inventory = inv,
                            DistanceToTerminal = Vector2.Distance(anc.Pos, obj.transform.position) + 100f,
                            IsConnected = !_disconnectedContainerKeys.Contains(key)
                        };
                        _containerByKeyCache[key] = node;
                        outNearbyCandidates.Add(node);
                        if (node.IsConnected) outConnected.Add(node);
                    }
                }
                if (boxesFoundNearThis == 0)
                    remoteSleepingTerminals++;
            }
            return true;
        }

        // ==========================================
        // 光纤缆线视觉渲染 + 残骸虚影与一键原地抢修
        // ==========================================
        [HideFromIl2Cpp]
        private void MaintainFiberNetworkTick(HumanCharacterController p)
        {
            FlushOutgoingMeFiberNetQueue();

            if (Time.unscaledTime - _lastFiberWireRefreshTime >= 0.40f)
            {
                _lastFiberWireRefreshTime = Time.unscaledTime;
                RefreshVisibleFiberWires(p);
                RefreshTrackedBrokenPoleGhost(p);
            }

            // 站在损坏光纤杆残骸虚影旁按 F 键直接原地修复！
            if (!string.IsNullOrEmpty(_trackedBrokenPoleUid) &&
                _fiberTopoNodes.TryGetValue(_trackedBrokenPoleUid, out var bNode) &&
                bNode != null && bNode.IsBroken &&
                !HasAnyActiveModUIShield() &&
                !_cachedLootPanelActive && !_cachedPlayerInvPanelActive)
            {
                float d = Vector2.Distance(p.transform.position, bNode.Pos);
                if (d <= 3.8f && (p.characterData?.zLevel ?? 0) == bNode.ZLayer)
                {
                    if (Time.unscaledTime - _lastQuickRepairHintTime > 3.2f)
                    {
                        _lastQuickRepairHintTime = Time.unscaledTime;
                        ShowToast(L(
                            "站在断缆残骸旁！按 [F] 消耗材料即可一键原位抢修此光纤中继杆！",
                            "站在斷纜殘骸旁！按 [F] 消耗材料即可一鍵原位搶修此光纖中繼杆！",
                            "Near broken Fiber Pole ghost! Press [F] to repair in-place using pole materials!"
                        ), 2.5f);
                    }
                    bool pressedInteract = false;
                    try
                    {
                        string ik = GameConfigs.terrainObjectInteractKey;
                        if (!string.IsNullOrEmpty(ik) && GameInputManager.GetButtonDown(ik)) pressedInteract = true;
                    }
                    catch { }
                    if (!pressedInteract && Input.GetKeyDown(KeyCode.F)) pressedInteract = true;
                    if (pressedInteract)
                    {
                        TryRepairBrokenFiberPoleInPlace(_trackedBrokenPoleUid);
                    }
                }
            }
        }

        [HideFromIl2Cpp]
        private void RefreshVisibleFiberWires(HumanCharacterController p)
        {
            bool hide = _hideSensorWires || p == null || p.characterData == null;
            if (hide)
            {
                for (int i = 0; i < _fiberWirePool.Count; i++)
                    if (_fiberWirePool[i] != null && _fiberWirePool[i].gameObject.activeSelf) _fiberWirePool[i].gameObject.SetActive(false);
                return;
            }

            Vector2 pPos = p.transform.position;
            int pZ = p.characterData.zLevel;
            var nearNodes = new List<FiberTopoNode>();
            foreach (var kv in _fiberTopoNodes)
            {
                var n = kv.Value;
                if (n == null || n.IsBroken || n.ZLayer != pZ) continue;
                if ((n.Pos - pPos).sqrMagnitude <= 46f * 46f)
                    nearNodes.Add(n);
            }

            int used = 0;
            float maxSqr = (FIBER_LINK_MAX_DIST + 0.25f) * (FIBER_LINK_MAX_DIST + 0.25f);
            for (int i = 0; i < nearNodes.Count; i++)
            {
                for (int j = i + 1; j < nearNodes.Count; j++)
                {
                    if ((nearNodes[i].Pos - nearNodes[j].Pos).sqrMagnitude > maxSqr) continue;
                    // At least one must be a Fiber Pole (or pole-pole / pole-terminal); terminal-terminal direct optical link only draws when at least one pole exists or close fiber link
                    if (nearNodes[i].Kind == 0 && nearNodes[j].Kind == 0) continue;

                    var lr = GetOrCreateFiberWireLineRenderer(used++);
                    if (!lr.gameObject.activeSelf) lr.gameObject.SetActive(true);
                    float yOffA = nearNodes[i].Kind == 1 ? 3.15f : 1.85f;
                    float yOffB = nearNodes[j].Kind == 1 ? 3.15f : 1.85f;
                    lr.SetPosition(0, new Vector3(nearNodes[i].Pos.x, nearNodes[i].Pos.y + yOffA, 0f));
                    lr.SetPosition(1, new Vector3(nearNodes[j].Pos.x, nearNodes[j].Pos.y + yOffB, 0f));
                }
            }
            for (int k = used; k < _fiberWirePool.Count; k++)
            {
                if (_fiberWirePool[k] != null && _fiberWirePool[k].gameObject.activeSelf)
                    _fiberWirePool[k].gameObject.SetActive(false);
            }
        }

        [HideFromIl2Cpp]
        private LineRenderer GetOrCreateFiberWireLineRenderer(int idx)
        {
            while (_fiberWirePool.Count <= idx)
            {
                var go = new GameObject("AE_FiberWire_" + _fiberWirePool.Count);
                go.hideFlags = HideFlags.HideAndDontSave;
                var lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.positionCount = 2;
                lr.startWidth = 0.048f;
                lr.endWidth = 0.048f;
                var mat = new Material(Shader.Find("Sprites/Default"));
                mat.hideFlags = HideFlags.HideAndDontSave;
                lr.material = mat;
                _pinnedAirdropAssets.Add(mat);
                lr.startColor = new Color(0.22f, 0.88f, 0.96f, 0.82f);
                lr.endColor = new Color(0.22f, 0.88f, 0.96f, 0.82f);
                lr.sortingOrder = 10;
                _fiberWirePool.Add(lr);
            }
            return _fiberWirePool[idx];
        }

        [HideFromIl2Cpp]
        private void RefreshTrackedBrokenPoleGhost(HumanCharacterController p)
        {
            FiberTopoNode bNode = null;
            if (!string.IsNullOrEmpty(_trackedBrokenPoleUid))
                _fiberTopoNodes.TryGetValue(_trackedBrokenPoleUid, out bNode);

            bool showGhost = p != null && p.characterData != null && bNode != null && bNode.IsBroken &&
                             bNode.ZLayer == p.characterData.zLevel &&
                             (bNode.Pos - (Vector2)p.transform.position).sqrMagnitude <= 18f * 18f;

            if (!showGhost)
            {
                if (_brokenGhostGo != null && _brokenGhostGo.activeSelf) _brokenGhostGo.SetActive(false);
                return;
            }

            EnsureStorageAndFiberSpritesLoaded();
            if (_brokenGhostGo == null)
            {
                _brokenGhostGo = new GameObject("AE_BrokenFiberPoleGhost");
                _brokenGhostGo.hideFlags = HideFlags.HideAndDontSave;
                _brokenGhostSr = _brokenGhostGo.AddComponent<SpriteRenderer>();
                _brokenGhostSr.sprite = GetFiberPoleSprite(true) ?? GetFiberPoleSprite(false);
                _brokenGhostSr.sortingOrder = 12;
            }
            if (!_brokenGhostGo.activeSelf) _brokenGhostGo.SetActive(true);
            _brokenGhostGo.transform.position = new Vector3(bNode.Pos.x, bNode.Pos.y, 0f);
            float pulse = 0.45f + 0.30f * Mathf.Sin(Time.unscaledTime * 5f);
            if (_brokenGhostSr != null) _brokenGhostSr.color = new Color(1.0f, 0.36f, 0.25f, pulse);
        }

        [HideFromIl2Cpp]
        private void TryRepairBrokenFiberPoleInPlace(string brokenUid)
        {
            if (string.IsNullOrEmpty(brokenUid) || !_fiberTopoNodes.TryGetValue(brokenUid, out var bNode) || bNode == null || !bNode.IsBroken)
                return;

            var p = GameController.instance?.playerCharacter;
            var gc = GameController.instance;
            if (p == null || gc == null) return;

            EnsureMeAndFiberBuildingsInjectedImmediate();
            var attr = AeFiberPoleAttr;
            if (attr != null && attr.recipeData != null && attr.recipeData.recipeItems != null)
            {
                for (int i = 0; i < attr.recipeData.recipeItems.Count; i++)
                {
                    var ri = attr.recipeData.recipeItems[i];
                    if (ri == null || ri.itemId < 0) continue;
                    int need = Mathf.CeilToInt(ri.itemNumber);
                    int have = Mathf.FloorToInt(p.GetTotalItemNumberByID(ri.itemId));
                    if (have < need)
                    {
                        var ia = ItemManager.instance?.GetItemAttrById(ri.itemId);
                        string nm = ia != null ? (ia.ItemName ?? ia.itemName) : ("#" + ri.itemId);
                        ShowToast(L(
                            $"原位修复材料不足：缺少【{nm}】x{need - have}",
                            $"原位修復材料不足：缺少【{nm}】x{need - have}",
                            $"Missing repair mats: {nm} x{need - have}"
                        ), 2.8f);
                        return;
                    }
                }
                for (int i = 0; i < attr.recipeData.recipeItems.Count; i++)
                {
                    var ri = attr.recipeData.recipeItems[i];
                    if (ri != null && ri.itemId >= 0 && ri.itemNumber > 0)
                        p.RemoveItemsFromCharacter(ri.itemId, ri.itemNumber);
                }
            }

            try
            {
                var spawned = gc.BuildTerrainObject(CUSTOM_FIBER_POLE_ATTR_ID);
                if (spawned != null && spawned.objectData != null)
                {
                    spawned.transform.position = new Vector3(bNode.Pos.x, bNode.Pos.y, 0f);
                    spawned.objectData.zLayer = (sbyte)bNode.ZLayer;
                    spawned.objectData.craftFinishFlag = true;
                    spawned.objectData.isPlayerBuilt = true;
                    spawned.objectData.SetProperty(0, PROP_AE_FIBER_POLE_TAG);
                    spawned.objectData.SetProperty(1, bNode.Uid);
                    spawned.PlaceTerrainObjectWithoutCheck();
                    OnMeOrFiberBuildFinishedOrInitialized(spawned, true);
                }
            }
            catch { }

            bNode.IsBroken = false;
            _trackedBrokenPoleUid = "";
            MarkFiberTopoDirty();
            SaveFiberTopologyNow();
            BroadcastFiberTopoIfHost();
            _forceRescan = true;
            RefreshAllData();
            PlayUiSfx(AudioController.instance?.buttonClickAudioClip);
            ShowToast(L(
                "光纤数据中继杆原位修复成功！青色数据光纤已重新连通！",
                "光纖數據中繼杆原位修復成功！青色數據光纖已重新連通！",
                "Fiber Relay Pole repaired in-place! Network connection restored!"
            ), 3.0f);
        }

        [HideFromIl2Cpp]
        private static string FormatCompassDirAndDist(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            float dist = d.magnitude;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            string dir;
            if (ang >= -22.5f && ang < 22.5f) dir = L("东方", "東方", "E");
            else if (ang >= 22.5f && ang < 67.5f) dir = L("东北方", "東北方", "NE");
            else if (ang >= 67.5f && ang < 112.5f) dir = L("北方", "北方", "N");
            else if (ang >= 112.5f && ang < 157.5f) dir = L("西北方", "西北方", "NW");
            else if (ang >= 157.5f || ang < -157.5f) dir = L("西方", "西方", "W");
            else if (ang >= -157.5f && ang < -112.5f) dir = L("西南方", "西南方", "SW");
            else if (ang >= -112.5f && ang < -67.5f) dir = L("南方", "南方", "S");
            else dir = L("东南方", "東南方", "SE");
            return string.Format("{0} {1:F0}m", dir, dist);
        }

        [HideFromIl2Cpp]
        private static string GetScreenArrowGlyph(Vector2 from, Vector2 to)
        {
            Vector2 d = to - from;
            float ang = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            if (ang >= -22.5f && ang < 22.5f) return "->";
            if (ang >= 22.5f && ang < 67.5f) return "^>";
            if (ang >= 67.5f && ang < 112.5f) return "^";
            if (ang >= 112.5f && ang < 157.5f) return "<^";
            if (ang >= 157.5f || ang < -157.5f) return "<-";
            if (ang >= -157.5f && ang < -112.5f) return "<v";
            if (ang >= -112.5f && ang < -67.5f) return "v";
            return "v>";
        }

        // ==========================================
        // 屏幕边缘断缆抢修导航箭头 & 光纤网诊断面板
        // ==========================================
        [HideFromIl2Cpp]
        private void DrawFiberHudAndWindow()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            // 1) 屏幕边缘断缆追踪导航提示（零 GUI.DrawTexture 危险调用）
            if (!string.IsNullOrEmpty(_trackedBrokenPoleUid) &&
                _fiberTopoNodes.TryGetValue(_trackedBrokenPoleUid, out var bNode) &&
                bNode != null && bNode.IsBroken)
            {
                var p = GameController.instance?.playerCharacter;
                if (p != null)
                {
                    Vector2 pPos = p.transform.position;
                    Vector2 dir = (bNode.Pos - pPos);
                    float dist = dir.magnitude;
                    float s = GetEffectiveUiScale();
                    float marginX = Mathf.Round(130f * s);
                    float marginY = Mathf.Round(90f * s);
                    Vector2 norm = dist > 0.1f ? dir / dist : Vector2.right;
                    float navX = Screen.width * 0.5f + norm.x * (Screen.width * 0.5f - marginX);
                    float navY = Screen.height * 0.5f - norm.y * (Screen.height * 0.5f - marginY);
                    float bw = Mathf.Round(176f * s);
                    float bh = Mathf.Round(30f * s);
                    Rect navRect = new Rect(
                        Mathf.Clamp(navX - bw * 0.5f, 12f, Screen.width - bw - 12f),
                        Mathf.Clamp(navY - bh * 0.5f, 12f, Screen.height - bh - 12f),
                        bw, bh);
                    GUI.Box(navRect, "", _boxStyle);
                    string arrow = GetScreenArrowGlyph(pPos, bNode.Pos);
                    string navTxt = L(
                        $"<color=#F97316>[{arrow} 断缆点 {dist:F0}m]</color>",
                        $"<color=#F97316>[{arrow} 斷纜點 {dist:F0}m]</color>",
                        $"<color=#F97316>[{arrow} Pole {dist:F0}m]</color>"
                    );
                    GUI.Label(new Rect(navRect.x + 8f, navRect.y + 4f, navRect.width - 16f, navRect.height - 8f), navTxt, _labelStyle);
                }
            }

            if (!_fiberWindowOpen) return;

            float sc = GetEffectiveUiScale();
            float w = Mathf.Min(Mathf.Round(620f * sc), Screen.width - 24f);
            float h = Mathf.Min(Mathf.Round(470f * sc), Screen.height - 24f);
            float x = Mathf.Round((Screen.width - w) * 0.5f);
            float y = Mathf.Round((Screen.height - h) * 0.5f);
            Rect r = new Rect(x, y, w, h);
            _fiberWindowRect = r;
            GUI.Box(r, "", _boxStyle);

            float hdrH = Mathf.Round(34f * sc);
            if (_headerBoxStyle != null) GUI.Box(new Rect(x, y, w, hdrH), "", _headerBoxStyle);
            float closeW = Mathf.Round(28f * sc);
            GUI.Label(new Rect(x + Mathf.Round(12f * sc), y + Mathf.Round(6f * sc), w - closeW - 24f, Mathf.Round(24f * sc)),
                L("光纤数据网络诊断与抢修   <color=#9CA3AF>Esc / Tab 关闭</color>",
                  "光纖數據網路診斷與搶修   <color=#9CA3AF>Esc / Tab 關閉</color>",
                  "Fiber Data Network Diagnostics   <color=#9CA3AF>Esc / Tab to Close</color>"), _headerStyle);
            if (GUI.Button(new Rect(x + w - closeW - Mathf.Round(4f * sc), y + Mathf.Round(4f * sc), closeW, Mathf.Round(26f * sc)), "X", _btnSmallStyle))
            {
                CloseFiberNetworkWindow();
                return;
            }

            EnsureFiberTopologyLoadedForCurrentWorld();
            var curTerm = IsTerminalAlive(_windowTerminal) ? _windowTerminal : _currentTerminalObj;
            var connectedTerms = CollectFiberConnectedTerminalPositions(curTerm);
            int totalTerms = 0, alivePoles = 0;
            var brokenList = new List<FiberTopoNode>();
            foreach (var kv in _fiberTopoNodes)
            {
                var n = kv.Value;
                if (n == null) continue;
                if (n.Kind == 0) totalTerms++;
                else if (n.IsBroken) brokenList.Add(n);
                else alivePoles++;
            }

            float pad = Mathf.Round(12f * sc);
            float cx = x + pad;
            float cw = w - pad * 2f;
            float cy = y + hdrH + pad;

            if (_cardBoxStyle != null) GUI.Box(new Rect(cx, cy, cw, Mathf.Round(68f * sc)), "", _cardBoxStyle);
            string statLine1 = L(
                $"<color=#38BDF8>当前终端并网状态：</color>已连通 <b>{connectedTerms.Count}</b> 座终端（全图登记 {totalTerms} 终端 / {alivePoles} 根在线光纤杆，24m 无源传导）",
                $"<color=#38BDF8>當前終端並網狀態：</color>已連通 <b>{connectedTerms.Count}</b> 座終端（全圖登記 {totalTerms} 終端 / {alivePoles} 根在線光纖杆）",
                $"<color=#38BDF8>Network Link:</color> <b>{connectedTerms.Count}</b> connected terminals ({totalTerms} total / {alivePoles} online poles, 24m zero-power)"
            );
            string statLine2 = L(
                "提示：存在【ME 存储卡】中的物资在全图并网终端间 100% 跨区块实时共享；远端普通箱子在区块休眠时暂不可读。",
                "提示：存在【ME 存儲卡】中的物資在全圖並網終端間 100% 跨區塊即時共享。",
                "Tip: Items stored in ME Cells sync across all unloaded chunks; remote plain chests require loaded chunks."
            );
            GUI.Label(new Rect(cx + 8f, cy + 6f, cw - 16f, Mathf.Round(24f * sc)), statLine1, _labelStyle);
            GUI.Label(new Rect(cx + 8f, cy + Mathf.Round(30f * sc), cw - 16f, Mathf.Round(34f * sc)), statLine2, _wrapLabelStyle);
            cy += Mathf.Round(76f * sc);

            GUI.Label(new Rect(cx, cy, cw, Mathf.Round(24f * sc)),
                brokenList.Count == 0
                    ? L("<color=#4CE076>● 全网光纤线路完好，无断缆记录！</color>", "<color=#4CE076>● 全網光纖線路完好！</color>", "<color=#4CE076>● All fiber links healthy!</color>")
                    : L($"<color=#EF4444>● 检测到 {brokenList.Count} 处野外断缆！点击【导航抢修】可用箭头引导原位修复：</color>",
                        $"<color=#EF4444>● 檢測到 {brokenList.Count} 處野外斷纜！點擊【導航搶修】引導修復：</color>",
                        $"<color=#EF4444>● {brokenList.Count} broken pole(s) detected! Click [Track] to navigate & repair:</color>"),
                _labelStyle);
            cy += Mathf.Round(26f * sc);

            var player = GameController.instance?.playerCharacter;
            const int PAGE_SZ = 6;
            int maxPage = Mathf.Max(0, (brokenList.Count - 1) / PAGE_SZ);
            if (_fiberBrokenListPage > maxPage) _fiberBrokenListPage = maxPage;

            int startIdx = _fiberBrokenListPage * PAGE_SZ;
            int endIdx = Mathf.Min(brokenList.Count, startIdx + PAGE_SZ);
            float rowH = Mathf.Round(36f * sc);
            float rowGap = Mathf.Round(5f * sc);

            for (int i = startIdx; i < endIdx; i++)
            {
                var bn = brokenList[i];
                Rect rr = new Rect(cx, cy + (i - startIdx) * (rowH + rowGap), cw, rowH);
                if (_cardBoxStyle != null) GUI.Box(rr, "", _cardBoxStyle);

                string distTxt = player != null ? FormatCompassDirAndDist(player.transform.position, bn.Pos) : string.Format("({0:F0},{1:F0})", bn.Pos.x, bn.Pos.y);
                bool isTracked = (_trackedBrokenPoleUid == bn.Uid);
                GUI.Label(new Rect(rr.x + 8f, rr.y + 7f, cw - Mathf.Round(218f * sc), Mathf.Round(24f * sc)),
                    $"<color=#EF4444>✖</color> {bn.Uid}  ·  {distTxt}", _labelStyle);

                float bw = Mathf.Round(66f * sc);
                if (GUI.Button(new Rect(rr.xMax - bw * 3f - 14f, rr.y + 4f, bw, rowH - 8f),
                    isTracked ? L("取消追踪", "取消追蹤", "Untrack") : L("导航抢修", "導航搶修", "Track"),
                    isTracked ? _btnSmallActiveStyle : _btnSmallStyle))
                {
                    _trackedBrokenPoleUid = isTracked ? "" : bn.Uid;
                }
                if (GUI.Button(new Rect(rr.xMax - bw * 2f - 10f, rr.y + 4f, bw, rowH - 8f),
                    L("原位修复", "原位修復", "Repair"), _btnActionStyle))
                {
                    if (player != null && Vector2.Distance(player.transform.position, bn.Pos) <= 6f)
                        QueueAction(() => TryRepairBrokenFiberPoleInPlace(bn.Uid));
                    else
                    {
                        _trackedBrokenPoleUid = bn.Uid;
                        ShowToast(L("请先顺着屏幕箭头靠近断缆残骸 6 米内，再按 [F] 或点修复！", "請先靠近斷纜殘骸 6 米內再修復！", "Move within 6m of the broken pole ghost first!"), 2.8f);
                    }
                }
                if (GUI.Button(new Rect(rr.xMax - bw - 6f, rr.y + 4f, bw, rowH - 8f),
                    L("清除", "清除", "Clear"), _btnStyle))
                {
                    _fiberTopoNodes.Remove(bn.Uid);
                    if (_trackedBrokenPoleUid == bn.Uid) _trackedBrokenPoleUid = "";
                    MarkFiberTopoDirty();
                    BroadcastFiberTopoIfHost();
                    break;
                }
            }

            float botY = y + h - Mathf.Round(38f * sc);
            if (maxPage > 0)
            {
                if (GUI.Button(new Rect(cx, botY, Mathf.Round(72f * sc), Mathf.Round(28f * sc)), L("上一页", "上一頁", "Prev"), _btnSmallStyle))
                    _fiberBrokenListPage = Mathf.Max(0, _fiberBrokenListPage - 1);
                if (GUI.Button(new Rect(cx + Mathf.Round(78f * sc), botY, Mathf.Round(72f * sc), Mathf.Round(28f * sc)), L("下一页", "下一頁", "Next"), _btnSmallStyle))
                    _fiberBrokenListPage = Mathf.Min(maxPage, _fiberBrokenListPage + 1);
            }
            if (GUI.Button(new Rect(x + w - pad - Mathf.Round(110f * sc), botY, Mathf.Round(110f * sc), Mathf.Round(28f * sc)), L("关闭窗口", "關閉視窗", "Close"), _btnStyle))
                CloseFiberNetworkWindow();
        }

        [HideFromIl2Cpp]
        public void OpenFiberNetworkWindow()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            _fiberWindowOpen = true;
            _fiberBrokenListPage = 0;
            StopPlayerMovementLikeTab();
            _modUiBlockClickUntil = Time.unscaledTime + 0.25f;
        }

        [HideFromIl2Cpp]
        public void CloseFiberNetworkWindow()
        {
            _fiberWindowOpen = false;
            try { GUIUtility.keyboardControl = 0; } catch { }
            _suppressCharacterInputUntil = Time.unscaledTime + 0.22f;
            _modUiBlockClickUntil = Time.unscaledTime + 0.22f;
        }

        [HideFromIl2Cpp]
        private InteractManager.InteractDelegate GetOrCreateFiberPoleInspectAction(TerrainObject obj)
        {
            IntPtr ptr = obj.Pointer;
            InteractManager.InteractDelegate act;
            if (!_fiberPoleInspectActionsByPtr.TryGetValue(ptr, out act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ =>
                {
                    if (!IsBuiltFiberPole(obj)) return;
                    OpenFiberNetworkWindow();
                });
                _fiberPoleInspectActionsByPtr[ptr] = act;
            }
            return act;
        }

        [HideFromIl2Cpp]
        private InteractManager.InteractDelegate GetOrCreateFiberPoleDismantleAction(TerrainObject obj)
        {
            IntPtr ptr = obj.Pointer;
            InteractManager.InteractDelegate act;
            if (!_fiberPoleDismantleActionsByPtr.TryGetValue(ptr, out act) || act == null)
            {
                act = (Action<Il2CppSystem.Object>)(_ => { DismantleFiberPoleSafely(obj); });
                _fiberPoleDismantleActionsByPtr[ptr] = act;
            }
            return act;
        }

        [HideFromIl2Cpp]
        private void EnsureFiberPoleInteractRegistered(TerrainObject pole)
        {
            if (pole == null || !IsBuiltFiberPole(pole) || InteractManager.instance == null || pole.gameObject == null) return;
            GameObject go = pole.gameObject;
            IntPtr ptr = pole.Pointer;

            bool hasData = InteractManager.instance.HasInteractData(go);
            int readyLang;
            if (hasData && _fiberPoleInteractLangByPtr.TryGetValue(ptr, out readyLang) && readyLang == s_effectiveLang)
                return;

            if (!hasData)
            {
                try { pole.TryAddDismantleInteract(); } catch { }
                hasData = InteractManager.instance.HasInteractData(go);
            }
            if (!hasData)
            {
                var iod = new InteractObjectData
                {
                    interactObject = go,
                    interactType = InteractType.TerrainObject,
                    interactRange = 3.6f,
                    maxPlayerInteractRange = 4.0f,
                    mouseInteractRange = 3.8f,
                    inSightInteractFlag = false,
                    outOfRangeHint = false,
                    interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>()
                };
                InjectMeOrFiberCardInteract(iod, go, pole);
                InteractManager.instance.AddInteractObjectData(iod);
            }
            else
            {
                var list = InteractManager.instance.interactObjectDataList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var iod = list[i];
                        var iGo = iod?.interactObject?.TryCast<GameObject>();
                        if (iGo != null && iGo.Pointer == go.Pointer)
                        {
                            InjectMeOrFiberCardInteract(iod, go, pole);
                            break;
                        }
                    }
                }
            }
            _fiberPoleInteractLangByPtr[ptr] = s_effectiveLang;
        }

        // ==========================================
        // 光纤拓扑持久化 (`AE_FiberTopo_<saveKey>.txt`)
        // ==========================================
        [HideFromIl2Cpp]
        private string GetFiberTopoFilePath(string saveKey)
        {
            string dir = Path.Combine(Paths.ConfigPath, "AETerminal", "Vaults");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return Path.Combine(dir, "AE_FiberTopo_" + SanitizeFileSegment(saveKey) + ".txt");
        }

        [HideFromIl2Cpp]
        private void MarkFiberTopoDirty()
        {
            _fiberTopoDirty = true;
            _fiberTopoLastDirtyTime = Time.unscaledTime;
        }

        [HideFromIl2Cpp]
        private void EnsureFiberTopologyLoadedForCurrentWorld()
        {
            string key = GetMeVaultSaveKey();
            if (string.Equals(_fiberTopoLoadedSaveKey, key, StringComparison.Ordinal)) return;

            _fiberTopoLoadedSaveKey = key;
            _fiberTopoNodes.Clear();
            _fiberTopoDirty = false;

            if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                return;

            string path = GetFiberTopoFilePath(key);
            if (!File.Exists(path)) return;

            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string ln = lines[i];
                    if (!ln.StartsWith("NODE|", StringComparison.Ordinal)) continue;
                    string[] p = ln.Split('|');
                    if (p.Length < 8) continue;
                    var node = new FiberTopoNode
                    {
                        Uid = p[1],
                        Kind = (p[2] == "1") ? 1 : 0,
                        MapId = p[6],
                        IsBroken = (p[7] == "1"),
                        Alias = p.Length >= 9 ? p[8] : ""
                    };
                    float px, py; int pz;
                    if (float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out px)) node.Pos.x = px;
                    if (float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out py)) node.Pos.y = py;
                    if (int.TryParse(p[5], out pz)) node.ZLayer = pz;
                    if (!string.IsNullOrEmpty(node.Uid)) _fiberTopoNodes[node.Uid] = node;
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        public void SaveFiberTopologyNow()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            try
            {
                if (NetworkManager.instance != null && NetworkManager.isOnline && NetworkManager.isClient)
                {
                    _fiberTopoDirty = false;
                    return;
                }
                string key = string.IsNullOrEmpty(_fiberTopoLoadedSaveKey) ? GetMeVaultSaveKey() : _fiberTopoLoadedSaveKey;
                string path = GetFiberTopoFilePath(key);
                var sb = new StringBuilder(1024);
                sb.AppendLine("VER=1");
                foreach (var kv in _fiberTopoNodes)
                {
                    var n = kv.Value;
                    if (n == null || string.IsNullOrEmpty(n.Uid)) continue;
                    sb.AppendFormat(CultureInfo.InvariantCulture, "NODE|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6}|{7}",
                        n.Uid, n.Kind, n.Pos.x, n.Pos.y, n.ZLayer, n.MapId ?? "", n.IsBroken ? "1" : "0", EscapePipeStr(n.Alias));
                    sb.AppendLine();
                }
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                _fiberTopoDirty = false;
            }
            catch { }
        }

        // ==========================================
        // 多人联机分片同步 (`__AENET__:ME_*` / `FB_*`)
        // ==========================================
        [HideFromIl2Cpp]
        private void EnqueueMeFiberChunkedPacket(string cmdTag, string payload)
        {
            if (!AETerminalDirectNet.IsOnline()) return;
            if (payload == null) payload = "";
            string txId = (++_meNetChunkSeq).ToString("X", CultureInfo.InvariantCulture);
            const int CHUNK_LEN = 3600;
            int total = Math.Max(1, (payload.Length + CHUNK_LEN - 1) / CHUNK_LEN);
            for (int i = 0; i < total; i++)
            {
                int start = i * CHUNK_LEN;
                int len = Math.Min(CHUNK_LEN, payload.Length - start);
                string slice = len > 0 ? payload.Substring(start, len) : "";
                // Replace ':' inside slice with '~' so Split(':') stays deterministic
                string safeSlice = slice.Replace(':', '~');
                _outgoingMeFiberNetQueue.Enqueue($"__AENET__:{cmdTag}:{txId}:{i}:{total}:{safeSlice}");
            }
        }

        [HideFromIl2Cpp]
        private void FlushOutgoingMeFiberNetQueue()
        {
            if (_outgoingMeFiberNetQueue.Count == 0) return;
            if (!AETerminalDirectNet.IsOnline()) { _outgoingMeFiberNetQueue.Clear(); return; }
            float now = Time.unscaledTime;
            if (now < _nextMeFiberSendAt) return;
            BroadcastAeNet(_outgoingMeFiberNetQueue.Dequeue());
            _nextMeFiberSendAt = now + 0.04f;
        }

        [HideFromIl2Cpp]
        private void BroadcastMeDriveSyncIfOnline()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (NetworkManager.instance == null || !NetworkManager.isOnline || !NetworkManager.isHost) return;
            EnsureMeVaultLoadedForCurrentWorld();
            var sb = new StringBuilder();
            foreach (var kv in _meDrivesByUid)
            {
                var d = kv.Value;
                if (d == null) continue;
                sb.AppendFormat(CultureInfo.InvariantCulture, "D|{0}|{1:F1}|{2:F1}|{3}|{4}", d.DriveUid, d.Pos.x, d.Pos.y, d.ZLayer, d.OnlinePowered ? "1" : "0");
                for (int s = 0; s < ME_DRIVE_SLOT_COUNT; s++)
                {
                    sb.Append('|');
                    if (!string.IsNullOrEmpty(d.SlotCellUids[s]))
                    {
                        MeCellRecord cr = null;
                        _meCellsByUid.TryGetValue(d.SlotCellUids[s], out cr);
                        int used = cr != null ? cr.UsedSlots : 0;
                        int flt = cr != null ? cr.FilterCat : 0;
                        int pri = cr != null ? cr.Priority : 1;
                        string al = cr != null ? EscapePipeStr(cr.Alias) : "";
                        sb.AppendFormat(CultureInfo.InvariantCulture, "{0}^{1}^{2}^{3}^{4}^{5}", d.SlotCellUids[s], d.SlotCellTiers[s], used, flt, pri, al);
                    }
                }
                sb.Append(';');
            }
            EnqueueMeFiberChunkedPacket("ME_SYNC", sb.ToString());

            // 下发各张非空存储卡的完整物品快照给客机，使客机即使在 1000m 外未加载基地也能完整读取主基地存储卡物品
            foreach (var kv in _meCellsByUid)
            {
                var c = kv.Value;
                if (c == null || string.IsNullOrEmpty(c.CellUid)) continue;
                EnsureCellManagedInventory(c);
                var list = c.ManagedInv?.itemList;
                if (list == null || list.Count == 0) continue;

                var itemSb = new StringBuilder(512);
                itemSb.Append(c.CellUid).Append('|');
                int pushed = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    var it = list[i];
                    if (it == null || it.itemNumberFloat <= 0.0001f) continue;
                    try
                    {
                        var bytes = NetSharedInventory.SerializeItem(it);
                        if (bytes != null && bytes.Length > 0)
                        {
                            byte[] mg = new byte[bytes.Length];
                            for (int b = 0; b < bytes.Length; b++) mg[b] = bytes[b];
                            if (pushed > 0) itemSb.Append(',');
                            itemSb.Append(Convert.ToBase64String(mg));
                            pushed++;
                        }
                    }
                    catch { }
                }
                if (pushed > 0) EnqueueMeFiberChunkedPacket("ME_CITEMS", itemSb.ToString());
            }
        }

        [HideFromIl2Cpp]
        private void BroadcastFiberTopoIfHost()
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return;
            if (NetworkManager.instance == null || !NetworkManager.isOnline || !NetworkManager.isHost) return;
            EnsureFiberTopologyLoadedForCurrentWorld();
            var sb = new StringBuilder();
            foreach (var kv in _fiberTopoNodes)
            {
                var n = kv.Value;
                if (n == null) continue;
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0}|{1}|{2:F1}|{3:F1}|{4}|{5}|{6};",
                    n.Uid, n.Kind, n.Pos.x, n.Pos.y, n.ZLayer, n.MapId ?? "", n.IsBroken ? "1" : "0");
            }
            EnqueueMeFiberChunkedPacket("FB_SYNC", sb.ToString());
        }

        [HideFromIl2Cpp]
        public bool TryHandleMeAndFiberNetMessage(string cmd, string[] parts, bool isOnHost)
        {
            if (!ENABLE_ME_STORAGE_AND_FIBER) return false;
            if (string.IsNullOrEmpty(cmd)) return false;

            if (cmd == "ME_SYNC_REQ" && isOnHost)
            {
                BroadcastMeDriveSyncIfOnline();
                BroadcastFiberTopoIfHost();
                return true;
            }
            if (cmd == "ME_DRV_DEL" && parts.Length >= 2)
            {
                _meDrivesByUid.Remove(parts[1]);
                if (isOnHost) BroadcastAeNet("__AENET__:ME_DRV_DEL:" + parts[1], true);
                return true;
            }
            if (cmd == "FB_BRK" && !isOnHost && parts.Length >= 5)
            {
                string uid = parts[1];
                float bx, by; int bz;
                if (float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out bx) &&
                    float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out by) &&
                    int.TryParse(parts[4], out bz))
                {
                    FiberTopoNode n;
                    if (!_fiberTopoNodes.TryGetValue(uid, out n) || n == null)
                    {
                        n = new FiberTopoNode { Uid = uid, Kind = 1 };
                        _fiberTopoNodes[uid] = n;
                    }
                    n.Pos = new Vector2(bx, by);
                    n.ZLayer = bz;
                    n.IsBroken = true;
                    if (string.IsNullOrEmpty(_trackedBrokenPoleUid)) _trackedBrokenPoleUid = uid;
                    var p = GameController.instance?.playerCharacter;
                    string dirDesc = p != null ? FormatCompassDirAndDist(p.transform.position, n.Pos) : string.Format("({0:F0},{1:F0})", bx, by);
                    ShowToast(L($"【光纤网络中断】位于{dirDesc}的中继杆已损毁！", $"【光纖網路中斷】位於{dirDesc}的中繼杆已損毀！", $"[Fiber Outage] Pole destroyed ({dirDesc})!"), 4.5f);
                }
                return true;
            }
            if ((cmd == "ME_SYNC" || cmd == "FB_SYNC" || cmd == "ME_CITEMS") && !isOnHost && parts.Length >= 5)
            {
                string key = cmd + "_" + parts[1];
                int idx, total;
                if (int.TryParse(parts[2], out idx) && int.TryParse(parts[3], out total) && idx >= 0 && idx < total && total <= 512)
                {
                    PendingMeChunkBuf buf;
                    if (!_incomingMeChunks.TryGetValue(key, out buf) || buf == null || buf.Total != total)
                    {
                        if (_incomingMeChunks.Count > 64) _incomingMeChunks.Clear();
                        buf = new PendingMeChunkBuf { Total = total, Chunks = new string[total], CreatedAt = Time.unscaledTime };
                        _incomingMeChunks[key] = buf;
                    }
                    if (buf.Chunks[idx] == null) buf.Received++;
                    buf.Chunks[idx] = parts[4].Replace('~', ':');
                    if (buf.Received >= buf.Total)
                    {
                        _incomingMeChunks.Remove(key);
                        string joined = string.Concat(buf.Chunks);
                        if (cmd == "ME_SYNC") ApplyClientSyncedMeDrives(joined);
                        else if (cmd == "FB_SYNC") ApplyClientSyncedFiberTopo(joined);
                        else ApplyClientSyncedMeCellItems(joined);
                    }
                }
                return true;
            }
            return false;
        }

        [HideFromIl2Cpp]
        private void ApplyClientSyncedMeCellItems(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return;
            int bar = payload.IndexOf('|');
            if (bar <= 0) return;
            string cellUid = payload.Substring(0, bar);
            string listStr = payload.Substring(bar + 1);
            MeCellRecord rec;
            if (!_meCellsByUid.TryGetValue(cellUid, out rec) || rec == null) return;
            EnsureCellManagedInventory(rec);
            if (rec.ManagedInv == null) return;
            if (rec.ManagedInv.itemList == null)
                rec.ManagedInv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
            else
                rec.ManagedInv.itemList.Clear();
            rec.SerializedItems.Clear();

            string[] arr = listStr.Split(',');
            for (int i = 0; i < arr.Length; i++)
            {
                string b64 = arr[i];
                if (string.IsNullOrEmpty(b64)) continue;
                try
                {
                    byte[] raw = Convert.FromBase64String(b64);
                    var il = new Il2CppStructArray<byte>(raw);
                    var it = NetSharedInventory.DeserializeItem(il);
                    if (it != null && it.itemNumberFloat > 0.0001f)
                    {
                        rec.ManagedInv.itemList.Add(it);
                        rec.SerializedItems.Add(b64);
                    }
                }
                catch { }
            }
            RecalculateMeCellUsedSlots(rec);
            _lastLedRefreshTime = -10f;
            _forceRescan = true;
            InvalidateItemCountSnapshot();
            _windowDirty = true;
        }

        [HideFromIl2Cpp]
        private void ApplyClientSyncedMeDrives(string payload)
        {
            if (payload == null) return;
            _meDrivesByUid.Clear();
            string[] rows = payload.Split(';');
            for (int r = 0; r < rows.Length; r++)
            {
                string row = rows[r];
                if (string.IsNullOrEmpty(row)) continue;
                string[] p = row.Split('|');
                if (p.Length < 6 || p[0] != "D") continue;
                var drv = new MeDriveRecord { DriveUid = p[1], OnlinePowered = (p[5] == "1") };
                float px, py; int pz;
                if (float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)) drv.Pos.x = px;
                if (float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py)) drv.Pos.y = py;
                if (int.TryParse(p[4], out pz)) drv.ZLayer = pz;

                for (int s = 0; s < ME_DRIVE_SLOT_COUNT && 6 + s < p.Length; s++)
                {
                    string tok = p[6 + s];
                    if (string.IsNullOrEmpty(tok)) continue;
                    string[] sub = tok.Split('^');
                    if (sub.Length >= 3)
                    {
                        string cUid = sub[0];
                        int tr = 1; int.TryParse(sub[1], out tr); tr = Mathf.Clamp(tr, 1, 4);
                        int used = 0; int.TryParse(sub[2], out used);
                        int flt = 0; if (sub.Length >= 4) int.TryParse(sub[3], out flt);
                        int pri = 1; if (sub.Length >= 5) int.TryParse(sub[4], out pri);
                        string al = sub.Length >= 6 ? sub[5] : "";

                        drv.SlotCellUids[s] = cUid;
                        drv.SlotCellTiers[s] = tr;

                        MeCellRecord rec;
                        if (!_meCellsByUid.TryGetValue(cUid, out rec) || rec == null)
                        {
                            rec = new MeCellRecord { CellUid = cUid };
                            _meCellsByUid[cUid] = rec;
                        }
                        rec.Tier = tr;
                        rec.MaxSlots = ME_CELL_CAPACITIES[tr];
                        rec.UsedSlots = used;
                        rec.FilterCat = flt;
                        rec.Priority = pri;
                        rec.Alias = al;
                        rec.OwnerDriveUid = drv.DriveUid;
                        rec.OwnerSlotIndex = s;
                    }
                }
                _meDrivesByUid[drv.DriveUid] = drv;
            }
            _lastLedRefreshTime = -10f;
            _windowDirty = true;
        }

        [HideFromIl2Cpp]
        private void ApplyClientSyncedFiberTopo(string payload)
        {
            if (payload == null) return;
            _fiberTopoNodes.Clear();
            string[] rows = payload.Split(';');
            for (int i = 0; i < rows.Length; i++)
            {
                string row = rows[i];
                if (string.IsNullOrEmpty(row)) continue;
                string[] p = row.Split('|');
                if (p.Length < 7) continue;
                var n = new FiberTopoNode
                {
                    Uid = p[0],
                    Kind = (p[1] == "1") ? 1 : 0,
                    MapId = p[5],
                    IsBroken = (p[6] == "1")
                };
                float px, py; int pz;
                if (float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out px)) n.Pos.x = px;
                if (float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out py)) n.Pos.y = py;
                if (int.TryParse(p[4], out pz)) n.ZLayer = pz;
                if (!string.IsNullOrEmpty(n.Uid)) _fiberTopoNodes[n.Uid] = n;
            }
            _forceRescan = true;
            _windowDirty = true;
        }

        [HideFromIl2Cpp]
        private void ResetMeAndFiberSessionCaches()
        {
            _meVaultLoadedSaveKey = "";
            _fiberTopoLoadedSaveKey = "";
            _liveMeDriveObjs.Clear();
            _liveFiberPoleObjs.Clear();
            _meDriveVisualAppliedPtrs.Clear();
            _meDriveInteractLangByPtr.Clear();
            _fiberPoleInteractLangByPtr.Clear();
            _meDriveOpenActionsByPtr.Clear();
            _meDriveDismantleActionsByPtr.Clear();
            _fiberPoleInspectActionsByPtr.Clear();
            _fiberPoleDismantleActionsByPtr.Clear();
            _meCellsByInvPtr.Clear();
            _meDriveWindowOpen = false;
            _fiberWindowOpen = false;
            _trackedBrokenPoleUid = "";

            foreach (var kv in _meDriveRigByPtr)
            {
                try { if (kv.Value?.LedRootGo != null) UnityEngine.Object.Destroy(kv.Value.LedRootGo); } catch { }
            }
            _meDriveRigByPtr.Clear();

            for (int i = 0; i < _fiberWirePool.Count; i++)
            {
                try { if (_fiberWirePool[i] != null) UnityEngine.Object.Destroy(_fiberWirePool[i].gameObject); } catch { }
            }
            _fiberWirePool.Clear();

            if (_brokenGhostGo != null)
            {
                try { UnityEngine.Object.Destroy(_brokenGhostGo); } catch { }
                _brokenGhostGo = null;
                _brokenGhostSr = null;
            }
        }
    }
}
