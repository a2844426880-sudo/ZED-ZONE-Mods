using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using UnityEngine;

namespace ZedIndustry
{
    public sealed class IndustryItemStackRecord
    {
        public int ItemId { get; set; } = -1;
        public int Count { get; set; }
    }

    public sealed class MachineStateRecord
    {
        public string MachineKey { get; set; } = "";
        public int AttrId { get; set; }
        public float WorldX { get; set; }
        public float WorldY { get; set; }
        public int ZLayer { get; set; }
        public bool PowerSwitchOn { get; set; } = true;
        public string SelectedRecipeKey { get; set; } = "";
        public string ActiveRecipeKey { get; set; } = "";
        public float Progress { get; set; }
        public float WaterMl { get; set; }
        public float FuelSec { get; set; }
        public float FuelMaxSec { get; set; }
        public float CapBufferWh { get; set; }
        public float StoredEnergyWh { get; set; }
        public int BatteryMode { get; set; }
        public bool StorageEcoStandby { get; set; }
        public int InstalledCellItemId { get; set; } = -1;
        public float InstalledCellWh { get; set; }
        public int UpgradeSpeed { get; set; }
        public int UpgradeEnergy { get; set; }
        public int UpgradeMuffler { get; set; }
        public int CompostCharges { get; set; }
        public int AutoAmmoItemId { get; set; } = -1;
        public int AutoAmmoPressMode { get; set; } = 0; // 0=智能双轨(优先弹壳复装), 1=仅弹壳复装, 2=仅工业量产
        public int HydroponicSeedId { get; set; } = -1; // -2: latex_resin, -3: spore_resin, >=0 vanilla crop seed
        public List<IndustryItemStackRecord> Inputs { get; set; } = new List<IndustryItemStackRecord>();
        public List<IndustryItemStackRecord> Outputs { get; set; } = new List<IndustryItemStackRecord>();
        public List<string> PipeLinks { get; set; } = new List<string>();
    }

    public sealed class ChunkDepositRecord
    {
        public string ChunkKey { get; set; } = "";
        public string BiomeGroup { get; set; } = "";
        public string BiomeGroupZh { get; set; } = "";
        public int TotalReserves { get; set; }
        public int RemainingReserves { get; set; }
        public int PrimaryItemId { get; set; } = -1;
        public int SecondaryItemId { get; set; } = -1;
        public int TertiaryItemId { get; set; } = -1;
        public int PrimaryPct { get; set; }
        public int SecondaryPct { get; set; }
        public int TertiaryPct { get; set; }
        public string RecommendedToolZh { get; set; } = "";
        public bool Prospected { get; set; }
        public bool CoreSampled { get; set; }
    }

    public sealed class TappedTreeRecord
    {
        public string TreeKey { get; set; } = "";
        public float WorldX { get; set; }
        public float WorldY { get; set; }
        public int ZLayer { get; set; }
        public bool IsTapped { get; set; }
        public int AccumulatedResin { get; set; }
        public double LastUpdateGameDays { get; set; }
    }

    public sealed class ConduitCellRecord
    {
        public int Kind { get; set; }        // 0=Belt, 1=ItemPipe, 2=FluidPipe, 3=PowerCable
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int ZLayer { get; set; }
        public int Dir { get; set; }         // 0=E(+X), 1=N(+Y), 2=W(-X), 3=S(-Y) (for Belt)
        public int PortE { get; set; }       // 0=Auto, 1=Extract, 2=Insert, 3=Disabled
        public int PortN { get; set; }
        public int PortW { get; set; }
        public int PortS { get; set; }
        public int FilterItemId { get; set; } = -1; // -1=All items
    }

    public sealed class ConduitTransitItemRecord
    {
        public int Kind { get; set; }        // 0=Belt, 1=ItemPipe
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int ZLayer { get; set; }
        public int MoveDir { get; set; }     // 0=E, 1=N, 2=W, 3=S
        public float Progress { get; set; }  // 0..1 across cell
        public int ItemId { get; set; } = -1;
        public int Count { get; set; } = 1;
        public string CoreSampleInfo { get; set; } = "";
        public float EnergyWh { get; set; } = -1f;
        [JsonIgnore]
        public float NextRouteCheckAt { get; set; }
    }

