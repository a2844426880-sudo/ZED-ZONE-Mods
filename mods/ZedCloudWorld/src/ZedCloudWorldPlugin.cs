using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ZedCloudWorld
{
    [BepInPlugin(MOD_GUID, MOD_NAME, MOD_VERSION)]
    public sealed class ZedCloudWorldPlugin : BasePlugin
    {
        public const string MOD_GUID = "com.xiyue.zedzone.cloudworld";
        public const string MOD_NAME = "ZedCloudWorld (废土云境·共享云世界)";
        public const string MOD_VERSION = "1.0.0";

        internal static ManualLogSource LogSource;
        internal static ConfigEntry<KeyCode> CfgToggleKey;

        private Harmony _harmony;

        public override void Load()
        {
            LogSource = Log;
            CfgToggleKey = Config.Bind(
                "Hotkeys",
                "TogglePanelKey",
                KeyCode.F7,
                "主菜单打开/关闭【共享云世界】面板，或局内托管时开关云端控制小窗的快捷键。");

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<CloudWorldManager>();
            }
            catch (Exception ex)
            {
                LogSource.LogWarning("[ZedCloudWorld] IL2CPP 类型注册提示: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(MOD_GUID);
                _harmony.PatchAll(typeof(CloudWorldPatches));
                LogSource.LogInfo("[ZedCloudWorld] Harmony 补丁注入成功！");
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedCloudWorld] Harmony 补丁注入失败: " + ex);
            }

            try
            {
                var go = new GameObject("ZedCloudWorldManager");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.AddComponent<CloudWorldManager>();
                LogSource.LogInfo($"[ZedCloudWorld] v{MOD_VERSION} 加载完成！主菜单按 [{CfgToggleKey.Value}] 打开共享云世界面板。");
            }
            catch (Exception ex)
            {
                LogSource.LogError("[ZedCloudWorld] 挂载管理器失败: " + ex);
            }
        }
    }

    public static class CloudWorldPatches
    {
        // Full uGUI click-through shield so clicking IMGUI never hits underlying vanilla UI buttons
        [HarmonyPatch(
            typeof(UnityEngine.UI.GraphicRaycaster),
            nameof(UnityEngine.UI.GraphicRaycaster.Raycast),
            new Type[] { typeof(UnityEngine.EventSystems.PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterRaycastPrefix(UnityEngine.EventSystems.PointerEventData __0)
        {
            try
            {
                if (CloudWorldManager.Instance != null && __0 != null && CloudWorldManager.Instance.ShouldBlockVanillaUIRaycast(__0.position))
                {
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(UnityEngine.EventSystems.EventSystem), nameof(UnityEngine.EventSystems.EventSystem.RaycastAll))]
        [HarmonyPrefix]
        public static bool OnEventSystemRaycastAllPrefix(
            UnityEngine.EventSystems.PointerEventData __0,
            Il2CppSystem.Collections.Generic.List<UnityEngine.EventSystems.RaycastResult> __1)
        {
            try
            {
                if (CloudWorldManager.Instance != null && __0 != null && CloudWorldManager.Instance.ShouldBlockVanillaUIRaycast(__0.position))
                {
                    if (__1 != null) __1.Clear();
                    return false;
                }
            }
            catch { }
            return true;
        }

        [HarmonyPatch(typeof(UnityEngine.EventSystems.EventSystem), nameof(UnityEngine.EventSystems.EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObjectNoArgPostfix(ref bool __result)
        {
            if (__result) return;
            try
            {
                if (CloudWorldManager.Instance != null && CloudWorldManager.Instance.ShouldBlockVanillaWorldClickAtCurrentMouse())
                {
                    __result = true;
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(UnityEngine.EventSystems.EventSystem), nameof(UnityEngine.EventSystems.EventSystem.IsPointerOverGameObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOverGameObjectIntPostfix(ref bool __result)
        {
            if (__result) return;
            try
            {
                if (CloudWorldManager.Instance != null && CloudWorldManager.Instance.ShouldBlockVanillaWorldClickAtCurrentMouse())
                {
                    __result = true;
                }
            }
            catch { }
        }

        // Auto-mark cloud upload & lock transition whenever host exits to Main Menu with save
        [HarmonyPatch(typeof(InGameController), nameof(InGameController.ReturnToMainMenuWithSave))]
        [HarmonyPrefix]
        public static void OnReturnToMainMenuWithSavePrefix()
        {
            try
            {
                CloudWorldManager.Instance?.NotifyHostReturningToMenuWithSave();
            }
            catch { }
        }
    }
}
