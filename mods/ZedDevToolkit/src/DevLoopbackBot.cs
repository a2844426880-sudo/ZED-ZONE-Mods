using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using LiteNetLib;
using LiteNetLib.Utils;
using UnityEngine;
using ZedZone.Net;

namespace ZedDevToolkit
{
    /// <summary>
    /// 本机真实 UDP 回环虚拟队友引擎（严格对齐官方 ZedZone.Net.NetLoopbackTest 实现）。
    /// 不修改游戏任何原生文件，单开 1 个房主游戏即可在本机 (127.0.0.1) 召唤 1~3 名真实 LiteNetLib 虚拟客机，
    /// 走完真实 7 通道 UDP Socket 握手、滑动窗口排队、NetSim 延迟丢包与完整双路回执，且不生成多余角色污染存档。
    /// </summary>
    internal static class DevLoopbackBot
    {
        private sealed class BotSlot
        {
            public int BotIndex;
            public string Name;
            public NetManager ClientNet;
            public EventBasedNetListener Listener;
            public NetPeer ServerPeer;
            public bool IsSeated;
            public bool IsDisconnected;
            public bool ModSyncReadySent;
            public string LastNotice = "连接中...";

            // 必须由实例字段长期保活托管与 IL2CPP 转换委托，严防 GC 回收野指针
            // 注意：PeerDisconnectedEvent 的 DisconnectInfo 为非 blittable struct，禁止经 DelegateSupport 转换，改由主循环轮询状态
            public Action<NetPeer> ManagedConnected;
            public EventBasedNetListener.OnPeerConnected Il2CppConnected;
            public Action<NetPeer, NetPacketReader, byte, DeliveryMethod> ManagedReceive;
            public EventBasedNetListener.OnNetworkReceive Il2CppReceive;

            // 收包与定期回执状态
            public int RunId;
            public int RxCount;
            public int CorruptCount;
            public long RxBytes;
            public int LastSeq;
            public bool UseChatReply;
            public int PendingAckPackets;
            public float NextAckAt;
        }

        private static readonly List<BotSlot> _bots = new List<BotSlot>(4);
        private static int _nextBotSeq = 1;
        private static string _lastSpawnError = "";

        internal static int ActiveBotCount => _bots.Count;

        internal static int SeatedBotCount
        {
            get
            {
                int cnt = 0;
                for (int i = 0; i < _bots.Count; i++)
                {
                    if (_bots[i].IsSeated && !_bots[i].IsDisconnected) cnt++;
                }
                return cnt;
            }
        }

        internal static string StatusSummary
        {
            get
            {
                if (!string.IsNullOrEmpty(_lastSpawnError) && _bots.Count == 0)
                {
                    return "虚拟队友错误: " + _lastSpawnError;
                }
                if (_bots.Count == 0)
                {
                    return "未召唤虚拟队友（可点击上方一键单开压测）";
                }
                int seated = SeatedBotCount;
                if (seated == _bots.Count)
                {
                    return $"本机虚拟队友已就绪: {seated}/{_bots.Count} 名 (127.0.0.1真实UDP)";
                }
                string tail = _bots[0].LastNotice;
                return $"虚拟队友连接中: {seated}/{_bots.Count} ({tail})";
            }
        }

