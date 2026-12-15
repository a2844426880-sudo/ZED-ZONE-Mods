using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace ZedRoadFix
{
    public enum AccidentWreckMode
    {
        Vanilla = 0,
        ShoulderThinning = 1,
        ClearAll = 2
    }

    internal static class RoadDrivingComfortPatches
    {
        private static bool _vanillaColorsSaved;
        private static Color _vanillaHighwayColor;
        private static Color _vanillaRoadColor;
        private static Color _vanillaDirtColor;
        private static readonly Dictionary<int, bool> _roadWreckAttrCache = new Dictionary<int, bool>(256);
        private static readonly Dictionary<int, bool> _naturalBlockAttrCache = new Dictionary<int, bool>(256);
        private static readonly Dictionary<int, bool> _roadPoleAttrCache = new Dictionary<int, bool>(256);
        private static readonly Dictionary<int, bool> _roadFenceAttrCache = new Dictionary<int, bool>(256);

        internal static void ResetRuntimeCaches()
        {
            _roadWreckAttrCache.Clear();
            _naturalBlockAttrCache.Clear();
            _roadPoleAttrCache.Clear();
            _roadFenceAttrCache.Clear();
        }

        public static void ApplyClearMapRoadColors(MapController mc)
        {
            if (mc == null) return;
            if (!_vanillaColorsSaved)
            {
                _vanillaHighwayColor = mc.highwayMapColor;
                _vanillaRoadColor = mc.roadMapColor;
                _vanillaDirtColor = mc.dirtRoadMapColor;
                _vanillaColorsSaved = true;
            }

            if (ZedRoadFixPlugin.EnableRoadFix.Value && ZedRoadFixPlugin.EnableClearMapRoadColors.Value)
            {
                // High-clarity wasteland palette so Highway, Secondary, and Dirt roads pop cleanly over forest & swamp backgrounds
                mc.highwayMapColor = new Color(0.76f, 0.74f, 0.69f, 1f);
                mc.roadMapColor = new Color(0.60f, 0.58f, 0.54f, 1f);
                mc.dirtRoadMapColor = new Color(0.78f, 0.61f, 0.36f, 1f);
            }
            else
            {
                RestoreVanillaMapColors(mc);
            }
        }

        public static void RestoreVanillaMapColors(MapController mc)
        {
            if (mc == null || !_vanillaColorsSaved) return;
            mc.highwayMapColor = _vanillaHighwayColor;
            mc.roadMapColor = _vanillaRoadColor;
            mc.dirtRoadMapColor = _vanillaDirtColor;
        }

        private static float DeterministicHash01(int a, int b, int c, int d)
        {
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)a) * 16777619u;
                h = (h ^ (uint)b) * 16777619u;
                h = (h ^ (uint)c) * 16777619u;
                h = (h ^ (uint)d) * 16777619u;
                h ^= h >> 13;
                h *= 0x85EBCA6Bu;
                h ^= h >> 16;
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        private static bool IsSafeShoulderWorldCell(MapController mc, Vector2Int worldCell)
        {
            if (mc == null) return true;
            Vector2 wp = new Vector2(worldCell.x + 0.5f, worldCell.y + 0.5f);
            if (mc.IsInOcean(new Vector3(wp.x, wp.y, 0f))) return false;
            if (mc.IsWaterTileAtCoordinate(worldCell)) return false;
            if (mc.GetTerrainTempHeightByWorldPosition(wp) <= mc.underWaterThreshold) return false;
            return true;
        }

        // =====================================================================
        // 1. Accident Plans & Road Wrecks (ClearAll / ShoulderThinning)
        // =====================================================================
        [HarmonyPatch(typeof(MapController), nameof(MapController.EnsureRoadAccidentPlan))]
        [HarmonyPostfix]
        public static void OnEnsureRoadAccidentPlanPostfix(MapController __instance)
        {
            try
            {
                if (__instance == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
                var mode = ZedRoadFixPlugin.AccidentMode.Value;
                if (mode == AccidentWreckMode.Vanilla) return;

                var dict = __instance.m_roadAccidentPlanByChunk;
                if (dict == null) return;

                if (mode == AccidentWreckMode.ClearAll)
                {
                    dict.Clear();
                    return;
                }

                float density = Mathf.Clamp(ZedRoadFixPlugin.AccidentDensityMultiplier.Value, 0.05f, 1.0f);
                int minLane = Math.Clamp(ZedRoadFixPlugin.MinClearLaneTiles.Value, 1, 12);
                float safeHalfClear = Mathf.Max(minLane * 0.5f + 0.75f, 3.0f);

                var keys = new List<Vector2Int>(dict.Count);
                foreach (var kv in dict) keys.Add(kv.Key);

                for (int ki = 0; ki < keys.Count; ki++)
                {
                    var chunkCoord = keys[ki];
                    var plans = dict[chunkCoord];
                    if (plans == null || plans.Count == 0) continue;

                    for (int pi = plans.Count - 1; pi >= 0; pi--)
                    {
                        var plan = plans[pi];
                        if (plan == null)
                        {
                            plans.RemoveAt(pi);
                            continue;
                        }

                        float roll = DeterministicHash01(chunkCoord.x, chunkCoord.y, plan.listIndex, plan.ordinal);
                        if (roll > density)
                        {
                            plans.RemoveAt(pi);
                            continue;
                        }

                        var wrecks = plan.wreckCells;
                        var sides = plan.wreckSides;
                        if (wrecks == null || wrecks.Count == 0) continue;

                        Vector2 centre = new Vector2(plan.centreWorld.x, plan.centreWorld.y);
                        Vector2 normal = plan.normal.sqrMagnitude > 0.001f ? plan.normal.normalized : Vector2.up;
                        float pushDist = Mathf.Max(safeHalfClear, Mathf.Max(plan.hl, plan.hr) + 1.25f);

                        for (int wi = wrecks.Count - 1; wi >= 0; wi--)
                        {
                            Vector2Int wc = wrecks[wi];
                            float lat = Vector2.Dot(new Vector2(wc.x, wc.y) - centre, normal);
                            if (Mathf.Abs(lat) >= safeHalfClear) continue;

                            int prefSide = (sides != null && wi < sides.Count && sides[wi] != 0)
                                ? (sides[wi] > 0 ? 1 : -1)
                                : (plan.side != 0 ? (plan.side > 0 ? 1 : -1) : (lat >= 0f ? 1 : -1));

                            Vector2Int cand1 = new Vector2Int(
                                Mathf.RoundToInt(centre.x + normal.x * (prefSide * pushDist)),
                                Mathf.RoundToInt(centre.y + normal.y * (prefSide * pushDist)));

                            if (IsSafeShoulderWorldCell(__instance, cand1))
                            {
                                wrecks[wi] = cand1;
                                if (sides != null && wi < sides.Count) sides[wi] = prefSide;
                                continue;
                            }

                            Vector2Int cand2 = new Vector2Int(
                                Mathf.RoundToInt(centre.x - normal.x * (prefSide * pushDist)),
                                Mathf.RoundToInt(centre.y - normal.y * (prefSide * pushDist)));
                            if (IsSafeShoulderWorldCell(__instance, cand2))
                            {
                                wrecks[wi] = cand2;
                                if (sides != null && wi < sides.Count) sides[wi] = -prefSide;
                                continue;
                            }

                            wrecks.RemoveAt(wi);
                            if (sides != null && wi < sides.Count) sides.RemoveAt(wi);
                        }

                        if (wrecks.Count == 0)
                        {
                            plans.RemoveAt(pi);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("EnsureRoadAccidentPlan 后置让道异常: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.GenerateRoadV2AccidentPoints))]
        [HarmonyPostfix]
        public static void OnGenerateRoadV2AccidentPointsPostfix(Il2CppSystem.Collections.Generic.List<Vector2> __result)
        {
            if (ZedRoadFixPlugin.EnableRoadFix.Value &&
                ZedRoadFixPlugin.AccidentMode.Value == AccidentWreckMode.ClearAll &&
                __result != null)
            {
                __result.Clear();
            }
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.PlaceRoadAccidentScene))]
        [HarmonyPrefix]
        public static bool OnPlaceRoadAccidentScenePrefix(
            ChunkData __0,
            out int __state,
            ref int __result)
        {
            __state = 0;
            if (!ZedRoadFixPlugin.EnableRoadFix.Value) return true;
            var mode = ZedRoadFixPlugin.AccidentMode.Value;
            if (mode == AccidentWreckMode.ClearAll)
            {
                __result = 0;
                return false;
            }
            if (mode == AccidentWreckMode.ShoulderThinning && __0 != null && __0.terrainObjectList != null)
            {
                __state = __0.terrainObjectList.Count;
            }
            return true;
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.PlaceRoadAccidentScene))]
        [HarmonyPostfix]
        public static void OnPlaceRoadAccidentScenePostfix(
            MapController __instance,
            ChunkData __0,
            MapController.RoadAccidentPlan __3,
            Vector2Int __4,
            int __state)
        {
            if (!ZedRoadFixPlugin.EnableRoadFix.Value || ZedRoadFixPlugin.AccidentMode.Value != AccidentWreckMode.ShoulderThinning)
                return;
            if (__instance == null || __0 == null || __0.terrainObjectList == null || __3 == null) return;

            var list = __0.terrainObjectList;
            if (list.Count <= __state) return;

            int minLane = Math.Clamp(ZedRoadFixPlugin.MinClearLaneTiles.Value, 1, 12);
            float safeHalfClear = Mathf.Max(minLane * 0.5f + 0.5f, 2.8f);
            float targetDist = Mathf.Max(safeHalfClear + 0.5f, Mathf.Max(__3.hl, __3.hr) + 1.0f);
            Vector2 centre = new Vector2(__3.centreWorld.x, __3.centreWorld.y);
            Vector2 normal = __3.normal.sqrMagnitude > 0.001f ? __3.normal.normalized : Vector2.up;
            int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            int halfW = chunkW / 2;
            int halfH = chunkH / 2;
            Vector2 chunkCenter = new Vector2(__0.coordinateX * chunkW, __0.coordinateY * chunkH);

            for (int i = list.Count - 1; i >= __state; i--)
            {
                var tod = list[i];
                if (tod == null || tod.isPlayerBuilt) continue;

                Vector2 localPos = GetTodLocalPos(tod);
                Vector2 worldTile = chunkCenter + localPos;
                float lat = Vector2.Dot(worldTile - centre, normal);
                if (Mathf.Abs(lat) >= safeHalfClear) continue;

                int sign = lat >= 0f ? 1 : -1;
                if (Mathf.Abs(lat) < 0.2f && __3.side != 0) sign = __3.side > 0 ? 1 : -1;

                Vector2 newWorld = centre + normal * (sign * targetDist);
                int nx = Mathf.RoundToInt(newWorld.x - chunkCenter.x);
                int ny = Mathf.RoundToInt(newWorld.y - chunkCenter.y);
                if (nx >= -halfW + 2 && nx <= halfW - 1 && ny >= -halfH + 2 && ny <= halfH - 1 &&
                    IsSafeShoulderWorldCell(__instance, new Vector2Int(Mathf.RoundToInt(chunkCenter.x) + nx, Mathf.RoundToInt(chunkCenter.y) + ny)))
                {
                    SetTodLocalPos(tod, nx, ny);
                }
                else
                {
                    list.RemoveAt(i);
                }
            }
        }

        internal static bool SafeIsBuildable(TerrainObjectAttr attr)
        {
            if (attr == null) return false;
            try
            {
                var rd = attr.recipeData;
                return rd != null && rd.recipeItems != null && rd.recipeItems.Count > 0;
            }
            catch
            {
                return false;
            }
        }

        internal static Vector2 GetTodLocalPos(TerrainObjectData tod)
        {
            if (tod == null) return Vector2.zero;
            if (Mathf.Abs(tod.localPositionX) > 0.01f || Mathf.Abs(tod.localPositionY) > 0.01f)
                return new Vector2(tod.localPositionX, tod.localPositionY);
            if (tod.localCoordinateX != 0 || tod.localCoordinateY != 0)
                return new Vector2(tod.localCoordinateX, tod.localCoordinateY);
            try
            {
                Vector2Int lc = tod.GetLocalCoordinateFromPosition();
                return new Vector2(lc.x, lc.y);
            }
            catch
            {
                return Vector2.zero;
            }
        }

        private static void SetTodLocalPos(TerrainObjectData tod, int nlx, int nly)
        {
            if (tod == null) return;
            tod.localCoordinateX = nlx;
            tod.localCoordinateY = nly;
            tod.localPositionX = nlx;
            tod.localPositionY = nly;
        }

        private static bool ContainsWreckKeyword(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("Wreck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("BrokenCar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("CarWreck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("ScrapCar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("AbandonedCar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("CrashCar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Vehicle", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Truck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Bus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Van", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Sedan", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Taxi", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("PoliceCar", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Ambulance", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car0", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car1", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car3", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car4", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car5", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car6", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car7", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car8", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car9", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("废车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("废弃车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("报废", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("破损车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("残骸", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("货车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("卡车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("轿车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("客车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("警车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("救护车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("出租车", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("汽车", StringComparison.Ordinal) >= 0;
        }

        private static bool IsRoadWreckAttr(TerrainObjectAttr attr)
        {
            if (attr == null || SafeIsBuildable(attr) || attr.isProductionObject || !attr.hasCollision)
                return false;

            string sp = attr.spriteName ?? "";
            string en = attr.englishName ?? "";
            string cn = attr.chineseName ?? "";
            if (ContainsWreckKeyword(sp) || ContainsWreckKeyword(en) || ContainsWreckKeyword(cn))
                return true;

            // Fallback for massive unbuildable indestructible/high-HP road crash wrecks (e.g. attrId=146/130, HP=12000)
            float maxDim = Mathf.Max(Mathf.Abs(attr.colliderSize.x), Mathf.Abs(attr.colliderSize.y));
            if (attr.defaultHP >= 5000f && maxDim >= 2.2f)
            {
                if (sp.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    sp.IndexOf("Gate", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return false;
                }
                return true;
            }
            return false;
        }

        private static bool IsRoadWreckAttrCached(GameController gc, int attrId)
        {
            if (attrId < 0) return false;
            if (_roadWreckAttrCache.TryGetValue(attrId, out bool cached)) return cached;
            if (gc == null) return false;

            TerrainObjectAttr attr = null;
            try { attr = gc.GetTerrainObjectAttrById(attrId); } catch { }
            if (attr == null) return false;

            bool res = IsRoadWreckAttr(attr);
            if (_roadWreckAttrCache.Count > 4096) _roadWreckAttrCache.Clear();
            _roadWreckAttrCache[attrId] = res;
            return res;
        }

        private static bool IsNonRoadShoulderSpot(MapController mc, float wx, float wy)
        {
            if (mc == null) return false;
            if (!IsSafeShoulderWorldCell(mc, new Vector2Int(Mathf.RoundToInt(wx), Mathf.RoundToInt(wy))))
                return false;
            return mc.GetRoadIDByPosition(new Vector2(wx, wy)) == 0 &&
                   mc.GetRoadIDByPosition(new Vector2(wx + 1f, wy)) == 0 &&
                   mc.GetRoadIDByPosition(new Vector2(wx - 1f, wy)) == 0 &&
                   mc.GetRoadIDByPosition(new Vector2(wx, wy + 1f)) == 0 &&
                   mc.GetRoadIDByPosition(new Vector2(wx, wy - 1f)) == 0;
        }

        private static bool IsChunkAlreadyStampedInStreetLayer(ChunkData cd)
        {
            if (cd == null) return false;
            try
            {
                var layer = AutopilotStreetLayer.s_current ?? AutopilotStreetLayer.Current;
                if (layer == null) return false;
                var stamped = layer.stamped;
                if (stamped == null) return false;

                int ccx = layer.chunkCountX;
                if (ccx <= 0) return false;
                int lx = cd.coordinateX - layer.chunkMinX;
                int ly = cd.coordinateY - layer.chunkMinY;
                if (lx < 0 || lx >= ccx || ly < 0 || ly >= layer.chunkCountY) return false;

                int idx = ly * ccx + lx;
                if (idx < 0 || idx >= stamped.Length) return false;
                return stamped[idx] != 0;
            }
            catch
            {
                return false;
            }
        }

        internal static void ThinRoadWrecksInChunk(ChunkData cd)
        {
            try
            {
                if (cd == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
                var mode = ZedRoadFixPlugin.AccidentMode.Value;
                if (mode == AccidentWreckMode.Vanilla) return;
                if (cd.terrainObjectList == null || cd.terrainObjectList.Count == 0) return;
                if (RoadLegacyAndNemesisBridge.ChunkHasExternalModCampOrStructures(cd)) return;

                float density = Mathf.Clamp(ZedRoadFixPlugin.AccidentDensityMultiplier.Value, 0.05f, 1.0f);
                int minLane = Math.Clamp(ZedRoadFixPlugin.MinClearLaneTiles.Value, 1, 12);

                const string WreckPassPropKey = "zrf_wreck_v2";
                string targetTag = mode == AccidentWreckMode.ClearAll
                    ? "C"
                    : $"S_{Mathf.RoundToInt(density * 100f)}_{minLane}";
                if (string.Equals(cd.GetProperty(WreckPassPropKey), targetTag, StringComparison.Ordinal))
                    return;

                var mc = MapController.instance;
                var gc = GameController.instance;
                if (mc == null || gc == null) return;

                var list = cd.terrainObjectList;
                int halfClear = Math.Max(2, minLane / 2);
                int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                int halfW = chunkW / 2;
                int halfH = chunkH / 2;
                bool modified = false;
                int movedCount = 0;
                int removedCount = 0;

                int[] dirX = { 1, -1, 0, 0, 1, -1, 1, -1 };
                int[] dirY = { 0, 0, 1, -1, 1, -1, -1, 1 };

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var tod = list[i];
                    if (tod == null || tod.isPlayerBuilt || tod.objectAttrId < 0) continue;
                    // O(1) attrId filter eliminates 99%+ non-wreck objects before touching road queries
                    if (!IsRoadWreckAttrCached(gc, tod.objectAttrId)) continue;
                    if (tod.inventoryData != null || tod.inventoryData2 != null || tod.inventoryData3 != null) continue;
                    if (tod.productionData != null || !string.IsNullOrEmpty(tod.productionObjectId) || !string.IsNullOrEmpty(tod.buildSequenceDataId)) continue;

                    Vector2 localPos = GetTodLocalPos(tod);
                    int ilx = Mathf.RoundToInt(localPos.x);
                    int ily = Mathf.RoundToInt(localPos.y);
                    if (cd.GetBuildingTileByLocalCoordinate(new Vector2Int(ilx, ily)) != null) continue;

                    float wx = cd.coordinateX * chunkW + localPos.x;
                    float wy = cd.coordinateY * chunkH + localPos.y;
                    bool onRoad = mc.GetRoadIDByPosition(new Vector2(wx, wy)) > 0;
                    bool nearRoad = onRoad ||
                                    mc.GetRoadIDByPosition(new Vector2(wx + 1.5f, wy)) > 0 ||
                                    mc.GetRoadIDByPosition(new Vector2(wx - 1.5f, wy)) > 0 ||
                                    mc.GetRoadIDByPosition(new Vector2(wx, wy + 1.5f)) > 0 ||
                                    mc.GetRoadIDByPosition(new Vector2(wx, wy - 1.5f)) > 0;
                    if (!nearRoad) continue;

                    if (mode == AccidentWreckMode.ClearAll)
                    {
                        list.RemoveAt(i);
                        removedCount++;
                        modified = true;
                        continue;
                    }

                    float roll = DeterministicHash01(cd.coordinateX, cd.coordinateY, ilx, ily);
                    if (roll > density)
                    {
                        list.RemoveAt(i);
                        removedCount++;
                        modified = true;
                        continue;
                    }

                    bool moved = false;
                    for (int dist = halfClear + 2; dist <= halfClear + 5 && !moved; dist++)
                    {
                        for (int di = 0; di < dirX.Length; di++)
                        {
                            int dx = dirX[di] * dist;
                            int dy = dirY[di] * dist;
                            int nlx = ilx + dx;
                            int nly = ily + dy;
                            if (nlx < -halfW + 2 || nlx > halfW - 1 || nly < -halfH + 2 || nly > halfH - 1) continue;
                            if (cd.GetBuildingTileByLocalCoordinate(new Vector2Int(nlx, nly)) != null) continue;

                            float nwx = cd.coordinateX * chunkW + nlx;
                            float nwy = cd.coordinateY * chunkH + nly;
                            if (IsNonRoadShoulderSpot(mc, nwx, nwy))
                            {
                                SetTodLocalPos(tod, nlx, nly);
                                moved = true;
                                movedCount++;
                                modified = true;
                                break;
                            }
                        }
                    }

                    if (!moved)
                    {
                        list.RemoveAt(i);
                        removedCount++;
                        modified = true;
                    }
                }

                cd.SetProperty(WreckPassPropKey, targetTag);
                if (modified)
                {
                    cd.pendingSaveFlag = true;
                    ZedRoadFixPlugin.LogInfo(
                        $"已处理区块 ({cd.coordinateX},{cd.coordinateY}) 路中车祸废车: 推靠路肩 {movedCount} / 清除 {removedCount}");
                    if (IsChunkAlreadyStampedInStreetLayer(cd))
                    {
                        RoadAutopilotPatches.InvalidateRouteGridSafe();
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("区块路中残骸清理跳过: " + ex.Message);
            }
        }

        // =====================================================================
        // 2. Shoulder Vegetation Clearance (NatVegBuildContext s_nvRoadDist shift)
        // =====================================================================
        [HarmonyPatch(typeof(MapController), nameof(MapController.NatVegBuildContext))]
        [HarmonyPostfix]
        public static void OnNatVegBuildContextPostfix()
        {
            try
            {
                if (!ZedRoadFixPlugin.EnableRoadFix.Value || !ZedRoadFixPlugin.EnableShoulderClearance.Value)
                    return;

                int extra = Math.Clamp(ZedRoadFixPlugin.ShoulderExtraClearTiles.Value, 0, 4);
                if (extra <= 0) return;

                var dist = MapController.s_nvRoadDist;
                if (dist == null) return;

                int len = dist.Length;
                byte sub = (byte)extra;
                for (int i = 0; i < len; i++)
                {
                    byte v = dist[i];
                    if (v > 0)
                    {
                        dist[i] = v <= sub ? (byte)0 : (byte)(v - sub);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("NatVegBuildContext 路肩退树距离偏移异常: " + ex.Message);
            }
        }

        // =====================================================================
        // 3. Optional Wilderness Roadside Facilities (RestArea / GasStop)
        // =====================================================================
        [HarmonyPatch(typeof(MapController), nameof(MapController.EnsureRoadsideFacilityMarks))]
        [HarmonyPostfix]
        public static void OnEnsureRoadsideFacilityMarksPostfix(MapController __instance)
        {
            try
            {
                if (__instance == null || !ZedRoadFixPlugin.EnableRoadFix.Value || !ZedRoadFixPlugin.EnableWildernessRoadsideFacilities.Value)
                    return;

                MapData md = __instance.mapData;
                var wildList = RoadLegacyAndNemesisBridge.WildernessLineIndices;
                var allCenters = __instance.mainRoadCenterLists;
                if (md == null || wildList == null || wildList.Count == 0 || allCenters == null) return;

                int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                int mapSizeX = MapController.mapSizeX > 0 ? MapController.mapSizeX : 64;
                int mapSizeY = MapController.mapSizeY > 0 ? MapController.mapSizeY : 40;
                int halfCx = mapSizeX / 2;
                int halfCy = mapSizeY / 2;

                int added = 0;
                for (int wi = 0; wi < wildList.Count; wi++)
                {
                    int listIdx = wildList[wi];
                    if (listIdx < 0 || listIdx >= allCenters.Count) continue;
                    var pts = allCenters[listIdx];
                    if (pts == null || pts.Count < 160) continue;

                    // Pick midpoint of long newly routed wilderness line
                    var midPt = pts[pts.Count / 2];
                    int cx = midPt.x / chunkW - halfCx;
                    int cy = midPt.y / chunkH - halfCy;
                    var coord = new Vector2Int(cx, cy);
                    var scd = md.GetSimpleChunkDataByCoordinate(coord);
                    if (scd == null || scd.chunkType != ChunkType.Field || scd.roadsideFacilityType != 0)
                        continue;

                    // Alternate RestArea and GasStop conservatively (about 50% of long new wilderness highways)
                    float roll = DeterministicHash01(cx, cy, listIdx, 77);
                    if (roll > 0.55f) continue;

                    scd.roadsideFacilityType = (wi % 2 == 0)
                        ? MapController.RoadsideFacility_RestArea
                        : MapController.RoadsideFacility_GasStop;
                    added++;
                }

                if (added > 0)
                {
                    ZedRoadFixPlugin.LogInfo($"荒野新路中段已点缀 {added} 处路边休息区 / 加油亭标记。");
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("点缀荒野路边补给点时跳过: " + ex.Message);
            }
        }

        // =====================================================================
        // 4. Refresh Loaded Explored Chunk Map Textures (Clear Map Colors Now)
        // =====================================================================
        public static int RefreshLoadedChunkMapTextures(MapController mc)
        {
            if (mc == null) return 0;
            ApplyClearMapRoadColors(mc);

            int refreshed = 0;
            try
            {
                var cdm = ChunkDataManager.instance;
                if (cdm != null && cdm.chunkDataCache != null)
                {
                    var cacheList = new List<ChunkData>(cdm.chunkDataCache.Count);
                    foreach (var kv in cdm.chunkDataCache)
                    {
                        var cd = kv.Value;
                        if (cd != null && !cd.buildingGenInProgress)
                        {
                            cacheList.Add(cd);
                        }
                    }

                    for (int i = 0; i < cacheList.Count; i++)
                    {
                        var cd = cacheList[i];
                        try
                        {
                            var tex = mc.GenerateMapTexture(cd);
                            if (tex != null)
                            {
                                mc.ReplaceChunkTexture(cd.coordinate, tex);
                                refreshed++;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("刷新已加载区块大地图配色时出现轻微异常: " + ex.Message);
            }

            try
            {
                var mini = MinimapPanel._instance;
                if (mini != null && mini.gameObject != null && mini.gameObject.activeInHierarchy)
                {
                    mini.RebindCellTextures();
                    mini.RefreshChunkCells();
                }
            }
            catch { }

            return refreshed;
        }

        // =====================================================================
        // 5. Dual-Layer Protection Against Modded/Vanilla Trees & Ores On Roads
        // =====================================================================
        private static bool ContainsArtificialKeyword(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("Wreck", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Car", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Crate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Box", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Door", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Wall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Sign", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Pole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Bed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Table", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Chair", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Bench", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool ContainsNaturalVegOrOreKeyword(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Vine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Shrub", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Pine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Ironwood", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Spore", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Ore", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("Boulder", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   text.IndexOf("树", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("灌木", StringComparison.Ordinal) >= 0 ||
                   text.IndexOf("矿", StringComparison.Ordinal) >= 0;
        }

        private static bool IsNaturalBlockAttr(TerrainObjectAttr attr)
        {
            if (attr == null || attr.isProductionObject || SafeIsBuildable(attr)) return false;
            if (!attr.destructible || !attr.hasCollision) return false;

            string sp = attr.spriteName ?? "";
            string en = attr.englishName ?? "";
            string cn = attr.chineseName ?? "";
            if (ContainsArtificialKeyword(sp) || ContainsArtificialKeyword(en) || ContainsArtificialKeyword(cn))
                return false;

            if (attr.efficientTool == ToolType.Chop || attr.efficientTool == ToolType.Cut)
                return true;

            return ContainsNaturalVegOrOreKeyword(sp) ||
                   ContainsNaturalVegOrOreKeyword(en) ||
                   ContainsNaturalVegOrOreKeyword(cn);
        }

        private static bool IsNaturalBlockAttrCached(GameController gc, int attrId)
        {
            if (attrId < 0) return false;
            if (_naturalBlockAttrCache.TryGetValue(attrId, out bool cached)) return cached;
            if (gc == null) return false;

            TerrainObjectAttr attr = null;
            try { attr = gc.GetTerrainObjectAttrById(attrId); } catch { }
            if (attr == null) return false;

            bool res = IsNaturalBlockAttr(attr);
            if (_naturalBlockAttrCache.Count > 4096) _naturalBlockAttrCache.Clear();
            _naturalBlockAttrCache[attrId] = res;
            return res;
        }

        private static bool IsRoadBlockingNaturalObstacle(TerrainObjectData tod, GameController gc)
        {
            if (tod == null || tod.isPlayerBuilt) return false;
            int aid = tod.objectAttrId;
            if (aid < 0) return false;

            bool isCustomNatId = (aid >= 889601 && aid <= 889606) || (aid >= 889620 && aid <= 889622);
            if (!isCustomNatId)
            {
                if (!IsNaturalBlockAttrCached(gc, aid))
                {
                    if (aid < 800000) return false;
                    string guid = tod.terrainObejctGUID;
                    if (string.IsNullOrEmpty(guid) || !guid.StartsWith("zind_nat_", StringComparison.OrdinalIgnoreCase))
                        return false;
                }
            }

            if (tod.inventoryData != null || tod.inventoryData2 != null || tod.inventoryData3 != null) return false;
            if (tod.productionData != null || !string.IsNullOrEmpty(tod.productionObjectId) || !string.IsNullOrEmpty(tod.buildSequenceDataId)) return false;
            return true;
        }

        private static bool IsPointOnRoadOrShoulder(MapController mc, float wx, float wy, int pad)
        {
            if (mc == null) return false;
            if (mc.GetRoadIDByPosition(new Vector2(wx, wy)) > 0) return true;
            if (pad <= 0) return false;

            int step = pad >= 2 ? pad / 2 : 0;
            for (int r = pad; r > 0; r = (step > 0 && r > step) ? step : 0)
            {
                if (mc.GetRoadIDByPosition(new Vector2(wx + r, wy)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx - r, wy)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx, wy + r)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx, wy - r)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx + r, wy + r)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx + r, wy - r)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx - r, wy + r)) > 0 ||
                    mc.GetRoadIDByPosition(new Vector2(wx - r, wy - r)) > 0)
                {
                    return true;
                }
                if (step == 0) break;
            }
            return false;
        }

        [HarmonyPatch(
            typeof(GameController),
            nameof(GameController.AddTerrainObject),
            new Type[] { typeof(TerrainObjectData), typeof(Vector3), typeof(bool) })]
        [HarmonyPrefix]
        public static bool OnAddTerrainObjectPrefix(
            GameController __instance,
            TerrainObjectData __0,
            Vector3 __1,
            ref TerrainObject __result)
        {
            try
            {
                if (ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return true;
                if (__instance == null || __0 == null || __0.isPlayerBuilt) return true;
                if (__0.objectAttrId >= 10000 || __0.productionData != null || !string.IsNullOrEmpty(__0.productionObjectId))
                    return true;

                if (!IsRoadBlockingNaturalObstacle(__0, __instance)) return true;

                var mc = MapController.instance;
                if (mc == null) return true;

                int pad = ZedRoadFixPlugin.EnableShoulderClearance != null && ZedRoadFixPlugin.EnableShoulderClearance.Value
                    ? Math.Clamp(ZedRoadFixPlugin.ShoulderExtraClearTiles.Value, 0, 3)
                    : 0;

                if (IsPointOnRoadOrShoulder(mc, __1.x, __1.y, pad))
                {
                    __result = null;
                    return false;
                }
                return true;
            }
            catch
            {
                return true;
            }
        }

        internal static void ClearRoadSurfaceNaturalObstaclesInChunk(ChunkData cd)
        {
            try
            {
                if (cd == null || ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
                if (cd.terrainObjectList == null || cd.terrainObjectList.Count == 0) return;
                if (RoadLegacyAndNemesisBridge.ChunkHasExternalModCampOrStructures(cd)) return;

                int pad = ZedRoadFixPlugin.EnableShoulderClearance != null && ZedRoadFixPlugin.EnableShoulderClearance.Value
                    ? Math.Clamp(ZedRoadFixPlugin.ShoulderExtraClearTiles.Value, 0, 3)
                    : 0;
                if (RoadLegacyAndNemesisBridge.ChunkHasPlayerBuilt(cd))
                {
                    pad = 0;
                }

                const string NatPassPropKey = "zrf_nat_v2";
                string targetTag = "p" + pad;
                if (string.Equals(cd.GetProperty(NatPassPropKey), targetTag, StringComparison.Ordinal))
                    return;

                var mc = MapController.instance;
                var gc = GameController.instance;
                if (mc == null || gc == null) return;

                int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                var list = cd.terrainObjectList;
                int removed = 0;

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var tod = list[i];
                    if (!IsRoadBlockingNaturalObstacle(tod, gc)) continue;

                    Vector2 localPos = GetTodLocalPos(tod);
                    int ilx = Mathf.RoundToInt(localPos.x);
                    int ily = Mathf.RoundToInt(localPos.y);
                    if (cd.GetBuildingTileByLocalCoordinate(new Vector2Int(ilx, ily)) != null)
                        continue;

                    float wx = cd.coordinateX * chunkW + localPos.x + 0.5f;
                    float wy = cd.coordinateY * chunkH + localPos.y + 0.5f;
                    if (!IsPointOnRoadOrShoulder(mc, wx, wy, pad)) continue;

                    list.RemoveAt(i);
                    removed++;
                }

                cd.SetProperty(NatPassPropKey, targetTag);
                if (removed > 0)
                {
                    cd.pendingSaveFlag = true;
                    ZedRoadFixPlugin.LogInfo($"已清理区块 ({cd.coordinateX},{cd.coordinateY}) 占路有碰撞野生树/矿 x{removed}");
                    // Runs in BasicChunk.Init before TerrainObjects instantiate or stamp navigation, so never nuke the 1.4M-cell BaseGrid here.
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("区块路面野生树/矿清理跳过: " + ex.Message);
            }
        }

        // =====================================================================
        // 6. Road Mid-Lane Telegraph Poles & Crossing Road Fences Clearance
        // =====================================================================
        internal static bool IsRoadTelegraphPoleAttr(TerrainObjectAttr attr)
        {
            if (attr == null || attr.isProductionObject || SafeIsBuildable(attr)) return false;
            if (attr.id == 94) return true;
            try
            {
                var mc = MapController.instance;
                if (mc != null && mc.roadTelegraphPoleAttr != null && mc.roadTelegraphPoleAttr.id == attr.id)
                    return true;
            }
            catch { }

            string sp = attr.spriteName ?? "";
            string en = attr.englishName ?? "";
            string cn = attr.chineseName ?? "";
            return sp.IndexOf("TelegraphPole", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   sp.IndexOf("RoadTelegraph", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   en.IndexOf("Telegraph", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   cn.IndexOf("道路电线杆", StringComparison.Ordinal) >= 0;
        }

        private static bool IsRoadTelegraphPoleAttrCached(GameController gc, int attrId)
        {
            if (attrId < 0) return false;
            if (_roadPoleAttrCache.TryGetValue(attrId, out bool cached)) return cached;
            if (gc == null) return false;

            TerrainObjectAttr attr = null;
            try { attr = gc.GetTerrainObjectAttrById(attrId); } catch { }
            if (attr == null) return false;

            bool res = IsRoadTelegraphPoleAttr(attr);
            if (_roadPoleAttrCache.Count > 4096) _roadPoleAttrCache.Clear();
            _roadPoleAttrCache[attrId] = res;
            return res;
        }

        internal static bool IsRoadFenceAttr(TerrainObjectAttr attr)
        {
            if (attr == null || attr.isProductionObject || SafeIsBuildable(attr)) return false;
            if (attr.id == 410) return true;

            string sp = attr.spriteName ?? "";
            string en = attr.englishName ?? "";
            string cn = attr.chineseName ?? "";
            return sp.IndexOf("RoadFence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   en.IndexOf("Road Fence", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   cn.IndexOf("道路围栏", StringComparison.Ordinal) >= 0;
        }

        private static bool IsRoadFenceAttrCached(GameController gc, int attrId)
        {
            if (attrId < 0) return false;
            if (_roadFenceAttrCache.TryGetValue(attrId, out bool cached)) return cached;
            if (gc == null) return false;

            TerrainObjectAttr attr = null;
            try { attr = gc.GetTerrainObjectAttrById(attrId); } catch { }
            if (attr == null) return false;

            bool res = IsRoadFenceAttr(attr);
            if (_roadFenceAttrCache.Count > 4096) _roadFenceAttrCache.Clear();
            _roadFenceAttrCache[attrId] = res;
            return res;
        }

        internal static void ClearRoadMidPolesAndFencesInChunk(ChunkData cd)
        {
            try
            {
                if (cd == null || ZedRoadFixPlugin.EnableRoadFix == null || !ZedRoadFixPlugin.EnableRoadFix.Value) return;
                if (cd.terrainObjectList == null || cd.terrainObjectList.Count == 0) return;
                if (RoadLegacyAndNemesisBridge.ChunkHasExternalModCampOrStructures(cd)) return;

                const string PolePassPropKey = "zrf_pole_v1";
                const string TargetTag = "1";
                if (string.Equals(cd.GetProperty(PolePassPropKey), TargetTag, StringComparison.Ordinal))
                    return;

                if (RoadLegacyAndNemesisBridge.ChunkHasExternalModCampOrStructures(cd))
                {
                    cd.SetProperty(PolePassPropKey, TargetTag);
                    return;
                }

                var mc = MapController.instance;
                var gc = GameController.instance;
                if (mc == null || gc == null) return;

                int chunkW = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                int chunkH = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                int halfW = chunkW / 2;
                int halfH = chunkH / 2;
                var list = cd.terrainObjectList;

                int movedPoles = 0;
                int removedPoles = 0;
                int removedFences = 0;
                bool modified = false;

                int[] dirX = { 1, -1, 0, 0, 1, -1, 1, -1 };
                int[] dirY = { 0, 0, 1, -1, 1, -1, -1, 1 };

                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var tod = list[i];
                    if (tod == null || tod.isPlayerBuilt || tod.objectAttrId < 0) continue;

                    bool isPole = IsRoadTelegraphPoleAttrCached(gc, tod.objectAttrId);
                    bool isFence = !isPole && IsRoadFenceAttrCached(gc, tod.objectAttrId);
                    if (!isPole && !isFence) continue;

                    if (tod.inventoryData != null || tod.inventoryData2 != null || tod.inventoryData3 != null) continue;
                    if (tod.productionData != null || !string.IsNullOrEmpty(tod.productionObjectId) || !string.IsNullOrEmpty(tod.buildSequenceDataId)) continue;

                    Vector2 localPos = GetTodLocalPos(tod);
                    int ilx = Mathf.RoundToInt(localPos.x);
                    int ily = Mathf.RoundToInt(localPos.y);
                    if (cd.GetBuildingTileByLocalCoordinate(new Vector2Int(ilx, ily)) != null) continue;

                    float wx = cd.coordinateX * chunkW + localPos.x + 0.5f;
                    float wy = cd.coordinateY * chunkH + localPos.y + 0.5f;
                    if (mc.GetRoadIDByPosition(new Vector2(wx, wy)) == 0) continue;

                    if (isPole)
                    {
                        int roadNbrs = 0;
                        if (mc.GetRoadIDByPosition(new Vector2(wx + 1.2f, wy)) > 0) roadNbrs++;
                        if (mc.GetRoadIDByPosition(new Vector2(wx - 1.2f, wy)) > 0) roadNbrs++;
                        if (mc.GetRoadIDByPosition(new Vector2(wx, wy + 1.2f)) > 0) roadNbrs++;
                        if (mc.GetRoadIDByPosition(new Vector2(wx, wy - 1.2f)) > 0) roadNbrs++;
                        if (roadNbrs < 2) continue;

                        bool moved = false;
                        for (int dist = 2; dist <= 7 && !moved; dist++)
                        {
                            for (int di = 0; di < dirX.Length; di++)
                            {
                                int nlx = ilx + dirX[di] * dist;
                                int nly = ily + dirY[di] * dist;
                                if (nlx < -halfW + 2 || nlx > halfW - 1 || nly < -halfH + 2 || nly > halfH - 1) continue;
                                if (cd.GetBuildingTileByLocalCoordinate(new Vector2Int(nlx, nly)) != null) continue;

                                float nwx = cd.coordinateX * chunkW + nlx;
                                float nwy = cd.coordinateY * chunkH + nly;
                                if (IsNonRoadShoulderSpot(mc, nwx, nwy))
                                {
                                    SetTodLocalPos(tod, nlx, nly);
                                    moved = true;
                                    movedPoles++;
                                    modified = true;
                                    break;
                                }
                            }
                        }

                        if (!moved)
                        {
                            list.RemoveAt(i);
                            removedPoles++;
                            modified = true;
                        }
                    }
                    else
                    {
                        // Only remove road fences embedded deep inside the road lane (depth >= 2), preserving roadside edge fences
                        bool deepInsideRoad =
                            mc.GetRoadIDByPosition(new Vector2(wx + 1.5f, wy)) > 0 &&
                            mc.GetRoadIDByPosition(new Vector2(wx - 1.5f, wy)) > 0 &&
                            mc.GetRoadIDByPosition(new Vector2(wx, wy + 1.5f)) > 0 &&
                            mc.GetRoadIDByPosition(new Vector2(wx, wy - 1.5f)) > 0;
                        if (!deepInsideRoad) continue;

                        list.RemoveAt(i);
                        removedFences++;
                        modified = true;
                    }
                }

                cd.SetProperty(PolePassPropKey, TargetTag);
                if (modified)
                {
                    cd.pendingSaveFlag = true;
                    ZedRoadFixPlugin.LogInfo(
                        $"已清理区块 ({cd.coordinateX},{cd.coordinateY}) 占路电线杆/路中围栏: 挪移电线杆 {movedPoles} / 清除电线杆 {removedPoles} / 清除路中围栏 {removedFences}");
                    if (IsChunkAlreadyStampedInStreetLayer(cd))
                    {
                        RoadAutopilotPatches.InvalidateRouteGridSafe();
                    }
                }
            }
            catch (Exception ex)
            {
                ZedRoadFixPlugin.LogWarn("区块占路电线杆/围栏清理跳过: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(MapController), nameof(MapController.GenerateChunk_Road))]
        [HarmonyPostfix]
        public static void OnGenerateChunkRoadPostfix(ChunkData __0)
        {
            ClearRoadMidPolesAndFencesInChunk(__0);
        }
    }
}
