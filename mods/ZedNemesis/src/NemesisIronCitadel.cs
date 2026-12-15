using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.InteropTypes;
using UnityEngine;

namespace ZedNemesis
{
    internal enum CitadelSiteKind
    {
        Outpost1x1 = 0,
        CitadelHq2x2 = 1,
    }

    internal enum TacticalPropKind
    {
        Watchtower = 0,
        Sandbag = 1,
        FuelBarrel = 2,
        Hedgehog = 3,
        RadarTower = 4,
        AmmoStack = 5,
        WallHorizontal = 6,
        WallVertical = 7,
        WallCorner = 8,
        WallGatePillar = 9,
    }

    internal sealed class SearchlightAnchor
    {
        public string Id;
        public Vector2 WorldPos;
        public float BaseAngleDeg;
        public float SweepHalfDeg;
        public float SweepSpeed;
        public float Phase;
        public bool Destroyed;
    }

    internal sealed class TacticalPropAnchor
    {
        public string Id;
        public TacticalPropKind Kind;
        public Vector2 WorldPos;
        public bool Horizontal;
        public int SpanTiles = 2;
        public float MaxHp;
        public float Hp;
        public bool Destroyed;
        public bool Burning;
        public float BurnTimer;
    }

    internal sealed class GarrisonPostSpec
    {
        public string RoleId;
        public SquadTacticalSlot Slot;
        public Vector2 GuardWorldPos;
        public Vector2 PatrolCenterPos;
        public float PatrolRadius;
        public bool IsBossPost;
        public bool IsDogTrainerPost;
        public string TrainingZoneId;
    }

    internal sealed class DogTrainingZoneAnchor
    {
        public string ZoneId;
        public Vector2 TrainerWorldPos;
        public Vector2 TargetWorldPos;
        public List<Vector2> WaypointsWorld = new List<Vector2>();
        public int DogCount = 2;
    }

    internal sealed class IronCitadelSite
    {
        public string SiteId;
        public string DisplayName;
        public string PlanKey;
        public bool IsSecondIsland;
        public CitadelSiteKind Kind;
        public Vector2Int OriginChunk;
        public int WidthChunks;
        public int HeightChunks;
        public int Seed;
        public int GateSide; // 0=South, 1=North, 2=West, 3=East
        public int BuiltChunkMask;
        public bool AbortedByPlayerBase;
        public bool PowerCut;
        public bool BossDefeated;
        public Vector2 PowerGenWorldPos;
        public string PowerGenGuid;
        public List<Vector2> VaultWorldPositions = new List<Vector2>();
        public List<string> VaultGuids = new List<string>();
        public List<SearchlightAnchor> Searchlights = new List<SearchlightAnchor>();
        public List<TacticalPropAnchor> TacticalProps = new List<TacticalPropAnchor>();
        public List<Vector2> CoverPoints = new List<Vector2>();
        public List<GarrisonPostSpec> GarrisonPosts = new List<GarrisonPostSpec>();
        public List<DogTrainingZoneAnchor> DogTrainingZones = new List<DogTrainingZoneAnchor>();

        // Runtime volatile states
        public bool AlarmActive;
        public float AlarmExpireTime;
        public float SecuritySuppressedUntil;
        public bool GarrisonSpawned;
        public bool BossSpawnedThisVisit;
        public bool WildZombiesSweptThisVisit;
        public float VanillaSweepCooldown;
        public float GarrisonCooldown;
        internal readonly HashSet<string> DeadWatchtowerSniperIds = new HashSet<string>(StringComparer.Ordinal);
        internal CitadelLayoutPlan CachedLayout;

        internal bool IsSecuritySuppressed() => Time.time < SecuritySuppressedUntil;

        internal CitadelLayoutPlan EnsureLayout(int cw = 96, int ch = 96)
        {
            if (CachedLayout == null || CachedLayout.Seed != Seed || CachedLayout.GateSide != GateSide)
            {
                CachedLayout = CitadelOrganicLayout.Generate(
                    SiteId, Kind == CitadelSiteKind.CitadelHq2x2, Seed, GateSide, cw, ch, CitadelStyleProfile.IronOrderMilitary);
            }
            return CachedLayout;
        }

        public Vector2 GetOriginWorldMin(int cw = 96, int ch = 96)
        {
            return new Vector2(OriginChunk.x * cw - cw * 0.5f, OriginChunk.y * ch - ch * 0.5f);
        }

        public Vector2 GetWorldCenter()
        {
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            Vector2 oMin = GetOriginWorldMin(cw, ch);
            return new Vector2(
                oMin.x + WidthChunks * cw * 0.5f,
                oMin.y + HeightChunks * ch * 0.5f);
        }

        public float GetPerimeterRadius()
        {
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            return Kind == CitadelSiteKind.CitadelHq2x2 ? cw * 1.15f : cw * 0.65f;
        }

        public bool ContainsChunk(Vector2Int c)
        {
            return c.x >= OriginChunk.x && c.x < OriginChunk.x + WidthChunks &&
                   c.y >= OriginChunk.y && c.y < OriginChunk.y + HeightChunks;
        }

        public int GetSubChunkIndex(Vector2Int c)
        {
            if (!ContainsChunk(c)) return -1;
            return (c.y - OriginChunk.y) * WidthChunks + (c.x - OriginChunk.x);
        }

        public bool ContainsWorldPos(Vector2 pos, float margin)
        {
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            Vector2 oMin = GetOriginWorldMin(cw, ch);
            float minX = oMin.x - margin;
            float minY = oMin.y - margin;
            float maxX = oMin.x + WidthChunks * cw + margin;
            float maxY = oMin.y + HeightChunks * ch + margin;
            return pos.x >= minX && pos.x <= maxX && pos.y >= minY && pos.y <= maxY;
        }

        public bool IsWorldPosInsideCompoundYard(Vector2 pos)
        {
            if (AbortedByPlayerBase || !ContainsWorldPos(pos, -0.5f)) return false;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = EnsureLayout(cw, ch);
            if (layout == null || layout.YardMask == null) return false;

            Vector2 oMin = GetOriginWorldMin(cw, ch);
            int totalW = cw * Mathf.Max(1, WidthChunks);
            int totalH = ch * Mathf.Max(1, HeightChunks);
            int gx = Mathf.FloorToInt(pos.x - oMin.x);
            int gy = Mathf.FloorToInt(pos.y - oMin.y);
            if (gx < 0 || gx >= totalW || gy < 0 || gy >= totalH) return false;

            if (layout.YardMask[gx, gy]) return true;
            if (layout.RoadMask != null && layout.RoadMask[gx, gy])
            {
                bool enclosedHoriz = gx >= 4 && gx + 4 < totalW && layout.YardMask[gx - 4, gy] && layout.YardMask[gx + 4, gy];
                bool enclosedVert = gy >= 4 && gy + 4 < totalH && layout.YardMask[gx, gy - 4] && layout.YardMask[gx, gy + 4];
                if (enclosedHoriz || enclosedVert) return true;
            }
            return false;
        }

        public bool ContainsZombieNoSpawnWorldPos(Vector2 pos)
        {
            if (AbortedByPlayerBase) return false;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = EnsureLayout(cw, ch);
            if (layout == null || layout.NoZombieMask == null) return false;

            int noZomR = Math.Max(8, layout.Style != null ? layout.Style.NoZombieBufferTiles : 8);
            if (!ContainsWorldPos(pos, noZomR + 1.0f)) return false;

            Vector2 oMin = GetOriginWorldMin(cw, ch);
            int totalW = layout.FullW;
            int totalH = layout.FullH;
            int gx = Mathf.FloorToInt(pos.x - oMin.x);
            int gy = Mathf.FloorToInt(pos.y - oMin.y);

            if (gx >= 0 && gx < totalW && gy >= 0 && gy < totalH)
                return layout.NoZombieMask[gx, gy];

            int outDist = Math.Max(
                Math.Max(gx < 0 ? -gx : 0, gx >= totalW ? gx - totalW + 1 : 0),
                Math.Max(gy < 0 ? -gy : 0, gy >= totalH ? gy - totalH + 1 : 0));
            if (outDist > noZomR) return false;

            int cx = Math.Clamp(gx, 0, totalW - 1);
            int cy = Math.Clamp(gy, 0, totalH - 1);
            int rem = noZomR - outDist;
            int x0 = Math.Max(0, cx - rem);
            int x1 = Math.Min(totalW - 1, cx + rem);
            int y0 = Math.Max(0, cy - rem);
            int y1 = Math.Min(totalH - 1, cy + rem);
            for (int yy = y0; yy <= y1; yy++)
            {
                for (int xx = x0; xx <= x1; xx++)
                {
                    if (layout.YardMask[xx, yy] || (layout.WallMask != null && layout.WallMask[xx, yy]))
                        return true;
                }
            }
            return false;
        }

        public bool ContainsCleanGrassBanTile(Vector2Int worldTile)
        {
            if (AbortedByPlayerBase) return false;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = EnsureLayout(cw, ch);
            if (layout == null || layout.CleanGroundMask == null) return false;

            int minWx = OriginChunk.x * cw - cw / 2;
            int minWy = OriginChunk.y * ch - ch / 2;
            int gx = worldTile.x - minWx;
            int gy = worldTile.y - minWy;
            if (gx < 0 || gx >= layout.FullW || gy < 0 || gy >= layout.FullH) return false;
            return layout.CleanGroundMask[gx, gy];
        }
    }

    internal static class NemesisIronCitadel
    {
        private const string PROP_CITADEL_BUILT = "xiyue.nemesis.citadel_built";
        private const string PROP_CITADEL_REV = "xiyue.nemesis.citadel_rev";
        private const string PROP_CITADEL_SITE_ID = "xiyue.nemesis.site_id";
        private const string PROP_ZIND_POPULATED = "zind_pop_v1";
        private const string CURRENT_CITADEL_REV = "15";
        private const int CURRENT_PLAN_VERSION = 8;

        internal static readonly List<IronCitadelSite> CurrentSites = new List<IronCitadelSite>();
        private static string _loadedPlanKey = string.Empty;
        private static int _loadedPlanVersion;
        private static string _lastRoadLinkedPlanKey = string.Empty;
        private static readonly HashSet<Vector2Int> _buildingGuard = new HashSet<Vector2Int>();
        private static readonly HashSet<Vector2Int> _verifiedBuiltChunks = new HashSet<Vector2Int>();
        private static readonly Dictionary<Vector2Int, float> _failedBuildCooldownUntil = new Dictionary<Vector2Int, float>();
        private static readonly HashSet<Vector2Int> _pendingCleanupChunks = new HashSet<Vector2Int>();
        private static readonly HashSet<Vector2Int> _recentlyRestoredChunks = new HashSet<Vector2Int>();
        private static readonly HashSet<Vector2Int> _recentlyUpgradedChunks = new HashSet<Vector2Int>();
        private const float BUILD_FAIL_COOLDOWN_SECONDS = 60f;

        // Dynamically resolved vanilla asset IDs (never blindly hardcoded)
        private static bool _terrainIdsResolved;
        private static int _wallAttrId = -1;
        private static int _vaultCrateAttrId = -1;
        private static int _ammoCrateAttrId = -1;
        private static int _powerGenAttrId = -1;
        private static int _barricadeAttrId = -1;
        private static int _militaryLockerAttrId = -1;
        private static int _medBoxAttrId = -1;
        private static int _toolBoxAttrId = -1;
        private static int _bedAttrId = -1;
        private static int _deskAttrId = -1;
        private static int _shelfAttrId = -1;

        internal static string GetCurrentPlanKey() => _loadedPlanKey;

        internal static void ResetSession()
        {
            NemesisVoxelFortressBuilder.ClearAll();
            NemesisVoxelStyleEngine.OnWorldUnloaded();
            NemesisInteriorContainers.FlushAndReset();
            NemesisCitadelBuildings.ClearAll();
            CurrentSites.Clear();
            _loadedPlanKey = string.Empty;
            _loadedPlanVersion = 0;
            _lastRoadLinkedPlanKey = string.Empty;
            _buildingGuard.Clear();
            _verifiedBuiltChunks.Clear();
            _failedBuildCooldownUntil.Clear();
            _pendingCleanupChunks.Clear();
            _recentlyRestoredChunks.Clear();
            _recentlyUpgradedChunks.Clear();
        }

        internal static void OnMapDataLoaded()
        {
            try
            {
                NemesisCitadelBuildings.ClearAll();
                var gc = GameController.instance;
                if (gc != null) EnsureWorldPlan(gc);
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] OnMapDataLoaded warning: " + ex.Message);
            }
        }

