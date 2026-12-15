using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    public sealed class RvSavedPropPair
    {
        public string Key { get; set; }
        public string Value { get; set; }
    }

    public sealed class RvSavedItem
    {
        public int ItemId { get; set; } = -1;
        public float Number { get; set; } = 1f;
        public float Durability { get; set; } = 100f;
        public int CoordX { get; set; }
        public int CoordY { get; set; }
        public bool Rotated { get; set; }
        public string PaintId { get; set; }
        public string Password { get; set; }
        public float[] Properties { get; set; }
        public List<RvSavedPropPair> PropertyPairs { get; set; }
        public RvSavedInventory SubInventory { get; set; }
    }

    public sealed class RvSavedInventory
    {
        public int SizeX { get; set; } = 6;
        public int SizeY { get; set; } = 6;
        public string TitleName { get; set; }
        public List<RvSavedItem> Items { get; set; } = new List<RvSavedItem>();
    }

    public sealed class RvSavedFurniture
    {
        public int ObjectAttrId { get; set; } = -1;
        public float RelX { get; set; }
        public float RelY { get; set; }
        public bool UsesCabinCenterCoord { get; set; }
        public bool UsesNormalizedZoneCoord { get; set; }
        public int CabinZone { get; set; } // 0=主舱, 1=无门侧拓展舱, 2=车门侧拓展舱, 3=重型尾顶平台
        public float NormU { get; set; }   // 车尾(-1) -> 车头(+1)
        public float NormV { get; set; }   // 无门侧(-1) -> 车门侧(+1)
        public string SourceGuid { get; set; } = "";
        public int Direction { get; set; }
        public int StandVz { get; set; }
        public float Hp { get; set; } = 100f;
        public int SpriteIndex { get; set; }
        public string CustomName { get; set; }
        public float FireBurningProcess { get; set; }
        public string[] Properties { get; set; }
        public RvSavedInventory Inv1 { get; set; }
        public RvSavedInventory Inv2 { get; set; }
        public RvSavedInventory Inv3 { get; set; }
    }

    public sealed class RvCabin3DFurnitureItem
    {
        public string Uid { get; set; } = "";
        public int AttrId { get; set; } = -1;
        public int Zone { get; set; } // 0=主舱, 1=左拓展舱(+X), 2=右拓展舱(-X), 3=车尾露台/车顶
        public float BpX { get; set; }
        public float BpY { get; set; }
        public int YawStep { get; set; } // 0..3 (顺时针 90°)
        public string CustomName { get; set; } = "";
        public bool SwitchOn { get; set; } = true;
        public int SearchlightYawStep { get; set; }
        public float WaterLiters { get; set; } = 30f;
        public int StorageTier { get; set; }
        public float LastChillGameTime { get; set; } = -1f;
        public bool LastChillPowered { get; set; } = true;
        public RvSavedInventory Inv { get; set; }
        public RvSavedInventory Inv2 { get; set; }
        public RvSavedInventory Inv3 { get; set; }
    }

    public enum RvMusicSourceKind
    {
        NetEaseSong = 0,
        NetEaseDj = 1,
        DirectUrl = 2,
        LocalFile = 3,
    }

    public enum RvMusicLoopMode
    {
        ListLoop = 0,
        SingleLoop = 1,
        Shuffle = 2,
    }

    public sealed class RvMusicTrack
    {
        public int SourceKind { get; set; }
        public string SourceId { get; set; } = "";
        public string Title { get; set; } = "";
        public string Artist { get; set; } = "";
        public int DurationSec { get; set; }
        public bool IsVip { get; set; }
        public string CustomUrl { get; set; } = "";

        internal RvMusicTrack Clone()
        {
            return new RvMusicTrack
            {
                SourceKind = SourceKind,
                SourceId = SourceId ?? "",
                Title = Title ?? "",
                Artist = Artist ?? "",
                DurationSec = DurationSec,
                IsVip = IsVip,
                CustomUrl = CustomUrl ?? "",
            };
        }

        internal bool Matches(RvMusicTrack other)
        {
            if (other == null) return false;
            if (SourceKind != other.SourceKind) return false;
            if (SourceKind == (int)RvMusicSourceKind.DirectUrl)
                return string.Equals(CustomUrl ?? "", other.CustomUrl ?? "", StringComparison.Ordinal);
            return string.Equals(SourceId ?? "", other.SourceId ?? "", StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class RvPersistentRecord
    {
        public string RvUid { get; set; }
        public int KindInt { get; set; }
        public string CustomName { get; set; } = "";
        public string PaintId { get; set; } = "default";
        public bool IsParked { get; set; }
        public int ParkedFacing { get; set; }
        public float ParkedEulerZ { get; set; }
        public bool HasParkedEulerZ { get; set; }
        public float ParkedX { get; set; }
        public float ParkedY { get; set; }
        public int ParkedZLevel { get; set; }
        public bool DoorOpen { get; set; }
        public bool ShuttersClosed { get; set; }
        public bool CabinLightsOn { get; set; } = true;
        public float CabinLightBrightness { get; set; } = 0.55f;

        public float GetNormalizedCabinLightBrightness()
        {
            if (CabinLightBrightness <= 0.01f) return 0.55f;
            return Mathf.Clamp(CabinLightBrightness, 0.10f, 1.00f);
        }

        public float BatteryWh { get; set; } = 700f;
        public float MaxBatteryWh { get; set; } = 1000f;
        public bool ExternalPowerExportOn { get; set; }
        public bool GridChargeEnabled { get; set; } = true;
        public bool EmergencyFuelGenOn { get; set; } = false;
        public float PlowDurability { get; set; } = -1f;
        public bool PlowEnabled { get; set; } = true;
        public bool PlowAllowMineOre { get; set; } = true;
        public float CleanWaterLiters { get; set; } = 15f;
        public float RawRainWaterLiters { get; set; } = 5f;
        public float MaxWaterLiters { get; set; } = 40f;

        public bool HasBullbar { get; set; }
        public bool HasFrontSpikes { get; set; }
        public bool HasCompositeArmor { get; set; }
        public bool HasWindowShutters { get; set; }
        public bool HasSolarArray { get; set; }
        public bool HasAwningKit { get; set; }
        public bool HasRoofRailings { get; set; }
        public bool HasRoofTurret { get; set; }
        public bool HasArcFurnace { get; set; }
        public bool HasSmartTerminal { get; set; }
        public int ArcFurnaceTier { get; set; } // 0=Lv.1(1.0x/120W), 1=Lv.2(2.5x/200W), 2=Lv.3(5.0x/300W), 3=Lv.4(10.0x/420W)
        public bool ArcFurnaceRunning { get; set; } = true;
        public float ArcFurnaceMeltProgress { get; set; }
        public RvSavedInventory ArcFurnaceInputInv { get; set; }
        public RvSavedInventory ArcFurnaceOutputInv { get; set; }
        public Dictionary<int, float> ArcFurnaceCarry { get; set; } = new Dictionary<int, float>();
        public int TurretAmmoCount { get; set; }
        public int TurretAmmoItemId { get; set; }
        public int TurretAmmoMode { get; set; } // 0=自动兼容旧档, 1=5.56mm, 2=7.62mm, 3=.50 BMG(仅重型)

        public bool HasUnpackedLiveFurniture { get; set; }
        public List<string> ParkedFurnitureGuids { get; set; } = new List<string>();
        public List<RvSavedFurniture> SavedFurniture { get; set; } = new List<RvSavedFurniture>();

        public bool SlideOutExpanded { get; set; }
        public List<RvCabin3DFurnitureItem> Cabin3DFurniture { get; set; } = new List<RvCabin3DFurnitureItem>();
        public bool LegacyV1Migrated { get; set; }

        public List<RvMusicTrack> MusicPlaylist { get; set; } = new List<RvMusicTrack>();
        public int MusicCurrentIndex { get; set; }
        public float MusicVolume { get; set; } = 0.72f;
        public int MusicLoopMode { get; set; }
        public bool MusicShowLyrics { get; set; } = true;
        public bool MusicAttractZombies { get; set; }

        public string OwnerKey { get; set; } = "";
        public string OwnerName { get; set; } = "";
        public bool IsSecurityLocked { get; set; }
        public List<string> Whitelist { get; set; } = new List<string>();

        // 离线/未加载时仍可供智能遥控器读取的最近位置与基础工况快照
        public bool HasLastWorldPos { get; set; }
        public float LastWorldX { get; set; }
        public float LastWorldY { get; set; }
        public int LastZLevel { get; set; }
        public float LastFuelPct { get; set; } = -1f;
        public float LastHullPct { get; set; } = -1f;
        public string LastMapId { get; set; } = "";
        public int LastIslandIndex { get; set; } = -1; // -1=旧存档未记录(推定为一岛), 0=一岛, 1=二岛, >=2=后续岛屿
        public bool LastOnSecondIsland { get; set; }

        // 专属 3D 实时喷漆与痛车涂装 PNG 独立图层档案（存放在 Application.persistentDataPath/ZedRV/paint/）
        public string Custom3DPaintFile { get; set; } = "";
        public string Custom3DTurretPaintFile { get; set; } = "";
        public bool Custom3DPaintRealisticShade { get; set; } = true;

        // 车内墙纸与地板纸（"" = 原厂默认, "preset:*" = 内置预设, "file:*" = 本地自定义导图）
        public string InteriorWallTex { get; set; } = "";
        public string InteriorFloorTex { get; set; } = "";
        public float InteriorWallTile { get; set; } = 1.0f;
        public float InteriorFloorTile { get; set; } = 2.0f;

        public RvKind Kind => (RvKind)KindInt;

        public bool GetUpgrade(RvUpgradeSlot slot)
        {
            switch (slot)
            {
                case RvUpgradeSlot.Bullbar: return HasBullbar;
                case RvUpgradeSlot.FrontSpikes: return HasFrontSpikes;
                case RvUpgradeSlot.CompositeArmor: return HasCompositeArmor;
                case RvUpgradeSlot.WindowShutters: return HasWindowShutters;
                case RvUpgradeSlot.SolarArray: return HasSolarArray;
                case RvUpgradeSlot.AwningKit: return HasAwningKit;
                case RvUpgradeSlot.RoofRailings: return HasRoofRailings;
                case RvUpgradeSlot.RoofTurret: return HasRoofTurret;
                case RvUpgradeSlot.ArcFurnace: return HasArcFurnace;
                case RvUpgradeSlot.SmartTerminal: return HasSmartTerminal;
                default: return false;
            }
        }

        public void SetUpgrade(RvUpgradeSlot slot, bool val)
        {
            switch (slot)
            {
                case RvUpgradeSlot.Bullbar: HasBullbar = val; break;
                case RvUpgradeSlot.FrontSpikes: HasFrontSpikes = val; break;
                case RvUpgradeSlot.CompositeArmor: HasCompositeArmor = val; break;
                case RvUpgradeSlot.WindowShutters: HasWindowShutters = val; break;
                case RvUpgradeSlot.SolarArray: HasSolarArray = val; break;
                case RvUpgradeSlot.AwningKit: HasAwningKit = val; break;
                case RvUpgradeSlot.RoofRailings: HasRoofRailings = val; break;
                case RvUpgradeSlot.RoofTurret: HasRoofTurret = val; break;
                case RvUpgradeSlot.ArcFurnace: HasArcFurnace = val; break;
                case RvUpgradeSlot.SmartTerminal: HasSmartTerminal = val; break;
            }
            RecalculateCapacities();
        }

        public void RecalculateCapacities()
        {
            CustomName ??= "";
            Custom3DPaintFile ??= "";
            Custom3DTurretPaintFile ??= "";
            InteriorWallTex = RvInteriorSurfaces.NormalizeKey(InteriorWallTex);
            InteriorFloorTex = RvInteriorSurfaces.NormalizeKey(InteriorFloorTex);
            InteriorWallTile = RvInteriorSurfaces.ClampTile(InteriorWallTile, false);
            InteriorFloorTile = RvInteriorSurfaces.ClampTile(InteriorFloorTile, true);
            LastMapId ??= "";
            PaintId = RvPaintThemes.NormalizeId(PaintId);
            float baseBat = Kind == RvKind.HeavyExpandable ? 2200f : 1000f;
            MaxBatteryWh = HasSolarArray ? baseBat * 1.5f : baseBat;
            BatteryWh = Mathf.Clamp(BatteryWh, 0f, MaxBatteryWh);
            MaxWaterLiters = Kind == RvKind.HeavyExpandable ? 100f : 40f;
            CleanWaterLiters = Mathf.Clamp(CleanWaterLiters, 0f, MaxWaterLiters);
            RawRainWaterLiters = Mathf.Clamp(RawRainWaterLiters, 0f, MaxWaterLiters);
            int maxTurretAmmo = Kind == RvKind.HeavyExpandable ? 600 : 300;
            TurretAmmoCount = Mathf.Clamp(TurretAmmoCount, 0, maxTurretAmmo);
            int maxTurretMode = Kind == RvKind.HeavyExpandable ? 3 : 2;
            TurretAmmoMode = Mathf.Clamp(TurretAmmoMode, 0, maxTurretMode);

            MusicPlaylist ??= new List<RvMusicTrack>();
            ArcFurnaceTier = Mathf.Clamp(ArcFurnaceTier, 0, 3);
            ArcFurnaceCarry ??= new Dictionary<int, float>();
            if (float.IsNaN(ArcFurnaceMeltProgress) || float.IsInfinity(ArcFurnaceMeltProgress)) ArcFurnaceMeltProgress = 0f;
            ArcFurnaceMeltProgress = Mathf.Clamp01(ArcFurnaceMeltProgress);
            if (float.IsNaN(MusicVolume) || float.IsInfinity(MusicVolume)) MusicVolume = 0.72f;
            MusicVolume = Mathf.Clamp01(MusicVolume);
            MusicLoopMode = Mathf.Clamp(MusicLoopMode, 0, 2);
            if (MusicCurrentIndex < 0 || (MusicPlaylist.Count > 0 && MusicCurrentIndex >= MusicPlaylist.Count))
                MusicCurrentIndex = 0;

            OwnerKey ??= "";
            OwnerName ??= "";
            SavedFurniture ??= new List<RvSavedFurniture>();
            Cabin3DFurniture ??= new List<RvCabin3DFurnitureItem>();
            ParkedFurnitureGuids ??= new List<string>();
            if (ParkedFurnitureGuids.Count > 0)
            {
                var seenG = new HashSet<string>(StringComparer.Ordinal);
                var cleanedG = new List<string>(ParkedFurnitureGuids.Count);
                for (int i = 0; i < ParkedFurnitureGuids.Count; i++)
                {
                    string g = (ParkedFurnitureGuids[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(g) && seenG.Add(g))
                        cleanedG.Add(g);
                }
                ParkedFurnitureGuids = cleanedG;
            }
            Whitelist ??= new List<string>();
            if (Whitelist.Count > 0)
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var cleaned = new List<string>(Whitelist.Count);
                for (int i = 0; i < Whitelist.Count; i++)
                {
                    string entry = (Whitelist[i] ?? "").Trim();
                    if (!string.IsNullOrEmpty(entry) && seen.Add(entry))
                        cleaned.Add(entry);
                }
                Whitelist = cleaned;
            }
        }
    }

    public sealed class RvRespawnBinding
    {
        public string RvUid { get; set; } = "";
        public string BedUid { get; set; } = "";
        public string MapId { get; set; } = "";
        public int IslandIndex { get; set; }
    }

    public sealed class RvWorldStore
    {
        public long LastSavedUtcTicks { get; set; }
        public int WildHeavySpawnCount { get; set; }
        public int WildLightSpawnCount { get; set; }
        public bool StarterLightRvSpawned { get; set; }
        public string StarterLightRvUid { get; set; } = "";
        public bool StarterLightRvWorldSaved { get; set; }
        public Dictionary<string, RvPersistentRecord> Records { get; set; } = new Dictionary<string, RvPersistentRecord>();
        public Dictionary<string, RvRespawnBinding> RespawnBindings { get; set; } = new Dictionary<string, RvRespawnBinding>();
    }

    internal static class RvStatePersistence
    {
        private const string CloudSyncPrefix = "ZEDRV_CLOUD_V1:";
        private const int MaxCloudMirrorChars = 512 * 1024;
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { WriteIndented = true };
        private static readonly JsonSerializerOptions CompactJsonOpts = new JsonSerializerOptions { WriteIndented = false };
        private static string _loadedWorldKey = "";
        private static RvWorldStore _store = new RvWorldStore();
        private static bool _warnedCloudTooLarge;

        internal static RvWorldStore CurrentStore => _store;

        internal static void GetCurrentIslandContext(out string mapId, out int islandIndex, out bool onSecondIsland)
        {
            mapId = "";
            islandIndex = 0;
            onSecondIsland = false;
            try
            {
                var gc = GameController.instance;
                var gd = gc != null ? (gc.gameData ?? gc._gameData) : null;
                if (gd != null)
                {
                    if (gd.mapData != null && !string.IsNullOrEmpty(gd.mapData.mapId))
                        mapId = gd.mapData.mapId;
                    else if (gd.mapConfigData != null && !string.IsNullOrEmpty(gd.mapConfigData.mapId))
                        mapId = gd.mapConfigData.mapId;

                    onSecondIsland = gd.isOnSecondIsland;
                    islandIndex = onSecondIsland
                        ? 1
                        : (gd.isStoryMode && gd.activeIslandIndex >= 0 ? gd.activeIslandIndex : 0);
                }

                if (string.IsNullOrEmpty(mapId))
                {
                    var mc = MapController.instance;
                    if (mc != null && mc.mapData != null && !string.IsNullOrEmpty(mc.mapData.mapId))
                        mapId = mc.mapData.mapId;
                }
            }
            catch { }
        }

        internal static void StampRecordCurrentIsland(RvPersistentRecord rec)
        {
            if (rec == null) return;
            GetCurrentIslandContext(out string mid, out int idx, out bool on2);
            if (!string.IsNullOrEmpty(mid)) rec.LastMapId = mid;
            rec.LastIslandIndex = idx;
            rec.LastOnSecondIsland = on2;
        }

        internal static bool IsRecordOnCurrentIsland(RvPersistentRecord rec, string curMapId, int curIslandIdx, bool curOnSecond)
        {
            if (rec == null) return false;
            if (!string.IsNullOrEmpty(rec.LastMapId) && !string.IsNullOrEmpty(curMapId))
                return string.Equals(rec.LastMapId, curMapId, StringComparison.Ordinal);
            if (rec.LastIslandIndex >= 0)
                return rec.LastIslandIndex == curIslandIdx && rec.LastOnSecondIsland == curOnSecond;
            return !curOnSecond && curIslandIdx == 0;
        }

        internal static string GetRecordIslandBadge(RvPersistentRecord rec)
        {
            if (rec != null && (rec.LastOnSecondIsland || rec.LastIslandIndex == 1))
                return RvL10n.L("[二岛]", "[二島]", "[Island 2]");
            if (rec != null && rec.LastIslandIndex >= 2)
                return RvL10n.L($"[第{rec.LastIslandIndex + 1}岛]", $"[第{rec.LastIslandIndex + 1}島]", $"[Island {rec.LastIslandIndex + 1}]");
            return RvL10n.L("[一岛]", "[一島]", "[Island 1]");
        }

        internal static string GetCurrentWorldKey()
        {
            try
            {
                var gd = GameController.instance?.gameData ?? GameController.instance?._gameData;
                if (gd != null && !string.IsNullOrEmpty(gd.id)) return gd.id;
            }
            catch { }
            return "default_world";
        }

        private static string GetStoreFilePath(string worldKey)
        {
            string dir = Path.Combine(Application.persistentDataPath, "ZedRV");
            Directory.CreateDirectory(dir);
            var clean = new System.Text.StringBuilder(worldKey.Length);
            foreach (char c in worldKey)
            {
                clean.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            return Path.Combine(dir, clean.ToString() + ".json");
        }

        private static int ComputeStoreRichnessScore(RvWorldStore s)
        {
            if (s == null) return 0;
            int score = 0;
            if (s.StarterLightRvSpawned) score += 2;
            if (s.Records != null)
            {
                score += s.Records.Count * 100;
                foreach (var kv in s.Records)
                {
                    var rec = kv.Value;
                    if (rec == null) continue;
                    if (rec.HasBullbar) score += 20;
                    if (rec.HasFrontSpikes) score += 20;
                    if (rec.HasCompositeArmor) score += 20;
                    if (rec.HasWindowShutters) score += 20;
                    if (rec.HasSolarArray) score += 20;
                    if (rec.HasAwningKit) score += 20;
                    if (rec.HasRoofRailings) score += 20;
                    if (rec.HasRoofTurret) score += 20;
                    if (rec.HasArcFurnace) score += 20;
                    if (rec.HasSmartTerminal) score += 20;
                    if (rec.ArcFurnaceTier > 0) score += rec.ArcFurnaceTier * 10;
                    if (rec.Cabin3DFurniture != null) score += rec.Cabin3DFurniture.Count * 10;
                    if (rec.SavedFurniture != null) score += rec.SavedFurniture.Count * 10;
                    if (rec.MusicPlaylist != null) score += Math.Min(rec.MusicPlaylist.Count, 20);
                    if (!string.IsNullOrEmpty(rec.PaintId) && !string.Equals(rec.PaintId, "default", StringComparison.Ordinal))
                        score += 5;
                }
            }
            if (s.RespawnBindings != null)
            {
                score += s.RespawnBindings.Count * 5;
            }
            return score;
        }

        private static bool ShouldPreferCloudStore(RvWorldStore localStore, RvWorldStore cloudStore)
        {
            if (cloudStore == null) return false;
            if (localStore == null) return true;
            if (cloudStore.LastSavedUtcTicks > 0 && localStore.LastSavedUtcTicks > 0)
            {
                if (cloudStore.LastSavedUtcTicks != localStore.LastSavedUtcTicks)
                    return cloudStore.LastSavedUtcTicks > localStore.LastSavedUtcTicks;
            }
            else if (cloudStore.LastSavedUtcTicks > 0 && localStore.LastSavedUtcTicks <= 0)
            {
                int cloudScore = ComputeStoreRichnessScore(cloudStore);
                int localScore = ComputeStoreRichnessScore(localStore);
                return cloudScore >= localScore;
            }
            return ComputeStoreRichnessScore(cloudStore) > ComputeStoreRichnessScore(localStore);
        }

        private static void NormalizeStore(RvWorldStore s)
        {
            if (s == null) return;
            s.StarterLightRvUid ??= "";
            if (s.Records == null) s.Records = new Dictionary<string, RvPersistentRecord>();
            if (s.RespawnBindings == null) s.RespawnBindings = new Dictionary<string, RvRespawnBinding>();
            foreach (var kv in s.Records)
            {
                kv.Value?.RecalculateCapacities();
            }
        }

        internal static void SyncStoreToGameDataCloudMirror(GameData targetGd = null)
        {
            try
            {
                var gc = GameController.instance;
                var gd = targetGd ?? (gc != null ? (gc.gameData ?? gc._gameData) : null);
                if (gd == null || _store == null) return;
                if (string.IsNullOrEmpty(_loadedWorldKey)) return;
                if (!string.IsNullOrEmpty(gd.id) && !string.Equals(gd.id, _loadedWorldKey, StringComparison.Ordinal))
                    return;

                bool hasAny = (_store.Records != null && _store.Records.Count > 0)
                    || (_store.RespawnBindings != null && _store.RespawnBindings.Count > 0)
                    || _store.StarterLightRvSpawned
                    || _store.WildHeavySpawnCount > 0
                    || _store.WildLightSpawnCount > 0;
                if (!hasAny) return;

                string json = JsonSerializer.Serialize(_store, CompactJsonOpts);
                byte[] utf8 = Encoding.UTF8.GetBytes(json);
                byte[] compressed;
                using (var ms = new MemoryStream())
                {
                    using (var gz = new GZipStream(ms, System.IO.Compression.CompressionLevel.Optimal, true))
                    {
                        gz.Write(utf8, 0, utf8.Length);
                    }
                    compressed = ms.ToArray();
                }

                string encoded = CloudSyncPrefix + Convert.ToBase64String(compressed);
                if (encoded.Length > MaxCloudMirrorChars)
                {
                    if (!_warnedCloudTooLarge)
                    {
                        _warnedCloudTooLarge = true;
                        ZedRVPlugin.LogWarn($"房车云存档镜像体积超出上限 ({encoded.Length} chars)，将仅保留本地存档文件。");
                    }
                    return;
                }

                var list = gd.specialEventNameList;
                if (list == null)
                {
                    list = new Il2CppSystem.Collections.Generic.List<string>();
                    gd.specialEventNameList = list;
                }

                int replaceIdx = -1;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    string entry = list[i];
                    if (entry != null && entry.StartsWith(CloudSyncPrefix, StringComparison.Ordinal))
                    {
                        if (replaceIdx < 0)
                        {
                            replaceIdx = i;
                        }
                        else
                        {
                            list.RemoveAt(i);
                        }
                    }
                }

                if (replaceIdx >= 0 && replaceIdx < list.Count)
                    list[replaceIdx] = encoded;
                else
                    list.Add(encoded);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("写入房车 Steam 云镜像异常(不影响本地保存): " + ex.Message);
            }
        }

        private static RvWorldStore TryReadStoreFromGameDataCloudMirror(GameData gd)
        {
            if (gd == null) return null;
            try
            {
                var list = gd.specialEventNameList;
                if (list == null || list.Count == 0) return null;

                RvWorldStore best = null;
                for (int i = 0; i < list.Count; i++)
                {
                    string entry = list[i];
                    if (entry == null || !entry.StartsWith(CloudSyncPrefix, StringComparison.Ordinal))
                        continue;

                    string b64 = entry.Substring(CloudSyncPrefix.Length);
                    if (string.IsNullOrWhiteSpace(b64)) continue;

                    try
                    {
                        byte[] compressed = Convert.FromBase64String(b64);
                        using var inMs = new MemoryStream(compressed);
                        using var gz = new GZipStream(inMs, CompressionMode.Decompress);
                        using var outMs = new MemoryStream();
                        gz.CopyTo(outMs);
                        string json = Encoding.UTF8.GetString(outMs.ToArray());
                        var candidate = JsonSerializer.Deserialize<RvWorldStore>(json);
                        if (candidate != null)
                        {
                            NormalizeStore(candidate);
                            if (best == null || ShouldPreferCloudStore(best, candidate))
                                best = candidate;
                        }
                    }
                    catch { }
                }
                return best;
            }
            catch
            {
                return null;
            }
        }

        private static void WriteLocalStoreFile(string path, RvWorldStore store)
        {
            string tmp = path + ".tmp";
            string json = JsonSerializer.Serialize(store, JsonOpts);
            File.WriteAllText(tmp, json);
            File.Copy(tmp, path, true);
            File.Delete(tmp);
        }

        internal static void EnsureLoadedForCurrentWorld()
        {
            string wk = GetCurrentWorldKey();
            if (string.Equals(_loadedWorldKey, wk, StringComparison.Ordinal)) return;
            _loadedWorldKey = wk;
            _store = new RvWorldStore();
            _warnedCloudTooLarge = false;

            RvWorldStore localStore = null;
            string path = "";
            try
            {
                path = GetStoreFilePath(wk);
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    localStore = JsonSerializer.Deserialize<RvWorldStore>(json);
                    if (localStore != null)
                        NormalizeStore(localStore);
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("读取本地房车存档状态异常: " + ex.Message);
            }

            RvWorldStore cloudStore = null;
            GameData gd = null;
            try
            {
                var gc = GameController.instance;
                gd = gc != null ? (gc.gameData ?? gc._gameData) : null;
                if (gd != null && (string.IsNullOrEmpty(gd.id) || string.Equals(gd.id, wk, StringComparison.Ordinal)))
                {
                    cloudStore = TryReadStoreFromGameDataCloudMirror(gd);
                }
            }
            catch { }

            if (ShouldPreferCloudStore(localStore, cloudStore))
            {
                _store = cloudStore;
                int recCnt = _store.Records != null ? _store.Records.Count : 0;
                ZedRVPlugin.LogInfo($"已从 Steam 云存档镜像恢复当前世界房车改装/内饰数据（共 {recCnt} 辆房车记录），正在同步写入本地镜像...");
                try
                {
                    if (!string.IsNullOrEmpty(path))
                        WriteLocalStoreFile(path, _store);
                }
                catch { }
            }
            else if (localStore != null)
            {
                _store = localStore;
                if (cloudStore == null && gd != null)
                {
                    SyncStoreToGameDataCloudMirror(gd);
                }
            }
        }

        internal static void ResetSession()
        {
            _loadedWorldKey = "";
            _store = new RvWorldStore();
            _warnedCloudTooLarge = false;
        }

        internal static void SaveCurrentWorld()
        {
            try
            {
                string wk = GetCurrentWorldKey();
                _loadedWorldKey = wk;
                if (_store == null) _store = new RvWorldStore();
                _store.LastSavedUtcTicks = DateTime.UtcNow.Ticks;
                string path = GetStoreFilePath(wk);
                WriteLocalStoreFile(path, _store);
                SyncStoreToGameDataCloudMirror();
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("保存房车持久化数据失败: " + ex.Message);
            }
        }

        internal static string MakeInventoryId(string uid, RvKind kind)
        {
            return $"{RvCatalogAndAssets.RV_PERSIST_PREFIX}{uid}:{(kind == RvKind.HeavyExpandable ? "H" : "L")}";
        }

        internal static bool TryParseInventoryId(string invId, out string uid, out RvKind kind)
        {
            uid = "";
            kind = RvKind.LightCamper;
            if (string.IsNullOrEmpty(invId) || !invId.StartsWith(RvCatalogAndAssets.RV_PERSIST_PREFIX, StringComparison.Ordinal))
                return false;
            string rest = invId.Substring(RvCatalogAndAssets.RV_PERSIST_PREFIX.Length);
            int sep = rest.IndexOf(':');
            if (sep <= 0)
            {
                uid = rest;
                return !string.IsNullOrEmpty(uid);
            }
            uid = rest.Substring(0, sep);
            string tag = rest.Substring(sep + 1);
            kind = tag.StartsWith("H", StringComparison.OrdinalIgnoreCase) ? RvKind.HeavyExpandable : RvKind.LightCamper;
            return !string.IsNullOrEmpty(uid);
        }

        internal static RvPersistentRecord GetOrCreateRecord(string uid, RvKind kind, bool wreckedDefault = false)
        {
            EnsureLoadedForCurrentWorld();
            if (_store.Records.TryGetValue(uid, out var rec) && rec != null)
            {
                rec.RecalculateCapacities();
                return rec;
            }

            rec = new RvPersistentRecord
            {
                RvUid = uid,
                KindInt = (int)kind,
                IsParked = false,
                ParkedFacing = (int)RvFacing.East,
                DoorOpen = false,
                CabinLightsOn = true,
                CabinLightBrightness = 0.55f,
                LegacyV1Migrated = true,
                BatteryWh = wreckedDefault ? 60f : (kind == RvKind.HeavyExpandable ? 1500f : 700f),
                CleanWaterLiters = wreckedDefault ? 2f : (kind == RvKind.HeavyExpandable ? 35f : 15f),
                RawRainWaterLiters = wreckedDefault ? 0f : 5f,
            };
            rec.RecalculateCapacities();
            _store.Records[uid] = rec;
            SaveCurrentWorld();
            return rec;
        }

        // -----------------------------------------------------------------
        // Furniture Serialization & Restoration (Depth <= 2 & Pointer Guard)
        // -----------------------------------------------------------------

        // Vanilla direction encoding verified via GameAssembly disassembly:
        // 0 = South(Down), 1 = North(Up), 2 = East(Right), 3 = West(Left)
        private static readonly int[] DirMapEastToNorth = { 2, 3, 1, 0 };
        private static readonly int[] DirMapEastToSouth = { 3, 2, 0, 1 };
        private static readonly int[] DirMapMirrorX = { 0, 1, 3, 2 };

        private static Vector2 WorldDeltaToCanonicalEast(Vector2 worldDelta, RvFacing facing)
        {
            switch (facing)
            {
                case RvFacing.North: return new Vector2(worldDelta.y, -worldDelta.x);
                case RvFacing.West: return new Vector2(-worldDelta.x, worldDelta.y);
                case RvFacing.South: return new Vector2(-worldDelta.y, worldDelta.x);
                default: return worldDelta;
            }
        }

        private static Vector2 CanonicalEastToWorldDelta(Vector2 canonicalDelta, RvFacing facing)
        {
            switch (facing)
            {
                case RvFacing.North: return new Vector2(-canonicalDelta.y, canonicalDelta.x);
                case RvFacing.West: return new Vector2(-canonicalDelta.x, canonicalDelta.y);
                case RvFacing.South: return new Vector2(canonicalDelta.y, -canonicalDelta.x);
                default: return canonicalDelta;
            }
        }

        internal static int GetDirectionCount(TerrainObjectAttr attr, TerrainObjectData tod)
        {
            try
            {
                if (attr != null)
                {
                    var sprites = TerrainObject.GetDirectionSprites(attr, tod);
                    if (sprites != null && sprites.Length > 0)
                        return Mathf.Clamp(sprites.Length, 1, 4);
                }
            }
            catch { }
            return 4;
        }

        internal static int WorldDirToCanonicalEast(int dir, RvFacing facing, int dirCount = 4)
        {
            if (dirCount <= 1) return 0;
            if (dirCount == 2)
            {
                int d2 = ((dir % 2) + 2) % 2;
                return (facing == RvFacing.North || facing == RvFacing.South) ? (1 - d2) : d2;
            }
            int d = ((dir % 4) + 4) % 4;
            switch (facing)
            {
                case RvFacing.North: return DirMapEastToSouth[d];
                case RvFacing.West: return DirMapMirrorX[d];
                case RvFacing.South: return DirMapEastToNorth[d];
                default: return d;
            }
        }

        internal static int CanonicalEastToWorldDir(int dir, RvFacing facing, int dirCount = 4)
        {
            if (dirCount <= 1) return 0;
            if (dirCount == 2)
            {
                int d2 = ((dir % 2) + 2) % 2;
                return (facing == RvFacing.North || facing == RvFacing.South) ? (1 - d2) : d2;
            }
            int d = ((dir % 4) + 4) % 4;
            switch (facing)
            {
                case RvFacing.North: return DirMapEastToNorth[d];
                case RvFacing.West: return DirMapMirrorX[d];
                case RvFacing.South: return DirMapEastToSouth[d];
                default: return d;
            }
        }

        internal static Vector2 GetRotatedColliderHalfExtents(TerrainObjectAttr attr, int outDir)
        {
            // TerrainObject.GetPlaceCheckBox computes fullSize = attr.colliderSize * 0.5f and swaps X/Y for dir 2 or 3.
            Vector2 full = (attr != null ? attr.colliderSize : Vector2.one) * 0.5f;
            int d = ((outDir % 4) + 4) % 4;
            if (d == 2 || d == 3)
                full = new Vector2(full.y, full.x);
            return new Vector2(Mathf.Max(0.16f, full.x * 0.5f), Mathf.Max(0.16f, full.y * 0.5f));
        }

        internal static Vector2 ChunkLocalToWorld(Vector2 localPos, Vector2Int chunkCoord)
        {
            return new Vector2(
                chunkCoord.x * (float)MapController.chunkWidth + localPos.x,
                chunkCoord.y * (float)MapController.chunkHeight + localPos.y);
        }

        internal static RvSavedFurniture CaptureTerrainObject(
            TerrainObject to,
            Vector2 cabinCenterWorld,
            RvFacing facing,
            RvParkedEnclosure enclosure = null)
        {
            if (to == null || to.objectData == null) return null;
            return CaptureTerrainObjectData(to.objectData, to.transform.position, cabinCenterWorld, facing, enclosure);
        }

        internal static RvSavedFurniture CaptureTerrainObjectData(
            TerrainObjectData tod,
            Vector2 worldPos,
            Vector2 cabinCenterWorld,
            RvFacing facing,
            RvParkedEnclosure enclosure = null)
        {
            if (tod == null || tod.objectAttrId < 0) return null;
            TerrainObjectAttr attr = null;
            try { attr = GameController.instance?.GetTerrainObjectAttrById(tod.objectAttrId); } catch { }
            int dirCount = GetDirectionCount(attr, tod);

            Vector2 deltaWorld = worldPos - cabinCenterWorld;
            Vector2 canonical = WorldDeltaToCanonicalEast(deltaWorld, facing);
            var sf = new RvSavedFurniture
            {
                ObjectAttrId = tod.objectAttrId,
                RelX = canonical.x,
                RelY = canonical.y,
                UsesCabinCenterCoord = true,
                SourceGuid = tod.terrainObejctGUID ?? "",
                Direction = WorldDirToCanonicalEast(tod.direction, facing, dirCount),
                StandVz = tod.standVz,
                Hp = tod.hp,
                SpriteIndex = tod.spriteIndex,
                CustomName = tod.customName,
                FireBurningProcess = tod.fireBurningProcess,
            };

            if (enclosure != null)
            {
                Vector2 srcHalf = GetRotatedColliderHalfExtents(attr, tod.direction);
                enclosure.WorldPosToNormalizedCabin(worldPos, srcHalf, out int zone, out float u, out float v);
                sf.UsesNormalizedZoneCoord = true;
                sf.CabinZone = zone;
                sf.NormU = u;
                sf.NormV = v;
            }

            if (tod.properties != null && tod.properties.Length > 0)
            {
                sf.Properties = new string[tod.properties.Length];
                for (int i = 0; i < tod.properties.Length; i++)
                    sf.Properties[i] = tod.properties[i];
            }

            var visited = new HashSet<IntPtr>();
            sf.Inv1 = CaptureInventory(tod.inventoryData, 0, visited);
            sf.Inv2 = CaptureInventory(tod.inventoryData2, 0, visited);
            sf.Inv3 = CaptureInventory(tod.inventoryData3, 0, visited);
            return sf;
        }

        private static RvSavedInventory CaptureInventory(InventoryData inv, int depth, HashSet<IntPtr> visited)
        {
            if (inv == null || depth > 2) return null;
            if (!visited.Add(inv.Pointer)) return null;

            var sInv = new RvSavedInventory
            {
                SizeX = inv.inventorySizeX,
                SizeY = inv.inventorySizeY,
                TitleName = inv.inventoryTitleName,
            };
            if (inv.itemList != null)
            {
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0) continue; // Wood ID 0 is valid!
                    var si = new RvSavedItem
                    {
                        ItemId = it.itemId,
                        Number = it.itemNumberFloat,
                        Durability = it.durability,
                        CoordX = it.inventoryCoordinate.x,
                        CoordY = it.inventoryCoordinate.y,
                        Rotated = it.rotateFlag,
                        PaintId = it.paintTextureDataID,
                        Password = it.combinationPassword,
                    };
                    if (it.properties != null && it.properties.Length > 0)
                    {
                        si.Properties = new float[it.properties.Length];
                        for (int p = 0; p < it.properties.Length; p++)
                            si.Properties[p] = it.properties[p];
                    }
                    if (it.itemPropertyPairs != null && it.itemPropertyPairs.Count > 0)
                    {
                        si.PropertyPairs = new List<RvSavedPropPair>(it.itemPropertyPairs.Count);
                        for (int p = 0; p < it.itemPropertyPairs.Count; p++)
                        {
                            var pair = it.itemPropertyPairs[p];
                            if (pair != null)
                                si.PropertyPairs.Add(new RvSavedPropPair { Key = pair.key, Value = pair.value });
                        }
                    }
                    if (it.inventoryData != null && depth < 2)
                    {
                        si.SubInventory = CaptureInventory(it.inventoryData, depth + 1, visited);
                    }
                    sInv.Items.Add(si);
                }
            }
            return sInv;
        }

        internal static TerrainObject RestoreTerrainObject(
            RvSavedFurniture sf,
            Vector2 rvCenter,
            Vector2 cabinCenterWorld,
            RvFacing facing,
            sbyte zLayer,
            RvParkedEnclosure clampEnclosure)
        {
            return RestoreTerrainObject(sf, rvCenter, cabinCenterWorld, facing, zLayer, clampEnclosure, null, out _);
        }

        internal static TerrainObject RestoreTerrainObject(
            RvSavedFurniture sf,
            Vector2 rvCenter,
            Vector2 cabinCenterWorld,
            RvFacing facing,
            sbyte zLayer,
            RvParkedEnclosure clampEnclosure,
            List<Rect> placedRects,
            out string assignedGuid)
        {
            assignedGuid = "";
            if (sf == null || sf.ObjectAttrId < 0) return null;
            var gc = GameController.instance;
            var mc = MapController.instance;
            if (gc == null || mc == null) return null;

            var attr = gc.GetTerrainObjectAttrById(sf.ObjectAttrId);
            if (attr == null) return null;

            int dirCount = GetDirectionCount(attr, null);
            int outDir = (sf.UsesNormalizedZoneCoord || sf.UsesCabinCenterCoord)
                ? CanonicalEastToWorldDir(sf.Direction, facing, dirCount)
                : ((dirCount <= 1) ? 0 : ((sf.Direction % 4) + 4) % 4);
            Vector2 halfExt = GetRotatedColliderHalfExtents(attr, outDir);

            Vector2 worldPos;
            if (sf.UsesNormalizedZoneCoord && clampEnclosure != null)
            {
                worldPos = clampEnclosure.NormalizedCabinToWorldPos(sf.CabinZone, sf.NormU, sf.NormV, halfExt, placedRects);
            }
            else
            {
                worldPos = sf.UsesCabinCenterCoord
                    ? cabinCenterWorld + CanonicalEastToWorldDelta(new Vector2(sf.RelX, sf.RelY), facing)
                    : rvCenter + new Vector2(sf.RelX, sf.RelY);
                if (clampEnclosure != null)
                {
                    worldPos = clampEnclosure.ClampWorldPosToBuildableFloor(worldPos, halfExt, placedRects);
                }
            }

            Vector2Int chunkCoord = mc.GetChunkCoordinateByPosition(worldPos);
            BasicChunk chunk = mc.GetChunkByCoordinate(chunkCoord);
            ChunkData chunkData = chunk != null ? chunk.chunkData : null;
            if (chunkData == null && mc.chunkDataCache != null)
                mc.chunkDataCache.TryGetValue(chunkCoord, out chunkData);
            if (chunkData == null && ChunkDataManager.instance != null)
                try { chunkData = ChunkDataManager.instance.LoadChunkDataFromCache(chunkCoord); } catch { }
            if (chunkData == null) return null;

            string targetGuid = (!string.IsNullOrEmpty(sf.SourceGuid)) ? sf.SourceGuid : "";
            if (!string.IsNullOrEmpty(targetGuid) && chunkData.terrainObjectList != null)
            {
                for (int i = 0; i < chunkData.terrainObjectList.Count; i++)
                {
                    var ex = chunkData.terrainObjectList[i];
                    if (ex != null && string.Equals(ex.terrainObejctGUID, targetGuid, StringComparison.Ordinal))
                    {
                        targetGuid = "";
                        break;
                    }
                }
            }
            if (string.IsNullOrEmpty(targetGuid))
                targetGuid = Guid.NewGuid().ToString("N");
            assignedGuid = targetGuid;

            var tod = new TerrainObjectData(sf.ObjectAttrId);
            tod.terrainObejctGUID = targetGuid; // Official typo preserved
            tod.isPlayerBuilt = true;
            tod.craftFinishFlag = true;
            tod.initFlag = true;
            tod.direction = outDir;
            tod.standVz = sf.StandVz;
            tod.hp = Mathf.Max(1f, sf.Hp);
            tod.spriteIndex = sf.SpriteIndex;
            tod.customName = sf.CustomName;
            tod.fireBurningProcess = sf.FireBurningProcess;
            tod.zLayer = zLayer;

            Vector2 localPos = MapController.WorldToChunkLocal(worldPos, chunkCoord);
            tod.localPosition = localPos;
            tod.localCoordinate = new Vector2Int(Mathf.FloorToInt(localPos.x), Mathf.FloorToInt(localPos.y));

            if (sf.Properties != null && sf.Properties.Length > 0)
            {
                var arr = new Il2CppStringArray(sf.Properties.Length);
                for (int i = 0; i < sf.Properties.Length; i++)
                    arr[i] = sf.Properties[i];
                tod.properties = arr;
            }

            if (sf.Inv1 != null)
            {
                if (tod.inventoryData == null) tod.inventoryData = new InventoryData();
                PopulateInventory(tod.inventoryData, sf.Inv1, 0);
            }
            if (sf.Inv2 != null)
            {
                if (tod.inventoryData2 == null) tod.inventoryData2 = new InventoryData();
                PopulateInventory(tod.inventoryData2, sf.Inv2, 0);
            }
            if (sf.Inv3 != null)
            {
                if (tod.inventoryData3 == null) tod.inventoryData3 = new InventoryData();
                PopulateInventory(tod.inventoryData3, sf.Inv3, 0);
            }

            chunkData.AddTerrainObjectData(tod);
            chunkData.pendingSaveFlag = true;

            TerrainObject liveTo = null;
            try
            {
                liveTo = chunkData.InitTerrainObject(tod);
                if (liveTo != null)
                {
                    if (liveTo.objectData != null) liveTo.objectData.direction = outDir;
                    try { liveTo.ApplyDirectionVisual(); } catch { }
                    try { liveTo.RefreshShadowForDirection(); } catch { }
                }
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("恢复车内家具 InitTerrainObject 异常: " + ex.Message);
            }

            if (placedRects != null)
            {
                placedRects.Add(new Rect(
                    worldPos.x - halfExt.x,
                    worldPos.y - halfExt.y,
                    halfExt.x * 2f,
                    halfExt.y * 2f));
            }
            return liveTo;
        }

        private static void PopulateInventory(InventoryData target, RvSavedInventory src, int depth)
        {
            if (target == null || src == null || depth > 2) return;
            if (src.SizeX > 0 && src.SizeY > 0)
            {
                target.inventorySizeX = src.SizeX;
                target.inventorySizeY = src.SizeY;
            }
            if (!string.IsNullOrEmpty(src.TitleName))
                target.inventoryTitleName = src.TitleName;

            var im = ItemManager.instance;
            if (im == null || src.Items == null) return;

            for (int i = 0; i < src.Items.Count; i++)
            {
                var si = src.Items[i];
                if (si == null || si.ItemId < 0) continue; // Wood ID 0 is valid!
                var attr = im.FindItemAttrById(si.ItemId);
                if (attr == null) continue;

                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = si.ItemId;
                item.itemNumberFloat = si.Number > 0f ? si.Number : 1f;
                item.durability = si.Durability;
                item.rotateFlag = si.Rotated;
                item.inventoryCoordinate = new Vector2Int(si.CoordX, si.CoordY);
                if (!string.IsNullOrEmpty(si.PaintId)) item.paintTextureDataID = si.PaintId;
                if (!string.IsNullOrEmpty(si.Password)) item.combinationPassword = si.Password;

                if (si.Properties != null && si.Properties.Length > 0)
                {
                    var arr = new Il2CppStructArray<float>(si.Properties.Length);
                    for (int p = 0; p < si.Properties.Length; p++) arr[p] = si.Properties[p];
                    item.properties = arr;
                }
                if (si.PropertyPairs != null && si.PropertyPairs.Count > 0)
                {
                    if (item.itemPropertyPairs == null)
                        item.itemPropertyPairs = new Il2CppSystem.Collections.Generic.List<KeyValueDataPair>();
                    else
                        item.itemPropertyPairs.Clear();
                    for (int p = 0; p < si.PropertyPairs.Count; p++)
                    {
                        var pair = new KeyValueDataPair();
                        pair.key = si.PropertyPairs[p].Key;
                        pair.value = si.PropertyPairs[p].Value;
                        item.itemPropertyPairs.Add(pair);
                    }
                }
                if (si.SubInventory != null && depth < 2)
                {
                    if (item.inventoryData == null) item.inventoryData = new InventoryData();
                    PopulateInventory(item.inventoryData, si.SubInventory, depth + 1);
                }

                try { target.AddItem(item, false); } catch { }
            }
            target.SetOccupyDataDirty();
        }

        internal static void ClearInventoryDataSafely(InventoryData target)
        {
            if (target == null) return;
            try
            {
                if (target.itemList != null)
                {
                    target.itemList.Clear();
                }
                target.SetOccupyDataDirty();
                target.RefreshOccupyData();
                target.RefreshTotalItemWeight();
            }
            catch { }
        }

        internal static void ExportInventoryToRuntime(InventoryData target, RvSavedInventory src, bool clearFirst = false)
        {
            if (target == null) return;
            if (clearFirst)
            {
                ClearInventoryDataSafely(target);
            }
            if (src != null)
            {
                PopulateInventory(target, src, 0);
            }
            try
            {
                target.SetOccupyDataDirty();
                target.RefreshOccupyData();
                target.RefreshTotalItemWeight();
            }
            catch { }
        }

        internal static RvSavedInventory SnapshotRuntimeInventory(InventoryData inv)
        {
            if (inv == null) return null;
            return CaptureInventory(inv, 0, new HashSet<IntPtr>());
        }

        internal static bool MigrateLegacyV1RecordIfNeeded(RvPersistentRecord rec, BasicVehicle bv)
        {
            if (rec == null || rec.LegacyV1Migrated) return false;
            rec.LegacyV1Migrated = true;

            bool isHeavy = rec.Kind == RvKind.HeavyExpandable;
            var meta = Rv3DMeshBuilder.BuildCabinMetaForKind(rec.Kind);
            int migratedFurnCount = 0;
            int salvagedItemCount = 0;

            if (rec.IsParked && bv != null)
            {
                if (isHeavy) rec.SlideOutExpanded = true;
                rec.IsParked = false;
            }

            // 清理地面旧驻车遗留建筑 GUID 列表
            if (rec.ParkedFurnitureGuids != null && rec.ParkedFurnitureGuids.Count > 0)
            {
                TryRemoveLegacyWorldFurnitureGuids(rec.ParkedFurnitureGuids, rec);
                rec.ParkedFurnitureGuids.Clear();
            }

            if (rec.SavedFurniture != null && rec.SavedFurniture.Count > 0)
            {
                for (int i = 0; i < rec.SavedFurniture.Count; i++)
                {
                    var sf = rec.SavedFurniture[i];
                    if (sf == null || sf.ObjectAttrId < 0) continue;

                    bool isRvCustom = RvFurnitureSystem.IsCustomFurnitureAttrId(sf.ObjectAttrId) ||
                                      sf.ObjectAttrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID;
                    if (isRvCustom)
                    {
                        int zone = 0;
                        float bpX = 0f;
                        float bpY = 0f;
                        if (isHeavy && sf.CabinZone == 1 && meta.SlideOutLeftBounds != null)
                        {
                            zone = 1;
                            bpX = Mathf.Lerp(meta.SlideOutLeftBounds.XMin + 0.25f, meta.SlideOutLeftBounds.XMax - 0.25f, (sf.NormV + 1f) * 0.5f);
                            bpY = Mathf.Lerp(meta.SlideOutLeftBounds.YMax - 0.25f, meta.SlideOutLeftBounds.YMin + 0.25f, (sf.NormU + 1f) * 0.5f);
                        }
                        else if (isHeavy && sf.CabinZone == 2 && meta.SlideOutRightBounds != null)
                        {
                            zone = 2;
                            bpX = Mathf.Lerp(meta.SlideOutRightBounds.XMax - 0.25f, meta.SlideOutRightBounds.XMin + 0.25f, (sf.NormV + 1f) * 0.5f);
                            bpY = Mathf.Lerp(meta.SlideOutRightBounds.YMax - 0.25f, meta.SlideOutRightBounds.YMin + 0.25f, (sf.NormU + 1f) * 0.5f);
                        }
                        else if (sf.CabinZone == 3 && (sf.ObjectAttrId == RvCatalogAndAssets.FURN_ROOF_SANDBAG_ID || sf.ObjectAttrId == RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID))
                        {
                            zone = 3;
                            bpX = Mathf.Clamp(sf.NormV * (meta.RoofDeckBounds.Width * 0.35f), meta.RoofDeckBounds.XMin + 0.35f, meta.RoofDeckBounds.XMax - 0.35f);
                            bpY = Mathf.Clamp(-sf.NormU * (meta.RoofDeckBounds.Length * 0.35f), meta.RoofDeckBounds.YMin + 0.35f, meta.RoofDeckBounds.YMax - 0.35f);
                        }
                        else
                        {
                            zone = 0;
                            bpX = Mathf.Clamp(-sf.NormV * (meta.MainBounds.Width * 0.38f), meta.MainBounds.XMin + 0.38f, meta.MainBounds.XMax - 0.38f);
                            bpY = Mathf.Clamp(-sf.NormU * (meta.MainBounds.Length * 0.38f), meta.MainBounds.YMin + 0.38f, meta.MainBounds.YMax - 0.38f);
                        }

                        bool swOn = true;
                        float water = 30f;
                        int lYaw = 0;
                        if (sf.Properties != null && sf.Properties.Length > 0)
                        {
                            if (sf.Properties[0] == "0") swOn = false;
                            if (float.TryParse(sf.Properties[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsedF))
                            {
                                if (sf.ObjectAttrId == RvCatalogAndAssets.FURN_WATER_PURIFIER_ID)
                                    water = Mathf.Clamp(parsedF, 0f, 120f);
                            }
                            if (sf.Properties.Length > 1 && int.TryParse(sf.Properties[1], out int ly))
                                lYaw = ((ly % 4) + 4) % 4;
                        }

                        rec.Cabin3DFurniture.Add(new RvCabin3DFurnitureItem
                        {
                            Uid = Guid.NewGuid().ToString("N"),
                            AttrId = sf.ObjectAttrId,
                            Zone = zone,
                            BpX = bpX,
                            BpY = bpY,
                            YawStep = ((sf.Direction % 4) + 4) % 4,
                            CustomName = sf.CustomName ?? "",
                            SwitchOn = swOn,
                            SearchlightYawStep = lYaw,
                            WaterLiters = water,
                            Inv = sf.Inv1,
                        });
                        migratedFurnCount++;
                    }
                    else
                    {
                        // 旧版原版/其他模组家具：把箱柜内所有物品无损转存到新建 3D 吊柜或车尾箱，绝不丢失！
                        RvSavedInventory[] oldInvs = { sf.Inv1, sf.Inv2, sf.Inv3 };
                        for (int k = 0; k < oldInvs.Length; k++)
                        {
                            var oInv = oldInvs[k];
                            if (oInv == null || oInv.Items == null || oInv.Items.Count == 0) continue;
                            salvagedItemCount += oInv.Items.Count;
                            bool placedInTrunk = bv != null && bv.vehicleData != null && bv.vehicleData.inventoryData != null && TryDumpSavedInvIntoRuntime(bv.vehicleData.inventoryData, oInv);
                            if (!placedInTrunk)
                            {
                                oInv.SizeX = Mathf.Max(oInv.SizeX, 10);
                                oInv.SizeY = Mathf.Max(oInv.SizeY, 12);
                                rec.Cabin3DFurniture.Add(new RvCabin3DFurnitureItem
                                {
                                    Uid = Guid.NewGuid().ToString("N"),
                                    AttrId = RvCatalogAndAssets.FURN_WALL_LOCKER_ID,
                                    Zone = 0,
                                    BpX = Mathf.Clamp(-0.35f + (rec.Cabin3DFurniture.Count % 3) * 0.35f, meta.MainBounds.XMin + 0.4f, meta.MainBounds.XMax - 0.4f),
                                    BpY = Mathf.Clamp(-0.2f + (rec.Cabin3DFurniture.Count / 3) * 0.45f, meta.MainBounds.YMin + 0.4f, meta.MainBounds.YMax - 0.4f),
                                    YawStep = 0,
                                    CustomName = string.IsNullOrEmpty(oInv.TitleName) ? (sf.CustomName ?? "旧档迁入储物箱") : oInv.TitleName,
                                    Inv = oInv,
                                });
                            }
                        }
                    }
                }
                rec.SavedFurniture.Clear();
            }

            SaveCurrentWorld();
            if (migratedFurnCount > 0 || salvagedItemCount > 0)
            {
                ZedRVPlugin.LogInfo($"[v2.0 迁移] 房车 {rec.RvUid} 已无损迁入 {migratedFurnCount} 件 3D 家具, 抢救转存 {salvagedItemCount} 组旧家具物品");
            }
            return migratedFurnCount > 0 || salvagedItemCount > 0;
        }

        private static bool TryDumpSavedInvIntoRuntime(InventoryData targetInv, RvSavedInventory src)
        {
            if (targetInv == null || src == null || src.Items == null) return false;
            var tempInv = new InventoryData { inventorySizeX = Mathf.Max(src.SizeX, 10), inventorySizeY = Mathf.Max(src.SizeY, 12) };
            PopulateInventory(tempInv, src, 0);
            if (tempInv.itemList == null) return true;
            for (int i = tempInv.itemList.Count - 1; i >= 0; i--)
            {
                var it = tempInv.itemList[i];
                if (it == null || it.itemId < 0) continue;
                bool ok = false;
                try { ok = targetInv.TryAddItem(it, false, true); } catch { ok = false; }
                if (!ok)
                {
                    try { ok = targetInv.AddItem(it, false) > 0; } catch { ok = false; }
                }
                if (!ok) return false;
            }
            targetInv.SetOccupyDataDirty();
            return true;
        }

        private static void TryRemoveLegacyWorldFurnitureGuids(List<string> guids, RvPersistentRecord rec)
        {
            if (guids == null || guids.Count == 0) return;
            try
            {
                var guidSet = new HashSet<string>(guids, StringComparer.Ordinal);
                var mc = MapController.instance;
                if (mc != null)
                {
                    Vector2 center = new Vector2(rec.ParkedX, rec.ParkedY);
                    Vector2Int cc = mc.GetChunkCoordinateByPosition(center);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            var coord = new Vector2Int(cc.x + dx, cc.y + dy);
                            ChunkData cd = mc.GetChunkByCoordinate(coord)?.chunkData;
                            if (cd == null && mc.chunkDataCache != null)
                                mc.chunkDataCache.TryGetValue(coord, out cd);
                            if (cd?.terrainObjectList == null) continue;
                            for (int i = cd.terrainObjectList.Count - 1; i >= 0; i--)
                            {
                                var tod = cd.terrainObjectList[i];
                                if (tod != null && !string.IsNullOrEmpty(tod.terrainObejctGUID) && guidSet.Contains(tod.terrainObejctGUID))
                                {
                                    cd.RemoveTerrainObjectData(tod);
                                    cd.pendingSaveFlag = true;
                                }
                            }
                        }
                    }
                }
                var allTos = UnityEngine.Object.FindObjectsOfType<TerrainObject>(true);
                if (allTos != null)
                {
                    for (int i = 0; i < allTos.Length; i++)
                    {
                        var to = allTos[i];
                        if (to?.objectData != null && !string.IsNullOrEmpty(to.objectData.terrainObejctGUID) && guidSet.Contains(to.objectData.terrainObejctGUID))
                            UnityEngine.Object.Destroy(to.gameObject);
                    }
                }
            }
            catch { }
        }

        internal static string GetCustom3DPaintDirectory()
        {
            string dir = Path.Combine(Application.persistentDataPath, "ZedRV", "paint");
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            }
            catch { }
            return dir;
        }

        internal static string MakeCustom3DPaintFileName(string uid)
        {
            string raw = string.IsNullOrEmpty(uid) ? Guid.NewGuid().ToString("N") : uid;
            var sb = new System.Text.StringBuilder(raw.Length + 8);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            return sb.ToString() + ".png";
        }

        internal static string MakeCustom3DTurretPaintFileName(string uid)
        {
            string raw = string.IsNullOrEmpty(uid) ? Guid.NewGuid().ToString("N") : uid;
            var sb = new System.Text.StringBuilder(raw.Length + 16);
            for (int i = 0; i < raw.Length; i++)
            {
                char c = raw[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            return sb.ToString() + "_turret.png";
        }

        internal static bool SaveCustom3DPaintPng(string fileName, Color32[] pixels, int w, int h)
        {
            if (string.IsNullOrEmpty(fileName) || pixels == null || w <= 0 || h <= 0 || pixels.Length != w * h)
                return false;

            Texture2D tex = null;
            try
            {
                string dir = GetCustom3DPaintDirectory();
                string path = Path.Combine(dir, fileName);
                string tmp = path + ".tmp";

                tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.SetPixels32((Il2CppStructArray<Color32>)pixels);
                tex.Apply(false, false);

                var ilBytes = ImageConversion.EncodeToPNG(tex);
                if (ilBytes == null || ilBytes.Length == 0) return false;
                var managed = new byte[ilBytes.Length];
                for (int i = 0; i < managed.Length; i++) managed[i] = ilBytes[i];

                File.WriteAllBytes(tmp, managed);
                File.Copy(tmp, path, true);
                File.Delete(tmp);
                return true;
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("保存房车 3D 定制喷漆 PNG 失败: " + ex.Message);
                return false;
            }
            finally
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        internal static bool LoadCustom3DPaintPng(string fileName, int expectedW, int expectedH, out Color32[] pixels)
        {
            pixels = null;
            if (string.IsNullOrEmpty(fileName) || expectedW <= 0 || expectedH <= 0) return false;

            Texture2D tex = null;
            try
            {
                string path = Path.Combine(GetCustom3DPaintDirectory(), fileName);
                if (!File.Exists(path)) return false;

                byte[] bytes = File.ReadAllBytes(path);
                if (bytes == null || bytes.Length < 16) return false;

                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, (Il2CppStructArray<byte>)bytes, false))
                    return false;

                int tw = tex.width;
                int th = tex.height;
                if (tw <= 0 || th <= 0) return false;

                var ilPx = tex.GetPixels32();
                if (ilPx == null || ilPx.Length != tw * th) return false;

                if (tw == expectedW && th == expectedH)
                {
                    pixels = new Color32[ilPx.Length];
                    for (int i = 0; i < pixels.Length; i++) pixels[i] = ilPx[i];
                    return true;
                }

                // 尺寸不一致时双线性安全重采样，防止存档失配报错
                pixels = new Color32[expectedW * expectedH];
                for (int y = 0; y < expectedH; y++)
                {
                    float v = (y + 0.5f) / expectedH * th - 0.5f;
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(v), 0, th - 1);
                    int y1 = Mathf.Clamp(y0 + 1, 0, th - 1);
                    float fy = Mathf.Clamp01(v - y0);
                    for (int x = 0; x < expectedW; x++)
                    {
                        float u = (x + 0.5f) / expectedW * tw - 0.5f;
                        int x0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, tw - 1);
                        int x1 = Mathf.Clamp(x0 + 1, 0, tw - 1);
                        float fx = Mathf.Clamp01(u - x0);

                        Color32 c00 = ilPx[y0 * tw + x0];
                        Color32 c10 = ilPx[y0 * tw + x1];
                        Color32 c01 = ilPx[y1 * tw + x0];
                        Color32 c11 = ilPx[y1 * tw + x1];
                        pixels[y * expectedW + x] = new Color32(
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.r, c10.r, fx), Mathf.Lerp(c01.r, c11.r, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.g, c10.g, fx), Mathf.Lerp(c01.g, c11.g, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.b, c10.b, fx), Mathf.Lerp(c01.b, c11.b, fx), fy)),
                            (byte)Mathf.RoundToInt(Mathf.Lerp(Mathf.Lerp(c00.a, c10.a, fx), Mathf.Lerp(c01.a, c11.a, fx), fy)));
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("读取房车 3D 定制喷漆 PNG 失败: " + ex.Message);
                pixels = null;
                return false;
            }
            finally
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
            }
        }

        internal static void DeleteCustom3DPaintPng(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return;
            try
            {
                string path = Path.Combine(GetCustom3DPaintDirectory(), fileName);
                if (File.Exists(path)) File.Delete(path);
            }
            catch { }
        }
    }
}
