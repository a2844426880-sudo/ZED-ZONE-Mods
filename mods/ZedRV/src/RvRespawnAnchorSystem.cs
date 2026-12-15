using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using LiteNetLib;
using UnityEngine;

namespace ZedRV
{
    /// <summary>
    /// 房车 3D 床铺动态移动重生点系统（支持单人与联机 4 号专线同步）。
    /// 绕开原版 NetRespawnAnchors 静态 Chunk 网格校验限制，将玩家与 (RvUid, BedUid) 持久化绑定，
    /// 死亡复活与大地图锚点显示时实时追踪房车最新坐标与车门外安全落点。
    /// </summary>
    internal static class RvRespawnAnchorSystem
    {
        internal const string NET_PREFIX = "__ZEDRV_RESPAWN__:";
        internal const string RV_BED_RESPAWN_BUTTON_NAME = "ZedRV_BedRespawn";

        internal static bool BypassHostResolveHook;

        private static RvRespawnBinding _clientLocalBinding;
        private static bool _hasClientHintPos;
        private static Vector2 _clientHintPos;
        private static int _clientHintZ;
        private static float _lastClientReqAt = -10f;
        private static bool _clientBindingSynced;

        private static readonly Dictionary<int, string> _playerKeyByPlayerId = new Dictionary<int, string>(16);

        internal static void ResetSession()
        {
            _clientLocalBinding = null;
            _hasClientHintPos = false;
            _clientHintPos = Vector2.zero;
            _clientHintZ = 0;
            _lastClientReqAt = -10f;
            _clientBindingSynced = false;
            _playerKeyByPlayerId.Clear();
        }

        internal static void ResetClientState()
        {
            _clientLocalBinding = null;
            _hasClientHintPos = false;
            _clientHintPos = Vector2.zero;
            _clientHintZ = 0;
            _lastClientReqAt = -10f;
            _clientBindingSynced = false;
            _playerKeyByPlayerId.Clear();
        }

