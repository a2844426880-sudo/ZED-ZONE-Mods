using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace ZedRoadFix
{
    public struct GridPoint
    {
        public int X;
        public int Y;

        public GridPoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

    public sealed class RoadAnchorRequest
    {
        public string Label = "";
        public int TargetX;
        public int TargetY;
        public byte Tier = 1; // 1 = Dirt, 2 = Secondary, 3 = Highway
        public bool IsNemesisBase;
    }

    public sealed class RoadFixOptions
    {
        public bool EnableDeadEndStitching = true;
        public bool EnableWildernessHighways = true;
        public int WildernessGapChunkThreshold = 6;
        public bool EnablePoiAndNemesisLinks = true;
        public bool EnableCoastalRingRoad = false;
        public bool EnableWideRoadsForLargeVehicles = false;
        public int ExtraRoadHalfWidth = 1;
        public int ChunkSize = 96;
        public int NavCellStep = 8;
        public int MaxStitchSearchDistanceTiles = 1100;
    }

    public sealed class RoadHealthReport
    {
        public string MapIdShort = "";
        public int MapWidth;
        public int MapHeight;
        public int ChunkCols;
        public int ChunkRows;

        public int BeforeFragments;
        public int AfterFragments;
        public float BeforeMainSharePct;
        public float AfterMainSharePct;

        public int BeforeLineCount;
        public int AfterLineCount;
        public int BeforeDeadEnds;
        public int AfterDeadEnds;
        public float DeadEndDropPct;

        public int BeforeWildernessGapWindows;
        public int AfterWildernessGapWindows;
        public int BeforeRoadChunks;
        public int AfterRoadChunks;

        public int StitchedFragmentLinks;
        public int StitchedDeadEndLinks;
        public int WildernessLinks;
        public int PoiAndNemesisLinks;
        public int CoastalRingLinks;

        public long BeforeRoadPixels;
        public long AfterRoadPixels;
        public long AddedRoadPixels;
        public float EstimatedAddedKm;

        public int ProtectedPlayerChunks;
        public long ElapsedMs;
        public bool LoadedFromSidecar;
    }

    public sealed class RoadFixResult
    {
        public byte[] Grid;
        public List<List<GridPoint>> AllCenterLines = new List<List<GridPoint>>();
        public List<List<GridPoint>> AddedCenterLines = new List<List<GridPoint>>();
        public List<int> WildernessLineIndices = new List<int>();
        public HashSet<long> TouchedChunks = new HashSet<long>();
        public byte[] AddedMask; // 1 for newly added/widened pixels
        public RoadHealthReport Report = new RoadHealthReport();
    }

    /// <summary>
    /// Pure managed C# road connectivity repair, wilderness highway routing,
    /// POI/Nemesis linking, coastal ring road, and large-vehicle widening engine.
    /// Zero Unity/IL2CPP dependencies so both the game mod and offline harness share exact logic.
    /// </summary>
    public static class RoadStitchAndWilderness
    {
        public const byte NavFlagFree = 0;
        public const byte NavFlagBlocked = 1;
        public const byte NavFlagSoftAvoid = 2;
        public const byte NavFlagOcean = 4;
        public const byte NavFlagPoiBlock = 8;

        private const int DeadEndConnectRadius = 10;

        public static long ChunkKey(int cx, int cy)
        {
            return ((long)cx << 32) ^ (uint)cy;
        }

        public static int GetVanillaRadiusByTier(byte tier)
        {
            if (tier >= 3) return 7;
            if (tier == 2) return 5;
            return 3;
        }

        public static RoadFixResult RunRoadFix(
            byte[] sourceGrid,
            int width,
            int height,
            IList<List<GridPoint>> sourceCenterLines,
            byte[] navFlags,
            int navW,
            int navH,
            int navStep,
            IList<RoadAnchorRequest> externalAnchors,
            RoadFixOptions opts,
            int protectedPlayerChunks = 0)
        {
            if (sourceGrid == null) throw new ArgumentNullException(nameof(sourceGrid));
            if (width <= 0 || height <= 0 || sourceGrid.Length < width * height)
                throw new ArgumentException("Invalid grid dimensions");

            opts = opts ?? new RoadFixOptions();
            var sw = Stopwatch.StartNew();

            var result = new RoadFixResult();
            byte[] grid = new byte[width * height];
            Buffer.BlockCopy(sourceGrid, 0, grid, 0, grid.Length);
            byte[] addedMask = new byte[width * height];
            result.Grid = grid;
            result.AddedMask = addedMask;

            var lines = new List<List<GridPoint>>(sourceCenterLines != null ? sourceCenterLines.Count + 256 : 256);
            if (sourceCenterLines != null)
            {
                for (int i = 0; i < sourceCenterLines.Count; i++)
                {
                    var srcLine = sourceCenterLines[i];
                    if (srcLine != null && srcLine.Count > 0)
                        lines.Add(new List<GridPoint>(srcLine));
                }
            }
            result.AllCenterLines = lines;

            int chunkSize = Math.Max(16, opts.ChunkSize);
            int chunkCols = width / chunkSize;
            int chunkRows = height / chunkSize;

            // Ensure nav flags array is valid and road-occupied cells are passable if not water/blocked
            byte[] safeNav = new byte[navW * navH];
            if (navFlags != null && navFlags.Length >= safeNav.Length)
                Buffer.BlockCopy(navFlags, 0, safeNav, 0, safeNav.Length);

            // Track which nav cells contain road pixels for ultra-fast guidance and target snapping
            byte[] navHasRoad = new byte[navW * navH];
            long beforeRoadPixels = 0;
            for (int x = 0; x < width; x++)
            {
                int colBase = x * height;
                int nx = x / navStep;
                if (nx >= navW) nx = navW - 1;
                for (int y = 0; y < height; y++)
                {
                    if (grid[colBase + y] != 0)
                    {
                        beforeRoadPixels++;
                        int ny = y / navStep;
                        if (ny >= navH) ny = navH - 1;
                        navHasRoad[nx * navH + ny] = 1;
                    }
                }
            }

            // Analyze BEFORE metrics
            var compInfoBefore = ComputePixelComponents(grid, width, height);
            int beforeDeadEnds = CountDeadEnds(lines, width, height);
            int gapThreshold = Math.Clamp(opts.WildernessGapChunkThreshold, 3, 16);
            var chunkInfoBefore = ComputeChunkStats(grid, width, height, chunkSize, safeNav, navW, navH, navStep, gapThreshold);

            var report = result.Report;
            report.MapWidth = width;
            report.MapHeight = height;
            report.ChunkCols = chunkCols;
            report.ChunkRows = chunkRows;
            report.BeforeFragments = compInfoBefore.ComponentCount;
            report.BeforeMainSharePct = compInfoBefore.MainSharePct;
            report.BeforeLineCount = lines.Count;
            report.BeforeDeadEnds = beforeDeadEnds;
            report.BeforeWildernessGapWindows = chunkInfoBefore.GapWindows;
            report.BeforeRoadChunks = chunkInfoBefore.RoadChunks;
            report.BeforeRoadPixels = beforeRoadPixels;
            report.ProtectedPlayerChunks = protectedPlayerChunks;

            // Reusable A* scratch buffers
            var astar = new FastAStarContext(navW, navH, navStep);

            // Spatial index over all centerlines (16x16 buckets)
            var lineSpatial = new PolylineSpatialIndex(width, height, 16);
            for (int i = 0; i < lines.Count; i++)
                lineSpatial.AddLine(i, lines[i]);

            // =========================================================================
            // Stage 1: Dead-End & Fragment Stitching
            // =========================================================================
            if (opts.EnableDeadEndStitching)
            {
                // 1A. Connect all isolated pixel-level fragments into the main component
                StitchIsolatedFragments(
                    grid, addedMask, width, height, safeNav, navHasRoad, navW, navH, navStep,
                    lines, result.AddedCenterLines, lineSpatial, astar, compInfoBefore, opts, report, result.TouchedChunks);

                // 1B. Stitch remaining isolated dead-end polyline endpoints to nearest non-self road
                StitchRemainingDeadEnds(
                    grid, addedMask, width, height, safeNav, navHasRoad, navW, navH, navStep,
                    lines, result.AddedCenterLines, lineSpatial, astar, opts, report, result.TouchedChunks);
            }

            // =========================================================================
            // Stage 2: Wilderness Vacuum Highway Bridges (>= NxN chunk gaps)
            // =========================================================================
            if (opts.EnableWildernessHighways)
            {
                BridgeWildernessGaps(
                    grid, addedMask, width, height, chunkSize, gapThreshold,
                    safeNav, navHasRoad, navW, navH, navStep,
                    lines, result.AddedCenterLines, result.WildernessLineIndices,
                    lineSpatial, astar, opts, report, result.TouchedChunks);
            }

            // =========================================================================
            // Stage 3: Isolated POI & ZedNemesis Base Links
            // =========================================================================
            if (opts.EnablePoiAndNemesisLinks && externalAnchors != null && externalAnchors.Count > 0)
            {
                ConnectExternalAnchors(
                    grid, addedMask, width, height,
                    safeNav, navHasRoad, navW, navH, navStep,
                    externalAnchors, lines, result.AddedCenterLines,
                    lineSpatial, astar, opts, report, result.TouchedChunks);
            }

            // =========================================================================
            // Stage 4: Optional Coastal Ring Road
            // =========================================================================
            if (opts.EnableCoastalRingRoad)
            {
                BuildCoastalRingRoad(
                    grid, addedMask, width, height, chunkSize,
                    safeNav, navHasRoad, navW, navH, navStep,
                    lines, result.AddedCenterLines, lineSpatial, astar, opts, report, result.TouchedChunks);
            }

            // =========================================================================
            // Stage 5: Optional Large Vehicle / RV / Mech Road Widening
            // =========================================================================
            if (opts.EnableWideRoadsForLargeVehicles && opts.ExtraRoadHalfWidth > 0)
            {
                WidenRoadsForLargeVehicles(
                    grid, addedMask, width, height,
                    safeNav, navW, navH, navStep,
                    Math.Clamp(opts.ExtraRoadHalfWidth, 1, 2),
                    chunkSize, result.TouchedChunks);
            }

            // Analyze AFTER metrics
            long afterRoadPixels = 0;
            for (int i = 0; i < grid.Length; i++)
                if (grid[i] != 0) afterRoadPixels++;

            var compInfoAfter = ComputePixelComponents(grid, width, height);
            int afterDeadEnds = CountDeadEnds(lines, width, height);
            var chunkInfoAfter = ComputeChunkStats(grid, width, height, chunkSize, safeNav, navW, navH, navStep, gapThreshold);

            report.AfterFragments = compInfoAfter.ComponentCount;
            report.AfterMainSharePct = compInfoAfter.MainSharePct;
            report.AfterLineCount = lines.Count;
            report.AfterDeadEnds = afterDeadEnds;
            report.DeadEndDropPct = beforeDeadEnds > 0
                ? Math.Max(0f, (beforeDeadEnds - afterDeadEnds) * 100f / beforeDeadEnds)
                : 0f;
            report.AfterWildernessGapWindows = chunkInfoAfter.GapWindows;
            report.AfterRoadChunks = chunkInfoAfter.RoadChunks;
            report.AfterRoadPixels = afterRoadPixels;
            report.AddedRoadPixels = Math.Max(0L, afterRoadPixels - beforeRoadPixels);

            double addedCenterTiles = 0.0;
            for (int i = 0; i < result.AddedCenterLines.Count; i++)
            {
                var l = result.AddedCenterLines[i];
                for (int j = 1; j < l.Count; j++)
                {
                    int dx = l[j].X - l[j - 1].X;
                    int dy = l[j].Y - l[j - 1].Y;
                    addedCenterTiles += Math.Sqrt(dx * dx + dy * dy);
                }
            }
            // Game scale: 1 tile ~= 1 meter (96 tiles ~= 96m per chunk)
            report.EstimatedAddedKm = (float)(addedCenterTiles / 1000.0);

            sw.Stop();
            report.ElapsedMs = sw.ElapsedMilliseconds;
            return result;
        }

        // =========================================================================
        // Stage 1A: Connect Isolated Pixel Components to Main Network
        // =========================================================================
        private sealed class FragmentSample
        {
            public int CompId;
            public int PixelCount;
            public GridPoint RepPoint;
            public List<GridPoint> BorderSamples = new List<GridPoint>();
            public List<GridPoint> ExteriorSamples = new List<GridPoint>();
        }

        private static void StitchIsolatedFragments(
            byte[] grid, byte[] addedMask, int width, int height,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            List<List<GridPoint>> lines, List<List<GridPoint>> addedLines,
            PolylineSpatialIndex lineSpatial, FastAStarContext astar,
            ComponentAnalysis beforeInfo, RoadFixOptions opts, RoadHealthReport report,
            HashSet<long> touchedChunks)
        {
            if (beforeInfo.ComponentCount <= 1) return;

            int mainComp = beforeInfo.MainComponentId;
            int compCount = beforeInfo.ComponentCount;

            // Collect up to 16 evenly spaced pixel samples per non-main component (preferring points outside NavFlagPoiBlock),
            // and collect coarse nav cell list belonging to MainSet for fast nearest lookup
            var mainNavCells = new List<int>(8192);
            var mainNavMap = new byte[navW * navH];
            var mainFallbackNavCells = new List<int>(1024);
            var fragSamples = new Dictionary<int, FragmentSample>(compCount);
            var seenPerComp = new int[compCount + 1];

            int[] compLabels = beforeInfo.Labels;
            for (int x = 0; x < width; x++)
            {
                int colBase = x * height;
                int nx = Math.Min(navW - 1, x / navStep);
                for (int y = 0; y < height; y++)
                {
                    int cid = compLabels[colBase + y];
                    if (cid <= 0) continue;
                    int ny = Math.Min(navH - 1, y / navStep);
                    int nIdx = nx * navH + ny;
                    if (cid == mainComp)
                    {
                        if ((navFlags[nIdx] & NavFlagPoiBlock) == 0)
                        {
                            if (mainNavMap[nIdx] == 0)
                            {
                                mainNavMap[nIdx] = 1;
                                mainNavCells.Add(nIdx);
                            }
                        }
                        else
                        {
                            mainFallbackNavCells.Add(nIdx);
                        }
                    }
                    else
                    {
                        if (!fragSamples.TryGetValue(cid, out var fs))
                        {
                            fs = new FragmentSample
                            {
                                CompId = cid,
                                PixelCount = beforeInfo.ComponentSizes[cid - 1],
                                RepPoint = new GridPoint(x, y)
                            };
                            fragSamples[cid] = fs;
                        }
                        bool inPoi = (navFlags[nIdx] & NavFlagPoiBlock) != 0;
                        int countSeen = seenPerComp[cid]++;
                        int stride = Math.Max(1, fs.PixelCount / 20);
                        if (countSeen % stride == 0)
                        {
                            if (!inPoi && fs.ExteriorSamples.Count < 16)
                                fs.ExteriorSamples.Add(new GridPoint(x, y));
                            if (fs.BorderSamples.Count < 16)
                                fs.BorderSamples.Add(new GridPoint(x, y));
                        }
                        if (!inPoi && fs.ExteriorSamples.Count < 4)
                            fs.ExteriorSamples.Add(new GridPoint(x, y));
                    }
                }
            }

            if (mainNavCells.Count == 0 && mainFallbackNavCells.Count > 0)
            {
                for (int i = 0; i < mainFallbackNavCells.Count; i++)
                {
                    int nIdx = mainFallbackNavCells[i];
                    if (mainNavMap[nIdx] == 0)
                    {
                        mainNavMap[nIdx] = 1;
                        mainNavCells.Add(nIdx);
                    }
                }
            }

            // Order fragments by closest Euclidean distance to MainSet (nearest first so chains merge naturally)
            var fragList = new List<FragmentSample>(fragSamples.Values);
            // Bucketed spatial index on mainNavCells for O(1) nearest main-road distance check
            var mainBucket = new NavBucketIndex(navW, navH, 8);
            for (int i = 0; i < mainNavCells.Count; i++)
                mainBucket.Add(mainNavCells[i]);

            fragList.Sort((a, b) =>
            {
                long da = EstimateNearestNavDistSq(a.RepPoint, navStep, navW, navH, mainBucket);
                long db = EstimateNearestNavDistSq(b.RepPoint, navStep, navW, navH, mainBucket);
                return da.CompareTo(db);
            });

            // Map each nav cell in fragments -> compId so A* knows which comp is allowed as start & not target
            // Try connecting each fragment to mainNavMap
            for (int fi = 0; fi < fragList.Count; fi++)
            {
                var frag = fragList[fi];
                var sampleList = frag.ExteriorSamples.Count > 0 ? frag.ExteriorSamples : frag.BorderSamples;
                if (sampleList.Count == 0) continue;

                // Find best pair (sample in frag, nearest point in MainSet)
                GridPoint bestStart = sampleList[0];
                int bestMainNavIdx = -1;
                long bestDistSq = long.MaxValue;

                for (int si = 0; si < sampleList.Count; si++)
                {
                    var sp = sampleList[si];
                    int mNav = mainBucket.FindNearest(sp.X / navStep, sp.Y / navStep, out long dSq);
                    if (mNav >= 0 && dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestStart = sp;
                        bestMainNavIdx = mNav;
                    }
                }

                if (bestMainNavIdx < 0) continue;

                int endNx = bestMainNavIdx / navH;
                int endNy = bestMainNavIdx % navH;
                GridPoint approxTarget = SnapToNearestRoadPixel(grid, width, height, endNx * navStep + navStep / 2, endNy * navStep + navStep / 2, mainComp, compLabels, 24);
                if (approxTarget.X < 0)
                    approxTarget = new GridPoint(Math.Clamp(endNx * navStep + 4, 0, width - 1), Math.Clamp(endNy * navStep + 4, 0, height - 1));

                // Prefer snapping start/end to nearby polyline vertex for topological perfection
                GridPoint startSnap = FindNearestLinePointInSamePixelGroup(lineSpatial, lines, bestStart, 18, out _)
                    ?? bestStart;

                int sNx = Math.Clamp(startSnap.X / navStep, 0, navW - 1);
                int sNy = Math.Clamp(startSnap.Y / navStep, 0, navH - 1);
                int eNx = Math.Clamp(approxTarget.X / navStep, 0, navW - 1);
                int eNy = Math.Clamp(approxTarget.Y / navStep, 0, navH - 1);

                // Run A* stopping early as soon as it enters ANY cell in mainNavMap
                var navPath = astar.FindPath(
                    sNx, sNy, eNx, eNy,
                    navFlags, navHasRoad,
                    targetAcceptMask: mainNavMap,
                    allowSoftAvoid: true,
                    maxNodes: 140000);

                if (navPath == null && bestDistSq < 120 * 120)
                {
                    // Fallback: relax SoftAvoid more or allow direct shoreline bridge if narrow water pinch
                    navPath = astar.FindPath(
                        sNx, sNy, eNx, eNy,
                        navFlags, navHasRoad,
                        targetAcceptMask: mainNavMap,
                        allowSoftAvoid: true,
                        maxNodes: 200000);
                }

                if (navPath == null || navPath.Count == 0) continue;

                // Determine real hit point at end of navPath
                int lastNav = navPath[navPath.Count - 1];
                int hitNx = lastNav / navH;
                int hitNy = lastNav % navH;
                GridPoint endPixel = SnapToNearestRoadPixel(grid, width, height, hitNx * navStep + navStep / 2, hitNy * navStep + navStep / 2, -1, null, 20, mainNavMap, navH, navStep);
                if (endPixel.X < 0) endPixel = approxTarget;
                var endLinePt = lineSpatial.FindNearestPoint(endPixel.X, endPixel.Y, 16, -1);
                if (endLinePt.HasValue) endPixel = endLinePt.Value;

                // Determine tier from source fragment
                byte tier = grid[startSnap.X * height + startSnap.Y];
                if (tier == 0) tier = 1;
                if (tier > 2) tier = 2; // New stitch links max at Secondary unless joining highways

                var fullPolyline = BuildSmoothedTilePolyline(startSnap, endPixel, navPath, navW, navH, navStep, navFlags, width, height);
                if (fullPolyline.Count >= 2)
                {
                    int newIdx = lines.Count;
                    lines.Add(fullPolyline);
                    addedLines.Add(fullPolyline);
                    lineSpatial.AddLine(newIdx, fullPolyline);

                    StampRoadPolyline(grid, addedMask, width, height, fullPolyline, tier, navFlags, navHasRoad, navW, navH, navStep, opts.ChunkSize, touchedChunks);
                    report.StitchedFragmentLinks++;

                    // Add new line's nav cells AND the fragment's pixels into MainSet
                    for (int pi = 0; pi < fullPolyline.Count; pi++)
                    {
                        int pnx = Math.Clamp(fullPolyline[pi].X / navStep, 0, navW - 1);
                        int pny = Math.Clamp(fullPolyline[pi].Y / navStep, 0, navH - 1);
                        int idx = pnx * navH + pny;
                        if (mainNavMap[idx] == 0)
                        {
                            mainNavMap[idx] = 1;
                            mainNavCells.Add(idx);
                            mainBucket.Add(idx);
                        }
                    }
                    for (int bi = 0; bi < frag.BorderSamples.Count; bi++)
                    {
                        var fp = frag.BorderSamples[bi];
                        int fnx = Math.Clamp(fp.X / navStep, 0, navW - 1);
                        int fny = Math.Clamp(fp.Y / navStep, 0, navH - 1);
                        int idx = fnx * navH + fny;
                        if (mainNavMap[idx] == 0)
                        {
                            mainNavMap[idx] = 1;
                            mainNavCells.Add(idx);
                            mainBucket.Add(idx);
                        }
                    }
                }
            }
        }

        // =========================================================================
        // Stage 1B: Stitch Remaining Isolated Polyline Dead Ends
        // =========================================================================
        private struct DeadEndCandidate
        {
            public int LineIndex;
            public GridPoint Pt;
            public GridPoint InwardDirPt;
            public long ApproxNearestDistSq;
        }

        private static void StitchRemainingDeadEnds(
            byte[] grid, byte[] addedMask, int width, int height,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            List<List<GridPoint>> lines, List<List<GridPoint>> addedLines,
            PolylineSpatialIndex lineSpatial, FastAStarContext astar,
            RoadFixOptions opts, RoadHealthReport report, HashSet<long> touchedChunks)
        {
            int originalLineCount = lines.Count;
            var candidates = new List<DeadEndCandidate>(originalLineCount);

            for (int li = 0; li < originalLineCount; li++)
            {
                var pts = lines[li];
                if (pts == null || pts.Count < 4) continue;

                for (int endIdx = 0; endIdx < 2; endIdx++)
                {
                    GridPoint p = endIdx == 0 ? pts[0] : pts[pts.Count - 1];
                    if (lineSpatial.HasOtherLineNear(li, p.X, p.Y, DeadEndConnectRadius))
                        continue;

                    // Skip short dead-end spurs deep inside blocked POI buildings where both ends aren't meant to pass through
                    int inwardIdx = endIdx == 0 ? Math.Min(pts.Count - 1, 12) : Math.Max(0, pts.Count - 13);
                    GridPoint inPt = pts[inwardIdx];

                    // Quick estimate of nearest non-self point
                    var nearestOther = lineSpatial.FindNearestOtherLinePoint(li, p.X, p.Y, opts.MaxStitchSearchDistanceTiles, out long dSq);
                    if (!nearestOther.HasValue) continue;

                    candidates.Add(new DeadEndCandidate
                    {
                        LineIndex = li,
                        Pt = p,
                        InwardDirPt = inPt,
                        ApproxNearestDistSq = dSq
                    });
                }
            }

            // Sort shortest stitches first so mutual dead-ends pair up cleanly without redundant long spiders
            candidates.Sort((a, b) => a.ApproxNearestDistSq.CompareTo(b.ApproxNearestDistSq));

            int maxDistSq = opts.MaxStitchSearchDistanceTiles * opts.MaxStitchSearchDistanceTiles;

            for (int ci = 0; ci < candidates.Count; ci++)
            {
                var cand = candidates[ci];
                // Re-check: an earlier stitch might have already connected this dead end!
                if (lineSpatial.HasOtherLineNear(cand.LineIndex, cand.Pt.X, cand.Pt.Y, DeadEndConnectRadius))
                    continue;

                // Skip legal POI gate aprons & compound terminals so multi-entrance labs/hospitals/camps don't get pierced internally
                if (IsPoiGateOrInteriorTerminal(cand.Pt.X, cand.Pt.Y, navFlags, navW, navH, navStep))
                    continue;

                var targetOpt = lineSpatial.FindNearestOtherLinePoint(cand.LineIndex, cand.Pt.X, cand.Pt.Y, opts.MaxStitchSearchDistanceTiles, out long dSq);
                if (!targetOpt.HasValue || dSq > maxDistSq) continue;

                GridPoint target = targetOpt.Value;
                // Avoid tiny degenerate hops that are already connected by pavement
                if (dSq <= DeadEndConnectRadius * DeadEndConnectRadius) continue;

                int sNx = Math.Clamp(cand.Pt.X / navStep, 0, navW - 1);
                int sNy = Math.Clamp(cand.Pt.Y / navStep, 0, navH - 1);
                int eNx = Math.Clamp(target.X / navStep, 0, navW - 1);
                int eNy = Math.Clamp(target.Y / navStep, 0, navH - 1);

                double euclidNav = Math.Sqrt((eNx - sNx) * (eNx - sNx) + (eNy - sNy) * (eNy - sNy));
                int maxNodes = Math.Clamp((int)(euclidNav * euclidNav * 6 + 6000), 8000, 90000);

                var navPath = astar.FindPath(
                    sNx, sNy, eNx, eNy,
                    navFlags, navHasRoad,
                    targetAcceptMask: null,
                    allowSoftAvoid: true,
                    maxNodes: maxNodes);

                if (navPath == null || navPath.Count == 0) continue;

                // Reject wildly detouring paths across huge bays unless short
                double approxPathLen = navPath.Count * navStep;
                double straightLen = Math.Sqrt(dSq);
                if (straightLen > 120 && approxPathLen > straightLen * 2.65)
                    continue;

                byte tier = grid[Math.Clamp(cand.Pt.X, 0, width - 1) * height + Math.Clamp(cand.Pt.Y, 0, height - 1)];
                if (tier == 0) tier = 1;
                if (tier > 2) tier = 2;

                var fullLine = BuildSmoothedTilePolyline(cand.Pt, target, navPath, navW, navH, navStep, navFlags, width, height);
                if (fullLine.Count >= 2)
                {
                    int newIdx = lines.Count;
                    lines.Add(fullLine);
                    addedLines.Add(fullLine);
                    lineSpatial.AddLine(newIdx, fullLine);

                    StampRoadPolyline(grid, addedMask, width, height, fullLine, tier, navFlags, navHasRoad, navW, navH, navStep, opts.ChunkSize, touchedChunks);
                    report.StitchedDeadEndLinks++;
                }
            }
        }

        // =========================================================================
        // Stage 2: Wilderness Vacuum Gap Highway Bridges
        // =========================================================================
        private static void BridgeWildernessGaps(
            byte[] grid, byte[] addedMask, int width, int height, int chunkSize, int gapThreshold,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            List<List<GridPoint>> lines, List<List<GridPoint>> addedLines, List<int> wildernessLineIndices,
            PolylineSpatialIndex lineSpatial, FastAStarContext astar,
            RoadFixOptions opts, RoadHealthReport report, HashSet<long> touchedChunks)
        {
            int cols = width / chunkSize;
            int rows = height / chunkSize;
            if (cols < gapThreshold || rows < gapThreshold) return;

            var roadChunks = new byte[cols * rows];
            var landChunks = new byte[cols * rows];
            ComputeChunkMasks(grid, width, height, chunkSize, safeNav: navFlags, navW, navH, navStep, roadChunks, landChunks);

            // Track failed gap centers so we never infinite loop if an island pocket is truly unreachable
            var triedCenters = new HashSet<int>();
            int maxIterations = 64;

            for (int iter = 0; iter < maxIterations; iter++)
            {
                if (!FindLargestEmptyGapWindow(roadChunks, landChunks, cols, rows, gapThreshold, triedCenters, out int bestX0, out int bestY0, out int bestSpanX, out int bestSpanY))
                    break;

                int midCx = bestX0 + bestSpanX / 2;
                int midCy = bestY0 + bestSpanY / 2;
                int centerChunkKey = midCx * rows + midCy;
                triedCenters.Add(centerChunkKey);

                // Find safe land tile near center of the gap window
                GridPoint? centerTileOpt = FindSafeLandTileInBox(
                    bestX0 * chunkSize, bestY0 * chunkSize,
                    (bestX0 + bestSpanX) * chunkSize - 1, (bestY0 + bestSpanY) * chunkSize - 1,
                    (midCx * chunkSize + chunkSize / 2), (midCy * chunkSize + chunkSize / 2),
                    navFlags, navW, navH, navStep, width, height);

                if (!centerTileOpt.HasValue)
                {
                    // Mark center unroutable
                    roadChunks[centerChunkKey] = 1;
                    continue;
                }
                GridPoint centerTile = centerTileOpt.Value;

                // Find up to 2 road connection points on opposite sides of centerTile (east/west or north/south)
                bool horizontalSplit = bestSpanX >= bestSpanY;
                GridPoint? sideA = FindNearestRoadInHalfPlane(lineSpatial, lines, centerTile, horizontalSplit ? -1 : 0, horizontalSplit ? 0 : -1, Math.Max(width, height));
                GridPoint? sideB = FindNearestRoadInHalfPlane(lineSpatial, lines, centerTile, horizontalSplit ? 1 : 0, horizontalSplit ? 0 : 1, Math.Max(width, height));

                if (!sideA.HasValue)
                    sideA = lineSpatial.FindNearestPoint(centerTile.X, centerTile.Y, Math.Max(width, height), -1);
                if (!sideB.HasValue)
                    sideB = FindOppositeRoadPoint(lineSpatial, lines, centerTile, sideA, Math.Max(width, height));

                bool anyBuilt = false;
                byte tier = (byte)(Math.Max(bestSpanX, bestSpanY) >= 10 ? 2 : 1);

                // Route A -> Center -> B (or A -> Center if only one side exists)
                if (sideA.HasValue)
                {
                    var pA = RouteAndCommit(
                        sideA.Value, centerTile, tier,
                        grid, addedMask, width, height,
                        navFlags, navHasRoad, navW, navH, navStep,
                        lines, addedLines, wildernessLineIndices, lineSpatial, astar, opts.ChunkSize, touchedChunks);
                    if (pA)
                    {
                        anyBuilt = true;
                        report.WildernessLinks++;
                    }
                }
                if (sideB.HasValue && (!sideA.HasValue || (sideB.Value.X != sideA.Value.X || sideB.Value.Y != sideA.Value.Y)))
                {
                    var pB = RouteAndCommit(
                        centerTile, sideB.Value, tier,
                        grid, addedMask, width, height,
                        navFlags, navHasRoad, navW, navH, navStep,
                        lines, addedLines, wildernessLineIndices, lineSpatial, astar, opts.ChunkSize, touchedChunks);
                    if (pB)
                    {
                        anyBuilt = true;
                        report.WildernessLinks++;
                    }
                }

                // If the gap region is very wide along both axes (e.g. >= 10x7), add a cross spur if needed
                if (anyBuilt && Math.Max(bestSpanX, bestSpanY) >= gapThreshold + 4)
                {
                    GridPoint? sideC = FindNearestRoadInHalfPlane(lineSpatial, lines, centerTile, horizontalSplit ? 0 : -1, horizontalSplit ? -1 : 0, Math.Max(width, height));
                    GridPoint? sideD = FindNearestRoadInHalfPlane(lineSpatial, lines, centerTile, horizontalSplit ? 0 : 1, horizontalSplit ? 1 : 0, Math.Max(width, height));
                    if (sideC.HasValue && Math.Abs(sideC.Value.X - centerTile.X) + Math.Abs(sideC.Value.Y - centerTile.Y) > chunkSize * 2)
                    {
                        if (RouteAndCommit(sideC.Value, centerTile, 1, grid, addedMask, width, height, navFlags, navHasRoad, navW, navH, navStep, lines, addedLines, wildernessLineIndices, lineSpatial, astar, opts.ChunkSize, touchedChunks))
                            report.WildernessLinks++;
                    }
                    if (sideD.HasValue && Math.Abs(sideD.Value.X - centerTile.X) + Math.Abs(sideD.Value.Y - centerTile.Y) > chunkSize * 2)
                    {
                        if (RouteAndCommit(centerTile, sideD.Value, 1, grid, addedMask, width, height, navFlags, navHasRoad, navW, navH, navStep, lines, addedLines, wildernessLineIndices, lineSpatial, astar, opts.ChunkSize, touchedChunks))
                            report.WildernessLinks++;
                    }
                }

                if (anyBuilt)
                {
                    // Refresh roadChunks coverage
                    ComputeChunkMasks(grid, width, height, chunkSize, navFlags, navW, navH, navStep, roadChunks, landChunks);
                }
                else
                {
                    // Could not reach this gap center from any road; mark the center block so window search moves on
                    roadChunks[centerChunkKey] = 1;
                }
            }
        }

        // =========================================================================
        // Stage 3: POI & ZedNemesis Base Links
        // =========================================================================
        private static void ConnectExternalAnchors(
            byte[] grid, byte[] addedMask, int width, int height,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            IList<RoadAnchorRequest> anchors,
            List<List<GridPoint>> lines, List<List<GridPoint>> addedLines,
            PolylineSpatialIndex lineSpatial, FastAStarContext astar,
            RoadFixOptions opts, RoadHealthReport report, HashSet<long> touchedChunks)
        {
            for (int i = 0; i < anchors.Count; i++)
            {
                var req = anchors[i];
                int ax = Math.Clamp(req.TargetX, 1, width - 2);
                int ay = Math.Clamp(req.TargetY, 1, height - 2);

                // If anchor itself sits in a hard block (e.g. slight compound margin), nudge outward to nearest free pixel
                GridPoint? safeAnchor = FindNearestFreePixel(ax, ay, 24, navFlags, navW, navH, navStep, width, height);
                if (!safeAnchor.HasValue) continue;
                GridPoint anchorPt = safeAnchor.Value;

                // Check if road already touches nearby (within 18 tiles)
                var nearRoad = lineSpatial.FindNearestPoint(anchorPt.X, anchorPt.Y, 18, -1);
                if (nearRoad.HasValue) continue;

                var targetRoad = lineSpatial.FindNearestPoint(anchorPt.X, anchorPt.Y, opts.MaxStitchSearchDistanceTiles, -1);
                if (!targetRoad.HasValue)
                    targetRoad = lineSpatial.FindNearestPoint(anchorPt.X, anchorPt.Y, Math.Max(width, height), -1);
                if (!targetRoad.HasValue) continue;

                byte tier = req.Tier == 0 ? (byte)1 : Math.Min((byte)2, req.Tier);
                if (RouteAndCommit(anchorPt, targetRoad.Value, tier, grid, addedMask, width, height,
                    navFlags, navHasRoad, navW, navH, navStep,
                    lines, addedLines, null, lineSpatial, astar, opts.ChunkSize, touchedChunks))
                {
                    report.PoiAndNemesisLinks++;
                }
            }
        }

        // =========================================================================
        // Stage 4: Optional Coastal Ring Road
        // =========================================================================
        private static void BuildCoastalRingRoad(
            byte[] grid, byte[] addedMask, int width, int height, int chunkSize,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            List<List<GridPoint>> lines, List<List<GridPoint>> addedLines,
            PolylineSpatialIndex lineSpatial, FastAStarContext astar,
            RoadFixOptions opts, RoadHealthReport report, HashSet<long> touchedChunks)
        {
            int cols = width / chunkSize;
            int rows = height / chunkSize;
            var roadChunks = new byte[cols * rows];
            var landChunks = new byte[cols * rows];
            ComputeChunkMasks(grid, width, height, chunkSize, navFlags, navW, navH, navStep, roadChunks, landChunks);

            // Compute island center of land chunks
            double sumX = 0, sumY = 0;
            int landCnt = 0;
            for (int cx = 0; cx < cols; cx++)
            {
                for (int cy = 0; cy < rows; cy++)
                {
                    if (landChunks[cx * rows + cy] != 0)
                    {
                        sumX += cx;
                        sumY += cy;
                        landCnt++;
                    }
                }
            }
            if (landCnt < 16) return;
            double centerCx = sumX / landCnt;
            double centerCy = sumY / landCnt;

            // Sample 16 angular sectors around island perimeter (inset 2 chunks from ocean)
            const int sectorCount = 16;
            var ringPoints = new List<GridPoint>(sectorCount);

            for (int s = 0; s < sectorCount; s++)
            {
                double ang = (Math.PI * 2.0 * s) / sectorCount;
                double dirX = Math.Cos(ang);
                double dirY = Math.Sin(ang);

                // Raycast outward from island center to find outermost land chunk, then step back 2 chunks
                int lastValidCx = -1, lastValidCy = -1;
                int prevValidCx = -1, prevValidCy = -1;
                double maxR = Math.Max(cols, rows);
                for (double r = 2.0; r <= maxR; r += 0.5)
                {
                    int cx = (int)Math.Round(centerCx + dirX * r);
                    int cy = (int)Math.Round(centerCy + dirY * r);
                    if (cx < 1 || cx >= cols - 1 || cy < 1 || cy >= rows - 1) break;
                    if (landChunks[cx * rows + cy] != 0)
                    {
                        if (cx != lastValidCx || cy != lastValidCy)
                        {
                            prevValidCx = lastValidCx;
                            prevValidCy = lastValidCy;
                            lastValidCx = cx;
                            lastValidCy = cy;
                        }
                    }
                }

                int pickCx = prevValidCx >= 0 ? prevValidCx : lastValidCx;
                int pickCy = prevValidCy >= 0 ? prevValidCy : lastValidCy;
                if (pickCx < 0) continue;

                GridPoint? safe = FindSafeLandTileInBox(
                    (pickCx - 1) * chunkSize, (pickCy - 1) * chunkSize,
                    (pickCx + 2) * chunkSize - 1, (pickCy + 2) * chunkSize - 1,
                    pickCx * chunkSize + chunkSize / 2, pickCy * chunkSize + chunkSize / 2,
                    navFlags, navW, navH, navStep, width, height);

                if (safe.HasValue)
                    ringPoints.Add(safe.Value);
            }

            if (ringPoints.Count < 4) return;

            for (int i = 0; i < ringPoints.Count; i++)
            {
                GridPoint a = ringPoints[i];
                GridPoint b = ringPoints[(i + 1) % ringPoints.Count];
                if (RouteAndCommit(a, b, 2, grid, addedMask, width, height,
                    navFlags, navHasRoad, navW, navH, navStep,
                    lines, addedLines, null, lineSpatial, astar, opts.ChunkSize, touchedChunks))
                {
                    report.CoastalRingLinks++;
                }
            }
        }

        // =========================================================================
        // Stage 5: Optional Large-Vehicle Road Widening
        // =========================================================================
        private static void WidenRoadsForLargeVehicles(
            byte[] grid, byte[] addedMask, int width, int height,
            byte[] navFlags, int navW, int navH, int navStep,
            int extraRadius, int chunkSize, HashSet<long> touchedChunks)
        {
            byte[] snapshot = new byte[grid.Length];
            Buffer.BlockCopy(grid, 0, snapshot, 0, grid.Length);

            int r2 = extraRadius * extraRadius;
            for (int x = 0; x < width; x++)
            {
                int colBase = x * height;
                for (int y = 0; y < height; y++)
                {
                    byte srcTier = snapshot[colBase + y];
                    if (srcTier == 0) continue;

                    // Only widen along edges of existing road pixels (skip deep interior pixels)
                    bool isBoundary =
                        x == 0 || x == width - 1 || y == 0 || y == height - 1 ||
                        snapshot[(x - 1) * height + y] == 0 ||
                        snapshot[(x + 1) * height + y] == 0 ||
                        snapshot[colBase + y - 1] == 0 ||
                        snapshot[colBase + y + 1] == 0;
                    if (!isBoundary) continue;

                    int x0 = Math.Max(0, x - extraRadius);
                    int x1 = Math.Min(width - 1, x + extraRadius);
                    int y0 = Math.Max(0, y - extraRadius);
                    int y1 = Math.Min(height - 1, y + extraRadius);

                    for (int wx = x0; wx <= x1; wx++)
                    {
                        int dx = wx - x;
                        int wBase = wx * height;
                        int nx = Math.Min(navW - 1, wx / navStep);
                        for (int wy = y0; wy <= y1; wy++)
                        {
                            int dy = wy - y;
                            if (dx * dx + dy * dy > r2) continue;
                            int idx = wBase + wy;
                            if (grid[idx] != 0) continue;

                            int ny = Math.Min(navH - 1, wy / navStep);
                            if ((navFlags[nx * navH + ny] & (NavFlagBlocked | NavFlagOcean | NavFlagPoiBlock)) != 0) continue;

                            grid[idx] = srcTier;
                            addedMask[idx] = 1;
                            touchedChunks.Add(ChunkKey(wx / chunkSize, wy / chunkSize));
                        }
                    }
                }
            }
        }

        // =========================================================================
        // Routing, Smoothing & Rasterization Helpers
        // =========================================================================
        private static bool RouteAndCommit(
            GridPoint start, GridPoint end, byte tier,
            byte[] grid, byte[] addedMask, int width, int height,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            List<List<GridPoint>> lines, List<List<GridPoint>> addedLines, List<int> wildernessIndices,
            PolylineSpatialIndex lineSpatial, FastAStarContext astar,
            int chunkSize, HashSet<long> touchedChunks)
        {
            int sNx = Math.Clamp(start.X / navStep, 0, navW - 1);
            int sNy = Math.Clamp(start.Y / navStep, 0, navH - 1);
            int eNx = Math.Clamp(end.X / navStep, 0, navW - 1);
            int eNy = Math.Clamp(end.Y / navStep, 0, navH - 1);

            var navPath = astar.FindPath(sNx, sNy, eNx, eNy, navFlags, navHasRoad, null, true, 160000);
            if (navPath == null || navPath.Count == 0) return false;

            var polyline = BuildSmoothedTilePolyline(start, end, navPath, navW, navH, navStep, navFlags, width, height);
            if (polyline.Count < 2) return false;

            int newIdx = lines.Count;
            lines.Add(polyline);
            addedLines.Add(polyline);
            if (wildernessIndices != null) wildernessIndices.Add(newIdx);
            lineSpatial.AddLine(newIdx, polyline);

            StampRoadPolyline(grid, addedMask, width, height, polyline, tier, navFlags, navHasRoad, navW, navH, navStep, chunkSize, touchedChunks);
            return true;
        }

        private static List<GridPoint> BuildSmoothedTilePolyline(
            GridPoint start, GridPoint end, List<int> navPath,
            int navW, int navH, int navStep, byte[] navFlags, int width, int height)
        {
            var raw = new List<GridPoint>(navPath.Count + 2);
            raw.Add(start);
            for (int i = 0; i < navPath.Count; i++)
            {
                int nx = navPath[i] / navH;
                int ny = navPath[i] % navH;
                int px = Math.Clamp(nx * navStep + navStep / 2, 0, width - 1);
                int py = Math.Clamp(ny * navStep + navStep / 2, 0, height - 1);
                if (i == 0 && Math.Abs(px - start.X) + Math.Abs(py - start.Y) < navStep) continue;
                if (i == navPath.Count - 1 && Math.Abs(px - end.X) + Math.Abs(py - end.Y) < navStep) continue;
                raw.Add(new GridPoint(px, py));
            }
            raw.Add(end);

            // String pulling (line-of-sight simplification across obstacle-free segments)
            var pulled = new List<GridPoint>(raw.Count);
            int cur = 0;
            pulled.Add(raw[0]);
            while (cur < raw.Count - 1)
            {
                int bestNext = cur + 1;
                int limit = Math.Min(raw.Count - 1, cur + 32);
                for (int cand = limit; cand > cur + 1; cand--)
                {
                    if (IsSegmentObstacleFree(raw[cur], raw[cand], navFlags, navW, navH, navStep))
                    {
                        bestNext = cand;
                        break;
                    }
                }
                pulled.Add(raw[bestNext]);
                cur = bestNext;
            }

            // Gentle corner filleting so turns look like organic wasteland roads instead of sharp zig-zags
            var rounded = SmoothCornersSafely(pulled, navFlags, navW, navH, navStep, width, height);

            // Rasterize pulled waypoints into 1-step 8-connected tile points (matching vanilla RoadCenterLists spacing <= sqrt(2))
            var dense = new List<GridPoint>(rounded.Count * 12);
            dense.Add(rounded[0]);
            for (int i = 1; i < rounded.Count; i++)
            {
                AppendBresenhamSegment(dense, rounded[i - 1], rounded[i]);
            }
            return dense;
        }

        private static List<GridPoint> SmoothCornersSafely(
            List<GridPoint> pts, byte[] navFlags, int navW, int navH, int navStep, int width, int height)
        {
            if (pts.Count < 3) return pts;
            var res = new List<GridPoint>(pts.Count * 3);
            res.Add(pts[0]);

            for (int i = 1; i < pts.Count - 1; i++)
            {
                GridPoint prev = pts[i - 1];
                GridPoint curr = pts[i];
                GridPoint next = pts[i + 1];

                double d1 = Math.Sqrt((curr.X - prev.X) * (double)(curr.X - prev.X) + (curr.Y - prev.Y) * (double)(curr.Y - prev.Y));
                double d2 = Math.Sqrt((next.X - curr.X) * (double)(next.X - curr.X) + (next.Y - curr.Y) * (double)(next.Y - curr.Y));

                if (d1 < 18.0 || d2 < 18.0)
                {
                    res.Add(curr);
                    continue;
                }

                double back = Math.Min(16.0, Math.Min(d1, d2) * 0.30);
                double ux1 = (prev.X - curr.X) / d1, uy1 = (prev.Y - curr.Y) / d1;
                double ux2 = (next.X - curr.X) / d2, uy2 = (next.Y - curr.Y) / d2;

                var q0 = new GridPoint(
                    Math.Clamp((int)Math.Round(curr.X + ux1 * back), 0, width - 1),
                    Math.Clamp((int)Math.Round(curr.Y + uy1 * back), 0, height - 1));
                var q2 = new GridPoint(
                    Math.Clamp((int)Math.Round(curr.X + ux2 * back), 0, width - 1),
                    Math.Clamp((int)Math.Round(curr.Y + uy2 * back), 0, height - 1));
                var qMid = new GridPoint(
                    Math.Clamp((int)Math.Round(0.25 * q0.X + 0.50 * curr.X + 0.25 * q2.X), 0, width - 1),
                    Math.Clamp((int)Math.Round(0.25 * q0.Y + 0.50 * curr.Y + 0.25 * q2.Y), 0, height - 1));

                if (IsSegmentObstacleFree(q0, qMid, navFlags, navW, navH, navStep) &&
                    IsSegmentObstacleFree(qMid, q2, navFlags, navW, navH, navStep))
                {
                    res.Add(q0);
                    res.Add(qMid);
                    res.Add(q2);
                }
                else
                {
                    res.Add(curr);
                }
            }

            res.Add(pts[pts.Count - 1]);
            return res;
        }

        private static bool IsSegmentObstacleFree(GridPoint a, GridPoint b, byte[] navFlags, int navW, int navH, int navStep)
        {
            int dx = Math.Abs(b.X - a.X);
            int dy = Math.Abs(b.Y - a.Y);
            int steps = Math.Max(1, Math.Max(dx, dy) / 3);
            for (int i = 1; i < steps; i++)
            {
                double t = (double)i / steps;
                int px = (int)Math.Round(a.X + (b.X - a.X) * t);
                int py = (int)Math.Round(a.Y + (b.Y - a.Y) * t);
                int nx = Math.Clamp(px / navStep, 0, navW - 1);
                int ny = Math.Clamp(py / navStep, 0, navH - 1);
                if ((navFlags[nx * navH + ny] & (NavFlagBlocked | NavFlagOcean | NavFlagPoiBlock)) != 0)
                    return false;
            }
            return true;
        }

        private static void AppendBresenhamSegment(List<GridPoint> dst, GridPoint a, GridPoint b)
        {
            int x0 = a.X, y0 = a.Y;
            int x1 = b.X, y1 = b.Y;
            int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
            int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;

            while (true)
            {
                if (dst.Count == 0 || dst[dst.Count - 1].X != x0 || dst[dst.Count - 1].Y != y0)
                    dst.Add(new GridPoint(x0, y0));
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy) { err += dy; x0 += sx; }
                if (e2 <= dx) { err += dx; y0 += sy; }
            }
        }

        private static void StampRoadPolyline(
            byte[] grid, byte[] addedMask, int width, int height,
            List<GridPoint> pts, byte tier,
            byte[] navFlags, byte[] navHasRoad, int navW, int navH, int navStep,
            int chunkSize, HashSet<long> touchedChunks)
        {
            int r = GetVanillaRadiusByTier(tier);
            int r2 = r * r;

            for (int i = 0; i < pts.Count; i++)
            {
                int cx = pts[i].X;
                int cy = pts[i].Y;
                int x0 = Math.Max(0, cx - r);
                int x1 = Math.Min(width - 1, cx + r);
                int y0 = Math.Max(0, cy - r);
                int y1 = Math.Min(height - 1, cy + r);

                for (int x = x0; x <= x1; x++)
                {
                    int dx = x - cx;
                    int dx2 = dx * dx;
                    int colBase = x * height;
                    int nx = Math.Min(navW - 1, x / navStep);
                    for (int y = y0; y <= y1; y++)
                    {
                        int dy = y - cy;
                        if (dx2 + dy * dy > r2) continue;

                        int idx = colBase + y;
                        if (grid[idx] >= tier) continue;

                        int ny = Math.Min(navH - 1, y / navStep);
                        byte nFlags = navFlags[nx * navH + ny];
                        // Strictly NEVER stamp any new road pixel inside POI compounds, TradingCamps, or SafetyZones
                        if ((nFlags & NavFlagPoiBlock) != 0)
                            continue;

                        // Protect water/ocean/player hard blocks except tiny endpoint bridge
                        if ((nFlags & (NavFlagBlocked | NavFlagOcean)) != 0)
                        {
                            // Allow thin center bridge only right at endpoint if joining an existing edge road
                            if (i > 2 && i < pts.Count - 3) continue;
                            if (dx2 + dy * dy > 4) continue;
                        }

                        if (grid[idx] == 0)
                        {
                            addedMask[idx] = 1;
                            touchedChunks.Add(ChunkKey(x / chunkSize, y / chunkSize));
                        }
                        grid[idx] = tier;
                        navHasRoad[nx * navH + ny] = 1;
                    }
                }
            }
        }

        // =========================================================================
        // Pixel Component & Dead-End & Chunk Gap Analyzers
        // =========================================================================
        private sealed class ComponentAnalysis
        {
            public int[] Labels;
            public int ComponentCount;
            public int MainComponentId;
            public float MainSharePct;
            public List<int> ComponentSizes = new List<int>();
        }

        private static ComponentAnalysis ComputePixelComponents(byte[] grid, int width, int height)
        {
            int total = width * height;
            var labels = new int[total];
            var queue = new int[total];
            var sizes = new List<int>(256);

            int[] dx8 = { -1, -1, -1, 0, 0, 1, 1, 1 };
            int[] dy8 = { -1, 0, 1, -1, 1, -1, 0, 1 };

            int compId = 0;
            int maxSize = 0;
            int mainId = 0;
            long totalRoadPx = 0;

            for (int x = 0; x < width; x++)
            {
                int colBase = x * height;
                for (int y = 0; y < height; y++)
                {
                    int startIdx = colBase + y;
                    if (grid[startIdx] == 0 || labels[startIdx] != 0) continue;

                    compId++;
                    int head = 0, tail = 0;
                    labels[startIdx] = compId;
                    queue[tail++] = startIdx;

                    while (head < tail)
                    {
                        int cur = queue[head++];
                        int cx = cur / height;
                        int cy = cur % height;

                        for (int d = 0; d < 8; d++)
                        {
                            int nx = cx + dx8[d];
                            int ny = cy + dy8[d];
                            if ((uint)nx >= (uint)width || (uint)ny >= (uint)height) continue;
                            int nIdx = nx * height + ny;
                            if (grid[nIdx] != 0 && labels[nIdx] == 0)
                            {
                                labels[nIdx] = compId;
                                queue[tail++] = nIdx;
                            }
                        }
                    }

                    sizes.Add(tail);
                    totalRoadPx += tail;
                    if (tail > maxSize)
                    {
                        maxSize = tail;
                        mainId = compId;
                    }
                }
            }

            return new ComponentAnalysis
            {
                Labels = labels,
                ComponentCount = compId,
                MainComponentId = mainId,
                MainSharePct = totalRoadPx > 0 ? (float)(maxSize * 100.0 / totalRoadPx) : 0f,
                ComponentSizes = sizes
            };
        }

        private static int CountDeadEnds(List<List<GridPoint>> lines, int width, int height)
        {
            var spatial = new PolylineSpatialIndex(width, height, 16);
            for (int i = 0; i < lines.Count; i++)
                spatial.AddLine(i, lines[i]);

            int dead = 0;
            for (int i = 0; i < lines.Count; i++)
            {
                var pts = lines[i];
                if (pts == null || pts.Count < 2) continue;
                GridPoint p0 = pts[0];
                GridPoint p1 = pts[pts.Count - 1];
                if (!spatial.HasOtherLineNear(i, p0.X, p0.Y, DeadEndConnectRadius)) dead++;
                if (!spatial.HasOtherLineNear(i, p1.X, p1.Y, DeadEndConnectRadius)) dead++;
            }
            return dead;
        }

        private struct ChunkStatsSummary
        {
            public int RoadChunks;
            public int GapWindows;
        }

        private static void ComputeChunkMasks(
            byte[] grid, int width, int height, int chunkSize,
            byte[] safeNav, int navW, int navH, int navStep,
            byte[] roadChunks, byte[] landChunks)
        {
            int cols = width / chunkSize;
            int rows = height / chunkSize;
            int navPerChunk = Math.Max(1, chunkSize / navStep);

            for (int cx = 0; cx < cols; cx++)
            {
                int gx0 = cx * chunkSize;
                int nx0 = Math.Min(navW - 1, gx0 / navStep);
                int nx1 = Math.Min(navW, (gx0 + chunkSize) / navStep);

                for (int cy = 0; cy < rows; cy++)
                {
                    int gy0 = cy * chunkSize;
                    bool hasRoad = false;
                    for (int lx = 0; lx < chunkSize && !hasRoad; lx++)
                    {
                        int baseIdx = (gx0 + lx) * height + gy0;
                        for (int ly = 0; ly < chunkSize; ly++)
                        {
                            if (grid[baseIdx + ly] != 0)
                            {
                                hasRoad = true;
                                break;
                            }
                        }
                    }

                    int ny0 = Math.Min(navH - 1, gy0 / navStep);
                    int ny1 = Math.Min(navH, (gy0 + chunkSize) / navStep);
                    int totalNav = 0;
                    int oceanNav = 0;
                    for (int nx = nx0; nx < nx1; nx++)
                    {
                        int col = nx * navH;
                        for (int ny = ny0; ny < ny1; ny++)
                        {
                            totalNav++;
                            if ((safeNav[col + ny] & NavFlagOcean) != 0) oceanNav++;
                        }
                    }

                    int cIdx = cx * rows + cy;
                    roadChunks[cIdx] = hasRoad ? (byte)1 : (byte)0;
                    // Land chunk if less than 55% ocean
                    landChunks[cIdx] = (totalNav > 0 && oceanNav * 100 < totalNav * 55) ? (byte)1 : (byte)0;
                }
            }
        }

        private static ChunkStatsSummary ComputeChunkStats(
            byte[] grid, int width, int height, int chunkSize,
            byte[] safeNav, int navW, int navH, int navStep, int threshold)
        {
            int cols = width / chunkSize;
            int rows = height / chunkSize;
            var roadChunks = new byte[cols * rows];
            var landChunks = new byte[cols * rows];
            ComputeChunkMasks(grid, width, height, chunkSize, safeNav, navW, navH, navStep, roadChunks, landChunks);

            int roadCount = 0;
            for (int i = 0; i < roadChunks.Length; i++)
                if (roadChunks[i] != 0) roadCount++;

            // Count distinct T x T empty land windows (greedy non-overlapping peaks or total valid windows)
            // Let's count distinct >= T x T empty windows greedily so it represents distinct vacuum zones,
            // and 0 means ZERO T x T empty land windows exist anywhere on the map!
            var tempRoad = new byte[roadChunks.Length];
            Buffer.BlockCopy(roadChunks, 0, tempRoad, 0, roadChunks.Length);
            var dummyTried = new HashSet<int>();
            int gapWindows = 0;
            while (FindLargestEmptyGapWindow(tempRoad, landChunks, cols, rows, threshold, dummyTried, out int bx, out int by, out int sw, out int sh))
            {
                gapWindows++;
                for (int x = bx; x < bx + sw; x++)
                    for (int y = by; y < by + sh; y++)
                        tempRoad[x * rows + y] = 1;
            }

            return new ChunkStatsSummary { RoadChunks = roadCount, GapWindows = gapWindows };
        }

        private static bool FindLargestEmptyGapWindow(
            byte[] roadChunks, byte[] landChunks, int cols, int rows, int minSize,
            HashSet<int> triedCenters, out int bestX, out int bestY, out int bestW, out int bestH)
        {
            bestX = 0; bestY = 0; bestW = 0; bestH = 0;
            if (cols < minSize || rows < minSize) return false;

            // Prefix sum of road-or-non-land (bad cells for empty wilderness gap)
            // Note: we treat ocean chunks as blocking empty wilderness window; interior small lakes pass through landChunks==1
            int w1 = cols + 1, h1 = rows + 1;
            var badPref = new int[w1 * h1];
            for (int x = 1; x <= cols; x++)
            {
                int rowSum = 0;
                for (int y = 1; y <= rows; y++)
                {
                    int idx = (x - 1) * rows + (y - 1);
                    int isBad = (roadChunks[idx] != 0 || landChunks[idx] == 0) ? 1 : 0;
                    rowSum += isBad;
                    badPref[x * h1 + y] = badPref[(x - 1) * h1 + y] + rowSum;
                }
            }

            // Use DP maximal square of all-zero in bad matrix, then expand rectangle if needed
            int bestScore = 0;
            var sq = new int[w1 * h1];
            for (int x = cols - 1; x >= 0; x--)
            {
                for (int y = rows - 1; y >= 0; y--)
                {
                    int idx = x * rows + y;
                    if (roadChunks[idx] != 0 || landChunks[idx] == 0) continue;

                    int s = 1 + Math.Min(
                        sq[(x + 1) * h1 + y],
                        Math.Min(sq[x * h1 + (y + 1)], sq[(x + 1) * h1 + (y + 1)]));
                    sq[x * h1 + y] = s;
                    if (s >= minSize)
                    {
                        // Expand horizontally / vertically while zero
                        int rw = s, rh = s;
                        while (x + rw < cols && RectSum(badPref, h1, x, y, x + rw + 1, y + rh) == 0) rw++;
                        while (y + rh < rows && RectSum(badPref, h1, x, y, x + rw, y + rh + 1) == 0) rh++;

                        int midCx = x + rw / 2;
                        int midCy = y + rh / 2;
                        if (triedCenters.Contains(midCx * rows + midCy)) continue;

                        int score = rw * rh;
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestX = x; bestY = y;
                            bestW = rw; bestH = rh;
                        }
                    }
                }
            }
            return bestScore > 0;
        }

        private static int RectSum(int[] pref, int h1, int x0, int y0, int x1, int y1)
        {
            return pref[x1 * h1 + y1] - pref[x0 * h1 + y1] - pref[x1 * h1 + y0] + pref[x0 * h1 + y0];
        }

        // =========================================================================
        // Spatial & Geometry Helpers
        // =========================================================================
        private static GridPoint? FindSafeLandTileInBox(
            int x0, int y0, int x1, int y1, int prefX, int prefY,
            byte[] navFlags, int navW, int navH, int navStep, int width, int height)
        {
            int pNx = Math.Clamp(prefX / navStep, 0, navW - 1);
            int pNy = Math.Clamp(prefY / navStep, 0, navH - 1);
            int minNx = Math.Max(1, x0 / navStep);
            int maxNx = Math.Min(navW - 2, x1 / navStep);
            int minNy = Math.Max(1, y0 / navStep);
            int maxNy = Math.Min(navH - 2, y1 / navStep);

            int bestNx = -1, bestNy = -1;
            int bestD2 = int.MaxValue;
            for (int nx = minNx; nx <= maxNx; nx++)
            {
                int col = nx * navH;
                for (int ny = minNy; ny <= maxNy; ny++)
                {
                    if ((navFlags[col + ny] & (NavFlagBlocked | NavFlagOcean)) != 0) continue;
                    int d2 = (nx - pNx) * (nx - pNx) + (ny - pNy) * (ny - pNy);
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        bestNx = nx;
                        bestNy = ny;
                    }
                }
            }
            if (bestNx < 0) return null;
            return new GridPoint(
                Math.Clamp(bestNx * navStep + navStep / 2, 0, width - 1),
                Math.Clamp(bestNy * navStep + navStep / 2, 0, height - 1));
        }

        private static GridPoint? FindNearestFreePixel(
            int x, int y, int maxRadiusTiles,
            byte[] navFlags, int navW, int navH, int navStep, int width, int height)
        {
            int cNx = Math.Clamp(x / navStep, 0, navW - 1);
            int cNy = Math.Clamp(y / navStep, 0, navH - 1);
            if ((navFlags[cNx * navH + cNy] & (NavFlagBlocked | NavFlagOcean)) == 0)
                return new GridPoint(x, y);

            int rNav = Math.Max(1, (maxRadiusTiles + navStep - 1) / navStep);
            int bestNx = -1, bestNy = -1, bestD2 = int.MaxValue;
            for (int dx = -rNav; dx <= rNav; dx++)
            {
                int nx = cNx + dx;
                if ((uint)nx >= (uint)navW) continue;
                int col = nx * navH;
                for (int dy = -rNav; dy <= rNav; dy++)
                {
                    int ny = cNy + dy;
                    if ((uint)ny >= (uint)navH) continue;
                    if ((navFlags[col + ny] & (NavFlagBlocked | NavFlagOcean)) != 0) continue;
                    int d2 = dx * dx + dy * dy;
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        bestNx = nx;
                        bestNy = ny;
                    }
                }
            }
            if (bestNx < 0) return null;
            return new GridPoint(
                Math.Clamp(bestNx * navStep + navStep / 2, 0, width - 1),
                Math.Clamp(bestNy * navStep + navStep / 2, 0, height - 1));
        }

        private static GridPoint? FindNearestRoadInHalfPlane(
            PolylineSpatialIndex spatial, List<List<GridPoint>> lines,
            GridPoint origin, int dirX, int dirY, int maxDist)
        {
            // Sample lines directly (only a few hundred lines total; step by 8 points for instant scan)
            GridPoint best = default;
            long bestD2 = (long)maxDist * maxDist;
            bool found = false;

            for (int li = 0; li < lines.Count; li++)
            {
                var pts = lines[li];
                if (pts == null || pts.Count == 0) continue;
                int step = Math.Max(1, pts.Count / 40);
                for (int j = 0; j < pts.Count; j += step)
                {
                    var p = pts[j];
                    int vx = p.X - origin.X;
                    int vy = p.Y - origin.Y;
                    if (dirX != 0 && vx * dirX <= 96) continue;
                    if (dirY != 0 && vy * dirY <= 96) continue;
                    long d2 = (long)vx * vx + (long)vy * vy;
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        best = p;
                        found = true;
                    }
                }
            }
            return found ? best : (GridPoint?)null;
        }

        private static GridPoint? FindOppositeRoadPoint(
            PolylineSpatialIndex spatial, List<List<GridPoint>> lines,
            GridPoint center, GridPoint? first, int maxDist)
        {
            if (!first.HasValue)
                return spatial.FindNearestPoint(center.X, center.Y, maxDist, -1);

            double ax = first.Value.X - center.X;
            double ay = first.Value.Y - center.Y;
            double alen = Math.Sqrt(ax * ax + ay * ay);
            if (alen < 1.0) return null;
            ax /= alen; ay /= alen;

            GridPoint best = default;
            long bestD2 = (long)maxDist * maxDist;
            bool found = false;
            for (int li = 0; li < lines.Count; li++)
            {
                var pts = lines[li];
                if (pts == null || pts.Count == 0) continue;
                int step = Math.Max(1, pts.Count / 40);
                for (int j = 0; j < pts.Count; j += step)
                {
                    var p = pts[j];
                    double vx = p.X - center.X;
                    double vy = p.Y - center.Y;
                    double len = Math.Sqrt(vx * vx + vy * vy);
                    if (len < 120.0) continue;
                    double dot = (vx * ax + vy * ay) / len;
                    if (dot > -0.25) continue; // require opposite-ish direction (>= ~105 deg)
                    long d2 = (long)(vx * vx + vy * vy);
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        best = p;
                        found = true;
                    }
                }
            }
            return found ? best : (GridPoint?)null;
        }

        private static bool IsPoiGateOrInteriorTerminal(int x, int y, byte[] navFlags, int navW, int navH, int navStep)
        {
            int nx0 = Math.Clamp(x / navStep, 0, navW - 1);
            int ny0 = Math.Clamp(y / navStep, 0, navH - 1);
            int blocked = 0;
            int total = 0;
            for (int dx = -2; dx <= 2; dx++)
            {
                int nx = nx0 + dx;
                if ((uint)nx >= (uint)navW) continue;
                for (int dy = -2; dy <= 2; dy++)
                {
                    int ny = ny0 + dy;
                    if ((uint)ny >= (uint)navH) continue;
                    byte f = navFlags[nx * navH + ny];
                    // If endpoint sits inside or right next to a POI compound/TradingCamp block, it is a valid gate approach and must not be stitched through the compound
                    if (Math.Abs(dx) <= 1 && Math.Abs(dy) <= 1 && (f & NavFlagPoiBlock) != 0)
                        return true;
                    total++;
                    if ((f & NavFlagBlocked) != 0) blocked++;
                }
            }
            // Fallback: if >= 68% of 5x5 nav cells around endpoint are hard-blocked buildings, don't force cut through
            return total > 0 && blocked * 100 >= total * 68;
        }

        private static GridPoint? FindNearestLinePointInSamePixelGroup(
            PolylineSpatialIndex spatial, List<List<GridPoint>> lines, GridPoint pt, int radius, out int lineIdx)
        {
            lineIdx = -1;
            return spatial.FindNearestPoint(pt.X, pt.Y, radius, -1);
        }

        private static GridPoint SnapToNearestRoadPixel(
            byte[] grid, int width, int height, int cx, int cy,
            int requiredLabel, int[] compLabels, int radius,
            byte[] requiredMainNav = null, int navH = 0, int navStep = 8)
        {
            int x0 = Math.Max(0, cx - radius);
            int x1 = Math.Min(width - 1, cx + radius);
            int y0 = Math.Max(0, cy - radius);
            int y1 = Math.Min(height - 1, cy + radius);

            int bestX = -1, bestY = -1, bestD2 = int.MaxValue;
            for (int x = x0; x <= x1; x++)
            {
                int col = x * height;
                int nx = x / navStep;
                for (int y = y0; y <= y1; y++)
                {
                    int idx = col + y;
                    if (grid[idx] == 0) continue;
                    if (requiredLabel > 0 && compLabels != null && compLabels[idx] != requiredLabel) continue;
                    if (requiredMainNav != null)
                    {
                        int ny = y / navStep;
                        int nIdx = nx * navH + ny;
                        if (nIdx >= 0 && nIdx < requiredMainNav.Length && requiredMainNav[nIdx] == 0) continue;
                    }
                    int d2 = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        bestX = x;
                        bestY = y;
                    }
                }
            }
            return bestX >= 0 ? new GridPoint(bestX, bestY) : new GridPoint(-1, -1);
        }

        private static long EstimateNearestNavDistSq(GridPoint pt, int navStep, int navW, int navH, NavBucketIndex bucket)
        {
            int nx = Math.Clamp(pt.X / navStep, 0, navW - 1);
            int ny = Math.Clamp(pt.Y / navStep, 0, navH - 1);
            bucket.FindNearest(nx, ny, out long dSq);
            return dSq;
        }

        // =========================================================================
        // Spatial Indexes & Fast Reusable Binary-Heap A*
        // =========================================================================
        private sealed class NavBucketIndex
        {
            private readonly int _navW;
            private readonly int _navH;
            private readonly int _shift = 3; // 8x8 nav cells per bucket
            private readonly int _bW;
            private readonly int _bH;
            private readonly List<int>[] _buckets;

            public NavBucketIndex(int navW, int navH, int bucketStep)
            {
                _navW = navW;
                _navH = navH;
                _bW = (navW + (1 << _shift) - 1) >> _shift;
                _bH = (navH + (1 << _shift) - 1) >> _shift;
                _buckets = new List<int>[_bW * _bH];
            }

            public void Add(int navIdx)
            {
                int nx = navIdx / _navH;
                int ny = navIdx % _navH;
                int bx = nx >> _shift;
                int by = ny >> _shift;
                int bi = bx * _bH + by;
                var list = _buckets[bi];
                if (list == null)
                {
                    list = new List<int>(8);
                    _buckets[bi] = list;
                }
                list.Add(navIdx);
            }

            public int FindNearest(int qx, int qy, out long bestDistSq)
            {
                bestDistSq = long.MaxValue;
                int bestIdx = -1;
                int qbx = qx >> _shift;
                int qby = qy >> _shift;
                int maxRing = Math.Max(_bW, _bH);

                for (int ring = 0; ring <= maxRing; ring++)
                {
                    int xMin = Math.Max(0, qbx - ring);
                    int xMax = Math.Min(_bW - 1, qbx + ring);
                    int yMin = Math.Max(0, qby - ring);
                    int yMax = Math.Min(_bH - 1, qby + ring);

                    for (int bx = xMin; bx <= xMax; bx++)
                    {
                        for (int by = yMin; by <= yMax; by++)
                        {
                            if (ring > 0 && bx > qbx - ring && bx < qbx + ring && by > qby - ring && by < qby + ring)
                                continue;

                            var list = _buckets[bx * _bH + by];
                            if (list == null) continue;
                            for (int i = 0; i < list.Count; i++)
                            {
                                int nIdx = list[i];
                                int nx = nIdx / _navH;
                                int ny = nIdx % _navH;
                                long dx = nx - qx;
                                long dy = ny - qy;
                                long d2 = dx * dx + dy * dy;
                                if (d2 < bestDistSq)
                                {
                                    bestDistSq = d2;
                                    bestIdx = nIdx;
                                }
                            }
                        }
                    }

                    // Once found in ring, check 1 more ring in case corner is closer, then stop
                    if (bestIdx >= 0)
                    {
                        long ringMinPx = Math.Max(0, (ring - 1) << _shift);
                        if (ringMinPx * ringMinPx > bestDistSq) break;
                    }
                }
                return bestIdx;
            }
        }

        private sealed class PolylineSpatialIndex
        {
            private readonly int _bW;
            private readonly int _bH;
            private readonly int _shift = 4; // 16x16 tiles
            private readonly List<Entry>[] _buckets;

            private struct Entry
            {
                public int LineIdx;
                public int X;
                public int Y;
            }

            public PolylineSpatialIndex(int width, int height, int cellSize)
            {
                _bW = (width + (1 << _shift) - 1) >> _shift;
                _bH = (height + (1 << _shift) - 1) >> _shift;
                _buckets = new List<Entry>[_bW * _bH];
            }

            public void AddLine(int lineIdx, List<GridPoint> pts)
            {
                if (pts == null || pts.Count == 0) return;
                for (int i = 0; i < pts.Count; i++)
                {
                    int x = pts[i].X;
                    int y = pts[i].Y;
                    int bx = Math.Clamp(x >> _shift, 0, _bW - 1);
                    int by = Math.Clamp(y >> _shift, 0, _bH - 1);
                    int bi = bx * _bH + by;
                    var list = _buckets[bi];
                    if (list == null)
                    {
                        list = new List<Entry>(16);
                        _buckets[bi] = list;
                    }
                    list.Add(new Entry { LineIdx = lineIdx, X = x, Y = y });
                }
            }

            public bool HasOtherLineNear(int selfLineIdx, int x, int y, int radius)
            {
                long r2 = (long)radius * radius;
                int br = Math.Max(1, (radius + (1 << _shift) - 1) >> _shift);
                int qbx = Math.Clamp(x >> _shift, 0, _bW - 1);
                int qby = Math.Clamp(y >> _shift, 0, _bH - 1);

                int x0 = Math.Max(0, qbx - br);
                int x1 = Math.Min(_bW - 1, qbx + br);
                int y0 = Math.Max(0, qby - br);
                int y1 = Math.Min(_bH - 1, qby + br);

                for (int bx = x0; bx <= x1; bx++)
                {
                    for (int by = y0; by <= y1; by++)
                    {
                        var list = _buckets[bx * _bH + by];
                        if (list == null) continue;
                        for (int i = 0; i < list.Count; i++)
                        {
                            var e = list[i];
                            if (e.LineIdx == selfLineIdx) continue;
                            long dx = e.X - x;
                            long dy = e.Y - y;
                            if (dx * dx + dy * dy <= r2) return true;
                        }
                    }
                }
                return false;
            }

            public GridPoint? FindNearestOtherLinePoint(int excludeLineIdx, int x, int y, int maxRadius, out long bestDistSq)
            {
                return FindNearestPointCore(x, y, maxRadius, excludeLineIdx, out bestDistSq);
            }

            public GridPoint? FindNearestPoint(int x, int y, int maxRadius, int excludeLineIdx)
            {
                return FindNearestPointCore(x, y, maxRadius, excludeLineIdx, out _);
            }

            private GridPoint? FindNearestPointCore(int x, int y, int maxRadius, int excludeLineIdx, out long bestDistSq)
            {
                bestDistSq = (long)maxRadius * maxRadius;
                GridPoint best = default;
                bool found = false;

                int maxBucketR = Math.Min(Math.Max(_bW, _bH), (maxRadius + (1 << _shift) - 1) >> _shift);
                int qbx = Math.Clamp(x >> _shift, 0, _bW - 1);
                int qby = Math.Clamp(y >> _shift, 0, _bH - 1);

                for (int ring = 0; ring <= maxBucketR; ring++)
                {
                    int x0 = Math.Max(0, qbx - ring);
                    int x1 = Math.Min(_bW - 1, qbx + ring);
                    int y0 = Math.Max(0, qby - ring);
                    int y1 = Math.Min(_bH - 1, qby + ring);

                    for (int bx = x0; bx <= x1; bx++)
                    {
                        for (int by = y0; by <= y1; by++)
                        {
                            if (ring > 0 && bx > qbx - ring && bx < qbx + ring && by > qby - ring && by < qby + ring)
                                continue;

                            var list = _buckets[bx * _bH + by];
                            if (list == null) continue;
                            for (int i = 0; i < list.Count; i++)
                            {
                                var e = list[i];
                                if (e.LineIdx == excludeLineIdx) continue;
                                long dx = e.X - x;
                                long dy = e.Y - y;
                                long d2 = dx * dx + dy * dy;
                                if (d2 <= bestDistSq)
                                {
                                    bestDistSq = d2;
                                    best = new GridPoint(e.X, e.Y);
                                    found = true;
                                }
                            }
                        }
                    }

                    if (found)
                    {
                        long ringMinTiles = Math.Max(0, (ring - 1) << _shift);
                        if (ringMinTiles * ringMinTiles > bestDistSq) break;
                    }
                }
                return found ? best : (GridPoint?)null;
            }
        }

        private sealed class FastAStarContext
        {
            private readonly int _w;
            private readonly int _h;
            private readonly int[] _visitStamp;
            private readonly int[] _closedStamp;
            private readonly int[] _gScore;
            private readonly int[] _parent;
            private int _stamp = 1;

            private int[] _heapNode;
            private int[] _heapF;
            private int _heapCount;

            private static readonly int[] Dx = { 1, -1, 0, 0, 1, 1, -1, -1 };
            private static readonly int[] Dy = { 0, 0, 1, -1, 1, -1, 1, -1 };
            private static readonly int[] StepCost = { 10, 10, 10, 10, 14, 14, 14, 14 };

            public FastAStarContext(int navW, int navH, int navStep)
            {
                _w = navW;
                _h = navH;
                int n = navW * navH;
                _visitStamp = new int[n];
                _closedStamp = new int[n];
                _gScore = new int[n];
                _parent = new int[n];
                _heapNode = new int[4096];
                _heapF = new int[4096];
            }

            public List<int> FindPath(
                int sx, int sy, int ex, int ey,
                byte[] navFlags, byte[] navHasRoad,
                byte[] targetAcceptMask,
                bool allowSoftAvoid,
                int maxNodes)
            {
                if ((uint)sx >= (uint)_w || (uint)sy >= (uint)_h || (uint)ex >= (uint)_w || (uint)ey >= (uint)_h)
                    return null;

                _stamp++;
                if (_stamp >= int.MaxValue - 4)
                {
                    Array.Clear(_visitStamp, 0, _visitStamp.Length);
                    Array.Clear(_closedStamp, 0, _closedStamp.Length);
                    _stamp = 1;
                }

                int startIdx = sx * _h + sy;
                int endIdx = ex * _h + ey;
                if (startIdx == endIdx) return new List<int> { startIdx };

                _heapCount = 0;
                _visitStamp[startIdx] = _stamp;
                _gScore[startIdx] = 0;
                _parent[startIdx] = -1;
                HeapPush(startIdx, Heuristic(sx, sy, ex, ey));

                int expanded = 0;
                int hitIdx = -1;

                while (_heapCount > 0 && expanded < maxNodes)
                {
                    int cur = HeapPop(out _);
                    if (_closedStamp[cur] == _stamp) continue;
                    _closedStamp[cur] = _stamp;

                    if (cur == endIdx || (targetAcceptMask != null && cur != startIdx && targetAcceptMask[cur] != 0))
                    {
                        hitIdx = cur;
                        break;
                    }

                    expanded++;
                    int cx = cur / _h;
                    int cy = cur % _h;
                    int curG = _gScore[cur];

                    for (int d = 0; d < 8; d++)
                    {
                        int nx = cx + Dx[d];
                        int ny = cy + Dy[d];
                        if ((uint)nx >= (uint)_w || (uint)ny >= (uint)_h) continue;

                        int nIdx = nx * _h + ny;
                        if (_closedStamp[nIdx] == _stamp) continue;

                        byte flags = navFlags[nIdx];
                        bool isGoal = (nIdx == endIdx) || (targetAcceptMask != null && targetAcceptMask[nIdx] != 0);

                        // Ocean is strictly impassable unless goal itself happens to touch shore edge
                        if ((flags & NavFlagOcean) != 0 && !isGoal) continue;

                        // POI compound / TradingCamp / SafetyZone interior is strictly impassable (even if vanilla pavement exists)
                        bool isPoiBlocked = (flags & NavFlagPoiBlock) != 0;
                        if (isPoiBlocked && !isGoal)
                        {
                            // Allow only 1-step escape if the start anchor itself was sitting inside a POI margin
                            if (cur != startIdx || (navFlags[cur] & NavFlagPoiBlock) == 0) continue;
                        }

                        // Hard block is impassable unless there is already a vanilla road cell or it is exact goal cell
                        if ((flags & NavFlagBlocked) != 0 && navHasRoad[nIdx] == 0 && !isGoal)
                        {
                            // Allow escaping immediate start block (1 step) if anchor sits slightly inside margin
                            if (cur != startIdx) continue;
                        }

                        // Prevent diagonal corner cutting across hard blocks/ocean/POI compounds
                        if (d >= 4)
                        {
                            int ax = cx + Dx[d];
                            int ay = cy;
                            int bx = cx;
                            int by = cy + Dy[d];
                            byte fa = navFlags[ax * _h + ay];
                            byte fb = navFlags[bx * _h + by];
                            if ((fa & NavFlagPoiBlock) != 0 || (fb & NavFlagPoiBlock) != 0 ||
                                ((fa & (NavFlagBlocked | NavFlagOcean)) != 0 && navHasRoad[ax * _h + ay] == 0) ||
                                ((fb & (NavFlagBlocked | NavFlagOcean)) != 0 && navHasRoad[bx * _h + by] == 0))
                                continue;
                        }

                        int moveCost = StepCost[d];
                        if (navHasRoad[nIdx] != 0)
                            moveCost = d < 4 ? 3 : 4; // Strongly prefer merging into & following existing roads
                        else if ((flags & NavFlagSoftAvoid) != 0)
                            moveCost = allowSoftAvoid ? moveCost * 4 : moveCost * 10;

                        int newG = curG + moveCost;
                        if (_visitStamp[nIdx] != _stamp || newG < _gScore[nIdx])
                        {
                            _visitStamp[nIdx] = _stamp;
                            _gScore[nIdx] = newG;
                            _parent[nIdx] = cur;
                            int f = newG + Heuristic(nx, ny, ex, ey);
                            HeapPush(nIdx, f);
                        }
                    }
                }

                if (hitIdx < 0) return null;

                var rev = new List<int>(128);
                int trace = hitIdx;
                while (trace >= 0)
                {
                    rev.Add(trace);
                    if (trace == startIdx) break;
                    trace = _parent[trace];
                }
                rev.Reverse();
                return rev;
            }

            private static int Heuristic(int x0, int y0, int x1, int y1)
            {
                int dx = Math.Abs(x1 - x0);
                int dy = Math.Abs(y1 - y0);
                int min = dx < dy ? dx : dy;
                int max = dx > dy ? dx : dy;
                // Slightly weighted octile heuristic (1.15x) for fast guided routing
                return (11 * (max - min) + 16 * min);
            }

            private void HeapPush(int node, int f)
            {
                if (_heapCount >= _heapNode.Length)
                {
                    int newLen = _heapNode.Length * 2;
                    Array.Resize(ref _heapNode, newLen);
                    Array.Resize(ref _heapF, newLen);
                }
                int i = _heapCount++;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_heapF[p] <= f) break;
                    _heapNode[i] = _heapNode[p];
                    _heapF[i] = _heapF[p];
                    i = p;
                }
                _heapNode[i] = node;
                _heapF[i] = f;
            }

            private int HeapPop(out int fVal)
            {
                int ret = _heapNode[0];
                fVal = _heapF[0];
                int lastIdx = --_heapCount;
                if (lastIdx > 0)
                {
                    int node = _heapNode[lastIdx];
                    int f = _heapF[lastIdx];
                    int i = 0;
                    int half = lastIdx >> 1;
                    while (i < half)
                    {
                        int left = (i << 1) + 1;
                        int right = left + 1;
                        int best = (right < lastIdx && _heapF[right] < _heapF[left]) ? right : left;
                        if (_heapF[best] >= f) break;
                        _heapNode[i] = _heapNode[best];
                        _heapF[i] = _heapF[best];
                        i = best;
                    }
                    _heapNode[i] = node;
                    _heapF[i] = f;
                }
                return ret;
            }
        }
    }
}
