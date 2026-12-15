using System;
using System.Collections.Generic;
using UnityEngine;

namespace ZedNemesis
{
    internal enum NemesisFaction
    {
        IronOrder = 0,
        ObsidianMercs = 1,
        MadDogRaiders = 2,
        BiotechMutants = 3,
    }

    internal enum NemesisKind
    {
        IronSniper = 0,
        IronEmpEng = 1,
        RaiderWelder = 2,
        BioAcidSpitter = 3,
        BioVoltHound = 4,
        BioIronBehemoth = 5,
        IronCommando = 6,
        IronJuggernaut = 7,
        MercAssaulter = 8,
        MercMarksman = 9,
        MercMedic = 10,
        RaiderBreacher = 11,
        RaiderMarksman = 12,
        IronShieldTrooper = 13,
        IronGrenadier = 14,
        IronCommanderBoss = 15,
        IronWarHound = 16,
    }

    internal enum SquadTacticalSlot
    {
        LeaderFlanker = 0,
        OverwatchSniper = 1,
        TechSupport = 2,
        HeavySuppressor = 3,
        VanguardRusher = 4,
        FieldMedic = 5,
        ShieldVanguard = 6,
        BossCommander = 7,
    }

    internal readonly struct LootEntrySpec
    {
        public readonly int ItemId;
        public readonly string OptionalArsenalGuid;
        public readonly float Probability;
        public readonly int MinCount;
        public readonly int MaxCount;

        public LootEntrySpec(int itemId, float probability, int minCount = 1, int maxCount = 1, string optionalArsenalGuid = null)
        {
            ItemId = itemId;
            Probability = probability;
            MinCount = minCount;
            MaxCount = maxCount;
            OptionalArsenalGuid = optionalArsenalGuid;
        }
    }

    internal sealed class NemesisEnemyDef
    {
        public string Id;
        public NemesisKind Kind;
        public NemesisFaction Faction;
        public SquadTacticalSlot TacticalSlot;
        public bool IsHuman;
        public string NameCn;
        public string ShortNameCn;
        public string FactionCn;
        public string TacticalHintCn;
        public string WeakpointCn;
        public Color AccentColor;
        public float BaseHp;
        public float MoveSpeed;
        public float SightRange;
        public float PreferredMinRange;
        public float PreferredMaxRange;
        public float ColliderRadius;
        public float VisualScale = 1.08f;
        public float WeaponScale = 1.0f;
        public float LootCashMin;
        public float LootCashMax;
        public LootEntrySpec[] LootTable;
    }

    internal static class NemesisCatalog
    {
        internal const float StagePpu = 64.0f;
        internal const string HostNamePrefix = "ZED_NEMESIS:";
        internal const string NpcGuidPrefix = "ZED_NEMESIS_NPC_";

        internal const int CampBiotech = 1;
        internal const int CampIronOrder = 7101;
        internal const int CampObsidianMercs = 7102;
        internal const int CampMadDogRaiders = 7103;

        internal const string ID_IRON_COMMANDO = "iron_commando";
        internal const string ID_IRON_SNIPER = "iron_sniper";
        internal const string ID_IRON_EMP_ENG = "iron_emp_eng";
        internal const string ID_IRON_JUGGERNAUT = "iron_juggernaut";
        internal const string ID_IRON_SHIELD = "iron_shield_trooper";
        internal const string ID_IRON_GRENADIER = "iron_grenadier";
        internal const string ID_IRON_COMMANDER_BOSS = "iron_commander_boss";
        internal const string ID_IRON_WAR_HOUND = "iron_war_hound";

        internal static readonly string[] OrderedIds =
        {
            "iron_commando",
            "iron_sniper",
            "iron_emp_eng",
            "iron_juggernaut",
            "iron_shield_trooper",
            "iron_grenadier",
            "iron_commander_boss",
            "iron_war_hound",
            "merc_assaulter",
            "merc_marksman",
            "merc_medic",
            "raider_welder",
            "raider_breacher",
            "raider_marksman",
            "bio_acid_spitter",
            "bio_volt_hound",
            "bio_iron_behemoth",
        };

