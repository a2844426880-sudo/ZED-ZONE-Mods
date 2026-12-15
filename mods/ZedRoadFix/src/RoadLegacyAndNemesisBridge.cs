using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using UnityEngine;

namespace ZedRoadFix
{
    internal static class RoadLegacyAndNemesisBridge
    {
        private const uint SidecarMagic = 0x3146525A; // "ZRF1"
        private const int SidecarVersion = 1;
        private const string PatchVerPropKey = "ZRF_PATCH_VER";
        private const string PatchVerValue = "1.0.4";

        private static bool _applyingRoadFix;
        private static bool _scanningPlayerChunks;
        private static string _appliedMapKey = "";

        private static HashSet<long> _addedRoadChunkKeys = new HashSet<long>();
        private static readonly Dictionary<long, byte[]> _addedMaskByChunk = new Dictionary<long, byte[]>();
        private static int _gridW;
        private static int _gridH;
        private static int _mapSizeX = 64;
        private static int _mapSizeY = 40;
        private static int _chunkW = 96;
        private static int _chunkH = 96;
        private static List<int> _wildernessLineIndices = new List<int>();
        private static HashSet<long> _nemesisBaseChunks = new HashSet<long>();

        public static RoadHealthReport LastReport { get; private set; }
        public static IReadOnlyList<int> WildernessLineIndices => _wildernessLineIndices;

        public static void ResetForNewMapLoad()
        {
            _appliedMapKey = "";
            _addedRoadChunkKeys.Clear();
            _addedMaskByChunk.Clear();
            _wildernessLineIndices.Clear();
            _nemesisBaseChunks.Clear();
            LastReport = null;
            RoadAutopilotPatches.ResetForNewMapLoad();
            RoadDrivingComfortPatches.ResetRuntimeCaches();
        }

