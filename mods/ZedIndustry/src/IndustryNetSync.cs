using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using LiteNetLib;
using UnityEngine;
using ZedZone.Net;

namespace ZedIndustry
{
    internal static class IndustryNetSync
    {
        private const byte BIN_INV_OPEN_OK = 1;
        private const byte BIN_INV_PUSH = 2;
        private const byte BIN_INV_SYNC = 3;
        private const byte BIN_GRANT_BUNDLE = 4;

        private const int TEXT_SLICE_LIMIT = 3300;
        private const float TX_PACING_SEC = 0.04f;

        private sealed class TxQueueEntry
        {
            public NetPeer TargetPeer;
            public string Text;
        }

        private sealed class HostInvLease
        {
            public string MachineKey;
            public int OwnerPlayerId;
            public NetPeer OwnerPeer;
            public int LastAckClientRev;
            public byte[] LastInBytes = Array.Empty<byte>();
            public byte[] LastOutBytes = Array.Empty<byte>();
            public float OpenedAt;
            public float LastActivityAt;
            public float SuppressSyncUntil;
        }

        private sealed class ClientVisualSample
        {
            public bool IsRunning;
            public float SpeedScale = 1f;
            public MachineGlowState GlowState = MachineGlowState.Off;
            public float NetWatts;
        }

        private sealed class PendingRollbackEntry
        {
            public int Kind; // 0=chip, 1=cell, 2=conduits, 3=tapper, 4=charge
            public int ItemId;
            public int Count;
            public float ExtraWh;
            public float CreatedAt;
        }

        private sealed class TransitBatchAssembler
        {
            public int Total;
            public int Received;
            public string[] Parts;
            public float CreatedAt;
        }

        private static bool _initialized;

        // Paced snapshot outbound queue (host -> peer / broadcast)
        private static readonly Queue<TxQueueEntry> _txQueue = new Queue<TxQueueEntry>(128);
        private static float _nextPacedTxAt;

        // Host runtime tracking
        private static readonly Dictionary<string, HostInvLease> _hostInvLeases = new Dictionary<string, HostInvLease>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> _hostMachSigCache = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, ClientVisualSample> _hostVisualCache = new Dictionary<string, ClientVisualSample>(StringComparer.Ordinal);
        private static readonly HashSet<string> _hostKnownMachineKeys = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> _hostLastSentReserves = new Dictionary<string, int>(StringComparer.Ordinal);
        private static string _hostLastTransitSig = "";
        private static int _hostTransitBatchSeq;
        private static float _nextHostDeltaAt;
        private static float _nextHostLeaseAuditAt;

        // Client sync state
        private static bool _clientInitialSynced;
        private static float _clientNextHelloAt;
        private static readonly Dictionary<string, ClientVisualSample> _clientVisualCache = new Dictionary<string, ClientVisualSample>(StringComparer.Ordinal);
        private static readonly Dictionary<int, TransitBatchAssembler> _clientTransitRx = new Dictionary<int, TransitBatchAssembler>(4);

        // Client active machine inventory lease
        private static string _pendingOpenKey = "";
        private static float _pendingOpenSentAt;
        private static string _clientOpenKey = "";
        private static TerrainObject _clientOpenObj;
        private static byte[] _clientLastInBytes = Array.Empty<byte>();
        private static byte[] _clientLastOutBytes = Array.Empty<byte>();
        private static int _clientPushRev;
        private static int _clientAckRev;
        private static float _clientLastPushAt;
        private static float _nextClientInvPollAt;

        // Client optimistic consume rollback tracking
        private static int _nextOpSeq = 1;
        private static readonly Dictionary<int, PendingRollbackEntry> _pendingRollbacks = new Dictionary<int, PendingRollbackEntry>(16);

        private static readonly List<ConduitCellRecord> _cellChangedScratch = new List<ConduitCellRecord>(64);
        private static readonly List<(int kind, int gx, int gy, int z)> _cellRemovedScratch = new List<(int, int, int, int)>(64);
        private static readonly List<ItemData> _bundleScratch = new List<ItemData>(32);

        internal static bool IsOnline => ZedIndustryDirectNet.IsOnline();
        internal static bool IsHost => ZedIndustryDirectNet.IsHost();
        internal static bool IsClientOnly => ZedIndustryDirectNet.IsClientOnly();
        internal static bool IsAuthority => ZedIndustryDirectNet.IsAuthority();
        internal static bool IsClientSynced => !IsClientOnly || _clientInitialSynced;

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            ZedIndustryDirectNet.SetCallbacks(OnTextMessage, OnBinaryMessage);
        }

        internal static void ResetSession()
        {
            _txQueue.Clear();
            _nextPacedTxAt = 0f;
            _hostInvLeases.Clear();
            _hostMachSigCache.Clear();
            _hostVisualCache.Clear();
            _hostKnownMachineKeys.Clear();
            _hostLastSentReserves.Clear();
            _hostLastTransitSig = "";
            _hostTransitBatchSeq = 0;
            _nextHostDeltaAt = 0f;
            _nextHostLeaseAuditAt = 0f;

            _clientInitialSynced = false;
            _clientNextHelloAt = 0f;
            _clientVisualCache.Clear();
            _clientTransitRx.Clear();

            ClearClientInvLeaseLocal();
            _pendingOpenKey = "";
            _pendingOpenSentAt = 0f;
            _pendingRollbacks.Clear();
        }

        private static void ClearClientInvLeaseLocal()
        {
            _clientOpenKey = "";
            _clientOpenObj = null;
            _clientLastInBytes = Array.Empty<byte>();
            _clientLastOutBytes = Array.Empty<byte>();
            _clientPushRev = 0;
            _clientAckRev = 0;
            _clientLastPushAt = 0f;
            _nextClientInvPollAt = 0f;
        }

