using System;
using System.Collections.Generic;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using LiteNetLib;
using ZedZone.Net;

namespace ZedIndustry
{
    /// <summary>
    /// Zero-dependency Channel 4 binary dedicated network transport (MSG_ID = 57605, ChannelModTransfer = 4).
    /// Registers directly into vanilla NetCodec.s_handlers without NetChatSync pollution or 200-char truncation.
    /// </summary>
    internal static class ZedIndustryDirectNet
    {
        internal const ushort MSG_ID = 57605;
        internal const byte DEFAULT_CHANNEL = 4; // NetProtocol.ChannelModTransfer
        internal const byte FRAME_TEXT = 1;
        internal const byte FRAME_BIN = 2;
        internal const int MAX_FRAME_PAYLOAD_BYTES = 2 * 1024 * 1024;

        private static Action<int, NetPeer, string> _textCallback;
        private static Action<int, NetPeer, byte[], int> _binaryCallback;

        // Long-lived static references prevent IL2CPP GC from collecting native callback trampoline
        private static Action<NetPeer, Il2CppSystem.IO.MemoryStream> _managedDispatchRef;
        private static Il2CppSystem.Action<NetPeer, Il2CppSystem.IO.MemoryStream> _il2cppDispatchRef;

        private static byte[] _rxManagedScratch = new byte[16384];
        private static Il2CppStructArray<byte> _rxIl2cppScratch = new Il2CppStructArray<byte>(16384);
        private static readonly Il2CppSystem.Collections.Generic.List<NetPeer> _peerScratch =
            new Il2CppSystem.Collections.Generic.List<NetPeer>(16);

        internal static NetPeer CurrentRxPeer { get; private set; }

        internal static void SetCallbacks(
            Action<int, NetPeer, string> onText,
            Action<int, NetPeer, byte[], int> onBinary)
        {
            _textCallback = onText;
            _binaryCallback = onBinary;
            EnsureRegistered();
        }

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