        internal static void OnBeforeBuildRoadCenterIndex(MapController mc)
        {
            try
            {
                var gc = GameController.instance;
                if (gc == null || gc.gameData == null || gc.gameData.mapData == null) return;
                EnsureWorldPlan(gc);
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] OnBeforeBuildRoadCenterIndex warning: " + ex.Message);
            }
        }

        private static string ComputePlanKey(GameController gc)
        {
            var gd = gc != null ? gc.gameData : null;
            var md = gd != null ? gd.mapData : null;
            if (gd == null || md == null || string.IsNullOrEmpty(md.mapId)) return string.Empty;
            string safe = MakeSafeFileName(md.mapId);
            return safe + (gd.isOnSecondIsland ? "_i2" : "_i1");
        }

        private static string MakeSafeFileName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "default";
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                    (ch >= '0' && ch <= '9') || ch == '_' || ch == '-')
                {
                    sb.Append(ch);
                }
                else
                {
                    sb.Append('_');
                }
            }
            return sb.ToString();
        }

        private static string GetPlanFilePath(string planKey)
        {
            string modDir = !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory)
                ? ZedNemesisPlugin.ModDirectory
                : ".";
            return Path.Combine(modDir, "world_plans", planKey + ".json");
        }

        internal static void EnsureWorldPlan(GameController gc)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return;
            if (gc == null || gc.gameData == null || gc.gameData.mapData == null) return;

            string key = ComputePlanKey(gc);
            if (string.IsNullOrEmpty(key)) return;
            if (_loadedPlanKey == key && CurrentSites.Count > 0)
            {
                NemesisInteriorContainers.EnsureLoaded(key);
                if (_loadedPlanVersion < CURRENT_PLAN_VERSION)
                {
                    _loadedPlanVersion = CURRENT_PLAN_VERSION;
                    SaveWorldPlan();
                }
                return;
            }

            _loadedPlanKey = key;
            NemesisInteriorContainers.EnsureLoaded(key);
            NemesisVoxelStyleEngine.LoadWorldLedger(key);
            CurrentSites.Clear();
            _loadedPlanVersion = 0;
            _pendingCleanupChunks.Clear();
            string path = GetPlanFilePath(key);
            if (File.Exists(path) && LoadPlanFromDisk(path, key))
            {
                bool relocated = gc.gameData.isOnSecondIsland && TryRelocateConflictingSecondIslandSites(gc, key);
                if (!relocated && _loadedPlanVersion < CURRENT_PLAN_VERSION)
                {
                    _loadedPlanVersion = CURRENT_PLAN_VERSION;
                    SaveWorldPlan();
                    ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 已保留原坐标并将基地规划平滑升级至 v{CURRENT_PLAN_VERSION} 正交军事防爆墙与禁刷体系 ({key})。");
                }
                return;
            }

            CurrentSites.Clear();
            GenerateWorldPlan(gc, key);
            _loadedPlanVersion = CURRENT_PLAN_VERSION;
            SaveWorldPlan();
        }

        internal static bool IsWorldTileGrassBanned(Vector2Int worldTile)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return false;
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var s = CurrentSites[i];
                if (s != null && s.ContainsCleanGrassBanTile(worldTile)) return true;
            }
            return false;
        }

        internal static bool IsChunkOwnedByCitadel(Vector2Int coord)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return false;
            var site = FindSiteContainingChunk(coord);
            return site != null && !site.AbortedByPlayerBase;
        }

        internal static bool IsWorldPosInAnyCitadelNoVanillaZone(Vector2 worldPos)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return false;
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var s = CurrentSites[i];
                if (s == null || s.AbortedByPlayerBase) continue;
                if (s.ContainsWorldPos(worldPos, 12f) || s.ContainsZombieNoSpawnWorldPos(worldPos))
                    return true;
            }
            return false;
        }

        internal static bool IsWorldPosInZombieNoSpawnZone(Vector2 worldPos)
        {
            return IsWorldPosInAnyCitadelNoVanillaZone(worldPos);
        }

        private static void CollectMapChunkBounds(MapData md, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = int.MaxValue;
            maxX = int.MinValue;
            minY = int.MaxValue;
            maxY = int.MinValue;
            if (md != null && md.simpleChunkDataList != null)
            {
                var list = md.simpleChunkDataList;
                for (int i = 0; i < list.Count; i++)
                {
                    var scd = list[i];
                    if (scd == null) continue;
                    if (scd.coordinateX < minX) minX = scd.coordinateX;
                    if (scd.coordinateX > maxX) maxX = scd.coordinateX;
                    if (scd.coordinateY < minY) minY = scd.coordinateY;
                    if (scd.coordinateY > maxY) maxY = scd.coordinateY;
                }
            }
            if (minX > maxX)
            {
                int mapW = MapController.mapSizeX > 0 ? MapController.mapSizeX : 64;
                int mapH = MapController.mapSizeY > 0 ? MapController.mapSizeY : 40;
                minX = -(mapW / 2);
                maxX = minX + mapW - 1;
                minY = -(mapH / 2);
                maxY = minY + mapH - 1;
            }
        }

        private static List<Vector2> CollectRoadGuideWorldPoints(MapData md, MapController mc)
        {
            var pts = new List<Vector2>(256);
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;

            try
            {
                if (mc != null && mc.mainRoadCenterLists != null && mc.mainRoadCenterLists.Count > 0)
                {
                    var lists = mc.mainRoadCenterLists;
                    for (int i = 0; i < lists.Count; i++)
                    {
                        var line = lists[i];
                        if (line == null || line.Count == 0) continue;
                        int step = Math.Max(1, line.Count / 6);
                        for (int j = 0; j < line.Count; j += step)
                        {
                            pts.Add(mc.RoadIndexToWorld(line[j]));
                        }
                        pts.Add(mc.RoadIndexToWorld(line[line.Count - 1]));
                    }
                    if (pts.Count > 0) return pts;
                }
            }
            catch { }

            try
            {
                if (md != null && md.simpleChunkDataList != null && md.roadEdgeList != null && md.roadEdgeList.Count > 0)
                {
                    var idToWorld = new Dictionary<int, Vector2>(md.simpleChunkDataList.Count);
                    for (int i = 0; i < md.simpleChunkDataList.Count; i++)
                    {
                        var scd = md.simpleChunkDataList[i];
                        if (scd == null) continue;
                        idToWorld[scd.chunkDataId] = new Vector2(scd.coordinateX * cw, scd.coordinateY * ch);
                    }
                    for (int i = 0; i < md.roadEdgeList.Count; i++)
                    {
                        var e = md.roadEdgeList[i];
                        bool hasA = idToWorld.TryGetValue(e.chunkAId, out var wa);
                        bool hasB = idToWorld.TryGetValue(e.chunkBId, out var wb);
                        if (hasA && hasB)
                        {
                            pts.Add(wa);
                            pts.Add((wa + wb) * 0.5f);
                            pts.Add(wb);
                        }
                        else if (hasA) pts.Add(wa);
                        else if (hasB) pts.Add(wb);
                    }
                }
            }
            catch { }

            if (pts.Count == 0 && md != null && md.simpleChunkDataList != null)
            {
                for (int i = 0; i < md.simpleChunkDataList.Count; i++)
                {
                    var scd = md.simpleChunkDataList[i];
                    if (scd == null) continue;
                    var ct = scd.chunkType;
                    if (ct != ChunkType.Field && ct != ChunkType.Edge && ct != ChunkType.Ocean && ct != ChunkType.Lake &&
                        ct != ChunkType.CargoShip_Front && ct != ChunkType.CargoShip_Middle && ct != ChunkType.CargoShip_Back)
                    {
                        pts.Add(new Vector2(scd.coordinateX * cw, scd.coordinateY * ch));
                    }
                }
            }
            return pts;
        }

        private static float DistanceToNearestRoadGuide(Vector2 worldPos, List<Vector2> roadPts)
        {
            if (roadPts == null || roadPts.Count == 0) return 9999f;
            float bestD2 = float.MaxValue;
            for (int i = 0; i < roadPts.Count; i++)
            {
                float d2 = (roadPts[i] - worldPos).sqrMagnitude;
                if (d2 < bestD2) bestD2 = d2;
            }
            return Mathf.Sqrt(bestD2);
        }

        private static int ChooseBestGateSideTowardRoad(
            Vector2Int origin, int spanChunks, int cw, int ch,
            Dictionary<Vector2Int, SimpleChunkData> lookup, List<Vector2> roadPts, System.Random rng)
        {
            if (roadPts == null || roadPts.Count == 0) return rng != null ? rng.Next(0, 4) : 0;

            float ox = origin.x * cw - cw * 0.5f;
            float oy = origin.y * ch - ch * 0.5f;
            float fullW = spanChunks * cw;
            float fullH = spanChunks * ch;
            Vector2[] sideTargets =
            {
                new Vector2(ox + fullW * 0.5f, oy - 6f),         // 0=South
                new Vector2(ox + fullW * 0.5f, oy + fullH + 6f), // 1=North
                new Vector2(ox - 6f, oy + fullH * 0.5f),         // 2=West
                new Vector2(ox + fullW + 6f, oy + fullH * 0.5f)  // 3=East
            };
            Vector2Int[] adjOffsets =
            {
                new Vector2Int(origin.x, origin.y - 1),
                new Vector2Int(origin.x, origin.y + spanChunks),
                new Vector2Int(origin.x - 1, origin.y),
                new Vector2Int(origin.x + spanChunks, origin.y)
            };

            int bestSide = 0;
            float bestScore = float.MaxValue;
            for (int s = 0; s < 4; s++)
            {
                float d = DistanceToNearestRoadGuide(sideTargets[s], roadPts);
                if (lookup != null && lookup.TryGetValue(adjOffsets[s], out var adjScd) && adjScd != null)
                {
                    if (adjScd.chunkType == ChunkType.Ocean || adjScd.chunkType == ChunkType.Lake || adjScd.chunkType == ChunkType.Edge)
                        d += 350f;
                }
                if (d < bestScore)
                {
                    bestScore = d;
                    bestSide = s;
                }
            }
            return bestSide;
        }

        private static void GenerateWorldPlan(GameController gc, string planKey)
        {
            var gd = gc.gameData;
            var md = gd.mapData;
            bool isSecondIsland = gd.isOnSecondIsland;
            int seed = !string.IsNullOrEmpty(md.mapId) ? md.mapId.GetHashCode() : 20261122;
            seed ^= isSecondIsland ? 0x51A2B3C4 : 0x13572468;
            var rng = new System.Random(seed);

            var simpleList = md.simpleChunkDataList;
            if (simpleList == null || simpleList.Count == 0) return;

            CollectMapChunkBounds(md, out int minCx, out int maxCx, out int minCy, out int maxCy);
            int safeMinX = minCx + 3;
            int safeMaxX = maxCx - 3;
            int safeMinY = minCy + 3;
            int safeMaxY = maxCy - 3;

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var roadPts = CollectRoadGuideWorldPoints(md, MapController.instance);

            Vector2Int bornCoord = new Vector2Int((minCx + maxCx) / 2, (minCy + maxCy) / 2);
            var lookup = new Dictionary<Vector2Int, SimpleChunkData>(simpleList.Count);
            for (int i = 0; i < simpleList.Count; i++)
            {
                var scd = simpleList[i];
                if (scd == null) continue;
                var c = new Vector2Int(scd.coordinateX, scd.coordinateY);
                lookup[c] = scd;
                if (scd.chunkType == ChunkType.Born) bornCoord = c;
            }

            if (isSecondIsland)
            {
                // Island 2: strictly ONE unique 2x2 Citadel HQ per playthrough across ALL 4 quadrants,
                // strictly avoiding rails, stations, tunnels, vanilla landmarks, lakes, and radiation zones
                if (TrySelectSecondIslandHqOrigin(
                    lookup, safeMinX, safeMaxX, safeMinY, safeMaxY,
                    minCx, maxCx, minCy, maxCy,
                    bornCoord, cw, ch, roadPts, rng, md.mapId,
                    out var bestOrigin, out int usedTier))
                {
                    int gateSide = ChooseBestGateSideTowardRoad(bestOrigin, 2, cw, ch, lookup, roadPts, rng);
                    var hq = CreateSiteModel(
                        "iron_citadel_hq",
                        "钢铁秩序·铁幕总司令部 (2x2)",
                        planKey,
                        true,
                        CitadelSiteKind.CitadelHq2x2,
                        bestOrigin,
                        seed ^ 0x7711,
                        gateSide);
                    CurrentSites.Add(hq);
                    ZedNemesisPlugin.LogSource?.LogInfo(
                        $"[ZedNemesis] 二岛 2x2 总司令部已选址于 {bestOrigin} (Tier {usedTier}, 已避开铁路/地标/隧道/辐射带) ({planKey})。");
                }
                else
                {
                    ZedNemesisPlugin.LogSource?.LogWarning(
                        $"[ZedNemesis] 二岛未能找到符合无铁路/地标约束的 2x2 司令部坐标 ({planKey})。");
                }
            }
            else
            {
                // Island 1: 2~3 randomized 1x1 Outposts distributed across ALL 4 map quadrants & near roads
                var scoredCandidates = new List<(Vector2Int Coord, int Score)>();
                for (int i = 0; i < simpleList.Count; i++)
                {
                    var scd = simpleList[i];
                    if (scd == null) continue;
                    int x = scd.coordinateX;
                    int y = scd.coordinateY;
                    if (x < safeMinX || x > safeMaxX || y < safeMinY || y > safeMaxY) continue;
                    var c = new Vector2Int(x, y);
                    if (Chebyshev(c, bornCoord) < 4) continue;
                    if (!IsChunkEligible(scd, out bool pref)) continue;

                    Vector2 wc = new Vector2(x * cw, y * ch);
                    float rChunks = DistanceToNearestRoadGuide(wc, roadPts) / cw;
                    int sc = pref ? 45 : 15;
                    if (rChunks >= 0.7f && rChunks <= 3.8f) sc += 40;
                    else if (rChunks <= 6.5f) sc += 18;
                    else sc -= 12;
                    sc += rng.Next(0, 26);
                    scoredCandidates.Add((c, sc));
                }

                scoredCandidates.Sort((a, b) => b.Score.CompareTo(a.Score));

                int desiredCount = ZedNemesisPlugin.CfgIronOutpostCount != null
                    ? Mathf.Clamp(ZedNemesisPlugin.CfgIronOutpostCount.Value, 1, 4)
                    : 3;

                var chosen = new List<Vector2Int>();
                // First pass encourages quadrant diversity
                var usedQuadrants = new HashSet<int>();
                for (int pass = 0; pass < 2 && chosen.Count < desiredCount; pass++)
                {
                    for (int i = 0; i < scoredCandidates.Count && chosen.Count < desiredCount; i++)
                    {
                        var cand = scoredCandidates[i].Coord;
                        if (chosen.Contains(cand)) continue;
                        int q = (cand.x >= 0 ? 1 : 0) | (cand.y >= 0 ? 2 : 0);
                        if (pass == 0 && usedQuadrants.Contains(q)) continue;

                        bool farEnough = true;
                        for (int k = 0; k < chosen.Count; k++)
                        {
                            if (Chebyshev(cand, chosen[k]) < 7)
                            {
                                farEnough = false;
                                break;
                            }
                        }
                        if (!farEnough) continue;
                        chosen.Add(cand);
                        usedQuadrants.Add(q);
                    }
                }

                for (int i = 0; i < chosen.Count; i++)
                {
                    int gateSide = ChooseBestGateSideTowardRoad(chosen[i], 1, cw, ch, lookup, roadPts, rng);
                    var site = CreateSiteModel(
                        "iron_outpost_" + (i + 1),
                        "钢铁秩序·铁幕前哨 #" + (i + 1),
                        planKey,
                        false,
                        CitadelSiteKind.Outpost1x1,
                        chosen[i],
                        seed + (i + 1) * 9973,
                        gateSide);
                    CurrentSites.Add(site);
                }
            }

            if (CurrentSites.Count > 0)
            {
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 本岛全四象限规划了 {CurrentSites.Count} 座钢铁秩序随机基地 ({planKey})。");
            }
        }

        private static bool IsChunkEligible(SimpleChunkData scd, out bool preferred)
        {
            preferred = false;
            if (scd == null) return false;
            if (scd.safezone || scd.hasRepairableBoat || scd.hasScavengerCamp || scd.hasNest) return false;

            // Strictly select clean wilderness (Field) chunks ONLY so vanilla MilitaryBase/Fortress/TestingGround mechs NEVER spawn inside Iron Order citadels
            if (scd.chunkType == ChunkType.Field)
            {
                preferred = true;
                return true;
            }
            return false;
        }

        internal static void EvaluateSecondIslandChunkRadiation(
            Vector2Int c, string mapId,
            out double maxCoreTerm, out double maxBandSigned, out double maxStormSigned, out double halfEdgeSoft)
        {
            maxCoreTerm = 0.0;
            maxBandSigned = double.NegativeInfinity;
            maxStormSigned = double.NegativeInfinity;
            halfEdgeSoft = 40.0;

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            double halfW = cw * 0.5;
            double halfH = ch * 0.5;

            double warpAmp = 190.0;
            try
            {
                double wa = SecondIslandRadiation.WarpAmp;
                if (wa > 0.0) warpAmp = wa;
            }
            catch { }

            try
            {
                double es = SecondIslandRadiation.EdgeSoft;
                if (es > 0.0) halfEdgeSoft = es * 0.5;
            }
            catch { }

            uint radSeed = 0u;
            bool hasSeed = false;
            try
            {
                radSeed = SecondIslandRadiation.MaskSeed(mapId ?? string.Empty);
                hasSeed = true;
            }
            catch { }

            for (int sy = -1; sy <= 1; sy++)
            {
                double py = c.y * (double)ch + sy * halfH;
                for (int sx = -1; sx <= 1; sx++)
                {
                    double px = c.x * (double)cw + sx * halfW;
                    try
                    {
                        double ct = SecondIslandRadiation.CoreTerm(px, py);
                        if (ct > maxCoreTerm) maxCoreTerm = ct;
                    }
                    catch { }

                    try
                    {
                        double bd = SecondIslandRadiation.BandSigned(px, py);
                        if (bd > maxBandSigned) maxBandSigned = bd;
                        double st = bd;
                        if (hasSeed)
                        {
                            try { st = bd + SecondIslandRadiation.StormFbm(px, py, radSeed) * warpAmp; }
                            catch { st = bd + warpAmp; }
                        }
                        else
                        {
                            st = bd + warpAmp;
                        }
                        if (st > maxStormSigned) maxStormSigned = st;
                    }
                    catch { }
                }
            }
        }

        internal static bool IsSecondIslandChunkForbidden(
            Vector2Int c, float railMargin, bool rejectRadiation, string mapId, double radBufferMeters, out string reason)
        {
            reason = string.Empty;
            try { if (SecondIslandSites.IsDraftRailChunk(c)) { reason = "draft_rail"; return true; } } catch { }
            try { if (SecondIslandSites.IsCorridorChunk(c)) { reason = "corridor"; return true; } } catch { }
            try { if (SecondIslandSites.OwnsSurface(c)) { reason = "landmark_surface"; return true; } } catch { }
            try { if (SecondIslandSites.IsLakeChunk(c)) { reason = "lake"; return true; } } catch { }
            try { if (SecondIslandGenerator.IsReserved(c)) { reason = "reserved"; return true; } } catch { }
            try { if (SecondIslandRailView.HasTrack(c)) { reason = "rail_track"; return true; } } catch { }
            try { if (SecondIslandRailView.IsStationChunk(c)) { reason = "rail_station"; return true; } } catch { }
            try
            {
                if (SecondIslandUndergroundRail.IsTunnelChunk(c) || SecondIslandUndergroundRail.IsLegacyTunnelChunk(c))
                {
                    reason = "rail_tunnel";
                    return true;
                }
            }
            catch { }
            if (railMargin > 0f)
            {
                try { if (SecondIslandRailNet.ChunkNearTrack(c, railMargin)) { reason = "near_track"; return true; } } catch { }
            }

            char glyph = '\0';
            try { glyph = SecondIslandSites.DraftGlyph(c); } catch { }
            if (glyph == 'X' || glyph == 'N')
            {
                reason = "nuclear_core";
                return true;
            }

            EvaluateSecondIslandChunkRadiation(
                c, mapId,
                out double maxCoreTerm, out double maxBandSigned, out double maxStormSigned, out double halfEdgeSoft);
            if (maxCoreTerm > 0.001)
            {
                reason = "nuclear_core_field";
                return true;
            }

            if (rejectRadiation)
            {
                if (glyph == 'S')
                {
                    reason = "radiation_storm";
                    return true;
                }
                try { if (SecondIslandSites.IsOuterRing(c)) { reason = "outer_radiation_ring"; return true; } } catch { }
                if (maxBandSigned > -halfEdgeSoft)
                {
                    reason = "radiation_band_core";
                    return true;
                }
                if (maxStormSigned > -(halfEdgeSoft + Math.Max(0.0, radBufferMeters)))
                {
                    reason = "radiation_storm_field";
                    return true;
                }
                try
                {
                    if (SecondIslandRadiation.IsBuilt && SecondIslandRadiation.ChunkMean(c) > SecondIslandRadiation.Trace)
                    {
                        reason = "radiation_field";
                        return true;
                    }
                }
                catch { }
            }

            return false;
        }

        internal static bool IsSecondIslandChunkForbidden(Vector2Int c, float railMargin, bool rejectRadiation, out string reason)
        {
            return IsSecondIslandChunkForbidden(c, railMargin, rejectRadiation, null, 12.0, out reason);
        }

        internal static bool DoesSecondIslandSiteConflict(
            Vector2Int origin, int wChunks, int hChunks, float railMargin, bool rejectRadiation,
            string mapId, double radBufferMeters, out string reason)
        {
            reason = string.Empty;
            int w = Math.Max(1, wChunks);
            int h = Math.Max(1, hChunks);
            for (int dy = 0; dy < h; dy++)
            {
                for (int dx = 0; dx < w; dx++)
                {
                    var c = new Vector2Int(origin.x + dx, origin.y + dy);
                    if (IsSecondIslandChunkForbidden(c, railMargin, rejectRadiation, mapId, radBufferMeters, out reason))
                        return true;
                }
            }
            return false;
        }

        internal static bool DoesSecondIslandSiteConflict(
            Vector2Int origin, int wChunks, int hChunks, float railMargin, bool rejectRadiation, out string reason)
        {
            return DoesSecondIslandSiteConflict(origin, wChunks, hChunks, railMargin, rejectRadiation, null, 12.0, out reason);
        }

        private static bool TrySelectSecondIslandHqOrigin(
            Dictionary<Vector2Int, SimpleChunkData> lookup,
            int safeMinX, int safeMaxX, int safeMinY, int safeMaxY,
            int minCx, int maxCx, int minCy, int maxCy,
            Vector2Int bornCoord, int cw, int ch, List<Vector2> roadPts, System.Random rng, string mapId,
            out Vector2Int bestOrigin, out int usedTier)
        {
            bestOrigin = new Vector2Int(int.MinValue, int.MinValue);
            usedTier = 0;

            var tiers = new[]
            {
                (X0: safeMinX,  X1: safeMaxX - 1, Y0: safeMinY,  Y1: safeMaxY - 1, MinBorn: 5, RailMargin: 32f, RejectRad: true,  RadBuf: 48.0),
                (X0: minCx + 2, X1: maxCx - 3,    Y0: minCy + 2, Y1: maxCy - 3,    MinBorn: 4, RailMargin: 14f, RejectRad: true,  RadBuf: 12.0),
                (X0: minCx + 1, X1: maxCx - 2,    Y0: minCy + 1, Y1: maxCy - 2,    MinBorn: 3, RailMargin: 8f,  RejectRad: true,  RadBuf: 0.0),
                (X0: minCx + 1, X1: maxCx - 2,    Y0: minCy + 1, Y1: maxCy - 2,    MinBorn: 3, RailMargin: 8f,  RejectRad: false, RadBuf: 0.0),
            };

            for (int t = 0; t < tiers.Length; t++)
            {
                var tr = tiers[t];
                int bestScore = int.MinValue;
                Vector2Int tierBest = new Vector2Int(int.MinValue, int.MinValue);

                for (int y = tr.Y0; y <= tr.Y1; y++)
                {
                    for (int x = tr.X0; x <= tr.X1; x++)
                    {
                        bool allOk = true;
                        int score = 0;
                        for (int dy = 0; dy < 2 && allOk; dy++)
                        {
                            for (int dx = 0; dx < 2; dx++)
                            {
                                var c = new Vector2Int(x + dx, y + dy);
                                if (!lookup.TryGetValue(c, out var scd) || !IsChunkEligible(scd, out bool pref))
                                {
                                    allOk = false;
                                    break;
                                }
                                if (Chebyshev(c, bornCoord) < tr.MinBorn)
                                {
                                    allOk = false;
                                    break;
                                }
                                score += pref ? 40 : 12;
                            }
                        }

                        if (!allOk) continue;
                        var orig = new Vector2Int(x, y);
                        if (DoesSecondIslandSiteConflict(orig, 2, 2, tr.RailMargin, tr.RejectRad, mapId, tr.RadBuf, out _))
                            continue;

                        Vector2 wc = new Vector2((x + 0.5f) * cw, (y + 0.5f) * ch);
                        float roadDistChunks = DistanceToNearestRoadGuide(wc, roadPts) / cw;
                        int roadBonus = (roadDistChunks >= 0.8f && roadDistChunks <= 4.0f)
                            ? 42
                            : (roadDistChunks <= 7.0f ? 18 : -10);

                        int dist = Chebyshev(orig, bornCoord);
                        int idealBonus = 30 - Mathf.Abs(dist - 11);
                        score += idealBonus + roadBonus + (rng != null ? rng.Next(0, 14) : 0);
                        if (score > bestScore)
                        {
                            bestScore = score;
                            tierBest = orig;
                        }
                    }
                }

                if (tierBest.x != int.MinValue)
                {
                    bestOrigin = tierBest;
                    usedTier = t + 1;
                    if (!tr.RejectRad)
                    {
                        ZedNemesisPlugin.LogSource?.LogWarning(
                            $"[ZedNemesis] 二岛选址已触发第 {usedTier} 档极端兜底 ({bestOrigin})，已避开铁路/地标/核电站核心圈。");
                    }
                    return true;
                }
            }

            return false;
        }

        private static bool TryRelocateConflictingSecondIslandSites(GameController gc, string planKey)
        {
            if (gc == null || gc.gameData == null || gc.gameData.mapData == null || CurrentSites.Count == 0)
                return false;

            bool changed = false;
            bool needNewHq = false;
            string firstConflictReason = string.Empty;
            string mapId = gc.gameData.mapData.mapId;
            var mc = MapController.instance;

            for (int i = CurrentSites.Count - 1; i >= 0; i--)
            {
                var site = CurrentSites[i];
                if (site == null || !site.IsSecondIsland || site.AbortedByPlayerBase) continue;
                if (!DoesSecondIslandSiteConflict(site.OriginChunk, site.WidthChunks, site.HeightChunks, 8f, true, mapId, 12.0, out string reason))
                    continue;

                bool blockedByPlayer = false;
                if (mc != null)
                {
                    for (int dy = 0; dy < site.HeightChunks && !blockedByPlayer; dy++)
                    {
                        for (int dx = 0; dx < site.WidthChunks; dx++)
                        {
                            var bc = mc.GetChunkByCoordinate(new Vector2Int(site.OriginChunk.x + dx, site.OriginChunk.y + dy));
                            if (bc != null && bc.chunkData != null && HasAnyPlayerBuiltObject(bc.chunkData))
                            {
                                blockedByPlayer = true;
                                break;
                            }
                        }
                    }
                }

                if (blockedByPlayer)
                {
                    ZedNemesisPlugin.LogSource?.LogInfo(
                        $"[ZedNemesis] 二岛基地 {site.SiteId} @ {site.OriginChunk} 虽触发 {reason} 冲突，但旧址内存区块内检测到玩家自建建筑，已放弃搬迁并完整保留。");
                    continue;
                }

                for (int dy = 0; dy < site.HeightChunks; dy++)
                {
                    for (int dx = 0; dx < site.WidthChunks; dx++)
                    {
                        var oldCoord = new Vector2Int(site.OriginChunk.x + dx, site.OriginChunk.y + dy);
                        _verifiedBuiltChunks.Remove(oldCoord);
                        _failedBuildCooldownUntil.Remove(oldCoord);
                        var bc = mc != null ? mc.GetChunkByCoordinate(oldCoord) : null;
                        if (bc != null && bc.chunkData != null)
                        {
                            RestoreRelocatedOldCitadelChunk(bc.chunkData);
                            DestroyAllCitadelObjectsInRelocatedChunk(bc);
                            try { mc.RepaintChunkTerrain(bc); } catch { }
                        }
                        else
                        {
                            _pendingCleanupChunks.Add(oldCoord);
                        }
                    }
                }

                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 检测到二岛旧基地 {site.SiteId} @ {site.OriginChunk} 与铁路/地标/辐射区冲突 ({reason})，已清理标记并准备迁移新址。");

                if (site.Kind == CitadelSiteKind.CitadelHq2x2) needNewHq = true;
                if (string.IsNullOrEmpty(firstConflictReason)) firstConflictReason = reason;
                CurrentSites.RemoveAt(i);
                changed = true;
            }

            if (!changed) return false;

            NemesisCitadelBuildings.ClearAll();
            NemesisVoxelFortressBuilder.ClearAll();

            if (needNewHq)
            {
                var md = gc.gameData.mapData;
                var simpleList = md.simpleChunkDataList;
                if (simpleList != null && simpleList.Count > 0)
                {
                    CollectMapChunkBounds(md, out int minCx, out int maxCx, out int minCy, out int maxCy);
                    int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                    int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                    var roadPts = CollectRoadGuideWorldPoints(md, mc);
                    Vector2Int bornCoord = new Vector2Int((minCx + maxCx) / 2, (minCy + maxCy) / 2);
                    var lookup = new Dictionary<Vector2Int, SimpleChunkData>(simpleList.Count);
                    for (int i = 0; i < simpleList.Count; i++)
                    {
                        var scd = simpleList[i];
                        if (scd == null) continue;
                        var c = new Vector2Int(scd.coordinateX, scd.coordinateY);
                        lookup[c] = scd;
                        if (scd.chunkType == ChunkType.Born) bornCoord = c;
                    }

                    int seed = (!string.IsNullOrEmpty(md.mapId) ? md.mapId.GetHashCode() : 20261122) ^ 0x51A2B3C4;
                    var rng = new System.Random(seed);
                    if (TrySelectSecondIslandHqOrigin(
                        lookup, minCx + 3, maxCx - 3, minCy + 3, maxCy - 3,
                        minCx, maxCx, minCy, maxCy,
                        bornCoord, cw, ch, roadPts, rng, mapId,
                        out var newOrigin, out int usedTier))
                    {
                        int gateSide = ChooseBestGateSideTowardRoad(newOrigin, 2, cw, ch, lookup, roadPts, rng);
                        var hq = CreateSiteModel(
                            "iron_citadel_hq",
                            "钢铁秩序·铁幕总司令部 (2x2)",
                            planKey,
                            true,
                            CitadelSiteKind.CitadelHq2x2,
                            newOrigin,
                            seed ^ 0x7711,
                            gateSide);
                        CurrentSites.Add(hq);
                        ZedNemesisPlugin.LogSource?.LogInfo(
                            $"[ZedNemesis] 二岛 2x2 总司令部已安全搬迁至纯净新址 {newOrigin} (Tier {usedTier}, 原冲突={firstConflictReason}, 待清区块={_pendingCleanupChunks.Count})。");
                    }
                }
            }

            _loadedPlanVersion = CURRENT_PLAN_VERSION;
            SaveWorldPlan();
            return true;
        }

        private static void RestoreRelocatedOldCitadelChunk(ChunkData cd)
        {
            if (cd == null) return;
            var coord = new Vector2Int(cd.coordinateX, cd.coordinateY);
            if (HasAnyPlayerBuiltObject(cd))
            {
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 搬迁清场保护：旧基地区块 {coord} 含玩家自建建筑，已跳过还原清理。");
                return;
            }

            bool wasBuiltByUs = cd.GetProperty(PROP_CITADEL_BUILT) == "1" ||
                                !string.IsNullOrEmpty(cd.GetProperty(PROP_CITADEL_SITE_ID)) ||
                                NemesisVoxelStyleEngine.HasStylesInChunk(coord);
            if (!wasBuiltByUs) return;

            try
            {
                NemesisVoxelStyleEngine.ClearStylesInVoxelRect(coord, 0, 0, 191, 191);
                NemesisVoxelStyleEngine.SaveWorldLedger();
            }
            catch { }

            try
            {
                cd.voxelRuns?.Clear();
                cd.voxelRunMaterials?.Clear();
                cd.voxelDamageKeys?.Clear();
                cd.voxelDamageValues?.Clear();
                cd.voxelRunOwners?.Clear();
                cd.voxelGhostRuns?.Clear();
                cd.voxelGhostMaterials?.Clear();
                NemesisVoxelFortressBuilder.EnsureChunkVoxelLists(cd);

                var vc = VoxelController.instance;
                var grid = vc != null ? vc.GetGrid(coord) : null;
                if (vc != null && grid != null)
                {
                    VoxelController.BindGridToChunkData(grid, cd);
                    int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                    int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                    float wxMin = coord.x * cw - cw * 0.5f;
                    float wyMin = coord.y * ch - ch * 0.5f;
                    vc.MarkDirtyWorld(wxMin + 1f, wyMin + 1f);
                    vc.MarkDirtyWorld(wxMin + cw - 1f, wyMin + ch - 1f);
                    vc.RebuildDirtyColliders();
                }
                NemesisVoxelStyleEngine.InvalidateChunkVisuals(coord);
            }
            catch { }

            try
            {
                if (cd.terrainObjectList != null)
                {
                    for (int i = cd.terrainObjectList.Count - 1; i >= 0; i--)
                    {
                        var t = cd.terrainObjectList[i];
                        if (t == null) { cd.terrainObjectList.RemoveAt(i); continue; }
                        if (t.isPlayerBuilt) continue;
                        string g = t.terrainObejctGUID;
                        if ((!string.IsNullOrEmpty(g) && g.StartsWith("nemesis_")) || IsLegacyCitadelWallGuid(g))
                        {
                            cd.terrainObjectList.RemoveAt(i);
                        }
                    }
                }
            }
            catch { }

            try
            {
                cd.surfaceTileDataList?.Clear();
                cd.surfaceTileDataDic?.Clear();
                cd.surfaceTilePacked = null;
                if (cd.grassRemovedBits != null)
                {
                    for (int i = 0; i < cd.grassRemovedBits.Length; i++) cd.grassRemovedBits[i] = 0;
                }
                cd.RefreshTileDictionary();
            }
            catch { }

            try
            {
                cd.SetProperty(PROP_CITADEL_BUILT, "0");
                cd.SetProperty(PROP_CITADEL_REV, "");
                cd.SetProperty(PROP_CITADEL_SITE_ID, "");
                cd.SetProperty(PROP_ZIND_POPULATED, "");
                cd.SaveChunk(true);
            }
            catch { }

            try
            {
                var mc = MapController.instance;
                if (mc != null && mc.dataInitialized)
                {
                    var tex = mc.GenerateMapTexture(cd);
                    if (tex != null) mc.ReplaceChunkTexture(coord, tex);
                }
            }
            catch { }

            ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 已将旧冲突基地区块 {coord} 还原清场还给原版铁路/荒野。");
        }

        private static void CollectTerrainObjectsInChunk(BasicChunk chunk, ChunkData cd, List<TerrainObject> results)
        {
            if (results == null) return;
            results.Clear();
            var seen = new HashSet<IntPtr>();

            void AddObj(TerrainObject to)
            {
                if (to == null) return;
                IntPtr ptr = to.Pointer;
                if (ptr == IntPtr.Zero || !seen.Add(ptr)) return;
                results.Add(to);
            }

            try
            {
                // Read field _terrainObjectParent directly (never getter terrainObjectParent) to avoid lazy empty GameObject creation
                var parentTf = cd != null ? cd._terrainObjectParent : null;
                if (parentTf != null)
                {
                    var parentObjs = parentTf.GetComponentsInChildren<TerrainObject>(true);
                    if (parentObjs != null)
                    {
                        for (int i = 0; i < parentObjs.Length; i++) AddObj(parentObjs[i]);
                    }
                }
            }
            catch { }

            try
            {
                var tempList = cd != null ? cd.terrainObjectListTemp : null;
                if (tempList != null)
                {
                    for (int i = 0; i < tempList.Count; i++) AddObj(tempList[i]);
                }
            }
            catch { }

            try
            {
                if (chunk != null)
                {
                    var chunkObjs = chunk.GetComponentsInChildren<TerrainObject>(true);
                    if (chunkObjs != null)
                    {
                        for (int i = 0; i < chunkObjs.Length; i++) AddObj(chunkObjs[i]);
                    }
                }
            }
            catch { }
        }

        private static void DestroyAllCitadelObjectsInRelocatedChunk(BasicChunk chunk)
        {
            if (chunk == null) return;
            try
            {
                var cd = chunk.chunkData;
                var localObjs = new List<TerrainObject>(64);
                CollectTerrainObjectsInChunk(chunk, cd, localObjs);
                for (int i = 0; i < localObjs.Count; i++)
                {
                    var to = localObjs[i];
                    if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) continue;
                    string g = to.objectData.terrainObejctGUID;
                    if ((!string.IsNullOrEmpty(g) && g.StartsWith("nemesis_")) || IsLegacyCitadelWallGuid(g))
                    {
                        try { cd?.RemoveTerrainObjectFromTemp(to); } catch { }
                        try { to.DetachAndDestroy(); } catch { }
                    }
                }
            }
            catch { }
        }

        private static IronCitadelSite CreateSiteModel(
            string siteId,
            string displayName,
            string planKey,
            bool isSecondIsland,
            CitadelSiteKind kind,
            Vector2Int origin,
            int seed,
            int gateSide)
        {
            int wChunks = kind == CitadelSiteKind.CitadelHq2x2 ? 2 : 1;
            int hChunks = kind == CitadelSiteKind.CitadelHq2x2 ? 2 : 1;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;

            var site = new IronCitadelSite
            {
                SiteId = siteId,
                DisplayName = displayName,
                PlanKey = planKey,
                IsSecondIsland = isSecondIsland,
                Kind = kind,
                OriginChunk = origin,
                WidthChunks = wChunks,
                HeightChunks = hChunks,
                Seed = seed,
                GateSide = gateSide & 3,
            };

            float ox = origin.x * cw - cw * 0.5f;
            float oy = origin.y * ch - ch * 0.5f;

            var layout = site.EnsureLayout(cw, ch);
            site.PowerGenWorldPos = new Vector2(ox + layout.PowerGenTile.X + 0.5f, oy + layout.PowerGenTile.Y + 0.5f);
            site.PowerGenGuid = "nemesis_pwr_" + siteId;

            for (int i = 0; i < layout.VaultTiles.Count; i++)
            {
                var vt = layout.VaultTiles[i];
                site.VaultWorldPositions.Add(new Vector2(ox + vt.X + 0.5f, oy + vt.Y + 0.5f));
                site.VaultGuids.Add("nemesis_vault_" + siteId + "_" + i);
            }

            for (int i = 0; i < layout.Searchlights.Count; i++)
            {
                var sl = layout.Searchlights[i];
                site.Searchlights.Add(new SearchlightAnchor
                {
                    Id = sl.Id,
                    WorldPos = new Vector2(ox + sl.WorldLocalX, oy + sl.WorldLocalY),
                    BaseAngleDeg = sl.BaseAngleDeg,
                    SweepHalfDeg = sl.SweepHalfDeg,
                    SweepSpeed = sl.SweepSpeed,
                    Phase = sl.Phase,
                    Destroyed = false,
                });
                site.TacticalProps.Add(new TacticalPropAnchor
                {
                    Id = sl.Id,
                    Kind = TacticalPropKind.Watchtower,
                    WorldPos = new Vector2(ox + sl.WorldLocalX, oy + sl.WorldLocalY),
                    Horizontal = true,
                    MaxHp = 2200f,
                    Hp = 2200f,
                });
            }

            for (int i = 0; i < layout.SandbagSegments.Count; i++)
            {
                var sb = layout.SandbagSegments[i];
                var wp = new Vector2(ox + sb.X + 0.5f, oy + sb.Y + 0.5f);
                site.CoverPoints.Add(wp);
                site.TacticalProps.Add(new TacticalPropAnchor
                {
                    Id = sb.Id,
                    Kind = TacticalPropKind.Sandbag,
                    WorldPos = wp,
                    Horizontal = sb.Horizontal,
                    MaxHp = 1200f,
                    Hp = 1200f,
                });
            }

            for (int i = 0; i < layout.FuelBarrels.Count; i++)
            {
                var fb = layout.FuelBarrels[i];
                site.TacticalProps.Add(new TacticalPropAnchor
                {
                    Id = fb.Id,
                    Kind = TacticalPropKind.FuelBarrel,
                    WorldPos = new Vector2(ox + fb.X + 0.5f, oy + fb.Y + 0.5f),
                    Horizontal = true,
                    MaxHp = 90f,
                    Hp = 90f,
                });
            }

            for (int i = 0; i < layout.Hedgehogs.Count; i++)
            {
                var hg = layout.Hedgehogs[i];
                site.TacticalProps.Add(new TacticalPropAnchor
                {
                    Id = hg.Id,
                    Kind = TacticalPropKind.Hedgehog,
                    WorldPos = new Vector2(ox + hg.X + 0.5f, oy + hg.Y + 0.5f),
                    Horizontal = true,
                    MaxHp = 1800f,
                    Hp = 1800f,
                });
            }

            for (int i = 0; i < layout.RadarTowers.Count; i++)
            {
                var rt = layout.RadarTowers[i];
                site.TacticalProps.Add(new TacticalPropAnchor
                {
                    Id = rt.Id,
                    Kind = TacticalPropKind.RadarTower,
                    WorldPos = new Vector2(ox + rt.X + 0.5f, oy + rt.Y + 0.5f),
                    Horizontal = true,
                    MaxHp = 2600f,
                    Hp = 2600f,
                });
            }

            for (int i = 0; i < layout.AmmoCrateStacks.Count; i++)
            {
                var am = layout.AmmoCrateStacks[i];
                site.TacticalProps.Add(new TacticalPropAnchor
                {
                    Id = am.Id,
                    Kind = TacticalPropKind.AmmoStack,
                    WorldPos = new Vector2(ox + am.X + 0.5f, oy + am.Y + 0.5f),
                    Horizontal = true,
                    MaxHp = 9999f,
                    Hp = 9999f,
                });
            }

            if (layout.PerimeterWalls != null)
            {
                bool isHqWall = kind == CitadelSiteKind.CitadelHq2x2;
                float wallHp = isHqWall ? 4800f : 3200f;
                float pillarHp = isHqWall ? 6800f : 4800f;
                for (int i = 0; i < layout.PerimeterWalls.Count; i++)
                {
                    var pw = layout.PerimeterWalls[i];
                    TacticalPropKind pk;
                    bool horiz;
                    float hp;
                    switch (pw.Kind)
                    {
                        case PerimeterWallPieceKind.Horizontal2m:
                        case PerimeterWallPieceKind.Horizontal1m:
                            pk = TacticalPropKind.WallHorizontal;
                            horiz = true;
                            hp = wallHp;
                            break;
                        case PerimeterWallPieceKind.Vertical2m:
                        case PerimeterWallPieceKind.Vertical1m:
                            pk = TacticalPropKind.WallVertical;
                            horiz = false;
                            hp = wallHp;
                            break;
                        case PerimeterWallPieceKind.GatePillar:
                            pk = TacticalPropKind.WallGatePillar;
                            horiz = true;
                            hp = pillarHp;
                            break;
                        default:
                            pk = TacticalPropKind.WallCorner;
                            horiz = true;
                            hp = pillarHp;
                            break;
                    }
                    site.TacticalProps.Add(new TacticalPropAnchor
                    {
                        Id = pw.Id,
                        Kind = pk,
                        WorldPos = new Vector2(ox + pw.CenterPx, oy + pw.CenterPy),
                        Horizontal = horiz,
                        SpanTiles = Math.Max(1, pw.SpanTiles),
                        MaxHp = hp,
                        Hp = hp,
                    });
                }
            }

            for (int i = 0; i < layout.Garrisons.Count; i++)
            {
                var gp = layout.Garrisons[i];
                Vector2 wPos = new Vector2(ox + gp.WorldLocalX, oy + gp.WorldLocalY);
                site.GarrisonPosts.Add(new GarrisonPostSpec
                {
                    RoleId = gp.RoleId,
                    Slot = (SquadTacticalSlot)gp.TacticalSlotIndex,
                    GuardWorldPos = wPos,
                    PatrolCenterPos = wPos,
                    PatrolRadius = gp.PatrolRadius,
                    IsBossPost = gp.IsBossPost,
                    IsDogTrainerPost = gp.IsDogTrainerPost,
                    TrainingZoneId = gp.TrainingZoneId,
                });
            }

            if (layout.DogTrainingZones != null)
            {
                for (int i = 0; i < layout.DogTrainingZones.Count; i++)
                {
                    var kz = layout.DogTrainingZones[i];
                    var anchor = new DogTrainingZoneAnchor
                    {
                        ZoneId = kz.ZoneId,
                        TrainerWorldPos = new Vector2(ox + kz.TrainerLocalX, oy + kz.TrainerLocalY),
                        TargetWorldPos = new Vector2(ox + kz.TargetLocalX, oy + kz.TargetLocalY),
                        DogCount = kz.DogCount,
                    };
                    for (int w = 0; w < kz.WaypointsLocal.Count; w++)
                    {
                        anchor.WaypointsWorld.Add(new Vector2(ox + kz.WaypointsLocal[w].X, oy + kz.WaypointsLocal[w].Y));
                    }
                    site.DogTrainingZones.Add(anchor);
                }
            }

            return site;
        }

        private static bool ChunkHasVoxelFortressBuilding(IronCitadelSite site, Vector2Int coord)
        {
            if (site == null) return false;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.Buildings == null) return false;
            int dx = coord.x - site.OriginChunk.x;
            int dy = coord.y - site.OriginChunk.y;
            int offX = dx * cw;
            int offY = dy * ch;
            for (int i = 0; i < layout.Buildings.Count; i++)
            {
                var b = layout.Buildings[i];
                if (b == null || !b.IsVoxelFortress) continue;
                int gx0 = Math.Max(offX, b.X);
                int gy0 = Math.Max(offY, b.Y);
                int gx1 = Math.Min(offX + cw - 1, b.X + b.W - 1);
                int gy1 = Math.Min(offY + ch - 1, b.Y + b.H - 1);
                if (gx0 <= gx1 && gy0 <= gy1) return true;
            }
            return false;
        }

        internal static void TryBuildCitadelChunk(ChunkData cd)
        {
            if (cd == null) return;
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return;
            if (cd.buildingGenInProgress) return;

            var gc = GameController.instance;
            if (gc == null || gc.gameData == null) return;
            EnsureWorldPlan(gc);

            var coord = new Vector2Int(cd.coordinateX, cd.coordinateY);
            if (_pendingCleanupChunks.Contains(coord))
            {
                RestoreRelocatedOldCitadelChunk(cd);
                _pendingCleanupChunks.Remove(coord);
                _recentlyRestoredChunks.Add(coord);
                _verifiedBuiltChunks.Remove(coord);
                SaveWorldPlan();
            }

            IronCitadelSite site = FindSiteContainingChunk(coord);
            if (site == null || site.AbortedByPlayerBase) return;

            if (_verifiedBuiltChunks.Contains(coord)) return;
            if (_failedBuildCooldownUntil.TryGetValue(coord, out float retryAfter) && Time.unscaledTime < retryAfter)
                return;

            if (_buildingGuard.Contains(coord)) return;
            bool alreadyBuilt = cd.GetProperty(PROP_CITADEL_BUILT) == "1";
            string rev = cd.GetProperty(PROP_CITADEL_REV);
            if (alreadyBuilt && rev == CURRENT_CITADEL_REV)
            {
                bool healFailed = false;
                if (ChunkHasVoxelFortressBuilding(site, coord) &&
                    (cd.voxelRuns == null || cd.voxelRuns.Count == 0) &&
                    !HasAnyPlayerBuiltObject(cd))
                {
                    _buildingGuard.Add(coord);
                    try
                    {
                        NemesisVoxelFortressBuilder.StampVoxelBuildingsForChunk(cd, site, coord);
                        try { cd.SaveChunk(true); } catch { }
                        ZedNemesisPlugin.LogSource?.LogInfo(
                            $"[ZedNemesis] 自愈补齐空体素基地区块 {coord}: voxelRuns={(cd.voxelRuns != null ? cd.voxelRuns.Count : 0)}");
                    }
                    catch (Exception ex)
                    {
                        healFailed = true;
                        _failedBuildCooldownUntil[coord] = Time.unscaledTime + BUILD_FAIL_COOLDOWN_SECONDS;
                        ZedNemesisPlugin.LogSource?.LogWarning(
                            $"[ZedNemesis] Heal empty voxel chunk {coord} warning (冷却{BUILD_FAIL_COOLDOWN_SECONDS:F0}s): {ex.Message}");
                    }
                    finally
                    {
                        _buildingGuard.Remove(coord);
                    }
                }
                if (healFailed) return;
                ForceWildernessChunkTypeAndClearVanillaMonsters(cd, coord);
                RepairMissingProductionIds(gc, cd);
                bool zindGuardAdded = false;
                int cleanedWildData = 0;
                if (cd.GetProperty(PROP_ZIND_POPULATED) != "1")
                {
                    cd.SetProperty(PROP_ZIND_POPULATED, "1");
                    zindGuardAdded = true;
                }
                cleanedWildData = CleanResidualIndustryPropsInChunkData(cd, site);
                if (zindGuardAdded || cleanedWildData > 0)
                {
                    try { cd.SaveChunk(true); } catch { }
                }
                int subOk = site.GetSubChunkIndex(coord);
                if (subOk >= 0) site.BuiltChunkMask |= (1 << subOk);
                _verifiedBuiltChunks.Add(coord);
                _failedBuildCooldownUntil.Remove(coord);
                return;
            }

            bool hasPlayerObjs = HasAnyPlayerBuiltObject(cd);
            if (alreadyBuilt)
            {
                // Legacy save seamless upgrade to v7 Field-base + boosted HP + valid productionObjectId
                if (hasPlayerObjs)
                {
                    _buildingGuard.Add(coord);
                    try
                    {
                        int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                        int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                        int dx = coord.x - site.OriginChunk.x;
                        int dy = coord.y - site.OriginChunk.y;
                        CleanMilitaryGroundAndGrass(cd, site, dx, dy, cw, ch, preservePlayerBuilt: true);
                        ScrubLegacyFactoryPropsAndSigns(cd);
                        RepaintCompoundSurfaceTiles(cd, site, dx, dy, cw, ch);
                        if (ChunkHasVoxelFortressBuilding(site, coord) &&
                            (cd.voxelRuns == null || cd.voxelRuns.Count == 0))
                        {
                            NemesisVoxelFortressBuilder.StampVoxelBuildingsForChunk(cd, site, coord);
                        }
                        var gcUp = GameController.instance;
                        if (gcUp != null)
                        {
                            ResolveVanillaTerrainIds(gcUp);
                            PlaceCustomBuildingInteriorsForSubChunk(gcUp, cd, site, coord, cw, ch);
                            RepairMissingProductionIds(gcUp, cd);
                        }
                        ForceWildernessChunkTypeAndClearVanillaMonsters(cd, coord);
                        cd.RefreshTileDictionary();
                        cd.SetProperty(PROP_CITADEL_REV, CURRENT_CITADEL_REV);
                        cd.SetProperty(PROP_ZIND_POPULATED, "1");
                        int subOk = site.GetSubChunkIndex(coord);
                        if (subOk >= 0) site.BuiltChunkMask |= (1 << subOk);
                        try { cd.SaveChunk(true); } catch { }
                        try
                        {
                            var mc = MapController.instance;
                            if (mc != null && mc.dataInitialized)
                            {
                                var tex = mc.GenerateMapTexture(cd);
                                if (tex != null)
                                {
                                    StampCustomBuildingsOnMapTexture(tex, site, dx, dy, cw, ch);
                                    mc.ReplaceChunkTexture(coord, tex);
                                }
                            }
                        }
                        catch { }
                        _verifiedBuiltChunks.Add(coord);
                        _recentlyUpgradedChunks.Add(coord);
                        _failedBuildCooldownUntil.Remove(coord);
                        ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 已无损翻新旧档基地区块 {coord} 至 v{CURRENT_CITADEL_REV}（保留玩家建筑）。");
                    }
                    catch (Exception ex)
                    {
                        _failedBuildCooldownUntil[coord] = Time.unscaledTime + BUILD_FAIL_COOLDOWN_SECONDS;
                        ZedNemesisPlugin.LogSource?.LogWarning(
                            $"[ZedNemesis] Non-destructive citadel upgrade {coord} warning (冷却{BUILD_FAIL_COOLDOWN_SECONDS:F0}s): {ex.Message}");
                    }
                    finally
                    {
                        _buildingGuard.Remove(coord);
                    }
                    return;
                }
            }
            else if (hasPlayerObjs)
            {
                site.AbortedByPlayerBase = true;
                SaveWorldPlan();
                ZedNemesisPlugin.LogSource?.LogInfo($"[ZedNemesis] 检测到区块 {coord} 含玩家建筑，已安全避让基地生成 {site.SiteId}。");
                return;
            }

            _buildingGuard.Add(coord);
            try
            {
                BuildCitadelSubChunk(gc, cd, site, coord);
                _verifiedBuiltChunks.Add(coord);
                _failedBuildCooldownUntil.Remove(coord);
                if (alreadyBuilt) _recentlyUpgradedChunks.Add(coord);
            }
            catch (Exception ex)
            {
                _failedBuildCooldownUntil[coord] = Time.unscaledTime + BUILD_FAIL_COOLDOWN_SECONDS;
                ZedNemesisPlugin.LogSource?.LogWarning(
                    $"[ZedNemesis] BuildCitadelSubChunk {coord} warning (已触发{BUILD_FAIL_COOLDOWN_SECONDS:F0}s熔断冷却防卡顿): {ex.Message}");
            }
            finally
            {
                _buildingGuard.Remove(coord);
            }
        }

        internal static void OnChunkInitialized(BasicChunk chunk)
        {
            if (chunk == null || chunk.chunkData == null) return;
            var cd = chunk.chunkData;
            string preRev = cd.GetProperty(PROP_CITADEL_REV);
            bool preBuilt = cd.GetProperty(PROP_CITADEL_BUILT) == "1";

            var coord = new Vector2Int(cd.coordinateX, cd.coordinateY);
            bool wasPendingCleanup = _pendingCleanupChunks.Contains(coord) || _recentlyRestoredChunks.Remove(coord);
            TryBuildCitadelChunk(cd);
            if (_recentlyRestoredChunks.Remove(coord)) wasPendingCleanup = true;
            if (wasPendingCleanup)
            {
                if (_pendingCleanupChunks.Contains(coord))
                {
                    RestoreRelocatedOldCitadelChunk(cd);
                    _pendingCleanupChunks.Remove(coord);
                    _verifiedBuiltChunks.Remove(coord);
                    SaveWorldPlan();
                }
                DestroyAllCitadelObjectsInRelocatedChunk(chunk);
                try { MapController.instance?.RepaintChunkTerrain(chunk); } catch { }
            }

            var site = FindSiteContainingChunk(coord);
            if (site == null || site.AbortedByPlayerBase) return;

            bool upgradedFromLegacy = (preBuilt && preRev != CURRENT_CITADEL_REV) || _recentlyUpgradedChunks.Remove(coord);
            DestroyLegacyWallObjectsInChunk(chunk, site, includeGlobalSweep: upgradedFromLegacy);
            if (upgradedFromLegacy && !HasAnyPlayerBuiltObject(cd))
            {
                DestroyLegacyVanillaBuildingsInChunk(chunk, cd);
            }
            bool zindTagged = false;
            if (cd.GetProperty(PROP_ZIND_POPULATED) != "1")
            {
                cd.SetProperty(PROP_ZIND_POPULATED, "1");
                zindTagged = true;
            }
            int removedWild = DestroyResidualWildPropsInCitadelChunk(
                chunk, cd, site, onlyWildTreesAndIndustry: !upgradedFromLegacy);
            if (removedWild > 0)
            {
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 已清理基地区块 {coord} 院内残余野生树木/矿石 x{removedWild}。");
            }
            if (zindTagged || removedWild > 0)
            {
                try { cd.SaveChunk(true); } catch { }
            }
            DestroyVanillaSpawnTriggersInChunk(chunk, cd);
            EnsureRuntimeGrassBanForChunk(cd, site, coord);
            try
            {
                var vc = VoxelController.instance;
                if (vc != null && cd.voxelRuns != null && cd.voxelRuns.Count > 0)
                {
                    NemesisVoxelFortressBuilder.EnsureChunkVoxelLists(cd);
                    var grid = vc.GetOrCreateGrid(coord);
                    if (grid != null)
                    {
                        bool needsBind = grid.m_runKeys == null || grid.m_runKeys.Pointer != cd.voxelRuns.Pointer ||
                                         grid.m_runMats == null || grid.m_runMats.Pointer != cd.voxelRunMaterials.Pointer ||
                                         grid.m_runOwners == null || grid.m_runOwners.Pointer != cd.voxelRunOwners.Pointer;
                        if (needsBind)
                        {
                            VoxelController.BindGridToChunkData(grid, cd);
                            if (grid.m_runKeys == null || grid.m_runKeys.Pointer != cd.voxelRuns.Pointer ||
                                grid.m_runMats == null || grid.m_runMats.Pointer != cd.voxelRunMaterials.Pointer ||
                                grid.m_runOwners == null || grid.m_runOwners.Pointer != cd.voxelRunOwners.Pointer)
                            {
                                grid.BindStorage(cd.voxelRuns, cd.voxelRunMaterials, cd.voxelDamageKeys, cd.voxelDamageValues, cd.voxelRunOwners);
                            }
                            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
                            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
                            float wxMin = coord.x * cw - cw * 0.5f;
                            float wyMin = coord.y * ch - ch * 0.5f;
                            vc.MarkDirtyWorld(wxMin + 1f, wyMin + 1f);
                            vc.MarkDirtyWorld(wxMin + cw - 1f, wyMin + ch - 1f);
                        }
                    }
                    vc.RebuildDirtyColliders();
                }
            }
            catch { }
            NemesisVoxelStyleEngine.TryPatchExistingVoxelControllerMaterial();
            NemesisVoxelStyleEngine.InvalidateChunkVisuals(coord);
            try { MapController.instance?.RepaintChunkTerrain(chunk); } catch { }
        }

        private static void ForceWildernessChunkTypeAndClearVanillaMonsters(ChunkData cd, Vector2Int coord)
        {
            if (cd == null) return;
            try
            {
                cd.chunkType = ChunkType.Field;
                cd.targetMonsterNumber = 0;
                cd.targetAnimalNumber = 0;
                cd.facilityGarrisonGenerated = true;
                if (cd.monsterDataList != null && cd.monsterDataList.Count > 0)
                    cd.monsterDataList.Clear();
                BasicChunk.WriteFirstSpawnOwed(cd, 0, 0);
            }
            catch { }
            try
            {
                var scd = GameController.instance?.gameData?.mapData?.GetSimpleChunkDataByCoordinate(coord);
                if (scd != null)
                {
                    scd.chunkType = ChunkType.Field;
                    scd.monsterNumber = 0;
                }
            }
            catch { }
        }

        private static void RepairMissingProductionIds(GameController gc, ChunkData cd)
        {
            if (gc == null || cd == null || cd.terrainObjectList == null || gc.terrainObjectAttrDic == null) return;
            try
            {
                for (int i = 0; i < cd.terrainObjectList.Count; i++)
                {
                    var t = cd.terrainObjectList[i];
                    if (t == null || t.isPlayerBuilt) continue;
                    if (!string.IsNullOrEmpty(t.productionObjectId)) continue;
                    if (gc.terrainObjectAttrDic.TryGetValue(t.objectAttrId, out var attr) && attr != null && attr.isProductionObject)
                    {
                        string idFallback = !string.IsNullOrEmpty(t.terrainObejctGUID)
                            ? t.terrainObejctGUID
                            : ("nemesis_prod_" + cd.coordinateX + "_" + cd.coordinateY + "_" + i);
                        t.productionObjectId = idFallback;
                    }
                }
            }
            catch { }
        }

        private static void DestroyUnbuiltTriggerComponent(Component comp, ChunkData cd)
        {
            if (comp == null) return;
            var to = comp.GetComponent<TerrainObject>();
            if (to != null && to.objectData != null && to.objectData.isPlayerBuilt) return;
            try
            {
                if (to != null)
                {
                    try { cd?.RemoveTerrainObjectFromTemp(to); } catch { }
                    to.DetachAndDestroy();
                }
                else
                {
                    UnityEngine.Object.Destroy(comp.gameObject);
                }
            }
            catch { }
        }

        private static void DestroyVanillaSpawnTriggersInChunk(BasicChunk chunk, ChunkData cd)
        {
            if (chunk == null && cd == null) return;
            try
            {
                var targetCd = cd ?? (chunk != null ? chunk.chunkData : null);
                var roots = new List<Transform>(2);
                var tp = targetCd != null ? targetCd._terrainObjectParent : null;
                if (tp != null) roots.Add(tp);
                if (chunk != null && chunk.transform != null && chunk.transform != tp) roots.Add(chunk.transform);

                var seen = new HashSet<IntPtr>();
                for (int r = 0; r < roots.Count; r++)
                {
                    var root = roots[r];
                    if (root == null) continue;
                    var arenas = root.GetComponentsInChildren<TerrainObject_BossArena>(true);
                    if (arenas != null)
                    {
                        for (int i = 0; i < arenas.Length; i++)
                        {
                            var a = arenas[i];
                            if (a == null) continue;
                            IntPtr ptr = a.Pointer;
                            if (ptr == IntPtr.Zero || !seen.Add(ptr)) continue;
                            DestroyUnbuiltTriggerComponent(a, targetCd);
                        }
                    }
                    var traps = root.GetComponentsInChildren<TerrainObject_MonsterTrigger>(true);
                    if (traps != null)
                    {
                        for (int i = 0; i < traps.Length; i++)
                        {
                            var tr = traps[i];
                            if (tr == null) continue;
                            IntPtr ptr = tr.Pointer;
                            if (ptr == IntPtr.Zero || !seen.Add(ptr)) continue;
                            DestroyUnbuiltTriggerComponent(tr, targetCd);
                        }
                    }
                }
            }
            catch { }
            if (cd != null)
            {
                ForceWildernessChunkTypeAndClearVanillaMonsters(cd, cd.coordinate);
            }
        }

        private static void DestroyLegacyVanillaBuildingsInChunk(BasicChunk chunk, ChunkData cd)
        {
            if (chunk == null && cd == null) return;
            try
            {
                var targetCd = cd ?? (chunk != null ? chunk.chunkData : null);
                var roots = new List<Transform>(2);
                var bp = targetCd != null ? targetCd._buildingParent : null;
                if (bp != null) roots.Add(bp);
                if (chunk != null && chunk.transform != null && chunk.transform != bp) roots.Add(chunk.transform);
                if (roots.Count == 0) return;

                var seen = new HashSet<IntPtr>();
                for (int r = 0; r < roots.Count; r++)
                {
                    var root = roots[r];
                    if (root == null) continue;
                    var blds = root.GetComponentsInChildren<BasicBuilding>(true);
                    if (blds == null) continue;
                    for (int i = 0; i < blds.Length; i++)
                    {
                        var bb = blds[i];
                        if (bb == null) continue;
                        IntPtr ptr = bb.Pointer;
                        if (ptr == IntPtr.Zero || !seen.Add(ptr)) continue;
                        try { bb.DestroyBuilding(); } catch { }
                        try { if (bb.gameObject != null) UnityEngine.Object.Destroy(bb.gameObject); } catch { }
                    }
                }
            }
            catch { }
        }

        private static bool IsLegacyCitadelWallGuid(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return false;
            return guid.StartsWith("nemesis_wall") || guid.StartsWith("nemesis_hq_wall");
        }

        private static void DestroyLegacyWallObjectsInChunk(BasicChunk chunk, IronCitadelSite site, bool includeGlobalSweep)
        {
            if (chunk == null || site == null) return;
            try
            {
                var cd = chunk.chunkData;
                var localObjs = new List<TerrainObject>(64);
                CollectTerrainObjectsInChunk(chunk, cd, localObjs);
                for (int i = 0; i < localObjs.Count; i++)
                {
                    var to = localObjs[i];
                    if (to == null || to.objectData == null) continue;
                    if (to.objectData.isPlayerBuilt) continue;
                    if (IsLegacyCitadelWallGuid(to.objectData.terrainObejctGUID))
                    {
                        try { cd?.RemoveTerrainObjectFromTemp(to); } catch { }
                        try { to.DetachAndDestroy(); } catch { }
                    }
                }
                if (includeGlobalSweep)
                {
                    var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                    if (all != null)
                    {
                        for (int i = 0; i < all.Length; i++)
                        {
                            var to = all[i];
                            if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) continue;
                            if (!IsLegacyCitadelWallGuid(to.objectData.terrainObejctGUID)) continue;
                            Vector2 wp = to.transform.position;
                            if (site.ContainsWorldPos(wp, 4f))
                            {
                                try { cd?.RemoveTerrainObjectFromTemp(to); } catch { }
                                try { to.DetachAndDestroy(); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static void EnsureRuntimeGrassBanForChunk(ChunkData cd, IronCitadelSite site, Vector2Int coord)
        {
            if (cd == null || site == null) return;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.CleanGroundMask == null) return;

            int dx = coord.x - site.OriginChunk.x;
            int dy = coord.y - site.OriginChunk.y;
            int offX = dx * cw;
            int offY = dy * ch;
            int halfW = cw / 2;
            int halfH = ch / 2;
            int minWx = site.OriginChunk.x * cw - halfW;
            int minWy = site.OriginChunk.y * ch - halfH;

            var tgc = TerrainGrassController.instance;
            var bannedIndices = new HashSet<int>();
            bool touchedTgc = false;

            for (int py = 0; py < ch; py++)
            {
                int gy = offY + py;
                if (gy < 0 || gy >= layout.FullH) continue;
                for (int px = 0; px < cw; px++)
                {
                    int gx = offX + px;
                    if (gx < 0 || gx >= layout.FullW) continue;
                    if (!layout.CleanGroundMask[gx, gy]) continue;

                    var wt = new Vector2Int(minWx + gx, minWy + gy);
                    int gIdx = TerrainGrassController.GetGrassLocalIndex(wt, coord);
                    cd.MarkGrassRemoved(gIdx);
                    bannedIndices.Add(gIdx);
                    if (tgc != null)
                    {
                        tgc.BanGrassCoordinate(wt);
                        tgc.RemoveGrassAt(wt, true);
                        touchedTgc = true;
                    }
                }
            }

            if (cd.grassPlantedList != null && bannedIndices.Count > 0)
            {
                for (int i = cd.grassPlantedList.Count - 1; i >= 0; i--)
                {
                    if (bannedIndices.Contains(cd.grassPlantedList[i]))
                        cd.grassPlantedList.RemoveAt(i);
                }
            }

            if (touchedTgc && tgc != null)
            {
                try { tgc.FlushPendingVertexUploads(); } catch { }
            }
        }

        private static IronCitadelSite FindSiteContainingChunk(Vector2Int coord)
        {
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var s = CurrentSites[i];
                if (s != null && s.ContainsChunk(coord)) return s;
            }
            return null;
        }

        private static bool HasAnyPlayerBuiltObject(ChunkData cd)
        {
            if (cd == null) return false;
            try
            {
                if (cd.terrainObjectList != null)
                {
                    for (int i = 0; i < cd.terrainObjectList.Count; i++)
                    {
                        var t = cd.terrainObjectList[i];
                        if (t != null && t.isPlayerBuilt) return true;
                    }
                }
                if (cd.buildingDataList != null)
                {
                    for (int b = 0; b < cd.buildingDataList.Count; b++)
                    {
                        var bd = cd.buildingDataList[b];
                        if (bd == null) continue;
                        if (bd.outsideTerrainObjectList != null)
                        {
                            for (int i = 0; i < bd.outsideTerrainObjectList.Count; i++)
                            {
                                var t = bd.outsideTerrainObjectList[i];
                                if (t != null && t.isPlayerBuilt) return true;
                            }
                        }
                        if (bd.buildingFloorDataList != null)
                        {
                            for (int f = 0; f < bd.buildingFloorDataList.Count; f++)
                            {
                                var fl = bd.buildingFloorDataList[f];
                                if (fl != null && fl.insideTerrainObjectList != null)
                                {
                                    for (int i = 0; i < fl.insideTerrainObjectList.Count; i++)
                                    {
                                        var t = fl.insideTerrainObjectList[i];
                                        if (t != null && t.isPlayerBuilt) return true;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }

        private static void ResolveVanillaTerrainIds(GameController gc)
        {
            if (_terrainIdsResolved || gc == null || gc.terrainObjectAttrDic == null) return;
            _terrainIdsResolved = true;

            int fallbackCollider = -1;
            int fallbackCrate = -1;
            int bestPowerScore = -1;
            string powerDesc = string.Empty;

            foreach (var kv in gc.terrainObjectAttrDic)
            {
                var attr = kv.Value;
                if (attr == null) continue;
                int id = attr.id;
                string en = (attr.englishName ?? string.Empty).ToLowerInvariant();
                string cn = attr.chineseName ?? string.Empty;
                string sp = (attr.spriteName ?? string.Empty).ToLowerInvariant();

                // Non-production static destructible obstacle check (prevents ProductionManager.AddProductionData null key crash)
                bool isStaticSafe = !attr.isProductionObject && attr.destructible;

                if (fallbackCollider < 0 && isStaticSafe && attr.hasCollision && attr.defaultHP >= 80f)
                {
                    fallbackCollider = id;
                }

                if (_wallAttrId < 0 && isStaticSafe && attr.hasCollision &&
                    (en.Contains("concrete wall") || en.Contains("metal fence") || en.Contains("barbed") ||
                     en.Contains("brick wall") || cn.Contains("围墙") || cn.Contains("铁丝网") || sp.Contains("fence")))
                {
                    _wallAttrId = id;
                }

                if (_barricadeAttrId < 0 && isStaticSafe && attr.hasCollision &&
                    (en.Contains("barrier") || en.Contains("roadblock") || cn.Contains("拒马") || cn.Contains("路障")))
                {
                    _barricadeAttrId = id;
                }

                if (isStaticSafe)
                {
                    int powerScore = -1;
                    if (id == 469 || id == 629)
                        powerScore = 100;
                    else if (sp.Contains("generator") || sp.Contains("genset") || en.Contains("generator"))
                        powerScore = 80;
                    else if (id == 628 || sp.Contains("transformer"))
                        powerScore = 60;
                    else if (id == 371 || sp.Contains("utility") || cn.Contains("配电"))
                        powerScore = 40;

                    if (powerScore > bestPowerScore)
                    {
                        bestPowerScore = powerScore;
                        _powerGenAttrId = id;
                        powerDesc = $"{attr.chineseName} ({attr.englishName}, sprite={attr.spriteName})";
                    }
                }

                if (attr.isProductionObject && attr.productionObjectType == ProductionObjectType.StorageBox)
                {
                    if (fallbackCrate < 0) fallbackCrate = id;
                    if (_vaultCrateAttrId < 0 &&
                        (en.Contains("safe") || en.Contains("armory") || en.Contains("military") ||
                         en.Contains("ammo") || cn.Contains("保险") || cn.Contains("军火") || cn.Contains("金属箱")))
                    {
                        _vaultCrateAttrId = id;
                    }
                    if (_ammoCrateAttrId < 0 && (en.Contains("crate") || en.Contains("box") || cn.Contains("箱") || cn.Contains("柜")))
                    {
                        _ammoCrateAttrId = id;
                    }
                    if (_militaryLockerAttrId < 0 &&
                        (en.Contains("locker") || en.Contains("cabinet") || en.Contains("armory") || en.Contains("gun") ||
                         sp.Contains("locker") || cn.Contains("储物柜") || cn.Contains("武器柜") || cn.Contains("枪柜")))
                    {
                        _militaryLockerAttrId = id;
                    }
                    if (_medBoxAttrId < 0 &&
                        (en.Contains("med") || en.Contains("medical") || en.Contains("first aid") || en.Contains("pharmacy") ||
                         sp.Contains("med") || cn.Contains("医药") || cn.Contains("医疗") || cn.Contains("药箱") || cn.Contains("药柜")))
                    {
                        _medBoxAttrId = id;
                    }
                    if (_toolBoxAttrId < 0 &&
                        (en.Contains("tool") || en.Contains("parts") || en.Contains("mechanic") || en.Contains("workshop") ||
                         sp.Contains("toolbox") || cn.Contains("工具") || cn.Contains("零件")))
                    {
                        _toolBoxAttrId = id;
                    }
                }
                else if (_ammoCrateAttrId < 0 && attr.hasCollision &&
                    (en.Contains("military crate") || en.Contains("ammo box") || en.Contains("supply crate") || cn.Contains("军火箱")))
                {
                    _ammoCrateAttrId = id;
                }

                // Pure static non-production decorative furniture (safe from ProductionManager.AddProductionData crash)
                if (!attr.isProductionObject)
                {
                    bool notWallOrDoor = !en.Contains("door") && !en.Contains("wall") && !en.Contains("window") &&
                                         !sp.Contains("door") && !sp.Contains("wall");
                    if (notWallOrDoor)
                    {
                        if (_bedAttrId < 0 &&
                            (en.Contains("military bed") || en.Contains("bunk") || en.Contains("cot") || en.Contains("hospital bed") || en.Contains("single bed") ||
                             sp.Contains("bed") || cn.Contains("行军床") || cn.Contains("军用床") || cn.Contains("单人床") || cn.Contains("病床")))
                        {
                            _bedAttrId = id;
                        }
                        if (_deskAttrId < 0 &&
                            (en.Contains("desk") || en.Contains("control") || en.Contains("console") || en.Contains("computer") || en.Contains("worktable") ||
                             sp.Contains("desk") || sp.Contains("controldesk") || cn.Contains("办公桌") || cn.Contains("指挥台") || cn.Contains("控制台") || cn.Contains("工作台")))
                        {
                            _deskAttrId = id;
                        }
                        if (_shelfAttrId < 0 &&
                            (en.Contains("gun rack") || en.Contains("gunrack") || en.Contains("storage shelf") || en.Contains("shelf") || en.Contains("rack") ||
                             sp.Contains("gunrack") || sp.Contains("shelf") || cn.Contains("枪架") || cn.Contains("货架") || cn.Contains("架")))
                        {
                            _shelfAttrId = id;
                        }
                    }
                }
            }

            if (_wallAttrId < 0) _wallAttrId = fallbackCollider;
            if (_vaultCrateAttrId < 0) _vaultCrateAttrId = _ammoCrateAttrId >= 0 ? _ammoCrateAttrId : fallbackCrate;
            if (_ammoCrateAttrId < 0) _ammoCrateAttrId = _vaultCrateAttrId >= 0 ? _vaultCrateAttrId : fallbackCollider;
            if (_militaryLockerAttrId < 0) _militaryLockerAttrId = _ammoCrateAttrId;
            if (_medBoxAttrId < 0) _medBoxAttrId = _ammoCrateAttrId;
            if (_toolBoxAttrId < 0) _toolBoxAttrId = _ammoCrateAttrId;
            if (_powerGenAttrId < 0)
            {
                _powerGenAttrId = fallbackCollider;
                powerDesc = "fallbackCollider";
            }
            ZedNemesisPlugin.LogSource?.LogInfo(
                $"[ZedNemesis] 基地静态设施解析完成: powerGen={_powerGenAttrId} [{powerDesc}], vault={_vaultCrateAttrId}, locker={_militaryLockerAttrId}, med={_medBoxAttrId}, tool={_toolBoxAttrId}, bed={_bedAttrId}, desk={_deskAttrId}, shelf={_shelfAttrId}");
        }

        private static bool IsWildIndustryPropGuid(string guid)
        {
            return !string.IsNullOrEmpty(guid) && guid.StartsWith("zind_nat_", StringComparison.Ordinal);
        }

        private static bool IsProtectedNemesisFixtureGuid(string guid)
        {
            return !string.IsNullOrEmpty(guid) &&
                   guid.StartsWith("nemesis_", StringComparison.Ordinal) &&
                   !IsLegacyCitadelWallGuid(guid);
        }

        private static bool IsVanillaWildTreeOrRockAttrId(int attrId)
        {
            try
            {
                var mc = MapController.instance;
                if (mc != null && mc.IsNaturalFieldTerrainObject(attrId)) return true;
            }
            catch { }
            return attrId == 0 || attrId == 1 ||
                   attrId == 20 || attrId == 21 || attrId == 22 || attrId == 23 ||
                   attrId == 49 || attrId == 50 || attrId == 51 || attrId == 52 ||
                   attrId == 87 || attrId == 88 || attrId == 89;
        }

        private static bool IsLocalTileInCleanGrid(
            CitadelLayoutPlan layout, int offX, int offY, int halfW, int halfH,
            int localCoordX, int localCoordY, float localPosX, float localPosY, bool allowNeighborTolerance)
        {
            if (layout == null || layout.CleanGroundMask == null) return false;
            int fw = layout.FullW;
            int fh = layout.FullH;
            bool InClean(int x, int y) => x >= 0 && x < fw && y >= 0 && y < fh && layout.CleanGroundMask[x, y];

            if (InClean(offX + localCoordX + halfW, offY + localCoordY + halfH)) return true;

            int px2 = offX + Mathf.FloorToInt(localPosX) + halfW;
            int py2 = offY + Mathf.FloorToInt(localPosY) + halfH;
            if (InClean(px2, py2)) return true;

            if (allowNeighborTolerance)
            {
                return InClean(px2 - 1, py2) || InClean(px2 + 1, py2) ||
                       InClean(px2, py2 - 1) || InClean(px2, py2 + 1);
            }
            return false;
        }

        private static int CleanResidualIndustryPropsInChunkData(ChunkData cd, IronCitadelSite site)
        {
            if (cd == null || site == null || cd.terrainObjectList == null) return 0;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.CleanGroundMask == null) return 0;

            int offX = (cd.coordinateX - site.OriginChunk.x) * cw;
            int offY = (cd.coordinateY - site.OriginChunk.y) * ch;
            int halfW = cw / 2;
            int halfH = ch / 2;
            int removed = 0;

            for (int i = cd.terrainObjectList.Count - 1; i >= 0; i--)
            {
                var t = cd.terrainObjectList[i];
                if (t == null || t.isPlayerBuilt) continue;
                string g = t.terrainObejctGUID;
                if (IsProtectedNemesisFixtureGuid(g) || t.objectAttrId == 230) continue;

                bool isWildInd = IsWildIndustryPropGuid(g);
                bool isVanillaNat = !isWildInd && IsVanillaWildTreeOrRockAttrId(t.objectAttrId);
                if (!isWildInd && !isVanillaNat) continue;

                if (IsLocalTileInCleanGrid(
                    layout, offX, offY, halfW, halfH,
                    t.localCoordinateX, t.localCoordinateY, t.localPositionX, t.localPositionY,
                    allowNeighborTolerance: isWildInd))
                {
                    cd.terrainObjectList.RemoveAt(i);
                    removed++;
                }
            }
            return removed;
        }

        private static int DestroyResidualWildPropsInCitadelChunk(
            BasicChunk chunk, ChunkData cd, IronCitadelSite site, bool onlyWildTreesAndIndustry)
        {
            if (cd == null || site == null) return 0;
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.CleanGroundMask == null) return 0;

            int offX = (cd.coordinateX - site.OriginChunk.x) * cw;
            int offY = (cd.coordinateY - site.OriginChunk.y) * ch;
            int halfW = cw / 2;
            int halfH = ch / 2;
            int fw = layout.FullW;
            int fh = layout.FullH;
            Vector2 oMin = site.GetOriginWorldMin(cw, ch);
            int removed = 0;

            try
            {
                var localObjs = new List<TerrainObject>(64);
                CollectTerrainObjectsInChunk(chunk, cd, localObjs);
                for (int i = 0; i < localObjs.Count; i++)
                {
                    var to = localObjs[i];
                    if (to == null || to.objectData == null || to.objectData.isPlayerBuilt) continue;

                    var tod = to.objectData;
                    string g = tod.terrainObejctGUID;
                    int aid = tod.objectAttrId;
                    if (IsProtectedNemesisFixtureGuid(g) || aid == 230) continue;

                    bool isWildInd = IsWildIndustryPropGuid(g);
                    if (onlyWildTreesAndIndustry && !isWildInd && !IsVanillaWildTreeOrRockAttrId(aid))
                        continue;

                    Vector2 wp = to.transform.position;
                    int wxGx = Mathf.FloorToInt(wp.x - oMin.x);
                    int wyGy = Mathf.FloorToInt(wp.y - oMin.y);
                    bool hitWorld = wxGx >= 0 && wxGx < fw && wyGy >= 0 && wyGy < fh && layout.CleanGroundMask[wxGx, wyGy];
                    bool hitLocal = IsLocalTileInCleanGrid(
                        layout, offX, offY, halfW, halfH,
                        tod.localCoordinateX, tod.localCoordinateY, tod.localPositionX, tod.localPositionY,
                        allowNeighborTolerance: isWildInd);
                    if (!hitWorld && !hitLocal) continue;

                    IntPtr todPtr = tod.Pointer;
                    string guidCopy = g;
                    try { cd.RemoveTerrainObjectFromTemp(to); } catch { }
                    try { to.DetachAndDestroy(); } catch { }
                    if (cd.terrainObjectList != null)
                    {
                        for (int k = cd.terrainObjectList.Count - 1; k >= 0; k--)
                        {
                            var item = cd.terrainObjectList[k];
                            if (item == null || item.isPlayerBuilt) continue;
                            if (item.Pointer == todPtr || (!string.IsNullOrEmpty(guidCopy) && item.terrainObejctGUID == guidCopy))
                            {
                                cd.terrainObjectList.RemoveAt(k);
                            }
                        }
                    }
                    removed++;
                }
            }
            catch { }

            removed += CleanResidualIndustryPropsInChunkData(cd, site);
            return removed;
        }

        private static void SweepResidualWildTreesAndOresInSite(IronCitadelSite site, MapController mc)
        {
            if (site == null || mc == null) return;
            int totalRemoved = 0;
            for (int dy = 0; dy < site.HeightChunks; dy++)
            {
                for (int dx = 0; dx < site.WidthChunks; dx++)
                {
                    var coord = new Vector2Int(site.OriginChunk.x + dx, site.OriginChunk.y + dy);
                    var bc = mc.GetChunkByCoordinate(coord);
                    if (bc == null || bc.chunkData == null) continue;
                    var cd = bc.chunkData;
                    bool propChanged = false;
                    if (cd.GetProperty(PROP_ZIND_POPULATED) != "1")
                    {
                        cd.SetProperty(PROP_ZIND_POPULATED, "1");
                        propChanged = true;
                    }
                    int removed = DestroyResidualWildPropsInCitadelChunk(bc, cd, site, onlyWildTreesAndIndustry: true);
                    totalRemoved += removed;
                    if (propChanged || removed > 0)
                    {
                        try { cd.SaveChunk(true); } catch { }
                    }
                }
            }
            if (totalRemoved > 0)
            {
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 巡检并清除了 {site.DisplayName} 大院内事后侵入的野生树木/矿石 x{totalRemoved}。");
            }
        }

        private static void CleanMilitaryGroundAndGrass(
            ChunkData cd, IronCitadelSite site, int dx, int dy, int cw, int ch, bool preservePlayerBuilt)
        {
            if (cd == null || site == null) return;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.CleanGroundMask == null) return;

            int offX = dx * cw;
            int offY = dy * ch;
            int halfW = cw / 2;
            int halfH = ch / 2;
            int minWx = site.OriginChunk.x * cw - halfW;
            int minWy = site.OriginChunk.y * ch - halfH;
            int fw = layout.FullW;
            int fh = layout.FullH;
            var coord = new Vector2Int(cd.coordinateX, cd.coordinateY);

            bool InCleanGrid(int px, int py) => px >= 0 && px < fw && py >= 0 && py < fh && layout.CleanGroundMask[px, py];

            // 1. Clear TerrainObjectData (dual localCoordinate + localPosition check with wild industry tolerance)
            if (cd.terrainObjectList != null)
            {
                for (int i = cd.terrainObjectList.Count - 1; i >= 0; i--)
                {
                    var t = cd.terrainObjectList[i];
                    if (t == null) { cd.terrainObjectList.RemoveAt(i); continue; }
                    if (t.isPlayerBuilt) continue;

                    string g = t.terrainObejctGUID;
                    if (IsLegacyCitadelWallGuid(g))
                    {
                        cd.terrainObjectList.RemoveAt(i);
                        continue;
                    }
                    if (preservePlayerBuilt && (IsProtectedNemesisFixtureGuid(g) || t.objectAttrId == 230))
                    {
                        continue;
                    }

                    if (IsLocalTileInCleanGrid(
                        layout, offX, offY, halfW, halfH,
                        t.localCoordinateX, t.localCoordinateY, t.localPositionX, t.localPositionY,
                        allowNeighborTolerance: IsWildIndustryPropGuid(g)))
                    {
                        cd.terrainObjectList.RemoveAt(i);
                    }
                }
            }

            // 2. Clear surface decal tiles (CHUNK-LOCAL coords [-48..47])
            try
            {
                if (cd.surfaceDecalTileDataList != null)
                {
                    for (int i = cd.surfaceDecalTileDataList.Count - 1; i >= 0; i--)
                    {
                        var d = cd.surfaceDecalTileDataList[i];
                        if (d == null) { cd.surfaceDecalTileDataList.RemoveAt(i); continue; }
                        int px = offX + d.coordinateX + halfW;
                        int py = offY + d.coordinateY + halfH;
                        if (InCleanGrid(px, py))
                        {
                            if (cd.surfaceDecalTileDataDic != null)
                                cd.surfaceDecalTileDataDic.Remove(new Vector2Int(d.coordinateX, d.coordinateY));
                            cd.surfaceDecalTileDataList.RemoveAt(i);
                        }
                    }
                }
            }
            catch { }

            // 3. Clear ground decals / oil stains / craters (WORLD coords)
            try
            {
                if (cd.groundDecalList != null)
                {
                    for (int i = cd.groundDecalList.Count - 1; i >= 0; i--)
                    {
                        var gdec = cd.groundDecalList[i];
                        if (gdec == null) { cd.groundDecalList.RemoveAt(i); continue; }
                        int px = Mathf.FloorToInt(gdec.posX - minWx);
                        int py = Mathf.FloorToInt(gdec.posY - minWy);
                        if (InCleanGrid(px, py)) cd.groundDecalList.RemoveAt(i);
                    }
                }
            }
            catch { }

            // 4. Clear tile burn/mud/scorched status (WORLD tile coords)
            try
            {
                if (cd.tileStatusList != null)
                {
                    bool removedStatus = false;
                    for (int i = cd.tileStatusList.Count - 1; i >= 0; i--)
                    {
                        var ts = cd.tileStatusList[i];
                        if (ts == null) { cd.tileStatusList.RemoveAt(i); continue; }
                        int px = ts.coordinateX - minWx;
                        int py = ts.coordinateY - minWy;
                        if (InCleanGrid(px, py))
                        {
                            cd.tileStatusList.RemoveAt(i);
                            removedStatus = true;
                        }
                    }
                    if (removedStatus) cd.ClearTileStateEffects();
                }
            }
            catch { }

            // 5. Clear non-player wrecked/abandoned vehicles inside military base (WORLD coords)
            try
            {
                if (cd.vehicleDataList != null)
                {
                    for (int i = cd.vehicleDataList.Count - 1; i >= 0; i--)
                    {
                        var vd = cd.vehicleDataList[i];
                        if (vd == null) { cd.vehicleDataList.RemoveAt(i); continue; }
                        if (vd.isPlayersVehicle) continue;
                        int px = Mathf.FloorToInt(vd.coordinateX - minWx);
                        int py = Mathf.FloorToInt(vd.coordinateY - minWy);
                        if (InCleanGrid(px, py)) cd.vehicleDataList.RemoveAt(i);
                    }
                }
            }
            catch { }

            // 6. Clear random wild floor junk items while preserving player drops/deployed gear (WORLD coords)
            try
            {
                if (cd.groundItemdataList != null)
                {
                    for (int i = cd.groundItemdataList.Count - 1; i >= 0; i--)
                    {
                        var it = cd.groundItemdataList[i];
                        if (it == null) { cd.groundItemdataList.RemoveAt(i); continue; }
                        if (it.dropByPlayer || it.playerCollectedFlag || it.deployedFlag) continue;
                        int px = Mathf.FloorToInt(it.position.x - minWx);
                        int py = Mathf.FloorToInt(it.position.y - minWy);
                        if (InCleanGrid(px, py)) cd.groundItemdataList.RemoveAt(i);
                    }
                }
            }
            catch { }

            // 7. Strip legacy paved vines & permanently ban wild grass across CleanGroundMask
            try { MapController.instance?.CleanLegacyPavedGroundVines(cd); } catch { }
            EnsureRuntimeGrassBanForChunk(cd, site, coord);

            // 8. Purge vanilla zombie spawn quotas & stale monster records across the entire citadel chunk
            cd.targetMonsterNumber = 0;
            cd.targetAnimalNumber = 0;
            cd.facilityGarrisonGenerated = true;
            try { BasicChunk.WriteFirstSpawnOwed(cd, 0, 0); } catch { }
            try
            {
                var scd = GameController.instance?.gameData?.mapData?.GetSimpleChunkDataByCoordinate(coord);
                if (scd != null)
                {
                    scd.chunkType = ChunkType.Field;
                    scd.monsterNumber = 0;
                }
            }
            catch { }
            try
            {
                if (cd.monsterDataList != null && cd.monsterDataList.Count > 0)
                {
                    cd.monsterDataList.Clear();
                }
            }
            catch { }
        }

        private static void RepaintCompoundSurfaceTiles(ChunkData cd, IronCitadelSite site, int dx, int dy, int cw, int ch)
        {
            if (cd == null || site == null) return;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null) return;

            int offX = dx * cw;
            int offY = dy * ch;
            int halfW = cw / 2;
            int halfH = ch / 2;

            int slabId = MapController.hordeCampSlabTileId > 0
                ? MapController.hordeCampSlabTileId
                : (MapController.forecourtSlabTileId > 0
                    ? MapController.forecourtSlabTileId
                    : (MapController.fortressFloorTileId > 0 ? MapController.fortressFloorTileId : 1));
            int indoorFloorId = MapController.fortressFloorTileId > 0
                ? MapController.fortressFloorTileId
                : (MapController.hordeCampFloorTileId > 0 ? MapController.hordeCampFloorTileId : slabId);
            int roadId = 1;
            int sidewalkId = MapController.FrontPathTileId > 0 ? MapController.FrontPathTileId : 2;
            int lawnId = MapController.LawnDirtTileId > 0 ? MapController.LawnDirtTileId : 11;

            // Remove stale legacy compound pavement tiles in outer corners retracted from Rev 10 -> Rev 11
            if (cd.surfaceTileDataList != null)
            {
                for (int i = cd.surfaceTileDataList.Count - 1; i >= 0; i--)
                {
                    var m = cd.surfaceTileDataList[i];
                    if (m == null) { cd.surfaceTileDataList.RemoveAt(i); continue; }
                    int gx = offX + (m.coordinateX + halfW);
                    int gy = offY + (m.coordinateY + halfH);
                    if (gx < 0 || gx >= layout.FullW || gy < 0 || gy >= layout.FullH) continue;
                    if (!layout.CleanGroundMask[gx, gy] || layout.RoadMask[gx, gy] || layout.YardMask[gx, gy]) continue;
                    int tid = m.tileId;
                    if (tid == slabId || tid == 12 || tid == 13 || tid == 3 || tid == 2 || tid == 11)
                        cd.surfaceTileDataList.RemoveAt(i);
                }
            }

            for (int py = 0; py < ch; py++)
            {
                int ly = py - halfH;
                for (int px = 0; px < cw; px++)
                {
                    int lx = px - halfW;
                    int gx = offX + px;
                    int gy = offY + py;
                    if (layout.BuildingMask != null && layout.BuildingMask[gx, gy]) SetChunkSurfaceTile(cd, lx, ly, indoorFloorId);
                    else if (layout.RoadMask[gx, gy]) SetChunkSurfaceTile(cd, lx, ly, roadId);
                    else if (layout.SidewalkMask != null && layout.SidewalkMask[gx, gy]) SetChunkSurfaceTile(cd, lx, ly, sidewalkId);
                    else if (layout.LawnMask != null && layout.LawnMask[gx, gy]) SetChunkSurfaceTile(cd, lx, ly, lawnId);
                    else if (layout.YardMask[gx, gy]) SetChunkSurfaceTile(cd, lx, ly, slabId);
                }
            }
        }

        private static void BuildCitadelSubChunk(GameController gc, ChunkData cd, IronCitadelSite site, Vector2Int coord)
        {
            ResolveVanillaTerrainIds(gc);
            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            int halfW = cw / 2;
            int halfH = ch / 2;
            int subIdx = site.GetSubChunkIndex(coord);
            int dx = coord.x - site.OriginChunk.x;
            int dy = coord.y - site.OriginChunk.y;
            int offX = dx * cw;
            int offY = dy * ch;

            var layout = site.EnsureLayout(cw, ch);

            // Clear vanilla buildings & scrub compound/firebreak ground cleanly
            if (cd.buildingDataList != null) cd.buildingDataList.Clear();
            if (cd.blockDataList != null) cd.blockDataList.Clear();
            CleanMilitaryGroundAndGrass(cd, site, dx, dy, cw, ch, preservePlayerBuilt: false);

            // Keep chunkType as clean Field so vanilla MilitaryBase/Fortress POI garrison & mech spawners never activate here
            ForceWildernessChunkTypeAndClearVanillaMonsters(cd, coord);

            // 1. Paint clean regular military concrete slabs & asphalt road arteries in centered [-48..47] frame
            RepaintCompoundSurfaceTiles(cd, site, dx, dy, cw, ch);

            // 2. Build true multi-story HD custom voxel Iron Order buildings (walls, slabs, windows, megadoors, stairs)
            NemesisVoxelFortressBuilder.StampVoxelBuildingsForChunk(cd, site, coord, resetChunkBeforeStamp: true);

            // 3. Place open-air Power Substation Generator, Indoor Vault Crates & Building Interior Safe Furniture
            PlaceSiteFixturesForSubChunk(gc, cd, site, coord, cw, ch);
            PlaceCustomBuildingInteriorsForSubChunk(gc, cd, site, coord, cw, ch);

            cd.RefreshTileDictionary();
            cd.SetProperty(PROP_CITADEL_BUILT, "1");
            cd.SetProperty(PROP_CITADEL_REV, CURRENT_CITADEL_REV);
            cd.SetProperty(PROP_CITADEL_SITE_ID, site.SiteId);
            cd.SetProperty(PROP_ZIND_POPULATED, "1");
            if (subIdx >= 0) site.BuiltChunkMask |= (1 << subIdx);
            SaveWorldPlan();

            try { cd.SaveChunk(true); } catch { }
            try
            {
                var mc = MapController.instance;
                if (mc != null && mc.dataInitialized)
                {
                    var tex = mc.GenerateMapTexture(cd);
                    if (tex != null)
                    {
                        StampCustomBuildingsOnMapTexture(tex, site, dx, dy, cw, ch);
                        mc.ReplaceChunkTexture(coord, tex);
                    }
                }
            }
            catch { }

            ZedNemesisPlugin.LogSource?.LogInfo(
                $"[ZedNemesis] 已筑造全自制 2.5D 钢铁秩序基地 v{CURRENT_CITADEL_REV} {site.SiteId} @ {coord} (sub={dx},{dy}, 自制建筑={layout.Buildings.Count}栋, 模块围墙={layout.PerimeterWalls.Count}段)");
        }

        private static void SetChunkSurfaceTile(ChunkData cd, int lx, int ly, int tileId)
        {
            if (cd == null || tileId <= 0) return;
            var pos = new Vector2Int(lx, ly);
            var existing = cd.GetSurfaceTileByLocalCoordinate(pos);
            if (existing != null)
            {
                existing.tileId = tileId;
                return;
            }
            if (cd.surfaceTileDataList == null)
            {
                cd.surfaceTileDataList = new Il2CppSystem.Collections.Generic.List<M_TileData>();
            }
            var m = new M_TileData();
            m.coordinateX = lx;
            m.coordinateY = ly;
            m.tileId = tileId;
            cd.surfaceTileDataList.Add(m);
        }

        private static void ScrubLegacyFactoryPropsAndSigns(ChunkData cd)
        {
            if (cd == null || cd.buildingDataList == null) return;
            try
            {
                for (int i = 0; i < cd.buildingDataList.Count; i++)
                {
                    var bd = cd.buildingDataList[i];
                    if (bd == null) continue;
                    bd.signId = -1;
                    var outList = bd.outsideTerrainObjectList;
                    if (outList != null)
                    {
                        for (int k = outList.Count - 1; k >= 0; k--)
                        {
                            var t = outList[k];
                            if (t == null) { outList.RemoveAt(k); continue; }
                            if (t.isPlayerBuilt) continue;
                            int aid = t.objectAttrId;
                            if (aid == 85 || aid == 358 || aid == 255 || aid == 270 || aid == 661)
                                outList.RemoveAt(k);
                        }
                    }
                }
            }
            catch { }
        }

        private static bool _roomLootIdsResolved;
        private static readonly List<int> _medItemIds = new List<int>(8);
        private static readonly List<int> _toolItemIds = new List<int>(8);
        private static readonly List<int> _rationItemIds = new List<int>(8);

        private static void ResolveRoomLootIds(ItemManager im)
        {
            if (_roomLootIdsResolved || im == null || im.itemAttrDic == null) return;
            _roomLootIdsResolved = true;
            try
            {
                foreach (var kv in im.itemAttrDic)
                {
                    int itemId = kv.Key;
                    var attr = kv.Value;
                    if (attr == null || itemId <= 0) continue;
                    string en = (attr.ItemName_EN ?? string.Empty).ToLowerInvariant();
                    string cn = attr.ItemName ?? string.Empty;
                    if (en.Contains("wood") && itemId <= 0) continue;

                    if (en.Contains("bandage") || en.Contains("first aid") || en.Contains("medkit") ||
                        cn.Contains("绷带") || cn.Contains("急救") || cn.Contains("医药"))
                    {
                        if (_medItemIds.Count < 8) _medItemIds.Add(itemId);
                    }
                    else if (en.Contains("battery") || en.Contains("circuit") || en.Contains("electronic") ||
                             en.Contains("screw") || en.Contains("wire") ||
                             cn.Contains("电池") || cn.Contains("电路") || cn.Contains("电子") || cn.Contains("零件"))
                    {
                        if (_toolItemIds.Count < 8) _toolItemIds.Add(itemId);
                    }
                    else if (en.Contains("ration") || en.Contains("canned") || en.Contains("water") ||
                             cn.Contains("罐头") || cn.Contains("口粮") || cn.Contains("饮用水"))
                    {
                        if (_rationItemIds.Count < 8) _rationItemIds.Add(itemId);
                    }
                }
            }
            catch { }
        }

        private static void PopulateRoomContainerLoot(InventoryData inv, ItemManager im, string roleTag)
        {
            if (inv == null || im == null) return;
            try
            {
                ResolveRoomLootIds(im);
                if (inv.itemList == null) inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                inv.itemList.Clear();

                void TryAdd(int itemId, int minCnt, int maxCnt, float chance = 1f)
                {
                    if (itemId <= 0 || UnityEngine.Random.value > chance) return;
                    int cnt = UnityEngine.Random.Range(minCnt, maxCnt + 1);
                    var it = NemesisFactionAndGear.CreateFullItem(im, itemId, cnt);
                    if (it != null) inv.TryAddItem(it, false, true);
                }

                void TryAddFromPool(List<int> pool, int fallbackId, int minCnt, int maxCnt, float chance = 0.85f)
                {
                    int picked = pool != null && pool.Count > 0
                        ? pool[UnityEngine.Random.Range(0, pool.Count)]
                        : fallbackId;
                    TryAdd(picked, minCnt, maxCnt, chance);
                }

                switch (roleTag)
                {
                    case "MedPost":
                        TryAddFromPool(_medItemIds, 59, 1, 3, 1.0f);
                        TryAddFromPool(_medItemIds, 35, 2, 4, 0.90f);
                        TryAdd(59, 1, 2, 0.75f);
                        TryAdd(35, 1, 3, 0.80f);
                        break;

                    case "ArmoryVault":
                        TryAdd(102, 12, 24, 0.95f);
                        TryAdd(106, 6, 15, 0.85f);
                        TryAdd(600, 1, 2, 0.75f);
                        TryAdd(221, 1, 2, 0.55f);
                        break;

                    case "MainCommand":
                        TryAdd(221, 1, 2, 0.85f);
                        TryAdd(59, 1, 3, 0.85f);
                        TryAdd(106, 6, 12, 0.80f);
                        TryAddFromPool(_toolItemIds, 31, 1, 3, 0.75f);
                        break;

                    case "PowerHouse":
                    case "Hangar":
                        TryAddFromPool(_toolItemIds, 36, 1, 3, 0.95f);
                        TryAddFromPool(_toolItemIds, 31, 1, 3, 0.85f);
                        TryAdd(35, 1, 3, 0.70f);
                        TryAdd(600, 1, 1, 0.45f);
                        break;

                    case "IntelCenter":
                        TryAdd(221, 1, 2, 0.85f);
                        TryAddFromPool(_toolItemIds, 36, 1, 3, 0.85f);
                        TryAdd(106, 6, 12, 0.75f);
                        TryAdd(59, 1, 2, 0.65f);
                        break;

                    case "Bastion":
                        TryAdd(102, 10, 20, 0.90f);
                        TryAdd(101, 10, 20, 0.85f);
                        TryAdd(59, 1, 2, 0.75f);
                        TryAdd(600, 1, 1, 0.50f);
                        break;

                    case "Barracks":
                    default:
                        TryAddFromPool(_rationItemIds, 35, 1, 3, 0.95f);
                        TryAdd(101, 10, 20, 0.75f);
                        TryAdd(59, 1, 2, 0.65f);
                        TryAdd(31, 1, 2, 0.65f);
                        break;
                }

                inv.SetOccupyDataDirty();
            }
            catch { }
        }

        private static void PlaceCustomBuildingInteriorsForSubChunk(
            GameController gc, ChunkData cd, IronCitadelSite site, Vector2Int coord, int cw, int ch)
        {
            if (gc == null || cd == null || site == null) return;
            var layout = site.EnsureLayout(cw, ch);
            if (layout == null || layout.Buildings == null) return;

            int dx = coord.x - site.OriginChunk.x;
            int dy = coord.y - site.OriginChunk.y;
            int offX = dx * cw;
            int offY = dy * ch;
            int halfW = cw / 2;
            int halfH = ch / 2;

            var occupied = new HashSet<long>();
            for (int i = 0; i < layout.VaultTiles.Count; i++)
            {
                var vt = layout.VaultTiles[i];
                occupied.Add(((long)vt.X << 32) | (uint)vt.Y);
            }
            if (WorldPosInChunk(site.PowerGenWorldPos, coord, cw, ch, out int pgLx, out int pgLy))
            {
                occupied.Add(((long)(offX + pgLx + halfW) << 32) | (uint)(offY + pgLy + halfH));
            }
            if (cd.terrainObjectList != null)
            {
                for (int i = 0; i < cd.terrainObjectList.Count; i++)
                {
                    var t = cd.terrainObjectList[i];
                    if (t == null) continue;
                    if (t.isPlayerBuilt || IsProtectedNemesisFixtureGuid(t.terrainObejctGUID))
                    {
                        int tx = offX + t.localCoordinateX + halfW;
                        int ty = offY + t.localCoordinateY + halfH;
                        occupied.Add(((long)tx << 32) | (uint)ty);
                    }
                }
            }

            var im = ItemManager.instance;
            int fCounter = 0;

            void PlaceFurn(
                PlacedBuildingSpec b, int bIdx, int gx, int gy,
                int attrId, bool isStorage, string customTitle)
            {
                if (attrId <= 0 || gc.terrainObjectAttrDic == null) return;
                if (!gc.terrainObjectAttrDic.TryGetValue(attrId, out var attr) || attr == null) return;

                // Enforce Pitfall #15.55: never spawn non-StorageBox production objects passively
                if (!isStorage && attr.isProductionObject) return;
                if (isStorage && (!attr.isProductionObject || attr.productionObjectType != ProductionObjectType.StorageBox)) return;

                int lx = gx - offX - halfW;
                int ly = gy - offY - halfH;
                if (lx < -halfW || lx >= halfW || ly < -halfH || ly >= halfH) return;

                long occKey = ((long)gx << 32) | (uint)gy;
                if (occupied.Contains(occKey)) return;
                occupied.Add(occKey);

                string guid = $"nemesis_furn_{site.SiteId}_{bIdx}_{fCounter++}";
                var tod = AddStaticProp(gc, cd, attrId, lx, ly, isStorage ? 1200f : 800f, guid);
                if (tod == null) return;

                if (!string.IsNullOrEmpty(customTitle)) tod.customName = customTitle;
                if (isStorage)
                {
                    var inv = new InventoryData();
                    inv.inventoryId = guid;
                    inv.inventorySizeX = 8;
                    inv.inventorySizeY = 6;
                    inv.inventorySize = new Vector2Int(8, 6);
                    inv.inventoryTitleName = !string.IsNullOrEmpty(customTitle) ? customTitle : (b.LabelCn + "储物柜");
                    inv.inspected = true;
                    inv.isLocked = false;
                    if (im != null) PopulateRoomContainerLoot(inv, im, b.RoleTag);
                    tod.inventoryData = inv;
                }
            }

            for (int bIdx = 0; bIdx < layout.Buildings.Count; bIdx++)
            {
                var b = layout.Buildings[bIdx];
                if (b == null || b.QuadrantDx != dx || b.QuadrantDy != dy) continue;
                if (b.StorageSlots == null) continue;

                for (int sIdx = 0; sIdx < b.StorageSlots.Count; sIdx++)
                {
                    var slot = b.StorageSlots[sIdx];
                    if (slot == null || !slot.IsStorage) continue;

                    int attrId;
                    switch (slot.Kind)
                    {
                        case StorageSlotKind.VaultCrate: attrId = _vaultCrateAttrId; break;
                        case StorageSlotKind.ToolBox: attrId = _toolBoxAttrId; break;
                        case StorageSlotKind.MedBox: attrId = _medBoxAttrId; break;
                        case StorageSlotKind.MilitaryLocker:
                        default: attrId = _militaryLockerAttrId; break;
                    }
                    PlaceFurn(b, bIdx, b.X + slot.LocalX, b.Y + slot.LocalY, attrId, true, slot.TitleCn);
                }
            }
        }

        private static void StampCustomBuildingsOnMapTexture(
            Texture2D tex, IronCitadelSite site, int dx, int dy, int cw, int ch)
        {
            if (tex == null || !tex.isReadable || site == null) return;
            try
            {
                var layout = site.EnsureLayout(cw, ch);
                if (layout == null || layout.Buildings == null) return;

                int tw = tex.width;
                int th = tex.height;
                int offX = dx * cw;
                int offY = dy * ch;
                bool touched = false;

                Color roadMapCol = new Color(0.20f, 0.21f, 0.23f, 1f);
                Color lawnMapCol = new Color(0.28f, 0.36f, 0.23f, 1f);
                for (int py = 0; py < th; py++)
                {
                    int gyTile = Mathf.Clamp(Mathf.FloorToInt((py + 0.5f) * ch / (float)th), 0, ch - 1) + offY;
                    if (gyTile < 0 || gyTile >= layout.FullH) continue;
                    for (int px = 0; px < tw; px++)
                    {
                        int gxTile = Mathf.Clamp(Mathf.FloorToInt((px + 0.5f) * cw / (float)tw), 0, cw - 1) + offX;
                        if (gxTile < 0 || gxTile >= layout.FullW) continue;
                        if (layout.BuildingMask[gxTile, gyTile]) continue;
                        if (layout.RoadMask[gxTile, gyTile])
                        {
                            tex.SetPixel(px, py, roadMapCol);
                            touched = true;
                        }
                        else if (layout.LawnMask != null && layout.LawnMask[gxTile, gyTile])
                        {
                            tex.SetPixel(px, py, lawnMapCol);
                            touched = true;
                        }
                    }
                }

                for (int i = 0; i < layout.Buildings.Count; i++)
                {
                    var b = layout.Buildings[i];
                    if (b == null) continue;
                    int gx0 = Math.Max(offX, b.X);
                    int gy0 = Math.Max(offY, b.Y);
                    int gx1 = Math.Min(offX + cw - 1, b.X + b.W - 1);
                    int gy1 = Math.Min(offY + ch - 1, b.Y + b.H - 1);
                    if (gx0 > gx1 || gy0 > gy1) continue;

                    int lx0 = b.X - offX;
                    int ly0 = b.Y - offY;
                    int px0 = Mathf.Clamp(Mathf.FloorToInt((gx0 - offX) * tw / (float)cw), 0, tw - 1);
                    int py0 = Mathf.Clamp(Mathf.FloorToInt((gy0 - offY) * th / (float)ch), 0, th - 1);
                    int px1 = Mathf.Clamp(Mathf.CeilToInt((gx1 + 1 - offX) * tw / (float)cw) - 1, px0, tw - 1);
                    int py1 = Mathf.Clamp(Mathf.CeilToInt((gy1 + 1 - offY) * th / (float)ch) - 1, py0, th - 1);

                    Color fillCol;
                    switch (b.RoleTag)
                    {
                        case "MainCommand": fillCol = new Color(0.24f, 0.31f, 0.39f, 1f); break;
                        case "Hangar":      fillCol = new Color(0.22f, 0.27f, 0.33f, 1f); break;
                        case "Barracks":    fillCol = new Color(0.30f, 0.34f, 0.28f, 1f); break;
                        case "MedPost":     fillCol = new Color(0.45f, 0.47f, 0.49f, 1f); break;
                        case "ArmoryVault": fillCol = new Color(0.36f, 0.28f, 0.22f, 1f); break;
                        case "IntelCenter": fillCol = new Color(0.20f, 0.34f, 0.40f, 1f); break;
                        case "Bastion":     fillCol = new Color(0.32f, 0.30f, 0.28f, 1f); break;
                        default:            fillCol = new Color(0.27f, 0.29f, 0.32f, 1f); break;
                    }
                    Color borderCol = new Color(0.14f, 0.16f, 0.18f, 1f);
                    Color doorCol = new Color(0.71f, 0.53f, 0.19f, 1f);
                    var bp = b.IsVoxelFortress ? VoxelBlueprintCatalog.GetBlueprint(b.VoxelBlueprintTag) : null;

                    int doorLocalCenterX = b.DoorAnchor.X - b.X;
                    int doorHalfPx = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(2, b.DoorWidthTiles) * tw / (float)(cw * 2)));
                    int doorWorldPx = Mathf.Clamp(Mathf.RoundToInt((lx0 + doorLocalCenterX + 0.5f) * tw / (float)cw), 0, tw - 1);
                    int doorTileY = (bp != null && bp.Doors != null && bp.Doors.Count > 0) ? bp.Doors[0].Y : 0;

                    for (int py = py0; py <= py1; py++)
                    {
                        int gyTile = Mathf.Clamp(Mathf.FloorToInt((py + 0.5f) * ch / (float)th) + offY, gy0, gy1);
                        int ty = gyTile - b.Y;
                        for (int px = px0; px <= px1; px++)
                        {
                            int gxTile = Mathf.Clamp(Mathf.FloorToInt((px + 0.5f) * cw / (float)tw) + offX, gx0, gx1);
                            int tx = gxTile - b.X;

                            if (bp != null && !bp.HasCell(bp.FloorCells, tx, ty))
                                continue;

                            bool isBorder;
                            if (bp != null)
                            {
                                isBorder = !bp.HasCell(bp.FloorCells, tx - 1, ty) ||
                                           !bp.HasCell(bp.FloorCells, tx + 1, ty) ||
                                           !bp.HasCell(bp.FloorCells, tx, ty - 1) ||
                                           !bp.HasCell(bp.FloorCells, tx, ty + 1);
                            }
                            else
                            {
                                isBorder = px == px0 || px == px1 || py == py0 || py == py1;
                            }

                            Color c = isBorder ? borderCol : fillCol;
                            if (ty == doorTileY && Mathf.Abs(px - doorWorldPx) <= doorHalfPx)
                            {
                                c = doorCol;
                            }
                            else if ((b.VoxelBlueprintTag == "Voxel_BarracksMed" && tx >= 15 && tx <= 19 && ty >= 9 && ty <= 13 &&
                                      ((Mathf.Abs(tx - 17) <= 1 && ty == 11) || (tx == 17 && Mathf.Abs(ty - 11) <= 1))) ||
                                     (b.VoxelBlueprintTag == "Voxel_FieldHospital" && tx >= 10 && tx <= 14 && ty >= 8 && ty <= 12 &&
                                      ((Mathf.Abs(tx - 12) <= 1 && ty == 10) || (tx == 12 && Mathf.Abs(ty - 10) <= 1))))
                            {
                                c = new Color(0.62f, 0.21f, 0.21f, 1f);
                            }
                            tex.SetPixel(px, py, c);
                        }
                    }
                    touched = true;
                }

                if (touched) tex.Apply(false, false);
            }
            catch { }
        }

        private static void PlaceSiteFixturesForSubChunk(
            GameController gc, ChunkData cd, IronCitadelSite site, Vector2Int coord, int cw, int ch)
        {
            // Watchtower / Sandbag / FuelBarrel / Hedgehog / Radar / AmmoStack are rendered & physically simulated
            // by NemesisTacticalProps with crisp pixel sprites & caliber/blast ballistics.
            // Native TerrainObjectData is reserved for open-air Power Substation Generator & Dual-Track Vault Crates.

            // 1. Place Main Power Substation Generator in this chunk
            if (WorldPosInChunk(site.PowerGenWorldPos, coord, cw, ch, out int gx, out int gy))
            {
                if (_powerGenAttrId >= 0)
                {
                    var pTod = AddStaticProp(gc, cd, _powerGenAttrId, gx, gy, site.PowerCut ? 1f : 2400f, site.PowerGenGuid);
                    if (pTod != null)
                    {
                        pTod.customName = "钢铁秩序·高压主发电机组";
                    }
                }
            }

            // 4. Place Citadel Vault Crates with ZedArsenal / Vanilla dual-track loot
            bool isHq = site.Kind == CitadelSiteKind.CitadelHq2x2;
            var im = ItemManager.instance;
            for (int i = 0; i < site.VaultWorldPositions.Count; i++)
            {
                Vector2 vp = site.VaultWorldPositions[i];
                if (!WorldPosInChunk(vp, coord, cw, ch, out int vx, out int vy)) continue;
                if (_vaultCrateAttrId < 0) continue;

                string vGuid = (i < site.VaultGuids.Count) ? site.VaultGuids[i] : ("nemesis_vault_" + site.SiteId + "_" + i);
                var vTod = AddStaticProp(gc, cd, _vaultCrateAttrId, vx, vy, 2600f, vGuid);
                if (vTod != null)
                {
                    vTod.customName = isHq ? "铁幕司令部·特级军械金库" : "钢铁前哨·密码军械箱";
                    var inv = new InventoryData();
                    inv.inventoryId = vGuid;
                    inv.inventorySizeX = 10;
                    inv.inventorySizeY = 8;
                    inv.inventorySize = new Vector2Int(10, 8);
                    inv.inventoryTitleName = vTod.customName;
                    inv.inspected = true;
                    inv.isLocked = !site.PowerCut && !site.BossDefeated;
                    if (im != null)
                    {
                        NemesisFactionAndGear.PopulateCitadelVaultCrate(inv, im, isHq);
                    }
                    vTod.inventoryData = inv;
                }
            }
        }

        private static bool WorldPosInChunk(Vector2 worldPos, Vector2Int coord, int cw, int ch, out int lx, out int ly)
        {
            int halfW = cw / 2;
            int halfH = ch / 2;
            int wx = Mathf.FloorToInt(worldPos.x);
            int wy = Mathf.FloorToInt(worldPos.y);
            lx = wx - coord.x * cw;
            ly = wy - coord.y * ch;
            return lx >= -halfW && lx < halfW && ly >= -halfH && ly < halfH;
        }

        private static TerrainObjectData AddStaticProp(
            GameController gc, ChunkData cd, int attrId, int lx, int ly, float hpOverride, string guid)
        {
            if (gc == null || cd == null || attrId < 0) return null;
            if (gc.terrainObjectAttrDic == null || !gc.terrainObjectAttrDic.TryGetValue(attrId, out var attr) || attr == null)
                return null;

            var tod = new TerrainObjectData(attrId);
            tod.terrainObejctGUID = guid;
            if (attr.isProductionObject)
            {
                tod.productionObjectId = guid;
            }
            tod.hp = hpOverride > 0f ? hpOverride : Mathf.Max(400f, attr.defaultHP);
            tod.direction = 0;
            tod.craftFinishFlag = true;
            tod.isPlayerBuilt = false;
            tod.initFlag = true;
            tod.localCoordinateX = lx;
            tod.localCoordinateY = ly;
            tod.localPositionX = lx + 0.5f;
            tod.localPositionY = ly + 0.5f;
            tod.zLayer = 0;
            tod.standVz = 0;

            cd.AddTerrainObjectData(tod);
            return tod;
        }

        internal static void UnlockSiteVaults(IronCitadelSite site)
        {
            if (site == null) return;
            try
            {
                var all = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                if (all == null) return;
                for (int i = 0; i < all.Length; i++)
                {
                    var to = all[i];
                    if (to == null || to.objectData == null) continue;
                    string guid = to.objectData.terrainObejctGUID;
                    if (string.IsNullOrEmpty(guid)) continue;
                    for (int v = 0; v < site.VaultGuids.Count; v++)
                    {
                        if (guid == site.VaultGuids[v])
                        {
                            if (to.objectData.inventoryData != null)
                            {
                                to.objectData.inventoryData.isLocked = false;
                            }
                            try { to.NetRefreshInteractAfterLockChange(); } catch { }
                        }
                    }
                }
            }
            catch { }
        }

        internal static void AttachMapPanelMarkers(MapPanel panel)
        {
            if (panel == null) return;
            try
            {
                var gc = GameController.instance;
                if (gc != null) EnsureWorldPlan(gc);
                if (!NemesisAssets.IsLoaded) NemesisAssets.EnsureLoaded(ZedNemesisPlugin.ModDirectory);

                Vector2 mapOrigin = panel.MapLocalToWorld(Vector2.zero);
                for (int i = 0; i < CurrentSites.Count; i++)
                {
                    var site = CurrentSites[i];
                    if (site == null || site.AbortedByPlayerBase) continue;

                    string markerName = "NemesisCitadelMarker_" + site.SiteId;
                    if (panel.mapParent != null && panel.mapParent.Find(markerName) != null) continue;

                    Vector2 worldCenter = site.GetWorldCenter();
                    Vector2 anchoredPos = worldCenter - mapOrigin;
                    Sprite sp = site.Kind == CitadelSiteKind.CitadelHq2x2
                        ? NemesisAssets.IronCitadelHqMarkerSprite
                        : NemesisAssets.IronOutpostMarkerSprite;
                    float scale = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 1.35f : 1.0f;

                    var rt = panel.CreateSimpleMapMarker(sp, anchoredPos, scale, 0);
                    if (rt != null)
                    {
                        rt.name = markerName;
                    }
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] AttachMapPanelMarkers warning: " + ex.Message);
            }
        }

        internal static void TickGarrisons(float dt, GameController gc, HumanCharacterController player)
        {
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value)
                return;
            if (gc == null || player == null || player.deadFlag) return;

            EnsureWorldPlan(gc);
            if (CurrentSites.Count == 0) return;

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;

            var mc = MapController.instance;
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var site = CurrentSites[i];
                if (site == null || site.AbortedByPlayerBase) continue;

                if (site.AlarmActive && Time.time >= site.AlarmExpireTime)
                {
                    site.AlarmActive = false;
                }
                if (site.GarrisonCooldown > 0f) site.GarrisonCooldown -= dt;

                float radius = site.GetPerimeterRadius();
                float distToCenter = Vector2.Distance(pPos, site.GetWorldCenter());

                if (distToCenter <= radius + 32f)
                {
                    if (mc == null || mc.IsChunkReadyForPhysics(site.GetWorldCenter()))
                    {
                        if (!site.WildZombiesSweptThisVisit)
                        {
                            SweepResidualWildTreesAndOresInSite(site, mc);
                        }
                        site.VanillaSweepCooldown -= dt;
                        if (site.VanillaSweepCooldown <= 0f)
                        {
                            site.VanillaSweepCooldown = 2.0f;
                            SweepAllVanillaHostilesInsideSite(site, gc);
                        }
                        site.WildZombiesSweptThisVisit = true;
                    }
                }

                if (distToCenter <= radius + 16f && !site.GarrisonSpawned && site.GarrisonCooldown <= 0f)
                {
                    if (mc != null && !mc.IsChunkReadyForPhysics(site.GetWorldCenter()))
                        continue;

                    SpawnSiteGarrison(site, gc);
                    site.GarrisonSpawned = true;
                    site.GarrisonCooldown = 12f;
                }
                else if (distToCenter > radius + 52f)
                {
                    site.WildZombiesSweptThisVisit = false;
                    if (site.GarrisonSpawned)
                    {
                        // Allow repopulation on later visits if Boss not defeated (vanilla style)
                        bool anyAlive = false;
                        for (int h = 0; h < NemesisHumanUnit.LiveHumans.Count; h++)
                        {
                            var hu = NemesisHumanUnit.LiveHumans[h];
                            if (hu != null && hu.IsAlive && hu.SiteId == site.SiteId)
                            {
                                anyAlive = true;
                                break;
                            }
                        }
                        if (!anyAlive)
                        {
                            for (int u = 0; u < NemesisUnitController.LiveUnits.Count; u++)
                            {
                                var mut = NemesisUnitController.LiveUnits[u];
                                if (mut != null && !mut.IsDeadOrDying() && mut.SiteId == site.SiteId)
                                {
                                    anyAlive = true;
                                    break;
                                }
                            }
                        }
                        if (!anyAlive)
                        {
                            site.GarrisonSpawned = false;
                            site.BossSpawnedThisVisit = false;
                            site.DeadWatchtowerSniperIds.Clear();
                            NemesisTacticalProps.RespawnWatchtowerSnipersForSite(site);
                        }
                    }
                }
            }
        }

        private static void SweepAllVanillaHostilesInsideSite(IronCitadelSite site, GameController gc)
        {
            if (site == null || gc == null || gc.characterList == null) return;
            List<BasicCharacterController> toRemove = null;
            try
            {
                var chars = gc.characterList;
                for (int i = 0; i < chars.Count; i++)
                {
                    var bcc = chars[i];
                    if (bcc == null || bcc.deadFlag) continue;
                    if (gc.playerCharacter != null && bcc.Pointer == gc.playerCharacter.Pointer) continue;
                    try { if (BasicCharacterController.IsPlayerSideCharacter(bcc)) continue; } catch { }
                    if (NemesisUnitController.TryGet(bcc, out _)) continue;
                    if (NemesisHumanUnit.TryGet(bcc, out _)) continue;
                    var cd = bcc.characterData;
                    if (cd != null && (NemesisCatalog.IsNemesisName(cd.characterName) || NemesisCatalog.IsNemesisCustomCamp(cd.camp))) continue;

                    Vector2 pos = bcc.transform.position;
                    bool isVanillaHostile =
                        bcc.TryCast<ZombieController>() != null ||
                        bcc.TryCast<MechController>() != null ||
                        bcc.TryCast<FactoryMechController>() != null ||
                        bcc.TryCast<GiantZombieController>() != null ||
                        bcc.TryCast<HordeZombieController>() != null ||
                        bcc.TryCast<CarrionBossController>() != null ||
                        bcc.TryCast<HumanCharacterController_ExoBoss>() != null ||
                        (bcc.TryCast<HumanCharacterController>() != null &&
                         (NemesisCombatEffects.IsVanillaHostileHuman(bcc) || site.ContainsWorldPos(pos, 2f)));
                    if (!isVanillaHostile) continue;

                    if (site.ContainsWorldPos(pos, 12f) || site.ContainsZombieNoSpawnWorldPos(pos))
                    {
                        if (toRemove == null) toRemove = new List<BasicCharacterController>(8);
                        toRemove.Add(bcc);
                    }
                }
            }
            catch { }

            if (toRemove == null || toRemove.Count == 0) return;
            for (int i = 0; i < toRemove.Count; i++)
            {
                var ch = toRemove[i];
                if (ch == null) continue;
                try { gc.RemoveCharacter(ch); } catch { }
                try { if (ch.gameObject != null) UnityEngine.Object.Destroy(ch.gameObject); } catch { }
            }
            ZedNemesisPlugin.LogSource?.LogInfo(
                $"[ZedNemesis] 已清扫停留在 {site.DisplayName} 据点范围与外围防护带内的 {toRemove.Count} 名原版刷怪/机甲/敌对个体。");
        }

        private static void EnsureDogTrainingZones(IronCitadelSite site)
        {
            if (site == null || site.DogTrainingZones.Count > 0) return;

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            Vector2 originMin = site.GetOriginWorldMin(cw, ch);
            var layout = site.EnsureLayout(cw, ch);

            if (layout != null && layout.DogTrainingZones != null && layout.DogTrainingZones.Count > 0)
            {
                for (int i = 0; i < layout.DogTrainingZones.Count; i++)
                {
                    var kz = layout.DogTrainingZones[i];
                    var anchor = new DogTrainingZoneAnchor
                    {
                        ZoneId = kz.ZoneId,
                        TrainerWorldPos = new Vector2(originMin.x + kz.TrainerLocalX, originMin.y + kz.TrainerLocalY),
                        TargetWorldPos = new Vector2(originMin.x + kz.TargetLocalX, originMin.y + kz.TargetLocalY),
                        DogCount = kz.DogCount,
                    };
                    for (int w = 0; w < kz.WaypointsLocal.Count; w++)
                    {
                        anchor.WaypointsWorld.Add(new Vector2(originMin.x + kz.WaypointsLocal[w].X, originMin.y + kz.WaypointsLocal[w].Y));
                    }
                    site.DogTrainingZones.Add(anchor);
                }
            }
            else
            {
                Vector2 center = site.GetWorldCenter();
                Vector2 trainerPos = center + new Vector2(4.5f, -3.5f);
                Vector2 targetPos = trainerPos + new Vector2(5.0f, 1.0f);
                site.DogTrainingZones.Add(new DogTrainingZoneAnchor
                {
                    ZoneId = site.SiteId + "_k9_legacy",
                    TrainerWorldPos = trainerPos,
                    TargetWorldPos = targetPos,
                    WaypointsWorld = new List<Vector2>
                    {
                        trainerPos + new Vector2(2.0f, 3.5f),
                        targetPos + new Vector2(-1.0f, -3.5f),
                        trainerPos + new Vector2(-2.5f, 1.5f),
                    },
                    DogCount = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 3 : 2,
                });
            }

            bool hasTrainerPost = false;
            for (int i = 0; i < site.GarrisonPosts.Count; i++)
            {
                if (site.GarrisonPosts[i] != null && site.GarrisonPosts[i].IsDogTrainerPost)
                {
                    hasTrainerPost = true;
                    break;
                }
            }
            if (!hasTrainerPost && site.DogTrainingZones.Count > 0)
            {
                var z0 = site.DogTrainingZones[0];
                site.GarrisonPosts.Add(new GarrisonPostSpec
                {
                    RoleId = "iron_commando",
                    Slot = SquadTacticalSlot.LeaderFlanker,
                    GuardWorldPos = z0.TrainerWorldPos,
                    PatrolCenterPos = z0.TrainerWorldPos,
                    PatrolRadius = 1.6f,
                    IsBossPost = false,
                    IsDogTrainerPost = true,
                    TrainingZoneId = z0.ZoneId,
                });
            }
        }

        private static void SpawnSiteGarrison(IronCitadelSite site, GameController gc)
        {
            if (site == null || gc == null) return;
            EnsureDogTrainingZones(site);

            int pCount = NemesisManager.GetActiveSessionPlayerCount();
            float hpScale = NemesisManager.ComputeEffectiveEnemyHpScale(pCount);
            float dmgScale = ZedNemesisPlugin.CfgGlobalDamageScale != null ? ZedNemesisPlugin.CfgGlobalDamageScale.Value : 1.0f;

            SByte zLevel = ZedZone.Net.NetZLayers.LocalZLevel();
            var squad = NemesisSquadDirector.CreateSquad(
                NemesisFaction.IronOrder,
                site.GetWorldCenter(),
                zLevel);

            int spawnedCount = 0;
            var trainerByZone = new Dictionary<string, NemesisHumanUnit>();
            for (int i = 0; i < site.GarrisonPosts.Count; i++)
            {
                var post = site.GarrisonPosts[i];
                if (post == null) continue;
                // 铁幕总司令不再平时提前站桩，改为玩家进入二岛超大型基地并达到 5★ 通缉时正式登场触发 BOSS 战
                if (post.IsBossPost) continue;

                // Ensure not double-spawning near same post
                if (IsLiveHumanNear(post.GuardWorldPos, 3.5f, post.RoleId))
                {
                    if (post.IsDogTrainerPost && !string.IsNullOrEmpty(post.TrainingZoneId))
                    {
                        for (int h = 0; h < NemesisHumanUnit.LiveHumans.Count; h++)
                        {
                            var liveHu = NemesisHumanUnit.LiveHumans[h];
                            if (liveHu == null || !liveHu.IsAlive || liveHu.Host == null) continue;
                            if (liveHu.SiteId == site.SiteId && Vector2.Distance(liveHu.Host.transform.position, post.GuardWorldPos) <= 6.5f)
                            {
                                trainerByZone[post.TrainingZoneId] = liveHu;
                                break;
                            }
                        }
                    }
                    continue;
                }

                if (!NemesisCatalog.ById.TryGetValue(post.RoleId, out var def) || def == null) continue;

                if (NemesisFactionAndGear.SpawnEliteHuman(
                    def,
                    post.GuardWorldPos,
                    ZedZone.Net.NetZLayers.LocalZLevel(),
                    hpScale,
                    dmgScale,
                    squad,
                    out var human,
                    out var hu) && hu != null)
                {
                    hu.ConfigureCitadelPost(site.SiteId, post.PatrolCenterPos, post.PatrolRadius, site.PowerCut);
                    spawnedCount++;
                    if (post.IsBossPost) site.BossSpawnedThisVisit = true;
                    if (post.IsDogTrainerPost && !string.IsNullOrEmpty(post.TrainingZoneId))
                    {
                        trainerByZone[post.TrainingZoneId] = hu;
                    }
                }
            }

            // Deploy Iron Order K9 war hounds onto courtyard training zones
            int spawnedDogs = 0;
            int liveDogsInSite = 0;
            for (int u = 0; u < NemesisUnitController.LiveUnits.Count; u++)
            {
                var mut = NemesisUnitController.LiveUnits[u];
                if (mut != null && !mut.IsDeadOrDying() && mut.GetDef()?.Kind == NemesisKind.IronWarHound && mut.SiteId == site.SiteId)
                {
                    liveDogsInSite++;
                }
            }

            for (int z = 0; z < site.DogTrainingZones.Count; z++)
            {
                var zone = site.DogTrainingZones[z];
                if (zone == null) continue;
                trainerByZone.TryGetValue(zone.ZoneId ?? string.Empty, out var trainerHu);

                Vector2 toDummy = zone.TargetWorldPos - zone.TrainerWorldPos;
                Vector2 fwd = toDummy.sqrMagnitude > 0.04f ? toDummy.normalized : Vector2.right;
                Vector2 side = new Vector2(-fwd.y, fwd.x);
                Vector2[] wps = zone.WaypointsWorld != null ? zone.WaypointsWorld.ToArray() : Array.Empty<Vector2>();

                for (int d = liveDogsInSite; d < zone.DogCount; d++)
                {
                    Vector2 spawnPos = zone.TrainerWorldPos + fwd * 1.55f + side * ((d - 0.5f) * 1.25f);
                    var dog = NemesisManager.SpawnIronWarHoundAt(spawnPos, hpScale, dmgScale);
                    if (dog != null)
                    {
                        dog.ConfigureIronHoundTraining(site.SiteId, zone.TrainerWorldPos, zone.TargetWorldPos, wps, d, trainerHu);
                        if (site.AlarmActive)
                        {
                            dog.TriggerRedCombatFromAlarm(gc.playerCharacter, zone.TrainerWorldPos);
                        }
                        spawnedDogs++;
                        liveDogsInSite++;
                    }
                }
            }

            if (spawnedCount > 0 || spawnedDogs > 0)
            {
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] {site.DisplayName} 已部署 {spawnedCount} 名钢铁秩序守军与 {spawnedDogs} 只 K9 战犬（{pCount}人 · 血量倍率 {Mathf.RoundToInt(hpScale * 100f)}%，初始执勤/演练态）。");
            }
        }

        private static bool IsLiveHumanNear(Vector2 pos, float rad, string roleId)
        {
            float r2 = rad * rad;
            for (int i = 0; i < NemesisHumanUnit.LiveHumans.Count; i++)
            {
                var h = NemesisHumanUnit.LiveHumans[i];
                if (h == null || !h.IsAlive || h.Host == null || h.Def == null) continue;
                if (h.Def.Id == roleId && ((Vector2)h.Host.transform.position - pos).sqrMagnitude <= r2)
                    return true;
            }
            return false;
        }

        internal static IronCitadelSite GetSiteById(string siteId)
        {
            if (string.IsNullOrEmpty(siteId)) return null;
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var s = CurrentSites[i];
                if (s != null && s.SiteId == siteId) return s;
            }
            return null;
        }

        internal static IronCitadelSite FindNearestSite(Vector2 worldPos, out float dist)
        {
            IronCitadelSite best = null;
            dist = float.MaxValue;
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var s = CurrentSites[i];
                if (s == null || s.AbortedByPlayerBase) continue;
                float d = Vector2.Distance(worldPos, s.GetWorldCenter());
                if (d < dist)
                {
                    dist = d;
                    best = s;
                }
            }
            return best;
        }

        internal static IronCitadelSite FindSecondIslandHqContaining(Vector2 worldPos)
        {
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                var s = CurrentSites[i];
                if (s == null || s.AbortedByPlayerBase) continue;
                if (s.Kind != CitadelSiteKind.CitadelHq2x2) continue;
                if (s.IsWorldPosInsideCompoundYard(worldPos)) return s;
            }
            return null;
        }

        internal static bool IsSafeBossSpawnPoint(IronCitadelSite site, Vector2 pos)
        {
            if (site == null || !site.IsWorldPosInsideCompoundYard(pos)) return false;
            if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(pos, 0)) return false;
            if (NemesisCitadelBuildings.IsPointInsideAnyClosedBuilding(pos)) return false;
            for (int i = 0; i < site.TacticalProps.Count; i++)
            {
                var tp = site.TacticalProps[i];
                if (tp == null || tp.Destroyed) continue;
                if (Vector2.Distance(pos, tp.WorldPos) <= 1.85f) return false;
            }
            return true;
        }

        private static bool HasSolidObstacleAtOrAlong(Vector2 from, Vector2 probe)
        {
            if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(probe, 0)) return true;
            if (NemesisCitadelBuildings.IsPointInsideAnyClosedBuilding(probe)) return true;
            if (NemesisCombatEffects.TraceSightWallHit(from, probe, out _)) return true;

            try
            {
                Vector2 d = probe - from;
                float len = d.magnitude;
                if (len > 0.1f)
                {
                    var hits = Physics2D.RaycastAll(from, d / len, len);
                    if (hits != null)
                    {
                        for (int i = 0; i < hits.Length; i++)
                        {
                            var col = hits[i].collider;
                            if (col == null || col.isTrigger) continue;
                            if (NemesisTacticalProps.IsOurSandbagCollider(col)) continue;
                            if (col.GetComponentInParent<BasicCharacterController>() != null) continue;
                            return true;
                        }
                    }
                }
                var overlap = Physics2D.OverlapCircleAll(probe, 0.55f);
                if (overlap != null)
                {
                    for (int i = 0; i < overlap.Length; i++)
                    {
                        var col = overlap[i];
                        if (col == null || col.isTrigger) continue;
                        if (NemesisTacticalProps.IsOurSandbagCollider(col)) continue;
                        if (col.GetComponentInParent<BasicCharacterController>() != null) continue;
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        internal static bool IsWideOpenBossArea(
            IronCitadelSite site,
            Vector2 pos,
            float clearanceRadius,
            int minOpenRays = 7,
            Vector2? avoidCenter = null,
            float avoidRadius = 0f)
        {
            if (site != null)
            {
                if (!IsSafeBossSpawnPoint(site, pos)) return false;
            }
            else
            {
                if (NemesisVoxelFortressBuilder.IsPointUnderBuildingRoof(pos, 0)) return false;
                if (NemesisCitadelBuildings.IsPointInsideAnyClosedBuilding(pos)) return false;
            }

            if (avoidCenter.HasValue && avoidRadius > 0.01f &&
                Vector2.Distance(pos, avoidCenter.Value) < avoidRadius)
            {
                return false;
            }

            float farR = Mathf.Max(1.6f, clearanceRadius);
            float midR = farR * 0.55f;
            int openCount = 0;

            for (int r = 0; r < 8; r++)
            {
                float ang = r * (Mathf.PI * 0.25f);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                Vector2 midProbe = pos + dir * midR;
                Vector2 farProbe = pos + dir * farR;

                if (site != null)
                {
                    if (!site.IsWorldPosInsideCompoundYard(farProbe)) continue;
                    bool nearProp = false;
                    for (int p = 0; p < site.TacticalProps.Count; p++)
                    {
                        var tp = site.TacticalProps[p];
                        if (tp == null || tp.Destroyed) continue;
                        if (Vector2.Distance(midProbe, tp.WorldPos) <= 1.55f ||
                            Vector2.Distance(farProbe, tp.WorldPos) <= 1.55f)
                        {
                            nearProp = true;
                            break;
                        }
                    }
                    if (nearProp) continue;
                }

                if (HasSolidObstacleAtOrAlong(pos, midProbe)) continue;
                if (HasSolidObstacleAtOrAlong(pos, farProbe)) continue;
                openCount++;
            }

            return openCount >= minOpenRays;
        }

        internal static bool TryFindOpenBossRelocatePoint(
            IronCitadelSite site,
            Vector2 anchorPos,
            Vector2 currentPos,
            float minR,
            float maxR,
            float clearanceRadius,
            bool requireLosToAnchor,
            out Vector2 result)
        {
            result = site != null ? site.GetWorldCenter() : anchorPos;
            Vector2? wreckCenter = NemesisBossEntities.ActiveWreck != null
                ? (Vector2?)NemesisBossEntities.ActiveWreck.Pos
                : null;
            float wreckAvoidR = wreckCenter.HasValue ? 6.0f : 0f;

            float[] rings = { minR, (minR + maxR) * 0.5f, maxR };
            Vector2 hqCenter = site != null ? site.GetWorldCenter() : anchorPos;

            for (int pass = 0; pass < 2; pass++)
            {
                int reqRays = pass == 0 ? 7 : 5;
                bool strictLos = pass == 0 && requireLosToAnchor;
                float bestScore = float.MinValue;
                bool found = false;

                for (int r = 0; r < rings.Length; r++)
                {
                    float rad = rings[r];
                    for (int a = 0; a < 16; a++)
                    {
                        float ang = (a * 22.5f) * Mathf.Deg2Rad;
                        Vector2 cand = anchorPos + new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad);
                        if (!IsWideOpenBossArea(site, cand, clearanceRadius, reqRays, wreckCenter, wreckAvoidR))
                            continue;

                        bool hasLos = NemesisCombatEffects.HasLineOfSight(cand, anchorPos);
                        if (strictLos && !hasLos) continue;

                        float moveDist = Vector2.Distance(cand, currentPos);
                        float distFromCenter = Vector2.Distance(cand, hqCenter);
                        float score = (hasLos ? 120f : 0f)
                            + Mathf.Min(moveDist, 14f) * 3.5f
                            - distFromCenter * 0.45f;
                        if (moveDist < 4.5f) score -= 45f;

                        if (score > bestScore)
                        {
                            bestScore = score;
                            result = cand;
                            found = true;
                        }
                    }
                }
                if (found) return true;
            }

            if (site != null)
            {
                Vector2 c = site.GetWorldCenter();
                if (IsSafeBossSpawnPoint(site, c) && (!wreckCenter.HasValue || Vector2.Distance(c, wreckCenter.Value) >= 5.5f))
                {
                    result = c;
                    return true;
                }
            }
            return false;
        }

        internal static bool TriggerFiveStarBossEncounter(
            IronCitadelSite hqSite, HumanCharacterController player, Vector2 playerPos)
        {
            var gc = GameController.instance;
            if (hqSite == null || gc == null || player == null || player.deadFlag) return false;

            if (NemesisBossDirector.IsEncounterActive)
            {
                hqSite.AlarmActive = true;
                hqSite.AlarmExpireTime = Mathf.Max(hqSite.AlarmExpireTime, Time.time + 120f);
                return true;
            }

            return NemesisBossDirector.StartEncounter(hqSite, player, playerPos);
        }

        internal static bool FindBestCoverNear(
            string siteId,
            Vector2 unitPos,
            Vector2 threatPos,
            float maxSearchRadius,
            out Vector2 coverPos)
        {
            coverPos = Vector2.zero;
            var site = GetSiteById(siteId);
            if (site == null || site.CoverPoints.Count == 0) return false;

            Vector2 toThreat = threatPos - unitPos;
            float threatDist = toThreat.magnitude;
            if (threatDist < 0.5f) return false;
            Vector2 threatDir = toThreat / threatDist;

            float bestScore = float.MinValue;
            bool found = false;
            for (int i = 0; i < site.CoverPoints.Count; i++)
            {
                Vector2 cp = site.CoverPoints[i];
                float dUnit = Vector2.Distance(unitPos, cp);
                if (dUnit > maxSearchRadius) continue;

                // Position slightly behind cover away from threat
                Vector2 standPos = cp - threatDir * 1.15f;
                float dThreat = Vector2.Distance(standPos, threatPos);
                if (dThreat < 4.5f || dThreat > 25f) continue;

                float score = 20f - dUnit * 0.9f;
                if (dThreat >= 7.5f && dThreat <= 18f) score += 8f;
                if (score > bestScore)
                {
                    bestScore = score;
                    coverPos = standPos;
                    found = true;
                }
            }
            return found;
        }

        internal static bool TryPlanTestOutpostNearPlayer(HumanCharacterController player, out string msg)
        {
            msg = string.Empty;
            var gc = GameController.instance;
            var mc = MapController.instance;
            if (gc == null || mc == null || player == null || gc.gameData == null || gc.gameData.mapData == null)
            {
                msg = "地图尚未就绪";
                return false;
            }

            EnsureWorldPlan(gc);
            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            Vector2Int pChunk = mc.GetChunkCoordinateByPosition(pPos);
            var md = gc.gameData.mapData;
            CollectMapChunkBounds(md, out int minCx, out int maxCx, out int minCy, out int maxCy);

            Vector2Int chosen = new Vector2Int(int.MinValue, int.MinValue);
            for (int rad = 2; rad <= 4 && chosen.x == int.MinValue; rad++)
            {
                for (int dy = -rad; dy <= rad && chosen.x == int.MinValue; dy++)
                {
                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != rad) continue;
                        var c = new Vector2Int(pChunk.x + dx, pChunk.y + dy);
                        if (c.x < minCx + 2 || c.x > maxCx - 2 || c.y < minCy + 2 || c.y > maxCy - 2) continue;
                        if (mc.IsChunkCoordinateActive(c)) continue;
                        if (FindSiteContainingChunk(c) != null) continue;

                        var scd = md.GetSimpleChunkDataByCoordinate(c);
                        if (!IsChunkEligible(scd, out _)) continue;
                        if (gc.gameData.isOnSecondIsland && IsSecondIslandChunkForbidden(c, 14f, true, md.mapId, 12.0, out _)) continue;
                        chosen = c;
                        break;
                    }
                }
            }

            if (chosen.x == int.MinValue)
            {
                msg = "附近未找到空闲可改建区块（请先离开当前城镇/出生区一点再试）";
                return false;
            }

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            var roadPts = CollectRoadGuideWorldPoints(md, mc);
            int gateSide = ChooseBestGateSideTowardRoad(chosen, 1, cw, ch, null, roadPts, null);

            int idx = CurrentSites.Count + 1;
            var testSite = CreateSiteModel(
                "iron_test_outpost_" + idx,
                "钢铁秩序·测试前哨 #" + idx,
                ComputePlanKey(gc),
                gc.gameData.isOnSecondIsland,
                CitadelSiteKind.Outpost1x1,
                chosen,
                Environment.TickCount ^ (chosen.x * 397 + chosen.y),
                gateSide);
            CurrentSites.Add(testSite);
            _loadedPlanVersion = CURRENT_PLAN_VERSION;
            SaveWorldPlan();

            try
            {
                var cdm = ChunkDataManager.instance;
                if (cdm != null)
                {
                    var cd = cdm.LoadChunkData(chosen);
                    if (cd != null) TryBuildCitadelChunk(cd);
                }
            }
            catch { }

            Vector2 center = testSite.GetWorldCenter();
            try { MapPanel.RequestFocus(center, 0.85f); } catch { }
            int distM = Mathf.RoundToInt(Vector2.Distance(pPos, center));
            msg = $"已在区块 ({chosen.x},{chosen.y})（距你约 {distM}m）筑造 1x1 钢铁前哨！按 M 可查看聚焦位置。";
            return true;
        }

        internal static void MarkPropDestroyed(IronCitadelSite site, TacticalPropAnchor prop)
        {
            if (site == null || prop == null) return;
            prop.Destroyed = true;
            prop.Hp = 0f;
            prop.Burning = false;
            if (prop.Kind == TacticalPropKind.Watchtower)
            {
                for (int i = 0; i < site.Searchlights.Count; i++)
                {
                    if (site.Searchlights[i] != null && site.Searchlights[i].Id == prop.Id)
                    {
                        site.Searchlights[i].Destroyed = true;
                        break;
                    }
                }
            }
            else if (prop.Kind == TacticalPropKind.Sandbag)
            {
                for (int i = site.CoverPoints.Count - 1; i >= 0; i--)
                {
                    if ((site.CoverPoints[i] - prop.WorldPos).sqrMagnitude <= 1.2f)
                        site.CoverPoints.RemoveAt(i);
                }
            }
            SaveWorldPlan();
        }

        private static bool IsRoadFixPluginLoaded()
        {
            try
            {
                var inst = IL2CPPChainloader.Instance;
                if (inst != null && inst.Plugins != null && inst.Plugins.ContainsKey("com.xiyue.zedzone.roadfix"))
                    return true;
            }
            catch { }
            return false;
        }

        private static unsafe bool VerifyBoundsMatch(IntPtr arrPtr, int xLen, int yLen)
        {
            try
            {
                IntPtr boundsPtr = Marshal.ReadIntPtr(arrPtr, 0x10);
                if (boundsPtr == IntPtr.Zero) return false;
                ulong len0 = (ulong)Marshal.ReadInt64(boundsPtr, 0);
                long lb0 = Marshal.ReadInt64(boundsPtr, 8);
                ulong len1 = (ulong)Marshal.ReadInt64(boundsPtr, 16);
                long lb1 = Marshal.ReadInt64(boundsPtr, 24);
                return len0 == (ulong)xLen && len1 == (ulong)yLen && lb0 == 0 && lb1 == 0;
            }
            catch { return false; }
        }

        internal static void TryStandaloneLinkCitadelRoads(MapController mc)
        {
            if (mc == null) return;
            if (ZedNemesisPlugin.CfgEnableCitadelBases != null && !ZedNemesisPlugin.CfgEnableCitadelBases.Value) return;
            if (ZedNemesisPlugin.CfgEnableBaseRoadAutoLink != null && !ZedNemesisPlugin.CfgEnableBaseRoadAutoLink.Value) return;
            if (IsRoadFixPluginLoaded()) return;

            var gc = GameController.instance;
            if (gc == null || gc.gameData == null || gc.gameData.mapData == null) return;
            EnsureWorldPlan(gc);
            if (CurrentSites.Count == 0 || string.Equals(_lastRoadLinkedPlanKey, _loadedPlanKey, StringComparison.Ordinal))
                return;

            Il2CppObjectBase gridObj = mc.mainRoadTileIDAry;
            if (gridObj == null) return;
            var ilArr = gridObj.TryCast<Il2CppSystem.Array>();
            if (ilArr == null || ilArr.GetRank() != 2) return;
            int xLen = ilArr.GetLength(0);
            int yLen = ilArr.GetLength(1);
            if (xLen <= 0 || yLen <= 0) return;
            IntPtr arrPtr = gridObj.Pointer;
            if (arrPtr == IntPtr.Zero || !VerifyBoundsMatch(arrPtr, xLen, yLen)) return;

            int total = checked(xLen * yLen);
            byte[] grid = new byte[total];
            Marshal.Copy(IntPtr.Add(arrPtr, 0x20), grid, 0, total);

            int cw = MapController.chunkWidth > 0 ? MapController.chunkWidth : 96;
            int ch = MapController.chunkHeight > 0 ? MapController.chunkHeight : 96;
            int mapSizeX = MapController.mapSizeX > 0 ? MapController.mapSizeX : Math.Max(1, xLen / cw);
            int mapSizeY = MapController.mapSizeY > 0 ? MapController.mapSizeY : Math.Max(1, yLen / ch);

            int linkedCount = 0;
            var centerLists = mc.mainRoadCenterLists;
            for (int s = 0; s < CurrentSites.Count; s++)
            {
                var site = CurrentSites[s];
                if (site == null || site.AbortedByPlayerBase) continue;

                int span = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 2 : 1;
                int baseGx0 = (site.OriginChunk.x + mapSizeX / 2) * cw;
                int baseGy0 = (site.OriginChunk.y + mapSizeY / 2) * ch;
                int midGx = baseGx0 + (span * cw) / 2;
                int midGy = baseGy0 + (span * ch) / 2;
                int ax = midGx, ay = midGy;
                switch (site.GateSide & 3)
                {
                    case 0: ax = midGx; ay = baseGy0 - 1; break;
                    case 1: ax = midGx; ay = baseGy0 + span * ch; break;
                    case 2: ax = baseGx0 - 1; ay = midGy; break;
                    default: ax = baseGx0 + span * cw; ay = midGy; break;
                }
                ax = Math.Clamp(ax, 1, xLen - 2);
                ay = Math.Clamp(ay, 1, yLen - 2);

                // Find nearest existing road outside site's own interior
                int exMinX = baseGx0 + 4, exMaxX = baseGx0 + span * cw - 5;
                int exMinY = baseGy0 + 4, exMaxY = baseGy0 + span * ch - 5;
                int bestRx = -1, bestRy = -1;
                long bestD2 = long.MaxValue;
                for (int x = 2; x < xLen - 2; x += 2)
                {
                    int col = x * yLen;
                    long dx = x - ax;
                    if (dx * dx >= bestD2) continue;
                    for (int y = 2; y < yLen - 2; y += 2)
                    {
                        if (grid[col + y] == 0) continue;
                        if (x >= exMinX && x <= exMaxX && y >= exMinY && y <= exMaxY) continue;
                        long dy = y - ay;
                        long d2 = dx * dx + dy * dy;
                        if (d2 < bestD2)
                        {
                            bestD2 = d2;
                            bestRx = x;
                            bestRy = y;
                        }
                    }
                }
                if (bestRx < 0 || bestD2 <= 25L) continue;

                byte tier = (byte)(site.Kind == CitadelSiteKind.CitadelHq2x2 ? 2 : 1);
                int halfW = site.Kind == CitadelSiteKind.CitadelHq2x2 ? 2 : 1;
                var linePts = new Il2CppSystem.Collections.Generic.List<Vector2Int>();
                int cx = ax, cy = ay;
                int guardSteps = 0;
                int maxSteps = Math.Abs(bestRx - ax) + Math.Abs(bestRy - ay) + 128;
                linePts.Add(new Vector2Int(cx, cy));

                while ((cx != bestRx || cy != bestRy) && guardSteps++ < maxSteps)
                {
                    int stepX = Math.Sign(bestRx - cx);
                    int stepY = Math.Sign(bestRy - cy);
                    int nx = cx, ny = cy;
                    if (Math.Abs(bestRx - cx) >= Math.Abs(bestRy - cy) && stepX != 0) nx += stepX;
                    else if (stepY != 0) ny += stepY;
                    else nx += stepX;

                    Vector2 wp = mc.RoadIndexToWorld(new Vector2Int(nx, ny));
                    bool inOcean = false;
                    try { inOcean = mc.IsInOcean(new Vector3(wp.x, wp.y, 0f)); } catch { }
                    if (inOcean)
                    {
                        // Nudge perpendicular if crossing water edge
                        int altX = (nx == cx) ? cx + (stepX != 0 ? stepX : 1) : cx;
                        int altY = (ny == cy) ? cy + (stepY != 0 ? stepY : 1) : cy;
                        nx = Math.Clamp(altX, 1, xLen - 2);
                        ny = Math.Clamp(altY, 1, yLen - 2);
                    }
                    cx = nx;
                    cy = ny;

                    for (int ox = -halfW; ox <= halfW; ox++)
                    {
                        int px = Math.Clamp(cx + ox, 0, xLen - 1);
                        int colBase = px * yLen;
                        for (int oy = -halfW; oy <= halfW; oy++)
                        {
                            int py = Math.Clamp(cy + oy, 0, yLen - 1);
                            if (grid[colBase + py] < tier) grid[colBase + py] = tier;
                        }
                    }
                    if (guardSteps % 4 == 0 || (cx == bestRx && cy == bestRy))
                        linePts.Add(new Vector2Int(cx, cy));
                }

                if (centerLists != null && linePts.Count >= 2)
                    centerLists.Add(linePts);
                linkedCount++;
            }

            if (linkedCount > 0)
            {
                Marshal.Copy(grid, 0, IntPtr.Add(arrPtr, 0x20), total);
                ZedNemesisPlugin.LogSource?.LogInfo(
                    $"[ZedNemesis] 未检测到 ZedRoadFix，已启用独立接路兜底：将 {linkedCount} 座基地大门直连到最近公路网！");
            }
            _lastRoadLinkedPlanKey = _loadedPlanKey;
        }

        internal static bool TryFocusNearestSiteOnMap(Vector2 playerPos, out string msg)
        {
            var site = FindNearestSite(playerPos, out float dist);
            if (site == null)
            {
                msg = "当前岛屿暂无钢铁秩序基地规划";
                return false;
            }

            Vector2 wc = site.GetWorldCenter();
            try { MapPanel.RequestFocus(wc, 0.85f); } catch { }
            string pwr = site.PowerCut ? "已断电" : "供电中";
            string alm = site.AlarmActive ? "红警" : "静默";
            msg = $"{site.DisplayName} | 区块({site.OriginChunk.x},{site.OriginChunk.y}) | 距 {Mathf.RoundToInt(dist)}m | {pwr} | {alm}（按 M 立即定位）";
            return true;
        }

        internal static string GetHudStatusLine(Vector2 playerPos)
        {
            int valid = 0;
            for (int i = 0; i < CurrentSites.Count; i++)
            {
                if (CurrentSites[i] != null && !CurrentSites[i].AbortedByPlayerBase) valid++;
            }
            var nearest = FindNearestSite(playerPos, out float dist);
            if (nearest == null) return $"本岛基地: {valid} 座";
            string pwr = nearest.PowerCut ? "断电" : "有电";
            string alm = nearest.AlarmActive ? "红警" : "正常";
            return $"本岛 {valid} 座 | 最近: {nearest.DisplayName} ({Mathf.RoundToInt(dist)}m, {pwr}/{alm})";
        }

        internal static void MarkSiteBossDefeated(string siteId)
        {
            var site = GetSiteById(siteId);
            if (site == null) return;
            site.BossDefeated = true;
            site.AlarmActive = false;
            UnlockSiteVaults(site);
            SaveWorldPlan();
        }

        internal static void SaveWorldPlan()
        {
            if (string.IsNullOrEmpty(_loadedPlanKey)) return;
            try
            {
                string path = GetPlanFilePath(_loadedPlanKey);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true }))
                {
                    w.WriteStartObject();
                    w.WriteString("PlanKey", _loadedPlanKey);
                    w.WriteNumber("PlanVersion", CURRENT_PLAN_VERSION);
                    w.WriteStartArray("Sites");
                    for (int i = 0; i < CurrentSites.Count; i++)
                    {
                        var s = CurrentSites[i];
                        if (s == null) continue;
                        w.WriteStartObject();
                        w.WriteString("SiteId", s.SiteId);
                        w.WriteString("DisplayName", s.DisplayName);
                        w.WriteBoolean("IsSecondIsland", s.IsSecondIsland);
                        w.WriteNumber("Kind", (int)s.Kind);
                        w.WriteNumber("OriginX", s.OriginChunk.x);
                        w.WriteNumber("OriginY", s.OriginChunk.y);
                        w.WriteNumber("Seed", s.Seed);
                        w.WriteNumber("GateSide", s.GateSide);
                        w.WriteNumber("BuiltChunkMask", s.BuiltChunkMask);
                        w.WriteBoolean("AbortedByPlayerBase", s.AbortedByPlayerBase);
                        w.WriteBoolean("PowerCut", s.PowerCut);
                        w.WriteBoolean("BossDefeated", s.BossDefeated);
                        w.WriteStartArray("DestroyedSearchlights");
                        for (int k = 0; k < s.Searchlights.Count; k++)
                        {
                            if (s.Searchlights[k] != null && s.Searchlights[k].Destroyed)
                                w.WriteStringValue(s.Searchlights[k].Id);
                        }
                        w.WriteEndArray();

                        void WriteDestroyedPropArray(string propName, TacticalPropKind kind)
                        {
                            w.WriteStartArray(propName);
                            for (int k = 0; k < s.TacticalProps.Count; k++)
                            {
                                var p = s.TacticalProps[k];
                                if (p != null && p.Kind == kind && p.Destroyed)
                                    w.WriteStringValue(p.Id);
                            }
                            w.WriteEndArray();
                        }
                        WriteDestroyedPropArray("DestroyedSandbags", TacticalPropKind.Sandbag);
                        WriteDestroyedPropArray("DestroyedBarrels", TacticalPropKind.FuelBarrel);
                        WriteDestroyedPropArray("DestroyedHedgehogs", TacticalPropKind.Hedgehog);
                        WriteDestroyedPropArray("DestroyedRadars", TacticalPropKind.RadarTower);
                        w.WriteStartArray("DestroyedWalls");
                        for (int k = 0; k < s.TacticalProps.Count; k++)
                        {
                            var p = s.TacticalProps[k];
                            if (p != null && p.Destroyed &&
                                (p.Kind == TacticalPropKind.WallHorizontal || p.Kind == TacticalPropKind.WallVertical ||
                                 p.Kind == TacticalPropKind.WallCorner || p.Kind == TacticalPropKind.WallGatePillar))
                            {
                                w.WriteStringValue(p.Id);
                            }
                        }
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    if (_pendingCleanupChunks.Count > 0)
                    {
                        w.WriteStartArray("PendingCleanupChunks");
                        foreach (var pc in _pendingCleanupChunks)
                        {
                            w.WriteStartArray();
                            w.WriteNumberValue(pc.x);
                            w.WriteNumberValue(pc.y);
                            w.WriteEndArray();
                        }
                        w.WriteEndArray();
                    }
                    w.WriteEndObject();
                }
                NemesisVoxelStyleEngine.SaveWorldLedger();
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] SaveWorldPlan warning: " + ex.Message);
            }
        }

        private static bool LoadPlanFromDisk(string path, string planKey)
        {
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                using (var doc = JsonDocument.Parse(json))
                {
                    var root = doc.RootElement;
                    _loadedPlanVersion = root.TryGetProperty("PlanVersion", out var pv) && pv.ValueKind == JsonValueKind.Number
                        ? pv.GetInt32()
                        : 1;
                    if (!root.TryGetProperty("Sites", out var sitesEl) || sitesEl.ValueKind != JsonValueKind.Array)
                        return false;

                    int count = 0;
                    foreach (var el in sitesEl.EnumerateArray())
                    {
                        string siteId = el.GetProperty("SiteId").GetString();
                        string disp = el.GetProperty("DisplayName").GetString();
                        bool isI2 = el.GetProperty("IsSecondIsland").GetBoolean();
                        var kind = (CitadelSiteKind)el.GetProperty("Kind").GetInt32();
                        int ox = el.GetProperty("OriginX").GetInt32();
                        int oy = el.GetProperty("OriginY").GetInt32();
                        int seed = el.GetProperty("Seed").GetInt32();
                        int gate = el.GetProperty("GateSide").GetInt32();

                        var model = CreateSiteModel(siteId, disp, planKey, isI2, kind, new Vector2Int(ox, oy), seed, gate);
                        model.BuiltChunkMask = el.GetProperty("BuiltChunkMask").GetInt32();
                        model.AbortedByPlayerBase = el.GetProperty("AbortedByPlayerBase").GetBoolean();
                        model.PowerCut = el.GetProperty("PowerCut").GetBoolean();
                        model.BossDefeated = el.GetProperty("BossDefeated").GetBoolean();

                        if (el.TryGetProperty("DestroyedSearchlights", out var dsl) && dsl.ValueKind == JsonValueKind.Array)
                        {
                            var deadSet = new HashSet<string>();
                            foreach (var dItem in dsl.EnumerateArray())
                            {
                                string did = dItem.GetString();
                                if (!string.IsNullOrEmpty(did)) deadSet.Add(did);
                            }
                            for (int sIdx = 0; sIdx < model.Searchlights.Count; sIdx++)
                            {
                                if (deadSet.Contains(model.Searchlights[sIdx].Id))
                                    model.Searchlights[sIdx].Destroyed = true;
                            }
                            for (int pIdx = 0; pIdx < model.TacticalProps.Count; pIdx++)
                            {
                                var p = model.TacticalProps[pIdx];
                                if (p != null && p.Kind == TacticalPropKind.Watchtower && deadSet.Contains(p.Id))
                                {
                                    p.Destroyed = true;
                                    p.Hp = 0f;
                                }
                            }
                        }

                        void ReadDestroyedPropArray(string propName, TacticalPropKind propKind)
                        {
                            if (!el.TryGetProperty(propName, out var arr) || arr.ValueKind != JsonValueKind.Array) return;
                            var deadSet = new HashSet<string>();
                            foreach (var dItem in arr.EnumerateArray())
                            {
                                string did = dItem.GetString();
                                if (!string.IsNullOrEmpty(did)) deadSet.Add(did);
                            }
                            for (int pIdx = 0; pIdx < model.TacticalProps.Count; pIdx++)
                            {
                                var p = model.TacticalProps[pIdx];
                                if (p != null && p.Kind == propKind && deadSet.Contains(p.Id))
                                {
                                    p.Destroyed = true;
                                    p.Hp = 0f;
                                    if (propKind == TacticalPropKind.Sandbag)
                                    {
                                        for (int cIdx = model.CoverPoints.Count - 1; cIdx >= 0; cIdx--)
                                        {
                                            if ((model.CoverPoints[cIdx] - p.WorldPos).sqrMagnitude <= 1.2f)
                                                model.CoverPoints.RemoveAt(cIdx);
                                        }
                                    }
                                }
                            }
                        }
                        ReadDestroyedPropArray("DestroyedSandbags", TacticalPropKind.Sandbag);
                        ReadDestroyedPropArray("DestroyedBarrels", TacticalPropKind.FuelBarrel);
                        ReadDestroyedPropArray("DestroyedHedgehogs", TacticalPropKind.Hedgehog);
                        ReadDestroyedPropArray("DestroyedRadars", TacticalPropKind.RadarTower);
                        if (el.TryGetProperty("DestroyedWalls", out var dwArr) && dwArr.ValueKind == JsonValueKind.Array)
                        {
                            var deadWallSet = new HashSet<string>();
                            foreach (var dItem in dwArr.EnumerateArray())
                            {
                                string did = dItem.GetString();
                                if (!string.IsNullOrEmpty(did)) deadWallSet.Add(did);
                            }
                            for (int pIdx = 0; pIdx < model.TacticalProps.Count; pIdx++)
                            {
                                var p = model.TacticalProps[pIdx];
                                if (p != null && deadWallSet.Contains(p.Id) &&
                                    (p.Kind == TacticalPropKind.WallHorizontal || p.Kind == TacticalPropKind.WallVertical ||
                                     p.Kind == TacticalPropKind.WallCorner || p.Kind == TacticalPropKind.WallGatePillar))
                                {
                                    p.Destroyed = true;
                                    p.Hp = 0f;
                                }
                            }
                        }

                        CurrentSites.Add(model);
                        count++;
                    }
                    _pendingCleanupChunks.Clear();
                    if (root.TryGetProperty("PendingCleanupChunks", out var pcEl) && pcEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in pcEl.EnumerateArray())
                        {
                            if (item.ValueKind == JsonValueKind.Array && item.GetArrayLength() >= 2)
                            {
                                _pendingCleanupChunks.Add(new Vector2Int(item[0].GetInt32(), item[1].GetInt32()));
                            }
                        }
                    }
                    return count > 0;
                }
            }
            catch
            {
                return false;
            }
        }

        private static int Chebyshev(Vector2Int a, Vector2Int b)
        {
            return Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        }
    }
}
