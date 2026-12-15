using System;
using System.Collections.Generic;
using System.IO;
using LiteNetLib;
using UnityEngine;
using ZedZone.Net;

namespace ZedArsenal
{
    /// <summary>
    /// 《废土军械与战术全面大修》零前置 4 号独立二进制联机状态与事件同步中心（MSG_ID = 57606）。
    /// 涵盖重武特效投射物/喷流/过载爆破/下挂战术动作以及远端枪械覆层、枪灯激光、折叠托、面罩与夜视仪音效同步。
    /// 全部远端生成仅负责 2D 视觉与 3D 音频显形，严禁二次触发伤害或 Buff（伤害由原版 NetCombatSync 权威结算）。
    /// </summary>
    internal static class ArsenalNetSync
    {
        private const byte OP_PLX9_ORB = 1;          // 27B: [op(1)][pid(4)][z(1)][x(4)][y(4)][dx(4)][dy(4)][ratio(4)][purple(1)]
        private const byte OP_RPG7_ROCKET = 2;       // 22B: [op(1)][pid(4)][z(1)][x(4)][y(4)][dx(4)][dy(4)]
        private const byte OP_SPRAY_BURST = 3;       // 23B: [op(1)][pid(4)][z(1)][kind(1)][x(4)][y(4)][dx(4)][dy(4)]
        private const byte OP_OVERLOAD_BLOWUP = 4;   // 14B: [op(1)][pid(4)][z(1)][x(4)][y(4)]
        private const byte OP_UB_ACTION = 5;         // 27B: [op(1)][pid(4)][z(1)][kind(1)][x(4)][y(4)][vx(4)][vy(4)][extra(4)]
        private const byte OP_PLAYER_STATE = 6;      // 21B: [op(1)][pid(4)][z(1)][wid(4)][ubId(4)][flags(1)][chargePct(1)][heatPct(1)][spinVel(4)]
        private const byte OP_GAUSS_IMPACT = 7;      // 23B: [op(1)][pid(4)][z(1)][over(1)][sx(4)][sy(4)][ex(4)][ey(4)]
        private const byte OP_STATE_SYNC_REQ = 8;    // 5B:  [op(1)][pid(4)]

        internal const byte SPRAY_KIND_FLAMER = 1;
        internal const byte SPRAY_KIND_ACID = 2;

        internal const byte UB_ACTION_M203 = 1;
        internal const byte UB_ACTION_MASTERKEY = 2;
        internal const byte UB_ACTION_BAYONET = 3;

        private const byte FLAG_LIGHT_ON = 1 << 0;
        private const byte FLAG_STOCK_FOLDED = 1 << 1;
        private const byte FLAG_UNSAFE_MODE = 1 << 2;
        private const byte FLAG_VISOR_DOWN = 1 << 3;
        private const byte FLAG_NVG_ACTIVE = 1 << 4;
        private const byte FLAG_IS_CHARGING = 1 << 5;
        private const byte FLAG_IN_CRIT_WINDOW = 1 << 6;
        private const byte FLAG_HAS_RPG_LOADED = 1 << 7;

        internal sealed class RemoteTacticalState
        {
            public int PlayerId;
            public sbyte ZLevel;
            public int WeaponId;
            public int UbPartId;
            public byte Flags;
            public byte ChargePct;
            public byte HeatPct;
            public float SpinVel;
            public float RemoteSpinPhase;
            public float LastUpdatedAt;
            public bool HasBaselineFlags;
            public float LastChargeHighAt = -10f;

