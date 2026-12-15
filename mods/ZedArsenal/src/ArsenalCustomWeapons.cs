using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace ZedArsenal
{
    internal static partial class Phase2PilotContent
    {
        public const string GUID_SHELL_762X51 = "xiyue.arsenal.shell.762x51";
        public const string GUID_SHELL_762X54R = "xiyue.arsenal.shell.762x54r";
        public const string GUID_SHELL_545X39 = "xiyue.arsenal.shell.545x39";
        public const string GUID_SHELL_57X28 = "xiyue.arsenal.shell.57x28";
        public const string GUID_AMMO_762X51 = "xiyue.arsenal.ammo.762x51";
        public const string GUID_AMMO_762X54R = "xiyue.arsenal.ammo.762x54r";
        public const string GUID_AMMO_545X39 = "xiyue.arsenal.ammo.545x39";
        public const string GUID_AMMO_57X28 = "xiyue.arsenal.ammo.57x28";
        public const string GUID_MAG_VECTOR33 = "xiyue.arsenal.mag.vector33";
        public const string GUID_MAG_SCARH20 = "xiyue.arsenal.mag.scarh20";
        public const string GUID_MAG_SVD10 = "xiyue.arsenal.mag.svd10";
        public const string GUID_MAG_P90_50 = "xiyue.arsenal.mag.p90_50";
        public const string GUID_MAG_AA12_20 = "xiyue.arsenal.mag.aa12_20";
        public const string GUID_MAG_AN94_30 = "xiyue.arsenal.mag.an94_30";
        public const string GUID_MAG_AWM_5 = "xiyue.arsenal.mag.awm_5";
        public const string GUID_MAG_PKM_100 = "xiyue.arsenal.mag.pkm_100";
        public const string GUID_MAG_M240B_100 = "xiyue.arsenal.mag.m240b_100";
        public const string GUID_MAG_M82_10 = "xiyue.arsenal.mag.m82_10";
        public const string GUID_MAG_HK416_30 = "xiyue.arsenal.mag.hk416_30";
        public const string GUID_GUN_VECTOR45 = "xiyue.arsenal.gun.vector45";
        public const string GUID_GUN_BENELLI_M4 = "xiyue.arsenal.gun.benelli_m4";
        public const string GUID_GUN_SCAR_H = "xiyue.arsenal.gun.scar_h";
        public const string GUID_GUN_SVD = "xiyue.arsenal.gun.svd";
        public const string GUID_GUN_P90 = "xiyue.arsenal.gun.p90";
        public const string GUID_GUN_AA12 = "xiyue.arsenal.gun.aa12";
        public const string GUID_GUN_AN94 = "xiyue.arsenal.gun.an94";
        public const string GUID_GUN_AWM = "xiyue.arsenal.gun.awm";
        public const string GUID_GUN_PKM = "xiyue.arsenal.gun.pkm";
        public const string GUID_GUN_M240B = "xiyue.arsenal.gun.m240b";
        public const string GUID_GUN_M82A1 = "xiyue.arsenal.gun.m82a1";
        public const string GUID_GUN_HK416 = "xiyue.arsenal.gun.hk416";
        public const string GUID_GUN_MOSIN = "xiyue.arsenal.gun.mosin";
        public const string GUID_GUN_SKS = "xiyue.arsenal.gun.sks";
        public const string GUID_PART_RMR_MICRO = "xiyue.arsenal.part.rmr_micro";
        public const string GUID_PART_HOLO_G33 = "xiyue.arsenal.part.holo_g33";
        public const string GUID_PART_LPVO_1_6X = "xiyue.arsenal.part.lpvo_1_6x";
        public const string GUID_PART_SNIPER_12X = "xiyue.arsenal.part.sniper_12x";
        public const string GUID_PART_THERMAL_NVG = "xiyue.arsenal.part.thermal_nvg";
        public const string GUID_PART_PEQ15_LASER = "xiyue.arsenal.part.peq15_laser";
        public const string GUID_PART_BRAKE_50_HEAVY = "xiyue.arsenal.part.brake_50_heavy";
        public const string GUID_PART_SUPP_HEAVY_WRAP = "xiyue.arsenal.part.supp_heavy_wrap";
        public const string GUID_PART_SUPP_SOCOM_RC2 = "xiyue.arsenal.part.supp_socom_rc2";
        public const string GUID_PART_COMP_TACTICAL = "xiyue.arsenal.part.comp_tactical";
        public const string GUID_PART_SUPP_SALVO12 = "xiyue.arsenal.part.supp_salvo12";
        public const string GUID_PART_GRIP_VERTICAL = "xiyue.arsenal.part.grip_vertical";
        public const string GUID_PART_GRIP_ANGLED = "xiyue.arsenal.part.grip_angled";
        public const string GUID_PART_LIGHT_X300_LASER = "xiyue.arsenal.part.light_x300_laser";
        public const string GUID_PART_BIPOD_HEAVY = "xiyue.arsenal.part.bipod_heavy";
        public const string GUID_PART_STOCK_PRS = "xiyue.arsenal.part.stock_prs";
        public const string GUID_PART_STOCK_CTR_FDE = "xiyue.arsenal.part.stock_ctr_fde";
        public const string GUID_PART_STOCK_UBR_HEAVY = "xiyue.arsenal.part.stock_ubr_heavy";
        public const string GUID_PART_STOCK_PT1_ZENIT = "xiyue.arsenal.part.stock_pt1_zenit";
        public const string GUID_PART_STOCK_SKELETON_TI = "xiyue.arsenal.part.stock_skeleton_ti";
        public const string GUID_PART_OPTIC_ACOG_4X = "xiyue.arsenal.part.optic_acog_4x";
        public const string GUID_PART_OPTIC_PSO1_4X = "xiyue.arsenal.part.optic_pso1_4x";
        public const string GUID_PART_OPTIC_OKP7_REFLEX = "xiyue.arsenal.part.optic_okp7_reflex";
        public const string GUID_PART_SUPP_OSPREY_SMG = "xiyue.arsenal.part.supp_osprey_smg";
        public const string GUID_PART_SUPP_DTK4_ZENIT = "xiyue.arsenal.part.supp_dtk4_zenit";
        public const string GUID_PART_MUZZLE_NOVESKE_KX3 = "xiyue.arsenal.part.muzzle_noveske_kx3";
        public const string GUID_PART_GRIP_RK1_ZENIT = "xiyue.arsenal.part.grip_rk1_zenit";
        public const string GUID_PART_LIGHT_PERST4_GREEN = "xiyue.arsenal.part.light_perst4_green";
        public const string GUID_PART_OPTIC_VUDU_1_10X = "xiyue.arsenal.part.optic_vudu_1_10x";
        public const string GUID_PART_OPTIC_RANGEFINDER_DOT = "xiyue.arsenal.part.optic_rangefinder_dot";
        public const string GUID_PART_MUZZLE_FULL_CHOKE = "xiyue.arsenal.part.muzzle_full_choke";
        public const string GUID_PART_MUZZLE_3PRONG_FLASH = "xiyue.arsenal.part.muzzle_3prong_flash";
        public const string GUID_PART_STOCK_MCX_FOLD = "xiyue.arsenal.part.stock_mcx_fold";
        public const string GUID_PART_UB_M203_GL = "xiyue.arsenal.part.ub_m203_gl";
        public const string GUID_PART_UB_MASTERKEY = "xiyue.arsenal.part.ub_masterkey";
        public const string GUID_PART_UB_M9_BAYONET = "xiyue.arsenal.part.ub_m9_bayonet";
        // ZedIndustry 废土重工联动独占包（4把重武 + 3型特种弹药 + 300发弹鼓 + 4款军工联动配件）
        public const string GUID_GUN_IND_GAUSS_RAIL = "xiyue.arsenal.ind.gun_gauss_rail";
        public const string GUID_GUN_IND_MINIGUN_VULCAN = "xiyue.arsenal.ind.gun_minigun_vulcan";
        public const string GUID_GUN_IND_PULSE_LASER = "xiyue.arsenal.ind.gun_pulse_laser";
        public const string GUID_GUN_IND_ACID_THROWER = "xiyue.arsenal.ind.gun_acid_thrower";
        public const string GUID_AMMO_IND_TUNGSTEN_DART = "xiyue.arsenal.ind.ammo_tungsten_dart";
        public const string GUID_AMMO_IND_FUSION_CELL = "xiyue.arsenal.ind.ammo_fusion_cell";
        public const string GUID_AMMO_IND_BIO_ACID_CAN = "xiyue.arsenal.ind.ammo_bio_acid_can";
        public const string GUID_MAG_IND_VULCAN_300 = "xiyue.arsenal.ind.mag_vulcan_300";
        public const string GUID_MAG_IND_GAUSS_8 = "xiyue.arsenal.ind.mag_gauss_8";
        public const string GUID_MAG_IND_LASER_40 = "xiyue.arsenal.ind.mag_laser_40";
        public const string GUID_MAG_IND_ACID_25 = "xiyue.arsenal.ind.mag_acid_25";
        public const string GUID_PART_IND_OPTIC_SMART_FC = "xiyue.arsenal.ind.part_optic_smart_fc";
        public const string GUID_PART_IND_MUZZLE_MAG_COIL = "xiyue.arsenal.ind.part_muzzle_mag_coil";
        public const string GUID_PART_IND_GRIP_SERVO_GYRO = "xiyue.arsenal.ind.part_grip_servo_gyro";
        public const string GUID_PART_IND_STOCK_HYDRAULIC = "xiyue.arsenal.ind.part_stock_hydraulic";

        // ZedArsenal v2.0 Stage 2B 新增：常规 8 枪 + 重工终局 3 神器 + 9 弹药弹壳 + 8 专属弹匣
        public const string GUID_GUN_DEAGLE50 = "xiyue.arsenal.gun.deagle50";
        public const string GUID_GUN_FIVESEVEN = "xiyue.arsenal.gun.fiveseven";
        public const string GUID_GUN_KAR98K = "xiyue.arsenal.gun.kar98k";
        public const string GUID_GUN_KSG12 = "xiyue.arsenal.gun.ksg12";
        public const string GUID_GUN_QBZ191 = "xiyue.arsenal.gun.qbz191";
        public const string GUID_GUN_UMP45 = "xiyue.arsenal.gun.ump45";
        public const string GUID_GUN_RPG7 = "xiyue.arsenal.gun.rpg7";
        public const string GUID_GUN_NTW20 = "xiyue.arsenal.gun.ntw20";
        public const string GUID_GUN_IND_PLASMA_PLX9 = "xiyue.arsenal.ind.gun_plasma_plx9";
        public const string GUID_GUN_IND_ARC_CANNON = "xiyue.arsenal.ind.gun_arc_cannon";
        public const string GUID_GUN_IND_THERMITE_FLAMER = "xiyue.arsenal.ind.gun_thermite_flamer";

        public const string GUID_AMMO_50AE = "xiyue.arsenal.ammo.50ae";
        public const string GUID_SHELL_50AE = "xiyue.arsenal.shell.50ae";
        public const string GUID_AMMO_58X42 = "xiyue.arsenal.ammo.58x42";
        public const string GUID_SHELL_58X42 = "xiyue.arsenal.shell.58x42";
        public const string GUID_AMMO_PG7V_ROCKET = "xiyue.arsenal.ammo.pg7v_rocket";
        public const string GUID_AMMO_20X82MM = "xiyue.arsenal.ammo.20x82mm";
        public const string GUID_SHELL_20X82 = "xiyue.arsenal.shell.20x82";
        public const string GUID_AMMO_IND_PLASMA_CORE = "xiyue.arsenal.ind.ammo_plasma_core";
        public const string GUID_AMMO_IND_ARC_CAP = "xiyue.arsenal.ind.ammo_arc_cap";
        public const string GUID_AMMO_IND_THERMITE_FUEL = "xiyue.arsenal.ind.ammo_thermite_fuel";

        public const string GUID_MAG_DEAGLE_7 = "xiyue.arsenal.mag.deagle_7";
        public const string GUID_MAG_FIVESEVEN_20 = "xiyue.arsenal.mag.fiveseven_20";
        public const string GUID_MAG_QBZ191_30 = "xiyue.arsenal.mag.qbz191_30";
        public const string GUID_MAG_UMP45_25 = "xiyue.arsenal.mag.ump45_25";
        public const string GUID_MAG_NTW20_3 = "xiyue.arsenal.mag.ntw20_3";
        public const string GUID_MAG_IND_PLASMA_12 = "xiyue.arsenal.ind.mag_plasma_12";
        public const string GUID_MAG_IND_ARC_24 = "xiyue.arsenal.ind.mag_arc_24";
        public const string GUID_MAG_IND_THERMITE_40 = "xiyue.arsenal.ind.mag_thermite_40";

        internal static int IdShell762x51 { get; private set; } = -1;
        internal static int IdShell762x54r { get; private set; } = -1;
        internal static int IdShell545x39 { get; private set; } = -1;
        internal static int IdShell57x28 { get; private set; } = -1;
        internal static int IdAmmo762x51 { get; private set; } = -1;
        internal static int IdAmmo762x54r { get; private set; } = -1;
        internal static int IdAmmo545x39 { get; private set; } = -1;
        internal static int IdAmmo57x28 { get; private set; } = -1;
        internal static int IdMagVector33 { get; private set; } = -1;
        internal static int IdMagScar20 { get; private set; } = -1;
        internal static int IdMagSvd10 { get; private set; } = -1;
        internal static int IdMagP90_50 { get; private set; } = -1;
        internal static int IdMagAa12_20 { get; private set; } = -1;
        internal static int IdMagAn94_30 { get; private set; } = -1;
        internal static int IdMagAwm_5 { get; private set; } = -1;
        internal static int IdMagPkm_100 { get; private set; } = -1;
        internal static int IdMagM240b_100 { get; private set; } = -1;
        internal static int IdMagM82_10 { get; private set; } = -1;
        internal static int IdMagHk416_30 { get; private set; } = -1;
        internal static int IdGunVector45 { get; private set; } = -1;
        internal static int IdGunBenelliM4 { get; private set; } = -1;
        internal static int IdGunScarH { get; private set; } = -1;
        internal static int IdGunSvd { get; private set; } = -1;
        internal static int IdGunP90 { get; private set; } = -1;
        internal static int IdGunAa12 { get; private set; } = -1;
        internal static int IdGunAn94 { get; private set; } = -1;
        internal static int IdGunAwm { get; private set; } = -1;
        internal static int IdGunPkm { get; private set; } = -1;
        internal static int IdGunM240b { get; private set; } = -1;
        internal static int IdGunM82a1 { get; private set; } = -1;
        internal static int IdGunHk416 { get; private set; } = -1;
        internal static int IdGunMosin { get; private set; } = -1;
        internal static int IdGunSks { get; private set; } = -1;
        internal static int IdPartRmrMicro { get; private set; } = -1;
        internal static int IdPartHoloG33 { get; private set; } = -1;
        internal static int IdPartLpvo1_6x { get; private set; } = -1;
        internal static int IdPartSniper12x { get; private set; } = -1;
        internal static int IdPartThermalNvg { get; private set; } = -1;
        internal static int IdPartPeq15Laser { get; private set; } = -1;
        internal static int IdPartBrake50Heavy { get; private set; } = -1;
        internal static int IdPartSuppHeavyWrap { get; private set; } = -1;
        internal static int IdPartSuppSocomRc2 { get; private set; } = -1;
        internal static int IdPartCompTactical { get; private set; } = -1;
        internal static int IdPartSuppSalvo12 { get; private set; } = -1;
        internal static int IdPartGripVertical { get; private set; } = -1;
        internal static int IdPartGripAngled { get; private set; } = -1;
        internal static int IdPartLightX300Laser { get; private set; } = -1;
        internal static int IdPartBipodHeavy { get; private set; } = -1;
        internal static int IdPartStockPrs { get; private set; } = -1;
        internal static int IdPartStockCtrFde { get; private set; } = -1;
        internal static int IdPartStockUbrHeavy { get; private set; } = -1;
        internal static int IdPartStockPt1Zenit { get; private set; } = -1;
        internal static int IdPartStockSkeletonTi { get; private set; } = -1;
        internal static int IdPartOpticAcog4x { get; private set; } = -1;
        internal static int IdPartOpticPso1_4x { get; private set; } = -1;
        internal static int IdPartOpticOkp7Reflex { get; private set; } = -1;
        internal static int IdPartSuppOspreySmg { get; private set; } = -1;
        internal static int IdPartSuppDtk4Zenit { get; private set; } = -1;
        internal static int IdPartMuzzleNoveskeKx3 { get; private set; } = -1;
        internal static int IdPartGripRk1Zenit { get; private set; } = -1;
        internal static int IdPartLightPerst4Green { get; private set; } = -1;
        internal static int IdPartOpticVudu1_10x { get; private set; } = -1;
        internal static int IdPartOpticRangefinderDot { get; private set; } = -1;
        internal static int IdPartMuzzleFullChoke { get; private set; } = -1;
        internal static int IdPartMuzzle3ProngFlash { get; private set; } = -1;
        internal static int IdPartStockMcxFold { get; private set; } = -1;
        internal static int IdPartUbM203Gl { get; private set; } = -1;
        internal static int IdPartUbMasterkey { get; private set; } = -1;
        internal static int IdPartUbM9Bayonet { get; private set; } = -1;
        internal static int IdGunIndGaussRail { get; private set; } = -1;
        internal static int IdGunIndMinigunVulcan { get; private set; } = -1;
        internal static int IdGunIndPulseLaser { get; private set; } = -1;
        internal static int IdGunIndAcidThrower { get; private set; } = -1;
        internal static int IdAmmoIndTungstenDart { get; private set; } = -1;
        internal static int IdAmmoIndFusionCell { get; private set; } = -1;
        internal static int IdAmmoIndBioAcidCan { get; private set; } = -1;
        internal static int IdMagIndVulcan300 { get; private set; } = -1;
        internal static int IdMagIndGauss8 { get; private set; } = -1;
        internal static int IdMagIndLaser40 { get; private set; } = -1;
        internal static int IdMagIndAcid25 { get; private set; } = -1;
        internal static int IdPartIndOpticSmartFc { get; private set; } = -1;
        internal static int IdPartIndMuzzleMagCoil { get; private set; } = -1;
        internal static int IdPartIndGripServoGyro { get; private set; } = -1;
        internal static int IdPartIndStockHydraulic { get; private set; } = -1;

        // Stage 2B 新增 28 个运行时 ID（11枪 + 7弹 + 2壳 + 8匣）
        internal static int IdGunDeagle50 { get; private set; } = -1;
        internal static int IdGunFiveseven { get; private set; } = -1;
        internal static int IdGunKar98k { get; private set; } = -1;
        internal static int IdGunKsg12 { get; private set; } = -1;
        internal static int IdGunQbz191 { get; private set; } = -1;
        internal static int IdGunUmp45 { get; private set; } = -1;
        internal static int IdGunRpg7 { get; private set; } = -1;
        internal static int IdGunNtw20 { get; private set; } = -1;
        internal static int IdGunIndPlasmaPlx9 { get; private set; } = -1;
        internal static int IdGunIndArcCannon { get; private set; } = -1;
        internal static int IdGunIndThermiteFlamer { get; private set; } = -1;

        internal static int IdAmmo50Ae { get; private set; } = -1;
        internal static int IdShell50Ae { get; private set; } = -1;
        internal static int IdAmmo58x42 { get; private set; } = -1;
        internal static int IdShell58x42 { get; private set; } = -1;
        internal static int IdAmmoPg7vRocket { get; private set; } = -1;
        internal static int IdAmmo20x82mm { get; private set; } = -1;
        internal static int IdShell20x82 { get; private set; } = -1;
        internal static int IdAmmoIndPlasmaCore { get; private set; } = -1;
        internal static int IdAmmoIndArcCap { get; private set; } = -1;
        internal static int IdAmmoIndThermiteFuel { get; private set; } = -1;

        internal static int IdMagDeagle_7 { get; private set; } = -1;
        internal static int IdMagFiveseven_20 { get; private set; } = -1;
        internal static int IdMagQbz191_30 { get; private set; } = -1;
        internal static int IdMagUmp45_25 { get; private set; } = -1;
        internal static int IdMagNtw20_3 { get; private set; } = -1;
        internal static int IdMagIndPlasma12 { get; private set; } = -1;
        internal static int IdMagIndArc24 { get; private set; } = -1;
        internal static int IdMagIndThermite40 { get; private set; } = -1;
        internal static bool IsRegistered { get; private set; }
        internal static bool IsTacticalRegistered { get; private set; }

        internal static bool IsUnderbarrelPartGuid(string guid)
        {
            return guid == GUID_PART_GRIP_VERTICAL ||
                   guid == GUID_PART_GRIP_ANGLED ||
                   guid == GUID_PART_LIGHT_X300_LASER ||
                   guid == GUID_PART_BIPOD_HEAVY ||
                   guid == GUID_PART_GRIP_RK1_ZENIT ||
                   guid == GUID_PART_LIGHT_PERST4_GREEN ||
                   guid == GUID_PART_IND_GRIP_SERVO_GYRO ||
                   guid == GUID_PART_UB_M203_GL ||
                   guid == GUID_PART_UB_MASTERKEY ||
                   guid == GUID_PART_UB_M9_BAYONET;
        }

        internal static bool IsCustomUnderbarrelPartId(int itemId)
        {
            return itemId >= 0 && (
                itemId == IdPartGripVertical ||
                itemId == IdPartGripAngled ||
                itemId == IdPartLightX300Laser ||
                itemId == IdPartBipodHeavy ||
                itemId == IdPartGripRk1Zenit ||
                itemId == IdPartLightPerst4Green ||
                itemId == IdPartIndGripServoGyro ||
                itemId == IdPartUbM203Gl ||
                itemId == IdPartUbMasterkey ||
                itemId == IdPartUbM9Bayonet);
        }

        internal sealed class ModItemPackage
        {
            public readonly string ModType;
            public readonly string Guid;
            public readonly string AssetFile;
            public readonly Func<string> BuildJson;
            public readonly (string slot, string sfxFile)[] AudioSlots;
            public readonly string[] FireVariantFiles;
            public int RuntimeId = -1;
            public string CachedJson;
            public BaseModData CachedModData;
            public readonly bool IsCrossover;

            public ModItemPackage(
                string modType,
                string guid,
                string assetFile,
                Func<string> buildJson,
                (string slot, string sfxFile)[] audioSlots = null,
                string[] fireVariantFiles = null,
                bool isCrossover = false)
            {
                ModType = modType;
                Guid = guid;
                AssetFile = assetFile;
                BuildJson = buildJson;
                AudioSlots = audioSlots;
                FireVariantFiles = fireVariantFiles;
                IsCrossover = isCrossover;
            }
        }

        private static string _modDllDir;
        internal static ModItemPackage[] _packages;
        private static readonly HashSet<IntPtr> _polishedWeaponPtrs = new HashSet<IntPtr>();
        private static readonly Dictionary<int, ItemAttr> _customShellAttrs = new Dictionary<int, ItemAttr>();
        private static readonly Dictionary<int, Sprite> _shellSprites = new Dictionary<int, Sprite>();
        internal static readonly Dictionary<int, Sprite> _magPivotSprites = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, (Sprite body, Sprite stock)> _stockSplitSprites = new Dictionary<int, (Sprite body, Sprite stock)>();
        private static readonly Dictionary<(int itemId, string slot), AudioClip> _weaponSlotAudioCache = new Dictionary<(int itemId, string slot), AudioClip>();
        private static readonly Dictionary<int, AudioClip[]> _weaponFireVariantPools = new Dictionary<int, AudioClip[]>();
        private static readonly Dictionary<int, int> _lastFireVariantIndex = new Dictionary<int, int>();
        private static readonly System.Random _sfxRng = new System.Random();
        internal static readonly List<UnityEngine.Object> _pinnedUnityObjects = new List<UnityEngine.Object>();
        private static float _lastHotkeyTime = -10f;
        private static bool _isDelivering;
        private static bool _localChestSeedDone;
        private static float _localChestSeedReadyAt = -1f;
        private static bool _localCrossbowChestSeedDone;
        private static float _localCrossbowChestSeedReadyAt = -1f;
        private static bool _localSlotAuditV173ChestSeedDone;
        private static float _localSlotAuditV173ChestSeedReadyAt = -1f;

        internal static void Initialize(string modDllDir)
        {
            _modDllDir = !string.IsNullOrEmpty(modDllDir)
                ? modDllDir
                : Path.Combine(Paths.GameRootPath, "Mods", "ZedArsenal");
        }

        internal static string ResolveAssetsDirPath() => ResolveAssetsDir();

        internal static void PinUnityObject(UnityEngine.Object obj)
        {
            if (obj != null && !_pinnedUnityObjects.Contains(obj))
            {
                _pinnedUnityObjects.Add(obj);
            }
        }

        internal static int[] GetUnlockableRecipeItemIds()
        {
            return new[]
            {
                IdShell762x51, IdShell762x54r, IdShell545x39, IdShell57x28, IdShell50Ae, IdShell58x42, IdShell20x82,
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo57x28, IdAmmo50Ae, IdAmmo58x42, IdAmmo20x82mm,
                IdMagVector33, IdMagScar20, IdMagAn94_30, IdMagHk416_30,
                IdMagFiveseven_20, IdMagQbz191_30, IdMagUmp45_25
            };
        }

        internal static bool IsStandaloneCraftableMagazineId(int itemId) =>
            itemId > 10000 && (
                itemId == IdMagVector33 ||
                itemId == IdMagScar20 ||
                itemId == IdMagAn94_30 ||
                itemId == IdMagHk416_30 ||
                itemId == IdMagFiveseven_20 ||
                itemId == IdMagQbz191_30 ||
                itemId == IdMagUmp45_25
            );

        internal static int[] GetHighTierMagazineIds()
        {
            // 以下 9 款重狙钢匣/螺旋弹匣/霰弹弹鼓/100发机枪弹链箱在独立模式下仅搜刮获取，装工业模组后解锁车床/数控产线
            return new[]
            {
                IdMagSvd10, IdMagP90_50, IdMagAa12_20, IdMagAwm_5,
                IdMagPkm_100, IdMagM240b_100, IdMagM82_10,
                IdMagDeagle_7, IdMagNtw20_3
            };
        }

        internal static bool IsStandaloneCraftableAttachmentId(int itemId) =>
            itemId > 10000 && (
                itemId == IdPartGripVertical ||
                itemId == IdPartGripAngled ||
                itemId == IdPartStockCtrFde
            );

        internal static int[] GetUnlockableTacticalPartIds()
        {
            // 独立模式仅允许在 3D 塑料打印机制作 3 款基础一体注塑聚合物件
            return new[]
            {
                IdPartGripVertical, IdPartGripAngled, IdPartStockCtrFde
            };
        }

        internal static int[] GetHighTierTacticalPartIds()
        {
            // 以下 33 款精密光学/激光/枪灯/金属消音/重型脚架/精密金属托及下挂战术武器在独立模式下仅搜刮获取，装工业模组后解锁产线
            return new[]
            {
                IdPartRmrMicro, IdPartHoloG33, IdPartLpvo1_6x, IdPartSniper12x,
                IdPartThermalNvg, IdPartPeq15Laser,
                IdPartOpticAcog4x, IdPartOpticPso1_4x, IdPartOpticOkp7Reflex,
                IdPartOpticVudu1_10x, IdPartOpticRangefinderDot,
                IdPartBrake50Heavy, IdPartSuppHeavyWrap, IdPartSuppSocomRc2, IdPartCompTactical, IdPartSuppSalvo12,
                IdPartSuppOspreySmg, IdPartSuppDtk4Zenit, IdPartMuzzleNoveskeKx3,
                IdPartMuzzleFullChoke, IdPartMuzzle3ProngFlash,
                IdPartLightX300Laser, IdPartBipodHeavy,
                IdPartGripRk1Zenit, IdPartLightPerst4Green,
                IdPartUbM203Gl, IdPartUbMasterkey, IdPartUbM9Bayonet,
                IdPartStockPrs, IdPartStockUbrHeavy, IdPartStockPt1Zenit, IdPartStockSkeletonTi, IdPartStockMcxFold
            };
        }

        private static string ResolveAssetsDir()
        {
            if (!string.IsNullOrEmpty(_modDllDir))
            {
                string primary = Path.Combine(_modDllDir, "assets");
                if (Directory.Exists(primary)) return primary;
            }
            return Path.Combine(Paths.GameRootPath, "Mods", "ZedArsenal", "assets");
        }

        internal static bool IsValidModRuntimeId(int modRuntimeId) => modRuntimeId > 10000;

        internal static bool IsCrossoverItemId(int itemId) =>
            itemId > 10000 && (
                itemId == IdGunIndGaussRail || itemId == IdGunIndMinigunVulcan ||
                itemId == IdGunIndPulseLaser || itemId == IdGunIndAcidThrower ||
                itemId == IdGunIndPlasmaPlx9 || itemId == IdGunIndArcCannon || itemId == IdGunIndThermiteFlamer ||
                itemId == IdAmmoIndTungstenDart || itemId == IdAmmoIndFusionCell || itemId == IdAmmoIndBioAcidCan ||
                itemId == IdAmmoIndPlasmaCore || itemId == IdAmmoIndArcCap || itemId == IdAmmoIndThermiteFuel ||
                itemId == IdMagIndVulcan300 || itemId == IdMagIndGauss8 || itemId == IdMagIndLaser40 || itemId == IdMagIndAcid25 ||
                itemId == IdMagIndPlasma12 || itemId == IdMagIndArc24 || itemId == IdMagIndThermite40 ||
                itemId == IdPartIndOpticSmartFc || itemId == IdPartIndMuzzleMagCoil ||
                itemId == IdPartIndGripServoGyro || itemId == IdPartIndStockHydraulic
            );

        internal static bool IsCustomWeaponId(int itemId) =>
            itemId > 10000 && (
                itemId == IdGunVector45 || itemId == IdGunBenelliM4 || itemId == IdGunScarH || itemId == IdGunSvd ||
                itemId == IdGunP90 || itemId == IdGunAa12 || itemId == IdGunAn94 || itemId == IdGunAwm ||
                itemId == IdGunPkm || itemId == IdGunM240b || itemId == IdGunM82a1 || itemId == IdGunHk416 ||
                itemId == IdGunMosin || itemId == IdGunSks ||
                itemId == IdGunIndGaussRail || itemId == IdGunIndMinigunVulcan ||
                itemId == IdGunIndPulseLaser || itemId == IdGunIndAcidThrower ||
                itemId == IdGunDeagle50 || itemId == IdGunFiveseven || itemId == IdGunKar98k || itemId == IdGunKsg12 ||
                itemId == IdGunQbz191 || itemId == IdGunUmp45 || itemId == IdGunRpg7 || itemId == IdGunNtw20 ||
                itemId == IdGunIndPlasmaPlx9 || itemId == IdGunIndArcCannon || itemId == IdGunIndThermiteFlamer
            );

        private static void EnsureIdsComputed()
        {
            if (IsValidModRuntimeId(IdShell762x51) && IsValidModRuntimeId(IdShell57x28) &&
                IsValidModRuntimeId(IdShell50Ae) && IsValidModRuntimeId(IdShell58x42) &&
                IsValidModRuntimeId(IdShell20x82) &&
                IsValidModRuntimeId(IdAmmo762x51) && IsValidModRuntimeId(IdGunAwm) &&
                IsValidModRuntimeId(IdGunSks) && IsValidModRuntimeId(IdMagHk416_30) &&
                IsValidModRuntimeId(IdPartRmrMicro) && IsValidModRuntimeId(IdPartStockPrs) &&
                IsValidModRuntimeId(IdPartLightPerst4Green) && IsValidModRuntimeId(IdPartIndStockHydraulic) &&
                IsValidModRuntimeId(IdPartOpticVudu1_10x) && IsValidModRuntimeId(IdPartUbM9Bayonet) &&
                IsValidModRuntimeId(IdMagIndGauss8) && IsValidModRuntimeId(IdMagIndLaser40) &&
                IsValidModRuntimeId(IdMagIndAcid25) &&
                IsValidModRuntimeId(IdGunDeagle50) && IsValidModRuntimeId(IdGunNtw20) &&
                IsValidModRuntimeId(IdGunIndPlasmaPlx9) && IsValidModRuntimeId(IdGunIndThermiteFlamer) &&
                IsValidModRuntimeId(IdMagIndThermite40))
            {
                return;
            }
            IdShell762x51 = BaseModData.ComputeRuntimeId(GUID_SHELL_762X51);
            IdShell762x54r = BaseModData.ComputeRuntimeId(GUID_SHELL_762X54R);
            IdShell545x39 = BaseModData.ComputeRuntimeId(GUID_SHELL_545X39);
            IdShell57x28 = BaseModData.ComputeRuntimeId(GUID_SHELL_57X28);
            IdAmmo762x51 = BaseModData.ComputeRuntimeId(GUID_AMMO_762X51);
            IdAmmo762x54r = BaseModData.ComputeRuntimeId(GUID_AMMO_762X54R);
            IdAmmo545x39 = BaseModData.ComputeRuntimeId(GUID_AMMO_545X39);
            IdAmmo57x28 = BaseModData.ComputeRuntimeId(GUID_AMMO_57X28);
            IdMagVector33 = BaseModData.ComputeRuntimeId(GUID_MAG_VECTOR33);
            IdMagScar20 = BaseModData.ComputeRuntimeId(GUID_MAG_SCARH20);
            IdMagSvd10 = BaseModData.ComputeRuntimeId(GUID_MAG_SVD10);
            IdMagP90_50 = BaseModData.ComputeRuntimeId(GUID_MAG_P90_50);
            IdMagAa12_20 = BaseModData.ComputeRuntimeId(GUID_MAG_AA12_20);
            IdMagAn94_30 = BaseModData.ComputeRuntimeId(GUID_MAG_AN94_30);
            IdMagAwm_5 = BaseModData.ComputeRuntimeId(GUID_MAG_AWM_5);
            IdMagPkm_100 = BaseModData.ComputeRuntimeId(GUID_MAG_PKM_100);
            IdMagM240b_100 = BaseModData.ComputeRuntimeId(GUID_MAG_M240B_100);
            IdMagM82_10 = BaseModData.ComputeRuntimeId(GUID_MAG_M82_10);
            IdMagHk416_30 = BaseModData.ComputeRuntimeId(GUID_MAG_HK416_30);
            IdGunVector45 = BaseModData.ComputeRuntimeId(GUID_GUN_VECTOR45);
            IdGunBenelliM4 = BaseModData.ComputeRuntimeId(GUID_GUN_BENELLI_M4);
            IdGunScarH = BaseModData.ComputeRuntimeId(GUID_GUN_SCAR_H);
            IdGunSvd = BaseModData.ComputeRuntimeId(GUID_GUN_SVD);
            IdGunP90 = BaseModData.ComputeRuntimeId(GUID_GUN_P90);
            IdGunAa12 = BaseModData.ComputeRuntimeId(GUID_GUN_AA12);
            IdGunAn94 = BaseModData.ComputeRuntimeId(GUID_GUN_AN94);
            IdGunAwm = BaseModData.ComputeRuntimeId(GUID_GUN_AWM);
            IdGunPkm = BaseModData.ComputeRuntimeId(GUID_GUN_PKM);
            IdGunM240b = BaseModData.ComputeRuntimeId(GUID_GUN_M240B);
            IdGunM82a1 = BaseModData.ComputeRuntimeId(GUID_GUN_M82A1);
            IdGunHk416 = BaseModData.ComputeRuntimeId(GUID_GUN_HK416);
            IdGunMosin = BaseModData.ComputeRuntimeId(GUID_GUN_MOSIN);
            IdGunSks = BaseModData.ComputeRuntimeId(GUID_GUN_SKS);
            IdPartRmrMicro = BaseModData.ComputeRuntimeId(GUID_PART_RMR_MICRO);
            IdPartHoloG33 = BaseModData.ComputeRuntimeId(GUID_PART_HOLO_G33);
            IdPartLpvo1_6x = BaseModData.ComputeRuntimeId(GUID_PART_LPVO_1_6X);
            IdPartSniper12x = BaseModData.ComputeRuntimeId(GUID_PART_SNIPER_12X);
            IdPartThermalNvg = BaseModData.ComputeRuntimeId(GUID_PART_THERMAL_NVG);
            IdPartPeq15Laser = BaseModData.ComputeRuntimeId(GUID_PART_PEQ15_LASER);
            IdPartBrake50Heavy = BaseModData.ComputeRuntimeId(GUID_PART_BRAKE_50_HEAVY);
            IdPartSuppHeavyWrap = BaseModData.ComputeRuntimeId(GUID_PART_SUPP_HEAVY_WRAP);
            IdPartSuppSocomRc2 = BaseModData.ComputeRuntimeId(GUID_PART_SUPP_SOCOM_RC2);
            IdPartCompTactical = BaseModData.ComputeRuntimeId(GUID_PART_COMP_TACTICAL);
            IdPartSuppSalvo12 = BaseModData.ComputeRuntimeId(GUID_PART_SUPP_SALVO12);
            IdPartGripVertical = BaseModData.ComputeRuntimeId(GUID_PART_GRIP_VERTICAL);
            IdPartGripAngled = BaseModData.ComputeRuntimeId(GUID_PART_GRIP_ANGLED);
            IdPartLightX300Laser = BaseModData.ComputeRuntimeId(GUID_PART_LIGHT_X300_LASER);
            IdPartBipodHeavy = BaseModData.ComputeRuntimeId(GUID_PART_BIPOD_HEAVY);
            IdPartStockPrs = BaseModData.ComputeRuntimeId(GUID_PART_STOCK_PRS);
            IdPartStockCtrFde = BaseModData.ComputeRuntimeId(GUID_PART_STOCK_CTR_FDE);
            IdPartStockUbrHeavy = BaseModData.ComputeRuntimeId(GUID_PART_STOCK_UBR_HEAVY);
            IdPartStockPt1Zenit = BaseModData.ComputeRuntimeId(GUID_PART_STOCK_PT1_ZENIT);
            IdPartStockSkeletonTi = BaseModData.ComputeRuntimeId(GUID_PART_STOCK_SKELETON_TI);
            IdPartOpticAcog4x = BaseModData.ComputeRuntimeId(GUID_PART_OPTIC_ACOG_4X);
            IdPartOpticPso1_4x = BaseModData.ComputeRuntimeId(GUID_PART_OPTIC_PSO1_4X);
            IdPartOpticOkp7Reflex = BaseModData.ComputeRuntimeId(GUID_PART_OPTIC_OKP7_REFLEX);
            IdPartSuppOspreySmg = BaseModData.ComputeRuntimeId(GUID_PART_SUPP_OSPREY_SMG);
            IdPartSuppDtk4Zenit = BaseModData.ComputeRuntimeId(GUID_PART_SUPP_DTK4_ZENIT);
            IdPartMuzzleNoveskeKx3 = BaseModData.ComputeRuntimeId(GUID_PART_MUZZLE_NOVESKE_KX3);
            IdPartGripRk1Zenit = BaseModData.ComputeRuntimeId(GUID_PART_GRIP_RK1_ZENIT);
            IdPartLightPerst4Green = BaseModData.ComputeRuntimeId(GUID_PART_LIGHT_PERST4_GREEN);
            IdPartOpticVudu1_10x = BaseModData.ComputeRuntimeId(GUID_PART_OPTIC_VUDU_1_10X);
            IdPartOpticRangefinderDot = BaseModData.ComputeRuntimeId(GUID_PART_OPTIC_RANGEFINDER_DOT);
            IdPartMuzzleFullChoke = BaseModData.ComputeRuntimeId(GUID_PART_MUZZLE_FULL_CHOKE);
            IdPartMuzzle3ProngFlash = BaseModData.ComputeRuntimeId(GUID_PART_MUZZLE_3PRONG_FLASH);
            IdPartStockMcxFold = BaseModData.ComputeRuntimeId(GUID_PART_STOCK_MCX_FOLD);
            IdPartUbM203Gl = BaseModData.ComputeRuntimeId(GUID_PART_UB_M203_GL);
            IdPartUbMasterkey = BaseModData.ComputeRuntimeId(GUID_PART_UB_MASTERKEY);
            IdPartUbM9Bayonet = BaseModData.ComputeRuntimeId(GUID_PART_UB_M9_BAYONET);
            IdGunIndGaussRail = BaseModData.ComputeRuntimeId(GUID_GUN_IND_GAUSS_RAIL);
            IdGunIndMinigunVulcan = BaseModData.ComputeRuntimeId(GUID_GUN_IND_MINIGUN_VULCAN);
            IdGunIndPulseLaser = BaseModData.ComputeRuntimeId(GUID_GUN_IND_PULSE_LASER);
            IdGunIndAcidThrower = BaseModData.ComputeRuntimeId(GUID_GUN_IND_ACID_THROWER);
            IdAmmoIndTungstenDart = BaseModData.ComputeRuntimeId(GUID_AMMO_IND_TUNGSTEN_DART);
            IdAmmoIndFusionCell = BaseModData.ComputeRuntimeId(GUID_AMMO_IND_FUSION_CELL);
            IdAmmoIndBioAcidCan = BaseModData.ComputeRuntimeId(GUID_AMMO_IND_BIO_ACID_CAN);
            IdMagIndVulcan300 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_VULCAN_300);
            IdMagIndGauss8 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_GAUSS_8);
            IdMagIndLaser40 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_LASER_40);
            IdMagIndAcid25 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_ACID_25);

            IdGunDeagle50 = BaseModData.ComputeRuntimeId(GUID_GUN_DEAGLE50);
            IdGunFiveseven = BaseModData.ComputeRuntimeId(GUID_GUN_FIVESEVEN);
            IdGunKar98k = BaseModData.ComputeRuntimeId(GUID_GUN_KAR98K);
            IdGunKsg12 = BaseModData.ComputeRuntimeId(GUID_GUN_KSG12);
            IdGunQbz191 = BaseModData.ComputeRuntimeId(GUID_GUN_QBZ191);
            IdGunUmp45 = BaseModData.ComputeRuntimeId(GUID_GUN_UMP45);
            IdGunRpg7 = BaseModData.ComputeRuntimeId(GUID_GUN_RPG7);
            IdGunNtw20 = BaseModData.ComputeRuntimeId(GUID_GUN_NTW20);
            IdGunIndPlasmaPlx9 = BaseModData.ComputeRuntimeId(GUID_GUN_IND_PLASMA_PLX9);
            IdGunIndArcCannon = BaseModData.ComputeRuntimeId(GUID_GUN_IND_ARC_CANNON);
            IdGunIndThermiteFlamer = BaseModData.ComputeRuntimeId(GUID_GUN_IND_THERMITE_FLAMER);

            IdAmmo50Ae = BaseModData.ComputeRuntimeId(GUID_AMMO_50AE);
            IdShell50Ae = BaseModData.ComputeRuntimeId(GUID_SHELL_50AE);
            IdAmmo58x42 = BaseModData.ComputeRuntimeId(GUID_AMMO_58X42);
            IdShell58x42 = BaseModData.ComputeRuntimeId(GUID_SHELL_58X42);
            IdAmmoPg7vRocket = BaseModData.ComputeRuntimeId(GUID_AMMO_PG7V_ROCKET);
            IdAmmo20x82mm = BaseModData.ComputeRuntimeId(GUID_AMMO_20X82MM);
            IdShell20x82 = BaseModData.ComputeRuntimeId(GUID_SHELL_20X82);
            IdAmmoIndPlasmaCore = BaseModData.ComputeRuntimeId(GUID_AMMO_IND_PLASMA_CORE);
            IdAmmoIndArcCap = BaseModData.ComputeRuntimeId(GUID_AMMO_IND_ARC_CAP);
            IdAmmoIndThermiteFuel = BaseModData.ComputeRuntimeId(GUID_AMMO_IND_THERMITE_FUEL);

            IdMagDeagle_7 = BaseModData.ComputeRuntimeId(GUID_MAG_DEAGLE_7);
            IdMagFiveseven_20 = BaseModData.ComputeRuntimeId(GUID_MAG_FIVESEVEN_20);
            IdMagQbz191_30 = BaseModData.ComputeRuntimeId(GUID_MAG_QBZ191_30);
            IdMagUmp45_25 = BaseModData.ComputeRuntimeId(GUID_MAG_UMP45_25);
            IdMagNtw20_3 = BaseModData.ComputeRuntimeId(GUID_MAG_NTW20_3);
            IdMagIndPlasma12 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_PLASMA_12);
            IdMagIndArc24 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_ARC_24);
            IdMagIndThermite40 = BaseModData.ComputeRuntimeId(GUID_MAG_IND_THERMITE_40);
            IdPartIndOpticSmartFc = BaseModData.ComputeRuntimeId(GUID_PART_IND_OPTIC_SMART_FC);
            IdPartIndMuzzleMagCoil = BaseModData.ComputeRuntimeId(GUID_PART_IND_MUZZLE_MAG_COIL);
            IdPartIndGripServoGyro = BaseModData.ComputeRuntimeId(GUID_PART_IND_GRIP_SERVO_GYRO);
            IdPartIndStockHydraulic = BaseModData.ComputeRuntimeId(GUID_PART_IND_STOCK_HYDRAULIC);

            int[] allIds =
            {
                IdShell762x51, IdShell762x54r, IdShell545x39, IdShell57x28, IdShell50Ae, IdShell58x42, IdShell20x82,
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo57x28, IdAmmo50Ae, IdAmmo58x42, IdAmmoPg7vRocket, IdAmmo20x82mm,
                IdMagVector33, IdMagScar20, IdMagSvd10,
                IdMagP90_50, IdMagAa12_20, IdMagAn94_30, IdMagAwm_5,
                IdMagPkm_100, IdMagM240b_100, IdMagM82_10, IdMagHk416_30,
                IdMagDeagle_7, IdMagFiveseven_20, IdMagQbz191_30, IdMagUmp45_25, IdMagNtw20_3,
                IdGunVector45, IdGunBenelliM4, IdGunScarH, IdGunSvd,
                IdGunP90, IdGunAa12, IdGunAn94, IdGunAwm,
                IdGunPkm, IdGunM240b, IdGunM82a1, IdGunHk416, IdGunMosin, IdGunSks,
                IdGunDeagle50, IdGunFiveseven, IdGunKar98k, IdGunKsg12,
                IdGunQbz191, IdGunUmp45, IdGunRpg7, IdGunNtw20,
                IdPartRmrMicro, IdPartHoloG33, IdPartLpvo1_6x, IdPartSniper12x,
                IdPartThermalNvg, IdPartPeq15Laser,
                IdPartBrake50Heavy, IdPartSuppHeavyWrap, IdPartSuppSocomRc2, IdPartCompTactical, IdPartSuppSalvo12,
                IdPartGripVertical, IdPartGripAngled, IdPartLightX300Laser, IdPartBipodHeavy, IdPartStockPrs,
                IdPartStockCtrFde, IdPartStockUbrHeavy, IdPartStockPt1Zenit, IdPartStockSkeletonTi,
                IdPartOpticAcog4x, IdPartOpticPso1_4x, IdPartOpticOkp7Reflex,
                IdPartSuppOspreySmg, IdPartSuppDtk4Zenit, IdPartMuzzleNoveskeKx3,
                IdPartGripRk1Zenit, IdPartLightPerst4Green,
                IdPartOpticVudu1_10x, IdPartOpticRangefinderDot,
                IdPartMuzzleFullChoke, IdPartMuzzle3ProngFlash, IdPartStockMcxFold,
                IdPartUbM203Gl, IdPartUbMasterkey, IdPartUbM9Bayonet,
                IdGunIndGaussRail, IdGunIndMinigunVulcan, IdGunIndPulseLaser, IdGunIndAcidThrower,
                IdGunIndPlasmaPlx9, IdGunIndArcCannon, IdGunIndThermiteFlamer,
                IdAmmoIndTungstenDart, IdAmmoIndFusionCell, IdAmmoIndBioAcidCan,
                IdAmmoIndPlasmaCore, IdAmmoIndArcCap, IdAmmoIndThermiteFuel,
                IdMagIndVulcan300, IdMagIndGauss8, IdMagIndLaser40, IdMagIndAcid25,
                IdMagIndPlasma12, IdMagIndArc24, IdMagIndThermite40,
                IdPartIndOpticSmartFc, IdPartIndMuzzleMagCoil, IdPartIndGripServoGyro, IdPartIndStockHydraulic
            };
            var seenIds = new HashSet<int>();
            for (int i = 0; i < allIds.Length; i++)
            {
                if (!IsValidModRuntimeId(allIds[i]) || !seenIds.Add(allIds[i]))
                {
                    ZedArsenalPlugin.LogSource?.LogError($"[Phase2] Computed invalid or duplicate runtimeId at index {i}: {allIds[i]}");
                }
            }
        }


        private static void EnsurePackagesBuilt()
        {
            EnsureIdsComputed();
            if (_packages != null) return;

            _packages = new[]
            {
                new ModItemPackage("Ammo", GUID_AMMO_762X51, "ammo_762x51.png", BuildAmmo762x51Json),
                new ModItemPackage("Ammo", GUID_AMMO_762X54R, "ammo_762x54r.png", BuildAmmo762x54rJson),
                new ModItemPackage("Ammo", GUID_AMMO_545X39, "ammo_545x39.png", BuildAmmo545x39Json),
                new ModItemPackage("Ammo", GUID_AMMO_57X28, "ammo_57x28.png", BuildAmmo57x28Json),
                new ModItemPackage("Magazine", GUID_MAG_VECTOR33, "mag_vector33.png", BuildMagVector33Json),
                new ModItemPackage("Magazine", GUID_MAG_SCARH20, "mag_scarh20.png", BuildMagScar20Json),
                new ModItemPackage("Magazine", GUID_MAG_SVD10, "mag_svd10.png", BuildMagSvd10Json),
                new ModItemPackage("Magazine", GUID_MAG_P90_50, "mag_p90_50.png", BuildMagP90_50Json),
                new ModItemPackage("Magazine", GUID_MAG_AA12_20, "mag_aa12_20.png", BuildMagAa12_20Json),
                new ModItemPackage("Magazine", GUID_MAG_AN94_30, "mag_an94_30.png", BuildMagAn94_30Json),
                new ModItemPackage("Magazine", GUID_MAG_AWM_5, "mag_awm_5.png", BuildMagAwm_5Json),
                new ModItemPackage("Magazine", GUID_MAG_PKM_100, "mag_pkm_100.png", BuildMagPkm100Json),
                new ModItemPackage("Magazine", GUID_MAG_M240B_100, "mag_m240b_100.png", BuildMagM240b100Json),
                new ModItemPackage("Magazine", GUID_MAG_M82_10, "mag_m82_10.png", BuildMagM82_10Json),
                new ModItemPackage("Magazine", GUID_MAG_HK416_30, "mag_hk416_30.png", BuildMagHk416_30Json),
                new ModItemPackage("RangedWeapon", GUID_GUN_VECTOR45, "vector45_64x32.png", BuildWeaponVector45Json, new[]
                {
                    ("fireClip", "sfx_vector_fire.wav"),
                    ("reloadClip", "sfx_vector_reload.wav"),
                    ("reloadFinishedClip", "sfx_vector_reload_finish.wav")
                }, new[]
                {
                    "sfx_vector_fire_1.wav", "sfx_vector_fire_2.wav", "sfx_vector_fire_3.wav", "sfx_vector_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_BENELLI_M4, "benelli_m4_96x32.png", BuildWeaponBenelliM4Json, new[]
                {
                    ("fireClip", "sfx_benelli_fire.wav"),
                    ("fillingClip", "sfx_benelli_filling.wav"),
                    ("reloadClip", "sfx_benelli_reload.wav"),
                    ("reloadFinishedClip", "sfx_benelli_reload_finish.wav")
                }, new[]
                {
                    "sfx_benelli_fire_1.wav", "sfx_benelli_fire_2.wav", "sfx_benelli_fire_3.wav", "sfx_benelli_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_SCAR_H, "scar_h_96x32.png", BuildWeaponScarHJson, new[]
                {
                    ("fireClip", "sfx_scar_fire.wav"),
                    ("reloadClip", "sfx_scar_reload.wav"),
                    ("reloadFinishedClip", "sfx_scar_reload_finish.wav")
                }, new[]
                {
                    "sfx_scar_fire_1.wav", "sfx_scar_fire_2.wav", "sfx_scar_fire_3.wav", "sfx_scar_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_SVD, "svd_112x32.png", BuildWeaponSvdJson, new[]
                {
                    ("fireClip", "sfx_svd_fire.wav"),
                    ("reloadClip", "sfx_svd_reload.wav"),
                    ("reloadFinishedClip", "sfx_svd_reload_finish.wav")
                }, new[]
                {
                    "sfx_svd_fire_1.wav", "sfx_svd_fire_2.wav", "sfx_svd_fire_3.wav", "sfx_svd_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_P90, "p90_64x32.png", BuildWeaponP90Json, new[]
                {
                    ("fireClip", "sfx_p90_fire.wav"),
                    ("reloadClip", "sfx_p90_reload.wav"),
                    ("reloadFinishedClip", "sfx_p90_reload_finish.wav")
                }, new[]
                {
                    "sfx_p90_fire_1.wav", "sfx_p90_fire_2.wav", "sfx_p90_fire_3.wav", "sfx_p90_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_AA12, "aa12_96x32.png", BuildWeaponAa12Json, new[]
                {
                    ("fireClip", "sfx_aa12_fire.wav"),
                    ("reloadClip", "sfx_aa12_reload.wav"),
                    ("reloadFinishedClip", "sfx_aa12_reload_finish.wav")
                }, new[]
                {
                    "sfx_aa12_fire_1.wav", "sfx_aa12_fire_2.wav", "sfx_aa12_fire_3.wav", "sfx_aa12_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_AN94, "an94_96x32.png", BuildWeaponAn94Json, new[]
                {
                    ("fireClip", "sfx_an94_fire.wav"),
                    ("reloadClip", "sfx_an94_reload.wav"),
                    ("reloadFinishedClip", "sfx_an94_reload_finish.wav")
                }, new[]
                {
                    "sfx_an94_fire_1.wav", "sfx_an94_fire_2.wav", "sfx_an94_fire_3.wav", "sfx_an94_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_AWM, "awm_112x32.png", BuildWeaponAwmJson, new[]
                {
                    ("fireClip", "sfx_awm_fire.wav"),
                    ("reloadClip", "sfx_awm_reload.wav"),
                    ("reloadFinishedClip", "sfx_awm_reload_finish.wav"),
                    ("boltActionClip", "sfx_awm_bolt.wav")
                }, new[]
                {
                    "sfx_awm_fire_1.wav", "sfx_awm_fire_2.wav", "sfx_awm_fire_3.wav", "sfx_awm_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_PKM, "pkm_112x32.png", BuildWeaponPkmJson, new[]
                {
                    ("fireClip", "sfx_pkm_fire.wav"),
                    ("reloadClip", "sfx_pkm_reload.wav"),
                    ("reloadFinishedClip", "sfx_pkm_reload_finish.wav")
                }, new[]
                {
                    "sfx_pkm_fire_1.wav", "sfx_pkm_fire_2.wav", "sfx_pkm_fire_3.wav", "sfx_pkm_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_M240B, "m240b_112x32.png", BuildWeaponM240bJson, new[]
                {
                    ("fireClip", "sfx_m240b_fire.wav"),
                    ("reloadClip", "sfx_m240b_reload.wav"),
                    ("reloadFinishedClip", "sfx_m240b_reload_finish.wav")
                }, new[]
                {
                    "sfx_m240b_fire_1.wav", "sfx_m240b_fire_2.wav", "sfx_m240b_fire_3.wav", "sfx_m240b_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_M82A1, "m82a1_112x32.png", BuildWeaponM82a1Json, new[]
                {
                    ("fireClip", "sfx_m82_fire.wav"),
                    ("reloadClip", "sfx_m82_reload.wav"),
                    ("reloadFinishedClip", "sfx_m82_reload_finish.wav")
                }, new[]
                {
                    "sfx_m82_fire_1.wav", "sfx_m82_fire_2.wav", "sfx_m82_fire_3.wav", "sfx_m82_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_HK416, "hk416_96x32.png", BuildWeaponHk416Json, new[]
                {
                    ("fireClip", "sfx_hk416_fire.wav"),
                    ("reloadClip", "sfx_hk416_reload.wav"),
                    ("reloadFinishedClip", "sfx_hk416_reload_finish.wav")
                }, new[]
                {
                    "sfx_hk416_fire_1.wav", "sfx_hk416_fire_2.wav", "sfx_hk416_fire_3.wav", "sfx_hk416_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_MOSIN, "mosin_112x32.png", BuildWeaponMosinJson, new[]
                {
                    ("fireClip", "sfx_mosin_fire.wav"),
                    ("fillingClip", "sfx_mosin_filling.wav"),
                    ("reloadClip", "sfx_mosin_reload.wav"),
                    ("reloadFinishedClip", "sfx_mosin_reload_finish.wav"),
                    ("boltActionClip", "sfx_mosin_bolt.wav")
                }, new[]
                {
                    "sfx_mosin_fire_1.wav", "sfx_mosin_fire_2.wav", "sfx_mosin_fire_3.wav", "sfx_mosin_fire_4.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_SKS, "sks_96x32.png", BuildWeaponSksJson, new[]
                {
                    ("fireClip", "sfx_sks_fire.wav"),
                    ("fillingClip", "sfx_sks_filling.wav"),
                    ("reloadClip", "sfx_sks_reload.wav"),
                    ("reloadFinishedClip", "sfx_sks_reload_finish.wav")
                }, new[]
                {
                    "sfx_sks_fire_1.wav", "sfx_sks_fire_2.wav", "sfx_sks_fire_3.wav", "sfx_sks_fire_4.wav"
                }),
                new ModItemPackage("GunPart", GUID_PART_RMR_MICRO, "part_rmr_micro.png", BuildPartRmrMicroJson),
                new ModItemPackage("GunPart", GUID_PART_HOLO_G33, "part_holo_g33.png", BuildPartHoloG33Json),
                new ModItemPackage("GunPart", GUID_PART_LPVO_1_6X, "part_lpvo_1_6x.png", BuildPartLpvo1_6xJson),
                new ModItemPackage("GunPart", GUID_PART_SNIPER_12X, "part_sniper_12x.png", BuildPartSniper12xJson),
                new ModItemPackage("GunPart", GUID_PART_THERMAL_NVG, "part_thermal_nvg.png", BuildPartThermalNvgJson),
                new ModItemPackage("GunPart", GUID_PART_PEQ15_LASER, "part_peq15_laser.png", BuildPartPeq15LaserJson),
                new ModItemPackage("GunPart", GUID_PART_BRAKE_50_HEAVY, "part_brake_50_heavy.png", BuildPartBrake50HeavyJson),
                new ModItemPackage("GunPart", GUID_PART_SUPP_HEAVY_WRAP, "part_supp_heavy_wrap.png", BuildPartSuppHeavyWrapJson),
                new ModItemPackage("GunPart", GUID_PART_SUPP_SOCOM_RC2, "part_supp_socom_rc2.png", BuildPartSuppSocomRc2Json),
                new ModItemPackage("GunPart", GUID_PART_COMP_TACTICAL, "part_comp_tactical.png", BuildPartCompTacticalJson),
                new ModItemPackage("GunPart", GUID_PART_SUPP_SALVO12, "part_supp_salvo12.png", BuildPartSuppSalvo12Json),
                new ModItemPackage("GunPart", GUID_PART_GRIP_VERTICAL, "part_grip_vertical.png", BuildPartGripVerticalJson),
                new ModItemPackage("GunPart", GUID_PART_GRIP_ANGLED, "part_grip_angled.png", BuildPartGripAngledJson),
                new ModItemPackage("GunPart", GUID_PART_LIGHT_X300_LASER, "part_light_x300_laser.png", BuildPartLightX300LaserJson),
                new ModItemPackage("GunPart", GUID_PART_BIPOD_HEAVY, "part_bipod_heavy.png", BuildPartBipodHeavyJson),
                new ModItemPackage("GunPart", GUID_PART_STOCK_PRS, "part_stock_prs.png", BuildPartStockPrsJson),
                new ModItemPackage("GunPart", GUID_PART_STOCK_CTR_FDE, "part_stock_ctr_fde.png", BuildPartStockCtrFdeJson),
                new ModItemPackage("GunPart", GUID_PART_STOCK_UBR_HEAVY, "part_stock_ubr_heavy.png", BuildPartStockUbrHeavyJson),
                new ModItemPackage("GunPart", GUID_PART_STOCK_PT1_ZENIT, "part_stock_pt1_zenit.png", BuildPartStockPt1ZenitJson),
                new ModItemPackage("GunPart", GUID_PART_STOCK_SKELETON_TI, "part_stock_skeleton_ti.png", BuildPartStockSkeletonTiJson),
                new ModItemPackage("GunPart", GUID_PART_OPTIC_ACOG_4X, "part_optic_acog_4x.png", BuildPartOpticAcog4xJson),
                new ModItemPackage("GunPart", GUID_PART_OPTIC_PSO1_4X, "part_optic_pso1_4x.png", BuildPartOpticPso1_4xJson),
                new ModItemPackage("GunPart", GUID_PART_OPTIC_OKP7_REFLEX, "part_optic_okp7_reflex.png", BuildPartOpticOkp7ReflexJson),
                new ModItemPackage("GunPart", GUID_PART_SUPP_OSPREY_SMG, "part_supp_osprey_smg.png", BuildPartSuppOspreySmgJson),
                new ModItemPackage("GunPart", GUID_PART_SUPP_DTK4_ZENIT, "part_supp_dtk4_zenit.png", BuildPartSuppDtk4ZenitJson),
                new ModItemPackage("GunPart", GUID_PART_MUZZLE_NOVESKE_KX3, "part_muzzle_noveske_kx3.png", BuildPartMuzzleNoveskeKx3Json),
                new ModItemPackage("GunPart", GUID_PART_GRIP_RK1_ZENIT, "part_grip_rk1_zenit.png", BuildPartGripRk1ZenitJson),
                new ModItemPackage("GunPart", GUID_PART_LIGHT_PERST4_GREEN, "part_light_perst4_green.png", BuildPartLightPerst4GreenJson),
                new ModItemPackage("Ammo", GUID_AMMO_IND_TUNGSTEN_DART, "ammo_ind_tungsten_dart.png", BuildAmmoIndTungstenDartJson, isCrossover: true),
                new ModItemPackage("Ammo", GUID_AMMO_IND_FUSION_CELL, "ammo_ind_fusion_cell.png", BuildAmmoIndFusionCellJson, isCrossover: true),
                new ModItemPackage("Ammo", GUID_AMMO_IND_BIO_ACID_CAN, "ammo_ind_bio_acid_can.png", BuildAmmoIndBioAcidCanJson, isCrossover: true),
                new ModItemPackage("Magazine", GUID_MAG_IND_VULCAN_300, "mag_ind_vulcan_300.png", BuildMagIndVulcan300Json, isCrossover: true),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_GAUSS_RAIL, "gun_ind_gauss_rail.png", BuildWeaponIndGaussRailJson, new[]
                {
                    ("fireClip", "ind_gauss_fire_01.wav"),
                    ("reloadClip", "ind_gauss_reload.wav"),
                    ("reloadFinishedClip", "ind_gauss_reload_end.wav")
                }, new[]
                {
                    "ind_gauss_fire_01.wav", "ind_gauss_fire_02.wav", "ind_gauss_fire_03.wav"
                }, isCrossover: true),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_MINIGUN_VULCAN, "gun_ind_minigun_vulcan.png", BuildWeaponIndMinigunVulcanJson, new[]
                {
                    ("fireClip", "ind_vulcan_fire_01.wav"),
                    ("reloadClip", "ind_vulcan_reload.wav"),
                    ("reloadFinishedClip", "ind_vulcan_reload_end.wav")
                }, new[]
                {
                    "ind_vulcan_fire_01.wav", "ind_vulcan_fire_02.wav", "ind_vulcan_fire_03.wav"
                }, isCrossover: true),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_PULSE_LASER, "gun_ind_pulse_laser.png", BuildWeaponIndPulseLaserJson, new[]
                {
                    ("fireClip", "ind_laser_fire_01.wav"),
                    ("reloadClip", "ind_laser_reload.wav"),
                    ("reloadFinishedClip", "ind_laser_reload_end.wav")
                }, new[]
                {
                    "ind_laser_fire_01.wav", "ind_laser_fire_02.wav", "ind_laser_fire_03.wav"
                }, isCrossover: true),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_ACID_THROWER, "gun_ind_acid_thrower.png", BuildWeaponIndAcidThrowerJson, new[]
                {
                    ("fireClip", "ind_acid_fire_01.wav"),
                    ("reloadClip", "ind_acid_reload.wav"),
                    ("reloadFinishedClip", "ind_acid_reload_end.wav")
                }, new[]
                {
                    "ind_acid_fire_01.wav", "ind_acid_fire_02.wav", "ind_acid_fire_03.wav"
                }, isCrossover: true),
                new ModItemPackage("GunPart", GUID_PART_IND_OPTIC_SMART_FC, "part_ind_optic_smart_fc.png", BuildPartIndOpticSmartFcJson, isCrossover: true),
                new ModItemPackage("GunPart", GUID_PART_IND_MUZZLE_MAG_COIL, "part_ind_muzzle_mag_coil.png", BuildPartIndMuzzleMagCoilJson, isCrossover: true),
                new ModItemPackage("GunPart", GUID_PART_IND_GRIP_SERVO_GYRO, "part_ind_grip_servo_gyro.png", BuildPartIndGripServoGyroJson, isCrossover: true),
                new ModItemPackage("GunPart", GUID_PART_IND_STOCK_HYDRAULIC, "part_ind_stock_hydraulic.png", BuildPartIndStockHydraulicJson, isCrossover: true),
                new ModItemPackage("Magazine", GUID_MAG_IND_GAUSS_8, "mag_ind_gauss_8.png", BuildMagIndGauss8Json, isCrossover: true),
                new ModItemPackage("Magazine", GUID_MAG_IND_LASER_40, "mag_ind_laser_40.png", BuildMagIndLaser40Json, isCrossover: true),
                new ModItemPackage("Magazine", GUID_MAG_IND_ACID_25, "mag_ind_acid_25.png", BuildMagIndAcid25Json, isCrossover: true),
                new ModItemPackage("GunPart", GUID_PART_OPTIC_VUDU_1_10X, "part_optic_vudu_1_10x.png", BuildPartOpticVudu1_10xJson),
                new ModItemPackage("GunPart", GUID_PART_OPTIC_RANGEFINDER_DOT, "part_optic_rangefinder_dot.png", BuildPartOpticRangefinderDotJson),
                new ModItemPackage("GunPart", GUID_PART_MUZZLE_FULL_CHOKE, "part_muzzle_full_choke.png", BuildPartMuzzleFullChokeJson),
                new ModItemPackage("GunPart", GUID_PART_MUZZLE_3PRONG_FLASH, "part_muzzle_3prong_flash.png", BuildPartMuzzle3ProngFlashJson),
                new ModItemPackage("GunPart", GUID_PART_STOCK_MCX_FOLD, "part_stock_mcx_fold.png", BuildPartStockMcxFoldJson),
                new ModItemPackage("GunPart", GUID_PART_UB_M203_GL, "part_ub_m203_gl.png", BuildPartUbM203GlJson),
                new ModItemPackage("GunPart", GUID_PART_UB_MASTERKEY, "part_ub_masterkey.png", BuildPartUbMasterkeyJson),
                new ModItemPackage("GunPart", GUID_PART_UB_M9_BAYONET, "part_ub_m9_bayonet.png", BuildPartUbM9BayonetJson),
                // Stage 2B：7 弹药 + 8 弹匣 + 11 武器（含 sfx 槽与随机变体池）
                new ModItemPackage("Ammo", GUID_AMMO_50AE, "ammo_50ae.png", BuildAmmo50AeJson),
                new ModItemPackage("Ammo", GUID_AMMO_58X42, "ammo_58x42.png", BuildAmmo58x42Json),
                new ModItemPackage("Ammo", GUID_AMMO_PG7V_ROCKET, "ammo_pg7v_rocket.png", BuildAmmoPg7vRocketJson),
                new ModItemPackage("Ammo", GUID_AMMO_20X82MM, "ammo_20x82mm.png", BuildAmmo20x82mmJson),
                new ModItemPackage("Ammo", GUID_AMMO_IND_PLASMA_CORE, "ammo_ind_plasma_core.png", BuildAmmoIndPlasmaCoreJson),
                new ModItemPackage("Ammo", GUID_AMMO_IND_ARC_CAP, "ammo_ind_arc_capacitor.png", BuildAmmoIndArcCapJson),
                new ModItemPackage("Ammo", GUID_AMMO_IND_THERMITE_FUEL, "ammo_ind_thermite_gel.png", BuildAmmoIndThermiteFuelJson),
                new ModItemPackage("Magazine", GUID_MAG_DEAGLE_7, "mag_deagle_7.png", BuildMagDeagle7Json),
                new ModItemPackage("Magazine", GUID_MAG_FIVESEVEN_20, "mag_fiveseven_20.png", BuildMagFiveseven20Json),
                new ModItemPackage("Magazine", GUID_MAG_QBZ191_30, "mag_qbz191_30.png", BuildMagQbz191_30Json),
                new ModItemPackage("Magazine", GUID_MAG_UMP45_25, "mag_ump45_25.png", BuildMagUmp45_25Json),
                new ModItemPackage("Magazine", GUID_MAG_NTW20_3, "mag_ntw20_3.png", BuildMagNtw20_3Json),
                new ModItemPackage("Magazine", GUID_MAG_IND_PLASMA_12, "mag_ind_plasma_12.png", BuildMagIndPlasma12Json),
                new ModItemPackage("Magazine", GUID_MAG_IND_ARC_24, "mag_ind_arc_24.png", BuildMagIndArc24Json),
                new ModItemPackage("Magazine", GUID_MAG_IND_THERMITE_40, "mag_ind_thermite_40.png", BuildMagIndThermite40Json),
                new ModItemPackage("RangedWeapon", GUID_GUN_DEAGLE50, "deagle50_48x32.png", BuildWeaponDeagle50Json, new[]
                {
                    ("fireClip", "sfx_deagle50_fire.wav"),
                    ("reloadClip", "sfx_deagle50_reload.wav"),
                    ("reloadFinishedClip", "sfx_deagle50_reload_finish.wav")
                }, new[]
                {
                    "sfx_deagle50_fire_1.wav", "sfx_deagle50_fire_2.wav", "sfx_deagle50_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_FIVESEVEN, "fiveseven_48x32.png", BuildWeaponFivesevenJson, new[]
                {
                    ("fireClip", "sfx_fiveseven_fire.wav"),
                    ("reloadClip", "sfx_fiveseven_reload.wav"),
                    ("reloadFinishedClip", "sfx_fiveseven_reload_finish.wav")
                }, new[]
                {
                    "sfx_fiveseven_fire_1.wav", "sfx_fiveseven_fire_2.wav", "sfx_fiveseven_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_KAR98K, "kar98k_112x32.png", BuildWeaponKar98kJson, new[]
                {
                    ("fireClip", "sfx_kar98k_fire.wav"),
                    ("fillingClip", "sfx_kar98k_filling.wav"),
                    ("reloadClip", "sfx_kar98k_reload.wav"),
                    ("reloadFinishedClip", "sfx_kar98k_reload_finish.wav"),
                    ("boltActionClip", "sfx_kar98k_bolt.wav")
                }, new[]
                {
                    "sfx_kar98k_fire_1.wav", "sfx_kar98k_fire_2.wav", "sfx_kar98k_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_KSG12, "ksg12_64x32.png", BuildWeaponKsg12Json, new[]
                {
                    ("fireClip", "sfx_ksg12_fire.wav"),
                    ("fillingClip", "sfx_ksg12_filling.wav"),
                    ("reloadClip", "sfx_ksg12_reload.wav"),
                    ("reloadFinishedClip", "sfx_ksg12_reload_finish.wav"),
                    ("boltActionClip", "sfx_ksg12_pump.wav")
                }, new[]
                {
                    "sfx_ksg12_fire_1.wav", "sfx_ksg12_fire_2.wav", "sfx_ksg12_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_QBZ191, "qbz191_96x32.png", BuildWeaponQbz191Json, new[]
                {
                    ("fireClip", "sfx_qbz191_fire.wav"),
                    ("reloadClip", "sfx_qbz191_reload.wav"),
                    ("reloadFinishedClip", "sfx_qbz191_reload_finish.wav")
                }, new[]
                {
                    "sfx_qbz191_fire_1.wav", "sfx_qbz191_fire_2.wav", "sfx_qbz191_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_UMP45, "ump45_64x32.png", BuildWeaponUmp45Json, new[]
                {
                    ("fireClip", "sfx_ump45_fire.wav"),
                    ("reloadClip", "sfx_ump45_reload.wav"),
                    ("reloadFinishedClip", "sfx_ump45_reload_finish.wav")
                }, new[]
                {
                    "sfx_ump45_fire_1.wav", "sfx_ump45_fire_2.wav", "sfx_ump45_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_RPG7, "rpg7_loaded_128x40.png", BuildWeaponRpg7Json, new[]
                {
                    ("fireClip", "sfx_rpg7_fire.wav"),
                    ("reloadClip", "sfx_rpg7_reload.wav"),
                    ("reloadFinishedClip", "sfx_rpg7_reload_finish.wav")
                }, new[]
                {
                    "sfx_rpg7_fire_1.wav", "sfx_rpg7_fire_2.wav", "sfx_rpg7_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_NTW20, "ntw20_112x32.png", BuildWeaponNtw20Json, new[]
                {
                    ("fireClip", "sfx_ntw20_fire.wav"),
                    ("reloadClip", "sfx_ntw20_reload.wav"),
                    ("reloadFinishedClip", "sfx_ntw20_reload_finish.wav"),
                    ("boltActionClip", "sfx_ntw20_bolt.wav")
                }, new[]
                {
                    "sfx_ntw20_fire_1.wav", "sfx_ntw20_fire_2.wav", "sfx_ntw20_fire_3.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_PLASMA_PLX9, "gun_ind_plasma_plx9.png", BuildWeaponIndPlasmaPlx9Json, new[]
                {
                    ("fireClip", "ind_plx9_fire_01.wav"),
                    ("reloadClip", "ind_plx9_reload.wav"),
                    ("reloadFinishedClip", "ind_plx9_reload_end.wav")
                }, new[]
                {
                    "ind_plx9_fire_01.wav", "ind_plx9_fire_02.wav", "ind_plx9_fire_03.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_ARC_CANNON, "gun_ind_arc_cannon.png", BuildWeaponIndArcCannonJson, new[]
                {
                    ("fireClip", "ind_arc7_fire_01.wav"),
                    ("reloadClip", "ind_arc7_reload.wav"),
                    ("reloadFinishedClip", "ind_arc7_reload_end.wav")
                }, new[]
                {
                    "ind_arc7_fire_01.wav", "ind_arc7_fire_02.wav", "ind_arc7_fire_03.wav"
                }),
                new ModItemPackage("RangedWeapon", GUID_GUN_IND_THERMITE_FLAMER, "gun_ind_thermite_flamer.png", BuildWeaponIndThermiteFlamerJson, new[]
                {
                    ("fireClip", "ind_flamer_fire_01.wav"),
                    ("reloadClip", "ind_flamer_reload.wav"),
                    ("reloadFinishedClip", "ind_flamer_reload_end.wav")
                }, new[]
                {
                    "ind_flamer_fire_01.wav", "ind_flamer_fire_02.wav", "ind_flamer_fire_03.wav"
                })
            };

            _packages[0].RuntimeId = IdAmmo762x51;
            _packages[1].RuntimeId = IdAmmo762x54r;
            _packages[2].RuntimeId = IdAmmo545x39;
            _packages[3].RuntimeId = IdAmmo57x28;
            _packages[4].RuntimeId = IdMagVector33;
            _packages[5].RuntimeId = IdMagScar20;
            _packages[6].RuntimeId = IdMagSvd10;
            _packages[7].RuntimeId = IdMagP90_50;
            _packages[8].RuntimeId = IdMagAa12_20;
            _packages[9].RuntimeId = IdMagAn94_30;
            _packages[10].RuntimeId = IdMagAwm_5;
            _packages[11].RuntimeId = IdMagPkm_100;
            _packages[12].RuntimeId = IdMagM240b_100;
            _packages[13].RuntimeId = IdMagM82_10;
            _packages[14].RuntimeId = IdMagHk416_30;
            _packages[15].RuntimeId = IdGunVector45;
            _packages[16].RuntimeId = IdGunBenelliM4;
            _packages[17].RuntimeId = IdGunScarH;
            _packages[18].RuntimeId = IdGunSvd;
            _packages[19].RuntimeId = IdGunP90;
            _packages[20].RuntimeId = IdGunAa12;
            _packages[21].RuntimeId = IdGunAn94;
            _packages[22].RuntimeId = IdGunAwm;
            _packages[23].RuntimeId = IdGunPkm;
            _packages[24].RuntimeId = IdGunM240b;
            _packages[25].RuntimeId = IdGunM82a1;
            _packages[26].RuntimeId = IdGunHk416;
            _packages[27].RuntimeId = IdGunMosin;
            _packages[28].RuntimeId = IdGunSks;
            _packages[29].RuntimeId = IdPartRmrMicro;
            _packages[30].RuntimeId = IdPartHoloG33;
            _packages[31].RuntimeId = IdPartLpvo1_6x;
            _packages[32].RuntimeId = IdPartSniper12x;
            _packages[33].RuntimeId = IdPartThermalNvg;
            _packages[34].RuntimeId = IdPartPeq15Laser;
            _packages[35].RuntimeId = IdPartBrake50Heavy;
            _packages[36].RuntimeId = IdPartSuppHeavyWrap;
            _packages[37].RuntimeId = IdPartSuppSocomRc2;
            _packages[38].RuntimeId = IdPartCompTactical;
            _packages[39].RuntimeId = IdPartSuppSalvo12;
            _packages[40].RuntimeId = IdPartGripVertical;
            _packages[41].RuntimeId = IdPartGripAngled;
            _packages[42].RuntimeId = IdPartLightX300Laser;
            _packages[43].RuntimeId = IdPartBipodHeavy;
            _packages[44].RuntimeId = IdPartStockPrs;
            _packages[45].RuntimeId = IdPartStockCtrFde;
            _packages[46].RuntimeId = IdPartStockUbrHeavy;
            _packages[47].RuntimeId = IdPartStockPt1Zenit;
            _packages[48].RuntimeId = IdPartStockSkeletonTi;
            _packages[49].RuntimeId = IdPartOpticAcog4x;
            _packages[50].RuntimeId = IdPartOpticPso1_4x;
            _packages[51].RuntimeId = IdPartOpticOkp7Reflex;
            _packages[52].RuntimeId = IdPartSuppOspreySmg;
            _packages[53].RuntimeId = IdPartSuppDtk4Zenit;
            _packages[54].RuntimeId = IdPartMuzzleNoveskeKx3;
            _packages[55].RuntimeId = IdPartGripRk1Zenit;
            _packages[56].RuntimeId = IdPartLightPerst4Green;
            _packages[57].RuntimeId = IdAmmoIndTungstenDart;
            _packages[58].RuntimeId = IdAmmoIndFusionCell;
            _packages[59].RuntimeId = IdAmmoIndBioAcidCan;
            _packages[60].RuntimeId = IdMagIndVulcan300;
            _packages[61].RuntimeId = IdGunIndGaussRail;
            _packages[62].RuntimeId = IdGunIndMinigunVulcan;
            _packages[63].RuntimeId = IdGunIndPulseLaser;
            _packages[64].RuntimeId = IdGunIndAcidThrower;
            _packages[65].RuntimeId = IdPartIndOpticSmartFc;
            _packages[66].RuntimeId = IdPartIndMuzzleMagCoil;
            _packages[67].RuntimeId = IdPartIndGripServoGyro;
            _packages[68].RuntimeId = IdPartIndStockHydraulic;
            _packages[69].RuntimeId = IdMagIndGauss8;
            _packages[70].RuntimeId = IdMagIndLaser40;
            _packages[71].RuntimeId = IdMagIndAcid25;
            _packages[72].RuntimeId = IdPartOpticVudu1_10x;
            _packages[73].RuntimeId = IdPartOpticRangefinderDot;
            _packages[74].RuntimeId = IdPartMuzzleFullChoke;
            _packages[75].RuntimeId = IdPartMuzzle3ProngFlash;
            _packages[76].RuntimeId = IdPartStockMcxFold;
            _packages[77].RuntimeId = IdPartUbM203Gl;
            _packages[78].RuntimeId = IdPartUbMasterkey;
            _packages[79].RuntimeId = IdPartUbM9Bayonet;
            _packages[80].RuntimeId = IdAmmo50Ae;
            _packages[81].RuntimeId = IdAmmo58x42;
            _packages[82].RuntimeId = IdAmmoPg7vRocket;
            _packages[83].RuntimeId = IdAmmo20x82mm;
            _packages[84].RuntimeId = IdAmmoIndPlasmaCore;
            _packages[85].RuntimeId = IdAmmoIndArcCap;
            _packages[86].RuntimeId = IdAmmoIndThermiteFuel;
            _packages[87].RuntimeId = IdMagDeagle_7;
            _packages[88].RuntimeId = IdMagFiveseven_20;
            _packages[89].RuntimeId = IdMagQbz191_30;
            _packages[90].RuntimeId = IdMagUmp45_25;
            _packages[91].RuntimeId = IdMagNtw20_3;
            _packages[92].RuntimeId = IdMagIndPlasma12;
            _packages[93].RuntimeId = IdMagIndArc24;
            _packages[94].RuntimeId = IdMagIndThermite40;
            _packages[95].RuntimeId = IdGunDeagle50;
            _packages[96].RuntimeId = IdGunFiveseven;
            _packages[97].RuntimeId = IdGunKar98k;
            _packages[98].RuntimeId = IdGunKsg12;
            _packages[99].RuntimeId = IdGunQbz191;
            _packages[100].RuntimeId = IdGunUmp45;
            _packages[101].RuntimeId = IdGunRpg7;
            _packages[102].RuntimeId = IdGunNtw20;
            _packages[103].RuntimeId = IdGunIndPlasmaPlx9;
            _packages[104].RuntimeId = IdGunIndArcCannon;
            _packages[105].RuntimeId = IdGunIndThermiteFlamer;
        }

        private static bool IsPackageEnabled(ModItemPackage pkg)
        {
            if (pkg == null) return false;
            if (pkg.IsCrossover)
            {
                return ZedArsenalPlugin.CfgEnableIndustryBridge == null || ZedArsenalPlugin.CfgEnableIndustryBridge.Value;
            }
            return pkg.ModType == "GunPart"
                ? ZedArsenalPlugin.CfgEnableTacticalAttachments.Value
                : ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value;
        }

        private static string GetSubFolderSafe(string modType)
        {
            try
            {
                if (modType == "Ammo") return new ModHandler_Ammo().SubFolder ?? "";
                if (modType == "Magazine") return new ModHandler_Magazine().SubFolder ?? "";
                if (modType == "RangedWeapon") return new ModHandler_RangedWeapon().SubFolder ?? "";
                if (modType == "GunPart") return new ModHandler_GunPart().SubFolder ?? "";
            }
            catch { }
            return modType ?? "";
        }

        private static string GetModsRootSafe()
        {
            try
            {
                string root = ModLoader.ModsRootPath;
                if (!string.IsNullOrEmpty(root)) return root;
            }
            catch { }
            return Path.Combine(Application.persistentDataPath, "Mods", "Workspace");
        }

        private static string GetInternalCrossoverCacheRoot()
        {
            return Path.Combine(Application.persistentDataPath, "ZedArsenalInternalCache");
        }

        internal static void CleanupLegacyDiskPackages()
        {
            int removedCount = 0;

            var candidateRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddRoot(string r)
            {
                if (!string.IsNullOrEmpty(r)) candidateRoots.Add(r);
            }

            AddRoot(GetModsRootSafe());
            try
            {
                if (!string.IsNullOrEmpty(Paths.GameRootPath))
                {
                    AddRoot(Path.Combine(Paths.GameRootPath, "Mods"));
                }
            }
            catch { }

            var subFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "",
                "Ammo",
                "GunPart",
                "Magazine",
                "RangedWeapons",
                GetSubFolderSafe("Ammo").Trim(),
                GetSubFolderSafe("GunPart").Trim(),
                GetSubFolderSafe("Magazine").Trim(),
                GetSubFolderSafe("RangedWeapon").Trim()
            };

            foreach (string root in candidateRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string sub in subFolders)
                {
                    string scanDir = string.IsNullOrEmpty(sub) ? root : Path.Combine(root, sub);
                    if (!Directory.Exists(scanDir)) continue;

                    string[] childDirs;
                    try
                    {
                        childDirs = Directory.GetDirectories(scanDir);
                    }
                    catch
                    {
                        continue;
                    }

                    for (int i = 0; i < childDirs.Length; i++)
                    {
                        string child = childDirs[i];
                        string folderName = Path.GetFileName(child);
                        if (!string.IsNullOrEmpty(folderName) &&
                            folderName.StartsWith("xiyue.arsenal.", StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                Directory.Delete(child, true);
                                removedCount++;
                            }
                            catch (Exception ex)
                            {
                                ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 清理历史残留目录失败 ({child}): {ex.Message}");
                            }
                        }
                    }
                }
            }

            try
            {
                string cacheRoot = GetInternalCrossoverCacheRoot();
                if (!string.IsNullOrEmpty(cacheRoot) && Directory.Exists(cacheRoot))
                {
                    Directory.Delete(cacheRoot, true);
                    removedCount++;
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 清理内部隐藏缓存目录失败: {ex.Message}");
            }

            if (removedCount > 0)
            {
                ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 已自动清理 {removedCount} 处历史落盘缓存目录（现已全面切换为纯内存加载，退订零残留）。");
            }
        }

        private static BaseModData CreateEmptyModDataByType(string modType)
        {
            if (modType == "Ammo") return new ModHandler_Ammo().CreateEmpty()?.TryCast<AmmoModData>() ?? new AmmoModData();
            if (modType == "Magazine") return new ModHandler_Magazine().CreateEmpty()?.TryCast<MagazineModData>() ?? new MagazineModData();
            if (modType == "GunPart") return new ModHandler_GunPart().CreateEmpty()?.TryCast<GunPartModData>() ?? new GunPartModData();
            if (modType == "RangedWeapon") return new ModHandler_RangedWeapon().CreateEmpty()?.TryCast<RangedWeaponModData>() ?? new RangedWeaponModData();
            return null;
        }

        private static BaseModData RestorePackageModDataFromJson(ModItemPackage pkg)
        {
            if (pkg == null) return null;
            if (pkg.CachedModData != null) return pkg.CachedModData;

            string json = pkg.CachedJson ?? (pkg.CachedJson = pkg.BuildJson());
            if (string.IsNullOrEmpty(json)) return null;

            BaseModData d = CreateEmptyModDataByType(pkg.ModType);
            if (d == null) return null;

            JsonUtility.FromJsonOverwrite(json, d);
            pkg.CachedModData = d;
            return d;
        }

        private static void CachePackageLocales(BaseModData d, string guid, int runtimeId)
        {
            if (d == null || string.IsNullOrEmpty(guid)) return;
            try
            {
                string cnCode = !string.IsNullOrEmpty(LanguageRegistry.CnCode) ? LanguageRegistry.CnCode : "zh-CN";
                string enCode = !string.IsNullOrEmpty(LanguageRegistry.EnCode) ? LanguageRegistry.EnCode : "en";

                if (!string.IsNullOrEmpty(d.itemName) || !string.IsNullOrEmpty(d.itemDescription))
                {
                    var cnLocale = new ModLocaleData();
                    cnLocale.langCode = cnCode;
                    cnLocale.modGuid = guid;
                    cnLocale.itemName = d.itemName ?? "";
                    cnLocale.itemDescription = d.itemDescription ?? "";
                    ModLocaleManager.UpdateCache(guid, cnLocale);
                }

                string enName = !string.IsNullOrEmpty(d.itemName_EN) ? d.itemName_EN : d.itemName;
                string enDesc = !string.IsNullOrEmpty(d.itemDescription_EN) ? d.itemDescription_EN : d.itemDescription;
                if (!string.IsNullOrEmpty(enName) || !string.IsNullOrEmpty(enDesc))
                {
                    var enLocale = new ModLocaleData();
                    enLocale.langCode = enCode;
                    enLocale.modGuid = guid;
                    enLocale.itemName = enName ?? "";
                    enLocale.itemDescription = enDesc ?? "";
                    ModLocaleManager.UpdateCache(guid, enLocale);
                }

                if (IsValidModRuntimeId(runtimeId))
                {
                    ModLocaleManager.ApplyLocaleToAttr(guid, runtimeId);
                    var attr = ArsenalOverhaulCore.TryGetAttr(ItemManager.instance, runtimeId);
                    if (attr != null) ArsenalOverhaulCore.InvalidateDescCache(attr);
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 缓存双语信息异常 ({guid}): {ex.Message}");
            }
        }

        internal static void EnsureRegisteredInItemManager(ItemManager im)
        {
            if (im == null || im.itemAttrDic == null) return;
            bool p2Enabled = ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value;
            bool tacEnabled = ZedArsenalPlugin.CfgEnableTacticalAttachments.Value;
            if (!p2Enabled && !tacEnabled)
            {
                IsRegistered = false;
                IsTacticalRegistered = false;
                return;
            }

            EnsurePackagesBuilt();
            if (p2Enabled)
            {
                EnsureShellCasingsRegistered(im);
            }

            string assetsDir = ResolveAssetsDir();
            bool assetsExist = !string.IsNullOrEmpty(assetsDir) && Directory.Exists(assetsDir);
            if (!assetsExist)
            {
                ZedArsenalPlugin.LogSource.LogWarning("[ZedArsenal] 扩展资源目录不存在: " + assetsDir);
            }

            string cnCode = !string.IsNullOrEmpty(LanguageRegistry.CnCode) ? LanguageRegistry.CnCode : "zh-CN";
            string enCode = !string.IsNullOrEmpty(LanguageRegistry.EnCode) ? LanguageRegistry.EnCode : "en";

            bool anyFallbackLoaded = false;
            int p2Total = 0, p2Present = 0;
            int tacTotal = 0, tacPresent = 0;

            for (int i = 0; i < _packages.Length; i++)
            {
                var pkg = _packages[i];
                if (!IsPackageEnabled(pkg)) continue;
                if (!pkg.IsCrossover)
                {
                    if (pkg.ModType == "GunPart") tacTotal++;
                    else p2Total++;
                }

                if (!IsValidModRuntimeId(pkg.RuntimeId))
                {
                    ZedArsenalPlugin.LogSource.LogError($"[ZedArsenal] 拒绝注册非法 runtimeId={pkg.RuntimeId} 的模块: {pkg.Guid}");
                    continue;
                }

                bool needLoad = !im.itemAttrDic.ContainsKey(pkg.RuntimeId) || !ModSpriteRegistry.IsModItem(pkg.RuntimeId);
                if (needLoad)
                {
                    if (assetsExist && LoadPackageInMemory(pkg, assetsDir))
                    {
                        anyFallbackLoaded = true;
                    }
                }
                else
                {
                    bool missingLocale = false;
                    try
                    {
                        missingLocale = ModLocaleManager.GetForLang(pkg.Guid, cnCode) == null
                                     || ModLocaleManager.GetForLang(pkg.Guid, enCode) == null;
                    }
                    catch { }

                    if (missingLocale)
                    {
                        BaseModData d = RestorePackageModDataFromJson(pkg);
                        if (d != null)
                        {
                            CachePackageLocales(d, pkg.Guid, pkg.RuntimeId);
                        }
                    }
                }

                if (im.itemAttrDic.ContainsKey(pkg.RuntimeId) && !pkg.IsCrossover)
                {
                    if (pkg.ModType == "GunPart") tacPresent++;
                    else p2Present++;
                }
            }

            IsRegistered = p2Enabled && p2Total > 0 && p2Present == p2Total;
            IsTacticalRegistered = tacEnabled && tacTotal > 0 && tacPresent == tacTotal;
            if ((p2Enabled && !IsRegistered) || (tacEnabled && !IsTacticalRegistered))
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 扩展包注册未完全就绪（武器包 {p2Present}/{p2Total}，战术配件 {tacPresent}/{tacTotal}）。");
            }

            if (IsRegistered)
            {
                RegisterPenetrationSpecs();
                PolishPhase2Items(im);
                EnsureCustomWeaponAudioRegistered(im, assetsDir);
                ApplyMagazineTopLipPivots(assetsDir);
                ApplyCustomWeaponStockSplits(assetsDir);
            }
            if (IsTacticalRegistered)
            {
                PolishTacticalAttachments(im);
            }
            bool crossoverUnlocked = ArsenalIndustryBridge.IsCrossoverUnlocked(im);
            int linkedParts = LinkVanillaGunParts(im, crossoverUnlocked);
            ArsenalIndustryBridge.SyncAll(im);

            if (anyFallbackLoaded)
            {
                try { im.InitializeLootTable(); } catch { }
            }
            try { ItemManager.ClearItemDataSpriteCache(); } catch { }

            try
            {
                var gc = GameController.instance;
                var cd = gc != null && gc.playerCharacter != null ? gc.playerCharacter.characterData : null;
                if (cd != null)
                {
                    ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(cd);
                }
            }
            catch { }

            ZedArsenalPlugin.LogSource.LogInfo($"[ZedArsenal] 纯内存军械与战术配件校验完成（定制枪械弹匣 {(IsRegistered ? p2Present + 4 : 0)}/{p2Total + 4}，定制战术配件 {tacPresent}/{tacTotal}，兼容 {linkedParts} 种原版配件，零磁盘残留）。");
        }

        private static bool LoadPackageInMemory(ModItemPackage pkg, string assetsDir)
        {
            if (pkg == null) return false;
            int expectedRuntimeId = pkg.RuntimeId;
            if (!IsValidModRuntimeId(expectedRuntimeId))
            {
                ZedArsenalPlugin.LogSource.LogError($"[ZedArsenal] 拒绝纯内存注册非法 runtimeId={expectedRuntimeId} ({pkg.Guid})");
                return false;
            }

            string json = pkg.CachedJson ?? (pkg.CachedJson = pkg.BuildJson());
            if (string.IsNullOrEmpty(json) || !json.Contains($"\"runtimeId\": {expectedRuntimeId}"))
            {
                ZedArsenalPlugin.LogSource.LogError($"[ZedArsenal] 模块 JSON 未包含预期 runtimeId={expectedRuntimeId}，已中止以免覆盖原版物品 ({pkg.Guid})");
                return false;
            }

            string srcPng = !string.IsNullOrEmpty(assetsDir) ? Path.Combine(assetsDir, pkg.AssetFile) : "";
            if (string.IsNullOrEmpty(srcPng) || !File.Exists(srcPng))
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 缺少扩展贴图资源，跳过加载 {pkg.Guid}: {srcPng}");
                return false;
            }

            try
            {
                if (pkg.ModType == "Ammo")
                {
                    var handler = new ModHandler_Ammo();
                    var d = handler.CreateEmpty()?.TryCast<AmmoModData>() ?? new AmmoModData();
                    JsonUtility.FromJsonOverwrite(json, d);
                    var attr = handler.BuildItemAttr(d);
                    if (attr == null) return false;
                    handler.RegisterToItemManager(attr, d, d.stackNumber <= 0);
                    handler.LoadAndRegisterSprites(d, srcPng);
                    pkg.CachedModData = d;
                    CachePackageLocales(d, pkg.Guid, expectedRuntimeId);
                    return true;
                }
                if (pkg.ModType == "Magazine")
                {
                    var handler = new ModHandler_Magazine();
                    var d = handler.CreateEmpty()?.TryCast<MagazineModData>() ?? new MagazineModData();
                    JsonUtility.FromJsonOverwrite(json, d);
                    var attr = handler.BuildItemAttr(d);
                    if (attr == null) return false;
                    handler.RegisterToItemManager(attr, d);
                    handler.LoadAndRegisterSprites(d, srcPng);
                    pkg.CachedModData = d;
                    CachePackageLocales(d, pkg.Guid, expectedRuntimeId);
                    return true;
                }
                if (pkg.ModType == "GunPart")
                {
                    var handler = new ModHandler_GunPart();
                    var d = handler.CreateEmpty()?.TryCast<GunPartModData>() ?? new GunPartModData();
                    JsonUtility.FromJsonOverwrite(json, d);
                    var attr = handler.BuildItemAttr(d);
                    if (attr == null) return false;
                    handler.RegisterToItemManager(attr, d, d.stackNumber <= 0);
                    handler.LoadAndRegisterSprites(d, srcPng);
                    pkg.CachedModData = d;
                    CachePackageLocales(d, pkg.Guid, expectedRuntimeId);
                    return true;
                }
                if (pkg.ModType == "RangedWeapon")
                {
                    var handler = new ModHandler_RangedWeapon();
                    var d = handler.CreateEmpty()?.TryCast<RangedWeaponModData>() ?? new RangedWeaponModData();
                    JsonUtility.FromJsonOverwrite(json, d);
                    var attr = handler.BuildItemAttr(d);
                    if (attr == null) return false;
                    handler.RegisterToItemManager(attr, d);
                    handler.LoadAndRegisterSprites(d, srcPng);
                    pkg.CachedModData = d;
                    CachePackageLocales(d, pkg.Guid, expectedRuntimeId);
                    return true;
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 纯内存直载 {pkg.ModType} 异常 ({pkg.Guid}): {ex.Message}");
            }
            return false;
        }

        private static void RegisterPenetrationSpecs()
        {
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunVector45, 0, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunBenelliM4, 0, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunScarH, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunSvd, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunP90, 2, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunAa12, 0, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunAn94, 2, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunAwm, 4, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunPkm, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunM240b, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunM82a1, 4, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunHk416, 2, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunMosin, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunSks, 2, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndGaussRail, 5, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndMinigunVulcan, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndPulseLaser, 3, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndAcidThrower, 2, 0);
            // Stage 2B 新枪穿透与跳弹等级（NTW-20/RPG-7/PLX-9 5级绝对穿甲）
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunDeagle50, 1, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunFiveseven, 2, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunKar98k, 3, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunKsg12, 0, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunQbz191, 2, 1);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunUmp45, 0, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunRpg7, 5, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunNtw20, 5, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndPlasmaPlx9, 5, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndArcCannon, 3, 0);
            ArsenalOverhaulCore.RegisterPenetrationSpec(IdGunIndThermiteFlamer, 3, 0);
        }

        private static void EnsureCustomWeaponAudioRegistered(ItemManager im, string assetsDir)
        {
            if (_packages == null) return;
            string sfxRoot = !string.IsNullOrEmpty(assetsDir) ? Path.Combine(assetsDir, "sfx") : "";
            int registeredSlots = 0;

            for (int i = 0; i < _packages.Length; i++)
            {
                var pkg = _packages[i];
                if (pkg?.AudioSlots == null || pkg.AudioSlots.Length == 0 || !IsValidModRuntimeId(pkg.RuntimeId))
                {
                    continue;
                }

                var rw = ArsenalOverhaulCore.TryGetAttr(im, pkg.RuntimeId)?.TryCast<ItemAttr_RangedWeapon>();
                for (int s = 0; s < pkg.AudioSlots.Length; s++)
                {
                    var (slot, sfxFile) = pkg.AudioSlots[s];
                    string relAudioRef = "audio/" + slot + ".wav";
                    if (rw != null)
                    {
                        if (slot == "fireClip") rw.fireClip = relAudioRef;
                        else if (slot == "fillingClip") rw.fillingClip = relAudioRef;
                        else if (slot == "reloadClip") rw.reloadClip = relAudioRef;
                        else if (slot == "reloadFinishedClip") rw.reloadFinishedClip = relAudioRef;
                        else if (slot == "boltActionClip") rw.boltActionClip = relAudioRef;
                    }

                    if (ModAudioRegistry.HasModClip(pkg.RuntimeId, slot))
                    {
                        registeredSlots++;
                        continue;
                    }

                    var cacheKey = (pkg.RuntimeId, slot);
                    if (_weaponSlotAudioCache.TryGetValue(cacheKey, out var cachedClip) && cachedClip != null)
                    {
                        ModAudioRegistry.Register(pkg.RuntimeId, slot, cachedClip);
                        registeredSlots++;
                        continue;
                    }

                    string wavPath = !string.IsNullOrEmpty(sfxRoot) ? Path.Combine(sfxRoot, sfxFile) : "";
                    if (string.IsNullOrEmpty(wavPath) || !File.Exists(wavPath))
                    {
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 找不到音频文件 ({pkg.Guid}.{slot}): {wavPath}");
                        continue;
                    }

                    try
                    {
                        string loadErr = "";
                        AudioClip clip = ModAudioRegistry.LoadClipFromFile(wavPath, 1.0f, 1.0f, true, out loadErr);
                        if (clip != null)
                        {
                            PinUnityObject(clip);
                            _weaponSlotAudioCache[cacheKey] = clip;
                            ModAudioRegistry.Register(pkg.RuntimeId, slot, clip);
                            registeredSlots++;
                        }
                        else
                        {
                            ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 加载枪械音效失败 ({pkg.Guid}.{slot}): {loadErr}");
                        }
                    }
                    catch (Exception ex)
                    {
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 注册枪械音效异常 ({pkg.Guid}.{slot}): {ex.Message}");
                    }
                }
            }

            if (registeredSlots > 0)
            {
                ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 已确保 {registeredSlots} 组定制枪械与换弹音效注册就绪");
            }

            int totalVariants = 0;
            for (int i = 0; i < _packages.Length; i++)
            {
                var pkg = _packages[i];
                if (pkg?.FireVariantFiles == null || pkg.FireVariantFiles.Length == 0 || !IsValidModRuntimeId(pkg.RuntimeId))
                {
                    continue;
                }
                if (_weaponFireVariantPools.TryGetValue(pkg.RuntimeId, out var existingPool) && existingPool != null && existingPool.Length > 0)
                {
                    totalVariants += existingPool.Length;
                    if (!ModAudioRegistry.HasModClip(pkg.RuntimeId, "fireClip"))
                    {
                        ModAudioRegistry.Register(pkg.RuntimeId, "fireClip", existingPool[0]);
                    }
                    continue;
                }
                if (string.IsNullOrEmpty(sfxRoot)) continue;

                var loadedPool = new List<AudioClip>(pkg.FireVariantFiles.Length);
                for (int v = 0; v < pkg.FireVariantFiles.Length; v++)
                {
                    string varPath = Path.Combine(sfxRoot, pkg.FireVariantFiles[v]);
                    if (!File.Exists(varPath))
                    {
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 找不到开火变体音效 ({pkg.Guid}): {varPath}");
                        continue;
                    }
                    try
                    {
                        string varErr = "";
                        AudioClip clip = ModAudioRegistry.LoadClipFromFile(varPath, 1.0f, 1.0f, true, out varErr);
                        if (clip != null)
                        {
                            PinUnityObject(clip);
                            loadedPool.Add(clip);
                        }
                        else
                        {
                            ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 加载开火变体失败 ({pkg.Guid}#{v + 1}): {varErr}");
                        }
                    }
                    catch (Exception ex)
                    {
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 加载开火变体异常 ({pkg.Guid}#{v + 1}): {ex.Message}");
                    }
                }

                if (loadedPool.Count > 0)
                {
                    _weaponFireVariantPools[pkg.RuntimeId] = loadedPool.ToArray();
                    totalVariants += loadedPool.Count;
                    if (!ModAudioRegistry.HasModClip(pkg.RuntimeId, "fireClip"))
                    {
                        ModAudioRegistry.Register(pkg.RuntimeId, "fireClip", loadedPool[0]);
                    }
                }
            }

            if (totalVariants > 0)
            {
                ZedArsenalPlugin.LogSource?.LogInfo($"[ZedArsenal] 已加载 {totalVariants} 组防重复随机开火音效变体（{_weaponFireVariantPools.Count}把枪独立轮替）。");
            }
        }

        internal static void RotateWeaponFireClip(BasicRangedWeapon weapon)
        {
            if (_weaponFireVariantPools.Count == 0 || weapon == null) return;
            var attr = weapon.weaponAttr;
            if (attr == null) return;
            if (!_weaponFireVariantPools.TryGetValue(attr.itemId, out AudioClip[] pool) || pool == null || pool.Length == 0)
            {
                return;
            }
            if (pool.Length == 1)
            {
                weapon.fireClip = pool[0];
                return;
            }

            int pick;
            if (_lastFireVariantIndex.TryGetValue(attr.itemId, out int lastIdx) && lastIdx >= 0 && lastIdx < pool.Length)
            {
                pick = _sfxRng.Next(pool.Length - 1);
                if (pick >= lastIdx) pick++;
            }
            else
            {
                pick = _sfxRng.Next(pool.Length);
            }
            _lastFireVariantIndex[attr.itemId] = pick;
            weapon.fireClip = pool[pick];
        }


        private readonly struct WeaponRigSpec
        {
            public readonly int Bx, By, Bw, Bh;
            public readonly float SpriteX, SpriteY;
            public readonly float GunPointX, GunPointY;
            public readonly float MagX, MagY;
            public readonly float BarrelX, BarrelY;
            public readonly float AimerX, AimerY;
            public readonly float StockX, StockY;
            public readonly float UnderbarrelX, UnderbarrelY;
            public readonly float MainGripBaselineY;
            public readonly float WeaponHandHeightOffset;
            public readonly float WeaponHandOffsetRange;
            public readonly float LeftHandOffsetRange;
            public readonly float LeftHandHeightOffset;

            public WeaponRigSpec(
                int bx, int by, int bw, int bh,
                float sx, float sy, float gx, float gy, float mx, float my,
                float barX, float barY, float aimX, float aimY, float stkX, float stkY,
                float ubX, float ubY,
                float mainGripBaselineY, float weaponHandHeightOffset, float weaponHandOffsetRange,
                float leftHandOffsetRange, float leftHandHeightOffset)
            {
                Bx = bx; By = by; Bw = bw; Bh = bh;
                SpriteX = sx; SpriteY = sy;
                GunPointX = gx; GunPointY = gy;
                MagX = mx; MagY = my;
                BarrelX = barX; BarrelY = barY;
                AimerX = aimX; AimerY = aimY;
                StockX = stkX; StockY = stkY;
                UnderbarrelX = ubX; UnderbarrelY = ubY;
                MainGripBaselineY = mainGripBaselineY;
                WeaponHandHeightOffset = weaponHandHeightOffset;
                WeaponHandOffsetRange = weaponHandOffsetRange;
                LeftHandOffsetRange = leftHandOffsetRange;
                LeftHandHeightOffset = leftHandHeightOffset;
            }
        }

        // 由 GunRigEditor v4 (gun_rig_calibrated.json) 导出的 29 把新枪精准挂点（已对齐原版枪口左端 0.3906 基准）
        private static readonly WeaponRigSpec RIG_VECTOR45 = new WeaponRigSpec(
            36, 10, 6, 3,
            0.125f, 0.1016f, 0.5156f, 0.1562f, 0.2344f, 0.0391f,
            0.4672f, 0.1309f, 0.2531f, 0.1938f, 0.1406f, 0.0781f,
            0.6406f, 0.0781f,
            0.0516f, -0.02f, 0.42f, 0.2344f, 0f);

        private static readonly WeaponRigSpec RIG_BENELLI_M4 = new WeaponRigSpec(
            45, 9, 6, 3,
            0.3047f, 0.125f, 0.9609f, 0.2266f, 0f, 0f,
            0.9604f, 0.16f, 0.3781f, 0.2094f, 0.1719f, 0.0781f,
            0.8125f, 0.0938f,
            0.085f, 0.03f, 0.39f, 0.3906f, 0f);

        private static readonly WeaponRigSpec RIG_SCAR_H = new WeaponRigSpec(
            42, 12, 6, 3,
            0.2734f, 0.1875f, 0.8359f, 0.2266f, 0.2266f, 0.1562f,
            0.8954f, 0.0997f, 0.3488f, 0.1581f, 0.1875f, 0.0625f,
            0.7812f, 0.0781f,
            0.1475f, 0.03f, 0.4f, 0.3828f, 0.0469f);

        private static readonly WeaponRigSpec RIG_SVD = new WeaponRigSpec(
            41, 10, 7, 3,
            0.3828f, 0.1562f, 1.1797f, 0.2188f, 0.2109f, 0.1406f,
            1.1610f, 0.1309f, 0.3956f, 0.1737f, 0.2031f, 0.0625f,
            0.8906f, 0.0938f,
            0.1162f, 0.03f, 0.45f, 0.3906f, 0.0312f);

        private static readonly WeaponRigSpec RIG_P90 = new WeaponRigSpec(
            38, 10, 5, 3,
            0.1484f, 0.1641f, 0.5312f, 0.2031f, 0.0703f, 0.2344f,
            0.4047f, 0.1075f, 0.3937f, 0.1938f, -0.16f, 0.08f,
            0.6406f, 0.0312f,
            0.1241f, 0.01f, 0.36f, 0.2656f, 0.0312f);

        private static readonly WeaponRigSpec RIG_AA12 = new WeaponRigSpec(
            45, 11, 7, 3,
            0.2266f, 0.1562f, 0.8516f, 0.2031f, 0.2891f, 0.1719f,
            0.9135f, 0.1053f, 0.4719f, 0.1625f, 0.25f, 0.0938f,
            0.9531f, 0.0781f,
            0.1162f, 0.03f, 0.39f, 0.4297f, 0.0625f);

        private static readonly WeaponRigSpec RIG_AN94 = new WeaponRigSpec(
            43, 10, 7, 3,
            0.2578f, 0.1562f, 0.8984f, 0.2188f, 0.2422f, 0.1875f,
            0.9579f, 0.1309f, 0.38f, 0.205f, 0.2344f, 0.0625f,
            0.8906f, 0.0938f,
            0.1162f, 0.03f, 0.4f, 0.4453f, 0.0625f);

        private static readonly WeaponRigSpec RIG_AWM = new WeaponRigSpec(
            43, 10, 7, 3,
            0.3828f, 0.1875f, 1.1328f, 0.2656f, 0.2891f, 0.1719f,
            1.1923f, 0.1309f, 0.4469f, 0.1794f, 0.1406f, 0.0469f,
            0.8906f, 0.0625f,
            0.1475f, 0.03f, 0.45f, 0.4531f, 0.0781f);

        private static readonly WeaponRigSpec RIG_PKM = new WeaponRigSpec(
            49, 12, 7, 3,
            0.3359f, 0.1875f, 1.1094f, 0.2344f, 0.3203f, 0.1641f,
            1.2235f, 0.1153f, 0.3781f, 0.1625f, 0.2812f, 0.0469f,
            1.1094f, 0.0156f,
            0.1475f, 0.03f, 0.39f, 0.6016f, 0.0156f);

        private static readonly WeaponRigSpec RIG_M240B = new WeaponRigSpec(
            47, 11, 7, 3,
            0.3281f, 0.2031f, 1.1172f, 0.2812f, 0.3125f, 0.1953f,
            1.2391f, 0.1466f, 0.4094f, 0.1781f, 0.2812f, 0.0625f,
            1.1094f, 0.0312f,
            0.1631f, 0.03f, 0.39f, 0.6016f, 0.0469f);

        private static readonly WeaponRigSpec RIG_M82A1 = new WeaponRigSpec(
            43, 11, 8, 3,
            0.375f, 0.1875f, 1.1797f, 0.25f, 0.25f, 0.2188f,
            1.2391f, 0.1309f, 0.4781f, 0.1794f, 0.2344f, 0.0781f,
            0.875f, 0.0781f,
            0.1475f, 0.03f, 0.5f, 0.5f, 0.0625f);

        private static readonly WeaponRigSpec RIG_HK416 = new WeaponRigSpec(
            42, 11, 6, 3,
            0.2344f, 0.2031f, 0.8516f, 0.2656f, 0.2109f, 0.2031f,
            0.9422f, 0.1309f, 0.4113f, 0.1737f, 0.2344f, 0.0781f,
            0.8438f, 0.0781f,
            0.1631f, 0.03f, 0.4f, 0.4297f, 0.1016f);

        private static readonly WeaponRigSpec RIG_MOSIN = new WeaponRigSpec(
            40, 12, 7, 3,
            0.4297f, 0.1641f, 1.2188f, 0.2266f, 0f, 0f,
            1.2548f, 0.1309f, 0.4313f, 0.1481f, 0.1719f, 0.0156f,
            0.875f, 0.0781f,
            0.1241f, 0f, 0.35f, 0.4609f, 0.0469f);

        private static readonly WeaponRigSpec RIG_SKS = new WeaponRigSpec(
            43, 11, 7, 3,
            0.3359f, 0.1328f, 1.0f, 0.2031f, 0f, 0f,
            0.9891f, 0.1075f, 0.3331f, 0.1581f, 0.1562f, 0.0312f,
            0.8125f, 0.0625f,
            0.0928f, 0f, 0.38f, 0.4453f, 0.0312f);

        private static readonly WeaponRigSpec RIG_IND_GAUSS_RAIL = new WeaponRigSpec(
            41, 8, 7, 3,
            0.3828f, 0.0781f, 1.2031f, 0.1719f, 0.2422f, 0.0547f,
            1.2657f, 0.1656f, 0.4563f, 0.2438f, 0.1512f, 0.1310f,
            0.8516f, 0.0781f,
            0.0547f, 0.03f, 0.45f, 0.4922f, 0.0703f);

        private static readonly WeaponRigSpec RIG_IND_MINIGUN_VULCAN = new WeaponRigSpec(
            54, 13, 6, 3,
            0.6484f, -0.0234f, 1.3594f, -0.0234f, 0.3594f, -0.1406f,
            0.0f, 0.0f, 0.0f, 0.0f, 0.1f, 0.04f,
            0.0f, 0.0f,
            -0.0469f, -0.02f, 0.45f, 0.4609f, -0.0703f);

        private static readonly WeaponRigSpec RIG_IND_PULSE_LASER = new WeaponRigSpec(
            40, 8, 6, 3,
            0.3047f, 0.0938f, 0.9922f, 0.1875f, 0.2734f, 0.0703f,
            0.0f, 0.0f, 0.3313f, 0.2438f, 0.1512f, 0.1622f,
            0.8516f, 0.0547f,
            0.0703f, 0.03f, 0.45f, 0.5547f, 0.0703f);

        private static readonly WeaponRigSpec RIG_IND_ACID_THROWER = new WeaponRigSpec(
            44, 8, 6, 3,
            0.2422f, 0.0938f, 0.9297f, 0.1953f, 0.4297f, 0.0547f,
            0.0f, 0.0f, 0.4406f, 0.2594f, 0.1981f, 0.1544f,
            0.0f, 0.0f,
            0.0703f, 0.03f, 0.45f, 0.2188f, 0.0469f);

        // Stage 2B：经过 1:1 合枪图板与 GunRigEditor v4 终极校准合流的 11 把新武器 RigSpec
        private static readonly WeaponRigSpec RIG_DEAGLE50 = new WeaponRigSpec(
            20, 6, 8, 3,
            0.1719f, 0.1719f, 0.4531f, 0.2625f, 0.0078f, 0.1172f,
            0.3125f, 0.1703f, 0.05f, 0.2437f, -0.2344f, 0.25f,
            0.4219f, 0.1094f,
            0.1319f, -0.02f, 0.30f, 0.0547f, 0.0781f);

        private static readonly WeaponRigSpec RIG_FIVESEVEN = new WeaponRigSpec(
            19, 6, 7, 3,
            0.1797f, 0.1719f, 0.4219f, 0.3047f, 0.0078f, 0.1328f,
            0.25f, 0.1937f, 0.0188f, 0.2204f, -0.2422f, 0.25f,
            0.4219f, 0.1250f,
            0.1319f, -0.02f, 0.30f, 0.0547f, 0.0938f);

        private static readonly WeaponRigSpec RIG_KAR98K = new WeaponRigSpec(
            41, 9, 7, 3,
            0.4062f, 0.1484f, 1.2188f, 0.2391f, 0.00f, 0.00f,
            1.2969f, 0.1469f, 0.4485f, 0.1812f, 0.0312f, 0.25f,
            0.7812f, 0.1094f,
            0.1084f, 0.00f, 0.36f, 0.4688f, 0.0625f);

        private static readonly WeaponRigSpec RIG_KSG12 = new WeaponRigSpec(
            31, 8, 6, 3,
            0.0469f, 0.1719f, 0.4844f, 0.2969f, 0.00f, 0.00f,
            0.5625f, 0.1781f, 0.2218f, 0.2203f, 0.0156f, 0.25f,
            0.6562f, 0.0938f,
            0.1319f, 0.02f, 0.38f, 0.2969f, 0.0781f);

        private static readonly WeaponRigSpec RIG_QBZ191 = new WeaponRigSpec(
            38, 8, 6, 3,
            0.3281f, 0.1328f, 1.00f, 0.2344f, 0.2812f, 0.1797f,
            0.9844f, 0.1578f, 0.3156f, 0.2047f, 0.0966f, 0.1466f,
            0.8281f, 0.1016f,
            0.0928f, 0.03f, 0.40f, 0.5312f, 0.0391f);

        private static readonly WeaponRigSpec RIG_UMP45 = new WeaponRigSpec(
            32, 9, 5, 3,
            0.0859f, 0.1719f, 0.5234f, 0.2266f, 0.1797f, 0.1406f,
            0.5468f, 0.1109f, 0.2219f, 0.2203f, 0.0810f, 0.1231f,
            0.6719f, 0.0781f,
            0.1319f, 0.02f, 0.36f, 0.3672f, 0.0781f);

        private static readonly WeaponRigSpec RIG_RPG7 = new WeaponRigSpec(
            68, 14, 7, 4,
            0.1016f, 0.1172f, 0.5156f, 0.1797f, 0.00f, 0.00f,
            1.2735f, 0.1031f, 0.5813f, 0.1266f, 0.3516f, 0.25f,
            0.8594f, 0.0781f,
            0.0772f, 0.04f, 0.36f, 0.2188f, -0.0234f);

        private static readonly WeaponRigSpec RIG_NTW20 = new WeaponRigSpec(
            37, 9, 11, 4,
            0.4688f, 0.1953f, 1.2812f, 0.2625f, 0.2656f, 0.2422f,
            1.2735f, 0.1312f, 0.3469f, 0.2594f, -0.0312f, 0.25f,
            0.7812f, 0.0781f,
            0.1553f, 0.03f, 0.44f, 0.50f, 0.1016f);

        private static readonly WeaponRigSpec RIG_IND_PLASMA_PLX9 = new WeaponRigSpec(
            45, 8, 8, 3,
            0.4375f, 0.2109f, 1.1094f, 0.3016f, 0.3672f, 0.0781f,
            1.1250f, 0.1547f, 0.4719f, 0.2828f, 0.0966f, 0.1747f,
            1.0391f, 0.1016f,
            0.1809f, 0.03f, 0.42f, 0.6250f, 0.0938f);

        private static readonly WeaponRigSpec RIG_IND_ARC_CANNON = new WeaponRigSpec(
            42, 6, 11, 5,
            0.3906f, 0.1484f, 1.0469f, 0.2453f, 0.4219f, 0.1172f,
            1.0313f, 0.1453f, 0.4406f, 0.2516f, 0.0341f, 0.1653f,
            0.9219f, 0.0859f,
            0.1184f, 0.03f, 0.40f, 0.6562f, 0.0625f);

        private static readonly WeaponRigSpec RIG_IND_THERMITE_FLAMER = new WeaponRigSpec(
            30, 7, 6, 3,
            0.4375f, 0.1172f, 1.1250f, 0.2344f, 0.3281f, 0.1562f,
            1.0626f, 0.1812f, 0.2219f, 0.2828f, 0.0341f, 0.1856f,
            0.7812f, 0.1250f,
            0.0872f, 0.02f, 0.38f, 0.5625f, 0.0703f);

        private static bool TryGetWeaponRigSpec(int weaponId, out WeaponRigSpec rig)
        {
            if (weaponId == IdGunVector45) { rig = RIG_VECTOR45; return true; }
            if (weaponId == IdGunBenelliM4) { rig = RIG_BENELLI_M4; return true; }
            if (weaponId == IdGunScarH) { rig = RIG_SCAR_H; return true; }
            if (weaponId == IdGunSvd) { rig = RIG_SVD; return true; }
            if (weaponId == IdGunP90) { rig = RIG_P90; return true; }
            if (weaponId == IdGunAa12) { rig = RIG_AA12; return true; }
            if (weaponId == IdGunAn94) { rig = RIG_AN94; return true; }
            if (weaponId == IdGunAwm) { rig = RIG_AWM; return true; }
            if (weaponId == IdGunPkm) { rig = RIG_PKM; return true; }
            if (weaponId == IdGunM240b) { rig = RIG_M240B; return true; }
            if (weaponId == IdGunM82a1) { rig = RIG_M82A1; return true; }
            if (weaponId == IdGunHk416) { rig = RIG_HK416; return true; }
            if (weaponId == IdGunMosin) { rig = RIG_MOSIN; return true; }
            if (weaponId == IdGunSks) { rig = RIG_SKS; return true; }
            if (weaponId == IdGunIndGaussRail) { rig = RIG_IND_GAUSS_RAIL; return true; }
            if (weaponId == IdGunIndMinigunVulcan) { rig = RIG_IND_MINIGUN_VULCAN; return true; }
            if (weaponId == IdGunIndPulseLaser) { rig = RIG_IND_PULSE_LASER; return true; }
            if (weaponId == IdGunIndAcidThrower) { rig = RIG_IND_ACID_THROWER; return true; }
            if (weaponId == IdGunDeagle50) { rig = RIG_DEAGLE50; return true; }
            if (weaponId == IdGunFiveseven) { rig = RIG_FIVESEVEN; return true; }
            if (weaponId == IdGunKar98k) { rig = RIG_KAR98K; return true; }
            if (weaponId == IdGunKsg12) { rig = RIG_KSG12; return true; }
            if (weaponId == IdGunQbz191) { rig = RIG_QBZ191; return true; }
            if (weaponId == IdGunUmp45) { rig = RIG_UMP45; return true; }
            if (weaponId == IdGunRpg7) { rig = RIG_RPG7; return true; }
            if (weaponId == IdGunNtw20) { rig = RIG_NTW20; return true; }
            if (weaponId == IdGunIndPlasmaPlx9) { rig = RIG_IND_PLASMA_PLX9; return true; }
            if (weaponId == IdGunIndArcCannon) { rig = RIG_IND_ARC_CANNON; return true; }
            if (weaponId == IdGunIndThermiteFlamer) { rig = RIG_IND_THERMITE_FLAMER; return true; }
            rig = default;
            return false;
        }

        private static void ApplyCalibratedOffsetsToAttr(int weaponId, ItemAttr_RangedWeapon rw)
        {
            if (rw == null || !TryGetWeaponRigSpec(weaponId, out var rig)) return;
            rw.spriteOffset = new Vector2(rig.SpriteX, rig.SpriteY);
            rw.gunPointOffset = new Vector2(rig.GunPointX, rig.GunPointY);
            rw.magazineOffset = new Vector2(rig.MagX, rig.MagY);
            rw.barrelOffset = new Vector2(rig.BarrelX, rig.BarrelY);
            rw.aimerOffset = new Vector2(rig.AimerX, rig.AimerY);
            rw.gunstockOffset = new Vector2(rig.StockX, rig.StockY);
            rw.hasMainGripBaseline = true;
            rw.mainGripBaselineY = rig.MainGripBaselineY;
            rw.handPoseVersion = 3;
            rw.weaponHandHeightOffset = rig.WeaponHandHeightOffset;
            rw.weaponHandOffsetRange = rig.WeaponHandOffsetRange;
            rw.leftHandOffsetRange = rig.LeftHandOffsetRange;
            rw.leftHandHeightOffset = rig.LeftHandHeightOffset;
        }

        internal static bool TryGetCustomWeaponUnderbarrelOffset(int weaponId, out Vector2 offset)
        {
            if (weaponId == IdGunP90 ||
                weaponId == IdGunAa12 ||
                weaponId == IdGunPkm ||
                weaponId == IdGunM240b ||
                weaponId == IdGunMosin ||
                weaponId == IdGunSks ||
                weaponId == IdGunIndMinigunVulcan ||
                weaponId == IdGunIndAcidThrower ||
                weaponId == IdGunKar98k ||
                weaponId == IdGunRpg7 ||
                weaponId == IdGunIndThermiteFlamer)
            {
                offset = Vector2.zero;
                return false;
            }
            if (TryGetWeaponRigSpec(weaponId, out var rig))
            {
                offset = new Vector2(rig.UnderbarrelX, rig.UnderbarrelY);
                return true;
            }
            offset = Vector2.zero;
            return false;
        }


        private static void ApplyCustomWeaponStockSplits(string assetsDir)
        {
            if (string.IsNullOrEmpty(assetsDir)) return;
            (int id, string file, int splitX)[] splits =
            {
                (IdGunVector45, "vector45_64x32.png", 22),
                (IdGunBenelliM4, "benelli_m4_96x32.png", 24),
                (IdGunScarH, "scar_h_96x32.png", 25),
                (IdGunAn94, "an94_96x32.png", 28),
                (IdGunHk416, "hk416_96x32.png", 28),
                (IdGunIndGaussRail, "gun_ind_gauss_rail.png", 25),
                (IdGunIndPulseLaser, "gun_ind_pulse_laser.png", 25),
                (IdGunIndAcidThrower, "gun_ind_acid_thrower.png", 28),
                (IdGunQbz191, "qbz191_96x32.png", 21),
                (IdGunUmp45, "ump45_64x32.png", 20),
                (IdGunIndPlasmaPlx9, "gun_ind_plasma_plx9.png", 20),
                (IdGunIndArcCannon, "gun_ind_arc_cannon.png", 18),
                (IdGunIndThermiteFlamer, "gun_ind_thermite_flamer.png", 16)
            };

            for (int i = 0; i < splits.Length; i++)
            {
                int id = splits[i].id;
                if (id < 0) continue;

                if (!_stockSplitSprites.TryGetValue(id, out var pair) || pair.body == null || pair.stock == null)
                {
                    string pngPath = Path.Combine(assetsDir, splits[i].file);
                    if (!File.Exists(pngPath)) continue;

                    Texture2D srcTex = null;
                    try
                    {
                        byte[] rawBytes = File.ReadAllBytes(pngPath);
                        var il2cppBytes = new Il2CppStructArray<byte>(rawBytes.Length);
                        for (int b = 0; b < rawBytes.Length; b++) il2cppBytes[b] = rawBytes[b];

                        srcTex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!ImageConversion.LoadImage(srcTex, il2cppBytes, false)) continue;

                        int w = srcTex.width;
                        int h = srcTex.height;
                        if (w < 4 || h < 4) continue;
                        int split = Mathf.Clamp(splits[i].splitX, 1, w - 1);

                        var srcPixels = srcTex.GetPixels(0, 0, w, h);
                        if (srcPixels == null || srcPixels.Length != w * h) continue;

                        var receiverPixels = new Il2CppStructArray<Color>(w * h);
                        var stockPixels = new Il2CppStructArray<Color>(split * h);
                        var clear = new Color(0f, 0f, 0f, 0f);
                        for (int y = 0; y < h; y++)
                        {
                            int rowOff = y * w;
                            int stRowOff = y * split;
                            for (int x = 0; x < w; x++)
                            {
                                Color c = srcPixels[rowOff + x];
                                receiverPixels[rowOff + x] = (x >= split) ? c : clear;
                                if (x < split) stockPixels[stRowOff + x] = c;
                            }
                        }

                        var receiverTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                        receiverTex.hideFlags = HideFlags.HideAndDontSave;
                        receiverTex.filterMode = FilterMode.Point;
                        receiverTex.wrapMode = TextureWrapMode.Clamp;
                        receiverTex.SetPixels(receiverPixels);
                        receiverTex.Apply(false, false);

                        var stockTex = new Texture2D(split, h, TextureFormat.RGBA32, false);
                        stockTex.hideFlags = HideFlags.HideAndDontSave;
                        stockTex.filterMode = FilterMode.Point;
                        stockTex.wrapMode = TextureWrapMode.Clamp;
                        stockTex.SetPixels(stockPixels);
                        stockTex.Apply(false, false);

                        var receiverSp = Sprite.Create(receiverTex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 64f);
                        receiverSp.hideFlags = HideFlags.HideAndDontSave;

                        var stockSp = Sprite.Create(stockTex, new Rect(0f, 0f, split, h), new Vector2(0.5f, 0.5f), 64f);
                        stockSp.hideFlags = HideFlags.HideAndDontSave;

                        PinUnityObject(receiverTex);
                        PinUnityObject(stockTex);
                        PinUnityObject(receiverSp);
                        PinUnityObject(stockSp);

                        pair = (receiverSp, stockSp);
                        _stockSplitSprites[id] = pair;
                    }
                    catch (Exception ex)
                    {
                        ZedArsenalPlugin.LogSource?.LogWarning($"[ZedArsenal] 枪托拆件切图失败 ({splits[i].file}): {ex.Message}");
                        continue;
                    }
                    finally
                    {
                        if (srcTex != null)
                        {
                            try { UnityEngine.Object.DestroyImmediate(srcTex); } catch { }
                        }
                    }
                }

                if (pair.body != null) ModSpriteRegistry.Register(id, "MainBody", pair.body);
                if (pair.stock != null) ModSpriteRegistry.Register(id, "Gunstock", pair.stock);
            }
        }

        internal static int LinkVanillaGunParts(ItemManager im)
        {
            return LinkVanillaGunParts(im, ArsenalIndustryBridge.IsCrossoverUnlocked(im));
        }

        internal static int LinkVanillaGunParts(ItemManager im, bool includeCrossover)
        {
            if (im == null || im.itemAttrDic == null) return 0;
            EnsureIdsComputed();

            int compatibleCount = 0;
            foreach (var entry in im.itemAttrDic)
            {
                var baseAttr = entry.Value;
                if (baseAttr == null) continue;
                var gp = baseAttr.TryCast<ItemAttr_GunPart>();
                if (gp == null || gp.itemId >= 10000 || gp.ammoIds == null || gp.ammoIds.Length == 0) continue;

                bool has101 = false;
                bool has102 = false;
                bool has104 = false;
                bool has105 = false;
                bool has106 = false;

                bool has51 = false;
                bool has54r = false;
                bool has545 = false;
                bool has57 = false;
                bool has50Ae = false;
                bool has58 = false;
                bool has20x82 = false;
                bool hasDart = false;
                bool hasFusion = false;
                bool hasAcid = false;
                bool hasPlasma = false;
                bool hasArc = false;
                bool hasThermite = false;

                var keptList = new List<int>(gp.ammoIds.Length + 10);
                for (int i = 0; i < gp.ammoIds.Length; i++)
                {
                    int aid = gp.ammoIds[i];
                    if (aid == 101) has101 = true;
                    if (aid == 102) has102 = true;
                    if (aid == 104) has104 = true;
                    if (aid == 105) has105 = true;
                    if (aid == 106) has106 = true;
                    if (aid == IdAmmo762x51) has51 = true;
                    if (aid == IdAmmo762x54r) has54r = true;
                    if (aid == IdAmmo545x39) has545 = true;
                    if (aid == IdAmmo57x28) has57 = true;
                    if (aid == IdAmmo50Ae) has50Ae = true;
                    if (aid == IdAmmo58x42) has58 = true;
                    if (aid == IdAmmo20x82mm) has20x82 = true;
                    if (aid == IdAmmoIndTungstenDart) { hasDart = true; if (!includeCrossover) continue; }
                    if (aid == IdAmmoIndFusionCell) { hasFusion = true; if (!includeCrossover) continue; }
                    if (aid == IdAmmoIndBioAcidCan) { hasAcid = true; if (!includeCrossover) continue; }
                    if (aid == IdAmmoIndPlasmaCore) { hasPlasma = true; if (!includeCrossover) continue; }
                    if (aid == IdAmmoIndArcCap) { hasArc = true; if (!includeCrossover) continue; }
                    if (aid == IdAmmoIndThermiteFuel) { hasThermite = true; if (!includeCrossover) continue; }
                    keptList.Add(aid);
                }

                bool need51 = (has104 || has105) && IsValidModRuntimeId(IdAmmo762x51) && !has51;
                bool need54r = (has104 || has105) && IsValidModRuntimeId(IdAmmo762x54r) && !has54r;
                bool need300For762 = (gp.itemId == 840 || gp.itemId == 841) && !has105;
                bool need545 = (has102 || gp.itemId == 840 || gp.itemId == 841) && IsValidModRuntimeId(IdAmmo545x39) && !has545;
                bool need57 = (has101 || has102) && gp.itemId != 808 && IsValidModRuntimeId(IdAmmo57x28) && !has57;
                bool need50Ae = (has101 || gp.gunPartType == GunPartType.Aimer) && gp.gunPartType != GunPartType.Gunstock && IsValidModRuntimeId(IdAmmo50Ae) && !has50Ae;
                bool need58 = (has102 || gp.itemId == 840 || gp.itemId == 841 || gp.gunPartType == GunPartType.Gunstock) && IsValidModRuntimeId(IdAmmo58x42) && !has58;

                bool isUniversalOptic = gp.gunPartType == GunPartType.Aimer;
                bool isUniversalStock = gp.gunPartType == GunPartType.Gunstock;
                bool isSniperScopeOnly = gp.itemId == 817 || gp.itemId == 818;
                bool isAcidCompatibleOptic = gp.itemId == 810 || gp.itemId == 811 || gp.itemId == 819 ||
                                             gp.itemId == 870 || gp.itemId == 871 || gp.itemId == 875 || gp.itemId == 880;
                bool need20x82 = isUniversalOptic && has106 && IsValidModRuntimeId(IdAmmo20x82mm) && !has20x82;

                bool wantDart = includeCrossover && (isUniversalOptic || isUniversalStock) && has106 && IsValidModRuntimeId(IdAmmoIndTungstenDart);
                bool wantFusion = includeCrossover && ((isUniversalOptic && !isSniperScopeOnly) || isUniversalStock) && has102 && IsValidModRuntimeId(IdAmmoIndFusionCell);
                bool wantAcid = includeCrossover && (isAcidCompatibleOptic || isUniversalStock) && has102 && IsValidModRuntimeId(IdAmmoIndBioAcidCan);
                bool wantPlasma = includeCrossover && (isUniversalOptic || isUniversalStock) && has106 && IsValidModRuntimeId(IdAmmoIndPlasmaCore);
                bool wantArc = includeCrossover && ((isUniversalOptic && !isSniperScopeOnly) || isUniversalStock) && has102 && IsValidModRuntimeId(IdAmmoIndArcCap);
                bool wantThermite = includeCrossover && (isAcidCompatibleOptic || isUniversalStock) && has102 && IsValidModRuntimeId(IdAmmoIndThermiteFuel);

                bool removedCrossover = !includeCrossover && (hasDart || hasFusion || hasAcid || hasPlasma || hasArc || hasThermite);
                bool needDart = wantDart && !hasDart;
                bool needFusion = wantFusion && !hasFusion;
                bool needAcid = wantAcid && !hasAcid;
                bool needPlasma = wantPlasma && !hasPlasma;
                bool needArc = wantArc && !hasArc;
                bool needThermite = wantThermite && !hasThermite;

                // 若当前在联动模式但已有不应包含的联动弹药（例如817瞄具误含核电池/强酸），也同步过滤重整
                if (includeCrossover)
                {
                    if (hasDart && !wantDart) { keptList.Remove(IdAmmoIndTungstenDart); removedCrossover = true; }
                    if (hasFusion && !wantFusion) { keptList.Remove(IdAmmoIndFusionCell); removedCrossover = true; }
                    if (hasAcid && !wantAcid) { keptList.Remove(IdAmmoIndBioAcidCan); removedCrossover = true; }
                    if (hasPlasma && !wantPlasma) { keptList.Remove(IdAmmoIndPlasmaCore); removedCrossover = true; }
                    if (hasArc && !wantArc) { keptList.Remove(IdAmmoIndArcCap); removedCrossover = true; }
                    if (hasThermite && !wantThermite) { keptList.Remove(IdAmmoIndThermiteFuel); removedCrossover = true; }
                }

                if (has51 || has54r || has545 || has57 || has50Ae || has58 || has20x82 || gp.itemId == 840 || gp.itemId == 841 ||
                    need51 || need54r || need300For762 || need545 || need57 || need50Ae || need58 || need20x82 ||
                    wantDart || wantFusion || wantAcid || wantPlasma || wantArc || wantThermite)
                {
                    compatibleCount++;
                }

                int extra = (need51 ? 1 : 0) + (need54r ? 1 : 0) + (need300For762 ? 1 : 0) + (need545 ? 1 : 0) + (need57 ? 1 : 0) +
                            (need50Ae ? 1 : 0) + (need58 ? 1 : 0) + (need20x82 ? 1 : 0) +
                            (needDart ? 1 : 0) + (needFusion ? 1 : 0) + (needAcid ? 1 : 0) +
                            (needPlasma ? 1 : 0) + (needArc ? 1 : 0) + (needThermite ? 1 : 0);
                if (extra == 0 && !removedCrossover) continue;

                if (need51) keptList.Add(IdAmmo762x51);
                if (need54r) keptList.Add(IdAmmo762x54r);
                if (need300For762) keptList.Add(105);
                if (need545) keptList.Add(IdAmmo545x39);
                if (need57) keptList.Add(IdAmmo57x28);
                if (need50Ae) keptList.Add(IdAmmo50Ae);
                if (need58) keptList.Add(IdAmmo58x42);
                if (need20x82) keptList.Add(IdAmmo20x82mm);
                if (needDart) keptList.Add(IdAmmoIndTungstenDart);
                if (needFusion) keptList.Add(IdAmmoIndFusionCell);
                if (needAcid) keptList.Add(IdAmmoIndBioAcidCan);
                if (needPlasma) keptList.Add(IdAmmoIndPlasmaCore);
                if (needArc) keptList.Add(IdAmmoIndArcCap);
                if (needThermite) keptList.Add(IdAmmoIndThermiteFuel);

                var newArr = new Il2CppStructArray<int>(keptList.Count);
                for (int i = 0; i < keptList.Count; i++) newArr[i] = keptList[i];
                gp.ammoIds = newArr;
                ArsenalOverhaulCore.InvalidateDescCache(gp);
            }
            return compatibleCount;
        }

        internal static void SpawnPilotTestKitByHotkey()
        {
            if (_isDelivering) return;
            if (!ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value &&
                !ZedArsenalPlugin.CfgEnableTacticalAttachments.Value &&
                !ArsenalArmorSystem.IsSystemEnabled) return;
            if (Time.unscaledTime - _lastHotkeyTime < 0.5f) return;

            var gc = GameController.instance;
            if (gc == null || !GameController.initFinishFlag) return;

            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;

            if ((ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value && !IsRegistered) ||
                (ZedArsenalPlugin.CfgEnableTacticalAttachments.Value && !IsTacticalRegistered))
            {
                EnsureRegisteredInItemManager(im);
                ArsenalOverhaulCore.TryApply(im);
            }
            ArsenalArmorSystem.EnsureRegistered(im);
            if (!IsRegistered && !IsTacticalRegistered && !ArsenalArmorSystem.IsRegistered) return;

            var player = gc.playerCharacter;
            var cd = player != null ? player.characterData : null;
            if (player == null || cd == null || cd.inventoryData == null) return;

            _lastHotkeyTime = Time.unscaledTime;
            _isDelivering = true;
            try
            {
                var manifest = BuildTestKitManifest(im, player);
                if (manifest.Count == 0) return;

                var eq = cd.characterEquipmentData;
                var wornBagInv = eq != null && eq.backpackItemData != null ? eq.backpackItemData.inventoryData : null;
                int directCount = 0;
                var overflow = new List<ItemData>();

                for (int i = 0; i < manifest.Count; i++)
                {
                    var item = manifest[i];
                    if (item == null) continue;

                    bool placed = false;
                    if (wornBagInv != null)
                    {
                        try { placed = wornBagInv.TryAddItem(item, true, true); } catch { placed = false; }
                    }
                    if (!placed)
                    {
                        try { placed = cd.inventoryData.TryAddItem(item, true, true); } catch { placed = false; }
                    }
                    if (!placed)
                    {
                        try { placed = player.AddItemToCharacter(item, true); } catch { placed = false; }
                    }

                    if (placed)
                    {
                        directCount++;
                    }
                    else
                    {
                        overflow.Add(item);
                    }
                }

                int bagPackedCount = 0;
                string overflowPlacement = "无需备用包";
                if (overflow.Count > 0)
                {
                    overflowPlacement = DeliverOverflowInExpeditionBags(gc, im, player, cd, overflow, out bagPackedCount);
                }

                ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(cd);
                try { gc.RefreshInventoryPanels(); } catch { }

                ZedArsenalPlugin.LogSource.LogInfo(
                    $"[ZedArsenal] 已发放 Phase2 满配测试包：直入背包 {directCount} 件，装入远征补给包 {bagPackedCount} 件（{overflowPlacement}）。");

                try
                {
                    string toast = overflow.Count > 0
                        ? "【废土军械 v2.0】14把定制枪、28款战术配件与全套2.0战术护具/插板/内衬及弹药已放入你的背包（溢出物资已打包进远征测试包）！"
                        : "【废土军械 v2.0】14把定制枪、28款战术配件与全套2.0战术护具/插板/内衬及弹药已全部放入你的背包！";
                    SystemNotificationPanel.ShowNotificationSafe(toast, true);
                }
                catch { }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogError("[ZedArsenal] 发放 Phase2 测试包异常: " + ex);
            }
            finally
            {
                _isDelivering = false;
            }
        }

        internal static void SpawnArmorOnlyTestKitByHotkey(bool onlyVestsAndMods = false)
        {
            if (_isDelivering) return;
            if (!ArsenalArmorSystem.IsSystemEnabled) return;
            var gc = GameController.instance;
            var im = ItemManager.instance;
            if (gc == null || !GameController.initFinishFlag || im == null) return;

            ArsenalArmorSystem.EnsureRegistered(im);
            if (!ArsenalArmorSystem.IsRegistered) return;

            var player = gc.playerCharacter;
            var cd = player != null ? player.characterData : null;
            if (player == null || cd == null || cd.inventoryData == null) return;

            _isDelivering = true;
            try
            {
                var ids = new List<int>(20)
                {
                    ArsenalArmorSystem.IdVestJpcTorso,
                    ArsenalArmorSystem.IdVest6b43Torso,
                    ArsenalArmorSystem.IdVestAvsTorso,
                    ArsenalArmorSystem.IdPlateAramidIi,
                    ArsenalArmorSystem.IdPlateCeramicIii,
                    ArsenalArmorSystem.IdPlateTitaniumIv,
                    ArsenalArmorSystem.IdPlateLeadRad,
                    ArsenalArmorSystem.IdLinerTraumaPad,
                    ArsenalArmorSystem.IdLinerMagPouch,
                    ArsenalArmorSystem.IdLinerClimateMesh,
                    ArsenalArmorSystem.IdLinerStealthWeave,
                };
                if (!onlyVestsAndMods)
                {
                    ids.Add(ArsenalArmorSystem.IdHelmetPasgt);
                    ids.Add(ArsenalArmorSystem.IdHelmetFast);
                    ids.Add(ArsenalArmorSystem.IdHelmetGpnvg18);
                    ids.Add(ArsenalArmorSystem.IdHelmetAltyn);
                    ids.Add(ArsenalArmorSystem.IdMaskGp7);
                    ids.Add(ArsenalArmorSystem.IdMaskM50);
                    ids.Add(ArsenalArmorSystem.IdMaskMandible);
                    ids.Add(ArsenalArmorSystem.IdCloakGhillie);
                    ids.Add(ArsenalArmorSystem.IdCloakKevlar);
                }

                var eq = cd.characterEquipmentData;
                var wornBagInv = eq != null && eq.backpackItemData != null ? eq.backpackItemData.inventoryData : null;
                sbyte zl = cd.zLevel;
                Vector2 dropPos = (Vector2)player.transform.position;
                int bagCount = 0;
                int dropCount = 0;

                for (int i = 0; i < ids.Count; i++)
                {
                    var item = ArsenalArmorSystem.CreateArmorSupplyItem(im, ids[i]);
                    if (item == null) continue;
                    bool placed = (wornBagInv != null && wornBagInv.TryAddItem(item, true, true))
                               || cd.inventoryData.TryAddItem(item, true, true)
                               || player.AddItemToCharacter(item, true);
                    if (placed) bagCount++;
                    else
                    {
                        try { gc.DropItemByPlayer(item, dropPos, 0f, 0f, 0, zl); dropCount++; } catch { }
                    }
                }

                ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(cd);
                try { gc.RefreshInventoryPanels(); } catch { }
                bool zh = LanguageRegistry.IsCurrentChinese();
                SystemNotificationPanel.ShowNotificationSafe(
                    zh ? (onlyVestsAndMods
                            ? $"已发放 3 件洁净模块化背心与全套插板/内衬（入包 {bagCount} 件{(dropCount > 0 ? $"，脚边掉落 {dropCount} 件" : "")}）！"
                            : $"已发放 2.0 全套基础战术护具（入包 {bagCount} 件{(dropCount > 0 ? $"，脚边掉落 {dropCount} 件" : "")}）！")
                       : $"Granted 2.0 tactical armor kit ({bagCount} in bag, {dropCount} dropped).",
                    true);
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 护具快捷测试包发放异常: " + ex.Message);
            }
            finally
            {
                _isDelivering = false;
            }
        }

        internal static void CollectArsenalCatalogEntries(
            ItemManager im,
            Action<int, string, string, string, Sprite, bool, bool> addEntry)
        {
            if (im == null || addEntry == null) return;
            EnsureIdsComputed();
            bool crossover = ArsenalIndustryBridge.IsCrossoverUnlocked(im);

            void AddById(int id, string category, string suffixDesc = null)
            {
                if (id < 0) return;
                var attr = ArsenalOverhaulCore.TryGetAttr(im, id);
                if (attr == null || attr.hiddenItem || attr.isMissingMod) return;
                string name = !string.IsNullOrEmpty(attr.itemName) ? attr.itemName : attr.modLocaleName;
                string rawDesc = !string.IsNullOrEmpty(attr.itemDescription) ? attr.itemDescription : attr.modLocaleDescription;
                string cleanDesc = StripRichTags(rawDesc);
                if (!string.IsNullOrEmpty(suffixDesc))
                    cleanDesc = string.IsNullOrEmpty(cleanDesc) ? suffixDesc : (suffixDesc + " | " + cleanDesc);
                if (cleanDesc.Length > 72) cleanDesc = cleanDesc.Substring(0, 69) + "...";
                Sprite sp = ResolveCatalogIcon(im, id);
                addEntry(id, category, name, cleanDesc, sp, false, attr.stackNumber > 1);
            }

            // 22 把基础定制枪 + 7 把重工联动重武
            int[] baseGuns =
            {
                IdGunPkm, IdGunM240b, IdGunM82a1, IdGunHk416, IdGunMosin, IdGunSks,
                IdGunP90, IdGunAa12, IdGunAn94, IdGunAwm, IdGunVector45, IdGunBenelliM4, IdGunScarH, IdGunSvd,
                IdGunDeagle50, IdGunFiveseven, IdGunKar98k, IdGunKsg12,
                IdGunQbz191, IdGunUmp45, IdGunRpg7, IdGunNtw20
            };
            for (int i = 0; i < baseGuns.Length; i++) AddById(baseGuns[i], "guns");
            if (crossover)
            {
                int[] indGuns = { IdGunIndGaussRail, IdGunIndMinigunVulcan, IdGunIndPulseLaser, IdGunIndAcidThrower, IdGunIndPlasmaPlx9, IdGunIndArcCannon, IdGunIndThermiteFlamer };
                for (int i = 0; i < indGuns.Length; i++) AddById(indGuns[i], "guns");
            }

            // 36 款基础配件（含 8 款 v2.0 Stage 1C 全新功能配件）+ 4 款重工联动配件
            int[] baseParts =
            {
                IdPartUbM203Gl, IdPartUbMasterkey, IdPartUbM9Bayonet,
                IdPartOpticVudu1_10x, IdPartOpticRangefinderDot,
                IdPartMuzzleFullChoke, IdPartMuzzle3ProngFlash, IdPartStockMcxFold,
                IdPartRmrMicro, IdPartHoloG33, IdPartLpvo1_6x, IdPartSniper12x, IdPartThermalNvg, IdPartPeq15Laser,
                IdPartBrake50Heavy, IdPartSuppHeavyWrap, IdPartSuppSocomRc2, IdPartCompTactical, IdPartSuppSalvo12,
                IdPartGripVertical, IdPartGripAngled, IdPartLightX300Laser, IdPartBipodHeavy,
                IdPartStockPrs, IdPartStockCtrFde, IdPartStockUbrHeavy, IdPartStockPt1Zenit, IdPartStockSkeletonTi,
                IdPartOpticAcog4x, IdPartOpticPso1_4x, IdPartOpticOkp7Reflex,
                IdPartSuppOspreySmg, IdPartSuppDtk4Zenit, IdPartMuzzleNoveskeKx3, IdPartGripRk1Zenit, IdPartLightPerst4Green
            };
            for (int i = 0; i < baseParts.Length; i++) AddById(baseParts[i], "parts");
            if (crossover)
            {
                int[] indParts = { IdPartIndOpticSmartFc, IdPartIndMuzzleMagCoil, IdPartIndGripServoGyro, IdPartIndStockHydraulic };
                for (int i = 0; i < indParts.Length; i++) AddById(indParts[i], "parts");
            }

            // 8 种定制常规弹药 + 16 种定制常规弹匣 (+ 原版常用配套口径、40mm榴弹与弹壳收集器)
            int[] ammoAndMags =
            {
                IdAmmo762x51, IdAmmo762x54r, IdAmmo545x39, IdAmmo57x28,
                IdAmmo50Ae, IdAmmo58x42, IdAmmoPg7vRocket, IdAmmo20x82mm,
                IdMagPkm_100, IdMagM240b_100, IdMagM82_10, IdMagHk416_30, IdMagP90_50, IdMagAa12_20,
                IdMagAn94_30, IdMagAwm_5, IdMagVector33, IdMagScar20, IdMagSvd10,
                IdMagDeagle_7, IdMagFiveseven_20, IdMagQbz191_30, IdMagUmp45_25, IdMagNtw20_3
            };
            for (int i = 0; i < ammoAndMags.Length; i++) AddById(ammoAndMags[i], "ammo");
            if (crossover)
            {
                int[] indAmmo =
                {
                    IdAmmoIndTungstenDart, IdAmmoIndFusionCell, IdAmmoIndBioAcidCan,
                    IdAmmoIndPlasmaCore, IdAmmoIndArcCap, IdAmmoIndThermiteFuel,
                    IdMagIndVulcan300, IdMagIndGauss8, IdMagIndLaser40, IdMagIndAcid25,
                    IdMagIndPlasma12, IdMagIndArc24, IdMagIndThermite40
                };
                for (int i = 0; i < indAmmo.Length; i++) AddById(indAmmo[i], "ammo");
            }
            int[] vanillaRefIds = { 106, 102, 104, 105, 107, 100, 120, 520 };
            for (int i = 0; i < vanillaRefIds.Length; i++)
            {
                AddById(vanillaRefIds[i], vanillaRefIds[i] == 520 ? "parts" : "ammo", "[原版配套]");
            }
        }

        internal static int GiveSingleArsenalItemToPlayer(ItemManager im, int itemId, int count, bool isVest)
        {
            if (im == null || itemId < 0 || count < 1) return 0;
            var gc = GameController.instance;
            var player = gc != null ? gc.playerCharacter : null;
            var cd = player != null ? player.characterData : null;
            if (player == null || cd == null || cd.inventoryData == null) return 0;

            var attr = ArsenalOverhaulCore.TryGetAttr(im, itemId);
            if (attr == null) return 0;

            var eq = cd.characterEquipmentData;
            var wornBagInv = eq != null && eq.backpackItemData != null ? eq.backpackItemData.inventoryData : null;
            sbyte zl = cd.zLevel;
            Vector2 dropPos = (Vector2)player.transform.position;

            int given = 0;
            if (isVest || ArsenalArmorSystem.IsArmorSystemItem(itemId))
            {
                for (int i = 0; i < count; i++)
                {
                    var item = ArsenalArmorSystem.CreateArmorSupplyItem(im, itemId);
                    if (item == null) continue;
                    bool placed = (wornBagInv != null && wornBagInv.TryAddItem(item, true, true))
                               || cd.inventoryData.TryAddItem(item, true, true)
                               || player.AddItemToCharacter(item, true);
                    if (!placed)
                    {
                        try { gc.DropItemByPlayer(item, dropPos, 0f, 0f, 0, zl); } catch { }
                    }
                    given++;
                }
            }
            else if (attr.stackNumber > 1)
            {
                int remain = count;
                int maxStack = Math.Max(1, attr.stackNumber);
                while (remain > 0)
                {
                    int chunk = Math.Min(remain, maxStack);
                    var item = CreateMintItem(im, itemId, chunk);
                    if (item == null) break;
                    bool placed = (wornBagInv != null && wornBagInv.TryAddItem(item, true, true))
                               || cd.inventoryData.TryAddItem(item, true, true)
                               || player.AddItemToCharacter(item, true);
                    if (!placed)
                    {
                        try { gc.DropItemByPlayer(item, dropPos, 0f, 0f, 0, zl); } catch { }
                    }
                    remain -= chunk;
                    given += chunk;
                }
            }
            else
            {
                var rwSupply = attr.TryCast<ItemAttr_RangedWeapon>();
                for (int i = 0; i < count; i++)
                {
                    var item = CreateMintItem(im, itemId, 1f);
                    if (item == null) continue;
                    if (rwSupply != null)
                    {
                        try
                        {
                            if (rwSupply.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine && rwSupply.defaultMagazineId > 0)
                            {
                                LoadWeaponWithFullMag(im, player, item, rwSupply.defaultMagazineId, rwSupply.ammoId);
                            }
                            else if (rwSupply.feedingType == ItemAttr_RangedWeapon.FeedingType.BuiltIn && rwSupply.ammoId > 0 && rwSupply.magazineSize > 0)
                            {
                                LoadWeaponWithLooseAmmoSafe(item, rwSupply.ammoId, rwSupply.magazineSize);
                            }
                        }
                        catch { }
                    }
                    bool placed = (wornBagInv != null && wornBagInv.TryAddItem(item, true, true))
                               || cd.inventoryData.TryAddItem(item, true, true)
                               || player.AddItemToCharacter(item, true);
                    if (!placed)
                    {
                        try { gc.DropItemByPlayer(item, dropPos, 0f, 0f, 0, zl); } catch { }
                    }
                    given++;
                }
            }

            try { ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(cd); } catch { }
            try { gc.RefreshInventoryPanels(); } catch { }
            return given;
        }

        private static Sprite ResolveCatalogIcon(ItemManager im, int id)
        {
            if (im == null || id < 0) return null;
            try
            {
                var sp = ModSpriteRegistry.GetMain(id);
                if (sp != null) return sp;
                sp = ModSpriteRegistry.TryGet(id, "MainBody");
                if (sp != null) return sp;
                return im.GetItemSprite(id);
            }
            catch
            {
                return null;
            }
        }

        private static string StripRichTags(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new StringBuilder(raw.Length);
            bool inTag = false;
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '<') { inTag = true; continue; }
                if (ch == '>') { inTag = false; continue; }
                if (inTag) continue;
                sb.Append(ch == '\n' || ch == '\r' ? ' ' : ch);
            }
            return sb.ToString().Trim();
        }

        private static List<ItemData> BuildTestKitManifest(ItemManager im, HumanCharacterController player)
        {
            var list = new List<ItemData>(108);

            if (IsRegistered)
            {
                // 1. 最优先发放收官第三/四批全部 6 把满耐久实弹新枪（优先直入随身背包！）
                var gunPkm = CreateMintItem(im, IdGunPkm, 1f);
                if (gunPkm != null)
                {
                    LoadWeaponWithFullMag(im, player, gunPkm, IdMagPkm_100, IdAmmo762x54r);
                    list.Add(gunPkm);
                }

                var gunM240b = CreateMintItem(im, IdGunM240b, 1f);
                if (gunM240b != null)
                {
                    LoadWeaponWithFullMag(im, player, gunM240b, IdMagM240b_100, IdAmmo762x51);
                    list.Add(gunM240b);
                }

                var gunM82a1 = CreateMintItem(im, IdGunM82a1, 1f);
                if (gunM82a1 != null)
                {
                    LoadWeaponWithFullMag(im, player, gunM82a1, IdMagM82_10, 106);
                    list.Add(gunM82a1);
                }

                var gunHk416 = CreateMintItem(im, IdGunHk416, 1f);
                if (gunHk416 != null)
                {
                    LoadWeaponWithFullMag(im, player, gunHk416, IdMagHk416_30, 102);
                    BurstFireController.SetWeaponItemFireMode(gunHk416, 3); // 3连发
                    list.Add(gunHk416);
                }

                var gunMosin = CreateMintItem(im, IdGunMosin, 1f);
                if (gunMosin != null)
                {
                    LoadShotgunTube(im, gunMosin, IdAmmo762x54r, 5f);
                    list.Add(gunMosin);
                }

                var gunSks = CreateMintItem(im, IdGunSks, 1f);
                if (gunSks != null)
                {
                    LoadShotgunTube(im, gunSks, 104, 10f);
                    list.Add(gunSks);
                }
            }

            // 2. 全套 36 款自制通用战术配件（含 v2.0 Stage 1C 8 款全新功能配件）+ 真原版弹壳收集器 (ID=520)
            if (IsTacticalRegistered)
            {
                int[] customTacParts =
                {
                    IdPartUbM203Gl, IdPartUbMasterkey, IdPartUbM9Bayonet,
                    IdPartOpticVudu1_10x, IdPartOpticRangefinderDot,
                    IdPartMuzzleFullChoke, IdPartMuzzle3ProngFlash, IdPartStockMcxFold,
                    IdPartStockPt1Zenit, IdPartStockCtrFde, IdPartStockUbrHeavy, IdPartStockSkeletonTi, IdPartStockPrs,
                    IdPartLightPerst4Green, IdPartGripRk1Zenit, IdPartLightX300Laser, IdPartOpticPso1_4x, IdPartOpticAcog4x,
                    IdPartOpticOkp7Reflex, IdPartSuppDtk4Zenit, IdPartSuppOspreySmg, IdPartMuzzleNoveskeKx3,
                    IdPartGripVertical, IdPartGripAngled, IdPartBipodHeavy,
                    IdPartRmrMicro, IdPartHoloG33, IdPartLpvo1_6x, IdPartSniper12x, IdPartThermalNvg, IdPartPeq15Laser,
                    IdPartBrake50Heavy, IdPartSuppHeavyWrap, IdPartSuppSocomRc2, IdPartCompTactical, IdPartSuppSalvo12
                };
                for (int i = 0; i < customTacParts.Length; i++)
                {
                    if (IsValidModRuntimeId(customTacParts[i]))
                    {
                        var partItem = CreateMintItem(im, customTacParts[i], 1f);
                        if (partItem != null) list.Add(partItem);
                    }
                }
            }
            var shellCollector = CreateMintItem(im, 520, 1f);
            if (shellCollector != null) list.Add(shellCollector);

            if (IsRegistered)
            {
                // 3. 第二批 4 把满配定制新枪（默认预设好招牌快慢机模式）
                var gunP90 = CreateMintItem(im, IdGunP90, 1f);
                if (gunP90 != null)
                {
                    LoadWeaponWithFullMag(im, player, gunP90, IdMagP90_50, IdAmmo57x28);
                    BurstFireController.SetWeaponItemFireMode(gunP90, 3); // 3连发
                    list.Add(gunP90);
                }

                var gunAa12 = CreateMintItem(im, IdGunAa12, 1f);
                if (gunAa12 != null)
                {
                    LoadWeaponWithFullMag(im, player, gunAa12, IdMagAa12_20, 100);
                    list.Add(gunAa12);
                }

                var gunAn94 = CreateMintItem(im, IdGunAn94, 1f);
                if (gunAn94 != null)
                {
                    LoadWeaponWithFullMag(im, player, gunAn94, IdMagAn94_30, IdAmmo545x39);
                    BurstFireController.SetWeaponItemFireMode(gunAn94, 2); // 1800发/分 2连发
                    list.Add(gunAn94);
                }

                var gunAwm = CreateMintItem(im, IdGunAwm, 1f);
                if (gunAwm != null)
                {
                    LoadWeaponWithFullMag(im, player, gunAwm, IdMagAwm_5, 105);
                    list.Add(gunAwm);
                }

                // 4. 第一批 4 把满配定制新枪
                var gunVec = CreateMintItem(im, IdGunVector45, 1f);
                if (gunVec != null)
                {
                    LoadWeaponWithFullMag(im, player, gunVec, IdMagVector33, 107);
                    list.Add(gunVec);
                }

                var gunM4 = CreateMintItem(im, IdGunBenelliM4, 1f);
                if (gunM4 != null)
                {
                    LoadShotgunTube(im, gunM4, 100, 10f);
                    list.Add(gunM4);
                }

                var gunScar = CreateMintItem(im, IdGunScarH, 1f);
                if (gunScar != null)
                {
                    LoadWeaponWithFullMag(im, player, gunScar, IdMagScar20, IdAmmo762x51);
                    list.Add(gunScar);
                }

                var gunSvd = CreateMintItem(im, IdGunSvd, 1f);
                if (gunSvd != null)
                {
                    LoadWeaponWithFullMag(im, player, gunSvd, IdMagSvd10, IdAmmo762x54r);
                    list.Add(gunSvd);
                }

                // 4b. Stage 2B 新增 8 把常规武器（全数满弹实装入包）
                var gunDeagle = CreateMintItem(im, IdGunDeagle50, 1f);
                if (gunDeagle != null) { LoadWeaponWithFullMag(im, player, gunDeagle, IdMagDeagle_7, IdAmmo50Ae); list.Add(gunDeagle); }

                var gunFive7 = CreateMintItem(im, IdGunFiveseven, 1f);
                if (gunFive7 != null) { LoadWeaponWithFullMag(im, player, gunFive7, IdMagFiveseven_20, IdAmmo57x28); list.Add(gunFive7); }

                var gunKar98k = CreateMintItem(im, IdGunKar98k, 1f);
                if (gunKar98k != null) { LoadShotgunTube(im, gunKar98k, IdAmmo762x51, 5f); list.Add(gunKar98k); }

                var gunKsg12 = CreateMintItem(im, IdGunKsg12, 1f);
                if (gunKsg12 != null) { LoadShotgunTube(im, gunKsg12, 100, 14f); list.Add(gunKsg12); }

                var gunQbz = CreateMintItem(im, IdGunQbz191, 1f);
                if (gunQbz != null) { LoadWeaponWithFullMag(im, player, gunQbz, IdMagQbz191_30, IdAmmo58x42); BurstFireController.SetWeaponItemFireMode(gunQbz, 3); list.Add(gunQbz); }

                var gunUmp = CreateMintItem(im, IdGunUmp45, 1f);
                if (gunUmp != null) { LoadWeaponWithFullMag(im, player, gunUmp, IdMagUmp45_25, 107); BurstFireController.SetWeaponItemFireMode(gunUmp, 2); list.Add(gunUmp); }

                var gunRpg7 = CreateMintItem(im, IdGunRpg7, 1f);
                if (gunRpg7 != null) { LoadShotgunTube(im, gunRpg7, IdAmmoPg7vRocket, 1f); list.Add(gunRpg7); }

                var gunNtw20 = CreateMintItem(im, IdGunNtw20, 1f);
                if (gunNtw20 != null) { LoadWeaponWithFullMag(im, player, gunNtw20, IdMagNtw20_3, IdAmmo20x82mm); list.Add(gunNtw20); }

                // 5. 备用满弹匣 / 弹链箱（每款定制弹匣各 2 个）
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagPkm_100, IdAmmo762x54r));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagM240b_100, IdAmmo762x51));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagM82_10, 106));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagHk416_30, 102));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagP90_50, IdAmmo57x28));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagAa12_20, 100));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagAn94_30, IdAmmo545x39));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagAwm_5, 105));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagVector33, 107));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagScar20, IdAmmo762x51));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagSvd10, IdAmmo762x54r));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagDeagle_7, IdAmmo50Ae));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagFiveseven_20, IdAmmo57x28));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagQbz191_30, IdAmmo58x42));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagUmp45_25, 107));
                for (int i = 0; i < 2; i++) list.Add(CreateFullMagazine(im, player, IdMagNtw20_3, IdAmmo20x82mm));

                // 6. 全口径满堆叠备用弹药
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo762x54r, 50f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo762x51, 60f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, 106, 15f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, 102, 60f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, 104, 60f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo57x28, 60f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo545x39, 60f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, 100, 24f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, 105, 24f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, 107, 50f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo50Ae, 50f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo58x42, 70f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmoPg7vRocket, 3f));
                for (int i = 0; i < 2; i++) list.Add(CreateMintItem(im, IdAmmo20x82mm, 12f));
            }

            // 7. 16 件原版参考配件（便于对比原版与 28 款新配件并测试枪托/瞄具/枪口等全槽位兼容性；真弹壳收集器 ID=520 已于上方优先发放）
            int[] testParts = { 810, 811, 815, 816, 818, 801, 803, 807, 808, 840, 850, 855, 820, 823, 824, 826 };
            for (int i = 0; i < testParts.Length; i++)
            {
                list.Add(CreateMintItem(im, testParts[i], 1f));
            }

            // 8. ZedArsenal v2.0.0 全套单兵战术护具、携板背心与插板内衬测试品
            ArsenalArmorSystem.AppendArmorTestKitItems(im, list, crossoverOnly: false);

            return list;
        }

        internal static ItemData CreateMintItem(ItemManager im, int itemId, float count)
        {
            var attr = ArsenalOverhaulCore.TryGetAttr(im, itemId);
            if (attr == null)
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 找不到物品 ID={itemId}，跳过生成。");
                return null;
            }

            var item = im.GetRandomDataByAttr(attr, false, false);
            if (item == null) return null;

            float maxDur = InventoryData.MAX_ITEM_DURABILITY > 0f ? InventoryData.MAX_ITEM_DURABILITY : 100f;
            item.durability = maxDur;

            if (attr.stackNumber > 1)
            {
                item.itemNumberFloat = Mathf.Clamp(count, 1f, attr.stackNumber);
            }
            else if (item.itemNumberFloat <= 0f)
            {
                item.itemNumberFloat = 1f;
            }

            var gpAttr = attr.TryCast<ItemAttr_GunPart>();
            if (gpAttr != null && gpAttr.firingDurability > 0f)
            {
                var origProps = item.properties;
                var nextProps = new Il2CppStructArray<float>(Math.Max(1, origProps != null ? origProps.Length : 1));
                if (origProps != null)
                {
                    for (int i = 0; i < origProps.Length; i++) nextProps[i] = origProps[i];
                }
                nextProps[0] = gpAttr.firingDurability;
                item.properties = nextProps;
            }

            var bpAttr = attr.TryCast<ItemAttr_Backpack>();
            if (bpAttr != null)
            {
                EnsureBackpackInventoryInitialized(item, bpAttr);
            }
            return item;
        }

        private static void EnsureBackpackInventoryInitialized(ItemData bagItem, ItemAttr_Backpack bpAttr)
        {
            if (bagItem == null) return;
            var inv = bagItem.inventoryData;
            if (inv == null)
            {
                inv = new InventoryData();
                bagItem.inventoryData = inv;
            }
            if (inv.itemList == null) inv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
            if (inv.itemFeatureLimit == null) inv.itemFeatureLimit = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
            if (inv.inventorySizeX <= 0 || inv.inventorySizeY <= 0)
            {
                int w = bpAttr != null && bpAttr.inventorySize.x > 0 ? bpAttr.inventorySize.x : 12;
                int h = bpAttr != null && bpAttr.inventorySize.y > 0 ? bpAttr.inventorySize.y : 12;
                inv.inventorySizeX = w;
                inv.inventorySizeY = h;
            }
            inv.disableStack = false;
            inv.isLocked = false;
            inv.SetOccupyDataDirty();
        }

        internal static ItemData CreateFullMagazine(ItemManager im, HumanCharacterController player, int magId, int ammoId)
        {
            var mag = CreateMintItem(im, magId, 1f);
            var magAttr = ArsenalOverhaulCore.TryGetAttr(im, magId)?.TryCast<ItemAttr_Magazine>();
            if (mag == null || magAttr == null || magAttr.magazineSize <= 0) return mag;

            int target = magAttr.magazineSize;
            if (ItemData.GetMagazineAmmoNumber(mag) >= target) return mag;

            var origProps = mag.properties;
            var nextProps = new Il2CppStructArray<float>(Math.Max(1, origProps != null ? origProps.Length : 1));
            if (origProps != null)
            {
                for (int i = 0; i < origProps.Length; i++) nextProps[i] = origProps[i];
            }
            nextProps[0] = target;
            mag.properties = nextProps;

            int afterProp = ItemData.GetMagazineAmmoNumber(mag);
            if (afterProp >= target) return mag;

            // 回退路径：还原属性并通过隔离的临时容器调用原版 FillAmmoToMagazine
            mag.properties = origProps;
            try
            {
                var tempInv = new InventoryData();
                tempInv.itemList = new Il2CppSystem.Collections.Generic.List<ItemData>();
                tempInv.itemFeatureLimit = new Il2CppSystem.Collections.Generic.List<ItemFeatureType>();
                tempInv.inventorySizeX = 8;
                tempInv.inventorySizeY = 8;
                tempInv.disableStack = false;
                tempInv.isLocked = false;
                tempInv.SetOccupyDataDirty();

                var tempAmmo = CreateMintItem(im, ammoId, Math.Max(target * 2, 60));
                if (tempAmmo != null)
                {
                    tempInv.TryAddItem(tempAmmo, false, true);
                    player.FillAmmoToMagazine(mag, tempInv);
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] FillAmmoToMagazine 装弹异常 ({magId}): {ex.Message}");
            }

            int finalCount = ItemData.GetMagazineAmmoNumber(mag);
            if (finalCount < target)
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 弹匣 {magId} 当前验弹={finalCount}/{target}。");
            }
            return mag;
        }

        internal static void LoadWeaponWithFullMag(ItemManager im, HumanCharacterController player, ItemData gun, int magId, int ammoId)
        {
            if (gun == null) return;
            try
            {
                ItemManager.EnsureRangedWeaponProperties(gun);
                var rw = ArsenalOverhaulCore.TryGetAttr(im, gun.itemId)?.TryCast<ItemAttr_RangedWeapon>();
                var fullMag = CreateFullMagazine(im, player, magId, ammoId);
                if (rw != null && fullMag != null)
                {
                    ItemAttr_RangedWeapon.SwapMagazineIntoWeapon(gun, fullMag);
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 预装弹匣失败 ({gun.itemId}): {ex.Message}");
            }
        }

        private static void LoadShotgunTube(ItemManager im, ItemData gun, int ammoId, float shellCount)
        {
            if (gun == null) return;
            try
            {
                ItemManager.EnsureRangedWeaponProperties(gun);
                var rw = ArsenalOverhaulCore.TryGetAttr(im, gun.itemId)?.TryCast<ItemAttr_RangedWeapon>();
                var ammoStack = CreateMintItem(im, ammoId, shellCount);
                if (rw != null && ammoStack != null)
                {
                    var list = new Il2CppSystem.Collections.Generic.List<ItemData>();
                    list.Add(ammoStack);
                    ItemAttr_RangedWeapon.LoadLooseAmmoIntoWeapon(gun, list, null, 0);
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning($"[ZedArsenal] 预装霰弹失败 ({gun.itemId}): {ex.Message}");
            }
        }

        private static string DeliverOverflowInExpeditionBags(
            GameController gc,
            ItemManager im,
            HumanCharacterController player,
            CharacterData cd,
            List<ItemData> overflow,
            out int packedCount)
        {
            packedCount = 0;
            var bags = new List<ItemData>();
            ItemData currentBag = CreateSupplyBag(im, 1);
            bags.Add(currentBag);

            for (int i = 0; i < overflow.Count; i++)
            {
                var item = overflow[i];
                if (item == null) continue;

                bool added = false;
                if (currentBag != null && currentBag.inventoryData != null)
                {
                    added = currentBag.inventoryData.TryAddItem(item, false, true);
                }
                if (!added)
                {
                    currentBag = CreateSupplyBag(im, bags.Count + 1);
                    if (currentBag != null)
                    {
                        bags.Add(currentBag);
                        if (currentBag.inventoryData != null)
                        {
                            added = currentBag.inventoryData.TryAddItem(item, false, true);
                        }
                    }
                }
                if (added) packedCount++;
            }

            var eq = cd.characterEquipmentData;
            int equippedCount = 0;
            int stowedCount = 0;
            int droppedCount = 0;

            for (int i = 0; i < bags.Count; i++)
            {
                var bag = bags[i];
                if (bag == null) continue;

                if (eq != null && eq.backpackItemData == null)
                {
                    eq.backpackItemData = bag;
                    try { player.LoadEquipments(); } catch { }
                    equippedCount++;
                    continue;
                }

                bool placed = false;
                try { placed = cd.inventoryData.TryAddItem(bag, true, false); } catch { placed = false; }
                if (!placed && eq != null && eq.backpackItemData != null && eq.backpackItemData.inventoryData != null)
                {
                    try { placed = eq.backpackItemData.inventoryData.TryAddItem(bag, true, false); } catch { placed = false; }
                }

                if (placed)
                {
                    stowedCount++;
                }
                else
                {
                    Vector2 pos = new Vector2(player.transform.position.x, player.transform.position.y);
                    gc.DropItem(bag, pos, 0f, 0f, false, 0f, cd.zLevel, player.standVz);
                    droppedCount++;
                }
            }

            return $"自动装备={equippedCount}, 收入身上={stowedCount}, 放置脚边={droppedCount}";
        }

        private static ItemData CreateSupplyBag(ItemManager im, int index)
        {
            var bag = CreateMintItem(im, 514, 1f);
            if (bag != null)
            {
                string label = index <= 1 ? "夕宝的新枪军械测试包" : $"夕宝的新枪军械测试包 #{index}";
                try { bag.SetCustomName(label); } catch { }
            }
            return bag;
        }

        internal static void ResetLocalChestSeedSession()
        {
            _localChestSeedDone = false;
            _localChestSeedReadyAt = -1f;
            _localCrossbowChestSeedDone = false;
            _localCrossbowChestSeedReadyAt = -1f;
            _localSlotAuditV173ChestSeedDone = false;
            _localSlotAuditV173ChestSeedReadyAt = -1f;
        }

        internal static void TryProcessLocalChestSeedFlag()
        {
            TryProcessWhiteFalconChestSeedFlag();
            TryProcessCrossbowChestSeedFlag();
            TryProcessSlotAuditV173ChestSeedFlag();
        }

        private static bool GatherSeedStorageTargets(
            out string dataRoot,
            out GameController gc,
            out ItemManager im,
            out HumanCharacterController player,
            out CharacterData cd,
            ref float readyAt,
            out List<InventoryData> carriedList,
            out List<InventoryData> chestList)
        {
            dataRoot = null;
            gc = null;
            im = null;
            player = null;
            cd = null;
            carriedList = null;
            chestList = null;

            dataRoot = Application.persistentDataPath;
            if (string.IsNullOrEmpty(dataRoot)) return false;

            gc = GameController.instance;
            im = ItemManager.instance;
            player = gc != null ? gc.playerCharacter : null;
            cd = player != null ? player.characterData : null;
            if (gc == null || !GameController.initFinishFlag || im == null || im.itemAttrDic == null || player == null || cd == null) return false;
            if (ZedZone.Net.NetworkManager.instance != null && ZedZone.Net.NetworkManager.isClient) return false;

            var mc = MapController.instance;
            if (mc == null || !mc.terrainInitialStreamingDone) return false;

            if (readyAt < 0f)
            {
                readyAt = Time.unscaledTime;
            }
            if (Time.unscaledTime - readyAt < 2.0f) return false;

            var cList = new List<InventoryData>();
            var carriedPtrs = new HashSet<IntPtr>();
            void CollectCarried(InventoryData inv)
            {
                if (inv == null || carriedPtrs.Contains(inv.Pointer)) return;
                carriedPtrs.Add(inv.Pointer);
                cList.Add(inv);
            }
            CollectCarried(cd.inventoryData);
            var eq = cd.characterEquipmentData;
            if (eq != null)
            {
                if (eq.backpackItemData != null) CollectCarried(eq.backpackItemData.inventoryData);
                if (eq.exoskeletonItemData != null) CollectCarried(eq.exoskeletonItemData.inventoryData);
                if (eq.thrusterItemData != null) CollectCarried(eq.thrusterItemData.inventoryData);
                if (eq.torseItemData != null) CollectCarried(eq.torseItemData.inventoryData);
                if (eq.legItemData != null) CollectCarried(eq.legItemData.inventoryData);
                if (eq.torseItemList != null)
                {
                    for (int i = 0; i < eq.torseItemList.Count; i++)
                    {
                        var ti = eq.torseItemList[i];
                        if (ti != null) CollectCarried(ti.inventoryData);
                    }
                }
                if (eq.legItemList != null)
                {
                    for (int i = 0; i < eq.legItemList.Count; i++)
                    {
                        var li = eq.legItemList[i];
                        if (li != null) CollectCarried(li.inventoryData);
                    }
                }
            }

            var stList = new List<InventoryData>();
            var chestPtrs = new HashSet<IntPtr>();
            void CollectChest(InventoryData inv)
            {
                if (inv == null || inv.itemList == null || inv.isLocked || inv.canHoldLiqiud) return;
                if (inv.inventorySizeX <= 0 || inv.inventorySizeY <= 0) return;
                if (carriedPtrs.Contains(inv.Pointer) || chestPtrs.Contains(inv.Pointer)) return;
                chestPtrs.Add(inv.Pointer);
                stList.Add(inv);
            }

            try
            {
                var nearObjs = new Il2CppSystem.Collections.Generic.List<TerrainObject>();
                var nearInvs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                NearbyStorageLocator.CollectWithInventories(
                    (Vector2)player.transform.position,
                    cd.zLevel,
                    24f,
                    nearObjs,
                    nearInvs,
                    null,
                    false,
                    null,
                    player.standVz);
                for (int i = 0; i < nearInvs.Count; i++)
                {
                    CollectChest(nearInvs[i]);
                }
            }
            catch { }

            try
            {
                var usableInvs = new Il2CppSystem.Collections.Generic.List<InventoryData>();
                NearbyStorageLocator.CollectUsableInventoriesAroundPlayer(usableInvs);
                for (int i = 0; i < usableInvs.Count; i++)
                {
                    CollectChest(usableInvs[i]);
                }
            }
            catch { }

            carriedList = cList;
            chestList = stList;
            return true;
        }

        private static bool InventoryContainsItemId(InventoryData rootInv, int targetId)
        {
            if (rootInv == null || rootInv.itemList == null) return false;
            var visited = new HashSet<IntPtr>();
            visited.Add(rootInv.Pointer);
            for (int i = 0; i < rootInv.itemList.Count; i++)
            {
                var it = rootInv.itemList[i];
                if (it == null) continue;
                if (it.itemId == targetId) return true;
                var subInv = it.inventoryData;
                if (subInv != null && subInv.itemList != null && visited.Add(subInv.Pointer))
                {
                    for (int j = 0; j < subInv.itemList.Count; j++)
                    {
                        var subIt = subInv.itemList[j];
                        if (subIt != null && subIt.itemId == targetId) return true;
                    }
                }
            }
            return false;
        }

        private static bool HasItemInSaveContainers(CharacterData cd, List<InventoryData> carriedList, List<InventoryData> chestList, int targetId)
        {
            var eq = cd != null ? cd.characterEquipmentData : null;
            if (eq != null)
            {
                if (eq.currentWeaponItemData != null && eq.currentWeaponItemData.itemId == targetId) return true;
                if (eq.weaponItemDataAry != null)
                {
                    for (int i = 0; i < eq.weaponItemDataAry.Length; i++)
                    {
                        var wi = eq.weaponItemDataAry[i];
                        if (wi != null && wi.itemId == targetId) return true;
                    }
                }
            }
            for (int i = 0; i < carriedList.Count; i++)
            {
                if (InventoryContainsItemId(carriedList[i], targetId)) return true;
            }
            for (int i = 0; i < chestList.Count; i++)
            {
                if (InventoryContainsItemId(chestList[i], targetId)) return true;
            }
            return false;
        }

        private static void DistributeSeedItemsToChests(
            GameController gc,
            ItemManager im,
            HumanCharacterController player,
            CharacterData cd,
            List<InventoryData> chestList,
            List<ItemData> items,
            string bagTitlePrefix,
            string logLabel,
            string toastInChest,
            string toastFallback)
        {
            var modifiedChests = new Dictionary<IntPtr, (InventoryData inv, ItemData sample)>();
            var overflow = new List<ItemData>();
            int looseChestCount = 0;

            for (int i = 0; i < items.Count; i++)
            {
                var item = items[i];
                bool placed = false;
                for (int c = 0; c < chestList.Count; c++)
                {
                    var chestInv = chestList[c];
                    try
                    {
                        if (chestInv.TryAddItem(item, true, true))
                        {
                            modifiedChests[chestInv.Pointer] = (chestInv, item);
                            looseChestCount++;
                            placed = true;
                            break;
                        }
                    }
                    catch { }
                }
                if (!placed) overflow.Add(item);
            }

            int bagInChestCount = 0;
            int bagCarriedCount = 0;
            int bagDropCount = 0;
            if (overflow.Count > 0)
            {
                var bags = new List<ItemData>();
                ItemData NewTestBag(int idx)
                {
                    var bag = CreateMintItem(im, 514, 1f);
                    if (bag != null)
                    {
                        string bagLabel = idx <= 1 ? bagTitlePrefix : $"{bagTitlePrefix} #{idx}";
                        try { bag.SetCustomName(bagLabel); } catch { }
                    }
                    return bag;
                }

                ItemData curBag = NewTestBag(1);
                if (curBag != null) bags.Add(curBag);
                for (int i = 0; i < overflow.Count; i++)
                {
                    var item = overflow[i];
                    bool packed = curBag != null && curBag.inventoryData != null && curBag.inventoryData.TryAddItem(item, false, true);
                    if (!packed)
                    {
                        curBag = NewTestBag(bags.Count + 1);
                        if (curBag != null)
                        {
                            bags.Add(curBag);
                            packed = curBag.inventoryData != null && curBag.inventoryData.TryAddItem(item, false, true);
                        }
                    }
                    if (!packed)
                    {
                        bool added = false;
                        if (cd.inventoryData != null)
                        {
                            try { added = cd.inventoryData.TryAddItem(item, true, true); } catch { added = false; }
                        }
                        if (!added)
                        {
                            Vector2 pos = new Vector2(player.transform.position.x, player.transform.position.y);
                            gc.DropItem(item, pos, 0f, 0f, false, 0f, cd.zLevel, player.standVz);
                        }
                    }
                }

                for (int i = 0; i < bags.Count; i++)
                {
                    var bag = bags[i];
                    if (bag == null) continue;
                    bool bagPlaced = false;
                    for (int c = 0; c < chestList.Count; c++)
                    {
                        var chestInv = chestList[c];
                        try
                        {
                            if (chestInv.TryAddItem(bag, true, false))
                            {
                                modifiedChests[chestInv.Pointer] = (chestInv, bag);
                                bagInChestCount++;
                                bagPlaced = true;
                                break;
                            }
                        }
                        catch { }
                    }
                    if (!bagPlaced && cd.inventoryData != null)
                    {
                        try
                        {
                            if (cd.inventoryData.TryAddItem(bag, true, false))
                            {
                                bagCarriedCount++;
                                bagPlaced = true;
                            }
                        }
                        catch { }
                    }
                    if (!bagPlaced)
                    {
                        Vector2 pos = new Vector2(player.transform.position.x, player.transform.position.y);
                        gc.DropItem(bag, pos, 0f, 0f, false, 0f, cd.zLevel, player.standVz);
                        bagDropCount++;
                    }
                }
            }

            foreach (var kv in modifiedChests)
            {
                try { kv.Value.inv.SetOccupyDataDirty(); } catch { }
                try { kv.Value.inv.NotifyDataChanged(true, kv.Value.sample, false); } catch { }
            }

            try
            {
                var asms = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < asms.Length; i++)
                {
                    if (asms[i].GetName().Name != "AETerminal") continue;
                    var mgrType = asms[i].GetType("AETerminal.AETerminalManager");
                    var instProp = mgrType?.GetProperty("Instance", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                    var inst = instProp?.GetValue(null);
                    if (inst != null)
                    {
                        mgrType.GetMethod("InvalidateItemCountSnapshot", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.Invoke(inst, null);
                    }
                    break;
                }
            }
            catch { }

            try { gc.RefreshInventoryPanels(); } catch { }

            ZedArsenalPlugin.LogSource?.LogInfo(
                $"[ZedArsenal] {logLabel}：散件直入箱子={looseChestCount}，测试包入箱={bagInChestCount}，测试包入身={bagCarriedCount}，测试包落脚={bagDropCount}（可用箱子数={chestList.Count}）。");

            try
            {
                string toast = (looseChestCount > 0 || bagInChestCount > 0) ? toastInChest : toastFallback;
                SystemNotificationPanel.ShowNotificationSafe(toast, true);
            }
            catch { }
        }

        private static void TryProcessWhiteFalconChestSeedFlag()
        {
            if (_localChestSeedDone) return;
            try
            {
                string earlyRoot = Application.persistentDataPath;
                if (string.IsNullOrEmpty(earlyRoot))
                {
                    _localChestSeedDone = true;
                    return;
                }
                string flagPath = Path.Combine(earlyRoot, "seed_white_falcon_chest_once.flag");
                if (!File.Exists(flagPath))
                {
                    _localChestSeedDone = true;
                    return;
                }

                if (!GatherSeedStorageTargets(
                    out _, out var gc, out var im, out var player, out var cd,
                    ref _localChestSeedReadyAt, out var carriedList, out var chestList))
                {
                    return;
                }

                if (HasItemInSaveContainers(cd, carriedList, chestList, 489))
                {
                    try { if (File.Exists(flagPath)) File.Delete(flagPath); } catch { }
                    _localChestSeedDone = true;
                    ZedArsenalPlugin.LogSource?.LogInfo("[ZedArsenal] 检测到存档中已存在白隼战术霰弹枪 (489)，已自动注销一次性箱子补给标记。");
                    return;
                }

                var items = new List<ItemData>(24);
                (int weaponId, int ammoId, int count)[] testWeapons =
                {
                    (489, 100, 12), // 白隼战术霰弹枪 (4槽全锁，仅弹壳收集器)
                    (464, 100, 12), // 打击者霰弹枪 (瞄具+弹壳收集器)
                    (460, 100, 2),  // 老式双管霰弹枪 (4槽全锁，仅弹壳收集器)
                    (462, 100, 3),  // 三管霰弹枪 (4槽全锁，仅弹壳收集器)
                    (485, 120, 4),  // 中国湖40mm榴弹发射器 (4槽全锁，仅弹壳收集器)
                    (487, 120, 6),  // 米尔科姆转轮连发式榴弹发射器 (4槽全锁，仅弹壳收集器)
                    (488, 120, 10), // 重型全自动榴弹发射器 (4槽全锁，仅弹壳收集器)
                    (447, 121, 1),  // 25mm信号枪 (4槽全锁，仅弹壳收集器)
                    (470, 100, 1),  // 自制霰弹发射器 (4槽全锁，仅弹壳收集器)
                    (483, 122, 1),  // 84mm无后坐力炮 (5槽全锁)
                    (499, 123, 1)   // 守卫者60mm榴弹炮 (5槽全锁)
                };

                for (int i = 0; i < testWeapons.Length; i++)
                {
                    var spec = testWeapons[i];
                    var gun = CreateMintItem(im, spec.weaponId, 1f);
                    if (gun != null)
                    {
                        LoadShotgunTube(im, gun, spec.ammoId, spec.count);
                        items.Add(gun);
                    }
                }

                for (int i = 0; i < 3; i++)
                {
                    var sc = CreateMintItem(im, 520, 1f);
                    if (sc != null) items.Add(sc);
                }
                var xmasSc = CreateMintItem(im, 521, 1f);
                if (xmasSc != null) items.Add(xmasSc);

                (int ammoId, float qty)[] ammoPacks =
                {
                    (100, 24f), (100, 24f),
                    (120, 10f), (120, 10f),
                    (121, 10f),
                    (122, 999f),
                    (123, 999f)
                };
                for (int i = 0; i < ammoPacks.Length; i++)
                {
                    var am = CreateMintItem(im, ammoPacks[i].ammoId, ammoPacks[i].qty);
                    if (am != null) items.Add(am);
                }

                DistributeSeedItemsToChests(
                    gc, im, player, cd, chestList, items,
                    "白隼与同类武器测试包",
                    "一次性箱子补给完成",
                    "【夕宝补给】白隼战术霰弹枪等 11 把同类特殊槽位武器与弹壳收集器/弹药已放入基地箱子（可直接在箱子或智能终端查看，请记得保存存档）！",
                    "【夕宝补给】附近未找到空余箱子，白隼战术霰弹枪等 11 把武器与配件已打包放入背包或脚边（请记得保存存档）！");
                _localChestSeedDone = true;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 执行一次性箱子补给异常: " + ex.Message);
            }
        }

        private static void TryProcessCrossbowChestSeedFlag()
        {
            if (_localCrossbowChestSeedDone) return;
            try
            {
                string earlyRoot = Application.persistentDataPath;
                if (string.IsNullOrEmpty(earlyRoot))
                {
                    _localCrossbowChestSeedDone = true;
                    return;
                }
                string flagPath = Path.Combine(earlyRoot, "seed_crossbow_chest_once.flag");
                if (!File.Exists(flagPath))
                {
                    _localCrossbowChestSeedDone = true;
                    return;
                }

                if (!GatherSeedStorageTargets(
                    out _, out var gc, out var im, out var player, out var cd,
                    ref _localCrossbowChestSeedReadyAt, out var carriedList, out var chestList))
                {
                    return;
                }

                bool has490 = HasItemInSaveContainers(cd, carriedList, chestList, 490);
                bool has492 = HasItemInSaveContainers(cd, carriedList, chestList, 492);
                if (has490 && has492)
                {
                    try { if (File.Exists(flagPath)) File.Delete(flagPath); } catch { }
                    _localCrossbowChestSeedDone = true;
                    ZedArsenalPlugin.LogSource?.LogInfo("[ZedArsenal] 检测到存档中已同时存在气动复合弩 (490) 与气动机械弩 (492)，已自动注销气弩一次性箱子补给标记。");
                    return;
                }

                var items = new List<ItemData>(16);
                int[] crossbowIds = { 490, 492, 459 };
                for (int i = 0; i < crossbowIds.Length; i++)
                {
                    var cb = CreateMintItem(im, crossbowIds[i], 1f);
                    if (cb != null) items.Add(cb);
                }

                for (int i = 0; i < 2; i++)
                {
                    var tank = CreateMintItem(im, 860, 1f);
                    if (tank != null) items.Add(tank);
                    var pump = CreateMintItem(im, 861, 1f);
                    if (pump != null) items.Add(pump);
                }

                var boltIds = new List<int>();
                var seenBolts = new HashSet<int>();
                foreach (var kv in im.itemAttrDic)
                {
                    var attr = kv.Value;
                    if (attr == null || attr.itemId < 1 || attr.itemId >= 10000) continue; // skip wood (0) & custom virtual IDs
                    if (attr.TryCast<ItemAttr_Arrow>() != null && seenBolts.Add(attr.itemId))
                    {
                        boltIds.Add(attr.itemId);
                    }
                }
                int[] checkWeaponIds = { 490, 492 };
                for (int i = 0; i < checkWeaponIds.Length; i++)
                {
                    var rw = ArsenalOverhaulCore.TryGetAttr(im, checkWeaponIds[i])?.TryCast<ItemAttr_RangedWeapon>();
                    if (rw != null && rw.ammoId > 0 && rw.ammoId < 10000 && seenBolts.Add(rw.ammoId))
                    {
                        boltIds.Add(rw.ammoId);
                    }
                }
                boltIds.Sort();
                for (int i = 0; i < boltIds.Count; i++)
                {
                    var bAttr = ArsenalOverhaulCore.TryGetAttr(im, boltIds[i]);
                    if (bAttr == null) continue;
                    int qty = Mathf.Clamp(bAttr.stackNumber, 1, 60);
                    var stackItem = CreateMintItem(im, boltIds[i], qty);
                    if (stackItem != null) items.Add(stackItem);
                }

                DistributeSeedItemsToChests(
                    gc, im, player, cd, chestList, items,
                    "夕宝的气弩改装测试包",
                    "气弩一次性箱子补给完成",
                    "【夕宝补给】气动复合弩、气动机械弩及增压气罐/电动气泵/弩箭已放入基地箱子（请记得保存存档）！",
                    "【夕宝补给】附近未找到空余箱子，气动复合弩、气动机械弩及气罐/弩箭已打包放入背包或脚边（请记得保存存档）！");
                _localCrossbowChestSeedDone = true;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 执行气弩一次性箱子补给异常: " + ex.Message);
            }
        }

        private static void LoadVanillaTestWeapon(ItemManager im, HumanCharacterController player, ItemData gun, int weaponId)
        {
            if (im == null || gun == null) return;
            try
            {
                var rw = ArsenalOverhaulCore.TryGetAttr(im, weaponId)?.TryCast<ItemAttr_RangedWeapon>();
                if (rw == null) return;
                if (rw.feedingType == ItemAttr_RangedWeapon.FeedingType.Magazine && rw.defaultMagazineId > 0)
                {
                    LoadWeaponWithFullMag(im, player, gun, rw.defaultMagazineId, rw.ammoId);
                }
                else if (rw.ammoId > 0 && rw.magazineSize > 0)
                {
                    LoadShotgunTube(im, gun, rw.ammoId, rw.magazineSize);
                }
            }
            catch { }
        }

        private static void TryProcessSlotAuditV173ChestSeedFlag()
        {
            if (_localSlotAuditV173ChestSeedDone) return;
            try
            {
                string earlyRoot = Application.persistentDataPath;
                if (string.IsNullOrEmpty(earlyRoot))
                {
                    _localSlotAuditV173ChestSeedDone = true;
                    return;
                }
                string flagPath = Path.Combine(earlyRoot, "seed_v173_slot_audit_once.flag");
                if (!File.Exists(flagPath))
                {
                    _localSlotAuditV173ChestSeedDone = true;
                    return;
                }

                if (!GatherSeedStorageTargets(
                    out _, out var gc, out var im, out var player, out var cd,
                    ref _localSlotAuditV173ChestSeedReadyAt, out _, out var chestList))
                {
                    return;
                }

                var testItems = new List<ItemData>(24);
                int[] vanillaGuns = { 421, 424, 407, 412, 420, 431, 400 };
                for (int i = 0; i < vanillaGuns.Length; i++)
                {
                    int wid = vanillaGuns[i];
                    var gun = CreateMintItem(im, wid, 1f);
                    if (gun != null)
                    {
                        LoadVanillaTestWeapon(im, player, gun, wid);
                        testItems.Add(gun);
                    }
                }

                var revolver = CreateMintItem(im, 406, 1f);
                if (revolver != null)
                {
                    try { revolver.SetCustomName("老档卡件测试左轮(点改装可拆消音器)"); } catch { }
                    LoadVanillaTestWeapon(im, player, revolver, 406);
                    try
                    {
                        ItemManager.EnsureRangedWeaponProperties(revolver);
                        if (revolver.properties != null && revolver.properties.Length > 9)
                        {
                            revolver.properties[8] = 803f;
                            revolver.properties[9] = 1200f;
                        }
                    }
                    catch { }
                    testItems.Add(revolver);
                }

                int[] testPartIds =
                {
                    807, 808, IdPartSuppSocomRc2, IdPartSuppDtk4Zenit,
                    IdPartCompTactical, IdPartSuppOspreySmg,
                    IdPartLightX300Laser, IdPartGripVertical,
                    IdPartBipodHeavy, IdPartLightPerst4Green, 833
                };
                for (int i = 0; i < testPartIds.Length; i++)
                {
                    int pid = testPartIds[i];
                    if (pid <= 0) continue;
                    var pt = CreateMintItem(im, pid, 1f);
                    if (pt != null) testItems.Add(pt);
                }

                var packedBagList = new List<ItemData>(2);
                var bag = CreateMintItem(im, 514, 1f);
                if (bag != null)
                {
                    try { bag.SetCustomName("夕宝的v1.7.3配件修复与拆件测试包"); } catch { }
                    packedBagList.Add(bag);
                    for (int i = 0; i < testItems.Count; i++)
                    {
                        var it = testItems[i];
                        if (it == null) continue;
                        if (bag.inventoryData == null || !bag.inventoryData.TryAddItem(it, false, true))
                        {
                            packedBagList.Add(it);
                        }
                    }
                }
                else
                {
                    packedBagList.AddRange(testItems);
                }

                DistributeSeedItemsToChests(
                    gc, im, player, cd, chestList, packedBagList,
                    "夕宝的v1.7.3配件修复与拆件测试包",
                    "v1.7.3配件排查一次性箱子补给完成",
                    "【夕宝补给】「夕宝的v1.7.3配件修复与拆件测试包」（含 M249/汤普森/10/22/MK IV/塔沃尔/M77/雷明顿870 与老档卡件测试左轮及全套配件）已放入基地箱子（请记得保存存档）！",
                    "【夕宝补给】附近未找到空余箱子，v1.7.3 配件修复与拆件测试包已放入随身背包或脚边（请记得保存存档）！");

                try { if (File.Exists(flagPath)) File.Delete(flagPath); } catch { }
                _localSlotAuditV173ChestSeedDone = true;
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 执行 v1.7.3 配件排查一次性箱子补给异常: " + ex.Message);
            }
        }

        internal static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n");
        }

        internal static string F(float v) => v.ToString("0.####", CultureInfo.InvariantCulture);


        internal static void SpawnCrossoverTestKitByHotkey()
        {
            if (_isDelivering) return;
            if (Time.unscaledTime - _lastHotkeyTime < 0.5f) return;

            var gc = GameController.instance;
            if (gc == null || !GameController.initFinishFlag) return;
            var im = ItemManager.instance;
            if (im == null || im.itemAttrDic == null) return;
            if (!ArsenalIndustryBridge.IsCrossoverUnlocked(im)) return;

            EnsureRegisteredInItemManager(im);
            ArsenalArmorSystem.EnsureRegistered(im);
            var player = gc.playerCharacter;
            var cd = player != null ? player.characterData : null;
            if (player == null || cd == null || cd.inventoryData == null) return;

            _lastHotkeyTime = Time.unscaledTime;
            _isDelivering = true;
            try
            {
                var manifest = new List<ItemData>(28);
                ArsenalArmorSystem.AppendArmorTestKitItems(im, manifest, crossoverOnly: true);
                var gGauss = CreateMintItem(im, IdGunIndGaussRail, 1f);
                if (gGauss != null) { LoadWeaponWithFullMag(im, player, gGauss, IdMagIndGauss8, IdAmmoIndTungstenDart); manifest.Add(gGauss); }
                var gVulcan = CreateMintItem(im, IdGunIndMinigunVulcan, 1f);
                if (gVulcan != null) { LoadWeaponWithFullMag(im, player, gVulcan, IdMagIndVulcan300, IdAmmo762x51); manifest.Add(gVulcan); }
                var gLaser = CreateMintItem(im, IdGunIndPulseLaser, 1f);
                if (gLaser != null) { LoadWeaponWithFullMag(im, player, gLaser, IdMagIndLaser40, IdAmmoIndFusionCell); manifest.Add(gLaser); }
                var gAcid = CreateMintItem(im, IdGunIndAcidThrower, 1f);
                if (gAcid != null) { LoadWeaponWithFullMag(im, player, gAcid, IdMagIndAcid25, IdAmmoIndBioAcidCan); manifest.Add(gAcid); }
                var gPlx9 = CreateMintItem(im, IdGunIndPlasmaPlx9, 1f);
                if (gPlx9 != null) { LoadWeaponWithFullMag(im, player, gPlx9, IdMagIndPlasma12, IdAmmoIndPlasmaCore); manifest.Add(gPlx9); }
                var gArc7 = CreateMintItem(im, IdGunIndArcCannon, 1f);
                if (gArc7 != null) { LoadWeaponWithFullMag(im, player, gArc7, IdMagIndArc24, IdAmmoIndArcCap); manifest.Add(gArc7); }
                var gFlamer = CreateMintItem(im, IdGunIndThermiteFlamer, 1f);
                if (gFlamer != null) { LoadWeaponWithFullMag(im, player, gFlamer, IdMagIndThermite40, IdAmmoIndThermiteFuel); manifest.Add(gFlamer); }

                int[] partIds = { IdPartIndOpticSmartFc, IdPartIndMuzzleMagCoil, IdPartIndGripServoGyro, IdPartIndStockHydraulic };
                for (int i = 0; i < partIds.Length; i++)
                {
                    var p = CreateMintItem(im, partIds[i], 1f);
                    if (p != null) manifest.Add(p);
                }

                var magV = CreateFullMagazine(im, player, IdMagIndVulcan300, IdAmmo762x51);
                if (magV != null) manifest.Add(magV);
                for (int m = 0; m < 2; m++)
                {
                    var mg = CreateFullMagazine(im, player, IdMagIndGauss8, IdAmmoIndTungstenDart);
                    if (mg != null) manifest.Add(mg);
                    var ml = CreateFullMagazine(im, player, IdMagIndLaser40, IdAmmoIndFusionCell);
                    if (ml != null) manifest.Add(ml);
                    var ma = CreateFullMagazine(im, player, IdMagIndAcid25, IdAmmoIndBioAcidCan);
                    if (ma != null) manifest.Add(ma);
                    var mp = CreateFullMagazine(im, player, IdMagIndPlasma12, IdAmmoIndPlasmaCore);
                    if (mp != null) manifest.Add(mp);
                    var marc = CreateFullMagazine(im, player, IdMagIndArc24, IdAmmoIndArcCap);
                    if (marc != null) manifest.Add(marc);
                    var mfl = CreateFullMagazine(im, player, IdMagIndThermite40, IdAmmoIndThermiteFuel);
                    if (mfl != null) manifest.Add(mfl);
                }

                AddAmmoStacksSafe(im, manifest, IdAmmoIndTungstenDart, 30, 3);
                AddAmmoStacksSafe(im, manifest, IdAmmoIndFusionCell, 40, 3);
                AddAmmoStacksSafe(im, manifest, IdAmmoIndBioAcidCan, 30, 3);
                AddAmmoStacksSafe(im, manifest, IdAmmoIndPlasmaCore, 24, 3);
                AddAmmoStacksSafe(im, manifest, IdAmmoIndArcCap, 32, 3);
                AddAmmoStacksSafe(im, manifest, IdAmmoIndThermiteFuel, 36, 3);
                AddAmmoStacksSafe(im, manifest, IdAmmo762x51, 40, 6);

                var eq = cd.characterEquipmentData;
                var wornBagInv = eq != null && eq.backpackItemData != null ? eq.backpackItemData.inventoryData : null;
                int direct = 0;
                var overflow = new List<ItemData>();
                for (int i = 0; i < manifest.Count; i++)
                {
                    var item = manifest[i];
                    if (item == null) continue;
                    bool placed = (wornBagInv != null && wornBagInv.TryAddItem(item, true, true))
                               || cd.inventoryData.TryAddItem(item, true, true)
                               || player.AddItemToCharacter(item, true);
                    if (placed) direct++; else overflow.Add(item);
                }
                if (overflow.Count > 0)
                {
                    DeliverOverflowInExpeditionBags(gc, im, player, cd, overflow, out _);
                }
                try { gc.RefreshInventoryPanels(); } catch { }
                SystemNotificationPanel.ShowNotificationSafe(
                    "【重工联动测试包】7把联动终局重武、7款专属联动弹匣/供弹箱、4款重工配件、BIOTECH活体甲壳板及全套特种弹药已发放！",
                    true);
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogError("[ZedArsenal] 联动测试包发放异常: " + ex);
            }
            finally
            {
                _isDelivering = false;
            }
        }

        private static void LoadWeaponWithLooseAmmoSafe(ItemData gun, int ammoId, int count)
        {
            if (gun == null || ammoId < 1 || count < 1) return;
            try
            {
                ItemManager.EnsureRangedWeaponProperties(gun);
                gun.SetProperty("LoadedAmmoId", ammoId.ToString(CultureInfo.InvariantCulture));
                gun.SetProperty("LoadedAmmoCount", count.ToString(CultureInfo.InvariantCulture));
                if (gun.properties != null && gun.properties.Length > 1)
                {
                    gun.properties[0] = ammoId;
                    gun.properties[1] = count;
                }
            }
            catch { }
        }

        private static void AddAmmoStacksSafe(ItemManager im, List<ItemData> manifest, int ammoId, int stackSize, int stacks)
        {
            if (!IsValidModRuntimeId(ammoId)) return;
            for (int s = 0; s < stacks; s++)
            {
                var st = CreateMintItem(im, ammoId, stackSize);
                if (st != null) manifest.Add(st);
            }
        }


        private static string BuildWeaponJson(
            string guid, int modRuntimeId, int w, int h, WeaponRigSpec rig,
            string nameCn, string nameEn, string descCn, string descEn,
            float rarity, int sizeX, int sizeY, float weight, float price,
            int weaponType, int actionType, int feedingType,
            float moveSpeed, float hp, float damage, float range, float noise,
            float force, float speed, float angle, int bulletCount, float interval,
            float recoil, float reloadTime, int smoke, float tempPerShot,
            int ammoId, int shellId, int defaultMagId, int magSize,
            string bulletPrefab, string fireClip, float firePitch,
            string fillingClip, string reloadClip, string reloadFinClip,
            (int id, float count)[] disassembleItems = null,
            bool ammoPlusOne = true,
            string boltActionClip = "",
            bool partModGunstock = true,
            bool partModBarrel = true,
            bool partModAimer = true,
            bool hiddenItem = false,
            bool generateInRoom = true,
            int weaponSlotSize = 1,
            bool singleHand = false,
            float fireClipVolume = 1.0f)
        {
            if (!IsValidModRuntimeId(modRuntimeId))
                throw new InvalidOperationException($"[ZedArsenal] 非法 RangedWeapon runtimeId={modRuntimeId} ({guid})");

            var sb = new StringBuilder(3200);
            sb.AppendLine("{");
            sb.AppendLine("  \"modType\": \"RangedWeapon\",");
            sb.AppendLine($"  \"modGuid\": \"{EscapeJson(guid)}\",");
            sb.AppendLine($"  \"runtimeId\": {modRuntimeId},");
            sb.AppendLine("  \"publishMode\": 0,");
            sb.AppendLine("  \"targetNativeItemId\": 0,");
            sb.AppendLine("  \"primaryLangCode\": \"\",");
            sb.AppendLine("  \"spritePath\": \"sprite.png\",");
            sb.AppendLine("  \"ppu\": 64,");
            sb.AppendLine("  \"spriteRegions\": [");
            sb.AppendLine($"    {{ \"slotName\": \"Main\", \"region\": {{ \"x\": 0, \"y\": 0, \"w\": {w}, \"h\": {h} }} }},");
            sb.AppendLine($"    {{ \"slotName\": \"MainBody\", \"region\": {{ \"x\": 0, \"y\": 0, \"w\": {w}, \"h\": {h} }} }},");
            sb.AppendLine($"    {{ \"slotName\": \"MovingPart\", \"region\": {{ \"x\": {rig.Bx}, \"y\": {rig.By}, \"w\": {rig.Bw}, \"h\": {rig.Bh} }} }},");
            sb.AppendLine("    { \"slotName\": \"Barrel\", \"region\": { \"x\": 0, \"y\": 0, \"w\": 2, \"h\": 2 } },");
            sb.AppendLine("    { \"slotName\": \"Aimer\", \"region\": { \"x\": 0, \"y\": 0, \"w\": 2, \"h\": 2 } },");
            sb.AppendLine("    { \"slotName\": \"Gunstock\", \"region\": { \"x\": 0, \"y\": 0, \"w\": 2, \"h\": 2 } }");
            sb.AppendLine("  ],");
            sb.AppendLine($"  \"itemName\": \"{EscapeJson(nameCn)}\",");
            sb.AppendLine($"  \"itemName_EN\": \"{EscapeJson(nameEn)}\",");
            sb.AppendLine($"  \"itemDescription\": \"{EscapeJson(descCn)}\",");
            sb.AppendLine($"  \"itemDescription_EN\": \"{EscapeJson(descEn)}\",");
            sb.AppendLine($"  \"itemRarity\": {F(rarity)},");
            sb.AppendLine($"  \"hiddenItem\": {(hiddenItem ? "true" : "false")},");
            sb.AppendLine($"  \"itemInventorySizeX\": {sizeX},");
            sb.AppendLine($"  \"itemInventorySizeY\": {sizeY},");
            sb.AppendLine($"  \"generateItemInRoom\": {(generateInRoom ? "true" : "false")},");
            sb.AppendLine("  \"generateItemInField\": false,");
            sb.AppendLine("  \"generateItemInCoastFloat\": 0.0,");
            sb.AppendLine($"  \"weight\": {F(weight)},");
            sb.AppendLine($"  \"itemPrice\": {F(price)},");
            sb.AppendLine("  \"stackNumber\": 0,");
            sb.AppendLine("  \"craftRecipeItems\": [],");
            sb.AppendLine("  \"craftPlatform\": 0,");
            sb.AppendLine("  \"craftAudioType\": 0,");
            sb.AppendLine("  \"craftOutputNumber\": 1,");
            AppendRecipeArray(sb, "repairRecipeItems", new[] { (53, 1f) });
            sb.AppendLine($"  \"weaponType\": {weaponType},");
            sb.AppendLine($"  \"weaponSlotSize\": {weaponSlotSize},");
            sb.AppendLine($"  \"gunActionType\": {actionType},");
            sb.AppendLine($"  \"feedingType\": {feedingType},");
            sb.AppendLine("  \"exinjectShellMode\": 0,");
            sb.AppendLine("  \"isMechWeapon\": false,");
            sb.AppendLine($"  \"singleHand\": {(singleHand ? "true" : "false")},");
            sb.AppendLine("  \"isFlareGun\": false,");
            sb.AppendLine("  \"weaponOutline\": true,");
            sb.AppendLine($"  \"moveSpeedFloat\": {F(moveSpeed)},");
            sb.AppendLine($"  \"hp\": {F(hp)},");
            sb.AppendLine($"  \"damage\": {F(damage)},");
            sb.AppendLine($"  \"fireRange\": {F(range)},");
            sb.AppendLine($"  \"noiseRange\": {F(noise)},");
            sb.AppendLine($"  \"bulletForce\": {F(force)},");
            sb.AppendLine($"  \"bulletSpeed\": {F(speed)},");
            sb.AppendLine($"  \"fireAngle\": {F(angle)},");
            sb.AppendLine($"  \"bulletNumber\": {bulletCount},");
            sb.AppendLine($"  \"fireInterval\": {F(interval)},");
            sb.AppendLine($"  \"recoilIntensity\": {F(recoil)},");
            sb.AppendLine($"  \"reloadTime\": {F(reloadTime)},");
            sb.AppendLine($"  \"smokeParticleNumber\": {smoke},");
            sb.AppendLine($"  \"temperaturePerShot\": {F(tempPerShot)},");
            sb.AppendLine($"  \"ammoPlusOne\": {(ammoPlusOne ? "true" : "false")},");
            int safeShellId = shellId == 0 ? -1 : shellId;
            sb.AppendLine($"  \"ammoId\": {ammoId},");
            sb.AppendLine($"  \"shellId\": {safeShellId},");
            sb.AppendLine($"  \"defaultMagazineId\": {defaultMagId},");
            sb.AppendLine($"  \"magazineSize\": {magSize},");
            sb.AppendLine("  \"shellExinjectionForceFloat\": 1.2,");
            sb.AppendLine("  \"liquidAmmoItemID\": 0,");
            sb.AppendLine("  \"extraLiquidAmmoItemIDAry\": [],");
            sb.AppendLine("  \"liquidCapacity\": 0.0,");
            sb.AppendLine("  \"batteryEnergyPerSec\": 0.0,");
            sb.AppendLine("  \"isAirPowerd\": false,");
            sb.AppendLine("  \"airPressure_redZoneSize\": 0.0,");
            sb.AppendLine("  \"airPressure_yellowZoneSize\": 0.0,");
            sb.AppendLine("  \"airPressure_greenZoneSize\": 0.0,");
            sb.AppendLine("  \"airPressure_chargeZoneSize\": 0.0,");
            sb.AppendLine($"  \"weaponHandHeightOffset\": {F(rig.WeaponHandHeightOffset)},");
            sb.AppendLine($"  \"weaponHandOffsetRange\": {F(rig.WeaponHandOffsetRange)},");
            sb.AppendLine($"  \"leftHandOffsetRange\": {F(rig.LeftHandOffsetRange)},");
            sb.AppendLine($"  \"leftHandHeightOffset\": {F(rig.LeftHandHeightOffset)},");
            sb.AppendLine("  \"movingPartRange\": 0.18,");
            sb.AppendLine($"  \"spriteOffset_x\": {F(rig.SpriteX)},");
            sb.AppendLine($"  \"spriteOffset_y\": {F(rig.SpriteY)},");
            sb.AppendLine($"  \"gunPointOffset_x\": {F(rig.GunPointX)},");
            sb.AppendLine($"  \"gunPointOffset_y\": {F(rig.GunPointY)},");
            sb.AppendLine($"  \"magazineOffset_x\": {F(rig.MagX)},");
            sb.AppendLine($"  \"magazineOffset_y\": {F(rig.MagY)},");
            sb.AppendLine($"  \"barrelOffset_x\": {F(rig.BarrelX)},");
            sb.AppendLine($"  \"barrelOffset_y\": {F(rig.BarrelY)},");
            sb.AppendLine($"  \"aimerOffset_x\": {F(rig.AimerX)},");
            sb.AppendLine($"  \"aimerOffset_y\": {F(rig.AimerY)},");
            sb.AppendLine($"  \"gunstockOffset_x\": {F(rig.StockX)},");
            sb.AppendLine($"  \"gunstockOffset_y\": {F(rig.StockY)},");
            sb.AppendLine("  \"hasMainGripBaseline\": true,");
            sb.AppendLine($"  \"mainGripBaselineY\": {F(rig.MainGripBaselineY)},");
            sb.AppendLine("  \"handPoseVersion\": 3,");
            sb.AppendLine($"  \"partModifiable_Barrel\": {(partModBarrel ? "true" : "false")},");
            sb.AppendLine($"  \"partModifiable_Aimer\": {(partModAimer ? "true" : "false")},");
            sb.AppendLine($"  \"partModifiable_Gunstock\": {(partModGunstock ? "true" : "false")},");
            sb.AppendLine($"  \"bulletPrefabName\": \"{EscapeJson(bulletPrefab)}\",");
            sb.AppendLine($"  \"fireClip\": \"{EscapeJson(fireClip)}\",");
            sb.AppendLine($"  \"fillingClip\": \"{EscapeJson(fillingClip)}\",");
            sb.AppendLine($"  \"reloadClip\": \"{EscapeJson(reloadClip)}\",");
            sb.AppendLine($"  \"reloadFinishedClip\": \"{EscapeJson(reloadFinClip)}\",");
            sb.AppendLine($"  \"boltActionClip\": \"{EscapeJson(boltActionClip)}\",");
            sb.AppendLine($"  \"fireClipVolume\": {F(fireClipVolume)},");
            sb.AppendLine($"  \"fireClipPitch\": {F(firePitch)},");
            sb.AppendLine("  \"fillingClipVolume\": 1.0,");
            sb.AppendLine("  \"fillingClipPitch\": 1.0,");
            sb.AppendLine("  \"reloadClipVolume\": 1.0,");
            sb.AppendLine("  \"reloadClipPitch\": 1.0,");
            sb.AppendLine("  \"reloadFinishedClipVolume\": 1.0,");
            sb.AppendLine("  \"reloadFinishedClipPitch\": 1.0,");
            sb.AppendLine("  \"boltActionClipVolume\": 1.0,");
            sb.AppendLine("  \"boltActionClipPitch\": 1.0,");
            AppendFinalRecipeArray(sb, "disassembleItems", disassembleItems);
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static void AppendRecipeArray(StringBuilder sb, string fieldName, (int id, float count)[] items)
        {
            AppendRecipeArrayCore(sb, fieldName, items, true);
        }

        private static void AppendFinalRecipeArray(StringBuilder sb, string fieldName, (int id, float count)[] items)
        {
            AppendRecipeArrayCore(sb, fieldName, items, false);
        }

        private static void AppendRecipeArrayCore(StringBuilder sb, string fieldName, (int id, float count)[] items, bool withTrailingComma)
        {
            string tailComma = withTrailingComma ? "," : "";
            if (items == null || items.Length == 0)
            {
                sb.AppendLine($"  \"{fieldName}\": []{tailComma}");
                return;
            }
            sb.AppendLine($"  \"{fieldName}\": [");
            for (int i = 0; i < items.Length; i++)
            {
                string comma = i < items.Length - 1 ? "," : "";
                sb.AppendLine($"    {{ \"itemId\": {items[i].id}, \"itemNumber\": {F(items[i].count)} }}{comma}");
            }
            sb.AppendLine($"  ]{tailComma}");
        }


        private static string BuildWeaponVector45Json() => BuildWeaponJson(
            GUID_GUN_VECTOR45, IdGunVector45, 64, 32, RIG_VECTOR45,
            ".45 短剑 Vector", "KRISS Vector .45 ACP",
            "采用 Kriss Super V 异步下沉后坐力系统的紧凑型冲锋枪，以近乎恐怖的 1150 发/分射速倾泻 .45 ACP 重弹头（快慢机支持单发 / 3连发 / 全自动），全面开放枪口、瞄具、可拆尾托与下挂导轨，近战停止力极强但对重甲乏力（高阶商业/军用搜刮）。",
            "Compact submachine gun using the Kriss Super V recoil-mitigation system with Semi / 3-Round Burst / Full-Auto selector and all 4 tactical attachment rails.",
            0.885f, 5, 3, 2.7f, 1680f,
            2, 0, 0,
            0.97f, 580f, 190f, 24f, 36f,
            95f, 295f, 3.5f, 1, 0.052f,
            0.14f, 1.9f, 28, 1.0f,
            107, 1007, IdMagVector33, 33,
            "45ACPBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (34, 2f), (35, 2f) });

        private static string BuildWeaponBenelliM4Json() => BuildWeaponJson(
            GUID_GUN_BENELLI_M4, IdGunBenelliM4, 96, 32, RIG_BENELLI_M4,
            "贝纳利 M4", "Benelli M4 Super 90",
            "采用双活塞导气自动系统的经典军用半自动战术霰弹枪，7+1 发管式弹仓配合可改装枪口（支持 Salvo 12 霰弹消音器）、光学瞄具、可拆枪托与下挂导轨，近战连喷火力凶猛可靠（高阶警/军用搜刮）。",
            "Gas-operated semi-automatic 12-gauge tactical shotgun with a 7+1 tubular magazine and full 4-slot tactical modularity (supports Salvo 12 suppressors and underbarrel grips/lights).",
            0.885f, 7, 3, 3.8f, 1580f,
            0, 1, 1,
            0.91f, 560f, 540f, 25f, 44f,
            40f, 290f, 7.8f, 20, 0.26f,
            0.34f, 2.6f, 55, 3.2f,
            100, 1000, 0, 7,
            "ShotgunBullet", "audio/fireClip.wav", 1.0f,
            "audio/fillingClip.wav", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (59, 2f), (35, 2f) });

        private static string BuildWeaponScarHJson() => BuildWeaponJson(
            GUID_GUN_SCAR_H, IdGunScarH, 96, 32, RIG_SCAR_H,
            "FN SCAR-H", "FN SCAR-H",
            "发射 7.62x51mm 全威力北约弹的特种部队重型战斗步枪，兼具 3 级高穿甲与扎实的单发毁伤；全面开放枪口、光学瞄具、可拆尾托与下挂导轨（支持两脚架与前握把），仅出现于高级军事搜刮点。",
            "Heavy special-forces battle rifle in 7.62x51mm NATO delivering level-3 armor penetration and full 4-slot modularity including heavy muzzle brakes and bipods.",
            0.905f, 7, 3, 3.7f, 2180f,
            2, 0, 0,
            0.89f, 620f, 335f, 48f, 52f,
            185f, 715f, 1.9f, 1, 0.098f,
            0.34f, 2.1f, 38, 2.0f,
            IdAmmo762x51, IdShell762x51, IdMagScar20, 20,
            "7.62mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 2f), (35, 2f) });

        private static string BuildWeaponSvdJson() => BuildWeaponJson(
            GUID_GUN_SVD, IdGunSvd, 112, 32, RIG_SVD,
            "SVD 德拉贡诺夫", "SVD Dragunov",
            "经典的半自动精确射手步枪，一体胡桃木镂空枪托锁定（不可拆托），开放枪口、俄系/通用光学瞄具与下挂两脚架/枪灯导轨；凭借 3 级穿甲与快速连狙节奏高效猎杀高威胁目标（高阶军区搜刮）。",
            "Classic 7.62x54mmR designated marksman rifle with a locked integral walnut thumbhole stock, supporting muzzles, optics (including PSO-1M2), and underbarrel bipods or lights.",
            0.915f, 8, 3, 4.3f, 2450f,
            2, 1, 0,
            0.86f, 540f, 480f, 62f, 56f,
            260f, 765f, 1.00f, 1, 0.28f,
            0.50f, 2.3f, 42, 2.8f,
            IdAmmo762x54r, IdShell762x54r, IdMagSvd10, 10,
            "300MagBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 2f), (35, 2f), (0, 1f) },
            partModGunstock: false);

        private static string BuildWeaponP90Json() => BuildWeaponJson(
            GUID_GUN_P90, IdGunP90, 64, 32, RIG_P90,
            "FN P90 冲锋枪", "FN P90 PDW",
            "无托一体化构型个人防卫穿甲微冲（枪托与下挂一体锁定，仅可改装枪口与顶部光学瞄具），顶置 50 发 5.7x28mm 弹匣具备 2 级穿甲性能，快慢机支持单发 / 3连发 / 全自动，扫射极其平稳（军警搜刮）。",
            "Bullpup 5.7x28mm PDW (integral monolithic stock & underbarrel; barrel & optic slots modifiable) with a 50-round top magazine, level-2 penetration, and Semi/3-Burst/Auto selector.",
            0.895f, 5, 3, 2.6f, 1820f,
            2, 0, 0,
            0.98f, 600f, 168f, 32f, 35f,
            52f, 590f, 2.4f, 1, 0.067f,
            0.12f, 2.2f, 24, 1.0f,
            IdAmmo57x28, IdShell57x28, IdMagP90_50, 50,
            "5.56mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (34, 3f), (35, 2f) },
            partModGunstock: false);

        private static string BuildWeaponAa12Json() => BuildWeaponJson(
            GUID_GUN_AA12, IdGunAa12, 96, 32, RIG_AA12,
            "AA-12 自动霰弹枪", "AA-12 Auto Shotgun",
            "采用恒定后坐缓冲与一体包覆玻璃钢机匣的开膛待击全自动霰弹枪（一体壳体锁死枪托与下挂，开放枪口 Salvo 12 与光学瞄具槽），20 发 12 号弹鼓连射倾泻毁灭弹幕（高阶军事/金库搜刮）。",
            "Open-bolt constant-recoil 12-gauge auto shotgun with monolithic polymer housing (barrel & optics modifiable; stock & underbarrel locked) fed by a 20-shell drum.",
            0.920f, 7, 3, 4.7f, 2380f,
            0, 0, 0,
            0.85f, 680f, 500f, 23f, 48f,
            38f, 275f, 8.6f, 20, 0.20f,
            0.24f, 2.5f, 52, 2.6f,
            100, 1000, IdMagAa12_20, 20,
            "ShotgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 2f), (34, 2f), (35, 2f) },
            ammoPlusOne: false, partModGunstock: false);

        private static string BuildWeaponAn94Json() => BuildWeaponJson(
            GUID_GUN_AN94, IdGunAn94, 96, 32, RIG_AN94,
            "AN-94 突击步枪", "AN-94 Abakan",
            "搭载滑轮延迟后坐系统的特种 5.45x39mm 突击步枪：自带不可拆卸的标志性 8 字双室斜向制退器（开放瞄具、PT-1 等可拆托及下挂导轨），快慢机切至 2 连发时双弹以 1800 发/分同轴同点精准飞出。",
            "Pulley-delayed 5.45x39mm assault rifle with a locked integral figure-8 brake (optics, stock, and underbarrel modifiable) delivering pinpoint co-axial 1800-RPM 2-round bursts.",
            0.900f, 7, 3, 3.85f, 2120f,
            2, 0, 0,
            0.90f, 560f, 232f, 44f, 44f,
            105f, 710f, 2.0f, 1, 0.10f,
            0.18f, 2.1f, 32, 1.5f,
            IdAmmo545x39, IdShell545x39, IdMagAn94_30, 30,
            "5.56mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 2f), (34, 1f), (35, 2f) },
            partModBarrel: false);

        private static string BuildWeaponAwmJson() => BuildWeaponJson(
            GUID_GUN_AWM, IdGunAwm, 112, 32, RIG_AWM,
            "AWM 狙击步枪", "Accuracy International AWM",
            "英军橄榄绿一体拇指孔底盘重型栓动狙击步枪（枪托锁定，开放重型枪口、高倍瞄具与下挂脚架/枪灯），使用 .300 马格南全威力弹与 5 发钢匣，具备 4 级穿甲与极低散布（稀有军区搜刮）。",
            "Olive-drab .300 WinMag bolt-action sniper on a locked thumbhole chassis (barrel, optics, and underbarrel bipod/light modifiable) with level-4 penetration.",
            0.930f, 8, 3, 6.5f, 2880f,
            2, 2, 0,
            0.82f, 520f, 780f, 78f, 66f,
            420f, 860f, 0.65f, 1, 0.85f,
            0.64f, 2.4f, 46, 4.2f,
            105, 1005, IdMagAwm_5, 5,
            "300MagBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 3f), (34, 1f), (35, 2f) },
            ammoPlusOne: true, boltActionClip: "audio/boltActionClip.wav", partModGunstock: false);

        private static string BuildWeaponPkmJson() => BuildWeaponJson(
            GUID_GUN_PKM, IdGunPkm, 112, 32, RIG_PKM,
            "PKM 重机枪", "PKM General-Purpose Machine Gun",
            "开膛待击的俄制 7.62x54mmR 通用重机枪（100 发绿铁弹链箱供弹，不+1发），原厂自带折叠钢制两脚架、速换重枪管与镂空木托（仅开放顶部瞄具槽），先天自带脚架稳定度与 3 级穿甲火力压制（军事禁区极稀有掉落）。",
            "Open-bolt Russian 7.62x54mmR GPMG fed by a 100-round belt box; integral folding steel bipod, quick-change barrel, and walnut stock (optics slot modifiable) deliver innate sustained-fire stability.",
            0.940f, 8, 3, 7.5f, 3680f,
            2, 0, 0,
            0.73f, 1040f, 345f, 50f, 58f,
            215f, 755f, 2.55f, 1, 0.092f,
            0.22f, 3.7f, 44, 2.0f,
            IdAmmo762x54r, IdShell762x54r, IdMagPkm_100, 100,
            "300MagBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 3f), (59, 3f), (35, 2f), (0, 1f) },
            ammoPlusOne: false, partModGunstock: false, partModBarrel: false);

        private static string BuildWeaponM240bJson() => BuildWeaponJson(
            GUID_GUN_M240B, IdGunM240b, 112, 32, RIG_M240B,
            "M240B 机枪", "M240B Medium Machine Gun",
            "开膛待击的美军 7.62x51mm NATO 通用机枪（100 发狼棕弹链袋供弹，不+1发），原厂重型折叠两脚架、速换重枪管与液压重托一体锁定（仅开放顶部瞄具槽），自带脚架稳定加成，耐久超高且连射紧密（军事禁区稀有掉落）。",
            "NATO open-bolt 7.62x51mm machine gun with a 100-round belt pouch; integral heavy folding bipod, quick-change barrel, and hydraulic stock (optics slot modifiable) ensure tight auto control.",
            0.942f, 8, 3, 8.8f, 3820f,
            2, 0, 0,
            0.70f, 1120f, 330f, 50f, 57f,
            195f, 745f, 2.25f, 1, 0.088f,
            0.19f, 3.5f, 42, 1.8f,
            IdAmmo762x51, IdShell762x51, IdMagM240b_100, 100,
            "7.62mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 3f), (59, 4f), (34, 1f), (35, 2f) },
            ammoPlusOne: false, partModGunstock: false, partModBarrel: false);

        private static string BuildWeaponM82a1Json() => BuildWeaponJson(
            GUID_GUN_M82A1, IdGunM82a1, 112, 32, RIG_M82A1,
            "巴雷特 M82A1", "Barrett M82A1",
            "采用枪管短后坐原理的 .50 BMG 半自动反器材重狙，一体钢制机匣与双室箭头制退器锁定（严禁加装任何消音器以免损毁枪机，开放顶部高倍瞄具与下挂 Harris 两脚架），10 发重型钢匣百米外半自动贯穿重甲（终局禁区极稀有掉落）。",
            "Short-recoil semi-auto .50 BMG anti-materiel rifle with locked steel receiver and integral dual-chevron brake (suppressors prohibited; optics & Harris bipod modifiable).",
            0.958f, 9, 3, 13.5f, 8200f,
            2, 1, 0,
            0.68f, 520f, 1680f, 102f, 94f,
            680f, 890f, 0.68f, 1, 0.55f,
            0.70f, 3.0f, 62, 5.0f,
            106, 1006, IdMagM82_10, 10,
            "50BMGBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 3f), (59, 4f), (35, 3f) },
            partModGunstock: false, partModBarrel: false);

        private static string BuildWeaponHk416Json() => BuildWeaponJson(
            GUID_GUN_HK416, IdGunHk416, 96, 32, RIG_HK416,
            "HK416 步枪", "Heckler & Koch HK416",
            "德制短行程活塞精锐 5.56x45mm 突击步枪，兼备 640 高耐久与 2 级穿甲性能，全面开放枪口、瞄具、可拆尾托与下挂导轨（快慢机支持单发 / 3连发 / 全自动），通用标准 5.56 弹匣及最高 60 发弹鼓（200 发弹链箱仅限 M249 专用）。",
            "Short-stroke piston 5.56x45mm tactical rifle with Semi / 3-Burst / Auto selector, full 4-slot modularity, and compatibility with standard 5.56 mags up to 60-rd drum (200-rd belt box is M249 only).",
            0.900f, 7, 3, 3.5f, 2260f,
            2, 0, 0,
            0.93f, 640f, 232f, 43f, 40f,
            94f, 705f, 1.95f, 1, 0.070f,
            0.14f, 1.9f, 30, 1.2f,
            102, 1002, IdMagHk416_30, 30,
            "5.56mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 2f), (34, 1f), (35, 2f) });

        private static string BuildWeaponMosinJson() => BuildWeaponJson(
            GUID_GUN_MOSIN, IdGunMosin, 112, 32, RIG_MOSIN,
            "莫辛-纳甘", "Mosin-Nagant M91/30",
            "修长整木樱桃红木枪身搭配直拉钢制枪栓的经典手动栓动步枪，内置 5 发固定弹仓逐发拇指压弹（全木枪身与枪口锁定，仅开放瞄具槽支持 PSO-1M2/LPVO/高倍狙击镜），发射 7.62x54mmR 弹爆发 3 级穿甲威能（民用/枪店即可寻获）。",
            "Solid cherry-wood bolt-action rifle with an internal 5-round 7.62x54mmR magazine; barrel, stock, and underbarrel locked (optics slot fits PSO-1M2/LPVO/sniper scopes).",
            0.800f, 8, 3, 4.0f, 1650f,
            2, 2, 1,
            0.86f, 640f, 590f, 74f, 60f,
            330f, 815f, 0.78f, 1, 0.72f,
            0.58f, 2.5f, 44, 3.6f,
            IdAmmo762x54r, IdShell762x54r, 0, 5,
            "300MagBullet", "audio/fireClip.wav", 1.0f,
            "audio/fillingClip.wav", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (59, 2f), (35, 1f), (0, 2f) },
            ammoPlusOne: false, boltActionClip: "audio/boltActionClip.wav", partModGunstock: false, partModBarrel: false);

        private static string BuildWeaponSksJson() => BuildWeaponJson(
            GUID_GUN_SKS, IdGunSks, 96, 32, RIG_SKS,
            "SKS 步枪", "SKS Semi-Auto Carbine",
            "一体蜂蜜实木托配亮银枪机与折叠刺刀的经典半自动步枪，内置 10 发 7.62x39mm 固定弹仓捡弹即用（一体木托、枪口与下挂刺刀位锁定，仅开放瞄具槽支持 OKP-7/PSO-1M2/LPVO），中距精准稳健且兼具 2 级穿甲。",
            "Classic semi-automatic carbine with integral honey-wood stock, folding bayonet, and internal 10-round 7.62x39mm magazine (optics slot only; supports OKP-7, PSO-1M2, and LPVO).",
            0.840f, 7, 3, 3.85f, 1480f,
            2, 1, 1,
            0.91f, 620f, 315f, 48f, 47f,
            160f, 640f, 1.55f, 1, 0.15f,
            0.21f, 3.5f, 34, 1.6f,
            104, 1004, 0, 10,
            "7.62mmBullet", "audio/fireClip.wav", 1.0f,
            "audio/fillingClip.wav", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (59, 2f), (35, 1f), (0, 2f) },
            ammoPlusOne: false, partModGunstock: false, partModBarrel: false);


        private static string BuildWeaponIndGaussRailJson() => BuildWeaponJson(
            GUID_GUN_IND_GAUSS_RAIL, IdGunIndGaussRail, 112, 32, RIG_IND_GAUSS_RAIL,
            "电磁高斯狙击步枪", "M-99 Gauss Rail Sniper",
            "【废土重工联动独占】依托多级高压线圈磁阻加速的电磁轨道狙击步枪，配专属 8 发钨芯磁轨弹匣（1350m/s / 5 级超穿甲 / 连锁电弧）。搭载绝地潜兵式手动蓄力超载系统：按紧左键蓄能松手轰出满载轨道破甲炮，点击右下角快慢机按钮切换「安全模式(75%不炸)」与「过载解禁(100%极威)」，过载满蓄后保留 0.80 秒临界反应窗！（支持瞄具、可拆托与专用磁轨助推线圈）。",
            "Electromagnetic rail sniper fed from a dedicated 8-round tungsten magazine (1350 m/s, level-5 AP, chain arcs) with Helldivers hold-to-charge & release fire: click the HUD fire-mode selector to toggle SAFE (75% cap) / UNSAFE (100% meltdown blast with 0.80s overload window).",
            0.988f, 9, 3, 6.8f, 6800f,
            2, 1, 0,
            0.84f, 950f, 1850f, 78f, 42f,
            460f, 1350f, 0.20f, 1, 0.78f,
            0.34f, 2.8f, 12, 2.8f,
            IdAmmoIndTungstenDart, -1, IdMagIndGauss8, 8,
            "RailgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (66, 2f), (61, 2f), (86, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: true, partModBarrel: true, partModAimer: true, hiddenItem: true, generateInRoom: false);

        private static string BuildWeaponIndMinigunVulcanJson() => BuildWeaponJson(
            GUID_GUN_IND_MINIGUN_VULCAN, IdGunIndMinigunVulcan, 112, 32, RIG_IND_MINIGUN_VULCAN,
            "火神六管转管机枪", "M134 Vulcan Rotary HMG",
            "【废土重工联动独占】电力驱动的六管 7.62x51mm 旋转加特林重机枪，高初速 3 级穿甲配灼热曳光弹雨倾泻火力，配专属 300 发联动电动供弹箱；高速旋转多管腰射结构全改装槽位永久锁定（无枪口/瞄具/枪托/下挂位）。",
            "Electric 6-barrel 7.62x51mm NATO rotary machine gun pouring level-3 AP tracer rounds from an exclusive 300-round powered drum; rotating hip-fire assembly locks all four attachment slots.",
            0.992f, 9, 4, 11.5f, 7800f,
            2, 0, 0,
            0.70f, 2400f, 255f, 44f, 72f,
            95f, 680f, 3.6f, 1, 0.040f,
            0.14f, 5.2f, 48, 0.55f,
            IdAmmo762x51, IdShell762x51, IdMagIndVulcan300, 300,
            "7.62mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (66, 3f), (61, 3f), (1082, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: false, partModBarrel: false, partModAimer: false, hiddenItem: true, generateInRoom: false);

        private static string BuildWeaponIndPulseLaserJson() => BuildWeaponJson(
            GUID_GUN_IND_PULSE_LASER, IdGunIndPulseLaser, 96, 32, RIG_IND_PULSE_LASER,
            "高能脉冲激光步枪", "AER-12 Pulse Laser Rifle",
            "【废土重工联动独占】使用快拆 40 发高能聚变脉冲电池匣的定向激光步枪（支持单发 / 3连发 / 全自动），发射炽亮青白脉冲激光束、3 级穿甲、极低后坐与低噪音；聚焦发射口锁定，开放可拆托、下挂握把/枪灯（禁脚架）与中近程光学瞄具（禁高倍狙击镜）。",
            "Directed-energy pulse rifle in Semi / 3-Burst / Auto fed by a detachable 40-round fusion battery magazine firing searing cyan laser beams with level-3 AP and ultra-low recoil; fixed emitter nozzle, modular stock/foregrip/lights (no bipod) & CQB/mid optics.",
            0.988f, 7, 3, 4.2f, 6400f,
            2, 0, 0,
            0.93f, 1150f, 385f, 56f, 18f,
            35f, 1600f, 0.30f, 1, 0.090f,
            0.04f, 2.4f, 4, 1.3f,
            IdAmmoIndFusionCell, -1, IdMagIndLaser40, 40,
            "RailgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (66, 2f), (28, 2f), (86, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: true, partModBarrel: false, partModAimer: true, hiddenItem: true, generateInRoom: false);

        private static string BuildWeaponIndAcidThrowerJson() => BuildWeaponJson(
            GUID_GUN_IND_ACID_THROWER, IdGunIndAcidThrower, 96, 32, RIG_IND_ACID_THROWER,
            "高压强酸喷射器", "Corrosive Bio-Acid Projector",
            "【废土重工联动独占】汲取腐蚀腺体催化技术打造的生化强酸喷射器，下挂快拆 25 发高压生物强酸压力罐，每次喷射 6 股高压腐蚀液束（2 级穿甲 + 地上残留腐蚀酸池 + 最多 3 层持续融甲酸蚀剧毒）；防爆喷嘴与压力罐位锁定（仅开放可拆托与反射/热感/激光瞄具）。",
            "Pressurized corrosive bio-acid projector fed by a detachable 25-round pressurized acid tank spraying 6 acid streams (level-2 AP) that burst into corrosive ground pools and stacking DoT melts; barrel & underbarrel locked (stock & CQB/thermal optics open).",
            0.985f, 7, 3, 5.6f, 5800f,
            0, 0, 0,
            0.88f, 980f, 165f, 16.5f, 24f,
            28f, 300f, 3.5f, 1, 0.115f,
            0.04f, 3.0f, 0, 0.9f,
            IdAmmoIndBioAcidCan, -1, IdMagIndAcid25, 25,
            "ShotgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (59, 3f), (61, 2f), (1205, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: true, partModBarrel: false, partModAimer: true, hiddenItem: true, generateInRoom: false);

        // ===================== Stage 2B 新增 11 把枪械 JSON 构造 =====================

        private static string BuildWeaponDeagle50Json() => BuildWeaponJson(
            GUID_GUN_DEAGLE50, IdGunDeagle50, 48, 32, RIG_DEAGLE50,
            "沙漠之鹰 .50 AE", "Desert Eagle .50 AE",
            "气动活塞导气式重型马格南大口径手枪，使用 7 发 .50 AE 钢制弹匣，可装入手枪副武器槽；单发停止作用惊人、穿轻甲如无物，可配微型红点、战术制退与枪灯（固定手枪握把不可换托；枪店/警备/军事搜刮）。",
            "Gas-operated heavy magnum handgun chambered in .50 AE (7-round steel mag) fitting the sidearm pistol slot with massive stopping power and optics/muzzle/rail support.",
            0.880f, 3, 2, 1.95f, 1480f,
            1, 1, 0,
            1.02f, 520f, 295f, 30f, 44f,
            125f, 540f, 1.85f, 1, 0.24f,
            0.42f, 1.85f, 24, 2.2f,
            IdAmmo50Ae, IdShell50Ae, IdMagDeagle_7, 7,
            "45ACPBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (59, 2f), (35, 1f) },
            ammoPlusOne: true, boltActionClip: "", partModGunstock: false, partModBarrel: true, partModAimer: true,
            hiddenItem: false, generateInRoom: true, weaponSlotSize: 0, singleHand: false);

        private static string BuildWeaponFivesevenJson() => BuildWeaponJson(
            GUID_GUN_FIVESEVEN, IdGunFiveseven, 48, 32, RIG_FIVESEVEN,
            "FN Five-seveN", "FN Five-seveN 5.7mm",
            "发射 5.7×28mm 超高速尖头穿甲手枪弹的特战半自动手枪（可装入手枪副武器槽），标配 20 发超轻聚合长匣，射速快、后坐柔顺且具备 2 级破甲能力，兼容微红点、手枪消音器与下挂激光（民用枪店与警备/军事区搜刮）。",
            "Lightweight polymer sidearm firing high-velocity armor-piercing 5.7x28mm ammunition from a 20-round magazine (fits pistol slot; supports RMR/Suppressor/Light).",
            0.870f, 3, 2, 0.78f, 1320f,
            1, 1, 0,
            1.04f, 560f, 155f, 34f, 32f,
            58f, 680f, 1.45f, 1, 0.12f,
            0.14f, 1.65f, 16, 1.2f,
            IdAmmo57x28, IdShell57x28, IdMagFiveseven_20, 20,
            "5.56mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (34, 2f), (35, 1f) },
            ammoPlusOne: true, boltActionClip: "", partModGunstock: false, partModBarrel: true, partModAimer: true,
            hiddenItem: false, generateInRoom: true, weaponSlotSize: 0, singleHand: false);

        private static string BuildWeaponKar98kJson() => BuildWeaponJson(
            GUID_GUN_KAR98K, IdGunKar98k, 112, 32, RIG_KAR98K,
            "Kar98k 毛瑟步枪", "Mauser Kar98k",
            "二战经典毛瑟旋转后拉式栓动步枪，内置 5 发 7.62×51mm 固定弹仓（吃满 6 段式拉栓回膛与逐发压弹动画），单发穿甲致死率极高；一体实木枪身锁托与下挂，保留瞄具与枪口改装位（民居与旧兵站搜刮）。",
            "Classic WWII Mauser bolt-action rifle with internal 5-round 7.62x51mm magazine, full 6-stage bolt cycling, strong 3-level armor penetration, optics & barrel mount.",
            0.820f, 8, 3, 3.95f, 1520f,
            2, 2, 1,
            0.88f, 660f, 630f, 76f, 62f,
            345f, 830f, 0.72f, 1, 0.74f,
            0.56f, 2.4f, 42, 3.4f,
            IdAmmo762x51, IdShell762x51, 0, 5,
            "300MagBullet", "audio/fireClip.wav", 1.0f,
            "audio/fillingClip.wav", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (59, 2f), (35, 1f), (0, 2f) },
            ammoPlusOne: false, boltActionClip: "audio/boltActionClip.wav", partModGunstock: false, partModBarrel: true, partModAimer: true);

        private static string BuildWeaponKsg12Json() => BuildWeaponJson(
            GUID_GUN_KSG12, IdGunKsg12, 64, 32, RIG_KSG12,
            "KSG-12 双管霰弹枪", "Kel-Tec KSG-12",
            "紧凑无托双并联储弹管泵动战术霰弹枪，内置 14 发 12 号霰弹大容弹仓，触发真实二级泵动前护木滑套动效；每次喷射 16 颗高密钢珠（近距杀伤极强），支持 12G 消音/喉缩、红点全息与下挂握把枪灯（警备与军事区搜刮）。",
            "Bullpup dual-tube 12-gauge pump-action shotgun holding 14 internal shells with animated forend pump cycling, tight 16-pellet pattern, Salvo 12 / Choke, optics & grip mount.",
            0.880f, 5, 3, 3.15f, 1780f,
            0, 2, 1,
            0.95f, 640f, 590f, 24f, 46f,
            45f, 295f, 7.2f, 16, 0.56f,
            0.38f, 3.1f, 50, 2.8f,
            100, 1000, 0, 14,
            "ShotgunBullet", "audio/fireClip.wav", 1.0f,
            "audio/fillingClip.wav", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (34, 2f), (59, 2f) },
            ammoPlusOne: true, boltActionClip: "audio/boltActionClip.wav", partModGunstock: false, partModBarrel: true, partModAimer: true);

        private static string BuildWeaponQbz191Json() => BuildWeaponJson(
            GUID_GUN_QBZ191, IdGunQbz191, 96, 32, RIG_QBZ191,
            "QBZ-191 战术步枪", "QBZ-191 Assault Rifle",
            "短行程活塞导气制式精确突击步枪，发射全新专属 5.8×42mm 高初速钢芯弹（30 发华夫格弯匣，支持单发 / 3连发 / 全自动），枪口稳、低后坐、弹道平直且 2 级破甲；持续连射后会触发护木散热孔灼红溢光！全面开放全 4 槽模块化改装。",
            "Short-stroke piston tactical assault rifle chambered in high-velocity 5.8x42mm (30-rd waffle mag, Semi/3-Burst/Auto) with glowing handguard heat vents during sustained fire and full 4-slot modularity.",
            0.905f, 7, 3, 3.45f, 2340f,
            2, 0, 0,
            0.94f, 680f, 255f, 46f, 41f,
            115f, 760f, 1.55f, 1, 0.078f,
            0.13f, 1.95f, 26, 1.25f,
            IdAmmo58x42, IdShell58x42, IdMagQbz191_30, 30,
            "5.56mmBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 2f), (34, 2f), (35, 2f) },
            ammoPlusOne: true, boltActionClip: "", partModGunstock: true, partModBarrel: true, partModAimer: true);

        private static string BuildWeaponUmp45Json() => BuildWeaponJson(
            GUID_GUN_UMP45, IdGunUmp45, 64, 32, RIG_UMP45,
            "HK UMP45 冲锋枪", "HK UMP45 .45 SMG",
            "冷硬德系闭膛自由枪机重火力冲锋枪（25 发 .45 ACP 直匣），内置「单发 / 精密 2 连发 / 全自动」三档快慢机，射速稳重低沉、单发肉击停止力优异，全开放枪口/光学/拆托与下挂配件槽（警局与军用搜刮）。",
            "Heavy .45 ACP SMG with 25-round straight mag featuring Semi / controlled 2-Round Burst / Auto fire selector, crisp recoil control, and full 4-slot modularity.",
            0.865f, 5, 3, 2.35f, 1560f,
            2, 0, 0,
            0.98f, 600f, 215f, 28f, 36f,
            82f, 360f, 2.8f, 1, 0.098f,
            0.16f, 1.85f, 22, 1.1f,
            107, 1007, IdMagUmp45_25, 25,
            "45ACPBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 1f), (34, 2f), (35, 2f) },
            ammoPlusOne: true, boltActionClip: "", partModGunstock: true, partModBarrel: true, partModAimer: true);

        private static string BuildWeaponRpg7Json() => BuildWeaponJson(
            GUID_GUN_RPG7, IdGunRpg7, 128, 40, RIG_RPG7,
            "RPG-7 单兵火箭筒", "RPG-7 Rocket Launcher",
            "肩扛式反装甲单兵火箭发射筒，发射 PG-7V 破甲高爆火箭弹（单发装填）；发射瞬间产生真实管尾高温背喷气浪且武器外观实时切换为空筒状态（装弹恢复实弹头）；命中触发 5 级破甲核心高爆范围轰杀！（全改装槽锁定，军事禁区与空投获取）。",
            "Iconic shoulder-fired single-shot anti-armor launcher firing PG-7V HEAT rockets with rear backblast jet, live loaded/empty visual barrel swap, and devastating level-5 AP blast radius.",
            0.952f, 8, 3, 6.4f, 5400f,
            2, 1, 1,
            0.78f, 750f, 2600f, 68f, 92f,
            450f, 160f, 1.50f, 1, 1.10f,
            0.78f, 3.2f, 65, 4.5f,
            IdAmmoPg7vRocket, -1, 0, 1,
            "50BMGBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 2f), (59, 4f), (35, 2f), (0, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: false, partModBarrel: false, partModAimer: false);

        private static string BuildWeaponNtw20Json() => BuildWeaponJson(
            GUID_GUN_NTW20, IdGunNtw20, 112, 32, RIG_NTW20,
            "NTW-20 反器材炮狙", "Denel NTW-20 20mm",
            "南非 20×82mm 机炮口径重型反器材栓动狙击炮（3 发侧插厚钢弹匣 + 重金属拉栓），5 级绝对穿甲破障，弹丸命中瞬间引爆 20mm 高爆破片次生溅射！一体重制退枪口与大框架枪托锁定，开放高倍狙击瞄具与重型脚架/枪灯位（军事禁区与金库终极搜刮）。",
            "20x82mm bolt-action anti-materiel cannon sniper fed by 3-round steel side magazines with level-5 armor penetration and explosive HE-frag impact splash (supports high-power optics and heavy bipod).",
            0.965f, 9, 4, 16.5f, 9200f,
            2, 2, 0,
            0.64f, 680f, 2450f, 110f, 98f,
            620f, 960f, 0.50f, 1, 0.92f,
            0.85f, 3.4f, 68, 5.5f,
            IdAmmo20x82mm, IdShell20x82, IdMagNtw20_3, 3,
            "50BMGBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (61, 4f), (59, 5f), (35, 3f) },
            ammoPlusOne: true, boltActionClip: "audio/boltActionClip.wav", partModGunstock: false, partModBarrel: false, partModAimer: true, fireClipVolume: 1.18f);

        private static string BuildWeaponIndPlasmaPlx9Json() => BuildWeaponJson(
            GUID_GUN_IND_PLASMA_PLX9, IdGunIndPlasmaPlx9, 112, 32, RIG_IND_PLASMA_PLX9,
            "PLX-9 重型等离子炮", "PLX-9 Heavy Plasma Cannon",
            "【废土重工联动独占】磁约束核聚变电浆炮（12 发蓄能电浆匣），搭载绝地潜兵式手动蓄力超载系统：按紧左键蓄能松手轰出毁天灭地的 5 级熔甲等离子冲击波！点击右下角快慢机按钮切换「安全模式(75%不炸)」与「过载解禁(100%极威)」，全满后保留 0.80 秒临界红警反应窗，超时不松手将炸膛重创自身！（支持全 4 槽军工模块化改装）。",
            "Heavy fusion plasma cannon with Helldivers-style hold-to-charge & release fire: click the HUD fire-mode selector to toggle SAFE (75% cap) / UNSAFE (100% meltdown blast) with a 0.80s red-alert reaction window before catastrophic overload detonation.",
            0.990f, 9, 3, 7.6f, 7600f,
            2, 1, 0,
            0.80f, 1080f, 1380f, 66f, 48f,
            320f, 720f, 0.45f, 1, 0.72f,
            0.36f, 3.0f, 18, 3.0f,
            IdAmmoIndPlasmaCore, -1, IdMagIndPlasma12, 12,
            "RailgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (66, 2f), (61, 3f), (86, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: true, partModBarrel: true, partModAimer: true, hiddenItem: true, generateInRoom: false);

        private static string BuildWeaponIndArcCannonJson() => BuildWeaponJson(
            GUID_GUN_IND_ARC_CANNON, IdGunIndArcCannon, 96, 32, RIG_IND_ARC_CANNON,
            "ARC-7 磁暴电弧枪", "ARC-7 Arc-Storm Thrower",
            "【废土重工联动独占】使用 24 发电容匣驱动的连锁高压磁暴投射枪：击发后释放粗烈蓝白电弧光束，命中首名丧尸自动在周围敌群间连锁跳跃 3~4 次并附加感电麻痹减速！待机即带高频高压电极游走火花，开放全 4 槽军工改装。",
            "Chain-lightning arc projector powered by 24-round capacitor magazines that chains high-voltage discharges across 3-4 nearby targets with electrify stun and animated idle electrode sparks.",
            0.989f, 7, 3, 4.8f, 6900f,
            2, 1, 0,
            0.90f, 1100f, 420f, 38f, 32f,
            160f, 1200f, 0.65f, 1, 0.36f,
            0.12f, 2.6f, 8, 1.5f,
            IdAmmoIndArcCap, -1, IdMagIndArc24, 24,
            "RailgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (66, 2f), (28, 3f), (86, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: true, partModBarrel: true, partModAimer: true, hiddenItem: true, generateInRoom: false);

        private static string BuildWeaponIndThermiteFlamerJson() => BuildWeaponJson(
            GUID_GUN_IND_THERMITE_FLAMER, IdGunIndThermiteFlamer, 96, 32, RIG_IND_THERMITE_FLAMER,
            "“炎狱”铝热喷射器", "Hellfire Thermite Projector",
            "【废土重工联动独占】搭载 40 发双联铝热燃料凝胶罐的高压烈焰喷射武器，喷口常驻常燃三帧跳动引火苗！持续扫射令前部散热套管逐级赤红发烫，并在地面留下暴雨亦无法熄灭的高温铝热熔岩火池（灼伤丧尸 + 强燃烧持续伤害）；双燃料笼占用下挂，其余枪口/光学/拆托开放。",
            "Heavy pressurized thermite projector fed by 40-rd dual fuel packs featuring animated pilot flame, 3-stage glowing barrel heat glow, and rain-proof scorching thermite ground pools.",
            0.988f, 7, 3, 5.9f, 6600f,
            0, 0, 0,
            0.86f, 1020f, 195f, 18.5f, 30f,
            32f, 320f, 3.0f, 1, 0.095f,
            0.04f, 3.1f, 0, 1.4f,
            IdAmmoIndThermiteFuel, -1, IdMagIndThermite40, 40,
            "ShotgunBullet", "audio/fireClip.wav", 1.0f,
            "", "audio/reloadClip.wav", "audio/reloadFinishedClip.wav",
            new[] { (59, 3f), (61, 2f), (66, 1f) },
            ammoPlusOne: false, boltActionClip: "", partModGunstock: true, partModBarrel: true, partModAimer: true, hiddenItem: true, generateInRoom: false);

    }

    internal static class BurstFireController
    {
        private struct BurstState
        {
            public int ShotsRemaining;
            public int Mode;
            public float Interval;
            public float NextShotTime;
            public float DamageMultiplier;
            public IntPtr WeaponDataPtr;
        }

        private struct AppliedModeRecord
        {
            public int Mode;
            public float AccMul;
            public float RecMul;
            public float LastAcc;
            public float LastRec;
        }

        private static readonly Dictionary<IntPtr, BurstState> _activeBursts = new Dictionary<IntPtr, BurstState>();
        private static readonly Dictionary<IntPtr, AppliedModeRecord> _appliedModeScales = new Dictionary<IntPtr, AppliedModeRecord>();
        private static Sprite _b2SemiSprite;
        private static Sprite _b2BurstSprite;
        private static Sprite _b2AutoSprite;
        private static Sprite _b3SemiSprite;
        private static Sprite _b3BurstSprite;
        private static Sprite _b3AutoSprite;
        private static Sprite _chargeSafeSprite;
        private static Sprite _chargeUnsafeSprite;

        private static IntPtr _pendingClickWeaponPtr = IntPtr.Zero;
        private static int _pendingClickPrevMode = -1;

        private static IntPtr _pendingShotPtr = IntPtr.Zero;
        private static int _pendingShotPreAmmo;
        private static float _pendingShotSavedAcc;
        private static float _pendingShotSavedRec;
        private static float _pendingShotPreRecoilFloat;
        private static float _pendingShotPreAimOff;
        private static float _pendingShotPreAimTemp;
        private static float _pendingShotPreLastFireEffectTime;
        private static float _pendingShotPreRecoilGainFactor;
        private static bool _pendingShotModified;
        private static int _pendingShotMode;
        private static float _pendingShotDmgMul = 1f;

        private static bool _an94CaptureShot1Direction;
        private static bool _an94ApplyShot2Direction;
        private static IntPtr _an94LockedWeaponPtr = IntPtr.Zero;
        private static Vector3 _an94LockedRight;
        private static bool _an94LockedValid;
        private static float _an94LockedTime;

        internal static bool IsFiringBurstFollowUp { get; private set; }

        internal static bool SupportsBurstMode(BasicRangedWeapon weapon, out int burstMode)
        {
            burstMode = 0;
            if (!ZedArsenalPlugin.CfgEnableSelectFireBurstSystem.Value || weapon == null) return false;
            var attr = weapon.weaponAttr;
            if (attr == null) return false;

            int id = attr.itemId;
            if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunAn94) && id == Phase2PilotContent.IdGunAn94) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunUmp45) && id == Phase2PilotContent.IdGunUmp45))
            {
                burstMode = 2;
                return true;
            }
            if ((Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunHk416) && id == Phase2PilotContent.IdGunHk416) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunP90) && id == Phase2PilotContent.IdGunP90) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunVector45) && id == Phase2PilotContent.IdGunVector45) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunQbz191) && id == Phase2PilotContent.IdGunQbz191) ||
                (Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunIndPulseLaser) && id == Phase2PilotContent.IdGunIndPulseLaser) ||
                id == 402 || id == 403 || id == 408 || id == 416)
            {
                burstMode = 3;
                return true;
            }
            return false;
        }

        internal static int GetWeaponFireMode(BasicRangedWeapon weapon)
        {
            if (weapon == null) return 0;
            var wd = weapon.weaponData;
            if (wd == null || wd.properties == null || wd.properties.Length <= 4)
            {
                return weapon.fullAuto ? 1 : 0;
            }

            float raw = wd.properties[4];
            int rounded = Mathf.RoundToInt(raw);
            if ((rounded == 2 || rounded == 3) && SupportsBurstMode(weapon, out int burstMode) && rounded == burstMode)
            {
                return rounded;
            }
            if (Mathf.Approximately(raw, 1f) || rounded == 1)
            {
                return 1;
            }
            return 0;
        }

        internal static void SetWeaponItemFireMode(ItemData weaponData, int mode)
        {
            if (weaponData == null) return;
            try { ItemManager.EnsureRangedWeaponProperties(weaponData); } catch { }
            if (weaponData.properties != null && weaponData.properties.Length > 4)
            {
                weaponData.properties[4] = (float)mode;
            }
        }

        private static bool IsLocalPlayerWeapon(BasicRangedWeapon weapon)
        {
            if (weapon == null || weapon.character == null) return false;
            var gc = GameController.instance;
            if (gc == null || gc.playerCharacter == null) return false;
            return weapon.character.Pointer == gc.playerCharacter.Pointer;
        }

        private static void GetFireModeScales(BasicRangedWeapon weapon, out int mode, out float accMul, out float recMul)
        {
            mode = GetWeaponFireMode(weapon);
            if (mode == 2)
            {
                // AN-94 1800 RPM 2-round hyper-burst: ultra-tight aiming cone before recoil hits
                accMul = 0.15f;
                recMul = 0.55f;
            }
            else if (mode == 3)
            {
                // 3-round controlled burst: 42% tighter spread cone, 28% softer recoil climb
                accMul = 0.58f;
                recMul = 0.72f;
            }
            else if (mode == 0 &&
                     (SupportsBurstMode(weapon, out _) ||
                      (weapon.weaponAttr != null && weapon.weaponAttr.gunActionType == ItemAttr_RangedWeapon.ActionType.FullAuto)))
            {
                // Semi-auto precision tap on select-fire / automatic weapons
                accMul = 0.65f;
                recMul = 0.78f;
            }
            else
            {
                accMul = 1.0f;
                recMul = 1.0f;
            }
        }

        internal static void ApplyFireModeAttrMultipliers(BasicRangedWeapon weapon)
        {
            if (!ZedArsenalPlugin.CfgEnableSelectFireBurstSystem.Value || weapon == null) return;
            if (_pendingShotModified && weapon.Pointer == _pendingShotPtr) return;
            if (IsFiringBurstFollowUp) return;

            GetFireModeScales(weapon, out int mode, out float accMul, out float recMul);
            IntPtr ptr = weapon.Pointer;

            float baseAcc = weapon.accuracyFloat;
            float baseRec = weapon.recoilIntensityFloat;
            if (_appliedModeScales.TryGetValue(ptr, out var prev))
            {
                bool sameAcc = Mathf.Abs(baseAcc - prev.LastAcc) <= 0.0005f;
                bool sameRec = Mathf.Abs(baseRec - prev.LastRec) <= 0.0005f;
                if (prev.Mode == mode && sameAcc && sameRec)
                {
                    return;
                }
                if (sameAcc && prev.AccMul > 0.001f) baseAcc /= prev.AccMul;
                if (sameRec && prev.RecMul > 0.001f) baseRec /= prev.RecMul;
            }

            float nextAcc = baseAcc * accMul;
            float nextRec = baseRec * recMul;
            weapon.accuracyFloat = nextAcc;
            weapon.recoilIntensityFloat = nextRec;

            if (_appliedModeScales.Count > 256) _appliedModeScales.Clear();
            _appliedModeScales[ptr] = new AppliedModeRecord
            {
                Mode = mode,
                AccMul = accMul,
                RecMul = recMul,
                LastAcc = nextAcc,
                LastRec = nextRec
            };
        }

        internal static void OnAfterInitWeaponAttrs(BasicRangedWeapon weapon) => ApplyFireModeAttrMultipliers(weapon);

        internal static void OnAfterRefreshWeaponAttrs(BasicRangedWeapon weapon) => ApplyFireModeAttrMultipliers(weapon);

        internal static void CancelBurst(BasicRangedWeapon weapon)
        {
            if (weapon != null && weapon.Pointer == _an94LockedWeaponPtr)
            {
                _an94CaptureShot1Direction = false;
                _an94ApplyShot2Direction = false;
                _an94LockedValid = false;
            }
            if (weapon == null || _activeBursts.Count == 0) return;
            _activeBursts.Remove(weapon.Pointer);
        }

        internal static void OnAfterRangedWeaponInfoRefresh(RangedWeaponInfoPanel panel)
        {
            if (panel == null || panel.weapon == null || panel.weapon.weaponAttr == null) return;
            if (ArsenalDynamicWeaponsV2Controller.IsHelldiverChargeEnabled &&
                ArsenalDynamicWeaponsV2Controller.IsHelldiverChargeWeaponId(panel.weapon.weaponAttr.itemId))
            {
                if (panel.autofirePropertyParent != null && !panel.autofirePropertyParent.activeSelf)
                {
                    panel.autofirePropertyParent.SetActive(true);
                }
                OnAfterRefreshAutoFireButton(panel);
            }
        }

        internal static bool OnBeforeAutoFireClick(RangedWeaponInfoPanel panel)
        {
            _pendingClickWeaponPtr = IntPtr.Zero;
            _pendingClickPrevMode = -1;
            if (panel == null || panel.weapon == null) return true;

            var attr = panel.weapon.weaponAttr;
            if (attr != null && ArsenalDynamicWeaponsV2Controller.IsHelldiverChargeEnabled &&
                ArsenalDynamicWeaponsV2Controller.IsHelldiverChargeWeaponId(attr.itemId))
            {
                ArsenalDynamicWeaponsV2Controller.ToggleFireSafetyMode(panel.weapon);
                OnAfterRefreshAutoFireButton(panel);
                return false;
            }

            _pendingClickWeaponPtr = panel.weapon.Pointer;
            _pendingClickPrevMode = GetWeaponFireMode(panel.weapon);
            return true;
        }

        internal static void OnAfterAutoFireClick(RangedWeaponInfoPanel panel)
        {
            IntPtr targetPtr = _pendingClickWeaponPtr;
            int prevMode = _pendingClickPrevMode;
            _pendingClickWeaponPtr = IntPtr.Zero;
            _pendingClickPrevMode = -1;

            if (panel == null || panel.weapon == null || targetPtr == IntPtr.Zero) return;
            var weapon = panel.weapon;
            if (weapon.Pointer != targetPtr) return;

            if (SupportsBurstMode(weapon, out int burstMode))
            {
                int nextMode;
                if (prevMode == 0) nextMode = burstMode;
                else if (prevMode == burstMode) nextMode = 1;
                else if (prevMode == 1) nextMode = 0;
                else nextMode = burstMode;

                SetWeaponItemFireMode(weapon.weaponData, nextMode);
                CancelBurst(weapon);
                try { panel.RefreshAutoFireButton(); } catch { }
            }

            try
            {
                weapon.InitWepaonAttrs();
                weapon.RefreshWeaponAttrs();
            }
            catch { }
        }

        internal static void OnAfterRefreshAutoFireButton(RangedWeaponInfoPanel panel)
        {
            if (panel == null || panel.weapon == null || panel.autofireImage == null) return;

            var attr = panel.weapon.weaponAttr;
            if (attr != null && ArsenalDynamicWeaponsV2Controller.IsHelldiverChargeEnabled &&
                ArsenalDynamicWeaponsV2Controller.IsHelldiverChargeWeaponId(attr.itemId))
            {
                bool isUnsafe = ArsenalDynamicWeaponsV2Controller.IsWeaponUnsafeMode(panel.weapon.weaponData);
                Sprite cSp = GetOrLoadChargeSelectorSprite(isUnsafe, panel.semiAutoSprite);
                if (cSp != null)
                {
                    panel.autofireImage.sprite = cSp;
                }
                return;
            }

            if (!SupportsBurstMode(panel.weapon, out int burstMode)) return;

            int mode = GetWeaponFireMode(panel.weapon);
            Sprite refSp = mode == 1 ? panel.fullAutoSprite : panel.semiAutoSprite;
            Sprite sp = GetOrLoadSelectorSprite(burstMode, mode, refSp);
            if (sp != null)
            {
                panel.autofireImage.sprite = sp;
            }
        }

        private static Sprite GetOrLoadChargeSelectorSprite(bool isUnsafe, Sprite refSprite)
        {
            Sprite cached = isUnsafe ? _chargeUnsafeSprite : _chargeSafeSprite;
            if (cached != null) return cached;

            string file = isUnsafe ? "hud_firemode_charge_unsafe.png" : "hud_firemode_charge_safe.png";
            string assetsDir = Phase2PilotContent.ResolveAssetsDirPath();
            string fullPath = Path.Combine(assetsDir, file);
            int ppu = (refSprite != null && refSprite.pixelsPerUnit >= 8f)
                ? Mathf.RoundToInt(refSprite.pixelsPerUnit)
                : 32;

            Sprite sp = Phase2PilotContent.LoadPngSprite(fullPath, ppu, new Vector2(0.5f, 0.5f));
            if (sp != null)
            {
                try
                {
                    if (sp.texture != null && refSprite != null && refSprite.texture != null)
                    {
                        sp.texture.filterMode = refSprite.texture.filterMode;
                    }
                }
                catch { }

                if (isUnsafe) _chargeUnsafeSprite = sp;
                else _chargeSafeSprite = sp;
            }
            return sp;
        }

        private static Sprite GetOrLoadSelectorSprite(int burstMode, int fireMode, Sprite refSprite)
        {
            Sprite cached;
            string file;
            if (burstMode == 2)
            {
                if (fireMode == 2)
                {
                    cached = _b2BurstSprite;
                    file = "hud_firemode_b2_burst.png";
                }
                else if (fireMode == 1)
                {
                    cached = _b2AutoSprite;
                    file = "hud_firemode_b2_auto.png";
                }
                else
                {
                    cached = _b2SemiSprite;
                    file = "hud_firemode_b2_semi.png";
                }
            }
            else if (burstMode == 3)
            {
                if (fireMode == 3)
                {
                    cached = _b3BurstSprite;
                    file = "hud_firemode_b3_burst.png";
                }
                else if (fireMode == 1)
                {
                    cached = _b3AutoSprite;
                    file = "hud_firemode_b3_auto.png";
                }
                else
                {
                    cached = _b3SemiSprite;
                    file = "hud_firemode_b3_semi.png";
                }
            }
            else
            {
                return null;
            }

            if (cached != null) return cached;

            string assetsDir = Phase2PilotContent.ResolveAssetsDirPath();
            string fullPath = Path.Combine(assetsDir, file);
            int ppu = (refSprite != null && refSprite.pixelsPerUnit >= 8f)
                ? Mathf.RoundToInt(refSprite.pixelsPerUnit)
                : 32;

            Sprite sp = Phase2PilotContent.LoadPngSprite(fullPath, ppu, new Vector2(0.5f, 0.5f));
            if (sp != null)
            {
                try
                {
                    if (sp.texture != null && refSprite != null && refSprite.texture != null)
                    {
                        sp.texture.filterMode = refSprite.texture.filterMode;
                    }
                }
                catch { }

                if (burstMode == 2)
                {
                    if (fireMode == 2) _b2BurstSprite = sp;
                    else if (fireMode == 1) _b2AutoSprite = sp;
                    else _b2SemiSprite = sp;
                }
                else
                {
                    if (fireMode == 3) _b3BurstSprite = sp;
                    else if (fireMode == 1) _b3AutoSprite = sp;
                    else _b3SemiSprite = sp;
                }
            }
            return sp;
        }

        internal static bool OnBeforeCanFire(BasicRangedWeapon weapon, ref bool result)
        {
            if (!ZedArsenalPlugin.CfgEnableSelectFireBurstSystem.Value || IsFiringBurstFollowUp || weapon == null)
            {
                return true;
            }
            if (_activeBursts.TryGetValue(weapon.Pointer, out var st) && st.ShotsRemaining > 0)
            {
                result = false;
                return false;
            }
            return true;
        }

        internal static void OnBeforeBulletInit(BasicBullet bullet)
        {
            if (bullet == null) return;
            bool capture = _an94CaptureShot1Direction;
            bool apply = !capture && _an94ApplyShot2Direction;
            if (!capture && !apply) return;

            var fw = bullet.fireWeapon;
            if (fw == null || fw.Pointer != _an94LockedWeaponPtr) return;

            if (capture)
            {
                _an94LockedRight = bullet.transform.right;
                _an94LockedValid = _an94LockedRight.sqrMagnitude > 0.001f;
                _an94LockedTime = Time.time;
                _an94CaptureShot1Direction = false;
            }
            else if (_an94LockedValid && (Time.time - _an94LockedTime) < 0.25f)
            {
                bullet.transform.right = _an94LockedRight;
                bullet.transform.Rotate(0f, 0f, UnityEngine.Random.Range(-0.06f, 0.06f));
            }
        }

        internal static void OnBeforeFire(BasicRangedWeapon weapon, float damageMultiplier)
        {
            if (IsFiringBurstFollowUp || !ZedArsenalPlugin.CfgEnableSelectFireBurstSystem.Value || weapon == null) return;
            if (!IsLocalPlayerWeapon(weapon)) return;
            if (!SupportsBurstMode(weapon, out int burstMode)) return;

            int mode = GetWeaponFireMode(weapon);
            if (mode != burstMode) return;

            _pendingShotPtr = weapon.Pointer;
            _pendingShotPreAmmo = weapon.weaponData != null ? BasicRangedWeapon.GetLoadedAmmo(weapon.weaponData) : 0;
            _pendingShotSavedAcc = weapon.accuracyFloat;
            _pendingShotSavedRec = weapon.recoilIntensityFloat;
            _pendingShotPreRecoilFloat = weapon.recoilFloat;
            _pendingShotPreAimOff = weapon.aimOffsetAngle;
            _pendingShotPreAimTemp = weapon.aimAngleTemp;
            _pendingShotPreLastFireEffectTime = weapon.lastFireEffectTime;
            _pendingShotPreRecoilGainFactor = weapon.recoilGainFactor;
            _pendingShotModified = true;
            _pendingShotMode = mode;
            _pendingShotDmgMul = damageMultiplier;

            if (mode == 2)
            {
                bool isAn94 = weapon.weaponAttr != null &&
                              Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunAn94) &&
                              weapon.weaponAttr.itemId == Phase2PilotContent.IdGunAn94;
                if (isAn94)
                {
                    // AN-94 Shot 1: pulley system buffers recoil before Shot 2 exits muzzle
                    _an94CaptureShot1Direction = true;
                    _an94ApplyShot2Direction = false;
                    _an94LockedWeaponPtr = weapon.Pointer;
                    _an94LockedValid = false;
                    weapon.accuracyFloat = _pendingShotSavedAcc * 0.25f;
                    weapon.recoilIntensityFloat = _pendingShotSavedRec * 0.05f;
                }
                else
                {
                    weapon.accuracyFloat = _pendingShotSavedAcc * 0.72f;
                    weapon.recoilIntensityFloat = _pendingShotSavedRec * 0.55f;
                }
            }
            else
            {
                weapon.accuracyFloat = _pendingShotSavedAcc * 0.72f;
                weapon.recoilIntensityFloat = _pendingShotSavedRec * 0.55f;
            }
        }

        internal static void OnAfterFire(BasicRangedWeapon weapon)
        {
            _an94CaptureShot1Direction = false;
            bool wasModified = _pendingShotModified && weapon != null && weapon.Pointer == _pendingShotPtr;
            int prevMode = _pendingShotMode;
            float preRecoil = _pendingShotPreRecoilFloat;
            float preAimOff = _pendingShotPreAimOff;
            float preAimTemp = _pendingShotPreAimTemp;
            float preLastFireEffect = _pendingShotPreLastFireEffectTime;
            float preRecoilGain = _pendingShotPreRecoilGainFactor;

            if (wasModified)
            {
                weapon.accuracyFloat = _pendingShotSavedAcc;
                weapon.recoilIntensityFloat = _pendingShotSavedRec;
                _pendingShotModified = false;
            }

            if (IsFiringBurstFollowUp || weapon == null || weapon.Pointer != _pendingShotPtr)
            {
                _pendingShotPtr = IntPtr.Zero;
                return;
            }

            if (wasModified)
            {
                bool isAn94 = weapon.weaponAttr != null &&
                              Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunAn94) &&
                              weapon.weaponAttr.itemId == Phase2PilotContent.IdGunAn94;
                if (prevMode == 2 && isAn94)
                {
                    // Lock Shot 1 bloom, aim kick, and physical gun kick timer so AN-94 Shot 2 travels on the same line
                    weapon.recoilFloat = preRecoil;
                    weapon.aimOffsetAngle = preAimOff;
                    weapon.aimAngleTemp = preAimTemp;
                    weapon.lastFireEffectTime = preLastFireEffect;
                    weapon.recoilGainFactor = preRecoilGain;
                }
                else
                {
                    weapon.recoilFloat = Mathf.Lerp(preRecoil, weapon.recoilFloat, 0.32f);
                    weapon.aimOffsetAngle = Mathf.Lerp(preAimOff, weapon.aimOffsetAngle, 0.35f);
                    weapon.recoilGainFactor = Mathf.Lerp(preRecoilGain, weapon.recoilGainFactor, 0.30f);
                }
            }

            IntPtr ptr = _pendingShotPtr;
            int preAmmo = _pendingShotPreAmmo;
            int mode = _pendingShotMode;
            float dmgMul = _pendingShotDmgMul;
            _pendingShotPtr = IntPtr.Zero;

            var wd = weapon.weaponData;
            if (wd == null || weapon.isReloading || weapon.isMalfunction) return;

            int postAmmo = BasicRangedWeapon.GetLoadedAmmo(wd);
            var gc = GameController.instance;
            bool testMode = gc != null && gc.weaponTestMode;
            if (postAmmo <= 0 || (!testMode && postAmmo >= preAmmo)) return;

            bool isAn94Interval = mode == 2 &&
                                  weapon.weaponAttr != null &&
                                  Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunAn94) &&
                                  weapon.weaponAttr.itemId == Phase2PilotContent.IdGunAn94;
            int shotsRemaining = (mode == 2) ? 1 : 2;
            float interval = isAn94Interval ? 0.0333f : Mathf.Max(0.038f, weapon.fireInterval * 0.85f);

            _activeBursts[ptr] = new BurstState
            {
                ShotsRemaining = shotsRemaining,
                Mode = mode,
                Interval = interval,
                NextShotTime = Time.time + interval,
                DamageMultiplier = dmgMul,
                WeaponDataPtr = wd.Pointer
            };
        }

        internal static void OnAfterUpdateFiring(BasicRangedWeapon weapon)
        {
            if (_activeBursts.Count == 0 || weapon == null) return;

            IntPtr ptr = weapon.Pointer;
            if (!_activeBursts.TryGetValue(ptr, out var st)) return;

            if (!ZedArsenalPlugin.CfgEnableSelectFireBurstSystem.Value ||
                !IsLocalPlayerWeapon(weapon) ||
                weapon.weaponData == null ||
                weapon.weaponData.Pointer != st.WeaponDataPtr ||
                !weapon.gameObject.activeInHierarchy ||
                weapon.isReloading ||
                weapon.isMalfunction ||
                BasicRangedWeapon.GetLoadedAmmo(weapon.weaponData) <= 0)
            {
                _activeBursts.Remove(ptr);
                return;
            }

            if (Time.time < st.NextShotTime) return;

            st.ShotsRemaining--;
            bool isFinalBurstShot = st.ShotsRemaining <= 0;
            if (!isFinalBurstShot)
            {
                st.NextShotTime = Time.time + st.Interval;
                _activeBursts[ptr] = st;
            }
            else
            {
                _activeBursts.Remove(ptr);
            }

            float savedAcc = weapon.accuracyFloat;
            float savedRecoil = weapon.recoilIntensityFloat;
            float preRecoilFloat = weapon.recoilFloat;
            float preAimOff = weapon.aimOffsetAngle;
            float preRecoilGainFactor = weapon.recoilGainFactor;
            bool prevFollowUp = IsFiringBurstFollowUp;
            try
            {
                IsFiringBurstFollowUp = true;
                weapon.fireTimeFlag = Time.time - (weapon.fireInterval + 0.10f);
                if (!weapon.CanFire())
                {
                    _activeBursts.Remove(ptr);
                    return;
                }

                bool isAn94Burst = st.Mode == 2 &&
                                   weapon.weaponAttr != null &&
                                   Phase2PilotContent.IsValidModRuntimeId(Phase2PilotContent.IdGunAn94) &&
                                   weapon.weaponAttr.itemId == Phase2PilotContent.IdGunAn94;
                if (isAn94Burst)
                {
                    // AN-94 Shot 2: pinpoint accuracy and lock bullet direction to Shot 1 before felt recoil lands
                    _an94CaptureShot1Direction = false;
                    _an94ApplyShot2Direction = true;
                    _an94LockedWeaponPtr = ptr;
                    weapon.accuracyFloat = savedAcc * 0.30f;
                    weapon.recoilIntensityFloat = savedRecoil * 1.10f;
                }
                else
                {
                    weapon.accuracyFloat = savedAcc * (isFinalBurstShot ? 0.88f : 0.78f);
                    weapon.recoilIntensityFloat = savedRecoil * (isFinalBurstShot ? 0.90f : 0.68f);
                }

                weapon.Fire(st.DamageMultiplier);

                if (isAn94Burst)
                {
                    weapon.recoilFloat = Mathf.Lerp(preRecoilFloat, weapon.recoilFloat, 0.50f);
                    if (isFinalBurstShot)
                    {
                        weapon.fireTimeFlag = Time.time + 0.08f;
                    }
                }
                else
                {
                    if (!isFinalBurstShot)
                    {
                        weapon.recoilFloat = Mathf.Lerp(preRecoilFloat, weapon.recoilFloat, 0.32f);
                        weapon.aimOffsetAngle = Mathf.Lerp(preAimOff, weapon.aimOffsetAngle, 0.35f);
                        weapon.recoilGainFactor = Mathf.Lerp(preRecoilGainFactor, weapon.recoilGainFactor, 0.30f);
                    }
                    else
                    {
                        weapon.fireTimeFlag = Time.time + 0.06f;
                    }
                }
            }
            catch (Exception ex)
            {
                _activeBursts.Remove(ptr);
                ZedArsenalPlugin.LogSource?.LogWarning("[ZedArsenal] 连发点射续发异常: " + ex.Message);
            }
            finally
            {
                if (st.Mode == 2)
                {
                    _an94ApplyShot2Direction = false;
                    _an94LockedValid = false;
                }
                weapon.accuracyFloat = savedAcc;
                weapon.recoilIntensityFloat = savedRecoil;
                IsFiringBurstFollowUp = prevFollowUp;
            }
        }
    }

}
