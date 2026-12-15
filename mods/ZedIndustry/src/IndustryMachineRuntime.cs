using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedIndustry
{
    internal sealed class MachineRecipeEntry
    {
        public int MachineAttrId;
        public string Key;
        public string LabelZh;
        public string LabelEn;
        public float DurationSec;
        public bool RequiresWater;
        public float WaterCostMl;
        public (int itemId, int count)[] Inputs;
        public (int itemId, int count)[] Outputs;

        internal string GetDisplayLabel() => IndustryL10n.Pick(LabelZh, LabelEn);
    }

    internal static class IndustryMachineRuntime
    {
        internal const string BUILT_PROP_TAG = "zind_built";

        private static readonly List<MachineRecipeEntry> _allRecipes = new List<MachineRecipeEntry>(64);
        private static readonly Dictionary<int, List<MachineRecipeEntry>> _byMachine = new Dictionary<int, List<MachineRecipeEntry>>();
        private static readonly Dictionary<string, MachineRecipeEntry> _byKey = new Dictionary<string, MachineRecipeEntry>(StringComparer.Ordinal);
        private static readonly Dictionary<IntPtr, int> _inputInvMachineAttrMap = new Dictionary<IntPtr, int>();
        private static readonly Dictionary<IntPtr, TerrainObject> _invToOwnerMachine = new Dictionary<IntPtr, TerrainObject>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _openActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _dismantleActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>();
        private static bool _recipesInit;

        internal static void ResetSession()
        {
            _recipesInit = false;
            _allRecipes.Clear();
            _byMachine.Clear();
            _byKey.Clear();
            _inputInvMachineAttrMap.Clear();
            _invToOwnerMachine.Clear();
            _openActions.Clear();
            _dismantleActions.Clear();
        }

        internal static void MarkMachineChunkDirty(TerrainObject obj)
        {
            if (obj == null) return;
            try
            {
                if (obj.currentChunkData != null)
                {
                    obj.currentChunkData.pendingSaveFlag = true;
                    return;
                }
                var mc = MapController.instance;
                if (mc != null && obj.transform != null)
                {
                    var bc = mc.GetChunkByCoordinate(mc.GetChunkCoordinateByPosition(obj.transform.position));
                    if (bc?.chunkData != null) bc.chunkData.pendingSaveFlag = true;
                }
            }
            catch { }
        }

        private static void MarkInventoryOwnerChunkDirty(InventoryData inv)
        {
            if (inv == null || inv.Pointer == IntPtr.Zero) return;
            if (_invToOwnerMachine.TryGetValue(inv.Pointer, out var owner) && owner != null)
                MarkMachineChunkDirty(owner);
        }

        internal static void RegisterMachineInputInventory(InventoryData inv, int machineAttrId)
        {
            if (inv == null || inv.Pointer == IntPtr.Zero || machineAttrId <= 0) return;
            _inputInvMachineAttrMap[inv.Pointer] = machineAttrId;
        }

        internal static bool TryGetMachineAttrForInputInventory(InventoryData inv, out int machineAttrId)
        {
            machineAttrId = -1;
            if (inv == null || inv.Pointer == IntPtr.Zero) return false;
            return _inputInvMachineAttrMap.TryGetValue(inv.Pointer, out machineAttrId);
        }

        internal static bool IsAcceptedInputItemForMachine(int machineAttrId, int itemId, ItemAttr attr)
        {
            if (itemId < 0) return false; // Wood log itemId == 0 is valid!
            if (!IndustryCatalog.MachinesById.TryGetValue(machineAttrId, out var def)) return false;

            if (def.Kind == IndustryMachineKind.LogisticsHub)
                return true;

            if (def.Kind == IndustryMachineKind.EnergyStorage)
                return IndustryEnergyStorageSystem.IsBatterySlotAcceptedItem(null, itemId, attr);

            if (def.Kind == IndustryMachineKind.TurretLoader)
                return attr != null && attr.itemType == ItemType.Ammo;

            if (def.Kind == IndustryMachineKind.AutoAmmoPress)
            {
                return itemId == IndustryCatalog.IdOf(IndustryCatalog.G_PART_BRASS_STRIP) ||
                       itemId == IndustryCatalog.IdOf(IndustryCatalog.G_CHEM_POWDER) ||
                       itemId == IndustryCatalog.IdOf(IndustryCatalog.G_PART_WC_CORE) ||
                       itemId == 7 ||
                       IndustryAutomationEngine.IsKnownAmmoShellId(itemId);
            }

            if (def.Kind == IndustryMachineKind.AutoFarm)
            {
                try
                {
                    var cm = CropManager.instance;
                    if (cm != null && cm.IsCropSeed(itemId)) return true;
                }
                catch { }
                return false;
            }

            if (def.Kind == IndustryMachineKind.Hydroponic)
            {
                if (itemId == 0 || itemId == IndustryAutomationEngine.ResolveRottenMeatId())
                    return true;
                try
                {
                    var cm = CropManager.instance;
                    if (cm != null && cm.IsCropSeed(itemId)) return true;
                }
                catch { }
                return false;
            }

            var recipes = GetRecipesForMachine(machineAttrId);
            for (int i = 0; i < recipes.Count; i++)
            {
                var reqs = recipes[i].Inputs;
                if (reqs == null) continue;
                for (int k = 0; k < reqs.Length; k++)
                {
                    if (reqs[k].itemId == itemId)
                        return true;
                }
            }
            return false;
        }

        internal static void RemoveCachedDelegates(TerrainObject obj)
        {
            if (obj == null) return;
            _openActions.Remove(obj.Pointer);
            _dismantleActions.Remove(obj.Pointer);
        }

        internal static void MarkMachineBuilt(TerrainObject obj)
        {
            if (obj?.objectData == null) return;
            try
            {
                if (!string.Equals(obj.objectData.GetProperty(0), BUILT_PROP_TAG, StringComparison.Ordinal))
                {
                    obj.objectData.SetProperty(0, BUILT_PROP_TAG);
                    MarkMachineChunkDirty(obj);
                }
            }
            catch { }
        }

        internal static bool IsMachineBuiltAndReady(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || obj.gameObject == null) return false;
            if (!obj.gameObject.activeInHierarchy || !obj.isInUse) return false;
            if (!IndustryCatalog.IsIndustryMachineId(obj.objectData.objectAttrId)) return false;
            if (obj.isDestroyed || obj.destroyedFlag || obj.isNetUnplacedBlueprint) return false;
            if (obj.isLifted || obj.IsLifted) return false;
            if (obj.objectData.craftFinishFlag || obj.IsBuildFinishApplied) return true;
            try
            {
                if (string.Equals(obj.objectData.GetProperty(0), BUILT_PROP_TAG, StringComparison.Ordinal))
                    return true;
            }
            catch { }
            return false;
        }

        internal static bool MachineUsesSingleOutputSlot(IndustryMachineDef def)
        {
            if (def == null) return false;
            return def.Kind == IndustryMachineKind.DeepExcavator ||
                   def.Kind == IndustryMachineKind.WaterPump ||
                   def.Kind == IndustryMachineKind.RvDock;
        }

        internal static bool MachineHasInputSlot(IndustryMachineDef def)
        {
            if (def == null) return false;
            return !MachineUsesSingleOutputSlot(def) &&
                   def.Kind != IndustryMachineKind.ArsenalCnc &&
                   def.Kind != IndustryMachineKind.MasterConsole;
        }

        internal static bool MachineHasOutputSlot(IndustryMachineDef def)
        {
            if (def == null) return false;
            return def.Kind != IndustryMachineKind.Generator &&
                   def.Kind != IndustryMachineKind.ArsenalCnc &&
                   def.Kind != IndustryMachineKind.MasterConsole;
        }

        internal static InventoryData GetMachineInputInventory(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec)
        {
            if (obj?.objectData == null || def == null || !MachineHasInputSlot(def)) return null;
            var od = obj.objectData;
            int targetW = 20;
            int targetH = def.Kind == IndustryMachineKind.Generator ? 10 : 12;
            bool needInit = od.inventoryData == null || od.inventoryData.itemList == null || od.inventoryData.inventorySizeX <= 0;
            var inv = needInit ? new InventoryData() : od.inventoryData;
            if (needInit)
            {
                inv.inventorySizeX = targetW;
                inv.inventorySizeY = targetH;
                inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                inv.isPlayerInventory = false;
                inv.canHoldLiqiud = true;
                inv.disableStack = false;
                od.inventoryData = inv;
                MarkMachineChunkDirty(obj);
            }
            else if (inv.inventorySizeX < targetW || inv.inventorySizeY < targetH)
            {
                inv.inventorySizeX = Math.Max(inv.inventorySizeX, targetW);
                inv.inventorySizeY = Math.Max(inv.inventorySizeY, targetH);
                try { inv.SetOccupyDataDirty(); } catch { }
                MarkMachineChunkDirty(obj);
            }
            if (string.IsNullOrEmpty(inv.inventoryTitleName))
            {
                inv.inventoryTitleName = def.Kind == IndustryMachineKind.Generator
                    ? IndustryL10n.L("燃料栏", "Fuel")
                    : (def.Kind == IndustryMachineKind.TurretLoader ? IndustryL10n.L("供弹栏", "Ammo") : IndustryL10n.L("原料栏", "Input"));
            }
            RegisterMachineInputInventory(inv, def.AttrId);
            if (inv.Pointer != IntPtr.Zero) _invToOwnerMachine[inv.Pointer] = obj;
            try { inv.EnsureOccupyData(); } catch { }

            if (rec != null && rec.Inputs != null && rec.Inputs.Count > 0)
            {
                MigrateStackListIntoInventory(rec.Inputs, inv, obj.transform.position);
            }
            return inv;
        }

        internal static InventoryData GetMachineOutputInventory(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec)
        {
            if (obj?.objectData == null || def == null || !MachineHasOutputSlot(def)) return null;
            var od = obj.objectData;
            int targetW = 20;
            int targetH = 12;
            bool singleAsOutput = MachineUsesSingleOutputSlot(def);
            var inv = singleAsOutput ? od.inventoryData : od.inventoryData2;
            bool needInit = inv == null || inv.itemList == null || inv.inventorySizeX <= 0;
            if (needInit)
            {
                inv = new InventoryData();
                inv.inventorySizeX = targetW;
                inv.inventorySizeY = targetH;
                inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                inv.isPlayerInventory = false;
                inv.canHoldLiqiud = true;
                inv.disableStack = false;
                if (singleAsOutput) od.inventoryData = inv;
                else od.inventoryData2 = inv;
                MarkMachineChunkDirty(obj);
            }
            else if (inv.inventorySizeX < targetW || inv.inventorySizeY < targetH)
            {
                inv.inventorySizeX = Math.Max(inv.inventorySizeX, targetW);
                inv.inventorySizeY = Math.Max(inv.inventorySizeY, targetH);
                try { inv.SetOccupyDataDirty(); } catch { }
                MarkMachineChunkDirty(obj);
            }
            if (string.IsNullOrEmpty(inv.inventoryTitleName))
            {
                inv.inventoryTitleName = def.Kind == IndustryMachineKind.TurretLoader
                    ? IndustryL10n.L("回收栏", "Shells")
                    : IndustryL10n.L("产出栏", "Output");
            }
            if (inv.Pointer != IntPtr.Zero) _invToOwnerMachine[inv.Pointer] = obj;
            try { inv.EnsureOccupyData(); } catch { }

            if (rec != null && rec.Outputs != null && rec.Outputs.Count > 0)
            {
                MigrateStackListIntoInventory(rec.Outputs, inv, obj.transform.position);
            }
            return inv;
        }

        private static void MigrateStackListIntoInventory(List<IndustryItemStackRecord> legacy, InventoryData targetInv, Vector2 fallbackPos)
        {
            if (legacy == null || legacy.Count == 0 || targetInv == null) return;
            for (int i = legacy.Count - 1; i >= 0; i--)
            {
                var st = legacy[i];
                if (st != null && st.ItemId >= 0 && st.Count > 0)
                {
                    int added = AddItemToInventory(targetInv, st.ItemId, st.Count, allowOverflowDrop: true, fallbackPos);
                    if (added > 0) IndustryPersistence.Dirty = true;
                }
                legacy.RemoveAt(i);
            }
            IndustryPersistence.Dirty = true;
        }

        internal static int CountItemInInventory(InventoryData inv, int itemId)
        {
            if (inv?.itemList == null || itemId < 0) return 0; // Wood ID 0 is valid!
            int sum = 0;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && it.itemId == itemId)
                    sum += Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
            }
            return sum;
        }

        internal static bool ConsumeItemFromInventory(InventoryData inv, int itemId, int count)
        {
            if (inv?.itemList == null || itemId < 0 || count <= 0) return false;
            if (CountItemInInventory(inv, itemId) < count) return false;

            int need = count;
            for (int i = inv.itemList.Count - 1; i >= 0 && need > 0; i--)
            {
                var it = inv.itemList[i];
                if (it == null || it.itemId != itemId) continue;
                int have = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                if (have <= need)
                {
                    need -= have;
                    inv.RemoveItem(it, true);
                }
                else
                {
                    it.itemNumberFloat = have - need;
                    need = 0;
                    try { inv.NotifyDataChanged(true, it, false); } catch { }
                }
            }
            RefreshLiveInventoryPanelIfShowing(inv);
            MarkInventoryOwnerChunkDirty(inv);
            return need == 0;
        }

        internal static int AddItemToInventory(InventoryData inv, int itemId, int count, bool allowOverflowDrop, Vector2 fallbackDropPos)
        {
            if (itemId < 0 || count <= 0) return 0; // Wood ID 0 valid!
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(itemId) : null;
            if (im == null || attr == null) return 0;

            int maxStack = Math.Max(1, attr.stackNumber);
            int rem = count;
            int added = 0;

            while (rem > 0 && inv != null)
            {
                int batch = Math.Min(rem, maxStack);
                var data = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                data.itemId = itemId;
                data.itemNumberFloat = batch;
                if (inv.TryAddItem(data, true, true))
                {
                    added += batch;
                    rem -= batch;
                }
                else
                {
                    break;
                }
            }

            if (rem > 0 && allowOverflowDrop)
            {
                IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(itemId, rem, fallbackDropPos);
                added += rem;
            }
            if (added > 0 && inv != null)
            {
                RefreshLiveInventoryPanelIfShowing(inv);
                MarkInventoryOwnerChunkDirty(inv);
            }
            return added;
        }

        internal static bool HasSpaceForSingleOutput(InventoryData outInv, int itemId, int count)
        {
            if (outInv == null || itemId < 0 || count <= 0) return true;
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(itemId) : null;
            if (attr == null) return false;

            int maxStack = Math.Max(1, attr.stackNumber);
            int freeInExisting = 0;
            if (outInv.itemList != null)
            {
                for (int i = 0; i < outInv.itemList.Count; i++)
                {
                    var it = outInv.itemList[i];
                    if (it != null && it.itemId == itemId)
                        freeInExisting += Math.Max(0, maxStack - Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat)));
                }
            }
            if (freeInExisting >= count) return true;

            try
            {
                outInv.EnsureOccupyData();
                int fw = Math.Max(1, attr.itemSize.x);
                int fh = Math.Max(1, attr.itemSize.y);
                for (int y = 0; y <= outInv.inventorySizeY - fh; y++)
                {
                    for (int x = 0; x <= outInv.inventorySizeX - fw; x++)
                    {
                        if (outInv.IsOccupyFootprintFree(x, y, fw, fh))
                            return true;
                    }
                }
            }
            catch { return true; }
            return false;
        }

        internal static bool HasSpaceForOutputs(InventoryData outInv, (int itemId, int count)[] outputs)
        {
            if (outInv == null || outputs == null || outputs.Length == 0) return true;
            for (int i = 0; i < outputs.Length; i++)
            {
                if (outputs[i].itemId >= 0 && outputs[i].count > 0 && !HasSpaceForSingleOutput(outInv, outputs[i].itemId, outputs[i].count))
                    return false;
            }
            return true;
        }

        internal static void SyncAndReportVisual(
            TerrainObject obj,
            IndustryMachineDef def,
            MachineStateRecord rec,
            bool isRunning,
            float speedScale,
            MachineGlowState glowState,
            bool forceLiftedCheck = true)
        {
            IndustryMachineAnimator.SyncMachineVisual(obj, def, isRunning, speedScale, glowState, forceLiftedCheck);
            if (IndustryNetSync.IsHost && rec != null)
                IndustryNetSync.ReportHostMachineVisual(obj, rec, isRunning, speedScale, glowState);
        }

        internal static void RefreshLiveInventoryPanelIfShowing(InventoryData inv, bool titleOnly = false)
        {
            if (inv == null) return;
            try
            {
                var mip = MultipleInventoryPanel._instance;
                if (mip == null || mip.gameObject == null || !mip.gameObject.activeInHierarchy || mip.inventoryPanels == null)
                    return;
                for (int i = 0; i < mip.inventoryPanels.Count; i++)
                {
                    var cp = mip.inventoryPanels[i];
                    if (cp != null && cp.inventoryData != null && cp.inventoryData.Pointer == inv.Pointer)
                    {
                        if (titleOnly) cp.RefreshTitle();
                        else { cp.RefreshTitle(); cp.Refresh(); }
                    }
                }
            }
            catch { }
        }

        internal static void RefreshMachineInventoryTitles(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, bool outputFull = false)
        {
            if (obj?.objectData == null || def == null || rec == null) return;
            var inInv = GetMachineInputInventory(obj, def, rec);
            var outInv = GetMachineOutputInventory(obj, def, rec);

            if (inInv != null)
            {
                string status = "";
                if (!rec.PowerSwitchOn)
                    status = IndustryL10n.L("  电源已关", "  Power Off");
                else if (def.Kind == IndustryMachineKind.Generator)
                    status = rec.FuelSec > 0.1f
                        ? (rec.StorageEcoStandby
                            ? IndustryL10n.L($"  [满电省燃料待机] {rec.FuelSec:F0}s", $"  [Eco-Standby] {rec.FuelSec:F0}s")
                            : $"  {IndustryPowerAndGrid.FormatWatts(def.WattageDelta, showSign: true)} {rec.FuelSec:F0}s")
                        : "";
                else if (pwr != null && pwr.SpeedMultiplier <= 0.01f)
                    status = IndustryL10n.L("  没有电力", "  No Power");
                else if (outputFull)
                    status = IndustryL10n.L("  产出已满", "  Output Full");
                else if (rec.Progress > 0.001f)
                {
                    string key = !string.IsNullOrEmpty(rec.ActiveRecipeKey) ? rec.ActiveRecipeKey : rec.SelectedRecipeKey;
                    var rep = GetRecipeByKey(key);
                    string rShort = rep != null ? rep.GetDisplayLabel() : IndustryL10n.L("运行中", "Running");
                    int pIdx = rShort.IndexOf('(');
                    if (pIdx > 0) rShort = rShort.Substring(0, pIdx).Trim();
                    if (rShort.Length > 12) rShort = rShort.Substring(0, 12);
                    status = $"  {rShort} {(rec.Progress * 100f):F0}%";
                }

                string baseTitle = def.Kind == IndustryMachineKind.Generator
                    ? IndustryL10n.L("燃料栏", "Fuel")
                    : (def.Kind == IndustryMachineKind.TurretLoader
                        ? IndustryL10n.L("供弹栏", "Ammo")
                        : (def.Kind == IndustryMachineKind.EnergyStorage
                            ? IndustryL10n.L("充电槽 (放入电池/装备自动充满)", "Charge Bay (Cells & Gear)")
                            : IndustryL10n.L("原料栏", "Input")));
                if (def.Kind == IndustryMachineKind.EnergyStorage &&
                    IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float cMaxWh, out _))
                {
                    float pct = Mathf.Clamp01(rec.StoredEnergyWh / Mathf.Max(1f, cMaxWh)) * 100f;
                    status = $"  {IndustryEnergyStorageSystem.FormatEnergyWh(rec.StoredEnergyWh)} ({pct:F0}%)";
                }
                string next = baseTitle + status;
                if (!string.Equals(inInv.inventoryTitleName, next, StringComparison.Ordinal))
                {
                    inInv.inventoryTitleName = next;
                    RefreshLiveInventoryPanelIfShowing(inInv, titleOnly: true);
                }
            }

            if (outInv != null)
            {
                bool single = MachineUsesSingleOutputSlot(def);
                string baseOut = def.Kind == IndustryMachineKind.TurretLoader
                    ? IndustryL10n.L("回收栏", "Shells")
                    : (def.Kind == IndustryMachineKind.EnergyStorage
                        ? IndustryL10n.L("放电槽 (放入储能块给电网释电)", "Discharge Bay (Cells -> Grid)")
                        : IndustryL10n.L("产出栏", "Output"));
                if (def.Kind == IndustryMachineKind.EnergyStorage && rec != null)
                {
                    baseOut += $"  [{IndustryEnergyStorageSystem.GetBatteryModeLabel(rec.BatteryMode)}]";
                }
                if (def.Kind == IndustryMachineKind.WaterPump)
                    baseOut += $"  {rec.WaterMl:F0}mL";
                else if (def.Kind == IndustryMachineKind.DeepExcavator)
                {
                    var dep = IndustryWorldGen.GetOrCreateDepositAtWorldPos(obj.transform.position);
                    baseOut += dep != null ? IndustryL10n.L($"  矿床 {dep.RemainingReserves}/{dep.TotalReserves}", $"  Vein {dep.RemainingReserves}/{dep.TotalReserves}") : "";
                }

                if (outputFull)
                    baseOut += IndustryL10n.L("  已满", "  Full");
                else if (single && !rec.PowerSwitchOn)
                    baseOut += IndustryL10n.L("  电源已关", "  Power Off");
                else if (single && pwr != null && pwr.SpeedMultiplier <= 0.01f)
                    baseOut += IndustryL10n.L("  没有电力", "  No Power");

                if (!string.Equals(outInv.inventoryTitleName, baseOut, StringComparison.Ordinal))
                {
                    outInv.inventoryTitleName = baseOut;
                    RefreshLiveInventoryPanelIfShowing(outInv, titleOnly: true);
                }
            }
        }

        internal static void EnsureRecipesInitialized()
        {
            if (_recipesInit) return;
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;
            IndustryCatalog.EnsureInitialized();
            _recipesInit = true;

            _allRecipes.Clear();
            _byMachine.Clear();
            _byKey.Clear();

            int idIronOre = IndustryCatalog.ResolveVanillaItem(im, 3, new[] { "铁矿石" }, new[] { "Iron Ore" }, 3);
            int idCopperOre = IndustryCatalog.ResolveVanillaItem(im, 4, new[] { "铜矿石" }, new[] { "Copper Ore" }, 4);
            int idIron = IndustryCatalog.ResolveVanillaItem(im, 8, new[] { "铁块" }, new[] { "Iron" }, 8);
            int idCopper = IndustryCatalog.ResolveVanillaItem(im, 9, new[] { "铜块" }, new[] { "Copper" }, 9);
            int idWire = IndustryCatalog.ResolveVanillaItem(im, 13, new[] { "铜丝" }, new[] { "Copper Wire" }, 13);
            int idPlastic = IndustryCatalog.ResolveVanillaItem(im, 34, new[] { "塑料", "塑胶" }, new[] { "Plastic" }, 34);
            int idSulfur = IndustryCatalog.ResolveVanillaItem(im, 38, new[] { "硫石", "硫磺" }, new[] { "Sulfur" }, 38);
            int idNiter = IndustryCatalog.ResolveVanillaItem(im, 39, new[] { "硝石" }, new[] { "Niter" }, 38);
            int idSalt = IndustryCatalog.ResolveVanillaItem(im, 40, new[] { "盐" }, new[] { "Salt" }, 38);
            int idCharcoal = IndustryCatalog.ResolveVanillaItem(im, 6, new[] { "木炭", "炭" }, new[] { "Charcoal" }, 0);
            int idCotton = IndustryCatalog.ResolveVanillaItem(im, 26, new[] { "棉花", "纤维" }, new[] { "Cotton" }, 10);
            int idRottenMeat = IndustryCatalog.ResolveVanillaItem(im, 205, new[] { "腐肉" }, new[] { "Rotten" }, 204);
            int idFuel = IndustryCatalog.ResolveVanillaItem(im, 210, new[] { "燃油", "汽油" }, new[] { "Gasoline", "Fuel" }, 6);
            int idSpentRod = IndustryCatalog.ResolveVanillaItem(im, 278, new[] { "乏燃料棒", "燃料棒" }, new[] { "Spent Fuel" }, 86);
            int idCleanWater = IndustryCatalog.ResolveVanillaItem(im, 220, new[] { "瓶装净水", "纯净水" }, new[] { "Clean Water" }, 220);

            int G(string guid) => IndustryCatalog.IdOf(guid);

            void R(int machineId, string key, string labelZh, string labelEn, float sec, bool needWater, float waterMl,
                (int id, int cnt)[] ins, (int id, int cnt)[] outs)
            {
                var e = new MachineRecipeEntry
                {
                    MachineAttrId = machineId,
                    Key = key,
                    LabelZh = labelZh,
                    LabelEn = labelEn,
                    DurationSec = sec,
                    RequiresWater = needWater,
                    WaterCostMl = waterMl,
                    Inputs = ins,
                    Outputs = outs,
                };
                _allRecipes.Add(e);
                _byKey[key] = e;
                if (!_byMachine.TryGetValue(machineId, out var list))
                {
                    list = new List<MachineRecipeEntry>();
                    _byMachine[machineId] = list;
                }
                list.Add(e);
            }

            // 889640 Crusher & Washer
            R(IndustryCatalog.M_CRUSHER, "crush_iron", "洗选铁矿 -> 2×纯净铁粉", "Wash Iron Ore -> 2x Iron Dust", 8f, false, 120f,
                new[] { (idIronOre, 1) }, new[] { (G(IndustryCatalog.G_DUST_IRON), 2) });
            R(IndustryCatalog.M_CRUSHER, "crush_copper", "洗选铜矿 -> 2×铜粉+微金砂", "Wash Copper -> 2x Copper+Gold Dust", 8f, false, 120f,
                new[] { (idCopperOre, 1) }, new[] { (G(IndustryCatalog.G_DUST_COPPER), 2), (G(IndustryCatalog.G_DUST_GOLD), 1) });
            R(IndustryCatalog.M_CRUSHER, "crush_bauxite", "洗选铝土矿 -> 2×氧化铝粉", "Wash Bauxite -> 2x Alumina Dust", 8f, false, 120f,
                new[] { (G(IndustryCatalog.G_ORE_BAUXITE), 1) }, new[] { (G(IndustryCatalog.G_DUST_ALUMINUM), 2) });
            R(IndustryCatalog.M_CRUSHER, "crush_lead_zinc", "分离铅锌矿 -> 2铅+2锌+1硫", "Wash Lead-Zinc -> 2Pb+2Zn+1S", 9f, false, 140f,
                new[] { (G(IndustryCatalog.G_ORE_LEAD_ZINC), 1) }, new[] { (G(IndustryCatalog.G_DUST_LEAD), 2), (G(IndustryCatalog.G_DUST_ZINC), 2), (idSulfur, 1) });
            R(IndustryCatalog.M_CRUSHER, "crush_titanium", "洗选钛铁矿 -> 2钛粉+1铁粉", "Wash Rutile -> 2x Ti+1Fe Dust", 10f, false, 160f,
                new[] { (G(IndustryCatalog.G_ORE_TITANIUM), 1) }, new[] { (G(IndustryCatalog.G_DUST_TITANIUM), 2), (G(IndustryCatalog.G_DUST_IRON), 1) });
            R(IndustryCatalog.M_CRUSHER, "crush_tungsten", "洗选钨铬矿 -> 2×仲钨酸铵粉", "Wash Wolframite -> 2x Tungsten Dust", 11f, false, 160f,
                new[] { (G(IndustryCatalog.G_ORE_TUNGSTEN), 1) }, new[] { (G(IndustryCatalog.G_DUST_TUNGSTEN), 2) });
            R(IndustryCatalog.M_CRUSHER, "crush_quartz", "提纯石英砂 -> 2硅粉+微金砂", "Wash Quartz -> 2x Si+Gold Dust", 8f, false, 120f,
                new[] { (G(IndustryCatalog.G_ORE_QUARTZ), 1) }, new[] { (G(IndustryCatalog.G_DUST_SILICON), 2), (G(IndustryCatalog.G_DUST_GOLD), 1) });

            // 889641 Arc Alloy Furnace (Dual alloys first, single-dust refining fallback below)
            R(IndustryCatalog.M_ARC_FURNACE, "arc_duralumin", "合炼·航空硬铝锭 ×2", "Alloy Duralumin Ingot x2", 10f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_ALUMINUM), 2), (G(IndustryCatalog.G_DUST_COPPER), 1) },
                new[] { (G(IndustryCatalog.G_INGOT_DURALUMIN), 2) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_brass", "合炼·军工黄铜锭 ×2", "Alloy Brass Ingot x2", 9f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_COPPER), 2), (G(IndustryCatalog.G_DUST_ZINC), 1) },
                new[] { (G(IndustryCatalog.G_INGOT_BRASS), 2) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_lead_plate", "精炼·高密防辐射铅板 ×2", "Refine Lead Plate x2", 9f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_LEAD), 2) },
                new[] { (G(IndustryCatalog.G_INGOT_LEAD_PLATE), 2) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_spring_steel", "合炼·特种弹簧钢锭 ×2", "Alloy Spring Steel x2", 10f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_IRON), 2), (idCharcoal, 1) },
                new[] { (G(IndustryCatalog.G_INGOT_SPRING_STEEL), 2) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_titanium", "独家合炼·军工钛合金锭 ×1", "Alloy Titanium Ingot x1", 14f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_TITANIUM), 2), (G(IndustryCatalog.G_DUST_ALUMINUM), 1) },
                new[] { (G(IndustryCatalog.G_INGOT_TITANIUM), 1) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_tungsten_carbide", "独家煅烧·碳化钨合金锭 ×1", "Forge Tungsten Carbide x1", 16f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_TUNGSTEN), 2), (idCharcoal, 2) },
                new[] { (G(IndustryCatalog.G_INGOT_WC), 1) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_wafer", "拉晶·单晶硅光学晶圆 ×1", "Pull Silicon Wafer x1", 12f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_SILICON), 2), (G(IndustryCatalog.G_CHEM_ACID), 1) },
                new[] { (G(IndustryCatalog.G_PART_SILICON_WAFER), 1) });
            // Single-dust fallback refining recipes for immediate intuitive smelting!
            R(IndustryCatalog.M_ARC_FURNACE, "arc_smelt_iron", "直炼·铁块 ×1 (单矿粉)", "Smelt Iron Bar x1 (Single Dust)", 6f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_IRON), 1) }, new[] { (idIron, 1) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_smelt_copper", "直炼·铜块 ×1 (单矿粉)", "Smelt Copper Bar x1 (Single Dust)", 6f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_COPPER), 1) }, new[] { (idCopper, 1) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_smelt_aluminum", "单料精炼·航空硬铝锭 ×1", "Refine Duralumin x1 (Al Dust)", 9f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_ALUMINUM), 2) }, new[] { (G(IndustryCatalog.G_INGOT_DURALUMIN), 1) });
            R(IndustryCatalog.M_ARC_FURNACE, "arc_smelt_titanium", "单料精炼·军工钛合金锭 ×1", "Refine Titanium x1 (Ti Dust)", 12f, false, 0f,
                new[] { (G(IndustryCatalog.G_DUST_TITANIUM), 2) }, new[] { (G(IndustryCatalog.G_INGOT_TITANIUM), 1) });

            // 889642 Hydraulic Press & Wire Mill
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_pcb", "压合·军规印刷电路板 ×1", "Press Mil-Spec PCB x1", 11f, false, 0f,
                new[] { (G(IndustryCatalog.G_PART_SILICON_WAFER), 1), (idWire, 2), (G(IndustryCatalog.G_DUST_GOLD), 1), (G(IndustryCatalog.G_CHEM_ACID), 1) },
                new[] { (G(IndustryCatalog.G_PART_PCB), 1) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_hv_cable", "包覆·高导绝缘电缆卷 ×2", "Draw HV Cable Spool x2", 9f, false, 0f,
                new[] { (idCopper, 2), (G(IndustryCatalog.G_CHEM_RUBBER), 2) },
                new[] { (G(IndustryCatalog.G_PART_HV_CABLE), 2) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_gearbox", "精铣·精密合金齿轮组 ×1", "Mill Alloy Gearbox x1", 12f, false, 0f,
                new[] { (G(IndustryCatalog.G_INGOT_SPRING_STEEL), 2), (G(IndustryCatalog.G_INGOT_BRASS), 2) },
                new[] { (G(IndustryCatalog.G_PART_GEARBOX), 1) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_armor_plate", "热压·钛钨复合装甲板 ×1", "Press Armor Plate x1", 16f, false, 0f,
                new[] { (G(IndustryCatalog.G_INGOT_TITANIUM), 2), (G(IndustryCatalog.G_INGOT_WC), 1), (G(IndustryCatalog.G_CHEM_ARAMID), 2) },
                new[] { (G(IndustryCatalog.G_PART_ARMOR_PLATE), 1) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_brass_strip", "连冲·黄铜弹壳冲压带 ×4", "Stamp Brass Strip x4", 7f, false, 0f,
                new[] { (G(IndustryCatalog.G_INGOT_BRASS), 1) },
                new[] { (G(IndustryCatalog.G_PART_BRASS_STRIP), 4) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_wc_core", "压芯·碳化钨穿甲弹芯 ×6", "Press Tungsten AP Core x6", 10f, false, 0f,
                new[] { (G(IndustryCatalog.G_INGOT_WC), 1) },
                new[] { (G(IndustryCatalog.G_PART_WC_CORE), 6) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_loader_belt", "组装·自动供弹导轨 ×1", "Build Auto Loader Belt x1", 11f, false, 0f,
                new[] { (G(IndustryCatalog.G_INGOT_SPRING_STEEL), 2), (G(IndustryCatalog.G_INGOT_BRASS), 1), (G(IndustryCatalog.G_PART_GEARBOX), 1) },
                new[] { (G(IndustryCatalog.G_PART_LOADER_BELT), 1) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_upg_speed", "封装·过载加速芯片 ×1", "Pack Speed Chip x1", 11f, false, 0f,
                new[] { (G(IndustryCatalog.G_PART_PCB), 2), (G(IndustryCatalog.G_PART_SILICON_WAFER), 2), (G(IndustryCatalog.G_DUST_GOLD), 2) },
                new[] { (G(IndustryCatalog.G_PART_UPG_SPEED), 1) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_upg_energy", "封装·电容节能芯片 ×1", "Pack Energy Chip x1", 11f, false, 0f,
                new[] { (G(IndustryCatalog.G_PART_PCB), 2), (G(IndustryCatalog.G_CHEM_RUBBER), 3), (G(IndustryCatalog.G_PART_HV_CABLE), 1) },
                new[] { (G(IndustryCatalog.G_PART_UPG_ENERGY), 1) });
            R(IndustryCatalog.M_HYDRAULIC_PRESS, "press_upg_muffler", "模压·消音扩域模块 ×1", "Mold Muffler Module x1", 11f, false, 0f,
                new[] { (G(IndustryCatalog.G_CHEM_ARAMID), 3), (G(IndustryCatalog.G_CHEM_RUBBER), 3), (G(IndustryCatalog.G_PART_PCB), 1) },
                new[] { (G(IndustryCatalog.G_PART_UPG_MUFFLER), 1) });

            // 889643 Chemical Cracking Tower
            R(IndustryCatalog.M_CHEM_CRACKER, "chem_rubber_fast", "催化硫化·硫化橡胶 ×3", "Vulcanize Rubber x3", 9f, false, 150f,
                new[] { (G(IndustryCatalog.G_RAW_LATEX), 2), (idSulfur, 1) },
                new[] { (G(IndustryCatalog.G_CHEM_RUBBER), 3) });
            R(IndustryCatalog.M_CHEM_CRACKER, "chem_aramid", "聚合纺丝·芳纶纤维 ×2", "Spin Aramid Fiber x2", 11f, false, 150f,
                new[] { (idPlastic, 2), (idFuel, 1), (idNiter, 1) },
                new[] { (G(IndustryCatalog.G_CHEM_ARAMID), 2) });
            R(IndustryCatalog.M_CHEM_CRACKER, "chem_smokeless", "硝化合成·无烟发射药 ×4", "Synthesize Powder x4", 10f, false, 120f,
                new[] { (idCotton, 2), (idNiter, 2), (idSulfur, 1) },
                new[] { (G(IndustryCatalog.G_CHEM_POWDER), 4) });
            R(IndustryCatalog.M_CHEM_CRACKER, "chem_etch_acid", "分馏合成·蚀刻强酸 ×2", "Distill Etching Acid x2", 10f, false, 180f,
                new[] { (idSulfur, 2), (idNiter, 1), (idSalt, 1) },
                new[] { (G(IndustryCatalog.G_CHEM_ACID), 2) });
            R(IndustryCatalog.M_CHEM_CRACKER, "chem_fuel_pellet_ore", "离心提纯·核燃料丸 ×1", "Enrich Fuel Pellet x1", 18f, false, 240f,
                new[] { (G(IndustryCatalog.G_ORE_URANIUM), 4), (G(IndustryCatalog.G_CHEM_ACID), 2) },
                new[] { (G(IndustryCatalog.G_NUC_FUEL_PELLET), 1) });
            R(IndustryCatalog.M_CHEM_CRACKER, "chem_fuel_pellet_spent", "乏燃料再处理 -> 燃料丸 ×2", "Reprocess Spent Fuel -> x2", 18f, false, 240f,
                new[] { (idSpentRod, 1), (G(IndustryCatalog.G_CHEM_ACID), 2) },
                new[] { (G(IndustryCatalog.G_NUC_FUEL_PELLET), 2) });

            // 889650 BIOTECH Bio-Culture Incubator
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_chitin", "培育·活性再生甲壳素 ×2", "Culture Living Chitin x2", 12f, false, 140f,
                new[] { (1050, 1), (1052, 1), (G(IndustryCatalog.G_RAW_SPORE), 1) },
                new[] { (G(IndustryCatalog.G_BIO_CHITIN), 2) });
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_neural", "培育·生物神经导电束 ×2", "Culture Neural Bundle x2", 14f, false, 140f,
                new[] { (1053, 1), (G(IndustryCatalog.G_DUST_GOLD), 1), (G(IndustryCatalog.G_RAW_SPORE), 1) },
                new[] { (G(IndustryCatalog.G_BIO_NEURAL), 2) });
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_acid_enzyme", "催化·噬铁强酸酶 ×2", "Culture Acid Enzyme x2", 12f, false, 140f,
                new[] { (1051, 1), (G(IndustryCatalog.G_CHEM_ACID), 1), (G(IndustryCatalog.G_RAW_SPORE), 1) },
                new[] { (G(IndustryCatalog.G_BIO_ACID_ENZYME), 2) });
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_biolum", "培养·冷光培养液 ×2", "Culture Biolum Fluid x2", 10f, false, 140f,
                new[] { (G(IndustryCatalog.G_RAW_SPORE), 2), (idCleanWater, 1) },
                new[] { (G(IndustryCatalog.G_BIO_BIOLUM), 2) });
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_nem_gland", "精炼·噬铁强酸酶 ×5", "Refine Acid Enzyme x5", 10f, false, 0f,
                new[] { (G(IndustryCatalog.G_BIO_NEMESIS_GLAND), 1) },
                new[] { (G(IndustryCatalog.G_BIO_ACID_ENZYME), 5) });
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_nem_marrow", "提纯·生物神经导电束 ×4", "Refine Neural Bundle x4", 10f, false, 0f,
                new[] { (G(IndustryCatalog.G_BIO_NEMESIS_MARROW), 1) },
                new[] { (G(IndustryCatalog.G_BIO_NEURAL), 4) });
            R(IndustryCatalog.M_BIOTECH_INCUBATOR, "bio_nem_horn", "再生·活性甲壳素 ×5", "Culture Living Chitin x5", 10f, false, 0f,
                new[] { (G(IndustryCatalog.G_BIO_NEMESIS_HORN), 1) },
                new[] { (G(IndustryCatalog.G_BIO_CHITIN), 5) });

            // 889644 Nuclear Reactor Fuel Recipes
            R(IndustryCatalog.M_NUCLEAR_REACTOR, "nuc_burn_pellet", "装填浓缩核燃料丸 (+30.0kW / 1800s)", "Load Fuel Pellet (+30.0kW / 1800s)", 5f, false, 0f,
                new[] { (G(IndustryCatalog.G_NUC_FUEL_PELLET), 1) }, Array.Empty<(int, int)>());
            R(IndustryCatalog.M_NUCLEAR_REACTOR, "nuc_burn_spent", "燃用乏燃料棒 (+30.0kW / 720s)", "Burn Spent Rod (+30.0kW / 720s)", 5f, false, 0f,
                new[] { (idSpentRod, 1) }, Array.Empty<(int, int)>());

            // 889673 Industrial Gas/Fuel Turbine Generator Fuel Recipes
            R(IndustryCatalog.M_TURBINE_GEN, "turb_burn_fuel", "灌注燃油涡轮 (+4000W / 360s)", "Burn Fuel Oil (+4000W / 360s)", 4f, false, 0f,
                new[] { (idFuel, 2) }, Array.Empty<(int, int)>());
            R(IndustryCatalog.M_TURBINE_GEN, "turb_burn_powder", "注入无烟发射燃气 (+4000W / 420s)", "Combust Smokeless Powder (+4000W / 420s)", 4f, false, 0f,
                new[] { (G(IndustryCatalog.G_CHEM_POWDER), 2) }, Array.Empty<(int, int)>());
            R(IndustryCatalog.M_TURBINE_GEN, "turb_burn_latex_coal", "裂解生胶木炭混合气 (+4000W / 300s)", "Crack Latex-Charcoal Gas (+4000W / 300s)", 4f, false, 0f,
                new[] { (G(IndustryCatalog.G_RAW_LATEX), 3), (idCharcoal, 4) }, Array.Empty<(int, int)>());

            // 889651 Biomass Generator Fuel Recipes
            R(IndustryCatalog.M_BIOMASS_GEN, "bio_gen_meat", "投喂腐肉 (+600W + 堆肥+2)", "Burn Rotten Meat (+600W)", 4f, false, 0f,
                new[] { (idRottenMeat, 2) }, Array.Empty<(int, int)>());
            R(IndustryCatalog.M_BIOMASS_GEN, "bio_gen_mutant", "转化突变组织 (+600W + 堆肥+3)", "Burn Mutant Tissue (+600W)", 4f, false, 0f,
                new[] { (1050, 1) }, Array.Empty<(int, int)>());
            R(IndustryCatalog.M_BIOMASS_GEN, "bio_gen_wood", "气化木材 (+600W + 堆肥+1)", "Gasify Wood (+600W)", 4f, false, 0f,
                new[] { (0, 3) }, Array.Empty<(int, int)>()); // Wood ID == 0!
        }

        internal static string FormatRecipeInputsSummary(MachineRecipeEntry rep, InventoryData inInv)
        {
            if (rep == null || rep.Inputs == null || rep.Inputs.Length == 0) return "";
            var sb = new System.Text.StringBuilder(64);
            for (int i = 0; i < rep.Inputs.Length; i++)
            {
                if (i > 0) sb.Append(" + ");
                int reqId = rep.Inputs[i].itemId;
                int reqCnt = rep.Inputs[i].count;
                string nm = IndustryWorldGen.GetItemDisplayName(reqId);
                if (inInv != null)
                {
                    int have = CountItemInInventory(inInv, reqId);
                    string mark = have >= reqCnt ? "" : IndustryL10n.L("(缺)", "(Miss)");
                    sb.Append(nm).Append(' ').Append(have).Append('/').Append(reqCnt).Append(mark);
                }
                else
                {
                    sb.Append(nm).Append('×').Append(reqCnt);
                }
            }
            return sb.ToString();
        }

        internal static string GetMachineHowToUseText(IndustryMachineDef def)
        {
            if (def == null) return "";
            return def.Kind switch
            {
                IndustryMachineKind.HeavyProcess => IndustryL10n.L(
                    "玩法：通电后将原料放进上方【原料栏】（点空槽可直接筛选），自动/按优先配方加工至【产出栏】。",
                    "How-To: Connect power & put ingredients in [Input] (click empty slot to filter); auto-processes into [Output]."),
                IndustryMachineKind.Biotech => IndustryL10n.L(
                    "玩法：通电后在【原料栏】放入变异器官/孢子/水等培养材料，自动产出高阶生化材料至【产出栏】。",
                    "How-To: Connect power & place organs/spores/water in [Input] to culture advanced BIOTECH materials into [Output]."),
                IndustryMachineKind.Generator => IndustryL10n.L(
                    "玩法：向【燃料栏】投入对应燃料并开机，用【工业配置扳手】铺【通用高压输电电缆】将电力送达用电设备（紧贴放也可直连）。",
                    "How-To: Load fuel & switch ON, then lay [Universal Power Cable] with Configurator Wrench to consumers (or abut directly)."),
                IndustryMachineKind.AutoFarm => IndustryL10n.L(
                    "玩法：在【原料栏】放入种子，通电后自动给周边种植盆播种、浇水、施肥并将成熟作物收到【产出栏】。",
                    "How-To: Put seeds in [Input]. Powered station auto-plants, waters, fertilizes nearby pots & collects into [Output]."),
                IndustryMachineKind.WaterPump => IndustryL10n.L(
                    "玩法：通电即可自动抽取地下水（靠水域翻倍），用【加压流体输水管】接通洗矿/化工/农田/水培/房车即可供水。",
                    "How-To: Connect power to pump groundwater (2x near water) and route via [Pressurized Fluid Pipe] to consumers."),
                IndustryMachineKind.Hydroponic => IndustryL10n.L(
                    "玩法：通电供水后选择下方要培育的作物（含原版全农作物、生胶与孢子），并在【原料栏】放入对应种子/木材/腐肉（切换作物重置进度）。",
                    "How-To: Needs power & water. Pick any crop/latex/spore below and supply its seed/wood/meat in [Input] (switching resets progress)."),
                IndustryMachineKind.CoreDrill => IndustryL10n.L(
                    "玩法：通电后点击左下【钻探取样】，15秒钻出密封岩芯样本管，查看当前区块地下总储量。",
                    "How-To: Connect power & click [Start Core Drill] to extract a Core Sample revealing chunk ore reserves."),
                IndustryMachineKind.DeepExcavator => IndustryL10n.L(
                    "玩法：通电后自动按生态群落不断挖掘地下有限矿床，原矿直接进入上方【产出栏】。",
                    "How-To: Connect power to continuously mine the finite underground ore deposit into [Output]."),
                IndustryMachineKind.LogisticsHub => IndustryL10n.L(
                    "玩法：作为传送带与物流管的核心中转桥接站：通电后自动把送入本机的产出转存周边箱子与 AETerminal 智能仓库。",
                    "How-To: Belt/pipe trunk hub: powered unit forwards buffered items into nearby chests & AETerminal storage."),
                IndustryMachineKind.AutoAmmoPress => IndustryL10n.L(
                    "玩法：支持「智能双轨(优先空弹壳+火药复装，缺壳切工业量产) / 仅复装 / 仅工业量产」，可串联炮台装弹器回收弹壳自动闭环。",
                    "How-To: Supports [Smart Dual] (casings+gunpowder first, then brass strip+powder), [Casing Only] & [Industrial Only]; links with Turret Loader."),
                IndustryMachineKind.TurretLoader => IndustryL10n.L(
                    "玩法：将子弹放进【供弹栏】，通电后自动填装周边 8.5~16m 炮台，并将回收弹壳送进【回收栏】。",
                    "How-To: Put ammo in [Ammo]. Powered unit reloads turrets within 8.5-16m and collects casings into [Shells]."),
                IndustryMachineKind.RvDock => IndustryL10n.L(
                    "玩法：停靠房车后自动为其充电补水补粮；车电充足时也可在野外反向为钻机供电。",
                    "How-To: Park your RV nearby to shore-charge batteries & refill water/food, or reverse-power drills in wilds."),
                IndustryMachineKind.MasterConsole => IndustryL10n.L(
                    "玩法：按 [F] 打开全网监控大屏，总览所有机器分布、电网负载、储能总电量与异常报警，支持一键开关全厂与储能满电智能省燃料。",
                    "How-To: Press [F] to open the Network Monitor & Dispatch Console: inspect power, batteries & alerts and toggle machines / Eco-Standby."),
                IndustryMachineKind.EnergyStorage => IndustryL10n.L(
                    "玩法：用【通用高压输电电缆】并网自动吞吐余电与停电补供；左侧[充电槽]放电池或带电装备自动充满，右侧[放电槽]放储能块可为储能站补电；无损拆收自动保电。",
                    "How-To: Connect via HV Cables to store grid surplus & discharge on deficit. Left [Charge Bay] charges gear/cells; right [Discharge Bay] feeds storage. Lossless pack-up keeps charge."),
                _ => "",
            };
        }

        internal static List<MachineRecipeEntry> GetRecipesForMachine(int machineAttrId)
        {
            EnsureRecipesInitialized();
            return _byMachine.TryGetValue(machineAttrId, out var list) ? list : new List<MachineRecipeEntry>();
        }

        internal static MachineRecipeEntry GetRecipeByKey(string key)
        {
            EnsureRecipesInitialized();
            if (string.IsNullOrEmpty(key)) return null;
            if (_byKey.TryGetValue(key, out var e)) return e;
            return IndustryAutomationEngine.TryBuildDynamicAmmoPressRecipeFromKey(key);
        }

        internal static MachineRecipeEntry ResolveActiveRecipe(IndustryMachineDef def, MachineStateRecord rec, InventoryData inInv)
        {
            if (def == null || rec == null) return null;
            var recipes = GetRecipesForMachine(def.AttrId);
            if (recipes.Count == 0) return null;

            if (rec.Progress > 0.001f && !string.IsNullOrEmpty(rec.ActiveRecipeKey))
            {
                var active = GetRecipeByKey(rec.ActiveRecipeKey);
                if (active != null && active.MachineAttrId == def.AttrId)
                    return active;
            }

            if (!string.IsNullOrEmpty(rec.SelectedRecipeKey))
            {
                var pref = GetRecipeByKey(rec.SelectedRecipeKey);
                if (pref != null && pref.MachineAttrId == def.AttrId && HasAllInputsInInv(inInv, pref.Inputs))
                    return pref;
            }

            for (int i = 0; i < recipes.Count; i++)
            {
                if (HasAllInputsInInv(inInv, recipes[i].Inputs))
                    return recipes[i];
            }

            if (!string.IsNullOrEmpty(rec.SelectedRecipeKey))
            {
                var pref = GetRecipeByKey(rec.SelectedRecipeKey);
                if (pref != null && pref.MachineAttrId == def.AttrId)
                    return pref;
            }
            return null;
        }

        internal static void TickHeavyAndGeneratorMachines(IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            EnsureRecipesInitialized();
            if (liveMachines == null) return;

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var obj = liveMachines[i];
                if (obj == null || obj.objectData == null || !obj.isInUse || obj.isDestroyed || obj.destroyedFlag)
                    continue;
                if (obj.isLifted || obj.IsLifted)
                {
                    if (IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var liftedDef))
                        IndustryMachineAnimator.SyncMachineVisual(obj, liftedDef, false, 1f, MachineGlowState.Off, true);
                    continue;
                }
                if (!IsMachineBuiltAndReady(obj))
                {
                    if (IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var bpDef))
                        IndustryMachineAnimator.SyncMachineVisual(obj, bpDef, false, 1f, MachineGlowState.Off, true);
                    continue;
                }

                if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                    continue;

                var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                if (rec == null) continue;

                // Ensure native InventoryData slots exist and migrate any legacy buffers seamlessly
                GetMachineInputInventory(obj, def, rec);
                GetMachineOutputInventory(obj, def, rec);

                if (def.Kind == IndustryMachineKind.Generator)
                {
                    TickGenerator(obj, def, rec, dt);
                    continue;
                }

                if (def.Kind != IndustryMachineKind.HeavyProcess && def.Kind != IndustryMachineKind.Biotech)
                    continue;

                TickProcessor(obj, def, rec, dt);
            }
        }

        internal static float GetGeneratorFuelDurationSec(IndustryMachineDef def, MachineRecipeEntry rep)
        {
            return GetGeneratorFuelDurationByKey(def, rep?.Key);
        }

        internal static float GetGeneratorFuelDurationByKey(IndustryMachineDef def, string recipeKey)
        {
            if (def != null && def.AttrId == IndustryCatalog.M_NUCLEAR_REACTOR)
                return string.Equals(recipeKey, "nuc_burn_pellet", StringComparison.Ordinal) ? 1800f : 720f;
            if (def != null && def.AttrId == IndustryCatalog.M_TURBINE_GEN)
            {
                if (string.Equals(recipeKey, "turb_burn_powder", StringComparison.Ordinal)) return 420f;
                if (string.Equals(recipeKey, "turb_burn_latex_coal", StringComparison.Ordinal)) return 300f;
                return 360f;
            }
            return 240f;
        }

        internal static float GetGeneratorMaxFuelSec(IndustryMachineDef def, MachineStateRecord rec)
        {
            if (rec != null && rec.FuelMaxSec >= 1f && rec.FuelMaxSec >= rec.FuelSec)
                return rec.FuelMaxSec;
            float cur = rec != null ? Mathf.Max(0f, rec.FuelSec) : 0f;
            if (def != null && def.AttrId == IndustryCatalog.M_NUCLEAR_REACTOR)
            {
                if (rec != null && (rec.ActiveRecipeKey == "nuc_burn_pellet" || rec.FuelSec > 720f))
                    return Mathf.Max(1800f, cur);
                return Mathf.Max(720f, cur);
            }
            if (def != null && def.AttrId == IndustryCatalog.M_TURBINE_GEN)
                return Mathf.Max(GetGeneratorFuelDurationByKey(def, rec?.ActiveRecipeKey), cur);
            return Mathf.Max(240f, cur);
        }

        private static void TickGenerator(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, float dt)
        {
            var inInv = GetMachineInputInventory(obj, def, rec);
            if (rec.FuelSec <= 0.1f && rec.PowerSwitchOn && inInv != null)
            {
                var recipes = GetRecipesForMachine(def.AttrId);
                MachineRecipeEntry chosen = null;

                if (!string.IsNullOrEmpty(rec.SelectedRecipeKey))
                {
                    var pref = GetRecipeByKey(rec.SelectedRecipeKey);
                    if (pref != null && pref.MachineAttrId == def.AttrId && TryConsumeInputs(inInv, pref.Inputs))
                        chosen = pref;
                }
                if (chosen == null)
                {
                    for (int r = 0; r < recipes.Count; r++)
                    {
                        var cand = recipes[r];
                        if (TryConsumeInputs(inInv, cand.Inputs))
                        {
                            chosen = cand;
                            break;
                        }
                    }
                }
                if (chosen != null)
                {
                    rec.ActiveRecipeKey = chosen.Key;
                    float burnSec = GetGeneratorFuelDurationSec(def, chosen);
                    rec.FuelSec += burnSec;
                    rec.FuelMaxSec = Mathf.Max(burnSec, rec.FuelSec);
                    if (def.AttrId == IndustryCatalog.M_BIOMASS_GEN)
                        rec.CompostCharges = Math.Min(20, rec.CompostCharges + (chosen.Key == "bio_gen_mutant" ? 3 : 2));
                    MarkMachineChunkDirty(obj);
                    IndustryPersistence.Dirty = true;
                }
                else
                {
                    rec.ActiveRecipeKey = "";
                }
            }

            bool ecoStandby = rec.PowerSwitchOn && rec.StorageEcoStandby && rec.FuelSec > 0.1f;
            bool running = rec.PowerSwitchOn && !ecoStandby && rec.FuelSec > 0.1f;
            if (running)
            {
                if (rec.FuelMaxSec < rec.FuelSec)
                    rec.FuelMaxSec = GetGeneratorMaxFuelSec(def, rec);
                rec.FuelSec = Mathf.Max(0f, rec.FuelSec - dt);
                IndustryPersistence.Dirty = true;
            }
            else if (rec.FuelSec <= 0.1f)
            {
                rec.ActiveRecipeKey = "";
                rec.FuelMaxSec = 0f;
            }
            RefreshMachineInventoryTitles(obj, def, rec, null);
            SyncAndReportVisual(obj, def, rec, running, 1.0f,
                running ? MachineGlowState.RunningGreen : (ecoStandby ? MachineGlowState.RunningGreen : MachineGlowState.Off), true);
        }

        private static void TickProcessor(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, float dt)
        {
            var inInv = GetMachineInputInventory(obj, def, rec);
            var outInv = GetMachineOutputInventory(obj, def, rec);
            var recipe = ResolveActiveRecipe(def, rec, inInv);
            var pwr = IndustryPowerAndGrid.GetCachedStatus(obj);

            if (recipe == null || !rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                if (recipe == null && rec.Progress <= 0.001f) rec.ActiveRecipeKey = "";
                RefreshMachineInventoryTitles(obj, def, rec, pwr);
                SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            bool hasWork = rec.Progress > 0.001f || HasAllInputsInInv(inInv, recipe.Inputs);
            if (!hasWork)
            {
                rec.ActiveRecipeKey = "";
                RefreshMachineInventoryTitles(obj, def, rec, pwr);
                SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            if (!HasSpaceForOutputs(outInv, recipe.Outputs))
            {
                RefreshMachineInventoryTitles(obj, def, rec, pwr, outputFull: true);
                SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.BrownoutYellow, true);
                return;
            }

            if (rec.Progress <= 0.001f)
            {
                if (!TryConsumeInputs(inInv, recipe.Inputs))
                {
                    rec.ActiveRecipeKey = "";
                    RefreshMachineInventoryTitles(obj, def, rec, pwr);
                    SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                    return;
                }
                rec.ActiveRecipeKey = recipe.Key;
                MarkMachineChunkDirty(obj);
            }

            float upgSpeed = IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            float waterBoost = (recipe.WaterCostMl > 0f && rec.WaterMl >= 20f) ? 1.35f : 1.0f;
            float effSpeed = pwr.SpeedMultiplier * upgSpeed * waterBoost;

            if (pwr.UsingCapacitorBuffer)
                rec.CapBufferWh = Mathf.Max(0f, rec.CapBufferWh - (pwr.EffectiveDemandW * dt / 3600f));

            rec.Progress += (dt * effSpeed) / Mathf.Max(1f, recipe.DurationSec);
            if (recipe.WaterCostMl > 0f && rec.WaterMl > 0f)
                rec.WaterMl = Mathf.Max(0f, rec.WaterMl - (recipe.WaterCostMl / Mathf.Max(1f, recipe.DurationSec)) * dt * 0.25f);

            if (rec.Progress >= 1.0f)
            {
                rec.Progress = 0f;
                rec.ActiveRecipeKey = "";
                for (int o = 0; o < recipe.Outputs.Length; o++)
                {
                    if (recipe.Outputs[o].itemId >= 0 && recipe.Outputs[o].count > 0)
                        AddItemToInventory(outInv, recipe.Outputs[o].itemId, recipe.Outputs[o].count, allowOverflowDrop: true, obj.transform.position);
                }
                MarkMachineChunkDirty(obj);
            }
            IndustryPersistence.Dirty = true;

            RefreshMachineInventoryTitles(obj, def, rec, pwr);
            MachineGlowState glow = pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen;
            SyncAndReportVisual(obj, def, rec, true, effSpeed, glow, true);
        }

        internal static bool HasAllInputsInInv(InventoryData inInv, (int itemId, int count)[] reqs)
        {
            if (inInv == null || reqs == null) return false;
            for (int i = 0; i < reqs.Length; i++)
            {
                if (reqs[i].itemId < 0) continue;
                if (CountItemInInventory(inInv, reqs[i].itemId) < reqs[i].count)
                    return false;
            }
            return true;
        }

        internal static bool TryConsumeInputs(InventoryData inInv, (int itemId, int count)[] reqs)
        {
            if (!HasAllInputsInInv(inInv, reqs)) return false;
            for (int i = 0; i < reqs.Length; i++)
            {
                if (reqs[i].itemId >= 0)
                    ConsumeItemFromInventory(inInv, reqs[i].itemId, reqs[i].count);
            }
            return true;
        }

        private static void AppendStackedItemsToBundle(int itemId, int count, List<ItemData> bundle)
        {
            if (itemId < 0 || count <= 0 || bundle == null) return;
            var im = ItemManager.instance;
            var attr = im != null ? im.FindItemAttrById(itemId) : null;
            if (im == null || attr == null) return;

            int maxStack = Math.Max(1, attr.stackNumber);
            int rem = count;
            while (rem > 0)
            {
                int take = Math.Min(rem, maxStack);
                rem -= take;
                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                item.itemId = itemId;
                item.itemNumberFloat = take;
                if (attr.itemType == ItemType.RangedWeapon)
                {
                    try { ItemManager.EnsureRangedWeaponProperties(item); } catch { }
                    float rMax = attr.TryCast<ItemAttr_RangedWeapon>()?.hp ?? 100f;
                    if (item.properties != null && item.properties.Length > 0 && item.properties[0] <= 0.01f)
                        item.properties[0] = rMax;
                    if (item.durability <= 0.01f)
                        item.durability = 100f;
                }
                bundle.Add(item);
            }
        }

        private static void CollectInventoryRefundItems(InventoryData inv, List<ItemData> bundle)
        {
            if (inv?.itemList == null || bundle == null) return;
            for (int i = inv.itemList.Count - 1; i >= 0; i--)
            {
                var it = inv.itemList[i];
                if (it == null || it.itemId < 0) continue;

                var cloned = IndustryEnergyStorageSystem.ClonePreservingItemData(it);
                if (cloned != null)
                    bundle.Add(cloned);
                else
                    AppendStackedItemsToBundle(it.itemId, Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat)), bundle);
                inv.RemoveItem(it, true);
            }
        }

        /// <summary>
        /// Lossless pack-up via Industrial Configurator Wrench (or machine console):
        /// refunds 100% of machine build cost + all installed chips + all input/output buffers!
        /// </summary>
        internal static void LosslessPackUpMachine(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null) return;
            if (!IsMachineBuiltAndReady(obj)) return;

            if (IndustryNetSync.IsClientOnly)
            {
                try
                {
                    if (ZedZone.Net.NetBuildPermission.ClientBlocks(obj, ZedZone.Net.NetBuildPermission.ActionDismantle))
                        return;
                }
                catch { }
                IndustryNetSync.ClientRequestPackMachine(obj);
                return;
            }

            HostExecutePackUpMachine(obj, null);
        }

        internal static void HostExecutePackUpMachine(TerrainObject obj, LiteNetLib.NetPeer requesterPeer)
        {
            if (obj == null || obj.objectData == null) return;
            if (!IsMachineBuiltAndReady(obj)) return;
            if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def)) return;
            var rec = IndustryPersistence.GetOrCreateMachineState(obj);
            Vector2 pos = obj.transform.position;

            if (IndustryMachineUI.CurrentTarget != null && IndustryMachineUI.CurrentTarget.Pointer == obj.Pointer)
                IndustryMachineUI.CloseAllIncludingVanilla();

            var bundle = new List<ItemData>(16);

            // 1. Collect 100% build materials
            var im = ItemManager.instance;
            for (int i = 0; i < def.BuildCost.Length; i++)
            {
                var c = def.BuildCost[i];
                int id = !string.IsNullOrEmpty(c.ModGuid)
                    ? IndustryCatalog.IdOf(c.ModGuid)
                    : IndustryCatalog.ResolveVanillaItem(im, c.VanillaId, c.CnKeys, c.EnKeys, 8);
                if (id >= 0 && c.Count > 0)
                    AppendStackedItemsToBundle(id, c.Count, bundle);
            }

            // 2. Collect native InventoryData contents + any legacy buffers & installed chips
            CollectInventoryRefundItems(obj.objectData.inventoryData, bundle);
            CollectInventoryRefundItems(obj.objectData.inventoryData2, bundle);

            string recKey = rec != null ? rec.MachineKey : IndustryPersistence.GetObjectStableKey(obj);
            if (rec != null)
            {
                if (def.Kind == IndustryMachineKind.EnergyStorage && rec.StoredEnergyWh > 0.5f)
                    IndustryEnergyStorageSystem.StashPackedBatteryCharge(def.AttrId, rec.StoredEnergyWh);

                if (IndustryEnergyStorageSystem.HasInstalledCell(rec))
                {
                    int cid = rec.InstalledCellItemId;
                    float cwh = Mathf.Max(0f, rec.InstalledCellWh);
                    rec.InstalledCellItemId = -1;
                    rec.InstalledCellWh = 0f;
                    var cell = IndustryEnergyStorageSystem.CreatePortableCellItem(cid, cwh);
                    if (cell != null) bundle.Add(cell);
                }

                if (rec.UpgradeSpeed > 0)
                    AppendStackedItemsToBundle(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_SPEED), rec.UpgradeSpeed, bundle);
                if (rec.UpgradeEnergy > 0)
                    AppendStackedItemsToBundle(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_ENERGY), rec.UpgradeEnergy, bundle);
                if (rec.UpgradeMuffler > 0)
                    AppendStackedItemsToBundle(IndustryCatalog.IdOf(IndustryCatalog.G_PART_UPG_MUFFLER), rec.UpgradeMuffler, bundle);

                for (int i = 0; i < rec.Inputs.Count; i++)
                    AppendStackedItemsToBundle(rec.Inputs[i].ItemId, rec.Inputs[i].Count, bundle);
                for (int i = 0; i < rec.Outputs.Count; i++)
                    AppendStackedItemsToBundle(rec.Outputs[i].ItemId, rec.Outputs[i].Count, bundle);

                IndustryPersistence.RemoveMachineState(rec.MachineKey);
            }

            IndustryMachineAnimator.DestroyRig(obj);
            IndustryPowerAndGrid.RemoveWireVisual(obj);
            IndustryAutomationEngine.RemovePipeVisual(obj);
            RemoveCachedDelegates(obj);
            MarkMachineChunkDirty(obj);
            try { InteractManager.instance?.RemoveInteract(obj.gameObject); } catch { }
            if (IndustryNetSync.IsHost)
            {
                try { ZedZone.Net.NetTerrainSync.ReportRemoved(obj); } catch { }
                IndustryNetSync.NotifyMachineRemoved(recKey);
            }
            try { obj.RemoveSilently(); } catch { }
            IndustryPersistence.SaveIfDirtyAsync();

            string msgZh = $"[无损配置扳手] 已全额打包回收【{def.NameZh}】、全部升级芯片与双仓物料！";
            string msgEn = $"[Configurator Wrench] Packed [{def.NameEn}], all chips & buffers losslessly!";
            if (requesterPeer != null)
            {
                IndustryNetSync.HostSendGrantBundle(requesterPeer, bundle, msgZh, msgEn);
            }
            else
            {
                for (int i = 0; i < bundle.Count; i++)
                    IndustryHarvestOverhaul.GivePreparedItemDataToPlayerOrDrop(bundle[i], pos);
                ZedIndustryPlugin.ShowToast(IndustryL10n.Pick(msgZh, msgEn), true);
            }
        }

        private static string GetInteractBtnName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.terrainObjectInteractKey)) return GameConfigs.terrainObjectInteractKey; } catch { }
            try { if (!string.IsNullOrEmpty(GameConfigs.itemInteractKey)) return GameConfigs.itemInteractKey; } catch { }
            return "Interact";
        }

        private static string GetDismantleBtnName()
        {
            try { if (!string.IsNullOrEmpty(GameConfigs.dismantleInteractKey)) return GameConfigs.dismantleInteractKey; } catch { }
            return "DismantleTerrainObject";
        }

        private static InteractManager.InteractDelegate GetOrCreateOpenAction(TerrainObject obj)
        {
            if (!_openActions.TryGetValue(obj.Pointer, out var act) || act == null)
            {
                var captured = obj;
                act = (Action<Il2CppSystem.Object>)(_ => IndustryMachineUI.Open(captured));
                _openActions[obj.Pointer] = act;
            }
            return act;
        }

        private static InteractManager.InteractDelegate GetOrCreateDismantleAction(TerrainObject obj)
        {
            if (!_dismantleActions.TryGetValue(obj.Pointer, out var act) || act == null)
            {
                var captured = obj;
                act = (Action<Il2CppSystem.Object>)(_ => LosslessPackUpMachine(captured));
                _dismantleActions[obj.Pointer] = act;
            }
            return act;
        }

        internal static void EnsureMachineInteractRegistered(TerrainObject obj)
        {
            try
            {
                if (!IsMachineBuiltAndReady(obj))
                    return;
                if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                    return;

                var im = InteractManager.instance;
                if (im == null) return;
                var go = obj.gameObject;

                if (obj.interactSqrRange < 25f) obj.interactSqrRange = 25f;
                if (obj.activeRange < 22f) obj.activeRange = 22f;

                if (!im.HasInteractData(go))
                {
                    try { obj.TryAddDismantleInteract(); } catch { }
                    if (!im.HasInteractData(go))
                    {
                        var iod = new InteractObjectData
                        {
                            interactObject = go,
                            interactType = InteractType.TerrainObject,
                            interactRange = 4.6f,
                            maxPlayerInteractRange = 5.6f,
                            mouseInteractRange = 5.2f,
                            inSightInteractFlag = false,
                            outOfRangeHint = false,
                            interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>(),
                        };
                        string openLabel = IndustryL10n.L($"操作【{def.NameZh}】", $"Operate [{def.NameEn}]");
                        string disLabel = IndustryL10n.L("拆除（无损打包回收）", "Dismantle (Lossless Pack)");
                        iod.interactDataList.Add(new InteractData
                        {
                            interactStr = openLabel,
                            interactButtonName = GetInteractBtnName(),
                            holdingTime = 0f,
                            interactObjectTemp = go,
                            interactAction = GetOrCreateOpenAction(obj),
                        });
                        iod.interactDataList.Add(new InteractData
                        {
                            interactStr = disLabel,
                            interactButtonName = GetDismantleBtnName(),
                            holdingTime = 0.5f,
                            interactObjectTemp = go,
                            interactAction = GetOrCreateDismantleAction(obj),
                        });
                        im.AddInteractObjectData(iod);
                    }
                }
                else
                {
                    string expectedOpen = IndustryL10n.L($"操作【{def.NameZh}】", $"Operate [{def.NameEn}]");
                    string expectedDis = IndustryL10n.L("拆除（无损打包回收）", "Dismantle (Lossless Pack)");
                    var list = im.interactObjectDataList;
                    if (list == null) return;
                    for (int i = 0; i < list.Count; i++)
                    {
                        var iod = list[i];
                        if (iod == null || iod.interactObject == null || iod.interactDataList == null) continue;
                        var iGo = iod.interactObject.TryCast<GameObject>();
                        if (iGo == null || iGo.Pointer != go.Pointer) continue;

                        bool hasOpen = false;
                        bool hasUnformattedDismantle = false;
                        for (int k = 0; k < iod.interactDataList.Count; k++)
                        {
                            var d = iod.interactDataList[k];
                            if (d == null || d.interactStr == null) continue;
                            if (string.Equals(d.interactStr, expectedOpen, StringComparison.Ordinal))
                                hasOpen = true;
                            if ((d.interactStr.IndexOf("拆除", StringComparison.Ordinal) >= 0 ||
                                 d.interactStr.IndexOf("Dismantle", StringComparison.OrdinalIgnoreCase) >= 0) &&
                                !string.Equals(d.interactStr, expectedDis, StringComparison.Ordinal))
                                hasUnformattedDismantle = true;
                        }
                        if (!hasOpen || hasUnformattedDismantle) InjectMachineInteract(iod);
                        break;
                    }
                }
            }
            catch { }
        }

        internal static void InjectMachineInteract(InteractObjectData iod)
        {
            if (iod == null || iod.interactObject == null || iod.interactDataList == null) return;
            var go = iod.interactObject.TryCast<GameObject>();
            if (go == null) return;
            var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
            if (!IsMachineBuiltAndReady(to)) return;
            if (!IndustryCatalog.MachinesById.TryGetValue(to.objectData.objectAttrId, out var def))
                return;

            if (iod.interactRange < 4.6f) iod.interactRange = 4.6f;
            if (iod.maxPlayerInteractRange < 5.6f) iod.maxPlayerInteractRange = 5.6f;
            if (iod.mouseInteractRange < 5.2f) iod.mouseInteractRange = 5.2f;
            iod.inSightInteractFlag = false;
            iod.outOfRangeHint = false;

            var openAct = GetOrCreateOpenAction(to);
            string label = IndustryL10n.L($"操作【{def.NameZh}】", $"Operate [{def.NameEn}]");
            string disLabel = IndustryL10n.L("拆除（无损打包回收）", "Dismantle (Lossless Pack)");
            string btn = GetInteractBtnName();
            bool hasOpen = false;

            for (int i = 0; i < iod.interactDataList.Count; i++)
            {
                var d = iod.interactDataList[i];
                if (d == null) continue;
                string s = d.interactStr ?? "";
                if (s.IndexOf("建造", StringComparison.Ordinal) >= 0 || s.IndexOf("Build", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                if (s.IndexOf("拆除", StringComparison.Ordinal) >= 0 || s.IndexOf("Dismantle", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    d.interactStr = disLabel;
                    continue;
                }
                if (s.IndexOf("操作【", StringComparison.Ordinal) >= 0 || s.IndexOf("Operate [", StringComparison.Ordinal) >= 0)
                {
                    d.interactStr = label;
                    d.interactButtonName = btn;
                    d.holdingTime = 0f;
                    d.interactObjectTemp = go;
                    d.interactAction = openAct;
                    hasOpen = true;
                }
            }

            if (!hasOpen)
            {
                iod.interactDataList.Insert(0, new InteractData
                {
                    interactStr = label,
                    interactButtonName = btn,
                    holdingTime = 0f,
                    interactObjectTemp = go,
                    interactAction = openAct,
                });
            }
        }
    }
}
