using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace ZedRV
{
    internal enum RvPlayState
    {
        Stopped = 0,
        Loading = 1,
        Playing = 2,
        Paused = 3,
        Error = 4,
    }

    internal sealed class RvMusicChannel
    {
        public string RvUid = "";
        public GameObject AudioGo;
        public AudioSource Source;
        public AudioClip Clip;
        public UnityWebRequest ActiveUwr;
        public RvAudioContainerFormat PendingFormat = RvAudioContainerFormat.Mpeg;
        public float PendingSeekSec;
        public bool AutoPlayAfterDecode;

        public RvPlayState State = RvPlayState.Stopped;
        public RvMusicTrack CurrentTrack;
        public RvLyricSheet Lyrics;
        public string StatusHint = "";

        public double SyncAnchorUtcSec;
        public float SyncBasePosSec;
        public float PausePosSec;
        public int ConsecutiveFailCount;

        public bool SyncedRemoteOnly;
        public float RemoteVol = 0.72f;
        public int RemoteLoopMode;
        public bool RemoteAttract;

        public CancellationTokenSource LoadCts;
        public float NextNoteAt;
        public float NextNoiseAt;
    }

    internal sealed class RvFloatingNote
    {
        public GameObject Go;
        public SpriteRenderer Sr;
        public float SpawnTime;
        public float LifeTime;
        public Vector3 BasePos;
        public float Phase;
        public float DriftX;
        public Color BaseColor;
    }

    internal static class RvMusicSystem
    {
        internal const string NET_PREFIX = "__ZEDRV_MUS__:";

        private static readonly Dictionary<string, RvMusicChannel> Channels = new Dictionary<string, RvMusicChannel>(8);
        private static readonly ConcurrentQueue<Action> MainThreadQueue = new ConcurrentQueue<Action>();
        private static readonly List<RvVehicleAttachment> LiveRvScratch = new List<RvVehicleAttachment>(8);
        private static readonly List<string> ChannelKeyScratch = new List<string>(8);
        private static readonly List<RvFloatingNote> ActiveNotes = new List<RvFloatingNote>(16);
        private static readonly HashSet<string> DedupNetIds = new HashSet<string>(128);
        private static readonly Queue<string> DedupNetOrder = new Queue<string>(128);

        internal static string GetDefaultSearchPrompt() => RvL10n.L(
            "输入关键词搜网易云，或点上方按钮粘贴链接 / 扫描本地音乐",
            "輸入關鍵字搜網易雲，或點上方按鈕貼上連結 / 掃描本地音樂",
            "Enter keywords for NetEase search, or paste URL / scan local audio above");

        internal static readonly List<RvMusicTrack> SearchResults = new List<RvMusicTrack>(24);
        internal static string LastSearchStatus = "";
        internal static bool IsSearchBusy;
        internal static string LastPlaylistImportStatus = "";

        private static GameObject _audioRoot;
        private static Sprite _noteSpriteSingle;
        private static Sprite _noteSpriteDouble;
        private static int _localSeqCounter;
        private static bool _clientSyncRequested;
        private static float _nextSyncReqRetryAt;
        private static string _cachedLocalMusicDir = "";
        private static bool _bgAudioOverrideActive;
        private static bool _savedRunInBackground;

        internal static void EnsureLocalMusicFolder(string modDir)
        {
            try
            {
                if (string.IsNullOrEmpty(modDir)) modDir = ZedRVPlugin.ModDirectory ?? "";
                if (string.IsNullOrEmpty(modDir)) return;
                string dir = Path.Combine(modDir, "music");
                Directory.CreateDirectory(dir);
                _cachedLocalMusicDir = dir;

                string readme = Path.Combine(dir, "使用说明_放歌到这里.txt");
                if (!File.Exists(readme))
                {
                    File.WriteAllText(readme,
                        "把你喜欢的本地音乐文件（支持 .mp3 / .ogg / .wav）放进这个文件夹里，\r\n" +
                        "进游戏打开房车【车载音乐厅】-> 点击【扫描本地音乐】就能直接导入房车播放！\r\n" +
                        "提示：如果联机时你想放本地歌曲给队友听，需要队友本机的同文件夹里也有同文件名的音频；\r\n" +
                        "使用【网易云音乐】搜歌或贴链接/歌单时，队友无需提前放文件也能自动同步听同一首歌！\r\n",
                        Encoding.UTF8);
                }
            }
            catch { }
        }

        internal static string GetLocalMusicDir()
        {
            if (!string.IsNullOrEmpty(_cachedLocalMusicDir)) return _cachedLocalMusicDir;
            string modDir = ZedRVPlugin.ModDirectory ?? "";
            if (string.IsNullOrEmpty(modDir)) return "";
            string dir = Path.Combine(modDir, "music");
            try { Directory.CreateDirectory(dir); } catch { }
            _cachedLocalMusicDir = dir;
            return dir;
        }

        internal static RvMusicChannel GetChannel(string rvUid, bool createIfMissing = false)
        {
            if (string.IsNullOrEmpty(rvUid)) return null;
            if (Channels.TryGetValue(rvUid, out var ch)) return ch;
            if (!createIfMissing) return null;

            EnsureAudioRoot();
            var go = new GameObject("RV_Audio_" + rvUid);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(_audioRoot.transform, false);
            var src = go.AddComponent<AudioSource>();
            src.loop = false;
            src.spatialBlend = 0f;
            src.mute = false;
            src.volume = 0f;

            ch = new RvMusicChannel
            {
                RvUid = rvUid,
                AudioGo = go,
                Source = src,
            };
            Channels[rvUid] = ch;
            return ch;
        }

        internal static void ShutdownAll()
        {
            while (MainThreadQueue.TryDequeue(out _)) { }
            SearchResults.Clear();
            LastSearchStatus = GetDefaultSearchPrompt();
            IsSearchBusy = false;
            LastPlaylistImportStatus = "";
            _clientSyncRequested = false;

            foreach (var kv in Channels)
            {
                CleanupChannel(kv.Value, destroyGo: true);
            }
            Channels.Clear();

            for (int i = 0; i < ActiveNotes.Count; i++)
            {
                if (ActiveNotes[i].Go != null) UnityEngine.Object.Destroy(ActiveNotes[i].Go);
            }
            ActiveNotes.Clear();

            DedupNetIds.Clear();
            DedupNetOrder.Clear();
            ReleaseBackgroundAudioOverride();
        }

        internal static void Tick(HumanCharacterController player, bool isGamePausedOrBlocking)
        {
            while (MainThreadQueue.TryDequeue(out var act))
            {
                try { act?.Invoke(); }
                catch (Exception ex) { ZedRVPlugin.LogWarn("音乐主线程回调异常: " + ex.Message); }
            }

            TickMultiplayerJoinSync();
            UpdateFloatingNotes();

            RvVehicleAttachment.PruneAndCollect(LiveRvScratch);

            ChannelKeyScratch.Clear();
            foreach (var key in Channels.Keys) ChannelKeyScratch.Add(key);

            bool inGameWorld = player != null;
            float masterScale = ComputeGameMasterAudioScale(inGameWorld);
            double nowUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
            bool anyPlayingInWorld = false;

            for (int i = 0; i < ChannelKeyScratch.Count; i++)
            {
                if (!Channels.TryGetValue(ChannelKeyScratch[i], out var ch) || ch == null) continue;
                RvVehicleAttachment liveRv = FindLiveRvByUid(ch.RvUid);

                TickDecodeUwr(ch, nowUtc);

                if (ch.State == RvPlayState.Playing && ch.Source != null && ch.Clip != null)
                {
                    if (inGameWorld && !ch.Source.isPlaying)
                    {
                        OnTrackNaturalFinished(ch, liveRv);
                    }
                }

                float userVol = GetChannelUserVolume(ch, liveRv);
                float distFactor = ComputeDistanceFactor(player, liveRv);
                if (ch.Source != null)
                {
                    ch.Source.mute = !inGameWorld || ch.State != RvPlayState.Playing || userVol <= 0.001f || distFactor <= 0.001f;
                    ch.Source.volume = Mathf.Clamp01(userVol * distFactor * masterScale);
                }

                if (inGameWorld &&
                    (ch.State == RvPlayState.Playing || (ch.State == RvPlayState.Loading && ch.AutoPlayAfterDecode)) &&
                    userVol > 0.001f && distFactor > 0.001f)
                {
                    anyPlayingInWorld = true;
                }

                if (!isGamePausedOrBlocking && ch.State == RvPlayState.Playing && liveRv != null)
                {
                    TickNoteParticles(ch, liveRv, player);
                    TickMusicZombieNoise(ch, liveRv);
                }
            }

            SyncBackgroundAudioOverride(anyPlayingInWorld);
        }

        internal static float GetCurrentPlaybackSeconds(RvMusicChannel ch)
        {
            if (ch == null) return 0f;
            if (ch.State == RvPlayState.Playing)
            {
                if (ch.Source != null && ch.Clip != null && ch.Clip.frequency > 0 && ch.Source.isPlaying)
                    return GetSourceSecondsSafe(ch.Source, ch.Clip);
                double nowUtc = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
                return Mathf.Max(0f, ch.SyncBasePosSec + (float)(nowUtc - ch.SyncAnchorUtcSec));
            }
            if (ch.State == RvPlayState.Paused) return Mathf.Max(0f, ch.PausePosSec);
            if (ch.State == RvPlayState.Loading) return Mathf.Max(0f, ch.SyncBasePosSec);
            return 0f;
        }

        internal static float GetCurrentTrackDurationSeconds(RvMusicChannel ch)
        {
            if (ch == null) return 0f;
            if (ch.Clip != null && ch.Clip.length > 0.1f) return ch.Clip.length;
            if (ch.CurrentTrack != null && ch.CurrentTrack.DurationSec > 0) return ch.CurrentTrack.DurationSec;
            return 0f;
        }

        internal static void PlayTrackAt(RvVehicleAttachment rv, int index, bool broadcast = true)
        {
            if (rv == null || rv.Record == null) return;
            var rec = rv.Record;
            rec.MusicPlaylist ??= new List<RvMusicTrack>();
            if (rec.MusicPlaylist.Count == 0)
            {
                RvManager.ShowToast(RvL10n.L(
                    "当前房车歌单还是空的！先点歌或扫描本地音乐吧～",
                    "目前房車歌單還是空的！先點歌或掃描本地音樂吧～",
                    "RV playlist is empty! Search online or scan local audio first."), true);
                return;
            }
            int clamped = ((index % rec.MusicPlaylist.Count) + rec.MusicPlaylist.Count) % rec.MusicPlaylist.Count;
            rec.MusicCurrentIndex = clamped;
            RvStatePersistence.SaveCurrentWorld();

            var track = rec.MusicPlaylist[clamped];
            var ch = GetChannel(rv.Uid, createIfMissing: true);
            ch.ConsecutiveFailCount = 0;
            ch.SyncedRemoteOnly = false;
            StartLoadingTrack(ch, rv, track, 0f, autoPlay: true);
            if (broadcast) BroadcastPlay(rv.Uid, track, 0f, rec);
        }

        internal static void PlayDirectTrack(RvVehicleAttachment rv, RvMusicTrack track, bool addToPlaylist, bool broadcast = true)
        {
            if (rv == null || rv.Record == null || track == null) return;
            var rec = rv.Record;
            rec.MusicPlaylist ??= new List<RvMusicTrack>();
            if (addToPlaylist)
            {
                int idx = FindTrackIndex(rec.MusicPlaylist, track);
                if (idx < 0)
                {
                    rec.MusicPlaylist.Add(track.Clone());
                    idx = rec.MusicPlaylist.Count - 1;
                }
                rec.MusicCurrentIndex = idx;
                RvStatePersistence.SaveCurrentWorld();
            }

            var ch = GetChannel(rv.Uid, createIfMissing: true);
            ch.ConsecutiveFailCount = 0;
            ch.SyncedRemoteOnly = false;
            StartLoadingTrack(ch, rv, track, 0f, autoPlay: true);
            if (broadcast) BroadcastPlay(rv.Uid, track, 0f, rec);
        }

        internal static void TogglePlayPause(RvVehicleAttachment rv, bool broadcast = true)
        {
            if (rv == null || rv.Record == null) return;
            var rec = rv.Record;
            var ch = GetChannel(rv.Uid, createIfMissing: true);

            if (ch.State == RvPlayState.Playing)
            {
                float pos = GetCurrentPlaybackSeconds(ch);
                ch.PausePosSec = pos;
                ch.State = RvPlayState.Paused;
                ch.StatusHint = RvL10n.L("已暂停", "已暫停", "Paused");
                try { ch.Source?.Pause(); } catch { }
                if (broadcast) BroadcastSimple("PAUSE", rv.Uid, pos);
                return;
            }

            if (ch.State == RvPlayState.Paused)
            {
                float pos = Mathf.Max(0f, ch.PausePosSec);
                ch.SyncAnchorUtcSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
                ch.SyncBasePosSec = pos;
                ch.State = RvPlayState.Playing;
                ch.StatusHint = RvL10n.L("播放中", "播放中", "Playing");
                if (ch.Source != null && ch.Clip != null)
                {
                    try { ch.Source.UnPause(); } catch { }
                    if (!ch.Source.isPlaying)
                    {
                        SeekSecondsSafe(ch.Source, ch.Clip, pos);
                        try { ch.Source.Play(); } catch { }
                    }
                }
                if (broadcast) BroadcastSimple("RESUME", rv.Uid, pos);
                return;
            }

            if (rec.MusicPlaylist != null && rec.MusicPlaylist.Count > 0)
            {
                PlayTrackAt(rv, rec.MusicCurrentIndex, broadcast);
            }
            else
            {
                RvHudAndUpgradeUI.OpenMusicPanel(rv);
                RvManager.ShowToast(RvL10n.L(
                    "当前房车歌单为空，已为你打开车载音乐厅点歌！",
                    "目前房車歌單為空，已為你打開車載音樂廳點歌！",
                    "Playlist is empty — opened Car Music Hall!"), false);
            }
        }

        internal static void Stop(RvVehicleAttachment rv, bool broadcast = true)
        {
            if (rv == null) return;
            var ch = GetChannel(rv.Uid, createIfMissing: false);
            if (ch != null)
            {
                CancelActiveLoad(ch);
                try { ch.Source?.Stop(); } catch { }
                ch.State = RvPlayState.Stopped;
                ch.PausePosSec = 0f;
                ch.StatusHint = RvL10n.L("已停止", "已停止", "Stopped");
            }
            if (broadcast) BroadcastSimple("STOP", rv.Uid, 0f);
        }

        internal static void NextTrack(RvVehicleAttachment rv, bool broadcast = true, bool autoAdvance = false)
        {
            if (rv == null || rv.Record == null) return;
            var rec = rv.Record;
            if (rec.MusicPlaylist == null || rec.MusicPlaylist.Count == 0)
            {
                if (!autoAdvance) RvManager.ShowToast(RvL10n.L("当前歌单为空！", "目前歌單為空！", "Playlist is empty!"), false);
                return;
            }

            int nextIdx = ComputeNextIndex(rec, step: 1, autoAdvance);
            rec.MusicCurrentIndex = nextIdx;
            RvStatePersistence.SaveCurrentWorld();

            var track = rec.MusicPlaylist[nextIdx];
            var ch = GetChannel(rv.Uid, createIfMissing: true);
            if (!autoAdvance) ch.ConsecutiveFailCount = 0;
            ch.SyncedRemoteOnly = false;
            StartLoadingTrack(ch, rv, track, 0f, autoPlay: true);
            if (broadcast) BroadcastPlay(rv.Uid, track, 0f, rec);
        }

        internal static void PrevTrack(RvVehicleAttachment rv, bool broadcast = true)
        {
            if (rv == null || rv.Record == null) return;
            var rec = rv.Record;
            if (rec.MusicPlaylist == null || rec.MusicPlaylist.Count == 0)
            {
                RvManager.ShowToast(RvL10n.L("当前歌单为空！", "目前歌單為空！", "Playlist is empty!"), false);
                return;
            }

            int prevIdx = ComputeNextIndex(rec, step: -1, autoAdvance: false);
            PlayTrackAt(rv, prevIdx, broadcast);
        }

        internal static void SeekTo(RvVehicleAttachment rv, float targetSec, bool broadcast = true)
        {
            if (rv == null || rv.Record == null) return;
            var ch = GetChannel(rv.Uid, createIfMissing: false);
            if (ch == null || ch.CurrentTrack == null) return;

            float dur = GetCurrentTrackDurationSeconds(ch);
            float clamped = dur > 0.2f ? Mathf.Clamp(targetSec, 0f, Mathf.Max(0f, dur - 0.5f)) : Mathf.Max(0f, targetSec);
            ch.SyncAnchorUtcSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
            ch.SyncBasePosSec = clamped;
            ch.PausePosSec = clamped;

            if (ch.Source != null && ch.Clip != null)
            {
                SeekSecondsSafe(ch.Source, ch.Clip, clamped);
            }
            if (broadcast)
            {
                if (ch.State == RvPlayState.Playing) BroadcastPlay(rv.Uid, ch.CurrentTrack, clamped, rv.Record);
                else if (ch.State == RvPlayState.Paused) BroadcastSimple("PAUSE", rv.Uid, clamped);
            }
        }

        internal static void SetVolume(RvVehicleAttachment rv, float newVol, bool broadcast = true, bool saveDisk = true)
        {
            if (rv == null || rv.Record == null) return;
            rv.Record.MusicVolume = Mathf.Clamp01(newVol);
            if (saveDisk) RvStatePersistence.SaveCurrentWorld();
            if (broadcast) BroadcastConfig(rv.Uid, rv.Record);
        }

        internal static void CycleVolumePreset(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return;
            float v = rv.Record.MusicVolume;
            float next = v > 0.85f ? 0.68f : (v > 0.50f ? 0.36f : (v > 0.05f ? 0f : 1.0f));
            SetVolume(rv, next, broadcast: true, saveDisk: true);
        }

        internal static void CycleLoopMode(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return;
            rv.Record.MusicLoopMode = (rv.Record.MusicLoopMode + 1) % 3;
            RvStatePersistence.SaveCurrentWorld();
            BroadcastConfig(rv.Uid, rv.Record);
        }

        internal static string GetLoopModeLabelCn(int mode)
        {
            switch (mode)
            {
                case (int)RvMusicLoopMode.SingleLoop: return RvL10n.L("单曲循环", "單曲循環", "Repeat 1");
                case (int)RvMusicLoopMode.Shuffle: return RvL10n.L("随机播放", "隨機播放", "Shuffle");
                default: return RvL10n.L("列表循环", "列表循環", "Loop List");
            }
        }

        internal static void ToggleShowLyrics(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return;
            rv.Record.MusicShowLyrics = !rv.Record.MusicShowLyrics;
            RvStatePersistence.SaveCurrentWorld();
            RvManager.ShowToast(rv.Record.MusicShowLyrics
                ? RvL10n.L("已开启桌面实时滚动歌词", "已開啟桌面即時滾動歌詞", "Scrolling lyrics enabled")
                : RvL10n.L("已隐藏实时滚动歌词", "已隱藏即時滾動歌詞", "Scrolling lyrics hidden"));
        }

        internal static void ToggleAttractZombies(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return;
            rv.Record.MusicAttractZombies = !rv.Record.MusicAttractZombies;
            RvStatePersistence.SaveCurrentWorld();
            BroadcastConfig(rv.Uid, rv.Record);
            RvManager.ShowToast(
                rv.Record.MusicAttractZombies
                    ? RvL10n.L("已开启【车载外放引怪】：放歌时会持续吸引周围丧尸靠近！请留意安全～", "已開啟【車載外放引怪】：放歌時會持續吸引周圍喪屍靠近！請留意安全～", "[Loudspeaker Lure ON]: Music attracts nearby zombies! Stay alert!")
                    : RvL10n.L("已关闭【车载外放引怪】：现在可以安安静静听歌不惊动丧尸啦！", "已關閉【車載外放引怪】：現在可以安安靜靜聽歌不驚動喪屍啦！", "[Loudspeaker Lure OFF]: Enjoy music quietly inside the cabin!"),
                true);
        }

        internal static void AddToPlaylist(RvVehicleAttachment rv, RvMusicTrack track, bool notify = true)
        {
            if (rv == null || rv.Record == null || track == null) return;
            rv.Record.MusicPlaylist ??= new List<RvMusicTrack>();
            if (FindTrackIndex(rv.Record.MusicPlaylist, track) >= 0)
            {
                if (notify) RvManager.ShowToast(RvL10n.L($"《{track.Title}》已经在歌单里啦！", $"《{track.Title}》已經在歌單裡啦！", $"[{track.Title}] is already in playlist!"));
                return;
            }
            rv.Record.MusicPlaylist.Add(track.Clone());
            RvStatePersistence.SaveCurrentWorld();
            if (notify) RvManager.ShowToast(RvL10n.L($"已加入房车歌单：《{track.Title}》", $"已加入房車歌單：《{track.Title}》", $"Added to RV playlist: [{track.Title}]"));
        }

        internal static void RemoveFromPlaylistAt(RvVehicleAttachment rv, int idx)
        {
            if (rv == null || rv.Record == null || rv.Record.MusicPlaylist == null) return;
            var list = rv.Record.MusicPlaylist;
            if (idx < 0 || idx >= list.Count) return;

            var removed = list[idx];
            list.RemoveAt(idx);
            if (list.Count == 0) rv.Record.MusicCurrentIndex = 0;
            else if (idx < rv.Record.MusicCurrentIndex) rv.Record.MusicCurrentIndex = Math.Max(0, rv.Record.MusicCurrentIndex - 1);
            else if (rv.Record.MusicCurrentIndex >= list.Count) rv.Record.MusicCurrentIndex = 0;

            RvStatePersistence.SaveCurrentWorld();
            RvManager.ShowToast(RvL10n.L($"已从歌单移除：《{removed.Title}》", $"已從歌單移除：《{removed.Title}》", $"Removed from playlist: [{removed.Title}]"));
        }

        internal static void ClearPlaylist(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return;
            rv.Record.MusicPlaylist ??= new List<RvMusicTrack>();
            rv.Record.MusicPlaylist.Clear();
            rv.Record.MusicCurrentIndex = 0;
            RvStatePersistence.SaveCurrentWorld();
            RvManager.ShowToast(RvL10n.L("已清空当前房车歌单", "已清空目前房車歌單", "Cleared RV playlist"));
        }

        internal static int ScanLocalMusicIntoPlaylist(RvVehicleAttachment rv)
        {
            if (rv == null || rv.Record == null) return 0;
            string dir = GetLocalMusicDir();
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return 0;

            rv.Record.MusicPlaylist ??= new List<RvMusicTrack>();
            int added = 0;
            string[] files;
            try { files = Directory.GetFiles(dir); }
            catch { return 0; }

            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext != ".mp3" && ext != ".ogg" && ext != ".wav") continue;

                string fileName = Path.GetFileName(f);
                var tr = new RvMusicTrack
                {
                    SourceKind = (int)RvMusicSourceKind.LocalFile,
                    SourceId = fileName,
                    Title = Path.GetFileNameWithoutExtension(f),
                    Artist = RvL10n.L("本地音乐", "本地音樂", "Local"),
                    DurationSec = 0,
                    IsVip = false,
                    CustomUrl = "",
                };
                if (FindTrackIndex(rv.Record.MusicPlaylist, tr) < 0)
                {
                    rv.Record.MusicPlaylist.Add(tr);
                    added++;
                }
            }

            if (added > 0) RvStatePersistence.SaveCurrentWorld();
            return added;
        }

        internal static void SubmitSmartInput(RvVehicleAttachment rv, string rawInput, Action onSearchResultReady = null)
        {
            if (rv == null) return;
            string trimmed = (rawInput ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                RvManager.ShowToast(RvL10n.L(
                    "输入内容为空！请先复制网易云链接或输入歌名关键词。",
                    "輸入內容為空！請先複製網易雲連結或輸入歌名關鍵字。",
                    "Input is empty! Copy a NetEase URL or enter keywords."), true);
                return;
            }

            var parsed = RvNetEaseApi.ParseUserInput(trimmed);
            if (parsed.Kind == RvParsedInputKind.Empty)
            {
                RvManager.ShowToast(RvL10n.L("未能识别输入内容。", "未能識別輸入內容。", "Could not recognize input."), true);
                return;
            }

            if (parsed.Kind == RvParsedInputKind.DirectUrl)
            {
                string title = GuessTitleFromUrl(parsed.Text);
                var track = new RvMusicTrack
                {
                    SourceKind = (int)RvMusicSourceKind.DirectUrl,
                    SourceId = "",
                    Title = title,
                    Artist = RvL10n.L("网络直链", "網路直鏈", "Web URL"),
                    DurationSec = 0,
                    IsVip = false,
                    CustomUrl = parsed.Text,
                };
                PlayDirectTrack(rv, track, addToPlaylist: true, broadcast: true);
                RvManager.ShowToast(RvL10n.L($"已添加并准备播放直链：{title}", $"已新增並準備播放直鏈：{title}", $"Added direct stream: {title}"));
                return;
            }

            var targetRv = rv;
            IsSearchBusy = true;
            LastSearchStatus = RvL10n.L("正在连线网易云解析中...", "正在連線網易雲解析中...", "Connecting to NetEase...");

            Task.Run(async () =>
            {
                try
                {
                    if (parsed.Kind == RvParsedInputKind.NetEaseShortUrl)
                    {
                        parsed = await RvNetEaseApi.ResolveShortUrlIfNeededAsync(parsed, CancellationToken.None).ConfigureAwait(false);
                        if (parsed.Kind == RvParsedInputKind.NetEaseShortUrl || parsed.Kind == RvParsedInputKind.DirectUrl)
                        {
                            MainThreadQueue.Enqueue(() =>
                            {
                                IsSearchBusy = false;
                                LastSearchStatus = RvL10n.L(
                                    "短链未能展开出网易云 ID，请直接复制网页完整链接或歌名搜索",
                                    "短鏈未能展開出網易雲 ID，請直接複製網頁完整連結或歌名搜尋",
                                    "Short link did not resolve a NetEase ID; paste full URL or search by name");
                                RvManager.ShowToast(LastSearchStatus, true);
                            });
                            return;
                        }
                    }

                    if (parsed.Kind == RvParsedInputKind.NetEaseSong)
                    {
                        var song = await RvNetEaseApi.GetSongDetailAsync(parsed.Id).ConfigureAwait(false);
                        if (song == null)
                        {
                            song = new RvMusicTrack
                            {
                                SourceKind = (int)RvMusicSourceKind.NetEaseSong,
                                SourceId = parsed.Id.ToString(CultureInfo.InvariantCulture),
                                Title = RvL10n.L($"网易云单曲 #{parsed.Id}", $"網易雲單曲 #{parsed.Id}", $"NetEase #{parsed.Id}"),
                                Artist = RvL10n.L("网易云", "網易雲", "NetEase"),
                            };
                        }
                        MainThreadQueue.Enqueue(() =>
                        {
                            IsSearchBusy = false;
                            LastSearchStatus = RvL10n.L($"已解析单曲：《{song.Title}》", $"已解析單曲：《{song.Title}》", $"Resolved: [{song.Title}]");
                            if (targetRv != null && targetRv.Vehicle != null)
                            {
                                PlayDirectTrack(targetRv, song, addToPlaylist: true, broadcast: true);
                                RvManager.ShowToast(
                                    song.IsVip
                                        ? RvL10n.L($"已添加《{song.Title}》(标注为VIP曲目，正在检测是否支持试听...)", $"已新增《{song.Title}》(標註為VIP曲目，正在檢測是否支援試聽...)", $"Added [{song.Title}] (VIP track, checking preview...)")
                                        : RvL10n.L($"开始点播：《{song.Title} - {song.Artist}》", $"開始點播：《{song.Title} - {song.Artist}》", $"Now playing: [{song.Title} - {song.Artist}]"),
                                    true);
                            }
                        });
                        return;
                    }

                    if (parsed.Kind == RvParsedInputKind.NetEaseDjProgram)
                    {
                        var dj = await RvNetEaseApi.GetDjProgramAsync(parsed.Id).ConfigureAwait(false);
                        MainThreadQueue.Enqueue(() =>
                        {
                            IsSearchBusy = false;
                            if (dj == null)
                            {
                                LastSearchStatus = RvL10n.L($"未解析到电台节目 #{parsed.Id}", $"未解析到電台節目 #{parsed.Id}", $"Radio program #{parsed.Id} not found");
                                RvManager.ShowToast(LastSearchStatus, true);
                                return;
                            }
                            LastSearchStatus = RvL10n.L($"已解析电台节目：《{dj.Title}》", $"已解析電台節目：《{dj.Title}》", $"Resolved radio: [{dj.Title}]");
                            if (targetRv != null && targetRv.Vehicle != null)
                            {
                                PlayDirectTrack(targetRv, dj, addToPlaylist: true, broadcast: true);
                                RvManager.ShowToast(RvL10n.L($"开始播放电台节目：《{dj.Title}》", $"開始播放電台節目：《{dj.Title}》", $"Playing radio: [{dj.Title}]"), true);
                            }
                        });
                        return;
                    }

                    if (parsed.Kind == RvParsedInputKind.NetEasePlaylist)
                    {
                        var plRes = await RvNetEaseApi.GetPlaylistAsync(parsed.Id, maxTracks: 100).ConfigureAwait(false);
                        MainThreadQueue.Enqueue(() =>
                        {
                            IsSearchBusy = false;
                            if (!plRes.Success || plRes.Tracks.Count == 0)
                            {
                                LastSearchStatus = plRes.ErrorMessage;
                                RvManager.ShowToast(plRes.ErrorMessage, true);
                                return;
                            }
                            if (targetRv == null || targetRv.Vehicle == null || targetRv.Record == null) return;

                            targetRv.Record.MusicPlaylist ??= new List<RvMusicTrack>();
                            int added = 0;
                            int firstNewFreeIdx = -1;
                            for (int i = 0; i < plRes.Tracks.Count; i++)
                            {
                                var t = plRes.Tracks[i];
                                if (FindTrackIndex(targetRv.Record.MusicPlaylist, t) < 0)
                                {
                                    targetRv.Record.MusicPlaylist.Add(t);
                                    int curIdx = targetRv.Record.MusicPlaylist.Count - 1;
                                    if (firstNewFreeIdx < 0 && !t.IsVip) firstNewFreeIdx = curIdx;
                                    added++;
                                }
                            }
                            RvStatePersistence.SaveCurrentWorld();
                            LastPlaylistImportStatus = RvL10n.L(
                                $"歌单《{plRes.PlaylistName}》解析 {plRes.Tracks.Count} 首，新加入 {added} 首",
                                $"歌單《{plRes.PlaylistName}》解析 {plRes.Tracks.Count} 首，新加入 {added} 首",
                                $"Playlist [{plRes.PlaylistName}]: parsed {plRes.Tracks.Count}, added {added}");
                            LastSearchStatus = LastPlaylistImportStatus;
                            RvManager.ShowToast(LastPlaylistImportStatus, true);

                            var curCh = GetChannel(targetRv.Uid, createIfMissing: false);
                            bool idle = curCh == null || curCh.State == RvPlayState.Stopped || curCh.State == RvPlayState.Error;
                            if (idle && targetRv.Record.MusicPlaylist.Count > 0)
                            {
                                int pick = firstNewFreeIdx >= 0 ? firstNewFreeIdx : 0;
                                PlayTrackAt(targetRv, pick, broadcast: true);
                            }
                        });
                        return;
                    }

                    // Fallback: SearchKeyword
                    var found = await RvNetEaseApi.SearchSongsAsync(parsed.Text, limit: 15).ConfigureAwait(false);
                    MainThreadQueue.Enqueue(() =>
                    {
                        IsSearchBusy = false;
                        SearchResults.Clear();
                        SearchResults.AddRange(found);
                        LastSearchStatus = found.Count > 0
                            ? RvL10n.L($"搜索「{parsed.Text}」找到 {found.Count} 首（绿标免费可直接播）", $"搜尋「{parsed.Text}」找到 {found.Count} 首（綠標免費可直接播）", $"Search [{parsed.Text}]: {found.Count} results ([Free] playable)")
                            : RvL10n.L($"未找到与「{parsed.Text}」相关的歌曲", $"未找到與「{parsed.Text}」相關的歌曲", $"No songs found for [{parsed.Text}]");
                        onSearchResultReady?.Invoke();
                    });
                }
                catch (Exception ex)
                {
                    MainThreadQueue.Enqueue(() =>
                    {
                        IsSearchBusy = false;
                        LastSearchStatus = RvL10n.L("网络请求失败: ", "網路請求失敗: ", "Network request failed: ") + ex.Message;
                        RvManager.ShowToast(LastSearchStatus, true);
                    });
                }
            });
        }

        internal static void HandleNetMessage(string raw, bool isOnHost)
        {
            if (string.IsNullOrEmpty(raw) || !raw.StartsWith(NET_PREFIX, StringComparison.Ordinal)) return;
            string body = raw.Substring(NET_PREFIX.Length);
            string[] parts = body.Split('|');
            if (parts.Length < 2) return;

            string cmd = parts[0];
            int localId = GetLocalNetPlayerId();

            if (cmd == "REQ" && isOnHost)
            {
                if (int.TryParse(parts[1], out int reqSender) && reqSender != localId)
                {
                    BroadcastAllPlayingToNetwork();
                }
                return;
            }

            if (parts.Length < 4) return;
            if (!int.TryParse(parts[1], out int seq)) return;
            if (!int.TryParse(parts[2], out int senderId)) return;
            string rvUid = parts[3];
            if (string.IsNullOrEmpty(rvUid)) return;

            if (senderId == localId) return;

            string dedupKey = cmd + "|" + senderId + "|" + seq + "|" + rvUid;
            if (!RememberDedupKey(dedupKey)) return;

            if (isOnHost)
            {
                BroadcastNet(raw);
            }

            var liveRv = FindLiveRvByUid(rvUid);
            var ch = GetChannel(rvUid, createIfMissing: true);

            if (cmd == "STOP")
            {
                CancelActiveLoad(ch);
                try { ch.Source?.Stop(); } catch { }
                ch.State = RvPlayState.Stopped;
                ch.StatusHint = RvL10n.L("队友停止了播放", "隊友停止了播放", "Teammate stopped");
                return;
            }

            if (cmd == "PAUSE" && parts.Length >= 5)
            {
                int pos10 = ParseIntSafe(parts[4], 0);
                ch.PausePosSec = pos10 * 0.1f;
                ch.State = RvPlayState.Paused;
                ch.StatusHint = RvL10n.L("队友暂停了音乐", "隊友暫停了音樂", "Teammate paused");
                try { ch.Source?.Pause(); } catch { }
                return;
            }

            if (cmd == "RESUME" && parts.Length >= 5)
            {
                float pos = ParseIntSafe(parts[4], 0) * 0.1f;
                ch.SyncAnchorUtcSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
                ch.SyncBasePosSec = pos;
                ch.State = RvPlayState.Playing;
                ch.StatusHint = RvL10n.L("队友恢复播放", "隊友恢復播放", "Teammate resumed");
                if (ch.Source != null && ch.Clip != null)
                {
                    float cur = GetSourceSecondsSafe(ch.Source, ch.Clip);
                    if (Mathf.Abs(cur - pos) > 1.8f) SeekSecondsSafe(ch.Source, ch.Clip, pos);
                    try { ch.Source.UnPause(); } catch { }
                    if (!ch.Source.isPlaying)
                    {
                        SeekSecondsSafe(ch.Source, ch.Clip, pos);
                        try { ch.Source.Play(); } catch { }
                    }
                }
                return;
            }

            if (cmd == "CFG" && parts.Length >= 7)
            {
                float vol = Mathf.Clamp01(ParseIntSafe(parts[4], 72) / 100f);
                int loop = Mathf.Clamp(ParseIntSafe(parts[5], 0), 0, 2);
                bool attract = ParseIntSafe(parts[6], 0) == 1;
                ch.RemoteVol = vol;
                ch.RemoteLoopMode = loop;
                ch.RemoteAttract = attract;
                if (liveRv?.Record != null)
                {
                    liveRv.Record.MusicVolume = vol;
                    liveRv.Record.MusicLoopMode = loop;
                    liveRv.Record.MusicAttractZombies = attract;
                }
                return;
            }

            if (cmd == "PLAY" && parts.Length >= 13)
            {
                int srcKind = ParseIntSafe(parts[4], 0);
                string srcId = parts[5];
                float pos = ParseIntSafe(parts[6], 0) * 0.1f;
                float vol = Mathf.Clamp01(ParseIntSafe(parts[7], 72) / 100f);
                int loop = Mathf.Clamp(ParseIntSafe(parts[8], 0), 0, 2);
                bool attract = ParseIntSafe(parts[9], 0) == 1;
                int durSec = ParseIntSafe(parts[10], 0);
                string title = parts[11];
                string artist = parts[12];
                string optUrl = parts.Length >= 14 ? parts[13] : "";

                ch.RemoteVol = vol;
                ch.RemoteLoopMode = loop;
                ch.RemoteAttract = attract;
                if (liveRv?.Record != null)
                {
                    liveRv.Record.MusicVolume = vol;
                    liveRv.Record.MusicLoopMode = loop;
                    liveRv.Record.MusicAttractZombies = attract;
                }

                var syncTrack = new RvMusicTrack
                {
                    SourceKind = srcKind,
                    SourceId = srcId,
                    Title = string.IsNullOrEmpty(title) ? RvL10n.L("同步曲目", "同步曲目", "Synced Track") : title,
                    Artist = artist ?? "",
                    DurationSec = durSec,
                    IsVip = false,
                    CustomUrl = optUrl ?? "",
                };

                bool sameLoaded = ch.CurrentTrack != null && ch.CurrentTrack.Matches(syncTrack) && ch.Clip != null && ch.Source != null;
                if (sameLoaded && ch.State == RvPlayState.Playing)
                {
                    float localSec = GetSourceSecondsSafe(ch.Source, ch.Clip);
                    if (Mathf.Abs(localSec - pos) > 1.8f)
                    {
                        SeekSecondsSafe(ch.Source, ch.Clip, pos);
                    }
                    ch.SyncAnchorUtcSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
                    ch.SyncBasePosSec = pos;
                    return;
                }

                ch.SyncedRemoteOnly = true;
                StartLoadingTrack(ch, liveRv, syncTrack, pos, autoPlay: true);
            }
        }

        // ---------------------------------------------------------------------
        // Internal Core Logic
        // ---------------------------------------------------------------------

        private static void StartLoadingTrack(RvMusicChannel ch, RvVehicleAttachment rv, RvMusicTrack track, float startPosSec, bool autoPlay)
        {
            CancelActiveLoad(ch);
            try { ch.Source?.Stop(); } catch { }
            if (ch.Source != null) ch.Source.clip = null;
            if (ch.Clip != null)
            {
                UnityEngine.Object.Destroy(ch.Clip);
                ch.Clip = null;
            }

            ch.CurrentTrack = track.Clone();
            ch.Lyrics = new RvLyricSheet { FallbackTitle = $"{track.Title} - {track.Artist}" };
            ch.State = RvPlayState.Loading;
            ch.StatusHint = RvL10n.L("正在缓冲...", "正在緩衝...", "Buffering...");
            ch.SyncAnchorUtcSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
            ch.SyncBasePosSec = Mathf.Max(0f, startPosSec);
            ch.PendingSeekSec = Mathf.Max(0f, startPosSec);
            ch.AutoPlayAfterDecode = autoPlay;

            var cts = new CancellationTokenSource();
            ch.LoadCts = cts;
            var token = cts.Token;
            string localDir = GetLocalMusicDir();

            if ((track.SourceKind == (int)RvMusicSourceKind.NetEaseSong || track.SourceKind == (int)RvMusicSourceKind.NetEaseDj) &&
                long.TryParse(track.SourceId, out long lrcSongId) && lrcSongId > 0)
            {
                Task.Run(async () =>
                {
                    try
                    {
                        var sheet = await RvNetEaseApi.GetLyricsAsync(lrcSongId, $"{track.Title} - {track.Artist}", token).ConfigureAwait(false);
                        MainThreadQueue.Enqueue(() =>
                        {
                            if (!token.IsCancellationRequested && ch.LoadCts == cts)
                                ch.Lyrics = sheet;
                        });
                    }
                    catch { }
                }, token);
            }

            Task.Run(async () =>
            {
                try
                {
                    var res = await RvNetEaseApi.ResolveAndCacheAudioAsync(track, localDir, token).ConfigureAwait(false);
                    MainThreadQueue.Enqueue(() =>
                    {
                        if (token.IsCancellationRequested || ch.LoadCts != cts) return;
                        if (!res.Success)
                        {
                            ch.State = RvPlayState.Error;
                            ch.StatusHint = res.ErrorMessage;
                            ch.ConsecutiveFailCount++;
                            HandleTrackLoadOrDecodeFailure(ch, rv, res.ErrorMessage, autoRetryNext: !ch.SyncedRemoteOnly);
                            return;
                        }
                        BeginDecodeFromLocalFile(ch, res.LocalFilePath, res.Format);
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    MainThreadQueue.Enqueue(() =>
                    {
                        if (token.IsCancellationRequested || ch.LoadCts != cts) return;
                        ch.State = RvPlayState.Error;
                        ch.StatusHint = RvL10n.L("下载缓冲失败: ", "下載緩衝失敗: ", "Download failed: ") + ex.Message;
                        ch.ConsecutiveFailCount++;
                        HandleTrackLoadOrDecodeFailure(ch, rv, ch.StatusHint, autoRetryNext: false);
                    });
                }
            }, token);
        }

        private static void BeginDecodeFromLocalFile(RvMusicChannel ch, string localPath, RvAudioContainerFormat fmt)
        {
            DisposeUwr(ch);
            try
            {
                string fileUri = new Uri(localPath).AbsoluteUri;
                AudioType uType = ToUnityAudioType(fmt);
                var uwr = UnityWebRequestMultimedia.GetAudioClip(fileUri, uType);
                uwr.SendWebRequest();
                ch.ActiveUwr = uwr;
                ch.PendingFormat = fmt;
                ch.StatusHint = RvL10n.L("正在解码音频...", "正在解碼音訊...", "Decoding audio...");
            }
            catch (Exception ex)
            {
                ch.State = RvPlayState.Error;
                ch.StatusHint = RvL10n.L("启动音频解码失败: ", "啟動音訊解碼失敗: ", "Audio decode init failed: ") + ex.Message;
            }
        }

        private static void TickDecodeUwr(RvMusicChannel ch, double nowUtc)
        {
            var uwr = ch.ActiveUwr;
            if (uwr == null || !uwr.isDone) return;

            ch.ActiveUwr = null;
            AudioClip clip = null;
            bool ok = false;
            string err = "";
            try
            {
                if (uwr.result == UnityWebRequest.Result.Success)
                {
                    clip = DownloadHandlerAudioClip.GetContent(uwr);
                    ok = clip != null && clip.samples > 0 && clip.frequency > 0;
                    if (!ok) err = RvL10n.L("音频编码格式暂不受解码器支持", "音訊編碼格式暫不受解碼器支援", "Audio codec not supported");
                }
                else
                {
                    err = uwr.error ?? RvL10n.L("本地音频解码失败", "本地音訊解碼失敗", "Local audio decode failed");
                }
            }
            catch (Exception ex)
            {
                err = ex.Message;
            }
            finally
            {
                try { uwr.Dispose(); } catch { }
            }

            if (!ok)
            {
                if (clip != null) UnityEngine.Object.Destroy(clip);
                ch.State = RvPlayState.Error;
                ch.StatusHint = err;
                ch.ConsecutiveFailCount++;
                var live = FindLiveRvByUid(ch.RvUid);
                HandleTrackLoadOrDecodeFailure(ch, live, err, autoRetryNext: !ch.SyncedRemoteOnly);
                return;
            }

            ch.Clip = clip;
            ch.ConsecutiveFailCount = 0;
            if (ch.CurrentTrack != null && ch.CurrentTrack.DurationSec <= 0 && clip.length > 0.5f)
            {
                ch.CurrentTrack.DurationSec = Mathf.RoundToInt(clip.length);
            }

            if (ch.Source == null) return;
            ch.Source.clip = clip;

            float elapsed = Mathf.Max(0f, (float)(nowUtc - ch.SyncAnchorUtcSec));
            float startAt = ch.PendingSeekSec + elapsed;
            if (clip.length > 1f && startAt >= clip.length - 0.35f)
                startAt = 0f;

            SeekSecondsSafe(ch.Source, clip, startAt);
            if (ch.AutoPlayAfterDecode)
            {
                ch.State = RvPlayState.Playing;
                ch.StatusHint = RvL10n.L("播放中", "播放中", "Playing");
                ch.Source.Play();
                ch.NextNoteAt = Time.unscaledTime + 0.3f;
                ch.NextNoiseAt = Time.unscaledTime + 1.0f;
            }
            else
            {
                ch.State = RvPlayState.Paused;
                ch.PausePosSec = startAt;
                ch.StatusHint = RvL10n.L("已就绪(暂停)", "已就緒(暫停)", "Ready (Paused)");
            }
        }

        private static void HandleTrackLoadOrDecodeFailure(RvMusicChannel ch, RvVehicleAttachment liveRv, string msg, bool autoRetryNext)
        {
            if (liveRv != null && !ch.SyncedRemoteOnly)
            {
                var rec = liveRv.Record;
                if (autoRetryNext && rec?.MusicPlaylist != null && rec.MusicPlaylist.Count > 1 && ch.ConsecutiveFailCount < rec.MusicPlaylist.Count)
                {
                    RvManager.ShowToast(msg + RvL10n.L("，已自动顺延下一首～", "，已自動順延下一首～", " — skipping to next track..."), false);
                    int nextIdx = ComputeNextIndex(rec, 1, autoAdvance: true);
                    rec.MusicCurrentIndex = nextIdx;
                    StartLoadingTrack(ch, liveRv, rec.MusicPlaylist[nextIdx], 0f, autoPlay: true);
                    BroadcastPlay(liveRv.Uid, rec.MusicPlaylist[nextIdx], 0f, rec);
                    return;
                }
            }
            RvManager.ShowToast(msg, true);
        }

        private static void OnTrackNaturalFinished(RvMusicChannel ch, RvVehicleAttachment liveRv)
        {
            if (liveRv == null || liveRv.Record == null || ch.SyncedRemoteOnly)
            {
                ch.State = RvPlayState.Stopped;
                ch.StatusHint = RvL10n.L("播放结束", "播放結束", "Finished");
                return;
            }

            var rec = liveRv.Record;
            if (rec.MusicPlaylist == null || rec.MusicPlaylist.Count == 0)
            {
                ch.State = RvPlayState.Stopped;
                ch.StatusHint = RvL10n.L("播放结束", "播放結束", "Finished");
                return;
            }

            if (rec.MusicLoopMode == (int)RvMusicLoopMode.SingleLoop && ch.Source != null && ch.Clip != null)
            {
                ch.SyncAnchorUtcSec = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 0.001;
                ch.SyncBasePosSec = 0f;
                SeekSecondsSafe(ch.Source, ch.Clip, 0f);
                ch.Source.Play();
                BroadcastPlay(liveRv.Uid, ch.CurrentTrack, 0f, rec);
                return;
            }

            NextTrack(liveRv, broadcast: true, autoAdvance: true);
        }

        private static int ComputeNextIndex(RvPersistentRecord rec, int step, bool autoAdvance)
        {
            int count = rec.MusicPlaylist.Count;
            if (count <= 1) return 0;

            if (rec.MusicLoopMode == (int)RvMusicLoopMode.Shuffle)
            {
                int cur = Mathf.Clamp(rec.MusicCurrentIndex, 0, count - 1);
                int pick = UnityEngine.Random.Range(0, count);
                if (pick == cur) pick = (pick + 1) % count;
                return pick;
            }

            if (!autoAdvance || rec.MusicLoopMode != (int)RvMusicLoopMode.SingleLoop)
            {
                return ((rec.MusicCurrentIndex + step) % count + count) % count;
            }
            return Mathf.Clamp(rec.MusicCurrentIndex, 0, count - 1);
        }

        private static void EnsureAudioRoot()
        {
            if (_audioRoot != null) return;
            _audioRoot = new GameObject("ZedRV_MusicAudioRoot");
            _audioRoot.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(_audioRoot);
        }

        private static void CleanupChannel(RvMusicChannel ch, bool destroyGo)
        {
            if (ch == null) return;
            CancelActiveLoad(ch);
            try { ch.Source?.Stop(); } catch { }
            if (ch.Source != null) ch.Source.clip = null;
            if (ch.Clip != null)
            {
                UnityEngine.Object.Destroy(ch.Clip);
                ch.Clip = null;
            }
            if (destroyGo && ch.AudioGo != null)
            {
                UnityEngine.Object.Destroy(ch.AudioGo);
                ch.AudioGo = null;
                ch.Source = null;
            }
        }

        private static void CancelActiveLoad(RvMusicChannel ch)
        {
            try { ch.LoadCts?.Cancel(); } catch { }
            try { ch.LoadCts?.Dispose(); } catch { }
            ch.LoadCts = null;
            DisposeUwr(ch);
        }

        private static void DisposeUwr(RvMusicChannel ch)
        {
            if (ch.ActiveUwr == null) return;
            try { ch.ActiveUwr.Dispose(); } catch { }
            ch.ActiveUwr = null;
        }

        private static AudioType ToUnityAudioType(RvAudioContainerFormat fmt)
        {
            switch (fmt)
            {
                case RvAudioContainerFormat.OggVorbis: return AudioType.OGGVORBIS;
                case RvAudioContainerFormat.Wav: return AudioType.WAV;
                default: return AudioType.MPEG;
            }
        }

        private static float GetSourceSecondsSafe(AudioSource src, AudioClip clip)
        {
            if (src == null || clip == null || clip.frequency <= 0) return 0f;
            return Mathf.Clamp((float)src.timeSamples / clip.frequency, 0f, clip.length);
        }

        private static void SeekSecondsSafe(AudioSource src, AudioClip clip, float sec)
        {
            if (src == null || clip == null || clip.frequency <= 0 || clip.samples <= 0) return;
            int targetSample = Mathf.Clamp((int)(sec * clip.frequency), 0, Math.Max(0, clip.samples - 1));
            src.timeSamples = targetSample;
        }

        private static RvVehicleAttachment FindLiveRvByUid(string uid)
        {
            if (string.IsNullOrEmpty(uid)) return null;
            for (int i = 0; i < LiveRvScratch.Count; i++)
            {
                var rv = LiveRvScratch[i];
                if (rv != null && rv.Vehicle != null && string.Equals(rv.Uid, uid, StringComparison.Ordinal))
                    return rv;
            }
            return null;
        }

        private static float GetChannelUserVolume(RvMusicChannel ch, RvVehicleAttachment liveRv)
        {
            if (liveRv?.Record != null) return Mathf.Clamp01(liveRv.Record.MusicVolume);
            return Mathf.Clamp01(ch.RemoteVol);
        }

        private static float ComputeGameMasterAudioScale(bool inGameWorld)
        {
            if (!inGameWorld) return 0f;

            float listenerVol = 1f;
            try { listenerVol = AudioListener.volume; } catch { }
            if (listenerVol <= 0.001f) return 0f;

            float catScale = 1f;
            try
            {
                float amb = AudioController.CategoryVolume(AudioCategory.Ambience);
                float sfx = AudioController.CategoryVolume(AudioCategory.Sfx);
                float bgm = GameController.instance != null ? GameController.instance.bgmVolume : 0f;
                catScale = Mathf.Max(amb, Mathf.Max(sfx, bgm));
            }
            catch { }

            return Mathf.Clamp01(listenerVol * catScale);
        }

        private static void SyncBackgroundAudioOverride(bool needBackground)
        {
            try
            {
                if (needBackground)
                {
                    if (!_bgAudioOverrideActive)
                    {
                        _savedRunInBackground = Application.runInBackground;
                        _bgAudioOverrideActive = true;
                    }
                    if (!Application.runInBackground)
                    {
                        Application.runInBackground = true;
                    }
                }
                else
                {
                    ReleaseBackgroundAudioOverride();
                }
            }
            catch { }
        }

        private static void ReleaseBackgroundAudioOverride()
        {
            try
            {
                if (!_bgAudioOverrideActive) return;
                _bgAudioOverrideActive = false;
                Application.runInBackground = _savedRunInBackground;
            }
            catch { }
        }

        private static float ComputeDistanceFactor(HumanCharacterController player, RvVehicleAttachment rv)
        {
            if (player == null || rv == null || rv.Vehicle == null) return 0f;

            if (player.isDriving && player.drivingVehicle == rv.Vehicle)
                return 1f;
            if (RvManager.LocalPlayerCurrentRv == rv)
                return 1f;
            if (rv.CabinCtrl != null && rv.CabinCtrl.IsLocalOnRoofDeck)
                return 1f;

            Vector2 rvPos = GetRvSoundWorldPos(rv);
            float dist = Vector2.Distance((Vector2)player.transform.position, rvPos);
            sbyte pZ = player.characterData != null ? player.characterData.zLevel : (sbyte)0;
            sbyte rZ = rv.Vehicle.vehicleData != null ? rv.Vehicle.vehicleData.zLevel : (sbyte)0;
            float zScale = Math.Abs(pZ - rZ) > 1 ? 0.35f : (pZ != rZ ? 0.65f : 1f);

            if (dist <= 8f) return 0.95f * zScale;
            if (dist >= 34f) return 0f;
            float t = 1f - (dist - 8f) / 26f;
            return 0.95f * Mathf.Pow(t, 1.6f) * zScale;
        }

        private static Vector2 GetRvSoundWorldPos(RvVehicleAttachment rv)
        {
            if (rv?.CabinCtrl != null) return rv.CabinCtrl.GetCabinCenterWorld();
            return rv.Vehicle.transform.position;
        }

        private static void TickMusicZombieNoise(RvMusicChannel ch, RvVehicleAttachment rv)
        {
            if (rv?.Record == null || rv.Vehicle == null) return;
            bool attract = ch.SyncedRemoteOnly ? ch.RemoteAttract : rv.Record.MusicAttractZombies;
            if (!attract || GetChannelUserVolume(ch, rv) <= 0.05f) return;

            bool isNetHostOrSingle = ZedZone.Net.NetworkManager.instance == null ||
                                     !ZedZone.Net.NetworkManager.isOnline ||
                                     ZedZone.Net.NetworkManager.isHost;
            if (!isNetHostOrSingle) return;

            float now = Time.unscaledTime;
            if (now < ch.NextNoiseAt) return;
            ch.NextNoiseAt = now + 2.6f;

            try
            {
                Vector2 pos = GetRvSoundWorldPos(rv);
                sbyte z = rv.Vehicle.vehicleData != null ? rv.Vehicle.vehicleData.zLevel : (sbyte)0;
                float radius = Mathf.Lerp(10f, 28f, GetChannelUserVolume(ch, rv));
                GameController.instance?.PlayerNoise(new Vector3(pos.x, pos.y, 0f), radius, false, false, z, null);
            }
            catch { }
        }

        private static void TickNoteParticles(RvMusicChannel ch, RvVehicleAttachment rv, HumanCharacterController player)
        {
            if (player == null || rv == null || rv.Vehicle == null) return;
            float now = Time.unscaledTime;
            if (now < ch.NextNoteAt) return;
            ch.NextNoteAt = now + 0.90f;

            if (ActiveNotes.Count >= 10) return;
            Vector2 center = GetRvSoundWorldPos(rv);
            if (Vector2.Distance((Vector2)player.transform.position, center) > 32f) return;

            EnsureNoteSprites();
            bool useDouble = UnityEngine.Random.value > 0.45f;
            Sprite sp = useDouble ? _noteSpriteDouble : _noteSpriteSingle;
            if (sp == null) return;

            float rx = UnityEngine.Random.Range(-1.4f, 1.4f);
            float ry = rv.IsParked ? 1.55f : 1.15f;
            Vector3 spawnPos = new Vector3(center.x + rx, center.y + ry, 0f);

            var go = new GameObject("ZedRV_NoteFX");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.position = spawnPos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sp;
            sr.sortingLayerName = "Character";
            sr.sortingOrder = 180;

            Color tint = useDouble
                ? new Color(1.0f, 0.84f, 0.42f, 0.92f)
                : new Color(0.98f, 0.95f, 0.78f, 0.92f);
            sr.color = tint;

            ActiveNotes.Add(new RvFloatingNote
            {
                Go = go,
                Sr = sr,
                SpawnTime = now,
                LifeTime = 1.75f,
                BasePos = spawnPos,
                Phase = UnityEngine.Random.Range(0f, 6.28f),
                DriftX = UnityEngine.Random.Range(-0.22f, 0.22f),
                BaseColor = tint,
            });
        }

        private static void UpdateFloatingNotes()
        {
            float now = Time.unscaledTime;
            for (int i = ActiveNotes.Count - 1; i >= 0; i--)
            {
                var n = ActiveNotes[i];
                if (n.Go == null || n.Sr == null)
                {
                    ActiveNotes.RemoveAt(i);
                    continue;
                }
                float age = now - n.SpawnTime;
                if (age >= n.LifeTime)
                {
                    UnityEngine.Object.Destroy(n.Go);
                    ActiveNotes.RemoveAt(i);
                    continue;
                }
                float t = age / n.LifeTime;
                float xOff = n.DriftX * age + Mathf.Sin(age * 4.2f + n.Phase) * 0.14f;
                float yOff = age * 0.88f;
                n.Go.transform.position = new Vector3(n.BasePos.x + xOff, n.BasePos.y + yOff, 0f);
                var c = n.BaseColor;
                c.a = t < 0.2f ? (t / 0.2f) * 0.92f : (1f - (t - 0.2f) / 0.8f) * 0.92f;
                n.Sr.color = c;
            }
        }

        private static void EnsureNoteSprites()
        {
            if (_noteSpriteSingle != null && _noteSpriteDouble != null) return;

            string[] singleMask =
            {
                "................",
                ".......###......",
                ".......#####....",
                ".......##..###..",
                ".......##....##.",
                ".......##.......",
                ".......##.......",
                ".......##.......",
                "....#####.......",
                "..#######.......",
                ".########.......",
                ".########.......",
                "..######........",
                "....###.........",
                "................",
                "................",
            };

            string[] doubleMask =
            {
                "................",
                ".....#########..",
                ".....#########..",
                ".....##.....##..",
                ".....##.....##..",
                ".....##.....##..",
                ".....##.....##..",
                "..#####..#####..",
                ".######.######..",
                ".######.######..",
                "..####...####...",
                "................",
                "................",
                "................",
                "................",
                "................",
            };

            _noteSpriteSingle = CreatePixelMaskSprite("ZedRV_NoteSingle", singleMask);
            _noteSpriteDouble = CreatePixelMaskSprite("ZedRV_NoteDouble", doubleMask);
        }

        private static Sprite CreatePixelMaskSprite(string name, string[] rows)
        {
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            var pixels = new Color32[256];
            Color32 fill = new Color32(255, 255, 255, 255);
            Color32 outline = new Color32(36, 26, 12, 210);

            for (int y = 0; y < 16; y++)
            {
                string row = rows[15 - y];
                for (int x = 0; x < 16; x++)
                {
                    if (row[x] == '#')
                    {
                        pixels[y * 16 + x] = fill;
                    }
                    else if (HasNeighborHash(rows, 15 - y, x))
                    {
                        pixels[y * 16 + x] = outline;
                    }
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 32f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            sp.name = name;
            return sp;
        }

        private static bool HasNeighborHash(string[] rows, int ry, int x)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int ny = ry + dy;
                if (ny < 0 || ny >= 16) continue;
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx;
                    if (nx < 0 || nx >= 16) continue;
                    if (rows[ny][nx] == '#') return true;
                }
            }
            return false;
        }

        private static void TickMultiplayerJoinSync()
        {
            var nm = ZedZone.Net.NetworkManager.instance;
            if (nm == null || !ZedZone.Net.NetworkManager.isOnline)
            {
                _clientSyncRequested = false;
                return;
            }
            if (ZedZone.Net.NetworkManager.isClient && !_clientSyncRequested && Time.unscaledTime >= _nextSyncReqRetryAt)
            {
                _clientSyncRequested = true;
                _nextSyncReqRetryAt = Time.unscaledTime + 5f;
                int localId = GetLocalNetPlayerId();
                BroadcastNet($"{NET_PREFIX}REQ|{localId}");
            }
        }

        private static void BroadcastAllPlayingToNetwork()
        {
            foreach (var kv in Channels)
            {
                var ch = kv.Value;
                if (ch == null || ch.CurrentTrack == null) continue;
                if (ch.State != RvPlayState.Playing && ch.State != RvPlayState.Paused && ch.State != RvPlayState.Loading)
                    continue;
                var liveRv = FindLiveRvByUid(ch.RvUid);
                float pos = GetCurrentPlaybackSeconds(ch);
                float vol = GetChannelUserVolume(ch, liveRv);
                int loop = liveRv?.Record != null ? liveRv.Record.MusicLoopMode : ch.RemoteLoopMode;
                bool attract = liveRv?.Record != null ? liveRv.Record.MusicAttractZombies : ch.RemoteAttract;
                BroadcastPlayInternal(ch.RvUid, ch.CurrentTrack, pos, vol, loop, attract);
                if (ch.State == RvPlayState.Paused) BroadcastSimple("PAUSE", ch.RvUid, pos);
            }
        }

        private static void BroadcastPlay(string rvUid, RvMusicTrack tr, float posSec, RvPersistentRecord rec)
        {
            if (tr == null || rec == null) return;
            BroadcastPlayInternal(rvUid, tr, posSec, rec.MusicVolume, rec.MusicLoopMode, rec.MusicAttractZombies);
        }

        private static void BroadcastPlayInternal(string rvUid, RvMusicTrack tr, float posSec, float vol, int loop, bool attract)
        {
            if (!IsOnlineAndReady()) return;
            int seq = Interlocked.Increment(ref _localSeqCounter);
            int sender = GetLocalNetPlayerId();
            int pos10 = Mathf.Max(0, Mathf.RoundToInt(posSec * 10f));
            int vol100 = Mathf.Clamp(Mathf.RoundToInt(vol * 100f), 0, 100);
            int att01 = attract ? 1 : 0;
            string sid = SanitizeField(tr.SourceId, 40);
            string title = SanitizeField(tr.Title, 22);
            string artist = SanitizeField(tr.Artist, 14);
            string url = tr.SourceKind == (int)RvMusicSourceKind.DirectUrl ? SanitizeField(tr.CustomUrl, 120) : "";

            string msg = $"{NET_PREFIX}PLAY|{seq}|{sender}|{SanitizeField(rvUid, 18)}|{tr.SourceKind}|{sid}|{pos10}|{vol100}|{loop}|{att01}|{tr.DurationSec}|{title}|{artist}|{url}";
            BroadcastNet(msg);
        }

        private static void BroadcastSimple(string cmd, string rvUid, float posSec)
        {
            if (!IsOnlineAndReady()) return;
            int seq = Interlocked.Increment(ref _localSeqCounter);
            int sender = GetLocalNetPlayerId();
            int pos10 = Mathf.Max(0, Mathf.RoundToInt(posSec * 10f));
            string msg = cmd == "STOP"
                ? $"{NET_PREFIX}STOP|{seq}|{sender}|{SanitizeField(rvUid, 18)}"
                : $"{NET_PREFIX}{cmd}|{seq}|{sender}|{SanitizeField(rvUid, 18)}|{pos10}";
            BroadcastNet(msg);
        }

        private static void BroadcastConfig(string rvUid, RvPersistentRecord rec)
        {
            if (rec == null || !IsOnlineAndReady()) return;
            int seq = Interlocked.Increment(ref _localSeqCounter);
            int sender = GetLocalNetPlayerId();
            int vol100 = Mathf.Clamp(Mathf.RoundToInt(rec.MusicVolume * 100f), 0, 100);
            int att01 = rec.MusicAttractZombies ? 1 : 0;
            string msg = $"{NET_PREFIX}CFG|{seq}|{sender}|{SanitizeField(rvUid, 18)}|{vol100}|{rec.MusicLoopMode}|{att01}";
            BroadcastNet(msg);
        }

        private static bool IsOnlineAndReady()
        {
            return ZedRvDirectNet.IsOnline();
        }

        private static int GetLocalNetPlayerId()
        {
            try { return ZedZone.Net.NetworkManager.instance != null ? ZedZone.Net.NetworkManager.instance.localPlayerId : 0; }
            catch { return 0; }
        }

        private static void BroadcastNet(string payload)
        {
            try
            {
                if (!IsOnlineAndReady()) return;
                ZedRvDirectNet.SendText(payload);
            }
            catch { }
        }

        private static bool RememberDedupKey(string key)
        {
            if (!DedupNetIds.Add(key)) return false;
            DedupNetOrder.Enqueue(key);
            while (DedupNetOrder.Count > 120)
            {
                string old = DedupNetOrder.Dequeue();
                DedupNetIds.Remove(old);
            }
            return true;
        }

        private static string SanitizeField(string raw, int maxLen)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string clean = raw.Replace('|', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (clean.Length > maxLen) clean = clean.Substring(0, maxLen);
            return clean;
        }

        private static int FindTrackIndex(List<RvMusicTrack> list, RvMusicTrack target)
        {
            if (list == null || target == null) return -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (target.Matches(list[i])) return i;
            }
            return -1;
        }

        private static string GuessTitleFromUrl(string url)
        {
            try
            {
                var uri = new Uri(url);
                string fn = Path.GetFileNameWithoutExtension(uri.AbsolutePath);
                if (!string.IsNullOrWhiteSpace(fn)) return Uri.UnescapeDataString(fn);
                return uri.Host;
            }
            catch { return RvL10n.L("网络直链音频", "網路直鏈音訊", "Direct Stream"); }
        }

        private static int ParseIntSafe(string s, int defVal)
        {
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : defVal;
        }
    }
}
