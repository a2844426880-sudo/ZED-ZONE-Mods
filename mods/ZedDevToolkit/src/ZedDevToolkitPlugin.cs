using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ZedDevToolkit
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public class ZedDevToolkitPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.devtoolkit";
        public const string MOD_NAME = "废土测试调试台 / ZedDevToolkit";
        public const string MOD_VERSION = "1.1.0";

        internal static ManualLogSource LogSource;
        private static ConfigFile _configFile;
        private Harmony _harmony;

        internal static ConfigEntry<KeyCode> CfgTogglePanelKey;
        internal static ConfigEntry<KeyCode> CfgQuickHealKey;
        internal static ConfigEntry<KeyCode> CfgToggleGodKey;
        internal static ConfigEntry<bool> CfgEnableShiftClickTeleport;
        internal static ConfigEntry<bool> CfgTeleportWithVehicle;
        internal static ConfigEntry<bool> CfgTeleportAvoidWater;
        internal static ConfigEntry<bool> CfgCloseMapAfterTeleport;
        internal static ConfigEntry<bool> CfgShowCornerBadge;
        internal static ConfigEntry<bool> CfgRememberIslandReturnPos;

        internal static void LogInfo(string msg) => LogSource?.LogInfo("[ZedDevToolkit] " + msg);
        internal static void LogWarn(string msg) => LogSource?.LogWarning("[ZedDevToolkit] " + msg);
        internal static void LogError(string msg) => LogSource?.LogError("[ZedDevToolkit] " + msg);

        internal static void SaveConfigSafe()
        {
            try
            {
                if (CfgEnableShiftClickTeleport != null) CfgEnableShiftClickTeleport.Value = DevCheatState.EnableShiftClickMapTeleport;
                if (CfgTeleportWithVehicle != null) CfgTeleportWithVehicle.Value = DevCheatState.TeleportWithVehicle;
                if (CfgTeleportAvoidWater != null) CfgTeleportAvoidWater.Value = DevCheatState.TeleportAvoidWater;
                if (CfgCloseMapAfterTeleport != null) CfgCloseMapAfterTeleport.Value = DevCheatState.CloseMapAfterTeleport;
                if (CfgShowCornerBadge != null) CfgShowCornerBadge.Value = DevCheatState.ShowCornerBadge;
                if (CfgRememberIslandReturnPos != null) CfgRememberIslandReturnPos.Value = DevCheatState.RememberIslandReturnPos;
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

            BindConfigs();
            DevCheatState.SyncFromConfig();

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<DevToolkitBehaviour>();
            }
            catch (Exception ex)
            {
                LogWarn("IL2CPP 类型注册提示: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                _harmony.PatchAll(typeof(DevMapTeleportPatches));
                _harmony.PatchAll(typeof(DevStateAndCombatPatches));
                _harmony.PatchAll(typeof(DevBuildCraftWorldPatches));
                _harmony.PatchAll(typeof(DevToolkitInputShieldPatches));
                _harmony.PatchAll(typeof(DevNetStressChatPatches));
                DevNetStressTester.Initialize();
                LogInfo("全部 Harmony 测试调试补丁注入完成！");
            }
            catch (Exception ex)
            {
                LogError("Harmony 补丁注入失败: " + ex);
            }

            try
            {
                var host = AddComponent<DevToolkitBehaviour>();
                if (host != null && host.gameObject != null)
                {
                    UnityEngine.Object.DontDestroyOnLoad(host.gameObject);
                }
            }
            catch (Exception ex)
            {
                LogWarn("挂载常驻行为组件失败: " + ex.Message);
            }

            LogInfo($"v{MOD_VERSION} 已加载！按 [{CfgTogglePanelKey.Value}] 打开测试调试台，大地图按住 Shift + 左键即可秒传。");
        }

        private void BindConfigs()
        {
            CfgTogglePanelKey = Config.Bind("01_Hotkeys", "TogglePanelKey", KeyCode.F4,
                "打开或收起「废土测试调试台」悬浮控制台快捷键。");

            CfgQuickHealKey = Config.Bind("01_Hotkeys", "QuickFullRestoreKey", KeyCode.None,
                "可选快捷键：一键回满全状态与全部身体部位伤势（默认 None，防快捷键冲突，可自行设为如 F8/F12 等）。");

            CfgToggleGodKey = Config.Bind("01_Hotkeys", "QuickToggleGodModeKey", KeyCode.None,
                "可选快捷键：一键切换角色无敌模式（默认 None，推荐使用 F4 控制台开关或自行绑定）。");

            CfgEnableShiftClickTeleport = Config.Bind("02_MapTeleport", "EnableShiftClickTeleport", true,
                "在大地图中按住 Shift + 鼠标左键直接秒传到鼠标所指位置。");

            CfgTeleportWithVehicle = Config.Bind("02_MapTeleport", "TeleportWithVehicle", true,
                "正在驾驶载具时传送，默认连人带车一起安全传送过去。");

            CfgTeleportAvoidWater = Config.Bind("02_MapTeleport", "TeleportAvoidWater", true,
                "传送到地表深水区边缘时自动微调到最近安全陆地，避免落水。");

            CfgCloseMapAfterTeleport = Config.Bind("02_MapTeleport", "CloseMapAfterTeleport", true,
                "点击地图传送后自动关闭 PDA 大地图回到实机画面。");

            CfgShowCornerBadge = Config.Bind("03_UI", "ShowCornerBadge", true,
                "游戏内屏幕右上偏下区域显示紧凑小按钮提示当前测试开关与 [F4 调试台] 入口。");

            CfgRememberIslandReturnPos = Config.Bind("02_MapTeleport", "RememberIslandReturnPos", true,
                "在 1 岛与 2 岛之间直接切换时，记住各自离开前的地表位置方便反复横跳。");
        }
    }

    public sealed class DevToolkitBehaviour : MonoBehaviour
    {
        public DevToolkitBehaviour(IntPtr ptr) : base(ptr) { }

        private float _nextPeriodicTick;

        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
        }

        private void FixedUpdate()
        {
            DevPerfDiagnostics.MarkFixedUpdateTick();
        }

        private void Update()
        {
            DevPerfDiagnostics.TickPerFrame();
            DevIslandTeleport.Tick();
            DevToolkitPanelUI.HandleHotkeys();
            DevNetStressTester.TickUpdate(DevToolkitPanelUI.IsPanelOpen && DevToolkitPanelUI.IsNetStressTabActive);

            float now = Time.unscaledTime;
            if (now >= _nextPeriodicTick)
            {
                _nextPeriodicTick = now + 0.25f;
                TickPeriodicCheats();
            }
        }

        private void LateUpdate()
        {
            DevPerfDiagnostics.MarkLateUpdateTick();
            DevToolkitPanelUI.MaintainCursorWhenOpen();
        }

        private void OnGUI()
        {
            DevToolkitPanelUI.DrawGUI();
        }

        private void OnDestroy()
        {
            DevNetStressTester.Shutdown();
            DevPerfDiagnostics.AbortProfiling();
            DevIslandTeleport.ResetRuntimeState();
            DevToolkitPanelUI.OnDestroyed();
        }

        [HideFromIl2Cpp]
        private static void TickPeriodicCheats()
        {
            try
            {
                var gc = GameController.instance;
                if (gc == null) return;
                var player = gc.playerCharacter;
                if (player == null) return;

                if (DevCheatState.LockVitals)
                {
                    DevStateAndCombatPatches.MaintainVitalsFull(player);
                }

                if (DevCheatState.LockClearWeather)
                {
                    var wc = WeatherController.instance;
                    if (wc != null && (wc.isRaining || wc.bloodRainActive))
                    {
                        if (wc.isRaining) wc.StopRain();
                        if (wc.bloodRainActive) wc.StopBloodRain();
                        wc.ClearWeatherEffects();
                    }
                }

                if (DevCheatState.LockVehicleResources && player.isDriving && player.drivingVehicle != null)
                {
                    DevBuildCraftWorldPatches.RefillVehicleResourcesOnly(player.drivingVehicle);
                }
            }
            catch { }
        }
    }
}
