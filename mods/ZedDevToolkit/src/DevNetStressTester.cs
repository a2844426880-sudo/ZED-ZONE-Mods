using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using LiteNetLib;
using UnityEngine;
using ZedZone.Net;

namespace ZedDevToolkit
{
    /// <summary>
    /// 静默吞掉压测专用聊天消息 (__ZEDNETTEST__:)，避免污染聊天框与头顶气泡。
    /// 严禁挂钩 NetChatSync.OnClientReceive（首 6 字节含短跳转会触发 Dobby 重定位闪退）。
    /// </summary>
    internal static class DevNetStressChatPatches
    {
        [HarmonyPatch(typeof(NetChatSync), nameof(NetChatSync.Append))]
        [HarmonyPrefix]
        public static bool OnChatAppendPrefix(int __0, string __1, string __2)
        {
            try
            {
                if (!string.IsNullOrEmpty(__2) &&
                    __2.StartsWith(DevNetStressTester.CHAT_PREFIX, StringComparison.Ordinal))
                {
                    if (!NetworkManager.isHost && __0 != ZedDirectNet.GetLocalPlayerId())
                    {
                        DevNetStressTester.OnReceiveChatPacket(__0, __2);
                    }
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(NetChatSync), nameof(NetChatSync.ShowSpeechBubble))]
        [HarmonyPrefix]
        public static bool OnChatSpeechBubblePrefix(int __0, string __1)
        {
            try
            {
                if (!string.IsNullOrEmpty(__1) &&
                    __1.StartsWith(DevNetStressTester.CHAT_PREFIX, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(NetChatSync), nameof(NetChatSync.OnHostReceive))]
        [HarmonyPrefix]
        public static bool OnChatHostReceivePrefix(MsgChat __0, NetPeer __1)
        {
            try
            {
                if (__0 != null && !string.IsNullOrEmpty(__0.text) &&
                    __0.text.StartsWith(DevNetStressTester.CHAT_PREFIX, StringComparison.Ordinal))
                {
                    int senderPid = __0.senderId;
                    var nm = NetworkManager.instance;
                    if (__1 != null && nm != null)
                    {
                        int mapped = nm.GetPeerPlayerId(__1);
                        if (mapped >= 0) senderPid = mapped;
                    }
                    DevNetStressTester.OnReceiveChatPacket(senderPid, __0.text);
                    return false;
                }
            }
            catch { }
            return true;
        }
    }

    internal static class DevNetStressTester
    {
        internal const string CHAT_PREFIX = "__ZEDNETTEST__:";
        private const int MAX_CHAT_LEN = 192;

        // 二进制专线 OpCode
        internal const byte OP_DATA = 1;
        internal const byte OP_ACK = 2;
        internal const byte OP_PING = 3;
        internal const byte OP_PONG = 4;
        internal const byte OP_CH0_PROBE = 5;
        internal const byte OP_CH0_PROBE_ACK = 6;

        internal enum TransportMode
        {
            Chat192 = 0,
            DirectCh4Ordered = 1,
            DirectCh4Unordered = 2,
            DirectCh0Ordered = 3
        }

        internal enum TestPhase
        {
            Idle = 0,
            ManualRunning = 1,
            LadderRunning = 2,
            LadderCooldown = 3,
            CompareChat = 4,
            CompareWait = 5,
            CompareDirect = 6,
            CompareFinishWait = 7
        }

        internal sealed class LadderStepRecord
        {
            public int TargetPps;
            public string ModeLabel;
            public int PayloadBytes;
            public int SentCount;
            public int AckRxCount;
            public int CorruptCount;
            public long AckRxBytes;
            public float DurationSec;
            public int PeakCh0Queue;
            public int PeakCh4Queue;
            public int PeakCh0RttMs;
            public float MinFps;
            public float MaxFrameMs;
            public string Verdict; // 绿灯安全 / 黄灯预警 / 红灯熔断
            public string Note;
        }

        private sealed class PeerRxState
        {
            public int RunId;
            public int RxCount;
            public int CorruptCount;
            public long RxBytes;
            public int LastSeq;
            public bool UseChatReply;
            public float NextAckAt;
            public int PendingAckPackets;
        }

        private sealed class PeerAckSnapshot
        {
            public int RxCount;
            public int CorruptCount;
            public long RxBytes;
        }

        // 选项表
        internal static readonly int[] PayloadSizeOptions = { 128, 1024, 4096, 16384, 65536 };
        internal static readonly int[] RatePpsOptions = { 10, 30, 60, 120, 240, 500, 1000 };
        internal static readonly string[] NetSimNames = { "本地直连 (0ms/0%)", "跨城直连 (55ms/1%)", "官服中继 (120ms/3%)", "恶劣弱网 (185ms/6%)" };
        private static readonly int[] NetSimLoss = { 0, 1, 3, 6 };
        private static readonly int[] NetSimMinMs = { 0, 40, 100, 150 };
        private static readonly int[] NetSimMaxMs = { 0, 70, 140, 220 };

        private static readonly int[] LadderRatesSmall = { 20, 50, 100, 200, 350, 500 };
        private static readonly int[] LadderRatesLarge = { 10, 25, 50, 100, 180, 300 };

        // UI 配置项
        internal static TransportMode SelectedMode = TransportMode.DirectCh4Ordered;
        internal static int SelectedSizeIdx = 2; // 默认 4096B
        internal static int SelectedRateIdx = 2; // 默认 60 包/秒
        internal static int SelectedNetSimIdx = 0;

        // 实时状态与监控
        internal static TestPhase Phase { get; private set; } = TestPhase.Idle;
        internal static string StatusBanner { get; private set; } = "待命：连接好友后即可先点「一键双路连通自检」验证通道";
        internal static string LastSelfCheckChat { get; private set; } = "未测试";
        internal static string LastSelfCheckDirect { get; private set; } = "未测试";
        internal static string LastCompareSummary { get; private set; } = "尚未执行 150KB 痛车双路对比";
        internal static string LastReportPath { get; private set; } = "";

        internal static int LiveCh0Queue { get; private set; }
        internal static int LiveCh4Queue { get; private set; }
        internal static int LiveCh4UnordQueue { get; private set; }
        internal static int LivePeerPingMs { get; private set; }
        internal static int LiveCh0RttMs { get; private set; }
        internal static int LiveEchoRttMs { get; private set; }
        internal static int LiveMtu { get; private set; }
        internal static float LiveTxKbps { get; private set; }
        internal static float LiveRxKbps { get; private set; }
        internal static long LivePacketLossPct { get; private set; }
        internal static float LiveFps { get; private set; } = 60f;

        // 活跃测试统计（给面板实时展示）
        internal static int ActiveRunSentCount { get; private set; }
        internal static int ActiveRunTargetPeers { get; private set; } = 1;
        internal static long ActiveRunSentBytes { get; private set; }
        internal static int ActiveRunAckRxCount { get; private set; }
        internal static int ActiveRunCorruptCount { get; private set; }
        internal static long ActiveRunAckRxBytes { get; private set; }
        internal static int ActiveRunPeakCh0Queue { get; private set; }
        internal static int ActiveRunPeakCh4Queue { get; private set; }
        internal static int ActiveRunPeakCh0RttMs { get; private set; }
        internal static float ActiveRunMinFps { get; private set; } = 999f;
        internal static float ActiveRunMaxFrameMs { get; private set; }
        internal static int ActiveRunPeerFpsX10 { get; private set; }

        internal static readonly List<LadderStepRecord> LastLadderRecords = new List<LadderStepRecord>(8);
        internal static string LastLadderConclusion { get; private set; } = "尚未执行全自动阶梯摸底";

        // 内部调度变量
        private static bool _initialized;
        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static int _runSeq = 100;
        private static int _activeRunId;
        private static int _activeTxSeq;
        private static float _tokenBucket;
        private static float _phaseStartedAt;
        private static int _activeTargetPps;
        private static int _activePayloadBytes;
        private static TransportMode _activeMode;

        // 阶梯测试状态
        private static int[] _ladderPlan;
        private static int _ladderIdx;
        private static int _tripCh0HighCount;
        private static int _tripRttHighCount;
        private static float _tripLowFpsAccum;

        // 150KB 痛车双路对比状态
        private const int COMPARE_TOTAL_BYTES = 150 * 1024;
        private const int COMPARE_CHAT_CHUNKS = 1403; // 150KB 转文字膨胀后按 <=192 字符切片数
        private const int COMPARE_DIRECT_CHUNK_BYTES = 4096;
        private const int COMPARE_DIRECT_CHUNKS = (COMPARE_TOTAL_BYTES + COMPARE_DIRECT_CHUNK_BYTES - 1) / COMPARE_DIRECT_CHUNK_BYTES; // 38
        private static int _compareChatRunId;
        private static int _compareDirectRunId;
        private static int _compareTargetPeers = 1;
        private static int _compareChatSent;
        private static int _compareDirectSent;
        private static float _compareChatDuration;
        private static float _compareDirectStartedAt;
        private static int _compareChatAckRx;
        private static int _compareChatPeakCh0;
        private static int _compareChatPeakRtt;
        private static float _compareChatMinFps;

        // 连通自检
        private static int _pingSeq = 1;
        private static long _selfCheckChatSentMs;
        private static long _selfCheckDirectSentMs;
        private static int _selfCheckChatPingId;
        private static int _selfCheckDirectPingId;
        private static bool _selfCheckChatDone;
        private static bool _selfCheckDirectDone;

        // 探针与采样
        private static float _nextProbeAt;
        private static float _nextFastSampleAt;
        private static long _lastStatTxBytes;
        private static long _lastStatRxBytes;
        private static float _lastStatTime;
        private static int _fpsFrames;
        private static float _fpsWindowStart;

        // Echo 委托保活
        private static NetworkManager _subscribedNm;
        private static Action<int, int> _managedEchoRef;
        private static Il2CppSystem.Action<int, int> _il2cppEchoRef;

        // 复用收发缓存与对端状态
        private static byte[] _txFrameBuf = new byte[65600];
        private static int _cachedPatternLen = -1;
        private static uint _cachedPatternHash;
        private static readonly string _chatPad96 = new string('x', 96);
        private static readonly Dictionary<int, PeerRxState> _rxByPeer = new Dictionary<int, PeerRxState>(8);
        private static readonly Dictionary<int, PeerAckSnapshot> _ackByPeer = new Dictionary<int, PeerAckSnapshot>(8);

        internal static void Initialize()
        {
            if (_initialized) return;
            _initialized = true;
            ZedDirectNet.SetReceiveCallback(OnReceiveDirectPacket);
            ZedDirectNet.EnsureRegistered();
            _fpsWindowStart = Time.unscaledTime;
            _lastStatTime = Time.unscaledTime;
        }

        internal static void Shutdown()
        {
            StopCurrentTest("组件已卸载");
            DevLoopbackBot.StopAllBots();
            ResetNetSim();
            UnsubscribeEcho();
            _rxByPeer.Clear();
            _ackByPeer.Clear();
            _initialized = false;
        }

        internal static string GetModeDisplayName(TransportMode m)
        {
            switch (m)
            {
                case TransportMode.Chat192: return "原版聊天通道 (192字)";
                case TransportMode.DirectCh4Ordered: return "4号专线 (有序二进制)";
                case TransportMode.DirectCh4Unordered: return "4号专线 (无序二进制)";
                case TransportMode.DirectCh0Ordered: return "0号主车道 (二进制对照)";
                default: return m.ToString();
            }
        }

        internal static int GetEffectivePayloadBytes(TransportMode mode)
        {
            if (mode == TransportMode.Chat192) return 146; // 约 146 有效字符 / 总长 <= 192 字符
            return PayloadSizeOptions[Mathf.Clamp(SelectedSizeIdx, 0, PayloadSizeOptions.Length - 1)];
        }

        internal static int GetSelectedRatePps()
        {
            return RatePpsOptions[Mathf.Clamp(SelectedRateIdx, 0, RatePpsOptions.Length - 1)];
        }

        internal static void ApplySelectedNetSim(int idx)
        {
            SelectedNetSimIdx = Mathf.Clamp(idx, 0, NetSimNames.Length - 1);
            try
            {
                var nm = NetworkManager.instance;
                if (nm != null)
                {
                    nm.ApplyNetSim(NetSimLoss[SelectedNetSimIdx], NetSimMinMs[SelectedNetSimIdx], NetSimMaxMs[SelectedNetSimIdx]);
                    DevLoopbackBot.SyncNetSimToBots();
                    DevCheatState.Notify("网络模拟已切换: " + NetSimNames[SelectedNetSimIdx]);
                }
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("切换网络模拟失败: " + ex.Message);
            }
        }

        internal static void ResetNetSim()
        {
            SelectedNetSimIdx = 0;
            try
            {
                var nm = NetworkManager.instance;
                if (nm != null) nm.ApplyNetSim(0, 0, 0);
                DevLoopbackBot.SyncNetSimToBots();
            }
            catch { }
        }

        private static int CountRemoteTargets()
        {
            if (!ZedDirectNet.IsOnline()) return 0;
            if (ZedDirectNet.IsClientOnly())
            {
                return ZedDirectNet.GetHostPeer() != null ? 1 : 0;
            }
            try
            {
                var nm = NetworkManager.instance;
                if (nm == null) return 0;
                int count = 0;
                var list = new Il2CppSystem.Collections.Generic.List<NetPeer>(8);
                nm.GetConnectedPeers(list);
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && nm.GetPeerPlayerId(list[i]) >= 0) count++;
                }
                return count;
            }
            catch
            {
                return 0;
            }
        }

        private static bool CheckCanStartTest(out string reason)
        {
            if (!ZedDirectNet.IsOnline())
            {
                reason = "当前未联机：请先开启房主或加入房间后再压测";
                return false;
            }
            if (!ZedDirectNet.IsWorldMessagesReady())
            {
                reason = "世界尚未同步就绪：请先进入游戏大世界后再开始";
                return false;
            }
            if (!ZedDirectNet.EnsureRegistered())
            {
                reason = "4号专线注册失败: " + ZedDirectNet.LastRegisterError;
                return false;
            }
            if (CountRemoteTargets() <= 0)
            {
                reason = ZedDirectNet.IsHost()
                    ? "房间内暂无队友：请先点击左侧「+1虚拟队友」即可单开测试！"
                    : "当前未连上房主或房主无响应";
                return false;
            }
            reason = "";
            return true;
        }

        internal static void RunConnectivitySelfCheck()
        {
            if (!CheckCanStartTest(out string err))
            {
                StatusBanner = err;
                DevCheatState.Notify(err);
                return;
            }

            long nowMs = _clock.ElapsedMilliseconds;
            _selfCheckChatPingId = ++_pingSeq;
            _selfCheckDirectPingId = ++_pingSeq;
            _selfCheckChatSentMs = nowMs;
            _selfCheckDirectSentMs = nowMs;
            _selfCheckChatDone = false;
            _selfCheckDirectDone = false;

            LastSelfCheckChat = "测试中...";
            LastSelfCheckDirect = "测试中...";

            // 1. 发送一条 190 字符的聊天通道验证包
            string hdr = $"{CHAT_PREFIX}P~{_selfCheckChatPingId}~{nowMs}~";
            int need = 190 - hdr.Length;
            string chatPkt = need > 0 ? hdr + BuildChatPad(need) : hdr;
            if (chatPkt.Length > MAX_CHAT_LEN) chatPkt = chatPkt.Substring(0, MAX_CHAT_LEN);
            SendChatRaw(chatPkt);

            // 2. 发送一条 4KB 二进制 4 号专线验证包（故意超过原版 200 字截断 20 倍）
            int pingPayloadBytes = 4096;
            EnsureTxBuffer(17 + pingPayloadBytes);
            _txFrameBuf[0] = OP_PING;
            WriteInt32(_txFrameBuf, 1, _selfCheckDirectPingId);
            WriteInt64(_txFrameBuf, 5, nowMs);
            WriteInt32(_txFrameBuf, 13, pingPayloadBytes);
            for (int i = 0; i < pingPayloadBytes; i++)
            {
                _txFrameBuf[17 + i] = (byte)((i * 31 + _selfCheckDirectPingId) & 0xFF);
            }
            SendDirectFrame(_txFrameBuf, 17 + pingPayloadBytes, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);

            StatusBanner = "已发出双路连通验证包（聊天190字 + 4号专线4KB），等待对端回执...";
        }

        internal static void StartPaintCompareTest()
        {
            if (Phase != TestPhase.Idle)
            {
                DevCheatState.Notify("已有测试正在运行，请先停止");
                return;
            }
            if (!CheckCanStartTest(out string err))
            {
                StatusBanner = err;
                DevCheatState.Notify(err);
                return;
            }

            ResetActiveCounters();
            _compareChatRunId = ++_runSeq;
            _compareDirectRunId = ++_runSeq;
            _compareTargetPeers = Math.Max(1, CountRemoteTargets());
            _activeRunId = _compareChatRunId;
            _activeTxSeq = 0;
            _compareChatSent = 0;
            _compareDirectSent = 0;
            _compareChatDuration = 0f;
            _compareChatAckRx = 0;
            _compareChatPeakCh0 = 0;
            _compareChatPeakRtt = 0;
            _compareChatMinFps = 999f;

            _activeMode = TransportMode.Chat192;
            _activePayloadBytes = 146;
            _activeTargetPps = 300; // 等效原版每帧5片 (60FPS下约300条/秒)
            _tokenBucket = 0f;
            _phaseStartedAt = Time.unscaledTime;
            Phase = TestPhase.CompareChat;
            LastCompareSummary = "对比第 1/2 阶段运行中：原版聊天传输 150KB 痛车（约 1403 条）...";
            StatusBanner = LastCompareSummary;
        }

        internal static void StartManualStress()
        {
            if (Phase != TestPhase.Idle)
            {
                StopCurrentTest("已手动停止压测");
                return;
            }
            if (!CheckCanStartTest(out string err))
            {
                StatusBanner = err;
                DevCheatState.Notify(err);
                return;
            }

            ResetActiveCounters();
            _activeRunId = ++_runSeq;
            _activeTxSeq = 0;
            _activeMode = SelectedMode;
            _activePayloadBytes = GetEffectivePayloadBytes(_activeMode);
            _activeTargetPps = GetSelectedRatePps();
            _tokenBucket = 0f;
            _phaseStartedAt = Time.unscaledTime;
            Phase = TestPhase.ManualRunning;
            StatusBanner = $"正在手动压测：{GetModeDisplayName(_activeMode)} · {_activePayloadBytes}B · {_activeTargetPps}包/秒（上限60秒，可随时停止）";
        }

        internal static void StartAutoLadderStress()
        {
            if (Phase != TestPhase.Idle)
            {
                DevCheatState.Notify("已有测试正在运行，请先停止");
                return;
            }
            if (!CheckCanStartTest(out string err))
            {
                StatusBanner = err;
                DevCheatState.Notify(err);
                return;
            }

            LastLadderRecords.Clear();
            LastLadderConclusion = "全自动阶梯摸底进行中...";
            _activeMode = SelectedMode;
            _activePayloadBytes = GetEffectivePayloadBytes(_activeMode);
            _ladderPlan = (_activeMode == TransportMode.Chat192 || _activePayloadBytes <= 1024)
                ? LadderRatesSmall
                : LadderRatesLarge;
            _ladderIdx = 0;
            BeginNextLadderStep();
        }

        private static void BeginNextLadderStep()
        {
            ResetActiveCounters();
            _activeRunId = ++_runSeq;
            _activeTxSeq = 0;
            _activeTargetPps = _ladderPlan[_ladderIdx];
            _tokenBucket = 0f;
            _phaseStartedAt = Time.unscaledTime;
            _tripCh0HighCount = 0;
            _tripRttHighCount = 0;
            _tripLowFpsAccum = 0f;
            Phase = TestPhase.LadderRunning;
            StatusBanner = $"阶梯摸底第 {_ladderIdx + 1}/{_ladderPlan.Length} 档：{GetModeDisplayName(_activeMode)} @ {_activeTargetPps} 包/秒 (持续 4 秒)";
        }

        internal static void StopCurrentTest(string reason)
        {
            if (Phase == TestPhase.Idle) return;
            Phase = TestPhase.Idle;
            _tokenBucket = 0f;
            StatusBanner = reason;
        }

        private static void ResetActiveCounters()
        {
            _ackByPeer.Clear();
            ActiveRunSentCount = 0;
            ActiveRunTargetPeers = Math.Max(1, CountRemoteTargets());
            ActiveRunSentBytes = 0;
            ActiveRunAckRxCount = 0;
            ActiveRunCorruptCount = 0;
            ActiveRunAckRxBytes = 0;
            ActiveRunPeakCh0Queue = LiveCh0Queue;
            ActiveRunPeakCh4Queue = LiveCh4Queue;
            ActiveRunPeakCh0RttMs = LiveCh0RttMs;
            ActiveRunMinFps = LiveFps > 1f ? LiveFps : 60f;
            ActiveRunMaxFrameMs = 0f;
            ActiveRunPeerFpsX10 = 0;
        }

        internal static void TickUpdate(bool monitorActive)
        {
            if (!_initialized) Initialize();

            // 无条件轻量保障 4 号专线回调已注册（防止原版 ClearHandlers 后丢失）
            ZedDirectNet.EnsureRegistered();
            EnsureEchoSubscribed();
            DevLoopbackBot.TickUpdate();

            float now = Time.unscaledTime;
            float dt = Time.unscaledDeltaTime;

            // 平滑 FPS 与卡顿帧统计
            _fpsFrames++;
            if (now - _fpsWindowStart >= 0.5f)
            {
                float span = Mathf.Max(0.05f, now - _fpsWindowStart);
                LiveFps = _fpsFrames / span;
                _fpsFrames = 0;
                _fpsWindowStart = now;
            }
            if (Phase != TestPhase.Idle && dt > 0f)
            {
                float frameMs = dt * 1000f;
                if (frameMs > ActiveRunMaxFrameMs) ActiveRunMaxFrameMs = frameMs;
                float instFps = 1f / Mathf.Max(0.001f, dt);
                if (instFps < ActiveRunMinFps) ActiveRunMinFps = instFps;
            }

            // 联网态下才做采样与压测
            bool online = ZedDirectNet.IsOnline();
            if (!online)
            {
                if (Phase != TestPhase.Idle)
                {
                    StopCurrentTest("网络连接已断开，压测自动中止");
                }
                LiveCh0Queue = 0;
                LiveCh4Queue = 0;
                LiveCh4UnordQueue = 0;
                LivePeerPingMs = 0;
                LiveCh0RttMs = 0;
                LiveEchoRttMs = 0;
                LiveTxKbps = 0f;
                LiveRxKbps = 0f;
                return;
            }

            // 连通自检超时判定（3秒）
            if (!string.Equals(LastSelfCheckChat, "测试中...", StringComparison.Ordinal) &&
                !string.Equals(LastSelfCheckDirect, "测试中...", StringComparison.Ordinal))
            {
                // skip
            }
            else
            {
                long elapsedChat = _clock.ElapsedMilliseconds - _selfCheckChatSentMs;
                long elapsedDir = _clock.ElapsedMilliseconds - _selfCheckDirectSentMs;
                if (!_selfCheckChatDone && string.Equals(LastSelfCheckChat, "测试中...", StringComparison.Ordinal) && elapsedChat > 3200)
                {
                    LastSelfCheckChat = "超时(3.2s无回执，确认对方已装同版调试台并进入世界)";
                }
                if (!_selfCheckDirectDone && string.Equals(LastSelfCheckDirect, "测试中...", StringComparison.Ordinal) && elapsedDir > 3200)
                {
                    LastSelfCheckDirect = "超时(3.2s无回执，请检查 4 号专线注册与世界状态)";
                }
            }

            // 0.25s 采样队列水位与发回执
            if (now >= _nextFastSampleAt)
            {
                _nextFastSampleAt = now + 0.25f;
                SampleQueuesAndMetrics();
                FlushPendingRxAcks(now);
            }

            // 0.5s 发一次 0 号主车道探针与吞吐率统计（仅当打开压测页签或运行压测时发送，平时静默）
            if ((monitorActive || Phase != TestPhase.Idle) && now >= _nextProbeAt)
            {
                _nextProbeAt = now + 0.5f;
                SendChannel0Probe();
                SampleThroughput(now);
            }

            // 推进测试状态机
            TickPhaseStateMachine(now, dt);
        }

        private static void SampleQueuesAndMetrics()
        {
            LiveCh0Queue = ZedDirectNet.QueryMaxChannelQueue(0, true);
            LiveCh4Queue = ZedDirectNet.QueryMaxChannelQueue(4, true);
            LiveCh4UnordQueue = ZedDirectNet.QueryMaxChannelQueue(4, false);
            LiveMtu = ZedDirectNet.QueryMinPeerMtu();

            try
            {
                var nm = NetworkManager.instance;
                if (nm != null)
                {
                    if (ZedDirectNet.IsClientOnly())
                    {
                        var hp = ZedDirectNet.GetHostPeer();
                        LivePeerPingMs = hp != null ? hp.Ping : nm.hostPing;
                    }
                    else
                    {
                        var list = new Il2CppSystem.Collections.Generic.List<NetPeer>(8);
                        nm.GetConnectedPeers(list);
                        int maxP = 0;
                        for (int i = 0; i < list.Count; i++)
                        {
                            var p = list[i];
                            if (p != null && nm.GetPeerPlayerId(p) >= 0 && p.Ping > maxP) maxP = p.Ping;
                        }
                        LivePeerPingMs = maxP;
                    }
                }
            }
            catch { }

            if (Phase != TestPhase.Idle)
            {
                if (LiveCh0Queue > ActiveRunPeakCh0Queue) ActiveRunPeakCh0Queue = LiveCh0Queue;
                int ch4Now = Mathf.Max(LiveCh4Queue, LiveCh4UnordQueue);
                if (ch4Now > ActiveRunPeakCh4Queue) ActiveRunPeakCh4Queue = ch4Now;
                int rttNow = Mathf.Max(LiveCh0RttMs, LiveEchoRttMs);
                if (rttNow > ActiveRunPeakCh0RttMs) ActiveRunPeakCh0RttMs = rttNow;
            }
        }

        private static void SampleThroughput(float now)
        {
            try
            {
                var nm = NetworkManager.instance;
                if (nm == null || nm.statistics == null) return;
                long tx = nm.statistics.BytesSent;
                long rx = nm.statistics.BytesReceived;
                LivePacketLossPct = nm.statistics.PacketLossPercent;

                float dt = now - _lastStatTime;
                if (dt >= 0.25f)
                {
                    LiveTxKbps = Mathf.Max(0f, (tx - _lastStatTxBytes) / 1024f / dt);
                    LiveRxKbps = Mathf.Max(0f, (rx - _lastStatRxBytes) / 1024f / dt);
                    _lastStatTxBytes = tx;
                    _lastStatRxBytes = rx;
                    _lastStatTime = now;
                }
            }
            catch { }
        }

        private static void SendChannel0Probe()
        {
            if (!ZedDirectNet.IsWorldMessagesReady() || CountRemoteTargets() <= 0) return;

            // 客机额外触发原生 SendEcho 以便对比原版 0 号车道心跳
            if (ZedDirectNet.IsClientOnly())
            {
                try
                {
                    NetworkManager.instance?.SendEcho();
                }
                catch { }
            }

            long nowMs = _clock.ElapsedMilliseconds;
            EnsureTxBuffer(16);
            _txFrameBuf[0] = OP_CH0_PROBE;
            WriteInt32(_txFrameBuf, 1, ++_pingSeq);
            WriteInt64(_txFrameBuf, 5, nowMs);
            SendDirectFrame(_txFrameBuf, 13, DeliveryMethod.ReliableOrdered, 0);
        }

        private static void TickPhaseStateMachine(float now, float dt)
        {
            if (Phase == TestPhase.Idle) return;

            // 若对端全退了立即保护中止
            if (CountRemoteTargets() <= 0)
            {
                StopCurrentTest("对端已离开房间，压测自动结束");
                return;
            }

            float elapsed = now - _phaseStartedAt;

            if (Phase == TestPhase.ManualRunning)
            {
                if (elapsed >= 60f)
                {
                    StopCurrentTest($"手动压测已跑满 60s（发 {ActiveRunSentCount} 包 / 实收 {ActiveRunAckRxCount} 包）");
                    return;
                }
                PumpTraffic(dt, int.MaxValue);
                return;
            }

            if (Phase == TestPhase.LadderRunning)
            {
                // 熔断守卫：避免把房主打掉线 (15s 超时)
                if (LiveCh0Queue > 450) _tripCh0HighCount++;
                else _tripCh0HighCount = 0;

                int rttNow = Mathf.Max(LiveCh0RttMs, LiveEchoRttMs);
                if (rttNow > 1500) _tripRttHighCount++;
                else _tripRttHighCount = 0;

                if (LiveFps < 10f) _tripLowFpsAccum += dt;
                else _tripLowFpsAccum = 0f;

                string tripReason = null;
                if (_tripCh0HighCount >= 40) tripReason = $"0号主车道积压超标 ({LiveCh0Queue} 包)";
                else if (_tripRttHighCount >= 60) tripReason = $"0号主车道延迟超 1500ms ({rttNow} ms)";
                else if (_tripLowFpsAccum >= 1.5f) tripReason = $"本机帧率跌破 10 FPS ({LiveFps:F1})";

                if (tripReason != null)
                {
                    RecordCurrentLadderStep(elapsed, forcedTrip: true, tripReason: tripReason);
                    FinalizeLadderSummary("触发防炸服安全熔断：" + tripReason);
                    return;
                }

                if (elapsed >= 4.0f)
                {
                    Phase = TestPhase.LadderCooldown;
                    _phaseStartedAt = now;
                    StatusBanner = $"阶梯第 {_ladderIdx + 1}/{_ladderPlan.Length} 档发送完毕，等待 1.5s 尾部回执与恢复...";
                    return;
                }

                PumpTraffic(dt, int.MaxValue);
                return;
            }

            if (Phase == TestPhase.LadderCooldown)
            {
                if (elapsed >= 1.5f)
                {
                    RecordCurrentLadderStep(4.0f, forcedTrip: false, tripReason: "");
                    _ladderIdx++;
                    if (_ladderIdx < _ladderPlan.Length)
                    {
                        BeginNextLadderStep();
                    }
                    else
                    {
                        FinalizeLadderSummary("全部阶梯摸底完成！");
                    }
                }
                return;
            }

            // 150KB 痛车对比状态机
            if (Phase == TestPhase.CompareChat)
            {
                int remain = COMPARE_CHAT_CHUNKS - _compareChatSent;
                if (remain <= 0)
                {
                    _compareChatDuration = elapsed;
                    _compareChatAckRx = ActiveRunAckRxCount;
                    _compareChatPeakCh0 = ActiveRunPeakCh0Queue;
                    _compareChatPeakRtt = ActiveRunPeakCh0RttMs;
                    _compareChatMinFps = ActiveRunMinFps;

                    Phase = TestPhase.CompareWait;
                    _phaseStartedAt = now;
                    LastCompareSummary = $"阶段1完成：聊天发完 {COMPARE_CHAT_CHUNKS} 条耗时 {elapsed:F2}s (Ch0积压峰值 {_compareChatPeakCh0})，冷却等待 2.2s...";
                    StatusBanner = LastCompareSummary;
                    return;
                }
                int sent = PumpTraffic(dt, remain);
                _compareChatSent += sent;
                return;
            }

            if (Phase == TestPhase.CompareWait)
            {
                if (elapsed >= 2.5f)
                {
                    _compareChatAckRx = Mathf.Max(_compareChatAckRx, ActiveRunAckRxCount);
                    _compareChatPeakCh0 = Mathf.Max(_compareChatPeakCh0, ActiveRunPeakCh0Queue);
                    _compareChatPeakRtt = Mathf.Max(_compareChatPeakRtt, ActiveRunPeakCh0RttMs);

                    ResetActiveCounters();
                    _activeRunId = _compareDirectRunId;
                    _activeTxSeq = 0;
                    _activeMode = TransportMode.DirectCh4Ordered;
                    _activePayloadBytes = COMPARE_DIRECT_CHUNK_BYTES;
                    _activeTargetPps = 240; // 每帧约 4 包 4KB
                    _tokenBucket = 0f;
                    _phaseStartedAt = now;
                    _compareDirectStartedAt = now;
                    Phase = TestPhase.CompareDirect;
                    LastCompareSummary = $"对比第 2/2 阶段：4号专线发送 150KB (仅需 {COMPARE_DIRECT_CHUNKS} 包 x 4KB)...";
                    StatusBanner = LastCompareSummary;
                }
                return;
            }

            if (Phase == TestPhase.CompareDirect)
            {
                int remain = COMPARE_DIRECT_CHUNKS - _compareDirectSent;
                if (remain <= 0)
                {
                    Phase = TestPhase.CompareFinishWait;
                    _phaseStartedAt = now;
                    return;
                }
                int sent = PumpTraffic(dt, remain);
                _compareDirectSent += sent;
                return;
            }

            if (Phase == TestPhase.CompareFinishWait)
            {
                int expectedDirectTotal = COMPARE_DIRECT_CHUNKS * _compareTargetPeers;
                int expectedChatTotal = COMPARE_CHAT_CHUNKS * _compareTargetPeers;
                if (elapsed >= 1.5f || ActiveRunAckRxCount >= expectedDirectTotal)
                {
                    float dirTime = Mathf.Max(0.02f, now - _compareDirectStartedAt);
                    float dirMinFps = ActiveRunMinFps > 900f ? LiveFps : ActiveRunMinFps;
                    float chatMinFps = _compareChatMinFps > 900f ? LiveFps : _compareChatMinFps;
                    LastCompareSummary =
                        $"聊天({COMPARE_CHAT_CHUNKS}条x{_compareTargetPeers}人): {_compareChatDuration:F2}s | Ch0积压={_compareChatPeakCh0} | RTT={_compareChatPeakRtt}ms | 最低FPS={chatMinFps:F0} | 收={_compareChatAckRx}/{expectedChatTotal}\n" +
                        $"4号专线({COMPARE_DIRECT_CHUNKS}包x{_compareTargetPeers}人): {dirTime:F2}s | Ch0积压={ActiveRunPeakCh0Queue} | RTT={ActiveRunPeakCh0RttMs}ms | 最低FPS={dirMinFps:F0} | 收={ActiveRunAckRxCount}/{expectedDirectTotal}";
                    StatusBanner = "150KB 痛车双路对比完成！请查看右侧对比结果";
                    Phase = TestPhase.Idle;
                    ExportReportToDisk("150KB痛车双路对比");
                }
            }
        }

        private static int PumpTraffic(float dt, int maxPacketsLimit)
        {
            _tokenBucket += dt * _activeTargetPps;
            int toSend = Mathf.FloorToInt(_tokenBucket);
            if (toSend <= 0) return 0;

            // 单帧封顶 64 包，防止帧时间抖动瞬间发爆拖垮渲染
            if (toSend > 64) toSend = 64;
            if (toSend > maxPacketsLimit) toSend = maxPacketsLimit;
            _tokenBucket -= toSend;

            int sentNow = 0;
            for (int i = 0; i < toSend; i++)
            {
                _activeTxSeq++;
                if (_activeMode == TransportMode.Chat192)
                {
                    if (!SendChatStressPacket(_activeRunId, _activeTxSeq)) break;
                    ActiveRunSentCount++;
                    ActiveRunSentBytes += 190;
                    sentNow++;
                }
                else
                {
                    DeliveryMethod dm = _activeMode == TransportMode.DirectCh4Unordered
                        ? DeliveryMethod.ReliableUnordered
                        : DeliveryMethod.ReliableOrdered;
                    byte ch = _activeMode == TransportMode.DirectCh0Ordered
                        ? (byte)0
                        : ZedDirectNet.DEFAULT_CHANNEL;

                    if (!SendDirectStressPacket(_activeRunId, _activeTxSeq, _activePayloadBytes, dm, ch)) break;
                    ActiveRunSentCount++;
                    ActiveRunSentBytes += _activePayloadBytes;
                    sentNow++;
                }
            }
            return sentNow;
        }

        private static void RecordCurrentLadderStep(float durationSec, bool forcedTrip, string tripReason)
        {
            float expectedTotal = Mathf.Max(1f, ActiveRunSentCount * (float)Math.Max(1, ActiveRunTargetPeers));
            float rxRatio = ActiveRunSentCount > 0 ? (ActiveRunAckRxCount / expectedTotal) : 1f;
            string verdict;
            string note;
            if (forcedTrip)
            {
                verdict = "红灯熔断";
                note = tripReason;
            }
            else if (ActiveRunCorruptCount > 0)
            {
                verdict = "红灯异常";
                note = $"存在 {ActiveRunCorruptCount} 包数据校验失败";
            }
            else if (ActiveRunPeakCh0Queue > 150 || ActiveRunPeakCh0RttMs > 450 || rxRatio < 0.85f || ActiveRunMinFps < 20f)
            {
                verdict = "黄灯预警";
                note = $"Ch0峰值积压={ActiveRunPeakCh0Queue}, 峰值RTT={ActiveRunPeakCh0RttMs}ms, 回执率={(rxRatio * 100f):F0}%";
            }
            else
            {
                verdict = "绿灯安全";
                note = "主车道与帧率均平稳";
            }

            LastLadderRecords.Add(new LadderStepRecord
            {
                TargetPps = _activeTargetPps,
                ModeLabel = GetModeDisplayName(_activeMode),
                PayloadBytes = _activePayloadBytes,
                SentCount = ActiveRunSentCount,
                AckRxCount = ActiveRunAckRxCount,
                CorruptCount = ActiveRunCorruptCount,
                AckRxBytes = ActiveRunAckRxBytes,
                DurationSec = durationSec,
                PeakCh0Queue = ActiveRunPeakCh0Queue,
                PeakCh4Queue = ActiveRunPeakCh4Queue,
                PeakCh0RttMs = ActiveRunPeakCh0RttMs,
                MinFps = ActiveRunMinFps > 900f ? LiveFps : ActiveRunMinFps,
                MaxFrameMs = ActiveRunMaxFrameMs,
                Verdict = verdict,
                Note = note
            });
        }

        private static void FinalizeLadderSummary(string head)
        {
            Phase = TestPhase.Idle;
            int maxSafePps = 0;
            float maxSafeKbps = 0f;
            int firstWarnPps = 0;

            for (int i = 0; i < LastLadderRecords.Count; i++)
            {
                var r = LastLadderRecords[i];
                float effKbps = r.DurationSec > 0.1f ? (r.AckRxBytes / 1024f / r.DurationSec) : 0f;
                if (string.Equals(r.Verdict, "绿灯安全", StringComparison.Ordinal))
                {
                    maxSafePps = r.TargetPps;
                    if (effKbps > maxSafeKbps) maxSafeKbps = effKbps;
                }
                else if (firstWarnPps == 0)
                {
                    firstWarnPps = r.TargetPps;
                }
            }

            LastLadderConclusion = maxSafePps > 0
                ? $"安全绿灯上限: {maxSafePps} 包/秒 (有效实收 ~{maxSafeKbps:F1} KB/s)" +
                  (firstWarnPps > 0 ? $" | 开始预警/过载: {firstWarnPps} 包/秒" : " | 全程绿灯无压力")
                : "最低档即触发预警/熔断，建议降低单包大小或发包速率";

            StatusBanner = head + " | " + LastLadderConclusion;
            ExportReportToDisk("全自动阶梯摸底");
        }

        private static bool SendChatStressPacket(int runId, int seq)
        {
            string head = $"{CHAT_PREFIX}D~{runId}~{seq}~";
            int padLen = Mathf.Clamp(180 - head.Length, 16, 160);
            string body = head + BuildChatPad(padLen);
            if (body.Length > MAX_CHAT_LEN) body = body.Substring(0, MAX_CHAT_LEN);
            return SendChatRaw(body);
        }

        private static bool SendChatRaw(string fullText)
        {
            try
            {
                var ncs = NetChatSync.instance;
                if (ncs == null) return false;
                ncs.SendChat(fullText);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool SendDirectStressPacket(int runId, int seq, int dataLen, DeliveryMethod delivery, byte channel)
        {
            EnsureTxBuffer(17 + dataLen);
            if (_cachedPatternLen != dataLen)
            {
                uint h = 2166136261u;
                for (int i = 0; i < dataLen; i++)
                {
                    byte b = (byte)((i * 131 + 17) & 0xFF);
                    _txFrameBuf[17 + i] = b;
                    h ^= b;
                    h *= 16777619u;
                }
                _cachedPatternLen = dataLen;
                _cachedPatternHash = h;
            }

            _txFrameBuf[0] = OP_DATA;
            WriteInt32(_txFrameBuf, 1, runId);
            WriteInt32(_txFrameBuf, 5, seq);
            WriteInt32(_txFrameBuf, 9, dataLen);
            WriteUInt32(_txFrameBuf, 13, _cachedPatternHash ^ (uint)(runId * 16777619 ^ seq));

            return SendDirectFrame(_txFrameBuf, 17 + dataLen, delivery, channel);
        }

        private static bool SendDirectFrame(byte[] payload, int length, DeliveryMethod delivery, byte channel)
        {
            if (ZedDirectNet.IsClientOnly())
            {
                return ZedDirectNet.SendToHost(payload, length, delivery, channel);
            }
            if (ZedDirectNet.IsHost())
            {
                return ZedDirectNet.BroadcastToJoined(payload, length, null, delivery, channel) > 0;
            }
            return false;
        }

        // ==================== 收包与自动回执处理 ====================

        internal static void OnReceiveChatPacket(int senderPid, string raw)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith(CHAT_PREFIX, StringComparison.Ordinal)) return;
            string body = raw.Substring(CHAT_PREFIX.Length);
            string[] parts = body.Split('~');
            if (parts.Length < 2) return;

            string cmd = parts[0];
            if (string.Equals(cmd, "D", StringComparison.Ordinal) && parts.Length >= 4)
            {
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int runId);
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int seq);
                bool valid = raw.Length >= 150 && raw.Length <= 200;
                RecordIncomingDataSample(senderPid, runId, seq, raw.Length, valid, useChatReply: true);
            }
            else if (string.Equals(cmd, "A", StringComparison.Ordinal) && parts.Length >= 7)
            {
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int runId);
                int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rxCnt);
                int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int corrupt);
                long.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out long rxBytes);
                int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int lastSeq);
                int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int fpsX10);
                ApplyAckSummary(senderPid, runId, rxCnt, corrupt, rxBytes, lastSeq, fpsX10);
            }
            else if (string.Equals(cmd, "P", StringComparison.Ordinal) && parts.Length >= 3)
            {
                string reply = $"{CHAT_PREFIX}R~{parts[1]}~{parts[2]}~{raw.Length}~{ZedDirectNet.GetLocalPlayerId()}";
                SendChatRaw(reply);
            }
            else if (string.Equals(cmd, "R", StringComparison.Ordinal) && parts.Length >= 4)
            {
                int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int pid);
                long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long sentMs);
                int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int peerRxLen);
                if (pid == _selfCheckChatPingId)
                {
                    _selfCheckChatDone = true;
                    long rtt = Math.Max(0L, _clock.ElapsedMilliseconds - sentMs);
                    LastSelfCheckChat = $"通! RTT={rtt}ms, 对端实收 {peerRxLen} 字符";
                }
            }
        }

        private static void OnReceiveDirectPacket(int senderPid, NetPeer peer, byte[] buf, int len)
        {
            if (buf == null || len < 5) return;
            byte op = buf[0];

            if (op == OP_DATA && len >= 17)
            {
                int runId = ReadInt32(buf, 1);
                int seq = ReadInt32(buf, 5);
                int dataLen = ReadInt32(buf, 9);
                uint expectedSig = ReadUInt32(buf, 13);

                bool ok = dataLen > 0 && len == 17 + dataLen;
                if (ok)
                {
                    // 校验首尾样本字节与混合哈希，避免大包消耗过多 CPU
                    byte firstExpected = (byte)((0 * 131 + 17) & 0xFF);
                    int lastIdx = dataLen - 1;
                    byte lastExpected = (byte)((lastIdx * 131 + 17) & 0xFF);
                    if (buf[17] != firstExpected || buf[17 + lastIdx] != lastExpected) ok = false;
                    // 小包或需要完整哈希时抽查中点字节
                    int midIdx = dataLen >> 1;
                    byte midExpected = (byte)((midIdx * 131 + 17) & 0xFF);
                    if (buf[17 + midIdx] != midExpected) ok = false;
                    if (expectedSig == 0u && runId == 0 && seq == 0) ok = false;
                }

                RecordIncomingDataSample(senderPid, runId, seq, len, ok, useChatReply: false);
                return;
            }

            if (op == OP_ACK && len >= 29)
            {
                int runId = ReadInt32(buf, 1);
                int rxCnt = ReadInt32(buf, 5);
                int corrupt = ReadInt32(buf, 9);
                long rxBytes = ReadInt64(buf, 13);
                int lastSeq = ReadInt32(buf, 21);
                int fpsX10 = ReadInt32(buf, 25);
                ApplyAckSummary(senderPid, runId, rxCnt, corrupt, rxBytes, lastSeq, fpsX10);
                return;
            }

            if (op == OP_PING && len >= 17)
            {
                int pingId = ReadInt32(buf, 1);
                long sentMs = ReadInt64(buf, 5);
                int declaredLen = ReadInt32(buf, 13);
                int verifiedLen = (len == 17 + declaredLen) ? declaredLen : -len;

                byte[] pong = new byte[21];
                pong[0] = OP_PONG;
                WriteInt32(pong, 1, pingId);
                WriteInt64(pong, 5, sentMs);
                WriteInt32(pong, 13, verifiedLen);
                WriteInt32(pong, 17, ZedDirectNet.GetLocalPlayerId());

                if (ZedDirectNet.IsHost() && peer != null)
                {
                    ZedDirectNet.SendToPeer(peer, pong, pong.Length, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);
                }
                else
                {
                    ZedDirectNet.SendToHost(pong, pong.Length, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);
                }
                return;
            }

            if (op == OP_PONG && len >= 21)
            {
                int pingId = ReadInt32(buf, 1);
                long sentMs = ReadInt64(buf, 5);
                int verifiedLen = ReadInt32(buf, 13);
                if (pingId == _selfCheckDirectPingId)
                {
                    _selfCheckDirectDone = true;
                    long rtt = Math.Max(0L, _clock.ElapsedMilliseconds - sentMs);
                    LastSelfCheckDirect = verifiedLen > 0
                        ? $"通! RTT={rtt}ms, 无损接收 {verifiedLen}B (超出聊天200字限制20倍)"
                        : $"收到回执但长度异常 ({verifiedLen})";
                    StatusBanner = "双路连通自检完成，请查看右侧自检灯";
                }
                return;
            }

            if (op == OP_CH0_PROBE && len >= 13)
            {
                byte[] ack = new byte[13];
                ack[0] = OP_CH0_PROBE_ACK;
                Buffer.BlockCopy(buf, 1, ack, 1, 12);
                if (ZedDirectNet.IsHost() && peer != null)
                {
                    ZedDirectNet.SendToPeer(peer, ack, ack.Length, DeliveryMethod.ReliableOrdered, 0);
                }
                else
                {
                    ZedDirectNet.SendToHost(ack, ack.Length, DeliveryMethod.ReliableOrdered, 0);
                }
                return;
            }

            if (op == OP_CH0_PROBE_ACK && len >= 13)
            {
                long sentMs = ReadInt64(buf, 5);
                LiveCh0RttMs = (int)Math.Max(0L, _clock.ElapsedMilliseconds - sentMs);
                if (Phase != TestPhase.Idle && LiveCh0RttMs > ActiveRunPeakCh0RttMs)
                {
                    ActiveRunPeakCh0RttMs = LiveCh0RttMs;
                }
            }
        }

        private static void RecordIncomingDataSample(int senderPid, int runId, int seq, int byteLen, bool valid, bool useChatReply)
        {
            if (!_rxByPeer.TryGetValue(senderPid, out var st))
            {
                st = new PeerRxState();
                _rxByPeer[senderPid] = st;
            }
            if (st.RunId != runId)
            {
                st.RunId = runId;
                st.RxCount = 0;
                st.CorruptCount = 0;
                st.RxBytes = 0;
                st.LastSeq = 0;
                st.PendingAckPackets = 0;
                st.NextAckAt = Time.unscaledTime + 0.12f;
            }

            st.RxCount++;
            if (!valid) st.CorruptCount++;
            st.RxBytes += byteLen;
            if (seq > st.LastSeq) st.LastSeq = seq;
            st.UseChatReply = useChatReply;
            st.PendingAckPackets++;

            if (st.PendingAckPackets >= 20)
            {
                SendAckToSender(senderPid, st);
            }
        }

        private static void FlushPendingRxAcks(float now)
        {
            if (_rxByPeer.Count == 0) return;
            foreach (var kv in _rxByPeer)
            {
                var st = kv.Value;
                if (st.PendingAckPackets > 0 && now >= st.NextAckAt)
                {
                    SendAckToSender(kv.Key, st);
                }
            }
        }

        private static void SendAckToSender(int senderPid, PeerRxState st)
        {
            st.PendingAckPackets = 0;
            st.NextAckAt = Time.unscaledTime + 0.25f;
            int fpsX10 = Mathf.RoundToInt(LiveFps * 10f);

            if (st.UseChatReply)
            {
                string msg = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}A~{1}~{2}~{3}~{4}~{5}~{6}",
                    CHAT_PREFIX, st.RunId, st.RxCount, st.CorruptCount, st.RxBytes, st.LastSeq, fpsX10);
                SendChatRaw(msg);
                return;
            }

            byte[] ack = new byte[29];
            ack[0] = OP_ACK;
            WriteInt32(ack, 1, st.RunId);
            WriteInt32(ack, 5, st.RxCount);
            WriteInt32(ack, 9, st.CorruptCount);
            WriteInt64(ack, 13, st.RxBytes);
            WriteInt32(ack, 21, st.LastSeq);
            WriteInt32(ack, 25, fpsX10);

            if (ZedDirectNet.IsHost())
            {
                var nm = NetworkManager.instance;
                var targetPeer = nm != null ? nm.GetPeerByPlayerId(senderPid) : null;
                if (targetPeer != null)
                {
                    ZedDirectNet.SendToPeer(targetPeer, ack, ack.Length, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);
                }
            }
            else
            {
                ZedDirectNet.SendToHost(ack, ack.Length, DeliveryMethod.ReliableOrdered, ZedDirectNet.DEFAULT_CHANNEL);
            }
        }

        private static void ApplyAckSummary(int senderPid, int runId, int rxCnt, int corrupt, long rxBytes, int lastSeq, int fpsX10)
        {
            if (runId != _activeRunId) return;

            if (!_ackByPeer.TryGetValue(senderPid, out var snap))
            {
                snap = new PeerAckSnapshot();
                _ackByPeer[senderPid] = snap;
            }
            if (rxCnt > snap.RxCount) snap.RxCount = rxCnt;
            if (corrupt > snap.CorruptCount) snap.CorruptCount = corrupt;
            if (rxBytes > snap.RxBytes) snap.RxBytes = rxBytes;

            int sumRx = 0;
            int sumCorrupt = 0;
            long sumBytes = 0;
            foreach (var kv in _ackByPeer)
            {
                sumRx += kv.Value.RxCount;
                sumCorrupt += kv.Value.CorruptCount;
                sumBytes += kv.Value.RxBytes;
            }
            ActiveRunAckRxCount = sumRx;
            ActiveRunCorruptCount = sumCorrupt;
            ActiveRunAckRxBytes = sumBytes;

            if (fpsX10 > 0) ActiveRunPeerFpsX10 = fpsX10;
            if (lastSeq > 0 && Phase == TestPhase.CompareChat)
            {
                _compareChatAckRx = ActiveRunAckRxCount;
            }
        }

        // ==================== Echo 订阅管理 ====================

        private static void EnsureEchoSubscribed()
        {
            try
            {
                var nm = NetworkManager.instance;
                if (nm == null)
                {
                    _subscribedNm = null;
                    return;
                }
                if (ReferenceEquals(nm, _subscribedNm)) return;

                UnsubscribeEcho();
                if (_il2cppEchoRef == null)
                {
                    _managedEchoRef = OnEchoReply;
                    _il2cppEchoRef = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<int, int>>(_managedEchoRef);
                }
                nm.add_onEchoReply(_il2cppEchoRef);
                _subscribedNm = nm;
            }
            catch { }
        }

        private static void UnsubscribeEcho()
        {
            try
            {
                if (_subscribedNm != null && _il2cppEchoRef != null)
                {
                    _subscribedNm.remove_onEchoReply(_il2cppEchoRef);
                }
            }
            catch { }
            _subscribedNm = null;
        }

        private static void OnEchoReply(int seq, int rttMs)
        {
            LiveEchoRttMs = rttMs;
            if (Phase != TestPhase.Idle && rttMs > ActiveRunPeakCh0RttMs)
            {
                ActiveRunPeakCh0RttMs = rttMs;
            }
        }

        // ==================== 报告导出 ====================

        internal static void ExportReportToDisk(string titleTag)
        {
            try
            {
                string dir = ResolveReportDirectory();
                Directory.CreateDirectory(dir);
                string fileName = "net_stress_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".txt";
                string fullPath = Path.Combine(dir, fileName);

                var sb = new StringBuilder(2048);
                sb.AppendLine("《隔离区》(ZED ZONE) 模组联机通信压力测试报告");
                sb.AppendLine("==========================================================");
                sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                sb.AppendLine("测试类型: " + titleTag);
                sb.AppendLine("当前身份: " + (ZedDirectNet.IsHost() ? "房主 (Host)" : (ZedDirectNet.IsClientOnly() ? "客机 (Client)" : "离线")));
                sb.AppendLine("模拟网络环境: " + NetSimNames[SelectedNetSimIdx]);
                sb.AppendLine($"连接参数: MTU={LiveMtu} 字节, 当前 Ping={LivePeerPingMs} ms, 底层累计丢包={LivePacketLossPct}%");
                sb.AppendLine();

                sb.AppendLine("[一] 双路连通性自检");
                sb.AppendLine("  - 原版聊天通道 (190字): " + LastSelfCheckChat);
                sb.AppendLine("  - 4号独立二进制专线 (4KB): " + LastSelfCheckDirect);
                sb.AppendLine();

                sb.AppendLine("[二] 150KB 痛车双路传输对比");
                sb.AppendLine("  " + LastCompareSummary);
                sb.AppendLine();

                sb.AppendLine("[三] 全自动阶梯摸底明细");
                sb.AppendLine("  结论: " + LastLadderConclusion);
                if (LastLadderRecords.Count == 0)
                {
                    sb.AppendLine("  (本次未运行阶梯摸底)");
                }
                else
                {
                    for (int i = 0; i < LastLadderRecords.Count; i++)
                    {
                        var r = LastLadderRecords[i];
                        float effKbps = r.DurationSec > 0.1f ? (r.AckRxBytes / 1024f / r.DurationSec) : 0f;
                        sb.AppendLine(string.Format(
                            CultureInfo.InvariantCulture,
                            "  #{0} [{1}] {2} | 包长={3}B | 目标={4}包/s | 发={5}/收={6}/损={7} | 有效吞吐={8:F1}KB/s | Ch0积压峰值={9} | Ch4积压峰值={10} | Ch0峰值RTT={11}ms | 最低FPS={12:F1} | 备注={13}",
                            i + 1, r.Verdict, r.ModeLabel, r.PayloadBytes, r.TargetPps,
                            r.SentCount, r.AckRxCount, r.CorruptCount, effKbps,
                            r.PeakCh0Queue, r.PeakCh4Queue, r.PeakCh0RttMs, r.MinFps, r.Note));
                    }
                }
                sb.AppendLine();
                sb.AppendLine("[四] 给后续模组迁移与新模组开发的配额参考");
                sb.AppendLine("  1. 所有大体积图传/仓储同步/机甲/房车同步建议统一使用 ZedDirectNet (Channel 4)，完全避免占用 0 号主车道。");
                sb.AppendLine("  2. 参照本次绿灯安全上限预留至少 30% 余量，再由多模组并发分摊。");

                File.WriteAllText(fullPath, sb.ToString(), new UTF8Encoding(false));
                LastReportPath = fullPath;
                DevCheatState.Notify("压测报告已保存: " + fileName);
            }
            catch (Exception ex)
            {
                DevCheatState.Notify("保存报告失败: " + ex.Message);
            }
        }

        private static string ResolveReportDirectory()
        {
            try
            {
                string gameRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string modKit = Path.Combine(gameRoot, "ZedModKit");
                if (Directory.Exists(modKit))
                {
                    return Path.Combine(modKit, "net_stress_reports");
                }
                return Path.Combine(gameRoot, "BepInEx", "config", "ZedDevToolkit_Reports");
            }
            catch
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "net_stress_reports");
            }
        }

        // ==================== 字节编码辅助 ====================

        private static void EnsureTxBuffer(int size)
        {
            if (_txFrameBuf.Length < size)
            {
                _txFrameBuf = new byte[Math.Max(size, _txFrameBuf.Length * 2)];
            }
        }

        private static string BuildChatPad(int len)
        {
            if (len <= 0) return "";
            if (len <= _chatPad96.Length) return _chatPad96.Substring(0, len);
            return new string('x', len);
        }

        internal static void WriteInt32(byte[] buf, int off, int val)
        {
            buf[off] = (byte)(val & 0xFF);
            buf[off + 1] = (byte)((val >> 8) & 0xFF);
            buf[off + 2] = (byte)((val >> 16) & 0xFF);
            buf[off + 3] = (byte)((val >> 24) & 0xFF);
        }

        internal static void WriteUInt32(byte[] buf, int off, uint val)
        {
            buf[off] = (byte)(val & 0xFF);
            buf[off + 1] = (byte)((val >> 8) & 0xFF);
            buf[off + 2] = (byte)((val >> 16) & 0xFF);
            buf[off + 3] = (byte)((val >> 24) & 0xFF);
        }

        internal static void WriteInt64(byte[] buf, int off, long val)
        {
            for (int i = 0; i < 8; i++)
            {
                buf[off + i] = (byte)((val >> (8 * i)) & 0xFF);
            }
        }

        internal static int ReadInt32(byte[] buf, int off)
        {
            return buf[off]
                | (buf[off + 1] << 8)
                | (buf[off + 2] << 16)
                | (buf[off + 3] << 24);
        }

        internal static uint ReadUInt32(byte[] buf, int off)
        {
            return (uint)buf[off]
                | ((uint)buf[off + 1] << 8)
                | ((uint)buf[off + 2] << 16)
                | ((uint)buf[off + 3] << 24);
        }

        internal static long ReadInt64(byte[] buf, int off)
        {
            ulong u = 0;
            for (int i = 0; i < 8; i++)
            {
                u |= ((ulong)buf[off + i]) << (8 * i);
            }
            return (long)u;
        }
    }
}
