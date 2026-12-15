using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    /// <summary>
    /// 《重装泰坦机甲》多人联机全状态同步、动作特效转发、5 槽内容指纹差分 4 号独立二进制专线 3D 涂装同步与客机总装/拆解握手核心。
    /// 全协议统一走 MSG_ID=57603 / ChannelModTransfer(4) 零前置专线，3D 涂装改用原生 4KB 二进制切片（零 Base64 膨胀）+ 0.04s 节拍平滑流控。
    /// </summary>
    internal static class TitanNetSync
    {
        internal const string NET_PREFIX = "__ZEDTITAN__:";

        private const byte BIN_OP_PAINT_CHUNK = 1;
        private const int MaxBinarySliceBytes = 4096;
        private const float ChunkSendIntervalSec = 0.04f;
        private const int MaxTotalChunks = 2048;

        private const int CompressTriggerBytes = 120 * 1024;
        private const int SecondaryShrinkBytes = 195 * 1024;
        private const int MaxWireBytesPaint = 260 * 1024;

        private const float RxTimeoutSec = 35f;
        private const float RxStaleSelfHealSec = 2.0f;
        private const float DelayedGetSec = 0.45f;

        private static readonly TitanSlotType[] PaintSlots =
        {
            TitanSlotType.Torso,
            TitanSlotType.RightArm,
            TitanSlotType.LeftShoulder,
            TitanSlotType.Legs,
            TitanSlotType.Core,
        };

        // -----------------------------------------------------------------
        // 紧凑短码映射表（17 部件 + 4 弹药 + 主题下标），保障任意状态下报文 <= 192 字符
        // -----------------------------------------------------------------

        private static readonly Dictionary<string, string> PartToShort = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "torso_standard", "t0" },
            { "torso_fortress", "t1" },
            { "torso_recon", "t2" },
            { "arm_vulcan", "r0" },
            { "arm_railgun", "r1" },
            { "arm_flamer", "r2" },
            { "arm_blade", "r3" },
            { "left_grenade", "l0" },
            { "left_acid_mortar", "l1" },
            { "left_emp_shield", "l2" },
            { "left_swarm", "l3" },
            { "legs_hydraulic", "g0" },
            { "legs_tracked", "g1" },
            { "legs_thruster", "g2" },
            { "core_diesel", "c0" },
            { "core_fusion", "c1" },
            { "core_autoloader", "c2" },
        };

        private static readonly Dictionary<string, string> ShortToPart = BuildReverseMap(PartToShort);

        private static readonly Dictionary<string, string> AmmoToShort = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "ammo_30mm_box", "0" },
            { "ammo_105mm_apfsds", "1" },
            { "ammo_60mm_ordnance", "2" },
            { "ammo_thermite_tank", "3" },
        };

        private static readonly Dictionary<string, string> ShortToAmmo = BuildReverseMap(AmmoToShort);

        private static Dictionary<string, string> BuildReverseMap(Dictionary<string, string> src)
        {
            var rev = new Dictionary<string, string>(src.Count, StringComparer.Ordinal);
            foreach (var kv in src)
                rev[kv.Value] = kv.Key;
            return rev;
        }

        private sealed class WireCacheEntry
        {
            public string SourceSig = "";
            public string Hash8 = "0";
            public byte[] WireBytes;
        }

        private sealed class PreEditSnapshot
        {
            public string PaintUid = "";
            public string[] Hashes = { "0", "0", "0", "0", "0" };
        }

        private sealed class PendingPaintChunkSend
        {
            public int NetId;
            public int OriginId;
            public int SlotIdx;
            public int TransferId;
            public int ChunkIndex;
            public int TotalChunks;
            public string Hash8 = "0";
            public byte[] RawSlice;
            public bool Cancelled;
        }

        private sealed class PaintRxAssembly
        {
            public string Key = "";
            public int NetId;
            public int SlotIdx;
            public int OriginId;
            public int TransferId;
            public int TotalChunks;
            public string Hash8 = "0";
            public byte[][] Chunks;
            public int ReceivedCount;
            public float CreatedAt;
            public float LastUpdatedAt;
        }

        private sealed class PendingNetMapEntry
        {
            public TitanLoadoutState Loadout;
            public float HullHp;
            public float MaxHullHp;
            public float ReactorFuel;
            public bool EngineOn;
            public bool HeadlightOn;
            public int Gear;
            public float LegYawDeg;
            public Vector2 TorsoDir;
            public float ReceivedAt;
        }

        private sealed class PendingAmmoRackEntry
        {
            public List<TitanAmmoRackEntry> Rack;
            public float ReceivedAt;
        }

        private sealed class PendingPaintMetaEntry
        {
            public string PaintUid = "";
            public string ThemeId = "default";
            public bool RealisticShade = true;
            public string[] Hashes = { "0", "0", "0", "0", "0" };
            public float ReceivedAt;
        }

        private sealed class PendingDelayedGet
        {
            public int NetId;
            public int SlotIdx;
            public string ExpectedHash8 = "0";
            public float DueAt;
        }

        private static bool _wasOnline;
        private static float _clientReqAt = -1f;
        private static int _clientReqAttempts;
        private static float _hostNextPeriodicBroadcastAt = -1f;

        private static readonly Dictionary<int, float> _hostLastMapSendByNetId = new Dictionary<int, float>();
        private static readonly Dictionary<int, PendingNetMapEntry> _pendingMapsByNetId = new Dictionary<int, PendingNetMapEntry>();
        private static readonly Dictionary<int, PendingAmmoRackEntry> _pendingAmmoByNetId = new Dictionary<int, PendingAmmoRackEntry>();
        private static readonly Dictionary<int, PendingPaintMetaEntry> _pendingPaintMetaByNetId = new Dictionary<int, PendingPaintMetaEntry>();

        private static readonly Dictionary<string, WireCacheEntry> _wireCache = new Dictionary<string, WireCacheEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<IntPtr, PreEditSnapshot> _preEditByMechPtr = new Dictionary<IntPtr, PreEditSnapshot>();
        private static readonly Dictionary<string, PendingDelayedGet> _pendingDelayedGets = new Dictionary<string, PendingDelayedGet>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> _clientGetCooldowns = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> _hostPushSlotCooldowns = new Dictionary<string, float>(StringComparer.Ordinal);

        private static readonly Queue<PendingPaintChunkSend> _outgoingPaintChunks = new Queue<PendingPaintChunkSend>(256);
        private static readonly List<PendingPaintChunkSend> _outgoingPaintTracker = new List<PendingPaintChunkSend>(256);
        private static readonly Dictionary<string, PaintRxAssembly> _incomingPaintAssemblies = new Dictionary<string, PaintRxAssembly>(StringComparer.Ordinal);
        private static int _paintTransferSeq = 1;
        private static float _nextPaintChunkSendAt = -10f;

        // Deduplicate host/client reqKeys
        private static readonly Queue<string> _recentReqOrder = new Queue<string>(64);
        private static readonly HashSet<string> _recentReqSet = new HashSet<string>(StringComparer.Ordinal);

        // Client pending assembly / disassembly transactions
        private static int _txSeq = 1;
        private static bool _pendingAsmActive;
        private static string _pendingAsmKey = "";
        private static float _pendingAsmExpiresAt = -1f;
        private static TerrainObject _pendingAsmFactory;
        private static readonly List<TitanOwnedItemRef> _pendingAsmItems = new List<TitanOwnedItemRef>(8);

        private static bool _pendingDisActive;
        private static string _pendingDisKey = "";
        private static float _pendingDisExpiresAt = -1f;
        private static TerrainObject _pendingDisFactory;
        private static Vector2 _pendingDisDropPos;

        internal static bool IsClientAsmPending => _pendingAsmActive;
        internal static bool IsClientDisPending => _pendingDisActive;

        // -----------------------------------------------------------------
        // Session & Network Helpers
        // -----------------------------------------------------------------

        internal static bool IsOnline()
        {
            try
            {
                return ZedZone.Net.NetworkManager.isOnline && ZedZone.Net.NetworkManager.instance != null;
            }
            catch { return false; }
        }

        internal static bool IsHost()
        {
            try
            {
                return IsOnline() && ZedZone.Net.NetworkManager.isHost;
            }
            catch { return false; }
        }

        internal static bool IsClientOnly()
        {
            try
            {
                return IsOnline() && ZedZone.Net.NetworkManager.isClient && !ZedZone.Net.NetworkManager.isHost;
            }
            catch { return false; }
        }

        internal static int GetLocalPlayerId()
        {
            try
            {
                return ZedZone.Net.NetworkManager.instance != null
                    ? ZedZone.Net.NetworkManager.instance.localPlayerId
                    : -1;
            }
            catch { return -1; }
        }

        internal static void ResetSessionState()
        {
            _wasOnline = false;
            _nextPaintChunkSendAt = -10f;
            _clientReqAt = -1f;
            _clientReqAttempts = 0;
            _hostNextPeriodicBroadcastAt = -1f;
            _hostLastMapSendByNetId.Clear();
            _pendingMapsByNetId.Clear();
            _pendingAmmoByNetId.Clear();
            _pendingPaintMetaByNetId.Clear();
            _wireCache.Clear();
            _preEditByMechPtr.Clear();
            _pendingDelayedGets.Clear();
            _clientGetCooldowns.Clear();
            _hostPushSlotCooldowns.Clear();
            _outgoingPaintChunks.Clear();
            _outgoingPaintTracker.Clear();
            _incomingPaintAssemblies.Clear();
            _recentReqOrder.Clear();
            _recentReqSet.Clear();
            ClearPendingClientTransactions();
        }

        private static void ClearPendingClientTransactions()
        {
            _pendingAsmActive = false;
            _pendingAsmKey = "";
            _pendingAsmExpiresAt = -1f;
            _pendingAsmFactory = null;
            _pendingAsmItems.Clear();

            _pendingDisActive = false;
            _pendingDisKey = "";
            _pendingDisExpiresAt = -1f;
            _pendingDisFactory = null;
        }

        private static bool RememberReqKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return true;
            if (!_recentReqSet.Add(key)) return false;
            _recentReqOrder.Enqueue(key);
            while (_recentReqOrder.Count > 64)
            {
                string old = _recentReqOrder.Dequeue();
                _recentReqSet.Remove(old);
            }
            return true;
        }

        internal static bool TryGetNetIdForVehicle(BasicVehicle v, out int netId)
        {
            netId = 0;
            if (v == null || !IsOnline()) return false;
            try
            {
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs == null) return false;
                if (IsHost())
                    return nvs.HostTryGetNetId(v, out netId) && netId > 0;
                return nvs.ClientTryGetNetId(v, out netId) && netId > 0;
            }
            catch { return false; }
        }

        internal static bool TryResolveVehicleByNetId(int netId, out BasicVehicle v)
        {
            v = null;
            if (netId <= 0 || !IsOnline()) return false;
            try
            {
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs == null) return false;
                if (IsHost())
                    return nvs.HostTryGetVehicleByNetId(netId, out v) && v != null;
                return nvs.ClientTryGetVehicleByNetId(netId, out v) && v != null;
            }
            catch { return false; }
        }

        private static void SendChatPacket(string payload, LiteNetLib.NetPeer except = null)
        {
            if (string.IsNullOrEmpty(payload) || !IsOnline()) return;
            try
            {
                TitanDirectNet.SendText(NET_PREFIX + payload, except);
            }
            catch { }
        }

        private static void WriteInt32LE(byte[] buf, int offset, int val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
            buf[offset + 2] = (byte)((val >> 16) & 0xFF);
            buf[offset + 3] = (byte)((val >> 24) & 0xFF);
        }

        private static int ReadInt32LE(byte[] buf, int offset)
        {
            return buf[offset]
                | (buf[offset + 1] << 8)
                | (buf[offset + 2] << 16)
                | (buf[offset + 3] << 24);
        }

        private static void WriteUInt16LE(byte[] buf, int offset, ushort val)
        {
            buf[offset] = (byte)(val & 0xFF);
            buf[offset + 1] = (byte)((val >> 8) & 0xFF);
        }

        private static ushort ReadUInt16LE(byte[] buf, int offset)
        {
            return (ushort)(buf[offset] | (buf[offset + 1] << 8));
        }

        private static void SendBinaryPaintChunkPacket(PendingPaintChunkSend c)
        {
            string cleanHash = SanitizeToken(c.Hash8);
            byte[] hashBytes = Encoding.UTF8.GetBytes(cleanHash ?? "");
            int hashLen = Math.Min(hashBytes.Length, 255);
            int sliceLen = c.RawSlice != null ? c.RawSlice.Length : 0;

            int totalLen = 22 + hashLen + sliceLen;
            var pkt = new byte[totalLen];
            pkt[0] = BIN_OP_PAINT_CHUNK;
            WriteInt32LE(pkt, 1, c.OriginId);
            WriteInt32LE(pkt, 5, c.NetId);
            WriteInt32LE(pkt, 9, c.SlotIdx);
            WriteInt32LE(pkt, 13, c.TransferId);
            WriteUInt16LE(pkt, 17, (ushort)c.ChunkIndex);
            WriteUInt16LE(pkt, 19, (ushort)c.TotalChunks);
            int pos = 21;
            pkt[pos++] = (byte)hashLen;
            if (hashLen > 0)
            {
                Buffer.BlockCopy(hashBytes, 0, pkt, pos, hashLen);
                pos += hashLen;
            }
            if (sliceLen > 0)
            {
                Buffer.BlockCopy(c.RawSlice, 0, pkt, pos, sliceLen);
            }

            TitanDirectNet.SendBinary(pkt, pkt.Length);
        }

        private static string EscapeField(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Replace("%", "%25").Replace("~", "%7E").Replace(",", "%2C").Replace("\r", "").Replace("\n", "");
        }

        private static string UnescapeField(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Replace("%2C", ",").Replace("%7E", "~").Replace("%25", "%");
        }

        private static string SanitizeToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Replace("~", "").Replace(",", "").Replace("\r", "").Replace("\n", "");
        }

        // -----------------------------------------------------------------
        // 紧凑编解码（部件 / 主题 / 弹药仓）
        // -----------------------------------------------------------------

        internal static string EncodePartShort(string partId)
        {
            if (string.IsNullOrEmpty(partId)) return "";
            if (PartToShort.TryGetValue(partId, out string code)) return code;
            return SanitizeToken(partId);
        }

        internal static string DecodePartShort(string code)
        {
            if (string.IsNullOrEmpty(code)) return "";
            if (ShortToPart.TryGetValue(code, out string id)) return id;
            return code;
        }

        internal static string EncodeConfigCompact(TitanLoadoutState st)
        {
            if (st == null) return "t0,r0,l0,g0,c0";
            return string.Concat(
                EncodePartShort(st.TorsoId), ",",
                EncodePartShort(st.RightArmId), ",",
                EncodePartShort(st.LeftShoulderId), ",",
                EncodePartShort(st.LegsId), ",",
                EncodePartShort(st.CoreId));
        }

        internal static void DecodeConfigCompact(string cfg, TitanLoadoutState dst)
        {
            if (dst == null || string.IsNullOrEmpty(cfg)) return;
            string[] arr = cfg.Split(',');
            if (arr.Length < 5) return;
            dst.TorsoId = DecodePartShort(arr[0]);
            dst.RightArmId = DecodePartShort(arr[1]);
            dst.LeftShoulderId = DecodePartShort(arr[2]);
            dst.LegsId = DecodePartShort(arr[3]);
            dst.CoreId = DecodePartShort(arr[4]);
        }

        internal static string EncodeThemeCompact(string themeId)
        {
            string norm = TitanPaintThemes.NormalizeId(themeId);
            for (int i = 0; i < TitanPaintThemes.All.Length; i++)
            {
                if (string.Equals(TitanPaintThemes.All[i].Id, norm, StringComparison.Ordinal))
                    return i.ToString(CultureInfo.InvariantCulture);
            }
            return SanitizeToken(norm);
        }

        internal static string DecodeThemeCompact(string code)
        {
            if (string.IsNullOrEmpty(code)) return "default";
            if (int.TryParse(code, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx))
            {
                if (idx >= 0 && idx < TitanPaintThemes.All.Length)
                    return TitanPaintThemes.All[idx].Id;
            }
            return TitanPaintThemes.NormalizeId(code);
        }

        internal static string EncodeAmmoCompact(List<TitanAmmoRackEntry> rack, int maxSlots)
        {
            if (rack == null || rack.Count == 0 || maxSlots <= 0) return "";
            var sb = new StringBuilder(64);
            int limit = Math.Min(rack.Count, maxSlots);
            bool first = true;
            for (int i = 0; i < limit; i++)
            {
                var e = rack[i];
                if (e == null || string.IsNullOrEmpty(e.AmmoId) || e.Remaining <= 0) continue;
                string code = AmmoToShort.TryGetValue(e.AmmoId, out string c) ? c : SanitizeToken(e.AmmoId);
                if (!first) sb.Append(',');
                first = false;
                sb.Append(code).Append(':').Append(e.Remaining.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        internal static List<TitanAmmoRackEntry> DecodeAmmoCompact(string raw)
        {
            var list = new List<TitanAmmoRackEntry>(16);
            if (string.IsNullOrEmpty(raw)) return list;
            string[] items = raw.Split(',');
            for (int i = 0; i < items.Length && list.Count < 16; i++)
            {
                string seg = items[i];
                if (string.IsNullOrEmpty(seg)) continue;
                int colon = seg.IndexOf(':');
                if (colon <= 0 || colon >= seg.Length - 1) continue;
                string k = seg.Substring(0, colon);
                string ammoId = ShortToAmmo.TryGetValue(k, out string fullId) ? fullId : k;
                if (int.TryParse(seg.Substring(colon + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int rem) && rem > 0)
                {
                    list.Add(new TitanAmmoRackEntry { AmmoId = ammoId, Remaining = rem });
                }
            }
            return list;
        }

        private static string ComputeHash8(byte[] data)
        {
            if (data == null || data.Length == 0) return "0";
            uint h = 2166136261u;
            for (int i = 0; i < data.Length; i++)
            {
                h ^= data[i];
                h *= 16777619u;
            }
            if (h == 0u) h = 1u;
            return h.ToString("x8", CultureInfo.InvariantCulture);
        }

        // -----------------------------------------------------------------
        // Update Tick & Pending Work
        // -----------------------------------------------------------------

        internal static void TickUpdate()
        {
            bool online = IsOnline();
            if (!online)
            {
                if (_wasOnline) ResetSessionState();
                return;
            }
            TitanDirectNet.EnsureRegistered();

            bool isClient = IsClientOnly();
            bool isHost = IsHost();
            float now = Time.unscaledTime;

            if (!_wasOnline)
            {
                _wasOnline = true;
                _clientReqAttempts = 0;
                _clientReqAt = isClient ? now + 1.0f : -1f;
                _hostNextPeriodicBroadcastAt = isHost ? now + 2.0f : -1f;
            }

            if (isClient && _clientReqAttempts < 3 && _clientReqAt > 0f && now >= _clientReqAt)
            {
                if (ZedZone.Net.NetVehicleSync.instance != null && TitanDirectNet.IsWorldMessagesReady())
                {
                    _clientReqAttempts++;
                    _clientReqAt = _clientReqAttempts == 1
                        ? now + 2.8f
                        : (_clientReqAttempts == 2 ? now + 6.0f : -1f);
                    SendChatPacket("REQ~" + GetLocalPlayerId().ToString(CultureInfo.InvariantCulture));
                }
            }

            if (isHost && now >= _hostNextPeriodicBroadcastAt)
            {
                _hostNextPeriodicBroadcastAt = now + 4.5f;
                HostBroadcastAllMechIdentities(respectCooldown: true);
            }

            // 0.04s 节拍发送原生二进制 3D 涂装切片（<= 25 包/秒，4KB/包）
            while (now >= _nextPaintChunkSendAt && _outgoingPaintChunks.Count > 0)
            {
                var c = _outgoingPaintChunks.Dequeue();
                if (c == null || c.Cancelled) continue;
                SendBinaryPaintChunkPacket(c);
                _nextPaintChunkSendAt = now + ChunkSendIntervalSec;
                break;
            }

            if (_outgoingPaintChunks.Count == 0 && _outgoingPaintTracker.Count > 0)
            {
                _outgoingPaintTracker.Clear();
            }

            // 客机处理 0.45s 延迟涂装指纹补拉（合并多槽位为单条 PG）
            if (isClient && _pendingDelayedGets.Count > 0)
            {
                Dictionary<int, int> netIdToMask = null;
                List<string> removeKeys = null;

                foreach (var kv in _pendingDelayedGets)
                {
                    var req = kv.Value;
                    if (req == null)
                    {
                        if (removeKeys == null) removeKeys = new List<string>(4);
                        removeKeys.Add(kv.Key);
                        continue;
                    }
                    if (now < req.DueAt) continue;

                    if (removeKeys == null) removeKeys = new List<string>(4);
                    removeKeys.Add(kv.Key);

                    if (!TryResolveVehicleByNetId(req.NetId, out var v) || v == null) continue;
                    if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null) continue;

                    string localH = GetCurrentSlotHash8(mech, req.SlotIdx);
                    if (string.Equals(localH, req.ExpectedHash8, StringComparison.Ordinal))
                        continue;

                    if (HasFreshIncomingAssembly(req.NetId, req.SlotIdx, req.ExpectedHash8, now))
                        continue;

                    string cdKey = $"{req.NetId}|{req.SlotIdx}";
                    if (_clientGetCooldowns.TryGetValue(cdKey, out float nextAt) && now < nextAt)
                        continue;
                    _clientGetCooldowns[cdKey] = now + 7.0f;

                    netIdToMask = netIdToMask ?? new Dictionary<int, int>();
                    netIdToMask.TryGetValue(req.NetId, out int m);
                    m |= (1 << req.SlotIdx);
                    netIdToMask[req.NetId] = m;
                }

                if (removeKeys != null)
                {
                    for (int i = 0; i < removeKeys.Count; i++)
                        _pendingDelayedGets.Remove(removeKeys[i]);
                }

                if (netIdToMask != null)
                {
                    int localPid = GetLocalPlayerId();
                    foreach (var kv in netIdToMask)
                    {
                        SendChatPacket($"PG~{localPid}~{kv.Key}~{kv.Value}");
                    }
                }
            }

            // 清理超时涂装残包
            if (_incomingPaintAssemblies.Count > 0)
            {
                List<string> stale = null;
                foreach (var kv in _incomingPaintAssemblies)
                {
                    if (now - kv.Value.CreatedAt > RxTimeoutSec)
                    {
                        if (stale == null) stale = new List<string>(4);
                        stale.Add(kv.Key);
                    }
                }
                if (stale != null)
                {
                    for (int i = 0; i < stale.Count; i++) _incomingPaintAssemblies.Remove(stale[i]);
                }
            }

            // 应用预到达的 M / AR / PM 队列
            if (isClient && _pendingMapsByNetId.Count > 0)
            {
                List<int> applied = null;
                foreach (var kv in _pendingMapsByNetId)
                {
                    if (now - kv.Value.ReceivedAt > 20f)
                    {
                        if (applied == null) applied = new List<int>(4);
                        applied.Add(kv.Key);
                        continue;
                    }
                    if (TryResolveVehicleByNetId(kv.Key, out var v) && v != null)
                    {
                        ApplyMapEntryToVehicle(kv.Key, v, kv.Value);
                        if (applied == null) applied = new List<int>(4);
                        applied.Add(kv.Key);
                    }
                }
                if (applied != null)
                {
                    for (int i = 0; i < applied.Count; i++) _pendingMapsByNetId.Remove(applied[i]);
                }
            }

            if (isClient && _pendingAmmoByNetId.Count > 0)
            {
                List<int> applied = null;
                foreach (var kv in _pendingAmmoByNetId)
                {
                    if (now - kv.Value.ReceivedAt > 20f)
                    {
                        if (applied == null) applied = new List<int>(4);
                        applied.Add(kv.Key);
                        continue;
                    }
                    if (TryResolveVehicleByNetId(kv.Key, out var v) && v != null && TitanMechAttachment.TryGet(v, out var mech) && mech != null)
                    {
                        mech.ApplyNetAmmoRack(kv.Value.Rack);
                        if (applied == null) applied = new List<int>(4);
                        applied.Add(kv.Key);
                    }
                }
                if (applied != null)
                {
                    for (int i = 0; i < applied.Count; i++) _pendingAmmoByNetId.Remove(applied[i]);
                }
            }

            if (_pendingPaintMetaByNetId.Count > 0)
            {
                List<int> applied = null;
                foreach (var kv in _pendingPaintMetaByNetId)
                {
                    if (now - kv.Value.ReceivedAt > 25f)
                    {
                        if (applied == null) applied = new List<int>(4);
                        applied.Add(kv.Key);
                        continue;
                    }
                    if (TryResolveVehicleByNetId(kv.Key, out var v) && v != null && TitanMechAttachment.TryGet(v, out var mech) && mech != null)
                    {
                        ApplyRemotePaintMetaToMech(kv.Key, mech, kv.Value, requestMissing: isClient);
                        if (applied == null) applied = new List<int>(4);
                        applied.Add(kv.Key);
                    }
                }
                if (applied != null)
                {
                    for (int i = 0; i < applied.Count; i++) _pendingPaintMetaByNetId.Remove(applied[i]);
                }
            }

            // 客机总装/拆解 6.5s 超时
            if (isClient && _pendingAsmActive && now >= _pendingAsmExpiresAt)
            {
                _pendingAsmActive = false;
                _pendingAsmKey = "";
                _pendingAsmExpiresAt = -1f;
                _pendingAsmFactory = null;
                _pendingAsmItems.Clear();
                TitanMechManager.ShowToast("房主总装请求超时，请检查网络连接或稍后再试。", true);
            }
            if (isClient && _pendingDisActive && now >= _pendingDisExpiresAt)
            {
                _pendingDisActive = false;
                _pendingDisKey = "";
                _pendingDisExpiresAt = -1f;
                _pendingDisFactory = null;
                TitanMechManager.ShowToast("房主整机拆解请求超时，请检查网络连接或稍后再试。", true);
            }
        }

        private static bool HasFreshIncomingAssembly(int netId, int slotIdx, string hash8, float now)
        {
            foreach (var kv in _incomingPaintAssemblies)
            {
                var asm = kv.Value;
                if (asm == null) continue;
                if (asm.NetId == netId &&
                    asm.SlotIdx == slotIdx &&
                    string.Equals(asm.Hash8, hash8, StringComparison.Ordinal) &&
                    now - asm.LastUpdatedAt <= RxStaleSelfHealSec)
                {
                    return true;
                }
            }
            return false;
        }

        // -----------------------------------------------------------------
        // Spawn / Identity Broadcasts & Hooks
        // -----------------------------------------------------------------

        internal static void OnHostSendSpawnToPostfix(int netId, BasicVehicle vehicle, bool result)
        {
            if (!result || netId <= 0 || vehicle == null || !IsHost()) return;
            try
            {
                if (TitanMechAttachment.TryGet(vehicle, out var mech) || TitanMechManager.IsMechVehicleData(vehicle.vehicleData))
                {
                    if (mech == null) mech = TitanMechManager.EnsureMechAttached(vehicle);
                    if (mech != null)
                        HostBroadcastSingleMechIdentity(netId, mech, force: true);
                }
            }
            catch { }
        }

        internal static void OnClientReceiveSpawnPostfix(ZedZone.Net.MsgVehicleSpawn msg)
        {
            if (msg == null || msg.netId <= 0 || !IsClientOnly()) return;
            try
            {
                if (_pendingMapsByNetId.TryGetValue(msg.netId, out var pending))
                {
                    if (TryResolveVehicleByNetId(msg.netId, out var v) && v != null)
                    {
                        ApplyMapEntryToVehicle(msg.netId, v, pending);
                        _pendingMapsByNetId.Remove(msg.netId);
                    }
                }
                else
                {
                    if (TryResolveVehicleByNetId(msg.netId, out var v) && v != null && TitanMechManager.IsMechVehicleData(v.vehicleData))
                    {
                        var mech = TitanMechManager.EnsureMechAttached(v);
                        if (mech != null) FlushPendingForMech(msg.netId, mech);
                    }
                }
            }
            catch { }
        }

        internal static void HostBroadcastAllMechIdentities(bool respectCooldown)
        {
            if (!IsHost()) return;
            try
            {
                var nvs = ZedZone.Net.NetVehicleSync.instance;
                if (nvs == null) return;
                var live = BasicVehicle.s_liveVehicles;
                if (live == null) return;
                for (int i = 0; i < live.Count; i++)
                {
                    var v = live[i];
                    if (v == null || TitanMechManager.IsVehicleDisassembled(v)) continue;
                    if (!TitanMechAttachment.TryGet(v, out var mech))
                    {
                        if (!TitanMechManager.IsMechVehicleData(v.vehicleData)) continue;
                        mech = TitanMechManager.EnsureMechAttached(v);
                    }
                    if (mech == null) continue;
                    int netId = 0;
                    if (!nvs.HostTryGetNetId(v, out netId) || netId <= 0)
                    {
                        try { netId = nvs.HostGetOrAssignNetId(v); } catch { netId = 0; }
                    }
                    if (netId > 0)
                        HostBroadcastSingleMechIdentity(netId, mech, force: !respectCooldown);
                }
            }
            catch { }
        }

        internal static void HostBroadcastSingleMechIdentity(int netId, TitanMechAttachment mech, bool force)
        {
            if (!IsHost() || netId <= 0 || mech == null || mech.Loadout == null) return;
            float now = Time.unscaledTime;
            if (!force && _hostLastMapSendByNetId.TryGetValue(netId, out float lastAt) && (now - lastAt) < 2.2f)
                return;
            _hostLastMapSendByNetId[netId] = now;

            mech.GetNetStateSnapshot(
                out _,
                out float hullHp,
                out float maxHullHp,
                out float reactorFuel,
                out bool engineOn,
                out bool headlightOn,
                out int gear,
                out float legYawDeg,
                out Vector2 torsoDir);

            var st = mech.Loadout;
            int liv01 = string.Equals(st.LiveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            string thmCode = EncodeThemeCompact(st.CustomThemeId);
            int shd01 = st.PaintRealisticShade ? 1 : 0;
            int localId = GetLocalPlayerId();

            string pktM = string.Format(
                CultureInfo.InvariantCulture,
                "M~{0}~{1}~{2}~{3}~{4}~{5}~{6}~{7:F0}~{8:F0}~{9:F0}~{10}~{11}~{12}~{13:F1}~{14:F2}~{15:F2}",
                localId,
                netId,
                EncodeConfigCompact(st),
                liv01,
                thmCode,
                shd01,
                SanitizeToken(st.PaintUid ?? ""),
                hullHp,
                maxHullHp,
                reactorFuel,
                engineOn ? 1 : 0,
                headlightOn ? 1 : 0,
                gear,
                legYawDeg,
                torsoDir.x,
                torsoDir.y);
            SendChatPacket(pktM);

            SendAmmoRackPacket(localId, netId, st);

            string[] hashes = CollectMechSlotHashes(mech);
            SendPaintMetaPacket(localId, netId, mech, hashes);
        }

        private static void SendAmmoRackPacket(int originId, int netId, TitanLoadoutState st)
        {
            if (st == null || netId <= 0) return;
            string compact = EncodeAmmoCompact(st.AmmoRack, st.MaxAmmoCrateSlots);
            SendChatPacket($"AR~{originId}~{netId}~{compact}");
        }

        private static void SendPaintMetaPacket(int originId, int netId, TitanMechAttachment mech, string[] hashes)
        {
            if (mech == null || mech.Loadout == null || netId <= 0 || hashes == null || hashes.Length < 5) return;
            var st = mech.Loadout;
            string thmCode = EncodeThemeCompact(mech.GetEffectivePaintThemeId());
            int shd01 = st.PaintRealisticShade ? 1 : 0;
            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "PM~{0}~{1}~{2}~{3}~{4}~{5}~{6}~{7}~{8}~{9}",
                originId,
                netId,
                SanitizeToken(st.PaintUid ?? ""),
                thmCode,
                shd01,
                hashes[0] ?? "0",
                hashes[1] ?? "0",
                hashes[2] ?? "0",
                hashes[3] ?? "0",
                hashes[4] ?? "0");
            SendChatPacket(pkt);
        }

        // -----------------------------------------------------------------
        // Outgoing Broadcasts from Mech Attachment & Paint Studio
        // -----------------------------------------------------------------

        internal static void BroadcastPose(
            TitanMechAttachment mech,
            float legYawDeg,
            Vector2 torsoDir,
            float walkPhase,
            float gaitAmp,
            float stompPhase,
            float recoilOffset,
            float mgSpinDeg,
            int flagsBitmask)
        {
            if (mech == null || mech.Vehicle == null || !IsOnline()) return;
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId)) return;

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "POSE~{0}~{1}~{2:F1}~{3:F3}~{4:F3}~{5:F3}~{6:F2}~{7:F2}~{8:F2}~{9:F1}~{10}",
                GetLocalPlayerId(),
                netId,
                legYawDeg,
                torsoDir.x,
                torsoDir.y,
                walkPhase,
                gaitAmp,
                stompPhase,
                recoilOffset,
                mgSpinDeg,
                flagsBitmask);
            SendChatPacket(pkt);
        }

        internal static void BroadcastAction(
            TitanMechAttachment mech,
            string actKind,
            float p1 = 0f,
            float p2 = 0f,
            float p3 = 0f,
            float p4 = 0f,
            float p5 = 0f)
        {
            if (mech == null || mech.Vehicle == null || string.IsNullOrEmpty(actKind) || !IsOnline()) return;
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId)) return;

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "ACT~{0}~{1}~{2}~{3:F2}~{4:F2}~{5:F3}~{6:F3}~{7:F2}",
                GetLocalPlayerId(),
                netId,
                EscapeField(actKind),
                p1, p2, p3, p4, p5);
            SendChatPacket(pkt);
        }

        internal static void BroadcastTeleport(TitanMechAttachment mech, Vector2 pos, int zLevel)
        {
            if (mech == null || mech.Vehicle == null || !IsOnline() || !IsHost()) return;
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId)) return;

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "TP~{0}~{1}~{2:F2}~{3:F2}~{4}",
                GetLocalPlayerId(),
                netId,
                pos.x,
                pos.y,
                zLevel);
            SendChatPacket(pkt);
        }

        internal static bool RequestClientSandboxSpawn(TitanLoadoutState st, Vector2 pos, int zLevel)
        {
            if (!IsClientOnly() || st == null) return false;
            int localPid = GetLocalPlayerId();
            string reqKey = string.Format(CultureInfo.InvariantCulture, "S_{0}_{1}", localPid, _txSeq++);
            int liv01 = string.Equals(st.LiveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            string thmCode = EncodeThemeCompact(st.CustomThemeId);
            string ammoCompact = EncodeAmmoCompact(st.AmmoRack, st.MaxAmmoCrateSlots);

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "SBXREQ~{0}~{1}~{2}~{3}~{4}~{5:F2}~{6:F2}~{7}~{8}",
                localPid,
                reqKey,
                EncodeConfigCompact(st),
                liv01,
                thmCode,
                pos.x,
                pos.y,
                zLevel,
                ammoCompact ?? "");
            SendChatPacket(pkt);
            return true;
        }

        internal static void BroadcastMutation(TitanMechAttachment mech)
        {
            if (mech == null || mech.Vehicle == null || mech.Loadout == null || !IsOnline()) return;
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId)) return;

            mech.GetNetStateSnapshot(
                out _,
                out float hullHp,
                out float maxHullHp,
                out float reactorFuel,
                out bool engineOn,
                out bool headlightOn,
                out int gear,
                out _,
                out _);

            if (IsHost())
            {
                HostBroadcastSingleMechIdentity(netId, mech, force: true);
                return;
            }

            var st = mech.Loadout;
            int origin = GetLocalPlayerId();
            int liv01 = string.Equals(st.LiveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            string thmCode = EncodeThemeCompact(st.CustomThemeId);
            int shd01 = st.PaintRealisticShade ? 1 : 0;

            string pktU = string.Format(
                CultureInfo.InvariantCulture,
                "U~{0}~{1}~{2}~{3}~{4}~{5}~{6}~{7:F0}~{8:F0}~{9:F0}~{10}~{11}~{12}",
                origin,
                netId,
                EncodeConfigCompact(st),
                liv01,
                thmCode,
                shd01,
                SanitizeToken(st.PaintUid ?? ""),
                hullHp,
                maxHullHp,
                reactorFuel,
                engineOn ? 1 : 0,
                headlightOn ? 1 : 0,
                gear);
            SendChatPacket(pktU);
            SendAmmoRackPacket(origin, netId, st);
        }

        // -----------------------------------------------------------------
        // 5 槽内容指纹差分涂装同步（捕获快照 → 差分推送 → 缓存自愈）
        // -----------------------------------------------------------------

        internal static void CapturePaintSnapshotBeforeEdit(TitanMechAttachment mech)
        {
            if (mech == null || mech.Loadout == null) return;
            _preEditByMechPtr[mech.Pointer] = new PreEditSnapshot
            {
                PaintUid = mech.Loadout.PaintUid ?? "",
                Hashes = CollectMechSlotHashes(mech),
            };
        }

        internal static void BroadcastPaintAfterLocalEdit(TitanMechAttachment mech)
        {
            if (mech == null || mech.Vehicle == null || mech.Loadout == null || !IsOnline()) return;
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId)) return;

            _preEditByMechPtr.TryGetValue(mech.Pointer, out var prev);
            if (!string.IsNullOrEmpty(prev?.PaintUid))
                InvalidateWireCacheForUid(prev.PaintUid);
            string curUid = mech.Loadout.PaintUid ?? "";
            InvalidateWireCacheForUid(curUid);

            var newHashes = new string[5];
            var wireArr = new byte[5][];
            for (int s = 0; s < 5; s++)
            {
                string partId = mech.Loadout.GetPartIdForSlot(PaintSlots[s]);
                PreparePartWireData(curUid, partId, out newHashes[s], out wireArr[s]);
            }

            int origin = GetLocalPlayerId();
            SendPaintMetaPacket(origin, netId, mech, newHashes);

            for (int s = 0; s < 5; s++)
            {
                string oldH = (prev != null && prev.Hashes != null && prev.Hashes.Length > s) ? prev.Hashes[s] : "0";
                string newH = newHashes[s];
                if (string.Equals(newH, oldH, StringComparison.Ordinal))
                    continue;

                if (string.Equals(newH, "0", StringComparison.Ordinal))
                {
                    EnqueueClearSlot(netId, s, origin);
                }
                else if (wireArr[s] != null)
                {
                    EnqueueSlotBytes(netId, s, origin, newH, wireArr[s]);
                }
            }

            _preEditByMechPtr[mech.Pointer] = new PreEditSnapshot
            {
                PaintUid = curUid,
                Hashes = newHashes,
            };
        }

        internal static void BroadcastCustomPaintForParts(TitanMechAttachment mech, IEnumerable<string> partIds)
        {
            BroadcastPaintAfterLocalEdit(mech);
        }

        internal static void BroadcastAllAvailablePaintLayersForMech(TitanMechAttachment mech)
        {
            if (mech == null || mech.Vehicle == null || mech.Loadout == null || !IsOnline()) return;
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId)) return;
            string uid = mech.Loadout.PaintUid ?? "";
            int origin = GetLocalPlayerId();
            var hashes = new string[5];
            var wireArr = new byte[5][];
            for (int s = 0; s < 5; s++)
            {
                string partId = mech.Loadout.GetPartIdForSlot(PaintSlots[s]);
                PreparePartWireData(uid, partId, out hashes[s], out wireArr[s]);
            }
            SendPaintMetaPacket(origin, netId, mech, hashes);
            for (int s = 0; s < 5; s++)
            {
                if (!string.Equals(hashes[s], "0", StringComparison.Ordinal) && wireArr[s] != null)
                    EnqueueSlotBytes(netId, s, origin, hashes[s], wireArr[s]);
            }
        }

        private static string[] CollectMechSlotHashes(TitanMechAttachment mech)
        {
            var hashes = new[] { "0", "0", "0", "0", "0" };
            if (mech?.Loadout == null) return hashes;
            string uid = mech.Loadout.PaintUid ?? "";
            for (int s = 0; s < 5; s++)
            {
                string partId = mech.Loadout.GetPartIdForSlot(PaintSlots[s]);
                PreparePartWireData(uid, partId, out hashes[s], out _);
            }
            return hashes;
        }

        private static string GetCurrentSlotHash8(TitanMechAttachment mech, int slotIdx)
        {
            if (mech?.Loadout == null || slotIdx < 0 || slotIdx >= 5) return "0";
            string uid = mech.Loadout.PaintUid ?? "";
            string partId = mech.Loadout.GetPartIdForSlot(PaintSlots[slotIdx]);
            PreparePartWireData(uid, partId, out string h8, out _);
            return h8;
        }

        private static void InvalidateWireCacheForUid(string paintUid)
        {
            if (string.IsNullOrEmpty(paintUid) || _wireCache.Count == 0) return;
            string prefix = paintUid + "|";
            List<string> del = null;
            foreach (var kv in _wireCache)
            {
                if (kv.Key.StartsWith(prefix, StringComparison.Ordinal))
                {
                    if (del == null) del = new List<string>(5);
                    del.Add(kv.Key);
                }
            }
            if (del != null)
            {
                for (int i = 0; i < del.Count; i++) _wireCache.Remove(del[i]);
            }
        }

        private static void CacheAppliedWireResult(string paintUid, string partId, string hash8, byte[] wireBytes)
        {
            if (string.IsNullOrEmpty(paintUid) || string.IsNullOrEmpty(partId)) return;
            string path = TitanPaintPersistence.GetPartPaintFilePath(paintUid, partId, createDir: false);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                var fi = new FileInfo(path);
                string sig = $"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
                _wireCache[$"{paintUid}|{partId}"] = new WireCacheEntry
                {
                    SourceSig = sig,
                    Hash8 = hash8,
                    WireBytes = wireBytes,
                };
            }
            catch { }
        }

        private static void PreparePartWireData(string paintUid, string partId, out string hash8, out byte[] wireBytes)
        {
            hash8 = "0";
            wireBytes = null;
            if (string.IsNullOrEmpty(paintUid) || string.IsNullOrEmpty(partId)) return;

            string path = TitanPaintPersistence.GetPartPaintFilePath(paintUid, partId, createDir: false);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            string cacheKey = $"{paintUid}|{partId}";
            string sig;
            try
            {
                var fi = new FileInfo(path);
                sig = $"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
            }
            catch { return; }

            if (_wireCache.TryGetValue(cacheKey, out var cached) &&
                cached != null &&
                string.Equals(cached.SourceSig, sig, StringComparison.Ordinal))
            {
                hash8 = cached.Hash8;
                wireBytes = cached.WireBytes;
                return;
            }

            byte[] raw;
            try { raw = File.ReadAllBytes(path); }
            catch { return; }
            if (raw == null || raw.Length < 16) return;

            byte[] wire = raw;
            // 120KB 内原图无损直传（不破坏字节一致性，从而两端 Hash8 永远比特相同）；
            // 超限时压缩至 512px（若仍 >195KB 则二次压至 384px），一次成型消除接力端二次编码漂移
            if (wire.Length > CompressTriggerBytes)
            {
                wire = TryDownscalePaintPngInMemory(wire, 512) ?? wire;
            }
            if (wire.Length > SecondaryShrinkBytes)
            {
                wire = TryDownscalePaintPngInMemory(wire, 384) ?? wire;
            }
            if (wire.Length > MaxWireBytesPaint)
            {
                ZedTitanMechPlugin.LogInfo($"[NetPaint] 跳过过大涂装文件 {partId} ({wire.Length} bytes)");
                return;
            }

            hash8 = ComputeHash8(wire);
            wireBytes = wire;
            _wireCache[cacheKey] = new WireCacheEntry
            {
                SourceSig = sig,
                Hash8 = hash8,
                WireBytes = wireBytes,
            };
        }

        private static void CancelPendingOutgoingForSlot(int netId, int slotIdx)
        {
            for (int i = 0; i < _outgoingPaintTracker.Count; i++)
            {
                var it = _outgoingPaintTracker[i];
                if (it != null && !it.Cancelled && it.NetId == netId && it.SlotIdx == slotIdx)
                    it.Cancelled = true;
            }
        }

        private static void EnqueueClearSlot(int netId, int slotIdx, int originId)
        {
            if (netId <= 0 || slotIdx < 0 || slotIdx >= 5 || !IsOnline()) return;
            CancelPendingOutgoingForSlot(netId, slotIdx);
            int tid = _paintTransferSeq++;
            var item = new PendingPaintChunkSend
            {
                NetId = netId,
                OriginId = originId,
                SlotIdx = slotIdx,
                TransferId = tid,
                ChunkIndex = 0,
                TotalChunks = 0,
                Hash8 = "0",
                RawSlice = null,
                Cancelled = false,
            };
            _outgoingPaintChunks.Enqueue(item);
            _outgoingPaintTracker.Add(item);
        }

        private static void EnqueueSlotBytes(int netId, int slotIdx, int originId, string hash8, byte[] wireBytes)
        {
            if (netId <= 0 || slotIdx < 0 || slotIdx >= 5 || wireBytes == null || wireBytes.Length < 16 || !IsOnline())
                return;

            CancelPendingOutgoingForSlot(netId, slotIdx);

            int tid = _paintTransferSeq++;
            string cleanHash = string.IsNullOrEmpty(hash8) ? ComputeHash8(wireBytes) : SanitizeToken(hash8);

            int totalChunks = (wireBytes.Length + MaxBinarySliceBytes - 1) / MaxBinarySliceBytes;
            if (totalChunks < 1) totalChunks = 1;
            if (totalChunks > MaxTotalChunks)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning($"[NetPaint] 涂装分片数超上限({totalChunks} > {MaxTotalChunks})，已跳过发送 slot={slotIdx}");
                return;
            }

            for (int c = 0; c < totalChunks; c++)
            {
                int start = c * MaxBinarySliceBytes;
                int len = Math.Min(MaxBinarySliceBytes, wireBytes.Length - start);
                var slice = new byte[len];
                Buffer.BlockCopy(wireBytes, start, slice, 0, len);
                var item = new PendingPaintChunkSend
                {
                    NetId = netId,
                    OriginId = originId,
                    SlotIdx = slotIdx,
                    TransferId = tid,
                    ChunkIndex = c,
                    TotalChunks = totalChunks,
                    Hash8 = cleanHash,
                    RawSlice = slice,
                    Cancelled = false,
                };
                _outgoingPaintChunks.Enqueue(item);
                _outgoingPaintTracker.Add(item);
            }
        }

        private static byte[] TryDownscalePaintPngInMemory(byte[] srcBytes, int maxSide)
        {
            if (srcBytes == null || srcBytes.Length < 16 || maxSide <= 0) return null;
            Texture2D src = null;
            Texture2D dst = null;
            try
            {
                src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                src.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(src, (Il2CppStructArray<byte>)srcBytes, false))
                    return null;

                int sw = src.width;
                int sh = src.height;
                if (sw <= 0 || sh <= 0) return null;
                if (sw <= maxSide && sh <= maxSide) return null;

                int dw, dh;
                if (sw >= sh)
                {
                    dw = maxSide;
                    dh = Mathf.Max(8, Mathf.RoundToInt(sh * (maxSide / (float)sw)));
                }
                else
                {
                    dh = maxSide;
                    dw = Mathf.Max(8, Mathf.RoundToInt(sw * (maxSide / (float)sh)));
                }

                var ilSrc = src.GetPixels32();
                if (ilSrc == null || ilSrc.Length != sw * sh) return null;

                var dstPx = new Color32[dw * dh];
                for (int y = 0; y < dh; y++)
                {
                    float v = (y + 0.5f) / dh * sh - 0.5f;
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(v), 0, sh - 1);
                    int y1 = Mathf.Clamp(y0 + 1, 0, sh - 1);
                    float fy = Mathf.Clamp01(v - y0);
                    for (int x = 0; x < dw; x++)
                    {
                        float u = (x + 0.5f) / dw * sw - 0.5f;
                        int x0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, sw - 1);
                        int x1 = Mathf.Clamp(x0 + 1, 0, sw - 1);
                        float fx = Mathf.Clamp01(u - x0);

                        Color32 c00 = ilSrc[y0 * sw + x0];
                        Color32 c10 = ilSrc[y0 * sw + x1];
                        Color32 c01 = ilSrc[y1 * sw + x0];
                        Color32 c11 = ilSrc[y1 * sw + x1];
                        dstPx[y * dw + x] = new Color32(
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, fx), Mathf.Lerp(c01.r, c11.r, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, fx), Mathf.Lerp(c01.g, c11.g, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, fx), Mathf.Lerp(c01.b, c11.b, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.a, c10.a, fx), Mathf.Lerp(c01.a, c11.a, fx), fy)));
                    }
                }

                dst = new Texture2D(dw, dh, TextureFormat.RGBA32, false);
                dst.hideFlags = HideFlags.HideAndDontSave;
                dst.SetPixels32((Il2CppStructArray<Color32>)dstPx);
                dst.Apply(false, false);

                var ilOut = ImageConversion.EncodeToPNG(dst);
                if (ilOut == null || ilOut.Length == 0) return null;
                var managed = new byte[ilOut.Length];
                for (int i = 0; i < managed.Length; i++) managed[i] = ilOut[i];
                return managed;
            }
            catch { return null; }
            finally
            {
                if (src != null) UnityEngine.Object.Destroy(src);
                if (dst != null) UnityEngine.Object.Destroy(dst);
            }
        }

        // -----------------------------------------------------------------
        // Client Authoritative Assembly & Disassembly Requests
        // -----------------------------------------------------------------

        internal static bool RequestClientAssembly(
            TerrainObject factory,
            TitanOwnedItemRef torsoRef,
            TitanOwnedItemRef legsRef,
            TitanOwnedItemRef coreRef,
            TitanOwnedItemRef rightArmRef,
            TitanOwnedItemRef leftShoulderRef,
            string liveryId,
            string customThemeId)
        {
            if (!IsClientOnly() || factory == null || torsoRef == null || legsRef == null || coreRef == null)
                return false;

            if (_pendingAsmActive)
            {
                TitanMechManager.ShowToast("上一笔总装请求仍在等待房主确认，请稍候！", true);
                return false;
            }
            if (!TitanModularCatalog.PartsByItemId.TryGetValue(torsoRef.ItemId, out var tDef)) return false;
            if (!TitanModularCatalog.PartsByItemId.TryGetValue(legsRef.ItemId, out var gDef)) return false;
            if (!TitanModularCatalog.PartsByItemId.TryGetValue(coreRef.ItemId, out var cDef)) return false;

            string rId = (rightArmRef != null && TitanModularCatalog.PartsByItemId.TryGetValue(rightArmRef.ItemId, out var rDef)) ? rDef.Id : "";
            string lId = (leftShoulderRef != null && TitanModularCatalog.PartsByItemId.TryGetValue(leftShoulderRef.ItemId, out var lDef)) ? lDef.Id : "";
            float hpRatio = TitanModularCatalog.GetTorsoHpRatio(torsoRef.Item);

            int localPid = GetLocalPlayerId();
            string reqKey = string.Format(CultureInfo.InvariantCulture, "A_{0}_{1}", localPid, _txSeq++);

            _pendingAsmActive = true;
            _pendingAsmKey = reqKey;
            _pendingAsmExpiresAt = Time.unscaledTime + 6.5f;
            _pendingAsmFactory = factory;
            _pendingAsmItems.Clear();
            _pendingAsmItems.Add(torsoRef);
            _pendingAsmItems.Add(legsRef);
            _pendingAsmItems.Add(coreRef);
            if (rightArmRef != null) _pendingAsmItems.Add(rightArmRef);
            if (leftShoulderRef != null) _pendingAsmItems.Add(leftShoulderRef);

            var tmpLoadout = new TitanLoadoutState
            {
                TorsoId = tDef.Id,
                RightArmId = rId,
                LeftShoulderId = lId,
                LegsId = gDef.Id,
                CoreId = cDef.Id,
            };
            int liv01 = string.Equals(liveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            string thmCode = EncodeThemeCompact(customThemeId);
            Vector2 fPos = factory.transform.position;
            int z = factory.objectData != null ? factory.objectData.zLayer : 0;

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "ASMREQ~{0}~{1}~{2}~{3}~{4}~{5:F3}~{6:F2}~{7:F2}~{8}",
                localPid,
                reqKey,
                EncodeConfigCompact(tmpLoadout),
                liv01,
                thmCode,
                hpRatio,
                fPos.x,
                fPos.y,
                z);
            SendChatPacket(pkt);
            TitanMechManager.ShowToast("正在向房主请求总装机甲，请稍候…");
            return true;
        }

        internal static bool RequestClientFullDisassemble(TitanMechAttachment mech, TerrainObject factory)
        {
            if (!IsClientOnly() || mech == null || mech.Vehicle == null) return false;
            if (mech.Vehicle.driverCharacterController != null)
            {
                TitanMechManager.ShowToast("驾驶员仍在驾驶舱内，请先下机再拆解整台机甲！");
                return false;
            }
            if (_pendingDisActive)
            {
                TitanMechManager.ShowToast("上一笔拆解请求仍在等待房主确认，请稍候！", true);
                return false;
            }
            if (!TryGetNetIdForVehicle(mech.Vehicle, out int netId))
            {
                TitanMechManager.ShowToast("未能获取到该机甲的联机编号，请稍后重试！", true);
                return false;
            }

            int localPid = GetLocalPlayerId();
            string reqKey = string.Format(CultureInfo.InvariantCulture, "D_{0}_{1}", localPid, _txSeq++);

            _pendingDisActive = true;
            _pendingDisKey = reqKey;
            _pendingDisExpiresAt = Time.unscaledTime + 6.5f;
            _pendingDisFactory = factory;
            _pendingDisDropPos = factory != null ? (Vector2)factory.transform.position : (Vector2)mech.Vehicle.transform.position;

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "DISREQ~{0}~{1}~{2}~{3:F2}~{4:F2}",
                localPid,
                reqKey,
                netId,
                _pendingDisDropPos.x,
                _pendingDisDropPos.y);
            SendChatPacket(pkt);
            TitanMechManager.ShowToast("正在向房主请求整机拆解，请稍候…");
            return true;
        }

        // -----------------------------------------------------------------
        // Incoming NetChatSync Dispatch
        // -----------------------------------------------------------------

        internal static void HandleNetMessage(string rawText, bool isOnHost, int senderPlayerId)
        {
            try
            {
                if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(NET_PREFIX, StringComparison.Ordinal))
                    return;
                string body = rawText.Substring(NET_PREFIX.Length);
                string[] parts = body.Split('~');
                if (parts.Length < 2) return;

                string cmd = parts[0];
                int originId = -1;
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out originId))
                    originId = -1;
                int localId = GetLocalPlayerId();

                bool isFromSelf = localId >= 0 &&
                    ((originId >= 0 && originId == localId) ||
                     (senderPlayerId >= 0 && senderPlayerId == localId && originId < 0));

                switch (cmd)
                {
                    case "REQ":
                        if (isOnHost || IsHost())
                            HostBroadcastAllMechIdentities(respectCooldown: false);
                        break;

                    case "M":
                        if (!isHostOnlySkip(isOnHost, isFromSelf))
                            HandleClientMap(parts);
                        break;

                    case "U":
                        if (!isFromSelf)
                        {
                            HandleRemoteMutation(parts, isOnHost);
                            if (isOnHost && IsHost())
                                SendChatPacket(body, TitanDirectNet.CurrentRxPeer);
                        }
                        break;

                    case "AR":
                        if (!isFromSelf)
                        {
                            HandleRemoteAmmoRack(parts, isOnHost);
                            if (isOnHost && IsHost())
                                SendChatPacket(body, TitanDirectNet.CurrentRxPeer);
                        }
                        break;

                    case "PM":
                        if (!isFromSelf)
                        {
                            HandleIncomingPaintMeta(parts);
                            if (isOnHost && IsHost())
                                SendChatPacket(body, TitanDirectNet.CurrentRxPeer);
                        }
                        break;

                    case "PG":
                        if (isOnHost || IsHost())
                            HandleHostPaintGet(parts);
                        break;

                    case "POSE":
                        if (!isFromSelf)
                        {
                            HandleRemotePose(parts);
                            if (isOnHost && IsHost())
                                SendChatPacket(body, TitanDirectNet.CurrentRxPeer);
                        }
                        break;

                    case "ACT":
                        if (!isFromSelf)
                        {
                            HandleRemoteAction(parts);
                            if (isOnHost && IsHost())
                                SendChatPacket(body, TitanDirectNet.CurrentRxPeer);
                        }
                        break;

                    case "TP":
                        if (!isHostOnlySkip(isOnHost, isFromSelf))
                            HandleClientTeleport(parts);
                        break;

                    case "SBXREQ":
                        if (isOnHost || IsHost())
                            HandleHostSandboxSpawnReq(parts);
                        break;

                    case "ASMREQ":
                        if (isOnHost || IsHost())
                            HandleHostAsmReq(parts);
                        break;

                    case "ASMOK":
                        HandleClientAsmOk(parts, localId);
                        break;

                    case "ASMFAIL":
                        HandleClientAsmFail(parts, localId);
                        break;

                    case "DISREQ":
                        if (isOnHost || IsHost())
                            HandleHostDisReq(parts);
                        break;

                    case "DISOK":
                        HandleClientDisOk(parts, localId);
                        break;

                    case "DISFAIL":
                        HandleClientDisFail(parts, localId);
                        break;
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[TitanNetSync] 处理网络消息异常: " + ex.Message);
            }
        }

        private static bool isHostOnlySkip(bool isOnHost, bool isFromSelf)
        {
            return isOnHost || IsHost() || isFromSelf;
        }

        private static TitanLoadoutState BuildLoadoutFromCompactFields(string cfg, string livCode, string thmCode, string shdCode, string paintUid)
        {
            var st = new TitanLoadoutState
            {
                LiveryId = livCode == "1" ? "obsidian_guard" : "wasteland_olive",
                PaintRealisticShade = shdCode != "0",
                PaintUid = SanitizeToken(paintUid ?? ""),
            };
            DecodeConfigCompact(cfg, st);
            string decTheme = DecodeThemeCompact(thmCode);
            if (!string.IsNullOrEmpty(decTheme) &&
                !string.Equals(decTheme, "default", StringComparison.Ordinal) &&
                !string.Equals(decTheme, "obsidian_guard", StringComparison.Ordinal))
            {
                st.CustomThemeId = decTheme;
            }
            else if (string.Equals(decTheme, "obsidian_guard", StringComparison.Ordinal))
            {
                st.LiveryId = "obsidian_guard";
                st.CustomThemeId = "";
            }
            else
            {
                st.CustomThemeId = "";
            }
            return st;
        }

        private static void FlushPendingForMech(int netId, TitanMechAttachment mech)
        {
            if (mech == null || netId <= 0) return;
            if (_pendingAmmoByNetId.TryGetValue(netId, out var pa))
            {
                _pendingAmmoByNetId.Remove(netId);
                mech.ApplyNetAmmoRack(pa.Rack);
            }
            if (_pendingPaintMetaByNetId.TryGetValue(netId, out var pm))
            {
                _pendingPaintMetaByNetId.Remove(netId);
                ApplyRemotePaintMetaToMech(netId, mech, pm, requestMissing: IsClientOnly());
            }
        }

        private static void HandleClientMap(string[] parts)
        {
            // M~origin~netId~cfg~liv01~thmCode~shd01~paintUid~hp~maxHp~fuel~eng~headlight~gear~yaw~tx~ty
            if (parts.Length < 17) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;

            var loadout = BuildLoadoutFromCompactFields(parts[3], parts[4], parts[5], parts[6], parts[7]);
            float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float hullHp);
            float.TryParse(parts[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float maxHullHp);
            float.TryParse(parts[10], NumberStyles.Float, CultureInfo.InvariantCulture, out float fuel);
            bool engOn = parts[11] == "1";
            bool headOn = parts[12] == "1";
            int.TryParse(parts[13], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gear);
            float.TryParse(parts[14], NumberStyles.Float, CultureInfo.InvariantCulture, out float legYaw);
            float.TryParse(parts[15], NumberStyles.Float, CultureInfo.InvariantCulture, out float tx);
            float.TryParse(parts[16], NumberStyles.Float, CultureInfo.InvariantCulture, out float ty);

            var entry = new PendingNetMapEntry
            {
                Loadout = loadout,
                HullHp = hullHp,
                MaxHullHp = maxHullHp,
                ReactorFuel = fuel,
                EngineOn = engOn,
                HeadlightOn = headOn,
                Gear = Mathf.Clamp(gear, 1, 3),
                LegYawDeg = legYaw,
                TorsoDir = new Vector2(tx, ty),
                ReceivedAt = Time.unscaledTime,
            };

            if (TryResolveVehicleByNetId(netId, out var v) && v != null)
            {
                ApplyMapEntryToVehicle(netId, v, entry);
            }
            else
            {
                _pendingMapsByNetId[netId] = entry;
            }
        }

        private static void ApplyMapEntryToVehicle(int netId, BasicVehicle v, PendingNetMapEntry entry)
        {
            if (v == null || entry == null) return;
            TitanMechAttachment mech = null;
            if (!TitanMechAttachment.TryGet(v, out mech))
            {
                mech = TitanMechManager.EnsureMechAttached(v, entry.Loadout);
            }
            if (mech == null) return;

            mech.ApplyNetFullState(
                entry.Loadout,
                entry.HullHp,
                entry.MaxHullHp,
                entry.ReactorFuel,
                entry.EngineOn,
                entry.HeadlightOn,
                entry.Gear,
                entry.LegYawDeg,
                entry.TorsoDir,
                updateAmmoRack: false);

            FlushPendingForMech(netId, mech);
        }

        private static void HandleRemoteMutation(string[] parts, bool isOnHost)
        {
            // U~origin~netId~cfg~liv01~thmCode~shd01~paintUid~hp~maxHp~fuel~eng~headlight~gear
            if (parts.Length < 14) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;
            if (!TryResolveVehicleByNetId(netId, out var v) || v == null) return;
            if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null)
            {
                if (!TitanMechManager.IsMechVehicleData(v.vehicleData)) return;
                mech = TitanMechManager.EnsureMechAttached(v);
            }
            if (mech == null) return;

            var st = BuildLoadoutFromCompactFields(parts[3], parts[4], parts[5], parts[6], parts[7]);
            float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float hullHp);
            float.TryParse(parts[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float maxHullHp);
            float.TryParse(parts[10], NumberStyles.Float, CultureInfo.InvariantCulture, out float fuel);
            bool engOn = parts[11] == "1";
            bool headOn = parts[12] == "1";
            int.TryParse(parts[13], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gear);

            mech.ApplyNetFullState(
                st,
                hullHp,
                maxHullHp,
                fuel,
                engOn,
                headOn,
                Mathf.Clamp(gear, 1, 3),
                float.NaN,
                Vector2.zero,
                updateAmmoRack: false);

            if (isOnHost || IsHost())
                mech.MarkLoadoutDirtyAndPersist();
        }

        private static void HandleRemoteAmmoRack(string[] parts, bool isOnHost)
        {
            // AR~origin~netId~compactAmmo
            if (parts.Length < 4) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;

            var rack = DecodeAmmoCompact(parts[3]);
            if (TryResolveVehicleByNetId(netId, out var v) && v != null && TitanMechAttachment.TryGet(v, out var mech) && mech != null)
            {
                mech.ApplyNetAmmoRack(rack);
                if (isOnHost || IsHost())
                    mech.MarkLoadoutDirtyAndPersist();
            }
            else if (!isOnHost && IsClientOnly())
            {
                _pendingAmmoByNetId[netId] = new PendingAmmoRackEntry
                {
                    Rack = rack,
                    ReceivedAt = Time.unscaledTime,
                };
            }
        }

        private static void HandleIncomingPaintMeta(string[] parts)
        {
            // PM~origin~netId~paintUid~thmCode~shd01~h0~h1~h2~h3~h4
            if (parts.Length < 11) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;

            var pm = new PendingPaintMetaEntry
            {
                PaintUid = SanitizeToken(parts[3]),
                ThemeId = DecodeThemeCompact(parts[4]),
                RealisticShade = parts[5] != "0",
                Hashes = new[]
                {
                    string.IsNullOrEmpty(parts[6]) ? "0" : parts[6],
                    string.IsNullOrEmpty(parts[7]) ? "0" : parts[7],
                    string.IsNullOrEmpty(parts[8]) ? "0" : parts[8],
                    string.IsNullOrEmpty(parts[9]) ? "0" : parts[9],
                    string.IsNullOrEmpty(parts[10]) ? "0" : parts[10],
                },
                ReceivedAt = Time.unscaledTime,
            };

            if (TryResolveVehicleByNetId(netId, out var v) && v != null && TitanMechAttachment.TryGet(v, out var mech) && mech != null)
            {
                ApplyRemotePaintMetaToMech(netId, mech, pm, requestMissing: IsClientOnly());
            }
            else
            {
                _pendingPaintMetaByNetId[netId] = pm;
            }
        }

        private static void ApplyRemotePaintMetaToMech(int netId, TitanMechAttachment mech, PendingPaintMetaEntry pm, bool requestMissing)
        {
            if (mech == null || mech.Loadout == null || pm == null) return;

            string curUid = mech.Loadout.PaintUid ?? "";
            string curTheme = mech.GetEffectivePaintThemeId();
            bool curShade = mech.Loadout.PaintRealisticShade;
            if (!string.Equals(curUid, pm.PaintUid, StringComparison.Ordinal) ||
                !string.Equals(curTheme, pm.ThemeId, StringComparison.Ordinal) ||
                curShade != pm.RealisticShade)
            {
                if (!string.IsNullOrEmpty(curUid) && !string.Equals(curUid, pm.PaintUid, StringComparison.Ordinal))
                    InvalidateWireCacheForUid(curUid);
                mech.ApplyRemotePaintMeta(pm.PaintUid, pm.ThemeId, pm.RealisticShade);
            }

            float now = Time.unscaledTime;
            for (int s = 0; s < 5; s++)
            {
                string exp = pm.Hashes[s];
                string getKey = $"{netId}|{s}";
                string partId = mech.Loadout.GetPartIdForSlot(PaintSlots[s]);

                if (string.Equals(exp, "0", StringComparison.Ordinal))
                {
                    _pendingDelayedGets.Remove(getKey);
                    if (!string.IsNullOrEmpty(partId) && !string.IsNullOrEmpty(mech.Loadout.PaintUid))
                    {
                        string path = TitanPaintPersistence.GetPartPaintFilePath(mech.Loadout.PaintUid, partId, createDir: false);
                        if (!string.IsNullOrEmpty(path) && File.Exists(path))
                        {
                            mech.ApplyRemoteCustomPaintPartPng(mech.Loadout.PaintUid, partId, null, removeLayer: true);
                            InvalidateWireCacheForUid(mech.Loadout.PaintUid);
                        }
                    }
                    continue;
                }

                if (!requestMissing) continue;

                string localH = GetCurrentSlotHash8(mech, s);
                if (string.Equals(localH, exp, StringComparison.Ordinal))
                {
                    _pendingDelayedGets.Remove(getKey);
                    continue;
                }

                _pendingDelayedGets[getKey] = new PendingDelayedGet
                {
                    NetId = netId,
                    SlotIdx = s,
                    ExpectedHash8 = exp,
                    DueAt = now + DelayedGetSec,
                };
            }
        }

        private static void HandleHostPaintGet(string[] parts)
        {
            // PG~origin~netId~slotMask
            if (parts.Length < 4) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;
            if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mask) || mask <= 0)
                return;
            if (!TryResolveVehicleByNetId(netId, out var v) || v == null) return;
            if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null || mech.Loadout == null) return;

            int hostId = GetLocalPlayerId();
            string uid = mech.Loadout.PaintUid ?? "";
            float now = Time.unscaledTime;
            bool needMeta = false;

            for (int s = 0; s < 5; s++)
            {
                if ((mask & (1 << s)) == 0) continue;

                string cdKey = $"{netId}|{s}";
                if (_hostPushSlotCooldowns.TryGetValue(cdKey, out float nextAt) && now < nextAt)
                    continue;
                _hostPushSlotCooldowns[cdKey] = now + 2.5f;

                string partId = mech.Loadout.GetPartIdForSlot(PaintSlots[s]);
                PreparePartWireData(uid, partId, out string h8, out byte[] wire);
                if (string.Equals(h8, "0", StringComparison.Ordinal) || wire == null || wire.Length < 16)
                {
                    EnqueueClearSlot(netId, s, hostId);
                    needMeta = true;
                }
                else
                {
                    EnqueueSlotBytes(netId, s, hostId, h8, wire);
                }
            }

            if (needMeta)
            {
                SendPaintMetaPacket(hostId, netId, mech, CollectMechSlotHashes(mech));
            }
        }

        private static void PruneOlderIncomingForSlot(int netId, int slotIdx, string keepKey)
        {
            if (_incomingPaintAssemblies.Count == 0) return;
            List<string> del = null;
            foreach (var kv in _incomingPaintAssemblies)
            {
                var a = kv.Value;
                if (a != null && a.NetId == netId && a.SlotIdx == slotIdx &&
                    !string.Equals(kv.Key, keepKey, StringComparison.Ordinal))
                {
                    if (del == null) del = new List<string>(2);
                    del.Add(kv.Key);
                }
            }
            if (del != null)
            {
                for (int i = 0; i < del.Count; i++) _incomingPaintAssemblies.Remove(del[i]);
            }
        }

        internal static void HandleIncomingPaintBinary(byte[] data, int len, bool isOnHost, int senderPlayerId, LiteNetLib.NetPeer senderPeer)
        {
            try
            {
                if (data == null || len < 22 || data.Length < len) return;
                if (data[0] != BIN_OP_PAINT_CHUNK) return;

                int originId = ReadInt32LE(data, 1);
                int netId = ReadInt32LE(data, 5);
                int slotIdx = ReadInt32LE(data, 9);
                int transferId = ReadInt32LE(data, 13);
                int chunkIdx = ReadUInt16LE(data, 17);
                int totalChunks = ReadUInt16LE(data, 19);

                int pos = 21;
                int hashLen = data[pos++];
                if (pos + hashLen > len) return;
                string hash8 = hashLen > 0 ? SanitizeToken(Encoding.UTF8.GetString(data, pos, hashLen)) : "0";
                pos += hashLen;
                int sliceLen = len - pos;

                if (netId <= 0 || slotIdx < 0 || slotIdx >= 5) return;

                int localId = GetLocalPlayerId();
                bool isFromSelf = localId >= 0 &&
                    ((originId >= 0 && originId == localId) ||
                     (senderPlayerId >= 0 && senderPlayerId == localId && originId < 0));
                if (isFromSelf) return;

                if (totalChunks <= 0)
                {
                    if (isOnHost && IsHost())
                        TitanDirectNet.SendBinary(data, len, senderPeer);

                    if (TryResolveVehicleByNetId(netId, out var cv) && cv != null &&
                        TitanMechAttachment.TryGet(cv, out var cMech) && cMech != null && cMech.Loadout != null)
                    {
                        string partId = cMech.Loadout.GetPartIdForSlot(PaintSlots[slotIdx]);
                        if (!string.IsNullOrEmpty(partId))
                        {
                            cMech.ApplyRemoteCustomPaintPartPng(cMech.Loadout.PaintUid ?? "", partId, null, removeLayer: true);
                            InvalidateWireCacheForUid(cMech.Loadout.PaintUid ?? "");
                        }
                    }
                    _pendingDelayedGets.Remove($"{netId}|{slotIdx}");
                    return;
                }

                if (totalChunks > MaxTotalChunks || chunkIdx < 0 || chunkIdx >= totalChunks) return;

                if (isOnHost && IsHost())
                    TitanDirectNet.SendBinary(data, len, senderPeer);

                string asmKey = $"{netId}|{slotIdx}|{transferId}";
                float now = Time.unscaledTime;
                if (!_incomingPaintAssemblies.TryGetValue(asmKey, out var asm))
                {
                    PruneOlderIncomingForSlot(netId, slotIdx, asmKey);
                    asm = new PaintRxAssembly
                    {
                        Key = asmKey,
                        NetId = netId,
                        SlotIdx = slotIdx,
                        OriginId = originId,
                        TransferId = transferId,
                        TotalChunks = totalChunks,
                        Hash8 = string.IsNullOrEmpty(hash8) ? "0" : hash8,
                        Chunks = new byte[totalChunks][],
                        ReceivedCount = 0,
                        CreatedAt = now,
                        LastUpdatedAt = now,
                    };
                    _incomingPaintAssemblies[asmKey] = asm;
                }
                if (asm.TotalChunks != totalChunks || chunkIdx >= asm.Chunks.Length) return;
                asm.LastUpdatedAt = now;
                if (asm.Chunks[chunkIdx] == null)
                {
                    var copy = new byte[sliceLen];
                    if (sliceLen > 0) Buffer.BlockCopy(data, pos, copy, 0, sliceLen);
                    asm.Chunks[chunkIdx] = copy;
                    asm.ReceivedCount++;
                }

                if (asm.ReceivedCount < asm.TotalChunks) return;
                _incomingPaintAssemblies.Remove(asmKey);

                int totalBytes = 0;
                for (int i = 0; i < asm.Chunks.Length; i++)
                {
                    if (asm.Chunks[i] == null) return;
                    totalBytes += asm.Chunks[i].Length;
                }
                if (totalBytes < 16) return;

                var pngBytes = new byte[totalBytes];
                int writePos = 0;
                for (int i = 0; i < asm.Chunks.Length; i++)
                {
                    byte[] slice = asm.Chunks[i];
                    if (slice.Length > 0)
                    {
                        Buffer.BlockCopy(slice, 0, pngBytes, writePos, slice.Length);
                        writePos += slice.Length;
                    }
                }

                if (!TryResolveVehicleByNetId(netId, out var v) || v == null) return;
                if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null || mech.Loadout == null) return;

                string targetPartId = mech.Loadout.GetPartIdForSlot(PaintSlots[slotIdx]);
                if (string.IsNullOrEmpty(targetPartId)) return;

                string uid = mech.Loadout.PaintUid ?? "";
                string finalHash = string.IsNullOrEmpty(asm.Hash8) || asm.Hash8 == "0" ? ComputeHash8(pngBytes) : asm.Hash8;
                if (mech.ApplyRemoteCustomPaintPartPng(uid, targetPartId, pngBytes, removeLayer: false))
                {
                    CacheAppliedWireResult(mech.Loadout.PaintUid ?? uid, targetPartId, finalHash, pngBytes);
                    _pendingDelayedGets.Remove($"{netId}|{slotIdx}");
                }
            }
            catch (Exception ex)
            {
                ZedTitanMechPlugin.LogSource?.LogWarning("[TitanNetSync] 处理原生二进制涂装分片异常: " + ex.Message);
            }
        }

        private static void HandleRemotePose(string[] parts)
        {
            // POSE~origin~netId~legYaw~tx~ty~walkPhase~gaitAmp~stompPhase~recoil~mgSpin~flags
            if (parts.Length < 12) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;
            if (!TryResolveVehicleByNetId(netId, out var v) || v == null) return;
            if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null) return;
            if (mech.IsLocalPlayerDrivenNow()) return;

            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float legYaw);
            float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float tx);
            float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float ty);
            float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float walkPhase);
            float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float gaitAmp);
            float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float stompPhase);
            float.TryParse(parts[9], NumberStyles.Float, CultureInfo.InvariantCulture, out float recoil);
            float.TryParse(parts[10], NumberStyles.Float, CultureInfo.InvariantCulture, out float mgSpin);
            int.TryParse(parts[11], NumberStyles.Integer, CultureInfo.InvariantCulture, out int flags);

            mech.ApplyRemoteNetPose(legYaw, new Vector2(tx, ty), walkPhase, gaitAmp, stompPhase, recoil, mgSpin, flags);
        }

        private static void HandleRemoteAction(string[] parts)
        {
            // ACT~origin~netId~actKind~p1~p2~p3~p4~p5
            if (parts.Length < 9) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;
            if (!TryResolveVehicleByNetId(netId, out var v) || v == null) return;
            if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null) return;
            if (mech.IsLocalPlayerDrivenNow()) return;

            string actKind = UnescapeField(parts[3]);
            float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float p1);
            float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float p2);
            float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float p3);
            float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float p4);
            float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float p5);

            mech.PlayRemoteCombatAction(actKind, p1, p2, p3, p4, p5);
        }

        private static void HandleHostAsmReq(string[] parts)
        {
            // ASMREQ~origin~reqKey~cfg~liv01~thmCode~hpRatio~fx~fy~z
            if (parts.Length < 10) return;
            int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int senderPid);
            string reqKey = parts[2];
            if (!RememberReqKey("ASM|" + reqKey)) return;

            var st = BuildLoadoutFromCompactFields(parts[3], parts[4], parts[5], "1", "");
            if (string.IsNullOrEmpty(st.TorsoId) || string.IsNullOrEmpty(st.LegsId) || string.IsNullOrEmpty(st.CoreId))
            {
                SendChatPacket($"ASMFAIL~{GetLocalPlayerId()}~{reqKey}~{senderPid}~BadParts");
                return;
            }

            float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float hpRatio);
            float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float fx);
            float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float fy);
            int.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int z);

            Vector2 spawnPos = new Vector2(fx, fy) + new Vector2(0f, -0.55f);
            var mech = TitanMechManager.SpawnTitanMechWithLoadout(spawnPos, z, st, Mathf.Clamp(hpRatio, 0.05f, 1f), 100f);
            if (mech == null || mech.Vehicle == null)
            {
                SendChatPacket($"ASMFAIL~{GetLocalPlayerId()}~{reqKey}~{senderPid}~SpawnFailed");
                return;
            }

            int netId = 0;
            try { netId = ZedZone.Net.NetVehicleSync.instance?.HostGetOrAssignNetId(mech.Vehicle) ?? 0; } catch { }
            HostBroadcastAllMechIdentities(respectCooldown: false);
            SendChatPacket($"ASMOK~{GetLocalPlayerId()}~{reqKey}~{senderPid}~{netId}");
        }

        private static void HandleClientTeleport(string[] parts)
        {
            // TP~origin~netId~x~y~zLevel
            if (parts.Length < 6) return;
            if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId) || netId <= 0)
                return;
            if (!TryResolveVehicleByNetId(netId, out var v) || v == null) return;
            if (!TitanMechAttachment.TryGet(v, out var mech) || mech == null) return;
            float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float px);
            float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float py);
            int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int z);
            mech.ApplyRemoteTeleportSnap(new Vector2(px, py), z);
        }

        private static void HandleHostSandboxSpawnReq(string[] parts)
        {
            // SBXREQ~origin~reqKey~cfg~liv01~thmCode~x~y~zLevel~ammoCompact
            if (parts.Length < 9) return;
            string reqKey = parts[2];
            if (!RememberReqKey("SBX|" + reqKey)) return;
            var st = BuildLoadoutFromCompactFields(parts[3], parts[4], parts[5], "1", "");
            if (string.IsNullOrEmpty(st.TorsoId) || string.IsNullOrEmpty(st.LegsId) || string.IsNullOrEmpty(st.CoreId))
                return;

            float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float sx);
            float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float sy);
            int.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int z);
            if (parts.Length >= 10 && !string.IsNullOrEmpty(parts[9]))
            {
                var decoded = DecodeAmmoCompact(parts[9]);
                st.AmmoRack.Clear();
                for (int i = 0; i < decoded.Count; i++) st.AmmoRack.Add(decoded[i]);
            }

            float e = st.CoreId == "core_fusion" ? 150f : 100f;
            TitanMechManager.SpawnTitanMechWithLoadout(new Vector2(sx, sy), z, st, 1.0f, e);
        }

        private static void HandleClientAsmOk(string[] parts, int localId)
        {
            if (parts.Length < 5) return;
            string reqKey = parts[2];
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetPid);
            if (!_pendingAsmActive || !string.Equals(reqKey, _pendingAsmKey, StringComparison.Ordinal) || targetPid != localId)
                return;

            for (int i = 0; i < _pendingAsmItems.Count; i++)
            {
                try { TitanFactoryManager.RemoveSpecificItem(_pendingAsmItems[i]); } catch { }
            }
            if (_pendingAsmFactory != null)
            {
                try { TitanFactoryManager.SyncFactoryVisual(_pendingAsmFactory, false); } catch { }
            }
            ClearPendingClientTransactions();
            TitanMechManager.ShowToast("泰坦机甲总装完毕！请在【弹药仓】装入对应重型弹药后即可登机出战。", true);
            TitanFactoryUI.ForceRefreshCacheSoon();
        }

        private static void HandleClientAsmFail(string[] parts, int localId)
        {
            if (parts.Length < 5) return;
            string reqKey = parts[2];
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetPid);
            if (!_pendingAsmActive || !string.Equals(reqKey, _pendingAsmKey, StringComparison.Ordinal) || targetPid != localId)
                return;

            ClearPendingClientTransactions();
            TitanMechManager.ShowToast("房主总装失败，所有部件均已保留未被扣除。", true);
        }

        private static void HandleHostDisReq(string[] parts)
        {
            // DISREQ~origin~reqKey~netId~dropX~dropY
            if (parts.Length < 6) return;
            int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int senderPid);
            string reqKey = parts[2];
            if (!RememberReqKey("DIS|" + reqKey)) return;
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int netId);
            float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float dx);
            float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float dy);

            if (!TryResolveVehicleByNetId(netId, out var v) || v == null || !TitanMechAttachment.TryGet(v, out var mech) || mech == null)
            {
                SendChatPacket($"DISFAIL~{GetLocalPlayerId()}~{reqKey}~{senderPid}~NotFound");
                return;
            }
            if (v.driverCharacterController != null)
            {
                SendChatPacket($"DISFAIL~{GetLocalPlayerId()}~{reqKey}~{senderPid}~Occupied");
                return;
            }

            Vector2 dropPos = new Vector2(dx, dy);
            float hpRatio = mech.MaxHullHp > 1f ? Mathf.Clamp01(mech.CurrentHullHp / mech.MaxHullHp) : 1f;
            string cfg = EncodeConfigCompact(mech.Loadout);
            string compactAmmo = EncodeAmmoCompact(mech.Loadout?.AmmoRack, mech.Loadout != null ? mech.Loadout.MaxAmmoCrateSlots : 16);

            // Drop trunk items cleanly at gantry ground on host so world loot syncs
            try
            {
                var gc = GameController.instance;
                var trunk = v.vehicleData?.inventoryData;
                if (gc != null && trunk != null && trunk.itemList != null)
                {
                    int z = v.ZLevel;
                    for (int i = trunk.itemList.Count - 1; i >= 0; i--)
                    {
                        var item = trunk.itemList[i];
                        if (item == null) continue;
                        trunk.RemoveItem(item, false);
                        try { gc.DropItem(item, dropPos, 0f, 0f, false, 0f, (sbyte)z, 0); } catch { }
                    }
                }
            }
            catch { }

            TitanMechManager.RemoveVehicleCleanly(v);
            SendChatPacket(string.Format(
                CultureInfo.InvariantCulture,
                "DISOK~{0}~{1}~{2}~{3}~{4:F4}~{5}~{6}",
                GetLocalPlayerId(),
                reqKey,
                senderPid,
                netId,
                hpRatio,
                cfg,
                compactAmmo));
        }

        private static void HandleClientDisOk(string[] parts, int localId)
        {
            // DISOK~origin~reqKey~targetPid~netId~hpRatio~cfg~compactAmmo
            if (parts.Length < 8) return;
            string reqKey = parts[2];
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetPid);
            if (!_pendingDisActive || !string.Equals(reqKey, _pendingDisKey, StringComparison.Ordinal) || targetPid != localId)
                return;

            float.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float hpRatio);
            var st = new TitanLoadoutState();
            DecodeConfigCompact(parts[6], st);
            var ammoList = DecodeAmmoCompact(parts[7]);
            Vector2 dropPos = _pendingDisDropPos;
            var factory = _pendingDisFactory;
            ClearPendingClientTransactions();

            foreach (TitanSlotType slot in PaintSlots)
            {
                string pid = st.GetPartIdForSlot(slot);
                if (string.IsNullOrEmpty(pid)) continue;
                var partItem = TitanModularCatalog.CreatePartItemData(pid, slot == TitanSlotType.Torso ? hpRatio : 1f);
                TitanFactoryManager.GiveItemToPlayerSafely(partItem, dropPos);
            }
            for (int i = 0; i < ammoList.Count; i++)
            {
                var entry = ammoList[i];
                if (entry == null || string.IsNullOrEmpty(entry.AmmoId) || entry.Remaining <= 0) continue;
                var crate = TitanModularCatalog.CreateAmmoCrateItemData(entry.AmmoId, entry.Remaining);
                TitanFactoryManager.GiveItemToPlayerSafely(crate, dropPos);
            }

            if (factory != null)
            {
                try { TitanFactoryManager.SyncFactoryVisual(factory, false); } catch { }
            }
            TitanMechManager.ShowToast("整机拆解完成！全部模块与剩余弹药箱已回收至背包/龙门架地面。", true);
            TitanFactoryUI.ForceRefreshCacheSoon();
        }

        private static void HandleClientDisFail(string[] parts, int localId)
        {
            if (parts.Length < 5) return;
            string reqKey = parts[2];
            int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int targetPid);
            if (!_pendingDisActive || !string.Equals(reqKey, _pendingDisKey, StringComparison.Ordinal) || targetPid != localId)
                return;

            ClearPendingClientTransactions();
            string reason = parts[4];
            if (string.Equals(reason, "Occupied", StringComparison.Ordinal))
                TitanMechManager.ShowToast("驾驶员仍在驾驶舱内，请先下机再拆解整台机甲！", true);
            else
                TitanMechManager.ShowToast("房主未找到该机甲或状态已变动，无法拆解。", true);
        }
    }
}