            public bool LightOn => (Flags & FLAG_LIGHT_ON) != 0;
            public bool StockFolded => (Flags & FLAG_STOCK_FOLDED) != 0;
            public bool UnsafeMode => (Flags & FLAG_UNSAFE_MODE) != 0;
            public bool VisorDown => (Flags & FLAG_VISOR_DOWN) != 0;
            public bool NvgActive => (Flags & FLAG_NVG_ACTIVE) != 0;
            public bool IsCharging => (Flags & FLAG_IS_CHARGING) != 0;
            public bool InCritWindow => (Flags & FLAG_IN_CRIT_WINDOW) != 0;
            public bool HasRpgLoaded => (Flags & FLAG_HAS_RPG_LOADED) != 0;
        }

        private static readonly Dictionary<int, RemoteTacticalState> _remoteStates =
            new Dictionary<int, RemoteTacticalState>(16);
        private static readonly List<int> _pruneScratch = new List<int>(8);

        private static bool _wasOnline;
        private static bool _syncReqSentForSession;
        private static bool _localStateDirty;
        private static float _lastStateSendAt = -10f;
        private static float _lastSprayBroadcastAt = -10f;
        private static float _lastPruneAt = -10f;

        private static sbyte _lastSentZLevel;
        private static int _lastSentWeaponId = int.MinValue;
        private static int _lastSentUbPartId = int.MinValue;
        private static byte _lastSentFlags;
        private static byte _lastSentChargePct;
        private static byte _lastSentHeatPct;
        private static float _lastSentSpinVel = -1f;
        private static bool _hasSentSnapshot;

        internal static bool IsMultiplayerReadyForSend()
        {
            if (!ArsenalDirectNet.IsOnline() || !ArsenalDirectNet.IsWorldMessagesReady()) return false;
            if (ArsenalDirectNet.IsHost() && !ArsenalDirectNet.HasConnectedClients()) return false;
            return true;
        }

        internal static void MarkLocalStateDirty()
        {
            _localStateDirty = true;
        }

        internal static void ResetSession()
        {
            _wasOnline = false;
            _syncReqSentForSession = false;
            _localStateDirty = false;
            _hasSentSnapshot = false;
            _lastSentWeaponId = int.MinValue;
            _lastSentUbPartId = int.MinValue;
            _lastSentFlags = 0;
            _lastSentChargePct = 0;
            _lastSentHeatPct = 0;
            _lastSentSpinVel = -1f;
            _lastStateSendAt = -10f;
            _lastSprayBroadcastAt = -10f;
            _lastPruneAt = -10f;
            _remoteStates.Clear();
        }

        internal static bool HasRemoteStateFor(HumanCharacterController hc)
        {
            if (hc == null || hc.isPlayer || !ArsenalDirectNet.IsOnline()) return false;
            try
            {
                var nps = NetPlayerSync.instance;
                if (nps != null && nps.TryGetPlayerIdOf(hc, out int pid))
                {
                    return _remoteStates.ContainsKey(pid);
                }
            }
            catch { }
            return false;
        }

        internal static bool TryGetRemoteChargeHint(BasicCharacterController shooter, out bool isOvercharged, out float chargeRatio)
        {
            isOvercharged = false;
            chargeRatio = 0.75f;
            if (shooter == null || !ArsenalDirectNet.IsOnline()) return false;
            try
            {
                var nps = NetPlayerSync.instance;
                if (nps != null && nps.TryGetPlayerIdOf(shooter, out int pid) &&
                    _remoteStates.TryGetValue(pid, out var st) && st != null)
                {
                    float now = Time.unscaledTime;
                    if (st.IsCharging || (now - st.LastChargeHighAt) <= 0.45f)
                    {
                        chargeRatio = Mathf.Clamp01(st.ChargePct / 100f);
                        isOvercharged = st.UnsafeMode && (st.InCritWindow || st.ChargePct >= 78);
                        return true;
                    }
                    isOvercharged = st.UnsafeMode && st.ChargePct >= 78;
                    chargeRatio = Mathf.Max(0.75f, st.ChargePct / 100f);
                    return st.UnsafeMode;
                }
            }
            catch { }
            return false;
        }

        // ======================================================================
        // 1. 主动事件广播（本地执行完成后向远端显形通道推帧）
        // ======================================================================

