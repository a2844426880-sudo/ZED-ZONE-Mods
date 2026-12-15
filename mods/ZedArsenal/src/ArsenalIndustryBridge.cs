using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedArsenal
{
    /// <summary>
    /// ZedIndustry 废土重工软联动桥梁（零硬依赖）与双套描述切换引擎：
    /// - Set A（独立无剧透模式，未装 ZedIndustry 且未开启调试强制解锁）：
    ///   所有定制/原版制式枪械、军用重甲/防化服/外骨骼/夜视仪/塔盾保持「纯搜刮获取」，12 件联动独占物品保持 hiddenItem 隐藏，
    ///   且全部基础物品简介、配件适用弹药列表与提示文本均不泄露任何联动武器/弹药/重工名称。
    /// - Set B（废土重工联动模式，检测到 ZedIndustry 或调试强开）：
    ///   1. 解除 12 件独占物品隐藏并注册重工产线配方与交叉适用弹药清单；
    ///   2. 开放 14 把定制枪 + 14 把原版枪 + 16 套军用护甲 + 批量弹药工业产线；
    ///   3. 动态将相关枪械、弹药、配件、军规防具切换为「重工联动版」中英文简介。
    /// </summary>
    internal static class ArsenalIndustryBridge
    {
        internal const string GUID_IND_IRONWOOD = "xiyue.industry.raw.ironwood";
        internal const string GUID_IND_DURALUMIN = "xiyue.industry.ingot.duralumin";
        internal const string GUID_IND_BRASS = "xiyue.industry.ingot.brass";
        internal const string GUID_IND_LEAD_PLATE = "xiyue.industry.ingot.lead_plate";
        internal const string GUID_IND_SPRING_STEEL = "xiyue.industry.ingot.spring_steel";
        internal const string GUID_IND_TITANIUM = "xiyue.industry.ingot.titanium";
        internal const string GUID_IND_TUNGSTEN_CARBIDE = "xiyue.industry.ingot.tungsten_carbide";
        internal const string GUID_IND_VULCANIZED_RUBBER = "xiyue.industry.chem.vulcanized_rubber";
        internal const string GUID_IND_ARAMID_FIBER = "xiyue.industry.chem.aramid_fiber";
        internal const string GUID_IND_SMOKELESS_POWDER = "xiyue.industry.chem.smokeless_powder";
        internal const string GUID_IND_SILICON_WAFER = "xiyue.industry.part.silicon_wafer";
        internal const string GUID_IND_PCB_BOARD = "xiyue.industry.part.pcb_board";
        internal const string GUID_IND_HV_CABLE = "xiyue.industry.part.hv_cable";
        internal const string GUID_IND_PRECISION_GEARBOX = "xiyue.industry.part.precision_gearbox";
        internal const string GUID_IND_COMPOSITE_ARMOR_PLATE = "xiyue.industry.part.composite_armor_plate";
        internal const string GUID_IND_BRASS_STRIP = "xiyue.industry.part.brass_strip";
        internal const string GUID_IND_TUNGSTEN_AP_CORE = "xiyue.industry.part.tungsten_ap_core";
        internal const string GUID_IND_RTG_CELL = "xiyue.industry.nuclear.rtg_cell";
        internal const string GUID_IND_LIVING_CHITIN = "xiyue.industry.bio.living_chitin";
        internal const string GUID_IND_NEURAL_BUNDLE = "xiyue.industry.bio.neural_bundle";
        internal const string GUID_IND_FERRO_ACID_ENZYME = "xiyue.industry.bio.ferro_acid_enzyme";
        internal const string GUID_IND_NEMESIS_ACID_GLAND = "xiyue.industry.bio.nemesis_acid_gland";
        internal const string GUID_IND_NEMESIS_VOLT_MARROW = "xiyue.industry.bio.nemesis_volt_marrow";
        internal const string GUID_IND_NEMESIS_BEHEMOTH_HORN = "xiyue.industry.bio.nemesis_behemoth_horn";

        private static readonly List<int> _bridgeUnlockIds = new List<int>();
        private static readonly HashSet<int> _bridgeUnlockSet = new HashSet<int>();
        private static readonly HashSet<(int itemId, CraftPlatform platform, int outputCount)> _bridgeRecipeKeys =
            new HashSet<(int, CraftPlatform, int)>();
        private static readonly List<RecipeData> _bridgeCreatedRecipes = new List<RecipeData>();
        private static readonly HashSet<IntPtr> _bridgeCreatedRecipePtrs = new HashSet<IntPtr>();
        private static readonly List<(RecipeData recipe, IntPtr ptr, int origDiff, int origSort)> _modifiedReloaderOriginals =
            new List<(RecipeData, IntPtr, int, int)>();
        private static readonly HashSet<IntPtr> _modifiedReloaderPtrs = new HashSet<IntPtr>();
        private static readonly Dictionary<int, int> _reloaderCountByItem = new Dictionary<int, int>();
        private static int _lastReloaderCountScanSize = -1;
        private static int _lastAlignedRecipeListCount = -1;

        private static bool _lastUnlockedState;
        private static bool _hasSyncedOnce;
        private static int _lastAttrCount = -1;

        internal static bool IsIndustryModDetectedEarly()
        {
            if (ZedArsenalPlugin.CfgEnableIndustryBridge != null && !ZedArsenalPlugin.CfgEnableIndustryBridge.Value)
                return false;
            if (ZedArsenalPlugin.CfgForceUnlockIndustryCrossoverRecipes != null &&
                ZedArsenalPlugin.CfgForceUnlockIndustryCrossoverRecipes.Value)
                return true;

            try
            {
                var im = ItemManager.instance;
                if (IsIndustryModPresent(im)) return true;
            }
            catch { }

            try
            {
                if (IL2CPPChainloader.Instance != null &&
                    IL2CPPChainloader.Instance.Plugins != null &&
                    IL2CPPChainloader.Instance.Plugins.ContainsKey("com.xiyue.zedzone.industry"))
                {
                    return true;
                }
            }
            catch { }

            try
            {
                string dllPath = Path.Combine(Paths.GameRootPath, "Mods", "ZedIndustry", "ZedIndustry.dll");
                if (File.Exists(dllPath)) return true;
            }
            catch { }

            try
            {
                string modsRoot = ModLoader.ModsRootPath;
                if (!string.IsNullOrEmpty(modsRoot) && Directory.Exists(modsRoot))
                {
                    string[] subDirs = Directory.GetDirectories(modsRoot);
                    for (int i = 0; i < subDirs.Length; i++)
                    {
                        if (Directory.GetDirectories(subDirs[i], "xiyue.industry.*").Length > 0)
                        {
                            return true;
                        }
                    }
                }
            }
            catch { }

            return false;
        }

        internal static bool IsIndustryModPresent(ItemManager im)
        {
            if (im == null || im.itemAttrDic == null) return false;
            int idSteel = BaseModData.ComputeRuntimeId(GUID_IND_SPRING_STEEL);
            int idBrass = BaseModData.ComputeRuntimeId(GUID_IND_BRASS);
            int idPowder = BaseModData.ComputeRuntimeId(GUID_IND_SMOKELESS_POWDER);
            int idPcb = BaseModData.ComputeRuntimeId(GUID_IND_PCB_BOARD);
            return idSteel > 10000 && im.itemAttrDic.ContainsKey(idSteel) &&
                   idBrass > 10000 && im.itemAttrDic.ContainsKey(idBrass) &&
                   idPowder > 10000 && im.itemAttrDic.ContainsKey(idPowder) &&
                   idPcb > 10000 && im.itemAttrDic.ContainsKey(idPcb);
        }

        internal static bool IsCrossoverUnlocked(ItemManager im)
        {
            if (ZedArsenalPlugin.CfgEnableIndustryBridge != null && !ZedArsenalPlugin.CfgEnableIndustryBridge.Value)
                return false;
            bool forced = ZedArsenalPlugin.CfgForceUnlockIndustryCrossoverRecipes != null &&
                          ZedArsenalPlugin.CfgForceUnlockIndustryCrossoverRecipes.Value;
            return IsIndustryModPresent(im) || forced;
        }

        private static int ResolveMaterial(ItemManager im, string industryGuid, int fallbackVanillaId)
        {
            if (im != null && im.itemAttrDic != null && !string.IsNullOrEmpty(industryGuid))
            {
                int id = BaseModData.ComputeRuntimeId(industryGuid);
                if (id > 10000 && im.itemAttrDic.ContainsKey(id)) return id;
            }
            return fallbackVanillaId;
        }

        internal static void SyncAll(ItemManager im)
        {
            if (im == null || im.itemAttrDic == null) return;

            bool industryPresent = IsIndustryModPresent(im);
            bool unlocked = IsCrossoverUnlocked(im);
            int count = im.itemAttrDic.Count;

            if (_hasSyncedOnce && _lastUnlockedState == unlocked && _lastAttrCount == count)
            {
                return;
            }

            ArsenalArmorSystem.SyncCrossoverPlateVisibility(im);

            _hasSyncedOnce = true;
            _lastUnlockedState = unlocked;
            _lastAttrCount = count;

            if (ZedArsenalPlugin.CfgEnableGunsmithRecipes != null && ZedArsenalPlugin.CfgEnableGunsmithRecipes.Value)
            {
                ArsenalOverhaulCore.StripVanillaHighTierRecipesOnce(im);
            }

            int[] crossoverIds =
            {
                Phase2PilotContent.IdGunIndGaussRail, Phase2PilotContent.IdGunIndMinigunVulcan,
                Phase2PilotContent.IdGunIndPulseLaser, Phase2PilotContent.IdGunIndAcidThrower,
                Phase2PilotContent.IdGunIndPlasmaPlx9, Phase2PilotContent.IdGunIndArcCannon,
                Phase2PilotContent.IdGunIndThermiteFlamer,
                Phase2PilotContent.IdAmmoIndTungstenDart, Phase2PilotContent.IdAmmoIndFusionCell,
                Phase2PilotContent.IdAmmoIndBioAcidCan,
                Phase2PilotContent.IdAmmoIndPlasmaCore, Phase2PilotContent.IdAmmoIndArcCap,
                Phase2PilotContent.IdAmmoIndThermiteFuel,
                Phase2PilotContent.IdMagIndVulcan300, Phase2PilotContent.IdMagIndGauss8,
                Phase2PilotContent.IdMagIndLaser40, Phase2PilotContent.IdMagIndAcid25,
                Phase2PilotContent.IdMagIndPlasma12, Phase2PilotContent.IdMagIndArc24,
                Phase2PilotContent.IdMagIndThermite40,
                Phase2PilotContent.IdPartIndOpticSmartFc, Phase2PilotContent.IdPartIndMuzzleMagCoil,
                Phase2PilotContent.IdPartIndGripServoGyro, Phase2PilotContent.IdPartIndStockHydraulic
            };

            if (!unlocked)
            {
                // 独立模式：彻底隐藏独占重武，并移除任何曾挂载的重工制造配方，同时强制清理外部提示词条（Set A 无剧透版）
                RollbackBridgeRecipes(im);
                for (int i = 0; i < crossoverIds.Length; i++)
                {
                    var attr = ArsenalOverhaulCore.TryGetAttr(im, crossoverIds[i]);
                    if (attr == null) continue;
                    attr.hiddenItem = true;
                    attr.generateItemInRoom = false;
                    attr.unlockByDefault = false;
                    attr.recipeDataAry = new Il2CppReferenceArray<RecipeData>(0);
                    ArsenalOverhaulCore.InvalidateDescCache(attr);
                }
                ApplyDualModeDescriptionsAndLinks(im, false);
                ZedArsenalPlugin.LogSource?.LogInfo("[ZedArsenal] 独立运行模式已就绪：全部枪械与军用护甲保持纯搜刮定位。");
                return;
            }

            // 联动模式：解除独占物品隐藏（仍禁止随机刷进民用箱，仅重工工台可造），并安装制造产线与联动描述（Set B）
            for (int i = 0; i < crossoverIds.Length; i++)
            {
                var attr = ArsenalOverhaulCore.TryGetAttr(im, crossoverIds[i]);
                if (attr == null) continue;
                attr.hiddenItem = false;
                attr.generateItemInRoom = false;
                attr.unlockByDefault = true;
                ArsenalOverhaulCore.InvalidateDescCache(attr);
            }

            int addedRecipes = InstallIndustryManufacturingLines(im);
            ApplyDualModeDescriptionsAndLinks(im, true);

            try
            {
                var gc = GameController.instance;
                var cd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
                if (cd != null) SyncCharacterUnlocks(cd);
            }
            catch { }

            string modeName = industryPresent ? "已连接 ZedIndustry 工业材质库" : "已启用调试强开联动模式（原版工业料兜底）";
            ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] {modeName}：解除 {crossoverIds.Length} 件独占军工重武/弹匣隐藏，并注册 {addedRecipes} 条制造配方！");
        }

        private readonly struct DualDescEntry
        {
            public readonly Func<int> GetId;
            public readonly string Guid;
            public readonly string NameCn;
            public readonly string NameEn;
            public readonly string DescCnStandalone;
            public readonly string DescEnStandalone;
            public readonly string DescCnLinked;
            public readonly string DescEnLinked;

            public DualDescEntry(
                Func<int> getId,
                string guid,
                string nameCn,
                string nameEn,
                string descCnA,
                string descEnA,
                string descCnB,
                string descEnB)
            {
                GetId = getId;
                Guid = guid;
                NameCn = nameCn;
                NameEn = nameEn;
                DescCnStandalone = descCnA;
                DescEnStandalone = descEnA;
                DescCnLinked = descCnB;
                DescEnLinked = descEnB;
            }
        }

        private static readonly DualDescEntry[] DUAL_MOD_DESCS = BuildDualModDescs();

        private static DualDescEntry[] BuildDualModDescs()
        {
            return new[]
            {
                // 4 种基础定制弹药（Set A 仅提常规武器与复装台；Set B 补全重工批量压弹产线与火神兼容）
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo762x51, Phase2PilotContent.GUID_AMMO_762X51,
                    "7.62x51mm NATO 弹药", "7.62x51mm NATO Ammo",
                    "北约标准全威力步枪弹，初速高、远距离存速与 3 级穿甲能力优异，适用于 SCAR-H 战斗步枪与 M240B 通用机枪，可在复装台用弹壳复装。",
                    "Full-power 7.62x51mm NATO cartridge with high velocity and level-3 penetration for the SCAR-H and M240B; reloadable from spent casings.",
                    "北约标准全威力步枪弹，初速高、3 级穿甲能力优异，适用于 SCAR-H、M240B 及联动重武「火神六管转管机枪（300发电动供弹箱）」；压弹机已解锁 25 发批量工业装弹产线。",
                    "Full-power 7.62x51mm NATO cartridge with level-3 penetration feeding SCAR-H, M240B, and the M134 Vulcan 300-round powered drum; 25-round bulk reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo762x54r, Phase2PilotContent.GUID_AMMO_762X54R,
                    "7.62x54mmR 弹药", "7.62x54mmR Ammo",
                    "经典的俄制凸缘全威力步枪/机枪弹，膛压充沛、3 级穿透力强悍，适用于 SVD、PKM 通用重机枪及莫辛-纳甘步枪，可在复装台回收弹壳压制。",
                    "Classic rimmed 7.62x54mmR full-power cartridge prized for high velocity and level-3 penetration across the SVD, PKM, and Mosin-Nagant.",
                    "经典的俄制凸缘全威力步枪/机枪弹，3 级穿甲强悍，适用于 SVD、PKM 与莫辛-纳甘；压弹机已解锁 25 发批量工业装弹产线。",
                    "Classic rimmed 7.62x54mmR full-power cartridge for SVD, PKM, and Mosin-Nagant; 25-round bulk industrial reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo545x39, Phase2PilotContent.GUID_AMMO_545X39,
                    "5.45x39mm 弹药", "5.45x39mm Ammo",
                    "小口径高速空腔杀伤步枪弹，初速平直、后坐轻微且兼具 2 级穿甲性能，专为 AN-94 突击步枪设计，可在复装台回收弹壳复装。",
                    "High-velocity 5.45x39mm cartridge combining flat trajectory, mild recoil, and level-2 armor penetration for the AN-94.",
                    "小口径高速空腔杀伤步枪弹，兼具 2 级穿甲性能，专为 AN-94 打造；压弹机已解锁 30 发批量工业装弹产线。",
                    "High-velocity 5.45x39mm cartridge with level-2 penetration for the AN-94; 30-round bulk industrial reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo57x28, Phase2PilotContent.GUID_AMMO_57X28,
                    "5.7x28mm 穿甲弹", "5.7x28mm AP Ammo",
                    "FN 研发的瓶颈小口径个人防卫穿甲弹，弹道平直迅疾、洞穿 2 级护甲，完美适配 FN P90 高容量顶置弹匣。",
                    "High-velocity bottleneck 5.7x28mm personal defense AP round engineered for the FN P90.",
                    "FN 瓶颈小口径穿甲弹，轻松洞穿 2 级护甲，完美适配 FN P90；压弹机已解锁 30 发批量工业装弹产线。",
                    "High-velocity 5.7x28mm AP round for the FN P90; 30-round bulk industrial reloading unlocked."),

                // 14 把常规定制枪（Set A 纯搜刮；Set B 追加重工简易/精密车床制造产线解锁信息）
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunVector45, Phase2PilotContent.GUID_GUN_VECTOR45,
                    ".45 短剑 Vector", "KRISS Vector .45 ACP",
                    "采用 Kriss Super V 异步下沉后坐力系统的紧凑型冲锋枪，以近乎恐怖的 1150 发/分射速倾泻 .45 ACP 重弹头（快慢机支持单发 / 3连发 / 全自动），全面开放枪口、瞄具、可拆尾托与下挂导轨，近战停止力极强但对重甲乏力（高阶商业/军用搜刮）。",
                    "Compact submachine gun using the Kriss Super V recoil-mitigation system with Semi / 3-Round Burst / Full-Auto selector and all 4 tactical attachment rails.",
                    "采用 Kriss Super V 异步下沉后坐力系统的紧凑型冲锋枪，1150 发/分高射速倾泻 .45 ACP（单发 / 3连发 / 全自动），全 4 槽开放改装；联动【简易车床】已开放军工制造。",
                    "Compact .45 ACP SMG with Semi / 3-Burst / Auto selector and full 4-slot modularity; industrial manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunBenelliM4, Phase2PilotContent.GUID_GUN_BENELLI_M4,
                    "贝纳利 M4", "Benelli M4 Super 90",
                    "采用双活塞导气自动系统的经典军用半自动战术霰弹枪，7+1 发管式弹仓配合可改装枪口（支持 Salvo 12 霰弹消音器）、光学瞄具、可拆枪托与下挂导轨，近战连喷火力凶猛可靠（高阶警/军用搜刮）。",
                    "Gas-operated semi-automatic 12-gauge tactical shotgun with a 7+1 tubular magazine and full 4-slot tactical modularity (supports Salvo 12 suppressors and underbarrel grips/lights).",
                    "双活塞导气半自动 12 号战术霰弹枪，7+1 发管仓配合全 4 槽自由改装（支持 Salvo 12 与下挂握把枪灯）；联动【简易车床】已开放军工制造。",
                    "Gas-operated 7+1 12-gauge combat shotgun with full 4-slot modularity; industrial manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunScarH, Phase2PilotContent.GUID_GUN_SCAR_H,
                    "FN SCAR-H", "FN SCAR-H",
                    "发射 7.62x51mm 全威力北约弹的特种部队重型战斗步枪，兼具 3 级高穿甲与扎实的单发毁伤；全面开放枪口、光学瞄具、可拆尾托与下挂导轨（支持两脚架与前握把），仅出现于高级军事搜刮点。",
                    "Heavy special-forces battle rifle in 7.62x51mm NATO delivering level-3 armor penetration and full 4-slot modularity including heavy muzzle brakes and bipods.",
                    "7.62x51mm NATO 特战重型战斗步枪，兼具 3 级穿甲与全 4 槽自由改装（支持重制退器、两脚架与液压托）；联动【精密车床】已开放军工制造。",
                    "7.62x51mm NATO heavy battle rifle with level-3 penetration and full 4-slot modularity; industrial manufacturing unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunSvd, Phase2PilotContent.GUID_GUN_SVD,
                    "SVD 德拉贡诺夫", "SVD Dragunov",
                    "经典的半自动精确射手步枪，一体胡桃木镂空枪托锁定（不可拆托），开放枪口、俄系/通用光学瞄具与下挂两脚架/枪灯导轨；凭借 3 级穿甲与快速连狙节奏高效猎杀高威胁目标（高阶军区搜刮）。",
                    "Classic 7.62x54mmR designated marksman rifle with a locked integral walnut thumbhole stock, supporting muzzles, optics (including PSO-1M2), and underbarrel bipods or lights.",
                    "7.62x54mmR 精确射手步枪，一体镂空木托锁定（枪口/瞄具/下挂两脚架开放），3 级穿甲高速连狙；联动【精密车床】已开放军工制造。",
                    "7.62x54mmR semi-auto DMR with locked walnut stock and open muzzle, optic, and underbarrel rail; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunP90, Phase2PilotContent.GUID_GUN_P90,
                    "FN P90 冲锋枪", "FN P90 PDW",
                    "无托一体化构型个人防卫穿甲微冲（枪托与下挂一体锁定，仅可改装枪口与顶部光学瞄具），顶置 50 发 5.7x28mm 弹匣具备 2 级穿甲性能，快慢机支持单发 / 3连发 / 全自动，扫射极其平稳（军警搜刮）。",
                    "Bullpup 5.7x28mm PDW (integral monolithic stock & underbarrel; barrel & optic slots modifiable) with a 50-round top magazine, level-2 penetration, and Semi/3-Burst/Auto selector.",
                    "无托一体构型 5.7x28mm 穿甲微冲（枪口/瞄具开放，壳体与下挂锁定），顶置 50 发弹匣与单/3连/全自动切换；联动【精密车床】已开放军工制造。",
                    "Bullpup 5.7x28mm PDW with 50-round top magazine and Semi/3-Burst/Auto selector; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunAa12, Phase2PilotContent.GUID_GUN_AA12,
                    "AA-12 自动霰弹枪", "AA-12 Auto Shotgun",
                    "采用恒定后坐缓冲与一体包覆玻璃钢机匣的开膛待击全自动霰弹枪（一体壳体锁死枪托与下挂，开放枪口 Salvo 12 与光学瞄具槽），20 发 12 号弹鼓连射倾泻毁灭弹幕（高阶军事/金库搜刮）。",
                    "Open-bolt constant-recoil 12-gauge auto shotgun with monolithic polymer housing (barrel & optics modifiable; stock & underbarrel locked) fed by a 20-shell drum.",
                    "开膛待击 20 发弹鼓全自动霰弹枪（一体玻璃钢机匣锁死枪托/下挂，枪口 Salvo 12 与瞄具开放）；联动【精密车床】已开放军工制造。",
                    "Open-bolt 20-shell drum auto shotgun (barrel & optics modifiable); unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunAn94, Phase2PilotContent.GUID_GUN_AN94,
                    "AN-94 突击步枪", "AN-94 Abakan",
                    "搭载滑轮延迟后坐系统的特种 5.45x39mm 突击步枪：自带不可拆卸的标志性 8 字双室斜向制退器（开放瞄具、PT-1 等可拆托及下挂导轨），快慢机切至 2 连发时双弹以 1800 发/分同轴同点精准飞出。",
                    "Pulley-delayed 5.45x39mm assault rifle with a locked integral figure-8 brake (optics, stock, and underbarrel modifiable) delivering pinpoint co-axial 1800-RPM 2-round bursts.",
                    "5.45x39mm 特种突击步枪：自带 8 字制退器（瞄具/PT-1枪托/下挂导轨开放），独门 1800 发/分同轴同点 2 连发；联动【精密车床】已开放军工制造。",
                    "5.45x39mm rifle with locked figure-8 brake and co-axial 1800-RPM 2-round burst; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunAwm, Phase2PilotContent.GUID_GUN_AWM,
                    "AWM 狙击步枪", "Accuracy International AWM",
                    "英军橄榄绿一体拇指孔底盘重型栓动狙击步枪（枪托锁定，开放重型枪口、高倍瞄具与下挂脚架/枪灯），使用 .300 马格南全威力弹与 5 发钢匣，具备 4 级穿甲与极低散布（稀有军区搜刮）。",
                    "Olive-drab .300 WinMag bolt-action sniper on a locked thumbhole chassis (barrel, optics, and underbarrel bipod/light modifiable) with level-4 penetration.",
                    ".300 马格南重型栓动狙击（一体拇指孔托锁定，开放枪口/高倍镜/下挂脚架枪灯），4 级高穿甲远距锁点；联动【精密车床】已开放军工制造。",
                    ".300 WinMag heavy bolt-action sniper with open barrel, optic, and bipod/light rail; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunPkm, Phase2PilotContent.GUID_GUN_PKM,
                    "PKM 重机枪", "PKM General-Purpose Machine Gun",
                    "开膛待击的俄制 7.62x54mmR 通用重机枪（100 发绿铁弹链箱供弹，不+1发），原厂自带折叠钢制两脚架、速换重枪管与镂空木托（仅开放顶部瞄具槽），先天自带脚架稳定度与 3 级穿甲火力压制（军事禁区极稀有掉落）。",
                    "Open-bolt Russian 7.62x54mmR GPMG fed by a 100-round belt box; integral folding steel bipod, quick-change barrel, and walnut stock (optics slot modifiable) deliver innate sustained-fire stability.",
                    "俄制开膛待击 7.62x54mmR 通用重机枪，原厂自带折叠两脚架、速换重管与木托（顶部瞄具槽开放），自带稳定度与 3 级穿甲；联动【精密车床】已开放军工制造。",
                    "Open-bolt 7.62x54mmR GPMG with integral bipod, quick-change barrel, and optics rail; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunM240b, Phase2PilotContent.GUID_GUN_M240B,
                    "M240B 机枪", "M240B Medium Machine Gun",
                    "开膛待击的美军 7.62x51mm NATO 通用机枪（100 发狼棕弹链袋供弹，不+1发），原厂重型折叠两脚架、速换重枪管与液压重托一体锁定（仅开放顶部瞄具槽），自带脚架稳定加成，耐久超高且连射紧密（军事禁区稀有掉落）。",
                    "NATO open-bolt 7.62x51mm machine gun with a 100-round belt pouch; integral heavy folding bipod, quick-change barrel, and hydraulic stock (optics slot modifiable) ensure tight auto control.",
                    "美军开膛待击 7.62x51mm 通用机枪，原厂自带重型折叠脚架、速换重管与重托（顶部瞄具槽开放），超高耐久与稳定连射；联动【精密车床】已开放军工制造。",
                    "NATO open-bolt 7.62x51mm GPMG with integral heavy bipod, quick-change barrel, and optics rail; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunM82a1, Phase2PilotContent.GUID_GUN_M82A1,
                    "巴雷特 M82A1", "Barrett M82A1",
                    "采用枪管短后坐原理的 .50 BMG 半自动反器材重狙，一体钢制机匣与双室箭头制退器锁定（严禁加装任何消音器以免损毁枪机，开放顶部高倍瞄具与下挂 Harris 两脚架），10 发重型钢匣百米外半自动贯穿重甲（终局禁区极稀有掉落）。",
                    "Short-recoil semi-auto .50 BMG anti-materiel rifle with locked steel receiver and integral dual-chevron brake (suppressors prohibited; optics & Harris bipod modifiable).",
                    ".50 BMG 短后坐半自动反器材重狙，一体钢制机匣与双室箭头制退器锁定（禁装消音器，开放高倍镜与下挂重型脚架）；联动【精密车床】已开放军工制造。",
                    "Semi-auto .50 BMG anti-materiel sniper (suppressors prohibited; optics & Harris bipod open); unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunHk416, Phase2PilotContent.GUID_GUN_HK416,
                    "HK416 步枪", "Heckler & Koch HK416",
                    "德制短行程活塞精锐 5.56x45mm 突击步枪，兼备 640 高耐久与 2 级穿甲性能，全面开放枪口、瞄具、可拆尾托与下挂导轨（快慢机支持单发 / 3连发 / 全自动），通用标准 5.56 北约盒式弹匣（不支持 100 发重鼓）。",
                    "Short-stroke piston 5.56x45mm tactical rifle with Semi / 3-Burst / Auto selector, full 4-slot modularity, and standard STANAG magazine compatibility.",
                    "德制短行程活塞 5.56x45mm 精锐步枪（单发 / 3连发 / 全自动，全 4 槽自由改装），通用北约 5.56 盒式弹匣；联动【精密车床】已开放军工制造。",
                    "Short-stroke piston 5.56mm tactical rifle with 3-Burst selector and full 4-slot modularity; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunMosin, Phase2PilotContent.GUID_GUN_MOSIN,
                    "莫辛-纳甘", "Mosin-Nagant M91/30",
                    "修长整木樱桃红木枪身搭配直拉钢制枪栓的经典手动栓动步枪，内置 5 发固定弹仓逐发拇指压弹（全木枪身与枪口锁定，仅开放瞄具槽支持 PSO-1M2/LPVO/高倍狙击镜），发射 7.62x54mmR 弹爆发 3 级穿甲威能（民用/枪店即可寻获）。",
                    "Solid cherry-wood bolt-action rifle with an internal 5-round 7.62x54mmR magazine; barrel, stock, and underbarrel locked (optics slot fits PSO-1M2/LPVO/sniper scopes).",
                    "经典 5 发内置弹仓手动栓动步枪（一体红木托与枪口锁定，仅开放瞄具槽适配 PSO-1M2/LPVO/狙击镜），3 级穿甲威能；联动【简易车床】已开放制造。",
                    "Classic bolt-action 7.62x54mmR rifle (optics slot only); manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunSks, Phase2PilotContent.GUID_GUN_SKS,
                    "SKS 步枪", "SKS Semi-Auto Carbine",
                    "一体蜂蜜实木托配亮银枪机与折叠刺刀的经典半自动步枪，内置 10 发 7.62x39mm 固定弹仓捡弹即用（一体木托、枪口与下挂刺刀位锁定，仅开放瞄具槽支持 OKP-7/PSO-1M2/LPVO），中距精准稳健且兼具 2 级穿甲。",
                    "Classic semi-automatic carbine with integral honey-wood stock, folding bayonet, and internal 10-round 7.62x39mm magazine (optics slot only; supports OKP-7, PSO-1M2, and LPVO).",
                    "10 发内置弹仓半自动步枪（实木托/枪口/刺刀锁定，仅开放瞄具槽适配 OKP-7/PSO-1M2/LPVO），中距精射 2 级穿甲；联动【简易车床】已开放制造。",
                    "Classic 10-round semi-auto carbine (optics slot only); manufacturing unlocked at the Simple Lathe."),

                // 全 28 款基础定制战术配件双模式文案（Set A 仅提3D打印或高危搜刮，零联动剧透；Set B 标明联动兼容性与光电/车床产线解锁）
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartRmrMicro, Phase2PilotContent.GUID_PART_RMR_MICRO,
                    "Trijicon RMR 微型红点", "Trijicon RMR Micro Red Dot",
                    "极轻开放式微型红点：缩小散布、缓和后坐并加快开镜指向，可稳固装于带瞄具槽的手枪、微冲、现代步枪与战术霰弹枪（莫辛/SKS 除外；枪店与警用/军事区搜刮）。",
                    "Ultralight open-reflex micro red dot that tightens spread and speeds acquisition on handguns, SMGs, modern rifles, and combat shotguns (gun shop / LEO / military loot).",
                    "极轻开放式微型红点：通用带瞄具槽的手枪、微冲、现代步/霰弹枪，亦兼容「高能脉冲激光步枪」「高压强酸喷射器」与「电磁高斯狙击步枪」；联动【工作台】已解锁光电产线。",
                    "Ultralight micro red dot fitting pistols, SMGs, rifles, shotguns, and crossover Pulse Laser, Bio-Acid Projector, and Gauss Rail Sniper; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartHoloG33, Phase2PilotContent.GUID_PART_HOLO_G33,
                    "EXPS3 全息+3X 翻转镜组", "EXPS3 Holo + G33 3X Magnifier",
                    "近中通吃：全息快速捕捉搭配 3X 侧翻倍率镜，增远视野并压低散布；适配主流步枪、微冲、机枪与战术霰弹枪（手枪与莫辛/SKS 无法安装；高阶军用搜刮）。",
                    "Holographic sight paired with a 3X flip magnifier for CQB speed and mid-range clarity on rifles, SMGs, machine guns, and combat shotguns (high-tier military loot).",
                    "近中通吃 3X 翻转全息镜组：适配主流步/微/机/霰弹枪，并支持「电磁高斯狙击步枪」与「高能脉冲激光步枪」；联动【工作台】已解锁光电产线。",
                    "Holographic 3X flip magnifier combo for rifles, SMGs, LMGs, shotguns, plus crossover Gauss Sniper and Pulse Laser; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartLpvo1_6x, Phase2PilotContent.GUID_PART_LPVO_1_6X,
                    "Razor 1-6X LPVO 战术镜", "Vortex Razor 1-6X LPVO Scope",
                    "全距离精度核心：低倍可变焦精射镜配一体悬臂架，大幅拓展射程并稳固控枪；适配长短步枪、微冲、狙击枪（含莫辛/SKS）与机枪（手枪不可安装；枪店与军警区搜刮）。",
                    "1-6X low-power variable optic in a rigid cantilever mount offering crisp magnification and low dispersion across rifles, SMGs, LMGs, and sniper platforms.",
                    "全距离 1-6X 可变焦战术镜：适配全系步/冲/狙/机枪（含莫辛/SKS），亦兼容「电磁高斯狙击步枪」与「高能脉冲激光步枪」；联动【工作台】已解锁光电产线。",
                    "1-6X LPVO variable scope for rifles, SMGs, LMGs, snipers, plus crossover Gauss Rail Sniper and Pulse Laser; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartSniper12x, Phase2PilotContent.GUID_PART_SNIPER_12X,
                    "PM II 12X 重型测距狙击镜", "PM II 12X Heavy Rangefinder Scope",
                    "顶配反器材高倍镜：配备测距模组与 50mm 遮光罩，极限远程精准锁点；专为栓动/反器材重狙、精密步枪与莫辛-纳甘打造（手枪、霰弹枪与 SKS 无法安装；军事区稀有搜刮）。",
                    "Heavy precision 12X scope with rangefinder and 50mm sunshade engineered for sniper, anti-materiel, and designated marksman rifles (rare military-zone loot).",
                    "顶配 12X 测距重狙镜：专为栓动/反器材重狙、莫辛-纳甘与「电磁高斯狙击步枪」打造（手枪/霰弹/SKS/激光步枪除外）；联动【工作台】已解锁军工精制。",
                    "Heavy 12X rangefinder sniper optic for precision rifles and the Gauss Rail Sniper; industrial workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartThermalNvg, Phase2PilotContent.GUID_PART_THERMAL_NVG,
                    "双光谱热感夜视融合镜", "Dual-Spectrum Thermal/NVG Sight",
                    "全天候猎杀镜：融合热成像高对比轮廓与微光夜视视野，夜战与浓雾无所遁形；兼容各类现代步枪、狙击枪、冲锋枪、机枪与战术霰弹枪（手枪与莫辛/SKS 除外；军事禁区稀有搜刮）。",
                    "Dual-spectrum clip-on sight fusing thermal signatures with green night vision; fits modern rifles, snipers, SMGs, LMGs, and combat shotguns (rare military loot).",
                    "全天候双光谱热感夜视镜：兼容全系现代长枪及「电磁高斯狙」「脉冲激光」「强酸喷射器」；联动【工作台】已解锁精密光电产线。",
                    "Dual-spectrum thermal/NVG sight compatible with modern firearms plus Gauss, Pulse Laser, and Acid Projector; industrial recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartPeq15Laser, Phase2PilotContent.GUID_PART_PEQ15_LASER,
                    "AN/PEQ-15 沙色战术激光盒", "AN/PEQ-15 FDE Tactical Laser",
                    "顶部导轨激光校准盒：强力压低连续扫射散布并抑制枪口上跳；兼容现代手枪及步/微/霰/狙顶部导轨，且可与下挂红/绿枪灯激光同时点亮（军事/军警区搜刮）。",
                    "FDE top-rail aiming laser module that tightens hipfire dispersion and tames climb on pistols, SMGs, rifles, and shotguns; stacks with underbarrel lasers (military loot).",
                    "顶部战术绿激光校准盒：兼容手枪/步/微/霰/狙及联动重武（高斯/激光/强酸），可与下挂红/绿激光并存；联动【工作台】已解锁光电产线。",
                    "Top-rail aiming laser module compatible with modern firearms plus crossover Gauss, Pulse Laser, and Acid Projector; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartBrake50Heavy, Phase2PilotContent.GUID_PART_BRAKE_50_HEAVY,
                    "巴雷特双室箭头重制退器", "Barrett Dual-Chevron Heavy Brake",
                    "全威力精密枪口重制退器：大幅削减 .300 马格南与 7.62×51/54R 步/狙击枪（如 AWM、SVD、SCAR-H）的剧烈后坐，连点稳如泰山（.50 反器材枪与机枪锁定枪口除外；军用搜刮）。",
                    "Heavy dual-chamber tank-style muzzle brake that cuts recoil dramatically on .300 WinMag and full-power 7.62mm rifles (excludes locked-muzzle .50 BMG & LMGs).",
                    "全威力精密重制退器：专为 .300 马格南与 7.62×51/54R 步/狙击枪打造；联动【精密车床】已解锁车削制造。",
                    "Heavy dual-chevron muzzle brake for .300 WinMag and full-power 7.62mm rifles; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartSuppHeavyWrap, Phase2PilotContent.GUID_PART_SUPP_HEAVY_WRAP,
                    "QDL 防烫包布重型消音器", "QDL Wrapped Heavy Suppressor",
                    "大口径潜行消音器：隔热包布抑制枪管蜃景，专为 .300 马格南与 7.62 全威力步/狙（AWM、SVD、SCAR-H）打造（.50 BMG 短后坐反器材枪与机枪禁止加装；军事区搜刮）。",
                    "Mirage-wrapped heavy suppressor for .300 WinMag and full-power 7.62mm precision rifles such as the AWM, SVD, and SCAR-H (military loot).",
                    "防烫包布全威力消音器：专为 .300 马格南与 7.62×51/54R 精密步/狙打造（.50 BMG 与机枪锁定枪口除外）；联动【精密车床】已解锁制造。",
                    "Mirage-wrapped heavy suppressor for .300 WinMag and full-power 7.62mm rifles; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartSuppSocomRc2, Phase2PilotContent.GUID_PART_SUPP_SOCOM_RC2,
                    "SOCOM RC2 快拆战术消音", "SOCOM556 RC2 QD Suppressor",
                    "军规快拆特战消音：耐烧高耐久且初速损失极微，显著静音并稳固后坐；适配可改装枪口的现代步枪与微冲（手枪、左轮、霰弹与 AN-94 除外；军事区搜刮）。",
                    "Quick-detach Inconel tactical suppressor combining high durability, deep suppression, and minimal velocity loss on threaded rifles and SMGs (military loot).",
                    "军规耐烧快拆特战消音：适配可拆枪口步枪与微冲；联动【精密车床】已解锁制造。",
                    "Quick-detach Inconel tactical suppressor for threaded rifles and SMGs; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartCompTactical, Phase2PilotContent.GUID_PART_COMP_TACTICAL,
                    "多室竞技枪口补偿器", "Multi-Port Tactical Compensator",
                    "连射控枪神器：双向抑制垂直上跳与横向晃动，连发弹道紧成一点；兼容螺纹口步枪、微冲与半自动手枪（左轮、霰弹枪与 AN-94 等锁定枪口除外；枪店/警/军用搜刮）。",
                    "Multi-port muzzle compensator that flattens climb and tightens follow-up bursts on threaded rifles, SMGs, and semi-auto pistols.",
                    "多室竞技连射补偿器：兼容螺纹口步枪、微冲与半自动手枪；联动【简易车床】已解锁制造。",
                    "Multi-port compensator for threaded rifles, SMGs, and semi-auto pistols; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartSuppSalvo12, Phase2PilotContent.GUID_PART_SUPP_SALVO12,
                    "Salvo 12 偏心霰弹消音器", "Salvo 12 Eccentric Shotgun Suppressor",
                    "潜行喷子救星：适配贝纳利 M4、AA-12、雷明顿 870 等具备枪口槽的 12 号霰弹枪，强力消音并收束弹丸散布（双管/转轮老霰弹除外；高阶军警搜刮）。",
                    "Eccentric modular 12-gauge suppressor that slashes report while tightening buckshot spread on muzzle-threaded tactical shotguns.",
                    "12 号战术霰弹偏心消音器：适配贝纳利 M4 / AA-12 / 雷明顿 870；联动【精密车床】已解锁制造。",
                    "Modular 12-gauge shotgun suppressor for Benelli M4, AA-12, and Remington 870; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartSuppOspreySmg, Phase2PilotContent.GUID_PART_SUPP_OSPREY_SMG,
                    "Osprey 多边形偏心冲锋消音器", "SilencerCo Osprey SMG Suppressor",
                    "手枪微冲静谧之王：下挂偏心多边形筒身不挡准星，强力消音并稳固连射；适配 9mm/.45/.22/5.7mm 冲锋枪与半自动手枪（左轮因转轮间隙漏气不可安装；枪店/警/军用搜刮）。",
                    "Polygonal eccentric suppressor suspended below the sightline to silence 9mm, .45 ACP, .22 LR, and 5.7mm SMGs and semi-auto pistols (no revolvers).",
                    "下挂偏心多边形手枪微冲消音器：适配半自动手枪与各口径微冲（左轮除外）；联动【简易车床】已解锁制造。",
                    "Eccentric suppressor for semi-auto pistols and SMGs (no revolvers); Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartSuppDtk4Zenit, Phase2PilotContent.GUID_PART_SUPP_DTK4_ZENIT,
                    "DTK-4 钛合金重型消音器", "Zenitco DTK-4 Titanium Suppressor",
                    "重型连射钛消音：纵向散热槽赋予超高耐久与优秀降噪增稳性能；专为现代突击/精确步枪螺纹口打造（适配 SVD、SCAR-H、HK416、AR-15、ARX100、TAR-21、AK-47 与 MK47；军事区搜刮）。",
                    "Fluted titanium heavy rifle suppressor built for sustained auto fire with deep noise reduction; fits standard threaded assault and marksman rifles (military loot).",
                    "钛合金散热槽连射重型步枪消音：高耐久深降噪；联动【精密车床】已解锁制造。",
                    "Fluted titanium rifle suppressor for threaded assault and DMR platforms; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartMuzzleNoveskeKx3, Phase2PilotContent.GUID_PART_MUZZLE_NOVESKE_KX3,
                    "KX3 火焰猪前导增压制退器", "Noveske KX3 Blast Forward Brake",
                    "CQB 短管增压利器：单室前导聚能略增枪口动能并大幅加快近战连发节拍；适配可改装枪口的步枪与冲锋枪（手枪、重狙与锁定枪口枪型除外；枪店/警用区搜刮）。",
                    "Flaming Pig single-chamber blast-forwarding muzzle brake that boosts muzzle velocity and auto cadence on threaded rifles and SMGs (no handguns).",
                    "前导聚能 CQB 增压制退器：提高初速与连射节奏；联动【简易车床】已解锁制造。",
                    "Forward blast-directing muzzle brake for threaded rifles and SMGs; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartOpticAcog4x, Phase2PilotContent.GUID_PART_OPTIC_ACOG_4X,
                    "TA31 ACOG 4X 战斗光学镜", "Trijicon TA31 ACOG 4X Optic",
                    "免电池氚光战斗镜：坚固耐用的 4X 棱镜狙击视角与极高耐久，中远步枪、微冲、机枪与战术霰弹枪常备（手枪与莫辛/SKS 除外；军警搜刮）。",
                    "Battery-free tritium fiber-optic 4x32 prism combat scope offering rugged durability and crisp mid-range magnification on rifles, SMGs, LMGs, and shotguns.",
                    "免电池 4X 氚光棱镜战斗镜：中远距步/冲/机/霰弹枪标配，亦支持「电磁高斯狙击步枪」与「高能脉冲激光步枪」；联动【工作台】已解锁光电产线。",
                    "Rugged 4x32 tritium prism scope for rifles, SMGs, LMGs, shotguns, plus Gauss Rail Sniper and Pulse Laser; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartOpticPso1_4x, Phase2PilotContent.GUID_PART_OPTIC_PSO1_4X,
                    "PSO-1M2 俄制 4X 精射镜", "PSO-1M2 4X Marksman Scope",
                    "华约/俄系专属经典 4X 精射镜：带橡胶眼罩防杂光与极低散布；专配俄系燕尾槽及经典长枪（SVD、AN-94、PKM、莫辛-纳甘、SKS、AK-47、MK47、RPK 与 VSS；军警搜刮）。",
                    "Classic Eastern 4x24 scope with rubber eyecup exclusive to Russian/Eastern platforms (SVD, AN-94, PKM, Mosin, SKS, AK-47, MK47, RPK, VSS).",
                    "俄系燕尾槽经典 4X 精射镜：专配 SVD/AN-94/PKM/莫辛/SKS/AK/MK47/RPK/VSS；联动【工作台】已解锁光电产线。",
                    "Classic Eastern 4x24 scope for Russian/Eastern platforms; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartOpticOkp7Reflex, Phase2PilotContent.GUID_PART_OPTIC_OKP7_REFLEX,
                    "OKP-7 燕尾绿标反射镜", "OKP-7 Low-Profile Reflex Sight",
                    "超大净空视场：无框低矮绿标倒V分划显著加宽视野并加快点射指向；兼容现代手枪、微冲、步枪、机枪、霰弹枪及 SKS 导轨（枪店/军警区搜刮）。",
                    "Ultra-open low-profile reflex sight with a glowing emerald reticle that widens awareness on handguns, SMGs, rifles, LMGs, shotguns, and the SKS.",
                    "超大净空视场绿标反射镜：兼容现代手枪/步/微/机/霰与 SKS，并支持高斯狙、脉冲激光与强酸喷射器；联动【工作台】已解锁光电产线。",
                    "Open-view emerald reflex sight compatible with modern firearms, SKS, and crossover Gauss, Pulse Laser, and Acid Projector; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartGripVertical, Phase2PilotContent.GUID_PART_GRIP_VERTICAL,
                    "RVG 战术垂直前握把", "Magpul RVG Vertical Foregrip",
                    "扫射控枪核心（3D塑料打印机可造）：安装于第 4 槽【下挂导轨】，大幅抑制连发上跳与散射积累；适配带下挂导轨的步枪、冲锋枪与战术霰弹枪（手枪、狙击步枪与一体握把/脚架枪型除外）。",
                    "Lightweight polymer vertical foregrip for the 4th underbarrel rail on assault rifles, SMGs, and tactical shotguns (3D Plastic Printer craftable).",
                    "第 4 槽【下挂导轨】垂直前握把（3D塑料打印机可造）：大幅压低连发散布与上跳，适配步枪、微冲、战术霰弹及「高能脉冲激光步枪」（手枪与重狙除外）。",
                    "Underbarrel vertical foregrip for railed rifles, SMGs, combat shotguns, and the Pulse Laser Rifle (3D Plastic Printer craftable)."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartGripAngled, Phase2PilotContent.GUID_PART_GRIP_ANGLED,
                    "AFG 镂空斜角前握把", "Magpul AFG Angled Foregrip",
                    "人机工程指向握把（3D塑料打印机可造）：安装于第 4 槽【下挂导轨】，加快点射节奏并提升首发精度；适配带下挂导轨的步枪、冲锋枪与战术霰弹枪（手枪与狙击步枪不可安装）。",
                    "Ergonomic angled foregrip for the 4th underbarrel rail, speeding burst cadence and precision on railed rifles, SMGs, and tactical shotguns (3D Plastic Printer craftable).",
                    "第 4 槽【下挂导轨】斜角前握把（3D塑料打印机可造）：加快出枪指向与连点精度，适配步枪、微冲、战术霰弹及「高能脉冲激光步枪」。",
                    "Underbarrel angled foregrip for railed rifles, SMGs, combat shotguns, and the Pulse Laser Rifle (3D Plastic Printer craftable)."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartGripRk1Zenit, Phase2PilotContent.GUID_PART_GRIP_RK1_ZENIT,
                    "RK-1 泽宁特斜装战术前握把", "Zenitco RK-1 B-25U Foregrip",
                    "特战斜握把：安装于第 4 槽【下挂导轨】，B-25U 侧倾基座兼顾切枪手感与重型直握抑跳；适配带下挂导轨的步枪、微冲与战术霰弹枪（手枪、狙击枪与一体脚架/握把枪型除外；高阶军警搜刮）。",
                    "Cant-mounted CNC Zenitco B-25U foregrip for the 4th underbarrel rail, blending wrist ergonomics with heavy recoil control on rifles, SMGs, and shotguns (military/LEO loot).",
                    "第 4 槽【下挂导轨】B-25U 侧倾前握把：兼顾敏捷指向与连射控枪，适配步枪、微冲、战术霰弹与「高能脉冲激光步枪」；联动【简易车床】已解锁制造。",
                    "Cant-mounted Zenitco foregrip for railed rifles, SMGs, combat shotguns, and the Pulse Laser Rifle; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartLightX300Laser, Phase2PilotContent.GUID_PART_LIGHT_X300_LASER,
                    "X400 强光枪灯激光一体机", "X400 Weaponlight & Laser Combo",
                    "暗区夜战搭档：安装于第 4 槽【下挂导轨】，下挂暖白枪灯+红激光给顶部让出倍镜位（装上默认点亮，持枪按 [L] 照明键开关；戴随身手电/夜视仪时按 Shift+L 单独开关头灯）；适配现代手枪、步冲、战术霰弹与 AWM/SVD（M82A1/GM6 与自带脚架机枪除外；警/军区搜刮）。",
                    "Underbarrel weaponlight with integral red laser for pistols, SMGs, rifles, combat shotguns, and AWM/SVD (defaults ON; press [L] Lights key to toggle, or Shift+L for body light; LEO / military loot).",
                    "第 4 槽【下挂导轨】暖白强光+红激光一体机（默认点亮，持枪按 [L] 开关，Shift+L 切头灯）：适配手枪、步冲、战术霰弹、AWM/SVD 及联动高斯狙/脉冲激光；联动【工作台】已解锁光电产线。",
                    "Underbarrel weaponlight and red laser (defaults ON; press [L] to toggle, Shift+L for body light) for modern firearms, AWM/SVD, Gauss Sniper, and Pulse Laser Rifle; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartLightPerst4Green, Phase2PilotContent.GUID_PART_LIGHT_PERST4_GREEN,
                    "Perst-4 远射绿光枪灯一体机", "Perst-4 Green Laser & Spotlight",
                    "聚光绿激夜战利器：安装于第 4 槽【下挂导轨】，投射醒目绿激光并配远射冷白战术聚光灯（装上默认点亮，持枪按 [L] 照明键开关；戴随身手电/夜视仪时按 Shift+L 单独开关头灯）；适配带下挂导轨的手枪、步冲、战术霰弹与 AWM/SVD（M82A1/GM6 与自带脚架机枪除外；军事区搜刮）。",
                    "Russian underbarrel unit combining a crisp green laser with a cool-white spotlight (defaults ON; press [L] Lights key to toggle, or Shift+L for body light); fits pistols, SMGs, rifles, shotguns, and AWM/SVD (military loot).",
                    "第 4 槽【下挂导轨】绿激光+冷白远射聚光一体机（默认点亮，持枪按 [L] 开关，Shift+L 切头灯）：适配手枪、步冲、霰弹、AWM/SVD 及联动高斯狙与脉冲激光；联动【工作台】已解锁光电产线。",
                    "Underbarrel green laser and spotlight (defaults ON; press [L] to toggle, Shift+L for body light) for modern firearms, AWM/SVD, Gauss Sniper, and Pulse Laser Rifle; workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartBipodHeavy, Phase2PilotContent.GUID_PART_BIPOD_HEAVY,
                    "Harris 重型折叠两脚架", "Harris Folding Heavy Bipod",
                    "炮台级架枪稳定：安装于第 4 槽【下挂导轨】，极致压缩精确点射散布与后坐；专为 M82A1、AWM、SVD、GM6 等重狙及 SCAR-H/HK416 等步枪打造（PKM/M240B/M249/RPK 已自带原厂脚架且手枪/微冲/霰弹除外；军区搜刮）。",
                    "Heavy folding steel bipod for the 4th underbarrel rail on sniper/anti-materiel rifles and bare-forend battle rifles (integral-bipod LMGs & SMGs/shotguns excluded; military loot).",
                    "第 4 槽【下挂导轨】炮台级折叠两脚架：专为 M82A1、AWM、SVD、GM6、联动「电磁高斯狙击步枪」及 SCAR-H/HK416 打造（自带脚架机枪与脉冲激光/强酸除外）；联动【精密车床】已解锁制造。",
                    "Heavy folding bipod for precision snipers, bare-forend rifles, and the Gauss Rail Sniper; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartStockPrs, Phase2PilotContent.GUID_PART_STOCK_PRS,
                    "PRS 精密可调狙击枪托", "Magpul PRS Precision Buttstock",
                    "精密贴腮尾托：具备高低可调贴腮与减震底托，大幅压制后坐与散布；适配 HK416、SCAR-H、贝纳利 M4、Vector 与原版可换托步/狙击枪械（高阶军警搜刮）。",
                    "Adjustable precision marksman stock with cheek riser and rubber buttpad for modular rifles, carbines, and combat shotguns (military/LEO loot).",
                    "精密可调贴腮狙击托：适配 HK416、SCAR-H、贝纳利 M4、Vector、原版可换托步枪，并支持电磁高斯狙/脉冲激光/强酸喷射器；联动【简易车床】已解锁制造。",
                    "Precision adjustable stock for modular firearms plus crossover Gauss Sniper, Pulse Laser, and Acid Projector; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartStockCtrFde, Phase2PilotContent.GUID_PART_STOCK_CTR_FDE,
                    "CTR 沙色紧凑战术枪托", "Magpul CTR FDE Carbine Stock",
                    "轻量化机动尾托（3D塑料打印机可造）：保持敏捷跑射与快速响应，摩擦锁紧稳固吸收后坐；通用各类可拆卸枪托的突击步枪、冲锋枪与战术霰弹枪。",
                    "Lightweight FDE carbine stock with friction lock delivering crisp mobility and balanced recoil control on modular detachable-stock firearms (3D Plastic Printer craftable).",
                    "轻量化紧凑战术伸缩托（3D塑料打印机可造）：保持敏捷机动与平稳控枪，通用所有可拆托常规枪械及高斯狙/脉冲激光/强酸重武。",
                    "Lightweight carbine stock with balanced recoil control for modular firearms including crossover Gauss, Pulse Laser, and Acid Projector (3D Plastic Printer craftable)."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartStockUbrHeavy, Phase2PilotContent.GUID_PART_STOCK_UBR_HEAVY,
                    "UBR 固定贴腮配重枪托", "Magpul UBR Heavy Duty Stock",
                    "全自动控枪重托：配重均衡消除全自动连续上跳并具极高耐久，适配 HK416、SCAR-H、AR-15 与可换托班用轻机枪等全自动可拆托平台（PKM/M240B 固定托除外；高阶军警搜刮）。",
                    "Heavy-duty fixed cheek-weld stock counterbalancing front-heavy modular assault rifles, battle rifles, and M249 SAW carbines (high-tier military/LEO loot).",
                    "高配重全自动控枪重托：有效压平连发上跳并具高耐久，适配可拆托自动步枪、M249 及联动脉冲激光/高斯狙/强酸喷射器；联动【简易车床】已解锁制造。",
                    "Heavy-duty counterweight stock for modular full-auto rifles, M249, Gauss Sniper, Pulse Laser, and Acid Projector; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartStockPt1Zenit, Phase2PilotContent.GUID_PART_STOCK_PT1_ZENIT,
                    "PT-1 泽宁特铝合金枪托", "Zenitco PT-1 Telescoping Stock",
                    "俄系折托接口专属：泽宁特 CNC 铝合金伸缩托配合高调贴腮，强力压低连发后坐；仅适配俄系接口枪械（AN-94、AK-47、MK47 与 VSS；枪店/军区搜刮）。",
                    "Machined Zenitco aluminum telescoping stock with elevated cheek riser exclusive to Eastern folding-trunnion platforms (AN-94, AK-47, MK47, VSS).",
                    "俄系折托 CNC 铝合金伸缩托：专配 AN-94/AK-47/MK47/VSS 折托接口；联动【简易车床】已解锁制造。",
                    "CNC aluminum telescoping stock for Eastern folding-trunnion platforms (AN-94, AK-47, MK47, VSS); Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartStockSkeletonTi, Phase2PilotContent.GUID_PART_STOCK_SKELETON_TI,
                    "钛合金极简镂空枪托", "Titanium Skeletonized Stock",
                    "极速突击尾托：CNC 钛合金极低重量大幅提升跑射手感与补枪节拍，适合各类支持拆换尾托的突击步枪、冲锋枪与近战霰弹枪（军事区搜刮）。",
                    "Minimalist CNC titanium skeleton stock engineered for maximum agility, crisp follow-up shots, and featherweight handling on modular firearms (military loot).",
                    "极速 CNC 钛合金镂空尾托：极致减重与疾速补枪手感，适配所有可拆托常规枪械与联动高斯狙/脉冲激光/强酸重武；联动【精密车床】已解锁制造。",
                    "Featherweight CNC titanium skeleton stock for all detachable-stock firearms including Gauss, Pulse Laser, and Acid Projector; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartOpticVudu1_10x, Phase2PilotContent.GUID_PART_OPTIC_VUDU_1_10X,
                    "EOTECH Vudu 1-10X 精密变焦镜", "EOTECH Vudu 1-10X FFP Scope",
                    "旗舰级多段变倍战术狙击镜：支持真倍率实景切换（1X 近战宽景 / 4X 中距精射 / 10X 超远狙杀），精准锁点且兼顾全距离压枪稳定；兼容步枪、精确射手步枪、狙击枪与机枪（手枪、霰弹与 SKS 除外；军事禁区搜刮）。",
                    "First-focal-plane 1-10X variable precision optic with live magnification switching (1X / 4X / 10X); fits rifles, DMRs, snipers, and LMGs (rare military loot).",
                    "旗舰级第一焦平面 1-4-10X 实景变倍狙击镜：支持一键切倍适应全距离作战并开放联动高斯狙、火神转管与脉冲激光挂载；联动【光电工作台】已解锁制造。",
                    "Flagship FFP 1-4-10X variable precision scope compatible with all precision firearms plus Gauss, Vulcan, and Pulse Laser; Optics Workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartOpticRangefinderDot, Phase2PilotContent.GUID_PART_OPTIC_RANGEFINDER_DOT,
                    "智能激光测距标定红点镜", "Smart Laser Rangefinder Red Dot",
                    "智能光电反射瞄具：在瞄准方向实时投射极细激光测距束并在战术微 HUD 显示准确米数与有效射程状态提示（最佳毁伤/轻度衰减/超距衰减）；适配手枪、冲锋枪、现代步枪、战术霰弹与狙击枪（莫辛除外；军警/军事区搜刮）。",
                    "Smart reflex dot with integrated live laser rangefinder displaying exact target distance and effective ballistic zone on the tactical HUD (military/LEO loot).",
                    "智能光电反射测距红点：实时投射微距激光并在战术微 HUD 标定精准米数与毁伤区段，开放联动兵器挂载；联动【光电工作台】已解锁制造。",
                    "Smart rangefinder reflex dot with real-time ballistic zone HUD readout, compatible with crossover heavy arms; Optics Workbench recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartMuzzleFullChoke, Phase2PilotContent.GUID_PART_MUZZLE_FULL_CHOKE,
                    "Full Choke 战术霰弹收束喉管", "Full Choke Tactical Shotgun Choke",
                    "12 号霰弹枪专属收束喉管：显著收窄弹丸散射锥角、提升出膛初速与单粒弹丸中距集中穿甲能力（适配贝纳利 M4、AA-12、雷明顿 870 等可换枪口霰弹枪；枪店与军警区搜刮）。",
                    "Precision 12-gauge full choke tube that tightens buckshot spread, raises velocity, and concentrates mid-range pellet penetration (gun shop / LEO loot).",
                    "12 号战术霰弹全收束喉管：收窄弹丸锥角、显著提高初速与穿甲集中度；联动【简易车床】已解锁制造。",
                    "12-gauge full choke tube boosting pellet velocity, tightness, and penetration; Basic Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartMuzzle3ProngFlash, Phase2PilotContent.GUID_PART_MUZZLE_3PRONG_FLASH,
                    "SureFire 3-Prong 三叉消焰器", "SureFire 3-Prong Flash Hider",
                    "全黑钢制开叉消焰器：大幅抹除枪口可见火光闪焰与夜间炫光，夜战偷袭几乎无焰曝位，同时温和抑跳并兼顾极高耐用；适配步枪、冲锋枪与精确射手步枪（枪店与军警区搜刮）。",
                    "Blackened 3-prong open-tine flash hider that virtually eliminates visible muzzle flash in dark firefights with mild recoil smoothing (gun shop / LEO loot).",
                    "全黑开叉三叉消焰器：压灭夜间枪口明火闪光、大幅减缓炫光暴露；联动【简易车床】已解锁制造。",
                    "Open-tine 3-prong flash hider suppressing visible muzzle flash and night glare; Basic Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartStockMcxFold, Phase2PilotContent.GUID_PART_STOCK_MCX_FOLD,
                    "SIG MCX 可折叠骨架枪托", "SIG MCX Folding Skeleton Stock",
                    "轻量化折托机构：兼顾稳定控枪与快速侧折收拢，持枪按下折叠热键（或背包右键折叠）后可见收折贴靠机匣、近墙不易压枪并提升持枪移速，代价比是后坐/散布略升，展开即恢复稳态；适配可换托步/冲/霰（军警区搜刮）。",
                    "Side-folding skeletonized stock toggleable on the fly: folded posture increases mobility and CQB wall clearance at the cost of higher recoil; unfolds instantly for full stability.",
                    "SIG MCX 侧向折叠枪托：持枪或背包一键折叠收拢，提高移速与近墙灵巧度并兼容联动武器；联动【简易车床】已解锁制造。",
                    "Side-folding skeleton stock with instant fold/unfold posture toggle across tactical and crossover weapons; Basic Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartUbM203Gl, Phase2PilotContent.GUID_PART_UB_M203_GL,
                    "M203 下挂 40mm 榴弹发射器", "M203 40mm Underbarrel Launcher",
                    "第 4 槽【下挂导轨】单发 40mm 榴弹发射器（使用 40mm 高爆榴弹）：管内有弹时按鼠标侧键直接发射高爆榴弹轰炸目标区域；打空后继续按同一侧键执行 1.8 秒手动塞弹装填（拆枪或换配件自动退弹防丢失；高危军区搜刮）。",
                    "4th-slot underbarrel single-shot 40mm grenade launcher: press Side Mouse Button to fire an arcing HE grenade; press the same button when empty to manually reload (rare military loot).",
                    "第 4 槽下挂单发 40mm 榴弹发射器（装填 40mm 高爆榴弹）：按鼠标侧键发射或空膛同键手动装弹，可直挂联动电磁/重炮体系外的制式护木导轨；联动【精密车床】已解锁制造。",
                    "4th-slot underbarrel 40mm launcher: fires HE grenades via Side Mouse Button and hand-reloads when empty; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartUbMasterkey, Phase2PilotContent.GUID_PART_UB_MASTERKEY,
                    "Masterkey 下挂短管霰弹枪", "KAC Masterkey Underbarrel Shotgun",
                    "第 4 槽【下挂导轨】3 发管式短霰弹（使用 12 号霰弹）：近战应急连打 3 响轰门防扑，按鼠标侧键即可激发；打空后继续按同一侧键逐发手动塞弹（拆下配件自动退还余弹；军事区搜刮）。",
                    "4th-slot 3-round underbarrel 12-gauge breaching shotgun: press Side Mouse Button to blast targets or breach doors; press the same button when empty to hand-load shells (military loot).",
                    "第 4 槽下挂 3 发 12 号破门霰弹枪：应急破门与近距离防扑连射 3 发，空膛同键逐发手装；联动【精密车床】已解锁制造。",
                    "4th-slot 3-round underbarrel 12G breaching shotgun with manual shell-by-shell reloading; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdPartUbM9Bayonet, Phase2PilotContent.GUID_PART_UB_M9_BAYONET,
                    "M9 军用战术刺刀", "M9 Tactical Bayonet",
                    "第 4 槽【下挂导轨】近战刺刀（挂装于枪口前端刺刀座，刀刃直探枪口外）：无需切换武器，按鼠标侧键直接疾速突刺出刀，造成重创流血与短暂击退硬直，节省弹药防扑杀；适配主流步枪、战术霰弹与精射长枪（军警区搜刮）。",
                    "Mounted at the forward muzzle lug via the 4th underbarrel slot: press Side Mouse Button for an instant bayonet thrust inflicting bleed and brief stagger without switching weapons (military/LEO loot).",
                    "第 4 槽占用、枪口刺刀座独立前伸显示的 M9 军用刺刀：零耗弹疾速突刺致敌流血迟缓，同样支持联动重武护木前沿；联动【简易车床】已解锁制造。",
                    "Muzzle-lug tactical bayonet mounted via the underbarrel slot for fast bleed/stagger thrusts across standard and crossover long guns; Basic Lathe recipe unlocked."),

                // 7 款高阶重狙/螺旋/弹鼓/弹链箱弹匣（Set A 纯搜刮；Set B 解锁简易/精密车床冲压产线）
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagSvd10, Phase2PilotContent.GUID_MAG_SVD10,
                    "SVD 狙击弹匣", "SVD 10-Round Sniper Mag",
                    "冲压钢板加强筋结构的 10 发 7.62x54mmR 弧形狙击弹匣，专为 SVD 德拉贡诺夫精确射手步枪打造（商业枪店与军区搜刮）。",
                    "10-round stamped steel curved magazine chambered for 7.62x54mmR in the SVD Dragunov (gun shop / military loot).",
                    "10 发 7.62x54mmR 冲压加强筋狙击钢匣，专配 SVD；联动【简易车床】已解锁冲压制造。",
                    "10-round stamped steel 7.62x54mmR magazine for the SVD Dragunov; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagAwm_5, Phase2PilotContent.GUID_MAG_AWM_5,
                    "AWM 5发狙击弹匣", "AWM 5-Round Sniper Mag",
                    "精密钢制单排 5 发 .300 马格南军用狙击弹匣，专为高精度 AWM 狙击步枪配套（军事区搜刮）。",
                    "Precision 5-round steel detachable box magazine chambered in .300 Winchester Magnum for the AWM sniper rifle (military loot).",
                    "精密单排 5 发 .300 马格南狙击钢匣，专配 AWM；联动【简易车床】已解锁冲压制造。",
                    "Precision 5-round steel .300 WinMag box magazine for the AWM; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagP90_50, Phase2PilotContent.GUID_MAG_P90_50,
                    "FN P90 50发弹匣", "FN P90 50-Round Mag",
                    "半透明琥珀色聚合物制成的 FN P90 专用 50 发顶置螺旋供弹弹匣，内部自带 90 度旋转供弹坡道（军事与特警区搜刮）。",
                    "Translucent amber polymer 50-round top-mounted horizontal P90 magazine with spiral feed ramp (military / SWAT loot).",
                    "半透明 50 发 5.7x28mm 螺旋供弹顶置弹匣，专配 FN P90；联动【简易车床】已解锁精密模具制造。",
                    "Translucent 50-round 5.7x28mm horizontal spiral-ramp magazine for FN P90; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagAa12_20, Phase2PilotContent.GUID_MAG_AA12_20,
                    "AA-12 20发弹鼓", "AA-12 20-Round Drum",
                    "为 AA-12 自动霰弹枪量身打造的 20 发大容量 12 号霰弹弹鼓，满足全自动倾泻供弹需求（高阶军警搜刮）。",
                    "High-capacity 20-shell 12-gauge drum magazine engineered for sustained full-auto fire in the AA-12 (military loot).",
                    "AA-12 专用 20 发 12 号重型弹鼓；联动【精密车床】已解锁工业制造。",
                    "20-shell 12-gauge drum magazine for the AA-12 auto shotgun; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagPkm_100, Phase2PilotContent.GUID_MAG_PKM_100,
                    "PKM 100发绿铁弹链箱", "PKM 100-Round Ammo Box",
                    "俄军制式橄榄绿 X 筋冲压铁皮弹链箱，内盘 100 发 7.62x54mmR 弹链，专配 PKM 重机枪持久火力压制（军事禁区搜刮）。",
                    "Russian olive-drab stamped steel 100-round 7.62x54mmR belt box exclusive to the PKM heavy machine gun (military loot).",
                    "俄军制式 100 发 7.62x54mmR 冲压铁皮弹链箱，专配 PKM；联动【精密车床】已解锁工业制造。",
                    "100-round 7.62x54mmR stamped steel belt box for the PKM GPMG; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagM240b_100, Phase2PilotContent.GUID_MAG_M240B_100,
                    "M240B 100发战术弹链袋", "M240B 100-Round Belt Pouch",
                    "美军狼棕色考杜拉尼龙折叠弹链袋，内含 100 发 7.62x51mm 散链弹药，专配 M240B 机枪持久火力输出（军事禁区搜刮）。",
                    "Coyote-tan cordura 100-round 7.62x51mm NATO disintegrating-belt assault pouch exclusive to the M240B (military loot).",
                    "美军制式 100 发 7.62x51mm 战术弹链袋，专配 M240B；联动【精密车床】已解锁工业制造。",
                    "100-round 7.62x51mm NATO belt pouch for the M240B GPMG; Precision Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagM82_10, Phase2PilotContent.GUID_MAG_M82_10,
                    "巴雷特 10发 .50 重狙弹匣", "Barrett M82 10-Round .50 Mag",
                    "斜底加强筋厚钢 10 发 .50 BMG 大容量重型弹匣，专配巴雷特 M82A1 提供反器材火力续航（军事禁区与金库搜刮）。",
                    "Slanted heavy-gauge steel 10-round .50 BMG magazine exclusive to the Barrett M82A1 anti-materiel rifle (military / vault loot).",
                    "斜底厚钢 10 发 .50 BMG 重型弹匣，专配巴雷特 M82A1；联动【精密车床】已解锁工业制造。",
                    "10-round heavy-gauge .50 BMG steel magazine for the Barrett M82A1; Precision Lathe recipe unlocked."),

                // Stage 2B 新增：常规 8 枪 + 4 常规弹药 + 5 常规弹匣双模式文案
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunDeagle50, Phase2PilotContent.GUID_GUN_DEAGLE50,
                    "沙漠之鹰 .50 AE", "Desert Eagle .50 AE",
                    "大威力导气转栓重型马格南手枪，单手副武器槽发射 .50 AE 重弹头爆发强悍穿透毁伤（枪店与军警区搜刮）。",
                    "Heavy gas-operated magnum sidearm firing .50 AE cartridges with formidable stopping power (gun shop / LEO loot).",
                    "大威力 .50 AE 重型手枪，支持手枪瞄具与枪口；联动【简易车床】已开放制造。",
                    "Heavy .50 AE magnum pistol with optic/muzzle support; manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunFiveseven, Phase2PilotContent.GUID_GUN_FIVESEVEN,
                    "FN Five-seveN", "FN Five-seveN",
                    "20 发高容量 5.7x28mm 穿甲特战手枪，弹道平直且轻松洞穿轻中级防弹衣（枪店与军警区搜刮）。",
                    "20-round 5.7x28mm tactical sidearm combining low recoil with level-2 armor penetration (gun shop / LEO loot).",
                    "20 发 5.7x28mm 穿甲特战手枪；联动【简易车床】已开放制造。",
                    "20-round 5.7x28mm AP tactical pistol; manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunKar98k, Phase2PilotContent.GUID_GUN_KAR98K,
                    "Kar98k 毛瑟步枪", "Karabiner 98k",
                    "胡桃木全包护木经典 5 发内置弹仓栓动步枪，发射 7.62x51mm 全威力弹享 3 级穿甲（民用与军警搜刮）。",
                    "Classic walnut-stocked 5-round internal-magazine bolt-action rifle firing 7.62x51mm with level-3 penetration.",
                    "经典 5 发内置弹仓 7.62x51mm 栓动步枪；联动【简易车床】已开放制造。",
                    "Classic 5-round bolt-action 7.62x51mm rifle; manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunKsg12, Phase2PilotContent.GUID_GUN_KSG12,
                    "KSG-12 双管霰弹枪", "Kel-Tec KSG-12",
                    "双并联弹仓共 14 发 12 号霰弹的无托泵动战术霰弹枪，近战持续清场王牌（枪店与特警区搜刮）。",
                    "Compact bullpup dual-tube 14-shell pump-action 12-gauge combat shotgun (gun shop / SWAT loot).",
                    "14 发双管无托泵动 12G 战术霰弹枪；联动【简易车床】已开放制造。",
                    "Dual-tube 14-shell bullpup 12G combat shotgun; manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunQbz191, Phase2PilotContent.GUID_GUN_QBZ191,
                    "QBZ-191 精准步枪", "QBZ-191 5.8x42mm Rifle",
                    "发射高初速 5.8x42mm 新锐军用步枪弹，全 4 槽高扩改，连续倾泻火力时护木会逐步炙红（高阶军事区搜刮）。",
                    "Modern 5.8x42mm service rifle with full 4-slot modularity and progressive handguard barrel glow (military loot).",
                    "高初速 5.8x42mm 新锐军用步枪，全 4 槽自由改装；联动【精密车床】已开放军工制造。",
                    "Modern 5.8x42mm service rifle with full 4-slot modularity; unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunUmp45, Phase2PilotContent.GUID_GUN_UMP45,
                    "HK UMP45 冲锋枪", "HK UMP45 SMG",
                    "聚合物轻量机匣 .45 ACP 战术冲锋枪，25 发直匣并支持单发 / 2连发 / 全自动快慢机（枪店与军警区搜刮）。",
                    "Polymer .45 ACP tactical SMG with 25-round stick mag and Semi / 2-Round Burst / Full-Auto selector.",
                    "轻量 .45 ACP 冲锋枪（支持单/2连/全自动）；联动【简易车床】已开放制造。",
                    "Lightweight .45 ACP SMG with 2-burst mode; manufacturing unlocked at the Simple Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunRpg7, Phase2PilotContent.GUID_GUN_RPG7,
                    "RPG-7 火箭筒", "RPG-7 Rocket Launcher",
                    "发射 PG-7V 破甲高爆火箭弹的单发重型反装甲发射器，轰碎尸潮并强效破障（高危军事禁区/空投极罕搜刮）。",
                    "Single-shot shoulder-fired launcher firing PG-7V HEAT rockets for heavy armor piercing and breaching (military/airdrop loot).",
                    "单发高爆破甲火箭发射器（实弹/空筒实时切图）；联动【精密车床】已开放军工制造。",
                    "Single-shot PG-7V HEAT rocket launcher; industrial manufacturing unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdGunNtw20, Phase2PilotContent.GUID_GUN_NTW20,
                    "NTW-20 反器材狙击步枪", "Denel NTW-20 20mm",
                    "发射 20x82mm 重炮级高爆穿甲弹的手拉重型反器材步枪，拥有最高 5 级穿透与局部破片冲波（军事禁区与金库搜刮）。",
                    "Heavy bolt-action 20x82mm anti-materiel rifle delivering level-5 armor penetration and localized HE blast (military/vault loot).",
                    "20x82mm 5级绝对穿甲重型反器材步枪；联动【精密车床】已开放军工制造。",
                    "20x82mm level-5 anti-materiel sniper rifle; industrial manufacturing unlocked at the Precision Lathe."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo50Ae, Phase2PilotContent.GUID_AMMO_50AE,
                    ".50 AE 手枪弹", ".50 Action Express Ammo",
                    "巨型平头高能大口径手枪弹，专配沙漠之鹰 .50 AE 发挥 2 级破甲与惊人停止力（复装台可压壳再生）。",
                    "Heavy .50 Action Express magnum pistol round for the Desert Eagle.",
                    ".50 AE 重型手枪弹，专配沙漠之鹰；压弹机已解锁 20 发批量工业压制。",
                    ".50 Action Express round for the Desert Eagle; 20-round bulk reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo58x42, Phase2PilotContent.GUID_AMMO_58X42,
                    "5.8x42mm 新锐步枪弹", "5.8x42mm Rifle Ammo",
                    "高精度细长钢芯穿甲弹，兼顾高速低伸弹道与 2~3 级强悍穿甲表现，专配 QBZ-191 步枪。",
                    "High-velocity 5.8x42mm steel-core service rifle cartridge for the QBZ-191.",
                    "5.8x42mm 新锐高穿甲步枪弹，专配 QBZ-191；压弹机已解锁 30 发批量工业压制。",
                    "High-velocity 5.8x42mm cartridge for QBZ-191; 30-round bulk reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmoPg7vRocket, Phase2PilotContent.GUID_AMMO_PG7V_ROCKET,
                    "PG-7V 破甲高爆火箭弹", "PG-7V HEAT Rocket",
                    "带尾部稳定翼的 85mm 聚能破甲高爆弹头，专供 RPG-7 单发装填，轰击范围内强效毁伤破甲与拆障。",
                    "Finned 85mm PG-7V shaped-charge HE rocket round exclusively for the RPG-7.",
                    "85mm PG-7V 破甲高爆火箭弹，专配 RPG-7；压弹机已解锁 2 枚装工业重工产线。",
                    "PG-7V HEAT rocket round for RPG-7; 2-round bulk reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdAmmo20x82mm, Phase2PilotContent.GUID_AMMO_20X82MM,
                    "20x82mm 高爆反器材弹", "20x82mm HEI Anti-Materiel",
                    "机炮级重型燃烧高爆 20mm 反器材巨弹，专配 NTW-20 实现最高 5 级穿透与弹着微破片溅射。",
                    "Autocannon-scale 20x82mm HEI cartridge engineered exclusively for the NTW-20.",
                    "20x82mm 反器材机炮级重弹，专配 NTW-20；压弹机已解锁 10 发批量工业重装产线。",
                    "20x82mm HEI round for NTW-20; 10-round bulk reloading unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagDeagle_7, Phase2PilotContent.GUID_MAG_DEAGLE_7,
                    "沙鹰 7发 .50 弹匣", "Desert Eagle 7-Round .50 Mag",
                    "单排厚壁冷钢 7 发 .50 AE 专用弹匣（枪店与军警区搜刮）。",
                    "Heavy 7-round steel .50 AE box magazine for the Desert Eagle.",
                    "7 发 .50 AE 重钢弹匣，专配沙漠之鹰；联动【简易车床】已解锁制造。",
                    "7-round .50 AE steel magazine for Desert Eagle; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagFiveseven_20, Phase2PilotContent.GUID_MAG_FIVESEVEN_20,
                    "57式 20发透窗弹匣", "Five-seveN 20-Round Mag",
                    "带聚合物数弹窗的 20 发 5.7x28mm 专用弹匣（枪店与军警区搜刮）。",
                    "20-round polymer 5.7x28mm pistol magazine for the FN Five-seveN.",
                    "20 发 5.7x28mm 聚合物弹匣，专配 FN Five-seveN；联动【简易车床】已解锁制造。",
                    "20-round 5.7x28mm magazine for FN Five-seveN; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagQbz191_30, Phase2PilotContent.GUID_MAG_QBZ191_30,
                    "QBZ-191 30发华夫格弯匣", "QBZ-191 30-Round Waffle Mag",
                    "增强尼龙防滑华夫格 30 发 5.8x42mm 专用弯弹匣（军事区搜刮）。",
                    "30-round reinforced waffle polymer 5.8x42mm magazine for the QBZ-191.",
                    "30 发 5.8x42mm 防滑华夫格弯匣，专配 QBZ-191；联动【简易车床】已解锁制造。",
                    "30-round 5.8x42mm waffle magazine for QBZ-191; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagUmp45_25, Phase2PilotContent.GUID_MAG_UMP45_25,
                    "UMP45 25发聚合物直匣", "UMP45 25-Round Stick Mag",
                    "双排 25 发半透明余弹窗 .45 ACP 聚合物直弹匣（枪店与军警区搜刮）。",
                    "25-round translucent-window polymer .45 ACP stick magazine for the HK UMP45.",
                    "25 发 .45 ACP 聚合物直匣，专配 HK UMP45；联动【简易车床】已解锁制造。",
                    "25-round .45 ACP magazine for HK UMP45; Simple Lathe recipe unlocked."),
                new DualDescEntry(
                    () => Phase2PilotContent.IdMagNtw20_3, Phase2PilotContent.GUID_MAG_NTW20_3,
                    "NTW-20 3发反器材弹匣", "NTW-20 3-Round 20mm Mag",
                    "高强度合金侧插式 3 发 20x82mm 巨型重弹匣（军事禁区与金库搜刮）。",
                    "Heavy 3-round side-feed 20x82mm box magazine for the Denel NTW-20.",
                    "3 发 20x82mm 侧插合金重弹匣，专配 NTW-20；联动【精密车床】已解锁制造。",
                    "3-round 20x82mm magazine for NTW-20; Precision Lathe recipe unlocked.")
            };
        }

        private static readonly int[] VANILLA_ARMOR_AND_GEAR_IDS =
        {
            10100, 10110, 10030, 10240, 10950, 10900, 10910, 10940,
            1302, 1617, 1625, 1076, 1077, 10040, 1083, 1085
        };

        private static readonly int[] VANILLA_LATHE_GUN_IDS =
        {
            400, 402, 403, 404, 415, 420, 421, 430, 432, 433, 440, 445, 485, 489
        };

        private static readonly int[] VANILLA_BULK_AMMO_IDS =
        {
            100, 101, 102, 103, 104, 105, 106, 107
        };

        private static readonly HashSet<int> _vanillaArmorGearSet = new HashSet<int>(VANILLA_ARMOR_AND_GEAR_IDS);
        private static readonly HashSet<int> _vanillaLatheGunSet = new HashSet<int>(VANILLA_LATHE_GUN_IDS);
        private static readonly HashSet<int> _vanillaBulkAmmoSet = new HashSet<int>(VANILLA_BULK_AMMO_IDS);

        private static void ApplyDualModeDescriptionsAndLinks(ItemManager im, bool unlocked)
        {
            if (im == null || im.itemAttrDic == null) return;

            Phase2PilotContent.SyncCustomAttachmentAmmoIds(im, unlocked);
            Phase2PilotContent.LinkVanillaGunParts(im, unlocked);

            string cnCode = !string.IsNullOrEmpty(LanguageRegistry.CnCode) ? LanguageRegistry.CnCode : "zh-CN";
            string enCode = !string.IsNullOrEmpty(LanguageRegistry.EnCode) ? LanguageRegistry.EnCode : "en";

            for (int i = 0; i < DUAL_MOD_DESCS.Length; i++)
            {
                var entry = DUAL_MOD_DESCS[i];
                int id = entry.GetId();
                if (id <= 10000) continue;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                if (attr == null) continue;

                string descCn = unlocked ? entry.DescCnLinked : entry.DescCnStandalone;
                string descEn = unlocked ? entry.DescEnLinked : entry.DescEnStandalone;
                attr.itemDescription = descCn;

                try
                {
                    string existingCnName = null;
                    string existingEnName = null;
                    try { existingCnName = ModLocaleManager.GetForLang(entry.Guid, cnCode)?.itemName; } catch { }
                    try { existingEnName = ModLocaleManager.GetForLang(entry.Guid, enCode)?.itemName; } catch { }

                    var cnLocale = new ModLocaleData();
                    cnLocale.langCode = cnCode;
                    cnLocale.modGuid = entry.Guid;
                    cnLocale.itemName = !string.IsNullOrEmpty(existingCnName) ? existingCnName : entry.NameCn;
                    cnLocale.itemDescription = descCn;
                    ModLocaleManager.UpdateCache(entry.Guid, cnLocale);

                    var enLocale = new ModLocaleData();
                    enLocale.langCode = enCode;
                    enLocale.modGuid = entry.Guid;
                    enLocale.itemName = !string.IsNullOrEmpty(existingEnName) ? existingEnName : entry.NameEn;
                    enLocale.itemDescription = descEn;
                    ModLocaleManager.UpdateCache(entry.Guid, enLocale);

                    ModLocaleManager.ApplyLocaleToAttr(entry.Guid, id);
                }
                catch { }

                ArsenalOverhaulCore.InvalidateDescCache(attr);
                try { attr.InvalidateDescriptionCache(); } catch { }
            }

            InvalidateVanillaDualDescCaches(im);
        }

        private static void InvalidateVanillaDualDescCaches(ItemManager im)
        {
            int[] extraIds =
            {
                406, 408, 410, 411, 416, 418, 423, 424, 431, 441, 446, 450, 451, 465,
                800, 801, 802, 803, 804, 806, 807, 808, 809, 812, 817, 818, 840, 841, 850, 855,
                875, 876, 880, 881,
                701, 709, 711, 723, 740, 741, 752, 760, 770
            };
            void Refresh(int itemId)
            {
                var a = ArsenalOverhaulCore.TryGetAttr(im, itemId);
                if (a == null) return;
                ArsenalOverhaulCore.InvalidateDescCache(a);
                try { a.InvalidateDescriptionCache(); } catch { }
            }
            for (int i = 0; i < VANILLA_ARMOR_AND_GEAR_IDS.Length; i++) Refresh(VANILLA_ARMOR_AND_GEAR_IDS[i]);
            for (int i = 0; i < VANILLA_LATHE_GUN_IDS.Length; i++) Refresh(VANILLA_LATHE_GUN_IDS[i]);
            for (int i = 0; i < VANILLA_BULK_AMMO_IDS.Length; i++) Refresh(VANILLA_BULK_AMMO_IDS[i]);
            for (int i = 0; i < extraIds.Length; i++) Refresh(extraIds[i]);
        }

        internal static void OnAfterGetItemDescription(ItemAttr attr, ref string result)
        {
            if (attr == null || string.IsNullOrEmpty(result)) return;
            // 仅作用于原版物品（防备原版军甲 ID=10030..10950 误被 >= 10000 过滤），自定义物品全部有 modGuid
            if (!string.IsNullOrEmpty(attr.modGuid)) return;
            if (result.IndexOf("[废土军械]", StringComparison.Ordinal) >= 0 ||
                result.IndexOf("[Wasteland Arsenal]", StringComparison.Ordinal) >= 0)
            {
                return;
            }

            int id = attr.itemId;
            if (id < 0) return;

            bool zh = LanguageRegistry.IsCurrentChinese();
            bool linked = _lastUnlockedState;
            string note = BuildVanillaDualNote(id, zh, linked);
            if (!string.IsNullOrEmpty(note))
            {
                result = result.TrimEnd('\n', '\r') + "\n\n" + (zh ? "[废土军械] " : "[Wasteland Arsenal] ") + note;
            }
        }

        private static string BuildVanillaDualNote(int id, bool zh, bool linked)
        {
            // 1. 现实向槽位/自带脚架握把/快慢机大修原版枪械
            switch (id)
            {
                case 421: // M249
                    return linked
                        ? (zh
                            ? "原厂自带折叠两脚架与速换重枪管（枪口与下挂槽锁定，脚架稳定性已并入白板；开放顶部瞄具与可拆枪托）；【精密车床】已开放军工制造。"
                            : "Integral folding bipod & quick-change barrel (barrel & underbarrel locked; innate bipod stability baked in; optics & stock open); Precision Lathe recipe unlocked.")
                        : (zh
                            ? "原厂自带折叠两脚架与速换重枪管（枪口与下挂槽锁定，脚架稳定性已并入白板；开放顶部瞄具与可拆枪托），仅于军事禁区稀有搜刮。"
                            : "Integral folding bipod & quick-change barrel (barrel & underbarrel locked; innate bipod stability baked in; optics & stock open); rare military-zone loot.");

                case 433: // RPK
                    return linked
                        ? (zh
                            ? "自带原厂折叠两脚架与实木护木（下挂槽锁定，开放枪口、俄系/通用瞄具与枪托）；【精密车床】已开放军工制造。"
                            : "Integral folding bipod & wood forend (underbarrel locked; muzzle, optics & stock open); Precision Lathe recipe unlocked.")
                        : (zh
                            ? "自带原厂折叠两脚架与实木护木（下挂槽锁定，开放枪口、俄系/通用瞄具与枪托），仅高阶军事搜刮获取。"
                            : "Integral folding bipod & wood forend (underbarrel locked; muzzle, optics & stock open); high-tier military loot.");

                case 445: // GM6 山猫
                    return linked
                        ? (zh
                            ? "枪管短后坐 .50 BMG 重狙：枪口与一体机匣锁定（严禁加装消音器），仅开放顶部高倍瞄具与下挂【Harris 重型折叠两脚架】；【精密车床】已开放制造。"
                            : "Short-recoil .50 BMG sniper: muzzle & stock locked (suppressors prohibited), optics & Harris Bipod open; Precision Lathe recipe unlocked.")
                        : (zh
                            ? "枪管短后坐 .50 BMG 重狙：枪口与一体机匣锁定（严禁加装消音器），仅开放顶部高倍瞄具与下挂【Harris 重型折叠两脚架】，终局军事/金库稀有搜刮。"
                            : "Short-recoil .50 BMG sniper: muzzle & stock locked (suppressors prohibited), optics & Harris Bipod open; endgame vault/military loot.");

                case 402: // MP5-K
                    return linked
                        ? (zh
                            ? "自带原厂一体成型前握把（下挂槽锁定，稳定性已并入白板），快慢机支持单发 / 3连发 / 全自动；【简易车床】已开放制造。"
                            : "Integral molded foregrip (underbarrel locked; stability baked in) with Semi / 3-Burst / Auto selector; Simple Lathe recipe unlocked.")
                        : (zh
                            ? "自带原厂一体成型前握把（下挂槽锁定，稳定性已并入白板），快慢机支持单发 / 3连发 / 全自动（商业/警用区搜刮）。"
                            : "Integral molded foregrip (underbarrel locked; stability baked in) with Semi / 3-Burst / Auto selector (commercial/police loot).");

                case 416: // B&T MP9
                    return zh
                        ? "归入副武器槽且自带原厂一体垂直前握把（下挂槽锁定，稳定性已并入白板），快慢机支持单发 / 3连发 / 全自动。"
                        : "Sidearm-slot PDW with integral molded vertical foregrip (underbarrel locked; stability baked in) and Semi / 3-Burst / Auto selector.";

                case 403: // AR-15
                    return linked
                        ? (zh
                            ? "快慢机支持单发 / 3连发 / 全自动，全 4 改装槽全面开放；【简易车床】已开放制造。"
                            : "Semi / 3-Burst / Auto selector with all 4 attachment slots open; Simple Lathe recipe unlocked.")
                        : (zh
                            ? "快慢机支持单发 / 3连发 / 全自动，全 4 改装槽全面开放（枪店/警/军用区搜刮）。"
                            : "Semi / 3-Burst / Auto selector with all 4 attachment slots open (gun shop / LEO / military loot).");

                case 408: // Vector .22 卡宾
                    return zh
                        ? "快慢机支持单发 / 3连发 / 全自动切换（全 4 槽可改）。"
                        : "Selectable Semi / 3-Round Burst / Full-Auto fire control (all 4 slots modifiable).";

                case 415: // VSS
                    return linked
                        ? (zh
                            ? "一体微声消音枪管（锁定枪口槽，支持俄系 PT-1 托、PSO-1M2 镜与下挂导轨）；【精密车床】已开放制造。"
                            : "Integral suppressed barrel (muzzle locked; supports PT-1 stock, PSO-1M2, and underbarrel rail); Precision Lathe recipe unlocked.")
                        : (zh
                            ? "一体微声消音枪管（锁定枪口槽，支持俄系 PT-1 托、PSO-1M2 镜与下挂导轨；高阶军区搜刮）。"
                            : "Integral suppressed barrel (muzzle locked; supports PT-1 stock, PSO-1M2, and underbarrel rail; military loot).");

                case 406:
                case 410:
                case 411:
                    return zh
                        ? "左轮转轮间隙漏气无法密闭燃气，枪口改装槽已锁定（不可加装消音器）。"
                        : "Revolver cylinder gap vents propellant gases; barrel/muzzle attachment slot locked (suppressors prohibited).";

                case 431:
                case 441:
                    return zh
                        ? "一体实木狙击托锁定（仅可加装枪口、光学瞄具与下挂【Harris 重型折叠两脚架】）。"
                        : "Monolithic wood rifle stock locked (barrel, optics, and Harris Heavy Bipod modifiable).";

                case 446:
                    return zh
                        ? "超短管 .50 BMG 孤注一掷手炮，无外挂改装导轨（不可加装消音器或握把）。"
                        : "Ultra-short .50 BMG hand-cannon with all exterior attachment slots locked.";

                case 450:
                    return zh
                        ? "复合弓仅开放瞄具位加装光学红点。"
                        : "Compound bow supports optics rail sights only.";

                case 451:
                    return zh
                        ? "传统木弓无现代战术导轨（全配件槽锁定）。"
                        : "Traditional wooden bow has all tactical attachment slots locked.";

                case 808:
                    return zh
                        ? "步枪重型加长枪管：大幅提升出膛初速、动能伤与远距精度，仅适配 5.56 / 7.62×39 步枪平台。"
                        : "Heavy rifle barrel boosting velocity, stopping power, and long-range accuracy (5.56 / 7.62x39 rifles only).";

                case 800:
                case 806:
                    return zh
                        ? "紧凑缩短枪管：加快近战反应射速与操控敏捷度，代价是出膛初速与远距离精度略微下降。"
                        : "Compact shortened barrel boosting CQB fire cadence and handling at the cost of velocity and long-range precision.";

                case 802:
                case 803:
                case 807:
                case 812:
                case 840:
                case 850:
                case 855:
                    return zh
                        ? "制式消音器：大幅降噪隐蔽并略微抑跳，因重心前置使极速连射间隔微增（左轮与短后坐 .50 反器材枪除外）。"
                        : "Standard suppressor slashing acoustic signature with mild recoil damping and a slight cadence trade-off (revolvers & .50 AMRs excluded).";

                case 801:
                case 804:
                case 809:
                case 841:
                    return zh
                        ? "枪口制退/抑制器：专精大幅削减后坐力并加快补枪恢复节奏（保留较大枪声，与消音器定位区分）。"
                        : "Muzzle brake/compensator specialized in heavy recoil reduction and rapid follow-up recovery without sound suppression.";

                case 817:
                case 818:
                    return linked
                        ? (zh
                            ? "仅限精密长枪与狙击步枪使用（手枪与霰弹枪不可装），亦兼容【电磁高斯狙击步枪】（能量类步枪除外）。"
                            : "Precision rifles & snipers only (no handguns/shotguns); also fits the crossover Gauss Rail Sniper.")
                        : (zh
                            ? "专为精密步枪与重狙打造，手枪与霰弹枪无法安装。"
                            : "Engineered for precision rifles and snipers; incompatible with handguns and shotguns.");
            }

            // 2. 其余开放重工车床的常规枪械 (400, 404, 420, 430, 432, 440, 485, 489)
            if (_vanillaLatheGunSet.Contains(id))
            {
                if (linked)
                {
                    bool simple = id == 400 || id == 430;
                    return zh
                        ? $"废土军械联动：已在【{(simple ? "简易车床" : "精密车床")}】解锁军工制造产线。"
                        : $"Industry Linked: Crafting unlocked at the {(simple ? "Simple Lathe" : "Precision Lathe")}.";
                }
                return zh
                    ? "独立搜刮定位：依武器定位在民用/商业警用/军事区对应等级宝箱中获取。"
                    : "Standalone Tiered Loot: Scavenged from region-appropriate civilian, police, or military containers.";
            }

            // 3. 16 套军用护甲/防化服/头盔/夜视仪/外骨骼/重盾
            if (_vanillaArmorGearSet.Contains(id))
            {
                return linked
                    ? (zh
                        ? "废土重工联动已解锁：可在对应工作台 / 化合台 / 精密车床进行军工制造。"
                        : "Industry Linked: Industrial workbench / chem / lathe crafting recipe unlocked.")
                    : (zh
                        ? "军规高阶防护装备：独立模式下维持高危搜刮区（军事/生化/核电/警用）稀有获取。"
                        : "Mil-Spec Protection: Standalone mode limits acquisition to high-tier regional scavenging.");
            }

            // 4. 8 种大批量工业压弹（仅联动 Set B 提示，Set A 保持纯净）
            if (linked && _vanillaBulkAmmoSet.Contains(id))
            {
                return zh
                    ? "重工压弹产线：压弹台同时保留弹壳低产复装与 15~60 发大批量工业量产双轨配方。"
                    : "Industry Linked: Both casing reloading and bulk industrial reloading (15-60x) are available at the Reloader.";
            }

            // 5. 原版 4 款高阶热成像/微光夜视瞄准器、9 款高阶重狙/弹鼓/弹链弹匣与隐藏电磁轨道枪
            switch (id)
            {
                case 875:
                case 876:
                case 880:
                case 881:
                    return linked
                        ? (zh
                            ? "高阶热成像 / 微光夜视光学镜：联动【工作台】已解锁工业光电制造产线。"
                            : "High-tier thermal / night-vision optic: industrial workbench line unlocked.")
                        : (zh
                            ? "高阶精密光电瞄具：木质工作台无法手工组装，仅限高危军事禁区搜刮获取。"
                            : "Precision thermal/NVG optic: cannot be hand-built on a wooden bench; loot in military zones.");
                case 701:
                case 709:
                case 711:
                case 723:
                case 760:
                    return linked
                        ? (zh
                            ? "扩容弹鼓 / 精密狙击弹匣：联动【简易车床】已解锁工业冲压制造。"
                            : "High-capacity drum / sniper box mag: Simple Lathe recipe unlocked.")
                        : (zh
                            ? "复杂供弹具：独立模式下无法手搓或 3D 打印，仅在对应等级区域搜刮获取。"
                            : "Precision drum / sniper magazine: scavenging-only in standalone mode.");
                case 740:
                case 741:
                case 752:
                case 770:
                    return linked
                        ? (zh
                            ? "军规重型弹鼓 / 弹链箱 / .50 重狙弹匣：联动【精密车床】已解锁工业制造。"
                            : "Mil-spec drum / belt box / .50 BMG mag: Precision Lathe recipe unlocked.")
                        : (zh
                            ? "军规重型供弹具：独立模式下仅限高阶军事禁区或金库搜刮获取，无法直接制作。"
                            : "Mil-spec heavy drum / belt / .50 BMG mag: endgame military scavenging only.");
                case 465:
                    return linked
                        ? (zh
                            ? "电磁轨道枪：联动【精密车床】已解锁特种军工制造产线。"
                            : "Electromagnetic Railgun: Precision Lathe recipe unlocked.")
                        : (zh
                            ? "试验型电磁武器：木质工作台禁止手搓，仅限高危特种区域极稀有搜刮获取。"
                            : "Experimental electromagnetic firearm: scavenging-only in standalone mode.");
            }

            return null;
        }

        private static void RollbackBridgeRecipes(ItemManager im)
        {
            RestoreReloaderDualTrackSorting();
            if (im != null && _bridgeCreatedRecipes.Count > 0)
            {
                if (im.allRecipeList != null)
                {
                    for (int i = 0; i < _bridgeCreatedRecipes.Count; i++)
                    {
                        try { im.allRecipeList.Remove(_bridgeCreatedRecipes[i]); } catch { }
                    }
                }
                for (int i = 0; i < _bridgeUnlockIds.Count; i++)
                {
                    int id = _bridgeUnlockIds[i];
                    var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                    if (attr != null)
                    {
                        ArsenalOverhaulCore.RemoveSpecificRecipesFromAttr(attr, _bridgeCreatedRecipes);
                        if (!Phase2PilotContent.IsStandaloneCraftableAttachmentId(id) &&
                            !Phase2PilotContent.IsStandaloneCraftableMagazineId(id) &&
                            !ArsenalArmorSystem.IsStandaloneCraftableArmorId(id) &&
                            (attr.recipeDataAry == null || attr.recipeDataAry.Length == 0))
                        {
                            attr.unlockByDefault = false;
                        }
                        ArsenalOverhaulCore.InvalidateDescCache(attr);
                    }
                }
            }
            ArsenalOverhaulCore.ResetPlayerSyncSentinel();
            _bridgeCreatedRecipes.Clear();
            _bridgeCreatedRecipePtrs.Clear();
            _bridgeRecipeKeys.Clear();
            _bridgeUnlockIds.Clear();
            _bridgeUnlockSet.Clear();
            _lastReloaderCountScanSize = -1;
            _reloaderCountByItem.Clear();
        }

        internal static bool IsBridgeCreatedRecipe(RecipeData recipe)
        {
            if (recipe == null || recipe.Pointer == IntPtr.Zero) return false;
            return _bridgeCreatedRecipePtrs.Contains(recipe.Pointer);
        }

        internal static bool HasMultipleReloaderRecipesForItem(ItemManager im, int itemId)
        {
            if (itemId < 0 || im == null || im.allRecipeList == null) return false;
            int cnt = im.allRecipeList.Count;
            if (_lastReloaderCountScanSize != cnt)
            {
                _lastReloaderCountScanSize = cnt;
                _reloaderCountByItem.Clear();
                for (int i = 0; i < cnt; i++)
                {
                    var r = im.allRecipeList[i];
                    if (r == null || r.itemId < 0 || r.craftPlatform != CraftPlatform.reloader) continue;
                    if (_reloaderCountByItem.TryGetValue(r.itemId, out int c))
                        _reloaderCountByItem[r.itemId] = c + 1;
                    else
                        _reloaderCountByItem[r.itemId] = 1;
                }
            }
            return _reloaderCountByItem.TryGetValue(itemId, out int hit) && hit >= 2;
        }

        private static void RecordOriginalReloaderOrder(RecipeData r)
        {
            if (r == null || r.Pointer == IntPtr.Zero) return;
            if (_modifiedReloaderPtrs.Add(r.Pointer))
            {
                _modifiedReloaderOriginals.Add((r, r.Pointer, r.craftDifficultyLevel, r.sortPriority));
            }
        }

        private static void RestoreReloaderDualTrackSorting()
        {
            for (int i = 0; i < _modifiedReloaderOriginals.Count; i++)
            {
                var e = _modifiedReloaderOriginals[i];
                if (e.recipe != null)
                {
                    try
                    {
                        e.recipe.craftDifficultyLevel = e.origDiff;
                        e.recipe.sortPriority = e.origSort;
                    }
                    catch { }
                }
            }
            _modifiedReloaderOriginals.Clear();
            _modifiedReloaderPtrs.Clear();
            _lastAlignedRecipeListCount = -1;
        }

        internal static void EnsureReloaderDualTrackAligned(ItemManager im)
        {
            if (!_lastUnlockedState || im == null || im.allRecipeList == null) return;
            int cnt = im.allRecipeList.Count;
            if (_lastAlignedRecipeListCount == cnt) return;
            AlignReloaderDualTrackSorting(im);
        }

        private static void AlignReloaderDualTrackSorting(ItemManager im)
        {
            if (im == null || im.allRecipeList == null) return;

            var dualTrackAmmoIds = new HashSet<int>
            {
                100, 101, 102, 103, 104, 105, 106, 107
            };
            void AddValid(int id)
            {
                if (Phase2PilotContent.IsValidModRuntimeId(id)) dualTrackAmmoIds.Add(id);
            }
            AddValid(Phase2PilotContent.IdAmmo762x51);
            AddValid(Phase2PilotContent.IdAmmo762x54r);
            AddValid(Phase2PilotContent.IdAmmo545x39);
            AddValid(Phase2PilotContent.IdAmmo57x28);
            AddValid(Phase2PilotContent.IdAmmo50Ae);
            AddValid(Phase2PilotContent.IdAmmo58x42);

            var heavySpecialAmmoIds = new HashSet<int>();
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoPg7vRocket))
                heavySpecialAmmoIds.Add(Phase2PilotContent.IdAmmoPg7vRocket);
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmo20x82mm))
                heavySpecialAmmoIds.Add(Phase2PilotContent.IdAmmo20x82mm);
            if (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdAmmoIndTungstenDart))
                heavySpecialAmmoIds.Add(Phase2PilotContent.IdAmmoIndTungstenDart);

            int cnt = im.allRecipeList.Count;
            for (int i = 0; i < cnt; i++)
            {
                var r = im.allRecipeList[i];
                if (r == null || r.itemId < 0 || r.craftPlatform != CraftPlatform.reloader) continue;
                if (dualTrackAmmoIds.Contains(r.itemId))
                {
                    RecordOriginalReloaderOrder(r);
                    r.sortPriority = 20;
                    r.craftDifficultyLevel = 0;
                }
                else if (heavySpecialAmmoIds.Contains(r.itemId))
                {
                    RecordOriginalReloaderOrder(r);
                    r.sortPriority = 10;
                    r.craftDifficultyLevel = 1;
                }
            }
            _lastAlignedRecipeListCount = cnt;
            _lastReloaderCountScanSize = -1;
        }

        private static int InstallIndustryManufacturingLines(ItemManager im)
        {
            int added = 0;

            int mWood = ResolveMaterial(im, GUID_IND_IRONWOOD, 0);
            int mAlu = ResolveMaterial(im, GUID_IND_DURALUMIN, 59);
            int mBrass = ResolveMaterial(im, GUID_IND_BRASS, 13);
            int mLead = ResolveMaterial(im, GUID_IND_LEAD_PLATE, 59);
            int mSpring = ResolveMaterial(im, GUID_IND_SPRING_STEEL, 35);
            int mTi = ResolveMaterial(im, GUID_IND_TITANIUM, 66);
            int mWC = ResolveMaterial(im, GUID_IND_TUNGSTEN_CARBIDE, 66);
            int mRubber = ResolveMaterial(im, GUID_IND_VULCANIZED_RUBBER, 34);
            int mAramid = ResolveMaterial(im, GUID_IND_ARAMID_FIBER, 30);
            int mPowder = ResolveMaterial(im, GUID_IND_SMOKELESS_POWDER, 7);
            int mSi = ResolveMaterial(im, GUID_IND_SILICON_WAFER, 28);
            int mPcb = ResolveMaterial(im, GUID_IND_PCB_BOARD, 29);
            int mHvCable = ResolveMaterial(im, GUID_IND_HV_CABLE, 13);
            int mGear = ResolveMaterial(im, GUID_IND_PRECISION_GEARBOX, 61);
            int mArmor = ResolveMaterial(im, GUID_IND_COMPOSITE_ARMOR_PLATE, 66);
            int mStrip = ResolveMaterial(im, GUID_IND_BRASS_STRIP, 13);
            int mTungCore = ResolveMaterial(im, GUID_IND_TUNGSTEN_AP_CORE, 64);
            int mRtg = ResolveMaterial(im, GUID_IND_RTG_CELL, 86);
            int mChitin = ResolveMaterial(im, GUID_IND_LIVING_CHITIN, 1050);
            int mNeural = ResolveMaterial(im, GUID_IND_NEURAL_BUNDLE, 1053);
            int mAcidEnz = ResolveMaterial(im, GUID_IND_FERRO_ACID_ENZYME, 1205);
            int mBioGland = ResolveMaterial(im, GUID_IND_NEMESIS_ACID_GLAND, 1050);
            int mVolt = ResolveMaterial(im, GUID_IND_NEMESIS_VOLT_MARROW, 1051);
            int mHorn = ResolveMaterial(im, GUID_IND_NEMESIS_BEHEMOTH_HORN, 1093);

            void AddRecipe(int outId, CraftPlatform plat, int outCnt, float mins, float iq, float craftSkill, params (int id, float cnt)[] ings)
            {
                if (outId < 0) return;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, outId);
                if (attr == null) return;
                if (_bridgeRecipeKeys.Contains((outId, plat, outCnt))) return;

                if (!ArsenalOverhaulCore.HasCraftRecipeOnPlatform(attr, plat) || outCnt > 1)
                {
                    var r = ArsenalOverhaulCore.CreateCustomCraftRecipe(
                        outId, plat, outCnt, mins, iq, craftSkill,
                        RecipeData.CraftAudioClipType.metalClip, ings);
                    ArsenalOverhaulCore.AppendCraftRecipeToAttr(attr, r);
                    ArsenalOverhaulCore.AppendRecipeToGlobalList(im, r);
                    _bridgeCreatedRecipes.Add(r);
                    if (r.Pointer != IntPtr.Zero) _bridgeCreatedRecipePtrs.Add(r.Pointer);
                    added++;
                }

                attr.unlockByDefault = true;
                ArsenalOverhaulCore.InvalidateDescCache(attr);
                _bridgeRecipeKeys.Add((outId, plat, outCnt));
                if (_bridgeUnlockSet.Add(outId))
                {
                    _bridgeUnlockIds.Add(outId);
                }
            }

            // 1. 12 件联动独占重型武器、特种弹药、300发弹鼓与军工精密配件
            AddRecipe(Phase2PilotContent.IdGunIndGaussRail, CraftPlatform.advancedLathe, 1, 90f, 8f, 10f,
                (mTi, 4f), (mWC, 3f), (mHvCable, 4f), (mPcb, 2f), (mVolt, 1f));
            AddRecipe(Phase2PilotContent.IdGunIndMinigunVulcan, CraftPlatform.advancedLathe, 1, 105f, 7f, 10f,
                (mWC, 4f), (mSpring, 4f), (mGear, 3f), (mHorn, 1f), (mPcb, 2f));
            AddRecipe(Phase2PilotContent.IdGunIndPulseLaser, CraftPlatform.advancedLathe, 1, 85f, 8f, 9f,
                (mTi, 3f), (mSi, 3f), (mPcb, 2f), (mHvCable, 3f), (mRtg, 1f));
            AddRecipe(Phase2PilotContent.IdGunIndAcidThrower, CraftPlatform.workbench, 1, 70f, 6f, 8f,
                (mAlu, 4f), (mRubber, 3f), (mGear, 2f), (mAcidEnz, 2f), (mBioGland, 1f));
            AddRecipe(Phase2PilotContent.IdGunIndPlasmaPlx9, CraftPlatform.advancedLathe, 1, 100f, 9f, 10f,
                (mTi, 4f), (mSi, 3f), (mHvCable, 4f), (mRtg, 1f), (mVolt, 1f));
            AddRecipe(Phase2PilotContent.IdGunIndArcCannon, CraftPlatform.advancedLathe, 1, 88f, 8f, 9f,
                (mTi, 3f), (mHvCable, 5f), (mPcb, 3f), (mVolt, 1f), (mNeural, 1f));
            AddRecipe(Phase2PilotContent.IdGunIndThermiteFlamer, CraftPlatform.workbench, 1, 76f, 7f, 8f,
                (mAlu, 4f), (mWC, 2f), (mRubber, 3f), (mGear, 2f), (mHorn, 1f));

            AddRecipe(Phase2PilotContent.IdAmmoIndTungstenDart, CraftPlatform.reloader, 15, 22f, 5f, 6f,
                (mTungCore, 2f), (mStrip, 1f), (mPowder, 2f));
            AddRecipe(Phase2PilotContent.IdAmmoIndFusionCell, CraftPlatform.workbench, 20, 24f, 6f, 7f,
                (mSi, 1f), (mHvCable, 2f), (mRtg, 1f));
            AddRecipe(Phase2PilotContent.IdAmmoIndBioAcidCan, CraftPlatform.ChemicalBench, 15, 22f, 5f, 6f,
                (mAcidEnz, 2f), (1205, 1f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdAmmoIndPlasmaCore, CraftPlatform.workbench, 16, 26f, 7f, 8f,
                (mSi, 1f), (mHvCable, 2f), (mRtg, 1f));
            AddRecipe(Phase2PilotContent.IdAmmoIndArcCap, CraftPlatform.workbench, 20, 22f, 6f, 7f,
                (mSi, 1f), (mHvCable, 2f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdAmmoIndThermiteFuel, CraftPlatform.ChemicalBench, 24, 20f, 5f, 6f,
                (mAlu, 2f), (mPowder, 3f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdMagIndVulcan300, CraftPlatform.advancedLathe, 1, 45f, 5f, 7f,
                (mSpring, 4f), (mTi, 2f), (mGear, 2f), (mBrass, 2f));
            AddRecipe(Phase2PilotContent.IdMagIndGauss8, CraftPlatform.advancedLathe, 1, 30f, 6f, 7f,
                (mTi, 2f), (mHvCable, 2f), (mSpring, 2f), (mWC, 1f));
            AddRecipe(Phase2PilotContent.IdMagIndLaser40, CraftPlatform.workbench, 1, 28f, 6f, 7f,
                (mSi, 2f), (mPcb, 1f), (mHvCable, 2f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdMagIndAcid25, CraftPlatform.ChemicalBench, 1, 32f, 5f, 6f,
                (mAlu, 3f), (mRubber, 2f), (mAcidEnz, 1f), (1205, 1f));
            AddRecipe(Phase2PilotContent.IdMagIndPlasma12, CraftPlatform.advancedLathe, 1, 34f, 7f, 8f,
                (mTi, 2f), (mSi, 2f), (mHvCable, 2f), (mPcb, 1f));
            AddRecipe(Phase2PilotContent.IdMagIndArc24, CraftPlatform.advancedLathe, 1, 30f, 6f, 7f,
                (mTi, 2f), (mHvCable, 3f), (mPcb, 1f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdMagIndThermite40, CraftPlatform.ChemicalBench, 1, 32f, 5f, 6f,
                (mAlu, 3f), (mRubber, 2f), (mSpring, 2f), (mGear, 1f));

            AddRecipe(Phase2PilotContent.IdPartIndOpticSmartFc, CraftPlatform.workbench, 1, 40f, 7f, 8f,
                (mSi, 2f), (mPcb, 2f), (mNeural, 1f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdPartIndMuzzleMagCoil, CraftPlatform.advancedLathe, 1, 42f, 7f, 8f,
                (mTi, 2f), (mHvCable, 3f), (mWC, 1f));
            AddRecipe(Phase2PilotContent.IdPartIndGripServoGyro, CraftPlatform.advancedLathe, 1, 38f, 6f, 7f,
                (mGear, 2f), (mPcb, 1f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdPartIndStockHydraulic, CraftPlatform.advancedLathe, 1, 38f, 6f, 7f,
                (mSpring, 3f), (mTi, 2f), (mRubber, 2f));

            // 2. 全 22 把定制实弹新枪制造业配方（简易车床 / 精密车床）
            AddRecipe(Phase2PilotContent.IdGunVector45, CraftPlatform.simpleLathe, 1, 45f, 4f, 6f, (mSpring, 2f), (mAlu, 2f), (mRubber, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunBenelliM4, CraftPlatform.simpleLathe, 1, 45f, 4f, 6f, (mSpring, 2f), (mAlu, 3f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdGunSks, CraftPlatform.simpleLathe, 1, 40f, 3f, 5f, (mSpring, 2f), (mWood, 3f), (59, 2f));
            AddRecipe(Phase2PilotContent.IdGunMosin, CraftPlatform.simpleLathe, 1, 42f, 3f, 5f, (mSpring, 2f), (mWood, 3f), (59, 2f));
            AddRecipe(Phase2PilotContent.IdGunDeagle50, CraftPlatform.simpleLathe, 1, 44f, 4f, 6f, (mSpring, 2f), (mAlu, 2f), (mWC, 1f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdGunFiveseven, CraftPlatform.simpleLathe, 1, 40f, 4f, 5f, (mSpring, 2f), (mRubber, 2f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunKar98k, CraftPlatform.simpleLathe, 1, 42f, 3f, 5f, (mSpring, 2f), (mWood, 3f), (59, 2f));
            AddRecipe(Phase2PilotContent.IdGunKsg12, CraftPlatform.simpleLathe, 1, 48f, 4f, 6f, (mSpring, 3f), (mRubber, 2f), (mAlu, 3f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunUmp45, CraftPlatform.simpleLathe, 1, 44f, 4f, 6f, (mSpring, 2f), (mRubber, 2f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunHk416, CraftPlatform.advancedLathe, 1, 60f, 5f, 7f, (mSpring, 3f), (mAlu, 3f), (mRubber, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunScarH, CraftPlatform.advancedLathe, 1, 65f, 5f, 8f, (mSpring, 3f), (mTi, 2f), (mAlu, 2f), (mGear, 2f));
            AddRecipe(Phase2PilotContent.IdGunAn94, CraftPlatform.advancedLathe, 1, 65f, 6f, 8f, (mSpring, 3f), (mGear, 2f), (mAlu, 2f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdGunQbz191, CraftPlatform.advancedLathe, 1, 62f, 6f, 8f, (mSpring, 3f), (mTi, 2f), (mRubber, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunP90, CraftPlatform.advancedLathe, 1, 55f, 5f, 7f, (mSpring, 2f), (mRubber, 3f), (mTi, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunAa12, CraftPlatform.advancedLathe, 1, 60f, 5f, 7f, (mSpring, 3f), (mAlu, 3f), (mGear, 2f));
            AddRecipe(Phase2PilotContent.IdGunSvd, CraftPlatform.advancedLathe, 1, 65f, 5f, 8f, (mSpring, 3f), (mWood, 2f), (mTi, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdGunAwm, CraftPlatform.advancedLathe, 1, 75f, 6f, 9f, (mWC, 2f), (mSpring, 3f), (mTi, 2f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdGunPkm, CraftPlatform.advancedLathe, 1, 80f, 6f, 9f, (mWC, 2f), (mSpring, 4f), (mGear, 2f), (mWood, 1f));
            AddRecipe(Phase2PilotContent.IdGunM240b, CraftPlatform.advancedLathe, 1, 80f, 6f, 9f, (mWC, 2f), (mSpring, 4f), (mTi, 2f), (mGear, 2f));
            AddRecipe(Phase2PilotContent.IdGunM82a1, CraftPlatform.advancedLathe, 1, 95f, 7f, 10f, (mWC, 4f), (mTi, 3f), (mSpring, 4f), (mGear, 3f));
            AddRecipe(Phase2PilotContent.IdGunRpg7, CraftPlatform.advancedLathe, 1, 82f, 6f, 9f, (mWC, 2f), (mTi, 3f), (mWood, 2f), (mGear, 2f));
            AddRecipe(Phase2PilotContent.IdGunNtw20, CraftPlatform.advancedLathe, 1, 100f, 7f, 10f, (mWC, 4f), (mTi, 4f), (mSpring, 4f), (mGear, 3f));

            // 3. 14 把原版代表性商业/制式枪械（未装工业仅搜刮，装工业即可造）
            AddRecipe(400, CraftPlatform.simpleLathe, 1, 35f, 3f, 5f, (mSpring, 2f), (mWood, 2f), (59, 2f));
            AddRecipe(402, CraftPlatform.simpleLathe, 1, 42f, 4f, 6f, (mSpring, 2f), (mAlu, 2f), (mRubber, 2f));
            AddRecipe(403, CraftPlatform.simpleLathe, 1, 50f, 4f, 6f, (mSpring, 3f), (mAlu, 3f), (mRubber, 1f));
            AddRecipe(430, CraftPlatform.simpleLathe, 1, 48f, 4f, 6f, (mSpring, 3f), (mWood, 2f), (59, 3f));
            AddRecipe(404, CraftPlatform.advancedLathe, 1, 58f, 5f, 7f, (mSpring, 3f), (mTi, 2f), (mRubber, 2f));
            AddRecipe(415, CraftPlatform.advancedLathe, 1, 60f, 6f, 8f, (mSpring, 3f), (mTi, 2f), (mGear, 1f));
            AddRecipe(420, CraftPlatform.advancedLathe, 1, 58f, 5f, 7f, (mSpring, 3f), (mAlu, 3f), (mRubber, 2f));
            AddRecipe(421, CraftPlatform.advancedLathe, 1, 75f, 5f, 8f, (mSpring, 4f), (mTi, 2f), (mGear, 2f));
            AddRecipe(432, CraftPlatform.advancedLathe, 1, 62f, 5f, 8f, (mSpring, 3f), (mTi, 2f), (mAlu, 2f));
            AddRecipe(433, CraftPlatform.advancedLathe, 1, 68f, 5f, 8f, (mSpring, 3f), (mWC, 1f), (mWood, 2f));
            AddRecipe(440, CraftPlatform.advancedLathe, 1, 62f, 5f, 8f, (mSpring, 3f), (mTi, 2f), (mRubber, 2f));
            AddRecipe(445, CraftPlatform.advancedLathe, 1, 90f, 7f, 10f, (mWC, 4f), (mTi, 3f), (mSpring, 3f), (mGear, 2f));
            AddRecipe(485, CraftPlatform.advancedLathe, 1, 65f, 6f, 8f, (mWC, 2f), (mSpring, 2f), (mGear, 2f));
            AddRecipe(489, CraftPlatform.advancedLathe, 1, 65f, 6f, 8f, (mTi, 3f), (mSpring, 3f), (mGear, 2f));

            // 4. 16 套原版军用防弹衣、防化服、头盔、夜视仪、外骨骼与重盾
            AddRecipe(10100, CraftPlatform.workbench, 1, 45f, 4f, 6f, (mAramid, 4f), (mRubber, 2f));
            AddRecipe(10110, CraftPlatform.workbench, 1, 50f, 4f, 6f, (mAramid, 5f), (mAlu, 2f));
            AddRecipe(10030, CraftPlatform.workbench, 1, 52f, 4f, 6f, (mAramid, 4f), (mArmor, 2f));
            AddRecipe(10240, CraftPlatform.workbench, 1, 60f, 5f, 7f, (mAramid, 5f), (mArmor, 2f), (mChitin, 1f));
            AddRecipe(10950, CraftPlatform.advancedLathe, 1, 75f, 6f, 8f, (mAramid, 6f), (mArmor, 4f), (mTi, 2f));
            AddRecipe(10900, CraftPlatform.workbench, 1, 45f, 5f, 6f, (mLead, 3f), (mRubber, 3f));
            AddRecipe(10910, CraftPlatform.advancedLathe, 1, 70f, 6f, 8f, (mLead, 5f), (mArmor, 3f), (mRubber, 3f));
            AddRecipe(10940, CraftPlatform.ChemicalBench, 1, 68f, 6f, 8f, (mRubber, 4f), (mAramid, 4f), (mChitin, 2f));
            AddRecipe(1302, CraftPlatform.workbench, 1, 30f, 4f, 5f, (mRubber, 2f), (mSi, 1f), (6, 3f));
            AddRecipe(1617, CraftPlatform.workbench, 1, 38f, 4f, 6f, (mAramid, 3f), (mArmor, 1f));
            AddRecipe(1625, CraftPlatform.advancedLathe, 1, 55f, 6f, 8f, (mTi, 3f), (mArmor, 2f), (mAramid, 2f));
            AddRecipe(1076, CraftPlatform.workbench, 1, 42f, 6f, 7f, (mSi, 2f), (mPcb, 1f), (mRubber, 2f));
            AddRecipe(1077, CraftPlatform.workbench, 1, 52f, 7f, 8f, (mSi, 3f), (mPcb, 2f), (mNeural, 1f));
            AddRecipe(10040, CraftPlatform.advancedLathe, 1, 110f, 8f, 10f, (mArmor, 5f), (mGear, 4f), (mHvCable, 4f), (mPcb, 2f), (mRtg, 1f));
            AddRecipe(1083, CraftPlatform.advancedLathe, 1, 120f, 8f, 10f, (mArmor, 6f), (mGear, 4f), (mNeural, 2f), (mRtg, 1f), (mHorn, 1f));
            AddRecipe(1085, CraftPlatform.advancedLathe, 1, 70f, 6f, 8f, (mArmor, 4f), (mWC, 2f), (mSi, 1f));

            // 5. 全 25 款中高级精密战术配件工业产线（光电工作台 11 款 / 简易车床 7 款 / 精密车床 7 款；未装工业模组时禁止手搓）
            AddRecipe(Phase2PilotContent.IdPartRmrMicro, CraftPlatform.workbench, 1, 20f, 3f, 5f, (mSi, 1f), (mPcb, 1f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdPartOpticOkp7Reflex, CraftPlatform.workbench, 1, 22f, 3f, 5f, (mSi, 1f), (mPcb, 1f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdPartPeq15Laser, CraftPlatform.workbench, 1, 24f, 4f, 5f, (mSi, 1f), (mPcb, 1f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdPartLightX300Laser, CraftPlatform.workbench, 1, 24f, 4f, 5f, (mSi, 1f), (mPcb, 1f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdPartLightPerst4Green, CraftPlatform.workbench, 1, 26f, 4f, 6f, (mSi, 1f), (mPcb, 1f), (mAlu, 1f), (mHvCable, 1f));
            AddRecipe(Phase2PilotContent.IdPartHoloG33, CraftPlatform.workbench, 1, 28f, 4f, 6f, (mSi, 2f), (mPcb, 1f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdPartOpticAcog4x, CraftPlatform.workbench, 1, 30f, 5f, 6f, (mSi, 2f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartOpticPso1_4x, CraftPlatform.workbench, 1, 30f, 5f, 6f, (mSi, 2f), (mAlu, 2f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdPartLpvo1_6x, CraftPlatform.workbench, 1, 32f, 5f, 6f, (mSi, 2f), (mPcb, 1f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartSniper12x, CraftPlatform.workbench, 1, 36f, 6f, 7f, (mSi, 2f), (mTi, 2f), (mPcb, 1f));
            AddRecipe(Phase2PilotContent.IdPartThermalNvg, CraftPlatform.workbench, 1, 40f, 7f, 8f, (mSi, 2f), (mPcb, 2f), (mNeural, 1f));

            AddRecipe(Phase2PilotContent.IdPartCompTactical, CraftPlatform.simpleLathe, 1, 20f, 2f, 4f, (mAlu, 2f), (mSpring, 1f));
            AddRecipe(Phase2PilotContent.IdPartMuzzleNoveskeKx3, CraftPlatform.simpleLathe, 1, 20f, 2f, 4f, (mAlu, 2f), (mSpring, 1f));
            AddRecipe(Phase2PilotContent.IdPartSuppOspreySmg, CraftPlatform.simpleLathe, 1, 26f, 3f, 5f, (mAlu, 2f), (mRubber, 1f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartGripRk1Zenit, CraftPlatform.simpleLathe, 1, 22f, 3f, 4f, (mAlu, 2f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdPartStockPrs, CraftPlatform.simpleLathe, 1, 26f, 3f, 5f, (mAlu, 2f), (mRubber, 2f), (mSpring, 1f));
            AddRecipe(Phase2PilotContent.IdPartStockUbrHeavy, CraftPlatform.simpleLathe, 1, 28f, 3f, 5f, (mAlu, 2f), (mSpring, 2f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdPartStockPt1Zenit, CraftPlatform.simpleLathe, 1, 28f, 4f, 5f, (mAlu, 2f), (mGear, 1f), (mSpring, 1f));

            AddRecipe(Phase2PilotContent.IdPartBrake50Heavy, CraftPlatform.advancedLathe, 1, 28f, 4f, 6f, (mTi, 1f), (mWC, 1f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdPartSuppSocomRc2, CraftPlatform.advancedLathe, 1, 30f, 5f, 7f, (mTi, 2f), (mAlu, 1f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartSuppSalvo12, CraftPlatform.advancedLathe, 1, 30f, 4f, 6f, (mAlu, 2f), (mTi, 1f), (mRubber, 2f));
            AddRecipe(Phase2PilotContent.IdPartSuppDtk4Zenit, CraftPlatform.advancedLathe, 1, 32f, 5f, 7f, (mTi, 2f), (mWC, 1f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartSuppHeavyWrap, CraftPlatform.advancedLathe, 1, 32f, 5f, 7f, (mTi, 2f), (mAramid, 2f));
            AddRecipe(Phase2PilotContent.IdPartBipodHeavy, CraftPlatform.advancedLathe, 1, 28f, 4f, 6f, (mTi, 1f), (mSpring, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartStockSkeletonTi, CraftPlatform.advancedLathe, 1, 30f, 5f, 6f, (mTi, 2f), (mSpring, 1f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdPartOpticVudu1_10x, CraftPlatform.workbench, 1, 36f, 6f, 7f, (mSi, 2f), (mTi, 2f), (mPcb, 1f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartOpticRangefinderDot, CraftPlatform.workbench, 1, 28f, 5f, 6f, (mSi, 1f), (mPcb, 2f), (mAlu, 1f), (mHvCable, 1f));
            AddRecipe(Phase2PilotContent.IdPartMuzzleFullChoke, CraftPlatform.simpleLathe, 1, 22f, 3f, 5f, (mAlu, 2f), (mSpring, 1f), (mWC, 1f));
            AddRecipe(Phase2PilotContent.IdPartMuzzle3ProngFlash, CraftPlatform.simpleLathe, 1, 22f, 3f, 5f, (mAlu, 2f), (mWC, 1f));
            AddRecipe(Phase2PilotContent.IdPartStockMcxFold, CraftPlatform.simpleLathe, 1, 26f, 4f, 5f, (mAlu, 2f), (mGear, 1f), (mSpring, 1f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdPartUbM9Bayonet, CraftPlatform.simpleLathe, 1, 24f, 3f, 5f, (mWC, 1f), (mTi, 1f), (mRubber, 1f));
            AddRecipe(Phase2PilotContent.IdPartUbMasterkey, CraftPlatform.advancedLathe, 1, 38f, 6f, 7f, (mTi, 2f), (mAlu, 2f), (mSpring, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdPartUbM203Gl, CraftPlatform.advancedLathe, 1, 42f, 7f, 8f, (mTi, 2f), (mWC, 1f), (mSpring, 2f), (mGear, 2f));

            // 6. 压弹机工业量产批量弹药盒（15~60x 一次成品，与原版/模组弹壳低产复装双轨并存）
            AddRecipe(101, CraftPlatform.reloader, 45, 18f, 3f, 5f, (mStrip, 2f), (mLead, 1f), (mPowder, 2f));
            AddRecipe(107, CraftPlatform.reloader, 30, 18f, 3f, 5f, (mStrip, 2f), (mLead, 2f), (mPowder, 2f));
            AddRecipe(100, CraftPlatform.reloader, 24, 20f, 3f, 5f, (mStrip, 1f), (mRubber, 2f), (mLead, 2f), (mPowder, 2f));
            AddRecipe(102, CraftPlatform.reloader, 30, 20f, 4f, 6f, (mStrip, 2f), (mBrass, 1f), (mPowder, 3f));
            AddRecipe(103, CraftPlatform.reloader, 60, 16f, 2f, 4f, (mStrip, 1f), (mLead, 1f), (mPowder, 1f));
            AddRecipe(104, CraftPlatform.reloader, 30, 20f, 4f, 6f, (mStrip, 2f), (mBrass, 1f), (mPowder, 3f));
            AddRecipe(105, CraftPlatform.reloader, 20, 22f, 5f, 7f, (mStrip, 2f), (mTungCore, 1f), (mPowder, 3f));
            AddRecipe(106, CraftPlatform.reloader, 15, 25f, 6f, 8f, (mBrass, 2f), (mTungCore, 2f), (mPowder, 4f));
            AddRecipe(Phase2PilotContent.IdAmmo762x51, CraftPlatform.reloader, 25, 22f, 4f, 6f, (mStrip, 2f), (mBrass, 1f), (mPowder, 3f));
            AddRecipe(Phase2PilotContent.IdAmmo762x54r, CraftPlatform.reloader, 25, 22f, 4f, 6f, (mStrip, 2f), (mTungCore, 1f), (mPowder, 3f));
            AddRecipe(Phase2PilotContent.IdAmmo545x39, CraftPlatform.reloader, 30, 20f, 4f, 6f, (mStrip, 2f), (mBrass, 1f), (mPowder, 2f));
            AddRecipe(Phase2PilotContent.IdAmmo57x28, CraftPlatform.reloader, 30, 20f, 5f, 7f, (mStrip, 2f), (mTungCore, 1f), (mPowder, 2f));
            AddRecipe(Phase2PilotContent.IdAmmo50Ae, CraftPlatform.reloader, 20, 22f, 4f, 6f, (mStrip, 2f), (mBrass, 2f), (mPowder, 3f));
            AddRecipe(Phase2PilotContent.IdAmmo58x42, CraftPlatform.reloader, 30, 20f, 5f, 7f, (mStrip, 2f), (mTungCore, 1f), (mPowder, 3f));
            AddRecipe(Phase2PilotContent.IdAmmoPg7vRocket, CraftPlatform.reloader, 2, 30f, 6f, 8f, (mAlu, 2f), (mTungCore, 2f), (mPowder, 4f));
            AddRecipe(Phase2PilotContent.IdAmmo20x82mm, CraftPlatform.reloader, 10, 28f, 6f, 8f, (mBrass, 3f), (mTungCore, 3f), (mPowder, 4f));

            // 7. 原版 4 款热成像/微光夜视瞄准器、隐藏电磁轨道枪、12 款定制高阶弹匣与 9 款原版高阶弹鼓/弹链/重狙弹匣工业产线
            AddRecipe(465, CraftPlatform.advancedLathe, 1, 95f, 8f, 10f, (mWC, 3f), (mTi, 3f), (mHvCable, 4f), (mPcb, 2f));
            AddRecipe(875, CraftPlatform.workbench, 1, 34f, 6f, 7f, (mSi, 2f), (mPcb, 1f), (mAlu, 2f));
            AddRecipe(876, CraftPlatform.workbench, 1, 38f, 7f, 8f, (mSi, 2f), (mPcb, 2f), (mNeural, 1f), (mAlu, 2f));
            AddRecipe(880, CraftPlatform.workbench, 1, 32f, 6f, 7f, (mSi, 2f), (mPcb, 1f), (mAlu, 1f), (mRubber, 1f));
            AddRecipe(881, CraftPlatform.workbench, 1, 36f, 6f, 8f, (mSi, 2f), (mPcb, 2f), (mAlu, 2f), (mRubber, 1f));

            AddRecipe(Phase2PilotContent.IdMagSvd10, CraftPlatform.simpleLathe, 1, 20f, 3f, 5f, (mSpring, 1f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdMagAwm_5, CraftPlatform.simpleLathe, 1, 22f, 4f, 5f, (mSpring, 1f), (mTi, 1f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdMagP90_50, CraftPlatform.simpleLathe, 1, 24f, 4f, 6f, (mSpring, 1f), (mRubber, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdMagDeagle_7, CraftPlatform.simpleLathe, 1, 18f, 3f, 5f, (mSpring, 1f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdMagFiveseven_20, CraftPlatform.simpleLathe, 1, 18f, 3f, 5f, (mSpring, 1f), (mRubber, 2f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdMagUmp45_25, CraftPlatform.simpleLathe, 1, 20f, 3f, 5f, (mSpring, 2f), (mRubber, 2f), (mAlu, 1f));
            AddRecipe(Phase2PilotContent.IdMagQbz191_30, CraftPlatform.simpleLathe, 1, 22f, 4f, 6f, (mSpring, 2f), (mRubber, 2f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdMagAa12_20, CraftPlatform.advancedLathe, 1, 28f, 4f, 6f, (mSpring, 2f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdMagPkm_100, CraftPlatform.advancedLathe, 1, 32f, 5f, 7f, (mSpring, 2f), (mAlu, 3f), (mGear, 1f));
            AddRecipe(Phase2PilotContent.IdMagM240b_100, CraftPlatform.advancedLathe, 1, 32f, 5f, 7f, (mSpring, 2f), (mAramid, 2f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdMagM82_10, CraftPlatform.advancedLathe, 1, 34f, 6f, 8f, (mSpring, 2f), (mTi, 2f), (mAlu, 2f));
            AddRecipe(Phase2PilotContent.IdMagNtw20_3, CraftPlatform.advancedLathe, 1, 34f, 6f, 8f, (mSpring, 2f), (mTi, 2f), (mWC, 1f));

            AddRecipe(701, CraftPlatform.simpleLathe, 1, 22f, 3f, 5f, (mSpring, 2f), (mAlu, 2f), (mRubber, 1f));
            AddRecipe(709, CraftPlatform.simpleLathe, 1, 20f, 3f, 4f, (mSpring, 2f), (mAlu, 1f), (mRubber, 1f));
            AddRecipe(711, CraftPlatform.simpleLathe, 1, 24f, 3f, 5f, (mSpring, 2f), (mAlu, 2f), (mRubber, 2f));
            AddRecipe(723, CraftPlatform.simpleLathe, 1, 22f, 3f, 5f, (mSpring, 2f), (mAlu, 2f), (mRubber, 1f));
            AddRecipe(760, CraftPlatform.simpleLathe, 1, 20f, 4f, 5f, (mSpring, 1f), (mAlu, 2f));
            AddRecipe(740, CraftPlatform.advancedLathe, 1, 26f, 4f, 6f, (mSpring, 2f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(741, CraftPlatform.advancedLathe, 1, 32f, 5f, 7f, (mSpring, 2f), (mAlu, 3f), (mGear, 1f));
            AddRecipe(752, CraftPlatform.advancedLathe, 1, 26f, 4f, 6f, (mSpring, 2f), (mAlu, 2f), (mGear, 1f));
            AddRecipe(770, CraftPlatform.advancedLathe, 1, 30f, 5f, 7f, (mSpring, 2f), (mTi, 2f), (mAlu, 1f));

            // 8. ZedArsenal v2.0.0 全套单兵战术护具、携板背心（outputBodyPartIndex=1）与活体甲壳板工业产线
            var armorRecipes = new List<(int itemId, CraftPlatform plat, float mins, float iq, float skill, (string guid, int fallbackId, float count)[] ings)>();
            ArsenalArmorSystem.CollectIndustryRecipeIds(armorRecipes);
            for (int i = 0; i < armorRecipes.Count; i++)
            {
                var ar = armorRecipes[i];
                if (ar.itemId < 1) continue;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, ar.itemId);
                if (attr == null) continue;
                if (_bridgeRecipeKeys.Contains((ar.itemId, ar.plat, 1))) continue;

                var resolvedIngs = new (int id, float count)[ar.ings.Length];
                for (int j = 0; j < ar.ings.Length; j++)
                {
                    var specIng = ar.ings[j];
                    int rid = specIng.guid.StartsWith("vanilla:", StringComparison.Ordinal)
                        ? specIng.fallbackId
                        : ResolveMaterial(im, specIng.guid, specIng.fallbackId);
                    resolvedIngs[j] = (rid, specIng.count);
                }

                if (!ArsenalOverhaulCore.HasCraftRecipeOnPlatform(attr, ar.plat))
                {
                    var r = ArsenalOverhaulCore.CreateCustomCraftRecipe(
                        ar.itemId, ar.plat, 1, ar.mins, ar.iq, ar.skill,
                        RecipeData.CraftAudioClipType.metalClip, resolvedIngs);
                    if (ArsenalArmorSystem.IsVestItem(ar.itemId))
                    {
                        r.outputBodyPartIndex = 1; // ItemType.Clothing 上衣躯干位
                    }
                    ArsenalOverhaulCore.AppendCraftRecipeToAttr(attr, r);
                    ArsenalOverhaulCore.AppendRecipeToGlobalList(im, r);
                    _bridgeCreatedRecipes.Add(r);
                    if (r.Pointer != IntPtr.Zero) _bridgeCreatedRecipePtrs.Add(r.Pointer);
                    added++;
                }

                attr.unlockByDefault = true;
                ArsenalOverhaulCore.InvalidateDescCache(attr);
                _bridgeRecipeKeys.Add((ar.itemId, ar.plat, 1));
                if (_bridgeUnlockSet.Add(ar.itemId)) _bridgeUnlockIds.Add(ar.itemId);
            }

            AlignReloaderDualTrackSorting(im);
            return added;
        }

        internal static void SyncCharacterUnlocks(CharacterData cd)
        {
            if (cd == null || _bridgeUnlockIds.Count == 0 || !_lastUnlockedState) return;
            var gc = GameController.instance;
            var playerCd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
            if (playerCd == null || cd.Pointer != playerCd.Pointer) return;

            var unlocked = cd.unlockedCraftItems;
            if (unlocked == null) return;

            // O(1) 哨兵检查，全齐备直接返回
            bool sentinelOk = unlocked.Contains(103) &&
                              unlocked.Contains(Phase2PilotContent.IdGunIndGaussRail) &&
                              unlocked.Contains(Phase2PilotContent.IdGunHk416) &&
                              unlocked.Contains(Phase2PilotContent.IdGunQbz191) &&
                              unlocked.Contains(Phase2PilotContent.IdPartRmrMicro) &&
                              unlocked.Contains(Phase2PilotContent.IdPartSuppSocomRc2) &&
                              unlocked.Contains(Phase2PilotContent.IdMagM82_10) &&
                              unlocked.Contains(Phase2PilotContent.IdMagNtw20_3) &&
                              unlocked.Contains(875) &&
                              unlocked.Contains(770) &&
                              unlocked.Contains(10950) &&
                              (Phase2PilotContent.IdGunIndPlasmaPlx9 <= 0 || unlocked.Contains(Phase2PilotContent.IdGunIndPlasmaPlx9)) &&
                              (Phase2PilotContent.IdMagIndGauss8 <= 0 || unlocked.Contains(Phase2PilotContent.IdMagIndGauss8)) &&
                              (Phase2PilotContent.IdMagIndLaser40 <= 0 || unlocked.Contains(Phase2PilotContent.IdMagIndLaser40)) &&
                              (Phase2PilotContent.IdMagIndAcid25 <= 0 || unlocked.Contains(Phase2PilotContent.IdMagIndAcid25)) &&
                              (Phase2PilotContent.IdMagIndPlasma12 <= 0 || unlocked.Contains(Phase2PilotContent.IdMagIndPlasma12)) &&
                              (Phase2PilotContent.IdMagIndArc24 <= 0 || unlocked.Contains(Phase2PilotContent.IdMagIndArc24)) &&
                              (Phase2PilotContent.IdMagIndThermite40 <= 0 || unlocked.Contains(Phase2PilotContent.IdMagIndThermite40)) &&
                              (ArsenalArmorSystem.IdPlateLivingChitin <= 0 || unlocked.Contains(ArsenalArmorSystem.IdPlateLivingChitin));
            if (sentinelOk) return;

            var existingSet = new HashSet<int>();
            for (int i = 0; i < unlocked.Count; i++) existingSet.Add(unlocked[i]);

            for (int i = 0; i < _bridgeUnlockIds.Count; i++)
            {
                int id = _bridgeUnlockIds[i];
                if (id >= 0 && existingSet.Add(id))
                {
                    unlocked.Add(id);
                }
            }
        }
    }
}
