using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ZedArsenal
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public class ZedArsenalPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.arsenal";
        public const string MOD_NAME = "Wasteland Arsenal Overhaul (废土军械与战术全面大修)";
        public const string MOD_VERSION = "2.0.2";

        internal static ManualLogSource LogSource;

        internal static ConfigEntry<bool> CfgEnableFirearmOverhaul;
        internal static ConfigEntry<bool> CfgEnableBallisticsAndPenetration;
        internal static ConfigEntry<bool> CfgEnableAttachmentOverhaul;
        internal static ConfigEntry<bool> CfgEnableAmmoAndMagPolish;
        internal static ConfigEntry<bool> CfgEnableGunsmithRecipes;
        internal static ConfigEntry<bool> CfgEnablePhase2PilotArsenal;
        internal static ConfigEntry<bool> CfgEnableTacticalAttachments;
        internal static ConfigEntry<bool> CfgEnableSelectFireBurstSystem;
        internal static ConfigEntry<bool> CfgEnableZoneLootTiering;
        internal static ConfigEntry<bool> CfgEnableMerchantTierAndPriceOverhaul;
        internal static ConfigEntry<bool> CfgEnableWeaponAffixOverhaul;
        internal static ConfigEntry<bool> CfgEnableIndustryBridge;
        internal static ConfigEntry<bool> CfgForceUnlockIndustryCrossoverRecipes;
        internal static ConfigEntry<bool> CfgEnableTacticalArmorSystem;
        internal static ConfigEntry<bool> CfgEnableAltynVisorOverlay;
        internal static ConfigEntry<bool> CfgEnableAltynAcousticMuffle;
        internal static ConfigEntry<bool> CfgEnableAltynHelmetBreath;
        internal static ConfigEntry<bool> CfgEnableGpnvgOverlay;
        internal static ConfigEntry<bool> CfgEnableArmorHotkeyShiftB;
        internal static ConfigEntry<KeyCode> CfgUnderbarrelPrimaryKey;
        internal static ConfigEntry<KeyCode> CfgUnderbarrelSecondaryKey;
        internal static ConfigEntry<KeyCode> CfgUnderbarrelManualReloadKey;
        internal static ConfigEntry<KeyCode> CfgScopeZoomCycleKey;
        internal static ConfigEntry<KeyCode> CfgStockFoldToggleKey;
        internal static ConfigEntry<bool> CfgShowTacticalHud;
        internal static ConfigEntry<bool> CfgEnableDynamicWeaponOverlays;
        internal static ConfigEntry<bool> CfgEnableHelldiverChargeMode;
        internal static ConfigEntry<float> CfgChargeFullSeconds;
        internal static ConfigEntry<float> CfgChargeCritWindowSeconds;
        internal static ConfigEntry<bool> CfgOverloadAllowSelfKill;
        internal static ConfigEntry<float> CfgGlobalGunDamageScale;
        internal static ConfigEntry<float> CfgGlobalGunDurabilityScale;

        private Harmony _harmony;

        public override void Load()
        {
            LogSource = Log;

            CfgEnableFirearmOverhaul = Config.Bind(
                "General",
                "EnableFirearmOverhaul",
                true,
                "启用原版枪械口径伤害梯度、射程、散布、耐久、槽位与背包占格全面合理化大修。");

            CfgEnableBallisticsAndPenetration = Config.Bind(
                "General",
                "EnableBallisticsAndPenetration",
                true,
                "启用按枪械口径与枪管定位精细化重做的出膛初速、冲击停止力、开膛待击逻辑及面板/实战穿甲等级与跳弹机制。");

            CfgEnableAttachmentOverhaul = Config.Bind(
                "General",
                "EnableAttachmentOverhaul",
                true,
                "启用原版枪械配件（短管/长管/消音器/枪托/瞄具/激光）物理逻辑与耐久大修。");

            CfgEnableAmmoAndMagPolish = Config.Bind(
                "General",
                "EnableAmmoAndMagPolish",
                true,
                "启用原版弹药堆叠扩容、弹匣容量/磨损/占格优化，以及全弹匣差异化换弹速度与重型弹鼓/弹链持枪手感系统。");

            CfgEnableGunsmithRecipes = Config.Bind(
                "General",
                "EnableGunsmithRecipes",
                true,
                "启用基础盒式弹匣（3D塑料打印机）与破片手雷（工作台）配方补全，解锁声光炸弹制造，并移除越阶的热成像/夜视准镜与重型弹鼓/弹链箱工作台手搓配方（现代枪械、高阶瞄具与重型弹匣在独立模式下保持纯搜刮获取）。");

            CfgEnablePhase2PilotArsenal = Config.Bind(
                "Phase2",
                "EnablePhase2PilotArsenal",
                true,
                "启用全 14 把定制实弹新枪（.45 短剑 Vector、贝纳利 M4、FN SCAR-H、SVD、FN P90、AA-12、AN-94、AWM、PKM、M240B、M82A1、HK416、莫辛-纳甘、SKS）及 4 种新口径弹药、弹壳与 11 款专属弹匣。");

            CfgEnableTacticalAttachments = Config.Bind(
                "Phase2",
                "EnableTacticalAttachments",
                true,
                "启用 28 款通用战术配件及独立第4改装槽【下挂导轨】（独立模式下仅 3 款基础聚合物握把/枪托可于 3D 塑料打印机制作，其余精密瞄具/消音器/金属配件纯搜刮获取）。");

            CfgEnableSelectFireBurstSystem = Config.Bind(
                "General",
                "EnableSelectFireBurstSystem",
                true,
                "启用快慢机多连发系统（AN-94 支持 2 连发；HK416、P90、.45 Vector、MP5-K、AR-15、Vector 卡宾、MP9 等支持 3 连发）。");

            CfgEnableZoneLootTiering = Config.Bind(
                "01_CoreModules",
                "EnableZoneLootTiering",
                true,
                "启用三级区域与房间搜刮分级（民房仅出民用枪，枪店/警局出警用商业枪，仅军事基地/核电站/生化所/金库小概率刷军规重火器与重甲）。");

            CfgEnableMerchantTierAndPriceOverhaul = Config.Bind(
                "01_CoreModules",
                "EnableMerchantTierAndPriceOverhaul",
                true,
                "启用商人货架军火分级、禁售反器材/弹链重武与高阶军品黑市溢价（并自动净化旧存档货架上越级刷出的高阶重武）。");

            CfgEnableWeaponAffixOverhaul = Config.Bind(
                "01_CoreModules",
                "EnableWeaponAffixOverhaul",
                true,
                "启用智能武器词条池、区域品质缩放、手搓保底词条、5大专属特技词条及改装台重铸/精校打磨。");

            CfgEnableIndustryBridge = Config.Bind(
                "04_IndustryCrossover",
                "EnableIndustryBridge",
                true,
                "启用模组间自动兼容性桥接（独立运行时维持纯搜刮平衡；检测到兼容工业扩展模组后自动开启对应联动内容）。");

            CfgForceUnlockIndustryCrossoverRecipes = Config.Bind(
                "04_IndustryCrossover",
                "ForceUnlockIndustryCrossoverRecipes",
                false,
                "高级调试选项：以原版高阶材料手动提前解锁扩展制造业配方（默认关闭，仅建议进阶玩家按需开启）。");

            CfgGlobalGunDamageScale = Config.Bind(
                "Balance",
                "GlobalGunDamageScale",
                1.0f,
                "全局远程武器伤害额外倍率（范围 0.1 ~ 10.0，默认 1.0）。");

            CfgGlobalGunDurabilityScale = Config.Bind(
                "Balance",
                "GlobalGunDurabilityScale",
                1.0f,
                "全局远程武器耐久额外倍率（范围 0.1 ~ 10.0，默认 1.0）。");

            CfgEnableTacticalArmorSystem = Config.Bind(
                "04_TacticalArmor",
                "EnableTacticalArmorSystem",
                true,
                "启用 v2.0.0 单兵战术护具与模块化防弹插板/内衬改造体系（21 件全新战术装备与 NIJ 分级平衡对抗）。");

            CfgEnableAltynVisorOverlay = Config.Bind(
                "04_TacticalArmor",
                "EnableAltynVisorOverlay",
                true,
                "启用 Altyn 重型电焊盔放下护面罩时的塔科夫级写实遮罩视野（含弧面金属框、呼气薄雾与耐久裂纹，Shift+K 可随时抬起或放下）。");

            CfgEnableAltynAcousticMuffle = Config.Bind(
                "04_TacticalArmor",
                "EnableAltynAcousticMuffle",
                true,
                "启用 Altyn 重型电焊盔放下护面罩时的真实低通隔音闷响声学效果（外部枪声/爆炸/雨声发闷，UI 与头盔内声音保持清晰）。");

            CfgEnableAltynHelmetBreath = Config.Bind(
                "04_TacticalArmor",
                "EnableAltynHelmetBreath",
                true,
                "启用 Altyn 重型电焊盔放下护面罩时的头盔内部呼吸声与呼吸水汽联动效果。");

            CfgEnableGpnvgOverlay = Config.Bind(
                "04_TacticalArmor",
                "EnableGpnvgOverlay",
                true,
                "启用 GPNVG-18 四目全景夜视开启时的轻度四目宽景微弧视野边框。");

            CfgEnableArmorHotkeyShiftB = Config.Bind(
                "04_TacticalArmor",
                "EnableArmorModifyHotkeyShiftB",
                true,
                "允许通过热键 Shift+B 快速呼出/关闭当前穿戴背心的【模块化战术护甲改造台】（亦可通过左键点击任意模块化防弹背心在选项栏中选择【改造护甲】打开）。");

            CfgUnderbarrelPrimaryKey = Config.Bind(
                "05_TacticalAttachmentsV2",
                "UnderbarrelPrimaryKey",
                KeyCode.Mouse4,
                "下挂武器发射 / 刺刀突刺 / 空膛手动填装主按键（默认 Mouse4 鼠标前进侧键；有弹发射，空膛继续按同一键手动装弹，可自由改键）。");

            CfgUnderbarrelSecondaryKey = Config.Bind(
                "05_TacticalAttachmentsV2",
                "UnderbarrelSecondaryKey",
                KeyCode.T,
                "下挂武器备用键盘快捷键（默认 T，方便无侧键鼠标玩家使用，可设为 None 关闭）。");

            CfgUnderbarrelManualReloadKey = Config.Bind(
                "05_TacticalAttachmentsV2",
                "UnderbarrelManualReloadKey",
                KeyCode.None,
                "可选：独立手动补弹键（默认 None；即使下挂管内仍有余弹也可提前按此键补满）。");

            CfgScopeZoomCycleKey = Config.Bind(
                "05_TacticalAttachmentsV2",
                "ScopeZoomCycleKey",
                KeyCode.V,
                "变倍光学瞄具切换倍率热键（默认 V，适用于 Vudu 1-10X / Razor 1-6X / EXPS3+G33 等变倍瞄具）。");

            CfgStockFoldToggleKey = Config.Bind(
                "05_TacticalAttachmentsV2",
                "StockFoldToggleKey",
                KeyCode.X,
                "折叠枪托一键折叠/展开热键（默认 X，适用于 SIG MCX 折叠托与 PT-1 折叠托）。");

            CfgShowTacticalHud = Config.Bind(
                "05_TacticalAttachmentsV2",
                "ShowTacticalHud",
                true,
                "是否在屏幕右下角显示轻量非遮挡的战术配件状态微 HUD（下挂余弹/光学倍率/测距米数/两脚架/折叠托）。");

            CfgEnableDynamicWeaponOverlays = Config.Bind(
                "06_DynamicWeaponsV2",
                "EnableDynamicWeaponOverlays",
                true,
                "启用重工能量武器的动态发光/电弧/常燃火苗/转管升温与制式枪护木连射发热 1:1 叠加换片特效。");

            CfgEnableHelldiverChargeMode = Config.Bind(
                "06_DynamicWeaponsV2",
                "EnableHelldiverChargeMode",
                true,
                "为电磁高斯狙 M-99 与重型等离子炮 PLX-9 启用绝地潜兵式按住蓄力松开发射与右下角快慢机切换 SAFE/UNSAFE 模式。");

            CfgChargeFullSeconds = Config.Bind(
                "06_DynamicWeaponsV2",
                "ChargeFullSeconds",
                1.15f,
                "蓄力槽从 0% 充至 100% 所需的基准秒数（默认 1.15 秒）。");

            CfgChargeCritWindowSeconds = Config.Bind(
                "06_DynamicWeaponsV2",
                "ChargeCritWindowSeconds",
                0.80f,
                "UNSAFE 模式下蓄力达到 100% 满载后的红警临界反应倒计时秒数（默认 0.80 秒，超时未松手将触发真实炸膛）。");

            CfgOverloadAllowSelfKill = Config.Bind(
                "06_DynamicWeaponsV2",
                "OverloadAllowSelfKill",
                false,
                "蓄力超时炸膛是否允许直接致死（默认 false，最低保留 1.5 点生命避免意外秒杀，可在配置开启硬核秒杀）。");

            LogSource.LogInfo($"[{MOD_NAME}] v{MOD_VERSION} 正在加载...");

            Phase2PilotContent.Initialize(Path.GetDirectoryName(typeof(ZedArsenalPlugin).Assembly.Location));
            try
            {
                Phase2PilotContent.CleanupLegacyDiskPackages();
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedArsenal] Load 阶段清理历史落盘目录失败: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                var (okCount, failCount) = ApplyPatchesIsolated(_harmony, typeof(ZedArsenalPatches));
                bool dynOk = UnderbarrelSystem.ApplyDynamicRepairAllPatch(_harmony);
                if (failCount == 0)
                {
                    LogSource.LogInfo($"[ZedArsenal] Harmony 补丁注入成功（常规 {okCount} 项，动态全修回调={(dynOk ? 1 : 0)}，失败=0）！");
                }
                else
                {
                    LogSource.LogWarning($"[ZedArsenal] Harmony 补丁部分注入完成（常规 {okCount} 项成功，{failCount} 项跳过，动态全修回调={(dynOk ? 1 : 0)}）。");
                }
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedArsenal] Harmony 补丁注入异常: " + ex);
            }

            try
            {
                AddComponent<ZedArsenalHotkeyManager>();
                LogSource.LogInfo("[ZedArsenal] 运行时热键与状态守护组件挂载完成。");
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedArsenal] 挂载热键与守护组件失败: " + ex.Message);
            }

            try
            {
                var im = ItemManager.instance;
                if (im != null && im.itemAttrDic != null && im.itemAttrDic.Count > 0)
                {
                    Phase2PilotContent.EnsureShellCasingsRegistered(im);
                    Phase2PilotContent.EnsureRegisteredInItemManager(im);
                    ArsenalOverhaulCore.TryApply(im);
                    ArsenalArmorSystem.EnsureRegistered(im);
                    ArsenalIndustryBridge.SyncAll(im);
                }
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedArsenal] Load 阶段预检 ItemManager 异常: " + ex.Message);
            }

            try
            {
                ArsenalDirectNet.Initialize();
                LogSource.LogInfo($"[ZedArsenal] 已接入零前置 4 号独立二进制联机通道 (MSG_ID={ArsenalDirectNet.MSG_ID}, Channel={ArsenalDirectNet.DEFAULT_CHANNEL})。");
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedArsenal] 初始化 4 号联机通道失败: " + ex.Message);
            }
        }

        private static (int okCount, int failCount) ApplyPatchesIsolated(Harmony harmony, Type containerType)
        {
            int ok = 0;
            int fail = 0;
            MethodInfo[] methods = containerType.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                try
                {
                    object[] patchAttrs = m.GetCustomAttributes(typeof(HarmonyPatch), false);
                    if (patchAttrs == null || patchAttrs.Length == 0) continue;

                    Type declType = null;
                    string methodName = null;
                    Type[] argTypes = null;
                    MethodType? methodType = null;
                    for (int a = 0; a < patchAttrs.Length; a++)
                    {
                        if (patchAttrs[a] is HarmonyPatch hp && hp.info != null)
                        {
                            if (hp.info.declaringType != null) declType = hp.info.declaringType;
                            if (!string.IsNullOrEmpty(hp.info.methodName)) methodName = hp.info.methodName;
                            if (hp.info.argumentTypes != null) argTypes = hp.info.argumentTypes;
                            if (hp.info.methodType.HasValue) methodType = hp.info.methodType.Value;
                        }
                    }

                    MethodBase target = null;
                    if (declType != null)
                    {
                        if (methodType == MethodType.Constructor)
                        {
                            target = AccessTools.Constructor(declType, argTypes);
                        }
                        else if (methodType == MethodType.Getter && !string.IsNullOrEmpty(methodName))
                        {
                            target = AccessTools.PropertyGetter(declType, methodName);
                        }
                        else if (methodType == MethodType.Setter && !string.IsNullOrEmpty(methodName))
                        {
                            target = AccessTools.PropertySetter(declType, methodName);
                        }
                        else if (!string.IsNullOrEmpty(methodName))
                        {
                            target = AccessTools.Method(declType, methodName, argTypes);
                        }
                    }

                    if (target == null)
                    {
                        fail++;
                        LogSource.LogWarning($"[ZedArsenal] 跳过未找到目标方法的补丁 {m.Name} -> {declType?.FullName}.{methodName}");
                        continue;
                    }

                    bool isPre = m.GetCustomAttributes(typeof(HarmonyPrefix), false).Length > 0;
                    bool isPost = m.GetCustomAttributes(typeof(HarmonyPostfix), false).Length > 0;
                    bool isFin = m.GetCustomAttributes(typeof(HarmonyFinalizer), false).Length > 0;

                    var hm = new HarmonyMethod(m);
                    harmony.Patch(
                        target,
                        prefix: isPre ? hm : null,
                        postfix: isPost ? hm : null,
                        finalizer: isFin ? hm : null);
                    ok++;
                }
                catch (Exception ex)
                {
                    fail++;
                    LogSource.LogWarning($"[ZedArsenal] 单个补丁注入失败 ({m.Name})，已跳过以保护其余功能: {ex.Message}");
                }
            }
            return (ok, fail);
        }
    }

    public sealed class ZedArsenalHotkeyManager : MonoBehaviour
    {
        public ZedArsenalHotkeyManager(IntPtr ptr) : base(ptr) { }

        public void Update()
        {
            try
            {
                if (GameController.initFinishFlag)
                {
                    if (!Phase2PilotContent.IsRegistered && ZedArsenalPlugin.CfgEnablePhase2PilotArsenal.Value)
                    {
                        var im = ItemManager.instance;
                        if (im != null && im.itemAttrDic != null && im.itemAttrDic.Count > 0)
                        {
                            Phase2PilotContent.EnsureShellCasingsRegistered(im);
                            Phase2PilotContent.EnsureRegisteredInItemManager(im);
                            ArsenalOverhaulCore.TryApply(im);
                            ArsenalArmorSystem.EnsureRegistered(im);
                            ArsenalIndustryBridge.SyncAll(im);
                        }
                    }
                    if (!ArsenalArmorSystem.IsRegistered && ArsenalArmorSystem.IsSystemEnabled)
                    {
                        ArsenalArmorSystem.EnsureRegistered(ItemManager.instance);
                    }
                    ArsenalOverhaulCore.EnsurePlayerRecipesSyncedOnce();
                    Phase2PilotContent.TryProcessLocalChestSeedFlag();
                    ArsenalArmorSystem.TickRuntime();
                    ArsenalArmorModifyUI.TickUI();
                    ArsenalDevSupplyUI.TickUI();
                    BoltActionAudioController.Tick();
                    ArsenalCrossoverVfx.Tick();
                    ArsenalTacticalV2Controller.Tick();
                    ArsenalDynamicWeaponsV2Controller.Tick();
                    ArsenalNetSync.Tick();
                }
                else
                {
                    if (ArsenalDevSupplyUI.IsOpen) ArsenalDevSupplyUI.Close();
                    ArsenalArmorSystem.ResetMigrationSession();
                    Phase2PilotContent.ResetLocalChestSeedSession();
                    BoltActionAudioController.ResetSession();
                    ArsenalCrossoverVfx.ResetSession();
                    ArsenalTacticalV2Controller.ResetSession();
                    ArsenalDynamicWeaponsV2Controller.ResetSession();
                    ArsenalNetSync.ResetSession();
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning("[ZedArsenal] 测试包发放热键异常: " + ex.Message);
            }
        }

        public void LateUpdate()
        {
            try
            {
                if (GameController.initFinishFlag)
                {
                    ArsenalArmorSystem.TickLightFallbackLate();
                    ArsenalTacticalV2Controller.TickLate();
                    ArsenalDynamicWeaponsV2Controller.LateTick();
                    ArsenalNetSync.LateTick();
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning("[ZedArsenal] 夜视按键兜底异常: " + ex.Message);
            }
        }
    }

    public static class ZedArsenalPatches
    {
        [HarmonyPatch(typeof(ModLoader), nameof(ModLoader.LoadAll))]
        [HarmonyPrefix]
        public static void OnModLoaderLoadAllPrefix()
        {
            try
            {
                var im = ItemManager.instance;
                if (im != null)
                {
                    Phase2PilotContent.EnsureShellCasingsRegistered(im);
                }
                Phase2PilotContent.CleanupLegacyDiskPackages();
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning("[ZedArsenal] LoadAll 前清理历史落盘资源失败: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(ModLoader), nameof(ModLoader.LoadAll))]
        [HarmonyPostfix]
        public static void OnModLoaderLoadAllPostfix()
        {
            try
            {
                var im = ItemManager.instance;
                if (im != null)
                {
                    Phase2PilotContent.EnsureRegisteredInItemManager(im);
                    ArsenalOverhaulCore.TryApply(im);
                    ArsenalArmorSystem.EnsureRegistered(im);
                    ArsenalIndustryBridge.SyncAll(im);
                }
            }
            catch (Exception ex)
            {
                ZedArsenalPlugin.LogSource.LogWarning("[ZedArsenal] LoadAll 后同步 Phase2 数据失败: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.Init))]
        [HarmonyPostfix]
        public static void OnItemManagerInit(ItemManager __instance)
        {
            if (__instance != null)
            {
                Phase2PilotContent.EnsureShellCasingsRegistered(__instance);
                Phase2PilotContent.EnsureRegisteredInItemManager(__instance);
                ArsenalOverhaulCore.TryApply(__instance);
                ArsenalArmorSystem.EnsureRegistered(__instance);
                ArsenalIndustryBridge.SyncAll(__instance);
            }
        }

        [HarmonyPatch(typeof(ModLoader), nameof(ModLoader.SyncRuntimeMods))]
        [HarmonyPostfix]
        public static void OnSyncRuntimeMods()
        {
            var im = ItemManager.instance;
            if (im != null)
            {
                Phase2PilotContent.EnsureRegisteredInItemManager(im);
                ArsenalOverhaulCore.TryApply(im);
                ArsenalIndustryBridge.SyncAll(im);
            }
        }

        [HarmonyPatch(typeof(CharacterData), nameof(CharacterData.InitHumanCharacterData))]
        [HarmonyPostfix]
        public static void OnInitHumanCharacterData(CharacterData __instance)
        {
            ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(__instance);
        }

        [HarmonyPatch(typeof(CharacterData), nameof(CharacterData.ReapplyViewedFormulaLetterUnlocks))]
        [HarmonyPostfix]
        public static void OnReapplyFormulaUnlocks(CharacterData __instance)
        {
            ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(__instance);
        }

        [HarmonyPatch(typeof(CraftPanel), nameof(CraftPanel.RefreshCraftItems))]
        [HarmonyPrefix]
        public static void OnCraftPanelRefresh()
        {
            try
            {
                var im = ItemManager.instance;
                if (im != null)
                {
                    ArsenalIndustryBridge.SyncAll(im);
                    ArsenalIndustryBridge.EnsureReloaderDualTrackAligned(im);
                }

                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                var cd = player != null ? player.characterData : null;
                if (cd != null)
                {
                    ArsenalOverhaulCore.SyncCharacterRecipeUnlocks(cd);
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(CraftPanel), nameof(CraftPanel.CompareRecipeSortOrder))]
        [HarmonyPostfix]
        public static void OnCompareRecipeSortOrder(RecipeData x, RecipeData y, ref int __result)
        {
            if (__result != 0 || x == null || y == null) return;
            if (x.itemId != y.itemId || x.craftPlatform != CraftPlatform.reloader || y.craftPlatform != CraftPlatform.reloader) return;

            bool xInd = ArsenalIndustryBridge.IsBridgeCreatedRecipe(x);
            bool yInd = ArsenalIndustryBridge.IsBridgeCreatedRecipe(y);
            if (xInd != yInd)
            {
                __result = xInd ? 1 : -1;
                return;
            }
            __result = x.outputItemNumber.CompareTo(y.outputItemNumber);
        }

        [HarmonyPatch(typeof(CraftItemUI), nameof(CraftItemUI.Init))]
        [HarmonyPostfix]
        public static void OnCraftItemUIInit(CraftItemUI __instance)
        {
            try
            {
                if (__instance == null || __instance.recipeData == null || __instance.nameText == null) return;
                var r = __instance.recipeData;
                if (r.craftPlatform != CraftPlatform.reloader) return;

                var im = ItemManager.instance;
                if (!ArsenalIndustryBridge.HasMultipleReloaderRecipesForItem(im, r.itemId)) return;

                bool isInd = ArsenalIndustryBridge.IsBridgeCreatedRecipe(r);
                bool zh = LanguageRegistry.IsCurrentChinese();
                string baseName = __instance.nameText.text ?? "";
                string suffix = isInd
                    ? (zh ? $" [量产x{r.outputItemNumber}]" : $" [Bulk x{r.outputItemNumber}]")
                    : (zh ? $" [复装x{r.outputItemNumber}]" : $" [Casing x{r.outputItemNumber}]");

                if (baseName.IndexOf("[量产", StringComparison.Ordinal) < 0 &&
                    baseName.IndexOf("[Bulk", StringComparison.Ordinal) < 0 &&
                    baseName.IndexOf("[复装", StringComparison.Ordinal) < 0 &&
                    baseName.IndexOf("[Casing", StringComparison.Ordinal) < 0)
                {
                    __instance.nameText.text = baseName + suffix;
                }

                __instance.nameText.color = isInd
                    ? new Color(0.95f, 0.72f, 0.28f, 1f)
                    : new Color(0.76f, 0.88f, 0.84f, 1f);
                __instance.nameText.resizeTextForBestFit = true;
                __instance.nameText.resizeTextMinSize = 10;
                __instance.nameText.resizeTextMaxSize = Math.Max(12, __instance.nameText.fontSize);
            }
            catch { }
        }

        // ======================================================================
        // 三级区域与房间搜刮分级上下文（Container / Shelf / Corpse / Vehicle / Room / Safe）
        // ======================================================================
        [HarmonyPatch(typeof(TerrainObject_Furniture_Inventory), nameof(TerrainObject_Furniture_Inventory.GenerateLootItems))]
        [HarmonyPrefix]
        public static void OnBeforeFurnitureLoot(TerrainObject_Furniture_Inventory __instance)
        {
            ArsenalZoneLootSystem.PushContainerContext(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject_Furniture_Inventory), nameof(TerrainObject_Furniture_Inventory.GenerateLootItems))]
        [HarmonyPostfix]
        public static void OnAfterFurnitureLoot(TerrainObject_Furniture_Inventory __instance, InventoryData __0)
        {
            ArsenalZoneLootSystem.OnAfterFurnitureLootGenerated(__instance, __0);
        }

        [HarmonyPatch(typeof(TerrainObject_Furniture_Inventory), nameof(TerrainObject_Furniture_Inventory.GenerateLootItems))]
        [HarmonyFinalizer]
        public static void OnFinallyFurnitureLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(TerrainObject_Furniture_Inventory_Shelf), nameof(TerrainObject_Furniture_Inventory_Shelf.GenerateLootItems))]
        [HarmonyPrefix]
        public static void OnBeforeShelfLoot(TerrainObject_Furniture_Inventory __instance)
        {
            ArsenalZoneLootSystem.PushContainerContext(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject_Furniture_Inventory_Shelf), nameof(TerrainObject_Furniture_Inventory_Shelf.GenerateLootItems))]
        [HarmonyFinalizer]
        public static void OnFinallyShelfLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(TerrainObject_Corpse), nameof(TerrainObject_Corpse.GenerateLootItems))]
        [HarmonyPrefix]
        public static void OnBeforeCorpseLoot(TerrainObject_Corpse __instance)
        {
            ArsenalZoneLootSystem.PushCorpseContext(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject_Corpse), nameof(TerrainObject_Corpse.GenerateLootItems))]
        [HarmonyPostfix]
        public static void OnAfterCorpseLoot(TerrainObject_Corpse __instance)
        {
            ArsenalZoneLootSystem.OnAfterCorpseLootGenerated(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject_Corpse), nameof(TerrainObject_Corpse.GenerateLootItems))]
        [HarmonyFinalizer]
        public static void OnFinallyCorpseLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(TerrainObject_HordeCorpseHeap), nameof(TerrainObject_HordeCorpseHeap.EnsureLootGenerated))]
        [HarmonyPrefix]
        public static void OnBeforeHordeCorpseLoot(TerrainObject_HordeCorpseHeap __instance, out bool __state)
        {
            __state = ArsenalZoneLootSystem.PushHordeHeapContext(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject_HordeCorpseHeap), nameof(TerrainObject_HordeCorpseHeap.EnsureLootGenerated))]
        [HarmonyPostfix]
        public static void OnAfterHordeCorpseLoot(TerrainObject_HordeCorpseHeap __instance, bool __state)
        {
            ArsenalZoneLootSystem.OnAfterHordeHeapLootGenerated(__instance, __state);
        }

        [HarmonyPatch(typeof(TerrainObject_HordeCorpseHeap), nameof(TerrainObject_HordeCorpseHeap.EnsureLootGenerated))]
        [HarmonyFinalizer]
        public static void OnFinallyHordeCorpseLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.GenerateLootItems))]
        [HarmonyPrefix]
        public static void OnBeforeVehicleLoot(BasicVehicle __instance)
        {
            ChunkData cd = null;
            try
            {
                if (__instance != null && __instance.currentChunk != null) cd = __instance.currentChunk.chunkData;
            }
            catch { }
            ArsenalZoneLootSystem.PushChunkEntityContext(cd);
        }

        [HarmonyPatch(typeof(BasicVehicle), nameof(BasicVehicle.GenerateLootItems))]
        [HarmonyFinalizer]
        public static void OnFinallyVehicleLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(BuildingDataGenerator), nameof(BuildingDataGenerator.GenerateGroundItems))]
        [HarmonyPrefix]
        public static void OnBeforeRoomGroundLoot(RoomData __2)
        {
            ArsenalZoneLootSystem.PushRoomContext(__2);
        }

        [HarmonyPatch(typeof(BuildingDataGenerator), nameof(BuildingDataGenerator.GenerateGroundItems))]
        [HarmonyFinalizer]
        public static void OnFinallyRoomGroundLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(SafeLootRules), nameof(SafeLootRules.EnsureSafeLootQuality))]
        [HarmonyPrefix]
        public static void OnBeforeSafeLoot()
        {
            ArsenalZoneLootSystem.PushSafeContext();
        }

        [HarmonyPatch(typeof(SafeLootRules), nameof(SafeLootRules.EnsureSafeLootQuality))]
        [HarmonyFinalizer]
        public static void OnFinallySafeLoot()
        {
            ArsenalZoneLootSystem.PopContext();
        }

        [HarmonyPatch(typeof(SafeLootRules), nameof(SafeLootRules.RollRangedWeapon))]
        [HarmonyPostfix]
        public static void OnAfterSafeRollWeapon(ref ItemData __result)
        {
            var im = ItemManager.instance;
            ArsenalZoneLootSystem.OnAfterRollLootItem(im, ref __result);
            ArsenalWeaponAffixSystem.OnAfterLootItemCreated(im, __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetRandomLootItemData), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterGetRandomLoot0(ItemManager __instance, ref ItemData __result)
        {
            ArsenalZoneLootSystem.OnAfterRollLootItem(__instance, ref __result);
            ArsenalWeaponAffixSystem.OnAfterLootItemCreated(__instance, __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetRandomLootItemData_Room), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterGetRandomLootRoom(ItemManager __instance, ref ItemData __result)
        {
            ArsenalZoneLootSystem.OnAfterRollLootItem(__instance, ref __result);
            ArsenalWeaponAffixSystem.OnAfterLootItemCreated(__instance, __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetRandomLootItemData_Field), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterGetRandomLootField(ItemManager __instance, ref ItemData __result)
        {
            ArsenalZoneLootSystem.OnAfterRollLootItem(__instance, ref __result);
            ArsenalWeaponAffixSystem.OnAfterLootItemCreated(__instance, __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetRandomLootItemData), new[]
        {
            typeof(ItemType), typeof(bool), typeof(bool), typeof(float), typeof(Il2CppSystem.Predicate<ItemAttr>)
        })]
        [HarmonyPostfix]
        public static void OnAfterGetRandomLoot5(ItemManager __instance, ref ItemData __result)
        {
            ArsenalZoneLootSystem.OnAfterRollLootItem(__instance, ref __result);
            ArsenalWeaponAffixSystem.OnAfterLootItemCreated(__instance, __result);
        }

        [HarmonyPatch(typeof(ZedZone.HordeMode.HordeRewardTable), nameof(ZedZone.HordeMode.HordeRewardTable.WeaponPool))]
        [HarmonyPostfix]
        public static void OnAfterHordeWeaponPool(int __0, ref Il2CppStructArray<int> __result)
        {
            ArsenalZoneLootSystem.OnAfterHordeWeaponPool(__0, ref __result);
        }

        [HarmonyPatch(typeof(ZedZone.HordeMode.HordeRewardTable), nameof(ZedZone.HordeMode.HordeRewardTable.PersonalBox))]
        [HarmonyPostfix]
        public static void OnAfterHordePersonalBox(int __0, ref Il2CppSystem.Collections.Generic.List<RecipeItemData> __result)
        {
            ArsenalZoneLootSystem.OnAfterHordeSupplyBox(__0, isElite: false, ref __result);
        }

        [HarmonyPatch(typeof(ZedZone.HordeMode.HordeRewardTable), nameof(ZedZone.HordeMode.HordeRewardTable.EliteBox))]
        [HarmonyPostfix]
        public static void OnAfterHordeEliteBox(int __0, ref Il2CppSystem.Collections.Generic.List<RecipeItemData> __result)
        {
            ArsenalZoneLootSystem.OnAfterHordeSupplyBox(__0, isElite: true, ref __result);
        }

        // ======================================================================
        // 商人军火货架分级、旧存档货架净化与黑市高阶军品溢价
        // ======================================================================
        [HarmonyPatch(typeof(NPCData_NPCInteract), nameof(NPCData_NPCInteract.GenerateMerchandiseItems))]
        [HarmonyPrefix]
        public static void OnBeforeGenerateMerchandise(NPCData_NPCInteract __instance)
        {
            ArsenalZoneLootSystem.PushMerchantContext(__instance, forceWanderer: false);
        }

        [HarmonyPatch(typeof(NPCData_NPCInteract), nameof(NPCData_NPCInteract.GenerateMerchandiseItems))]
        [HarmonyPostfix]
        public static void OnAfterGenerateMerchandise(NPCData_NPCInteract __instance)
        {
            ArsenalZoneLootSystem.OnAfterMerchantRestock(__instance, isWanderer: false);
        }

        [HarmonyPatch(typeof(NPCData_NPCInteract), nameof(NPCData_NPCInteract.GenerateMerchandiseItems))]
        [HarmonyFinalizer]
        public static void OnFinallyGenerateMerchandise()
        {
            ArsenalZoneLootSystem.PopMerchantContext();
        }

        [HarmonyPatch(typeof(NPCData_NPCInteract), nameof(NPCData_NPCInteract.GenerateWandererShopItems))]
        [HarmonyPrefix]
        public static void OnBeforeGenerateWandererShop(NPCData_NPCInteract __instance)
        {
            ArsenalZoneLootSystem.PushMerchantContext(__instance, forceWanderer: true);
        }

        [HarmonyPatch(typeof(NPCData_NPCInteract), nameof(NPCData_NPCInteract.GenerateWandererShopItems))]
        [HarmonyPostfix]
        public static void OnAfterGenerateWandererShop(NPCData_NPCInteract __instance)
        {
            ArsenalZoneLootSystem.OnAfterMerchantRestock(__instance, isWanderer: true);
        }

        [HarmonyPatch(typeof(NPCData_NPCInteract), nameof(NPCData_NPCInteract.GenerateWandererShopItems))]
        [HarmonyFinalizer]
        public static void OnFinallyGenerateWandererShop()
        {
            ArsenalZoneLootSystem.PopMerchantContext();
        }

        [HarmonyPatch(typeof(TerrainObject_TaskNPC), nameof(TerrainObject_TaskNPC.OpenInteractPanel))]
        [HarmonyPrefix]
        public static void OnBeforeOpenTaskNpcPanel(TerrainObject_TaskNPC __instance)
        {
            if (__instance != null) ArsenalZoneLootSystem.SanitizeMerchantNpcData(__instance.npcInteractData);
        }

        [HarmonyPatch(typeof(NPCInteractController), nameof(NPCInteractController.StartInteract))]
        [HarmonyPrefix]
        public static void OnBeforeNpcStartInteract(NPCData_NPCInteract __0)
        {
            ArsenalZoneLootSystem.SanitizeMerchantNpcData(__0);
        }

        [HarmonyPatch(typeof(ZedZone.Net.NetMerchantSync), nameof(ZedZone.Net.NetMerchantSync.HostPrepareShelf))]
        [HarmonyPostfix]
        public static void OnAfterNetHostPrepareShelf(TerrainObject_TaskNPC __1)
        {
            if (__1 != null) ArsenalZoneLootSystem.SanitizeMerchantNpcData(__1.npcInteractData);
        }

        [HarmonyPatch(typeof(TradePanel), nameof(TradePanel.OpenPanel))]
        [HarmonyPostfix]
        public static void OnAfterTradePanelOpen(TradePanel __instance)
        {
            if (__instance != null && __instance.npcForsaleInventoryData != null)
            {
                ArsenalZoneLootSystem.SanitizeWandererInventory(__instance.npcForsaleInventoryData);
            }
        }

        [HarmonyPatch(typeof(NPCInteractController), nameof(NPCInteractController.GetDiscountItemIDSet))]
        [HarmonyPostfix]
        public static void OnAfterGetDiscountItemIDSet(Il2CppSystem.Collections.Generic.HashSet<int> __result)
        {
            ArsenalZoneLootSystem.OnAfterGetDiscountItemIDSet(__result);
        }

        [HarmonyPatch(typeof(NPCInteractController), nameof(NPCInteractController.GetMerchandiseUnitPrice))]
        [HarmonyPostfix]
        public static void OnAfterGetMerchandiseUnitPrice(
            ItemData __0,
            ItemAttr __1,
            Il2CppSystem.Collections.Generic.HashSet<int> __3,
            ref int __result)
        {
            ArsenalZoneLootSystem.OnAfterGetMerchandiseUnitPrice(__0, __1, __3, ref __result);
        }

        // ======================================================================
        // 智能武器词条、手搓保底词条与改装台重铸/打磨
        // ======================================================================
        [HarmonyPatch(typeof(ItemAttr_RangedWeapon), nameof(ItemAttr_RangedWeapon.GetRandomAffixes))]
        [HarmonyPrefix]
        public static bool OnBeforeGetRandomAffixes(ItemAttr_RangedWeapon __instance, float __0, ref string __result)
        {
            return ArsenalWeaponAffixSystem.OnBeforeGetRandomAffixes(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(WorkSequenceData), nameof(WorkSequenceData.OnWorkFinished))]
        [HarmonyPostfix]
        public static void OnAfterWorkFinished(WorkSequenceData __instance)
        {
            ArsenalWeaponAffixSystem.OnWorkFinished(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.RefreshMagazineReloadTime))]
        [HarmonyPostfix]
        public static void OnAfterRefreshMagazineReloadTime(BasicRangedWeapon __instance)
        {
            ArsenalMagazineHandling.OnAfterRefreshMagazineReloadTime(__instance);
            ArsenalWeaponAffixSystem.OnAfterRefreshReloadTime(__instance, isMagazine: true);
            ArsenalArmorSystem.OnAfterRefreshReloadTime(__instance, isMagazine: true);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.RefreshEachBulletReloadTime))]
        [HarmonyPostfix]
        public static void OnAfterRefreshEachBulletReloadTime(BasicRangedWeapon __instance)
        {
            ArsenalWeaponAffixSystem.OnAfterRefreshReloadTime(__instance, isMagazine: false);
            ArsenalArmorSystem.OnAfterRefreshReloadTime(__instance, isMagazine: false);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.OpenPanel))]
        [HarmonyPrefix]
        public static void OnBeforeModifyPanelOpen(WeaponModifyPanel __instance, ItemData __0)
        {
            UnderbarrelSystem.OnBeforeOpenPanel(__instance, __0);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.OpenPanel))]
        [HarmonyPostfix]
        public static void OnAfterModifyPanelOpen(WeaponModifyPanel __instance)
        {
            ArsenalWeaponAffixSystem.OnAfterModifyPanelOpenOrRefresh(__instance);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.OpenPanel))]
        [HarmonyFinalizer]
        public static Exception OnFinallyModifyPanelOpen(WeaponModifyPanel __instance, Exception __exception)
        {
            return UnderbarrelSystem.OnOpenPanelFinalizer(__instance, __exception);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.Refresh))]
        [HarmonyPostfix]
        public static void OnAfterModifyPanelRefresh(WeaponModifyPanel __instance)
        {
            ArsenalWeaponAffixSystem.OnAfterModifyPanelOpenOrRefresh(__instance);
            UnderbarrelSystem.ClosePanelIfNoModifiableSlotsRemain(__instance);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.Refresh))]
        [HarmonyFinalizer]
        public static Exception OnFinallyModifyPanelRefresh(Exception __exception)
        {
            return UnderbarrelSystem.OnRefreshFinalizer(__exception);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.ShowItemOptions))]
        [HarmonyPrefix]
        public static void OnBeforeBasicItemShowOptions(BasicItemUI __instance)
        {
            UnderbarrelSystem.OnBeforeShowItemOptions(__instance);
            ArsenalArmorModifyUI.OnBeforeShowItemOptions(__instance);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.ShowItemOptions))]
        [HarmonyFinalizer]
        public static void OnFinallyBasicItemShowOptions()
        {
            UnderbarrelSystem.OnFinallyShowItemOptions();
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.Update))]
        [HarmonyPostfix]
        public static void OnAfterModifyPanelUpdate(WeaponModifyPanel __instance)
        {
            ArsenalWeaponAffixSystem.OnAfterModifyPanelUpdate(__instance);
        }

        // ======================================================================
        // 开火、连发、弹道穿甲与冷锻重管词条钩子
        // ======================================================================
        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.Init))]
        [HarmonyPrefix]
        public static void OnBeforeBulletInit(BasicBullet __instance)
        {
            BurstFireController.OnBeforeBulletInit(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Init))]
        [HarmonyPostfix]
        public static void OnAfterWeaponInit(BasicRangedWeapon __instance)
        {
            BoltActionAudioController.OnAfterWeaponInit(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire))]
        [HarmonyPrefix]
        public static bool OnBeforeWeaponFire(BasicRangedWeapon __instance, float __0)
        {
            if (__instance == null) return true;
            if (!ArsenalDynamicWeaponsV2Controller.OnBeforeWeaponFire(__instance)) return false;
            Phase2PilotContent.RotateWeaponFireClip(__instance);
            BurstFireController.OnBeforeFire(__instance, __0);
            ArsenalTacticalV2Controller.OnBeforeFire(__instance);
            UnderbarrelSystem.OnBeforeFire(__instance);
            ArsenalWeaponAffixSystem.OnBeforeFire(__instance);
            BoltActionAudioController.OnBeforeWeaponFire(__instance);
            ArsenalArmorAudio.PushWeaponFireMuffle(__instance);
            ArsenalCrossoverVfx.PushContinuousSprayAudioThrottle(__instance);
            return true;
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire))]
        [HarmonyPostfix]
        public static void OnAfterWeaponFire(BasicRangedWeapon __instance)
        {
            if (__instance == null) return;
            ArsenalWeaponAffixSystem.OnAfterFire(__instance);
            BurstFireController.OnAfterFire(__instance);
            UnderbarrelSystem.OnAfterFire(__instance);
            ArsenalTacticalV2Controller.OnAfterFire(__instance);
            ArsenalDynamicWeaponsV2Controller.NotifyWeaponFired(__instance);
            BoltActionAudioController.OnAfterWeaponFire(__instance);
            ArsenalArmorAudio.AfterWeaponFireMuffle(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire))]
        [HarmonyFinalizer]
        public static void OnFinallyWeaponFire(BasicRangedWeapon __instance)
        {
            ArsenalCrossoverVfx.PopContinuousSprayAudioThrottle(__instance);
            ArsenalArmorAudio.PopWeaponFireMuffle(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.CanFire))]
        [HarmonyPrefix]
        public static bool OnBeforeWeaponCanFire(BasicRangedWeapon __instance, ref bool __result)
        {
            return BurstFireController.OnBeforeCanFire(__instance, ref __result);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.UpdateFiring))]
        [HarmonyPostfix]
        public static void OnAfterWeaponUpdateFiring(BasicRangedWeapon __instance)
        {
            if (__instance == null) return;
            BurstFireController.OnAfterUpdateFiring(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.PostRackCapable))]
        [HarmonyPostfix]
        public static void OnAfterWeaponPostRackCapable(BasicRangedWeapon __instance, ref bool __result)
        {
            BoltActionAudioController.OnAfterPostRackCapable(__instance, ref __result);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Reload))]
        [HarmonyPrefix]
        public static void OnBeforeWeaponReload(BasicRangedWeapon __instance)
        {
            BurstFireController.CancelBurst(__instance);
            BoltActionAudioController.CancelPendingBolt(__instance);
            ArsenalTacticalV2Controller.OnWeaponInterrupted(__instance);
            ArsenalDynamicWeaponsV2Controller.CancelChargeForWeapon(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.ReloadAssignMagazine))]
        [HarmonyPrefix]
        public static void OnBeforeWeaponReloadAssignMagazine(BasicRangedWeapon __instance, ItemData __0)
        {
            ArsenalMagazineHandling.OnBeforeReloadAssignMagazine(__instance, __0);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.FinishReload))]
        [HarmonyPostfix]
        public static void OnAfterWeaponFinishReload(BasicRangedWeapon __instance)
        {
            ArsenalMagazineHandling.OnAfterFinishReload(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.CancelReloadAndCharging))]
        [HarmonyPostfix]
        public static void OnAfterWeaponCancelReload(BasicRangedWeapon __instance)
        {
            ArsenalMagazineHandling.OnReloadEndedOrCancelled(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.InterruptReloadOrCharging))]
        [HarmonyPostfix]
        public static void OnAfterWeaponInterruptReload(BasicRangedWeapon __instance)
        {
            ArsenalMagazineHandling.OnReloadEndedOrCancelled(__instance);
        }

        [HarmonyPatch(typeof(ItemAttr_RangedWeapon), nameof(ItemAttr_RangedWeapon.SwapMagazineIntoWeapon))]
        [HarmonyPostfix]
        public static void OnAfterSwapMagazineIntoWeapon(ItemData __0)
        {
            ArsenalMagazineHandling.OnAfterSwapMagazineIntoWeapon(__0);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnHolster))]
        [HarmonyPrefix]
        public static void OnBeforeWeaponHolster(BasicRangedWeapon __instance)
        {
            BurstFireController.CancelBurst(__instance);
            BoltActionAudioController.CancelPendingBolt(__instance);
            ArsenalTacticalV2Controller.OnWeaponInterrupted(__instance);
            ArsenalDynamicWeaponsV2Controller.CancelChargeForWeapon(__instance);
            UnderbarrelSystem.OnWeaponHolsterOrDisable(__instance);
            ArsenalMagazineHandling.ClearWeaponCache(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnDisable))]
        [HarmonyPrefix]
        public static void OnBeforeWeaponDisable(BasicRangedWeapon __instance)
        {
            BurstFireController.CancelBurst(__instance);
            BoltActionAudioController.CancelPendingBolt(__instance);
            ArsenalTacticalV2Controller.OnWeaponInterrupted(__instance);
            ArsenalDynamicWeaponsV2Controller.CancelChargeForWeapon(__instance);
            UnderbarrelSystem.OnWeaponHolsterOrDisable(__instance);
            ArsenalMagazineHandling.ClearWeaponCache(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.Refresh), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterRangedWeaponInfoRefresh(RangedWeaponInfoPanel __instance)
        {
            BurstFireController.OnAfterRangedWeaponInfoRefresh(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.AutoFireButtonClick))]
        [HarmonyPrefix]
        public static bool OnBeforeAutoFireButtonClick(RangedWeaponInfoPanel __instance)
        {
            return BurstFireController.OnBeforeAutoFireClick(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.AutoFireButtonClick))]
        [HarmonyPostfix]
        public static void OnAfterAutoFireButtonClick(RangedWeaponInfoPanel __instance)
        {
            BurstFireController.OnAfterAutoFireClick(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.RefreshAutoFireButton))]
        [HarmonyPostfix]
        public static void OnAfterRefreshAutoFireButton(RangedWeaponInfoPanel __instance)
        {
            BurstFireController.OnAfterRefreshAutoFireButton(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.PlayFireEffectsOnly))]
        [HarmonyPrefix]
        public static void OnBeforePuppetFire(BasicRangedWeapon __instance)
        {
            if (__instance == null) return;
            Phase2PilotContent.RotateWeaponFireClip(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.GetBasePenetrateTime))]
        [HarmonyPostfix]
        public static void OnGetBasePenetrateTime(ItemAttr_RangedWeapon m_attr, ref int __result)
        {
            if (m_attr == null || !ZedArsenalPlugin.CfgEnableBallisticsAndPenetration.Value) return;
            if (ArsenalOverhaulCore.TryGetPenetrationSpec(m_attr.itemId, out int basePen, out _))
            {
                __result = basePen;
            }
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.Init))]
        [HarmonyPostfix]
        public static void OnBulletInit(BasicBullet __instance)
        {
            if (__instance == null) return;
            var fw = __instance.fireWeapon;
            var attr = fw != null ? fw.weaponAttr : null;
            if (ZedArsenalPlugin.CfgEnableBallisticsAndPenetration.Value && fw != null && attr != null &&
                ArsenalOverhaulCore.TryGetPenetrationSpec(attr.itemId, out int basePen, out int baseBounce))
            {
                __instance.penetrateTime = Math.Max(0, basePen + fw.affixPenetrateInt);
                __instance.bounceTime = baseBounce;
            }
            ArsenalWeaponAffixSystem.OnBulletInit(__instance);
            ArsenalArmorSystem.OnBulletInit(__instance);
            ArsenalCrossoverVfx.OnBulletInit(__instance);
            ArsenalTacticalV2Controller.OnBulletInit(__instance);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.OnHit))]
        [HarmonyPostfix]
        public static void OnBulletHit(BasicBullet __instance, bool __result)
        {
            ArsenalCrossoverVfx.OnBulletHit(__instance, __result);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.DestroyBullet))]
        [HarmonyPostfix]
        public static void OnBulletDestroy(BasicBullet __instance)
        {
            ArsenalArmorSystem.OnBulletDestroy(__instance);
            ArsenalCrossoverVfx.OnBulletDestroy(__instance);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.UseItem_RangedWeapon))]
        [HarmonyPostfix]
        public static void OnAfterUseItemRangedWeapon(BasicItemUI __instance)
        {
            try
            {
                var gc = GameController.instance;
                if (gc != null) gc.RefreshInventoryPanels();
                var pp = PlayerPanel._instance;
                if (pp != null && pp.weaponSlotUIAry != null)
                {
                    for (int i = 0; i < pp.weaponSlotUIAry.Length; i++)
                    {
                        var slot = pp.weaponSlotUIAry[i];
                        if (slot != null) slot.RefreshSlotUI();
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(ItemAttr_Magazine), nameof(ItemAttr_Magazine.IsMagazineFit))]
        [HarmonyPostfix]
        public static void OnAfterIsMagazineFit(ItemAttr_Magazine __instance, ItemAttr_RangedWeapon __0, ref bool __result)
        {
            if (!__result || __instance == null || __0 == null) return;
            Phase2PilotContent.FilterMagazineCompatibility(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnHover))]
        [HarmonyPrefix]
        public static void OnBeforeBasicItemHover(BasicItemUI __instance, bool __0)
        {
            ArsenalMagazineHandling.OnBeforeBasicItemHover(__instance, __0);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnHover))]
        [HarmonyFinalizer]
        public static void OnFinallyBasicItemHover()
        {
            ArsenalMagazineHandling.ClearActiveHoverWeapon();
        }

        [HarmonyPatch(typeof(CharacterWeaponSlotUI), nameof(CharacterWeaponSlotUI.OnHover))]
        [HarmonyPrefix]
        public static void OnBeforeWeaponSlotHover(CharacterWeaponSlotUI __instance, bool __0)
        {
            ArsenalMagazineHandling.OnBeforeWeaponSlotHover(__instance, __0);
        }

        [HarmonyPatch(typeof(CharacterWeaponSlotUI), nameof(CharacterWeaponSlotUI.OnHover))]
        [HarmonyFinalizer]
        public static void OnFinallyWeaponSlotHover()
        {
            ArsenalMagazineHandling.ClearActiveHoverWeapon();
        }

        [HarmonyPatch(typeof(InventoryPanel), nameof(InventoryPanel.HighLightInventoryItems), new[] { typeof(int), typeof(bool), typeof(InventoryPanel) })]
        [HarmonyPrefix]
        public static bool OnBeforeHighLightInventoryItemsById(int __0, bool __1)
        {
            return ArsenalMagazineHandling.OnBeforeHighlightInventoryItemById(__0, __1);
        }

        // ======================================================================
        // 第4改装槽【下挂导轨】与战术灯系统
        // ======================================================================
        [HarmonyPatch(typeof(ModHandler_GunPart), nameof(ModHandler_GunPart.BuildItemAttr))]
        [HarmonyPostfix]
        public static void OnAfterGunPartBuildItemAttr(GunPartModData __0, ItemAttr_GunPart __result)
        {
            UnderbarrelSystem.OnAfterGunPartBuildItemAttr(__0, __result);
        }

        [HarmonyPatch(typeof(ModHandler_GunPart), nameof(ModHandler_GunPart.RegisterToItemManager))]
        [HarmonyPostfix]
        public static void OnAfterGunPartRegisterToItemManager(ItemAttr_GunPart __0, GunPartModData __1)
        {
            UnderbarrelSystem.OnAfterGunPartBuildItemAttr(__1, __0);
        }

        [HarmonyPatch(typeof(ItemAttr_GunPart), nameof(ItemAttr_GunPart.GetGunPartTypeStr))]
        [HarmonyPostfix]
        public static void OnAfterGetGunPartTypeStr(GunPartType __0, ref string __result)
        {
            UnderbarrelSystem.OnAfterGetGunPartTypeStr(__0, ref __result);
        }

        [HarmonyPatch(typeof(ItemAttr_RangedWeapon), nameof(ItemAttr_RangedWeapon.IsSlotModifiable))]
        [HarmonyPostfix]
        public static void OnAfterWeaponIsSlotModifiable(ItemAttr_RangedWeapon __instance, GunPartType __0, ref bool __result)
        {
            UnderbarrelSystem.OnAfterIsSlotModifiable(__0, __instance, ref __result);
        }

        [HarmonyPatch(typeof(ItemAttr_RangedWeapon), nameof(ItemAttr_RangedWeapon.HasModifyEntry))]
        [HarmonyPostfix]
        public static void OnAfterWeaponHasModifyEntry(ItemAttr_RangedWeapon __instance, ref bool __result)
        {
            UnderbarrelSystem.OnAfterHasModifyEntry(__instance, ref __result);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.BuildSlotMarkers))]
        [HarmonyPrefix]
        public static void OnBeforeBuildSlotMarkers()
        {
            UnderbarrelSystem.EnsureSlotOrderHasUnderbarrel();
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.BuildSlotMarkers))]
        [HarmonyPostfix]
        public static void OnAfterBuildSlotMarkers(WeaponModifyPanel __instance)
        {
            UnderbarrelSystem.OnAfterBuildSlotMarkers(__instance);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.GetInstalledPartData))]
        [HarmonyPostfix]
        public static void OnAfterGetInstalledPartData(ItemData __0, GunPartType __1, ref ItemData __result)
        {
            UnderbarrelSystem.OnAfterGetInstalledPartData(__0, __1, ref __result);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.RefreshSlotMarkers))]
        [HarmonyPostfix]
        public static void OnAfterRefreshSlotMarkers(WeaponModifyPanel __instance, ItemAttr_RangedWeapon __0)
        {
            UnderbarrelSystem.OnAfterRefreshSlotMarkers(__instance, __0);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.RefreshMarkerPositions))]
        [HarmonyPostfix]
        public static void OnAfterRefreshMarkerPositions(WeaponModifyPanel __instance, Sprite __0, Il2CppSystem.Collections.Generic.Dictionary<GunPartType, Rect> __1)
        {
            UnderbarrelSystem.OnAfterRefreshMarkerPositions(__instance, __0, __1);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.GetPreviewEntry))]
        [HarmonyPrefix]
        public static bool OnBeforeGetPreviewEntry(
            WeaponModifyPanel __instance,
            GunPartType __0,
            int __1,
            ItemData __2,
            ref WeaponModifyPanel.PreviewEntry __result)
        {
            return UnderbarrelSystem.OnBeforeGetPreviewEntry(__instance, __0, __1, __2, ref __result);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.OnCandidateHoverEnter))]
        [HarmonyPrefix]
        public static void OnBeforeCandidateHoverEnter(ItemData __0)
        {
            UnderbarrelSystem.OnBeforeCandidateHoverEnter(__0);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.OnCandidateHoverEnter))]
        [HarmonyFinalizer]
        public static void OnFinallyCandidateHoverEnter()
        {
            UnderbarrelSystem.OnFinallyCandidateHoverEnter();
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.OnCandidateHoverExit))]
        [HarmonyPrefix]
        public static void OnBeforeCandidateHoverExit()
        {
            UnderbarrelSystem.OnBeforeCandidateHoverExit();
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.ComputeStats))]
        [HarmonyPostfix]
        public static void OnAfterComputeStats(WeaponModifyPanel __instance, ref WeaponModifyPanel.GunStats __result)
        {
            UnderbarrelSystem.OnAfterComputeStats(__instance, ref __result);
        }

        [HarmonyPatch(typeof(ItemAttr_RangedWeapon), nameof(ItemAttr_RangedWeapon.ChangeGunPart))]
        [HarmonyPrefix]
        public static bool OnBeforeChangeGunPart(ItemData __0, GunPartType __1, ItemData __2)
        {
            return UnderbarrelSystem.OnBeforeChangeGunPart(__0, __1, __2);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.TryInstallAttachmentOnWeaponSlot))]
        [HarmonyPostfix]
        public static void OnAfterTryInstallAttachmentOnWeaponSlot(
            BasicItemUI __instance,
            CharacterWeaponSlotUI __0,
            ItemAttr __1,
            ref bool __result)
        {
            UnderbarrelSystem.OnAfterTryInstallOnWeaponSlot(__instance, __0, __1, ref __result);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.DropOn_Default))]
        [HarmonyPostfix]
        public static void OnAfterDropOnDefault(
            BasicItemUI __instance,
            PointerEventData __0,
            ItemAttr __1,
            GameObject __2,
            ref bool __result)
        {
            UnderbarrelSystem.OnAfterDropOnDefault(__instance, __1, __2, ref __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.ClearGunPartSlots))]
        [HarmonyPostfix]
        public static void OnAfterClearGunPartSlots(ItemData __0)
        {
            UnderbarrelSystem.ClearUnderbarrelOnWeapon(__0);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.BuildDisassembleProducts))]
        [HarmonyPostfix]
        public static void OnAfterBuildDisassembleProducts(
            ItemData __0,
            Il2CppSystem.Collections.Generic.List<ItemData> __1,
            bool __4,
            BasicItemUI.DisassembleBuildResult __result)
        {
            UnderbarrelSystem.OnAfterBuildDisassembleProducts(__0, __1, __4, __result);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.BuildGunPartsRepairPlan))]
        [HarmonyPostfix]
        public static void OnAfterBuildGunPartsRepairPlan(
            ItemData __0,
            CharacterData __1,
            Il2CppSystem.Collections.Generic.List<InventoryData> __2,
            ref BasicItemUI.GunPartsRepairPlan __result)
        {
            UnderbarrelSystem.OnAfterBuildGunPartsRepairPlan(__0, __1, __2, ref __result);
        }

        // 以下 3 个回调由 UnderbarrelSystem.ApplyDynamicRepairAllPatch 在运行时按特征反射动态挂钩，不依赖编译器闭包编号
        public static void OnBeforeRepairAllCallback()
        {
            UnderbarrelSystem.OnBeforeRepairAllCallback();
        }

        public static void OnAfterRepairAllCallback(Il2CppSystem.Object __instance, ref bool __result)
        {
            UnderbarrelSystem.OnAfterRepairAllCallback(__instance, ref __result);
        }

        public static void OnFinallyRepairAllCallback()
        {
            UnderbarrelSystem.OnFinallyRepairAllCallback();
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetInstalledGunPartsPrice))]
        [HarmonyPostfix]
        public static void OnAfterGetInstalledGunPartsPrice(ItemData __instance, ref float __result)
        {
            UnderbarrelSystem.OnAfterGetInstalledGunPartsPrice(__instance, ref __result);
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemInventoryWeight))]
        [HarmonyPostfix]
        public static void OnAfterGetItemInventoryWeight(ItemData __instance, ref float __result)
        {
            UnderbarrelSystem.OnAfterGetItemInventoryWeight(__instance, ref __result);
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemDetailString))]
        [HarmonyPostfix]
        public static void OnAfterGetItemDetailString(ItemData __instance, ref string __result)
        {
            UnderbarrelSystem.OnAfterGetItemDetailString(__instance, ref __result);
            ArsenalWeaponAffixSystem.OnAfterGetItemDetailString(__instance, ref __result);
            ArsenalMagazineHandling.AppendWeaponInstalledMagNote(__instance, ref __result);
            ArsenalArmorSystem.AppendVestDetailString(__instance, ref __result);
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemTextureCacheNameString))]
        [HarmonyPostfix]
        public static void OnAfterGetItemTextureCacheNameString(ItemData __instance, ref string __result)
        {
            UnderbarrelSystem.OnAfterGetItemTextureCacheNameString(__instance, ref __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetGeneratedGunSprite))]
        [HarmonyPrefix]
        public static void OnBeforeGetGeneratedGunSprite(bool __1)
        {
            UnderbarrelSystem.OnBeforeGetGeneratedGunSprite(__1);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetGeneratedGunSprite))]
        [HarmonyFinalizer]
        public static void OnFinallyGetGeneratedGunSprite()
        {
            UnderbarrelSystem.OnFinallyGetGeneratedGunSprite();
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GenerateGunSprite))]
        [HarmonyPrefix]
        public static void OnBeforeGenerateGunSprite(
            ItemManager __instance,
            ItemData __0,
            Il2CppSystem.Collections.Generic.List<ItemManager.SpriteOffsetData> __1)
        {
            UnderbarrelSystem.OnBeforeGenerateGunSprite(__instance, __0, __1);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GenerateGunSprite))]
        [HarmonyPostfix]
        public static void OnAfterGenerateGunSprite(
            ItemData __0,
            Il2CppSystem.Collections.Generic.List<ItemManager.SpriteOffsetData> __1,
            Sprite __result)
        {
            UnderbarrelSystem.OnAfterGenerateGunSprite(__0, __1, __result);
        }

        [HarmonyPatch(typeof(ItemAttr_GunPart), nameof(ItemAttr_GunPart.Aggregate), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnAfterGunPartAggregate(ItemData __0, ref ItemAttr_GunPart.GunPartAggregate __result)
        {
            UnderbarrelSystem.OnAfterGunPartAggregate(__0, ref __result);
            ArsenalTacticalV2Controller.OnAfterGunPartAggregate(__0, ref __result);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.InitWepaonAttrs))]
        [HarmonyPostfix]
        public static void OnAfterInitWeaponAttrs(BasicRangedWeapon __instance)
        {
            UnderbarrelSystem.OnAfterInitWeaponAttrs(__instance);
            ArsenalWeaponAffixSystem.OnAfterInitWeaponAttrs(__instance);
            BurstFireController.OnAfterInitWeaponAttrs(__instance);
            ArsenalMagazineHandling.CaptureAndApplyInstalledMagMoveSpeed(__instance);
            ArsenalTacticalV2Controller.OnAfterInitWeaponAttrs(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.RefreshWeaponAttrs))]
        [HarmonyPostfix]
        public static void OnAfterRefreshWeaponAttrs(BasicRangedWeapon __instance)
        {
            BurstFireController.OnAfterRefreshWeaponAttrs(__instance);
        }

        [HarmonyPatch(typeof(ItemAttr_GunPart), nameof(ItemAttr_GunPart.IsAmmoCompatible), new[] { typeof(ItemAttr_RangedWeapon) })]
        [HarmonyPostfix]
        public static void OnAfterIsAmmoCompatible(ItemAttr_GunPart __instance, ItemAttr_RangedWeapon __0, ref bool __result)
        {
            ArsenalAttachmentRules.OnAfterIsAmmoCompatible(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetAvailableGunParts))]
        [HarmonyPostfix]
        public static void OnAfterGetAvailableGunParts(ItemAttr_RangedWeapon __1, Il2CppSystem.Collections.Generic.List<ItemAttr_GunPart> __result)
        {
            ArsenalAttachmentRules.FilterAvailableGunParts(__result, __1);
        }

        [HarmonyPatch(typeof(WeaponModifyPanel), nameof(WeaponModifyPanel.GetCandidates))]
        [HarmonyPostfix]
        public static void OnAfterModifyPanelGetCandidates(WeaponModifyPanel __instance, GunPartType __0, Il2CppSystem.Collections.Generic.List<ItemData> __result)
        {
            ArsenalAttachmentRules.FilterModifyCandidates(__instance, __0, __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.LightOnAndOff))]
        [HarmonyPrefix]
        public static bool OnBeforeLightOnAndOff(HumanCharacterController __instance)
        {
            if (ArsenalArmorSystem.AllowVanillaLightBypass) return true;
            if (!ArsenalArmorSystem.OnBeforeLightOnAndOff(__instance)) return false;
            return UnderbarrelSystem.OnBeforeLightOnAndOff(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.UpdateHandFlashLightAim))]
        [HarmonyPostfix]
        public static void OnAfterUpdateHandFlashLightAim(HumanCharacterController __instance)
        {
            UnderbarrelSystem.OnAfterUpdateHandFlashLightAim(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.UpdateHand_RangedWeapon))]
        [HarmonyPostfix]
        public static void OnAfterUpdateHandRangedWeapon(HumanCharacterController __instance)
        {
            UnderbarrelSystem.OnAfterUpdateHandFlashLightAim(__instance);
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.ItemDescription), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAfterGetItemDescription(ItemAttr __instance, ref string __result)
        {
            ArsenalIndustryBridge.OnAfterGetItemDescription(__instance, ref __result);
            ArsenalMagazineHandling.AppendMagazineHandlingNote(__instance, ref __result);
        }

        // ======================================================================
        // v2.0.0 单兵战术护具、服装 %10 映射、插板防弹对抗与 uGUI 改造台钩子
        // ======================================================================
        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetRandomDataByAttr), new[] { typeof(ItemAttr), typeof(bool), typeof(bool) })]
        [HarmonyPostfix]
        public static void OnAfterGetRandomDataByAttr(ItemAttr __0, ref ItemData __result)
        {
            ArsenalArmorSystem.OnAfterGetRandomDataByAttr(__0, ref __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetClothingSprite), new[] { typeof(int) })]
        [HarmonyPrefix]
        public static bool OnBeforeGetClothingSpriteById(int __0, ref Sprite __result)
        {
            return ArsenalArmorSystem.OnBeforeGetClothingSprite(__0, ref __result);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetClothingSprite), new[] { typeof(int), typeof(ItemData) })]
        [HarmonyPrefix]
        public static bool OnBeforeGetClothingSpriteWithData(int __0, ref Sprite __result)
        {
            return ArsenalArmorSystem.OnBeforeGetClothingSprite(__0, ref __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetHumanClothingSheetSprites))]
        [HarmonyPrefix]
        public static bool OnBeforeGetHumanClothingSheetSprites(int __0, ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Sprite> __result)
        {
            return ArsenalArmorSystem.OnBeforeGetHumanClothingSheetSprites(__0, ref __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshWornHatSprites), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnAfterRefreshWornHatSprites(HumanCharacterController __instance, ItemData __0)
        {
            ArsenalArmorSystem.OnAfterRefreshWornHatSprites(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshOrdinaryHatScale))]
        [HarmonyPostfix]
        public static void OnAfterRefreshOrdinaryHatScale(HumanCharacterController __instance)
        {
            ArsenalArmorSystem.OnAfterRefreshOrdinaryHatScale(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshWornHeadDecorationSprites), new[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnAfterRefreshWornHeadDecorationSprites(HumanCharacterController __instance, ItemData __0)
        {
            ArsenalArmorSystem.OnAfterRefreshWornHeadDecorationSprites(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshWornFaceMaskSprites))]
        [HarmonyPostfix]
        public static void OnAfterRefreshWornFaceMaskSprites(HumanCharacterController __instance, ItemData __0)
        {
            ArsenalArmorSystem.OnAfterRefreshWornFaceMaskSprites(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshWornCloakSprites))]
        [HarmonyPostfix]
        public static void OnAfterRefreshWornCloakSprites(HumanCharacterController __instance, ItemData __0)
        {
            ArsenalArmorSystem.OnAfterRefreshWornCloakSprites(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetArmorPoints))]
        [HarmonyPostfix]
        public static void OnAfterGetArmorPoints(ItemData __0, ref float __result)
        {
            ArsenalArmorSystem.OnAfterGetArmorPoints(__0, ref __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshEquipmentGains))]
        [HarmonyPrefix]
        public static void OnBeforeRefreshEquipmentGains(HumanCharacterController __instance)
        {
            ArsenalArmorSystem.PushEquipHumanContext(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshEquipmentGains))]
        [HarmonyPostfix]
        public static void OnAfterRefreshEquipmentGains(HumanCharacterController __instance)
        {
            ArsenalArmorSystem.OnAfterRefreshEquipmentGains(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RefreshEquipmentGains))]
        [HarmonyFinalizer]
        public static void OnFinallyRefreshEquipmentGains()
        {
            ArsenalArmorSystem.PopEquipHumanContext();
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.stealthSightScale), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAfterGetStealthSightScale(HumanCharacterController __instance, ref float __result)
        {
            ArsenalArmorSystem.OnAfterGetStealthSightScale(__instance, ref __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.GetClothingHazardDamageMultiplier))]
        [HarmonyPostfix]
        public static void OnAfterGetClothingHazardDamageMultiplier(HumanCharacterController __instance, ClothingHazard __0, ref float __result)
        {
            ArsenalArmorSystem.OnAfterGetClothingHazardDamageMultiplier(__instance, __0, ref __result);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnHit))]
        [HarmonyPrefix]
        public static void OnBeforeHumanOnHit(
            HumanCharacterController __instance,
            ref float __0,
            Vector2 __1,
            Vector2 __2,
            CharacterBodyPart __3)
        {
            ArsenalArmorSystem.OnBeforeHumanOnHit(__instance, ref __0, __1, __2, __3);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitCharacter))]
        [HarmonyPrefix]
        public static void OnBeforeBulletHitCharacter(BasicBullet __instance)
        {
            ArsenalArmorSystem.PushBulletHitContext(__instance);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitCharacter))]
        [HarmonyFinalizer]
        public static void OnFinallyBulletHitCharacter()
        {
            ArsenalArmorSystem.PopBulletHitContext();
        }

        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemTotalWeight))]
        [HarmonyPostfix]
        public static void OnAfterGetItemTotalWeight(ItemData __instance, ref float __result)
        {
            ArsenalArmorSystem.OnAfterGetItemTotalWeight(__instance, ref __result);
        }

        [HarmonyPatch(typeof(ButtonsPanel), nameof(ButtonsPanel.ShowButtons), new Type[]
        {
            typeof(RectTransform),
            typeof(Il2CppSystem.Collections.Generic.List<UnityEngine.UI.Button>)
        })]
        [HarmonyPrefix]
        public static void OnBeforeButtonsPanelShowButtons(
            RectTransform __0,
            Il2CppSystem.Collections.Generic.List<UnityEngine.UI.Button> __1)
        {
            ArsenalArmorModifyUI.InjectVestModifyMenuButton(__0, __1);
            ArsenalTacticalV2Controller.InjectStockFoldMenuButton(__0, __1);
        }

        [HarmonyPatch(typeof(ButtonsPanel), nameof(ButtonsPanel.ClosePanel))]
        [HarmonyPostfix]
        public static void OnAfterButtonsPanelClosePanel()
        {
            try
            {
                var bp = ButtonsPanel._instance;
                if (bp == null || !bp.gameObject.activeInHierarchy)
                {
                    ArsenalArmorModifyUI.CleanupInjectedVestMenuButton();
                    ArsenalTacticalV2Controller.CleanupStockFoldMenuButton();
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]
        [HarmonyPrefix]
        public static bool OnBeforeTryOpenPlayerPanel()
        {
            if (ArsenalDevSupplyUI.IsOpen)
            {
                ArsenalDevSupplyUI.Close();
                return false;
            }
            if (ArsenalArmorModifyUI.IsOpen)
            {
                ArsenalArmorModifyUI.Close();
                return false;
            }
            return !ArsenalArmorModifyUI.IsInCloseCooldown && !ArsenalDevSupplyUI.IsInCloseCooldown;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]
        [HarmonyPrefix]
        public static bool OnBeforeTryClosePanels(ref bool __result)
        {
            if (ArsenalDevSupplyUI.IsOpen)
            {
                ArsenalDevSupplyUI.Close();
                __result = true;
                return false;
            }
            if (ArsenalArmorModifyUI.IsOpen)
            {
                ArsenalArmorModifyUI.Close();
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnBeforeUpdateCharacterInput()
        {
            return !ArsenalArmorModifyUI.IsOpen &&
                   !ArsenalArmorModifyUI.IsInCloseCooldown &&
                   !ArsenalDevSupplyUI.IsOpen &&
                   !ArsenalDevSupplyUI.IsInCloseCooldown;
        }

        // ======================================================================
        // v2.0.0 四目夜视帧请求保险 ＋ Altyn 防弹面罩低通闷音声学系统钩子
        // ======================================================================
        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.RequestNightVisionIfOn), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterRequestNightVisionIfOn(HumanCharacterController __instance)
        {
            ArsenalArmorSystem.OnAfterRequestNightVisionIfOn(__instance);
        }

        [HarmonyPatch(typeof(AudioController), nameof(AudioController.PlayAt), new[]
        {
            typeof(AudioClip),
            typeof(Vector3),
            typeof(float),
            typeof(AudioSpatial),
            typeof(float),
            typeof(AudioCategory)
        })]
        [HarmonyPrefix]
        public static void OnBeforeAudioControllerPlayAt(ref AudioClip __0, ref float __2, AudioCategory __5)
        {
            ArsenalArmorAudio.OnBeforeAudioPlayAt(ref __0, ref __2, __5);
        }

        [HarmonyPatch(typeof(AudioController), nameof(AudioController.PlayScaled), new[] { typeof(AudioClip), typeof(float) })]
        [HarmonyPrefix]
        public static void OnBeforeAudioControllerPlayScaled(AudioController __instance, ref AudioClip __0, ref float __1)
        {
            ArsenalArmorAudio.OnBeforeAudioPlayScaled(__instance, ref __0, ref __1);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.PlayReloadStartSoundOnly), new Type[0])]
        [HarmonyPrefix]
        public static void OnBeforePlayReloadStartSoundOnly(BasicRangedWeapon __instance)
        {
            ArsenalArmorAudio.PushWeaponReloadMuffle(__instance, isFinish: false);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.PlayReloadStartSoundOnly), new Type[0])]
        [HarmonyFinalizer]
        public static void OnFinallyPlayReloadStartSoundOnly(BasicRangedWeapon __instance)
        {
            ArsenalArmorAudio.PopWeaponReloadMuffle(__instance, isFinish: false);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.PlayReloadFinishSoundOnly), new Type[0])]
        [HarmonyPrefix]
        public static void OnBeforePlayReloadFinishSoundOnly(BasicRangedWeapon __instance)
        {
            ArsenalArmorAudio.PushWeaponReloadMuffle(__instance, isFinish: true);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.PlayReloadFinishSoundOnly), new Type[0])]
        [HarmonyFinalizer]
        public static void OnFinallyPlayReloadFinishSoundOnly(BasicRangedWeapon __instance)
        {
            ArsenalArmorAudio.PopWeaponReloadMuffle(__instance, isFinish: true);
        }

        [HarmonyPatch(typeof(BasicExplosion), nameof(BasicExplosion.PlayExplosionAudio), new Type[0])]
        [HarmonyPrefix]
        public static void OnBeforeBasicExplosionAudio(BasicExplosion __instance)
        {
            ArsenalArmorAudio.OnBeforeExplosionAudio(__instance);
        }

        [HarmonyPatch(typeof(BasicExplosion), nameof(BasicExplosion.PlayExplosionAudio), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterBasicExplosionAudio(BasicExplosion __instance)
        {
            ArsenalArmorAudio.OnAfterExplosionAudio(__instance);
        }

        [HarmonyPatch(typeof(WeatherController), nameof(WeatherController.FadeRainSourceTowardTarget), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterFadeRainSourceTowardTarget(WeatherController __instance)
        {
            ArsenalArmorAudio.OnAfterFadeRainSource(__instance);
        }

        // ======================================================================
        // v2.0.0 Stage 2B 动态换片（RPG-7 实空图同步）与绝地潜兵蓄力控制钩子
        // ======================================================================
        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.RefreshWeaponSprite), new Type[0])]
        [HarmonyPostfix]
        public static void OnAfterRefreshWeaponSprite(BasicRangedWeapon __instance)
        {
            ArsenalDynamicWeaponsV2Controller.OnAfterRefreshWeaponSprite(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnFireButtonDown), new Type[0])]
        [HarmonyPrefix]
        public static bool OnBeforeFireButtonDown(BasicRangedWeapon __instance)
        {
            return ArsenalDynamicWeaponsV2Controller.OnBeforeFireButtonDown(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnFireHold), new Type[0])]
        [HarmonyPrefix]
        public static bool OnBeforeFireHold(BasicRangedWeapon __instance)
        {
            return ArsenalDynamicWeaponsV2Controller.OnBeforeFireHold(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnFireRelease), new Type[0])]
        [HarmonyPrefix]
        public static bool OnBeforeFireRelease(BasicRangedWeapon __instance)
        {
            return ArsenalDynamicWeaponsV2Controller.OnBeforeFireRelease(__instance);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseDown_Leven), new[] { typeof(int) })]
        [HarmonyPrefix]
        public static bool OnBeforePlayerMouseDown(HumanCharacterController __instance, int __0)
        {
            return ArsenalDynamicWeaponsV2Controller.OnPlayerMouseDown(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseHold_Leven), new[] { typeof(int) })]
        [HarmonyPrefix]
        public static bool OnBeforePlayerMouseHold(HumanCharacterController __instance, int __0)
        {
            return ArsenalDynamicWeaponsV2Controller.OnPlayerMouseHold(__instance, __0);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseUp_Leven), new[] { typeof(int) })]
        [HarmonyPrefix]
        public static bool OnBeforePlayerMouseUp(HumanCharacterController __instance, int __0)
        {
            return ArsenalDynamicWeaponsV2Controller.OnPlayerMouseUp(__instance, __0);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.CalculateItemWeight), new[] { typeof(ItemAttr), typeof(ItemType), typeof(bool), typeof(float) })]
        [HarmonyPostfix]
        public static void OnAfterCalculateItemWeight(ItemAttr __0, ItemType __1, bool __2, float __3, ref float __result)
        {
            ArsenalZoneLootSystem.OnAfterCalculateItemWeight(__0, __1, __2, ref __result);
        }
    }
}
