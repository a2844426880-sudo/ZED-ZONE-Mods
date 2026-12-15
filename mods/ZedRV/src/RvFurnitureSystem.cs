using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ZedRV
{
    internal enum RvFurnFunc
    {
        SleepBed = 0,
        SofaBed = 1,
        CookingStove = 2,
        MiniFridge = 3,
        WaterPurifier = 4,
        ComfortRug = 5,
        SucculentPot = 6,
        StorageLocker = 7,
        GunCabinet = 8,
        Workbench = 9,
        InverterCabinet = 10,
        MiniHvac = 11,
        AmberSconce = 12,
        Sandbag = 13,
        Searchlight = 14,
        AdvancedWorkbench = 15,
        AdvancedKitchen = 16,
    }

    internal sealed class RvFurnDef
    {
        public int Id;
        public string NameCn;
        public string NameTw;
        public string NameEn;
        public string DescCn;
        public string DescTw;
        public string DescEn;
        public string SpriteName;
        public RvFurnFunc Func;
        public Vector2 AttrCollider; // Vanilla GetPlaceCheckBox = attr.colliderSize * 0.5f
        public Vector2 LiveColHoriz; // BoxCollider2D size when dir=0/1
        public Vector2 LiveColVert;  // BoxCollider2D size when dir=2/3
        public float Hp;
        public float Weight;
        public bool Crossable;
        public bool IsContainer;
        public Vector2Int ContainerSize;
        public bool IsFridge;
        public bool IsProduction;
        public float Wattage;
        public int[] DismantleDrops;
        public RvIngredientSpec[] Recipe;

        internal string GetName() => RvL10n.L(NameCn, NameTw, NameEn);
        internal string GetDesc() => RvL10n.L(DescCn, DescTw, DescEn);
    }

    internal static class RvFurnitureSystem
    {
        private static readonly RvIngredientSpec[] SpecsBed =
        {
            RvCatalogAndAssets.Mat(0, 6, null, 4, "木材", "木材", "Wood"),
            RvCatalogAndAssets.Mat(59, 2, "xiyue.industry.ingot.spring_steel", 1, "金属板材 / 弹簧钢锭", "金屬板材 / 彈簧鋼錠", "Metal Sheet / Spring Steel"),
            RvCatalogAndAssets.Mat(35, 2, "xiyue.industry.chem.aramid_fiber", 2, "弹簧 / 芳纶纤维", "彈簧 / 芳綸纖維", "Spring / Aramid Fiber"),
        };
        private static readonly RvIngredientSpec[] SpecsSofa =
        {
            RvCatalogAndAssets.Mat(0, 6, null, 4, "木材", "木材", "Wood"),
            RvCatalogAndAssets.Mat(35, 4, "xiyue.industry.ingot.spring_steel", 2, "弹簧 / 弹簧钢锭", "彈簧 / 彈簧鋼錠", "Spring / Spring Steel"),
            RvCatalogAndAssets.Mat(34, 2, "xiyue.industry.chem.vulcanized_rubber", 2, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
        };
        private static readonly RvIngredientSpec[] SpecsKitchen =
        {
            RvCatalogAndAssets.Mat(59, 4, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
            RvCatalogAndAssets.Mat(8, 4, "xiyue.industry.ingot.brass", 2, "铁块 / 军工黄铜锭", "鐵塊 / 軍工黃銅錠", "Iron / Military Brass"),
            RvCatalogAndAssets.Mat(13, 2, "xiyue.industry.part.hv_cable", 1, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
        };
        private static readonly RvIngredientSpec[] SpecsFridge =
        {
            RvCatalogAndAssets.Mat(59, 4, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
            RvCatalogAndAssets.Mat(61, 2, "xiyue.industry.part.precision_gearbox", 1, "机械元件 / 精密齿轮组", "機械元件 / 精密齒輪組", "Mechanical Part / Gearbox"),
            RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.vulcanized_rubber", 2, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
            RvCatalogAndAssets.Mat(13, 3, "xiyue.industry.part.pcb_board", 1, "铜丝 / PCB基板", "銅絲 / PCB基板", "Copper Wire / PCB Board"),
        };
        private static readonly RvIngredientSpec[] SpecsPurifier =
        {
            RvCatalogAndAssets.Mat(59, 3, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
            RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.vulcanized_rubber", 2, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
            RvCatalogAndAssets.Mat(28, 1, "xiyue.industry.part.silicon_wafer", 1, "玻璃 / 单晶硅晶圆", "玻璃 / 單晶矽晶圓", "Glass / Silicon Wafer"),
            RvCatalogAndAssets.Mat(13, 2, null, 2, "铜丝", "銅絲", "Copper Wire"),
        };
        private static readonly RvIngredientSpec[] SpecsRug =
        {
            RvCatalogAndAssets.Mat(0, 2, null, 1, "木材", "木材", "Wood"),
            RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.aramid_fiber", 2, "塑料 / 芳纶纤维", "塑膠 / 芳綸纖維", "Plastic / Aramid Fiber"),
        };
        private static readonly RvIngredientSpec[] SpecsCompactRug =
        {
            RvCatalogAndAssets.Mat(0, 1, null, 1, "木材", "木材", "Wood"),
            RvCatalogAndAssets.Mat(34, 3, "xiyue.industry.chem.aramid_fiber", 1, "塑料 / 芳纶纤维", "塑膠 / 芳綸纖維", "Plastic / Aramid Fiber"),
        };
        private static readonly RvIngredientSpec[] SpecsSucculent =
        {
            RvCatalogAndAssets.Mat(0, 1, null, 1, "木材", "木材", "Wood"),
            RvCatalogAndAssets.Mat(28, 1, "xiyue.industry.part.silicon_wafer", 1, "玻璃 / 晶圆", "玻璃 / 晶圓", "Glass / Silicon Wafer"),
            RvCatalogAndAssets.Mat(34, 1, null, 1, "塑料", "塑膠", "Plastic"),
        };
        private static readonly RvIngredientSpec[] SpecsLocker =
        {
            RvCatalogAndAssets.Mat(59, 4, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 航空硬铝锭", "金屬板材 / 航空硬鋁錠", "Metal Sheet / Duralumin"),
            RvCatalogAndAssets.Mat(0, 4, "xiyue.industry.part.precision_gearbox", 1, "木材 / 精密齿轮组", "木材 / 精密齒輪組", "Wood / Gearbox"),
        };
        private static readonly RvIngredientSpec[] SpecsGunCab =
        {
            RvCatalogAndAssets.Mat(59, 6, "xiyue.industry.ingot.spring_steel", 2, "金属板材 / 弹簧钢锭", "金屬板材 / 彈簧鋼錠", "Metal Sheet / Spring Steel"),
            RvCatalogAndAssets.Mat(66, 2, "xiyue.industry.part.composite_armor_plate", 2, "合金板材 / 复合装甲板", "合金板材 / 複合裝甲板", "Alloy Plate / Composite Armor"),
            RvCatalogAndAssets.Mat(29, 2, "xiyue.industry.part.precision_gearbox", 1, "精密零件 / 齿轮组", "精密零件 / 齒輪組", "Precision Part / Gearbox"),
        };
        private static readonly RvIngredientSpec[] SpecsWorkbench =
        {
            RvCatalogAndAssets.Mat(59, 6, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 硬铝锭", "金屬板材 / 硬鋁錠", "Metal Sheet / Duralumin"),
            RvCatalogAndAssets.Mat(61, 4, "xiyue.industry.part.precision_gearbox", 2, "机械元件 / 齿轮组", "機械元件 / 齒輪組", "Mechanical Part / Gearbox"),
            RvCatalogAndAssets.Mat(29, 2, "xiyue.industry.ingot.tungsten_carbide", 1, "精密零件 / 碳化钨锭", "精密零件 / 碳化鎢錠", "Precision Part / Tungsten Carbide"),
        };
        private static readonly RvIngredientSpec[] SpecsInverter =
        {
            RvCatalogAndAssets.Mat(59, 4, null, 4, "金属板材", "金屬板材", "Metal Sheet"),
            RvCatalogAndAssets.Mat(13, 6, "xiyue.industry.part.hv_cable", 3, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
            RvCatalogAndAssets.Mat(85, 1, "xiyue.industry.part.pcb_board", 2, "电瓶 / PCB基板", "電瓶 / PCB基板", "Car Battery / PCB Board"),
            RvCatalogAndAssets.Mat(29, 2, "xiyue.industry.part.silicon_wafer", 2, "精密零件 / 单晶硅晶圆", "精密零件 / 單晶矽晶圓", "Precision Part / Silicon Wafer"),
        };
        private static readonly RvIngredientSpec[] SpecsHvac =
        {
            RvCatalogAndAssets.Mat(59, 4, "xiyue.industry.ingot.duralumin", 2, "金属板材 / 硬铝锭", "金屬板材 / 硬鋁錠", "Metal Sheet / Duralumin"),
            RvCatalogAndAssets.Mat(13, 4, "xiyue.industry.part.hv_cable", 2, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
            RvCatalogAndAssets.Mat(61, 3, "xiyue.industry.part.pcb_board", 1, "机械元件 / PCB基板", "機械元件 / PCB基板", "Mechanical Part / PCB Board"),
            RvCatalogAndAssets.Mat(34, 2, "xiyue.industry.chem.vulcanized_rubber", 1, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
        };
        private static readonly RvIngredientSpec[] SpecsSconce =
        {
            RvCatalogAndAssets.Mat(8, 1, "xiyue.industry.ingot.brass", 1, "铁块 / 黄铜锭", "鐵塊 / 黃銅錠", "Iron / Brass Ingot"),
            RvCatalogAndAssets.Mat(28, 1, "xiyue.industry.part.silicon_wafer", 1, "玻璃 / 晶圆", "玻璃 / 晶圓", "Glass / Silicon Wafer"),
            RvCatalogAndAssets.Mat(13, 2, "xiyue.industry.part.hv_cable", 1, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
        };
        private static readonly RvIngredientSpec[] SpecsSandbag =
        {
            RvCatalogAndAssets.Mat(0, 4, null, 2, "木材", "木材", "Wood"),
            RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.aramid_fiber", 2, "塑料 / 芳纶纤维", "塑膠 / 芳綸纖維", "Plastic / Aramid Fiber"),
            RvCatalogAndAssets.Mat(8, 2, "xiyue.industry.part.composite_armor_plate", 1, "铁块 / 复合装甲板", "鐵塊 / 複合裝甲板", "Iron / Composite Armor"),
        };
        private static readonly RvIngredientSpec[] SpecsSearchlight =
        {
            RvCatalogAndAssets.Mat(59, 3, null, 3, "金属板材", "金屬板材", "Metal Sheet"),
            RvCatalogAndAssets.Mat(28, 2, "xiyue.industry.part.silicon_wafer", 2, "玻璃 / 单晶硅晶圆", "玻璃 / 單晶矽晶圓", "Glass / Silicon Wafer"),
            RvCatalogAndAssets.Mat(13, 3, "xiyue.industry.part.hv_cable", 2, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
            RvCatalogAndAssets.Mat(65, 2, "xiyue.industry.part.pcb_board", 1, "灯泡 / PCB基板", "燈泡 / PCB基板", "Light Bulb / PCB Board"),
        };
        internal static readonly RvIngredientSpec[] SpecsUpgradeWorkbench =
        {
            RvCatalogAndAssets.Mat(61, 4, "xiyue.industry.part.precision_gearbox", 2, "机械元件 / 精密齿轮组", "機械元件 / 精密齒輪組", "Mechanical Part / Gearbox"),
            RvCatalogAndAssets.Mat(29, 3, "xiyue.industry.part.pcb_board", 2, "精密零件 / 军规PCB基板", "精密零件 / 軍規PCB基板", "Precision Part / PCB Board"),
            RvCatalogAndAssets.Mat(59, 4, "xiyue.industry.ingot.tungsten_carbide", 2, "金属板材 / 碳化钨锭", "金屬板材 / 碳化鎢錠", "Metal Sheet / Tungsten Carbide"),
            RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.vulcanized_rubber", 2, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
        };
        internal static readonly RvIngredientSpec[] SpecsUpgradeKitchen =
        {
            RvCatalogAndAssets.Mat(28, 3, "xiyue.industry.part.silicon_wafer", 2, "玻璃 / 单晶硅晶圆", "玻璃 / 單晶矽晶圓", "Glass / Silicon Wafer"),
            RvCatalogAndAssets.Mat(29, 2, "xiyue.industry.part.pcb_board", 1, "精密零件 / 军规PCB基板", "精密零件 / 軍規PCB基板", "Precision Part / PCB Board"),
            RvCatalogAndAssets.Mat(34, 4, "xiyue.industry.chem.vulcanized_rubber", 2, "塑料 / 硫化橡胶", "塑膠 / 硫化橡膠", "Plastic / Vulcanized Rubber"),
            RvCatalogAndAssets.Mat(13, 4, "xiyue.industry.part.hv_cable", 2, "铜丝 / 高导电缆", "銅絲 / 高導電纜", "Copper Wire / HV Cable"),
        };

        internal static readonly RvFurnDef[] Defs =
        {
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_FOLDING_BED_ID,
                NameCn = "房车折叠壁床", NameTw = "房車折疊壁床", NameEn = "RV Folding Wall Bed",
                DescCn = "省空间的折叠行军单人床（4方向可旋转，[B]键建造）。支持随时小憩、完整睡眠恢复与设为联机重生点。",
                DescTw = "省空間的折疊行軍單人床（4方向可旋轉，[B]鍵建造）。支援隨時小憩、完整睡眠恢復與設為連線重生點。",
                DescEn = "Compact 4-way folding cot for RVs and shelters. Supports napping, full sleep recovery, and co-op respawn anchor.",
                SpriteName = "RvFoldingBed", Func = RvFurnFunc.SleepBed,
                AttrCollider = new Vector2(2.3f, 3.4f), LiveColHoriz = new Vector2(1.10f, 1.65f), LiveColVert = new Vector2(1.65f, 1.10f),
                Hp = 280f, Weight = 24f, DismantleDrops = new[] { 0, 0, 59 }, Recipe = SpecsBed,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_DINETTE_SOFABED_ID,
                NameCn = "卡座温馨沙发床", NameTw = "卡座溫馨沙發床", NameEn = "Dinette Sofa Bed",
                DescCn = "房车会客卡座兼折叠床（4方向可旋转，[B]键建造）。靠近按 [F] 真实落座小憩缓疲劳，按 [T] 正式睡觉与设重生点。",
                DescTw = "房車會客卡座兼折疊床（4方向可旋轉，[B]鍵建造）。靠近按 [F] 真實落座小憩緩疲勞，按 [T] 正式睡覺與設重生點。",
                DescEn = "4-way cozy dinette lounge & sleeper sofa. Press [F] to sit & rest, or [T] to sleep overnight and set respawn anchor.",
                SpriteName = "RvDinetteSofabed", Func = RvFurnFunc.SofaBed,
                AttrCollider = new Vector2(3.4f, 2.2f), LiveColHoriz = new Vector2(1.65f, 1.05f), LiveColVert = new Vector2(1.05f, 1.65f),
                Hp = 300f, Weight = 28f, DismantleDrops = new[] { 0, 0, 35, 34 }, Recipe = SpecsSofa,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID,
                NameCn = "车载一体迷你灶台", NameTw = "車載一體迷你灶台", NameEn = "Mini RV Kitchenette",
                DescCn = "集燃气炉灶与不锈钢水槽于一体的紧凑厨台（4方向可旋转）。按 [F] 做饭烧水；靠近按 [T] 耗材可原地升阶为四合一全能生化厨药台（烹饪/制药/化学化工/罐头封装）！",
                DescTw = "集燃氣爐灶與不鏽鋼水槽於一體的緊湊廚台（4方向可旋轉）。按 [F] 做飯燒水；靠近按 [T] 耗材可原地升階為四合一全能生化廚藥檯（烹飪/製藥/化學化工/罐頭封裝）！",
                DescEn = "Compact 4-way RV stove & sink. Press [F] to cook, or [T] to upgrade in-place into a 4-in-1 Bio-Chem & Culinary Station (Cook/Med/Chem/Canning).",
                SpriteName = "RvMiniKitchenette", Func = RvFurnFunc.CookingStove,
                AttrCollider = new Vector2(3.3f, 2.6f), LiveColHoriz = new Vector2(1.60f, 1.28f), LiveColVert = new Vector2(1.28f, 1.60f),
                Hp = 360f, Weight = 32f, DismantleDrops = new[] { 59, 59, 8 }, Recipe = SpecsKitchen,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_MINI_FRIDGE_ID,
                NameCn = "嵌入式迷你车载冰箱", NameTw = "嵌入式迷你車載冰箱", NameEn = "Mini RV Fridge",
                DescCn = "10×14 大容量保鲜车载冰箱（4方向可旋转，可按 [T] 最高扩容至 14×28）。放在房车内由车载太阳能微网免拉线供电保鲜，兼容仓储与烹饪终端！",
                DescTw = "10×14 大容量保鮮車載冰箱（4方向可旋轉，可按 [T] 最高擴容至 14×28）。放在房車內由車載太陽能微網免拉線供電保鮮，相容倉儲與烹飪終端！",
                DescEn = "10x14 4-way preservation fridge (expandable up to 14x28 via [T]). Powered by the RV solar micro-grid & linked to crafting stations.",
                SpriteName = "RvMiniFridge", Func = RvFurnFunc.MiniFridge,
                AttrCollider = new Vector2(2.2f, 2.5f), LiveColHoriz = new Vector2(1.08f, 1.25f), LiveColVert = new Vector2(1.25f, 1.08f),
                Hp = 320f, Weight = 30f, IsContainer = true, ContainerSize = new Vector2Int(10, 14), IsFridge = true,
                IsProduction = true, Wattage = 35f, DismantleDrops = new[] { 59, 59, 34 }, Recipe = SpecsFridge,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_WATER_PURIFIER_ID,
                NameCn = "车载雨水净水过滤器", NameTw = "車載雨水淨水過濾器", NameEn = "RV Rainwater Purifier",
                DescCn = "自动蓄水渗滤洁净饮用水的装置（4方向可旋转，储水 120L）。按 [F] 可直接畅饮或给当前房车水箱注水，雨雪天自动加速集水。",
                DescTw = "自動蓄水滲濾潔淨飲用水的裝置（4方向可旋轉，儲水 120L）。按 [F] 可直接暢飲或給當前房車水箱注水，雨雪天自動加速集水。",
                DescEn = "4-way compact purifier (120L tank). Press [F] to drink clean water or transfer water to your parked RV.",
                SpriteName = "RvWaterPurifier", Func = RvFurnFunc.WaterPurifier,
                AttrCollider = new Vector2(2.4f, 2.4f), LiveColHoriz = new Vector2(1.15f, 1.15f), LiveColVert = new Vector2(1.15f, 1.15f),
                Hp = 300f, Weight = 24f, DismantleDrops = new[] { 59, 34, 13 }, Recipe = SpecsPurifier,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_WOVEN_RUG_ID,
                NameCn = "温馨编织小地毯", NameTw = "溫馨編織小地毯", NameEn = "Cozy Woven Rug",
                DescCn = "横/竖 4 向可踩穿温馨地毯，完全不挡人物走位。站在其上能柔和舒缓疲劳与紧张情绪。",
                DescTw = "橫/豎 4 向可踩穿溫馨地毯，完全不擋人物走位。站在其上能柔和舒緩疲勞與緊張情緒。",
                DescEn = "Walkable 4-way cozy woven rug with zero collision. Gently eases fatigue and stress while standing nearby.",
                SpriteName = "RvWovenRug", Func = RvFurnFunc.ComfortRug,
                AttrCollider = new Vector2(3.2f, 1.8f), LiveColHoriz = new Vector2(1.60f, 0.90f), LiveColVert = new Vector2(0.90f, 1.60f),
                Hp = 160f, Weight = 5f, Crossable = true, DismantleDrops = new[] { 34, 34 }, Recipe = SpecsRug,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_SUCCULENT_POT_ID,
                NameCn = "窗台小多肉盆栽", NameTw = "窗台小多肉盆栽", NameEn = "Window Succulent Pot",
                DescCn = "小巧治愈的多肉桌面绿植（4种叶冠角度，超小占地）。走近按 [F] 浇水放松心情，恢复少量精神状态。",
                DescTw = "小巧治癒的多肉桌面綠植（4種葉冠角度，超小佔地）。走近按 [F] 澆水放鬆心情，恢復少量精神狀態。",
                DescEn = "Tiny 4-angle healing potted succulent. Press [F] to tend and gently soothe survivor sanity.",
                SpriteName = "RvSucculentPot", Func = RvFurnFunc.SucculentPot,
                AttrCollider = new Vector2(1.1f, 1.1f), LiveColHoriz = new Vector2(0.55f, 0.55f), LiveColVert = new Vector2(0.55f, 0.55f),
                Hp = 120f, Weight = 2.5f, DismantleDrops = new[] { 0, 28 }, Recipe = SpecsSucculent,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_WALL_LOCKER_ID,
                NameCn = "墙面壁挂储物吊柜", NameTw = "牆面壁掛儲物吊櫃", NameEn = "Wall-Mount Overhead Locker",
                DescCn = "精巧高墙壁挂储物吊柜（车内自动贴合高墙，零地面占地不挡走道！10×12 起始容量，按 [T] 最高扩容至 14×28，兼容制作调用与仓储终端）。",
                DescTw = "精巧高牆壁掛儲物吊櫃（車內自動貼合高牆，零地面佔地不擋走道！10×12 起始容量，按 [T] 最高擴容至 14×28，相容製作調用與倉儲終端）。",
                DescEn = "Compact upper-wall overhead locker (auto-snaps to RV walls with zero floor space! 10x12 base, expandable to 14x28 via [T], crafting & terminal linked).",
                SpriteName = "RvWallLocker", Func = RvFurnFunc.StorageLocker,
                AttrCollider = new Vector2(3.3f, 1.7f), LiveColHoriz = new Vector2(1.65f, 0.85f), LiveColVert = new Vector2(0.85f, 1.65f),
                Hp = 320f, Weight = 18f, IsContainer = true, ContainerSize = new Vector2Int(10, 12),
                DismantleDrops = new[] { 59, 0, 0 }, Recipe = SpecsLocker,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_GUN_CABINET_ID,
                NameCn = "立式战术枪械展示柜", NameTw = "立式戰術槍械展示櫃", NameEn = "Tactical Gun Cabinet",
                DescCn = "12×16 加固钢制大枪柜（可按 [T] 最高扩容至 14×36，高甲 580HP）。支持改名、车内制造直连与《仓储终端》接入。",
                DescTw = "12×16 加固鋼製大槍櫃（可按 [T] 最高擴容至 14×36，高甲 580HP）。支援改名、車內製造直連與《倉儲終端》接入。",
                DescEn = "Armored 12x16 4-way weapon locker (expandable up to 14x36 via [T], 580 HP). Links to crafting stations & Terminals.",
                SpriteName = "RvGunCabinet", Func = RvFurnFunc.GunCabinet,
                AttrCollider = new Vector2(2.8f, 1.8f), LiveColHoriz = new Vector2(1.38f, 0.88f), LiveColVert = new Vector2(0.88f, 1.38f),
                Hp = 580f, Weight = 42f, IsContainer = true, ContainerSize = new Vector2Int(12, 16),
                DismantleDrops = new[] { 59, 59, 66 }, Recipe = SpecsGunCab,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID,
                NameCn = "折叠精密维修工作台", NameTw = "折疊精密維修工作台", NameEn = "Folding Precision Workbench",
                DescCn = "房车/基地两用折叠工具台（4方向可旋转）。按 [F] 打开标准精密工作台；靠近按 [T] 耗材可原地升阶为六合一精密集成台（工作台/简易车床/高级车床/注塑机/装弹机/3D打印机）！",
                DescTw = "房車/基地兩用折疊工具台（4方向可旋轉）。按 [F] 打開標準精密工作台；靠近按 [T] 耗材可原地升階為六合一精密集成檯（工作檯/簡易車床/高級車床/注塑機/裝彈機/3D列印機）！",
                DescEn = "4-way folding workbench. Press [F] to craft, or [T] to upgrade in-place into a 6-in-1 Multi-Lathe Bench (Workbench/Lathes/Injection Mold/Ammo Loader/3D Printer).",
                SpriteName = "RvFoldingWorkbench", Func = RvFurnFunc.Workbench,
                AttrCollider = new Vector2(2.8f, 2.4f), LiveColHoriz = new Vector2(1.40f, 1.20f), LiveColVert = new Vector2(1.20f, 1.40f),
                Hp = 420f, Weight = 35f, DismantleDrops = new[] { 59, 59, 61 }, Recipe = SpecsWorkbench,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_INVERTER_CABINET_ID,
                NameCn = "壁挂逆变蓄电柜", NameTw = "壁掛逆變蓄電櫃", NameEn = "Wall Inverter Battery Bank",
                DescCn = "精巧高墙壁挂工业逆变蓄电箱（车内自动贴合高墙，零地面占地！每台提供 +180Wh 车载电池扩容，按 [F] 为随身手电与电池充电）。",
                DescTw = "精巧高牆壁掛工業逆變蓄電箱（車內自動貼合高牆，零地面佔地！每台提供 +180Wh 車載電池擴容，按 [F] 為隨身手電與電池充電）。",
                DescEn = "Compact upper-wall inverter battery bank (auto-mounts to RV walls using zero floor space! +180Wh RV battery per unit; press [F] to recharge).",
                SpriteName = "RvInverterCabinet", Func = RvFurnFunc.InverterCabinet,
                AttrCollider = new Vector2(2.2f, 2.3f), LiveColHoriz = new Vector2(1.08f, 1.15f), LiveColVert = new Vector2(1.15f, 1.08f),
                Hp = 380f, Weight = 36f, IsProduction = true, Wattage = 0f,
                DismantleDrops = new[] { 59, 13, 13 }, Recipe = SpecsInverter,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_MINI_HVAC_ID,
                NameCn = "壁挂式迷你冷暖空调", NameTw = "壁掛式迷你冷暖空調", NameEn = "Wall-Mount Mini RV HVAC",
                DescCn = "壁挂式变频冷暖空调（自动贴合车厢高墙，零地面占地不挡路，4方向也可放基地地面）。按 [F] 开关，开启时周围 6.5m 冬暖夏凉。",
                DescTw = "壁掛式變頻冷暖空調（自動貼合車廂高牆，零地面佔地不擋路，4方向也可放基地地面）。按 [F] 開關，開啟時周圍 6.5m 冬暖夏涼。",
                DescEn = "Wall-mounted climate HVAC (auto-snaps to upper RV walls using zero floor space). Toggle [F] for 6.5m heating & cooling.",
                SpriteName = "RvMiniHvac", Func = RvFurnFunc.MiniHvac,
                AttrCollider = new Vector2(3.2f, 1.7f), LiveColHoriz = new Vector2(1.60f, 0.85f), LiveColVert = new Vector2(0.85f, 1.60f),
                Hp = 300f, Weight = 26f, IsProduction = true, Wattage = 55f,
                DismantleDrops = new[] { 59, 13, 61 }, Recipe = SpecsHvac,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_AMBER_SCONCE_ID,
                NameCn = "暖光复古壁灯", NameTw = "暖光復古壁燈", NameEn = "Vintage Amber Wall Sconce",
                DescCn = "柔和暖琥珀色点光照明壁灯（按 [F] 开关）。在房车内可自动贴合挂在车厢实心内壁上（不占地面空间），离开房车闭顶时自动隐藏防漏光。",
                DescTw = "柔和暖琥珀色點光照明壁燈（按 [F] 開關）。在房車內可自動貼合掛在車廂實心內壁上（不佔地面空間），離開房車閉頂時自動隱藏防漏光。",
                DescEn = "Cozy amber Light2D wall lantern (press [F] to toggle). Auto-snaps onto solid RV interior walls using zero floor space; hides when roof closes.",
                SpriteName = "RvAmberSconce", Func = RvFurnFunc.AmberSconce,
                AttrCollider = new Vector2(1.1f, 1.1f), LiveColHoriz = new Vector2(0.55f, 0.55f), LiveColVert = new Vector2(0.55f, 0.55f),
                Hp = 150f, Weight = 4f, DismantleDrops = new[] { 8, 13 }, Recipe = SpecsSconce,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_ROOF_SANDBAG_ID,
                NameCn = "便携战术沙袋矮墙", NameTw = "便攜戰術沙袋矮牆", NameEn = "Tactical Roof Sandbag Wall",
                DescCn = "高防横竖正交低掩体（4方向旋转拼围墙，750HP）。适合摆在重型房车车顶狙击露台与基地四周防线！",
                DescTw = "高防橫豎正交低掩體（4方向旋轉拼圍牆，750HP）。適合擺在重型房車車頂狙擊露台與基地四周防線！",
                DescEn = "4-way orthogonal sandbag barricade (750 HP). Ideal for lining Heavy RV rooftop sniper decks or base perimeters.",
                SpriteName = "RvRoofSandbag", Func = RvFurnFunc.Sandbag,
                AttrCollider = new Vector2(3.3f, 1.4f), LiveColHoriz = new Vector2(1.65f, 0.70f), LiveColVert = new Vector2(0.70f, 1.65f),
                Hp = 750f, Weight = 40f, DismantleDrops = new[] { 0, 34, 8 }, Recipe = SpecsSandbag,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_ROOF_SEARCHLIGHT_ID,
                NameCn = "折叠战术探照灯", NameTw = "折疊戰術探照燈", NameEn = "Folding Tactical Searchlight",
                DescCn = "19.5m 远距高亮度扇形探照灯（4方向照射，摆车顶夜战神器）。按 [F] 可一键开关或顺时针旋转 90° 光束朝向！",
                DescTw = "19.5m 遠距高亮度扇形探照燈（4方向照射，擺車頂夜戰神器）。按 [F] 可一鍵開關或順時針旋轉 90° 光束朝向！",
                DescEn = "19.5m directional 4-way cone searchlight (great on RV roof decks). Press [F] to toggle or rotate beam 90°.",
                SpriteName = "RvRoofSearchlight", Func = RvFurnFunc.Searchlight,
                AttrCollider = new Vector2(2.1f, 2.1f), LiveColHoriz = new Vector2(1.05f, 1.05f), LiveColVert = new Vector2(1.05f, 1.05f),
                Hp = 320f, Weight = 22f, IsProduction = true, Wattage = 45f,
                DismantleDrops = new[] { 59, 28, 13 }, Recipe = SpecsSearchlight,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_NORDIC_RUG_ID,
                NameCn = "北欧菱格绒毛大地毯", NameTw = "北歐菱格絨毛大地毯", NameEn = "Nordic Diamond Plush Rug",
                DescCn = "奶油米白搭配焦糖几何菱格的宽大绒毛地毯（4向可旋转，可踩穿不挡路）。铺设在会客区与床边，站立时柔和舒缓疲劳与压力。",
                DescTw = "奶油米白搭配焦糖幾何菱格的寬大絨毛地毯（4向可旋轉，可踩穿不擋路）。鋪設在會客區與床邊，站立時柔和舒緩疲勞與壓力。",
                DescEn = "Wide 4-way cream & caramel Nordic diamond rug with zero collision. Gently eases fatigue and stress.",
                SpriteName = "RvNordicRug", Func = RvFurnFunc.ComfortRug,
                AttrCollider = new Vector2(3.5f, 2.3f), LiveColHoriz = new Vector2(1.75f, 1.15f), LiveColVert = new Vector2(1.15f, 1.75f),
                Hp = 180f, Weight = 6.5f, Crossable = true, DismantleDrops = new[] { 34, 34 }, Recipe = SpecsRug,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_PERSIAN_RUG_ID,
                NameCn = "波斯复古红金花毯", NameTw = "波斯復古紅金花毯", NameEn = "Vintage Persian Crimson Rug",
                DescCn = "深酒红底配琥珀金回纹与双端白流苏的复古雕花地毯（4向可旋转，可踩穿不挡路）。极具质感，站立时舒缓疲劳与紧张情绪。",
                DescTw = "深酒紅底配琥珀金回紋與雙端白流蘇的復古雕花地毯（4向可旋轉，可踩穿不擋路）。極具質感，站立時舒緩疲勞與緊張情緒。",
                DescEn = "Walkable 4-way crimson & gold vintage Persian rug with fine fringes. Eases fatigue and boosts comfort.",
                SpriteName = "RvPersianRug", Func = RvFurnFunc.ComfortRug,
                AttrCollider = new Vector2(3.4f, 2.2f), LiveColHoriz = new Vector2(1.70f, 1.10f), LiveColVert = new Vector2(1.10f, 1.70f),
                Hp = 180f, Weight = 6.0f, Crossable = true, DismantleDrops = new[] { 34, 34 }, Recipe = SpecsRug,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_ROUND_JUTE_RUG_ID,
                NameCn = "森系圆编亚麻地毯", NameTw = "森系圓編亞麻地毯", NameEn = "Round Woven Jute Rug",
                DescCn = "苔藓绿与奶油亚麻同心草编圆毯（可踩穿不挡路）。圆润造型适合摆在房车茶几、盆栽或入口处，舒缓身心疲劳。",
                DescTw = "苔蘚綠與奶油亞麻同心草編圓毯（可踩穿不擋路）。圓潤造型適合擺在房車茶幾、盆栽或入口處，舒緩身心疲勞。",
                DescEn = "Walkable concentric moss-green & flax braided round rug. Adds cozy natural warmth and eases fatigue.",
                SpriteName = "RvRoundJuteRug", Func = RvFurnFunc.ComfortRug,
                AttrCollider = new Vector2(3.0f, 3.0f), LiveColHoriz = new Vector2(1.50f, 1.50f), LiveColVert = new Vector2(1.50f, 1.50f),
                Hp = 160f, Weight = 4.8f, Crossable = true, DismantleDrops = new[] { 0, 34 }, Recipe = SpecsCompactRug,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_CORRIDOR_RUNNER_RUG_ID,
                NameCn = "暖棕条纹走廊长毯", NameTw = "暖棕條紋走廊長毯", NameEn = "Warm Striped Corridor Runner",
                DescCn = "专为房车窄过道与拓展舱边廊裁制的狭长条纹地毯（可随方向横铺或竖铺，零碰撞可踩穿）。踩在脚下惬意减压。",
                DescTw = "專為房車窄過道與拓展艙邊廊裁製的狹長條紋地毯（可隨方向橫鋪或豎鋪，零碰撞可踩穿）。踩在腳下愜意減壓。",
                DescEn = "Slim 4-way walnut & oat striped runner rug tailored for narrow RV aisles and slide-out corridors.",
                SpriteName = "RvCorridorRunnerRug", Func = RvFurnFunc.ComfortRug,
                AttrCollider = new Vector2(3.5f, 1.5f), LiveColHoriz = new Vector2(1.75f, 0.75f), LiveColVert = new Vector2(0.75f, 1.75f),
                Hp = 160f, Weight = 4.5f, Crossable = true, DismantleDrops = new[] { 34, 34 }, Recipe = SpecsCompactRug,
            },
            new RvFurnDef
            {
                Id = RvCatalogAndAssets.FURN_PLUSH_FUR_RUG_ID,
                NameCn = "雪夜暖白毛绒皮毯", NameTw = "雪夜暖白毛絨皮毯", NameEn = "Snowy Plush Pelt Rug",
                DescCn = "云朵般蓬松厚实的暖白长毛绒地毯（4向可旋转，可踩穿不挡路）。铺在炉灶与床榻旁格外温暖治愈，有效放松精神与疲劳。",
                DescTw = "雲朵般蓬鬆厚實的暖白長毛絨地毯（4向可旋轉，可踩穿不擋路）。鋪在爐灶與床榻旁格外溫暖治癒，有效放鬆精神與疲勞。",
                DescEn = "Walkable 4-way soft cloud-shaped snowy plush rug. Brings fireside winter warmth and soothes fatigue.",
                SpriteName = "RvPlushFurRug", Func = RvFurnFunc.ComfortRug,
                AttrCollider = new Vector2(3.1f, 2.3f), LiveColHoriz = new Vector2(1.55f, 1.15f), LiveColVert = new Vector2(1.15f, 1.55f),
                Hp = 175f, Weight = 5.5f, Crossable = true, DismantleDrops = new[] { 34, 34 }, Recipe = SpecsRug,
            },
        };

        private static readonly Dictionary<int, RvFurnDef> _defsById = new Dictionary<int, RvFurnDef>(16);
        private static readonly Dictionary<int, TerrainObjectAttr> _attrsById = new Dictionary<int, TerrainObjectAttr>(16);
        private static readonly Dictionary<int, RecipeData> _recipesById = new Dictionary<int, RecipeData>(16);
        private static bool _allInjected;

        private static readonly Dictionary<IntPtr, TerrainObject> _tracked = new Dictionary<IntPtr, TerrainObject>(32);
        private static readonly Dictionary<IntPtr, string> _interactTitles = new Dictionary<IntPtr, string>(32);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _interactActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>(32);
        private static readonly Dictionary<IntPtr, InteractManager.InteractDelegate> _secondaryInteractActions = new Dictionary<IntPtr, InteractManager.InteractDelegate>(32);
        private static readonly List<IntPtr> _pruneList = new List<IntPtr>(16);

        private static float _nextTickAt = -1f;
        private static float _lastTickTime = -1f;
        private static float _lastSucculentUseAt = -999f;

        private static TerrainObject _sitting2DSofa;
        private static IntPtr _sitting2DSofaPtr;
        private static float _sitting2DSofaEnteredAt = -999f;
        private static Vector3 _sitting2DSofaStandPos;
        private static readonly List<Collider2D> _ignored2DSofaCols = new List<Collider2D>(4);
        private static readonly Dictionary<IntPtr, float> _fridge2DLastGameTime = new Dictionary<IntPtr, float>(16);
        private static readonly Dictionary<IntPtr, bool> _fridge2DLastPowered = new Dictionary<IntPtr, bool>(16);
        private const float RV_2D_FRIDGE_AGING_RATE = 0.20f;

        static RvFurnitureSystem()
        {
            for (int i = 0; i < Defs.Length; i++)
                _defsById[Defs[i].Id] = Defs[i];
        }

        internal static bool IsCustomFurnitureAttrId(int id) => _defsById.ContainsKey(id);

        internal static bool IsComfortRug(int id) => _defsById.TryGetValue(id, out var d) && d.Func == RvFurnFunc.ComfortRug;

        internal static bool TryGetDef(int id, out RvFurnDef def) => _defsById.TryGetValue(id, out def);

        internal static TerrainObjectAttr GetAttr(int id)
        {
            _attrsById.TryGetValue(id, out var attr);
            return attr;
        }

        internal static RecipeData GetRecipe(int id)
        {
            _recipesById.TryGetValue(id, out var rec);
            return rec;
        }

        internal static bool TryGetInteractTitle(GameObject go, out string title)
        {
            title = null;
            if (go == null) return false;
            return _interactTitles.TryGetValue(go.Pointer, out title);
        }

        internal static void ResetSession()
        {
            Restore2DSofaIgnoredColliders(GameController.instance?.playerCharacter);
            _sitting2DSofa = null;
            _sitting2DSofaPtr = IntPtr.Zero;
            _sitting2DSofaEnteredAt = -999f;
            _sitting2DSofaStandPos = Vector3.zero;
            _allInjected = false;
            _attrsById.Clear();
            _recipesById.Clear();
            _tracked.Clear();
            _interactTitles.Clear();
            _interactActions.Clear();
            _secondaryInteractActions.Clear();
            _nextTickAt = -1f;
            _lastTickTime = -1f;
            _lastSucculentUseAt = -999f;
            _fridge2DLastGameTime.Clear();
            _fridge2DLastPowered.Clear();
        }

        private static int NormalizeDir(int d) => (d >= 0 && d < 4) ? d : 0;

        internal static void RefreshAllFurnitureLocalization()
        {
            try
            {
                foreach (var kv in _defsById)
                {
                    var def = kv.Value;
                    if (_attrsById.TryGetValue(def.Id, out var attr) && attr != null)
                    {
                        attr.chineseName = def.GetName();
                        attr.englishName = def.NameEn;
                        attr.chineseDescription = def.GetDesc();
                    }
                }
                foreach (var kv in _tracked)
                {
                    var to = kv.Value;
                    if (to == null || to.objectData == null) continue;
                    if (_defsById.TryGetValue(to.objectData.objectAttrId, out var def))
                    {
                        string title = def.GetName();
                        if (Is2DStationUpgraded(to.objectData))
                        {
                            title = def.Id == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID
                                ? RvL10n.L("重工精密集成工作台 (六合一)", "重工精密集成工作檯 (六合一)", "Precision Multi-Lathe Bench (6-in-1)")
                                : RvL10n.L("全能生化厨药集成台 (四合一)", "全能生化廚藥集成檯 (四合一)", "Bio-Chem & Culinary Station (4-in-1)");
                        }
                        if (to.gameObject != null) _interactTitles[to.gameObject.Pointer] = title;
                        if (to.objectData.inventoryData != null && string.IsNullOrEmpty(to.objectData.customName))
                            to.objectData.inventoryData.inventoryTitleName = title;
                    }
                }
            }
            catch { }
        }

        internal static void EnsureAllFurnitureInjected()
        {
            try
            {
                var gc = GameController.instance;
                var im = ItemManager.instance;
                if (gc == null || gc.terrainObjectAttrDic == null || gc.terrainObjectAttrDic.Count == 0) return;
                if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

                RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
                if (_allInjected && _attrsById.Count == Defs.Length &&
                    gc.terrainObjectAttrDic.ContainsKey(RvCatalogAndAssets.FURN_FOLDING_BED_ID))
                {
                    return;
                }

                // Locate clean base prefabs/attrs without ever mutating vanilla prefabs
                TerrainObjectAttr plainCloneBase = null;
                GameObject cleanInvPrefab = null;
                GameObject cleanFridgePrefab = null;

                foreach (var kv in gc.terrainObjectAttrDic)
                {
                    var a = kv.Value;
                    if (a == null || string.IsNullOrEmpty(a.spriteName)) continue;
                    if (plainCloneBase == null && !a.isProductionObject && !a.hasPrefab && a.canMove && a.recipeData != null)
                        plainCloneBase = a;

                    if (gc.terrainObjectPrefabDic != null && gc.terrainObjectPrefabDic.TryGetValue(a.id, out var pf) && pf != null)
                    {
                        if (cleanFridgePrefab == null && pf.GetComponent<TerrainObject_Production_Fridge>() != null)
                            cleanFridgePrefab = pf;
                        if (cleanInvPrefab == null &&
                            pf.GetComponent<TerrainObject_Furniture_Inventory>() != null &&
                            pf.GetComponent<TerrainObject_Production_Fridge>() == null &&
                            pf.GetComponent<TerrainObject_Furniture_Inventory_LootObject>() == null)
                            cleanInvPrefab = pf;
                    }
                }

                if (plainCloneBase == null)
                {
                    foreach (var kv in gc.terrainObjectAttrDic)
                    {
                        if (kv.Value != null) { plainCloneBase = kv.Value; break; }
                    }
                }
                if (plainCloneBase == null) return;

                for (int i = 0; i < Defs.Length; i++)
                {
                    var def = Defs[i];
                    var resolved = RvCatalogAndAssets.ResolveIngredients(def.Recipe);
                    var recipe = new RecipeData();
                    recipe.itemId = def.Id;
                    recipe.outputItemNumber = 1;
                    recipe.craftTime = 5f;
                    recipe.fatigueCost = 2.5f;
                    recipe.iqReqiared = 0f;
                    recipe.craftReqiared = 0f;
                    recipe.craftDifficultyLevel = 1;
                    recipe.recipeItems = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
                    for (int r = 0; r < resolved.Count; r++)
                    {
                        if (resolved[r].ItemId < 0) continue; // Wood ID=0 is valid!
                        var rid = new RecipeItemData();
                        rid.itemId = resolved[r].ItemId;
                        rid.itemNumber = resolved[r].RequiredCount;
                        recipe.recipeItems.Add(rid);
                    }
                    _recipesById[def.Id] = recipe;

                    TerrainObjectAttr existingAttr = _attrsById.TryGetValue(def.Id, out var cached) ? cached : null;
                    TerrainObjectAttr attr = existingAttr ?? UnityEngine.Object.Instantiate<TerrainObjectAttr>(plainCloneBase);
                    attr.hideFlags = HideFlags.HideAndDontSave;
                    attr.id = def.Id;
                    attr.chineseName = def.GetName();
                    attr.englishName = def.NameEn;
                    attr.chineseDescription = def.GetDesc();
                    attr.spriteName = def.SpriteName;
                    attr.spriteCount = 4;
                    attr.defaultHP = def.Hp;
                    attr.onHitParticleColor = new Color(0.55f, 0.50f, 0.42f, 1f);
                    attr.colliderSize = def.AttrCollider;
                    attr.spriteOffset = Vector2.zero;
                    attr.randomSize = false;
                    attr.hasPrefab = false;
                    attr.hideInDoor = false;
                    attr.isHollow = false;
                    attr.hasCollision = !def.Crossable;
                    attr.hasReflection = false;
                    attr.generateShadow = false;
                    attr.hasWater = false;
                    attr.shadowCaster = false;
                    attr.crossable = def.Crossable;
                    attr.destructible = true;
                    attr.produceItemOnHit = false;
                    attr.inSightColorUpdate = true;
                    attr.weight = Mathf.Min(45f, def.Weight);
                    attr.canMove = true;
                    attr.canBurn = !def.IsProduction && !def.IsContainer && def.Func != RvFurnFunc.Sandbag;
                    attr.isProductionObject = def.IsProduction;
                    attr.productionObjectType = def.Func == RvFurnFunc.InverterCabinet
                        ? ProductionObjectType.EnergyStorage
                        : (def.Func == RvFurnFunc.Searchlight ? ProductionObjectType.LightingDeviece : ProductionObjectType.StorageBox);
                    attr.productionAutoOutput = false;
                    attr.electricConsuming = def.Wattage > 0.1f;
                    attr.electricWattage = def.Wattage;
                    attr.unlockByDefault = true;
                    attr.techGenre = TechGenre.Construction;
                    attr.bodyWarmTime = (def.Func == RvFurnFunc.SleepBed || def.Func == RvFurnFunc.SofaBed) ? 2.0f : 0f;
                    attr.recipeData = recipe;

                    var outList = new Il2CppSystem.Collections.Generic.List<int>();
                    if (def.DismantleDrops != null)
                    {
                        for (int d = 0; d < def.DismantleDrops.Length; d++)
                        {
                            if (def.DismantleDrops[d] >= 0) outList.Add(def.DismantleDrops[d]);
                        }
                    }
                    attr.outputItemList = outList;
                    _attrsById[def.Id] = attr;

                    gc.terrainObjectAttrDic[def.Id] = attr;
                    if (gc.terrainObjectPrefabDic != null)
                    {
                        if (def.IsFridge && cleanFridgePrefab != null)
                            gc.terrainObjectPrefabDic[def.Id] = cleanFridgePrefab;
                        else if (def.IsContainer && !def.IsFridge && cleanInvPrefab != null)
                            gc.terrainObjectPrefabDic[def.Id] = cleanInvPrefab;
                        else if (gc.defaultTerrainObjectPrefab != null)
                            gc.terrainObjectPrefabDic[def.Id] = gc.defaultTerrainObjectPrefab;
                    }

                    if (gc.allTerrainObjectRecipeList != null)
                    {
                        bool foundR = false;
                        for (int idx = 0; idx < gc.allTerrainObjectRecipeList.Count; idx++)
                        {
                            if (gc.allTerrainObjectRecipeList[idx] != null && gc.allTerrainObjectRecipeList[idx].itemId == def.Id)
                            {
                                gc.allTerrainObjectRecipeList[idx] = recipe;
                                foundR = true;
                                break;
                            }
                        }
                        if (!foundR) gc.allTerrainObjectRecipeList.Add(recipe);
                    }

                    if (gc.terrainObjectAttrTechGenreDic != null && gc.terrainObjectAttrTechGenreDic.ContainsKey(TechGenre.Construction))
                    {
                        var list = gc.terrainObjectAttrTechGenreDic[TechGenre.Construction];
                        if (list != null)
                        {
                            bool exists = false;
                            for (int idx = 0; idx < list.Count; idx++)
                            {
                                if (list[idx] != null && list[idx].id == def.Id)
                                {
                                    list[idx] = attr;
                                    exists = true;
                                    break;
                                }
                            }
                            if (!exists) list.Add(attr);
                        }
                    }
                }

                _allInjected = true;
                ZedRVPlugin.LogInfo($"已注册全套 {Defs.Length} 款多方向通用家具 (889910..889930, 含 {Defs.Length * 4} 张4向像素图)");
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogError("注册全套房车通用家具失败: " + ex.Message);
            }
        }

        internal static void AppendAvailableConstructionAttrs(Il2CppSystem.Collections.Generic.List<TerrainObjectAttr> list)
        {
            if (list == null) return;
            EnsureAllFurnitureInjected();
            var existing = new HashSet<int>();
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null) existing.Add(list[i].id);
            }
            for (int i = 0; i < Defs.Length; i++)
            {
                int id = Defs[i].Id;
                if (!existing.Contains(id) && _attrsById.TryGetValue(id, out var attr) && attr != null)
                {
                    list.Add(attr);
                }
            }
        }

        internal static Sprite[] GetDirectionSpritesForId(int id)
        {
            RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
            RvCatalogAndAssets.FurnitureDirSprites.TryGetValue(id, out var arr);
            return arr;
        }

        internal static Sprite GetIconSpriteForId(int id)
        {
            RvCatalogAndAssets.EnsureSpritesLoaded(ZedRVPlugin.ModDirectory);
            if (RvCatalogAndAssets.FurnitureIconSprites.TryGetValue(id, out var sp) && sp != null)
                return sp;
            if (RvCatalogAndAssets.FurnitureDirSprites.TryGetValue(id, out var arr) && arr != null && arr[0] != null)
                return arr[0];
            return null;
        }

        internal static bool Is2DStationUpgraded(TerrainObjectData tod) =>
            tod != null &&
            (tod.objectAttrId == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID ||
             tod.objectAttrId == RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID) &&
            string.Equals(GetProp0(tod), "1", StringComparison.Ordinal);

        private static void MigrateLegacy2DStationIfNeeded(TerrainObject to)
        {
            if (to?.objectData == null) return;
            int aid = to.objectData.objectAttrId;
            if (aid != RvCatalogAndAssets.FURN_ADV_WORKBENCH_ID && aid != RvCatalogAndAssets.FURN_ADV_KITCHEN_ID)
                return;
            int newId = aid == RvCatalogAndAssets.FURN_ADV_WORKBENCH_ID
                ? RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID
                : RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID;
            to.objectData.objectAttrId = newId;
            SetProp0(to.objectData, "1");
            try
            {
                var attr = GameController.instance?.GetTerrainObjectAttrById(newId);
                if (attr != null) to.attr = attr;
            }
            catch { }
        }

        internal static void OnBeforeFurnitureInit(TerrainObject to)
        {
            if (to == null || to.objectData == null) return;
            MigrateLegacy2DStationIfNeeded(to);
            if (!TryGetDef(to.objectData.objectAttrId, out var def)) return;
            try
            {
                // Disable vanilla random loot generation BEFORE Init/OnInitFirstTime runs!
                if (def.IsContainer)
                {
                    to.objectData.isPlayerBuilt = true;
                    var inv = to.TryCast<TerrainObject_Furniture_Inventory>();
                    if (inv != null)
                    {
                        inv.generateLootFloat = 0f;
                        inv.inventorySize = def.ContainerSize;
                    }
                    var fridge = to.TryCast<TerrainObject_Production_Fridge>();
                    if (fridge != null)
                    {
                        fridge.generateLootFloat = 0f;
                        fridge.inventorySize = def.ContainerSize;
                    }
                }
            }
            catch { }
        }

        internal static void ApplyFurnitureVisualAndSetup(TerrainObject to)
        {
            if (to == null || to.objectData == null) return;
            MigrateLegacy2DStationIfNeeded(to);
            if (!TryGetDef(to.objectData.objectAttrId, out var def)) return;

            try
            {
                _tracked[to.Pointer] = to;
                bool isUpgradedStation = Is2DStationUpgraded(to.objectData);
                string displayName = def.GetName();
                int visualSpriteId = def.Id;
                if (isUpgradedStation)
                {
                    if (def.Id == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID)
                    {
                        displayName = RvL10n.L("重工精密集成工作台 (六合一)", "重工精密集成工作檯 (六合一)", "Precision Multi-Lathe Bench (6-in-1)");
                        visualSpriteId = RvCatalogAndAssets.FURN_ADV_WORKBENCH_ID;
                    }
                    else if (def.Id == RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID)
                    {
                        displayName = RvL10n.L("全能生化厨药集成台 (四合一)", "全能生化廚藥集成檯 (四合一)", "Bio-Chem & Culinary Station (4-in-1)");
                        visualSpriteId = RvCatalogAndAssets.FURN_ADV_KITCHEN_ID;
                    }
                }
                if (to.gameObject != null) _interactTitles[to.gameObject.Pointer] = displayName;

                int dir = NormalizeDir(to.objectData.direction);
                var sprites = GetDirectionSpritesForId(visualSpriteId) ?? GetDirectionSpritesForId(def.Id);
                if (sprites != null && to.spriteRenderer != null)
                {
                    var sp = sprites[dir] ?? sprites[0];
                    if (sp != null) to.spriteRenderer.sprite = sp;
                }

                var col = to.m_collider ?? to.GetComponent<BoxCollider2D>();
                if (col != null)
                {
                    if (def.Crossable)
                    {
                        col.enabled = false;
                    }
                    else
                    {
                        col.enabled = true;
                        bool vert = (dir == 2 || dir == 3);
                        col.size = vert ? def.LiveColVert : def.LiveColHoriz;
                    }
                }

                if (def.Func == RvFurnFunc.ComfortRug)
                {
                    if (to.spriteRenderer != null) to.spriteRenderer.sortingOrder = -18;
                    if (to.m_sortingGroup != null) to.m_sortingGroup.sortingOrder = -18;
                }

                if (def.IsContainer)
                {
                    // Hide vanilla fridge visual sub-objects so our 4-dir pixel art shines cleanly
                    if (def.IsFridge)
                    {
                        var fridge = to.TryCast<TerrainObject_Production_Fridge>();
                        if (fridge != null)
                        {
                            fridge.generateLootFloat = 0f;
                            fridge.inventorySize = def.ContainerSize;
                            if (fridge.poweredObject != null) fridge.poweredObject.SetActive(false);
                            if (fridge.unpoweredObject != null) fridge.unpoweredObject.SetActive(false);
                        }
                    }
                    else
                    {
                        var inv = to.TryCast<TerrainObject_Furniture_Inventory>();
                        if (inv != null)
                        {
                            inv.generateLootFloat = 0f;
                            inv.inventorySize = def.ContainerSize;
                        }
                    }

                    var invData = to.objectData.inventoryData;
                    if (invData != null)
                    {
                        if (invData.inventorySizeX != def.ContainerSize.x || invData.inventorySizeY != def.ContainerSize.y)
                        {
                            invData.inventorySizeX = def.ContainerSize.x;
                            invData.inventorySizeY = def.ContainerSize.y;
                            invData.SetOccupyDataDirty();
                        }
                        if (string.IsNullOrEmpty(to.objectData.customName))
                            invData.inventoryTitleName = def.GetName();
                    }
                }

                SyncFurnitureLightVisual(to, def, dir);
            }
            catch { }
        }

        internal static void UntrackFurniture(TerrainObject to)
        {
            if (to == null) return;
            if (to == _sitting2DSofa || to.Pointer == _sitting2DSofaPtr)
                Exit2DSofaSit(GameController.instance?.playerCharacter, restorePos: false);
            _tracked.Remove(to.Pointer);
            _interactActions.Remove(to.Pointer);
            _secondaryInteractActions.Remove(to.Pointer);
            _fridge2DLastGameTime.Remove(to.Pointer);
            _fridge2DLastPowered.Remove(to.Pointer);
            if (to.gameObject != null) _interactTitles.Remove(to.gameObject.Pointer);
        }

        private static bool Is2DFridgePoweredNow(TerrainObject to)
        {
            if (to == null || to.objectData == null) return false;
            try
            {
                Vector2 pos = to.transform.position;
                sbyte zl = to.objectData.zLayer;
                if (RvManager.IsWorldPositionPoweredByAnyParkedRv(pos, zl)) return true;
                var pd = to.objectData.productionData;
                if (pd != null && pd.powerInputSufficientFloat > 0.1f) return true;
            }
            catch { }
            return false;
        }

        private static void Tick2DFridgeRefrigeration(TerrainObject to, GameData gd)
        {
            if (to == null || gd == null || to.objectData?.inventoryData == null) return;
            try
            {
                var fridge = to.TryCast<TerrainObject_Production_Fridge>();
                if (fridge != null && fridge.isRefrigeratingForDisplay)
                {
                    _fridge2DLastGameTime[to.Pointer] = gd.inGameTime;
                    _fridge2DLastPowered[to.Pointer] = true;
                    return;
                }

                bool isPowered = Is2DFridgePoweredNow(to);
                float now = gd.inGameTime;
                IntPtr ptr = to.Pointer;

                if (!_fridge2DLastGameTime.TryGetValue(ptr, out float prevTime) || prevTime < 0f || prevTime > now)
                {
                    _fridge2DLastGameTime[ptr] = now;
                    _fridge2DLastPowered[ptr] = isPowered;
                    return;
                }

                float deltaGameTime = now - prevTime;
                if (deltaGameTime > 0.0001f)
                {
                    if (isPowered)
                    {
                        bool advance = true;
                        try { advance = ZedZone.Net.NetSim.advanceWorldEvents; } catch { }
                        if (advance)
                        {
                            float credit = deltaGameTime * (1f - RV_2D_FRIDGE_AGING_RATE);
                            if (credit > 0f)
                                FoodRefrigeration.ApplyColdCredit(to.objectData.inventoryData, credit, now);
                        }
                    }
                    _fridge2DLastGameTime[ptr] = now;
                }

                bool hadPrevPow = _fridge2DLastPowered.TryGetValue(ptr, out bool prevPow);
                if (!hadPrevPow || prevPow != isPowered)
                {
                    _fridge2DLastPowered[ptr] = isPowered;
                    try { FoodRefrigeration.ClearDisplayCache(); } catch { }
                }
            }
            catch { }
        }

        internal static bool TryGet2DFridgeChillScope(InventoryData inv, out FoodRefrigeration.ChillScope scope)
        {
            scope = FoodRefrigeration.ChillScope.None;
            if (inv == null) return false;
            try
            {
                IntPtr targetPtr = inv.Pointer;
                foreach (var kv in _tracked)
                {
                    var to = kv.Value;
                    if (to == null || to.objectData == null || to.isDestroyed || to.destroyedFlag) continue;
                    if (to.objectData.objectAttrId != RvCatalogAndAssets.FURN_MINI_FRIDGE_ID) continue;
                    var inv2 = to.objectData.inventoryData;
                    if (inv2 == null || inv2.Pointer != targetPtr) continue;
                    scope = Is2DFridgePoweredNow(to)
                        ? FoodRefrigeration.ChillScope.Active
                        : FoodRefrigeration.ChillScope.Idle;
                    return true;
                }
            }
            catch { }
            return false;
        }

        // ---------------------------------------------------------------------
        // Properties slot[0] persistence helper (automatically saved in RV snapshots!)
        // ---------------------------------------------------------------------

        private static string GetProp0(TerrainObjectData tod)
        {
            try
            {
                if (tod?.properties != null && tod.properties.Length > 0)
                    return tod.properties[0] ?? "";
            }
            catch { }
            return "";
        }

        private static void SetProp0(TerrainObjectData tod, string val)
        {
            if (tod == null) return;
            try
            {
                if (tod.properties == null || tod.properties.Length < 1)
                {
                    var arr = new Il2CppStringArray(1);
                    arr[0] = val ?? "";
                    tod.properties = arr;
                }
                else
                {
                    tod.properties[0] = val ?? "";
                }
                MarkOwningChunkDirty(null, tod);
            }
            catch { }
        }

        private static void MarkOwningChunkDirty(TerrainObject to, TerrainObjectData tod)
        {
            try
            {
                if (to != null && to.currentChunkData != null)
                {
                    to.currentChunkData.pendingSaveFlag = true;
                    return;
                }
                var mc = MapController.instance;
                if (mc != null && to != null)
                {
                    var bc = mc.GetChunkByCoordinate(mc.GetChunkCoordinateByPosition(to.transform.position));
                    if (bc?.chunkData != null) bc.chunkData.pendingSaveFlag = true;
                }
            }
            catch { }
        }

        private static bool GetSwitchOn(TerrainObjectData tod, bool defaultVal = true)
        {
            string s = GetProp0(tod);
            if (string.IsNullOrEmpty(s)) return defaultVal;
            return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }

        private static float GetPurifierLiters(TerrainObjectData tod)
        {
            string s = GetProp0(tod);
            if (string.IsNullOrEmpty(s)) return 24.0f; // Starts with 24L clean priming reserve
            if (float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                return Mathf.Clamp(v, 0f, 120f);
            return 24.0f;
        }

        private static void SetPurifierLiters(TerrainObject to, float liters)
        {
            if (to?.objectData == null) return;
            SetProp0(to.objectData, Mathf.Clamp(liters, 0f, 120f).ToString("0.00", CultureInfo.InvariantCulture));
            MarkOwningChunkDirty(to, to.objectData);
        }

        // ---------------------------------------------------------------------
        // Light2D Visuals for Sconce / Searchlight / HVAC / Kitchenette
        // ---------------------------------------------------------------------

        private static Light2D FindReferenceLight2D()
        {
            try
            {
                var fl = GameController.instance?.playerCharacter?.handFlashLight;
                if (fl != null && fl.m_ApplyToSortingLayers != null && fl.m_ApplyToSortingLayers.Length > 0)
                    return fl;
            }
            catch { }
            try
            {
                var veh = UnityEngine.Object.FindObjectOfType<BasicVehicle>();
                if (veh != null)
                {
                    var hl = veh.headlight_Left?.GetComponent<Light2D>();
                    if (hl != null && hl.m_ApplyToSortingLayers != null && hl.m_ApplyToSortingLayers.Length > 0)
                        return hl;
                    var hr = veh.headlight_Right?.GetComponent<Light2D>();
                    if (hr != null && hr.m_ApplyToSortingLayers != null && hr.m_ApplyToSortingLayers.Length > 0)
                        return hr;
                }
            }
            catch { }
            return null;
        }

        private static void SyncFurnitureLightVisual(TerrainObject to, RvFurnDef def, int dir)
        {
            if (to == null || def == null || to.objectData == null) return;
            bool needLight = def.Func == RvFurnFunc.AmberSconce ||
                             def.Func == RvFurnFunc.Searchlight ||
                             def.Func == RvFurnFunc.MiniHvac;

            var existingTf = to.transform.Find("RV_FurnLight");
            if (!needLight)
            {
                if (existingTf != null) existingTf.gameObject.SetActive(false);
                return;
            }

            bool on = GetSwitchOn(to.objectData, defaultVal: true);
            if (on && (def.Func == RvFurnFunc.MiniHvac || def.Func == RvFurnFunc.Searchlight))
            {
                if (!HasOperatingPower(to)) on = false;
            }

            if (existingTf == null && !on) return;

            GameObject go;
            Light2D l2d;
            if (existingTf == null)
            {
                var refL = FindReferenceLight2D();
                if (refL == null) return; // 模板灯尚未就绪时禁止裸 AddComponent<Light2D>()，避免 URP 2D 空层崩溃
                go = UnityEngine.Object.Instantiate(refL.gameObject, to.transform);
                go.SetActive(false);
                for (int cIdx = go.transform.childCount - 1; cIdx >= 0; cIdx--)
                {
                    var child = go.transform.GetChild(cIdx);
                    if (child != null) UnityEngine.Object.Destroy(child.gameObject);
                }
                var comps = go.GetComponents<Component>();
                for (int i = 0; i < comps.Length; i++)
                {
                    var c = comps[i];
                    if (c == null) continue;
                    if (c.TryCast<Transform>() == null && c.TryCast<Light2D>() == null)
                        UnityEngine.Object.Destroy(c);
                }
                l2d = go.GetComponent<Light2D>();
                if (l2d == null)
                {
                    UnityEngine.Object.Destroy(go);
                    return;
                }
                go.name = "RV_FurnLight";
                go.hideFlags = HideFlags.HideAndDontSave;
                try { l2d.blendStyleIndex = refL.blendStyleIndex; } catch { }
                try { l2d.lightOrder = refL.lightOrder; } catch { }
                try { l2d.m_ApplyToSortingLayers = refL.m_ApplyToSortingLayers; } catch { }
            }
            else
            {
                go = existingTf.gameObject;
                l2d = go.GetComponent<Light2D>();
                if (l2d == null)
                {
                    if (go.activeSelf) go.SetActive(false);
                    UnityEngine.Object.Destroy(go);
                    return;
                }
            }

            var refL2 = FindReferenceLight2D();
            if (refL2 != null)
            {
                try { l2d.blendStyleIndex = refL2.blendStyleIndex; } catch { }
                try { l2d.lightOrder = refL2.lightOrder; } catch { }
                try { if (refL2.m_ApplyToSortingLayers != null && refL2.m_ApplyToSortingLayers.Length > 0) l2d.m_ApplyToSortingLayers = refL2.m_ApplyToSortingLayers; } catch { }
            }
            if (l2d.m_ApplyToSortingLayers == null || l2d.m_ApplyToSortingLayers.Length == 0)
            {
                if (go.activeSelf) go.SetActive(false);
                l2d.enabled = false;
                UnityEngine.Object.Destroy(go);
                return;
            }

            if (go.activeSelf != on) go.SetActive(on);
            if (!on) return;

            l2d.lightType = Light2D.LightType.Point;
            if (def.Func == RvFurnFunc.AmberSconce)
            {
                go.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                go.transform.localRotation = Quaternion.identity;
                l2d.color = new Color(1.0f, 0.78f, 0.44f, 1.0f);
                l2d.intensity = 0.92f;
                l2d.falloffIntensity = 0.55f;
                l2d.pointLightInnerRadius = 0.7f;
                l2d.pointLightOuterRadius = 5.4f;
                l2d.pointLightInnerAngle = 360f;
                l2d.pointLightOuterAngle = 360f;
            }
            else if (def.Func == RvFurnFunc.Searchlight)
            {
                // Light2D spotlight cone points along local +Y:
                // dir 0=South (180), 1=North (0), 2=East (-90), 3=West (+90)
                float zDeg = dir switch { 1 => 0f, 2 => -90f, 3 => 90f, _ => 180f };
                go.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                go.transform.localRotation = Quaternion.Euler(0f, 0f, zDeg);
                l2d.color = new Color(1.0f, 0.96f, 0.86f, 1.0f);
                l2d.intensity = 1.55f;
                l2d.falloffIntensity = 0.38f;
                l2d.pointLightInnerRadius = 1.6f;
                l2d.pointLightOuterRadius = 19.5f;
                l2d.pointLightInnerAngle = 28f;
                l2d.pointLightOuterAngle = 62f;
            }
            else // MiniHvac tiny status glow
            {
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                l2d.color = new Color(0.50f, 0.95f, 0.78f, 1.0f);
                l2d.intensity = 0.45f;
                l2d.falloffIntensity = 0.65f;
                l2d.pointLightInnerRadius = 0.15f;
                l2d.pointLightOuterRadius = 1.4f;
                l2d.pointLightInnerAngle = 360f;
                l2d.pointLightOuterAngle = 360f;
            }
        }

        private static bool HasOperatingPower(TerrainObject to)
        {
            if (to == null) return false;
            try
            {
                Vector2 pos = to.transform.position;
                sbyte zl = to.objectData != null ? to.objectData.zLayer : (sbyte)0;
                // 1. Inside/on roof of an active RV with battery remaining
                if (RvManager.IsWorldPositionPoweredByAnyParkedRv(pos, zl)) return true;

                // 2. Check vanilla grid on ProductionData if built outside an RV
                var pd = to.objectData?.productionData;
                if (pd != null && pd.powerInputSufficientFloat > 0.1f) return true;
                // 3. Fallback when standing alone as portable battery/aux appliance
                return !RvManager.IsWorldPosInsideAnyParkedRvFootprint(pos, zl);
            }
            catch { return true; }
        }

        internal static int CountParkedInvertersNearRv(Vector2 rvCenter, float maxRadius, sbyte zLayer)
        {
            int count = 0;
            try
            {
                float rSq = maxRadius * maxRadius;
                foreach (var kv in _tracked)
                {
                    var to = kv.Value;
                    if (to == null || to.objectData == null || to.objectData.objectAttrId != RvCatalogAndAssets.FURN_INVERTER_CABINET_ID)
                        continue;
                    if (!to.isInUse || !to.gameObject.activeInHierarchy || to.isDestroyed || to.destroyedFlag)
                        continue;
                    if (to.objectData.zLayer != zLayer) continue;
                    Vector2 d = (Vector2)to.transform.position - rvCenter;
                    if (d.sqrMagnitude <= rSq) count++;
                }
            }
            catch { }
            return count;
        }

        // ---------------------------------------------------------------------
        // Periodic Tick (Water Purifier + Mini HVAC + Comfort Rug)
        // ---------------------------------------------------------------------

        internal static void Tick(HumanCharacterController player, bool blocking)
        {
            if (player == null || player.characterData == null) return;

            // 2D 坐沙发每帧无延迟退出与碰撞保护（确保 [Space] 不漏帧且离开 Sit 状态立刻解锁碰撞）
            if (_sitting2DSofa != null)
            {
                bool invalidOrDowned = false;
                try
                {
                    invalidOrDowned = _sitting2DSofa.isDestroyed || _sitting2DSofa.destroyedFlag ||
                        !_sitting2DSofa.isInUse || !_sitting2DSofa.gameObject.activeInHierarchy ||
                        player.deadFlag || player.netDeadFlag || player.netDownedFlag || player.IsNetImpactDowned;
                }
                catch { invalidOrDowned = true; }

                if (invalidOrDowned)
                {
                    Exit2DSofaSit(player, restorePos: false);
                }
                else
                {
                    float elapsed = Time.unscaledTime - _sitting2DSofaEnteredAt;
                    bool spaceExit = !blocking && elapsed > 0.15f && Input.GetKeyDown(KeyCode.Space);
                    if (spaceExit)
                    {
                        Exit2DSofaSit(player, restorePos: true);
                    }
                    else if (elapsed > 0.35f)
                    {
                        bool stillSitClip = false;
                        try { stillSitClip = player.IsPlayingAnimationClip("Human_SitOnChair"); } catch { }
                        if (!stillSitClip)
                        {
                            Exit2DSofaSit(player, restorePos: false);
                        }
                    }
                }
            }

            if (blocking) return;
            float now = Time.unscaledTime;
            if (now < _nextTickAt) return;
            float dt = _lastTickTime > 0f ? Mathf.Clamp(now - _lastTickTime, 0.05f, 1.0f) : 0.25f;
            _lastTickTime = now;
            _nextTickAt = now + 0.25f;

            var st = player.characterData.characterStatusData;
            var gd = GameController.instance?.gameData ?? GameController.instance?._gameData;
            bool isRaining = gd != null && gd.isRaining;
            Vector2 pPos = player.transform.position;
            sbyte pZ = player.characterData.zLevel;

            bool nearHvac = false;
            bool nearRug = false;

            _pruneList.Clear();
            foreach (var kv in _tracked)
            {
                var to = kv.Value;
                if (to == null || to.objectData == null || !to.isInUse || !to.gameObject.activeInHierarchy || to.isDestroyed || to.destroyedFlag)
                {
                    _pruneList.Add(kv.Key);
                    continue;
                }

                if (!TryGetDef(to.objectData.objectAttrId, out var def))
                {
                    _pruneList.Add(kv.Key);
                    continue;
                }

                Vector2 tPos = to.transform.position;
                sbyte tZ = to.objectData.zLayer;

                if (def.Func == RvFurnFunc.WaterPurifier)
                {
                    float cur = GetPurifierLiters(to.objectData);
                    float gainRate = isRaining ? 0.35f : 0.06f;
                    if (cur < 120f)
                        cur = Mathf.Min(120f, cur + gainRate * dt);

                    // Slowly top up parked RV clean water tank if placed inside an RV!
                    if (cur > 2f && RvManager.TryFindParkedRvAtPosition(tPos, tZ, out var rv) && rv?.Record != null)
                    {
                        if (rv.Record.CleanWaterLiters < rv.Record.MaxWaterLiters - 0.1f)
                        {
                            float xfer = Mathf.Min(cur - 1f, Mathf.Min(rv.Record.MaxWaterLiters - rv.Record.CleanWaterLiters, 0.28f * dt));
                            if (xfer > 0.001f)
                            {
                                cur -= xfer;
                                rv.Record.CleanWaterLiters += xfer;
                            }
                        }
                    }
                    SetProp0(to.objectData, cur.ToString("0.00", CultureInfo.InvariantCulture));
                }
                else if (def.Func == RvFurnFunc.MiniHvac)
                {
                    if (GetSwitchOn(to.objectData, defaultVal: true) && HasOperatingPower(to))
                    {
                        if (tZ == pZ && Vector2.Distance(pPos, tPos) <= 6.8f)
                            nearHvac = true;
                    }
                }
                else if (def.Func == RvFurnFunc.ComfortRug)
                {
                    if (tZ == pZ && Vector2.Distance(pPos, tPos) <= 1.85f)
                        nearRug = true;
                }
                else if (def.Func == RvFurnFunc.MiniFridge && to.objectData.inventoryData != null)
                {
                    Tick2DFridgeRefrigeration(to, gd);
                }
            }
            for (int i = 0; i < _pruneList.Count; i++)
                _tracked.Remove(_pruneList[i]);

            if (st != null)
            {
                if (nearHvac)
                {
                    float ideal = CharacterStatusData.standardBodyTemperature > 30f ? CharacterStatusData.standardBodyTemperature : 36.8f;
                    float diff = ideal - st.bodyTemperature;
                    if (Mathf.Abs(diff) > 0.05f)
                    {
                        st.bodyTemperature = Mathf.MoveTowards(st.bodyTemperature, ideal, 0.35f * dt);
                    }
                }
                if (nearRug)
                {
                    if (st.fatigue < st.maxFatigue) st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + 0.14f * dt);
                    if (st.sanity < st.maxSanity) st.sanity = Mathf.Min(st.maxSanity, st.sanity + 0.08f * dt);
                }
                if (_sitting2DSofa != null)
                {
                    st.energy = Mathf.Min(st.maxEnergy, st.energy + st.maxEnergy * 0.011f * dt);
                    st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + st.maxFatigue * 0.010f * dt);
                    if (st.sanity < st.maxSanity)
                        st.sanity = Mathf.Min(st.maxSanity, st.sanity + 0.14f * dt);
                    player.energy = st.energy;
                }
            }
        }

        // ---------------------------------------------------------------------
        // Interact Registration & Card Actions
        // ---------------------------------------------------------------------

        internal static void InjectFurnitureCardInteract(InteractObjectData iod)
        {
            if (iod == null || iod.interactObject == null || iod.interactDataList == null) return;
            var go = iod.interactObject.TryCast<GameObject>();
            if (go == null) return;
            var to = go.GetComponent<TerrainObject>() ?? go.GetComponentInParent<TerrainObject>();
            if (to == null || to.objectData == null) return;
            MigrateLegacy2DStationIfNeeded(to);
            if (!TryGetDef(to.objectData.objectAttrId, out var def)) return;

            ApplyFurnitureVisualAndSetup(to);
            bool upgradedStation = Is2DStationUpgraded(to.objectData);
            if (upgradedStation)
            {
                _interactTitles[go.Pointer] = def.Id == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID
                    ? RvL10n.L("重工精密集成工作台 (六合一)", "重工精密集成工作檯 (六合一)", "Precision Multi-Lathe Bench (6-in-1)")
                    : RvL10n.L("全能生化厨药集成台 (四合一)", "全能生化廚藥集成檯 (四合一)", "Bio-Chem & Culinary Station (4-in-1)");
            }
            else
            {
                _interactTitles[go.Pointer] = def.GetName();
            }

            // Pure passive sandbag & rug do not require an F action card
            if (def.Func == RvFurnFunc.Sandbag || def.Func == RvFurnFunc.ComfortRug)
                return;

            iod.cursorClaimHalfExtent = new Vector2(0.55f, 0.55f);
            iod.mouseInteractRange = Mathf.Max(iod.mouseInteractRange, 1.45f);

            // Containers (Mini Fridge, Wall Locker, Gun Cabinet) already get vanilla Search/Loot row
            if (def.IsContainer)
                return;

            if (!_interactActions.TryGetValue(to.Pointer, out var act))
            {
                var captured = to;
                act = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OnInteractFurniture(captured));
                _interactActions[to.Pointer] = act;
            }

            // UpsertSingleInteractEntry 使用 Insert(0, ...)；先插入 [T] 次交互再插入 [F] 主交互，使 [F] 位于顶部首位
            if (def.Func == RvFurnFunc.SofaBed)
            {
                if (!_secondaryInteractActions.TryGetValue(to.Pointer, out var sleepAct))
                {
                    var captured = to;
                    var capturedDef = def;
                    sleepAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => OpenSimpleSleepMenu(captured, capturedDef));
                    _secondaryInteractActions[to.Pointer] = sleepAct;
                }
                string sleepLabel = RvL10n.L("在沙发床上睡觉", "在沙發床上睡覺", "Sleep on Sofa Bed");
                UpsertSingleInteractEntry(iod.interactDataList, go, RvBunkBedSystem.RV_BUNK_LOWER_BUTTON_NAME, sleepLabel, sleepAct);
            }
            else if (def.Id == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID || def.Id == RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID)
            {
                if (!upgradedStation)
                {
                    if (!_secondaryInteractActions.TryGetValue(to.Pointer, out var upgAct))
                    {
                        var captured = to;
                        var capturedDef = def;
                        upgAct = (InteractManager.InteractDelegate)(Action<Il2CppSystem.Object>)(_ => Open2DStationUpgradeMenu(captured, capturedDef));
                        _secondaryInteractActions[to.Pointer] = upgAct;
                    }
                    string upgLabel = def.Id == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID
                        ? RvL10n.L("原地升级：重工精密集成工作台 (六合一)", "原地升級：重工精密集成工作檯 (六合一)", "Upgrade In-Place: Multi-Lathe Bench (6-in-1)")
                        : RvL10n.L("原地升级：全能生化厨药集成台 (四合一)", "原地升級：全能生化廚藥集成檯 (四合一)", "Upgrade In-Place: Bio-Chem & Culinary Station (4-in-1)");
                    UpsertSingleInteractEntry(iod.interactDataList, go, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, upgLabel, upgAct);
                }
                else
                {
                    for (int ri = iod.interactDataList.Count - 1; ri >= 0; ri--)
                    {
                        var rd = iod.interactDataList[ri];
                        if (rd != null && string.Equals(rd.interactButtonName, Rv3DFurnitureManager.RV_FURN_UPGRADE_BUTTON_NAME, StringComparison.Ordinal))
                            iod.interactDataList.RemoveAt(ri);
                    }
                }
            }

            string fBtn = RvManager.GetInteractButtonName();
            string label = GetActionLabel(to, def);
            UpsertSingleInteractEntry(iod.interactDataList, go, fBtn, label, act);

            if (def.Func == RvFurnFunc.SleepBed || def.Func == RvFurnFunc.SofaBed)
            {
                try
                {
                    if (ZedZone.Net.NetworkManager.isOnline && !HasRespawnAnchor(iod.interactDataList))
                    {
                        string guid = to.objectData.terrainObejctGUID;
                        if (string.IsNullOrEmpty(guid))
                        {
                            guid = Guid.NewGuid().ToString("N");
                            to.objectData.terrainObejctGUID = guid;
                        }
                        ZedZone.Net.NetRespawnAnchors.AddAnchorInteract(iod, 1, to.transform.position, to.objectData.zLayer, def.Id, guid);
                    }
                }
                catch { }
            }
        }

        internal static void EnsureFurnitureEnterRangeInteract(TerrainObject to)
        {
            if (to == null || to.objectData == null || !to.isInUse) return;
            MigrateLegacy2DStationIfNeeded(to);
            if (!TryGetDef(to.objectData.objectAttrId, out var def)) return;

            try
            {
                ApplyFurnitureVisualAndSetup(to);
                if (def.Func == RvFurnFunc.Sandbag || def.Func == RvFurnFunc.ComfortRug) return;

                var im = InteractManager.instance;
                if (im == null) return;
                var go = to.gameObject;

                InteractObjectData found = null;
                var list = im.interactObjectDataList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        var d = list[i];
                        if (d == null || d.interactObject == null) continue;
                        var dg = d.interactObject.TryCast<GameObject>();
                        if (dg != null && dg.Pointer == go.Pointer) { found = d; break; }
                    }
                }

                if (found != null)
                {
                    InjectFurnitureCardInteract(found);
                }
                else if (!def.IsContainer)
                {
                    var created = new InteractObjectData();
                    created.interactObject = go;
                    created.interactType = InteractType.TerrainObject;
                    created.interactRange = 2.3f;
                    created.cursorClaimHalfExtent = new Vector2(0.55f, 0.55f);
                    created.mouseInteractRange = 2.5f;
                    created.interactDataList = new Il2CppSystem.Collections.Generic.List<InteractData>();
                    InjectFurnitureCardInteract(created);
                    im.AddInteractObjectData(created);
                }
            }
            catch { }
        }

        private static string GetActionLabel(TerrainObject to, RvFurnDef def)
        {
            bool upgradedStation = Is2DStationUpgraded(to?.objectData);
            switch (def.Func)
            {
                case RvFurnFunc.SleepBed:
                    return RvL10n.L("睡折叠床", "睡折疊床", "Sleep in Folding Bed");
                case RvFurnFunc.SofaBed:
                {
                    bool sittingHere = _sitting2DSofa != null && to != null && _sitting2DSofaPtr == to.Pointer;
                    return sittingHere
                        ? RvL10n.L("从沙发起身", "從沙發起身", "Stand Up from Sofa")
                        : RvL10n.L("坐到沙发上", "坐到沙發上", "Sit on Sofa");
                }
                case RvFurnFunc.CookingStove:
                    return upgradedStation
                        ? RvL10n.L("打开四合一厨药台 (烹饪/制药/化工/罐头)", "打開四合一廚藥檯 (烹飪/製藥/化工/罐頭)", "Open 4-in-1 Station (Cook/Med/Chem/Can)")
                        : RvL10n.L("使用车载灶台烹饪", "使用車載灶台烹飪", "Cook at Mini Stove");
                case RvFurnFunc.WaterPurifier:
                    float liters = GetPurifierLiters(to.objectData);
                    return RvL10n.L($"饮用/管理净水 ({liters:0.0}L)", $"飲用/管理淨水 ({liters:0.0}L)", $"Water Purifier ({liters:0.0}L)");
                case RvFurnFunc.SucculentPot:
                    return RvL10n.L("照料多肉盆栽", "照料多肉盆栽", "Tend Succulent");
                case RvFurnFunc.Workbench:
                    return upgradedStation
                        ? RvL10n.L("打开六合一集成工作台 (工作台/双车床/注塑/装弹/3D打印)", "打開六合一集成工作檯 (工作檯/雙車床/注塑/裝彈/3D列印)", "Open 6-in-1 Bench (Workbench/Lathes/Mold/Loader/3D Printer)")
                        : RvL10n.L("使用折叠精密工作台", "使用折疊精密工作台", "Use Workbench");
                case RvFurnFunc.InverterCabinet:
                    return RvL10n.L("逆变充电与扩容面板", "逆變充電與擴容面板", "Inverter Power & Charge");
                case RvFurnFunc.MiniHvac:
                    bool hOn = GetSwitchOn(to.objectData, true);
                    return hOn
                        ? RvL10n.L("关闭迷你空调 [运行中]", "關閉迷你空調 [運行中]", "Turn Off HVAC [ON]")
                        : RvL10n.L("开启迷你空调 [已关]", "開啟迷你空調 [已關]", "Turn On HVAC [OFF]");
                case RvFurnFunc.AmberSconce:
                    bool lOn = GetSwitchOn(to.objectData, true);
                    return lOn
                        ? RvL10n.L("关闭暖光壁灯", "關閉暖光壁燈", "Turn Off Sconce")
                        : RvL10n.L("点亮暖光壁灯", "點亮暖光壁燈", "Turn On Sconce");
                case RvFurnFunc.Searchlight:
                    bool sOn = GetSwitchOn(to.objectData, true);
                    return RvL10n.L(
                        $"探照灯控制 [{(sOn ? "亮" : "灭")}]",
                        $"探照燈控制 [{(sOn ? "亮" : "滅")}]",
                        $"Searchlight [{(sOn ? "ON" : "OFF")}]");
                default:
                    return def.GetName();
            }
        }

        private static void OnInteractFurniture(TerrainObject to)
        {
            if (to == null || to.objectData == null || !to.isInUse) return;
            MigrateLegacy2DStationIfNeeded(to);
            if (!TryGetDef(to.objectData.objectAttrId, out var def)) return;

            var player = GameController.instance?.playerCharacter;
            if (player == null) return;

            switch (def.Func)
            {
                case RvFurnFunc.SleepBed:
                    OpenSimpleSleepMenu(to, def);
                    break;
                case RvFurnFunc.SofaBed:
                    SitOn2DSofa(to);
                    break;
                case RvFurnFunc.CookingStove:
                    if (Is2DStationUpgraded(to.objectData))
                    {
                        var capKitchen = to;
                        OpenMultiPlatformStationMenu(to.gameObject, isAdvWorkbench: false, () =>
                        {
                            try { CraftPanel.EnsureStationInventories(capKitchen); } catch { }
                        });
                    }
                    else
                    {
                        try
                        {
                            var cp = CraftPanel.instance;
                            if (cp != null) cp.OpenPanel(CraftPlatform.Cooking, to.gameObject);
                        }
                        catch { }
                    }
                    break;
                case RvFurnFunc.Workbench:
                    if (Is2DStationUpgraded(to.objectData))
                    {
                        var capBench = to;
                        OpenMultiPlatformStationMenu(to.gameObject, isAdvWorkbench: true, () =>
                        {
                            try { CraftPanel.EnsureStationInventories(capBench); } catch { }
                        });
                    }
                    else
                    {
                        try
                        {
                            var cp = CraftPanel.instance;
                            if (cp != null) cp.OpenPanel(CraftPlatform.workbench, to.gameObject);
                        }
                        catch { }
                    }
                    break;
                case RvFurnFunc.WaterPurifier:
                    OpenPurifierMenu(to, def, player);
                    break;
                case RvFurnFunc.SucculentPot:
                    HandleSucculentInteract(player);
                    break;
                case RvFurnFunc.InverterCabinet:
                    OpenInverterMenu(to, def, player);
                    break;
                case RvFurnFunc.MiniHvac:
                {
                    bool next = !GetSwitchOn(to.objectData, true);
                    SetProp0(to.objectData, next ? "1" : "0");
                    SyncFurnitureLightVisual(to, def, NormalizeDir(to.objectData.direction));
                    RvManager.ShowToast(next
                        ? RvL10n.L("迷你冷暖空调已开启：周围 6.5m 内维持舒适恒温。", "迷你冷暖空調已開啟：周圍 6.5m 內維持舒適恆溫。", "Mini HVAC ON: maintaining comfortable temperature within 6.5m.")
                        : RvL10n.L("迷你冷暖空调已关闭。", "迷你冷暖空調已關閉。", "Mini HVAC turned OFF."), true);
                    RefreshInteractRowLabel(to, def);
                    break;
                }
                case RvFurnFunc.AmberSconce:
                {
                    bool next = !GetSwitchOn(to.objectData, true);
                    SetProp0(to.objectData, next ? "1" : "0");
                    SyncFurnitureLightVisual(to, def, NormalizeDir(to.objectData.direction));
                    RefreshInteractRowLabel(to, def);
                    break;
                }
                case RvFurnFunc.Searchlight:
                    OpenSearchlightMenu(to, def);
                    break;
            }
        }

        private static void Open2DStationUpgradeMenu(TerrainObject to, RvFurnDef def)
        {
            if (to?.objectData == null || def == null || Is2DStationUpgraded(to.objectData)) return;
            if (def.Id != RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID &&
                def.Id != RvCatalogAndAssets.FURN_MINI_KITCHENETTE_ID)
                return;

            try
            {
                var panel = CommonOptionPanel.instance;
                var player = GameController.instance?.playerCharacter;
                if (panel == null || player == null) return;

                bool isWorkbench = def.Id == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID;
                string toName = isWorkbench
                    ? RvL10n.L("重工精密集成工作台 (六合一)", "重工精密集成工作檯 (六合一)", "Precision Multi-Lathe Bench (6-in-1)")
                    : RvL10n.L("全能生化厨药集成台 (四合一)", "全能生化廚藥集成檯 (四合一)", "Bio-Chem & Culinary Station (4-in-1)");
                var specs = isWorkbench ? SpecsUpgradeWorkbench : SpecsUpgradeKitchen;
                var ings = RvCatalogAndAssets.ResolveIngredients(specs);
                var counts = RvCatalogAndAssets.CountPlayerMaterials(player.characterData, null);
                bool freeBuild = Rv3DFurnitureManager.IsDevFreeBuildEnabled();
                bool hasMats = freeBuild || RvCatalogAndAssets.HasAllIngredients(ings, counts);

                var sb = new System.Text.StringBuilder(96);
                for (int i = 0; i < ings.Count; i++)
                {
                    if (i > 0) sb.Append(" · ");
                    counts.TryGetValue(ings[i].ItemId, out int have);
                    sb.Append(ings[i].Name).Append(" ").Append(have).Append("/").Append(ings[i].RequiredCount);
                }

                string shortToName = isWorkbench
                    ? RvL10n.L("重工集成工作台(6合1)", "重工集成工作檯(6合1)", "Precision Multi-Bench (6-in-1)")
                    : RvL10n.L("全能生化厨药台(4合1)", "全能生化廚藥檯(4合1)", "Bio-Chem Kitchen (4-in-1)");

                var group = new CommonOptionGroupData
                {
                    titleStr = RvL10n.L(
                        $"原地升阶 → {shortToName}",
                        $"原地升階 → {shortToName}",
                        $"Upgrade -> {shortToName}"),
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };

                TerrainObject capTo = to;
                RvFurnDef capDef = def;
                bool capIsWorkbench = isWorkbench;
                string confirmLbl = freeBuild
                    ? RvL10n.L("立即原地升阶 (保留库存) [免费]", "立即原地升階 (保留庫存) [免費]", "Confirm Upgrade (Keeps Items) [Free]")
                    : RvL10n.L("确认原地升阶 (保留位置与库存)", "確認原地升階 (保留位置與庫存)", "Confirm Upgrade (Keeps Pose & Items)");

                AddOpt(group, confirmLbl, _ =>
                {
                    var p = GameController.instance?.playerCharacter;
                    if (p == null || capTo?.objectData == null || Is2DStationUpgraded(capTo.objectData)) return;
                    var sp2 = capIsWorkbench ? SpecsUpgradeWorkbench : SpecsUpgradeKitchen;
                    var ing2 = RvCatalogAndAssets.ResolveIngredients(sp2);
                    if (!Rv3DFurnitureManager.IsDevFreeBuildEnabled() && !RvCatalogAndAssets.ConsumeIngredients(p.characterData, null, ing2))
                    {
                        RvManager.ShowToast(RvL10n.L("升阶材料不足，请先备齐所需材料（检查随身背包）！", "升階材料不足，請先備齊所需材料（檢查隨身背包）！", "Insufficient upgrade materials!"), true);
                        return;
                    }
                    SetProp0(capTo.objectData, "1");
                    ApplyFurnitureVisualAndSetup(capTo);
                    EnsureFurnitureEnterRangeInteract(capTo);
                    RefreshInteractRowLabel(capTo, capDef);
                    MarkOwningChunkDirty(capTo, capTo.objectData);
                    RvManager.ShowToast(RvL10n.L(
                        $"已原地无损升阶为【{toName}】！按 [F] 可切换全部集成制造/实验平台。",
                        $"已原地無損升階為【{toName}】！按 [F] 可切換全部集成製造/實驗平台。",
                        $"Upgraded in-place to [{toName}]! Press [F] to pick any platform."), true);
                });

                if (!freeBuild)
                {
                    Rv3DFurnitureManager.AddIngredientCostLines(group, ings, counts);
                    if (!hasMats)
                        AddOpt(group, RvL10n.L("提示：尚缺材料，请先补齐再升级", "提示：尚缺材料，請先補齊再升級", "Insufficient materials!"), _ => { });
                }
                AddOpt(group, RvL10n.L("取消 / 暂不升级", "取消 / 暫不升級", "Cancel"), _ => { });
                panel.OpenPanel(group);
            }
            catch (Exception ex)
            {
                ZedRVPlugin.LogWarn("打开 2D 工作台升阶菜单异常: " + ex.Message);
            }
        }

        private static void Restore2DSofaIgnoredColliders(HumanCharacterController player)
        {
            if (_ignored2DSofaCols.Count == 0) return;
            var pCol = player != null ? player.physicalCollider : null;
            if (pCol != null)
            {
                for (int i = 0; i < _ignored2DSofaCols.Count; i++)
                {
                    var c = _ignored2DSofaCols[i];
                    if (c != null)
                    {
                        try { Physics2D.IgnoreCollision(pCol, c, false); } catch { }
                    }
                }
            }
            _ignored2DSofaCols.Clear();
        }

        private static void Exit2DSofaSit(HumanCharacterController player, bool restorePos)
        {
            var prev = _sitting2DSofa;
            Vector3 standPos = _sitting2DSofaStandPos;
            _sitting2DSofa = null;
            _sitting2DSofaPtr = IntPtr.Zero;
            _sitting2DSofaEnteredAt = -999f;

            Restore2DSofaIgnoredColliders(player);

            if (player != null)
            {
                try
                {
                    if (restorePos && standPos != Vector3.zero)
                        player.transform.position = new Vector3(standPos.x, standPos.y, player.transform.position.z);
                    player.ResumeRuntimeAnimation();
                    player.holsterWeapon = false;
                    player.PullOutWeapon();
                    player.hasSitReturnPosition = false;
                    player.hasSitAnchor = false;
                }
                catch { }
            }

            if (prev != null && prev.objectData != null && TryGetDef(prev.objectData.objectAttrId, out var pd))
                RefreshInteractRowLabel(prev, pd);
        }

        private static void SitOn2DSofa(TerrainObject to)
        {
            var player = GameController.instance?.playerCharacter;
            if (to == null || to.objectData == null || player == null) return;

            bool alreadySittingHere = _sitting2DSofa == to || _sitting2DSofaPtr == to.Pointer;
            if (alreadySittingHere)
            {
                Exit2DSofaSit(player, restorePos: true);
                return;
            }

            if (_sitting2DSofa != null)
                Exit2DSofaSit(player, restorePos: true);

            // 实证 suffix = { "_s.png", "_n.png", "_e.png", "_w.png" } -> dir 0/1/2/3
            int dir = NormalizeDir(to.objectData.direction);
            Vector2 front;
            Vector2 seatOffset;
            switch (dir)
            {
                case 1:  front = new Vector2(0f, 1f);  seatOffset = new Vector2(0f, 0.10f);  break;
                case 2:  front = new Vector2(1f, 0f);  seatOffset = new Vector2(0.10f, 0.05f); break;
                case 3:  front = new Vector2(-1f, 0f); seatOffset = new Vector2(-0.10f, 0.05f); break;
                default: front = new Vector2(0f, -1f); seatOffset = new Vector2(0f, -0.10f); break;
            }

            _sitting2DSofaStandPos = player.transform.position;
            try { player.RememberSitReturnPosition(_sitting2DSofaStandPos); } catch { }

            Restore2DSofaIgnoredColliders(player);
            if (player.physicalCollider != null)
            {
                try
                {
                    var cols = to.GetComponentsInChildren<Collider2D>(true);
                    if (cols != null)
                    {
                        for (int i = 0; i < cols.Length; i++)
                        {
                            var c = cols[i];
                            if (c == null || c.isTrigger) continue;
                            try
                            {
                                Physics2D.IgnoreCollision(player.physicalCollider, c, true);
                                _ignored2DSofaCols.Add(c);
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }

            Vector2 seatPos = (Vector2)to.transform.position + seatOffset;
            _sitting2DSofa = to;
            _sitting2DSofaPtr = to.Pointer;
            _sitting2DSofaEnteredAt = Time.unscaledTime;

            try
            {
                player.TurnOffLight();
                player.HolsterWeapon(false, true);
                player.holsterWeapon = true;
                if (player.m_rigidbody != null) player.m_rigidbody.velocity = Vector2.zero;
                player.SuspendRuntimeAnimation(10000f);
                player.transform.position = new Vector3(seatPos.x, seatPos.y, player.transform.position.z);
                player.transform.eulerAngles = Vector3.zero;
                if (player.spriteParent != null)
                {
                    player.spriteParent.localRotation = Quaternion.identity;
                    if (Mathf.Abs(front.x) > 0.15f)
                    {
                        Vector3 sc = player.spriteParent.localScale;
                        sc.x = front.x < 0f ? -Mathf.Abs(sc.x) : Mathf.Abs(sc.x);
                        player.spriteParent.localScale = sc;
                    }
                }
                player.animator?.SetBool("IsSleeping", false);
                player.animator?.Play("Human_SitOnChair");
                player.LookAtPosition(seatPos + front * 10f, true);
            }
            catch { }

            if (TryGetDef(to.objectData.objectAttrId, out var sofaDef))
                RefreshInteractRowLabel(to, sofaDef);

            RvManager.ShowToast(RvL10n.L(
                "已坐到卡座沙发上（推方向键 / 按 [Space] / 再按 [F] 起身）。",
                "已坐到卡座沙發上（推方向鍵 / 按 [Space] / 再按 [F] 起身）。",
                "Seated on the dinette sofa (WASD / [Space] / [F] to stand up)."), false);
        }

        private static void OpenSimpleSleepMenu(TerrainObject to, RvFurnDef def)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                var group = new CommonOptionGroupData();
                group.titleStr = def.GetName();
                group.optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>();
                var cap = to;

                AddOpt(group, RvL10n.L("小睡 2 小时", "小睡 2 小時", "Nap 2 hours"), _ => TriggerSleep(cap, 2f / 24f));
                AddOpt(group, RvL10n.L("小睡 4 小时", "小睡 4 小時", "Nap 4 hours"), _ => TriggerSleep(cap, 4f / 24f));
                AddOpt(group, RvL10n.L("睡到精力恢复", "睡到精力恢復", "Sleep until rested"), _ => TriggerSleep(cap, 6f / 24f));
                AddOpt(group, RvL10n.L("睡到天亮（清晨 6:00）", "睡到天亮（清晨 6:00）", "Sleep until dawn (06:00)"), _ =>
                {
                    float days = 8f / 24f;
                    try
                    {
                        var gd = GameController.instance?.gameData;
                        if (gd != null)
                        {
                            float tod = gd.inGameTime - Mathf.Floor(gd.inGameTime);
                            float diff = 0.25f - tod;
                            if (diff < 1f / 24f) diff += 1f;
                            days = Mathf.Clamp(diff, 2f / 24f, 18f / 24f);
                        }
                    }
                    catch { }
                    TriggerSleep(cap, days);
                });
                panel.OpenPanel(group);
            }
            catch { }
        }

        private static void TriggerSleep(TerrainObject to, float sleepDays)
        {
            try
            {
                var tc = TimeController.instance;
                var player = GameController.instance?.playerCharacter;
                if (tc == null || player == null || to == null) return;
                if (TimeController.IsPlayerTooAwakeToSleep())
                {
                    RvManager.ShowToast(RvL10n.L("现在精力还很充足睡不着哦~", "現在精力還很充足睡不著哦~", "You are too wide awake to sleep right now!"), true);
                    return;
                }
                if (_sitting2DSofa != null || player.isSitting)
                {
                    Restore2DSofaIgnoredColliders(player);
                    var prev = _sitting2DSofa;
                    _sitting2DSofa = null;
                    _sitting2DSofaPtr = IntPtr.Zero;
                    _sitting2DSofaEnteredAt = -999f;
                    if (prev != null && prev.objectData != null && TryGetDef(prev.objectData.objectAttrId, out var pd))
                        RefreshInteractRowLabel(prev, pd);
                    try
                    {
                        player.ResumeRuntimeAnimation();
                        player.hasSitReturnPosition = false;
                        player.hasSitAnchor = false;
                    }
                    catch { }
                }
                int dir = NormalizeDir(to.objectData != null ? to.objectData.direction : 0);
                int sleepDir = dir == 2 ? 2 : (dir == 3 ? 3 : 0);
                if (to.objectData != null && TryGetDef(to.objectData.objectAttrId, out var bedDef) && bedDef.Func == RvFurnFunc.SofaBed)
                {
                    sleepDir = dir == 0 ? 2 : (dir == 1 ? 3 : 0);
                }
                tc.StartSleeping(Mathf.Max(1f / 24f, sleepDays), to.transform.position, sleepDir, 2.0f, false);
            }
            catch { }
        }

        private static void OpenPurifierMenu(TerrainObject to, RvFurnDef def, HumanCharacterController player)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                float liters = GetPurifierLiters(to.objectData);
                var group = new CommonOptionGroupData();
                group.titleStr = $"{def.GetName()} ({liters:0.0} / 120.0 L)";
                group.optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>();
                var cap = to;

                AddOpt(group, RvL10n.L("饮用一杯洁净水 (消耗 0.5L · 回复 40% 口渴)", "飲用一杯潔淨水 (消耗 0.5L · 回覆 40% 口渴)", "Drink Clean Water (0.5L -> +40% Thirst)"), _ =>
                {
                    float cur = GetPurifierLiters(cap.objectData);
                    if (cur < 0.5f)
                    {
                        RvManager.ShowToast(RvL10n.L("滤水器内洁净水不足，请等待雨水收集或冷凝制水！", "濾水器內潔淨水不足，請等待雨水收集或冷凝製水！", "Not enough purified water left! Wait for condensation or rain."), true);
                        return;
                    }
                    var p = GameController.instance?.playerCharacter;
                    var st = p?.characterData?.characterStatusData;
                    if (st != null)
                    {
                        float maxT = Mathf.Max(100f, st.maxThirst);
                        st.thirst = Mathf.Min(maxT, st.thirst + maxT * 0.40f);
                    }
                    SetPurifierLiters(cap, cur - 0.5f);
                    RefreshInteractRowLabel(cap, def);
                    RvManager.ShowToast(RvL10n.L($"甘甜清凉！剩余净水 {cur - 0.5f:0.0}L。", $"甘甜清涼！剩餘淨水 {cur - 0.5f:0.0}L。", $"Refreshing clean water! Remaining: {cur - 0.5f:0.0}L."), true);
                });

                if (RvManager.TryFindParkedRvAtPosition(to.transform.position, to.objectData.zLayer, out var rv) && rv?.Record != null)
                {
                    AddOpt(group, RvL10n.L("向所在房车净水箱补注全部余水", "向所在房車淨水箱補註全部餘水", "Transfer Reserve to Parked RV Tank"), _ =>
                    {
                        float cur = GetPurifierLiters(cap.objectData);
                        float room = Mathf.Max(0f, rv.Record.MaxWaterLiters - rv.Record.CleanWaterLiters);
                        float xfer = Mathf.Min(cur, room);
                        if (xfer < 0.1f)
                        {
                            RvManager.ShowToast(RvL10n.L("净水箱已满或当前无多余净水可转。", "淨水箱已滿或當前無多餘淨水可轉。", "RV tank is full or purifier tank is empty."), false);
                            return;
                        }
                        SetPurifierLiters(cap, cur - xfer);
                        rv.Record.CleanWaterLiters += xfer;
                        RvStatePersistence.SaveCurrentWorld();
                        RefreshInteractRowLabel(cap, def);
                        RvManager.ShowToast(RvL10n.L($"已向房车净水箱注入 {xfer:0.0}L 洁净水！", $"已向房車淨水箱注入 {xfer:0.0}L 潔淨水！", $"Transferred {xfer:0.0}L of clean water to the RV tank!"), true);
                    });
                }

                panel.OpenPanel(group);
            }
            catch { }
        }

        private static void HandleSucculentInteract(HumanCharacterController player)
        {
            if (Time.unscaledTime - _lastSucculentUseAt < 90f)
            {
                RvManager.ShowToast(RvL10n.L("小多肉刚浇过水啦，翠绿饱满的，看着心情就很棒~", "小多肉剛澆過水啦，翠綠飽滿的，看著心情就很棒~", "Your succulent was watered recently and looks happy and vibrant!"), false);
                return;
            }
            _lastSucculentUseAt = Time.unscaledTime;
            try
            {
                var st = player?.characterData?.characterStatusData;
                if (st != null)
                {
                    st.sanity = Mathf.Min(st.maxSanity, st.sanity + Mathf.Max(8f, st.maxSanity * 0.12f));
                    st.fatigue = Mathf.Min(st.maxFatigue, st.fatigue + st.maxFatigue * 0.08f);
                }
            }
            catch { }
            RvManager.ShowToast(RvL10n.L("帮窗台上的小多肉松了松土，在末日里也守住了一份温柔小家感！(+心情/舒缓疲劳)", "幫窗台上的小多肉鬆了鬆土，在末日裡也守住了一份溫柔小家感！(+心情/舒緩疲勞)", "Tended the little succulent pot — brings warmth to the apocalypse! (+Sanity)"), true);
        }

        private static void OpenInverterMenu(TerrainObject to, RvFurnDef def, HumanCharacterController player)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                bool inRv = RvManager.TryFindParkedRvAtPosition(to.transform.position, to.objectData.zLayer, out var rv) && rv?.Record != null;
                var group = new CommonOptionGroupData();
                group.titleStr = inRv
                    ? RvL10n.L($"{def.GetName()} · 已为房车扩容 (+180Wh)", $"{def.GetName()} · 已為房車擴容 (+180Wh)", $"{def.GetName()} · +180Wh RV Capacity Active")
                    : def.GetName();
                group.optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>();

                AddOpt(group, RvL10n.L("为随身手持照明与装备/背包电池充满电", "為隨身手持照明與裝備/背包電池充滿電", "Recharge Carried Flashlight & Batteries"), _ =>
                {
                    int charged = RechargePlayerGearAndBatteries(GameController.instance?.playerCharacter);
                    RvManager.ShowToast(charged > 0
                        ? RvL10n.L($"壁挂逆变柜供电成功！已为 {charged} 件随身用电装备/电池补满电力！", $"壁掛逆變櫃供電成功！已為 {charged} 件隨身用電裝備/電池補滿電力！", $"Recharged {charged} carried powered gear / battery items!")
                        : RvL10n.L("随身照明装备与电池电量均已饱满。", "隨身照明裝備與電池電量均已飽滿。", "All carried powered items & batteries are already full!"), true);
                });

                panel.OpenPanel(group);
            }
            catch { }
        }

        internal static int RechargePlayerGearAndBatteries(HumanCharacterController player)
        {
            if (player?.characterData == null) return 0;
            int count = 0;
            try
            {
                var im = ItemManager.instance;
                var chargedPtrs = new HashSet<IntPtr>();

                void ReturnOrDropOverflow(ItemData leftover)
                {
                    if (leftover == null) return;
                    bool placed = (player.characterData.inventoryData != null && player.characterData.inventoryData.TryAddItem(leftover, true, true)) ||
                                  player.AddItemToCharacter(leftover, true);
                    if (!placed)
                    {
                        try
                        {
                            sbyte zl = player.characterData != null ? player.characterData.zLevel : (sbyte)0;
                            GameController.instance?.DropItemByPlayer(leftover, (Vector2)player.transform.position, 0f, 0f, 0, zl);
                        }
                        catch { }
                    }
                }

                void TryChargeBatteryItem(ItemData bat, ref bool anyCharged)
                {
                    if (bat == null || bat.itemId < 0 || im == null) return;
                    var bAttr = im.FindItemAttrById(bat.itemId);
                    var bFeat = bAttr?.GetItemFeatureByFeatureType(ItemFeatureType.Battery)?.TryCast<ItemFeature_Battery>();
                    if (bFeat != null)
                    {
                        bool needs = ItemFeature_Battery.GetChargeFraction(bat) < 0.995f || bat.durability < 99.5f;
                        if (needs)
                        {
                            if (ItemFeature_Battery.ChargeBattery(bat, 999999f)) anyCharged = true;
                            if (bat.durability < 99.5f) { bat.durability = 100f; anyCharged = true; }
                        }
                    }
                    else if (bat.durability < 99.5f)
                    {
                        bat.durability = 100f;
                        anyCharged = true;
                    }
                }

                void TryRechargeSingleItem(ItemData it)
                {
                    if (it == null || it.itemId < 0 || im == null) return;
                    if (!chargedPtrs.Add(it.Pointer)) return;

                    var attr = im.FindItemAttrById(it.itemId);
                    if (attr == null) return;

                    bool did = false;

                    // 1. 独立电池物品：同时走原版 ItemFeature_Battery.ChargeBattery 属性存电与 durability=100
                    var batFeat = attr.GetItemFeatureByFeatureType(ItemFeatureType.Battery)?.TryCast<ItemFeature_Battery>();
                    if (batFeat != null)
                    {
                        TryChargeBatteryItem(it, ref did);
                    }

                    // 2. 内置电池仓装备（手电、头灯、夜视仪、便携冰箱、小风扇等）：安全拆出->充满->原样装回
                    var boxFeat = attr.GetItemFeatureByFeatureType(ItemFeatureType.BatteryBox)?.TryCast<ItemFeature_BatteryBox>();
                    if (boxFeat != null)
                    {
                        float frac = 1f;
                        try { frac = ItemFeature_BatteryBox.GetBatteryPowerFraction(it); } catch { frac = 1f; }
                        if (frac < 0.995f)
                        {
                            int slotCap = 1;
                            if (!string.IsNullOrEmpty(boxFeat.batteryNumber) &&
                                int.TryParse(boxFeat.batteryNumber.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedCap))
                            {
                                slotCap = parsedCap;
                            }
                            int maxPull = Mathf.Clamp(slotCap, 1, 8);
                            var pulled = new List<ItemData>(maxPull);
                            for (int k = 0; k < maxPull; k++)
                            {
                                ItemData b = null;
                                try { b = ItemFeature_BatteryBox.RemoveBattery(it); } catch { b = null; }
                                if (b == null) break;
                                TryChargeBatteryItem(b, ref did);
                                pulled.Add(b);
                            }
                            for (int k = pulled.Count - 1; k >= 0; k--)
                            {
                                bool added = false;
                                try { added = ItemFeature_BatteryBox.TryAddBattery(it, pulled[k]); } catch { added = false; }
                                if (!added) ReturnOrDropOverflow(pulled[k]);
                            }
                        }
                    }

                    // 3. 外骨骼内置电源（同步写入 KEY_BATTERY_DURABILITY 属性与 durability）
                    try
                    {
                        if (ExoskeletonBatterySwap.IsBatteryPowered(it.itemId))
                        {
                            float exoDur = ExoskeletonBatterySwap.ReadStoredBatteryDurability(it);
                            if (exoDur < 99.5f || it.durability < 99.5f)
                            {
                                it.durability = 100f;
                                it.SetProperty(ExoskeletonBatterySwap.KEY_BATTERY_DURABILITY, "100");
                                did = true;
                            }
                        }
                    }
                    catch { }

                    // 4. 电动枪械内嵌电池属性兜底（先判空并确保存在有效键值对）
                    try
                    {
                        var rwAttr = attr.TryCast<ItemAttr_RangedWeapon>();
                        if (rwAttr != null && rwAttr.batteryEnergyPerSec > 0.0001f)
                        {
                            string bKey = ItemAttr_RangedWeapon.KEY_BATTERY_DURABILITY;
                            if (!string.IsNullOrEmpty(bKey))
                            {
                                string rawB = it.GetProperty(bKey);
                                if (!float.TryParse(rawB, NumberStyles.Float, CultureInfo.InvariantCulture, out float bw) || bw < 99.5f)
                                {
                                    it.SetProperty(bKey, "100");
                                    did = true;
                                }
                            }
                        }
                    }
                    catch { }

                    // 5. 纯耐久型照明工具/便携充电器/太阳能充能器兜底
                    if (attr.itemFeatures != null &&
                        (attr.itemFeatures.Contains(ItemFeatureType.LightingTool) ||
                         attr.itemFeatures.Contains(ItemFeatureType.PortableCharger) ||
                         attr.itemFeatures.Contains(ItemFeatureType.SolarCharger)) &&
                        batFeat == null && boxFeat == null)
                    {
                        if (it.durability < 99.5f)
                        {
                            it.durability = 100f;
                            did = true;
                        }
                    }

                    if (did) count++;
                }

                var eq = player.characterData.characterEquipmentData;
                if (eq != null)
                {
                    TryRechargeSingleItem(eq.lightingToolItemData);
                    TryRechargeSingleItem(eq.exoskeletonItemData);
                    TryRechargeSingleItem(eq.specialEquipmentItemData);
                    TryRechargeSingleItem(eq.hatItemData);
                    TryRechargeSingleItem(eq.headDecorationItemData);
                    TryRechargeSingleItem(eq.faceMaskItemData);
                    TryRechargeSingleItem(eq.backpackItemData);

                    if (eq.handheldDeviceItemDataAry != null)
                    {
                        for (int i = 0; i < eq.handheldDeviceItemDataAry.Length; i++)
                            TryRechargeSingleItem(eq.handheldDeviceItemDataAry[i]);
                    }
                    if (eq.weaponItemDataAry != null)
                    {
                        for (int i = 0; i < eq.weaponItemDataAry.Length; i++)
                            TryRechargeSingleItem(eq.weaponItemDataAry[i]);
                    }
                }

                var visited = new HashSet<IntPtr>();
                void Scan(InventoryData inv, int depth)
                {
                    if (inv?.itemList == null || depth > 4 || !visited.Add(inv.Pointer)) return;
                    for (int i = 0; i < inv.itemList.Count; i++)
                    {
                        var it = inv.itemList[i];
                        if (it == null || it.itemId < 0) continue;
                        TryRechargeSingleItem(it);
                        if (it.inventoryData != null) Scan(it.inventoryData, depth + 1);
                    }
                }

                Scan(player.characterData.inventoryData, 0);
                var carried = player.characterData.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++) Scan(carried[i], 0);
                }

                if (count > 0)
                {
                    try { player.RefreshEquipmentGains(); } catch { }
                    try { GameController.instance?.RefreshInventoryPanels(); } catch { }
                }
            }
            catch { }
            return count;
        }

        private static void OpenSearchlightMenu(TerrainObject to, RvFurnDef def)
        {
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;
                bool sOn = GetSwitchOn(to.objectData, true);
                var group = new CommonOptionGroupData();
                group.titleStr = def.GetName();
                group.optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>();
                var cap = to;

                AddOpt(group, sOn
                    ? RvL10n.L("关闭战术探照灯", "關閉戰術探照燈", "Turn Off Searchlight")
                    : RvL10n.L("开启战术探照灯", "開啟戰術探照燈", "Turn On Searchlight"), _ =>
                {
                    bool next = !GetSwitchOn(cap.objectData, true);
                    SetProp0(cap.objectData, next ? "1" : "0");
                    SyncFurnitureLightVisual(cap, def, NormalizeDir(cap.objectData.direction));
                    RefreshInteractRowLabel(cap, def);
                });

                AddOpt(group, RvL10n.L("顺时针旋转 90° 照射朝向", "順時針旋轉 90° 照射朝向", "Rotate Beam 90° Clockwise"), _ =>
                {
                    if (cap?.objectData == null) return;
                    // ZED ZONE dirs: 0=S -> 3=W -> 1=N -> 2=E -> 0=S
                    int nextDir = cap.objectData.direction switch { 0 => 3, 3 => 1, 1 => 2, _ => 0 };
                    cap.objectData.direction = nextDir;
                    ApplyFurnitureVisualAndSetup(cap);
                    MarkOwningChunkDirty(cap, cap.objectData);
                    string dirTxt = nextDir switch
                    {
                        1 => RvL10n.L("朝北", "朝北", "North"),
                        2 => RvL10n.L("朝東".Replace('東', '东'), "朝東", "East"),
                        3 => RvL10n.L("朝西", "朝西", "West"),
                        _ => RvL10n.L("朝南", "朝南", "South"),
                    };
                    RvManager.ShowToast(RvL10n.L($"探照灯已转向：{dirTxt}", $"探照燈已轉向：{dirTxt}", $"Searchlight aimed {dirTxt}"), false);
                });

                panel.OpenPanel(group);
            }
            catch { }
        }

        internal static void OpenMultiPlatformStationMenu(GameObject stationGo, bool isAdvWorkbench, Action ensureStationInventories)
        {
            if (stationGo == null) return;
            try
            {
                var panel = CommonOptionPanel.instance;
                if (panel == null) return;

                var group = new CommonOptionGroupData
                {
                    titleStr = isAdvWorkbench
                        ? RvL10n.L("重工精密集成工作台 · 选择制造平台", "重工精密集成工作檯 · 選擇製造平台", "Precision Multi-Lathe Bench · Select Platform")
                        : RvL10n.L("全能生化厨药集成台 · 选择合成台", "全能生化廚藥集成檯 · 選擇合成檯", "Bio-Chem & Culinary Station · Select Platform"),
                    optionDatas = new Il2CppSystem.Collections.Generic.List<CommonOptionData>(),
                };

                if (isAdvWorkbench)
                {
                    AddStationOpt(group, stationGo, CraftPlatform.workbench, ensureStationInventories,
                        RvL10n.L("标准精密工作台 (Workbench)", "標準精密工作檯 (Workbench)", "Precision Workbench"));
                    AddStationOpt(group, stationGo, CraftPlatform.simpleLathe, ensureStationInventories,
                        RvL10n.L("简易机械车床 (Simple Lathe)", "簡易機械車床 (Simple Lathe)", "Simple Lathe"));
                    AddStationOpt(group, stationGo, CraftPlatform.advancedLathe, ensureStationInventories,
                        RvL10n.L("高级精密车床 (Advanced Lathe)", "高級精密車床 (Advanced Lathe)", "Advanced Lathe"));
                    AddStationOpt(group, stationGo, CraftPlatform.injectionMold, ensureStationInventories,
                        RvL10n.L("塑料热压注塑机 (Injection Mold)", "塑膠熱壓注塑機 (Injection Mold)", "Plastic Injection Mold"));
                    AddStationOpt(group, stationGo, CraftPlatform.reloader, ensureStationInventories,
                        RvL10n.L("弹药装填台 / 复装机 (Ammo Reloader)", "彈藥裝填檯 / 複裝機 (Ammo Reloader)", "Ammo Loader Bench (Reloader)"));
                    AddStationOpt(group, stationGo, CraftPlatform.Printer_Plastic, ensureStationInventories,
                        RvL10n.L("聚乙烯 3D 打印机 (3D Plastic Printer)", "聚乙烯 3D 列印機 (3D Plastic Printer)", "3D Plastic Printer"));
                }
                else
                {
                    AddStationOpt(group, stationGo, CraftPlatform.Cooking, ensureStationInventories,
                        RvL10n.L("烹饪料理灶台 (Cooking Stove)", "烹飪料理灶檯 (Cooking Stove)", "Cooking Stove"));
                    AddStationOpt(group, stationGo, CraftPlatform.MedicineBench, ensureStationInventories,
                        RvL10n.L("医药制药实验台 (Medicine Bench)", "醫藥製藥實驗檯 (Medicine Bench)", "Medicine Bench"));
                    AddStationOpt(group, stationGo, CraftPlatform.ChemicalBench, ensureStationInventories,
                        RvL10n.L("化学实验化工台 (Chemical Bench)", "化學實驗化工檯 (Chemical Bench)", "Chemical Bench"));
                    AddStationOpt(group, stationGo, CraftPlatform.CanWrapper, ensureStationInventories,
                        RvL10n.L("罐头密封封装机 (Can Wrapper)", "罐頭密封封裝機 (Can Wrapper)", "Can Wrapper Bench"));
                }

                panel.OpenPanel(group);
            }
            catch { }
        }

        internal static bool IsRvWorkbenchStationGo(GameObject go)
        {
            if (go == null) return false;
            var to = go.GetComponent<TerrainObject>();
            if (to?.objectData == null) return false;
            int aid = to.objectData.objectAttrId;
            return aid == RvCatalogAndAssets.FURN_FOLDING_WORKBENCH_ID ||
                   aid == RvCatalogAndAssets.FURN_ADV_WORKBENCH_ID;
        }

        internal static void OnWorkSequenceAddedPrefix(WorkSequenceData wsd)
        {
            if (wsd == null || !wsd.autoUpdate) return;
            try
            {
                var cp = CraftPanel._instance;
                if (cp != null && cp.gameObject != null && cp.gameObject.activeInHierarchy &&
                    IsRvWorkbenchStationGo(cp.CurrentTargetObject))
                {
                    wsd.autoUpdate = false;
                }
            }
            catch { }
        }

        private static void EnsureRvStationSequencesManualStart(GameObject stationGo)
        {
            if (!IsRvWorkbenchStationGo(stationGo)) return;
            try
            {
                var to = stationGo.GetComponent<TerrainObject>();
                var ids = to?.objectData?.workSequenceIDList;
                var wsm = WorkSequenceManager.instance;
                if (ids == null || wsm == null) return;
                for (int i = 0; i < ids.Count; i++)
                {
                    var wsd = wsm.GetWorkSequenceById(ids[i]);
                    if (wsd != null && wsd.autoUpdate)
                        wsd.autoUpdate = false;
                }
            }
            catch { }
        }

        private static void AddStationOpt(
            CommonOptionGroupData group,
            GameObject stationGo,
            CraftPlatform platform,
            Action ensureStationInventories,
            string label)
        {
            AddOpt(group, label, _ =>
            {
                try
                {
                    ensureStationInventories?.Invoke();
                    if (platform == CraftPlatform.Printer_Plastic)
                        EnsureRvStationSequencesManualStart(stationGo);
                    CraftPanel.instance?.OpenPanel(platform, stationGo);
                }
                catch { }
            });
        }

        private static void AddOpt(CommonOptionGroupData group, string label, Action<Il2CppSystem.Object> cb)
        {
            var opt = new CommonOptionData();
            opt.optionContent = label;
            opt.onSelectAction = (GameController.CommonDelegate)cb;
            group.optionDatas.Add(opt);
        }

        private static void RefreshInteractRowLabel(TerrainObject to, RvFurnDef def)
        {
            try
            {
                var im = InteractManager.instance;
                if (im?.interactObjectDataList == null || to == null) return;
                string fBtn = RvManager.GetInteractButtonName();
                string nextLabel = GetActionLabel(to, def);
                for (int i = 0; i < im.interactObjectDataList.Count; i++)
                {
                    var d = im.interactObjectDataList[i];
                    var dg = d?.interactObject != null ? d.interactObject.TryCast<GameObject>() : null;
                    if (dg != null && dg.Pointer == to.gameObject.Pointer && d.interactDataList != null)
                    {
                        for (int j = 0; j < d.interactDataList.Count; j++)
                        {
                            var row = d.interactDataList[j];
                            if (row != null && string.Equals(row.interactButtonName, fBtn, StringComparison.Ordinal))
                            {
                                row.interactStr = nextLabel;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private static void UpsertSingleInteractEntry(Il2CppSystem.Collections.Generic.List<InteractData> list, GameObject ownerGo, string btnName, string label, InteractManager.InteractDelegate act)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d != null && string.Equals(d.interactButtonName, btnName, StringComparison.Ordinal))
                {
                    d.interactStr = label;
                    d.interactAction = act;
                    d.interactObjectTemp = ownerGo;
                    d.holdingTime = 0f;
                    return;
                }
            }
            var item = new InteractData();
            item.interactStr = label;
            item.interactButtonName = btnName;
            item.holdingTime = 0f;
            item.interactObjectTemp = ownerGo;
            item.interactAction = act;
            list.Insert(0, item);
        }

        internal static bool TryGetAnyRvFurnitureMeta(
            int attrId,
            out string localizedName,
            out string localizedDesc,
            out RvIngredientSpec[] recipeSpecs,
            out RvFurnFunc? funcKind)
        {
            if (attrId == RvCatalogAndAssets.BUNK_BED_ATTR_ID)
            {
                localizedName = RvL10n.L("紧凑双层上下铺", "緊湊雙層上下鋪", "Compact Bunk Bed");
                localizedDesc = RvL10n.L("1床占地双人同睡！[F] 睡上铺 / [T] 睡下铺，支持实时躺卧小憩与盖被遮罩。", "1床佔地雙人同睡！[F] 睡上鋪 / [T] 睡下鋪，支援即時躺臥小憩與蓋被遮罩。", "2-tier bunk bed in 1 footprint! [F] Top / [T] Bottom, with real-time nap & blankets.");
                recipeSpecs = RvCatalogAndAssets.BunkBedBuildRecipeSpecs;
                funcKind = RvFurnFunc.SleepBed;
                return true;
            }
            if (_defsById.TryGetValue(attrId, out var def))
            {
                localizedName = def.GetName();
                localizedDesc = def.GetDesc();
                recipeSpecs = def.Recipe;
                funcKind = def.Func;
                return true;
            }
            localizedName = "";
            localizedDesc = "";
            recipeSpecs = null;
            funcKind = null;
            return false;
        }

        private static bool HasRespawnAnchor(Il2CppSystem.Collections.Generic.List<InteractData> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i];
                if (d != null && !string.IsNullOrEmpty(d.interactStr) &&
                    (d.interactStr.Contains("重生点") || d.interactStr.Contains("重生點") ||
                     d.interactStr.IndexOf("Respawn", StringComparison.OrdinalIgnoreCase) >= 0))
                    return true;
            }
            return false;
        }
    }
}
