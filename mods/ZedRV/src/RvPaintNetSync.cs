using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    /// <summary>
    /// 房车联机全量外观同步系统（4 号独立二进制专线 MSG_ID=57602，文本信令前缀 __ZEDRV_P__: + 原生二进制 4KB 切片）。
    /// 基于 32 位内容指纹实现差分同步、0.04s 绿灯节拍平滑流控（<= 25包/秒）、房主与客机双向原生二进制直传。
    /// 支持槽位：0=车身/内饰/外挂 3D DIY 痛车 PNG、1=车顶机枪塔 3D 涂装 PNG、
    ///           2=本地自定义进口墙纸、3=本地自定义进口地板纸；同时实时同步 10 套底色漆、写实光影与内置预设。
    /// </summary>
    internal static class RvPaintNetSync
    {
        internal const string NET_PREFIX = "__ZEDRV_P__:";

        private const byte BIN_OP_PAINT_CHUNK = 1;
        private const int MaxBinarySliceBytes = 4096;
        private const float ChunkSendIntervalSec = 0.04f;
        private const int MaxTotalChunks = 2048;

        internal const int SlotBody = 0;
        internal const int SlotTurret = 1;
        internal const int SlotWall = 2;
        internal const int SlotFloor = 3;

        private const int CompressTriggerBytes = 120 * 1024;
        private const int SecondaryShrinkBytes = 195 * 1024;
        private const int MaxWireBytesPaint = 260 * 1024;
        private const int MaxWireBytesSurface = 140 * 1024;

        private const float RxTimeoutSec = 35f;
        private const float RxStaleSelfHealSec = 2.0f;
        private const float DelayedGetSec = 0.45f;

        private sealed class SlotWireCacheEntry
        {
            public string SourceSig = "";
            public string Hash8 = "0";
            public byte[] WireBytes;
        }

        private sealed class PendingMetaRecord
        {
            public string RvUid = "";
            public string PaintId = "default";
            public bool Shade = true;
            public string WallToken = "";
            public float WallTile = RvInteriorSurfaces.DEFAULT_WALL_TILE;
            public string FloorToken = "";
            public float FloorTile = RvInteriorSurfaces.DEFAULT_FLOOR_TILE;
            public string[] Hashes = { "0", "0", "0", "0" };
            public float ReceivedAt;
        }

        private sealed class PendingDelayedGet
        {
            public string RvUid = "";
            public int Slot;
            public string ExpectedHash8 = "0";
            public float DueAt;
        }

        private sealed class OutgoingChunkItem
        {
            public string RvUid = "";
            public int Slot;
            public int TransferId;
            public int OriginId;
            public int ChunkIndex;
            public int TotalChunks;
            public string Hash8 = "0";
            public byte[] RawSlice;
            public bool Cancelled;
        }

        private sealed class IncomingRxAssembly
        {
            public string Key = "";
            public string RvUid = "";
            public int Slot;
            public int OriginId;
            public int TransferId;
            public int TotalChunks;
            public string Hash8 = "0";
            public byte[][] Chunks;
            public int ReceivedCount;
            public float CreatedAt;
            public float LastUpdatedAt;
        }

        private static bool _wasOnline;
        private static int _transferSeq = 1;
        private static float _nextChunkSendAt = -10f;

        private static readonly Dictionary<string, SlotWireCacheEntry> _wireCache =
            new Dictionary<string, SlotWireCacheEntry>(StringComparer.Ordinal);

        private static readonly Dictionary<string, string[]> _preEditHashesByUid =
            new Dictionary<string, string[]>(StringComparer.Ordinal);

        private static readonly Dictionary<string, PendingMetaRecord> _pendingMetaByUid =
            new Dictionary<string, PendingMetaRecord>(StringComparer.Ordinal);

        private static readonly Dictionary<string, PendingDelayedGet> _pendingDelayedGets =
            new Dictionary<string, PendingDelayedGet>(StringComparer.Ordinal);

        private static readonly Queue<OutgoingChunkItem> _outgoingChunks = new Queue<OutgoingChunkItem>(256);
        private static readonly List<OutgoingChunkItem> _outgoingTracker = new List<OutgoingChunkItem>(256);

        private static readonly Dictionary<string, IncomingRxAssembly> _incomingByKey =
            new Dictionary<string, IncomingRxAssembly>(StringComparer.Ordinal);

        private static readonly Dictionary<string, float> _clientReqCooldown =
            new Dictionary<string, float>(StringComparer.Ordinal);

        private static readonly Dictionary<string, float> _clientGetCooldown =
            new Dictionary<string, float>(StringComparer.Ordinal);

        private static readonly Dictionary<string, float> _hostMetaCooldown =
            new Dictionary<string, float>(StringComparer.Ordinal);

        private static readonly Dictionary<string, float> _hostPushSlotCooldown =
            new Dictionary<string, float>(StringComparer.Ordinal);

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
                if (!IsOnline()) return -1;
                var nm = ZedZone.Net.NetworkManager.instance;
                return nm != null ? nm.localPlayerId : -1;
            }
            catch { return -1; }
        }

        internal static void ResetSession()
        {
            _wasOnline = false;
            _nextChunkSendAt = -10f;
            _wireCache.Clear();
            _preEditHashesByUid.Clear();
            _pendingMetaByUid.Clear();
            _pendingDelayedGets.Clear();
            _outgoingChunks.Clear();
            _outgoingTracker.Clear();
            _incomingByKey.Clear();
            _clientReqCooldown.Clear();
            _clientGetCooldown.Clear();
            _hostMetaCooldown.Clear();
            _hostPushSlotCooldown.Clear();
        }

        private static void SendPacket(string body, LiteNetLib.NetPeer except = null)
        {
            if (string.IsNullOrEmpty(body) || !IsOnline()) return;
            try
            {
                ZedRvDirectNet.SendText(NET_PREFIX + body, except);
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

        private static void SendBinaryChunkPacket(OutgoingChunkItem item)
        {
            string cleanUid = SanitizeToken(item.RvUid);
            string cleanHash = SanitizeToken(item.Hash8);
            byte[] uidBytes = Encoding.UTF8.GetBytes(cleanUid ?? "");
            byte[] hashBytes = Encoding.UTF8.GetBytes(cleanHash ?? "");
            int uidLen = Math.Min(uidBytes.Length, 255);
            int hashLen = Math.Min(hashBytes.Length, 255);
            int sliceLen = item.RawSlice != null ? item.RawSlice.Length : 0;

            int totalLen = 19 + uidLen + hashLen + sliceLen;
            var pkt = new byte[totalLen];
            pkt[0] = BIN_OP_PAINT_CHUNK;
            WriteInt32LE(pkt, 1, item.OriginId);
            WriteInt32LE(pkt, 5, item.Slot);
            WriteInt32LE(pkt, 9, item.TransferId);
            WriteUInt16LE(pkt, 13, (ushort)item.ChunkIndex);
            WriteUInt16LE(pkt, 15, (ushort)item.TotalChunks);
            int pos = 17;
            pkt[pos++] = (byte)uidLen;
            if (uidLen > 0)
            {
                Buffer.BlockCopy(uidBytes, 0, pkt, pos, uidLen);
                pos += uidLen;
            }
            pkt[pos++] = (byte)hashLen;
            if (hashLen > 0)
            {
                Buffer.BlockCopy(hashBytes, 0, pkt, pos, hashLen);
                pos += hashLen;
            }
            if (sliceLen > 0)
            {
                Buffer.BlockCopy(item.RawSlice, 0, pkt, pos, sliceLen);
            }

            ZedRvDirectNet.SendBinary(pkt, pkt.Length);
        }

        private static string SanitizeToken(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            return raw.Replace("~", "").Replace("\r", "").Replace("\n", "");
        }

        private static string EncodeSurfaceToken(string key)
        {
            string norm = RvInteriorSurfaces.NormalizeKey(key);
            if (string.IsNullOrEmpty(norm)) return "";
            if (norm.StartsWith("file:", StringComparison.Ordinal)) return "*";
            if (norm.StartsWith("preset:", StringComparison.Ordinal))
                return "@" + SanitizeToken(norm.Substring(7));
            return SanitizeToken(norm);
        }

        private static string DecodeSurfaceToken(string tok)
        {
            if (string.IsNullOrEmpty(tok)) return "";
            if (string.Equals(tok, "*", StringComparison.Ordinal)) return "*";
            if (tok.StartsWith("@", StringComparison.Ordinal))
                return "preset:" + tok.Substring(1);
            return RvInteriorSurfaces.NormalizeKey(tok);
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
        // Per-Frame Pump & Timeout Maintenance
        // -----------------------------------------------------------------

        internal static void TickUpdate()
        {
            ZedRvDirectNet.EnsureRegistered();
            bool online = IsOnline();
            if (!online)
            {
                if (_wasOnline) ResetSession();
                return;
            }
            _wasOnline = true;

            float now = Time.unscaledTime;
            while (now >= _nextChunkSendAt && _outgoingChunks.Count > 0)
            {
                var item = _outgoingChunks.Dequeue();
                if (item == null || item.Cancelled) continue;

                SendBinaryChunkPacket(item);
                _nextChunkSendAt = now + ChunkSendIntervalSec;
                break;
            }

            if (_outgoingChunks.Count == 0 && _outgoingTracker.Count > 0)
            {
                _outgoingTracker.Clear();
            }

            // 客机处理延迟补拉队列（避免与房主主动推送重发冲突）
            if (IsClientOnly() && _pendingDelayedGets.Count > 0)
            {
                Dictionary<string, int> uidToMask = null;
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

                    var rv = RvManager.FindLiveRvByUid(req.RvUid);
                    if (rv == null) continue;

                    string localHash = GetCurrentSlotHash8(rv, req.Slot);
                    if (string.Equals(localHash, req.ExpectedHash8, StringComparison.Ordinal))
                        continue;

                    if (HasFreshIncomingAssembly(req.RvUid, req.Slot, req.ExpectedHash8, now))
                        continue;

                    string cdKey = $"{req.RvUid}|{req.Slot}";
                    if (_clientGetCooldown.TryGetValue(cdKey, out float nextAt) && now < nextAt)
                        continue;
                    _clientGetCooldown[cdKey] = now + 7.0f;

                    if (uidToMask == null) uidToMask = new Dictionary<string, int>(StringComparer.Ordinal);
                    uidToMask.TryGetValue(req.RvUid, out int m);
                    m |= (1 << req.Slot);
                    uidToMask[req.RvUid] = m;
                }

                if (removeKeys != null)
                {
                    for (int i = 0; i < removeKeys.Count; i++)
                        _pendingDelayedGets.Remove(removeKeys[i]);
                }

                if (uidToMask != null)
                {
                    int localId = GetLocalPlayerId();
                    foreach (var kv in uidToMask)
                    {
                        SendPacket($"G~{localId}~{SanitizeToken(kv.Key)}~{kv.Value}");
                    }
                }
            }

            // 清理超时残包
            if (_incomingByKey.Count > 0)
            {
                List<string> stale = null;
                foreach (var kv in _incomingByKey)
                {
                    if (now - kv.Value.CreatedAt > RxTimeoutSec)
                    {
                        if (stale == null) stale = new List<string>(4);
                        stale.Add(kv.Key);
                    }
                }
                if (stale != null)
                {
                    for (int i = 0; i < stale.Count; i++) _incomingByKey.Remove(stale[i]);
                }
            }

            // 清理过期预到达 META
            if (_pendingMetaByUid.Count > 0)
            {
                List<string> staleMeta = null;
                foreach (var kv in _pendingMetaByUid)
                {
                    if (now - kv.Value.ReceivedAt > 25f)
                    {
                        if (staleMeta == null) staleMeta = new List<string>(4);
                        staleMeta.Add(kv.Key);
                    }
                }
                if (staleMeta != null)
                {
                    for (int i = 0; i < staleMeta.Count; i++) _pendingMetaByUid.Remove(staleMeta[i]);
                }
            }
        }

        private static bool HasFreshIncomingAssembly(string rvUid, int slot, string hash8, float now)
        {
            foreach (var kv in _incomingByKey)
            {
                var asm = kv.Value;
                if (asm == null) continue;
                if (asm.Slot == slot &&
                    string.Equals(asm.RvUid, rvUid, StringComparison.Ordinal) &&
                    string.Equals(asm.Hash8, hash8, StringComparison.Ordinal) &&
                    now - asm.LastUpdatedAt <= RxStaleSelfHealSec)
                {
                    return true;
                }
            }
            return false;
        }

        // -----------------------------------------------------------------
        // Public Lifecycle Hooks
        // -----------------------------------------------------------------

        internal static void CaptureSnapshotBeforeEdit(RvVehicleAttachment rv)
        {
            if (rv == null || string.IsNullOrEmpty(rv.RvUid)) return;
            var hashes = new string[4];
            for (int s = 0; s < 4; s++)
            {
                PrepareSlotWireData(rv, s, out string h8, out _);
                hashes[s] = h8;
            }
            _preEditHashesByUid[rv.RvUid] = hashes;
        }

        internal static void BroadcastFullAppearanceAfterLocalEdit(RvVehicleAttachment rv)
        {
            if (!IsOnline() || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;

            InvalidateWireCacheForUid(rv.RvUid);

            _preEditHashesByUid.TryGetValue(rv.RvUid, out string[] oldHashes);
            string[] newHashes = new string[4];
            byte[][] wireArr = new byte[4][];

            for (int s = 0; s < 4; s++)
            {
                PrepareSlotWireData(rv, s, out newHashes[s], out wireArr[s]);
            }

            int localId = GetLocalPlayerId();
            SendMetaPacket(rv, localId, newHashes);

            for (int s = 0; s < 4; s++)
            {
                string oldH = (oldHashes != null && oldHashes.Length > s) ? oldHashes[s] : null;
                if (!string.Equals(newHashes[s], "0", StringComparison.Ordinal) &&
                    wireArr[s] != null &&
                    !string.Equals(newHashes[s], oldH, StringComparison.Ordinal))
                {
                    EnqueueSlotBytes(rv.RvUid, s, localId, newHashes[s], wireArr[s]);
                }
            }

            _preEditHashesByUid[rv.RvUid] = newHashes;
        }

        internal static void BroadcastMetaOnly(RvVehicleAttachment rv, bool alsoSendClearBody = false, bool alsoSendClearTurret = false)
        {
            if (!IsOnline() || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;

            InvalidateWireCacheForUid(rv.RvUid);
            string[] hashes = new string[4];
            for (int s = 0; s < 4; s++)
            {
                PrepareSlotWireData(rv, s, out hashes[s], out _);
            }

            int localId = GetLocalPlayerId();
            SendMetaPacket(rv, localId, hashes);

            if (alsoSendClearBody && string.Equals(hashes[SlotBody], "0", StringComparison.Ordinal))
                EnqueueClearSlot(rv.RvUid, SlotBody, localId);
            if (alsoSendClearTurret && string.Equals(hashes[SlotTurret], "0", StringComparison.Ordinal))
                EnqueueClearSlot(rv.RvUid, SlotTurret, localId);
        }

        internal static void HostBroadcastMetaForRv(RvVehicleAttachment rv, bool force)
        {
            if (!IsHost() || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;

            float now = Time.unscaledTime;
            if (!force && _hostMetaCooldown.TryGetValue(rv.RvUid, out float nextAt) && now < nextAt)
                return;
            _hostMetaCooldown[rv.RvUid] = now + 2.0f;

            string[] hashes = new string[4];
            for (int s = 0; s < 4; s++)
            {
                PrepareSlotWireData(rv, s, out hashes[s], out _);
            }
            SendMetaPacket(rv, GetLocalPlayerId(), hashes);
        }

        internal static void OnClientRvAttached(RvVehicleAttachment rv)
        {
            if (!IsClientOnly() || rv == null || string.IsNullOrEmpty(rv.RvUid)) return;

            if (_pendingMetaByUid.TryGetValue(rv.RvUid, out var pending))
            {
                _pendingMetaByUid.Remove(rv.RvUid);
                ApplyRemoteMetaToRv(rv, pending, requestMissing: true);
                return;
            }

            float now = Time.unscaledTime;
            if (_clientReqCooldown.TryGetValue(rv.RvUid, out float nextAt) && now < nextAt)
                return;
            _clientReqCooldown[rv.RvUid] = now + 6.0f;
            SendPacket($"R~{GetLocalPlayerId()}~{SanitizeToken(rv.RvUid)}");
        }

        // -----------------------------------------------------------------
        // Incoming Dispatch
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
                    case "R":
                        // R~origin~rvUid
                        if ((isOnHost || IsHost()) && parts.Length >= 3)
                        {
                            string uid = SanitizeToken(parts[2]);
                            var rv = RvManager.FindLiveRvByUid(uid);
                            if (rv != null) HostBroadcastMetaForRv(rv, force: true);
                        }
                        break;

                    case "G":
                        // G~origin~rvUid~slotMask
                        if ((isOnHost || IsHost()) && parts.Length >= 4)
                        {
                            HandleHostGetSlots(parts[2], parts[3]);
                        }
                        break;

                    case "M":
                        if (!isFromSelf)
                        {
                            HandleIncomingMeta(parts);
                            if (isOnHost && IsHost())
                                SendPacket(body, ZedRvDirectNet.CurrentRxPeer);
                        }
                        break;
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("[NetPaint] 处理痛车同步信令异常: " + ex.Message);
            }
        }

        private static void HandleHostGetSlots(string rawUid, string rawMask)
        {
            if (!int.TryParse(rawMask, NumberStyles.Integer, CultureInfo.InvariantCulture, out int mask) || mask <= 0)
                return;
            string uid = SanitizeToken(rawUid);
            var rv = RvManager.FindLiveRvByUid(uid);
            if (rv == null) return;

            int hostId = GetLocalPlayerId();
            float now = Time.unscaledTime;
            bool needClearMeta = false;

            for (int s = 0; s < 4; s++)
            {
                if ((mask & (1 << s)) == 0) continue;

                string cdKey = $"{uid}|{s}";
                if (_hostPushSlotCooldown.TryGetValue(cdKey, out float nextAt) && now < nextAt)
                    continue;
                _hostPushSlotCooldown[cdKey] = now + 2.5f;

                PrepareSlotWireData(rv, s, out string h8, out byte[] wire);
                if (string.Equals(h8, "0", StringComparison.Ordinal) || wire == null || wire.Length < 16)
                {
                    EnqueueClearSlot(uid, s, hostId);
                    needClearMeta = true;
                }
                else
                {
                    EnqueueSlotBytes(uid, s, hostId, h8, wire);
                }
            }

            if (needClearMeta)
            {
                HostBroadcastMetaForRv(rv, force: true);
            }
        }

        private static void HandleIncomingMeta(string[] parts)
        {
            // M~origin~rvUid~paintId~shade~wallTok~wallTile~floorTok~floorTile~h0~h1~h2~h3
            if (parts.Length < 13) return;
            string uid = SanitizeToken(parts[2]);
            if (string.IsNullOrEmpty(uid)) return;

            float wTile = RvInteriorSurfaces.DEFAULT_WALL_TILE;
            float fTile = RvInteriorSurfaces.DEFAULT_FLOOR_TILE;
            if (float.TryParse(parts[6], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedWt))
                wTile = RvInteriorSurfaces.ClampTile(parsedWt, false);
            if (float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float parsedFt))
                fTile = RvInteriorSurfaces.ClampTile(parsedFt, true);

            var meta = new PendingMetaRecord
            {
                RvUid = uid,
                PaintId = RvPaintThemes.NormalizeId(parts[3]),
                Shade = parts[4] != "0",
                WallToken = DecodeSurfaceToken(parts[5]),
                WallTile = wTile,
                FloorToken = DecodeSurfaceToken(parts[7]),
                FloorTile = fTile,
                Hashes = new[]
                {
                    string.IsNullOrEmpty(parts[9]) ? "0" : parts[9],
                    string.IsNullOrEmpty(parts[10]) ? "0" : parts[10],
                    string.IsNullOrEmpty(parts[11]) ? "0" : parts[11],
                    string.IsNullOrEmpty(parts[12]) ? "0" : parts[12],
                },
                ReceivedAt = Time.unscaledTime,
            };

            var rv = RvManager.FindLiveRvByUid(uid);
            if (rv == null)
            {
                _pendingMetaByUid[uid] = meta;
                return;
            }

            ApplyRemoteMetaToRv(rv, meta, requestMissing: IsClientOnly());
        }

        private static void ApplyRemoteMetaToRv(RvVehicleAttachment rv, PendingMetaRecord meta, bool requestMissing)
        {
            if (rv == null || meta == null) return;

            bool clearBody = string.Equals(meta.Hashes[SlotBody], "0", StringComparison.Ordinal);
            bool clearTurret = string.Equals(meta.Hashes[SlotTurret], "0", StringComparison.Ordinal);

            rv.ApplyRemotePaintMetadata(
                meta.PaintId,
                meta.Shade,
                meta.WallToken,
                meta.WallTile,
                meta.FloorToken,
                meta.FloorTile,
                clearBody,
                clearTurret);

            if (clearBody) _wireCache.Remove($"{rv.RvUid}|{SlotBody}");
            if (clearTurret) _wireCache.Remove($"{rv.RvUid}|{SlotTurret}");

            if (!requestMissing) return;

            float now = Time.unscaledTime;
            for (int s = 0; s < 4; s++)
            {
                string exp = meta.Hashes[s];
                string getKey = $"{rv.RvUid}|{s}";
                if (string.Equals(exp, "0", StringComparison.Ordinal))
                {
                    _pendingDelayedGets.Remove(getKey);
                    continue;
                }

                string localH = GetCurrentSlotHash8(rv, s);
                if (string.Equals(localH, exp, StringComparison.Ordinal))
                {
                    _pendingDelayedGets.Remove(getKey);
                    continue;
                }

                _pendingDelayedGets[getKey] = new PendingDelayedGet
                {
                    RvUid = rv.RvUid,
                    Slot = s,
                    ExpectedHash8 = exp,
                    DueAt = now + DelayedGetSec,
                };
            }
        }

        internal static void HandleIncomingBinary(byte[] data, int len, bool isOnHost, int senderPlayerId, LiteNetLib.NetPeer senderPeer)
        {
            try
            {
                if (data == null || len < 19 || data.Length < len) return;
                if (data[0] != BIN_OP_PAINT_CHUNK) return;

                int originId = ReadInt32LE(data, 1);
                int slot = ReadInt32LE(data, 5);
                int tid = ReadInt32LE(data, 9);
                int idx = ReadUInt16LE(data, 13);
                int tot = ReadUInt16LE(data, 15);

                int pos = 17;
                int uidLen = data[pos++];
                if (pos + uidLen + 1 > len) return;
                string uid = uidLen > 0 ? SanitizeToken(Encoding.UTF8.GetString(data, pos, uidLen)) : "";
                pos += uidLen;

                int hashLen = data[pos++];
                if (pos + hashLen > len) return;
                string hash8 = hashLen > 0 ? SanitizeToken(Encoding.UTF8.GetString(data, pos, hashLen)) : "0";
                pos += hashLen;

                int sliceLen = len - pos;
                if (string.IsNullOrEmpty(uid) || slot < SlotBody || slot > SlotFloor) return;

                int localId = GetLocalPlayerId();
                bool isFromSelf = localId >= 0 &&
                    ((originId >= 0 && originId == localId) ||
                     (senderPlayerId >= 0 && senderPlayerId == localId && originId < 0));
                if (isFromSelf) return;

                if (tot == 0)
                {
                    if (isOnHost && IsHost())
                        ZedRvDirectNet.SendBinary(data, len, senderPeer);

                    var clrRv = RvManager.FindLiveRvByUid(uid);
                    if (clrRv != null)
                    {
                        if (slot == SlotBody) clrRv.ApplyRemoteCustom3DPaintBytes(false, null);
                        else if (slot == SlotTurret) clrRv.ApplyRemoteCustom3DPaintBytes(true, null);
                        else clrRv.ApplyRemoteCustomInteriorSurfaceBytes(slot == SlotFloor, "0", null);
                    }
                    _wireCache.Remove($"{uid}|{slot}");
                    return;
                }

                if (tot > MaxTotalChunks || idx < 0 || idx >= tot) return;

                // 直接透传原生二进制分片给其他客机（排除来源客机并保留源 originId）
                if (isOnHost && IsHost())
                    ZedRvDirectNet.SendBinary(data, len, senderPeer);

                string asmKey = $"{uid}|{slot}|{tid}";
                float now = Time.unscaledTime;
                if (!_incomingByKey.TryGetValue(asmKey, out var asm))
                {
                    PruneOlderIncomingForSlot(uid, slot, asmKey);
                    asm = new IncomingRxAssembly
                    {
                        Key = asmKey,
                        RvUid = uid,
                        Slot = slot,
                        OriginId = originId,
                        TransferId = tid,
                        TotalChunks = tot,
                        Hash8 = string.IsNullOrEmpty(hash8) ? "0" : hash8,
                        Chunks = new byte[tot][],
                        ReceivedCount = 0,
                        CreatedAt = now,
                        LastUpdatedAt = now,
                    };
                    _incomingByKey[asmKey] = asm;
                }

                if (asm.TotalChunks != tot || idx >= asm.Chunks.Length) return;
                asm.LastUpdatedAt = now;
                if (asm.Chunks[idx] == null)
                {
                    var copy = new byte[sliceLen];
                    if (sliceLen > 0) Buffer.BlockCopy(data, pos, copy, 0, sliceLen);
                    asm.Chunks[idx] = copy;
                    asm.ReceivedCount++;
                }

                if (asm.ReceivedCount < asm.TotalChunks) return;
                _incomingByKey.Remove(asmKey);

                int totalBytes = 0;
                for (int i = 0; i < asm.Chunks.Length; i++)
                {
                    if (asm.Chunks[i] == null) return;
                    totalBytes += asm.Chunks[i].Length;
                }
                if (totalBytes < 16) return;

                var rxBytes = new byte[totalBytes];
                int writePos = 0;
                for (int i = 0; i < asm.Chunks.Length; i++)
                {
                    byte[] c = asm.Chunks[i];
                    if (c.Length > 0)
                    {
                        Buffer.BlockCopy(c, 0, rxBytes, writePos, c.Length);
                        writePos += c.Length;
                    }
                }

                var rv = RvManager.FindLiveRvByUid(uid);
                if (rv == null) return;

                string finalHash = string.IsNullOrEmpty(asm.Hash8) || asm.Hash8 == "0" ? ComputeHash8(rxBytes) : asm.Hash8;
                bool ok = false;
                if (slot == SlotBody)
                    ok = rv.ApplyRemoteCustom3DPaintBytes(isTurret: false, rxBytes);
                else if (slot == SlotTurret)
                    ok = rv.ApplyRemoteCustom3DPaintBytes(isTurret: true, rxBytes);
                else
                    ok = rv.ApplyRemoteCustomInteriorSurfaceBytes(isFloor: slot == SlotFloor, finalHash, rxBytes);

                if (ok)
                {
                    CacheAppliedWireResult(rv, slot, finalHash, rxBytes);
                    _pendingDelayedGets.Remove($"{uid}|{slot}");
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("[NetPaint] 处理原生二进制痛车分片异常: " + ex.Message);
            }
        }

        private static void PruneOlderIncomingForSlot(string uid, int slot, string keepKey)
        {
            if (_incomingByKey.Count == 0) return;
            List<string> del = null;
            foreach (var kv in _incomingByKey)
            {
                var a = kv.Value;
                if (a != null && a.Slot == slot &&
                    string.Equals(a.RvUid, uid, StringComparison.Ordinal) &&
                    !string.Equals(kv.Key, keepKey, StringComparison.Ordinal))
                {
                    if (del == null) del = new List<string>(2);
                    del.Add(kv.Key);
                }
            }
            if (del != null)
            {
                for (int i = 0; i < del.Count; i++) _incomingByKey.Remove(del[i]);
            }
        }

        // -----------------------------------------------------------------
        // Packet Construction & Wire Data Preparation
        // -----------------------------------------------------------------

        private static void SendMetaPacket(RvVehicleAttachment rv, int originId, string[] hashes)
        {
            if (rv == null || rv.Record == null || hashes == null || hashes.Length < 4) return;
            var rec = rv.Record;
            string paintId = SanitizeToken(RvPaintThemes.NormalizeId(rec.PaintId));
            string shadeStr = rec.Custom3DPaintRealisticShade ? "1" : "0";
            string wTok = EncodeSurfaceToken(rec.InteriorWallTex);
            string fTok = EncodeSurfaceToken(rec.InteriorFloorTex);
            string wTile = RvInteriorSurfaces.ClampTile(rec.InteriorWallTile, false).ToString("0.##", CultureInfo.InvariantCulture);
            string fTile = RvInteriorSurfaces.ClampTile(rec.InteriorFloorTile, true).ToString("0.##", CultureInfo.InvariantCulture);

            string pkt = string.Format(
                CultureInfo.InvariantCulture,
                "M~{0}~{1}~{2}~{3}~{4}~{5}~{6}~{7}~{8}~{9}~{10}~{11}",
                originId,
                SanitizeToken(rv.RvUid),
                paintId,
                shadeStr,
                wTok,
                wTile,
                fTok,
                fTile,
                hashes[0] ?? "0",
                hashes[1] ?? "0",
                hashes[2] ?? "0",
                hashes[3] ?? "0");
            SendPacket(pkt);
        }

        private static void EnqueueClearSlot(string rvUid, int slot, int originId)
        {
            CancelPendingOutgoingForSlot(rvUid, slot);
            int tid = _transferSeq++;
            var item = new OutgoingChunkItem
            {
                RvUid = rvUid,
                Slot = slot,
                TransferId = tid,
                OriginId = originId,
                ChunkIndex = 0,
                TotalChunks = 0,
                Hash8 = "0",
                RawSlice = null,
                Cancelled = false,
            };
            _outgoingChunks.Enqueue(item);
            _outgoingTracker.Add(item);
        }

        private static void EnqueueSlotBytes(string rvUid, int slot, int originId, string hash8, byte[] wireBytes)
        {
            if (string.IsNullOrEmpty(rvUid) || wireBytes == null || wireBytes.Length < 16 || !IsOnline())
                return;

            CancelPendingOutgoingForSlot(rvUid, slot);

            int tid = _transferSeq++;
            string cleanUid = SanitizeToken(rvUid);
            string cleanHash = string.IsNullOrEmpty(hash8) ? ComputeHash8(wireBytes) : SanitizeToken(hash8);

            int totalChunks = (wireBytes.Length + MaxBinarySliceBytes - 1) / MaxBinarySliceBytes;
            if (totalChunks < 1) totalChunks = 1;
            if (totalChunks > MaxTotalChunks)
            {
                ZedRVPlugin.LogWarn($"[NetPaint] 痛车或贴图分片数超上限({totalChunks} > {MaxTotalChunks})，已跳过发送 slot={slot}");
                return;
            }

            for (int c = 0; c < totalChunks; c++)
            {
                int start = c * MaxBinarySliceBytes;
                int len = Math.Min(MaxBinarySliceBytes, wireBytes.Length - start);
                var slice = new byte[len];
                Buffer.BlockCopy(wireBytes, start, slice, 0, len);
                var item = new OutgoingChunkItem
                {
                    RvUid = cleanUid,
                    Slot = slot,
                    TransferId = tid,
                    OriginId = originId,
                    ChunkIndex = c,
                    TotalChunks = totalChunks,
                    Hash8 = cleanHash,
                    RawSlice = slice,
                    Cancelled = false,
                };
                _outgoingChunks.Enqueue(item);
                _outgoingTracker.Add(item);
            }
        }

        private static void CancelPendingOutgoingForSlot(string rvUid, int slot)
        {
            for (int i = 0; i < _outgoingTracker.Count; i++)
            {
                var it = _outgoingTracker[i];
                if (it != null && !it.Cancelled && it.Slot == slot &&
                    string.Equals(it.RvUid, rvUid, StringComparison.Ordinal))
                {
                    it.Cancelled = true;
                }
            }
        }

        private static void InvalidateWireCacheForUid(string rvUid)
        {
            if (string.IsNullOrEmpty(rvUid)) return;
            for (int s = 0; s < 4; s++)
            {
                _wireCache.Remove($"{rvUid}|{s}");
            }
        }

        private static string GetCurrentSlotHash8(RvVehicleAttachment rv, int slot)
        {
            PrepareSlotWireData(rv, slot, out string h8, out _);
            return h8;
        }

        private static string ResolveSlotDiskPath(RvVehicleAttachment rv, int slot, out string surfaceKey)
        {
            surfaceKey = "";
            var rec = rv?.Record;
            if (rec == null) return "";

            if (slot == SlotBody)
            {
                if (string.IsNullOrEmpty(rec.Custom3DPaintFile)) return "";
                return Path.Combine(RvStatePersistence.GetCustom3DPaintDirectory(), rec.Custom3DPaintFile);
            }
            if (slot == SlotTurret)
            {
                if (string.IsNullOrEmpty(rec.Custom3DTurretPaintFile)) return "";
                return Path.Combine(RvStatePersistence.GetCustom3DPaintDirectory(), rec.Custom3DTurretPaintFile);
            }
            if (slot == SlotWall)
            {
                surfaceKey = RvInteriorSurfaces.NormalizeKey(rec.InteriorWallTex);
                return RvInteriorSurfaces.GetCustomSurfaceDiskPath(surfaceKey, isFloor: false);
            }
            if (slot == SlotFloor)
            {
                surfaceKey = RvInteriorSurfaces.NormalizeKey(rec.InteriorFloorTex);
                return RvInteriorSurfaces.GetCustomSurfaceDiskPath(surfaceKey, isFloor: true);
            }
            return "";
        }

        private static void CacheAppliedWireResult(RvVehicleAttachment rv, int slot, string hash8, byte[] wireBytes)
        {
            if (rv == null || string.IsNullOrEmpty(rv.RvUid)) return;
            string path = ResolveSlotDiskPath(rv, slot, out _);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            try
            {
                var fi = new FileInfo(path);
                string sig = $"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
                _wireCache[$"{rv.RvUid}|{slot}"] = new SlotWireCacheEntry
                {
                    SourceSig = sig,
                    Hash8 = hash8,
                    WireBytes = wireBytes,
                };
            }
            catch { }
        }

        private static void PrepareSlotWireData(RvVehicleAttachment rv, int slot, out string hash8, out byte[] wireBytes)
        {
            hash8 = "0";
            wireBytes = null;
            if (rv == null || rv.Record == null || string.IsNullOrEmpty(rv.RvUid)) return;

            string path = ResolveSlotDiskPath(rv, slot, out string surfaceKey);
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return;

            string cacheKey = $"{rv.RvUid}|{slot}";
            string sig;
            try
            {
                var fi = new FileInfo(path);
                sig = $"{path}|{fi.Length}|{fi.LastWriteTimeUtc.Ticks}";
            }
            catch
            {
                return;
            }

            if (_wireCache.TryGetValue(cacheKey, out var cached) &&
                cached != null &&
                string.Equals(cached.SourceSig, sig, StringComparison.Ordinal))
            {
                hash8 = cached.Hash8;
                wireBytes = cached.WireBytes;
                return;
            }

            byte[] raw;
            try
            {
                raw = File.ReadAllBytes(path);
            }
            catch
            {
                return;
            }

            if (raw == null || raw.Length < 16) return;

            byte[] wire = raw;
            if (slot == SlotBody || slot == SlotTurret)
            {
                // 保持 120KB 内原图逐字节无损直传（不破坏 PNG 字节一致，从而两端 Hash8 永远比特相同）；
                // 超过时压缩到 512px（再超则 384px），压缩后同样一次成型避免接力端二次压缩漂移。
                if (wire.Length > CompressTriggerBytes)
                {
                    wire = DownscaleImageBytes(wire, 512, asJpg: false, jpgQuality: 0) ?? wire;
                }
                if (wire.Length > SecondaryShrinkBytes)
                {
                    wire = DownscaleImageBytes(wire, 384, asJpg: false, jpgQuality: 0) ?? wire;
                }
                if (wire.Length > MaxWireBytesPaint)
                {
                    ZedRVPlugin.LogWarn($"[NetPaint] 痛车文件过大已跳过同步 slot={slot}, bytes={wire.Length}");
                    return;
                }
                hash8 = ComputeHash8(wire);
            }
            else
            {
                // 墙纸与地板为不透明纹理：超过 48KB 时内存重采样至 256px 并采用 JPG Q=82 高效封装
                if (wire.Length > 48 * 1024)
                {
                    wire = DownscaleImageBytes(wire, 256, asJpg: true, jpgQuality: 82) ?? wire;
                }
                if (wire.Length > MaxWireBytesSurface)
                {
                    wire = DownscaleImageBytes(wire, 192, asJpg: true, jpgQuality: 72) ?? wire;
                }
                if (wire.Length > MaxWireBytesSurface)
                {
                    ZedRVPlugin.LogWarn($"[NetPaint] 自定义装潢图片过大已跳过同步 slot={slot}, bytes={wire.Length}");
                    return;
                }
                hash8 = RvInteriorSurfaces.TryExtractNetHashFromKey(surfaceKey, out string existingNetHash)
                    ? existingNetHash
                    : ComputeHash8(wire);
            }

            wireBytes = wire;
            _wireCache[cacheKey] = new SlotWireCacheEntry
            {
                SourceSig = sig,
                Hash8 = hash8,
                WireBytes = wireBytes,
            };
        }

        private static byte[] DownscaleImageBytes(byte[] srcBytes, int maxSide, bool asJpg, int jpgQuality)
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

                int dw = sw;
                int dh = sh;
                if (sw > maxSide || sh > maxSide)
                {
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
                }
                else if (!asJpg)
                {
                    return null;
                }

                var ilSrc = src.GetPixels32();
                if (ilSrc == null || ilSrc.Length != sw * sh) return null;

                var dstPx = new Color32[dw * dh];
                if (dw == sw && dh == sh)
                {
                    for (int i = 0; i < dstPx.Length; i++)
                    {
                        Color32 c = ilSrc[i];
                        dstPx[i] = asJpg ? new Color32(c.r, c.g, c.b, 255) : c;
                    }
                }
                else
                {
                    for (int y = 0; y < dh; y++)
                    {
                        float fy = (y + 0.5f) / dh * sh - 0.5f;
                        int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, sh - 1);
                        int y1 = Mathf.Min(y0 + 1, sh - 1);
                        float ty = Mathf.Clamp01(fy - y0);
                        for (int x = 0; x < dw; x++)
                        {
                            float fx = (x + 0.5f) / dw * sw - 0.5f;
                            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, sw - 1);
                            int x1 = Mathf.Min(x0 + 1, sw - 1);
                            float tx = Mathf.Clamp01(fx - x0);

                            Color32 c00 = ilSrc[y0 * sw + x0];
                            Color32 c10 = ilSrc[y0 * sw + x1];
                            Color32 c01 = ilSrc[y1 * sw + x0];
                            Color32 c11 = ilSrc[y1 * sw + x1];

                            byte r = (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, tx), Mathf.Lerp(c01.r, c11.r, tx), ty));
                            byte g = (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, tx), Mathf.Lerp(c01.g, c11.g, tx), ty));
                            byte b = (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, tx), Mathf.Lerp(c01.b, c11.b, tx), ty));
                            byte a = asJpg
                                ? (byte)255
                                : (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.a, c10.a, tx), Mathf.Lerp(c01.a, c11.a, tx), ty));
                            dstPx[y * dw + x] = new Color32(r, g, b, a);
                        }
                    }
                }

                dst = new Texture2D(dw, dh, TextureFormat.RGBA32, false);
                dst.hideFlags = HideFlags.HideAndDontSave;
                dst.SetPixels32((Il2CppStructArray<Color32>)dstPx);
                dst.Apply(false, false);

                Il2CppStructArray<byte> ilOut = asJpg
                    ? ImageConversion.EncodeToJPG(dst, Mathf.Clamp(jpgQuality, 45, 95))
                    : ImageConversion.EncodeToPNG(dst);
                if (ilOut == null || ilOut.Length < 16)
                {
                    if (asJpg) ilOut = ImageConversion.EncodeToPNG(dst);
                    if (ilOut == null || ilOut.Length < 16) return null;
                }

                var managed = new byte[ilOut.Length];
                for (int i = 0; i < managed.Length; i++) managed[i] = ilOut[i];
                return managed;
            }
            catch
            {
                return null;
            }
            finally
            {
                if (src != null) UnityEngine.Object.Destroy(src);
                if (dst != null) UnityEngine.Object.Destroy(dst);
            }
        }
    }
}
