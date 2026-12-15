using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.Injection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ZedIndustry
{
    [BepInPlugin(IndustryCatalog.MOD_GUID, IndustryCatalog.MOD_NAME, MOD_VERSION)]
    public class ZedIndustryPlugin : BasePlugin
    {
        public const string MOD_VERSION = "1.1.2";

        internal static ManualLogSource LogSource;
        internal static string ModDirectory;

        internal static ConfigEntry<bool> CfgEnableOldSaveBackfill;
        internal static ConfigEntry<bool> CfgEnableGunVsOreOverhaul;
        internal static ConfigEntry<bool> CfgEnableBrotherModBridges;
        internal static ConfigEntry<KeyCode> CfgRadarScanKey;
        internal static ConfigEntry<int> CfgLanguageMode;

        private Harmony _harmony;

        internal static void LogInfo(string msg) => LogSource?.LogInfo("[ZedIndustry] " + msg);
        internal static void LogWarn(string msg) => LogSource?.LogWarning("[ZedIndustry] " + msg);
        internal static void LogError(string msg) => LogSource?.LogError("[ZedIndustry] " + msg);

        internal static void ShowToast(string msg, bool chime = false)
        {
            if (string.IsNullOrEmpty(msg)) return;
            try { SystemNotificationPanel.ShowNotificationSafe(msg, chime); } catch { }
            LogInfo(msg);
        }

        public override void Load()
        {
            LogSource = Log;
            ModDirectory = Path.GetDirectoryName(typeof(ZedIndustryPlugin).Assembly.Location);

            CfgEnableOldSaveBackfill = Config.Bind("01_World", "EnableOldSaveBackfill", true,
                "老存档已探索区块安全配额补刷：载入老存档时自动补刷适量 6 种新地质矿脉与 3 种变异林木。");
            CfgEnableGunVsOreOverhaul = Config.Bind("02_Harvest", "EnableGunVsOreOverhaul", true,
                "开启采集物理真实化大修：禁止实弹打爆矿脉/树干产出完整矿木，并彻底封堵负血刷矿漏洞。");
            CfgEnableBrotherModBridges = Config.Bind("03_Crossover", "EnableBrotherModBridges", true,
                "自动感知并桥接同服兄弟模组（ZedArsenal / ZedRV / ZedTitanMech / ZedNemesis / AETerminal）。");
            CfgRadarScanKey = Config.Bind("04_UI_And_Hotkeys", "RadarScanKey", KeyCode.Home,
                "背包携带有【手持地质矿脉雷达】时，一键开关分块实时矿脉地图的快捷键（默认 Home）。");
            CfgLanguageMode = Config.Bind("04_UI_And_Hotkeys", "LanguageMode", 0,
                "界面与物品文本语言：0=自动跟随游戏语言 (Auto), 1=简体中文, 2=繁體中文, 3=English。");

            IndustryCatalog.EnsureInitialized();
            IndustryCatalog.EnsureSpritesLoaded(ModDirectory);
            IndustryMachineAnimator.EnsureLoaded(ModDirectory);
            IndustryChainsawAudio.EnsureInitialized(ModDirectory);
            IndustryNetSync.Initialize();

            try
            {
                ClassInjector.RegisterTypeInIl2Cpp<IndustryManager>();
            }
            catch (Exception ex)
            {
                LogWarn("IL2CPP register note: " + ex.Message);
            }

            try
            {
                _harmony = new Harmony(IndustryCatalog.MOD_GUID);
                var (ok, fail) = ApplyPatchesIsolated(_harmony, typeof(ZedIndustryPatches));
                int extraOk = ApplyByRefPatchesIsolated(_harmony);
                LogInfo($"Harmony patches injected cleanly: {ok + extraOk} OK, {fail} skipped.");
            }
            catch (Exception ex)
            {
                LogError("Harmony init failed: " + ex);
            }

            try
            {
                var go = new GameObject("ZedIndustryManager");
                go.hideFlags = HideFlags.HideAndDontSave;
                go.AddComponent<IndustryManager>();
                LogInfo($"v{MOD_VERSION} 加载就绪！已装配 5 矿重制 + 6 新矿 + 3 林木 + 19 设备(79分层防穿帮动效) + 61 物品(含传送带/三色管网) + 5 轨 AI 链锯音效。");
            }
            catch (Exception ex)
            {
                LogError("Failed mounting IndustryManager: " + ex);
            }
        }

        private static (int ok, int fail) ApplyPatchesIsolated(Harmony harmony, Type patchType)
        {
            int ok = 0, fail = 0;
            var methods = patchType.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                var m = methods[i];
                try
                {
                    var attrs = m.GetCustomAttributes(typeof(HarmonyPatch), false);
                    if (attrs == null || attrs.Length == 0) continue;

                    Type decl = null;
                    string mName = null;
                    Type[] args = null;
                    MethodType? mType = null;
                    for (int a = 0; a < attrs.Length; a++)
                    {
                        if (attrs[a] is HarmonyPatch hp && hp.info != null)
                        {
                            if (hp.info.declaringType != null) decl = hp.info.declaringType;
                            if (!string.IsNullOrEmpty(hp.info.methodName)) mName = hp.info.methodName;
                            if (hp.info.argumentTypes != null) args = hp.info.argumentTypes;
                            if (hp.info.methodType.HasValue) mType = hp.info.methodType.Value;
                        }
                    }

                    MethodBase target = null;
                    if (decl != null)
                    {
                        if (mType == MethodType.Constructor) target = AccessTools.Constructor(decl, args);
                        else if (mType == MethodType.Getter && !string.IsNullOrEmpty(mName)) target = AccessTools.PropertyGetter(decl, mName);
                        else if (mType == MethodType.Setter && !string.IsNullOrEmpty(mName)) target = AccessTools.PropertySetter(decl, mName);
                        else if (!string.IsNullOrEmpty(mName)) target = AccessTools.Method(decl, mName, args);
                    }
                    if (target == null)
                    {
                        fail++;
                        LogWarn($"Skipped unresolved patch {m.Name} -> {decl?.FullName}.{mName}");
                        continue;
                    }

                    bool isPre = m.GetCustomAttributes(typeof(HarmonyPrefix), false).Length > 0;
                    bool isPost = m.GetCustomAttributes(typeof(HarmonyPostfix), false).Length > 0;
                    bool isFin = m.GetCustomAttributes(typeof(HarmonyFinalizer), false).Length > 0;

                    var hm = new HarmonyMethod(m);
                    var pAttrs = m.GetCustomAttributes(typeof(HarmonyPriority), false);
                    if (pAttrs != null && pAttrs.Length > 0 && pAttrs[0] is HarmonyPriority pr)
                        hm.priority = pr.info.priority;

                    harmony.Patch(target,
                        prefix: isPre ? hm : null,
                        postfix: isPost ? hm : null,
                        finalizer: isFin ? hm : null);
                    ok++;
                }
                catch (Exception ex)
                {
                    fail++;
                    LogWarn($"Patch {m.Name} failed: {ex.Message}");
                }
            }
            return (ok, fail);
        }

        private static int ApplyByRefPatchesIsolated(Harmony harmony)
        {
            int ok = 0;
            try
            {
                var tTryAdd4 = AccessTools.Method(typeof(InventoryData), nameof(InventoryData.TryAddItem),
                    new Type[] { typeof(ItemData), typeof(bool).MakeByRefType(), typeof(bool), typeof(bool) });
                var hTryAdd4 = typeof(ZedIndustryPatches).GetMethod(nameof(ZedIndustryPatches.OnInventoryTryAddItem4ByRefPrefix),
                    BindingFlags.Public | BindingFlags.Static);
                if (tTryAdd4 != null && hTryAdd4 != null)
                {
                    harmony.Patch(tTryAdd4, prefix: new HarmonyMethod(hTryAdd4));
                    ok++;
                }

                var tNoChg2 = AccessTools.Method(typeof(InventoryData), nameof(InventoryData.TryAddItemWithoutChangeItem),
                    new Type[] { typeof(ItemData), typeof(bool).MakeByRefType() });
                var hNoChg2 = typeof(ZedIndustryPatches).GetMethod(nameof(ZedIndustryPatches.OnInventoryTryAddNoChange2ByRefPrefix),
                    BindingFlags.Public | BindingFlags.Static);
                if (tNoChg2 != null && hNoChg2 != null)
                {
                    harmony.Patch(tNoChg2, prefix: new HarmonyMethod(hNoChg2));
                    ok++;
                }
            }
            catch (Exception ex)
            {
                LogWarn("ByRef patch note: " + ex.Message);
            }
            return ok;
        }
    }

    public sealed class IndustryManager : MonoBehaviour
    {
        internal static IndustryManager Instance;
        private static readonly List<TerrainObject> _liveMachines = new List<TerrainObject>(64);
        private static readonly HashSet<IntPtr> _machinePtrs = new HashSet<IntPtr>();

        [HideFromIl2Cpp]
        internal static IReadOnlyList<TerrainObject> GetLiveMachinesSnapshot() => _liveMachines;
        private static readonly List<TerrainObject> _liveLatexPines = new List<TerrainObject>(32);
        private static readonly HashSet<IntPtr> _pinePtrs = new HashSet<IntPtr>();

        private float _nextMachineTickAt;
        private float _nextGridScanAt;
        private float _nextFallbackMachineScanAt;
        private bool _didInitialMachineScan;
        private float _nextAutoPersistAt;
        private float _nextGcAt;
        private float _lastHotkeyAt = -10f;
        private float _lastOnGuiErrAt = -10f;
        private int _tickCounter;

        public IndustryManager(IntPtr ptr) : base(ptr) { }

        public void Awake()
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public void OnDestroy()
        {
            try { IndustryPersistence.SaveIfDirty(); } catch { }
            ResetAllSessionCaches();
        }

        [HideFromIl2Cpp]
        internal static void FlushAllStateBeforeSave()
        {
            if (IndustryNetSync.IsClientOnly) return;
            try
            {
                for (int i = 0; i < _liveMachines.Count; i++)
                {
                    if (_liveMachines[i] != null)
                        IndustryMachineRuntime.MarkMachineChunkDirty(_liveMachines[i]);
                }
                for (int i = 0; i < _liveLatexPines.Count; i++)
                {
                    if (_liveLatexPines[i] != null)
                        IndustryMachineRuntime.MarkMachineChunkDirty(_liveLatexPines[i]);
                }
                IndustryPersistence.SaveCurrentWorld();
            }
            catch { }
        }

        public void OnGUI()
        {
            try
            {
                IndustryMachineUI.DrawOnGUI();
                IndustryOreMapSystem.DrawOnGUI();
                IndustryConduitSystem.DrawOnGUI();
            }
            catch (Exception ex)
            {
                if (Time.unscaledTime - _lastOnGuiErrAt > 10f)
                {
                    _lastOnGuiErrAt = Time.unscaledTime;
                    ZedIndustryPlugin.LogError("OnGUI exception: " + ex);
                }
            }
        }

        public void Update()
        {
            try
            {
                IndustryNetSync.TickFrame(_liveMachines);

                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                if (gc == null || !GameController.initFinishFlag || player == null)
                {
                    if (IndustryMachineUI.IsAnyModalOpen) IndustryMachineUI.Close();
                    IndustryOreMapSystem.OnBeforePdaClosePanel();
                    IndustryConduitSystem.CancelDragPreview(true);
                    IndustryHarvestOverhaul.StopChainsaw(null, true);
                    return;
                }

                bool isAuth = IndustryNetSync.IsAuthority;
                if (isAuth)
                {
                    IndustryHarvestOverhaul.TickPendingCharges();
                    IndustryWorldGen.TickBackfillScan();
                }
                IndustryMachineUI.SyncWithVanillaPanels();
                IndustryOreMapSystem.TickSync();
                IndustryConduitSystem.TickFrame(player, IsVanillaUiBlocking() || IndustryMachineUI.ShouldBlockWorldPointer());
                if (Time.timeScale > 0.001f)
                {
                    IndustryMachineAnimator.TickActiveRigsFrame();
                    if (!IsVanillaUiBlocking())
                    {
                        if (isAuth)
                            IndustryConduitSystem.TickSimulation(_liveMachines, Time.deltaTime);
                        else
                            IndustryConduitSystem.TickClientVisualOnly(_liveMachines, Time.deltaTime);
                    }
                }
                IndustryL10n.RefreshAutoLanguageIfNeeded(false);

                float now = Time.unscaledTime;
                if (now >= _nextGridScanAt)
                {
                    _nextGridScanAt = now + 1.0f;
                    IndustryCatalog.EnsureWorldAttrsInjected();
                    IndustryCrossoverBridge.SyncBridgesTick();

                    if (!_didInitialMachineScan || now >= _nextFallbackMachineScanAt)
                    {
                        bool firstScan = !_didInitialMachineScan;
                        _didInitialMachineScan = true;
                        _nextFallbackMachineScanAt = now + 20.0f;
                        RefreshLiveMachinesList();
                        if (firstScan && isAuth)
                            IndustryCatalog.RunSessionInventoryGridMigration(player, _liveMachines);
                    }

                    PruneInvalidMachines();
                    PruneInvalidLatexPines();
                    RegisterNearbyInteracts(player);
                }

                if (now >= _nextMachineTickAt)
                {
                    float dt = 0.25f;
                    _nextMachineTickAt = now + dt;
                    _tickCounter++;
                    PruneInvalidMachines();
                    bool refreshWiresAndPipes = (_tickCounter % 4) == 0;
                    IndustryPowerAndGrid.RecomputeAllMachines(_liveMachines, refreshWiresAndPipes);
                    if (isAuth)
                    {
                        IndustryEnergyStorageSystem.TickEnergyStorageMachines(_liveMachines, dt);
                        IndustryMachineRuntime.TickHeavyAndGeneratorMachines(_liveMachines, dt);
                        IndustryAutomationEngine.TickAutomationMachines(_liveMachines, dt, refreshWiresAndPipes);
                        IndustryPowerAndGrid.DistributeSurplusToVanillaStorages(_liveMachines, dt);
                    }
                    else
                    {
                        IndustryNetSync.SyncClientMachineVisuals(_liveMachines);
                    }
                }

                if (now >= _nextAutoPersistAt)
                {
                    _nextAutoPersistAt = now + 35.0f;
                    if (isAuth && IndustryPersistence.Dirty)
                        IndustryPersistence.SaveIfDirtyAsync();
                }

                if (now >= _nextGcAt)
                {
                    _nextGcAt = now + 20.0f;
                    try
                    {
                        // Do NOT call GC.WaitForPendingFinalizers() on the main thread; it stalls 30~50ms during chunk streaming.
                        GC.Collect(0, GCCollectionMode.Optimized, false);
                    }
                    catch { }
                }

                IndustryHarvestOverhaul.TickChainsaw(player, IsVanillaUiBlocking() || IndustryMachineUI.ShouldBlockWorldPointer());
                IndustryHarvestOverhaul.TickTrackedHotChainsaws(player);

                KeyCode radarKey = ZedIndustryPlugin.CfgRadarScanKey != null ? ZedIndustryPlugin.CfgRadarScanKey.Value : KeyCode.Home;
                if (radarKey != KeyCode.None && Input.GetKeyDown(radarKey) && now - _lastHotkeyAt > 0.35f)
                {
                    if (IndustryOreMapSystem.OreMapModeActive)
                    {
                        _lastHotkeyAt = now;
                        IndustryOreMapSystem.ToggleOreMapFromHotkey(player);
                    }
                    else if (Time.timeScale > 0.001f && !IsVanillaUiBlocking())
                    {
                        _lastHotkeyAt = now;
                        IndustryOreMapSystem.ToggleOreMapFromHotkey(player);
                    }
                }
            }
            catch { }
        }

        public void LateUpdate()
        {
            try
            {
                var gc = GameController.instance;
                if (gc == null || !GameController.initFinishFlag || gc.playerCharacter == null) return;
                IndustryHarvestOverhaul.LateSyncChainsawTemperature(gc.playerCharacter);
                if (Time.timeScale > 0.001f && !IsVanillaUiBlocking())
                {
                    IndustryConduitSystem.TickBeltCharacterPush(Time.deltaTime);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        internal static void ResetAllSessionCaches()
        {
            _liveMachines.Clear();
            _machinePtrs.Clear();
            _liveLatexPines.Clear();
            _pinePtrs.Clear();
            if (Instance != null)
            {
                Instance._didInitialMachineScan = false;
                Instance._nextFallbackMachineScanAt = 0f;
            }
            IndustryCatalog.ResetSessionFlags();
            IndustryL10n.ResetSession();
            IndustryPersistence.ResetSession();
            IndustryWorldGen.ResetSession();
            IndustryHarvestOverhaul.ResetSession();
            IndustryMachineAnimator.ResetSession();
            IndustryPowerAndGrid.ResetSession();
            IndustryMachineRuntime.ResetSession();
            IndustryAutomationEngine.ResetSession();
            IndustryCrossoverBridge.ResetSession();
            IndustryOreMapSystem.ResetSession();
            IndustryConduitSystem.ResetSession();
            IndustryEnergyStorageSystem.ResetSession();
            IndustryNetSync.ResetSession();
            IndustryMachineUI.Close();
        }

        [HideFromIl2Cpp]
        internal static void TrackMachine(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || !IndustryCatalog.IsIndustryMachineId(obj.objectData.objectAttrId))
                return;
            if (_machinePtrs.Add(obj.Pointer))
            {
                _liveMachines.Add(obj);
                IndustryConduitSystem.MarkTopologyDirty();
            }
        }

        [HideFromIl2Cpp]
        internal static void UntrackMachine(TerrainObject obj)
        {
            if (obj == null) return;
            _machinePtrs.Remove(obj.Pointer);
            for (int i = _liveMachines.Count - 1; i >= 0; i--)
            {
                if (_liveMachines[i] == null || _liveMachines[i].Pointer == obj.Pointer)
                    _liveMachines.RemoveAt(i);
            }
            IndustryMachineRuntime.RemoveCachedDelegates(obj);
            IndustryMachineAnimator.HideAndResetRig(obj);
            IndustryPowerAndGrid.RemoveWireVisual(obj);
            IndustryAutomationEngine.RemovePipeVisual(obj);
            IndustryConduitSystem.MarkTopologyDirty();
        }

        [HideFromIl2Cpp]
        internal static void TrackLatexPine(TerrainObject obj)
        {
            if (obj == null || obj.objectData == null || obj.objectData.objectAttrId != IndustryCatalog.ID_TREE_LATEX_PINE)
                return;
            if (_pinePtrs.Add(obj.Pointer))
                _liveLatexPines.Add(obj);
        }

        [HideFromIl2Cpp]
        internal static void UntrackLatexPine(TerrainObject obj)
        {
            if (obj == null) return;
            _pinePtrs.Remove(obj.Pointer);
            for (int i = _liveLatexPines.Count - 1; i >= 0; i--)
            {
                if (_liveLatexPines[i] == null || _liveLatexPines[i].Pointer == obj.Pointer)
                    _liveLatexPines.RemoveAt(i);
            }
        }

        [HideFromIl2Cpp]
        private static void RegisterNearbyInteracts(HumanCharacterController player)
        {
            if (player == null) return;
            Vector2 pPos = player.transform.position;
            int pZ = player.characterData != null ? player.characterData.zLevel : 0;

            for (int i = 0; i < _liveMachines.Count; i++)
            {
                var m = _liveMachines[i];
                if (m == null || m.objectData == null || m.objectData.zLayer != pZ) continue;
                if (Vector2.Distance(pPos, m.transform.position) <= 9.5f && IndustryMachineRuntime.IsMachineBuiltAndReady(m))
                    IndustryMachineRuntime.EnsureMachineInteractRegistered(m);
            }
            for (int i = 0; i < _liveLatexPines.Count; i++)
            {
                var p = _liveLatexPines[i];
                if (p == null || p.objectData == null || p.objectData.zLayer != pZ) continue;
                if (Vector2.Distance(pPos, p.transform.position) <= 5.0f)
                    IndustryHarvestOverhaul.EnsureLatexPineInteractRegistered(p, player);
            }
        }

        [HideFromIl2Cpp]
        private static void PruneInvalidLatexPines()
        {
            for (int i = _liveLatexPines.Count - 1; i >= 0; i--)
            {
                var t = _liveLatexPines[i];
                if (t == null || t.gameObject == null || !t.gameObject.activeInHierarchy || !t.isInUse ||
                    t.isDestroyed || t.destroyedFlag || t.objectData == null)
                {
                    if (t != null) _pinePtrs.Remove(t.Pointer);
                    _liveLatexPines.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        private static void RefreshLiveMachinesList()
        {
            try
            {
                var found = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                if (found == null) return;
                for (int i = 0; i < found.Length; i++)
                {
                    var t = found[i];
                    if (t == null || t.objectData == null || !t.isInUse) continue;
                    int aid = t.objectData.objectAttrId;
                    if (IndustryCatalog.IsIndustryMachineId(aid))
                        TrackMachine(t);
                    else if (aid == IndustryCatalog.ID_TREE_LATEX_PINE)
                        TrackLatexPine(t);
                    IndustryCatalog.ApplyWorldSpriteOverride(t);
                }
            }
            catch { }
        }

        [HideFromIl2Cpp]
        private static void PruneInvalidMachines()
        {
            for (int i = _liveMachines.Count - 1; i >= 0; i--)
            {
                var t = _liveMachines[i];
                if (t == null || t.gameObject == null || !t.gameObject.activeInHierarchy || !t.isInUse ||
                    t.isDestroyed || t.destroyedFlag || t.objectData == null)
                {
                    if (t != null)
                    {
                        _machinePtrs.Remove(t.Pointer);
                        IndustryMachineAnimator.DestroyRig(t);
                        IndustryPowerAndGrid.RemoveWireVisual(t);
                        IndustryAutomationEngine.RemovePipeVisual(t);
                    }
                    _liveMachines.RemoveAt(i);
                }
            }
        }

        [HideFromIl2Cpp]
        internal static bool IsVanillaUiBlocking()
        {
            try
            {
                var gc = GameController.instance;
                if (gc != null && gc.isSoftPaused) return true;
                if (IsMonoActive(PauseMenuPanel._instance)) return true;
                if (IsMonoActive(GameOptionsPanel._instance)) return true;
                if (IsMonoActive(WeaponModifyPanel._instance)) return true;
                if (IsMonoActive(TradePanel._instance)) return true;
                if (IsMonoActive(CraftPanel._instance)) return true;
                var cons = ConstructionPanel._instance;
                if (cons != null && cons.built && IsMonoActive(cons)) return true;
            }
            catch { }
            return false;
        }

        [HideFromIl2Cpp]
        private static bool IsMonoActive(MonoBehaviour mb)
        {
            return mb != null && mb.gameObject != null && mb.gameObject.activeInHierarchy;
        }
    }

    public static class ZedIndustryPatches
    {
        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.Init))]
        [HarmonyPriority(Priority.Last)]
        [HarmonyPostfix]
        public static void OnItemManagerInitPostfix(ItemManager __instance)
        {
            IndustryCatalog.EnsureItemsInjected(__instance);
            IndustryMachineRuntime.EnsureRecipesInitialized();
            IndustryCrossoverBridge.SyncBridgesTick();
        }

        [HarmonyPatch(typeof(ModLoader), nameof(ModLoader.LoadAll))]
        [HarmonyPriority(Priority.Last)]
        [HarmonyPostfix]
        public static void OnModLoaderLoadAllPostfix()
        {
            var im = ItemManager.instance;
            if (im != null) IndustryCatalog.EnsureItemsInjected(im);
            IndustryCrossoverBridge.SyncBridgesTick();
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByIntPostfix(int __0, ref Sprite __result)
        {
            if (IndustryCatalog.ItemsById.TryGetValue(__0, out var def) && def.Sprite != null)
                __result = def.Sprite;
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetItemSprite), new Type[] { typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnGetItemSpriteByDataPostfix(ItemData __0, ref Sprite __result)
        {
            if (__0 == null) return;
            if (IndustryHarvestOverhaul.IsChainsawItemId(__0.itemId))
                IndustryHarvestOverhaul.EnsureChainsawItemReady(__0);
            if (IndustryCatalog.ItemsById.TryGetValue(__0.itemId, out var def) && def.Sprite != null)
                __result = def.Sprite;
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.Init))]
        [HarmonyPostfix]
        public static void OnGameControllerInitPostfix()
        {
            IndustryCatalog.EnsureWorldAttrsInjected();
            IndustryCatalog.SyncLocalPlayerCraftUnlocks();
            IndustryCrossoverBridge.SyncBridgesTick();
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.SaveCurrentGameData))]
        [HarmonyPrefix]
        public static void OnSaveCurrentGameDataPrefix()
        {
            IndustryManager.FlushAllStateBeforeSave();
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.ReturnToMainMenuWithSave))]
        [HarmonyPrefix]
        public static void OnReturnToMainMenuWithSavePrefix()
        {
            IndustryManager.FlushAllStateBeforeSave();
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.AutoSaveImmediately))]
        [HarmonyPrefix]
        public static void OnAutoSaveImmediatelyPrefix()
        {
            IndustryManager.FlushAllStateBeforeSave();
        }

        [HarmonyPatch(typeof(InGameController), nameof(InGameController.AutoSave))]
        [HarmonyPrefix]
        public static void OnAutoSavePrefix()
        {
            IndustryManager.FlushAllStateBeforeSave();
        }

        [HarmonyPatch(typeof(GameDataManager), nameof(GameDataManager.SaveGameData))]
        [HarmonyPrefix]
        public static void OnGameDataManagerSaveGameDataPrefix()
        {
            IndustryManager.FlushAllStateBeforeSave();
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.OnApplicationQuit))]
        [HarmonyPrefix]
        public static void OnGameControllerQuitPrefix()
        {
            IndustryManager.FlushAllStateBeforeSave();
        }

        // NOTE: Do NOT Harmony-patch MapController.GenerateChunk(Vector2Int) —
        // in Unity 2023 IL2CPP, hooking native->managed GenerateChunk returning ChunkData throws COMException (0x80004005).
        // New ore veins, trees & deposits are populated safely on main thread via IndustryWorldGen.TickBackfillScan() once BasicChunk.initCompleted is true.

        // Vanilla 5 ore remasters + 6 new ores + 3 new trees + 17 machine base sprites
        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.GetDirectionSprites), new Type[] { typeof(TerrainObjectAttr), typeof(TerrainObjectData) })]
        [HarmonyPostfix]
        public static void OnGetDirectionSpritesPostfix(TerrainObjectAttr __0, TerrainObjectData __1, ref Il2CppReferenceArray<Sprite> __result)
        {
            if (IndustryCatalog.TryResolveWorldSprite(null, __0, __1, out var chosen) && chosen != null)
            {
                var arr = new Il2CppReferenceArray<Sprite>(4);
                for (int i = 0; i < 4; i++) arr[i] = chosen;
                __result = arr;
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectIconSprite))]
        [HarmonyPostfix]
        public static void OnGetTerrainObjectIconSpritePostfix(int __0, ref Sprite __result)
        {
            if (IndustryCatalog.OresById.TryGetValue(__0, out var od) && od.Sprite != null) { __result = od.Sprite; return; }
            if (IndustryCatalog.TreesById.TryGetValue(__0, out var td) && td.Sprite != null) { __result = td.Sprite; return; }
            if (IndustryCatalog.MachinesById.TryGetValue(__0, out var md) && md.Sprite != null) { __result = md.Sprite; return; }

            var gc = GameController.instance;
            var a = gc?.GetTerrainObjectAttrById(__0);
            if (a != null && IndustryCatalog.TryResolveVanillaOreRemaster(a, null, null, out var rem) && rem != null)
                __result = rem;
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectAttrById))]
        [HarmonyPostfix]
        public static void OnGetTerrainObjectAttrByIdPostfix(int __0, ref TerrainObjectAttr __result)
        {
            if (__result != null || !IndustryCatalog.IsIndustryWorldAttrId(__0)) return;
            IndustryCatalog.EnsureWorldAttrsInjected();
            if (IndustryCatalog.OresById.TryGetValue(__0, out var o)) __result = o.RegisteredAttr;
            else if (IndustryCatalog.TreesById.TryGetValue(__0, out var t)) __result = t.RegisteredAttr;
            else if (IndustryCatalog.MachinesById.TryGetValue(__0, out var m)) __result = m.RegisteredAttr;
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectRecipeDataById))]
        [HarmonyPostfix]
        public static void OnGetTerrainObjectRecipeByIdPostfix(int m_terrainObjectId, ref RecipeData __result)
        {
            if (__result == null && IndustryCatalog.MachinesById.TryGetValue(m_terrainObjectId, out var m))
            {
                IndustryCatalog.EnsureWorldAttrsInjected();
                __result = m.RegisteredRecipe;
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetTerrainObjectPrefabById))]
        [HarmonyPostfix]
        public static void OnGetTerrainObjectPrefabByIdPostfix(int __0, ref GameObject __result)
        {
            if (__result == null && IndustryCatalog.IsIndustryWorldAttrId(__0))
            {
                IndustryCatalog.EnsureWorldAttrsInjected();
                var gc = GameController.instance;
                if (gc?.terrainObjectPrefabDic != null && gc.terrainObjectPrefabDic.TryGetValue(__0, out var pref))
                    __result = pref;
                if (__result == null && gc != null)
                    __result = gc.defaultTerrainObjectPrefab;
            }
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.GetAvailableTerrainObjectAttrsByTechGenre))]
        [HarmonyPostfix]
        public static void OnGetAvailableByTechGenrePostfix(TechGenre m_techGenre, ref Il2CppSystem.Collections.Generic.List<TerrainObjectAttr> __result)
        {
            if (__result == null) return;
            if (m_techGenre != TechGenre.Production && m_techGenre != TechGenre.Electricity) return;
            IndustryCatalog.EnsureWorldAttrsInjected();

            bool hasArsenal = IndustryCrossoverBridge.IsZedArsenalPresent();
            bool hasRv = IndustryCrossoverBridge.IsZedRvPresent();

            for (int i = 0; i < IndustryCatalog.AllMachines.Count; i++)
            {
                var m = IndustryCatalog.AllMachines[i];
                if (m.RegisteredAttr == null) continue;
                bool visible = !m.HiddenUnlessCrossover ||
                    (m.RequiredCrossover == "ZedArsenal" && hasArsenal) ||
                    (m.RequiredCrossover == "ZedRV" && hasRv);
                if (!visible) continue;

                bool showInGenre = m_techGenre == TechGenre.Production || m.WattageDelta > 0 ||
                                   m.Kind == IndustryMachineKind.LogisticsHub ||
                                   m.Kind == IndustryMachineKind.TurretLoader ||
                                   m.Kind == IndustryMachineKind.RvDock ||
                                   m.Kind == IndustryMachineKind.MasterConsole;
                if (!showInGenre) continue;

                bool exists = false;
                for (int k = 0; k < __result.Count; k++)
                {
                    if (__result[k] != null && __result[k].id == m.AttrId) { exists = true; break; }
                }
                if (!exists) __result.Add(m.RegisteredAttr);
            }
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.canBeBuilt), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAttrCanBeBuiltPostfix(TerrainObjectAttr __instance, ref bool __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.MachinesById.TryGetValue(__instance.id, out var m))
            {
                bool allowed = !m.HiddenUnlessCrossover ||
                    (m.RequiredCrossover == "ZedArsenal" && IndustryCrossoverBridge.IsZedArsenalPresent()) ||
                    (m.RequiredCrossover == "ZedRV" && IndustryCrossoverBridge.IsZedRvPresent());
                __result = allowed;
            }
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.name), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAttrNamePostfix(TerrainObjectAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.OresById.TryGetValue(__instance.id, out var o)) __result = IndustryL10n.Pick(o.NameZh, o.NameEn);
            else if (IndustryCatalog.TreesById.TryGetValue(__instance.id, out var t)) __result = IndustryL10n.Pick(t.NameZh, t.NameEn);
            else if (IndustryCatalog.MachinesById.TryGetValue(__instance.id, out var m)) __result = IndustryL10n.Pick(m.NameZh, m.NameEn);
        }

        [HarmonyPatch(typeof(TerrainObjectAttr), nameof(TerrainObjectAttr.description), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAttrDescPostfix(TerrainObjectAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.OresById.TryGetValue(__instance.id, out var o)) __result = IndustryCatalog.GetOreDescLocalized(o);
            else if (IndustryCatalog.TreesById.TryGetValue(__instance.id, out var t)) __result = IndustryCatalog.GetTreeDescLocalized(t);
            else if (IndustryCatalog.MachinesById.TryGetValue(__instance.id, out var m)) __result = IndustryCatalog.GetMachineDescLocalized(m);
        }

        [HarmonyPatch(typeof(ItemAttr), "get_ItemName", new Type[0])]
        [HarmonyPostfix]
        public static void OnItemAttrGetNamePostfix(ItemAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.ItemsById.TryGetValue(__instance.itemId, out var d))
                __result = IndustryL10n.Pick(d.NameZh, d.NameEn);
        }

        [HarmonyPatch(typeof(ItemAttr), "get_ItemDescription", new Type[0])]
        [HarmonyPostfix]
        public static void OnItemAttrGetDescPostfix(ItemAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.ItemsById.TryGetValue(__instance.itemId, out var d))
                __result = IndustryL10n.Pick(d.DescZh, d.DescEn);
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[0])]
        [HarmonyPostfix]
        public static void OnItemAttrGetDescription0Postfix(ItemAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.ItemsById.TryGetValue(__instance.itemId, out var d))
                __result = IndustryL10n.Pick(d.DescZh, d.DescEn);
        }

        [HarmonyPatch(typeof(ItemAttr), nameof(ItemAttr.GetDescription), new Type[] { typeof(string) })]
        [HarmonyPostfix]
        public static void OnItemAttrGetDescription1Postfix(ItemAttr __instance, ref string __result)
        {
            if (__instance == null) return;
            if (IndustryCatalog.ItemsById.TryGetValue(__instance.itemId, out var d))
                __result = IndustryL10n.Pick(d.DescZh, d.DescEn);
        }

        // Lifecycle, object pooling & interact registration
        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.Init))]
        [HarmonyPostfix]
        public static void OnTerrainObjectInitPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData == null) return;
            int aid = __instance.objectData.objectAttrId;
            if (IndustryCatalog.IsIndustryMachineId(aid))
            {
                IndustryCatalog.SyncMachineColliderSize(__instance);
                if (__instance.objectData.craftFinishFlag || __instance.IsBuildFinishApplied)
                    IndustryMachineRuntime.MarkMachineBuilt(__instance);
                IndustryManager.TrackMachine(__instance);
                if (IndustryMachineRuntime.IsMachineBuiltAndReady(__instance))
                    IndustryMachineRuntime.EnsureMachineInteractRegistered(__instance);
            }
            else if (aid == IndustryCatalog.ID_TREE_LATEX_PINE)
            {
                IndustryManager.TrackLatexPine(__instance);
            }
            IndustryCatalog.ApplyWorldSpriteOverride(__instance, allowInactive: true);
        }

        // NOTE: NEVER Harmony-patch TerrainObject.ApplyDirectionVisual!
        // LibCpp2IL+Iced verified it is a 3-byte empty `ret 0` stub folded by MSVC /OPT:ICF across 1,900 methods (CC=14885).

        [HarmonyPatch(typeof(TerrainObject_Tree), nameof(TerrainObject_Tree.Init))]
        [HarmonyPostfix]
        public static void OnTreeInitPostfix(TerrainObject_Tree __instance)
        {
            IndustryCatalog.ApplyWorldSpriteOverride(__instance, allowInactive: true);
        }

        [HarmonyPatch(typeof(GameController), nameof(GameController.BuildTerrainObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnBuildTerrainObjectPostfix(int __0, TerrainObject __result)
        {
            if (__result != null && __result.spriteRenderer != null &&
                IndustryCatalog.MachinesById.TryGetValue(__0, out var m) && m.Sprite != null)
            {
                __result.spriteRenderer.sprite = m.Sprite;
            }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.PlayerDismantleInteract))]
        [HarmonyPrefix]
        public static bool OnPlayerDismantleInteractPrefix(TerrainObject __instance)
        {
            if (__instance?.objectData == null) return true;
            if (!IndustryCatalog.IsIndustryMachineId(__instance.objectData.objectAttrId)) return true;
            if (!IndustryMachineRuntime.IsMachineBuiltAndReady(__instance)) return true;
            IndustryMachineRuntime.LosslessPackUpMachine(__instance);
            return false;
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnBuildFinish))]
        [HarmonyPostfix]
        public static void OnTerrainObjectBuildFinishPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData == null) return;
            if (IndustryCatalog.MachinesById.TryGetValue(__instance.objectData.objectAttrId, out var def))
            {
                IndustryMachineRuntime.MarkMachineBuilt(__instance);
                if (IndustryNetSync.IsAuthority)
                    IndustryEnergyStorageSystem.TryApplyStashedBatteryChargeOnBuildFinish(__instance);
                IndustryCatalog.SyncMachineColliderSize(__instance);
                IndustryManager.TrackMachine(__instance);
                IndustryCatalog.ApplyWorldSpriteOverride(__instance, allowInactive: true);
                IndustryMachineAnimator.SyncMachineVisual(__instance, def, false, 1f, MachineGlowState.Off, true);
                try { InteractManager.instance?.RemoveInteract(__instance.gameObject); } catch { }
                IndustryMachineRuntime.EnsureMachineInteractRegistered(__instance);
                IndustryConduitSystem.MarkTopologyDirty();
                if (IndustryNetSync.IsHost)
                    IndustryNetSync.HostBroadcastSingleMachine(__instance);
            }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.UpdateLifted))]
        [HarmonyPostfix]
        public static void OnTerrainObjectUpdateLiftedPostfix(TerrainObject __instance)
        {
            if (__instance?.objectData == null) return;
            if (IndustryCatalog.MachinesById.TryGetValue(__instance.objectData.objectAttrId, out var def))
            {
                IndustryMachineAnimator.SyncMachineVisual(__instance, def, false, 1f, MachineGlowState.Off, true);
            }
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnPushToPool))]
        [HarmonyPostfix]
        public static void OnTerrainObjectPushToPoolPostfix(TerrainObject __instance)
        {
            IndustryHarvestOverhaul.OnTerrainObjectRemoved(__instance);
            if (__instance?.objectData == null) return;
            int aid = __instance.objectData.objectAttrId;
            if (IndustryCatalog.IsIndustryMachineId(aid))
                IndustryManager.UntrackMachine(__instance);
            else if (aid == IndustryCatalog.ID_TREE_LATEX_PINE)
                IndustryManager.UntrackLatexPine(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnDestroy))]
        [HarmonyPostfix]
        public static void OnTerrainObjectDestroyPostfix(TerrainObject __instance)
        {
            IndustryHarvestOverhaul.OnTerrainObjectRemoved(__instance);
            if (__instance?.objectData == null) return;
            int aid = __instance.objectData.objectAttrId;
            if (IndustryCatalog.IsIndustryMachineId(aid))
                IndustryManager.UntrackMachine(__instance);
            else if (aid == IndustryCatalog.ID_TREE_LATEX_PINE)
                IndustryManager.UntrackLatexPine(__instance);
        }

        [HarmonyPatch(typeof(InteractManager), nameof(InteractManager.AddInteractObjectData))]
        [HarmonyPrefix]
        public static bool OnAddInteractObjectDataPrefix(InteractObjectData m_interactObjectData)
        {
            try
            {
                IndustryMachineRuntime.InjectMachineInteract(m_interactObjectData);
                IndustryHarvestOverhaul.InjectNaturalObjectInteracts(m_interactObjectData);
            }
            catch { }
            return true;
        }

        // Harvesting physics overhaul & negative-HP exploit closure
        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitTerrainObject))]
        [HarmonyPrefix]
        public static void OnBulletHitTerrainPrefix(BasicBullet __instance, out bool __state)
        {
            __state = IndustryHarvestOverhaul.BeginBulletTerrainHit(__instance);
        }

        [HarmonyPatch(typeof(BasicBullet), nameof(BasicBullet.HitTerrainObject))]
        [HarmonyFinalizer]
        public static void OnBulletHitTerrainFinalizer(bool __state)
        {
            IndustryHarvestOverhaul.EndBulletTerrainHit(__state);
        }

        [HarmonyPatch(typeof(BasicMeleeWeapon), nameof(BasicMeleeWeapon.OnMeleeAttackHitObject))]
        [HarmonyPrefix]
        public static void OnMeleeHitObjectPrefix(BasicMeleeWeapon __instance) => IndustryHarvestOverhaul.BeginMeleeTerrainHit(__instance);

        [HarmonyPatch(typeof(BasicMeleeWeapon), nameof(BasicMeleeWeapon.OnMeleeAttackHitObject))]
        [HarmonyFinalizer]
        public static void OnMeleeHitObjectFinalizer() => IndustryHarvestOverhaul.EndMeleeTerrainHit();

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyPrefix]
        public static void OnVehicleHitTerrainPrefix() => IndustryHarvestOverhaul.BeginVehicleTerrainHit();

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyPostfix]
        public static void OnVehicleHitTerrainPostfix(VehicleCollisionHandler __instance, Collision2D __0, Vector2 __1, float __2)
            => IndustryHarvestOverhaul.OnVehicleHitTerrainPostfix(__instance, __0, __1, __2);

        [HarmonyPatch(typeof(VehicleCollisionHandler), nameof(VehicleCollisionHandler.OnHitTerrainObject))]
        [HarmonyFinalizer]
        public static void OnVehicleHitTerrainFinalizer() => IndustryHarvestOverhaul.EndVehicleTerrainHit();

        [HarmonyPatch(typeof(TerrainObject_Ore), nameof(TerrainObject_Ore.OnHit))]
        [HarmonyPrefix]
        public static void OnOreHitPrefix(TerrainObject_Ore __instance, ref float m_damage, Vector3 hitPosition, int damageType)
        {
            IndustryHarvestOverhaul.OnOreHitPrefix(__instance, ref m_damage, hitPosition, damageType);
        }

        [HarmonyPatch(typeof(TerrainObject_Ore), nameof(TerrainObject_Ore.ProduceOre))]
        [HarmonyPrefix]
        public static bool OnOreProducePrefix(TerrainObject_Ore __instance, int procuceNumber, Vector3 hitPosition)
        {
            return IndustryHarvestOverhaul.OnOreProducePrefix(__instance, procuceNumber, hitPosition);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.OnHit))]
        [HarmonyPrefix]
        public static void OnTreeHitPrefix(TerrainObject __instance, ref float m_damage, Vector3 hitPosition, ref float m_destroyMultiplier)
        {
            IndustryHarvestOverhaul.OnTreeHitPrefix(__instance, ref m_damage, hitPosition, ref m_destroyMultiplier);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.ProduceItems))]
        [HarmonyPrefix]
        public static bool OnTerrainProduceItemsPrefix(TerrainObject __instance)
        {
            return IndustryHarvestOverhaul.OnTerrainProduceItemsPrefix(__instance);
        }

        [HarmonyPatch(typeof(TerrainObject), nameof(TerrainObject.GenerateDestroyedItems))]
        [HarmonyPrefix]
        public static bool OnTreeDestroyDropPrefix(TerrainObject __instance)
        {
            return IndustryHarvestOverhaul.OnTreeDestroyDropPrefix(__instance);
        }

        // Core sample / radar tooltip readout & chainsaw clean tool tooltip
        [HarmonyPatch(typeof(ItemData), nameof(ItemData.GetItemDetailString), new Type[] { typeof(bool) })]
        [HarmonyPostfix]
        public static void OnItemDetailStringPostfix(ItemData __instance, ref string __result)
        {
            IndustryWorldGen.AppendCoreSampleDetail(__instance, ref __result);
            IndustryOreMapSystem.AppendRadarItemDetail(__instance, ref __result);
            IndustryHarvestOverhaul.FormatChainsawDetailString(__instance, ref __result);
            IndustryEnergyStorageSystem.AppendBatteryDetail(__instance, ref __result);
        }

        // Platform name mapping for hidden CNC Gunsmith workbench 889670
        [HarmonyPatch(typeof(RecipeData), nameof(RecipeData.GetCraftPlatformName))]
        [HarmonyPostfix]
        public static void OnGetCraftPlatformNamePostfix(CraftPlatform m_craftPlatform, ref string __result)
        {
            if (m_craftPlatform == IndustryCatalog.PLATFORM_ARSENAL_CNC)
                __result = "军工精密枪械数控工坊";
        }

        // NOTE: RecipeData.GetStationTerrainObjectId starts with `+0x00: cmp ecx, 0Ch; +0x03: ja short` (Pitfall 15.8 Dobby +4 crash).
        // M_ARSENAL_CNC (889670) renders its custom workbench UI via IndustryMachineUI, so patching GetStationTerrainObjectId is both unsafe and unnecessary.

        [HarmonyPatch(typeof(RecipeData), nameof(RecipeData.IsCraftStationTerrainObject))]
        [HarmonyPostfix]
        public static void OnIsCraftStationPostfix(int terrainObjectID, ref bool __result)
        {
            if (terrainObjectID == IndustryCatalog.M_ARSENAL_CNC) __result = true;
        }

        // ZedNemesis loot injection
        [HarmonyPatch(typeof(TerrainObject_Corpse), nameof(TerrainObject_Corpse.GenerateLootItems))]
        [HarmonyPostfix]
        public static void OnCorpseGenerateLootPostfix(TerrainObject_Corpse __instance)
        {
            IndustryCrossoverBridge.AppendNemesisCorpseLoot(__instance);
        }

        // IMGUI raycast shield, pointer guard & complete Tab-close / backpack lock (Pitfall 10.2 & 15.89)
        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.UpdateCharacterInput))]
        [HarmonyPrefix]
        public static bool OnUpdateCharacterInputPrefix(CharacterInput __instance)
        {
            if (IndustryMachineUI.IsExclusiveModalOpen)
            {
                if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.Escape))
                {
                    IndustryMachineUI.Close();
                    IndustryMachineUI.SuppressTabBriefly(0.25f);
                    return false;
                }
                if (__instance != null)
                {
                    __instance.movementInput = Vector2.zero;
                    __instance.keyboardSprintToggleFlag = false;
                    __instance.controllerSprintFlag = false;
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryOpenPlayerPanel))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnTryOpenPlayerPanelPrefix()
        {
            if (IndustryMachineUI.IsExclusiveModalOpen || Time.unscaledTime < IndustryMachineUI.TabSuppressUntil)
            {
                if (IndustryMachineUI.IsExclusiveModalOpen)
                {
                    IndustryMachineUI.Close();
                    IndustryMachineUI.SuppressTabBriefly(0.25f);
                }
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.TryClosePanels))]
        [HarmonyPrefix]
        public static bool OnTryClosePanelsPrefix(ref bool __result)
        {
            if (IndustryMachineUI.IsExclusiveModalOpen)
            {
                IndustryMachineUI.Close();
                IndustryMachineUI.SuppressTabBriefly(0.25f);
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GraphicRaycaster), nameof(GraphicRaycaster.Raycast),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnGraphicRaycasterPrefix(PointerEventData __0)
        {
            if (__0 != null && IndustryMachineUI.IsScreenPointOverUI(__0.position)) return false;
            return !IndustryMachineUI.IsExclusiveModalOpen;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.RaycastAll),
            new Type[] { typeof(PointerEventData), typeof(Il2CppSystem.Collections.Generic.List<RaycastResult>) })]
        [HarmonyPrefix]
        public static bool OnEventSystemRaycastAllPrefix(PointerEventData __0)
        {
            if (__0 != null && IndustryMachineUI.IsScreenPointOverUI(__0.position)) return false;
            return !IndustryMachineUI.IsExclusiveModalOpen;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[0])]
        [HarmonyPostfix]
        public static void OnIsPointerOver0Postfix(ref bool __result)
        {
            if (!__result && IndustryMachineUI.ShouldBlockWorldPointer()) __result = true;
        }

        [HarmonyPatch(typeof(EventSystem), nameof(EventSystem.IsPointerOverGameObject), new Type[] { typeof(int) })]
        [HarmonyPostfix]
        public static void OnIsPointerOver1Postfix(ref bool __result)
        {
            if (!__result && IndustryMachineUI.ShouldBlockWorldPointer()) __result = true;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanPressMouse), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanPressMousePostfix(ref bool __result)
        {
            if (__result && IndustryMachineUI.ShouldBlockWorldPointer()) __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.CanControlMouseActions), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnCanControlMouseActionsPostfix(ref bool __result)
        {
            if (__result && IndustryMachineUI.ShouldBlockWorldPointer()) __result = false;
        }

        [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.anyBlockingPanelOpen), MethodType.Getter)]
        [HarmonyPostfix]
        public static void OnAnyBlockingPanelOpenPostfix(ref bool __result)
        {
            if (!__result && IndustryMachineUI.IsExclusiveModalOpen) __result = true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseDown_Leven))]
        [HarmonyPrefix]
        public static bool OnMouseDownPrefix(HumanCharacterController __instance, int __0)
        {
            if (__instance != null && __instance.isPlayer)
            {
                if (IndustryMachineUI.ShouldBlockWorldPointer()) return false;
                if (IndustryConduitSystem.TryHandleMouseDown(__instance, __0)) return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseHold_Leven))]
        [HarmonyPrefix]
        public static bool OnMouseHoldPrefix(HumanCharacterController __instance, int __0)
        {
            if (__instance != null && __instance.isPlayer)
            {
                if (IndustryMachineUI.ShouldBlockWorldPointer()) return false;
                if (IndustryConduitSystem.TryHandleMouseHold(__instance, __0)) return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.OnMouseUp_Leven))]
        [HarmonyPrefix]
        public static bool OnMouseUpPrefix(HumanCharacterController __instance, int __0)
        {
            if (__instance != null && __instance.isPlayer)
            {
                if (IndustryConduitSystem.TryHandleMouseUp(__instance, __0)) return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.ThrowHoldingItem))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnThrowHoldingItemPrefix(HumanCharacterController __instance, ref bool __result)
        {
            if (__instance != null && __instance.isPlayer && IndustryConduitSystem.IsHoldingWrench(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.DropHoldingItem))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnDropHoldingItemPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && IndustryConduitSystem.IsHoldingWrench(__instance))
                return false;
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.UseHoldingItem))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnUseHoldingItemPrefix(HumanCharacterController __instance)
        {
            if (__instance != null && __instance.isPlayer && IndustryConduitSystem.IsHoldingWrench(__instance))
                return false;
            return true;
        }

        // Heavy Fuel Chainsaw: Ranged-Weapon Chassis (no bullets/ammo/reload, two-hand forward sawing)
        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.EquipRangedWeapon))]
        [HarmonyPrefix]
        public static void OnEquipRangedWeaponPrefix(ItemData __0)
        {
            IndustryHarvestOverhaul.EnsureChainsawItemReady(__0);
        }

        [HarmonyPatch(typeof(ItemManager), nameof(ItemManager.GetGeneratedGunSprite))]
        [HarmonyPostfix]
        public static void OnGetGeneratedGunSpritePostfix(ItemData __0, ref Sprite __result)
        {
            if (__0 != null && IndustryHarvestOverhaul.IsChainsawItemId(__0.itemId))
            {
                var sp = IndustryCatalog.GetItemDef(__0.itemId)?.Sprite;
                if (sp != null) __result = sp;
            }
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Init))]
        [HarmonyPostfix]
        public static void OnBasicRangedWeaponInitPostfix(BasicRangedWeapon __instance)
        {
            IndustryHarvestOverhaul.EnforceChainsawVisuals(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.RefreshWeaponSprite))]
        [HarmonyPostfix]
        public static void OnBasicRangedWeaponRefreshSpritePostfix(BasicRangedWeapon __instance)
        {
            IndustryHarvestOverhaul.EnforceChainsawVisuals(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnFireButtonDown))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedFireButtonDownPrefix(BasicRangedWeapon __instance)
        {
            return !IndustryHarvestOverhaul.OnChainsawFireButtonDown(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnFireHold))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedFireHoldPrefix(BasicRangedWeapon __instance)
        {
            return !IndustryHarvestOverhaul.OnChainsawFireHold(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnFireRelease))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedFireReleasePrefix(BasicRangedWeapon __instance)
        {
            return !IndustryHarvestOverhaul.OnChainsawFireRelease(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.CanFire))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedCanFirePrefix(BasicRangedWeapon __instance, ref bool __result)
        {
            if (IndustryHarvestOverhaul.IsChainsawWeapon(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Fire))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedFirePrefix(BasicRangedWeapon __instance)
        {
            return !IndustryHarvestOverhaul.IsChainsawWeapon(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.Reload))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedReloadPrefix(BasicRangedWeapon __instance, ref bool __result)
        {
            if (IndustryHarvestOverhaul.IsChainsawWeapon(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.CanStartReloadAction))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedCanStartReloadPrefix(BasicRangedWeapon __instance, ref bool __result)
        {
            if (IndustryHarvestOverhaul.IsChainsawWeapon(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.WouldReloadNow))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedWouldReloadNowPrefix(BasicRangedWeapon __instance, ref bool __result)
        {
            if (IndustryHarvestOverhaul.IsChainsawWeapon(__instance))
            {
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.ReloadButtonDown))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnReloadButtonDownPrefix(HumanCharacterController __instance)
        {
            return !IndustryHarvestOverhaul.IsHoldingChainsaw(__instance);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnHolster))]
        [HarmonyPrefix]
        public static void OnRangedWeaponHolsterPrefix(BasicRangedWeapon __instance)
        {
            if (IndustryHarvestOverhaul.IsChainsawWeapon(__instance))
                IndustryHarvestOverhaul.StopChainsaw(__instance, true);
        }

        [HarmonyPatch(typeof(BasicRangedWeapon), nameof(BasicRangedWeapon.OnDisable))]
        [HarmonyPrefix]
        public static void OnRangedWeaponDisablePrefix(BasicRangedWeapon __instance)
        {
            if (IndustryHarvestOverhaul.IsChainsawWeapon(__instance))
                IndustryHarvestOverhaul.StopChainsaw(__instance, true);
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.HasRangedFireIntent))]
        [HarmonyPostfix]
        public static void OnHasRangedFireIntentPostfix(HumanCharacterController __instance, ref bool __result)
        {
            if (!__result && IndustryHarvestOverhaul.IsChainsawSawing(__instance))
                __result = true;
        }

        [HarmonyPatch(typeof(HumanCharacterController), nameof(HumanCharacterController.UpdateHand_RangedWeapon))]
        [HarmonyPostfix]
        public static void OnUpdateHandRangedWeaponPostfix(HumanCharacterController __instance)
        {
            IndustryHarvestOverhaul.ApplyChainsawRangedVibration(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.InitRangedWeapon))]
        [HarmonyPostfix]
        public static void OnRangedWeaponInfoPanelInitPostfix(RangedWeaponInfoPanel __instance)
        {
            IndustryHarvestOverhaul.ApplyChainsawHudLayout(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.Refresh))]
        [HarmonyPostfix]
        public static void OnRangedWeaponInfoPanelRefreshPostfix(RangedWeaponInfoPanel __instance)
        {
            IndustryHarvestOverhaul.ApplyChainsawHudLayout(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.RefreshAutoFireButton))]
        [HarmonyPostfix]
        public static void OnRangedWeaponInfoPanelRefreshAutoFirePostfix(RangedWeaponInfoPanel __instance)
        {
            IndustryHarvestOverhaul.ApplyChainsawHudLayout(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.RefreshLoadedBullet))]
        [HarmonyPostfix]
        public static void OnRangedWeaponInfoPanelRefreshLoadedBulletPostfix(RangedWeaponInfoPanel __instance)
        {
            IndustryHarvestOverhaul.ApplyChainsawHudLayout(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.RefreshInventoryBullet))]
        [HarmonyPostfix]
        public static void OnRangedWeaponInfoPanelRefreshInventoryBulletPostfix(RangedWeaponInfoPanel __instance)
        {
            IndustryHarvestOverhaul.ApplyChainsawHudLayout(__instance);
        }

        [HarmonyPatch(typeof(RangedWeaponInfoPanel), nameof(RangedWeaponInfoPanel.AutoFireButtonClick))]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnRangedWeaponInfoPanelAutoFireClickPrefix(RangedWeaponInfoPanel __instance)
        {
            return !IndustryHarvestOverhaul.ShouldBlockAutoFireClick(__instance);
        }

        [HarmonyPatch(typeof(InventoryFillPicker), nameof(InventoryFillPicker.Supports))]
        [HarmonyPostfix]
        public static void OnInventoryFillPickerSupportsPostfix(InventoryData m_inventoryData, ref bool __result)
        {
            if (__result || m_inventoryData == null || m_inventoryData.isLocked) return;
            if (IndustryOreMapSystem.IsRadarSampleBay(m_inventoryData) ||
                IndustryMachineRuntime.TryGetMachineAttrForInputInventory(m_inventoryData, out _))
            {
                __result = true;
            }
        }

        [HarmonyPatch(typeof(InventoryFillPicker), nameof(InventoryFillPicker.IsListable))]
        [HarmonyPostfix]
        public static void OnInventoryFillPickerIsListablePostfix(ItemData m_item, InventoryData m_target, ref bool __result)
        {
            if (m_item == null || m_target == null) return;
            if (IndustryOreMapSystem.IsRadarSampleBay(m_target))
            {
                __result = IndustryOreMapSystem.IsCoreSampleItemId(m_item.itemId);
                return;
            }
            if (IndustryMachineRuntime.TryGetMachineAttrForInputInventory(m_target, out int attrId))
            {
                var im = ItemManager.instance;
                var attr = im != null ? im.FindItemAttrById(m_item.itemId) : null;
                __result = attr != null && IndustryMachineRuntime.IsAcceptedInputItemForMachine(attrId, m_item.itemId, attr);
            }
        }

        [HarmonyPatch(typeof(InventoryFillPicker), nameof(InventoryFillPicker.MatchesSlot))]
        [HarmonyPostfix]
        public static void OnInventoryFillPickerMatchesSlotPostfix(InventoryData m_target, ItemAttr m_attr, ref bool __result)
        {
            if (m_target == null || m_attr == null) return;
            if (IndustryOreMapSystem.IsRadarSampleBay(m_target))
            {
                __result = IndustryOreMapSystem.IsCoreSampleItemId(m_attr.itemId);
                return;
            }
            if (IndustryMachineRuntime.TryGetMachineAttrForInputInventory(m_target, out int attrId))
                __result = IndustryMachineRuntime.IsAcceptedInputItemForMachine(attrId, m_attr.itemId, m_attr);
        }

        // Handheld Mineral Prospector & Industrial Configurator Wrench menus
        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.ShowItemOptions))]
        [HarmonyPrefix]
        public static void OnBasicItemUiShowOptionsPrefix(BasicItemUI __instance)
        {
            IndustryOreMapSystem.NotifyBeforeShowItemOptions(__instance);
            IndustryConduitSystem.NotifyBeforeShowItemOptions(__instance);
            IndustryEnergyStorageSystem.NotifyBeforeShowItemOptions(__instance);
        }

        [HarmonyPatch(typeof(BasicItemUI), nameof(BasicItemUI.OnLeftMouseButtonDoubleClick))]
        [HarmonyPrefix]
        public static bool OnBasicItemUiDoubleClickPrefix(BasicItemUI __instance, ref bool __result)
        {
            if (IndustryConduitSystem.HandleDoubleClickItem(__instance))
            {
                __result = true;
                return false;
            }
            if (IndustryOreMapSystem.HandleDoubleClickItem(__instance))
            {
                __result = true;
                return false;
            }
            if (IndustryEnergyStorageSystem.HandleDoubleClickItem(__instance))
            {
                __result = true;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(ButtonsPanel), nameof(ButtonsPanel.ShowButtons),
            new Type[] { typeof(RectTransform), typeof(Il2CppSystem.Collections.Generic.List<Button>) })]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static void OnButtonsPanelShowButtonsPrefix(Il2CppSystem.Collections.Generic.List<Button> m_buttonList)
        {
            IndustryOreMapSystem.OnBeforeButtonsPanelShowButtons(m_buttonList);
            IndustryConduitSystem.OnBeforeButtonsPanelShowButtons(m_buttonList);
            IndustryEnergyStorageSystem.OnBeforeButtonsPanelShowButtons(m_buttonList);
        }

        [HarmonyPatch(typeof(ButtonsPanel), nameof(ButtonsPanel.ClosePanel))]
        [HarmonyPrefix]
        public static void OnButtonsPanelClosePanelPrefix()
        {
            IndustryOreMapSystem.OnButtonsPanelClosing();
            IndustryConduitSystem.OnButtonsPanelClosing();
            IndustryEnergyStorageSystem.OnButtonsPanelClosing();
        }

        [HarmonyPatch(typeof(ShortcutManager), nameof(ShortcutManager.SelectShortcut), new Type[] { typeof(ShortcutData) })]
        [HarmonyPriority(Priority.First)]
        [HarmonyPrefix]
        public static bool OnShortcutManagerSelectShortcutPrefix(ShortcutData m_shotcutData)
        {
            if (IndustryConduitSystem.HandleShortcutTriggered(m_shotcutData)) return false;
            return !IndustryOreMapSystem.HandleShortcutTriggered(m_shotcutData);
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.PassesFeatureLimit), new Type[] { typeof(ItemAttr) })]
        [HarmonyPostfix]
        public static void OnInventoryPassesFeatureLimitPostfix(InventoryData __instance, ItemAttr __0, ref bool __result)
        {
            if (IndustryOreMapSystem.IsRadarSampleBay(__instance))
                __result = __0 != null && IndustryOreMapSystem.IsCoreSampleItemId(__0.itemId);
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.TryAddItem),
            new Type[] { typeof(ItemData), typeof(bool), typeof(bool) })]
        [HarmonyPrefix]
        public static bool OnInventoryTryAddItem3Prefix(InventoryData __instance, ItemData __0, ref bool __result)
        {
            if (IndustryOreMapSystem.IsRadarSampleBay(__instance) && !IndustryOreMapSystem.IsCoreSampleItem(__0))
            {
                IndustryOreMapSystem.ShowSampleOnlyRejectedToast();
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.TryAddItemWithoutChangeItem),
            new Type[] { typeof(ItemData) })]
        [HarmonyPrefix]
        public static bool OnInventoryTryAddNoChange1Prefix(InventoryData __instance, ItemData __0, ref bool __result)
        {
            if (IndustryOreMapSystem.IsRadarSampleBay(__instance) && !IndustryOreMapSystem.IsCoreSampleItem(__0))
            {
                IndustryOreMapSystem.ShowSampleOnlyRejectedToast();
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.TryAddItemWithAutoSorting),
            new Type[] { typeof(ItemData) })]
        [HarmonyPrefix]
        public static bool OnInventoryTryAddAutoSortPrefix(InventoryData __instance, ItemData __0, ref bool __result)
        {
            if (IndustryOreMapSystem.IsRadarSampleBay(__instance) && !IndustryOreMapSystem.IsCoreSampleItem(__0))
            {
                IndustryOreMapSystem.ShowSampleOnlyRejectedToast();
                __result = false;
                return false;
            }
            return true;
        }

        public static bool OnInventoryTryAddItem4ByRefPrefix(InventoryData __instance, ItemData __0, ref bool __1, ref bool __result)
        {
            if (IndustryOreMapSystem.IsRadarSampleBay(__instance) && !IndustryOreMapSystem.IsCoreSampleItem(__0))
            {
                IndustryOreMapSystem.ShowSampleOnlyRejectedToast();
                __1 = false;
                __result = false;
                return false;
            }
            return true;
        }

        public static bool OnInventoryTryAddNoChange2ByRefPrefix(InventoryData __instance, ItemData __0, ref bool __1, ref bool __result)
        {
            if (IndustryOreMapSystem.IsRadarSampleBay(__instance) && !IndustryOreMapSystem.IsCoreSampleItem(__0))
            {
                IndustryOreMapSystem.ShowSampleOnlyRejectedToast();
                __1 = false;
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(InventoryPanel), nameof(InventoryPanel.AddItem), new Type[] { typeof(BasicItemUI) })]
        [HarmonyPrefix]
        public static bool OnInventoryPanelAddItemPrefix(InventoryPanel __instance, BasicItemUI __0)
        {
            if (__instance != null && IndustryOreMapSystem.IsRadarSampleBay(__instance.inventoryData) &&
                __0 != null && !IndustryOreMapSystem.IsCoreSampleItem(__0.itemdata))
            {
                IndustryOreMapSystem.ShowSampleOnlyRejectedToast();
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.CanMergeStack),
            new Type[] { typeof(ItemData), typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnInventoryCanMergeStackPostfix(ItemData __0, ItemData __1, ref bool __result)
        {
            if (!__result) return;
            if (IndustryOreMapSystem.IsCoreSampleItem(__0) || IndustryOreMapSystem.IsCoreSampleItem(__1) ||
                IndustryOreMapSystem.IsRadarItem(__0) || IndustryOreMapSystem.IsRadarItem(__1) ||
                IndustryEnergyStorageSystem.IsPortableCellItem(__0) || IndustryEnergyStorageSystem.IsPortableCellItem(__1))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(InventoryData), nameof(InventoryData.IsInstanceEquivalent),
            new Type[] { typeof(ItemData), typeof(ItemData) })]
        [HarmonyPostfix]
        public static void OnInventoryIsInstanceEquivalentPostfix(ItemData __0, ItemData __1, ref bool __result)
        {
            if (!__result) return;
            if (IndustryOreMapSystem.IsCoreSampleItem(__0) || IndustryOreMapSystem.IsCoreSampleItem(__1) ||
                IndustryOreMapSystem.IsRadarItem(__0) || IndustryOreMapSystem.IsRadarItem(__1) ||
                IndustryEnergyStorageSystem.IsPortableCellItem(__0) || IndustryEnergyStorageSystem.IsPortableCellItem(__1))
            {
                __result = false;
            }
        }

        [HarmonyPatch(typeof(PDAPanel), nameof(PDAPanel.ClosePanel))]
        [HarmonyPrefix]
        public static void OnPdaClosePanelPrefix()
        {
            IndustryOreMapSystem.OnBeforePdaClosePanel();
        }

        [HarmonyPatch(typeof(MapPanel), nameof(MapPanel.OnPointerClick), new Type[] { typeof(PointerEventData) })]
        [HarmonyPrefix]
        public static bool OnMapPanelPointerClickPrefix(MapPanel __instance, PointerEventData eventData)
        {
            return IndustryOreMapSystem.OnMapPanelPointerClickPrefix(__instance, eventData);
        }
    }
}
