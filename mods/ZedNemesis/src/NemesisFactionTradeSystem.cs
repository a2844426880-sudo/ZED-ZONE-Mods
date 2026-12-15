using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using UnityEngine;

namespace ZedNemesis
{
    internal enum TradeOfferCategory
    {
        Ammo = 0,
        Weapons = 1,
        Gear = 2,
        Medical = 3,
    }

    internal enum FactionBountyKind
    {
        KillZombies = 0,
        KillBanditsOrRaiders = 1,
        KillBiotechMutants = 2,
        DeliverItem = 3,
    }

    internal enum BountyKillCategory
    {
        Zombie = 0,
        BanditOrRaider = 1,
        BiotechMutant = 2,
        MadDogSpecific = 3,
    }

    internal sealed class FactionTradeItemSpec
    {
        public string OfferId;
        public int RequiredTrustLevel;
        public int ItemId;
        public string OptionalArsenalGuid;
        public int BundleCount;
        public int BasePrice;
        public int MaxStockPerCycle;
        public TradeOfferCategory Category;
        public string ShortTagCn;
        public string FallbackTitleCn;
        public bool IsFirearm;
    }

    internal sealed class FactionBountyState
    {
        public string BountyId;
        public FactionBountyKind Kind;
        public string TitleCn;
        public string DescCn;
        public int TargetItemId;
        public int TargetCount;
        public int Progress;
        public int CashReward;
        public float RepReward;
        public bool Completed;
        public bool Claimed;
    }

    internal sealed class FactionStandingData
    {
        public float Reputation;
        public float TotalVolumeCash;
        public bool IceBroken;
        public int LastRestockDay;
        public int StockSeed;
        public Dictionary<string, int> StockLeft = new Dictionary<string, int>(StringComparer.Ordinal);
        public List<int> HotSellCategories = new List<int>();
        public int BountyDay;
        public List<FactionBountyState> Bounties = new List<FactionBountyState>();
        public int PassUntilDay;
        public int LastEscortDay;
        public HashSet<string> UnlockedIntelIds = new HashSet<string>(StringComparer.Ordinal);
    }

    internal sealed class FactionTraderProfile
    {
        public NemesisFaction Faction;
        public string DisplayName;
        public string SubTitle;
        public string GreetingQuote;
        public Color ThemeColor;
        public bool RequiresIceBreak;
        public int IceBreakBaseFee;
        public int IceBreakDiscountFee;
        public float[] TrustRepThresholds;
        public float[] TrustVolThresholds;
        public float[] BuyDiscounts;
        public float[] SellMultipliers;
        public int[] PreferredSellTypes;
        public bool SupportsBlackMarketAuction;
        public bool SupportsCasinoTables;
        public FactionTradeItemSpec[] Catalog;
    }

    internal sealed class ResolvedOfferView
    {
        public FactionTradeItemSpec Spec;
        public int ResolvedItemId;
        public string DisplayName;
        public ItemAttr Attr;
        public int StockLeft;
        public int BasePrice;
        public int EffectivePrice;
        public int UnitBuyPriceFloor;
        public bool Unlocked;
    }

    internal sealed class SellableEntry
    {
        public ItemData Item;
        public IntPtr ItemPtr;
        public InventoryData SourceInventory;
        public int ItemId;
        public string DisplayName;
        public int Count;
        public int UnitPrice;
        public int TotalPrice;
        public int ItemTypeValue;
        public string TypeLabel;
        public bool IsHotDemand;
    }

    internal static class NemesisFactionTradeSystem
    {
        internal const string INTEL_IRON_CITADELS = "intel_iron_citadels";
        internal const string INTEL_MADDOG_AUCTION_CODE = "intel_maddog_auction_code";
        internal const int BOUNTY_REROLL_COST = 450;
        internal const int IRON_PASS_COST = 3200;
        internal const int IRON_PASS_DURATION_DAYS = 3;
        internal const int IRON_ESCORT_COST = 4500;
        internal const int MERC_ESCORT_COST = 5200;
        internal const int MERC_IRON_INTEL_COST = 1800;
        internal const int MERC_MADDOG_CODE_COST = 1500;

        private static readonly HashSet<int> BlockedStoryOrTestItemIds = new HashSet<int>
        {
            41, 42, 60, 86, 1070, 1078, 1082, 1093
        };

        private static readonly int[] HotSellCandidateTypes =
        {
            (int)ItemType.Material,
            (int)ItemType.GunPart,
            (int)ItemType.RangedWeapon,
            (int)ItemType.MeleeWeapon,
            (int)ItemType.Magazine,
            (int)ItemType.Clothing,
            (int)ItemType.Food,
            (int)ItemType.Deployable,
        };

        internal static readonly Dictionary<NemesisFaction, FactionTraderProfile> Profiles =
            new Dictionary<NemesisFaction, FactionTraderProfile>();

        private static readonly Dictionary<NemesisFaction, FactionStandingData> _standings =
            new Dictionary<NemesisFaction, FactionStandingData>();

        private static string _loadedMapId = string.Empty;
        private static int _madDogKillsRecorded;
        private static float _dailyTickTimer = 1.5f;

        static NemesisFactionTradeSystem()
        {
            RegisterDefaultProfiles();
        }

        private static void RegisterDefaultProfiles()
        {
            Profiles.Clear();

            Profiles[NemesisFaction.IronOrder] = new FactionTraderProfile
            {
                Faction = NemesisFaction.IronOrder,
                DisplayName = "钢铁秩序 · 军需补给官",
                SubTitle = "NORTHGUARD QUARTERMASTER",
                GreetingQuote = "战时配给按军衔与信用核放，别在街头惹出通缉。",
                ThemeColor = new Color(0.24f, 0.78f, 0.96f, 1f),
                RequiresIceBreak = false,
                IceBreakBaseFee = 0,
                IceBreakDiscountFee = 0,
                TrustRepThresholds = new[] { 0f, 120f, 320f, 650f },
                TrustVolThresholds = new[] { 0f, 6000f, 18000f, 42000f },
                BuyDiscounts = new[] { 1.00f, 0.94f, 0.87f, 0.80f },
                SellMultipliers = new[] { 0.55f, 0.62f, 0.70f, 0.78f },
                PreferredSellTypes = new[] { (int)ItemType.Material, (int)ItemType.GunPart, (int)ItemType.RangedWeapon },
                SupportsBlackMarketAuction = false,
                SupportsCasinoTables = false,
                Catalog = BuildIronOrderCatalog(),
            };

            Profiles[NemesisFaction.ObsidianMercs] = new FactionTraderProfile
            {
                Faction = NemesisFaction.ObsidianMercs,
                DisplayName = "黑曜雇佣兵 · 暗影军火商",
                SubTitle = "OBSIDIAN ARMS BROKER",
                GreetingQuote = "规矩很简单：现金说话、少打听雇主，想借道先报暗号。",
                ThemeColor = new Color(0.76f, 0.50f, 0.98f, 1f),
                RequiresIceBreak = true,
                IceBreakBaseFee = 2500,
                IceBreakDiscountFee = 1200,
                TrustRepThresholds = new[] { 0f, 120f, 320f, 650f },
                TrustVolThresholds = new[] { 0f, 6000f, 18000f, 42000f },
                BuyDiscounts = new[] { 1.00f, 0.94f, 0.87f, 0.80f },
                SellMultipliers = new[] { 0.55f, 0.62f, 0.70f, 0.78f },
                PreferredSellTypes = new[] { (int)ItemType.GunPart, (int)ItemType.RangedWeapon, (int)ItemType.Magazine },
                SupportsBlackMarketAuction = false,
                SupportsCasinoTables = false,
                Catalog = BuildObsidianMercsCatalog(),
            };
        }