    public sealed class PackedBatteryChargeRecord
    {
        public int AttrId { get; set; }
        public float StoredWh { get; set; }
    }

    public sealed class IndustryWorldStore
    {
        public bool LegacyWirelessPowerCompat { get; set; } = false;
        public bool BeltPushCharacters { get; set; } = true;
        public bool AutoSaveFuelWhenStorageFull { get; set; } = true;
        public List<PackedBatteryChargeRecord> PackedBatteryCharges { get; set; } = new List<PackedBatteryChargeRecord>();
        public Dictionary<string, MachineStateRecord> Machines { get; set; } = new Dictionary<string, MachineStateRecord>(StringComparer.Ordinal);
        public Dictionary<string, ChunkDepositRecord> Deposits { get; set; } = new Dictionary<string, ChunkDepositRecord>(StringComparer.Ordinal);
        public Dictionary<string, TappedTreeRecord> TappedTrees { get; set; } = new Dictionary<string, TappedTreeRecord>(StringComparer.Ordinal);
        public HashSet<string> PopulatedChunks { get; set; } = new HashSet<string>(StringComparer.Ordinal);
        public List<ConduitCellRecord> ConduitCells { get; set; } = new List<ConduitCellRecord>();
        public List<ConduitTransitItemRecord> TransitItems { get; set; } = new List<ConduitTransitItemRecord>();
    }

    internal static class IndustryPersistence
    {
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { WriteIndented = false };
        private static readonly object _diskWriteLock = new object();
        private static int _asyncSaveInFlight;
        private static int _saveEpoch;
        private static string _pendingAsyncSaveError;
        private static string _loadedWorldKey = "";
        private static IndustryWorldStore _store = new IndustryWorldStore();
        internal static bool Dirty { get; set; }

        internal static IndustryWorldStore CurrentStore
        {
            get
            {
                EnsureLoaded();
                return _store;
            }
        }

        internal static string GetCurrentWorldKey()
        {
            try
            {
                var gd = GameController.instance != null ? (GameController.instance.gameData ?? GameController.instance._gameData) : null;
                if (gd != null && !string.IsNullOrEmpty(gd.id)) return gd.id;
            }
            catch { }
            return "default_world";
        }

        private static string GetStorePath(string worldKey)
        {
            string dir = Path.Combine(Application.persistentDataPath, "ZedIndustry");
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder(worldKey.Length);
            for (int i = 0; i < worldKey.Length; i++)
            {
                char c = worldKey[i];
                sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }
            return Path.Combine(dir, sb + ".json");
        }

