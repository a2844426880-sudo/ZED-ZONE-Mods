using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ZedDevToolkit
{
    internal static class DevPerfDiagnostics
    {
        private sealed class ProfBucket
        {
            public string Label;
            public string ModName;
            public bool IsTopLevel;
            public bool IsVanilla;
            public long TotalTicks;
            public long MaxTicks;
            public int Calls;
        }

        private sealed class TargetSpec
        {
            public string ModName;
            public string TypeFullName;
            public string MethodName;
            public bool IsTopLevel;

            public TargetSpec(string modName, string typeFullName, string methodName, bool isTopLevel)
            {
                ModName = modName;
                TypeFullName = typeFullName;
                MethodName = methodName;
                IsTopLevel = isTopLevel;
            }
        }

        private static readonly TargetSpec[] ProfileTargets =
        {
            // AETerminal
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "Update", true),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "OnGUI", true),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateLogisticsDrone", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "MaintainNearbyMeDrivesAndFiberPoles", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateAirdropSystem", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateRangeVisuals", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateAutoPickupGroundItems", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateCompanionPickupDrone", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateAllDroneOperatingAudio", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "MaintainNearbyTerminals", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateWindowState", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateActiveBuildAndConstructionPanels", false),
            new TargetSpec("AETerminal", "AETerminal.AETerminalManager", "UpdateParkedDronesOnAirdropPads", false),

            // ZedIndustry
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryManager", "Update", true),
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryManager", "LateUpdate", true),
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryManager", "OnGUI", true),
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryPowerAndGrid", "RecomputeAllMachines", false),
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryPowerAndGrid", "DistributeSurplusToVanillaStorages", false),
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryMachineRuntime", "TickHeavyAndGeneratorMachines", false),
            new TargetSpec("ZedIndustry", "ZedIndustry.IndustryAutomationEngine", "TickAutomationMachines", false),

            // ZedRV
            new TargetSpec("ZedRV", "ZedRV.RvManager", "Update", true),
            new TargetSpec("ZedRV", "ZedRV.RvManager", "OnGUI", true),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "Update", true),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "LateUpdate", true),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "EnforceRendererState", false),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "EnsureAndSyncExteriorHullColliders", false),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "UpdateDrivingQuadOcclusion", false),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "OnBeginAnyVehicleCameraRendering", false),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "OnEndAnyVehicleCameraRendering", false),
            new TargetSpec("ZedRV", "ZedRV.RvVehicleAttachment", "MaintainStandingGrassOcclusion", false),
            new TargetSpec("ZedRV", "ZedRV.Rv3DCabinController", "TickUpdate", false),
            new TargetSpec("ZedRV", "ZedRV.Rv3DCabinController", "TickLateUpdate", false),
            new TargetSpec("ZedRV", "ZedRV.Rv3DCabinController", "RenderDualLayerSandwich", false),
            new TargetSpec("ZedRV", "ZedRV.Rv3DFurnitureManager", "Tick", false),
            new TargetSpec("ZedRV", "ZedRV.Rv3DFurnitureManager", "TickLateUpdateWorldSync", false),

            // ZedTitanMech
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechManager", "Update", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechManager", "LateUpdate", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechManager", "OnGUI", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechAttachment", "Update", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechAttachment", "LateUpdate", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechAttachment", "FixedUpdate", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanFactoryManager", "UpdateAllFactories", false),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanFactoryManager", "SyncFactoryVisual", false),

            // ZedNemesis
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisManager", "Update", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisManager", "OnGUI", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisCitadelRuntime", "Update", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisUnitController", "Update", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisHumanUnit", "Update", true),

            // Other mods
            new TargetSpec("ZedArsenal", "ZedArsenal.ZedArsenalHotkeyManager", "Update", true),
            new TargetSpec("ZedArsenal", "ZedArsenal.ZedArsenalHotkeyManager", "LateUpdate", true),
            new TargetSpec("ZedCloudWorld", "ZedCloudWorld.CloudWorldManager", "Update", true),
            new TargetSpec("ZedCloudWorld", "ZedCloudWorld.CloudWorldManager", "OnGUI", true),
            // ZedRoadFix & ZedNemesis chunk/autopilot hot paths
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadFixPanelBehaviour", "Update", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadFixPanelBehaviour", "OnGUI", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadAutopilotPatches", "OnBuildBaseGridPostfix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadAutopilotPatches", "OnGetBaseGridPostfix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadAutopilotPatches", "OnLineAcceptablePrefix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadAutopilotPatches", "OnVehicleAutopilotDrivePrefix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadAutopilotPatches", "OnIsFlimsyPropPostfix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadDrivingComfortPatches", "OnAddTerrainObjectPrefix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadDrivingComfortPatches", "ThinRoadWrecksInChunk", false),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadDrivingComfortPatches", "ClearRoadSurfaceNaturalObstaclesInChunk", false),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadBridgePatches", "OnBasicChunkInitPrefix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadBridgePatches", "OnLoadChunkData1Postfix", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadBridgePatches", "OnLoadChunkData2Postfix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnBasicChunkInitPrefix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnLoadChunkData1Postfix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnLoadChunkData2Postfix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnChunkDataInitMonstersPrefix", true),
            // ZedRV & ZedTitanMech & ZedNemesis & AETerminal high-frequency Harmony hooks
            new TargetSpec("AETerminal", "AETerminal.AETerminalPatches", "OnTerrainObjectApplySightColorPostfix", true),
            new TargetSpec("AETerminal", "AETerminal.AETerminalPatches", "OnMeOrFiberApplySightColorPostfix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnZombieUpdateColorPrefix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnCharacterUpdateColorPrefix", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisPatches", "OnVehicleFixedUpdateLowPostfix", true),
            new TargetSpec("ZedRV", "ZedRV.RvHarmonyPatches", "OnAutopilotFixedUpdatePrefix", true),
            new TargetSpec("ZedRV", "ZedRV.RvHarmonyPatches", "OnBasicVehicleFixedUpdatePrefix", true),
            new TargetSpec("ZedRV", "ZedRV.RvHarmonyPatches", "OnVehicleUpdatePostfix", true),
            new TargetSpec("ZedRV", "ZedRV.RvHarmonyPatches", "OnInteractUiLateUpdatePostfix", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechPatches", "OnVehicleUpdatePostfix", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechPatches", "OnVehicleFixedUpdatePostfix", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechPatches", "OnInteractUiLateUpdateCorePostfix", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechPatches", "OnCameraControlLateUpdatePostfix", true),
            new TargetSpec("ZedTitanMech", "ZedTitanMech.TitanMechPatches", "OnFactoryApplySightColorPostfix", true),
            new TargetSpec("ZedAiCap", "AiCap.AiCapBehaviour", "Update", true),
            new TargetSpec("ZedDevToolkit", "ZedDevToolkit.DevToolkitBehaviour", "Update", true),
            new TargetSpec("ZedDevToolkit", "ZedDevToolkit.DevToolkitBehaviour", "LateUpdate", true),
            new TargetSpec("ZedDevToolkit", "ZedDevToolkit.DevToolkitBehaviour", "OnGUI", true),
            new TargetSpec("ZedRV", "ZedRV.RvManager", "LateUpdate", true),
            new TargetSpec("ZedRV", "ZedRV.RvDeckItemLayerSystem", "TickLateUpdate", false),
            new TargetSpec("ZedRV", "ZedRV.RvManager", "CullWeatherParticlesInParkedRvs", false),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisHumanUnit", "LateUpdate", true),
            new TargetSpec("ZedNemesis", "ZedNemesis.NemesisUnitController", "LateUpdate", true),
            new TargetSpec("ZedRoadFix", "ZedRoadFix.RoadFixPanelBehaviour", "LateUpdate", true),
        };

        // Verified 0-arg Assembly-CSharp top-level controllers (LibCpp2IL+Iced: icf=1, ret6=False, jcc6=False)
        private static readonly TargetSpec[] VanillaProfileTargets =
        {
            new TargetSpec("Vanilla", "MapController", "Update", true),
            new TargetSpec("Vanilla", "MapController", "UpdateSight", true),
            new TargetSpec("Vanilla", "GameController", "Update", true),
            new TargetSpec("Vanilla", "GameController", "LateUpdate", true),
            new TargetSpec("Vanilla", "InGameController", "Update", true),
            new TargetSpec("Vanilla", "CameraControl", "LateUpdate", true),
            new TargetSpec("Vanilla", "LightingManager", "LateUpdate", true),
            new TargetSpec("Vanilla", "TerrainGrassController", "LateUpdate", true),
            new TargetSpec("Vanilla", "WeatherController", "Update", true),
            new TargetSpec("Vanilla", "AudioController", "LateUpdate", true),
            new TargetSpec("Vanilla", "PlayerWaypoint", "Tick", true),
            new TargetSpec("Vanilla", "BasicChunk", "Update", true),
            new TargetSpec("Vanilla", "BasicBuilding", "Update", true),
            new TargetSpec("Vanilla", "BasicBuilding", "UpdateSight", true),
            new TargetSpec("Vanilla", "BasicBuilding", "UpdateColor", true),
            new TargetSpec("Vanilla", "BuildingWallFootShade", "Update", true),
            new TargetSpec("Vanilla", "BasicVehicle", "Update", true),
            new TargetSpec("Vanilla", "BasicVehicle", "FixedUpdate", true),
            new TargetSpec("Vanilla", "VehicleAutopilot", "FixedUpdate", true),
            new TargetSpec("Vanilla", "ZombieController", "Update", true),
            new TargetSpec("Vanilla", "ZombieController", "LateUpdate", true),
            new TargetSpec("Vanilla", "BasicCharacterController", "Update", true),
            new TargetSpec("Vanilla", "BasicCharacterController", "LateUpdate", true),
            new TargetSpec("Vanilla", "BasicAI", "Update", true),
            new TargetSpec("Vanilla", "BasicAI", "UpdateAI", true),
            new TargetSpec("Vanilla", "GOAPAgent", "Update", true),
            new TargetSpec("Vanilla", "HumanPartShadowDriver", "LateUpdate", true),
            new TargetSpec("Vanilla", "CharacterSkewShadow", "LateUpdate", true),
            new TargetSpec("Vanilla", "DynamicLight2D.DynamicLight", "LateUpdate", true),
            new TargetSpec("Vanilla", "WaterReflectionCaster", "LateUpdate", true),
            new TargetSpec("Vanilla", "TerrainObjectDamageVisualDriver", "LateUpdate", true),
            new TargetSpec("Vanilla", "BuildingFloorDamageOverlay", "LateUpdate", true),
            new TargetSpec("Vanilla", "SpriteRectBinderRunner", "LateUpdate", true),
            new TargetSpec("Vanilla", "SnowTrailController", "LateUpdate", true),
            new TargetSpec("Vanilla", "SporeFogFX", "LateUpdate", true),
            new TargetSpec("Vanilla", "FootprintManager", "Update", true),
            new TargetSpec("Vanilla", "ZombieIKActiveRagdoll", "FixedUpdate", true),
            new TargetSpec("Vanilla", "ZombieIKActiveRagdoll", "LateUpdate", true),
            new TargetSpec("Vanilla", "HumanIKActiveRagdoll", "FixedUpdate", true),
            new TargetSpec("Vanilla", "HumanIKActiveRagdoll", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZombieDismembermentController", "FixedUpdate", true),
            new TargetSpec("Vanilla", "ZombieDismembermentController", "LateUpdate", true),
            new TargetSpec("Vanilla", "RopeFX", "FixedUpdate", true),
            new TargetSpec("Vanilla", "RopeFX_OnCharacter", "FixedUpdate", true),
            new TargetSpec("Vanilla", "VoxelController", "LateUpdate", true),
            new TargetSpec("Vanilla", "VoxelIndoorOverlay", "LateUpdate", true),
            new TargetSpec("Vanilla", "LightFlicker2D", "Update", true),
            new TargetSpec("Vanilla", "LightFlicker", "Update", true),
            new TargetSpec("Vanilla", "ParticleFxRunner", "LateUpdate", true),
            new TargetSpec("Vanilla", "TimeController", "Update", true),
            new TargetSpec("Vanilla", "UIFontPolicy", "LateUpdate", true),
            new TargetSpec("Vanilla", "UITextRescaleGuard", "LateUpdate", true),
            new TargetSpec("Vanilla", "TerrainObject_HordeCamp", "Update", true),
            new TargetSpec("Vanilla", "TerrainObjectPhysicsBody", "FixedUpdate", true),
            new TargetSpec("Vanilla", "TentacleController", "LateUpdate", true),
            new TargetSpec("Vanilla", "TentacleController_Spider", "LateUpdate", true),
            new TargetSpec("Vanilla", "TentacleController_PhysicalHair", "LateUpdate", true),
            new TargetSpec("Vanilla", "TentacleController_Vomit", "LateUpdate", true),
            new TargetSpec("Vanilla", "SightShadeFieldQuad", "UpdateScale", true),
            new TargetSpec("Vanilla", "LightTimer", "Update", true),
            new TargetSpec("Vanilla", "BasicRangedWeapon", "LateUpdate", true),
            new TargetSpec("Vanilla", "BasicMeleeWeapon", "LateUpdate", true),
            new TargetSpec("Vanilla", "BlackMask", "LateUpdate", true),
            new TargetSpec("Vanilla", "VehicleRiderView", "LateUpdate", true),
            new TargetSpec("Vanilla", "AutoCarView", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZedZone.Net.NetPlayerSync", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZedZone.Net.NetWorldSync", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZedZone.Net.NetGrassSync", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZedZone.Net.NetProjectileSync", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZedZone.Net.NetDeployableSync", "LateUpdate", true),
            new TargetSpec("Vanilla", "WorldRevealOverlay", "LateUpdate", true),
            new TargetSpec("Vanilla", "WaypointEdgeIndicator", "LateUpdate", true),
            new TargetSpec("Vanilla", "ThreatEdgeIndicator", "LateUpdate", true),
            new TargetSpec("Vanilla", "ZombieDeadAnimatorController", "LateUpdate", true),
            new TargetSpec("Vanilla", "AnimalDeadAnimatorController", "LateUpdate", true),
        };

        private sealed class CamRenderStat
        {
            public long TotalTicks;
            public long MaxTicks;
            public int Calls;
        }

        private sealed class NativeMarkerSlot
        {
            public string Name;
            public bool IsTimeNs;
            public ProfilerRecorder Recorder;
            public long Sum;
            public int Samples;
        }

        private static int _winFrames;
        private static float _winElapsed;
        private static float _winMaxDt;
        private static bool _initialBaselineDone;
        private static float _inGameRunningSince = -1f;
        private static float _lowFpsContinuousSec;
        private static float _nextAutoLowFpsProfileAt = -100f;

        private static bool _isProfiling;
        private static int _profWarmupFramesLeft;
        private static bool _profAccumActive;
        private static string _profReason = "";
        private static float _profStartTime;
        private static int _profFrameCount;
        private static float _profDtSum;
        private static float _profMaxDt;
        private static Harmony _profHarmony;
        private static readonly List<ProfBucket> _buckets = new List<ProfBucket>(256);
        private static readonly Dictionary<IntPtr, int> _bucketIndexByMethodPtr = new Dictionary<IntPtr, int>(256);
        private static readonly Dictionary<string, int> _bucketIndexByFullKey = new Dictionary<string, int>(256, StringComparer.Ordinal);
        private static readonly List<float> _profFrameMsList = new List<float>(512);
        private static readonly Il2CppStructArray<FrameTiming> _ftBuf = new Il2CppStructArray<FrameTiming>(1);
        private static int _ftSamples;
        private static double _ftCpuSum, _ftMainSum, _ftWaitSum, _ftRenderSum, _ftGpuSum;
        private static readonly List<NativeMarkerSlot> _nativeMarkers = new List<NativeMarkerSlot>(16);

        private static bool _rpmHooked;
        private static Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>> _cbBeginContext;
        private static Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>> _cbEndContext;
        private static Il2CppSystem.Action<ScriptableRenderContext, Camera> _cbBeginCamera;
        private static Il2CppSystem.Action<ScriptableRenderContext, Camera> _cbEndCamera;
        private static Canvas.WillRenderCanvases _cbPreWillRenderCanvases;
        private static Canvas.WillRenderCanvases _cbWillRenderCanvases;

        private static long _pendingFixedFirstTs;
        private static int _pendingFixedCount;
        private static long _fPrevEndTs;
        private static long _fFixedFirstTs;
        private static int _fFixedCount;
        private static long _fUpdateTs;
        private static long _fLateTs;
        private static long _fPreCanvasTs;
        private static long _fWillCanvasTs;
        private static long _fFirstRenderBeginTs;
        private static long _fCurRenderBeginTs;
        private static long _fLastRenderEndTs;
        private static long _fRenderTotalTicks;
        private static int _fRenderCtxCount;
        private static long _curCamBeginTs;

        private static int _phaseFrames;
        private static int _phaseFixedFrames;
        private static long _phaseFixedCallsTotal;
        private static long _phasePreUpdateTicks;
        private static long _phasePreFixedWaitTicks;
        private static long _phaseFixedStepTicks;
        private static long _phaseUpdateToLateTicks;
        private static long _phaseLateToRenderTicks;
        private static long _phaseRenderContextTicks;
        private static long _phaseRenderCtxTotal;
        private static long _phaseRenderGapTicks;
        private static int _phaseCanvasFrames;
        private static long _phaseLateToPreCanvasTicks;
        private static long _phasePreToWillCanvasTicks;
        private static long _phaseWillCanvasToRenderTicks;
        private static readonly Dictionary<string, CamRenderStat> _camRenderStats = new Dictionary<string, CamRenderStat>(8, StringComparer.Ordinal);

        private static int _savedPtShadow = 1;
        private static int _savedVolLight = 1;
        private static int _savedSsao = 1;
        private static bool _hasSavedLighting;
        private static bool _tempUnlockFpsRequested;
        private static readonly List<Animator> _pausedOffscreenAnims = new List<Animator>(256);

        public static bool IsProfiling => _isProfiling;
        public static bool TempLightOffActive { get; private set; }
        public static bool TempOffscreenAnimOffActive { get; private set; }
        public static float CurrentFps { get; private set; }
        public static float AvgFrameMs { get; private set; }
        public static float MaxFrameMs { get; private set; }
        public static string LastSummaryLine { get; private set; } = "尚未抓样（靠近基地掉到45帧以下停2秒会自动采样，或点右上「深度抓元凶」）";
        public static string LastTopHotspotLine { get; private set; } = "可同时点「临时关2D光影」一秒验证是否为基地光影阴影压低显卡帧率";

        public static void MarkFixedUpdateTick()
        {
            if (!_isProfiling) return;
            long ts = Stopwatch.GetTimestamp();
            if (_pendingFixedCount == 0) _pendingFixedFirstTs = ts;
            _pendingFixedCount++;
        }

        public static void MarkLateUpdateTick()
        {
            if (!_isProfiling) return;
            _fLateTs = Stopwatch.GetTimestamp();
        }

        private static void OnPreWillRenderCanvases()
        {
            if (!_isProfiling) return;
            if (_fPreCanvasTs == 0L) _fPreCanvasTs = Stopwatch.GetTimestamp();
        }

        private static void OnWillRenderCanvases()
        {
            if (!_isProfiling) return;
            if (_fWillCanvasTs == 0L) _fWillCanvasTs = Stopwatch.GetTimestamp();
        }

        private static void ResetPhaseFrameAccumulators()
        {
            _pendingFixedFirstTs = 0L;
            _pendingFixedCount = 0;
            _fPrevEndTs = 0L;
            _fFixedFirstTs = 0L;
            _fFixedCount = 0;
            _fUpdateTs = 0L;
            _fLateTs = 0L;
            _fPreCanvasTs = 0L;
            _fWillCanvasTs = 0L;
            _fFirstRenderBeginTs = 0L;
            _fCurRenderBeginTs = 0L;
            _fLastRenderEndTs = 0L;
            _fRenderTotalTicks = 0L;
            _fRenderCtxCount = 0;
            _curCamBeginTs = 0L;
            _phaseFrames = 0;
            _phaseFixedFrames = 0;
            _phaseFixedCallsTotal = 0L;
            _phasePreUpdateTicks = 0L;
            _phasePreFixedWaitTicks = 0L;
            _phaseFixedStepTicks = 0L;
            _phaseUpdateToLateTicks = 0L;
            _phaseLateToRenderTicks = 0L;
            _phaseRenderContextTicks = 0L;
            _phaseRenderCtxTotal = 0L;
            _phaseRenderGapTicks = 0L;
            _phaseCanvasFrames = 0;
            _phaseLateToPreCanvasTicks = 0L;
            _phasePreToWillCanvasTicks = 0L;
            _phaseWillCanvasToRenderTicks = 0L;
            _camRenderStats.Clear();
        }

        private static void OnBeginContextRendering(ScriptableRenderContext ctx, Il2CppSystem.Collections.Generic.List<Camera> cams)
        {
            if (!_isProfiling) return;
            long ts = Stopwatch.GetTimestamp();
            _fCurRenderBeginTs = ts;
            if (_fFirstRenderBeginTs == 0L) _fFirstRenderBeginTs = ts;
        }

        private static void OnEndContextRendering(ScriptableRenderContext ctx, Il2CppSystem.Collections.Generic.List<Camera> cams)
        {
            if (!_isProfiling) return;
            long ts = Stopwatch.GetTimestamp();
            if (_fCurRenderBeginTs > 0L && ts >= _fCurRenderBeginTs)
            {
                _fRenderTotalTicks += (ts - _fCurRenderBeginTs);
                _fRenderCtxCount++;
            }
            _fCurRenderBeginTs = 0L;
            _fLastRenderEndTs = ts;
        }

        private static void OnBeginCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (!_isProfiling || !_profAccumActive) return;
            _curCamBeginTs = Stopwatch.GetTimestamp();
        }

        private static void OnEndCameraRendering(ScriptableRenderContext ctx, Camera cam)
        {
            if (!_isProfiling || !_profAccumActive || _curCamBeginTs <= 0L) return;
            long elapsed = Stopwatch.GetTimestamp() - _curCamBeginTs;
            _curCamBeginTs = 0L;
            if (elapsed <= 0L) return;
            string camName = "null";
            try
            {
                if (cam != null && !string.IsNullOrEmpty(cam.name)) camName = cam.name;
            }
            catch { }
            if (!_camRenderStats.TryGetValue(camName, out var stat))
            {
                stat = new CamRenderStat();
                _camRenderStats[camName] = stat;
            }
            stat.TotalTicks += elapsed;
            stat.Calls++;
            if (elapsed > stat.MaxTicks) stat.MaxTicks = elapsed;
        }

        private static void HookRenderPipelineCallbacks()
        {
            if (_rpmHooked) return;
            try
            {
                if (_cbBeginContext == null)
                    _cbBeginContext = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>(
                        new Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>(OnBeginContextRendering));
                if (_cbEndContext == null)
                    _cbEndContext = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>(
                        new Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>(OnEndContextRendering));
                if (_cbBeginCamera == null)
                    _cbBeginCamera = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ScriptableRenderContext, Camera>>(
                        new Action<ScriptableRenderContext, Camera>(OnBeginCameraRendering));
                if (_cbEndCamera == null)
                    _cbEndCamera = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<ScriptableRenderContext, Camera>>(
                        new Action<ScriptableRenderContext, Camera>(OnEndCameraRendering));
                if (_cbPreWillRenderCanvases == null)
                    _cbPreWillRenderCanvases = DelegateSupport.ConvertDelegate<Canvas.WillRenderCanvases>(
                        new Action(OnPreWillRenderCanvases));
                if (_cbWillRenderCanvases == null)
                    _cbWillRenderCanvases = DelegateSupport.ConvertDelegate<Canvas.WillRenderCanvases>(
                        new Action(OnWillRenderCanvases));

                var curBeginCtx = RenderPipelineManager.beginContextRendering;
                var combBeginCtx = Il2CppSystem.Delegate.Combine(curBeginCtx, _cbBeginContext);
                RenderPipelineManager.beginContextRendering = combBeginCtx != null
                    ? combBeginCtx.Cast<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>()
                    : _cbBeginContext;

                var curEndCtx = RenderPipelineManager.endContextRendering;
                var combEndCtx = Il2CppSystem.Delegate.Combine(curEndCtx, _cbEndContext);
                RenderPipelineManager.endContextRendering = combEndCtx != null
                    ? combEndCtx.Cast<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>()
                    : _cbEndContext;

                RenderPipelineManager.add_beginCameraRendering(_cbBeginCamera);
                RenderPipelineManager.add_endCameraRendering(_cbEndCamera);
                Canvas.add_preWillRenderCanvases(_cbPreWillRenderCanvases);
                Canvas.add_willRenderCanvases(_cbWillRenderCanvases);
                _rpmHooked = true;
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("挂接 URP 渲染时间桩异常: " + ex.Message);
                UnhookRenderPipelineCallbacks();
            }
        }

        private static void UnhookRenderPipelineCallbacks()
        {
            try
            {
                if (_cbBeginContext != null)
                {
                    var curBeginCtx = RenderPipelineManager.beginContextRendering;
                    var remBeginCtx = curBeginCtx != null ? Il2CppSystem.Delegate.Remove(curBeginCtx, _cbBeginContext) : null;
                    RenderPipelineManager.beginContextRendering = remBeginCtx != null
                        ? remBeginCtx.Cast<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>()
                        : null;
                }
                if (_cbEndContext != null)
                {
                    var curEndCtx = RenderPipelineManager.endContextRendering;
                    var remEndCtx = curEndCtx != null ? Il2CppSystem.Delegate.Remove(curEndCtx, _cbEndContext) : null;
                    RenderPipelineManager.endContextRendering = remEndCtx != null
                        ? remEndCtx.Cast<Il2CppSystem.Action<ScriptableRenderContext, Il2CppSystem.Collections.Generic.List<Camera>>>()
                        : null;
                }
                if (_cbBeginCamera != null) RenderPipelineManager.remove_beginCameraRendering(_cbBeginCamera);
                if (_cbEndCamera != null) RenderPipelineManager.remove_endCameraRendering(_cbEndCamera);
                if (_cbPreWillRenderCanvases != null) Canvas.remove_preWillRenderCanvases(_cbPreWillRenderCanvases);
                if (_cbWillRenderCanvases != null) Canvas.remove_willRenderCanvases(_cbWillRenderCanvases);
            }
            catch { }
            _rpmHooked = false;
        }

        public static void TickPerFrame()
        {
            long nowTs = 0L;
            if (_isProfiling)
            {
                nowTs = Stopwatch.GetTimestamp();
                if (_profAccumActive &&
                    _fPrevEndTs > 0L &&
                    _fUpdateTs > _fPrevEndTs &&
                    _fLateTs >= _fUpdateTs &&
                    _fFirstRenderBeginTs >= _fLateTs &&
                    _fLastRenderEndTs >= _fFirstRenderBeginTs)
                {
                    _phasePreUpdateTicks += (_fUpdateTs - _fPrevEndTs);
                    _phaseUpdateToLateTicks += (_fLateTs - _fUpdateTs);
                    _phaseLateToRenderTicks += (_fFirstRenderBeginTs - _fLateTs);
                    _phaseRenderContextTicks += _fRenderTotalTicks;
                    _phaseRenderCtxTotal += _fRenderCtxCount;
                    long span = _fLastRenderEndTs - _fFirstRenderBeginTs;
                    if (span > _fRenderTotalTicks) _phaseRenderGapTicks += (span - _fRenderTotalTicks);
                    _phaseFrames++;

                    if (_fFixedCount > 0 &&
                        _fFixedFirstTs >= _fPrevEndTs &&
                        _fUpdateTs >= _fFixedFirstTs)
                    {
                        _phasePreFixedWaitTicks += (_fFixedFirstTs - _fPrevEndTs);
                        _phaseFixedStepTicks += (_fUpdateTs - _fFixedFirstTs);
                        _phaseFixedFrames++;
                        _phaseFixedCallsTotal += _fFixedCount;
                    }

                    if (_fPreCanvasTs >= _fLateTs &&
                        _fWillCanvasTs >= _fPreCanvasTs &&
                        _fFirstRenderBeginTs >= _fWillCanvasTs)
                    {
                        _phaseLateToPreCanvasTicks += (_fPreCanvasTs - _fLateTs);
                        _phasePreToWillCanvasTicks += (_fWillCanvasTs - _fPreCanvasTs);
                        _phaseWillCanvasToRenderTicks += (_fFirstRenderBeginTs - _fWillCanvasTs);
                        _phaseCanvasFrames++;
                    }
                }

                if (_fLastRenderEndTs > 0L) _fPrevEndTs = _fLastRenderEndTs;
                _fFixedFirstTs = _pendingFixedFirstTs;
                _fFixedCount = _pendingFixedCount;
                _pendingFixedFirstTs = 0L;
                _pendingFixedCount = 0;
                _fUpdateTs = nowTs;
                _fLateTs = 0L;
                _fPreCanvasTs = 0L;
                _fWillCanvasTs = 0L;
                _fFirstRenderBeginTs = 0L;
                _fCurRenderBeginTs = 0L;
                _fLastRenderEndTs = 0L;
                _fRenderTotalTicks = 0L;
                _fRenderCtxCount = 0;
            }
            float dt = Time.unscaledDeltaTime;
            if (dt > 0f && dt < 2f)
            {
                _winFrames++;
                _winElapsed += dt;
                if (dt > _winMaxDt) _winMaxDt = dt;
                if (_winElapsed >= 0.5f)
                {
                    CurrentFps = _winFrames / _winElapsed;
                    AvgFrameMs = (_winElapsed / _winFrames) * 1000f;
                    MaxFrameMs = _winMaxDt * 1000f;
                    _winFrames = 0;
                    _winElapsed = 0f;
                    _winMaxDt = 0f;
                }
            }

            try
            {
                bool worldRunning = GameController.initFinishFlag &&
                                    GameController.instance != null &&
                                    GameController.instance.playerCharacter != null &&
                                    Time.timeScale > 0.1f;

                if (!worldRunning)
                {
                    if (_isProfiling) AbortProfiling();
                    if (TempOffscreenAnimOffActive)
                    {
                        _pausedOffscreenAnims.Clear();
                        TempOffscreenAnimOffActive = false;
                    }
                    _initialBaselineDone = false;
                    _inGameRunningSince = -1f;
                    _lowFpsContinuousSec = 0f;
                    return;
                }

                float now = Time.unscaledTime;
                if (_inGameRunningSince < 0f)
                {
                    _inGameRunningSince = now;
                    return;
                }

                if (_isProfiling)
                {
                    if (!_profAccumActive)
                    {
                        _profWarmupFramesLeft--;
                        if (_profWarmupFramesLeft <= 0)
                        {
                            _profAccumActive = true;
                            _profStartTime = now;
                            ResetPhaseFrameAccumulators();
                            _fUpdateTs = nowTs;
                        }
                        return;
                    }

                    if (dt > 0f && dt < 2f)
                    {
                        _profFrameCount++;
                        _profDtSum += dt;
                        if (dt > _profMaxDt) _profMaxDt = dt;
                        _profFrameMsList.Add(dt * 1000f);
                    }
                    SampleNativeEnginePerFrame();
                    if ((now - _profStartTime) >= 2.0f && _profFrameCount >= 5)
                    {
                        FinishDeepProfile();
                    }
                    return;
                }

                if (!_initialBaselineDone && (now - _inGameRunningSince) >= 4.0f)
                {
                    _initialBaselineDone = true;
                    WriteSceneBreakdownToLog("进世界4秒基线");
                }

                if (CurrentFps > 1f && CurrentFps < 45f)
                {
                    if (dt > 0f && dt < 1f) _lowFpsContinuousSec += dt;
                    if (_lowFpsContinuousSec >= 1.5f && now >= _nextAutoLowFpsProfileAt)
                    {
                        _lowFpsContinuousSec = 0f;
                        _nextAutoLowFpsProfileAt = now + 45f;
                        StartDeepProfile("低帧自动抓凶", showToast: true);
                    }
                }
                else if (CurrentFps >= 48f)
                {
                    _lowFpsContinuousSec = 0f;
                }
            }
            catch { }
        }

        public static void StartDeepProfile(string reason, bool showToast = true)
        {
            if (_isProfiling) return;

            try
            {
                AbortProfiling();
                _buckets.Clear();
                _bucketIndexByMethodPtr.Clear();
                _bucketIndexByFullKey.Clear();

                var assemblies = AppDomain.CurrentDomain.GetAssemblies();
                var asmByType = new Dictionary<string, Type>(128, StringComparer.Ordinal);
                Assembly vanillaAsm = null;
                for (int a = 0; a < assemblies.Length; a++)
                {
                    var asm = assemblies[a];
                    if (asm == null) continue;
                    string an = asm.GetName()?.Name ?? "";
                    if (string.IsNullOrEmpty(an)) continue;
                    if (string.Equals(an, "Assembly-CSharp", StringComparison.OrdinalIgnoreCase))
                    {
                        vanillaAsm = asm;
                        continue;
                    }
                    if (an.StartsWith("UnityEngine", StringComparison.OrdinalIgnoreCase) ||
                        an.StartsWith("Unity.", StringComparison.OrdinalIgnoreCase) ||
                        an.StartsWith("Il2Cpp", StringComparison.OrdinalIgnoreCase) ||
                        an.StartsWith("System", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(an, "mscorlib", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(an, "netstandard", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(an, "0Harmony", StringComparison.OrdinalIgnoreCase) ||
                        an.StartsWith("BepInEx", StringComparison.OrdinalIgnoreCase) ||
                        an.StartsWith("Mono.", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Type[] types = null;
                    try { types = asm.GetTypes(); } catch { continue; }
                    if (types == null) continue;
                    for (int t = 0; t < types.Length; t++)
                    {
                        var tp = types[t];
                        if (tp != null && !string.IsNullOrEmpty(tp.FullName))
                            asmByType[tp.FullName] = tp;
                    }
                }

                _profHarmony = new Harmony("com.xiyue.zedzone.devtoolkit.profiler");
                var prefixMi = typeof(DevPerfDiagnostics).GetMethod(nameof(ProfPrefix), BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                var postfixMi = typeof(DevPerfDiagnostics).GetMethod(nameof(ProfPostfix), BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                var hPrefix = new HarmonyMethod(prefixMi);
                var hPostfix = new HarmonyMethod(postfixMi);

                int hookedCount = 0;
                for (int i = 0; i < ProfileTargets.Length; i++)
                {
                    var spec = ProfileTargets[i];
                    if (!asmByType.TryGetValue(spec.TypeFullName, out var tp) || tp == null) continue;

                    MethodInfo mi = null;
                    try
                    {
                        mi = tp.GetMethod(spec.MethodName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                    }
                    catch
                    {
                        var allM = tp.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                        for (int k = 0; k < allM.Length; k++)
                        {
                            if (string.Equals(allM[k].Name, spec.MethodName, StringComparison.Ordinal))
                            {
                                mi = allM[k];
                                break;
                            }
                        }
                    }

                    if (mi == null || mi.IsAbstract || mi.ContainsGenericParameters) continue;
                    try { if (mi.GetMethodBody() == null) continue; } catch { continue; }

                    IntPtr handlePtr = mi.MethodHandle.Value;
                    if (_bucketIndexByMethodPtr.ContainsKey(handlePtr)) continue;

                    string shortType = tp.Name;
                    string fullKey = (tp.FullName ?? shortType) + "." + mi.Name;
                    int idx = _buckets.Count;
                    _buckets.Add(new ProfBucket
                    {
                        Label = $"{spec.ModName}:{shortType}.{spec.MethodName}",
                        ModName = spec.ModName,
                        IsTopLevel = spec.IsTopLevel,
                        IsVanilla = false,
                    });
                    _bucketIndexByMethodPtr[handlePtr] = idx;
                    _bucketIndexByFullKey[fullKey] = idx;

                    try
                    {
                        _profHarmony.Patch(mi, hPrefix, hPostfix);
                        hookedCount++;
                    }
                    catch
                    {
                        _bucketIndexByMethodPtr.Remove(handlePtr);
                        _bucketIndexByFullKey.Remove(fullKey);
                    }
                }

                int vanillaHooked = 0;
                if (vanillaAsm != null)
                {
                    for (int i = 0; i < VanillaProfileTargets.Length; i++)
                    {
                        var spec = VanillaProfileTargets[i];
                        Type tp = null;
                        try { tp = vanillaAsm.GetType(spec.TypeFullName, false); } catch { }
                        if (tp == null) continue;

                        MethodInfo mi = null;
                        try
                        {
                            var allM = tp.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
                            for (int k = 0; k < allM.Length; k++)
                            {
                                var cand = allM[k];
                                if (cand != null &&
                                    string.Equals(cand.Name, spec.MethodName, StringComparison.Ordinal) &&
                                    cand.GetParameters().Length == 0)
                                {
                                    mi = cand;
                                    break;
                                }
                            }
                        }
                        catch { }

                        if (mi == null || mi.IsAbstract || mi.ContainsGenericParameters) continue;

                        IntPtr handlePtr = mi.MethodHandle.Value;
                        if (_bucketIndexByMethodPtr.ContainsKey(handlePtr)) continue;

                        string shortType = tp.Name;
                        string fullKey = (tp.FullName ?? shortType) + "." + mi.Name;
                        if (_bucketIndexByFullKey.ContainsKey(fullKey)) continue;

                        int idx = _buckets.Count;
                        _buckets.Add(new ProfBucket
                        {
                            Label = $"Vanilla:{shortType}.{spec.MethodName}",
                            ModName = "Vanilla",
                            IsTopLevel = spec.IsTopLevel,
                            IsVanilla = true,
                        });
                        _bucketIndexByMethodPtr[handlePtr] = idx;
                        _bucketIndexByFullKey[fullKey] = idx;

                        try
                        {
                            _profHarmony.Patch(mi, hPrefix, hPostfix);
                            vanillaHooked++;
                        }
                        catch
                        {
                            _bucketIndexByMethodPtr.Remove(handlePtr);
                            _bucketIndexByFullKey.Remove(fullKey);
                        }
                    }
                }

                _isProfiling = true;
                _profWarmupFramesLeft = 2;
                _profAccumActive = false;
                _profReason = reason ?? "手动抓凶";
                _profStartTime = Time.unscaledTime;
                _profFrameCount = 0;
                _profDtSum = 0f;
                _profMaxDt = 0f;
                _profFrameMsList.Clear();
                _ftSamples = 0;
                _ftCpuSum = _ftMainSum = _ftWaitSum = _ftRenderSum = _ftGpuSum = 0d;
                ResetPhaseFrameAccumulators();
                HookRenderPipelineCallbacks();
                StartNativeMarkers();

                ZedDevToolkitPlugin.LogInfo($"[PerfProfiler] 开始 2.0s 深度抓凶 ({_profReason})，已挂载模组托管点 {hookedCount} 个 + 原版安全大总管 {vanillaHooked} 个...");
                if (showToast)
                {
                    DevCheatState.Notify($"正在执行 2 秒基地卡顿抓凶（模组 {hookedCount} + 原版 {vanillaHooked} 入口），请稍候...");
                }
            }
            catch (Exception ex)
            {
                AbortProfiling();
                ZedDevToolkitPlugin.LogWarn("启动深度抓凶失败: " + ex.Message);
            }
        }

        public static void AbortProfiling()
        {
            _isProfiling = false;
            _profAccumActive = false;
            UnhookRenderPipelineCallbacks();
            try { _profHarmony?.UnpatchSelf(); } catch { }
            _profHarmony = null;
            StopAndDisposeNativeMarkers();
        }

        private static void StartNativeMarkers()
        {
            StopAndDisposeNativeMarkers();
            (string Name, bool IsTimeNs)[] defs =
            {
                ("Main Thread", true),
                ("Render Thread", true),
                ("Gfx.WaitForPresentOnGfxThread", true),
                ("Camera.Render", true),
                ("BehaviourUpdate", true),
                ("FixedBehaviourUpdate", true),
                ("Physics2D.FixedUpdate", true),
                ("Canvas.SendWillRenderCanvases", true),
                ("GC.Collect", true),
                ("SetPass Calls Count", false),
                ("Draw Calls Count", false),
                ("Triangles Count", false),
            };

            for (int i = 0; i < defs.Length; i++)
            {
                var rec = TryStartNativeRecorderForName(defs[i].Name);
                _nativeMarkers.Add(new NativeMarkerSlot
                {
                    Name = defs[i].Name,
                    IsTimeNs = defs[i].IsTimeNs,
                    Recorder = rec,
                    Sum = 0L,
                    Samples = 0,
                });
            }
        }

        private static unsafe ProfilerRecorder TryStartNativeRecorderForName(string markerName)
        {
            try
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(markerName);
                fixed (byte* p = utf8)
                {
                    for (ushort c = 0; c <= 24; c++)
                    {
                        var h = ProfilerRecorderHandle.GetByName__Unmanaged(new ProfilerCategory(c), p, utf8.Length);
                        if (!h.Valid) continue;
                        var rec = new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default);
                        if (rec.Valid)
                        {
                            rec.Start();
                            return rec;
                        }
                        rec.Dispose();
                    }
                }
            }
            catch { }
            return default;
        }

        private static void StopAndDisposeNativeMarkers()
        {
            for (int i = 0; i < _nativeMarkers.Count; i++)
            {
                var slot = _nativeMarkers[i];
                if (slot == null) continue;
                try
                {
                    if (slot.Recorder.Valid)
                    {
                        slot.Recorder.Stop();
                        slot.Recorder.Dispose();
                    }
                }
                catch { }
                slot.Recorder = default;
            }
            _nativeMarkers.Clear();
        }

        private static void SampleNativeEnginePerFrame()
        {
            try
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1u, _ftBuf) > 0u)
                {
                    var ft = _ftBuf[0];
                    _ftCpuSum += ft.cpuFrameTime;
                    _ftMainSum += ft.cpuMainThreadFrameTime;
                    _ftWaitSum += ft.cpuMainThreadPresentWaitTime;
                    _ftRenderSum += ft.cpuRenderThreadFrameTime;
                    _ftGpuSum += ft.gpuFrameTime;
                    _ftSamples++;
                }
            }
            catch { }

            for (int i = 0; i < _nativeMarkers.Count; i++)
            {
                var slot = _nativeMarkers[i];
                if (slot == null || !slot.Recorder.Valid) continue;
                try
                {
                    slot.Sum += slot.Recorder.LastValue;
                    slot.Samples++;
                }
                catch { }
            }
        }

        private static string FormatNativeMarkersSummary()
        {
            var sb = new StringBuilder(256);
            for (int i = 0; i < _nativeMarkers.Count; i++)
            {
                var slot = _nativeMarkers[i];
                if (slot == null) continue;
                if (sb.Length > 0) sb.Append(" | ");
                string shortName = slot.Name;
                if (shortName == "Gfx.WaitForPresentOnGfxThread") shortName = "WaitPresent";
                else if (shortName == "Canvas.SendWillRenderCanvases") shortName = "Canvas";
                else if (shortName == "FixedBehaviourUpdate") shortName = "FixedUpdate";
                else if (shortName == "Physics2D.FixedUpdate") shortName = "Physics2D";
                else if (shortName == "SetPass Calls Count") shortName = "SetPass";
                else if (shortName == "Draw Calls Count") shortName = "DrawCalls";
                else if (shortName == "Triangles Count") shortName = "Tris";

                if (slot.Samples <= 0 || !slot.Recorder.Valid)
                {
                    sb.Append($"{shortName}=--");
                    continue;
                }
                double avg = slot.Sum / (double)slot.Samples;
                if (slot.IsTimeNs)
                    sb.Append($"{shortName}={avg / 1_000_000.0:F2}ms");
                else
                    sb.Append($"{shortName}={avg:F0}");
            }
            return sb.ToString();
        }

        internal static void ProfPrefix(out long __state)
        {
            __state = Stopwatch.GetTimestamp();
        }

        internal static void ProfPostfix(MethodBase __originalMethod, long __state)
        {
            if (!_profAccumActive) return;
            long elapsed = Stopwatch.GetTimestamp() - __state;
            if (elapsed <= 0 || __originalMethod == null) return;
            IntPtr ptr = __originalMethod.MethodHandle.Value;
            if (!_bucketIndexByMethodPtr.TryGetValue(ptr, out int idx))
            {
                var dt = __originalMethod.DeclaringType;
                if (dt == null) return;
                string fullKey = (dt.FullName ?? dt.Name) + "." + __originalMethod.Name;
                if (!_bucketIndexByFullKey.TryGetValue(fullKey, out idx)) return;
                _bucketIndexByMethodPtr[ptr] = idx;
            }
            if (idx >= 0 && idx < _buckets.Count)
            {
                var b = _buckets[idx];
                b.TotalTicks += elapsed;
                b.Calls++;
                if (elapsed > b.MaxTicks) b.MaxTicks = elapsed;
            }
        }

        private static void FinishDeepProfile()
        {
            string reason = _profReason;
            int frames = Math.Max(1, _profFrameCount);
            float dtSum = Math.Max(0.05f, _profDtSum);
            float maxFrameMs = _profMaxDt * 1000f;
            float avgFrameMs = (dtSum / frames) * 1000f;
            float fps = frames / dtSum;

            _profAccumActive = false;
            UnhookRenderPipelineCallbacks();
            try { _profHarmony?.UnpatchSelf(); } catch { }
            _profHarmony = null;
            _isProfiling = false;

            try
            {
                double ticksToMs = 1000.0 / Stopwatch.Frequency;
                double totalTopModMsPerFrame = 0d;
                var modTotals = new Dictionary<string, double>(StringComparer.Ordinal);

                var ranked = new List<ProfBucket>(_buckets.Count);
                var vanillaRanked = new List<ProfBucket>(VanillaProfileTargets.Length);
                double totalVanillaMsPerFrame = 0d;
                for (int i = 0; i < _buckets.Count; i++)
                {
                    var b = _buckets[i];
                    if (b.Calls <= 0) continue;
                    double msPerFrame = (b.TotalTicks * ticksToMs) / frames;
                    if (b.IsVanilla)
                    {
                        totalVanillaMsPerFrame += msPerFrame;
                        vanillaRanked.Add(b);
                        continue;
                    }
                    if (b.IsTopLevel)
                    {
                        totalTopModMsPerFrame += msPerFrame;
                        if (modTotals.TryGetValue(b.ModName, out double cur))
                            modTotals[b.ModName] = cur + msPerFrame;
                        else
                            modTotals[b.ModName] = msPerFrame;
                    }
                    ranked.Add(b);
                }

                ranked.Sort((a, b) => b.TotalTicks.CompareTo(a.TotalTicks));
                vanillaRanked.Sort((a, b) => b.TotalTicks.CompareTo(a.TotalTicks));

                var modSummarySb = new StringBuilder(256);
                var sortedMods = new List<KeyValuePair<string, double>>(modTotals);
                sortedMods.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < sortedMods.Count; i++)
                {
                    if (sortedMods[i].Value < 0.01d) continue;
                    if (modSummarySb.Length > 0) modSummarySb.Append(" | ");
                    modSummarySb.Append($"{sortedMods[i].Key}={sortedMods[i].Value:F2}ms");
                }

                double nonModMs = Math.Max(0d, avgFrameMs - totalTopModMsPerFrame);
                string distText = "";
                if (_profFrameMsList.Count > 0)
                {
                    int spikes33 = 0;
                    int spikes80 = 0;
                    for (int i = 0; i < _profFrameMsList.Count; i++)
                    {
                        float fms = _profFrameMsList[i];
                        if (fms >= 33.3f) spikes33++;
                        if (fms >= 80.0f) spikes80++;
                    }
                    _profFrameMsList.Sort();
                    float p50 = _profFrameMsList[Math.Min(_profFrameMsList.Count - 1, _profFrameMsList.Count / 2)];
                    float p95 = _profFrameMsList[Math.Min(_profFrameMsList.Count - 1, (int)(_profFrameMsList.Count * 0.95f))];
                    distText = $" | p50={p50:F1}ms, p95={p95:F1}ms, 卡顿帧(>33ms)={spikes33}, 重卡(>80ms)={spikes80}";
                }
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfProfiler:{reason}] 2秒实测汇总: FPS={fps:F1}, avgFrame={avgFrameMs:F2}ms, maxFrame={maxFrameMs:F2}ms (采样{frames}帧){distText} | 全部模组顶层CPU合计={totalTopModMsPerFrame:F2}ms/帧 | 原版逻辑+2D光影+GPU渲染占={nonModMs:F2}ms/帧");
                if (_ftSamples > 0)
                {
                    ZedDevToolkitPlugin.LogInfo(
                        $"[PerfProfiler:{reason}] EngineFrameTiming(n={_ftSamples}): CPU总={_ftCpuSum / _ftSamples:F2}ms | 主线程={_ftMainSum / _ftSamples:F2}ms | 等显卡Present={_ftWaitSum / _ftSamples:F2}ms | 渲染线程={_ftRenderSum / _ftSamples:F2}ms | GPU={_ftGpuSum / _ftSamples:F2}ms");
                }
                else
                {
                    ZedDevToolkitPlugin.LogInfo(
                        $"[PerfProfiler:{reason}] EngineFrameTiming(n=0): 未获取到硬件帧计时(可能需在Player或RenderSettings启用FrameTiming)");
                }
                if (_phaseFrames > 0)
                {
                    double p1 = (_phasePreUpdateTicks * ticksToMs) / _phaseFrames;
                    double p2 = (_phaseUpdateToLateTicks * ticksToMs) / _phaseFrames;
                    double p3 = (_phaseLateToRenderTicks * ticksToMs) / _phaseFrames;
                    double p4 = (_phaseRenderContextTicks * ticksToMs) / _phaseFrames;
                    double sumMs = p1 + p2 + p3 + p4;
                    double fixedPerFrame = _phaseFixedCallsTotal / (double)_phaseFrames;
                    double preFix = _phaseFixedFrames > 0 ? (_phasePreFixedWaitTicks * ticksToMs) / _phaseFixedFrames : 0d;
                    double fixStep = _phaseFixedFrames > 0 ? (_phaseFixedStepTicks * ticksToMs) / _phaseFixedFrames : 0d;
                    double ctxPerFrame = _phaseRenderCtxTotal / (double)_phaseFrames;
                    double gapMs = (_phaseRenderGapTicks * ticksToMs) / _phaseFrames;
                    ZedDevToolkitPlugin.LogInfo(
                        $"[PerfProfiler:{reason}] 主线程全帧解剖(n={_phaseFrames}帧, 合计={sumMs:F2}ms/帧): 帧末+Fixed={p1:F2}ms(Fixed={fixedPerFrame:F2}次/帧,前等={preFix:F2}ms,物理={fixStep:F2}ms) | Update={p2:F2}ms | Late到首渲染={p3:F2}ms | URP全提交={p4:F2}ms(ctx={ctxPerFrame:F2}次/帧,间隙={gapMs:F2}ms)");
                    if (_phaseCanvasFrames > 0)
                    {
                        double p3a = (_phaseLateToPreCanvasTicks * ticksToMs) / _phaseCanvasFrames;
                        double p3b = (_phasePreToWillCanvasTicks * ticksToMs) / _phaseCanvasFrames;
                        double p3c = (_phaseWillCanvasToRenderTicks * ticksToMs) / _phaseCanvasFrames;
                        ZedDevToolkitPlugin.LogInfo(
                            $"[PerfProfiler:{reason}] Late到首渲染三段细分(n={_phaseCanvasFrames}帧): Late脚本+Animator/粒子={p3a:F2}ms | Canvas回调={p3b:F2}ms | Canvas重建+SortingGroup渲染前置={p3c:F2}ms");
                    }
                }
                else
                {
                    ZedDevToolkitPlugin.LogInfo($"[PerfProfiler:{reason}] 主线程全帧解剖(n=0): 帧时间桩未满一帧");
                }
                if (_camRenderStats.Count > 0)
                {
                    var camList = new List<KeyValuePair<string, CamRenderStat>>(_camRenderStats);
                    camList.Sort((a, b) => b.Value.TotalTicks.CompareTo(a.Value.TotalTicks));
                    var camStatSb = new StringBuilder(200);
                    for (int i = 0; i < camList.Count; i++)
                    {
                        var kv = camList[i];
                        double cm = (kv.Value.TotalTicks * ticksToMs) / frames;
                        double cc = kv.Value.Calls / (double)frames;
                        double cmax = kv.Value.MaxTicks * ticksToMs;
                        if (camStatSb.Length > 0) camStatSb.Append(" | ");
                        camStatSb.Append($"{kv.Key}={cm:F2}ms({cc:F2}次/帧,峰值{cmax:F2}ms)");
                    }
                    ZedDevToolkitPlugin.LogInfo($"[PerfProfiler:{reason}] URP逐相机CPU提交: {camStatSb}");
                }
                string markerLine = FormatNativeMarkersSummary();
                StopAndDisposeNativeMarkers();
                ZedDevToolkitPlugin.LogInfo($"[PerfProfiler:{reason}] UnityMarkers: {markerLine}");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfProfiler:{reason}] 各模组顶层CPU分摊: {(modSummarySb.Length > 0 ? modSummarySb.ToString() : "全<0.01ms")}");

                int printed = 0;
                var topSb = new StringBuilder(160);
                for (int i = 0; i < ranked.Count && printed < 16; i++)
                {
                    var b = ranked[i];
                    double msFrame = (b.TotalTicks * ticksToMs) / frames;
                    double maxCallMs = b.MaxTicks * ticksToMs;
                    double callsPerFrame = b.Calls / (double)frames;
                    if (msFrame < 0.02d && maxCallMs < 0.30d && printed >= 6) break;

                    string tag = b.IsTopLevel ? "顶层" : "内部";
                    ZedDevToolkitPlugin.LogInfo(
                        $"[PerfProfiler:Rank#{printed + 1}] {b.Label} [{tag}] -> {msFrame:F2} ms/帧 (单次峰值={maxCallMs:F2}ms, 调用={callsPerFrame:F2}次/帧)");
                    if (printed < 2)
                    {
                        if (topSb.Length > 0) topSb.Append(" | ");
                        topSb.Append($"{b.Label} {msFrame:F1}ms");
                    }
                    printed++;
                }

                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfProfiler:{reason}] 原版主线程大总管热榜 (共命中 {vanillaRanked.Count} 项, 合计含嵌套={totalVanillaMsPerFrame:F2}ms/帧):");
                int vPrinted = 0;
                string vanillaTop1Summary = "";
                for (int i = 0; i < vanillaRanked.Count && vPrinted < 16; i++)
                {
                    var b = vanillaRanked[i];
                    double msFrame = (b.TotalTicks * ticksToMs) / frames;
                    double maxCallMs = b.MaxTicks * ticksToMs;
                    double callsPerFrame = b.Calls / (double)frames;
                    if (msFrame < 0.05d && maxCallMs < 0.50d && vPrinted >= 8) break;

                    ZedDevToolkitPlugin.LogInfo(
                        $"[PerfProfiler:Vanilla#{vPrinted + 1}] {b.Label} -> {msFrame:F2} ms/帧 (单次峰值={maxCallMs:F2}ms, 调用={callsPerFrame:F2}次/帧)");
                    if (vPrinted == 0)
                    {
                        vanillaTop1Summary = $"{b.Label} {msFrame:F1}ms";
                    }
                    vPrinted++;
                }

                string modRankBrief = topSb.Length > 0 ? topSb.ToString() : "模组几乎零占用";
                if (!string.IsNullOrEmpty(vanillaTop1Summary))
                {
                    LastTopHotspotLine = $"模组CPU总计 {totalTopModMsPerFrame:F1}ms | 原版榜首 {vanillaTop1Summary}";
                }
                else
                {
                    LastTopHotspotLine = $"模组CPU总计 {totalTopModMsPerFrame:F1}ms vs 原版+渲染 {nonModMs:F1}ms | {modRankBrief}";
                }
                WriteSceneBreakdownToLog(reason + "-采样快照", fps, avgFrameMs, maxFrameMs);
                string notifyVanilla = !string.IsNullOrEmpty(vanillaTop1Summary) ? $", 原版榜首={vanillaTop1Summary}" : "";
                DevCheatState.Notify($"抓凶完成({fps:F1} FPS): 模组CPU={totalTopModMsPerFrame:F1}ms, 原版+渲染={nonModMs:F1}ms{notifyVanilla}，详情已写日志");
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("完成深度抓凶异常: " + ex.Message);
            }
        }

        public static void WriteSceneBreakdownToLog(string reason, float overrideFps = -1f, float overrideAvgMs = -1f, float overrideMaxMs = -1f)
        {
            try
            {
                float fps = overrideFps > 0f ? overrideFps : (CurrentFps > 0.1f ? CurrentFps : (Time.unscaledDeltaTime > 0.0001f ? 1f / Time.unscaledDeltaTime : 0f));
                float avgMs = overrideAvgMs > 0f ? overrideAvgMs : (AvgFrameMs > 0.01f ? AvgFrameMs : Time.unscaledDeltaTime * 1000f);
                float maxMs = overrideMaxMs > 0f ? overrideMaxMs : (MaxFrameMs > 0.01f ? MaxFrameMs : avgMs);

                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                Vector3 pPos = player != null ? player.transform.position : Vector3.zero;
                int pZ = (player != null && player.characterData != null) ? player.characterData.zLevel : 0;

                string gsInfo = "GameSettings=<null>";
                try
                {
                    var gs = gc != null ? gc.gameSettings : null;
                    if (gs != null)
                    {
                        gsInfo = $"ptLightShadow={gs.pointLightShadow2DEffect}({gs.pointLightShadow2DEffectBool}), volLight={gs.volumetricLight2DEffect}({gs.volumetricLight2DEffectBool}), ssao={gs.ssaoEffect}({gs.ssaoEffectBool}), shadowEffect={gs.shadowEffect}({gs.shadowEffectBool}), sightHalf={gs.sightUpdateHalfRate}({gs.sightUpdateHalfRateBool}), vSync={gs.verticalSync}({gs.verticalSyncBool}), frameLimit={gs.frameLimit}({gs.frameLimitBool}), renderScale={gs.renderScaleFloat:F2}";
                    }
                }
                catch { }

                // 1. Cameras & Vehicles
                int totalCams = 0;
                int enabledCams = 0;
                var camSb = new StringBuilder(200);
                try
                {
                    var cams = Camera.allCameras;
                    if (cams != null)
                    {
                        totalCams = cams.Length;
                        for (int i = 0; i < cams.Length; i++)
                        {
                            var c = cams[i];
                            if (c == null || !c.enabled) continue;
                            enabledCams++;
                            if (enabledCams <= 12)
                            {
                                if (camSb.Length > 0) camSb.Append("; ");
                                string rtDesc = c.targetTexture != null ? $"{c.targetTexture.width}x{c.targetTexture.height}" : "Screen";
                                camSb.Append($"{c.name}[{rtDesc},d={c.depth:F0}]");
                            }
                        }
                    }
                }
                catch { }

                int vehTotal = 0;
                int vehCamOn = 0;
                var vehSb = new StringBuilder(256);
                try
                {
                    var vehs = UnityEngine.Object.FindObjectsOfType<BasicVehicle>();
                    if (vehs != null)
                    {
                        vehTotal = vehs.Length;
                        for (int i = 0; i < vehs.Length; i++)
                        {
                            var v = vehs[i];
                            if (v == null) continue;
                            bool cOn = v.vehicleCamera != null && v.vehicleCamera.enabled;
                            if (cOn) vehCamOn++;
                            if (i < 10)
                            {
                                if (vehSb.Length > 0) vehSb.Append("; ");
                                int vid = v.vehicleData != null ? v.vehicleData.vehicleId : -1;
                                vehSb.Append($"{v.name}(id={vid},inScr={v.isInScreen},cam={cOn},rf={v.vehicleCameraRenderFrames})");
                            }
                        }
                    }
                }
                catch { }

                // 2. Light2D & ShadowCaster2D & Renderers
                int l2Total = 0, l2Active = 0, l2Point = 0, l2Shadow = 0, l2Vol = 0;
                var l2ByName = new Dictionary<string, int>(StringComparer.Ordinal);
                var l2VolByName = new Dictionary<string, int>(StringComparer.Ordinal);
                try
                {
                    var lights = UnityEngine.Object.FindObjectsOfType<Light2D>();
                    if (lights != null)
                    {
                        l2Total = lights.Length;
                        for (int i = 0; i < lights.Length; i++)
                        {
                            var l = lights[i];
                            if (l == null) continue;
                            string nm = l.gameObject != null ? l.gameObject.name : "?";
                            if (l.isActiveAndEnabled) l2Active++;
                            if (l.lightType == Light2D.LightType.Point) l2Point++;
                            if (l.isActiveAndEnabled && l.shadowsEnabled) l2Shadow++;
                            if (l.isActiveAndEnabled && l.volumeIntensityEnabled)
                            {
                                l2Vol++;
                                l2VolByName[nm] = l2VolByName.TryGetValue(nm, out int vc) ? vc + 1 : 1;
                            }
                            l2ByName[nm] = l2ByName.TryGetValue(nm, out int c) ? c + 1 : 1;
                        }
                    }
                }
                catch { }

                var l2TopSb = new StringBuilder(200);
                var l2List = new List<KeyValuePair<string, int>>(l2ByName);
                l2List.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < l2List.Count && i < 8; i++)
                {
                    if (l2TopSb.Length > 0) l2TopSb.Append(", ");
                    l2TopSb.Append($"{l2List[i].Key}x{l2List[i].Value}");
                }
                var l2VolSb = new StringBuilder(128);
                var l2VolList = new List<KeyValuePair<string, int>>(l2VolByName);
                l2VolList.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < l2VolList.Count && i < 6; i++)
                {
                    if (l2VolSb.Length > 0) l2VolSb.Append(", ");
                    l2VolSb.Append($"{l2VolList[i].Key}x{l2VolList[i].Value}");
                }

                int scTotal = 0, scCast = 0;
                try
                {
                    var scs = UnityEngine.Object.FindObjectsOfType<ShadowCaster2D>();
                    if (scs != null)
                    {
                        scTotal = scs.Length;
                        for (int i = 0; i < scs.Length; i++)
                            if (scs[i] != null && scs[i].isActiveAndEnabled && scs[i].castsShadows) scCast++;
                    }
                }
                catch { }

                int srTotal = 0, srOn = 0, mrTotal = 0, mrOn = 0, lrTotal = 0, lrOn = 0, psTotal = 0, psPlay = 0;
                var lrByName = new Dictionary<string, int>(StringComparer.Ordinal);
                try
                {
                    var srs = UnityEngine.Object.FindObjectsOfType<SpriteRenderer>();
                    if (srs != null) { srTotal = srs.Length; for (int i = 0; i < srs.Length; i++) if (srs[i] != null && srs[i].enabled) srOn++; }
                }
                catch { }
                try
                {
                    var mrs = UnityEngine.Object.FindObjectsOfType<MeshRenderer>();
                    if (mrs != null) { mrTotal = mrs.Length; for (int i = 0; i < mrs.Length; i++) if (mrs[i] != null && mrs[i].enabled) mrOn++; }
                }
                catch { }
                try
                {
                    var lrs = UnityEngine.Object.FindObjectsOfType<LineRenderer>();
                    if (lrs != null)
                    {
                        lrTotal = lrs.Length;
                        for (int i = 0; i < lrs.Length; i++)
                        {
                            var lr = lrs[i];
                            if (lr == null) continue;
                            if (lr.enabled) lrOn++;
                            string lnm = lr.gameObject != null ? lr.gameObject.name : "?";
                            lrByName[lnm] = lrByName.TryGetValue(lnm, out int lc) ? lc + 1 : 1;
                        }
                    }
                }
                catch { }
                var lrTopSb = new StringBuilder(160);
                var lrList = new List<KeyValuePair<string, int>>(lrByName);
                lrList.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < lrList.Count && i < 8; i++)
                {
                    if (lrTopSb.Length > 0) lrTopSb.Append(", ");
                    lrTopSb.Append($"{lrList[i].Key}x{lrList[i].Value}");
                }
                try
                {
                    var pss = UnityEngine.Object.FindObjectsOfType<ParticleSystem>();
                    if (pss != null) { psTotal = pss.Length; for (int i = 0; i < pss.Length; i++) if (pss[i] != null && pss[i].isPlaying) psPlay++; }
                }
                catch { }

                int colTotal = 0, rbTotal = 0, charTotal = 0, chInScr = 0, chOffScr = 0, itemCount = 0;
                try { var cs = UnityEngine.Object.FindObjectsOfType<Collider2D>(); if (cs != null) colTotal = cs.Length; } catch { }
                try { var rs = UnityEngine.Object.FindObjectsOfType<Rigidbody2D>(); if (rs != null) rbTotal = rs.Length; } catch { }
                try
                {
                    var chs = UnityEngine.Object.FindObjectsOfType<BasicCharacterController>();
                    if (chs != null)
                    {
                        charTotal = chs.Length;
                        for (int i = 0; i < chs.Length; i++)
                        {
                            var ch = chs[i];
                            if (ch == null) continue;
                            if (ch.isOnScreen) chInScr++;
                            else chOffScr++;
                        }
                    }
                }
                catch { }
                try { itemCount = BasicItem.activeObjects != null ? BasicItem.activeObjects.Count : 0; } catch { }

                int animTot = 0, animOn = 0, alwaysAnim = 0, cullUpd = 0, cullComp = 0;
                int canvTot = 0, canvOn = 0, sgTot = 0, sgOn = 0;
                try
                {
                    var anims = UnityEngine.Object.FindObjectsOfType<Animator>();
                    if (anims != null)
                    {
                        animTot = anims.Length;
                        for (int i = 0; i < anims.Length; i++)
                        {
                            var a = anims[i];
                            if (a == null || !a.isActiveAndEnabled) continue;
                            animOn++;
                            var cm = a.cullingMode;
                            if (cm == AnimatorCullingMode.AlwaysAnimate) alwaysAnim++;
                            else if (cm == AnimatorCullingMode.CullUpdateTransforms) cullUpd++;
                            else if (cm == AnimatorCullingMode.CullCompletely) cullComp++;
                        }
                    }
                }
                catch { }
                try
                {
                    var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>();
                    if (canvases != null) { canvTot = canvases.Length; for (int i = 0; i < canvases.Length; i++) if (canvases[i] != null && canvases[i].isActiveAndEnabled) canvOn++; }
                }
                catch { }
                try
                {
                    var sgs = UnityEngine.Object.FindObjectsOfType<SortingGroup>();
                    if (sgs != null) { sgTot = sgs.Length; for (int i = 0; i < sgs.Length; i++) if (sgs[i] != null && sgs[i].isActiveAndEnabled) sgOn++; }
                }
                catch { }

                int mbTotal = 0, mbActive = 0;
                var mbTopSb = new StringBuilder(320);
                try
                {
                    var mbCounts = new Dictionary<string, int>(64, StringComparer.Ordinal);
                    var mbs = UnityEngine.Object.FindObjectsOfType<MonoBehaviour>();
                    if (mbs != null)
                    {
                        mbTotal = mbs.Length;
                        for (int i = 0; i < mbs.Length; i++)
                        {
                            var mb = mbs[i];
                            if (mb == null || !mb.isActiveAndEnabled) continue;
                            mbActive++;
                            string tn = "?";
                            try
                            {
                                var il2Tp = mb.GetIl2CppType();
                                if (il2Tp != null && !string.IsNullOrEmpty(il2Tp.Name)) tn = il2Tp.Name;
                            }
                            catch
                            {
                                try { tn = mb.GetType().Name; } catch { }
                            }
                            mbCounts[tn] = mbCounts.TryGetValue(tn, out int mc) ? mc + 1 : 1;
                        }
                    }
                    var mbList = new List<KeyValuePair<string, int>>(mbCounts);
                    mbList.Sort((a, b) => b.Value.CompareTo(a.Value));
                    for (int i = 0; i < mbList.Count && i < 20; i++)
                    {
                        if (mbTopSb.Length > 0) mbTopSb.Append(", ");
                        mbTopSb.Append($"{mbList[i].Key}x{mbList[i].Value}");
                    }
                }
                catch { }

                // 3. TerrainObject breakdown (answer "why 2999 objects")
                int toTotal = 0, toPlayerBuilt = 0, toInUse = 0;
                var toCounts = new Dictionary<int, int>();
                var toBuiltCounts = new Dictionary<int, int>();
                var toNames = new Dictionary<int, string>();
                try
                {
                    var tos = UnityEngine.Object.FindObjectsOfType<TerrainObject>();
                    if (tos != null)
                    {
                        toTotal = tos.Length;
                        for (int i = 0; i < tos.Length; i++)
                        {
                            var to = tos[i];
                            if (to == null) continue;
                            if (to.isInUse) toInUse++;
                            int aid = -999;
                            bool built = false;
                            try
                            {
                                if (to.objectData != null)
                                {
                                    aid = to.objectData.objectAttrId;
                                    built = to.objectData.isPlayerBuilt;
                                }
                            }
                            catch { }
                            if (built) toPlayerBuilt++;
                            toCounts[aid] = toCounts.TryGetValue(aid, out int cnt) ? cnt + 1 : 1;
                            if (built) toBuiltCounts[aid] = toBuiltCounts.TryGetValue(aid, out int bCnt) ? bCnt + 1 : 1;
                            if (!toNames.ContainsKey(aid))
                            {
                                string nm = to.name;
                                try
                                {
                                    if (to.attr != null && !string.IsNullOrEmpty(to.attr.chineseName))
                                        nm = to.attr.chineseName;
                                }
                                catch { }
                                toNames[aid] = nm;
                            }
                        }
                    }
                }
                catch { }

                var toRank = new List<KeyValuePair<int, int>>(toCounts);
                toRank.Sort((a, b) => b.Value.CompareTo(a.Value));
                var toTopSb = new StringBuilder(300);
                for (int i = 0; i < toRank.Count && i < 12; i++)
                {
                    int aid = toRank[i].Key;
                    int cnt = toRank[i].Value;
                    int bCnt = toBuiltCounts.TryGetValue(aid, out int bc) ? bc : 0;
                    string nm = toNames.TryGetValue(aid, out string s) ? s : "?";
                    if (toTopSb.Length > 0) toTopSb.Append(", ");
                    toTopSb.Append($"{nm}({aid})x{cnt}" + (bCnt > 0 ? $"[自建{bCnt}]" : ""));
                }

                LastSummaryLine = $"FPS={fps:F1} ({avgMs:F1}ms) | Light2D:{l2Active}(阴影{l2Shadow},体积{l2Vol}) 投射体:{scCast} | 物件:{toTotal}(自建{toPlayerBuilt}) 人物:{charTotal}";

                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] pos=({pPos.x:F1},{pPos.y:F1},z={pZ}), FPS={fps:F1}, avgMs={avgMs:F2}, maxMs={maxMs:F2}, targetFPS={Application.targetFrameRate}, {gsInfo}");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] Cams={enabledCams}/{totalCams} ({(camSb.Length > 0 ? camSb.ToString() : "none")}) | Vehicles={vehTotal}(camOn={vehCamOn}): {(vehSb.Length > 0 ? vehSb.ToString() : "none")}");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] Light2D={l2Total}(active={l2Active}, point={l2Point}, shadowOn={l2Shadow}, volOn={l2Vol}) TopLights=[{l2TopSb}] | VolLights=[{(l2VolSb.Length > 0 ? l2VolSb.ToString() : "none")}] | ShadowCaster2D={scTotal}(cast={scCast})");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] Render/Physics: SR={srOn}/{srTotal}, MR={mrOn}/{mrTotal}, LR={lrOn}/{lrTotal} TopLR=[{lrTopSb}], PS={psPlay}/{psTotal}, Col2D={colTotal}, RB2D={rbTotal}, Chars={charTotal}, GroundItems={itemCount}");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] UnityHeavyComps: Animator={animOn}/{animTot}(always={alwaysAnim},cullUpd={cullUpd},cullComp={cullComp}), CharsInScr={chInScr}/{charTotal}(offScr={chOffScr}), Canvas={canvOn}/{canvTot}, SortingGroup={sgOn}/{sgTot}");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] ActiveMonoBehaviours={mbActive}/{mbTotal} Top20=[{mbTopSb}]");
                ZedDevToolkitPlugin.LogInfo(
                    $"[PerfScene:{reason}] TerrainObjects={toTotal}(inUse={toInUse}, playerBuilt={toPlayerBuilt}, natural={toTotal - toPlayerBuilt}) Top12=[{toTopSb}]");
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("写入场景透视报告异常: " + ex.Message);
            }
        }

        public static void ToggleTempDisable2DLighting()
        {
            try
            {
                var gc = GameController.instance;
                var gs = gc != null ? gc.gameSettings : null;
                if (gc == null || gs == null)
                {
                    DevCheatState.Notify("请先进入游戏世界后再测试开关 2D 光影");
                    return;
                }

                if (!TempLightOffActive)
                {
                    _savedPtShadow = gs.pointLightShadow2DEffect;
                    _savedVolLight = gs.volumetricLight2DEffect;
                    _savedSsao = gs.ssaoEffect;
                    _hasSavedLighting = true;

                    gs.pointLightShadow2DEffect = 0;
                    gs.volumetricLight2DEffect = 0;
                    gs.ssaoEffect = 0;
                    gc.ApplyGameSettings();
                    TempLightOffActive = true;
                    if (_tempUnlockFpsRequested)
                    {
                        QualitySettings.vSyncCount = 0;
                        Application.targetFrameRate = -1;
                    }
                    ZedDevToolkitPlugin.LogInfo("[PerfScene] 已临时关闭点光源2D阴影、体积光与SSAO（纯内存测试），请观察帧率是否立刻飙升！");
                    DevCheatState.Notify("已临时关闭 2D阴影/体积光/SSAO（不改存档设置），快看基地帧率是否飙高！");
                }
                else
                {
                    if (_hasSavedLighting)
                    {
                        gs.pointLightShadow2DEffect = _savedPtShadow;
                        gs.volumetricLight2DEffect = _savedVolLight;
                        gs.ssaoEffect = _savedSsao;
                        gc.ApplyGameSettings();
                    }
                    TempLightOffActive = false;
                    if (_tempUnlockFpsRequested)
                    {
                        QualitySettings.vSyncCount = 0;
                        Application.targetFrameRate = -1;
                    }
                    ZedDevToolkitPlugin.LogInfo("[PerfScene] 已恢复原有的 2D 阴影、体积光与 SSAO 设置。");
                    DevCheatState.Notify("已恢复原 2D 光影设置");
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("切换临时 2D 光影设置异常: " + ex.Message);
            }
        }

        public static void ApplyTempUnlockFps()
        {
            try
            {
                int prevTarget = Application.targetFrameRate;
                _tempUnlockFpsRequested = true;
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = -1;
                ZedDevToolkitPlugin.LogInfo($"[PerfSnapshot] 已执行内存临时解锁帧率: vSync->0, targetFPS {prevTarget}->-1");
                DevCheatState.Notify($"已临时关闭垂直同步并取消帧率上限({prevTarget}->-1)，请观察右上帧率变化");
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("临时解锁帧率异常: " + ex.Message);
            }
        }

        private static void RestoreTempOffscreenAnimators()
        {
            for (int i = 0; i < _pausedOffscreenAnims.Count; i++)
            {
                var a = _pausedOffscreenAnims[i];
                try { if (a != null) a.enabled = true; } catch { }
            }
            _pausedOffscreenAnims.Clear();
            TempOffscreenAnimOffActive = false;
        }

        public static void ToggleTempDisableOffscreenAnimators()
        {
            try
            {
                var gc = GameController.instance;
                var player = gc != null ? gc.playerCharacter : null;
                if (gc == null || player == null)
                {
                    DevCheatState.Notify("请先进入游戏世界后再测试暂停屏外动画器");
                    return;
                }

                if (!TempOffscreenAnimOffActive)
                {
                    _pausedOffscreenAnims.Clear();
                    Vector2 pPos = player.transform.position;
                    var chs = UnityEngine.Object.FindObjectsOfType<BasicCharacterController>();
                    if (chs != null)
                    {
                        for (int i = 0; i < chs.Length; i++)
                        {
                            var ch = chs[i];
                            if (ch == null || ch.Pointer == player.Pointer) continue;
                            if (!ch.gameObject.activeInHierarchy || ch.isOnScreen) continue;
                            if (Vector2.Distance(pPos, (Vector2)ch.transform.position) < 26f) continue;
                            var anim = ch.animator;
                            if (anim != null && anim.enabled)
                            {
                                anim.enabled = false;
                                _pausedOffscreenAnims.Add(anim);
                            }
                        }
                    }
                    TempOffscreenAnimOffActive = true;
                    ZedDevToolkitPlugin.LogInfo($"[PerfScene] 已临时暂停 {_pausedOffscreenAnims.Count} 个屏外(>26m)角色 Animator（纯内存可逆对照测试），请观察帧率变化！");
                    DevCheatState.Notify($"已临时暂停 {_pausedOffscreenAnims.Count} 个屏外(>26m)角色动画器（纯内存），快看右上角帧率是否飙升！");
                }
                else
                {
                    int restored = _pausedOffscreenAnims.Count;
                    RestoreTempOffscreenAnimators();
                    ZedDevToolkitPlugin.LogInfo($"[PerfScene] 已恢复 {restored} 个屏外角色 Animator。");
                    DevCheatState.Notify($"已恢复 {restored} 个屏外角色动画器");
                }
            }
            catch (Exception ex)
            {
                ZedDevToolkitPlugin.LogWarn("切换临时暂停屏外动画器异常: " + ex.Message);
            }
        }
    }
}
