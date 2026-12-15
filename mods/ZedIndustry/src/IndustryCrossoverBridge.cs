using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedIndustry
{
    internal static class IndustryCrossoverBridge
    {
        private static bool _arsenalChecked;
        private static bool _arsenalPresent;
        private static bool _rvChecked;
        private static bool _rvPresent;
        private static bool _nemesisChecked;
        private static bool _nemesisPresent;
        private static bool _aeChecked;
        private static bool _aePresent;

        private static bool _arsenalHandoffDone;
        private static bool _aeRecipeUpgraded;

        // Cached ZedRV reflection handles (zero compile dependency!)
        private static bool _rvReflectInit;
        private static MethodInfo _rvPruneMethod;
        private static PropertyInfo _rvPropVehicle;
        private static PropertyInfo _rvPropRecord;
        private static PropertyInfo _rvPropIsParked;
        private static PropertyInfo _rvRecBattery;
        private static PropertyInfo _rvRecMaxBattery;
        private static PropertyInfo _rvRecCleanWater;
        private static PropertyInfo _rvRecMaxWater;
        private static readonly List<int> _arsenalCncOutputIds = new List<int>(96);

        internal static void ResetSession()
        {
            _arsenalHandoffDone = false;
            _aeRecipeUpgraded = false;
            _lastScannedRecipeCount = -1;
            _arsenalCncOutputIds.Clear();
        }

        internal static IReadOnlyList<int> GetArsenalCncItemIds()
        {
            if (IsZedArsenalPresent())
            {
                var im = ItemManager.instance;
                if (im != null) RunArsenalRecipeHandoff(im);
            }
            return _arsenalCncOutputIds;
        }

        private static bool HasPlugin(string modGuid)
        {
            if (ZedIndustryPlugin.CfgEnableBrotherModBridges != null && !ZedIndustryPlugin.CfgEnableBrotherModBridges.Value)
                return false;
            try
            {
                return IL2CPPChainloader.Instance?.Plugins != null &&
                       IL2CPPChainloader.Instance.Plugins.ContainsKey(modGuid);
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsZedArsenalPresent()
        {
            if (!_arsenalChecked)
            {
                _arsenalChecked = true;
                _arsenalPresent = HasPlugin("com.xiyue.zedzone.arsenal");
            }
            return _arsenalPresent;
        }

        internal static bool IsZedRvPresent()
        {
            if (!_rvChecked)
            {
                _rvChecked = true;
                _rvPresent = HasPlugin("com.xiyue.zedzone.rv");
            }
            return _rvPresent;
        }

        internal static bool IsZedNemesisPresent()
        {
            if (!_nemesisChecked)
            {
                _nemesisChecked = true;
                _nemesisPresent = HasPlugin("com.xiyue.zedzone.nemesis");
            }
            return _nemesisPresent;
        }

        internal static bool IsAeTerminalPresent()
        {
            if (!_aeChecked)
            {
                _aeChecked = true;
                _aePresent = HasPlugin("com.xiyue.zedzone.aeterminal");
            }
            return _aePresent;
        }

        private static int _lastScannedRecipeCount = -1;

        internal static void SyncBridgesTick()
        {
            try
            {
                var im = ItemManager.instance;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                int rCount = im.allRecipeList != null ? im.allRecipeList.Count : 0;
                if (IsZedArsenalPresent() && (!_arsenalHandoffDone || _lastScannedRecipeCount != rCount))
                {
                    _lastScannedRecipeCount = rCount;
                    RunArsenalRecipeHandoff(im);
                }

                if (IsAeTerminalPresent() && !_aeRecipeUpgraded)
                    TryUpgradeAeTerminalBuildRecipe(im);
            }
            catch { }
        }

        /// <summary>
        /// Implements ZED_INDUSTRY_PLAN Section 5.2(1) Recipe Handoff Contract:
        /// Re-homes ZedArsenal industrial firearms, crossover heavy arms, and tactical attachments
        /// onto hidden workbench 889670 (PLATFORM_ARSENAL_CNC) without duplicating recipes across vanilla benches.
        /// </summary>
        private static void RunArsenalRecipeHandoff(ItemManager im)
        {
            if (im.allRecipeList == null || im.allRecipeList.Count == 0) return;

            var arsenalGunAndPartIds = new HashSet<int>
            {
                400, 402, 403, 404, 415, 420, 421, 430, 432, 433, 440, 445, 465, 485, 489,
                701, 709, 711, 723, 740, 741, 752, 760, 770,
                875, 876, 880, 881,
                10030, 10040, 10100, 10110, 10240, 1076, 1077, 1083, 1085, 10900, 10910, 10940, 10950, 1302, 1617, 1625
            };

            int moved = 0;
            for (int i = 0; i < im.allRecipeList.Count; i++)
            {
                var r = im.allRecipeList[i];
                if (r == null || r.itemId < 0) continue;
                if (r.craftPlatform == CraftPlatform.reloader || r.craftPlatform == CraftPlatform.ChemicalBench ||
                    r.craftPlatform == CraftPlatform.Printer_Plastic || r.craftPlatform == IndustryCatalog.PLATFORM_ARSENAL_CNC)
                {
                    continue;
                }

                var attr = im.FindItemAttrById(r.itemId);
                if (attr == null) continue;
                bool isArsenalItem = string.Equals(attr.modGuid, "com.xiyue.zedzone.arsenal", StringComparison.OrdinalIgnoreCase) ||
                                     arsenalGunAndPartIds.Contains(r.itemId);
                if (!isArsenalItem) continue;

                // Keep basic ammunition & food/misc elsewhere; re-home weapons, magazines & attachments cleanly
                if (attr.itemType == ItemType.RangedWeapon || attr.itemType == ItemType.GunPart ||
                    attr.itemType == ItemType.Magazine || attr.itemType == ItemType.Clothing || attr.itemType == ItemType.FaceMask)
                {
                    r.craftPlatform = IndustryCatalog.PLATFORM_ARSENAL_CNC;
                    if (!_arsenalCncOutputIds.Contains(r.itemId))
                        _arsenalCncOutputIds.Add(r.itemId);
                    moved++;
                }
            }

            if (moved > 0)
            {
                _arsenalHandoffDone = true;
                ZedIndustryPlugin.LogInfo($"[Crossover Bridge] Handed off {moved} ZedArsenal gun/optic/mag recipes cleanly to hidden CNC Workbench 889670!");
            }
        }

        private static void TryUpgradeAeTerminalBuildRecipe(ItemManager im)
        {
            var gc = GameController.instance;
            if (gc == null) return;
            var r = gc.GetTerrainObjectRecipeDataById(889527);
            if (r == null || r.recipeItems == null) return;

            int idAlu = IndustryCatalog.IdOf(IndustryCatalog.G_INGOT_DURALUMIN);
            int idPcb = IndustryCatalog.IdOf(IndustryCatalog.G_PART_PCB);
            int idSi = IndustryCatalog.IdOf(IndustryCatalog.G_PART_SILICON_WAFER);
            int idLaptop = IndustryCatalog.ResolveVanillaItem(im, 1074, new[] { "笔记本电脑", "电脑" }, new[] { "Laptop" }, 1074);
            if (idAlu < 0 || idPcb < 0 || idSi < 0) return;

            r.recipeItems.Clear();
            void AddIng(int iid, int cnt)
            {
                if (iid < 0) return;
                var d = new RecipeItemData { itemId = iid, itemNumber = cnt };
                r.recipeItems.Add(d);
            }
            AddIng(idAlu, 4);
            AddIng(idPcb, 2);
            AddIng(idSi, 2);
            AddIng(idLaptop, 1);

            _aeRecipeUpgraded = true;
            ZedIndustryPlugin.LogInfo("[Crossover Bridge] Upgraded AETerminal (889527) recipe to ZedIndustry Duralumin + PCB + Silicon Wafer!");
        }

        internal static void AppendNemesisCorpseLoot(TerrainObject_Corpse corpse)
        {
            if (!IsZedNemesisPresent() || corpse == null || corpse.objectData == null) return;
            var im = ItemManager.instance;
            var inv = corpse.objectData.inventoryData;
            if (im == null || inv == null) return;

            string prop = corpse.objectData.GetProperty(0) ?? "";
            string cname = corpse.objectData.customName ?? "";
            string combined = prop + "|" + cname;

            void TryAdd(string guid, float chance)
            {
                if (UnityEngine.Random.value > chance) return;
                int id = IndustryCatalog.IdOf(guid);
                var attr = im.FindItemAttrById(id);
                if (attr == null) return;
                var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData { itemId = id, itemNumberFloat = 1f };
                item.itemId = id;
                item.itemNumberFloat = 1f;
                inv.TryAddItem(item, true, true);
            }

            if (combined.IndexOf("acid_spitter", StringComparison.OrdinalIgnoreCase) >= 0 || combined.IndexOf("熔铁", StringComparison.Ordinal) >= 0)
                TryAdd(IndustryCatalog.G_BIO_NEMESIS_GLAND, 1.0f);
            else if (combined.IndexOf("volt_hound", StringComparison.OrdinalIgnoreCase) >= 0 || combined.IndexOf("磁暴", StringComparison.Ordinal) >= 0)
                TryAdd(IndustryCatalog.G_BIO_NEMESIS_MARROW, 0.85f);
            else if (combined.IndexOf("behemoth", StringComparison.OrdinalIgnoreCase) >= 0 || combined.IndexOf("巨犀", StringComparison.Ordinal) >= 0)
                TryAdd(IndustryCatalog.G_BIO_NEMESIS_HORN, 0.90f);
            else if (combined.IndexOf("iron_", StringComparison.OrdinalIgnoreCase) >= 0 || combined.IndexOf("raider_welder", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                TryAdd(IndustryCatalog.G_INGOT_TITANIUM, 0.45f);
                TryAdd(IndustryCatalog.G_PART_PCB, 0.35f);
                TryAdd(IndustryCatalog.G_PART_WC_CORE, 0.40f);
            }
        }

        private static void EnsureRvReflectionReady()
        {
            if (_rvReflectInit) return;
            _rvReflectInit = true;
            try
            {
                Assembly rvAsm = null;
                var loaded = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < loaded.Length; i++)
                {
                    if (string.Equals(loaded[i].GetName().Name, "ZedRV", StringComparison.OrdinalIgnoreCase))
                    {
                        rvAsm = loaded[i];
                        break;
                    }
                }
                if (rvAsm == null) return;

                var tAtt = rvAsm.GetType("ZedRV.RvVehicleAttachment");
                var tRec = rvAsm.GetType("ZedRV.RvPersistentRecord");
                var tPersist = rvAsm.GetType("ZedRV.RvStatePersistence");
                if (tAtt == null || tRec == null) return;

                _rvPruneMethod = tAtt.GetMethod("PruneAndCollect", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                _rvPropVehicle = tAtt.GetProperty("Vehicle", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _rvPropRecord = tAtt.GetProperty("Record", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _rvPropIsParked = tAtt.GetProperty("IsParked", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                _rvRecBattery = tRec.GetProperty("BatteryWh");
                _rvRecMaxBattery = tRec.GetProperty("MaxBatteryWh");
                _rvRecCleanWater = tRec.GetProperty("CleanWaterLiters");
                _rvRecMaxWater = tRec.GetProperty("MaxWaterLiters");
            }
            catch { }
        }

        internal static float SampleNearbyRvWildernessPower(Vector2 pos, int z, out Vector2 rvPos)
        {
            rvPos = Vector2.zero;
            if (!IsZedRvPresent()) return 0f;
            EnsureRvReflectionReady();
            if (_rvPruneMethod == null || _rvPropVehicle == null || _rvPropRecord == null) return 0f;

            try
            {
                var pType = _rvPruneMethod.GetParameters()[0].ParameterType;
                var listObj = Activator.CreateInstance(pType);
                _rvPruneMethod.Invoke(null, new object[] { listObj });
                if (listObj is System.Collections.IList il)
                {
                    for (int i = 0; i < il.Count; i++)
                    {
                        var att = il[i];
                        bool parked = _rvPropIsParked != null && (bool)_rvPropIsParked.GetValue(att);
                        if (!parked) continue;
                        var veh = _rvPropVehicle.GetValue(att) as BasicVehicle;
                        var rec = _rvPropRecord.GetValue(att);
                        if (veh == null || rec == null) continue;
                        if (veh.vehicleData != null && veh.vehicleData.zLevel != z) continue;
                        if (Vector2.Distance(pos, veh.transform.position) > 14f) continue;
                        float bat = (float)_rvRecBattery.GetValue(rec);
                        if (bat > 20f)
                        {
                            rvPos = veh.transform.position;
                            return 480f;
                        }
                    }
                }
            }
            catch { }
            return 0f;
        }

        internal static void TickRvDockingPylon(TerrainObject obj, IndustryMachineDef def, MachineStateRecord rec, GridPowerStatus pwr, float dt)
        {
            if (!IsZedRvPresent() || !rec.PowerSwitchOn)
            {
                IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, false, 1f, MachineGlowState.Off, true);
                return;
            }
            EnsureRvReflectionReady();
            bool transferred = false;

            try
            {
                if (_rvPruneMethod != null && _rvPropVehicle != null && _rvPropRecord != null)
                {
                    var pType = _rvPruneMethod.GetParameters()[0].ParameterType;
                    var listObj = Activator.CreateInstance(pType);
                    _rvPruneMethod.Invoke(null, new object[] { listObj });
                    if (listObj is System.Collections.IList il)
                    {
                        Vector2 p = obj.transform.position;
                        for (int i = 0; i < il.Count; i++)
                        {
                            var att = il[i];
                            var veh = _rvPropVehicle.GetValue(att) as BasicVehicle;
                            var rRec = _rvPropRecord.GetValue(att);
                            if (veh == null || rRec == null) continue;
                            if (Vector2.Distance(p, veh.transform.position) > 10.5f) continue;

                            if (pwr.TotalSupplyW > 60f)
                            {
                                float curB = (float)_rvRecBattery.GetValue(rRec);
                                float maxB = (float)_rvRecMaxBattery.GetValue(rRec);
                                if (curB < maxB)
                                {
                                    _rvRecBattery.SetValue(rRec, Mathf.Min(maxB, curB + 28f * dt));
                                    transferred = true;
                                }
                            }
                            if (rec.WaterMl >= 25f)
                            {
                                float curW = (float)_rvRecCleanWater.GetValue(rRec);
                                float maxW = (float)_rvRecMaxWater.GetValue(rRec);
                                if (curW < maxW)
                                {
                                    float addL = Mathf.Min(maxW - curW, Mathf.Min(rec.WaterMl / 100f, 3.0f * dt));
                                    _rvRecCleanWater.SetValue(rRec, curW + addL);
                                    rec.WaterMl -= addL * 100f;
                                    transferred = true;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            bool hasPower = pwr.SpeedMultiplier > 0.05f || pwr.TotalSupplyW > 60f;
            MachineGlowState rvGlow = transferred
                ? MachineGlowState.RunningGreen
                : (hasPower ? (pwr.BrownoutYellowLight ? MachineGlowState.BrownoutYellow : MachineGlowState.RunningGreen) : MachineGlowState.Off);
            IndustryMachineRuntime.SyncAndReportVisual(obj, def, rec, transferred, 1f, rvGlow, true);
        }

        internal static bool HasNearbyRvForCharge(Vector2 pos, int z, float radius, out float missingWh)
        {
            missingWh = 0f;
            if (!IsZedRvPresent()) return false;
            EnsureRvReflectionReady();
            if (_rvPruneMethod == null || _rvPropVehicle == null || _rvPropRecord == null ||
                _rvRecBattery == null || _rvRecMaxBattery == null)
                return false;

            try
            {
                var pType = _rvPruneMethod.GetParameters()[0].ParameterType;
                var listObj = Activator.CreateInstance(pType);
                _rvPruneMethod.Invoke(null, new object[] { listObj });
                if (listObj is System.Collections.IList il)
                {
                    float bestMiss = 0f;
                    for (int i = 0; i < il.Count; i++)
                    {
                        var att = il[i];
                        var veh = _rvPropVehicle.GetValue(att) as BasicVehicle;
                        var rRec = _rvPropRecord.GetValue(att);
                        if (veh == null || rRec == null) continue;
                        if (veh.vehicleData != null && veh.vehicleData.zLevel != z) continue;
                        if (Vector2.Distance(pos, veh.transform.position) > radius) continue;

                        float curB = (float)_rvRecBattery.GetValue(rRec);
                        float maxB = (float)_rvRecMaxBattery.GetValue(rRec);
                        if (maxB - curB > bestMiss)
                            bestMiss = maxB - curB;
                    }
                    missingWh = bestMiss;
                    return bestMiss > 0.5f;
                }
            }
            catch { }
            return false;
        }

        internal static bool TryFastChargeNearbyRv(Vector2 pos, int z, float maxTransferWh,
            out float transferredWh, out float newRvWh, out float maxRvWh, float radius = 14f)
        {
            transferredWh = 0f;
            newRvWh = 0f;
            maxRvWh = 0f;
            if (!IsZedRvPresent() || maxTransferWh <= 0.05f) return false;
            EnsureRvReflectionReady();
            if (_rvPruneMethod == null || _rvPropVehicle == null || _rvPropRecord == null ||
                _rvRecBattery == null || _rvRecMaxBattery == null)
                return false;

            try
            {
                var pType = _rvPruneMethod.GetParameters()[0].ParameterType;
                var listObj = Activator.CreateInstance(pType);
                _rvPruneMethod.Invoke(null, new object[] { listObj });
                if (listObj is System.Collections.IList il)
                {
                    object bestRec = null;
                    float bestCur = 0f;
                    float bestMax = 0f;
                    float bestDist = float.MaxValue;

                    for (int i = 0; i < il.Count; i++)
                    {
                        var att = il[i];
                        var veh = _rvPropVehicle.GetValue(att) as BasicVehicle;
                        var rRec = _rvPropRecord.GetValue(att);
                        if (veh == null || rRec == null) continue;
                        if (veh.vehicleData != null && veh.vehicleData.zLevel != z) continue;
                        float d = Vector2.Distance(pos, veh.transform.position);
                        if (d > radius) continue;

                        float curB = (float)_rvRecBattery.GetValue(rRec);
                        float maxB = (float)_rvRecMaxBattery.GetValue(rRec);
                        if (maxB - curB > 0.25f && d < bestDist)
                        {
                            bestDist = d;
                            bestRec = rRec;
                            bestCur = curB;
                            bestMax = maxB;
                        }
                    }

                    if (bestRec != null)
                    {
                        float add = Mathf.Min(bestMax - bestCur, maxTransferWh);
                        if (add > 0.01f)
                        {
                            newRvWh = bestCur + add;
                            maxRvWh = bestMax;
                            transferredWh = add;
                            _rvRecBattery.SetValue(bestRec, newRvWh);
                            return true;
                        }
                    }
                }
            }
            catch { }
            return false;
        }
    }
}
