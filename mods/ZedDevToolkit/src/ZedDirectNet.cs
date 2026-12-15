using System;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using LiteNetLib;
using ZedZone.Net;

namespace ZedDevToolkit
{
    /// <summary>
    /// 《隔离区》零前置独立二进制联机专线模块（复用原型，后续可直接拷入各模组独立编译）。
    ///
    /// 核心原理：
    /// 1. 直接向原版 NetCodec.s_handlers 注册模组专属 ushort 消息号，完全不依赖原版 NetChatSync 聊天框；
    /// 2. 彻底突破 200 字符截断，无需 Base64 膨胀（立省约 33% 体积），未装模组的客户端收到未知编号会自动静默忽略；
    /// 3. 默认走 4 号独立车道 (NetProtocol.ChannelModTransfer = 4)，与开箱/捡物/攻击/建造的 0 号主车道物理隔离。
    ///
    /// 全局模组专属消息编号分配表（严禁跨模组撞号，预留区段 57600 ~ 58000）：
    /// - 57601 (0xE101) : AETerminal (避难所智能仓储终端)
    /// - 57602 (0xE102) : ZedRV (房车与移动小家)
    /// - 57603 (0xE103) : ZedTitanMech (双足重装泰坦机甲)
    /// - 57604 (0xE104) : ZedNemesis (反机甲强敌军团)
    /// - 57605 (0xE105) : ZedIndustry (废土重工)
    /// - 57606 (0xE106) : ZedArsenal (废土军械库)
    /// - 57855 (0xE1FF) : ZedDevToolkit (联机压力测试与诊断)
    /// </summary>
    internal static class ZedDirectNet
    {
        internal const ushort MSG_ID = 57855;
        internal const byte DEFAULT_CHANNEL = 4; // NetProtocol.ChannelModTransfer
        internal const int MAX_FRAME_PAYLOAD_BYTES = 4 * 1024 * 1024;

        private static Action<int, NetPeer, byte[], int> _packetCallback;
        private static Action<NetPeer, Il2CppSystem.IO.MemoryStream> _managedDispatchRef;
        private static Il2CppSystem.Action<NetPeer, Il2CppSystem.IO.MemoryStream> _il2cppDispatchRef;

        private static byte[] _rxManagedScratch = new byte[8192];
        private static Il2CppStructArray<byte> _rxIl2cppScratch = new Il2CppStructArray<byte>(8192);
        private static readonly Il2CppSystem.Collections.Generic.List<NetPeer> _peerScratch =
            new Il2CppSystem.Collections.Generic.List<NetPeer>(16);

        private static bool _lastRegAttemptFailed;
        private static string _lastRegError = "";

        internal static bool IsHandlerRegistered
        {
            get
            {
                try
                {
                    var handlers = NetCodec.s_handlers;
                    return handlers != null && handlers.ContainsKey(MSG_ID);
                }
                catch
                {
                    return false;
                }
            }
        }

        internal static string LastRegisterError => _lastRegError;