        internal static readonly string[] MutantIds =
        {
            "bio_acid_spitter",
            "bio_volt_hound",
            "bio_iron_behemoth",
        };

        internal static readonly Dictionary<string, NemesisEnemyDef> ById = new Dictionary<string, NemesisEnemyDef>(StringComparer.Ordinal);
        internal static readonly NemesisEnemyDef[] AllDefs;

        static NemesisCatalog()
        {
            AllDefs = new[]
            {
                // ================= IRON ORDER (Camp 7101) =================
                new NemesisEnemyDef
                {
                    Id = "iron_commando",
                    Kind = NemesisKind.IronCommando,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.LeaderFlanker,
                    IsHuman = true,
                    NameCn = "钢铁秩序·黑曜特战队长",
                    ShortNameCn = "特战队长",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "战术陶瓷插板+HK416/SCAR-H配消音、前握把与倍率镜，协调包抄并呼叫队友集火",
                    WeakpointCn = "优先击毙小队长可打乱钢铁秩序小队阵型与集火协同",
                    AccentColor = new Color(0.24f, 0.78f, 0.96f, 1f),
                    BaseHp = 4400f,
                    MoveSpeed = 4.10f,
                    SightRange = 28f,
                    PreferredMinRange = 7.5f,
                    PreferredMaxRange = 16.0f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 95f,
                    LootCashMax = 180f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(35, 0.85f, 1, 3),
                        new LootEntrySpec(59, 0.65f, 1, 2),
                        new LootEntrySpec(221, 0.55f, 1, 1),
                        new LootEntrySpec(600, 0.45f, 1, 1),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_sniper",
                    Kind = NemesisKind.IronSniper,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.OverwatchSniper,
                    IsHuman = true,
                    NameCn = "钢铁秩序·猎坦重狙手",
                    ShortNameCn = "猎坦重狙手",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "M82A1重型脚架裸枪口 / 消音AWM配12X高倍镜，1.65s红线锁定后打出反装甲重弹",
                    WeakpointCn = "护甲偏轻但远程极致命；拉红线蓄力期间横移躲避弹道，或贴近逼迫其切副手枪",
                    AccentColor = new Color(0.50f, 0.65f, 0.31f, 1f),
                    BaseHp = 2900f,
                    MoveSpeed = 3.70f,
                    SightRange = 30f,
                    PreferredMinRange = 13.0f,
                    PreferredMaxRange = 24.0f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 90f,
                    LootCashMax = 175f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(106, 0.90f, 4, 8),
                        new LootEntrySpec(59, 0.65f, 1, 2),
                        new LootEntrySpec(770, 0.24f, 1, 1, "xiyue.arsenal.mag.m82_10"),
                        new LootEntrySpec(818, 0.14f, 1, 1, "xiyue.arsenal.part.sniper_12x"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_emp_eng",
                    Kind = NemesisKind.IronEmpEng,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.TechSupport,
                    IsHuman = true,
                    NameCn = "钢铁秩序·磁暴无人机工兵",
                    ShortNameCn = "磁暴工兵",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "防爆插板背心+微声P90冲锋枪，投掷EMP脉冲罐并放飞高爆自爆巡飞弹",
                    WeakpointCn = "命中背面可短路破坏其放出在飞的全部巡飞弹并造成 1.45x 伤害",
                    AccentColor = new Color(0.22f, 0.74f, 0.97f, 1f),
                    BaseHp = 3900f,
                    MoveSpeed = 3.90f,
                    SightRange = 26f,
                    PreferredMinRange = 8.0f,
                    PreferredMaxRange = 16.0f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 75f,
                    LootCashMax = 145f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(35, 0.90f, 2, 4),
                        new LootEntrySpec(31, 0.70f, 2, 3),
                        new LootEntrySpec(101, 0.55f, 15, 25, "xiyue.arsenal.ammo.57x28"),
                        new LootEntrySpec(700, 0.22f, 1, 1, "xiyue.arsenal.mag.p90_50"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_juggernaut",
                    Kind = NemesisKind.IronJuggernaut,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.HeavySuppressor,
                    IsHuman = true,
                    NameCn = "钢铁秩序·重火力机枪卫士",
                    ShortNameCn = "重机枪卫士",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "重型陶瓷/外骨骼重甲极抗低穿弹，持原厂折叠脚架M240B/PKM百发弹链持续压制",
                    WeakpointCn = "正面轻弹减伤高达70%！须用高穿甲步枪/重狙破甲或绕侧集火",
                    AccentColor = new Color(0.36f, 0.62f, 0.85f, 1f),
                    BaseHp = 9600f,
                    MoveSpeed = 3.25f,
                    SightRange = 26f,
                    PreferredMinRange = 6.5f,
                    PreferredMaxRange = 15.0f,
                    ColliderRadius = 0.46f,
                    VisualScale = 1.04f,
                    WeaponScale = 1.00f,
                    LootCashMin = 110f,
                    LootCashMax = 210f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(59, 0.95f, 2, 4),
                        new LootEntrySpec(35, 0.85f, 2, 4),
                        new LootEntrySpec(741, 0.24f, 1, 1, "xiyue.arsenal.mag.m240b_100"),
                        new LootEntrySpec(102, 0.45f, 12, 24, "xiyue.arsenal.ammo.762x51"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_shield_trooper",
                    Kind = NemesisKind.IronShieldTrooper,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.ShieldVanguard,
                    IsHuman = true,
                    NameCn = "钢铁秩序·铁壁防爆盾卫",
                    ShortNameCn = "铁壁盾卫",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "正面重型防爆盾牌可格挡75%弹道伤害，持冲锋枪掩护狙击与榴弹手推进",
                    WeakpointCn = "绕至侧翼或背后避开正面盾牌，或投掷手雷 / 反器材重狙 / 泰坦机甲[空格]重踏破盾4秒！",
                    AccentColor = new Color(0.32f, 0.74f, 0.94f, 1f),
                    BaseHp = 7600f,
                    MoveSpeed = 3.45f,
                    SightRange = 25f,
                    PreferredMinRange = 4.5f,
                    PreferredMaxRange = 11.5f,
                    ColliderRadius = 0.46f,
                    VisualScale = 1.03f,
                    WeaponScale = 1.00f,
                    LootCashMin = 95f,
                    LootCashMax = 185f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(59, 0.88f, 2, 3),
                        new LootEntrySpec(101, 0.70f, 12, 24),
                        new LootEntrySpec(221, 0.50f, 1, 1),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_grenadier",
                    Kind = NemesisKind.IronGrenadier,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.HeavySuppressor,
                    IsHuman = true,
                    NameCn = "钢铁秩序·爆破榴弹兵",
                    ShortNameCn = "爆破榴弹兵",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "发射带红圈预警的高爆40mm抛物线榴弹轰炸掩体与机甲，配突击步枪持续压制",
                    WeakpointCn = "注意地面红圈倒计时及时移步闪避，优先点杀以免被持续压制掩体",
                    AccentColor = new Color(0.92f, 0.56f, 0.22f, 1f),
                    BaseHp = 4600f,
                    MoveSpeed = 3.75f,
                    SightRange = 27f,
                    PreferredMinRange = 8.0f,
                    PreferredMaxRange = 17.0f,
                    ColliderRadius = 0.44f,
                    VisualScale = 1.02f,
                    WeaponScale = 1.00f,
                    LootCashMin = 105f,
                    LootCashMax = 200f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(600, 0.85f, 1, 2),
                        new LootEntrySpec(102, 0.75f, 12, 24, "xiyue.arsenal.ammo.762x51"),
                        new LootEntrySpec(813, 0.20f, 1, 1, "xiyue.arsenal.part.holo_g33"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_commander_boss",
                    Kind = NemesisKind.IronCommanderBoss,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.BossCommander,
                    IsHuman = true,
                    NameCn = "钢铁秩序·铁幕总司令 (BOSS)",
                    ShortNameCn = "铁幕总司令",
                    FactionCn = "钢铁秩序 · 终局统帅",
                    TacticalHintCn = "唯一2×2司令部统帅：外骨骼能源护盾+三阶段重火力连射/红线穿甲瞄杀/召唤自爆无人机群",
                    WeakpointCn = "★ 潜行或强攻摧毁/切断西区配电房总闸，可直接削碎总司令60%外骨骼护盾并停用探照灯！",
                    AccentColor = new Color(0.96f, 0.24f, 0.24f, 1f),
                    BaseHp = 58000f,
                    MoveSpeed = 3.85f,
                    SightRange = 32f,
                    PreferredMinRange = 7.5f,
                    PreferredMaxRange = 18.0f,
                    ColliderRadius = 0.52f,
                    VisualScale = 1.18f,
                    WeaponScale = 1.12f,
                    LootCashMin = 420f,
                    LootCashMax = 780f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(59, 1.00f, 4, 6),
                        new LootEntrySpec(106, 0.90f, 8, 16),
                        new LootEntrySpec(221, 1.00f, 2, 3),
                        new LootEntrySpec(817, 0.65f, 1, 1, "xiyue.arsenal.part.thermal_nvg"),
                        new LootEntrySpec(813, 0.55f, 1, 1, "xiyue.arsenal.part.optic_acog_4x"),
                        new LootEntrySpec(770, 0.70f, 1, 1, "xiyue.arsenal.mag.m240b_100"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "iron_war_hound",
                    Kind = NemesisKind.IronWarHound,
                    Faction = NemesisFaction.IronOrder,
                    TacticalSlot = SquadTacticalSlot.VanguardRusher,
                    IsHuman = false,
                    NameCn = "钢铁秩序·铁幕军用战犬",
                    ShortNameCn = "铁幕战犬",
                    FactionCn = "钢铁秩序",
                    TacticalHintCn = "配发凯夫拉防弹背心与战术护目镜的正规军 K9 战犬；平时在基地训犬场定点训练，遇警报立刻扑咬",
                    WeakpointCn = "高速敏捷但血量中等；用冲锋枪/霰弹枪快速拦截，击伤或击毙会直接触发钢铁秩序通缉",
                    AccentColor = new Color(0.30f, 0.80f, 0.98f, 1f),
                    BaseHp = 1850f,
                    MoveSpeed = 5.65f,
                    SightRange = 24f,
                    PreferredMinRange = 0.8f,
                    PreferredMaxRange = 2.4f,
                    ColliderRadius = 0.40f,
                    VisualScale = 0.84f,
                    WeaponScale = 1.00f,
                    LootCashMin = 0f,
                    LootCashMax = 0f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(220, 0.60f, 1, 2),
                        new LootEntrySpec(35, 0.65f, 1, 2),
                        new LootEntrySpec(59, 0.35f, 1, 1),
                    },
                },

                // ================= OBSIDIAN MERCS (Camp 7102) =================
                new NemesisEnemyDef
                {
                    Id = "merc_assaulter",
                    Kind = NemesisKind.MercAssaulter,
                    Faction = NemesisFaction.ObsidianMercs,
                    TacticalSlot = SquadTacticalSlot.LeaderFlanker,
                    IsHuman = true,
                    NameCn = "黑曜雇佣兵·幽灵突击手",
                    ShortNameCn = "幽灵突击手",
                    FactionCn = "黑曜雇佣兵团",
                    TacticalHintCn = "战术护甲+原厂8字制退AN-94两连同点 / 消音.45 Vector配前握把，高速侧翼包抄",
                    WeakpointCn = "善于借助队友掩护切入侧翼，警惕侧面绕后点射",
                    AccentColor = new Color(0.75f, 0.52f, 0.99f, 1f),
                    BaseHp = 4200f,
                    MoveSpeed = 4.35f,
                    SightRange = 27f,
                    PreferredMinRange = 6.0f,
                    PreferredMaxRange = 14.5f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 100f,
                    LootCashMax = 190f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(221, 0.50f, 1, 1),
                        new LootEntrySpec(612, 0.40f, 1, 1),
                        new LootEntrySpec(104, 0.50f, 15, 30, "xiyue.arsenal.ammo.545x39"),
                        new LootEntrySpec(811, 0.16f, 1, 1, "xiyue.arsenal.part.light_perst4_green"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "merc_marksman",
                    Kind = NemesisKind.MercMarksman,
                    Faction = NemesisFaction.ObsidianMercs,
                    TacticalSlot = SquadTacticalSlot.OverwatchSniper,
                    IsHuman = true,
                    NameCn = "黑曜雇佣兵·暗影精射手",
                    ShortNameCn = "暗影精射手",
                    FactionCn = "黑曜雇佣兵团",
                    TacticalHintCn = "PSO-1俄系倍镜+重消音+脚架SVD / 消音VSS，中远距离冷静精准点射",
                    WeakpointCn = "防弹背心偏轻；残血会拉治疗烟雾后撤打绷带，趁换弹追击击杀",
                    AccentColor = new Color(0.66f, 0.46f, 0.92f, 1f),
                    BaseHp = 3100f,
                    MoveSpeed = 3.95f,
                    SightRange = 29f,
                    PreferredMinRange = 11.0f,
                    PreferredMaxRange = 21.0f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 95f,
                    LootCashMax = 185f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(35, 0.70f, 1, 3),
                        new LootEntrySpec(104, 0.55f, 10, 20, "xiyue.arsenal.ammo.762x54r"),
                        new LootEntrySpec(750, 0.22f, 1, 1, "xiyue.arsenal.mag.svd10"),
                        new LootEntrySpec(816, 0.14f, 1, 1, "xiyue.arsenal.part.optic_pso1_4x"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "merc_medic",
                    Kind = NemesisKind.MercMedic,
                    Faction = NemesisFaction.ObsidianMercs,
                    TacticalSlot = SquadTacticalSlot.FieldMedic,
                    IsHuman = true,
                    NameCn = "黑曜雇佣兵·战地医护突击手",
                    ShortNameCn = "战地医护手",
                    FactionCn = "黑曜雇佣兵团",
                    TacticalHintCn = "Salvo 12消音贝纳利M4 / M870战术霰弹枪，近战掩护并主动替重伤队友投烟救治",
                    WeakpointCn = "不及时点杀会不断为重伤雇佣兵投烟恢复，战斗时应优先压制",
                    AccentColor = new Color(0.45f, 0.85f, 0.72f, 1f),
                    BaseHp = 4100f,
                    MoveSpeed = 4.20f,
                    SightRange = 25f,
                    PreferredMinRange = 4.5f,
                    PreferredMaxRange = 11.0f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 85f,
                    LootCashMax = 165f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(220, 0.85f, 1, 3),
                        new LootEntrySpec(221, 0.75f, 1, 1),
                        new LootEntrySpec(620, 0.50f, 1, 1),
                        new LootEntrySpec(100, 0.85f, 6, 12),
                    },
                },

                // ================= MAD DOG RAIDERS (Camp 7103) =================
                new NemesisEnemyDef
                {
                    Id = "raider_welder",
                    Kind = NemesisKind.RaiderWelder,
                    Faction = NemesisFaction.MadDogRaiders,
                    TacticalSlot = SquadTacticalSlot.VanguardRusher,
                    IsHuman = true,
                    NameCn = "疯狗匪帮·“快乐王子”焊甲狂徒",
                    ShortNameCn = "焊甲狂徒",
                    FactionCn = "疯狗掠夺者",
                    TacticalHintCn = "重焊护甲持铝热重锤+副手AA-12连喷突脸，正面防爆盾可弹开低穿甲子弹",
                    WeakpointCn = "正面<3穿弹会被重焊护盾强烈弹开(0.22x)；机甲[空格]重踏震翻可破盾4秒！",
                    AccentColor = new Color(0.96f, 0.62f, 0.04f, 1f),
                    BaseHp = 8400f,
                    MoveSpeed = 4.75f,
                    SightRange = 24f,
                    PreferredMinRange = 1.2f,
                    PreferredMaxRange = 4.5f,
                    ColliderRadius = 0.46f,
                    VisualScale = 1.05f,
                    WeaponScale = 1.00f,
                    LootCashMin = 95f,
                    LootCashMax = 195f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(59, 0.90f, 2, 4),
                        new LootEntrySpec(31, 0.85f, 3, 5),
                        new LootEntrySpec(221, 0.60f, 1, 1),
                        new LootEntrySpec(601, 0.55f, 1, 2),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "raider_breacher",
                    Kind = NemesisKind.RaiderBreacher,
                    Faction = NemesisFaction.MadDogRaiders,
                    TacticalSlot = SquadTacticalSlot.HeavySuppressor,
                    IsHuman = true,
                    NameCn = "疯狗匪帮·弹鼓破城狂暴手",
                    ShortNameCn = "弹鼓破城手",
                    FactionCn = "疯狗掠夺者",
                    TacticalHintCn = "加厚钢板突击服持Salvo 12消音20发AA-12/打击者连喷+燃烧瓶破阵",
                    WeakpointCn = "射程较短且喜欢狂冲投雷，保持 12 米以上距离用穿甲步枪点杀",
                    AccentColor = new Color(0.92f, 0.35f, 0.14f, 1f),
                    BaseHp = 4500f,
                    MoveSpeed = 4.15f,
                    SightRange = 24f,
                    PreferredMinRange = 3.5f,
                    PreferredMaxRange = 9.5f,
                    ColliderRadius = 0.44f,
                    VisualScale = 1.02f,
                    WeaponScale = 1.00f,
                    LootCashMin = 80f,
                    LootCashMax = 160f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(100, 0.95f, 8, 16),
                        new LootEntrySpec(601, 0.65f, 1, 2),
                        new LootEntrySpec(741, 0.22f, 1, 1, "xiyue.arsenal.mag.aa12_20"),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "raider_marksman",
                    Kind = NemesisKind.RaiderMarksman,
                    Faction = NemesisFaction.MadDogRaiders,
                    TacticalSlot = SquadTacticalSlot.OverwatchSniper,
                    IsHuman = true,
                    NameCn = "疯狗匪帮·废土掠夺猎手",
                    ShortNameCn = "废土猎手",
                    FactionCn = "疯狗掠夺者",
                    TacticalHintCn = "配俄系瞄具的整木SKS / 莫辛-纳甘 / AK-47，替狂暴冲锋队友架设中远交叉火力",
                    WeakpointCn = "护甲相对较轻，优先用精确步枪对点清除以减轻前排压力",
                    AccentColor = new Color(0.84f, 0.48f, 0.18f, 1f),
                    BaseHp = 3000f,
                    MoveSpeed = 3.95f,
                    SightRange = 27f,
                    PreferredMinRange = 9.0f,
                    PreferredMaxRange = 18.0f,
                    ColliderRadius = 0.42f,
                    VisualScale = 1.00f,
                    WeaponScale = 1.00f,
                    LootCashMin = 70f,
                    LootCashMax = 140f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(104, 0.90f, 10, 20),
                        new LootEntrySpec(220, 0.70f, 1, 2),
                        new LootEntrySpec(104, 0.45f, 6, 12, "xiyue.arsenal.ammo.762x54r"),
                    },
                },

                // ================= BIOTECH MUTANTS (Camp 1, ZedNemesis2DRig/v5) =================
                new NemesisEnemyDef
                {
                    Id = "bio_acid_spitter",
                    Kind = NemesisKind.BioAcidSpitter,
                    Faction = NemesisFaction.BiotechMutants,
                    TacticalSlot = SquadTacticalSlot.TechSupport,
                    IsHuman = false,
                    NameCn = "强酸蚀甲兽·熔铁厄兽",
                    ShortNameCn = "熔铁厄兽",
                    FactionCn = "进化科学会",
                    TacticalHintCn = "抛射高弧强酸黏液球，留下 6.5 秒持续熔甲强酸腐蚀池（同时攻击敌对人类小队）",
                    WeakpointCn = "背后 4 颗绿毒囊为 2.0x 致命弱点！打爆触发大范围强酸殉爆波及周围敌群",
                    AccentColor = new Color(0.52f, 0.80f, 0.09f, 1f),
                    BaseHp = 3600f,
                    MoveSpeed = 3.20f,
                    SightRange = 25f,
                    PreferredMinRange = 8.0f,
                    PreferredMaxRange = 16.5f,
                    ColliderRadius = 0.62f,
                    VisualScale = 1.12f,
                    WeaponScale = 1.00f,
                    LootCashMin = 0f,
                    LootCashMax = 0f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(34, 0.90f, 2, 5),
                        new LootEntrySpec(36, 0.85f, 2, 4),
                        new LootEntrySpec(35, 0.70f, 1, 3),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "bio_volt_hound",
                    Kind = NemesisKind.BioVoltHound,
                    Faction = NemesisFaction.BiotechMutants,
                    TacticalSlot = SquadTacticalSlot.VanguardRusher,
                    IsHuman = false,
                    NameCn = "高压磁暴猎犬·伏特寄生体",
                    ShortNameCn = "磁暴猎犬",
                    FactionCn = "进化科学会",
                    TacticalHintCn = "纯左右高速蛇行突进飞扑，贴身释放脊椎高压电弧狂抽机甲移速与耐久",
                    WeakpointCn = "极怕泰坦机甲[空格]液压震地重踏或汽车撞击，震中立刻 3.5 秒短路僵直(2.0x易伤)！",
                    AccentColor = new Color(0.13f, 0.83f, 0.93f, 1f),
                    BaseHp = 2200f,
                    MoveSpeed = 6.20f,
                    SightRange = 26f,
                    PreferredMinRange = 1.0f,
                    PreferredMaxRange = 3.0f,
                    ColliderRadius = 0.48f,
                    VisualScale = 1.12f,
                    WeaponScale = 1.00f,
                    LootCashMin = 0f,
                    LootCashMax = 0f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(35, 0.92f, 2, 4),
                        new LootEntrySpec(36, 0.75f, 1, 3),
                        new LootEntrySpec(31, 0.65f, 1, 3),
                    },
                },
                new NemesisEnemyDef
                {
                    Id = "bio_iron_behemoth",
                    Kind = NemesisKind.BioIronBehemoth,
                    Faction = NemesisFaction.BiotechMutants,
                    TacticalSlot = SquadTacticalSlot.HeavySuppressor,
                    IsHuman = false,
                    NameCn = "铁棘重甲蛮兽·破城巨犀",
                    ShortNameCn = "破城巨犀",
                    FactionCn = "进化科学会 · 终极实验体",
                    TacticalHintCn = "免疫普通碾压，正面 0.28x 超级减伤；预警走廊后 9.8m/s 狂暴蛮牛冲撞！",
                    WeakpointCn = "每次撞击结束进入 3.8 秒过热期，背后双甲门弹开露出红核：趁机绕背或榴弹轰背 2.6x 暴击！",
                    AccentColor = new Color(0.94f, 0.27f, 0.27f, 1f),
                    BaseHp = 22000f,
                    MoveSpeed = 2.85f,
                    SightRange = 28f,
                    PreferredMinRange = 1.5f,
                    PreferredMaxRange = 12.0f,
                    ColliderRadius = 1.05f,
                    VisualScale = 1.12f,
                    WeaponScale = 1.00f,
                    LootCashMin = 0f,
                    LootCashMax = 0f,
                    LootTable = new[]
                    {
                        new LootEntrySpec(59, 1.00f, 4, 8),
                        new LootEntrySpec(35, 1.00f, 4, 7),
                        new LootEntrySpec(106, 0.85f, 5, 12),
                        new LootEntrySpec(234, 0.80f, 1, 3),
                    },
                },
            };

            for (int i = 0; i < AllDefs.Length; i++)
            {
                ById[AllDefs[i].Id] = AllDefs[i];
            }
        }

        internal static int GetCampId(NemesisFaction faction)
        {
            switch (faction)
            {
                case NemesisFaction.IronOrder: return CampIronOrder;
                case NemesisFaction.ObsidianMercs: return CampObsidianMercs;
                case NemesisFaction.MadDogRaiders: return CampMadDogRaiders;
                default: return CampBiotech;
            }
        }

        internal static bool IsNemesisCustomCamp(int camp)
        {
            return camp == CampIronOrder || camp == CampObsidianMercs || camp == CampMadDogRaiders;
        }

        internal static string GetFactionDisplayName(NemesisFaction faction)
        {
            switch (faction)
            {
                case NemesisFaction.IronOrder: return "钢铁秩序正规军";
                case NemesisFaction.ObsidianMercs: return "黑曜雇佣兵团";
                case NemesisFaction.MadDogRaiders: return "疯狗掠夺者匪帮";
                case NemesisFaction.BiotechMutants: return "进化科学会异形";
                default: return "未知势力";
            }
        }

        internal static Color GetFactionBadgeColor(NemesisFaction faction)
        {
            switch (faction)
            {
                case NemesisFaction.IronOrder: return new Color(0.22f, 0.78f, 0.98f, 1f);
                case NemesisFaction.ObsidianMercs: return new Color(0.76f, 0.50f, 0.98f, 1f);
                case NemesisFaction.MadDogRaiders: return new Color(0.96f, 0.34f, 0.16f, 1f);
                default: return new Color(0.54f, 0.86f, 0.16f, 1f);
            }
        }

        internal static string[] GetSquadRoster(NemesisFaction faction, int tier)
        {
            tier = Mathf.Clamp(tier, 1, 3);
            switch (faction)
            {
                case NemesisFaction.IronOrder:
                    if (tier == 1) return new[] { "iron_commando", "iron_emp_eng" };
                    if (tier == 2) return new[] { "iron_commando", "iron_shield_trooper", "iron_sniper" };
                    return new[] { "iron_commando", "iron_shield_trooper", "iron_grenadier", "iron_juggernaut", "iron_emp_eng", "iron_sniper" };

                case NemesisFaction.ObsidianMercs:
                    if (tier == 1) return new[] { "merc_assaulter", "merc_marksman" };
                    if (tier == 2) return new[] { "merc_assaulter", "merc_marksman", "merc_medic" };
                    return new[] { "merc_assaulter", "merc_assaulter", "merc_marksman", "merc_medic" };

                case NemesisFaction.MadDogRaiders:
                    if (tier == 1) return new[] { "raider_welder", "raider_marksman" };
                    if (tier == 2) return new[] { "raider_welder", "raider_breacher", "raider_marksman" };
                    return new[] { "raider_welder", "raider_breacher", "raider_breacher", "raider_marksman" };

                case NemesisFaction.BiotechMutants:
                default:
                    if (tier == 1) return new[] { "bio_volt_hound", "bio_volt_hound" };
                    if (tier == 2) return new[] { "bio_acid_spitter", "bio_volt_hound", "bio_volt_hound" };
                    return new[] { "bio_iron_behemoth", "bio_acid_spitter", "bio_volt_hound", "bio_volt_hound" };
            }
        }

        internal static bool IsNemesisName(string characterName)
        {
            return !string.IsNullOrEmpty(characterName) && characterName.StartsWith(HostNamePrefix, StringComparison.Ordinal);
        }

        internal static bool IsNemesisNpcGuid(string npcGuid)
        {
            return !string.IsNullOrEmpty(npcGuid) && npcGuid.StartsWith(NpcGuidPrefix, StringComparison.Ordinal);
        }

        internal static bool TryParseNemesisId(string characterName, out string enemyId)
        {
            enemyId = null;
            if (string.IsNullOrEmpty(characterName)) return false;
            if (!characterName.StartsWith(HostNamePrefix, StringComparison.Ordinal)) return false;
            string id = characterName.Substring(HostNamePrefix.Length);
            if (!ById.ContainsKey(id)) return false;
            enemyId = id;
            return true;
        }

        internal static int ResolveRuntimeIdByGuid(string guid, ItemManager im)
        {
            if (string.IsNullOrEmpty(guid) || im == null) return -1;
            try
            {
                int dynId = BaseModData.ComputeRuntimeId(guid);
                if (dynId >= 0 && im.FindItemAttrById(dynId) != null)
                {
                    return dynId;
                }
            }
            catch { }
            return -1;
        }

        internal static int ResolveLootItemId(LootEntrySpec spec, ItemManager im)
        {
            if (!string.IsNullOrEmpty(spec.OptionalArsenalGuid))
            {
                int dyn = ResolveRuntimeIdByGuid(spec.OptionalArsenalGuid, im);
                if (dyn >= 0) return dyn;
            }
            return spec.ItemId >= 0 ? spec.ItemId : -1;
        }
    }
}
