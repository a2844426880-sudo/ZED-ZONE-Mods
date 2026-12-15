using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedTitanMech
{
    internal enum TitanFuelConsumeKind
    {
        WholeItem = 0,
        VanillaFuelContainer = 1,
        DrainBatteryDurability = 2,
    }

    internal sealed class TitanFuelCandidate
    {
        public ItemData Item;
        public InventoryData OwnerInv;
        public string SourceLabel;
        public bool IsMechTrunk;
        public string DisplayName;
        public string CategoryTag;
        public int Priority;
        public bool SafeForAutoRefuel;
        public float EnergyPerUnit;
        public int StackCount;
        public TitanFuelConsumeKind Kind;
    }

    /// <summary>
    /// 泰坦机甲双模式动力能源系统：
    /// - 纯原版模式：识别并消耗可加油容器（汽油桶/柴油桶）、燃油材料、电池/载具电瓶、以及原版可燃物；
    /// - 《废土重工 (ZedIndustry)》联动模式：升级为高能工业能源体系，烧工业核燃料（同位素核电池/浓缩核燃料丸/乏燃料棒）、油料及工业高能燃材。
    /// 无任何硬 DLL 引用，完全基于运行时 ItemManager 物品检测动态切换。
    /// </summary>
    internal static class TitanPowerFuelSystem
    {
        internal const float EnergyPerVanillaFuelUnit = 12f;

        private static readonly int IdNucFuelPellet = BaseModData.ComputeRuntimeId("xiyue.industry.nuclear.fuel_pellet");
        private static readonly int IdNucRtgCell = BaseModData.ComputeRuntimeId("xiyue.industry.nuclear.rtg_cell");
        private static readonly int IdIndSporeResin = BaseModData.ComputeRuntimeId("xiyue.industry.raw.spore_resin");
        private static readonly int IdIndSmokelessPowder = BaseModData.ComputeRuntimeId("xiyue.industry.chem.smokeless_powder");
        private static readonly int IdIndIronwood = BaseModData.ComputeRuntimeId("xiyue.industry.raw.ironwood");

        internal static float GetMaxReactorFuel(string coreId)
        {
            if (string.Equals(coreId, "core_fusion", StringComparison.Ordinal)) return 1800f;
            if (string.Equals(coreId, "core_autoloader", StringComparison.Ordinal)) return 1300f;
            return 1000f;
        }

        internal static float GetFuelBurnMultiplier(string coreId)
        {
            return string.Equals(coreId, "core_fusion", StringComparison.Ordinal) ? 0.75f : 1.0f;
        }

        internal static bool IsIndustryModActive()
        {
            try
            {
                var im = ItemManager.instance;
                if (im == null || im.itemAttrDic == null) return false;
                return im.FindItemAttrById(IdNucFuelPellet) != null || im.FindItemAttrById(IdNucRtgCell) != null;
            }
            catch { return false; }
        }

        internal static string GetActiveFuelModeLabel()
        {
            return IsIndustryModActive()
                ? TitanL10n.L("工业·油/核", "工業·油/核", "Ind · Oil/Nuclear")
                : TitanL10n.L("原版·油/电/燃", "原版·油/電/燃", "Vanilla · Oil/Bat/Fuel");
        }

        internal static string GetActiveFuelHintText()
        {
            return IsIndustryModActive()
                ? TitanL10n.L(
                    "核燃料(核电池/燃料丸/乏燃料) · 汽油油料 · 工业高能燃材",
                    "核燃料(核電池/燃料丸/乏燃料) · 汽油油料 · 工業高能燃材",
                    "Nuclear Fuel (RTG/Pellets/Rods) · Gasoline · Ind Combustibles")
                : TitanL10n.L(
                    "汽油桶/燃油 · 车载电瓶/电池 · 木炭与可燃物",
                    "汽油桶/燃油 · 車載電瓶/電池 · 木炭與可燃物",
                    "Fuel Cans · Vehicle/Small Batteries · Charcoal & Wood");
        }

        private static string SafeAttrName(ItemAttr attr)
        {
            if (attr == null) return "";
            string s = attr.ItemName;
            if (string.IsNullOrEmpty(s)) s = attr.itemName_Runtime;
            if (string.IsNullOrEmpty(s)) s = attr.itemName;
            return s ?? "";
        }

        private static string SafeAttrEnName(ItemAttr attr)
        {
            if (attr == null) return "";
            return attr.ItemName_EN ?? attr.itemName ?? "";
        }

        private static bool ContainsAnyKeyword(string text, string[] keys)
        {
            if (string.IsNullOrEmpty(text) || keys == null) return false;
            for (int i = 0; i < keys.Length; i++)
            {
                if (!string.IsNullOrEmpty(keys[i]) && text.IndexOf(keys[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            return false;
        }

        internal static List<TitanFuelCandidate> CollectFuelCandidates(TitanMechAttachment mech, List<InventoryData> invs)
        {
            var result = new List<TitanFuelCandidate>(24);
            if (invs == null || invs.Count == 0) return result;
            var im = ItemManager.instance;
            if (im == null) return result;

            bool indMode = IsIndustryModActive();
            string coreId = mech?.Loadout?.CoreId ?? "core_diesel";
            float nuclearMult = string.Equals(coreId, "core_fusion", StringComparison.Ordinal) ? 1.40f : 1.0f;
            float oilMult = string.Equals(coreId, "core_diesel", StringComparison.Ordinal) ? 1.30f : 1.0f;
            IntPtr mechTrunkPtr = mech?.Vehicle?.vehicleData?.inventoryData != null
                ? mech.Vehicle.vehicleData.inventoryData.Pointer
                : IntPtr.Zero;

            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null || inv.isLocked) continue;
                string srcLbl = TitanFactoryManager.GetInventorySourceLabel(inv, i);
                bool isTrunk = mechTrunkPtr != IntPtr.Zero && inv.Pointer == mechTrunkPtr;

                for (int j = 0; j < inv.itemList.Count; j++)
                {
                    var it = inv.itemList[j];
                    if (it == null || it.itemId < 0 || TitanFactoryManager.IsItemLockedByMod(it)) continue;
                    if (TitanModularCatalog.PartsByItemId.ContainsKey(it.itemId) || TitanModularCatalog.AmmosByItemId.ContainsKey(it.itemId))
                        continue;

                    var attr = im.FindItemAttrById(it.itemId);
                    if (attr == null) continue;

                    var cand = ClassifyCandidate(it, attr, inv, srcLbl, isTrunk, indMode, nuclearMult, oilMult);
                    if (cand != null) result.Add(cand);
                }
            }

            result.Sort((a, b) =>
            {
                int p = a.Priority.CompareTo(b.Priority);
                if (p != 0) return p;
                if (a.IsMechTrunk != b.IsMechTrunk) return a.IsMechTrunk ? -1 : 1;
                return b.EnergyPerUnit.CompareTo(a.EnergyPerUnit);
            });
            return result;
        }

        private static TitanFuelCandidate ClassifyCandidate(
            ItemData it,
            ItemAttr attr,
            InventoryData inv,
            string srcLbl,
            bool isMechTrunk,
            bool indMode,
            float nuclearMult,
            float oilMult)
        {
            string nmCn = SafeAttrName(attr);
            string nmEn = SafeAttrEnName(attr);
            int stack = Mathf.Max(1, Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat)));
            string dispName = TitanL10n.IsEnglish
                ? (!string.IsNullOrEmpty(nmEn) ? nmEn : nmCn)
                : (!string.IsNullOrEmpty(nmCn) ? nmCn : nmEn);
            if (string.IsNullOrEmpty(dispName)) dispName = TitanL10n.L($"物品#{it.itemId}", $"物品#{it.itemId}", $"Item#{it.itemId}");

            // 1. Liquid fuel containers (Gasoline cans / diesel jerrycans) - valid in both modes
            if (attr.itemType == ItemType.Container)
            {
                try
                {
                    if (VehicleFuelTransfer.IsFuelContainer(it) && VehicleFuelTransfer.HasLiquidProperties(it))
                    {
                        var ca = VehicleFuelTransfer.GetContainerAttr(it);
                        float totalCap = ca != null ? ca.totalCapacity : 0f;
                        float availSpace = VehicleFuelTransfer.GetAvailableCapacity(it);
                        if (totalCap > 1f && availSpace >= totalCap - 0.5f)
                            return null;

                        float remRatio = totalCap > 1f ? Mathf.Clamp01((totalCap - availSpace) / totalCap) : 0.6f;
                        float estUnits = totalCap > 200f
                            ? Mathf.Clamp((totalCap - availSpace) * 0.02f, 15f, 100f)
                            : Mathf.Clamp(remRatio * 60f, 15f, 100f);
                        float estEnergy = Mathf.Round(estUnits * EnergyPerVanillaFuelUnit * oilMult);

                        return new TitanFuelCandidate
                        {
                            Item = it,
                            OwnerInv = inv,
                            SourceLabel = srcLbl,
                            IsMechTrunk = isMechTrunk,
                            DisplayName = $"{dispName} ({remRatio * 100f:F0}%)",
                            CategoryTag = TitanL10n.L("油料", "油料", "Fuel"),
                            Priority = indMode ? 2 : 1,
                            SafeForAutoRefuel = true,
                            EnergyPerUnit = estEnergy,
                            StackCount = 1,
                            Kind = TitanFuelConsumeKind.VanillaFuelContainer,
                        };
                    }
                }
                catch { }
                return null;
            }

            if (indMode)
            {
                // 2A. Industry mode: nuclear fuels (highest priority)
                if (it.itemId == IdNucRtgCell)
                {
                    return new TitanFuelCandidate
                    {
                        Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                        CategoryTag = TitanL10n.L("核能", "核能", "Nuclear"), Priority = 1, SafeForAutoRefuel = true,
                        EnergyPerUnit = 1500f * nuclearMult, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                    };
                }
                if (it.itemId == IdNucFuelPellet)
                {
                    return new TitanFuelCandidate
                    {
                        Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                        CategoryTag = TitanL10n.L("核能", "核能", "Nuclear"), Priority = 1, SafeForAutoRefuel = true,
                        EnergyPerUnit = 800f * nuclearMult, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                    };
                }
                if (attr.itemType == ItemType.Material &&
                    (it.itemId == 278 || ContainsAnyKeyword(nmCn, new[] { "乏燃料", "燃料棒", "铀" }) || ContainsAnyKeyword(nmEn, new[] { "Spent Fuel", "Fuel Rod" })))
                {
                    return new TitanFuelCandidate
                    {
                        Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                        CategoryTag = TitanL10n.L("核能", "核能", "Nuclear"), Priority = 1, SafeForAutoRefuel = true,
                        EnergyPerUnit = 420f * nuclearMult, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                    };
                }

                // 2B. Solid/material oil & fuel items
                if (attr.itemType == ItemType.Material &&
                    (it.itemId == 210 || ContainsAnyKeyword(nmCn, new[] { "汽油", "柴油", "燃油", "焦油" }) || ContainsAnyKeyword(nmEn, new[] { "Gasoline", "Diesel", "Fuel" })))
                {
                    return new TitanFuelCandidate
                    {
                        Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                        CategoryTag = TitanL10n.L("油料", "油料", "Fuel"), Priority = 2, SafeForAutoRefuel = true,
                        EnergyPerUnit = 160f * oilMult, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                    };
                }

                // 2C. Industrial high-energy combustibles
                if (it.itemId == IdIndSporeResin || it.itemId == IdIndSmokelessPowder || it.itemId == IdIndIronwood ||
                    (attr.itemType == ItemType.Material && (it.itemId == 6 || ContainsAnyKeyword(nmCn, new[] { "木炭", "煤炭", "焦炭" }) || ContainsAnyKeyword(nmEn, new[] { "Charcoal", "Coal" }))))
                {
                    float eVal = it.itemId == IdIndSporeResin ? 110f : (it.itemId == IdIndSmokelessPowder ? 90f : (it.itemId == IdIndIronwood ? 75f : 65f));
                    return new TitanFuelCandidate
                    {
                        Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                        CategoryTag = TitanL10n.L("工业燃材", "工業燃材", "Ind Fuel"), Priority = 3, SafeForAutoRefuel = false,
                        EnergyPerUnit = eVal, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                    };
                }
                return null;
            }

            // 3. Pure Vanilla Mode: Oil materials + Batteries/Power + Combustibles
            if (attr.itemType == ItemType.Material &&
                (it.itemId == 210 || ContainsAnyKeyword(nmCn, new[] { "汽油", "柴油", "燃油" }) || ContainsAnyKeyword(nmEn, new[] { "Gasoline", "Diesel", "Fuel" })))
            {
                return new TitanFuelCandidate
                {
                    Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                    CategoryTag = TitanL10n.L("油料", "油料", "Fuel"), Priority = 1, SafeForAutoRefuel = true,
                    EnergyPerUnit = 160f * oilMult, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                };
            }

            bool hasVehBat = attr.itemFeatures != null && attr.itemFeatures.Contains(ItemFeatureType.VehicleBattery);
            bool hasBat = attr.itemFeatures != null && attr.itemFeatures.Contains(ItemFeatureType.Battery);
            if ((hasVehBat || hasBat) && it.durability > 1f)
            {
                float fullE;
                if (hasVehBat)
                {
                    fullE = 380f;
                }
                else
                {
                    float wh = 0f;
                    try { wh = ItemData.GetBatteryEnergy(it); } catch { wh = 0f; }
                    float durScale = Mathf.Clamp(it.durability / 100f, 0.02f, 1f);
                    float fullWh = wh > 0.5f ? (wh / durScale) : 25f;
                    fullE = Mathf.Clamp(fullWh * 4.5f, 80f, 360f);
                }
                float availE = fullE * Mathf.Clamp01(it.durability / 100f);
                if (availE < 3f) return null;

                return new TitanFuelCandidate
                {
                    Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk,
                    DisplayName = $"{dispName} ({it.durability:F0}%)",
                    CategoryTag = TitanL10n.L("电力", "電力", "Battery"), Priority = 2, SafeForAutoRefuel = true,
                    EnergyPerUnit = Mathf.Round(availE), StackCount = 1, Kind = TitanFuelConsumeKind.DrainBatteryDurability,
                };
            }

            if (attr.itemType == ItemType.Material &&
                (ContainsAnyKeyword(nmCn, new[] { "高功率供电模块", "蓄电池", "电瓶" }) || ContainsAnyKeyword(nmEn, new[] { "Power Supply", "Battery" })))
            {
                return new TitanFuelCandidate
                {
                    Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                    CategoryTag = TitanL10n.L("电力", "電力", "Power"), Priority = 2, SafeForAutoRefuel = true,
                    EnergyPerUnit = 180f, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                };
            }

            if (attr.itemType == ItemType.Material && attr.itemFeatures != null && attr.itemFeatures.Contains(ItemFeatureType.Combustible))
            {
                bool isCharcoal = it.itemId == 6 || ContainsAnyKeyword(nmCn, new[] { "木炭", "煤炭", "焦炭", "酒精", "蜡" }) || ContainsAnyKeyword(nmEn, new[] { "Charcoal", "Coal", "Alcohol" });
                bool isWood = ContainsAnyKeyword(nmCn, new[] { "木", "柴", "板", "枝" }) || ContainsAnyKeyword(nmEn, new[] { "Wood", "Plank", "Log", "Stick" });
                float eVal = isCharcoal ? 70f : (isWood ? 35f : 22f);
                bool autoSafe = isCharcoal && isMechTrunk;

                return new TitanFuelCandidate
                {
                    Item = it, OwnerInv = inv, SourceLabel = srcLbl, IsMechTrunk = isMechTrunk, DisplayName = dispName,
                    CategoryTag = TitanL10n.L("可燃物", "可燃物", "Burnable"), Priority = 3, SafeForAutoRefuel = autoSafe,
                    EnergyPerUnit = eVal, StackCount = stack, Kind = TitanFuelConsumeKind.WholeItem,
                };
            }

            return null;
        }

        internal static bool ConsumeSingleCandidate(TitanMechAttachment mech, TitanFuelCandidate cand, out float gained, out string consumedDesc)
        {
            gained = 0f;
            consumedDesc = "";
            if (mech == null || cand == null || cand.Item == null || cand.OwnerInv == null) return false;
            if (cand.OwnerInv.isLocked || TitanFactoryManager.IsItemLockedByMod(cand.Item)) return false;

            float maxFuel = mech.MaxReactorFuel;
            float missing = Mathf.Max(0f, maxFuel - mech.ReactorFuel);
            if (missing <= 1f) return false;

            string coreId = mech.Loadout?.CoreId ?? "core_diesel";
            float oilMult = string.Equals(coreId, "core_diesel", StringComparison.Ordinal) ? 1.30f : 1.0f;

            if (cand.Kind == TitanFuelConsumeKind.VanillaFuelContainer)
            {
                var veh = mech.GetVehicle();
                var vd = veh?.vehicleData;
                var ft = veh?.fuelTankData;
                if (vd == null || ft == null) return false;

                float origTankSize = vd.vehicleFuelTankSize;
                float origFuel = ft.fuel;
                float needVehUnits = Mathf.Clamp(missing / (EnergyPerVanillaFuelUnit * oilMult), 1f, 200f);
                float pulled = 0f;
                try
                {
                    vd.vehicleFuelTankSize = needVehUnits;
                    ft.fuel = 0f;
                    pulled = VehicleFuelTransfer.AddFuelFromContainer(vd, ft, cand.Item);
                    if (pulled <= 0.001f && ft.fuel > 0.001f) pulled = ft.fuel;
                }
                catch { pulled = 0f; }
                finally
                {
                    vd.vehicleFuelTankSize = origTankSize;
                    ft.fuel = origFuel;
                }

                if (pulled <= 0.001f) return false;

                gained = Mathf.Min(missing, pulled * EnergyPerVanillaFuelUnit * oilMult);
                mech.AddReactorFuel(gained);
                TitanFactoryManager.NotifyInventoryMutated(cand.OwnerInv, cand.Item, false);
                consumedDesc = TitanL10n.L($"抽取 {cand.DisplayName} (+{gained:F0})", $"抽取 {cand.DisplayName} (+{gained:F0})", $"Siphoned {cand.DisplayName} (+{gained:F0})");
                return true;
            }

            if (cand.Kind == TitanFuelConsumeKind.DrainBatteryDurability)
            {
                float curDur = Mathf.Clamp(cand.Item.durability, 0f, 100f);
                if (curDur <= 0.5f) return false;

                float curAvail = Mathf.Max(1f, cand.EnergyPerUnit);
                float fullEst = curAvail / Mathf.Max(0.01f, curDur / 100f);
                float needFrac = Mathf.Clamp01(missing / Mathf.Max(1f, fullEst));
                float takeDur = Mathf.Min(curDur, Mathf.Max(1f, needFrac * 100f));
                cand.Item.durability = Mathf.Max(0f, curDur - takeDur);
                gained = Mathf.Min(missing, fullEst * (takeDur / 100f));

                mech.AddReactorFuel(gained);
                TitanFactoryManager.NotifyInventoryMutated(cand.OwnerInv, cand.Item, false);
                consumedDesc = TitanL10n.L($"抽电 {cand.DisplayName} (+{gained:F0})", $"抽電 {cand.DisplayName} (+{gained:F0})", $"Drained {cand.DisplayName} (+{gained:F0})");
                return true;
            }

            // WholeItem consumption
            try
            {
                int qty = Mathf.RoundToInt(Mathf.Max(1f, cand.Item.itemNumberFloat));
                if (qty > 1)
                {
                    cand.Item.itemNumberFloat = qty - 1;
                    TitanFactoryManager.NotifyInventoryMutated(cand.OwnerInv, cand.Item, false);
                }
                else
                {
                    if (!cand.OwnerInv.RemoveItem(cand.Item, true)) return false;
                    TitanFactoryManager.NotifyInventoryMutated(cand.OwnerInv, cand.Item, false);
                }
                gained = Mathf.Min(missing, cand.EnergyPerUnit);
                mech.AddReactorFuel(gained);
                consumedDesc = TitanL10n.L($"投入 {cand.DisplayName} ×1 (+{gained:F0})", $"投入 {cand.DisplayName} ×1 (+{gained:F0})", $"Loaded {cand.DisplayName} ×1 (+{gained:F0})");
                return true;
            }
            catch { return false; }
        }

        internal static bool AutoRefuelMech(TitanMechAttachment mech, List<InventoryData> invs, out string summaryMsg)
        {
            if (mech == null)
            {
                summaryMsg = TitanL10n.L("未检测到机甲实体。", "未檢測到機甲實體。", "No mech detected.");
                return false;
            }
            if (mech.ReactorFuel >= mech.MaxReactorFuel * 0.98f)
            {
                summaryMsg = TitanL10n.L("泰坦能源炉已处于饱满状态（≥ 98%）。", "泰坦能源爐已處於飽滿狀態（≥ 98%）。", "Reactor fuel is already full (>= 98%).");
                return false;
            }

            var cands = CollectFuelCandidates(mech, invs);
            if (cands.Count == 0)
            {
                summaryMsg = TitanL10n.L(
                    $"未检测到可用能源（当前模式【{GetActiveFuelModeLabel()}】支持：{GetActiveFuelHintText()}）。",
                    $"未檢測到可用能源（當前模式【{GetActiveFuelModeLabel()}】支援：{GetActiveFuelHintText()}）。",
                    $"No compatible fuel found ({GetActiveFuelModeLabel()} supports: {GetActiveFuelHintText()}).");
                return false;
            }

            float totalGained = 0f;
            int ops = 0;
            bool hasManualOnly = false;
            for (int guard = 0; guard < 40 && mech.ReactorFuel < mech.MaxReactorFuel * 0.98f; guard++)
            {
                cands = CollectFuelCandidates(mech, invs);
                TitanFuelCandidate pick = null;
                for (int i = 0; i < cands.Count; i++)
                {
                    if (cands[i].SafeForAutoRefuel) { pick = cands[i]; break; }
                    hasManualOnly = true;
                }
                if (pick == null) break;
                if (!ConsumeSingleCandidate(mech, pick, out float gained, out _)) break;
                totalGained += gained;
                ops++;
            }

            if (ops <= 0)
            {
                summaryMsg = hasManualOnly
                    ? TitanL10n.L("仅检测到木柴/可燃燃材（防误烧建筑木料已跳过一键加注），请点开【选燃料】手动投入。", "僅檢測到木柴/可燃燃材（防誤燒建築木料已跳過一鍵加注），請點開【選燃料】手動投入。", "Only wood/combustibles found (auto-refuel skipped to save building lumber). Select manually.")
                    : TitanL10n.L("所选能源容器已空或电池电量耗尽。", "所選能源容器已空或電池電量耗盡。", "Selected fuel cans are empty or batteries drained.");
                return false;
            }

            summaryMsg = TitanL10n.L(
                $"加注完成！消耗 {ops} 次能源补给，恢复 +{totalGained:F0} 动力（当前 {mech.ReactorFuelRatio * 100f:F0}%）。",
                $"加注完成！消耗 {ops} 次能源補給，恢復 +{totalGained:F0} 動力（當前 {mech.ReactorFuelRatio * 100f:F0}%）。",
                $"Refuel complete! +{totalGained:F0} fuel from {ops} ops (now {mech.ReactorFuelRatio * 100f:F0}%).");
            return true;
        }

        internal static bool TryGridChargeOnGantry(TitanMechAttachment mech, TitanFactoryPowerInfo pInfo, out string msg)
        {
            if (mech == null)
            {
                msg = TitanL10n.L("龙门架内暂无停靠机甲。", "龍門架內暫無停靠機甲。", "No mech docked inside gantry.");
                return false;
            }
            if (pInfo == null || !pInfo.IsPowered)
            {
                msg = TitanL10n.L("基地龙门架未接入通电电网（16m 内无运行中的发电机或储能），无法直充！", "基地龍門架未接入通電電網（16m 內無運行中的發電機或儲能），無法直充！", "Gantry lacks base power within 16m!");
                return false;
            }

            bool indMode = IsIndustryModActive();
            float targetRatio = indMode ? 0.35f : 1.00f;
            float maxF = mech.MaxReactorFuel;
            float targetF = maxF * targetRatio;
            if (mech.ReactorFuel >= targetF - 1f)
            {
                msg = indMode
                    ? TitanL10n.L("工业模式下龙门架电网最多应急充至 35% 动力，请加注油料或核燃料灌满！", "工業模式下龍門架電網最多應急充至 35% 動力，請加注油料或核燃料灌滿！", "Industry mode caps grid charge at 35% — add oil or nuclear fuel to top up!")
                    : TitanL10n.L("机甲动力能源已处于满电状态！", "機甲動力能源已處於滿電狀態！", "Titan reactor power is already at 100%!");
                return false;
            }

            float delta = targetF - mech.ReactorFuel;
            mech.AddReactorFuel(delta);
            msg = indMode
                ? TitanL10n.L($"已通过基地电网应急补电至 35%（+{delta:F0} 动力，高功率续航请加注油/核燃料）。", $"已通過基地電網應急補電至 35%（+{delta:F0} 動力，高功率續航請加注油/核燃料）。", $"Grid emergency-charged to 35% (+{delta:F0} fuel).")
                : TitanL10n.L($"已通过基地电网为泰坦能源炉充满至 100%（+{delta:F0} 动力）！", $"已通過基地電網為泰坦能源爐充滿至 100%（+{delta:F0} 動力）！", $"Grid charged Titan reactor to 100% (+{delta:F0} fuel)!");
            return true;
        }
    }
}
