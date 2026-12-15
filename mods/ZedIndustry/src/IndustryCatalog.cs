using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedIndustry
{
    internal enum IndustryMachineKind
    {
        HeavyProcess = 0,
        Generator = 1,
        Biotech = 2,
        AutoFarm = 3,
        WaterPump = 4,
        Hydroponic = 5,
        CoreDrill = 6,
        DeepExcavator = 7,
        LogisticsHub = 8,
        AutoAmmoPress = 9,
        TurretLoader = 10,
        ArsenalCnc = 11,
        RvDock = 12,
        MasterConsole = 13,
        EnergyStorage = 14,
    }

    internal sealed class IndustryItemDef
    {
        public string Guid;
        public int ItemId = -1;
        public string Category;
        public int Tier;
        public int GridW;
        public int GridH;
        public int StackMax;
        public float WeightKg;
        public float Price;
        public string NameZh;
        public string NameEn;
        public string DescZh;
        public string DescEn;
        public string SpriteFile;
        public ItemType ItemType = ItemType.Material;
        public ToolType ToolType = ToolType.None;
        public float MeleeDamage = 18f;
        public float MeleeInterval = 0.42f;
        public float WorldPpu = 64f;
        public Sprite Sprite;
        public ItemAttr RegisteredAttr;
    }

    internal sealed class IndustryOreDef
    {
        public int AttrId;
        public string Key;
        public string NameZh;
        public string NameEn;
        public string DescZh;
        public int Tier;
        public float MaxHp;
        public string SpriteFile;
        public string PrimaryDropGuid;
        public int PrimaryMin;
        public int PrimaryMax;
        public int SecondaryVanillaId = -1;
        public int SecondaryMin;
        public int SecondaryMax;
        public Color ParticleColor;
        public Sprite Sprite;
        public TerrainObjectAttr RegisteredAttr;
    }

    internal sealed class IndustryTreeDef
    {
        public int AttrId;
        public string Key;
        public string NameZh;
        public string NameEn;
        public string DescZh;
        public int Tier;
        public float MaxHp;
        public string SpriteFile;
        public string TappedSpriteFile;
        public string PrimaryDropGuid;
        public int PrimaryMin;
        public int PrimaryMax;
        public int SecondaryVanillaId = -1;
        public int SecondaryMin;
        public int SecondaryMax;
        public Color ParticleColor;
        public Sprite Sprite;
        public Sprite TappedSprite;
        public TerrainObjectAttr RegisteredAttr;
    }

    internal sealed class IndustryCostSpec
    {
        public string ModGuid;
        public int VanillaId = -1;
        public string[] CnKeys;
        public string[] EnKeys;
        public int Count;
        public string LabelZh;
    }

    internal sealed class IndustryMachineDef
    {
        public int AttrId;
        public string Key;
        public string ManifestKey;
        public string NameZh;
        public string NameEn;
        public string DescZh;
        public int Tier;
        public int WidthPx;
        public int HeightPx;
        public int WattageDelta; // positive = generates, negative = consumes
        public bool HiddenUnlessCrossover;
        public string RequiredCrossover; // "ZedArsenal" or "ZedRV"
        public IndustryMachineKind Kind;
        public string SpriteFile;
        public float WorldPpu = 18f;
        public float PivotY = 0.24f;
        public Vector2 ColliderSize = new Vector2(2.40f, 1.60f);
        public IndustryCostSpec[] BuildCost;
        public Sprite Sprite;
        public TerrainObjectAttr RegisteredAttr;
        public RecipeData RegisteredRecipe;
    }

    internal static class IndustryCatalog
    {
        internal const string MOD_GUID = "com.xiyue.zedzone.industry";
        internal const string MOD_NAME = "Wasteland Heavy Industry & BIOTECH Matrix (废土重工与生化矩阵)";
        internal const CraftPlatform PLATFORM_ARSENAL_CNC = (CraftPlatform)90;

        // World Ores (889601..889606)
        internal const int ID_ORE_BAUXITE = 889601;
        internal const int ID_ORE_LEAD_ZINC = 889602;
        internal const int ID_ORE_TITANIUM = 889603;
        internal const int ID_ORE_TUNGSTEN = 889604;
        internal const int ID_ORE_QUARTZ = 889605;
        internal const int ID_ORE_URANIUM = 889606;

        // World Trees (889620..889622)
        internal const int ID_TREE_LATEX_PINE = 889620;
        internal const int ID_TREE_IRONWOOD = 889621;
        internal const int ID_TREE_SPORE_BIOLUM = 889622;

        // Heavy + BIOTECH + Automation + Hidden Crossover Machines (889640..889671)
        internal const int M_CRUSHER = 889640;
        internal const int M_ARC_FURNACE = 889641;
        internal const int M_HYDRAULIC_PRESS = 889642;
        internal const int M_CHEM_CRACKER = 889643;
        internal const int M_NUCLEAR_REACTOR = 889644;
        internal const int M_BIOTECH_INCUBATOR = 889650;
        internal const int M_BIOMASS_GEN = 889651;
        internal const int M_AUTO_FARM = 889660;
        internal const int M_WATER_PUMP = 889661;
        internal const int M_HYDROPONIC_POD = 889662;
        internal const int M_CORE_DRILL = 889663;
        internal const int M_DEEP_EXCAVATOR = 889664;
        internal const int M_LOGISTICS_HUB = 889665;
        internal const int M_AMMO_PRESS = 889666;
        internal const int M_TURRET_LOADER = 889667;
        internal const int M_ARSENAL_CNC = 889670;
        internal const int M_RV_DOCK = 889671;
        internal const int M_MASTER_CONSOLE = 889672;
        internal const int M_TURBINE_GEN = 889673;
        internal const int M_BATTERY_T1 = 889674;
        internal const int M_BATTERY_T2 = 889675;
        internal const int M_BATTERY_T3 = 889676;

        // Exact 61 item GUIDs (base 57 + 4 conduit/belt builders)
        internal const string G_TOOL_SAP_TAPPER = "xiyue.industry.tool.sap_tapper";
        internal const string G_TOOL_CHAINSAW = "xiyue.industry.tool.chainsaw";
        internal const string G_TOOL_JACKHAMMER = "xiyue.industry.tool.jackhammer";
        internal const string G_TOOL_MINING_CHARGE = "xiyue.industry.tool.mining_charge";
        internal const string G_TOOL_MINING_LASER = "xiyue.industry.tool.mining_laser";
        internal const string G_TOOL_ACID_SPRAYER = "xiyue.industry.tool.acid_sprayer";
        internal const string G_TOOL_CONFIG_WRENCH = "xiyue.industry.tool.config_wrench";
        internal const string G_TOOL_ORE_PROSPECTOR = "xiyue.industry.tool.ore_prospector";

        internal const string G_ORE_BAUXITE = "xiyue.industry.ore.bauxite";
        internal const string G_ORE_LEAD_ZINC = "xiyue.industry.ore.lead_zinc";
        internal const string G_ORE_TITANIUM = "xiyue.industry.ore.titanium";
        internal const string G_ORE_TUNGSTEN = "xiyue.industry.ore.tungsten";
        internal const string G_ORE_QUARTZ = "xiyue.industry.ore.quartz";
        internal const string G_ORE_URANIUM = "xiyue.industry.ore.uranium";

        internal const string G_RAW_LATEX = "xiyue.industry.raw.latex_resin";
        internal const string G_RAW_IRONWOOD = "xiyue.industry.raw.ironwood";
        internal const string G_RAW_SPORE = "xiyue.industry.raw.spore_resin";

        internal const string G_DUST_IRON = "xiyue.industry.dust.iron";
        internal const string G_DUST_COPPER = "xiyue.industry.dust.copper";
        internal const string G_DUST_ALUMINUM = "xiyue.industry.dust.aluminum";
        internal const string G_DUST_LEAD = "xiyue.industry.dust.lead";
        internal const string G_DUST_ZINC = "xiyue.industry.dust.zinc";
        internal const string G_DUST_TITANIUM = "xiyue.industry.dust.titanium";
        internal const string G_DUST_TUNGSTEN = "xiyue.industry.dust.tungsten";
        internal const string G_DUST_SILICON = "xiyue.industry.dust.silicon";
        internal const string G_DUST_GOLD = "xiyue.industry.dust.gold_trace";

        internal const string G_INGOT_DURALUMIN = "xiyue.industry.ingot.duralumin";
        internal const string G_INGOT_BRASS = "xiyue.industry.ingot.brass";
        internal const string G_INGOT_LEAD_PLATE = "xiyue.industry.ingot.lead_plate";
        internal const string G_INGOT_SPRING_STEEL = "xiyue.industry.ingot.spring_steel";
        internal const string G_INGOT_TITANIUM = "xiyue.industry.ingot.titanium";
        internal const string G_INGOT_WC = "xiyue.industry.ingot.tungsten_carbide";

        internal const string G_CHEM_RUBBER = "xiyue.industry.chem.vulcanized_rubber";
        internal const string G_CHEM_ARAMID = "xiyue.industry.chem.aramid_fiber";
        internal const string G_CHEM_POWDER = "xiyue.industry.chem.smokeless_powder";
        internal const string G_CHEM_ACID = "xiyue.industry.chem.etching_acid";

        internal const string G_PART_SILICON_WAFER = "xiyue.industry.part.silicon_wafer";
        internal const string G_PART_PCB = "xiyue.industry.part.pcb_board";
        internal const string G_PART_HV_CABLE = "xiyue.industry.part.hv_cable";
        internal const string G_PART_GEARBOX = "xiyue.industry.part.precision_gearbox";
        internal const string G_PART_ARMOR_PLATE = "xiyue.industry.part.composite_armor_plate";
        internal const string G_PART_BRASS_STRIP = "xiyue.industry.part.brass_strip";
        internal const string G_PART_WC_CORE = "xiyue.industry.part.tungsten_ap_core";
        internal const string G_PART_CORE_SAMPLE = "xiyue.industry.part.core_sample";
        internal const string G_PART_UPG_SPEED = "xiyue.industry.part.upgrade_speed";
        internal const string G_PART_UPG_ENERGY = "xiyue.industry.part.upgrade_energy";
        internal const string G_PART_UPG_MUFFLER = "xiyue.industry.part.upgrade_muffler";
        internal const string G_PART_LOADER_BELT = "xiyue.industry.part.auto_loader_belt";
        internal const string G_PART_CONVEYOR_BELT = "xiyue.industry.part.conveyor_belt";
        internal const string G_PART_LOGISTICS_PIPE = "xiyue.industry.part.logistics_pipe";
        internal const string G_PART_FLUID_PIPE = "xiyue.industry.part.fluid_pipe";
        internal const string G_PART_POWER_CABLE = "xiyue.industry.part.power_cable";
        internal const string G_PART_ENERGY_CELL_T1 = "xiyue.industry.part.energy_cell_t1";
        internal const string G_PART_ENERGY_CELL_T3 = "xiyue.industry.part.energy_cell_t3";

        internal const string G_NUC_FUEL_PELLET = "xiyue.industry.nuclear.fuel_pellet";
        internal const string G_NUC_RTG_CELL = "xiyue.industry.nuclear.rtg_cell";

        internal const string G_BIO_CHITIN = "xiyue.industry.bio.living_chitin";
        internal const string G_BIO_NEURAL = "xiyue.industry.bio.neural_bundle";
        internal const string G_BIO_ACID_ENZYME = "xiyue.industry.bio.ferro_acid_enzyme";
        internal const string G_BIO_BIOLUM = "xiyue.industry.bio.biolum_fluid";
        internal const string G_BIO_NEMESIS_GLAND = "xiyue.industry.bio.nemesis_acid_gland";
        internal const string G_BIO_NEMESIS_MARROW = "xiyue.industry.bio.nemesis_volt_marrow";
        internal const string G_BIO_NEMESIS_HORN = "xiyue.industry.bio.nemesis_behemoth_horn";

        internal static readonly List<IndustryItemDef> AllItems = new List<IndustryItemDef>(64);
        internal static readonly Dictionary<string, IndustryItemDef> ItemsByGuid = new Dictionary<string, IndustryItemDef>(StringComparer.Ordinal);
        internal static readonly Dictionary<int, IndustryItemDef> ItemsById = new Dictionary<int, IndustryItemDef>();

        internal static readonly List<IndustryOreDef> AllOres = new List<IndustryOreDef>(8);
        internal static readonly Dictionary<int, IndustryOreDef> OresById = new Dictionary<int, IndustryOreDef>();

        internal static readonly List<IndustryTreeDef> AllTrees = new List<IndustryTreeDef>(4);
        internal static readonly Dictionary<int, IndustryTreeDef> TreesById = new Dictionary<int, IndustryTreeDef>();

        internal static readonly List<IndustryMachineDef> AllMachines = new List<IndustryMachineDef>(20);
        internal static readonly Dictionary<int, IndustryMachineDef> MachinesById = new Dictionary<int, IndustryMachineDef>();

        internal static readonly Dictionary<string, Sprite> VanillaOreRemasters = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        private static readonly List<UnityEngine.Object> _pinnedAssets = new List<UnityEngine.Object>(160);
        private static readonly List<RecipeData> _createdRecipes = new List<RecipeData>(32);

        private static bool _catalogInit;
        private static bool _spritesLoaded;
        private static bool _itemsInjected;
        private static bool _worldAttrsInjected;
        private static bool _hiddenArsenalUnlocked;
        private static bool _hiddenRvUnlocked;

        internal static bool IsIndustryWorldAttrId(int id)
        {
            return OresById.ContainsKey(id) || TreesById.ContainsKey(id) || MachinesById.ContainsKey(id);
        }

        internal static bool IsIndustryMachineId(int id) => MachinesById.ContainsKey(id);
        internal static bool IsIndustryOreId(int id) => OresById.ContainsKey(id);
        internal static bool IsIndustryTreeId(int id) => TreesById.ContainsKey(id);

        internal static int IdOf(string guid)
        {
            if (string.IsNullOrEmpty(guid)) return -1;
            if (ItemsByGuid.TryGetValue(guid, out var def) && def != null && def.ItemId >= 0)
                return def.ItemId;
            return BaseModData.ComputeRuntimeId(guid);
        }

        internal static IndustryItemDef GetItemDef(int itemId)
        {
            if (itemId < 0) return null;
            return ItemsById.TryGetValue(itemId, out var d) ? d : null;
        }

        internal static void EnsureInitialized()
        {
            if (_catalogInit) return;
            _catalogInit = true;
            BuildItemsCatalog();
            BuildWorldCatalog();
        }

        private static void BuildItemsCatalog()
        {
            AllItems.Clear();
            ItemsByGuid.Clear();
            ItemsById.Clear();

            void I(string guid, string cat, int tier, int gw, int gh, int stk, float wt, float price,
                string nzh, string nen, string dzh, string den, string sp,
                ItemType itype = ItemType.Material, ToolType ttype = ToolType.None,
                float meleeDmg = 18f, float meleeInt = 0.42f)
            {
                int rid = BaseModData.ComputeRuntimeId(guid);
                var d = new IndustryItemDef
                {
                    Guid = guid,
                    ItemId = rid,
                    Category = cat,
                    Tier = tier,
                    GridW = gw,
                    GridH = gh,
                    StackMax = stk,
                    WeightKg = Mathf.Clamp(wt, 0.05f, 49.5f),
                    Price = price,
                    NameZh = nzh,
                    NameEn = nen,
                    DescZh = dzh,
                    DescEn = den,
                    SpriteFile = sp,
                    ItemType = itype,
                    ToolType = ttype,
                    MeleeDamage = meleeDmg,
                    MeleeInterval = meleeInt,
                };
                AllItems.Add(d);
                ItemsByGuid[guid] = d;
                ItemsById[rid] = d;
            }

            // 1. Tools (8) - chainsaw/jackhammer/laser/sprayer are real equippable melee tools!
            I(G_TOOL_SAP_TAPPER, "tool", 1, 2, 2, 10, 0.35f, 95f,
                "树液割胶器", "Tree Sap Tapper Kit",
                "挂装于【野生橡胶脂松】树干按 [F] 加装铁槽与集胶桶，无需砍死树木即可持续周期收集天然生胶树脂，也可拆回复用。",
                "Attach to wild Latex Pine trunks via [F] to harvest natural latex resin sustainably without felling the tree.",
                "item_tool_sap_tapper.png");

            I(G_TOOL_CHAINSAW, "tool", 2, 7, 3, 1, 6.20f, 780f,
                "重型燃油链锯", "Heavy Fuel Chainsaw",
                "高转速二冲程双手破甲链锯（按住左键持续前锯，无需弹药）：约 1~1.5 秒极速锯倒树木/铁桦硬木（+1 额外木料），基础 68/跳（吃人物近战加成与暴击×1.8）、3 级破甲、贴脸可扫头；不可切割坚硬岩矿。",
                "High-RPM two-stroke chainsaw (hold LMB, no ammo needed): fells trees in ~1-1.5s (+1 bonus wood) and shreds close-range enemies (68 base/tick scaling with melee stats + 1.8x crit, tier-3 AP, close headshot sweep).",
                "item_tool_chainsaw.png", ItemType.RangedWeapon, ToolType.Chop, 36f, 0.09f);

            I(G_TOOL_JACKHAMMER, "tool", 2, 2, 4, 1, 8.50f, 890f,
                "高压气动破岩风镐", "Pneumatic Jackhammer",
                "重型气压碎岩镐（手持挥击），可高效击穿 2 阶钛铁金红石矿与 3 阶钨铬硬质矿。",
                "Pneumatic rock breaker capable of shattering Tier-2 Rutile and Tier-3 Wolframite veins.",
                "item_tool_jackhammer.png", ItemType.MeleeWeapon, ToolType.Dig, 44f, 0.26f);

            I(G_TOOL_MINING_CHARGE, "tool", 2, 1, 2, 10, 0.30f, 165f,
                "定向采矿雷管", "Shaped Mining Charge",
                "矿脉定向聚能爆破装药：靠近任意矿脉按 [F] 安放，2.5 秒后精准震碎周边 3.6m 内矿石掉落 100% 完整原矿。",
                "Place near any ore vein via [F] for a controlled 2.5s shaped blast harvesting intact ore in 3.6m.",
                "item_tool_mining_charge.png");

            I(G_TOOL_MINING_LASER, "tool", 3, 6, 3, 1, 5.40f, 2400f,
                "聚焦工业采矿激光器", "Focused Mining Laser",
                "高能光学激光采掘器（手持发射），无损切晶极速开采 3 阶硬矿与硬木并额外副产提纯矿粉。",
                "Precision optical mining beam that rapidly harvests Tier-3 ores & wood while yielding bonus purified dust.",
                "item_tool_mining_laser.png", ItemType.MeleeWeapon, ToolType.Dig, 62f, 0.20f);

            I(G_TOOL_ACID_SPRAYER, "tool", 3, 5, 2, 1, 4.20f, 1850f,
                "强酸溶矿喷雾器", "Bio-Acid Ore Sprayer",
                "喷洒浓缩噬铁强酸酶（手持挥击或靠近矿脉按 [F]）：令目标矿脉软化 45 秒（采掘伤害 ×2.5 且额外暴击掉落）。",
                "Coats hard veins in ferro-acid enzyme for 45s (2.5x mining speed + bonus drops).",
                "item_tool_acid_sprayer.png", ItemType.MeleeWeapon, ToolType.Dig, 26f, 0.28f);

            I(G_TOOL_CONFIG_WRENCH, "auto", 1, 3, 1, 1, 1.10f, 140f,
                "工业配置扳手", "Industrial Configurator Wrench",
                "通用机械与传送带全能配置器（放快捷栏或背包左键装备手持，绝不右键误丢！）：左键两点一拉直角秒铺【工业滚轴传送带】【密闭物流管】【加压输水管】与【高压输电电缆】（按 [R] 切换拐向）；右键循环切换 6 大模式或取消拉线；调口/转向模式点边缘调拉取/推送/断开、点中心转向或开关电源；无损快拆模式一键拆单节/整条管线或全额打包回收设备！",
                "Mekanism-style Configurator (hotbar or LMB equip, safe from RMB drop): LMB drag/2-click to lay Belts, Logistics Pipes, Fluid Pipes & Power Cables ([R] flips L-turn); RMB cycles modes; Configure adjusts Extract/Insert/Disabled ports, rotates belts or toggles power; Dismantle packs cells, lines or machines 100% losslessly.",
                "item_tool_config_wrench.png");

            I(G_TOOL_ORE_PROSPECTOR, "auto", 1, 2, 3, 1, 0.85f, 360f,
                "手持地质矿脉雷达", "Handheld Mineral Prospector",
                "内置 10×9 专用岩芯样本舱（可装 30 根 1×3 岩芯管）。在背包左键点击打开样本舱放入【地质岩芯样本管】，点击使用、双击或放快捷栏（亦可按 [Home]）即可开启原版 M 键视野分块矿脉地图，实时追踪各区块矿产配比与剩余储量。",
                "Built-in 10x9 Core Sample Bay (holds 30 1x3 tubes). Left-click in bag to insert Core Tubes, then use/double-click/hotbar (or press [Home]) to open the chunked live Ore Survey Map.",
                "item_tool_ore_prospector.png");

            // 2. Raw Ores & Biomass (9)
            I(G_ORE_BAUXITE, "ore", 1, 2, 2, 100, 0.08f, 18f,
                "铝土矿石", "Bauxite Ore",
                "1 阶工业原矿：可在【电熔炉】1:1 粗炼起步航空硬铝锭，或在【破碎洗矿机】洗出 2× 高纯氧化铝粉。",
                "Tier-1 ore: smelts 1:1 into starter Duralumin in Electric Furnace or washes into 2x Alumina Dust.",
                "item_ore_bauxite.png");

            I(G_ORE_LEAD_ZINC, "ore", 1, 2, 2, 100, 0.10f, 22f,
                "铅锌伴生矿", "Lead-Zinc Ore",
                "1 阶工业原矿：可在【电熔炉】粗炼防辐射铅板，或在【破碎洗矿机】洗选分离精制铅粉、精制锌粉与伴生硫粉。",
                "Tier-1 polymetallic ore: smelts starter lead/brass or washes into Lead, Zinc, and Sulfur.",
                "item_ore_lead_zinc.png");

            I(G_ORE_TITANIUM, "ore", 2, 2, 2, 100, 0.10f, 58f,
                "钛铁金红石矿", "Rutile Titanium Ore",
                "2 阶深层重工原矿：须经洗矿与【电弧合金冶炼炉】高温精炼成军工钛合金锭。",
                "Tier-2 high-strength ore refined in the Electric Arc Furnace into Aerospace Titanium.",
                "item_ore_titanium.png");

            I(G_ORE_TUNGSTEN, "ore", 3, 2, 2, 100, 0.14f, 92f,
                "钨铬硬质矿", "Wolframite Ore",
                "3 阶极硬矿石：经【破碎洗矿机】+【电弧炉】炼成碳化钨硬质合金与穿甲弹芯。",
                "Tier-3 ultra-hard ore refined into Tungsten Carbide and AP penetrator cores.",
                "item_ore_tungsten.png");

            I(G_ORE_QUARTZ, "ore", 1, 2, 2, 100, 0.06f, 16f,
                "高纯石英砂", "High-Purity Quartz",
                "1 阶光学基础矿：洗选可得多晶硅粉，或直接在熔炉烧制优质玻璃。",
                "Tier-1 quartz crystal washed into Polysilicon Dust or smelted into glass.",
                "item_ore_quartz.png");

            I(G_ORE_URANIUM, "ore", 3, 2, 2, 50, 0.20f, 145f,
                "沥青铀矿", "Pitchblende Ore",
                "3 阶核能矿石：经【分馏裂解化工塔】提纯为浓缩核燃料丸，驱动同位素核反应堆。",
                "Tier-3 radioactive ore enriched at the Chemical Cracking Tower for nuclear power.",
                "item_ore_uranium.png");

            I(G_RAW_LATEX, "raw", 1, 2, 2, 100, 0.06f, 14f,
                "天然生胶树脂", "Natural Latex Resin",
                "自野生橡胶脂松割胶或采伐获取：既可在【化学台】低速硫化，也能直接用于起造【化工塔】防卡死。",
                "Harvested from Latex Pines; directly crafts starter Chemical Tower or vulcanizes into rubber.",
                "item_raw_latex_resin.png");

            I(G_RAW_IRONWOOD, "raw", 2, 3, 2, 100, 0.12f, 34f,
                "高密铁桦木", "High-Density Ironwood",
                "采伐铁桦变异硬木取得的高强度耐冲击硬木，用于重工枪托与结构加固件。",
                "Ultra-dense mutated hardwood prized for firearm stocks and structural framing.",
                "item_raw_ironwood.png");

            I(G_RAW_SPORE, "raw", 2, 2, 2, 100, 0.06f, 36f,
                "活性孢子树脂", "Active Spore Resin",
                "二岛生物胶：供给【BIOTECH 活性生物培养舱】培育活体再生甲壳素与神经导电束。",
                "Active fungal resin used in BIOTECH Incubator bio-synthesis.",
                "item_raw_spore_resin.png");

            // 3. Dusts (9)
            I(G_DUST_IRON, "dust", 1, 2, 1, 100, 0.06f, 14f, "纯净铁矿粉", "Purified Iron Dust", "洗矿机对原版铁矿 1→2 翻倍产物，入炉稳定出铁块。", "2x Iron Dust from Crushing/Washing vanilla iron ore.", "item_dust_iron.png");
            I(G_DUST_COPPER, "dust", 1, 2, 1, 100, 0.06f, 15f, "纯净铜矿粉", "Purified Copper Dust", "洗矿机对原版铜矿 1→2 翻倍产物（伴生微金砂）。", "2x Copper Dust from vanilla copper ore with trace gold byproduct.", "item_dust_copper.png");
            I(G_DUST_ALUMINUM, "dust", 1, 2, 1, 100, 0.05f, 16f, "高纯氧化铝粉", "Alumina Dust", "铝土矿洗选翻倍产物，提炼航空硬铝。", "2x Alumina Dust washed from Bauxite Ore.", "item_dust_aluminum.png");
            I(G_DUST_LEAD, "dust", 1, 2, 1, 100, 0.09f, 18f, "精制铅粉", "Refined Lead Dust", "铅锌矿洗选分离产物，压制防辐射铅板与弹头铅芯。", "Lead Dust separated from Lead-Zinc Ore.", "item_dust_lead.png");
            I(G_DUST_ZINC, "dust", 1, 2, 1, 100, 0.07f, 18f, "精制锌粉", "Refined Zinc Dust", "铅锌矿洗选分离产物，配合铜粉熔炼军工黄铜。", "Zinc Dust alloyed with Copper to forge Cartridge Brass.", "item_dust_zinc.png");
            I(G_DUST_TITANIUM, "dust", 2, 2, 1, 100, 0.06f, 38f, "海绵钛粉", "Titanium Sponge Dust", "钛铁金红石矿洗选产物，送入电弧炉熔炼军工钛合金。", "Sponge Titanium Dust refined into Aerospace Titanium.", "item_dust_titanium.png");
            I(G_DUST_TUNGSTEN, "dust", 3, 2, 1, 100, 0.09f, 58f, "仲钨酸铵粉", "Tungsten Powder", "钨铬硬质矿洗选产物，送入电弧炉煅烧碳化钨合金。", "Tungsten powder smelted with carbon in Arc Furnace.", "item_dust_tungsten.png");
            I(G_DUST_SILICON, "dust", 1, 2, 1, 100, 0.05f, 16f, "多晶硅粉", "Polysilicon Dust", "高纯石英洗选产物，用于熔铸单晶硅光学晶圆。", "Purified silicon feedstock for Monocrystal Silicon Wafers.", "item_dust_silicon.png");
            I(G_DUST_GOLD, "dust", 2, 2, 1, 100, 0.05f, 75f, "伴生微金砂", "Trace Gold Dust", "洗选铜矿与石英的珍贵伴生副产物，军规 PCB 镀金焊点关键料。", "Trace gold byproduct required for Mil-Spec PCB & neural bundles.", "item_dust_gold_trace.png");

            // 4. Ingots (6)
            I(G_INGOT_DURALUMIN, "ingot", 1, 2, 1, 100, 0.08f, 48f, "航空硬铝锭", "Duralumin Ingot", "轻质高强铝合金（支持原版电炉 1:1 起步熔炼，电弧炉产量翻倍），全系重工机械与房车基础骨架。", "Lightweight structural alloy (starter smelting supported in Electric Furnace).", "item_ingot_duralumin.png");
            I(G_INGOT_BRASS, "ingot", 1, 2, 1, 100, 0.10f, 44f, "军工黄铜锭", "Cartridge Brass Ingot", "铜锌高温合金，冲压黄铜弹壳带与精密阀门的核心材质。", "Cartridge brass smelted from copper & zinc for ammo strips.", "item_ingot_brass.png");
            I(G_INGOT_LEAD_PLATE, "ingot", 2, 2, 2, 50, 0.30f, 52f, "高密防辐射铅板", "Radiation Lead Plate", "反应堆屏蔽层、防化服内衬与弹药重铅芯专用板材。", "Dense radiation shielding & ammunition core lead plate.", "item_ingot_lead_plate.png");
            I(G_INGOT_SPRING_STEEL, "ingot", 2, 2, 1, 100, 0.11f, 64f, "特种弹簧钢锭", "Spring Steel Ingot", "高回弹高韧性特种钢（支持 T1 起步锻造），枪机复进簧、弹匣与液压冲压机骨架必需材料。", "High-resilience spring steel for firearms, magazines & press frames.", "item_ingot_spring_steel.png");
            I(G_INGOT_TITANIUM, "ingot", 2, 2, 1, 100, 0.09f, 140f, "军工钛合金锭", "Aerospace Titanium Ingot", "电弧合金炉独家高温合炼的航天级钛合金，兼备超轻重量与极高抗压强度。", "Arc-furnace aerospace titanium ingot for advanced guns & rigs.", "item_ingot_titanium.png");
            I(G_INGOT_WC, "ingot", 3, 2, 1, 100, 0.15f, 210f, "碳化钨硬质合金锭", "Tungsten Carbide Ingot", "电弧合金炉终极超硬金属陶瓷合金，打造穿甲弹芯、反器材重狙与深层钻头。", "Extreme-hardness Arc-Furnace cermet for AP cores & heavy drills.", "item_ingot_tungsten_carbide.png");

            // 5. Chemicals (4)
            I(G_CHEM_RUBBER, "chem", 1, 2, 2, 100, 0.08f, 42f, "硫化工业橡胶", "Vulcanized Rubber", "原版化学台可低速硫化，【化工塔】可高效翻倍量产：高压电缆外皮、密封圈与防振组件。", "Industrial vulcanized rubber for seals, cable jackets & armor.", "item_chem_vulcanized_rubber.png");
            I(G_CHEM_ARAMID, "chem", 2, 2, 2, 100, 0.08f, 88f, "芳纶防弹纤维", "Aramid Kevlar Fiber", "耐高温抗撕裂合成纤维织物，防弹护甲与复合装甲夹层主料。", "High-tensile aramid fiber woven for ballistic armor & plates.", "item_chem_aramid_fiber.png");
            I(G_CHEM_POWDER, "chem", 2, 1, 2, 100, 0.08f, 36f, "双基无烟发射药", "Double-Base Smokeless Powder", "残渣极少、膛压一致的军用无烟发射药，驱动全自动弹药压装线。", "Clean-burning smokeless propellant for bulk ammo lines.", "item_chem_smokeless_powder.png");
            I(G_CHEM_ACID, "chem", 2, 1, 2, 50, 0.16f, 72f, "工业蚀刻强酸", "Industrial Etching Acid", "高纯强酸溶剂，负责单晶硅/军规 PCB 蚀刻、核燃料萃取与噬铁酶培养。", "Concentrated etching reagent for PCBs, wafers & uranium fuel.", "item_chem_etching_acid.png");

            // 6. Precision Parts & Automation Components (18)
            I(G_PART_SILICON_WAFER, "part", 2, 2, 2, 50, 0.08f, 95f, "单晶硅光学晶圆", "Monocrystal Silicon Wafer", "光学传感器、太阳能电池片与军规 PCB 的核心半导体基板。", "Semiconductor wafer for optics, solar arrays & PCB substrates.", "item_part_silicon_wafer.png");
            I(G_PART_PCB, "part", 2, 2, 2, 50, 0.10f, 160f, "军规印刷电路板", "Mil-Spec PCB Board", "三防镀金精密主板：火控瞄具、数控工坊、智能终端与无人机中枢。", "Ruggedized gold-plated PCB powering CNC benches, optics & AI hubs.", "item_part_pcb_board.png");
            I(G_PART_HV_CABLE, "part", 2, 2, 2, 50, 0.20f, 84f, "高导绝缘电缆卷", "High-Voltage Insulated Cable", "耐高温硫化橡胶包覆多股粗铜缆，供重工电站、机甲与房车岸电使用。", "Heavy-duty insulated copper cable for high-wattage machinery.", "item_part_hv_cable.png");
            I(G_PART_GEARBOX, "part", 2, 2, 2, 20, 0.60f, 185f, "精密合金齿轮组", "Precision Alloy Gearbox", "液压冲压精密齿箱：机甲关节、数控主轴与深层采矿钻机动力传动件。", "Precision-machined gearbox for CNC mills, mechs & excavators.", "item_part_precision_gearbox.png");
            I(G_PART_ARMOR_PLATE, "part", 3, 3, 3, 20, 1.00f, 420f, "钛钨复合装甲板", "Ti-W Composite Armor Plate", "钛合金+碳化钨+芳纶三明治复合重甲，泰坦机甲、重型房车与终局重盾必备。", "Layered Ti-W-Kevlar composite armor plate.", "item_part_composite_armor_plate.png");
            I(G_PART_BRASS_STRIP, "part", 2, 2, 2, 100, 0.08f, 32f, "黄铜弹壳冲压带", "Brass Casing Strip", "1 块军工黄铜冲压出 4 条连续弹壳胚带，弹药流水线倍增胚料。", "Pre-punched cartridge brass strips feeding automated ammo presses.", "item_part_brass_strip.png");
            I(G_PART_WC_CORE, "part", 3, 2, 1, 100, 0.08f, 65f, "碳化钨穿甲弹芯", "Tungsten AP Penetrator Core", "高密度碳化钨穿甲弹芯：批量压制 5.7/7.62/.50 BMG 与高斯钨镖。", "Armor-piercing tungsten penetrator cores for high-tier rounds.", "item_part_tungsten_ap_core.png");
            I(G_PART_CORE_SAMPLE, "auto", 1, 1, 3, 1, 0.45f, 40f, "地质岩芯样本管", "Geological Core Sample Tube", "【地质钻探取样仪】抽出的区块密封岩芯管，独立保存区块坐标；装入【手持地质矿脉雷达】样本舱后即可在全图矿脉地图上高亮并实时追踪剩余储量。", "Sealed rock core storing chunk mineral coordinates; insert into Handheld Mineral Prospector bay to track live reserves on the Ore Survey Map.", "item_part_core_sample.png");
            I(G_PART_UPG_SPEED, "auto", 2, 2, 2, 16, 0.12f, 240f, "过载加速芯片", "Speed Upgrade Chip", "通用升级插卡（每台机器最多叠 ×4）：加工/采矿/压弹速率飙升至 1.75×/2.75×/4.0×/5.5×，但功耗按通用机械曲线暴涨至 1.9×/3.6×/6.8×/12.0×（强烈建议搭配节能芯片）。", "Machine upgrade card (up to 4x): boosts speed up to 5.5x while power surges exponentially up to 12.0x.", "item_part_upgrade_speed.png");
            I(G_PART_UPG_ENERGY, "auto", 2, 2, 2, 16, 0.14f, 240f, "电容节能芯片", "Energy Efficiency Chip", "通用升级插卡（每台机器最多叠 ×4）：功耗按 68%/46%/31%/20% 阶梯直降（满插省电 80%！），并提供最高 4500Wh 内置断电缓冲电容。", "Machine upgrade card (up to 4x): cuts power draw up to 80% + up to 4500Wh capacitor buffer.", "item_part_upgrade_energy.png");
            I(G_PART_UPG_MUFFLER, "auto", 2, 2, 2, 16, 0.18f, 220f, "消音防尸潮与扩域模块", "Acoustic Muffler & Range Module", "通用升级插卡：大幅压低设备引怪噪音 75%，插在农站/装弹器/水泵上还可扩大覆盖半径！", "Cuts machine zombie-aggro noise 75% and expands farm/loader/pump radius.", "item_part_upgrade_muffler.png");
            I(G_PART_LOADER_BELT, "auto", 2, 2, 2, 20, 0.35f, 155f, "自动供弹导轨组件", "Auto-Loader Feed Chute", "建造【全自动弹药压装线】与【自动炮台供弹装弹器】的核心柔性弹链导轨。", "Articulated brass feed chute powering auto-ammo lines and turret loaders.", "item_part_auto_loader_belt.png");
            I(G_PART_CONVEYOR_BELT, "auto", 1, 2, 2, 100, 0.10f, 20f, "工业滚轴传送带", "Industrial Conveyor Belt", "机械动力风可视化滚轴传送带（手持配置扳手两点铺设）：真实物品排成队列沿带面滑动送入机器/箱子/炮台；通电后自动提速；人或丧尸踩上去会被顺向推走（可造基地防御陷阱！）。", "Create-style dynamic roller belt (lay with Configurator Wrench): carries visible item icons into machines/chests/turrets, boosts when powered, and pushes players & zombies along its flow.", "item_part_conveyor_belt.png");
            I(G_PART_LOGISTICS_PIPE, "auto", 1, 2, 2, 100, 0.10f, 22f, "密闭物流运输管", "Pneumatic Logistics Pipe", "通用机械风四向自动拼接钢玻物流管（配置扳手拉设）：在机器、储物箱、炮台与物流枢纽之间以 3.2 格/秒高速闭环自动分拣与调拨物品。", "Mekanism-style 16-way auto-tiling item conduit (lay with Configurator Wrench): routes items cleanly between extractors, filtered machines, chests, turrets & hubs at 3.2 cells/s.", "item_part_logistics_pipe.png");
            I(G_PART_FLUID_PIPE, "auto", 1, 2, 2, 100, 0.09f, 18f, "加压流体输水管", "Pressurized Fluid Pipe", "通用机械风蔚蓝加压输水管（配置扳手拉设）：将【电动深井抽水泵】的地下水经真实连通管网输送至洗矿机、自动农场、水培舱、化工塔、培养舱与房车补给坞。", "Mekanism-style pressurized fluid conduit (lay with Configurator Wrench): routes groundwater from Deep-Well Water Pumps to washers, farms, hydroponics, crackers, biotech incubators & RV docks.", "item_part_fluid_pipe.png");
            I(G_PART_POWER_CABLE, "auto", 1, 2, 2, 100, 0.08f, 18f, "通用高压输电电缆", "Universal Power Cable", "通用机械风黄黑高压输电电缆（配置扳手拉设）：手工将生物质/涡轮/核反应堆或原版发电设备接入用电机器与储能箱，组建真实有序的基地工业电网。", "Mekanism-style HV power cable (lay with Configurator Wrench): connects biomass/turbine/nuclear/vanilla power sources to machines & batteries cleanly without messy auto-wires.", "item_part_power_cable.png");
            I(G_PART_ENERGY_CELL_T1, "auto", 1, 2, 2, 1, 1.60f, 240f, "工业便携储能块", "Portable Energy Cell (T1)", "1 阶高密便携式蓄电单元（容量 2.50 kWh | 充放 1,500W | 占格 2×2）：可放入【储能建筑】充/放电槽实现人肉运电、野外无电缆直插任意耗电机器独立运行，或在背包左键菜单一键给带电装备及附近房车快充。", "Tier-1 portable power cell (2.50 kWh | 1,500W | 2x2): recharge in Energy Storage bays, plug directly into machines off-grid, or fast-charge battery gear & RVs from inventory.", "item_part_energy_cell_t1.png");
            I(G_PART_ENERGY_CELL_T3, "auto", 3, 2, 3, 1, 3.20f, 1650f, "高能超导能量匣", "Superconducting Energy Cell (T3)", "3 阶军工级超导便携储能匣（容量 20.0 kWh | 充放 8,000W | 占格 2×3）：超高密度便携储能核心，可直接为电弧炉、激光钻等重型设备提供长效离网续航，支持背包一键快充。", "Tier-3 superconducting field energy cell (20.0 kWh | 8,000W | 2x3): sustains heavy tier-2/3 machines off-grid and bulk-transports energy cleanly.", "item_part_energy_cell_t3.png");

            // 7. Nuclear (2)
            I(G_NUC_FUEL_PELLET, "nuclear", 3, 1, 2, 20, 0.60f, 620f, "浓缩核燃料丸", "Enriched Nuclear Fuel Pellet", "经高纯铀浓缩或【乏燃料棒(278)】再处理获得，一颗可供小型核反应堆持续稳定 30kW 满功率发电 1800 秒。", "Enriched reactor fuel pellet yielding long-duration 30kW output for 1800s.", "item_nuclear_fuel_pellet.png");
            I(G_NUC_RTG_CELL, "nuclear", 3, 3, 3, 10, 2.00f, 1650f, "同位素温差核电池", "Radioisotope RTG Cell", "长效自发热衰变固态核电池，泰坦核炉芯、脉冲激光炮组与高能武器续航核心。", "Long-life radioisotope battery powering Titan cores & energy arms.", "item_nuclear_rtg_cell.png");

            // 8. BIOTECH + Nemesis (7)
            I(G_BIO_CHITIN, "bio", 2, 2, 2, 50, 0.18f, 175f, "活性再生甲壳素", "Living Regenerative Chitin", "由丧尸突变组织与孢子树脂共生培育的仿生自愈甲壳基质。", "Bio-engineered chitin matrix capable of slow structural self-repair.", "item_bio_living_chitin.png");
            I(G_BIO_NEURAL, "bio", 3, 2, 2, 50, 0.12f, 340f, "生物神经导电束", "Bio-Neural Wetware Bundle", "活体湿件神经突触信号束：热感夜视融合镜、泰坦神经元座舱与智能火控核心材料。", "Wetware bio-neural conduits for thermal optics and Titan cockpits.", "item_bio_neural_bundle.png");
            I(G_BIO_ACID_ENZYME, "bio", 2, 1, 2, 50, 0.15f, 195f, "浓缩噬铁强酸酶", "Ferro-Acid Bio-Enzyme", "专噬重金属晶格的生化溶矿强酸酶：灌装强酸溶矿喷雾器与生物酸蚀弹药。", "Bio-acid enzyme that softens hard metal ores & arms bio-acid launchers.", "item_bio_ferro_acid_enzyme.png");
            I(G_BIO_BIOLUM, "bio", 2, 1, 2, 50, 0.12f, 110f, "生物冷光培养液", "Bioluminescent Culture Fluid", "稳定持续发出冷绿生物荧光的高活性培养液，可驱动无电荧光菌植水培。", "Bioluminescent nutrient fluid fueling indoor hydroponic cycles.", "item_bio_biolum_fluid.png");
            I(G_BIO_NEMESIS_GLAND, "bio", 3, 2, 3, 20, 0.45f, 520f, "王水级蚀甲强酸腺体", "Aqua-Regia Acid Gland", "《ZedNemesis》强敌【熔铁厄兽】稀有生化器官，培养舱提纯可得大量高浓度噬铁强酸酶。", "Recovered from Bio-Acid Spitters; refines into high-yield ferro-acid enzymes.", "item_bio_nemesis_acid_gland.png");
            I(G_BIO_NEMESIS_MARROW, "bio", 3, 2, 3, 20, 0.40f, 560f, "超导生物电髓", "Superconducting Bio-Volt Marrow", "《ZedNemesis》强敌【高压磁暴猎犬】核心电极髓质，可高产生物神经导电束。", "Harvested from Volt Hounds; supercharges neural bundle & Gauss synthesis.", "item_bio_nemesis_volt_marrow.png");
            I(G_BIO_NEMESIS_HORN, "bio", 3, 3, 3, 20, 0.80f, 680f, "重装活体角质甲片", "Heavy Living Chitin Plate", "《ZedNemesis》强敌【破城巨犀】脱落的天然多层生物角质重甲，顶级再生装甲素材。", "Heavy horned chitin armor plate dropped by Iron Behemoths.", "item_bio_nemesis_behemoth_horn.png");
        }

        private static void BuildWorldCatalog()
        {
            AllOres.Clear();
            OresById.Clear();
            AllTrees.Clear();
            TreesById.Clear();
            AllMachines.Clear();
            MachinesById.Clear();

            IndustryCostSpec Mat(int vanillaId, int cnt, string modGuid, string labelZh, string[] cn = null, string[] en = null)
            {
                return new IndustryCostSpec
                {
                    VanillaId = vanillaId,
                    Count = cnt,
                    ModGuid = modGuid,
                    LabelZh = labelZh,
                    CnKeys = cn ?? Array.Empty<string>(),
                    EnKeys = en ?? Array.Empty<string>(),
                };
            }

            void O(int id, string key, string nzh, string nen, string dzh, int tier, float hp, string sp,
                string priGuid, int pmin, int pmax, int secVan, int smin, int smax, Color pcol)
            {
                var o = new IndustryOreDef
                {
                    AttrId = id,
                    Key = key,
                    NameZh = nzh,
                    NameEn = nen,
                    DescZh = dzh,
                    Tier = tier,
                    MaxHp = hp,
                    SpriteFile = sp,
                    PrimaryDropGuid = priGuid,
                    PrimaryMin = pmin,
                    PrimaryMax = pmax,
                    SecondaryVanillaId = secVan,
                    SecondaryMin = smin,
                    SecondaryMax = smax,
                    ParticleColor = pcol,
                };
                AllOres.Add(o);
                OresById[id] = o;
            }

            O(ID_ORE_BAUXITE, "ore_bauxite", "铝土矿脉", "Bauxite Ore Vein",
                "赤褐色红土风化层中的富铝结核岩脉（1 阶：铁镐 / 简易镐可采）。", 1, 420f, "world_ore_bauxite.png",
                G_ORE_BAUXITE, 3, 5, 2, 1, 2, new Color(0.72f, 0.42f, 0.28f, 1f));
            O(ID_ORE_LEAD_ZINC, "ore_lead_zinc", "铅锌伴生矿脉", "Lead-Zinc Ore Vein",
                "灰蓝方铅矿与闪锌矿共生岩体（1 阶：铁镐 / 风镐可采）。", 1, 480f, "world_ore_lead_zinc.png",
                G_ORE_LEAD_ZINC, 3, 5, 38, 0, 1, new Color(0.55f, 0.58f, 0.66f, 1f));
            O(ID_ORE_TITANIUM, "ore_titanium", "钛铁金红石矿脉", "Rutile Titanium Vein",
                "坚硬玄武岩中嵌生暗紫银色金红石晶刃（2 阶：需气动风镐 / 激光 / 强酸软化）。", 2, 720f, "world_ore_titanium.png",
                G_ORE_TITANIUM, 2, 4, 3, 1, 2, new Color(0.54f, 0.45f, 0.68f, 1f));
            O(ID_ORE_TUNGSTEN, "ore_tungsten", "钨铬硬质矿脉", "Wolframite Ore Vein",
                "极高硬度黑钨岩脊（3 阶：推荐风镐 + 强酸溶矿喷雾或聚焦采矿激光）。", 3, 960f, "world_ore_tungsten.png",
                G_ORE_TUNGSTEN, 2, 3, 2, 1, 1, new Color(0.38f, 0.42f, 0.48f, 1f));
            O(ID_ORE_QUARTZ, "ore_quartz", "高纯石英硅砂脉", "High-Purity Quartz Vein",
                "风化砂岩刺出的冰白六棱石英簇（1 阶：铁镐 / 简易镐可采）。", 1, 380f, "world_ore_quartz.png",
                G_ORE_QUARTZ, 4, 6, 28, 1, 1, new Color(0.84f, 0.88f, 0.92f, 1f));
            O(ID_ORE_URANIUM, "ore_uranium", "沥青铀矿簇", "Pitchblende Uranium Cluster",
                "裂岩缝隙间隐隐透出幽绿微光的放射性晶簇（3 阶：近身带微弱环境辐射警报）。", 3, 840f, "world_ore_uranium.png",
                G_ORE_URANIUM, 2, 3, -1, 0, 0, new Color(0.45f, 0.88f, 0.36f, 1f));

            void T(int id, string key, string nzh, string nen, string dzh, int tier, float hp, string sp, string tapSp,
                string priGuid, int pmin, int pmax, int secVan, int smin, int smax, Color pcol)
            {
                var t = new IndustryTreeDef
                {
                    AttrId = id,
                    Key = key,
                    NameZh = nzh,
                    NameEn = nen,
                    DescZh = dzh,
                    Tier = tier,
                    MaxHp = hp,
                    SpriteFile = sp,
                    TappedSpriteFile = tapSp,
                    PrimaryDropGuid = priGuid,
                    PrimaryMin = pmin,
                    PrimaryMax = pmax,
                    SecondaryVanillaId = secVan,
                    SecondaryMin = smin,
                    SecondaryMax = smax,
                    ParticleColor = pcol,
                };
                AllTrees.Add(t);
                TreesById[id] = t;
            }

            T(ID_TREE_LATEX_PINE, "tree_latex_pine", "野生橡胶脂松", "Wild Latex Resin Pine",
                "纯野生天然产胶松：可用【树液割胶器】按 [F] 挂桶持续收胶，亦可斧锯砍伐。",
                1, 340f, "world_tree_latex_pine.png", "world_tree_latex_pine_tapped.png",
                G_RAW_LATEX, 1, 2, 1, 2, 3, new Color(0.48f, 0.52f, 0.28f, 1f));
            T(ID_TREE_IRONWOOD, "tree_ironwood", "铁桦变异硬木", "Mutated Ironwood Tree",
                "重金属变异古木（2 阶：需消防斧 / 多功能斧 / 燃油链锯高效采伐）。",
                2, 620f, "world_tree_ironwood.png", null,
                G_RAW_IRONWOOD, 3, 5, 6, 1, 2, new Color(0.42f, 0.40f, 0.38f, 1f));
            T(ID_TREE_SPORE_BIOLUM, "tree_spore_biolum", "孢子寄生荧光菌树", "Bioluminescent Spore Tree",
                "携带冷光菌囊的变异树，砍伐产出活性孢子树脂（BIOTECH 生化核心料）。",
                2, 460f, "world_tree_spore_biolum.png", null,
                G_RAW_SPORE, 2, 4, 0, 1, 2, new Color(0.26f, 0.80f, 0.54f, 1f));

            void M(int id, string key, string mkey, string nzh, string nen, string dzh, int tier,
                int w, int h, float ppu, float pivotY, float colW, float colH,
                int watt, IndustryMachineKind kind, string sp,
                bool hidden = false, string reqMod = null, params IndustryCostSpec[] cost)
            {
                var m = new IndustryMachineDef
                {
                    AttrId = id,
                    Key = key,
                    ManifestKey = mkey,
                    NameZh = nzh,
                    NameEn = nen,
                    DescZh = dzh,
                    Tier = tier,
                    WidthPx = w,
                    HeightPx = h,
                    WorldPpu = ppu,
                    PivotY = pivotY,
                    ColliderSize = new Vector2(colW, colH),
                    WattageDelta = watt,
                    Kind = kind,
                    SpriteFile = sp,
                    HiddenUnlessCrossover = hidden,
                    RequiredCrossover = reqMod,
                    BuildCost = cost ?? Array.Empty<IndustryCostSpec>(),
                };
                AllMachines.Add(m);
                MachinesById[id] = m;
            }

            // 7 Heavy & BIOTECH machines + T2 Turbine (calibrated against vanilla player ~2.5wu, OilTank 5.33wu, BioLab_Tank 4x5wu)
            M(M_CRUSHER, "machine_crusher_washer", "machine_crusher_washer",
                "重型颚式破碎洗矿机", "Heavy Jaw Crusher & Washer",
                "(-240W) T1 核心翻倍洗选：1 原矿 -> 2 纯净矿粉，筛出伴生微金砂/硫；连水泵加速 35%。",
                1, 64, 64, 17.0f, 0.24f, 2.65f, 1.75f, -240, IndustryMachineKind.HeavyProcess, "world_machine_crusher_washer.png", false, null,
                Mat(59, 8, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(1082, 1, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }),
                Mat(8, 6, null, "铁块", new[] { "铁块" }, new[] { "Iron" }),
                Mat(13, 4, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }));

            M(M_ARC_FURNACE, "machine_arc_furnace", "machine_arc_furnace",
                "电弧合金冶炼炉", "Electric Arc Alloy Furnace",
                "(-1600W) T2 高温合金冶金：双/三元矿粉高效合炼硬铝/黄铜/铅板/弹簧钢，独家熔炼军工钛合金与碳化钨。",
                2, 64, 64, 17.0f, 0.24f, 2.65f, 1.75f, -1600, IndustryMachineKind.HeavyProcess, "world_machine_arc_furnace.png", false, null,
                Mat(-1, 8, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(13, 10, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(59, 8, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(29, 4, null, "精密零件", new[] { "精密零件", "电子零件" }, new[] { "Precision" }));

            M(M_HYDRAULIC_PRESS, "machine_hydraulic_press", "machine_hydraulic_press",
                "液压冲压与线材轧机", "Hydraulic Press & Wire Mill",
                "(-950W) T2 精密冷锻/轧制：冲压单晶硅晶圆、军规 PCB、高导电缆、精密齿轮、复合装甲、弹壳带与穿甲芯。",
                2, 64, 64, 17.0f, 0.24f, 2.65f, 1.75f, -950, IndustryMachineKind.HeavyProcess, "world_machine_hydraulic_press.png", false, null,
                Mat(-1, 6, G_INGOT_SPRING_STEEL, "特种弹簧钢锭", null, null),
                Mat(1082, 2, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }),
                Mat(59, 8, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(13, 8, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }));

            M(M_CHEM_CRACKER, "machine_chem_cracker", "machine_chem_cracker",
                "分馏裂解化工塔", "Chemical Cracking Tower",
                "(-850W) T2 高产石化化工：量产硫化橡胶、芳纶纤维、无烟发射药、蚀刻强酸，并能提纯浓缩核燃料丸与再处理乏燃料棒。",
                2, 64, 80, 15.0f, 0.20f, 2.70f, 1.85f, -850, IndustryMachineKind.HeavyProcess, "world_machine_chem_cracker.png", false, null,
                Mat(-1, 8, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(-1, 6, G_RAW_LATEX, "天然生胶树脂", null, null),
                Mat(28, 10, null, "玻璃", new[] { "玻璃" }, new[] { "Glass" }),
                Mat(61, 6, null, "机械元件", new[] { "机械元件" }, new[] { "Mechanical" }));

            M(M_NUCLEAR_REACTOR, "machine_nuclear_reactor", "machine_nuclear_reactor",
                "小型模块化同位素核反应堆", "Modular Isotope Nuclear Reactor",
                "(+30.0kW) T3 终局核能中枢：燃烧浓缩核燃料丸或乏燃料棒输出 30,000W，须用【通用高压输电电缆】联网供电或给储能电池充电。",
                3, 64, 80, 15.0f, 0.20f, 2.70f, 1.85f, 30000, IndustryMachineKind.Generator, "world_machine_nuclear_reactor.png", false, null,
                Mat(-1, 24, G_INGOT_LEAD_PLATE, "高密防辐射铅板", null, null),
                Mat(-1, 16, G_INGOT_TITANIUM, "军工钛合金锭", null, null),
                Mat(-1, 8, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(-1, 12, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null),
                Mat(-1, 4, G_PART_ARMOR_PLATE, "钛钨复合装甲板", null, null));

            M(M_BIOTECH_INCUBATOR, "machine_biotech_incubator", "machine_biotech_incubator",
                "BIOTECH 活性生物培养舱", "BIOTECH Bio-Culture Incubator",
                "(-1100W) T2 生化培育核心：转化丧尸突变组织/心脏/神经与强敌样本，产出活体再生甲壳素、神经导电束与噬铁强酸酶。",
                2, 64, 80, 17.5f, 0.20f, 2.35f, 1.65f, -1100, IndustryMachineKind.Biotech, "world_machine_biotech_incubator.png", false, null,
                Mat(-1, 8, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(28, 12, null, "玻璃", new[] { "玻璃" }, new[] { "Glass" }),
                Mat(-1, 3, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(1052, 6, null, "植物化组织(1052)", new[] { "植物化组织" }, new[] { "Plant" }));

            M(M_BIOMASS_GEN, "machine_biomass_generator", "machine_biomass_generator",
                "便携生物质发电机", "Portable Biomass Generator",
                "(+600W) T1 前哨与早期能源：消化腐肉/突变组织/杂草/木材发电 (+600W)，紧贴机器或连【通用高压输电电缆】向工厂供电并产堆肥电荷。",
                1, 64, 64, 21.0f, 0.26f, 2.15f, 1.45f, 600, IndustryMachineKind.Generator, "world_machine_biomass_generator.png", false, null,
                Mat(8, 8, null, "铁块", new[] { "铁块" }, new[] { "Iron" }),
                Mat(1082, 1, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }),
                Mat(59, 4, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(-1, 3, G_CHEM_RUBBER, "硫化工业橡胶", null, null));

            M(M_TURBINE_GEN, "machine_gas_turbine", "machine_gas_turbine",
                "工业燃气/燃油涡轮发电机", "Industrial Gas/Fuel Turbine Generator",
                "(+4000W) T2 重工主力电站：燃烧燃油、发射药或生胶燃气输出 4,000W，经【通用高压输电电缆】为全套重工产线供电。",
                2, 64, 64, 18.0f, 0.24f, 2.50f, 1.70f, 4000, IndustryMachineKind.Generator, "world_machine_gas_turbine.png", false, null,
                Mat(-1, 8, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(-1, 6, G_INGOT_SPRING_STEEL, "特种弹簧钢锭", null, null),
                Mat(-1, 2, G_PART_GEARBOX, "精密合金齿轮组", null, null),
                Mat(-1, 4, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null),
                Mat(1082, 2, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }));

            // 8 Automation Machines
            M(M_AUTO_FARM, "machine_auto_farm", "machine_auto_farm",
                "自动农业管理站", "Automated Farm & Irrigation Station",
                "(-180W) 自动浇水、施用生物堆肥、成熟收割并自动重播周边 5×5（插扩域模块扩至 9×9）原版种植盆。",
                1, 64, 64, 20.0f, 0.24f, 2.20f, 1.55f, -180, IndustryMachineKind.AutoFarm, "world_machine_auto_farm.png", false, null,
                Mat(59, 6, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(1082, 1, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }),
                Mat(13, 4, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(-1, 2, G_CHEM_RUBBER, "硫化工业橡胶", null, null));

            M(M_WATER_PUMP, "machine_water_pump", "machine_water_pump",
                "电动深井抽水泵", "Deep-Well Electric Water Pump",
                "(-150W) 通电抽取深层地下水（靠水井/水域产量翻倍），须经【加压流体输水管】或紧贴直连洗矿、化工、农田、水培与房车补给坞。",
                1, 64, 64, 20.0f, 0.24f, 2.20f, 1.55f, -150, IndustryMachineKind.WaterPump, "world_machine_water_pump.png", false, null,
                Mat(8, 6, null, "铁块", new[] { "铁块" }, new[] { "Iron" }),
                Mat(1082, 1, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }),
                Mat(13, 4, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(61, 2, null, "机械元件", new[] { "机械元件" }, new[] { "Mechanical" }));

            M(M_HYDROPONIC_POD, "machine_hydroponic_pod", "machine_hydroponic_pod",
                "BIOTECH 全自动水培生态舱", "BIOTECH Automated Hydroponic Pod",
                "(-480W) 恒温全光谱水培生长舱：无视室内/地下/寒冬低温惩罚高速自动收获作物与橡胶/孢子树脂。",
                2, 64, 80, 17.5f, 0.20f, 2.35f, 1.65f, -480, IndustryMachineKind.Hydroponic, "world_machine_hydroponic_pod.png", false, null,
                Mat(-1, 8, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(28, 10, null, "玻璃", new[] { "玻璃" }, new[] { "Glass" }),
                Mat(-1, 3, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(1052, 4, null, "植物化组织(1052)", new[] { "植物化组织" }, new[] { "Plant" }));

            M(M_CORE_DRILL, "machine_core_drill", "machine_core_drill",
                "地质钻探取样仪", "Geological Core Sample Drill",
                "(-220W) 通电 15 秒钻出密封【地质岩芯样本管】，精确定位当前区块主副矿产分布与有限总储量。",
                1, 64, 80, 17.5f, 0.20f, 2.35f, 1.65f, -220, IndustryMachineKind.CoreDrill, "world_machine_core_drill.png", false, null,
                Mat(8, 8, null, "铁块", new[] { "铁块" }, new[] { "Iron" }),
                Mat(1082, 1, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }),
                Mat(13, 4, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(28, 2, null, "玻璃", new[] { "玻璃" }, new[] { "Glass" }));

            M(M_DEEP_EXCAVATOR, "machine_deep_excavator", "machine_deep_excavator",
                "重型深层采矿钻机", "Heavy Deep-Layer Mining Excavator",
                "(-3200W) T3 终局巨兽：全自动高速开采当前区块【有限地下矿床】（插满节能直降至 640W；核电+4速+4节能 7.68kW 狂飙 5.5x）。",
                3, 64, 80, 15.0f, 0.20f, 2.70f, 1.85f, -3200, IndustryMachineKind.DeepExcavator, "world_machine_deep_excavator.png", false, null,
                Mat(-1, 12, G_INGOT_TITANIUM, "军工钛合金锭", null, null),
                Mat(-1, 8, G_PART_GEARBOX, "精密合金齿轮组", null, null),
                Mat(-1, 8, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null),
                Mat(-1, 6, G_INGOT_WC, "碳化钨硬质合金锭", null, null),
                Mat(-1, 4, G_PART_PCB, "军规印刷电路板", null, null));

            M(M_LOGISTICS_HUB, "machine_logistics_hub", "machine_logistics_hub",
                "工业物流管道枢纽", "Industrial Logistics Pipe Hub",
                "(-100W) T1 干线高速缓冲中转站 & AE终端桥接端口：经传送带/物流管收发货并同步至周边箱子与同服 AETerminal 智能仓库。",
                1, 64, 64, 21.0f, 0.26f, 2.15f, 1.45f, -100, IndustryMachineKind.LogisticsHub, "world_machine_logistics_hub.png", false, null,
                Mat(59, 6, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(29, 2, null, "精密零件", new[] { "精密零件", "电路板" }, new[] { "Precision" }),
                Mat(13, 4, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(-1, 2, G_CHEM_RUBBER, "硫化工业橡胶", null, null));

            M(M_AMMO_PRESS, "machine_ammo_press", "machine_ammo_press",
                "全自动弹药压装流水线", "Automated Ammo Press Line",
                "(-1200W) 双轨全自动弹药压装机：支持「智能双轨(优先复装回收空弹壳)/仅弹壳复装/仅工业量产」，衔接炮台装弹器实现自动闭环。",
                2, 64, 64, 17.0f, 0.24f, 2.65f, 1.75f, -1200, IndustryMachineKind.AutoAmmoPress, "world_machine_ammo_press.png", false, null,
                Mat(-1, 8, G_INGOT_SPRING_STEEL, "特种弹簧钢锭", null, null),
                Mat(-1, 2, G_PART_LOADER_BELT, "自动供弹导轨组件", null, null),
                Mat(-1, 8, G_INGOT_BRASS, "军工黄铜锭", null, null),
                Mat(1082, 2, null, "工业电机", new[] { "工业电机", "电动机" }, new[] { "Motor" }));

            M(M_TURRET_LOADER, "machine_turret_loader", "machine_turret_loader",
                "自动炮台供弹装弹器", "Automated Turret Loader & Shell Collector",
                "(-450W) 覆盖 8m（插扩域模块 16m）内所有部署炮台：智能神经火控装弹、给能量炮台充电，并回收地面空弹壳！",
                2, 64, 64, 20.0f, 0.24f, 2.20f, 1.55f, -450, IndustryMachineKind.TurretLoader, "world_machine_turret_loader.png", false, null,
                Mat(-1, 4, G_INGOT_SPRING_STEEL, "特种弹簧钢锭", null, null),
                Mat(-1, 2, G_PART_LOADER_BELT, "自动供弹导轨组件", null, null),
                Mat(-1, 2, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(-1, 2, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null),
                Mat(-1, 2, G_BIO_NEURAL, "生物神经导电束", null, null));

            // 2 Hidden Zero-Spoiler Crossover Workbenches (889670..889671)
            M(M_ARSENAL_CNC, "machine_arsenal_cnc", "machine_arsenal_cnc",
                "军工精密枪械数控工坊", "Precision CNC Gunsmithing Workbench",
                "(-1400W) 【废土军械联动专属台】自动收纳归口全套定制枪/原版军规枪/4 把联动黑科技重武/29 精密战术配件与高阶弹鼓制造。",
                2, 64, 64, 17.0f, 0.24f, 2.65f, 1.75f, -1400, IndustryMachineKind.ArsenalCnc, "world_machine_arsenal_cnc.png", true, "ZedArsenal",
                Mat(-1, 8, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(-1, 6, G_INGOT_TITANIUM, "军工钛合金锭", null, null),
                Mat(-1, 4, G_PART_GEARBOX, "精密合金齿轮组", null, null),
                Mat(-1, 3, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(-1, 3, G_PART_SILICON_WAFER, "单晶硅光学晶圆", null, null));

            M(M_RV_DOCK, "machine_rv_dock", "machine_rv_dock",
                "房车重工外接补给坞", "RV Heavy Shore-Power & Supply Dock",
                "(-80W ~ +480W) 【房车与移动小家联动专属台】自动给驻停房车高速岸电充电、灌满净水箱、补齐枪械弹药与冰箱口粮；野外亦可从房车反向借电 480W。",
                2, 64, 64, 20.0f, 0.24f, 2.20f, 1.55f, -80, IndustryMachineKind.RvDock, "world_machine_rv_dock.png", true, "ZedRV",
                Mat(-1, 5, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(-1, 4, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null),
                Mat(-1, 4, G_CHEM_RUBBER, "硫化工业橡胶", null, null),
                Mat(-1, 1, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(13, 6, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }));

            M(M_MASTER_CONSOLE, "machine_master_console", "machine_master_console",
                "废土重工总控制台", "Industrial Master Control Console",
                "(-30W) 全网工业监控与调度终端：实时总览发电与负载、排查缺电/缺料、查看全部设备生产进度并支持一键远程开关与打开设备面板。",
                1, 64, 64, 19.0f, 0.24f, 2.30f, 1.55f, -30, IndustryMachineKind.MasterConsole, "world_machine_master_console.png", false, null,
                Mat(59, 6, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(29, 3, null, "精密零件", new[] { "精密零件", "电路板" }, new[] { "Precision" }),
                Mat(13, 6, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(-1, 2, G_CHEM_RUBBER, "硫化工业橡胶", null, null));

            M(M_BATTERY_T1, "machine_battery_t1", "machine_battery_t1",
                "工业铅酸蓄电柜", "Lead-Acid Battery Cabinet (T1)",
                "(储能 10 kWh | 充放 2.5 kW) T1 基础工业蓄能设施：用【通用高压输电电缆】并网自动吞吐盈余电力、停电自动无缝补给电网；内置[充电槽]与[放电槽]，搬家拆收 100% 无损保电。",
                1, 64, 64, 17.0f, 0.24f, 2.55f, 1.70f, 0, IndustryMachineKind.EnergyStorage, "world_machine_battery_t1.png", false, null,
                Mat(59, 8, null, "金属板材", new[] { "金属板材" }, new[] { "Metal Plate" }),
                Mat(-1, 6, G_INGOT_LEAD_PLATE, "高密防辐射铅板", null, null),
                Mat(13, 8, null, "铜丝", new[] { "铜丝" }, new[] { "Copper Wire" }),
                Mat(-1, 4, G_CHEM_RUBBER, "硫化工业橡胶", null, null));

            M(M_BATTERY_T2, "machine_battery_t2", "machine_battery_t2",
                "高压电容储能站", "HV Capacitor Bank Station (T2)",
                "(储能 60 kWh | 充放 12 kW) T2 高压大容量稳压储能中枢：高速吸收燃气涡轮或反应堆富余电能，应对重载冶炼/开采瞬时峰值功耗并可启用满电智能省燃料待机。",
                2, 64, 64, 17.0f, 0.24f, 2.65f, 1.75f, 0, IndustryMachineKind.EnergyStorage, "world_machine_battery_t2.png", false, null,
                Mat(-1, 10, G_INGOT_DURALUMIN, "航空硬铝锭", null, null),
                Mat(-1, 6, G_INGOT_SPRING_STEEL, "特种弹簧钢锭", null, null),
                Mat(-1, 4, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(-1, 6, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null));

            M(M_BATTERY_T3, "machine_battery_t3", "machine_battery_t3",
                "超导电磁储能矩阵", "Superconducting SMES Matrix (T3)",
                "(储能 300 kWh | 充放 60 kW) T3 终局电磁超导储能矩阵：海纳百川吸收同位素核反应堆全功率输出并长效离网保供全基地，正面 4 格液位/能量柱实时可视化余电状态。",
                3, 64, 80, 15.0f, 0.20f, 2.70f, 1.85f, 0, IndustryMachineKind.EnergyStorage, "world_machine_battery_t3.png", false, null,
                Mat(-1, 12, G_INGOT_TITANIUM, "军工钛合金锭", null, null),
                Mat(-1, 6, G_INGOT_WC, "碳化钨硬质合金", null, null),
                Mat(-1, 6, G_PART_PCB, "军规印刷电路板", null, null),
                Mat(-1, 10, G_PART_HV_CABLE, "高导绝缘电缆卷", null, null),
                Mat(-1, 4, G_PART_ARMOR_PLATE, "钛钨复合装甲板", null, null));
        }

        internal static void EnsureSpritesLoaded(string modDir)
        {
            if (_spritesLoaded) return;
            _spritesLoaded = true;
            EnsureInitialized();

            string dir = string.IsNullOrEmpty(modDir) ? "" : Path.Combine(modDir, "assets", "sprites");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                ZedIndustryPlugin.LogWarn("Sprites directory missing: " + dir);
                return;
            }

            // 5 Vanilla Ore Remasters (case-insensitive asset stems, BOTH base names e.g. Ore_Iron/Ore_Cooper AND _0!)
            var remasterMap = new (string assetKey, string file)[]
            {
                ("Ore_Iron", "vanilla_remaster_ore_iron.png"),
                ("Ore_Iron_0", "vanilla_remaster_ore_iron.png"),
                ("Ore_Cooper", "vanilla_remaster_ore_copper.png"),
                ("Ore_Cooper_0", "vanilla_remaster_ore_copper.png"),
                ("Ore_Copper", "vanilla_remaster_ore_copper.png"),
                ("Ore_Copper_0", "vanilla_remaster_ore_copper.png"),
                ("Ore_Niter", "vanilla_remaster_ore_niter.png"),
                ("Ore_Niter_0", "vanilla_remaster_ore_niter.png"),
                ("Ore_Sulfur", "vanilla_remaster_ore_sulfur.png"),
                ("Ore_Sulfur_0", "vanilla_remaster_ore_sulfur.png"),
                ("Ore_Salt", "vanilla_remaster_ore_salt.png"),
                ("Ore_Salt_0", "vanilla_remaster_ore_salt.png"),
            };
            var loadedByFile = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < remasterMap.Length; i++)
            {
                if (!loadedByFile.TryGetValue(remasterMap[i].file, out var sp))
                {
                    sp = LoadSpriteFromDisk(Path.Combine(dir, remasterMap[i].file), 24f, new Vector2(0.5f, 0.35f));
                    loadedByFile[remasterMap[i].file] = sp;
                }
                if (sp != null) VanillaOreRemasters[remasterMap[i].assetKey] = sp;
            }

            for (int i = 0; i < AllOres.Count; i++)
                AllOres[i].Sprite = LoadSpriteFromDisk(Path.Combine(dir, AllOres[i].SpriteFile), 24f, new Vector2(0.5f, 0.35f));

            for (int i = 0; i < AllTrees.Count; i++)
            {
                AllTrees[i].Sprite = LoadSpriteFromDisk(Path.Combine(dir, AllTrees[i].SpriteFile), 20f, new Vector2(0.5f, 0.12f));
                if (!string.IsNullOrEmpty(AllTrees[i].TappedSpriteFile))
                    AllTrees[i].TappedSprite = LoadSpriteFromDisk(Path.Combine(dir, AllTrees[i].TappedSpriteFile), 20f, new Vector2(0.5f, 0.12f));
            }

            for (int i = 0; i < AllMachines.Count; i++)
                AllMachines[i].Sprite = LoadSpriteFromDisk(
                    Path.Combine(dir, AllMachines[i].SpriteFile),
                    AllMachines[i].WorldPpu,
                    new Vector2(0.5f, AllMachines[i].PivotY));

            for (int i = 0; i < AllItems.Count; i++)
            {
                var itemDef = AllItems[i];
                var loaded = LoadItemSpriteAdaptive(Path.Combine(dir, itemDef.SpriteFile), itemDef);
                itemDef.Sprite = loaded;
            }
        }

        private static float SelectItemWorldPpu(IndustryItemDef def, int texW, int texH)
        {
            if (def == null) return 64f;
            if (def.Guid == G_TOOL_CHAINSAW) return 36f;

            int maxDim = Math.Max(texW, texH);
            if (def.ItemType == ItemType.MeleeWeapon || def.ItemType == ItemType.RangedWeapon)
                return Mathf.Max(64f, maxDim);

            if (def.Guid == G_PART_ARMOR_PLATE || def.Guid == G_NUC_RTG_CELL || def.Guid == G_BIO_NEMESIS_HORN)
                return Mathf.Max(64f, maxDim * 1.65f);

            if (maxDim >= 88)
                return Mathf.Max(128f, maxDim * 1.65f);
            if (maxDim >= 48)
                return maxDim * 2.0f;
            return 64f;
        }

        private static Sprite LoadItemSpriteAdaptive(string fullPath, IndustryItemDef def)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath) || def == null) return null;
            try
            {
                byte[] raw = File.ReadAllBytes(fullPath);
                var buf = new Il2CppStructArray<byte>(raw.Length);
                for (int i = 0; i < raw.Length; i++) buf[i] = raw[i];
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, buf, false)) return null;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;

                float ppu = SelectItemWorldPpu(def, tex.width, tex.height);
                def.WorldPpu = ppu;

                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAssets.Add(tex);
                _pinnedAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        internal static Sprite LoadSpriteFromDisk(string fullPath, float ppu, Vector2 pivot)
        {
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath)) return null;
            try
            {
                byte[] raw = File.ReadAllBytes(fullPath);
                var buf = new Il2CppStructArray<byte>(raw.Length);
                for (int i = 0; i < raw.Length; i++) buf[i] = raw[i];
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                if (!ImageConversion.LoadImage(tex, buf, false)) return null;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), pivot, ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAssets.Add(tex);
                _pinnedAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        private static readonly HashSet<IntPtr> _migratedInvPtrs = new HashSet<IntPtr>();

        internal static void ResetSessionFlags()
        {
            _itemsInjected = false;
            _worldAttrsInjected = false;
            _hiddenArsenalUnlocked = false;
            _hiddenRvUnlocked = false;
            _createdRecipes.Clear();
            _migratedInvPtrs.Clear();
        }

        private static bool TryLookupVanillaOreKey(string raw, out Sprite sp)
        {
            sp = null;
            if (string.IsNullOrEmpty(raw)) return false;
            if (VanillaOreRemasters.TryGetValue(raw, out sp) && sp != null) return true;
            int us = raw.LastIndexOf('_');
            if (us > 0 && us + 1 < raw.Length)
            {
                bool digits = true;
                for (int i = us + 1; i < raw.Length; i++)
                {
                    if (raw[i] < '0' || raw[i] > '9') { digits = false; break; }
                }
                if (digits && VanillaOreRemasters.TryGetValue(raw.Substring(0, us), out sp) && sp != null)
                    return true;
            }
            return false;
        }

        internal static bool TryResolveVanillaOreRemaster(
            TerrainObjectAttr attr, Sprite currentSprite, TerrainObject_Ore oreComp, out Sprite remaster)
        {
            remaster = null;
            EnsureSpritesLoaded(ZedIndustryPlugin.ModDirectory);
            if (VanillaOreRemasters.Count == 0) return false;
            if (attr != null && IsIndustryWorldAttrId(attr.id)) return false;

            if (attr != null && TryLookupVanillaOreKey(attr.spriteName, out remaster)) return true;
            if (currentSprite != null && TryLookupVanillaOreKey(currentSprite.name, out remaster)) return true;

            if (oreComp != null && oreComp.oreItemIdAry != null && oreComp.oreItemIdAry.Length > 0)
            {
                var im = ItemManager.instance;
                for (int i = 0; i < oreComp.oreItemIdAry.Length; i++)
                {
                    int oid = oreComp.oreItemIdAry[i];
                    if (oid < 0) continue; // Wood ID == 0 safe
                    if (oid == 3 && TryLookupVanillaOreKey("Ore_Iron", out remaster)) return true;
                    if (oid == 4 && TryLookupVanillaOreKey("Ore_Cooper", out remaster)) return true;
                    if (oid == 38 && TryLookupVanillaOreKey("Ore_Sulfur", out remaster)) return true;
                    if (oid == 39 && TryLookupVanillaOreKey("Ore_Niter", out remaster)) return true;
                    if (oid == 40 && TryLookupVanillaOreKey("Ore_Salt", out remaster)) return true;

                    var itemAttr = im != null ? im.FindItemAttrById(oid) : null;
                    if (itemAttr != null)
                    {
                        string nm = (itemAttr.ItemName ?? "") + "|" + (itemAttr.ItemName_EN ?? "") + "|" + (itemAttr.itemName ?? "");
                        if ((nm.IndexOf("铁矿", StringComparison.Ordinal) >= 0 || nm.IndexOf("Iron Ore", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Iron", out remaster)) return true;
                        if ((nm.IndexOf("铜矿", StringComparison.Ordinal) >= 0 || nm.IndexOf("Copper Ore", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Cooper", out remaster)) return true;
                        if ((nm.IndexOf("硝", StringComparison.Ordinal) >= 0 || nm.IndexOf("Niter", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Niter", out remaster)) return true;
                        if ((nm.IndexOf("硫", StringComparison.Ordinal) >= 0 || nm.IndexOf("Sulfur", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Sulfur", out remaster)) return true;
                        if ((nm.IndexOf("盐", StringComparison.Ordinal) >= 0 || nm.IndexOf("Salt", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Salt", out remaster)) return true;
                    }
                }
            }

            if (attr != null && (oreComp != null || (!string.IsNullOrEmpty(attr.spriteName) && attr.spriteName.StartsWith("Ore_", StringComparison.OrdinalIgnoreCase))))
            {
                string aname = (attr.chineseName ?? "") + "|" + (attr.englishName ?? "");
                if ((aname.IndexOf("铁", StringComparison.Ordinal) >= 0 || aname.IndexOf("Iron", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Iron", out remaster)) return true;
                if ((aname.IndexOf("铜", StringComparison.Ordinal) >= 0 || aname.IndexOf("Copper", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Cooper", out remaster)) return true;
                if ((aname.IndexOf("硝", StringComparison.Ordinal) >= 0 || aname.IndexOf("Niter", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Niter", out remaster)) return true;
                if ((aname.IndexOf("硫", StringComparison.Ordinal) >= 0 || aname.IndexOf("Sulfur", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Sulfur", out remaster)) return true;
                if ((aname.IndexOf("盐", StringComparison.Ordinal) >= 0 || aname.IndexOf("Salt", StringComparison.OrdinalIgnoreCase) >= 0) && TryLookupVanillaOreKey("Ore_Salt", out remaster)) return true;
            }
            return false;
        }

        internal static bool TryResolveWorldSprite(
            TerrainObject obj, TerrainObjectAttr attr, TerrainObjectData data, out Sprite chosen)
        {
            chosen = null;
            EnsureInitialized();
            EnsureSpritesLoaded(ZedIndustryPlugin.ModDirectory);

            if (attr == null && data != null)
            {
                try { attr = GameController.instance?.GetTerrainObjectAttrById(data.objectAttrId); } catch { }
            }
            int attrId = attr != null ? attr.id : (data != null ? data.objectAttrId : -1);

            if (attrId >= 0)
            {
                if (OresById.TryGetValue(attrId, out var od) && od.Sprite != null)
                {
                    chosen = od.Sprite;
                    return true;
                }
                if (TreesById.TryGetValue(attrId, out var td))
                {
                    bool tapped = data != null && string.Equals(data.GetProperty(0), "ZIND_TAPPED=1", StringComparison.Ordinal);
                    chosen = (tapped && td.TappedSprite != null) ? td.TappedSprite : td.Sprite;
                    return chosen != null;
                }
                if (MachinesById.TryGetValue(attrId, out var md) && md.Sprite != null)
                {
                    chosen = md.Sprite;
                    return true;
                }
            }

            Sprite curSp = obj != null && obj.spriteRenderer != null ? obj.spriteRenderer.sprite : null;
            TerrainObject_Ore oreComp = null;
            if (obj != null)
            {
                try { oreComp = obj.TryCast<TerrainObject_Ore>() ?? obj.GetComponent<TerrainObject_Ore>(); } catch { }
            }
            return TryResolveVanillaOreRemaster(attr, curSp, oreComp, out chosen);
        }

        internal static void ApplyWorldSpriteOverride(TerrainObject obj, bool allowInactive = false)
        {
            try
            {
                if (obj == null || obj.objectData == null || obj.isDestroyed || obj.destroyedFlag) return;
                if (!allowInactive && !obj.isInUse) return;
                if (!TryResolveWorldSprite(obj, null, obj.objectData, out var chosen) || chosen == null) return;
                var sr = obj.spriteRenderer;
                if (sr != null && (sr.sprite == null || sr.sprite.Pointer != chosen.Pointer))
                {
                    sr.sprite = chosen;
                    if (obj.reflectedSpriteRenderer != null)
                    {
                        try { obj.SyncReflectedSprite(); } catch { }
                    }
                }
            }
            catch { }
        }

        internal static int ResolveVanillaItem(ItemManager im, int preferredId, string[] cnKeys, string[] enKeys, int fallbackId = 8)
        {
            if (im == null || im.itemAttrDic == null) return preferredId >= 0 ? preferredId : fallbackId;
            if (preferredId >= 0 && im.FindItemAttrById(preferredId) != null) return preferredId;

            if ((cnKeys != null && cnKeys.Length > 0) || (enKeys != null && enKeys.Length > 0))
            {
                var ids = new List<int>(im.itemAttrDic.Count);
                foreach (var kv in im.itemAttrDic) ids.Add(kv.Key);
                ids.Sort();

                if (cnKeys != null)
                {
                    for (int k = 0; k < cnKeys.Length; k++)
                    {
                        string kw = cnKeys[k];
                        if (string.IsNullOrEmpty(kw)) continue;
                        for (int i = 0; i < ids.Count; i++)
                        {
                            int id = ids[i];
                            if (id < 0 || id >= 100000) continue; // Wood log is id == 0!
                            var a = im.FindItemAttrById(id);
                            if (a == null) continue;
                            string nm = a.ItemName ?? a.itemName ?? "";
                            if (!string.IsNullOrEmpty(nm) && nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                                return id;
                        }
                    }
                }
                if (enKeys != null)
                {
                    for (int k = 0; k < enKeys.Length; k++)
                    {
                        string kw = enKeys[k];
                        if (string.IsNullOrEmpty(kw)) continue;
                        for (int i = 0; i < ids.Count; i++)
                        {
                            int id = ids[i];
                            if (id < 0 || id >= 100000) continue;
                            var a = im.FindItemAttrById(id);
                            if (a == null) continue;
                            string nm = a.ItemName_EN ?? a.itemName ?? "";
                            if (!string.IsNullOrEmpty(nm) && nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                                return id;
                        }
                    }
                }
            }
            if (fallbackId >= 0 && im.FindItemAttrById(fallbackId) != null) return fallbackId;
            return preferredId >= 0 ? preferredId : 8;
        }

        internal static void EnsureItemsInjected(ItemManager explicitIm = null)
        {
            EnsureInitialized();
            EnsureSpritesLoaded(ZedIndustryPlugin.ModDirectory);

            var im = explicitIm ?? ItemManager.instance;
            if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

            if (_itemsInjected)
            {
                bool allOk = true;
                for (int i = 0; i < AllItems.Count; i++)
                {
                    if (!im.itemAttrDic.ContainsKey(AllItems[i].ItemId))
                    {
                        allOk = false;
                        break;
                    }
                }
                if (allOk) return;
            }

            ItemAttr matBase = im.FindItemAttrById(59) ?? im.FindItemAttrById(8);
            ItemAttr_MeleeWeapon axeBase = im.FindItemAttrById(312)?.TryCast<ItemAttr_MeleeWeapon>()
                                        ?? im.FindItemAttrById(306)?.TryCast<ItemAttr_MeleeWeapon>();
            ItemAttr_MeleeWeapon pickBase = im.FindItemAttrById(308)?.TryCast<ItemAttr_MeleeWeapon>()
                                         ?? im.FindItemAttrById(304)?.TryCast<ItemAttr_MeleeWeapon>();
            ItemAttr_RangedWeapon rangedBase = im.FindItemAttrById(403)?.TryCast<ItemAttr_RangedWeapon>()
                                            ?? im.FindItemAttrById(401)?.TryCast<ItemAttr_RangedWeapon>()
                                            ?? im.FindItemAttrById(430)?.TryCast<ItemAttr_RangedWeapon>();
            if (rangedBase == null)
            {
                foreach (var kv in im.itemAttrDic)
                {
                    var cand = kv.Value?.TryCast<ItemAttr_RangedWeapon>();
                    if (cand != null && cand.weaponType == RangedWeaponType.Rifle && !cand.isMechWeapon && !cand.isAirPowerd && !cand.singleHand)
                    {
                        rangedBase = cand;
                        break;
                    }
                }
            }
            if (matBase == null)
            {
                foreach (var kv in im.itemAttrDic)
                {
                    if (kv.Value != null && kv.Value.itemType == ItemType.Material)
                    {
                        matBase = kv.Value;
                        break;
                    }
                }
            }
            if (matBase == null) return;

            for (int i = 0; i < AllItems.Count; i++)
            {
                var def = AllItems[i];
                ItemAttr cloned = null;
                if (def.ItemType == ItemType.MeleeWeapon)
                {
                    var mBase = def.ToolType == ToolType.Chop ? (axeBase ?? pickBase) : (pickBase ?? axeBase);
                    if (mBase != null)
                    {
                        var mw = UnityEngine.Object.Instantiate<ItemAttr_MeleeWeapon>(mBase);
                        mw.damage = def.MeleeDamage;
                        mw.fireInterval = def.MeleeInterval;
                        mw.hp = 850f;
                        mw.durabilityCostPerHit = 0.25f;
                        cloned = mw;
                    }
                }
                else if (def.ItemType == ItemType.RangedWeapon && rangedBase != null)
                {
                    var rw = UnityEngine.Object.Instantiate<ItemAttr_RangedWeapon>(rangedBase);
                    rw.itemType = ItemType.RangedWeapon;
                    rw.weaponType = RangedWeaponType.Rifle;
                    rw.weaponSlotSize = WeaponSlotSize.LargeWeapon; // Primary weapon slots (Slots 1 & 2)!
                    rw.gunActionType = ItemAttr_RangedWeapon.ActionType.FullAuto;
                    rw.feedingType = ItemAttr_RangedWeapon.FeedingType.BuiltIn;
                    rw.exinjectShellMode = ExinjectShellMode.WhileFiring;
                    // CRITICAL (Pitfall 3.1): itemId == 0 is Wood Log; -1 cleanly marks "no ammo / mag / liquid"
                    rw.ammoId = -1;
                    rw.shellId = -1;
                    rw.defaultMagazineId = -1;
                    rw.magazineSize = 0;
                    rw.ammoPlusOne = false;
                    rw.liquidAmmoItemID = -1;
                    rw.extraLiquidAmmoItemIDAry = new Il2CppStructArray<int>(0);
                    rw.liquidCapacity = 0f;
                    rw.isAirPowerd = false;
                    rw.isMechWeapon = false;
                    rw.singleHand = false;
                    rw.isFlareGun = false;
                    rw.batteryEnergyPerSec = 0f;
                    rw.damage = def.MeleeDamage;
                    rw.fireInterval = 0.11f;
                    rw.fireRange = 2.0f;
                    rw.noiseRange = 22f;
                    rw.bulletForce = 30f;
                    rw.bulletSpeed = 20f;
                    rw.fireAngle = 2f;
                    rw.bulletNumber = 0;
                    rw.smokeParticleNumber = 0;
                    rw.recoilIntensity = 0f;
                    rw.reloadTime = 0.1f;
                    rw.temperaturePerShot = 0f;
                    rw.moveSpeedFloat = 0.88f;
                    rw.hp = 850f;
                    rw.movingPartRange = 0f;
                    rw.partModifiable = new Il2CppStructArray<bool>(4);
                    rw.fireClip = "";
                    rw.fillingClip = "";
                    rw.reloadClip = "";
                    rw.reloadFinishedClip = "";
                    rw.boltActionClip = "";
                    // Pixel-calibrated handPoseVersion=3 rig for 64x32 PPU=36 (~1.67 x 0.61 wu heavy chainsaw!)
                    rw.handPoseVersion = 3;
                    rw.hasMainGripBaseline = true;
                    rw.spriteOffset = new Vector2(0.6111f, 0.1667f);
                    rw.mainGripBaselineY = 0.1267f;
                    rw.gunPointOffset = new Vector2(1.4167f, 0.0556f);
                    rw.magazineOffset = Vector2.zero;
                    rw.barrelOffset = Vector2.zero;
                    rw.aimerOffset = Vector2.zero;
                    rw.gunstockOffset = Vector2.zero;
                    rw.weaponHandHeightOffset = -0.04f;
                    rw.weaponHandOffsetRange = 0.44f;
                    rw.leftHandOffsetRange = 0.4722f;
                    rw.leftHandHeightOffset = 0.22f;
                    cloned = rw;
                }
                if (cloned == null)
                {
                    cloned = UnityEngine.Object.Instantiate<ItemAttr>(matBase);
                }

                cloned.hideFlags = HideFlags.HideAndDontSave;
                cloned.modGuid = MOD_GUID;
                cloned.itemId = def.ItemId;
                cloned.isMissingMod = false;
                cloned.hiddenItem = false;
                cloned.generateItemInRoom = false;
                cloned.generateItemInField = false;
                cloned.generateItemInCoastFloat = 0f;
                cloned.unlockByDefault = true;
                if (cloned.TryCast<ItemAttr_MeleeWeapon>() == null && cloned.TryCast<ItemAttr_RangedWeapon>() == null)
                    cloned.itemType = ItemType.Material;
                cloned.toolType = def.ToolType;
                cloned.itemSize = new Vector2Int(Math.Max(1, def.GridW), Math.Max(1, def.GridH));
                cloned.stackNumber = Math.Max(1, def.StackMax);
                cloned.maxGenerationNumber = 1;
                cloned.weight = Mathf.Clamp(def.WeightKg, 0.05f, 49.5f); // Pitfall 2.3 strictly <= 50kg
                cloned.itemPrice = def.Price;
                cloned.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                cloned.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                cloned.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                cloned.meltItems = null;
                cloned.meltYieldFloat = 0f;
                cloned.recipeDataAry = new Il2CppReferenceArray<RecipeData>(0);
                cloned.itemName = def.NameZh;
                cloned.itemName_Runtime = def.NameZh;
                cloned.modLocaleName = def.NameZh;
                cloned.itemDescription = def.DescZh;
                cloned.itemDescription_WithLanguage = def.DescZh;
                cloned.modLocaleDescription = def.DescZh;
                cloned.runtimeItemDescription = null;
                cloned.cachedDescLang = null;
                try { cloned.InitItemAttr(); } catch { }

                im.itemAttrDic[def.ItemId] = cloned;
                AddToTypeBucket(im, cloned);

                var rwAttr = cloned.TryCast<ItemAttr_RangedWeapon>();
                if (rwAttr != null && im.rangedWeaponList != null)
                {
                    bool foundRw = false;
                    for (int ri = 0; ri < im.rangedWeaponList.Count; ri++)
                    {
                        if (im.rangedWeaponList[ri] != null && im.rangedWeaponList[ri].itemId == rwAttr.itemId)
                        {
                            im.rangedWeaponList[ri] = rwAttr;
                            foundRw = true;
                            break;
                        }
                    }
                    if (!foundRw) im.rangedWeaponList.Add(rwAttr);
                }

                if (def.Sprite != null)
                {
                    try
                    {
                        ModSpriteRegistry.Register(def.ItemId, "Main", def.Sprite);
                        if (def.ItemType == ItemType.RangedWeapon)
                            ModSpriteRegistry.Register(def.ItemId, "MainBody", def.Sprite);
                        ModSpriteRegistry.RegisterPPU(def.ItemId, Mathf.RoundToInt(Mathf.Max(32f, def.WorldPpu)));
                    }
                    catch { }
                }
                def.RegisteredAttr = cloned;
            }

            ConfigureVanillaFurnaceMelting(im);
            InstallStarterVanillaRecipes(im);
            SyncLocalPlayerCraftUnlocks();

            try { ItemManager.ClearItemDataSpriteCache(); } catch { }
            _itemsInjected = true;
            ZedIndustryPlugin.LogInfo($"Registered all {AllItems.Count} ZedIndustry items & tools cleanly.");
        }

        private static void AddToTypeBucket(ItemManager im, ItemAttr attr)
        {
            if (im.itemTypeAttrDic == null || attr == null) return;
            if (!im.itemTypeAttrDic.ContainsKey(attr.itemType))
                im.itemTypeAttrDic[attr.itemType] = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
            var list = im.itemTypeAttrDic[attr.itemType];
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null && list[i].itemId == attr.itemId)
                {
                    list[i] = attr;
                    return;
                }
            }
            list.Add(attr);
        }

        private static void ConfigureVanillaFurnaceMelting(ItemManager im)
        {
            void SetMelt(string guid, float yield, params int[] outputs)
            {
                if (!ItemsByGuid.TryGetValue(guid, out var d) || d.RegisteredAttr == null) return;
                var valid = new List<int>(outputs.Length);
                for (int i = 0; i < outputs.Length; i++)
                {
                    if (outputs[i] >= 0) valid.Add(outputs[i]); // wood ID == 0 allowed
                }
                if (valid.Count == 0) return;
                var arr = new Il2CppStructArray<int>(valid.Count);
                for (int i = 0; i < valid.Count; i++) arr[i] = valid[i];
                d.RegisteredAttr.meltItems = arr;
                d.RegisteredAttr.meltYieldFloat = yield;
            }

            int idAluIngot = IdOf(G_INGOT_DURALUMIN);
            int idLeadPlate = IdOf(G_INGOT_LEAD_PLATE);
            int idBrass = IdOf(G_INGOT_BRASS);
            int idWafer = IdOf(G_PART_SILICON_WAFER);
            int idIron = ResolveVanillaItem(im, 8, new[] { "铁块" }, new[] { "Iron" }, 8);
            int idCopper = ResolveVanillaItem(im, 9, new[] { "铜块" }, new[] { "Copper" }, 9);
            int idGlass = ResolveVanillaItem(im, 28, new[] { "玻璃" }, new[] { "Glass" }, 28);

            // Deadlock #2 Fix: allow Electric/Stone Furnace starter 1:1 smelting into key Tier 1/2 ingots!
            SetMelt(G_ORE_BAUXITE, 1.0f, idAluIngot);
            SetMelt(G_ORE_LEAD_ZINC, 0.75f, idLeadPlate, idBrass);
            SetMelt(G_ORE_QUARTZ, 1.5f, idGlass);
            SetMelt(G_DUST_IRON, 1.0f, idIron);
            SetMelt(G_DUST_COPPER, 1.0f, idCopper);
            SetMelt(G_DUST_ALUMINUM, 1.0f, idAluIngot);
            SetMelt(G_DUST_LEAD, 1.0f, idLeadPlate);
            SetMelt(G_DUST_ZINC, 1.0f, idBrass);
            SetMelt(G_DUST_SILICON, 0.5f, idWafer);
        }

        private static void InstallStarterVanillaRecipes(ItemManager im)
        {
            int idIron = ResolveVanillaItem(im, 8, new[] { "铁块" }, new[] { "Iron" }, 8);
            int idCopper = ResolveVanillaItem(im, 9, new[] { "铜块" }, new[] { "Copper" }, 9);
            int idWire = ResolveVanillaItem(im, 13, new[] { "铜丝" }, new[] { "Copper Wire" }, 13);
            int idGlass = ResolveVanillaItem(im, 28, new[] { "玻璃" }, new[] { "Glass" }, 28);
            int idPrec = ResolveVanillaItem(im, 29, new[] { "精密零件" }, new[] { "Precision" }, 29);
            int idPlate = ResolveVanillaItem(im, 59, new[] { "金属板材" }, new[] { "Metal Plate" }, 59);
            int idAlloyPlate = ResolveVanillaItem(im, 66, new[] { "合金板材" }, new[] { "Alloy Plate" }, 66);
            int idSulfur = ResolveVanillaItem(im, 38, new[] { "硫石", "硫磺" }, new[] { "Sulfur" }, 38);
            int idNiter = ResolveVanillaItem(im, 39, new[] { "硝石" }, new[] { "Niter" }, 38);
            int idNail = ResolveVanillaItem(im, 12, new[] { "铁钉", "钉" }, new[] { "Nail" }, 8);
            int idCloth = ResolveVanillaItem(im, 10, new[] { "破布", "布料" }, new[] { "Cloth" }, 10);
            int idCharcoal = ResolveVanillaItem(im, 6, new[] { "木炭", "炭" }, new[] { "Charcoal", "Coal" }, 0);
            int idMotor = ResolveVanillaItem(im, 1082, new[] { "工业电机", "电动机" }, new[] { "Motor" }, 1082);
            int idPowerMod = ResolveVanillaItem(im, 86, new[] { "供电模块", "蓄电池" }, new[] { "Power Supply", "Battery" }, 86);
            int idElec = ResolveVanillaItem(im, 31, new[] { "电子元件" }, new[] { "Electronic" }, 29);

            void Add(string outGuid, CraftPlatform plat, int outCnt, float mins, float iq, float craftSkill, params (int id, float cnt)[] ings)
            {
                if (!ItemsByGuid.TryGetValue(outGuid, out var def) || def.RegisteredAttr == null) return;
                if (HasRecipeOnPlatform(def.RegisteredAttr, plat)) return;
                var r = BuildCraftRecipe(def.ItemId, plat, outCnt, mins, iq, craftSkill, ings);
                AppendCraftRecipe(im, def.RegisteredAttr, r);
            }

            // Deadlock #1: vanilla ChemicalBench starter rubber vulcanization
            Add(G_CHEM_RUBBER, CraftPlatform.ChemicalBench, 1, 22f, 2f, 2f,
                (IdOf(G_RAW_LATEX), 2f), (idSulfur, 1f));

            // Deadlock #2: starter spring steel & brass on simpleLathe / workbench
            Add(G_INGOT_SPRING_STEEL, CraftPlatform.simpleLathe, 1, 24f, 3f, 4f,
                (idIron, 2f), (idCharcoal, 1f));
            Add(G_INGOT_DURALUMIN, CraftPlatform.workbench, 1, 24f, 2f, 3f,
                (IdOf(G_ORE_BAUXITE), 2f), (idCopper, 1f));
            Add(G_INGOT_BRASS, CraftPlatform.workbench, 1, 22f, 2f, 3f,
                (idCopper, 2f), (IdOf(G_ORE_LEAD_ZINC), 1f));

            // Tools & automation starters
            Add(G_TOOL_SAP_TAPPER, CraftPlatform.workbench, 1, 14f, 1f, 2f,
                (idPlate, 1f), (idNail, 2f), (idCloth, 1f));
            Add(G_TOOL_CONFIG_WRENCH, CraftPlatform.workbench, 1, 16f, 1f, 2f,
                (idIron, 3f), (idWire, 2f), (idPlate, 2f));
            Add(G_TOOL_ORE_PROSPECTOR, CraftPlatform.workbench, 1, 25f, 3f, 4f,
                (IdOf(G_INGOT_DURALUMIN), 2f), (idPrec, 1f), (idWire, 3f), (idElec, 2f));
            Add(G_TOOL_CHAINSAW, CraftPlatform.simpleLathe, 1, 35f, 4f, 5f,
                (IdOf(G_INGOT_SPRING_STEEL), 3f), (idMotor, 1f), (idPlate, 3f));
            Add(G_TOOL_JACKHAMMER, CraftPlatform.simpleLathe, 1, 38f, 4f, 5f,
                (IdOf(G_INGOT_SPRING_STEEL), 4f), (idPlate, 4f), (idAlloyPlate, 2f));
            Add(G_TOOL_MINING_CHARGE, CraftPlatform.ChemicalBench, 2, 20f, 4f, 4f,
                (idNiter, 2f), (idSulfur, 1f), (idWire, 2f));
            Add(G_TOOL_MINING_LASER, CraftPlatform.advancedLathe, 1, 55f, 6f, 7f,
                (IdOf(G_INGOT_TITANIUM), 3f), (IdOf(G_PART_SILICON_WAFER), 2f), (IdOf(G_NUC_RTG_CELL), 1f), (IdOf(G_PART_PCB), 1f));
            Add(G_TOOL_ACID_SPRAYER, CraftPlatform.ChemicalBench, 1, 45f, 5f, 6f,
                (IdOf(G_BIO_ACID_ENZYME), 2f), (IdOf(G_CHEM_RUBBER), 3f), (IdOf(G_INGOT_DURALUMIN), 3f));

            Add(G_PART_UPG_SPEED, CraftPlatform.workbench, 1, 22f, 4f, 5f,
                (IdOf(G_PART_PCB), 2f), (IdOf(G_PART_SILICON_WAFER), 2f), (idWire, 4f));
            Add(G_PART_UPG_ENERGY, CraftPlatform.workbench, 1, 22f, 4f, 5f,
                (IdOf(G_PART_PCB), 2f), (IdOf(G_CHEM_RUBBER), 3f), (idElec, 4f));
            Add(G_PART_UPG_MUFFLER, CraftPlatform.workbench, 1, 22f, 4f, 5f,
                (IdOf(G_CHEM_ARAMID), 3f), (IdOf(G_CHEM_RUBBER), 3f), (idWire, 4f));
            Add(G_PART_LOADER_BELT, CraftPlatform.advancedLathe, 1, 24f, 4f, 5f,
                (IdOf(G_INGOT_SPRING_STEEL), 2f), (IdOf(G_INGOT_BRASS), 2f), (idPrec, 2f));
            Add(G_NUC_RTG_CELL, CraftPlatform.advancedLathe, 1, 50f, 6f, 7f,
                (IdOf(G_NUC_FUEL_PELLET), 2f), (IdOf(G_INGOT_LEAD_PLATE), 2f), (IdOf(G_PART_HV_CABLE), 2f));

            // 4 Hand-laid Conduit & Conveyor Belt batches (8x per craft!)
            Add(G_PART_CONVEYOR_BELT, CraftPlatform.workbench, 8, 12f, 1f, 2f,
                (idPlate, 2f), (IdOf(G_CHEM_RUBBER), 1f));
            Add(G_PART_LOGISTICS_PIPE, CraftPlatform.workbench, 8, 12f, 1f, 2f,
                (idPlate, 2f), (idWire, 2f), (idGlass, 1f));
            Add(G_PART_FLUID_PIPE, CraftPlatform.workbench, 8, 10f, 1f, 1f,
                (idIron, 2f), (idGlass, 2f), (idWire, 1f));
            Add(G_PART_POWER_CABLE, CraftPlatform.workbench, 8, 10f, 1f, 1f,
                (idWire, 4f), (idIron, 1f), (idCloth, 1f));

            Add(G_PART_ENERGY_CELL_T1, CraftPlatform.workbench, 1, 16f, 2f, 2f,
                (IdOf(G_INGOT_LEAD_PLATE), 2f), (idWire, 4f), (idPlate, 2f), (IdOf(G_CHEM_RUBBER), 1f));

            Add(G_PART_ENERGY_CELL_T3, CraftPlatform.workbench, 1, 28f, 4f, 5f,
                (IdOf(G_INGOT_TITANIUM), 4f), (IdOf(G_PART_PCB), 2f), (IdOf(G_PART_HV_CABLE), 3f), (idPrec, 4f));
        }

        internal static bool HasRecipeOnPlatform(ItemAttr attr, CraftPlatform plat)
        {
            if (attr == null || attr.recipeDataAry == null) return false;
            for (int i = 0; i < attr.recipeDataAry.Length; i++)
            {
                var r = attr.recipeDataAry[i];
                if (r != null && r.itemId == attr.itemId && r.craftPlatform == plat) return true;
            }
            return false;
        }

        internal static RecipeData BuildCraftRecipe(
            int outputItemId, CraftPlatform platform, int outCount, float craftMinutes,
            float iqReq, float craftReq, params (int id, float cnt)[] ings)
        {
            var r = new RecipeData();
            r.itemId = outputItemId;
            r.outputItemNumber = Math.Max(1, outCount);
            r.toolType = ToolType.None;
            r.craftPlatform = platform;
            r.craftAudioClipType = RecipeData.CraftAudioClipType.metalClip;
            r.craftTime = Mathf.Max(0.5f, craftMinutes) / 1440f; // Pitfall 5.1: in-game days
            r.fatigueCost = 1.5f;
            r.iqReqiared = iqReq;
            r.craftReqiared = craftReq;
            r.craftDifficultyLevel = 1;
            r.sortPriority = 0;
            r.outputBodyPartIndex = -1;
            r.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
            if (ings != null)
            {
                for (int i = 0; i < ings.Length; i++)
                {
                    if (ings[i].id < 0 || ings[i].cnt <= 0f) continue; // Wood ID 0 is valid!
                    var rid = new RecipeItemData();
                    rid.itemId = ings[i].id;
                    rid.itemNumber = ings[i].cnt;
                    r.recipeItems.Add(rid);
                }
            }
            return r;
        }

        internal static void AppendCraftRecipe(ItemManager im, ItemAttr attr, RecipeData recipe)
        {
            if (attr == null || recipe == null) return;
            var oldArr = attr.recipeDataAry;
            int oldLen = oldArr != null ? oldArr.Length : 0;
            var newArr = new Il2CppReferenceArray<RecipeData>(oldLen + 1);
            for (int i = 0; i < oldLen; i++) newArr[i] = oldArr[i];
            newArr[oldLen] = recipe;
            attr.recipeDataAry = newArr;

            if (im != null && im.allRecipeList != null)
            {
                bool exists = false;
                for (int i = 0; i < im.allRecipeList.Count; i++)
                {
                    var e = im.allRecipeList[i];
                    if (e != null && e.itemId == recipe.itemId && e.craftPlatform == recipe.craftPlatform &&
                        e.outputItemNumber == recipe.outputItemNumber)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists) im.allRecipeList.Add(recipe);
            }
            _createdRecipes.Add(recipe);
        }

        internal static void SyncLocalPlayerCraftUnlocks(CharacterData explicitCd = null)
        {
            try
            {
                var gc = GameController.instance;
                var playerCd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
                var cd = explicitCd ?? playerCd;
                if (cd == null || playerCd == null || cd.Pointer != playerCd.Pointer) return;
                var list = cd.unlockedCraftItems;
                if (list == null) return;

                var existing = new HashSet<int>();
                for (int i = 0; i < list.Count; i++) existing.Add(list[i]);

                for (int i = 0; i < AllItems.Count; i++)
                {
                    int id = AllItems[i].ItemId;
                    if (id >= 0 && existing.Add(id)) list.Add(id);
                }
            }
            catch { }
        }

        internal static void EnsureWorldAttrsInjected(bool forceRefreshCrossover = false)
        {
            EnsureInitialized();
            EnsureSpritesLoaded(ZedIndustryPlugin.ModDirectory);

            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (gc == null || gc.terrainObjectAttrDic == null || gc.terrainObjectAttrDic.Count == 0) return;
            if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

            EnsureItemsInjected(im);

            bool hasArsenal = IndustryCrossoverBridge.IsZedArsenalPresent();
            bool hasRv = IndustryCrossoverBridge.IsZedRvPresent();
            if (_worldAttrsInjected && !forceRefreshCrossover &&
                _hiddenArsenalUnlocked == hasArsenal && _hiddenRvUnlocked == hasRv &&
                gc.terrainObjectAttrDic.ContainsKey(M_CRUSHER))
            {
                return;
            }

            try
            {
                var dirCache = TerrainObject.directionSpriteCache;
                if (dirCache != null && dirCache.Count > 0)
                {
                    var staleKeys = new List<string>();
                    foreach (var kv in dirCache)
                    {
                        if (string.IsNullOrEmpty(kv.Key)) continue;
                        if (kv.Key.StartsWith("Ore_", StringComparison.OrdinalIgnoreCase) ||
                            VanillaOreRemasters.ContainsKey(kv.Key))
                        {
                            staleKeys.Add(kv.Key);
                        }
                    }
                    for (int i = 0; i < staleKeys.Count; i++) dirCache.Remove(staleKeys[i]);
                }
            }
            catch { }

            TerrainObjectAttr oreCloneBase = null;
            TerrainObjectAttr treeCloneBase = null;
            TerrainObjectAttr benchCloneBase = null;

            foreach (var kv in gc.terrainObjectAttrDic)
            {
                var a = kv.Value;
                if (a == null || IsIndustryWorldAttrId(kv.Key)) continue;
                string sp = a.spriteName ?? "";
                if (oreCloneBase == null && sp.StartsWith("Ore_", StringComparison.OrdinalIgnoreCase))
                    oreCloneBase = a;
                if (treeCloneBase == null && (sp.StartsWith("Tree_", StringComparison.OrdinalIgnoreCase) || sp.IndexOf("Tree", StringComparison.OrdinalIgnoreCase) >= 0))
                    treeCloneBase = a;
                if (benchCloneBase == null && a.recipeData != null && !string.IsNullOrEmpty(sp))
                {
                    string cn = a.chineseName ?? "";
                    if (cn.Contains("工作台") || cn.Contains("机床") || cn.Contains("Workbench"))
                        benchCloneBase = a;
                }
            }
            if (benchCloneBase == null)
            {
                foreach (var kv in gc.terrainObjectAttrDic)
                {
                    if (kv.Value != null && !IsIndustryWorldAttrId(kv.Key) && kv.Value.recipeData != null)
                    {
                        benchCloneBase = kv.Value;
                        break;
                    }
                }
            }

            // 1. Register 6 New Ores
            if (oreCloneBase != null)
            {
                GameObject orePrefab = null;
                if (gc.terrainObjectPrefabDic != null && gc.terrainObjectPrefabDic.ContainsKey(oreCloneBase.id))
                    orePrefab = gc.terrainObjectPrefabDic[oreCloneBase.id];
                orePrefab = orePrefab ?? gc.defaultTerrainObjectPrefab;

                for (int i = 0; i < AllOres.Count; i++)
                {
                    var o = AllOres[i];
                    var attr = o.RegisteredAttr ?? UnityEngine.Object.Instantiate<TerrainObjectAttr>(oreCloneBase);
                    attr.hideFlags = HideFlags.HideAndDontSave;
                    attr.id = o.AttrId;
                    attr.chineseName = o.NameZh;
                    attr.englishName = o.NameEn;
                    attr.chineseDescription = o.DescZh;
                    attr.spriteName = o.Key;
                    attr.spriteCount = 1;
                    attr.defaultHP = o.MaxHp;
                    attr.onHitParticleColor = o.ParticleColor;
                    attr.colliderSize = new Vector2(0.85f, 0.72f);
                    attr.spriteOffset = Vector2.zero;
                    attr.hasPrefab = orePrefab != gc.defaultTerrainObjectPrefab;
                    attr.hasCollision = true;
                    attr.generateShadow = false;
                    attr.destructible = true;
                    attr.produceItemOnHit = true;
                    attr.canMove = false;
                    attr.isProductionObject = false;
                    attr.electricConsuming = false;
                    attr.unlockByDefault = false;
                    attr.efficientTool = ToolType.Dig;
                    attr.recipeData = null;

                    int dropId = IdOf(o.PrimaryDropGuid);
                    attr.outputItemList = new Il2CppSystem.Collections.Generic.List<int>();
                    if (dropId >= 0) attr.outputItemList.Add(dropId);

                    o.RegisteredAttr = attr;
                    gc.terrainObjectAttrDic[o.AttrId] = attr;
                    if (gc.terrainObjectPrefabDic != null && orePrefab != null)
                        gc.terrainObjectPrefabDic[o.AttrId] = orePrefab;
                }
            }

            // 2. Register 3 New Trees
            if (treeCloneBase != null)
            {
                GameObject treePrefab = null;
                if (gc.terrainObjectPrefabDic != null && gc.terrainObjectPrefabDic.ContainsKey(treeCloneBase.id))
                    treePrefab = gc.terrainObjectPrefabDic[treeCloneBase.id];
                treePrefab = treePrefab ?? gc.defaultTerrainObjectPrefab;

                for (int i = 0; i < AllTrees.Count; i++)
                {
                    var t = AllTrees[i];
                    var attr = t.RegisteredAttr ?? UnityEngine.Object.Instantiate<TerrainObjectAttr>(treeCloneBase);
                    attr.hideFlags = HideFlags.HideAndDontSave;
                    attr.id = t.AttrId;
                    attr.chineseName = t.NameZh;
                    attr.englishName = t.NameEn;
                    attr.chineseDescription = t.DescZh;
                    attr.spriteName = t.Key;
                    attr.spriteCount = 1;
                    attr.defaultHP = t.MaxHp;
                    attr.onHitParticleColor = t.ParticleColor;
                    attr.colliderSize = new Vector2(0.85f, 0.72f);
                    attr.spriteOffset = Vector2.zero;
                    attr.hasPrefab = treePrefab != gc.defaultTerrainObjectPrefab;
                    attr.hasCollision = true;
                    attr.generateShadow = true;
                    attr.destructible = true;
                    attr.produceItemOnHit = true;
                    attr.canMove = false;
                    attr.isProductionObject = false;
                    attr.electricConsuming = false;
                    attr.unlockByDefault = false;
                    attr.efficientTool = ToolType.Chop;
                    attr.recipeData = null;

                    int dropId = IdOf(t.PrimaryDropGuid);
                    attr.outputItemList = new Il2CppSystem.Collections.Generic.List<int>();
                    if (dropId >= 0) attr.outputItemList.Add(dropId);

                    t.RegisteredAttr = attr;
                    gc.terrainObjectAttrDic[t.AttrId] = attr;
                    if (gc.terrainObjectPrefabDic != null && treePrefab != null)
                        gc.terrainObjectPrefabDic[t.AttrId] = treePrefab;
                }
            }

            // 3. Register 19 Machines (with zero-spoiler visibility on 889670 & 889671)
            if (benchCloneBase != null)
            {
                for (int i = 0; i < AllMachines.Count; i++)
                {
                    var m = AllMachines[i];
                    bool unlocked = !m.HiddenUnlessCrossover ||
                        (string.Equals(m.RequiredCrossover, "ZedArsenal", StringComparison.Ordinal) && hasArsenal) ||
                        (string.Equals(m.RequiredCrossover, "ZedRV", StringComparison.Ordinal) && hasRv);

                    var recipe = BuildMachineRecipe(im, m);
                    m.RegisteredRecipe = recipe;

                    var attr = m.RegisteredAttr ?? UnityEngine.Object.Instantiate<TerrainObjectAttr>(benchCloneBase);
                    attr.hideFlags = HideFlags.HideAndDontSave;
                    attr.id = m.AttrId;
                    attr.chineseName = m.NameZh;
                    attr.englishName = m.NameEn;
                    attr.chineseDescription = m.DescZh;
                    attr.spriteName = benchCloneBase.spriteName ?? "";
                    attr.spriteCount = 1;
                    attr.defaultHP = 1200f;
                    attr.onHitParticleColor = new Color(0.85f, 0.50f, 0.16f, 1f);
                    attr.colliderSize = m.ColliderSize;
                    attr.spriteOffset = Vector2.zero;
                    attr.hasPrefab = false;
                    attr.hasCollision = true;
                    attr.generateShadow = false;
                    attr.inSightColorUpdate = true;
                    attr.destructible = true;
                    attr.canMove = false;
                    attr.weight = 42f; // Pitfall 2.3 strictly <= 50kg
                    attr.isProductionObject = false;
                    attr.electricConsuming = false;
                    attr.electricWattage = Mathf.Abs(m.WattageDelta);
                    attr.unlockByDefault = unlocked;
                    attr.techGenre = m.WattageDelta > 0 || m.Kind == IndustryMachineKind.LogisticsHub ||
                        m.Kind == IndustryMachineKind.EnergyStorage
                        ? TechGenre.Electricity
                        : TechGenre.Production;
                    attr.recipeData = recipe;

                    m.RegisteredAttr = attr;
                    gc.terrainObjectAttrDic[m.AttrId] = attr;
                    if (gc.terrainObjectPrefabDic != null && gc.defaultTerrainObjectPrefab != null)
                        gc.terrainObjectPrefabDic[m.AttrId] = gc.defaultTerrainObjectPrefab;

                    SyncMachineRecipeVisibility(gc, m, unlocked);
                }
            }

            _hiddenArsenalUnlocked = hasArsenal;
            _hiddenRvUnlocked = hasRv;
            _worldAttrsInjected = true;
            RefreshLocaleStrings();
        }

        internal static string GetOreDescLocalized(IndustryOreDef o)
        {
            if (o == null) return "";
            if (!IndustryL10n.IsEn) return IndustryL10n.ToTraditionalIfNeeded(o.DescZh);
            return o.AttrId switch
            {
                ID_ORE_BAUXITE => "Tier-1 industrial ore: smelt into Duralumin or wash into 2x Alumina Dust.",
                ID_ORE_LEAD_ZINC => "Tier-1 polymetallic vein: washes into Lead Dust, Zinc Dust, and Sulfur.",
                ID_ORE_TITANIUM => "Tier-2 hard basalt vein (requires Jackhammer / Mining Laser / Acid Sprayer) for Aerospace Titanium.",
                ID_ORE_TUNGSTEN => "Tier-3 ultra-hard vein (Jackhammer + Acid Sprayer or Mining Laser) for Tungsten Carbide & AP cores.",
                ID_ORE_QUARTZ => "Tier-1 silica crystal: washes into Polysilicon Dust or smelts into Glass.",
                ID_ORE_URANIUM => "Tier-3 radioactive cluster (emits mild ambient radiation): enrich for Nuclear Fuel Pellets.",
                _ => o.DescZh,
            };
        }

        internal static string GetTreeDescLocalized(IndustryTreeDef t)
        {
            if (t == null) return "";
            if (!IndustryL10n.IsEn) return IndustryL10n.ToTraditionalIfNeeded(t.DescZh);
            return t.AttrId switch
            {
                ID_TREE_LATEX_PINE => "Wild latex resin pine: attach a Sap Tapper via [F] for ongoing sap collection, or chop for wood.",
                ID_TREE_IRONWOOD => "Tier-2 heavy-metal hardwood: best harvested with Fire Axe or Heavy Fuel Chainsaw.",
                ID_TREE_SPORE_BIOLUM => "Mutated bioluminescent tree yielding Active Spore Resin for BIOTECH incubators.",
                _ => t.DescZh,
            };
        }

        internal static string GetMachineDescLocalized(IndustryMachineDef m)
        {
            if (m == null) return "";
            if (!IndustryL10n.IsEn) return IndustryL10n.ToTraditionalIfNeeded(m.DescZh);
            return m.AttrId switch
            {
                M_CRUSHER => "(-240W) T1 Ore Crusher & Washer: washes 1 raw ore into 2x purified dust (+35% faster with water pump).",
                M_ARC_FURNACE => "(-1600W) T2 Electric Arc Furnace: smelts single dust into ingots or combines dusts into Duralumin/Brass/Lead/Spring Steel/Titanium/Tungsten Carbide.",
                M_HYDRAULIC_PRESS => "(-950W) T2 Hydraulic Press & Wire Mill: stamps Silicon Wafers, PCBs, HV Cables, Gearboxes, Armor Plates & Upgrade Chips.",
                M_CHEM_CRACKER => "(-850W) T2 Chemical Tower: synthesizes Rubber, Aramid, Smokeless Powder, Etching Acid & enriches Uranium fuel pellets.",
                M_NUCLEAR_REACTOR => "(+30.0kW) T3 Modular Nuclear Reactor: burns Nuclear Fuel Pellets (1800s) or Spent Rods (720s); wire with HV Power Cables to power machines & storages.",
                M_BIOTECH_INCUBATOR => "(-1100W) T2 BIOTECH Incubator: cultures zombie organs & Nemesis drops into Living Chitin, Neural Bundles & Ferro-Acid Enzymes.",
                M_BIOMASS_GEN => "(+600W) T1 Portable Biomass Generator: burns Rotten Meat, Mutant Tissue or Wood for 600W (wire with HV Power Cables or abut machines) + compost.",
                M_TURBINE_GEN => "(+4000W) T2 Industrial Gas/Fuel Turbine Generator: burns Fuel Oil, Powder or Latex Gas for 4,000W via HV Power Cables.",
                M_AUTO_FARM => "(-180W) Auto Farm Station: automatically plants seeds from Input, waters, fertilizes & harvests nearby Planting Pots into Output.",
                M_WATER_PUMP => "(-150W) Deep-Well Electric Water Pump: extracts groundwater (2x near water) and routes water via Pressurized Fluid Pipes to linked machines.",
                M_HYDROPONIC_POD => "(-480W) Automated Hydroponic Pod: grows Latex Resin, Spore Resin or seeds indoors regardless of cold weather.",
                M_CORE_DRILL => "(-220W) Core Sample Drill: consumes power for 15s to extract a sealed Core Sample revealing exact chunk mineral reserves.",
                M_DEEP_EXCAVATOR => "(-3200W) T3 Heavy Deep-Layer Excavator: automatically extracts underground biome ore reserves directly into Output.",
                M_LOGISTICS_HUB => "(-100W) Logistics Pipe Hub: high-speed belt/pipe buffer station that bridges inflows into nearby chests & AETerminal storage.",
                M_AMMO_PRESS => "(-1200W) Automated Ammo Press: dual-track reloading (priority spent casings + gunpowder, or Brass Strips + Smokeless Powder) for closed-loop turret ammo.",
                M_TURRET_LOADER => "(-450W) Automated Turret Loader: neural-assisted loader that reloads turrets, charges energy turrets & collects spent casings.",
                M_ARSENAL_CNC => "(-1400W) [ZedArsenal] Precision CNC Gunsmithing Workbench: crafts custom firearms, attachments & magazines.",
                M_RV_DOCK => "(-80W/+480W) [ZedRV] Shore-Power & Supply Dock: recharges parked RV batteries, refills clean water & food, or borrows 480W RV power.",
                M_MASTER_CONSOLE => "(-30W) Industrial Master Control Console: monitors the entire grid power, fuel & machine production with remote toggles and quick-open.",
                _ => m.DescZh,
            };
        }

        internal static void RefreshLocaleStrings()
        {
            for (int i = 0; i < AllItems.Count; i++)
            {
                var d = AllItems[i];
                var a = d.RegisteredAttr;
                if (a == null) continue;
                string nm = IndustryL10n.Pick(d.NameZh, d.NameEn);
                string desc = IndustryL10n.Pick(d.DescZh, d.DescEn);
                a.itemName = nm;
                a.itemName_Runtime = nm;
                a.modLocaleName = nm;
                a.itemDescription = desc;
                a.itemDescription_WithLanguage = desc;
                a.modLocaleDescription = desc;
                a.runtimeItemDescription = null;
                a.cachedDescLang = null;
            }
            for (int i = 0; i < AllOres.Count; i++)
            {
                var o = AllOres[i];
                if (o.RegisteredAttr == null) continue;
                o.RegisteredAttr.chineseName = IndustryL10n.Pick(o.NameZh, o.NameEn);
                o.RegisteredAttr.englishName = o.NameEn;
                o.RegisteredAttr.chineseDescription = GetOreDescLocalized(o);
            }
            for (int i = 0; i < AllTrees.Count; i++)
            {
                var t = AllTrees[i];
                if (t.RegisteredAttr == null) continue;
                t.RegisteredAttr.chineseName = IndustryL10n.Pick(t.NameZh, t.NameEn);
                t.RegisteredAttr.englishName = t.NameEn;
                t.RegisteredAttr.chineseDescription = GetTreeDescLocalized(t);
            }
            for (int i = 0; i < AllMachines.Count; i++)
            {
                var m = AllMachines[i];
                if (m.RegisteredAttr == null) continue;
                m.RegisteredAttr.chineseName = IndustryL10n.Pick(m.NameZh, m.NameEn);
                m.RegisteredAttr.englishName = m.NameEn;
                m.RegisteredAttr.chineseDescription = GetMachineDescLocalized(m);
            }
        }

        private static RecipeData BuildMachineRecipe(ItemManager im, IndustryMachineDef m)
        {
            var r = new RecipeData();
            r.itemId = m.AttrId;
            r.outputItemNumber = 1;
            r.craftTime = 6f; // Building construction effort factor (vanilla building recipes)
            r.fatigueCost = 4f;
            r.iqReqiared = 0f;
            r.craftReqiared = 0f;
            r.craftDifficultyLevel = m.Tier;
            r.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();

            var used = new HashSet<int>();
            for (int i = 0; i < m.BuildCost.Length; i++)
            {
                var spec = m.BuildCost[i];
                int resolvedId = !string.IsNullOrEmpty(spec.ModGuid)
                    ? IdOf(spec.ModGuid)
                    : ResolveVanillaItem(im, spec.VanillaId, spec.CnKeys, spec.EnKeys, 8);
                if (resolvedId < 0 || !used.Add(resolvedId)) continue; // wood ID 0 is valid!

                var rid = new RecipeItemData();
                rid.itemId = resolvedId;
                rid.itemNumber = Mathf.Max(1, spec.Count);
                r.recipeItems.Add(rid);
            }
            return r;
        }

        private static void SyncMachineRecipeVisibility(GameController gc, IndustryMachineDef m, bool visible)
        {
            if (gc == null || m.RegisteredAttr == null) return;

            if (gc.allTerrainObjectRecipeList != null)
            {
                int foundIdx = -1;
                for (int i = 0; i < gc.allTerrainObjectRecipeList.Count; i++)
                {
                    if (gc.allTerrainObjectRecipeList[i] != null && gc.allTerrainObjectRecipeList[i].itemId == m.AttrId)
                    {
                        foundIdx = i;
                        break;
                    }
                }
                if (visible)
                {
                    if (foundIdx >= 0) gc.allTerrainObjectRecipeList[foundIdx] = m.RegisteredRecipe;
                    else gc.allTerrainObjectRecipeList.Add(m.RegisteredRecipe);
                }
                else if (foundIdx >= 0)
                {
                    gc.allTerrainObjectRecipeList.RemoveAt(foundIdx);
                }
            }

            if (gc.terrainObjectAttrTechGenreDic == null) return;
            foreach (var g in new[] { TechGenre.Production, TechGenre.Electricity })
            {
                if (!gc.terrainObjectAttrTechGenreDic.ContainsKey(g)) continue;
                var list = gc.terrainObjectAttrTechGenreDic[g];
                if (list == null) continue;

                bool shouldBeInGenre = visible && (g == TechGenre.Production ||
                    m.WattageDelta > 0 || m.Kind == IndustryMachineKind.LogisticsHub ||
                    m.Kind == IndustryMachineKind.TurretLoader || m.Kind == IndustryMachineKind.RvDock ||
                    m.Kind == IndustryMachineKind.MasterConsole || m.Kind == IndustryMachineKind.EnergyStorage);

                int idx = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && list[i].id == m.AttrId) { idx = i; break; }
                }

                if (shouldBeInGenre)
                {
                    if (idx >= 0) list[idx] = m.RegisteredAttr;
                    else list.Add(m.RegisteredAttr);
                }
                else if (idx >= 0)
                {
                    list.RemoveAt(idx);
                }
            }
        }

        internal static void SyncMachineColliderSize(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || obj.m_collider == null) return;
            if (!MachinesById.TryGetValue(obj.objectData.objectAttrId, out var def)) return;
            try
            {
                if (!obj.m_collider.enabled) obj.m_collider.enabled = true;
                if ((obj.m_collider.size - def.ColliderSize).sqrMagnitude > 0.001f)
                    obj.m_collider.size = def.ColliderSize;
            }
            catch { }
        }

        internal static bool EnsureInventoryModItemsNoOverlap(InventoryData inv, HumanCharacterController player, bool forceRecheck = false, bool quiet = false)
        {
            if (inv == null || inv.itemList == null || inv.inventorySizeX <= 0 || inv.inventorySizeY <= 0) return false;
            if (!forceRecheck && inv.Pointer != IntPtr.Zero && !_migratedInvPtrs.Add(inv.Pointer)) return false;

            var im = ItemManager.instance;
            var gc = GameController.instance;
            if (im == null) return false;

            var candidates = new List<ItemData>(16);
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && ItemsById.ContainsKey(it.itemId))
                    candidates.Add(it);
            }
            if (candidates.Count == 0) return false;

            int moved = 0, dropped = 0;
            for (int c = 0; c < candidates.Count; c++)
            {
                var it = candidates[c];
                if (it == null || !ItemsById.TryGetValue(it.itemId, out var def)) continue;

                int baseW = Math.Max(1, def.GridW);
                int baseH = Math.Max(1, def.GridH);
                int w = it.rotateFlag ? baseH : baseW;
                int h = it.rotateFlag ? baseW : baseH;
                Vector2Int rc = it.inventoryCoordinate;

                bool conflict = rc.x < 0 || rc.y < 0 ||
                                (rc.x + w > inv.inventorySizeX) || (rc.y + h > inv.inventorySizeY);

                if (!conflict)
                {
                    for (int j = 0; j < inv.itemList.Count; j++)
                    {
                        var other = inv.itemList[j];
                        if (other == null || other.itemId < 0 || other.Pointer == it.Pointer) continue;
                        Vector2Int oc = other.inventoryCoordinate;
                        int ow = 1, oh = 1;
                        try
                        {
                            var oa = im.FindItemAttrById(other.itemId);
                            if (oa != null)
                            {
                                ow = Mathf.Max(1, other.rotateFlag ? oa.itemSize.y : oa.itemSize.x);
                                oh = Mathf.Max(1, other.rotateFlag ? oa.itemSize.x : oa.itemSize.y);
                            }
                        }
                        catch { }

                        if (rc.x < oc.x + ow && rc.x + w > oc.x && rc.y < oc.y + oh && rc.y + h > oc.y)
                        {
                            conflict = true;
                            break;
                        }
                    }
                }

                if (!conflict) continue;

                try
                {
                    inv.RemoveItem(it, false);
                    inv.SetOccupyDataDirty();
                    inv.EnsureOccupyData();

                    it.rotateFlag = false;
                    bool placed = false;
                    try { placed = inv.TryAddItemWithoutChangeItem(it); } catch { placed = false; }
                    if (!placed && baseW != baseH)
                    {
                        it.rotateFlag = true;
                        try { placed = inv.TryAddItemWithoutChangeItem(it); } catch { placed = false; }
                    }
                    if (!placed)
                    {
                        it.rotateFlag = false;
                        try { placed = inv.TryAddItem(it, false, false); } catch { placed = false; }
                    }

                    if (placed)
                    {
                        moved++;
                        try { inv.SetOccupyDataDirty(); inv.EnsureOccupyData(); inv.onChangeAction?.Invoke(inv); } catch { }
                    }
                    else if (gc != null && player != null)
                    {
                        bool movedToOtherBag = false;
                        try
                        {
                            if (player.characterData != null && inv.Pointer != player.characterData.inventoryData?.Pointer)
                                movedToOtherBag = gc.AddItemToPlayer(it, false);
                        }
                        catch { movedToOtherBag = false; }

                        if (movedToOtherBag)
                        {
                            moved++;
                        }
                        else
                        {
                            sbyte dropZ = player.characterData != null ? player.characterData.zLevel : (sbyte)0;
                            int pStand = player.standVz;
                            gc.DropItem(it, player.transform.position, UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-0.5f, 0.5f),
                                false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(dropZ), pStand);
                            dropped++;
                        }
                    }
                }
                catch { }
            }

            if ((moved > 0 || dropped > 0) && !quiet)
            {
                if (dropped > 0)
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"废土重工物品格位已扩容，{dropped} 件空间不足的重工物资已无损放置到你脚下！",
                        $"ZedIndustry grid expanded: {dropped} tight item(s) dropped safely at your feet!"), true);
                }
                else
                {
                    ZedIndustryPlugin.ShowToast(IndustryL10n.L(
                        $"废土重工物品格位已适配扩容，{moved} 件物品已自动无损顺延重排！",
                        $"ZedIndustry grid expanded: {moved} item(s) safely relocated into free slots!"));
                }
            }
            return moved > 0 || dropped > 0;
        }

        internal static void RunSessionInventoryGridMigration(HumanCharacterController player, IReadOnlyList<TerrainObject> liveMachines)
        {
            if (player?.characterData != null)
            {
                try
                {
                    var pInv = player.characterData.inventoryData;
                    EnsureInventoryModItemsNoOverlap(pInv, player);
                    var carried = player.characterData.GetCarriedInventoryList();
                    if (carried != null)
                    {
                        for (int i = 0; i < carried.Count; i++)
                        {
                            var inv = carried[i];
                            EnsureInventoryModItemsNoOverlap(inv, player);
                            if (inv?.itemList != null)
                            {
                                for (int k = 0; k < inv.itemList.Count; k++)
                                {
                                    var it = inv.itemList[k];
                                    if (IndustryOreMapSystem.IsRadarItem(it))
                                        IndustryOreMapSystem.EnsureRadarSampleBay(it);
                                }
                            }
                        }
                    }
                    if (pInv?.itemList != null)
                    {
                        for (int k = 0; k < pInv.itemList.Count; k++)
                        {
                            if (IndustryOreMapSystem.IsRadarItem(pInv.itemList[k]))
                                IndustryOreMapSystem.EnsureRadarSampleBay(pInv.itemList[k]);
                        }
                    }
                }
                catch { }
            }

            if (liveMachines != null)
            {
                for (int i = 0; i < liveMachines.Count; i++)
                {
                    var m = liveMachines[i];
                    if (m?.objectData == null) continue;
                    EnsureInventoryModItemsNoOverlap(m.objectData.inventoryData, player, quiet: true);
                    EnsureInventoryModItemsNoOverlap(m.objectData.inventoryData2, player, quiet: true);
                }
            }
        }
    }
}