        internal static void EnsureLoaded()
        {
            if (IndustryNetSync.IsClientOnly)
            {
                if (!string.Equals(_loadedWorldKey, "__CLIENT_MP__", StringComparison.Ordinal))
                {
                    _loadedWorldKey = "__CLIENT_MP__";
                    _store = new IndustryWorldStore();
                    Dirty = false;
                }
                return;
            }

            string wk = GetCurrentWorldKey();
            if (string.Equals(_loadedWorldKey, wk, StringComparison.Ordinal)) return;
            _loadedWorldKey = wk;
            _store = new IndustryWorldStore();
            try
            {
                string path = GetStorePath(wk);
                if (File.Exists(path))
                {
                    var loaded = JsonSerializer.Deserialize<IndustryWorldStore>(File.ReadAllText(path));
                    if (loaded != null)
                    {
                        _store = loaded;
                        _store.Machines ??= new Dictionary<string, MachineStateRecord>(StringComparer.Ordinal);
                        _store.Deposits ??= new Dictionary<string, ChunkDepositRecord>(StringComparer.Ordinal);
                        _store.TappedTrees ??= new Dictionary<string, TappedTreeRecord>(StringComparer.Ordinal);
                        _store.PopulatedChunks ??= new HashSet<string>(StringComparer.Ordinal);
                        _store.ConduitCells ??= new List<ConduitCellRecord>();
                        _store.TransitItems ??= new List<ConduitTransitItemRecord>();
                        _store.PackedBatteryCharges ??= new List<PackedBatteryChargeRecord>();

                        if (_store.Deposits.Count > 0)
                        {
                            var dropKeys = new List<string>(64);
                            foreach (var kv in _store.Deposits)
                            {
                                if (!IndustryWorldGen.IsDepositWorthPersisting(kv.Value))
                                    dropKeys.Add(kv.Key);
                            }
                            if (dropKeys.Count > 0)
                            {
                                for (int i = 0; i < dropKeys.Count; i++)
                                    _store.Deposits.Remove(dropKeys[i]);
                                Dirty = true;
                                ZedIndustryPlugin.LogInfo($"Pruned {dropKeys.Count} unprospected default chunk deposits from persistence.");
                            }
                        }

                        if (_store.TransitItems.Count > 1)
                            IndustryConduitSystem.MarkLoadedStoreNeedsCoalesce();
                    }
                }
            }
            catch (Exception ex)
            {
                ZedIndustryPlugin.LogWarn("Failed loading ZedIndustry persistence (clean init): " + ex.Message);
            }
        }

        internal static void ResetSession()
        {
            Interlocked.Increment(ref _saveEpoch);
            _pendingAsyncSaveError = null;
            _loadedWorldKey = "";
            _store = new IndustryWorldStore();
            Dirty = false;
        }

        internal static void ResetClientMemoryStoreForSync()
        {
            Interlocked.Increment(ref _saveEpoch);
            _pendingAsyncSaveError = null;
            _loadedWorldKey = "__CLIENT_MP__";
            _store = new IndustryWorldStore();
            Dirty = false;
        }