        private static FactionTradeItemSpec[] BuildIronOrderCatalog()
        {
            return new[]
            {
                // LL1
                MakeSpec("iron_ammo_762x51", 1, 102, "xiyue.arsenal.ammo.762x51", 30, 340, 6, TradeOfferCategory.Ammo, "标准重步弹", "7.62x51 军用弹包"),
                MakeSpec("iron_ammo_556", 1, 102, null, 30, 220, 8, TradeOfferCategory.Ammo, "制式步枪弹", "5.56x45 弹药箱"),
                MakeSpec("iron_ammo_57", 1, 101, "xiyue.arsenal.ammo.57x28", 30, 260, 6, TradeOfferCategory.Ammo, "冲锋穿甲弹", "5.7x28 / 9mm 弹药"),
                MakeSpec("iron_ammo_12g", 1, 100, null, 12, 160, 6, TradeOfferCategory.Ammo, "破门霰弹", "12号霰弹整盒"),
                MakeSpec("iron_med_kit", 1, 221, null, 2, 240, 5, TradeOfferCategory.Medical, "战地急救", "军用急救包"),
                MakeSpec("iron_bandage", 1, 220, null, 4, 180, 6, TradeOfferCategory.Medical, "创伤止血", "战地无菌绷带"),
                MakeSpec("iron_frag", 1, 600, null, 2, 220, 5, TradeOfferCategory.Weapons, "攻坚破片", "制式破片手雷"),
                MakeSpec("iron_ration", 1, 210, null, 4, 150, 6, TradeOfferCategory.Medical, "制式口粮", "行军午餐肉罐头"),

                // LL2
                MakeSpec("iron_part_holo", 2, 813, "xiyue.arsenal.part.holo_g33", 1, 980, 3, TradeOfferCategory.Gear, "全息倍率", "G33 全息组合瞄具"),
                MakeSpec("iron_part_socom", 2, 807, "xiyue.arsenal.part.supp_socom_rc2", 1, 1120, 3, TradeOfferCategory.Gear, "战术消音", "SOCOM RC2 消音器"),
                MakeSpec("iron_part_vgrip", 2, 805, "xiyue.arsenal.part.grip_vertical", 1, 560, 4, TradeOfferCategory.Gear, "稳枪握把", "战术垂直前握把"),
                MakeSpec("iron_helm_pasgt", 2, 1617, "xiyue.arsenal.helmet.pasgt", 1, 680, 3, TradeOfferCategory.Gear, "防弹头盔", "PASGT 防弹头盔"),
                MakeSpec("iron_vest_jpc", 2, 10240, "xiyue.arsenal.armor.jpc", 1, 1260, 2, TradeOfferCategory.Gear, "携行护甲", "JPC 战术防弹衣"),
                MakeSpec("iron_plate_ii", 2, 10110, "xiyue.arsenal.plate.aramid_ii", 1, 480, 4, TradeOfferCategory.Gear, "凯夫拉防弹", "芳纶防弹插板/护甲"),
                MakeSpec("iron_mag_hk416", 2, 703, "xiyue.arsenal.mag.hk416_30", 1, 160, 6, TradeOfferCategory.Ammo, "制式弹匣", "30发战术步枪弹匣"),
                MakeSpec("iron_mag_p90", 2, 700, "xiyue.arsenal.mag.p90_50", 1, 210, 5, TradeOfferCategory.Ammo, "扩容弹匣", "50发冲锋弹匣"),

                // LL3
                MakeSpec("iron_ammo_50ap", 3, 106, null, 10, 960, 4, TradeOfferCategory.Ammo, "反器材重弹", ".50 BMG 穿甲弹"),
                MakeSpec("iron_part_acog", 3, 816, "xiyue.arsenal.part.optic_acog_4x", 1, 1380, 2, TradeOfferCategory.Gear, "四倍光学", "ACOG 4x 战斗瞄具"),
                MakeSpec("iron_part_lpvo", 3, 814, "xiyue.arsenal.part.lpvo_1_6x", 1, 1240, 2, TradeOfferCategory.Gear, "变倍战镜", "LPVO 1-6x 速瞄镜"),
                MakeSpec("iron_part_peq15", 3, 811, "xiyue.arsenal.part.peq15_laser", 1, 790, 3, TradeOfferCategory.Gear, "战术激光", "PEQ-15 红外激光盒"),
                MakeSpec("iron_plate_iii", 3, 10100, "xiyue.arsenal.plate.ceramic_iii", 1, 1020, 3, TradeOfferCategory.Gear, "三级防弹", "三级陶瓷防弹插板"),
                MakeSpec("iron_gun_scarh", 3, 403, "xiyue.arsenal.gun.scar_h", 1, 2950, 1, TradeOfferCategory.Weapons, "重型突击步枪", "SCAR-H / AR-15 突击步枪", isFirearm: true),
                MakeSpec("iron_gun_p90", 3, 402, "xiyue.arsenal.gun.p90", 1, 2380, 2, TradeOfferCategory.Weapons, "个人防卫枪", "P90 / MP5-K 冲锋枪", isFirearm: true),
                MakeSpec("iron_mag_scarh", 3, 750, "xiyue.arsenal.mag.scarh20", 1, 190, 5, TradeOfferCategory.Ammo, "重弹弹匣", "20发重型步枪弹匣"),

                // LL4
                MakeSpec("iron_part_12x", 4, 818, "xiyue.arsenal.part.sniper_12x", 1, 1880, 2, TradeOfferCategory.Gear, "远距高倍镜", "12x 精密狙击镜"),
                MakeSpec("iron_part_thermal", 4, 817, "xiyue.arsenal.part.thermal_nvg", 1, 2480, 2, TradeOfferCategory.Gear, "夜间索敌", "军用热成像瞄具"),
                MakeSpec("iron_mask_m50", 4, 1302, "xiyue.arsenal.mask.m50", 1, 1850, 2, TradeOfferCategory.Gear, "核生化防毒", "M50 军用防毒面具"),
                MakeSpec("iron_plate_iv", 4, 10950, "xiyue.arsenal.plate.ti_tungsten_iv", 1, 2150, 2, TradeOfferCategory.Gear, "四级特护", "四级钛钨核心防弹板"),
                MakeSpec("iron_gun_awm", 4, 440, "xiyue.arsenal.gun.awm", 1, 3680, 1, TradeOfferCategory.Weapons, "精密栓狙", "AWM / .300 马格南狙击", isFirearm: true),
                MakeSpec("iron_gun_m240b", 4, 421, "xiyue.arsenal.gun.m240b", 1, 5950, 1, TradeOfferCategory.Weapons, "重火力压制", "M240B / M249 通用机枪", isFirearm: true),
                MakeSpec("iron_mag_m82", 4, 770, "xiyue.arsenal.mag.m82_10", 1, 280, 4, TradeOfferCategory.Ammo, "反器材弹匣", "10发 .50 BMG 弹匣"),
                MakeSpec("iron_mag_m240b", 4, 741, "xiyue.arsenal.mag.m240b_100", 1, 460, 3, TradeOfferCategory.Ammo, "重机枪供弹", "百发重机枪弹链箱"),
            };
        }

        private static FactionTradeItemSpec[] BuildObsidianMercsCatalog()
        {
            return new[]
            {
                // LL1
                MakeSpec("merc_ammo_545", 1, 104, "xiyue.arsenal.ammo.545x39", 30, 240, 7, TradeOfferCategory.Ammo, "俄系精弹", "5.45x39 步枪弹药"),
                MakeSpec("merc_ammo_762r", 1, 104, "xiyue.arsenal.ammo.762x54r", 20, 290, 6, TradeOfferCategory.Ammo, "全威力狙弹", "7.62x54R 精确弹药"),
                MakeSpec("merc_ammo_smg", 1, 101, null, 35, 190, 7, TradeOfferCategory.Ammo, "近战冲锋", "9x19 战术弹药包"),
                MakeSpec("merc_ammo_12g", 1, 100, null, 12, 165, 6, TradeOfferCategory.Ammo, "近战破阵", "12号霰弹整盒"),
                MakeSpec("merc_med_kit", 1, 221, null, 2, 245, 5, TradeOfferCategory.Medical, "佣兵急救", "急救医疗包"),
                MakeSpec("merc_bandage", 1, 220, null, 4, 180, 6, TradeOfferCategory.Medical, "创伤绷带", "止血压缩绷带"),
                MakeSpec("merc_painkiller", 1, 222, null, 3, 140, 6, TradeOfferCategory.Medical, "阵痛维持", "军用强效止痛药"),
                MakeSpec("merc_heal_smoke", 1, 620, null, 2, 210, 5, TradeOfferCategory.Medical, "黑曜烟雾", "战地强效治疗烟雾"),

                // LL2
                MakeSpec("merc_part_okp7", 2, 811, "xiyue.arsenal.part.optic_okp7_reflex", 1, 780, 3, TradeOfferCategory.Gear, "快瞄反射", "OKP-7 俄系反射瞄具"),
                MakeSpec("merc_part_pso1", 2, 816, "xiyue.arsenal.part.optic_pso1_4x", 1, 1320, 2, TradeOfferCategory.Gear, "毛系四倍", "PSO-1 精确光学镜"),
                MakeSpec("merc_part_dtk4", 2, 807, "xiyue.arsenal.part.supp_dtk4_zenit", 1, 1380, 2, TradeOfferCategory.Gear, "俄系消音", "泽宁特 DTK-4 消音器"),
                MakeSpec("merc_part_salvo12", 2, 808, "xiyue.arsenal.part.supp_salvo12", 1, 1080, 3, TradeOfferCategory.Gear, "霰弹消音", "Salvo 12 战术消音"),
                MakeSpec("merc_part_perst4", 2, 813, "xiyue.arsenal.part.light_perst4_green", 1, 980, 3, TradeOfferCategory.Gear, "绿点激光", "Perst-4 绿色战术激光"),
                MakeSpec("merc_part_rk1", 2, 805, "xiyue.arsenal.part.grip_rk1_zenit", 1, 680, 4, TradeOfferCategory.Gear, "斜角抓握", "泽宁特 RK-1 前握把"),
                MakeSpec("merc_mag_svd", 2, 750, "xiyue.arsenal.mag.svd10", 1, 180, 5, TradeOfferCategory.Ammo, "连狙弹匣", "SVD 10发弹匣"),
                MakeSpec("merc_mag_vector", 2, 700, "xiyue.arsenal.mag.vector33", 1, 220, 5, TradeOfferCategory.Ammo, "高频扩容", "Vector 33发长匣"),

                // LL3
                MakeSpec("merc_gun_vector", 3, 408, "xiyue.arsenal.gun.vector45", 1, 2250, 1, TradeOfferCategory.Weapons, "极速冲锋", "KRISS Vector .45 冲锋枪", isFirearm: true),
                MakeSpec("merc_gun_svd", 3, 415, "xiyue.arsenal.gun.svd", 1, 3180, 1, TradeOfferCategory.Weapons, "精准射手", "SVD / VSS 精准狙击步枪", isFirearm: true),
                MakeSpec("merc_gun_an94", 3, 432, "xiyue.arsenal.gun.an94", 1, 2760, 1, TradeOfferCategory.Weapons, "两连点射", "AN-94 / MK47 突击步枪", isFirearm: true),
                MakeSpec("merc_part_vudu", 3, 817, "xiyue.arsenal.part.optic_vudu_1_10x", 1, 1650, 2, TradeOfferCategory.Gear, "十倍变焦", "Vudu 1-10x 全能瞄具"),
                MakeSpec("merc_part_hwrap", 3, 840, "xiyue.arsenal.part.supp_heavy_wrap", 1, 1480, 2, TradeOfferCategory.Gear, "重狙消音", "重型隔热包裹消音器"),
                MakeSpec("merc_cloak_ghillie", 3, 1502, "xiyue.arsenal.cloak.ghillie", 1, 1680, 2, TradeOfferCategory.Gear, "隐蔽伪装", "特种吉利伪装披风"),
                MakeSpec("merc_armor_6b43", 3, 10030, "xiyue.arsenal.armor.6b43", 1, 3120, 2, TradeOfferCategory.Gear, "重装防护", "6B43 / 特种防暴重甲"),
                MakeSpec("merc_helm_fast", 3, 1618, "xiyue.arsenal.helmet.fast", 1, 1520, 2, TradeOfferCategory.Gear, "特种轻盔", "FAST 高切战术头盔"),

                // LL4
                MakeSpec("merc_helm_gpnvg", 4, 1617, "xiyue.arsenal.helmet.gpnvg18", 1, 3550, 1, TradeOfferCategory.Gear, "四目夜视", "GPNVG-18 全景夜视头盔"),
                MakeSpec("merc_part_m203", 4, 53, "xiyue.arsenal.part.ub_m203_gl", 1, 2450, 2, TradeOfferCategory.Gear, "下挂榴弹", "M203 下挂榴弹发射器"),
                MakeSpec("merc_part_thermal", 4, 818, "xiyue.arsenal.part.thermal_nvg", 1, 2420, 2, TradeOfferCategory.Gear, "热感夜视", "战地热成像夜视镜"),
                MakeSpec("merc_gun_m4", 4, 400, "xiyue.arsenal.gun.benelli_m4", 1, 2180, 1, TradeOfferCategory.Weapons, "特种连喷", "贝纳利 M4 / M870 霰弹", isFirearm: true),
                MakeSpec("merc_mag_aa12", 4, 741, "xiyue.arsenal.mag.aa12_20", 1, 460, 3, TradeOfferCategory.Ammo, "弹鼓压制", "AA-12 20发弹鼓"),
                MakeSpec("merc_part_skel", 4, 822, "xiyue.arsenal.part.stock_skeleton_ti", 1, 980, 3, TradeOfferCategory.Gear, "轻量化托", "钛合金骨架战术枪托"),
                MakeSpec("merc_cloak_kevlar", 4, 1501, "xiyue.arsenal.cloak.kevlar_cape", 1, 1460, 2, TradeOfferCategory.Gear, "防弹斗篷", "凯夫拉防破片披风"),
                MakeSpec("merc_ammo_50bulk", 4, 106, null, 20, 1780, 3, TradeOfferCategory.Ammo, "大宗重弹", ".50 BMG 穿甲弹 20发装"),
            };
        }

