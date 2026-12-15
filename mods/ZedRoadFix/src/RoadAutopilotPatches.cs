using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ZedRoadFix
{
    public enum RoadNavPreference
    {
        Vanilla = 0,
        PreferRoads = 1,
        StrictRoads = 2
    }

    public enum AutopilotDrivingStyle
    {
        Vanilla = 0,
        Cruising = 1,
        Express = 2
    }

    internal static class RoadAutopilotPatches
    {
        private struct RecoveryGraceState
        {
            public int UsedGrace;
            public float LastRecoveryTime;
        }

        private static int _tuningVersion = 1;
        private static readonly Dictionary<IntPtr, int> _appliedVersionByAp = new Dictionary<IntPtr, int>();
        private static readonly Dictionary<IntPtr, int> _loggedTuningVerByAp = new Dictionary<IntPtr, int>();
        private static readonly Dictionary<IntPtr, float> _cachedWheelBaseByVehicle = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<IntPtr, float> _cachedVehicleLenByVehicle = new Dictionary<IntPtr, float>();
        private static readonly Dictionary<IntPtr, RecoveryGraceState> _recoveryGraceByAp = new Dictionary<IntPtr, RecoveryGraceState>();
        private static int _totalGraceSavedCount;

        private static readonly object _gridPatchLock = new object();
        private static IntPtr _lastGridPtr;
        private static int _lastAppliedStamps;
        private static RoadNavPreference _lastPatchedPref = RoadNavPreference.Vanilla;
        private static readonly HashSet<long> _tradingCampChunks = new HashSet<long>();
        private static bool _tradingCampChunksLoaded;

        internal static void ResetForNewMapLoad()
        {
            _appliedVersionByAp.Clear();
            _loggedTuningVerByAp.Clear();
            _cachedWheelBaseByVehicle.Clear();
            _cachedVehicleLenByVehicle.Clear();
            _recoveryGraceByAp.Clear();
            _totalGraceSavedCount = 0;
            _tradingCampChunks.Clear();
            _tradingCampChunksLoaded = false;
            lock (_gridPatchLock)
            {
                _lastGridPtr = IntPtr.Zero;
                _lastAppliedStamps = 0;
            }
        }

        private static void EnsureTradingCampChunksLoaded()
        {
            if (_tradingCampChunksLoaded) return;
            try
            {
                var mc = MapController.instance;
                var scdList = mc?.mapData?.simpleChunkDataList;
                if (scdList == null) return;

                _tradingCampChunks.Clear();
                for (int i = 0; i < scdList.Count; i++)
                {
                    var scd = scdList[i];
                    if (scd != null && scd.chunkType == ChunkType.TradingCamp)
                    {
                        _tradingCampChunks.Add(RoadStitchAndWilderness.ChunkKey(scd.coordinateX, scd.coordinateY));
                    }
                }
                _tradingCampChunksLoaded = true;
            }
            catch { }
        }

        internal static void InvalidateRouteGridSafe()
        {
            lock (_gridPatchLock)
            {
                _lastGridPtr = IntPtr.Zero;
                _lastAppliedStamps = 0;
            }
            try
            {
                AutopilotRoutePlanner.InvalidateBaseGrid();
            }
            catch { }
        }

        public static void NotifyAutopilotTuningChanged()
        {
            _tuningVersion++;
            try
            {
                var ap = VehicleAutopilot.LocalDriven;
                if (ap != null)
                {
                    ApplyAutopilotTuning(ap, true);
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("刷新自动驾驶调校参数时出现异常: " + ex.Message);
            }
        }

        public static void RefreshNavigationNow()
        {
            lock (_gridPatchLock)
            {
                _lastGridPtr = IntPtr.Zero;
                _lastAppliedStamps = 0;
            }

            try
            {
                AutopilotRoutePlanner.InvalidateBaseGrid();
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("清空导航寻路网格缓存时出现异常: " + ex.Message);
            }

            try
            {
                var ap = VehicleAutopilot.LocalDriven;
                if (ap != null)
                {
                    ApplyAutopilotTuning(ap, true);
                    var dest = ap.Destination;
                    if (dest != null && dest.HasValue)
                    {
                        ap.StartPlan();
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("重算当前车辆自动驾驶路线时出现异常: " + ex.Message);
            }

            try
            {
                if (PlayerWaypoint.Has)
                {
                    PlayerWaypoint.ResetWalk();
                    PlayerWaypoint.needReplan = true;
                    PlayerWaypoint.nextPlanTime = 0f;
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("重算大地图/徒步标点预览线时出现异常: " + ex.Message);
            }
        }

        public static string GetLiveAutopilotStatusText()
        {
            try
            {
                var ap = VehicleAutopilot.LocalDriven;
                if (ap == null)
                {
                    return $"当前驾驶: 未在驾驶位（上车设标点自动套用以上调校 | 本次防卡护航 {_totalGraceSavedCount}次）";
                }

                string stateName = MapAutopilotStateName(ap.CurrentState);
                return $"当前驾驶: {stateName} | 高速 {ap.cruiseHighway:F1} | 横加 {ap.lateralAccel:F1} | 轴距 {ap.wheelBase:F2}m | 护航 {_totalGraceSavedCount}次";
            }
            catch
            {
                return "当前驾驶状态: 等待读取中...";
            }
        }

        private static string MapAutopilotStateName(VehicleAutopilot.State st)
        {
            switch (st)
            {
                case VehicleAutopilot.State.Off: return "未开启";
                case VehicleAutopilot.State.Standby: return "待命";
                case VehicleAutopilot.State.Planning: return "算路中";
                case VehicleAutopilot.State.Driving: return "自动驾驶中";
                case VehicleAutopilot.State.Manual: return "手动接管中";
                case VehicleAutopilot.State.Recovering: return "脱困倒车中";
                case VehicleAutopilot.State.Arrived: return "已到达目的地";
                case VehicleAutopilot.State.Failed: return "路线受阻中断";
                default: return st.ToString();
            }
        }

        private static void TryLogLocalTuning(VehicleAutopilot ap, AutopilotDrivingStyle style)
        {
            try
            {
                if (ap == null) return;
                IntPtr apPtr = ap.Pointer;
                var localAp = VehicleAutopilot.LocalDriven;
                if (localAp == null || localAp.Pointer != apPtr) return;

                if (_loggedTuningVerByAp.Count > 256)
                {
                    _loggedTuningVerByAp.Clear();
                }

                if (!_loggedTuningVerByAp.TryGetValue(apPtr, out int loggedVer) || loggedVer != _tuningVersion)
                {
                    _loggedTuningVerByAp[apPtr] = _tuningVersion;
                    string lenText = "未知";
                    if (ap.vehicle != null && _cachedVehicleLenByVehicle.TryGetValue(ap.vehicle.Pointer, out float vLen) && vLen > 0.1f)
                    {
                        lenText = $"{vLen:F2}m";
                    }
                    ZedRoadFixPlugin.LogInfo(
                        $"自动驾驶调校已生效: 档位={style}(高速{ap.cruiseHighway:F1}/土路{ap.cruiseDirt:F1}/横加{ap.lateralAccel:F1}/回接{ap.manualResumeDelay:F2}s), 车长={lenText} -> 轴距={ap.wheelBase:F2}m");
                }
            }
            catch { }
        }

        private static void ApplyAutopilotTuning(VehicleAutopilot ap, bool force)
        {
            if (ap == null) return;

            var style = ZedRoadFixPlugin.EnableRoadFix != null && ZedRoadFixPlugin.EnableRoadFix.Value
                ? ZedRoadFixPlugin.AutopilotDriveStyle.Value
                : AutopilotDrivingStyle.Vanilla;

            IntPtr apPtr = ap.Pointer;
            if (!force && _appliedVersionByAp.TryGetValue(apPtr, out int ver) && ver == _tuningVersion)
            {
                TryLogLocalTuning(ap, style);
                return;
            }

            if (_appliedVersionByAp.Count > 256)
            {
                _appliedVersionByAp.Clear();
            }

            switch (style)
            {
                case AutopilotDrivingStyle.Cruising:
                    ap.cruiseHighway = 16.5f;
                    ap.cruiseSecondary = 15.0f;
                    ap.cruiseDirt = 11.5f;
                    ap.cruiseField = 7.5f;
                    ap.lateralAccel = 4.4f;
                    ap.rammingSpeed = 8.5f;
                    ap.unreadyChunkSpeed = 5.5f;
                    ap.manualResumeDelay = 0.70f;
                    break;
                case AutopilotDrivingStyle.Express:
                    ap.cruiseHighway = 22.0f;
                    ap.cruiseSecondary = 19.0f;
                    ap.cruiseDirt = 14.0f;
                    ap.cruiseField = 8.5f;
                    ap.lateralAccel = 5.4f;
                    ap.rammingSpeed = 10.5f;
                    ap.unreadyChunkSpeed = 6.0f;
                    ap.manualResumeDelay = 0.55f;
                    break;
                default:
                    ap.cruiseHighway = 11.0f;
                    ap.cruiseSecondary = 10.5f;
                    ap.cruiseDirt = 8.0f;
                    ap.cruiseField = 6.0f;
                    ap.lateralAccel = 3.0f;
                    ap.rammingSpeed = 5.0f;
                    ap.unreadyChunkSpeed = 5.0f;
                    ap.manualResumeDelay = 1.5f;
                    break;
            }

            bool smartWheel = ZedRoadFixPlugin.EnableRoadFix != null &&
                              ZedRoadFixPlugin.EnableRoadFix.Value &&
                              ZedRoadFixPlugin.EnableAutopilotSmartWheelbase != null &&
                              ZedRoadFixPlugin.EnableAutopilotSmartWheelbase.Value;

            if (smartWheel && ap.vehicle != null)
            {
                ap.wheelBase = ResolveSmartWheelBase(ap.vehicle);
            }
            else
            {
                ap.wheelBase = 2.8f;
            }

            _appliedVersionByAp[apPtr] = _tuningVersion;
            TryLogLocalTuning(ap, style);
        }

        private static float ResolveSmartWheelBase(BasicVehicle vehicle)
        {
            IntPtr vPtr = vehicle.Pointer;
            if (_cachedWheelBaseByVehicle.TryGetValue(vPtr, out float cached))
            {
                return cached;
            }

            if (_cachedWheelBaseByVehicle.Count > 256)
            {
                _cachedWheelBaseByVehicle.Clear();
                _cachedVehicleLenByVehicle.Clear();
            }

            float len = 0f;
            try
            {
                Vector2 vs = vehicle.vehicleSize;
                len = Mathf.Max(Mathf.Abs(vs.x), Mathf.Abs(vs.y));

                var col = vehicle.vehicleCollider2D;
                if (len < 1.5f && col != null)
                {
                    Vector2 cs = col.size;
                    len = Mathf.Max(Mathf.Abs(cs.x), Mathf.Abs(cs.y));
                }

                if (len < 1.5f && col != null)
                {
                    Vector3 bs = col.bounds.size;
                    len = Mathf.Max(Mathf.Abs(bs.x), Mathf.Abs(bs.y));
                }
            }
            catch
            {
                len = 0f;
            }

            float wb = len >= 1.5f ? Mathf.Clamp(len * 0.62f, 2.2f, 4.8f) : 2.8f;
            _cachedVehicleLenByVehicle[vPtr] = len;
            _cachedWheelBaseByVehicle[vPtr] = wb;
            return wb;
        }

        private static float TuneSingleCell(float origCost, byte tier, byte street, RoadNavPreference pref)
        {
            if (float.IsInfinity(origCost) || float.IsNaN(origCost))
                return origCost;

            if (tier > 0)
            {
                float baseCost;
                float cap;
                if (tier >= 3)
                {
                    baseCost = 1.0f;
                    cap = pref == RoadNavPreference.StrictRoads ? 1.55f : 1.90f;
                }
                else if (tier == 2)
                {
                    baseCost = 1.15f;
                    cap = pref == RoadNavPreference.StrictRoads ? 1.75f : 2.15f;
                }
                else
                {
                    baseCost = 1.45f;
                    cap = pref == RoadNavPreference.StrictRoads ? 2.05f : 2.50f;
                }

                if (origCost <= baseCost) return origCost;
                float damped = baseCost + (origCost - baseCost) * 0.25f;
                return Math.Min(cap, damped);
            }

            if (street == 0)
            {
                if (pref == RoadNavPreference.StrictRoads)
                    return Math.Max(origCost * 12.0f, 48.0f);
                return Math.Max(origCost * 5.0f, 20.0f);
            }

            return origCost;
        }

        private static void UpdateChunkMinCostRange(AutopilotRoutePlanner.Grid grid, int chX, int chY)
        {
            int ccx = grid.chunkCountX;
            int ccy = grid.chunkCountY;
            if (chX < 0 || chX >= ccx || chY < 0 || chY >= ccy) return;

            var costs = grid.cost;
            var minXArr = grid.chunkCellMinX;
            var maxXArr = grid.chunkCellMaxX;
            var minYArr = grid.chunkCellMinY;
            var maxYArr = grid.chunkCellMaxY;
            var chunkMin = grid.chunkMinCost;
            if (costs == null || minXArr == null || maxXArr == null || minYArr == null || maxYArr == null || chunkMin == null)
                return;

            ReadOnlySpan<float> costSpan = costs.AsSpan();
            ReadOnlySpan<int> minXSpan = minXArr.AsSpan();
            ReadOnlySpan<int> maxXSpan = maxXArr.AsSpan();
            ReadOnlySpan<int> minYSpan = minYArr.AsSpan();
            ReadOnlySpan<int> maxYSpan = maxYArr.AsSpan();
            Span<float> chunkMinSpan = chunkMin.AsSpan();

            int chunkIdx = chY * ccx + chX;
            if (chunkIdx < 0 || chunkIdx >= chunkMinSpan.Length) return;
            if (chX >= minXSpan.Length || chX >= maxXSpan.Length || chY >= minYSpan.Length || chY >= maxYSpan.Length) return;

            int w = grid.width;
            int h = grid.height;
            int x0 = Math.Max(0, minXSpan[chX]);
            int x1 = Math.Min(w - 1, maxXSpan[chX]);
            int y0 = Math.Max(0, minYSpan[chY]);
            int y1 = Math.Min(h - 1, maxYSpan[chY]);

            if (x0 > x1 || y0 > y1)
            {
                chunkMinSpan[chunkIdx] = float.PositiveInfinity;
                return;
            }

            float best = float.PositiveInfinity;
            for (int y = y0; y <= y1; y++)
            {
                int row = y * w;
                if (row + x1 >= costSpan.Length) break;
                for (int x = x0; x <= x1; x++)
                {
                    float c = costSpan[row + x];
                    if (!float.IsNaN(c) && c < best)
                    {
                        best = c;
                    }
                }
            }
            chunkMinSpan[chunkIdx] = best;
        }

        private static void ApplyFullGridTuning(AutopilotRoutePlanner.Grid grid, RoadNavPreference pref, bool emitLog)
        {
            if (grid == null) return;
            EnsureTradingCampChunksLoaded();

            var costs = grid.cost;
            var tiers = grid.tier;
            var streets = grid.street;
            if (costs == null || tiers == null || streets == null) return;

            Span<float> costSpan = costs.AsSpan();
            ReadOnlySpan<byte> tierSpan = tiers.AsSpan();
            ReadOnlySpan<byte> streetSpan = streets.AsSpan();

            int len = Math.Min(costSpan.Length, Math.Min(tierSpan.Length, streetSpan.Length));
            int roadCount = 0;
            int fieldCount = 0;
            double roadSum = 0.0;
            double fieldSum = 0.0;

            for (int i = 0; i < len; i++)
            {
                byte t = tierSpan[i];
                byte s = streetSpan[i];
                float orig = costSpan[i];
                float tuned = TuneSingleCell(orig, t, s, pref);
                if (tuned != orig)
                {
                    costSpan[i] = tuned;
                }

                if (!float.IsInfinity(tuned) && !float.IsNaN(tuned))
                {
                    if (t > 0)
                    {
                        roadCount++;
                        roadSum += tuned;
                    }
                    else if (s == 0)
                    {
                        fieldCount++;
                        fieldSum += tuned;
                    }
                }
            }

            int ccx = grid.chunkCountX;
            int ccy = grid.chunkCountY;
            var minXArr = grid.chunkCellMinX;
            var maxXArr = grid.chunkCellMaxX;
            var minYArr = grid.chunkCellMinY;
            var maxYArr = grid.chunkCellMaxY;
            var chunkMin = grid.chunkMinCost;
            var layer = grid.layer;
            bool checkCamp = _tradingCampChunks.Count > 0 && layer != null;
            int campMinCx = checkCamp ? layer.chunkMinX : 0;
            int campMinCy = checkCamp ? layer.chunkMinY : 0;
            int campBlocksApplied = 0;

            if (minXArr != null && maxXArr != null && minYArr != null && maxYArr != null && chunkMin != null)
            {
                ReadOnlySpan<int> minXSpan = minXArr.AsSpan();
                ReadOnlySpan<int> maxXSpan = maxXArr.AsSpan();
                ReadOnlySpan<int> minYSpan = minYArr.AsSpan();
                ReadOnlySpan<int> maxYSpan = maxYArr.AsSpan();
                Span<float> chunkMinSpan = chunkMin.AsSpan();
                int w = grid.width;
                int h = grid.height;

                if (w > 0 && h > 0 && ccx > 0 && ccy > 0 &&
                    minXSpan.Length >= ccx && maxXSpan.Length >= ccx &&
                    minYSpan.Length >= ccy && maxYSpan.Length >= ccy &&
                    chunkMinSpan.Length >= ccx * ccy)
                {
                    for (int cy = 0; cy < ccy; cy++)
                    {
                        int y0 = Math.Max(0, minYSpan[cy]);
                        int y1 = Math.Min(h - 1, maxYSpan[cy]);
                        int chunkRow = cy * ccx;
                        int worldCy = campMinCy + cy;
                        for (int cx = 0; cx < ccx; cx++)
                        {
                            int x0 = Math.Max(0, minXSpan[cx]);
                            int x1 = Math.Min(w - 1, maxXSpan[cx]);
                            if (x0 > x1 || y0 > y1)
                            {
                                chunkMinSpan[chunkRow + cx] = float.PositiveInfinity;
                                continue;
                            }

                            bool isCamp = checkCamp && _tradingCampChunks.Contains(RoadStitchAndWilderness.ChunkKey(campMinCx + cx, worldCy));
                            if (isCamp) campBlocksApplied++;

                            float best = float.PositiveInfinity;
                            for (int y = y0; y <= y1; y++)
                            {
                                int row = y * w;
                                if (row + x1 >= costSpan.Length) break;
                                for (int x = x0; x <= x1; x++)
                                {
                                    float c = costSpan[row + x];
                                    if (isCamp && !float.IsInfinity(c) && !float.IsNaN(c) && c < 320.0f)
                                    {
                                        c = 320.0f;
                                        costSpan[row + x] = c;
                                    }
                                    if (!float.IsNaN(c) && c < best) best = c;
                                }
                            }
                            chunkMinSpan[chunkRow + cx] = best;
                        }
                    }
                }
            }

            if (emitLog)
            {
                double roadAvg = roadCount > 0 ? roadSum / roadCount : 0.0;
                double fieldAvg = fieldCount > 0 ? fieldSum / fieldCount : 0.0;
                ZedRoadFixPlugin.LogInfo(
                    $"导航路网代价已注入: 档位={pref} | 公路格={roadCount}(均价{roadAvg:F2}) | 野地格={fieldCount}(均价{fieldAvg:F2}) | 绕行商人营地区块={campBlocksApplied}");
            }
        }

        private static void ApplyChunkTuning(AutopilotRoutePlanner.Grid grid, int chunkIdx, RoadNavPreference pref)
        {
            if (grid == null || chunkIdx < 0) return;
            EnsureTradingCampChunksLoaded();

            int ccx = grid.chunkCountX;
            int ccy = grid.chunkCountY;
            if (ccx <= 0 || ccy <= 0) return;

            int chX = chunkIdx % ccx;
            int chY = chunkIdx / ccx;
            if (chX < 0 || chX >= ccx || chY < 0 || chY >= ccy) return;

            var costs = grid.cost;
            var tiers = grid.tier;
            var streets = grid.street;
            var minXArr = grid.chunkCellMinX;
            var maxXArr = grid.chunkCellMaxX;
            var minYArr = grid.chunkCellMinY;
            var maxYArr = grid.chunkCellMaxY;
            if (costs == null || tiers == null || streets == null ||
                minXArr == null || maxXArr == null || minYArr == null || maxYArr == null)
                return;

            Span<float> costSpan = costs.AsSpan();
            ReadOnlySpan<byte> tierSpan = tiers.AsSpan();
            ReadOnlySpan<byte> streetSpan = streets.AsSpan();
            ReadOnlySpan<int> minXSpan = minXArr.AsSpan();
            ReadOnlySpan<int> maxXSpan = maxXArr.AsSpan();
            ReadOnlySpan<int> minYSpan = minYArr.AsSpan();
            ReadOnlySpan<int> maxYSpan = maxYArr.AsSpan();
            if (chX >= minXSpan.Length || chX >= maxXSpan.Length || chY >= minYSpan.Length || chY >= maxYSpan.Length)
                return;

            var layer = grid.layer;
            bool isCamp = _tradingCampChunks.Count > 0 && layer != null &&
                          _tradingCampChunks.Contains(RoadStitchAndWilderness.ChunkKey(layer.chunkMinX + chX, layer.chunkMinY + chY));

            int x0 = Math.Max(0, minXSpan[chX]);
            int x1 = Math.Min(grid.width - 1, maxXSpan[chX]);
            int y0 = Math.Max(0, minYSpan[chY]);
            int y1 = Math.Min(grid.height - 1, maxYSpan[chY]);
            int w = grid.width;

            for (int y = y0; y <= y1; y++)
            {
                int row = y * w;
                if (row + x1 >= costSpan.Length || row + x1 >= tierSpan.Length || row + x1 >= streetSpan.Length) break;
                for (int x = x0; x <= x1; x++)
                {
                    int idx = row + x;
                    float orig = costSpan[idx];
                    float tuned = TuneSingleCell(orig, tierSpan[idx], streetSpan[idx], pref);
                    if (isCamp && !float.IsInfinity(tuned) && !float.IsNaN(tuned) && tuned < 320.0f)
                    {
                        tuned = 320.0f;
                    }
                    if (tuned != orig)
                    {
                        costSpan[idx] = tuned;
                    }
                }
            }

            UpdateChunkMinCostRange(grid, chX, chY);
        }

        [HarmonyPatch(
            typeof(AutopilotRoutePlanner),
            nameof(AutopilotRoutePlanner.BuildBaseGrid),
            new Type[] { typeof(AutopilotRoutePlanner.Snapshot) })]
        [HarmonyPostfix]
        public static void OnBuildBaseGridPostfix(AutopilotRoutePlanner.Grid __result)
        {
            try
            {
                if (__result == null) return;
                if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
                if (ZedRoadFixPlugin.NavRoadPreference == null) return;

                var pref = ZedRoadFixPlugin.NavRoadPreference.Value;
                if (pref == RoadNavPreference.Vanilla) return;

                lock (_gridPatchLock)
                {
                    ApplyFullGridTuning(__result, pref, true);
                    _lastGridPtr = __result.Pointer;
                    _lastAppliedStamps = __result.appliedStamps;
                    _lastPatchedPref = pref;
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("导航路网批量注入异常: " + ex.Message);
            }
        }

        [HarmonyPatch(
            typeof(AutopilotRoutePlanner),
            nameof(AutopilotRoutePlanner.GetBaseGrid),
            new Type[] { typeof(AutopilotRoutePlanner.Snapshot) })]
        [HarmonyPostfix]
        public static void OnGetBaseGridPostfix(AutopilotRoutePlanner.Snapshot __0, AutopilotRoutePlanner.Grid __result)
        {
            try
            {
                if (__result == null) return;
                if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
                if (ZedRoadFixPlugin.NavRoadPreference == null) return;

                var pref = ZedRoadFixPlugin.NavRoadPreference.Value;
                if (pref == RoadNavPreference.Vanilla) return;

                lock (_gridPatchLock)
                {
                    IntPtr gPtr = __result.Pointer;
                    int curStamps = __result.appliedStamps;
                    if (gPtr != _lastGridPtr || _lastPatchedPref != pref)
                    {
                        ApplyFullGridTuning(__result, pref, true);
                        _lastGridPtr = gPtr;
                        _lastAppliedStamps = curStamps;
                        _lastPatchedPref = pref;
                        return;
                    }

                    if (curStamps <= _lastAppliedStamps) return;

                    var layer = (__0 != null ? __0.layer : null) ?? __result.layer;
                    var order = layer != null ? layer.stampOrder : null;
                    if (order == null || curStamps > order.Length)
                    {
                        ApplyFullGridTuning(__result, pref, false);
                        _lastAppliedStamps = curStamps;
                        return;
                    }

                    var seenChunks = new HashSet<int>();
                    for (int s = Math.Max(0, _lastAppliedStamps); s < curStamps; s++)
                    {
                        int chunkIdx = order[s];
                        if (seenChunks.Add(chunkIdx))
                        {
                            ApplyChunkTuning(__result, chunkIdx, pref);
                        }
                    }
                    _lastAppliedStamps = curStamps;
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("导航路网增量同步异常: " + ex.Message);
            }
        }

        private static int ResolveChunkSlot(ReadOnlySpan<int> mins, ReadOnlySpan<int> maxs, int cell)
        {
            int lo = 0;
            int hi = Math.Min(mins.Length, maxs.Length) - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1;
                if (cell < mins[mid])
                    hi = mid - 1;
                else if (cell > maxs[mid])
                    lo = mid + 1;
                else
                    return mid;
            }
            return -1;
        }

        [HarmonyPatch(
            typeof(AutopilotRoutePlanner),
            nameof(AutopilotRoutePlanner.LineAcceptable),
            new Type[] { typeof(AutopilotRoutePlanner.View), typeof(int), typeof(int), typeof(float), typeof(float) })]
        [HarmonyPrefix]
        public static bool OnLineAcceptablePrefix(
            AutopilotRoutePlanner.View __0,
            int __1,
            int __2,
            ref bool __result)
        {
            try
            {
                if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return true;
                if (ZedRoadFixPlugin.NavRoadPreference == null || ZedRoadFixPlugin.NavRoadPreference.Value == RoadNavPreference.Vanilla) return true;
                if (__0 == null || __0.walk || __0.grid == null) return true;

                EnsureTradingCampChunksLoaded();

                var grid = __0.grid;
                int w = grid.width;
                int h = grid.height;
                var tiers = grid.tier;
                var streets = grid.street;
                if (w <= 0 || h <= 0 || tiers == null || streets == null) return true;

                ReadOnlySpan<byte> tierSpan = tiers.AsSpan();
                ReadOnlySpan<byte> streetSpan = streets.AsSpan();

                int total = w * h;
                if (__1 < 0 || __1 >= total || __2 < 0 || __2 >= total || __1 >= tierSpan.Length || __2 >= tierSpan.Length)
                    return true;

                int x0 = __1 % w;
                int y0 = __1 / w;
                int x1 = __2 % w;
                int y1 = __2 / w;

                int dx = Math.Abs(x1 - x0);
                int dy = Math.Abs(y1 - y0);
                if (dx + dy < 3) return true;

                bool checkCamp = false;
                bool startEndSameCamp = false;
                int campMinCx = 0;
                int campMinCy = 0;
                ReadOnlySpan<int> minXSpan = default;
                ReadOnlySpan<int> maxXSpan = default;
                ReadOnlySpan<int> minYSpan = default;
                ReadOnlySpan<int> maxYSpan = default;

                var layer = grid.layer;
                if (_tradingCampChunks.Count > 0 && layer != null &&
                    grid.chunkCellMinX != null && grid.chunkCellMaxX != null &&
                    grid.chunkCellMinY != null && grid.chunkCellMaxY != null)
                {
                    minXSpan = grid.chunkCellMinX.AsSpan();
                    maxXSpan = grid.chunkCellMaxX.AsSpan();
                    minYSpan = grid.chunkCellMinY.AsSpan();
                    maxYSpan = grid.chunkCellMaxY.AsSpan();
                    campMinCx = layer.chunkMinX;
                    campMinCy = layer.chunkMinY;
                    checkCamp = minXSpan.Length > 0 && minYSpan.Length > 0;
                    if (checkCamp)
                    {
                        int c0x = ResolveChunkSlot(minXSpan, maxXSpan, x0);
                        int c0y = ResolveChunkSlot(minYSpan, maxYSpan, y0);
                        int c1x = ResolveChunkSlot(minXSpan, maxXSpan, x1);
                        int c1y = ResolveChunkSlot(minYSpan, maxYSpan, y1);
                        if (c0x >= 0 && c0x == c1x && c0y >= 0 && c0y == c1y &&
                            _tradingCampChunks.Contains(RoadStitchAndWilderness.ChunkKey(campMinCx + c0x, campMinCy + c0y)))
                        {
                            startEndSameCamp = true;
                        }
                    }
                }

                bool checkRoadStay = tierSpan[__1] != 0 || tierSpan[__2] != 0;
                if (!checkRoadStay && (!checkCamp || startEndSameCamp)) return true;

                int sx = x0 < x1 ? 1 : -1;
                int sy = y0 < y1 ? 1 : -1;
                int err = dx - dy;
                int cx = x0;
                int cy = y0;
                int steps = 0;
                int maxSteps = dx + dy + 4;

                while (steps < maxSteps)
                {
                    if (checkRoadStay)
                    {
                        int idx = cy * w + cx;
                        if (idx >= 0 && idx < tierSpan.Length && idx < streetSpan.Length)
                        {
                            if (tierSpan[idx] == 0 && streetSpan[idx] == 0)
                            {
                                __result = false;
                                return false;
                            }
                        }
                    }

                    if (checkCamp && !startEndSameCamp)
                    {
                        int ccx = ResolveChunkSlot(minXSpan, maxXSpan, cx);
                        int ccy = ResolveChunkSlot(minYSpan, maxYSpan, cy);
                        if (ccx >= 0 && ccy >= 0 &&
                            _tradingCampChunks.Contains(RoadStitchAndWilderness.ChunkKey(campMinCx + ccx, campMinCy + ccy)))
                        {
                            __result = false;
                            return false;
                        }
                    }

                    if (cx == x1 && cy == y1) break;
                    int e2 = err * 2;
                    if (e2 > -dy)
                    {
                        err -= dy;
                        cx += sx;
                    }
                    if (e2 < dx)
                    {
                        err += dx;
                        cy += sy;
                    }
                    steps++;
                }

                return true;
            }
            catch
            {
                return true;
            }
        }

        [HarmonyPatch(
            typeof(AutopilotRoutePlanner),
            nameof(AutopilotRoutePlanner.Plan),
            new Type[] { typeof(AutopilotRoutePlanner.Snapshot), typeof(Vector2), typeof(Vector2) })]
        [HarmonyPrefix]
        public static void OnPlanPrefix(AutopilotRoutePlanner.Snapshot __0)
        {
            if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
            if (ZedRoadFixPlugin.NavRoadPreference == null || ZedRoadFixPlugin.NavRoadPreference.Value == RoadNavPreference.Vanilla) return;
            if (ZedRoadFixPlugin.NavMapPreviewUseRoads == null || !ZedRoadFixPlugin.NavMapPreviewUseRoads.Value) return;

            if (__0 != null && __0.profile == PlanProfile.Walk)
            {
                __0.profile = PlanProfile.Car;
            }
        }

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.Awake))]
        [HarmonyPostfix]
        public static void OnVehicleAutopilotAwakePostfix(VehicleAutopilot __instance)
        {
            ApplyAutopilotTuning(__instance, true);
        }

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.Drive))]
        [HarmonyPrefix]
        public static void OnVehicleAutopilotDrivePrefix(VehicleAutopilot __instance)
        {
            ApplyAutopilotTuning(__instance, false);
        }

        [HarmonyPatch(typeof(AutopilotSensors), nameof(AutopilotSensors.IsFlimsyProp), new Type[] { typeof(TerrainObjectAttr) })]
        [HarmonyPostfix]
        public static void OnIsFlimsyPropPostfix(TerrainObjectAttr __0, ref bool __result)
        {
            if (__result) return;
            if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
            if (ZedRoadFixPlugin.EnableAutopilotAntiStubbornStuck == null || !ZedRoadFixPlugin.EnableAutopilotAntiStubbornStuck.Value) return;
            if (__0 == null) return;

            if (__0.destructible && __0.defaultHP > 0f && __0.defaultHP <= 850f)
            {
                float maxDim = Mathf.Max(Mathf.Abs(__0.colliderSize.x), Mathf.Abs(__0.colliderSize.y));
                if (maxDim <= 2.6f)
                {
                    __result = true;
                }
            }
        }

        [HarmonyPatch(typeof(VehicleAutopilot), nameof(VehicleAutopilot.BeginRecovery), new Type[] { typeof(float) })]
        [HarmonyPrefix]
        public static void OnBeginRecoveryPrefix(VehicleAutopilot __instance)
        {
            if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
            if (ZedRoadFixPlugin.EnableAutopilotAntiStubbornStuck == null || !ZedRoadFixPlugin.EnableAutopilotAntiStubbornStuck.Value) return;
            if (__instance == null) return;

            var list = __instance.stuckTimes;
            if (list == null || list.Count < 7) return;

            if (_recoveryGraceByAp.Count > 256)
            {
                _recoveryGraceByAp.Clear();
            }

            float now = Time.time;
            IntPtr key = __instance.Pointer;
            _recoveryGraceByAp.TryGetValue(key, out RecoveryGraceState state);
            if (now - state.LastRecoveryTime > 25f)
            {
                state.UsedGrace = 0;
            }

            if (state.UsedGrace < 3)
            {
                int rm = Math.Min(2, list.Count);
                for (int i = 0; i < rm; i++)
                {
                    list.RemoveAt(0);
                }
                state.UsedGrace++;
                state.LastRecoveryTime = now;
                _recoveryGraceByAp[key] = state;
                _totalGraceSavedCount++;
                ZedRoadFixPlugin.LogInfo(
                    $"自动驾驶触发防早退宽容 (本轮第 {state.UsedGrace}/3 次，本次会话累计 {_totalGraceSavedCount} 次)，继续协助倒车脱困。");
            }
        }
    }
}