        internal static bool SpawnBots(int desiredCount, out string message)
        {
            _lastSpawnError = "";
            if (!ZedDirectNet.IsOnline() || !ZedDirectNet.IsHost())
            {
                message = "请先在游戏里以「房主 (Host)」身份建房并进入大世界";
                _lastSpawnError = message;
                return false;
            }
            if (!ZedDirectNet.IsWorldMessagesReady())
            {
                message = "世界尚未加载完成，请先进入游戏画面后再召唤虚拟队友";
                _lastSpawnError = message;
                return false;
            }

            StopAllBots();

            int maxCap = 4;
            try
            {
                if (NetSessionConfig.maxPlayers > 1) maxCap = NetSessionConfig.maxPlayers;
            }
            catch { }

            int existingHumans = 0;
            try
            {
                var nm = NetworkManager.instance;
                if (nm != null && nm.members != null)
                {
                    for (int i = 0; i < nm.members.Count; i++)
                    {
                        var m = nm.members[i];
                        if (m != null && m.playerId > 0) existingHumans++;
                    }
                }
            }
            catch { }

            int freeSeats = Math.Max(0, (maxCap - 1) - existingHumans);
            if (freeSeats <= 0)
            {
                message = $"房间座位已满（当前人数上限 {maxCap}），无法再加入虚拟队友";
                _lastSpawnError = message;
                return false;
            }

            int actualCount = Mathf.Clamp(desiredCount, 1, freeSeats);
            int port = NetProtocol.DefaultPort;
            try
            {
                var nm = NetworkManager.instance;
                if (nm != null && nm.hostPort > 0) port = nm.hostPort;
            }
            catch { }

            string connKey = "ZedZone/";
            try { connKey = NetProtocol.ConnectionKey; } catch { }

            for (int i = 0; i < actualCount; i++)
            {
                int idx = _nextBotSeq++;
                var bot = new BotSlot
                {
                    BotIndex = idx,
                    Name = "StressBot-" + idx,
                    LastNotice = "正在连接 127.0.0.1:" + port
                };

                try
                {
                    var listener = new EventBasedNetListener();
                    bot.Listener = listener;

                    bot.ManagedConnected = peer => OnBotPeerConnected(bot, peer);
                    bot.Il2CppConnected = DelegateSupport.ConvertDelegate<EventBasedNetListener.OnPeerConnected>(bot.ManagedConnected);
                    listener.add_PeerConnectedEvent(bot.Il2CppConnected);

                    bot.ManagedReceive = (peer, reader, ch, method) => OnBotNetworkReceive(bot, peer, reader);
                    bot.Il2CppReceive = DelegateSupport.ConvertDelegate<EventBasedNetListener.OnNetworkReceive>(bot.ManagedReceive);
                    listener.add_NetworkReceiveEvent(bot.Il2CppReceive);

                    var net = new NetManager(listener.Cast<INetEventListener>(), null);
                    net.ChannelsCount = NetProtocol.ChannelCount;
                    net.DisconnectTimeout = 15000;
                    net.UpdateTime = 15;
                    bot.ClientNet = net;

                    try
                    {
                        NetworkManager.instance?.ApplySimTo(net);
                    }
                    catch { }

                    if (!net.Start())
                    {
                        bot.IsDisconnected = true;
                        bot.LastNotice = "Socket 启动失败";
                    }
                    else
                    {
                        bot.ServerPeer = net.Connect("127.0.0.1", port, connKey);
                    }

                    _bots.Add(bot);
                }
                catch (Exception ex)
                {
                    _lastSpawnError = ex.Message;
                    StopAllBots();
                    message = "创建本机虚拟队友失败: " + ex.Message;
                    return false;
                }
            }

            message = $"已派出 {actualCount} 名虚拟队友连接 127.0.0.1:{port}（约 0.5 秒自动入座）";
            return true;
        }

        internal static void StopAllBots()
        {
            for (int i = 0; i < _bots.Count; i++)
            {
                var bot = _bots[i];
                try
                {
                    if (bot.ClientNet != null)
                    {
                        bot.ClientNet.Stop(true);
                    }
                }
                catch { }
                try
                {
                    if (bot.Listener != null)
                    {
                        if (bot.Il2CppConnected != null) bot.Listener.remove_PeerConnectedEvent(bot.Il2CppConnected);
                        if (bot.Il2CppReceive != null) bot.Listener.remove_NetworkReceiveEvent(bot.Il2CppReceive);
                    }
                }
                catch { }
            }
            _bots.Clear();
        }

        internal static void SyncNetSimToBots()
        {
            if (_bots.Count == 0) return;
            try
            {
                var nm = NetworkManager.instance;
                if (nm == null) return;
                for (int i = 0; i < _bots.Count; i++)
                {
                    var net = _bots[i].ClientNet;
                    if (net != null) nm.ApplySimTo(net);
                }
            }
            catch { }
        }