        private static IndustryWorldStore CloneStoreSnapshot(IndustryWorldStore src)
        {
            var dst = new IndustryWorldStore
            {
                LegacyWirelessPowerCompat = src.LegacyWirelessPowerCompat,
                BeltPushCharacters = src.BeltPushCharacters,
                AutoSaveFuelWhenStorageFull = src.AutoSaveFuelWhenStorageFull,
                PopulatedChunks = src.PopulatedChunks != null
                    ? new HashSet<string>(src.PopulatedChunks, StringComparer.Ordinal)
                    : new HashSet<string>(StringComparer.Ordinal),
            };

            if (src.PackedBatteryCharges != null && src.PackedBatteryCharges.Count > 0)
            {
                dst.PackedBatteryCharges = new List<PackedBatteryChargeRecord>(src.PackedBatteryCharges.Count);
                for (int i = 0; i < src.PackedBatteryCharges.Count; i++)
                {
                    var p = src.PackedBatteryCharges[i];
                    if (p == null) continue;
                    dst.PackedBatteryCharges.Add(new PackedBatteryChargeRecord
                    {
                        AttrId = p.AttrId,
                        StoredWh = p.StoredWh,
                    });
                }
            }

            if (src.Machines != null && src.Machines.Count > 0)
            {
                dst.Machines = new Dictionary<string, MachineStateRecord>(src.Machines.Count, StringComparer.Ordinal);
                foreach (var kv in src.Machines)
                {
                    var m = kv.Value;
                    if (m == null) continue;
                    var copyM = new MachineStateRecord
                    {
                        MachineKey = m.MachineKey,
                        AttrId = m.AttrId,
                        WorldX = m.WorldX,
                        WorldY = m.WorldY,
                        ZLayer = m.ZLayer,
                        PowerSwitchOn = m.PowerSwitchOn,
                        SelectedRecipeKey = m.SelectedRecipeKey,
                        ActiveRecipeKey = m.ActiveRecipeKey,
                        Progress = m.Progress,
                        WaterMl = m.WaterMl,
                        FuelSec = m.FuelSec,
                        FuelMaxSec = m.FuelMaxSec,
                        CapBufferWh = m.CapBufferWh,
                        StoredEnergyWh = m.StoredEnergyWh,
                        BatteryMode = m.BatteryMode,
                        StorageEcoStandby = m.StorageEcoStandby,
                        InstalledCellItemId = m.InstalledCellItemId,
                        InstalledCellWh = m.InstalledCellWh,
                        UpgradeSpeed = m.UpgradeSpeed,
                        UpgradeEnergy = m.UpgradeEnergy,
                        UpgradeMuffler = m.UpgradeMuffler,
                        CompostCharges = m.CompostCharges,
                        AutoAmmoItemId = m.AutoAmmoItemId,
                        AutoAmmoPressMode = m.AutoAmmoPressMode,
                        HydroponicSeedId = m.HydroponicSeedId,
                        PipeLinks = m.PipeLinks != null ? new List<string>(m.PipeLinks) : new List<string>(),
                    };
                    if (m.Inputs != null && m.Inputs.Count > 0)
                    {
                        copyM.Inputs = new List<IndustryItemStackRecord>(m.Inputs.Count);
                        for (int i = 0; i < m.Inputs.Count; i++)
                        {
                            var st = m.Inputs[i];
                            if (st != null) copyM.Inputs.Add(new IndustryItemStackRecord { ItemId = st.ItemId, Count = st.Count });
                        }
                    }
                    if (m.Outputs != null && m.Outputs.Count > 0)
                    {
                        copyM.Outputs = new List<IndustryItemStackRecord>(m.Outputs.Count);
                        for (int i = 0; i < m.Outputs.Count; i++)
                        {
                            var st = m.Outputs[i];
                            if (st != null) copyM.Outputs.Add(new IndustryItemStackRecord { ItemId = st.ItemId, Count = st.Count });
                        }
                    }
                    dst.Machines[kv.Key] = copyM;
                }
            }

            if (src.Deposits != null && src.Deposits.Count > 0)
            {
                foreach (var kv in src.Deposits)
                {
                    var d = kv.Value;
                    if (!IndustryWorldGen.IsDepositWorthPersisting(d)) continue;
                    dst.Deposits[kv.Key] = new ChunkDepositRecord
                    {
                        ChunkKey = d.ChunkKey,
                        BiomeGroup = d.BiomeGroup,
                        BiomeGroupZh = d.BiomeGroupZh,
                        TotalReserves = d.TotalReserves,
                        RemainingReserves = d.RemainingReserves,
                        PrimaryItemId = d.PrimaryItemId,
                        SecondaryItemId = d.SecondaryItemId,
                        TertiaryItemId = d.TertiaryItemId,
                        PrimaryPct = d.PrimaryPct,
                        SecondaryPct = d.SecondaryPct,
                        TertiaryPct = d.TertiaryPct,
                        RecommendedToolZh = d.RecommendedToolZh,
                        Prospected = d.Prospected,
                        CoreSampled = d.CoreSampled,
                    };
                }
            }

            if (src.TappedTrees != null && src.TappedTrees.Count > 0)
            {
                dst.TappedTrees = new Dictionary<string, TappedTreeRecord>(src.TappedTrees.Count, StringComparer.Ordinal);
                foreach (var kv in src.TappedTrees)
                {
                    var t = kv.Value;
                    if (t == null) continue;
                    dst.TappedTrees[kv.Key] = new TappedTreeRecord
                    {
                        TreeKey = t.TreeKey,
                        WorldX = t.WorldX,
                        WorldY = t.WorldY,
                        ZLayer = t.ZLayer,
                        IsTapped = t.IsTapped,
                        AccumulatedResin = t.AccumulatedResin,
                        LastUpdateGameDays = t.LastUpdateGameDays,
                    };
                }
            }

            if (src.ConduitCells != null && src.ConduitCells.Count > 0)
            {
                dst.ConduitCells = new List<ConduitCellRecord>(src.ConduitCells.Count);
                for (int i = 0; i < src.ConduitCells.Count; i++)
                {
                    var c = src.ConduitCells[i];
                    if (c == null) continue;
                    dst.ConduitCells.Add(new ConduitCellRecord
                    {
                        Kind = c.Kind,
                        GridX = c.GridX,
                        GridY = c.GridY,
                        ZLayer = c.ZLayer,
                        Dir = c.Dir,
                        PortE = c.PortE,
                        PortN = c.PortN,
                        PortW = c.PortW,
                        PortS = c.PortS,
                        FilterItemId = c.FilterItemId,
                    });
                }
            }

            if (src.TransitItems != null && src.TransitItems.Count > 0)
            {
                dst.TransitItems = new List<ConduitTransitItemRecord>(src.TransitItems.Count);
                for (int i = 0; i < src.TransitItems.Count; i++)
                {
                    var ti = src.TransitItems[i];
                    if (ti == null) continue;
                    dst.TransitItems.Add(new ConduitTransitItemRecord
                    {
                        Kind = ti.Kind,
                        GridX = ti.GridX,
                        GridY = ti.GridY,
                        ZLayer = ti.ZLayer,
                        MoveDir = ti.MoveDir,
                        Progress = ti.Progress,
                        ItemId = ti.ItemId,
                        Count = ti.Count,
                        CoreSampleInfo = ti.CoreSampleInfo,
                        EnergyWh = ti.EnergyWh,
                    });
                }
            }

            return dst;
        }