        internal static void BroadcastPlx9Orb(Vector2 pos, Vector2 dir, float chargeRatio, bool isPurple, sbyte zLevel)
        {
            if (!IsMultiplayerReadyForSend()) return;
            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                using (var ms = new MemoryStream(28))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_PLX9_ORB);
                    bw.Write(pid);
                    bw.Write(zLevel);
                    bw.Write(pos.x);
                    bw.Write(pos.y);
                    bw.Write(dir.x);
                    bw.Write(dir.y);
                    bw.Write(chargeRatio);
                    bw.Write(isPurple ? (byte)1 : (byte)0);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        internal static void BroadcastRpg7Rocket(Vector2 pos, Vector2 dir, sbyte zLevel)
        {
            if (!IsMultiplayerReadyForSend()) return;
            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                using (var ms = new MemoryStream(24))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_RPG7_ROCKET);
                    bw.Write(pid);
                    bw.Write(zLevel);
                    bw.Write(pos.x);
                    bw.Write(pos.y);
                    bw.Write(dir.x);
                    bw.Write(dir.y);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        internal static void BroadcastSprayBurst(byte sprayKind, Vector2 pos, Vector2 dir, sbyte zLevel)
        {
            if (!IsMultiplayerReadyForSend()) return;
            float now = Time.unscaledTime;
            if (now - _lastSprayBroadcastAt < 0.08f) return;
            _lastSprayBroadcastAt = now;

            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                using (var ms = new MemoryStream(24))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_SPRAY_BURST);
                    bw.Write(pid);
                    bw.Write(zLevel);
                    bw.Write(sprayKind);
                    bw.Write(pos.x);
                    bw.Write(pos.y);
                    bw.Write(dir.x);
                    bw.Write(dir.y);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        internal static void BroadcastOverloadBlowup(Vector2 boomPos)
        {
            if (!IsMultiplayerReadyForSend()) return;
            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                sbyte zLvl = SafeLocalZLevel();
                using (var ms = new MemoryStream(16))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_OVERLOAD_BLOWUP);
                    bw.Write(pid);
                    bw.Write(zLvl);
                    bw.Write(boomPos.x);
                    bw.Write(boomPos.y);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        internal static void BroadcastUnderbarrelAction(byte actionKind, Vector2 pos, Vector2 vec, float extra = 0f)
        {
            if (!IsMultiplayerReadyForSend()) return;
            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                sbyte zLvl = SafeLocalZLevel();
                using (var ms = new MemoryStream(28))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_UB_ACTION);
                    bw.Write(pid);
                    bw.Write(zLvl);
                    bw.Write(actionKind);
                    bw.Write(pos.x);
                    bw.Write(pos.y);
                    bw.Write(vec.x);
                    bw.Write(vec.y);
                    bw.Write(extra);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        internal static void BroadcastGaussImpact(bool isOvercharged, Vector2 startPos, Vector2 endPos, sbyte zLevel)
        {
            if (!IsMultiplayerReadyForSend()) return;
            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                using (var ms = new MemoryStream(24))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_GAUSS_IMPACT);
                    bw.Write(pid);
                    bw.Write(zLevel);
                    bw.Write(isOvercharged ? (byte)1 : (byte)0);
                    bw.Write(startPos.x);
                    bw.Write(startPos.y);
                    bw.Write(endPos.x);
                    bw.Write(endPos.y);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        private static void SendStateSyncRequest()
        {
            if (!ArsenalDirectNet.IsClientOnly() || !ArsenalDirectNet.IsWorldMessagesReady()) return;
            try
            {
                int pid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                using (var ms = new MemoryStream(8))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_STATE_SYNC_REQ);
                    bw.Write(pid);
                    byte[] buf = ms.ToArray();
                    ArsenalDirectNet.SendBinary(buf, buf.Length);
                }
            }
            catch { }
        }

        // ======================================================================
        // 2. 入站分发、房主中继与新客户端入局全态补偿
        // ======================================================================

        internal static void OnBinaryPacket(int senderPid, NetPeer senderPeer, byte[] data, int len)
        {
            if (data == null || len < 5) return;
            try
            {
                byte op = data[0];
                int originPid = BitConverter.ToInt32(data, 1);

                // 房主权威校验发送者 ID 并中继给其他已入座客户端（排除原发客户端，避免回声）
                if (ArsenalDirectNet.IsHost() && senderPeer != null)
                {
                    originPid = senderPid;
                    if (op == OP_STATE_SYNC_REQ)
                    {
                        HandleHostStateSyncRequest(senderPid, senderPeer);
                        return;
                    }

                    var relayBuf = new byte[len];
                    Buffer.BlockCopy(data, 0, relayBuf, 0, len);
                    relayBuf[1] = (byte)(senderPid & 0xFF);
                    relayBuf[2] = (byte)((senderPid >> 8) & 0xFF);
                    relayBuf[3] = (byte)((senderPid >> 16) & 0xFF);
                    relayBuf[4] = (byte)((senderPid >> 24) & 0xFF);
                    ArsenalDirectNet.SendBinary(relayBuf, len, except: senderPeer);
                }
                else if (op == OP_STATE_SYNC_REQ)
                {
                    return;
                }

                // 原发起端丢弃回环包
                int localPid = ArsenalDirectNet.GetLocalPlayerIdSafe();
                if (originPid == localPid && ArsenalDirectNet.IsOnline()) return;

                switch (op)
                {
                    case OP_PLX9_ORB:
                        HandleRemotePlx9Orb(data, len);
                        break;
                    case OP_RPG7_ROCKET:
                        HandleRemoteRpg7Rocket(data, len);
                        break;
                    case OP_SPRAY_BURST:
                        HandleRemoteSprayBurst(originPid, data, len);
                        break;
                    case OP_OVERLOAD_BLOWUP:
                        HandleRemoteOverloadBlowup(data, len);
                        break;
                    case OP_UB_ACTION:
                        HandleRemoteUbAction(data, len);
                        break;
                    case OP_PLAYER_STATE:
                        HandleRemotePlayerState(originPid, data, len);
                        break;
                    case OP_GAUSS_IMPACT:
                        HandleRemoteGaussImpact(data, len);
                        break;
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] NetSync 处理二进制封包异常: " + ex.Message);
            }
        }

        private static void HandleHostStateSyncRequest(int requesterPid, NetPeer requesterPeer)
        {
            if (requesterPeer == null || !ArsenalDirectNet.IsPeerConnectedSeated(requesterPeer)) return;

            // 1) 向新加入客户端推送房主当前自身状态
            if (TrySampleLocalState(out sbyte zLvl, out int wid, out int ubId, out byte flags, out byte chPct, out byte hPct, out float sVel))
            {
                byte[] hostState = BuildPlayerStatePacket(ArsenalDirectNet.GetLocalPlayerIdSafe(), zLvl, wid, ubId, flags, chPct, hPct, sVel);
                if (hostState != null)
                {
                    ArsenalDirectNet.SendBinaryToPeer(requesterPeer, hostState, hostState.Length);
                }
            }

            // 2) 向新加入客户端逐条推送其他在线玩家的缓存状态
            foreach (var kv in _remoteStates)
            {
                var st = kv.Value;
                if (st == null || st.PlayerId == requesterPid) continue;
                byte[] pkt = BuildPlayerStatePacket(st.PlayerId, st.ZLevel, st.WeaponId, st.UbPartId, st.Flags, st.ChargePct, st.HeatPct, st.SpinVel);
                if (pkt != null)
                {
                    ArsenalDirectNet.SendBinaryToPeer(requesterPeer, pkt, pkt.Length);
                }
            }
        }

        private static bool IsNearLocalZLevel(sbyte remoteZ)
        {
            sbyte localZ = SafeLocalZLevel();
            return Mathf.Abs(remoteZ - localZ) <= 1;
        }

        private static sbyte SafeLocalZLevel()
        {
            try { return NetZLayers.LocalZLevel(); }
            catch { return 0; }
        }

        private static void HandleRemotePlx9Orb(byte[] data, int len)
        {
            if (len < 27) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            if (!IsNearLocalZLevel(zLvl)) return;
            float x = BitConverter.ToSingle(data, 6);
            float y = BitConverter.ToSingle(data, 10);
            float dx = BitConverter.ToSingle(data, 14);
            float dy = BitConverter.ToSingle(data, 18);
            float ratio = BitConverter.ToSingle(data, 22);
            bool isPurple = data[26] != 0;
            ArsenalCrossoverVfx.SpawnRemotePlx9PlasmaOrb(new Vector2(x, y), new Vector2(dx, dy), ratio, isPurple, zLvl);
        }

        private static void HandleRemoteRpg7Rocket(byte[] data, int len)
        {
            if (len < 22) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            if (!IsNearLocalZLevel(zLvl)) return;
            float x = BitConverter.ToSingle(data, 6);
            float y = BitConverter.ToSingle(data, 10);
            float dx = BitConverter.ToSingle(data, 14);
            float dy = BitConverter.ToSingle(data, 18);
            ArsenalCrossoverVfx.SpawnRemoteRpg7Rocket(new Vector2(x, y), new Vector2(dx, dy), zLvl);
        }

        private static void HandleRemoteSprayBurst(int originPid, byte[] data, int len)
        {
            if (len < 23) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            if (!IsNearLocalZLevel(zLvl)) return;
            byte sprayKind = data[6];
            float x = BitConverter.ToSingle(data, 7);
            float y = BitConverter.ToSingle(data, 11);
            float dx = BitConverter.ToSingle(data, 15);
            float dy = BitConverter.ToSingle(data, 19);
            ArsenalCrossoverVfx.RefreshRemoteSprayJet(originPid, sprayKind, new Vector2(x, y), new Vector2(dx, dy), zLvl);
        }

        private static void HandleRemoteOverloadBlowup(byte[] data, int len)
        {
            if (len < 14) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            if (!IsNearLocalZLevel(zLvl)) return;
            float x = BitConverter.ToSingle(data, 6);
            float y = BitConverter.ToSingle(data, 10);
            var pos = new Vector2(x, y);
            ArsenalCrossoverVfx.TriggerRemoteOverloadBlowup(pos, zLvl);
            ArsenalDynamicWeaponsV2Controller.PlayOverloadExplodeAudioAt(pos);
        }

        private static void HandleRemoteUbAction(byte[] data, int len)
        {
            if (len < 27) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            if (!IsNearLocalZLevel(zLvl)) return;
            byte actionKind = data[6];
            float x = BitConverter.ToSingle(data, 7);
            float y = BitConverter.ToSingle(data, 11);
            float vx = BitConverter.ToSingle(data, 15);
            float vy = BitConverter.ToSingle(data, 19);
            float extra = BitConverter.ToSingle(data, 23);

            var pos = new Vector2(x, y);
            var vec = new Vector2(vx, vy);
            if (actionKind == UB_ACTION_M203)
            {
                ArsenalTacticalV2Controller.SpawnRemoteM203Grenade(pos, vec, extra, zLvl);
            }
            else if (actionKind == UB_ACTION_MASTERKEY)
            {
                ArsenalTacticalV2Controller.SpawnRemoteMasterkeyVisual(pos, vec, zLvl);
            }
            else if (actionKind == UB_ACTION_BAYONET)
            {
                ArsenalTacticalVfxHelperBayonet(pos, vec, zLvl);
            }
        }

        private static void ArsenalTacticalVfxHelperBayonet(Vector2 pos, Vector2 dir, sbyte zLvl)
        {
            ArsenalTacticalV2Controller.PlayRemoteBayonetVisual(pos, dir, zLvl);
        }

        private static void HandleRemoteGaussImpact(byte[] data, int len)
        {
            if (len < 23) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            if (!IsNearLocalZLevel(zLvl)) return;
            bool isOver = data[6] != 0;
            float sx = BitConverter.ToSingle(data, 7);
            float sy = BitConverter.ToSingle(data, 11);
            float ex = BitConverter.ToSingle(data, 15);
            float ey = BitConverter.ToSingle(data, 19);
            ArsenalCrossoverVfx.TriggerRemoteGaussArc(new Vector2(sx, sy), new Vector2(ex, ey), isOver, zLvl);
        }

        private static void HandleRemotePlayerState(int originPid, byte[] data, int len)
        {
            if (len < 21) return;
            sbyte zLvl = unchecked((sbyte)data[5]);
            int weaponId = BitConverter.ToInt32(data, 6);
            int ubPartId = BitConverter.ToInt32(data, 10);
            byte flags = data[14];
            byte chargePct = data[15];
            byte heatPct = data[16];
            float spinVel = BitConverter.ToSingle(data, 17);

            if (!_remoteStates.TryGetValue(originPid, out var st) || st == null)
            {
                st = new RemoteTacticalState { PlayerId = originPid };
                _remoteStates[originPid] = st;
            }

            bool prevHadBaseline = st.HasBaselineFlags;
            bool prevVisor = st.VisorDown;
            bool prevNvg = st.NvgActive;

            st.ZLevel = zLvl;
            st.WeaponId = weaponId;
            st.UbPartId = ubPartId;
            st.Flags = flags;
            st.ChargePct = chargePct;
            st.HeatPct = heatPct;
            st.SpinVel = spinVel;
            st.LastUpdatedAt = Time.unscaledTime;
            st.HasBaselineFlags = true;

            if (st.IsCharging && st.ChargePct >= 70)
            {
                st.LastChargeHighAt = st.LastUpdatedAt;
            }

            if (prevHadBaseline && IsNearLocalZLevel(zLvl))
            {
                bool curVisor = st.VisorDown;
                bool curNvg = st.NvgActive;
                if (curVisor != prevVisor || curNvg != prevNvg)
                {
                    TryPlayRemoteHelmetAudioCue(originPid, prevVisor, curVisor, prevNvg, curNvg);
                }
            }
        }

        private static void TryPlayRemoteHelmetAudioCue(
            int originPid, bool prevVisor, bool curVisor, bool prevNvg, bool curNvg)
        {
            try
            {
                var nps = NetPlayerSync.instance;
                var gc = GameController.instance;
                var localPlayer = gc != null ? gc.playerCharacter : null;
                if (nps == null || !nps.TryGetRemoteController(originPid, out HumanCharacterController remoteHc) || remoteHc == null)
                    return;

                Vector2 rPos = (Vector2)remoteHc.transform.position;
                if (localPlayer != null && ((Vector2)localPlayer.transform.position - rPos).sqrMagnitude > 24f * 24f)
                    return;

                if (curVisor != prevVisor && ArsenalArmorSystem.IsWearingAltyn(remoteHc))
                {
                    ArsenalArmorAudio.PlayRemoteArmorCue(rPos, curVisor ? (byte)1 : (byte)2);
                }
                if (curNvg != prevNvg && ArsenalArmorSystem.IsWearingGpnvg18(remoteHc))
                {
                    ArsenalArmorAudio.PlayRemoteArmorCue(rPos, curNvg ? (byte)3 : (byte)4);
                }
            }
            catch { }
        }

        // ======================================================================
        // 3. 每帧采样广播与远端每帧视效调度
        // ======================================================================

        internal static void Tick()
        {
            bool online = ArsenalDirectNet.IsOnline();
            if (!online)
            {
                if (_wasOnline) ResetSession();
                return;
            }

            if (!_wasOnline)
            {
                _wasOnline = true;
                _syncReqSentForSession = false;
                _hasSentSnapshot = false;
                ArsenalDirectNet.EnsureRegistered();
            }

            bool worldReady = false;
            try { worldReady = NetPlayerSync.worldReady; } catch { worldReady = false; }
            if (!worldReady || !ArsenalDirectNet.IsWorldMessagesReady()) return;

            if (!_syncReqSentForSession && ArsenalDirectNet.IsClientOnly())
            {
                _syncReqSentForSession = true;
                SendStateSyncRequest();
                _localStateDirty = true;
            }

            float now = Time.unscaledTime;

            if (now - _lastPruneAt >= 2.0f)
            {
                _lastPruneAt = now;
                PruneStaleRemoteStates(now);
            }

            if (ArsenalDirectNet.IsHost() && !ArsenalDirectNet.HasConnectedClients()) return;

            if (!TrySampleLocalState(out sbyte zLvl, out int wid, out int ubId, out byte flags, out byte chPct, out byte hPct, out float sVel))
                return;

            bool isCharging = (flags & FLAG_IS_CHARGING) != 0;
            bool changed = !_hasSentSnapshot ||
                           zLvl != _lastSentZLevel ||
                           wid != _lastSentWeaponId ||
                           ubId != _lastSentUbPartId ||
                           flags != _lastSentFlags ||
                           Math.Abs(chPct - _lastSentChargePct) >= 5 ||
                           Math.Abs(hPct - _lastSentHeatPct) >= 8 ||
                           Math.Abs(sVel - _lastSentSpinVel) >= 0.12f;

            float minInterval = (_localStateDirty || isCharging) ? 0.08f : 0.25f;
            bool heartbeatDue = (now - _lastStateSendAt) >= 3.5f;

            if ((changed && (now - _lastStateSendAt) >= minInterval) || (_localStateDirty && (now - _lastStateSendAt) >= 0.05f) || heartbeatDue)
            {
                byte[] pkt = BuildPlayerStatePacket(ArsenalDirectNet.GetLocalPlayerIdSafe(), zLvl, wid, ubId, flags, chPct, hPct, sVel);
                if (pkt != null && ArsenalDirectNet.SendBinary(pkt, pkt.Length))
                {
                    _hasSentSnapshot = true;
                    _localStateDirty = false;
                    _lastStateSendAt = now;
                    _lastSentZLevel = zLvl;
                    _lastSentWeaponId = wid;
                    _lastSentUbPartId = ubId;
                    _lastSentFlags = flags;
                    _lastSentChargePct = chPct;
                    _lastSentHeatPct = hPct;
                    _lastSentSpinVel = sVel;
                }
            }
        }

        internal static void LateTick()
        {
            if (!ArsenalDirectNet.IsOnline() || _remoteStates.Count == 0) return;
            var nps = NetPlayerSync.instance;
            if (nps == null) return;

            float dt = Mathf.Clamp(Time.deltaTime, 0.0005f, 0.05f);
            foreach (var kv in _remoteStates)
            {
                var st = kv.Value;
                if (st == null) continue;
                if (st.SpinVel > 0.04f)
                {
                    st.RemoteSpinPhase += dt * (4f + st.SpinVel * 22f);
                }

                try
                {
                    if (!nps.TryGetRemoteController(st.PlayerId, out HumanCharacterController remoteHc) || remoteHc == null)
                        continue;

                    ArsenalDynamicWeaponsV2Controller.ApplyRemoteWeaponVisuals(remoteHc, st);
                    UnderbarrelSystem.SyncRemoteWeaponLightAndLaser(remoteHc, st.UbPartId, st.LightOn);
                    ArsenalTacticalV2Controller.ApplyRemoteStockFoldState(remoteHc, st.StockFolded);
                }
                catch { }
            }
        }

        private static bool TrySampleLocalState(
            out sbyte zLevel, out int weaponId, out int ubPartId,
            out byte flags, out byte chargePct, out byte heatPct, out float spinVel)
        {
            zLevel = SafeLocalZLevel();
            weaponId = 0;
            ubPartId = 0;
            flags = 0;
            chargePct = 0;
            heatPct = 0;
            spinVel = 0f;

            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (player == null || player.deadFlag) return false;

            if (ArsenalArmorSystem.IsAltynVisorDown) flags |= FLAG_VISOR_DOWN;
            if (ArsenalArmorSystem.IsGpnvgNvgActive) flags |= FLAG_NVG_ACTIVE;

            var rw = player.rangedWeapon;
            var wd = rw != null ? rw.weaponData : null;
            if (rw != null && wd != null && rw.weaponAttr != null)
            {
                weaponId = rw.weaponAttr.itemId;
                ubPartId = UnderbarrelSystem.GetInstalledUnderbarrelId(wd);
                if (ubPartId > 0 && UnderbarrelSystem.IsUnderbarrelLightOn(wd)) flags |= FLAG_LIGHT_ON;
                if (ArsenalTacticalV2Controller.IsWeaponStockFolded(wd)) flags |= FLAG_STOCK_FOLDED;

                ArsenalDynamicWeaponsV2Controller.GetLocalWeaponDynamicSnapshot(
                    rw, out bool isCharging, out bool inCrit, out float chargeRatio,
                    out bool isUnsafe, out float heat, out float sv, out bool hasRpgLoaded);

                if (isUnsafe) flags |= FLAG_UNSAFE_MODE;
                if (isCharging) flags |= FLAG_IS_CHARGING;
                if (inCrit) flags |= FLAG_IN_CRIT_WINDOW;
                if (hasRpgLoaded) flags |= FLAG_HAS_RPG_LOADED;

                chargePct = (byte)Mathf.Clamp(Mathf.RoundToInt(chargeRatio * 100f), 0, 100);
                heatPct = (byte)Mathf.Clamp(Mathf.RoundToInt(heat * 100f), 0, 100);
                spinVel = sv;
            }
            return true;
        }

        private static byte[] BuildPlayerStatePacket(
            int pid, sbyte zLvl, int wid, int ubId, byte flags, byte chargePct, byte heatPct, float spinVel)
        {
            try
            {
                using (var ms = new MemoryStream(24))
                using (var bw = new BinaryWriter(ms))
                {
                    bw.Write(OP_PLAYER_STATE);
                    bw.Write(pid);
                    bw.Write(zLvl);
                    bw.Write(wid);
                    bw.Write(ubId);
                    bw.Write(flags);
                    bw.Write(chargePct);
                    bw.Write(heatPct);
                    bw.Write(spinVel);
                    return ms.ToArray();
                }
            }
            catch
            {
                return null;
            }
        }

        private static void PruneStaleRemoteStates(float now)
        {
            _pruneScratch.Clear();
            var nps = NetPlayerSync.instance;
            foreach (var kv in _remoteStates)
            {
                var st = kv.Value;
                if (st == null || (now - st.LastUpdatedAt) > 15.0f)
                {
                    _pruneScratch.Add(kv.Key);
                    continue;
                }
                if (nps != null)
                {
                    try
                    {
                        if (!nps.TryGetRemoteController(kv.Key, out var hc) || hc == null)
                        {
                            if ((now - st.LastUpdatedAt) > 5.0f) _pruneScratch.Add(kv.Key);
                        }
                    }
                    catch { }
                }
            }
            for (int i = 0; i < _pruneScratch.Count; i++)
            {
                _remoteStates.Remove(_pruneScratch[i]);
            }
        }
    }
}