        internal static void TickUpdate()
        {
            if (_bots.Count == 0) return;
            if (!ZedDirectNet.IsOnline() || !ZedDirectNet.IsHost())
            {
                StopAllBots();
                return;
            }

            float now = Time.unscaledTime;
            for (int i = 0; i < _bots.Count; i++)
            {
                var bot = _bots[i];
                try
                {
                    bot.ClientNet?.PollEvents();
                }
                catch { }

                if (bot.ServerPeer != null && !bot.IsDisconnected)
                {
                    try
                    {
                        var st = bot.ServerPeer.ConnectionState;
                        if (st == ConnectionState.Disconnected || st == ConnectionState.ShutdownRequested)
                        {
                            bot.IsSeated = false;
                            bot.IsDisconnected = true;
                            if (string.IsNullOrEmpty(bot.LastNotice) || !bot.LastNotice.StartsWith("被房主踢出", StringComparison.Ordinal))
                            {
                                bot.LastNotice = "连接已断开 (" + st.ToString() + ")";
                            }
                        }
                    }
                    catch { }
                }

                if (bot.IsSeated && !bot.IsDisconnected && bot.PendingAckPackets > 0 && now >= bot.NextAckAt)
                {
                    FlushBotAck(bot);
                }
            }
        }

        private static void OnBotPeerConnected(BotSlot bot, NetPeer peer)
        {
            try
            {
                bot.ServerPeer = peer;
                bot.ModSyncReadySent = false;
                bot.LastNotice = "已连上 Socket，正在握手入座...";

                string roomPwdHash = "";
                try
                {
                    var coord = NetCoordClient.instance;
                    if (coord != null && !string.IsNullOrEmpty(coord.hostRoomPasswordHash))
                    {
                        roomPwdHash = coord.hostRoomPasswordHash;
                    }
                }
                catch { }

                var hello = new MsgHello();
                hello.gameVersion = Application.version;
                hello.playerName = bot.Name;
                hello.modHash = "";
                hello.steamId = 0UL;
                hello.characterId = "stress_bot_" + bot.BotIndex.ToString(CultureInfo.InvariantCulture);
                hello.hardcoreCharacter = false;
                hello.roomPasswordHash = roomPwdHash;

                NetDataWriter writer = NetCodec.Encode<MsgHello>(hello);
                if (writer != null && peer != null)
                {
                    peer.Send(writer, 0, DeliveryMethod.ReliableOrdered);
                }
            }
            catch (Exception ex)
            {
                bot.LastNotice = "握手异常: " + ex.Message;
            }
        }

        private static void SendBotModSyncReady(BotSlot bot)
        {
            try
            {
                if (bot == null || bot.ServerPeer == null || bot.ModSyncReadySent) return;
                string appliedHash = "";
                try
                {
                    var modSession = NetModSession.instance;
                    if (modSession != null && !string.IsNullOrEmpty(modSession.hostModSetHash))
                    {
                        appliedHash = modSession.hostModSetHash;
                    }
                }
                catch { }

                var ready = new MsgModSyncReady();
                ready.appliedModSetHash = appliedHash;
                NetDataWriter writer = NetCodec.Encode<MsgModSyncReady>(ready);
                if (writer != null)
                {
                    bot.ServerPeer.Send(writer, 0, DeliveryMethod.ReliableOrdered);
                    bot.ModSyncReadySent = true;
                }
            }
            catch { }
        }