        private static void WriteSnapshotToDisk(string path, IndustryWorldStore snapshot, int epoch, bool isAsync)
        {
            try
            {
                lock (_diskWriteLock)
                {
                    if (isAsync && epoch != Volatile.Read(ref _saveEpoch)) return;
                    string tmp = path + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(snapshot, JsonOpts));
                    File.Copy(tmp, path, true);
                    File.Delete(tmp);
                }
            }
            catch (Exception ex)
            {
                if (!isAsync || epoch == Volatile.Read(ref _saveEpoch))
                    Dirty = true;
                _pendingAsyncSaveError = (isAsync ? "SaveIfDirtyAsync" : "SaveCurrentWorld") + " failed: " + ex.Message;
            }
            finally
            {
                if (isAsync) Interlocked.Exchange(ref _asyncSaveInFlight, 0);
            }
        }

        private static void FlushPendingSaveErrorOnMainThread()
        {
            string err = Interlocked.Exchange(ref _pendingAsyncSaveError, null);
            if (!string.IsNullOrEmpty(err))
                ZedIndustryPlugin.LogError(err);
        }

        internal static void SaveCurrentWorld()
        {
            FlushPendingSaveErrorOnMainThread();
            if (IndustryNetSync.IsClientOnly) return;
            try
            {
                string wk = GetCurrentWorldKey();
                if (string.IsNullOrEmpty(wk) || string.Equals(wk, "default_world", StringComparison.Ordinal))
                    return;
                if (!string.Equals(_loadedWorldKey, wk, StringComparison.Ordinal))
                    return;
                string path = GetStorePath(wk);
                var snap = CloneStoreSnapshot(_store);
                Dirty = false;
                WriteSnapshotToDisk(path, snap, Volatile.Read(ref _saveEpoch), isAsync: false);
                FlushPendingSaveErrorOnMainThread();
            }
            catch (Exception ex)
            {
                Dirty = true;
                ZedIndustryPlugin.LogError("SaveCurrentWorld failed: " + ex.Message);
            }
        }