        private static FactionTradeItemSpec MakeSpec(
            string offerId,
            int trustLv,
            int fallbackId,
            string arsenalGuid,
            int bundleCount,
            int basePrice,
            int maxStock,
            TradeOfferCategory category,
            string shortTag,
            string fallbackTitle,
            bool isFirearm = false)
        {
            return new FactionTradeItemSpec
            {
                OfferId = offerId,
                RequiredTrustLevel = trustLv,
                ItemId = fallbackId,
                OptionalArsenalGuid = arsenalGuid,
                BundleCount = Mathf.Max(1, bundleCount),
                BasePrice = Mathf.Max(20, basePrice),
                MaxStockPerCycle = Mathf.Max(1, maxStock),
                Category = category,
                ShortTagCn = shortTag,
                FallbackTitleCn = fallbackTitle,
                IsFirearm = isFirearm,
            };
        }

        internal static void ResetSession()
        {
            _standings.Clear();
            _loadedMapId = string.Empty;
            _madDogKillsRecorded = 0;
            _dailyTickTimer = 1.5f;
        }

        internal static void EnsureLoaded(GameController gc = null)
        {
            var inst = gc ?? GameController.instance;
            string rawMapId = inst?.gameData?.mapData?.mapId;
            if (string.IsNullOrEmpty(rawMapId)) return;
            string safeId = SanitizeMapId(rawMapId);
            if (string.IsNullOrEmpty(safeId)) return;

            if (_loadedMapId == safeId && _standings.Count > 0) return;

            _loadedMapId = safeId;
            _standings.Clear();
            _madDogKillsRecorded = 0;

            try
            {
                string path = GetTradeFilePath(safeId);
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path, Encoding.UTF8);
                    ParseStoreJson(json);
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] LoadFactionTradeState warning: " + ex.Message);
            }