        internal static bool IsAuthority()
        {
            return !IsClientOnly();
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

        internal static bool EnsureRegistered()
        {
            try
            {
                if (NetCodec.s_handlers == null || !NetCodec.s_typesRegistered)
                {
                    NetCodec.RegisterTypes();
                }

                var handlers = NetCodec.s_handlers;
                if (handlers == null) return false;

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
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal static int GetConnectedClientPeers(List<NetPeer> outPeers)
        {
            outPeers.Clear();
            if (!IsHost()) return 0;
            var nm = NetworkManager.instance;
            if (nm == null) return 0;
            try
            {
                _peerScratch.Clear();
                nm.GetConnectedPeers(_peerScratch);
                for (int i = 0; i < _peerScratch.Count; i++)
                {
                    var p = _peerScratch[i];
                    if (p == null || p.ConnectionState != ConnectionState.Connected) continue;
                    if (nm.GetPeerPlayerId(p) < 0) continue;
                    outPeers.Add(p);
                }
            }
            catch { }
            return outPeers.Count;
        }

        internal static bool HasConnectedClients()
        {
            if (!IsHost()) return false;
            var nm = NetworkManager.instance;
            if (nm == null) return false;
            try
            {
                _peerScratch.Clear();
                nm.GetConnectedPeers(_peerScratch);
                for (int i = 0; i < _peerScratch.Count; i++)
                {
                    var p = _peerScratch[i];
                    if (p != null && p.ConnectionState == ConnectionState.Connected && nm.GetPeerPlayerId(p) >= 0)
                        return true;
                }
            }
            catch { }
            return false;
        }

        internal static int GetPeerPlayerIdSafe(NetPeer peer)
        {
            if (peer == null || !IsHost()) return -1;
            try
            {
                var nm = NetworkManager.instance;
                return nm != null ? nm.GetPeerPlayerId(peer) : -1;
            }
            catch
            {
                return -1;
            }
        }

        internal static bool IsPeerConnectedSeated(NetPeer peer)
        {
            if (peer == null || !IsHost()) return false;
            try
            {
                if (peer.ConnectionState != ConnectionState.Connected) return false;
                var nm = NetworkManager.instance;
                return nm != null && nm.GetPeerPlayerId(peer) >= 0;
            }
            catch
            {
                return false;
            }
        }

        internal static NetPeer FindPeerByPlayerId(int playerId)
        {
            if (playerId < 0 || !IsHost()) return null;
            try
            {
                var nm = NetworkManager.instance;
                var p = nm != null ? nm.GetPeerByPlayerId(playerId) : null;
                return IsPeerConnectedSeated(p) ? p : null;
            }
            catch
            {
                return null;
            }
        }

        internal static bool SendText(string text, NetPeer except = null)
        {
            if (string.IsNullOrEmpty(text) || !IsOnline()) return false;
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            return SendFrameInternal(FRAME_TEXT, utf8, utf8.Length, except);
        }

        internal static bool SendTextToPeer(NetPeer target, string text)
        {
            if (string.IsNullOrEmpty(text) || !IsPeerConnectedSeated(target)) return false;
            byte[] utf8 = Encoding.UTF8.GetBytes(text);
            return SendBinaryFrameToPeerInternal(FRAME_TEXT, utf8, utf8.Length, target);
        }

        internal static bool SendBinary(byte[] data, int length, NetPeer except = null)
        {
            if (data == null || length <= 0 || length > data.Length || !IsOnline()) return false;
            return SendFrameInternal(FRAME_BIN, data, length, except);
        }

        internal static bool SendBinaryToPeer(NetPeer target, byte[] data, int length)
        {
            if (data == null || length <= 0 || length > data.Length || !IsPeerConnectedSeated(target)) return false;
            return SendBinaryFrameToPeerInternal(FRAME_BIN, data, length, target);
        }

        private static NetPeer GetHostPeer()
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

        private static bool SendBinaryFrameToPeerInternal(byte frameKind, byte[] payload, int length, NetPeer target)
        {
            if (!EnsureRegistered()) return false;
            var frame = BuildWireFrame(frameKind, payload, length);
            if (frame == null) return false;
            try
            {
                target.Send(frame, 0, frame.Length, DEFAULT_CHANNEL, DeliveryMethod.ReliableOrdered);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool SendFrameInternal(byte frameKind, byte[] payload, int length, NetPeer except)
        {
            if (payload == null || length <= 0 || length > payload.Length) return false;
            if (!EnsureRegistered()) return false;

            var frame = BuildWireFrame(frameKind, payload, length);
            if (frame == null) return false;

            if (IsHost())
            {
                var nm = NetworkManager.instance;
                if (nm == null) return false;
                try
                {
                    _peerScratch.Clear();
                    nm.GetConnectedPeers(_peerScratch);
                    for (int i = 0; i < _peerScratch.Count; i++)
                    {
                        var p = _peerScratch[i];
                        if (p == null || ReferenceEquals(p, except)) continue;
                        if (p.ConnectionState != ConnectionState.Connected) continue;
                        if (nm.GetPeerPlayerId(p) < 0) continue;
                        p.Send(frame, 0, frame.Length, DEFAULT_CHANNEL, DeliveryMethod.ReliableOrdered);
                    }
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            if (IsClientOnly())
            {
                var hostPeer = GetHostPeer();
                if (hostPeer == null || hostPeer.ConnectionState != ConnectionState.Connected) return false;
                try
                {
                    hostPeer.Send(frame, 0, frame.Length, DEFAULT_CHANNEL, DeliveryMethod.ReliableOrdered);
                    return true;
                }
                catch
                {
                    return false;
                }
            }

            return false;
        }

        private static Il2CppStructArray<byte> BuildWireFrame(byte frameKind, byte[] payload, int length)
        {
            try
            {
                bool needsWorldGen = NetCodec.IsWorldMessage(MSG_ID);
                if (needsWorldGen && !NetworkManager.worldMessagesAllowed)
                    return null;

                int headerLen = needsWorldGen ? 4 : 3;
                var frame = new Il2CppStructArray<byte>(headerLen + length);
                frame[0] = (byte)(MSG_ID & 0xFF);
                frame[1] = (byte)((MSG_ID >> 8) & 0xFF);
                if (needsWorldGen)
                {
                    frame[2] = (byte)(NetworkManager.worldGeneration & 0xFF);
                    frame[3] = frameKind;
                }
                else
                {
                    frame[2] = frameKind;
                }

                for (int i = 0; i < length; i++)
                    frame[headerLen + i] = payload[i];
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
                if (rem <= 1 || rem > MAX_FRAME_PAYLOAD_BYTES) return;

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
                if (read <= 1) return;

                for (int i = 0; i < read; i++)
                    _rxManagedScratch[i] = _rxIl2cppScratch[i];

                byte frameKind = _rxManagedScratch[0];
                var prevPeer = CurrentRxPeer;
                CurrentRxPeer = peer;
                try
                {
                    if (frameKind == FRAME_TEXT)
                    {
                        string text = Encoding.UTF8.GetString(_rxManagedScratch, 1, read - 1);
                        _textCallback?.Invoke(senderPid, peer, text);
                    }
                    else if (frameKind == FRAME_BIN)
                    {
                        int dataLen = read - 1;
                        var payload = new byte[dataLen];
                        Buffer.BlockCopy(_rxManagedScratch, 1, payload, 0, dataLen);
                        _binaryCallback?.Invoke(senderPid, peer, payload, dataLen);
                    }
                }
                finally
                {
                    CurrentRxPeer = prevPeer;
                }
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn("DirectNet OnRawDispatch error: " + ex.Message);
            }
        }
    }
}
