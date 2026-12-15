using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedTitanMech
{
    internal enum TitanSlotType
    {
        Torso = 0,
        RightArm = 1,
        LeftShoulder = 2,
        Legs = 3,
        Core = 4,
    }

    internal sealed class TitanMatReqSpec
    {
        public string[] ModGuids;
        public int ModCount;
        public int VanillaPreferredId = -1;
        public string[] VanillaCnKeywords;
        public string[] VanillaEnKeywords;
        public int VanillaCount;
        public string LabelCn;
    }

    internal sealed class TitanResolvedIngredient
    {
        public int ItemId;
        public string Name;
        public int RequiredCount;
        public bool IsModMaterial;
    }

    internal sealed class TitanPartDef
    {
        public string Id;
        public TitanSlotType Slot;
        public string ModGuid;
        public int RuntimeItemId = -1;
        public string NameCn;
        public string StatsCn;
        public string IconFile;
        public Vector2Int GridSize;
        public float WeightKg;
        public float Price;
        public bool IsDefaultStarter;
        public TitanMatReqSpec[] Recipe;
        public Sprite IconSprite;
        public ItemAttr RegisteredAttr;
    }

    internal sealed class TitanAmmoDef
    {
        public string Id;
        public string ModGuid;
        public int RuntimeItemId = -1;
        public string NameCn;
        public string DescCn;
        public string IconFile;
        public int Capacity;
        public float WeightKg;
        public float Price;
        public TitanMatReqSpec[] Recipe;
        public Sprite IconSprite;
        public ItemAttr RegisteredAttr;
    }

    internal sealed class TitanAmmoRackEntry
    {
        public string AmmoId;
        public int Remaining;
    }

    internal sealed class TitanLoadoutState
    {
        public string LiveryId = "wasteland_olive";
        public string TorsoId = "torso_standard";
        public string RightArmId = "arm_vulcan";
        public string LeftShoulderId = "left_grenade";
        public string LegsId = "legs_hydraulic";
        public string CoreId = "core_diesel";
        public float ReactorFuel = -1f;
        public string PaintUid = "";
        public string CustomThemeId = "";
        public bool PaintRealisticShade = true;
        public readonly List<TitanAmmoRackEntry> AmmoRack = new List<TitanAmmoRackEntry>(16);

        internal TitanLoadoutState Clone()
        {
            var c = new TitanLoadoutState
            {
                LiveryId = LiveryId,
                TorsoId = TorsoId,
                RightArmId = RightArmId,
                LeftShoulderId = LeftShoulderId,
                LegsId = LegsId,
                CoreId = CoreId,
                ReactorFuel = ReactorFuel,
                PaintUid = PaintUid ?? "",
                CustomThemeId = CustomThemeId ?? "",
                PaintRealisticShade = PaintRealisticShade,
            };
            for (int i = 0; i < AmmoRack.Count; i++)
            {
                if (AmmoRack[i] != null && AmmoRack[i].Remaining > 0)
                {
                    c.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = AmmoRack[i].AmmoId, Remaining = AmmoRack[i].Remaining });
                }
            }
            return c;
        }

        internal bool IsDriveReady()
        {
            return !string.IsNullOrEmpty(TorsoId) && !string.IsNullOrEmpty(LegsId) && !string.IsNullOrEmpty(CoreId);
        }

        internal int MaxAmmoCrateSlots => string.Equals(CoreId, "core_autoloader", StringComparison.Ordinal) ? 16 : 8;

        internal int GetTotalAmmo(string ammoId)
        {
            if (string.IsNullOrEmpty(ammoId)) return 0;
            int sum = 0;
            for (int i = 0; i < AmmoRack.Count; i++)
            {
                var e = AmmoRack[i];
                if (e != null && string.Equals(e.AmmoId, ammoId, StringComparison.Ordinal) && e.Remaining > 0)
                    sum += e.Remaining;
            }
            return sum;
        }

        internal string GetPartIdForSlot(TitanSlotType slot)
        {
            switch (slot)
            {
                case TitanSlotType.Torso: return TorsoId ?? "";
                case TitanSlotType.RightArm: return RightArmId ?? "";
                case TitanSlotType.LeftShoulder: return LeftShoulderId ?? "";
                case TitanSlotType.Legs: return LegsId ?? "";
                case TitanSlotType.Core: return CoreId ?? "";
                default: return "";
            }
        }

        internal void SetPartIdForSlot(TitanSlotType slot, string partId)
        {
            string val = partId ?? "";
            switch (slot)
            {
                case TitanSlotType.Torso: TorsoId = val; break;
                case TitanSlotType.RightArm: RightArmId = val; break;
                case TitanSlotType.LeftShoulder: LeftShoulderId = val; break;
                case TitanSlotType.Legs: LegsId = val; break;
                case TitanSlotType.Core: CoreId = val; break;
            }
        }
    }

    internal static class TitanModularCatalog
    {
        internal const int FACTORY_BUILDING_ATTR_ID = 889550;
        internal const string PROP_CRATE_AMMO_LEFT = "tm_ammo_left";
        internal const string PROP_TORSO_HP_RATIO = "tm_hp_ratio";

        internal static readonly Dictionary<string, TitanPartDef> PartsById = new Dictionary<string, TitanPartDef>(StringComparer.Ordinal);
        internal static readonly List<TitanPartDef> AllParts = new List<TitanPartDef>(20);
        internal static readonly Dictionary<string, TitanAmmoDef> AmmosById = new Dictionary<string, TitanAmmoDef>(StringComparer.Ordinal);
        internal static readonly List<TitanAmmoDef> AllAmmos = new List<TitanAmmoDef>(6);
        internal static readonly Dictionary<int, TitanPartDef> PartsByItemId = new Dictionary<int, TitanPartDef>();
        internal static readonly Dictionary<int, TitanAmmoDef> AmmosByItemId = new Dictionary<int, TitanAmmoDef>();

        internal static Sprite FactoryIconSprite { get; private set; }
        internal static Sprite FactoryWorldPreviewSprite { get; private set; }
        internal static bool ItemsInjected { get; private set; }
        private static bool _catalogInit;
        private static readonly List<UnityEngine.Object> _pinnedAssets = new List<UnityEngine.Object>(32);

        private static TitanMatReqSpec Req(
            string[] modGuids, int modCnt,
            int vanId, string[] cnKeys, string[] enKeys, int vanCnt, string labelCn)
        {
            return new TitanMatReqSpec
            {
                ModGuids = modGuids ?? Array.Empty<string>(),
                ModCount = modCnt,
                VanillaPreferredId = vanId,
                VanillaCnKeywords = cnKeys ?? Array.Empty<string>(),
                VanillaEnKeywords = enKeys ?? Array.Empty<string>(),
                VanillaCount = vanCnt,
                LabelCn = labelCn,
            };
        }

        private static TitanMatReqSpec AlloyPlate(int cnt, int indCnt = 0) => Req(
            new[] { "xiyue.industry.part.composite_armor_plate", "xiyue.industry.ingot.duralumin" },
            indCnt > 0 ? indCnt : Math.Max(4, cnt / 2),
            66, new[] { "合金板材", "金属板材", "钢板", "铁板" }, new[] { "Alloy Plate", "Metal Plate" }, cnt, "合金板材");

        private static TitanMatReqSpec MetalPlate(int cnt) => Req(
            new[] { "xiyue.industry.ingot.duralumin", "xiyue.industry.ingot.spring_steel" },
            Math.Max(3, cnt / 2),
            59, new[] { "金属板材", "铁块", "铁板" }, new[] { "Metal Plate", "Iron" }, cnt, "金属板材");

        private static TitanMatReqSpec AlloyPart(int cnt) => Req(
            new[] { "xiyue.industry.part.precision_gearbox", "xiyue.industry.ingot.titanium" },
            Math.Max(3, cnt / 2),
            64, new[] { "合金零件", "机械元件", "精密零件" }, new[] { "Alloy Part", "Mechanical" }, cnt, "合金零件");

        private static TitanMatReqSpec MechPart(int cnt) => Req(
            new[] { "xiyue.industry.part.precision_gearbox" },
            Math.Max(2, cnt / 3),
            61, new[] { "机械元件", "精密零件", "零件" }, new[] { "Mechanical", "Precision" }, cnt, "机械元件");

        private static TitanMatReqSpec MotorCore(int cnt) => Req(
            new[] { "xiyue.industry.part.precision_gearbox", "xiyue.industry.part.hv_cable" },
            cnt * 2,
            1081, new[] { "压缩机零件", "机械元件" }, new[] { "Compressor", "Mechanical" }, cnt, "压缩机零件");

        private static TitanMatReqSpec HarmonicGear(int cnt, int vanillaPrimaryId = 29, string vanillaLabel = "精密零件") => Req(
            new[] { "xiyue.industry.part.precision_gearbox" },
            cnt * 2,
            vanillaPrimaryId,
            new[] { vanillaLabel, "精密零件", "合金零件", "机械元件", "弹簧" },
            new[] { "Precision", "Alloy Part", "Mechanical", "Spring" },
            cnt, vanillaLabel);

        private static TitanMatReqSpec PowerModule(int cnt) => Req(
            new[] { "xiyue.industry.part.pcb_board", "xiyue.industry.part.hv_cable" },
            cnt * 2,
            85, new[] { "电瓶", "集成充电电池", "蓄电池" }, new[] { "Battery", "Accumulator" }, cnt, "电瓶");

        private static TitanMatReqSpec ArcModule(string[] modGuids, int modCnt, int vanCnt, string modLabel) => Req(
            modGuids,
            modCnt,
            1061, new[] { "电击组件", "电瓶" }, new[] { "ElectricShock", "Shock", "Battery" }, vanCnt, "电击组件");

        private static TitanMatReqSpec FlameModule(int cnt) => Req(
            new[] { "xiyue.industry.part.precision_gearbox", "xiyue.industry.ingot.duralumin" },
            Math.Max(2, cnt / 2),
            1060, new[] { "燃烧组件", "打火机" }, new[] { "Burn", "Flame", "Lighter" }, cnt, "燃烧组件");

        private static TitanMatReqSpec PressureTank(int cnt) => Req(
            new[] { "xiyue.industry.ingot.spring_steel", "xiyue.industry.ingot.duralumin" },
            Math.Max(2, cnt),
            67, new[] { "高压气罐", "金属板材" }, new[] { "Gas Cylinder", "Cylinder" }, cnt, "高压气罐");

        private static TitanMatReqSpec Gunpowder(int cnt) => Req(
            null,
            2,
            7, new[] { "火药", "发射药" }, new[] { "Gunpowder" }, cnt, "火药");

        private static TitanMatReqSpec PrecisionChip(int cnt) => Req(
            new[] { "xiyue.industry.part.pcb_board", "xiyue.industry.part.silicon_wafer" },
            Math.Max(2, cnt / 2),
            29, new[] { "精密零件", "电子零件", "电路板" }, new[] { "Precision", "Circuit", "Electronic" }, cnt, "精密零件");

        private static TitanMatReqSpec CopperWire(int cnt) => Req(
            new[] { "xiyue.industry.part.hv_cable" },
            Math.Max(2, cnt / 3),
            13, new[] { "铜丝", "电线", "铜线" }, new[] { "Copper Wire", "Wire" }, cnt, "铜丝");

        private static TitanMatReqSpec IronBlock(int cnt) => Req(
            new[] { "xiyue.industry.dust.iron", "xiyue.industry.ingot.spring_steel" },
            Math.Max(3, cnt / 2),
            8, new[] { "铁块", "废金属", "金属板材" }, new[] { "Iron", "Scrap Metal" }, cnt, "铁块");

        private static TitanMatReqSpec BioNemesisMat(string bioGuid, int cnt, int vanillaId, string[] cn, int vanCnt, string lbl) => Req(
            new[] { bioGuid, "xiyue.industry.bio.living_chitin" },
            cnt,
            vanillaId, cn, new[] { "Mutant", "Resonance" }, vanCnt, lbl);

        internal static TitanMatReqSpec[] FactoryBuildingRecipeSpecs = new TitanMatReqSpec[]
        {
            AlloyPlate(20, 10),
            MechPart(18),
            MotorCore(4),
            HarmonicGear(4),
            PowerModule(6),
        };

        internal static void EnsureCatalogInitialized()
        {
            if (_catalogInit) return;
            _catalogInit = true;

            AllParts.Clear();
            PartsById.Clear();
            AllAmmos.Clear();
            AmmosById.Clear();

            void AddP(TitanPartDef d)
            {
                d.ModGuid = "xiyue.titanmech.part." + d.Id;
                d.RuntimeItemId = BaseModData.ComputeRuntimeId(d.ModGuid);
                PartsById[d.Id] = d;
                AllParts.Add(d);
            }

            void AddA(TitanAmmoDef a)
            {
                a.ModGuid = "xiyue.titanmech.ammo." + a.Id;
                a.RuntimeItemId = BaseModData.ComputeRuntimeId(a.ModGuid);
                AmmosById[a.Id] = a;
                AllAmmos.Add(a);
            }

            // 1. Torsos (3x3)
            AddP(new TitanPartDef
            {
                Id = "torso_standard", Slot = TitanSlotType.Torso,
                NameCn = "制式楔形重装座舱", GridSize = new Vector2Int(3, 3), IconFile = "part_torso_standard.png",
                WeightKg = 42f, Price = 2400f, IsDefaultStarter = true,
                StatsCn = "装甲 25,000 | 基础货舱 12×16 (192格) | 均衡机动与泛用防护",
                Recipe = new[] { MetalPlate(16), MechPart(10), CopperWire(10), PrecisionChip(6) },
            });
            AddP(new TitanPartDef
            {
                Id = "torso_fortress", Slot = TitanSlotType.Torso,
                NameCn = "“破城犀”反应装甲堡垒座舱", GridSize = new Vector2Int(3, 3), IconFile = "part_torso_fortress.png",
                WeightKg = 45f, Price = 5200f,
                StatsCn = "装甲 42,000 | 正面减伤 +35% | 基础货舱 12×30 (360格) | 步速 -12%",
                Recipe = new[] { AlloyPlate(22, 12), AlloyPart(12), BioNemesisMat("xiyue.industry.bio.nemesis_behemoth_horn", 2, 1050, new[] { "突变组织", "合金板材" }, 6, "突变组织"), PowerModule(4) },
            });
            AddP(new TitanPartDef
            {
                Id = "torso_recon", Slot = TitanSlotType.Torso,
                NameCn = "“猎坦”相控阵火控侦察座舱", GridSize = new Vector2Int(3, 3), IconFile = "part_torso_recon.png",
                WeightKg = 34f, Price = 4800f,
                StatsCn = "装甲 18,500 | 炮塔转速 +45% | 基础货舱 10×12 (120格) | 暴击穿甲 +20%",
                Recipe = new[] { AlloyPlate(12, 8), PrecisionChip(12), BioNemesisMat("xiyue.industry.bio.neural_bundle", 2, 1053, new[] { "突变神经组织", "突变组织" }, 3, "突变神经组织"), CopperWire(14) },
            });

            // 2. Right Arm Primary Weapons (3x2)
            AddP(new TitanPartDef
            {
                Id = "arm_vulcan", Slot = TitanSlotType.RightArm,
                NameCn = "30mm 六管火神旋转机炮", GridSize = new Vector2Int(3, 2), IconFile = "part_arm_vulcan.png",
                WeightKg = 32f, Price = 2600f, IsDefaultStarter = true,
                StatsCn = "左键极速扫射 | 单发 520 贯穿×4 | 消耗【30mm 穿甲机炮弹链箱】",
                Recipe = new[] { MetalPlate(14), MechPart(14), MotorCore(2), CopperWire(8) },
            });
            AddP(new TitanPartDef
            {
                Id = "arm_railgun", Slot = TitanSlotType.RightArm,
                NameCn = "105mm “猎坦”超长电磁重炮", GridSize = new Vector2Int(3, 2), IconFile = "part_arm_railgun.png",
                WeightKg = 38f, Price = 5800f,
                StatsCn = "左键长按蓄力(0~2s线性 1,440~4,800伤 / 穿2~10体 · 超4s过热瘫痪10s) | 耗【105mm穿甲弹束】+6~14能量",
                Recipe = new[] { AlloyPlate(16, 8), PowerModule(6), CopperWire(18), ArcModule(new[] { "xiyue.industry.part.tungsten_ap_core", "xiyue.industry.part.hv_cable" }, 6, 3, "电击组件") },
            });
            AddP(new TitanPartDef
            {
                Id = "arm_flamer", Slot = TitanSlotType.RightArm,
                NameCn = "“炼狱”双联铝热重型喷火炮", GridSize = new Vector2Int(3, 2), IconFile = "part_arm_flamer.png",
                WeightKg = 30f, Price = 4400f,
                StatsCn = "左键无视盾牌与重甲！扇形 9.5m 持续熔甲火海 | 耗【高压铝热凝固燃油罐】",
                Recipe = new[] { AlloyPlate(12, 6), AlloyPart(10), FlameModule(4), PressureTank(2) },
            });
            AddP(new TitanPartDef
            {
                Id = "arm_blade", Slot = TitanSlotType.RightArm,
                NameCn = "“赤电”高频热能链锯战刃", GridSize = new Vector2Int(3, 2), IconFile = "part_arm_blade.png",
                WeightKg = 26f, Price = 4500f,
                StatsCn = "0 弹药 · 左键高频热锯 (320基伤/吃近战同步/1.8×暴击/24%扫头/6级满破甲) ＋ 高温增伤＆极速伐木",
                Recipe = new[] { AlloyPlate(12, 6), MotorCore(3), HarmonicGear(3, 64, "合金零件"), PrecisionChip(8) },
            });

            // 3. Left Shoulder Tactical Pods (2x2)
            AddP(new TitanPartDef
            {
                Id = "left_grenade", Slot = TitanSlotType.LeftShoulder,
                NameCn = "六联装高爆榴弹巢＋盾爪", GridSize = new Vector2Int(2, 2), IconFile = "part_left_grenade.png",
                WeightKg = 22f, Price = 2200f, IsDefaultStarter = true,
                StatsCn = "右键 1,280×6 高爆齐射清场 | 每次发射耗 6 发【60mm 战术弹药匣】",
                Recipe = new[] { MetalPlate(10), MechPart(10), Req(null, 2, 35, new[] { "弹簧" }, new[] { "Spring" }, 6, "弹簧"), CopperWire(6) },
            });
            AddP(new TitanPartDef
            {
                Id = "left_acid_mortar", Slot = TitanSlotType.LeftShoulder,
                NameCn = "“厄兽”四联强酸蚀甲迫击炮", GridSize = new Vector2Int(2, 2), IconFile = "part_left_acid_mortar.png",
                WeightKg = 24f, Price = 4600f,
                StatsCn = "右键抛射 4 发强酸溶甲池 (6.5秒融甲增伤 +45%) | 每次耗 4 发【60mm 弹药匣】",
                Recipe = new[] { AlloyPlate(10, 5), AlloyPart(8), BioNemesisMat("xiyue.industry.bio.nemesis_acid_gland", 2, 1052, new[] { "植物化组织", "突变组织" }, 4, "植物化组织"), PrecisionChip(6) },
            });
            AddP(new TitanPartDef
            {
                Id = "left_emp_shield", Slot = TitanSlotType.LeftShoulder,
                NameCn = "“伏特”能量大盾与磁暴塔", GridSize = new Vector2Int(2, 2), IconFile = "part_left_emp_shield.png",
                WeightKg = 25f, Price = 5000f,
                StatsCn = "右键展开 5 秒 80% 偏转力场盾 + 7.5m 950伤 EMP 眩晕 | 0 弹药耗 32 能量",
                Recipe = new[] { AlloyPlate(10, 5), PowerModule(5), ArcModule(new[] { "xiyue.industry.bio.nemesis_volt_marrow", "xiyue.industry.bio.living_chitin" }, 2, 3, "电击组件"), CopperWire(14) },
            });
            AddP(new TitanPartDef
            {
                Id = "left_swarm", Slot = TitanSlotType.LeftShoulder,
                NameCn = "12 联装“蜂群”微型制导飞弹舱", GridSize = new Vector2Int(2, 2), IconFile = "part_left_swarm.png",
                WeightKg = 26f, Price = 5600f,
                StatsCn = "右键自动索敌齐射 12 枚追踪微飞弹 (每枚 980 伤) | 每次耗 6 发【60mm 弹药匣】",
                Recipe = new[] { AlloyPlate(12, 6), PrecisionChip(12), HarmonicGear(2, 61, "机械元件"), CopperWire(12) },
            });

            // 4. Leg Chassis (2x3)
            AddP(new TitanPartDef
            {
                Id = "legs_hydraulic", Slot = TitanSlotType.Legs,
                NameCn = "制式液压重装攻城战腿", GridSize = new Vector2Int(2, 3), IconFile = "part_legs_hydraulic.png",
                WeightKg = 38f, Price = 2400f, IsDefaultStarter = true,
                StatsCn = "三档 2.8/4.2/5.4 m/s | 震地重踏 | 标准货舱承重 (+0×+0)",
                Recipe = new[] { MetalPlate(16), MechPart(14), HarmonicGear(2), IronBlock(12) },
            });
            AddP(new TitanPartDef
            {
                Id = "legs_tracked", Slot = TitanSlotType.Legs,
                NameCn = "“巨犀”重装履带推进战腿", GridSize = new Vector2Int(2, 3), IconFile = "part_legs_tracked.png",
                WeightKg = 44f, Price = 4900f,
                StatsCn = "三档 3.4/5.0/6.8 m/s 平稳履带平移 + 2×碾压 | 野蛮冲锋 | 侧裙扩容 (+0×+6行)",
                Recipe = new[] { AlloyPlate(18, 9), MotorCore(3), HarmonicGear(3), AlloyPart(10) },
            });
            AddP(new TitanPartDef
            {
                Id = "legs_thruster", Slot = TitanSlotType.Legs,
                NameCn = "“白隼”矢量喷射突袭战腿", GridSize = new Vector2Int(2, 3), IconFile = "part_legs_thruster.png",
                WeightKg = 30f, Price = 5100f,
                StatsCn = "转向 +50% | 耗18能喷射飞跃 5.4m | 轻量化减重 (货舱+0×-2行)",
                Recipe = new[] { AlloyPlate(14, 7), HarmonicGear(4, 67, "高压气罐"), PowerModule(4), PrecisionChip(8) },
            });

            // 5. Back Power Cores (2x2)
            AddP(new TitanPartDef
            {
                Id = "core_diesel", Slot = TitanSlotType.Core,
                NameCn = "双涡轮柴电混合核心", GridSize = new Vector2Int(2, 2), IconFile = "part_core_diesel.png",
                WeightKg = 28f, Price = 2000f, IsDefaultStarter = true,
                StatsCn = "100 储能 (+16/s) | 弹药仓 8 格 | 标准货舱容积 (+0×+0)",
                Recipe = new[] { MetalPlate(10), MotorCore(2), PowerModule(2), CopperWire(10) },
            });
            AddP(new TitanPartDef
            {
                Id = "core_fusion", Slot = TitanSlotType.Core,
                NameCn = "“冷核”磁约束聚变电弧核心", GridSize = new Vector2Int(2, 2), IconFile = "part_core_fusion.png",
                WeightKg = 24f, Price = 6000f,
                StatsCn = "150 储能 (+30/s) | 射速+20% / 链锯散热+40% / 免疫EMP | 货舱+0×+2行",
                Recipe = new[] { AlloyPlate(12, 6), PowerModule(8), ArcModule(new[] { "xiyue.industry.nuclear.rtg_cell", "xiyue.industry.part.hv_cable" }, 2, 4, "电击组件"), CopperWire(16) },
            });
            AddP(new TitanPartDef
            {
                Id = "core_autoloader", Slot = TitanSlotType.Core,
                NameCn = "重型自动装填与纳米自修背囊", GridSize = new Vector2Int(2, 2), IconFile = "part_core_autoloader.png",
                WeightKg = 34f, Price = 5800f,
                StatsCn = "弹药仓 ×2 (16格) + 25%省弹 + 自修 | 外挂后勤囊 (货舱+0×+12行)",
                Recipe = new[] { AlloyPart(14), HarmonicGear(3, 61, "机械元件"), BioNemesisMat("xiyue.industry.bio.living_chitin", 4, 1051, new[] { "突变的心脏", "突变组织" }, 4, "突变心脏"), PrecisionChip(8) },
            });

            // 6. Dedicated Ammo / Fuel Supply Crates (2x2)
            AddA(new TitanAmmoDef
            {
                Id = "ammo_30mm_box", NameCn = "30mm 穿甲机炮弹链箱", IconFile = "ammo_30mm_box.png",
                Capacity = 240, WeightKg = 18f, Price = 360f,
                DescCn = "供【30mm 六管火神机炮】实弹消耗。每箱装有 240 发大威力穿甲弹链。",
                Recipe = new[] { IronBlock(8), CopperWire(4), Gunpowder(6) },
            });
            AddA(new TitanAmmoDef
            {
                Id = "ammo_105mm_apfsds", NameCn = "105mm 钨芯电磁穿甲弹束", IconFile = "ammo_105mm_apfsds.png",
                Capacity = 12, WeightKg = 22f, Price = 620f,
                DescCn = "供【105mm 猎坦电磁重炮】使用。每束 12 发重型高导尾翼稳定穿甲弹。",
                Recipe = new[] { AlloyPart(4), CopperWire(6), PowerModule(1) },
            });
            AddA(new TitanAmmoDef
            {
                Id = "ammo_60mm_ordnance", NameCn = "60mm 战术榴弹/强酸弹药匣", IconFile = "ammo_60mm_ordnance.png",
                Capacity = 18, WeightKg = 19f, Price = 480f,
                DescCn = "供【6联高爆榴弹巢 / 强酸迫击炮 / 12联蜂群飞弹】通用重弹匣（18 发）。",
                Recipe = new[] { MetalPlate(6), Gunpowder(6), PrecisionChip(2) },
            });
            AddA(new TitanAmmoDef
            {
                Id = "ammo_thermite_tank", NameCn = "高压铝热凝固燃油罐", IconFile = "ammo_thermite_tank.png",
                Capacity = 250, WeightKg = 16f, Price = 420f,
                DescCn = "供【炼狱双联铝热喷火炮】使用。每罐含 250 单位加压凝固铝热燃料。",
                Recipe = new[] { MetalPlate(4), FlameModule(3), PressureTank(1) },
            });
        }

        internal static void LoadSpritesFromDisk()
        {
            string baseDir = !string.IsNullOrEmpty(ZedTitanMechPlugin.ModDirectory)
                ? ZedTitanMechPlugin.ModDirectory
                : Path.Combine(Paths.GameRootPath, "Mods", "ZedTitanMech");
            string modSpriteDir = Path.Combine(baseDir, "assets", "modular");
            if (!Directory.Exists(modSpriteDir))
            {
                string fallback = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "ZedModKit", "assets_staging", "mech_modular_v3"));
                if (Directory.Exists(fallback)) modSpriteDir = fallback;
            }

            FactoryIconSprite = LoadSpritePng(Path.Combine(modSpriteDir, "building_mech_factory.png"), 42f) ?? FactoryIconSprite;
            FactoryWorldPreviewSprite = LoadSpritePng(Path.Combine(modSpriteDir, "gantry_world_preview.png"), 40f) ?? FactoryWorldPreviewSprite;
            for (int i = 0; i < AllParts.Count; i++)
            {
                var p = AllParts[i];
                if (p.IconSprite == null)
                    p.IconSprite = LoadSpritePng(Path.Combine(modSpriteDir, p.IconFile), 64f);
            }
            for (int i = 0; i < AllAmmos.Count; i++)
            {
                var a = AllAmmos[i];
                if (a.IconSprite == null)
                    a.IconSprite = LoadSpritePng(Path.Combine(modSpriteDir, a.IconFile), 64f);
            }
        }

        private static Sprite LoadSpritePng(string fullPath, float ppu)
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
                var sp = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);
                sp.hideFlags = HideFlags.HideAndDontSave;
                _pinnedAssets.Add(tex);
                _pinnedAssets.Add(sp);
                return sp;
            }
            catch { return null; }
        }

        internal static void EnsureItemsInjected()
        {
            EnsureCatalogInitialized();
            LoadSpritesFromDisk();

            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

            bool allPresent = ItemsInjected;
            if (allPresent)
            {
                for (int i = 0; i < AllParts.Count; i++)
                {
                    if (!im.itemAttrDic.ContainsKey(AllParts[i].RuntimeItemId)) { allPresent = false; break; }
                }
                if (allPresent)
                {
                    for (int i = 0; i < AllAmmos.Count; i++)
                    {
                        if (!im.itemAttrDic.ContainsKey(AllAmmos[i].RuntimeItemId)) { allPresent = false; break; }
                    }
                }
                if (allPresent) return;
            }

            ItemAttr baseClone = im.GetItemAttrById(66) ?? im.GetItemAttrById(59) ?? im.GetItemAttrById(61);
            if (baseClone == null)
            {
                foreach (var kv in im.itemAttrDic)
                {
                    if (kv.Value != null && kv.Value.itemType == ItemType.Material)
                    {
                        baseClone = kv.Value;
                        break;
                    }
                }
            }
            if (baseClone == null) return;

            PartsByItemId.Clear();
            AmmosByItemId.Clear();

            if (im.itemTypeAttrDic != null && !im.itemTypeAttrDic.ContainsKey(ItemType.Material))
                im.itemTypeAttrDic[ItemType.Material] = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
            var matList = im.itemTypeAttrDic != null ? im.itemTypeAttrDic[ItemType.Material] : null;

            for (int i = 0; i < AllParts.Count; i++)
            {
                var p = AllParts[i];
                var attr = RegisterSingleItem(
                    im, matList, baseClone,
                    p.ModGuid, p.RuntimeItemId,
                    BuildPartItemName(p),
                    BuildPartItemDesc(p),
                    p.GridSize, 1, p.WeightKg, p.Price, p.IconSprite);
                p.RegisteredAttr = attr;
                PartsByItemId[p.RuntimeItemId] = p;
            }

            for (int i = 0; i < AllAmmos.Count; i++)
            {
                var a = AllAmmos[i];
                var attr = RegisterSingleItem(
                    im, matList, baseClone,
                    a.ModGuid, a.RuntimeItemId,
                    BuildAmmoItemName(a),
                    BuildAmmoItemDesc(a),
                    new Vector2Int(2, 2), 1, a.WeightKg, a.Price, a.IconSprite);
                a.RegisteredAttr = attr;
                AmmosByItemId[a.RuntimeItemId] = a;
            }

            try { ItemManager.ClearItemDataSpriteCache(); } catch { }
            ItemsInjected = true;
            RefreshAllLocalizedMetadata();
            ZedTitanMechPlugin.LogSource?.LogInfo($"[ZedTitanMech] 已注入全部 {AllParts.Count} 款机甲模块与 {AllAmmos.Count} 类专用弹药补给箱！");
        }

        internal static string GetPartDisplayName(TitanPartDef p)
            => p == null ? "" : TitanL10n.GetPartName(p.Id, p.NameCn);

        internal static string GetPartDisplayStats(TitanPartDef p)
            => p == null ? "" : TitanL10n.GetPartStats(p.Id, p.StatsCn);

        internal static string GetAmmoDisplayName(TitanAmmoDef a)
            => a == null ? "" : TitanL10n.GetAmmoName(a.Id, a.NameCn);

        internal static string GetAmmoDisplayDesc(TitanAmmoDef a)
            => a == null ? "" : TitanL10n.GetAmmoDesc(a.Id, a.DescCn);

        private static string BuildPartItemName(TitanPartDef p)
            => TitanL10n.L("【机甲模块】", "【機甲模組】", "[Titan Module] ") + GetPartDisplayName(p);

        private static string BuildPartItemDesc(TitanPartDef p)
            => TitanL10n.L(
                $"泰坦机甲 {GetSlotNameCn(p.Slot)} 模块（{p.GridSize.x}×{p.GridSize.y} 格）。\n{GetPartDisplayStats(p)}\n可在基地【重装泰坦总装龙门架】装配到对应槽位，或从机甲拆下后放入背包随身带走。",
                $"泰坦機甲 {GetSlotNameCn(p.Slot)} 模組（{p.GridSize.x}×{p.GridSize.y} 格）。\n{GetPartDisplayStats(p)}\n可在基地【重裝泰坦總裝龍門架】裝配到對應槽位，或從機甲拆下後放入背包隨身帶走。",
                $"Titan Mech {GetSlotNameCn(p.Slot)} module ({p.GridSize.x}×{p.GridSize.y}).\n{GetPartDisplayStats(p)}\nInstall at the Heavy Titan Gantry, or carry in inventory after disassembling.");

        private static string BuildAmmoItemName(TitanAmmoDef a)
            => TitanL10n.L("【机甲弹药】", "【機甲彈藥】", "[Titan Ammo] ") + GetAmmoDisplayName(a);

        private static string BuildAmmoItemDesc(TitanAmmoDef a)
            => TitanL10n.L(
                $"{GetAmmoDisplayDesc(a)}\n装入机甲【专用弹药与能源储备区】（{a.Capacity} 发/单位满箱）供对应重武器实弹消耗。",
                $"{GetAmmoDisplayDesc(a)}\n裝入機甲【專用彈藥與能源儲備區】（{a.Capacity} 發/單位滿箱）供對應重武器實彈消耗。",
                $"{GetAmmoDisplayDesc(a)}\nLoad into Titan Mech [Heavy Ammo & Energy Bay] ({a.Capacity} rounds/units per crate).");

        internal static void RefreshAllLocalizedMetadata()
        {
            if (!ItemsInjected) return;
            for (int i = 0; i < AllParts.Count; i++)
            {
                var p = AllParts[i];
                var attr = p.RegisteredAttr;
                if (attr == null) continue;
                string nm = BuildPartItemName(p);
                string desc = BuildPartItemDesc(p);
                attr.itemName = nm;
                attr.itemName_Runtime = nm;
                attr.modLocaleName = nm;
                attr.itemDescription = desc;
                attr.itemDescription_WithLanguage = desc;
                attr.modLocaleDescription = desc;
                attr.runtimeItemDescription = null;
                attr.cachedDescLang = null;
                try { attr.InvalidateDescriptionCache(); } catch { }
            }
            for (int i = 0; i < AllAmmos.Count; i++)
            {
                var a = AllAmmos[i];
                var attr = a.RegisteredAttr;
                if (attr == null) continue;
                string nm = BuildAmmoItemName(a);
                string desc = BuildAmmoItemDesc(a);
                attr.itemName = nm;
                attr.itemName_Runtime = nm;
                attr.modLocaleName = nm;
                attr.itemDescription = desc;
                attr.itemDescription_WithLanguage = desc;
                attr.modLocaleDescription = desc;
                attr.runtimeItemDescription = null;
                attr.cachedDescLang = null;
                try { attr.InvalidateDescriptionCache(); } catch { }
            }
        }

        private static ItemAttr RegisterSingleItem(
            ItemManager im,
            Il2CppSystem.Collections.Generic.List<ItemAttr> matList,
            ItemAttr cloneBase,
            string modGuid,
            int itemId,
            string itemNameCn,
            string descCn,
            Vector2Int gridSize,
            int stackMax,
            float weightKg,
            float price,
            Sprite sprite)
        {
            ItemAttr attr = UnityEngine.Object.Instantiate<ItemAttr>(cloneBase);
            attr.hideFlags = HideFlags.HideAndDontSave;
            attr.modGuid = ZedTitanMechPlugin.MOD_GUID;
            attr.itemId = itemId;
            attr.isMissingMod = false;
            attr.hiddenItem = false;
            attr.generateItemInRoom = false;
            attr.generateItemInField = false;
            attr.generateItemInCoastFloat = 0f;
            attr.unlockByDefault = true;
            attr.itemType = ItemType.Material;
            attr.itemSize = gridSize;
            attr.stackNumber = Math.Max(1, stackMax);
            attr.maxGenerationNumber = 1;
            attr.weight = Mathf.Clamp(weightKg, 0.5f, 49.5f); // Strictly <= 50.0f Pitfall 2.3!
            attr.itemPrice = price;
            attr.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
            attr.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
            attr.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
            attr.meltItems = null;
            attr.recipeDataAry = null;
            attr.itemName = itemNameCn;
            attr.itemName_Runtime = itemNameCn;
            attr.modLocaleName = itemNameCn;
            attr.itemDescription = descCn;
            attr.itemDescription_WithLanguage = descCn;
            attr.modLocaleDescription = descCn;
            attr.runtimeItemDescription = null;
            attr.cachedDescLang = null;
            try { attr.InitItemAttr(); } catch { }

            im.itemAttrDic[itemId] = attr;
            if (matList != null)
            {
                bool found = false;
                for (int i = 0; i < matList.Count; i++)
                {
                    if (matList[i] != null && matList[i].itemId == itemId)
                    {
                        matList[i] = attr;
                        found = true;
                        break;
                    }
                }
                if (!found) matList.Add(attr);
            }

            if (sprite != null)
            {
                try
                {
                    ModSpriteRegistry.Register(itemId, "Main", sprite);
                    ModSpriteRegistry.RegisterPPU(itemId, 64);
                }
                catch { }
            }
            return attr;
        }

        internal static bool TryGetCustomItemSprite(int itemId, out Sprite sp)
        {
            if (itemId >= 0)
            {
                if (PartsByItemId.TryGetValue(itemId, out var p) && p?.IconSprite != null)
                {
                    sp = p.IconSprite;
                    return true;
                }
                if (AmmosByItemId.TryGetValue(itemId, out var a) && a?.IconSprite != null)
                {
                    sp = a.IconSprite;
                    return true;
                }
            }
            sp = null;
            return false;
        }

        internal static string GetSlotNameCn(TitanSlotType slot) => TitanL10n.GetSlotLabel(slot);

        internal static string GetPrimaryAmmoIdForArm(string armId)
        {
            if (string.Equals(armId, "arm_vulcan", StringComparison.Ordinal)) return "ammo_30mm_box";
            if (string.Equals(armId, "arm_railgun", StringComparison.Ordinal)) return "ammo_105mm_apfsds";
            if (string.Equals(armId, "arm_flamer", StringComparison.Ordinal)) return "ammo_thermite_tank";
            return "";
        }

        internal static string GetSecondaryAmmoIdForShoulder(string leftId)
        {
            if (string.Equals(leftId, "left_grenade", StringComparison.Ordinal) ||
                string.Equals(leftId, "left_acid_mortar", StringComparison.Ordinal) ||
                string.Equals(leftId, "left_swarm", StringComparison.Ordinal))
            {
                return "ammo_60mm_ordnance";
            }
            return "";
        }

        internal static int GetCrateAmmoRemaining(ItemData data)
        {
            if (data == null || !AmmosByItemId.TryGetValue(data.itemId, out var def) || def == null) return 0;
            try
            {
                string raw = data.GetProperty(PROP_CRATE_AMMO_LEFT);
                if (!string.IsNullOrEmpty(raw) && int.TryParse(raw, out int parsed))
                    return Mathf.Clamp(parsed, 0, def.Capacity);
            }
            catch { }
            return def.Capacity;
        }

        internal static void SetCrateAmmoRemaining(ItemData data, int left)
        {
            if (data == null || !AmmosByItemId.TryGetValue(data.itemId, out var def) || def == null) return;
            int clamped = Mathf.Clamp(left, 0, def.Capacity);
            try { data.SetProperty(PROP_CRATE_AMMO_LEFT, clamped.ToString()); } catch { }
            data.durability = Mathf.Clamp(100f * clamped / Math.Max(1, def.Capacity), 0f, 100f);
        }

        internal static float GetTorsoHpRatio(ItemData data)
        {
            if (data == null) return 1f;
            try
            {
                string raw = data.GetProperty(PROP_TORSO_HP_RATIO);
                if (!string.IsNullOrEmpty(raw) && float.TryParse(raw, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float r))
                    return Mathf.Clamp01(r);
            }
            catch { }
            return 1f;
        }

        internal static void SetTorsoHpRatio(ItemData data, float ratio)
        {
            if (data == null) return;
            float r = Mathf.Clamp01(ratio);
            try { data.SetProperty(PROP_TORSO_HP_RATIO, r.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)); } catch { }
            data.durability = Mathf.Clamp(r * 100f, 1f, 100f);
        }

        internal static ItemData CreatePartItemData(string partId, float torsoHpRatio = 1f)
        {
            EnsureItemsInjected();
            if (!PartsById.TryGetValue(partId, out var def)) return null;
            var it = CreateFreshItemData(def.RuntimeItemId);
            if (it != null && def.Slot == TitanSlotType.Torso)
                SetTorsoHpRatio(it, torsoHpRatio);
            return it;
        }

        internal static ItemData CreateAmmoCrateItemData(string ammoId, int remaining = -1)
        {
            EnsureItemsInjected();
            if (!AmmosById.TryGetValue(ammoId, out var def)) return null;
            var it = CreateFreshItemData(def.RuntimeItemId);
            if (it != null)
                SetCrateAmmoRemaining(it, remaining < 0 ? def.Capacity : remaining);
            return it;
        }

        private static ItemData CreateFreshItemData(int itemId)
        {
            var im = ItemManager.instance;
            if (im == null || itemId < 0) return null;
            var attr = im.GetItemAttrById(itemId);
            if (attr == null) return null;
            ItemData item = null;
            try { item = im.GetRandomDataByAttr(attr, false, false); } catch { item = null; }
            if (item == null)
            {
                item = new ItemData();
                item.itemId = itemId;
            }
            item.itemNumberFloat = 1f;
            item.durability = 100f;
            return item;
        }

        internal static float GetTorsoMaxHp(string torsoId)
        {
            if (string.Equals(torsoId, "torso_fortress", StringComparison.Ordinal)) return 42000f;
            if (string.Equals(torsoId, "torso_recon", StringComparison.Ordinal)) return 18500f;
            return 25000f;
        }

        internal static List<TitanResolvedIngredient> ResolveIngredients(TitanMatReqSpec[] specs)
        {
            var res = new List<TitanResolvedIngredient>(6);
            if (specs == null) return res;
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return res;

            var usedIds = new HashSet<int>();
            List<int> sortedIds = null;

            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                if (sp == null) continue;

                int resolvedId = -1;
                string resolvedName = sp.LabelCn;
                int reqCnt = Math.Max(1, sp.VanillaCount);
                bool isMod = false;

                // 1) Soft-detect ZedIndustry / ZedNemesis items first (zero hard dependency!)
                if (sp.ModGuids != null)
                {
                    for (int g = 0; g < sp.ModGuids.Length; g++)
                    {
                        string guid = sp.ModGuids[g];
                        if (string.IsNullOrEmpty(guid)) continue;
                        int cid = BaseModData.ComputeRuntimeId(guid);
                        if (cid >= 0 && !usedIds.Contains(cid))
                        {
                            var cand = im.FindItemAttrById(cid);
                            if (cand != null)
                            {
                                resolvedId = cid;
                                resolvedName = GetSafeItemName(cand, guid);
                                reqCnt = Math.Max(1, sp.ModCount > 0 ? sp.ModCount : sp.VanillaCount);
                                isMod = true;
                                break;
                            }
                        }
                    }
                }

                // 2) Fallback: preferred vanilla ID
                if (resolvedId < 0 && sp.VanillaPreferredId >= 0 && !usedIds.Contains(sp.VanillaPreferredId))
                {
                    var va = im.FindItemAttrById(sp.VanillaPreferredId);
                    if (va != null)
                    {
                        resolvedId = sp.VanillaPreferredId;
                        resolvedName = GetSafeItemName(va, sp.LabelCn);
                    }
                }

                // 3) Keyword search fallback across live ItemManager
                if (resolvedId < 0)
                {
                    if (sortedIds == null)
                    {
                        sortedIds = new List<int>(im.itemAttrDic.Count);
                        foreach (var kv in im.itemAttrDic) sortedIds.Add(kv.Key);
                        sortedIds.Sort();
                    }
                    resolvedId = FindByKeywords(im, sortedIds, usedIds, sp.VanillaCnKeywords, sp.VanillaEnKeywords);
                    if (resolvedId >= 0)
                    {
                        var fa = im.FindItemAttrById(resolvedId);
                        resolvedName = GetSafeItemName(fa, sp.LabelCn);
                    }
                }

                // 4) Last resort safe material (Iron 8 or Wood 0 or first valid)
                if (resolvedId < 0)
                {
                    foreach (int fb in new[] { 59, 61, 8, 13, 0 })
                    {
                        if (!usedIds.Contains(fb) && im.FindItemAttrById(fb) != null)
                        {
                            resolvedId = fb;
                            resolvedName = GetSafeItemName(im.FindItemAttrById(fb), "材料");
                            break;
                        }
                    }
                }

                if (resolvedId >= 0)
                {
                    usedIds.Add(resolvedId);
                    res.Add(new TitanResolvedIngredient
                    {
                        ItemId = resolvedId,
                        Name = resolvedName,
                        RequiredCount = reqCnt,
                        IsModMaterial = isMod,
                    });
                }
            }
            return res;
        }

        private static string GetSafeItemName(ItemAttr attr, string fallback)
        {
            if (attr == null) return fallback;
            string n = attr.ItemName;
            if (string.IsNullOrEmpty(n)) n = attr.itemName_Runtime;
            if (string.IsNullOrEmpty(n)) n = attr.itemName;
            return !string.IsNullOrEmpty(n) ? n : fallback;
        }

        private static bool IsForbiddenFallbackMaterialId(int id)
        {
            if (id >= 2000 && id <= 2014) return true; // Quest / story exclusive items
            return id == 41 || id == 42 || id == 60 || id == 86 || id == 1070 || id == 1078 || id == 1082 || id == 1093;
        }

        private static int FindByKeywords(ItemManager im, List<int> sortedIds, HashSet<int> usedIds, string[] cnKeys, string[] enKeys)
        {
            for (int k = 0; k < (cnKeys != null ? cnKeys.Length : 0); k++)
            {
                string kw = cnKeys[k];
                if (string.IsNullOrEmpty(kw)) continue;
                for (int i = 0; i < sortedIds.Count; i++)
                {
                    int id = sortedIds[i];
                    if (id < 0 || usedIds.Contains(id) || IsForbiddenFallbackMaterialId(id)) continue;
                    var a = im.FindItemAttrById(id);
                    if (a == null || a.itemType != ItemType.Material) continue;
                    string nm = GetSafeItemName(a, "");
                    if (!string.IsNullOrEmpty(nm) && nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        return id;
                }
            }
            for (int k = 0; k < (enKeys != null ? enKeys.Length : 0); k++)
            {
                string kw = enKeys[k];
                if (string.IsNullOrEmpty(kw)) continue;
                for (int i = 0; i < sortedIds.Count; i++)
                {
                    int id = sortedIds[i];
                    if (id < 0 || usedIds.Contains(id) || IsForbiddenFallbackMaterialId(id)) continue;
                    var a = im.FindItemAttrById(id);
                    if (a == null || a.itemType != ItemType.Material) continue;
                    string nm = a.ItemName_EN ?? a.itemName ?? "";
                    if (!string.IsNullOrEmpty(nm) && nm.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0)
                        return id;
                }
            }
            return -1;
        }

        // ---------------------------------------------------------------------
        // Loadout Persistence inside VehicleData.inventoryData.inventoryId
        // ---------------------------------------------------------------------

        internal static string SerializeInventoryId(TitanLoadoutState state)
        {
            if (state == null) state = new TitanLoadoutState();
            var sb = new StringBuilder(160);
            sb.Append(TitanMechAttachment.MechPersistPrefix);
            sb.Append("v3|V=").Append(string.Equals(state.LiveryId, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? "obsidian_guard" : "wasteland_olive");
            sb.Append("|T=").Append(state.TorsoId ?? "");
            sb.Append("|R=").Append(state.RightArmId ?? "");
            sb.Append("|L=").Append(state.LeftShoulderId ?? "");
            sb.Append("|G=").Append(state.LegsId ?? "");
            sb.Append("|C=").Append(state.CoreId ?? "");
            if (state.ReactorFuel >= 0f)
                sb.Append("|F=").Append(Mathf.RoundToInt(state.ReactorFuel));
            if (!string.IsNullOrEmpty(state.PaintUid))
                sb.Append("|P=").Append(state.PaintUid);
            if (!string.IsNullOrEmpty(state.CustomThemeId) && !string.Equals(state.CustomThemeId, "default", StringComparison.Ordinal))
                sb.Append("|PT=").Append(state.CustomThemeId);
            if (!state.PaintRealisticShade)
                sb.Append("|PS=0");
            sb.Append("|A=");
            int cap = state.MaxAmmoCrateSlots;
            bool first = true;
            for (int i = 0; i < state.AmmoRack.Count && i < cap; i++)
            {
                var e = state.AmmoRack[i];
                if (e == null || string.IsNullOrEmpty(e.AmmoId) || e.Remaining <= 0) continue;
                if (!first) sb.Append(';');
                first = false;
                sb.Append(e.AmmoId).Append(':').Append(e.Remaining);
            }
            return sb.ToString();
        }

        internal static TitanLoadoutState ParseFromSerializedId(string raw)
        {
            return ParseFromStrings(raw, "");
        }

        internal static TitanLoadoutState ParseFromVehicleData(VehicleData vd)
        {
            string raw = vd?.inventoryData != null ? vd.inventoryData.inventoryId : "";
            string title = vd?.inventoryData != null ? vd.inventoryData.inventoryTitleName : "";
            return ParseFromStrings(raw, title);
        }

        internal static TitanLoadoutState ParseFromStrings(string raw, string title)
        {
            EnsureCatalogInitialized();
            var st = new TitanLoadoutState();

            if (string.IsNullOrEmpty(raw) || !raw.Contains("|"))
            {
                // Legacy Stage 2A save migration: starter 5 parts + 2 starter ammo crates so existing prototype mechs stay usable!
                st.LiveryId = (!string.IsNullOrEmpty(raw) && raw.IndexOf("obsidian_guard", StringComparison.OrdinalIgnoreCase) >= 0) ||
                              (!string.IsNullOrEmpty(title) && title.IndexOf("黑曜", StringComparison.Ordinal) >= 0)
                    ? "obsidian_guard"
                    : "wasteland_olive";
                st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = "ammo_30mm_box", Remaining = 240 });
                st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = "ammo_60mm_ordnance", Remaining = 18 });
                return st;
            }

            string[] tokens = raw.Split('|');
            for (int i = 0; i < tokens.Length; i++)
            {
                string tok = tokens[i];
                if (string.IsNullOrEmpty(tok)) continue;
                int eq = tok.IndexOf('=');
                if (eq <= 0) continue;
                string key = tok.Substring(0, eq);
                string val = tok.Substring(eq + 1);
                if (key == "V") st.LiveryId = string.Equals(val, "obsidian_guard", StringComparison.OrdinalIgnoreCase) ? "obsidian_guard" : "wasteland_olive";
                else if (key == "T") st.TorsoId = (string.IsNullOrEmpty(val) || PartsById.ContainsKey(val)) ? val : "torso_standard";
                else if (key == "R") st.RightArmId = (string.IsNullOrEmpty(val) || PartsById.ContainsKey(val)) ? val : "arm_vulcan";
                else if (key == "L") st.LeftShoulderId = (string.IsNullOrEmpty(val) || PartsById.ContainsKey(val)) ? val : "left_grenade";
                else if (key == "G") st.LegsId = (string.IsNullOrEmpty(val) || PartsById.ContainsKey(val)) ? val : "legs_hydraulic";
                else if (key == "C") st.CoreId = (string.IsNullOrEmpty(val) || PartsById.ContainsKey(val)) ? val : "core_diesel";
                else if (key == "F")
                {
                    if (float.TryParse(val, out float fVal))
                        st.ReactorFuel = Mathf.Max(0f, fVal);
                }
                else if (key == "P")
                {
                    st.PaintUid = TitanPaintPersistence.SanitizeSegment(val, "");
                }
                else if (key == "PT")
                {
                    st.CustomThemeId = TitanPaintThemes.NormalizeId(val);
                }
                else if (key == "PS")
                {
                    st.PaintRealisticShade = !string.Equals(val, "0", StringComparison.Ordinal);
                }
                else if (key == "A")
                {
                    st.AmmoRack.Clear();
                    if (!string.IsNullOrEmpty(val))
                    {
                        string[] entries = val.Split(';');
                        for (int j = 0; j < entries.Length; j++)
                        {
                            string eStr = entries[j];
                            int col = eStr.IndexOf(':');
                            if (col <= 0) continue;
                            string aid = eStr.Substring(0, col);
                            if (!AmmosById.TryGetValue(aid, out var adef)) continue;
                            if (int.TryParse(eStr.Substring(col + 1), out int rem) && rem > 0)
                            {
                                st.AmmoRack.Add(new TitanAmmoRackEntry { AmmoId = aid, Remaining = Mathf.Clamp(rem, 1, adef.Capacity) });
                            }
                        }
                    }
                }
            }
            return st;
        }

        internal static string BuildMechDisplayTitle(TitanLoadoutState st)
        {
            if (st == null) return TitanL10n.L("重装泰坦机甲", "重裝泰坦機甲", "Heavy Titan Mech");
            string tShort = st.TorsoId == "torso_fortress"
                ? TitanL10n.L("破城犀", "破城犀", "Rhino")
                : (st.TorsoId == "torso_recon"
                    ? TitanL10n.L("猎坦", "獵坦", "Hunter")
                    : TitanL10n.L("制式", "制式", "Std"));
            string livCn;
            if (!string.IsNullOrEmpty(st.CustomThemeId) && !string.Equals(st.CustomThemeId, "default", StringComparison.Ordinal))
                livCn = TitanPaintThemes.GetDisplayName(st.CustomThemeId);
            else
                livCn = st.LiveryId == "obsidian_guard"
                    ? TitanL10n.L("黑曜", "黑曜", "Obsidian")
                    : TitanL10n.L("绿甲", "綠甲", "Olive");
            if (!string.IsNullOrEmpty(st.PaintUid))
                livCn += TitanL10n.L("·痛装", "·痛裝", "·Itasha");
            return TitanL10n.L($"重装泰坦·{tShort} [{livCn}]", $"重裝泰坦·{tShort} [{livCn}]", $"Titan·{tShort} [{livCn}]");
        }

        internal static string BuildMechCargoTitle(TitanLoadoutState st)
        {
            if (st == null) return TitanL10n.L("泰坦·战术货舱", "泰坦·戰術貨艙", "Titan Cargo Bay");
            string tShort = st.TorsoId == "torso_fortress"
                ? TitanL10n.L("破城犀", "破城犀", "Rhino")
                : (st.TorsoId == "torso_recon"
                    ? TitanL10n.L("猎坦", "獵坦", "Hunter")
                    : TitanL10n.L("制式", "制式", "Std"));
            string livShort;
            if (!string.IsNullOrEmpty(st.CustomThemeId) && !string.Equals(st.CustomThemeId, "default", StringComparison.Ordinal))
                livShort = TitanPaintThemes.GetDisplayName(st.CustomThemeId);
            else
                livShort = st.LiveryId == "obsidian_guard"
                    ? TitanL10n.L("黑", "黑", "Obs")
                    : TitanL10n.L("绿", "綠", "Olv");
            return TitanL10n.L($"泰坦·{tShort} [{livShort}] 货舱", $"泰坦·{tShort} [{livShort}] 貨艙", $"Titan·{tShort} [{livShort}] Cargo");
        }

        internal static Vector2Int ComputeCargoGridSize(TitanLoadoutState st, out string breakdownCn)
        {
            if (st == null)
            {
                breakdownCn = TitanL10n.L("基础 12×16 = 12×16", "基礎 12×16 = 12×16", "Base 12×16 = 12×16");
                return new Vector2Int(12, 16);
            }

            int bw = 8, bh = 8;
            string tLbl = TitanL10n.L("空座舱", "空座艙", "Empty");
            if (string.Equals(st.TorsoId, "torso_fortress", StringComparison.Ordinal))
            {
                bw = 12; bh = 30; tLbl = TitanL10n.L("破城犀12×30", "破城犀12×30", "Rhino 12×30");
            }
            else if (string.Equals(st.TorsoId, "torso_recon", StringComparison.Ordinal))
            {
                bw = 10; bh = 12; tLbl = TitanL10n.L("猎坦10×12", "獵坦10×12", "Hunter 10×12");
            }
            else if (string.Equals(st.TorsoId, "torso_standard", StringComparison.Ordinal))
            {
                bw = 12; bh = 16; tLbl = TitanL10n.L("制式12×16", "制式12×16", "Std 12×16");
            }

            int cw = 0, ch = 0;
            string cLbl = "";
            if (string.Equals(st.CoreId, "core_fusion", StringComparison.Ordinal))
            {
                cw = 0; ch = 2; cLbl = TitanL10n.L(" + 冷核(+0×+2)", " + 冷核(+0×+2)", " + Fusion(+0×+2)");
            }
            else if (string.Equals(st.CoreId, "core_autoloader", StringComparison.Ordinal))
            {
                cw = 0; ch = 12; cLbl = TitanL10n.L(" + 自修(+0×+12)", " + 自修(+0×+12)", " + Autoloader(+0×+12)");
            }

            int lw = 0, lh = 0;
            string lLbl = "";
            if (string.Equals(st.LegsId, "legs_tracked", StringComparison.Ordinal))
            {
                lw = 0; lh = 6; lLbl = TitanL10n.L(" + 履带(+0×+6)", " + 履帶(+0×+6)", " + Tracked(+0×+6)");
            }
            else if (string.Equals(st.LegsId, "legs_thruster", StringComparison.Ordinal))
            {
                lw = 0; lh = -2; lLbl = TitanL10n.L(" + 白隼(+0×-2)", " + 白隼(+0×-2)", " + Falcon(+0×-2)");
            }

            // Lock cargo width <= 12 columns so vertical scrolling expands height and keeps right room for Docked Ammo Bay
            int fw = Mathf.Clamp(bw + cw + lw, 8, 12);
            int fh = Mathf.Clamp(bh + ch + lh, 8, 48);
            breakdownCn = $"{tLbl}{cLbl}{lLbl} = {fw}×{fh}";
            return new Vector2Int(fw, fh);
        }

        internal static string BuildLoadoutShortDescription(TitanLoadoutState st)
        {
            if (st == null) return "";
            string ShortName(string id, string emptyText)
            {
                if (string.IsNullOrEmpty(id)) return emptyText;
                switch (id)
                {
                    case "torso_standard": return TitanL10n.L("制式仓", "制式艙", "Std Torso");
                    case "torso_fortress": return TitanL10n.L("破城犀", "破城犀", "Rhino");
                    case "torso_recon": return TitanL10n.L("猎坦", "獵坦", "Hunter");
                    case "arm_vulcan": return TitanL10n.L("火神炮", "火神砲", "Vulcan");
                    case "arm_railgun": return TitanL10n.L("电磁炮", "電磁砲", "Railgun");
                    case "arm_flamer": return TitanL10n.L("喷火炮", "噴火砲", "Flamer");
                    case "arm_blade": return TitanL10n.L("链锯刃", "鏈鋸刃", "Chainsaw");
                    case "left_grenade": return TitanL10n.L("高爆榴弹", "高爆榴彈", "HE Pod");
                    case "left_acid_mortar": return TitanL10n.L("强酸迫击炮", "強酸迫擊砲", "Acid Mortar");
                    case "left_emp_shield": return TitanL10n.L("能量大盾", "能量大盾", "EMP Aegis");
                    case "left_swarm": return TitanL10n.L("蜂群飞弹", "蜂群飛彈", "Swarm Pod");
                    case "legs_hydraulic": return TitanL10n.L("液压腿", "液壓腿", "Hydraulic");
                    case "legs_tracked": return TitanL10n.L("履带腿", "履帶腿", "Tracked");
                    case "legs_thruster": return TitanL10n.L("白隼喷射腿", "白隼噴射腿", "Falcon Jet");
                    case "core_diesel": return TitanL10n.L("柴电核", "柴電核", "Diesel Core");
                    case "core_fusion": return TitanL10n.L("冷核聚变", "冷核聚變", "Fusion Core");
                    case "core_autoloader": return TitanL10n.L("自动自修", "自動自修", "Autoloader");
                    default: return id;
                }
            }
            return $"{ShortName(st.TorsoId, TitanL10n.L("无仓", "無艙", "No Torso"))} | {ShortName(st.RightArmId, TitanL10n.L("空右臂", "空右臂", "Empty R"))} | {ShortName(st.LeftShoulderId, TitanL10n.L("空左肩", "空左肩", "Empty L"))} | {ShortName(st.LegsId, TitanL10n.L("无腿", "無腿", "No Legs"))}";
        }
    }
}
