using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedIndustry
{
    internal static class IndustryWorldGen
    {
        private const string CHUNK_POPULATED_PROP = "zind_pop_v1";
        private static float _nextBackfillScanAt;
        private static readonly List<BasicChunk> _chunkListScratch = new List<BasicChunk>(32);

        internal static void ResetSession()
        {
            _nextBackfillScanAt = 0f;
            _chunkListScratch.Clear();
        }

        internal static void TickBackfillScan()
        {
            if (Time.unscaledTime < _nextBackfillScanAt) return;
            _nextBackfillScanAt = Time.unscaledTime + 1.25f;

            try
            {
                var gc = GameController.instance;
                var mc = MapController.instance;
                if (gc == null || !GameController.initFinishFlag || mc == null || mc.currentChunkList == null)
                    return;

                _chunkListScratch.Clear();
                for (int i = 0; i < mc.currentChunkList.Count; i++)
                {
                    var bc = mc.currentChunkList[i];
                    if (bc != null && bc.initCompleted && bc.chunkData != null)
                        _chunkListScratch.Add(bc);
                }

                for (int i = 0; i < _chunkListScratch.Count; i++)
                {
                    TryPopulateChunk(_chunkListScratch[i].chunkData, isBackfill: false);
                }
            }
            catch { }
        }

        internal struct CoreSampleParsedInfo
        {
            public string RawPayload;
            public string ChunkKey;
            public string MapId;
            public int ChunkX;
            public int ChunkY;
            public bool HasValidCoord;
            public string BiomeZh;
            public int SnapshotRem;
            public int SnapshotTotal;
            public bool HasSnapshotReserves;
            public string PrimaryText;
            public string SecondaryText;
            public string TertiaryText;
        }

        internal static string GetCurrentMapId()
        {
            try
            {
                var gd = GameController.instance != null ? (GameController.instance.gameData ?? GameController.instance._gameData) : null;
                if (gd?.mapConfigData != null && !string.IsNullOrEmpty(gd.mapConfigData.mapId))
                    return gd.mapConfigData.mapId;
            }
            catch { }
            return "main";
        }

        internal static string BuildChunkKey(string mapId, int cx, int cy)
        {
            string m = string.IsNullOrEmpty(mapId) ? "main" : mapId;
            return $"{m}:{cx},{cy}";
        }

        internal static string BuildChunkKey(ChunkData chunk)
        {
            if (chunk == null) return "";
            return BuildChunkKey(GetCurrentMapId(), chunk.coordinateX, chunk.coordinateY);
        }

        internal static bool TryParseChunkKey(string chunkKey, out string mapId, out int cx, out int cy)
        {
            mapId = "main";
            cx = 0;
            cy = 0;
            if (string.IsNullOrWhiteSpace(chunkKey)) return false;

            string coordPart = chunkKey.Trim();
            int colon = coordPart.LastIndexOf(':');
            if (colon >= 0)
            {
                mapId = coordPart.Substring(0, colon).Trim();
                if (string.IsNullOrEmpty(mapId)) mapId = "main";
                coordPart = coordPart.Substring(colon + 1).Trim();
            }

            int comma = coordPart.IndexOf(',');
            if (comma <= 0 || comma >= coordPart.Length - 1) return false;
            return int.TryParse(coordPart.Substring(0, comma).Trim(), out cx) &&
                   int.TryParse(coordPart.Substring(comma + 1).Trim(), out cy);
        }

        internal static bool TryParseCoreSamplePayload(string raw, out CoreSampleParsedInfo info)
        {
            info = default;
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] parts = raw.Split('|');
            if (parts.Length < 6) return false;

            info.RawPayload = raw;
            info.ChunkKey = parts[0].Trim();
            info.HasValidCoord = TryParseChunkKey(info.ChunkKey, out info.MapId, out info.ChunkX, out info.ChunkY);
            info.BiomeZh = parts[1].Trim();
            info.PrimaryText = parts[3].Trim();
            info.SecondaryText = parts[4].Trim();
            info.TertiaryText = parts[5].Trim();

            string resPart = parts[2].Trim();
            int slash = resPart.IndexOf('/');
            if (slash > 0 && slash < resPart.Length - 1 &&
                int.TryParse(resPart.Substring(0, slash).Trim(), out int rem) &&
                int.TryParse(resPart.Substring(slash + 1).Trim(), out int tot))
            {
                info.SnapshotRem = rem;
                info.SnapshotTotal = tot;
                info.HasSnapshotReserves = true;
            }
            return info.HasValidCoord;
        }

        internal static string GetBiomeDisplayNameLocalized(string biomeGroup, string zhFallback)
        {
            switch (biomeGroup)
            {
                case "NuclearRift":
                    return IndustryL10n.L("二岛核电站 / 强辐射裂谷", "Nuclear Reactor / Rift Zone");
                case "BioFortress":
                    return IndustryL10n.L("二岛生化实验室 / 领地要塞", "BioLab / Horde Fortress");
                case "QuarryMilitary":
                    return IndustryL10n.L("采石矿场 / 工厂区 / 军事基地", "Mining Field / Factory / Military");
                case "CoastPort":
                    return IndustryL10n.L("海岸 / 湖畔 / 港口码头", "Coast / Lake / Harbor Dock");
                case "PlainTown":
                    return IndustryL10n.L("一岛野外 / 农场 / 城镇", "Wilderness / Farm / Town");
                default:
                    if (!string.IsNullOrEmpty(zhFallback))
                        return IndustryL10n.L(zhFallback, zhFallback);
                    return IndustryL10n.L("未知勘探区块", "Unknown Survey Sector");
            }
        }

        internal static void TryPopulateChunk(ChunkData chunk, bool isBackfill)
        {
            if (IndustryNetSync.IsClientOnly) return;
            try
            {
                if (chunk == null) return;
                if (string.Equals(chunk.GetProperty(CHUNK_POPULATED_PROP), "1", StringComparison.Ordinal))
                    return;

                string key = BuildChunkKey(chunk);
                if (string.IsNullOrEmpty(key)) return;
                var store = IndustryPersistence.CurrentStore;
                if (store.PopulatedChunks.Contains(key))
                {
                    chunk.SetProperty(CHUNK_POPULATED_PROP, "1");
                    return;
                }

                chunk.SetProperty(CHUNK_POPULATED_PROP, "1");
                store.PopulatedChunks.Add(key);
                IndustryPersistence.Dirty = true;

                if (chunk.isSafeZone) return;
                var ct = chunk.chunkType;
                if (ct == ChunkType.Ocean || ct == ChunkType.Lake ||
                    ct == ChunkType.CargoShip_Front || ct == ChunkType.CargoShip_Middle || ct == ChunkType.CargoShip_Back)
                {
                    return;
                }

                IndustryCatalog.EnsureWorldAttrsInjected();
                var gc = GameController.instance;
                var mc = MapController.instance;
                if (gc == null || mc == null) return;

                int cw = Math.Max(16, (int)MapController.chunkWidth);
                int ch = Math.Max(16, (int)MapController.chunkHeight);
                int halfW = cw / 2;
                int halfH = ch / 2;
                int seed = (chunk.coordinateX * 73856093) ^ (chunk.coordinateY * 19349663) ^ 0x5EED11;
                var rng = new System.Random(seed);

                PickChunkSpawnPool(ct, chunk.chunkLevel, out int[] orePool, out int oreTarget, out int[] treePool, out int treeTarget);
                if (isBackfill)
                {
                    oreTarget = Math.Max(1, (oreTarget + 1) / 2);
                    treeTarget = Math.Max(0, treeTarget / 2);
                }

                int spawnedOres = 0;
                for (int attempt = 0; attempt < oreTarget * 10 && spawnedOres < oreTarget && orePool.Length > 0; attempt++)
                {
                    int lx = rng.Next(-halfW + 3, halfW - 2);
                    int ly = rng.Next(-halfH + 3, halfH - 2);
                    if (!CanPlaceNaturalObjectAt(chunk, mc, cw, ch, lx, ly, out Vector3 worldPos)) continue;
                    int attrId = orePool[rng.Next(orePool.Length)];
                    if (SpawnNaturalObject(gc, chunk, attrId, lx, ly, worldPos))
                        spawnedOres++;
                }

                int spawnedTrees = 0;
                for (int attempt = 0; attempt < treeTarget * 10 && spawnedTrees < treeTarget && treePool.Length > 0; attempt++)
                {
                    int lx = rng.Next(-halfW + 4, halfW - 3);
                    int ly = rng.Next(-halfH + 4, halfH - 3);
                    if (!CanPlaceNaturalObjectAt(chunk, mc, cw, ch, lx, ly, out Vector3 worldPos)) continue;
                    int attrId = treePool[rng.Next(treePool.Length)];
                    if (SpawnNaturalObject(gc, chunk, attrId, lx, ly, worldPos))
                        spawnedTrees++;
                }
            }
            catch { }
        }

        private static void PickChunkSpawnPool(
            ChunkType ct, float chunkLevel,
            out int[] orePool, out int oreCount,
            out int[] treePool, out int treeCount)
        {
            if (ct == ChunkType.NuclearPlant || ct == ChunkType.Edge || ct == ChunkType.SuperFab)
            {
                orePool = new[] { IndustryCatalog.ID_ORE_TUNGSTEN, IndustryCatalog.ID_ORE_URANIUM, IndustryCatalog.ID_ORE_TITANIUM };
                oreCount = 3;
                treePool = new[] { IndustryCatalog.ID_TREE_SPORE_BIOLUM };
                treeCount = 1;
                return;
            }
            if (ct == ChunkType.BioLab || ct == ChunkType.Laboratory || ct == ChunkType.Fortress || ct == ChunkType.HordeCamp)
            {
                orePool = new[] { IndustryCatalog.ID_ORE_TITANIUM, IndustryCatalog.ID_ORE_TUNGSTEN, IndustryCatalog.ID_ORE_LEAD_ZINC };
                oreCount = 3;
                treePool = new[] { IndustryCatalog.ID_TREE_SPORE_BIOLUM, IndustryCatalog.ID_TREE_IRONWOOD };
                treeCount = 2;
                return;
            }
            if (ct == ChunkType.MiningField || ct == ChunkType.AutoFactory || ct == ChunkType.EngineFactory ||
                ct == ChunkType.MilitoryFactory || ct == ChunkType.MilitaryBase || ct == ChunkType.WeaponTestingGround ||
                ct == ChunkType.JunkYard || ct == ChunkType.Armory)
            {
                orePool = new[] { IndustryCatalog.ID_ORE_LEAD_ZINC, IndustryCatalog.ID_ORE_BAUXITE, IndustryCatalog.ID_ORE_TITANIUM };
                oreCount = 3;
                treePool = new[] { IndustryCatalog.ID_TREE_IRONWOOD };
                treeCount = 1;
                return;
            }
            if (ct == ChunkType.Port || ct == ChunkType.Dock || ct == ChunkType.LandingBeach)
            {
                orePool = new[] { IndustryCatalog.ID_ORE_QUARTZ, IndustryCatalog.ID_ORE_BAUXITE };
                oreCount = 2;
                treePool = new[] { IndustryCatalog.ID_TREE_LATEX_PINE };
                treeCount = 1;
                return;
            }
            if (ct == ChunkType.Town || ct.IsCommercialTownChunk())
            {
                orePool = new[] { IndustryCatalog.ID_ORE_BAUXITE };
                oreCount = 1;
                treePool = new[] { IndustryCatalog.ID_TREE_LATEX_PINE };
                treeCount = 1;
                return;
            }

            // Default wilderness / Forest / Farm / Field / Cabin
            orePool = chunkLevel >= 2.0f
                ? new[] { IndustryCatalog.ID_ORE_BAUXITE, IndustryCatalog.ID_ORE_LEAD_ZINC, IndustryCatalog.ID_ORE_TITANIUM, IndustryCatalog.ID_ORE_QUARTZ }
                : new[] { IndustryCatalog.ID_ORE_BAUXITE, IndustryCatalog.ID_ORE_LEAD_ZINC, IndustryCatalog.ID_ORE_QUARTZ };
            oreCount = 2;
            treePool = new[] { IndustryCatalog.ID_TREE_LATEX_PINE, IndustryCatalog.ID_TREE_IRONWOOD };
            treeCount = 2;
        }

        private static bool CanPlaceNaturalObjectAt(ChunkData chunk, MapController mc, int cw, int ch, int lx, int ly, out Vector3 worldPos)
        {
            float wx = chunk.coordinateX * cw + lx + 0.5f;
            float wy = chunk.coordinateY * ch + ly + 0.5f;
            worldPos = new Vector3(wx, wy, 0f);

            try
            {
                if (chunk.GetBuildingTileByLocalCoordinate(new Vector2Int(lx, ly)) != null) return false;
                if (chunk.GetTerrainObjectByLocalCoordinate(new Vector2Int(lx, ly)) != null) return false;
                if (mc.GetWaterFloat(new Vector2(wx, wy)) > 0.15f) return false;
                if (InGameController.IsInPlayerBornSafeZone(new Vector2(wx, wy))) return false;
                var cols = Physics2D.OverlapCircleAll(new Vector2(wx, wy), 0.75f);
                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                    {
                        var c = cols[i];
                        if (c == null || c.isTrigger) continue;
                        if (c.GetComponentInParent<TerrainObject>() != null) return false;
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool SpawnNaturalObject(GameController gc, ChunkData chunk, int attrId, int lx, int ly, Vector3 worldPos)
        {
            if (!gc.terrainObjectAttrDic.TryGetValue(attrId, out var attr) || attr == null)
                return false;

            var tod = new TerrainObjectData();
            tod.objectAttrId = attrId;
            tod.terrainObejctGUID = $"zind_nat_{attrId}_{chunk.coordinateX}_{chunk.coordinateY}_{lx}_{ly}";
            tod.hp = attr.defaultHP;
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

            var spawned = gc.AddTerrainObject(tod, worldPos, false);
            if (spawned != null && IndustryNetSync.IsHost)
            {
                try { ZedZone.Net.NetTerrainSync.ReportPlaced(spawned); } catch { }
            }
            if (spawned != null && spawned.spriteRenderer != null)
            {
                if (IndustryCatalog.OresById.TryGetValue(attrId, out var od) && od.Sprite != null)
                    spawned.spriteRenderer.sprite = od.Sprite;
                else if (IndustryCatalog.TreesById.TryGetValue(attrId, out var td) && td.Sprite != null)
                    spawned.spriteRenderer.sprite = td.Sprite;
                return true;
            }
            return spawned != null;
        }

        internal static bool IsDepositWorthPersisting(ChunkDepositRecord dep)
        {
            if (dep == null) return false;
            return dep.Prospected || dep.CoreSampled || dep.RemainingReserves < dep.TotalReserves;
        }

        internal static ChunkDepositRecord GetOrCreateDepositAtWorldPos(Vector2 worldPos)
        {
            var mc = MapController.instance;
            if (mc == null) return null;
            Vector2Int coord = mc.GetChunkCoordinateByPosition(worldPos);
            var bc = mc.GetChunkByCoordinate(coord);
            ChunkData chunk = bc != null ? bc.chunkData : null;
            if (chunk == null && mc.chunkDataCache != null) mc.chunkDataCache.TryGetValue(coord, out chunk);
            if (chunk != null) return GetOrCreateDeposit(chunk);

            // Deterministic synthetic fallback if chunk cache isn't loaded yet
            string fallbackKey = $"xy:{coord.x},{coord.y}";
            var store = IndustryPersistence.CurrentStore;
            if (!store.Deposits.TryGetValue(fallbackKey, out var dep))
            {
                dep = CreateDeterministicDeposit(fallbackKey, ChunkType.Field, coord.x, coord.y);
                store.Deposits[fallbackKey] = dep;
            }
            return dep;
        }

        internal static ChunkDepositRecord GetOrCreateDeposit(ChunkData chunk)
        {
            if (chunk == null) return null;
            string key = BuildChunkKey(chunk);
            if (string.IsNullOrEmpty(key)) return null;
            var store = IndustryPersistence.CurrentStore;
            if (!store.Deposits.TryGetValue(key, out var dep) || dep == null)
            {
                dep = CreateDeterministicDeposit(key, chunk.chunkType, chunk.coordinateX, chunk.coordinateY);
                store.Deposits[key] = dep;
            }
            return dep;
        }

        private static ChunkDepositRecord CreateDeterministicDeposit(string key, ChunkType ct, int cx, int cy)
        {
            IndustryCatalog.EnsureInitialized();
            int seed = (cx * 486187739) ^ (cy * 16777619) ^ (int)ct ^ 0x7B19;
            var rng = new System.Random(seed);
            var im = ItemManager.instance;

            int idIronOre = IndustryCatalog.ResolveVanillaItem(im, 3, new[] { "铁矿石" }, new[] { "Iron Ore" }, 3);
            int idCopperOre = IndustryCatalog.ResolveVanillaItem(im, 4, new[] { "铜矿石" }, new[] { "Copper Ore" }, 4);
            int idSulfur = IndustryCatalog.ResolveVanillaItem(im, 38, new[] { "硫石", "硫磺" }, new[] { "Sulfur" }, 38);
            int idSalt = IndustryCatalog.ResolveVanillaItem(im, 40, new[] { "盐" }, new[] { "Salt" }, 38);

            int idBauxite = IndustryCatalog.IdOf(IndustryCatalog.G_ORE_BAUXITE);
            int idLeadZinc = IndustryCatalog.IdOf(IndustryCatalog.G_ORE_LEAD_ZINC);
            int idTi = IndustryCatalog.IdOf(IndustryCatalog.G_ORE_TITANIUM);
            int idWC = IndustryCatalog.IdOf(IndustryCatalog.G_ORE_TUNGSTEN);
            int idQuartz = IndustryCatalog.IdOf(IndustryCatalog.G_ORE_QUARTZ);
            int idUranium = IndustryCatalog.IdOf(IndustryCatalog.G_ORE_URANIUM);
            int idGoldDust = IndustryCatalog.IdOf(IndustryCatalog.G_DUST_GOLD);
            int idSpore = IndustryCatalog.IdOf(IndustryCatalog.G_RAW_SPORE);

            if (ct == ChunkType.NuclearPlant || ct == ChunkType.Edge || ct == ChunkType.SuperFab)
            {
                int res = rng.Next(2400, 3601);
                return new ChunkDepositRecord
                {
                    ChunkKey = key,
                    BiomeGroup = "NuclearRift",
                    BiomeGroupZh = "二岛核电站 / 强辐射裂谷",
                    TotalReserves = res,
                    RemainingReserves = res,
                    PrimaryItemId = idWC, PrimaryPct = 45,
                    SecondaryItemId = idUranium, SecondaryPct = 40,
                    TertiaryItemId = idGoldDust, TertiaryPct = 15,
                    RecommendedToolZh = "重型深层采矿钻机 + 核电 + 加速/节能满插卡",
                };
            }
            if (ct == ChunkType.BioLab || ct == ChunkType.Laboratory || ct == ChunkType.Fortress || ct == ChunkType.HordeCamp)
            {
                int res = rng.Next(2200, 3401);
                return new ChunkDepositRecord
                {
                    ChunkKey = key,
                    BiomeGroup = "BioFortress",
                    BiomeGroupZh = "二岛生化实验室 / 领地要塞",
                    TotalReserves = res,
                    RemainingReserves = res,
                    PrimaryItemId = idTi, PrimaryPct = 40,
                    SecondaryItemId = idSulfur, SecondaryPct = 35,
                    TertiaryItemId = idSpore, TertiaryPct = 25,
                    RecommendedToolZh = "建议配装自动炮台供弹装弹器护卫矿井",
                };
            }
            if (ct == ChunkType.MiningField || ct == ChunkType.AutoFactory || ct == ChunkType.EngineFactory ||
                ct == ChunkType.MilitoryFactory || ct == ChunkType.MilitaryBase || ct == ChunkType.WeaponTestingGround || ct == ChunkType.Armory)
            {
                int res = rng.Next(2000, 3201);
                return new ChunkDepositRecord
                {
                    ChunkKey = key,
                    BiomeGroup = "QuarryMilitary",
                    BiomeGroupZh = "采石矿场 / 工厂区 / 军事基地",
                    TotalReserves = res,
                    RemainingReserves = res,
                    PrimaryItemId = idLeadZinc, PrimaryPct = 40,
                    SecondaryItemId = idCopperOre, SecondaryPct = 35,
                    TertiaryItemId = idTi, TertiaryPct = 25,
                    RecommendedToolZh = "工业核心产区 · 推荐插消音防尸潮模块",
                };
            }
            if (ct == ChunkType.Ocean || ct == ChunkType.Lake || ct == ChunkType.Port || ct == ChunkType.Dock || ct == ChunkType.LandingBeach)
            {
                int res = rng.Next(1200, 2001);
                return new ChunkDepositRecord
                {
                    ChunkKey = key,
                    BiomeGroup = "CoastPort",
                    BiomeGroupZh = "海岸 / 湖畔 / 港口码头",
                    TotalReserves = res,
                    RemainingReserves = res,
                    PrimaryItemId = idSalt, PrimaryPct = 40,
                    SecondaryItemId = idQuartz, SecondaryPct = 40,
                    TertiaryItemId = idBauxite, TertiaryPct = 20,
                    RecommendedToolZh = "沿岸富淡水区 · 可就近配电动深井抽水泵",
                };
            }

            int plainRes = rng.Next(1400, 2201);
            return new ChunkDepositRecord
            {
                ChunkKey = key,
                BiomeGroup = "PlainTown",
                BiomeGroupZh = "一岛野外 / 农场 / 城镇",
                TotalReserves = plainRes,
                RemainingReserves = plainRes,
                PrimaryItemId = idIronOre, PrimaryPct = 45,
                SecondaryItemId = idBauxite, SecondaryPct = 35,
                TertiaryItemId = idQuartz, TertiaryPct = 20,
                RecommendedToolZh = "起步浅层矿田：需 T2 涡轮机 (+4kW) 或满节能钻机 (640W)",
            };
        }

        internal static string RunHandheldProspectorScan(HumanCharacterController player)
        {
            IndustryOreMapSystem.OpenOreMapFromDirectTrigger(player);
            return "";
        }

        internal static void StampCoreSampleItem(ItemData item, ChunkDepositRecord dep)
        {
            if (item == null || dep == null) return;
            string payload = $"{dep.ChunkKey}|{dep.BiomeGroupZh}|{dep.RemainingReserves}/{dep.TotalReserves}|{GetItemDisplayName(dep.PrimaryItemId)} {dep.PrimaryPct}%|{GetItemDisplayName(dep.SecondaryItemId)} {dep.SecondaryPct}%|{GetItemDisplayName(dep.TertiaryItemId)} {dep.TertiaryPct}%";
            try { item.SetProperty("zind_cs_info", payload); } catch { }
        }

        internal static void AppendCoreSampleDetail(ItemData item, ref string result)
        {
            if (item == null || item.itemId != IndustryCatalog.IdOf(IndustryCatalog.G_PART_CORE_SAMPLE)) return;
            try
            {
                string raw = item.GetProperty("zind_cs_info");
                if (string.IsNullOrEmpty(raw))
                {
                    result = (result ?? "").TrimEnd() + "\n\n" +
                             IndustryL10n.L(
                                 "[未钻探空白样本管] 放入【地质钻探取样仪】通电取样后可记录对应区块矿床。",
                                 "[Blank Core Tube] Run inside a Powered Core Sample Drill to record a chunk deposit.");
                    return;
                }
                string[] parts = raw.Split('|');
                if (parts.Length < 6) return;
                string liveText = parts[2];
                if (TryParseCoreSamplePayload(raw, out var parsed) &&
                    IndustryPersistence.CurrentStore.Deposits.TryGetValue(parsed.ChunkKey, out var liveDep) &&
                    liveDep != null)
                {
                    liveText = $"{liveDep.RemainingReserves} / {liveDep.TotalReserves}" +
                               IndustryL10n.L(" (实时)", " (Live)");
                }
                result = (result ?? "").TrimEnd() +
                         "\n\n" + IndustryL10n.L("[地质岩芯勘探报告]", "[Geological Core Report]") +
                         "\n" + IndustryL10n.L("区块坐标：", "Chunk: ") + parts[0] +
                         "\n" + IndustryL10n.L("地理群落：", "Biome: ") + parts[1] +
                         "\n" + IndustryL10n.L("地下有限储量：", "Reserves: ") + liveText +
                         "\n" + IndustryL10n.L("矿层配比：", "Ores: ") + $"{parts[3]} / {parts[4]} / {parts[5]}" +
                         "\n" + IndustryL10n.L("放入【手持地质矿脉雷达】样本舱后，可在全图实时追踪此区块。",
                             "Insert into a Handheld Mineral Prospector's Sample Bay to track live on the map.");
            }
            catch { }
        }

        internal static string GetItemDisplayName(int itemId)
        {
            if (itemId < 0) return "未知矿物";
            var im = ItemManager.instance;
            if (im == null) return "#" + itemId;
            var a = im.FindItemAttrById(itemId);
            if (a == null) return "#" + itemId;
            return !string.IsNullOrEmpty(a.ItemName) ? a.ItemName : (!string.IsNullOrEmpty(a.itemName) ? a.itemName : "#" + itemId);
        }
    }

    internal static class ChunkTypeExt
    {
        internal static bool IsCommercialTownChunk(this ChunkType self)
        {
            return self == ChunkType.SuperMarket || self == ChunkType.GunShop || self == ChunkType.Hospital ||
                   self == ChunkType.GasStation || self == ChunkType.Mall || self == ChunkType.Stadium || self == ChunkType.TrainStation;
        }
    }
}
