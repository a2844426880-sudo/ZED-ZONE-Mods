using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedIndustry
{
    internal sealed class GridPowerStatus
    {
        public bool ConnectedToGrid;
        public float TotalSupplyW;
        public float TotalDemandW;
        public float EffectiveDemandW;
        public float SupplyRatio; // 0..1
        public bool UsingCapacitorBuffer;
        public bool BrownoutYellowLight;
        public float SpeedMultiplier; // 1.0 full, <1.0 brownout soft-throttle, 0.0 paused
        public float NoiseMultiplier;
        public Vector2 NearestSourcePos;
        public bool HasSourceLink;
        public bool UsingPortableCell;
        public float PortableCellSupplyW;
        public float StorageStoredWh;
        public float StorageCapacityWh;
        public float StorageNetW;
        public bool StorageEcoStandby;
        public string StatusSummaryZh;
    }

    internal sealed class NetworkMachineEntry
    {
        public TerrainObject Obj;
        public IndustryMachineDef Def;
        public MachineStateRecord Rec;
        public GridPowerStatus Power;
        public float DistanceM;
        public bool SameLayer;
        public bool InLocalGrid;
        public int IconItemId = -1;
        public string RecipeLabel = "";
        public string StatusText = "";
        public float ProgressFrac;
        public bool IsRunning;
        public bool IsAlert;
    }

    internal sealed class NetworkOverviewSnapshot
    {
        public float LocalGenW;
        public float VanillaGridGenW;
        public float LocalDemandW;
        public int TotalCount;
        public int RunningCount;
        public int IdleCount;
        public int OffCount;
        public int AlertCount;
        public float TotalStorageStoredWh;
        public float TotalStorageCapacityWh;
        public float TotalStorageNetW;
        public int StorageBuildingCount;
        public readonly List<NetworkMachineEntry> Entries = new List<NetworkMachineEntry>(32);
    }

    internal static class IndustryPowerAndGrid
    {
        internal const float GRID_LINK_RADIUS = 18.0f;

        private static readonly float[] SpeedMulTable = { 1.0f, 1.75f, 2.75f, 4.0f, 5.5f };
        private static readonly float[] SpeedPowerMulTable = { 1.0f, 1.9f, 3.6f, 6.8f, 12.0f };
        private static readonly float[] EnergySavingMulTable = { 1.0f, 0.68f, 0.46f, 0.31f, 0.20f };
        private static readonly float[] CapBufferMaxWhTable = { 0f, 300f, 900f, 2000f, 4500f };

        internal static float CalcSpeedMultiplier(int upgradeSpeed)
            => SpeedMulTable[Mathf.Clamp(upgradeSpeed, 0, 4)];

        internal static float CalcSpeedPowerMultiplier(int upgradeSpeed)
            => SpeedPowerMulTable[Mathf.Clamp(upgradeSpeed, 0, 4)];

        internal static float CalcEnergySavingMultiplier(int upgradeEnergy)
            => EnergySavingMulTable[Mathf.Clamp(upgradeEnergy, 0, 4)];

        internal static float CalcEffectivePowerMultiplier(int upgradeSpeed, int upgradeEnergy)
            => CalcSpeedPowerMultiplier(upgradeSpeed) * CalcEnergySavingMultiplier(upgradeEnergy);

        internal static float CalcCapBufferMaxWh(int upgradeEnergy)
            => CapBufferMaxWhTable[Mathf.Clamp(upgradeEnergy, 0, 4)];

        internal static string FormatWatts(float w, bool showSign = false)
        {
            float abs = Mathf.Abs(w);
            string sign = showSign ? (w >= 0f ? "+" : "-") : (w < 0f ? "-" : "");
            if (abs >= 10000f)
                return $"{sign}{(abs / 1000f):F1}kW";
            return $"{sign}{abs:F0}W";
        }

        private static readonly Dictionary<IntPtr, GridPowerStatus> _statusCache = new Dictionary<IntPtr, GridPowerStatus>();

        internal static void ResetSession()
        {
            _statusCache.Clear();
        }

        internal static void RemoveWireVisual(TerrainObject obj)
        {
            if (obj == null) return;
            _statusCache.Remove(obj.Pointer);
        }

        internal static GridPowerStatus GetCachedStatus(TerrainObject obj)
        {
            if (obj == null) return new GridPowerStatus();
            if (_statusCache.TryGetValue(obj.Pointer, out var st) && st != null) return st;
            return new GridPowerStatus
            {
                ConnectedToGrid = false,
                SpeedMultiplier = 0f,
                NoiseMultiplier = 1f,
                StatusSummaryZh = IndustryL10n.L("正在等待电网扫描...", "Scanning power grid..."),
            };
        }

        internal static void RecomputeAllMachines(
            IReadOnlyList<TerrainObject> liveMachines,
            bool forceRefreshWires)
        {
            if (liveMachines == null || liveMachines.Count == 0) return;

            var pm = ProductionManager.instance;
            var prodNodes = TerrainObject_Production.activeObjects_Production;

            IndustryEnergyStorageSystem.EvaluateGridStorageAndEcoStandby(liveMachines);

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var m = liveMachines[i];
                if (m == null || m.objectData == null || !IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var def))
                    continue;
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m))
                {
                    RemoveWireVisual(m);
                    _statusCache.Remove(m.Pointer);
                    continue;
                }
                var rec = IndustryPersistence.GetOrCreateMachineState(m);
                if (rec == null) continue;

                var status = ComputeMachineGridStatus(m, def, rec, liveMachines, pm, prodNodes);
                _statusCache[m.Pointer] = status;

                if (forceRefreshWires)
                    UpdateWireVisual(m, status);
            }
        }

        private static GridPowerStatus ComputeMachineGridStatus(
            TerrainObject host,
            IndustryMachineDef def,
            MachineStateRecord rec,
            IReadOnlyList<TerrainObject> liveMachines,
            ProductionManager pm,
            Il2CppSystem.Collections.Generic.List<TerrainObject_Production> prodNodes)
        {
            if (IndustryPersistence.CurrentStore != null && !IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat)
            {
                if (IndustryConduitSystem.EvaluateCablePowerStatus(host, def, rec, liveMachines, pm, prodNodes, out var cableStatus))
                    return cableStatus;
            }

            Vector2 pos = host.transform.position;
            int z = host.objectData.zLayer;

            float noiseMul = Mathf.Pow(0.68f, Mathf.Clamp(rec.UpgradeMuffler, 0, 4));
            float myBaseDemand = def.WattageDelta < 0
                ? Mathf.Abs(def.WattageDelta) * CalcEffectivePowerMultiplier(rec.UpgradeSpeed, rec.UpgradeEnergy)
                : 0f;

            float supplyW = 0f;
            float demandW = 0f;
            bool linked = false;
            Vector2 nearestSource = Vector2.zero;
            float bestSrcDist = float.MaxValue;

            // 1. ZedIndustry generators & consumers within microgrid radius
            for (int i = 0; i < liveMachines.Count; i++)
            {
                var other = liveMachines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(other)) continue;
                if (other.objectData.zLayer != z) continue;
                if (Vector2.Distance(pos, other.transform.position) > GRID_LINK_RADIUS) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(other.objectData.objectAttrId, out var odef)) continue;

                var orec = IndustryPersistence.GetOrCreateMachineState(other);
                if (orec == null || !orec.PowerSwitchOn) continue;

                if (odef.WattageDelta > 0)
                {
                    if (IsGeneratorActive(odef, orec))
                    {
                        supplyW += odef.WattageDelta;
                        linked = true;
                        float d = Vector2.Distance(pos, other.transform.position);
                        if (d < bestSrcDist && other.Pointer != host.Pointer)
                        {
                            bestSrcDist = d;
                            nearestSource = other.transform.position;
                        }
                    }
                }
                else if (odef.WattageDelta < 0 && (!string.IsNullOrEmpty(orec.ActiveRecipeKey) || !string.IsNullOrEmpty(orec.SelectedRecipeKey) || orec.Progress > 0.001f))
                {
                    demandW += Mathf.Abs(odef.WattageDelta) * CalcEffectivePowerMultiplier(orec.UpgradeSpeed, orec.UpgradeEnergy);
                }
            }

            // 2. Vanilla ElectricGrids (strictly inspecting ProductionData per Pitfall 15.1!)
            if (pm != null && prodNodes != null)
            {
                for (int i = 0; i < prodNodes.Count; i++)
                {
                    var node = prodNodes[i];
                    if (node == null || node.objectData == null || !node.objectData.craftFinishFlag) continue;
                    if (node.objectData.zLayer != z) continue;
                    float d = Vector2.Distance(pos, node.transform.position);
                    if (d > GRID_LINK_RADIUS) continue;

                    var pd = node.objectData.productionData ?? pm.GetProductionDataById(node.objectData.productionObjectId);
                    if (pd == null) continue;

                    float vanillaSupply = EvaluateVanillaGridSupply(pm, node, pd);
                    if (vanillaSupply > 0f)
                    {
                        supplyW += vanillaSupply;
                        linked = true;
                        if (d < bestSrcDist)
                        {
                            bestSrcDist = d;
                            nearestSource = node.transform.position;
                        }
                        break;
                    }
                }
            }

            // 3. ZedRV wilderness reverse power (when ZedRV is present and parked RV has battery near dock/drill)
            float rvPower = IndustryCrossoverBridge.SampleNearbyRvWildernessPower(pos, z, out Vector2 rvPos);
            if (rvPower > 0f)
            {
                supplyW += rvPower;
                linked = true;
                float d = Vector2.Distance(pos, rvPos);
                if (d < bestSrcDist)
                {
                    bestSrcDist = d;
                    nearestSource = rvPos;
                }
            }

            // Generators always evaluate their own output status cleanly
            if (def.WattageDelta > 0)
            {
                bool hasFuel = HasGeneratorFuel(def, rec);
                bool eco = rec.PowerSwitchOn && rec.StorageEcoStandby && hasFuel;
                bool activeGen = rec.PowerSwitchOn && !eco && hasFuel;
                string gSummary;
                if (!rec.PowerSwitchOn)
                    gSummary = IndustryL10n.L("电源开关已手动关闭", "Power Switch Off");
                else if (eco)
                    gSummary = IndustryL10n.L($"满电智能待机（储能 >=95% 自动省燃料）| 负载 {FormatWatts(demandW)}",
                        $"Eco-Standby (Storage >=95%, Fuel Saved) | Load {FormatWatts(demandW)}");
                else if (activeGen)
                    gSummary = IndustryL10n.L($"供电输出中 {FormatWatts(def.WattageDelta, showSign: true)} | 区域总负载 {FormatWatts(demandW)}",
                        $"Generating {FormatWatts(def.WattageDelta, showSign: true)} | Grid Load {FormatWatts(demandW)}");
                else
                    gSummary = IndustryL10n.L("待机/缺少燃料（生物质:腐肉/木 · 涡轮:燃油/发射药 · 核堆:燃料丸）",
                        "Idle / Needs Fuel (Biomass: Meat/Wood · Turbine: Fuel/Powder · Reactor: Pellet)");

                return new GridPowerStatus
                {
                    ConnectedToGrid = activeGen || eco,
                    TotalSupplyW = supplyW,
                    TotalDemandW = demandW,
                    EffectiveDemandW = 0f,
                    SupplyRatio = activeGen ? 1f : 0f,
                    NoiseMultiplier = noiseMul,
                    NearestSourcePos = nearestSource,
                    HasSourceLink = bestSrcDist < float.MaxValue,
                    SpeedMultiplier = activeGen ? 1f : 0f,
                    StorageEcoStandby = eco,
                    StatusSummaryZh = gSummary,
                };
            }

            if (def.Kind == IndustryMachineKind.EnergyStorage &&
                IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float sMaxWh, out float sMaxRateW))
            {
                float storedWh = Mathf.Clamp(rec.StoredEnergyWh, 0f, sMaxWh);
                float pct = Mathf.Clamp01(storedWh / Mathf.Max(1f, sMaxWh)) * 100f;
                float rnW = IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
                string modeLbl = IndustryEnergyStorageSystem.GetBatteryModeLabel(rec.BatteryMode);
                string flowTxt = rnW > 5f
                    ? IndustryL10n.L($"充电 +{FormatWatts(rnW)}", $"Charging +{FormatWatts(rnW)}")
                    : (rnW < -5f
                        ? IndustryL10n.L($"放电 -{FormatWatts(-rnW)}", $"Discharging -{FormatWatts(-rnW)}")
                        : IndustryL10n.L("稳压待机", "Standby"));

                return new GridPowerStatus
                {
                    ConnectedToGrid = linked || rec.PowerSwitchOn,
                    TotalSupplyW = supplyW,
                    TotalDemandW = demandW,
                    EffectiveDemandW = 0f,
                    SupplyRatio = rec.PowerSwitchOn ? 1f : 0f,
                    NoiseMultiplier = 0.08f,
                    NearestSourcePos = nearestSource,
                    HasSourceLink = bestSrcDist < float.MaxValue,
                    SpeedMultiplier = rec.PowerSwitchOn ? 1f : 0f,
                    StorageStoredWh = storedWh,
                    StorageCapacityWh = sMaxWh,
                    StorageNetW = rnW,
                    StatusSummaryZh = !rec.PowerSwitchOn
                        ? IndustryL10n.L($"已关机 | 余电 {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)} ({pct:F0}%)",
                            $"Switched Off | {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)} ({pct:F0}%)")
                        : IndustryL10n.L($"[{modeLbl}] {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(sMaxWh)} ({pct:F0}%) | {flowTxt}",
                            $"[{modeLbl}] {IndustryEnergyStorageSystem.FormatEnergyWh(storedWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(sMaxWh)} ({pct:F0}%) | {flowTxt}"),
                };
            }

            if (!rec.PowerSwitchOn)
            {
                return new GridPowerStatus
                {
                    ConnectedToGrid = linked,
                    TotalSupplyW = supplyW,
                    TotalDemandW = demandW,
                    EffectiveDemandW = myBaseDemand,
                    SupplyRatio = 0f,
                    NoiseMultiplier = noiseMul,
                    NearestSourcePos = nearestSource,
                    HasSourceLink = bestSrcDist < float.MaxValue,
                    SpeedMultiplier = 0f,
                    StatusSummaryZh = IndustryL10n.L("电源开关已手动关闭", "Power Switch Off"),
                };
            }

            if (IndustryEnergyStorageSystem.TryGetMachineClusterSummary(host, out var storageSum) &&
                storageSum.TotalDischargePowerW > 0.5f)
            {
                supplyW += storageSum.TotalDischargePowerW;
                linked = true;
            }

            if (demandW < myBaseDemand) demandW = myBaseDemand;
            float ratio = supplyW <= 0.5f ? 0f : (demandW <= 0.5f ? 1f : Mathf.Clamp01(supplyW / demandW));

            // Recharge internal energy upgrade capacitor buffer during surplus power
            float maxCapWh = CalcCapBufferMaxWh(rec.UpgradeEnergy);
            if (IndustryNetSync.IsAuthority && ratio >= 0.99f && maxCapWh > 0f && rec.CapBufferWh < maxCapWh)
            {
                rec.CapBufferWh = Mathf.Min(maxCapWh, rec.CapBufferWh + Mathf.Max(12f, maxCapWh * 0.025f));
                IndustryPersistence.Dirty = true;
            }

            bool usingCap = false;
            bool usingCell = false;
            float cellSupplyW = 0f;
            bool brownout = false;
            float speedMul;
            string summary;

            if (ratio >= 0.99f)
            {
                speedMul = 1f;
                summary = IndustryL10n.L($"供电正常 ({FormatWatts(supplyW)} / 需{FormatWatts(demandW)})", $"Power OK ({FormatWatts(supplyW)} / {FormatWatts(demandW)})");
            }
            else if (ratio >= 0.12f)
            {
                // Brownout Yellow-Light Soft-Throttle (as documented in ZED_INDUSTRY_PLAN.md!)
                brownout = true;
                speedMul = ratio;
                summary = IndustryL10n.L($"欠压降速 ({FormatWatts(supplyW)}/{FormatWatts(demandW)} · {(ratio * 100f):F0}%)", $"Brownout ({FormatWatts(supplyW)}/{FormatWatts(demandW)} · {(ratio * 100f):F0}%)");
            }
            else if (IndustryEnergyStorageSystem.HasInstalledCell(rec) && rec.InstalledCellWh > 0.01f &&
                     IndustryEnergyStorageSystem.GetInstalledCellMaxRateW(rec) >= myBaseDemand * 0.12f)
            {
                float cellRateW = IndustryEnergyStorageSystem.GetInstalledCellMaxRateW(rec);
                float cellRatio = Mathf.Clamp01(cellRateW / Mathf.Max(1f, myBaseDemand));
                usingCell = true;
                cellSupplyW = Mathf.Min(cellRateW, myBaseDemand);
                speedMul = cellRatio;
                brownout = cellRatio < 0.99f;
                summary = IndustryL10n.L(
                    $"便携储能直供 ({IndustryEnergyStorageSystem.FormatEnergyWh(rec.InstalledCellWh)} · {(cellRatio * 100f):F0}%速度)",
                    $"Portable Cell ({IndustryEnergyStorageSystem.FormatEnergyWh(rec.InstalledCellWh)} · {(cellRatio * 100f):F0}%)");
            }
            else if (rec.CapBufferWh > 1.0f)
            {
                usingCap = true;
                speedMul = 0.85f;
                summary = IndustryL10n.L($"电容缓冲供电 (余{rec.CapBufferWh:F0}Wh)", $"Capacitor Backup ({rec.CapBufferWh:F0}Wh)");
            }
            else
            {
                speedMul = 0f;
                summary = IndustryL10n.L($"未接通充足电源 (邻网{FormatWatts(supplyW)}，需{FormatWatts(myBaseDemand)})", $"No Power ({FormatWatts(supplyW)} avail, need {FormatWatts(myBaseDemand)})");
            }

            return new GridPowerStatus
            {
                ConnectedToGrid = linked || usingCap || usingCell,
                TotalSupplyW = supplyW,
                TotalDemandW = demandW,
                EffectiveDemandW = myBaseDemand,
                SupplyRatio = ratio,
                UsingCapacitorBuffer = usingCap,
                UsingPortableCell = usingCell,
                PortableCellSupplyW = cellSupplyW,
                BrownoutYellowLight = brownout,
                SpeedMultiplier = speedMul,
                NoiseMultiplier = noiseMul,
                NearestSourcePos = nearestSource,
                HasSourceLink = bestSrcDist < float.MaxValue,
                StatusSummaryZh = summary,
            };
        }

        internal static void DistributeSurplusToVanillaStorages(
            IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            var pm = ProductionManager.instance;
            var prodNodes = TerrainObject_Production.activeObjects_Production;
            if (pm == null || prodNodes == null || liveMachines == null) return;

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var m = liveMachines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m)) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var def) || def.WattageDelta <= 0)
                    continue;
                var rec = IndustryPersistence.GetOrCreateMachineState(m);
                if (rec == null || !rec.PowerSwitchOn || !IsGeneratorActive(def, rec)) continue;

                var status = GetCachedStatus(m);
                float surplusW = Mathf.Max(0f, def.WattageDelta - status.TotalDemandW * 0.25f);
                if (surplusW <= 10f) continue;

                Vector2 pos = m.transform.position;
                int z = m.objectData.zLayer;
                bool legacyWireless = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat;
                for (int n = 0; n < prodNodes.Count; n++)
                {
                    var node = prodNodes[n];
                    if (node == null || node.objectData == null || node.objectData.zLayer != z) continue;
                    bool linkedNode = legacyWireless
                        ? Vector2.Distance(pos, node.transform.position) <= GRID_LINK_RADIUS
                        : IndustryConduitSystem.ArePowerConnected(m, node, z);
                    if (!linkedNode) continue;
                    var pd = node.objectData.productionData ?? pm.GetProductionDataById(node.objectData.productionObjectId);
                    if (pd == null) continue;
                    if (pd.productionObjectType == ProductionObjectType.EnergyStorage)
                    {
                        float cap = ProductionManager.storageCapacityWh > 0 ? ProductionManager.storageCapacityWh : 2000f;
                        if (pd.storedWh < cap)
                            pd.storedWh = Mathf.Min(cap, pd.storedWh + (Mathf.Min(surplusW, 6000f) * dt / 3600f) * 8.0f);
                    }
                }
            }
        }

        internal static bool HasGeneratorFuel(IndustryMachineDef def, MachineStateRecord rec)
        {
            if (rec == null) return false;
            return rec.FuelSec > 0.1f;
        }

        internal static bool IsGeneratorActive(IndustryMachineDef def, MachineStateRecord rec)
        {
            if (rec == null || !rec.PowerSwitchOn) return false;
            if (rec.StorageEcoStandby) return false;
            return rec.FuelSec > 0.1f;
        }

        internal static float EvaluateVanillaGridSupplyPublic(ProductionManager pm, TerrainObject_Production node, ProductionData pd)
            => EvaluateVanillaGridSupply(pm, node, pd);

        private static float EvaluateVanillaGridSupply(ProductionManager pm, TerrainObject_Production node, ProductionData pd)
        {
            if (IsVanillaProdDataGenerating(pd)) return 650f;
            if (pm.electricGrids == null) return 0f;

            IntPtr ptr = pd.Pointer;
            for (int g = 0; g < pm.electricGrids.Count; g++)
            {
                var grid = pm.electricGrids[g];
                if (grid == null) continue;
                if (!GridContains(grid, ptr)) continue;

                float total = 0f;
                if (grid.generators != null)
                {
                    for (int k = 0; k < grid.generators.Count; k++)
                    {
                        var gp = grid.generators[k];
                        if (IsVanillaProdDataGenerating(gp))
                            total += gp.productionObjectType == ProductionObjectType.SolarPanel ? 300f : 650f;
                    }
                }
                if (grid.storages != null)
                {
                    for (int k = 0; k < grid.storages.Count; k++)
                    {
                        var sp = grid.storages[k];
                        if (sp != null && !sp.powerSwitchOff && sp.storedWh > 1f) total += 400f;
                    }
                }
                if (total > 0f) return total;
            }
            return 0f;
        }

        private static bool GridContains(ProductionManager.ElectricGrid grid, IntPtr ptr)
        {
            bool Has(Il2CppSystem.Collections.Generic.List<ProductionData> l)
            {
                if (l == null) return false;
                for (int i = 0; i < l.Count; i++)
                    if (l[i] != null && l[i].Pointer == ptr) return true;
                return false;
            }
            return Has(grid.generators) || Has(grid.storages) || Has(grid.consumers) || Has(grid.poles);
        }

        private static bool IsVanillaProdDataGenerating(ProductionData pd)
        {
            if (pd == null || pd.powerSwitchOff) return false;
            if (pd.productionObjectType == ProductionObjectType.StirlingGenerator) return pd.isFurnaceBurning;
            if (pd.productionObjectType == ProductionObjectType.SolarPanel) return pd.solarGenerationWatt > 0.5f;
            if (pd.productionObjectType == ProductionObjectType.EnergyStorage) return pd.storedWh > 1f;
            return pd.powerInputSufficientFloat > 0.5f;
        }

        private static void UpdateWireVisual(TerrainObject host, GridPowerStatus status)
        {
            // Legacy floating auto-wires completely disabled in v1.0.24 in favor of real hand-laid HV Power Cables!
        }

        private static bool HasAnyItemInInvFast(InventoryData inv)
        {
            if (inv?.itemList == null) return false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && it.itemId >= 0 && it.itemNumberFloat > 0.01f) return true;
            }
            return false;
        }

        internal static void SetNetworkMachinesPowerSwitch(TerrainObject consoleObj, bool on, bool onlyConsumers)
        {
            if (IndustryNetSync.IsClientOnly)
            {
                IndustryNetSync.ClientSendNetworkPowerSwitch(consoleObj, on, onlyConsumers);
                return;
            }

            var machines = IndustryManager.GetLiveMachinesSnapshot();
            if (machines == null) return;
            for (int i = 0; i < machines.Count; i++)
            {
                var m = machines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m)) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var def)) continue;
                if (def.Kind == IndustryMachineKind.MasterConsole) continue;
                if (onlyConsumers && def.WattageDelta > 0) continue;
                var rec = IndustryPersistence.GetOrCreateMachineState(m);
                if (rec == null) continue;
                if (rec.PowerSwitchOn != on)
                {
                    rec.PowerSwitchOn = on;
                    IndustryPersistence.Dirty = true;
                    if (IndustryNetSync.IsHost)
                        IndustryNetSync.HostBroadcastSingleMachine(m);
                }
            }
        }

        internal static NetworkOverviewSnapshot BuildNetworkOverview(TerrainObject consoleObj)
        {
            var snap = new NetworkOverviewSnapshot();
            var machines = IndustryManager.GetLiveMachinesSnapshot();
            if (machines == null) return snap;

            Vector2 origin = consoleObj != null && consoleObj.transform != null ? (Vector2)consoleObj.transform.position : Vector2.zero;
            int originZ = consoleObj?.objectData != null ? consoleObj.objectData.zLayer : 0;

            for (int i = 0; i < machines.Count; i++)
            {
                var m = machines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(m)) continue;
                if (!IndustryCatalog.MachinesById.TryGetValue(m.objectData.objectAttrId, out var def)) continue;

                var rec = IndustryPersistence.GetOrCreateMachineState(m);
                if (rec == null) continue;
                var pwr = GetCachedStatus(m);
                Vector2 mPos = m.transform != null ? (Vector2)m.transform.position : Vector2.zero;
                bool sameZ = m.objectData.zLayer == originZ;
                float dist = consoleObj != null ? Vector2.Distance(origin, mPos) : 0f;
                bool legacyWireless = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat;
                bool inGrid = sameZ && (consoleObj == null ||
                    (legacyWireless ? dist <= GRID_LINK_RADIUS : IndustryConduitSystem.ArePowerConnected(consoleObj, m, originZ)));

                var entry = new NetworkMachineEntry
                {
                    Obj = m,
                    Def = def,
                    Rec = rec,
                    Power = pwr,
                    DistanceM = dist,
                    SameLayer = sameZ,
                    InLocalGrid = inGrid,
                };

                snap.TotalCount++;
                if (inGrid)
                {
                    if (def.WattageDelta > 0 && rec.PowerSwitchOn && IsGeneratorActive(def, rec))
                        snap.LocalGenW += def.WattageDelta;
                    else if (def.WattageDelta < 0 && rec.PowerSwitchOn)
                    {
                        snap.LocalDemandW += Mathf.Abs(def.WattageDelta) * CalcEffectivePowerMultiplier(rec.UpgradeSpeed, rec.UpgradeEnergy);
                    }
                    else if (def.Kind == IndustryMachineKind.EnergyStorage &&
                             IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float sMaxWh, out _))
                    {
                        snap.StorageBuildingCount++;
                        snap.TotalStorageStoredWh += Mathf.Clamp(rec.StoredEnergyWh, 0f, sMaxWh);
                        snap.TotalStorageCapacityWh += sMaxWh;
                        snap.TotalStorageNetW += IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
                    }
                }

                if (!rec.PowerSwitchOn)
                {
                    entry.StatusText = IndustryL10n.L("已手动关闭", "Power Off");
                    entry.IsRunning = false;
                    entry.IsAlert = false;
                    snap.OffCount++;
                }
                else if (def.Kind == IndustryMachineKind.EnergyStorage &&
                         IndustryEnergyStorageSystem.TryGetStorageBuildingSpec(def.AttrId, out float eMaxWh, out _))
                {
                    float eWh = Mathf.Clamp(rec.StoredEnergyWh, 0f, eMaxWh);
                    float ePct = Mathf.Clamp01(eWh / Mathf.Max(1f, eMaxWh));
                    float rnW = IndustryEnergyStorageSystem.GetRuntimeNetWatts(rec);
                    entry.ProgressFrac = ePct;
                    entry.IsRunning = rnW > 5f || rnW < -5f;
                    entry.RecipeLabel = IndustryEnergyStorageSystem.GetBatteryModeLabel(rec.BatteryMode);
                    entry.StatusText = IndustryL10n.L(
                        $"余电 {IndustryEnergyStorageSystem.FormatEnergyWh(eWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(eMaxWh)} ({(ePct * 100f):F0}%)",
                        $"{IndustryEnergyStorageSystem.FormatEnergyWh(eWh)}/{IndustryEnergyStorageSystem.FormatEnergyWh(eMaxWh)} ({(ePct * 100f):F0}%)");
                    if (entry.IsRunning) snap.RunningCount++;
                    else snap.IdleCount++;
                }
                else if (def.Kind == IndustryMachineKind.Generator)
                {
                    var activeGenRep = IndustryMachineRuntime.GetRecipeByKey(rec.ActiveRecipeKey)
                        ?? IndustryMachineRuntime.GetRecipeByKey(rec.SelectedRecipeKey);
                    if (activeGenRep != null && activeGenRep.Inputs != null && activeGenRep.Inputs.Length > 0)
                        entry.IconItemId = activeGenRep.Inputs[0].itemId;
                    if (rec.StorageEcoStandby && rec.FuelSec > 0.1f)
                    {
                        float maxF = IndustryMachineRuntime.GetGeneratorMaxFuelSec(def, rec);
                        entry.ProgressFrac = Mathf.Clamp01(maxF > 0.01f ? rec.FuelSec / maxF : 0f);
                        entry.IsRunning = false;
                        entry.RecipeLabel = IndustryL10n.L("满电省燃料休眠", "Eco-Standby (Full)");
                        entry.StatusText = IndustryL10n.L($"[节能待机] 储能>=95% · 余燃 {rec.FuelSec:F0}s", $"[Eco-Standby] Fuel {rec.FuelSec:F0}s");
                        snap.IdleCount++;
                    }
                    else if (rec.FuelSec > 0.1f)
                    {
                        float maxF = IndustryMachineRuntime.GetGeneratorMaxFuelSec(def, rec);
                        entry.ProgressFrac = Mathf.Clamp01(maxF > 0.01f ? rec.FuelSec / maxF : 0f);
                        entry.IsRunning = true;
                        entry.RecipeLabel = activeGenRep != null ? activeGenRep.GetDisplayLabel() : IndustryL10n.L("稳定发电中", "Generating");
                        string genWattTag = FormatWatts(def.WattageDelta, showSign: true);
                        entry.StatusText = IndustryL10n.L($"供电 {genWattTag} · 余燃 {rec.FuelSec:F0}/{maxF:F0}s", $"{genWattTag} · {rec.FuelSec:F0}/{maxF:F0}s");
                        snap.RunningCount++;
                    }
                    else
                    {
                        entry.IsRunning = false;
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 缺少燃料（待机）", "[!] Needs Fuel (Idle)");
                        snap.IdleCount++;
                        snap.AlertCount++;
                    }
                }
                else if (def.Kind == IndustryMachineKind.HeavyProcess || def.Kind == IndustryMachineKind.Biotech)
                {
                    var inInv = IndustryMachineRuntime.GetMachineInputInventory(m, def, rec);
                    var outInv = IndustryMachineRuntime.GetMachineOutputInventory(m, def, rec);
                    var rep = IndustryMachineRuntime.ResolveActiveRecipe(def, rec, inInv);
                    if (rep != null)
                    {
                        entry.RecipeLabel = rep.GetDisplayLabel();
                        if (rep.Outputs != null && rep.Outputs.Length > 0 && rep.Outputs[0].itemId >= 0)
                            entry.IconItemId = rep.Outputs[0].itemId;
                        else if (rep.Inputs != null && rep.Inputs.Length > 0)
                            entry.IconItemId = rep.Inputs[0].itemId;
                    }
                    bool hasWork = rep != null && (rec.Progress > 0.001f || IndustryMachineRuntime.HasAllInputsInInv(inInv, rep.Inputs));
                    if (pwr.SpeedMultiplier <= 0.01f)
                    {
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 缺电停机", "[!] No Power");
                        snap.AlertCount++;
                    }
                    else if (hasWork)
                    {
                        if (!IndustryMachineRuntime.HasSpaceForOutputs(outInv, rep.Outputs))
                        {
                            entry.IsAlert = true;
                            entry.ProgressFrac = rec.Progress;
                            entry.StatusText = IndustryL10n.L("[!] 产出仓已满", "[!] Output Full");
                            snap.AlertCount++;
                        }
                        else
                        {
                            entry.IsRunning = true;
                            entry.IsAlert = pwr.BrownoutYellowLight;
                            entry.ProgressFrac = rec.Progress;
                            entry.StatusText = pwr.BrownoutYellowLight
                                ? IndustryL10n.L($"[!] 欠压降速 {(rec.Progress * 100f):F0}%", $"[!] Brownout {(rec.Progress * 100f):F0}%")
                                : IndustryL10n.L($"加工中 {(rec.Progress * 100f):F0}%", $"Running {(rec.Progress * 100f):F0}%");
                            snap.RunningCount++;
                            if (entry.IsAlert) snap.AlertCount++;
                        }
                    }
                    else if (HasAnyItemInInvFast(inInv))
                    {
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 原料未匹配配方/缺料", "[!] Mismatch / Missing Inputs");
                        snap.IdleCount++;
                        snap.AlertCount++;
                    }
                    else
                    {
                        entry.StatusText = IndustryL10n.L("待机等料", "Idle (Empty)");
                        snap.IdleCount++;
                    }
                }
                else if (def.Kind == IndustryMachineKind.DeepExcavator)
                {
                    var dep = m.transform != null ? IndustryWorldGen.GetOrCreateDepositAtWorldPos(m.transform.position) : null;
                    if (dep != null) entry.IconItemId = dep.PrimaryItemId;
                    if (dep != null && dep.RemainingReserves <= 0)
                    {
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 矿床已枯竭", "[!] Depleted");
                        snap.AlertCount++;
                    }
                    else if (pwr.SpeedMultiplier <= 0.01f)
                    {
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 缺电停机", "[!] No Power");
                        snap.AlertCount++;
                    }
                    else
                    {
                        entry.IsRunning = true;
                        entry.ProgressFrac = rec.Progress;
                        entry.StatusText = dep != null
                            ? IndustryL10n.L($"采掘中 · 余储 {dep.RemainingReserves}/{dep.TotalReserves}", $"Mining · {dep.RemainingReserves}/{dep.TotalReserves}")
                            : IndustryL10n.L("采掘中", "Mining");
                        snap.RunningCount++;
                    }
                }
                else if (def.Kind == IndustryMachineKind.CoreDrill)
                {
                    if (pwr.SpeedMultiplier <= 0.01f)
                    {
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 缺电", "[!] No Power");
                        snap.AlertCount++;
                    }
                    else if (rec.Progress > 0.001f)
                    {
                        entry.IsRunning = true;
                        entry.ProgressFrac = rec.Progress;
                        entry.StatusText = IndustryL10n.L($"钻探取样 {(rec.Progress * 100f):F0}%", $"Drilling {(rec.Progress * 100f):F0}%");
                        snap.RunningCount++;
                    }
                    else
                    {
                        entry.StatusText = IndustryL10n.L("待命（点开钻探）", "Ready (Idle)");
                        snap.IdleCount++;
                    }
                }
                else if (def.Kind == IndustryMachineKind.MasterConsole)
                {
                    entry.IsRunning = pwr.SpeedMultiplier > 0.01f;
                    entry.StatusText = pwr.SpeedMultiplier > 0.01f
                        ? IndustryL10n.L("监控中", "Monitoring")
                        : IndustryL10n.L("[!] 缺电（已降级离线阅读）", "[!] No Power");
                    if (entry.IsRunning) snap.RunningCount++;
                }
                else
                {
                    if (pwr.SpeedMultiplier <= 0.01f)
                    {
                        entry.IsAlert = true;
                        entry.StatusText = IndustryL10n.L("[!] 缺电停机", "[!] No Power");
                        snap.AlertCount++;
                    }
                    else
                    {
                        entry.IsRunning = true;
                        entry.ProgressFrac = rec.Progress;
                        entry.StatusText = pwr.BrownoutYellowLight
                            ? IndustryL10n.L("[!] 欠压运行", "[!] Brownout")
                            : (rec.WaterMl > 1f
                                ? IndustryL10n.L($"在线运行 (水 {rec.WaterMl:F0}mL)", $"Online (Water {rec.WaterMl:F0}mL)")
                                : IndustryL10n.L("在线运行", "Online"));
                        snap.RunningCount++;
                        if (pwr.BrownoutYellowLight) snap.AlertCount++;
                    }
                }

                snap.Entries.Add(entry);
            }

            // Sample nearby vanilla generators on the console's electric grid / radius
            try
            {
                var pm = ProductionManager.instance;
                var prodNodes = TerrainObject_Production.activeObjects_Production;
                if (pm != null && prodNodes != null && consoleObj != null)
                {
                    float bestVanilla = 0f;
                    bool legacyWireless = IndustryPersistence.CurrentStore != null && IndustryPersistence.CurrentStore.LegacyWirelessPowerCompat;
                    for (int n = 0; n < prodNodes.Count; n++)
                    {
                        var node = prodNodes[n];
                        if (node == null || node.objectData == null || !node.objectData.craftFinishFlag) continue;
                        if (node.objectData.zLayer != originZ) continue;
                        bool conn = legacyWireless
                            ? Vector2.Distance(origin, node.transform.position) <= GRID_LINK_RADIUS
                            : IndustryConduitSystem.ArePowerConnected(consoleObj, node, originZ);
                        if (!conn) continue;
                        var pd = node.objectData.productionData ?? pm.GetProductionDataById(node.objectData.productionObjectId);
                        if (pd == null) continue;
                        float v = EvaluateVanillaGridSupply(pm, node, pd);
                        if (v > bestVanilla) bestVanilla = v;
                    }
                    snap.VanillaGridGenW = bestVanilla;
                }
            }
            catch { }

            snap.Entries.Sort((a, b) =>
            {
                int cmpAlert = b.IsAlert.CompareTo(a.IsAlert);
                if (cmpAlert != 0) return cmpAlert;
                int cmpLayer = b.SameLayer.CompareTo(a.SameLayer);
                if (cmpLayer != 0) return cmpLayer;
                return a.DistanceM.CompareTo(b.DistanceM);
            });
            return snap;
        }
    }
}
