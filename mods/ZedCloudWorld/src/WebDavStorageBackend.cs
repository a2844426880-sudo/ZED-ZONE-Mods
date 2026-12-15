using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace ZedCloudWorld
{
    public sealed class WebDavStorageBackend : ICloudStorageBackend
    {
        private static readonly HttpClient SharedClient = CreateHttpClient();

        private readonly string _baseDirUrl;
        private readonly string _authHeader;
        private readonly string _rootUrl;
        private readonly List<string> _subSegments;

        private static HttpClient CreateHttpClient()
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            var client = new HttpClient(handler)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ZedCloudWorld/1.0");
            return client;
        }

        public WebDavStorageBackend(CloudWorldEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            string rawUrl = (entry.WebDavUrl ?? "").Trim();
            if (string.IsNullOrEmpty(rawUrl))
            {
                throw new InvalidOperationException("未填写 WebDAV 服务器地址。");
            }
            if (!rawUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !rawUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                rawUrl = "https://" + rawUrl;
            }
            if (!rawUrl.EndsWith("/")) rawUrl += "/";

            _rootUrl = rawUrl;

            string sub = (entry.RemoteSubPath ?? "").Trim().Replace('\\', '/').Trim('/');
            if (string.IsNullOrEmpty(sub))
            {
                sub = string.IsNullOrEmpty(entry.WorldId)
                    ? "ZedCloudWorld"
                    : "ZedCloudWorlds/" + entry.WorldId.Trim();
            }

            _subSegments = sub.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            _baseDirUrl = CombineSegments(_rootUrl, _subSegments, trailingSlash: true);

            string user = entry.WebDavUsername ?? "";
            string pass = entry.WebDavPassword ?? "";
            if (!string.IsNullOrEmpty(user) || !string.IsNullOrEmpty(pass))
            {
                string rawCred = user + ":" + pass;
                _authHeader = Convert.ToBase64String(Encoding.UTF8.GetBytes(rawCred));
            }
            else
            {
                _authHeader = null;
            }
        }

        public string DescribeTarget()
        {
            return _baseDirUrl;
        }

        private static string CombineSegments(string rootWithTrailingSlash, IEnumerable<string> segments, bool trailingSlash)
        {
            var sb = new StringBuilder(rootWithTrailingSlash);
            foreach (string seg in segments)
            {
                if (string.IsNullOrEmpty(seg)) continue;
                sb.Append(Uri.EscapeDataString(seg));
                sb.Append('/');
            }
            string url = sb.ToString();
            if (!trailingSlash && url.EndsWith("/"))
            {
                url = url.TrimEnd('/');
            }
            return url;
        }

        private string ResolveUrl(string relativePath, bool trailingSlash)
        {
            var segs = (relativePath ?? "")
                .Replace('\\', '/')
                .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            return CombineSegments(_baseDirUrl, segs, trailingSlash);
        }

        private HttpRequestMessage NewRequest(HttpMethod method, string url)
        {
            var req = new HttpRequestMessage(method, url);
            if (!string.IsNullOrEmpty(_authHeader))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Basic", _authHeader);
            }
            return req;
        }

        private async Task<HttpResponseMessage> SendWithTimeoutAsync(Func<HttpRequestMessage> factory, int timeoutSeconds, CancellationToken ct)
        {
            using (var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                linkedCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                using (var req = factory())
                {
                    return await SharedClient.SendAsync(req, HttpCompletionOption.ResponseContentRead, linkedCts.Token).ConfigureAwait(false);
                }
            }
        }

        public async Task<(bool ok, string message)> TestConnectionAsync(CancellationToken ct)
        {
            try
            {
                using (var resp = await SendWithTimeoutAsync(() => NewRequest(HttpMethod.Options, _rootUrl), 20, ct).ConfigureAwait(false))
                {
                    if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                    {
                        return (false, "WebDAV 鉴权失败（HTTP " + (int)resp.StatusCode + "），请检查用户名或应用专用密码。");
                    }
                    if (!resp.IsSuccessStatusCode && resp.StatusCode != HttpStatusCode.MethodNotAllowed && resp.StatusCode != HttpStatusCode.NotImplemented)
                    {
                        // Fall through to MKCOL + write probe as some servers disable OPTIONS
                    }
                }

                await EnsureWorldLayoutAsync(ct).ConfigureAwait(false);

                string probeRel = ".zzcw_probe_" + Guid.NewGuid().ToString("N");
                await WriteTextAsync(probeRel, "ok", ct).ConfigureAwait(false);
                string readBack = await ReadTextAsync(probeRel, ct).ConfigureAwait(false);
                await DeleteAsync(probeRel, ct).ConfigureAwait(false);
                if (readBack != "ok")
                {
                    return (false, "WebDAV 写入后回读内容不匹配。");
                }
                return (true, "WebDAV 连接与读写测试通过！");
            }
            catch (HttpRequestException ex)
            {
                return (false, "WebDAV 网络请求失败: " + ex.Message);
            }
            catch (TaskCanceledException)
            {
                return (false, "WebDAV 连接超时，请检查地址与网络。");
            }
            catch (Exception ex)
            {
                return (false, "WebDAV 测试失败: " + ex.Message);
            }
        }

        public async Task EnsureWorldLayoutAsync(CancellationToken ct)
        {
            var cur = new List<string>();
            foreach (string seg in _subSegments)
            {
                cur.Add(seg);
                string dirUrl = CombineSegments(_rootUrl, cur, trailingSlash: true);
                await MkColSafeAsync(dirUrl, ct).ConfigureAwait(false);
            }
            await MkColSafeAsync(ResolveUrl("snapshots", trailingSlash: true), ct).ConfigureAwait(false);
        }

        private async Task MkColSafeAsync(string dirUrl, CancellationToken ct)
        {
            var mkcol = new HttpMethod("MKCOL");
            using (var resp = await SendWithTimeoutAsync(() => NewRequest(mkcol, dirUrl), 25, ct).ConfigureAwait(false))
            {
                int code = (int)resp.StatusCode;
                if (resp.IsSuccessStatusCode
                    || resp.StatusCode == HttpStatusCode.MethodNotAllowed // 405: already exists
                    || resp.StatusCode == HttpStatusCode.MovedPermanently
                    || resp.StatusCode == HttpStatusCode.Redirect
                    || code == 409)
                {
                    if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                    {
                        throw new HttpRequestException("WebDAV 无权创建目录 (HTTP " + code + ")");
                    }
                    return;
                }

                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                {
                    throw new HttpRequestException("WebDAV 鉴权被拒绝 (HTTP " + code + ")");
                }

                string errBody = "";
                try { errBody = await resp.Content.ReadAsStringAsync().ConfigureAwait(false); } catch { }
                throw new HttpRequestException($"MKCOL {dirUrl} 失败 (HTTP {code}): {errBody}");
            }
        }

        public async Task<string> ReadTextAsync(string relativePath, CancellationToken ct)
        {
            byte[] bytes = await ReadBytesAsync(relativePath, ct).ConfigureAwait(false);
            if (bytes == null) return null;
            return Encoding.UTF8.GetString(bytes);
        }

        public async Task WriteTextAsync(string relativePath, string content, CancellationToken ct)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(content ?? "");
            await WriteBytesAsync(relativePath, bytes, ct).ConfigureAwait(false);
        }

        public async Task<byte[]> ReadBytesAsync(string relativePath, CancellationToken ct)
        {
            string url = ResolveUrl(relativePath, trailingSlash: false);
            int timeoutSec = relativePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 180 : 30;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using (var resp = await SendWithTimeoutAsync(() => NewRequest(HttpMethod.Get, url), timeoutSec, ct).ConfigureAwait(false))
                    {
                        if (resp.StatusCode == HttpStatusCode.NotFound) return null;
                        if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                        {
                            throw new HttpRequestException("WebDAV 读取被拒绝 (HTTP " + (int)resp.StatusCode + ")");
                        }
                        if ((int)resp.StatusCode >= 500 && attempt < 2)
                        {
                            await Task.Delay(500 * (attempt + 1), ct).ConfigureAwait(false);
                            continue;
                        }
                        resp.EnsureSuccessStatusCode();
                        return await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    }
                }
                catch (HttpRequestException) when (attempt < 2)
                {
                    await Task.Delay(500 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }
            return null;
        }

        public async Task WriteBytesAsync(string relativePath, byte[] data, CancellationToken ct)
        {
            string url = ResolveUrl(relativePath, trailingSlash: false);
            int timeoutSec = relativePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ? 180 : 30;
            bool ensuredLayout = false;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                HttpStatusCode? retryConflictOrMissing = null;
                try
                {
                    using (var resp = await SendWithTimeoutAsync(() =>
                    {
                        var req = NewRequest(HttpMethod.Put, url);
                        req.Content = new ByteArrayContent(data ?? Array.Empty<byte>());
                        req.Content.Headers.ContentType = new MediaTypeHeaderValue(
                            relativePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                                ? "application/json"
                                : "application/octet-stream");
                        return req;
                    }, timeoutSec, ct).ConfigureAwait(false))
                    {
                        if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                        {
                            throw new HttpRequestException("WebDAV 写入被拒绝 (HTTP " + (int)resp.StatusCode + ")");
                        }

                        if ((resp.StatusCode == HttpStatusCode.Conflict || resp.StatusCode == HttpStatusCode.NotFound) && !ensuredLayout)
                        {
                            ensuredLayout = true;
                            retryConflictOrMissing = resp.StatusCode;
                        }
                        else if ((int)resp.StatusCode >= 500 && attempt < 2)
                        {
                            await Task.Delay(600 * (attempt + 1), ct).ConfigureAwait(false);
                            continue;
                        }
                        else
                        {
                            resp.EnsureSuccessStatusCode();
                            return;
                        }
                    }

                    if (retryConflictOrMissing.HasValue)
                    {
                        await EnsureWorldLayoutAsync(ct).ConfigureAwait(false);
                        continue;
                    }
                }
                catch (HttpRequestException) when (attempt < 2)
                {
                    await Task.Delay(600 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }
        }

        public async Task<List<string>> ListFilesAsync(string relativeDir, CancellationToken ct)
        {
            var result = new List<string>();
            string dirUrl = ResolveUrl(relativeDir, trailingSlash: true);
            var propfind = new HttpMethod("PROPFIND");
            const string body = "<?xml version=\"1.0\" encoding=\"utf-8\"?><d:propfind xmlns:d=\"DAV:\"><d:prop><d:resourcetype/></d:prop></d:propfind>";

            using (var resp = await SendWithTimeoutAsync(() =>
            {
                var req = NewRequest(propfind, dirUrl);
                req.Headers.Add("Depth", "1");
                req.Content = new StringContent(body, Encoding.UTF8, "application/xml");
                return req;
            }, 30, ct).ConfigureAwait(false))
            {
                if (resp.StatusCode == HttpStatusCode.NotFound) return result;
                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                {
                    throw new HttpRequestException("WebDAV 列出目录被拒绝 (HTTP " + (int)resp.StatusCode + ")");
                }
                resp.EnsureSuccessStatusCode();

                string xml = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(xml)) return result;

                string dirPathNorm = new Uri(dirUrl).AbsolutePath.TrimEnd('/');
                try
                {
                    var doc = XDocument.Parse(xml);
                    foreach (var el in doc.Descendants())
                    {
                        if (!string.Equals(el.Name.LocalName, "href", StringComparison.OrdinalIgnoreCase)) continue;
                        string rawHref = (el.Value ?? "").Trim();
                        if (string.IsNullOrEmpty(rawHref)) continue;

                        string pathOnly = rawHref;
                        if (Uri.TryCreate(rawHref, UriKind.Absolute, out var abs))
                        {
                            pathOnly = abs.AbsolutePath;
                        }

                        if (pathOnly.EndsWith("/")) continue; // skip sub-directories and self directory entry
                        string trimmed = pathOnly.TrimEnd('/');
                        if (string.Equals(Uri.UnescapeDataString(trimmed), Uri.UnescapeDataString(dirPathNorm), StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        int slash = trimmed.LastIndexOf('/');
                        string name = slash >= 0 ? trimmed.Substring(slash + 1) : trimmed;
                        name = Uri.UnescapeDataString(name);
                        if (!string.IsNullOrWhiteSpace(name) && !result.Contains(name))
                        {
                            result.Add(name);
                        }
                    }
                }
                catch
                {
                    // Return partial/empty list gracefully if server returned malformed XML
                }
            }
            return result;
        }

        public async Task DeleteAsync(string relativePath, CancellationToken ct)
        {
            string url = ResolveUrl(relativePath, trailingSlash: false);
            using (var resp = await SendWithTimeoutAsync(() => NewRequest(HttpMethod.Delete, url), 25, ct).ConfigureAwait(false))
            {
                if (resp.StatusCode == HttpStatusCode.NotFound) return;
                if (resp.StatusCode == HttpStatusCode.Unauthorized || resp.StatusCode == HttpStatusCode.Forbidden)
                {
                    throw new HttpRequestException("WebDAV 删除被拒绝 (HTTP " + (int)resp.StatusCode + ")");
                }
                resp.EnsureSuccessStatusCode();
            }
        }
    }
}