            foreach (var kv in Profiles)
            {
                GetOrCreateStanding(kv.Key, inst);
            }
        }

        internal static void Tick(float dt, GameController gc, HumanCharacterController player)
        {
            if (gc == null || player == null || player.deadFlag) return;
            _dailyTickTimer -= dt;
            if (_dailyTickTimer > 0f) return;
            _dailyTickTimer = 2.5f;

            EnsureLoaded(gc);
            foreach (var kv in Profiles)
            {
                RefreshRestockAndBountiesIfNeeded(kv.Key, gc);
            }
        }

        internal static FactionTraderProfile GetProfile(NemesisFaction faction)
        {
            if (Profiles.TryGetValue(faction, out var p)) return p;
            return Profiles[NemesisFaction.IronOrder];
        }

        internal static FactionStandingData GetStanding(NemesisFaction faction, GameController gc = null)
        {
            EnsureLoaded(gc);
            return GetOrCreateStanding(faction, gc);
        }

        private static FactionStandingData GetOrCreateStanding(NemesisFaction faction, GameController gc)
        {
            if (!_standings.TryGetValue(faction, out var st))
            {
                st = new FactionStandingData();
                _standings[faction] = st;
            }
            RefreshRestockAndBountiesIfNeeded(faction, gc);
            return st;
        }

        internal static int GetTrustLevel(NemesisFaction faction, GameController gc = null)
        {
            var prof = GetProfile(faction);
            var st = GetStanding(faction, gc);
            int level = 1;
            for (int lv = 2; lv <= 4; lv++)
            {
                int idx = lv - 1;
                float reqRep = (prof.TrustRepThresholds != null && idx < prof.TrustRepThresholds.Length)
                    ? prof.TrustRepThresholds[idx]
                    : (lv * 180f);
                float reqVol = (prof.TrustVolThresholds != null && idx < prof.TrustVolThresholds.Length)
                    ? prof.TrustVolThresholds[idx]
                    : (lv * 9000f);
                if (st.Reputation >= reqRep || st.TotalVolumeCash >= reqVol)
                {
                    level = lv;
                }
            }
            return level;
        }

        internal static float GetNextLevelRepTarget(NemesisFaction faction, int currentLv)
        {
            var prof = GetProfile(faction);
            int idx = Mathf.Clamp(currentLv, 1, 3);
            return (prof.TrustRepThresholds != null && idx < prof.TrustRepThresholds.Length)
                ? prof.TrustRepThresholds[idx]
                : 650f;
        }

        internal static float GetNextLevelVolTarget(NemesisFaction faction, int currentLv)
        {
            var prof = GetProfile(faction);
            int idx = Mathf.Clamp(currentLv, 1, 3);
            return (prof.TrustVolThresholds != null && idx < prof.TrustVolThresholds.Length)
                ? prof.TrustVolThresholds[idx]
                : 42000f;
        }

        internal static float GetBuyDiscount(NemesisFaction faction, GameController gc = null)
        {
            var prof = GetProfile(faction);
            int idx = Mathf.Clamp(GetTrustLevel(faction, gc) - 1, 0, prof.BuyDiscounts.Length - 1);
            return prof.BuyDiscounts[idx];
        }

        internal static float GetSellMultiplier(NemesisFaction faction, GameController gc = null)
        {
            var prof = GetProfile(faction);
            int idx = Mathf.Clamp(GetTrustLevel(faction, gc) - 1, 0, prof.SellMultipliers.Length - 1);
            return prof.SellMultipliers[idx];
        }

        internal static bool IsFactionTradingUnlocked(NemesisFaction faction, GameController gc = null)
        {
            var prof = GetProfile(faction);
            if (!prof.RequiresIceBreak) return true;
            var st = GetStanding(faction, gc);
            return st.IceBroken;
        }

        internal static bool IsMercIceBroken(GameController gc = null)
        {
            var inst = gc ?? GameController.instance;
            if (inst == null || string.IsNullOrEmpty(inst.gameData?.mapData?.mapId)) return false;
            EnsureLoaded(inst);
            return _standings.TryGetValue(NemesisFaction.ObsidianMercs, out var st) && st.IceBroken;
        }

        internal static int GetMercIceBreakFee()
        {
            var prof = GetProfile(NemesisFaction.ObsidianMercs);
            return HasMadDogCombatProof() ? prof.IceBreakDiscountFee : prof.IceBreakBaseFee;
        }

        internal static bool HasMadDogCombatProof()
        {
            return _madDogKillsRecorded >= 1;
        }

        internal static bool HasValidIronOutpostPass(GameController gc = null)
        {
            var inst = gc ?? GameController.instance;
            if (inst == null || string.IsNullOrEmpty(inst.gameData?.mapData?.mapId)) return false;
            EnsureLoaded(inst);
            if (!_standings.TryGetValue(NemesisFaction.IronOrder, out var st)) return false;
            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(inst));
            return st.PassUntilDay >= day && NemesisFactionDiplomacy.WantedStars == 0;
        }

        internal static int GetIronPassRemainingDays(GameController gc = null)
        {
            var inst = gc ?? GameController.instance;
            if (!HasValidIronOutpostPass(inst)) return 0;
            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(inst));
            var st = GetStanding(NemesisFaction.IronOrder, inst);
            return Math.Max(0, st.PassUntilDay - day + 1);
        }

        internal static int GetDaysUntilNextRestock(NemesisFaction faction, GameController gc = null)
        {
            var inst = gc ?? GameController.instance;
            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(inst));
            var st = GetStanding(faction, inst);
            int nextDay = st.LastRestockDay + 2;
            return Math.Max(1, nextDay - day);
        }

        internal static int GetOfferResolvedItemId(FactionTradeItemSpec spec, ItemManager im)
        {
            if (spec == null || im == null) return -1;
            int resolved = -1;
            if (!string.IsNullOrEmpty(spec.OptionalArsenalGuid))
            {
                int dynId = NemesisCatalog.ResolveRuntimeIdByGuid(spec.OptionalArsenalGuid, im);
                if (dynId >= 0)
                {
                    var dynAttr = im.FindItemAttrById(dynId);
                    if (dynAttr != null && !dynAttr.hiddenItem && !BlockedStoryOrTestItemIds.Contains(dynId))
                    {
                        resolved = dynId;
                    }
                }
            }
            if (resolved < 0 && spec.ItemId > 0 && !BlockedStoryOrTestItemIds.Contains(spec.ItemId))
            {
                var fbAttr = im.FindItemAttrById(spec.ItemId);
                if (fbAttr != null && !fbAttr.hiddenItem)
                {
                    resolved = spec.ItemId;
                }
            }
            return resolved;
        }

        internal static int ComputeSpecBasePrice(FactionTradeItemSpec spec, ItemAttr attr)
        {
            if (spec == null) return 100;
            float attrRaw = (attr != null && attr.itemPrice > 0.1f) ? attr.itemPrice : 10f;
            int floorByAttr = Mathf.CeilToInt((attrRaw * Math.Max(1, spec.BundleCount) * 1.25f) / 10f) * 10;
            return Mathf.Max(spec.BasePrice, floorByAttr);
        }

        internal static List<ResolvedOfferView> GetResolvedOffers(NemesisFaction faction, GameController gc = null)
        {
            var list = new List<ResolvedOfferView>(32);
            var im = ItemManager.instance;
            if (im == null) return list;

            var prof = GetProfile(faction);
            var st = GetStanding(faction, gc);
            int trustLv = GetTrustLevel(faction, gc);
            float buyDisc = GetBuyDiscount(faction, gc);

            if (prof.Catalog == null) return list;
            for (int i = 0; i < prof.Catalog.Length; i++)
            {
                var sp = prof.Catalog[i];
                if (sp == null) continue;
                int itemId = GetOfferResolvedItemId(sp, im);
                if (itemId <= 0) continue;
                var attr = im.FindItemAttrById(itemId);
                if (attr == null || attr.hiddenItem) continue;

                int baseP = ComputeSpecBasePrice(sp, attr);
                int effP = Mathf.Max(10, Mathf.RoundToInt(baseP * buyDisc));
                int minLl4UnitBuy = Mathf.Max(4, Mathf.FloorToInt((baseP * 0.80f) / Math.Max(1, sp.BundleCount)));
                int stock = st.StockLeft.TryGetValue(sp.OfferId, out int rem) ? rem : sp.MaxStockPerCycle;
                string itemName = !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : sp.FallbackTitleCn;

                list.Add(new ResolvedOfferView
                {
                    Spec = sp,
                    ResolvedItemId = itemId,
                    DisplayName = itemName,
                    Attr = attr,
                    StockLeft = Math.Max(0, stock),
                    BasePrice = baseP,
                    EffectivePrice = effP,
                    UnitBuyPriceFloor = minLl4UnitBuy,
                    Unlocked = trustLv >= sp.RequiredTrustLevel,
                });
            }
            return list;
        }

        internal static bool TryBuyOffer(
            NemesisFaction faction,
            string offerId,
            int quantity,
            out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var im = ItemManager.instance;
            if (gc == null || player == null || player.characterData == null || im == null)
            {
                message = "当前角色状态不可交易。";
                return false;
            }

            if (faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "铁幕通缉生效中！军官拒绝供货，请先在【战术服务】消星或潜伏消星。";
                return false;
            }

            if (!IsFactionTradingUnlocked(faction, gc))
            {
                message = "黑曜雇佣兵团尚未破冰！请先在顶部支付暗号定金打通信任。";
                return false;
            }

            var offers = GetResolvedOffers(faction, gc);
            ResolvedOfferView target = null;
            for (int i = 0; i < offers.Count; i++)
            {
                if (offers[i].Spec.OfferId == offerId)
                {
                    target = offers[i];
                    break;
                }
            }
            if (target == null)
            {
                message = "该货物已下架或暂未解析成功。";
                return false;
            }
            if (!target.Unlocked)
            {
                message = $"需要{GetProfile(faction).DisplayName}信任等级达到 LL{target.Spec.RequiredTrustLevel} 才可购买。";
                return false;
            }
            if (target.StockLeft <= 0)
            {
                message = $"[{target.DisplayName}] 本轮配额已售罄，请等待 {GetDaysUntilNextRestock(faction, gc)} 天后补货。";
                return false;
            }

            int buyQty = Mathf.Clamp(quantity, 1, target.StockLeft);
            int totalCost = target.EffectivePrice * buyQty;
            var cd = player.characterData;
            if (cd.currency < totalCost - 0.01f)
            {
                message = $"现金不足！购买 {buyQty} 份需 ${totalCost}，当前仅有 ${Mathf.FloorToInt(cd.currency)}。";
                return false;
            }

            if (!TryChargePlayerCash(cd, totalCost))
            {
                message = "现金扣除失败，请确认随身钞票余额。";
                return false;
            }

            int totalUnits = buyQty * target.Spec.BundleCount;
            int deliveredCount = DeliverPurchasedUnits(gc, im, target.ResolvedItemId, totalUnits);
            if (deliveredCount <= 0)
            {
                cd.currency += totalCost;
                message = "生成交易物资失败，已全额退还现金。";
                return false;
            }

            var st = GetStanding(faction, gc);
            st.StockLeft[target.Spec.OfferId] = Math.Max(0, target.StockLeft - buyQty);
            int oldLv = GetTrustLevel(faction, gc);
            st.TotalVolumeCash += totalCost;
            float repGain = Mathf.Clamp(totalCost / 260f, 1.5f, 35f);
            st.Reputation += repGain;
            int newLv = GetTrustLevel(faction, gc);

            SaveState();
            PlayTradeUiClip(isUpgrade: newLv > oldLv, isRepair: false);

            string lvUpNote = newLv > oldLv ? $" | ★ 信任等级晋升至 LL{newLv}！" : string.Empty;
            message = $"已购入 {target.DisplayName} ×{totalUnits}（共 ${totalCost}，声望 +{repGain:F0}）{lvUpNote}";
            return true;
        }

        private static int DeliverPurchasedUnits(GameController gc, ItemManager im, int itemId, int totalUnits)
        {
            var attr = im.FindItemAttrById(itemId);
            if (attr == null) return 0;

            int maxStack = Math.Max(1, attr.stackNumber);
            int remaining = Math.Max(1, totalUnits);
            int delivered = 0;

            while (remaining > 0)
            {
                int batch = Mathf.Min(remaining, maxStack);
                var item = NemesisFactionAndGear.CreateFullItem(im, itemId, batch);
                if (item == null) break;

                if (attr.itemType == ItemType.Magazine)
                {
                    var fullMag = NemesisFactionAndGear.BuildFullMagazine(im, itemId);
                    if (fullMag != null) item = fullMag;
                }

                try
                {
                    gc.AddItemToPlayer(item, true);
                    delivered += batch;
                }
                catch
                {
                    break;
                }
                remaining -= batch;
            }
            return delivered;
        }

        internal static List<SellableEntry> CollectSellablePlayerItems(NemesisFaction faction, GameController gc = null)
        {
            var result = new List<SellableEntry>(48);
            var inst = gc ?? GameController.instance;
            var player = inst != null ? inst.playerCharacter : null;
            var im = ItemManager.instance;
            if (player == null || player.characterData == null || im == null) return result;

            var cd = player.characterData;
            var equippedPtrs = CollectEquippedItemPointers(cd.characterEquipmentData);
            var st = GetStanding(faction, inst);
            var prof = GetProfile(faction);
            float sellMult = GetSellMultiplier(faction, inst);

            // Build anti-arbitrage ceiling map from this faction's own catalog
            var capUnitPriceByItemId = new Dictionary<int, int>();
            var offers = GetResolvedOffers(faction, inst);
            for (int i = 0; i < offers.Count; i++)
            {
                var ov = offers[i];
                int cap = Mathf.Max(2, Mathf.FloorToInt(ov.UnitBuyPriceFloor * 0.78f));
                if (!capUnitPriceByItemId.TryGetValue(ov.ResolvedItemId, out int cur) || cap < cur)
                {
                    capUnitPriceByItemId[ov.ResolvedItemId] = cap;
                }
            }

            var invList = new List<InventoryData>(8);
            var seenInvs = new HashSet<IntPtr>();
            try
            {
                var carried = cd.GetCarriedInventoryList();
                if (carried != null)
                {
                    for (int i = 0; i < carried.Count; i++)
                    {
                        var inv = carried[i];
                        if (inv != null && seenInvs.Add(inv.Pointer)) invList.Add(inv);
                    }
                }
            }
            catch { }

            if (cd.inventoryData != null && seenInvs.Add(cd.inventoryData.Pointer))
                invList.Add(cd.inventoryData);

            var seenItems = new HashSet<IntPtr>();
            for (int v = 0; v < invList.Count; v++)
            {
                var inv = invList[v];
                if (inv == null || inv.itemList == null) continue;
                for (int i = 0; i < inv.itemList.Count; i++)
                {
                    var item = inv.itemList[i];
                    if (item == null || item.itemId <= 0) continue;
                    IntPtr iPtr = item.Pointer;
                    if (iPtr == IntPtr.Zero || !seenItems.Add(iPtr)) continue;
                    if (equippedPtrs.Contains(iPtr)) continue;
                    if (BlockedStoryOrTestItemIds.Contains(item.itemId)) continue;

                    // Protect nested bags/containers that still hold player items
                    if (item.inventoryData != null && item.inventoryData.itemList != null && item.inventoryData.itemList.Count > 0)
                        continue;

                    var attr = im.FindItemAttrById(item.itemId);
                    if (attr == null || attr.hiddenItem) continue;

                    int count = attr.stackNumber > 1 ? Math.Max(1, Mathf.RoundToInt(item.itemNumberFloat)) : 1;
                    float rawUnit = 0f;
                    try { rawUnit = item.GetItemPrice(attr); } catch { rawUnit = 0f; }
                    if (rawUnit <= 0.1f) rawUnit = attr.itemPrice;
                    if (rawUnit <= 0.1f) rawUnit = 8f;

                    int typeVal = (int)attr.itemType;
                    bool isHot = st.HotSellCategories.Contains(typeVal);
                    bool isPreferred = false;
                    if (prof.PreferredSellTypes != null)
                    {
                        for (int k = 0; k < prof.PreferredSellTypes.Length; k++)
                        {
                            if (prof.PreferredSellTypes[k] == typeVal) { isPreferred = true; break; }
                        }
                    }

                    float bonus = isHot ? 1.55f : (isPreferred ? 1.12f : 1.00f);
                    int unitSell = Mathf.Max(4, Mathf.RoundToInt(rawUnit * sellMult * bonus));

                    if (capUnitPriceByItemId.TryGetValue(item.itemId, out int unitCap))
                    {
                        unitSell = Math.Min(unitSell, unitCap);
                    }

                    int totalSell = Math.Max(4, unitSell * count);
                    string name = !string.IsNullOrEmpty(attr.ItemName) ? attr.ItemName : ("物品#" + item.itemId);

                    result.Add(new SellableEntry
                    {
                        Item = item,
                        ItemPtr = iPtr,
                        SourceInventory = inv,
                        ItemId = item.itemId,
                        DisplayName = name,
                        Count = count,
                        UnitPrice = unitSell,
                        TotalPrice = totalSell,
                        ItemTypeValue = typeVal,
                        TypeLabel = GetItemTypeShortCn(attr.itemType),
                        IsHotDemand = isHot,
                    });
                }
            }

            result.Sort((a, b) =>
            {
                int hotCmp = b.IsHotDemand.CompareTo(a.IsHotDemand);
                if (hotCmp != 0) return hotCmp;
                return b.TotalPrice.CompareTo(a.TotalPrice);
            });
            return result;
        }

        private static HashSet<IntPtr> CollectEquippedItemPointers(CharacterEquipmentData eq)
        {
            var set = new HashSet<IntPtr>();
            if (eq == null) return set;

            void Add(ItemData it)
            {
                if (it != null && it.Pointer != IntPtr.Zero) set.Add(it.Pointer);
            }

            Add(eq.hatItemData);
            Add(eq.headDecorationItemData);
            Add(eq.faceMaskItemData);
            Add(eq.torseItemData);
            Add(eq.legItemData);
            Add(eq.feetItemData);
            Add(eq.cloakItemData);
            Add(eq.backpackItemData);
            Add(eq.exoskeletonItemData);
            Add(eq.shieldItemData);
            Add(eq.lightingToolItemData);
            Add(eq.specialEquipmentItemData);
            Add(eq.throwableItemData);
            Add(eq.thrusterItemData);
            Add(eq.currentWeaponItemData);

            if (eq.torseItemList != null)
                for (int i = 0; i < eq.torseItemList.Count; i++) Add(eq.torseItemList[i]);
            if (eq.legItemList != null)
                for (int i = 0; i < eq.legItemList.Count; i++) Add(eq.legItemList[i]);
            if (eq.weaponItemDataAry != null)
                for (int i = 0; i < eq.weaponItemDataAry.Length; i++) Add(eq.weaponItemDataAry[i]);
            if (eq.handheldDeviceItemDataAry != null)
                for (int i = 0; i < eq.handheldDeviceItemDataAry.Length; i++) Add(eq.handheldDeviceItemDataAry[i]);

            return set;
        }

        internal static bool TrySellItem(NemesisFaction faction, SellableEntry entry, out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null || entry == null || entry.Item == null || entry.SourceInventory == null)
            {
                message = "该物品已不存在或无法出售。";
                return false;
            }
            if (faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "通缉生效中，钢铁秩序军官拒收任何物资！";
                return false;
            }
            if (!IsFactionTradingUnlocked(faction, gc))
            {
                message = "请先在顶部向黑曜雇佣兵递交暗号定金破冰后再收购战利品！";
                return false;
            }

            if (!RemoveItemFromInventoryExact(entry.SourceInventory, entry.Item))
            {
                message = "物品已移动，请重新刷新列表后再售。";
                return false;
            }

            var cd = player.characterData;
            cd.currency += entry.TotalPrice;
            try { entry.SourceInventory.SetOccupyDataDirty(); } catch { }
            try { entry.SourceInventory.RefreshTotalItemWeight(); } catch { }

            var st = GetStanding(faction, gc);
            int oldLv = GetTrustLevel(faction, gc);
            st.TotalVolumeCash += entry.TotalPrice;
            float repGain = Mathf.Clamp(entry.TotalPrice / 340f, 1f, 22f);
            st.Reputation += repGain;
            int newLv = GetTrustLevel(faction, gc);

            SaveState();
            PlayTradeUiClip(isUpgrade: newLv > oldLv, isRepair: false);

            string lvNote = newLv > oldLv ? $" | ★ 信任升至 LL{newLv}！" : string.Empty;
            message = $"已售出 {entry.DisplayName} ×{entry.Count}，获得 +${entry.TotalPrice}（声望 +{repGain:F0}）{lvNote}";
            return true;
        }

        internal static bool TrySellAllMisc(NemesisFaction faction, bool onlyHot, out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            if (faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "通缉生效中，军官拒绝收货！";
                return false;
            }
            if (!IsFactionTradingUnlocked(faction, gc))
            {
                message = "黑曜尚未破冰，请先支付破冰定金！";
                return false;
            }

            var entries = CollectSellablePlayerItems(faction, gc);
            int soldItems = 0;
            int totalCash = 0;
            var touchedInvs = new HashSet<InventoryData>();

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (e == null || e.Item == null || e.SourceInventory == null) continue;
                if (onlyHot && !e.IsHotDemand) continue;
                // Skip firearms & armor/gear during bulk sell so players never lose valuable weapons by accident
                if (!onlyHot && (e.ItemTypeValue == (int)ItemType.RangedWeapon ||
                                 e.ItemTypeValue == (int)ItemType.MeleeWeapon ||
                                 e.ItemTypeValue == (int)ItemType.Clothing ||
                                 e.ItemTypeValue == (int)ItemType.Backpack ||
                                 e.ItemTypeValue == (int)ItemType.GunPart))
                {
                    continue;
                }
                if (RemoveItemFromInventoryExact(e.SourceInventory, e.Item))
                {
                    touchedInvs.Add(e.SourceInventory);
                    soldItems++;
                    totalCash += e.TotalPrice;
                }
            }

            if (soldItems == 0)
            {
                message = onlyHot ? "背包中暂无可批量出售的今日高价急收物品。" : "背包中暂无常规非武器杂物可一键清理（武器与防具配件需手动逐个确认售出）。";
                return false;
            }

            foreach (var inv in touchedInvs)
            {
                try { inv.SetOccupyDataDirty(); } catch { }
                try { inv.RefreshTotalItemWeight(); } catch { }
            }

            player.characterData.currency += totalCash;
            var st = GetStanding(faction, gc);
            int oldLv = GetTrustLevel(faction, gc);
            st.TotalVolumeCash += totalCash;
            float repGain = Mathf.Clamp(totalCash / 320f, 2f, 45f);
            st.Reputation += repGain;
            int newLv = GetTrustLevel(faction, gc);

            SaveState();
            PlayTradeUiClip(isUpgrade: newLv > oldLv, isRepair: false);

            string lvNote = newLv > oldLv ? $" | ★ 信任升至 LL{newLv}！" : string.Empty;
            message = $"批量回收 {soldItems} 件物资，合计入账 +${totalCash}（声望 +{repGain:F0}）{lvNote}";
            return true;
        }

        private static bool RemoveItemFromInventoryExact(InventoryData inv, ItemData target)
        {
            if (inv == null || inv.itemList == null || target == null) return false;
            IntPtr tPtr = target.Pointer;
            bool found = false;
            for (int i = 0; i < inv.itemList.Count; i++)
            {
                var it = inv.itemList[i];
                if (it != null && it.Pointer == tPtr)
                {
                    found = true;
                    break;
                }
            }
            if (!found) return false;
            try
            {
                return inv.RemoveItem(target, true);
            }
            catch
            {
                return false;
            }
        }

        internal static void NotifyKill(BountyKillCategory cat)
        {
            var gc = GameController.instance;
            if (gc == null || string.IsNullOrEmpty(gc.gameData?.mapData?.mapId)) return;
            EnsureLoaded(gc);

            bool dirty = false;
            if (cat == BountyKillCategory.MadDogSpecific)
            {
                _madDogKillsRecorded++;
                dirty = true;
            }

            foreach (var kv in _standings)
            {
                var st = kv.Value;
                if (st == null || st.Bounties == null) continue;
                for (int i = 0; i < st.Bounties.Count; i++)
                {
                    var b = st.Bounties[i];
                    if (b == null || b.Completed || b.Claimed) continue;

                    bool match =
                        (cat == BountyKillCategory.Zombie && b.Kind == FactionBountyKind.KillZombies) ||
                        ((cat == BountyKillCategory.BanditOrRaider || cat == BountyKillCategory.MadDogSpecific) &&
                         b.Kind == FactionBountyKind.KillBanditsOrRaiders) ||
                        (cat == BountyKillCategory.BiotechMutant && b.Kind == FactionBountyKind.KillBiotechMutants);
                    if (!match) continue;

                    b.Progress = Mathf.Min(b.TargetCount, b.Progress + 1);
                    dirty = true;
                    if (b.Progress >= b.TargetCount)
                    {
                        b.Completed = true;
                        string facName = GetProfile(kv.Key).DisplayName;
                        NemesisManager.ShowAlertToast(
                            $"【派系悬赏完成】{facName} 委托 [{b.TitleCn}] 已达标，可在交易大厅领取 ${b.CashReward} + {b.RepReward:F0} 声望！",
                            false);
                    }
                }
            }

            if (dirty) SaveState();
        }

        internal static bool TryClaimOrDeliverBounty(
            NemesisFaction faction,
            string bountyId,
            out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            if (faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "通缉生效中，暂无法交付或领取钢铁秩序悬赏！";
                return false;
            }
            if (!IsFactionTradingUnlocked(faction, gc))
            {
                message = "请先向黑曜雇佣兵破冰，方可结算黑曜悬赏订单！";
                return false;
            }

            var st = GetStanding(faction, gc);
            FactionBountyState b = null;
            for (int i = 0; i < st.Bounties.Count; i++)
            {
                if (st.Bounties[i] != null && st.Bounties[i].BountyId == bountyId)
                {
                    b = st.Bounties[i];
                    break;
                }
            }
            if (b == null)
            {
                message = "未找到对应悬赏委托。";
                return false;
            }
            if (b.Claimed)
            {
                message = "该委托奖励已领取，请明日或刷新后接取新单。";
                return false;
            }

            var cd = player.characterData;
            if (b.Kind == FactionBountyKind.DeliverItem)
            {
                float have = 0f;
                try { have = cd.GetCarriedTotalItemNumberByID(b.TargetItemId); } catch { have = 0f; }
                if (have + 0.01f < b.TargetCount)
                {
                    message = $"身上物资不足：还需携带 ×{b.TargetCount}（当前拥有 {Mathf.FloorToInt(have)}）。";
                    return false;
                }
                try { cd.RemoveItemsFromCarried(b.TargetItemId, b.TargetCount); }
                catch
                {
                    message = "上交物资扣除失败，请确认物品在携带背包内。";
                    return false;
                }
                b.Progress = b.TargetCount;
                b.Completed = true;
            }
            else if (!b.Completed && b.Progress < b.TargetCount)
            {
                message = $"任务尚未完成（进度 {b.Progress}/{b.TargetCount}）。";
                return false;
            }

            b.Claimed = true;
            cd.currency += b.CashReward;
            int oldLv = GetTrustLevel(faction, gc);
            st.Reputation += b.RepReward;
            st.TotalVolumeCash += b.CashReward;
            int newLv = GetTrustLevel(faction, gc);

            SaveState();
            PlayTradeUiClip(isUpgrade: newLv > oldLv, isRepair: false);

            string lvNote = newLv > oldLv ? $" | ★ 信任升至 LL{newLv}！" : string.Empty;
            message = $"悬赏 [{b.TitleCn}] 结算成功：+${b.CashReward}，声望 +{b.RepReward:F0}{lvNote}";
            return true;
        }

        internal static bool TryRerollBounties(NemesisFaction faction, out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            var cd = player.characterData;
            if (cd.currency < BOUNTY_REROLL_COST)
            {
                message = $"刷新悬赏需要 ${BOUNTY_REROLL_COST} 调令费。";
                return false;
            }
            if (!TryChargePlayerCash(cd, BOUNTY_REROLL_COST))
            {
                message = "扣款失败。";
                return false;
            }

            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(gc));
            var st = GetStanding(faction, gc);
            st.StockSeed += 137;
            GenerateBountiesForDay(faction, st, day, preserveClaimed: false);
            SaveState();
            PlayTradeUiClip(isUpgrade: false, isRepair: false);
            message = $"已花费 ${BOUNTY_REROLL_COST} 刷新今日{GetProfile(faction).DisplayName} 3 条委托！";
            return true;
        }

        internal static bool TryBreakMercIce(out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }

            var st = GetStanding(NemesisFaction.ObsidianMercs, gc);
            if (st.IceBroken)
            {
                message = "黑曜雇佣兵团已对你长期破冰开放。";
                return true;
            }

            int fee = GetMercIceBreakFee();
            var cd = player.characterData;
            if (cd.currency < fee)
            {
                message = $"定金不足！需支付 ${fee} 暗号定金（若野外击毙疯狗匪徒过，定金立减至 $1,200）。";
                return false;
            }
            if (!TryChargePlayerCash(cd, fee))
            {
                message = "现金扣除失败。";
                return false;
            }

            st.IceBroken = true;
            st.Reputation = Mathf.Max(st.Reputation, 45f);
            st.TotalVolumeCash += fee;
            SaveState();
            NemesisFactionDiplomacy.CalmAllMercsAfterIceBreak(player);
            PlayTradeUiClip(isUpgrade: true, isRepair: false);
            message = $"已递出暗号并交付 ${fee} 定金！黑曜雇佣兵全图解除对峙警戒，军火与情报服务全面开放！";
            return true;
        }

        internal static void ComputeEquipmentRepairSummary(
            HumanCharacterController player,
            NemesisFaction faction,
            out int damagedCount,
            out int totalCost)
        {
            damagedCount = 0;
            totalCost = 0;
            if (player == null || player.characterData == null || player.characterData.characterEquipmentData == null) return;

            var items = GatherEquippedItemsUnique(player.characterData.characterEquipmentData);
            float disc = GetBuyDiscount(faction);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it == null || it.durability >= 99.5f) continue;
                damagedCount++;
                float missing = Mathf.Clamp(100f - it.durability, 1f, 100f);
                totalCost += Mathf.Max(25, Mathf.RoundToInt(missing * 4.5f * disc));
            }
        }

        internal static bool TryRepairAllEquipment(NemesisFaction faction, out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null || player.characterData.characterEquipmentData == null)
            {
                message = "当前无法读取全身装备状态。";
                return false;
            }
            if (faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "通缉中无法使用钢铁秩序整备工坊！";
                return false;
            }
            if (!IsFactionTradingUnlocked(faction, gc))
            {
                message = "请先向黑曜雇佣兵破冰！";
                return false;
            }

            ComputeEquipmentRepairSummary(player, faction, out int damagedCount, out int totalCost);
            if (damagedCount == 0)
            {
                message = "你身上的武器、护甲与装备均接近满耐久，无需整修。";
                return false;
            }
            var cd = player.characterData;
            if (cd.currency < totalCost)
            {
                message = $"维修费不足：整修 {damagedCount} 件装备共需 ${totalCost}。";
                return false;
            }
            if (!TryChargePlayerCash(cd, totalCost))
            {
                message = "维修费用扣除失败。";
                return false;
            }

            float maxDur = InventoryData.MAX_ITEM_DURABILITY > 1f ? InventoryData.MAX_ITEM_DURABILITY : 100f;
            var items = GatherEquippedItemsUnique(cd.characterEquipmentData);
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && items[i].durability < maxDur)
                {
                    items[i].durability = maxDur;
                }
            }

            var st = GetStanding(faction, gc);
            st.TotalVolumeCash += totalCost;
            st.Reputation += Mathf.Clamp(totalCost / 400f, 1f, 12f);
            SaveState();
            PlayTradeUiClip(isUpgrade: false, isRepair: true);
            message = $"军械整备完毕：已精修身上 {damagedCount} 件破损装备至满耐久（-${totalCost}）。";
            return true;
        }

        private static List<ItemData> GatherEquippedItemsUnique(CharacterEquipmentData eq)
        {
            var list = new List<ItemData>(16);
            var seen = new HashSet<IntPtr>();
            void Add(ItemData it)
            {
                if (it == null || it.itemId <= 0 || it.Pointer == IntPtr.Zero || !seen.Add(it.Pointer)) return;
                list.Add(it);
            }

            Add(eq.hatItemData);
            Add(eq.faceMaskItemData);
            Add(eq.torseItemData);
            Add(eq.legItemData);
            Add(eq.feetItemData);
            Add(eq.cloakItemData);
            Add(eq.backpackItemData);
            Add(eq.exoskeletonItemData);
            Add(eq.shieldItemData);
            Add(eq.currentWeaponItemData);

            if (eq.torseItemList != null)
                for (int i = 0; i < eq.torseItemList.Count; i++) Add(eq.torseItemList[i]);
            if (eq.legItemList != null)
                for (int i = 0; i < eq.legItemList.Count; i++) Add(eq.legItemList[i]);
            if (eq.weaponItemDataAry != null)
                for (int i = 0; i < eq.weaponItemDataAry.Length; i++) Add(eq.weaponItemDataAry[i]);

            return list;
        }

        internal static int GetWantedBailCost(int stars)
        {
            switch (stars)
            {
                case 1: return 1500;
                case 2: return 3800;
                case 3: return 8500;
                default: return 0;
            }
        }

        internal static bool TryPayIronWantedBail(out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            int stars = NemesisFactionDiplomacy.WantedStars;
            if (stars <= 0)
            {
                message = "你当前未被钢铁秩序通缉。";
                return false;
            }
            if (stars >= 4 || NemesisBossDirector.IsEncounterActive)
            {
                message = "4★~5★ 重罪或 BOSS 决战期间铁幕拒收保释金，只能脱离追缉躲藏消星！";
                return false;
            }
            int cost = GetWantedBailCost(stars);
            var cd = player.characterData;
            if (cd.currency < cost)
            {
                message = $"交保撤缉需 ${cost}（当前 ${Mathf.FloorToInt(cd.currency)}）。";
                return false;
            }
            if (!TryChargePlayerCash(cd, cost))
            {
                message = "扣款失败。";
                return false;
            }

            var st = GetStanding(NemesisFaction.IronOrder, gc);
            float repPenalty = stars * 15f;
            st.Reputation = Mathf.Max(0f, st.Reputation - repPenalty);
            SaveState();

            NemesisFactionDiplomacy.ClearWantedStars(silent: false);
            PlayTradeUiClip(isUpgrade: false, isRepair: false);
            message = $"已缴纳 ${cost} 执法和解金（声望 -{repPenalty:F0}），{stars}★ 铁幕通缉令已撤销！";
            return true;
        }

        internal static bool TryBuyIronOutpostPass(out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            if (NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "通缉生效中无法签发外围哨所通行证！";
                return false;
            }
            if (GetTrustLevel(NemesisFaction.IronOrder, gc) < 2)
            {
                message = "需要钢铁秩序信任等级达到 LL2 方可办理哨所外围通行证。";
                return false;
            }
            var cd = player.characterData;
            if (cd.currency < IRON_PASS_COST)
            {
                message = $"办理 3 天期外围哨所通行证需 ${IRON_PASS_COST}。";
                return false;
            }
            if (!TryChargePlayerCash(cd, IRON_PASS_COST))
            {
                message = "扣款失败。";
                return false;
            }

            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(gc));
            var st = GetStanding(NemesisFaction.IronOrder, gc);
            int startDay = st.PassUntilDay >= day ? st.PassUntilDay + 1 : day;
            st.PassUntilDay = startDay + IRON_PASS_DURATION_DAYS - 1;
            st.TotalVolumeCash += IRON_PASS_COST;
            st.Reputation += 15f;
            SaveState();
            PlayTradeUiClip(isUpgrade: true, isRepair: false);

            int remDays = Math.Max(1, st.PassUntilDay - day + 1);
            message = $"已签发一岛哨所外围通行证（总有效期 {remDays} 天，哨所巡逻暴露骤降 75%，禁止动用暴力/入侵二岛总司令部）。";
            return true;
        }

        internal static bool TryCallFactionEscort(NemesisFaction faction, out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var mgr = NemesisManager.Instance;
            if (gc == null || player == null || player.characterData == null || mgr == null)
            {
                message = "当前无法调度战术护航小队。";
                return false;
            }
            if (faction == NemesisFaction.IronOrder && NemesisFactionDiplomacy.WantedStars > 0)
            {
                message = "通缉状态下钢铁秩序不会派遣协防小队！";
                return false;
            }
            if (!IsFactionTradingUnlocked(faction, gc))
            {
                message = "请先对黑曜雇佣兵完成破冰！";
                return false;
            }

            int reqLv = faction == NemesisFaction.IronOrder ? 3 : 2;
            int cost = faction == NemesisFaction.IronOrder ? IRON_ESCORT_COST : MERC_ESCORT_COST;
            float duration = faction == NemesisFaction.IronOrder ? 180f : 240f;
            string[] roles = faction == NemesisFaction.IronOrder
                ? new[] { "iron_commando", "iron_shield_trooper", "iron_sniper" }
                : new[] { "merc_assaulter", "merc_marksman", "merc_medic" };

            int curLv = GetTrustLevel(faction, gc);
            if (curLv < reqLv)
            {
                message = $"需要达到 LL{reqLv} 方可呼叫该派系战术护航小队。";
                return false;
            }

            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(gc));
            var st = GetStanding(faction, gc);
            if (st.LastEscortDay >= day)
            {
                message = "今天已经呼叫过该派系的护航支援了，请明日再来调度。";
                return false;
            }

            var cd = player.characterData;
            if (cd.currency < cost)
            {
                message = $"派遣 3 人精锐护航小队需支付 ${cost} 雇佣费。";
                return false;
            }

            Vector2 pPos = (player.isDriving && player.drivingVehicle != null)
                ? (Vector2)player.drivingVehicle.transform.position
                : (Vector2)player.transform.position;
            Vector2 sp = NemesisFactionDiplomacy.FindSafeSpawnPosNearPlayerPublic(gc, pPos, 6.5f, 11.5f, out bool found);
            if (!found) sp = pPos + new Vector2(5.5f, 2.5f);

            int spawned = mgr.SpawnCustomRoleSquadAtWorldPos(faction, roles, sp, out var squad, alertTarget: null);
            if (spawned <= 0 || squad == null)
            {
                message = "附近地形狭窄，护航小队暂时无法空降着陆。";
                return false;
            }

            if (!TryChargePlayerCash(cd, cost))
            {
                message = "扣款失败。";
                return false;
            }

            squad.IsPlayerEscort = true;
            squad.EscortExpireTime = Time.time + duration;
            squad.EscortLabel = faction == NemesisFaction.IronOrder ? "钢铁维和护航组" : "黑曜签约保镖组";
            for (int i = 0; i < squad.Members.Count; i++)
            {
                var hu = squad.Members[i];
                if (hu == null) continue;
                if (faction == NemesisFaction.IronOrder) hu.CalmDownIronOrderTowardPlayer(player);
            }

            st.LastEscortDay = day;
            st.TotalVolumeCash += cost;
            st.Reputation += 20f;
            SaveState();
            PlayTradeUiClip(isUpgrade: true, isRepair: false);

            NemesisSquadDirector.TrySquadBubble(squad, pPos, "雇主，护航小组已就位！", 3.4f, 4f, urgent: true);
            message = $"已调度 {spawned} 人 [{squad.EscortLabel}] 伴随清剿掩护 {Mathf.RoundToInt(duration)} 秒（-${cost}）。";
            return true;
        }

        internal static string GetIronIntelSummaryText()
        {
            var sb = new StringBuilder();
            if (NemesisIronCitadel.CurrentSites == null || NemesisIronCitadel.CurrentSites.Count == 0)
            {
                sb.Append("【黑曜线报】当前地图暂无记录的钢铁秩序哨所，但二岛总司令部配电房总闸仍是破盾核心弱点。");
                return sb.ToString();
            }

            int shown = 0;
            for (int i = 0; i < NemesisIronCitadel.CurrentSites.Count; i++)
            {
                var s = NemesisIronCitadel.CurrentSites[i];
                if (s == null || s.AbortedByPlayerBase) continue;
                string islandTag = s.IsSecondIsland ? "二岛" : "一岛";
                string scaleTag = s.Kind == CitadelSiteKind.CitadelHq2x2 ? "2×2总司令部" : "1×1前哨";
                sb.Append($"• {islandTag}{scaleTag} [{s.DisplayName}] 区块({s.OriginChunk.x},{s.OriginChunk.y})");
                if (shown < NemesisIronCitadel.CurrentSites.Count - 1) sb.Append("  ");
                shown++;
                if (shown >= 4) break;
            }
            sb.Append("\n战术要领：摧毁或潜入切断西侧配电房总闸可直接削碎总司令 60% 能源护盾并熄灭探照灯！");
            return sb.ToString();
        }

        internal static bool TryBuyObsidianIronIntel(out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            var st = GetStanding(NemesisFaction.ObsidianMercs, gc);
            if (!st.IceBroken)
            {
                message = "请先对黑曜破冰，再交易绝密情报！";
                return false;
            }
            if (st.UnlockedIntelIds.Contains(INTEL_IRON_CITADELS))
            {
                message = GetIronIntelSummaryText();
                return true;
            }
            if (player.characterData.currency < MERC_IRON_INTEL_COST)
            {
                message = $"购买钢铁秩序防区布防图需 ${MERC_IRON_INTEL_COST}。";
                return false;
            }
            if (!TryChargePlayerCash(player.characterData, MERC_IRON_INTEL_COST))
            {
                message = "扣款失败。";
                return false;
            }

            st.UnlockedIntelIds.Add(INTEL_IRON_CITADELS);
            st.TotalVolumeCash += MERC_IRON_INTEL_COST;
            st.Reputation += 22f;
            SaveState();
            PlayTradeUiClip(isUpgrade: true, isRepair: false);

            string summary = GetIronIntelSummaryText();
            NemesisManager.ShowAlertToast("【黑曜军事情报已解锁】已收录一/二岛钢铁秩序基地精确区块坐标与弱点解析！", false);
            message = summary;
            return true;
        }

        internal static bool TryBuyObsidianMadDogLead(out string message)
        {
            message = string.Empty;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            if (gc == null || player == null || player.characterData == null)
            {
                message = "角色状态不可用。";
                return false;
            }
            var st = GetStanding(NemesisFaction.ObsidianMercs, gc);
            if (!st.IceBroken)
            {
                message = "请先对黑曜破冰，再购买地下黑市通道暗号！";
                return false;
            }
            if (st.UnlockedIntelIds.Contains(INTEL_MADDOG_AUCTION_CODE))
            {
                message = "黑市暗号档案已激活：「铁锈与血筹」—— 将作为后续第 2 期疯狗地下黑市拍卖场免杀入场凭证！";
                return true;
            }
            if (GetTrustLevel(NemesisFaction.ObsidianMercs, gc) < 2)
            {
                message = "需要黑曜雇佣兵信任达到 LL2 方可获准批售疯狗地下拍卖场暗号。";
                return false;
            }
            if (player.characterData.currency < MERC_MADDOG_CODE_COST)
            {
                message = $"购买地下拍卖场接头暗号档案需 ${MERC_MADDOG_CODE_COST}。";
                return false;
            }
            if (!TryChargePlayerCash(player.characterData, MERC_MADDOG_CODE_COST))
            {
                message = "扣款失败。";
                return false;
            }

            st.UnlockedIntelIds.Add(INTEL_MADDOG_AUCTION_CODE);
            st.TotalVolumeCash += MERC_MADDOG_CODE_COST;
            st.Reputation += 18f;
            SaveState();
            PlayTradeUiClip(isUpgrade: true, isRepair: false);
            message = "已买断【疯狗地下拍卖场接头暗号档案】（已写入持久档案，待第 2 期拍卖场开放即可直接免战混入！）。";
            return true;
        }

        internal static bool HasUnlockedIntel(NemesisFaction faction, string intelId, GameController gc = null)
        {
            var st = GetStanding(faction, gc);
            return st.UnlockedIntelIds != null && st.UnlockedIntelIds.Contains(intelId);
        }

        private static bool TryChargePlayerCash(CharacterData cd, float cost)
        {
            if (cd == null || cost <= 0f) return false;
            if (cd.currency < cost - 0.01f) return false;
            try
            {
                if (cd.CostCurrency(cost)) return true;
            }
            catch { }
            if (cd.currency >= cost - 0.01f)
            {
                cd.currency = Mathf.Max(0f, cd.currency - cost);
                return true;
            }
            return false;
        }

        private static void PlayTradeUiClip(bool isUpgrade, bool isRepair)
        {
            try
            {
                var ac = AudioController.instance;
                if (ac == null) return;
                AudioClip clip = isUpgrade
                    ? (ac.unlockTechnodeSuccessClip ?? ac.addItemClip)
                    : (isRepair ? (ac.repairVehicleClip ?? ac.addItemClip) : ac.addItemClip);
                if (clip != null) ac.PlayUI(clip);
            }
            catch { }
        }

        internal static string GetHotDemandHeadlineCn(NemesisFaction faction, GameController gc = null)
        {
            var st = GetStanding(faction, gc);
            if (st.HotSellCategories == null || st.HotSellCategories.Count == 0)
                return "今日行情平稳";
            var names = new List<string>(st.HotSellCategories.Count);
            for (int i = 0; i < st.HotSellCategories.Count; i++)
            {
                names.Add(GetItemTypeShortCn((ItemType)st.HotSellCategories[i]));
            }
            return "今日 1.55x 高价急收品类：" + string.Join(" / ", names);
        }

        internal static string GetItemTypeShortCn(ItemType t)
        {
            switch (t)
            {
                case ItemType.Material: return "工业材料";
                case ItemType.Food: return "食品医疗";
                case ItemType.FaceMask: return "防毒面罩";
                case ItemType.MeleeWeapon: return "近战武器";
                case ItemType.RangedWeapon: return "枪械武器";
                case ItemType.Clothing: return "护甲服装";
                case ItemType.Ammo: return "各型弹药";
                case ItemType.Backpack: return "战术背包";
                case ItemType.Throwable: return "投掷战术";
                case ItemType.Magazine: return "供弹弹匣";
                case ItemType.Arrow: return "箭矢";
                case ItemType.GunPart: return "枪械配件";
                case ItemType.Deployable: return "便携部署";
                case ItemType.Container: return "容器";
                case ItemType.Liqiud: return "液态补给";
                case ItemType.Cloak: return "战术斗篷";
                default: return "废土杂项";
            }
        }

        private static void RefreshRestockAndBountiesIfNeeded(NemesisFaction faction, GameController gc)
        {
            if (!_standings.TryGetValue(faction, out var st)) return;
            var prof = GetProfile(faction);
            int day = Math.Max(1, NemesisZoneSpawner.GetCurrentSurvivalDay(gc));
            bool changed = false;

            if (st.LastRestockDay <= 0 || day >= st.LastRestockDay + 2)
            {
                st.LastRestockDay = day;
                st.StockSeed = (st.StockSeed + 31 + (int)faction * 17 + day * 97) & 0x7FFFFFFF;
                st.StockLeft.Clear();
                if (prof.Catalog != null)
                {
                    for (int i = 0; i < prof.Catalog.Length; i++)
                    {
                        var sp = prof.Catalog[i];
                        if (sp != null) st.StockLeft[sp.OfferId] = sp.MaxStockPerCycle;
                    }
                }
                RollHotCategories(faction, st);
                changed = true;
            }
            else if (st.HotSellCategories.Count == 0)
            {
                RollHotCategories(faction, st);
                changed = true;
            }

            if (st.BountyDay < day || st.Bounties.Count == 0)
            {
                GenerateBountiesForDay(faction, st, day, preserveClaimed: false);
                changed = true;
            }

            if (changed && !string.IsNullOrEmpty(_loadedMapId))
            {
                SaveState();
            }
        }

        private static void RollHotCategories(NemesisFaction faction, FactionStandingData st)
        {
            st.HotSellCategories.Clear();
            int seed = Math.Abs(st.StockSeed + (int)faction * 131 + st.LastRestockDay * 19);
            int idxA = seed % HotSellCandidateTypes.Length;
            int idxB = (seed / 7 + 3) % HotSellCandidateTypes.Length;
            if (idxB == idxA) idxB = (idxA + 1) % HotSellCandidateTypes.Length;
            st.HotSellCategories.Add(HotSellCandidateTypes[idxA]);
            st.HotSellCategories.Add(HotSellCandidateTypes[idxB]);
        }

        private static void GenerateBountiesForDay(NemesisFaction faction, FactionStandingData st, int day, bool preserveClaimed)
        {
            st.BountyDay = day;
            if (!preserveClaimed) st.Bounties.Clear();
            int seed = Math.Abs(st.StockSeed + day * 53 + (int)faction * 211);

            if (faction == NemesisFaction.IronOrder)
            {
                st.Bounties.Add(new FactionBountyState
                {
                    BountyId = $"iron_z_{day}_{seed % 99}",
                    Kind = FactionBountyKind.KillZombies,
                    TitleCn = "街区净空清扫令",
                    DescCn = "在玩家视野周边协助清剿感染丧尸（任意原版丧尸），维护治安防线。",
                    TargetCount = 10 + (seed % 6),
                    CashReward = 780 + (seed % 5) * 80,
                    RepReward = 45f,
                });
                st.Bounties.Add(new FactionBountyState
                {
                    BountyId = $"iron_b_{day}_{seed % 97}",
                    Kind = FactionBountyKind.KillBanditsOrRaiders,
                    TitleCn = "围剿掠夺匪帮",
                    DescCn = "击毙荒野强盗或疯狗掠夺者成员（含疯狗抄家/街头匪徒）。",
                    TargetCount = 3 + (seed % 3),
                    CashReward = 1350 + (seed % 4) * 150,
                    RepReward = 70f,
                });
                var deliv = PickSafeDeliverySpec(seed, preferGunPowder: true);
                st.Bounties.Add(new FactionBountyState
                {
                    BountyId = $"iron_d_{day}_{deliv.ItemId}",
                    Kind = FactionBountyKind.DeliverItem,
                    TitleCn = deliv.Title,
                    DescCn = deliv.Desc,
                    TargetItemId = deliv.ItemId,
                    TargetCount = deliv.Count,
                    CashReward = deliv.CashReward,
                    RepReward = deliv.RepReward,
                });
            }
            else
            {
                st.Bounties.Add(new FactionBountyState
                {
                    BountyId = $"merc_m_{day}_{seed % 99}",
                    Kind = FactionBountyKind.KillBiotechMutants,
                    TitleCn = "进化科学会猎杀合同",
                    DescCn = "清理危险度极高的生化变异体（强酸兽/磁暴犬/巨犀）。",
                    TargetCount = 2 + (seed % 2),
                    CashReward = 1650 + (seed % 4) * 180,
                    RepReward = 80f,
                });
                st.Bounties.Add(new FactionBountyState
                {
                    BountyId = $"merc_b_{day}_{seed % 97}",
                    Kind = FactionBountyKind.KillBanditsOrRaiders,
                    TitleCn = "夺回暗线截获货物",
                    DescCn = "清理截道的疯狗匪徒或荒野掠夺者。",
                    TargetCount = 3 + ((seed / 3) % 3),
                    CashReward = 1400 + ((seed / 5) % 4) * 140,
                    RepReward = 68f,
                });
                var deliv = PickSafeDeliverySpec(seed + 11, preferGunPowder: false);
                st.Bounties.Add(new FactionBountyState
                {
                    BountyId = $"merc_d_{day}_{deliv.ItemId}",
                    Kind = FactionBountyKind.DeliverItem,
                    TitleCn = deliv.Title,
                    DescCn = deliv.Desc,
                    TargetItemId = deliv.ItemId,
                    TargetCount = deliv.Count,
                    CashReward = deliv.CashReward,
                    RepReward = deliv.RepReward,
                });
            }
        }

        private struct SafeDeliveryOption
        {
            public int ItemId;
            public int Count;
            public string Title;
            public string Desc;
            public int CashReward;
            public float RepReward;
        }

        private static SafeDeliveryOption PickSafeDeliverySpec(int seed, bool preferGunPowder)
        {
            var pool = preferGunPowder
                ? new[]
                {
                    new SafeDeliveryOption { ItemId = 31, Count = 4, Title = "紧急火药征调", Desc = "携带并上交 4 份【小号火药包】支援弹药复装线。", CashReward = 720, RepReward = 50f },
                    new SafeDeliveryOption { ItemId = 29, Count = 8, Title = "军工零件收购", Desc = "携带并上交 8 份【精密零件】用于炮台修缮。", CashReward = 880, RepReward = 55f },
                    new SafeDeliveryOption { ItemId = 221, Count = 2, Title = "战地医疗征集", Desc = "携带并上交 2 个【急救包】补充前沿医疗点。", CashReward = 820, RepReward = 52f },
                }
                : new[]
                {
                    new SafeDeliveryOption { ItemId = 29, Count = 6, Title = "精密改装备件", Desc = "携带并上交 6 份【精密零件】用于光学镜校零。", CashReward = 760, RepReward = 50f },
                    new SafeDeliveryOption { ItemId = 220, Count = 4, Title = "小队医疗补货", Desc = "携带并上交 4 卷【绷带】支援外勤雇佣兵。", CashReward = 640, RepReward = 44f },
                    new SafeDeliveryOption { ItemId = 210, Count = 4, Title = "行军口粮收购", Desc = "携带并上交 4 罐【午餐肉罐头】补充暗哨存粮。", CashReward = 620, RepReward = 42f },
                };
            return pool[Math.Abs(seed) % pool.Length];
        }

        private static string SanitizeMapId(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            var sb = new StringBuilder(raw.Length);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if ((ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') ||
                    (ch >= '0' && ch <= '9') || ch == '_' || ch == '-')
                    sb.Append(ch);
                else
                    sb.Append('_');
            }
            return sb.ToString();
        }

        private static string GetTradeFilePath(string safeMapId)
        {
            string modDir = !string.IsNullOrEmpty(ZedNemesisPlugin.ModDirectory) ? ZedNemesisPlugin.ModDirectory : ".";
            return Path.Combine(modDir, "world_plans", safeMapId + "_faction_trade.json");
        }

        private static void SaveState()
        {
            if (string.IsNullOrEmpty(_loadedMapId)) return;
            try
            {
                string path = GetTradeFilePath(_loadedMapId);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true }))
                {
                    w.WriteStartObject();
                    w.WriteNumber("Version", 1);
                    w.WriteNumber("MadDogKillsRecorded", _madDogKillsRecorded);
                    w.WriteStartObject("Standings");
                    foreach (var kv in _standings)
                    {
                        var st = kv.Value;
                        if (st == null) continue;
                        w.WriteStartObject(kv.Key.ToString());
                        w.WriteNumber("Reputation", Math.Round(st.Reputation, 1));
                        w.WriteNumber("TotalVolumeCash", Math.Round(st.TotalVolumeCash, 1));
                        w.WriteBoolean("IceBroken", st.IceBroken);
                        w.WriteNumber("LastRestockDay", st.LastRestockDay);
                        w.WriteNumber("StockSeed", st.StockSeed);
                        w.WriteNumber("BountyDay", st.BountyDay);
                        w.WriteNumber("PassUntilDay", st.PassUntilDay);
                        w.WriteNumber("LastEscortDay", st.LastEscortDay);

                        w.WriteStartObject("StockLeft");
                        foreach (var skv in st.StockLeft)
                            w.WriteNumber(skv.Key, skv.Value);
                        w.WriteEndObject();

                        w.WriteStartArray("HotSellCategories");
                        for (int i = 0; i < st.HotSellCategories.Count; i++)
                            w.WriteNumberValue(st.HotSellCategories[i]);
                        w.WriteEndArray();

                        w.WriteStartArray("UnlockedIntelIds");
                        foreach (var id in st.UnlockedIntelIds)
                            w.WriteStringValue(id);
                        w.WriteEndArray();

                        w.WriteStartArray("Bounties");
                        for (int i = 0; i < st.Bounties.Count; i++)
                        {
                            var b = st.Bounties[i];
                            if (b == null) continue;
                            w.WriteStartObject();
                            w.WriteString("BountyId", b.BountyId ?? string.Empty);
                            w.WriteNumber("Kind", (int)b.Kind);
                            w.WriteString("TitleCn", b.TitleCn ?? string.Empty);
                            w.WriteString("DescCn", b.DescCn ?? string.Empty);
                            w.WriteNumber("TargetItemId", b.TargetItemId);
                            w.WriteNumber("TargetCount", b.TargetCount);
                            w.WriteNumber("Progress", b.Progress);
                            w.WriteNumber("CashReward", b.CashReward);
                            w.WriteNumber("RepReward", b.RepReward);
                            w.WriteBoolean("Completed", b.Completed);
                            w.WriteBoolean("Claimed", b.Claimed);
                            w.WriteEndObject();
                        }
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                    w.WriteEndObject();
                }
            }
            catch (Exception ex)
            {
                ZedNemesisPlugin.LogSource?.LogWarning("[ZedNemesis] SaveFactionTradeState warning: " + ex.Message);
            }
        }

        private static void ParseStoreJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                if (root.TryGetProperty("MadDogKillsRecorded", out var pMk) && pMk.ValueKind == JsonValueKind.Number)
                    _madDogKillsRecorded = Math.Max(0, pMk.GetInt32());

                if (!root.TryGetProperty("Standings", out var pSt) || pSt.ValueKind != JsonValueKind.Object) return;

                foreach (var prop in pSt.EnumerateObject())
                {
                    if (!Enum.TryParse<NemesisFaction>(prop.Name, out var fac)) continue;
                    if (!Profiles.ContainsKey(fac)) continue;
                    var el = prop.Value;
                    var st = new FactionStandingData();

                    if (el.TryGetProperty("Reputation", out var vRep) && vRep.ValueKind == JsonValueKind.Number)
                        st.Reputation = Mathf.Max(0f, (float)vRep.GetDouble());
                    if (el.TryGetProperty("TotalVolumeCash", out var vVol) && vVol.ValueKind == JsonValueKind.Number)
                        st.TotalVolumeCash = Mathf.Max(0f, (float)vVol.GetDouble());
                    if (el.TryGetProperty("IceBroken", out var vIce) && (vIce.ValueKind == JsonValueKind.True || vIce.ValueKind == JsonValueKind.False))
                        st.IceBroken = vIce.GetBoolean();
                    if (el.TryGetProperty("LastRestockDay", out var vRd) && vRd.ValueKind == JsonValueKind.Number)
                        st.LastRestockDay = Math.Max(0, vRd.GetInt32());
                    if (el.TryGetProperty("StockSeed", out var vSs) && vSs.ValueKind == JsonValueKind.Number)
                        st.StockSeed = vSs.GetInt32();
                    if (el.TryGetProperty("BountyDay", out var vBd) && vBd.ValueKind == JsonValueKind.Number)
                        st.BountyDay = Math.Max(0, vBd.GetInt32());
                    if (el.TryGetProperty("PassUntilDay", out var vPd) && vPd.ValueKind == JsonValueKind.Number)
                        st.PassUntilDay = Math.Max(0, vPd.GetInt32());
                    if (el.TryGetProperty("LastEscortDay", out var vEd) && vEd.ValueKind == JsonValueKind.Number)
                        st.LastEscortDay = Math.Max(0, vEd.GetInt32());

                    if (el.TryGetProperty("StockLeft", out var vSl) && vSl.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var sp in vSl.EnumerateObject())
                        {
                            if (sp.Value.ValueKind == JsonValueKind.Number)
                                st.StockLeft[sp.Name] = Math.Max(0, sp.Value.GetInt32());
                        }
                    }
                    if (el.TryGetProperty("HotSellCategories", out var vHot) && vHot.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var h in vHot.EnumerateArray())
                        {
                            if (h.ValueKind == JsonValueKind.Number) st.HotSellCategories.Add(h.GetInt32());
                        }
                    }
                    if (el.TryGetProperty("UnlockedIntelIds", out var vInt) && vInt.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var id in vInt.EnumerateArray())
                        {
                            if (id.ValueKind == JsonValueKind.String)
                            {
                                string s = id.GetString();
                                if (!string.IsNullOrEmpty(s)) st.UnlockedIntelIds.Add(s);
                            }
                        }
                    }
                    if (el.TryGetProperty("Bounties", out var vBn) && vBn.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var bEl in vBn.EnumerateArray())
                        {
                            if (bEl.ValueKind != JsonValueKind.Object) continue;
                            var b = new FactionBountyState();
                            if (bEl.TryGetProperty("BountyId", out var pId)) b.BountyId = pId.GetString() ?? string.Empty;
                            if (bEl.TryGetProperty("Kind", out var pK)) b.Kind = (FactionBountyKind)pK.GetInt32();
                            if (bEl.TryGetProperty("TitleCn", out var pT)) b.TitleCn = pT.GetString() ?? string.Empty;
                            if (bEl.TryGetProperty("DescCn", out var pD)) b.DescCn = pD.GetString() ?? string.Empty;
                            if (bEl.TryGetProperty("TargetItemId", out var pTi)) b.TargetItemId = pTi.GetInt32();
                            if (bEl.TryGetProperty("TargetCount", out var pTc)) b.TargetCount = Math.Max(1, pTc.GetInt32());
                            if (bEl.TryGetProperty("Progress", out var pPr)) b.Progress = Math.Max(0, pPr.GetInt32());
                            if (bEl.TryGetProperty("CashReward", out var pCr)) b.CashReward = Math.Max(0, pCr.GetInt32());
                            if (bEl.TryGetProperty("RepReward", out var pRr)) b.RepReward = (float)pRr.GetDouble();
                            if (bEl.TryGetProperty("Completed", out var pCo)) b.Completed = pCo.GetBoolean();
                            if (bEl.TryGetProperty("Claimed", out var pCl)) b.Claimed = pCl.GetBoolean();
                            st.Bounties.Add(b);
                        }
                    }

                    _standings[fac] = st;
                }
            }
        }
    }
}
