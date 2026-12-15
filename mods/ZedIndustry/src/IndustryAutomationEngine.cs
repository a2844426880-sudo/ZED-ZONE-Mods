using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedIndustry
{
    internal static class IndustryAutomationEngine
    {
        private static readonly List<TerrainObject_PlantingPot> _potScratch = new List<TerrainObject_PlantingPot>(32);
        private static readonly List<int> _hydroModesScratch = new List<int>(32);
        private static int _cachedRottenMeatId = -1;
        private static float _nextPotRefreshAt;
        private static TerrainObject_PlantingPot[] _cachedPots = Array.Empty<TerrainObject_PlantingPot>();

        internal const int AMMO_MODE_DUAL = 0;
        internal const int AMMO_MODE_SHELL_ONLY = 1;
        internal const int AMMO_MODE_INDUSTRIAL_ONLY = 2;

        internal readonly struct AmmoShellReloadSpec
        {
            public readonly int AmmoId;
            public readonly int ShellId;
            public readonly int ShellCount;
            public readonly int GunpowderCount;
            public readonly int OutputCount;

            public AmmoShellReloadSpec(int ammoId, int shellId, int shellCount, int gunpowderCount, int outputCount)
            {
                AmmoId = ammoId;
                ShellId = shellId;
                ShellCount = shellCount;
                GunpowderCount = gunpowderCount;
                OutputCount = outputCount;
            }
        }

        private static readonly Dictionary<int, AmmoShellReloadSpec> _ammoShellMap = new Dictionary<int, AmmoShellReloadSpec>(24);
        private static readonly HashSet<int> _knownShellIdSet = new HashSet<int>();
        private static int _shellCacheAttrCount = -1;
        private static int _shellCacheRecipeCount = -1;

        internal static void ResetSession()
        {
            _potScratch.Clear();
            _cachedPots = Array.Empty<TerrainObject_PlantingPot>();
            _nextPotRefreshAt = 0f;
            _ammoShellMap.Clear();
            _knownShellIdSet.Clear();
            _shellCacheAttrCount = -1;
            _shellCacheRecipeCount = -1;
        }

        internal static void RemovePipeVisual(TerrainObject obj)
        {
        }

        internal static void TickAutomationMachines(IReadOnlyList<TerrainObject> liveMachines, float dt, bool refreshPipeVisuals)
        {
            if (liveMachines == null || liveMachines.Count == 0) return;

            bool hasAutoFarm = false;
            for (int i = 0; i < liveMachines.Count; i++)
            {
                var m = liveMachines[i];
                if (m != null && m.objectData != null && m.objectData.objectAttrId == IndustryCatalog.M_AUTO_FARM)
                {
                    hasAutoFarm = true;
                    break;
                }
            }

            if (hasAutoFarm && Time.unscaledTime >= _nextPotRefreshAt)
            {
                _nextPotRefreshAt = Time.unscaledTime + 6.0f;
                try
                {
                    var found = UnityEngine.Object.FindObjectsOfType<TerrainObject_PlantingPot>();
                    if (found != null)
                    {
                        var tmp = new List<TerrainObject_PlantingPot>(found.Length);
                        for (int i = 0; i < found.Length; i++)
                        {
                            if (found[i] != null && found[i].gameObject != null && found[i].gameObject.activeInHierarchy)
                                tmp.Add(found[i]);
                        }
                        _cachedPots = tmp.ToArray();
                    }
                }
                catch { }
            }

            for (int i = 0; i < liveMachines.Count; i++)
            {
                var obj = liveMachines[i];
                if (!IndustryMachineRuntime.IsMachineBuiltAndReady(obj))
                    continue;

                if (!IndustryCatalog.MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def))
                    continue;

                if (def.Kind < IndustryMachineKind.AutoFarm) continue;

                var rec = IndustryPersistence.GetOrCreateMachineState(obj);
                if (rec == null) continue;

                // Ensure native InventoryData containers exist & migrate legacy buffers
                IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
                IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);

                var pwr = IndustryPowerAndGrid.GetCachedStatus(obj);

                switch (def.Kind)
                {
                    case IndustryMachineKind.WaterPump:
                        TickWaterPump(obj, def, rec, pwr, liveMachines, dt);
                        break;
                    case IndustryMachineKind.AutoFarm:
                        TickAutoFarm(obj, def, rec, pwr, liveMachines, dt);
                        break;
                    case IndustryMachineKind.Hydroponic:
                        TickHydroponicPod(obj, def, rec, pwr, dt);
                        break;
                    case IndustryMachineKind.CoreDrill:
                        TickCoreDrill(obj, def, rec, pwr, dt);
                        break;
                    case IndustryMachineKind.DeepExcavator:
                        TickDeepExcavator(obj, def, rec, pwr, dt);
                        break;
                    case IndustryMachineKind.LogisticsHub:
                        TickLogisticsHub(obj, def, rec, pwr, liveMachines, dt, refreshPipeVisuals);
                        break;
                    case IndustryMachineKind.AutoAmmoPress:
                        TickAutoAmmoPress(obj, def, rec, pwr, dt);
                        break;
                    case IndustryMachineKind.TurretLoader:
                        TickTurretLoader(obj, def, rec, pwr, dt);
                        break;
                    case IndustryMachineKind.ArsenalCnc:
                        TickSimpleVisualOnly(obj, def, rec, pwr);
                        break;
                    case IndustryMachineKind.RvDock:
                        IndustryCrossoverBridge.TickRvDockingPylon(obj, def, rec, pwr, dt);
                        IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                        break;
                    case IndustryMachineKind.MasterConsole:
                        TickSimpleVisualOnly(obj, def, rec, pwr);
                        IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                        break;
                }
            }
        }

        private static void TickWaterPump(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            float waterBias = 1.0f;
            try
            {
                var mc = MapController.instance;
                if (mc != null && mc.GetWaterFloat(obj.transform.position) > 0.08f) waterBias = 2.0f;
            }
            catch { }

            float eff = pwr.SpeedMultiplier * IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            if (rec.WaterMl < 4000f)
            {
                rec.WaterMl = Mathf.Min(4000f, rec.WaterMl + 45f * waterBias * eff * dt);
                IndustryPersistence.Dirty = true;
            }

            Vector2 p = obj.transform.position;
            float range = 10f + rec.UpgradeMuffler * 2.5f;
            IndustryConduitSystem.DistributeWaterFromPump(obj, rec, liveMachines, dt);

            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, eff,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void TickAutoFarm(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, IReadOnlyList<TerrainObject> liveMachines, float dt)
        {
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
            float radius = 3.2f + rec.UpgradeMuffler * 0.9f;
            Vector2 center = obj.transform.position;
            var cm = CropManager.instance;

            rec.Progress += dt;
            if (rec.Progress >= 2.0f)
            {
                rec.Progress = 0f;
                for (int i = 0; i < liveMachines.Count && rec.CompostCharges < 10; i++)
                {
                    var b = liveMachines[i];
                    if (!IndustryMachineRuntime.IsMachineBuiltAndReady(b) || b.objectData.objectAttrId != IndustryCatalog.M_BIOMASS_GEN) continue;
                    var brec = IndustryPersistence.GetOrCreateMachineState(b);
                    if (brec != null && brec.CompostCharges > 0)
                    {
                        brec.CompostCharges--;
                        rec.CompostCharges++;
                        IndustryPersistence.Dirty = true;
                    }
                }

                for (int i = 0; i < _cachedPots.Length; i++)
                {
                    var pot = _cachedPots[i];
                    if (pot == null || pot.objectData == null || pot.gameObject == null || !pot.gameObject.activeInHierarchy)
                        continue;
                    if (pot.objectData.zLayer != rec.ZLayer) continue;
                    if (Vector2.Distance(center, pot.transform.position) > radius) continue;

                    int seedId = Mathf.RoundToInt(pot.ParseProp(TerrainObject_PlantingPot.PROP_SEED_ID, -1f));
                    if (seedId < 0 && inInv?.itemList != null)
                    {
                        for (int k = 0; k < inInv.itemList.Count; k++)
                        {
                            var it = inInv.itemList[k];
                            int cand = it != null ? it.itemId : -1;
                            if (cand >= 0 && cm != null && cm.IsCropSeed(cand))
                            {
                                var crop = cm.GetCropData(cand);
                                if (crop != null && IndustryMachineRuntime.ConsumeItemFromInventory(inInv, cand, 1))
                                {
                                    bool ok = false;
                                    try { ok = pot.NetHostPlant(cand); } catch { }
                                    if (!ok) try { pot.PlantCore(cand, crop); } catch { }
                                    seedId = cand;
                                }
                                break;
                            }
                        }
                    }

                    if (seedId < 0 || cm == null) continue;
                    var defCrop = cm.GetCropData(seedId);
                    if (defCrop == null) continue;

                    float costMl = Mathf.Max(20f, pot.CurrentWaterCostMl());
                    if (rec.WaterMl >= costMl)
                    {
                        float wateredUntil = pot.ParseProp(TerrainObject_PlantingPot.PROP_WATERED_UNTIL, 0f);
                        float nowDays = GameController.instance?.gameData != null ? GameController.instance.gameData.inGameTime : 0f;
                        if (wateredUntil <= nowDays + 0.08f)
                        {
                            bool wOk = false;
                            try { wOk = pot.NetHostWater(); } catch { }
                            if (!wOk) try { pot.ApplyWatering(); wOk = true; } catch { }
                            if (wOk)
                            {
                                rec.WaterMl = Mathf.Max(0f, rec.WaterMl - costMl);
                                IndustryPersistence.Dirty = true;
                            }
                        }
                    }

                    if (rec.CompostCharges > 0 && pot.ParseProp(TerrainObject_PlantingPot.PROP_FERTILIZED, 0f) < 0.5f)
                    {
                        bool fOk = false;
                        try { fOk = pot.NetHostFertilize(1.45f, 1); } catch { }
                        if (!fOk) try { pot.ApplyFertilizer(1.45f, 1, -1); fOk = true; } catch { }
                        if (fOk)
                        {
                            rec.CompostCharges--;
                            IndustryPersistence.Dirty = true;
                        }
                    }

                    float growth = pot.ParseProp(TerrainObject_PlantingPot.PROP_GROWTH, 0f);
                    float maxGrowth = defCrop.CumulativeStageTime(defCrop.cropStageLengthAry != null ? defCrop.cropStageLengthAry.Length - 1 : 0);
                    if (maxGrowth > 0.001f && growth >= maxGrowth - 0.001f)
                    {
                        var outIds = new Il2CppSystem.Collections.Generic.List<int>();
                        var outNums = new Il2CppSystem.Collections.Generic.List<int>();
                        bool hOk = false;
                        try { hOk = pot.NetHostHarvest(outIds, outNums); } catch { }
                        if (!hOk) try { hOk = pot.HarvestCore(outIds, outNums); } catch { }
                        if (hOk)
                        {
                            for (int h = 0; h < outIds.Count && h < outNums.Count; h++)
                            {
                                int iid = outIds[h];
                                int cnt = outNums[h];
                                if (iid >= 0 && cnt > 0)
                                    IndustryMachineRuntime.AddItemToInventory(outInv, iid, cnt, allowOverflowDrop: true, obj.transform.position);
                            }
                        }
                    }
                }
            }

            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, pwr.SpeedMultiplier,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        internal static int ResolveRottenMeatId()
        {
            if (_cachedRottenMeatId >= 0) return _cachedRottenMeatId;
            var im = ItemManager.instance;
            _cachedRottenMeatId = im != null
                ? IndustryCatalog.ResolveVanillaItem(im, 205, new[] { "腐肉" }, new[] { "Rotten" }, 204)
                : 205;
            return _cachedRottenMeatId;
        }

        internal static List<int> CollectHydroponicModes()
        {
            _hydroModesScratch.Clear();
            var seen = new HashSet<int>();
            _hydroModesScratch.Add(-2);
            _hydroModesScratch.Add(-3);
            seen.Add(-2);
            seen.Add(-3);

            try
            {
                var cm = CropManager.instance;
                var list = cm != null ? cm.GetAllCropSeedIds() : null;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        int sid = list[i];
                        if (sid < 0 || !seen.Add(sid)) continue;
                        var cdef = cm.GetCropData(sid);
                        if (cdef != null && cdef.harvestItemId >= 0)
                            _hydroModesScratch.Add(sid);
                    }
                }
            }
            catch { }

            return _hydroModesScratch;
        }

        internal static float GetHydroponicDurationSec(int modeId)
        {
            if (modeId == -2) return 26f;
            if (modeId == -3) return 34f;
            try
            {
                var cm = CropManager.instance;
                var cdef = cm != null ? cm.GetCropData(modeId) : null;
                if (cdef != null && cdef.cropStageLengthAry != null && cdef.cropStageLengthAry.Length > 0)
                {
                    float totalDays = 0f;
                    for (int i = 0; i < cdef.cropStageLengthAry.Length; i++)
                        totalDays += Mathf.Max(0f, cdef.cropStageLengthAry[i]);
                    if (totalDays > 0.05f)
                        return Mathf.Clamp(14f + totalDays * 5.5f, 16f, 68f);
                }
            }
            catch { }
            return 28f;
        }

        internal static MachineRecipeEntry BuildVirtualHydroponicRecipe(int modeId)
        {
            float dur = GetHydroponicDurationSec(modeId);
            float waterCost = Mathf.Round(dur * 2.2f);
            if (modeId == -2)
            {
                int outId = IndustryCatalog.IdOf(IndustryCatalog.G_RAW_LATEX);
                string nm = IndustryWorldGen.GetItemDisplayName(outId);
                return new MachineRecipeEntry
                {
                    MachineAttrId = IndustryCatalog.M_HYDROPONIC_POD,
                    Key = "hydro_-2",
                    LabelZh = $"{nm} x2",
                    LabelEn = $"{nm} x2",
                    DurationSec = dur,
                    RequiresWater = true,
                    WaterCostMl = waterCost,
                    Inputs = new[] { (0, 2) },
                    Outputs = new[] { (outId, 2) },
                };
            }
            if (modeId == -3)
            {
                int outId = IndustryCatalog.IdOf(IndustryCatalog.G_RAW_SPORE);
                int idRotten = ResolveRottenMeatId();
                string nm = IndustryWorldGen.GetItemDisplayName(outId);
                return new MachineRecipeEntry
                {
                    MachineAttrId = IndustryCatalog.M_HYDROPONIC_POD,
                    Key = "hydro_-3",
                    LabelZh = $"{nm} x2",
                    LabelEn = $"{nm} x2",
                    DurationSec = dur,
                    RequiresWater = true,
                    WaterCostMl = waterCost,
                    Inputs = new[] { (idRotten, 2) },
                    Outputs = new[] { (outId, 2) },
                };
            }

            try
            {
                var cm = CropManager.instance;
                var cdef = (cm != null && modeId >= 0) ? cm.GetCropData(modeId) : null;
                if (cdef != null && cdef.harvestItemId >= 0)
                {
                    int out1 = cdef.harvestItemId;
                    int cnt1 = Math.Max(1, cdef.harvestItemNumber);
                    var outs = (cdef.harvestItemId2 >= 0 && cdef.harvestItemNumber2 > 0)
                        ? new[] { (out1, cnt1), (cdef.harvestItemId2, cdef.harvestItemNumber2) }
                        : new[] { (out1, cnt1) };
                    string nm = IndustryWorldGen.GetItemDisplayName(out1);
                    return new MachineRecipeEntry
                    {
                        MachineAttrId = IndustryCatalog.M_HYDROPONIC_POD,
                        Key = "hydro_" + modeId,
                        LabelZh = $"{nm} x{cnt1}",
                        LabelEn = $"{nm} x{cnt1}",
                        DurationSec = dur,
                        RequiresWater = true,
                        WaterCostMl = waterCost,
                        Inputs = new[] { (modeId, 1) },
                        Outputs = outs,
                    };
                }
            }
            catch { }

            return null;
        }

        private static void TickHydroponicPod(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, float dt)
        {
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f || rec.WaterMl < 5f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
            var cm = CropManager.instance;

            int targetMode = rec.HydroponicSeedId;
            if (targetMode == -1)
            {
                if (inInv?.itemList != null && cm != null)
                {
                    for (int i = 0; i < inInv.itemList.Count; i++)
                    {
                        var it = inInv.itemList[i];
                        if (it != null && it.itemId >= 0 && cm.IsCropSeed(it.itemId))
                        {
                            targetMode = it.itemId;
                            break;
                        }
                    }
                }
                if (targetMode == -1) targetMode = -2;
            }

            var vRep = BuildVirtualHydroponicRecipe(targetMode);
            if (vRep == null && targetMode != -2)
            {
                targetMode = -2;
                vRep = BuildVirtualHydroponicRecipe(-2);
            }
            if (vRep == null || vRep.Outputs == null || vRep.Outputs.Length == 0)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            if (!string.Equals(rec.ActiveRecipeKey, vRep.Key, StringComparison.Ordinal))
            {
                rec.Progress = 0f;
                rec.ActiveRecipeKey = vRep.Key;
                IndustryPersistence.Dirty = true;
            }

            bool hasMat = true;
            if (vRep.Inputs != null)
            {
                for (int i = 0; i < vRep.Inputs.Length; i++)
                {
                    var req = vRep.Inputs[i];
                    if (req.itemId >= 0 && IndustryMachineRuntime.CountItemInInventory(inInv, req.itemId) < req.count)
                    {
                        hasMat = false;
                        break;
                    }
                }
            }

            if (!hasMat && rec.Progress <= 0.001f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            if (!IndustryMachineRuntime.HasSpaceForOutputs(outInv, vRep.Outputs))
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr, outputFull: true);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.BrownoutYellow, true);
                return;
            }

            if (rec.Progress <= 0.001f && vRep.Inputs != null)
            {
                for (int i = 0; i < vRep.Inputs.Length; i++)
                {
                    var req = vRep.Inputs[i];
                    if (req.itemId >= 0) IndustryMachineRuntime.ConsumeItemFromInventory(inInv, req.itemId, req.count);
                }
            }

            float eff = pwr.SpeedMultiplier * IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            float dur = Mathf.Max(4f, vRep.DurationSec);
            rec.Progress += (dt * eff) / dur;
            rec.WaterMl = Mathf.Max(0f, rec.WaterMl - 2.2f * eff * dt);

            if (rec.Progress >= 1.0f)
            {
                rec.Progress = 0f;
                for (int i = 0; i < vRep.Outputs.Length; i++)
                {
                    var ot = vRep.Outputs[i];
                    if (ot.itemId >= 0 && ot.count > 0)
                        IndustryMachineRuntime.AddItemToInventory(outInv, ot.itemId, ot.count, allowOverflowDrop: true, obj.transform.position);
                }
            }
            IndustryPersistence.Dirty = true;
            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, eff,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void TickCoreDrill(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, float dt)
        {
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f || string.IsNullOrEmpty(rec.SelectedRecipeKey))
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            float eff = pwr.SpeedMultiplier * IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            rec.Progress += (dt * eff) / 15.0f;
            if (rec.Progress >= 1.0f)
            {
                rec.Progress = 0f;
                rec.SelectedRecipeKey = "";
                var dep = IndustryWorldGen.GetOrCreateDepositAtWorldPos(obj.transform.position);
                if (dep != null)
                {
                    dep.CoreSampled = true;
                    dep.Prospected = true;
                    if (IndustryNetSync.IsHost) IndustryNetSync.NotifyDepositChanged(dep);
                }
                int csId = IndustryCatalog.IdOf(IndustryCatalog.G_PART_CORE_SAMPLE);
                var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
                var im = ItemManager.instance;
                var attr = im != null ? im.FindItemAttrById(csId) : null;
                if (im != null && attr != null)
                {
                    var sample = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                    sample.itemId = csId;
                    sample.itemNumberFloat = 1f;
                    if (dep != null) IndustryWorldGen.StampCoreSampleItem(sample, dep);
                    bool stored = outInv != null && outInv.TryAddItem(sample, true, true);
                    if (stored)
                        IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(outInv);
                    else
                    {
                        IndustryHarvestOverhaul.GiveItemToPlayerOrDrop(csId, 1, obj.transform.position);
                        StampLatestCoreSampleInPlayerBag(csId, dep);
                    }
                }
                ZedIndustryPlugin.ShowToast($"[地质钻探取样完成] 已生成密封岩芯样本管！区块储量：{dep?.RemainingReserves}/{dep?.TotalReserves}。", true);
            }
            IndustryPersistence.Dirty = true;
            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, eff,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void StampLatestCoreSampleInPlayerBag(int csId, ChunkDepositRecord dep)
        {
            if (dep == null || csId < 0) return;
            try
            {
                var list = GameController.instance?.playerCharacter?.characterData?.inventoryData?.itemList;
                if (list == null) return;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var it = list[i];
                    if (it != null && it.itemId == csId && string.IsNullOrEmpty(it.GetProperty("zind_cs_info")))
                    {
                        IndustryWorldGen.StampCoreSampleItem(it, dep);
                        break;
                    }
                }
            }
            catch { }
        }

        private static void TickDeepExcavator(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, float dt)
        {
            var dep = IndustryWorldGen.GetOrCreateDepositAtWorldPos(obj.transform.position);
            if (dep == null || dep.RemainingReserves <= 0)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.DepletedRed, true);
                return;
            }
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
            int probeId = dep.PrimaryItemId >= 0 ? dep.PrimaryItemId : 3;
            if (!IndustryMachineRuntime.HasSpaceForSingleOutput(outInv, probeId, 2))
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr, outputFull: true);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.BrownoutYellow, true);
                return;
            }

            float eff = pwr.SpeedMultiplier * IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            rec.Progress += (dt * eff) / 5.5f;
            if (rec.Progress >= 1.0f)
            {
                rec.Progress = 0f;
                int batch = Math.Min(dep.RemainingReserves, 2);
                dep.RemainingReserves -= batch;
                if (IndustryNetSync.IsHost) IndustryNetSync.NotifyDepositChanged(dep);

                int roll = UnityEngine.Random.Range(0, 100);
                int dropId = roll < dep.PrimaryPct
                    ? dep.PrimaryItemId
                    : (roll < dep.PrimaryPct + dep.SecondaryPct ? dep.SecondaryItemId : dep.TertiaryItemId);
                if (dropId < 0) dropId = dep.PrimaryItemId;
                if (dropId >= 0)
                    IndustryMachineRuntime.AddItemToInventory(outInv, dropId, batch, allowOverflowDrop: true, obj.transform.position);
            }
            IndustryPersistence.Dirty = true;
            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, eff,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void TickLogisticsHub(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, IReadOnlyList<TerrainObject> liveMachines, float dt, bool refreshVisuals)
        {
            if (refreshVisuals) UpdatePipeVisuals(obj, rec, liveMachines);

            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            // v1.0.24: Hub acts as a belt/pipe trunk station & AETerminal bridge (no wireless vacuuming across map!)
            var hubIn = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var hubOut = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);
            rec.Progress += dt * pwr.SpeedMultiplier * IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            if (rec.Progress >= 1.0f)
            {
                rec.Progress = 0f;
                ForwardHubBufferToNearbyChests(obj, hubIn);
                if (hubOut != null && hubOut.Pointer != hubIn?.Pointer)
                    ForwardHubBufferToNearbyChests(obj, hubOut);
            }
            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, pwr.SpeedMultiplier,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void ForwardHubBufferToNearbyChests(TerrainObject hub, InventoryData bufInv)
        {
            if (hub == null || bufInv?.itemList == null || bufInv.itemList.Count == 0) return;
            var invs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
            try { NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(invs); } catch { }
            var im = ItemManager.instance;
            if (im == null || invs == null || invs.Count == 0) return;

            var targetInv = FindDepositInventory(invs, hub);
            if (targetInv == null) return;

            for (int o = bufInv.itemList.Count - 1; o >= 0; o--)
            {
                var it = bufInv.itemList[o];
                if (it == null || it.itemId < 0) continue;
                var attr = im.FindItemAttrById(it.itemId);
                if (attr == null) continue;
                int qty = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                var itemData = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                itemData.itemId = it.itemId;
                itemData.itemNumberFloat = qty;
                if (targetInv.TryAddItem(itemData, true, true))
                {
                    bufInv.RemoveItem(it, true);
                    IndustryMachineRuntime.RefreshLiveInventoryPanelIfShowing(bufInv);
                }
            }
        }

        private static InventoryData FindDepositInventory(Il2CppSystem.Collections.Generic.List<InventoryData> invs, TerrainObject hub)
        {
            var hubIn = hub?.objectData?.inventoryData;
            var hubOut = hub?.objectData?.inventoryData2;
            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.isLocked || inv.isPlayerInventory) continue;
                if (hubIn != null && inv.Pointer == hubIn.Pointer) continue;
                if (hubOut != null && inv.Pointer == hubOut.Pointer) continue;
                string title = inv.inventoryTitleName ?? "";
                if (title.IndexOf("粉碎", StringComparison.Ordinal) >= 0 || title.IndexOf("Grinder", StringComparison.OrdinalIgnoreCase) >= 0)
                    continue;
                if (inv.itemList != null) return inv;
            }
            return null;
        }

        private static readonly List<int> _pressAmmoIdsScratch = new List<int>(16);

        private static bool IsNonFirearmAmmo(ItemAttr attr)
        {
            if (attr == null || attr.hiddenItem || attr.isMissingMod) return true;
            string nm = (attr.ItemName ?? "") + "|" + (attr.ItemName_EN ?? "") + "|" + (attr.itemName ?? "");
            string[] bad = { "箭", "Arrow", "弩", "Bolt", "气弹", "铅弹", "Pellet", "电池", "Battery", "弹壳", "Casing", "酸", "Acid", "能量", "Cell", "Core", "等离子", "Plasma", "电弧", "Arc", "铝热", "Thermite", "燃料", "Fuel", "聚变", "Fusion", "电容", "Capacitor" };
            for (int i = 0; i < bad.Length; i++)
            {
                if (nm.IndexOf(bad[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static bool IsAmmoNameMatched(int ammoId, params string[] tokens)
        {
            try
            {
                var attr = ItemManager.instance != null ? ItemManager.instance.FindItemAttrById(ammoId) : null;
                if (attr == null) return false;
                string nm = (attr.ItemName ?? "") + "|" + (attr.ItemName_EN ?? "") + "|" + (attr.itemName ?? "");
                for (int i = 0; i < tokens.Length; i++)
                {
                    if (nm.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
            }
            catch { }
            return false;
        }

        internal static bool IsHeavyAmmoRound(int ammoId)
        {
            if (ammoId == 105 || ammoId == 106) return true;
            return IsAmmoNameMatched(ammoId, ".300", ".50", "7.62x51", "7.62x54", "穿甲", "钨", "重", "AP", "30mm", "105mm", "马格南", "Magnum", "20x82", "20×82", "PG-7", "火箭", "Rocket");
        }

        internal static int GetAmmoPressBatchCount(int ammoId)
        {
            if (ammoId == 103) return 60;
            if (ammoId == 101) return 45;
            if (ammoId == 100) return 24;
            if (ammoId == 106) return 15;
            if (IsAmmoNameMatched(ammoId, "PG-7", "火箭", "Rocket")) return 4;
            if (IsAmmoNameMatched(ammoId, "20x82", "20×82")) return 10;
            if (IsHeavyAmmoRound(ammoId)) return 20;
            return 30;
        }

        private static bool IsLikelyShellMaterialAttr(ItemAttr attr, HashSet<int> weaponShellIds)
        {
            if (attr == null || attr.itemId < 1 || attr.itemType != ItemType.Material) return false;
            if (!string.IsNullOrEmpty(attr.modGuid) &&
                attr.modGuid.StartsWith("xiyue.industry.", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            if (attr.itemId >= 1000 && attr.itemId <= 1007) return true;
            if (weaponShellIds.Contains(attr.itemId)) return true;
            string nm = (attr.ItemName ?? "") + "|" + (attr.ItemName_EN ?? "") + "|" + (attr.itemName ?? "");
            return nm.IndexOf("壳", StringComparison.Ordinal) >= 0 ||
                   nm.IndexOf("Shell", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   nm.IndexOf("Casing", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void RefreshAmmoShellCacheIfNeeded()
        {
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;

            int attrCnt = im.itemAttrDic.Count;
            int recCnt = im.allRecipeList != null ? im.allRecipeList.Count : 0;
            if (_shellCacheAttrCount == attrCnt && _shellCacheRecipeCount == recCnt) return;

            _shellCacheAttrCount = attrCnt;
            _shellCacheRecipeCount = recCnt;
            _ammoShellMap.Clear();
            _knownShellIdSet.Clear();

            var weaponShellIds = new HashSet<int>();
            try
            {
                if (im.rangedWeaponList != null)
                {
                    for (int i = 0; i < im.rangedWeaponList.Count; i++)
                    {
                        var rw = im.rangedWeaponList[i];
                        if (rw != null && rw.shellId >= 1 && im.FindItemAttrById(rw.shellId) != null)
                        {
                            weaponShellIds.Add(rw.shellId);
                            _knownShellIdSet.Add(rw.shellId);
                        }
                    }
                }
            }
            catch { }

            for (int sid = 1000; sid <= 1007; sid++)
            {
                if (im.FindItemAttrById(sid) != null) _knownShellIdSet.Add(sid);
            }

            // 1. Extract authoritative casing reloading recipes directly from CraftPlatform.reloader
            try
            {
                if (im.allRecipeList != null)
                {
                    for (int i = 0; i < im.allRecipeList.Count; i++)
                    {
                        var r = im.allRecipeList[i];
                        if (r == null || r.itemId < 0 || r.craftPlatform != CraftPlatform.reloader || r.outputItemNumber < 1)
                            continue;
                        if (r.recipeItems == null || r.recipeItems.Count != 2)
                            continue;

                        var outAttr = im.FindItemAttrById(r.itemId);
                        if (outAttr == null || outAttr.itemType != ItemType.Ammo || IsNonFirearmAmmo(outAttr))
                            continue;

                        var ri0 = r.recipeItems[0];
                        var ri1 = r.recipeItems[1];
                        if (ri0 == null || ri1 == null) continue;

                        RecipeItemData gpItem = null;
                        RecipeItemData shellItem = null;
                        if (ri0.itemId == 7 && ri1.itemId != 7) { gpItem = ri0; shellItem = ri1; }
                        else if (ri1.itemId == 7 && ri0.itemId != 7) { gpItem = ri1; shellItem = ri0; }
                        if (gpItem == null || shellItem == null || shellItem.itemId < 1) continue;

                        var shellAttr = im.FindItemAttrById(shellItem.itemId);
                        if (!IsLikelyShellMaterialAttr(shellAttr, weaponShellIds)) continue;

                        int shellCnt = Mathf.RoundToInt(Mathf.Max(1f, shellItem.itemNumber));
                        int gpCnt = Mathf.RoundToInt(Mathf.Max(1f, gpItem.itemNumber));
                        int outCnt = Math.Max(1, r.outputItemNumber);
                        _knownShellIdSet.Add(shellItem.itemId);
                        if (!_ammoShellMap.ContainsKey(r.itemId))
                        {
                            _ammoShellMap[r.itemId] = new AmmoShellReloadSpec(r.itemId, shellItem.itemId, shellCnt, gpCnt, outCnt);
                        }
                    }
                }
            }
            catch { }

            // 2. Vanilla 100..107 baseline fallback
            (int ammo, int shell, int cnt)[] vanillaPairs =
            {
                (100, 1000, 6),
                (101, 1001, 20),
                (102, 1002, 10),
                (103, 1003, 30),
                (104, 1004, 10),
                (105, 1005, 4),
                (106, 1006, 2),
                (107, 1007, 10),
            };
            for (int i = 0; i < vanillaPairs.Length; i++)
            {
                var p = vanillaPairs[i];
                if (!_ammoShellMap.ContainsKey(p.ammo) && im.FindItemAttrById(p.ammo) != null && im.FindItemAttrById(p.shell) != null)
                {
                    _ammoShellMap[p.ammo] = new AmmoShellReloadSpec(p.ammo, p.shell, p.cnt, 1, p.cnt);
                    _knownShellIdSet.Add(p.shell);
                }
            }

            // 3. Fallback from rangedWeaponList for third-party / modded weapons defining ammoId + shellId without reloader recipe
            try
            {
                if (im.rangedWeaponList != null)
                {
                    for (int i = 0; i < im.rangedWeaponList.Count; i++)
                    {
                        var rw = im.rangedWeaponList[i];
                        if (rw == null || rw.ammoId < 0 || rw.shellId < 1) continue;
                        if (_ammoShellMap.ContainsKey(rw.ammoId)) continue;
                        var ammoAttr = im.FindItemAttrById(rw.ammoId);
                        var shellAttr = im.FindItemAttrById(rw.shellId);
                        if (ammoAttr == null || ammoAttr.itemType != ItemType.Ammo || IsNonFirearmAmmo(ammoAttr)) continue;
                        if (shellAttr == null || shellAttr.itemType != ItemType.Material) continue;
                        int defCnt = IsHeavyAmmoRound(rw.ammoId) ? 5 : 8;
                        _ammoShellMap[rw.ammoId] = new AmmoShellReloadSpec(rw.ammoId, rw.shellId, defCnt, 1, defCnt);
                        _knownShellIdSet.Add(rw.shellId);
                    }
                }
            }
            catch { }
        }

        internal static bool IsKnownAmmoShellId(int itemId)
        {
            if (itemId < 1) return false;
            RefreshAmmoShellCacheIfNeeded();
            return _knownShellIdSet.Contains(itemId);
        }

        internal static bool TryGetAmmoShellSpec(int ammoId, out AmmoShellReloadSpec spec)
        {
            spec = default;
            if (ammoId < 0) return false;
            RefreshAmmoShellCacheIfNeeded();
            return _ammoShellMap.TryGetValue(ammoId, out spec);
        }

        internal static List<int> CollectPressAmmoIds()
        {
            _pressAmmoIdsScratch.Clear();
            var im = ItemManager.instance;
            if (im == null) return _pressAmmoIdsScratch;
            var seen = new HashSet<int>();

            int[] preferred = { 101, 107, 100, 102, 104, 103, 105, 106 };
            for (int i = 0; i < preferred.Length; i++)
            {
                int id = preferred[i];
                var a = im.FindItemAttrById(id);
                if (a != null && a.itemType == ItemType.Ammo && !IsNonFirearmAmmo(a) && seen.Add(id))
                    _pressAmmoIdsScratch.Add(id);
            }

            try
            {
                if (im.itemTypeAttrDic != null && im.itemTypeAttrDic.ContainsKey(ItemType.Ammo))
                {
                    var list = im.itemTypeAttrDic[ItemType.Ammo];
                    if (list != null)
                    {
                        for (int i = 0; i < list.Count; i++)
                        {
                            var a = list[i];
                            if (a != null && a.itemId >= 0 && !IsNonFirearmAmmo(a) && seen.Add(a.itemId))
                                _pressAmmoIdsScratch.Add(a.itemId);
                        }
                    }
                }
            }
            catch { }

            return _pressAmmoIdsScratch;
        }

        internal static MachineRecipeEntry BuildVirtualAmmoPressIndustrialRecipe(int ammoId)
        {
            int idStrip = IndustryCatalog.IdOf(IndustryCatalog.G_PART_BRASS_STRIP);
            int idPowder = IndustryCatalog.IdOf(IndustryCatalog.G_CHEM_POWDER);
            int idWcCore = IndustryCatalog.IdOf(IndustryCatalog.G_PART_WC_CORE);
            bool heavy = IsHeavyAmmoRound(ammoId);
            int batch = GetAmmoPressBatchCount(ammoId);
            string nm = IndustryWorldGen.GetItemDisplayName(ammoId);
            return new MachineRecipeEntry
            {
                MachineAttrId = IndustryCatalog.M_AMMO_PRESS,
                Key = $"ammo_ind:{ammoId}:{batch}",
                LabelZh = $"{nm} [工业x{batch}]",
                LabelEn = $"{nm} [Ind x{batch}]",
                DurationSec = 8.0f,
                RequiresWater = false,
                WaterCostMl = 0f,
                Inputs = heavy
                    ? new[] { (idStrip, 1), (idPowder, 2), (idWcCore, 1) }
                    : new[] { (idStrip, 1), (idPowder, 2) },
                Outputs = new[] { (ammoId, batch) },
            };
        }

        internal static MachineRecipeEntry BuildVirtualAmmoPressShellRecipe(int ammoId)
        {
            if (!TryGetAmmoShellSpec(ammoId, out var spec)) return null;
            string nm = IndustryWorldGen.GetItemDisplayName(ammoId);
            return new MachineRecipeEntry
            {
                MachineAttrId = IndustryCatalog.M_AMMO_PRESS,
                Key = $"ammo_shell:{ammoId}:{spec.OutputCount}",
                LabelZh = $"{nm} [复装x{spec.OutputCount}]",
                LabelEn = $"{nm} [Casing x{spec.OutputCount}]",
                DurationSec = 4.5f,
                RequiresWater = false,
                WaterCostMl = 0f,
                Inputs = new[] { (spec.ShellId, spec.ShellCount), (7, spec.GunpowderCount) },
                Outputs = new[] { (ammoId, spec.OutputCount) },
            };
        }

        internal static MachineRecipeEntry TryBuildDynamicAmmoPressRecipeFromKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            bool isShell = key.StartsWith("ammo_shell:", StringComparison.Ordinal);
            bool isInd = !isShell && key.StartsWith("ammo_ind:", StringComparison.Ordinal);
            if (!isShell && !isInd) return null;

            string[] parts = key.Split(':');
            if (parts.Length < 2 || !int.TryParse(parts[1], out int parsedAmmoId) || parsedAmmoId < 0)
                return null;
            return isShell
                ? BuildVirtualAmmoPressShellRecipe(parsedAmmoId)
                : BuildVirtualAmmoPressIndustrialRecipe(parsedAmmoId);
        }

        internal static MachineRecipeEntry BuildVirtualAmmoPressRecipe(int ammoId, int mode = AMMO_MODE_INDUSTRIAL_ONLY, InventoryData inInv = null)
        {
            TrySelectActiveAmmoPressTrack(ammoId, mode, inInv, out var rep, out _);
            return rep;
        }

        internal static bool TrySelectActiveAmmoPressTrack(
            int ammoId, int mode, InventoryData inInv, out MachineRecipeEntry activeRep, out bool isShellTrack)
        {
            var shellRep = BuildVirtualAmmoPressShellRecipe(ammoId);
            var indRep = BuildVirtualAmmoPressIndustrialRecipe(ammoId);

            if (mode == AMMO_MODE_SHELL_ONLY)
            {
                if (shellRep != null)
                {
                    activeRep = shellRep;
                    isShellTrack = true;
                    return inInv != null && IndustryMachineRuntime.HasAllInputsInInv(inInv, shellRep.Inputs);
                }
                activeRep = indRep;
                isShellTrack = false;
                return false;
            }

            if (mode == AMMO_MODE_INDUSTRIAL_ONLY)
            {
                activeRep = indRep;
                isShellTrack = false;
                return inInv != null && IndustryMachineRuntime.HasAllInputsInInv(inInv, indRep.Inputs);
            }

            // Dual mode (0): prioritize shell reloading whenever materials are ready; otherwise fall back to industrial production
            if (shellRep != null && inInv != null && IndustryMachineRuntime.HasAllInputsInInv(inInv, shellRep.Inputs))
            {
                activeRep = shellRep;
                isShellTrack = true;
                return true;
            }
            if (inInv != null && IndustryMachineRuntime.HasAllInputsInInv(inInv, indRep.Inputs))
            {
                activeRep = indRep;
                isShellTrack = false;
                return true;
            }

            if (shellRep != null)
            {
                activeRep = shellRep;
                isShellTrack = true;
            }
            else
            {
                activeRep = indRep;
                isShellTrack = false;
            }
            return false;
        }

        private static bool TryParseActiveAmmoBatchKey(string key, out bool isShell, out int ammoId, out int batch)
        {
            isShell = false;
            ammoId = -1;
            batch = 0;
            if (string.IsNullOrEmpty(key)) return false;

            if (key.StartsWith("ammo_shell:", StringComparison.Ordinal)) isShell = true;
            else if (key.StartsWith("ammo_ind:", StringComparison.Ordinal)) isShell = false;
            else return false;

            string[] parts = key.Split(':');
            if (parts.Length < 3) return false;
            if (!int.TryParse(parts[1], out ammoId) || ammoId < 0) return false;
            if (!int.TryParse(parts[2], out batch) || batch < 1) return false;
            return true;
        }

        private static void TickAutoAmmoPress(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, float dt)
        {
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            if (rec.AutoAmmoItemId < 0)
            {
                var ids = CollectPressAmmoIds();
                rec.AutoAmmoItemId = ids.Contains(102) ? 102 : (ids.Count > 0 ? ids[0] : 104);
            }
            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);

            int targetAmmoId = rec.AutoAmmoItemId;
            int batch;
            float durationSec;

            if (rec.Progress <= 0.001f)
            {
                int mode = Mathf.Clamp(rec.AutoAmmoPressMode, AMMO_MODE_DUAL, AMMO_MODE_INDUSTRIAL_ONLY);
                if (!TrySelectActiveAmmoPressTrack(targetAmmoId, mode, inInv, out var chosenRep, out bool isShell) || chosenRep == null)
                {
                    rec.ActiveRecipeKey = "";
                    IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                    IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                    return;
                }

                batch = chosenRep.Outputs != null && chosenRep.Outputs.Length > 0 ? Math.Max(1, chosenRep.Outputs[0].count) : GetAmmoPressBatchCount(targetAmmoId);
                durationSec = Mathf.Max(1f, chosenRep.DurationSec);

                if (!IndustryMachineRuntime.HasSpaceForSingleOutput(outInv, targetAmmoId, batch))
                {
                    IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr, outputFull: true);
                    IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.BrownoutYellow, true);
                    return;
                }

                for (int i = 0; i < chosenRep.Inputs.Length; i++)
                {
                    var req = chosenRep.Inputs[i];
                    if (req.itemId >= 0 && req.count > 0)
                        IndustryMachineRuntime.ConsumeItemFromInventory(inInv, req.itemId, req.count);
                }
                rec.ActiveRecipeKey = $"{(isShell ? "ammo_shell" : "ammo_ind")}:{targetAmmoId}:{batch}";
            }
            else
            {
                if (TryParseActiveAmmoBatchKey(rec.ActiveRecipeKey, out bool lockedShell, out int lockedAmmoId, out int lockedBatch))
                {
                    targetAmmoId = lockedAmmoId;
                    batch = lockedBatch;
                    durationSec = lockedShell ? 4.5f : 8.0f;
                }
                else
                {
                    batch = GetAmmoPressBatchCount(targetAmmoId);
                    durationSec = 8.0f;
                }

                if (!IndustryMachineRuntime.HasSpaceForSingleOutput(outInv, targetAmmoId, batch))
                {
                    IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr, outputFull: true);
                    IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.BrownoutYellow, true);
                    return;
                }
            }

            float eff = pwr.SpeedMultiplier * IndustryPowerAndGrid.CalcSpeedMultiplier(rec.UpgradeSpeed);
            rec.Progress += (dt * eff) / durationSec;
            if (rec.Progress >= 1.0f)
            {
                rec.Progress = 0f;
                rec.ActiveRecipeKey = "";
                IndustryMachineRuntime.AddItemToInventory(outInv, targetAmmoId, batch, allowOverflowDrop: true, obj.transform.position);
            }
            IndustryPersistence.Dirty = true;
            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, eff,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void TickTurretLoader(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, float dt)
        {
            if (!rec.PowerSwitchOn || pwr.SpeedMultiplier <= 0.01f)
            {
                IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }

            var inInv = IndustryMachineRuntime.GetMachineInputInventory(obj, def, rec);
            var outInv = IndustryMachineRuntime.GetMachineOutputInventory(obj, def, rec);

            rec.Progress += dt;
            if (rec.Progress >= 1.5f)
            {
                rec.Progress = 0f;
                float range = 8.5f + rec.UpgradeMuffler * 2.0f;
                Vector2 pos = obj.transform.position;
                var list = DeployableItem.ActiveDeployableItems;
                var im = ItemManager.instance;
                if (list != null && im != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var depItem = list[i];
                        if (depItem == null || depItem.isDestroyed) continue;
                        var turret = depItem.TryCast<DeployableItem_Turret>();
                        if (turret == null || Vector2.Distance(pos, turret.transform.position) > range) continue;

                        if (turret.ammoKind == DeployableItem_Turret.AmmoKind.Battery)
                        {
                            if (turret.batteryWh < 120f)
                            {
                                turret.batteryWh = Mathf.Min(150f, turret.batteryWh + 15f);
                                try { turret.itemData?.SetProperty(DeployableItem_Turret.PROP_BATTERY_WH, turret.batteryWh.ToString("F1")); } catch { }
                            }
                        }
                        else
                        {
                            int need = Mathf.Max(0, turret.ammoCapacity - turret.ammoCount);
                            if (need > 0 && inInv?.itemList != null)
                            {
                                for (int k = inInv.itemList.Count - 1; k >= 0 && need > 0; k--)
                                {
                                    var it = inInv.itemList[k];
                                    if (it == null || it.itemId < 0) continue;
                                    int aid = it.itemId;
                                    var attr = im.FindItemAttrById(aid);
                                    if (attr == null || !turret.IsAmmoItem(attr)) continue;
                                    int have = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                                    int give = Math.Min(need, have);
                                    if (give <= 0) continue;
                                    var returned = new Il2CppSystem.Collections.Generic.List<ItemData>();
                                    if (turret.NetHostLoadAmmo(aid, give, out int loaded, out returned) && loaded > 0)
                                    {
                                        IndustryMachineRuntime.ConsumeItemFromInventory(inInv, aid, loaded);
                                        need -= loaded;
                                    }
                                    if (returned != null)
                                    {
                                        for (int r = 0; r < returned.Count; r++)
                                            if (returned[r] != null && returned[r].itemId >= 0)
                                                IndustryMachineRuntime.AddItemToInventory(outInv, returned[r].itemId, Mathf.Max(1, Mathf.RoundToInt(returned[r].itemNumberFloat)), true, pos);
                                    }
                                }
                            }

                            try
                            {
                                var shells = new Il2CppSystem.Collections.Generic.List<ItemData>();
                                if (turret.NetHostTakeShells(out shells) && shells != null)
                                {
                                    for (int s = 0; s < shells.Count; s++)
                                        if (shells[s] != null && shells[s].itemId >= 0)
                                            IndustryMachineRuntime.AddItemToInventory(outInv, shells[s].itemId, Mathf.Max(1, Mathf.RoundToInt(shells[s].itemNumberFloat)), true, pos);
                                }
                            }
                            catch { }
                        }
                    }
                }
            }

            IndustryMachineRuntime.RefreshMachineInventoryTitles(obj, def, rec, pwr);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, true, pwr.SpeedMultiplier,
                pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen, true);
        }

        private static void TickSimpleVisualOnly(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr)
        {
            bool running = rec.PowerSwitchOn && pwr.SpeedMultiplier > 0.05f;
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, running, pwr.SpeedMultiplier,
                running ? (pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen) : MachineGlowState.Off, true);
        }

        private static void UpdatePipeVisuals(TerrainObject hub, MachineStateRecord rec, IReadOnlyList<TerrainObject> liveMachines)
        {
            // Legacy floating auto-pipes completely disabled in v1.0.24 in favor of hand-laid belts & pneumatic pipes!
            RemovePipeVisual(hub);
        }
    }
}