        internal static bool IsOnline()
        {
            try
            {
                return NetworkManager.isOnline && NetworkManager.instance != null;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsHost()
        {
            try
            {
                return IsOnline() && NetworkManager.isHost;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsClientOnly()
        {
            try
            {
                return IsOnline() && NetworkManager.isClient && !NetworkManager.isHost;
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsWorldMessagesReady()
        {
            try
            {
                if (!IsOnline()) return false;
                return !NetCodec.IsWorldMessage(MSG_ID) || NetworkManager.worldMessagesAllowed;
            }
            catch
            {
                return false;
            }
        }

        internal static int GetLocalPlayerId()
        {
            try
            {
                var nm = NetworkManager.instance;
                return nm != null ? nm.localPlayerId : -1;
            }
            catch
            {
                return -1;
            }
        }

        internal static void SetReceiveCallback(Action<int, NetPeer, byte[], int> callback)
        {
            _packetCallback = callback;
        }

        /// <summary>
        /// 幂等向原版 NetCodec.s_handlers 注册当前模组专属编号。
        /// 每次切换房主/客机会话时原版会调用 ClearHandlers，因此建议在每帧 Tick 与发包前调用本方法做无开销自愈重注。
        /// </summary>
        internal static bool EnsureRegistered()
        {
            try
            {
                if (NetCodec.s_handlers == null || !NetCodec.s_typesRegistered)
                {
                    NetCodec.RegisterTypes();
                }

                var handlers = NetCodec.s_handlers;
                if (handlers == null)
                {
                    if (!_lastRegAttemptFailed)
                    {
                        _lastRegAttemptFailed = true;
                        _lastRegError = "NetCodec.s_handlers 为空";
                    }
                    return false;
                }

                if (_il2cppDispatchRef == null)
                {
                    _managedDispatchRef = OnRawDispatch;
                    _il2cppDispatchRef = DelegateSupport.ConvertDelegate<
                        Il2CppSystem.Action<NetPeer, Il2CppSystem.IO.MemoryStream>>(_managedDispatchRef);
                }

                if (!handlers.ContainsKey(MSG_ID))
                {
                    handlers[MSG_ID] = _il2cppDispatchRef;
                }

                _lastRegAttemptFailed = false;
                _lastRegError = "";
                return true;
            }
            catch (Exception ex)
            {
                _lastRegAttemptFailed = true;
                _lastRegError = ex.Message;
                return false;
            }
        }

        internal static NetPeer GetHostPeer()
        {
            try
            {
                var nm = NetworkManager.instance;
                if (nm == null) return null;
                var hp = nm.m_hostPeer;
                if (hp != null) return hp;
                var raw = nm.rawNet;
                return raw != null ? raw.FirstPeer : null;
            }
            catch
            {
                return null;
            }
        }

        internal static bool SendToHost(
            byte[] payload,
            int length,
            DeliveryMethod delivery = DeliveryMethod.ReliableOrdered,
            byte channel = DEFAULT_CHANNEL)
        {
            if (payload == null || length <= 0 || length > payload.Length) return false;
            if (!IsClientOnly()) return false;
            if (!EnsureRegistered()) return false;

            var hostPeer = GetHostPeer();
            if (hostPeer == null) return false;

            var frame = BuildWireFrame(payload, length);
            if (frame == null) return false;

            try
            {
                hostPeer.Send(frame, 0, frame.Length, channel, delivery);
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static bool SendToPeer(
            NetPeer peer,
            byte[] payload,
            int length,
            DeliveryMethod delivery = DeliveryMethod.ReliableOrdered,
            byte channel = DEFAULT_CHANNEL)
        {
            if (peer == null || payload == null || length <= 0 || length > payload.Length) return false;
            if (!IsOnline()) return false;
            if (!EnsureRegistered()) return false;

            var frame = BuildWireFrame(payload, length);
            if (frame == null) return false;

            try
            {
                peer.Send(frame, 0, frame.Length, channel, delivery);
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static int BroadcastToJoined(
            byte[] payload,
            int length,
            NetPeer except = null,
            DeliveryMethod delivery = DeliveryMethod.ReliableOrdered,
            byte channel = DEFAULT_CHANNEL)
        {
            if (payload == null || length <= 0 || length > payload.Length) return 0;
            if (!IsHost()) return 0;
            if (!EnsureRegistered()) return 0;

            var nm = NetworkManager.instance;
            if (nm == null) return 0;

            var frame = BuildWireFrame(payload, length);
            if (frame == null) return 0;

            int sentCount = 0;
            try
            {
                _peerScratch.Clear();
                nm.GetConnectedPeers(_peerScratch);
                for (int i = 0; i < _peerScratch.Count; i++)
                {
                    var p = _peerScratch[i];
                    if (p == null || ReferenceEquals(p, except)) continue;
                    if (nm.GetPeerPlayerId(p) < 0) continue;
                    p.Send(frame, 0, frame.Length, channel, delivery);
                    sentCount++;
                }
            }
            catch { }
            return sentCount;
        }

        internal static int QueryMaxChannelQueue(byte channel, bool ordered)
        {
            try
            {
                if (!IsOnline()) return 0;
                var nm = NetworkManager.instance;
                if (nm == null) return 0;

                if (IsClientOnly())
                {
                    var hp = GetHostPeer();
                    return hp != null ? hp.GetPacketsCountInReliableQueue(channel, ordered) : 0;
                }

                _peerScratch.Clear();
                nm.GetConnectedPeers(_peerScratch);
                int maxQ = 0;
                for (int i = 0; i < _peerScratch.Count; i++)
                {
                    var p = _peerScratch[i];
                    if (p == null || nm.GetPeerPlayerId(p) < 0) continue;
                    int q = p.GetPacketsCountInReliableQueue(channel, ordered);
                    if (q > maxQ) maxQ = q;
                }
                return maxQ;
            }
            catch
            {
                return 0;
            }
        }

        internal static int QueryMinPeerMtu()
        {
            try
            {
                if (!IsOnline()) return 0;
                var nm = NetworkManager.instance;
                if (nm == null) return 0;

                if (IsClientOnly())
                {
                    var hp = GetHostPeer();
                    return hp != null ? hp.Mtu : 0;
                }

                _peerScratch.Clear();
                nm.GetConnectedPeers(_peerScratch);
                int minMtu = int.MaxValue;
                for (int i = 0; i < _peerScratch.Count; i++)
                {
                    var p = _peerScratch[i];
                    if (p == null || nm.GetPeerPlayerId(p) < 0) continue;
                    if (p.Mtu > 0 && p.Mtu < minMtu) minMtu = p.Mtu;
                }
                return minMtu == int.MaxValue ? 0 : minMtu;
            }
            catch
            {
                return 0;
            }
        }

        private static Il2CppStructArray<byte> BuildWireFrame(byte[] payload, int length)
        {
            try
            {
                bool needsWorldGen = NetCodec.IsWorldMessage(MSG_ID);
                if (needsWorldGen && !NetworkManager.worldMessagesAllowed)
                {
                    return null;
                }

                int headerLen = needsWorldGen ? 3 : 2;
                var frame = new Il2CppStructArray<byte>(headerLen + length);
                frame[0] = (byte)(MSG_ID & 0xFF);
                frame[1] = (byte)((MSG_ID >> 8) & 0xFF);
                if (needsWorldGen)
                {
                    frame[2] = (byte)(NetworkManager.worldGeneration & 0xFF);
                }

                for (int i = 0; i < length; i++)
                {
                    frame[headerLen + i] = payload[i];
                }
                return frame;
            }
            catch
            {
                return null;
            }
        }

        private static void OnRawDispatch(NetPeer peer, Il2CppSystem.IO.MemoryStream ms)
        {
            try
            {
                if (ms == null) return;
                var nm = NetworkManager.instance;
                if (nm == null || !NetworkManager.isOnline) return;

                int senderPid = 0;
                if (NetworkManager.isHost)
                {
                    if (peer == null) return;
                    senderPid = nm.GetPeerPlayerId(peer);
                    if (senderPid < 0) return;
                }

                int rem = (int)(ms.Length - ms.Position);
                if (rem <= 0 || rem > MAX_FRAME_PAYLOAD_BYTES) return;

                if (_rxIl2cppScratch.Length < rem)
                {
                    int nextCap = Math.Max(rem, _rxIl2cppScratch.Length * 2);
                    _rxIl2cppScratch = new Il2CppStructArray<byte>(nextCap);
                }
                if (_rxManagedScratch.Length < rem)
                {
                    int nextCap = Math.Max(rem, _rxManagedScratch.Length * 2);
                    _rxManagedScratch = new byte[nextCap];
                }

                int read = ms.Read(_rxIl2cppScratch, 0, rem);
                if (read <= 0) return;

                for (int i = 0; i < read; i++)
                {
                    _rxManagedScratch[i] = _rxIl2cppScratch[i];
                }

                _packetCallback?.Invoke(senderPid, peer, _rxManagedScratch, read);
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("ZedDirectNet 收包异常: " + ex.Message);
            }
        }
    }
}
