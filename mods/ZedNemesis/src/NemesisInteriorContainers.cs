using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedNemesis
{
    /// <summary>
    /// Persistent storage, themed initial loot generation, custom-direction memory,
    /// and ultra-lightweight inventory fingerprint tracking for all Iron Order interior furniture.
    /// Zero hard dependency on any external mod; preserves ItemId == 0 (wood), weapon attachments,
    /// paint textures, decals, and nested container inventories across save/reload.
    /// </summary>
    internal static class NemesisInteriorContainers
    {
        private sealed class SavedPropPair
        {
            public string Key { get; set; }
            public string Value { get; set; }
        }

        private sealed class SavedDecal
        {
            public string BuiltinPrefix { get; set; }
            public string PaintTextureId { get; set; }
            public float PosX { get; set; }
            public float PosY { get; set; }
            public float Rotation { get; set; }
            public float Scale { get; set; }
            public bool FlipX { get; set; }
            public int BlendMode { get; set; }
        }

        private sealed class SavedItemRecord
        {
            public int ItemId { get; set; }
            public float Number { get; set; }
            public float Durability { get; set; }
            public int CoordX { get; set; }
            public int CoordY { get; set; }
            public bool Rotated { get; set; }
            public float[] Properties { get; set; }
            public List<SavedPropPair> PropertyPairs { get; set; }
            public string PaintId { get; set; }
            public string MagPaintId { get; set; }
            public string Password { get; set; }
            public string CustomName { get; set; }
            public float LiquidVol { get; set; }
            public float AirPress { get; set; }
            public List<SavedDecal> Decals { get; set; }
            public List<SavedDecal> MagDecals { get; set; }
            public SavedContainerRecord SubInventory { get; set; }
        }

        private sealed class SavedContainerRecord
        {
            public string Key { get; set; }
            public string Title { get; set; }
            public int SizeX { get; set; }
            public int SizeY { get; set; }
            public bool Generated { get; set; }
            public bool Inspected { get; set; }
            public List<SavedItemRecord> Items { get; set; } = new List<SavedItemRecord>();
        }

        private sealed class SavedWorldContainersFile
        {
            public int Version { get; set; } = 1;
            public Dictionary<string, int> PropDirections { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);
            public Dictionary<string, SavedContainerRecord> Containers { get; set; } = new Dictionary<string, SavedContainerRecord>(StringComparer.Ordinal);
            public HashSet<string> DestroyedProps { get; set; } = new HashSet<string>(StringComparer.Ordinal);
            public HashSet<string> DestroyedApertures { get; set; } = new HashSet<string>(StringComparer.Ordinal);
        }

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNameCaseInsensitive = true,
        };

        private static string _loadedPlanKey = string.Empty;
        private static SavedWorldContainersFile _store = new SavedWorldContainersFile();
        private static readonly Dictionary<string, InventoryData> LiveInventories =
            new Dictionary<string, InventoryData>(StringComparer.Ordinal);
        private static bool _dirty;
        private static float _saveDebounceTimer;

        private static bool _poolsBuilt;
        private static readonly List<int> _medPool = new List<int>(16);
        private static readonly List<int> _elecPool = new List<int>(16);
        private static readonly List<int> _mechPool = new List<int>(24);
        private static readonly List<int> _rationPool = new List<int>(16);
        private static readonly List<int> _ammoPool = new List<int>(16);
        private static readonly List<int> _gunPartPool = new List<int>(24);

        private static string GetContainersFilePath(string planKey)
        {
            string modDir = !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory) ? ZedNemesisPlugin.ModDirectory : ".";
            string dir = Path.Combine(modDir, "world_plans");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, planKey + "_containers.json");
        }

        internal static void EnsureLoaded(string planKey)
        {
            if (string.IsNullOrEmpty(planKey)) return;
            if (string.Equals(_loadedPlanKey, planKey, StringComparison.Ordinal)) return;

            FlushIfDirty();
            LiveInventories.Clear();
            _loadedPlanKey = planKey;
            _store = new SavedWorldContainersFile();
            _dirty = false;
            _saveDebounceTimer = 0f;

            try
            {
                string path = GetContainersFilePath(planKey);
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    var parsed = JsonSerializer.Deserialize<SavedWorldContainersFile>(json, JsonOpts);
                    if (parsed != null)
                    {
                        _store = parsed;
                        if (_store.PropDirections == null)
                            _store.PropDirections = new Dictionary<string, int>(StringComparer.Ordinal);
                        if (_store.Containers == null)
                            _store.Containers = new Dictionary<string, SavedContainerRecord>(StringComparer.Ordinal);
                        if (_store.DestroyedProps == null)
                            _store.DestroyedProps = new HashSet<string>(StringComparer.Ordinal);
                        else if (_store.DestroyedProps.Comparer != StringComparer.Ordinal)
                            _store.DestroyedProps = new HashSet<string>(_store.DestroyedProps, StringComparer.Ordinal);
                        if (_store.DestroyedApertures == null)
                            _store.DestroyedApertures = new HashSet<string>(StringComparer.Ordinal);
                        else if (_store.DestroyedApertures.Comparer != StringComparer.Ordinal)
                            _store.DestroyedApertures = new HashSet<string>(_store.DestroyedApertures, StringComparer.Ordinal);
                    }
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 读取基地室内容器存档异常(将按需初始化): " + ex.Message);
            }
        }

        internal static void MarkDirty()
        {
            _dirty = true;
            _saveDebounceTimer = 1.2f;
        }

        internal static void TickAutoSave(float dt)
        {
            if (!_dirty || _saveDebounceTimer <= 0f) return;
            _saveDebounceTimer -= dt;
            if (_saveDebounceTimer <= 0f)
            {
                FlushIfDirty();
            }
        }

        internal static void FlushAndReset()
        {
            FlushIfDirty();
            LiveInventories.Clear();
            _loadedPlanKey = string.Empty;
            _store = new SavedWorldContainersFile();
            _dirty = false;
            _saveDebounceTimer = 0f;
        }

        internal static void FlushIfDirty()
        {
            if (string.IsNullOrEmpty(_loadedPlanKey)) return;
            if (!_dirty && LiveInventories.Count == 0) return;

            try
            {
                string key = _loadedPlanKey;
                string path = GetContainersFilePath(key);

                // Snapshot every live inventory cleanly before writing (no .tmp files left behind)
                var visited = new HashSet<IntPtr>();
                foreach (var kv in LiveInventories)
                {
                    if (string.IsNullOrEmpty(kv.Key) || kv.Value == null) continue;
                    visited.Clear();
                    var cap = CaptureInventory(kv.Key, kv.Value, true, 0, visited);
                    if (cap != null) _store.Containers[kv.Key] = cap;
                }

                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(_store, JsonOpts);
                if (bytes != null && bytes.Length > 0)
                {
                    File.WriteAllBytes(path, bytes);
                }
                _dirty = false;
                _saveDebounceTimer = 0f;
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] 保存基地室内容器存档异常: " + ex.Message);
            }
        }

        internal static int GetSavedDirection(string propKey, int defaultDir)
        {
            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);
            if (!string.IsNullOrEmpty(propKey) && _store.PropDirections.TryGetValue(propKey, out int savedDir))
            {
                return ((savedDir % 4) + 4) % 4;
            }
            return ((defaultDir % 4) + 4) % 4;
        }

        internal static void SetSavedDirection(string propKey, int dir)
        {
            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);
            if (string.IsNullOrEmpty(propKey)) return;
            _store.PropDirections[propKey] = ((dir % 4) + 4) % 4;
            MarkDirty();
        }

        internal static bool IsPropDestroyed(string propKey)
        {
            if (string.IsNullOrEmpty(propKey)) return false;
            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);
            return _store.DestroyedProps != null && _store.DestroyedProps.Contains(propKey);
        }

        internal static void MarkPropDestroyed(string propKey)
        {
            if (string.IsNullOrEmpty(propKey)) return;
            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);
            if (_store.DestroyedProps == null)
                _store.DestroyedProps = new HashSet<string>(StringComparer.Ordinal);
            _store.DestroyedProps.Add(propKey);
            LiveInventories.Remove(propKey);
            _store.Containers?.Remove(propKey);
            MarkDirty();
        }

        internal static bool IsApertureDestroyed(string apertureKey)
        {
            if (string.IsNullOrEmpty(apertureKey)) return false;
            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);
            return _store.DestroyedApertures != null && _store.DestroyedApertures.Contains(apertureKey);
        }

        internal static void MarkApertureDestroyed(string apertureKey)
        {
            if (string.IsNullOrEmpty(apertureKey)) return;
            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);
            if (_store.DestroyedApertures == null)
                _store.DestroyedApertures = new HashSet<string>(StringComparer.Ordinal);
            _store.DestroyedApertures.Add(apertureKey);
            MarkDirty();
        }

        internal static float GetFirstSearchHoldTime(InteriorLootKind kind)
        {
            switch (kind)
            {
                case InteriorLootKind.GunRack:
                case InteriorLootKind.ArmorStand:
                    return 0f;
                case InteriorLootKind.AmmoPallet:
                case InteriorLootKind.ServerRack:
                    return 1.2f;
                case InteriorLootKind.SwitchgearCab:
                    return 1.1f;
                case InteriorLootKind.OfficerDesk:
                case InteriorLootKind.DroneBench:
                    return 1.0f;
                case InteriorLootKind.BarracksRecDesk:
                case InteriorLootKind.MedTriageDesk:
                case InteriorLootKind.ToolCart:
                    return 0.9f;
                case InteriorLootKind.FireCabinet:
                case InteriorLootKind.MedIvCart:
                    return 0.85f;
                case InteriorLootKind.GearCubby:
                case InteriorLootKind.MechPartsRack:
                    return 0.8f;
                default:
                    return 0f;
            }
        }

        internal static bool IsContainerInspected(string containerKey, InteriorLootKind kind)
        {
            if (GetFirstSearchHoldTime(kind) <= 0.01f) return true;
            if (string.IsNullOrEmpty(containerKey)) return false;

            string pk = !string.IsNullOrEmpty(_loadedPlanKey) ? _loadedPlanKey : NemesisIronCitadel.GetCurrentPlanKey();
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);

            if (LiveInventories.TryGetValue(containerKey, out var live) && live != null)
                return live.inspected;
            if (_store.Containers.TryGetValue(containerKey, out var rec) && rec != null && rec.Generated)
                return rec.Inspected;
            return false;
        }

        internal static InventoryData GetOrCreateInventory(
            string containerKey,
            IronCitadelSite site,
            InteriorPropSpec spec)
        {
            if (string.IsNullOrEmpty(containerKey) || spec == null || spec.LootKind == InteriorLootKind.None)
                return null;

            string pk = !string.IsNullOrEmpty(_loadedPlanKey)
                ? _loadedPlanKey
                : (site != null && !string.IsNullOrEmpty(site.PlanKey) ? site.PlanKey : NemesisIronCitadel.GetCurrentPlanKey());
            if (!string.IsNullOrEmpty(pk)) EnsureLoaded(pk);

            if (LiveInventories.TryGetValue(containerKey, out var cached) && cached != null)
                return cached;

            bool defaultInspected = GetFirstSearchHoldTime(spec.LootKind) <= 0.01f;
            var inv = new InventoryData();
            int gx = Math.Clamp(spec.LootGridW, 4, 12);
            int gy = Math.Clamp(spec.LootGridH, 4, 10);
            string title = !string.IsNullOrEmpty(spec.LabelCn) ? spec.LabelCn : "军用储物格";
            inv.inventoryId = "nemesis_prop_" + containerKey;
            inv.inventorySizeX = gx;
            inv.inventorySizeY = gy;
            inv.inventorySize = new Vector2Int(gx, gy);
            inv.inventoryTitleName = title;
            inv.inspected = defaultInspected;
            inv.isLocked = false;
            inv.disableStack = false;
            if (inv.itemList == null) inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();

            if (_store.Containers.TryGetValue(containerKey, out var rec) && rec != null && rec.Generated)
            {
                inv.inspected = rec.Inspected || defaultInspected;
                PopulateInventoryFromRecord(inv, rec, 0);
            }
            else
            {
                bool isHq = site != null && site.Kind == CitadelSiteKind.CitadelHq2x2;
                PopulateThemedLoot(inv, spec.LootKind, isHq);
                var visited = new HashSet<IntPtr>();
                _store.Containers[containerKey] = CaptureInventory(containerKey, inv, true, 0, visited);
                _dirty = true;
                _saveDebounceTimer = 0.8f;
            }

            LiveInventories[containerKey] = inv;
            return inv;
        }

        internal static ulong ComputeInventoryFingerprint(InventoryData inv)
        {
            if (inv == null || inv.itemList == null) return 0UL;
            ulong hash = 14695981039346656037UL;
            var list = inv.itemList;
            int cnt = list.Count;
            hash = (hash ^ (ulong)cnt) * 1099511628211UL;
            for (int i = 0; i < cnt; i++)
            {
                var it = list[i];
                if (it == null || it.itemId < 0) continue; // Wood ID=0 is valid!
                hash = (hash ^ (ulong)(uint)it.itemId) * 1099511628211UL;
                hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(it.itemNumberFloat * 10f)) * 1099511628211UL;
                hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(it.durability)) * 1099511628211UL;
                if (!string.IsNullOrEmpty(it.paintTextureDataID))
                    hash = (hash ^ (ulong)(uint)it.paintTextureDataID.GetHashCode()) * 1099511628211UL;
                var props = it.properties;
                if (props != null)
                {
                    int plen = props.Length;
                    hash = (hash ^ (ulong)plen) * 1099511628211UL;
                    if (plen > 8) hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(props[8])) * 1099511628211UL;
                    if (plen > 10) hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(props[10])) * 1099511628211UL;
                    if (plen > 12) hash = (hash ^ (ulong)(uint)Mathf.RoundToInt(props[12])) * 1099511628211UL;
                }
            }
            return hash;
        }

        private static void EnsureLootPools(ItemManager im)
        {
            if (_poolsBuilt || im == null || im.itemAttrDic == null) return;
            _poolsBuilt = true;
            try
            {
                foreach (var kv in im.itemAttrDic)
                {
                    int id = kv.Key;
                    var attr = kv.Value;
                    if (id <= 0 || attr == null || attr.hiddenItem || attr.isMissingMod) continue;
                    string en = (attr.ItemName_EN ?? string.Empty).ToLowerInvariant();
                    string cn = attr.ItemName ?? string.Empty;

                    if (attr.itemType == ItemType.Ammo)
                    {
                        if (_ammoPool.Count < 16) _ammoPool.Add(id);
                    }
                    else if (attr.itemType == ItemType.GunPart)
                    {
                        if (_gunPartPool.Count < 24) _gunPartPool.Add(id);
                    }
                    else if (attr.itemType == ItemType.Food && !en.Contains("raw") && !en.Contains("rotten") &&
                             (en.Contains("ration") || en.Contains("canned") || en.Contains("water") || en.Contains("soda") ||
                              cn.Contains("罐头") || cn.Contains("口粮") || cn.Contains("水") || cn.Contains("饮料")))
                    {
                        if (_rationPool.Count < 16) _rationPool.Add(id);
                    }
                    else if (en.Contains("bandage") || en.Contains("first aid") || en.Contains("medkit") || en.Contains("antibiotic") ||
                             cn.Contains("绷带") || cn.Contains("急救") || cn.Contains("医药") || cn.Contains("止痛"))
                    {
                        if (_medPool.Count < 16) _medPool.Add(id);
                    }
                    else if (en.Contains("battery") || en.Contains("circuit") || en.Contains("electronic") || en.Contains("chip") ||
                             cn.Contains("电池") || cn.Contains("电路") || cn.Contains("电子") || cn.Contains("芯片"))
                    {
                        if (_elecPool.Count < 16) _elecPool.Add(id);
                    }
                    else if (en.Contains("gear") || en.Contains("screw") || en.Contains("wrench") || en.Contains("metal") ||
                             en.Contains("steel") || en.Contains("repair") || en.Contains("spark") || en.Contains("motor") ||
                             cn.Contains("零件") || cn.Contains("扳手") || cn.Contains("金属") || cn.Contains("螺丝") || cn.Contains("轴承"))
                    {
                        if (_mechPool.Count < 24) _mechPool.Add(id);
                    }
                }
            }
            catch { }
        }

        private static void PopulateThemedLoot(InventoryData inv, InteriorLootKind kind, bool isHq)
        {
            var im = ItemManager.instance;
            if (inv == null || im == null) return;
            EnsureLootPools(im);

            void TryAddId(int itemId, int minCnt, int maxCnt, float chance = 1.0f)
            {
                if (itemId <= 0 || UnityEngine.Random.value > chance) return;
                int cnt = UnityEngine.Random.Range(minCnt, maxCnt + 1);
                var it = NemesisFactionAndGear.CreateFullItem(im, itemId, cnt);
                if (it != null) { try { inv.TryAddItem(it, false, true); } catch { } }
            }

            void TryAddPool(List<int> pool, int fallbackId, int minCnt, int maxCnt, float chance = 0.90f)
            {
                int pick = (pool != null && pool.Count > 0)
                    ? pool[UnityEngine.Random.Range(0, pool.Count)]
                    : fallbackId;
                TryAddId(pick, minCnt, maxCnt, chance);
            }

            try
            {
                switch (kind)
                {
                    case InteriorLootKind.GunRack:
                    {
                        int gunCount = isHq ? 3 : UnityEngine.Random.Range(2, 4);
                        int lastAmmoId = -1;
                        int lastMagId = -1;
                        for (int i = 0; i < gunCount; i++)
                        {
                            var gun = NemesisFactionAndGear.BuildMilitaryDisplayWeapon(im, isHq, out int magId, out int ammoId);
                            if (gun != null)
                            {
                                try { inv.TryAddItem(gun, false, true); } catch { }
                                if (magId > 0) lastMagId = magId;
                                if (ammoId > 0) lastAmmoId = ammoId;
                            }
                        }
                        if (lastMagId > 0)
                        {
                            var mag = NemesisFactionAndGear.BuildFullMagazine(im, lastMagId);
                            if (mag != null) { try { inv.TryAddItem(mag, false, true); } catch { } }
                        }
                        if (lastAmmoId > 0) TryAddId(lastAmmoId, 10, 22, 0.85f);
                        break;
                    }

                    case InteriorLootKind.ArmorStand:
                    {
                        int[] clothBases = isHq ? new[] { 10950, 10240 } : new[] { 10240, 10110, 10950 };
                        int chosenBase = clothBases[UnityEngine.Random.Range(0, clothBases.Length)];
                        var helmet = NemesisFactionAndGear.CreateMilitaryClothingPiece(chosenBase, 0);
                        if (helmet != null) { try { inv.TryAddItem(helmet, false, true); } catch { } }
                        var vest = NemesisFactionAndGear.CreateMilitaryClothingPiece(chosenBase, 1);
                        if (vest != null) { try { inv.TryAddItem(vest, false, true); } catch { } }
                        if (UnityEngine.Random.value < 0.55f) TryAddId(1302, 1, 1, 1.0f);
                        break;
                    }

                    case InteriorLootKind.GearCubby:
                    {
                        int[] bagIds = { 513, 514, 512 };
                        int bagCnt = UnityEngine.Random.Range(1, 3);
                        for (int b = 0; b < bagCnt; b++)
                        {
                            int bid = bagIds[UnityEngine.Random.Range(0, bagIds.Length)];
                            var bag = NemesisFactionAndGear.CreateFullItem(im, bid, 1f);
                            if (bag != null)
                            {
                                NemesisFactionAndGear.EnsureBagInventoryPublic(bag, im);
                                try { inv.TryAddItem(bag, false, true); } catch { }
                            }
                        }
                        int[] clothBases = { 10240, 10110, 10950 };
                        int bootCnt = UnityEngine.Random.Range(1, 3);
                        for (int bt = 0; bt < bootCnt; bt++)
                        {
                            int cb = clothBases[UnityEngine.Random.Range(0, clothBases.Length)];
                            var boot = NemesisFactionAndGear.CreateMilitaryClothingPiece(cb, 3);
                            if (boot != null) { try { inv.TryAddItem(boot, false, true); } catch { } }
                        }
                        TryAddPool(_rationPool, 35, 1, 2, 0.80f);
                        break;
                    }

                    case InteriorLootKind.MechPartsRack:
                    {
                        for (int i = 0; i < 3; i++) TryAddPool(_mechPool, 31, 1, 3, 0.95f);
                        for (int i = 0; i < 2; i++) TryAddPool(_elecPool, 36, 1, 2, 0.85f);
                        TryAddId(36, 1, 2, 0.70f);
                        break;
                    }

                    case InteriorLootKind.AmmoPallet:
                    {
                        int[] stdAmmo = { 101, 102, 104, 105, 106 };
                        for (int i = 0; i < 3; i++) TryAddId(stdAmmo[UnityEngine.Random.Range(0, stdAmmo.Length)], 8, 22, 0.92f);
                        TryAddPool(_ammoPool, 102, 6, 15, 0.75f);
                        TryAddId(600, 1, isHq ? 3 : 2, 0.75f);
                        break;
                    }

                    case InteriorLootKind.ToolCart:
                    {
                        for (int i = 0; i < 3; i++) TryAddPool(_mechPool, 31, 1, 3, 0.92f);
                        TryAddPool(_elecPool, 36, 1, 2, 0.75f);
                        break;
                    }

                    case InteriorLootKind.FireCabinet:
                    {
                        TryAddId(312, 1, 1, 0.65f);
                        TryAddPool(_medPool, 59, 1, 2, 0.90f);
                        TryAddId(1302, 1, 1, 0.55f);
                        break;
                    }

                    case InteriorLootKind.OfficerDesk:
                    {
                        TryAddPool(_gunPartPool, 813, 1, 1, 0.80f);
                        TryAddId(221, 1, 2, 0.75f);
                        TryAddId(600, 1, 2, 0.55f);
                        TryAddPool(_elecPool, 36, 1, 2, 0.70f);
                        break;
                    }

                    case InteriorLootKind.ServerRack:
                    case InteriorLootKind.DroneBench:
                    case InteriorLootKind.SwitchgearCab:
                    {
                        for (int i = 0; i < 2; i++) TryAddPool(_elecPool, 36, 1, 3, 0.95f);
                        TryAddPool(_mechPool, 31, 1, 2, 0.75f);
                        break;
                    }

                    case InteriorLootKind.MedTriageDesk:
                    case InteriorLootKind.MedIvCart:
                    {
                        TryAddPool(_medPool, 59, 1, 3, 0.95f);
                        TryAddPool(_medPool, 35, 1, 2, 0.85f);
                        TryAddId(221, 1, 1, 0.55f);
                        break;
                    }

                    case InteriorLootKind.BarracksRecDesk:
                    default:
                    {
                        TryAddPool(_rationPool, 35, 1, 3, 0.95f);
                        TryAddPool(_elecPool, 36, 1, 2, 0.65f);
                        TryAddId(59, 1, 2, 0.50f);
                        break;
                    }
                }
                inv.SetOccupyDataDirty();
            }
            catch { }
        }

        private static SavedContainerRecord CaptureInventory(
            string key,
            InventoryData inv,
            bool generated,
            int depth,
            HashSet<IntPtr> visited)
        {
            if (inv == null || depth > 3) return null;
            if (!visited.Add(inv.Pointer)) return null;

            var rec = new SavedContainerRecord
            {
                Key = key,
                Title = inv.inventoryTitleName ?? string.Empty,
                SizeX = inv.inventorySizeX,
                SizeY = inv.inventorySizeY,
                Generated = generated,
                Inspected = inv.inspected,
            };

            if (inv.itemList != null)
            {
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0) continue; // Wood ID=0 MUST be preserved!

                    var si = new SavedItemRecord
                    {
                        ItemId = it.itemId,
                        Number = it.itemNumberFloat,
                        Durability = it.durability,
                        CoordX = it.inventoryCoordinate.x,
                        CoordY = it.inventoryCoordinate.y,
                        Rotated = it.rotateFlag,
                        PaintId = it.paintTextureDataID,
                        MagPaintId = it.magazinePaintTextureDataID,
                        Password = it.combinationPassword,
                        CustomName = it.HasCustomName ? it.GetCustomName() : null,
                        LiquidVol = it.rangedWeaponLiquidVolume,
                        AirPress = it.rangedWeaponAirPressure,
                    };

                    if (it.properties != null && it.properties.Length > 0)
                    {
                        si.Properties = new float[it.properties.Length];
                        for (int p = 0; p < it.properties.Length; p++) si.Properties[p] = it.properties[p];
                    }

                    if (it.itemPropertyPairs != null && it.itemPropertyPairs.Count > 0)
                    {
                        si.PropertyPairs = new List<SavedPropPair>(it.itemPropertyPairs.Count);
                        for (int p = 0; p < it.itemPropertyPairs.Count; p++)
                        {
                            var pair = it.itemPropertyPairs[p];
                            if (pair != null) si.PropertyPairs.Add(new SavedPropPair { Key = pair.key, Value = pair.value });
                        }
                    }

                    si.Decals = CaptureDecals(it.decalDataList);
                    si.MagDecals = CaptureDecals(it.magazineDecalDataList);

                    if (it.inventoryData != null && depth < 3)
                    {
                        si.SubInventory = CaptureInventory("", it.inventoryData, true, depth + 1, visited);
                    }
                    rec.Items.Add(si);
                }
            }
            return rec;
        }

        private static List<SavedDecal> CaptureDecals(Il2CppSystem.Collections.Generic.List<ItemDecalData> list)
        {
            if (list == null || list.Count == 0) return null;
            var outList = new List<SavedDecal>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d == null) continue;
                outList.Add(new SavedDecal
                {
                    PaintTextureId = d.paintTextureID,
                    PosX = d.posX,
                    PosY = d.posY,
                    Rotation = d.rotation,
                    Scale = d.scale,
                    FlipX = d.flipX,
                    BlendMode = d.blendMode,
                });
            }
            return outList.Count > 0 ? outList : null;
        }

        private static void PopulateInventoryFromRecord(InventoryData target, SavedContainerRecord src, int depth)
        {
            if (target == null || src == null || depth > 3) return;
            if (src.SizeX > 0 && src.SizeY > 0)
            {
                target.inventorySizeX = src.SizeX;
                target.inventorySizeY = src.SizeY;
                target.inventorySize = new Vector2Int(src.SizeX, src.SizeY);
            }
            if (!string.IsNullOrEmpty(src.Title)) target.inventoryTitleName = src.Title;

            var im = ItemManager.instance;
            if (im == null || src.Items == null) return;

            for (int i = 0; i < src.Items.Count; i++)
            {
                var si = src.Items[i];
                if (si == null || si.ItemId < 0) continue; // Wood ID=0 is valid!
                var attr = im.FindItemAttrById(si.ItemId);
                if (attr == null) continue;

                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = si.ItemId;
                item.itemNumberFloat = si.Number > 0f ? si.Number : 1f;
                item.durability = si.Durability;
                item.rotateFlag = si.Rotated;
                item.inventoryCoordinate = new Vector2Int(si.CoordX, si.CoordY);
                if (!string.IsNullOrEmpty(si.PaintId)) item.paintTextureDataID = si.PaintId;
                if (!string.IsNullOrEmpty(si.MagPaintId)) item.magazinePaintTextureDataID = si.MagPaintId;
                if (!string.IsNullOrEmpty(si.Password)) item.combinationPassword = si.Password;
                if (!string.IsNullOrEmpty(si.CustomName)) { try { item.SetCustomName(si.CustomName); } catch { } }
                item.rangedWeaponLiquidVolume = si.LiquidVol;
                item.rangedWeaponAirPressure = si.AirPress;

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

                ApplyDecals(si.Decals, item.decalDataList ?? (item.decalDataList = new Il2CppSystem.Collections.Generic.List<ItemDecalData>()));
                if (si.MagDecals != null && si.MagDecals.Count > 0)
                {
                    if (item.magazineDecalDataList == null)
                        item.magazineDecalDataList = new Il2CppSystem.Collections.Generic.List<ItemDecalData>();
                    ApplyDecals(si.MagDecals, item.magazineDecalDataList);
                }

                if (si.SubInventory != null && depth < 3)
                {
                    if (item.inventoryData == null) item.inventoryData = new InventoryData();
                    PopulateInventoryFromRecord(item.inventoryData, si.SubInventory, depth + 1);
                }

                try { target.AddItem(item, false); } catch { }
            }
            target.SetOccupyDataDirty();
        }

        private static void ApplyDecals(List<SavedDecal> src, Il2CppSystem.Collections.Generic.List<ItemDecalData> dst)
        {
            if (src == null || src.Count == 0 || dst == null) return;
            dst.Clear();
            for (int i = 0; i < src.Count; i++)
            {
                var sd = src[i];
                if (sd == null) continue;
                var dd = new ItemDecalData();
                dd.paintTextureID = sd.PaintTextureId;
                dd.posX = sd.PosX;
                dd.posY = sd.PosY;
                dd.rotation = sd.Rotation;
                dd.scale = sd.Scale;
                dd.flipX = sd.FlipX;
                dd.blendMode = sd.BlendMode;
                dst.Add(dd);
            }
        }
    }
}