        private static void OnBotNetworkReceive(BotSlot bot, NetPeer peer, NetPacketReader reader)
        {
            if (reader == null) return;
            try
            {
                if (peer != null) bot.ServerPeer = peer;
                if (reader.AvailableBytes < 2) return;

                ushort msgId = (ushort)reader.GetShort();
                if (msgId == (ushort)NetMsgId.Welcome)
                {
                    bot.IsSeated = true;
                    bot.LastNotice = "已入座 (127.0.0.1)";
                    try
                    {
                        if (NetModSession.instance != null && NetModSession.SessionHasMods)
                        {
                            SendBotModSyncReady(bot);
                        }
                    }
                    catch { }
                    return;
                }

                if (msgId == (ushort)NetMsgId.ModManifest)
                {
                    SendBotModSyncReady(bot);
                    return;
                }

                if (msgId == (ushort)NetMsgId.Kick)
                {
                    bot.IsSeated = false;
                    bot.IsDisconnected = true;
                    string summary = "";
                    try
                    {
                        var ilBytes = reader.GetRemainingBytes();
                        summary = ExtractKickReasonSummary(ilBytes);
                    }
                    catch { }
                    bot.LastNotice = !string.IsNullOrEmpty(summary)
                        ? ("被房主踢出: " + summary)
                        : "被房主踢出（可能版本/房满）";
                    return;
                }

                if (msgId == (ushort)NetMsgId.Chat)
                {
                    var ilBytes = reader.GetRemainingBytes();
                    if (ilBytes == null || ilBytes.Length == 0) return;
                    string chatText = ExtractMsgChatText(ilBytes);
                    if (!string.IsNullOrEmpty(chatText) &&
                        chatText.StartsWith(DevNetStressTester.CHAT_PREFIX, StringComparison.Ordinal))
                    {
                        HandleBotChatPacket(bot, chatText);
                    }
                    return;
                }

                if (msgId == ZedDirectNet.MSG_ID)
                {
                    if (NetCodec.IsWorldMessage(ZedDirectNet.MSG_ID))
                    {
                        if (reader.AvailableBytes < 1) return;
                        byte gen = reader.GetByte();
                        byte expectedGen = (byte)(NetworkManager.worldGeneration & 0xFF);
                        if (!NetworkManager.worldMessagesAllowed || gen != expectedGen) return;
                    }

                    var ilPayload = reader.GetRemainingBytes();
                    if (ilPayload == null || ilPayload.Length < 5) return;
                    int len = ilPayload.Length;
                    var buf = new byte[len];
                    for (int i = 0; i < len; i++) buf[i] = ilPayload[i];
                    HandleBotDirectPacket(bot, buf, len);
                }
            }
            catch (Exception ex)
            {
                bot.LastNotice = "收包异常: " + ex.Message;
            }
            finally
            {
                try { reader.Recycle(); } catch { }
            }
        }