        internal static void TickFrame(IReadOnlyList<TerrainObject> liveMachines)
        {
            if (!_initialized) Initialize();
            ZedIndustryDirectNet.EnsureRegistered();

            if (!IsOnline)
            {
                if (_txQueue.Count > 0 || _clientInitialSynced || _hostInvLeases.Count > 0 || !string.IsNullOrEmpty(_clientOpenKey))
                    ResetSession();
                return;
            }

            FlushPacedTxQueue();

            float now = Time.unscaledTime;

            if (IsHost)
            {
                if (now >= _nextHostLeaseAuditAt)
                {
                    _nextHostLeaseAuditAt = now + 1.5f;
                    AuditHostInvLeases(now);
                }

                if (now >= _nextHostDeltaAt)
                {
                    _nextHostDeltaAt = now + 0.35f;
                    if (ZedIndustryDirectNet.HasConnectedClients())
                    {
                        HostTickDeltaSync(liveMachines);
                    }
                    else
                    {
                        _hostMachSigCache.Clear();
                        _hostLastTransitSig = "";
                    }
                }
                return;
            }

            if (IsClientOnly)
            {
                if (!_clientInitialSynced && ZedIndustryDirectNet.IsWorldMessagesReady() && now >= _clientNextHelloAt)
                {
                    _clientNextHelloAt = now + 2.5f;
                    ZedIndustryDirectNet.SendText("HELLO");
                }

                if (!string.IsNullOrEmpty(_pendingOpenKey) && now - _pendingOpenSentAt > 3.5f)
                {
                    _pendingOpenKey = "";
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L("连接房主同步机器容器超时，请重试。", "Timed out waiting for host machine inventory."), false);
                }

                if (!string.IsNullOrEmpty(_clientOpenKey))
                {
                    bool panelAlive = IndustryMachineUI.IsSideChipPanelOpen &&
                                      IndustryMachineUI.CurrentTarget != null &&
                                      _clientOpenObj != null &&
                                      IndustryMachineUI.CurrentTarget.Pointer == _clientOpenObj.Pointer;
                    if (!panelAlive)
                    {
                        FlushAndCloseClientInvLease();
                    }
                    else if (now >= _nextClientInvPollAt)
                    {
                        _nextClientInvPollAt = now + 0.12f;
                        ClientPollAndPushInvDiff();
                    }
                }

                if (_pendingRollbacks.Count > 0)
                {
                    var expired = new List<int>(4);
                    foreach (var kv in _pendingRollbacks)
                    {
                        if (now - kv.Value.CreatedAt > 8.0f) expired.Add(kv.Key);
                    }
                    for (int i = 0; i < expired.Count; i++) _pendingRollbacks.Remove(expired[i]);
                }

                if (_clientTransitRx.Count > 0)
                {
                    var expRx = new List<int>(4);
                    foreach (var kv in _clientTransitRx)
                    {
                        if (now - kv.Value.CreatedAt > 6.0f) expRx.Add(kv.Key);
                    }
                    for (int i = 0; i < expRx.Count; i++) _clientTransitRx.Remove(expRx[i]);
                }
            }
        }

        private static void FlushPacedTxQueue()
        {
            if (_txQueue.Count == 0) return;
            if (!IsOnline || !ZedIndustryDirectNet.IsWorldMessagesReady()) return;

            float now = Time.unscaledTime;
            if (now < _nextPacedTxAt) return;

            var item = _txQueue.Dequeue();
            _nextPacedTxAt = now + TX_PACING_SEC;

            if (item == null || string.IsNullOrEmpty(item.Text)) return;
            if (item.TargetPeer != null)
                ZedIndustryDirectNet.SendTextToPeer(item.TargetPeer, item.Text);
            else
                ZedIndustryDirectNet.SendText(item.Text);
        }

        private static void EnqueuePacedText(NetPeer targetPeer, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (_txQueue.Count > 2048) _txQueue.Clear();
            _txQueue.Enqueue(new TxQueueEntry { TargetPeer = targetPeer, Text = text });
        }

        // =====================================================================
        // Host Visual Telemetry & Client Animation Driver
        // =====================================================================

        internal static void ReportHostMachineVisual(TerrainObject obj, MachineStateRecord rec, bool isRunning, float speedScale, MachineGlowState glowState)
        {
            if (!IsHost || rec == null || string.IsNullOrEmpty(rec.MachineKey)) return;
            if (!_hostVisualCache.TryGetValue(rec.MachineKey, out var vs) || vs == null)
            {
                vs = new ClientVisualSample();
                _hostVisualCache[rec.MachineKey] = vs;
            }
            vs.IsRunning = isRunning;
            vs.SpeedScale = speedScale;
            vs.GlowState = glowState;
        }

        internal static void SyncClientMachineVisuals(IReadOnlyList<TerrainObject> liveMachines)
        {
            if (!IsClientOnly || liveMachines == null) return;
            var store = IndustryPersistence.CurrentStore;
            for (int i = 0; i < liveMachines.Count; i++)
            {
                var obj = liveMachines[i];
                if (obj == null || obj.objectData == null || !obj.isInUse || obj.isDestroyed || obj.destroyedFlag)
                    continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                    continue;

                if (obj.isLifted || obj.IsLifted || !IndustryMachineRuntime.IsMachineBuiltAndReady(obj))
                {
                    if (def.Kind == IndustryMachineKind.EnergyStorage)
                        IndustryMachineAnimator.SyncBatteryVisual(obj, def, 0f, false, false, false);
                    else
                        IndustryMachineAnimator.SyncMachineVisual(obj, def, false, 1f, MachineGlowState.Off, true);
                    continue;
                }

                var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                if (rec == null) continue;

                if (def.Kind == IndustryMachineKind.EnergyStorage &&
                    IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float sMaxWh, out _))
                {
                    float frac = Mathf.Clamp01(rec.StoredEnergyWh / Mathf.Max(1f, sMaxWh));
                    float netW = IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
                    IndustryMachineAnimator.SyncBatteryVisual(obj, def, frac, netW > 5f, netW < -5f, rec.PowerSwitchOn);
                }
                else
                {
                    if (_clientVisualCache.TryGetValue(rec.MachineKey, out var vis) && vis != null)
                    {
                        IndustryMachineAnimator.SyncMachineVisual(obj, def, vis.IsRunning, vis.SpeedScale, vis.GlowState, true);
                    }
                    else
                    {
                        var pwr = IndustryPowerAndGrid.GetCachedStatus(obj);
                        bool fallbackRun = rec.PowerSwitchOn && pwr.SpeedMultiplier > 0.05f &&
                                           (def.Kind == IndustryMachineKind.MasterConsole ||
                                            def.Kind == IndustryMachineKind.ArsenalCnc ||
                                            rec.Progress > 0.001f || rec.FuelSec > 0.1f);
                        MachineGlowState gs = fallbackRun
                            ? (pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen)
                            : MachineGlowState.Off;
                        IndustryMachineAnimator.SyncMachineVisual(obj, def, fallbackRun, Mathf.Max(0.25f, pwr.SpeedMultiplier), gs, true);
                    }
                }

                if (IndustryMachineUI.IsSideChipPanelOpen &&
                    IndustryMachineUI.CurrentTarget != null &&
                    IndustryMachineUI.CurrentTarget.Pointer == obj.Pointer)
                {
                    IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, IndustryPowerAndGrid.GetCachedStatus(obj));
                }
            }
        }

        // =====================================================================
        // Host Full Snapshot & Delta Broadcasts
        // =====================================================================

        internal static void HostBroadcastSingleMachine(TerrainObject obj)
        {
            if (!IsHost || obj == null || obj.objectData == null) return;
            if (!ZedIndustryDirectNet.HasConnectedClients()) return;
            var rec = IndustryPersistence.GetOrCreateMachineState(obj);
            if (rec == null) return;
            _hostKnownMachineKeys.Add(rec.MachineKey);
            string encoded = EncodeMachineRecord(rec);
            _hostMachSigCache[rec.MachineKey] = BuildMachineSig(rec);
            ZedIndustryDirectNet.SendText("MACH_DELTA|" + encoded);
        }

        internal static void NotifyMachineRemoved(string machineKey)
        {
            if (!IsHost || string.IsNullOrEmpty(machineKey)) return;
            _hostKnownMachineKeys.Remove(machineKey);
            _hostMachSigCache.Remove(machineKey);
            _hostVisualCache.Remove(machineKey);

            if (_hostInvLeases.TryGetValue(machineKey, out var lease) && lease?.OwnerPeer != null)
            {
                ZedIndustryDirectNet.SendTextToPeer(lease.OwnerPeer, $"INV_KICK|{machineKey}|removed");
            }
            _hostInvLeases.Remove(machineKey);

            if (ZedIndustryDirectNet.HasConnectedClients())
                ZedIndustryDirectNet.SendText("MACH_REM|" + machineKey);
        }

        internal static void NotifyGlobalConfigChanged()
        {
            if (!IsHost || !ZedIndustryDirectNet.HasConnectedClients()) return;
            ZedIndustryDirectNet.SendText(BuildCfgPayload());
        }

        internal static void NotifyDepositChanged(ChunkDepositRecord dep)
        {
            if (!IsHost || dep == null || !ZedIndustryDirectNet.HasConnectedClients()) return;
            _hostLastSentReserves[dep.ChunkKey] = dep.RemainingReserves;
            ZedIndustryDirectNet.SendText("DEP_UPD|" + EncodeDepositRecord(dep));
        }

        internal static void NotifyTappedTreeChanged(TappedTreeRecord rec)
        {
            if (!IsHost || rec == null || !ZedIndustryDirectNet.HasConnectedClients()) return;
            ZedIndustryDirectNet.SendText("TREE_UPD|" + EncodeTreeRecord(rec));
        }

        internal static void NotifyCellUpsert(IReadOnlyList<ConduitCellRecord> cells)
        {
            if (!IsHost || cells == null || cells.Count == 0 || !ZedIndustryDirectNet.HasConnectedClients()) return;
            var sb = new StringBuilder(512);
            int count = 0;
            for (int i = 0; i < cells.Count; i++)
            {
                var c = cells[i];
                if (c == null) continue;
                string seg = EncodeCellCompact(c);
                if (sb.Length > 0 && sb.Length + seg.Length + 12 > TEXT_SLICE_LIMIT)
                {
                    ZedIndustryDirectNet.SendText("CELL_UP|" + sb.ToString());
                    sb.Clear();
                    count = 0;
                }
                if (count > 0) sb.Append(';');
                sb.Append(seg);
                count++;
            }
            if (sb.Length > 0)
                ZedIndustryDirectNet.SendText("CELL_UP|" + sb.ToString());
        }

        internal static void NotifyCellRemoved(IReadOnlyList<(int kind, int gx, int gy, int z)> removed)
        {
            if (!IsHost || removed == null || removed.Count == 0 || !ZedIndustryDirectNet.HasConnectedClients()) return;
            var sb = new StringBuilder(256);
            int count = 0;
            for (int i = 0; i < removed.Count; i++)
            {
                var r = removed[i];
                string seg = $"{r.kind},{r.gx},{r.gy},{r.z}";
                if (sb.Length > 0 && sb.Length + seg.Length + 12 > TEXT_SLICE_LIMIT)
                {
                    ZedIndustryDirectNet.SendText("CELL_DEL|" + sb.ToString());
                    sb.Clear();
                    count = 0;
                }
                if (count > 0) sb.Append(';');
                sb.Append(seg);
                count++;
            }
            if (sb.Length > 0)
                ZedIndustryDirectNet.SendText("CELL_DEL|" + sb.ToString());
        }

        internal static bool IsMachineHeldByRemoteClient(TerrainObject obj)
        {
            if (!IsHost || obj?.objectData == null) return false;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            if (string.IsNullOrEmpty(key)) return false;
            if (!_hostInvLeases.TryGetValue(key, out var lease) || lease == null) return false;
            if (!ZedIndustryDirectNet.IsPeerConnectedSeated(lease.OwnerPeer))
            {
                _hostInvLeases.Remove(key);
                return false;
            }
            return true;
        }

        private static string BuildCfgPayload()
        {
            var s = IndustryPersistence.CurrentStore;
            return $"CFG|{(s.BeltPushCharacters ? 1 : 0)}|{(s.AutoSaveFuelWhenStorageFull ? 1 : 0)}|{(s.LegacyWirelessPowerCompat ? 1 : 0)}";
        }

        private static void HostSendFullSnapshotToPeer(NetPeer peer)
        {
            if (!ZedIndustryDirectNet.IsPeerConnectedSeated(peer)) return;
            var store = IndustryPersistence.CurrentStore;

            EnqueuePacedText(peer, "SYNC_BEGIN");
            EnqueuePacedText(peer, BuildCfgPayload());

            // 1. Conduits
            if (store.ConduitCells != null && store.ConduitCells.Count > 0)
            {
                var sb = new StringBuilder(TEXT_SLICE_LIMIT);
                int cnt = 0;
                for (int i = 0; i < store.ConduitCells.Count; i++)
                {
                    var c = store.ConduitCells[i];
                    if (c == null) continue;
                    string seg = EncodeCellCompact(c);
                    if (cnt > 0 && sb.Length + seg.Length + 16 > TEXT_SLICE_LIMIT)
                    {
                        EnqueuePacedText(peer, "CELL_SNAP|" + sb.ToString());
                        sb.Clear();
                        cnt = 0;
                    }
                    if (cnt > 0) sb.Append(';');
                    sb.Append(seg);
                    cnt++;
                }
                if (sb.Length > 0) EnqueuePacedText(peer, "CELL_SNAP|" + sb.ToString());
            }

            // 2. Machines
            if (store.Machines != null && store.Machines.Count > 0)
            {
                var sb = new StringBuilder(TEXT_SLICE_LIMIT);
                int cnt = 0;
                foreach (var kv in store.Machines)
                {
                    var m = kv.Value;
                    if (m == null) continue;
                    string seg = EncodeMachineRecord(m);
                    if (cnt > 0 && sb.Length + seg.Length + 16 > TEXT_SLICE_LIMIT)
                    {
                        EnqueuePacedText(peer, "MACH_SNAP|" + sb.ToString());
                        sb.Clear();
                        cnt = 0;
                    }
                    if (cnt > 0) sb.Append('^');
                    sb.Append(seg);
                    cnt++;
                }
                if (sb.Length > 0) EnqueuePacedText(peer, "MACH_SNAP|" + sb.ToString());
            }

            // 3. Chunk Deposits (only worth-persisting prospected/depleted chunks)
            if (store.Deposits != null && store.Deposits.Count > 0)
            {
                var sb = new StringBuilder(TEXT_SLICE_LIMIT);
                int cnt = 0;
                foreach (var kv in store.Deposits)
                {
                    var d = kv.Value;
                    if (!IndustryWorldGen.IsDepositWorthPersisting(d)) continue;
                    _hostLastSentReserves[d.ChunkKey] = d.RemainingReserves;
                    string seg = EncodeDepositRecord(d);
                    if (cnt > 0 && sb.Length + seg.Length + 16 > TEXT_SLICE_LIMIT)
                    {
                        EnqueuePacedText(peer, "DEP_SNAP|" + sb.ToString());
                        sb.Clear();
                        cnt = 0;
                    }
                    if (cnt > 0) sb.Append('^');
                    sb.Append(seg);
                    cnt++;
                }
                if (sb.Length > 0) EnqueuePacedText(peer, "DEP_SNAP|" + sb.ToString());
            }

            // 4. Tapped Trees
            if (store.TappedTrees != null && store.TappedTrees.Count > 0)
            {
                var sb = new StringBuilder(TEXT_SLICE_LIMIT);
                int cnt = 0;
                foreach (var kv in store.TappedTrees)
                {
                    var t = kv.Value;
                    if (t == null || !t.IsTapped) continue;
                    string seg = EncodeTreeRecord(t);
                    if (cnt > 0 && sb.Length + seg.Length + 16 > TEXT_SLICE_LIMIT)
                    {
                        EnqueuePacedText(peer, "TREE_SNAP|" + sb.ToString());
                        sb.Clear();
                        cnt = 0;
                    }
                    if (cnt > 0) sb.Append('^');
                    sb.Append(seg);
                    cnt++;
                }
                if (sb.Length > 0) EnqueuePacedText(peer, "TREE_SNAP|" + sb.ToString());
            }

            // 5. Transit Items
            string allTransit = BuildTransitPayload(store.TransitItems);
            if (!string.IsNullOrEmpty(allTransit))
                EnqueueBatchedTransitText(peer, allTransit);

            EnqueuePacedText(peer, "SYNC_DONE");
        }

        private static void HostTickDeltaSync(IReadOnlyList<TerrainObject> liveMachines)
        {
            var store = IndustryPersistence.CurrentStore;

            // 1. Machine state + visual diffs
            if (liveMachines != null && liveMachines.Count > 0)
            {
                var sb = new StringBuilder(2048);
                int changedCount = 0;
                for (int i = 0; i < liveMachines.Count; i++)
                {
                    var obj = liveMachines[i];
                    if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) continue;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null || string.IsNullOrEmpty(rec.MachineKey)) continue;

                    _hostKnownMachineKeys.Add(rec.MachineKey);
                    string sig = BuildMachineSig(rec);
                    if (_hostMachSigCache.TryGetValue(rec.MachineKey, out string prevSig) &&
                        string.Equals(prevSig, sig, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    _hostMachSigCache[rec.MachineKey] = sig;

                    string seg = EncodeMachineRecord(rec);
                    if (changedCount > 0 && (sb.Length + seg.Length + 16 > TEXT_SLICE_LIMIT || changedCount >= 18))
                    {
                        ZedIndustryDirectNet.SendText("MACH_DELTA|" + sb.ToString());
                        sb.Clear();
                        changedCount = 0;
                    }
                    if (changedCount > 0) sb.Append('^');
                    sb.Append(seg);
                    changedCount++;
                }
                if (sb.Length > 0)
                    ZedIndustryDirectNet.SendText("MACH_DELTA|" + sb.ToString());
            }

            // 2. Transit items delta
            string transitPayload = BuildTransitPayload(store.TransitItems);
            if (!string.Equals(transitPayload, _hostLastTransitSig, StringComparison.Ordinal))
            {
                _hostLastTransitSig = transitPayload;
                if (string.IsNullOrEmpty(transitPayload))
                    ZedIndustryDirectNet.SendText("TRANSIT_SYNC|0|0|1|");
                else
                    EnqueueBatchedTransitText(null, transitPayload, immediateIfSingle: true);
            }

            // 3. Active remote machine inventory pushback (when pipes/belts/production modify an opened machine!)
            if (_hostInvLeases.Count > 0)
            {
                float now = Time.unscaledTime;
                var deadKeys = new List<string>(2);
                foreach (var kv in _hostInvLeases)
                {
                    var lease = kv.Value;
                    if (lease == null || !ZedIndustryDirectNet.IsPeerConnectedSeated(lease.OwnerPeer))
                    {
                        deadKeys.Add(kv.Key);
                        continue;
                    }
                    if (now < lease.SuppressSyncUntil) continue;

                    var obj = FindLiveMachine(lease.MachineKey, -1, 0f, 0f, 0);
                    if (obj == null || !IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                    {
                        ZedIndustryDirectNet.SendTextToPeer(lease.OwnerPeer, $"INV_KICK|{lease.MachineKey}|missing");
                        deadKeys.Add(kv.Key);
                        continue;
                    }
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
                    var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);

                    byte[] curIn = SerializeInvSafe(inInv);
                    byte[] curOut = SerializeInvSafe(outInv);
                    if (!BytesEqual(curIn, lease.LastInBytes) || !BytesEqual(curOut, lease.LastOutBytes))
                    {
                        lease.LastInBytes = curIn;
                        lease.LastOutBytes = curOut;
                        SendBinaryInvFrameToPeer(lease.OwnerPeer, BIN_INV_SYNC, lease.MachineKey, lease.LastAckClientRev, null, curIn, curOut);
                    }
                }
                for (int i = 0; i < deadKeys.Count; i++) _hostInvLeases.Remove(deadKeys[i]);
            }

            // 4. Periodic check for deposits whose reserve changed significantly
            if (store.Deposits != null && store.Deposits.Count > 0)
            {
                foreach (var kv in store.Deposits)
                {
                    var dep = kv.Value;
                    if (dep == null) continue;
                    if (_hostLastSentReserves.TryGetValue(dep.ChunkKey, out int lastRes))
                    {
                        if (Math.Abs(lastRes - dep.RemainingReserves) >= 2 || (lastRes > 0 && dep.RemainingReserves == 0))
                        {
                            _hostLastSentReserves[dep.ChunkKey] = dep.RemainingReserves;
                            ZedIndustryDirectNet.SendText("DEP_UPD|" + EncodeDepositRecord(dep));
                        }
                    }
                }
            }
        }

        private static void AuditHostInvLeases(float now)
        {
            if (_hostInvLeases.Count == 0) return;
            var removeKeys = new List<string>(4);
            foreach (var kv in _hostInvLeases)
            {
                var lease = kv.Value;
                if (lease == null ||
                    !ZedIndustryDirectNet.IsPeerConnectedSeated(lease.OwnerPeer) ||
                    now - lease.LastActivityAt > 120f)
                {
                    removeKeys.Add(kv.Key);
                }
            }
            for (int i = 0; i < removeKeys.Count; i++) _hostInvLeases.Remove(removeKeys[i]);
        }

        // =====================================================================
        // Client Requests -> Host (Inventory, Config, Chips, Cells, Conduits, Harvest)
        // =====================================================================

        internal static void ClientRequestOpenMachine(TerrainObject obj)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            if (string.IsNullOrEmpty(key)) return;

            if (!string.IsNullOrEmpty(_clientOpenKey) && !string.Equals(_clientOpenKey, key, StringComparison.Ordinal))
            {
                FlushAndCloseClientInvLease();
            }

            _pendingOpenKey = key;
            _pendingOpenSentAt = Time.unscaledTime;
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "INV_OPEN|{0}|{1}|{2:F2}|{3:F2}|{4}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer));
        }

        internal static void NotifyLocalMachinePanelClosing(TerrainObject closingTarget)
        {
            if (!IsClientOnly) return;
            if (!string.IsNullOrEmpty(_clientOpenKey))
                FlushAndCloseClientInvLease();
            if (closingTarget != null) _pendingOpenKey = "";
        }

        private static void FlushAndCloseClientInvLease()
        {
            if (string.IsNullOrEmpty(_clientOpenKey))
            {
                ClearClientInvLeaseLocal();
                return;
            }

            if (IsClientOnly && _clientOpenObj != null)
            {
                ClientPollAndPushInvDiff();
                ZedIndustryDirectNet.SendText("INV_CLOSE|" + _clientOpenKey);
            }
            ClearClientInvLeaseLocal();
        }

        private static void ClientPollAndPushInvDiff()
        {
            if (!IsClientOnly || string.IsNullOrEmpty(_clientOpenKey) || _clientOpenObj == null) return;
            if (!_clientOpenObj.isInUse || _clientOpenObj.isDestroyed || _clientOpenObj.destroyedFlag) return;
            if (!IndustryCatalog.MachinesById.TryGetValue(_clientOpenObj.objectData.objectAttrId, out var def)) return;

            var rec = IndustryPersistence.GetOrCreateMachineState(_clientOpenObj);
            if (rec == null) return;
            var inInv = IndustryMachineRuntime.GetMachineInputInventory(_clientOpenObj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(_clientOpenObj, def, rec);

            byte[] curIn = SerializeInvSafe(inInv);
            byte[] curOut = SerializeInvSafe(outInv);
            if (BytesEqual(curIn, _clientLastInBytes) && BytesEqual(curOut, _clientLastOutBytes))
                return;

            _clientLastInBytes = curIn;
            _clientLastOutBytes = curOut;
            _clientPushRev++;
            _clientLastPushAt = Time.unscaledTime;
            SendBinaryInvFrame(BIN_INV_PUSH, _clientOpenKey, _clientPushRev, curIn, curOut);
        }

        internal static void ClientSendPowerSwitch(TerrainObject obj, bool newOn)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_POWER|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, newOn ? 1 : 0));
        }

        internal static void ClientSendNetworkPowerSwitch(TerrainObject consoleObj, bool on, bool onlyConsumers)
        {
            if (!IsClientOnly) return;
            string key = consoleObj != null ? IndustryPersistence.GetObjectStableKey(consoleObj) : "";
            ZedIndustryDirectNet.SendText($"CMD_NET_POWER|{key}|{(on ? 1 : 0)}|{(onlyConsumers ? 1 : 0)}");
        }

        internal static void ClientSendGlobalOption(int optId, bool newVal)
        {
            if (!IsClientOnly) return;
            ZedIndustryDirectNet.SendText($"CMD_GLOBAL_OPT|{optId}|{(newVal ? 1 : 0)}");
        }

        internal static void ClientSendRecipeSelect(TerrainObject obj, string recipeKey, bool startProgress = false)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_RECIPE|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, EncodeStr(recipeKey ?? ""), startProgress ? 1 : 0));
        }

        internal static void ClientSendBatteryMode(TerrainObject obj, int mode)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_BAT_MODE|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, mode));
        }

        internal static void ClientSendAutoAmmoConfig(TerrainObject obj, int ammoItemId, int pressMode)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_AMMO_CFG|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, ammoItemId, pressMode));
        }

        internal static void ClientSendHydroponicSeed(TerrainObject obj, int seedId)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_HYDRO_CFG|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, seedId));
        }

        internal static void ClientSendQuickWater(TerrainObject obj)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_QUICK_WATER|{0}|{1}|{2:F2}|{3:F2}|{4}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer));
        }

        internal static void ClientSendChipAdd(TerrainObject obj, int slotIdx, int chipItemId, bool freeBuild)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            int opSeq = AllocRollback(0, freeBuild ? -1 : chipItemId, freeBuild ? 0 : 1, 0f);
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_CHIP_ADD|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6}|{7}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, slotIdx, freeBuild ? 1 : 0, opSeq));
        }

        internal static void ClientSendChipRemove(TerrainObject obj, int slotIdx)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_CHIP_REM|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, slotIdx));
        }

        internal static void ClientSendCellInsert(TerrainObject obj, int cellItemId, float cellWh)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            int opSeq = AllocRollback(1, cellItemId, 1, cellWh);
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_CELL_IN|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6:F2}|{7}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer, cellItemId, cellWh, opSeq));
        }

        internal static void ClientSendCellEject(TerrainObject obj)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_CELL_OUT|{0}|{1}|{2:F2}|{3:F2}|{4}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer));
        }

        internal static void ClientRequestPackMachine(TerrainObject obj)
        {
            if (!IsClientOnly || obj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(obj);
            Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_PACK_MACH|{0}|{1}|{2:F2}|{3:F2}|{4}",
                key, obj.objectData.objectAttrId, p.x, p.y, obj.objectData.zLayer));
        }

        internal static void ClientSendConduitLay(ConduitKind kind, int z, bool freeBuild, int paidCount, IReadOnlyList<(int x, int y, int dir)> cells)
        {
            if (!IsClientOnly || cells == null || cells.Count == 0) return;
            var sb = new StringBuilder(512);
            for (int i = 0; i < cells.Count; i++)
            {
                if (i > 0) sb.Append(';');
                sb.Append(cells[i].x).Append(',').Append(cells[i].y).Append(',').Append(cells[i].dir);
            }
            int opSeq = AllocRollback(2, freeBuild ? -1 : IndustryCatalog.IdOf(IndustryConduitSystem.GetPartGuidForKindPublic(kind)), freeBuild ? 0 : Math.Max(0, paidCount), 0f);
            ZedIndustryDirectNet.SendText($"CMD_CONDUIT_LAY|{(int)kind}|{z}|{(freeBuild ? 1 : 0)}|{paidCount}|{opSeq}|{sb}");
        }

        internal static void ClientSendConduitConfig(int action, ConduitKind kind, int gx, int gy, int z, int param)
        {
            if (!IsClientOnly) return;
            ZedIndustryDirectNet.SendText($"CMD_CONDUIT_CFG|{action}|{(int)kind}|{gx}|{gy}|{z}|{param}");
        }

        internal static void ClientSendConduitDismantle(ConduitKind kind, int gx, int gy, int z, bool wholeChain, int layerFilter)
        {
            if (!IsClientOnly) return;
            ZedIndustryDirectNet.SendText($"CMD_CONDUIT_DISM|{(int)kind}|{gx}|{gy}|{z}|{(wholeChain ? 1 : 0)}|{layerFilter}");
        }

        internal static void ClientSendTreeOp(int op, TerrainObject treeObj, bool freeBuild, int tapperItemIdIfMount = -1)
        {
            if (!IsClientOnly || treeObj?.objectData == null) return;
            string key = IndustryPersistence.GetObjectStableKey(treeObj);
            Vector3 p = treeObj.transform != null ? treeObj.transform.position : Vector3.zero;
            int opSeq = AllocRollback(3, (op == 0 && !freeBuild) ? tapperItemIdIfMount : -1, (op == 0 && !freeBuild) ? 1 : 0, 0f);
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_TREE_OP|{0}|{1}|{2:F2}|{3:F2}|{4}|{5}|{6}",
                op, key, p.x, p.y, treeObj.objectData.zLayer, freeBuild ? 1 : 0, opSeq));
        }

        internal static void ClientSendMiningCharge(Vector2 worldPos, int z, bool freeBuild, int chargeItemId)
        {
            if (!IsClientOnly) return;
            int opSeq = AllocRollback(4, freeBuild ? -1 : chargeItemId, freeBuild ? 0 : 1, 0f);
            ZedIndustryDirectNet.SendText(string.Format(CultureInfo.InvariantCulture,
                "CMD_MINE_CHARGE|{0:F2}|{1:F2}|{2}|{3}|{4}",
                worldPos.x, worldPos.y, z, freeBuild ? 1 : 0, opSeq));
        }

        private static int AllocRollback(int kind, int itemId, int count, float extraWh)
        {
            int seq = _nextOpSeq++;
            if (itemId >= 0 && count > 0)
            {
                _pendingRollbacks[seq] = new PendingRollbackEntry
                {
                    Kind = kind,
                    ItemId = itemId,
                    Count = count,
                    ExtraWh = extraWh,
                    CreatedAt = Time.unscaledTime,
                };
            }
            return seq;
        }

        internal static void HostSendGrantBundle(NetPeer target, List<ItemData> items, string toastZh, string toastEn)
        {
            if (target == null) return;
            bool hasItems = items != null && items.Count > 0;
            bool hasToast = !string.IsNullOrEmpty(toastZh) || !string.IsNullOrEmpty(toastEn);
            if (!hasItems && !hasToast) return;

            try
            {
                using var ms = new MemoryStream(1024);
                using var bw = new BinaryWriter(ms, Encoding.UTF8);
                bw.Write(BIN_GRANT_BUNDLE);
                bw.Write(toastZh ?? "");
                bw.Write(toastEn ?? "");

                var encodedItems = new List<byte[]>(items != null ? items.Count : 0);
                if (items != null)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        if (it == null || it.itemId < 0) continue;
                        var il = NetContainerSync.SerializeItemData(it);
                        if (il == null || il.Length == 0) continue;
                        byte[] arr = new byte[il.Length];
                        for (int b = 0; b < il.Length; b++) arr[b] = il[b];
                        encodedItems.Add(arr);
                    }
                }
                bw.Write(encodedItems.Count);
                for (int i = 0; i < encodedItems.Count; i++)
                {
                    bw.Write(encodedItems[i].Length);
                    bw.Write(encodedItems[i]);
                }
                bw.Flush();
                byte[] buf = ms.ToArray();
                ZedIndustryDirectNet.SendBinaryToPeer(target, buf, buf.Length);
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn("HostSendGrantBundle failed: " + ex.Message);
            }
        }

        private static void HostSendCmdReject(NetPeer peer, int opSeq, string msgZh, string msgEn)
        {
            if (peer == null) return;
            ZedIndustryDirectNet.SendTextToPeer(peer, $"CMD_REJECT|{opSeq}|{EncodeStr(msgZh)}|{EncodeStr(msgEn)}");
        }

        // =====================================================================
        // Incoming Message Dispatchers (Text & Binary)
        // =====================================================================

        private static void OnTextMessage(int senderPid, NetPeer peer, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] parts = text.Split('|');
            if (parts.Length == 0) return;
            string cmd = parts[0];

            if (IsHost)
            {
                HandleTextOnHost(senderPid, peer, cmd, parts);
                return;
            }
            if (IsClientOnly)
            {
                HandleTextOnClient(cmd, parts);
            }
        }

        private static void OnBinaryMessage(int senderPid, NetPeer peer, byte[] data, int length)
        {
            if (data == null || length < 1) return;
            byte subType = data[0];
            try
            {
                using var ms = new MemoryStream(data, 1, length - 1);
                using var br = new BinaryReader(ms, Encoding.UTF8);

                if (IsHost)
                {
                    if (subType == BIN_INV_PUSH)
                        HandleHostInvPush(senderPid, peer, br);
                    return;
                }

                if (IsClientOnly)
                {
                    switch (subType)
                    {
                        case BIN_INV_OPEN_OK:
                            HandleClientInvOpenOk(br);
                            break;
                        case BIN_INV_SYNC:
                            HandleClientInvSync(br);
                            break;
                        case BIN_GRANT_BUNDLE:
                            HandleClientGrantBundle(br);
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn("IndustryNetSync OnBinaryMessage error: " + ex.Message);
            }
        }

        // =====================================================================
        // Host Command Handlers
        // =====================================================================

        private static void HandleTextOnHost(int senderPid, NetPeer peer, string cmd, string[] p)
        {
            if (peer == null) return;
            var store = IndustryPersistence.CurrentStore;

            switch (cmd)
            {
                case "HELLO":
                    HostSendFullSnapshotToPeer(peer);
                    return;

                case "INV_OPEN":
                {
                    if (p.Length < 6) return;
                    string key = p[1];
                    int attrId = ParseInt(p[2], -1);
                    float wx = ParseFloat(p[3], 0f);
                    float wy = ParseFloat(p[4], 0f);
                    int z = ParseInt(p[5], 0);
                    var obj = FindLiveMachine(key, attrId, wx, wy, z);
                    if (obj == null || !IndustryMachineRuntime.IsMachineBuiltAndReady(obj) ||
                        !IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                    {
                        ZedIndustryDirectNet.SendTextToPeer(peer, $"INV_DENY|{key}|missing");
                        return;
                    }
                    string authKey = IndustryPersistence.GetObjectStableKey(obj);
                    if (IndustryMachineUI.IsSideChipPanelOpen &&
                        IndustryMachineUI.CurrentTarget != null &&
                        IndustryMachineUI.CurrentTarget.Pointer == obj.Pointer)
                    {
                        ZedIndustryDirectNet.SendTextToPeer(peer, $"INV_DENY|{key}|busy");
                        return;
                    }
                    if (_hostInvLeases.TryGetValue(authKey, out var existing) && existing != null)
                    {
                        if (existing.OwnerPeer != null && !ReferenceEquals(existing.OwnerPeer, peer) &&
                            ZedIndustryDirectNet.IsPeerConnectedSeated(existing.OwnerPeer))
                        {
                            ZedIndustryDirectNet.SendTextToPeer(peer, $"INV_DENY|{key}|busy");
                            return;
                        }
                    }

                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null)
                    {
                        ZedIndustryDirectNet.SendTextToPeer(peer, $"INV_DENY|{key}|missing");
                        return;
                    }
                    var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
                    var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
                    byte[] inBytes = SerializeInvSafe(inInv);
                    byte[] outBytes = SerializeInvSafe(outInv);

                    _hostInvLeases[authKey] = new HostInvLease
                    {
                        MachineKey = authKey,
                        OwnerPlayerId = senderPid,
                        OwnerPeer = peer,
                        LastAckClientRev = 0,
                        LastInBytes = inBytes,
                        LastOutBytes = outBytes,
                        OpenedAt = Time.unscaledTime,
                        LastActivityAt = Time.unscaledTime,
                    };

                    SendBinaryInvFrameToPeer(peer, BIN_INV_OPEN_OK, authKey, 0, EncodeMachineRecord(rec), inBytes, outBytes);
                    return;
                }

                case "INV_CLOSE":
                {
                    if (p.Length < 2) return;
                    string key = p[1];
                    if (_hostInvLeases.TryGetValue(key, out var lease) && ReferenceEquals(lease.OwnerPeer, peer))
                        _hostInvLeases.Remove(key);
                    return;
                }

                case "CMD_POWER":
                {
                    if (p.Length < 7) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    rec.PowerSwitchOn = ParseInt(p[6], 1) != 0;
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_NET_POWER":
                {
                    if (p.Length < 4) return;
                    bool on = ParseInt(p[2], 1) != 0;
                    bool onlyCons = ParseInt(p[3], 1) != 0;
                    IndustryPowerAndGrid.SetNetworkMachinesPowerSwitch(null, on, onlyCons);
                    return;
                }

                case "CMD_GLOBAL_OPT":
                {
                    if (p.Length < 3) return;
                    int optId = ParseInt(p[1], -1);
                    bool val = ParseInt(p[2], 0) != 0;
                    if (optId == 0) store.BeltPushCharacters = val;
                    else if (optId == 1) store.AutoSaveFuelWhenStorageFull = val;
                    else if (optId == 2)
                    {
                        store.LegacyWirelessPowerCompat = val;
                        IndustryConduitSystem.MarkTopologyDirty();
                    }
                    IndustryPersistence.Dirty = true;
                    NotifyGlobalConfigChanged();
                    return;
                }

                case "CMD_RECIPE":
                {
                    if (p.Length < 8) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    rec.SelectedRecipeKey = DecodeStr(p[6]);
                    if (ParseInt(p[7], 0) != 0 && rec.Progress < 0.01f)
                        rec.Progress = 0.01f;
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_BAT_MODE":
                {
                    if (p.Length < 7) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    rec.BatteryMode = Mathf.Clamp(ParseInt(p[6], 0), 0, 2);
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_AMMO_CFG":
                {
                    if (p.Length < 8) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    int ammoId = ParseInt(p[6], -1);
                    int mode = ParseInt(p[7], 0);
                    if (ammoId >= 0) rec.AutoAmmoItemId = ammoId;
                    rec.AutoAmmoPressMode = Mathf.Clamp(mode, 0, 2);
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_HYDRO_CFG":
                {
                    if (p.Length < 7) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    int seedId = ParseInt(p[6], -2);
                    if (rec.HydroponicSeedId != seedId)
                    {
                        rec.HydroponicSeedId = seedId;
                        rec.Progress = 0f;
                        rec.ActiveRecipeKey = "";
                        IndustryPersistence.Dirty = true;
                        HostBroadcastSingleMachine(obj);
                    }
                    return;
                }

                case "CMD_QUICK_WATER":
                {
                    if (p.Length < 6) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    rec.WaterMl = Mathf.Min(2000f, rec.WaterMl + 400f);
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_CHIP_ADD":
                {
                    if (p.Length < 9) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    int slot = ParseInt(p[6], -1);
                    int opSeq = ParseInt(p[8], 0);
                    if (obj == null || slot < 0 || slot > 2)
                    {
                        HostSendCmdReject(peer, opSeq, "机器已不存在，芯片已退回背包。", "Machine missing; chip returned.");
                        return;
                    }
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    int cur = slot == 0 ? rec.UpgradeSpeed : (slot == 1 ? rec.UpgradeEnergy : rec.UpgradeMuffler);
                    if (cur >= 4)
                    {
                        HostSendCmdReject(peer, opSeq, "该芯片槽位已插满 4 张，芯片已退回。", "Chip slot is already full (4/4).");
                        return;
                    }
                    if (slot == 0) rec.UpgradeSpeed = cur + 1;
                    else if (slot == 1) rec.UpgradeEnergy = cur + 1;
                    else rec.UpgradeMuffler = cur + 1;
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_CHIP_REM":
                {
                    if (p.Length < 7) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    int slot = ParseInt(p[6], -1);
                    if (obj == null || slot < 0 || slot > 2) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null) return;
                    int cur = slot == 0 ? rec.UpgradeSpeed : (slot == 1 ? rec.UpgradeEnergy : rec.UpgradeMuffler);
                    if (cur <= 0) return;

                    if (slot == 0) rec.UpgradeSpeed = cur - 1;
                    else if (slot == 1) rec.UpgradeEnergy = cur - 1;
                    else rec.UpgradeMuffler = cur - 1;
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);

                    string guid = slot == 0 ? IndustryCatalog.G_PART_UPG_SPEED : (slot == 1 ? IndustryCatalog.G_PART_UPG_ENERGY : IndustryCatalog.G_PART_UPG_MUFFLER);
                    int chipId = IndustryCatalog.IdOf(guid);
                    var im = ItemManager.instance;
                    var attr = im != null ? im.FindItemAttrById(chipId) : null;
                    if (im != null && attr != null)
                    {
                        var it = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                        it.itemId = chipId;
                        it.itemNumberFloat = 1f;
                        _bundleScratch.Clear();
                        _bundleScratch.Add(it);
                        HostSendGrantBundle(peer, _bundleScratch, "", "");
                    }
                    return;
                }

                case "CMD_CELL_IN":
                {
                    if (p.Length < 9) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    int cellId = ParseInt(p[6], -1);
                    float wh = ParseFloat(p[7], 0f);
                    int opSeq = ParseInt(p[8], 0);
                    if (obj == null || !IndustryEnergyStorageSystem.TryGetPortableCellSpec(cellId, out float maxWh, out _))
                    {
                        HostSendCmdReject(peer, opSeq, "设备或电池参数无效，便携储能块已退回。", "Invalid machine/cell; refunded.");
                        return;
                    }
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null || IndustryEnergyStorageSystem.HasInstalledCell(rec))
                    {
                        HostSendCmdReject(peer, opSeq, "设备电池槽已被占用，储能块已退回。", "Cell slot already occupied; refunded.");
                        return;
                    }
                    rec.InstalledCellItemId = cellId;
                    rec.InstalledCellWh = Mathf.Clamp(wh, 0f, maxWh);
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);
                    return;
                }

                case "CMD_CELL_OUT":
                {
                    if (p.Length < 6) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null) return;
                    var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                    if (rec == null || !IndustryEnergyStorageSystem.HasInstalledCell(rec)) return;
                    int id = rec.InstalledCellItemId;
                    float wh = Mathf.Max(0f, rec.InstalledCellWh);
                    rec.InstalledCellItemId = -1;
                    rec.InstalledCellWh = 0f;
                    IndustryPersistence.Dirty = true;
                    HostBroadcastSingleMachine(obj);

                    var cell = IndustryEnergyStorageSystem.CreatePortableCellItem(id, wh);
                    if (cell != null)
                    {
                        _bundleScratch.Clear();
                        _bundleScratch.Add(cell);
                        string ew = IndustryEnergyStorageSystem.FormatEnergyWh(wh);
                        HostSendGrantBundle(peer, _bundleScratch,
                            $"已无损弹出便携储能块（余电 {ew}）。",
                            $"Ejected Energy Cell ({ew} remaining).");
                    }
                    return;
                }

                case "CMD_PACK_MACH":
                {
                    if (p.Length < 6) return;
                    var obj = FindLiveMachine(p[1], ParseInt(p[2], -1), ParseFloat(p[3], 0f), ParseFloat(p[4], 0f), ParseInt(p[5], 0));
                    if (obj == null || !IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) return;

                    try
                    {
                        if (!NetBuildPermission.HostCanModify(senderPid, obj.objectData.ownerId))
                        {
                            HostSendCmdReject(peer, 0, "没有权限拆除他人受保护的工业设备！", "No permission to pack protected machine!");
                            return;
                        }
                    }
                    catch { }

                    IndustryMachineRuntime.HostExecutePackUpMachine(obj, peer);
                    return;
                }

                case "CMD_CONDUIT_LAY":
                {
                    if (p.Length < 7) return;
                    int kindInt = ParseInt(p[1], 0);
                    int z = ParseInt(p[2], 0);
                    bool freeBuild = ParseInt(p[3], 0) != 0;
                    int paidCount = Math.Max(0, ParseInt(p[4], 0));
                    string rawCells = p[6];
                    if (kindInt < 0 || kindInt > 3 || string.IsNullOrEmpty(rawCells)) return;

                    var reqCells = new List<(int x, int y, int dir)>(64);
                    string[] items = rawCells.Split(';');
                    for (int i = 0; i < items.Length; i++)
                    {
                        string[] c3 = items[i].Split(',');
                        if (c3.Length < 3) continue;
                        if (int.TryParse(c3[0], out int gx) && int.TryParse(c3[1], out int gy) && int.TryParse(c3[2], out int dir))
                            reqCells.Add((gx, gy, dir & 3));
                    }
                    if (reqCells.Count == 0) return;

                    _cellChangedScratch.Clear();
                    var kind = (ConduitKind)kindInt;
                    IndustryConduitSystem.HostApplyLayConduits(senderPid, kind, z, freeBuild, reqCells, _cellChangedScratch, out int placedCount, out _);
                    if (_cellChangedScratch.Count > 0)
                        NotifyCellUpsert(_cellChangedScratch);

                    int duplicateRefund = freeBuild ? 0 : Math.Max(0, paidCount - placedCount);
                    if (duplicateRefund > 0)
                    {
                        int partId = IndustryCatalog.IdOf(IndustryConduitSystem.GetPartGuidForKindPublic(kind));
                        _bundleScratch.Clear();
                        BuildStackedItemList(partId, duplicateRefund, _bundleScratch);
                        HostSendGrantBundle(peer, _bundleScratch, "", "");
                    }
                    return;
                }

                case "CMD_CONDUIT_CFG":
                {
                    if (p.Length < 7) return;
                    int action = ParseInt(p[1], 0);
                    int kindInt = ParseInt(p[2], 0);
                    int gx = ParseInt(p[3], 0);
                    int gy = ParseInt(p[4], 0);
                    int z = ParseInt(p[5], 0);
                    int param = ParseInt(p[6], 0);
                    if (kindInt < 0 || kindInt > 3) return;
                    _cellChangedScratch.Clear();
                    IndustryConduitSystem.HostApplyConfigureConduit(action, (ConduitKind)kindInt, gx, gy, z, param, _cellChangedScratch, out string tZh, out string tEn);
                    if (_cellChangedScratch.Count > 0)
                    {
                        NotifyCellUpsert(_cellChangedScratch);
                        if (action == 1) HostForceTransitSyncNow();
                    }
                    if (!string.IsNullOrEmpty(tZh))
                        HostSendGrantBundle(peer, null, tZh, tEn);
                    return;
                }

                case "CMD_CONDUIT_DISM":
                {
                    if (p.Length < 7) return;
                    int kindInt = ParseInt(p[1], 0);
                    int gx = ParseInt(p[2], 0);
                    int gy = ParseInt(p[3], 0);
                    int z = ParseInt(p[4], 0);
                    bool wholeChain = ParseInt(p[5], 0) != 0;
                    int layerFilter = ParseInt(p[6], -1);
                    if (kindInt < 0 || kindInt > 3) return;

                    _bundleScratch.Clear();
                    _cellRemovedScratch.Clear();
                    IndustryConduitSystem.HostApplyDismantleConduits((ConduitKind)kindInt, gx, gy, z, wholeChain, layerFilter, _bundleScratch, _cellRemovedScratch, out string dZh, out string dEn);
                    if (_cellRemovedScratch.Count > 0)
                    {
                        NotifyCellRemoved(_cellRemovedScratch);
                        HostForceTransitSyncNow();
                    }
                    if (_bundleScratch.Count > 0 || !string.IsNullOrEmpty(dZh))
                        HostSendGrantBundle(peer, _bundleScratch, dZh, dEn);
                    return;
                }

                case "CMD_TREE_OP":
                {
                    if (p.Length < 8) return;
                    int op = ParseInt(p[1], 0);
                    string treeKey = p[2];
                    float wx = ParseFloat(p[3], 0f);
                    float wy = ParseFloat(p[4], 0f);
                    int z = ParseInt(p[5], 0);
                    bool freeBuild = ParseInt(p[6], 0) != 0;
                    int opSeq = ParseInt(p[7], 0);

                    var treeObj = FindLiveLatexPine(treeKey, wx, wy, z);
                    if (treeObj == null)
                    {
                        HostSendCmdReject(peer, opSeq, "目标橡胶脂松不存在或已砍倒。", "Target rubber pine missing.");
                        return;
                    }
                    if (!IndustryHarvestOverhaul.HostApplyTreeOp(op, treeObj, peer, freeBuild, out string rejZh, out string rejEn))
                    {
                        HostSendCmdReject(peer, opSeq, rejZh, rejEn);
                    }
                    return;
                }

                case "CMD_MINE_CHARGE":
                {
                    if (p.Length < 6) return;
                    float wx = ParseFloat(p[1], 0f);
                    float wy = ParseFloat(p[2], 0f);
                    int z = ParseInt(p[3], 0);
                    IndustryHarvestOverhaul.HostQueueMiningCharge(wx, wy, z);
                    return;
                }
            }
        }

        private static void HostForceTransitSyncNow()
        {
            if (!IsHost || !ZedIndustryDirectNet.HasConnectedClients()) return;
            string p = BuildTransitPayload(IndustryPersistence.CurrentStore.TransitItems);
            _hostLastTransitSig = p;
            if (string.IsNullOrEmpty(p))
                ZedIndustryDirectNet.SendText("TRANSIT_SYNC|0|0|1|");
            else
                EnqueueBatchedTransitText(null, p, immediateIfSingle: true);
        }

        private static void HandleHostInvPush(int senderPid, NetPeer peer, BinaryReader br)
        {
            string key = br.ReadString();
            int clientRev = br.ReadInt32();
            int inLen = br.ReadInt32();
            byte[] inBytes = inLen > 0 ? br.ReadBytes(inLen) : Array.Empty<byte>();
            int outLen = br.ReadInt32();
            byte[] outBytes = outLen > 0 ? br.ReadBytes(outLen) : Array.Empty<byte>();

            if (string.IsNullOrEmpty(key) || !_hostInvLeases.TryGetValue(key, out var lease) || lease == null)
                return;
            if (!ReferenceEquals(lease.OwnerPeer, peer))
                return;

            lease.LastActivityAt = Time.unscaledTime;
            lease.SuppressSyncUntil = Time.unscaledTime + 0.35f;
            lease.LastAckClientRev = clientRev;

            var obj = FindLiveMachine(key, -1, 0f, 0f, 0);
            if (obj == null || !IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                return;
            var rec = IndustryPersistence.GetOrCreateMachineState(obj);
            if (rec == null) return;

            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);

            if (inInv != null) ApplyBytesToInventory(inInv, inBytes);
            if (outInv != null && (inInv == null || outInv.Pointer != inInv.Pointer))
                ApplyBytesToInventory(outInv, outBytes);

            IndustryMachineRuntime.MarkMachineChunkDirty(obj);
            lease.LastInBytes = SerializeInvSafe(inInv);
            lease.LastOutBytes = SerializeInvSafe(outInv);
            ZedIndustryDirectNet.SendTextToPeer(peer, $"INV_ACK|{key}|{clientRev}");
        }

        // =====================================================================
        // Client Packet Handlers
        // =====================================================================

        private static void HandleTextOnClient(string cmd, string[] p)
        {
            var store = IndustryPersistence.CurrentStore;

            switch (cmd)
            {
                case "SYNC_BEGIN":
                    IndustryPersistence.ResetClientMemoryStoreForSync();
                    IndustryConduitSystem.RebuildIndexFromStore();
                    _clientVisualCache.Clear();
                    _clientInitialSynced = false;
                    return;

                case "CFG":
                    if (p.Length >= 4)
                    {
                        store.BeltPushCharacters = ParseInt(p[1], 1) != 0;
                        store.AutoSaveFuelWhenStorageFull = ParseInt(p[2], 1) != 0;
                        bool nextWire = ParseInt(p[3], 0) != 0;
                        if (store.LegacyWirelessPowerCompat != nextWire)
                        {
                            store.LegacyWirelessPowerCompat = nextWire;
                            IndustryConduitSystem.MarkTopologyDirty();
                        }
                    }
                    return;

                case "CELL_SNAP":
                case "CELL_UP":
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[1]))
                    {
                        ApplyCellsUpsertPayload(p[1]);
                    }
                    return;

                case "CELL_DEL":
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[1]))
                    {
                        ApplyCellsDeletePayload(p[1]);
                    }
                    return;

                case "MACH_SNAP":
                case "MACH_DELTA":
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[1]))
                    {
                        ApplyMachinesPayload(p[1]);
                    }
                    return;

                case "MACH_REM":
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[1]))
                    {
                        string rk = p[1];
                        store.Machines.Remove(rk);
                        _clientVisualCache.Remove(rk);
                        if (string.Equals(_clientOpenKey, rk, StringComparison.Ordinal))
                        {
                            ClearClientInvLeaseLocal();
                            if (IndustryMachineUI.IsSideChipPanelOpen)
                                IndustryMachineUI.CloseAllIncludingVanilla();
                        }
                    }
                    return;

                case "DEP_SNAP":
                case "DEP_UPD":
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[1]))
                    {
                        ApplyDepositsPayload(p[1]);
                    }
                    return;

                case "TREE_SNAP":
                case "TREE_UPD":
                    if (p.Length >= 2 && !string.IsNullOrEmpty(p[1]))
                    {
                        ApplyTreesPayload(p[1]);
                    }
                    return;

                case "TRANSIT_SNAP":
                case "TRANSIT_SYNC":
                    HandleClientTransitText(p);
                    return;

                case "SYNC_DONE":
                    _clientInitialSynced = true;
                    IndustryConduitSystem.RebuildIndexFromStore();
                    IndustryConduitSystem.MarkTopologyDirty();
                    ZedIndustryPlugin.LogInfo(IndustryL10n.L(
                        $"[联机] 已完成工业全网同步（管带 {store.ConduitCells.Count} 节 / 机器 {store.Machines.Count} 台 / 矿区 {store.Deposits.Count} 处）。",
                        $"[MP Sync] Synced world factory ({store.ConduitCells.Count} conduits, {store.Machines.Count} machines, {store.Deposits.Count} deposits)."));
                    return;

                case "INV_DENY":
                    if (p.Length >= 3)
                    {
                        if (string.Equals(_pendingOpenKey, p[1], StringComparison.Ordinal))
                            _pendingOpenKey = "";
                        string why = p[2];
                        ZedIndustryPlugin.ShowToast(
                            why == "busy"
                                ? IndustryL10n.L("队友正在操作该机器仓库，请稍候！", "A teammate is currently accessing this machine!")
                                : IndustryL10n.L("该工业设备当前无法打开或已被拆除。", "This machine is unavailable or was dismantled."),
                            false);
                    }
                    return;

                case "INV_ACK":
                    if (p.Length >= 3 && string.Equals(p[1], _clientOpenKey, StringComparison.Ordinal))
                    {
                        int ack = ParseInt(p[2], 0);
                        if (ack > _clientAckRev) _clientAckRev = ack;
                    }
                    return;

                case "INV_KICK":
                    if (p.Length >= 2 && string.Equals(p[1], _clientOpenKey, StringComparison.Ordinal))
                    {
                        ClearClientInvLeaseLocal();
                        IndustryMachineUI.CloseAllIncludingVanilla();
                        ZedIndustryPlugin.ShowToast(IndustryL10n.L("该设备已被拆收或移除，界面已自动关闭。", "Machine was removed; panel closed."), false);
                    }
                    return;

                case "CMD_REJECT":
                    if (p.Length >= 4)
                    {
                        int opSeq = ParseInt(p[1], 0);
                        string zh = DecodeStr(p[2]);
                        string en = DecodeStr(p[3]);
                        if (_pendingRollbacks.TryGetValue(opSeq, out var rb))
                        {
                            _pendingRollbacks.Remove(opSeq);
                            RefundRollbackItem(rb);
                        }
                        if (!string.IsNullOrEmpty(zh) || !string.IsNullOrEmpty(en))
                            ZedIndustryPlugin.ShowToast(IndustryL10n.Pick(zh, en), false);
                    }
                    return;
            }
        }

        private static void HandleClientInvOpenOk(BinaryReader br)
        {
            string key = br.ReadString();
            int initRev = br.ReadInt32();
            string recEncoded = br.ReadString();
            int inLen = br.ReadInt32();
            byte[] inBytes = inLen > 0 ? br.ReadBytes(inLen) : Array.Empty<byte>();
            int outLen = br.ReadInt32();
            byte[] outBytes = outLen > 0 ? br.ReadBytes(outLen) : Array.Empty<byte>();

            _pendingOpenKey = "";
            if (!string.IsNullOrEmpty(recEncoded))
                ApplyMachinesPayload(recEncoded);

            var rec = IndustryPersistence.CurrentStore.Machines.TryGetValue(key, out var r) ? r : null;
            var obj = FindLiveMachine(key, rec != null ? rec.AttrId : -1, rec != null ? rec.WorldX : 0f, rec != null ? rec.WorldY : 0f, rec != null ? rec.ZLayer : 0);
            if (obj == null || !IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
            {
                ZedIndustryDirectNet.SendText("INV_CLOSE|" + key);
                return;
            }
            if (rec == null) rec = IndustryPersistence.GetOrCreateMachineState(obj);

            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
            if (inInv != null) ApplyBytesToInventory(inInv, inBytes);
            if (outInv != null && (inInv == null || outInv.Pointer != inInv.Pointer))
                ApplyBytesToInventory(outInv, outBytes);

            _clientOpenKey = key;
            _clientOpenObj = obj;
            _clientLastInBytes = SerializeInvSafe(inInv);
            _clientLastOutBytes = SerializeInvSafe(outInv);
            _clientPushRev = initRev;
            _clientAckRev = initRev;
            _clientLastPushAt = 0f;
            _nextClientInvPollAt = Time.unscaledTime + 0.12f;

            IndustryMachineUI.OpenLocalAfterNetGrant(obj);
        }

        private static void HandleClientInvSync(BinaryReader br)
        {
            string key = br.ReadString();
            int hostLastAck = br.ReadInt32();
            int inLen = br.ReadInt32();
            byte[] inBytes = inLen > 0 ? br.ReadBytes(inLen) : Array.Empty<byte>();
            int outLen = br.ReadInt32();
            byte[] outBytes = outLen > 0 ? br.ReadBytes(outLen) : Array.Empty<byte>();

            if (!string.Equals(key, _clientOpenKey, StringComparison.Ordinal) || _clientOpenObj == null)
                return;

            // Anti-rubber-banding guard while client's recent edits are still in flight
            if (hostLastAck < _clientPushRev && Time.unscaledTime - _clientLastPushAt < 0.85f)
                return;

            if (!IndustryCatalog.MachinesById.TryGetValue(_clientOpenObj.objectData.objectAttrId, out var def))
                return;
            var rec = IndustryPersistence.GetOrCreateMachineState(_clientOpenObj);
            var inInv = IndustryMachineRuntime.GetMachineInputInventory(_clientOpenObj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(_clientOpenObj, def, rec);

            if (inInv != null) ApplyBytesToInventory(inInv, inBytes);
            if (outInv != null && (inInv == null || outInv.Pointer != inInv.Pointer))
                ApplyBytesToInventory(outInv, outBytes);

            _clientLastInBytes = SerializeInvSafe(inInv);
            _clientLastOutBytes = SerializeInvSafe(outInv);
            _nextClientInvPollAt = Time.unscaledTime + 0.12f;
        }

        private static void HandleClientGrantBundle(BinaryReader br)
        {
            string toastZh = br.ReadString();
            string toastEn = br.ReadString();
            int count = br.ReadInt32();
            if (count < 0 || count > 256) count = 0;

            Vector2 pos = GameController.instance?.playerCharacter != null
                ? (Vector2)GameController.instance.playerCharacter.transform.position
                : Vector2.zero;

            for (int i = 0; i < count; i++)
            {
                int len = br.ReadInt32();
                if (len <= 0 || len > 1024 * 256) continue;
                byte[] itemBytes = br.ReadBytes(len);
                try
                {
                    var il = new Il2CppStructArray<byte>(itemBytes.Length);
                    for (int b = 0; b < itemBytes.Length; b++) il[b] = itemBytes[b];
                    var itemData = NetContainerSync.DeserializeItemData(il);
                    if (itemData != null && itemData.itemId >= 0)
                        IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(itemData, pos);
                }
                catch { }
            }

            try { GameController.instance?.RefreshInventoryPanels(); } catch { }
            if (!string.IsNullOrEmpty(toastZh) || !string.IsNullOrEmpty(toastEn))
                ZedIndustryPlugin.ShowToast(IndustryL10n.Pick(toastZh, toastEn), count > 0);
        }

        private static void RefundRollbackItem(PendingRollbackEntry rb)
        {
            if (rb == null || rb.ItemId < 0 || rb.Count <= 0) return;
            Vector2 pos = GameController.instance?.playerCharacter != null
                ? (Vector2)GameController.instance.playerCharacter.transform.position
                : Vector2.zero;
            if (IndustryEnergyStorageSystem.IsPortableCellItemId(rb.ItemId))
            {
                var cell = IndustryEnergyStorageSystem.CreatePortableCellItem(rb.ItemId, rb.ExtraWh);
                if (cell != null)
                {
                    IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(cell, pos);
                    return;
                }
            }
            IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(rb.ItemId, rb.Count, pos);
        }

        // =====================================================================
        // Entity Resolution & Serialization Helpers
        // =====================================================================

        internal static TerrainObject FindLiveMachine(string machineKey, int attrIdHint, float wx, float wy, int zLayer)
        {
            var live = IndustryManager.GetLiveMachinesSnapshot();
            if (live != null)
            {
                for (int i = 0; i < live.Count; i++)
                {
                    var m = live[i];
                    if (m?.objectData == null || !m.isInUse || m.isDestroyed || m.destroyedFlag) continue;
                    if (!string.IsNullOrEmpty(machineKey) &&
                        string.Equals(m.objectData.terrainObejctGUID, machineKey, StringComparison.Ordinal))
                    {
                        return m;
                    }
                }
                if (attrIdHint >= 0)
                {
                    Vector2 target = new Vector2(wx, wy);
                    TerrainObject best = null;
                    float bestD = 0.48f;
                    for (int i = 0; i < live.Count; i++)
                    {
                        var m = live[i];
                        if (m?.objectData == null || !m.isInUse || m.isDestroyed || m.destroyedFlag) continue;
                        if (m.objectData.objectAttrId != attrIdHint || m.objectData.zLayer != zLayer) continue;
                        if (m.transform == null) continue;
                        float d = Vector2.Distance((Vector2)m.transform.position, target);
                        if (d <= bestD)
                        {
                            bestD = d;
                            best = m;
                        }
                    }
                    if (best != null)
                    {
                        if (IsClientOnly && !string.IsNullOrEmpty(machineKey))
                            best.objectData.terrainObejctGUID = machineKey;
                        return best;
                    }
                }
            }
            return null;
        }

        internal static TerrainObject FindLiveLatexPine(string treeKey, float wx, float wy, int zLayer)
        {
            var all = TerrainObject.LiveInstancesForLookup;
            if (all == null) return null;
            Vector2 target = new Vector2(wx, wy);
            TerrainObject best = null;
            float bestD = 0.50f;
            for (int i = 0; i < all.Count; i++)
            {
                var t = all[i];
                if (t?.objectData == null || !t.isInUse || t.isDestroyed || t.destroyedFlag) continue;
                if (t.objectData.objectAttrId != IndustryCatalog.ID_TREE_LATEX_PINE) continue;
                if (!string.IsNullOrEmpty(treeKey) &&
                    string.Equals(t.objectData.terrainObejctGUID, treeKey, StringComparison.Ordinal))
                {
                    return t;
                }
                if (t.objectData.zLayer == zLayer && t.transform != null)
                {
                    float d = Vector2.Distance((Vector2)t.transform.position, target);
                    if (d <= bestD)
                    {
                        bestD = d;
                        best = t;
                    }
                }
            }
            if (best != null && IsClientOnly && !string.IsNullOrEmpty(treeKey))
                best.objectData.terrainObejctGUID = treeKey;
            return best;
        }

        private static string EncodeCellCompact(ConduitCellRecord c)
        {
            return $"{c.Kind},{c.GridX},{c.GridY},{c.ZLayer},{c.Dir},{c.PortE},{c.PortN},{c.PortW},{c.PortS},{c.FilterItemId}";
        }

        private static void ApplyCellsUpsertPayload(string payload)
        {
            var store = IndustryPersistence.CurrentStore;
            string[] items = payload.Split(';');
            bool changed = false;
            for (int i = 0; i < items.Length; i++)
            {
                string[] f = items[i].Split(',');
                if (f.Length < 10) continue;
                int kind = ParseInt(f[0], -1);
                if (kind < 0 || kind > 3) continue;
                int gx = ParseInt(f[1], 0);
                int gy = ParseInt(f[2], 0);
                int z = ParseInt(f[3], 0);
                int dir = ParseInt(f[4], 0);
                int pe = ParseInt(f[5], 0);
                int pn = ParseInt(f[6], 0);
                int pw = ParseInt(f[7], 0);
                int ps = ParseInt(f[8], 0);
                int flt = ParseInt(f[9], -1);

                ConduitCellRecord target = null;
                for (int k = 0; k < store.ConduitCells.Count; k++)
                {
                    var ex = store.ConduitCells[k];
                    if (ex != null && ex.Kind == kind && ex.GridX == gx && ex.GridY == gy && ex.ZLayer == z)
                    {
                        target = ex;
                        break;
                    }
                }
                if (target == null)
                {
                    target = new ConduitCellRecord { Kind = kind, GridX = gx, GridY = gy, ZLayer = z };
                    store.ConduitCells.Add(target);
                }
                target.Dir = dir;
                target.PortE = pe;
                target.PortN = pn;
                target.PortW = pw;
                target.PortS = ps;
                target.FilterItemId = flt;
                changed = true;
            }
            if (changed)
            {
                IndustryConduitSystem.RebuildIndexFromStore();
                IndustryConduitSystem.MarkTopologyDirty();
            }
        }

        private static void ApplyCellsDeletePayload(string payload)
        {
            var store = IndustryPersistence.CurrentStore;
            string[] items = payload.Split(';');
            bool changed = false;
            for (int i = 0; i < items.Length; i++)
            {
                string[] f = items[i].Split(',');
                if (f.Length < 4) continue;
                int kind = ParseInt(f[0], -1);
                int gx = ParseInt(f[1], 0);
                int gy = ParseInt(f[2], 0);
                int z = ParseInt(f[3], 0);
                for (int k = store.ConduitCells.Count - 1; k >= 0; k--)
                {
                    var ex = store.ConduitCells[k];
                    if (ex != null && ex.Kind == kind && ex.GridX == gx && ex.GridY == gy && ex.ZLayer == z)
                    {
                        store.ConduitCells.RemoveAt(k);
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                IndustryConduitSystem.RebuildIndexFromStore();
                IndustryConduitSystem.MarkTopologyDirty();
            }
        }

        private static string BuildMachineSig(MachineStateRecord rec)
        {
            _hostVisualCache.TryGetValue(rec.MachineKey, out var vs);
            int pQ = Mathf.RoundToInt(rec.Progress * 25f);
            int wQ = Mathf.RoundToInt(rec.WaterMl / 15f);
            int fQ = Mathf.RoundToInt(rec.FuelSec * 0.5f);
            int eQ = Mathf.RoundToInt(rec.StoredEnergyWh / 5f);
            int cwQ = Mathf.RoundToInt(rec.InstalledCellWh / 4f);
            int nwQ = Mathf.RoundToInt(IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec) / 10f);
            int isRun = vs != null && vs.IsRunning ? 1 : 0;
            int glow = vs != null ? (int)vs.GlowState : 0;
            return $"{(rec.PowerSwitchOn ? 1 : 0)}|{rec.SelectedRecipeKey}|{rec.ActiveRecipeKey}|{pQ}|{wQ}|{fQ}|{eQ}|{rec.BatteryMode}|{(rec.StorageEcoStandby ? 1 : 0)}|{rec.InstalledCellItemId}|{cwQ}|{rec.UpgradeSpeed}|{rec.UpgradeEnergy}|{rec.UpgradeMuffler}|{rec.CompostCharges}|{rec.AutoAmmoItemId}|{rec.AutoAmmoPressMode}|{rec.HydroponicSeedId}|{isRun}|{glow}|{nwQ}";
        }

        private static string EncodeMachineRecord(MachineStateRecord rec)
        {
            _hostVisualCache.TryGetValue(rec.MachineKey, out var vs);
            float netW = IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2:F2},{3:F2},{4},{5},{6},{7},{8:F3},{9:F1},{10:F1},{11:F1},{12:F1},{13:F1},{14},{15},{16},{17:F1},{18},{19},{20},{21},{22},{23},{24},{25},{26:F2},{27},{28:F1}",
                EncodeStr(rec.MachineKey),
                rec.AttrId,
                rec.WorldX,
                rec.WorldY,
                rec.ZLayer,
                rec.PowerSwitchOn ? 1 : 0,
                EncodeStr(rec.SelectedRecipeKey ?? ""),
                EncodeStr(rec.ActiveRecipeKey ?? ""),
                rec.Progress,
                rec.WaterMl,
                rec.FuelSec,
                rec.FuelMaxSec,
                rec.CapBufferWh,
                rec.StoredEnergyWh,
                rec.BatteryMode,
                rec.StorageEcoStandby ? 1 : 0,
                rec.InstalledCellItemId,
                rec.InstalledCellWh,
                rec.UpgradeSpeed,
                rec.UpgradeEnergy,
                rec.UpgradeMuffler,
                rec.CompostCharges,
                rec.AutoAmmoItemId,
                rec.AutoAmmoPressMode,
                rec.HydroponicSeedId,
                (vs != null && vs.IsRunning) ? 1 : 0,
                vs != null ? vs.SpeedScale : 1f,
                vs != null ? (int)vs.GlowState : 0,
                netW);
        }

        private static void ApplyMachinesPayload(string payload)
        {
            var store = IndustryPersistence.CurrentStore;
            string[] recs = payload.Split('^');
            for (int i = 0; i < recs.Length; i++)
            {
                if (string.IsNullOrEmpty(recs[i])) continue;
                string[] f = recs[i].Split(',');
                if (f.Length < 29) continue;

                string key = DecodeStr(f[0]);
                if (string.IsNullOrEmpty(key)) continue;

                if (!store.Machines.TryGetValue(key, out var rec) || rec == null)
                {
                    rec = new MachineStateRecord { MachineKey = key };
                    store.Machines[key] = rec;
                }

                rec.AttrId = ParseInt(f[1], rec.AttrId);
                rec.WorldX = ParseFloat(f[2], rec.WorldX);
                rec.WorldY = ParseFloat(f[3], rec.WorldY);
                rec.ZLayer = ParseInt(f[4], rec.ZLayer);
                rec.PowerSwitchOn = ParseInt(f[5], 1) != 0;
                rec.SelectedRecipeKey = DecodeStr(f[6]);
                rec.ActiveRecipeKey = DecodeStr(f[7]);
                rec.Progress = ParseFloat(f[8], 0f);
                rec.WaterMl = ParseFloat(f[9], 0f);
                rec.FuelSec = ParseFloat(f[10], 0f);
                rec.FuelMaxSec = ParseFloat(f[11], 0f);
                rec.CapBufferWh = ParseFloat(f[12], 0f);
                rec.StoredEnergyWh = ParseFloat(f[13], 0f);
                rec.BatteryMode = ParseInt(f[14], 0);
                rec.StorageEcoStandby = ParseInt(f[15], 0) != 0;
                rec.InstalledCellItemId = ParseInt(f[16], -1);
                rec.InstalledCellWh = ParseFloat(f[17], 0f);
                rec.UpgradeSpeed = ParseInt(f[18], 0);
                rec.UpgradeEnergy = ParseInt(f[19], 0);
                rec.UpgradeMuffler = ParseInt(f[20], 0);
                rec.CompostCharges = ParseInt(f[21], 0);
                rec.AutoAmmoItemId = ParseInt(f[22], -1);
                rec.AutoAmmoPressMode = ParseInt(f[23], 0);
                rec.HydroponicSeedId = ParseInt(f[24], -1);

                bool isRun = ParseInt(f[25], 0) != 0;
                float spd = ParseFloat(f[26], 1f);
                int glowInt = ParseInt(f[27], 0);
                float netW = ParseFloat(f[28], 0f);

                if (!_clientVisualCache.TryGetValue(key, out var vs) || vs == null)
                {
                    vs = new ClientVisualSample();
                    _clientVisualCache[key] = vs;
                }
                vs.IsRunning = isRun;
                vs.SpeedScale = spd;
                vs.GlowState = (MachineGlowState)Mathf.Clamp(glowInt, 0, 3);
                vs.NetWatts = netW;
                IndustryEnergyStorageSystem.SetRuntimeNetWatts(key, netW);

                // Ensure any loaded client TerrainObject adopts exact authoritative MachineKey
                FindLiveMachine(key, rec.AttrId, rec.WorldX, rec.WorldY, rec.ZLayer);
            }
        }

        private static string EncodeDepositRecord(ChunkDepositRecord d)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1},{2},{3},{4},{5},{6},{7},{8},{9},{10},{11},{12},{13}",
                EncodeStr(d.ChunkKey ?? ""),
                EncodeStr(d.BiomeGroup ?? ""),
                EncodeStr(d.BiomeGroupZh ?? ""),
                d.TotalReserves,
                d.RemainingReserves,
                d.PrimaryItemId,
                d.SecondaryItemId,
                d.TertiaryItemId,
                d.PrimaryPct,
                d.SecondaryPct,
                d.TertiaryPct,
                EncodeStr(d.RecommendedToolZh ?? ""),
                d.Prospected ? 1 : 0,
                d.CoreSampled ? 1 : 0);
        }

        private static void ApplyDepositsPayload(string payload)
        {
            var store = IndustryPersistence.CurrentStore;
            string[] recs = payload.Split('^');
            for (int i = 0; i < recs.Length; i++)
            {
                if (string.IsNullOrEmpty(recs[i])) continue;
                string[] f = recs[i].Split(',');
                if (f.Length < 14) continue;
                string ck = DecodeStr(f[0]);
                if (string.IsNullOrEmpty(ck)) continue;

                if (!store.Deposits.TryGetValue(ck, out var d) || d == null)
                {
                    d = new ChunkDepositRecord { ChunkKey = ck };
                    store.Deposits[ck] = d;
                }
                d.BiomeGroup = DecodeStr(f[1]);
                d.BiomeGroupZh = DecodeStr(f[2]);
                d.TotalReserves = ParseInt(f[3], d.TotalReserves);
                d.RemainingReserves = ParseInt(f[4], d.RemainingReserves);
                d.PrimaryItemId = ParseInt(f[5], -1);
                d.SecondaryItemId = ParseInt(f[6], -1);
                d.TertiaryItemId = ParseInt(f[7], -1);
                d.PrimaryPct = ParseInt(f[8], 0);
                d.SecondaryPct = ParseInt(f[9], 0);
                d.TertiaryPct = ParseInt(f[10], 0);
                d.RecommendedToolZh = DecodeStr(f[11]);
                d.Prospected = ParseInt(f[12], 0) != 0;
                d.CoreSampled = ParseInt(f[13], 0) != 0;
            }
        }

        private static string EncodeTreeRecord(TappedTreeRecord t)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1:F2},{2:F2},{3},{4},{5},{6:R}",
                EncodeStr(t.TreeKey ?? ""),
                t.WorldX,
                t.WorldY,
                t.ZLayer,
                t.IsTapped ? 1 : 0,
                t.AccumulatedResin,
                t.LastUpdateGameDays);
        }

        private static void ApplyTreesPayload(string payload)
        {
            var store = IndustryPersistence.CurrentStore;
            string[] recs = payload.Split('^');
            for (int i = 0; i < recs.Length; i++)
            {
                if (string.IsNullOrEmpty(recs[i])) continue;
                string[] f = recs[i].Split(',');
                if (f.Length < 7) continue;
                string tk = DecodeStr(f[0]);
                if (string.IsNullOrEmpty(tk)) continue;

                if (!store.TappedTrees.TryGetValue(tk, out var tr) || tr == null)
                {
                    tr = new TappedTreeRecord { TreeKey = tk };
                    store.TappedTrees[tk] = tr;
                }
                tr.WorldX = ParseFloat(f[1], tr.WorldX);
                tr.WorldY = ParseFloat(f[2], tr.WorldY);
                tr.ZLayer = ParseInt(f[3], tr.ZLayer);
                tr.IsTapped = ParseInt(f[4], 0) != 0;
                tr.AccumulatedResin = ParseInt(f[5], 0);
                double.TryParse(f[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double ldays);
                tr.LastUpdateGameDays = ldays;

                IndustryHarvestOverhaul.ApplyClientTappedTreeVisual(tr.TreeKey, tr.IsTapped, tr.WorldX, tr.WorldY, tr.ZLayer);
            }
        }

        private static string BuildTransitPayload(List<ConduitTransitItemRecord> list)
        {
            if (list == null || list.Count == 0) return "";
            var sb = new StringBuilder(512);
            int cnt = 0;
            for (int i = 0; i < list.Count; i++)
            {
                var t = list[i];
                if (t == null || t.ItemId < 0) continue;
                int pQ = Mathf.Clamp(Mathf.RoundToInt(t.Progress * 100f), 0, 100);
                int eWh = t.EnergyWh >= 0f ? Mathf.RoundToInt(t.EnergyWh) : -1;
                string coreB64 = string.IsNullOrEmpty(t.CoreSampleInfo) ? "" : EncodeStr(t.CoreSampleInfo);
                if (cnt > 0) sb.Append(';');
                sb.Append(t.Kind).Append(',')
                  .Append(t.GridX).Append(',')
                  .Append(t.GridY).Append(',')
                  .Append(t.ZLayer).Append(',')
                  .Append(t.MoveDir).Append(',')
                  .Append(pQ).Append(',')
                  .Append(t.ItemId).Append(',')
                  .Append(t.Count).Append(',')
                  .Append(eWh).Append(',')
                  .Append(coreB64);
                cnt++;
            }
            return sb.ToString();
        }

        private static void EnqueueBatchedTransitText(NetPeer targetPeer, string fullPayload, bool immediateIfSingle = false)
        {
            int seq = ++_hostTransitBatchSeq;
            if (fullPayload.Length <= TEXT_SLICE_LIMIT)
            {
                string msg = $"TRANSIT_SYNC|{seq}|0|1|{fullPayload}";
                if (immediateIfSingle) ZedIndustryDirectNet.SendText(msg);
                else EnqueuePacedText(targetPeer, msg);
                return;
            }

            var chunks = new List<string>(8);
            int pos = 0;
            while (pos < fullPayload.Length)
            {
                int take = Math.Min(TEXT_SLICE_LIMIT, fullPayload.Length - pos);
                if (pos + take < fullPayload.Length)
                {
                    int semi = fullPayload.LastIndexOf(';', pos + take - 1, Math.Min(take, 240));
                    if (semi > pos) take = semi - pos + 1;
                }
                chunks.Add(fullPayload.Substring(pos, take).Trim(';'));
                pos += take;
            }
            int tot = chunks.Count;
            for (int i = 0; i < tot; i++)
                EnqueuePacedText(targetPeer, $"TRANSIT_SYNC|{seq}|{i}|{tot}|{chunks[i]}");
        }

        private static void HandleClientTransitText(string[] p)
        {
            if (p.Length < 5) return;
            int seq = ParseInt(p[1], 0);
            int idx = ParseInt(p[2], 0);
            int tot = ParseInt(p[3], 1);
            string body = p[4] ?? "";

            if (tot <= 1)
            {
                ApplyTransitPayload(body);
                return;
            }
            if (idx < 0 || idx >= tot || tot > 64) return;

            if (!_clientTransitRx.TryGetValue(seq, out var asm) || asm == null || asm.Total != tot)
            {
                asm = new TransitBatchAssembler
                {
                    Total = tot,
                    Parts = new string[tot],
                    CreatedAt = Time.unscaledTime,
                };
                _clientTransitRx[seq] = asm;
            }
            if (asm.Parts[idx] == null)
            {
                asm.Parts[idx] = body;
                asm.Received++;
            }
            if (asm.Received >= asm.Total)
            {
                _clientTransitRx.Remove(seq);
                var sb = new StringBuilder(1024);
                for (int i = 0; i < asm.Parts.Length; i++)
                {
                    if (!string.IsNullOrEmpty(asm.Parts[i]))
                    {
                        if (sb.Length > 0) sb.Append(';');
                        sb.Append(asm.Parts[i]);
                    }
                }
                ApplyTransitPayload(sb.ToString());
            }
        }

        private static void ApplyTransitPayload(string body)
        {
            var list = IndustryPersistence.CurrentStore.TransitItems;
            list.Clear();
            if (string.IsNullOrEmpty(body)) return;

            string[] items = body.Split(';');
            for (int i = 0; i < items.Length; i++)
            {
                if (string.IsNullOrEmpty(items[i])) continue;
                string[] f = items[i].Split(',');
                if (f.Length < 10) continue;
                int itemId = ParseInt(f[6], -1);
                if (itemId < 0) continue;
                list.Add(new ConduitTransitItemRecord
                {
                    Kind = ParseInt(f[0], 0),
                    GridX = ParseInt(f[1], 0),
                    GridY = ParseInt(f[2], 0),
                    ZLayer = ParseInt(f[3], 0),
                    MoveDir = ParseInt(f[4], 0),
                    Progress = Mathf.Clamp01(ParseInt(f[5], 0) / 100f),
                    ItemId = itemId,
                    Count = Math.Max(1, ParseInt(f[7], 1)),
                    EnergyWh = ParseFloat(f[8], -1f),
                    CoreSampleInfo = string.IsNullOrEmpty(f[9]) ? "" : DecodeStr(f[9]),
                });
            }
        }

        private static void SendBinaryInvFrame(byte subType, string key, int rev, byte[] inBytes, byte[] outBytes)
        {
            byte[] buf = PackBinaryInvFrame(subType, key, rev, null, inBytes, outBytes);
            if (buf != null) ZedIndustryDirectNet.SendBinary(buf, buf.Length);
        }

        private static void SendBinaryInvFrameToPeer(NetPeer target, byte subType, string key, int rev, string recEncoded, byte[] inBytes, byte[] outBytes)
        {
            byte[] buf = PackBinaryInvFrame(subType, key, rev, recEncoded, inBytes, outBytes);
            if (buf != null) ZedIndustryDirectNet.SendBinaryToPeer(target, buf, buf.Length);
        }

        private static byte[] PackBinaryInvFrame(byte subType, string key, int rev, string recEncoded, byte[] inBytes, byte[] outBytes)
        {
            try
            {
                using var ms = new MemoryStream(1024);
                using var bw = new BinaryWriter(ms, Encoding.UTF8);
                bw.Write(subType);
                bw.Write(key ?? "");
                bw.Write(rev);
                if (subType == BIN_INV_OPEN_OK)
                    bw.Write(recEncoded ?? "");
                int inLen = inBytes != null ? inBytes.Length : 0;
                bw.Write(inLen);
                if (inLen > 0) bw.Write(inBytes);
                int outLen = outBytes != null ? outBytes.Length : 0;
                bw.Write(outLen);
                if (outLen > 0) bw.Write(outBytes);
                bw.Flush();
                return ms.ToArray();
            }
            catch { return null; }
        }

        private static byte[] SerializeInvSafe(InventoryData inv)
        {
            if (inv == null || inv.itemList == null || inv.itemList.Count == 0)
                return Array.Empty<byte>();
            try
            {
                var il = NetContainerSync.SerializeInventory(inv);
                if (il == null || il.Length == 0) return Array.Empty<byte>();
                byte[] res = new byte[il.Length];
                for (int i = 0; i < il.Length; i++) res[i] = il[i];
                return res;
            }
            catch { return Array.Empty<byte>(); }
        }

        private static void ApplyBytesToInventory(InventoryData targetInv, byte[] bytes)
        {
            if (targetInv == null) return;
            try
            {
                if (bytes == null || bytes.Length == 0)
                {
                    if (targetInv.itemList == null)
                        targetInv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                    else
                        targetInv.itemList.Clear();
                    targetInv.SetOccupyDataDirty();
                    targetInv.EnsureOccupyData();
                    targetInv.RefreshTotalItemWeight();
                    targetInv.NotifyDataChanged(true, null, false);
                    IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(targetInv);
                    return;
                }

                var ilBytes = new Il2CppStructArray<byte>(bytes.Length);
                for (int i = 0; i < bytes.Length; i++) ilBytes[i] = bytes[i];
                var incoming = NetContainerSync.DeserializeInventory(ilBytes);
                if (incoming == null) return;

                NetItemSync.ReplaceInventoryContents(targetInv, incoming);
                targetInv.SetOccupyDataDirty();
                targetInv.EnsureOccupyData();
                targetInv.RefreshTotalItemWeight();
                targetInv.NotifyDataChanged(true, null, false);
                IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(targetInv);
            }
            catch { }
        }

        private static void BuildStackedItemList(int itemId, int totalCount, List<ItemData> dst)
        {
            if (itemId < 0 || totalCount <= 0 || dst == null) return;
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(itemId) : null;
            if (im == null || attr == null) return;
            int maxStack = Math.Max(1, attr.stackNumber);
            int rem = totalCount;
            while (rem > 0)
            {
                int batch = Math.Min(rem, maxStack);
                rem -= batch;
                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = itemId;
                item.itemNumberFloat = batch;
                dst.Add(item);
            }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (ReferenceEquals(a, b)) return true;
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i]) return false;
            }
            return true;
        }

        private static string EncodeStr(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s));
        }

        private static string DecodeStr(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
            catch { return ""; }
        }

        private static int ParseInt(string s, int fallback)
            => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : fallback;

        private static float ParseFloat(string s, float fallback)
            => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }
}