        private static string B64(string s) => Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? ""));

        private static string UnB64(string b64)
        {
            if (string.IsNullOrEmpty(b64)) return "";
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); } catch { return ""; }
        }

        internal static string GetLocalBindingKey()
        {
            try
            {
                if (!ZedZone.Net.NetworkManager.isOnline)
                    return "local";
                string k = RvSecuritySystem.GetLocalPrimaryKey();
                if (!string.IsNullOrEmpty(k)) return k;
                int pid = ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0;
                return "pid:" + pid;
            }
            catch
            {
                return "local";
            }
        }

        private static string ResolveHostBindingKeyForPlayerId(int playerId)
        {
            try
            {
                if (!ZedZone.Net.NetworkManager.isOnline)
                    return "local";

                var nm = ZedZone.Net.NetworkManager.instance;
                if (nm == null) return "local";
                if (playerId == nm.localPlayerId)
                    return GetLocalBindingKey();

                if (_playerKeyByPlayerId.TryGetValue(playerId, out string cached) && !string.IsNullOrEmpty(cached))
                    return cached;

                ulong sid = nm.HostGetBestSteamId(playerId);
                if (sid != 0) return "steam:" + sid;

                ulong oid = nm.GetOwnerIdOfPlayer(playerId);
                if (oid != 0) return "owner:" + oid;

                var peer = nm.GetPeerByPlayerId(playerId);
                if (peer != null)
                {
                    ulong repSid = nm.GetPeerReportedSteamId(peer);
                    if (repSid != 0) return "steam:" + repSid;
                    if (nm.TryGetPeerCharacter(peer, out string charId, out _) && !string.IsNullOrEmpty(charId))
                        return "char:" + charId.Trim();
                    string disp = (nm.GetPeerDisplayName(peer) ?? "").Trim();
                    if (!string.IsNullOrEmpty(disp)) return "name:" + disp;
                }
            }
            catch { }
            return "pid:" + playerId;
        }

        private static RvRespawnBinding GetBindingForKeyOnAuthority(string playerKey)
        {
            if (string.IsNullOrEmpty(playerKey)) return null;
            RvStatePersistence.EnsureLoadedForCurrentWorld();
            var dict = RvStatePersistence.CurrentStore?.RespawnBindings;
            if (dict == null) return null;
            if (dict.TryGetValue(playerKey, out var b) && b != null)
                return b;
            return null;
        }

        internal static bool IsBedBoundForLocal(string rvUid, string bedUid)
        {
            if (string.IsNullOrEmpty(rvUid) || string.IsNullOrEmpty(bedUid)) return false;

            RvRespawnBinding b;
            if (ZedRvDirectNet.IsClientOnly())
                b = _clientLocalBinding;
            else
                b = GetBindingForKeyOnAuthority(GetLocalBindingKey());

            return b != null &&
                   string.Equals(b.RvUid, rvUid, StringComparison.Ordinal) &&
                   string.Equals(b.BedUid, bedUid, StringComparison.Ordinal);
        }

        internal static void ToggleLocalBedRespawn(RvVehicleAttachment rv, string bedUid)
        {
            if (rv == null || string.IsNullOrEmpty(rv.RvUid) || string.IsNullOrEmpty(bedUid)) return;
            if (!RvSecuritySystem.CanLocalPlayerAccess(rv, out string deny))
            {
                RvManager.ShowToast(deny, true);
                return;
            }

            string key = GetLocalBindingKey();
            bool alreadyThis = IsBedBoundForLocal(rv.RvUid, bedUid);
            bool isClientOnly = ZedRvDirectNet.IsClientOnly();

            if (alreadyThis)
            {
                if (isClientOnly)
                {
                    _clientLocalBinding = null;
                    _hasClientHintPos = false;
                    ZedRvDirectNet.SendText($"{NET_PREFIX}CLR|{key}");
                }
                else
                {
                    RvStatePersistence.EnsureLoadedForCurrentWorld();
                    var dict = RvStatePersistence.CurrentStore?.RespawnBindings;
                    if (dict != null && dict.Remove(key))
                        RvStatePersistence.SaveCurrentWorld();
                }

                RvManager.ShowToast(RvL10n.L(
                    "已取消此房车床铺的重生点绑定。",
                    "已取消此房車床鋪的重生點綁定。",
                    "Cleared RV bed respawn binding."), false);
                return;
            }

            RvStatePersistence.GetCurrentIslandContext(out string mapId, out int islandIdx, out _);
            var binding = new RvRespawnBinding
            {
                RvUid = rv.RvUid,
                BedUid = bedUid,
                MapId = mapId ?? "",
                IslandIndex = islandIdx,
            };

            if (isClientOnly)
            {
                _clientLocalBinding = binding;
                _hasClientHintPos = rv.Vehicle != null;
                if (rv.Vehicle != null)
                {
                    _clientHintPos = GetSafeOutsidePos(rv);
                    _clientHintZ = rv.Vehicle.vehicleData != null ? (int)rv.Vehicle.vehicleData.zLevel : 0;
                }
                ZedRvDirectNet.SendText($"{NET_PREFIX}SET|{key}|{rv.RvUid}|{bedUid}|{B64(mapId)}|{islandIdx}");
            }
            else
            {
                RvStatePersistence.EnsureLoadedForCurrentWorld();
                var store = RvStatePersistence.CurrentStore;
                if (store != null)
                {
                    store.RespawnBindings ??= new Dictionary<string, RvRespawnBinding>();
                    store.RespawnBindings[key] = binding;
                    RvStatePersistence.SaveCurrentWorld();
                }
            }

            try
            {
                if (ZedZone.Net.NetworkManager.isOnline)
                    ZedZone.Net.NetRespawnAnchors.RequestClear();
            }
            catch { }

            RvManager.ShowToast(RvL10n.L(
                "已将此房车床铺设为动态重生点（房车开到哪就能在哪复活）！",
                "已將此房車床鋪設為動態重生點（房車開到哪就能在哪復活）！",
                "RV bed set as dynamic respawn point (follows your RV everywhere)!"), true);
        }

        private static Vector2 GetSafeOutsidePos(RvVehicleAttachment rv)
        {
            if (rv == null) return Vector2.zero;
            if (rv.CabinCtrl != null)
            {
                var meta = rv.CabinCtrl.GetMeta();
                if (meta != null)
                    return rv.CabinCtrl.CabinBpToWorld2D(meta.DoorOutsideBp + new Vector3(-0.55f, 0f, 0f), 0);
            }
            return rv.Vehicle != null ? (Vector2)rv.Vehicle.transform.position + new Vector2(2.2f, -1.2f) : Vector2.zero;
        }

        private static bool HasBedInRecord(RvPersistentRecord rec, string bedUid)
        {
            if (rec?.Cabin3DFurniture == null || string.IsNullOrEmpty(bedUid)) return false;
            for (int i = 0; i < rec.Cabin3DFurniture.Count; i++)
            {
                var f = rec.Cabin3DFurniture[i];
                if (f != null && string.Equals(f.Uid, bedUid, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool TryGetLatestChunkVehiclePos(string rvUid, Vector2 hintPos, out Vector2 pos, out int zLevel)
        {
            pos = Vector2.zero;
            zLevel = 0;
            try
            {
                var mc = MapController.instance;
                if (mc == null || mc.chunkDataCache == null) return false;
                Vector2Int center = mc.GetChunkCoordinateByPosition(hintPos);
                for (int dx = -1; dx <= 1; dx++)
                {
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        var coord = new Vector2Int(center.x + dx, center.y + dy);
                        if (!mc.chunkDataCache.TryGetValue(coord, out ChunkData cd) || cd?.vehicleDataList == null)
                            continue;
                        for (int i = 0; i < cd.vehicleDataList.Count; i++)
                        {
                            var vd = cd.vehicleDataList[i];
                            if (vd?.inventoryData == null) continue;
                            if (RvStatePersistence.TryParseInventoryId(vd.inventoryData.inventoryId, out string uid, out _) &&
                                string.Equals(uid, rvUid, StringComparison.Ordinal))
                            {
                                pos = new Vector2(vd.coordinateX, vd.coordinateY);
                                zLevel = vd.zLevel;
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        internal static bool TryResolveRespawnPosForKey(
            string playerKey,
            out Vector2 spawnPos,
            out int zLevel,
            out bool bindingWasInvalidated,
            bool commitCleanup = true)
        {
            spawnPos = Vector2.zero;
            zLevel = 0;
            bindingWasInvalidated = false;

            var b = GetBindingForKeyOnAuthority(playerKey);
            if (b == null || string.IsNullOrEmpty(b.RvUid) || string.IsNullOrEmpty(b.BedUid))
                return false;

            RvStatePersistence.GetCurrentIslandContext(out string curMapId, out int curIslandIdx, out bool curOnSecond);
            if (b.IslandIndex != curIslandIdx)
                return false;
            if (!string.IsNullOrEmpty(b.MapId) && !string.IsNullOrEmpty(curMapId) &&
                !string.Equals(b.MapId, curMapId, StringComparison.Ordinal))
                return false;

            // 1. 优先查当前在场的活体房车
            var liveRv = RvManager.FindLiveRvByUid(b.RvUid);
            if (liveRv != null && liveRv.Vehicle != null)
            {
                bool intact = liveRv.Vehicle.vehicleBodyWorkHP > 0f;
                bool hasBed = HasBedInRecord(liveRv.Record, b.BedUid);
                if (intact && hasBed)
                {
                    spawnPos = GetSafeOutsidePos(liveRv);
                    zLevel = liveRv.Vehicle.vehicleData != null ? (int)liveRv.Vehicle.vehicleData.zLevel : (int)liveRv.Vehicle.ZLevel;
                    return true;
                }

                if (commitCleanup)
                    RemoveBindingForKeyAuthority(playerKey);
                bindingWasInvalidated = true;
                return false;
            }

            // 2. 房车所在区块未在内存实例化时，从持久记录与已缓存区块回退解析坐标
            RvStatePersistence.EnsureLoadedForCurrentWorld();
            var records = RvStatePersistence.CurrentStore?.Records;
            RvPersistentRecord rec = null;
            if (records != null) records.TryGetValue(b.RvUid, out rec);

            if (rec != null &&
                (rec.LastHullPct < 0f || rec.LastHullPct > 0.001f) &&
                RvStatePersistence.IsRecordOnCurrentIsland(rec, curMapId, curIslandIdx, curOnSecond) &&
                HasBedInRecord(rec, b.BedUid))
            {
                if (rec.HasLastWorldPos && TryGetLatestChunkVehiclePos(b.RvUid, new Vector2(rec.LastWorldX, rec.LastWorldY), out Vector2 vdPos, out int vdZ))
                {
                    spawnPos = vdPos + new Vector2(2.2f, -1.2f);
                    zLevel = vdZ;
                    return true;
                }
                if (rec.HasLastWorldPos)
                {
                    spawnPos = new Vector2(rec.LastWorldX + 2.2f, rec.LastWorldY - 1.2f);
                    zLevel = rec.LastZLevel;
                    return true;
                }
            }

            if (commitCleanup)
                RemoveBindingForKeyAuthority(playerKey);
            bindingWasInvalidated = true;
            return false;
        }

        internal static bool TryResolveRespawnPosForPlayerId(
            int playerId,
            out Vector2 spawnPos,
            out int zLevel,
            out bool bindingWasInvalidated)
        {
            string key = ResolveHostBindingKeyForPlayerId(playerId);
            return TryResolveRespawnPosForKey(key, out spawnPos, out zLevel, out bindingWasInvalidated, commitCleanup: true);
        }

        internal static bool TryResolveLocalAnchorForMap(out Vector2 pos, out int zLevel, bool requireCurrentIsland)
        {
            pos = Vector2.zero;
            zLevel = 0;

            if (ZedRvDirectNet.IsClientOnly())
            {
                var b = _clientLocalBinding;
                if (b == null || string.IsNullOrEmpty(b.RvUid) || string.IsNullOrEmpty(b.BedUid))
                    return false;

                RvStatePersistence.GetCurrentIslandContext(out string curMapId, out int curIslandIdx, out _);
                if (requireCurrentIsland)
                {
                    if (b.IslandIndex != curIslandIdx) return false;
                    if (!string.IsNullOrEmpty(b.MapId) && !string.IsNullOrEmpty(curMapId) &&
                        !string.Equals(b.MapId, curMapId, StringComparison.Ordinal))
                        return false;
                }

                var liveRv = RvManager.FindLiveRvByUid(b.RvUid);
                if (liveRv != null && liveRv.Vehicle != null)
                {
                    if (liveRv.Vehicle.vehicleBodyWorkHP <= 0f || !HasBedInRecord(liveRv.Record, b.BedUid))
                        return false;
                    pos = GetSafeOutsidePos(liveRv);
                    zLevel = liveRv.Vehicle.vehicleData != null ? (int)liveRv.Vehicle.vehicleData.zLevel : 0;
                    _hasClientHintPos = true;
                    _clientHintPos = pos;
                    _clientHintZ = zLevel;
                    return true;
                }

                if (_hasClientHintPos)
                {
                    pos = _clientHintPos;
                    zLevel = _clientHintZ;
                    return true;
                }
                return false;
            }

            return TryResolveRespawnPosForKey(GetLocalBindingKey(), out pos, out zLevel, out _, commitCleanup: false);
        }

        private static void RemoveBindingForKeyAuthority(string playerKey)
        {
            if (string.IsNullOrEmpty(playerKey)) return;
            RvStatePersistence.EnsureLoadedForCurrentWorld();
            var dict = RvStatePersistence.CurrentStore?.RespawnBindings;
            if (dict != null && dict.Remove(playerKey))
            {
                RvStatePersistence.SaveCurrentWorld();
            }
        }

        internal static void OnFurnitureRemoved(string rvUid, string bedUid)
        {
            if (string.IsNullOrEmpty(rvUid) || string.IsNullOrEmpty(bedUid)) return;

            if (_clientLocalBinding != null &&
                string.Equals(_clientLocalBinding.RvUid, rvUid, StringComparison.Ordinal) &&
                string.Equals(_clientLocalBinding.BedUid, bedUid, StringComparison.Ordinal))
            {
                _clientLocalBinding = null;
                _hasClientHintPos = false;
            }

            if (ZedRvDirectNet.IsClientOnly()) return;

            RvStatePersistence.EnsureLoadedForCurrentWorld();
            var dict = RvStatePersistence.CurrentStore?.RespawnBindings;
            if (dict == null || dict.Count == 0) return;

            List<string> toRemove = null;
            foreach (var kv in dict)
            {
                var b = kv.Value;
                if (b != null &&
                    string.Equals(b.RvUid, rvUid, StringComparison.Ordinal) &&
                    string.Equals(b.BedUid, bedUid, StringComparison.Ordinal))
                {
                    toRemove ??= new List<string>(2);
                    toRemove.Add(kv.Key);
                }
            }
            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    string k = toRemove[i];
                    dict.Remove(k);
                    HostNotifyPeersForKeyCleared(k);
                }
                RvStatePersistence.SaveCurrentWorld();
            }
        }

        internal static void OnVanillaAnchorSet(int playerId)
        {
            if (ZedRvDirectNet.IsClientOnly()) return;
            string key = ResolveHostBindingKeyForPlayerId(playerId);
            if (string.IsNullOrEmpty(key)) return;

            RvStatePersistence.EnsureLoadedForCurrentWorld();
            var dict = RvStatePersistence.CurrentStore?.RespawnBindings;
            if (dict != null && dict.Remove(key))
            {
                RvStatePersistence.SaveCurrentWorld();
                try
                {
                    var nm = ZedZone.Net.NetworkManager.instance;
                    if (nm != null && playerId != nm.localPlayerId)
                    {
                        var peer = nm.GetPeerByPlayerId(playerId);
                        if (peer != null)
                            ZedRvDirectNet.SendTextToPeer($"{NET_PREFIX}STATE|0||||0|0|0|0", peer);
                    }
                }
                catch { }
            }
        }

        private static void HostNotifyPeersForKeyCleared(string clearedKey)
        {
            if (!ZedRvDirectNet.IsHost() || string.IsNullOrEmpty(clearedKey)) return;
            try
            {
                var nm = ZedZone.Net.NetworkManager.instance;
                if (nm == null) return;
                foreach (var kv in _playerKeyByPlayerId)
                {
                    if (string.Equals(kv.Value, clearedKey, StringComparison.Ordinal))
                    {
                        var peer = nm.GetPeerByPlayerId(kv.Key);
                        if (peer != null)
                            ZedRvDirectNet.SendTextToPeer($"{NET_PREFIX}STATE|0||||0|0|0|0", peer);
                    }
                }
            }
            catch { }
        }

        internal static void TickClientSyncIfNeeded()
        {
            if (!ZedRvDirectNet.IsClientOnly() || !ZedRvDirectNet.IsWorldMessagesReady()) return;
            if (_clientBindingSynced) return;
            float now = Time.unscaledTime;
            if (now - _lastClientReqAt < 3.0f) return;
            _lastClientReqAt = now;
            ZedRvDirectNet.SendText($"{NET_PREFIX}REQ|{GetLocalBindingKey()}");
        }

        internal static void HostSendBindingToPeer(NetPeer peer)
        {
            if (!ZedRvDirectNet.IsHost() || peer == null) return;
            try
            {
                var nm = ZedZone.Net.NetworkManager.instance;
                if (nm == null) return;
                int pid = nm.GetPeerPlayerId(peer);
                if (pid < 0) return;

                string key = ResolveHostBindingKeyForPlayerId(pid);
                var b = GetBindingForKeyOnAuthority(key);
                if (b == null || string.IsNullOrEmpty(b.RvUid) || string.IsNullOrEmpty(b.BedUid))
                {
                    ZedRvDirectNet.SendTextToPeer($"{NET_PREFIX}STATE|0||||0|0|0|0", peer);
                    return;
                }

                bool validPos = TryResolveRespawnPosForKey(key, out Vector2 hintPos, out int hintZ, out bool invalidated, commitCleanup: false);
                if (invalidated)
                {
                    ZedRvDirectNet.SendTextToPeer($"{NET_PREFIX}STATE|0||||0|0|0|0", peer);
                    return;
                }

                string msg = string.Format(CultureInfo.InvariantCulture,
                    "{0}STATE|1|{1}|{2}|{3}|{4}|{5}|{6:F2}|{7:F2}|{8}",
                    NET_PREFIX, b.RvUid, b.BedUid, B64(b.MapId), b.IslandIndex,
                    validPos ? 1 : 0, hintPos.x, hintPos.y, hintZ);
                ZedRvDirectNet.SendTextToPeer(msg, peer);
            }
            catch { }
        }

        internal static void HandleNetMessage(string rawText, bool isOnHost, int senderPid, NetPeer peer)
        {
            try
            {
                if (string.IsNullOrEmpty(rawText) || !rawText.StartsWith(NET_PREFIX, StringComparison.Ordinal)) return;
                string[] parts = rawText.Substring(NET_PREFIX.Length).Split('|');
                if (parts.Length < 1) return;

                string cmd = parts[0];
                if (isOnHost)
                {
                    if (parts.Length < 2) return;
                    string pKey = parts[1];
                    if (string.IsNullOrEmpty(pKey)) pKey = ResolveHostBindingKeyForPlayerId(senderPid);
                    if (senderPid >= 0 && !string.IsNullOrEmpty(pKey))
                        _playerKeyByPlayerId[senderPid] = pKey;

                    if (cmd == "REQ")
                    {
                        if (peer != null) HostSendBindingToPeer(peer);
                        return;
                    }
                    if (cmd == "CLR")
                    {
                        RemoveBindingForKeyAuthority(pKey);
                        return;
                    }
                    if (cmd == "SET" && parts.Length >= 6)
                    {
                        string rvUid = parts[2];
                        string bedUid = parts[3];
                        string mapId = UnB64(parts[4]);
                        int.TryParse(parts[5], out int islandIdx);
                        if (!string.IsNullOrEmpty(rvUid) && !string.IsNullOrEmpty(bedUid))
                        {
                            RvStatePersistence.EnsureLoadedForCurrentWorld();
                            var store = RvStatePersistence.CurrentStore;
                            if (store != null)
                            {
                                store.RespawnBindings ??= new Dictionary<string, RvRespawnBinding>();
                                store.RespawnBindings[pKey] = new RvRespawnBinding
                                {
                                    RvUid = rvUid,
                                    BedUid = bedUid,
                                    MapId = mapId ?? "",
                                    IslandIndex = islandIdx,
                                };
                                RvStatePersistence.SaveCurrentWorld();
                            }
                        }
                        return;
                    }
                    return;
                }

                // 客机接收来自房主的个人绑定同步包
                if (cmd == "STATE" && parts.Length >= 6)
                {
                    _clientBindingSynced = true;
                    bool has = parts[1] == "1";
                    if (!has)
                    {
                        _clientLocalBinding = null;
                        _hasClientHintPos = false;
                        return;
                    }
                    string rvUid = parts[2];
                    string bedUid = parts[3];
                    string mapId = UnB64(parts[4]);
                    int.TryParse(parts[5], out int islandIdx);
                    _clientLocalBinding = new RvRespawnBinding
                    {
                        RvUid = rvUid,
                        BedUid = bedUid,
                        MapId = mapId ?? "",
                        IslandIndex = islandIdx,
                    };
                    if (parts.Length >= 10 && parts[6] == "1")
                    {
                        float.TryParse(parts[7], NumberStyles.Float, CultureInfo.InvariantCulture, out float hx);
                        float.TryParse(parts[8], NumberStyles.Float, CultureInfo.InvariantCulture, out float hy);
                        int.TryParse(parts[9], out int hz);
                        _hasClientHintPos = true;
                        _clientHintPos = new Vector2(hx, hy);
                        _clientHintZ = hz;
                    }
                }
            }
            catch { }
        }
    }
}
