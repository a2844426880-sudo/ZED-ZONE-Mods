using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace ZedArsenal
{
    /// <summary>
    /// ZedArsenal v2.0.0 单兵战术护具与模块化护甲改造核心系统（方案 A）：
    /// - 21 件新品纯内存运行时注册（4 头盔、3 防毒/防弹面具、2 披风、3 模块化背心、5 防弹插板、4 功能内衬）
    /// - ItemType.Clothing 严格遵循 BaseId % 10 == 0 注册、TorsoId = BaseId + 1 (% 10 == 1) 实例化法则
    /// - 单源护甲直通（GetArmorPoints / RefreshEquipmentGains）+ NIJ vs AP 穿甲双轨（口径底线 + 词条最多跨升 +1 档 + 溢出转碎甲）
    /// - 联动《天谴强敌》反海绵怪保护：加载 ZedNemesis 时绝不给敌对人类叠加 2.0 额外减伤
    /// - 联动《废土重工》零剧透解锁：BIOTECH 活体甲壳再生板仅在检测到 ZedIndustry 时解锁
    /// </summary>
    public static class ArsenalArmorSystem
    {
        // ======================================================================
        // 1. 稳定 GUID 常量（严格对齐规划文档与像素资产目录）
        // ======================================================================
        internal const string GUID_HAT_PASGT = "xiyue.arsenal.hat.pasgt";
        internal const string GUID_HAT_FAST = "xiyue.arsenal.hat.fast";
        internal const string GUID_HAT_GPNVG18 = "xiyue.arsenal.hat.gpnvg18";
        internal const string GUID_HAT_ALTYN = "xiyue.arsenal.hat.altyn";

        internal const string GUID_HELMET_PASGT = "xiyue.arsenal.helmet.pasgt";
        internal const string GUID_HELMET_FAST = "xiyue.arsenal.helmet.fast";
        internal const string GUID_HELMET_GPNVG18 = "xiyue.arsenal.helmet.gpnvg18";
        internal const string GUID_HELMET_ALTYN = "xiyue.arsenal.helmet.altyn";

        internal const string GUID_MASK_GP7 = "xiyue.arsenal.mask.gp7";
        internal const string GUID_MASK_M50 = "xiyue.arsenal.mask.m50";
        internal const string GUID_MASK_MANDIBLE = "xiyue.arsenal.mask.ballistic_mandible";

        internal const string GUID_CLOAK_GHILLIE = "xiyue.arsenal.cloak.ghillie";
        internal const string GUID_CLOAK_KEVLAR = "xiyue.arsenal.cloak.kevlar_cape";

        internal const string GUID_VEST_JPC = "xiyue.arsenal.armor.jpc";
        internal const string GUID_VEST_6B43 = "xiyue.arsenal.armor.6b43";
        internal const string GUID_VEST_AVS = "xiyue.arsenal.armor.avs";

        internal const string GUID_PLATE_ARAMID_II = "xiyue.arsenal.plate.aramid_ii";
        internal const string GUID_PLATE_CERAMIC_III = "xiyue.arsenal.plate.ceramic_iii";
        internal const string GUID_PLATE_TITANIUM_IV = "xiyue.arsenal.plate.ti_tungsten_iv";
        internal const string GUID_PLATE_LEAD_RAD = "xiyue.arsenal.plate.lead_rad";
        internal const string GUID_PLATE_LIVING_CHITIN = "xiyue.arsenal.ind.plate_living_chitin";

        internal const string GUID_LINER_TRAUMA_PAD = "xiyue.arsenal.liner.trauma_pad";
        internal const string GUID_LINER_MAG_POUCH = "xiyue.arsenal.liner.mag_pouch";
        internal const string GUID_LINER_CLIMATE_MESH = "xiyue.arsenal.liner.climate_mesh";
        internal const string GUID_LINER_STEALTH_WEAVE = "xiyue.arsenal.liner.stealth_weave";

        internal const string PROP_PLATE_GUID = "za_plate_guid";
        internal const string PROP_PLATE_DUR = "za_plate_dur";
        internal const string PROP_LINER_GUID = "za_liner_guid";

        private static readonly Color GpnvgTint = new Color(0.54f, 0.92f, 0.96f, 1f);

        // 原版 HumanClothing 64x96 十三宫格精灵精确坐标（PPU=32，中心 pivot，自下而上像素矩形）
        private readonly struct ClothingSliceSpec
        {
            public readonly string Name;
            public readonly int X;
            public readonly int Y;
            public readonly int W;
            public readonly int H;

            public ClothingSliceSpec(string name, int x, int y, int w, int h)
            {
                Name = name;
                X = x;
                Y = y;
                W = w;
                H = h;
            }
        }

        private static readonly ClothingSliceSpec[] VanillaClothingSlices =
        {
            new ClothingSliceSpec("Foot", 32, 16, 16, 16),
            new ClothingSliceSpec("Hair", 0, 80, 16, 16),
            new ClothingSliceSpec("Hair_Back", 16, 80, 16, 16),
            new ClothingSliceSpec("Hand1", 32, 64, 16, 16),
            new ClothingSliceSpec("Hand2", 48, 64, 16, 16),
            new ClothingSliceSpec("Hat", 0, 0, 16, 16),
            new ClothingSliceSpec("Hat_Back", 16, 0, 16, 16),
            new ClothingSliceSpec("Head", 32, 80, 16, 16),
            new ClothingSliceSpec("Head_Back", 48, 80, 16, 16),
            new ClothingSliceSpec("Leg1", 32, 32, 16, 16),
            new ClothingSliceSpec("Leg2", 48, 32, 16, 16),
            new ClothingSliceSpec("Torse", 0, 48, 32, 32),
            new ClothingSliceSpec("Torse_Back", 0, 16, 32, 32),
        };

        // ======================================================================
        // 2. 数据规格定义
        // ======================================================================
        internal sealed class HelmetSpec
        {
            public string Guid;
            public string HatGuid;
            public int RuntimeId;
            public int HatId;
            public int LegacyId;
            public string NameCn;
            public string NameEn;
            public string DescCn;
            public string DescEn;
            public string IconFile;
            public string WornFile;
            public float Weight;
            public float Price;
            public float Rarity;
            public float HeadDamageFloat;
            public float HeadDef;
            public float SpeedGain;
            public float StaminaRegen;
            public bool CoverHair;
            public int NijTier;
            public int LootTier;
            public int HatPpu;
            public Vector2 HatFrontPivot;
            public Vector2 HatBackPivot;
            public (int id, float count)[] RepairMats;
        }

        internal sealed class MaskSpec
        {
            public string Guid;
            public int RuntimeId;
            public string NameCn;
            public string NameEn;
            public string DescCn;
            public string DescEn;
            public string IconFile;
            public string WornFile;
            public float Weight;
            public float Price;
            public float Rarity;
            public float EffectiveTime;
            public float GasProtection;
            public float RadProtection;
            public float AcidMul;
            public float PoisonMul;
            public int NijTier;
            public int LootTier;
            public (int id, float count)[] RepairMats;
        }

        internal sealed class CloakSpec
        {
            public string Guid;
            public int RuntimeId;
            public string NameCn;
            public string NameEn;
            public string DescCn;
            public string DescEn;
            public string IconFile;
            public string WornFile;
            public float Weight;
            public float Price;
            public float Rarity;
            public float Def;
            public float SpeedGain;
            public float TempGain;
            public float StealthGain;
            public float StealthSightScale;
            public float FireProtection;
            public bool RainProof;
            public int LootTier;
        }

        internal sealed class VestSpec
        {
            public string Guid;
            public int BaseId;   // % 10 == 0
            public int TorsoId;  // % 10 == 1
            public string NameCn;
            public string NameEn;
            public string DescCn;
            public string DescEn;
            public string IconFile;
            public string WornFile;
            public float Weight;
            public float Price;
            public float Rarity;
            public float BaseDef;
            public int BaseNijTier;
            public float SpeedGain;
            public float TempGain;
            public float StaminaRegen;
            public float FireProtection;
            public int InvW;
            public int InvH;
            public float PlateWeightScale;
            public int LootTier;
        }

        internal sealed class PlateSpec
        {
            public string Guid;
            public int RuntimeId;
            public string NameCn;
            public string NameEn;
            public string DescCn;
            public string DescEn;
            public string DescCnLinked;
            public string DescEnLinked;
            public string IconFile;
            public float Weight;
            public float Price;
            public float Rarity;
            public int NijTier;
            public float BonusDef;
            public float MaxDur;
            public float WearMult;
            public float RadPassScale;
            public float AcidMul;
            public float PoisonMul;
            public float HpRegen;
            public float RegenDurPerSec;
            public bool IsCrossover;
            public int LootTier;
        }

        internal sealed class LinerSpec
        {
            public string Guid;
            public int RuntimeId;
            public string NameCn;
            public string NameEn;
            public string DescCn;
            public string DescEn;
            public string IconFile;
            public float Weight;
            public float Price;
            public float Rarity;
            public float BluntDamageMul;
            public float ReloadTimeMul;
            public float StaminaRegenBonus;
            public float StealthSightScale;
            public int LootTier;
        }

        internal readonly struct BulletPenRecord
        {
            public readonly int BasePen;
            public readonly int ExtraPen;
            public readonly int EffectiveAp;
            public readonly int OverflowPen;

            public BulletPenRecord(int basePen, int extraPen, int effectiveAp, int overflowPen)
            {
                BasePen = basePen;
                ExtraPen = extraPen;
                EffectiveAp = effectiveAp;
                OverflowPen = overflowPen;
            }
        }

        // ======================================================================
        // 3. 运行时注册表与缓存
        // ======================================================================
        internal static bool IsRegistered { get; private set; }
        internal static int IdHelmetPasgt { get; private set; } = -1;
        internal static int IdHelmetFast { get; private set; } = -1;
        internal static int IdHelmetGpnvg18 { get; private set; } = -1;
        internal static int IdHelmetAltyn { get; private set; } = -1;
        internal static int IdMaskGp7 { get; private set; } = -1;
        internal static int IdMaskM50 { get; private set; } = -1;
        internal static int IdMaskMandible { get; private set; } = -1;
        internal static int IdCloakGhillie { get; private set; } = -1;
        internal static int IdCloakKevlar { get; private set; } = -1;
        internal static int IdVestJpcBase { get; private set; } = -1;
        internal static int IdVestJpcTorso { get; private set; } = -1;
        internal static int IdVest6b43Base { get; private set; } = -1;
        internal static int IdVest6b43Torso { get; private set; } = -1;
        internal static int IdVestAvsBase { get; private set; } = -1;
        internal static int IdVestAvsTorso { get; private set; } = -1;
        internal static int IdPlateAramidIi { get; private set; } = -1;
        internal static int IdPlateCeramicIii { get; private set; } = -1;
        internal static int IdPlateTitaniumIv { get; private set; } = -1;
        internal static int IdPlateLeadRad { get; private set; } = -1;
        internal static int IdPlateLivingChitin { get; private set; } = -1;
        internal static int IdLinerTraumaPad { get; private set; } = -1;
        internal static int IdLinerMagPouch { get; private set; } = -1;
        internal static int IdLinerClimateMesh { get; private set; } = -1;
        internal static int IdLinerStealthWeave { get; private set; } = -1;

        private static readonly List<HelmetSpec> _helmets = new List<HelmetSpec>(4);
        private static readonly List<MaskSpec> _masks = new List<MaskSpec>(3);
        private static readonly List<CloakSpec> _cloaks = new List<CloakSpec>(2);
        private static readonly List<VestSpec> _vests = new List<VestSpec>(3);
        private static readonly List<PlateSpec> _plates = new List<PlateSpec>(5);
        private static readonly List<LinerSpec> _liners = new List<LinerSpec>(4);

        private static readonly Dictionary<int, HelmetSpec> _helmetById = new Dictionary<int, HelmetSpec>();
        private static readonly Dictionary<int, MaskSpec> _maskById = new Dictionary<int, MaskSpec>();
        private static readonly Dictionary<int, CloakSpec> _cloakById = new Dictionary<int, CloakSpec>();
        private static readonly Dictionary<int, VestSpec> _vestByAnyId = new Dictionary<int, VestSpec>();
        private static readonly Dictionary<int, PlateSpec> _plateById = new Dictionary<int, PlateSpec>();
        private static readonly Dictionary<string, PlateSpec> _plateByGuid = new Dictionary<string, PlateSpec>(StringComparer.Ordinal);
        private static readonly Dictionary<int, LinerSpec> _linerById = new Dictionary<int, LinerSpec>();
        private static readonly Dictionary<string, LinerSpec> _linerByGuid = new Dictionary<string, LinerSpec>(StringComparer.Ordinal);

        private static readonly Dictionary<int, Sprite> _iconSpriteById = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, (Sprite front, Sprite back)> _helmetWornById = new Dictionary<int, (Sprite, Sprite)>();
        private static readonly Dictionary<int, (Sprite front, Sprite back)> _hatWornById = new Dictionary<int, (Sprite, Sprite)>();
        private static readonly Dictionary<int, Il2CppReferenceArray<Sprite>> _hatSheetById = new Dictionary<int, Il2CppReferenceArray<Sprite>>();
        private static readonly Dictionary<int, int> _legacyToNewHelmetId = new Dictionary<int, int>();
        private static readonly HashSet<string> _migratedSceneKeys = new HashSet<string>(StringComparer.Ordinal);
        private static float _worldReadyDelayTimer;
        private static readonly Dictionary<int, (Sprite front, Sprite back)> _maskWornById = new Dictionary<int, (Sprite, Sprite)>();
        private static readonly Dictionary<int, Texture2D> _cloakTexById = new Dictionary<int, Texture2D>();
        private static readonly Dictionary<int, Il2CppReferenceArray<Sprite>> _vestSheetById = new Dictionary<int, Il2CppReferenceArray<Sprite>>();
        private static readonly List<UnityEngine.Object> _pinnedObjects = new List<UnityEngine.Object>();

        private static readonly Dictionary<IntPtr, BulletPenRecord> _bulletPenMap = new Dictionary<IntPtr, BulletPenRecord>();
        [ThreadStatic]
        private static Stack<BulletPenRecord> _activeBulletPenStack;
        [ThreadStatic]
        private static Stack<HumanCharacterController> _equipHumanStack;

        private static bool _specsBuilt;
        private static bool _recipesBuilt;
        private static bool _nemesisChecked;
        private static bool _nemesisLoaded;
        private static bool _gpnvgNvgActive;
        private static bool _altynVisorDown = true;
        private static float _lastPlayerHitUnscaled = -999f;
        private static float _lastRicochetSfxUnscaled = -999f;
        private static float _gpnvgDrainAccum;
        private static float _chitinRegenAccum;
        private static float _altynBreathFogPulse;
        private static bool _allowVanillaLightBypass;
        private static int _lastLightHandledFrame = -1;
        private static IntPtr _lastBoundHelmetSpritePtr = IntPtr.Zero;
        private static readonly Dictionary<int, IntPtr> _remoteBoundHelmetSpritePtr = new Dictionary<int, IntPtr>(16);
        private static int _lastLoggedHelmetEquipId = -1;

        internal static bool AllowVanillaLightBypass => _allowVanillaLightBypass;
        internal static float AltynBreathFogPulse => _altynBreathFogPulse;
        private static float _lastHotKeyTime = -10f;
        private static int _lastPlayerMaxDurWarningFrame = -1;

        internal static bool IsSystemEnabled =>
            ZedArsenalPlugin.CfgEnableTacticalArmorSystem == null || ZedArsenalPlugin.CfgEnableTacticalArmorSystem.Value;

        internal static bool IsNemesisLoaded
        {
            get
            {
                if (!_nemesisChecked)
                {
                    _nemesisChecked = true;
                    try
                    {
                        _nemesisLoaded = IL2CPPChainloader.Instance != null &&
                                         IL2CPPChainloader.Instance.Plugins != null &&
                                         IL2CPPChainloader.Instance.Plugins.ContainsKey("com.xiyue.zedzone.nemesis");
                    }
                    catch
                    {
                        _nemesisLoaded = false;
                    }
                }
                return _nemesisLoaded;
            }
        }

        internal static bool IsGpnvgNvgActive => _gpnvgNvgActive;
        internal static bool IsAltynVisorDown => _altynVisorDown;

        // ======================================================================
        // 4. 规格构建与纯内存注册
        // ======================================================================
        private static void BuildSpecsOnce()
        {
            if (_specsBuilt) return;
            _specsBuilt = true;

            _helmets.Add(new HelmetSpec
            {
                Guid = GUID_HELMET_PASGT,
                HatGuid = GUID_HAT_PASGT,
                NameCn = "PASGT 经典凯夫拉钢盔",
                NameEn = "PASGT Kevlar Helmet",
                DescCn = "经典冷战制式芳纶防弹头盔，防护可靠且结构扎实，能有效阻挡 0 级手枪/霰弹与尸群爪击对头部的致命重创（NIJ II）。",
                DescEn = "Classic aramid ballistic helmet offering solid NIJ II head protection against 0-AP rounds, pellets, and melee strikes.",
                IconFile = "icon_helmet_pasgt.png",
                WornFile = "hat_pasgt.png",
                Weight = 1.5f,
                Price = 520f,
                Rarity = 0.68f,
                HeadDamageFloat = 0.62f,
                HeadDef = 42f,
                SpeedGain = 0f,
                StaminaRegen = 0f,
                CoverHair = true,
                NijTier = 2,
                LootTier = 2,
                HatPpu = 49,
                HatFrontPivot = new Vector2(0.50f, 0.34f),
                HatBackPivot = new Vector2(0.48f, 0.34f),
                RepairMats = new[] { (18, 2f), (8, 1f) }
            });

            _helmets.Add(new HelmetSpec
            {
                Guid = GUID_HELMET_FAST,
                HatGuid = GUID_HAT_FAST,
                NameCn = "OPS-CORE FAST 高切战术盔",
                NameEn = "OPS-CORE FAST Helmet",
                DescCn = "超轻高切现代特种战术盔，减轻颈部负重并预留耳麦/护目空间；可稳固拦截 0~1 级常规弹丸并部分缓和轻步枪弹伤害（NIJ III）。",
                DescEn = "Ultralight high-cut special forces helmet with ear clearance, stamina-friendly fit, and NIJ III ballistic protection.",
                IconFile = "icon_helmet_fast.png",
                WornFile = "hat_fast.png",
                Weight = 1.1f,
                Price = 1180f,
                Rarity = 0.88f,
                HeadDamageFloat = 0.50f,
                HeadDef = 52f,
                SpeedGain = 0f,
                StaminaRegen = 0.35f,
                CoverHair = false,
                NijTier = 3,
                LootTier = 3,
                HatPpu = 50,
                HatFrontPivot = new Vector2(0.50f, 0.34f),
                HatBackPivot = new Vector2(0.48f, 0.34f),
                RepairMats = new[] { (18, 2f), (8, 1f) }
            });

            _helmets.Add(new HelmetSpec
            {
                Guid = GUID_HELMET_GPNVG18,
                HatGuid = GUID_HAT_GPNVG18,
                NameCn = "GPNVG-18 四目全景夜视战术盔",
                NameEn = "GPNVG-18 Quad-NVG Helmet",
                DescCn = "集成四目地面全景夜视仪的特种头盔（NIJ II 防护）：佩戴时直接按 L（游戏照明键）一键开启/关闭白磷全景夜视（消耗轻微耐久）；同时佩戴手电筒或战术枪灯时，按 Shift+L 可单独开关照明。",
                DescEn = "Quad-tube panoramic NVG helmet (NIJ II). Press L (lights key) while worn to toggle wide-FOV white-phosphor night vision (Shift+L toggles flashlight/weaponlight).",
                IconFile = "icon_helmet_gpnvg18.png",
                WornFile = "hat_gpnvg18.png",
                Weight = 1.7f,
                Price = 2850f,
                Rarity = 0.96f,
                HeadDamageFloat = 0.58f,
                HeadDef = 46f,
                SpeedGain = 0f,
                StaminaRegen = 0f,
                CoverHair = false,
                NijTier = 2,
                LootTier = 3,
                HatPpu = 50,
                HatFrontPivot = new Vector2(0.43f, 0.34f),
                HatBackPivot = new Vector2(0.48f, 0.34f),
                RepairMats = new[] { (29, 1f), (28, 1f), (18, 1f) }
            });

            _helmets.Add(new HelmetSpec
            {
                Guid = GUID_HELMET_ALTYN,
                HatGuid = GUID_HAT_ALTYN,
                NameCn = "Altyn 阿尔金重型电焊防弹盔",
                NameEn = "Altyn Heavy Titanium Helmet",
                DescCn = "钛合金重型外壳配厚实透明防弹面罩的重装突击头盔。放下电焊面罩时达 NIJ IV 重型防护（附带写实防弹视窗视野、头盔内呼吸及外部隔音闷响处理），按 Shift+K 可随时抬起或放下护面罩。",
                DescEn = "Heavy titanium assault helmet with armored visor. Press Shift+K to toggle visor (NIJ IV, realistic armored visor overlay & acoustic muffle when down).",
                IconFile = "icon_helmet_altyn.png",
                WornFile = "hat_altyn.png",
                Weight = 3.6f,
                Price = 2600f,
                Rarity = 0.95f,
                HeadDamageFloat = 0.34f,
                HeadDef = 68f,
                SpeedGain = -3f,
                StaminaRegen = -0.35f,
                CoverHair = true,
                NijTier = 4,
                LootTier = 3,
                HatPpu = 48,
                HatFrontPivot = new Vector2(0.50f, 0.35f),
                HatBackPivot = new Vector2(0.48f, 0.35f),
                RepairMats = new[] { (8, 2f), (64, 1f) }
            });

            _masks.Add(new MaskSpec
            {
                Guid = GUID_MASK_GP7,
                NameCn = "GP-7 废土防毒呼吸面具",
                NameEn = "GP-7 Wasteland Gas Mask",
                DescCn = "结构粗犷的圆形双镜片橡胶防毒面具，有效过滤有毒孢子烟雾并阻隔部分辐射尘埃，适合初期搜刮病院与防空洞。",
                DescEn = "Rugged wasteland rubber gas mask filtering toxic smoke/spores and moderate airborne radiation.",
                IconFile = "icon_mask_gp7.png",
                WornFile = "mask_gp7.png",
                Weight = 0.9f,
                Price = 420f,
                Rarity = 0.65f,
                EffectiveTime = 420f,
                GasProtection = 0.85f,
                RadProtection = 0.35f,
                AcidMul = 0.85f,
                PoisonMul = 0.45f,
                NijTier = 0,
                LootTier = 2,
                RepairMats = new[] { (23, 2f), (18, 1f) }
            });

            _masks.Add(new MaskSpec
            {
                Guid = GUID_MASK_M50,
                NameCn = "M50 军规双滤罐防化面罩",
                NameEn = "M50 Military CBRN Mask",
                DescCn = "现代军规聚碳酸酯全景面罩，配备双侧低阻滤毒罐：大幅降低呼吸阻力、长效免疫毒雾并强效隔绝强酸与核辐射污染。",
                DescEn = "Modern military CBRN mask with twin low-drag filters, full smoke shielding, high radiation & acid protection.",
                IconFile = "icon_mask_m50.png",
                WornFile = "mask_m50.png",
                Weight = 1.1f,
                Price = 1450f,
                Rarity = 0.90f,
                EffectiveTime = 780f,
                GasProtection = 0.96f,
                RadProtection = 0.72f,
                AcidMul = 0.65f,
                PoisonMul = 0.25f,
                NijTier = 0,
                LootTier = 3,
                RepairMats = new[] { (23, 2f), (28, 1f) }
            });

            _masks.Add(new MaskSpec
            {
                Guid = GUID_MASK_MANDIBLE,
                NameCn = "战术防弹半脸护面甲",
                NameEn = "Ballistic Tactical Mandible",
                DescCn = "专为特种突击设计的下颌与两颊凯夫拉防弹面罩：可大幅减免 0~1 级弹丸与近战对头部的伤害，但无防毒与防辐射滤罐功能。",
                DescEn = "Kevlar-reinforced ballistic mandible shielding the lower face against melee and low-AP hits (no CBRN filtering).",
                IconFile = "icon_mask_ballistic_mandible.png",
                WornFile = "mask_ballistic_mandible.png",
                Weight = 0.7f,
                Price = 920f,
                Rarity = 0.84f,
                EffectiveTime = 9999f,
                GasProtection = 0f,
                RadProtection = 0f,
                AcidMul = 1f,
                PoisonMul = 1f,
                NijTier = 2,
                LootTier = 3,
                RepairMats = new[] { (18, 2f), (8, 1f) }
            });

            _cloaks.Add(new CloakSpec
            {
                Guid = GUID_CLOAK_GHILLIE,
                NameCn = "荒野狙击吉利服披风",
                NameEn = "Wilderness Sniper Ghillie Cloak",
                DescCn = "手工编织麻条与伪装网制成的野战潜行披风：大幅降低敌人与丧尸的警戒侦测范围，几乎不提供防弹性能且遇火较脆弱。",
                DescEn = "Tactical camouflage ghillie cloak drastically reducing enemy detection range; minimal armor and flammable.",
                IconFile = "icon_cloak_ghillie.png",
                WornFile = "cloak_ghillie.png",
                Weight = 1.8f,
                Price = 1350f,
                Rarity = 0.90f,
                Def = 6f,
                SpeedGain = 0f,
                TempGain = 6f,
                StealthGain = 35f,
                StealthSightScale = 0.76f,
                FireProtection = -0.25f,
                RainProof = false,
                LootTier = 3
            });

            _cloaks.Add(new CloakSpec
            {
                Guid = GUID_CLOAK_KEVLAR,
                NameCn = "凯夫拉防破片战术披肩",
                NameEn = "Kevlar Anti-Frag Tactical Cape",
                DescCn = "加厚芳纶织物与阻燃涂层的防破片肩部披风：防雨隔热阻燃，并在遭到背后偷袭或强冲击重击时分摊部分伤害。",
                DescEn = "Heavy aramid anti-spall tactical cape offering flame & rain protection plus partial rear-hit mitigation.",
                IconFile = "icon_cloak_kevlar_cape.png",
                WornFile = "cloak_kevlar_cape.png",
                Weight = 2.4f,
                Price = 1120f,
                Rarity = 0.80f,
                Def = 18f,
                SpeedGain = -3f,
                TempGain = 4f,
                StealthGain = 0f,
                StealthSightScale = 1f,
                FireProtection = 0.45f,
                RainProof = true,
                LootTier = 2
            });

            _vests.Add(new VestSpec
            {
                Guid = GUID_VEST_JPC,
                NameCn = "JPC 轻量化快拆携板背心",
                NameEn = "Crye JPC Plate Carrier",
                DescCn = "极简骨架织带快拆模块化携板背心（可装 1 块防弹插板 + 1 款功能内衬）：基础 NIJ II 轻防，几乎不拖累移速，左键点击【改造护甲】可自由插拔插板与内衬。",
                DescEn = "Lightweight modular plate carrier (1 Plate + 1 Liner slot; base NIJ II). Click [Modify Armor] to swap plates & liners.",
                IconFile = "icon_armor_jpc.png",
                WornFile = "cloth_jpc.png",
                Weight = 3.2f,
                Price = 980f,
                Rarity = 0.78f,
                BaseDef = 22f,
                BaseNijTier = 2,
                SpeedGain = -1f,
                TempGain = 4f,
                StaminaRegen = 0.25f,
                FireProtection = 0f,
                InvW = 4,
                InvH = 2,
                PlateWeightScale = 1.0f,
                LootTier = 2
            });

            _vests.Add(new VestSpec
            {
                Guid = GUID_VEST_6B43,
                NameCn = "6B43 俄制重型战术防弹衣",
                NameEn = "6B43 Zabralo Heavy Vest",
                DescCn = "全包围大护颈与重型护裆的突击防弹甲（可装 1 块防弹插板 + 1 款功能内衬）：自身即具备厚实防破片基础护甲并附带阻燃抗性，代价是沉重负荷与较低机动性（左键点击【改造护甲】可装配插板与内衬）。",
                DescEn = "Full-coverage heavy assault armor (1 Plate + 1 Liner slot). High base protection & flame resistance at heavy weight penalty (Click [Modify Armor]).",
                IconFile = "icon_armor_6b43.png",
                WornFile = "cloth_6b43.png",
                Weight = 9.5f,
                Price = 2450f,
                Rarity = 0.94f,
                BaseDef = 50f,
                BaseNijTier = 3,
                SpeedGain = -12f,
                TempGain = 14f,
                StaminaRegen = -0.35f,
                FireProtection = 0.25f,
                InvW = 5,
                InvH = 3,
                PlateWeightScale = 1.0f,
                LootTier = 3
            });

            _vests.Add(new VestSpec
            {
                Guid = GUID_VEST_AVS,
                NameCn = "Crye AVS 联合作战模块化护甲",
                NameEn = "Crye AVS Modular Rig",
                DescCn = "配备专利硬质支架减压腰封的终局级模块化护甲（可装 1 块防弹插板 + 1 款功能内衬）：基础 NIJ III 均衡防护，且挂载重型插板时负重减半 50%（左键点击【改造护甲】可自由插拔插板与内衬）。",
                DescEn = "Tier-3 modular harness rig (1 Plate + 1 Liner slot; base NIJ III) cutting installed plate weight penalty in half (Click [Modify Armor]).",
                IconFile = "icon_armor_avs.png",
                WornFile = "cloth_avs.png",
                Weight = 5.8f,
                Price = 2750f,
                Rarity = 0.96f,
                BaseDef = 36f,
                BaseNijTier = 3,
                SpeedGain = -4f,
                TempGain = 8f,
                StaminaRegen = 0.10f,
                FireProtection = 0.15f,
                InvW = 5,
                InvH = 3,
                PlateWeightScale = 0.50f,
                LootTier = 3
            });

            _plates.Add(new PlateSpec
            {
                Guid = GUID_PLATE_ARAMID_II,
                NameCn = "II 级软质芳纶防刺衬板",
                NameEn = "NIJ II Soft Aramid Panel",
                DescCn = "轻薄柔韧的多层凯夫拉防刺内板，可插入 JPC / 6B43 / AVS 背心：稳定拦截 0 级手枪/霰弹与丧尸扑咬，耐磨且维护低廉（按 Shift+B 装配）。",
                DescEn = "Lightweight flexible NIJ II aramid insert for modular vests: stops 0-AP rounds & bites with low repair cost (Shift+B).",
                IconFile = "icon_plate_aramid_ii.png",
                Weight = 1.2f,
                Price = 340f,
                Rarity = 0.64f,
                NijTier = 2,
                BonusDef = 20f,
                MaxDur = 100f,
                WearMult = 0.80f,
                RadPassScale = 1f,
                AcidMul = 1f,
                PoisonMul = 1f,
                HpRegen = 0f,
                RegenDurPerSec = 0f,
                IsCrossover = false,
                LootTier = 2
            });

            _plates.Add(new PlateSpec
            {
                Guid = GUID_PLATE_CERAMIC_III,
                NameCn = "III 级氧化铝陶瓷防弹板",
                NameEn = "NIJ III Alumina Ceramic Plate",
                DescCn = "军规高硬度氧化铝复合陶瓷板：可硬抗 0~2 级常规步枪弹直射（3 级重穿甲弹会加速陶瓷碎裂，按 Shift+B 插入背心）。",
                DescEn = "Military NIJ III alumina ceramic ballistic plate stopping up to 2-AP rifle rounds (wears quickly under 3-AP; Shift+B).",
                IconFile = "icon_plate_ceramic_iii.png",
                Weight = 2.6f,
                Price = 780f,
                Rarity = 0.82f,
                NijTier = 3,
                BonusDef = 35f,
                MaxDur = 100f,
                WearMult = 1.15f,
                RadPassScale = 1f,
                AcidMul = 1f,
                PoisonMul = 1f,
                HpRegen = 0f,
                RegenDurPerSec = 0f,
                IsCrossover = false,
                LootTier = 2
            });

            _plates.Add(new PlateSpec
            {
                Guid = GUID_PLATE_TITANIUM_IV,
                NameCn = "IV 级钛钨重型复合防弹板",
                NameEn = "NIJ IV Ti-Tungsten Heavy Plate",
                DescCn = "顶配军工钛钨合金夹心硬质插板：正面硬抗 0~3 级全系步枪与机枪弹药，并显著缓和 4 级反器材重弹冲击；代价是极高自重（Shift+B 装配）。",
                DescEn = "Heavy NIJ IV Ti-tungsten composite plate halting 0-3 AP rifles/MGs and softening 4-AP heavy snipers (Shift+B).",
                IconFile = "icon_plate_ti_tungsten_iv.png",
                Weight = 4.4f,
                Price = 1680f,
                Rarity = 0.96f,
                NijTier = 4,
                BonusDef = 52f,
                MaxDur = 100f,
                WearMult = 0.72f,
                RadPassScale = 1f,
                AcidMul = 1f,
                PoisonMul = 1f,
                HpRegen = 0f,
                RegenDurPerSec = 0f,
                IsCrossover = false,
                LootTier = 3
            });

            _plates.Add(new PlateSpec
            {
                Guid = GUID_PLATE_LEAD_RAD,
                NameCn = "高密铅胶防辐射防弹衬板",
                NameEn = "High-Density Lead-Rad Ballistic Liner",
                DescCn = "芳纶背衬配合重金属铅胶层的禁区专精插板：提供 NIJ II 基础防弹，同时额外降低 55% 穿透性核辐射与 45% 腐蚀酸液伤害（Shift+B 装配）。",
                DescEn = "Lead-lined hazmat ballistic plate (NIJ II) cutting penetrating radiation by 55% and acid burn damage by 45% (Shift+B).",
                IconFile = "icon_plate_lead_rad.png",
                Weight = 3.8f,
                Price = 960f,
                Rarity = 0.85f,
                NijTier = 2,
                BonusDef = 26f,
                MaxDur = 100f,
                WearMult = 0.90f,
                RadPassScale = 0.45f,
                AcidMul = 0.55f,
                PoisonMul = 0.85f,
                HpRegen = 0f,
                RegenDurPerSec = 0f,
                IsCrossover = false,
                LootTier = 3
            });

            _plates.Add(new PlateSpec
            {
                Guid = GUID_PLATE_LIVING_CHITIN,
                NameCn = "BIOTECH 活体甲壳再生板",
                NameEn = "BIOTECH Living Chitin Plate",
                DescCn = "以活体异虫甲壳组织培育成型的生化自适应防弹板：NIJ III 稳固防弹，兼具高额酸毒抗性、持续微弱体征恢复与脱战缓速甲壳再生。",
                DescEn = "Bio-engineered living chitin plate (NIJ III): strong acid/toxin resistance, gentle HP regen, and slow out-of-combat plate self-repair.",
                DescCnLinked = "重工生化产线专属【活体甲壳再生板】：NIJ III 稳固防弹 + 酸毒抗性 + 缓速回血与脱战甲壳自愈，兼容所有模块化携板背心（Shift+B 装配）。",
                DescEnLinked = "ZedIndustry BIOTECH crossover plate (NIJ III): acid/toxin resistance, gentle HP regen & slow out-of-combat chitin plate regeneration (Shift+B).",
                IconFile = "icon_plate_living_chitin.png",
                Weight = 2.2f,
                Price = 2150f,
                Rarity = 0.97f,
                NijTier = 3,
                BonusDef = 42f,
                MaxDur = 100f,
                WearMult = 0.85f,
                RadPassScale = 0.80f,
                AcidMul = 0.35f,
                PoisonMul = 0.50f,
                HpRegen = 0.55f,
                RegenDurPerSec = 0.35f,
                IsCrossover = true,
                LootTier = 3
            });

            _liners.Add(new LinerSpec
            {
                Guid = GUID_LINER_TRAUMA_PAD,
                NameCn = "防破片缓冲吸能垫",
                NameEn = "Anti-Spall Trauma Pad",
                DescCn = "多层记忆泡沫与缓冲凝胶构成的内衬：安装到携板背心内侧后，将透甲钝伤与炸裂破片伤害降低 14%（Shift+B 装配）。",
                DescEn = "Multi-layer gel trauma pad reducing blunt through-armor trauma and spall damage by 14% (Shift+B).",
                IconFile = "icon_liner_trauma_pad.png",
                Weight = 0.6f,
                Price = 320f,
                Rarity = 0.68f,
                BluntDamageMul = 0.86f,
                ReloadTimeMul = 1.0f,
                StaminaRegenBonus = 0f,
                StealthSightScale = 1.0f,
                LootTier = 2
            });

            _liners.Add(new LinerSpec
            {
                Guid = GUID_LINER_MAG_POUCH,
                NameCn = "快取战术弹匣挂袋",
                NameEn = "Rapid Tactical Mag Pouch",
                DescCn = "带高摩擦防滑插槽的胸前快取挂袋：装配于携板背心后缩短 12% 换弹匣与逐发装填耗时（Shift+B 装配）。",
                DescEn = "Front fast-draw magazine pouch liner reducing ranged weapon reload time by 12% while worn (Shift+B).",
                IconFile = "icon_liner_mag_pouch.png",
                Weight = 0.8f,
                Price = 460f,
                Rarity = 0.78f,
                BluntDamageMul = 1.0f,
                ReloadTimeMul = 0.88f,
                StaminaRegenBonus = 0f,
                StealthSightScale = 1.0f,
                LootTier = 2
            });

            _liners.Add(new LinerSpec
            {
                Guid = GUID_LINER_CLIMATE_MESH,
                NameCn = "温控排汗舒适内衬",
                NameEn = "Thermal Climate Comfort Liner",
                DescCn = "立体导气网眼与热调节织物：穿戴重型防弹衣时显著缓解闷热不适并提升每秒耐力恢复 +1.1/s（Shift+B 装配）。",
                DescEn = "Ventilated thermal comfort liner boosting stamina recovery by +1.1/s even under heavy plate armor (Shift+B).",
                IconFile = "icon_liner_climate_mesh.png",
                Weight = 0.5f,
                Price = 360f,
                Rarity = 0.60f,
                BluntDamageMul = 1.0f,
                ReloadTimeMul = 1.0f,
                StaminaRegenBonus = 1.10f,
                StealthSightScale = 1.0f,
                LootTier = 1
            });

            _liners.Add(new LinerSpec
            {
                Guid = GUID_LINER_STEALTH_WEAVE,
                NameCn = "消音潜行织物覆层",
                NameEn = "Acoustic Stealth Weave Layer",
                DescCn = "贴合甲板内侧的高阻尼植绒吸音覆层：消除金属陶瓷摩擦异响，额外降低 14% 敌人探测视野倍率（Shift+B 装配）。",
                DescEn = "Acoustic dampening inner fabric layer cutting armor rattle and lowering enemy detection sight scale by 14% (Shift+B).",
                IconFile = "icon_liner_stealth_weave.png",
                Weight = 0.5f,
                Price = 420f,
                Rarity = 0.74f,
                BluntDamageMul = 1.0f,
                ReloadTimeMul = 1.0f,
                StaminaRegenBonus = 0f,
                StealthSightScale = 0.86f,
                LootTier = 2
            });
        }

        internal static void EnsureRegistered(ItemManager im)
        {
            if (!IsSystemEnabled || im == null || im.itemAttrDic == null || im.itemAttrDic.Count == 0) return;

            BuildSpecsOnce();
            string armorDir = ResolveArmorAssetsDir();
            if (!Directory.Exists(armorDir))
            {
                if (!IsRegistered)
                {
                    ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 缺少护具贴图目录: {armorDir}");
                }
                return;
            }

            if (IsRegistered && IdVestJpcBase > 0 && im.itemAttrDic.ContainsKey(IdVestJpcBase))
            {
                SyncCrossoverPlateVisibility(im);
                return;
            }

            ItemAttr baseMat = TryGetBaseAttr(im, 29, ItemType.Material);
            ItemAttr baseHelm = TryGetBaseAttr(im, 1617, ItemType.Material);
            ItemAttr baseMask = TryGetBaseAttr(im, 1302, ItemType.FaceMask);
            ItemAttr baseCloak = TryGetBaseAttr(im, 1501, ItemType.Cloak);
            ItemAttr baseCloth = TryGetBaseAttr(im, 10030, ItemType.Clothing);

            if (baseMat == null || baseHelm == null || baseMask == null || baseCloak == null || baseCloth == null)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 护具克隆基底未完全就绪，稍后重试注册。");
                return;
            }

            var usedIds = new HashSet<int>();
            foreach (var kv in im.itemAttrDic)
            {
                usedIds.Add(kv.Key);
            }

            RegisterHelmets(im, baseHelm, baseCloth, armorDir, usedIds);
            RegisterMasks(im, baseMask, armorDir, usedIds);
            RegisterCloaks(im, baseCloak, armorDir, usedIds);
            RegisterVests(im, baseCloth, armorDir, usedIds);
            RegisterPlates(im, baseMat, armorDir, usedIds);
            RegisterLiners(im, baseMat, armorDir, usedIds);

            AssignPublicIds();
            SyncCrossoverPlateVisibility(im);
            RegisterStandaloneArmorRecipes(im);

            try { ItemManager.registryVersion++; } catch { }
            try { im.InitializeLootTable(); } catch { }
            try { ItemManager.ClearItemDataSpriteCache(); } catch { }

            IsRegistered = IdHelmetPasgt > 0 && IdVestJpcTorso > 0 && IdPlateAramidIi > 0 && IdLinerTraumaPad > 0;
            ZedArsenalPlugin.LogSource?.LogInfo(
                $"[ZedArsenal] 2.0 战术护具注册完成：头盔={_helmets.Count}，面具={_masks.Count}，披风={_cloaks.Count}，模块化背心={_vests.Count}（JPC {IdVestJpcBase}/{IdVestJpcTorso}），插板={_plates.Count}，内衬={_liners.Count}。");
        }

        private static string ResolveArmorAssetsDir()
        {
            return Path.Combine(Phase2PilotContent.ResolveAssetsDirPath(), "armor");
        }

        private static ItemAttr TryGetBaseAttr(ItemManager im, int preferredId, ItemType fallbackType)
        {
            var a = ArsenalOverhaulCore.TryGetAttr(im, preferredId);
            if (a != null) return a;
            if (im.itemTypeAttrDic != null && im.itemTypeAttrDic.ContainsKey(fallbackType))
            {
                var list = im.itemTypeAttrDic[fallbackType];
                if (list != null && list.Count > 0) return list[0];
            }
            return null;
        }

        private static int AllocateNonClothingRuntimeId(string guid, HashSet<int> usedIds)
        {
            int raw = BaseModData.ComputeRuntimeId(guid);
            if (raw < 100000 || raw > 999999) raw = 100000 + Math.Abs(raw % 900000);
            int probe = 0;
            while (usedIds.Contains(raw) || raw % 10 == 0 || raw % 10 == 1 || raw % 10 == 2 || raw % 10 == 3)
            {
                raw++;
                if (raw > 999999) raw = 100000;
                if (++probe > 900000) break;
            }
            usedIds.Add(raw);
            return raw;
        }

        private static (int baseId, int torsoId) AllocateClothingBaseAndTorsoId(string guid, HashSet<int> usedIds)
        {
            int raw = BaseModData.ComputeRuntimeId(guid);
            if (raw < 100000 || raw > 999990) raw = 100000 + Math.Abs(raw % 899990);
            int baseId = (raw / 10) * 10;
            int probe = 0;
            while (IsDecadeOccupied(baseId, usedIds))
            {
                baseId += 10;
                if (baseId > 999980) baseId = 100000;
                if (++probe > 89990) break;
            }
            for (int offset = 0; offset < 10; offset++) usedIds.Add(baseId + offset);
            return (baseId, baseId + 1);
        }

        private static bool IsDecadeOccupied(int baseId, HashSet<int> usedIds)
        {
            if (baseId < 100000 || baseId + 9 > 999999) return true;
            for (int i = 0; i < 10; i++)
            {
                if (usedIds.Contains(baseId + i)) return true;
            }
            return false;
        }

        private static Texture2D LoadArmorTexture(string armorDir, string fileName)
        {
            string full = Path.Combine(armorDir, fileName);
            if (!File.Exists(full)) return null;
            byte[] rawBytes = File.ReadAllBytes(full);
            var il2cppBytes = new Il2CppStructArray<byte>(rawBytes.Length);
            for (int i = 0; i < rawBytes.Length; i++) il2cppBytes[i] = rawBytes[i];

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            if (!ImageConversion.LoadImage(tex, il2cppBytes, false)) return null;
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            _pinnedObjects.Add(tex);
            return tex;
        }

        private static Texture2D CropSubTexture(Texture2D src, int x, int y, int w, int h)
        {
            if (src == null || x < 0 || y < 0 || w <= 0 || h <= 0 || x + w > src.width || y + h > src.height)
            {
                return null;
            }
            try
            {
                var px = src.GetPixels(x, y, w, h);
                var sub = new Texture2D(w, h, TextureFormat.RGBA32, false);
                sub.hideFlags = HideFlags.HideAndDontSave;
                sub.filterMode = FilterMode.Point;
                sub.wrapMode = TextureWrapMode.Clamp;
                sub.SetPixels(px);
                sub.Apply(false, false);
                _pinnedObjects.Add(sub);
                return sub;
            }
            catch
            {
                return null;
            }
        }

        private static Sprite CreateArmorSprite(Texture2D tex, Rect rect, Vector2 pivot, int ppu, string name = null)
        {
            if (tex == null) return null;
            var sp = Sprite.Create(tex, rect, pivot, ppu, 0u, SpriteMeshType.FullRect);
            sp.hideFlags = HideFlags.HideAndDontSave;
            if (!string.IsNullOrEmpty(name)) sp.name = name;
            _pinnedObjects.Add(sp);
            return sp;
        }

        private static void ApplyCommonMetadata(
            ItemAttr attr,
            string itemGuid,
            int id,
            string nameCn,
            string nameEn,
            string descCn,
            string descEn,
            ItemType itemType,
            int gridW,
            int gridH,
            float weightKg,
            float price,
            float rarity,
            bool hidden)
        {
            attr.hideFlags = HideFlags.HideAndDontSave;
            attr.modGuid = ZedArsenalPlugin.MOD_GUID;
            attr.itemId = id;
            attr.isMissingMod = false;
            attr.hiddenItem = hidden;
            attr.itemType = itemType;
            attr.toolType = ToolType.None;
            attr.itemSize = new Vector2Int(Math.Max(1, gridW), Math.Max(1, gridH));
            attr.stackNumber = 1;
            attr.maxGenerationNumber = 1;
            attr.weight = Mathf.Clamp(weightKg, 0.05f, 49.5f);
            attr.itemPrice = price;
            attr.itemRarity = rarity;
            attr.generateItemInRoom = !hidden;
            attr.generateItemInField = false;
            attr.generateItemInCoastFloat = hidden ? 0f : 0.25f;
            attr.unlockByDefault = false;
            attr.recipeDataAry = new Il2CppReferenceArray<RecipeData>(0);
            attr.meltItems = null;
            attr.meltYieldFloat = 0f;

            attr.itemName = nameCn;
            attr.itemName_Runtime = nameCn;
            attr.modLocaleName = nameCn;
            attr.itemDescription = descCn;
            attr.itemDescription_WithLanguage = descCn;
            attr.modLocaleDescription = descCn;
            attr.runtimeItemDescription = null;
            attr.cachedDescLang = null;

            RegisterBilingualLocale(itemGuid, id, nameCn, nameEn, descCn, descEn);
        }

        private static void RegisterBilingualLocale(string itemGuid, int id, string nameCn, string nameEn, string descCn, string descEn)
        {
            try
            {
                string cnCode = !string.IsNullOrEmpty(LanguageRegistry.CnCode) ? LanguageRegistry.CnCode : "zh-CN";
                string enCode = !string.IsNullOrEmpty(LanguageRegistry.EnCode) ? LanguageRegistry.EnCode : "en";

                var cnLocale = new ModLocaleData();
                cnLocale.langCode = cnCode;
                cnLocale.modGuid = itemGuid;
                cnLocale.itemName = nameCn;
                cnLocale.itemDescription = descCn;
                ModLocaleManager.UpdateCache(itemGuid, cnLocale);

                var enLocale = new ModLocaleData();
                enLocale.langCode = enCode;
                enLocale.modGuid = itemGuid;
                enLocale.itemName = nameEn;
                enLocale.itemDescription = descEn;
                ModLocaleManager.UpdateCache(itemGuid, enLocale);

                ModLocaleManager.ApplyLocaleToAttr(itemGuid, id);
            }
            catch { }
        }

        private static void IndexAttrIntoItemManager(ItemManager im, ItemAttr attr)
        {
            im.itemAttrDic[attr.itemId] = attr;
            UpsertListById(im.itemList, attr);
            AddToTypeBucket(im, attr);

            var cl = attr.TryCast<ItemAttr_Clothing>();
            if (cl != null) UpsertClothingList(im.clothingList, cl);
        }

        private static void UpsertListById(Il2CppSystem.Collections.Generic.List<ItemAttr> list, ItemAttr attr)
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

        private static void UpsertClothingList(Il2CppSystem.Collections.Generic.List<ItemAttr_Clothing> list, ItemAttr_Clothing attr)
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

        private static void AddToTypeBucket(ItemManager im, ItemAttr attr)
        {
            if (im.itemTypeAttrDic == null || attr == null) return;
            if (!im.itemTypeAttrDic.ContainsKey(attr.itemType))
                im.itemTypeAttrDic[attr.itemType] = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
            UpsertListById(im.itemTypeAttrDic[attr.itemType], attr);
        }

        private static void AddToFeatureBucket(ItemManager im, ItemFeatureType ft, ItemAttr attr)
        {
            if (im.itemFeatureAttrDic == null || attr == null) return;
            if (!im.itemFeatureAttrDic.ContainsKey(ft))
                im.itemFeatureAttrDic[ft] = new Il2CppSystem.Collections.Generic.List<ItemAttr>();
            UpsertListById(im.itemFeatureAttrDic[ft], attr);
        }

        private static void RegisterIconSprite(int id, Sprite sp)
        {
            if (sp == null || id <= 0) return;
            _iconSpriteById[id] = sp;
            try
            {
                ModSpriteRegistry.Register(id, "Main", sp);
                ModSpriteRegistry.RegisterPPU(id, 32);
            }
            catch { }
        }

        private static RecipeData BuildRepairRecipeData(int itemId, (int id, float count)[] mats)
        {
            var rd = new RecipeData();
            rd.itemId = itemId;
            rd.outputItemNumber = 1;
            var rl = new Il2CppSystem.Collections.Generic.List<RecipeItemData>();
            if (mats != null)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i].id < 0 || mats[i].count <= 0f) continue;
                    var ri = new RecipeItemData();
                    ri.itemId = mats[i].id;
                    ri.itemNumber = mats[i].count;
                    rl.Add(ri);
                }
            }
            rd.recipeItems = rl;
            return rd;
        }

        private static void RegisterHelmets(ItemManager im, ItemAttr baseHelm, ItemAttr baseCloth, string armorDir, HashSet<int> usedIds)
        {
            Vector2 legacyFrontPivot = new Vector2(0.461f, 0.329f);
            Vector2 legacyBackPivot = new Vector2(0.483f, 0.313f);
            try
            {
                legacyFrontPivot = ModHandler_HeadDecoration.NativeFrontPivot;
                legacyBackPivot = ModHandler_HeadDecoration.NativeBackPivot;
            }
            catch { }

            for (int i = 0; i < _helmets.Count; i++)
            {
                var s = _helmets[i];

                // 1) 保留旧 HeadDecoration 版本（隐藏，不入搜刮池，仅防老存档 MissingMod 并支持无损自动迁移）
                int legacyId = AllocateNonClothingRuntimeId(s.Guid, usedIds);
                s.LegacyId = legacyId;
                _helmetById[legacyId] = s;

                var legacyCloned = UnityEngine.Object.Instantiate<ItemAttr>(baseHelm);
                ApplyCommonMetadata(legacyCloned, s.Guid, legacyId, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                    ItemType.Material, 2, 2, s.Weight, s.Price, s.Rarity, hidden: true);
                legacyCloned.generateItemInRoom = false;
                legacyCloned.generateItemInField = false;
                legacyCloned.generateItemInCoastFloat = 0f;

                var ftList = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                ftList.Add(ItemFeatureType.HeadDecoration);
                legacyCloned.itemFeatures = ftList;

                var cfgList = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                var cfg = new ItemFeatureConfigData();
                cfg.featureType = ItemFeatureType.HeadDecoration;
                cfg.itemFeatureClassName = "ItemFeature_HeadDecoration";
                var fields = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData.ItemFeatureFieldConfigData>();
                var f1 = new ItemFeatureConfigData.ItemFeatureFieldConfigData();
                f1.itemFeatureFieldName = "staminaRegenPerSecond";
                f1.itemFeatureFieldValue = s.StaminaRegen.ToString("0.###", CultureInfo.InvariantCulture);
                var f2 = new ItemFeatureConfigData.ItemFeatureFieldConfigData();
                f2.itemFeatureFieldName = "headDamageFloat";
                f2.itemFeatureFieldValue = s.HeadDamageFloat.ToString("0.###", CultureInfo.InvariantCulture);
                var f3 = new ItemFeatureConfigData.ItemFeatureFieldConfigData();
                f3.itemFeatureFieldName = "coverHair";
                f3.itemFeatureFieldValue = s.CoverHair ? "true" : "false";
                fields.Add(f1);
                fields.Add(f2);
                fields.Add(f3);
                cfg.ItemFeatureFieldConfigDatas = fields;
                cfgList.Add(cfg);

                legacyCloned.itemFeatureConfigDatas = cfgList;
                legacyCloned.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                try { legacyCloned.InitItemAttr(); } catch { }

                try
                {
                    var hdFeature = legacyCloned.GetItemFeatureByFeatureType(ItemFeatureType.HeadDecoration)?.TryCast<ItemFeature_HeadDecoration>();
                    if (hdFeature != null)
                    {
                        hdFeature.staminaRegenPerSecond = f1.itemFeatureFieldValue;
                        hdFeature.headDamageFloat = f2.itemFeatureFieldValue;
                        hdFeature.coverHair = f3.itemFeatureFieldValue;
                    }
                }
                catch { }
                if (s.RepairMats != null && s.RepairMats.Length > 0)
                {
                    legacyCloned.repairData = BuildRepairRecipeData(legacyId, s.RepairMats);
                }

                IndexAttrIntoItemManager(im, legacyCloned);
                AddToFeatureBucket(im, ItemFeatureType.HeadDecoration, legacyCloned);
                ArsenalOverhaulCore.InvalidateDescCache(legacyCloned);

                var iconTex = LoadArmorTexture(armorDir, s.IconFile);
                Sprite iconSp = null;
                if (iconTex != null)
                {
                    iconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.Guid);
                    RegisterIconSprite(legacyId, iconSp);
                }

                var wornTex = LoadArmorTexture(armorDir, s.WornFile);
                if (wornTex != null && wornTex.width >= 64 && wornTex.height >= 32)
                {
                    var frontTex = CropSubTexture(wornTex, 0, 0, 32, 32);
                    var backTex = CropSubTexture(wornTex, 32, 0, 32, 32);
                    var legFrontSp = frontTex != null
                        ? CreateArmorSprite(frontTex, new Rect(0f, 0f, 32f, 32f), legacyFrontPivot, 32, s.Guid + "_0")
                        : CreateArmorSprite(wornTex, new Rect(0f, 0f, 32f, 32f), legacyFrontPivot, 32, s.Guid + "_0");
                    var legBackSp = backTex != null
                        ? CreateArmorSprite(backTex, new Rect(0f, 0f, 32f, 32f), legacyBackPivot, 32, s.Guid + "_1")
                        : CreateArmorSprite(wornTex, new Rect(32f, 0f, 32f, 32f), legacyBackPivot, 32, s.Guid + "_1");
                    _helmetWornById[legacyId] = (legFrontSp, legBackSp);
                    try
                    {
                        ModHeadDecorationRegistry.Register(legacyId, ZedArsenalPlugin.MOD_GUID, legFrontSp, legBackSp, s.HeadDamageFloat);
                    }
                    catch (Exception ex)
                    {
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 旧头盔兼容外观注册失败 ({s.Guid}, id={legacyId}): {ex.Message}");
                    }
                }

                // 2) 注册正式头盔/帽子栏位版本（ItemType.Clothing, BaseId % 10 == 0）
                var (hatId, _) = AllocateClothingBaseAndTorsoId(s.HatGuid, usedIds);
                s.HatId = hatId;
                s.RuntimeId = hatId;
                _helmetById[hatId] = s;
                _legacyToNewHelmetId[legacyId] = hatId;

                var hatCloned = UnityEngine.Object.Instantiate<ItemAttr>(baseCloth);
                var cl = hatCloned?.TryCast<ItemAttr_Clothing>();
                if (cl != null)
                {
                    ApplyCommonMetadata(cl, s.HatGuid, hatId, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                        ItemType.Clothing, 2, 2, s.Weight, s.Price, s.Rarity, hidden: false);
                    cl.hatCoverHair = s.CoverHair;
                    cl.isExoskeleton = false;

                    var ha = new ClothAttributes();
                    ha.def = s.HeadDef;
                    ha.speedGain = s.SpeedGain;
                    ha.temperatureGain = 0f;
                    ha.weight = s.Weight;
                    ha.stealthGain = 0f;
                    ha.rainProof = true;
                    ha.inventorySize = Vector2Int.zero;
                    ha.overflowHanding = false;
                    ha.clothWithinBodyBounds = true;
                    ha.preserveAuthoredShinSilhouette = false;
                    ha.hpRegenPerSecond = 0f;
                    ha.staminaRegenPerSecond = s.StaminaRegen;
                    ha.radiationProtection = 0f;
                    ha.fireProtection = 0f;
                    ha.acidProtection = 0f;
                    ha.poisonSmokeProtection = 0f;
                    cl.headAttr = ha;

                    cl.torseAttr = default(ClothAttributes);
                    cl.legAttr = default(ClothAttributes);
                    cl.footAttr = default(ClothAttributes);

                    cl.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                    cl.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                    cl.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                    if (s.RepairMats != null && s.RepairMats.Length > 0)
                    {
                        cl.repairData = BuildRepairRecipeData(hatId, s.RepairMats);
                    }
                    try { cl.InitItemAttr(); } catch { }
                    if (s.RepairMats != null && s.RepairMats.Length > 0 &&
                        (cl.repairData == null || cl.repairData.recipeItems == null || cl.repairData.recipeItems.Count == 0))
                    {
                        cl.repairData = BuildRepairRecipeData(hatId, s.RepairMats);
                    }

                    IndexAttrIntoItemManager(im, cl);
                    ArsenalOverhaulCore.InvalidateDescCache(cl);

                    if (iconTex != null)
                    {
                        var hatIconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.HatGuid);
                        RegisterIconSprite(hatId, hatIconSp);
                    }

                    if (wornTex != null && wornTex.width >= 64 && wornTex.height >= 32)
                    {
                        var frontTex = CropSubTexture(wornTex, 0, 0, 32, 32);
                        var backTex = CropSubTexture(wornTex, 32, 0, 32, 32);
                        var hatFrontSp = frontTex != null
                            ? CreateArmorSprite(frontTex, new Rect(0f, 0f, 32f, 32f), s.HatFrontPivot, s.HatPpu, "Hat")
                            : CreateArmorSprite(wornTex, new Rect(0f, 0f, 32f, 32f), s.HatFrontPivot, s.HatPpu, "Hat");
                        var hatBackSp = backTex != null
                            ? CreateArmorSprite(backTex, new Rect(0f, 0f, 32f, 32f), s.HatBackPivot, s.HatPpu, "Hat_Back")
                            : CreateArmorSprite(wornTex, new Rect(32f, 0f, 32f, 32f), s.HatBackPivot, s.HatPpu, "Hat_Back");
                        _hatWornById[hatId] = (hatFrontSp, hatBackSp);

                        var sheetArr = new Il2CppReferenceArray<Sprite>(VanillaClothingSlices.Length);
                        for (int sl = 0; sl < VanillaClothingSlices.Length; sl++)
                        {
                            if (VanillaClothingSlices[sl].Name == "Hat") sheetArr[sl] = hatFrontSp;
                            else if (VanillaClothingSlices[sl].Name == "Hat_Back") sheetArr[sl] = hatBackSp;
                        }
                        _hatSheetById[hatId] = sheetArr;
                    }
                }
            }
        }

        private static void RegisterMasks(ItemManager im, ItemAttr baseMask, string armorDir, HashSet<int> usedIds)
        {
            for (int i = 0; i < _masks.Count; i++)
            {
                var s = _masks[i];
                int id = AllocateNonClothingRuntimeId(s.Guid, usedIds);
                s.RuntimeId = id;
                _maskById[id] = s;

                var cloned = UnityEngine.Object.Instantiate<ItemAttr>(baseMask);
                var fm = cloned.TryCast<ItemAttr_FaceMask>();
                if (fm == null) continue;

                ApplyCommonMetadata(fm, s.Guid, id, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                    ItemType.FaceMask, 2, 1, s.Weight, s.Price, s.Rarity, hidden: false);
                fm.maskEffectiveTime = s.EffectiveTime;
                fm.maskProtectionFloat = s.GasProtection;
                fm.radiationProtectionFloat = s.RadProtection;
                fm.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                fm.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                fm.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                if (s.RepairMats != null && s.RepairMats.Length > 0)
                {
                    fm.repairData = BuildRepairRecipeData(id, s.RepairMats);
                }
                try { fm.InitItemAttr(); } catch { }
                if (s.RepairMats != null && s.RepairMats.Length > 0 &&
                    (fm.repairData == null || fm.repairData.recipeItems == null || fm.repairData.recipeItems.Count == 0))
                {
                    fm.repairData = BuildRepairRecipeData(id, s.RepairMats);
                }

                IndexAttrIntoItemManager(im, fm);
                ArsenalOverhaulCore.InvalidateDescCache(fm);

                var iconTex = LoadArmorTexture(armorDir, s.IconFile);
                if (iconTex != null)
                {
                    var iconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.Guid);
                    RegisterIconSprite(id, iconSp);
                }

                var wornTex = LoadArmorTexture(armorDir, s.WornFile);
                if (wornTex != null && wornTex.width >= 32 && wornTex.height >= 16)
                {
                    var fSp = CreateArmorSprite(wornTex, new Rect(0f, 0f, 16f, 16f), new Vector2(0.5f, 0.5f), 32, s.Guid + "_0");
                    var bSp = CreateArmorSprite(wornTex, new Rect(16f, 0f, 16f, 16f), new Vector2(0.5f, 0.5f), 32, s.Guid + "_1");
                    _maskWornById[id] = (fSp, bSp);
                }
            }
        }

        private static void RegisterCloaks(ItemManager im, ItemAttr baseCloak, string armorDir, HashSet<int> usedIds)
        {
            for (int i = 0; i < _cloaks.Count; i++)
            {
                var s = _cloaks[i];
                int id = AllocateNonClothingRuntimeId(s.Guid, usedIds);
                s.RuntimeId = id;
                _cloakById[id] = s;

                var cloned = UnityEngine.Object.Instantiate<ItemAttr>(baseCloak);
                var ck = cloned.TryCast<ItemAttr_Cloak>();
                if (ck == null) continue;

                ApplyCommonMetadata(ck, s.Guid, id, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                    ItemType.Cloak, 2, 2, s.Weight, s.Price, s.Rarity, hidden: false);

                var ca = ck.cloakAttr;
                ca.def = s.Def;
                ca.speedGain = s.SpeedGain;
                ca.temperatureGain = s.TempGain;
                ca.weight = s.Weight;
                ca.stealthGain = s.StealthGain;
                ca.rainProof = s.RainProof;
                ca.inventorySize = Vector2Int.zero;
                ca.overflowHanding = false;
                ca.hpRegenPerSecond = 0f;
                ca.staminaRegenPerSecond = 0f;
                ca.radiationProtection = 0f;
                ca.fireProtection = s.FireProtection;
                ca.acidProtection = 0f;
                ca.poisonSmokeProtection = 0f;
                ck.cloakAttr = ca;

                ck.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                ck.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                ck.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                try { ck.InitItemAttr(); } catch { }

                IndexAttrIntoItemManager(im, ck);
                ArsenalOverhaulCore.InvalidateDescCache(ck);

                var iconTex = LoadArmorTexture(armorDir, s.IconFile);
                if (iconTex != null)
                {
                    var iconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.Guid);
                    RegisterIconSprite(id, iconSp);
                }

                var wornTex = LoadArmorTexture(armorDir, s.WornFile);
                if (wornTex != null) _cloakTexById[id] = wornTex;
            }
        }

        private static void RegisterVests(ItemManager im, ItemAttr baseCloth, string armorDir, HashSet<int> usedIds)
        {
            for (int i = 0; i < _vests.Count; i++)
            {
                var s = _vests[i];
                var (baseId, torsoId) = AllocateClothingBaseAndTorsoId(s.Guid, usedIds);
                s.BaseId = baseId;
                s.TorsoId = torsoId;
                _vestByAnyId[baseId] = s;
                _vestByAnyId[torsoId] = s;

                var cloned = UnityEngine.Object.Instantiate<ItemAttr>(baseCloth);
                var cl = cloned.TryCast<ItemAttr_Clothing>();
                if (cl == null) continue;

                ApplyCommonMetadata(cl, s.Guid, baseId, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                    ItemType.Clothing, 3, 3, s.Weight, s.Price, s.Rarity, hidden: false);
                cl.hatCoverHair = false;
                cl.isExoskeleton = false;

                cl.headAttr = default(ClothAttributes);
                cl.legAttr = default(ClothAttributes);
                cl.footAttr = default(ClothAttributes);

                var ta = new ClothAttributes();
                ta.def = s.BaseDef;
                ta.speedGain = s.SpeedGain;
                ta.temperatureGain = s.TempGain;
                ta.weight = s.Weight;
                ta.stealthGain = 0f;
                ta.rainProof = true;
                ta.inventorySize = new Vector2Int(s.InvW, s.InvH);
                ta.overflowHanding = true;
                ta.clothWithinBodyBounds = true;
                ta.preserveAuthoredShinSilhouette = false;
                ta.hpRegenPerSecond = 0f;
                ta.staminaRegenPerSecond = s.StaminaRegen;
                ta.radiationProtection = 0f;
                ta.fireProtection = s.FireProtection;
                ta.acidProtection = 0f;
                ta.poisonSmokeProtection = 0f;
                cl.torseAttr = ta;

                cl.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                cl.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                cl.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                try { cl.InitItemAttr(); } catch { }

                IndexAttrIntoItemManager(im, cl);
                // FindItemAttrById 对 ModRuntimeId (100000..999999) 会跳过 (id/10)*10 折算，
                // 必须将 TorsoId (%10==1) 也映射到 itemAttrDic（仅写字典，不写 itemList/clothingList 防重复）
                im.itemAttrDic[torsoId] = cl;
                ArsenalOverhaulCore.InvalidateDescCache(cl);

                var iconTex = LoadArmorTexture(armorDir, s.IconFile);
                if (iconTex != null)
                {
                    var iconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.Guid);
                    RegisterIconSprite(baseId, iconSp);
                    RegisterIconSprite(torsoId, iconSp);
                }

                var sheetTex = LoadArmorTexture(armorDir, s.WornFile);
                if (sheetTex != null && sheetTex.width >= 64 && sheetTex.height >= 96)
                {
                    var arr = new Il2CppReferenceArray<Sprite>(VanillaClothingSlices.Length);
                    var center = new Vector2(0.5f, 0.5f);
                    for (int sl = 0; sl < VanillaClothingSlices.Length; sl++)
                    {
                        var spec = VanillaClothingSlices[sl];
                        var sp = CreateArmorSprite(sheetTex, new Rect(spec.X, spec.Y, spec.W, spec.H), center, 32, spec.Name);
                        arr[sl] = sp;
                    }
                    _vestSheetById[baseId] = arr;
                    _vestSheetById[torsoId] = arr;
                }
            }
        }

        private static void RegisterPlates(ItemManager im, ItemAttr baseMat, string armorDir, HashSet<int> usedIds)
        {
            for (int i = 0; i < _plates.Count; i++)
            {
                var s = _plates[i];
                int id = AllocateNonClothingRuntimeId(s.Guid, usedIds);
                s.RuntimeId = id;
                _plateById[id] = s;
                _plateByGuid[s.Guid] = s;

                var cloned = UnityEngine.Object.Instantiate<ItemAttr>(baseMat);
                ApplyCommonMetadata(cloned, s.Guid, id, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                    ItemType.Material, 2, 2, s.Weight, s.Price, s.Rarity, hidden: s.IsCrossover);
                cloned.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                cloned.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                cloned.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                try { cloned.InitItemAttr(); } catch { }

                IndexAttrIntoItemManager(im, cloned);
                ArsenalOverhaulCore.InvalidateDescCache(cloned);

                var iconTex = LoadArmorTexture(armorDir, s.IconFile);
                if (iconTex != null)
                {
                    var iconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.Guid);
                    RegisterIconSprite(id, iconSp);
                }
            }
        }

        private static void RegisterLiners(ItemManager im, ItemAttr baseMat, string armorDir, HashSet<int> usedIds)
        {
            for (int i = 0; i < _liners.Count; i++)
            {
                var s = _liners[i];
                int id = AllocateNonClothingRuntimeId(s.Guid, usedIds);
                s.RuntimeId = id;
                _linerById[id] = s;
                _linerByGuid[s.Guid] = s;

                var cloned = UnityEngine.Object.Instantiate<ItemAttr>(baseMat);
                ApplyCommonMetadata(cloned, s.Guid, id, s.NameCn, s.NameEn, s.DescCn, s.DescEn,
                    ItemType.Material, 2, 1, s.Weight, s.Price, s.Rarity, hidden: false);
                cloned.itemFeatures = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                cloned.itemFeatureConfigDatas = new Il2CppSystem.Collections.Generic.List<ItemFeatureConfigData>();
                cloned.itemFeatureDataDic = new Il2CppSystem.Collections.Generic.Dictionary<ItemFeatureType, ItemFeature>();
                try { cloned.InitItemAttr(); } catch { }

                IndexAttrIntoItemManager(im, cloned);
                ArsenalOverhaulCore.InvalidateDescCache(cloned);

                var iconTex = LoadArmorTexture(armorDir, s.IconFile);
                if (iconTex != null)
                {
                    var iconSp = CreateArmorSprite(iconTex, new Rect(0f, 0f, iconTex.width, iconTex.height), new Vector2(0.5f, 0.5f), 32, s.Guid);
                    RegisterIconSprite(id, iconSp);
                }
            }
        }

        private static void AssignPublicIds()
        {
            IdHelmetPasgt = _helmets[0].HatId;
            IdHelmetFast = _helmets[1].HatId;
            IdHelmetGpnvg18 = _helmets[2].HatId;
            IdHelmetAltyn = _helmets[3].HatId;

            IdMaskGp7 = _masks[0].RuntimeId;
            IdMaskM50 = _masks[1].RuntimeId;
            IdMaskMandible = _masks[2].RuntimeId;

            IdCloakGhillie = _cloaks[0].RuntimeId;
            IdCloakKevlar = _cloaks[1].RuntimeId;

            IdVestJpcBase = _vests[0].BaseId;
            IdVestJpcTorso = _vests[0].TorsoId;
            IdVest6b43Base = _vests[1].BaseId;
            IdVest6b43Torso = _vests[1].TorsoId;
            IdVestAvsBase = _vests[2].BaseId;
            IdVestAvsTorso = _vests[2].TorsoId;

            IdPlateAramidIi = _plates[0].RuntimeId;
            IdPlateCeramicIii = _plates[1].RuntimeId;
            IdPlateTitaniumIv = _plates[2].RuntimeId;
            IdPlateLeadRad = _plates[3].RuntimeId;
            IdPlateLivingChitin = _plates[4].RuntimeId;

            IdLinerTraumaPad = _liners[0].RuntimeId;
            IdLinerMagPouch = _liners[1].RuntimeId;
            IdLinerClimateMesh = _liners[2].RuntimeId;
            IdLinerStealthWeave = _liners[3].RuntimeId;
        }

        internal static void SyncCrossoverPlateVisibility(ItemManager im)
        {
            if (im == null || IdPlateLivingChitin <= 0) return;
            if (!_plateById.TryGetValue(IdPlateLivingChitin, out var spec)) return;

            bool unlocked = ArsenalIndustryBridge.IsCrossoverUnlocked(im);
            var attr = ArsenalOverhaulCore.TryGetAttr(im, IdPlateLivingChitin);
            if (attr == null) return;

            attr.hiddenItem = !unlocked;
            attr.generateItemInRoom = false; // 联动生物甲壳板只通过重工生物产线制造，不混入普通搜刮箱
            attr.generateItemInCoastFloat = 0f;

            string cn = unlocked && !string.IsNullOrEmpty(spec.DescCnLinked) ? spec.DescCnLinked : spec.DescCn;
            string en = unlocked && !string.IsNullOrEmpty(spec.DescEnLinked) ? spec.DescEnLinked : spec.DescEn;
            attr.itemDescription = cn;
            attr.modLocaleDescription = cn;
            RegisterBilingualLocale(spec.Guid, spec.RuntimeId, spec.NameCn, spec.NameEn, cn, en);
            ArsenalOverhaulCore.InvalidateDescCache(attr);
            try { attr.InvalidateDescriptionCache(); } catch { }
        }

        private static void RegisterStandaloneArmorRecipes(ItemManager im)
        {
            if (_recipesBuilt || im == null) return;
            _recipesBuilt = true;

            void AddStandaloneRecipe(int outId, float mins, float iq, float skill, params (int id, float count)[] ings)
            {
                if (outId <= 0) return;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, outId);
                if (attr == null || ArsenalOverhaulCore.HasCraftRecipeOnPlatform(attr, CraftPlatform.workbench)) return;
                var r = ArsenalOverhaulCore.CreateCustomCraftRecipe(
                    outId, CraftPlatform.workbench, 1, mins, iq, skill,
                    RecipeData.CraftAudioClipType.metalClip, ings);
                if (IsVestItem(outId) && r != null) r.outputBodyPartIndex = 1;
                ArsenalOverhaulCore.AppendCraftRecipeToAttr(attr, r);
                ArsenalOverhaulCore.AppendRecipeToGlobalList(im, r);
                attr.unlockByDefault = true;
                ArsenalOverhaulCore.RegisterAutoUnlock(outId);
                ArsenalOverhaulCore.InvalidateDescCache(attr);
            }

            // 独立模式仅允许工作台制作基础护具（4 内衬 + II级芳纶板 + III级陶瓷板 + GP-7 + PASGT）
            // 高阶终局军械/重甲/四目夜视/Altyn/M50 保持禁区搜刮，或安装 ZedIndustry 后由重工产线制造
            AddStandaloneRecipe(IdLinerClimateMesh, 20f, 1f, 2f, (18, 4f), (21, 2f));  // 布料+绳索
            AddStandaloneRecipe(IdLinerTraumaPad, 25f, 2f, 3f, (18, 4f), (23, 3f));    // 布料+塑料
            AddStandaloneRecipe(IdLinerStealthWeave, 26f, 2f, 3f, (18, 5f), (21, 3f)); // 布料+绳索
            AddStandaloneRecipe(IdLinerMagPouch, 28f, 3f, 4f, (18, 4f), (35, 2f));     // 布料+弹簧
            AddStandaloneRecipe(IdPlateAramidIi, 32f, 3f, 4f, (18, 6f), (23, 4f), (8, 2f));
            AddStandaloneRecipe(IdPlateCeramicIii, 42f, 4f, 5f, (8, 4f), (64, 2f), (23, 3f));
            AddStandaloneRecipe(IdMaskGp7, 30f, 3f, 4f, (23, 3f), (28, 2f), (29, 1f));
            AddStandaloneRecipe(IdHelmetPasgt, 35f, 3f, 4f, (8, 3f), (18, 4f), (23, 2f));
        }

        // ======================================================================
        // 5. 数据读取与战利品/权重查询助手
        // ======================================================================
        internal static bool IsArmorSystemItem(int itemId)
        {
            return _helmetById.ContainsKey(itemId) ||
                   _maskById.ContainsKey(itemId) ||
                   _cloakById.ContainsKey(itemId) ||
                   _vestByAnyId.ContainsKey(itemId) ||
                   _plateById.ContainsKey(itemId) ||
                   _linerById.ContainsKey(itemId);
        }

        internal static bool IsStandaloneCraftableArmorId(int itemId)
        {
            return itemId == IdLinerClimateMesh ||
                   itemId == IdLinerTraumaPad ||
                   itemId == IdLinerStealthWeave ||
                   itemId == IdLinerMagPouch ||
                   itemId == IdPlateAramidIi ||
                   itemId == IdPlateCeramicIii ||
                   itemId == IdMaskGp7 ||
                   itemId == IdHelmetPasgt;
        }

        internal static void OnAfterRefreshReloadTime(BasicRangedWeapon weapon, bool isMagazine)
        {
            if (weapon == null) return;
            float mul = GetEquippedReloadSpeedMultiplier(weapon);
            if (mul >= 0.999f) return;
            if (isMagazine)
                weapon.magazineReloadTime = Mathf.Max(0.25f, weapon.magazineReloadTime * mul);
            else
                weapon.eachBulletReloadTime = Mathf.Max(0.08f, weapon.eachBulletReloadTime * mul);
        }

        internal static bool IsVestItem(int itemId) => _vestByAnyId.ContainsKey(itemId);
        internal static bool TryGetVestSpec(int itemId, out VestSpec spec) => _vestByAnyId.TryGetValue(itemId, out spec);
        internal static bool TryGetHelmetSpec(int itemId, out HelmetSpec spec) => _helmetById.TryGetValue(itemId, out spec);
        internal static bool TryGetMaskSpec(int itemId, out MaskSpec spec) => _maskById.TryGetValue(itemId, out spec);
        internal static bool TryGetCloakSpec(int itemId, out CloakSpec spec) => _cloakById.TryGetValue(itemId, out spec);
        internal static bool TryGetPlateSpec(int itemId, out PlateSpec spec) => _plateById.TryGetValue(itemId, out spec);
        internal static bool TryGetLinerSpec(int itemId, out LinerSpec spec) => _linerById.TryGetValue(itemId, out spec);
        internal static bool TryGetPlateSpecByGuid(string guid, out PlateSpec spec) =>
            _plateByGuid.TryGetValue(guid ?? "", out spec);
        internal static bool TryGetLinerSpecByGuid(string guid, out LinerSpec spec) =>
            _linerByGuid.TryGetValue(guid ?? "", out spec);

        internal static Sprite GetIconSprite(int itemId) =>
            _iconSpriteById.TryGetValue(itemId, out var sp) ? sp : null;

        internal static IReadOnlyList<VestSpec> AllVests => _vests;
        internal static IReadOnlyList<PlateSpec> AllPlates => _plates;
        internal static IReadOnlyList<LinerSpec> AllLiners => _liners;

        internal static void CollectLootIdsByTier(int tier, List<int> dst, bool excludeVestsForMerchant = false)
        {
            if (dst == null || !IsRegistered) return;
            for (int i = 0; i < _helmets.Count; i++)
                if (_helmets[i].LootTier == tier && _helmets[i].RuntimeId > 10000) dst.Add(_helmets[i].RuntimeId);
            for (int i = 0; i < _masks.Count; i++)
                if (_masks[i].LootTier == tier && _masks[i].RuntimeId > 10000) dst.Add(_masks[i].RuntimeId);
            for (int i = 0; i < _cloaks.Count; i++)
                if (_cloaks[i].LootTier == tier && _cloaks[i].RuntimeId > 10000) dst.Add(_cloaks[i].RuntimeId);
            for (int i = 0; i < _vests.Count; i++)
            {
                if (_vests[i].LootTier == tier && _vests[i].BaseId > 10000)
                {
                    dst.Add(_vests[i].BaseId);
                    if (!excludeVestsForMerchant) dst.Add(_vests[i].TorsoId);
                }
            }
            for (int i = 0; i < _plates.Count; i++)
                if (!_plates[i].IsCrossover && _plates[i].LootTier == tier && _plates[i].RuntimeId > 10000) dst.Add(_plates[i].RuntimeId);
            for (int i = 0; i < _liners.Count; i++)
                if (_liners[i].LootTier == tier && _liners[i].RuntimeId > 10000) dst.Add(_liners[i].RuntimeId);
        }

        internal static void CollectMerchantBanIds(HashSet<int> banSet)
        {
            if (banSet == null || !IsRegistered) return;
            if (IdHelmetGpnvg18 > 10000) banSet.Add(IdHelmetGpnvg18);
            if (IdHelmetAltyn > 10000) banSet.Add(IdHelmetAltyn);
            if (IdVest6b43Base > 10000) { banSet.Add(IdVest6b43Base); banSet.Add(IdVest6b43Torso); }
            if (IdVestAvsBase > 10000) { banSet.Add(IdVestAvsBase); banSet.Add(IdVestAvsTorso); }
            if (IdPlateTitaniumIv > 10000) banSet.Add(IdPlateTitaniumIv);
            if (IdPlateLivingChitin > 10000) banSet.Add(IdPlateLivingChitin);
        }

        internal static void CollectEliteMerchantPriceIds(HashSet<int> eliteSet)
        {
            if (eliteSet == null || !IsRegistered) return;
            int[] ids = { IdHelmetFast, IdMaskM50, IdMaskMandible, IdCloakGhillie, IdVestJpcBase, IdVestJpcTorso, IdPlateLeadRad };
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] > 10000) eliteSet.Add(ids[i]);
        }

        internal static void CollectIndustryRecipeIds(List<(int itemId, CraftPlatform plat, float mins, float iq, float skill, (string guid, int fallbackId, float count)[] ings)> list)
        {
            if (list == null || !IsRegistered) return;
            list.Add((IdHelmetPasgt, CraftPlatform.workbench, 32f, 3f, 5f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 1f) }));
            list.Add((IdHelmetFast, CraftPlatform.advancedLathe, 48f, 5f, 7f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 3f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 2f), (ArsenalIndustryBridge.GUID_IND_DURALUMIN, 8, 1f) }));
            list.Add((IdHelmetGpnvg18, CraftPlatform.advancedLathe, 65f, 7f, 9f, new[] { (ArsenalIndustryBridge.GUID_IND_SILICON_WAFER, 28, 3f), (ArsenalIndustryBridge.GUID_IND_PCB_BOARD, 29, 2f), (ArsenalIndustryBridge.GUID_IND_NEURAL_BUNDLE, 1053, 1f), (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f) }));
            list.Add((IdHelmetAltyn, CraftPlatform.advancedLathe, 72f, 6f, 9f, new[] { (ArsenalIndustryBridge.GUID_IND_TITANIUM, 8, 3f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 3f), (ArsenalIndustryBridge.GUID_IND_SILICON_WAFER, 28, 1f) }));
            list.Add((IdMaskGp7, CraftPlatform.workbench, 26f, 3f, 5f, new[] { (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 2f), (ArsenalIndustryBridge.GUID_IND_SILICON_WAFER, 28, 1f) }));
            list.Add((IdMaskM50, CraftPlatform.ChemicalBench, 45f, 6f, 8f, new[] { (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 3f), (ArsenalIndustryBridge.GUID_IND_SILICON_WAFER, 28, 2f), (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f) }));
            list.Add((IdMaskMandible, CraftPlatform.workbench, 32f, 4f, 6f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 1f) }));
            list.Add((IdCloakGhillie, CraftPlatform.workbench, 38f, 4f, 6f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 3f), ("vanilla:18", 18, 4f), ("vanilla:21", 21, 3f) }));
            list.Add((IdCloakKevlar, CraftPlatform.workbench, 42f, 5f, 6f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 4f), (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 2f) }));

            list.Add((IdVestJpcBase, CraftPlatform.workbench, 45f, 4f, 6f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 4f), (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 2f), ("vanilla:35", 35, 2f) }));
            list.Add((IdVest6b43Base, CraftPlatform.advancedLathe, 75f, 6f, 8f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 6f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 4f), (ArsenalIndustryBridge.GUID_IND_TITANIUM, 8, 2f) }));
            list.Add((IdVestAvsBase, CraftPlatform.advancedLathe, 72f, 6f, 9f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 5f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 3f), (ArsenalIndustryBridge.GUID_IND_TITANIUM, 8, 2f) }));

            list.Add((IdPlateAramidIi, CraftPlatform.workbench, 26f, 3f, 4f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 3f), (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 1f) }));
            list.Add((IdPlateCeramicIii, CraftPlatform.simpleLathe, 36f, 4f, 6f, new[] { (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 2f), (ArsenalIndustryBridge.GUID_IND_DURALUMIN, 8, 2f), (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 1f) }));
            list.Add((IdPlateTitaniumIv, CraftPlatform.advancedLathe, 58f, 6f, 8f, new[] { (ArsenalIndustryBridge.GUID_IND_TITANIUM, 8, 3f), (ArsenalIndustryBridge.GUID_IND_TUNGSTEN_CARBIDE, 64, 2f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 2f) }));
            list.Add((IdPlateLeadRad, CraftPlatform.ChemicalBench, 44f, 5f, 7f, new[] { (ArsenalIndustryBridge.GUID_IND_LEAD_PLATE, 8, 3f), (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 2f), (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f) }));
            list.Add((IdPlateLivingChitin, CraftPlatform.ChemicalBench, 68f, 7f, 9f, new[] { (ArsenalIndustryBridge.GUID_IND_LIVING_CHITIN, 1050, 3f), (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 3f), (ArsenalIndustryBridge.GUID_IND_COMPOSITE_ARMOR_PLATE, 8, 2f), (ArsenalIndustryBridge.GUID_IND_FERRO_ACID_ENZYME, 1205, 1f) }));

            list.Add((IdLinerTraumaPad, CraftPlatform.workbench, 22f, 2f, 4f, new[] { (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 2f), (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 1f) }));
            list.Add((IdLinerMagPouch, CraftPlatform.workbench, 24f, 3f, 4f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f), ("vanilla:35", 35, 2f) }));
            list.Add((IdLinerClimateMesh, CraftPlatform.workbench, 20f, 2f, 3f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f), ("vanilla:18", 18, 2f) }));
            list.Add((IdLinerStealthWeave, CraftPlatform.workbench, 24f, 3f, 5f, new[] { (ArsenalIndustryBridge.GUID_IND_ARAMID_FIBER, 18, 2f), (ArsenalIndustryBridge.GUID_IND_VULCANIZED_RUBBER, 23, 1f) }));
        }

        // ======================================================================
        // 6. 槽位持久读写、装卸与修理 API
        // ======================================================================
        internal static bool TryGetInstalledPlate(ItemData vestData, out PlateSpec plate, out float dur)
        {
            plate = null;
            dur = 0f;
            if (vestData == null || !IsVestItem(vestData.itemId)) return false;

            string guid = SafeGetProp(vestData, PROP_PLATE_GUID);
            if (string.IsNullOrEmpty(guid) || !_plateByGuid.TryGetValue(guid, out plate)) return false;

            string durStr = SafeGetProp(vestData, PROP_PLATE_DUR);
            if (!float.TryParse(durStr, NumberStyles.Float, CultureInfo.InvariantCulture, out dur))
                dur = plate.MaxDur;
            dur = Mathf.Clamp(dur, 0f, plate.MaxDur);
            return true;
        }

        internal static bool TryGetInstalledLiner(ItemData vestData, out LinerSpec liner)
        {
            liner = null;
            if (vestData == null || !IsVestItem(vestData.itemId)) return false;
            string guid = SafeGetProp(vestData, PROP_LINER_GUID);
            return !string.IsNullOrEmpty(guid) && _linerByGuid.TryGetValue(guid, out liner);
        }

        internal static float GetEffectivePlateBonusDef(ItemData vestData)
        {
            if (!TryGetInstalledPlate(vestData, out var plate, out float dur)) return 0f;
            if (dur <= 0f) return 0f;
            float ratio = Mathf.Clamp01(dur / Mathf.Max(1f, plate.MaxDur));
            return plate.BonusDef * Mathf.Lerp(0.25f, 1.0f, ratio);
        }

        internal static int GetVestEffectiveNijTier(ItemData vestData)
        {
            if (!TryGetVestSpec(vestData != null ? vestData.itemId : -1, out var vs)) return 0;
            int nij = vs.BaseNijTier;
            if (TryGetInstalledPlate(vestData, out var plate, out float dur) && dur > 0f && plate.NijTier > nij)
            {
                nij = plate.NijTier;
            }
            return nij;
        }

        internal static void SavePlateSlot(ItemData vestData, PlateSpec plate, float dur)
        {
            if (vestData == null) return;
            if (plate == null)
            {
                SafeSetProp(vestData, PROP_PLATE_GUID, "");
                SafeSetProp(vestData, PROP_PLATE_DUR, "0");
            }
            else
            {
                SafeSetProp(vestData, PROP_PLATE_GUID, plate.Guid);
                SafeSetProp(vestData, PROP_PLATE_DUR, Mathf.Clamp(dur, 0f, plate.MaxDur).ToString("0.##", CultureInfo.InvariantCulture));
            }
        }

        internal static void SaveLinerSlot(ItemData vestData, LinerSpec liner)
        {
            if (vestData == null) return;
            SafeSetProp(vestData, PROP_LINER_GUID, liner != null ? liner.Guid : "");
        }

        internal static bool InstallPlateFromItem(
            HumanCharacterController player,
            ItemData vestData,
            ItemData plateItem,
            Il2CppSystem.Collections.Generic.List<InventoryData> invs,
            int carriedCount)
        {
            if (player == null || vestData == null || plateItem == null) return false;
            if (!IsVestItem(vestData.itemId) || !_plateById.TryGetValue(plateItem.itemId, out var newPlate)) return false;

            float incomingDur = plateItem.durability > 0f ? Mathf.Clamp(plateItem.durability, 1f, newPlate.MaxDur) : newPlate.MaxDur;
            PlateSpec oldPlate = null;
            float oldDur = 0f;
            if (TryGetInstalledPlate(vestData, out var curP, out float curD))
            {
                oldPlate = curP;
                oldDur = curD;
            }

            if (!TryConsumeExactItemInstance(plateItem, invs)) return false;

            if (oldPlate != null) ReturnPartToPlayer(player, oldPlate.RuntimeId, oldDur);
            SavePlateSlot(vestData, newPlate, incomingDur);
            RefreshPlayerAfterVestChange(player);
            return true;
        }

        internal static bool UninstallPlate(HumanCharacterController player, ItemData vestData)
        {
            if (player == null || vestData == null) return false;
            if (!TryGetInstalledPlate(vestData, out var oldPlate, out float oldDur)) return false;
            SavePlateSlot(vestData, null, 0f);
            ReturnPartToPlayer(player, oldPlate.RuntimeId, oldDur);
            RefreshPlayerAfterVestChange(player);
            return true;
        }

        internal static bool InstallLinerFromItem(
            HumanCharacterController player,
            ItemData vestData,
            ItemData linerItem,
            Il2CppSystem.Collections.Generic.List<InventoryData> invs)
        {
            if (player == null || vestData == null || linerItem == null) return false;
            if (!IsVestItem(vestData.itemId) || !_linerById.TryGetValue(linerItem.itemId, out var newLiner)) return false;

            LinerSpec oldLiner = null;
            if (TryGetInstalledLiner(vestData, out var curL)) oldLiner = curL;

            if (!TryConsumeExactItemInstance(linerItem, invs)) return false;
            if (oldLiner != null) ReturnPartToPlayer(player, oldLiner.RuntimeId, 100f);
            SaveLinerSlot(vestData, newLiner);
            RefreshPlayerAfterVestChange(player);
            return true;
        }

        internal static bool UninstallLiner(HumanCharacterController player, ItemData vestData)
        {
            if (player == null || vestData == null) return false;
            if (!TryGetInstalledLiner(vestData, out var oldLiner)) return false;
            SaveLinerSlot(vestData, null);
            ReturnPartToPlayer(player, oldLiner.RuntimeId, 100f);
            RefreshPlayerAfterVestChange(player);
            return true;
        }

        internal static bool TryRepairInstalledPlate(
            HumanCharacterController player,
            ItemData vestData,
            Il2CppSystem.Collections.Generic.List<InventoryData> invs,
            int carriedCount,
            out string feedback)
        {
            feedback = "";
            bool zh = LanguageRegistry.IsCurrentChinese();
            if (player == null || vestData == null) return false;
            if (!TryGetInstalledPlate(vestData, out var plate, out float curDur))
            {
                feedback = zh ? "当前背心未安装防弹插板。" : "No ballistic plate installed.";
                return false;
            }
            if (curDur >= plate.MaxDur - 0.1f)
            {
                feedback = zh ? "防弹插板耐久已满，无需修补。" : "Plate is already at full durability.";
                return false;
            }

            // 材料按 NIJ 级别动态设定，零白嫖：
            // II 级 / 防辐射板：布料x2 + 铁块x1
            // III 级陶瓷/生物板：合金零件x1 + 铁块x2 + 布料x2
            // IV 级钛钨板：合金零件x2 + 精密零件x2 + 铁块x2
            bool paid = false;
            if (plate.NijTier >= 4)
            {
                if (ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 64, 2f) &&
                    ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 29, 2f) &&
                    ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 8, 2f))
                {
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 64, 2f);
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 29, 2f);
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 8, 2f);
                    paid = true;
                }
                else
                {
                    feedback = zh ? "修补 IV 级板需：合金零件x2 + 精密零件x2 + 铁块x2" : "Requires: Alloy Parts x2 + Precision Parts x2 + Iron x2";
                }
            }
            else if (plate.NijTier == 3)
            {
                if (ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 64, 1f) &&
                    ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 8, 2f) &&
                    ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 18, 2f))
                {
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 64, 1f);
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 8, 2f);
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 18, 2f);
                    paid = true;
                }
                else
                {
                    feedback = zh ? "修补 III 级板需：合金零件x1 + 铁块x2 + 布料x2" : "Requires: Alloy Parts x1 + Iron x2 + Cloth x2";
                }
            }
            else
            {
                if (ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 18, 2f) &&
                    ArsenalWeaponAffixSystem.HasAccessibleMaterial(player, invs, carriedCount, 8, 1f))
                {
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 18, 2f);
                    ArsenalWeaponAffixSystem.ConsumeAccessibleMaterial(player, invs, carriedCount, 8, 1f);
                    paid = true;
                }
                else
                {
                    feedback = zh ? "修补 II 级/防化板需：布料x2 + 铁块x1" : "Requires: Cloth x2 + Iron x1";
                }
            }

            if (!paid) return false;
            SavePlateSlot(vestData, plate, plate.MaxDur);
            RefreshPlayerAfterVestChange(player);
            feedback = zh ? $"已修复【{plate.NameCn}】至 100%！" : $"Repaired [{plate.NameEn}] to 100%!";
            return true;
        }

        private static bool TryConsumeExactItemInstance(ItemData target, Il2CppSystem.Collections.Generic.List<InventoryData> invs)
        {
            if (target == null || invs == null) return false;
            for (int i = 0; i < invs.Count; i++)
            {
                var inv = invs[i];
                if (inv == null || inv.itemList == null) continue;
                for (int j = inv.itemList.Count - 1; j >= 0; j--)
                {
                    var it = inv.itemList[j];
                    if (it != null && it.Pointer == target.Pointer)
                    {
                        try
                        {
                            inv.RemoveItem(it, true);
                            inv.RefreshOccupyData();
                            inv.RefreshTotalItemWeight();
                            return true;
                        }
                        catch { }
                    }
                }
            }
            return false;
        }

        private static void ReturnPartToPlayer(HumanCharacterController player, int itemId, float dur)
        {
            var im = ItemManager.instance;
            if (im == null || player == null || itemId < 1) return;
            var attr = ArsenalOverhaulCore.TryGetAttr(im, itemId);
            if (attr == null) return;
            var item = im.GetRandomDataByAttr(attr, false, false);
            if (item == null) return;
            item.itemNumberFloat = 1f;
            item.durability = Mathf.Clamp(dur, 1f, 100f);

            var eq = player.characterData != null ? player.characterData.characterEquipmentData : null;
            var bagInv = eq != null && eq.backpackItemData != null ? eq.backpackItemData.inventoryData : null;
            bool ok = (bagInv != null && bagInv.TryAddItem(item, true, true)) ||
                      (player.characterData != null && player.characterData.inventoryData != null && player.characterData.inventoryData.TryAddItem(item, true, true)) ||
                      player.AddItemToCharacter(item, true);
            if (!ok)
            {
                try
                {
                    sbyte zl = player.characterData != null ? player.characterData.zLevel : (sbyte)0;
                    GameController.instance?.DropItemByPlayer(item, (Vector2)player.transform.position, 0f, 0f, 0, zl);
                }
                catch { }
            }
        }

        private static void RefreshPlayerAfterVestChange(HumanCharacterController player)
        {
            if (player == null) return;
            try { player.RefreshEquipmentGains(); } catch { }
            try { GameController.instance?.RefreshInventoryPanels(); } catch { }
            try { ItemManager.ClearItemDataSpriteCache(); } catch { }
        }

        // ======================================================================
        // 7. F8 / Shift+F8 测试包发放列表支持
        // ======================================================================
        internal static void AppendArmorTestKitItems(ItemManager im, List<ItemData> manifest, bool crossoverOnly)
        {
            if (!IsSystemEnabled || !IsRegistered || im == null || manifest == null) return;

            if (crossoverOnly)
            {
                if (ArsenalIndustryBridge.IsCrossoverUnlocked(im) && IdPlateLivingChitin > 0)
                {
                    var p = Phase2PilotContent.CreateMintItem(im, IdPlateLivingChitin, 1f);
                    if (p != null) { p.durability = 100f; manifest.Add(p); }
                }
                return;
            }

            void AddCustomItem(int id, float dur = 100f)
            {
                if (id <= 0) return;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                if (attr == null) return;
                var it = im.GetRandomDataByAttr(attr, false, false);
                if (it == null) return;
                it.itemNumberFloat = 1f;
                it.durability = dur;
                manifest.Add(it);
            }

            for (int i = 0; i < _helmets.Count; i++) AddCustomItem(_helmets[i].RuntimeId);
            for (int i = 0; i < _masks.Count; i++) AddCustomItem(_masks[i].RuntimeId);
            for (int i = 0; i < _cloaks.Count; i++) AddCustomItem(_cloaks[i].RuntimeId);
            for (int i = 0; i < _vests.Count; i++)
            {
                // 明确使用 BaseId 实例化后再转为 TorsoId (%10==1)，与真实搜刮相同
                var attr = ArsenalOverhaulCore.TryGetAttr(im, _vests[i].BaseId);
                if (attr == null) continue;
                var vest = im.GetRandomDataByAttr(attr, false, false);
                if (vest == null) continue;
                vest.itemId = _vests[i].TorsoId;
                vest.itemNumberFloat = 1f;
                vest.durability = 100f;
                manifest.Add(vest);
            }
            for (int i = 0; i < _plates.Count; i++)
            {
                if (!_plates[i].IsCrossover) AddCustomItem(_plates[i].RuntimeId);
            }
            for (int i = 0; i < _liners.Count; i++) AddCustomItem(_liners[i].RuntimeId);
        }

        internal static void CollectArmorSupplyEntries(
            Action<int, string, string, string, Sprite, bool, bool> addEntry,
            bool includeCrossover)
        {
            if (addEntry == null || !IsRegistered) return;
            bool zh = LanguageRegistry.IsCurrentChinese();

            for (int i = 0; i < _vests.Count; i++)
            {
                var v = _vests[i];
                if (v.TorsoId < 1) continue;
                addEntry(
                    v.TorsoId,
                    "armor",
                    zh ? v.NameCn : v.NameEn,
                    zh ? v.DescCn : v.DescEn,
                    GetIconSprite(v.TorsoId),
                    true,
                    false);
            }
            for (int i = 0; i < _helmets.Count; i++)
            {
                var h = _helmets[i];
                if (h.RuntimeId < 1) continue;
                addEntry(
                    h.RuntimeId,
                    "armor",
                    zh ? h.NameCn : h.NameEn,
                    zh ? h.DescCn : h.DescEn,
                    GetIconSprite(h.RuntimeId),
                    false,
                    false);
            }
            for (int i = 0; i < _masks.Count; i++)
            {
                var m = _masks[i];
                if (m.RuntimeId < 1) continue;
                addEntry(
                    m.RuntimeId,
                    "armor",
                    zh ? m.NameCn : m.NameEn,
                    zh ? m.DescCn : m.DescEn,
                    GetIconSprite(m.RuntimeId),
                    false,
                    false);
            }
            for (int i = 0; i < _cloaks.Count; i++)
            {
                var c = _cloaks[i];
                if (c.RuntimeId < 1) continue;
                addEntry(
                    c.RuntimeId,
                    "armor",
                    zh ? c.NameCn : c.NameEn,
                    zh ? c.DescCn : c.DescEn,
                    GetIconSprite(c.RuntimeId),
                    false,
                    false);
            }
            for (int i = 0; i < _plates.Count; i++)
            {
                var p = _plates[i];
                if (p.RuntimeId < 1) continue;
                if (p.IsCrossover && !includeCrossover) continue;
                string desc = p.IsCrossover && includeCrossover && !string.IsNullOrEmpty(p.DescCnLinked)
                    ? (zh ? p.DescCnLinked : p.DescEnLinked)
                    : (zh ? p.DescCn : p.DescEn);
                addEntry(
                    p.RuntimeId,
                    "plates",
                    zh ? p.NameCn : p.NameEn,
                    desc,
                    GetIconSprite(p.RuntimeId),
                    false,
                    false);
            }
            for (int i = 0; i < _liners.Count; i++)
            {
                var l = _liners[i];
                if (l.RuntimeId < 1) continue;
                addEntry(
                    l.RuntimeId,
                    "plates",
                    zh ? l.NameCn : l.NameEn,
                    zh ? l.DescCn : l.DescEn,
                    GetIconSprite(l.RuntimeId),
                    false,
                    false);
            }
        }

        internal static ItemData CreateArmorSupplyItem(ItemManager im, int itemId)
        {
            if (im == null || itemId < 1) return null;
            if (TryGetVestSpec(itemId, out var vs))
            {
                var attr = ArsenalOverhaulCore.TryGetAttr(im, vs.BaseId);
                if (attr == null) return null;
                var vest = im.GetRandomDataByAttr(attr, false, false);
                if (vest == null) return null;
                vest.itemId = vs.TorsoId;
                vest.itemNumberFloat = 1f;
                vest.durability = 100f;
                SavePlateSlot(vest, null, 0f);
                return vest;
            }
            else
            {
                var attr = ArsenalOverhaulCore.TryGetAttr(im, itemId);
                if (attr == null) return null;
                var it = im.GetRandomDataByAttr(attr, false, false);
                if (it == null) return null;
                it.itemNumberFloat = 1f;
                it.durability = TryGetPlateSpec(itemId, out var plate) ? plate.MaxDur : 100f;
                return it;
            }
        }

        // ======================================================================
        // 8. 原版外观、物品生成、数值与战斗 Harmony 钩子入口
        // ======================================================================
        internal static void OnAfterGetRandomDataByAttr(ItemAttr attr, ref ItemData __result)
        {
            if (attr == null || __result == null || !IsRegistered) return;
            if (!_vestByAnyId.TryGetValue(attr.itemId, out var vest)) return;

            if (__result.itemId != vest.TorsoId)
            {
                __result.itemId = vest.TorsoId;
            }

            // 野生/搜刮掉落背心小概率预带对应等级的防弹插板（非满耐久），增加真实战利品开箱感
            if (string.IsNullOrEmpty(SafeGetProp(__result, PROP_PLATE_GUID)) && UnityEngine.Random.value < 0.30f)
            {
                PlateSpec chosen = _plates[0];
                if (vest.Guid == GUID_VEST_6B43 || vest.Guid == GUID_VEST_AVS)
                {
                    chosen = UnityEngine.Random.value < 0.30f ? _plates[2] : _plates[1];
                }
                else if (UnityEngine.Random.value < 0.35f)
                {
                    chosen = _plates[1];
                }
                float randDur = Mathf.Round(UnityEngine.Random.Range(45f, 92f));
                SavePlateSlot(__result, chosen, randDur);
            }
        }

        internal static bool OnBeforeGetClothingSprite(int itemId, ref Sprite __result)
        {
            if (!IsRegistered) return true;
            if ((_vestByAnyId.ContainsKey(itemId) || _hatWornById.ContainsKey(itemId)) &&
                _iconSpriteById.TryGetValue(itemId, out var sp) && sp != null)
            {
                __result = sp;
                return false;
            }
            return true;
        }

        internal static bool OnBeforeGetHumanClothingSheetSprites(int itemId, ref Il2CppReferenceArray<Sprite> __result)
        {
            if (!IsRegistered) return true;
            if (_vestSheetById.TryGetValue(itemId, out var sheet) && sheet != null)
            {
                __result = sheet;
                return false;
            }
            if (_hatSheetById.TryGetValue(itemId, out var hatSheet) && hatSheet != null)
            {
                __result = hatSheet;
                return false;
            }
            return true;
        }

        internal static void OnAfterRefreshWornHatSprites(HumanCharacterController human, ItemData itemData)
        {
            if (!IsRegistered || human == null || itemData == null) return;
            if (!_hatWornById.TryGetValue(itemData.itemId, out var pair)) return;

            try
            {
                human.hatSprite = pair.front;
                human.hatBackSprite = pair.back;
                if (human.hatSR != null)
                {
                    bool backFacing = false;
                    try
                    {
                        backFacing = human.lookPitchAngle > 0f ||
                                     (human.torseSR != null && human.torseSR.sprite == human.torseBackSprite);
                    }
                    catch { }
                    human.hatSR.sprite = backFacing ? pair.back : pair.front;
                    human.BindMainTex(human.hatSR);
                }
                OnAfterRefreshOrdinaryHatScale(human);

                if (human.isPlayer)
                {
                    _lastBoundHelmetSpritePtr = IntPtr.Zero;
                    if (_lastLoggedHelmetEquipId != itemData.itemId)
                    {
                        _lastLoggedHelmetEquipId = itemData.itemId;
                        ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 头盔帽子槽外观同步: hatItemId={itemData.itemId}");
                    }
                }
            }
            catch { }
        }

        internal static void OnAfterRefreshOrdinaryHatScale(HumanCharacterController human)
        {
            if (!IsRegistered || human == null || human.characterData == null) return;
            var eq = human.characterData.characterEquipmentData;
            if (eq == null || eq.hatItemData == null || !_hatWornById.ContainsKey(eq.hatItemData.itemId)) return;

            try
            {
                var tf = human.scaledHatTransform ?? human.hatTransform;
                if (tf != null)
                {
                    var baseScale = human.unscaledHatLocalScale;
                    if (baseScale.sqrMagnitude > 0.001f)
                    {
                        float sign = tf.localScale.x < 0f ? -1f : 1f;
                        tf.localScale = new Vector3(Mathf.Abs(baseScale.x) * sign, baseScale.y, baseScale.z);
                    }
                    else
                    {
                        var s = tf.localScale;
                        if (Mathf.Abs(Mathf.Abs(s.x) - 1f) > 0.01f || Mathf.Abs(s.y - 1f) > 0.01f)
                        {
                            tf.localScale = new Vector3(s.x < 0f ? -1f : 1f, 1f, 1f);
                        }
                    }
                }
            }
            catch { }
        }

        internal static void OnAfterRefreshWornHeadDecorationSprites(HumanCharacterController human, ItemData itemData)
        {
            if (!IsRegistered || human == null || itemData == null) return;
            if (!_helmetWornById.TryGetValue(itemData.itemId, out var pair)) return;

            try
            {
                var hdObj = human.headDecorationObject;
                if (hdObj == null)
                {
                    if (_lastLoggedHelmetEquipId != itemData.itemId)
                    {
                        _lastLoggedHelmetEquipId = itemData.itemId;
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 头盔挂载点 headDecorationObject 为空 (itemId={itemData.itemId})");
                    }
                    return;
                }

                if (!hdObj.activeSelf) hdObj.SetActive(true);
                var hat = hdObj.GetComponent<CharacterSpecialAttachment_Hat>();
                if (hat != null && (hat.hatSprites == null || hat.hatSprites.Length < 2))
                {
                    var arr = new Il2CppReferenceArray<Sprite>(2);
                    arr[0] = pair.front;
                    arr[1] = pair.back;
                    hat.hatSprites = arr;
                }

                Il2CppReferenceArray<SpriteRenderer> hatSrs = hat != null ? hat.spriteRenderers : null;
                var childSrs = (hatSrs == null || hatSrs.Length == 0) ? hdObj.GetComponentsInChildren<SpriteRenderer>(true) : null;
                int srCount = (hatSrs != null && hatSrs.Length > 0) ? hatSrs.Length : (childSrs != null ? childSrs.Length : 0);

                bool backFacing = false;
                try { backFacing = human.lookPitchAngle > 0f; } catch { }
                int topOrder = 0;
                try { topOrder = human.HeadgearTopSortingOrder; } catch { }

                int firstOrder = 0;
                for (int i = 0; i < srCount; i++)
                {
                    var sr = (hatSrs != null && hatSrs.Length > 0) ? hatSrs[i] : childSrs[i];
                    if (sr == null) continue;
                    sr.sprite = backFacing ? pair.back : pair.front;
                    if (topOrder > 0 && sr.sortingOrder < topOrder) sr.sortingOrder = topOrder;
                    human.BindMainTex(sr);
                    if (firstOrder == 0) firstOrder = sr.sortingOrder;
                }

                if (human.isPlayer)
                {
                    _lastBoundHelmetSpritePtr = IntPtr.Zero;
                    if (_lastLoggedHelmetEquipId != itemData.itemId)
                    {
                        _lastLoggedHelmetEquipId = itemData.itemId;
                        int hideMode = 0;
                        try { hideMode = human.HeadgearHiddenMode; } catch { }
                        ZedArsenalPlugin.LogSource?.LogInfo(
                            $"[ZedArsenal] 头盔外观同步: itemId={itemData.itemId}, renderers={srCount}, sortingOrder={firstOrder}, headgearHiddenMode={hideMode}");
                    }
                }
            }
            catch { }
        }

        internal static void OnAfterRefreshWornFaceMaskSprites(HumanCharacterController human, ItemData itemData)
        {
            if (!IsRegistered || human == null || itemData == null) return;
            if (!_maskWornById.TryGetValue(itemData.itemId, out var pair)) return;
            if (pair.front == null || pair.back == null) return;

            try
            {
                human.faceMaskSprite = pair.front;
                human.faceMaskBackSprite = pair.back;
                if (human.faceMaskSR != null)
                {
                    bool backFacing = false;
                    try { backFacing = human.lookPitchAngle > 0f; } catch { }
                    human.faceMaskSR.sprite = backFacing ? pair.back : pair.front;
                    human.BindMainTex(human.faceMaskSR);
                }
            }
            catch { }
        }

        internal static void OnAfterRefreshWornCloakSprites(HumanCharacterController human, ItemData itemData)
        {
            if (!IsRegistered || human == null || itemData == null) return;
            if (!_cloakTexById.TryGetValue(itemData.itemId, out var cloakTex) || cloakTex == null) return;

            try
            {
                if (human.proceduralCloak != null)
                {
                    human.proceduralCloak.SetTexture(cloakTex);
                    return;
                }
                if (human.cloakObject != null)
                {
                    var cloaks = human.cloakObject.GetComponentsInChildren<ProceduralCloak>(true);
                    if (cloaks != null)
                    {
                        for (int i = 0; i < cloaks.Length; i++)
                        {
                            var ck = cloaks[i];
                            if (ck == null) continue;
                            ck.SetTexture(cloakTex);
                            var mr = ck.GetComponent<MeshRenderer>();
                            if (mr != null)
                            {
                                try { UnifiedSilhouetteMask.InjectMaskClass(mr, true, cloakTex); } catch { }
                            }
                        }
                    }
                }
            }
            catch { }
        }

        internal static void PushEquipHumanContext(HumanCharacterController human)
        {
            if (_equipHumanStack == null) _equipHumanStack = new Stack<HumanCharacterController>(4);
            _equipHumanStack.Push(human);
        }

        internal static void PopEquipHumanContext()
        {
            if (_equipHumanStack != null && _equipHumanStack.Count > 0)
            {
                _equipHumanStack.Pop();
            }
        }

        internal static void OnAfterGetArmorPoints(ItemData itemData, ref float __result)
        {
            if (!IsSystemEnabled || !IsRegistered || itemData == null) return;
            if (_equipHumanStack != null && _equipHumanStack.Count > 0)
            {
                var human = _equipHumanStack.Peek();
                if (human != null && !human.isPlayer && IsNemesisLoaded) return; // 反海绵怪防叠加铁律
            }

            float bonus = GetEffectivePlateBonusDef(itemData);
            if (bonus > 0f)
            {
                __result = Mathf.Clamp(__result + bonus, 0f, 120f);
            }
        }

        internal static void OnAfterRefreshEquipmentGains(HumanCharacterController human)
        {
            if (!IsSystemEnabled || !IsRegistered || human == null) return;
            if (!human.isPlayer && IsNemesisLoaded) return;

            var vests = CollectWornVests(human);
            if (vests.Count == 0) return;

            float hpRegenAdd = 0f;
            float stamRegenAdd = 0f;
            float radPassMul = 1f;

            for (int i = 0; i < vests.Count; i++)
            {
                var v = vests[i];
                if (TryGetInstalledPlate(v, out var p, out float dur) && dur > 0f)
                {
                    hpRegenAdd += p.HpRegen;
                    if (p.RadPassScale < 1f) radPassMul *= p.RadPassScale;
                }
                if (TryGetInstalledLiner(v, out var l))
                {
                    stamRegenAdd += l.StaminaRegenBonus;
                }
            }

            if (hpRegenAdd > 0f)
            {
                human.m_equipHpRegenPerSecond += hpRegenAdd;
                if (human.characterData != null) human.characterData.equipHpRegenPerSecond = human.m_equipHpRegenPerSecond;
            }
            if (Mathf.Abs(stamRegenAdd) > 0.001f)
            {
                human.m_equipStaminaRegenPerSecond += stamRegenAdd;
                if (human.characterData != null) human.characterData.equipStaminaRegenPerSecond = human.m_equipStaminaRegenPerSecond;
            }
            if (radPassMul < 0.999f)
            {
                float remainPass = Mathf.Clamp01(1f - human.equipRadiationProtection);
                remainPass *= Mathf.Clamp(radPassMul, 0.1f, 1f);
                human.equipRadiationProtection = Mathf.Clamp01(1f - remainPass);
            }
        }

        internal static void OnAfterGetItemTotalWeight(ItemData item, ref float __result)
        {
            if (!IsRegistered || item == null) return;
            if (!TryGetVestSpec(item.itemId, out var vestSpec)) return;

            float extra = 0f;
            if (TryGetInstalledPlate(item, out var plate, out _))
            {
                extra += plate.Weight * vestSpec.PlateWeightScale;
            }
            if (TryGetInstalledLiner(item, out var liner))
            {
                extra += liner.Weight;
            }
            if (extra > 0f) __result += extra;
        }

        internal static void OnAfterGetStealthSightScale(HumanCharacterController human, ref float __result)
        {
            if (!IsSystemEnabled || !IsRegistered || human == null || human.characterData == null) return;
            var eq = human.characterData.characterEquipmentData;
            if (eq == null) return;

            float scale = 1f;
            if (eq.cloakItemData != null && _cloakById.TryGetValue(eq.cloakItemData.itemId, out var cloak))
            {
                scale *= cloak.StealthSightScale;
            }
            var vests = CollectWornVests(human);
            for (int i = 0; i < vests.Count; i++)
            {
                if (TryGetInstalledLiner(vests[i], out var liner) && liner.StealthSightScale < 1f)
                {
                    scale *= liner.StealthSightScale;
                }
            }
            if (scale < 0.999f)
            {
                __result = Mathf.Max(0.45f, __result * scale);
            }
        }

        internal static void OnAfterGetClothingHazardDamageMultiplier(HumanCharacterController human, ClothingHazard hazard, ref float __result)
        {
            if (!IsSystemEnabled || !IsRegistered || human == null || human.characterData == null) return;
            if (!human.isPlayer && IsNemesisLoaded) return;
            var eq = human.characterData.characterEquipmentData;
            if (eq == null) return;

            float mul = 1f;
            if (eq.faceMaskItemData != null && _maskById.TryGetValue(eq.faceMaskItemData.itemId, out var mask))
            {
                if (hazard == ClothingHazard.Acid) mul *= mask.AcidMul;
                else if (hazard == ClothingHazard.PoisonSmoke) mul *= mask.PoisonMul;
            }
            var vests = CollectWornVests(human);
            for (int i = 0; i < vests.Count; i++)
            {
                if (TryGetInstalledPlate(vests[i], out var p, out float dur) && dur > 0f)
                {
                    if (hazard == ClothingHazard.Acid) mul *= p.AcidMul;
                    else if (hazard == ClothingHazard.PoisonSmoke) mul *= p.PoisonMul;
                }
            }
            if (Mathf.Abs(mul - 1f) > 0.001f)
            {
                __result = Mathf.Max(0.15f, __result * mul);
            }
        }

        internal static float GetEquippedReloadSpeedMultiplier(BasicRangedWeapon weapon)
        {
            if (!IsSystemEnabled || !IsRegistered || weapon == null || weapon.character == null) return 1f;
            var human = weapon.character.TryCast<HumanCharacterController>();
            if (human == null) return 1f;

            var vests = CollectWornVests(human);
            for (int i = 0; i < vests.Count; i++)
            {
                if (TryGetInstalledLiner(vests[i], out var liner) && liner.ReloadTimeMul < 0.999f)
                {
                    return liner.ReloadTimeMul;
                }
            }
            return 1f;
        }

        // ======================================================================
        // 9. 弹丸穿甲记录 & NIJ vs AP + 词条封顶 + 插板损耗核心战斗钩子
        // ======================================================================
        internal static void OnBulletInit(BasicBullet bullet)
        {
            if (bullet == null) return;

            int finalPen = Math.Max(0, bullet.penetrateTime);
            int basePen = finalPen;
            var fw = bullet.fireWeapon;
            var attr = fw != null ? fw.weaponAttr : null;
            if (attr != null)
            {
                if (ArsenalOverhaulCore.TryGetPenetrationSpec(attr.itemId, out int specPen, out _))
                {
                    basePen = specPen;
                }
                else
                {
                    int affixPen = fw != null ? Math.Max(0, fw.affixPenetrateInt) : 0;
                    int customAp = (fw != null && fw.weaponData != null && ArsenalWeaponAffixSystem.HasApBoostAffix(fw.weaponData)) ? 1 : 0;
                    basePen = Math.Max(0, finalPen - affixPen - customAp);
                }
            }

            int extraPen = Math.Max(0, finalPen - basePen);
            int effectiveAp = basePen + Math.Min(extraPen, 1); // 词条与特技最多允许跨升 +1 档！
            int overflowPen = Math.Max(0, extraPen - 1);       // 溢出穿透转化为破板磨损！

            if (_bulletPenMap.Count > 512) _bulletPenMap.Clear();
            _bulletPenMap[bullet.Pointer] = new BulletPenRecord(basePen, extraPen, effectiveAp, overflowPen);
        }

        internal static void PushBulletHitContext(BasicBullet bullet)
        {
            if (_activeBulletPenStack == null) _activeBulletPenStack = new Stack<BulletPenRecord>(4);
            if (bullet != null && _bulletPenMap.TryGetValue(bullet.Pointer, out var rec))
            {
                // 延迟到子弹销毁再清理，避免穿透第 1 名目标后命中第 2 名目标丢失穿甲封顶记录
                _activeBulletPenStack.Push(rec);
            }
            else
            {
                int pen = bullet != null ? Math.Max(0, bullet.penetrateTime) : 0;
                _activeBulletPenStack.Push(new BulletPenRecord(pen, 0, pen, 0));
            }
        }

        internal static void PopBulletHitContext()
        {
            if (_activeBulletPenStack != null && _activeBulletPenStack.Count > 0)
            {
                _activeBulletPenStack.Pop();
            }
        }

        internal static void OnBulletDestroy(BasicBullet bullet)
        {
            if (bullet != null)
            {
                _bulletPenMap.Remove(bullet.Pointer);
            }
        }

        /// <summary>
        /// 供外部模组在受击帧内零耦合查询当前命中子弹的封顶有效穿甲档位（无活跃子弹上下文返回 -1）。
        /// </summary>
        public static int GetActiveBulletEffectiveAp()
        {
            if (_activeBulletPenStack != null && _activeBulletPenStack.Count > 0)
            {
                return _activeBulletPenStack.Peek().EffectiveAp;
            }
            return -1;
        }

        internal static void OnBeforeHumanOnHit(
            HumanCharacterController human,
            ref float damage,
            Vector2 hitPoint,
            Vector2 force,
            CharacterBodyPart part)
        {
            if (!IsSystemEnabled || !IsRegistered || human == null || damage <= 0.05f) return;

            if (human.isPlayer) _lastPlayerHitUnscaled = Time.unscaledTime;

            // 反海绵怪防叠加铁律：加载《天谴强敌》后绝不给非玩家敌对人类叠加 2.0 减伤或拦截
            if (!human.isPlayer && IsNemesisLoaded) return;

            bool hasBullet = _activeBulletPenStack != null && _activeBulletPenStack.Count > 0;
            var penRec = hasBullet ? _activeBulletPenStack.Peek() : new BulletPenRecord(0, 0, 0, 0);
            int effectiveAp = penRec.EffectiveAp;
            int overflowPen = penRec.OverflowPen;

            bool isHeadHit = IsPartInArray(human.headBodyparts, part);
            bool isTorsoHit = !isHeadHit && IsPartInArray(human.torseBodyparts, part);
            bool isBackHit = false;
            try
            {
                Vector2 dirFromAttacker = ((Vector2)human.transform.position - hitPoint);
                if (dirFromAttacker.sqrMagnitude > 0.001f && human.lookDirection.sqrMagnitude > 0.001f)
                {
                    isBackHit = Vector2.Dot(dirFromAttacker.normalized, human.lookDirection.normalized) > 0.25f;
                }
            }
            catch { }

            var eq = human.characterData != null ? human.characterData.characterEquipmentData : null;

            // 1. 头部：Altyn 面罩开合差异 + 重金属跳弹反馈 + 半脸护面甲
            if (isHeadHit && eq != null)
            {
                if (human.isPlayer && TryGetWornCustomHelmet(human, out var altynData, out var altynSpec) &&
                    altynSpec != null && altynSpec.Guid == GUID_HELMET_ALTYN)
                {
                    bool isNewHatSlot = (altynData.itemId == altynSpec.HatId);
                    if (!_altynVisorDown)
                    {
                        // 抬起面罩：失去面盾保护，回调至基础钢盔层（旧头饰饰品栏 0.62/0.34；新头盔栏按 1.55x）
                        damage *= isNewHatSlot ? 1.55f : (0.62f / 0.34f);
                    }
                    else
                    {
                        if (altynData.durability > 0f &&
                            Time.unscaledTime - _lastRicochetSfxUnscaled >= 0.12f)
                        {
                            _lastRicochetSfxUnscaled = Time.unscaledTime;
                            ArsenalArmorAudio.PlayAltynRicochetHitSound();
                        }
                        if (hasBullet && effectiveAp >= 5)
                        {
                            damage *= 1.15f; // 超重 5 级穿透击穿 NIJ IV 阿尔金面罩
                        }
                        else if (isNewHatSlot && altynData.durability > 0f)
                        {
                            damage *= 0.65f; // 新帽子槽位下放下电焊面罩的额外 NIJ IV 面盾防护
                        }
                    }
                }
                if (eq.faceMaskItemData != null && eq.faceMaskItemData.itemId == IdMaskMandible && eq.faceMaskItemData.durability > 0f)
                {
                    if (!hasBullet || effectiveAp <= 1)
                    {
                        damage *= 0.85f;
                        eq.faceMaskItemData.durability = Mathf.Max(0f, eq.faceMaskItemData.durability - (1.8f + damage * 0.04f));
                    }
                }
            }

            // 2. 背部凯夫拉防破片披肩
            if (eq != null && eq.cloakItemData != null && eq.cloakItemData.itemId == IdCloakKevlar && eq.cloakItemData.durability > 0f)
            {
                if (isBackHit || force.magnitude >= 14f)
                {
                    damage *= 0.84f;
                    eq.cloakItemData.durability = Mathf.Max(0f, eq.cloakItemData.durability - 2.2f);
                }
            }

            // 3. 躯干（及一般打击兜底）：模块化背心防弹插板 NIJ vs AP 裁决 + 损耗替伤 + 钝伤缓冲内衬
            if (!isHeadHit && (isTorsoHit || part == null))
            {
                var vests = CollectWornVests(human);
                for (int i = 0; i < vests.Count; i++)
                {
                    var vest = vests[i];
                    bool hasLiner = TryGetInstalledLiner(vest, out var liner);
                    if (!TryGetInstalledPlate(vest, out var plate, out float dur) || dur <= 0f)
                    {
                        if (hasLiner && liner.BluntDamageMul < 1f) damage *= liner.BluntDamageMul;
                        continue;
                    }

                    // 溢出的穿甲词条加快碎甲（每点溢出 +12%，封顶 +36%）
                    float overflowWearMul = 1f + 0.12f * Mathf.Clamp(overflowPen, 0, 3);
                    float baseWear = Mathf.Max(1.4f, damage * 0.085f) * plate.WearMult * overflowWearMul;
                    float dmgScale = 1f;

                    if (hasBullet)
                    {
                        bool defeated;
                        if (plate.NijTier == 2)
                        {
                            defeated = effectiveAp >= 2;
                            if (!defeated) dmgScale = effectiveAp == 0 ? 0.72f : 0.90f;
                        }
                        else if (plate.NijTier == 3)
                        {
                            defeated = effectiveAp >= 4;
                            if (effectiveAp <= 2) dmgScale = 0.68f;
                            else if (effectiveAp == 3) { dmgScale = 0.92f; baseWear *= 1.85f; }
                        }
                        else // NIJ IV
                        {
                            defeated = effectiveAp >= 5;
                            if (effectiveAp <= 3) dmgScale = 0.64f;
                            else if (effectiveAp == 4) { dmgScale = 0.86f; baseWear *= 1.85f; }
                        }

                        if (defeated)
                        {
                            dmgScale = 1.12f;
                            baseWear *= 2.25f;
                        }
                    }
                    else
                    {
                        // 近战与破片稳挡，内衬再减钝伤
                        dmgScale = plate.NijTier >= 4 ? 0.76f : (plate.NijTier == 3 ? 0.80f : 0.85f);
                    }

                    if (hasLiner && liner.BluntDamageMul < 1f)
                    {
                        dmgScale *= liner.BluntDamageMul;
                    }
                    // 单次防御保底红线，绝不免伤成零
                    damage *= Mathf.Clamp(dmgScale, 0.56f, 1.15f);

                    float nextDur = Mathf.Max(0f, dur - baseWear);
                    SavePlateSlot(vest, plate, nextDur);
                    if (nextDur <= 0f)
                    {
                        if (human.isPlayer && Time.frameCount != _lastPlayerMaxDurWarningFrame)
                        {
                            _lastPlayerMaxDurWarningFrame = Time.frameCount;
                            bool zh = LanguageRegistry.IsCurrentChinese();
                            SystemNotificationPanel.ShowNotificationSafe(
                                zh ? $"【护甲警报】{plate.NameCn} 已击碎！请按 Shift+B 更换或修补插板。"
                                   : $"[Armor Alert] {plate.NameEn} shattered! Press Shift+B to swap or repair.",
                                true);
                        }
                        try { human.RefreshEquipmentGains(); } catch { }
                    }
                    break;
                }
            }
        }

        // ======================================================================
        // 10. 每帧状态维护（GPNVG-18 L/Shift+L / Altyn Shift+K / 写实音频节律 / 活体板自愈）
        // ======================================================================
        internal static bool TryGetWornCustomHelmet(HumanCharacterController human, out ItemData helmetData, out HelmetSpec spec)
        {
            helmetData = null;
            spec = null;
            if (!IsRegistered || human == null || human.characterData == null) return false;
            var eq = human.characterData.characterEquipmentData;
            if (eq == null) return false;

            if (eq.hatItemData != null && _helmetById.TryGetValue(eq.hatItemData.itemId, out spec))
            {
                helmetData = eq.hatItemData;
                return true;
            }
            if (eq.headDecorationItemData != null && _helmetById.TryGetValue(eq.headDecorationItemData.itemId, out spec))
            {
                helmetData = eq.headDecorationItemData;
                return true;
            }
            return false;
        }

        internal static bool IsWearingGpnvg18(HumanCharacterController human)
        {
            return TryGetWornCustomHelmet(human, out var hd, out var spec) &&
                   hd != null && spec != null && spec.Guid == GUID_HELMET_GPNVG18 &&
                   hd.durability > 0f;
        }

        internal static bool IsWearingAltyn(HumanCharacterController human)
        {
            return TryGetWornCustomHelmet(human, out _, out var spec) &&
                   spec != null && spec.Guid == GUID_HELMET_ALTYN;
        }

        internal static float GetAltynDurabilityRatio(HumanCharacterController human)
        {
            if (!TryGetWornCustomHelmet(human, out var hd, out var spec) ||
                hd == null || spec == null || spec.Guid != GUID_HELMET_ALTYN)
                return 1f;
            return Mathf.Clamp01(hd.durability / 100f);
        }

        private static bool HasBodyLightTool(HumanCharacterController human)
        {
            if (human == null || human.characterData == null) return false;
            var eq = human.characterData.characterEquipmentData;
            return (eq != null && eq.lightingToolItemData != null) || human.equippedToolIsNightVision;
        }

        private static void ToggleGpnvgNvg(HumanCharacterController human)
        {
            _lastHotKeyTime = Time.unscaledTime;
            _gpnvgNvgActive = !_gpnvgNvgActive;
            ArsenalArmorAudio.PlayNvgToggleSound(_gpnvgNvgActive);
            if (_gpnvgNvgActive)
            {
                NightVision.Request(GpnvgTint);
            }

            bool zh = LanguageRegistry.IsCurrentChinese();
            bool driving = human != null && human.isDriving;
            string extraHint;
            if (driving)
            {
                extraHint = zh
                    ? "（驾驶中：单按 L 控车灯，Shift+L 控夜视）"
                    : " (Driving: L = vehicle lights, Shift+L = NVG)";
            }
            else
            {
                extraHint = HasBodyLightTool(human)
                    ? (zh ? "（按 Shift+L 可单独开关随身手电）" : " (Shift+L toggles flashlight)")
                    : "";
            }
            SystemNotificationPanel.ShowNotificationSafe(
                zh ? $"【GPNVG-18 四目全景夜视】{(_gpnvgNvgActive ? "已开启" : "已关闭")}{extraHint}"
                   : $"[GPNVG-18 Quad-NVG] {(_gpnvgNvgActive ? "ON" : "OFF")}{extraHint}",
                true);
            ArsenalNetSync.MarkLocalStateDirty();
        }

        /// <summary>
        /// 截获游戏原生 LightOnAndOff（默认 L 键）：
        /// 步行佩戴 GPNVG-18 且未按住 Shift 时优先直控四目夜视，按住 Shift 放行随身手电/枪灯；
        /// 驾驶载具/机甲时单按 L 无条件放行控车灯，仅在 Shift+L 时控制四目夜视。
        /// </summary>
        internal static bool OnBeforeLightOnAndOff(HumanCharacterController human)
        {
            if (_allowVanillaLightBypass || !IsSystemEnabled || !IsRegistered) return true;
            if (human == null || !human.isPlayer) return true;
            if (!IsWearingGpnvg18(human)) return true;
            if (Time.frameCount == _lastLightHandledFrame) return false;

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (human.isDriving)
            {
                if (!shiftHeld) return true;
                _lastLightHandledFrame = Time.frameCount;
                ToggleGpnvgNvg(human);
                return false;
            }

            _lastLightHandledFrame = Time.frameCount;
            if (!shiftHeld)
            {
                ToggleGpnvgNvg(human);
                return false;
            }
            return true;
        }

        internal static void OnAfterRequestNightVisionIfOn(HumanCharacterController human)
        {
            if (!IsSystemEnabled || !IsRegistered || human == null || !human.isPlayer) return;
            if (_gpnvgNvgActive && IsWearingGpnvg18(human))
            {
                NightVision.Request(GpnvgTint);
            }
        }

        internal static void TickRuntime()
        {
            if (!IsSystemEnabled || !IsRegistered)
            {
                _gpnvgNvgActive = false;
                ArsenalArmorAudio.TickAudio(null, out _altynBreathFogPulse);
                return;
            }
            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            if (player == null || player.deadFlag)
            {
                _gpnvgNvgActive = false;
                ArsenalArmorAudio.TickAudio(null, out _altynBreathFogPulse);
                return;
            }

            // 进世界后延迟 0.5 秒自动无损迁移旧 HeadDecoration 头盔到真正头盔/帽子槽位
            MigrateLegacyHelmetsIfNeeded(player);

            bool wearingGpnvg = IsWearingGpnvg18(player);
            if (!wearingGpnvg) _gpnvgNvgActive = false;

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool zh = LanguageRegistry.IsCurrentChinese();
            bool noTyping = !ArsenalArmorModifyUI.IsTextInputFocused() && !ArsenalDevSupplyUI.IsTextInputFocused();

            if (noTyping && Time.unscaledTime - _lastHotKeyTime >= 0.18f)
            {
                if (shiftHeld && Input.GetKeyDown(KeyCode.K) && IsWearingAltyn(player))
                {
                    _lastHotKeyTime = Time.unscaledTime;
                    _altynVisorDown = !_altynVisorDown;
                    ArsenalArmorAudio.PlayAltynVisorToggleSound(_altynVisorDown);
                    ArsenalNetSync.MarkLocalStateDirty();
                    SystemNotificationPanel.ShowNotificationSafe(
                        zh ? $"【Altyn 电焊防弹面罩】{(_altynVisorDown ? "已放下（NIJ IV 重型防护 + 隔音）" : "已抬起（开阔视野 / NIJ II）")}"
                           : $"[Altyn Ballistic Visor] {(_altynVisorDown ? "DOWN (NIJ IV + Muffled)" : "UP (Clear FOV / NIJ II)")}",
                        true);
                }
            }

            // NightVision.Request 每帧重置，必须在激活期间逐帧调用
            if (_gpnvgNvgActive && wearingGpnvg)
            {
                NightVision.Request(GpnvgTint);
                _gpnvgDrainAccum += Time.deltaTime * 0.15f;
                if (_gpnvgDrainAccum >= 0.5f)
                {
                    if (TryGetWornCustomHelmet(player, out var gpnvgData, out var gpnvgSpec) &&
                        gpnvgData != null && gpnvgSpec != null && gpnvgSpec.Guid == GUID_HELMET_GPNVG18)
                    {
                        gpnvgData.durability = Mathf.Max(0f, gpnvgData.durability - _gpnvgDrainAccum);
                        if (gpnvgData.durability <= 0f) _gpnvgNvgActive = false;
                    }
                    _gpnvgDrainAccum = 0f;
                }
            }

            // 更新 Altyn 呼吸音效与雾气脉动节律（并在卸盔/抬罩时还原天气雨声）
            ArsenalArmorAudio.TickAudio(player, out _altynBreathFogPulse);

            // 同步本机与远端玩家自定义头盔转向切换正背面后的 MaterialPropertyBlock _MainTex
            SyncHelmetMainTexForCharacter(player, ref _lastBoundHelmetSpritePtr);
            if (ArsenalDirectNet.IsOnline())
            {
                try
                {
                    var nps = ZedZone.Net.NetPlayerSync.instance;
                    if (nps != null && nps.m_remotes != null)
                    {
                        foreach (var kv in nps.m_remotes)
                        {
                            if (!nps.TryGetRemoteController(kv.Key, out HumanCharacterController remoteHc) || remoteHc == null)
                                continue;
                            _remoteBoundHelmetSpritePtr.TryGetValue(kv.Key, out IntPtr prevPtr);
                            SyncHelmetMainTexForCharacter(remoteHc, ref prevPtr);
                            _remoteBoundHelmetSpritePtr[kv.Key] = prevPtr;
                        }
                    }
                }
                catch { }
            }
            else if (_remoteBoundHelmetSpritePtr.Count > 0)
            {
                _remoteBoundHelmetSpritePtr.Clear();
            }

            // BIOTECH 活体甲壳再生板脱战缓速耐久再生（距离上次受击 >= 5秒）
            if (Time.unscaledTime - _lastPlayerHitUnscaled >= 5.0f)
            {
                _chitinRegenAccum += Time.deltaTime;
                if (_chitinRegenAccum >= 1.0f)
                {
                    float dt = _chitinRegenAccum;
                    _chitinRegenAccum = 0f;
                    var vests = CollectWornVests(player);
                    bool anyChanged = false;
                    for (int i = 0; i < vests.Count; i++)
                    {
                        if (TryGetInstalledPlate(vests[i], out var plate, out float dur) &&
                            plate.RegenDurPerSec > 0f && dur > 0f && dur < plate.MaxDur)
                        {
                            float nextDur = Mathf.Min(plate.MaxDur, dur + plate.RegenDurPerSec * dt);
                            SavePlateSlot(vests[i], plate, nextDur);
                            anyChanged = true;
                        }
                    }
                    if (anyChanged)
                    {
                        try { player.RefreshEquipmentGains(); } catch { }
                    }
                }
            }
        }

        internal static void ResetMigrationSession()
        {
            _migratedSceneKeys.Clear();
            _worldReadyDelayTimer = 0f;
        }

        private static void MigrateLegacyHelmetsIfNeeded(HumanCharacterController player)
        {
            if (!IsRegistered || player == null || player.characterData == null || _legacyToNewHelmetId.Count == 0)
                return;

            var gc = GameController.instance;
            var gd = gc != null ? gc.gameData : null;
            if (gd == null) return;

            string gameId = gd.id ?? "";
            string mapId = gd.mapData != null ? (gd.mapData.mapId ?? "") : "";
            string sceneKey = gameId + "|" + mapId;
            if (_migratedSceneKeys.Contains(sceneKey)) return;

            _worldReadyDelayTimer += Time.unscaledDeltaTime;
            if (_worldReadyDelayTimer < 0.5f) return;

            _migratedSceneKeys.Add(sceneKey);
            int migratedCount = 0;
            bool movedEquippedToBag = false;

            try
            {
                var visitedInvs = new HashSet<IntPtr>();
                void ScanInvRecursive(InventoryData inv, int depth)
                {
                    if (inv == null || inv.itemList == null || depth > 4) return;
                    if (!visitedInvs.Add(inv.Pointer)) return;
                    for (int i = 0; i < inv.itemList.Count; i++)
                    {
                        var it = inv.itemList[i];
                        if (it == null || it.itemId < 0) continue;
                        if (_legacyToNewHelmetId.TryGetValue(it.itemId, out int newId))
                        {
                            it.itemId = newId;
                            migratedCount++;
                        }
                        if (it.inventoryData != null) ScanInvRecursive(it.inventoryData, depth + 1);
                    }
                }

                var eq = player.characterData.characterEquipmentData;
                if (eq != null)
                {
                    if (eq.headDecorationItemData != null &&
                        _legacyToNewHelmetId.TryGetValue(eq.headDecorationItemData.itemId, out int newHatId))
                    {
                        var hd = eq.headDecorationItemData;
                        hd.itemId = newHatId;
                        eq.headDecorationItemData = null;
                        migratedCount++;

                        if (eq.hatItemData == null)
                        {
                            eq.hatItemData = hd;
                        }
                        else
                        {
                            bool stored = false;
                            try
                            {
                                var inv = player.characterData.inventoryData;
                                if (inv != null && inv.TryAddItem(hd, true, true)) stored = true;
                            }
                            catch { }
                            if (!stored && eq.backpackItemData != null && eq.backpackItemData.inventoryData != null)
                            {
                                try { stored = eq.backpackItemData.inventoryData.TryAddItem(hd, true, true); } catch { }
                            }
                            if (!stored && gc != null)
                            {
                                try { gc.DropItem(hd, player.transform.position, 0.5f, 0f, false, 1f, (sbyte)player.standVz, 0); } catch { }
                            }
                            movedEquippedToBag = true;
                        }
                    }

                    if (eq.backpackItemData != null && eq.backpackItemData.inventoryData != null)
                        ScanInvRecursive(eq.backpackItemData.inventoryData, 0);
                    if (eq.torseItemData != null && eq.torseItemData.inventoryData != null)
                        ScanInvRecursive(eq.torseItemData.inventoryData, 0);
                    if (eq.torseItemList != null)
                    {
                        for (int i = 0; i < eq.torseItemList.Count; i++)
                            if (eq.torseItemList[i] != null && eq.torseItemList[i].inventoryData != null)
                                ScanInvRecursive(eq.torseItemList[i].inventoryData, 0);
                    }
                    if (eq.legItemData != null && eq.legItemData.inventoryData != null)
                        ScanInvRecursive(eq.legItemData.inventoryData, 0);
                    if (eq.legItemList != null)
                    {
                        for (int i = 0; i < eq.legItemList.Count; i++)
                            if (eq.legItemList[i] != null && eq.legItemList[i].inventoryData != null)
                                ScanInvRecursive(eq.legItemList[i].inventoryData, 0);
                    }
                    if (eq.exoskeletonItemData != null && eq.exoskeletonItemData.inventoryData != null)
                        ScanInvRecursive(eq.exoskeletonItemData.inventoryData, 0);
                }

                if (player.characterData.inventoryData != null)
                    ScanInvRecursive(player.characterData.inventoryData, 0);

                var parent = gc.terrainObjectsParent;
                if (parent != null)
                {
                    var tos = parent.GetComponentsInChildren<TerrainObject>(true);
                    if (tos != null)
                    {
                        for (int i = 0; i < tos.Length; i++)
                        {
                            var td = tos[i] != null ? tos[i].objectData : null;
                            if (td == null) continue;
                            if (td.inventoryData != null) ScanInvRecursive(td.inventoryData, 0);
                            if (td.inventoryData2 != null) ScanInvRecursive(td.inventoryData2, 0);
                            if (td.inventoryData3 != null) ScanInvRecursive(td.inventoryData3, 0);
                        }
                    }
                }

                if (migratedCount > 0)
                {
                    try { ItemManager.ClearItemDataSpriteCache(); } catch { }
                    try { player.RefreshEquipmentGains(); } catch { }
                    try { player.RefreshAllEquippedItemVisuals(); } catch { }
                    try { gc.RefreshInventoryPanels(); } catch { }
                    ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 已无损迁移旧版本战术头盔至头盔槽位：{migratedCount} 件（map={mapId}）");
                    bool zh = LanguageRegistry.IsCurrentChinese();
                    SystemNotificationPanel.ShowNotificationSafe(
                        zh ? (movedEquippedToBag
                                ? $"【军械更新】已将 {migratedCount} 件战术头盔升级迁入正式头盔栏（原头饰槽佩戴的头盔因帽槽已占用已存入背包）"
                                : $"【军械更新】已将 {migratedCount} 件战术头盔无损迁入正式头盔栏并开放维修")
                           : $"[ZedArsenal] Migrated {migratedCount} tactical helmet(s) to the Helmet slot with repair support.",
                        true);
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 旧头盔无损迁移异常: " + ex.Message);
            }
        }

        private static void SyncHelmetMainTexForCharacter(HumanCharacterController hc, ref IntPtr lastPtr)
        {
            if (hc == null)
            {
                lastPtr = IntPtr.Zero;
                return;
            }
            try
            {
                var eq = hc.characterData != null ? hc.characterData.characterEquipmentData : null;
                var hatItem = eq != null ? eq.hatItemData : null;
                if (hatItem != null && _hatWornById.ContainsKey(hatItem.itemId))
                {
                    var sr = hc.hatSR;
                    if (sr != null && sr.sprite != null)
                    {
                        IntPtr ptr = sr.sprite.Pointer;
                        if (ptr != lastPtr)
                        {
                            hc.BindMainTex(sr);
                            OnAfterRefreshOrdinaryHatScale(hc);
                            lastPtr = ptr;
                        }
                        return;
                    }
                }

                var hd = eq != null ? eq.headDecorationItemData : null;
                var hdObj = hc.headDecorationObject;
                if (hd != null && hdObj != null && _helmetWornById.ContainsKey(hd.itemId))
                {
                    var hat = hdObj.GetComponent<CharacterSpecialAttachment_Hat>();
                    SpriteRenderer sr = (hat != null && hat.spriteRenderers != null && hat.spriteRenderers.Length > 0)
                        ? hat.spriteRenderers[0]
                        : hdObj.GetComponentInChildren<SpriteRenderer>(true);
                    if (sr != null && sr.sprite != null)
                    {
                        IntPtr ptr = sr.sprite.Pointer;
                        if (ptr != lastPtr)
                        {
                            hc.BindMainTex(sr);
                            lastPtr = ptr;
                        }
                        return;
                    }
                }
                lastPtr = IntPtr.Zero;
            }
            catch { }
        }

        internal static void TickLightFallbackLate()
        {
            if (!IsSystemEnabled || !IsRegistered) return;
            var gc = GameController.instance;
            var player = gc != null && GameController.initFinishFlag ? gc.playerCharacter : null;
            if (player == null || player.deadFlag) return;
            if (!IsWearingGpnvg18(player)) return;
            if (ArsenalArmorModifyUI.IsTextInputFocused() || ArsenalDevSupplyUI.IsTextInputFocused()) return;
            if (Time.frameCount == _lastLightHandledFrame || Time.unscaledTime - _lastHotKeyTime < 0.18f) return;
            if (!Input.GetKeyDown(KeyCode.L)) return;

            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (player.isDriving)
            {
                if (!shiftHeld) return;
                _lastLightHandledFrame = Time.frameCount;
                ToggleGpnvgNvg(player);
                return;
            }

            _lastLightHandledFrame = Time.frameCount;
            if (!shiftHeld)
            {
                ToggleGpnvgNvg(player);
                return;
            }

            if (HasBodyLightTool(player))
            {
                _lastHotKeyTime = Time.unscaledTime;
                _allowVanillaLightBypass = true;
                try { player.LightOnAndOff(); }
                finally { _allowVanillaLightBypass = false; }
            }
            else
            {
                ToggleGpnvgNvg(player);
            }
        }

        // ======================================================================
        // 11. 悬停/物品详情动态提示
        // ======================================================================
        internal static void AppendVestDetailString(ItemData item, ref string detail)
        {
            if (item == null || !IsRegistered || string.IsNullOrEmpty(detail)) return;
            if (!TryGetVestSpec(item.itemId, out var vestSpec)) return;
            if (detail.IndexOf("【防弹插板】", StringComparison.Ordinal) >= 0 ||
                detail.IndexOf("[Ballistic Plate]", StringComparison.Ordinal) >= 0) return;

            bool zh = LanguageRegistry.IsCurrentChinese();
            var sb = new StringBuilder(320);
            sb.Append("\n");

            float weightFactor = vestSpec.PlateWeightScale < 0.99f ? vestSpec.PlateWeightScale : 1f;
            float effPlateDef = 0f;
            int effPlateNij = 0;

            if (TryGetInstalledPlate(item, out var plate, out float dur))
            {
                string pname = zh ? plate.NameCn : plate.NameEn;
                int pct = Mathf.RoundToInt(Mathf.Clamp01(dur / Math.Max(1f, plate.MaxDur)) * 100f);
                bool intact = dur > 0f;
                string col = intact ? "#67C23A" : "#F56C6C";
                effPlateDef = GetEffectivePlateBonusDef(item);
                if (intact) effPlateNij = plate.NijTier;

                sb.Append("<color=").Append(col).Append(">");
                if (zh)
                {
                    sb.Append($"【防弹插板】{pname}（NIJ {ToRoman(plate.NijTier)} | 耐久 {pct}%{(intact ? "" : " · 已碎裂")}）\n");
                    string bonusDefStr = Mathf.Abs(effPlateDef - plate.BonusDef) < 0.5f
                        ? $"+{plate.BonusDef:0}"
                        : $"+{effPlateDef:0}/{plate.BonusDef:0}";
                    float actualWeight = plate.Weight * weightFactor;
                    string wtNote = weightFactor < 0.99f
                        ? $"实际增重 +{actualWeight:0.1}kg（AVS 减重50%）"
                        : $"增重 +{actualWeight:0.1}kg";
                    sb.Append($"  效果：躯干防御 {bonusDefStr} | {wtNote}");

                    var perks = new List<string>(5);
                    if (plate.RadPassScale < 0.999f)
                        perks.Add($"核辐射穿透 -{Mathf.RoundToInt((1f - plate.RadPassScale) * 100f)}%");
                    if (plate.AcidMul < 0.999f)
                        perks.Add($"强酸腐蚀减伤 -{Mathf.RoundToInt((1f - plate.AcidMul) * 100f)}%");
                    if (plate.PoisonMul < 0.999f)
                        perks.Add($"毒素减伤 -{Mathf.RoundToInt((1f - plate.PoisonMul) * 100f)}%");
                    if (plate.HpRegen > 0.001f)
                        perks.Add($"持续回血 +{plate.HpRegen:0.00}/s");
                    if (plate.RegenDurPerSec > 0.001f)
                        perks.Add($"脱战插板自愈 +{plate.RegenDurPerSec:0.00}%/s");
                    if (perks.Count > 0)
                    {
                        sb.Append("\n  词条：").Append(string.Join(" | ", perks));
                    }
                }
                else
                {
                    sb.Append($"[Ballistic Plate] {pname} (NIJ {ToRoman(plate.NijTier)} | {pct}%{(intact ? "" : " BROKEN")})\n");
                    string bonusDefStr = Mathf.Abs(effPlateDef - plate.BonusDef) < 0.5f
                        ? $"+{plate.BonusDef:0}"
                        : $"+{effPlateDef:0}/{plate.BonusDef:0}";
                    float actualWeight = plate.Weight * weightFactor;
                    string wtNote = weightFactor < 0.99f
                        ? $"+{actualWeight:0.1}kg (AVS -50%)"
                        : $"+{actualWeight:0.1}kg";
                    sb.Append($"  Stats: Torso Def {bonusDefStr} | {wtNote}");

                    var perks = new List<string>(5);
                    if (plate.RadPassScale < 0.999f)
                        perks.Add($"Rad -{Mathf.RoundToInt((1f - plate.RadPassScale) * 100f)}%");
                    if (plate.AcidMul < 0.999f)
                        perks.Add($"Acid -{Mathf.RoundToInt((1f - plate.AcidMul) * 100f)}%");
                    if (plate.PoisonMul < 0.999f)
                        perks.Add($"Poison -{Mathf.RoundToInt((1f - plate.PoisonMul) * 100f)}%");
                    if (plate.HpRegen > 0.001f)
                        perks.Add($"HP +{plate.HpRegen:0.00}/s");
                    if (plate.RegenDurPerSec > 0.001f)
                        perks.Add($"Out-of-Combat Repair +{plate.RegenDurPerSec:0.00}%/s");
                    if (perks.Count > 0)
                    {
                        sb.Append("\n  Perks: ").Append(string.Join(" | ", perks));
                    }
                }
                sb.Append("</color>\n");
            }
            else
            {
                sb.Append(zh
                    ? "<color=#909399>【防弹插板】空槽（可插入防弹插板提升防弹等级与躯干防御）</color>\n"
                    : "<color=#909399>[Ballistic Plate] Empty</color>\n");
            }

            if (TryGetInstalledLiner(item, out var liner))
            {
                string lname = zh ? liner.NameCn : liner.NameEn;
                var linerEffects = new List<string>(4);
                if (zh)
                {
                    if (liner.BluntDamageMul < 0.999f)
                        linerEffects.Add($"透甲钝伤/破片 -{Mathf.RoundToInt((1f - liner.BluntDamageMul) * 100f)}%");
                    if (liner.ReloadTimeMul < 0.999f)
                        linerEffects.Add($"换弹耗时 -{Mathf.RoundToInt((1f - liner.ReloadTimeMul) * 100f)}%");
                    if (liner.StaminaRegenBonus > 0.01f)
                        linerEffects.Add($"耐力恢复 +{liner.StaminaRegenBonus:0.0}/s");
                    if (liner.StealthSightScale < 0.999f)
                        linerEffects.Add($"敌方侦测视野 -{Mathf.RoundToInt((1f - liner.StealthSightScale) * 100f)}%");
                    string effText = linerEffects.Count > 0 ? string.Join(" | ", linerEffects) : "舒适防护";
                    sb.Append($"<color=#E6A23C>【功能内衬】{lname}（{effText} | +{liner.Weight:0.1}kg）</color>\n");
                }
                else
                {
                    if (liner.BluntDamageMul < 0.999f)
                        linerEffects.Add($"Blunt/Spall -{Mathf.RoundToInt((1f - liner.BluntDamageMul) * 100f)}%");
                    if (liner.ReloadTimeMul < 0.999f)
                        linerEffects.Add($"Reload Time -{Mathf.RoundToInt((1f - liner.ReloadTimeMul) * 100f)}%");
                    if (liner.StaminaRegenBonus > 0.01f)
                        linerEffects.Add($"Stamina +{liner.StaminaRegenBonus:0.0}/s");
                    if (liner.StealthSightScale < 0.999f)
                        linerEffects.Add($"Enemy Sight -{Mathf.RoundToInt((1f - liner.StealthSightScale) * 100f)}%");
                    string effText = linerEffects.Count > 0 ? string.Join(" | ", linerEffects) : "Utility";
                    sb.Append($"<color=#E6A23C>[Tactical Liner] {lname} ({effText} | +{liner.Weight:0.1}kg)</color>\n");
                }
            }
            else
            {
                sb.Append(zh
                    ? "<color=#909399>【功能内衬】空槽（可装配防破片/快取/温控/潜行内衬）</color>\n"
                    : "<color=#909399>[Tactical Liner] Empty</color>\n");
            }

            int totalNij = Math.Max(vestSpec.BaseNijTier, effPlateNij);
            float totalDef = vestSpec.BaseDef + effPlateDef;
            if (zh)
            {
                sb.Append($"<color=#67C23A>【综合防护】有效防弹 NIJ {ToRoman(totalNij)} | 总躯干防御 {totalDef:0}（底衣 {vestSpec.BaseDef:0} + 插板 {effPlateDef:0}）</color>\n");
                sb.Append($"<color=#E6A23C>[左键选【改造护甲】或按 Shift+B 更换插板与内衬]</color>");
            }
            else
            {
                sb.Append($"<color=#67C23A>[Total Protection] Effective NIJ {ToRoman(totalNij)} | Torso Def {totalDef:0} ({vestSpec.BaseDef:0} + {effPlateDef:0})</color>\n");
                sb.Append($"<color=#E6A23C>[Click Modify Armor or press Shift+B to swap plates & liners]</color>");
            }

            detail += sb.ToString();
        }

        // ======================================================================
        // 12. 内部共用工具
        // ======================================================================
        internal static List<ItemData> CollectWornVests(HumanCharacterController human)
        {
            var result = new List<ItemData>(2);
            if (human == null || human.characterData == null) return result;
            var eq = human.characterData.characterEquipmentData;
            if (eq == null) return result;

            var seen = new HashSet<IntPtr>();
            if (eq.torseItemData != null && IsVestItem(eq.torseItemData.itemId) && seen.Add(eq.torseItemData.Pointer))
                result.Add(eq.torseItemData);

            if (eq.torseItemList != null)
            {
                for (int i = 0; i < eq.torseItemList.Count; i++)
                {
                    var it = eq.torseItemList[i];
                    if (it != null && IsVestItem(it.itemId) && seen.Add(it.Pointer))
                        result.Add(it);
                }
            }
            return result;
        }

        internal static List<ItemData> CollectAllEditableVests(HumanCharacterController player, Il2CppSystem.Collections.Generic.List<InventoryData> invs)
        {
            var result = new List<ItemData>(6);
            var seen = new HashSet<IntPtr>();
            var worn = CollectWornVests(player);
            for (int i = 0; i < worn.Count; i++)
            {
                if (seen.Add(worn[i].Pointer)) result.Add(worn[i]);
            }
            if (invs != null)
            {
                for (int i = 0; i < invs.Count; i++)
                {
                    var inv = invs[i];
                    if (inv == null || inv.isLocked || inv.itemList == null) continue;
                    for (int j = 0; j < inv.itemList.Count; j++)
                    {
                        var it = inv.itemList[j];
                        if (it != null && IsVestItem(it.itemId) && seen.Add(it.Pointer))
                            result.Add(it);
                    }
                }
            }
            return result;
        }

        private static bool IsPartInArray(Il2CppReferenceArray<CharacterBodyPart> arr, CharacterBodyPart target)
        {
            if (arr == null || target == null) return false;
            IntPtr p = target.Pointer;
            for (int i = 0; i < arr.Length; i++)
            {
                if (arr[i] != null && arr[i].Pointer == p) return true;
            }
            return false;
        }

        internal static string ToRoman(int nij)
        {
            switch (nij)
            {
                case 1: return "I";
                case 2: return "II";
                case 3: return "III";
                case 4: return "IV";
                case 5: return "V";
                default: return nij.ToString(CultureInfo.InvariantCulture);
            }
        }

        private static string SafeGetProp(ItemData item, string key)
        {
            if (item == null || string.IsNullOrEmpty(key)) return "";
            try { return item.GetProperty(key) ?? ""; } catch { return ""; }
        }

        private static void SafeSetProp(ItemData item, string key, string value)
        {
            if (item == null || string.IsNullOrEmpty(key)) return;
            try { item.SetProperty(key, value ?? ""); } catch { }
        }
    }
}