        internal static void SaveIfDirtyAsync()
        {
            FlushPendingSaveErrorOnMainThread();
            if (IndustryNetSync.IsClientOnly || !Dirty) return;
            try
            {
                string wk = GetCurrentWorldKey();
                if (string.IsNullOrEmpty(wk) || string.Equals(wk, "default_world", StringComparison.Ordinal))
                    return;
                if (!string.Equals(_loadedWorldKey, wk, StringComparison.Ordinal))
                    return;
                if (Interlocked.CompareExchange(ref _asyncSaveInFlight, 1, 0) != 0)
                    return;

                string path = GetStorePath(wk);
                var snap = CloneStoreSnapshot(_store);
                int epoch = Volatile.Read(ref _saveEpoch);
                Dirty = false;
                if (!ThreadPool.QueueUserWorkItem(_ => WriteSnapshotToDisk(path, snap, epoch, isAsync: true)))
                {
                    Interlocked.Exchange(ref _asyncSaveInFlight, 0);
                    Dirty = true;
                }
            }
            catch (Exception ex)
            {
                Interlocked.Exchange(ref _asyncSaveInFlight, 0);
                Dirty = true;
                ZedIndustryPlugin.LogError("SaveIfDirtyAsync dispatch failed: " + ex.Message);
            }
        }

        internal static void SaveIfDirty()
        {
            FlushPendingSaveErrorOnMainThread();
            if (IndustryNetSync.IsClientOnly) return;
            if (!Dirty) return;
            SaveCurrentWorld();
        }

