using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace ZedIndustry
{
    internal static class IndustryEnergyStorageSystem
    {
        internal const string PROP_CELL_WH = "zind_ec_wh";

        // 0 = Auto Balance (Charge & Discharge), 1 = Charge Only, 2 = Discharge Only
        internal const int MODE_AUTO = 0;
        internal const int MODE_CHARGE_ONLY = 1;
        internal const int MODE_DISCHARGE_ONLY = 2;

        internal struct StorageClusterSummary
        {
            public float TotalStoredWh;
            public float TotalCapacityWh;
            public float TotalDischargePowerW;
            public float TotalChargePowerW;
            public int StorageCount;
            public bool EcoStandbyActive;
        }

        private static readonly Dictionary<int, StorageClusterSummary> _clusterSummaries = new Dictionary<int, StorageClusterSummary>();
        private static readonly Dictionary<string, float> _runtimeNetWatts = new Dictionary<string, float>(StringComparer.Ordinal);

        private static BasicItemUI _activeMenuItemUI;
        private static GameObject _injectedBagBtnGo;
        private static GameObject _injectedRvBtnGo;

        private static readonly HashSet<IntPtr> _scanInvVisited = new HashSet<IntPtr>();
        private static readonly HashSet<IntPtr> _scanItemVisited = new HashSet<IntPtr>();
        private static readonly List<ItemData> _scanItemsScratch = new List<ItemData>(64);

        internal static void ResetSession()
        {
            _clusterSummaries.Clear();
            _runtimeNetWatts.Clear();
            CleanupInjectedMenuButtons();
            _activeMenuItemUI = null;
        }

        internal static bool IsStorageMachineId(int attrId)
        {
            return attrId == IndustryCatalog.M_BATTERY_T1 ||
                   attrId == IndustryCatalog.M_BATTERY_T2 ||
                   attrId == IndustryCatalog.M_BATTERY_T3;
        }

        internal static bool TryGetStorageBuildingSpec(int attrId, out float maxWh, out float maxRateW)
        {
            switch (attrId)
            {
                case IndustryCatalog.M_BATTERY_T1:
                    maxWh = 10000f;
                    maxRateW = 2500f;
                    return true;
                case IndustryCatalog.M_BATTERY_T2:
                    maxWh = 60000f;
                    maxRateW = 12000f;
                    return true;
                case IndustryCatalog.M_BATTERY_T3:
                    maxWh = 300000f;
                    maxRateW = 60000f;
                    return true;
                default:
                    maxWh = 0f;
                    maxRateW = 0f;
                    return false;
            }
        }

        internal static bool IsPortableCellItemId(int itemId)
        {
            if (itemId < 0) return false;
            return itemId == IndustryCatalog.IdOf(IndustryCatalog.G_PART_ENERGY_CELL_T1) ||
                   itemId == IndustryCatalog.IdOf(IndustryCatalog.G_PART_ENERGY_CELL_T3);
        }

        internal static bool IsPortableCellItem(ItemData item)
        {
            return item != null && IsPortableCellItemId(item.itemId);
        }

        internal static bool TryGetPortableCellSpec(int itemId, out float maxWh, out float maxRateW)
        {
            if (itemId >= 0)
            {
                if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_PART_ENERGY_CELL_T1))
                {
                    maxWh = 2500f;
                    maxRateW = 1500f;
                    return true;
                }
                if (itemId == IndustryCatalog.IdOf(IndustryCatalog.G_PART_ENERGY_CELL_T3))
                {
                    maxWh = 20000f;
                    maxRateW = 8000f;
                    return true;
                }
            }
            maxWh = 0f;
            maxRateW = 0f;
            return false;
        }

        internal static float GetPortableCellWh(ItemData item)
        {
            if (item == null || !TryGetPortableCellSpec(item.itemId, out float maxWh, out _))
                return 0f;

            try
            {
                string raw = item.GetProperty(PROP_CELL_WH);
                if (!string.IsNullOrEmpty(raw) &&
                    float.TryParse(raw, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float parsed))
                {
                    return Mathf.Clamp(parsed, 0f, maxWh);
                }
            }
            catch { }

            // Fallback compatibility if durability was pre-set (e.g. from DevKit full charge or spawn)
            if (item.durability > 0.01f && item.durability <= 100.5f)
                return Mathf.Clamp((item.durability / 100f) * maxWh, 0f, maxWh);

            return 0f;
        }

        internal static void SetPortableCellWh(ItemData item, float wh)
        {
            if (item == null || !TryGetPortableCellSpec(item.itemId, out float maxWh, out _))
                return;

            float clamped = Mathf.Clamp(wh, 0f, maxWh);
            try
            {
                item.SetProperty(PROP_CELL_WH,
                    clamped.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
            }
            catch { }
            item.durability = Mathf.Clamp((clamped / Mathf.Max(1f, maxWh)) * 100f, 0f, 100f);
        }

        internal static ItemData CreatePortableCellItem(int itemId, float wh)
        {
            var im = ItemManager.instance;
            if (im == null || !TryGetPortableCellSpec(itemId, out float maxWh, out _))
                return null;
            var attr = im.FindItemAttrById(itemId);
            if (attr == null) return null;

            var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
            item.itemId = itemId;
            item.itemNumberFloat = 1f;
            SetPortableCellWh(item, Mathf.Clamp(wh, 0f, maxWh));
            return item;
        }

        internal static void GiveFullPortableCellToPlayerOrDrop(int itemId, int count, Vector2 fallbackPos)
        {
            if (!TryGetPortableCellSpec(itemId, out float maxWh, out _) || count <= 0)
            {
                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(itemId, count, fallbackPos);
                return;
            }
            for (int i = 0; i < count; i++)
            {
                var cell = CreatePortableCellItem(itemId, maxWh);
                if (cell != null)
                    IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(cell, fallbackPos);
            }
        }

        internal static ItemData ClonePreservingItemData(ItemData src, int overrideCount = -1)
        {
            if (src == null || src.itemId < 0) return null;
            var im = ItemManager.instance;
            if (im == null) return null;
            var attr = im.FindItemAttrById(src.itemId);
            if (attr == null) return null;

            ItemData clone = null;
            try
            {
                var visited = new Il2CppSystem.Collections.Generic.HashSet<InventoryData>();
                clone = src.CopyItemData(visited);
            }
            catch { }

            if (clone == null)
            {
                clone = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                try { clone.CopyDataFrom(src); } catch { }
            }

            clone.itemId = src.itemId;
            if (overrideCount > 0)
                clone.itemNumberFloat = overrideCount;
            else if (clone.itemNumberFloat <= 0f)
                clone.itemNumberFloat = Mathf.Max(1f, src.itemNumberFloat);

            if (IsPortableCellItem(src))
                SetPortableCellWh(clone, GetPortableCellWh(src));

            return clone;
        }

        internal static string FormatEnergyWh(float wh)
        {
            float abs = Mathf.Abs(wh);
            if (abs >= 1000f)
                return $"{(wh / 1000f):F2} kWh";
            return $"{wh:F0} Wh";
        }

        internal static string GetBatteryModeLabel(int mode)
        {
            switch (mode)
            {
                case MODE_CHARGE_ONLY:
                    return IndustryL10n.L("仅充电", "Charge Only");
                case MODE_DISCHARGE_ONLY:
                    return IndustryL10n.L("仅放电", "Discharge Only");
                default:
                    return IndustryL10n.L("自动均衡", "Auto Balance");
            }
        }

        internal static float GetRuntimeNetWatts(MachineStateRecord rec)
        {
            if (rec == null || string.IsNullOrEmpty(rec.MachineKey)) return 0f;
            return _runtimeNetWatts.TryGetValue(rec.MachineKey, out float w) ? w : 0f;
        }

        internal static void SetRuntimeNetWatts(string machineKey, float netW)
        {
            if (string.IsNullOrEmpty(machineKey)) return;
            _runtimeNetWatts[machineKey] = netW;
        }

        internal static void AppendBatteryDetail(ItemData item, ref string result)
        {
            if (item == null || !TryGetPortableCellSpec(item.itemId, out float maxWh, out float maxRateW))
                return;

            float wh = GetPortableCellWh(item);
            float pct = Mathf.Clamp01(wh / Mathf.Max(1f, maxWh)) * 100f;
            string barCol = pct < 20f ? "#FF6644" : (pct < 55f ? "#FFBE44" : "#55F29A");
            string info = IndustryL10n.L(
                $"\n\n<color={barCol}>[便携储能电量] {FormatEnergyWh(wh)} / {FormatEnergyWh(maxWh)} ({pct:F1}%)</color>" +
                $"\n<color=#9FD8F0>[最大充放功率] {IndustryPowerAndGrid.FormatWatts(maxRateW)}</color>" +
                "\n<color=#B4C2CF>[提示] 可塞入储能建筑充放电槽、直插野外机器独立供电，或在背包左键菜单/双击一键快充全身装备与房车。</color>",
                $"\n\n<color={barCol}>[Portable Energy] {FormatEnergyWh(wh)} / {FormatEnergyWh(maxWh)} ({pct:F1}%)</color>" +
                $"\n<color=#9FD8F0>[Max Rate] {IndustryPowerAndGrid.FormatWatts(maxRateW)}</color>" +
                "\n<color=#B4C2CF>[Tip] Drop in Storage bays, plug directly into machines off-grid, or double-click / LMB menu to fast-charge gear & RVs.</color>");
            result = (result ?? "") + info;
        }

        internal static bool IsBatterySlotAcceptedItem(ItemData item, int itemId, ItemAttr attr)
        {
            if (IsPortableCellItemId(itemId)) return true;
            if (attr == null) return false;
            try
            {
                if (attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery) != null)
                    return true;
                if (attr.GetItemFeatureByFeatureType(ItemFeatureType.BatteryBox) != null)
                    return true;
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Safely charges any portable energy cell, vanilla battery item, or equipment carrying ItemFeature_BatteryBox.
        /// Never consumes or destroys equipment items; returns any fallback child batteries to player if re-insert fails.
        /// </summary>
        internal static bool TryChargeAnyBatteryItem(ItemData item, float budgetWh, out float chargedWh, Vector2 fallbackDropPos)
        {
            chargedWh = 0f;
            if (item == null || item.itemId < 0 || budgetWh <= 0.005f) return false;

            if (TryGetPortableCellSpec(item.itemId, out float cellMaxWh, out _))
            {
                float cur = GetPortableCellWh(item);
                float need = Mathf.Max(0f, cellMaxWh - cur);
                if (need <= 0.01f) return false;
                float add = Mathf.Min(need, budgetWh);
                SetPortableCellWh(item, cur + add);
                chargedWh = add;
                return add > 0.001f;
            }

            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(item.itemId) : null;
            if (attr == null) return false;

            try
            {
                var fBat = attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery)?.TryCast<ItemFeature_Battery>();
                if (fBat != null)
                {
                    float cap = Mathf.Max(1f, fBat.batteryCapacityFloat);
                    float before = Mathf.Clamp(ItemFeature_Battery.GetBatteryRemainingPower(item), 0f, cap);
                    float need = Mathf.Max(0f, cap - before);
                    if (need <= 0.01f) return false;
                    float want = Mathf.Min(need, budgetWh);
                    ItemFeature_Battery.ChargeBattery(item, want);
                    float after = Mathf.Clamp(ItemFeature_Battery.GetBatteryRemainingPower(item), 0f, cap);
                    chargedWh = Mathf.Max(0f, after - before);
                    return chargedWh > 0.001f;
                }

                var fBox = attr.GetItemFeatureByFeatureType(ItemFeatureType.BatteryBox)?.TryCast<ItemFeature_BatteryBox>();
                if (fBox != null)
                {
                    if (ItemFeature_BatteryBox.IsBatterySlotFull(item)) return false;

                    var removed = new List<ItemData>(4);
                    for (int guard = 0; guard < 16; guard++)
                    {
                        var sub = ItemFeature_BatteryBox.RemoveBattery(item);
                        if (sub == null) break;
                        removed.Add(sub);
                    }
                    if (removed.Count == 0) return false;

                    float remBudget = budgetWh;
                    for (int i = 0; i < removed.Count; i++)
                    {
                        var sub = removed[i];
                        if (remBudget <= 0.005f) continue;
                        var subAttr = im.FindItemAttrById(sub.itemId);
                        var subBat = subAttr != null ? subAttr.GetItemFeatureByFeatureType(ItemFeatureType.Battery)?.TryCast<ItemFeature_Battery>() : null;
                        if (subBat != null)
                        {
                            float subCap = Mathf.Max(1f, subBat.batteryCapacityFloat);
                            float before = Mathf.Clamp(ItemFeature_Battery.GetBatteryRemainingPower(sub), 0f, subCap);
                            float need = Mathf.Max(0f, subCap - before);
                            if (need > 0.01f)
                            {
                                float want = Mathf.Min(need, remBudget);
                                ItemFeature_Battery.ChargeBattery(sub, want);
                                float after = Mathf.Clamp(ItemFeature_Battery.GetBatteryRemainingPower(sub), 0f, subCap);
                                float delta = Mathf.Max(0f, after - before);
                                chargedWh += delta;
                                remBudget -= delta;
                            }
                        }
                    }

                    for (int i = 0; i < removed.Count; i++)
                    {
                        bool readded = false;
                        try { readded = ItemFeature_BatteryBox.TryAddBattery(item, removed[i]); } catch { }
                        if (!readded)
                            IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(removed[i], fallbackDropPos);
                    }
                    return chargedWh > 0.001f;
                }
            }
            catch { }

            return false;
        }

        internal static bool TryDrainAnyBatteryItem(ItemData item, float maxTakeWh, out float takenWh)
        {
            takenWh = 0f;
            if (item == null || item.itemId < 0 || maxTakeWh <= 0.005f) return false;

            if (TryGetPortableCellSpec(item.itemId, out _, out _))
            {
                float cur = GetPortableCellWh(item);
                if (cur <= 0.01f) return false;
                float take = Mathf.Min(cur, maxTakeWh);
                SetPortableCellWh(item, cur - take);
                takenWh = take;
                return take > 0.001f;
            }

            // Verified drain for vanilla loose batteries: only accept verified delta decrease so energy cannot be duped.
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(item.itemId) : null;
            var fBat = attr != null ? attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery)?.TryCast<ItemFeature_Battery>() : null;
            if (fBat != null)
            {
                try
                {
                    float cap = Mathf.Max(1f, fBat.batteryCapacityFloat);
                    float before = Mathf.Clamp(ItemFeature_Battery.GetBatteryRemainingPower(item), 0f, cap);
                    if (before <= 0.05f) return false;
                    float wantTake = Mathf.Min(before, maxTakeWh);
                    ItemFeature_Battery.ChargeBattery(item, -wantTake);
                    float after = Mathf.Clamp(ItemFeature_Battery.GetBatteryRemainingPower(item), 0f, cap);
                    if (after < before - 0.001f)
                    {
                        takenWh = before - after;
                        return true;
                    }
                }
                catch { }
            }

            return false;
        }

        // =========================================================================
        // Lossless Relocate Charge Queue (Rule 9 Compliant: applied ONLY on OnBuildFinish!)
        // =========================================================================

        internal static void StashPackedBatteryCharge(int attrId, float storedWh)
        {
            if (!IsStorageMachineId(attrId) || storedWh <= 0.5f) return;
            var store = IndustryPersistence.CurrentStore;
            if (store == null) return;
            store.PackedBatteryCharges ??= new List<PackedBatteryChargeRecord>();
            store.PackedBatteryCharges.Add(new PackedBatteryChargeRecord
            {
                AttrId = attrId,
                StoredWh = storedWh,
            });
            IndustryPersistence.Dirty = true;
        }

        internal static void TryApplyStashedBatteryChargeOnBuildFinish(TerrainObject obj)
        {
            if (obj?.objectData == null) return;
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) return;
            int aid = obj.objectData.objectAttrId;
            if (!TryGetStorageBuildingSpec(aid, out float maxWh, out _)) return;

            var store = IndustryPersistence.CurrentStore;
            var list = store?.PackedBatteryCharges;
            if (list == null || list.Count == 0) return;

            int matchIdx = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].AttrId == aid)
                {
                    matchIdx = i;
                    break;
                }
            }
            if (matchIdx < 0) return;

            float restoreWh = Mathf.Clamp(list[matchIdx].StoredWh, 0f, maxWh);
            list.RemoveAt(matchIdx);
            var rec = IndustryPersistence.GetOrCreateMachineState(obj);
            if (rec != null)
            {
                rec.StoredEnergyWh = Mathf.Clamp(rec.StoredEnergyWh + restoreWh, 0f, maxWh);
                IndustryPersistence.Dirty = true;
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"已无损恢复储能余电：{FormatEnergyWh(rec.StoredEnergyWh)} / {FormatEnergyWh(maxWh)}",
                    $"Restored stored energy: {FormatEnergyWh(rec.StoredEnergyWh)} / {FormatEnergyWh(maxWh)}"), true);
            }
        }

        // =========================================================================
        // Machine Field Portable Cell Slot (Off-Grid Standalone Machine Power)
        // =========================================================================

        internal static bool HasInstalledCell(MachineStateRecord rec)
        {
            return rec != null && rec.InstalledCellItemId >= 0 && TryGetPortableCellSpec(rec.InstalledCellItemId, out _, out _);
        }

        internal static float GetInstalledCellMaxRateW(MachineStateRecord rec)
        {
            if (rec == null || rec.InstalledCellWh <= 0.01f) return 0f;
            return TryGetPortableCellSpec(rec.InstalledCellItemId, out _, out float maxW) ? maxW : 0f;
        }

        internal static bool TryInsertCellIntoMachine(MachineStateRecord rec, HumanCharacterController player, int preferredItemId = -1, TerrainObject hostObj = null)
        {
            if (rec == null || player?.characterData == null) return false;
            if (HasInstalledCell(rec))
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("设备电池槽内已有储能块，请先弹出！", "Machine already has an energy cell installed!"), false);
                return false;
            }

            var invs = CollectPlayerAllInventories(player);
            ItemData bestItem = null;
            InventoryData bestInv = null;
            float bestWh = -1f;

            for (int ii = 0; ii < invs.Count; ii++)
            {
                var inv = invs[ii];
                if (inv?.itemList == null) continue;
                for (int k = 0; k < inv.itemList.Count; k++)
                {
                    var it = inv.itemList[k];
                    if (it == null || !IsPortableCellItem(it)) continue;
                    if (preferredItemId >= 0 && it.itemId != preferredItemId) continue;
                    float wh = GetPortableCellWh(it);
                    if (bestItem == null || wh > bestWh)
                    {
                        bestItem = it;
                        bestInv = inv;
                        bestWh = wh;
                    }
                }
            }

            if (bestItem == null || bestInv == null)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("背包中未找到【工业便携储能块】或【高能超导能量匣】。", "No Portable Energy Cell found in inventory."), false);
                return false;
            }

            int pickedId = bestItem.itemId;
            float pickedWh = GetPortableCellWh(bestItem);
            try { bestInv.RemoveItem(bestItem, true); } catch { return false; }

            if (IndustryNetSync.IsClientOnly && hostObj != null)
            {
                IndustryNetSync.ClientSendCellInsert(hostObj, pickedId, pickedWh);
                return true;
            }

            rec.InstalledCellItemId = pickedId;
            rec.InstalledCellWh = pickedWh;
            IndustryPersistence.Dirty = true;
            if (IndustryNetSync.IsHost && hostObj != null) IndustryNetSync.HostBroadcastSingleMachine(hostObj);

            string nm = IndustryCatalog.ItemsById.TryGetValue(pickedId, out var idef)
                ? IndustryL10n.Pick(idef.NameZh, idef.NameEn)
                : IndustryL10n.L("便携储能块", "Energy Cell");
            ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                $"已接入【{nm}】(余电 {FormatEnergyWh(pickedWh)})，可离网独立供电运行！",
                $"Plugged in [{nm}] ({FormatEnergyWh(pickedWh)}). Ready for off-grid operation!"), true);
            return true;
        }

        internal static bool TryEjectCellFromMachine(MachineStateRecord rec, Vector2 dropPos, bool silent = false, TerrainObject hostObj = null)
        {
            if (rec == null || !HasInstalledCell(rec)) return false;
            if (IndustryNetSync.IsClientOnly && hostObj != null)
            {
                IndustryNetSync.ClientSendCellEject(hostObj);
                return true;
            }

            int id = rec.InstalledCellItemId;
            float wh = Mathf.Max(0f, rec.InstalledCellWh);
            rec.InstalledCellItemId = -1;
            rec.InstalledCellWh = 0f;
            IndustryPersistence.Dirty = true;
            if (IndustryNetSync.IsHost && hostObj != null) IndustryNetSync.HostBroadcastSingleMachine(hostObj);

            var cell = CreatePortableCellItem(id, wh);
            if (cell != null)
                IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(cell, dropPos);

            if (!silent)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"已无损弹出便携储能块（余电 {FormatEnergyWh(wh)}）。",
                    $"Ejected Energy Cell ({FormatEnergyWh(wh)} remaining)."), true);
            }
            return true;
        }

        internal static void RefundInstalledCell(MachineStateRecord rec, Vector2 dropPos)
        {
            TryEjectCellFromMachine(rec, dropPos, silent: true);
        }

        // =========================================================================
        // Player Inventory Collection & One-Click Fast Charging (Gear + Batteries + RV)
        // =========================================================================

        private static List<InventoryData> CollectPlayerAllInventories(HumanCharacterController player)
        {
            var result = new List<InventoryData>(12);
            _scanInvVisited.Clear();
            var cd = player?.characterData;
            if (cd == null) return result;

            void AddInv(InventoryData inv)
            {
                if (inv != null && _scanInvVisited.Add(inv.Pointer))
                    result.Add(inv);
            }

            AddInv(cd.inventoryData);
            try
            {
                var carried = cd.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++)
                        AddInv(carried[i]);
                }
            }
            catch { }

            try
            {
                var built = BasicItemUI.BuildCarriedInventorySet(cd);
                if (built != null)
                {
                    foreach (var inv in built)
                        AddInv(inv);
                }
            }
            catch { }

            return result;
        }

        private static void CollectChargeableGearAndBatteries(HumanCharacterController player, ItemData excludeItem, List<ItemData> targets, bool includeOtherPortableCells)
        {
            targets.Clear();
            _scanItemVisited.Clear();
            var cd = player?.characterData;
            if (cd == null) return;

            IntPtr exclPtr = excludeItem != null ? excludeItem.Pointer : IntPtr.Zero;

            void Consider(ItemData it)
            {
                if (it == null || it.itemId < 0) return;
                if (exclPtr != IntPtr.Zero && it.Pointer == exclPtr) return;
                if (!_scanItemVisited.Add(it.Pointer)) return;

                if (IsPortableCellItem(it))
                {
                    if (includeOtherPortableCells)
                        targets.Add(it);
                    return;
                }

                var im = ItemManager.instance;
                var attr = im != null ? im.FindItemAttrById(it.itemId) : null;
                if (attr == null) return;
                try
                {
                    if (attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery) != null ||
                        attr.GetItemFeatureByFeatureType(ItemFeatureType.BatteryBox) != null)
                    {
                        targets.Add(it);
                    }
                }
                catch { }
            }

            // 1. Directly equipped slots on CharacterEquipmentData (flashlight, NVG/headgear, exoskeleton, handhelds)
            try
            {
                var eq = cd.characterEquipmentData;
                if (eq != null)
                {
                    Consider(eq.lightingToolItemData);
                    Consider(eq.headDecorationItemData);
                    Consider(eq.exoskeletonItemData);
                    Consider(eq.thrusterItemData);
                    Consider(eq.specialEquipmentItemData);
                    Consider(eq.hatItemData);
                    Consider(eq.faceMaskItemData);
                    Consider(eq.torseItemData);
                    Consider(eq.legItemData);
                    Consider(eq.feetItemData);
                    Consider(eq.backpackItemData);
                    Consider(eq.cloakItemData);
                    Consider(eq.shieldItemData);
                    Consider(eq.currentWeaponItemData);

                    if (eq.handheldDeviceItemDataAry != null)
                    {
                        for (int i = 0; i < eq.handheldDeviceItemDataAry.Length; i++)
                            Consider(eq.handheldDeviceItemDataAry[i]);
                    }
                    if (eq.weaponItemDataAry != null)
                    {
                        for (int i = 0; i < eq.weaponItemDataAry.Length; i++)
                            Consider(eq.weaponItemDataAry[i]);
                    }
                    if (eq.torseItemList != null)
                    {
                        for (int i = 0; i < eq.torseItemList.Count; i++)
                            Consider(eq.torseItemList[i]);
                    }
                    if (eq.legItemList != null)
                    {
                        for (int i = 0; i < eq.legItemList.Count; i++)
                            Consider(eq.legItemList[i]);
                    }
                }
            }
            catch { }

            // 2. All carried inventories
            var invs = CollectPlayerAllInventories(player);
            for (int ii = 0; ii < invs.Count; ii++)
            {
                var inv = invs[ii];
                if (inv?.itemList == null) continue;
                for (int k = 0; k < inv.itemList.Count; k++)
                    Consider(inv.itemList[k]);
            }
        }

        internal static void FastChargePlayerFromPortableCell(ItemData sourceCell)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || sourceCell == null || !IsPortableCellItem(sourceCell)) return;

            float availWh = GetPortableCellWh(sourceCell);
            if (availWh <= 0.05f)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("该便携储能块电量已耗尽！", "This energy cell is empty!"), false);
                return;
            }

            CollectChargeableGearAndBatteries(player, sourceCell, _scanItemsScratch, includeOtherPortableCells: false);
            float totalCharged = 0f;
            int chargedItems = 0;
            Vector2 pPos = player.transform.position;

            for (int i = 0; i < _scanItemsScratch.Count && availWh > 0.01f; i++)
            {
                if (TryChargeAnyBatteryItem(_scanItemsScratch[i], availWh, out float delta, pPos) && delta > 0.001f)
                {
                    availWh = Mathf.Max(0f, availWh - delta);
                    totalCharged += delta;
                    chargedItems++;
                }
            }

            if (chargedItems > 0 && totalCharged > 0.001f)
            {
                SetPortableCellWh(sourceCell, availWh);
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"已为 {chargedItems} 件装备/电池补充电量 {FormatEnergyWh(totalCharged)}，储能块剩余 {FormatEnergyWh(availWh)}。",
                    $"Fast-charged {chargedItems} gear/battery item(s) (+{FormatEnergyWh(totalCharged)}). Remaining: {FormatEnergyWh(availWh)}."), true);
            }
            else
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("身上暂无待充电的原版电池或带电装备。", "No uncharged vanilla batteries or battery gear found."), false);
            }
        }

        internal static void FastChargeNearbyRvFromPortableCell(ItemData sourceCell)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || sourceCell == null || !IsPortableCellItem(sourceCell)) return;
            if (!IndustryCrossoverBridge.IsZedRvPresent()) return;

            float availWh = GetPortableCellWh(sourceCell);
            if (availWh <= 0.05f)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("该便携储能块电量已耗尽！", "This energy cell is empty!"), false);
                return;
            }

            int z = player.characterData != null ? player.characterData.zLevel : 0;
            if (IndustryCrossoverBridge.TryFastChargeNearbyRv(player.transform.position, z, availWh,
                out float transferredWh, out float newRvWh, out float maxRvWh))
            {
                if (transferredWh > 0.001f)
                {
                    SetPortableCellWh(sourceCell, Mathf.Max(0f, availWh - transferredWh));
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"已向附近房车快充 {FormatEnergyWh(transferredWh)}（房车电瓶 {newRvWh:F0}/{maxRvWh:F0} Wh）！",
                        $"Charged nearby RV +{FormatEnergyWh(transferredWh)} ({newRvWh:F0}/{maxRvWh:F0} Wh)!"), true);
                    return;
                }
            }
            ZedIndustryPlugin.ShowToast(IndustryL10n.L("附近 14m 内未发现待充电的房车，或房车电瓶已满。", "No chargeable RV within 14m, or RV battery is full."), false);
        }

        internal static void FastChargePlayerFromStorage(TerrainObject storageObj, MachineStateRecord rec)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || storageObj == null || rec == null) return;
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(storageObj)) return;
            if (IndustryNetSync.IsClientOnly)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    "联机客户端请将电池/装备放入上方【充电槽】自动快充（全服同步）。",
                    "In multiplayer client mode, drop gear into [Charge Bay] above to charge cleanly."), false);
                return;
            }

            if (rec.StoredEnergyWh <= 0.05f)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("储能柜当前无余电！", "Storage unit has no stored charge!"), false);
                return;
            }

            CollectChargeableGearAndBatteries(player, null, _scanItemsScratch, includeOtherPortableCells: true);
            float totalCharged = 0f;
            int chargedItems = 0;
            Vector2 pPos = player.transform.position;

            for (int i = 0; i < _scanItemsScratch.Count && rec.StoredEnergyWh > 0.01f; i++)
            {
                if (TryChargeAnyBatteryItem(_scanItemsScratch[i], rec.StoredEnergyWh, out float delta, pPos) && delta > 0.001f)
                {
                    rec.StoredEnergyWh = Mathf.Max(0f, rec.StoredEnergyWh - delta);
                    totalCharged += delta;
                    chargedItems++;
                }
            }

            if (chargedItems > 0 && totalCharged > 0.001f)
            {
                IndustryPersistence.Dirty = true;
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"已使用储能柜为 {chargedItems} 件便携储能块/电池装备充满 +{FormatEnergyWh(totalCharged)}！",
                    $"Fast-charged {chargedItems} item(s) +{FormatEnergyWh(totalCharged)} from Storage!"), true);
            }
            else
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("背包与身上暂无未满电的储能块或带电装备。", "All portable cells and battery gear are already full."), false);
            }
        }

        internal static void FastChargeNearbyRvFromStorage(TerrainObject storageObj, MachineStateRecord rec)
        {
            var player = GameController.instance?.playerCharacter;
            if (player == null || storageObj == null || rec == null) return;
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(storageObj)) return;
            if (!IndustryCrossoverBridge.IsZedRvPresent()) return;

            if (rec.StoredEnergyWh <= 0.05f)
            {
                ZedIndustryPlugin.ShowToast(IndustryL10n.L("储能柜当前无余电！", "Storage unit has no stored charge!"), false);
                return;
            }

            int z = storageObj.objectData != null ? storageObj.objectData.zLayer : 0;
            if (IndustryCrossoverBridge.TryFastChargeNearbyRv(storageObj.transform.position, z, rec.StoredEnergyWh,
                out float transferredWh, out float newRvWh, out float maxRvWh, 16f) && transferredWh > 0.001f)
            {
                rec.StoredEnergyWh = Mathf.Max(0f, rec.StoredEnergyWh - transferredWh);
                IndustryPersistence.Dirty = true;
                ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                    $"储能柜已为附近房车直充 +{FormatEnergyWh(transferredWh)}（当前 {newRvWh:F0}/{maxRvWh:F0} Wh）！",
                    $"Storage fast-charged nearby RV +{FormatEnergyWh(transferredWh)} ({newRvWh:F0}/{maxRvWh:F0} Wh)!"), true);
                return;
            }
            ZedIndustryPlugin.ShowToast(IndustryL10n.L("16m 内未发现未满电的房车。", "No uncharged RV found within 16m."), false);
        }

        // =========================================================================
        // BasicItemUI + ButtonsPanel Backpack Context Menu Hooks
        // =========================================================================

        private static void CleanupInjectedMenuButtons()
        {
            try
            {
                if (_injectedBagBtnGo != null) UnityEngine.Object.Destroy(_injectedBagBtnGo);
            }
            catch { }
            try
            {
                if (_injectedRvBtnGo != null) UnityEngine.Object.Destroy(_injectedRvBtnGo);
            }
            catch { }
            _injectedBagBtnGo = null;
            _injectedRvBtnGo = null;
        }

        internal static void NotifyBeforeShowItemOptions(BasicItemUI ui)
        {
            _activeMenuItemUI = ui != null && IsPortableCellItem(ui.itemdata) ? ui : null;
        }

        internal static void OnBeforeButtonsPanelShowButtons(Il2CppSystem.Collections.Generic.List<Button> buttonList)
        {
            CleanupInjectedMenuButtons();
            if (_activeMenuItemUI == null || !IsPortableCellItem(_activeMenuItemUI.itemdata)) return;
            if (buttonList == null || buttonList.Count == 0) return;

            var cellItem = _activeMenuItemUI.itemdata;
            Button templateBtn = null;
            bool danger = false;
            for (int i = 0; i < buttonList.Count; i++)
            {
                var b = buttonList[i];
                if (b == null || !b.interactable) continue;
                var t = b.GetComponentInChildren<Text>(true);
                string txt = t != null ? (t.text ?? "").Trim() : "";
                if (txt.Length == 0 || txt.Contains("---") || txt.Contains("丢弃") || txt.Contains("丟棄") ||
                    txt.Contains("Drop") || txt.Contains("拆") || txt.Contains("Disassemble"))
                    continue;
                templateBtn = b;
                break;
            }
            if (templateBtn == null)
            {
                templateBtn = buttonList[0];
                danger = true;
            }
            if (templateBtn == null) return;

            Button CloneMenuButton(string goName, string labelText, Color textColor, Action onClickAction)
            {
                try
                {
                    var btnGo = UnityEngine.Object.Instantiate(templateBtn.gameObject, templateBtn.transform.parent);
                    btnGo.name = goName;
                    btnGo.hideFlags = HideFlags.HideAndDontSave;
                    btnGo.SetActive(true);
                    var btn = btnGo.GetComponent<Button>();
                    if (btn == null)
                    {
                        UnityEngine.Object.Destroy(btnGo);
                        return null;
                    }
                    btn.interactable = true;
                    if (danger)
                    {
                        var img = btn.GetComponent<Image>();
                        if (img != null) img.color = Color.white;
                        var cb = btn.colors;
                        cb.normalColor = Color.white;
                        cb.highlightedColor = new Color(0.85f, 1.0f, 0.90f, 1f);
                        cb.pressedColor = new Color(0.55f, 0.88f, 0.68f, 1f);
                        cb.selectedColor = Color.white;
                        cb.colorMultiplier = 1f;
                        btn.colors = cb;
                    }
                    var label = btnGo.GetComponentInChildren<Text>(true);
                    if (label != null)
                    {
                        label.text = labelText;
                        label.color = textColor;
                    }
                    btn.onClick = new Button.ButtonClickedEvent();
                    Action wrapped = () =>
                    {
                        onClickAction();
                        try { ButtonsPanel._instance?.ClosePanel(); } catch { }
                    };
                    btn.onClick.AddListener(DelegateSupport.ConvertDelegate<UnityEngine.Events.UnityAction>(wrapped));
                    return btn;
                }
                catch { return null; }
            }

            var bagBtn = CloneMenuButton(
                "ZIND_CellFastChargeBagBtn",
                IndustryL10n.L("一键快充背包装备与电池", "Fast-Charge Bag Gear & Batteries"),
                new Color(0.45f, 0.96f, 0.68f, 1.0f),
                () => FastChargePlayerFromPortableCell(cellItem));

            if (bagBtn != null)
            {
                _injectedBagBtnGo = bagBtn.gameObject;
                buttonList.Insert(0, bagBtn);
            }

            var player = GameController.instance?.playerCharacter;
            if (player != null && IndustryCrossoverBridge.IsZedRvPresent())
            {
                int pz = player.characterData != null ? player.characterData.zLevel : 0;
                if (IndustryCrossoverBridge.HasNearbyRvForCharge(player.transform.position, pz, 14f, out _))
                {
                    var rvBtn = CloneMenuButton(
                        "ZIND_CellFastChargeRvBtn",
                        IndustryL10n.L("给附近房车电瓶快充", "Fast-Charge Nearby RV Battery"),
                        new Color(0.42f, 0.86f, 1.0f, 1.0f),
                        () => FastChargeNearbyRvFromPortableCell(cellItem));
                    if (rvBtn != null)
                    {
                        _injectedRvBtnGo = rvBtn.gameObject;
                        buttonList.Insert(bagBtn != null ? 1 : 0, rvBtn);
                    }
                }
            }
        }

        internal static void OnButtonsPanelClosing()
        {
            CleanupInjectedMenuButtons();
            _activeMenuItemUI = null;
        }

        internal static bool HandleDoubleClickItem(BasicItemUI ui)
        {
            if (ui == null || !IsPortableCellItem(ui.itemdata)) return false;
            FastChargePlayerFromPortableCell(ui.itemdata);
            return true;
        }

        // =========================================================================
        // Cluster Storage Evaluation, Eco-Standby Hysteresis & Conservation Tick
        // =========================================================================

        private static int ResolveClusterKey(TerrainObject obj, bool wirelessCompat)
        {
            if (obj?.objectData == null) return -1;
            if (!wirelessCompat)
                return IndustryConduitSystem.GetPowerNetId(obj);

            // In LegacyWirelessPowerCompat mode, cluster all machines by zLayer cleanly
            return 100000 + obj.objectData.zLayer;
        }

        internal static bool TryGetClusterSummary(int clusterKey, out StorageClusterSummary summary)
        {
            return _clusterSummaries.TryGetValue(clusterKey, out summary);
        }

        internal static bool TryGetMachineClusterSummary(TerrainObject obj, out StorageClusterSummary summary)
        {
            bool wireless = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat;
            int key = ResolveClusterKey(obj, wireless);
            if (key < 0)
            {
                summary = default;
                return false;
            }
            return _clusterSummaries.TryGetValue(key, out summary);
        }

        internal static void EvaluateGridStorageAndEcoStandby(IReadOnlyList<TerrainObject> liveMachines)
        {
            _clusterSummaries.Clear();
            if (liveMachines == null || liveMachines.Count == 0) return;

            bool isAuth = IndustryNetSync.IsAuthority;
            bool wireless = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat;
            bool ecoEnabled = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.AutoSaveFuelWhenStorageFull;

            var clusterLoadW = new Dictionary<int, float>();
            var clusterGens = new Dictionary<int, List<(IndustryMachineDef def, MachineStateRecord rec)>>();
            var clusterAnyEcoWasOn = new Dictionary<int, bool>();

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var m = liveMachines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m)) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var def)) continue;
                var rec = IndustryPersistence.GetOrCreateMachineState(m);
                if (rec == null) continue;

                int cKey = ResolveClusterKey(m, wireless);
                if (cKey < 0)
                {
                    if (isAuth && def.WattageDelta > 0 && rec.StorageEcoStandby)
                    {
                        rec.StorageEcoStandby = false;
                        IndustryPersistence.Dirty = true;
                    }
                    continue;
                }

                if (def.Kind == IndustryMachineKind.EnergyStorage &&
                    TryGetStorageBuildingSpec(def.AttrId, out float maxWh, out float maxRateW))
                {
                    float clampedWh = Mathf.Clamp(rec.StoredEnergyWh, 0f, maxWh);
                    if (isAuth) rec.StoredEnergyWh = clampedWh;
                    _clusterSummaries.TryGetValue(cKey, out var sum);
                    sum.StorageCount++;
                    sum.TotalStoredWh += clampedWh;
                    sum.TotalCapacityWh += maxWh;
                    if (rec.PowerSwitchOn)
                    {
                        if (rec.BatteryMode != MODE_DISCHARGE_ONLY && clampedWh < maxWh - 0.05f)
                            sum.TotalChargePowerW += maxRateW;
                        if (rec.BatteryMode != MODE_CHARGE_ONLY && clampedWh > 0.05f)
                            sum.TotalDischargePowerW += maxRateW;
                    }
                    _clusterSummaries[cKey] = sum;
                }
                else if (def.WattageDelta < 0 && rec.PowerSwitchOn)
                {
                    float demand = Mathf.Abs(def.WattageDelta) * IndustryPowerAndGrid.CalcEffectivePowerMultiplier(rec.UpgradeSpeed, rec.UpgradeEnergy);
                    clusterLoadW.TryGetValue(cKey, out float cur);
                    clusterLoadW[cKey] = cur + demand;
                }
                else if (def.WattageDelta > 0)
                {
                    if (!clusterGens.TryGetValue(cKey, out var glist))
                    {
                        glist = new List<(IndustryMachineDef, MachineStateRecord)>(4);
                        clusterGens[cKey] = glist;
                    }
                    glist.Add((def, rec));
                    if (rec.StorageEcoStandby)
                        clusterAnyEcoWasOn[cKey] = true;
                }
            }

            // Compute hysteresis Eco-Standby per power cluster:
            // Turn ON Eco-Standby when >=95% full AND storage discharge capacity >= load*1.05.
            // Turn OFF Eco-Standby when <80% OR discharge capacity < load*0.98 OR toggle disabled.
            foreach (var kv in clusterGens)
            {
                int cKey = kv.Key;
                var glist = kv.Value;
                bool targetEco = false;

                if (ecoEnabled && _clusterSummaries.TryGetValue(cKey, out var sum) && sum.TotalCapacityWh >= 100f)
                {
                    float fillPct = sum.TotalStoredWh / Mathf.Max(1f, sum.TotalCapacityWh);
                    float load = clusterLoadW.TryGetValue(cKey, out float l) ? l : 0f;
                    bool wasEco = clusterAnyEcoWasOn.TryGetValue(cKey, out bool we) && we;

                    if (wasEco)
                    {
                        targetEco = fillPct >= 0.80f && sum.TotalDischargePowerW >= load * 0.98f;
                    }
                    else
                    {
                        targetEco = fillPct >= 0.95f && sum.TotalDischargePowerW >= load * 1.05f;
                    }

                    sum.EcoStandbyActive = targetEco;
                    _clusterSummaries[cKey] = sum;
                }

                if (isAuth)
                {
                    for (int gi = 0; gi < glist.Count; gi++)
                    {
                        var pair = glist[gi];
                        bool want = targetEco && pair.rec.PowerSwitchOn && IndustryPowerAndGrid.HasGeneratorFuel(pair.def, pair.rec);
                        if (pair.rec.StorageEcoStandby != want)
                        {
                            pair.rec.StorageEcoStandby = want;
                            IndustryPersistence.Dirty = true;
                        }
                    }
                }
            }
        }

        internal static void TickEnergyStorageMachines(IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            _runtimeNetWatts.Clear();
            if (liveMachines == null || liveMachines.Count == 0 || dt <= 0f) return;

            bool wireless = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat;

            var genByCluster = new Dictionary<int, float>();
            var loadByCluster = new Dictionary<int, float>();
            var storagesByCluster = new Dictionary<int, List<(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, float maxWh, float maxRateW)>>();

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var obj = liveMachines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj)) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def)) continue;
                var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                if (rec == null) continue;

                // Drain machine-mounted portable energy cells if currently powering this machine
                if (def.WattageDelta < 0 && def.Kind != IndustryMachineKind.EnergyStorage)
                {
                    var pwr = IndustryPowerAndGrid.GetCachedStatus(obj);
                    if (pwr.UsingPortableCell && pwr.PortableCellSupplyW > 0.05f && HasInstalledCell(rec))
                    {
                        rec.InstalledCellWh = Mathf.Max(0f, rec.InstalledCellWh - (pwr.PortableCellSupplyW * dt / 3600f));
                        IndustryPersistence.Dirty = true;
                    }
                }

                int cKey = ResolveClusterKey(obj, wireless);

                if (def.Kind == IndustryMachineKind.EnergyStorage &&
                    TryGetStorageBuildingSpec(def.AttrId, out float sMaxWh, out float sRateW))
                {
                    // Process internal charge / discharge slots regardless of wire connection (field manual energy hauling!)
                    TickStorageInternalSlots(obj, def, rec, sMaxWh, sRateW, dt);

                    if (cKey >= 0)
                    {
                        if (!storagesByCluster.TryGetValue(cKey, out var list))
                        {
                            list = new List<(TerrainObject, IndustryMachineDef, MachineStateRecord, float, float)>(4);
                            storagesByCluster[cKey] = list;
                        }
                        list.Add((obj, def, rec, sMaxWh, sRateW));
                    }
                    else
                    {
                        float frac = Mathf.Clamp01(rec.StoredEnergyWh / Mathf.Max(1f, sMaxWh));
                        IndustryMachineAnimator.SyncBatteryVisual(obj, def, frac, false, false, rec.PowerSwitchOn);
                        IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, IndustryPowerAndGrid.GetCachedStatus(obj));
                    }
                    continue;
                }

                if (cKey < 0) continue;

                if (def.WattageDelta > 0 && rec.PowerSwitchOn && IndustryPowerAndGrid.IsGeneratorActive(def, rec))
                {
                    genByCluster.TryGetValue(cKey, out float g);
                    genByCluster[cKey] = g + def.WattageDelta;
                }
                else if (def.WattageDelta < 0 && rec.PowerSwitchOn)
                {
                    var pwr = IndustryPowerAndGrid.GetCachedStatus(obj);
                    // Only machines fed by grid/storage draw power from grid/storage (not standalone portable cells)
                    if (!pwr.UsingPortableCell && pwr.SpeedMultiplier > 0.01f && !pwr.UsingCapacitorBuffer)
                    {
                        float d = Mathf.Abs(def.WattageDelta) * IndustryPowerAndGrid.CalcEffectivePowerMultiplier(rec.UpgradeSpeed, rec.UpgradeEnergy) * Mathf.Clamp01(pwr.SpeedMultiplier);
                        loadByCluster.TryGetValue(cKey, out float l);
                        loadByCluster[cKey] = l + d;
                    }
                }
            }

            // Include connected vanilla storage generators/production grids into cluster gen when connected
            var prodNodes = TerrainObject_Production.activeObjects_Production;

            // Energy-conserving charge/discharge settlement per cluster
            foreach (var kv in storagesByCluster)
            {
                int cKey = kv.Key;
                var units = kv.Value;

                float gW = genByCluster.TryGetValue(cKey, out float gv) ? gv : 0f;
                float lW = loadByCluster.TryGetValue(cKey, out float lv) ? lv : 0f;

                // Include connected vanilla generators for clusters that have any vanilla source in EvaluateCablePowerStatus
                if (!wireless && prodNodes != null && gW <= 0.1f && units.Count > 0)
                {
                    float vanillaW = IndustryConduitSystem.GetClusterVanillaSupplyW(cKey);
                    gW += vanillaW;
                }

                float netW = gW - lW;

                if (netW > 0.5f)
                {
                    float totalCapW = 0f;
                    for (int i = 0; i < units.Count; i++)
                    {
                        var u = units[i];
                        if (u.rec.PowerSwitchOn && u.rec.BatteryMode != MODE_DISCHARGE_ONLY && u.rec.StoredEnergyWh < u.maxWh - 0.01f)
                            totalCapW += u.maxRateW;
                    }
                    if (totalCapW > 0.1f)
                    {
                        float absorbTotalW = Mathf.Min(netW, totalCapW);
                        for (int i = 0; i < units.Count; i++)
                        {
                            var u = units[i];
                            if (!u.rec.PowerSwitchOn || u.rec.BatteryMode == MODE_DISCHARGE_ONLY || u.rec.StoredEnergyWh >= u.maxWh - 0.01f)
                                continue;
                            float shareW = absorbTotalW * (u.maxRateW / totalCapW);
                            float addWh = Mathf.Min(u.maxWh - u.rec.StoredEnergyWh, shareW * dt / 3600f);
                            if (addWh > 0f)
                            {
                                u.rec.StoredEnergyWh += addWh;
                                IndustryPersistence.Dirty = true;
                                _runtimeNetWatts[u.rec.MachineKey] = addWh * 3600f / dt;
                            }
                        }
                    }
                }
                else if (netW < -0.5f)
                {
                    float deficitW = -netW;
                    float totalDisW = 0f;
                    for (int i = 0; i < units.Count; i++)
                    {
                        var u = units[i];
                        if (u.rec.PowerSwitchOn && u.rec.BatteryMode != MODE_CHARGE_ONLY && u.rec.StoredEnergyWh > 0.01f)
                            totalDisW += u.maxRateW;
                    }
                    if (totalDisW > 0.1f)
                    {
                        float provideTotalW = Mathf.Min(deficitW, totalDisW);
                        for (int i = 0; i < units.Count; i++)
                        {
                            var u = units[i];
                            if (!u.rec.PowerSwitchOn || u.rec.BatteryMode == MODE_CHARGE_ONLY || u.rec.StoredEnergyWh <= 0.01f)
                                continue;
                            float shareW = provideTotalW * (u.maxRateW / totalDisW);
                            float subWh = Mathf.Min(u.rec.StoredEnergyWh, shareW * dt / 3600f);
                            if (subWh > 0f)
                            {
                                u.rec.StoredEnergyWh = Mathf.Max(0f, u.rec.StoredEnergyWh - subWh);
                                IndustryPersistence.Dirty = true;
                                _runtimeNetWatts[u.rec.MachineKey] = -(subWh * 3600f / dt);
                            }
                        }
                    }
                }

                // Sync LED bar visual & titles for all storage units in this cluster
                for (int i = 0; i < units.Count; i++)
                {
                    var u = units[i];
                    float frac = Mathf.Clamp01(u.rec.StoredEnergyWh / Mathf.Max(1f, u.maxWh));
                    float rnW = GetRuntimeNetWatts(u.rec);
                    IndustryMachineAnimator.SyncBatteryVisual(u.obj, u.def, frac, rnW > 5f, rnW < -5f, u.rec.PowerSwitchOn);
                    IndustryMachineRuntime.RefreshMachineInventoryTitles(u.obj, u.def, u.rec, IndustryPowerAndGrid.GetCachedStatus(u.obj));
                }
            }
        }

        private static void TickStorageInternalSlots(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, float maxWh, float maxRateW, float dt)
        {
            if (!rec.PowerSwitchOn) return;
            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);   // Charge Slot
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec); // Discharge Slot
            Vector2 dropPos = obj.transform.position;

            // 1. Charge slot: transfer StoredEnergyWh -> inserted items
            if (inInv?.itemList != null && rec.StoredEnergyWh > 0.01f)
            {
                float slotBudgetWh = Mathf.Min(rec.StoredEnergyWh, maxRateW * dt / 3600f);
                float spent = 0f;
                for (int i = 0; i < inInv.itemList.Count && slotBudgetWh > 0.005f; i++)
                {
                    var it = inInv.itemList[i];
                    if (it == null) continue;
                    if (TryChargeAnyBatteryItem(it, slotBudgetWh, out float delta, dropPos) && delta > 0.001f)
                    {
                        slotBudgetWh -= delta;
                        spent += delta;
                    }
                }
                if (spent > 0.001f)
                {
                    rec.StoredEnergyWh = Mathf.Max(0f, rec.StoredEnergyWh - spent);
                    IndustryPersistence.Dirty = true;
                }
            }

            // 2. Discharge slot: transfer inserted cells/batteries -> StoredEnergyWh
            float roomWh = Mathf.Max(0f, maxWh - rec.StoredEnergyWh);
            if (outInv?.itemList != null && roomWh > 0.01f)
            {
                float drainBudgetWh = Mathf.Min(roomWh, maxRateW * dt / 3600f);
                float gained = 0f;
                for (int i = 0; i < outInv.itemList.Count && drainBudgetWh > 0.005f; i++)
                {
                    var it = outInv.itemList[i];
                    if (it == null) continue;
                    if (TryDrainAnyBatteryItem(it, drainBudgetWh, out float delta) && delta > 0.001f)
                    {
                        drainBudgetWh -= delta;
                        gained += delta;
                    }
                }
                if (gained > 0.001f)
                {
                    rec.StoredEnergyWh = Mathf.Min(maxWh, rec.StoredEnergyWh + gained);
                    IndustryPersistence.Dirty = true;
                }
            }
        }
    }
}