        public static void ApplyRoadFixBeforeCenterIndex(MapController mc)
        {
            if (_applyingRoadFix || mc == null) return;
            if (!ZedRoadFixPlugin.EnableRoadFix.Value)
            {
                RoadDrivingComfortPatches.RestoreVanillaMapColors(mc);
                return;
            }

            _applyingRoadFix = true;
            try
            {
                // Apply map road color contrast immediately if enabled
                RoadDrivingComfortPatches.ApplyClearMapRoadColors(mc);

                MapData md = mc.mapData;
                string mapId = md != null && !string.IsNullOrEmpty(md.mapId) ? md.mapId : "unknown";
                bool isSecond = GameController.instance?.gameData?.isOnSecondIsland ?? false;
                string configFp = BuildConfigFingerprint(mc, mapId, isSecond);
                string fullRunKey = mapId + "|" + (isSecond ? "i2" : "i1") + "|" + configFp;

                if (string.Equals(_appliedMapKey, fullRunKey, StringComparison.Ordinal))
                    return;

                if (!RoadGridAccessor.TryReadRoadGrid(mc, out byte[] sourceGrid, out int xLen, out int yLen))
                {
                    ZedRoadFixPlugin.LogWarn("BuildRoadCenterIndex 前读取 mainRoadTileIDAry 失败，跳过路网修复。");
                    return;
                }

                _gridW = xLen;
                _gridH = yLen;
                _chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                _chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                _mapSizeX = MapController.mapSizeX > 0 ? MapController.mapSizeX : Math.Max(1, xLen / _chunkW);
                _mapSizeY = MapController.mapSizeY > 0 ? MapController.mapSizeY : Math.Max(1, yLen / _chunkH);

                // If none of the structural road toggles are enabled, just compute report and leave grid untouched
                bool anyRoadStructEnabled =
                    ZedRoadFixPlugin.EnableDeadEndStitching.Value ||
                    ZedRoadFixPlugin.EnableWildernessHighways.Value ||
                    ZedRoadFixPlugin.EnablePoiAndNemesisLinks.Value ||
                    ZedRoadFixPlugin.EnableCoastalRingRoad.Value ||
                    ZedRoadFixPlugin.EnableWideRoadsForLargeVehicles.Value;

                if (!anyRoadStructEnabled)
                {
                    _appliedMapKey = fullRunKey;
                    return;
                }

                int vanillaEdgeCount = md?.roadEdgeList != null ? md.roadEdgeList.Count : 0;
                int vanillaEdgeHash = md?.roadEdgeList != null ? RoadCacheData.ComputeEdgeHash(md.roadEdgeList) : 0;

                // Try loading sidecar cache (road_zedroadfix.bin) without EVER touching vanilla road.bin
                string sidecarPath = GetSidecarCachePath(mapId);
                if (!string.IsNullOrEmpty(sidecarPath) &&
                    TryLoadSidecar(sidecarPath, xLen, yLen, vanillaEdgeCount, vanillaEdgeHash, configFp,
                        out byte[] cachedGrid, out byte[] cachedMask, out List<List<GridPoint>> cachedAllLines,
                        out List<int> cachedWildIdx, out RoadHealthReport cachedReport))
                {
                    if (string.IsNullOrEmpty(cachedReport.MapIdShort))
                    {
                        cachedReport.MapIdShort = mapId.Length > 8 ? mapId.Substring(0, 8) : mapId;
                    }
                    RoadGridAccessor.TryWriteRoadGrid(mc, cachedGrid, xLen, yLen);
                    RoadGridAccessor.ReplaceAllCenterLists(mc, cachedAllLines);
                    CommitAppliedSnapshot(cachedMask, xLen, yLen, cachedWildIdx, cachedReport);
                    _appliedMapKey = fullRunKey;
                    ZedRoadFixPlugin.LogInfo(
                        $"已从独立缓存加载修路成果 ({cachedReport.MapIdShort}): 碎片 {cachedReport.BeforeFragments}->{cachedReport.AfterFragments}, 断头 {cachedReport.BeforeDeadEnds}->{cachedReport.AfterDeadEnds}, 耗时 {cachedReport.ElapsedMs}ms (原版 road.bin 保持零污染)");
                    return;
                }

                var sourceLines = RoadGridAccessor.ReadCenterLists(mc);

                // Load optional ZedNemesis bases (zero assembly dependency)
                var externalAnchors = new List<RoadAnchorRequest>(16);
                _nemesisBaseChunks.Clear();
                if (ZedRoadFixPlugin.EnablePoiAndNemesisLinks.Value)
                {
                    LoadNemesisAnchorsAndBlockSet(mapId, isSecond, xLen, yLen, externalAnchors, _nemesisBaseChunks);
                    var isoPois = RoadGridAccessor.CollectIsolatedPoiAnchors(mc, sourceGrid, xLen, yLen);
                    externalAnchors.AddRange(isoPois);
                }

                // Collect initial known player-built chunks from in-memory caches
                var playerBuiltChunks = CollectInMemoryPlayerBuiltChunks(mc);
                var opts = BuildCurrentOptions();

                RoadFixResult fixResult = null;
                const int maxGuardPasses = 2;
                for (int pass = 0; pass < maxGuardPasses; pass++)
                {
                    byte[] navFlags = RoadGridAccessor.BuildObstacleMaskFromGame(
                        mc, xLen, yLen, opts.NavCellStep, out int navW, out int navH,
                        playerBuiltChunks, sourceGrid);

                    // Block ZedNemesis interior chunks (leaving gate exterior clear)
                    MarkNemesisInteriorsBlocked(navFlags, navW, navH, opts.NavCellStep, _nemesisBaseChunks);

                    fixResult = RoadStitchAndWilderness.RunRoadFix(
                        sourceGrid, xLen, yLen, sourceLines,
                        navFlags, navW, navH, opts.NavCellStep,
                        externalAnchors, opts, playerBuiltChunks.Count);

                    // Inspect any existing on-disk chunks touched by newly added roads for hidden player-built bases
                    int newlyFoundPlayerChunks = ScanTouchedDiskChunksForPlayerBuilt(mapId, fixResult.TouchedChunks, playerBuiltChunks);
                    if (newlyFoundPlayerChunks == 0)
                        break;

                    ZedRoadFixPlugin.LogInfo($"发现 {newlyFoundPlayerChunks} 个已建档区块含玩家建筑，自动扩大 12 格禁区并重算绕路...");
                }

                if (fixResult != null)
                {
                    var rep = fixResult.Report;
                    rep.MapIdShort = mapId.Length > 8 ? mapId.Substring(0, 8) : mapId;
                    RoadGridAccessor.TryWriteRoadGrid(mc, fixResult.Grid, xLen, yLen);
                    RoadGridAccessor.AppendCenterLists(mc, fixResult.AddedCenterLines);
                    CommitAppliedSnapshot(fixResult.AddedMask, xLen, yLen, fixResult.WildernessLineIndices, rep);

                    if (!string.IsNullOrEmpty(sidecarPath))
                    {
                        SaveSidecar(sidecarPath, xLen, yLen, vanillaEdgeCount, vanillaEdgeHash, configFp, fixResult);
                    }

                    _appliedMapKey = fullRunKey;
                    ZedRoadFixPlugin.LogInfo(
                        $"路网修复完成 [{rep.MapIdShort}] | 耗时 {rep.ElapsedMs}ms | 碎片 {rep.BeforeFragments}->{rep.AfterFragments} | 主网 {rep.BeforeMainSharePct:F1}%->{rep.AfterMainSharePct:F1}% | 断头 {rep.BeforeDeadEnds}->{rep.AfterDeadEnds} (-{rep.DeadEndDropPct:F1}%) | 荒野真空 {rep.BeforeWildernessGapWindows}->{rep.AfterWildernessGapWindows} | 新增 +{rep.EstimatedAddedKm:F2}km | 保护玩家区 {rep.ProtectedPlayerChunks}");
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogError("ApplyRoadFixBeforeCenterIndex 异常: " + ex);
            }
            finally
            {
                _applyingRoadFix = false;
            }
        }

        private static void CommitAppliedSnapshot(
            byte[] addedMask, int xLen, int yLen,
            List<int> wildIdx, RoadHealthReport rep)
        {
            _addedMaskByChunk.Clear();
            _addedRoadChunkKeys.Clear();
            _wildernessLineIndices.Clear();
            if (wildIdx != null) _wildernessLineIndices.AddRange(wildIdx);
            LastReport = rep;

            if (addedMask != null && _chunkW > 0 && _chunkH > 0)
            {
                int halfCx = _mapSizeX / 2;
                int halfCy = _mapSizeY / 2;
                int chunkCells = _chunkW * _chunkH;
                for (int x = 0; x < xLen; x++)
                {
                    int ix = x / _chunkW;
                    int lx = x - ix * _chunkW;
                    int cx = ix - halfCx;
                    int col = x * yLen;
                    int localCol = lx * _chunkH;
                    for (int y = 0; y < yLen; y++)
                    {
                        if (addedMask[col + y] == 0) continue;
                        int iy = y / _chunkH;
                        int ly = y - iy * _chunkH;
                        int cy = iy - halfCy;
                        long ck = RoadStitchAndWilderness.ChunkKey(cx, cy);
                        if (!_addedMaskByChunk.TryGetValue(ck, out byte[] buf))
                        {
                            buf = new byte[chunkCells];
                            _addedMaskByChunk[ck] = buf;
                            _addedRoadChunkKeys.Add(ck);
                        }
                        buf[localCol + ly] = 1;
                    }
                }
            }

            RoadAutopilotPatches.InvalidateRouteGridSafe();
        }

        private static RoadFixOptions BuildCurrentOptions()
        {
            return new RoadFixOptions
            {
                EnableDeadEndStitching = ZedRoadFixPlugin.EnableDeadEndStitching.Value,
                EnableWildernessHighways = ZedRoadFixPlugin.EnableWildernessHighways.Value,
                WildernessGapChunkThreshold = Math.Clamp(ZedRoadFixPlugin.WildernessGapChunkThreshold.Value, 3, 16),
                EnablePoiAndNemesisLinks = ZedRoadFixPlugin.EnablePoiAndNemesisLinks.Value,
                EnableCoastalRingRoad = ZedRoadFixPlugin.EnableCoastalRingRoad.Value,
                EnableWideRoadsForLargeVehicles = ZedRoadFixPlugin.EnableWideRoadsForLargeVehicles.Value,
                ExtraRoadHalfWidth = Math.Clamp(ZedRoadFixPlugin.ExtraRoadHalfWidth.Value, 1, 2),
                ChunkSize = _chunkW,
                NavCellStep = 8
            };
        }

        private static string BuildConfigFingerprint(MapController mc, string mapId, bool isSecond)
        {
            long nemStamp = 0;
            string nemPath = GetNemesisPlanPath(mapId, isSecond);
            if (!string.IsNullOrEmpty(nemPath) && File.Exists(nemPath))
            {
                try { nemStamp = File.GetLastWriteTimeUtc(nemPath).Ticks; } catch { }
            }

            return string.Concat(
                "v3|",
                ZedRoadFixPlugin.EnableDeadEndStitching.Value ? "1" : "0",
                ZedRoadFixPlugin.EnableWildernessHighways.Value ? "1" : "0",
                ZedRoadFixPlugin.WildernessGapChunkThreshold.Value.ToString(), "|",
                ZedRoadFixPlugin.EnablePoiAndNemesisLinks.Value ? "1" : "0",
                ZedRoadFixPlugin.EnableCoastalRingRoad.Value ? "1" : "0",
                ZedRoadFixPlugin.EnableWideRoadsForLargeVehicles.Value ? "1" : "0",
                ZedRoadFixPlugin.ExtraRoadHalfWidth.Value.ToString(), "|",
                nemStamp.ToString());
        }

        private static string GetSidecarCachePath(string mapId)
        {
            try
            {
                if (string.IsNullOrEmpty(mapId)) return null;
                string vanillaPath = ChunkDataManager.GetRoadCachePath(mapId);
                if (string.IsNullOrEmpty(vanillaPath)) return null;
                string dir = Path.GetDirectoryName(vanillaPath);
                if (string.IsNullOrEmpty(dir)) return null;
                return Path.Combine(dir, "road_zedroadfix.bin");
            }
            catch
            {
                return null;
            }
        }

        private static bool TryLoadSidecar(
            string path, int xLen, int yLen, int edgeCount, int edgeHash, string expectedFp,
            out byte[] grid, out byte[] mask, out List<List<GridPoint>> allLines,
            out List<int> wildIndices, out RoadHealthReport report)
        {
            grid = null;
            mask = null;
            allLines = null;
            wildIndices = null;
            report = null;

            if (!ZedRoadFixPlugin.NeverOverwriteVanillaRoadBin.Value)
            {
                // Even if user toggled NeverOverwriteVanillaRoadBin off, we still only use safe sidecar to protect saves
            }

            if (!File.Exists(path)) return false;

            try
            {
                using var fs = File.OpenRead(path);
                using var gz = new GZipStream(fs, CompressionMode.Decompress);
                using var br = new BinaryReader(gz, Encoding.UTF8);

                uint magic = br.ReadUInt32();
                int ver = br.ReadInt32();
                int fx = br.ReadInt32();
                int fy = br.ReadInt32();
                int ec = br.ReadInt32();
                int eh = br.ReadInt32();
                string fp = br.ReadString();

                if (magic != SidecarMagic || ver != SidecarVersion ||
                    fx != xLen || fy != yLen || ec != edgeCount || eh != edgeHash ||
                    !string.Equals(fp, expectedFp, StringComparison.Ordinal))
                    return false;

                int total = xLen * yLen;
                grid = br.ReadBytes(total);
                mask = br.ReadBytes(total);
                if (grid.Length != total || mask.Length != total) return false;

                int lc = br.ReadInt32();
                allLines = new List<List<GridPoint>>(lc);
                for (int i = 0; i < lc; i++)
                {
                    int pc = br.ReadInt32();
                    var line = new List<GridPoint>(pc);
                    for (int j = 0; j < pc; j++)
                    {
                        line.Add(new GridPoint(br.ReadInt32(), br.ReadInt32()));
                    }
                    allLines.Add(line);
                }

                int wc = br.ReadInt32();
                wildIndices = new List<int>(wc);
                for (int i = 0; i < wc; i++) wildIndices.Add(br.ReadInt32());

                string repJson = br.ReadString();
                report = JsonSerializer.Deserialize<RoadHealthReport>(repJson, new JsonSerializerOptions { IncludeFields = true });
                if (report == null) return false;
                report.LoadedFromSidecar = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void SaveSidecar(
            string path, int xLen, int yLen, int edgeCount, int edgeHash, string fp, RoadFixResult res)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string tmp = path + ".tmp";
                using (var fs = File.Create(tmp))
                using (var gz = new GZipStream(fs, CompressionMode.Compress))
                using (var bw = new BinaryWriter(gz, Encoding.UTF8))
                {
                    bw.Write(SidecarMagic);
                    bw.Write(SidecarVersion);
                    bw.Write(xLen);
                    bw.Write(yLen);
                    bw.Write(edgeCount);
                    bw.Write(edgeHash);
                    bw.Write(fp);

                    bw.Write(res.Grid, 0, xLen * yLen);
                    bw.Write(res.AddedMask, 0, xLen * yLen);

                    bw.Write(res.AllCenterLines.Count);
                    for (int i = 0; i < res.AllCenterLines.Count; i++)
                    {
                        var l = res.AllCenterLines[i];
                        bw.Write(l.Count);
                        for (int j = 0; j < l.Count; j++)
                        {
                            bw.Write(l[j].X);
                            bw.Write(l[j].Y);
                        }
                    }

                    bw.Write(res.WildernessLineIndices.Count);
                    for (int i = 0; i < res.WildernessLineIndices.Count; i++)
                        bw.Write(res.WildernessLineIndices[i]);

                    string repJson = JsonSerializer.Serialize(res.Report, new JsonSerializerOptions { IncludeFields = true });
                    bw.Write(repJson);
                }

                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("写入独立 sidecar 缓存失败（不影响游戏运行）: " + ex.Message);
            }
        }

        // =========================================================================
        // Player-Built Base Protection & Legacy Wilderness Chunk Safe Patching
        // =========================================================================
        private static HashSet<long> CollectInMemoryPlayerBuiltChunks(MapController mc)
        {
            var set = new HashSet<long>();
            var cdm = ChunkDataManager.instance;
            if (cdm != null && cdm.chunkDataCache != null)
            {
                foreach (var kv in cdm.chunkDataCache)
                {
                    var cd = kv.Value;
                    if (ChunkHasProtectedStructures(cd))
                        set.Add(RoadStitchAndWilderness.ChunkKey(cd.coordinateX, cd.coordinateY));
                }
            }
            return set;
        }

        private static int ScanTouchedDiskChunksForPlayerBuilt(
            string mapId, HashSet<long> touchedChunks, HashSet<long> playerBuiltChunks)
        {
            if (!ZedRoadFixPlugin.EnableLegacySaveSafePatch.Value) return 0;
            if (touchedChunks == null || touchedChunks.Count == 0) return 0;

            var cdm = ChunkDataManager.instance;
            if (cdm == null || string.IsNullOrEmpty(mapId)) return 0;

            string chunkDir = cdm.GetChunkSavePath(mapId);
            if (string.IsNullOrEmpty(chunkDir) || !Directory.Exists(chunkDir)) return 0;

            int newlyAdded = 0;
            _scanningPlayerChunks = true;
            try
            {
                foreach (long key in touchedChunks)
                {
                    int cx = (int)(key >> 32) - _mapSizeX / 2;
                    int cy = (int)key - _mapSizeY / 2;
                    long signedKey = RoadStitchAndWilderness.ChunkKey(cx, cy);
                    if (playerBuiltChunks.Contains(signedKey)) continue;

                    string chunkFile = Path.Combine(chunkDir, $"{cx}_{cy}.chunk");
                    if (!File.Exists(chunkFile)) continue;

                    var coord = new Vector2Int(cx, cy);
                    ChunkData cd = cdm.LoadChunkDataFromCache(coord);
                    if (cd == null)
                    {
                        cd = cdm.LoadChunkData(coord);
                    }
                    if (cd != null && ChunkHasProtectedStructures(cd))
                    {
                        playerBuiltChunks.Add(signedKey);
                        newlyAdded++;
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("检查老存档玩家建筑保护区时遇到轻微异常: " + ex.Message);
            }
            finally
            {
                _scanningPlayerChunks = false;
            }
            return newlyAdded;
        }

        internal static bool ChunkHasPlayerBuilt(ChunkData cd)
        {
            if (cd == null) return false;
            if (cd.terrainObjectList != null)
            {
                var list = cd.terrainObjectList;
                for (int i = 0; i < list.Count; i++)
                {
                    var tod = list[i];
                    if (tod != null && tod.isPlayerBuilt)
                        return true;
                }
            }
            return false;
        }

        private static bool ContainsExternalCampKeyword(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("Tent", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Campfire", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Bonfire", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Market", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Stall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Trading", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Sandbag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Turret", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("TaskNPC", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Merchant", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Trader", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Barricade", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("CampGate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("WoodenWall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("BrickWall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("MetalWall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("ConcreteWall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("WoodenGate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("帐篷", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("篝火", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("营地", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("商人", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("摊位", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("围墙", StringComparison.Ordinal) >= 0;
        }

        internal static bool ChunkHasExternalModCampOrStructures(ChunkData cd)
        {
            if (cd == null) return false;
            try
            {
                var props = cd.propertyPairs;
                if (props != null && props.Count > 0)
                {
                    for (int i = 0; i < props.Count; i++)
                    {
                        var kv = props[i];
                        if (kv == null || string.IsNullOrEmpty(kv.key)) continue;
                        string k = kv.key;
                        if (k.StartsWith("zrf_", StringComparison.OrdinalIgnoreCase) ||
                            k.StartsWith("zind_", StringComparison.OrdinalIgnoreCase) ||
                            k.StartsWith("ae_", StringComparison.OrdinalIgnoreCase) ||
                            k.StartsWith("rv_", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (k.IndexOf("quest", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            k.IndexOf("camp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            k.IndexOf("zq_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            k.IndexOf("living", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            k.IndexOf("settlement", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            k.IndexOf("faction", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            return true;
                        }
                    }
                }

                var list = cd.terrainObjectList;
                if (list == null || list.Count == 0) return false;

                var gc = GameController.instance;
                bool isWildChunk = (cd.buildingDataList == null || cd.buildingDataList.Count == 0)
                    && (cd.chunkType == ChunkType.Field || cd.chunkType == ChunkType.Edge);
                int campStructHits = 0;

                for (int i = 0; i < list.Count; i++)
                {
                    var tod = list[i];
                    if (tod == null || tod.objectAttrId < 0) continue;

                    if (tod.objectAttrId >= 10000)
                    {
                        string guid = tod.terrainObejctGUID;
                        bool isOwnNat = !string.IsNullOrEmpty(guid) && guid.StartsWith("zind_nat_", StringComparison.OrdinalIgnoreCase);
                        if (!isOwnNat) return true;
                    }

                    if (!isWildChunk) continue;

                    if (tod.productionData != null || !string.IsNullOrEmpty(tod.productionObjectId))
                    {
                        campStructHits++;
                        if (campStructHits >= 3) return true;
                        continue;
                    }

                    var attr = gc != null ? gc.GetTerrainObjectAttrById(tod.objectAttrId) : null;
                    if (attr == null) continue;
                    if (RoadDrivingComfortPatches.IsRoadTelegraphPoleAttr(attr) || RoadDrivingComfortPatches.IsRoadFenceAttr(attr))
                        continue;

                    if (attr.isProductionObject ||
                        ContainsExternalCampKeyword(attr.spriteName) ||
                        ContainsExternalCampKeyword(attr.englishName) ||
                        ContainsExternalCampKeyword(attr.chineseName))
                    {
                        campStructHits++;
                        if (campStructHits >= 3) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal static bool ChunkHasProtectedStructures(ChunkData cd)
        {
            return ChunkHasPlayerBuilt(cd) || ChunkHasExternalModCampOrStructures(cd);
        }

        public static void TrySafePatchLegacyWildernessChunk(ChunkData cd)
        {
            if (_scanningPlayerChunks || _applyingRoadFix || cd == null) return;
            if (!ZedRoadFixPlugin.EnableRoadFix.Value || !ZedRoadFixPlugin.EnableLegacySaveSafePatch.Value) return;
            if (cd.buildingGenInProgress) return;
            if (_addedMaskByChunk.Count == 0) return;

            long key = RoadStitchAndWilderness.ChunkKey(cd.coordinateX, cd.coordinateY);
            if (!_addedRoadChunkKeys.Contains(key)) return;
            if (!_addedMaskByChunk.TryGetValue(key, out byte[] chunkAddedMask) || chunkAddedMask == null) return;

            try
            {
                if (string.Equals(cd.GetProperty(PatchVerPropKey), PatchVerValue, StringComparison.Ordinal))
                    return;

                // Hard rule: NEVER touch any chunk that has buildings, player-built objects, or external mod camps (e.g. ZedQuests)
                if ((cd.buildingDataList != null && cd.buildingDataList.Count > 0) || ChunkHasProtectedStructures(cd))
                {
                    cd.SetProperty(PatchVerPropKey, "PROTECTED");
                    return;
                }

                // Only patch natural wilderness / road / edge chunks safely
                if (cd.chunkType != ChunkType.Field && cd.chunkType != ChunkType.Edge)
                {
                    cd.SetProperty(PatchVerPropKey, "SKIP_TYPE");
                    return;
                }

                var mc = MapController.instance;
                if (mc == null) return;

                int gx0 = (cd.coordinateX + _mapSizeX / 2) * _chunkW;
                int gy0 = (cd.coordinateY + _mapSizeY / 2) * _chunkH;
                if (gx0 < 0 || gy0 < 0 || gx0 + _chunkW > _gridW || gy0 + _chunkH > _gridH) return;

                var localRoadCoords = new HashSet<long>();
                int pavedCount = 0;

                for (int ix = 0; ix < _chunkW; ix++)
                {
                    int gx = gx0 + ix;
                    int localCol = ix * _chunkH;
                    for (int iy = 0; iy < _chunkH; iy++)
                    {
                        int gy = gy0 + iy;
                        if (chunkAddedMask[localCol + iy] == 0) continue;

                        Vector2Int lCoord = mc.RoadIndexToLocalCell(new Vector2Int(gx, gy), cd.coordinate);
                        localRoadCoords.Add(RoadStitchAndWilderness.ChunkKey(lCoord.x, lCoord.y));

                        var existingTile = cd.GetSurfaceTileByLocalCoordinate(lCoord);
                        if (existingTile != null)
                        {
                            if (existingTile.tileId != 1)
                            {
                                existingTile.tileId = 1;
                                pavedCount++;
                            }
                        }
                        else
                        {
                            var tile = new M_TileData();
                            tile.coordinateX = lCoord.x;
                            tile.coordinateY = lCoord.y;
                            tile.tileId = 1;
                            cd.surfaceTileDataList?.Add(tile);
                            if (cd.surfaceTileDataDic != null)
                                cd.surfaceTileDataDic[lCoord] = tile;
                            pavedCount++;
                        }
                    }
                }

                // Clear natural trees/bushes/weeds directly on the newly paved tiles (+1 shoulder)
                int clearedVeg = 0;
                if (cd.terrainObjectList != null && pavedCount > 0)
                {
                    var gc = GameController.instance;
                    var list = cd.terrainObjectList;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        var tod = list[i];
                        if (tod == null || tod.isPlayerBuilt) continue;
                        if (tod.inventoryData != null || tod.inventoryData2 != null || tod.inventoryData3 != null) continue;
                        if (tod.productionData != null || !string.IsNullOrEmpty(tod.productionObjectId) || !string.IsNullOrEmpty(tod.buildSequenceDataId)) continue;
                        if (tod.objectAttrId < 0) continue; // Rule 1: itemId/attrId == 0 valid, only < 0 invalid

                        Vector2 localPos = RoadDrivingComfortPatches.GetTodLocalPos(tod);
                        int lx = Mathf.RoundToInt(localPos.x);
                        int ly = Mathf.RoundToInt(localPos.y);

                        bool onNewRoad = false;
                        for (int dx = -1; dx <= 1 && !onNewRoad; dx++)
                        {
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                if (localRoadCoords.Contains(RoadStitchAndWilderness.ChunkKey(lx + dx, ly + dy)))
                                {
                                    onNewRoad = true;
                                    break;
                                }
                            }
                        }
                        if (!onNewRoad) continue;

                        TerrainObjectAttr attr = gc != null ? gc.GetTerrainObjectAttrById(tod.objectAttrId) : null;
                        if (attr == null) continue;
                        if (IsRemovableNaturalObstacle(attr) || RoadDrivingComfortPatches.IsRoadTelegraphPoleAttr(attr))
                        {
                            list.RemoveAt(i);
                            clearedVeg++;
                        }
                    }
                }

                cd.SetProperty(PatchVerPropKey, PatchVerValue);

                if ((pavedCount > 0 || clearedVeg > 0))
                {
                    cd.pendingSaveFlag = true;
                    var newTex = mc.GenerateMapTexture(cd);
                    if (newTex != null) mc.ReplaceChunkTexture(cd.coordinate, newTex);
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn($"安全补铺荒野区块 ({cd.coordinateX},{cd.coordinateY}) 时跳过: {ex.Message}");
            }
        }

        private static bool IsRemovableNaturalObstacle(TerrainObjectAttr attr)
        {
            try
            {
                if (attr == null || attr.isProductionObject || RoadDrivingComfortPatches.SafeIsBuildable(attr))
                    return false;
                if (!attr.hasCollision) return false;
                string sp = attr.spriteName ?? "";
                // Never remove ores, vehicles, NPCs, or crates
                if (sp.IndexOf("Ore", StringComparison.OrdinalIgnoreCase) >= 0) return false;
                if (attr.efficientTool == ToolType.Chop || attr.efficientTool == ToolType.Cut) return true;
                if (!attr.destructible) return false;
                return sp.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       sp.IndexOf("Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       sp.IndexOf("Vine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                       sp.IndexOf("Plant", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        // =========================================================================
        // Zero-Dependency ZedNemesis Read-Only JSON Discovery
        // =========================================================================
        private static string GetNemesisPlanPath(string mapId, bool isSecondIsland)
        {
            try
            {
                if (string.IsNullOrEmpty(mapId)) return null;

                var sb = new StringBuilder(mapId.Length);
                for (int i = 0; i < mapId.Length; i++)
                {
                    char c = mapId[i];
                    bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_';
                    sb.Append(ok ? c : '_');
                }
                string fileName = sb.ToString() + (isSecondIsland ? "_i2.json" : "_i1.json");

                // 1. Sibling directory relative to current DLL (works when installed in local Mods/)
                string dllDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                string modsDir = !string.IsNullOrEmpty(dllDir) ? Path.GetDirectoryName(dllDir) : null;
                if (!string.IsNullOrEmpty(modsDir))
                {
                    string sibling = Path.Combine(modsDir, "ZedNemesis", "world_plans", fileName);
                    if (File.Exists(sibling)) return sibling;
                }

                // 2. Game root Mods/ZedNemesis/world_plans (works when ZedRoadFix is loaded from Steam Workshop)
                try
                {
                    string dataDir = Application.dataPath;
                    string gameRoot = !string.IsNullOrEmpty(dataDir) ? Directory.GetParent(dataDir)?.FullName : null;
                    if (!string.IsNullOrEmpty(gameRoot))
                    {
                        string localMods = Path.Combine(gameRoot, "Mods", "ZedNemesis", "world_plans", fileName);
                        if (File.Exists(localMods)) return localMods;
                    }
                }
                catch { }

                // 3. Sibling Workshop items under ...\workshop\content\1211600\<id>\...
                if (!string.IsNullOrEmpty(dllDir))
                {
                    DirectoryInfo cur = new DirectoryInfo(dllDir);
                    while (cur != null)
                    {
                        if (string.Equals(cur.Name, "1211600", StringComparison.Ordinal) &&
                            cur.Parent != null &&
                            string.Equals(cur.Parent.Name, "content", StringComparison.OrdinalIgnoreCase))
                        {
                            foreach (DirectoryInfo itemDir in cur.EnumerateDirectories())
                            {
                                string c1 = Path.Combine(itemDir.FullName, "ZedNemesis", "world_plans", fileName);
                                if (File.Exists(c1)) return c1;
                                string c2 = Path.Combine(itemDir.FullName, "world_plans", fileName);
                                if (File.Exists(c2)) return c2;
                            }
                            break;
                        }
                        cur = cur.Parent;
                    }
                }

                return !string.IsNullOrEmpty(modsDir)
                    ? Path.Combine(modsDir, "ZedNemesis", "world_plans", fileName)
                    : null;
            }
            catch
            {
                return null;
            }
        }

        private static void LoadNemesisAnchorsAndBlockSet(
            string mapId, bool isSecondIsland, int xLen, int yLen,
            List<RoadAnchorRequest> anchors, HashSet<long> baseChunks)
        {
            string path = GetNemesisPlanPath(mapId, isSecondIsland);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8));
                if (!doc.RootElement.TryGetProperty("Sites", out var sites) || sites.ValueKind != JsonValueKind.Array)
                    return;

                foreach (var site in sites.EnumerateArray())
                {
                    if (site.TryGetProperty("AbortedByPlayerBase", out var ab) && ab.ValueKind == JsonValueKind.True)
                        continue;

                    int kind = site.TryGetProperty("Kind", out var kv) ? kv.GetInt32() : 0;
                    int ox = site.TryGetProperty("OriginX", out var oxv) ? oxv.GetInt32() : 0;
                    int oy = site.TryGetProperty("OriginY", out var oyv) ? oyv.GetInt32() : 0;
                    int gs = site.TryGetProperty("GateSide", out var gsv) ? gsv.GetInt32() : 0;
                    string name = site.TryGetProperty("DisplayName", out var nv) ? nv.GetString() : "ZedNemesis";

                    int span = kind == 1 ? 2 : 1;
                    for (int dx = 0; dx < span; dx++)
                        for (int dy = 0; dy < span; dy++)
                            baseChunks.Add(RoadStitchAndWilderness.ChunkKey(ox + dx, oy + dy));

                    int baseGx0 = (ox + _mapSizeX / 2) * _chunkW;
                    int baseGy0 = (oy + _mapSizeY / 2) * _chunkH;
                    int midGx = baseGx0 + (span * _chunkW) / 2;
                    int midGy = baseGy0 + (span * _chunkH) / 2;

                    int tx, ty;
                    switch (gs & 3)
                    {
                        case 0: // South
                            tx = midGx;
                            ty = baseGy0 - 1;
                            break;
                        case 1: // North
                            tx = midGx;
                            ty = baseGy0 + span * _chunkH;
                            break;
                        case 2: // West
                            tx = baseGx0 - 1;
                            ty = midGy;
                            break;
                        default: // East
                            tx = baseGx0 + span * _chunkW;
                            ty = midGy;
                            break;
                    }

                    anchors.Add(new RoadAnchorRequest
                    {
                        Label = name ?? "NemesisBase",
                        TargetX = Math.Clamp(tx, 1, xLen - 2),
                        TargetY = Math.Clamp(ty, 1, yLen - 2),
                        Tier = (byte)(kind == 1 ? 2 : 1),
                        IsNemesisBase = true
                    });
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("只读解析 ZedNemesis 基地计划时跳过: " + ex.Message);
            }
        }

        private static void MarkNemesisInteriorsBlocked(
            byte[] navFlags, int navW, int navH, int navStep, HashSet<long> baseChunks)
        {
            if (baseChunks == null || baseChunks.Count == 0) return;
            foreach (long key in baseChunks)
            {
                int cx = (int)(key >> 32);
                int cy = (int)key;
                int gx0 = (cx + _mapSizeX / 2) * _chunkW + 8;
                int gy0 = (cy + _mapSizeY / 2) * _chunkH + 8;
                int gx1 = gx0 + _chunkW - 17;
                int gy1 = gy0 + _chunkH - 17;

                int nx0 = Math.Max(0, gx0 / navStep);
                int nx1 = Math.Min(navW - 1, gx1 / navStep);
                int ny0 = Math.Max(0, gy0 / navStep);
                int ny1 = Math.Min(navH - 1, gy1 / navStep);
                for (int nx = nx0; nx <= nx1; nx++)
                    for (int ny = ny0; ny <= ny1; ny++)
                        navFlags[nx * navH + ny] |= RoadStitchAndWilderness.NavFlagBlocked;
            }
        }
    }

    internal static class RoadBridgePatches
    {
        [HarmonyPatch(typeof(MapController), nameof(MapController.StartRoadCacheReadTask))]
        [HarmonyPrefix]
        public static void OnStartRoadCacheReadTaskPrefix()
        {
            RoadLegacyAndNemesisBridge.ResetForNewMapLoad();
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.BuildRoadCenterIndex))]
        [HarmonyPrefix]
        public static void OnBuildRoadCenterIndexPrefix(MapController __instance)
        {
            RoadLegacyAndNemesisBridge.ApplyRoadFixBeforeCenterIndex(__instance);
        }

        [HarmonyPatch(typeof(ChunkDataManager), nameof(ChunkDataManager.LoadChunkData), new Type[] { typeof(Vector2Int) })]
        [HarmonyPostfix]
        public static void OnLoadChunkData1Postfix(ChunkData __result)
        {
            RoadLegacyAndNemesisBridge.TrySafePatchLegacyWildernessChunk(__result);
        }

        [HarmonyPatch(
            typeof(ChunkDataManager),
            nameof(ChunkDataManager.LoadChunkData),
            new Type[] { typeof(Vector2Int), typeof(ChunkLoadStatus) },
            new ArgumentType[] { ArgumentType.Normal, ArgumentType.Out })]
        [HarmonyPostfix]
        public static void OnLoadChunkData2Postfix(ChunkData __result)
        {
            RoadLegacyAndNemesisBridge.TrySafePatchLegacyWildernessChunk(__result);
        }

        [HarmonyPatch(typeof(BasicChunk), nameof(BasicChunk.Init))]
        [HarmonyPrefix]
        public static void OnBasicChunkInitPrefix(BasicChunk __instance)
        {
            if (__instance != null && __instance.chunkData != null)
            {
                RoadLegacyAndNemesisBridge.TrySafePatchLegacyWildernessChunk(__instance.chunkData);
                RoadDrivingComfortPatches.ThinRoadWrecksInChunk(__instance.chunkData);
                RoadDrivingComfortPatches.ClearRoadSurfaceNaturalObstaclesInChunk(__instance.chunkData);
                RoadDrivingComfortPatches.ClearRoadMidPolesAndFencesInChunk(__instance.chunkData);
            }
        }
    }
}