        internal static string GetObjectStableKey(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null) return "";
            var d = obj.objectData;
            if (string.IsNullOrEmpty(d.terrainObejctGUID))
            {
                Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
                d.terrainObejctGUID = $"zind_{d.objectAttrId}_{Mathf.RoundToInt(p.x * 10f)}_{Mathf.RoundToInt(p.y * 10f)}_{d.zLayer}";
                IndustryMachineRuntime.MarkMachineChunkDirty(obj);
            }
            return d.terrainObejctGUID;
        }

        internal static MachineStateRecord GetOrCreateMachineState(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null) return null;
            string key = GetObjectStableKey(obj);
            if (string.IsNullOrEmpty(key)) return null;

            var store = CurrentStore;
            bool isClient = IndustryNetSync.IsClientOnly;
            if (!store.Machines.TryGetValue(key, out var rec) || rec == null)
            {
                // Coordinate fallback claim for legacy saves or client GUID alignment
                if (obj.transform != null && store.Machines.Count > 0)
                {
                    Vector2 curPos = obj.transform.position;
                    int attrId = obj.objectData.objectAttrId;
                    int zLayer = obj.objectData.zLayer;
                    string legacyKey = null;
                    MachineStateRecord legacyRec = null;
                    foreach (var kv in store.Machines)
                    {
                        var candidate = kv.Value;
                        if (candidate == null || candidate.AttrId != attrId || candidate.ZLayer != zLayer) continue;
                        if (Vector2.Distance(new Vector2(candidate.WorldX, candidate.WorldY), curPos) < 0.45f)
                        {
                            legacyKey = kv.Key;
                            legacyRec = candidate;
                            break;
                        }
                    }
                    if (legacyRec != null && !string.IsNullOrEmpty(legacyKey))
                    {
                        if (isClient)
                        {
                            // Align client GUID to authoritative host key instead of renaming store key
                            obj.objectData.terrainObejctGUID = legacyRec.MachineKey;
                            return legacyRec;
                        }
                        store.Machines.Remove(legacyKey);
                        legacyRec.MachineKey = key;
                        legacyRec.WorldX = curPos.x;
                        legacyRec.WorldY = curPos.y;
                        store.Machines[key] = legacyRec;
                        Dirty = true;
                        return legacyRec;
                    }
                }

                Vector3 p = obj.transform != null ? obj.transform.position : Vector3.zero;
                rec = new MachineStateRecord
                {
                    MachineKey = key,
                    AttrId = obj.objectData.objectAttrId,
                    WorldX = p.x,
                    WorldY = p.y,
                    ZLayer = obj.objectData.zLayer,
                    PowerSwitchOn = true,
                };
                store.Machines[key] = rec;
                if (!isClient) Dirty = true;
                return rec;
            }
            else if (obj.transform != null && !isClient)
            {
                Vector3 p = obj.transform.position;
                rec.WorldX = p.x;
                rec.WorldY = p.y;
                rec.ZLayer = obj.objectData.zLayer;
            }
            return rec;
        }

        internal static void RemoveMachineState(string machineKey)
        {
            if (string.IsNullOrEmpty(machineKey)) return;
            if (CurrentStore.Machines.Remove(machineKey) && !IndustryNetSync.IsClientOnly) Dirty = true;
        }

        internal static TappedTreeRecord GetOrCreateTappedTree(TerrainObject treeObj)
        {
            if (treeObj == null || treeObj.objectData == null) return null;
            string key = GetObjectStableKey(treeObj);
            if (string.IsNullOrEmpty(key)) return null;
            var store = CurrentStore;
            bool isClient = IndustryNetSync.IsClientOnly;
            Vector3 p = treeObj.transform != null ? treeObj.transform.position : Vector3.zero;
            int z = treeObj.objectData.zLayer;

            if (!store.TappedTrees.TryGetValue(key, out var rec) || rec == null)
            {
                if (treeObj.transform != null && store.TappedTrees.Count > 0)
                {
                    foreach (var kv in store.TappedTrees)
                    {
                        var cand = kv.Value;
                        if (cand == null || cand.ZLayer != z) continue;
                        if (Mathf.Abs(cand.WorldX) < 0.01f && Mathf.Abs(cand.WorldY) < 0.01f) continue;
                        if (Vector2.Distance(new Vector2(cand.WorldX, cand.WorldY), (Vector2)p) < 0.45f)
                        {
                            rec = cand;
                            if (isClient)
                            {
                                treeObj.objectData.terrainObejctGUID = cand.TreeKey;
                                return rec;
                            }
                            break;
                        }
                    }
                }
                if (rec == null)
                {
                    rec = new TappedTreeRecord
                    {
                        TreeKey = key,
                        WorldX = p.x,
                        WorldY = p.y,
                        ZLayer = z,
                    };
                    store.TappedTrees[key] = rec;
                }
            }
            else if (!isClient && treeObj.transform != null)
            {
                rec.WorldX = p.x;
                rec.WorldY = p.y;
                rec.ZLayer = z;
            }
            try
            {
                if (!rec.IsTapped && string.Equals(treeObj.objectData.GetProperty(0), "ZIND_TAPPED=1", StringComparison.Ordinal))
                {
                    rec.IsTapped = true;
                    if (rec.LastUpdateGameDays <= 0.0)
                    {
                        var gd = GameController.instance?.gameData ?? GameController.instance?._gameData;
                        rec.LastUpdateGameDays = gd != null ? gd.inGameTime : 0.0;
                    }
                    if (!isClient) Dirty = true;
                }
            }
            catch { }
            return rec;
        }

        internal static void AddStackItem(List<IndustryItemStackRecord> list, int itemId, int count)
        {
            if (list == null || itemId < 0 || count <= 0) return; // Wood ID 0 valid!
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].ItemId == itemId)
                {
                    list[i].Count += count;
                    Dirty = true;
                    return;
                }
            }
            list.Add(new IndustryItemStackRecord { ItemId = itemId, Count = count });
            Dirty = true;
        }

        internal static int GetStackCount(List<IndustryItemStackRecord> list, int itemId)
        {
            if (list == null || itemId < 0) return 0;
            int sum = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].ItemId == itemId) sum += list[i].Count;
            }
            return sum;
        }

        internal static bool ConsumeStackItem(List<IndustryItemStackRecord> list, int itemId, int count)
        {
            if (list == null || itemId < 0 || count <= 0) return false;
            int have = GetStackCount(list, itemId);
            if (have < count) return false;

            int need = count;
            for (int i = list.Count - 1; i >= 0 && need > 0; i--)
            {
                if (list[i].ItemId != itemId) continue;
                if (list[i].Count <= need)
                {
                    need -= list[i].Count;
                    list.RemoveAt(i);
                }
                else
                {
                    list[i].Count -= need;
                    need = 0;
                }
            }
            Dirty = true;
            return true;
        }
    }
}
