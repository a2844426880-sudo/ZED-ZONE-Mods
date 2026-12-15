using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZedRV
{
    internal enum RvParsedInputKind
    {
        Empty = 0,
        NetEaseSong = 1,
        NetEasePlaylist = 2,
        NetEaseDjProgram = 3,
        NetEaseShortUrl = 4,
        DirectUrl = 5,
        SearchKeyword = 6,
    }

    internal enum RvAudioContainerFormat
    {
        Mpeg = 0,
        OggVorbis = 1,
        Wav = 2,
        Unknown = 3,
    }

    internal sealed class RvParsedInput
    {
        public RvParsedInputKind Kind;
        public long Id;
        public string Text = "";
    }

    internal sealed class RvLyricLine
    {
        public float TimeSec;
        public string Text = "";
        public string TransText = "";
    }

    internal sealed class RvLyricSheet
    {
        public long SongId;
        public string FallbackTitle = "";
        public readonly List<RvLyricLine> Lines = new List<RvLyricLine>(64);

        public void GetLineAt(float sec, out string main, out string trans)
        {
            main = "";
            trans = "";
            if (Lines.Count == 0)
            {
                main = FallbackTitle ?? "";
                return;
            }
            if (sec < Lines[0].TimeSec)
            {
                main = FallbackTitle ?? "";
                return;
            }

            int lo = 0;
            int hi = Lines.Count - 1;
            int best = 0;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (Lines[mid].TimeSec <= sec)
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            main = Lines[best].Text ?? "";
            trans = Lines[best].TransText ?? "";
            if (string.IsNullOrWhiteSpace(main)) main = FallbackTitle ?? "";
        }
    }

    internal sealed class RvAudioResolveResult
    {
        public bool Success;
        public bool IsVipBlocked;
        public string LocalFilePath = "";
        public RvAudioContainerFormat Format = RvAudioContainerFormat.Mpeg;
        public string ErrorMessage = "";
    }

    internal sealed class RvPlaylistLoadResult
    {
        public bool Success;
        public string PlaylistName = "";
        public List<RvMusicTrack> Tracks = new List<RvMusicTrack>();
        public string ErrorMessage = "";
    }

    internal static class RvNetEaseApi
    {
        private const string WEAPI_MODULUS =
            "00e0b509f6259df8642dbc35662901477df22677ec152b5ff68ace615bb7" +
            "b725152b3ab17a876aea8a5aa76d2e417629ec4ee341f56135fccf695280" +
            "104e0312ecbda92557c93870114af6c9d05c4f7f0c3685b7a46bee255932" +
            "575cce10b424d813cfe4875d3e82047b97ddef52741d546b8e289dc6935b" +
            "3ece0462db0a22b8e7";
        private const string WEAPI_NONCE = "0CoJUm6Qyw8W8jud";
        private const string WEAPI_PUBKEY = "010001";
        private static readonly byte[] WeapiIv = Encoding.UTF8.GetBytes("0102030405060708");

        private const int MAX_CACHE_FILES = 40;
        private const long MAX_CACHE_BYTES = 250L * 1024L * 1024L;
        private const long MAX_SINGLE_FILE_BYTES = 32L * 1024L * 1024L;

        private static readonly HttpClient ApiClient = CreateClient(allowRedirect: true, timeoutSec: 10);
        private static readonly HttpClient ProbeClient = CreateClient(allowRedirect: false, timeoutSec: 8);
        private static readonly HttpClient DlClient = CreateClient(allowRedirect: true, timeoutSec: 30);

        private static readonly object LyricCacheLock = new object();
        private static readonly Dictionary<long, RvLyricSheet> LyricCache = new Dictionary<long, RvLyricSheet>(32);

        private static readonly Regex RegPlaylist = new Regex(@"(?:playlist\?[^#\s]*?id=|playlist/)(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RegDj = new Regex(@"(?:(?:dj|program)\?[^#\s]*?id=|(?:^|[\s/])dj/)(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RegSong = new Regex(@"(?:song\?[^#\s]*?id=|song/)(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RegShortUrl = new Regex(@"https?://163cn\.tv/[A-Za-z0-9]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RegAnyUrl = new Regex(@"https?://[^\s""'<>]+", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex RegPureDigits = new Regex(@"^\d{4,15}$", RegexOptions.Compiled);
        private static readonly Regex RegLrcTag = new Regex(@"\[(\d+):(\d+)(?:[.:](\d+))?\]", RegexOptions.Compiled);

        private static HttpClient CreateClient(bool allowRedirect, int timeoutSec)
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = allowRedirect,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            };
            var client = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(timeoutSec),
            };
            client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "http://music.163.com/");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", "http://music.163.com");
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
                "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
            return client;
        }

        internal static string GetCacheDirectory()
        {
            string dir = Path.Combine(Path.GetTempPath(), "ZedRV_MusicCache");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        internal static RvParsedInput ParseUserInput(string raw)
        {
            var res = new RvParsedInput();
            if (string.IsNullOrWhiteSpace(raw))
            {
                res.Kind = RvParsedInputKind.Empty;
                return res;
            }
            string s = raw.Trim();

            var mPl = RegPlaylist.Match(s);
            if (mPl.Success && long.TryParse(mPl.Groups[1].Value, out long plId))
            {
                res.Kind = RvParsedInputKind.NetEasePlaylist;
                res.Id = plId;
                res.Text = mPl.Groups[1].Value;
                return res;
            }

            var mDj = RegDj.Match(s);
            if (mDj.Success && long.TryParse(mDj.Groups[1].Value, out long djId))
            {
                res.Kind = RvParsedInputKind.NetEaseDjProgram;
                res.Id = djId;
                res.Text = mDj.Groups[1].Value;
                return res;
            }

            var mSong = RegSong.Match(s);
            if (mSong.Success && long.TryParse(mSong.Groups[1].Value, out long songId))
            {
                res.Kind = RvParsedInputKind.NetEaseSong;
                res.Id = songId;
                res.Text = mSong.Groups[1].Value;
                return res;
            }

            var mShort = RegShortUrl.Match(s);
            if (mShort.Success)
            {
                res.Kind = RvParsedInputKind.NetEaseShortUrl;
                res.Text = mShort.Value;
                return res;
            }

            if (RegPureDigits.IsMatch(s) && long.TryParse(s, out long rawId))
            {
                res.Kind = RvParsedInputKind.NetEaseSong;
                res.Id = rawId;
                res.Text = s;
                return res;
            }

            var mUrl = RegAnyUrl.Match(s);
            if (mUrl.Success)
            {
                res.Kind = RvParsedInputKind.DirectUrl;
                res.Text = mUrl.Value;
                return res;
            }

            res.Kind = RvParsedInputKind.SearchKeyword;
            res.Text = s;
            return res;
        }

        internal static async Task<RvParsedInput> ResolveShortUrlIfNeededAsync(RvParsedInput input, CancellationToken ct)
        {
            if (input == null || input.Kind != RvParsedInputKind.NetEaseShortUrl)
                return input;
            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, input.Text);
                using var resp = await ProbeClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (resp.Headers.Location != null)
                {
                    string target = resp.Headers.Location.IsAbsoluteUri
                        ? resp.Headers.Location.ToString()
                        : new Uri(new Uri(input.Text), resp.Headers.Location).ToString();
                    var reparsed = ParseUserInput(target);
                    if (reparsed.Kind != RvParsedInputKind.NetEaseShortUrl && reparsed.Kind != RvParsedInputKind.Empty)
                        return reparsed;
                }
            }
            catch { }
            return input;
        }

        internal static async Task<List<RvMusicTrack>> SearchSongsAsync(string keyword, int limit = 15, CancellationToken ct = default)
        {
            var list = new List<RvMusicTrack>();
            if (string.IsNullOrWhiteSpace(keyword)) return list;

            string url = $"https://music.163.com/api/search/get/web?s={Uri.EscapeDataString(keyword.Trim())}&type=1&limit={Math.Clamp(limit, 1, 30)}";
            string json = await ApiClient.GetStringAsync(url, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("result", out var resultEl)) return list;
            if (!resultEl.TryGetProperty("songs", out var songsEl) || songsEl.ValueKind != JsonValueKind.Array) return list;

            foreach (var item in songsEl.EnumerateArray())
            {
                var tr = ParseSongJson(item, RvMusicSourceKind.NetEaseSong);
                if (tr != null) list.Add(tr);
            }
            return list;
        }

        internal static async Task<RvMusicTrack> GetSongDetailAsync(long songId, CancellationToken ct = default)
        {
            if (songId <= 0) return null;
            string url = $"https://music.163.com/api/song/detail/?id={songId}&ids=%5B{songId}%5D";
            string json = await ApiClient.GetStringAsync(url, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("songs", out var songsEl) || songsEl.ValueKind != JsonValueKind.Array)
                return null;
            foreach (var item in songsEl.EnumerateArray())
            {
                var tr = ParseSongJson(item, RvMusicSourceKind.NetEaseSong);
                if (tr != null) return tr;
            }
            return null;
        }

        internal static async Task<List<RvMusicTrack>> GetSongsBatchAsync(IReadOnlyList<long> ids, CancellationToken ct = default)
        {
            var list = new List<RvMusicTrack>();
            if (ids == null || ids.Count == 0) return list;

            var idSb = new StringBuilder("[");
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) idSb.Append(',');
                idSb.Append(ids[i]);
            }
            idSb.Append(']');

            string url = "https://music.163.com/api/song/detail/?ids=" + Uri.EscapeDataString(idSb.ToString());
            string json = await ApiClient.GetStringAsync(url, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("songs", out var songsEl) || songsEl.ValueKind != JsonValueKind.Array)
                return list;
            foreach (var item in songsEl.EnumerateArray())
            {
                var tr = ParseSongJson(item, RvMusicSourceKind.NetEaseSong);
                if (tr != null) list.Add(tr);
            }
            return list;
        }

        internal static async Task<RvMusicTrack> GetDjProgramAsync(long djId, CancellationToken ct = default)
        {
            if (djId <= 0) return null;
            string url = $"https://music.163.com/api/dj/program/detail?id={djId}";
            string json = await ApiClient.GetStringAsync(url, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("program", out var progEl) || progEl.ValueKind != JsonValueKind.Object)
                return null;
            if (!progEl.TryGetProperty("mainSong", out var mainEl) || mainEl.ValueKind != JsonValueKind.Object)
                return null;
            return ParseSongJson(mainEl, RvMusicSourceKind.NetEaseDj);
        }

        internal static async Task<RvPlaylistLoadResult> GetPlaylistAsync(long playlistId, int maxTracks = 100, CancellationToken ct = default)
        {
            var res = new RvPlaylistLoadResult();
            if (playlistId <= 0)
            {
                res.ErrorMessage = RvL10n.L("歌单 ID 无效", "歌單 ID 無效", "Invalid playlist ID");
                return res;
            }

            JsonDocument doc = null;
            try
            {
                string v6Url = $"https://music.163.com/api/v6/playlist/detail?id={playlistId}";
                string json = await ApiClient.GetStringAsync(v6Url, ct).ConfigureAwait(false);
                doc = JsonDocument.Parse(json);
                int code = GetIntProp(doc.RootElement, "code", -1);
                if (code != 200 || !doc.RootElement.TryGetProperty("playlist", out _))
                {
                    doc.Dispose();
                    doc = null;
                }
            }
            catch
            {
                doc?.Dispose();
                doc = null;
            }

            if (doc == null)
            {
                try
                {
                    string weapiUrl = "https://music.163.com/weapi/v3/playlist/detail?csrf_token=";
                    string rawParam = "{\"id\":" + playlistId.ToString(CultureInfo.InvariantCulture) + ",\"csrf_token\":\"\"}";
                    string encBody = BuildWeapiFormBody(rawParam);
                    using var content = new StringContent(encBody, Encoding.UTF8, "application/x-www-form-urlencoded");
                    using var resp = await ApiClient.PostAsync(weapiUrl, content, ct).ConfigureAwait(false);
                    string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                    doc = JsonDocument.Parse(json);
                }
                catch (Exception ex)
                {
                    res.ErrorMessage = RvL10n.L("读取网易云歌单失败: ", "讀取網易雲歌單失敗: ", "Failed to fetch NetEase playlist: ") + ex.Message;
                    return res;
                }
            }

            using (doc)
            {
                if (!doc.RootElement.TryGetProperty("playlist", out var plEl) || plEl.ValueKind != JsonValueKind.Object)
                {
                    res.ErrorMessage = RvL10n.L("未找到该歌单（可能为私密歌单或 ID 不存在）", "未找到該歌單（可能為私密歌單或 ID 不存在）", "Playlist not found (private or invalid ID)");
                    return res;
                }

                res.PlaylistName = GetStringProp(plEl, "name", RvL10n.L("网易云歌单", "網易雲歌單", "NetEase Playlist"));
                var byId = new Dictionary<long, RvMusicTrack>(128);
                var orderedIds = new List<long>(128);

                if (plEl.TryGetProperty("tracks", out var tracksEl) && tracksEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in tracksEl.EnumerateArray())
                    {
                        var tr = ParseSongJson(item, RvMusicSourceKind.NetEaseSong);
                        if (tr != null && long.TryParse(tr.SourceId, out long sid) && !byId.ContainsKey(sid))
                            byId[sid] = tr;
                    }
                }

                if (plEl.TryGetProperty("trackIds", out var tidsEl) && tidsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var tidItem in tidsEl.EnumerateArray())
                    {
                        long sid = GetLongProp(tidItem, "id", 0);
                        if (sid > 0)
                        {
                            orderedIds.Add(sid);
                            if (orderedIds.Count >= maxTracks) break;
                        }
                    }
                }

                if (orderedIds.Count == 0)
                {
                    foreach (var kv in byId)
                    {
                        res.Tracks.Add(kv.Value);
                        if (res.Tracks.Count >= maxTracks) break;
                    }
                    res.Success = res.Tracks.Count > 0;
                    if (!res.Success) res.ErrorMessage = RvL10n.L("歌单内没有可解析的曲目", "歌單內沒有可解析的曲目", "No playable tracks found in playlist");
                    return res;
                }

                var missing = new List<long>();
                for (int i = 0; i < orderedIds.Count; i++)
                {
                    if (!byId.ContainsKey(orderedIds[i]))
                        missing.Add(orderedIds[i]);
                }

                const int batchSize = 40;
                for (int offset = 0; offset < missing.Count; offset += batchSize)
                {
                    ct.ThrowIfCancellationRequested();
                    int take = Math.Min(batchSize, missing.Count - offset);
                    var slice = missing.GetRange(offset, take);
                    try
                    {
                        var fetched = await GetSongsBatchAsync(slice, ct).ConfigureAwait(false);
                        for (int k = 0; k < fetched.Count; k++)
                        {
                            if (long.TryParse(fetched[k].SourceId, out long sid) && !byId.ContainsKey(sid))
                                byId[sid] = fetched[k];
                        }
                    }
                    catch { }
                }

                for (int i = 0; i < orderedIds.Count; i++)
                {
                    if (byId.TryGetValue(orderedIds[i], out var tr))
                        res.Tracks.Add(tr);
                }

                res.Success = res.Tracks.Count > 0;
                if (!res.Success) res.ErrorMessage = RvL10n.L("未能解析出歌单内曲目", "未能解析出歌單內曲目", "Could not resolve playlist tracks");
                return res;
            }
        }

        internal static async Task<RvLyricSheet> GetLyricsAsync(long songId, string fallbackTitle, CancellationToken ct = default)
        {
            if (songId <= 0) return new RvLyricSheet { SongId = songId, FallbackTitle = fallbackTitle ?? "" };

            lock (LyricCacheLock)
            {
                if (LyricCache.TryGetValue(songId, out var cached))
                    return cached;
            }

            var sheet = new RvLyricSheet { SongId = songId, FallbackTitle = fallbackTitle ?? "" };
            try
            {
                string url = $"https://music.163.com/api/song/lyric/?id={songId}&lv=-1&kv=-1&tv=-1";
                string json = await ApiClient.GetStringAsync(url, ct).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                if (GetIntProp(doc.RootElement, "code", 200) == 200)
                {
                    string origLrc = "";
                    string transLrc = "";
                    if (doc.RootElement.TryGetProperty("lrc", out var lrcEl) && lrcEl.ValueKind == JsonValueKind.Object)
                        origLrc = GetStringProp(lrcEl, "lyric", "");
                    if (doc.RootElement.TryGetProperty("tlyric", out var tEl) && tEl.ValueKind == JsonValueKind.Object)
                        transLrc = GetStringProp(tEl, "lyric", "");

                    var origList = ParseLrcLines(origLrc);
                    var transList = ParseLrcLines(transLrc);
                    foreach (var line in origList)
                    {
                        if (transList.Count > 0)
                            line.TransText = FindNearestTrans(transList, line.TimeSec);
                        sheet.Lines.Add(line);
                    }
                }
            }
            catch { }

            lock (LyricCacheLock)
            {
                if (LyricCache.Count > 48) LyricCache.Clear();
                LyricCache[songId] = sheet;
            }
            return sheet;
        }

        internal static async Task<RvAudioResolveResult> ResolveAndCacheAudioAsync(RvMusicTrack track, string localMusicDir, CancellationToken ct)
        {
            var res = new RvAudioResolveResult();
            if (track == null)
            {
                res.ErrorMessage = RvL10n.L("曲目数据为空", "曲目資料為空", "Empty track data");
                return res;
            }

            var kind = (RvMusicSourceKind)track.SourceKind;
            if (kind == RvMusicSourceKind.LocalFile)
            {
                string path = Path.Combine(localMusicDir ?? "", track.SourceId ?? "");
                if (!File.Exists(path))
                {
                    res.ErrorMessage = RvL10n.L($"本机缺少本地音频文件: {track.SourceId}", $"本機缺少本地音訊檔案: {track.SourceId}", $"Missing local audio file: {track.SourceId}");
                    return res;
                }
                res.Format = DetectAudioFormat(path, out bool validAudio);
                if (!validAudio)
                {
                    res.ErrorMessage = RvL10n.L($"本地文件格式无效或非音频: {track.SourceId}", $"本機檔案格式無效或非音訊: {track.SourceId}", $"Invalid audio format: {track.SourceId}");
                    return res;
                }
                res.LocalFilePath = path;
                res.Success = true;
                return res;
            }

            string cacheDir = GetCacheDirectory();
            string fileKey;
            string remoteUrl;
            bool isNetEase = kind == RvMusicSourceKind.NetEaseSong || kind == RvMusicSourceKind.NetEaseDj;
            if (isNetEase)
            {
                if (!long.TryParse(track.SourceId, out long sid) || sid <= 0)
                {
                    res.ErrorMessage = RvL10n.L("网易云曲目 ID 无效", "網易雲曲目 ID 無效", "Invalid NetEase track ID");
                    return res;
                }
                fileKey = $"ncm_{sid}.mp3";
                remoteUrl = $"https://music.163.com/song/media/outer/url?id={sid}.mp3";
            }
            else
            {
                remoteUrl = track.CustomUrl ?? "";
                if (!Uri.TryCreate(remoteUrl, UriKind.Absolute, out _))
                {
                    res.ErrorMessage = RvL10n.L("音频直链地址无效", "音訊直鏈位址無效", "Invalid direct audio URL");
                    return res;
                }
                fileKey = $"url_{ShortSha256Hex(remoteUrl)}.dat";
            }

            string finalPath = Path.Combine(cacheDir, fileKey);
            if (File.Exists(finalPath))
            {
                var fi = new FileInfo(finalPath);
                if (fi.Length > 8192)
                {
                    var cachedFmt = DetectAudioFormat(finalPath, out bool ok);
                    if (ok)
                    {
                        try { File.SetLastAccessTimeUtc(finalPath, DateTime.UtcNow); } catch { }
                        res.LocalFilePath = finalPath;
                        res.Format = cachedFmt;
                        res.Success = true;
                        return res;
                    }
                }
                try { File.Delete(finalPath); } catch { }
            }

            string downloadTarget = remoteUrl;
            if (isNetEase)
            {
                using var probeReq = new HttpRequestMessage(HttpMethod.Get, remoteUrl);
                using var probeResp = await ProbeClient.SendAsync(probeReq, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                int status = (int)probeResp.StatusCode;
                if (status >= 300 && status < 400 && probeResp.Headers.Location != null)
                {
                    string loc = probeResp.Headers.Location.IsAbsoluteUri
                        ? probeResp.Headers.Location.ToString()
                        : new Uri(new Uri(remoteUrl), probeResp.Headers.Location).ToString();
                    if (loc.IndexOf("/404", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        res.IsVipBlocked = true;
                        res.ErrorMessage = RvL10n.L(
                            $"《{track.Title}》为网易云 VIP/版权受限曲目，免登录无法播放",
                            $"《{track.Title}》為網易雲 VIP/版權受限曲目，免登入無法播放",
                            $"[{track.Title}] is VIP/region-locked on NetEase");
                        return res;
                    }
                    downloadTarget = loc;
                }
                else if (status >= 400)
                {
                    res.IsVipBlocked = status == 403 || status == 404;
                    res.ErrorMessage = RvL10n.L($"外链探测失败 (HTTP {status})", $"外鏈探測失敗 (HTTP {status})", $"Stream probe failed (HTTP {status})");
                    return res;
                }
            }

            TrimCacheIfNeeded(cacheDir);

            string partPath = finalPath + "." + Guid.NewGuid().ToString("N").Substring(0, 6) + ".part";
            try
            {
                using var resp = await DlClient.GetAsync(downloadTarget, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                {
                    res.ErrorMessage = RvL10n.L($"音频下载失败 (HTTP {(int)resp.StatusCode})", $"音訊下載失敗 (HTTP {(int)resp.StatusCode})", $"Audio download failed (HTTP {(int)resp.StatusCode})");
                    return res;
                }

                string ctMime = resp.Content.Headers.ContentType?.MediaType ?? "";
                if (ctMime.IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    res.IsVipBlocked = true;
                    res.ErrorMessage = RvL10n.L(
                        $"《{track.Title}》外链返回网页而非音频（可能为 VIP 受限）",
                        $"《{track.Title}》外鏈返回網頁而非音訊（可能為 VIP 受限）",
                        $"[{track.Title}] returned HTML instead of audio (likely VIP-locked)");
                    return res;
                }

                long totalRead = 0;
                await using (var netStream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
                await using (var fs = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 32768, true))
                {
                    byte[] buf = new byte[32768];
                    int n;
                    while ((n = await netStream.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                    {
                        totalRead += n;
                        if (totalRead > MAX_SINGLE_FILE_BYTES)
                            throw new IOException(RvL10n.L("音频文件超过 32MB 安全上限", "音訊檔案超過 32MB 安全上限", "Audio file exceeds 32MB safety cap"));
                        await fs.WriteAsync(buf, 0, n, ct).ConfigureAwait(false);
                    }
                }

                if (totalRead < 4096)
                {
                    try { File.Delete(partPath); } catch { }
                    res.ErrorMessage = RvL10n.L("音频数据过短，无法播放", "音訊資料過短，無法播放", "Audio stream too short to play");
                    return res;
                }

                var detectedFmt = DetectAudioFormat(partPath, out bool isValidAudio);
                if (!isValidAudio)
                {
                    try { File.Delete(partPath); } catch { }
                    res.IsVipBlocked = true;
                    res.ErrorMessage = RvL10n.L(
                        $"《{track.Title}》返回内容不是支持的音频编码",
                        $"《{track.Title}》返回內容不是支援的音訊編碼",
                        $"[{track.Title}] returned unsupported audio format");
                    return res;
                }

                if (File.Exists(finalPath))
                    try { File.Delete(finalPath); } catch { }
                File.Move(partPath, finalPath, true);

                res.LocalFilePath = finalPath;
                res.Format = detectedFmt;
                res.Success = true;
                return res;
            }
            catch
            {
                try { if (File.Exists(partPath)) File.Delete(partPath); } catch { }
                throw;
            }
        }

        internal static RvAudioContainerFormat DetectAudioFormat(string filePath, out bool isValidAudio)
        {
            isValidAudio = false;
            try
            {
                byte[] head = new byte[16];
                int read;
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    read = fs.Read(head, 0, head.Length);
                }
                if (read < 4) return RvAudioContainerFormat.Unknown;

                string ascii = Encoding.ASCII.GetString(head, 0, read);
                if (ascii.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                    ascii.StartsWith("<!doc", StringComparison.OrdinalIgnoreCase) ||
                    ascii.TrimStart().StartsWith("{", StringComparison.Ordinal))
                {
                    return RvAudioContainerFormat.Unknown;
                }

                if (head[0] == (byte)'O' && head[1] == (byte)'g' && head[2] == (byte)'g' && head[3] == (byte)'S')
                {
                    isValidAudio = true;
                    return RvAudioContainerFormat.OggVorbis;
                }
                if (head[0] == (byte)'R' && head[1] == (byte)'I' && head[2] == (byte)'F' && head[3] == (byte)'F')
                {
                    isValidAudio = true;
                    return RvAudioContainerFormat.Wav;
                }
                if (head[0] == (byte)'I' && head[1] == (byte)'D' && head[2] == (byte)'3')
                {
                    isValidAudio = true;
                    return RvAudioContainerFormat.Mpeg;
                }
                if (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0)
                {
                    isValidAudio = true;
                    return RvAudioContainerFormat.Mpeg;
                }

                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                if (ext == ".ogg") { isValidAudio = true; return RvAudioContainerFormat.OggVorbis; }
                if (ext == ".wav") { isValidAudio = true; return RvAudioContainerFormat.Wav; }
                if (ext == ".mp3") { isValidAudio = true; return RvAudioContainerFormat.Mpeg; }
                return RvAudioContainerFormat.Unknown;
            }
            catch
            {
                return RvAudioContainerFormat.Unknown;
            }
        }

        private static void TrimCacheIfNeeded(string cacheDir)
        {
            try
            {
                var di = new DirectoryInfo(cacheDir);
                if (!di.Exists) return;
                var files = di.GetFiles();
                if (files.Length <= MAX_CACHE_FILES)
                {
                    long sum = 0;
                    for (int i = 0; i < files.Length; i++) sum += files[i].Length;
                    if (sum <= MAX_CACHE_BYTES) return;
                }

                Array.Sort(files, (a, b) => a.LastAccessTimeUtc.CompareTo(b.LastAccessTimeUtc));
                long total = 0;
                for (int i = 0; i < files.Length; i++) total += files[i].Length;

                int remaining = files.Length;
                for (int i = 0; i < files.Length; i++)
                {
                    if (remaining <= MAX_CACHE_FILES - 4 && total <= MAX_CACHE_BYTES * 8 / 10)
                        break;
                    try
                    {
                        long len = files[i].Length;
                        files[i].Delete();
                        total -= len;
                        remaining--;
                    }
                    catch { }
                }
            }
            catch { }
        }

        private static RvMusicTrack ParseSongJson(JsonElement item, RvMusicSourceKind kind)
        {
            if (item.ValueKind != JsonValueKind.Object) return null;
            long id = GetLongProp(item, "id", 0);
            if (id <= 0) return null;

            string name = GetStringProp(item, "name", "").Trim();
            if (string.IsNullOrEmpty(name)) name = $"Track #{id}";

            int durMs = GetIntProp(item, "duration", 0);
            if (durMs <= 0) durMs = GetIntProp(item, "dt", 0);
            int fee = GetIntProp(item, "fee", 0);

            var artistNames = new List<string>(2);
            if (item.TryGetProperty("artists", out var arts) && arts.ValueKind == JsonValueKind.Array)
                CollectArtists(arts, artistNames);
            else if (item.TryGetProperty("ar", out var ar) && ar.ValueKind == JsonValueKind.Array)
                CollectArtists(ar, artistNames);

            return new RvMusicTrack
            {
                SourceKind = (int)kind,
                SourceId = id.ToString(CultureInfo.InvariantCulture),
                Title = name,
                Artist = artistNames.Count > 0 ? string.Join(" / ", artistNames) : RvL10n.L("未知歌手", "未知歌手", "Unknown Artist"),
                DurationSec = Math.Max(0, durMs / 1000),
                IsVip = fee == 1,
                CustomUrl = "",
            };
        }

        private static void CollectArtists(JsonElement arr, List<string> target)
        {
            foreach (var a in arr.EnumerateArray())
            {
                string nm = GetStringProp(a, "name", "").Trim();
                if (!string.IsNullOrEmpty(nm))
                {
                    target.Add(nm);
                    if (target.Count >= 3) break;
                }
            }
        }

        private static List<RvLyricLine> ParseLrcLines(string lrcContent)
        {
            var result = new List<RvLyricLine>(64);
            if (string.IsNullOrWhiteSpace(lrcContent)) return result;

            string[] rawLines = lrcContent.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < rawLines.Length; i++)
            {
                string line = rawLines[i].Trim();
                var matches = RegLrcTag.Matches(line);
                if (matches.Count == 0) continue;

                var lastMatch = matches[matches.Count - 1];
                int textStart = lastMatch.Index + lastMatch.Length;
                string text = textStart < line.Length ? line.Substring(textStart).Trim() : "";

                for (int m = 0; m < matches.Count; m++)
                {
                    var gm = matches[m];
                    if (!int.TryParse(gm.Groups[1].Value, out int min)) continue;
                    if (!int.TryParse(gm.Groups[2].Value, out int secInt)) continue;
                    float frac = 0f;
                    string msStr = gm.Groups[3].Value;
                    if (!string.IsNullOrEmpty(msStr) && int.TryParse(msStr, out int msVal))
                    {
                        frac = msVal / (float)Math.Pow(10.0, msStr.Length);
                    }
                    result.Add(new RvLyricLine
                    {
                        TimeSec = min * 60f + secInt + frac,
                        Text = text,
                    });
                }
            }

            result.Sort((a, b) => a.TimeSec.CompareTo(b.TimeSec));
            return result;
        }

        private static string FindNearestTrans(List<RvLyricLine> transList, float targetSec)
        {
            string bestText = "";
            float bestDiff = 0.25f;
            for (int i = 0; i < transList.Count; i++)
            {
                float d = Math.Abs(transList[i].TimeSec - targetSec);
                if (d < bestDiff)
                {
                    bestDiff = d;
                    bestText = transList[i].Text;
                }
                else if (transList[i].TimeSec - targetSec > 0.3f)
                {
                    break;
                }
            }
            return bestText;
        }

        private static string BuildWeapiFormBody(string rawJson)
        {
            string secKey = GenerateRandomHex16();
            string first = AesCbcEncryptBase64(rawJson, WEAPI_NONCE);
            string encText = AesCbcEncryptBase64(first, secKey);
            string encSecKey = RsaEncryptNoPaddingHex(secKey, WEAPI_PUBKEY, WEAPI_MODULUS);
            return "params=" + Uri.EscapeDataString(encText) + "&encSecKey=" + Uri.EscapeDataString(encSecKey);
        }

        private static string AesCbcEncryptBase64(string plain, string key)
        {
            using var aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;
            aes.Key = Encoding.UTF8.GetBytes(key);
            aes.IV = WeapiIv;
            using var enc = aes.CreateEncryptor();
            byte[] plainBytes = Encoding.UTF8.GetBytes(plain);
            byte[] cipherBytes = enc.TransformFinalBlock(plainBytes, 0, plainBytes.Length);
            return Convert.ToBase64String(cipherBytes);
        }

        private static string RsaEncryptNoPaddingHex(string secKey, string pubHex, string modHex)
        {
            char[] arr = secKey.ToCharArray();
            Array.Reverse(arr);
            byte[] reversedBytes = Encoding.UTF8.GetBytes(new string(arr));
            var val = new BigInteger(reversedBytes, isUnsigned: true, isBigEndian: true);

            var exp = BigInteger.Parse("0" + pubHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var mod = BigInteger.Parse("0" + modHex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            string hex = BigInteger.ModPow(val, exp, mod).ToString("x", CultureInfo.InvariantCulture);
            if (hex.Length > 256) return hex.Substring(hex.Length - 256);
            return hex.PadLeft(256, '0');
        }

        private static string GenerateRandomHex16()
        {
            Span<byte> buf = stackalloc byte[8];
            RandomNumberGenerator.Fill(buf);
            return Convert.ToHexString(buf).ToLowerInvariant();
        }

        private static string ShortSha256Hex(string input)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input ?? ""));
            return Convert.ToHexString(bytes, 0, 8).ToLowerInvariant();
        }

        private static string GetStringProp(JsonElement el, string name, string defVal)
        {
            if (el.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String)
                return prop.GetString() ?? defVal;
            return defVal;
        }

        private static int GetIntProp(JsonElement el, string name, int defVal)
        {
            if (el.TryGetProperty(name, out var prop) && prop.TryGetInt32(out int v))
                return v;
            return defVal;
        }

        private static long GetLongProp(JsonElement el, string name, long defVal)
        {
            if (el.TryGetProperty(name, out var prop) && prop.TryGetInt64(out long v))
                return v;
            return defVal;
        }
    }
}