        private static void HandleBotChatPacket(BotSlot bot, string raw)
        {
            string body = raw.Substring(DevNetStressTester.CHAT_PREFIX.Length);
            string[] parts = body.Split('~');
            if (parts.Length < 2) return;

            string cmd = parts[0];
            if (string.Equals(cmd, "D", StringComparison.Ordinal) && parts.Length >= 4)
            {
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int runId);
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seq);
                bool valid = raw.Length >= 150 && raw.Length <= 200;
                RecordBotSample(bot, runId, seq, raw.Length, valid, useChatReply: true);
            }
            else if (string.Equals(cmd, "P", StringComparison.Ordinal) && parts.Length >= 3)
            {
                string reply = $"{DevNetStressTester.CHAT_PREFIX}R~{parts[1]}~{parts[2]}~{raw.Length}~{bot.BotIndex}";
                SendBotChat(bot, reply);
            }
        }

        private static void HandleBotDirectPacket(BotSlot bot, byte[] buf, int len)
        {
            byte op = buf[0];
            if (op == DevNetStressTester.OP_DATA && len >= 17)
            {
                int runId = DevNetStressTester.ReadInt32(buf, 1);
                int seq = DevNetStressTester.ReadInt32(buf, 5);
                int dataLen = DevNetStressTester.ReadInt32(buf, 9);
                uint expectedSig = DevNetStressTester.ReadUInt32(buf, 13);

                bool ok = dataLen > 0 && len == 17 + dataLen;
                if (ok)
                {
                    byte firstExpected = (byte)((0 * 131 + 17) & 0xFF);
                    int lastIdx = dataLen - 1;
                    byte lastExpected = (byte)((lastIdx * 131 + 17) & 0xFF);
                    int midIdx = dataLen >> 1;
                    byte midExpected = (byte)((midIdx * 131 + 17) & 0xFF);
                    if (buf[17] != firstExpected || buf[17 + lastIdx] != lastExpected || buf[17 + midIdx] != midExpected) ok = false;
                    if (expectedSig == 0u && runId == 0 && seq == 0) ok = false;
                }

                RecordBotSample(bot, runId, seq, len, ok, useChatReply: false);
                return;
            }

            if (op == DevNetStressTester.OP_PING && len >= 17)
            {
                int pingId = DevNetStressTester.ReadInt32(buf, 1);
                long sentMs = DevNetStressTester.ReadInt64(buf, 5);
                int declaredLen = DevNetStressTester.ReadInt32(buf, 13);
                int verifiedLen = (len == 17 + declaredLen) ? declaredLen : -len;

                byte[] pong = new byte[21];
                pong[0] = DevNetStressTester.OP_PONG;
                DevNetStressTester.WriteInt32(pong, 1, pingId);
                DevNetStressTester.WriteInt64(pong, 5, sentMs);
                DevNetStressTester.WriteInt32(pong, 13, verifiedLen);
                DevNetStressTester.WriteInt32(pong, 17, bot.BotIndex);
                SendBotDirect(bot, pong, pong.Length, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);
                return;
            }

            if (op == DevNetStressTester.OP_CH0_PROBE && len >= 13)
            {
                byte[] ack = new byte[13];
                ack[0] = DevNetStressTester.OP_CH0_PROBE_ACK;
                Buffer.BlockCopy(buf, 1, ack, 1, 12);
                SendBotDirect(bot, ack, ack.Length, DeliveryMethod.ReliableOrdered, 0);
            }
        }

        private static void RecordBotSample(BotSlot bot, int runId, int seq, int byteLen, bool valid, bool useChatReply)
        {
            if (bot.RunId != runId)
            {
                bot.RunId = runId;
                bot.RxCount = 0;
                bot.CorruptCount = 0;
                bot.RxBytes = 0;
                bot.LastSeq = 0;
                bot.PendingAckPackets = 0;
                bot.NextAckAt = Time.unscaledTime + 0.12f;
            }

            bot.RxCount++;
            if (!valid) bot.CorruptCount++;
            bot.RxBytes += byteLen;
            if (seq > bot.LastSeq) bot.LastSeq = seq;
            bot.UseChatReply = useChatReply;
            bot.PendingAckPackets++;

            if (bot.PendingAckPackets >= 20)
            {
                FlushBotAck(bot);
            }
        }

        private static void FlushBotAck(BotSlot bot)
        {
            bot.PendingAckPackets = 0;
            bot.NextAckAt = Time.unscaledTime + 0.25f;
            int fpsX10 = Mathf.RoundToInt(DevNetStressTester.LiveFps * 10f);

            if (bot.UseChatReply)
            {
                string msg = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}A~{1}~{2}~{3}~{4}~{5}~{6}",
                    DevNetStressTester.CHAT_PREFIX,
                    bot.RunId,
                    bot.RxCount,
                    bot.CorruptCount,
                    bot.RxBytes,
                    bot.LastSeq,
                    fpsX10);
                SendBotChat(bot, msg);
                return;
            }

            byte[] ack = new byte[29];
            ack[0] = DevNetStressTester.OP_ACK;
            DevNetStressTester.WriteInt32(ack, 1, bot.RunId);
            DevNetStressTester.WriteInt32(ack, 5, bot.RxCount);
            DevNetStressTester.WriteInt32(ack, 9, bot.CorruptCount);
            DevNetStressTester.WriteInt64(ack, 13, bot.RxBytes);
            DevNetStressTester.WriteInt32(ack, 21, bot.LastSeq);
            DevNetStressTester.WriteInt32(ack, 25, fpsX10);
            SendBotDirect(bot, ack, ack.Length, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);
        }

        private static void SendBotChat(BotSlot bot, string text)
        {
            try
            {
                if (bot.ServerPeer == null || string.IsNullOrEmpty(text)) return;
                var msg = new MsgChat();
                msg.senderId = bot.BotIndex;
                msg.senderName = bot.Name;
                msg.text = text;
                var writer = NetCodec.Encode<MsgChat>(msg);
                if (writer != null)
                {
                    bot.ServerPeer.Send(writer, 0, DeliveryMethod.ReliableOrdered);
                }
            }
            catch { }
        }

        private static void SendBotDirect(BotSlot bot, byte[] payload, int length, DeliveryMethod delivery, byte channel)
        {
            try
            {
                if (bot.ServerPeer == null || payload == null || length <= 0) return;
                bool needsWorldGen = NetCodec.IsWorldMessage(ZedDirectNet.MSG_ID);
                if (needsWorldGen && !NetworkManager.worldMessagesAllowed) return;

                int hdr = needsWorldGen ? 3 : 2;
                var frame = new Il2CppStructArray<byte>(hdr + length);
                frame[0] = (byte)(ZedDirectNet.MSG_ID & 0xFF);
                frame[1] = (byte)((ZedDirectNet.MSG_ID >> 8) & 0xFF);
                if (needsWorldGen)
                {
                    frame[2] = (byte)(NetworkManager.worldGeneration & 0xFF);
                }
                for (int i = 0; i < length; i++) frame[hdr + i] = payload[i];

                bot.ServerPeer.Send(frame, 0, frame.Length, channel, delivery);
            }
            catch { }
        }

        /// <summary>
        /// 轻量 ProtoBuf 解析提取 MsgChat.text (Field 3, wire type 2)。
        /// </summary>
        private static string ExtractMsgChatText(Il2CppStructArray<byte> raw)
        {
            string text = "";
            WalkProtoFields(raw, null, (field, offset, len) =>
            {
                if (field == 3 && string.IsNullOrEmpty(text))
                {
                    text = ReadProtoUtf8(raw, offset, len);
                }
            });
            return text;
        }

        /// <summary>
        /// 轻量 ProtoBuf 解析提取 MsgKick 摘要（Field 1 reasonCode, Field 2 detail）。
        /// </summary>
        private static string ExtractKickReasonSummary(Il2CppStructArray<byte> raw)
        {
            bool hasReason = false;
            int reasonCode = 0;
            string detail = "";
            WalkProtoFields(
                raw,
                (field, val) =>
                {
                    if (field == 1)
                    {
                        hasReason = true;
                        reasonCode = (int)val;
                    }
                },
                (field, offset, len) =>
                {
                    if (field == 2 && string.IsNullOrEmpty(detail))
                    {
                        detail = ReadProtoUtf8(raw, offset, len);
                    }
                });
            if (!hasReason && string.IsNullOrEmpty(detail)) return "";
            string reasonName = hasReason ? ((NetKickReason)reasonCode).ToString() : "Kick";
            return string.IsNullOrEmpty(detail) ? reasonName : (reasonName + " (" + detail + ")");
        }

        private static string ReadProtoUtf8(Il2CppStructArray<byte> raw, int offset, int len)
        {
            if (len <= 0) return "";
            var managed = new byte[len];
            for (int i = 0; i < len; i++) managed[i] = raw[offset + i];
            return Encoding.UTF8.GetString(managed);
        }

        private static void WalkProtoFields(
            Il2CppStructArray<byte> raw,
            Action<int, ulong> onVarint,
            Action<int, int, int> onBytes)
        {
            if (raw == null || raw.Length == 0) return;
            int n = raw.Length;
            int pos = 0;
            while (pos < n)
            {
                if (!TryReadVarint(raw, ref pos, out ulong key)) break;
                int field = (int)(key >> 3);
                int wire = (int)(key & 0x07);

                if (wire == 0)
                {
                    if (!TryReadVarint(raw, ref pos, out ulong val)) break;
                    onVarint?.Invoke(field, val);
                }
                else if (wire == 2)
                {
                    if (!TryReadVarint(raw, ref pos, out ulong slen)) break;
                    int len = (int)slen;
                    if (len < 0 || pos + len > n) break;
                    onBytes?.Invoke(field, pos, len);
                    pos += len;
                }
                else if (wire == 5)
                {
                    pos += 4;
                }
                else if (wire == 1)
                {
                    pos += 8;
                }
                else
                {
                    break;
                }
            }
        }

        private static bool TryReadVarint(Il2CppStructArray<byte> raw, ref int pos, out ulong val)
        {
            val = 0;
            int shift = 0;
            while (pos < raw.Length && shift < 64)
            {
                byte b = raw[pos++];
                val |= ((ulong)(b & 0x7F)) << shift;
                if ((b & 0x80) == 0) return true;
                shift += 7;
            }
            return false;
        }
    }
}
