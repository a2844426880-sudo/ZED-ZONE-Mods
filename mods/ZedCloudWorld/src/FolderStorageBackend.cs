using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZedCloudWorld
{
    public sealed class FolderStorageBackend : ICloudStorageBackend
    {
        private readonly string _userFolder;
        private readonly string _worldRoot;

        public FolderStorageBackend(CloudWorldEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            string folder = (entry.FolderPath ?? "").Trim();
            if (string.IsNullOrEmpty(folder))
            {
                throw new InvalidOperationException("未配置共享同步文件夹路径。");
            }
            _userFolder = folder;

            string sub = (entry.RemoteSubPath ?? "").Trim().Replace('/', Path.DirectorySeparatorChar).Trim(Path.DirectorySeparatorChar);
            if (!string.IsNullOrEmpty(entry.WorldId))
            {
                string trimmedFolder = folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (trimmedFolder.EndsWith(entry.WorldId, StringComparison.OrdinalIgnoreCase))
                {
                    _worldRoot = trimmedFolder;
                    return;
                }
            }

            if (string.IsNullOrEmpty(sub))
            {
                sub = string.IsNullOrEmpty(entry.WorldId)
                    ? "ZedCloudWorld"
                    : Path.Combine("ZedCloudWorlds", entry.WorldId);
            }

            _worldRoot = Path.Combine(folder, sub);
        }

        public string WorldRoot => _worldRoot;

        public string DescribeTarget()
        {
            return _worldRoot;
        }

        private string ResolveSafePath(string relativePath)
        {
            string rel = (relativePath ?? "").Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
            string combined = Path.GetFullPath(Path.Combine(_worldRoot, rel));
            string rootFull = Path.GetFullPath(_worldRoot);
            if (!combined.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("非法相对路径: " + relativePath);
            }
            return combined;
        }

        public Task<(bool ok, string message)> TestConnectionAsync(CancellationToken ct)
        {
            return Task.Run(() =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    if (!Directory.Exists(_userFolder))
                    {
                        return (false, "目标共享同步文件夹不存在，请检查路径是否正确: " + _userFolder);
                    }

                    Directory.CreateDirectory(_worldRoot);
                    Directory.CreateDirectory(Path.Combine(_worldRoot, "snapshots"));
                    string probe = Path.Combine(_worldRoot, ".zzcw_probe_" + Guid.NewGuid().ToString("N"));
                    File.WriteAllText(probe, "ok", Encoding.UTF8);
                    string readBack = File.ReadAllText(probe, Encoding.UTF8);
                    File.Delete(probe);
                    if (readBack != "ok")
                    {
                        return (false, "目录读写校验失败。");
                    }
                    return (true, "共享文件夹连接正常 (" + _worldRoot + ")");
                }
                catch (Exception ex)
                {
                    return (false, "共享文件夹不可用: " + ex.Message);
                }
            }, ct);
        }

        public Task EnsureWorldLayoutAsync(CancellationToken ct)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                Directory.CreateDirectory(_worldRoot);
                Directory.CreateDirectory(Path.Combine(_worldRoot, "snapshots"));
            }, ct);
        }

        public async Task<string> ReadTextAsync(string relativePath, CancellationToken ct)
        {
            byte[] data = await ReadBytesAsync(relativePath, ct).ConfigureAwait(false);
            if (data == null) return null;
            return Encoding.UTF8.GetString(data);
        }

        public Task WriteTextAsync(string relativePath, string content, CancellationToken ct)
        {
            byte[] data = Encoding.UTF8.GetBytes(content ?? "");
            return WriteBytesAsync(relativePath, data, ct);
        }

        public async Task<byte[]> ReadBytesAsync(string relativePath, CancellationToken ct)
        {
            string full = ResolveSafePath(relativePath);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                if (!File.Exists(full)) return null;
                try
                {
                    using (var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] buf = new byte[fs.Length];
                        int read = 0;
                        while (read < buf.Length)
                        {
                            int n = await fs.ReadAsync(buf, read, buf.Length - read, ct).ConfigureAwait(false);
                            if (n <= 0) break;
                            read += n;
                        }
                        if (read != buf.Length)
                        {
                            Array.Resize(ref buf, read);
                        }
                        return buf;
                    }
                }
                catch (FileNotFoundException)
                {
                    return null;
                }
                catch (DirectoryNotFoundException)
                {
                    return null;
                }
                catch (IOException) when (attempt < 4)
                {
                    await Task.Delay(180 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }
            return File.ReadAllBytes(full);
        }

        public async Task WriteBytesAsync(string relativePath, byte[] data, CancellationToken ct)
        {
            string full = ResolveSafePath(relativePath);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string tmp = full + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    if (data != null && data.Length > 0)
                    {
                        await fs.WriteAsync(data, 0, data.Length, ct).ConfigureAwait(false);
                    }
                    await fs.FlushAsync(ct).ConfigureAwait(false);
                }

                for (int attempt = 0; attempt < 6; attempt++)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        File.Move(tmp, full, overwrite: true);
                        return;
                    }
                    catch (IOException) when (attempt < 5)
                    {
                        await Task.Delay(200 * (attempt + 1), ct).ConfigureAwait(false);
                    }
                    catch (UnauthorizedAccessException) when (attempt < 5)
                    {
                        await Task.Delay(200 * (attempt + 1), ct).ConfigureAwait(false);
                    }
                }

                File.Move(tmp, full, overwrite: true);
            }
            finally
            {
                try
                {
                    if (File.Exists(tmp)) File.Delete(tmp);
                }
                catch { }
            }
        }

        public Task<List<string>> ListFilesAsync(string relativeDir, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var result = new List<string>();
                string dir = ResolveSafePath(relativeDir);
                if (!Directory.Exists(dir)) return result;

                foreach (string path in Directory.GetFiles(dir))
                {
                    string name = Path.GetFileName(path);
                    if (name.Contains(".tmp.")) continue;
                    result.Add(name);
                }
                return result;
            }, ct);
        }

        public async Task DeleteAsync(string relativePath, CancellationToken ct)
        {
            string full = ResolveSafePath(relativePath);
            for (int attempt = 0; attempt < 4; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                if (!File.Exists(full)) return;
                try
                {
                    File.Delete(full);
                    return;
                }
                catch (IOException) when (attempt < 3)
                {
                    await Task.Delay(150 * (attempt + 1), ct).ConfigureAwait(false);
                }
            }
        }
    }
}
