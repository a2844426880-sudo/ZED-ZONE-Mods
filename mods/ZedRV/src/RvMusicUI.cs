using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    internal static class RvMusicUI
    {
        private const int PLAYLIST_PAGE_SIZE = 7;
        private const int SEARCH_PAGE_SIZE = 7;

        private static int _listTab; // 0 = RV Playlist, 1 = Search Results
        private static int _playlistPage;
        private static int _searchPage;

        private static Il2CppStructArray<Vector3> _cornerBuf;
        private static GUIStyle _stLyricLine;
        private static GUIStyle _stLyricMini;
        private static GUIStyle _stBadgeWarn;

        private static void EnsureMusicStyles()
        {
            RvHudAndUpgradeUI.EnsureStylesPublic();
            if (_stLyricLine != null) return;

            _stLyricLine = new GUIStyle(RvHudAndUpgradeUI.StBody);
            _stLyricLine.wordWrap = false;
            _stLyricLine.fontSize = 13;
            _stLyricLine.alignment = TextAnchor.MiddleLeft;
            _stLyricLine.normal.textColor = new Color(1.0f, 0.90f, 0.62f, 1f);

            _stLyricMini = new GUIStyle(_stLyricLine);
            _stLyricMini.fontSize = 12;
            _stLyricMini.alignment = TextAnchor.MiddleCenter;

            _stBadgeWarn = new GUIStyle(RvHudAndUpgradeUI.StSub);
            _stBadgeWarn.fontSize = 11;
            _stBadgeWarn.alignment = TextAnchor.MiddleRight;
            _stBadgeWarn.normal.textColor = new Color(0.95f, 0.66f, 0.28f, 1f);
        }

        // ---------------------------------------------------------------------
        // 1. DrivingPanel Side Mini Car-Audio Bar
        // ---------------------------------------------------------------------

        internal static void DrawDrivingMiniBar(HumanCharacterController player, List<Rect> frameRects)
        {
            if (player == null || !player.isDriving || player.drivingVehicle == null) return;
            if (!RvVehicleAttachment.TryGet(player.drivingVehicle, out var rv) || rv.Record == null) return;

            EnsureMusicStyles();
            var rec = rv.Record;
            var ch = RvMusicSystem.GetChannel(rv.Uid, createIfMissing: false);

            bool showLyrics = rec.MusicShowLyrics;
            float barW = 356f;
            float barH = showLyrics ? 88f : 66f;
            Rect barRect = ComputeDrivingMiniBarRect(barW, barH);
            frameRects?.Add(barRect);

            // Outer Frame
            RvHudAndUpgradeUI.DrawFilledRectPublic(barRect, RvHudAndUpgradeUI.StPanel);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(barRect.x, barRect.y, barRect.width, 1f), RvHudAndUpgradeUI.StBorderLine);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(barRect.x, barRect.yMax - 1f, barRect.width, 1f), RvHudAndUpgradeUI.StBorderLine);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(barRect.x, barRect.y, 1f, barRect.height), RvHudAndUpgradeUI.StBorderLine);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(barRect.xMax - 1f, barRect.y, 1f, barRect.height), RvHudAndUpgradeUI.StBorderLine);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(barRect.x + 1f, barRect.y + 1f, 3f, barRect.height - 2f), RvHudAndUpgradeUI.StAmberStrip);

            float ix = barRect.x + 9f;
            float iw = barRect.width - 16f;
            float y = barRect.y + 4f;

            // Header Title + Status Badge
            string headText;
            if (ch != null && ch.CurrentTrack != null && ch.State != RvPlayState.Stopped)
            {
                string artist = string.IsNullOrEmpty(ch.CurrentTrack.Artist) ? "" : (" - " + ch.CurrentTrack.Artist);
                headText = TruncateLabel($"♪ {ch.CurrentTrack.Title}{artist}", RvL10n.IsEn ? 30 : 24);
            }
            else
            {
                headText = $"♪ {rv.GetShortDisplayTitle()} · " + RvL10n.L("车载音响待机", "車載音響待機", "Audio Standby");
            }

            string badgeText = "";
            if (ch != null && ch.State == RvPlayState.Loading) badgeText = RvL10n.L("缓冲中", "緩衝中", "Loading");
            else if (ch != null && ch.State == RvPlayState.Error) badgeText = RvL10n.L("加载失败", "載入失敗", "Error");
            else if (rec.MusicAttractZombies && ch != null && ch.State == RvPlayState.Playing) badgeText = RvL10n.L("引怪ON", "引怪ON", "Lure ON");
            else if (ZedZone.Net.NetworkManager.instance != null && ZedZone.Net.NetworkManager.isOnline) badgeText = RvL10n.L("联机同步", "連線同步", "Co-op Sync");

            GUI.Label(new Rect(ix, y, iw - 72f, 20f), headText,
                (ch != null && ch.State == RvPlayState.Playing) ? RvHudAndUpgradeUI.StGood : RvHudAndUpgradeUI.StBody);
            if (!string.IsNullOrEmpty(badgeText))
            {
                GUI.Label(new Rect(ix + iw - 70f, y, 70f, 20f), badgeText, _stBadgeWarn);
            }
            y += 20f;

            // Progress Bar
            float curSec = RvMusicSystem.GetCurrentPlaybackSeconds(ch);
            float durSec = RvMusicSystem.GetCurrentTrackDurationSeconds(ch);
            float ratio = durSec > 0.2f ? Mathf.Clamp01(curSec / durSec) : 0f;
            RvHudAndUpgradeUI.DrawProgressBarPublic(new Rect(ix, y, iw, 4f), ratio, RvHudAndUpgradeUI.StBarAmber);
            y += 7f;

            // Real-time Rolling Lyric Row (optional via rec.MusicShowLyrics)
            if (showLyrics)
            {
                string lrcDisplay;
                if (ch != null && ch.State == RvPlayState.Playing && ch.Lyrics != null)
                {
                    ch.Lyrics.GetLineAt(curSec, out string lrcMain, out string lrcTrans);
                    lrcDisplay = !string.IsNullOrEmpty(lrcTrans)
                        ? TruncateLabel($"{lrcMain} / {lrcTrans}", 34)
                        : TruncateLabel(lrcMain, 34);
                }
                else if (ch != null && ch.State == RvPlayState.Loading)
                {
                    lrcDisplay = TruncateLabel(ch.StatusHint, 34);
                }
                else if (ch != null && ch.State == RvPlayState.Paused)
                {
                    lrcDisplay = $"[{RvL10n.L("已暂停", "已暫停", "Paused")}] {FormatSec(curSec)} / {FormatSec(durSec)}";
                }
                else
                {
                    lrcDisplay = RvL10n.L(
                        "点击右侧【点歌台】或按 [U] 导入网易云歌曲/歌单",
                        "點擊右側【點歌台】或按 [U] 匯入網易雲歌曲/歌單",
                        "Click [Music] or press [U] for NetEase / local tracks");
                }

                GUI.Label(new Rect(ix, y, iw, 20f), lrcDisplay, _stLyricLine);
                y += 22f;
            }

            // Bottom Control Row (6 buttons)
            bool isPlaying = ch != null && ch.State == RvPlayState.Playing;
            float gap = 4f;
            float wPrev = 44f;
            float wPlay = 56f;
            float wNext = 44f;
            float wVol = 62f;
            float wLrc = 36f;
            float wHall = iw - (wPrev + wPlay + wNext + wVol + wLrc + gap * 5f);
            float btnH = 24f;
            float bx = ix;

            if (GUI.Button(new Rect(bx, y, wPrev, btnH), RvL10n.L("上首", "上首", "Prev"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.PrevTrack(rv, broadcast: true);
            }
            bx += wPrev + gap;

            if (GUI.Button(new Rect(bx, y, wPlay, btnH),
                isPlaying ? RvL10n.L("暂停", "暫停", "Pause") : RvL10n.L("播放", "播放", "Play"),
                isPlaying ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.TogglePlayPause(rv, broadcast: true);
            }
            bx += wPlay + gap;

            if (GUI.Button(new Rect(bx, y, wNext, btnH), RvL10n.L("下首", "下首", "Next"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.NextTrack(rv, broadcast: true);
            }
            bx += wNext + gap;

            int volPct = Mathf.RoundToInt(rec.MusicVolume * 100f);
            string volStr = volPct == 0
                ? RvL10n.L("静音", "靜音", "Mute")
                : RvL10n.L($"音{volPct}%", $"音{volPct}%", $"V:{volPct}%");
            if (GUI.Button(new Rect(bx, y, wVol, btnH), volStr, RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.CycleVolumePreset(rv);
            }
            bx += wVol + gap;

            if (GUI.Button(new Rect(bx, y, wLrc, btnH), RvL10n.L("词", "詞", "Lyr"), showLyrics ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.ToggleShowLyrics(rv);
            }
            bx += wLrc + gap;

            bool hallOpen = RvHudAndUpgradeUI.MusicPanelOpen;
            if (GUI.Button(new Rect(bx, y, wHall, btnH), RvL10n.L("点歌台", "點歌台", "Music"), RvHudAndUpgradeUI.StBtnPrimary))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                if (hallOpen) RvHudAndUpgradeUI.CloseAllModals();
                else RvHudAndUpgradeUI.OpenMusicPanel(rv);
            }
        }

        // ---------------------------------------------------------------------
        // 2. Cabin / Roof Top Compact Floating Lyric Strip (when not driving)
        // ---------------------------------------------------------------------

        internal static void DrawCabinFloatingLyricBar(HumanCharacterController player, List<Rect> frameRects)
        {
            if (player == null || player.isDriving) return;
            if (RvHudAndUpgradeUI.IsAnyModalOpen) return;

            var rv = RvManager.LocalPlayerCurrentRv;
            if (rv == null || rv.Record == null || !rv.Record.MusicShowLyrics) return;

            var ch = RvMusicSystem.GetChannel(rv.Uid, createIfMissing: false);
            if (ch == null || (ch.State != RvPlayState.Playing && ch.State != RvPlayState.Loading)) return;

            EnsureMusicStyles();

            float logW = RvHudAndUpgradeUI.UiScreenW;
            float w = Mathf.Min(540f, logW - 300f);
            if (w < 320f) w = 320f;
            float h = 38f;
            float x = (logW - w) * 0.5f;
            float y = 14f;
            Rect r = new Rect(x, y, w, h);
            frameRects?.Add(r);

            RvHudAndUpgradeUI.DrawFilledRectPublic(r, RvHudAndUpgradeUI.StPanel);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(r.x, r.y, r.width, 1f), RvHudAndUpgradeUI.StBorderLine);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(r.x, r.yMax - 1f, r.width, 1f), RvHudAndUpgradeUI.StBorderLine);
            RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(r.x, r.y, 3f, r.height), RvHudAndUpgradeUI.StAmberStrip);

            float curSec = RvMusicSystem.GetCurrentPlaybackSeconds(ch);
            string txt;
            if (ch.State == RvPlayState.Loading)
            {
                txt = RvL10n.L("♪ 正在缓冲：", "♪ 正在緩衝：", "♪ Buffering: ") + (ch.CurrentTrack?.Title ?? "...");
            }
            else if (ch.Lyrics != null)
            {
                ch.Lyrics.GetLineAt(curSec, out string lrcMain, out string lrcTrans);
                string songPrefix = ch.CurrentTrack != null ? TruncateLabel(ch.CurrentTrack.Title, 12) + " · " : "";
                txt = !string.IsNullOrEmpty(lrcTrans)
                    ? TruncateLabel($"♪ {songPrefix}{lrcMain} / {lrcTrans}", 38)
                    : TruncateLabel($"♪ {songPrefix}{lrcMain}", 38);
            }
            else
            {
                txt = $"♪ {ch.CurrentTrack?.Title ?? RvL10n.L("车载音乐", "車載音樂", "Car Audio")}";
            }

            GUI.Label(new Rect(r.x + 10f, r.y + 6f, r.width - 160f, 26f), txt, _stLyricLine);

            float bx = r.xMax - 146f;
            if (GUI.Button(new Rect(bx, r.y + 7f, 46f, 24f), RvL10n.L("暂停", "暫停", "Pause"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.TogglePlayPause(rv, broadcast: true);
            }
            if (GUI.Button(new Rect(bx + 50f, r.y + 7f, 50f, 24f), RvL10n.L("点歌", "點歌", "Music"), RvHudAndUpgradeUI.StBtnPrimary))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvHudAndUpgradeUI.OpenMusicPanel(rv);
            }
            if (GUI.Button(new Rect(bx + 104f, r.y + 7f, 36f, 24f), RvL10n.L("隐", "隱", "Hide"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.ToggleShowLyrics(rv);
            }
        }

        // ---------------------------------------------------------------------
        // 3. Full Music Hall Content (Shared between Dashboard Tab 2 & Modal)
        // ---------------------------------------------------------------------

        internal static void DrawMusicHallContent(Rect area, RvVehicleAttachment rv, bool isStandaloneModal)
        {
            if (rv == null || rv.Record == null) return;
            EnsureMusicStyles();

            var rec = rv.Record;
            rec.MusicPlaylist ??= new List<RvMusicTrack>();
            var ch = RvMusicSystem.GetChannel(rv.Uid, createIfMissing: false);

            float px = area.x + 8f;
            float pw = area.width - 16f;
            float y = area.y + 6f;

            // --- A. Now Playing Card (130px) ---
            Rect nowCard = new Rect(px, y, pw, 130f);
            RvHudAndUpgradeUI.DrawFilledRectPublic(nowCard, RvHudAndUpgradeUI.StPanel);

            string curTitle;
            if (ch != null && ch.CurrentTrack != null)
            {
                string srcTag = GetSourceBadge((RvMusicSourceKind)ch.CurrentTrack.SourceKind);
                string art = string.IsNullOrEmpty(ch.CurrentTrack.Artist) ? "" : (" - " + ch.CurrentTrack.Artist);
                curTitle = TruncateLabel(
                    RvL10n.L("正在播放：", "正在播放：", "Now Playing: ") + $"{ch.CurrentTrack.Title}{art}  {srcTag}",
                    RvL10n.IsEn ? 48 : 38);
            }
            else
            {
                curTitle = RvL10n.L(
                    "车载音响待机中 · 支持网易云单曲/歌单、搜歌与本地音乐",
                    "車載音響待機中 · 支援網易雲單曲/歌單、搜歌與本地音樂",
                    "Car Audio Standby · Supports NetEase tracks/playlists, search & local audio");
            }

            string stateStr = ch != null ? ch.StatusHint : RvL10n.L("待机", "待機", "Standby");
            if (string.IsNullOrEmpty(stateStr))
                stateStr = ch != null && ch.State == RvPlayState.Playing ? RvL10n.L("播放中", "播放中", "Playing") : RvL10n.L("待机", "待機", "Standby");
            GUI.Label(new Rect(nowCard.x + 10f, nowCard.y + 4f, nowCard.width - 140f, 22f), curTitle,
                (ch != null && ch.State == RvPlayState.Playing) ? RvHudAndUpgradeUI.StGood : RvHudAndUpgradeUI.StBody);
            GUI.Label(new Rect(nowCard.xMax - 134f, nowCard.y + 4f, 124f, 22f), TruncateLabel(stateStr, 16), RvHudAndUpgradeUI.StSubRight);

            // Seekable Progress Bar + Time Readout
            float curSec = RvMusicSystem.GetCurrentPlaybackSeconds(ch);
            float durSec = RvMusicSystem.GetCurrentTrackDurationSeconds(ch);
            float prog = durSec > 0.2f ? Mathf.Clamp01(curSec / durSec) : 0f;
            Rect seekRect = new Rect(nowCard.x + 10f, nowCard.y + 30f, nowCard.width - 118f, 10f);
            RvHudAndUpgradeUI.DrawProgressBarPublic(seekRect, prog, RvHudAndUpgradeUI.StBarAmber);
            GUI.Label(new Rect(seekRect.xMax + 8f, nowCard.y + 25f, 96f, 20f),
                $"{FormatSec(curSec)} / {FormatSec(durSec)}", RvHudAndUpgradeUI.StSubRight);

            var curEv = Event.current;
            if (curEv != null && curEv.type == EventType.MouseDown && curEv.button == 0 &&
                seekRect.Contains(curEv.mousePosition) && durSec > 1f && ch != null && ch.Clip != null)
            {
                float clickRatio = Mathf.Clamp01((curEv.mousePosition.x - seekRect.x) / seekRect.width);
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.SeekTo(rv, clickRatio * durSec, broadcast: true);
                curEv.Use();
            }

            // Lyric Preview Line inside Card
            string lrcPreview;
            if (ch != null && ch.State == RvPlayState.Playing && ch.Lyrics != null)
            {
                ch.Lyrics.GetLineAt(curSec, out string l1, out string l2);
                lrcPreview = !string.IsNullOrEmpty(l2) ? $"♪ {l1}   ({l2})" : $"♪ {l1}";
            }
            else if (!string.IsNullOrEmpty(RvMusicSystem.LastPlaylistImportStatus))
            {
                lrcPreview = RvMusicSystem.LastPlaylistImportStatus;
            }
            else
            {
                lrcPreview = RvL10n.L(
                    "联机房车全员同听已就绪：任一队友点歌后，附近队友自动后台缓存对齐播放！",
                    "連線房車全員同聽已就緒：任一隊友點歌後，附近隊友自動後台快取對齊播放！",
                    "Co-op synced cabin audio ready: nearby teammates auto-sync to your queue!");
            }
            GUI.Label(new Rect(nowCard.x + 10f, nowCard.y + 45f, nowCard.width - 20f, 20f),
                TruncateLabel(lrcPreview, RvL10n.IsEn ? 62 : 44), _stLyricLine);

            // Playback Transport & Volume Row (y + 68)
            float ry1 = nowCard.y + 69f;
            float rx = nowCard.x + 10f;
            if (GUI.Button(new Rect(rx, ry1, 58f, 26f), RvL10n.L("上一首", "上一首", "Prev"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.PrevTrack(rv, broadcast: true);
            }
            rx += 62f;

            bool isPlaying = ch != null && ch.State == RvPlayState.Playing;
            if (GUI.Button(new Rect(rx, ry1, 76f, 26f),
                isPlaying ? RvL10n.L("暂停", "暫停", "Pause") : RvL10n.L("播放", "播放", "Play"),
                RvHudAndUpgradeUI.StBtnPrimary))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.TogglePlayPause(rv, broadcast: true);
            }
            rx += 80f;

            if (GUI.Button(new Rect(rx, ry1, 50f, 26f), RvL10n.L("停止", "停止", "Stop"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.Stop(rv, broadcast: true);
            }
            rx += 54f;

            if (GUI.Button(new Rect(rx, ry1, 58f, 26f), RvL10n.L("下一首", "下一首", "Next"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.NextTrack(rv, broadcast: true);
            }
            rx += 64f;

            if (GUI.Button(new Rect(rx, ry1, 88f, 26f), RvMusicSystem.GetLoopModeLabelCn(rec.MusicLoopMode), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.CycleLoopMode(rv);
            }
            rx += 94f;

            // Inline Volume Control in remainder of Transport Row
            float volLabelW = 58f;
            float volPctNow = Mathf.RoundToInt(rec.MusicVolume * 100f);
            GUI.Label(new Rect(rx, ry1 + 2f, volLabelW, 22f),
                RvL10n.L($"音{volPctNow}%", $"音{volPctNow}%", $"V:{volPctNow}%"), RvHudAndUpgradeUI.StSub);
            float sliderX = rx + volLabelW + 2f;
            float sliderW = Mathf.Max(60f, nowCard.xMax - 10f - sliderX);
            Rect volBarRect = new Rect(sliderX, ry1 + 7f, sliderW, 12f);
            RvHudAndUpgradeUI.DrawProgressBarPublic(volBarRect, rec.MusicVolume, RvHudAndUpgradeUI.StBarAmber);
            if (curEv != null && (curEv.type == EventType.MouseDown || curEv.type == EventType.MouseDrag) &&
                curEv.button == 0 && volBarRect.Contains(curEv.mousePosition))
            {
                float newV = Mathf.Clamp01((curEv.mousePosition.x - volBarRect.x) / volBarRect.width);
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.SetVolume(rv, newV, broadcast: true, saveDisk: curEv.type == EventType.MouseDown);
                curEv.Use();
            }

            // Toggle Switches Row (y + 99)
            float ry2 = nowCard.y + 99f;
            float halfSwitchW = (nowCard.width - 28f) * 0.5f;
            string lrcBtnTxt = rec.MusicShowLyrics
                ? RvL10n.L("实时滚动歌词：已开启（点击隐藏）", "即時滾動歌詞：已開啟（點擊隱藏）", "Scrolling Lyrics: ON (Click to Hide)")
                : RvL10n.L("实时滚动歌词：已隐藏（点击开启）", "即時滾動歌詞：已隱藏（點擊開啟）", "Scrolling Lyrics: OFF (Click to Show)");
            if (GUI.Button(new Rect(nowCard.x + 10f, ry2, halfSwitchW, 24f), lrcBtnTxt,
                rec.MusicShowLyrics ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.ToggleShowLyrics(rv);
            }

            string attractBtnTxt = rec.MusicAttractZombies
                ? RvL10n.L("外放引怪：已开启（吸引附近丧尸）", "外放引怪：已開啟（吸引附近喪屍）", "Loudspeaker Lure: ON (Attracts Zeds)")
                : RvL10n.L("外放引怪：已关闭（安心听歌不惊怪）", "外放引怪：已關閉（安心聽歌不驚怪）", "Loudspeaker Lure: OFF (Quiet Cabin)");
            if (GUI.Button(new Rect(nowCard.x + 18f + halfSwitchW, ry2, halfSwitchW, 24f), attractBtnTxt,
                rec.MusicAttractZombies ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                RvMusicSystem.ToggleAttractZombies(rv);
            }

            y = nowCard.yMax + 6f;

            // --- B. Input & Import Action Row (44px) ---
            Rect actCard = new Rect(px, y, pw, 44f);
            RvHudAndUpgradeUI.DrawFilledRectPublic(actCard, RvHudAndUpgradeUI.StPanel);
            float actGap = 6f;
            float bw4 = (actCard.width - 20f - actGap * 3f) / 4f;
            float ax = actCard.x + 10f;
            float ay = actCard.y + 8f;

            if (GUI.Button(new Rect(ax, ay, bw4, 28f), RvL10n.L("粘贴剪贴板(歌/单)", "貼上剪貼簿(歌/單)", "Paste URL / Share"), RvHudAndUpgradeUI.StBtnPrimary))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.30f);
                HandlePasteClipboardClicked(rv, isStandaloneModal);
            }
            ax += bw4 + actGap;

            if (GUI.Button(new Rect(ax, ay, bw4, 28f), RvL10n.L("网易云搜歌(中文)", "網易雲搜歌(中文)", "Search NetEase"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.35f);
                RequestInputForMusic(rv, "", RvL10n.L("输入歌名或歌手搜索", "輸入歌名或歌手搜尋", "Enter track name or artist"), reopenStandalone: isStandaloneModal, switchToSearchOnResult: true);
                return;
            }
            ax += bw4 + actGap;

            if (GUI.Button(new Rect(ax, ay, bw4, 28f), RvL10n.L("输入链接 / 歌曲ID", "輸入連結 / 歌曲ID", "Enter URL / ID"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.35f);
                RequestInputForMusic(rv, "", RvL10n.L("粘贴网易云单曲/歌单链接或直链", "貼上網易雲單曲/歌單連結或直鏈", "Paste NetEase track/playlist URL or direct audio URL"), reopenStandalone: isStandaloneModal, switchToSearchOnResult: false);
                return;
            }
            ax += bw4 + actGap;

            if (GUI.Button(new Rect(ax, ay, bw4, 28f), RvL10n.L("扫描本地音乐", "掃描本地音樂", "Scan Local Audio"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                int added = RvMusicSystem.ScanLocalMusicIntoPlaylist(rv);
                if (added > 0)
                {
                    _listTab = 0;
                    RvManager.ShowToast(RvL10n.L(
                        $"从 Mods\\ZedRV\\music 扫描加入 {added} 首本地音频！",
                        $"從 Mods\\ZedRV\\music 掃描加入 {added} 首本地音訊！",
                        $"Added {added} local audio track(s) from Mods\\ZedRV\\music!"), true);
                }
                else
                {
                    RvManager.ShowToast(RvL10n.L(
                        "Mods\\ZedRV\\music 下暂无新音频，请放入 .mp3 / .ogg / .wav 文件后再扫！",
                        "Mods\\ZedRV\\music 下暫無新音訊，請放入 .mp3 / .ogg / .wav 檔案後再掃！",
                        "No new audio found in Mods\\ZedRV\\music (.mp3 / .ogg / .wav)."), true);
                }
            }

            y = actCard.yMax + 6f;

            // --- C. Playlist / Search Results Card (remaining height) ---
            Rect listCard = new Rect(px, y, pw, Mathf.Max(140f, area.yMax - y - 6f));
            RvHudAndUpgradeUI.DrawFilledRectPublic(listCard, RvHudAndUpgradeUI.StPanel);

            // Top sub-tabs & pagination header
            float lx = listCard.x + 10f;
            float ly = listCard.y + 6f;
            if (GUI.Button(new Rect(lx, ly, 128f, 24f),
                RvL10n.L($"房车歌单 ({rec.MusicPlaylist.Count})", $"房車歌單 ({rec.MusicPlaylist.Count})", $"Playlist ({rec.MusicPlaylist.Count})"),
                _listTab == 0 ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                _listTab = 0;
            }
            if (GUI.Button(new Rect(lx + 134f, ly, 128f, 24f),
                RvL10n.L($"搜索结果 ({RvMusicSystem.SearchResults.Count})", $"搜尋結果 ({RvMusicSystem.SearchResults.Count})", $"Results ({RvMusicSystem.SearchResults.Count})"),
                _listTab == 1 ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                _listTab = 1;
            }

            if (_listTab == 0 && rec.MusicPlaylist.Count > 0)
            {
                if (GUI.Button(new Rect(lx + 268f, ly, 68f, 24f), RvL10n.L("清空歌单", "清空歌單", "Clear"), RvHudAndUpgradeUI.StBtn))
                {
                    RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                    RvMusicSystem.ClearPlaylist(rv);
                    _playlistPage = 0;
                }
            }

            int totalItems = _listTab == 0 ? rec.MusicPlaylist.Count : RvMusicSystem.SearchResults.Count;
            int pageSize = _listTab == 0 ? PLAYLIST_PAGE_SIZE : SEARCH_PAGE_SIZE;
            int totalPages = Mathf.Max(1, (totalItems + pageSize - 1) / pageSize);
            if (_listTab == 0) _playlistPage = Mathf.Clamp(_playlistPage, 0, totalPages - 1);
            else _searchPage = Mathf.Clamp(_searchPage, 0, totalPages - 1);
            int curPage = _listTab == 0 ? _playlistPage : _searchPage;

            // Pagination buttons on right
            float pageRight = listCard.xMax - 10f;
            if (GUI.Button(new Rect(pageRight - 50f, ly, 50f, 24f), RvL10n.L("下页>", "下頁>", "Next>"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.20f);
                if (curPage < totalPages - 1)
                {
                    if (_listTab == 0) _playlistPage++; else _searchPage++;
                }
            }
            GUI.Label(new Rect(pageRight - 108f, ly + 1f, 54f, 22f), $"{curPage + 1}/{totalPages}", RvHudAndUpgradeUI.StSubRight);
            if (GUI.Button(new Rect(pageRight - 162f, ly, 50f, 24f), RvL10n.L("<上页", "<上頁", "<Prev"), RvHudAndUpgradeUI.StBtn))
            {
                RvHudAndUpgradeUI.ArmClickBlock(0.20f);
                if (curPage > 0)
                {
                    if (_listTab == 0) _playlistPage--; else _searchPage--;
                }
            }

            // Mouse wheel scrolling on listCard
            if (curEv != null && curEv.type == EventType.ScrollWheel && listCard.Contains(curEv.mousePosition) && totalPages > 1)
            {
                if (curEv.delta.y > 0f && curPage < totalPages - 1)
                {
                    if (_listTab == 0) _playlistPage++; else _searchPage++;
                }
                else if (curEv.delta.y < 0f && curPage > 0)
                {
                    if (_listTab == 0) _playlistPage--; else _searchPage--;
                }
                curEv.Use();
            }

            float itemTop = ly + 30f;
            float rowH = 34f;
            float listBottom = listCard.yMax - 26f;
            int fitRows = Mathf.Clamp(Mathf.FloorToInt((listBottom - itemTop) / (rowH + 3f)), 3, pageSize);

            string searchStatusText = string.IsNullOrEmpty(RvMusicSystem.LastSearchStatus)
                ? RvMusicSystem.GetDefaultSearchPrompt()
                : RvMusicSystem.LastSearchStatus;

            if (totalItems == 0)
            {
                string emptyHint = _listTab == 0
                    ? RvL10n.L(
                        "房车歌单暂无歌曲。\n• 复制任意网易云单曲/歌单链接后点击【粘贴剪贴板】即可秒导入！\n• 点【网易云搜歌】可直接中文搜歌；点【扫描本地音乐】可读取 Mods\\ZedRV\\music 音频。",
                        "房車歌單暫無歌曲。\n• 複製任意網易雲單曲/歌單連結後點擊【貼上剪貼簿】即可秒匯入！\n• 點【網易雲搜歌】可直接搜歌；點【掃描本地音樂】可讀取 Mods\\ZedRV\\music 音訊。",
                        "Playlist is empty.\n• Copy any NetEase song/playlist URL and click [Paste URL / Share]!\n• Use [Search NetEase] to search online, or [Scan Local Audio] for Mods\\ZedRV\\music.")
                    : searchStatusText;
                GUI.Label(new Rect(lx + 4f, itemTop + 14f, listCard.width - 28f, 96f), emptyHint, RvHudAndUpgradeUI.StSubWrap);
            }
            else if (_listTab == 0)
            {
                int start = curPage * pageSize;
                int end = Math.Min(rec.MusicPlaylist.Count, start + fitRows);
                float ry = itemTop;
                for (int i = start; i < end; i++)
                {
                    var tr = rec.MusicPlaylist[i];
                    bool isCur = ch != null && ch.CurrentTrack != null && ch.CurrentTrack.Matches(tr) && ch.State != RvPlayState.Stopped;
                    Rect rowR = new Rect(lx, ry, listCard.width - 20f, rowH);
                    RvHudAndUpgradeUI.DrawFilledRectPublic(rowR, RvHudAndUpgradeUI.StCard);
                    if (isCur) RvHudAndUpgradeUI.DrawFilledRectPublic(new Rect(rowR.x, rowR.y, 4f, rowR.height), RvHudAndUpgradeUI.StAmberStrip);

                    string tag = tr.IsVip ? "[VIP]" : GetSourceBadge((RvMusicSourceKind)tr.SourceKind);
                    string durTxt = tr.DurationSec > 0 ? FormatSec(tr.DurationSec) : "--:--";
                    string lineTitle = TruncateLabel($"{i + 1}. {tr.Title} - {tr.Artist}", RvL10n.IsEn ? 32 : 26);

                    GUI.Label(new Rect(rowR.x + 8f, rowR.y + 5f, rowR.width - 236f, 24f), lineTitle,
                        isCur ? RvHudAndUpgradeUI.StGood : RvHudAndUpgradeUI.StBody);
                    GUI.Label(new Rect(rowR.xMax - 226f, rowR.y + 6f, 70f, 22f), tag,
                        tr.IsVip ? RvHudAndUpgradeUI.StBad : RvHudAndUpgradeUI.StSubRight);
                    GUI.Label(new Rect(rowR.xMax - 152f, rowR.y + 6f, 44f, 22f), durTxt, RvHudAndUpgradeUI.StSubRight);

                    if (GUI.Button(new Rect(rowR.xMax - 102f, rowR.y + 4f, 58f, 26f),
                        isCur ? RvL10n.L("重播", "重播", "Replay") : RvL10n.L("播放", "播放", "Play"),
                        isCur ? RvHudAndUpgradeUI.StBtnPrimary : RvHudAndUpgradeUI.StBtn))
                    {
                        RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                        RvMusicSystem.PlayTrackAt(rv, i, broadcast: true);
                    }
                    if (GUI.Button(new Rect(rowR.xMax - 40f, rowR.y + 4f, 34f, 26f), RvL10n.L("删", "刪", "Del"), RvHudAndUpgradeUI.StBtn))
                    {
                        RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                        RvMusicSystem.RemoveFromPlaylistAt(rv, i);
                        break;
                    }
                    ry += rowH + 3f;
                }
            }
            else
            {
                int start = curPage * pageSize;
                int end = Math.Min(RvMusicSystem.SearchResults.Count, start + fitRows);
                float ry = itemTop;
                for (int i = start; i < end; i++)
                {
                    var tr = RvMusicSystem.SearchResults[i];
                    Rect rowR = new Rect(lx, ry, listCard.width - 20f, rowH);
                    RvHudAndUpgradeUI.DrawFilledRectPublic(rowR, RvHudAndUpgradeUI.StCard);

                    string statusTag = tr.IsVip
                        ? RvL10n.L("[VIP试听/限]", "[VIP試聽/限]", "[VIP]")
                        : RvL10n.L("[免费可播]", "[免費可播]", "[Free]");
                    string durTxt = tr.DurationSec > 0 ? FormatSec(tr.DurationSec) : "--:--";
                    string lineTitle = TruncateLabel($"{i + 1}. {tr.Title} - {tr.Artist}", RvL10n.IsEn ? 31 : 25);

                    GUI.Label(new Rect(rowR.x + 8f, rowR.y + 5f, rowR.width - 246f, 24f), lineTitle, RvHudAndUpgradeUI.StBody);
                    GUI.Label(new Rect(rowR.xMax - 238f, rowR.y + 6f, 78f, 22f), statusTag,
                        tr.IsVip ? RvHudAndUpgradeUI.StBad : RvHudAndUpgradeUI.StGood);
                    GUI.Label(new Rect(rowR.xMax - 156f, rowR.y + 6f, 44f, 22f), durTxt, RvHudAndUpgradeUI.StSubRight);

                    if (GUI.Button(new Rect(rowR.xMax - 106f, rowR.y + 4f, 46f, 26f), RvL10n.L("播", "播", "Play"), RvHudAndUpgradeUI.StBtnPrimary))
                    {
                        RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                        RvMusicSystem.PlayDirectTrack(rv, tr, addToPlaylist: true, broadcast: true);
                    }
                    if (GUI.Button(new Rect(rowR.xMax - 56f, rowR.y + 4f, 50f, 26f), RvL10n.L("+歌单", "+歌單", "+List"), RvHudAndUpgradeUI.StBtn))
                    {
                        RvHudAndUpgradeUI.ArmClickBlock(0.25f);
                        RvMusicSystem.AddToPlaylist(rv, tr, notify: true);
                    }
                    ry += rowH + 3f;
                }
            }

            // Footer Status Strip
            GUI.Label(new Rect(lx, listCard.yMax - 24f, listCard.width - 20f, 20f),
                TruncateLabel(searchStatusText, RvL10n.IsEn ? 68 : 52), RvHudAndUpgradeUI.StSub);
        }

        // ---------------------------------------------------------------------
        // Input & Clipboard Helpers
        // ---------------------------------------------------------------------

        private static void HandlePasteClipboardClicked(RvVehicleAttachment rv, bool isStandaloneModal)
        {
            string clip = "";
            try { clip = GUIUtility.systemCopyBuffer ?? ""; } catch { }
            if (string.IsNullOrWhiteSpace(clip))
            {
                RvManager.ShowToast(RvL10n.L(
                    "系统剪贴板里当前是空的，请先在网易云复制单曲/歌单链接或分享文字！",
                    "系統剪貼簿裡目前是空的，請先在網易雲複製單曲/歌單連結或分享文字！",
                    "Clipboard is empty. Copy a NetEase song/playlist URL or share text first!"), true);
                return;
            }
            var parsed = RvNetEaseApi.ParseUserInput(clip);
            if (parsed.Kind == RvParsedInputKind.SearchKeyword && clip.Length > 48)
            {
                RvManager.ShowToast(RvL10n.L(
                    "剪贴板文字过长且未检测到网易云链接，请点击【输入链接/ID】或【搜歌】！",
                    "剪貼簿文字過長且未檢測到網易雲連結，請點擊【輸入連結/ID】或【搜歌】！",
                    "Clipboard text is too long without a valid link. Use [Enter URL / ID] or [Search NetEase]!"), true);
                return;
            }
            RvMusicSystem.SubmitSmartInput(rv, clip, () => { _listTab = 1; _searchPage = 0; });
            if (parsed.Kind == RvParsedInputKind.SearchKeyword)
            {
                _listTab = 1;
                _searchPage = 0;
            }
        }

        private static void RequestInputForMusic(
            RvVehicleAttachment rv,
            string initialText,
            string hintToast,
            bool reopenStandalone,
            bool switchToSearchOnResult)
        {
            if (rv == null) return;
            RvHudAndUpgradeUI.ArmClickBlock(0.35f);
            RvHudAndUpgradeUI.CloseAllModals();

            var tip = TextInputPanel.instance;
            if (tip == null)
            {
                RvManager.ShowToast(RvL10n.L(
                    "当前无法打开中文输入弹窗，请先复制链接或歌名后点【粘贴剪贴板】！",
                    "當前無法打開輸入彈窗，請先複製連結或歌名後點【貼上剪貼簿】！",
                    "Cannot open text input panel. Copy link/keyword and click [Paste URL / Share]!"), true);
                if (reopenStandalone) RvHudAndUpgradeUI.OpenMusicPanel(rv);
                else RvHudAndUpgradeUI.OpenUpgradePanel(rv, 2);
                return;
            }

            RvManager.ShowToast(hintToast, false);
            var capturedRv = rv;
            tip.OpenPanel(initialText ?? "", (Action<string>)(newText =>
            {
                try
                {
                    if (capturedRv != null && capturedRv.Vehicle != null && !string.IsNullOrWhiteSpace(newText))
                    {
                        RvMusicSystem.SubmitSmartInput(capturedRv, newText, () =>
                        {
                            _listTab = 1;
                            _searchPage = 0;
                        });
                        if (switchToSearchOnResult)
                        {
                            _listTab = 1;
                            _searchPage = 0;
                        }
                    }
                    if (capturedRv != null && capturedRv.Vehicle != null)
                    {
                        if (reopenStandalone) RvHudAndUpgradeUI.OpenMusicPanel(capturedRv);
                        else RvHudAndUpgradeUI.OpenUpgradePanel(capturedRv, 2);
                    }
                }
                catch { }
            }));
        }

        // ---------------------------------------------------------------------
        // DrivingPanel Anchoring Logic
        // ---------------------------------------------------------------------

        private static Rect ComputeDrivingMiniBarRect(float barW, float barH)
        {
            float s = RvHudAndUpgradeUI.ActiveGuiScale;
            float logW = RvHudAndUpgradeUI.UiScreenW;
            float logH = RvHudAndUpgradeUI.UiScreenH;
            if (TryGetDrivingPanelGuiRect(out Rect dpRect))
            {
                dpRect = new Rect(dpRect.x / s, dpRect.y / s, dpRect.width / s, dpRect.height / s);
                // Prefer docking tightly to the RIGHT of DrivingPanel / CompactBar
                float rightX = dpRect.xMax + 10f;
                float alignedY = Mathf.Clamp(dpRect.yMax - barH, 10f, logH - barH - 10f);

                // Leave right-bottom margin if near right edge or overlapping bottom-right weapon box
                bool avoidRightCorner = (rightX + barW > logW - 236f / s) && (alignedY + barH > logH - 135f / s);
                if (rightX + barW <= logW - 10f && !avoidRightCorner)
                {
                    return new Rect(rightX, alignedY, barW, barH);
                }

                // Fallback 1: Dock directly ABOVE DrivingPanel (centered on dpRect)
                float topY = dpRect.y - barH - 8f;
                if (topY >= 10f)
                {
                    float cx = Mathf.Clamp(dpRect.x + (dpRect.width - barW) * 0.5f, 10f, logW - barW - 10f);
                    return new Rect(cx, topY, barW, barH);
                }

                // Fallback 2: Dock to the LEFT of DrivingPanel
                float leftX = dpRect.x - barW - 10f;
                if (leftX >= 10f)
                {
                    return new Rect(leftX, alignedY, barW, barH);
                }
            }

            // Clean screen-safe fallback (above hotbar, center-left)
            float fbX = Mathf.Clamp((logW - barW) * 0.5f + 220f, 12f, Mathf.Max(12f, logW - barW - 240f / s));
            float fbY = Mathf.Clamp(logH - barH - 118f, 12f, Mathf.Max(12f, logH - barH - 12f));
            return new Rect(fbX, fbY, barW, barH);
        }

        private static bool TryGetDrivingPanelGuiRect(out Rect guiRect)
        {
            guiRect = default;
            try
            {
                if (RvDashboardHud.IsActive) return false;
                var dp = DrivingPanel._instance;
                if (dp == null || dp.gameObject == null || !dp.gameObject.activeInHierarchy) return false;

                if (DrivingPanel.compactMode && dp.compactBarObject != null && dp.compactBarObject.activeInHierarchy)
                {
                    var rt = dp.compactBarObject.GetComponent<RectTransform>();
                    if (rt != null && TryRectTransformToGuiRect(rt, out guiRect) && guiRect.width > 20f && guiRect.height > 12f)
                        return true;
                }

                var rootRt = dp.GetComponent<RectTransform>();
                if (rootRt != null && TryRectTransformToGuiRect(rootRt, out Rect rootGui))
                {
                    if (rootGui.width > 20f && rootGui.height > 16f &&
                        rootGui.width < Screen.width * 0.55f &&
                        rootGui.height < Screen.height * 0.50f)
                    {
                        guiRect = rootGui;
                        return true;
                    }
                }

                // DrivingPanel root is a full-screen container: compute tight union of key visible gauges/buttons
                bool hasUnion = false;
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                void AccumulateComponent(Component comp)
                {
                    if (comp == null || comp.gameObject == null || !comp.gameObject.activeInHierarchy) return;
                    var cr = comp.GetComponent<RectTransform>();
                    if (cr == null || !TryRectTransformToGuiRect(cr, out Rect r)) return;
                    if (r.width <= 1f || r.height <= 1f) return;
                    hasUnion = true;
                    if (r.x < minX) minX = r.x;
                    if (r.y < minY) minY = r.y;
                    if (r.xMax > maxX) maxX = r.xMax;
                    if (r.yMax > maxY) maxY = r.yMax;
                }

                AccumulateComponent(dp.speedNeedleImage);
                AccumulateComponent(dp.rpmNeedleImage);
                AccumulateComponent(dp.fueltankNeedleImage);
                AccumulateComponent(dp.engineStartButton);
                AccumulateComponent(dp.headLightButton);
                AccumulateComponent(dp.warningLightGroup != null ? dp.warningLightGroup.transform : null);
                AccumulateComponent(dp.autopilotRowObject != null ? dp.autopilotRowObject.transform : null);
                AccumulateComponent(dp.autopilotStatusObject != null ? dp.autopilotStatusObject.transform : null);
                AccumulateComponent(dp.autopilotLampHolder != null ? dp.autopilotLampHolder.transform : null);
                AccumulateComponent(dp.collapseButtonObject != null ? dp.collapseButtonObject.transform : null);
                AccumulateComponent(dp.gearText);
                AccumulateComponent(dp.timeText);

                if (hasUnion && maxX > minX && maxY > minY)
                {
                    guiRect = new Rect(minX - 18f, minY - 12f, (maxX - minX) + 36f, (maxY - minY) + 20f);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryRectTransformToGuiRect(RectTransform rt, out Rect guiRect)
        {
            guiRect = default;
            if (rt == null) return false;
            if (_cornerBuf == null || _cornerBuf.Length != 4)
                _cornerBuf = new Il2CppStructArray<Vector3>(4);

            rt.GetWorldCorners(_cornerBuf);

            Camera uiCam = null;
            try
            {
                var canvas = rt.GetComponentInParent<Canvas>();
                if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    uiCam = canvas.worldCamera ?? Camera.main;
            }
            catch { }

            float minX = float.MaxValue, maxX = float.MinValue;
            float minScreenY = float.MaxValue, maxScreenY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                Vector3 wp = _cornerBuf[i];
                Vector3 sp = uiCam != null ? uiCam.WorldToScreenPoint(wp) : wp;
                if (sp.x < minX) minX = sp.x;
                if (sp.x > maxX) maxX = sp.x;
                if (sp.y < minScreenY) minScreenY = sp.y;
                if (sp.y > maxScreenY) maxScreenY = sp.y;
            }

            float guiTopY = Screen.height - maxScreenY;
            float guiBotY = Screen.height - minScreenY;
            guiRect = new Rect(minX, guiTopY, maxX - minX, guiBotY - guiTopY);
            return true;
        }

        private static string GetSourceBadge(RvMusicSourceKind kind)
        {
            switch (kind)
            {
                case RvMusicSourceKind.NetEaseSong: return RvL10n.L("[网易云]", "[網易雲]", "[NetEase]");
                case RvMusicSourceKind.NetEaseDj: return RvL10n.L("[电台]", "[電台]", "[Radio]");
                case RvMusicSourceKind.DirectUrl: return RvL10n.L("[直链]", "[直鏈]", "[URL]");
                case RvMusicSourceKind.LocalFile: return RvL10n.L("[本地]", "[本地]", "[Local]");
                default: return "";
            }
        }

        private static string FormatSec(float sec)
        {
            if (sec <= 0f || float.IsNaN(sec)) return "00:00";
            int total = Mathf.FloorToInt(sec);
            int m = total / 60;
            int s = total % 60;
            return $"{m:D2}:{s:D2}";
        }

        private static string TruncateLabel(string s, int maxChars)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxChars ? s : (s.Substring(0, Math.Max(1, maxChars - 1)) + "…");
        }
    }
}
