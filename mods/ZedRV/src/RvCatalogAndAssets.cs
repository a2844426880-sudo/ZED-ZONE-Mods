using System;
using System.Collections.Generic;
using System.IO;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedRV
{
    public enum RvKind
    {
        LightCamper = 0,
        HeavyExpandable = 1,
    }

    public enum RvFacing
    {
        East = 0,
        North = 1,
        West = 2,
        South = 3,
    }

    internal sealed class RvDirectionalSpriteSet
    {
        public Sprite Base;
        public Sprite FrontWall;
        public Sprite Roof;
        public Sprite DoorClosed;
        public Sprite DoorOpen;
        public Sprite Awning;
        public Sprite RoofSolar;
        public Sprite RoofRailBack;
        public Sprite RoofRailFront;
    }

    public enum RvUpgradeSlot
    {
        Bullbar = 0,
        FrontSpikes = 1,
        CompositeArmor = 2,
        WindowShutters = 3,
        SolarArray = 4,
        AwningKit = 5,
        RoofRailings = 6,
        RoofTurret = 7,
        ArcFurnace = 8,
        SmartTerminal = 9,
    }

    internal sealed class RvIngredientSpec
    {
        public string[] ModGuids;
        public int ModCount;
        public int VanillaPreferredId = -1;
        public int VanillaCount;
        public string LabelCn;
        public string LabelTw;
        public string LabelEn;

        internal string GetLabel() => RvL10n.L(LabelCn, LabelTw ?? LabelCn, LabelEn ?? LabelCn);
    }

    internal sealed class RvResolvedIngredient
    {
        public int ItemId;
        public string Name;
        public int RequiredCount;
        public bool IsModMaterial;
    }

    internal sealed class RvUpgradeDef
    {
        public RvUpgradeSlot Slot;
        public int AttrId;
        public string NameCn;
        public string NameTw;
        public string NameEn;
        public string EffectCn;
        public string EffectTw;
        public string EffectEn;
        public RvIngredientSpec[] Recipe;

        internal string GetName() => RvL10n.L(NameCn, NameTw ?? NameCn, NameEn ?? NameCn);
        internal string GetEffect() => RvL10n.L(EffectCn, EffectTw ?? EffectCn, EffectEn ?? EffectCn);
    }

    internal static class RvCatalogAndAssets
    {
        internal const int LIGHT_RV_ID = 889901;
        internal const int HEAVY_RV_ID = 889902;
        internal const int ASSEMBLY_PAD_ATTR_ID = 889905;
        internal const int REMOTE_ITEM_ID = 889906;

        // 21 Universal RV & Base Furniture Attr IDs (889910..889930)
        internal const int FURN_FOLDING_BED_ID = 889910;
        internal const int FURN_DINETTE_SOFABED_ID = 889911;
        internal const int BUNK_BED_ATTR_ID = 889912;
        internal const int FURN_MINI_KITCHENETTE_ID = 889913;
        internal const int FURN_MINI_FRIDGE_ID = 889914;
        internal const int FURN_WATER_PURIFIER_ID = 889915;
        internal const int FURN_WOVEN_RUG_ID = 889916;
        internal const int FURN_SUCCULENT_POT_ID = 889917;
        internal const int FURN_WALL_LOCKER_ID = 889918;
        internal const int FURN_GUN_CABINET_ID = 889919;
        internal const int FURN_FOLDING_WORKBENCH_ID = 889920;
        internal const int FURN_INVERTER_CABINET_ID = 889921;
        internal const int FURN_MINI_HVAC_ID = 889922;
        internal const int FURN_AMBER_SCONCE_ID = 889923;
        internal const int FURN_ROOF_SANDBAG_ID = 889924;
        internal const int FURN_ROOF_SEARCHLIGHT_ID = 889925;
        internal const int FURN_NORDIC_RUG_ID = 889926;
        internal const int FURN_PERSIAN_RUG_ID = 889927;
        internal const int FURN_ROUND_JUTE_RUG_ID = 889928;
        internal const int FURN_CORRIDOR_RUNNER_RUG_ID = 889929;
        internal const int FURN_PLUSH_FUR_RUG_ID = 889930;
        internal const int FURN_ADV_WORKBENCH_ID = 889935;
        internal const int FURN_ADV_KITCHEN_ID = 889936;

        internal const string RV_PERSIST_PREFIX = "ZED_RV:";

        internal const string REMOTE_ITEM_NAME_CN = "房车智能遥控器";
        internal const string REMOTE_ITEM_DESC_CN = "房车专属智能电子车钥匙与末日车载无线终端（占 1×2 格，新档出生点初始房车后备箱配发 1 把）。放入快捷栏点击、背包内双击，或携带按 [F7] 使用：\n• 智能车钥匙（悬停即可看车队遥测）：实时显示名下所有房车方位、距离、坐标、引擎运转、油量、水电与舱门状态\n• 远程引擎启停 + 8 向遥控挪车 / 倒车入库 + 键盘控车\n• 无人驾驶寻路【一键召车 / 开往地图标点 / 紧急刹停】\n• 远程开关舱门、大灯、双闪、暖光灯、装甲窗与鸣笛；也可空手制作。";

        internal static string GetRemoteName() => RvL10n.L("房车智能遥控器", "房車智能遙控器", "RV Smart Key Remote");

        internal static string GetRemoteDesc() => RvL10n.L(
            REMOTE_ITEM_DESC_CN,
            "房車專屬智能電子車鑰匙與末日車載無線終端（佔 1×2 格，新檔出生點初始房車後備箱配發 1 把）。放入快捷欄點擊、背包內雙擊，或攜帶按 [F7] 使用：\n• 智能車鑰匙（懸停即可看車隊遙測）：即時顯示名下所有房車方位、距離、座標、引擎運轉、油量、水電與艙門狀態\n• 遠端引擎啟停 + 8 向遙控挪車 / 倒車入庫 + 鍵盤控車\n• 無人駕駛尋路【一鍵召車 / 開往地圖標點 / 緊急煞停】\n• 遠端開關艙門、大燈、雙閃、暖光燈、裝甲窗與鳴笛；也可空手製作。",
            "Dedicated RV smart key & wireless terminal (1x2 slots, 1 in starter camper trunk). Click hotbar, double-click in bag, or press [F7]:\n• Smart Key Telemetry (on hover): live direction, distance, coords, engine, fuel, hull, power, water & lock state of your RVs\n• Remote engine start/stop + 8-way RC maneuvering & keyboard driving\n• Autopilot navigation [Summon / Drive to Marker / Emergency Brake]\n• Remote door, headlights, hazards, cabin lights, shutters & horn; also hand-craftable.");

        internal static Sprite RemoteItemSprite;
        internal static Sprite WallTerminalSprite;

        internal static Sprite LightExteriorSprite;
        internal static Sprite LightCutawaySprite;
        internal static Sprite LightParkedBaseSprite;
        internal static Sprite LightParkedFrontWallSprite;
        internal static Sprite LightParkedRoofSprite;
        internal static Sprite LightDoorClosedSprite;
        internal static Sprite LightDoorOpenSprite;
        internal static Sprite LightAwningCanopySprite;

        internal static Sprite HeavyExteriorSprite;
        internal static Sprite HeavyCutawaySprite;
        internal static Sprite HeavyParkedBaseSprite;
        internal static Sprite HeavyParkedFrontWallSprite;
        internal static Sprite HeavyParkedRoofSprite;
        internal static Sprite HeavyDoorClosedSprite;
        internal static Sprite HeavyDoorOpenSprite;

        internal static RvDirectionalSpriteSet LightHorizSet;
        internal static RvDirectionalSpriteSet LightNorthSet;
        internal static RvDirectionalSpriteSet LightSouthSet;
        internal static RvDirectionalSpriteSet HeavyHorizSet;
        internal static RvDirectionalSpriteSet HeavyNorthSet;
        internal static RvDirectionalSpriteSet HeavySouthSet;

        private static readonly Dictionary<string, RvDirectionalSpriteSet> _paintedSetCache = new Dictionary<string, RvDirectionalSpriteSet>(StringComparer.Ordinal);

        internal static Sprite AssemblyPadSprite;
        internal static Sprite BunkBedIconSprite;
        internal static readonly Sprite[] BunkBedDirSprites = new Sprite[4];
        internal static readonly Sprite[] BunkLowerCoverSprites = new Sprite[4];
        internal static readonly Sprite[] BunkUpperCoverSprites = new Sprite[4];
        internal static readonly Dictionary<int, Sprite[]> FurnitureDirSprites = new Dictionary<int, Sprite[]>();
        internal static readonly Dictionary<int, Sprite> FurnitureIconSprites = new Dictionary<int, Sprite>();
        internal static bool RemoteItemRegistered { get; private set; }

        private static bool _spritesLoaded;

        internal static RvIngredientSpec Mat(int vanillaId, int vCount, string modGuid, int mCount, string labelCn,
            string labelTw = null, string labelEn = null)
        {
            return new RvIngredientSpec
            {
                VanillaPreferredId = vanillaId,
                VanillaCount = vCount,
                ModGuids = string.IsNullOrEmpty(modGuid) ? Array.Empty<string>() : new[] { modGuid },
                ModCount = mCount,
                LabelCn = labelCn,
                LabelTw = labelTw ?? labelCn,
                LabelEn = labelEn ?? labelCn,
            };
        }

        internal static readonly RvIngredientSpec[] HeavyAssemblyRecipeSpecs = new RvIngredientSpec[]
        {
            Mat(66, 24, "xiyue.industry.part.composite_armor_plate", 10, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor Plate"),
            Mat(59, 36, "xiyue.industry.ingot.duralumin", 18, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin Ingot"),
            Mat(64, 16, "xiyue.industry.ingot.spring_steel", 12, "合金零件 / 特种弹簧钢锭", "合金零件 / 特種彈簧鋼錠", "Alloy Part / Spring Steel Ingot"),
            Mat(29, 12, "xiyue.industry.part.precision_gearbox", 6, "精密零件 / 精密齿轮组", "精密零件 / 精密齒輪組", "Precision Part / Precision Gearset"),
            Mat(85, 4, "xiyue.industry.part.pcb_board", 4, "电瓶 / 军规PCB基板", "電瓶 / 軍規PCB基板", "Car Battery / Military PCB"),
            Mat(61, 16, "xiyue.industry.part.hv_cable", 10, "机械元件 / 高导绝缘电缆", "機械元件 / 高導絕緣電纜", "Mechanical Part / HV Cable"),
            Mat(28, 8, "xiyue.industry.part.silicon_wafer", 4, "玻璃 / 单晶硅光学晶圆", "玻璃 / 單晶矽光學晶圓", "Glass / Silicon Wafer"),
        };

        internal static readonly RvIngredientSpec[] AssemblyPadBuildRecipeSpecs = new RvIngredientSpec[]
        {
            Mat(59, 20, "xiyue.industry.ingot.duralumin", 10, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin Ingot"),
            Mat(8, 16, "xiyue.industry.ingot.spring_steel", 8, "铁块 / 特种弹簧钢锭", "鐵塊 / 特種彈簧鋼錠", "Iron Ingot / Spring Steel Ingot"),
            Mat(0, 20, null, 20, "木材", "木材", "Wood"),
            Mat(61, 8, "xiyue.industry.part.precision_gearbox", 4, "机械元件 / 精密齿轮组", "機械元件 / 精密齒輪組", "Mechanical Part / Precision Gearset"),
            Mat(13, 12, "xiyue.industry.part.hv_cable", 6, "铜丝 / 高导绝缘电缆", "銅絲 / 高導絕緣電纜", "Copper Wire / HV Cable"),
        };

        internal static readonly RvIngredientSpec[] BunkBedBuildRecipeSpecs = new RvIngredientSpec[]
        {
            Mat(0, 8, "xiyue.industry.ingot.duralumin", 3, "木材 / 航空硬铝锭", "木材 / 航空硬鋁錠", "Wood / Duralumin Ingot"),
            Mat(59, 6, "xiyue.industry.ingot.spring_steel", 2, "金属板材 / 弹簧钢锭", "金屬板材 / 彈簧鋼錠", "Metal Sheet / Spring Steel"),
            Mat(35, 4, "xiyue.industry.chem.aramid_fiber", 2, "弹簧 / 芳纶纤维", "彈簧 / 芳綸纖維", "Spring / Aramid Fiber"),
        };

        internal static readonly RvUpgradeDef[] Upgrades = new RvUpgradeDef[]
        {
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.Bullbar,
                AttrId = 889940,
                NameCn = "前部重型防撞杠",
                NameTw = "前部重型防撞槓",
                NameEn = "Heavy Front Bullbar",
                EffectCn = "独立前铲耐久 · 扫障 0 伤车护胎 · 可铲树石矿(中控可开关防误铲)",
                EffectTw = "獨立前鏟耐久 · 掃障 0 傷車護胎 · 可鏟樹石礦(中控可開關防誤鏟)",
                EffectEn = "Dedicated plow HP · No hull/tire wear clearing trees/rocks/ore",
                Recipe = new[]
                {
                    Mat(59, 6, "xiyue.industry.ingot.spring_steel", 3, "金属板材 / 弹簧钢锭", "金屬板材 / 彈簧鋼錠", "Metal Sheet / Spring Steel"),
                    Mat(8, 6, null, 6, "铁块", "鐵塊", "Iron"),
                    Mat(61, 2, null, 2, "机械元件", "機械元件", "Mechanical Part"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.FrontSpikes,
                AttrId = 889946,
                NameCn = "前部破障尖刺",
                NameTw = "前部破障尖刺",
                NameEn = "Front Breacher Spikes",
                EffectCn = "撞击普通丧尸秒杀 · 大幅强化前铲耐久与护胎清障 · 尖刺可见",
                EffectTw = "撞擊普通喪屍秒殺 · 大幅強化前鏟耐久與護胎清障 · 尖刺可見",
                EffectEn = "Lethal zombie ram · Boosts plow durability & wide clear · Spikes visible",
                Recipe = new[]
                {
                    Mat(66, 4, "xiyue.industry.ingot.tungsten_carbide", 2, "合金板材 / 碳化钨锭", "合金板材 / 碳化鎢錠", "Alloy Plate / Tungsten Carbide"),
                    Mat(8, 8, "xiyue.industry.ingot.spring_steel", 4, "铁块 / 弹簧钢锭", "鐵塊 / 彈簧鋼錠", "Iron / Spring Steel"),
                    Mat(29, 2, null, 2, "精密零件", "精密零件", "Precision Part"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.CompositeArmor,
                AttrId = 889941,
                NameCn = "车体复合装甲板",
                NameTw = "車體複合裝甲板",
                NameEn = "Composite Body Armor",
                EffectCn = "受击减伤 40% · 拦截射向驾驶员常规枪弹 · 侧甲可见",
                EffectTw = "受擊減傷 40% · 攔截射向駕駛員常規槍彈 · 側甲可見",
                EffectEn = "-40% incoming damage & ballistic shield · visible hull armor",
                Recipe = new[]
                {
                    Mat(66, 8, "xiyue.industry.part.composite_armor_plate", 4, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
                    Mat(59, 10, null, 10, "金属板材", "金屬板材", "Metal Sheet"),
                    Mat(64, 4, "xiyue.industry.part.precision_gearbox", 2, "合金零件 / 精密齿轮组", "合金零件 / 精密齒輪組", "Alloy Part / Gearbox"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.WindowShutters,
                AttrId = 889942,
                NameCn = "车窗装甲百叶护板",
                NameTw = "車窗裝甲百葉護板",
                NameEn = "Armored Window Shutters",
                EffectCn = "关窗阻断车外丧尸视线 · 车内防流弹 -50% · 百叶可见",
                EffectTw = "關窗阻斷車外喪屍視線 · 車內防流彈 -50% · 百葉可見",
                EffectEn = "Block zombie sight & -50% stray hits when closed · visible shutters",
                Recipe = new[]
                {
                    Mat(59, 6, "xiyue.industry.ingot.duralumin", 3, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
                    Mat(35, 4, null, 4, "弹簧", "彈簧", "Spring"),
                    Mat(29, 2, null, 2, "精密零件", "精密零件", "Precision Part"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.SolarArray,
                AttrId = 889943,
                NameCn = "车顶高功率太阳能阵列",
                NameTw = "車頂高功率太陽能陣列",
                NameEn = "Roof Solar Array",
                EffectCn = "日间太阳能发电翻倍 · 蓄电池上限 +50%",
                EffectTw = "日間太陽能發電翻倍 · 蓄電池上限 +50%",
                EffectEn = "2x daytime solar charge & +50% max battery capacity",
                Recipe = new[]
                {
                    Mat(85, 2, "xiyue.industry.part.pcb_board", 2, "电瓶 / PCB基板", "電瓶 / PCB基板", "Car Battery / PCB Board"),
                    Mat(28, 6, "xiyue.industry.part.silicon_wafer", 3, "玻璃 / 单晶硅晶圆", "玻璃 / 單晶矽晶圓", "Glass / Silicon Wafer"),
                    Mat(13, 8, "xiyue.industry.part.hv_cable", 4, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.AwningKit,
                AttrId = 889944,
                NameCn = "驻车侧边遮阳棚套件",
                NameTw = "駐車側邊遮陽棚套件",
                NameEn = "Deployable Side Awning",
                EffectCn = "驻车展开车侧防雨帆布棚 · 站棚下遮雨不淋湿",
                EffectTw = "駐車展開車側防雨帆布棚 · 站棚下遮雨不淋濕",
                EffectEn = "Side rain canopy — sheltered from rain underneath when parked",
                Recipe = new[]
                {
                    Mat(59, 4, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
                    Mat(34, 6, "xiyue.industry.chem.aramid_fiber", 3, "塑料 / 芳纶纤维", "塑膠 / 芳綸纖維", "Plastic / Aramid Fiber"),
                    Mat(35, 2, null, 2, "弹簧", "彈簧", "Spring"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.RoofRailings,
                AttrId = 889945,
                NameCn = "车顶战术护栏与攀爬尾梯",
                NameTw = "車頂戰術護欄與攀爬尾梯",
                NameEn = "Roof Tactical Railings & Ladder",
                EffectCn = "车顶站立获得 -35% 战术掩体减伤 · 外观护栏可见",
                EffectTw = "車頂站立獲得 -35% 戰術掩體減傷 · 外觀護欄可見",
                EffectEn = "-35% incoming damage cover on roof deck · visible guardrails",
                Recipe = new[]
                {
                    Mat(59, 6, "xiyue.industry.ingot.duralumin", 3, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
                    Mat(8, 6, null, 6, "铁块", "鐵塊", "Iron"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.RoofTurret,
                AttrId = 889947,
                NameCn = "车顶可操控重机枪塔",
                NameTw = "車頂可操控重機槍塔",
                NameEn = "Roof Manned Heavy Turret",
                EffectCn = "轻 5.56/7.62 · 重 +.50BMG ([C]切弹种) · 吃枪械技能 · 车仓供弹收壳",
                EffectTw = "輕 5.56/7.62 · 重 +.50BMG ([C]切彈種) · 吃槍械技能 · 車倉供彈收殼",
                EffectEn = "360 turret (5.56/7.62/.50BMG [C]) · Gun perks · Auto feed & recover",
                Recipe = new[]
                {
                    Mat(66, 8, "xiyue.industry.part.composite_armor_plate", 5, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
                    Mat(59, 8, "xiyue.industry.ingot.spring_steel", 4, "金属板材 / 特种弹簧钢锭", "金屬板材 / 特種彈簧鋼錠", "Metal Sheet / Spring Steel"),
                    Mat(61, 6, "xiyue.industry.part.precision_gearbox", 3, "机械元件 / 精密齿轮组", "機械元件 / 精密齒輪組", "Mechanical Part / Gearbox"),
                    Mat(29, 4, "xiyue.industry.part.pcb_board", 2, "精密零件 / 军规PCB基板", "精密零件 / 軍規PCB基板", "Precision Part / PCB Board"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.ArcFurnace,
                AttrId = 889948,
                NameCn = "车载高频电弧熔炉",
                NameTw = "車載高頻電弧熔爐",
                NameEn = "Onboard High-Freq Arc Furnace",
                EffectCn = "后台自动烧矿 · 支持 4 档功率升级 (1x~10x · 100~280W) · 全原版配方",
                EffectTw = "後台自動燒礦 · 支援 4 檔功率升級 (1x~10x · 100~280W) · 全原版配方",
                EffectEn = "Auto-smelter · 4 power tiers (1x-10x · 100-280W) · All vanilla recipes",
                Recipe = new[]
                {
                    Mat(66, 6, "xiyue.industry.part.composite_armor_plate", 4, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
                    Mat(1061, 3, "xiyue.industry.part.hv_cable", 4, "电击组件 / 高导电缆", "電擊組件 / 高導電纜", "Shock Module / HV Cable"),
                    Mat(29, 4, "xiyue.industry.part.pcb_board", 2, "精密零件 / 军规PCB基板", "精密零件 / 軍規PCB基板", "Precision Part / PCB Board"),
                    Mat(59, 6, "xiyue.industry.ingot.tungsten", 3, "金属板材 / 工业钨锭", "金屬板材 / 工業鎢錠", "Metal Sheet / Tungsten Ingot"),
                },
            },
            new RvUpgradeDef
            {
                Slot = RvUpgradeSlot.SmartTerminal,
                AttrId = 889949,
                NameCn = "车载智能仓储终端模块",
                NameTw = "車載智能倉儲終端模組",
                NameEn = "Onboard AE Smart Terminal Module",
                EffectCn = "车载仓储终端 · 野外离线全车统筹 / 基地自动并网 · 车内按 [Y] 呼出",
                EffectTw = "車載倉儲終端 · 野外離線全車統籌 / 基地自動併網 · 車內按 [Y] 呼出",
                EffectEn = "AE Storage link · Offline RV LAN / Auto Base Grid · Press [Y] inside",
                Recipe = new[]
                {
                    Mat(1074, 1, null, 1, "笔记本电脑", "筆記型電腦", "Laptop"),
                    Mat(61, 4, "xiyue.industry.part.pcb_board", 2, "机械元件 / 军规PCB基板", "機械元件 / 軍規PCB基板", "Mech Part / PCB Board"),
                    Mat(29, 4, "xiyue.industry.part.silicon_wafer", 2, "精密零件 / 高纯硅晶圆", "精密零件 / 高純矽晶圓", "Precision Part / Silicon Wafer"),
                    Mat(13, 6, "xiyue.industry.part.hv_cable", 2, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
                },
            },
        };

        internal static float GetArcFurnaceSpeedMultiplier(int tier)
        {
            switch (Mathf.Clamp(tier, 0, 3))
            {
                case 1: return 2.5f;
                case 2: return 5.0f;
                case 3: return 10.0f;
                default: return 1.0f;
            }
        }

        internal static float GetArcFurnaceRatedWatts(int tier)
        {
            switch (Mathf.Clamp(tier, 0, 3))
            {
                case 1: return 160f;
                case 2: return 220f;
                case 3: return 280f;
                default: return 100f;
            }
        }

        internal static RvIngredientSpec[] GetArcFurnaceTierUpgradeSpecs(int targetTier)
        {
            switch (Mathf.Clamp(targetTier, 1, 3))
            {
                case 1:
                    return new[]
                    {
                        Mat(59, 6, "xiyue.industry.ingot.tungsten", 3, "金属板材 / 工业钨锭", "金屬板材 / 工業鎢錠", "Metal Sheet / Tungsten Ingot"),
                        Mat(13, 6, "xiyue.industry.part.hv_cable", 3, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
                        Mat(29, 2, "xiyue.industry.part.pcb_board", 1, "精密零件 / 军规PCB基板", "精密零件 / 軍規PCB基板", "Precision Part / PCB Board"),
                    };
                case 2:
                    return new[]
                    {
                        Mat(66, 6, "xiyue.industry.part.composite_armor_plate", 3, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
                        Mat(1061, 2, "xiyue.industry.part.hv_cable", 4, "电击组件 / 高导电缆", "電擊組件 / 高導電纜", "Shock Module / HV Cable"),
                        Mat(29, 4, "xiyue.industry.part.pcb_board", 2, "精密零件 / 军规PCB基板", "精密零件 / 軍規PCB基板", "Precision Part / PCB Board"),
                    };
                default:
                    return new[]
                    {
                        Mat(66, 10, "xiyue.industry.part.composite_armor_plate", 5, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
                        Mat(59, 8, "xiyue.industry.ingot.tungsten_carbide", 4, "金属板材 / 碳化钨锭", "金屬板材 / 碳化鎢錠", "Metal Sheet / Tungsten Carbide"),
                        Mat(1061, 4, "xiyue.industry.part.pcb_board", 4, "电击组件 / 军规PCB基板", "電擊組件 / 軍規PCB基板", "Shock Module / PCB Board"),
                        Mat(29, 6, "xiyue.industry.part.silicon_wafer", 3, "精密零件 / 单晶硅晶圆", "精密零件 / 單晶矽晶圓", "Precision Part / Silicon Wafer"),
                    };
            }
        }

        internal static RvUpgradeDef GetUpgradeDef(RvUpgradeSlot slot)
        {
            for (int i = 0; i < Upgrades.Length; i++)
            {
                if (Upgrades[i].Slot == slot) return Upgrades[i];
            }
            return null;
        }

        internal static void EnsureSpritesLoaded(string modDir)
        {
            if (_spritesLoaded) return;
            _spritesLoaded = true;
            try
            {
                string spDir = string.IsNullOrEmpty(modDir) ? "" : Path.Combine(modDir, "assets", "sprites");
                RemoteItemSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_remote_item.png"), 48f);
                WallTerminalSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_wall_terminal.png"), 32f);

                LightExteriorSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_exterior.png"), 32f);
                LightCutawaySprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_cutaway.png"), 32f);
                LightParkedBaseSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_parked_base.png"), 32f) ?? LightCutawaySprite;
                LightParkedFrontWallSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_parked_frontwall.png"), 32f);
                LightParkedRoofSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_parked_roof.png"), 32f) ?? LightExteriorSprite;
                LightDoorClosedSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_door_closed.png"), 32f);
                LightDoorOpenSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_door_open.png"), 32f);
                LightAwningCanopySprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_awning_canopy.png"), 32f);

                HeavyExteriorSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_exterior.png"), 32f);
                HeavyCutawaySprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_expanded_cutaway.png"), 32f);
                HeavyParkedBaseSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_parked_base.png"), 32f) ?? HeavyCutawaySprite;
                HeavyParkedFrontWallSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_parked_frontwall.png"), 32f);
                HeavyParkedRoofSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_parked_roof.png"), 32f) ?? HeavyExteriorSprite;
                HeavyDoorClosedSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_door_closed.png"), 32f);
                HeavyDoorOpenSprite = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_door_open.png"), 32f);

                LightHorizSet = new RvDirectionalSpriteSet
                {
                    Base = LightParkedBaseSprite,
                    FrontWall = LightParkedFrontWallSprite,
                    Roof = LightParkedRoofSprite,
                    DoorClosed = LightDoorClosedSprite,
                    DoorOpen = LightDoorOpenSprite,
                    Awning = LightAwningCanopySprite,
                    RoofSolar = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_roof_solar.png"), 32f),
                    RoofRailBack = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_roof_rail_back.png"), 32f),
                    RoofRailFront = LoadSpriteFromDisk(Path.Combine(spDir, "rv_light_roof_rail_front.png"), 32f),
                };
                LightNorthSet = LoadVerticalSet(spDir, "rv_light_n");
                LightSouthSet = LoadVerticalSet(spDir, "rv_light_s");

                HeavyHorizSet = new RvDirectionalSpriteSet
                {
                    Base = HeavyParkedBaseSprite,
                    FrontWall = HeavyParkedFrontWallSprite,
                    Roof = HeavyParkedRoofSprite,
                    DoorClosed = HeavyDoorClosedSprite,
                    DoorOpen = HeavyDoorOpenSprite,
                    Awning = null,
                    RoofSolar = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_roof_solar.png"), 32f),
                    RoofRailBack = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_roof_rail_back.png"), 32f),
                    RoofRailFront = LoadSpriteFromDisk(Path.Combine(spDir, "rv_heavy_roof_rail_front.png"), 32f),
                };
                HeavyNorthSet = LoadVerticalSet(spDir, "rv_heavy_n", loadAwning: false);
                HeavySouthSet = LoadVerticalSet(spDir, "rv_heavy_s", loadAwning: false);

                AssemblyPadSprite = BuildAssemblyPadIconSprite();
                LoadBunkBedSprites(spDir);
                LoadAllUniversalFurnitureSprites(spDir);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("加载房车像素贴图失败: " + ex.Message);
            }
        }

        private static void LoadAllUniversalFurnitureSprites(string spDir)
        {
            (int id, string stem, float pivotY)[] defs =
            {
                (FURN_FOLDING_BED_ID,       "furn_folding_bed",       0.5f),
                (FURN_DINETTE_SOFABED_ID,   "furn_dinette_sofabed",   0.5f),
                (FURN_MINI_KITCHENETTE_ID,  "furn_mini_kitchenette",  0.5f),
                (FURN_MINI_FRIDGE_ID,       "furn_mini_fridge",       0.5f),
                (FURN_WATER_PURIFIER_ID,    "furn_water_purifier",    0.5f),
                (FURN_WOVEN_RUG_ID,         "furn_woven_rug",         0.5f),
                (FURN_SUCCULENT_POT_ID,     "furn_succulent_pot",     0.5f),
                (FURN_WALL_LOCKER_ID,       "furn_wall_locker",       0.5f),
                (FURN_GUN_CABINET_ID,       "furn_gun_cabinet",       26f / 96f),
                (FURN_FOLDING_WORKBENCH_ID, "furn_folding_workbench", 0.5f),
                (FURN_INVERTER_CABINET_ID,  "furn_inverter_cabinet",  0.5f),
                (FURN_MINI_HVAC_ID,         "furn_mini_hvac",         0.5f),
                (FURN_AMBER_SCONCE_ID,      "furn_amber_sconce",      0.5f),
                (FURN_ROOF_SANDBAG_ID,      "furn_roof_sandbag",      0.5f),
                (FURN_ROOF_SEARCHLIGHT_ID,  "furn_roof_searchlight",  0.5f),
                (FURN_NORDIC_RUG_ID,          "furn_nordic_rug",          0.5f),
                (FURN_PERSIAN_RUG_ID,         "furn_persian_rug",         0.5f),
                (FURN_ROUND_JUTE_RUG_ID,      "furn_round_jute_rug",      0.5f),
                (FURN_CORRIDOR_RUNNER_RUG_ID, "furn_corridor_runner_rug", 0.5f),
                (FURN_PLUSH_FUR_RUG_ID,       "furn_plush_fur_rug",       0.5f),
            };
            string[] suffix = { "_s.png", "_n.png", "_e.png", "_w.png" };

            for (int i = 0; i < defs.Length; i++)
            {
                int id = defs[i].id;
                string stem = defs[i].stem;
                float pv = defs[i].pivotY;
                var dirArr = new Sprite[4];
                for (int d = 0; d < 4; d++)
                {
                    string path = Path.Combine(spDir, stem + suffix[d]);
                    if (!File.Exists(path))
                    {
                        ZedRVPlugin.LogWarn("缺少家具贴图文件: " + path);
                        continue;
                    }
                    try
                    {
                        byte[] bytes = File.ReadAllBytes(path);
                        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        tex.hideFlags = HideFlags.HideAndDontSave;
                        tex.filterMode = FilterMode.Point;
                        tex.wrapMode = TextureWrapMode.Clamp;
                        if (!ImageConversion.LoadImage(tex, bytes, false)) continue;
                        var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, pv), 32f);
                        sp.hideFlags = HideFlags.HideAndDontSave;
                        dirArr[d] = sp;
                    }
                    catch { }
                }
                FurnitureDirSprites[id] = dirArr;
                if (dirArr[0] != null)
                {
                    FurnitureIconSprites[id] = BuildSquareIconSprite(dirArr[0], 64);
                }
            }

            RegisterTintedFurnitureSprites(FURN_FOLDING_WORKBENCH_ID, FURN_ADV_WORKBENCH_ID, new Color(0.74f, 0.90f, 1.12f, 1f));
            RegisterTintedFurnitureSprites(FURN_MINI_KITCHENETTE_ID, FURN_ADV_KITCHEN_ID, new Color(0.76f, 1.10f, 0.88f, 1f));
        }

        private static void RegisterTintedFurnitureSprites(int srcId, int dstId, Color tint)
        {
            if (FurnitureDirSprites.ContainsKey(dstId)) return;
            if (!FurnitureDirSprites.TryGetValue(srcId, out var srcArr) || srcArr == null) return;
            var dstArr = new Sprite[4];
            for (int d = 0; d < 4; d++)
            {
                dstArr[d] = BuildTintedVariantSprite(srcArr[d], tint);
            }
            FurnitureDirSprites[dstId] = dstArr;
            if (dstArr[0] != null)
                FurnitureIconSprites[dstId] = BuildSquareIconSprite(dstArr[0], 64);
        }

        private static Sprite BuildTintedVariantSprite(Sprite src, Color tint)
        {
            if (src == null || src.texture == null) return src;
            try
            {
                var st = src.texture;
                var px = st.GetPixels32();
                for (int i = 0; i < px.Length; i++)
                {
                    if (px[i].a == 0) continue;
                    int r = Mathf.Clamp(Mathf.RoundToInt(px[i].r * tint.r), 0, 255);
                    int g = Mathf.Clamp(Mathf.RoundToInt(px[i].g * tint.g), 0, 255);
                    int b = Mathf.Clamp(Mathf.RoundToInt(px[i].b * tint.b), 0, 255);
                    px[i] = new Color32((byte)r, (byte)g, (byte)b, px[i].a);
                }
                var tex = new Texture2D(st.width, st.height, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.SetPixels32(px);
                tex.Apply(false, false);
                Vector2 normPivot = new Vector2(
                    st.width > 0 ? src.pivot.x / st.width : 0.5f,
                    st.height > 0 ? src.pivot.y / st.height : 0.5f);
                var sp = Sprite.Create(tex, new Rect(0f, 0f, st.width, st.height), normPivot, src.pixelsPerUnit > 0f ? src.pixelsPerUnit : 32f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                return sp;
            }
            catch { return src; }
        }

        private static Sprite BuildSquareIconSprite(Sprite src, int targetSize)
        {
            if (src == null || src.texture == null) return src;
            var t = src.texture;
            if (t.width == targetSize && t.height == targetSize) return src;
            try
            {
                if (t.width == 64 && t.height == 96)
                {
                    // Center vertical tall cabinet nicely into 64x64 build menu icon
                    var srcPx = t.GetPixels32();
                    var dst = new Color32[64 * 64];
                    var clr = new Color32(0, 0, 0, 0);
                    for (int i = 0; i < dst.Length; i++) dst[i] = clr;
                    for (int py = 16; py < 80; py++)
                    {
                        int dstPy = py - 16;
                        int srcRow = (95 - py) * 64;
                        int dstRow = (63 - dstPy) * 64;
                        for (int px = 0; px < 64; px++) dst[dstRow + px] = srcPx[srcRow + px];
                    }
                    dst[63 * 64 + 0] = clr; dst[63 * 64 + 1] = clr;
                    dst[62 * 64 + 0] = clr; dst[62 * 64 + 1] = clr;
                    var iconTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                    iconTex.hideFlags = HideFlags.HideAndDontSave;
                    iconTex.filterMode = FilterMode.Point;
                    iconTex.wrapMode = TextureWrapMode.Clamp;
                    iconTex.SetPixels32(dst);
                    iconTex.Apply(false, false);
                    var sp = Sprite.Create(iconTex, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 32f);
                    sp.hideFlags = HideFlags.HideAndDontSave;
                    return sp;
                }
            }
            catch { }
            return src;
        }

        private static void LoadBunkBedSprites(string spDir)
        {
            string[] names =
            {
                "furn_compact_bunk_s.png",
                "furn_compact_bunk_n.png",
                "furn_compact_bunk_e.png",
                "furn_compact_bunk_w.png",
            };

            for (int dir = 0; dir < 4; dir++)
            {
                string path = Path.Combine(spDir, names[dir]);
                if (!File.Exists(path))
                {
                    ZedRVPlugin.LogWarn("缺少双层上下铺贴图: " + path);
                    continue;
                }
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.filterMode = FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                if (!ImageConversion.LoadImage(tex, bytes, false)) continue;

                int w = tex.width;
                int h = tex.height;
                float pivotY = h > 0 ? (16f / h) : (16f / 96f);
                var sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, pivotY), 32f);
                sp.hideFlags = HideFlags.HideAndDontSave;
                BunkBedDirSprites[dir] = sp;

                var srcPx = tex.GetPixels32();
                BunkLowerCoverSprites[dir] = BuildBunkCoverSlice(srcPx, w, h, dir, isUpper: false, pivotY);
                BunkUpperCoverSprites[dir] = BuildBunkCoverSlice(srcPx, w, h, dir, isUpper: true, pivotY);

                if (dir == 0)
                    BunkBedIconSprite = BuildBunkIconSprite(srcPx, w, h);
            }
        }

        private static Sprite BuildBunkIconSprite(Color32[] srcPx, int w, int h)
        {
            const int iw = 64, ih = 64;
            var dst = new Color32[iw * ih];
            var clr = new Color32(0, 0, 0, 0);
            for (int i = 0; i < dst.Length; i++) dst[i] = clr;

            // Source furn_compact_bunk_s content occupies py=34..95 (62px tall); center vertically in 64x64
            for (int py = 32; py < h; py++)
            {
                int dstPy = py - 32;
                if (dstPy < 0 || dstPy >= ih) continue;
                int srcRow = (h - 1 - py) * w;
                int dstRow = (ih - 1 - dstPy) * iw;
                for (int px = 0; px < Math.Min(w, iw); px++)
                {
                    var c = srcPx[srcRow + px];
                    if (c.a != 0) c.a = 255;
                    dst[dstRow + px] = c;
                }
            }
            dst[(ih - 1) * iw + 0] = clr;
            dst[(ih - 1) * iw + 1] = clr;
            dst[(ih - 2) * iw + 0] = clr;
            dst[(ih - 2) * iw + 1] = clr;

            var tex = new Texture2D(iw, ih, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(dst);
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, iw, ih), new Vector2(0.5f, 0.5f), 32f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static Sprite BuildBunkCoverSlice(Color32[] srcPx, int w, int h, int dir, bool isUpper, float pivotY)
        {
            var dst = new Color32[w * h];
            var clr = new Color32(0, 0, 0, 0);
            for (int py = 0; py < h; py++)
            {
                int row = (h - 1 - py) * w;
                for (int px = 0; px < w; px++)
                {
                    var c = srcPx[row + px];
                    if (c.a == 0)
                    {
                        dst[row + px] = clr;
                        continue;
                    }

                    bool keep = false;
                    if (dir == 0 || dir == 1)
                    {
                        if (isUpper)
                        {
                            bool inHead = (dir == 0)
                                ? (px >= 6 && px <= 24 && py <= 55)
                                : (px >= 39 && px <= 57 && py <= 55);
                            if (py >= 36 && py <= 62 && !inHead)
                                keep = true;
                        }
                        else
                        {
                            bool inHead = (dir == 0)
                                ? (px >= 6 && px <= 24 && py >= 65 && py <= 84)
                                : (px >= 39 && px <= 57 && py >= 65 && py <= 84);
                            if (py <= 64 || (py >= 65 && py <= 92 && !inHead))
                                keep = true;
                        }
                    }
                    else
                    {
                        if (isUpper)
                        {
                            if (py >= 32 && py <= 54)
                                keep = true;
                        }
                        else
                        {
                            bool inHead = (px >= 19 && px <= 44 && py >= 55 && py <= 64);
                            if (py <= 54 || (py >= 55 && py <= 93 && !inHead))
                                keep = true;
                        }
                    }

                    if (keep)
                    {
                        c.a = 255;
                        dst[row + px] = c;
                    }
                    else
                    {
                        dst[row + px] = clr;
                    }
                }
            }
            dst[(h - 1) * w + 0] = clr;
            dst[(h - 1) * w + 1] = clr;
            dst[(h - 2) * w + 0] = clr;
            dst[(h - 2) * w + 1] = clr;

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(dst);
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, pivotY), 32f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static RvDirectionalSpriteSet LoadVerticalSet(string spDir, string prefix, bool loadAwning = true)
        {
            return new RvDirectionalSpriteSet
            {
                Base = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_base.png"), 32f),
                FrontWall = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_frontwall.png"), 32f),
                Roof = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_roof.png"), 32f),
                DoorClosed = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_door_closed.png"), 32f),
                DoorOpen = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_door_open.png"), 32f),
                Awning = loadAwning ? LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_awning.png"), 32f) : null,
                RoofSolar = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_roof_solar.png"), 32f),
                RoofRailBack = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_roof_rail_back.png"), 32f),
                RoofRailFront = LoadSpriteFromDisk(Path.Combine(spDir, prefix + "_roof_rail_front.png"), 32f),
            };
        }

        internal static RvDirectionalSpriteSet GetSpriteSet(RvKind kind, RvFacing facing)
        {
            if (kind == RvKind.HeavyExpandable)
            {
                if (facing == RvFacing.North) return HeavyNorthSet ?? HeavyHorizSet;
                if (facing == RvFacing.South) return HeavySouthSet ?? HeavyHorizSet;
                return HeavyHorizSet;
            }
            if (facing == RvFacing.North) return LightNorthSet ?? LightHorizSet;
            if (facing == RvFacing.South) return LightSouthSet ?? LightHorizSet;
            return LightHorizSet;
        }

        internal static RvDirectionalSpriteSet GetPaintedSpriteSet(RvKind kind, RvFacing facing, string paintId)
        {
            var baseSet = GetSpriteSet(kind, facing);
            string norm = RvPaintThemes.NormalizeId(paintId);
            if (baseSet == null || string.Equals(norm, "default", StringComparison.Ordinal))
                return baseSet;

            int orientBucket = (facing == RvFacing.North) ? 1 : ((facing == RvFacing.South) ? 2 : 0);
            string key = $"{(int)kind}:{orientBucket}:{norm}";
            if (_paintedSetCache.TryGetValue(key, out var cached) && cached != null && cached.Base != null)
                return cached;

            var theme = RvPaintThemes.GetById(norm);
            var painted = new RvDirectionalSpriteSet
            {
                Base = RvPaintThemes.BuildPaintedSprite(baseSet.Base, kind, facing, RvSpriteRole.Base, theme),
                FrontWall = RvPaintThemes.BuildPaintedSprite(baseSet.FrontWall, kind, facing, RvSpriteRole.FrontWall, theme),
                Roof = RvPaintThemes.BuildPaintedSprite(baseSet.Roof, kind, facing, RvSpriteRole.Roof, theme),
                DoorClosed = RvPaintThemes.BuildPaintedSprite(baseSet.DoorClosed, kind, facing, RvSpriteRole.Door, theme),
                DoorOpen = RvPaintThemes.BuildPaintedSprite(baseSet.DoorOpen, kind, facing, RvSpriteRole.Door, theme),
                Awning = RvPaintThemes.BuildPaintedSprite(baseSet.Awning, kind, facing, RvSpriteRole.Awning, theme),
                RoofSolar = baseSet.RoofSolar,
                RoofRailBack = baseSet.RoofRailBack,
                RoofRailFront = baseSet.RoofRailFront,
            };
            _paintedSetCache[key] = painted;
            return painted;
        }

        private static readonly HashSet<IntPtr> _migratedRemoteInvPtrs = new HashSet<IntPtr>();

        internal static void ResetSession()
        {
            RemoteItemRegistered = false;
            _migratedRemoteInvPtrs.Clear();
        }

        internal static void RefreshRemoteLocalization()
        {
            try
            {
                var im = ItemManager.instance;
                if (im?.itemAttrDic == null) return;
                if (im.itemAttrDic.TryGetValue(REMOTE_ITEM_ID, out var attr) && attr != null)
                {
                    string remNm = GetRemoteName();
                    string remDesc = GetRemoteDesc();
                    attr.itemName = remNm;
                    attr.itemName_Runtime = remNm;
                    attr.modLocaleName = remNm;
                    attr.itemDescription = remDesc;
                    attr.itemDescription_WithLanguage = remDesc;
                    attr.modLocaleDescription = remDesc;
                    attr.itemSize = new Vector2Int(1, 2);
                    attr.runtimeItemDescription = null;
                    attr.cachedDescLang = null;
                    try { attr.InvalidateDescriptionCache(); } catch { }
                    if (RemoteItemSprite != null)
                    {
                        try
                        {
                            ModSpriteRegistry.Register(REMOTE_ITEM_ID, "Main", RemoteItemSprite);
                            ModSpriteRegistry.RegisterPPU(REMOTE_ITEM_ID, 48);
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        internal static void EnsureRemoteItemRegistered()
        {
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;
            if (RemoteItemRegistered && im.itemAttrDic.ContainsKey(REMOTE_ITEM_ID)) return;

            try
            {
                ItemAttr cloneBase = null;
                if (im.itemAttrDic.TryGetValue(REMOTE_ITEM_ID, out var existing) && existing != null)
                {
                    cloneBase = existing;
                }
                else
                {
                    foreach (var kv in im.itemAttrDic)
                    {
                        if (kv.Value != null && kv.Value.itemType == ItemType.Material)
                        {
                            cloneBase = kv.Value;
                            break;
                        }
                    }
                    if (cloneBase == null)
                    {
                        foreach (var kv in im.itemAttrDic)
                        {
                            if (kv.Value != null) { cloneBase = kv.Value; break; }
                        }
                    }
                }
                if (cloneBase == null) return;

                ItemAttr attr = existing ?? UnityEngine.Object.Instantiate<ItemAttr>(cloneBase);
                attr.hideFlags = HideFlags.HideAndDontSave;
                attr.modGuid = ZedRVPlugin.MOD_GUID;
                attr.itemId = REMOTE_ITEM_ID;
                attr.isMissingMod = false;
                attr.hiddenItem = false;
                attr.generateItemInRoom = false;
                attr.generateItemInField = false;
                attr.generateItemInCoastFloat = 0f;
                attr.unlockByDefault = true;
                attr.itemType = ItemType.Material;
                attr.itemSize = new Vector2Int(1, 2);
                attr.stackNumber = 1;
                attr.maxGenerationNumber = 1;
                attr.weight = 0.25f;
                attr.itemPrice = 240f;
                attr.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                attr.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                attr.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                attr.meltItems = null;
                attr.recipeDataAry = null;
                string remNm = GetRemoteName();
                string remDesc = GetRemoteDesc();
                attr.itemName = remNm;
                attr.itemName_Runtime = remNm;
                attr.modLocaleName = remNm;
                attr.itemDescription = remDesc;
                attr.itemDescription_WithLanguage = remDesc;
                attr.modLocaleDescription = remDesc;
                attr.runtimeItemDescription = null;
                attr.cachedDescLang = null;
                try { attr.InvalidateDescriptionCache(); } catch { }
                try { attr.InitItemAttr(); } catch { }

                im.itemAttrDic[REMOTE_ITEM_ID] = attr;
                AddUniqueAttr(im.materialList, attr);
                AddUniqueAttr(im.itemList, attr);

                if (RemoteItemSprite != null)
                {
                    try
                    {
                        ModSpriteRegistry.Register(REMOTE_ITEM_ID, "Main", RemoteItemSprite);
                        ModSpriteRegistry.RegisterPPU(REMOTE_ITEM_ID, 48);
                    }
                    catch { }
                }

                // Register craftable hand/workbench recipe: Precision Part x2 + Scrap/Wire x1
                int idA = ResolveFirstValidItemId(im, 29, 61, 8, 59);
                int idB = ResolveFirstValidItemId(im, 14, 15, 13, 0);
                var r = new RecipeData();
                r.itemId = REMOTE_ITEM_ID;
                r.outputItemNumber = 1;
                r.toolType = ToolType.None;
                r.craftPlatform = CraftPlatform.byhand;
                r.craftAudioClipType = RecipeData.CraftAudioClipType.metalClip;
                r.craftTime = 5.0f / 1440f;
                r.fatigueCost = 1.0f;
                r.iqReqiared = 0f;
                r.craftReqiared = 0f;
                r.craftDifficultyLevel = 1;
                r.sortPriority = 0;
                r.outputBodyPartIndex = -1;
                r.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                if (idA >= 0)
                {
                    var ri = new RecipeItemData();
                    ri.itemId = idA;
                    ri.itemNumber = 2f;
                    r.recipeItems.Add(ri);
                }
                if (idB >= 0 && idB != idA)
                {
                    var ri = new RecipeItemData();
                    ri.itemId = idB;
                    ri.itemNumber = 1f;
                    r.recipeItems.Add(ri);
                }

                var rArr = new Il2CppReferenceArray<RecipeData>(1);
                rArr[0] = r;
                attr.recipeDataAry = rArr;
                if (im.allRecipeList != null)
                {
                    bool hasR = false;
                    for (int i = 0; i < im.allRecipeList.Count; i++)
                    {
                        var er = im.allRecipeList[i];
                        if (er != null && er.itemId == REMOTE_ITEM_ID) { hasR = true; break; }
                    }
                    if (!hasR) im.allRecipeList.Add(r);
                }

                RemoteItemRegistered = true;
                ZedRVPlugin.LogInfo("已注册实体道具与制作配方: 房车智能遥控器 (889906)");
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("注册房车遥控器道具异常: " + ex.Message);
            }
        }

        private static void AddUniqueAttr(Il2CppSystem.Collections.Generic.List<ItemAttr> list, ItemAttr attr)
        {
            if (list == null || attr == null) return;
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

        private static int ResolveFirstValidItemId(ItemManager im, params int[] cands)
        {
            if (im == null || cands == null) return -1;
            for (int i = 0; i < cands.Length; i++)
            {
                if (cands[i] >= 0 && im.FindItemAttrById(cands[i]) != null) return cands[i];
            }
            return -1;
        }

        internal static bool PlayerHasRemoteItem(HumanCharacterController player)
        {
            if (player == null || player.characterData == null) return false;
            var cd = player.characterData;
            var visited = new HashSet<IntPtr>();
            bool Scan(InventoryData inv, int depth)
            {
                if (inv == null || inv.itemList == null || depth > 2) return false;
                if (!visited.Add(inv.Pointer)) return false;
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0) continue;
                    if (it.itemId == REMOTE_ITEM_ID && it.itemNumberFloat > 0.001f) return true;
                    if (it.inventoryData != null && depth < 2 && Scan(it.inventoryData, depth + 1)) return true;
                }
                return false;
            }
            if (Scan(cd.inventoryData, 0)) return true;
            try
            {
                var carried = cd.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++)
                        if (Scan(carried[i], 0)) return true;
                }
            }
            catch { }
            return false;
        }

        internal static bool InventoryContainsRemote(InventoryData inv)
        {
            if (inv == null || inv.itemList == null) return false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && it.itemId == REMOTE_ITEM_ID && it.itemNumberFloat > 0.001f) return true;
            }
            return false;
        }

        internal static bool TryGiveRemoteToPlayerOrTrunk(HumanCharacterController player, BasicVehicle vehicle, out string whereMsg)
        {
            whereMsg = "";
            EnsureRemoteItemRegistered();
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (gc == null || im == null) return false;

            var attr = im.FindItemAttrById(REMOTE_ITEM_ID);
            if (attr == null) return false;

            ItemData item = null;
            try { item = im.GetRandomDataByAttr(attr, false, false); } catch { item = null; }
            if (item == null) item = new ItemData();
            item.itemId = REMOTE_ITEM_ID;
            item.itemNumberFloat = 1f;
            item.durability = 100f;

            if (player != null)
            {
                try
                {
                    if (gc.AddItemToPlayer(item, true))
                    {
                        whereMsg = RvL10n.L(
                            "已将【房车智能遥控器】放入你的随身背包（可拖到快捷栏使用，或随时按 [F7] 打开）！",
                            "已將【房車智慧遙控器】放入你的隨身背包（可拖到快捷欄使用，或隨時按 [F7] 開啟）！",
                            "Added [RV Smart Remote] to your inventory (assign to hotbar or press [F7] anytime)!");
                        return true;
                    }
                }
                catch { }
            }
            if (vehicle?.vehicleData?.inventoryData != null)
            {
                try
                {
                    vehicle.vehicleData.inventoryData.AddItem(item, false);
                    if (InventoryContainsRemote(vehicle.vehicleData.inventoryData))
                    {
                        vehicle.vehicleData.inventoryData.SetOccupyDataDirty();
                        whereMsg = RvL10n.L(
                            "随身背包已满，已将【房车智能遥控器】放入房车外部货舱/后备箱！",
                            "隨身背包已滿，已將【房車智慧遙控器】放入房車外部貨艙/後車廂！",
                            "Inventory full — placed [RV Smart Remote] inside the RV trunk/cargo bay!");
                        return true;
                    }
                }
                catch { }
            }
            if (player != null)
            {
                try
                {
                    sbyte z = player.characterData != null ? player.characterData.zLevel : (sbyte)0;
                    gc.DropItem(item, player.transform.position, 0f, 0f, false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(z), 0);
                    whereMsg = RvL10n.L(
                        "背包与货舱已满，【房车智能遥控器】已掉落在脚边地面！",
                        "背包與貨艙已滿，【房車智慧遙控器】已掉落在腳邊地面！",
                        "Inventory & trunk full — dropped [RV Smart Remote] at your feet!");
                    return true;
                }
                catch { }
            }
            return false;
        }

        private static Sprite LoadSpriteFromDisk(string path, float ppu)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                ZedRVPlugin.LogWarn("缺少房车贴图文件: " + path);
                return null;
            }
            byte[] bytes = File.ReadAllBytes(path);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            if (!ImageConversion.LoadImage(tex, bytes, false)) return null;
            var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static Sprite BuildAssemblyPadIconSprite()
        {
            const int w = 64, h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            var px = new Color32[w * h];
            var clear = new Color32(0, 0, 0, 0);
            var slabDark = new Color32(34, 36, 40, 255);
            var slabMid = new Color32(56, 58, 64, 255);
            var gantry = new Color32(82, 86, 94, 255);
            var gantryHi = new Color32(118, 122, 130, 255);
            var amber = new Color32(217, 128, 41, 255);
            var outline = new Color32(19, 19, 20, 255);

            for (int i = 0; i < px.Length; i++) px[i] = clear;

            void FillRect(int x0, int y0, int x1, int y1, Color32 c)
            {
                for (int y = Math.Max(0, y0); y <= Math.Min(h - 1, y1); y++)
                    for (int x = Math.Max(0, x0); x <= Math.Min(w - 1, x1); x++)
                        px[y * w + x] = c;
            }

            // Base concrete/steel pad with black-amber hazard trim
            FillRect(6, 6, 57, 22, outline);
            FillRect(7, 7, 56, 21, slabDark);
            FillRect(9, 12, 54, 19, slabMid);
            for (int x = 8; x <= 55; x++)
            {
                if (((x / 4) % 2) == 0) px[8 * w + x] = amber;
                if (((x / 4) % 2) == 0) px[9 * w + x] = amber;
            }
            // Left & right heavy gantry pillars
            FillRect(10, 18, 16, 52, outline);
            FillRect(11, 19, 15, 51, gantry);
            FillRect(12, 20, 13, 50, gantryHi);
            FillRect(47, 18, 53, 52, outline);
            FillRect(48, 19, 52, 51, gantry);
            FillRect(49, 20, 50, 50, gantryHi);
            // Overhead crane beam + amber beacon
            FillRect(8, 48, 55, 56, outline);
            FillRect(9, 49, 54, 55, gantry);
            FillRect(10, 53, 53, 54, gantryHi);
            FillRect(26, 44, 37, 51, amber);
            FillRect(29, 36, 34, 44, gantryHi);

            // Top-left 2x2 strictly transparent
            px[(h - 1) * w + 0] = clear;
            px[(h - 1) * w + 1] = clear;
            px[(h - 2) * w + 0] = clear;
            px[(h - 2) * w + 1] = clear;

            tex.SetPixels32(px);
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        internal sealed class RvParkedUpgradeOverlaySet
        {
            public Sprite Bullbar;
            public Sprite FrontSpikes;
            public Sprite CompositeArmor;
            public Sprite ShuttersOpen;
            public Sprite ShuttersClosed;
            public Sprite HeavyAwning;
        }

        private static readonly Dictionary<int, RvParkedUpgradeOverlaySet> _parkedOverlayCache = new Dictionary<int, RvParkedUpgradeOverlaySet>();

        internal static RvParkedUpgradeOverlaySet GetParkedUpgradeOverlays(RvKind kind, RvFacing facing)
        {
            // East/West share horizontal textures mirrored via SpriteRenderer.flipX
            RvFacing canon = (facing == RvFacing.North || facing == RvFacing.South) ? facing : RvFacing.East;
            int key = ((int)kind << 4) | (int)canon;
            if (_parkedOverlayCache.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var built = BuildParkedUpgradeOverlays(kind, canon);
            _parkedOverlayCache[key] = built;
            return built;
        }

        private static Color32[] NewClearBuffer(int w, int h)
        {
            var buf = new Color32[w * h];
            var clr = new Color32(0, 0, 0, 0);
            for (int i = 0; i < buf.Length; i++) buf[i] = clr;
            return buf;
        }

        private static void SetPxTopDown(Color32[] buf, int w, int h, int px, int py, Color32 c)
        {
            if (px < 0 || px >= w || py < 0 || py >= h) return;
            int texY = (h - 1) - py;
            buf[texY * w + px] = c;
        }

        private static void FillPxTopDown(Color32[] buf, int w, int h, int x0, int py0, int x1, int py1, Color32 c)
        {
            int a0 = Math.Max(0, Math.Min(x0, x1));
            int a1 = Math.Min(w - 1, Math.Max(x0, x1));
            int b0 = Math.Max(0, Math.Min(py0, py1));
            int b1 = Math.Min(h - 1, Math.Max(py0, py1));
            for (int py = b0; py <= b1; py++)
            {
                int row = ((h - 1) - py) * w;
                for (int px = a0; px <= a1; px++)
                    buf[row + px] = c;
            }
        }

        private static void DrawOutlinedBar(Color32[] buf, int w, int h, int x0, int py0, int x1, int py1, Color32 outline, Color32 fill, Color32 hi)
        {
            FillPxTopDown(buf, w, h, x0, py0, x1, py1, outline);
            if (x1 - x0 >= 2 && py1 - py0 >= 2)
            {
                FillPxTopDown(buf, w, h, x0 + 1, py0 + 1, x1 - 1, py1 - 1, fill);
                FillPxTopDown(buf, w, h, x0 + 1, py0 + 1, x1 - 1, py0 + 1, hi);
            }
        }

        private static void DrawArmorPlate(Color32[] buf, int w, int h, int x0, int py0, int x1, int py1, Color32 outline, Color32 dark, Color32 mid, Color32 hi, Color32 rivet, bool accentAmber)
        {
            FillPxTopDown(buf, w, h, x0, py0, x1, py1, outline);
            if (x1 - x0 < 3 || py1 - py0 < 3) return;
            FillPxTopDown(buf, w, h, x0 + 1, py0 + 1, x1 - 1, py1 - 1, mid);
            FillPxTopDown(buf, w, h, x0 + 1, py0 + 1, x1 - 1, py0 + 2, hi);
            FillPxTopDown(buf, w, h, x0 + 1, py1 - 2, x1 - 1, py1 - 1, dark);
            // Corner rivets
            SetPxTopDown(buf, w, h, x0 + 2, py0 + 2, rivet);
            SetPxTopDown(buf, w, h, x1 - 2, py0 + 2, rivet);
            SetPxTopDown(buf, w, h, x0 + 2, py1 - 2, rivet);
            SetPxTopDown(buf, w, h, x1 - 2, py1 - 2, rivet);
            if (accentAmber && (x1 - x0) >= 10)
            {
                var amber = new Color32(217, 128, 41, 255);
                FillPxTopDown(buf, w, h, x0 + 4, py1 - 3, x0 + 7, py1 - 3, amber);
            }
        }

        private static void DrawShutterPanel(Color32[] buf, int w, int h, int x0, int py0, int x1, int py1, bool closed, Color32 outline, Color32 slate, Color32 rib, Color32 gap)
        {
            if (!closed)
            {
                int boxBot = Math.Min(py1, py0 + 3);
                FillPxTopDown(buf, w, h, x0, py0, x1, boxBot, outline);
                if (x1 - x0 >= 2 && boxBot - py0 >= 2)
                    FillPxTopDown(buf, w, h, x0 + 1, py0 + 1, x1 - 1, boxBot - 1, rib);
                return;
            }
            FillPxTopDown(buf, w, h, x0, py0, x1, py1, outline);
            if (x1 - x0 < 2 || py1 - py0 < 2) return;
            FillPxTopDown(buf, w, h, x0 + 1, py0 + 1, x1 - 1, py1 - 1, slate);
            for (int py = py0 + 1; py <= py1 - 1; py++)
            {
                int m = (py - py0) % 3;
                if (m == 1) FillPxTopDown(buf, w, h, x0 + 1, py, x1 - 1, py, rib);
                else if (m == 0) FillPxTopDown(buf, w, h, x0 + 1, py, x1 - 1, py, gap);
            }
        }

        private static void DrawHorizontalSpikesRight(Color32[] buf, int w, int h, int baseX, int tipX, int[] centersPy, Color32 outline, Color32 mid, Color32 edge, Color32 shadow)
        {
            if (centersPy == null || centersPy.Length == 0) return;
            int minPy = centersPy[0] - 2;
            int maxPy = centersPy[centersPy.Length - 1] + 2;
            FillPxTopDown(buf, w, h, baseX - 1, minPy, baseX + 1, maxPy, outline);
            FillPxTopDown(buf, w, h, baseX, minPy + 1, baseX, maxPy - 1, mid);

            int len = Math.Max(3, tipX - baseX);
            for (int i = 0; i < centersPy.Length; i++)
            {
                int cy = centersPy[i];
                for (int dx = 1; dx <= len; dx++)
                {
                    int x = baseX + dx;
                    int halfH = (dx <= len / 2) ? 1 : 0;
                    if (dx == 1)
                    {
                        SetPxTopDown(buf, w, h, x, cy - 2, outline);
                        SetPxTopDown(buf, w, h, x, cy - 1, edge);
                        SetPxTopDown(buf, w, h, x, cy, mid);
                        SetPxTopDown(buf, w, h, x, cy + 1, shadow);
                        SetPxTopDown(buf, w, h, x, cy + 2, outline);
                    }
                    else if (halfH == 1)
                    {
                        SetPxTopDown(buf, w, h, x, cy - 1, outline);
                        SetPxTopDown(buf, w, h, x, cy, edge);
                        SetPxTopDown(buf, w, h, x, cy + 1, outline);
                    }
                    else
                    {
                        SetPxTopDown(buf, w, h, x, cy, dx == len ? edge : mid);
                        SetPxTopDown(buf, w, h, x, cy - 1, outline);
                        SetPxTopDown(buf, w, h, x, cy + 1, outline);
                    }
                }
                SetPxTopDown(buf, w, h, tipX + 1, cy, outline);
            }
        }

        private static void DrawVerticalSpikes(Color32[] buf, int w, int h, int basePy, int tipPy, int dirSign, int[] centersX, Color32 outline, Color32 mid, Color32 edge, Color32 shadow)
        {
            if (centersX == null || centersX.Length == 0) return;
            int minX = centersX[0] - 2;
            int maxX = centersX[centersX.Length - 1] + 2;
            FillPxTopDown(buf, w, h, minX, basePy - 1, maxX, basePy + 1, outline);
            FillPxTopDown(buf, w, h, minX + 1, basePy, maxX - 1, basePy, mid);

            int len = Math.Max(3, Math.Abs(tipPy - basePy));
            for (int i = 0; i < centersX.Length; i++)
            {
                int cx = centersX[i];
                for (int dy = 1; dy <= len; dy++)
                {
                    int py = basePy + dirSign * dy;
                    int halfW = (dy <= len / 2) ? 1 : 0;
                    if (dy == 1)
                    {
                        SetPxTopDown(buf, w, h, cx - 2, py, outline);
                        SetPxTopDown(buf, w, h, cx - 1, py, edge);
                        SetPxTopDown(buf, w, h, cx, py, mid);
                        SetPxTopDown(buf, w, h, cx + 1, py, shadow);
                        SetPxTopDown(buf, w, h, cx + 2, py, outline);
                    }
                    else if (halfW == 1)
                    {
                        SetPxTopDown(buf, w, h, cx - 1, py, outline);
                        SetPxTopDown(buf, w, h, cx, py, edge);
                        SetPxTopDown(buf, w, h, cx + 1, py, outline);
                    }
                    else
                    {
                        SetPxTopDown(buf, w, h, cx, py, dy == len ? edge : mid);
                        SetPxTopDown(buf, w, h, cx - 1, py, outline);
                        SetPxTopDown(buf, w, h, cx + 1, py, outline);
                    }
                }
                SetPxTopDown(buf, w, h, cx, tipPy + dirSign, outline);
            }
        }

        private static Sprite BakeOverlaySprite(Color32[] buf, int w, int h)
        {
            // Enforce binary alpha (0 or 255) and clear top-left 2x2 tile-safe corner
            for (int i = 0; i < buf.Length; i++)
            {
                if (buf[i].a != 0) buf[i].a = 255;
            }
            var clr = new Color32(0, 0, 0, 0);
            buf[(h - 1) * w + 0] = clr;
            buf[(h - 1) * w + 1] = clr;
            buf[(h - 2) * w + 0] = clr;
            buf[(h - 2) * w + 1] = clr;

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.SetPixels32(buf);
            tex.Apply(false, false);
            var sp = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 32f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            return sp;
        }

        private static RvParkedUpgradeOverlaySet BuildParkedUpgradeOverlays(RvKind kind, RvFacing canonFacing)
        {
            var set = new RvParkedUpgradeOverlaySet();
            bool vert = (canonFacing == RvFacing.North || canonFacing == RvFacing.South);
            int w = kind == RvKind.HeavyExpandable ? (vert ? 160 : 256) : (vert ? 112 : 192);
            int h = kind == RvKind.HeavyExpandable ? (vert ? 256 : 160) : (vert ? 192 : 112);

            var outline = new Color32(19, 19, 20, 255);
            var ironDark = new Color32(40, 44, 50, 255);
            var ironMid = new Color32(74, 80, 90, 255);
            var ironHi = new Color32(122, 130, 142, 255);
            var lampWarm = new Color32(246, 196, 74, 255);
            var lampCore = new Color32(255, 240, 178, 255);
            var spikeEdge = new Color32(218, 226, 236, 255);
            var spikeMid = new Color32(138, 146, 158, 255);
            var spikeShadow = new Color32(58, 63, 71, 255);
            var shutterSlate = new Color32(52, 56, 62, 255);
            var shutterRib = new Color32(94, 102, 112, 255);
            var shutterGap = new Color32(26, 28, 32, 255);

            var armorDark = kind == RvKind.HeavyExpandable ? new Color32(28, 30, 34, 255) : new Color32(50, 56, 46, 255);
            var armorMid = kind == RvKind.HeavyExpandable ? new Color32(48, 52, 58, 255) : new Color32(76, 84, 68, 255);
            var armorHi = kind == RvKind.HeavyExpandable ? new Color32(78, 84, 94, 255) : new Color32(108, 118, 98, 255);
            var rivet = kind == RvKind.HeavyExpandable ? new Color32(217, 128, 41, 255) : new Color32(168, 176, 162, 255);
            bool isHeavy = kind == RvKind.HeavyExpandable;

            var bullBuf = NewClearBuffer(w, h);
            var spikeBuf = NewClearBuffer(w, h);
            var armorBuf = NewClearBuffer(w, h);
            var shutOpenBuf = NewClearBuffer(w, h);
            var shutClosedBuf = NewClearBuffer(w, h);

            if (!isHeavy)
            {
                if (canonFacing == RvFacing.East)
                {
                    // Bullbar on right nose (base bbox x=4..188, py=8..95)
                    DrawOutlinedBar(bullBuf, w, h, 181, 60, 189, 64, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 181, 75, 189, 79, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 185, 57, 190, 83, outline, ironDark, ironHi);
                    FillPxTopDown(bullBuf, w, h, 186, 65, 189, 68, outline);
                    FillPxTopDown(bullBuf, w, h, 187, 66, 188, 67, lampWarm);
                    SetPxTopDown(bullBuf, w, h, 188, 66, lampCore);
                    FillPxTopDown(bullBuf, w, h, 186, 70, 189, 73, outline);
                    FillPxTopDown(bullBuf, w, h, 187, 71, 188, 72, lampWarm);
                    SetPxTopDown(bullBuf, w, h, 188, 71, lampCore);

                    // Front spikes forward (+X)
                    DrawHorizontalSpikesRight(spikeBuf, w, h, 186, 190, new int[] { 60, 67, 74, 80 }, outline, spikeMid, spikeEdge, spikeShadow);

                    // Composite side armor skirts (avoid door x=102..118 and front wheel arch)
                    DrawArmorPlate(armorBuf, w, h, 16, 70, 41, 83, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 44, 70, 70, 83, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 73, 70, 99, 83, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 137, 66, 159, 81, outline, armorDark, armorMid, armorHi, rivet, false);

                    // Window shutters (cabin side windows & cab windshield strip, clear 3px paint gap above armor)
                    DrawShutterPanel(shutOpenBuf, w, h, 24, 60, 58, 67, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutOpenBuf, w, h, 64, 60, 95, 67, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutOpenBuf, w, h, 154, 46, 176, 59, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 24, 60, 58, 67, true, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 64, 60, 95, 67, true, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 154, 46, 176, 59, true, outline, shutterSlate, shutterRib, shutterGap);
                }
                else if (canonFacing == RvFacing.North)
                {
                    // Light North (112x192, base bbox x=18..99, py=23..180)
                    DrawOutlinedBar(bullBuf, w, h, 26, 16, 86, 21, outline, ironDark, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 30, 19, 82, 24, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 36, 15, 41, 25, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 71, 15, 76, 25, outline, ironMid, ironHi);
                    FillPxTopDown(bullBuf, w, h, 43, 17, 46, 19, lampWarm);
                    SetPxTopDown(bullBuf, w, h, 44, 18, lampCore);
                    FillPxTopDown(bullBuf, w, h, 66, 17, 69, 19, lampWarm);
                    SetPxTopDown(bullBuf, w, h, 67, 18, lampCore);

                    DrawVerticalSpikes(spikeBuf, w, h, 15, 9, -1, new int[] { 29, 39, 50, 62, 73, 83 }, outline, spikeMid, spikeEdge, spikeShadow);

                    // Rear south-facing apron & side skirts (avoid East door y=80..98)
                    DrawArmorPlate(armorBuf, w, h, 20, 168, 52, 179, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 56, 168, 92, 179, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 16, 70, 21, 162, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 91, 104, 96, 162, outline, armorDark, armorMid, armorHi, rivet, false);

                    // Cab north windshield & rear observation window
                    DrawShutterPanel(shutOpenBuf, w, h, 28, 32, 84, 44, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutOpenBuf, w, h, 36, 162, 76, 170, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 28, 32, 84, 44, true, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 36, 162, 76, 170, true, outline, shutterSlate, shutterRib, shutterGap);
                }
                else // Light South (112x192, base bbox x=13..94, py=6..163, frontwall 122..137)
                {
                    DrawOutlinedBar(bullBuf, w, h, 26, 158, 86, 163, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 24, 161, 88, 167, outline, ironDark, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 36, 156, 41, 168, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 71, 156, 76, 168, outline, ironMid, ironHi);
                    FillPxTopDown(bullBuf, w, h, 43, 162, 46, 164, lampWarm);
                    SetPxTopDown(buf: bullBuf, w, h, 44, 163, lampCore);
                    FillPxTopDown(bullBuf, w, h, 66, 162, 69, 164, lampWarm);
                    SetPxTopDown(bullBuf, w, h, 67, 163, lampCore);

                    DrawVerticalSpikes(spikeBuf, w, h, 167, 173, 1, new int[] { 29, 39, 50, 62, 73, 83 }, outline, spikeMid, spikeEdge, spikeShadow);

                    DrawArmorPlate(armorBuf, w, h, 20, 124, 54, 136, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 58, 124, 92, 136, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 16, 36, 21, 94, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 91, 36, 96, 120, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 19, 139, 29, 154, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 83, 139, 93, 154, outline, armorDark, armorMid, armorHi, rivet, false);

                    DrawShutterPanel(shutOpenBuf, w, h, 28, 138, 84, 151, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 28, 138, 84, 151, true, outline, shutterSlate, shutterRib, shutterGap);
                }
            }
            else // HeavyExpandable
            {
                var canvasDark = new Color32(64, 56, 46, 255);
                var canvasMid = new Color32(94, 83, 68, 255);
                var canvasHi = new Color32(124, 112, 94, 255);
                var amberBand = new Color32(217, 128, 41, 255);
                var awnBuf = NewClearBuffer(w, h);

                if (canonFacing == RvFacing.East)
                {
                    // Heavy East (256x160, base bbox 4,12..252,148, frontwall 4,76..194,148)
                    DrawOutlinedBar(bullBuf, w, h, 244, 72, 253, 77, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 244, 108, 253, 113, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 248, 69, 254, 117, outline, ironDark, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 243, 86, 254, 92, outline, ironMid, ironHi);
                    FillPxTopDown(bullBuf, w, h, 249, 79, 252, 83, outline);
                    FillPxTopDown(bullBuf, w, h, 250, 80, 251, 82, lampWarm);
                    FillPxTopDown(bullBuf, w, h, 249, 98, 252, 102, outline);
                    FillPxTopDown(bullBuf, w, h, 250, 99, 251, 101, lampWarm);

                    DrawHorizontalSpikesRight(spikeBuf, w, h, 249, 254, new int[] { 72, 82, 92, 102, 112 }, outline, spikeMid, spikeEdge, spikeShadow);

                    // Reactive armor skirts (preserve painted rear ladder at x=31..41, avoid door x=150..168)
                    DrawArmorPlate(armorBuf, w, h, 10, 98, 29, 113, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 44, 98, 72, 113, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 78, 126, 130, 144, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 134, 92, 147, 112, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 195, 90, 236, 116, outline, armorDark, armorMid, armorHi, rivet, true);

                    DrawShutterPanel(shutOpenBuf, w, h, 136, 78, 188, 88, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutOpenBuf, w, h, 212, 58, 242, 76, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 136, 78, 188, 88, true, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 212, 58, 242, 76, true, outline, shutterSlate, shutterRib, shutterGap);

                    // Heavy East Awning canopy cleanly outside the cabin door & right of south slide-out (x=134..204, py=106..152)
                    FillPxTopDown(awnBuf, w, h, 134, 106, 204, 152, outline);
                    FillPxTopDown(awnBuf, w, h, 135, 107, 203, 110, ironDark);
                    FillPxTopDown(awnBuf, w, h, 135, 111, 203, 147, canvasMid);
                    FillPxTopDown(awnBuf, w, h, 135, 148, 203, 150, amberBand);
                    for (int x = 138; x <= 202; x++)
                    {
                        if (((x - 138) % 10) == 0)
                            FillPxTopDown(awnBuf, w, h, x, 111, x + 1, 147, canvasDark);
                        else if (((x - 138) % 10) == 5)
                            FillPxTopDown(awnBuf, w, h, x, 111, x, 147, canvasHi);
                    }
                    // Twin support poles
                    FillPxTopDown(awnBuf, w, h, 138, 149, 140, 154, ironHi);
                    FillPxTopDown(awnBuf, w, h, 198, 149, 200, 154, ironHi);
                }
                else if (canonFacing == RvFacing.North)
                {
                    // Heavy North (160x256, base bbox 14,17..146,240)
                    DrawOutlinedBar(bullBuf, w, h, 42, 10, 118, 15, outline, ironDark, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 46, 14, 114, 19, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 56, 9, 62, 20, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 98, 9, 104, 20, outline, ironMid, ironHi);
                    FillPxTopDown(bullBuf, w, h, 65, 11, 70, 13, lampWarm);
                    FillPxTopDown(bullBuf, w, h, 90, 11, 95, 13, lampWarm);

                    DrawVerticalSpikes(spikeBuf, w, h, 9, 3, -1, new int[] { 46, 58, 71, 88, 101, 113 }, outline, spikeMid, spikeEdge, spikeShadow);

                    DrawArmorPlate(armorBuf, w, h, 44, 224, 116, 237, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 14, 166, 42, 180, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 118, 166, 146, 180, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 11, 112, 16, 164, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 144, 112, 149, 164, outline, armorDark, armorMid, armorHi, rivet, false);

                    DrawShutterPanel(shutOpenBuf, w, h, 48, 27, 112, 42, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutOpenBuf, w, h, 50, 204, 110, 215, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 48, 27, 112, 42, true, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 50, 204, 110, 215, true, outline, shutterSlate, shutterRib, shutterGap);

                    // Heavy North Awning outside East door (x=118..154, py=60..108)
                    FillPxTopDown(awnBuf, w, h, 118, 60, 154, 108, outline);
                    FillPxTopDown(awnBuf, w, h, 119, 61, 122, 107, ironDark);
                    FillPxTopDown(awnBuf, w, h, 123, 61, 150, 107, canvasMid);
                    FillPxTopDown(awnBuf, w, h, 151, 61, 153, 107, amberBand);
                    for (int py = 64; py <= 104; py++)
                    {
                        if (((py - 64) % 10) == 0)
                            FillPxTopDown(awnBuf, w, h, 123, py, 150, py + 1, canvasDark);
                    }
                    FillPxTopDown(awnBuf, w, h, 152, 62, 155, 64, ironHi);
                    FillPxTopDown(awnBuf, w, h, 152, 103, 155, 105, ironHi);
                }
                else // Heavy South (160x256, base bbox 14,2..146,230)
                {
                    DrawOutlinedBar(bullBuf, w, h, 46, 221, 114, 226, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 42, 225, 118, 231, outline, ironDark, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 56, 219, 62, 232, outline, ironMid, ironHi);
                    DrawOutlinedBar(bullBuf, w, h, 98, 219, 104, 232, outline, ironMid, ironHi);
                    FillPxTopDown(bullBuf, w, h, 65, 226, 70, 228, lampWarm);
                    FillPxTopDown(bullBuf, w, h, 90, 226, 95, 228, lampWarm);

                    DrawVerticalSpikes(spikeBuf, w, h, 231, 238, 1, new int[] { 46, 58, 71, 88, 101, 113 }, outline, spikeMid, spikeEdge, spikeShadow);

                    DrawArmorPlate(armorBuf, w, h, 14, 148, 42, 162, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 118, 148, 146, 162, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 46, 180, 114, 194, outline, armorDark, armorMid, armorHi, rivet, true);
                    DrawArmorPlate(armorBuf, w, h, 11, 92, 16, 146, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 144, 92, 149, 146, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 42, 197, 49, 219, outline, armorDark, armorMid, armorHi, rivet, false);
                    DrawArmorPlate(armorBuf, w, h, 111, 197, 118, 219, outline, armorDark, armorMid, armorHi, rivet, false);

                    DrawShutterPanel(shutOpenBuf, w, h, 48, 204, 112, 218, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutOpenBuf, w, h, 50, 156, 110, 168, false, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 48, 204, 112, 218, true, outline, shutterSlate, shutterRib, shutterGap);
                    DrawShutterPanel(shutClosedBuf, w, h, 50, 156, 110, 168, true, outline, shutterSlate, shutterRib, shutterGap);

                    // Heavy South Awning outside West door (x=6..42, py=150..192)
                    FillPxTopDown(awnBuf, w, h, 6, 150, 42, 192, outline);
                    FillPxTopDown(awnBuf, w, h, 38, 151, 41, 191, ironDark);
                    FillPxTopDown(awnBuf, w, h, 10, 151, 37, 191, canvasMid);
                    FillPxTopDown(awnBuf, w, h, 7, 151, 9, 191, amberBand);
                    for (int py = 154; py <= 188; py++)
                    {
                        if (((py - 154) % 10) == 0)
                            FillPxTopDown(awnBuf, w, h, 10, py, 37, py + 1, canvasDark);
                    }
                    FillPxTopDown(awnBuf, w, h, 5, 152, 8, 154, ironHi);
                    FillPxTopDown(awnBuf, w, h, 5, 187, 8, 189, ironHi);
                }

                set.HeavyAwning = BakeOverlaySprite(awnBuf, w, h);
            }

            set.Bullbar = BakeOverlaySprite(bullBuf, w, h);
            set.FrontSpikes = BakeOverlaySprite(spikeBuf, w, h);
            set.CompositeArmor = BakeOverlaySprite(armorBuf, w, h);
            set.ShuttersOpen = BakeOverlaySprite(shutOpenBuf, w, h);
            set.ShuttersClosed = BakeOverlaySprite(shutClosedBuf, w, h);
            return set;
        }

        internal static int StockTestUpgradeKitIntoTrunk(VehicleData vd)
        {
            if (vd == null || vd.inventoryData == null) return 0;
            var im = ItemManager.instance;
            if (im == null || Upgrades == null) return 0;

            var totals = new Dictionary<int, int>();
            for (int i = 0; i < Upgrades.Length; i++)
            {
                var up = Upgrades[i];
                if (up == null || up.Recipe == null) continue;
                var resolved = ResolveIngredients(up.Recipe);
                for (int j = 0; j < resolved.Count; j++)
                {
                    var ing = resolved[j];
                    if (ing == null || ing.ItemId < 0 || ing.RequiredCount <= 0) continue;
                    if (totals.TryGetValue(ing.ItemId, out int cur))
                        totals[ing.ItemId] = cur + ing.RequiredCount;
                    else
                        totals[ing.ItemId] = ing.RequiredCount;
                }
            }

            if (BunkBedBuildRecipeSpecs != null)
            {
                var bedIngs = ResolveIngredients(BunkBedBuildRecipeSpecs);
                for (int j = 0; j < bedIngs.Count; j++)
                {
                    var ing = bedIngs[j];
                    if (ing == null || ing.ItemId < 0 || ing.RequiredCount <= 0) continue;
                    if (totals.TryGetValue(ing.ItemId, out int cur))
                        totals[ing.ItemId] = cur + ing.RequiredCount;
                    else
                        totals[ing.ItemId] = ing.RequiredCount;
                }
            }

            int stockedItems = 0;
            foreach (var kv in totals)
            {
                int itemId = kv.Key;
                int remain = kv.Value;
                if (itemId < 0 || remain <= 0) continue;

                var attr = im.FindItemAttrById(itemId);
                if (attr == null) continue;
                int maxStack = Math.Max(1, attr.stackNumber);

                while (remain > 0)
                {
                    int piece = Math.Min(remain, maxStack);
                    remain -= piece;

                    ItemData item = null;
                    try { item = im.GetRandomDataByAttr(attr, false, false); } catch { item = null; }
                    if (item == null) item = new ItemData();
                    item.itemId = itemId;
                    item.itemNumberFloat = piece;
                    if (item.durability <= 0f) item.durability = 100f;

                    bool added = false;
                    try { added = vd.inventoryData.TryAddItem(item, false, true); } catch { added = false; }
                    if (!added)
                    {
                        try { added = vd.inventoryData.AddItem(item, false) > 0; } catch { added = false; }
                    }
                    if (added) stockedItems++;
                }
            }

            if (stockedItems > 0)
            {
                try { vd.inventoryData.SetOccupyDataDirty(); } catch { }
            }
            return stockedItems;
        }

        private static readonly HashSet<int> StarterVanillaMedicineIds = new HashSet<int>
        {
            221, 222, 223, 224, 234, 249, 250, 251, 252, 276, 277, 1930, 1931, 1932, 1933
        };

        private static bool HasActualItemFeature(ItemAttr attr, ItemFeatureType featureType)
        {
            if (attr == null) return false;
            try
            {
                if (attr.itemFeatures != null && attr.itemFeatures.Contains(featureType))
                    return true;
                if (attr.itemFeatureDataDic != null && attr.itemFeatureDataDic.ContainsKey(featureType))
                    return true;
            }
            catch { }
            return false;
        }

        private static string GetItemSearchName(ItemAttr attr)
        {
            if (attr == null) return "";
            string a = "", b = "", c = "";
            try { a = attr.itemName ?? ""; } catch { }
            try { b = attr.ItemName ?? ""; } catch { }
            try { c = attr.ItemName_EN ?? ""; } catch { }
            return string.Concat(a, " ", b, " ", c);
        }

        private static string GetItemDisplayNameCn(ItemAttr attr)
        {
            if (attr == null) return "未知物资";
            try
            {
                if (!string.IsNullOrEmpty(attr.ItemName)) return attr.ItemName;
                if (!string.IsNullOrEmpty(attr.itemName)) return attr.itemName;
                if (!string.IsNullOrEmpty(attr.ItemName_EN)) return attr.ItemName_EN;
            }
            catch { }
            return "未知物资";
        }

        private static bool IsCleanVanillaStarterCandidate(ItemAttr attr)
        {
            if (attr == null) return false;
            try
            {
                if (attr.isMissingMod || attr.hiddenItem) return false;
                if (attr.itemId < 0 || attr.itemId >= 100000) return false;
                if (!string.IsNullOrEmpty(attr.modGuid)) return false;
                if (attr.weight > 25f) return false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsStarterMedicineAttr(ItemAttr attr)
        {
            if (attr == null) return false;
            if (StarterVanillaMedicineIds.Contains(attr.itemId)) return true;
            try
            {
                if (HasActualItemFeature(attr, ItemFeatureType.Bandage)) return true;
                var foodAttr = attr.TryCast<ItemAttr_Food>();
                if (foodAttr != null)
                {
                    if (foodAttr.isFish) return false;
                    if (foodAttr.stopBleeding || foodAttr.healAllInjuries || foodAttr.bloodVolumeRecover > 0.01f)
                        return true;
                    if (foodAttr.hp > 0.01f && foodAttr.hunger <= 0.01f && foodAttr.thirst <= 0.01f && foodAttr.perishTime <= 0.01f)
                        return true;
                }
                string nm = GetItemSearchName(attr);
                if (nm.Contains("绷带") || nm.Contains("繃帶") || nm.Contains("急救") || nm.Contains("止痛") ||
                    nm.Contains("抗生素") || nm.Contains("消炎") || nm.Contains("消毒") || nm.Contains("夹板") ||
                    nm.Contains("夾板") || nm.Contains("纱布") || nm.Contains("紗布") || nm.Contains("止血") ||
                    nm.Contains("缝合") || nm.Contains("縫合") ||
                    nm.IndexOf("Bandage", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("First Aid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    nm.IndexOf("Medkit", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static int AddStarterStackToTrunk(InventoryData inv, ItemManager im, ItemAttr attr, int totalCount, bool preferFilledContainer = false)
        {
            if (inv == null || im == null || attr == null || totalCount <= 0) return 0;
            if (attr.itemId < 0) return 0;

            int maxStack = Math.Max(1, attr.stackNumber);
            int remain = totalCount;
            int addedGroups = 0;

            while (remain > 0)
            {
                int piece = Math.Min(remain, maxStack);
                remain -= piece;

                ItemData chosen = null;
                int tries = preferFilledContainer ? 6 : 1;
                for (int t = 0; t < tries; t++)
                {
                    ItemData cand = null;
                    try { cand = im.GetRandomDataByAttr(attr, false, false); } catch { cand = null; }
                    if (cand == null) continue;
                    chosen = cand;
                    if (!preferFilledContainer) break;
                    try
                    {
                        if (cand.inventoryData != null && cand.inventoryData.itemList != null && cand.inventoryData.itemList.Count > 0)
                            break;
                    }
                    catch { }
                }

                if (chosen == null) chosen = new ItemData();
                chosen.itemId = attr.itemId;
                chosen.itemNumberFloat = piece;
                if (chosen.durability <= 0f) chosen.durability = 100f;

                bool ok = false;
                try { ok = inv.TryAddItem(chosen, false, true); } catch { ok = false; }
                if (!ok)
                {
                    try { ok = inv.AddItem(chosen, false) > 0; } catch { ok = false; }
                }
                if (ok) addedGroups++;
            }
            return addedGroups;
        }

        internal static int StockStarterLightRvSuppliesIntoTrunk(VehicleData vd, out string summaryLog)
        {
            summaryLog = "";
            if (vd == null || vd.inventoryData == null) return 0;
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return 0;

            var inv = vd.inventoryData;
            int totalGroups = 0;
            var pickedLabels = new List<string>(10);

            // 1. 房车智能遥控器（兼任专属电子车钥匙）x1 —— 不重复堆叠两把
            try
            {
                EnsureRemoteItemRegistered();
                if (!InventoryContainsRemote(inv))
                {
                    var remoteAttr = im.FindItemAttrById(REMOTE_ITEM_ID);
                    if (remoteAttr != null)
                    {
                        int n = AddStarterStackToTrunk(inv, im, remoteAttr, 1, preferFilledContainer: false);
                        if (n > 0)
                        {
                            totalGroups += n;
                            pickedLabels.Add("房车智能遥控器(车钥匙)x1");
                        }
                    }
                }
                else
                {
                    pickedLabels.Add("房车智能遥控器(车钥匙)x1");
                }
            }
            catch { }

            // 一次性遍历原版 ItemAttr，择优挑选干净实用的基础生存物资
            ItemAttr bestWaterFood = null; float bestWaterFoodScore = -9999f;
            ItemAttr bestWaterCont = null; float bestWaterContScore = -9999f;

            ItemAttr bestDryFood1 = null; float bestDryFood1Score = -9999f;
            ItemAttr bestDryFood2 = null; float bestDryFood2Score = -9999f;

            ItemAttr bestBandage = null; float bestBandageScore = -9999f;
            ItemAttr bestMedExtra = null; float bestMedExtraScore = -9999f;

            ItemAttr bestFlashlight = null; float bestFlashlightScore = -9999f;
            ItemAttr bestBattery = null; float bestBatteryScore = -9999f;
            ItemAttr bestIgnite = null; float bestIgniteScore = -9999f;
            ItemAttr bestFuelCan = null; float bestFuelCanScore = -9999f;

            foreach (var kv in im.itemAttrDic)
            {
                var attr = kv.Value;
                if (!IsCleanVanillaStarterCandidate(attr)) continue;

                string nm = GetItemSearchName(attr);
                int area = Math.Max(1, attr.itemSize.x) * Math.Max(1, attr.itemSize.y);
                bool isMed = IsStarterMedicineAttr(attr);

                // A. 饮用水（Food 饮品优先，其次纯水 Container）
                if (attr.itemType == ItemType.Food && !isMed)
                {
                    try
                    {
                        var fa = attr.TryCast<ItemAttr_Food>();
                        if (fa != null && !fa.badStomach && !fa.isFish && fa.perishTime <= 0.01f)
                        {
                            if (fa.thirst >= 15f && fa.hunger <= 20f &&
                                !nm.Contains("脏") && !nm.Contains("臟") && !nm.Contains("污") &&
                                !nm.Contains("毒") && !nm.Contains("酒") && !nm.Contains("啤") &&
                                nm.IndexOf("Dirty", StringComparison.OrdinalIgnoreCase) < 0 &&
                                nm.IndexOf("Alcohol", StringComparison.OrdinalIgnoreCase) < 0 &&
                                nm.IndexOf("Beer", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                float sc = fa.thirst - attr.itemRarity * 15f - area * 4f;
                                if (nm.Contains("矿泉") || nm.Contains("纯净") || nm.Contains("饮用") || nm.Contains("净水")) sc += 200f;
                                else if (nm.Contains("水") || nm.IndexOf("Water", StringComparison.OrdinalIgnoreCase) >= 0) sc += 120f;
                                if (sc > bestWaterFoodScore) { bestWaterFoodScore = sc; bestWaterFood = attr; }
                            }

                            // B. 即食耐储干粮（排除生肉/易腐/坏肚/宠物饲料）
                            if (fa.hunger >= 18f &&
                                !nm.Contains("生") && !nm.Contains("腐") && !nm.Contains("坏") && !nm.Contains("毒") &&
                                !nm.Contains("猫") && !nm.Contains("狗") && !nm.Contains("饲料") && !nm.Contains("虫") &&
                                nm.IndexOf("Raw", StringComparison.OrdinalIgnoreCase) < 0 &&
                                nm.IndexOf("Rotten", StringComparison.OrdinalIgnoreCase) < 0 &&
                                nm.IndexOf("Pet", StringComparison.OrdinalIgnoreCase) < 0)
                            {
                                float sc = Math.Min(fa.hunger, 85f) + (fa.thirst >= 0f ? 10f : -25f) - attr.itemRarity * 15f - area * 3f;
                                if (nm.Contains("罐头") || nm.Contains("压缩") || nm.Contains("饼干") || nm.Contains("口粮") ||
                                    nm.Contains("干粮") || nm.Contains("面包") || nm.Contains("方便面") || nm.Contains("巧克力") ||
                                    nm.IndexOf("Canned", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    nm.IndexOf("Biscuit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    nm.IndexOf("Ration", StringComparison.OrdinalIgnoreCase) >= 0)
                                    sc += 140f;

                                if (sc > bestDryFood1Score)
                                {
                                    bestDryFood2Score = bestDryFood1Score; bestDryFood2 = bestDryFood1;
                                    bestDryFood1Score = sc; bestDryFood1 = attr;
                                }
                                else if (sc > bestDryFood2Score && (bestDryFood1 == null || attr.itemId != bestDryFood1.itemId))
                                {
                                    bestDryFood2Score = sc; bestDryFood2 = attr;
                                }
                            }
                        }
                    }
                    catch { }
                }

                // A2 & F. 容器类筛选（饮用水瓶 / 备用汽油桶）
                if (attr.itemType == ItemType.Container)
                {
                    try
                    {
                        var ca = attr.TryCast<ItemAttr_Container>();
                        if (ca != null && ca.defaultLiquidIdAry != null && ca.defaultLiquidIdAry.Length > 0)
                        {
                            bool hasCleanWater = false;
                            bool hasFuelLiquid = false;
                            float bestWaterThirst = 0f;
                            for (int li = 0; li < ca.defaultLiquidIdAry.Length; li++)
                            {
                                int lid = ca.defaultLiquidIdAry[li];
                                if (lid < 0) continue;
                                var lAttr = im.FindItemAttrById(lid);
                                if (lAttr == null) continue;
                                string lNm = GetItemSearchName(lAttr);
                                var liq = lAttr.TryCast<ItemAttr_Liquid>();
                                if (liq != null && liq.canDrink && !liq.badStomach && liq.thirst >= 12f &&
                                    !lNm.Contains("脏") && !lNm.Contains("污") && !lNm.Contains("酒"))
                                {
                                    hasCleanWater = true;
                                    if (liq.thirst > bestWaterThirst) bestWaterThirst = liq.thirst;
                                }
                                if ((liq == null || !liq.canDrink) &&
                                    (lNm.Contains("汽油") || lNm.Contains("柴油") || lNm.Contains("燃料") ||
                                     lNm.IndexOf("Gasoline", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     lNm.IndexOf("Diesel", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     lNm.IndexOf("Fuel", StringComparison.OrdinalIgnoreCase) >= 0))
                                {
                                    hasFuelLiquid = true;
                                }
                            }

                            if (hasCleanWater && ca.totalCapacity >= 200f && ca.totalCapacity <= 2000f && area <= 4)
                            {
                                float sc = bestWaterThirst + ca.generateWithLiquidRate * 80f - area * 6f;
                                if (nm.Contains("水瓶") || nm.Contains("水壶") || nm.Contains("矿泉") || nm.IndexOf("Bottle", StringComparison.OrdinalIgnoreCase) >= 0) sc += 100f;
                                if (sc > bestWaterContScore) { bestWaterContScore = sc; bestWaterCont = attr; }
                            }

                            if ((hasFuelLiquid || nm.Contains("油桶") || nm.Contains("汽油")) && attr.weight <= 15f && area <= 9)
                            {
                                float sc = ca.generateWithLiquidRate * 60f - attr.itemRarity * 10f - area * 2f;
                                if (nm.Contains("汽油") || nm.Contains("油桶") || nm.IndexOf("Gas", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Fuel", StringComparison.OrdinalIgnoreCase) >= 0) sc += 120f;
                                if (ca.totalCapacity >= 2000f && ca.totalCapacity <= 12000f) sc += 40f;
                                if (sc > bestFuelCanScore) { bestFuelCanScore = sc; bestFuelCan = attr; }
                            }
                        }
                        else if (ca != null && (nm.Contains("汽油桶") || nm.Contains("油桶") || nm.IndexOf("Gas Can", StringComparison.OrdinalIgnoreCase) >= 0) && attr.weight <= 15f)
                        {
                            float sc = 80f - area * 2f;
                            if (sc > bestFuelCanScore) { bestFuelCanScore = sc; bestFuelCan = attr; }
                        }
                    }
                    catch { }
                }

                // C. 医疗（绷带 + 救急止痛药）
                if (isMed && !nm.Contains("脏") && !nm.Contains("臟") && !nm.Contains("破") && area <= 4)
                {
                    bool looksBandage = HasActualItemFeature(attr, ItemFeatureType.Bandage) ||
                                        nm.Contains("绷带") || nm.Contains("繃帶") ||
                                        nm.IndexOf("Bandage", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (looksBandage)
                    {
                        float sc = 100f - attr.itemRarity * 20f - area * 4f;
                        if (nm.Contains("绷带") || nm.IndexOf("Bandage", StringComparison.OrdinalIgnoreCase) >= 0) sc += 80f;
                        if (sc > bestBandageScore) { bestBandageScore = sc; bestBandage = attr; }
                    }
                    else
                    {
                        float sc = 50f - attr.itemRarity * 15f - area * 4f;
                        if (nm.Contains("急救") || nm.Contains("止痛") || nm.Contains("消炎") || nm.Contains("消毒") ||
                            nm.IndexOf("First Aid", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            nm.IndexOf("Painkiller", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            nm.IndexOf("Antiseptic", StringComparison.OrdinalIgnoreCase) >= 0)
                            sc += 90f;
                        if (sc > bestMedExtraScore) { bestMedExtraScore = sc; bestMedExtra = attr; }
                    }
                }

                // D1. 手电筒
                if (HasActualItemFeature(attr, ItemFeatureType.LightingTool) && area <= 4 && !attr.IsHeadDecoration)
                {
                    float sc = 80f - attr.itemRarity * 20f - area * 8f;
                    if (nm.Contains("手电") || nm.Contains("电筒") || nm.IndexOf("Flashlight", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Torch", StringComparison.OrdinalIgnoreCase) >= 0)
                        sc += 150f;
                    if (sc > bestFlashlightScore) { bestFlashlightScore = sc; bestFlashlight = attr; }
                }

                // D2. 备用电池
                if (HasActualItemFeature(attr, ItemFeatureType.Battery) && area <= 2 && attr.weight <= 2.5f)
                {
                    try
                    {
                        var sampleBat = im.GetRandomDataByAttr(attr, false, false);
                        float wh = sampleBat != null ? ItemData.GetBatteryEnergy(sampleBat) : 0f;
                        if (wh > 0f)
                        {
                            float sc = 80f - attr.itemRarity * 20f - area * 5f;
                            if (nm.Contains("电池") || nm.IndexOf("Battery", StringComparison.OrdinalIgnoreCase) >= 0) sc += 60f;
                            if (sc > bestBatteryScore) { bestBatteryScore = sc; bestBattery = attr; }
                        }
                    }
                    catch { }
                }

                // D3. 打火机/火柴
                if (HasActualItemFeature(attr, ItemFeatureType.Ignite) && area <= 2 && attr.itemType != ItemType.Throwable)
                {
                    float sc = 80f - attr.itemRarity * 20f - area * 6f;
                    if (nm.Contains("打火机") || nm.Contains("火柴") || nm.IndexOf("Lighter", StringComparison.OrdinalIgnoreCase) >= 0 || nm.IndexOf("Match", StringComparison.OrdinalIgnoreCase) >= 0)
                        sc += 140f;
                    if (sc > bestIgniteScore) { bestIgniteScore = sc; bestIgnite = attr; }
                }
            }

            // 按优先级依次往后备箱装入基础物资
            ItemAttr waterPick = bestWaterFood ?? bestWaterCont;
            if (waterPick != null)
            {
                int n = AddStarterStackToTrunk(inv, im, waterPick, 3, preferFilledContainer: bestWaterFood == null);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(waterPick)}x3"); }
            }

            if (bestDryFood1 != null && bestDryFood2 != null)
            {
                int n1 = AddStarterStackToTrunk(inv, im, bestDryFood1, 2);
                int n2 = AddStarterStackToTrunk(inv, im, bestDryFood2, 2);
                totalGroups += n1 + n2;
                if (n1 > 0) pickedLabels.Add($"{GetItemDisplayNameCn(bestDryFood1)}x2");
                if (n2 > 0) pickedLabels.Add($"{GetItemDisplayNameCn(bestDryFood2)}x2");
            }
            else if (bestDryFood1 != null)
            {
                int n = AddStarterStackToTrunk(inv, im, bestDryFood1, 4);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestDryFood1)}x4"); }
            }

            if (bestBandage != null)
            {
                int cnt = bestMedExtra != null ? 3 : 4;
                int n = AddStarterStackToTrunk(inv, im, bestBandage, cnt);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestBandage)}x{cnt}"); }
            }
            if (bestMedExtra != null && (bestBandage == null || bestMedExtra.itemId != bestBandage.itemId))
            {
                int n = AddStarterStackToTrunk(inv, im, bestMedExtra, 1);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestMedExtra)}x1"); }
            }

            if (bestFlashlight != null)
            {
                int n = AddStarterStackToTrunk(inv, im, bestFlashlight, 1);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestFlashlight)}x1"); }
            }
            if (bestBattery != null)
            {
                int n = AddStarterStackToTrunk(inv, im, bestBattery, 2);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestBattery)}x2"); }
            }
            if (bestIgnite != null)
            {
                int n = AddStarterStackToTrunk(inv, im, bestIgnite, 1);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestIgnite)}x1"); }
            }
            if (bestFuelCan != null)
            {
                int n = AddStarterStackToTrunk(inv, im, bestFuelCan, 1, preferFilledContainer: true);
                if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(bestFuelCan)}x1"); }
            }

            // E. 基础应急修车与木工材料（木材 ID=0 为有效物品 ID！）
            int[] repairIds = { 0, 59, 8 };
            int[] repairCounts = { 6, 4, 4 };
            for (int ri = 0; ri < repairIds.Length; ri++)
            {
                int rid = repairIds[ri];
                if (rid < 0) continue;
                try
                {
                    var rAttr = im.FindItemAttrById(rid);
                    if (rAttr != null && !rAttr.isMissingMod)
                    {
                        int n = AddStarterStackToTrunk(inv, im, rAttr, repairCounts[ri]);
                        if (n > 0) { totalGroups += n; pickedLabels.Add($"{GetItemDisplayNameCn(rAttr)}x{repairCounts[ri]}"); }
                    }
                }
                catch { }
            }

            if (totalGroups > 0)
            {
                try { inv.SetOccupyDataDirty(); } catch { }
            }
            summaryLog = string.Join("、", pickedLabels);
            return totalGroups;
        }

        internal static List<RvResolvedIngredient> ResolveIngredients(RvIngredientSpec[] specs)
        {
            var res = new List<RvResolvedIngredient>(specs != null ? specs.Length : 0);
            if (specs == null) return res;
            var im = ItemManager.instance;

            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                if (sp == null) continue;
                int chosenId = -1;
                int count = sp.VanillaCount;
                string name = sp.GetLabel();
                bool isMod = false;

                if (sp.ModGuids != null && im != null)
                {
                    for (int g = 0; g < sp.ModGuids.Length; g++)
                    {
                        string guid = sp.ModGuids[g];
                        if (string.IsNullOrEmpty(guid)) continue;
                        try
                        {
                            int rid = BaseModData.ComputeRuntimeId(guid);
                            if (rid >= 0)
                            {
                                var attr = im.FindItemAttrById(rid);
                                if (attr != null)
                                {
                                    chosenId = rid;
                                    count = Mathf.Max(1, sp.ModCount);
                                    string modNm = !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : attr.itemName;
                                    name = !string.IsNullOrEmpty(modNm) ? modNm : sp.GetLabel();
                                    isMod = true;
                                    break;
                                }
                            }
                        }
                        catch { }
                    }
                }

                if (chosenId < 0 && sp.VanillaPreferredId >= 0)
                {
                    chosenId = sp.VanillaPreferredId;
                    count = Mathf.Max(1, sp.VanillaCount);
                    if (im != null)
                    {
                        try
                        {
                            var va = im.FindItemAttrById(chosenId);
                            if (va != null)
                            {
                                string vNm = !string.IsNullOrEmpty(va.ItemName) ? va.ItemName : va.itemName;
                                if (!string.IsNullOrEmpty(vNm)) name = vNm;
                            }
                        }
                        catch { }
                    }
                }

                if (chosenId >= 0)
                {
                    res.Add(new RvResolvedIngredient
                    {
                        ItemId = chosenId,
                        Name = name,
                        RequiredCount = count,
                        IsModMaterial = isMod,
                    });
                }
            }
            return res;
        }

        internal static Dictionary<int, int> CountPlayerMaterials(CharacterData cd, VehicleData optionalTrunk)
        {
            var counts = new Dictionary<int, int>();
            var visited = new HashSet<IntPtr>();

            void ScanInv(InventoryData inv, int depth)
            {
                if (inv == null || inv.itemList == null || depth > 2) return;
                if (!visited.Add(inv.Pointer)) return;
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it == null || it.itemId < 0) continue; // Wood log itemId == 0 is valid!
                    int q = Mathf.RoundToInt(Mathf.Max(0f, it.itemNumberFloat));
                    if (q <= 0) q = 1;
                    counts.TryGetValue(it.itemId, out int cur);
                    counts[it.itemId] = cur + q;
                    if (it.inventoryData != null && depth < 2)
                        ScanInv(it.inventoryData, depth + 1);
                }
            }

            if (cd != null)
            {
                ScanInv(cd.inventoryData, 0);
                try
                {
                    var eq = cd.characterEquipmentData;
                    if (eq != null)
                    {
                        var carried = cd.GetCarriedInventoryList();
                        if (carried != null)
                        {
                            for (int i = 0; i < carried.Count; i++) ScanInv(carried[i], 0);
                        }
                    }
                }
                catch { }
            }
            if (optionalTrunk != null)
            {
                ScanInv(optionalTrunk.inventoryData, 0);
            }
            return counts;
        }

        internal static bool HasAllIngredients(List<RvResolvedIngredient> ings, Dictionary<int, int> counts)
        {
            if (ings == null) return true;
            for (int i = 0; i < ings.Count; i++)
            {
                var ing = ings[i];
                if (ing.ItemId < 0) return false;
                counts.TryGetValue(ing.ItemId, out int have);
                if (have < ing.RequiredCount) return false;
            }
            return true;
        }

        internal static bool ConsumeIngredients(CharacterData cd, VehicleData optionalTrunk, List<RvResolvedIngredient> ings)
        {
            var counts = CountPlayerMaterials(cd, optionalTrunk);
            if (!HasAllIngredients(ings, counts)) return false;

            var invList = new List<InventoryData>(12);
            var seen = new HashSet<IntPtr>();
            void CollectInv(InventoryData inv, int depth)
            {
                if (inv == null || inv.itemList == null || depth > 2) return;
                if (!seen.Add(inv.Pointer)) return;
                invList.Add(inv);
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var it = inv.itemList[i];
                    if (it != null && it.inventoryData != null && depth < 2)
                        CollectInv(it.inventoryData, depth + 1);
                }
            }

            if (cd != null)
            {
                CollectInv(cd.inventoryData, 0);
                try
                {
                    var carried = cd.GetCarriedInventoryList();
                    if (carried != null)
                        for (int i = 0; i < carried.Count; i++) CollectInv(carried[i], 0);
                }
                catch { }
            }
            if (optionalTrunk != null) CollectInv(optionalTrunk.inventoryData, 0);

            for (int i = 0; i < ings.Count; i++)
            {
                int need = ings[i].RequiredCount;
                int targetId = ings[i].ItemId;
                if (targetId < 0) continue; // Protect valid ID 0

                for (int k = 0; k < invList.Count && need > 0; k++)
                {
                    var inv = invList[k];
                    if (inv == null || inv.itemList == null) continue;
                    for (int j = inv.itemList.Count - 1; j >= 0 && need > 0; j--)
                    {
                        var it = inv.itemList[j];
                        if (it == null || it.itemId != targetId) continue;
                        int qty = Mathf.RoundToInt(Mathf.Max(1f, it.itemNumberFloat));
                        if (qty <= need)
                        {
                            need -= qty;
                            inv.RemoveItem(it, true);
                        }
                        else
                        {
                            it.itemNumberFloat = qty - need;
                            need = 0;
                            inv.onChangeAction?.Invoke(inv);
                        }
                    }
                }
            }
            return true;
        }

        internal static void RefundHalfIngredients(CharacterData cd, Vector2 dropPos, List<RvResolvedIngredient> ings)
        {
            RefundIngredients(cd, dropPos, ings, true);
        }

        internal static void RefundIngredients(CharacterData cd, Vector2 dropPos, List<RvResolvedIngredient> ings, bool halfOnly)
        {
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (gc == null || im == null || ings == null) return;
            sbyte z = cd != null ? cd.zLevel : (sbyte)0;

            for (int i = 0; i < ings.Count; i++)
            {
                int remaining = halfOnly
                    ? Mathf.Max(1, ings[i].RequiredCount / 2)
                    : Mathf.Max(1, ings[i].RequiredCount);
                int itemId = ings[i].ItemId;
                if (itemId < 0) continue; // Wood ID 0 is valid!
                try
                {
                    var attr = im.FindItemAttrById(itemId);
                    if (attr == null) continue;
                    int maxStack = Mathf.Max(1, attr.stackNumber);
                    while (remaining > 0)
                    {
                        int batch = Mathf.Min(remaining, maxStack);
                        remaining -= batch;
                        var item = im.GetRandomDataByAttr(attr, false, false) ?? new ItemData();
                        item.itemId = itemId;
                        item.itemNumberFloat = batch;
                        if (!gc.AddItemToPlayer(item, true))
                        {
                            gc.DropItem(item, dropPos, 0f, 0f, false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(z), 0);
                        }
                    }
                }
                catch { }
            }
        }

        internal static void EnsurePlayerCarriedRemotesGridSafety(HumanCharacterController player)
        {
            if (player == null || player.characterData == null) return;
            var cd = player.characterData;
            var visited = new HashSet<IntPtr>();
            EnsureRemoteItemGridSafety(cd.inventoryData, player, visited, 0);
            try
            {
                var carried = cd.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++)
                        EnsureRemoteItemGridSafety(carried[i], player, visited, 0);
                }
            }
            catch { }
        }

        internal static void EnsureRemoteItemGridSafety(InventoryData inv, HumanCharacterController dropFallbackPlayer, HashSet<IntPtr> visited = null, int depth = 0)
        {
            if (inv == null || inv.itemList == null || depth > 2) return;
            if (visited != null && !visited.Add(inv.Pointer)) return;

            bool firstCheckForInv = _migratedRemoteInvPtrs.Add(inv.Pointer);
            if (!firstCheckForInv && depth == 0)
            {
                // Even if container root was checked, sub-bags added/opened later might need depth inspection on first encounter.
                // Fast exit when no nested inventories need inspection.
            }

            List<ItemData> remotes = null;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it == null || it.itemId < 0) continue;
                if (it.inventoryData != null && depth < 2)
                {
                    EnsureRemoteItemGridSafety(it.inventoryData, dropFallbackPlayer, visited, depth + 1);
                }
                if (firstCheckForInv && it.itemId == REMOTE_ITEM_ID && it.itemNumberFloat > 0.001f)
                {
                    if (remotes == null) remotes = new List<ItemData>(2);
                    remotes.Add(it);
                }
            }

            if (!firstCheckForInv || remotes == null || remotes.Count == 0) return;

            var im = ItemManager.instance;
            var gc = GameController.instance;
            var pDrop = dropFallbackPlayer ?? gc?.playerCharacter;

            for (int r = 0; r < remotes.Count; r++)
            {
                var rem = remotes[r];
                if (rem == null) continue;

                Vector2Int rc = rem.inventoryCoordinate;
                int rw = rem.rotateFlag ? 2 : 1;
                int rh = rem.rotateFlag ? 1 : 2;
                bool conflict = rc.x < 0 || rc.y < 0 || inv.inventorySizeX <= 0 || inv.inventorySizeY <= 0 ||
                                (rc.x + rw > inv.inventorySizeX) || (rc.y + rh > inv.inventorySizeY);

                if (!conflict)
                {
                    for (int j = 0; j < inv.itemList.Count; j++)
                    {
                        var other = inv.itemList[j];
                        if (other == null || other.itemId < 0 || other.Pointer == rem.Pointer) continue;
                        Vector2Int oc = other.inventoryCoordinate;
                        int ow = 1, oh = 1;
                        try
                        {
                            var oa = im != null ? im.FindItemAttrById(other.itemId) : null;
                            if (oa != null)
                            {
                                ow = Mathf.Max(1, other.rotateFlag ? oa.itemSize.y : oa.itemSize.x);
                                oh = Mathf.Max(1, other.rotateFlag ? oa.itemSize.x : oa.itemSize.y);
                            }
                        }
                        catch { }

                        if (rc.x < oc.x + ow && rc.x + rw > oc.x && rc.y < oc.y + oh && rc.y + rh > oc.y)
                        {
                            conflict = true;
                            break;
                        }
                    }
                }

                if (!conflict) continue;

                try
                {
                    inv.RemoveItem(rem, false);
                    inv.SetOccupyDataDirty();
                    inv.EnsureOccupyData();

                    rem.rotateFlag = false;
                    bool placed = false;
                    try { placed = inv.TryAddItemWithoutChangeItem(rem); } catch { placed = false; }
                    if (!placed)
                    {
                        rem.rotateFlag = true;
                        try { placed = inv.TryAddItemWithoutChangeItem(rem); } catch { placed = false; }
                    }
                    if (!placed)
                    {
                        rem.rotateFlag = false;
                        try { placed = inv.TryAddItem(rem, false, false); } catch { placed = false; }
                    }

                    if (!placed && gc != null && pDrop != null)
                    {
                        bool movedToOtherBag = false;
                        try
                        {
                            if (pDrop.characterData != null && inv.Pointer != pDrop.characterData.inventoryData?.Pointer)
                            {
                                movedToOtherBag = gc.AddItemToPlayer(rem, false);
                            }
                        }
                        catch { movedToOtherBag = false; }

                        if (!movedToOtherBag)
                        {
                            sbyte dropZ = pDrop.characterData != null ? pDrop.characterData.zLevel : (sbyte)0;
                            gc.DropItem(rem, pDrop.transform.position, 0f, 0f, false, 0f, ZedZone.Net.NetZLayers.DropLayerOf(dropZ), 0);
                            RvManager.ShowToast(RvL10n.L(
                                "【房车遥控器】已升级为 1×2 格，原格位空间不足，已安全放到脚下避免重叠！",
                                "【房車遙控器】已升級為 1×2 格，原格位空間不足，已安全放到腳下避免重疊！",
                                "[RV Remote] Upgraded to 1x2 slots; current bag was tight so it was dropped safely at your feet!"), true);
                        }
                        else
                        {
                            RvManager.ShowToast(RvL10n.L(
                                "【房车遥控器】已升级为 1×2 格，已为你自动顺延挪至可用空位。",
                                "【房車遙控器】已升級為 1×2 格，已為你自動順延挪至可用空位。",
                                "[RV Remote] Upgraded to 1x2 slots and automatically relocated to an open bag slot."));
                        }
                    }
                    else if (placed)
                    {
                        try { inv.SetOccupyDataDirty(); inv.EnsureOccupyData(); inv.onChangeAction?.Invoke(inv); } catch { }
                    }
                }
                catch { }
            }
        }

        internal static string FormatRelativeDirection(Vector2 delta)
        {
            if (delta.sqrMagnitude < 16f)
                return RvL10n.L("脚边", "腳邊", "Nearby");

            float deg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
            if (deg < 0f) deg += 360f;
            int idx = Mathf.RoundToInt(deg / 45f) % 8;
            switch (idx)
            {
                case 0: return RvL10n.L("正东", "正東", "E");
                case 1: return RvL10n.L("东北", "東北", "NE");
                case 2: return RvL10n.L("正北", "正北", "N");
                case 3: return RvL10n.L("西北", "西北", "NW");
                case 4: return RvL10n.L("正西", "正西", "W");
                case 5: return RvL10n.L("西南", "西南", "SW");
                case 6: return RvL10n.L("正南", "正南", "S");
                default: return RvL10n.L("东南", "東南", "SE");
            }
        }

        private struct RvTooltipEntry
        {
            public string Name;
            public string LockTag;
            public string IslandBadge;
            public bool OnCurrentIsland;
            public bool IsLoaded;
            public bool HasPos;
            public Vector2 Pos;
            public float Dist;
            public bool EngineOn;
            public float FuelPct;
            public float HullPct;
            public float BatteryWh;
            public float WaterLiters;
            public string ModeLabel;
        }

        internal static string AppendLiveRvTelemetryToRemoteTooltip(string baseDetail)
        {
            try
            {
                var player = GameController.instance?.playerCharacter;
                bool hasPlayer = player != null;
                Vector2 pPos = hasPlayer ? (Vector2)player.transform.position : Vector2.zero;
                RvStatePersistence.GetCurrentIslandContext(out string curMapId, out int curIslandIdx, out bool curOnSecond);

                var liveList = new List<RvVehicleAttachment>(8);
                RvManager.GetAllLiveRvs(liveList, player);
                var seenUids = new HashSet<string>(StringComparer.Ordinal);
                var entries = new List<RvTooltipEntry>(8);

                for (int i = 0; i < liveList.Count; i++)
                {
                    var rv = liveList[i];
                    if (rv == null || rv.Vehicle == null || rv.Record == null) continue;
                    if (!string.IsNullOrEmpty(rv.Uid)) seenUids.Add(rv.Uid);

                    var rec = rv.Record;
                    if (rec.LastIslandIndex < 0 && string.IsNullOrEmpty(rec.LastMapId))
                        RvStatePersistence.StampRecordCurrentIsland(rec);

                    Vector2 pos = rv.Vehicle.transform.position;
                    float dist = hasPlayer ? Vector2.Distance(pPos, pos) : -1f;
                    string lockTag = !RvSecuritySystem.CanLocalPlayerAccess(rv, out _)
                        ? RvL10n.L(" [已锁·无权限]", " [已鎖·無權限]", " [Locked·Denied]")
                        : (rec.IsSecurityLocked ? RvL10n.L(" [已锁]", " [已鎖]", " [Locked]") : "");

                    bool isExpanded = rv.CabinCtrl != null && rv.CabinCtrl.IsSlideOutExpanded;
                    string modeLbl;
                    if (rv.IsRemoteAutopilotActive)
                        modeLbl = RvL10n.L("自动寻路中", "自動尋路中", "Autopilot");
                    else if (rv.IsManualRcDrivingActive)
                        modeLbl = RvL10n.L("遥控挪车中", "遙控挪車中", "RC Active");
                    else if (isExpanded)
                        modeLbl = RvL10n.L("拓展舱展开", "拓展艙展開", "Slide-Out Open");
                    else if (rv.IsParked)
                        modeLbl = RvL10n.L("驻车居室模式", "駐車居室模式", "Parked Cabin");
                    else
                        modeLbl = RvL10n.L("行居待命", "行居待機", "Ready");

                    entries.Add(new RvTooltipEntry
                    {
                        Name = rv.GetShortDisplayTitle(),
                        LockTag = lockTag,
                        IslandBadge = RvStatePersistence.GetRecordIslandBadge(rec),
                        OnCurrentIsland = true,
                        IsLoaded = true,
                        HasPos = true,
                        Pos = pos,
                        Dist = dist >= 0f ? dist : float.MaxValue,
                        EngineOn = rv.IsEngineRunning(),
                        FuelPct = rv.GetFuelPercent(),
                        HullPct = rv.GetHullPercent(),
                        BatteryWh = rec.BatteryWh,
                        WaterLiters = rec.CleanWaterLiters,
                        ModeLabel = modeLbl
                    });
                }

                var store = RvStatePersistence.CurrentStore;
                if (store?.Records != null)
                {
                    foreach (var kv in store.Records)
                    {
                        var rec = kv.Value;
                        if (rec == null || string.IsNullOrEmpty(kv.Key)) continue;
                        if (seenUids.Contains(kv.Key)) continue;

                        string fallbackName = rec.Kind == RvKind.HeavyExpandable
                            ? RvL10n.L("重工领航者(重型)", "重工領航者(重型)", "Heavy RV (Heavy)")
                            : RvL10n.L("轻型露营房车(轻型)", "輕型露營房車(輕型)", "Light Camper (Light)");
                        string dispName = !string.IsNullOrEmpty(rec.CustomName) ? rec.CustomName : fallbackName;
                        string lockTag = rec.IsSecurityLocked ? RvL10n.L(" [已锁]", " [已鎖]", " [Locked]") : "";
                        bool onCurIsland = RvStatePersistence.IsRecordOnCurrentIsland(rec, curMapId, curIslandIdx, curOnSecond);
                        string islandBadge = RvStatePersistence.GetRecordIslandBadge(rec);

                        bool hasPos = false;
                        Vector2 pos = Vector2.zero;
                        if (rec.HasLastWorldPos)
                        {
                            hasPos = true;
                            pos = new Vector2(rec.LastWorldX, rec.LastWorldY);
                        }
                        else if (rec.IsParked && (Mathf.Abs(rec.ParkedX) > 0.01f || Mathf.Abs(rec.ParkedY) > 0.01f))
                        {
                            hasPos = true;
                            pos = new Vector2(rec.ParkedX, rec.ParkedY);
                        }

                        float dist = (onCurIsland && hasPos && hasPlayer) ? Vector2.Distance(pPos, pos) : float.MaxValue;
                        entries.Add(new RvTooltipEntry
                        {
                            Name = dispName,
                            LockTag = lockTag,
                            IslandBadge = islandBadge,
                            OnCurrentIsland = onCurIsland,
                            IsLoaded = false,
                            HasPos = hasPos,
                            Pos = pos,
                            Dist = dist,
                            EngineOn = false,
                            FuelPct = rec.LastFuelPct,
                            HullPct = rec.LastHullPct,
                            BatteryWh = rec.BatteryWh,
                            WaterLiters = rec.CleanWaterLiters,
                            ModeLabel = onCurIsland
                                ? RvL10n.L("远方休眠", "遠方休眠", "Unloaded")
                                : RvL10n.L("停放于其他岛屿", "停放於其他島嶼", "Other Island")
                        });
                    }
                }

                entries.Sort((a, b) =>
                {
                    int cmp = b.OnCurrentIsland.CompareTo(a.OnCurrentIsland);
                    if (cmp != 0) return cmp;
                    cmp = b.IsLoaded.CompareTo(a.IsLoaded);
                    if (cmp != 0) return cmp;
                    return a.Dist.CompareTo(b.Dist);
                });

                var sb = new System.Text.StringBuilder(512);
                if (!string.IsNullOrEmpty(baseDetail)) sb.Append(baseDetail);
                sb.Append("\n\n<color=#FFBA42><b>");
                sb.Append(RvL10n.L("【智能车钥匙 · 房车车队实时遥测】", "【智慧車鑰匙 · 房車車隊即時遙測】", "[Smart Key · Fleet Live Telemetry]"));
                sb.Append("</b></color>");

                if (entries.Count == 0)
                {
                    sb.Append("\n<color=#B8C0CC>");
                    sb.Append(RvL10n.L("暂无已登记房车。走近房车即可自动绑定，或在拼装台制造。", "暫無已登記房車。走近房車即可自動綁定，或在拼裝台製造。", "No registered RV yet. Approach an RV to bind or build one at Assembly Pad."));
                    sb.Append("</color>");
                    return sb.ToString();
                }

                int maxShow = Mathf.Min(4, entries.Count);
                for (int i = 0; i < maxShow; i++)
                {
                    var e = entries[i];
                    string badgeColor = e.OnCurrentIsland ? "#8BE9FD" : "#8B949E";
                    sb.Append($"\n<color=#FFFFFF><b>▪ </b></color><color={badgeColor}>{e.IslandBadge}</color> <color=#FFFFFF><b>");
                    sb.Append(e.Name);
                    sb.Append("</b></color>");
                    if (!string.IsNullOrEmpty(e.LockTag))
                    {
                        sb.Append("<color=#FF9E64>");
                        sb.Append(e.LockTag);
                        sb.Append("</color>");
                    }

                    if (!e.OnCurrentIsland)
                    {
                        if (e.HasPos)
                            sb.Append($"  <color=#8B949E>[{RvL10n.L("停放于其他岛屿", "停放於其他島嶼", "Other Island")}] ({e.Pos.x:F0}, {e.Pos.y:F0})</color>");
                        else
                            sb.Append($"  <color=#8B949E>[{RvL10n.L("停放于其他岛屿", "停放於其他島嶼", "Other Island")}]</color>");
                    }
                    else if (e.HasPos)
                    {
                        string dirStr = hasPlayer ? FormatRelativeDirection(e.Pos - pPos) : "";
                        string distStr = (hasPlayer && e.Dist < float.MaxValue * 0.5f) ? $" {e.Dist:F0}m" : "";
                        if (e.IsLoaded)
                            sb.Append($"  <color=#7EE787>{dirStr}{distStr}</color> <color=#9AA5B4>({e.Pos.x:F0}, {e.Pos.y:F0})</color>");
                        else
                            sb.Append($"  <color=#FFBA42>[{RvL10n.L("远方休眠", "遠方休眠", "Far")}]</color> <color=#B8C0CC>{dirStr}{distStr} ({e.Pos.x:F0}, {e.Pos.y:F0})</color>");
                    }
                    else
                    {
                        sb.Append($"  <color=#FFBA42>[{RvL10n.L("远方休眠·坐标待同步", "遠方休眠·座標待同步", "Far·No Coords")}]</color>");
                    }

                    sb.Append("\n  ");
                    if (e.IsLoaded)
                    {
                        string engTag = e.EngineOn
                            ? $"<color=#7EE787>{RvL10n.L("引擎运转", "引擎運轉", "Engine ON")}</color>"
                            : $"<color=#B8C0CC>{RvL10n.L("已熄火", "已熄火", "Engine OFF")}</color>";
                        string fuelCol = e.FuelPct <= 15f ? "#FF7B72" : "#D2DCE6";
                        string hullCol = e.HullPct <= 35f ? "#FF7B72" : "#D2DCE6";
                        sb.Append(RvL10n.L(
                            $"{engTag} | <color={fuelCol}>油 {e.FuelPct:F0}%</color> | <color={hullCol}>耐久 {e.HullPct:F0}%</color> | 电 {e.BatteryWh:F0}Wh | 水 {e.WaterLiters:F0}L | {e.ModeLabel}",
                            $"{engTag} | <color={fuelCol}>油 {e.FuelPct:F0}%</color> | <color={hullCol}>耐久 {e.HullPct:F0}%</color> | 電 {e.BatteryWh:F0}Wh | 水 {e.WaterLiters:F0}L | {e.ModeLabel}",
                            $"{engTag} | <color={fuelCol}>Fuel {e.FuelPct:F0}%</color> | <color={hullCol}>Hull {e.HullPct:F0}%</color> | Bat {e.BatteryWh:F0}Wh | H2O {e.WaterLiters:F0}L | {e.ModeLabel}"));
                    }
                    else
                    {
                        string fPart = e.FuelPct >= 0f ? RvL10n.L($" | 油 {e.FuelPct:F0}%", $" | 油 {e.FuelPct:F0}%", $" | Fuel {e.FuelPct:F0}%") : "";
                        string hPart = e.HullPct >= 0f ? RvL10n.L($" | 耐久 {e.HullPct:F0}%", $" | 耐久 {e.HullPct:F0}%", $" | Hull {e.HullPct:F0}%") : "";
                        sb.Append("<color=#9AA5B4>");
                        sb.Append(RvL10n.L(
                            $"引擎休眠{fPart}{hPart} | 电 {e.BatteryWh:F0}Wh | 水 {e.WaterLiters:F0}L",
                            $"引擎休眠{fPart}{hPart} | 電 {e.BatteryWh:F0}Wh | 水 {e.WaterLiters:F0}L",
                            $"Sleeping{fPart}{hPart} | Bat {e.BatteryWh:F0}Wh | H2O {e.WaterLiters:F0}L"));
                        sb.Append("</color>");
                    }
                }

                if (entries.Count > maxShow)
                {
                    int more = entries.Count - maxShow;
                    sb.Append($"\n<color=#9AA5B4>");
                    sb.Append(RvL10n.L($"…另有 {more} 辆房车（使用遥控器打开终端翻页查看）", $"…另有 {more} 輛房車（使用遙控器打開終端翻頁查看）", $"…and {more} more RV(s) in Remote Terminal"));
                    sb.Append("</color>");
                }

                return sb.ToString();
            }
            catch
            {
                return baseDetail;
            }
        }
    }
}
