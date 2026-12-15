using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRoadFix
{
    internal static class RoadGridAccessor
    {
        public static bool TryReadRoadGrid(MapController mc, out byte[] flatGrid, out int xLen, out int yLen)
        {
            flatGrid = null;
            xLen = 0;
            yLen = 0;
            if (mc == null) return false;

            Il2CppObjectBase gridObj = mc.mainRoadTileIDAry;
            if (gridObj == null) return false;

            var ilArr = gridObj.TryCast<Il2CppSystem.Array>();
            if (ilArr == null || ilArr.GetRank() != 2) return false;

            xLen = ilArr.GetLength(0);
            yLen = ilArr.GetLength(1);
            if (xLen <= 0 || yLen <= 0) return false;

            int total = checked(xLen * yLen);
            flatGrid = new byte[total];

            // Fast native copy verified by GetRoadIDByPosition & BuildRoadCenterIndex assembly:
            // Il2CppArray bounds ptr at +0x10 ({ ulong length, ulong lower_bound } * rank), byte data at +0x20.
            IntPtr arrPtr = gridObj.Pointer;
            if (arrPtr != IntPtr.Zero && VerifyBoundsMatch(arrPtr, xLen, yLen))
            {
                Marshal.Copy(IntPtr.Add(arrPtr, 0x20), flatGrid, 0, total);
                return true;
            }

            // Safe fallback via Il2CppSystem.Buffer.BlockCopy into a 1D Il2CppStructArray<byte>
            try
            {
                var tmp = new Il2CppStructArray<byte>(total);
                Il2CppSystem.Buffer.BlockCopy(ilArr, 0, tmp.Cast<Il2CppSystem.Array>(), 0, total);
                Marshal.Copy(IntPtr.Add(tmp.Pointer, 0x20), flatGrid, 0, total);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryWriteRoadGrid(MapController mc, byte[] flatGrid, int xLen, int yLen)
        {
            if (mc == null || flatGrid == null) return false;
            Il2CppObjectBase gridObj = mc.mainRoadTileIDAry;
            if (gridObj == null) return false;

            var ilArr = gridObj.TryCast<Il2CppSystem.Array>();
            if (ilArr == null || ilArr.GetRank() != 2) return false;

            int curX = ilArr.GetLength(0);
            int curY = ilArr.GetLength(1);
            if (curX != xLen || curY != yLen) return false;

            int total = checked(xLen * yLen);
            if (flatGrid.Length < total) return false;

            IntPtr arrPtr = gridObj.Pointer;
            if (arrPtr != IntPtr.Zero && VerifyBoundsMatch(arrPtr, xLen, yLen))
            {
                Marshal.Copy(flatGrid, 0, IntPtr.Add(arrPtr, 0x20), total);
                return true;
            }

            try
            {
                var tmp = new Il2CppStructArray<byte>(total);
                Marshal.Copy(flatGrid, 0, IntPtr.Add(tmp.Pointer, 0x20), total);
                Il2CppSystem.Buffer.BlockCopy(tmp.Cast<Il2CppSystem.Array>(), 0, ilArr, 0, total);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static unsafe bool VerifyBoundsMatch(IntPtr arrPtr, int xLen, int yLen)
        {
            try
            {
                IntPtr boundsPtr = Marshal.ReadIntPtr(arrPtr, 0x10);
                if (boundsPtr == IntPtr.Zero) return false;
                // Each Il2CppArrayBounds entry on x64 is { uintptr_t length (8B), intptr_t lower_bound (8B) } = 16 bytes
                ulong len0 = (ulong)Marshal.ReadInt64(boundsPtr, 0);
                long lb0 = Marshal.ReadInt64(boundsPtr, 8);
                ulong len1 = (ulong)Marshal.ReadInt64(boundsPtr, 16);
                long lb1 = Marshal.ReadInt64(boundsPtr, 24);
                return len0 == (ulong)xLen && len1 == (ulong)yLen && lb0 == 0 && lb1 == 0;
            }
            catch
            {
                return false;
            }
        }

        public static List<List<GridPoint>> ReadCenterLists(MapController mc)
        {
            var result = new List<List<GridPoint>>(256);
            if (mc == null) return result;
            var src = mc.mainRoadCenterLists;
            if (src == null) return result;

            int count = src.Count;
            for (int i = 0; i < count; i++)
            {
                var ilLine = src[i];
                if (ilLine == null) continue;
                int pCount = ilLine.Count;
                var line = new List<GridPoint>(pCount);
                for (int j = 0; j < pCount; j++)
                {
                    var v = ilLine[j];
                    line.Add(new GridPoint(v.x, v.y));
                }
                result.Add(line);
            }
            return result;
        }

        public static void AppendCenterLists(MapController mc, IList<List<GridPoint>> addedLines)
        {
            if (mc == null || addedLines == null || addedLines.Count == 0) return;
            var dst = mc.mainRoadCenterLists;
            if (dst == null)
            {
                dst = new Il2CppSystem.Collections.Generic.List<Il2CppSystem.Collections.Generic.List<Vector2Int>>();
                mc.mainRoadCenterLists = dst;
            }

            for (int i = 0; i < addedLines.Count; i++)
            {
                var line = addedLines[i];
                if (line == null || line.Count < 2) continue;
                var ilLine = new Il2CppSystem.Collections.Generic.List<Vector2Int>(line.Count);
                for (int j = 0; j < line.Count; j++)
                {
                    ilLine.Add(new Vector2Int(line[j].X, line[j].Y));
                }
                dst.Add(ilLine);
            }
        }

        public static void ReplaceAllCenterLists(MapController mc, IList<List<GridPoint>> allLines)
        {
            if (mc == null || allLines == null) return;
            var dst = mc.mainRoadCenterLists;
            if (dst == null)
            {
                dst = new Il2CppSystem.Collections.Generic.List<Il2CppSystem.Collections.Generic.List<Vector2Int>>();
                mc.mainRoadCenterLists = dst;
            }
            dst.Clear();

            for (int i = 0; i < allLines.Count; i++)
            {
                var line = allLines[i];
                if (line == null || line.Count < 2) continue;
                var ilLine = new Il2CppSystem.Collections.Generic.List<Vector2Int>(line.Count);
                for (int j = 0; j < line.Count; j++)
                {
                    ilLine.Add(new Vector2Int(line[j].X, line[j].Y));
                }
                dst.Add(ilLine);
            }
        }

        public static void GridPointToChunkAndLocal(
            int gx, int gy, int mapSizeX, int mapSizeY, int chunkW, int chunkH,
            out int cx, out int cy, out int lx, out int ly)
        {
            int ix = gx / chunkW;
            int iy = gy / chunkH;
            cx = ix - mapSizeX / 2;
            cy = iy - mapSizeY / 2;
            lx = gx - ix * chunkW;
            ly = gy - iy * chunkH;
        }

        public static void ChunkAndLocalToGridPoint(
            int cx, int cy, int lx, int ly, int mapSizeX, int mapSizeY, int chunkW, int chunkH,
            out int gx, out int gy)
        {
            gx = (cx + mapSizeX / 2) * chunkW + lx;
            gy = (cy + mapSizeY / 2) * chunkH + ly;
        }

        public static byte[] BuildObstacleMaskFromGame(
            MapController mc,
            int xLen,
            int yLen,
            int navStep,
            out int navW,
            out int navH,
            HashSet<long> playerBuiltChunks,
            byte[] existingRoadGrid)
        {
            navW = (xLen + navStep - 1) / navStep;
            navH = (yLen + navStep - 1) / navStep;
            var nav = new byte[navW * navH];

            int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            int mapSizeX = MapController.mapSizeX > 0 ? MapController.mapSizeX : Math.Max(1, xLen / chunkW);
            int mapSizeY = MapController.mapSizeY > 0 ? MapController.mapSizeY : Math.Max(1, yLen / chunkH);
            int halfCx = mapSizeX / 2;
            int halfCy = mapSizeY / 2;

            Vector2Int roadOff = Vector2Int.zero;
            if (mc != null)
            {
                try { roadOff = mc.roadIndexOffset; } catch { roadOff = Vector2Int.zero; }
            }
            if (roadOff.x == 0 && roadOff.y == 0)
            {
                roadOff = new Vector2Int(halfCx * chunkW + chunkW / 2, halfCy * chunkH + chunkH / 2);
            }

            MapData md = mc != null ? mc.mapData : null;
            float underWater = mc != null ? mc.underWaterThreshold : -0.1f;

            // 1. Mark ocean / water / non-passable POI compounds, TradingCamps & special chunks from MapData
            if (md != null && md.simpleChunkDataList != null)
            {
                var list = md.simpleChunkDataList;
                for (int i = 0; i < list.Count; i++)
                {
                    var scd = list[i];
                    if (scd == null) continue;
                    var ct = scd.chunkType;
                    bool isOcean = ct == ChunkType.Ocean || ct == ChunkType.CargoShip_Front || ct == ChunkType.CargoShip_Middle || ct == ChunkType.CargoShip_Back;
                    bool isLake = ct == ChunkType.Lake;

                    int cxIdx = scd.coordinateX + halfCx;
                    int cyIdx = scd.coordinateY + halfCy;
                    if (cxIdx < 0 || cxIdx >= mapSizeX || cyIdx < 0 || cyIdx >= mapSizeY) continue;

                    int gxBase = cxIdx * chunkW;
                    int gyBase = cyIdx * chunkH;

                    if (isOcean || isLake)
                    {
                        int nx0 = Math.Max(0, gxBase / navStep);
                        int nx1 = Math.Min(navW - 1, (gxBase + chunkW - 1) / navStep);
                        int ny0 = Math.Max(0, gyBase / navStep);
                        int ny1 = Math.Min(navH - 1, (gyBase + chunkH - 1) / navStep);
                        byte flag = isOcean ? (byte)(RoadStitchAndWilderness.NavFlagOcean | RoadStitchAndWilderness.NavFlagBlocked) : RoadStitchAndWilderness.NavFlagBlocked;
                        for (int nx = nx0; nx <= nx1; nx++)
                            for (int ny = ny0; ny <= ny1; ny++)
                                nav[nx * navH + ny] |= flag;
                        continue;
                    }

                    if (ct != ChunkType.Field && ct != ChunkType.Edge)
                    {
                        bool isCampOrSafe = ct == ChunkType.TradingCamp || ct == ChunkType.HordeCamp || ct == ChunkType.Born || ct == ChunkType.SafetyZone;
                        int gx0, gy0, gx1, gy1;
                        if (isCampOrSafe)
                        {
                            const int campPad = 6;
                            gx0 = Math.Max(0, gxBase - campPad);
                            gy0 = Math.Max(0, gyBase - campPad);
                            gx1 = Math.Min(xLen - 1, gxBase + chunkW - 1 + campPad);
                            gy1 = Math.Min(yLen - 1, gyBase + chunkH - 1 + campPad);
                        }
                        else
                        {
                            // Keep outer 8-tile rim open for legal perimeter bypass roads while blocking the 80x80 building interior
                            const int edgeRim = 8;
                            gx0 = Math.Max(0, gxBase + edgeRim);
                            gy0 = Math.Max(0, gyBase + edgeRim);
                            gx1 = Math.Min(xLen - 1, gxBase + chunkW - 1 - edgeRim);
                            gy1 = Math.Min(yLen - 1, gyBase + chunkH - 1 - edgeRim);
                        }

                        int nx0 = Math.Max(0, gx0 / navStep);
                        int nx1 = Math.Min(navW - 1, gx1 / navStep);
                        int ny0 = Math.Max(0, gy0 / navStep);
                        int ny1 = Math.Min(navH - 1, gy1 / navStep);
                        const byte poiFlags = (byte)(RoadStitchAndWilderness.NavFlagBlocked | RoadStitchAndWilderness.NavFlagPoiBlock);
                        for (int nx = nx0; nx <= nx1; nx++)
                            for (int ny = ny0; ny <= ny1; ny++)
                                nav[nx * navH + ny] |= poiFlags;
                    }
                    else if (scd.hasScavengerCamp)
                    {
                        // Protect wilderness scavenger tent camp center footprint
                        int nx0 = Math.Max(0, (gxBase + 32) / navStep);
                        int nx1 = Math.Min(navW - 1, (gxBase + chunkW - 33) / navStep);
                        int ny0 = Math.Max(0, (gyBase + 32) / navStep);
                        int ny1 = Math.Min(navH - 1, (gyBase + chunkH - 33) / navStep);
                        const byte poiFlags = (byte)(RoadStitchAndWilderness.NavFlagBlocked | RoadStitchAndWilderness.NavFlagPoiBlock);
                        for (int nx = nx0; nx <= nx1; nx++)
                            for (int ny = ny0; ny <= ny1; ny++)
                                nav[nx * navH + ny] |= poiFlags;
                    }
                }
            }

            // 2. Sample terrain water / ocean per nav cell (fast coarse probe using MapController APIs)
            if (mc != null)
            {
                for (int nx = 0; nx < navW; nx++)
                {
                    int gx = Math.Clamp(nx * navStep + navStep / 2, 0, xLen - 1);
                    int col = nx * navH;
                    for (int ny = 0; ny < navH; ny++)
                    {
                        if ((nav[col + ny] & RoadStitchAndWilderness.NavFlagOcean) != 0) continue;
                        int gy = Math.Clamp(ny * navStep + navStep / 2, 0, yLen - 1);
                        Vector2 wp = mc.RoadIndexToWorld(new Vector2Int(gx, gy));
                        bool inOcean = mc.IsInOcean(new Vector3(wp.x, wp.y, 0f));
                        if (inOcean)
                        {
                            nav[col + ny] |= (RoadStitchAndWilderness.NavFlagOcean | RoadStitchAndWilderness.NavFlagBlocked);
                            continue;
                        }
                        float hVal = mc.GetTerrainTempHeightByWorldPosition(wp);
                        if (hVal <= underWater)
                        {
                            nav[col + ny] |= RoadStitchAndWilderness.NavFlagBlocked;
                        }
                    }
                }

                // 3. LakeData precise bounds
                if (md != null && md.lakeDataList != null)
                {
                    var lakes = md.lakeDataList;
                    for (int li = 0; li < lakes.Count; li++)
                    {
                        var lake = lakes[li];
                        if (lake == null) continue;
                        int gxMin = Math.Max(0, (lake.originChunkX + halfCx) * chunkW);
                        int gyMin = Math.Max(0, (lake.originChunkY + halfCy) * chunkH);
                        int gxMax = Math.Min(xLen - 1, gxMin + lake.spanX * chunkW - 1);
                        int gyMax = Math.Min(yLen - 1, gyMin + lake.spanY * chunkH - 1);

                        int nx0 = Math.Max(0, gxMin / navStep);
                        int nx1 = Math.Min(navW - 1, gxMax / navStep);
                        int ny0 = Math.Max(0, gyMin / navStep);
                        int ny1 = Math.Min(navH - 1, gyMax / navStep);
                        for (int nx = nx0; nx <= nx1; nx++)
                        {
                            int gx = Math.Clamp(nx * navStep + navStep / 2, 0, xLen - 1);
                            for (int ny = ny0; ny <= ny1; ny++)
                            {
                                int gy = Math.Clamp(ny * navStep + navStep / 2, 0, yLen - 1);
                                Vector2 wp = mc.RoadIndexToWorld(new Vector2Int(gx, gy));
                                if (lake.IsWater(wp.x, wp.y))
                                    nav[nx * navH + ny] |= RoadStitchAndWilderness.NavFlagBlocked;
                            }
                        }
                    }
                }

                // 4. Protect RoadV2 POI compound building interiors using world->roadIndexOffset conversion (GetRoadV2Context fallback for cache-load paths)
                try
                {
                    var ctx = mc.roadV2Ctx;
                    if (ctx == null)
                    {
                        try { ctx = mc.GetRoadV2Context(); } catch { ctx = null; }
                    }
                    if (ctx != null && ctx.compoundList != null)
                    {
                        var comps = ctx.compoundList;
                        const byte poiFlags = (byte)(RoadStitchAndWilderness.NavFlagBlocked | RoadStitchAndWilderness.NavFlagPoiBlock);
                        for (int ci = 0; ci < comps.Count; ci++)
                        {
                            var cw = comps[ci];
                            if (cw == null) continue;
                            var rect = cw.rect;
                            int pad = (cw.scd != null && cw.scd.chunkType == ChunkType.TradingCamp) ? 8 : 2;
                            int gx0 = Math.Max(0, rect.minX + roadOff.x - pad);
                            int gx1 = Math.Min(xLen - 1, rect.maxX + roadOff.x + pad);
                            int gy0 = Math.Max(0, rect.minY + roadOff.y - pad);
                            int gy1 = Math.Min(yLen - 1, rect.maxY + roadOff.y + pad);
                            if (gx0 > gx1 || gy0 > gy1) continue;

                            int nx0 = Math.Max(0, gx0 / navStep);
                            int nx1 = Math.Min(navW - 1, gx1 / navStep);
                            int ny0 = Math.Max(0, gy0 / navStep);
                            int ny1 = Math.Min(navH - 1, gy1 / navStep);
                            for (int nx = nx0; nx <= nx1; nx++)
                                for (int ny = ny0; ny <= ny1; ny++)
                                    nav[nx * navH + ny] |= poiFlags;
                        }
                    }
                }
                catch (Exception ex)
                {
                    ZedRoadFixPlugin.LogWarn("读取 RoadV2 大院建筑保护框时跳过: " + ex.Message);
                }

                // Also block SecondIslandLabCompound site chunks when present
                try
                {
                    var lab = SecondIslandLabCompound.Instance;
                    var scArr = SecondIslandLabCompound.SiteChunks;
                    if (lab != null && scArr != null)
                    {
                        const byte poiFlags = (byte)(RoadStitchAndWilderness.NavFlagBlocked | RoadStitchAndWilderness.NavFlagPoiBlock);
                        for (int si = 0; si < scArr.Length; si++)
                        {
                            Vector2Int c = scArr[si];
                            int cxIdx = c.x + halfCx;
                            int cyIdx = c.y + halfCy;
                            if (cxIdx < 0 || cxIdx >= mapSizeX || cyIdx < 0 || cyIdx >= mapSizeY) continue;
                            int gx0 = cxIdx * chunkW;
                            int gy0 = cyIdx * chunkH;
                            int nx0 = Math.Max(0, gx0 / navStep);
                            int nx1 = Math.Min(navW - 1, (gx0 + chunkW - 1) / navStep);
                            int ny0 = Math.Max(0, gy0 / navStep);
                            int ny1 = Math.Min(navH - 1, (gy0 + chunkH - 1) / navStep);
                            for (int nx = nx0; nx <= nx1; nx++)
                                for (int ny = ny0; ny <= ny1; ny++)
                                    nav[nx * navH + ny] |= poiFlags;
                        }
                    }
                }
                catch { }
            }

            // 5. Strict 12-tile exclusion buffer around every chunk containing player-built objects
            if (playerBuiltChunks != null && playerBuiltChunks.Count > 0)
            {
                const int playerBufferTiles = 12;
                foreach (long cKey in playerBuiltChunks)
                {
                    int cx = (int)(cKey >> 32);
                    int cy = (int)cKey;
                    int gx0 = (cx + halfCx) * chunkW - playerBufferTiles;
                    int gy0 = (cy + halfCy) * chunkH - playerBufferTiles;
                    int gx1 = gx0 + chunkW + playerBufferTiles * 2 - 1;
                    int gy1 = gy0 + chunkH + playerBufferTiles * 2 - 1;

                    int nx0 = Math.Max(0, gx0 / navStep);
                    int nx1 = Math.Min(navW - 1, gx1 / navStep);
                    int ny0 = Math.Max(0, gy0 / navStep);
                    int ny1 = Math.Min(navH - 1, gy1 / navStep);
                    for (int nx = nx0; nx <= nx1; nx++)
                        for (int ny = ny0; ny <= ny1; ny++)
                            nav[nx * navH + ny] |= RoadStitchAndWilderness.NavFlagBlocked;
                }
            }

            // 6. Add 1-cell SoftAvoid ring around hard blocks (and keep existing road grid cells clear of non-water, non-POI blocks)
            var pre = new byte[nav.Length];
            Buffer.BlockCopy(nav, 0, pre, 0, nav.Length);
            for (int nx = 0; nx < navW; nx++)
            {
                for (int ny = 0; ny < navH; ny++)
                {
                    int idx = nx * navH + ny;
                    if ((pre[idx] & RoadStitchAndWilderness.NavFlagBlocked) != 0) continue;
                    bool nearBlock = false;
                    for (int dx = -1; dx <= 1 && !nearBlock; dx++)
                    {
                        int tx = nx + dx;
                        if ((uint)tx >= (uint)navW) continue;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ty = ny + dy;
                            if ((uint)ty >= (uint)navH) continue;
                            if ((pre[tx * navH + ty] & RoadStitchAndWilderness.NavFlagBlocked) != 0)
                            {
                                nearBlock = true;
                                break;
                            }
                        }
                    }
                    if (nearBlock) nav[idx] |= RoadStitchAndWilderness.NavFlagSoftAvoid;
                }
            }

            // Any non-POI, non-ocean cell that already carries an existing road pixel cannot be a map border dead block.
            // Crucially keep NavFlagBlocked + NavFlagPoiBlock intact inside POI compounds & TradingCamps!
            if (existingRoadGrid != null)
            {
                for (int x = 0; x < xLen; x++)
                {
                    int colBase = x * yLen;
                    int nx = Math.Min(navW - 1, x / navStep);
                    for (int y = 0; y < yLen; y++)
                    {
                        if (existingRoadGrid[colBase + y] != 0)
                        {
                            int ny = Math.Min(navH - 1, y / navStep);
                            int nIdx = nx * navH + ny;
                            if ((nav[nIdx] & (RoadStitchAndWilderness.NavFlagPoiBlock | RoadStitchAndWilderness.NavFlagOcean)) == 0)
                            {
                                nav[nIdx] &= unchecked((byte)~RoadStitchAndWilderness.NavFlagBlocked);
                            }
                        }
                    }
                }
            }

            return nav;
        }

        public static List<RoadAnchorRequest> CollectIsolatedPoiAnchors(
            MapController mc, byte[] grid, int xLen, int yLen)
        {
            var anchors = new List<RoadAnchorRequest>(16);
            if (mc == null || mc.mapData == null || grid == null) return anchors;
            var md = mc.mapData;
            var scdList = md.simpleChunkDataList;
            if (scdList == null) return anchors;

            int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            int mapSizeX = MapController.mapSizeX > 0 ? MapController.mapSizeX : Math.Max(1, xLen / chunkW);
            int mapSizeY = MapController.mapSizeY > 0 ? MapController.mapSizeY : Math.Max(1, yLen / chunkH);
            int halfCx = mapSizeX / 2;
            int halfCy = mapSizeY / 2;

            var connectable = MapData.roadConnectableChunkTypes;

            for (int i = 0; i < scdList.Count; i++)
            {
                var scd = scdList[i];
                if (scd == null) continue;
                var ct = scd.chunkType;
                if (ct == ChunkType.Field || ct == ChunkType.Edge || ct == ChunkType.Ocean || ct == ChunkType.Lake ||
                    ct == ChunkType.TradingCamp || ct == ChunkType.HordeCamp || ct == ChunkType.Born || ct == ChunkType.SafetyZone ||
                    ct == ChunkType.CargoShip_Front || ct == ChunkType.CargoShip_Middle || ct == ChunkType.CargoShip_Back)
                    continue;
                if (connectable != null && !connectable.Contains(ct)) continue;

                int gx0 = (scd.coordinateX + halfCx) * chunkW;
                int gy0 = (scd.coordinateY + halfCy) * chunkH;
                if (gx0 < 0 || gy0 < 0 || gx0 + chunkW > xLen || gy0 + chunkH > yLen) continue;

                // Check chunk interior + 8-tile margin around chunk for any existing road pixel
                bool hasRoad = false;
                int rx0 = Math.Max(0, gx0 - 8);
                int rx1 = Math.Min(xLen - 1, gx0 + chunkW + 7);
                int ry0 = Math.Max(0, gy0 - 8);
                int ry1 = Math.Min(yLen - 1, gy0 + chunkH + 7);
                for (int x = rx0; x <= rx1 && !hasRoad; x += 2)
                {
                    int colBase = x * yLen;
                    for (int y = ry0; y <= ry1; y += 2)
                    {
                        if (grid[colBase + y] != 0)
                        {
                            hasRoad = true;
                            break;
                        }
                    }
                }
                if (hasRoad) continue;

                // Select best non-water exterior perimeter anchor across South/North/West/East (8 tiles outside compound)
                int fallbackX = Math.Clamp(gx0 + chunkW / 2, 2, xLen - 3);
                int fallbackY = Math.Clamp(gy0 - 8, 2, yLen - 3);

                int[] candX = new int[4]
                {
                    Math.Clamp(gx0 + chunkW / 2, 2, xLen - 3),
                    Math.Clamp(gx0 + chunkW / 2, 2, xLen - 3),
                    Math.Clamp(gx0 - 8, 2, xLen - 3),
                    Math.Clamp(gx0 + chunkW + 7, 2, xLen - 3)
                };
                int[] candY = new int[4]
                {
                    Math.Clamp(gy0 - 8, 2, yLen - 3),
                    Math.Clamp(gy0 + chunkH + 7, 2, yLen - 3),
                    Math.Clamp(gy0 + chunkH / 2, 2, yLen - 3),
                    Math.Clamp(gy0 + chunkH / 2, 2, yLen - 3)
                };

                int bestX = fallbackX;
                int bestY = fallbackY;
                int bestDistSq = int.MaxValue;
                bool foundSafe = false;

                for (int ci = 0; ci < 4; ci++)
                {
                    int tx = candX[ci];
                    int ty = candY[ci];
                    if (!IsSafePoiAnchor(mc, md, tx, ty)) continue;

                    int dSq = EstimateNearestRoadDistSq(grid, xLen, yLen, tx, ty);
                    if (!foundSafe || dSq < bestDistSq)
                    {
                        foundSafe = true;
                        bestDistSq = dSq;
                        bestX = tx;
                        bestY = ty;
                    }
                }

                anchors.Add(new RoadAnchorRequest
                {
                    Label = ct.ToString(),
                    TargetX = bestX,
                    TargetY = bestY,
                    Tier = (byte)(MapData.GetChunkTier(ct) >= 2 ? 2 : 1),
                    IsNemesisBase = false
                });
            }

            return anchors;
        }

        private static bool IsSafePoiAnchor(MapController mc, MapData md, int gx, int gy)
        {
            if (mc == null) return true;
            try
            {
                Vector2 wp = mc.RoadIndexToWorld(new Vector2Int(gx, gy));
                if (mc.IsInOcean(new Vector3(wp.x, wp.y, 0f))) return false;
                if (mc.IsWaterTileAtCoordinate(new Vector2Int(Mathf.RoundToInt(wp.x), Mathf.RoundToInt(wp.y)))) return false;
                if (mc.GetTerrainTempHeightByWorldPosition(wp) <= mc.underWaterThreshold) return false;
                if (md != null && md.lakeDataList != null)
                {
                    var lakes = md.lakeDataList;
                    for (int i = 0; i < lakes.Count; i++)
                    {
                        var lake = lakes[i];
                        if (lake != null && lake.IsWater(wp.x, wp.y)) return false;
                    }
                }
                return true;
            }
            catch
            {
                return true;
            }
        }

        private static int EstimateNearestRoadDistSq(byte[] grid, int xLen, int yLen, int gx, int gy)
        {
            const int radius = 192;
            const int step = 8;
            int minX = Math.Max(0, gx - radius);
            int maxX = Math.Min(xLen - 1, gx + radius);
            int minY = Math.Max(0, gy - radius);
            int maxY = Math.Min(yLen - 1, gy + radius);

            int best = int.MaxValue;
            for (int x = minX; x <= maxX; x += step)
            {
                int dx = x - gx;
                int dx2 = dx * dx;
                if (dx2 >= best) continue;
                int col = x * yLen;
                for (int y = minY; y <= maxY; y += step)
                {
                    if (grid[col + y] == 0) continue;
                    int dy = y - gy;
                    int d2 = dx2 + dy * dy;
                    if (d2 < best) best = d2;
                }
            }
            return best;
        }
    }
}
