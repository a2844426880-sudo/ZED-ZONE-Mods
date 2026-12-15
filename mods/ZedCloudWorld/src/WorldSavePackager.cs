using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace ZedCloudWorld
{
    public sealed class WorldPackRequest
    {
        public string GameDataRoot { get; set; } = "";
        public string MapDataRoot { get; set; } = "";
        public string GameId { get; set; } = "";
        public int SaveSlotIndex { get; set; } = 0;
        public string MainMapId { get; set; } = "";
        public string SecondIslandMapId { get; set; } = "";
        public List<string> ExtraMapIds { get; set; } = new List<string>();
    }

    public sealed class WorldPackResult
    {
        public byte[] ZipBytes { get; set; }
        public string Sha256 { get; set; }
        public int IncludedFiles { get; set; }
        public long UncompressedBytes { get; set; }
    }

    public static class WorldSavePackager
    {
        private static readonly Regex SnapshotFileRegex = new Regex(@"^world_v(\d+)\.zip$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static string ComputeSha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data ?? Array.Empty<byte>());
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant();
            }
        }

        public static string BuildGameFileName(string gameId, int slotIndex)
        {
            return $"{gameId}_SlotIndex{slotIndex}.game";
        }

        public static int DetectLatestSlotIndex(string gameDataRoot, string gameId, int fallbackSlot)
        {
            if (string.IsNullOrEmpty(gameDataRoot) || string.IsNullOrEmpty(gameId) || !Directory.Exists(gameDataRoot))
            {
                return fallbackSlot;
            }

            string prefix = gameId + "_SlotIndex";
            int bestSlot = fallbackSlot;
            DateTime bestUtc = DateTime.MinValue;
            foreach (string file in Directory.GetFiles(gameDataRoot, prefix + "*.game"))
            {
                string name = Path.GetFileName(file);
                if (!name.EndsWith(".game", StringComparison.OrdinalIgnoreCase)) continue;
                string mid = name.Substring(prefix.Length, name.Length - prefix.Length - ".game".Length);
                if (int.TryParse(mid, NumberStyles.Integer, CultureInfo.InvariantCulture, out int slot))
                {
                    DateTime mtime = File.GetLastWriteTimeUtc(file);
                    if (mtime > bestUtc)
                    {
                        bestUtc = mtime;
                        bestSlot = slot;
                    }
                }
            }
            return bestSlot;
        }

        public static WorldPackResult PackWorldToBytes(WorldPackRequest req)
        {
            if (req == null) throw new ArgumentNullException(nameof(req));
            if (string.IsNullOrWhiteSpace(req.GameId)) throw new InvalidOperationException("缺少存档 GameId。");

            string gameFileName = BuildGameFileName(req.GameId, req.SaveSlotIndex);
            string gameFilePath = Path.Combine(req.GameDataRoot, gameFileName);
            if (!File.Exists(gameFilePath))
            {
                throw new FileNotFoundException("找不到世界主存档文件: " + gameFilePath, gameFilePath);
            }

            var mapIds = new List<string>();
            void AddMap(string id)
            {
                if (string.IsNullOrWhiteSpace(id)) return;
                string trimmed = id.Trim();
                if (!mapIds.Contains(trimmed)) mapIds.Add(trimmed);
            }

            AddMap(req.MainMapId);
            AddMap(req.SecondIslandMapId);
            if (req.ExtraMapIds != null)
            {
                foreach (string id in req.ExtraMapIds) AddMap(id);
            }

            int count = 0;
            long rawBytes = 0;
            byte[] zipBytes;

            using (var ms = new MemoryStream())
            {
                using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
                {
                    byte[] gameBytes = ReadFileWithRetry(gameFilePath);
                    WriteZipEntry(archive, "game/" + gameFileName, gameBytes);
                    count++;
                    rawBytes += gameBytes.Length;

                    foreach (string mapId in mapIds)
                    {
                        string mapDir = Path.Combine(req.MapDataRoot, mapId);
                        if (!Directory.Exists(mapDir)) continue;

                        string mapCfg = Path.Combine(mapDir, "MapConfig.mapconfig");
                        if (File.Exists(mapCfg))
                        {
                            byte[] cfgBytes = ReadFileWithRetry(mapCfg);
                            WriteZipEntry(archive, $"maps/{mapId}/MapConfig.mapconfig", cfgBytes);
                            count++;
                            rawBytes += cfgBytes.Length;
                        }

                        // Pack strictly Chunks/*.chunk; exclude texture/road caches and Chunks_*_SlotIndex* folders
                        string chunksDir = Path.Combine(mapDir, "Chunks");
                        if (Directory.Exists(chunksDir))
                        {
                            foreach (string chunkPath in Directory.GetFiles(chunksDir, "*.chunk", SearchOption.TopDirectoryOnly))
                            {
                                string chunkName = Path.GetFileName(chunkPath);
                                if (chunkName.Contains(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                                var fi = new FileInfo(chunkPath);
                                if (fi.Length <= 0) continue;

                                byte[] cBytes = ReadFileWithRetry(chunkPath);
                                if (cBytes.Length == 0) continue;
                                WriteZipEntry(archive, $"maps/{mapId}/Chunks/{chunkName}", cBytes);
                                count++;
                                rawBytes += cBytes.Length;
                            }
                        }
                    }
                }

                zipBytes = ms.ToArray();
            }

            return new WorldPackResult
            {
                ZipBytes = zipBytes,
                Sha256 = ComputeSha256Hex(zipBytes),
                IncludedFiles = count,
                UncompressedBytes = rawBytes
            };
        }

        private static void WriteZipEntry(ZipArchive archive, string entryPath, byte[] bytes)
        {
            var entry = archive.CreateEntry(entryPath, CompressionLevel.Fastest);
            using (var es = entry.Open())
            {
                if (bytes != null && bytes.Length > 0)
                {
                    es.Write(bytes, 0, bytes.Length);
                }
            }
        }

        private static byte[] ReadFileWithRetry(string path)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        byte[] buf = new byte[fs.Length];
                        int read = 0;
                        while (read < buf.Length)
                        {
                            int n = fs.Read(buf, read, buf.Length - read);
                            if (n <= 0) break;
                            read += n;
                        }
                        if (read != buf.Length) Array.Resize(ref buf, read);
                        return buf;
                    }
                }
                catch (IOException) when (attempt < 4)
                {
                    Thread.Sleep(150 * (attempt + 1));
                }
            }
            return File.ReadAllBytes(path);
        }

        public static void UnpackWorldFromBytes(
            byte[] zipBytes,
            CloudWorldManifest manifest,
            string gameDataRoot,
            string mapDataRoot,
            string safetyBackupRoot,
            Action<string, long, string, int> writeBackupManifestFn)
        {
            if (zipBytes == null || zipBytes.Length == 0) throw new InvalidOperationException("云端存档压缩包为空。");
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));
            if (string.IsNullOrWhiteSpace(manifest.GameId)) throw new InvalidOperationException("清单缺少 GameId。");

            if (!string.IsNullOrWhiteSpace(manifest.BundleSha256))
            {
                string actualHash = ComputeSha256Hex(zipBytes);
                if (!string.Equals(actualHash, manifest.BundleSha256, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException($"云端存档校验失败（SHA256 不匹配），已中止覆盖本地存档。期望={manifest.BundleSha256} 实际={actualHash}");
                }
            }

            string tempRoot = Path.Combine(Path.GetTempPath(), "ZedCloudWorld_Stage_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                // 1. Extract and validate staging area
                using (var ms = new MemoryStream(zipBytes))
                using (var archive = new ZipArchive(ms, ZipArchiveMode.Read))
                {
                    string tempRootFull = Path.GetFullPath(tempRoot);
                    foreach (var entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.Name)) continue; // directory
                        string norm = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                        string dest = Path.GetFullPath(Path.Combine(tempRoot, norm));
                        if (!dest.StartsWith(tempRootFull, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException("压缩包包含非法路径: " + entry.FullName);
                        }
                        string parent = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        using (var src = entry.Open())
                        using (var dst = File.Create(dest))
                        {
                            src.CopyTo(dst);
                        }
                    }
                }

                string expectedGameName = BuildGameFileName(manifest.GameId, manifest.SaveSlotIndex);
                string stagedGameDir = Path.Combine(tempRoot, "game");
                string stagedGamePath = Path.Combine(stagedGameDir, expectedGameName);
                if (!File.Exists(stagedGamePath) && Directory.Exists(stagedGameDir))
                {
                    // Cross-slot rollback fallback (e.g. snapshot was saved on SlotIndex0 while latest manifest had SlotIndex5)
                    foreach (string cand in Directory.GetFiles(stagedGameDir, "*.game", SearchOption.TopDirectoryOnly))
                    {
                        string candName = Path.GetFileName(cand);
                        var slotMatch = Regex.Match(candName, @"_SlotIndex(\d+)\.game$", RegexOptions.IgnoreCase);
                        if (slotMatch.Success && int.TryParse(slotMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int actualSlot))
                        {
                            manifest.SaveSlotIndex = actualSlot;
                        }
                        expectedGameName = candName;
                        stagedGamePath = cand;
                        break;
                    }
                }
                if (!File.Exists(stagedGamePath))
                {
                    throw new InvalidDataException("云端压缩包缺少主存档文件: " + expectedGameName);
                }

                // 2. Local safety backup of any existing world/slot files before overwriting
                CreateLocalSafetyBackup(manifest, gameDataRoot, mapDataRoot, safetyBackupRoot);

                // 3. Apply .game file (and remove stale slots / _AutoBackUp for this GameId so GameDataManager always picks this exact snapshot)
                Directory.CreateDirectory(gameDataRoot);
                foreach (string existing in Directory.GetFiles(gameDataRoot, manifest.GameId + "_SlotIndex*.game*"))
                {
                    try { File.Delete(existing); } catch { }
                }
                string destGamePath = Path.Combine(gameDataRoot, expectedGameName);
                string tmpGamePath = destGamePath + ".tmp." + Guid.NewGuid().ToString("N");
                File.Copy(stagedGamePath, tmpGamePath, overwrite: true);
                File.Move(tmpGamePath, destGamePath, overwrite: true);

                // 4. Apply each map folder and mirror Chunks_<gameId>_SlotIndex<slot> + BackupManifest
                string stagedMapsRoot = Path.Combine(tempRoot, "maps");
                if (Directory.Exists(stagedMapsRoot))
                {
                    Directory.CreateDirectory(mapDataRoot);
                    foreach (string stagedMapDir in Directory.GetDirectories(stagedMapsRoot))
                    {
                        string mapId = Path.GetFileName(stagedMapDir);
                        string targetMapDir = Path.Combine(mapDataRoot, mapId);
                        Directory.CreateDirectory(targetMapDir);

                        string stagedCfg = Path.Combine(stagedMapDir, "MapConfig.mapconfig");
                        if (File.Exists(stagedCfg))
                        {
                            string destCfg = Path.Combine(targetMapDir, "MapConfig.mapconfig");
                            File.Copy(stagedCfg, destCfg, overwrite: true);
                        }

                        string stagedChunksDir = Path.Combine(stagedMapDir, "Chunks");
                        string liveChunksDir = Path.Combine(targetMapDir, "Chunks");
                        string slotBackupDir = Path.Combine(targetMapDir, $"Chunks_{manifest.GameId}_SlotIndex{manifest.SaveSlotIndex}");

                        Directory.CreateDirectory(liveChunksDir);
                        Directory.CreateDirectory(slotBackupDir);

                        ClearChunkFilesInDir(liveChunksDir);
                        ClearChunkFilesInDir(slotBackupDir);

                        if (Directory.Exists(stagedChunksDir))
                        {
                            foreach (string cFile in Directory.GetFiles(stagedChunksDir, "*.chunk", SearchOption.TopDirectoryOnly))
                            {
                                string cName = Path.GetFileName(cFile);
                                File.Copy(cFile, Path.Combine(liveChunksDir, cName), overwrite: true);
                                File.Copy(cFile, Path.Combine(slotBackupDir, cName), overwrite: true);
                            }
                        }

                        if (writeBackupManifestFn != null)
                        {
                            writeBackupManifestFn(slotBackupDir, manifest.SaveGeneration, manifest.GameId, manifest.SaveSlotIndex);
                        }

                        if (!string.Equals(mapId, manifest.MainMapId, StringComparison.OrdinalIgnoreCase) &&
                            !string.Equals(mapId, manifest.SecondIslandMapId, StringComparison.OrdinalIgnoreCase))
                        {
                            if (manifest.ExtraMapIds == null) manifest.ExtraMapIds = new List<string>();
                            if (!manifest.ExtraMapIds.Contains(mapId)) manifest.ExtraMapIds.Add(mapId);
                        }
                    }
                }
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
                }
                catch { }
            }
        }

        private static void ClearChunkFilesInDir(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (string f in Directory.GetFiles(dir, "*.chunk", SearchOption.TopDirectoryOnly))
            {
                try { File.Delete(f); } catch { }
            }
        }

        private static void CreateLocalSafetyBackup(
            CloudWorldManifest manifest,
            string gameDataRoot,
            string mapDataRoot,
            string safetyBackupRoot)
        {
            if (string.IsNullOrWhiteSpace(safetyBackupRoot)) return;
            try
            {
                string stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
                string worldSafeRoot = Path.Combine(safetyBackupRoot, SanitizeName(manifest.WorldId));
                string backupDir = Path.Combine(worldSafeRoot, stamp);

                bool copiedAnything = false;
                if (Directory.Exists(gameDataRoot))
                {
                    foreach (string existingGame in Directory.GetFiles(gameDataRoot, manifest.GameId + "_SlotIndex*.game*"))
                    {
                        string dstDir = Path.Combine(backupDir, "GameData");
                        Directory.CreateDirectory(dstDir);
                        File.Copy(existingGame, Path.Combine(dstDir, Path.GetFileName(existingGame)), overwrite: true);
                        copiedAnything = true;
                    }
                }

                var mapIds = new List<string>();
                if (!string.IsNullOrWhiteSpace(manifest.MainMapId)) mapIds.Add(manifest.MainMapId);
                if (!string.IsNullOrWhiteSpace(manifest.SecondIslandMapId)) mapIds.Add(manifest.SecondIslandMapId);
                if (manifest.ExtraMapIds != null) mapIds.AddRange(manifest.ExtraMapIds);

                foreach (string mapId in mapIds)
                {
                    if (string.IsNullOrWhiteSpace(mapId)) continue;
                    string srcChunks = Path.Combine(mapDataRoot, mapId, "Chunks");
                    if (Directory.Exists(srcChunks))
                    {
                        string dstChunks = Path.Combine(backupDir, "MapData", mapId, "Chunks");
                        Directory.CreateDirectory(dstChunks);
                        foreach (string cf in Directory.GetFiles(srcChunks, "*.chunk"))
                        {
                            File.Copy(cf, Path.Combine(dstChunks, Path.GetFileName(cf)), overwrite: true);
                            copiedAnything = true;
                        }
                    }
                }

                if (copiedAnything && Directory.Exists(worldSafeRoot))
                {
                    var dirs = new List<DirectoryInfo>(new DirectoryInfo(worldSafeRoot).GetDirectories());
                    dirs.Sort((a, b) => string.CompareOrdinal(b.Name, a.Name));
                    for (int i = 5; i < dirs.Count; i++)
                    {
                        try { dirs[i].Delete(recursive: true); } catch { }
                    }
                }
            }
            catch
            {
                // Safety backup best-effort; do not block cloud sync if local folder had nothing yet
            }
        }

        private static string SanitizeName(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "default";
            var chars = raw.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (!char.IsLetterOrDigit(c) && c != '-' && c != '_') chars[i] = '_';
            }
            return new string(chars);
        }

        public static List<int> ParseSortedSnapshotVersions(IEnumerable<string> filenames)
        {
            var versions = new List<int>();
            if (filenames == null) return versions;
            foreach (string f in filenames)
            {
                var m = SnapshotFileRegex.Match(f ?? "");
                if (m.Success && int.TryParse(m.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
                {
                    if (!versions.Contains(v)) versions.Add(v);
                }
            }
            versions.Sort((a, b) => b.CompareTo(a));
            return versions;
        }

        public static async Task PruneCloudSnapshotsAsync(ICloudStorageBackend backend, int keepCount, CancellationToken ct)
        {
            if (backend == null || keepCount < 1) return;
            try
            {
                var files = await backend.ListFilesAsync("snapshots", ct).ConfigureAwait(false);
                var versions = ParseSortedSnapshotVersions(files);
                for (int i = keepCount; i < versions.Count; i++)
                {
                    await backend.DeleteAsync($"snapshots/world_v{versions[i]}.zip", ct).ConfigureAwait(false);
                }
            }
            catch
            {
                // Pruning failure must never fail an upload
            }
        }
    }
}
