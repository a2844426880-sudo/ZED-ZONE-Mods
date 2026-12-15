using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ZedRoadFix
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public class ZedRoadFixPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.roadfix";
        public const string MOD_NAME = "废土公路畅行修复 / ZedRoadFix";
        public const string MOD_VERSION = "1.0.4";

        internal static ManualLogSource LogSource;
        private static ConfigFile _configFile;
        private Harmony _harmony;

        // 01_Master
        internal static ConfigEntry<bool> EnableRoadFix;

        // 02_RoadNetwork
        internal static ConfigEntry<bool> EnableDeadEndStitching;
        internal static ConfigEntry<bool> EnableWildernessHighways;
        internal static ConfigEntry<int> WildernessGapChunkThreshold;
        internal static ConfigEntry<bool> EnablePoiAndNemesisLinks;
        internal static ConfigEntry<bool> EnableCoastalRingRoad;

        // 03_DrivingComfort
        internal static ConfigEntry<AccidentWreckMode> AccidentMode;
        internal static ConfigEntry<float> AccidentDensityMultiplier;
        internal static ConfigEntry<int> MinClearLaneTiles;
        internal static ConfigEntry<bool> EnableShoulderClearance;
        internal static ConfigEntry<int> ShoulderExtraClearTiles;
        internal static ConfigEntry<bool> EnableWideRoadsForLargeVehicles;
        internal static ConfigEntry<int> ExtraRoadHalfWidth;
        internal static ConfigEntry<bool> EnableWildernessRoadsideFacilities;

        // 04_MapAndVisuals
        internal static ConfigEntry<bool> EnableClearMapRoadColors;

        // 05_LegacySaveProtection
        internal static ConfigEntry<bool> EnableLegacySaveSafePatch;
        internal static ConfigEntry<bool> NeverOverwriteVanillaRoadBin;

        // 06_UI_And_Hotkeys
        internal static ConfigEntry<KeyCode> TogglePanelKey;
        internal static ConfigEntry<bool> EnableHealthSummaryBanner;

        // 08_NavigationAndAutopilot
        internal static ConfigEntry<RoadNavPreference> NavRoadPreference;
        internal static ConfigEntry<bool> NavMapPreviewUseRoads;
        internal static ConfigEntry<AutopilotDrivingStyle> AutopilotDriveStyle;
        internal static ConfigEntry<bool> EnableAutopilotSmartWheelbase;
        internal static ConfigEntry<bool> EnableAutopilotAntiStubbornStuck;

        internal static void LogInfo(string msg) => LogSource?.LogInfo("[ZedRoadFix] " + msg);
        internal static void LogWarn(string msg) => LogSource?.LogWarning("[ZedRoadFix] " + msg);
        internal static void LogError(string msg) => LogSource?.LogError("[ZedRoadFix] " + msg);

        internal static void SaveConfigSafe()
        {
            try
            {
                _configFile?.Save();
            }
            catch (Exception ex)
            {
                LogWarn("保存配置失败: " + ex.Message);
            }
        }

        public override void Load()
        {
            LogSource = Log;
            _configFile = Config;

            BindAllConfigs();

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<RoadFixPanelBehaviour>();
            }
            catch (Exception ex)
            {
                LogWarn("IL2CPP 类型注册提示: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                _harmony.PatchAll(typeof(RoadBridgePatches));
                _harmony.PatchAll(typeof(RoadDrivingComfortPatches));
                _harmony.PatchAll(typeof(RoadFixInputShieldPatches));
                _harmony.PatchAll(typeof(RoadAutopilotPatches));
                LogInfo("全部 Harmony 路网、导航与自动驾驶补丁注入完成！");
            }
            catch (Exception ex)
            {
                LogError("Harmony 补丁注入失败: " + ex);
            }

            try
            {
                var host = AddComponent<RoadFixPanelBehaviour>();
                if (host != null && host.gameObject != null)
                {
                    UnityEngine.Object.DontDestroyOnLoad(host.gameObject);
                }
            }
            catch (Exception ex)
            {
                LogWarn("挂载 F5 控制台失败: " + ex.Message);
            }

            LogInfo($"v{MOD_VERSION} 已加载！按 [{TogglePanelKey.Value}] 打开废土公路畅行修复控制台与路网体检报告。");
        }

        private void BindAllConfigs()
        {
            EnableRoadFix = Config.Bind("01_Master", "EnableRoadFix", true,
                "模组总开关；关闭后所有路网增强、清障与着色均原样放行（已生成到区块上的旧砖块保持不变）。");

            EnableDeadEndStitching = Config.Bind("02_RoadNetwork", "EnableDeadEndStitching", true,
                "断头路自动缝合：扫描全图所有像素级/中心线连通分量与孤立断头，按避水避建筑 A* 自动将碎片缝合成一体主网。");

            EnableWildernessHighways = Config.Bind("02_RoadNetwork", "EnableWildernessHighways", true,
                "荒野真空区穿林补路：探测连续大片无路空白区块并自动架设一条连通两侧最近主干道的穿越路。");

            WildernessGapChunkThreshold = Config.Bind("02_RoadNetwork", "WildernessGapChunkThreshold", 6,
                new ConfigDescription("触发荒野补路的连续无路窗口阈值（单位：区块，6 表示约 576x576 格以上纯野地必补通）。",
                    new AcceptableValueRange<int>(3, 16)));

            EnablePoiAndNemesisLinks = Config.Bind("02_RoadNetwork", "EnablePoiAndNemesisLinks", true,
                "孤立地标 & 钢铁秩序基地接网：将原版未连路 POI 区块及 ZedNemesis 前哨/司令部大门无缝接进主干网（未装 ZedNemesis 时零依赖静默跳过）。");

            EnableCoastalRingRoad = Config.Bind("02_RoadNetwork", "EnableCoastalRingRoad", false,
                "【推荐可选】环岛外环公路：默认关闭；开启后沿岛屿外缘安全陆地区块串联一条外环通道，适合绕开中心大尸潮沿海跑图。");

            AccidentMode = Config.Bind("03_DrivingComfort", "AccidentWreckMode", AccidentWreckMode.ShoulderThinning,
                "路中车祸残骸策略：Vanilla=原版不动 / ShoulderThinning=减薄并强制往路肩推（默认推荐） / ClearAll=纯享无车祸畅通公路。");

            AccidentDensityMultiplier = Config.Bind("03_DrivingComfort", "AccidentDensityMultiplier", 0.30f,
                new ConfigDescription("ShoulderThinning 模式下车祸点保留密度倍率（0.30 约减薄 70%）。",
                    new AcceptableValueRange<float>(0.05f, 1.00f)));

            MinClearLaneTiles = Config.Bind("03_DrivingComfort", "MinClearLaneTiles", 5,
                new ConfigDescription("ShoulderThinning 模式下路面中轴至少强制腾空的纯净行车格宽（默认 5 格，足够通过大型房车与机甲）。",
                    new AcceptableValueRange<int>(1, 12)));

            EnableShoulderClearance = Config.Bind("03_DrivingComfort", "EnableShoulderClearance", true,
                "【推荐默认开启】路肩退树防剐蹭：加宽公路两侧树木/矮植被/藤蔓退让距离，减少大车剐蹭卡死。");

            ShoulderExtraClearTiles = Config.Bind("03_DrivingComfort", "ShoulderExtraClearTiles", 2,
                new ConfigDescription("路肩额外向路外推开的清晰防撞缓冲格数（0~4）。",
                    new AcceptableValueRange<int>(0, 4)));

            EnableWideRoadsForLargeVehicles = Config.Bind("03_DrivingComfort", "EnableWideRoadsForLargeVehicles", false,
                "【推荐可选】大车 / 房车 / 机甲加宽公路：默认关闭；开启后向公路外侧拓宽 ExtraRoadHalfWidth 格。");

            ExtraRoadHalfWidth = Config.Bind("03_DrivingComfort", "ExtraRoadHalfWidth", 1,
                new ConfigDescription("大车模式单侧额外加宽格数（1~2，+1 即总宽增加 2 格）。",
                    new AcceptableValueRange<int>(1, 2)));

            EnableWildernessRoadsideFacilities = Config.Bind("03_DrivingComfort", "EnableWildernessRoadsideFacilities", false,
                "【推荐可选】荒野长途路边补给点：默认关闭；开启后在新打通的漫长荒野新路中段有概率标记生成原版轻量休息区或加油亭。");

            EnableClearMapRoadColors = Config.Bind("04_MapAndVisuals", "EnableClearMapRoadColors", true,
                "【推荐默认开启】大地图道路清晰显色：提高公路在大/小地图树海上的对比度，一眼分辨高速与土路。");

            EnableLegacySaveSafePatch = Config.Bind("05_LegacySaveProtection", "EnableLegacySaveSafePatch", true,
                "老存档安全增量修复：对旧存档在内存补缝并自动避让玩家自建区块外扩 12 格，纯荒野旧块仅安全铺路面不碰玩家设施。");

            NeverOverwriteVanillaRoadBin = Config.Bind("05_LegacySaveProtection", "NeverOverwriteVanillaRoadBin", true,
                "原版缓存零污染锁：绝不覆写玩家原版 RoadCache/road.bin；改用独立 road_zedroadfix.bin 与内存叠加，卸载模组瞬间无损还原。");

            TogglePanelKey = Config.Bind("06_UI_And_Hotkeys", "TogglePanelKey", KeyCode.F5,
                "呼出/收起游戏内「废土公路畅行修复控制台 + 路网体检报告」浮窗快捷键（设为 None 可禁用面板）。");

            EnableHealthSummaryBanner = Config.Bind("06_UI_And_Hotkeys", "EnableHealthSummaryBanner", true,
                "载入地图完成修复后，在控制台日志与 F5 体检面板展示「修复前后对比摘要」。");

            NavRoadPreference = Config.Bind("08_NavigationAndAutopilot", "NavRoadPreference", RoadNavPreference.PreferRoads,
                "导航公路优先策略：Vanilla=原版常抄野地近路 / PreferRoads=公路优先（默认推荐，提高纯野地代价5倍、保护公路局部小障不抬价并禁止导航拉直切穿树林） / StrictRoads=严格沿公路走（提高纯野地代价12倍，绝不轻易离开公路）。");

            NavMapPreviewUseRoads = Config.Bind("08_NavigationAndAutopilot", "NavMapPreviewUseRoads", true,
                "大地图 / 徒步标点预览线沿公路规划：修复原版未上车时按 M 标点蓝线直接直线横穿荒野的机制，让大地图预估路线与实际驾车路线一致（切换后点刷新路线即可重绘）。");

            AutopilotDriveStyle = Config.Bind("08_NavigationAndAutopilot", "AutopilotDriveStyle", AutopilotDrivingStyle.Cruising,
                "自动驾驶巡航与过弯手感档位：Vanilla=原版保守低速(11m/s) / Cruising=顺畅巡航(16.5m/s, 推荐，兼顾手感与安全) / Express=废土高速(22m/s，极速仍受车辆自身引擎上限保护)。");

            EnableAutopilotSmartWheelbase = Config.Bind("08_NavigationAndAutopilot", "EnableAutopilotSmartWheelbase", true,
                "自适应车长轴距：自动读取车辆尺寸/碰撞箱长度取代原版写死 2.8m 轴距，大幅减少长轴卡车与房车自动驾驶过弯甩尾画龙。");

            EnableAutopilotAntiStubbornStuck = Config.Bind("08_NavigationAndAutopilot", "EnableAutopilotAntiStubbornStuck", true,
                "防小杂物误卡 & 增强脱困耐心：温和放宽低血量可碎小障碍判定、避免撞碎小路障急刹至停，并在连续倒车脱困窗口内提供最多 3 次额外宽容次数防止轻易中断放弃。");
        }
    }
}
